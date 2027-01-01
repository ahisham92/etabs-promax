using System.Text;
using System.Text.RegularExpressions;

namespace CsiProMax.ProgramFiles;

/// <summary>The kinds of load case met in the result files so far, each told from the program's own results of that case.</summary>
public enum RunCaseKind { LinearStatic, LinearMultiStep, NonlinearStatic, Modal, Other }

/// <summary>A joint of the analysis model, at its place in every joint result.</summary>
public sealed record RunJoint(int Index, string Name, double X, double Y, double Z);

/// <summary>A load case of a run and where its results are in the result files, step by step.</summary>
public sealed class RunCase
{
    public string Name { get; init; } = "";
    /// <summary>The kind as the file has it: 501, 502, 503, 518 (see <see cref="Kind"/>).</summary>
    public int Code { get; init; }
    /// <summary>
    /// 501 a linear static case, 502 a nonlinear static one, 503 modes: small models of ETABS 23.2 and SAP2000 26.3. 518 a
    /// static case of several steps (wind in many directions): the large building's, whose rows were ETABS's own (2026-12-31).
    /// </summary>
    public RunCaseKind Kind => Code switch { 501 => RunCaseKind.LinearStatic, 502 => RunCaseKind.NonlinearStatic, 503 => RunCaseKind.Modal, 518 => RunCaseKind.LinearMultiStep, _ => RunCaseKind.Other };
    /// <summary>The load case it starts from, or the modes it uses; empty when it has none.</summary>
    public string From { get; init; } = "";
    /// <summary>The nonlinear case it goes on from (a pushover after gravity); empty when it starts from nothing.</summary>
    public string After { get; init; } = "";
    /// <summary>Where the case starts in the .Y index.</summary>
    public long RecordOffset { get; init; }
    /// <summary>The blocks of each result ("Displ", "React", "Frame"...), one per step.</summary>
    public IReadOnlyDictionary<string, List<(long Start, long End)>> Results { get; init; } = new Dictionary<string, List<(long, long)>>();
    /// <summary>The steps (or modes) whose joint displacements were kept: 0 when the case was not run.</summary>
    public int Steps => Results.TryGetValue("Displ", out var d) ? d.Count : 0;
    public bool HasResults => Steps > 0;
    public string KindText => Kind switch { RunCaseKind.LinearStatic => "Linear static", RunCaseKind.LinearMultiStep => "Linear static (multi-step)", RunCaseKind.NonlinearStatic => "Nonlinear static", RunCaseKind.Modal => "Modal", _ => "Type " + Code };
    public override string ToString() => Name;
}

/// <summary>One mode: its eigenvalue, and the program's own factors, mass ratios and their sums for UX, UY, UZ, RX, RY and RZ.</summary>
public sealed record RunMode(int Mode, double Eigenvalue, double[] Factor, double[] Ratio, double[] Sum)
{
    public double Period => Eigenvalue > 0 ? 2 * Math.PI / Math.Sqrt(Eigenvalue) : double.NaN;
    public double Frequency => Eigenvalue > 0 ? Math.Sqrt(Eigenvalue) / (2 * Math.PI) : double.NaN;
    public double CircularFrequency => Eigenvalue > 0 ? Math.Sqrt(Eigenvalue) : double.NaN;
}

/// <summary>The modes of a case. <see cref="FromProgram"/>: whether the files had the program's own mass ratios (none is worked out here).</summary>
public sealed record RunModes(IReadOnlyList<RunMode> Modes, bool FromProgram);

/// <summary>
/// A run's results straight from the files the program leaves beside the model, without the program: opened once, then
/// any load case and step is read by itself, only its own bytes. It reads what ETABS, SAP2000 and SAFE write alike.
///
/// It takes the place of the reader that came from Structa (Ahmed 2026-12-31: "Replace it with our own reader").
/// Every place read here was found in the files of our own runs and set against
/// the program's results: the index and the family list by <see cref="SolverResults"/>, the joints by
/// <see cref="SolvedMembers"/>. The two came out the same, to the last digit, on every load case of the runs compared.
/// The mass ratios' place in the "Case" file was first seen by Structa's author (docs/CREDITS.md), and is checked here
/// by its own size and directions.
/// </summary>
public sealed class RunResults : IDisposable
{
    private readonly Dictionary<string, FileStream?> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, RunCase> _byName = new(StringComparer.OrdinalIgnoreCase);
    private byte[] _index = [];
    private SolvedMembers? _members;

    /// <summary>The model's path without its ending: every result file is this and its own ending.</summary>
    public string BasePath { get; private init; } = "";
    /// <summary>The results' version: 84 ETABS 23.2, 83 SAFE 23.1, 82 SAP2000 26.3.</summary>
    public int Version { get; private init; }
    /// <summary>The engine's units ("N", "mm"), "?" when its log does not say.</summary>
    public (string Force, string Length) Units { get; private init; } = ("?", "?");
    public IReadOnlyList<RunCase> Cases { get; private init; } = [];
    public IReadOnlyList<RunJoint> Joints { get; private set; } = [];
    /// <summary>Each result's file (".Y00"), by its name in the list of the run.</summary>
    public IReadOnlyDictionary<string, string> Families { get; private init; } = new Dictionary<string, string>();

    /// <summary>The frames and shells of the analysis model, read once, when first asked for.</summary>
    public SolvedMembers Members => _members ??= SolvedMembers.Open(BasePath + ".Y_");

