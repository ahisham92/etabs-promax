using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The results the analysis engine (SAPFire) writes beside a model, read straight from its files without the program
/// (Ahmed 2026-12-04, his plan's step 3: results from the .Y and .K files, not exported and waited for). Everything
/// here was learnt from the files themselves (ETABS 23.2, results-database version 84), never from CSI's program code.
///
/// What the files hold, as read so far:
/// <list type="bullet">
/// <item><c>name.Y$$</c>, text: the results-database version, then one line per result family ("Resp Displ .Y00").
/// The letters change from model to model (Displ was .Y00 in one run and .Y01 in another), so a reader goes by
/// this list, never by a fixed letter.</item>
/// <item><c>name.Y</c>, the index: one record per load case, a 256-character name, then its number as a negative
/// whole number and its kind (501 linear static, 503 modal); then, per result family, the file letters (7
/// characters) and for each step where it starts and ends in that file (8-byte whole numbers). The name field is two
/// of 128: the case, then the case it starts from (Dead starting from a P-delta case).</item>
/// <item>Joint families (Displ, React, JFJoint, JFSpring): each step is every analysis joint in the engine's order,
/// six 8-byte numbers each (U1 U2 U3 R1 R2 R3, or F1 F2 F3 M1 M2 M3), in global axes and the engine's units.</item>
/// <item><c>name.msh</c>, raw deflate: the analysis model, its joints in the engine's order with their names ("1",
/// "~29"...).</item>
/// <item><c>name.LOG</c>: the engine's units ("UNITS (FORCE, LENGTH, TEMPERATURE, TIME) = N, mm, C, sec").</item>
/// </list>
/// Frame and shell force files ("Resp Frame", "Resp Shell") hold only a nonlinear case's saved steps (a P-delta case):
/// for linear cases the program works frame and shell forces out from the displacements when they are asked for, so
/// they are not read here. Load combinations are not in the files either.
///
/// Proven 2026-12-04 on five models built and analysed in ETABS 23.2 on Ahmed's PC (one column, a portal, a slab, two
/// storeys, and two storeys with a P-delta case): every joint displacement and reaction of every case matched the
/// program's own numeric results to the last digit, once converted from the engine's units.
///
/// Anything this reader does not know (another database version, a step whose size is not joints x 48 bytes, a
/// family the list does not name) is refused, never half read: zero loss, and results that match the program's own.
/// </summary>
public sealed class SolverResults
{
    /// <summary>The results-database version this reader was learnt from.</summary>
    public const int KnownVersion = 84;

    /// <summary>SAP2000 26.3's, whose index is laid out the same (the runs of 2026-12-30 and 12-31, checked against its own results).</summary>
    public const int Sap2000Version = 82;

    /// <summary>One load case as the index lists it.</summary>
    public sealed record Case(string Name, int Number, int Kind, IReadOnlyDictionary<string, IReadOnlyList<(long Start, long End)>> Steps)
    {
        /// <summary>The second 128 characters of the name field: another case kept with it (a linear case: the P-delta case it starts from; a P-delta case: the modal case), or empty.</summary>
        public string Second { get; init; } = "";
        /// <summary>The nonlinear case it goes on from (a pushover after gravity), or empty.</summary>
        public string After { get; init; } = "";
        /// <summary>Where the case's record starts and ends in the .Y index.</summary>
        public int IndexStart { get; init; }
        public int IndexEnd { get; init; }
    }

    public int Version { get; private init; }
    /// <summary>Result family ("Displ", "React"...) to its file's letters (".Y00").</summary>
    public IReadOnlyDictionary<string, string> Families { get; private init; } = new Dictionary<string, string>();
    public IReadOnlyList<Case> Cases { get; private init; } = [];
    /// <summary>The analysis joints' names in the engine's order (index 0 is the engine's joint 1).</summary>
    public IReadOnlyList<string> Joints { get; private init; } = [];
    /// <summary>The engine's force and length units from the .LOG ("N", "mm"), or empty when there is no log.</summary>
    public string ForceUnit { get; private init; } = "";
    public string LengthUnit { get; private init; } = "";

    string _folder = "", _name = "";

