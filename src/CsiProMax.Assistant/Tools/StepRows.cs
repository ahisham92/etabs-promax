using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The rows of each step of a load case of several (a wind of 12 directions, a seismic load of 6 ways), as ETABS writes them when it is told to
/// give such a load case step by step: StepType "Step By Step" and the step's number (its tables of a model with both, 23.2, 2026-12-31).
///
/// Why (Ahmed 2026-12-31: every result in seconds, every case, step and combination): a run asks the program for the largest and smallest only,
/// as every step of every table takes it many times as long. The steps are worked out from its result files, and stand in a table of their own
/// beside the program's, as the steps of a time history do (<see cref="PackTables.StepSuffix"/>). A table's steps are only shown when the rows of
/// the same table made the same way, of the plain load cases and of the largest and smallest, are the program's own.
/// </summary>
internal static class StepRows
{
    internal const string Type = "Step By Step";

    /// <summary>Whether every step of a time history is listed in a table: no more rows than a page can show (the limit of a table, 500,000).</summary>
    internal static bool Few(int steps, int rows) => (long)steps * rows <= 500_000;

    /// <summary>The tables only the steps (and the plain load cases that prove them) are made of, with their fields in ETABS's order.</summary>
    internal static readonly IReadOnlyDictionary<string, string[]> Extra = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["Joint Drifts"] = ["Story", "Label", "UniqueName", "OutputCase", "CaseType", "StepType", "StepNumber", "DispX", "DispY", "DriftX", "DriftY"],
    };

    private const string Centres = "Diaphragm Center Of Mass Displacements";

    /// <summary>The tables with their steps after them, each in a table of its own.</summary>
    internal static List<(string Name, TableData Data)> Beside(IEnumerable<(string Name, TableData Data)> tables, IReadOnlyDictionary<string, List<string[]>> steps, CsiProgram program) =>
        tables.SelectMany(t => steps.TryGetValue(t.Name, out var each) && each.Count > 0 ? new[] { t, (t.Name + PackTables.StepSuffix, new TableData(t.Data.Fields, InWords(each, t.Data.Fields, program))) } : [t]).ToList();

    /// <summary>The steps with the program's own word for one: SAP2000's tables of a pushover and of a multi-step static
    /// load case say "Step" (its runs of 2026-12-31 and RS7 of 2027-01-01).</summary>
    private static List<string[]> InWords(List<string[]> rows, IReadOnlyList<string> fields, CsiProgram program)
    {
        var at = fields.ToList().IndexOf("StepType");
        if (program.Key != CsiProgram.Sap2000.Key || at < 0) return rows;
        return rows.ConvertAll(r => { var x = (string[])r.Clone(); if (x[at] == Type) x[at] = "Step"; return x; });
    }

    /// <summary>What names a row, whatever order a table has its fields in.</summary>
    private static readonly string[] Naming = ["Story", "Pier", "Spandrel", "WallBay", "SectionCut", "StripObject", "Station", "UniqueName", "Diaphragm", "OutputCase", "StepType", "StepNumber", "StepNum", "Direction", "Item", "Location"];

    /// <summary>
    /// Null when the program's rows are the ones made, of each load case that is not a combination or a mode: every value to the last digit the
    /// program writes. Else the first that is not.
    /// </summary>
    /// <remarks>Half of the last digit the made rows are written to is no difference: a program can write more (SAP2000 gives every digit, and -7E-15 for a
    /// force of nothing; ETABS 2.31E-05 kN in a large building's base reactions, where ours is rounded to 0: large Run 12, 2027-01-01).</remarks>
    internal static string? Differs(TableData theirs, IReadOnlyList<string> fields, IEnumerable<string[]> rows)
    {
        var made = rows.ToList();
        List<string> f = [.. theirs.Fields], g = [.. fields];
        var names = Naming.Where(n => f.Contains(n) && g.Contains(n)).Select(n => (Theirs: f.IndexOf(n), Ours: g.IndexOf(n))).ToArray();
        var values = f.Where(n => g.Contains(n) && !Naming.Contains(n) && n is not ("CaseType" or "Label")).Select(n => (Theirs: f.IndexOf(n), Ours: g.IndexOf(n), Name: n)).ToArray();
        static int Digits(string v) => v.Contains('E') || v.IndexOf('.') is not (>= 0 and var dot) ? 0 : v.Length - dot - 1;
        var digits = values.Select(v => made.Count == 0 ? 0 : made.Max(m => Digits(m[v.Ours]))).ToArray();
        var written = digits.Select(d => (d > 0 ? d : digits.DefaultIfEmpty(0).Max()) is > 0 and var n ? 0.51 * Math.Pow(10, -Math.Max(4, n)) : 0).ToArray();
        var by = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var r in theirs.Rows) by.TryAdd(string.Join("\u0001", names.Select(n => n.Theirs < r.Length ? Named(n.Ours, r[n.Theirs]) : "")), r);
        var seen = 0;
        string Named(int at, string v) => g[at] == "Station" ? Place(v) : v;
        foreach (var m in made)
        {
            var key = string.Join("\u0001", names.Select(n => Named(n.Ours, m[n.Ours])));
            var who = string.Join(", ", names.Select(n => m[n.Ours]).Where(x => x.Length > 0));
            if (!by.TryGetValue(key, out var r)) return $"it does not list {who}";
            seen++;
            // forces and moments are sums of far larger ones: the same allowance as where a table is first held against the program's (MadeTables.Against; the
            // large building's Run 12: a pier's M2 -20.7262 and made -20.7259, a story's MY 0.4572 and made 0.457, 2027-01-01)
            var most = values.Max(v => Math.Abs(Value(m[v.Ours]) ?? 0));
            var rough = f.Contains("StripObject") ? EarlyStrips.Rough * most : g.Contains("P") || g.Contains("FX") ? 0.0051 + 1e-9 * most : 0;
            for (var k = 0; k < values.Length; k++)
            {
                var (a, b, name) = values[k];
                var (x, y) = (a < r.Length ? r[a] : "", m[b]);
                if (x != y && !(Value(x) is { } p && Value(y) is { } q && Math.Abs(p - q) <= LastDigit(x) + 2e-6 * Math.Abs(p) + rough + written[k])) return $"{who}: {name} {x}, made {y}";
            }
        }
        return seen > 0 ? null : "none of its load cases can be compared";
    }

    /// <summary>A length, a turn or a drift as ETABS's tables have it: six digits after the point, and four figures of one smaller than those.</summary>
    internal static string Six(double v) => Math.Abs(v) < 1e-6 ? v.ToString("G4", CultureInfo.InvariantCulture) : Math.Round(v, 6).ToString("G7", CultureInfo.InvariantCulture);

    /// <summary>A station along a strip as what names a row: the program shows it to fewer digits in some units than in others.</summary>
    internal static string Place(string v) => Value(v) is { } x ? x.ToString("G4", CultureInfo.InvariantCulture) : v;

    private static double? Value(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

    /// <summary>One and a bit of the last digit a number is written to.</summary>
    internal static double LastDigit(string s)
    {
        int e = s.IndexOfAny(['E', 'e']), dot = s.IndexOf('.');
        var digits = dot < 0 ? 0 : (e < 0 ? s.Length : e) - dot - 1;
        var power = e < 0 ? 0 : int.Parse(s[(e + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        return 1.02 * Math.Pow(10, power - digits);
    }

    /// <summary>
    /// Puts the steps of the load cases of several beside the program's own tables of a run, from its result files. What was found, in words;
    /// nothing for a model without such a load case. A table that has its steps already keeps them.
    /// </summary>
    internal static List<string> Add(OfflineEtabs model, CsiProgram program, SolvedResults solved, JsonObject tables, Func<bool>? stop = null)
    {
        var several = SolvedResults.CasesOf(model.Model).Where(n => solved.StepsOfCase(n) > 1 || solved.StepsShown("JointDispl", n) > 0).ToList();
        if (several.Count == 0 || program.Key != CsiProgram.Etabs.Key && program.Key != CsiProgram.Sap2000.Key && program.Key != CsiProgram.Safe.Key) return [];
        var edb = solved.ModelFile;
        var steps = new Dictionary<string, List<string[]>>(StringComparer.Ordinal);
        var own = EarlyResults.Tables(model, program, edb, [], steps, combine: false);
        own.AddRange(EarlyResults.Cuts(solved, model, program, [], stop, steps, combine: false));
        own.AddRange(Extra.Where(e => steps.ContainsKey(e.Key)).Select(e => (e.Key, new TableData(e.Value, steps[e.Key]))));
        if (Held(tables, Centres) is { } centres && OfCentres(edb, solved, several, centres) is { } moved) own.Add((Centres, moved));

        List<string> put = [], said = [];
        foreach (var (name, data) in own)
        {
            if (stop?.Invoke() == true) return said;
            if (tables.ContainsKey(name + PackTables.StepSuffix) || Held(tables, name) is not { } theirs) continue;
            int type = data.Fields.ToList().IndexOf("StepType");
            if (type < 0 || theirs.Fields.ToList().IndexOf("StepType") is >= 0 and var own1 && theirs.Rows.Any(r => own1 < r.Length && r[own1] == Type)) continue; // Story Stiffness has every step of its own
            var each = (steps.TryGetValue(name, out var kept) ? kept : data.Rows).Where(r => r[type] == Type).ToList();
            if (each.Count == 0) continue;
            if (Differs(theirs, data.Fields, data.Rows.Where(r => r[type] is "" or "Max" or "Min")) is { } not) { said.Add($"The steps of {string.Join(", ", several.Take(3))}{(several.Count > 3 ? ", ..." : "")} are not shown in {name}: {program.Name}'s own is another ({not})."); continue; }
            tables[name + PackTables.StepSuffix] = new JsonObject
            {
                ["name"] = name + PackTables.StepSuffix,
                ["fields"] = new JsonArray(data.Fields.Select(x => (JsonNode)x).ToArray()),
                ["rows"] = new JsonArray(InWords(each, data.Fields, program).Select(r => (JsonNode)new JsonArray(r.Select(v => (JsonNode)v).ToArray())).ToArray()),
            };
            put.Add(name);
        }
        if (put.Count > 0) said.Insert(0, $"Every step of {several.Count} load case{(several.Count == 1 ? "" : "s")} of several ({string.Join(", ", several.Take(3))}{(several.Count > 3 ? ", ..." : "")}) is in {string.Join(", ", put)}, worked out from {program.Name}'s result files; made the same way, their other rows are {program.Name}'s own.");
        return said;
    }

    private static readonly HashSet<string> EmptySet = [];

    private static TableData? Held(JsonObject tables, string name) =>
        tables[name] is JsonObject t && t["left_out"] is null && t["fields"] is JsonArray fields && t["rows"] is JsonArray { Count: > 0 } rows
            ? new([.. fields.Select(x => x?.ToString() ?? "")], rows.Select(r => (r as JsonArray ?? []).Select(v => v?.ToString() ?? "").ToArray()).ToList()) : null;

    /// <summary>The displacements of each diaphragm's centre of mass, from the joint ETABS makes there, which its own rows name; the plain load cases and each step. Null when a joint is not in the files.</summary>
    internal static TableData? OfCentres(string edb, SolvedResults solved, IReadOnlyList<string> several, TableData theirs)
    {
        var f = theirs.Fields.ToList();
        int story = f.IndexOf("Story"), floor = f.IndexOf("Diaphragm"), oc = f.IndexOf("OutputCase"), ct = f.IndexOf("CaseType"), st = f.IndexOf("StepType"), sn = f.IndexOf("StepNumber"), point = f.IndexOf("Point");
        int[] at = [f.IndexOf("UX"), f.IndexOf("UY"), f.IndexOf("RZ")];
        if (new[] { story, floor, oc, ct, st, sn, point }.Concat(at).Any(i => i < 0)) return null;
        using var y = YJointResults.Open(edb, out _);
        if (y is null) return null;
        var joints = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var j in y.Joints) joints.TryAdd(j.Name.Trim(), j.Index);
        var places = theirs.Rows.GroupBy(r => (r[story], r[floor])).Select(g => g.First()).ToList();
        if (places.Any(r => !joints.ContainsKey(r[point].Trim()))) return null;
        var rows = new List<string[]>();
        foreach (var name in theirs.Rows.Where(r => r[ct] != "Combination").Select(r => r[oc]).Distinct(StringComparer.Ordinal))
        {
            // histories and nonlinear cases: each step as the joints' own displacements have it
            if (y.Case(name) is { Code: 502 or 505 or 506 or 509 })
            {
                var steps = solved.Take("JointDispl") is null ? solved.StepsShown("JointDispl", name) : 0;
                if (!Few(steps, places.Count)) continue;
                for (var s = 0; s < steps; s++)
                {
                    var moved = solved.Step("JointDispl", name, s + 1);
                    var whose = moved.Texts.First(t => t.Name == "Elm").Values;
                    var of = moved.Numbers.ToDictionary(n => n.Name, n => n.Values);
                    foreach (var p in places)
                    {
                        var n = Array.IndexOf(whose, p[point].Trim());
                        if (n < 0) return null;
                        var r = (string[])p.Clone();
                        (r[oc], r[ct], r[st], r[sn]) = (name, solved.TypeOf(name, EmptySet), Type, solved.StepName(name, s).ToString("G10", CultureInfo.InvariantCulture));
                        foreach (var (i, k) in new[] { (at[0], "U1"), (at[1], "U2"), (at[2], "R3") }) r[i] = Six(of[k][n]);
                        rows.Add(r);
                    }
                }
                continue;
            }
            if (y.Case(name) is not { HasResults: true, Kind: RunCaseKind.LinearStatic or RunCaseKind.LinearMultiStep } c) continue;
            var many = several.Contains(name);
            for (var s = 0; s < c.Steps; s++)
            {
                if (y.GetDisplacements(c, s) is not { } u) return null;
                foreach (var p in places)
                {
                    var r = (string[])p.Clone();
                    var v = u[joints[p[point].Trim()]];
                    (r[oc], r[ct], r[st], r[sn]) = (name, "LinStatic", many ? Type : "", many ? (s + 1).ToString(CultureInfo.InvariantCulture) : "");
                    foreach (var (i, d) in new[] { (at[0], v[0] * solved.LengthScale), (at[1], v[1] * solved.LengthScale), (at[2], v[5]) }) r[i] = Six(d);
                    rows.Add(r);
                }
            }
        }
        return new(theirs.Fields, [.. rows.OrderBy(r => places.FindIndex(p => p[story] == r[story] && p[floor] == r[floor]))]);
    }
}
