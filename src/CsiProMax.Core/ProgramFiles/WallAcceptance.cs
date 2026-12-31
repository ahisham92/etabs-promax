using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// ETABS Ultimate's force acceptance criteria of piers and spandrels (Assign > Assign Pier or Spandrel Force Acceptance Criteria), as rows
/// of ETABS's own two tables: read from the .EDB and its text, and written into both (Ahmed 2026-12-31: everything Yousef's program has).
///
/// Learned from ETABS 23.2's own saves A01 to A12 of 2026-12-31, each value one of its own: a pier's Force, Stress and both ratios, with V2,
/// V3 and the axial force each alone and together, a spandrel's four, and both taken back. Until then the two yes or no bytes and the units
/// (1 psi, 2 MPa) were taken for the head of a list of two lists, so a file with a pier's V2 alone, or with its axial force, did not open.
/// </summary>
public static class WallAcceptance
{
    public const string PierTable = "Wall Pier Force Acceptance Criteria", SpandrelTable = "Wall Spandrel Force Acceptance Criteria";
    const string PierHeading = "WALL PIER ACCEPTANCE CRITERIA", SpandrelHeading = "WALL SPANDREL ACCEPTANCE CRITERIA", PierWord = "WALLPIERACCEPTANCE", SpandrelWord = "WALLSPANDRELACCEPTANCE";
    const string Ratio = "Stress as Ratio of Sqrt(f'c)", RatioWord = "Stress as Ratio";
    static readonly string[] Types = ["None", "Force", "Stress", Ratio], Units = ["psi", "MPa"], Levels = ["IO", "LS", "CP"];

    // The places in the record.
    const int Type = 0, V2 = 1, V3 = 2, Unit = 3, V2Values = 4, V3Values = 5, Axial = 6, TensionFactor = 7, CompressionFactor = 8, Tension = 9, Compression = 10;

    public static bool Is(string table) => table.Equals(PierTable, StringComparison.OrdinalIgnoreCase) || table.Equals(SpandrelTable, StringComparison.OrdinalIgnoreCase);
    public static string Table(bool pier) => pier ? PierTable : SpandrelTable;
    public static string Key(bool pier) => pier ? "PierName" : "SpandName";

    /// <summary>The fields of the two tables, by the names and headings of ETABS 23.2's own.</summary>
    public static readonly IReadOnlyDictionary<string, (string Key, string Label)[]> Tables = new Dictionary<string, (string, string)[]>(StringComparer.OrdinalIgnoreCase)
    {
        [PierTable] = [("PierName", "Pier Name"), ("Story", "Story"), ("Type", "Type"), ("Units", "Units"), ("ShearV2", "Shear V2?"), .. Of("V2"), ("ShearV3", "Shear V3?"), .. Of("V3"), ("DepOnAxial", "Depends On Axial?"),
            ("TensShrFact", "Tension Shear Factor"), ("CompShrFact", "Compression Shear Factor"), ("TensAxForce", "Tension Axial Force"), ("CompAxForce", "Compression Axial Force"), ("TensAxStr", "Tension Axial Stress"),
            ("CompAxStr", "Compression Axial Stress"), ("TensAxRatio", "Tension Axial Ratio"), ("CompAxRatio", "Compression Axial Ratio")],
        [SpandrelTable] = [("SpandName", "Spandrel Name"), ("Story", "Story"), ("Type", "Type"), ("Units", "Units"), .. Of("V2")],
    };

    static IEnumerable<(string, string)> Of(string shear) => new[] { "Force", "Stress", "Ratio" }.SelectMany(kind => Levels.Select(l => (l + shear + kind, $"{l} {shear} {kind}")));
    static string Kind(string type) => type == Ratio ? "Ratio" : type;
    static string AxialKind(string type) => type == "Force" ? "Force" : type == "Stress" ? "Str" : "Ratio";

