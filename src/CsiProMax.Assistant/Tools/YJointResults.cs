using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// A run's joint displacements and reactions taken from the result files the program wrote next to the run copy (.Y),
/// with <see cref="CsiProMax.ProgramFiles.RunResults"/>, instead of the program's API: all 111
/// load cases of Ahmed's model in about 4 s, where the API took 55 s for the displacements alone (Ahmed 2026-12-06:
/// "running on the csi program will get the csi program results which needs to be fast").
///
/// The rows are laid out as the API gives them (the program's point objects in its own order, then the mesh joints
/// "~n" by number, with an empty object name; a multi-step case as Max and Min rows; a mode by its number), so every
/// part of the Engine that reads the results folder reads them the same way. Nothing is taken on trust: the first
/// load case the API gave is set against the .Y file's, row by row, and only when every name matches and every value
/// agrees is the rest taken from the .Y files; otherwise the API reads them as before and the reason is said.
/// Proved on his run copy (cpm y-compare): 109 load cases, 14.8 million rows each, within 5.8e-8 of each case's largest.
/// </summary>
internal static class YJointResults
{
    /// <summary>The calls the .Y files can stand in for, and the result type the reader gives for each.</summary>
    internal static readonly IReadOnlyDictionary<string, (string Kind, string[] Names)> Calls = new Dictionary<string, (string, string[])>(StringComparer.Ordinal)
    {
        ["JointDispl"] = ("Displ", ["U1", "U2", "U3", "R1", "R2", "R3"]),
        ["JointReact"] = ("React", ["F1", "F2", "F3", "M1", "M2", "M3"]),
    };

    /// <summary>The largest difference, against the case's largest value, still taken as the same number (the API's own files keep 8 bytes; 4 in 0.4.92 to 0.4.95).</summary>
    internal const double Same = 1e-6;

    /// <summary>Opens the .Y files of the analysed model, or null with why.</summary>
    internal static CsiProMax.ProgramFiles.RunResults? Open(string edb, out string? why)
    {
        why = null;
        try { return CsiProMax.ProgramFiles.RunResults.Open(edb); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException or IndexOutOfRangeException or FormatException)
        { why = ex.Message; return null; }
    }

