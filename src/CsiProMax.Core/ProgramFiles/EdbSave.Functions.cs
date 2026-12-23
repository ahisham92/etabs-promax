using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Functions in the .EDB (batch I, 2026-12-05). The Engine keeps a function of a code or a generated time history as its
/// table rows (EtabsFunctions) and, in its text model, as user points it worked out; ETABS keeps the code and its values
/// and works the points out itself. So such a function is written as ETABS's own, from its rows, and its text lines are
/// put in ETABS's words first (ETABS's .e2k of I03 and I04), which is what the written file reads back as.
/// </summary>
public static partial class EdbSave
{
    const string FunctionsHeading = "FUNCTIONS";

    /// <summary>True when the model has a function of a code or a generated time history, so its values are read from the file.</summary>
    static bool HoldsCodeFunctions(StructuralModel m) => (m.Passthrough.Find(x => x.Heading == FunctionsHeading)?.Lines ?? []).Any(l => E2kText.Tokenize(l) is var t
        && (E2kText.Value(t, "SPECTYPE") ?? E2kText.Value(t, "HISTTYPE")) is { } kind && kind != "USER");

    /// <summary>The text lines of each function the Engine has rows of a code or type for, in ETABS's words. One its record has no known place for (a site by
    /// latitude and longitude, R, D and I of TSC-2018) stays the user points it is.</summary>
    static void CodeFunctions(StructuralModel m)
    {
        var s = m.Passthrough.Find(x => x.Heading == FunctionsHeading);
        if (s is null || m.DefinitionTables is null) return;
        foreach (var shape in EtabsFunctionRecords.All)
            foreach (var name in (m.DefinitionTables.GetValueOrDefault(shape.Table) ?? []).Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0).Distinct().ToList())
            {
                var at = s.Lines.FindIndex(l => E2kText.Tokenize(l) is { Count: > 1 } t && t[0] == "FUNCTION" && E2kText.Unquote(t[1]) == name);
                if (at < 0) continue;
                var lines = CodedLines(name, shape, EtabsFunctions.Parameters(m, shape.Table, name), EtabsFunctions.Points(m, shape.Table, name));
                if (lines is null) continue;
                s.Lines.RemoveAll(l => E2kText.Tokenize(l) is { Count: > 1 } t && t[0] == "FUNCTION" && E2kText.Unquote(t[1]) == name);
                s.Lines.InsertRange(Math.Min(at, s.Lines.Count), lines);
            }
    }

    static List<string>? CodedLines(string name, EtabsFunctionRecords.Shape shape, Dictionary<string, string> v, List<(double X, double Y)> points)
    {
        if (EtabsFunctionRecords.Completed(shape, v) is not { } row) return null;
        var q = E2kText.Quote(name);
        var lines = new List<string> { "  " + string.Join("  ", new[] { "FUNCTION", q }.Concat(EtabsFunctionRecords.Words(shape, row, E2kText.TryNumber(v.GetValueOrDefault("DampRatio"), out var d) ? d : 0.05))) };
        if (shape.HasPoints)
            lines.Add("  " + string.Join("  ", "FUNCTION", q, "TIMEVAL", E2kText.Quote(string.Join("  ", points.Select(p => E2kText.Number(p.X) + "  " + E2kText.Number(p.Y))))));
        return lines;
    }

    /// <summary>Each function's lines by name, its points as one list.</summary>
    static Dictionary<string, (Dictionary<string, string> Words, List<(double X, double Y)> Points)> FunctionsOf(StructuralModel m)
    {
        var map = new Dictionary<string, (Dictionary<string, string>, List<(double, double)>)>(StringComparer.Ordinal);
        foreach (var raw in m.Passthrough.Find(x => x.Heading == FunctionsHeading)?.Lines ?? [])
        {
            var t = E2kText.Tokenize(raw);
            if (t.Count < 3 || t[0] != "FUNCTION") continue;
            var name = E2kText.Unquote(t[1]);
            if (!map.TryGetValue(name, out var f)) map[name] = f = (new(StringComparer.Ordinal), []);
            for (var i = 2; i + 1 < t.Count; i += 2)
            {
                if (t[i] == "TIMEVAL")
                {
                    var n = E2kText.Unquote(t[i + 1]).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => E2kText.TryNumber(x, out var d) ? d : double.NaN).ToArray();
                    for (var k = 0; k + 1 < n.Length; k += 2) f.Item2.Add((n[k], n[k + 1]));
                }
                else f.Item1[t[i]] = E2kText.Unquote(t[i + 1]);
            }
        }
        return map;
    }

    /// <summary>The functions the Engine added or changed, each as ETABS keeps it: a user function by its points, a code
    /// spectrum or generated time history by its rows.</summary>
    static void FunctionPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        var a = FunctionsOf(was);
        var b = FunctionsOf(now);
        static string Key((Dictionary<string, string> Words, List<(double X, double Y)> Points) f) =>
            string.Join(" ", f.Words.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key + "=" + k.Value)) + "|" + string.Join(" ", f.Points.Select(p => E2kText.Number(p.X) + "," + E2kText.Number(p.Y)));
        // A function renamed (define_function with "was"): one gone and one new, the same in every word and point, keeps
        // its record and place (EdbEdits.RenameFunction); one only gone is deleted (EdbEdits.LastDeletes).
        var renamed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in a.Keys.Where(n => !b.ContainsKey(n)).ToList())
        {
            var to = b.Keys.Where(n => !a.ContainsKey(n) && !renamed.Contains(n) && Key(b[n]) == Key(a[name])).ToList();
            if (to is [var newName]) { renamed.Add(newName); Do($"rename function {name} to {newName}", e => e.RenameFunction(name, newName)); continue; }
            var gone = name;
            LastDelete(now, "function", gone, ["FUNCTION"], e => e.DeleteFunction(gone), Do, No);
        }
        foreach (var (name, f) in b)
        {
            if (renamed.Contains(name)) continue;
            var had = a.TryGetValue(name, out var old);
            if (had && Key(old) == Key(f)) continue;
            // A line of an older Engine says the same function in fewer words (no Fa and Fv, "Code47" alone): no change without rows of its own.
            if (had && f.Words.All(w => old.Words.GetValueOrDefault(w.Key) == w.Value) && f.Points.SequenceEqual(old.Points) && EtabsFunctions.Find(now, name) is null) continue;
            var type = f.Words.GetValueOrDefault("FUNCTYPE") switch { "SPECTRUM" => EdbEdits.SpectrumFunction, "HISTORY" => EdbEdits.HistoryFunction, "POWERSPECDENSITY" => EdbEdits.PsdFunction, "STEADYSTATE" => EdbEdits.SteadyFunction, _ => 0 };
            var sub = f.Words.GetValueOrDefault("SPECTYPE") ?? f.Words.GetValueOrDefault("HISTTYPE") ?? f.Words.GetValueOrDefault("PSDTYPE") ?? f.Words.GetValueOrDefault("SSTYPE") ?? "";
            if (type == 0) { No($"the function {name} of type {f.Words.GetValueOrDefault("FUNCTYPE")}"); continue; }
            if (sub == "USER")
            {
                if ((type is EdbEdits.PsdFunction or EdbEdits.SteadyFunction) && f.Words.GetValueOrDefault("FREQUNIT") != "HZ") { No($"the function {name} in {f.Words.GetValueOrDefault("FREQUNIT")}"); continue; }
                double? damp = type == EdbEdits.SpectrumFunction && E2kText.TryNumber(f.Words.GetValueOrDefault("DAMPRATIO"), out var dr) ? dr : null;
                var points = f.Points;
                // A code's function with a value the file has no known place for: the same curve, and the engineer reads that its code is not kept.
                string? why = null;
                if (EtabsFunctions.Find(now, name) is { } coded && EtabsFunctionRecords.Of(coded) is { } shape) EtabsFunctionRecords.Completed(shape, EtabsFunctions.Parameters(now, coded, name), out why);
                Do($"{(had ? "set" : "add")} function {name}{(why is null ? "" : $" as User Defined points: {why}")}", e => e.SetUserFunction(name, type, points, damp, had));
                continue;
            }
            var table = EtabsFunctionRecords.All.FirstOrDefault(c => c.Type == type && c.Word == sub)?.Table;
            if (table is null || EtabsFunctions.Rows(now, table, name).Count == 0) { No($"the function {name} ({sub})"); continue; }
            var values = EtabsFunctions.Parameters(now, table, name);
            var pts = f.Points;
            Do($"{(had ? "set" : "add")} function {name} ({sub})", e => e.SetCodedFunction(name, table, values, pts, had));
        }
    }

    /// <summary>A function's points in several TIMEVAL lines are one list, as the file reads back.</summary>
    static IEnumerable<string> JoinTimeValues(IEnumerable<string> lines)
    {
        var points = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (var line in lines)
        {
            var t = E2kText.Tokenize(line);
            if (t.Count == 4 && t[0] == "FUNCTION" && t[2] == "TIMEVAL")
            {
                if (!points.TryGetValue(t[1], out var list)) { points[t[1]] = list = []; order.Add(t[1]); }
                list.Add(E2kText.Unquote(t[3]).Trim());
                continue;
            }
            yield return line;
        }
        foreach (var name in order) yield return $"FUNCTION {name} TIMEVAL \"{string.Join(" ", points[name])}\"";
    }
}
