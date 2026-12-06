using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace EtabsY;

/// <summary>Units the analysis ran in, read from the .LOG ("N, mm, C, sec").</summary>
public sealed class YUnits
{
    public string Force { get; init; } = "?";
    public string Length { get; init; } = "?";
    public string Temperature { get; init; } = "?";
    public string Time { get; init; } = "sec";
    public bool Known => Force != "?";
    public string Moment => $"{Force}-{Length}";
    public override string ToString() => Known ? $"{Force}, {Length}, {Temperature}, {Time}" : "unknown";
}

/// <summary>Frame element forces at its two ends, in ETABS output convention (P, V2, V3, T, M2, M3; local axes).</summary>
public sealed class FrameEndForces
{
    public double[] I { get; init; }   // at the I end (station 0)
    public double[] J { get; init; }   // at the J end (station = length)
}

public sealed class ModeRow
{
    public int Mode { get; init; }
    public double Eigenvalue { get; init; }        // ω², rad²/s²
    public double Period => Eigenvalue > 0 ? 2 * Math.PI / Math.Sqrt(Eigenvalue) : double.NaN;
    public double Frequency => Eigenvalue > 0 ? Math.Sqrt(Eigenvalue) / (2 * Math.PI) : double.NaN;
    public double CircularFrequency => Eigenvalue > 0 ? Math.Sqrt(Eigenvalue) : double.NaN;
    /// <summary>Participation factors Σ m·r·φ for UX, UY, UZ, RX, RY, RZ (rotations about the global origin).</summary>
    public double[] Factor { get; init; } = new double[6];
    /// <summary>Participating mass ratios for UX, UY, UZ, RX, RY, RZ.</summary>
    public double[] Ratio { get; init; } = new double[6];
    /// <summary>Running sums of the ratios.</summary>
    public double[] Sum { get; init; } = new double[6];
    /// <summary>φᵀMφ of the stored mode shape: 1 when the shape and mass map are read correctly.</summary>
    public double GeneralizedMass { get; init; }
}

public sealed class ModalResults
{
    public YCase Case { get; init; }
    public List<ModeRow> Modes { get; } = new();
    /// <summary>Total mass on active DOFs per direction (UX, UY, UZ; RX, RY, RZ about the global origin).</summary>
    public double[] TotalMass { get; init; } = new double[6];
    public bool MassKnown { get; init; }
    /// <summary>True when the factors and ratios are ETABS's own (from the case data file); false when computed here.</summary>
    public bool FromEtabs { get; set; }
    /// <summary>Largest difference between ETABS's UX/UY/UZ ratios and the ones recomputed from shapes and masses.</summary>
    public double CrossCheck { get; set; } = double.NaN;
}

/// <summary>
/// ETABS analysis results read straight from the result files next to the .EDB, without ETABS running.
/// Open once, then ask for any case and step: only the bytes for that answer are read.
/// <code>
/// using var r = EtabsResults.Open(@"C:\models\Tower.EDB");
/// var dead = r.Case("Dead");
/// double[][] u = r.GetDisplacements(dead);   // [joint][UX, UY, UZ, RX, RY, RZ]
/// </code>
/// </summary>
public sealed class EtabsResults : IDisposable
{
    public string BasePath { get; private set; }
    public string ModelName => Path.GetFileName(BasePath);
    public YManifest Manifest { get; private set; }
    public YUnits Units { get; private set; } = new();
    public IReadOnlyList<YJoint> Joints => model.Joints;
    public IReadOnlyList<YFrame> Frames => model.Frames;
    /// <summary>The frame sections of the analysis model, with the properties ETABS analysed them with.</summary>
    public IReadOnlyList<YSection> Sections => model.Sections;
    public int ShellCount => model.ShellCount;
    public IReadOnlyList<string> LoadPatterns => model.LoadPatterns;
    public IReadOnlyList<YCase> Cases => dir.Cases;
    public int Equations { get; private set; }
    public string ProgramLine { get; private set; }
    public DateTime ResultsTime { get; private set; }
    public TimeSpan OpenTime { get; private set; }
    /// <summary>Anything the reader could not settle, in plain words.</summary>
    public List<string> Notes { get; } = new();
    /// <summary>Eigenvalues the .LOG printed per case (for cross-checking), when the .LOG exists.</summary>
    public Dictionary<string, List<double>> LogEigenvalues { get; } = new(StringComparer.OrdinalIgnoreCase);

