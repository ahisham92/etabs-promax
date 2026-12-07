namespace EtabsY;

public enum CaseKind
{
    LinearStatic, LinearMultiStep, NonlinearStatic, Modal, ResponseSpectrum, Buckling,
    TimeHistory, NonlinearTimeHistory, SteadyStateOrPsd, NonlinearDynamic, MovingLoad, Hyperstatic, Other,
}

/// <summary>One stored result block of a case: bytes [Start, End) of a data file.</summary>
public readonly record struct YSegment(long Start, long End)
{
    public long Length => End - Start;
}

/// <summary>A load case as the results directory (.Y) records it.</summary>
public sealed class YCase
{
    public string Name { get; init; }
    public int Id { get; init; }                 // 1-based case number (stored negated)
    public int TypeCode { get; init; }           // SAPFire case type, see KindOf
    public CaseKind Kind { get; init; }
    public string ModalCase { get; init; }       // the modal case a response-spectrum or nonlinear case refers to
    public long RecordOffset { get; init; }
    public long RecordEnd { get; init; }
    /// <summary>First and last saved step numbers from the case header (last &lt; first when the case wasn't run).</summary>
    public int FirstStep { get; init; }
    public int LastStep { get; init; }
    /// <summary>True when the per-result lists were walked exactly as the engine reads them; false when found by pattern.</summary>
    public bool ParsedExactly { get; internal set; }
    /// <summary>Stored segments per data file extension (".Y00" → steps in order).</summary>
    public Dictionary<string, List<YSegment>> Segments { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Stored segments per result type name ("Displ", "React", "Veloc"…), steps in order.</summary>
    public Dictionary<string, List<YSegment>> Results { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Modal: ω² per mode (rad²/s²). Buckling: buckling factors. Empty otherwise.</summary>
    public double[] Eigenvalues { get; internal set; } = Array.Empty<double>();

    public int Steps { get; internal set; }
    public bool HasResults => Steps > 0;

    public string KindText => Kind switch
    {
        CaseKind.LinearStatic => "Linear static",
        CaseKind.LinearMultiStep => "Linear static (multi-step)",
        CaseKind.NonlinearStatic => "Nonlinear static",
        CaseKind.Modal => "Modal",
        CaseKind.ResponseSpectrum => "Response spectrum",
        CaseKind.Buckling => "Buckling",
        CaseKind.TimeHistory => "Time history",
        CaseKind.NonlinearTimeHistory => "Nonlinear time history",
        CaseKind.SteadyStateOrPsd => "Steady state / PSD",
        CaseKind.NonlinearDynamic => "Nonlinear dynamic",
        CaseKind.MovingLoad => "Moving load",
        CaseKind.Hyperstatic => "Hyperstatic",
        _ => "Type " + TypeCode,
    };

    public List<YSegment> Seg(string ext) => ext != null && Segments.TryGetValue(ext, out var l) ? l : null;
    public override string ToString() => Name;

    /// <summary>
    /// Case type codes as the engine's case reader dispatches them (CsiGo2.dll Case_CaseReadSBR, 0x1802c81e0):
    /// 0x1F5 inline, 0x1F6 Case_StatNonReadSBR, 0x1F7 Case_ModeLinReadSBR, 0x1F8 inline, 0x1FA Case_HistNonReadSBR,
    /// 0x1FB Case_HistIntReadSBR, 0x1FC Case_DynaLinReadSBR, 0x1FD Case_DynaNonReadSBR, 0x1FF Case_MoveLinReadSBR,
    /// 0x200 Case_BuckLinReadSBR, 0x206 inline (multi-step static), 0x208 Case_HyprLinReadSBR.
    /// </summary>
    internal static CaseKind KindOf(int code) => code switch
    {
        501 => CaseKind.LinearStatic,
        502 => CaseKind.NonlinearStatic,
        503 => CaseKind.Modal,
        504 => CaseKind.ResponseSpectrum,
        506 => CaseKind.NonlinearTimeHistory,
        507 => CaseKind.TimeHistory,
        508 => CaseKind.SteadyStateOrPsd,
        509 => CaseKind.NonlinearDynamic,
        511 => CaseKind.MovingLoad,
        512 => CaseKind.Buckling,
        518 => CaseKind.LinearMultiStep,
        520 => CaseKind.Hyperstatic,
        _ => CaseKind.Other,
    };
}

/// <summary>
/// The .Y file: the results directory, laid out the way the SAPFire engine reads it (CsiGo2.dll):
/// <list type="bullet">
/// <item>Header: int32 version, int32 bytes that follow, int32 0, int32 −(number of cases).</item>
/// <item>Case record (Case_CaseReadSBR, 0x1802c81e0): four 64-character text fields (name, two more, the modal
/// case it refers to), nine int32 (−case number, type code, …, first step at +24, last step at +28, …).</item>
/// <item>Then (Case_RecRespReadSBR, 0x1802ca260) for each of 31 result types (30 before database version 58) in the
/// order of <see cref="ResultTypes"/>: int32 first, int32 last, then one entry per step: 7-character file name,
/// int64 start, int64 end. Blank names / start ≥ end mean nothing saved for that step.</item>
/// <item>The type-specific data comes last: for modal cases (Case_ModeLinReadSBR, 0x1802d5dd0) one
/// {int32, double ω², double} per mode; for buckling (Case_BuckLinReadSBR, inline at 0x1802c81e0) one double per mode.</item>
/// </list>
/// </summary>
public sealed class YDirectory
{
    /// <summary>The engine's result type table (CsiGo2.dll .data 0x1817ae180, 9-character fields).</summary>
    public static readonly string[] ResultTypes =
    {
        "Case", "Displ", "Veloc", "Accel", "React", "Frame", "Shell", "Plane", "Asolid", "Solid", "Link", "Spring", "Plimit",
        "Facet", "JFJoint", "JFFrame", "JFShell", "JFPlane", "JFAsolid", "JFSolid", "JFLink", "JFSpring", "StrainAge", "Fiber",
        "Pipe", "JFPipe", "DisplHist", "VelocHist", "AccelHist", "Pf3DPMM", "DisplTran",
    };

    public int Version { get; private set; }
    public int CaseCount { get; private set; }
    public List<YCase> Cases { get; } = new();
    public List<string> Notes { get; } = new();

    const int Block = 256, HeaderInts = 9, ListStart = Block + HeaderInts * 4, Entry = 23;

    public static YDirectory Load(string path, YManifest manifest)
    {
        var d = new YDirectory();
        var b = File.ReadAllBytes(path);
        if (b.Length < 16) { d.Notes.Add(".Y is too short."); return d; }
        d.Version = Bin.I32(b, 0);
        d.CaseCount = -Bin.I32(b, 12);
        if (d.CaseCount <= 0 || d.CaseCount > 100000)
        {
            d.Notes.Add($"Unexpected case count {d.CaseCount} in the .Y header.");
            d.CaseCount = 100000;
        }
        int nTypes = d.Version > 57 ? 31 : 30; // Case_RecRespReadSBR: (version > 0x39) + 30

        // 1. case headers: a text block followed by −(case number) and a type code
        var heads = new List<(long Off, int Id, int Type)>();
        var seen = new HashSet<int>();
        for (long o = 0; o + ListStart <= b.Length; o++)
        {
            byte c = b[o];
            if (c < 33 || c > 126) continue;
            int id = Bin.I32(b, o + Block);
            if (id >= 0 || id < -d.CaseCount) continue;
            int type = Bin.I32(b, o + Block + 4);
            if (type < 400 || type > 1000) continue;
            bool text = true;
            for (int k = 1; k < Block && text; k++) { byte x = b[o + k]; text = x >= 32 && x <= 126; }
            if (!text || !seen.Add(-id)) continue;
            heads.Add((o, -id, type));
            o += ListStart - 1;
        }

        var exts = manifest.Files.Values.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var keys = exts.Select(e => (Ext: e, Key: System.Text.Encoding.ASCII.GetBytes(e.PadRight(7)))).ToList();
        int fallbacks = 0;
        for (int h = 0; h < heads.Count; h++)
        {
            var (off, id, type) = heads[h];
            long end = h + 1 < heads.Count ? heads[h + 1].Off : b.Length;
            string Field(int i) => Bin.Ascii(b, off + 64 * i, 64).Trim();
            string modal = Field(3);
            var cs = new YCase
            {
                Name = Field(0), Id = id, TypeCode = type, Kind = YCase.KindOf(type),
                ModalCase = modal.Length > 0 ? modal : null, RecordOffset = off, RecordEnd = end,
                FirstStep = Bin.I32(b, off + Block + 24), LastStep = Bin.I32(b, off + Block + 28),
            };

            // 2. stored results, walked exactly as Case_RecRespReadSBR reads them
            if (!WalkResults(b, off + ListStart, end, nTypes, cs))
            {
                cs.Results.Clear(); cs.Segments.Clear();
                ScanResults(b, off, end, keys, cs);
                fallbacks++;
            }
            cs.Steps = cs.Results.TryGetValue("Displ", out var dl) ? dl.Count : cs.Seg(manifest.Displ)?.Count ?? 0;

            // 3. eigen data: the last thing in the record
            int n = cs.Steps;
            if (cs.Kind == CaseKind.Modal && n > 0 && end - 20L * n > off + ListStart)
            {
                var ev = new double[n];
                for (int k = 0; k < n; k++) ev[k] = Bin.F64(b, end - 20L * (n - k) + 4);
                if (ev.All(v => v > 0 && double.IsFinite(v))) cs.Eigenvalues = ev;
                else d.Notes.Add($"Case {cs.Name}: eigenvalue table not where expected; periods will come from the .LOG if it has them.");
            }
            else if (cs.Kind == CaseKind.Buckling && n > 0 && end - 8L * n > off + ListStart)
            {
                var ev = new double[n];
                for (int k = 0; k < n; k++) ev[k] = Bin.F64(b, end - 8L * (n - k));
                if (ev.All(double.IsFinite)) cs.Eigenvalues = ev;
                else d.Notes.Add($"Case {cs.Name}: buckling factors not where expected.");
            }
            d.Cases.Add(cs);
        }
        d.Cases.Sort((x, y) => x.Id.CompareTo(y.Id));
        if (heads.Count != d.CaseCount)
            d.Notes.Add($"The .Y header says {d.CaseCount} cases; {heads.Count} case records were found.");
        if (fallbacks > 0)
            d.Notes.Add($"{fallbacks} case record(s) didn't follow the engine's layout and were read by pattern instead.");
        return d;
    }

    static bool WalkResults(byte[] b, long p, long end, int nTypes, YCase cs)
    {
        for (int t = 0; t < nTypes; t++)
        {
            if (p + 8 > end) return false;
            int lo = Bin.I32(b, p), hi = Bin.I32(b, p + 4);
            p += 8;
            if (hi < lo) continue;
            long count = (long)hi - lo + 1;
            if (count > 10_000_000 || p + count * Entry > end) return false;
            var list = new List<YSegment>();
            string ext = null;
            for (long k = 0; k < count; k++, p += Entry)
            {
                string name = Bin.Ascii(b, p, 7);
                long st = Bin.I64(b, p + 7), en = Bin.I64(b, p + 15);
                if (name.Trim().Length == 0 || st < 0 || en <= st) continue;
                if (name[0] != '.') return false; // not a file name: the layout isn't what we think
                ext = name.Trim().ToUpperInvariant();
                list.Add(new YSegment(st, en));
            }
            if (list.Count == 0) continue;
            cs.Results[ResultTypes[t]] = list;
            if (!cs.Segments.TryGetValue(ext, out var byExt)) cs.Segments[ext] = byExt = new();
            byExt.AddRange(list);
        }
        cs.ParsedExactly = true;
        return true;
    }

    // Fallback for a record the walk can't follow: collect every 23-byte entry naming a known data file.
    static void ScanResults(byte[] b, long off, long end, List<(string Ext, byte[] Key)> keys, YCase cs)
    {
        var span = b.AsSpan((int)off, (int)(end - off));
        for (int p = 0; p + Entry <= span.Length; p++)
        {
            if (span[p] != (byte)'.') continue;
            foreach (var (ext, key) in keys)
            {
                if (!span.Slice(p, 7).SequenceEqual(key)) continue;
                long st = Bin.I64(b, off + p + 7), en = Bin.I64(b, off + p + 15);
                if (st >= 0 && en > st)
                {
                    if (!cs.Segments.TryGetValue(ext, out var list)) cs.Segments[ext] = list = new();
                    list.Add(new YSegment(st, en));
                }
                p += Entry - 1;
                break;
            }
        }
    }
}
