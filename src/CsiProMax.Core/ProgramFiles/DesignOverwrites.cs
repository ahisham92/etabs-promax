using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

// A frame's and a slab's design overwrites in an .EDB (Design > ... > View/Revise Overwrites), read from the file and written back
// into it (Ahmed 2026-12-23, single changes to a model that already has them).
//
// Learned from ETABS 23.2's own saves PR00 to PR07 (2026-12-23), where each overwrite had a value of its own under eight codes:
// - A concrete beam's and column's overwrites are in the frame's concrete design record, at the same place under every code. A
//   user's value has its sign turned (-1.73985); a value of the program's own is positive. A choice is its number in the
//   code's own list, turned the same way (Sway Intermediate = -2).
// - A slab's are fields 111 to 119 of its Shell@30: 111 holds two whole numbers, the rebar material and the cover type.
// An overwrite no save has shown is refused by its name, or written and said to be not proven (docs/NOT-PROVEN.md).

/// <summary>How an overwrite is kept in its record.</summary>
internal enum OverwriteType { Number, YesNo, FrameType, CoverType, Material, Choice, Section, Is, Bar, Whole, Deck, Direction, UserDefined, Shared, PierSection }

/// <summary>How the record tells a user's value from the program's own: its sign turned; a value there only when it is the
/// user's; or the value as it is, 0 when there is none.</summary>
internal enum OverwriteForm { Turned, Own, Plain }

/// <summary>One overwrite: the program's table field, its place in the record, and whether an ETABS save has shown it.</summary>
internal sealed record DesignOverwrite(string Key, int At, OverwriteType Type = OverwriteType.Number, bool Proven = true)
{
    /// <summary>The field's name in the record, for a record whose fields are named.</summary>
    public string? Field { get; init; }
    public OverwriteForm Form { get; init; }
    /// <summary>The program's list of an item picked from one, in the order of its numbers from 1.</summary>
    public string[] List { get; init; } = [];
    /// <summary>What the program has for a number left to it, where that is not 1; Millimetres for a length, whose number is then
    /// in millimetres. ETABS works its own out again as it opens the file.</summary>
    public double Own { get; init; } = 1;
    public bool Millimetres { get; init; }

    public Value? Of(Value record) => Field is { } name ? record.Field(name) ?? record.Field("Eurocode4")?.Field(name) : At >= 0 && record.Items is { } f && f.Count > At ? f[At] : null;
}

public static partial class EdbModel
{
    internal const string ConcreteBeamOverwrites = "Concrete Beam Overwrites - ", ConcreteColumnOverwrites = "Concrete Column Overwrites - ";

    /// <summary>The overwrites of a concrete beam and of a concrete column.</summary>
    static readonly DesignOverwrite[] ConcreteFrameOverwrites =
    [
        new("FrameType", 9, OverwriteType.FrameType), new("LLRF", 14), new("LMajor", 15), new("LMinor", 16), new("KMajor", 17), new("KMinor", 18), new("CmMajor", 19), new("CmMinor", 20),
        new("DnsMajor", 21), new("DnsMinor", 22), new("DsMajor", 23), new("DsMinor", 24),
        // A user's Yes is -2 and No -1; the design section is its number turned (OW05, OW12 and OW19, 2026-12-23).
        new("MinEcc", 25, OverwriteType.YesNo), new("IgnorePu", 26, OverwriteType.YesNo), new("Torsion", 27, OverwriteType.YesNo), new("DesignSect", 8, OverwriteType.Section),
        // Items only other countries' codes have (PR08 to PR28, 2026-12-23: each beam's and column's at a value of its own). The torsion
        // and corner bar items of the Russian and Vietnamese codes, Canada's force modification factors, India's cover, bar areas,
        // unbraced frame factors and Q, and the serviceability items of Eurocode 2 and Italian NTC.
        new("TanTheta", 28), new("CBarFracT", 29) { Own = 0.5 }, new("CBarFracB", 30) { Own = 0.5 }, new("TorsCover", 33) { Own = 30, Millimetres = true },
        new("TRLeft", 34) { Own = 0 }, new("BRLeft", 35) { Own = 0 }, new("TRRight", 36) { Own = 0 }, new("BRRight", 37) { Own = 0 }, new("QFactorX", 38) { Own = 0 }, new("QFactorY", 39) { Own = 0 },
        new("KMajorB", 40), new("KMinorB", 41), new("Gammab3B", 47), new("CWLimitFull", 50) { Own = 0.4 }, new("CWLimitLong", 51) { Own = 0.3 },
        new("Rd", 68) { Own = 0 }, new("Ro", 69) { Own = 0 }, new("AggSize", 70) { Own = 25, Millimetres = true },
        new("KrMajor", 77) { Own = 0 }, new("KrMinor", 78) { Own = 0 }, new("KPhiMajor", 79) { Own = 0 }, new("KPhiMinor", 80) { Own = 0 }, new("c1rMajor", 81) { Own = 0 }, new("c1rMinor", 82) { Own = 0 }, new("Phief", 87) { Own = 0 },
        new("ConcCompStressLimitRatio", 88) { Own = 0 }, new("SteelTensStressLimitRatio", 89) { Own = 0 }, new("CrackWidthLimit", 91) { Own = 0 }, new("AgeAtCracking", 92) { Own = 0 },
        // The four numbers between the moment coefficients and the creep ratio, in the order of the form; the picks beside those numbers.
        // Written by the Engine and read by ETABS as they are, beams and columns (DS00 to DS28, 2026-12-31).
        new("KsMajor", 83) { Own = 0 }, new("KsMinor", 84) { Own = 0 }, new("KcMajor", 85) { Own = 0 }, new("KcMinor", 86) { Own = 0 },
        new("CrackAnal", 49, OverwriteType.YesNo), new("LBarTop", 52, OverwriteType.Bar), new("LBarBot", 53, OverwriteType.Bar), new("LRebarRibbed", 54, OverwriteType.YesNo),
        new("ExposureClass", 90, OverwriteType.Choice) { List = ["X0", "XC1", "XC2", "XC3", "XC4", "XD1", "XD2", "XS1", "XS2", "XS3"] },
        new("CementType", 93, OverwriteType.Choice) { List = ["Class R", "Class N", "Class S"] }, new("ShortOrLongTerm", 94, OverwriteType.Choice) { List = ["Short Term", "Long Term"] },
        // The Chinese code's, which ETABS's tables do not take. A composite column's record has the same run of numbers in OW46 and
        // SAP2000 26.3's concrete record the same items in the same order (DS00 to DSC2, 2026-12-24): the transfer column type, the
        // column's location, the grade, its detail and the energy dissipation member at 1, 1, 6 or 3, 3 and 2, then the factors at 1.
        new("TransObj", 10, OverwriteType.YesNo, false), new("TrColType", 12, OverwriteType.Choice, false) { List = ["No-Transfer", "Transfer", "Transfer-Support Wall"] },
        new("TorsMod", 31, Proven: false), new("TorsZeta", 32, Proven: false), new("GravFact", 42, Proven: false) { Own = 0.85 }, new("SMFDual", 43, Proven: false),
        new("MMF", 44, Proven: false), new("SMF", 45, Proven: false), new("AFMF", 46, Proven: false),
        new("MMFTop", 55, Proven: false), new("MMFBot", 56, Proven: false), new("SMFColumn", 57, Proven: false), new("AFMFColumn", 58, Proven: false),
        new("ColLoc", 63, OverwriteType.Choice, false) { List = ["Center Column", "Side Column", "Corner Column", "End Column", "Individual Column"] },
        new("SDC", 65, OverwriteType.Choice, false) { List = ["Super I", "Grade I", "Grade II", "Grade III", "Grade IV", "Non Seismic"] },
        new("SDCDetail", 66, OverwriteType.Choice, false) { List = ["Increase 1", "Increase 2", "No Change", "Decrease 1", "Decrease 2"] }, new("EDDevice", 67, OverwriteType.YesNo, false),
    ];

    /// <summary>The concrete column factors held a second time from this place on, MMFTop first, as a composite column's are (KeptTwice).</summary>
    internal const int ConcreteKeptTwice = 59;

    internal const int SlabCoverPair = 111;

    /// <summary>How far on a slab's design overwrites are from their places in ETABS 23.2's shell record (format 30), or null for a record
    /// that has them nowhere known. SAFE 22.7's record is the same one. SAFE 20.1's (format 28) has them seven fields on: RC-PN's
    /// slabs hold material 2, the covers 1.125 and 1.625 its preferences give, factor 1 and design 0, and SAFE's own .f2k of the
    /// same model says A615Gr60, From Preferences, 1 and No (Ahmed 2026-12-30).</summary>
    internal static int? SlabOverwritesShift(Value shell) => shell.Class == "Shell" && (shell.Format, shell.Items?.Count) switch { (30, _) or (28 or 29, 164) => 0, (28, _) => 7, _ => -1 } is >= 0 and var by && shell.Items is { } f && f.Count > 119 + by
        && Enumerable.Range(SlabCoverPair + by, 6).All(i => f[i].Kind == Kind.Double) && f[118 + by].Kind != Kind.Double && f[119 + by].Kind != Kind.Double ? by : null;

    static readonly DesignOverwrite[] SlabOverwrites =
    [
        new("RebarMat", SlabCoverPair, OverwriteType.Material), new("CoverType", SlabCoverPair, OverwriteType.CoverType), new("Dir1TopCov", 112), new("Dir1BotCov", 113), new("Dir2TopCov", 114), new("Dir2BotCov", 115),
        new("LLRF", 116), new("DoDesign", 118, OverwriteType.YesNo), new("IgnorePT", 119, OverwriteType.YesNo),
    ];

    /// <summary>The kinds of frame overwrite tables: the design, and the start of the table's name, the same for every code.</summary>
    static (string Kind, string Prefix, DesignOverwrite[] Items)[] FrameOverwriteDesigns =>
    [
        ("concrete", ConcreteBeamOverwrites, ConcreteFrameOverwrites), ("concrete", ConcreteColumnOverwrites, ConcreteFrameOverwrites), ("steel", SteelOverwrites, SteelFrameOverwrites),
        ("composite", CompositeBeamOverwrites, CompositeFrameBeamOverwrites), ("composite_column", CompositeColumnOverwrites, CompositeFrameColumnOverwrites),
    ];

