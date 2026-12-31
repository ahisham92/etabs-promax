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
            cases.Add(new RunCase { Name = c.Name, Code = c.Kind, From = c.Second, RecordOffset = c.IndexStart, Results = results });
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

    private double[][]? ByJoint(string family, RunCase c, int step)
    {
        if (JointValues(family, c, step) is not { } all) return null;
        var v = new double[Joints.Count][];
        for (var j = 0; j < v.Length; j++) v[j] = all.AsSpan(6 * j, 6).ToArray();
        return v;
    }

    /// <summary>Each joint's UX, UY, UZ, RX, RY and RZ of a step (a mode, for modes); null when they are not kept.</summary>
    public double[][]? GetDisplacements(RunCase c, int step = 0) => ByJoint("Displ", c, step);

    /// <summary>Each joint's FX, FY, FZ, MX, MY and MZ (0 where it is free); null when they are not kept.</summary>
    public double[][]? GetReactions(RunCase c, int step = 0) => ByJoint("React", c, step);

    /// <summary>The reactions' sum: FX, FY, FZ, and MX, MY, MZ about the origin.</summary>
    public double[]? GetBaseReaction(RunCase c, int step = 0)
    {
        if (JointValues("React", c, step) is not { } r) return null;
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
    /// The program's own participation of a modal case, in its "Case" file: a block of a count and that many pairs (102,
    /// the direction 1 to 6), then a block for each direction of 4 values a mode and 2 more: the factors first, the mass
    /// ratios third. Found again from the files alone (2026-12-31): ETABS's own table of mass ratios of five small models was
    /// looked for in every place of their files, and each direction's column stands once in each larger one, at these places.
    /// </summary>
    private (double[][] Factor, double[][] Ratio)? Participation(RunCase c)
    {
        if (!c.Results.TryGetValue("Case", out var blocks) || FileOf("Case") is not { } f) return null;
        var n = c.Steps;
        for (var b = 0; b < blocks.Count; b++)
        {
            var (start, end) = blocks[b];
            var count = (end - start - 4) / 8;
            if (count is < 1 or > 6 || 4 + 8 * count != end - start || b + count >= blocks.Count || end > f.Length) continue;
            var head = new byte[end - start];
            f.Position = start;
            f.ReadExactly(head);
            var directions = Enumerable.Range(0, (int)count).Select(i => (Mark: BitConverter.ToInt32(head, 4 + 8 * i), Of: BitConverter.ToInt32(head, 8 + 8 * i))).ToList();
            if (BitConverter.ToInt32(head, 0) != count || directions.Any(d => d.Mark != 102 || d.Of is < 1 or > 6)) continue;
            double[][] factor = [.. Enumerable.Range(0, 6).Select(_ => new double[n])], ratio = [.. Enumerable.Range(0, 6).Select(_ => new double[n])];
            for (var i = 0; i < count; i++)
            {
                var (from, to) = blocks[b + 1 + i];
                if (to - from != 8L * (4 * n + 2) || to > f.Length) return null;
                var v = Doubles(f, from, 4 * n + 2);
                v.AsSpan(0, n).CopyTo(factor[directions[i].Of - 1]);
                v.AsSpan(2 * n, n).CopyTo(ratio[directions[i].Of - 1]);
            }
            return (factor, ratio);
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
