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
internal enum OverwriteType { Number, YesNo, FrameType, CoverType, Material }

/// <summary>One overwrite: the program's table field, its place in the record, and whether an ETABS save has shown it.</summary>
internal sealed record DesignOverwrite(string Key, int At, OverwriteType Type = OverwriteType.Number, bool Proven = true);

public static partial class EdbModel
{
    internal const string ConcreteBeamOverwrites = "Concrete Beam Overwrites - ", ConcreteColumnOverwrites = "Concrete Column Overwrites - ";

    /// <summary>The overwrites of a concrete beam and of a concrete column.</summary>
    static readonly DesignOverwrite[] ConcreteFrameOverwrites =
    [
        new("FrameType", 9, OverwriteType.FrameType), new("LLRF", 14), new("LMajor", 15), new("LMinor", 16), new("KMajor", 17), new("KMinor", 18), new("CmMajor", 19), new("CmMinor", 20),
        new("DnsMajor", 21), new("DnsMinor", 22), new("DsMajor", 23), new("DsMinor", 24),
        // Seen only as the program's own, which follows the preferences: 2 is Yes and 1 is No. A user's is that number turned.
        new("MinEcc", 25, OverwriteType.YesNo, false), new("IgnorePu", 26, OverwriteType.YesNo, false),
    ];

    internal const int SlabCoverPair = 111;

    static readonly DesignOverwrite[] SlabOverwrites =
    [
        new("RebarMat", SlabCoverPair, OverwriteType.Material, false), new("CoverType", SlabCoverPair, OverwriteType.CoverType), new("Dir1TopCov", 112), new("Dir1BotCov", 113), new("Dir2TopCov", 114), new("Dir2BotCov", 115),
        new("LLRF", 116), new("DoDesign", 118, OverwriteType.YesNo), new("IgnorePT", 119, OverwriteType.YesNo),
    ];

    /// <summary>The overwrites an object table holds, or none when the Engine does not write that table.</summary>
    internal static DesignOverwrite[] OverwritesOf(string table) =>
        table.StartsWith(ConcreteBeamOverwrites, StringComparison.OrdinalIgnoreCase) || table.StartsWith(ConcreteColumnOverwrites, StringComparison.OrdinalIgnoreCase) ? ConcreteFrameOverwrites
        : table.Equals(ProgramForms.SlabOverwrites, StringComparison.OrdinalIgnoreCase) ? SlabOverwrites : [];