    internal static readonly string[] FrameOverwriteKinds = [ConcreteBeamOverwrites, ConcreteColumnOverwrites, SteelOverwrites, CompositeBeamOverwrites, CompositeColumnOverwrites];

    static string OverwritePrefix(string table) => FrameOverwriteKinds.FirstOrDefault(p => table.StartsWith(p, StringComparison.OrdinalIgnoreCase)) ?? "";

    /// <summary>The overwrites an object table holds, or none when the Engine does not write that table.</summary>
    internal static DesignOverwrite[] OverwritesOf(string table) =>
        table.Equals(ProgramForms.SlabOverwrites, StringComparison.OrdinalIgnoreCase) ? SlabOverwrites
        : FrameOverwriteDesigns.FirstOrDefault(x => table.StartsWith(x.Prefix, StringComparison.OrdinalIgnoreCase)).Items ?? [];

    /// <summary>The overwrite a table's field is, by the code's own name for it; null when its place is not known.</summary>
    internal static DesignOverwrite? OverwriteOf(string table, string key)
    {
        var prefix = OverwritePrefix(table);
        var items = OverwritesOf(table);
        if (CodesOwnPlaces.FirstOrDefault(x => x.Prefix == prefix && x.Key == key && table[prefix.Length..].TrimStart().StartsWith(x.Code, StringComparison.OrdinalIgnoreCase)).Item is { } own) return Array.Find(items, x => x.Key == own);
        return Array.Find(items, x => x.Key == key) ?? (OverwriteNames.GetValueOrDefault(prefix)?.GetValueOrDefault(key) is { } name ? Array.Find(items, x => x.Key == name) : null);
    }

    /// <summary>The choices the Engine can write for a code's frame type, in the program's order.</summary>
    internal static string[] FrameTypesFor(string table)
    {
        var prefix = OverwritePrefix(table);
        var design = FrameOverwriteDesigns.FirstOrDefault(x => x.Prefix == prefix).Kind;
        var code = table[prefix.Length..].Trim();
        return FrameTypeLists.FirstOrDefault(x => x.Design == design && x.Codes.Contains(code, StringComparer.OrdinalIgnoreCase)).Types ?? [];
    }

    /// <summary>A field of a frame's overwrite table that ETABS lists and no save shows a place for: it stays in the Engine, and the
    /// save says the file does not hold it (Ahmed 2026-12-24: mark it not proven instead of refusing it).</summary>
    internal static bool HasNoPlace(string table, string key) =>
        OverwritePrefix(table).Length > 0 && OverwriteOf(table, key) is null && AssignTables.Tables.TryGetValue(table, out var known) && known.Fields.Any(f => f.Key == key);

    internal static IEnumerable<(string Key, string Value)> NoPlaceOverwrites(Assign a, string prefix) =>
        from t in a.Tables ?? [] where t.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && t.Value is [_, ..]
        from f in t.Value[0] where f.Key is not ("Type" or "UniqueName" or "Story" or "Label") && !Unset((f.Value ?? "").Trim()) && HasNoPlace(t.Key, f.Key) select (f.Key, f.Value!);

    static string[] ListOf(string table, DesignOverwrite x) => x.Type == OverwriteType.FrameType ? FrameTypesFor(table) : x.Key == "SectClass" ? SectionClasses(table) : x.Key.StartsWith("BCurve", StringComparison.Ordinal) ? BucklingCurves(table) : x.List;

    /// <summary>The overwrite table of a design's code, by ETABS's own name of the table.</summary>
    static string? OverwriteTable(string kind, string prefix, string code) => ProgramForms.OverwriteTables(ProgramOptions.Etabs, kind, code).FirstOrDefault(t => t.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>Another code picked for a design that has overwrites: the file keeps them, at the same places, so the rows go under the
    /// new code's table and its own names, as its form shows them. A frame type keeps its number in the list; an item or a
    /// type the new code lacks is left out.</summary>
    internal static void OverwritesFollowCode(StructuralModel m, string kind, string code)
    {
        if (m.Target != ProgramOptions.Etabs) return;
        foreach (var prefix in FrameOverwriteDesigns.Where(x => x.Kind == kind).Select(x => x.Prefix))
        {
            if (OverwriteTable(kind, prefix, code) is not { } to || !AssignTables.Tables.TryGetValue(to, out var known)) continue;
            foreach (var a in m.LineAssigns)
            {
                if (a.Tables?.Keys.FirstOrDefault(t => t.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) is not { } old || old.Equals(to, StringComparison.OrdinalIgnoreCase)) continue;
                var row = new Dictionary<string, string>();
                foreach (var (key, value) in a.Tables[old][0])
                {
                    var item = OverwriteOf(old, key);
                    var name = known.Fields.Any(f => f.Key == key) && OverwriteOf(to, key) == item ? key : item is null ? null : known.Fields.FirstOrDefault(f => OverwriteOf(to, f.Key) == item).Key;
                    if (name is null) continue;
                    if (item?.Type != OverwriteType.FrameType) row[name] = value;
                    else if (Array.IndexOf(FrameTypesFor(old), value) is >= 0 and var at && at < FrameTypesFor(to).Length) row[name] = FrameTypesFor(to)[at];
                }
                a.Tables.Remove(old);
                if (row.Count > 0) a.Tables[to] = [row];
                else if (a.Tables.Count == 0) a.Tables = null;
            }
        }
    }

    /// <summary>The lists of an overwrite table's fields that are picked, as the program has them, for the form.</summary>
    public static Dictionary<string, string[]> OverwriteChoices(string table) =>
        table.StartsWith(AssignTables.ShellOverwrites, StringComparison.OrdinalIgnoreCase) ? new() { ["CShrDes"] = ["Program Determined", "Yes", "No"], ["LongBarLayer"] = ["Program Determined", "1", "2"] }
        : AssignTables.IsDesignRows(table) ? AssignTables.Tables[table].Fields.Any(f => f.Key == "Type") ? new() { ["Type"] = ["Top", "Bottom", "All"], ["DistType"] = ["RelDist", "AbsDist"] } : new() { ["DistType"] = ["RelDist", "AbsDist"] }
        : (AssignTables.Tables.TryGetValue(table, out var known) ? known.Fields.Select(f => f.Key) : []).Select(key => (Key: key, Item: OverwriteOf(table, key)))
        .Where(x => x.Item is { Type: OverwriteType.YesNo or OverwriteType.CoverType or OverwriteType.FrameType or OverwriteType.Choice or OverwriteType.Is or OverwriteType.UserDefined or OverwriteType.Direction }).Select(x => (x.Key, List: x.Item!.Type switch
        {
            OverwriteType.CoverType => ["From Preferences", "User Specified"],
            OverwriteType.UserDefined => ["Program Determined", "User Defined"],
            OverwriteType.Direction => x.Item.List,
            OverwriteType.FrameType or OverwriteType.Choice => ListOf(table, x.Item).Prepend("Program Determined").Distinct().ToArray(),
            _ => x.Key is "DoDesign" or "CompSteelGirder" ? ["Yes", "No"] : x.Key == "IgnorePT" || x.Item.Form == OverwriteForm.Plain ? ["No", "Yes"] : new[] { "Program Determined", "Yes", "No" },
        })).Where(x => x.List.Length > 1).ToDictionary(x => x.Key, x => x.List);

    /// <summary>The items of a frame's, pier's or spandrel's overwrite table that are written and that no save of ETABS's shows with a
    /// value (docs/NOT-PROVEN.md), by the table's field and the name they are said under; the choices of one that is picked.</summary>
    public static List<(string Key, string Said, string[] Choices, bool Whole)> NotProvenOverwrites(string table)
    {
        var wall = ProgramForms.IsWallOverwrite(table);
        var fields = wall ? ProgramForms.WallOverwriteCatalog()[table].Select(f => f.Key) : AssignTables.Tables.TryGetValue(table, out var known) ? known.Fields.Select(f => f.Key) : [];
        return (from key in fields
                let x = wall ? Array.Find(WallOverwritesOf(table.Contains("Pier", StringComparison.Ordinal)), y => y.Key == key) : OverwriteOf(table, key)
                where x is { Proven: false } && !(wall && GradesOf(table, x) != x.List)
                select (key, x.Key, x.Type == OverwriteType.YesNo ? ["Yes", "No"] : wall ? x.List : ListOf(table, x), x.Type == OverwriteType.Whole)).ToList();
    }

    static bool Unset(string text) => text.Length == 0 || text.Equals("Program Determined", StringComparison.OrdinalIgnoreCase);

    /// <summary>An object's overwrites by item, as numbers of the record (a material or a section by its place in the names from
    /// 1); the items the file has no known place or number for in <paramref name="unknown"/>. An item left to the program is
    /// not in the list.</summary>
    internal static Dictionary<string, double> OverwriteValues(Assign? a, string prefix, OverwriteNamesOf names, List<string>? unknown = null)
    {
        var o = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (table, rows) in a?.Tables ?? [])
        {
            if (!table.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || rows is not [var row, ..]) continue;
            foreach (var (key, value) in prefix == CompositeBeamOverwrites ? CompositeRow(table, row, unknown) : row)
            {
                var text = (value ?? "").Trim();
                if (Unset(text) || key is "Type" or "UniqueName") continue;
                var item = OverwriteOf(table, key);
                double? number = item?.Type switch
                {
                    OverwriteType.Number when E2kText.TryNumber(text, out var d) && d >= 0 => d,
                    OverwriteType.Whole when E2kText.TryNumber(text, out var n) && n >= 1 && n == Math.Floor(n) => n,
                    OverwriteType.YesNo or OverwriteType.Is when text is "Yes" or "No" => prefix == ProgramForms.SlabOverwrites || item.Form != OverwriteForm.Turned ? text == "Yes" ? 1 : 0 : text == "Yes" ? 2 : 1,
                    OverwriteType.FrameType or OverwriteType.Choice when Array.IndexOf(ListOf(table, item), text) is >= 0 and var at => at + 1,
                    OverwriteType.CoverType when text is "From Preferences" or "User Specified" => text == "User Specified" ? 1 : 0,
                    OverwriteType.Material when names.Materials.IndexOf(text) is >= 0 and var m => m + 1,
                    OverwriteType.Bar when names.Bars.IndexOf(text) is >= 0 and var b => b + 1,
                    OverwriteType.Deck when names.Decks.IndexOf(text) is >= 0 and var k => k + 1,
                    OverwriteType.Direction when Array.IndexOf(item.List, text) is >= 0 and var way => way,
                    OverwriteType.Section when names.Sections.IndexOf(text) is >= 0 and var s => s + 1,
                    _ => null,
                };
                // A field of the code's table that no save shows a place for does not stop the save: its note names it (NoPlaceOverwrites).
                if (item is null && HasNoPlace(table, key)) continue;
                if (number is not { } place) { unknown?.Add($"{key} {text}"); continue; }
                if (!IsProgramsOwn(prefix, item!, place)) o[item!.Key] = place;
            }
            // EN 1993's load and shear centre coordinates are the user's only beside a "ProgDet" at No (OW39).
            foreach (var z in new[] { "za", "zs" })
                if (o.GetValueOrDefault(z + "ProgDet") != 1 && o.Remove(z)) unknown?.Add($"{z} {row[z]} ({z}ProgDet is not No)");
            // A cover is the slab's own only with User Specified; the file keeps the numbers beside From Preferences too. The
            // same for a composite beam's depth and width limits beside No.
            if (prefix == ProgramForms.SlabOverwrites && !o.ContainsKey("CoverType")) foreach (var k in o.Keys.Where(k => k.EndsWith("Cov", StringComparison.Ordinal)).ToList()) o.Remove(k);
            foreach (var part in new[] { "Depth", "Width" }) if (!o.ContainsKey("Res" + part)) { o.Remove("Max" + part); o.Remove("Min" + part); }
        }
        return o;
    }

