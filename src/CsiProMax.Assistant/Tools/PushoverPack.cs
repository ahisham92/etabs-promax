using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The pushovers of a model's run for the Static Pushover Curve window, from its result files (<see cref="PushoverSteps"/>):
/// the program's tables round a joint's movement and give the reactions, and its own window uses neither (2026-12-31). Kept
/// in the pack's manifest, not among the tables: the program has no such table.
/// </summary>
internal static class PushoverPack
{
    internal static JsonObject? Make(ICsiLink e, ModelInfo info, IReadOnlyList<TableName> known, JsonObject tables)
    {
        if (e is MemoryEtabs or OfflineEtabs || info.File is not { Length: > 0 } file || !File.Exists(Path.ChangeExtension(file, ".Y"))) return null;
        using var run = YJointResults.Open(file, out _);
        if (run is null || !run.Cases.Any(c => c.Kind == RunCaseKind.NonlinearStatic && c.Steps > 2)) return null;
        var bases = Rows(e, known, tables, "basereactions");
        var masses = Rows(e, known, tables, "assembledjointmasses");
        return From(run, info.Force, info.Length, bases, masses);
    }

    internal static JsonObject? From(RunResults run, string force, string length, TableData? bases, TableData? masses)
    {
        if (SolvedResults.Times(run.Units.Force, force, run.Units.Length, length) is not { } times) return null;
        static double Number(string[] r, int i) => i >= 0 && i < r.Length && double.TryParse(r[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        static int Col(TableData t, params string[] names) => names.Select(n => Array.FindIndex(t.Fields.ToArray(), f => ResultTools.Norm(f) == n)).FirstOrDefault(i => i >= 0, -1);
        Dictionary<string, double[]>? most = null;
        if (bases is not null && Col(bases, "outputcase", "loadcasecombo") is >= 0 and var at)
        {
            int fx = Col(bases, "fx", "globalfx"), fy = Col(bases, "fy", "globalfy");
            if (fx >= 0 && fy >= 0)
                most = bases.Rows.Where(r => at < r.Length).GroupBy(r => r[at]).ToDictionary(g => g.Key, g => new[] { g.Max(r => Math.Abs(Number(r, fx))), g.Max(r => Math.Abs(Number(r, fy))) });
        }
        var heavy = new List<(string, double, double)>();
        if (masses is not null && Col(masses, "pointelm", "joint", "uniquename") is >= 0 and var name)
        {
            int x = Col(masses, "ux", "u1"), y = Col(masses, "uy", "u2");
            if (x >= 0 && y >= 0) heavy = masses.Rows.Where(r => name < r.Length).Select(r => (r[name], Number(r, x), Number(r, y))).ToList();
        }
        var made = new JsonObject();
        static JsonNode Of(double[][] rows) => new JsonArray(rows.Select(r => (JsonNode)new JsonArray(r.Select(v => (JsonNode)v).ToArray())).ToArray());
        foreach (var s in PushoverSteps.Read(run, heavy, times.Force, times.Length, most))
        {
            var joints = new JsonObject();
            foreach (var (joint, moves) in s.Joints) joints[joint] = Of(moves);
            var starts = new JsonObject();
            foreach (var (joint, stood) in s.Starts) starts[joint] = new JsonArray(stood[0], stood[1]);
            made[s.Case] = new JsonObject { ["shear"] = Of(s.Shear), ["by_load"] = new JsonArray(s.FromLoad[0], s.FromLoad[1]), ["x"] = Of(s.X), ["y"] = Of(s.Y), ["joints"] = joints, ["starts"] = starts, ["mass"] = new JsonArray(heavy.Sum(m => m.Item2), heavy.Sum(m => m.Item3)) };
        }
        return made.Count > 0 ? new JsonObject { ["units"] = new JsonObject { ["force"] = force, ["length"] = length }, ["cases"] = made } : null;
    }

    /// <summary>A table of the pack, or read from the program when the pack does not have it.</summary>
    private static TableData? Rows(ICsiLink e, IReadOnlyList<TableName> known, JsonObject tables, string name)
    {
        foreach (var (n, t) in tables)
            if (ResultTools.Norm(n) == name && t is JsonObject o && o["fields"] is JsonArray f && o["rows"] is JsonArray { Count: > 0 } r && o["left_out"] is null)
                return new TableData(f.Select(v => v?.ToString() ?? "").ToArray(), r.Select(x => ((JsonArray)x!).Select(v => v?.ToString() ?? "").ToArray()).ToList());
        if (known.FirstOrDefault(t => !t.Empty && ResultTools.Norm(t.Name) == name) is not { } there) return null;
        try { return e.ReadTable(there.Key, [], []); }
        catch (EtabsException) { return null; }
    }
}
