using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The joint displacements and reactions of a run, taken from the analysis engine's own result files beside the run copy
/// (<see cref="SolverResults"/>) instead of the numeric results calls, in exactly the rows and numbers the calls give.
///
/// Why (Ahmed 2026-12-04, step 3 of his plan, card "Files where possible, the program the rest"): the joint results are in
/// the engine's files already; reading them needs no call into the program. Proven on five models analysed on his PC: every
/// displacement and reaction the same as the program's to the last bit.
///
/// Nothing is taken on trust. The rows of a load case come from the files only once a load case of the same kind (linear,
/// modal, nonlinear; one step or several) has been read by the program in this run and matched the files value for value,
/// bit for bit, with the same objects, joints, step types and step numbers in the same order. The unit factors are the
/// ones that match the program's own numbers (its kN is 0.0009999999999999998 of a N, not 0.001: learnt from its answer,
/// never typed in). A kind not proven yet, a quantity whose factor is not known yet, or anything the files do not hold is
/// read by the program as before. If a load case of a call ever differs, that call is read by the program for the rest of
/// the run and the difference is said in the results check.
///
/// Not wired into the Engine's run (Ahmed 2026-12-13, merging PR 441): the run already takes its joint results from the
/// .Y files through <see cref="YJointResults"/> (PRs 617/621, proven against the program on his run copy), so this reader
/// and its proof stay beside it, tested, without a second path in the run.
/// </summary>
internal sealed class NumericFromFiles
{
    /// <summary>The calls the files can give, and the file family each comes from.</summary>
    internal static string? FamilyOf(string call) => call switch { "JointDispl" => "Displ", "JointReact" => "React", _ => null };

    /// <summary>The file the run writes what it proved to, beside the folder's index (as <see cref="NumericResults.ComboCheckFile"/>).</summary>
    internal const string CheckFile = "solver files check.json";

    private enum Layout { Single, Envelope, StepsByJoint, JointsByStep }

    private sealed class State
    {
        public readonly double?[] Factors = new double?[2];          // the first three numbers, the last three
        public readonly Dictionary<string, Layout> Proven = new(StringComparer.Ordinal); // kind of load case -> its rows
        public readonly List<string> Matched = [];
        public readonly Dictionary<string, string> Unlike = new(StringComparer.Ordinal); // kind of load case -> rows the files cannot give
        public string[]? Fields;                                      // the call's number fields after StepNum, as the program names them
        public string? Differs;                                       // set once: the call is read by the program from then on
        public int FromFiles;
    }

    private readonly SolverResults _run;
    private readonly Dictionary<string, State> _calls = new(StringComparer.Ordinal);
    private readonly object _lock = new();
    private readonly string? _folder;

    private NumericFromFiles(SolverResults run, string? folder) { _run = run; _folder = folder; }

    /// <summary>What was said when the files could not be opened (null when they were, or there was no run copy).</summary>
    internal string? OpenedWhy { get; private init; }