    YModelIndex model;
    YDirectory dir;
    readonly Dictionary<string, YDataFile> files = new(StringComparer.OrdinalIgnoreCase);
    int[] eqMap;      // joint*6+dof → 1-based equation (> Equations = restrained)
    double[] eqMass;  // per equation

    /// <summary>Open the results of a model. Pass the .EDB, any of its result files, or the path without extension.</summary>
    public static EtabsResults Open(string path)
    {
        var sw = Stopwatch.StartNew();
        string basePath = BaseOf(path);
        if (!File.Exists(basePath + ".Y"))
            throw new FileNotFoundException("No analysis results next to this model (the .Y file is missing). Run the analysis in ETABS first.", basePath + ".Y");
        if (!File.Exists(basePath + ".Y_"))
            throw new FileNotFoundException("The analysis model file (.Y_) is missing, so joints and frames can't be named.", basePath + ".Y_");

        var r = new EtabsResults { BasePath = basePath };
        r.Manifest = YManifest.Load(basePath + ".Y$$");
        if (!r.Manifest.FromFile) r.Notes.Add("No .Y$$ manifest: assumed the usual file layout (.Y00 displacements, .Y03 reactions, .Y08 frame forces).");
        r.model = YModelIndex.Load(basePath + ".Y_");
        r.dir = YDirectory.Load(basePath + ".Y", r.Manifest);
        r.Notes.AddRange(r.model.Notes);
        r.Notes.AddRange(r.dir.Notes);
        r.ResultsTime = File.GetLastWriteTime(basePath + ".Y");
        r.ReadLog(basePath + ".LOG");
        r.ReadEquations(basePath);
        r.Check();
        r.OpenTime = sw.Elapsed;
        return r;
    }

    static string BaseOf(string path)
    {
        path = Path.GetFullPath(path);
        string ext = Path.GetExtension(path);
        if (ext.Length > 0 && Regex.IsMatch(ext, @"^\.(EDB|edb|Y.*|y.*|K_.*|k_.*|LOG|log|OUT|out|\$et|\$ET|e2k|E2K|ebk|EBK|msh|MSH)$"))
            return path[..^ext.Length];
        return path;
    }

    public YCase Case(string name) => Cases.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

    YDataFile File_(string ext)
    {
        if (ext == null) return null;
        if (files.TryGetValue(ext, out var f)) return f;
        string p = BasePath + ext;
        f = File.Exists(p) ? new YDataFile(p) : null;
        files[ext] = f;
        return f;
    }

    // ---------- joint results ----------

    double[][] JointVector(YCase c, int step, string type)
    {
        if (c == null) return null;
        string ext = Manifest.Ext("Resp", type);
        var seg = c.Results.TryGetValue(type, out var exact) ? exact : c.Seg(ext);
        if (seg == null || step < 0 || step >= seg.Count) return null;
        var f = File_(ext);
        if (f == null) return null;
        int nj = Joints.Count;
        var flat = f.ReadDoubles(seg[step].Start, nj * 6);
        var res = new double[nj][];
        for (int j = 0; j < nj; j++) { res[j] = new double[6]; Array.Copy(flat, j * 6, res[j], 0, 6); }
        return res;
    }

    /// <summary>Joint displacements [joint][UX, UY, UZ, RX, RY, RZ] for one step (mode, for modal cases). Null when not stored.</summary>
    public double[][] GetDisplacements(YCase c, int step = 0) => JointVector(c, step, "Displ");

    /// <summary>Support reactions [joint][FX, FY, FZ, MX, MY, MZ] (zero at free joints). Null when not stored.</summary>
    public double[][] GetReactions(YCase c, int step = 0) => JointVector(c, step, "React");