    internal static ModelUnits.Dim? DimOf(string table, string field) => !Is(table) ? null
        : field.EndsWith("Force", StringComparison.Ordinal) ? ModelUnits.Dim.Force : field.EndsWith("Stress", StringComparison.Ordinal) || field.EndsWith("AxStr", StringComparison.Ordinal) ? ModelUnits.Dim.Stress : ModelUnits.Dim.None;

    static string Get(IReadOnlyDictionary<string, string> row, string field) => row.GetValueOrDefault(field)?.Trim() ?? "";
    static bool Yes(IReadOnlyDictionary<string, string> row, string field) => Get(row, field).Equals("Yes", StringComparison.OrdinalIgnoreCase);

    /// <summary>The number fields a row of its type uses, with what each is in the text: the ones ETABS's own table fills in.</summary>
    static IEnumerable<(string Word, string Field)> Used(bool pier, IReadOnlyDictionary<string, string> row)
    {
        var type = Get(row, "Type");
        foreach (var shear in pier ? new[] { "V2", "V3" } : ["V2"])
            if (!pier || Yes(row, "Shear" + shear)) foreach (var l in Levels) yield return (l + shear, l + shear + Kind(type));
        if (!pier || !Yes(row, "DepOnAxial")) yield break;
        yield return ("TENSIONSHEARFACTOR", "TensShrFact");
        yield return ("TENSIONAXIALFORCE", "TensAx" + AxialKind(type));
        yield return ("COMPRESSIONSHEARFACTOR", "CompShrFact");
        yield return ("COMPRESSIONAXIALFORCE", "CompAx" + AxialKind(type));
    }