    /// <summary>A composite beam's row under the names of its record's places: a value counts only where its "...Cond" is not left to
    /// the program, the unbraced length is a length or a ratio as the row says, and the driving force is walking's or running's.
    /// What the row says that ETABS leaves blank beside its other items is in <paramref name="unknown"/>.</summary>
    static Dictionary<string, string> CompositeRow(string table, Dictionary<string, string> row, List<string>? unknown)
    {
        var o = new Dictionary<string, string>(row);
        string Text(string key) => (row.GetValueOrDefault(key) ?? "").Trim();
        void Out(string key, string why) { if (!Unset(Text(key))) unknown?.Add($"{key} {Text(key)} ({why})"); o.Remove(key); }
        foreach (var x in OverwritesOf(table).Where(x => x.Type == OverwriteType.UserDefined))
        {
            o.Remove(x.Key);
            var said = Text(x.Key);
            if (said is not ("" or "Program Determined" or "User Defined")) unknown?.Add($"{x.Key} {said}");
            else if (said == "Program Determined") o.Remove(x.Field!);
            else if (said == "User Defined" && Unset(Text(x.Field!))) unknown?.Add($"{x.Key} User Defined with no {x.Field}");
        }
        foreach (var (bracing, absolute, length, ratio, to, _) in BeamLengths)
        {
            var (given, other) = Text(absolute) == "Yes" ? (length, ratio) : (ratio, length);
            if (Text(bracing) != "Length Specified") { Out(length, $"{bracing} is not Length Specified"); Out(ratio, $"{bracing} is not Length Specified"); o.Remove(absolute); }
            else
            {
                Out(other, $"{absolute} is {(Text(absolute) == "Yes" ? "Yes" : "No")}");
                if (o.Remove(given, out var number)) o[to] = number;
            }
        }
        if (!Unset(Text("DrivingForce")))
        {
            if (Text("VibCriterion") is "Walking" or "Running") o[Text("VibCriterion") == "Running" ? RunningForce : WalkingForce] = Text("DrivingForce");
            else unknown?.Add($"DrivingForce {Text("DrivingForce")} (VibCriterion is not Walking or Running)");
        }
        o.Remove("DrivingForce");
        // The effective beams are given, or worked out from the spacing: the one the condition is not for is left out by ETABS.
        o.Remove("nEffCondition");
        if (Text("nEffCondition") == "User Defined") Out("BeamSpacing", "nEffCondition is User Defined");
        else if (!Unset(Text("BeamSpacing"))) Out("NumEffBeams", "nEffCondition is not User Defined");
        if (Text("FixedCamber") != "0" && Text("CalculateCamber") != "No") Out("FixedCamber", "CalculateCamber is not No");
        // One damping ratio under two names: the table's own of the criterion says it.
        if (!Unset(Text("Damp3")) && !Unset(Text("DampingRatio"))) { if (Text("Damp3") != Text("DampingRatio")) Out("Damp3", "DampingRatio is " + Text("DampingRatio")); o.Remove("Damp3"); }
        return o;
    }

    /// <summary>The names an overwrite's material, section and deck are picked from.</summary>
    internal sealed record OverwriteNamesOf(List<string> Materials, List<string> Sections, List<string> Decks, List<string> Bars);

    /// <summary>What a slab and a frame have with no overwrite: a factor of 0 for a frame, 1 for a slab, designed, tendons counted.</summary>
    static bool IsProgramsOwn(string prefix, DesignOverwrite x, double n) => prefix != ProgramForms.SlabOverwrites
        ? x.Form != OverwriteForm.Own && (x.Key == "CompSteelGirder" ? n == 1 : x.Key is not ("za" or "zs") && n == 0)
        : x.Key switch { "LLRF" => n is 1 or 0, "DoDesign" => n == 1, "IgnorePT" or "CoverType" => n == 0, _ => false };

    /// <summary>Whether the file's overwrites are the Engine's. A slab cover the Engine gives no value for stays as the file has it.</summary>
    internal static bool SameOverwrites(Dictionary<string, double> file, Dictionary<string, double> ours) =>
        file.Keys.All(k => ours.ContainsKey(k) || k.EndsWith("Cov", StringComparison.Ordinal) && ours.ContainsKey("CoverType")) && ours.All(x => file.TryGetValue(x.Key, out var y) && Math.Abs(x.Value - y) <= 1e-9 * Math.Max(1, Math.Abs(y)));

    // What the program itself worked out for each frame's design (its unbraced length ratios, live load reduction, factors ...), as the file
    // last read holds it: ETABS's overwrites form shows these in blue where the user set nothing (pictures of 2026-12-30). Kept beside the
    // model and not in it, one short text a frame by its GUID, so a step of undo copies none of it.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Designed = new(StringComparer.OrdinalIgnoreCase);

    static void DesignedKeep(string? guid, string? section, string table, List<string> values)
    {
        if (string.IsNullOrEmpty(guid)) return;
        if (Designed.Count > 300000) Designed.Clear();
        Designed[guid] = section + "\n" + table + "\n" + string.Join('\n', values);
    }

    /// <summary>The program's own design values of a frame or shell from the file, by the field of its overwrite table; none when it has
    /// another section or its design another code since.</summary>
    public static Dictionary<string, string> DesignedValues(string guid, string? its, string table) =>
        Designed.TryGetValue(guid, out var kept) && kept.Split('\n') is [var section, var of, .. var values] && section == (its ?? "") && of.Equals(table, StringComparison.OrdinalIgnoreCase)
            ? values.Where(v => v.Contains('=')).ToDictionary(v => v[..v.IndexOf('=')], v => v[(v.IndexOf('=') + 1)..]) : [];

