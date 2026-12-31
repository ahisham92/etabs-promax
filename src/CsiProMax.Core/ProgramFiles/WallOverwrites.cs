using System.Globalization;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

// A pier's and a spandrel's design overwrites in an .EDB (Design > Shear Wall Design > View/Revise Overwrites), read into the
// form's rows and written back from them (Ahmed 2026-12-23, changes to the overwrites a model already has).
//
// Learned from ETABS 23.2's own saves OW03, OW10 and OW17 (pier) and OW04, OW11 and OW18 (spandrel) of 2026-12-23, each item with
// a value of its own, and J05 of 2026-12-05. A user's number has its sign turned (LLRF -0.74797), Yes is -2 and No -1; what is left
// to the program is 0 or positive. The tables of every code ETABS lists show the same values, so one place serves them all.
public static partial class EdbModel
{
    // Before the items, which are made of them.
    internal const string GeneralPier = "General Reinforcing Section", UniformPier = "Uniform Reinforcing Section";
    static readonly string[] PierSectionTypes = [GeneralPier, "Simplified C and T", UniformPier, "NEHRP Wall Section"], DuctilityGrades = ["Super I", "Grade I", "Grade II", "Grade III", "Grade IV", "Non Seismic"];

    /// <summary>A pier's items. The section type, the bars, their spacing and cover and Design come from Model-C (2026-12-23), whose
    /// .EDB, .e2k and tables ETABS wrote together: 34 piers with bars 20 and 14 at 0.15 have -8, -5 and -0.15 (the bar's place in the size
    /// list) and -3 for Uniform, and the 3 with Design have -1. The sizes, the material and Simplified C and T are OV01's (2026-12-24),
    /// the two limits OV01b's, and a general section's bottom and top pier sections OV00's: two numbers in one place, each turned.
    /// Not seen with a user's value: the ductility grade, after Seismic as in a spandrel.</summary>
    static readonly DesignOverwrite[] PierItems =
    [
        new("DoDesign", 15, OverwriteType.YesNo), new("SDGrade", 19, OverwriteType.Choice, false) { List = DuctilityGrades }, new("SeisDesignGrade", 19, OverwriteType.Choice), new("LLRF", 16), new("Seismic", 18, OverwriteType.YesNo),
        new("PierSecType", 24, OverwriteType.Choice) { List = PierSectionTypes }, new("EndBar", 69, OverwriteType.Bar), new("EdgeBar", 70, OverwriteType.Bar), new("EdgeBarSpc", 71), new("ClearCover", 72),
        .. new[] { "ThkBot", "LenBot", "DB1LBot", "DB2LBot", "DB1RBot", "DB2RBot", "ThkTop", "LenTop", "DB1LTop", "DB2LTop", "DB1RTop", "DB2RTop" }.Select((k, i) => new DesignOverwrite(k, 54 + i)),
        new("PierSecBot", PierSectionPair, OverwriteType.PierSection), new("PierSecTop", PierSectionPair, OverwriteType.PierSection), new("Material", 66, OverwriteType.Material),
        new("DesignCheck", PierDesignCheck, OverwriteType.Choice) { List = ["Design", "Check"] }, new("CheckCompBlock", 86, OverwriteType.YesNo), new("PTMax", 67), new("PCMax", 68),
        // No save has a user's value of these (2026-12-24). The distributed bars' strength is at 74, 420 MPa or 60 ksi in every pier. The
        // Chinese code's three yes or no items follow the grade, and its factors are the three numbers ETABS leaves at 1, 0 and 0.
        new("dBarFy", 74, Proven: false), new("FrameSupportedWall", 20, OverwriteType.YesNo, false), new("BotStrWall", 21, OverwriteType.YesNo, false), new("ShortLimbWall", 22, OverwriteType.YesNo, false),
        new("DualSystemMMF", 82, Proven: false), new("MMF", 83, Proven: false) { Own = 0 }, new("SMF", 84, Proven: false) { Own = 0 },
        // A composite wall's seven, each with a user's value of its own in three saves of ETABS 23.2 (E6-CW-a, b and c, 2026-12-31). Until
        // then the protected zone, the non-planar design and the concrete's stiffness stood at places that were only worked out, and wrong.
        // The Chinese code's end column and middle zone have no place here: no save shows one, and ETABS's form does not list that code.
        new("ProtectedZone", -1, OverwriteType.YesNo) { Field = "ProtectedZone" }, new("NonPlanar", 95, OverwriteType.YesNo), new("PNAIter", 93, OverwriteType.Whole) { Own = 200 }, new("PNAStep", 94, OverwriteType.Whole) { Own = 30 },
        new("ConcModifier2", 96) { Own = 0.35 }, new("ConcModifier1", 97) { Own = 0.45 }, new("NeglectConcTensStiff", -1, OverwriteType.YesNo) { Field = "NeglectConcTensStiff" },
    ];