    /// <summary>Joint velocities (time-history cases save them as result type "Veloc"). Null when not stored.</summary>
    public double[][] GetVelocities(YCase c, int step = 0) => JointVector(c, step, "Veloc");

    /// <summary>Joint accelerations (result type "Accel"). Null when not stored.</summary>
    public double[][] GetAccelerations(YCase c, int step = 0) => JointVector(c, step, "Accel");

    /// <summary>Sum of reactions: FX, FY, FZ and MX, MY, MZ about the global origin.</summary>
    public double[] GetBaseReaction(YCase c, int step = 0)
    {
        var r = GetReactions(c, step);
        if (r == null) return null;
        var t = new double[6];
        for (int j = 0; j < r.Length; j++)
        {
            var q = r[j]; var p = Joints[j];
            t[0] += q[0]; t[1] += q[1]; t[2] += q[2];
            t[3] += q[3] + p.Y * q[2] - p.Z * q[1];
            t[4] += q[4] + p.Z * q[0] - p.X * q[2];
            t[5] += q[5] + p.X * q[1] - p.Y * q[0];
        }
        return t;
    }

    // ---------- frame results ----------

    /// <summary>True when ETABS saved frame forces for this case (nonlinear cases do; linear ones are recomputed by ETABS on demand).</summary>
    public bool HasFrameForces(YCase c) => FrameSegs(c)?.Count > 0;

    List<YSegment> FrameSegs(YCase c) => c == null ? null : c.Results.TryGetValue("Frame", out var l) ? l : c.Seg(Manifest.Frame);

    /// <summary>End forces of every frame element for one step, or null when the case has none stored.</summary>
    public FrameEndForces[] GetFrameEndForces(YCase c, int step = 0)
    {
        var seg = FrameSegs(c);
        if (seg == null || step < 0 || step >= seg.Count) return null;
        var f = File_(Manifest.Frame);
        if (f == null) return null;
        int n = Frames.Count;
        var s = seg[step];
        var head = f.ReadBytes(s.Start, n * 8);
        var res = new FrameEndForces[n];
        for (int k = 0; k < n; k++)
        {
            long o = BitConverter.ToInt64(head, k * 8);
            long at = o < s.Length ? s.Start + o : o; // offsets are relative to the step's block
            var d = f.ReadDoubles(at, 12);
            res[k] = new FrameEndForces { I = d[..6], J = d[6..] };
        }
        return res;
    }

    // ---------- modal ----------

    public ModalResults GetModal(YCase c)
    {
        if (c == null || c.Kind != CaseKind.Modal) return null;
        var ev = c.Eigenvalues;
        if (ev.Length == 0 && LogEigenvalues.TryGetValue(c.Name, out var le)) ev = le.ToArray();
        var res = new ModalResults { Case = c, MassKnown = eqMass != null, TotalMass = new double[6] };
        var rig = Rigid();
        if (eqMass != null)
            for (int d = 0; d < 6; d++) res.TotalMass[d] = Dot(rig[d], rig[d]);
        var sum = new double[6];
        for (int k = 0; k < c.Steps; k++)
        {
            var phi = GetDisplacements(c, k);
            var fac = new double[6]; var rat = new double[6]; double gm = double.NaN;
            if (phi != null && eqMass != null)
            {
                var v = EqVector(phi);
                gm = Dot(v, v);
                for (int d = 0; d < 6; d++)
                {
                    fac[d] = Dot(rig[d], v);
                    rat[d] = res.TotalMass[d] > 0 ? fac[d] * fac[d] / (res.TotalMass[d] * (gm > 0 ? gm : 1)) : 0;
                    sum[d] += rat[d];
                }
            }
            res.Modes.Add(new ModeRow
            {
                Mode = k + 1, Eigenvalue = k < ev.Length ? ev[k] : double.NaN,
                Factor = fac, Ratio = rat, Sum = (double[])sum.Clone(), GeneralizedMass = gm,
            });
        }

        // ETABS's own participation table, when the case data file has it: it replaces the computed values
        // (ETABS takes RX/RY/RZ about the centre of mass, which the computed ones above don't).
        var et = EtabsParticipation(c);
        if (et != null)
        {
            double worst = 0;
            var s = new double[6];
            for (int k = 0; k < res.Modes.Count; k++)
            {
                var m = res.Modes[k];
                for (int d = 0; d < 6; d++)
                {
                    if (res.MassKnown && d < 3) worst = Math.Max(worst, Math.Abs(m.Ratio[d] - et.Value.ratio[d][k]));
                    m.Factor[d] = et.Value.factor[d][k];
                    m.Ratio[d] = et.Value.ratio[d][k];
                    s[d] += m.Ratio[d];
                    m.Sum[d] = s[d];
                }
            }
            res.FromEtabs = true;
            if (res.MassKnown) res.CrossCheck = worst;
        }
        return res;
    }