    /// <summary>The rows as ETABS's table shows them: only what the type uses, and no row for None. What is missing or not a number is said.</summary>
    public static List<Dictionary<string, string>> Checked(string table, IEnumerable<IReadOnlyDictionary<string, string>> rows)
    {
        var pier = table.Equals(PierTable, StringComparison.OrdinalIgnoreCase);
        var made = new List<Dictionary<string, string>>();
        foreach (var row in rows)
        {
            var (name, story) = (Get(row, Key(pier)), Get(row, "Story"));
            var at = $"{(pier ? "pier" : "spandrel")} {name} at {story}";
            var type = Array.Find(Types, t => t.Equals(Get(row, "Type"), StringComparison.OrdinalIgnoreCase)) ?? (Get(row, "Type").StartsWith(RatioWord, StringComparison.OrdinalIgnoreCase) ? Ratio : Get(row, "Type").Length == 0 ? "None" : null)
                ?? throw new ArgumentException($"{at}: the type is one of {string.Join(", ", Types)}, not {Get(row, "Type")}.");
            if (story.Length == 0) throw new ArgumentException($"{at}: give the story.");
            if (type == "None") continue;
            var own = new Dictionary<string, string>(StringComparer.Ordinal) { [Key(pier)] = name, ["Story"] = story, ["Type"] = type };
            if (type == Ratio) own["Units"] = Array.Find(Units, u => u.Equals(Get(row, "Units"), StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"{at}: the units of the ratio are psi or MPa.");
            if (pier) foreach (var tick in new[] { "ShearV2", "ShearV3", "DepOnAxial" }) own[tick] = Yes(row, tick) ? "Yes" : "No";
            foreach (var (_, field) in Used(pier, own))
                own[field] = E2kText.TryNumber(Get(row, field), out var v) && double.IsFinite(v) ? E2kText.Number(v) : throw new ArgumentException($"{at}: {Tables[table].First(f => f.Key == field).Label} is a number{(Get(row, field) is { Length: > 0 } said ? ", not " + said : "")}.");
            made.Add(own);
        }
        return made;
    }

    // ---- The .EDB: the last item of the section record a pier or spandrel has at a story. ----

    /// <summary>The section records of the piers or spandrels, one for each label at a story, with their acceptance.</summary>
    internal static IEnumerable<(int Label, int Story, Value Record)> Records(Value design, bool pier)
    {
        var list = design.Items is { Count: > 12 } d ? d[12].Items?.Find(v => v.Name == (pier ? "Piers" : "Spandrels"))?.Items?.FirstOrDefault()?.Items : null;
        foreach (var s in list ?? [])
            if (s.Class == "WallSection" && s.Field("Acceptance") is { Items.Count: > Compression } a) yield return ((int)s.Items![pier ? 4 : 5].Number, (int)s.Items[7].Number, a);
    }

    /// <summary>The values of a record that has some, without the label and the story; null for None.</summary>
    public static Dictionary<string, string>? Read(bool pier, Value a)
    {
        var v = a.Items!;
        if (v[Type].Number is < 1 or > 3) return null;
        var row = new Dictionary<string, string>(StringComparer.Ordinal) { ["Type"] = Types[v[Type].Number] };
        if (row["Type"] == Ratio) row["Units"] = v[Unit].Number == 1 ? "psi" : "MPa";
        if (pier) foreach (var (tick, at) in new[] { ("ShearV2", V2), ("ShearV3", V3), ("DepOnAxial", Axial) }) row[tick] = v[at].Number != 0 ? "Yes" : "No";
        foreach (var (word, field) in Used(pier, row)) row[field] = E2kText.Number(PlaceOf(v, word)?.Double ?? 0);
        return row;
    }

    static Value? PlaceOf(List<Value> v, string word) => word switch
    {
        "TENSIONSHEARFACTOR" => v[TensionFactor], "TENSIONAXIALFORCE" => v[Tension], "COMPRESSIONSHEARFACTOR" => v[CompressionFactor], "COMPRESSIONAXIALFORCE" => v[Compression],
        _ => v[word.EndsWith("V2", StringComparison.Ordinal) ? V2Values : V3Values].Items?.ElementAtOrDefault(Array.IndexOf(Levels, word[..2])),
    };

    /// <summary>What ETABS has where nothing is given (A11 and A12): None, both shears, MPa, one in every value, and the axial factors 0.5 and 2.</summary>
    internal static List<Value> None(double unit)
    {
        static Value I(long n) => new() { Kind = RecordLayouts.Kind.Int32, Number = n };
        static Value B(long n) => new() { Kind = RecordLayouts.Kind.Byte, Number = n };
        static Value D(double d) { var v = new Value { Kind = RecordLayouts.Kind.Double, Bytes = new byte[8] }; EdbEdits.SetDouble(v, d); return v; }
        Value Three() => new() { Kind = RecordLayouts.Kind.List, Items = [D(unit), D(unit), D(unit)] };
        return [I(0), B(1), B(1), I(2), Three(), Three(), B(0), D(0.5), D(2), D(unit), D(unit)];
    }

    /// <summary>Puts a row into a record, or None with no row: all of it at ETABS's own start and then what the row says, as ETABS does.</summary>
    public static void Write(bool pier, Value a, IReadOnlyDictionary<string, string>? row, double unit)
    {
        var v = a.Items!;
        var start = None(unit);
        for (var i = 0; i < start.Count; i++) v[i] = start[i];
        if (row is null) return;
        v[Type].Number = Array.IndexOf(Types, Get(row, "Type"));
        if (Get(row, "Units") == "psi") v[Unit].Number = 1;
        if (pier) foreach (var (tick, at) in new[] { ("ShearV2", V2), ("ShearV3", V3), ("DepOnAxial", Axial) }) v[at].Number = Yes(row, tick) ? 1 : 0;
        foreach (var (word, field) in Used(pier, row))
            if (PlaceOf(v, word) is { } place && E2kText.TryNumber(Get(row, field), out var n)) EdbEdits.SetDouble(place, n);
    }

    // ---- The .e2k. ----

    /// <summary>True for a line of one of the two sections.</summary>
    public static bool IsLine(string line) => line.StartsWith(PierWord + " ", StringComparison.Ordinal) || line.StartsWith(SpandrelWord + " ", StringComparison.Ordinal);

    /// <summary>Takes the two sections out of a text just read into the tables' rows. One with a line not understood stays as it was read.</summary>
    public static void Take(StructuralModel m)
    {
        if (m.Target is not (ProgramOptions.Etabs or "")) return;
        foreach (var pier in new[] { true, false })
        {
            var heading = pier ? PierHeading : SpandrelHeading;
            if (m.Passthrough.Find(s => s.Heading == heading) is not { } raw) continue;
            var rows = raw.Lines.Select(l => RowOf(pier, E2kText.Tokenize(l))).ToList();
            if (rows.Contains(null)) continue;
            if (rows.Count > 0) (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[Table(pier)] = rows!;
            foreach (var next in m.Passthrough.Where(s => s.After == heading)) next.After = raw.After;
            m.Passthrough.Remove(raw);
        }
    }

    static Dictionary<string, string>? RowOf(bool pier, List<string> t)
    {
        if (t.Count < 5 || t.Count % 2 == 0 || t[0] != (pier ? PierWord : SpandrelWord)) return null;
        var said = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 3; i < t.Count; i += 2) said[t[i]] = E2kText.Unquote(t[i + 1]);
        var row = new Dictionary<string, string>(StringComparer.Ordinal) { [Key(pier)] = E2kText.Unquote(t[1]), ["Story"] = E2kText.Unquote(t[2]) };
        if (!said.Remove("TYPE", out var type) || Array.IndexOf(Types, type == RatioWord ? Ratio : type) < 1) return null;
        row["Type"] = type == RatioWord ? Ratio : type;
        if (said.Remove("UNITS", out var units)) row["Units"] = units;
        foreach (var (word, tick) in new[] { ("INCLUDESHEARV2", "ShearV2"), ("INCLUDESHEARV3", "ShearV3"), ("DEPENDSONAXIAL", "DepOnAxial") }) if (said.Remove(word, out var yes)) row[tick] = yes;
        foreach (var (word, field) in Used(pier, row).ToList())
            if (said.Remove(word, out var value) && E2kText.TryNumber(value, out _)) row[field] = value; else return null;
        return said.Count == 0 ? row : null;
    }

    /// <summary>Puts the two sections, from the rows, where ETABS has them: ahead of the concrete shell design's.</summary>
    public static void Add(StructuralModel m, List<RawSection> sections)
    {
        if (m.Target is not (ProgramOptions.Etabs or "")) return;
        foreach (var pier in new[] { true, false })
        {
            if (m.DefinitionTables?.GetValueOrDefault(Table(pier)) is not { Count: > 0 } rows) continue;
            var (heading, lines) = (pier ? PierHeading : SpandrelHeading, rows.Select(r => Line(pier, r)).ToList());
            if (sections.FindIndex(s => s.Heading == heading) is >= 0 and var at) { sections[at] = new RawSection { Heading = heading, After = sections[at].After, Lines = [.. sections[at].Lines, .. lines] }; continue; }
            var next = sections.FindIndex(s => s.Heading == "CONCRETE SHELL DESIGN PREFERENCES");
            var after = next >= 0 ? sections[next].After : sections.Exists(s => s.Heading == "CONCRETE SLAB DESIGN PREFERENCES") ? "CONCRETE SLAB DESIGN PREFERENCES" : "WALL DESIGN PREFERENCES";
            if (next < 0 && !pier && sections.Exists(s => s.Heading == PierHeading)) after = PierHeading;
            if (next >= 0) sections[next] = new RawSection { Heading = sections[next].Heading, After = heading, Lines = sections[next].Lines };
            sections.Add(new RawSection { Heading = heading, After = after, Lines = lines });
        }
    }

    static string Line(bool pier, IReadOnlyDictionary<string, string> r)
    {
        static string Q(string s) => E2kText.Quote(s);
        var type = Get(r, "Type");
        var line = $"  {(pier ? PierWord : SpandrelWord)}  {Q(Get(r, Key(pier)))}  {Q(Get(r, "Story"))}    TYPE {Q(type == Ratio ? RatioWord : type)}  ";
        if (type == Ratio) line += $"  UNITS {Q(Get(r, "Units"))}  ";
        var ticks = new Dictionary<string, (string Word, string Tick)> { ["V2"] = ("INCLUDESHEARV2", "ShearV2"), ["V3"] = ("INCLUDESHEARV3", "ShearV3"), [""] = ("DEPENDSONAXIAL", "DepOnAxial") };
        var used = Used(pier, r).ToLookup(u => u.Word is ['I' or 'L' or 'C', 'O' or 'S' or 'P', 'V', _] ? u.Word[2..] : "");
        foreach (var (part, (word, tick)) in ticks)
        {
            if (pier) line += $"  {word} {Q(Yes(r, tick) ? "Yes" : "No")}  ";
            foreach (var (w, field) in used[part]) line += $"  {w} {(E2kText.TryNumber(Get(r, field), out var v) ? E2kText.Number(v) : "0")}  ";
        }
        return line;
    }
}

public static partial class EdbModel
{
    /// <summary>The acceptance rows of a file alone, for the check of what was written.</summary>
    internal static void PutAcceptanceRows(ProgramFile file, StructuralModel model)
    {
        var writer = MakeWriter(file);
        writer.Write(); // the story names
        writer.PutAcceptanceRows(model);
    }

