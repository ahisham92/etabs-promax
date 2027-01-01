using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

// Design > (a design) > View/Revise Preferences: the Design Code of a model that already has one, for all eight designs of
// ETABS (change by change on 00-base, 2026-12-23: 123 of 131 were refused; Ahmed's release waits for them).
//
// What ETABS 23.2's own saves show (edits3 180 to 211, 2026-12-05): the preferences record of a design keeps the values of
// every code side by side, and picking a code changes its Code text: steel 360-10 to LRFD 93 (180), concrete
// ACI 318-19 to 318-14 (182) to BS 8110-97 (186), composite beams 360-16 to 360-05 (190) to 360-10 (192), composite columns
// 360-16 to 360-10 (194), slabs ACI 318-19 to 318-14 (196), walls ACI 318-19 to 318-14 (203) to ACI 530-11 Masonry (206) to
// BS 8110-97 (211). One value moves with it, the composite beams' greyed pattern live load factor (SetDesignCode). So every code is picked by its name, and no value is worked out or taken from another code: the values
// the form then shows are the ones ETABS itself put in the file for that code. A code no save picked is said to be not proven.

public static partial class EdbModel
{
    /// <summary>The record of section 8 each design keeps its preferences in, and the place of its code there.</summary>
    internal static readonly (string Kind, string Record, int Code, string Name)[] DesignRecords =
    [
        ("steel", "SteelPreferences", 1, "steel frame"), ("concrete", "ConcretePreferences", 0, "concrete frame"), ("composite", "CompositePreferences", 0, "composite beam"),
        ("composite_column", "CompositeColumnPreferences", 1, "composite column"), ("joist", "SteelJoistPreferences", 1, "steel joist"),
        ("shear_wall", "WallPreferences", 1, "shear wall"), ("slab", "ConcreteSlabPreferences", 0, "concrete slab"), ("shell", "S_ConcreteShellPreferences", 0, "concrete shell"),
    ];

    /// <summary>A design's preferences record. The walls have three of one class: the concrete walls' comes first, then the
    /// masonry walls' and the composite walls', whose code is never picked.</summary>
    internal static Value? DesignRecord(Value section8, string record) => section8.All(record).FirstOrDefault();

    /// <summary>The text of a record's code, or null for a record that has none at its place.</summary>
    internal static Value? DesignCodeOf(Value section8, string kind)
    {
        var d = DesignRecords.First(x => x.Kind == kind);
        return DesignRecord(section8, d.Record) is { Items: { } items } && items.Count > d.Code && items[d.Code] is { Kind: Kind.Text, Text.Length: > 0 } code && code.Text != Nothing ? code : null;
    }

    sealed partial class Writer
    {
        /// <summary>The design code of each design but steel (SteelPreference), as ETABS's text file has it on the first of the
        /// design's preference lines. The joists' has no line there (EdbSave.TakeJoistCode).</summary>
        void DesignCodes()
        {
            if (!program.StartsWith("ETABS", StringComparison.Ordinal)) return; // ETABS itself
            foreach (var d in ProgramForms.Designs(ProgramOptions.Etabs))
            {
                if (d.E2kHeading is null || d.Kind == "steel" || DesignCodeOf(s8, d.Kind) is not { } code) continue;
                Heading(d.E2kHeading);
                PreferenceLinesOf(d.Kind, d.E2kKeyword!, code.Text);
            }
        }
    }
}

public sealed partial class EdbEdits
{
    /// <summary>The codes ETABS 23.2 picked itself in a save we have.</summary>
    static readonly HashSet<(string Kind, string Code)> CodesPicked =
    [
        ("steel", "AISC LRFD 93"), ("steel", "AISC 360-10"), ("steel", "AISC 360-16"), ("concrete", "ACI 318-14"), ("concrete", "BS 8110-97"),
        ("composite", "AISC 360-05"), ("composite", "AISC 360-10"), ("composite_column", "AISC 360-10"), ("slab", "ACI 318-14"),
        ("shear_wall", "ACI 318-14"), ("shear_wall", "ACI 530-11 Masonry"), ("shear_wall", "BS 8110-97"),
    ];