    /// <summary>
    /// The modal case's block in the case data file (.Y05): a list "count, then (102, direction 1..6) pairs",
    /// followed by one record per direction of 4·N + 2 doubles: N participation factors, N zeros,
    /// N mass ratios, N load-participation ratios, then two more values.
    /// </summary>
    (double[][] factor, double[][] ratio)? EtabsParticipation(YCase c)
    {
        var segs = c.Results.TryGetValue("Case", out var exact) ? exact : c.Seg(Manifest.CaseData);
        var f = File_(Manifest.CaseData);
        int n = c.Steps;
        if (segs == null || f == null || n == 0) return null;
        for (int s = 0; s < segs.Count; s++)
        {
            var g = segs[s];
            if (g.Length < 12 || g.Length > 4 + 8 * 64 || (g.Length - 4) % 8 != 0) continue;
            var head = f.ReadBytes(g.Start, (int)g.Length);
            int cnt = BitConverter.ToInt32(head, 0);
            if (cnt < 1 || 4 + 8 * cnt != g.Length || s + cnt > segs.Count - 1) continue;
            var dirs = new int[cnt];
            bool ok = true;
            for (int i = 0; i < cnt && ok; i++)
            {
                dirs[i] = BitConverter.ToInt32(head, 8 + 8 * i);
                ok = BitConverter.ToInt32(head, 4 + 8 * i) == 102 && dirs[i] >= 1 && dirs[i] <= 6;
            }
            if (!ok) continue;
            var factor = new double[6][]; var ratio = new double[6][];
            for (int d = 0; d < 6; d++) { factor[d] = new double[n]; ratio[d] = new double[n]; }
            for (int i = 0; i < cnt; i++)
            {
                var r = segs[s + 1 + i];
                if (r.Length != (4L * n + 2) * 8) return null;
                var v = f.ReadDoubles(r.Start, 4 * n + 2);
                Array.Copy(v, 0, factor[dirs[i] - 1], 0, n);
                Array.Copy(v, 2 * n, ratio[dirs[i] - 1], 0, n);
            }
            return (factor, ratio);
        }
        return null;
    }

    // Everything below works in "mass-weighted equation space": entry e holds sqrt(m_e)·value, so a plain dot
    // product is the mass inner product.
    double[] EqVector(double[][] jointVals)
    {
        var v = new double[Equations];
        for (int j = 0; j < jointVals.Length; j++)
            for (int d = 0; d < 6; d++)
            {
                int e = eqMap[j * 6 + d];
                if (e >= 1 && e <= Equations) v[e - 1] = jointVals[j][d] * Math.Sqrt(Math.Max(eqMass[e - 1], 0));
            }
        return v;
    }