    internal sealed partial class Writer
    {
        /// <summary>A row for each pier and spandrel at a story that has force acceptance criteria.</summary>
        internal void PutAcceptanceRows(StructuralModel model)
        {
            if (program.Trim() != "ETABS" || s8.Items is not { Count: > 12 } design) return;
            foreach (var pier in new[] { true, false })
            {
                var labels = design[pier ? EdbEdits.PierList : EdbEdits.SpandrelList].Items ?? [];
                var rows = new List<Dictionary<string, string>>();
                foreach (var (label, story, record) in WallAcceptance.Records(s8, pier))
                    if (label >= 1 && label <= labels.Count && story >= 1 && story <= stories.Count && WallAcceptance.Read(pier, record) is { } values)
                        rows.Add(new Dictionary<string, string> { [WallAcceptance.Key(pier)] = labels[label - 1].Field("Name")!.Text, ["Story"] = Story(story) }.Concat(values).ToDictionary());
                if (rows.Count > 0) (model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[WallAcceptance.Table(pier)] = rows;
            }
        }
    }
}

public sealed partial class EdbEdits
{
    /// <summary>A pier's or spandrel's force acceptance criteria at a story; null for none.</summary>
    public void SetWallAcceptance(bool pier, string story, string label, IReadOnlyDictionary<string, string>? row)
    {
        var what = pier ? "pier" : "spandrel";
        var s = Stories().FindIndex(x => x.Field("Name")?.Text == story) + 1;
        var p = (Model.Section(DesignSection).Items![pier ? PierList : SpandrelList].Items ?? []).FindIndex(x => x.Field("Name")?.Text == label) + 1;
        if (s == 0 || p == 0) throw Refused($"the force acceptance criteria of {what} {label} at {story}, which the file has no {what} label or story for");
        Value? Found() => WallAcceptance.Records(Model.Section(DesignSection), pier).Where(r => r.Label == p && r.Story == s).Select(r => r.Record).FirstOrDefault();
        var record = Found();
        if (record is null)
        {
            if (row is null) return;
            FirstWallOverwrite(pier, s, p); // the section comes with the label's first overwrite
            record = Found() ?? throw Refused($"the force acceptance criteria of {what} {label} at {story}, where no wall has that label");
        }
        // The length the file has in its unused values: 1000 in mm, 100 in cm, 1 in the others (FirstWallOverwrites.cs).
        WallAcceptance.Write(pier, record, row, Model.Section(1).Items![1].Items![1].Number switch { 4 => 1000, 5 => 100, _ => 1 });
        Changed();
    }
}

public static partial class EdbSave
{
    static Dictionary<(string Label, string Story), Dictionary<string, string>> AcceptanceRows(StructuralModel m, bool pier)
    {
        var all = new Dictionary<(string, string), Dictionary<string, string>>();
        foreach (var r in WallAcceptance.Checked(WallAcceptance.Table(pier), m.DefinitionTables?.GetValueOrDefault(WallAcceptance.Table(pier)) ?? []))
            all[(r[WallAcceptance.Key(pier)], r["Story"])] = r;
        return all;
    }