    /// <summary>Picks a design's code by its name in the file, as ETABS does: nothing else of the record changes.</summary>
    public void SetDesignCode(string kind, string code)
    {
        var d = EdbModel.DesignRecords.First(x => x.Kind == kind);
        var now = EdbModel.DesignCodeOf(Model.Section(DesignSection), kind) ?? throw NoTemplate($"the {d.Name} design's preferences");
        if (now.Text == code) return;
        SetText(now, code);
        // Composite beams: the greyed Pattern Live Load Factor follows the code (190, 192; AISC 360-16's in every save by it).
        if (kind == "composite" && code is "AISC 360-05" or "AISC 360-10" or "AISC 360-16" && EdbModel.PreferenceRecord(Model.Section(DesignSection), kind) is { } beams) SetDouble(beams.Items![46], code == "AISC 360-16" ? 1 : 0.75);
        if (!CodesPicked.Contains((kind, code))) NotProvenInEtabs($"the {d.Name} design code {code}");
        Changed();
    }
}

public static partial class EdbSave
{

    /// <summary>The joists' design code goes into the model beside its text, which has no line for it.</summary>
    public static void TakeJoistCode(StructuralModel model, ProgramModel records)
    {
        if (!records.File.Program.StartsWith("ETABS", StringComparison.Ordinal) || EdbModel.DesignCodeOf(records.Section(8), "joist") is not { } code) return; // ETABS itself
        var rows = (model.Kept ??= new(StringComparer.OrdinalIgnoreCase)).TryGetValue(ProgramForms.CodesKept, out var have) ? have : model.Kept[ProgramForms.CodesKept] = [];
        rows.RemoveAll(r => r.GetValueOrDefault("Kind") == "joist");
        rows.Add(new() { ["Kind"] = "joist", ["Code"] = ProgramForms.CodeOfFile(ProgramOptions.Etabs, "joist", code.Text) });
        TakePreferences(model, records); // DesignPreferences.cs
    }

    /// <summary>The design codes picked in the Engine: each a step of its own, its line taken by it. Steel's is written with
    /// its limit (SetSteelCode).</summary>
    static void DesignCodePlan(StructuralModel was, StructuralModel now, List<string> lineDiffs, HashSet<string> taken, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var d in ProgramForms.Designs(ProgramOptions.Etabs))
        {
            if (d.Kind == "steel" || d.Kind == "joist" && !ProgramForms.SaysJoistCode(now)) continue;
            var (from, to) = d.E2kHeading is null ? (ProgramForms.Code(was, d.Kind), ProgramForms.Code(now, d.Kind))
                : (ProgramForms.E2kPreferences(was, d.Kind).GetValueOrDefault("CODE") ?? "", ProgramForms.E2kPreferences(now, d.Kind).GetValueOrDefault("CODE") ?? "");
            if (from.Length == 0 || to.Length == 0 || from == to) continue;
            var code = ProgramForms.CodeInFile(ProgramOptions.Etabs, to);
            Do($"{EdbModel.DesignRecords.First(x => x.Kind == d.Kind).Name} design code {code}", e => e.SetDesignCode(d.Kind, code));
            if (d.E2kKeyword is { } word) taken.UnionWith(lineDiffs.Where(x => x.Contains($": {word} CODE ", StringComparison.Ordinal)));
        }
    }

    /// <summary>The joists' code read back from the written file: it has no line the comparison of the texts would show.</summary>
    static IEnumerable<string> JoistCodeDifferences(StructuralModel target, ProgramModel written)
    {
        if (ProgramForms.SaysJoistCode(target) && ProgramForms.Code(target, "joist") is { Length: > 0 } want && EdbModel.DesignCodeOf(written.Section(8), "joist") is { } got && got.Text != ProgramForms.CodeInFile(ProgramOptions.Etabs, want))
            yield return $"the steel joist design code is {got.Text} in the file, {want} in the Engine";
        foreach (var d in PreferencesBesideTextDifferences(target, written)) yield return d; // DesignPreferences.cs
    }
}