    // What ETABS worked out for an object itself, for its Information form: a frame's automatic end offsets as shares of its length (the file
    // keeps them beside AutoOffset: C2 of C1.EDB, 4000 long, 0 and 0.15 = the 600 deep beam on top) and the rebar ratio of its design for the creep
    // analysis (0.023565 on C2, 0.0025 on wall W1), by its GUID with the section it had, as Designed above.
    // With them the design procedure it gives the frame (its own or the user's): a beam under a deck is a Composite Beam Design by ETABS's own
    // choice, which its section does not say (103-etabs-composite-beam-design, 2027-01-02).
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Section, double? I, double? J, double Rebar, string? Procedure, string? Size)> WorkedOutByProgram = new(StringComparer.OrdinalIgnoreCase);

    static void WorkedOutKeep(Value record, string? section, bool frame, string? size = null)
    {
        if (record.Field("Guid")?.Text is not { Length: > 0 } guid) return;
        double? i = null, j = null;
        var rebar = 0.0;
        if (frame && record.Format >= 17 && record.Field("AutoOffset") is { Number: 1 } auto && record.Items!.IndexOf(auto) is var at)
            (i, j) = (BitConverter.ToDouble(Bytes([.. record.Items!.GetRange(at + 1, 8)])), BitConverter.ToDouble(Bytes([.. record.Items!.GetRange(at + 9, 8)])));
        var (user, list) = frame ? (5, 22) : (6, 31);
        if (record.Field("RebarRatio") is { Class: "FrameRebarRatio" or "ShellRebarRatio", Items: { } r } && r.Count > list && r[user].Number == 0 && r[list].Items is { Count: > 0 } ratios) rebar = ratios[0].Double;
        if (i is not (>= 0 and < 1) || j is not (>= 0 and < 1)) i = j = null;
        var procedure = !frame || record.Items is not { Count: > EdbEdits.FDesignProcedure } f ? null : Array.Find(DesignChoices.Procedures, p => p.Number == Math.Abs(f[EdbEdits.FDesignProcedure].Number)).Name;
        if (i is null && !(rebar > 0) && procedure is null && size is null) { WorkedOutByProgram.TryRemove(guid, out _); return; }
        if (WorkedOutByProgram.Count > 300000) WorkedOutByProgram.Clear();
        WorkedOutByProgram[guid] = (section ?? "", i, j, rebar > 0 ? rebar : 0, procedure, size == section ? null : size);
    }

    /// <summary>A frame's automatic end offsets as shares of its length, and the rebar ratio of an object's design, as ETABS 23.2 worked them out and
    /// kept them in the file last read; null when the file has none or the object has another section since. Gap 103, 2027-01-01.</summary>
    public static (double? I, double? J, double Rebar, string? Procedure, string? Size)? WorkedOut(string guid, string? section) =>
        WorkedOutByProgram.TryGetValue(guid, out var x) && x.Section == (section ?? "") ? (x.I, x.J, x.Rebar, x.Procedure, x.Size) : null;

    /// <summary>What a composite beam's overwrites form starts at from the design's own preferences: the long term share of the live load of
    /// IS 11384 (E7-IS-form-as-opened, 2026-12-31: 23, in blue, as its preference). The preference is a percentage, the overwrite a share.</summary>
    public static Dictionary<string, string> OverwriteStarts(StructuralModel m, string table) =>
        table.StartsWith(CompositeBeamOverwrites, StringComparison.Ordinal) && AssignTables.Tables.TryGetValue(table, out var known) && known.Fields.Any(f => f.Item1 == "LongTermLLRatio")
        && HeldValues(m, "Composite Beam Design Preferences - " + table[CompositeBeamOverwrites.Length..]).TryGetValue("LongTermLLRatio", out var share) && double.TryParse(share, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var percent)
            ? new() { ["LongTermLLRatio"] = N(percent / 100) } : [];

    internal sealed partial class Writer
    {
        /// <summary>The overwrites a frame's design record holds, as the row of the model's own code.</summary>
        void PutFrameOverwrites(StructuralModel model, LineAssign a, Value frame)
        {
            if (!program.StartsWith("ETABS", StringComparison.Ordinal)) return; // ETABS itself
            var column = frame.Items![EdbEdits.FKindAt].Number == EdbEdits.ColumnKindNumber;
            // A composite beam's frame has a steel design record too (OW01), so its own is looked for first.
            var (kind, prefix, record) = EdbEdits.CompositeOverwriteOf(s8, frame, false) is { } beam ? ("composite", CompositeBeamOverwrites, beam)
                : EdbEdits.CompositeOverwriteOf(s8, frame, true) is { } post ? ("composite_column", CompositeColumnOverwrites, post)
                : EdbEdits.SteelDesignOf(frame) is { } steel ? ("steel", SteelOverwrites, steel)
                : EdbEdits.FrameDesignOf(frame) is { } concrete ? ("concrete", column ? ConcreteColumnOverwrites : ConcreteBeamOverwrites, concrete) : ("", "", null);
            if (record is null || OverwriteTable(kind, prefix, ProgramForms.Code(model, kind)) is not { } table || !AssignTables.Tables.TryGetValue(table, out var known)) return;
            var row = new Dictionary<string, string>();
            var own = new List<string>();
            double LeastComposite() => PreferenceWords(s8, _ => [], "composite").Find(w => w.Word == "MIN%COMPOSITE").Value is { } least && E2kText.TryNumber(least, out var percent) ? percent : 0;
            foreach (var (key, _) in known.Fields)
            {
                if (key is "Type" or "Damp3" || OverwriteOf(table, key) is not { } x || x.Of(record) is not { } v) continue;
                if (x.Type == OverwriteType.UserDefined) { if (v.Items is { Count: > 0 }) row[key] = "User Defined"; continue; }
                if (key == "nEffCondition") { if (record.Field("NumEffBeams")?.Double < 0) row[key] = "User Defined"; continue; }
                if (x.Type == OverwriteType.Shared) { if (SharedValue(record, key) is { } shared) row[key] = N(shared); continue; }
                if (Array.Find(BeamLengths, y => y.Absolute == key) is { How: not null } l) { if (HasLength(record, l)) row[key] = v.Number == 1 ? "Yes" : "No"; continue; }
                if (key == "FixedCamber" && record.Field("CalculateCamber")?.Items is not [{ Number: 0 }]) continue;
                if (key is "za" or "zs" && record.Field(key + "ProgDet")?.Number != -1) continue;
                var old = EdbEdits.OlderBeam(record);
                // ETABS 20.1's floor is the user's with its sign turned, its least composite action when it is not the preferences' own.
                if (old && EdbEdits.PlainNumber(v) && (key is "FloorWidth" or "FloorLength" && v.Double >= 0 || key == "MinPCCPercent" && Math.Abs(v.Double * 100 - LeastComposite()) < 1e-6)) continue;
                if (x.Form == OverwriteForm.Own) { if (v.Items is [{ } inner, ..]) v = inner; else if (!old || !EdbEdits.PlainNumber(v) || v.Number == 0 && v.Double == 0) continue; }
                var number = v.Kind == RecordLayouts.Kind.Double ? v.Double : v.Number;
                var programs = x.Form == OverwriteForm.Turned && number >= 0 && !(old && EdbEdits.OlderUsers(x, number)); // the program's own value: shown in blue in its form, no overwrite
                if (x.Form == OverwriteForm.Turned || old && x.Form == OverwriteForm.Own) number = Math.Abs(number);
                var text = x.Type switch
                {
                    OverwriteType.YesNo => x.Form == OverwriteForm.Turned ? number == 2 ? "Yes" : "No" : number == 1 ? "Yes" : "No",
                    OverwriteType.Is => N(number) == x.List[0] ? "Yes" : "No",
                    OverwriteType.FrameType or OverwriteType.Choice => ListOf(table, x) is var list && number >= 1 && number <= list.Length ? list[(int)number - 1] : "",
                    OverwriteType.Deck => number >= 1 && number <= shells.Count ? shells[(int)number - 1] : "",
                    OverwriteType.Bar => number >= 1 && number <= rebars.Count ? rebars[(int)number - 1] : "",
                    OverwriteType.Direction => number is 0 or 1 ? x.List[(int)number] : "",
                    OverwriteType.Section => number >= 1 && number <= frameSections.Count ? frameSections[(int)number - 1] : "",
                    _ => N(number),
                };
                if (programs) { if (text.Length > 0 && (x.Type != OverwriteType.YesNo || key == "RBSCapDes")) own.Add(key + "=" + text); continue; }
                if (text is "" or "Program Determined" || x.Form == OverwriteForm.Plain && (x.Key == "CompSteelGirder" ? text == "Yes" : text is "No" or "0" && key is not ("za" or "zs"))) { if (text is not ("" or "Program Determined")) own.Add(key + "=" + text); continue; }
                row[key] = text;
            }
            foreach (var part in new[] { "Depth", "Width" }) if (!row.ContainsKey("Res" + part)) foreach (var end in new[] { "Max", "Min" }) if (row.Remove(end + part, out var limit)) own.Add(end + part + "=" + limit);
            if (row.Count > 0) AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [table] = [row] });
            DesignedKeep(frame.Field("Guid")?.Text, a.Section, table, own);
        }

        /// <summary>A frame's bracing and stud sections (EdbBracing).</summary>
        void PutBracing(LineAssign a, Value frame)
        {
            if (!program.StartsWith("ETABS", StringComparison.Ordinal)) return; // ETABS itself
            double Length()
            {
                var ends = frame.Items![EdbEdits.FJointsAt].Items!.Select(j => Records(s4!, 0)[(int)j.Number - 1]).ToList();
                return Math.Sqrt(new[] { "X", "Y", "Z" }.Sum(k => Math.Pow(ends[1].Field(k)!.Double - ends[0].Field(k)!.Double, 2)));
            }
            if (EdbBracing.Read(frame, EdbEdits.CompositeOverwriteOf(s8, frame, false), Length) is { Count: > 0 } rows) AssignTables.Set(a, rows);
        }

        /// <summary>Whether a composite beam's length is the user's: Length Specified, 3 for construction and turned for service, 2 for those of axial force.</summary>
        static bool HasLength(Value beam, (string How, string Absolute, string Length, string Ratio, string Place, int Specified) of) => beam.Field(of.How)?.Number == of.Specified;

        /// <summary>The number of a table's field whose place it shares with another, when the record's says it is this one's.</summary>
        static double? SharedValue(Value beam, string key)
        {
            if (key == "DrivingForce") return beam.Field("VibCriterion")?.Items is [{ Number: 1 or 5 } criterion, ..] && beam.Field(criterion.Number == 5 ? RunningForce : WalkingForce)?.Items is [{ } force, ..] ? force.Double : null;
            return Array.Find(BeamLengths, x => x.Length == key || x.Ratio == key) is { How: not null } of && HasLength(beam, of) && beam.Field(of.Absolute)!.Number == 1 == (of.Length == key) ? beam.Field(of.Place)!.Double : null;
        }

        /// <summary>An area's concrete shell design overwrites: the user's covers with their sign turned, shear design -2 Yes and -1 No (S3, 2026-12-30),
        /// the design section by its place and the number of layers with their sign turned too (UL3, 2026-12-31).</summary>
        void PutShellOverwrites(StructuralModel model, AreaAssign a, Value shell)
        {
            if (!program.StartsWith("ETABS", StringComparison.Ordinal) || EdbEdits.ShellDesignOf(shell) is not { } d) return; // ETABS itself
            var row = new Dictionary<string, string>();
            foreach (var key in AssignTables.ShellPlaced[..4]) if (d.Field(key)!.Double < 0) row[key] = N(-d.Field(key)!.Double);
            if (d.Field("CShrDes")!.Number is (-1 or -2) and var shear) row["CShrDes"] = shear == -2 ? "Yes" : "No";
            if (d.Field("DesignSect")!.Number is < 0 and var at && -at <= shells.Count) row["DesignSect"] = shells[(int)-at - 1];
            if (d.Field("LongBarLayer")!.Number is < 0 and var layers) row["LongBarLayer"] = N(-layers);
            // The covers, layers and section the program took itself are kept for the form, as a frame's are (20 mm and 2 layers on S2, F58, 2027-01-02).
            var own = AssignTables.ShellPlaced[..4].Where(k => d.Field(k)!.Double > 0).Select(k => k + "=" + N(d.Field(k)!.Double)).ToList();
            if (d.Field("LongBarLayer")!.Number is > 0 and var its) own.Add("LongBarLayer=" + N(its));
            DesignedKeep(shell.Field("Guid")?.Text, a.Section, AssignTables.ShellOverwrites + ProgramForms.Code(model, "shell"), own);
            if (row.Count > 0) AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [AssignTables.ShellOverwrites + ProgramForms.Code(model, "shell")] = [row] });
        }

        /// <summary>A slab's design overwrites (Finite Element Based), when it has any.</summary>
        void PutSlabOverwrites(AreaAssign a, Value shell)
        {
            var safe = program.StartsWith("SAFE", StringComparison.Ordinal);
            if (!safe && (!program.StartsWith("ETABS", StringComparison.Ordinal) || shell is not { Format: 30 } and not { Format: 28 or 29, Items.Count: 164 }) || SlabOverwritesShift(shell) is not { } by) return; // ETABS itself: 20.3 (28) and 22 (29) have 30's places (F4, 2027-01-02)
            var f = shell.Items!;
            var pair = BitConverter.DoubleToInt64Bits(f[SlabCoverPair + by].Double);
            var (material, own) = ((int)(pair & 0xFFFFFFFF), (int)(pair >> 32) == 1);
            var row = new Dictionary<string, string>();
            if (material > 0 && Material(material) is { Length: > 0 } name) row["RebarMat"] = name;
            if (own)
            {
                row["CoverType"] = "User Specified";
                foreach (var x in SlabOverwrites.Where(x => x.Key.EndsWith("Cov", StringComparison.Ordinal))) row[x.Key] = N(f[x.At + by].Double);
            }
            if (f[116 + by].Double is not (0 or 1)) row["LLRF"] = N(f[116 + by].Double);
            if (f[118 + by].Number == 0) row["DoDesign"] = "No";
            if (f[119 + by].Number == 1) row["IgnorePT"] = "Yes";
            if (row.Count > 0) AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [ProgramForms.SlabOverwrites] = [row] });
        }
    }
}