    // A code's frame types in the order of ETABS's own list, whose numbers the record holds from 1. ACI's 2, 3 and 4 are in PR00 to
    // PR05; its 1 is SAP2000's Sway Special too. AS 3600-2018 and BS 8110 have shorter lists of their own (PR06, PR07).
    static readonly string[] AciFrameTypes = ["Sway Special", "Sway Intermediate", "Sway Ordinary", "Non Sway"];
    static readonly Dictionary<string, string[]> FrameTypesOfCode = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ACI 318-08"] = AciFrameTypes, ["ACI 318-11"] = AciFrameTypes, ["ACI 318-14"] = AciFrameTypes, ["ACI 318-19"] = AciFrameTypes, ["ACI 318-25"] = AciFrameTypes, ["AS 3600-09"] = AciFrameTypes,
        ["AS 3600-2018"] = ["", "Sway Ordinary"], ["BS 8110-97"] = ["", "Non Sway"],
    };

    /// <summary>The choices the Engine can write for a code's frame type, in the program's order.</summary>
    internal static string[] FrameTypesFor(string table) => FrameTypesOfCode.GetValueOrDefault(table[(table.IndexOf(" - ", StringComparison.Ordinal) + 3)..]) ?? [];

    /// <summary>The start of the overwrite tables of each design the Engine writes.</summary>
    static readonly (string Kind, string Prefix)[] OverwriteTablesOfDesign = [("concrete", ConcreteBeamOverwrites), ("concrete", ConcreteColumnOverwrites)];

    /// <summary>Another code picked for a design that has overwrites: the file keeps them, at the same places, so the rows go under the
    /// new code's table, as its form shows them. A choice keeps its number in the list; one the new code's list lacks is left out.</summary>
    internal static void OverwritesFollowCode(StructuralModel m, string kind, string code)
    {
        if (m.Target != ProgramOptions.Etabs) return;
        foreach (var prefix in OverwriteTablesOfDesign.Where(x => x.Kind == kind).Select(x => x.Prefix))
        {
            if (!AssignTables.Tables.TryGetValue(prefix + code, out var known)) continue;
            foreach (var a in m.LineAssigns)
            {
                if (a.Tables?.Keys.FirstOrDefault(t => t.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) is not { } old || old.Equals(prefix + code, StringComparison.OrdinalIgnoreCase)) continue;
                var row = a.Tables[old][0].Where(kv => known.Fields.Any(f => f.Key == kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
                if (row.TryGetValue("FrameType", out var type) && Array.IndexOf(FrameTypesFor(old), type) is var at && at >= 0)
                    if (at < FrameTypesFor(prefix + code).Length && FrameTypesFor(prefix + code)[at].Length > 0) row["FrameType"] = FrameTypesFor(prefix + code)[at]; else row.Remove("FrameType");
                a.Tables.Remove(old);
                if (row.Count > 0) a.Tables[prefix + code] = [row];
                else if (a.Tables.Count == 0) a.Tables = null;
            }
        }
    }

    /// <summary>The lists of an overwrite table's fields that are picked, as the program has them, for the form.</summary>
    public static Dictionary<string, string[]> OverwriteChoices(string table) =>
        OverwritesOf(table).Where(x => x.Type is OverwriteType.YesNo or OverwriteType.CoverType or OverwriteType.FrameType).Select(x => (x.Key, List: x.Type switch
        {
            OverwriteType.CoverType => ["From Preferences", "User Specified"],
            OverwriteType.FrameType => FrameTypesFor(table).Where(t => t.Length > 0).Prepend("Program Determined").ToArray(),
            _ => x.Key == "DoDesign" ? ["Yes", "No"] : x.Key == "IgnorePT" ? ["No", "Yes"] : new[] { "Program Determined", "Yes", "No" },
        })).Where(x => x.List.Length > 1).ToDictionary(x => x.Key, x => x.List);

    static bool Unset(string text) => text.Length == 0 || text.Equals("Program Determined", StringComparison.OrdinalIgnoreCase);

    /// <summary>An object's overwrites by field, as numbers of the record; the items the file has no known place or number for in
    /// <paramref name="unknown"/>. A field left to the program is not in the list.</summary>
    internal static Dictionary<string, double> OverwriteValues(Assign? a, string prefix, IReadOnlyList<string> materials, List<string>? unknown = null)
    {
        var o = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (table, rows) in a?.Tables ?? [])
        {
            if (!table.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || rows is not [var row, ..]) continue;
            var items = OverwritesOf(table);
            foreach (var (key, value) in row)
            {
                var text = (value ?? "").Trim();
                if (Unset(text) || key is "Type" or "UniqueName") continue;
                var item = Array.Find(items, x => x.Key == key);
                double? number = item?.Type switch
                {
                    OverwriteType.Number when E2kText.TryNumber(text, out var d) && d >= 0 => d,
                    OverwriteType.YesNo when text is "Yes" or "No" => prefix == ProgramForms.SlabOverwrites ? text == "Yes" ? 1 : 0 : text == "Yes" ? 2 : 1,
                    OverwriteType.FrameType when Array.IndexOf(FrameTypesFor(table), text) is >= 0 and var at => at + 1,
                    OverwriteType.CoverType when text is "From Preferences" or "User Specified" => text == "User Specified" ? 1 : 0,
                    OverwriteType.Material when materials.ToList().IndexOf(text) is >= 0 and var m => m + 1,
                    _ => null,
                };
                if (number is not { } n) { unknown?.Add($"{key} {text}"); continue; }
                if (!IsProgramsOwn(prefix, key, n)) o[key] = n;
            }
            // A cover is the slab's own only with User Specified; the file keeps the numbers beside From Preferences too.
            if (prefix == ProgramForms.SlabOverwrites && !o.ContainsKey("CoverType")) foreach (var k in o.Keys.Where(k => k.EndsWith("Cov", StringComparison.Ordinal)).ToList()) o.Remove(k);
        }
        return o;
    }

    /// <summary>What a slab and a frame have with no overwrite: a factor of 0 for a frame, 1 for a slab, designed, tendons counted.</summary>
    static bool IsProgramsOwn(string prefix, string key, double n) => prefix != ProgramForms.SlabOverwrites ? n == 0
        : key switch { "LLRF" => n is 1 or 0, "DoDesign" => n == 1, "IgnorePT" or "CoverType" => n == 0, _ => false };

    /// <summary>Whether the file's overwrites are the Engine's. A slab cover the Engine gives no value for stays as the file has it.</summary>
    internal static bool SameOverwrites(Dictionary<string, double> file, Dictionary<string, double> ours) =>
        file.Keys.All(k => ours.ContainsKey(k) || k.EndsWith("Cov", StringComparison.Ordinal) && ours.ContainsKey("CoverType")) && ours.All(x => file.TryGetValue(x.Key, out var y) && Math.Abs(x.Value - y) <= 1e-9 * Math.Max(1, Math.Abs(y)));

    /// <summary>The kinds of overwrite tables: the start of the table's name, the same for every code.</summary>
    internal static readonly string[] FrameOverwriteKinds = [ConcreteBeamOverwrites, ConcreteColumnOverwrites];

    internal sealed partial class Writer
    {
        /// <summary>The overwrites a frame's concrete design record holds, as the row of the model's own code.</summary>
        void PutFrameOverwrites(StructuralModel model, LineAssign a, Value frame)
        {
            if (!program.StartsWith("ETABS", StringComparison.Ordinal) || EdbEdits.FrameDesignOf(frame) is not { Items: { } d }) return; // ETABS itself
            var column = frame.Items![EdbEdits.FKindAt].Number == EdbEdits.ColumnKindNumber;
            var table = (column ? ConcreteColumnOverwrites : ConcreteBeamOverwrites) + ProgramForms.Code(model, "concrete");
            if (!AssignTables.Tables.TryGetValue(table, out var known)) return;
            var row = new Dictionary<string, string>();
            foreach (var x in ConcreteFrameOverwrites)
            {
                var v = d[x.At];
                var number = v.Kind == Kind.Double ? v.Double : v.Number;
                if (number >= 0 || !known.Fields.Any(f => f.Key == x.Key)) continue;
                var types = FrameTypesFor(table);
                var text = x.Type switch { OverwriteType.YesNo => number == -2 ? "Yes" : "No", OverwriteType.FrameType => -number <= types.Length ? types[(int)-number - 1] : "", _ => N(-number) };
                if (text.Length > 0) row[x.Key] = text;
            }
            if (row.Count > 0) AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [table] = [row] });
        }

        /// <summary>A slab's design overwrites (Finite Element Based), when it has any.</summary>
        void PutSlabOverwrites(AreaAssign a, Value shell)
        {
            if (!program.StartsWith("ETABS", StringComparison.Ordinal) || shell is not { Class: "Shell", Format: 30, Items: { Count: > 119 } f } || f[SlabCoverPair].Kind != Kind.Double) return; // ETABS itself
            var pair = BitConverter.DoubleToInt64Bits(f[SlabCoverPair].Double);
            var (material, own) = ((int)(pair & 0xFFFFFFFF), (int)(pair >> 32) == 1);
            var row = new Dictionary<string, string>();
            if (material > 0 && Material(material) is { Length: > 0 } name) row["RebarMat"] = name;
            if (own)
            {
                row["CoverType"] = "User Specified";
                foreach (var x in SlabOverwrites.Where(x => x.Key.EndsWith("Cov", StringComparison.Ordinal))) row[x.Key] = N(f[x.At].Double);
            }
            if (f[116].Double is not (0 or 1)) row["LLRF"] = N(f[116].Double);
            if (f[118].Number == 0) row["DoDesign"] = "No";
            if (f[119].Number == 1) row["IgnorePT"] = "Yes";
            if (row.Count > 0) AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [ProgramForms.SlabOverwrites] = [row] });
        }
    }
}