    /// <summary>
    /// The engine's files beside <paramref name="model"/>; null when there are none or they are not of a layout this version
    /// knows (<paramref name="why"/> says which).
    /// </summary>
    internal static NumericFromFiles? Open(string? model, string? folder, out string? why)
    {
        why = null;
        if (model is not { Length: > 0 }) return null;
        try
        {
            if (!SolverResults.Takes(model)) { why = "the analysis files are not beside the run copy"; return null; }
            return new NumericFromFiles(SolverResults.Open(model), folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or EndOfStreamException or InvalidOperationException or IndexOutOfRangeException)
        {
            why = ex.Message;
            return null;
        }
    }

    /// <summary>For a test: the files of a run already open.</summary>
    internal static NumericFromFiles For(SolverResults run, string? folder = null) => new(run, folder);

    private SolverResults.Case? CaseOf(string name) => _run.Cases.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static string KindOf(SolverResults.Case c, string file) =>
        c.Kind.ToString(CultureInfo.InvariantCulture) + (c.Steps.TryGetValue(file, out var s) && s.Count > 1 ? " steps" : " one");

    private static string Words(string kind) => kind switch
    {
        var k when k.StartsWith("501 ", StringComparison.Ordinal) => "linear static",
        var k when k.StartsWith("502 ", StringComparison.Ordinal) => "nonlinear static",
        var k when k.StartsWith("503 ", StringComparison.Ordinal) => "modal",
        _ => "kind " + kind.Split(' ')[0],
    } + (kind.EndsWith(" steps", StringComparison.Ordinal) ? ", several steps" : "");

    /// <summary>
    /// One load case of a call from the files, when a load case of its kind has been proven in this run and every number
    /// in it has a known factor; false (with why) means read it from the program.
    /// </summary>
    internal bool TryRead(string call, string loadCase, out NumericResults.Read read, out string why)
    {
        read = null!;
        lock (_lock)
        {
            if (FamilyOf(call) is not { } family) { why = "not a joint call"; return false; }
            if (_calls.TryGetValue(call, out var st) && st.Differs is not null) { why = "the files differed: " + st.Differs; return false; }
            if (st?.Fields is null) { why = "not proven yet"; return false; }
            if (!_run.Families.TryGetValue(family, out var file) || CaseOf(loadCase) is not { } c || !c.Steps.ContainsKey(file)) { why = "not in the files"; return false; }
            var kind = KindOf(c, file);
            if (st.Unlike.TryGetValue(kind, out var unlike)) { why = $"the program lays out {Words(kind)} load cases otherwise: {unlike}"; return false; }
            if (!st.Proven.TryGetValue(kind, out var layout)) { why = $"no {Words(kind)} load case proven yet"; return false; }
            try
            {
                var raw = _run.JointResults(family, c.Name);
                var rows = Rows(layout, raw, c);
                for (var g = 0; g < 2; g++)
                    if (st.Factors[g] is null && rows.Any(r => r.V[3 * g] != 0 || r.V[3 * g + 1] != 0 || r.V[3 * g + 2] != 0))
                    { why = $"the units of {string.Join(", ", st.Fields.Skip(3 * g).Take(3))} are not proven yet"; return false; }
                read = ToRead(rows, loadCase, st.Fields, st.Factors);
                st.FromFiles++;
                why = "";
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or EndOfStreamException or ArgumentException)
            { why = ex.Message; return false; }
        }
    }

    /// <summary>
    /// A load case the program gave, against the files: the same rows, names and numbers, bit for bit. When it matches, its
    /// kind of load case (and any unit factor it shows) is proven for the rest of the run; when the files hold the load
    /// case and it does not match, the call is read by the program from then on. Null when it matched or the files do not
    /// hold it; otherwise what differs.
    /// </summary>
    internal string? Prove(string call, string loadCase, NumericResults.Read api)
    {
        string? said;
        lock (_lock)
        {
            if (FamilyOf(call) is not { } family || !_run.Families.TryGetValue(family, out var file) || CaseOf(loadCase) is not { } c || !c.Steps.ContainsKey(file)) return null;
            if (!_calls.TryGetValue(call, out var st)) _calls[call] = st = new State();
            var kind = KindOf(c, file);
            if (st.Differs is not null || st.Unlike.ContainsKey(kind)) return null;
            bool rowsOnly;
            try { said = Match(st, family, c, kind, loadCase, api, out rowsOnly); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or EndOfStreamException or ArgumentException)
            { said = "the files could not be read: " + ex.Message; rowsOnly = false; }
            // Rows the files cannot lay out as the program does (another step type, other modes) leave that kind of load case
            // to the program; the same rows with another number stop the files for the whole call.
            if (said is null) st.Matched.Add($"{loadCase} ({Words(kind)})");
            else if (rowsOnly) st.Unlike[kind] = $"{loadCase}: {said}";
            else st.Differs = $"{loadCase} ({Words(kind)}): {said}";
            Write();
        }
        return said;
    }

    private string? Match(State st, string family, SolverResults.Case c, string kind, string loadCase, NumericResults.Read api, out bool rowsOnly)
    {
        rowsOnly = false;
        // The shape the numeric call gives: Obj, Elm, LoadCase, StepType, then StepNum and six numbers.
        if (api.Texts.Count != 4 || api.Texts[0].Name != "Obj" || api.Texts[1].Name != "Elm" || api.Texts[2].Name != "LoadCase" || api.Texts[3].Name != "StepType"
            || api.Numbers.Count != 7 || api.Numbers[0].Name != "StepNum")
            return "the program's answer has fields " + string.Join(", ", [.. api.Texts.Select(t => t.Name), .. api.Numbers.Select(n => n.Name)]);
        var fields = api.Numbers.Skip(1).Select(n => n.Name).ToArray();
        if (st.Fields is not null && !st.Fields.SequenceEqual(fields)) return "the program's number fields changed: " + string.Join(", ", fields);
        var raw = _run.JointResults(family, c.Name);
        string? first = null;
        foreach (var layout in Enum.GetValues<Layout>())
        {
            var rows = Rows(layout, raw, c);
            if (rows.Count != api.Rows) { if (rows.Count > 0) first ??= $"{api.Rows} rows from the program, {rows.Count} in the files"; continue; }
            if (Texts(rows, loadCase, api) is { } t) { first ??= t; continue; }
            var factors = (double?[])st.Factors.Clone();
            if (Numbers(rows, api, factors, fields) is { } n) return n; // the right rows, other numbers: never taken
            st.Fields = fields;
            Array.Copy(factors, st.Factors, 2);
            st.Proven[kind] = layout;
            return null;
        }
        rowsOnly = true;
        return first ?? "no rows";
    }

    private readonly record struct Row(string Joint, string StepType, double StepNum, double[] V);

    /// <summary>The rows the numeric call gives for a load case, in one of the ways it lays them out, in the engine's units.</summary>
    private List<Row> Rows(Layout layout, List<SolverResults.JointRow> raw, SolverResults.Case c)
    {
        var joints = _run.Joints.Count;
        var steps = joints == 0 ? 0 : raw.Count / joints;
        var rows = new List<Row>(layout == Layout.Envelope ? 2 * joints : raw.Count);
        static double[] V(SolverResults.JointRow r) => [r.V1, r.V2, r.V3, r.V4, r.V5, r.V6];
        switch (layout)
        {
            case Layout.Single:
                if (steps != 1) break;
                foreach (var r in raw) rows.Add(new Row(r.Joint, "Single Value", 0, V(r)));
                break;
            case Layout.Envelope:
                // Several steps as the run reads them (SetOptionMultiStepStatic 1): the largest and smallest of each number.
                for (var j = 0; j < joints; j++)
                {
                    double[] max = V(raw[j]), min = V(raw[j]);
                    for (var s = 1; s < steps; s++)
                    {
                        var v = V(raw[s * joints + j]);
                        for (var k = 0; k < 6; k++) { max[k] = Math.Max(max[k], v[k]); min[k] = Math.Min(min[k], v[k]); }
                    }
                    rows.Add(new Row(raw[j].Joint, "Max", 0, max));
                    rows.Add(new Row(raw[j].Joint, "Min", 0, min));
                }
                break;
            case Layout.StepsByJoint:
                for (var j = 0; j < joints; j++)
                    for (var s = 0; s < steps; s++) rows.Add(new Row(raw[j].Joint, "Mode", s + 1, V(raw[s * joints + j])));
                break;
            case Layout.JointsByStep:
                if (steps == 1) break; // the same rows as StepsByJoint
                for (var s = 0; s < steps; s++)
                    for (var j = 0; j < joints; j++) rows.Add(new Row(raw[j].Joint, "Mode", s + 1, V(raw[s * joints + j])));
                break;
        }
        return rows;
    }

    // A joint of the analysis mesh ("~29") has no object: the program gives its object name empty.
    private static string ObjOf(string joint) => joint.StartsWith('~') ? "" : joint;

    private static string? Texts(List<Row> rows, string loadCase, NumericResults.Read api)
    {
        string At(int field, int i) => i < api.Texts[field].Values.Length ? api.Texts[field].Values[i] ?? "" : "";
        double Step(int i) => i < api.Numbers[0].Values.Length ? api.Numbers[0].Values[i] : double.NaN;
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (At(0, i) != ObjOf(r.Joint) || At(1, i) != r.Joint || At(2, i) != loadCase || At(3, i) != r.StepType || Step(i) != r.StepNum)
                return $"row {i + 1} is {At(0, i)}/{At(1, i)} {At(2, i)} {At(3, i)} {Step(i).ToString(CultureInfo.InvariantCulture)} from the program, {ObjOf(r.Joint)}/{r.Joint} {loadCase} {r.StepType} {r.StepNum.ToString(CultureInfo.InvariantCulture)} in the files";
        }
        return null;
    }