    /// <summary>The results beside a model: its own path (.EDB, .sdb, .fdb), any of its result files, or the path without an ending.</summary>
    public static RunResults Open(string path)
    {
        var at = BaseOf(path);
        if (!File.Exists(at + ".Y")) throw new FileNotFoundException("No analysis results next to this model (the .Y file is missing). Run the analysis first.", at + ".Y");
        if (!File.Exists(at + ".Y_")) throw new FileNotFoundException("The analysis model file (.Y_) is missing, so joints and frames can't be named.", at + ".Y_");
        if (!File.Exists(at + ".Y$$")) throw new FileNotFoundException("The list of the result files (.Y$$) is missing.", at + ".Y$$");
        var (version, families) = ReadList(Encoding.Latin1.GetString(Shared(at + ".Y$$")));
        var units = File.Exists(at + ".LOG") ? SolverResults.ReadUnits(Encoding.Latin1.GetString(Shared(at + ".LOG"))) : ("", "");
        var index = Shared(at + ".Y");
        var r = new RunResults { BasePath = at, Version = version, Families = families, Cases = ReadIndex(index, families), Units = units is { Item1.Length: > 0 } ? units : ("?", "?"), _index = index };
        foreach (var c in r.Cases) r._byName.TryAdd(c.Name, c);
        var (names, xyz) = SolvedMembers.OpenJoints(at + ".Y_");
        r.Joints = names.Select((n, k) => new RunJoint(k, n, xyz[3 * k], xyz[3 * k + 1], xyz[3 * k + 2])).ToList();
        return r;
    }