    /// <summary>True when <paramref name="model"/> (the .EDB, or any file of the run) has the engine's index beside it.</summary>
    public static bool Takes(string model) =>
        File.Exists(PathOf(model, ".Y$$")) && File.Exists(PathOf(model, ".Y")) && (File.Exists(PathOf(model, ".msh")) || File.Exists(PathOf(model, ".Y_")));

    // The program may still hold its run's files open (the Engine reads them before it closes the program): read
    // beside it, never locking them.
    static FileStream OpenShared(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    static byte[] Shared(string path)
    {
        using var f = OpenShared(path);
        var bytes = new byte[f.Length];
        f.ReadExactly(bytes);
        return bytes;
    }

    static string PathOf(string model, string ext) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(model)) ?? "", Path.GetFileNameWithoutExtension(model) + ext);

    /// <summary>Reads the index, the family list, the joint names and the units of the run beside <paramref name="model"/>.</summary>
    public static SolverResults Open(string model)
    {
        var families = ReadFamilies(Encoding.Latin1.GetString(Shared(PathOf(model, ".Y$$"))), out var version);
        var log = PathOf(model, ".LOG");
        var (force, length) = File.Exists(log) ? ReadUnits(Encoding.Latin1.GetString(Shared(log))) : ("", "");
        return new SolverResults
        {
            Version = version,
            Families = families,
            Cases = ReadCases(Shared(PathOf(model, ".Y"))),
            // the .Y_ and the .msh name the same joints in the same order; SAP2000 packs its .msh another way
            Joints = File.Exists(PathOf(model, ".Y_")) ? SolvedMembers.OpenJoints(PathOf(model, ".Y_")).Names : ReadJoints(Shared(PathOf(model, ".msh"))),
            ForceUnit = force,
            LengthUnit = length,
            _folder = Path.GetDirectoryName(Path.GetFullPath(model)) ?? "",
            _name = Path.GetFileNameWithoutExtension(model),
        };
    }

    /// <summary>The .Y$$ text: its version and each family's file letters. Throws on a version this reader does not know.</summary>
    public static Dictionary<string, string> ReadFamilies(string text, out int version)
    {
        var v = Regex.Match(text, @"results-database version:\s*(\d+)");
        if (!v.Success) throw new InvalidDataException("The results index (.Y$$) has no database version.");
        version = int.Parse(v.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        if (version is not (KnownVersion or Sap2000Version)) throw new InvalidDataException($"Results-database version {version} is not one CSI ProMax has learnt (it reads {KnownVersion} and {Sap2000Version}).");
        var families = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(text, @"^\s*(Resp|State)\s+(\S+)\s+(\.Y\S+)", RegexOptions.Multiline))
            families[m.Groups[1].Value == "Resp" ? m.Groups[2].Value : "State " + m.Groups[2].Value] = m.Groups[3].Value;
        return families;
    }

    /// <summary>The engine's units from its log ("N", "mm").</summary>
    public static (string Force, string Length) ReadUnits(string log)
    {
        var m = Regex.Match(log, @"UNITS \(FORCE, LENGTH[^)]*\)\s*=\s*([^,\s]+)\s*,\s*([^,\s]+)");
        return m.Success ? (m.Groups[1].Value, m.Groups[2].Value) : ("", "");
    }

    /// <summary>The load cases of the .Y index, each with where its steps are in each family's file.</summary>
    public static List<Case> ReadCases(byte[] y)
    {
        // A case record: 256 printable characters (the name, padded with spaces), then its number as a negative whole
        // number and its kind. Records are not on 4-byte boundaries, so every position is tried.
        var starts = new List<(int At, string Name, string After, string Second, int Number, int Kind)>();
        for (var p = 0; p + 264 <= y.Length; p++)
        {
            if (y[p] <= 32 || y[p] >= 127) continue;
            var number = BitConverter.ToInt32(y, p + 256);
            var kind = BitConverter.ToInt32(y, p + 260);
            if (number >= 0 || number < -1_000_000 || kind <= 0 || kind > 100_000) continue;
            var ok = true;
            for (var i = p; i < p + 256 && ok; i++) ok = y[i] >= 32 && y[i] < 127;
            if (!ok || y[p + 255] != 32) continue;
            // Fields of 64: the case's name, then the nonlinear case it goes on from (a pushover after gravity: the run RS1 of
            // 2026-12-31, whose name was taken together with it before, so the case was not found), then the case whose stiffness or modes it has.
            starts.Add((p, Encoding.ASCII.GetString(y, p, 64).TrimEnd(), Encoding.ASCII.GetString(y, p + 64, 64).Trim(), Encoding.ASCII.GetString(y, p + 128, 128).Trim(), -number, kind));
            p += 263;
        }
        var cases = new List<Case>();
        for (var c = 0; c < starts.Count; c++)
        {
            var from = starts[c].At + 264;
            var to = c + 1 < starts.Count ? starts[c + 1].At : y.Length;
            var steps = new Dictionary<string, List<(long, long)>>(StringComparer.OrdinalIgnoreCase);
            for (var p = from; p + 23 <= to; p++)
            {
                if (y[p] != (byte)'.' || y[p + 1] != (byte)'Y' || y[p + 4] != 32 || y[p + 5] != 32 || y[p + 6] != 32) continue;
                var file = Encoding.ASCII.GetString(y, p, 4);
                var start = BitConverter.ToInt64(y, p + 7);
                var end = BitConverter.ToInt64(y, p + 15);
                if (start < 0 || end < start) continue;
                if (!steps.TryGetValue(file, out var list)) steps[file] = list = [];
                list.Add((start, end));
                p += 22;
            }
            cases.Add(new Case(starts[c].Name, starts[c].Number, starts[c].Kind,
                steps.ToDictionary(k => k.Key, k => (IReadOnlyList<(long, long)>)k.Value, StringComparer.OrdinalIgnoreCase)) { Second = starts[c].Second, After = starts[c].After, IndexStart = starts[c].At, IndexEnd = to });
        }
        return cases;
    }

    /// <summary>The analysis joints' names, in the engine's order, from the .msh (raw deflate).</summary>
    public static List<string> ReadJoints(byte[] msh)
    {
        using var input = new DeflateStream(new MemoryStream(msh), CompressionMode.Decompress);
        using var data = new MemoryStream();
        input.CopyTo(data);
        return ReadJointsUnpacked(data.ToArray());
    }

    // A joint record: 93, 3, 4, 2, 1 (4-byte whole numbers), the joint's number in the engine's order, then its name
    // after its length (one byte). The numbers must run 1, 2, 3... with none missing, or the file is refused.
    static readonly byte[] JointMark = [93, 0, 0, 0, 3, 0, 0, 0, 4, 0, 0, 0, 2, 0, 0, 0, 1, 0, 0, 0];

    /// <summary>The joint names from the .msh once unpacked.</summary>
    public static List<string> ReadJointsUnpacked(byte[] d)
    {
        var names = new List<string>();
        var span = d.AsSpan();
        for (var p = span.IndexOf(JointMark); p >= 0;)
        {
            var at = p + JointMark.Length;
            if (at + 5 > d.Length) break;
            var number = BitConverter.ToInt32(d, at);
            int length = d[at + 4];
            if (number != names.Count + 1 || at + 5 + length > d.Length)
                throw new InvalidDataException($"The analysis model (.msh) lists joint {number} where joint {names.Count + 1} was due.");
            names.Add(Encoding.Latin1.GetString(d, at + 5, length));
            var next = span[(at + 5 + length)..].IndexOf(JointMark);
            p = next < 0 ? -1 : at + 5 + length + next;
        }
        if (names.Count == 0) throw new InvalidDataException("The analysis model (.msh) lists no joints.");
        return names;
    }

    /// <summary>One mode of a modal case, as the program's Modal Periods give it (eigenvalue in rad/s squared).</summary>
    public readonly record struct Mode(int Number, double Eigenvalue, double Period, double Frequency, double CircularFrequency);

    /// <summary>
    /// The modes of a modal case, from the .Y index: after the whole numbers 1001 and the modes sought, a 20-byte record
    /// per mode (the eigenvalue, 1.0, a whole number) from 48 bytes on. As many modes are read as the case has steps
    /// (the modes found). From the stored eigenvalue: period 2 pi / sqrt(eigenvalue), frequency 1 / period, circular
    /// frequency 2 pi x frequency, and the eigenvalue shown as its square: the program's own digits (proven on five
    /// runs, 38 modes, 2026-12-04). Throws when the records are not there as learnt.
    /// </summary>
    public List<Mode> Modes(string caseName)
    {
        var c = Cases.FirstOrDefault(x => x.Name.Equals(caseName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"The run has no load case {caseName}.");
        if (!Families.TryGetValue("Displ", out var file) || !c.Steps.TryGetValue(file, out var steps))
            throw new InvalidDataException($"Load case {caseName} has no modes.");
        var y = Shared(Path.Combine(_folder, _name + ".Y"));
        if (EigenvaluesAt(y, c.IndexStart, steps.Count, c.IndexEnd) is { } found)
            return found.Select((ev, k) =>
            {
                // The program's own order of steps, found by trying them on five runs: every period, frequency,
                // circular frequency and eigenvalue of 38 modes came out with the same digits as its Modal Periods.
                var period = 2 * Math.PI / Math.Sqrt(ev);
                var frequency = 1 / period;
                var circular = 2 * Math.PI * frequency;
                return new Mode(k + 1, circular * circular, period, frequency, circular);
            }).ToList();
        throw new InvalidDataException($"The modes of {caseName} are not in the run's index as learnt.");
    }

    /// <summary>The stored eigenvalues of the modal case whose record starts at <paramref name="from"/> (see <see cref="Modes"/>), or null when they are not there as learnt. Those of Ritz vectors stand behind a <paramref name="mark"/> of 1002 (RS2N, 2027-01-01).</summary>
    public static double[]? EigenvaluesAt(byte[] y, int from, int count, int to = int.MaxValue, int mark = 1001)
    {
        for (var p = from; p + 8 <= Math.Min(to, y.Length); p++)
        {
            if (BitConverter.ToInt32(y, p) != mark) continue;
            var sought = BitConverter.ToInt32(y, p + 4);
            if (sought < count || p + 44 + 20 * count > y.Length) continue; // the last mode of the last case ends the file
            var ev = new double[count];
            var good = true;
            for (var k = 0; k < count && good; k++)
            {
                var at = p + 48 + 20 * k;
                ev[k] = BitConverter.ToDouble(y, at);
                good = BitConverter.ToDouble(y, at + 8) == 1.0 && ev[k] > 0 && !double.IsInfinity(ev[k]);
            }
            if (good) return ev;
        }
        return null;
    }

    /// <summary>One joint result: the joint's name, the case, the step (1 for a single-step case) and its six values.</summary>
    public readonly record struct JointRow(string Joint, string Case, int Step, double V1, double V2, double V3, double V4, double V5, double V6);

    /// <summary>
    /// Every joint's six values of <paramref name="family"/> ("Displ", "React", "JFJoint", "JFSpring") for one case, in
    /// the engine's units. Throws when the case has none, or a step is not exactly every joint's six numbers.
    /// </summary>
    public List<JointRow> JointResults(string family, string caseName)
    {
        if (!Families.TryGetValue(family, out var file)) throw new InvalidDataException($"This run has no {family} results.");
        var c = Cases.FirstOrDefault(x => x.Name.Equals(caseName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"The run has no load case {caseName}.");
        if (!c.Steps.TryGetValue(file, out var steps)) throw new InvalidDataException($"Load case {caseName} has no {family} results.");
        var rows = new List<JointRow>(steps.Count * Joints.Count);
        using var f = OpenShared(Path.Combine(_folder, _name + file));
        var buffer = new byte[Joints.Count * 48];
        for (var s = 0; s < steps.Count; s++)
        {
            var (start, end) = steps[s];
            if (end - start != buffer.Length)
                throw new InvalidDataException($"{family} step {s + 1} of {caseName} is {end - start} bytes, not {Joints.Count} joints x 48.");
            f.Position = start;
            f.ReadExactly(buffer);
            for (var j = 0; j < Joints.Count; j++)
            {
                var o = j * 48;
                rows.Add(new JointRow(Joints[j], c.Name, s + 1,
                    BitConverter.ToDouble(buffer, o), BitConverter.ToDouble(buffer, o + 8), BitConverter.ToDouble(buffer, o + 16),
                    BitConverter.ToDouble(buffer, o + 24), BitConverter.ToDouble(buffer, o + 32), BitConverter.ToDouble(buffer, o + 40)));
            }
        }
        return rows;
    }
}