    /// <summary>What the program has for a wall's number left to it: 0 but for the items whose place always holds a number.</summary>
    internal static double WallOwn(DesignOverwrite x) => x.Key is "DualSystemMMF" or "DualSystemSMF" or "PNAIter" or "PNAStep" or "ConcModifier1" or "ConcModifier2" ? x.Own : -0.0;

    /// <summary>The yes or no items whose No is the program's own too, once a pier's table was applied.</summary>
    internal static bool NoIsOwn(string key) => key is "CheckCompBlock";

    internal const int PierSectionPair = 26, PierDesignCheck = 27;

    /// <summary>The bottom and top pier sections a pier's overwrites hold in one place.</summary>
    internal static (int Bottom, int Top) PierSectionsOf(Value record) => BitConverter.DoubleToInt64Bits(record.Items![PierSectionPair].Double) is var both ? ((int)(both & 0xFFFFFFFF), (int)(both >> 32)) : default;

    internal static bool IsUsersPierValue(Value record, int at) => Array.Exists(PierItems, x => x.At == at) && record.Items![at] is var v && (v.Kind == Kind.Int32 ? v.Number < 0 : v.Double < 0);


    /// <summary>What every pier has of its own accord (Uniform with a bar size, its spacing and cover, and Design): the user's
    /// only when the section type is.</summary>
    internal static bool GoesWithPierType(string key) => key is "EndBar" or "EdgeBar" or "EdgeBarSpc" or "ClearCover" or "DesignCheck";

    static readonly DesignOverwrite[] SpandrelItems =
        new[] { "DoDesign", "SDGrade", "SeisDesignGrade", "LLRF", "Seismic", "Length", "ThkLeft", "DepthLeft", "CovBotLeft", "CovTopLeft", "SlabWidthLeft", "SlabDepthLeft", "ThkRight", "DepthRight", "CovBotRight", "CovTopRight", "SlabWidthRight", "SlabDepthRight", "Material", "ConsiderVc", "IgnorePu", "DualSystemSMF", "SMF", "EnergyDisMem" }
            .Select(k => new DesignOverwrite(k, -1, k is "DoDesign" or "Seismic" or "ConsiderVc" or "IgnorePu" or "EnergyDisMem" ? OverwriteType.YesNo : k is "SDGrade" or "SeisDesignGrade" ? OverwriteType.Choice : k == "Material" ? OverwriteType.Material : OverwriteType.Number, k is not ("SDGrade" or "DualSystemSMF" or "SMF" or "EnergyDisMem")) { Field = k == "SeisDesignGrade" ? "SDGrade" : k, List = k == "SDGrade" ? DuctilityGrades : [] }).ToArray();