public sealed partial class EdbEdits
{
    internal const int FKindAt = FKind, ColumnKindNumber = ColumnKind;

    internal static Value? FrameDesignOf(Value frame) => FrameDesign(frame) is { Items.Count: > 26 } d ? d : null;

    /// <summary>A frame's concrete overwrites: each one given is the user's (its sign turned); any other goes back to the program,
    /// which works its own out again.</summary>
    internal void SetFrameOverwrites(string frame, string table, IReadOnlyDictionary<string, double> values)
    {
        var record = Find(List(ObjectsSection, FrameList, "frames"), FName, frame, "frame", "Frame", 17);
        var d = (FrameDesign(record) ?? NewFrameDesign(frame, record)).Items!;
        foreach (var x in EdbModel.OverwritesOf(table))
        {
            var whole = d[x.At].Kind != Kind.Double;
            if (whole == (x.Type == OverwriteType.Number)) throw NoTemplate($"frame {frame}'s {x.Key} overwrite of the PR00 shape");
            var now = whole ? d[x.At].Number : d[x.At].Double;
            // Left to the program: 1 until ETABS works its own out; a choice keeps the number it had, as the program's.
            var to = values.TryGetValue(x.Key, out var user) ? -user : now >= 0 ? now : whole && x.Type != OverwriteType.FrameType ? -now : 1;
            if (to == now) continue;
            if (whole) d[x.At].Number = (long)to; else SetDouble(d[x.At], to);
            if (!x.Proven) NoSaveShows($"frame {frame}'s design overwrite {x.Key}");
        }
        Changed();
    }

