using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Set Analysis Options' rows with no .e2k line (SAPFire options, design and response recovery, the inclination
/// tolerances), written item by item into the records the file keeps them in and read back from there; and the automatic mesh
/// settings, which go on the AUTOMESHOPTIONS line (every item changed alone in SAFE's files, 2026-12-23).
/// </summary>
public static partial class EdbSave
{
    const string SapfireTable = "Analysis Options - SAPFire Options", RecoveryTable = "Analysis Options - Design and Response Recovery Options";
    const string ModelFloorMeshTable = "Analysis Options - Automatic Mesh Settings for Floors", ModelWallMeshTable = "Analysis Options - Automatic Rectangular Mesh Options for Walls";
    static readonly string[] RunTables = [SapfireTable, RecoveryTable, ToleranceTable];
    static readonly string[] Inclinations = ["MaxInclVertCol", "MaxInclHorzBmFlr"];

    static Dictionary<string, Dictionary<string, string>> RunOptionRows(ProgramFile file)
    {
        var rows = EdbModel.OptionRows(file).Where(t => RunTables.Contains(t.Key) && t.Value.Count == 1).ToDictionary(t => t.Key, t => t.Value[0]);
        if (ProgramModel.Open(file).Section(1).Items?.FirstOrDefault(v => v.Class == "DimensionData") is { Items.Count: > 3 } dims)
            rows[ToleranceTable] = new() { [Inclinations[0]] = E2kText.Number(dims.Items[2].Double), [Inclinations[1]] = E2kText.Number(dims.Items[3].Double) };
        return rows;
    }

    /// <summary>The items of a row this save writes: every one but the merge tolerance, which has its own line.</summary>
    static Dictionary<string, string> RunItems(StructuralModel m, string table) =>
        (m.DefinitionTables?.GetValueOrDefault(table)?.FirstOrDefault() ?? []).Where(kv => kv.Value.Length > 0 && (table != ToleranceTable || Inclinations.Contains(kv.Key))).ToDictionary(kv => kv.Key, kv => kv.Value);

    static List<Dictionary<string, string>> NoInclination(IEnumerable<Dictionary<string, string>> rows) =>
        [.. rows.Select(r => r.Where(kv => !Inclinations.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value)).Where(r => r.Count > 0)];