public sealed partial class EdbEdits
{
    internal const int FKindAt = FKind, FJointsAt = FJoints, ColumnKindNumber = ColumnKind;

    internal static Value? FrameDesignOf(Value frame) => FrameDesign(frame) is { Items.Count: > 26 } d ? d : null;

    /// <summary>A composite beam's record of ETABS 22.0 to 22.4 (formats 17 to 21; 20.1's format 16 has five of them: two added loads, the floor's length and width with a turned sign, and the least composite action): it keeps the user's value as it is, where 23.2 turns its sign, and an added
    /// load as a plain number. ETABS 23.2's own export of such files says so (older-values, 2027-01-02): force composite, a stud of 57.2 kN, added loads.</summary>
    internal static bool OlderBeam(Value record) => record.Class == "CompositeOverwrite" && (record.FileFormat ?? record.Format) is >= 16 and < 22;

    internal static bool PlainNumber(Value v) => v.Items is null && v.Kind is Kind.Double or Kind.Int32 or Kind.Byte;

    /// <summary>Whether a number an older beam keeps with its sign unturned is the user's: a choice past the first, or a size or load above 0.</summary>
    internal static bool OlderUsers(DesignOverwrite x, double number) => x.Key != "Bracing" && (x.Type == OverwriteType.Choice ? number > 1 : x.Type == OverwriteType.Number && number > 0);

    /// <summary>A frame's overwrites: each one given is the user's; any other goes back to the program, which works its own out
    /// again.</summary>
    internal void SetFrameOverwrites(string frame, string kind, IReadOnlyDictionary<string, double> values, EdbModel.OverwriteNamesOf names)
    {
        var record = Find(List(ObjectsSection, FrameList, "frames"), FName, frame, "frame", "Frame", 17);
        var d = kind == EdbModel.SteelOverwrites ? SteelDesignOf(record) ?? NewSteelDesign(frame, record)
            : kind == EdbModel.CompositeBeamOverwrites ? CompositeDesign(frame, record, false) : kind == EdbModel.CompositeColumnOverwrites ? CompositeDesign(frame, record, true)
            : FrameDesign(record) ?? NewFrameDesign(frame, record);
        long SectionNumber(double place) => (Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? []).FindIndex(s => s.Field("Name")?.Text == names.Sections[(int)place - 1]) is >= 0 and var at
            ? at + 1 : throw Refused($"the design section {names.Sections[(int)place - 1]}, which the file has not");
        long DeckNumber(double place) => (Model.Section(PropertiesSection).Field("Shells")?.Items ?? []).FindIndex(s => s.Field("Name")?.Text == names.Decks[(int)place - 1]) is >= 0 and var at
            ? at + 1 : throw Refused($"the deck {names.Decks[(int)place - 1]}, which the file has not");
        long BarNumber(double place) => EdbModel.PreferenceNames(Model, EdbModel.Pref.Bar).IndexOf(names.Bars[(int)place - 1]) is >= 0 and var at ? at + 1 : throw Refused($"the bar size {names.Bars[(int)place - 1]}, which the file has not");
        foreach (var x in EdbModel.OverwritesOf(kind).Where(x => x.Type is not (OverwriteType.UserDefined or OverwriteType.Shared)))
        {
            var given = values.TryGetValue(x.Key, out var user);
            if (x.Of(d) is not { } v) { if (!given && OlderBeam(d)) continue; throw NoTemplate($"frame {frame}'s {x.Key} overwrite"); }
            if (given && x.Type == OverwriteType.Section) user = SectionNumber(user);
            if (given && x.Type == OverwriteType.Deck) user = DeckNumber(user);
            if (given && x.Type == OverwriteType.Bar) user = BarNumber(user);
            var changed = false;
            var old = OlderBeam(d);
            if (x.Form == OverwriteForm.Own && old && PlainNumber(v))
            {
                var now = v.Kind == Kind.Double ? v.Double : v.Number;
                var to = x.Key is "FloorWidth" or "FloorLength" ? given ? -user : Math.Abs(now) : given ? user
                    : x.Key == "MinPCCPercent" ? EdbModel.PreferenceWords(Model, "composite").Find(w => w.Word == "MIN%COMPOSITE").Value is { } least && E2kText.TryNumber(least, out var percent) ? percent / 100 : now : 0;
                changed = to != now;
                if (changed) { if (v.Kind == Kind.Double) SetDouble(v, to); else v.Number = (long)to; }
            }
            else if (old && x.Form == OverwriteForm.Turned && x.Type is (OverwriteType.Number or OverwriteType.Choice) && x.Key != "Bracing")
            {
                var now = v.Kind == Kind.Double ? v.Double : v.Number;
                var to = given ? user : OlderUsers(x, now) ? x.Type == OverwriteType.Choice ? 1 : 0 : now;
                changed = to != now;
                if (changed) { if (v.Kind == Kind.Double) SetDouble(v, to); else v.Number = (long)to; }
            }
            else if (x.Form == OverwriteForm.Own)
            {
                if (!given) { changed = v.Items is not null; v.Items = null; }
                else
                {
                    var inner = v.Items is [{ } had] ? had : OwnValue(x.Field!, kind);
                    changed = v.Items is null || (inner.Kind == Kind.Double ? inner.Double : inner.Number) != user;
                    if (inner.Kind == Kind.Double) SetDouble(inner, user); else inner.Number = (long)user;
                    v.Items = [inner];
                }
            }
            else
            {
                var whole = v.Kind != Kind.Double;
                if (whole == (x.Type == OverwriteType.Number)) throw NoTemplate($"frame {frame}'s {x.Key} overwrite of the shape the saves have");
                var now = whole ? v.Number : v.Double;
                double to;
                if (x.Type == OverwriteType.Is) to = given && user == 1 ? E2kText.TryNumber(x.List[0], out var is_) ? is_ : now : E2kText.TryNumber(x.List[0], out var was) && now == was ? 1 : now;
                else if (x.Form == OverwriteForm.Plain) to = given ? user : x.Key is "CompSteelGirder" or "BracingC" or "L22C" or "L22" || x.Key[0] == 'L' && x.Key[1] is 'x' or 'y' or 'z' ? 1 : x.Key is "za" or "zs" || x.Key[..3] is "Max" or "Min" ? now : 0;
                // Left to the program: a design section is the frame's own; a choice of a concrete frame keeps the number it had; the rest
                // are what ETABS gave a frame with no overwrite, until it works its own out.
                else to = given ? -user : now >= 0 ? now : x.Key == "Bracing" ? -1 : x.Type == OverwriteType.Section ? record.Items![FSection].Number
                    : x.Field is not null ? DefaultOverwrite(kind, x, record) : whole && x.Type != OverwriteType.FrameType ? -now : x.Millimetres ? x.Own / MillimetresPerUnit() : x.Own;
                changed = to != now;
                if (changed) { if (whole) v.Number = (long)to; else SetDouble(v, to); }
            }
            if (kind == EdbModel.CompositeColumnOverwrites && Array.IndexOf(EdbModel.KeptTwice, x.Key) >= 0) SetDouble(d.Field(x.Key + "2")!, v.Double);
            if (kind == EdbModel.ConcreteColumnOverwrites && x.At is >= 55 and <= 57) SetDouble(d.Items![EdbModel.ConcreteKeptTwice + x.At - 55], v.Double);
            if (given && x.Key is ("NumEffBeams" or "BeamSpacing")) d.Field("NeffCondition")!.Number = x.Key == "NumEffBeams" ? 2 : 1;
            if (changed && !x.Proven) NoSaveShows($"frame {frame}'s design overwrite {x.Key}");
        }
        Changed();
    }

    // The records of a frame with no overwrite, by design: the seeds of records-etabs.txt.
    static string OverwriteSeed(string kind) => kind == EdbModel.SteelOverwrites ? "SteelFrameDesign@1" : kind == EdbModel.CompositeBeamOverwrites ? "CompositeOverwrite@26" : "CompositeColumnData@4";

    double DefaultOverwrite(string kind, DesignOverwrite x, Value frame)
    {
        // A steel frame's absolute deflection limits are its length over the ratio's own limit (OW00's frame 5: 35 over 120, 360 and 240).
        if (kind == EdbModel.SteelOverwrites && x.Key.EndsWith("Abs", StringComparison.Ordinal))
            return LengthOf(frame) / DefaultOverwrite(kind, Array.Find(EdbModel.OverwritesOf(kind), y => y.Key == x.Key[..^3] + "Rat")!, frame);
        var seed = SeedRecord(OverwriteSeed(kind), "frame");
        var v = x.Of(kind == EdbModel.SteelOverwrites ? SteelRecord(seed)! : seed)!;
        return v.Kind == Kind.Double ? v.Double : v.Number;
    }