    /// <summary>A slab's design overwrites (PR00 to PR07: the cover type and rebar material in field 111, then the values).</summary>
    internal void SetSlabOverwrites(string area, IReadOnlyDictionary<string, double> values)
    {
        var f = Find(List(ObjectsSection, ShellList, "areas"), SName, area, "area", "Shell", 30).Items!;
        if (f.Count < 120 || Enumerable.Range(EdbModel.SlabCoverPair, 6).Any(i => f[i].Kind != Kind.Double) || f[118].Kind == Kind.Double || f[119].Kind == Kind.Double) throw NoTemplate($"area {area}'s design overwrites of the PR00 shape");
        var pair = BitConverter.DoubleToInt64Bits(f[EdbModel.SlabCoverPair].Double);
        var material = (long)values.GetValueOrDefault("RebarMat");
        if (material != (pair & 0xFFFFFFFF) && material > 0) NoSaveShows($"area {area}'s rebar material for design");
        SetDouble(f[EdbModel.SlabCoverPair], BitConverter.Int64BitsToDouble(((long)values.GetValueOrDefault("CoverType") << 32) | material));
        foreach (var (key, at) in new[] { ("Dir1TopCov", 112), ("Dir1BotCov", 113), ("Dir2TopCov", 114), ("Dir2BotCov", 115) })
            if (values.TryGetValue(key, out var cover)) SetDouble(f[at], cover);
        SetDouble(f[116], values.TryGetValue("LLRF", out var factor) ? factor : 1);
        f[118].Number = values.TryGetValue("DoDesign", out var design) ? (long)design : 1;
        f[119].Number = (long)values.GetValueOrDefault("IgnorePT");
        Changed();
    }
}

public static partial class EdbSave
{
    static IReadOnlyList<string> MaterialNames(StructuralModel m) => m.Materials.Select(x => x.Name).ToList();