    /// <summary>
    /// The numbers against the program's, bit for bit, through one factor for each three (lengths and rotations, forces and
    /// moments). A factor not known yet is the one that gives the program's numbers exactly: the ratio of the first number
    /// that is not zero, or a neighbour of it a few last digits away, and it must give every other number of the three too.
    /// </summary>
    private static string? Numbers(List<Row> rows, NumericResults.Read api, double?[] factors, string[] fields)
    {
        double Api(int k, int i) => i < api.Numbers[k + 1].Values.Length ? api.Numbers[k + 1].Values[i] : double.NaN;
        for (var g = 0; g < 2; g++)
        {
            if (factors[g] is null)
            {
                var at = -1;
                for (var i = 0; i < rows.Count && at < 0; i++)
                    for (var k = 3 * g; k < 3 * g + 3; k++) if (rows[i].V[k] != 0) { at = i * 6 + k; break; }
                if (at < 0) continue; // all zero here: shown only by a later load case
                var guess = Api(at % 6, at / 6) / rows[at / 6].V[at % 6];
                if (!(guess > 0) || double.IsInfinity(guess)) return $"{fields[at % 6]} of {rows[at / 6].Joint} is {Api(at % 6, at / 6).ToString("R", CultureInfo.InvariantCulture)} from the program, {rows[at / 6].V[at % 6].ToString("R", CultureInfo.InvariantCulture)} in the files";
                for (var n = -4; n <= 4 && factors[g] is null; n++)
                {
                    var f = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(guess) + n);
                    if (Fits(g, f)) factors[g] = f;
                }
                if (factors[g] is null) return $"no one factor gives the program's {string.Join(", ", fields.Skip(3 * g).Take(3))} from the files";
            }
            else if (!Fits(g, factors[g]!.Value)) break;
        }
        for (var i = 0; i < rows.Count; i++)
            for (var k = 0; k < 6; k++)
            {
                var got = factors[k / 3] is { } f ? rows[i].V[k] * f : rows[i].V[k];
                if (got != Api(k, i) && !(rows[i].V[k] == 0 && Api(k, i) == 0))
                    return $"{fields[k]} of {rows[i].Joint} ({rows[i].StepType} {rows[i].StepNum.ToString(CultureInfo.InvariantCulture)}) is {Api(k, i).ToString("R", CultureInfo.InvariantCulture)} from the program, {got.ToString("R", CultureInfo.InvariantCulture)} from the files";
            }
        return null;