    /// <summary>An item the Engine keeps and the file cannot: the save's note says so.</summary>
    internal void SayNotInFile(string what) => NoSaveShows($"{what}: the program's own file has no place for it, so it goes into the file's Comments and Log, where the program does not read it: the Engine does, and puts it into the program at its Run; set it in the program too when you design there yourself");

    /// <summary>The same for overwrites, each kind with its own reason: the program loses a slab width itself (OV03 to OV06: its table took
    /// four and its own save of them held none), and makes the counts from tables of its own.</summary>
    internal void SayNotInFile(string what, IEnumerable<(string Key, string Value)> items)
    {
        foreach (var why in items.GroupBy(x => x.Key.StartsWith("Deck", StringComparison.Ordinal) ? "the program's own save drops it, so it goes into the file's Comments and Log, where the program does not read it: the Engine does, and puts it into the program at each Run; set it in the program each time you design there yourself"
            : x.Key == "NumAddSections" || x.Key.Contains("Braces", StringComparison.Ordinal) ? "the program counts it itself from the bracing and stud section tables" : ""))
        {
            var said = $"{what} {string.Join(", ", why.Select(x => $"{x.Key} {x.Value}"))}";
            if (why.Key.Length == 0) SayNotInFile(said); else NoSaveShows($"{said}: {why.Key}");
        }
    }

    /// <summary>The distance between a frame's ends, in the file's length unit.</summary>
    double LengthOf(Value frame)
    {
        var joints = List(ObjectsSection, 0, "joints");
        var ends = frame.Items![FJoints].Items!.Select(j => joints[(int)j.Number - 1]).ToList();
        double Along(string axis) => ends[1].Field(axis)!.Double - ends[0].Field(axis)!.Double;
        return Math.Sqrt(Math.Pow(Along("X"), 2) + Math.Pow(Along("Y"), 2) + Math.Pow(Along("Z"), 2));
    }

    /// <summary>The value an overwrite that is there only when it is the user's holds: a byte for Yes and No, a number of a list,
    /// or a number. From the record's own layout.</summary>
    static Value OwnValue(string field, string kind) => new()
    {
        Kind = Array.Find(EdbModel.OverwritesOf(kind), x => x.Field == field && x.Type is not (OverwriteType.UserDefined or OverwriteType.Shared))!.Type switch { OverwriteType.YesNo or OverwriteType.Direction => Kind.Byte, OverwriteType.Number => Kind.Double, _ => Kind.Int32 },
    };

    const string SteelDesignHolder = "62D90D52-DE5C-423A-A7B1-ED30A2599826", SteelDesignRecord = "C7CA06FE-8519-42D1-B95F-15CF00FFCF38";
    const int CompositeBeamProcedure = 3, CompositeColumnProcedure = 13, SteelProcedure = 1;

    static Value? SteelRecord(Value holder) => holder.Items is not { } f ? null : f.FirstOrDefault(v => SteelDesignRecord.Equals(v.Class, StringComparison.OrdinalIgnoreCase) && v.Format is 2 or 3) ?? f.Select(SteelRecord).FirstOrDefault(v => v is not null);

    /// <summary>A frame's steel design record, in its auto mesh record as the concrete one is (OW00), or null.</summary>
    internal static Value? SteelDesignOf(Value frame) =>
        frame.Field("AutoMesh") is { Items: { Count: > 11 } mesh } && SteelDesignHolder.Equals(mesh[11].Class, StringComparison.OrdinalIgnoreCase) ? SteelRecord(mesh[11]) : null;

    Value NewSteelDesign(string frame, Value record)
    {
        if (IsSafe20 || record.Field("AutoMesh")?.Items is not { Count: > 11 } mesh || mesh[11].Class != RecordReader.NothingObject || Math.Abs(record.Items![FDesignProcedure].Number) != SteelProcedure)
            throw NoTemplate($"frame {frame}'s steel design record (the frame is not designed as steel in the file)");
        mesh[11] = Named(Fresh(SeedRecord("SteelFrameDesign@1", "frame")), mesh[11].Name);
        var d = SteelDesignOf(record)!;
        d.Field("DesignSect")!.Number = record.Items[FSection].Number;
        foreach (var x in EdbModel.OverwritesOf(EdbModel.SteelOverwrites).Where(x => x.Key.EndsWith("Abs", StringComparison.Ordinal))) SetDouble(x.Of(d)!, DefaultOverwrite(EdbModel.SteelOverwrites, x, record));
        NoSaveShows($"design overwrites of frame {frame}, which had no design record of its own");
        return d;
    }

    /// <summary>The design sections the frames' design records hold: a number of the section list, turned when it is the user's.</summary>
    IEnumerable<Value> DesignSectionNumbers()
    {
        foreach (var f in List(ObjectsSection, FrameList, "frames"))
        {
            if (FrameDesign(f) is { } d && d.Items![8].Kind == Kind.Int32) yield return d.Items[8];
            if (SteelDesignOf(f)?.Field("DesignSect") is { } s) yield return s;
        }
        foreach (var column in new[] { false, true })
            foreach (var o in CompositeList(Model.Section(DesignSection), column)?.Items ?? [])
            {
                if (o.Field("DesignSect") is { } s) yield return s;
                if (o.Field("BottomTeeSection") is { } t) yield return t;
            }
    }

    /// <summary>The decks composite beams' overwrites name, by their place in the slab and wall properties (OV03, 2026-12-24).</summary>
    IEnumerable<(Value Beam, Value Place)> OverwriteDecks() =>
        from beam in CompositeList(Model.Section(DesignSection), false)?.Items ?? [] from side in new[] { "DeckLeft", "DeckRight" }
        where beam.Field(side)?.Items is { Count: > 0 } select (beam, beam.Field(side)!.Items![0]);

    /// <summary>The materials piers' and spandrels' overwrites name, a user's with the sign turned (OV01 and OV02, 2026-12-24).</summary>
    List<Value> OverwriteMaterials()
    {
        var design = Model.Section(DesignSection);
        return [.. PierOverwrites(design).Where(w => w.Items!.Count > 66).Select(w => w.Items![66]), .. SpandrelOverwrites(design).Select(w => w.Field("Material")).OfType<Value>()];
    }

    /// <summary>A new frame copied from another has none of its design overwrites.</summary>
    static void NoOverwrites(Value frame)
    {
        if (frame.Format != 17 || frame.Items is not { Count: > 12 } f || frame.Field("AutoMesh")?.Items is not { Count: > 11 } mesh) return;
        var (concrete, steel) = (FrameDesignOf(frame), SteelDesignOf(frame));
        bool Has(Value? d, string kind) => d is not null && EdbModel.OverwritesOf(kind).Any(x => x.Of(d) is { } v && (v.Kind == Kind.Double ? v.Double : v.Number) < 0);
        // Nor its bracing, which is beside its steel design and in it.
        var at = f.FindIndex(v => v.Name == "LateralBrace");
        var braced = at >= 0 && f[at].Items is not null;
        if (braced) f[at] = new Value { Kind = f[at].Kind, Name = f[at].Name };
        if (Has(concrete, EdbModel.ConcreteBeamOverwrites) || Has(steel, EdbModel.SteelOverwrites) || steel is not null && braced) mesh[11] = new Value { Kind = mesh[11].Kind, Name = mesh[11].Name, Class = RecordReader.NothingObject };
        if (Math.Abs(f[FDesignProcedure].Number) is CompositeBeamProcedure or CompositeColumnProcedure && f[12].Kind == Kind.Double) SetDouble(f[12], 0);
    }

    /// <summary>A new slab copied from another has none of its design overwrites either (run copy, single changes 2026-12-23).</summary>
    static void NoSlabOverwrites(Value shell)
    {
        if (EdbModel.SlabOverwritesShift(shell) is not { } by) return;
        var f = shell.Items!;
        SetDouble(f[EdbModel.SlabCoverPair + by], 0);
        SetDouble(f[116 + by], 1);
        (f[118 + by].Number, f[119 + by].Number) = (1, 0);
    }

    /// <summary>A composite frame's place (from 1) in its design's list of overwrites: the low half of the frame's field 12.</summary>
    static int CompositePlace(Value frame) => (int)(BitConverter.DoubleToInt64Bits(frame.Items![12].Double) & 0xFFFFFFFF);

    static Value? CompositeList(Value design, bool column) => column ? design.Field("CompositeColumnOverwrites") : design.Field("Composite")?.Field("Overwrites");

    /// <summary>A composite beam's or column's overwrites, in the design section's list, or null.</summary>
    internal static Value? CompositeOverwriteOf(Value design, Value frame, bool column) =>
        frame.Items is { Count: > 12 } f && f[12].Kind == Kind.Double && Math.Abs(f[FDesignProcedure].Number) == (column ? CompositeColumnProcedure : CompositeBeamProcedure)
            && CompositeList(design, column)?.Items is { } list && CompositePlace(frame) is >= 1 and var p && p <= list.Count && list[p - 1].Class == (column ? "CompositeColumnData" : "CompositeOverwrite") ? list[p - 1] : null;

    /// <summary>ETABS makes every composite beam's overwrites anew, the user's own lost, when one composite beam has none (a beam copied from
    /// a composite one in a 22.5 file, 2027-01-02; no file ETABS saved has both). So where the file has the list, a new beam the program chose composite
    /// design for starts as steel, which is what ETABS chooses for a beam outside a filled deck or with fixed ends; it chooses again itself.</summary>
    internal List<string> BeamsOutsideTheCompositeList()
    {
        if (IsSafeFile || CompositeList(Model.Section(DesignSection), false)?.Items is not { Count: > 0 }) return [];
        var changed = new List<string>();
        foreach (var f in List(ObjectsSection, FrameList, "frames"))
            if (f.Items is { Count: > 12 } v && v[FDesignProcedure].Number == CompositeBeamProcedure && v[12].Kind == Kind.Double && CompositePlace(f) == 0)
            {
                v[FDesignProcedure].Number = SteelProcedure;
                changed.Add(v[FName].Text);
            }
        if (changed.Count > 0) Changed();
        return changed;
    }