    /// <summary>An object's overwrite rows without what the Engine writes into the record: the rest is refused by its name.</summary>
    static Dictionary<string, string>? OverwritesNotWritten(string table, List<Dictionary<string, string>> rows)
    {
        var items = EdbModel.OverwritesOf(table);
        if (items.Length == 0 || rows is not [var row]) return rows.FirstOrDefault();
        var left = row.Where(kv => kv.Key != "Type" && kv.Value is { Length: > 0 } v && !v.Equals("Program Determined", StringComparison.OrdinalIgnoreCase)
            && !(items.FirstOrDefault(x => x.Key == kv.Key) is { } x && (x.Type != OverwriteType.FrameType || EdbModel.FrameTypesFor(table).Contains(v)))).ToDictionary(kv => kv.Key, kv => kv.Value);
        return left.Count > 0 ? left : null;
    }

    /// <summary>The overwrites that differ from the file's, on the frames and slabs it has and on those this save draws.</summary>
    static void OverwritePlan(StructuralModel was, StructuralModel now, Func<string, string, string?> frame, Func<string, string, string?> area, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        var wasLines = was.LineAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        var materials = MaterialNames(now);
        static string Say(Dictionary<string, double> v) => v.Count == 0 ? "the program's own" : string.Join(" ", v.Select(x => x.Key + " " + N(x.Value)));
        foreach (var a in now.LineAssigns)
            foreach (var kind in EdbModel.FrameOverwriteKinds)
            {
                var unknown = new List<string>();
                var to = EdbModel.OverwriteValues(a, kind, materials, unknown);
                if (EdbModel.SameOverwrites(EdbModel.OverwriteValues(wasLines.GetValueOrDefault((a.Label, a.Story)), kind, materials), to)) continue;
                var (label, story) = (a.Label, a.Story);
                Do($"frame {label} at {story}: {kind[..^3].ToLowerInvariant()}, {Say(to)}", e => e.SetFrameOverwrites(frame(label, story) ?? throw new NotSupportedException($"frame {label} at {story}: its design overwrites (the frame was not made)"), kind, to));
            }
        var wasAreas = was.AreaAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in now.AreaAssigns)
        {
            var unknown = new List<string>();
            var to = EdbModel.OverwriteValues(a, ProgramForms.SlabOverwrites, materials, unknown);
            if (unknown.Count > 0) No($"area {a.Label} at {a.Story}: design overwrite {string.Join(", ", unknown)}");
            if (EdbModel.SameOverwrites(EdbModel.OverwriteValues(wasAreas.GetValueOrDefault((a.Label, a.Story)), ProgramForms.SlabOverwrites, materials), to)) continue;
            var (label, story) = (a.Label, a.Story);
            Do($"area {label} at {story}: slab design overwrites, {Say(to)}", e => e.SetSlabOverwrites(area(label, story) ?? throw new NotSupportedException($"area {label} at {story}: its design overwrites (the area was not made)"), to));
        }
    }

    /// <summary>The written file read back holds each object's overwrites as the Engine has them.</summary>
    static IEnumerable<string> OverwritesReadBack(StructuralModel back, StructuralModel target)
    {
        var said = new List<string>();
        var materials = MaterialNames(target);
        void Check(string what, Assign mine, Assign? theirs, string kind)
        {
            var (ours, file) = (EdbModel.OverwriteValues(mine, kind, materials), EdbModel.OverwriteValues(theirs, kind, materials));
            if (!EdbModel.SameOverwrites(file, ours)) said.Add($"read back: {what} {kind.TrimEnd(' ', '-')} is {string.Join(" ", file)}, the Engine's {string.Join(" ", ours)}");
        }
        var lines = back.LineAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in target.LineAssigns) foreach (var kind in EdbModel.FrameOverwriteKinds) Check($"frame {a.Label} at {a.Story}", a, lines.GetValueOrDefault((a.Label, a.Story)), kind);
        var areas = back.AreaAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in target.AreaAssigns) Check($"area {a.Label} at {a.Story}", a, areas.GetValueOrDefault((a.Label, a.Story)), ProgramForms.SlabOverwrites);
        return said.Take(10);
    }
}