    /// <summary>The joints in the order the API gives them: the point objects as the program lists them, then the mesh joints by number.</summary>
    internal static List<(string Obj, int Joint)> Order(CsiProMax.ProgramFiles.RunResults y, IReadOnlyList<string> points)
    {
        var byName = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var j in y.Joints) byName.TryAdd(j.Name, j.Index);
        var order = new List<(string, int)>(y.Joints.Count);
        var used = new HashSet<int>();
        foreach (var p in points)
            if (byName.TryGetValue(p, out var k) && used.Add(k)) order.Add((p, k));
        static long Number(string n) => n.Length > 1 && n[0] == '~' && long.TryParse(n.AsSpan(1), out var v) ? v : long.MaxValue;
        foreach (var j in y.Joints.Where(j => !used.Contains(j.Index)).OrderBy(j => Number(j.Name)).ThenBy(j => j.Index))
            order.Add((j.Name.StartsWith('~') ? "" : j.Name, j.Index));
        return order;
    }

    /// <summary>
    /// A joint on an area spring or a link to the ground has a joint the program makes under it ("M11" has "M11~Link"), and
    /// the files keep the reaction there. SAP2000 lists it at the joint itself and 0 at the made one (its runs RS2N and RS2U,
    /// 2026-12-31). ETABS's made joints have no such name, and its rows are as the files have them (run RS1N).
    /// </summary>
    internal static double[][]? AtTheirJoints(CsiProMax.ProgramFiles.RunResults y, double[][]? reactions)
    {
        const string made = "~Link";
        if (reactions is null || !y.Joints.Any(j => j.Name.EndsWith(made, StringComparison.Ordinal))) return reactions;
        var at = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var j in y.Joints) at.TryAdd(j.Name, j.Index);
        foreach (var (name, ground) in at)
        {
            if (!name.EndsWith(made, StringComparison.Ordinal) || !at.TryGetValue(name[..^made.Length], out var joint)) continue;
            for (var k = 0; k < 6; k++) reactions[joint][k] += reactions[ground][k];
            reactions[ground] = new double[6];
        }
        return reactions;
    }

    /// <summary>One load case's rows for one call, as the API lays them out; null when the .Y files do not hold the case that way.</summary>
    internal static NumericResults.Read? Rows(CsiProMax.ProgramFiles.RunResults y, List<(string Obj, int Joint)> order, string call, string loadCase)
    {
        var (kind, names) = Calls[call];
        var c = y.Case(loadCase);
        if (c is null || !c.HasResults) return null;
        double[][]? Get(int step) => kind == "Displ" ? y.GetDisplacements(c, step) : AtTheirJoints(y, y.GetReactions(c, step));
        // (step type, step number, values) blocks, joint by joint
        var blocks = new List<(string Type, double Num, double[][] V)>();
        switch (c.Kind)
        {
            case CsiProMax.ProgramFiles.RunCaseKind.LinearStatic when c.Steps == 1:
                if (Get(0) is not { } one) return null;
                blocks.Add(("Single Value", 0, one));
                break;
            case CsiProMax.ProgramFiles.RunCaseKind.LinearMultiStep:
                var all = Enumerable.Range(0, c.Steps).Select(Get).ToList();
                if (all.Any(a => a is null)) return null;
                var n = all[0]!.Length;
                double[][] Env(bool max) => Enumerable.Range(0, n).Select(j => Enumerable.Range(0, 6).Select(q => max ? all.Max(a => a![j][q]) : all.Min(a => a![j][q])).ToArray()).ToArray();
                blocks.Add(("Max", 0, Env(true)));
                blocks.Add(("Min", 0, Env(false)));
                break;
            case CsiProMax.ProgramFiles.RunCaseKind.Modal:
                for (var k = 0; k < c.Steps; k++)
                {
                    if (Get(k) is not { } mode) return null;
                    blocks.Add(("Mode", k + 1, mode));
                }
                break;
            default:
                return null; // nonlinear, dynamic and the rest: the API reads them
        }
        var rows = order.Count * blocks.Count;
        var obj = new string[rows]; var elm = new string[rows]; var type = new string[rows]; var lc = new string[rows];
        var num = new double[rows];
        var v = names.Select(_ => new double[rows]).ToArray();
        var r = 0;
        foreach (var (o, j) in order)
            foreach (var (t, s, vals) in blocks)
            {
                obj[r] = o; elm[r] = y.Joints[j].Name; type[r] = t; lc[r] = loadCase; num[r] = s;
                for (var q = 0; q < 6; q++) v[q][r] = vals[j][q];
                r++;
            }
        var read = new NumericResults.Read { Rows = rows };
        read.Texts.Add(("Obj", obj)); read.Texts.Add(("Elm", elm)); read.Texts.Add(("LoadCase", lc)); read.Texts.Add(("StepType", type));
        read.Numbers.Add(("StepNum", num));
        for (var q = 0; q < 6; q++) read.Numbers.Add((names[q], v[q]));
        return read;
    }

    /// <summary>
    /// Whether the .Y rows are the API's rows for the same load case: the same names in the same order, every value
    /// within <see cref="Same"/> of the case's largest. Null when they are; otherwise the first difference, in words.
    /// </summary>
    internal static string? Differs(NumericResults.Read api, NumericResults.Read mine)
    {
        if (api.Rows != mine.Rows) return $"the program gave {api.Rows} rows, the .Y files {mine.Rows}";
        foreach (var name in new[] { "Obj", "Elm", "StepType" })
        {
            var a = api.Texts.FirstOrDefault(t => t.Name == name).Values;
            var b = mine.Texts.First(t => t.Name == name).Values;
            if (a is null) return $"the program gave no {name}";
            for (var i = 0; i < api.Rows; i++)
                if (!string.Equals((a[i] ?? "").Trim(), b[i], StringComparison.Ordinal)) return $"row {i + 1}: {name} '{a[i]}' from the program, '{b[i]}' from the .Y files";
        }
        foreach (var (name, b) in mine.Numbers)
        {
            var a = api.Numbers.FirstOrDefault(n => n.Name == name).Values;
            if (a is null) return $"the program gave no {name}";
            var big = a.Length == 0 ? 0 : a.Max(Math.Abs);
            for (var i = 0; i < api.Rows; i++)
                if (Math.Abs(a[i] - b[i]) > Same * Math.Max(big, 1e-12)) return $"row {i + 1}: {name} {a[i]:R} from the program, {b[i]:R} from the .Y files";
        }
        return null;
    }
}