    Value CompositeDesign(string frame, Value record, bool column)
    {
        var what = column ? "composite column" : "composite beam";
        if (Math.Abs(record.Items![FDesignProcedure].Number) != (column ? CompositeColumnProcedure : CompositeBeamProcedure)) throw NoTemplate($"frame {frame}'s {what} design (the frame is not designed as one in the file)");
        var holder = CompositeList(Model.Section(DesignSection), column) ?? throw NoTemplate($"the list of {what} overwrites of ETABS 23.2's file"); // ETABS itself
        var list = holder.Items ??= [];
        if (CompositeOverwriteOf(Model.Section(DesignSection), record, column) is { } has)
            return has; // its place in a list of several is as the number says (TB, 13 beams, 2026-12-31)
        var made = Fresh(SeedRecord(OverwriteSeed(column ? EdbModel.CompositeColumnOverwrites : EdbModel.CompositeBeamOverwrites), "frame"));
        made.Field("DesignSect")!.Number = record.Items[FSection].Number;
        // The seed's depth and width limits, 44 and 18 in, in the file's length unit.
        var inch = 0.0254 / (ModelUnits.LengthM(EdbModel.LengthUnits.ElementAtOrDefault((int)Model.Section(1).Items![1].Items![1].Number) ?? "") ?? throw NoTemplate("the file's length unit"));
        if (!column) foreach (var key in new[] { "MaxDepth", "MaxWidth" }) SetDouble(made.Field(key)!, made.Field(key)!.Double * inch);
        list.Add(made);
        // The file says beside the list that there are overwrites, and whether the program's design envelopes follow them, one for
        // each: a new overwrite has none, so the old results go (design-small, 2026-12-24: 12 overwrites and no envelope).
        // A composite column's list has its own byte just before it: at 0 ETABS drops the whole list as it opens the file (DS02 and DS04,
        // 2026-12-31); at 1 in the saves that have overwrites (OW23 to OW46).
        if (column && Model.Section(DesignSection).Items is { } items && items.IndexOf(holder) is > 0 and var place && items[place - 1].Kind == Kind.Byte) items[place - 1].Number = 1;
        if (!column && Model.Section(DesignSection).Field("Composite") is { } composite)
        {
            (composite.Field("HasOverwrites")!.Number, composite.Field("HasEnvelopes")!.Number) = (1, 0);
            if (composite.Field("Results") is { } results) results.Number = 0;
            composite.Field("Envelopes")!.Items = null;
        }
        SetDouble(record.Items[12], BitConverter.Int64BitsToDouble((BitConverter.DoubleToInt64Bits(record.Items[12].Double) & ~0xFFFFFFFFL) | (uint)list.Count));
        NoSaveShows($"design overwrites of frame {frame}, which had no {what} design record of its own");
        return made;
    }

    const string ShellDesignHolder = "45fd7830-79d6-4613-8ba5-bbc84ba41b9b", ShellDesignRecord = "19f8b16d-8238-4c68-9c16-2ab5e4ecb4e3";

    /// <summary>The record of an area's concrete shell design overwrites, when the program has made one.</summary>
    internal static Value? ShellDesignOf(Value shell) => shell.Items?.LastOrDefault() is { Class: ShellDesignHolder, Items: [.., { Class: ShellDesignRecord } d] } ? d : null;

    /// <summary>An area's concrete shell design overwrites: a cover given, or shear design, is the user's (S3 of ETABS Ultimate 23.2,
    /// 2026-12-30); one left out goes back to the program, which works its own out again. An area's results of an earlier design go. The design section is
    /// the slab or wall property's place, minus when the user gave it, and so is the number of layers (UL3, 2026-12-31).</summary>
    internal void SetShellOverwrites(string area, IReadOnlyDictionary<string, double> values, string? section = null)
    {
        var given = section is null ? 0 : DefinitionAt(Model.Section(PropertiesSection).Field("Shells")?.Items ?? [], p => p.Field("Name")?.Text, section, "slab or wall property");
        var shells = List(ObjectsSection, ShellList, "areas");
        var shell = Find(shells, SName, area, "area", "Shell", 30);
        if (ShellDesignOf(shell) is not { } d)
        {
            // ETABS gives an area this record at its first save after the area was drawn; ours is what it wrote for the walls and slabs of S0.
            if (shell.Items![^1] is not { Kind: Kind.GuidRecord, Class: RecordReader.NothingObject } none) throw NoTemplate($"area {area}'s concrete shell design record of ETABS 23.2's file"); // ETABS itself
            static Value D(double n, string name) { var v = new Value { Kind = Kind.Double, Name = name, Bytes = new byte[8] }; SetDouble(v, n); return v; }
            Value G(string cls, string? name, params Value[] items) => new() { Kind = Kind.GuidRecord, Name = name, Class = cls, Format = 1, Items = [.. items] };
            var like = shells.Select(s => s.Items![^1]).FirstOrDefault(v => v.Class == ShellDesignHolder);
            var own = 20 / MillimetresPerUnit();
            d = G(ShellDesignRecord, null, Whole(1), Words("c1ca25e2-4591-4370-890e-7ee7cd7193b5", "Guid"), Whole(shells.IndexOf(shell) + 1, "Area"), Whole(shell.Items[SProperty].Number, "DesignSect"), Whole(2, "LongBarLayer"),
                D(own, "CoverTop1"), D(own, "CoverTop2"), D(own, "CoverBot1"), D(own, "CoverBot2"), Whole(1), Whole(2, "CShrDes"), new Value { Kind = Kind.List, Name = "Results" });
            shell.Items[^1] = like is not null ? G(ShellDesignHolder, none.Name, [.. like.Items![..^1].Select(Fresh), d]) : throw NoTemplate($"area {area}'s concrete shell design record (no area of the file has one yet)");
            NoSaveShows($"area {area}'s concrete shell design overwrites, which had no design record of its own");
        }
        // A record the program has not worked out yet names no area.
        if (d.Field("Area")!.Number == 0) (d.Field("Area")!.Number, d.Field("DesignSect")!.Number) = (shells.IndexOf(shell) + 1, shell.Items![SProperty].Number);
        foreach (var key in AssignTables.ShellPlaced[..4])
        {
            var v = d.Field(key)!;
            SetDouble(v, values.TryGetValue(key, out var cover) ? -cover : v.Double < 0 ? 20 / MillimetresPerUnit() : v.Double);
        }
        var shear = d.Field("CShrDes")!;
        shear.Number = values.TryGetValue("CShrDes", out var yes) ? yes == 1 ? -2 : -1 : 2;
        var (sect, layers) = (d.Field("DesignSect")!, d.Field("LongBarLayer")!);
        if (given > 0) sect.Number = -given; else if (sect.Number < 0) sect.Number = shell.Items![SProperty].Number;
        if (values.TryGetValue("LongBarLayer", out var number)) layers.Number = -(long)number; else if (layers.Number < 0) layers.Number = 2;
        DropShellResults();
        Changed();
    }

    /// <summary>A slab's design overwrites (PR00 to PR07: the cover type and rebar material in field 111, then the values).</summary>
    internal void SetSlabOverwrites(string area, IReadOnlyDictionary<string, double> values)
    {
        var shell = Find(List(ObjectsSection, ShellList, "areas"), SName, area, "area", "Shell", ShellFormat);
        var by = EdbModel.SlabOverwritesShift(shell) ?? throw NoTemplate($"area {area}'s design overwrites of the PR00 shape");
        var f = shell.Items!;
        if (IsSafe20) NotProven($"area {area}'s slab design overwrites"); else NotProvenIn227($"area {area}'s slab design overwrites");
        var pair = BitConverter.DoubleToInt64Bits(f[EdbModel.SlabCoverPair + by].Double);
        var material = (long)values.GetValueOrDefault("RebarMat");
        SetDouble(f[EdbModel.SlabCoverPair + by], BitConverter.Int64BitsToDouble(((long)values.GetValueOrDefault("CoverType") << 32) | material));
        foreach (var (key, at) in new[] { ("Dir1TopCov", 112), ("Dir1BotCov", 113), ("Dir2TopCov", 114), ("Dir2BotCov", 115) })
            if (values.TryGetValue(key, out var cover)) SetDouble(f[at + by], cover);
        SetDouble(f[116 + by], values.TryGetValue("LLRF", out var factor) ? factor : 1);
        f[118 + by].Number = values.TryGetValue("DoDesign", out var design) ? (long)design : 1;
        f[119 + by].Number = (long)values.GetValueOrDefault("IgnorePT");
        Changed();
    }
}

public static partial class EdbSave
{
    static EdbModel.OverwriteNamesOf MaterialNames(StructuralModel m) => new(m.Materials.Select(x => x.Name).ToList(), m.FrameSections.Select(x => x.Name).ToList(), m.ShellSections.Select(x => x.Name).ToList(), DefineTables.RebarSizes(m).Select(x => x.Name).ToList());

    /// <summary>An object's overwrite rows without what the Engine writes into the record: the rest is refused by its name.</summary>
    static Dictionary<string, string>? OverwritesNotWritten(string table, List<Dictionary<string, string>> rows)
    {
        var items = EdbModel.OverwritesOf(table);
        if (items.Length == 0 || rows is not [var row]) return rows.FirstOrDefault();
        var left = row.Where(kv => kv.Key != "Type" && kv.Value is { Length: > 0 } v && !v.Equals("Program Determined", StringComparison.OrdinalIgnoreCase)
            && !EdbModel.HasNoPlace(table, kv.Key) && !(EdbModel.OverwriteOf(table, kv.Key) is { } x && (x.Type != OverwriteType.FrameType || EdbModel.FrameTypesFor(table).Contains(v)))).ToDictionary(kv => kv.Key, kv => kv.Value);
        return left.Count > 0 ? left : null;
    }