    static bool SameAcceptance(Dictionary<string, string>? x, Dictionary<string, string>? y) => x is null || y is null ? x == y : x.Count == y.Count
        && x.All(kv => kv.Key is "PierName" or "SpandName" or "Story" || y.TryGetValue(kv.Key, out var v) && (v == kv.Value || E2kText.TryNumber(v, out var a) && E2kText.TryNumber(kv.Value, out var b) && Math.Abs(a - b) <= 1e-9 * Math.Max(Math.Abs(a), Math.Abs(b))));

    /// <summary>The piers and spandrels whose force acceptance criteria the Engine changed, by the names they have now; no row for none.</summary>
    static List<(bool Pier, string Label, string Story, Dictionary<string, string>? Row)> AcceptanceChanges(StructuralModel was, StructuralModel now)
    {
        var found = new List<(bool, string, string, Dictionary<string, string>?)>();
        if (now.Target != ProgramOptions.Etabs) return found;
        foreach (var pier in new[] { true, false })
        {
            var labels = PierSpandrelRenames(was, now).Where(r => r.Kind == (pier ? "pier" : "spandrel")).ToDictionary(r => r.From, r => r.To);
            var (had, has) = (was.Stories.Select(s => s.Name).ToHashSet(), now.Stories.Select(s => s.Name).ToHashSet());
            var a = AcceptanceRows(was, pier).ToDictionary(x => (Label: labels.GetValueOrDefault(x.Key.Label, x.Key.Label), x.Key.Story), x => x.Value);
            var b = AcceptanceRows(now, pier);
            var kept = pier ? LabelLists(now).Piers : LabelLists(now).Spandrels;
            foreach (var at in a.Keys.Union(b.Keys).OrderBy(x => x.Item1, StringComparer.Ordinal).ThenBy(x => x.Item2, StringComparer.Ordinal))
            {
                if (!b.ContainsKey(at) && (!has.Contains(at.Item2) || !kept.Contains(at.Item1))) continue; // gone with its story or label, or the story has another name now
                var (x, y) = (a.GetValueOrDefault(at), b.GetValueOrDefault(at));
                if (SameAcceptance(x, y)) continue;
                // A story renamed by the same save: the file's own record already has these values.
                if (x is null && !had.Contains(at.Item2) && a.Any(o => o.Key.Label == at.Item1 && !has.Contains(o.Key.Story) && SameAcceptance(o.Value, y))) continue;
                found.Add((pier, at.Item1, at.Item2, y));
            }
        }
        return found;
    }

    static void AcceptancePlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var (pier, label, story, row) in AcceptanceChanges(was, now))
            Do($"{(pier ? "pier" : "spandrel")} {label} at {story}: force acceptance criteria {row?["Type"] ?? "None"}", e => e.SetWallAcceptance(pier, story, label, row));
    }

    /// <summary>The written criteria read back against the Engine's rows, all of them.</summary>
    static IEnumerable<string> AcceptanceDifferences(StructuralModel before, StructuralModel target, byte[] written)
    {
        if (AcceptanceChanges(before, target) is not { Count: > 0 } changes) yield break;
        var read = new StructuralModel { Target = ProgramOptions.Etabs };
        EdbModel.PutAcceptanceRows(ProgramFile.Read(written), read);
        foreach (var (pier, label, story, row) in changes)
            if (!SameAcceptance(AcceptanceRows(read, pier).GetValueOrDefault((label, story)), row))
                yield return $"the force acceptance criteria of {(pier ? "pier" : "spandrel")} {label} at {story} do not read back as the Engine has them";
    }
}