    /// <summary>The seismic design grades of a wall code, in the order of ETABS's own list, whose numbers are in the ductility grade's place
    /// (a CSA A23.3-19 pier in OW56 and a Eurocode 2 spandrel in OW37, 2026-12-24). ACI 318-19 and 318-25 have the five of their preferences: ETABS's
    /// text says SPECIALSTRUCTURAL, SPECIALDUCTILECOUPLE and ORDINARY for piers with 1, 2 and 5 there, and its form Special Structural Wall (2026-12-31). None for a code that has no such list.</summary>
    internal static string[] SeismicGrades(string codeOrTable) =>
        codeOrTable.Contains("Eurocode 2", StringComparison.OrdinalIgnoreCase) ? ["DC High", "DC Medium", "DC Low", "Secondary"]
        : codeOrTable.Contains("IS 456", StringComparison.OrdinalIgnoreCase) ? ["Special Wall", "Ordinary Wall"] // its form's list; the second one is 2 in E6-IS-q (2026-12-31)
        : codeOrTable.Contains("ACI 318-19", StringComparison.OrdinalIgnoreCase) || codeOrTable.Contains("ACI 318-25", StringComparison.OrdinalIgnoreCase)
            ? ["Special Structural Wall", "Special Ductile Coupled Wall", "Special Structural Wall Precast", "Intermediate Structural Wall Precast", "Ordinary Wall"]
        : !codeOrTable.Contains("CSA", StringComparison.OrdinalIgnoreCase) ? []
        : codeOrTable.TrimEnd().EndsWith("14", StringComparison.Ordinal) ? ["Ductile Flexural Wall", "Ductile Coupled Wall", "Ductile Partially Coupled Wall", "Moderately Ductile Wall", "Ordinary Wall"]
        : ["Ductile Shear Wall", "Ductile Coupled Wall", "Ductile Partially Coupled Wall", "Moderately Ductile Shear Wall", "Moderately Ductile Coupled Wall", "Moderately Ductile Partially Coupled Wall", "Conventional Wall"];

    internal static DesignOverwrite[] WallOverwritesOf(bool pier) => pier ? PierItems : SpandrelItems;

    /// <summary>The pier or spandrel overwrite table of a wall design code, as ETABS names it.</summary>
    internal static string? WallOverwriteTable(bool pier, string code) =>
        ProgramForms.OverwriteTables(ProgramOptions.Etabs, "shear_wall", code).Find(t => t.StartsWith(pier ? EdbEdits.PierOverwriteTable : EdbEdits.SpandrelOverwriteTable, StringComparison.OrdinalIgnoreCase));

    /// <summary>The tables a pier's or spandrel's overwrites are in: the wall code's, and for a pier the composite walls' beside it,
    /// whose own items (the protected zone to the concrete modifiers) are in the same record.</summary>
    internal static IEnumerable<string> WallOverwriteTables(bool pier, string code) =>
        new[] { WallOverwriteTable(pier, code), pier ? WallOverwriteTable(true, ProgramForms.CompositeWallCode) : null }.OfType<string>().Distinct();

    internal static bool WallItemIn(string table, string key) => ProgramForms.WallOverwriteCatalog().TryGetValue(table, out var fields) && fields.Any(f => f.Key == key);

    /// <summary>The choices of a wall item: a grade's are the code's own, where it has some.</summary>
    internal static string[] GradesOf(string codeOrTable, DesignOverwrite item) => item.Key is "SDGrade" or "SeisDesignGrade" && SeismicGrades(codeOrTable) is { Length: > 0 } own ? own : item.List;