        bool Fits(int g, double f)
        {
            for (var i = 0; i < rows.Count; i++)
                for (var k = 3 * g; k < 3 * g + 3; k++)
                    if (rows[i].V[k] * f != Api(k, i)) return false;
            return true;
        }
    }

    private static NumericResults.Read ToRead(List<Row> rows, string loadCase, string[] fields, double?[] factors)
    {
        var read = new NumericResults.Read { Rows = rows.Count };
        read.Texts.Add(("Obj", rows.Select(r => ObjOf(r.Joint)).ToArray()));
        read.Texts.Add(("Elm", rows.Select(r => r.Joint).ToArray()));
        read.Texts.Add(("LoadCase", Enumerable.Repeat(loadCase, rows.Count).ToArray()));
        read.Texts.Add(("StepType", rows.Select(r => r.StepType).ToArray()));
        read.Numbers.Add(("StepNum", rows.Select(r => r.StepNum).ToArray()));
        for (var k = 0; k < 6; k++)
        {
            var f = factors[k / 3];
            read.Numbers.Add((fields[k], rows.Select(r => f is { } x && r.V[k] != 0 ? r.V[k] * x : 0.0).ToArray()));
        }
        return read;
    }

    /// <summary>What the run proved and took from the files, for the results check ("results check.txt").</summary>
    internal List<string> Lines()
    {
        lock (_lock)
            return _calls.Select(kv => kv.Value.Differs is { } d
                    ? $"{kv.Key}: the analysis files differed from {(kv.Value.FromFiles > 0 ? "the program after " + kv.Value.FromFiles + " load cases were taken from them" : "the program")}, so it was read by the program from then on: {d}"
                    : $"{kv.Key}: {kv.Value.FromFiles} load cases taken from the analysis files; the same as the program for {string.Join(", ", kv.Value.Matched)}" +
                      (kv.Value.Unlike.Count > 0 ? $"; read by the program: {string.Join("; ", kv.Value.Unlike.Select(u => $"{Words(u.Key)} load cases ({u.Value})"))}." : "."))
                .ToList();
    }

    private void Write()
    {
        if (_folder is not { Length: > 0 } folder) return;
        try
        {
            var j = new JsonObject();
            foreach (var (call, st) in _calls)
                j[call] = new JsonObject
                {
                    ["same"] = new JsonArray(st.Matched.Select(m => (JsonNode)m).ToArray()),
                    ["differs"] = st.Differs,
                    ["by the program"] = new JsonObject(st.Unlike.Select(u => KeyValuePair.Create(Words(u.Key), (JsonNode?)u.Value))),
                    ["factors"] = new JsonArray(st.Factors.Select(f => (JsonNode?)(f is { } x ? x.ToString("R", CultureInfo.InvariantCulture) : null)).ToArray()),
                };
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, CheckFile), j.ToJsonString());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* only a note; the results check says the same */ }
    }
}