    double[][] Rigid()
    {
        if (eqMap == null || eqMass == null) return null;
        var r = new double[6][];
        for (int d = 0; d < 6; d++)
        {
            var u = new double[Joints.Count][];
            for (int j = 0; j < Joints.Count; j++)
            {
                var p = Joints[j]; var x = new double[6];
                switch (d)
                {
                    case 0: x[0] = 1; break;
                    case 1: x[1] = 1; break;
                    case 2: x[2] = 1; break;
                    case 3: x[1] = -p.Z; x[2] = p.Y; x[3] = 1; break;   // rotation about global X
                    case 4: x[0] = p.Z; x[2] = -p.X; x[4] = 1; break;   // about global Y
                    case 5: x[0] = -p.Y; x[1] = p.X; x[5] = 1; break;   // about global Z
                }
                u[j] = x;
            }
            r[d] = EqVector(u);
        }
        return r;
    }

    static double Dot(double[] a, double[] b) { double s = 0; for (int i = 0; i < a.Length; i++) s += a[i] * b[i]; return s; }

    // ---------- support files ----------

    void ReadEquations(string basePath)
    {
        string ki = basePath + ".K_I", km = basePath + ".K_M";
        if (!File.Exists(ki) || !File.Exists(km))
        {
            Notes.Add("No .K_I/.K_M files, so modal mass ratios can't be computed.");
            return;
        }
        var bi = File.ReadAllBytes(ki);
        var bm = File.ReadAllBytes(km);
        if (bi.Length != Joints.Count * 24)
        {
            Notes.Add($".K_I has {bi.Length / 4} entries; expected {Joints.Count * 6} (6 per joint). Mass ratios skipped.");
            return;
        }
        eqMap = new int[bi.Length / 4];
        Buffer.BlockCopy(bi, 0, eqMap, 0, bi.Length);
        Equations = bm.Length / 8;
        eqMass = new double[Equations];
        Buffer.BlockCopy(bm, 0, eqMass, 0, Equations * 8);
    }

    static readonly Regex UnitsRx = new(@"UNITS \(FORCE, LENGTH, TEMPERATURE, TIME\)\s*=\s*([^,]+),\s*([^,]+),\s*([^,]+),\s*(\S+)", RegexOptions.Compiled);
    static readonly Regex CaseRx = new(@"^\s*CASE:\s*(.+?)\s*$", RegexOptions.Compiled);
    static readonly Regex ModeRx = new(@"Found mode\s+\d+\s+of\s+\d+[:,]\s*(?:EV|Eigenvalue)\s*=\s*([-+0-9.Ee]+)", RegexOptions.Compiled);

    void ReadLog(string log)
    {
        if (!File.Exists(log)) { Notes.Add("No .LOG file: units unknown."); return; }
        string current = null;
        YUnits units = null;
        foreach (var line in File.ReadLines(log, System.Text.Encoding.Latin1))
        {
            if (ProgramLine == null && line.Contains("ETABS")) ProgramLine = line.Trim();
            var u = UnitsRx.Match(line);
            if (u.Success)
                units = new YUnits
                {
                    Force = u.Groups[1].Value.Trim(), Length = u.Groups[2].Value.Trim(),
                    Temperature = u.Groups[3].Value.Trim().Replace("\uFFFD", "°").Replace("\u00B0", "°"),
                    Time = u.Groups[4].Value.Trim(),
                };
            var c = CaseRx.Match(line);
            if (c.Success) current = c.Groups[1].Value;
            var m = ModeRx.Match(line);
            if (m.Success && current != null && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ev))
            {
                if (!LogEigenvalues.TryGetValue(current, out var l)) LogEigenvalues[current] = l = new();
                l.Add(ev);
            }
        }
        if (units != null) Units = units;
        else Notes.Add("The .LOG doesn't state the units.");
    }

    void Check()
    {
        long per = Joints.Count * 48L;
        foreach (var c in Cases)
        {
            var s = c.Seg(Manifest.Displ);
            if (s != null && s.Count > 0 && s[0].Length != per)
                Notes.Add($"Case {c.Name}: a displacement block is {s[0].Length} bytes; {per} expected for {Joints.Count} joints.");
        }
    }

    public void Dispose()
    {
        foreach (var f in files.Values) f?.Dispose();
        files.Clear();
    }
}