    /// <summary>The user's own overwrites of a pier or spandrel record, under the table's names.</summary>
    static Dictionary<string, string> WallOverwriteValues(bool pier, string table, Value record, List<string> bars, List<string> materials, List<string> sections)
    {
        var row = new Dictionary<string, string>();
        var typed = pier && Array.Find(PierItems, x => x.Key == "PierSecType")!.Of(record) is { Kind: Kind.Int32, Number: < 0 };
        foreach (var item in WallOverwritesOf(pier))
        {
            // One place for the two grades: under the name the code has a list of its own for.
            if (item.Key == "SDGrade" && WallItemIn(table, "SeisDesignGrade")) continue;
            if (!WallItemIn(table, item.Key) || item.Of(record) is not { } v || pier && !typed && GoesWithPierType(item.Key)) continue;
            if (item.Type == OverwriteType.PierSection)
            {
                var (bottom, top) = PierSectionsOf(record);
                if ((item.Key == "PierSecBot" ? bottom : top) is < 0 and var place && -place <= sections.Count) row[item.Key] = sections[-place - 1];
            }
            else if (item.Type is OverwriteType.Choice or OverwriteType.Bar or OverwriteType.Material)
            {
                var list = item.Type == OverwriteType.Bar ? (IList<string>)bars : item.Type == OverwriteType.Material ? materials : GradesOf(table, item);
                if (v is { Kind: Kind.Int32, Number: < 0 } && -v.Number <= (item.Key == "DesignCheck" ? 1 : list.Count)) row[item.Key] = list[(int)-v.Number - 1];
            }
            else if (item.Type == OverwriteType.YesNo) { if (v is { Kind: Kind.Int32, Number: -2 or -1 } && !(NoIsOwn(item.Key) && v.Number == -1)) row[item.Key] = v.Number == -2 ? "Yes" : "No"; }
            else if (item.Type == OverwriteType.Whole) { if (v is { Kind: Kind.Int32, Number: < 0 }) row[item.Key] = (-v.Number).ToString(CultureInfo.InvariantCulture); }
            else if (v is { Kind: Kind.Double, Double: < 0 }) row[item.Key] = (-v.Double).ToString("G15", CultureInfo.InvariantCulture);
        }
        // Every pier of a file whose table was never applied has Design at Yes too (J05-resave, 137 of 137), where ETABS's own
        // table says Program Determined: alone it is no user's overwrite.
        if (pier && row.Count == 1 && row.GetValueOrDefault("DoDesign") == "Yes") row.Clear();
        return row;
    }

    /// <summary>The pier and spandrel overwrite rows alone, for the check of what was written.</summary>
    internal static void PutWallOverwriteRows(ProgramFile file, StructuralModel model)
    {
        var writer = MakeWriter(file);
        writer.Write(); // the story names
        writer.PutWallOverwriteRows(model);
    }

    internal sealed partial class Writer
    {
        /// <summary>The pier and spandrel overwrite rows of the wall code the file has, one for each label at a story with a user's value.</summary>
        internal void PutWallOverwriteRows(StructuralModel model)
        {
            if (program.Trim() != "ETABS" || s8.Items is not { Count: > 12 } design) return;
            var bars = Records(s2, 1).Select(b => b.Field("Name")!.Text).ToList();
            List<string> Names(string list) => (s2.Field(list)?.Items ?? []).Select(b => b.Field("Name")?.Text ?? "").ToList();
            var (materials, sections) = (Names("Materials"), Names("PierSections"));
            var code = design.FirstOrDefault(v => v.Kind == Kind.Record && v.Class == "WallPreferences")?.Field("Code")?.Text ?? "";
            foreach (var pier in new[] { true, false })
            {
                var shown = new HashSet<string>(); // an item both tables have is given once, under the code's
                foreach (var table in WallOverwriteTables(pier, code))
                {
                    var labels = design[pier ? EdbEdits.PierList : EdbEdits.SpandrelList].Items ?? [];
                    var rows = new List<Dictionary<string, string>>();
                    foreach (var w in pier ? EdbEdits.PierOverwrites(s8) : EdbEdits.SpandrelOverwrites(s8))
                    {
                        var at = (int)(w.Field(pier ? "PierNumber" : "SpandrelNumber")?.Number ?? 0);
                        var on = w.Field("StoryNumber")?.Number ?? 0;
                        if (at < 1 || at > labels.Count || on < 1 || on > stories.Count || WallOverwriteValues(pier, table, w, bars, materials, sections) is not { Count: > 0 } values) continue;
                        if (values.Where(v => !shown.Contains(v.Key)).ToList() is not { Count: > 0 } own) continue;
                        rows.Add(new Dictionary<string, string> { [pier ? "Pier" : "Spandrel"] = labels[at - 1].Field("Name")!.Text, ["Story"] = Story(on) }.Concat(own).ToDictionary());
                    }
                    if (rows.Count > 0) (model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[table] = rows;
                    foreach (var f in ProgramForms.WallOverwriteCatalog()[table]) shown.Add(f.Key);
                }
            }
        }
    }
}