    /// <summary>The path without one of the endings a model or its run's files have.</summary>
    private static string BaseOf(string path)
    {
        path = Path.GetFullPath(path);
        var ext = Path.GetExtension(path);
        return Regex.IsMatch(ext, @"^\.(edb|sdb|fdb|y.*|k_.*|log|out|\$et|e2k|ebk|msh)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? path[..^ext.Length] : path;
    }

    // The program may still have its files open: read beside it.
    private static FileStream Beside(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);

    private static byte[] Shared(string path)
    {
        using var f = Beside(path);
        var b = new byte[f.Length];
        f.ReadExactly(b);
        return b;
    }

    /// <summary>
    /// The list of a run (.Y$$): its version and each result's file ("Resp Displ .Y00"). SAFE 20.1 writes the same as
    /// "RespType: React    ,  File: .Y04   ,  Records: 0" (Ehab's models, 2026-12-24).
    /// </summary>
    public static (int Version, Dictionary<string, string> Families) ReadList(string text)
    {
        var v = Regex.Match(text, @"version:\s*(\d+)");
        var families = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(text, @"^\s*Resp(?:\s+(?<n>\S+)\s+|Type:\s*(?<n>\S+)\s*,\s*File:\s*)(?<f>\.Y\S+)", RegexOptions.Multiline))
            families[m.Groups["n"].Value] = m.Groups["f"].Value.ToUpperInvariant();
        if (families.Count == 0) throw new InvalidDataException("The list of the result files (.Y$$) names no results.");
        return (v.Success ? int.Parse(v.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0, families);
    }

    /// <summary>The load cases of the .Y index, in their own order, each with its results' blocks.</summary>
    public static List<RunCase> ReadIndex(byte[] index, IReadOnlyDictionary<string, string> families)
    {
        var cases = new List<RunCase>();
        foreach (var c in SolverResults.ReadCases(index).DistinctBy(c => c.Number).OrderBy(c => c.Number))
        {
            var results = new Dictionary<string, List<(long, long)>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, file) in families)
                if (c.Steps.TryGetValue(file, out var steps) && steps.Where(s => s.End > s.Start).ToList() is { Count: > 0 } kept) results[name] = kept;
            cases.Add(new RunCase { Name = c.Name, Code = c.Kind, From = c.Second, After = c.After, RecordOffset = c.IndexStart, Results = results });
        }
        return cases;
    }

    public RunCase? Case(string name) => _byName.GetValueOrDefault(name);

    private FileStream? FileOf(string family)
    {
        if (!Families.TryGetValue(family, out var ext)) return null;
        if (_files.TryGetValue(ext, out var had)) return had;
        return _files[ext] = File.Exists(BasePath + ext) ? Beside(BasePath + ext) : null;
    }

    private static double[] Doubles(FileStream f, long at, int count)
    {
        var v = new double[count];
        f.Position = at;
        f.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(v.AsSpan()));
        return v;
    }

    /// <summary>Every joint's six values of one step, one after the other in the joints' order; null when the files do not have them whole.</summary>
    public double[]? JointValues(string family, RunCase c, int step)
    {
        if (!c.Results.TryGetValue(family, out var blocks) || step < 0 || step >= blocks.Count || FileOf(family) is not { } f) return null;
        var (start, end) = blocks[step];
        return end - start == Joints.Count * 48L && end <= f.Length ? Doubles(f, start, Joints.Count * 6) : null;
    }

    /// <summary>
    /// The factor of each of a nonlinear static case's load patterns at every step, from the case's own record ("Case"): the
    /// count of the patterns, their numbers, and from byte 156 and 4 more for each pattern a line of 152 + 8 bytes a pattern for
    /// each state, the factors first. Before its first step stands the state it starts from, all 0 when that is nothing (ETABS 23.2
    /// and SAP2000 26.3, cases of 2, 3 and 4 patterns, 2027-01-01). Null when the record is not of that shape; <see cref="PushoverSteps"/> takes a
    /// factor only when the reactions follow it.
    /// </summary>
    public double[][]? LoadFactors(RunCase c)
    {
        if (!c.Results.TryGetValue("Case", out var blocks) || blocks.Count != 1 || FileOf("Case") is not { } f) return null;
        var (start, end) = blocks[0];
        if (end > f.Length || end - start is < 180 or > 100_000_000) return null;
        var b = new byte[end - start];
        f.Position = start;
        f.ReadExactly(b);
        return Factors(b, c.Steps)?.Steps;
    }

    /// <summary>
    /// What a nonlinear static case's own record says: its load patterns' numbers (from 1), their factors where it starts and at each kept step, in the
    /// patterns' order; null when it is not of that shape. Until 2027-01-01 the lines were looked for where they stand with four patterns, so a case of two or
    /// three had wrong shares of its loads (ES3: two and three patterns; RS1P, RS2U: three and four).
    /// </summary>
    public static (int[] Patterns, double[] Start, double[][] Steps)? Factors(byte[] record, int steps)
    {
        if (record.Length < 4 || BitConverter.ToInt32(record, 0) is var n && n is < 1 or > 5000) return null;
        long first = 156 + 4L * n, line = 152 + 8L * n;
        if (first + line * steps + 8L * n > record.Length) return null;
        double[] Line(int at) => [.. Enumerable.Range(0, n).Select(k => BitConverter.ToDouble(record, (int)(first + line * at) + 8 * k))];
        return ([.. Enumerable.Range(0, n).Select(k => BitConverter.ToInt32(record, 4 + 4 * k))], Line(0), [.. Enumerable.Range(1, steps).Select(Line)]);
    }

    /// <summary>
    /// The joints' masses to the last digit (UX, UY, UZ, RX, RY, RZ in the run's own units), in the joints' order, from the run's .K_J file: six numbers
    /// a joint, and at the end the three rows of the masses' sums (SAP2000 26.3, RS2W and RS2X, 2026-12-31). Null when the file is not of that shape
    /// or its first sum is more than the joints hold.
    /// </summary>
    public double[][]? JointMasses()
    {
        var path = BasePath + ".K_J";
        if (!File.Exists(path)) return null;
        using var f = Beside(path);
        if (Joints.Count == 0 || f.Length != 48L * (Joints.Count + 3)) return null;
        var v = Doubles(f, 0, 6 * (Joints.Count + 3));
        if (!v.All(double.IsFinite)) return null;
        var rows = Enumerable.Range(0, Joints.Count).Select(j => v.AsSpan(6 * j, 6).ToArray()).ToArray();
        var (sum, all) = (v[6 * Joints.Count], rows.Sum(r => r[0]));
        return rows.All(r => r[0] >= 0 && r[1] >= 0) && sum > 0 && sum <= all * (1 + 1e-9) ? rows : null;
    }

    /// <summary>
    /// The factor of every load pattern of the model at each kept step of a nonlinear static case, what it goes on from included, or of a direct
    /// history without load patterns of its own (the case it goes on from, as that ends). Every case has a line for its
    /// start before them (RS1P and RS2U of 2026-12-31: every frame's ends follow from these to the last digit). Null when the record is not of that shape.
    /// </summary>
    public double[][]? StepFactors(RunCase c)
    {
        double[]? before = null;
        if (c.After.Length > 0)
        {
            if (Case(c.After) is not { HasResults: true, Code: 502 } first || first == c || StepFactors(first) is not { } had) return null;
            before = had[^1];
        }
        var none = new double[Members.Patterns.Count];
        if (c.Code == 509) return [.. Enumerable.Repeat(before ?? none, c.Steps)];
        if (c.Code != 502 || !c.Results.TryGetValue("Case", out var blocks) || blocks.Count != 1 || FileOf("Case") is not { } f) return null;
        var (start, end) = blocks[0];
        // SAP2000 writes the last of its last case's record only when it lets the files go (RS14, 2027-01-01): what is there is enough when every step's line is
        end = Math.Min(end, f.Length);
        if (end - start is < 180 or > 100_000_000) return null;
        var b = new byte[end - start];
        f.Position = start;
        f.ReadExactly(b);
        // the files seen have up to four patterns in a case; no more than 42 are taken until one with more is seen
        if (Factors(b, c.Steps) is not { } read || read.Patterns.Length > 42 || read.Patterns.Any(p => p < 1 || p > none.Length)) return null;
        for (var k = 0; k < read.Patterns.Length; k++) if (Math.Abs(read.Start[k] - (before ?? none)[read.Patterns[k] - 1]) is not <= 1e-9) return null;
        var steps = new double[c.Steps][];
        for (var s = 0; s < steps.Length; s++)
        {
            steps[s] = [.. before ?? none];
            for (var k = 0; k < read.Patterns.Length; k++) steps[s][read.Patterns[k] - 1] += read.Steps[s][k];
        }
        return steps;
    }

    private double[][]? ByJoint(string family, RunCase c, int step)
    {
        return JointValues(family, c, step) is { } all ? EachJoint(all) : null;
    }

    /// <summary>The values of <see cref="JointValues"/>, six for each joint. It reads nothing, so it need not wait for whoever reads the files.</summary>
    public static double[][] EachJoint(double[] all)
    {
        var v = new double[all.Length / 6][];
        for (var j = 0; j < v.Length; j++) v[j] = all.AsSpan(6 * j, 6).ToArray();
        return v;
    }

    /// <summary>Each joint's UX, UY, UZ, RX, RY and RZ of a step (a mode, for modes); null when they are not kept.</summary>
    public double[][]? GetDisplacements(RunCase c, int step = 0) => ByJoint("Displ", c, step);

    /// <summary>
    /// Each joint's FX, FY, FZ, MX, MY and MZ (0 where it is free), its springs' forces included; null when they are not kept.
    /// The files keep what the supports give and what the springs give apart, and ETABS's tables have the sum: a joint on
    /// a point spring had a reaction of 0 here, and the base reactions were short of the springs (found on its run RS1N, 2026-12-31).
    /// </summary>
    public double[][]? GetReactions(RunCase c, int step = 0)
    {
        if (Reactions(c, step) is not { } all) return null;
        var v = new double[Joints.Count][];
        for (var j = 0; j < v.Length; j++) v[j] = all.AsSpan(6 * j, 6).ToArray();
        return v;
    }

    private double[]? Reactions(RunCase c, int step)
    {
        if (JointValues("React", c, step) is not { } all) return null;
        if (!c.Results.TryGetValue("Spring", out var blocks) || blocks.Count == 0) return all;
        if (step >= blocks.Count || FileOf("Spring") is not { } f) return null;
        var (start, end) = blocks[step];
        var n = Joints.Count;
        // SAP2000 ends the file after the last joint with a spring: the joints after it are not in its last step. They have none when the step
        // before it in the file says nothing of them either (RS7, 2027-01-01).
        if (end > f.Length && end - start == 48L * n && f.Length > start && (f.Length - start) % 48 == 0 && start >= 48L * n)
        {
            var there = (int)((f.Length - start) / 8);
            if (Doubles(f, start - 48L * n + 8L * there, 6 * n - there).Any(v => v != 0)) return null;
            var last = Doubles(f, start, there);
            for (var k = 0; k < there; k++) all[k] += last[k];
            return all;
        }
        if (end > f.Length) return null;
        // a linear case or a mode: six forces for every joint, as the reactions
        if (end - start == 48L * n)
        {
            var linear = Doubles(f, start, 6 * n);
            for (var k = 0; k < all.Length; k++) all[k] += linear[k];
            return all;
        }
        // a nonlinear one: where each joint's record is, then the records. A record is a count and as many energies of 16 bytes, with the
        // six forces before them for a joint that has springs.
        if (end - start < 12L * n) return null;
        var block = new byte[end - start];
        f.Position = start;
        f.ReadExactly(block);
        for (var j = 0; j < n; j++)
        {
            long at = BitConverter.ToInt64(block, 8 * j) - start, next = j + 1 < n ? BitConverter.ToInt64(block, 8 * j + 8) - start : block.Length, size = next - at;
            if (at < 8L * n || size < 4 || next > block.Length) return null;
            if (4 + 16L * BitConverter.ToInt32(block, (int)at) == size) continue;
            if (size < 52 || 52 + 16L * BitConverter.ToInt32(block, (int)at + 48) != size) return null;
            for (var k = 0; k < 6; k++) all[6 * j + k] += BitConverter.ToDouble(block, (int)at + 8 * k);
        }
        return all;
    }

    /// <summary>The reactions' sum: FX, FY, FZ, and MX, MY, MZ about the origin.</summary>
    public double[]? GetBaseReaction(RunCase c, int step = 0)
    {
        return Reactions(c, step) is { } r ? BaseOf(r) : null;
    }

    /// <summary>The same of forces given: six at each joint.</summary>
    public double[] BaseOf(double[][] forces) => BaseOf([.. forces.SelectMany(f => f)]);

    private double[] BaseOf(double[] r)
    {
        var t = new double[6];
        for (var j = 0; j < Joints.Count; j++)
        {
            var p = Joints[j];
            var q = r.AsSpan(6 * j, 6);
            t[0] += q[0]; t[1] += q[1]; t[2] += q[2];
            t[3] += q[3] + p.Y * q[2] - p.Z * q[1];
            t[4] += q[4] + p.Z * q[0] - p.X * q[2];
            t[5] += q[5] + p.X * q[1] - p.Y * q[0];
        }
        return t;
    }

    private List<SolvedMembers.Link>? _links;
    private bool _linksRead;

    /// <summary>The links of the analysis model, in the order of their forces; null when they could not be read.</summary>
    public IReadOnlyList<SolvedMembers.Link>? Links
    {
        get
        {
            if (!_linksRead) { _links = SolvedMembers.OpenLinks(BasePath + ".Y_"); if (_links?.Any(l => l.I >= Joints.Count || l.J >= Joints.Count) == true) _links = null; _linksRead = true; }
            return _links;
        }
    }

    /// <summary>
    /// The forces each link puts on its two joints in a step of a linear case or a mode: FX, FY, FZ, MX, MY and MZ at the I end,
    /// then at the J end, in global axes. Null when they are not kept (a nonlinear case keeps its links' state in another file).
    /// </summary>
    public double[][]? GetLinkJointForces(RunCase c, int step = 0)
    {
        if (Links is not { Count: > 0 } links || !c.Results.TryGetValue("JFLink", out var blocks) || step < 0 || step >= blocks.Count || FileOf("JFLink") is not { } f) return null;
        var (start, end) = blocks[step];
        if (end - start != 96L * links.Count || end > f.Length) return null;
        var all = Doubles(f, start, 12 * links.Count);
        return [.. links.Select((_, k) => all.AsSpan(12 * k, 12).ToArray())];
    }

    /// <summary>
    /// Each link's own P, V2, V3, T, M2 and M3 (none for a link without axes) at its I end and at its J end, from the forces on its joints, turned into its local axes.
    /// ETABS's own table of the run RS1 (2026-12-31) has the same for its nine links, one of them leaning and turned, in every linear
    /// case and mode compared. No link there had a torsion or a moment M2 at its J end: their signs follow the others'.
    /// </summary>
    public (double[] I, double[] J)[]? GetLinkForces(RunCase c, int step = 0)
    {
        if (GetLinkJointForces(c, step) is not { } on) return null;
        return [.. Links!.Select((l, k) =>
        {
            if (l.Axes.Length == 0) return ([], []);
            double[] Turned(int from, double sign) { var v = Along(l.Axes, on[k], from); var m = Along(l.Axes, on[k], from + 3); return [sign * v[0], sign * v[1], sign * v[2], sign * m[0], -sign * m[1], sign * m[2]]; }
            return (Turned(0, -1), Turned(6, 1));
        })];
    }

    /// <summary>
    /// Each link's U1, U2, U3, R1, R2 and R3 in a step of a linear case or a mode, from its joints' movements: the J end's less the I
    /// end's in its local axes, the shears less what the I end's turning gives them over the link's length (CSI's Analysis Reference,
    /// Link/Support internal deformations, with the shear taken at the J end as ETABS sets it when nothing else is given). The same as ETABS's
    /// table of the run RS1; its links stood on fixed ends, so the turning's part is by CSI's text alone.
    /// </summary>
    public double[][]? GetLinkDeformations(RunCase c, int step = 0)
    {
        if (Links is not { Count: > 0 } links || !c.Results.ContainsKey("JFLink") || JointValues("Displ", c, step) is not { } u) return null;
        return [.. links.Select(l =>
        {
            if (l.Axes.Length == 0) return [];
            double[] a = Along(l.Axes, u, 6 * l.I), b = Along(l.Axes, u, 6 * l.J), ra = Along(l.Axes, u, 6 * l.I + 3), rb = Along(l.Axes, u, 6 * l.J + 3);
            RunJoint p = Joints[l.I], q = Joints[l.J];
            var length = Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y) + (q.Z - p.Z) * (q.Z - p.Z));
            return new[] { b[0] - a[0], b[1] - a[1] - length * ra[2], b[2] - a[2] + length * ra[1], rb[0] - ra[0], rb[1] - ra[1], rb[2] - ra[2] };
        })];
    }

    private List<string>? _hinges;

    /// <summary>The names of the program's hinges on frames; a link says which of them it stands for (<see cref="SolvedMembers.Link.Hinge"/>, from 1).</summary>
    public IReadOnlyList<string> Hinges => _hinges ??= SolvedMembers.OpenHinges(BasePath + ".Y_");

    /// <summary>
    /// A time history worked out from modes ("DisplHist"): its modes' case, and how much each mode answers with at every step, a line of
    /// steps for each mode; after them come the case's own functions. The movements of a step are the modes' shapes so added: SAP2000 26.3's own
    /// of 101 steps to the last digit (RS2U, 2026-12-31). Null when it is another kind of case or is not whole.
    /// </summary>
    /// <param name="steps">How many steps the load case keeps, its start included.</param>
    /// <param name="of">"DisplHist", or how fast each mode moves ("VelocHist") and how its speed changes ("AccelHist"), which have the same lines
    /// (each joint's relative velocities and accelerations of RS2N are the modes' so added, SAP2000 26.3, 2027-01-01).</param>
    public (RunCase Modal, double[][] Of, double[][] Given)? GetHistory(RunCase c, int steps, string of = "DisplHist")
    {
        if (c.Code is not (505 or 506) || c.After.Length > 0 || steps < 1 || Case(c.From) is not { Kind: RunCaseKind.Modal, HasResults: true } modal) return null;
        if (!c.Results.TryGetValue(of, out var blocks) || blocks.Count != 1 || FileOf(of) is not { } f) return null;
        var (start, end) = blocks[0];
        var lines = (end - start) / 8 / steps;
        if (end > f.Length || (end - start) != 8 * steps * lines || lines < modal.Steps || c.Code == 506 && lines != modal.Steps) return null;
        double[] Line(long m) => Doubles(f, start + 8L * steps * m, steps);
        return (modal, [.. Enumerable.Range(0, modal.Steps).Select(m => Line(m))], [.. Enumerable.Range(modal.Steps, (int)lines - modal.Steps).Select(m => Line(m))]);
    }

    /// <summary>
    /// The mass at each joint that a support holds still, in X, Y and Z: 0 where the joint is free that way. When the ground moves, a support pushes
    /// this mass too, which is in no mode: a history's reactions are short by it times the ground's acceleration (RS1P in ETABS 23.2: 9.6532 of
    /// its 150.03, to the last digit of its base reactions; each joint's in SAP2000 26.3, RS2U, 2027-01-01). From the solver's own lists of
    /// equations (.K_I: a number past the last equation is a support's) and of masses (.K_J); null when they are not beside the model.
    /// </summary>
    public double[][]? SupportMasses() => Masses() is { } all && HeldWays() is { } held ? [.. held.Select((h, j) => Enumerable.Range(0, 3).Select(k => h[k] ? all[6 * j + k] : 0).ToArray())] : null;

    /// <summary>Which of its six ways each joint is held by a support, from the solver's own numbering (.K_I): what is held is numbered after everything it solves for. Null when that is not beside the model.</summary>
    public bool[][]? HeldWays()
    {
        string equations = BasePath + ".K_I", diagonal = BasePath + ".K_M";
        if (!File.Exists(equations) || !File.Exists(diagonal)) return null;
        using var e = Beside(equations); using var d = Beside(diagonal);
        int n = Joints.Count; long last = d.Length / 8;
        if (e.Length < 24L * n || d.Length % 8 != 0 || last == 0) return null;
        var numbers = new byte[24 * n];
        e.ReadExactly(numbers);
        return [.. Enumerable.Range(0, n).Select(j => Enumerable.Range(0, 6).Select(k => BitConverter.ToInt32(numbers, 24 * j + 4 * k) > last).ToArray())];
    }

    /// <summary>The mass at each joint, six values a joint (X, Y, Z and about them), from the solver's own list (.K_J); null when it is not beside the model or was not read right.</summary>
    public double[]? Masses()
    {
        var masses = BasePath + ".K_J";
        if (!File.Exists(masses)) return null;
        using var m = Beside(masses);
        var n = Joints.Count;
        if (m.Length != 48L * n + 144) return null;
        var all = Doubles(m, 0, 6 * n + 18);
        // the list ends with the whole mass each way, which says that it was read right
        for (var k = 0; k < 3; k++) { var sum = 0.0; for (var j = 0; j < n; j++) sum += all[6 * j + k]; if (Math.Abs(sum - all[6 * n + 7 * k]) > 1e-9 * Math.Abs(sum)) return null; }
        return all;
    }

    private Dictionary<string, (double[] Times, double[] Values)>? _functions;

    /// <summary>
    /// The points of a function (a response spectrum's periods and values, a time history's times and values) as the analysis
    /// used them, a code's spectrum worked out by the program too; null when the files have none of that name. From RS1P and RS2N of 2026-12-31.
    /// </summary>
    public (double[] Times, double[] Values)? FunctionPoints(string name) =>
        (_functions ??= SolvedMembers.OpenFunctions(BasePath + ".Y_")).TryGetValue(name.Trim(), out var f) ? f : null;

    /// <summary>How many steps of a nonlinear or history case the program kept its links, panel zones and hinges for.</summary>
    public int LinkSteps(RunCase c) => c.Results.TryGetValue("Link", out var blocks) ? blocks.Count : 0;

    /// <summary>
    /// Each link's U1, U2, U3, R1, R2, R3 and its own P, V2, V3, T, M2, M3 in a step of a nonlinear static case, a direct history or a
    /// modal history, in its local axes, as the program kept them. The links of the program's hinges and panel zones are among them; a
    /// hinge's deformation is its whole one, elastic part included, which is not the plastic one of ETABS's table. Null when they are not kept
    /// or are laid out in a way not met yet.
    ///
    /// The same as ETABS's own tables on its run RS1P (2026-12-31): the forces of 61 hinges in a pushover of 37 steps, a direct history of
    /// 61 and a gravity case (13,167 values), and the forces and deformations of two panel zones in those and in a linear modal history of 101
    /// steps; and of drawn links in its run RS1N (see <see cref="GetLinkStateForces"/>).
    /// </summary>
    public (double[] Moved, double[] Force)[]? GetLinkStates(RunCase c, int step = 0)
    {
        const int size = 381; // int32 a number, 47 doubles (forces on both joints in global axes, 12 not used, 12 deformations, forces, energies) and a byte
        if (Links is not { Count: > 0 } links || !c.Results.TryGetValue("Link", out var blocks) || step < 0 || step >= blocks.Count || FileOf("Link") is not { } f) return null;
        var (start, end) = blocks[step];
        var n = links.Count;
        if (end > f.Length) return null;
        if (end - start == 14L * 8 * n || end - start == 20L * 8 * n)
        {
            // a modal history: every link's six deformations, then every link's six forces, then two energies each (a nonlinear one has eight)
            var all = Doubles(f, start, 12 * n);
            return [.. links.Select((_, k) => (all.AsSpan(6 * k, 6).ToArray(), all.AsSpan(6 * (n + k), 6).ToArray()))];
        }
        if (end - start < (8L + size) * n) return null; // a multilinear link has 48 bytes more, after its energies
        var block = new byte[end - start];
        f.Position = start;
        f.ReadExactly(block);
        var states = new (double[], double[])[n];
        for (var k = 0; k < n; k++)
        {
            var at = BitConverter.ToInt64(block, 8 * k) - start;
            if (at < 8L * n || at + size > block.Length) return null;
            double[] Six(int from) => [.. Enumerable.Range(from, 6).Select(q => BitConverter.ToDouble(block, (int)at + 4 + 8 * q))];
            states[k] = (Six(24), Six(36));
        }
        return states;
    }

    /// <summary>
    /// Each link's P, V2, V3, T, M2 and M3 at its I end and its J end in a step of a nonlinear static case, a direct history or a modal
    /// history, as ETABS's table "Element Forces - Links" gives them: the program keeps the J end's, and the I end's moments are larger by
    /// the shears times the link's length. The same as ETABS's table for eight kinds of links 3.5 m and 3.64 m long, one leaning and two
    /// turned, in a nonlinear static case of 3 steps and a nonlinear modal history of 101 (its run RS1N, 2026-12-31). All had their shear
    /// at the J end, as ETABS sets it when nothing else is given.
    /// </summary>
    public (double[] I, double[] J)[]? GetLinkStateForces(RunCase c, int step = 0)
    {
        if (GetLinkStates(c, step) is not { } states) return null;
        return [.. states.Select((s, k) =>
        {
            var l = Links![k];
            if (l.Axes.Length == 0) return (s.Force, s.Force);
            RunJoint p = Joints[l.I], q = Joints[l.J];
            var length = Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y) + (q.Z - p.Z) * (q.Z - p.Z));
            var f = s.Force;
            return (new[] { f[0], f[1], f[2], f[3], f[4] + length * f[2], f[5] + length * f[1] }, f);
        })];
    }

    /// <summary>
    /// A nonlinear static case's energy at every step, eleven numbers each, the last thing in its record in the index: what its loads put in less the work of a P-delta pull (the
    /// last number), what does not balance, what is stored, and seven that have been 0 in every run seen, what they are not being known (RS15, RS2N and RS18 of SAP2000 26.3,
    /// 2027-01-01). Null when they are not there or do not balance.
    /// </summary>
    public double[][]? GetEnergy(RunCase c)
    {
        if (c.Code != 502 || !c.HasResults) return null;
        var end = Cases.Where(x => x.RecordOffset > c.RecordOffset).Select(x => x.RecordOffset).DefaultIfEmpty(_index.Length).Min();
        var start = end - 88L * c.Steps;
        if (start <= c.RecordOffset) return null;
        var steps = Enumerable.Range(0, c.Steps).Select(t => Enumerable.Range(0, 11).Select(k => BitConverter.ToDouble(_index, (int)start + 88 * t + 8 * k)).ToArray()).ToArray();
        return steps.All(v => v.All(double.IsFinite) && Math.Abs(v[0] - v[10] - v[1] - v[2] - v[3..10].Sum()) <= 1e-6 * (Math.Abs(v[0]) + Math.Abs(v[2]))) ? steps : null;
    }

    /// <summary>
    /// What each shell of four corners adds to the energy its table calls hysteretic, in a step of a nonlinear static case (RS15, all 33 steps of five cases); null where one of another kind
    /// is among them or they are not kept.
    /// </summary>
    public double[]? GetShellEnergy(RunCase c, int step)
    {
        const int size = 1177, place = 912;
        if (!c.Results.TryGetValue("Shell", out var blocks) || step < 0 || step >= blocks.Count || FileOf("Shell") is not { } f) return null;
        var (start, end) = blocks[step];
        if (end > f.Length || end - start < 8 || (end - start) % (size + 8) != 0) return null;
        var block = new byte[end - start];
        f.Position = start;
        f.ReadExactly(block);
        var n = (int)((end - start) / (size + 8));
        var made = new double[n];
        for (var k = 0; k < n; k++)
        {
            if (BitConverter.ToInt64(block, 8 * k) - start != 8L * n + (long)size * k) return null;
            made[k] = BitConverter.ToDouble(block, 8 * n + size * k + place);
        }
        return made;
    }

    /// <summary>Whether every link's energy in a step is only stored: none of it spent, whose three numbers beside it are not known yet; the one after them is its part of the P-delta energy, which the totals hold already (RS15's NP). Less than a billionth of what the case takes in is rounding.</summary>
    public bool LinksOnlyStore(RunCase c, int step)
    {
        const int size = 381, place = 4 + 8 * 43;
        if (Links is not { Count: > 0 } links) return true;
        if (!c.Results.TryGetValue("Link", out var blocks) || step < 0 || step >= blocks.Count || FileOf("Link") is not { } f) return false;
        var (start, end) = blocks[step];
        if (end > f.Length || end - start < (8L + size) * links.Count) return false;
        var block = new byte[end - start];
        f.Position = start;
        f.ReadExactly(block);
        var nothing = 1e-9 * (GetEnergy(c)?.Max(v => Math.Abs(v[0])) ?? 0);
        for (var k = 0; k < links.Count; k++)
        {
            var at = BitConverter.ToInt64(block, 8 * k) - start + place;
            if (at < 0 || at + 32 > block.Length) return false;
            for (var q = 0; q < 3; q++) if (!(Math.Abs(BitConverter.ToDouble(block, (int)at + 8 * q)) <= nothing)) return false;
        }
        return true;
    }

    private static double[] Along(double[] axes, double[] v, int from) => [.. Enumerable.Range(0, 3).Select(k => axes[3 * k] * v[from] + axes[3 * k + 1] * v[from + 1] + axes[3 * k + 2] * v[from + 2])];

    /// <summary>Whether the program kept frame forces for the case: it does for nonlinear ones; the linear ones' it works out when they are asked for.</summary>
    public bool HasFrameForces(RunCase c) => c.Results.ContainsKey("Frame");

    /// <summary>
    /// Each frame element's P, V2, V3, T, M2 and M3 at its I end and its J end, in the analysis model's order; null when
    /// they are not kept. A step's block starts with where each element's values are in the file.
    /// </summary>
    public (double[] I, double[] J)[]? GetFrameEndForces(RunCase c, int step = 0)
    {
        if (!c.Results.TryGetValue("Frame", out var blocks) || step < 0 || step >= blocks.Count || FileOf("Frame") is not { } f) return null;
        var (start, end) = blocks[step];
        if (end > f.Length || end - start < 8) return null;
        var block = new byte[end - start];
        f.Position = start;
        f.ReadExactly(block);
        var first = BitConverter.ToInt64(block, 0) - start; // the first element's values follow the list of places
        if (first < 8 || first % 8 != 0 || first > block.Length) return null;
        var ends = new (double[], double[])[first / 8];
        for (var k = 0; k < ends.Length; k++)
        {
            var at = BitConverter.ToInt64(block, 8 * k) - start;
            if (at < first || at + 96 > block.Length) return null;
            double[] Six(int from) => [.. Enumerable.Range(0, 6).Select(q => BitConverter.ToDouble(block, (int)at + from + 8 * q))];
            ends[k] = (Six(0), Six(48));
        }
        return ends;
    }

    /// <summary>A modal case's modes; null when the case is not one or its eigenvalues are not where every run had them.</summary>
    public RunModes? GetModal(RunCase c)
    {
        if (c.Kind != RunCaseKind.Modal || !c.HasResults) return null;
        if (SolverResults.EigenvaluesAt(_index, (int)c.RecordOffset, c.Steps) is not { } ev) return null;
        var own = Participation(c);
        var sum = new double[6];
        var modes = new List<RunMode>();
        for (var k = 0; k < c.Steps; k++)
        {
            var ratio = own?.Ratio.Select(r => r[k]).ToArray() ?? new double[6];
            for (var d = 0; d < 6; d++) sum[d] += ratio[d];
            modes.Add(new RunMode(k + 1, ev[k], own?.Factor.Select(r => r[k]).ToArray() ?? new double[6], ratio, [.. sum]));
        }
        return new RunModes(modes, own is not null);
    }

    /// <summary>
    /// The damping that the links' dampers and the materials' own add to each mode, as a part of critical: the first numbers of a modal case's first "Case" block, one a mode for the
    /// links and then one a mode for the materials (ETABS 23.2: RX3 and RX4, whose 15 modes' damping they make to the last digit shown, 2027-01-01)
    /// (SAP2000 26.3: with a spectrum's own damping they are the table "Response Spectrum Modal Information" of RS2N, 2027-01-01). Null when they are not there.
    /// </summary>
    public double[]? AddedDamping(RunCase c)
    {
        if (c.Kind != RunCaseKind.Modal || !c.Results.TryGetValue("Case", out var blocks) || blocks.Count < 2 || FileOf("Case") is not { } f) return null;
        var (start, end) = blocks[0];
        if (end - start < 16L * c.Steps || end > f.Length) return null;
        double[] links = Doubles(f, start, c.Steps), materials = Doubles(f, start + 8L * c.Steps, c.Steps);
        double[] z = [.. links.Zip(materials, (a, b) => a + b)];
        return z.All(v => double.IsFinite(v) && v is >= 0 and < 10) ? z : null;
    }

    /// <summary>
    /// A modal case's participation as the program's two tables of it have it: each mode's eigenvalue (that of a Ritz vector without mass is the program's largest),
    /// its factor each way, and how much of each load the modes take, static and dynamic, as a part of the whole: a ground acceleration (102, 1 to 6 the way), a load
    /// pattern (101, its number) or a link's own (110). Null when it is laid out in a way not met yet. From RS2N, RS6, RS10 and RS15 (SAP2000 26.3, 2027-01-01).
    /// </summary>
    public (double[] Eigenvalues, double[][] Factor, List<(int Mark, int Of, double Static, double Dynamic)> Taken)? GetParticipation(RunCase c)
    {
        if (c.Kind != RunCaseKind.Modal || !c.HasResults || Participation(c) is not { } own) return null;
        if ((SolverResults.EigenvaluesAt(_index, (int)c.RecordOffset, c.Steps) ?? SolverResults.EigenvaluesAt(_index, (int)c.RecordOffset, c.Steps, mark: 1002)) is not { } ev) return null;
        return (ev, own.Factor, own.Taken);
    }

    /// <summary>
    /// The program's own participation of a modal case, in its "Case" file: a block of a count and that many pairs (102,
    /// the direction 1 to 6; Ritz vectors can start from load patterns, 101, and links, 110, too), then a block for each direction of 4 values a mode and 2 more: the factors first, the mass
    /// ratios third. Found again from the files alone (2026-12-31): ETABS's own table of mass ratios of five small models was
    /// looked for in every place of their files, and each direction's column stands once in each larger one, at these places.
    /// </summary>
    private (double[][] Factor, double[][] Ratio, List<(int Mark, int Of, double Static, double Dynamic)> Taken)? Participation(RunCase c)
    {
        if (!c.Results.TryGetValue("Case", out var blocks) || FileOf("Case") is not { } f) return null;
        var n = c.Steps;
        for (var b = 0; b < blocks.Count; b++)
        {
            var (start, end) = blocks[b];
            var count = (end - start - 4) / 8;
            if (count < 1 || 4 + 8 * count != end - start || b + count >= blocks.Count || end > f.Length) continue;
            var head = new byte[end - start];
            f.Position = start;
            f.ReadExactly(head);
            var directions = Enumerable.Range(0, (int)count).Select(i => (Mark: BitConverter.ToInt32(head, 4 + 8 * i), Of: BitConverter.ToInt32(head, 8 + 8 * i))).ToList();
            if (BitConverter.ToInt32(head, 0) != count || !directions.Exists(d => d.Mark == 102) || directions.Any(d => d.Mark is not (101 or 102 or 110) || d.Of < 1 || d.Mark == 102 && d.Of > 6)) continue;
            double[][] factor = [.. Enumerable.Range(0, 6).Select(_ => new double[n])], ratio = [.. Enumerable.Range(0, 6).Select(_ => new double[n])];
            var taken = new List<(int, int, double, double)>();
            for (var i = 0; i < count; i++)
            {
                var (from, to) = blocks[b + 1 + i];
                if (to - from != 8L * (4 * n + 2) || to > f.Length) return null;
                var v = Doubles(f, from, 4 * n + 2);
                taken.Add((directions[i].Mark, directions[i].Of, v[(3 * n)..(4 * n)].Sum(), v[(2 * n)..(3 * n)].Sum()));
                if (directions[i].Mark != 102) continue;
                v.AsSpan(0, n).CopyTo(factor[directions[i].Of - 1]);
                v.AsSpan(2 * n, n).CopyTo(ratio[directions[i].Of - 1]);
            }
            return (factor, ratio, taken);
        }
        return null;
    }

    /// <summary>Lets the result files go, so the program can write them again; the next value asked for opens them once more.</summary>
    public void Dispose()
    {
        foreach (var f in _files.Values) f?.Dispose();
        _files.Clear();
    }
}
