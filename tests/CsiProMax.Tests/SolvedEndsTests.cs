using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;

/// <summary>
/// Frame ends that are let go, held by a spring or stiff over the support, and point loads, worked out from the joints'
/// movements (Ahmed 2026-12-30: "build literally everything so that we check once"). No analysed file with one has been
/// seen, so these hold the element to statics, to its closed forms and to what ETABS 23.2 lists for a pinned beam.
/// </summary>
static class SolvedEndsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static void Near(double a, double b, double size, string what) => Check(Math.Abs(a - b) <= 1e-9 * size, $"{what}: {a}, not {b}");
    const double Fixed = double.PositiveInfinity;

    /// <summary>The first beam of the small model, 6 springs an end, with the loads given; and movements of its joints.</summary>
    static void Beam(Action<SolvedMembers, int, double[][]> work) => SolvedResultsTests.With((folder, _, _) =>
    {
        var m = SolvedMembers.Open(Path.Combine(folder, "m5.Y_"));
        var at = m.Frames.FindIndex(f => f.Frame.Beam && f.Frame.Why is null);
        var random = new Random(5);
        work(m, at, m.JointNames.Select(_ => Enumerable.Range(0, 6).Select(k => (random.NextDouble() - 0.5) * (k < 3 ? 5 : 0.005)).ToArray()).ToArray());
    });

    static SolvedMembers.Frame Bare(SolvedMembers m, int at) => m.Frames[at].Frame with { Loads = [], OffsetI = 0, OffsetJ = 0, Rigid = 0, Springs = null };
    static double[] Springs(params (int Dof, double K)[] let) { var s = Enumerable.Repeat(Fixed, 12).ToArray(); foreach (var (d, k) in let) s[d] = k; return s; }

    /// <summary>The element's rows at some stations and its joint forces in its own axes (force along 1, 2, 3 and moment about them, I then J).</summary>
    static (double[] Rows, double[] Local, double L) Work(SolvedMembers m, int at, SolvedMembers.Frame f, double[][] u, double[] factors, double[] stations, double axial = 0)
    {
        m.Frames[at] = (m.Frames[at].Index, f);
        Span<double> r = stackalloc double[9];
        var l = SolvedFrames.Axes(m, f, r);
        double[] rows = new double[6 * stations.Length], joints = new double[12], local = new double[12];
        var n = new double[m.Frames.Max(x => x.Index) + 1];
        n[m.Frames[at].Index] = axial;
        Check(new SolvedFrames(m, n).Work(at, u, factors, stations, rows, joints), "the element is worked out");
        for (var part = 0; part < 4; part++) for (var a = 0; a < 3; a++) for (var k = 0; k < 3; k++) local[3 * part + a] += r[3 * a + k] * joints[3 * part + k];
        return (rows, local, l);
    }

    public static IEnumerable<(string Name, Action Run)> All()
    {
        yield return ("frame ends: a released end carries nothing, one with a spring what the spring gives, and a very stiff one is fixed", () => Beam((m, at, u) =>
        {
            var none = new double[m.Patterns.Count];
            var f = Bare(m, at);
            foreach (var axial in new[] { 0.0, -300.0 })
            {
                var (_, whole, l) = Work(m, at, f, u, none, [], axial);
                var big = whole.Max(Math.Abs);
                foreach (var dof in Enumerable.Range(0, 12))
                {
                    var (_, free, _) = Work(m, at, f with { Springs = Springs((dof, 0)) }, u, none, [], axial);
                    Near(free[dof], 0, big, $"released {dof}");
                    var (_, stiff, _) = Work(m, at, f with { Springs = Springs((dof, 1e24)) }, u, none, [], axial);
                    for (var k = 0; k < 12; k++) Near(stiff[k], whole[k], big, $"very stiff {dof}, force {k}");
                }
                // twist let go at both ends turns freely: it carries none, and nothing else changes
                var (_, loose, _) = Work(m, at, f with { Springs = Springs((3, 0), (9, 0)) }, u, none, [], axial);
                for (var k = 0; k < 12; k++) Near(loose[k], k % 6 == 3 ? 0 : whole[k], big, $"twist let go, force {k}");
            }
            // one end turned by itself: the spring and the member in a row
            var s = m.Sections[f.Section]; var mat = m.Materials[s.Material];
            var turned = u.Select(_ => new double[6]).ToArray();
            Span<double> r = stackalloc double[9];
            var length = SolvedFrames.Axes(m, f, r);
            for (var a = 0; a < 3; a++) turned[f.I][3 + a] = 0.001 * r[6 + a];
            double phi = 12 * mat.E * s.I33 / (mat.G * s.As2 * length * length), k33 = (4 + phi) / (1 + phi) * mat.E * s.I33 / length, k0 = 0.4 * k33;
            var (_, sprung, _) = Work(m, at, f with { Springs = Springs((5, k0)) }, turned, none, []);
            Near(sprung[5], 0.001 * k0 * k33 / (k0 + k33), 0.001 * k33, "a spring of its own at the end");
        }));

        yield return ("frame ends: the joints and the stations are in balance with every load, stiff ends and releases or none", () => Beam((m, at, u) =>
        {
            var factors = new double[m.Patterns.Count]; factors[0] = 1.5;
            SolvedMembers.Load[] loads =
            [
                new(SolvedMembers.LoadKind.Force, 0, false, 1, [3, 7, 2], [0.02, 0.4, 0.97]), new(SolvedMembers.LoadKind.Force, 0, false, 2, [5, 5], [0, 1]), new(SolvedMembers.LoadKind.Force, 0, false, 0, [2, 1], [0.1, 0.9]),
                new(SolvedMembers.LoadKind.Point, 0, false, 1, [11, -4, 6], [0.01, 0.35, 0.99]), new(SolvedMembers.LoadKind.Point, 0, false, 2, [9], [0.6]), new(SolvedMembers.LoadKind.Point, 0, false, 0, [8], [0.5]), new(SolvedMembers.LoadKind.Moment, 0, false, 0, [1, 2], [0.2, 0.8]),
            ];
            (double Sum, double Arm) Of(int axis, SolvedMembers.LoadKind kind, double l, double upTo, bool within)
            {
                double sum = 0, arm = 0; // the arm about upTo
                foreach (var w in loads.Where(w => w.Axis == axis && (kind == SolvedMembers.LoadKind.Moment) == (w.Kind == SolvedMembers.LoadKind.Moment)))
                    if (w.Kind == SolvedMembers.LoadKind.Point) { for (var k = 0; k < w.At.Length; k++) if (w.At[k] * l <= upTo) { sum += 1.5 * w.Values[k]; arm += 1.5 * w.Values[k] * (upTo - w.At[k] * l); } }
                    else
                        for (var k = 0; k + 1 < w.At.Length; k++)
                            for (int i = 0, steps = 20000; i < steps; i++)
                            {
                                double t = (i + 0.5) / steps, x = (w.At[k] + (w.At[k + 1] - w.At[k]) * t) * l;
                                if (x > upTo) break;
                                var q = 1.5 * (w.Values[k] + (w.Values[k + 1] - w.Values[k]) * t) * (w.At[k + 1] - w.At[k]) * l / steps;
                                sum += q; arm += q * (upTo - x);
                            }
                return (sum, arm);
            }
            foreach (var springs in new[] { null, Springs((5, 0)), Springs((4, 0), (11, 0), (10, 500)), Springs((1, 0), (6, 0), (3, 0)) })
                foreach (var rigid in new[] { 0.0, 0.5, 1.0 })
                {
                    var f = Bare(m, at) with { Loads = loads, OffsetI = 250, OffsetJ = 200, Rigid = rigid, Springs = springs };
                    Span<double> r = stackalloc double[9];
                    var full = SolvedFrames.Axes(m, f, r);
                    double[] stations = [250, full * 0.35 - 1, full * 0.5 + 1, full * 0.7, full - 200];
                    var (rows, j, l) = Work(m, at, f, u, factors, stations);
                    var size = j.Max(Math.Abs);
                    void Same(double a, double b, string what) => Check(Math.Abs(a - b) <= 1e-6 * size, $"{what} (rigid {rigid}): {a}, not {b}");
                    for (var a = 0; a < 3; a++) Same(j[a] + j[6 + a] + Of(a, SolvedMembers.LoadKind.Force, l, l, true).Sum, 0, "the forces along " + (a + 1));
                    Same(j[3] + j[9] + Of(0, SolvedMembers.LoadKind.Moment, l, l, true).Sum, 0, "the twist");
                    // moments about joint J: about axis 3 a force along 2 at I turns one way, about axis 2 a force along 3 the other
                    Same(j[5] + j[11] - j[1] * l - Of(1, SolvedMembers.LoadKind.Force, l, l, true).Arm, 0, "the moments about 3");
                    Same(j[4] + j[10] + j[2] * l + Of(2, SolvedMembers.LoadKind.Force, l, l, true).Arm, 0, "the moments about 2");
                    for (var k = 0; k < stations.Length; k++)
                    {
                        double x = stations[k];
                        var (q1, _) = Of(0, SolvedMembers.LoadKind.Force, l, x, false); var (q2, a2) = Of(1, SolvedMembers.LoadKind.Force, l, x, false); var (q3, a3) = Of(2, SolvedMembers.LoadKind.Force, l, x, false);
                        Same(rows[6 * k], -j[0] - q1, "P at " + x); Same(rows[6 * k + 1], -j[1] - q2, "V2 at " + x); Same(rows[6 * k + 2], -j[2] - q3, "V3 at " + x);
                        Same(rows[6 * k + 5], -j[5] + j[1] * x + a2, "M3 at " + x); Same(rows[6 * k + 4], j[4] + j[2] * x + a3, "M2 at " + x);
                    }
                }
        }));

        yield return ("frame ends: a release lies at the face of the support and leaves the shear times the offset on the joint, as ETABS 23.2 lists for a pinned beam", () => Beam((m, at, u) =>
        {
            // ETABS 23.2, small design model, beam 39, Dead: V2 is 1959.66 N at both faces, M3 is 0 there, and the joints have 348428 N mm, 177.8 mm times it
            var f = Bare(m, at) with { Beam = true, OffsetI = 177.8, OffsetJ = 177.8, Loads = [new(SolvedMembers.LoadKind.SelfWeight, 0, true, 2, [-1], [])], Springs = Springs((4, 0), (5, 0), (10, 0), (11, 0)) };
            var factors = new double[m.Patterns.Count]; factors[0] = 1;
            Span<double> r = stackalloc double[9];
            var full = SolvedFrames.Axes(m, f, r);
            var (rows, j, _) = Work(m, at, f, u, factors, [177.8, full / 2, full - 177.8]);
            var q = m.Sections[f.Section].WeightPerLength * (full - 2 * 177.8) / 2;
            Near(rows[1], -q, q, "V2 at the face of I"); Near(rows[13], q, q, "V2 at the face of J");
            Near(rows[5], 0, q, "M3 at the face of I"); Near(rows[17], 0, q, "M3 at the face of J");
            Near(Math.Abs(j[5]), q * 177.8, q, "the moment on joint I"); Near(Math.Abs(j[11]), q * 177.8, q, "the moment on joint J");
            Near(rows[11], q * (full - 2 * 177.8) / 4, q * full, "M3 at the middle");
        }));

        yield return ("frame ends: an end that is stiff over the support bends over its clear length only", () => Beam((m, at, u) =>
        {
            var f = Bare(m, at) with { OffsetI = 300, OffsetJ = 200, Rigid = 0.5 };
            var s = m.Sections[f.Section]; var mat = m.Materials[s.Material];
            Span<double> r = stackalloc double[9];
            var full = SolvedFrames.Axes(m, f, r);
            var turned = u.Select(_ => new double[6]).ToArray();
            for (var a = 0; a < 3; a++) turned[f.I][3 + a] = 0.001 * r[6 + a];
            var (_, j, _) = Work(m, at, f, turned, new double[m.Patterns.Count], []);
            double l = full - 250, a1 = 150, phi = 12 * mat.E * s.I33 / (mat.G * s.As2 * l * l), k = mat.E * s.I33 / (l * l * l * (1 + phi));
            Near(j[5], 0.001 * k * ((4 + phi) * l * l + 12 * l * a1 + 12 * a1 * a1), 0.001 * k * l * l, "the moment at the turned joint");
        }));

        yield return ("frame ends: an element whose record says it has a release takes it from the program, frame by frame, and is checked with the others", () => SolvedResultsTests.With((folder, fake, link) =>
        {
            // one frame's record says its end is not fixed in some way: the way is asked of the program
            var file = Path.Combine(folder, "m5.Y_");
            var name = SolvedMembers.Open(file).Frames.First(f => f.Frame.Beam && f.Frame.Name.EndsWith("-1", StringComparison.Ordinal)).Frame.Name;
            var b = File.ReadAllBytes(file);
            byte[] had = [.. BitConverter.GetBytes(name.Length), .. System.Text.Encoding.Unicode.GetBytes(name)];
            var changed = 0;
            for (int at = 0, i; (i = b.AsSpan(at).IndexOf(had)) >= 0; at += i + 1)
                if (at + i >= 24 && BitConverter.ToInt32(b, at + i - 24) == 0x1B59) { b[at + i + had.Length + 113 + 12] = 76; changed++; }
            File.WriteAllBytes(file, b);
            Check(changed == 1 && SolvedMembers.Open(file).Frames.Count(f => f.Frame.Let) == 1, $"{changed} records changed");
            Check(SolvedMembers.Open(file) is var m && m.GiveReleases(_ => null) == 0 && m.Frames.Single(f => f.Frame.Let).Frame.Why!.Contains("release"), "without the program's word it stays with the program");
            Check(m.GiveReleases(n => n == name[..^2] ? Springs((11, 0)) : null) == 0, "a release at the frame's other end is not this piece's");
            var w = SolvedResultsTests.Writer(folder);
            w.Fast(link, SolvedResultsTests.Calls);
            Check(w.Solved!.Calls.Contains("FrameForce") && w.Solved.OddObjects("FrameForce").Count == 1, "without its releases only that element is read from the program: " + string.Join("; ", w.SolvedNotes));
            Directory.Delete(Path.Combine(folder, "results"), true);

            // a spring against twist so stiff that it is as good as fixed: ETABS's own numbers of the fixed beam (one in bending would also make the offset rigid)
            fake.Ends = n => n == name[..^2] ? Springs((3, 1e15)) : null;
            w = SolvedResultsTests.Writer(folder);
            w.Fast(link, SolvedResultsTests.Calls); w.Prove(link, true); w.Prove(link, false);
            Check(w.Solved!.Has("FrameForce", "PX") && w.Solved.Unproven("FrameForce", "PX") is null && w.Solved.Rest("FrameForce").Count == 0, string.Join("; ", w.SolvedNotes));
            Check(File.ReadAllText(Path.Combine(folder, "results", SolvedResults.FileName)).Contains("\"releases\""), "the releases are kept with the results");
            Check(SolvedResultsTests.Worst(folder, fake, "FrameForce", "PX", out var worked) < 1e-6 && worked, "read back by the Engine, the same");
            Directory.Delete(Path.Combine(folder, "results"), true);

            // let go, it is not what ETABS gave for the fixed one: named, and read from the program
            fake.Ends = n => n == name[..^2] ? Springs((5, 0)) : null;
            w = SolvedResultsTests.Writer(folder);
            w.Fast(link, SolvedResultsTests.Calls); w.Prove(link, true); w.Prove(link, false);
            Check(w.Solved!.Rest("FrameForce").SequenceEqual([name]), "only that element differs: " + string.Join("; ", w.SolvedNotes));
        }));

        yield return ("frame ends: a load case with a point load on a frame is checked apart from the others", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-ends-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-safe-thick.zip"), folder);
                // the line load on a beam (Ehab's model, Live) under another tag: its values as point loads
                var file = Path.Combine(folder, "thick.Y_");
                var b = File.ReadAllBytes(file);
                byte[] had = [.. BitConverter.GetBytes(6007)];
                var changed = 0;
                for (int at = 0, i; (i = b.AsSpan(at).IndexOf(had)) >= 0; at += i + 1)
                    if (BitConverter.ToInt32(b, at + i + 4) >= 60 && BitConverter.ToInt32(b, at + i + 8) == 1) { b[at + i] = 0x76; changed++; }
                Check(changed > 0, "a line load was changed");
                File.WriteAllBytes(file, b);
                Dictionary<string, List<(string, double)>?> loads = new() { ["Dead"] = [("Dead", 1)], ["Live"] = [("Live", 1)], ["Modal"] = null };
                var s = SolvedResults.Open(Path.Combine(folder, "thick.FDB"), folder, [.. loads.Keys], loads, "kN", "m", out var why);
                Check(s is not null, why ?? "");
                Check(s!.ClassOf("FrameForce", "Live") == SolvedResults.Plain + SolvedResults.PointsOf, "a class of its own: " + s.ClassOf("FrameForce", "Live"));
                Check(s.ClassOf("FrameForce", "Dead") == SolvedResults.Plain && s.ClassOf("AreaForceShell", "Live") == SolvedResults.Plain, "the others stay");
                Check(!s.EachCase, "nothing in the model is of a kind not met");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
    }
}
