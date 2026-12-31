using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>Select Design Combinations: a combination's uses in one design, none to take it out (DesignChoices.Uses; Ahmed 2026-12-30). The nine numbers'
    /// places are ETABS 23.2's own: 1 beside DESIGN "Steel", 3 beside "Composite Column", 5 "Connection" and so on in its .e2k of the same model.</summary>
    public void SetCombinationDesign(string name, string design, params string[] uses)
    {
        var kind = Array.Find(DesignChoices.Combinations, c => c.Word == design);
        var number = uses.Where(u => u.Length > 0).Sum(u => DesignChoices.Uses.FirstOrDefault(x => x.Use == u).Number is > 0 and var n ? n : throw Refused($"combination {name} picked for {design} design as {u}"));
        if (kind.Word is null) throw Refused($"combination {name} picked for {design} design");
        if (List(LoadsSection, ComboList, "combinations").FirstOrDefault(c => c.Items![0].Text == name) is not { Items.Count: > 24 } combo) throw NoTemplate($"the combination {name}");
        var f = combo.Items!;
        // Format 8 keeps the design kinds from the second number on, one place before (EdbModel.Combinations).
        f[(combo.Format == 8 ? 15 : 16) + kind.Place].Number = number;
        // The mark beside it: ETABS takes a combination with a number and no mark as not picked (TW1, 2026-12-31).
        if (combo.Format != 8 || kind.Place < 8) f[7 + kind.Place].Number = number > 0 ? 1 : 0;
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
        }
        Changed();
    }

    /// <summary>The number of each story picked for a design, from the top: beside it stands the tower's (SL2 to SL4 of ETABS Ultimate 23.2,
    /// 2026-12-30: L1 of L2, L1 and Base is 2). A record without the name has the story alone.</summary>
    List<Value> SelectedStories() => [.. Model.Section(LoadsSection).All("SelectedStory").Concat(Model.Section(DesignSection).All("SelectedStory")).Select(s => s.Field("Story") ?? s.Items![0])];

    /// <summary>A deleted story goes out of the slab design's own list.</summary>
    void LeaveDesignStory(int number)
    {
        foreach (var list in Model.Section(DesignSection).All("SelectedStoryList"))
            if (list.Items?.Find(v => v.Kind == Kind.List) is { Items: { } picked } field && picked.RemoveAll(s => (s.Field("Story") ?? s.Items![0]).Number == number) > 0)
            {
                list.Items[0].Number = picked.Count;
                if (picked.Count == 0) field.Items = null;
            }
    }

    /// <summary>Select Stories for Design of the slabs (SL2 to SL4, 2026-12-30); none picked is every one, as ETABS's own new file has it.</summary>
    public void SetSlabDesignStories(IReadOnlyList<string> stories)
    {
        var list = Model.Section(DesignSection).All("SelectedStoryList").FirstOrDefault();
        if (list?.Items?.Find(v => v is { Kind: Kind.List, Name: "Stories" }) is not { } field) throw NoTemplate("the list of stories picked for the slabs' design");
        var names = Stories().Select(s => s.Field("Name")!.Text).ToList();
        field.Items = stories.Count == 0 ? null : [.. stories.Select(s => names.IndexOf(s) is >= 0 and var at ? at + 1 : throw Refused($"the story {s} picked for slab design, which the file has not")).Order()
            .Select(n => new Value { Kind = Kind.Record, Class = "SelectedStory", Format = 2, Items = [Whole(1, "Tower"), Whole(n, "Story"), new() { Kind = Kind.Byte }] })];
        list.Items[0].Number = stories.Count;
        Changed();
    }

    static Value Whole(long n, string? name = null) => new() { Kind = Kind.Int32, Name = name, Number = n };

    static Value Words(string text, string? name = null) => new() { Kind = Kind.Text, Name = name, Bytes = System.Text.Encoding.UTF8.GetBytes(text) };

    /// <summary>Define Design Requests of the concrete shells: each a name, notes, groups and strength combinations by their place. The records
    /// are ETABS Ultimate 23.2's own, with one and with two of them (S4 and S5, 2026-12-30).</summary>
    public void SetShellRequests(IReadOnlyList<DesignChoices.ShellRequest> requests)
    {
        if (Model.Section(DesignSection).All("S_ConcreteShellPreferencesEurocode2").FirstOrDefault()?.Field("Requests") is not { } field) throw NoTemplate("the concrete shell design requests");
        var (groups, combos) = (List(GroupsSection, 0, "groups").Select(g => g.Field("Name")?.Text).ToList(), List(LoadsSection, ComboList, "combinations").Select(c => c.Items![0].Text).ToList());
        int Place(IEnumerable<string?> all, string name, string what) => all.ToList().FindIndex(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase)) is >= 0 and var at ? at + 1 : throw Refused($"the {what} {name} of a concrete shell design request, which the file has not");
        static Value ListOf(string name, IEnumerable<Value> items) => new() { Kind = Kind.List, Name = name, Items = items.ToList() is { Count: > 0 } all ? all : null };
        Value Record(string cls, params Value[] items) => new() { Kind = Kind.Record, Class = cls, Format = 1, Items = [.. items] };
        field.Items = requests.Count == 0 ? null : [.. requests.Select((r, i) => Record("ConcreteShellDesignRequest",
            [new() { Kind = Kind.Byte, Number = 1 }, Words(r.Name, "Name"), Words(r.Notes, "Notes"), .. Enumerable.Range(0, 10).Select(_ => new Value { Kind = Kind.Byte }),
             new() { Kind = Kind.ListNoFlag, Name = "Data", Items = [Record("ConcreteShellDesignRequestData", Words("24228b4a-cee1-41e6-969e-15be2acd4b5c", "Guid"), new() { Kind = Kind.Byte },
                ListOf("Groups", r.Groups.Select(g => Whole(Place(groups, g, "group")))), ListOf("Combos", r.Combos.Select(c => Record("S_CaseAndCombos", Whole(Place(combos, c, "combination"), "Combo"), Whole(1), Whole(i + 1)))))] }]))];
        DropShellResults();
        Changed();
    }

    /// <summary>The results of an earlier concrete shell design go when its input changes, with what says they are there (S6 beside S5).</summary>
    void DropShellResults()
    {
        foreach (var shell in List(ObjectsSection, ShellList, "areas"))
            if (ShellDesignOf(shell) is { } d) (d.Field("Results")!.Items, shell.Items![^1].Items![2].Number) = (null, 0);
        if (Model.Section(DesignSection).All("S_ConcreteShellPreferencesEurocode2").FirstOrDefault() is { Items.Count: 18 } p) foreach (var i in new[] { 12, 13, 15 }) p.Items[i].Number = 0;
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
        var drawing = PierDrawing(list[at], Model.Section(PropertiesSection).Field("SDSections")?.Items);
        list.RemoveAt(at);
        if (drawing >= 1) RemoveDrawing(drawing);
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
        if (Model.Section(PropertiesSection).Field("SDSections")?.Items is { } drawings && PierDrawing(section, drawings) is >= 1 and var at) drawings[at - 1].Items![2].Number = index;
        NotProvenInEtabs($"the pier section {name}'s base material changed to {material}");
        Changed();
    }
}
