using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>Select Design Combinations: a combination's use in one design, "" for none (DesignChoices.Uses; Ahmed 2026-12-30). The nine numbers'
    /// places are ETABS 23.2's own: 1 beside DESIGN "Steel", 3 beside "Composite Column", 5 "Connection" and so on in its .e2k of the same model.</summary>
    public void SetCombinationDesign(string name, string design, string use)
    {
        var kind = Array.Find(DesignChoices.Combinations, c => c.Word == design);
        var number = use.Length == 0 ? 0 : Array.IndexOf(DesignChoices.Uses, use);
        if (kind.Word is null || number < 0) throw Refused($"combination {name} picked for {design} design as {use}");
        if (List(LoadsSection, ComboList, "combinations").FirstOrDefault(c => c.Items![0].Text == name) is not { Items.Count: > 24 } combo) throw NoTemplate($"the combination {name}");
        var f = combo.Items!;
        // Format 8 keeps the design kinds from the second number on, one place before (EdbModel.Combinations).
        f[(combo.Format == 8 ? 15 : 16) + kind.Place].Number = number;
        if (design == "Steel Joist" || number == 4) NotProvenInEtabs($"combination {name} picked for {design} design, {use}: ETABS's own default combinations keep it here, a user's one is not seen"); // ETABS itself
        Changed();
    }

    /// <summary>Overwrite Frame Design Procedure: the procedure's number with its sign turned for the user's own, the program's own with no word:
    /// 1 for a steel section, 2 for a concrete one, which ETABS gives before a design (PREFS2, design-small.EDB).</summary>
    public void SetDesignProcedure(string frame, string? word)
    {
        var f = FindFrame(frame).Items!;
        if (word is null)
        {
            var type = f[FSection].Number > 0 && Model.Section(PropertiesSection).Field("FrameSections")?.Items is { } all && f[FSection].Number <= all.Count
                ? MaterialTypeAt((int)all[(int)f[FSection].Number - 1].Items![FrameSectionMaterial].Number) : 0;
            f[FDesignProcedure].Number = type == SteelType ? 1 : type == ConcreteType ? 2 : Math.Abs(f[FDesignProcedure].Number);
        }
        else
        {
            var procedure = Array.Find(DesignChoices.Procedures, p => p.Word == word.ToUpperInvariant());
            if (procedure.Word is null) throw Refused($"frame {frame} designed as {word}");
            f[FDesignProcedure].Number = -procedure.Number;
            if (!procedure.InText) NotProvenInEtabs($"frame {frame}'s design procedure {procedure.Name}");
        }
        Changed();
    }

    /// <summary>The concrete shell design requests name their groups and combinations by place (DR1 of ETABS's own form, 2026-12-30): a deleted
    /// one goes out of them, and the later ones move down one.</summary>
    void LeaveShellRequests(int at, string what, bool group)
    {
        if (!IsEtabsFile) return;
        foreach (var data in Model.Section(DesignSection).All("ConcreteShellDesignRequestData"))
        {
            if (data.Field(group ? "Groups" : "Combos") is not { Items: { } list } field) continue;
            Value Place(Value v) => group ? v : v.Field("Combo")!;
            if (list.RemoveAll(v => Place(v).Number == at) > 0 | list.Exists(v => Place(v).Number > at)) NotProvenInEtabs($"{what} deleted from a model with a concrete shell design request");
            foreach (var v in list) if (Place(v).Number > at) Place(v).Number--;
            if (list.Count == 0) field.Items = null;
        }
    }

    /// <summary>Takes a general pier section out: its record, and one off the places after it that piers name.</summary>
    public void DeletePierSection(string name)
    {
        var list = Model.Section(PropertiesSection).Field("PierSections")?.Items ?? throw NoTemplate("the pier section list");
        var at = list.FindIndex(p => p.Field("Name")?.Text == name);
        if (at < 0) throw new InvalidDataException($"The model has no pier section {name}.");
        // A pier names its sections by their place with the sign turned (OV00).
        int Follow(int place) => Math.Abs(place) == at + 1 ? throw Refused($"the pier section {name} deleted while a pier uses it") : Math.Abs(place) > at + 1 ? place - Math.Sign(place) : place;
        foreach (var pier in PierOverwrites(Model.Section(DesignSection)))
        {
            var (bottom, top) = EdbModel.PierSectionsOf(pier);
            var (b, t) = (Follow(bottom), Follow(top));
            if ((b, t) != (bottom, top)) SetDouble(pier.Items![EdbModel.PierSectionPair], BitConverter.Int64BitsToDouble((long)t << 32 | (uint)b));
        }
        list.RemoveAt(at);
        NoSaveShows($"the pier section {name} deleted");
        Changed();
    }

    /// <summary>A general pier section's other base material.</summary>
    public void SetPierSectionMaterial(string name, string material)
    {
        var section = Model.Section(PropertiesSection).Field("PierSections")?.Items?.Find(p => p.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no pier section {name}.");
        var index = (Model.Section(PropertiesSection).Field("Materials")?.Items ?? []).FindIndex(m => m.Field("Name")?.Text == material) + 1;
        if (index == 0) throw new InvalidDataException($"The model has no material {material}.");
        section.Items![3].Number = index;
        NotProvenInEtabs($"the pier section {name}'s base material changed to {material}");
        Changed();
    }
}