    /// <summary>Beside the Engine's rows, what the file holds for the same items; and the mesh rows on their line.</summary>
    static void RunOptionWords(ProgramFile file, StructuralModel before, StructuralModel target)
    {
        MeshWords(target);
        if (target.DefinitionTables is not { } tables || !RunTables.Any(tables.ContainsKey)) return;
        var held = RunOptionRows(file);
        foreach (var table in RunTables)
            if (tables.GetValueOrDefault(table) is [var row] && held.TryGetValue(table, out var inFile))
            {
                var was = inFile.Where(kv => row.ContainsKey(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
                if (table == ToleranceTable && before.DefinitionTables?.GetValueOrDefault(table) is [var old]) foreach (var (k, v) in old) was.TryAdd(k, v);
                (before.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[table] = [was];
            }
    }

    static List<(string Table, string Key, string Value)> RunOptionChanges(StructuralModel was, StructuralModel now) =>
        [.. RunTables.SelectMany(t => RunItems(now, t).Where(kv => !SameValue(was.DefinitionTables?.GetValueOrDefault(t)?.FirstOrDefault()?.GetValueOrDefault(kv.Key), kv.Value)).Select(kv => (t, kv.Key, kv.Value)))];

    static void RunOptionPlan(StructuralModel was, StructuralModel now, List<string> lineDiffs, HashSet<string> taken, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        foreach (var (table, key, value) in RunOptionChanges(was, now))
            if (table != ToleranceTable) Do($"analysis option {key} {value}", e => e.SetRunOption(key, value));
            else if (E2kText.TryNumber(value, out var degrees)) Do($"tolerance {key} {E2kText.Number(degrees)}", e => e.SetInclinationTolerance(key, degrees));
            else No($"the {table} item {key} {value}");
        var (a, b) = (MeshLine(was), MeshLine(now));
        if (a.Line is null || b.Line is null || a.Line == b.Line) return;
        foreach (var (word, key) in MeshItems)
            if (b.Items.GetValueOrDefault(word) is { } to && !SameValue(a.Items.GetValueOrDefault(word), to)) Do($"analysis option {key} {MeshWord(to)}", e => e.SetRunOption(key, MeshWord(to)));
        taken.UnionWith(lineDiffs.Where(d => d.Contains(": AUTOMESHOPTIONS ", StringComparison.Ordinal)));
    }

    /// <summary>The written options against the Engine's rows.</summary>
    static IEnumerable<string> RunOptionDifferences(StructuralModel before, StructuralModel target, byte[] written)
    {
        var changes = RunOptionChanges(before, target);
        if (changes.Count == 0) yield break;
        var got = RunOptionRows(ProgramFile.Read(written));
        foreach (var (table, key, value) in changes)
            // The number of parallel solvers is shown for the multithreaded solver in a process of its own only.
            if (got.GetValueOrDefault(table)?.GetValueOrDefault(key) is var held && !(key == "NumParallel" && held == "") && !SameValue(held, value)) yield return $"{table} {key} is {held} in the file, {value} in the Engine";
    }

    static readonly (string Word, string Key)[] MeshItems = [("MESHTYPE", "MeshOpt"), ("LOCALIZEDFLOORMESHING", "Localized"), ("FLOORMESHMERGEJOINTS", "MergeJoints"), ("FLOORMESHMAXSIZE", "FloorMesh"), ("WALLMESHMAXSIZE", "WallMesh")];
    static string MeshWord(string v) => v switch { "RECTANGULAR" => "Rectangular", "GENERAL" => "General", _ => v };

    static (string? Line, Dictionary<string, string> Items) MeshLine(StructuralModel m)
    {
        var line = LinesUnder(m, "ANALYSIS OPTIONS").SelectMany(l => l).FirstOrDefault(l => E2kText.Tokenize(l) is ["AUTOMESHOPTIONS", ..]);
        var t = line is null ? [] : E2kText.Tokenize(line);
        return (line, Enumerable.Range(0, Math.Max(0, (t.Count - 1) / 2)).ToDictionary(i => t[1 + 2 * i], i => E2kText.Unquote(t[2 + 2 * i])));
    }

    /// <summary>The floors' and walls' mesh rows on the AUTOMESHOPTIONS line: a general mesh has no localizing or merging word.</summary>
    static void MeshWords(StructuralModel m)
    {
        var (floor, wall) = (m.DefinitionTables?.GetValueOrDefault(ModelFloorMeshTable)?.FirstOrDefault() ?? [], m.DefinitionTables?.GetValueOrDefault(ModelWallMeshTable)?.FirstOrDefault() ?? []);
        var (line, had) = MeshLine(m);
        if (line is null || floor.Count + wall.Count == 0) return;
        string? Row(Dictionary<string, string> row, string key) => row.GetValueOrDefault(key) is { Length: > 0 } v ? v : null;
        string? Size(string? v, string word) => v is not null && E2kText.TryNumber(v, out var n) && n > 0 ? E2kText.Number(n) : had.GetValueOrDefault(word);
        var type = Row(floor, "MeshOpt")?.ToUpperInvariant() is "RECTANGULAR" or "GENERAL" ? Row(floor, "MeshOpt")!.ToUpperInvariant() : had.GetValueOrDefault("MESHTYPE");
        if (type is null || Size(Row(floor, "MaxMeshSize"), "FLOORMESHMAXSIZE") is not { } floorSize || Size(Row(wall, "MaxMeshSize"), "WALLMESHMAXSIZE") is not { } wallSize) return;
        List<string> t = ["AUTOMESHOPTIONS", "MESHTYPE", E2kText.Quote(type)];
        if (type == "RECTANGULAR")
            t.AddRange(["LOCALIZEDFLOORMESHING", E2kText.Quote(Row(floor, "Localized") ?? had.GetValueOrDefault("LOCALIZEDFLOORMESHING") ?? "Yes"),
                "FLOORMESHMERGEJOINTS", E2kText.Quote(Row(floor, "MergeJoints") ?? had.GetValueOrDefault("FLOORMESHMERGEJOINTS") ?? "Yes")]);
        t.AddRange(["FLOORMESHMAXSIZE", floorSize, "WALLMESHMAXSIZE", wallSize]);
        foreach (var lines in LinesUnder(m, "ANALYSIS OPTIONS"))
            if (lines.IndexOf(line) is var at and >= 0) { lines[at] = "  " + E2kText.Line([.. t]); return; }
    }
}