    /// <summary>The overwrites that differ from the file's, on the frames and slabs it has and on those this save draws.</summary>
    static void OverwritePlan(StructuralModel was, StructuralModel now, Func<string, string, string?> frame, Func<string, string, string?> area, Action<string, Action<EdbEdits>> Do, Action<string> No, bool frames = true)
    {
        var wasLines = was.LineAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        var materials = MaterialNames(now);
        static string Say(Dictionary<string, double> v) => v.Count == 0 ? "the program's own" : string.Join(" ", v.Select(x => x.Key + " " + N(x.Value)));
        foreach (var a in frames ? now.LineAssigns : [])
            foreach (var kind in EdbModel.FrameOverwriteKinds)
            {
                var unknown = new List<string>();
                var to = EdbModel.OverwriteValues(a, kind, materials, unknown);
                if (unknown.Count > 0) No($"frame {a.Label} at {a.Story}: design overwrite {string.Join(", ", unknown)}");
                var (had, none) = (wasLines.GetValueOrDefault((a.Label, a.Story)), EdbModel.NoPlaceOverwrites(a, kind).ToList());
                if (none.Count > 0 && !none.SequenceEqual(had is null ? [] : EdbModel.NoPlaceOverwrites(had, kind)))
                    Do($"frame {a.Label} at {a.Story}: {kind[..^3].ToLowerInvariant()} with no known place", e => e.SayNotInFile($"frame {a.Label} at {a.Story}: the {kind[..^3].ToLowerInvariant()}", none));
                if (EdbModel.SameOverwrites(EdbModel.OverwriteValues(had, kind, materials), to)) continue;
                var (label, story) = (a.Label, a.Story);
                Do($"frame {label} at {story}: {kind[..^3].ToLowerInvariant()}, {Say(to)}", e => e.SetFrameOverwrites(frame(label, story) ?? throw new NotSupportedException($"frame {label} at {story}: its design overwrites (the frame was not made)"), kind, to, materials));
            }
        // Its bracing and stud sections, in its own records (EdbBracing). A steel frame's points and lengths go in together.
        foreach (var a in frames ? now.LineAssigns : [])
        {
            var old = wasLines.GetValueOrDefault((a.Label, a.Story));
            if ((a.Tables ?? []).Keys.Concat(old?.Tables?.Keys ?? Enumerable.Empty<string>()).All(t => !EdbBracing.Has(t))) continue;
            var lists = new Dictionary<string, List<EdbBracing.Part>>();
            var changed = new List<string>();
            foreach (var (table, _, _) in EdbBracing.Lists)
            {
                if (EdbBracing.Of(a, table) is not { } to) { No($"frame {a.Label} at {a.Story}: {table}"); continue; }
                var same = EdbBracing.Of(old, table) is { } had && EdbBracing.Same(had, to);
                if (!same) changed.Add($"{table}: {EdbBracing.Say(to)}");
                if (!same || table.StartsWith("Steel", StringComparison.Ordinal)) lists[table] = to;
            }
            if (!changed.Exists(c => c.StartsWith("Steel", StringComparison.Ordinal))) foreach (var t in lists.Keys.Where(t => t.StartsWith("Steel", StringComparison.Ordinal)).ToList()) lists.Remove(t);
            var (label, story) = (a.Label, a.Story);
            if (changed.Count > 0) Do($"frame {label} at {story}: {string.Join("; ", changed)}", e => e.SetBracing(frame(label, story) ?? throw new NotSupportedException($"frame {label} at {story}: its lateral bracing (the frame was not made)"), lists));
        }
        var wasAreas = was.AreaAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in now.AreaAssigns)
        {
            var unknown = new List<string>();
            var to = EdbModel.OverwriteValues(a, ProgramForms.SlabOverwrites, materials, unknown);
            if (unknown.Count > 0) No($"area {a.Label} at {a.Story}: design overwrite {string.Join(", ", unknown)}");
            var (label, story) = (a.Label, a.Story);
            var (section, had) = (ShellSectionOf(a), wasAreas.GetValueOrDefault((label, story)));
            if (section is not null && !now.ShellSections.Exists(x => x.Name == section)) { No($"area {label} at {story}: design section {section}, which is no slab or wall property of the model"); section = ShellSectionOf(had); }
            if (ShellValues(a, No) is var shell && (!EdbModel.SameOverwrites(ShellValues(had), shell) || section != ShellSectionOf(had)))
                Do($"area {label} at {story}: concrete shell design overwrites, {(section is null ? "" : $"design section {section} ")}{(section is null || shell.Count > 0 ? Say(shell) : "")}", e => e.SetShellOverwrites(area(label, story) ?? throw new NotSupportedException($"area {label} at {story}: its design overwrites (the area was not made)"), shell, section));
            if (EdbModel.SameOverwrites(EdbModel.OverwriteValues(wasAreas.GetValueOrDefault((label, story)), ProgramForms.SlabOverwrites, materials), to)) continue;
            Do($"area {label} at {story}: slab design overwrites, {Say(to)}", e => e.SetSlabOverwrites(area(label, story) ?? throw new NotSupportedException($"area {label} at {story}: its design overwrites (the area was not made)"), to));
        }
    }

    /// <summary>An area's concrete shell overwrites that go into its own record, as numbers; shear design 1 Yes, 0 No.</summary>
    static Dictionary<string, double> ShellValues(Assign? a, Action<string>? no = null)
    {
        var to = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (table, rows) in a?.Tables ?? [])
            if (rows is [var row, ..])
                foreach (var key in AssignTables.ShellPlaced.Where(k => k != "DesignSect" && AssignTables.HasShellPlace(table, k)))
                {
                    if (row.GetValueOrDefault(key) is not { Length: > 0 } text || text.Equals("Program Determined", StringComparison.OrdinalIgnoreCase)) continue;
                    if (key == "LongBarLayer")
                    {
                        // One and Two are how a file saved before 2026-12-31 may have it in its log; the form's 0 is the program's own.
                        if (text is "1" or "One") to[key] = 1; else if (text is "2" or "Two") to[key] = 2; else if (text != "0") no?.Invoke($"area design overwrite {key} {text}");
                        continue;
                    }
                    if (key == "CShrDes" ? text is "Yes" or "No" : E2kText.TryNumber(text, out var cover) && cover > 0) to[key] = key == "CShrDes" ? text == "Yes" ? 1 : 0 : E2kText.TryNumber(text, out var n) ? n : 0;
                    else no?.Invoke($"area design overwrite {key} {text}");
                }
        return to;
    }

    /// <summary>The design section of an area's concrete shell overwrites, or null when it is the program's own.</summary>
    static string? ShellSectionOf(Assign? a) => (a?.Tables ?? []).Where(t => t.Key.StartsWith(AssignTables.ShellOverwrites, StringComparison.OrdinalIgnoreCase)).Select(t => t.Value.FirstOrDefault()?.GetValueOrDefault("DesignSect"))
        .FirstOrDefault(v => v is { Length: > 0 } && !v.Equals("Program Determined", StringComparison.OrdinalIgnoreCase));

    /// <summary>The written file read back holds each object's overwrites as the Engine has them.</summary>
    static IEnumerable<string> OverwritesReadBack(StructuralModel back, StructuralModel target, bool frames = true)
    {
        var said = new List<string>();
        var materials = MaterialNames(target);
        void Check(string what, Assign mine, Assign? theirs, string kind)
        {
            var (ours, file) = (EdbModel.OverwriteValues(mine, kind, materials), EdbModel.OverwriteValues(theirs, kind, materials));
            if (!EdbModel.SameOverwrites(file, ours)) said.Add($"read back: {what} {kind.TrimEnd(' ', '-')} is {string.Join(" ", file)}, the Engine's {string.Join(" ", ours)}");
        }
        var lines = back.LineAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        // A distance ETABS keeps as a part of the length reads as one, so those are compared by their number and flanges alone.
        foreach (var a in frames ? target.LineAssigns.Where(a => (a.Tables ?? []).Keys.Any(EdbBracing.Has)) : [])
            foreach (var (table, _, _) in EdbBracing.Lists)
                if (EdbBracing.Of(a, table) is { } ours && EdbBracing.Of(lines.GetValueOrDefault((a.Label, a.Story)), table) is var file
                    && !(file is not null && (EdbBracing.Same(ours, file) || ours.Count == file.Count && ours.Zip(file).All(p => p.First.Absolute != p.Second.Absolute && p.First.Flange == p.Second.Flange || EdbBracing.Same([p.First], [p.Second])))))
                    said.Add($"read back: frame {a.Label} at {a.Story} {table} is {(file is null ? "not read" : EdbBracing.Say(file))}, the Engine's {EdbBracing.Say(ours)}");
        foreach (var a in frames ? target.LineAssigns : []) foreach (var kind in EdbModel.FrameOverwriteKinds) Check($"frame {a.Label} at {a.Story}", a, lines.GetValueOrDefault((a.Label, a.Story)), kind);
        var areas = back.AreaAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in target.AreaAssigns)
        {
            Check($"area {a.Label} at {a.Story}", a, areas.GetValueOrDefault((a.Label, a.Story)), ProgramForms.SlabOverwrites);
            if (ShellValues(a) is var ours && ShellValues(areas.GetValueOrDefault((a.Label, a.Story))) is var file && !EdbModel.SameOverwrites(file, ours))
                said.Add($"read back: area {a.Label} at {a.Story} concrete shell design overwrites are {string.Join(" ", file)}, the Engine's {string.Join(" ", ours)}");
            if (ShellSectionOf(a) is var section && ShellSectionOf(areas.GetValueOrDefault((a.Label, a.Story))) is var designed && section != designed && (section is null || target.ShellSections.Exists(x => x.Name == section)))
                said.Add($"read back: area {a.Label} at {a.Story} concrete shell design section is {designed ?? "the program's own"}, the Engine's {section ?? "the program's own"}");
        }
        foreach (var (kind, item) in new[] { ("slab", DesignChoices.StoriesItem), ("shell", DesignChoices.RequestsItem) })
            if (DesignChoices.Held(target, kind, item) is var wanted && DesignChoices.Held(back, kind, item) is var held && wanted != held) said.Add($"read back: {item} of the {kind} design {(held.Length > 0 ? held : "none")}, the Engine's {(wanted.Length > 0 ? wanted : "none")}");
        return said.Take(10);
    }
}
