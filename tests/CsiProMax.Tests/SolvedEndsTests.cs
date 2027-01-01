using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;

/// <summary>
/// Frame ends that are let go, held by a spring or stiff over the support, and point loads, worked out from the joints'
/// movements (Ahmed 2026-12-30: "build literally everything so that we check once"). They hold the element to
/// statics, to its closed forms, to what ETABS 23.2 lists for a pinned beam, and to its analysed model with every kind of end.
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
                System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-ends.zip"), folder);
                Dictionary<string, List<(string, double)>?> loads = new() { ["Dead"] = [("Dead", 1)], ["Live"] = [("Live", 1)], ["Point"] = [("Point", 1)], ["Moment"] = [("Moment", 1)], ["Modal"] = null };
                var s = SolvedResults.Open(Path.Combine(folder, "ends.EDB"), folder, [.. loads.Keys], loads, "kN", "m", out var why);
                Check(s is not null, why ?? "");
                foreach (var c in new[] { "Point", "Moment" }) Check(s!.ClassOf("FrameForce", c) == SolvedResults.Plain + SolvedResults.PointsOf, "a class of its own: " + s.ClassOf("FrameForce", c));
                foreach (var c in new[] { "Dead", "Live" }) Check(s!.ClassOf("FrameForce", c) == SolvedResults.Plain, "the others stay");
                Check(!s!.EachCase, "nothing in the model is of a kind not met");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        // The PC check of 2026-12-30: ten portals made for it, each beam with another kind of end, a load case for each kind
        // of load, analysed by ETABS 23.2. Nothing but the frames holds a column's top, so what they put on it adds up to
        // nothing: that needs every end, load and movement right.
        yield return ("frame ends: ETABS 23.2's own analysed model with every kind of end: at each free joint the frames are in balance in every load case", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-ends-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-ends.zip"), folder);
                var m = SolvedMembers.Open(Path.Combine(folder, "ends.Y_"));
                Dictionary<string, double[]> ends = new()
                {
                    ["6"] = Springs((5, 0)), ["9"] = Springs((4, 0), (5, 0), (10, 0), (11, 0)), ["12"] = Springs((3, 0)), ["15"] = Springs((7, 0)), ["18"] = Springs((5, 8e9), (11, 8e9)),
                    ["24"] = Springs((11, 0)), ["27"] = Springs((5, 0)), ["30"] = Springs((6, 0)),
                };
                foreach (var (_, f) in m.Frames)
                    Check(ends.GetValueOrDefault(f.Name) is { } e ? f.Springs is { } had && had.Zip(e).All(x => x.First.Equals(x.Second) || Math.Abs(x.First - x.Second) < 1) : f.Springs is null, $"the releases of frame {f.Name}: {string.Join(", ", f.Springs ?? [])}");
                Check(m.Frames.All(f => f.Frame.Why is null), "every frame is read: " + string.Join("; ", m.Frames.Where(f => f.Frame.Why is not null).Select(f => f.Frame.Name + " " + f.Frame.Why)));
                using var y = RunResults.Open(Path.Combine(folder, "ends.Y"));
                var bad = new List<string>();
                foreach (var pattern in new[] { "Dead", "Live", "Point", "Moment", "Trapezoid", "Side", "Temp" })
                {
                    var u = y.GetDisplacements(y.Case(pattern)!, 0)!;
                    var factors = m.Patterns.Select(p => p.Trim().Equals(pattern, StringComparison.OrdinalIgnoreCase) ? 1.0 : 0).ToArray();
                    Check(factors.Sum() == 1, pattern + " is among the patterns: " + string.Join(", ", m.Patterns));
                    var sums = m.JointNames.Select(_ => new double[6]).ToArray();
                    double force = 0, moment = 0;
                    var frames = new SolvedFrames(m);
                    var o = new double[12];
                    for (var i = 0; i < m.Frames.Count; i++)
                    {
                        Check(frames.Work(i, u, factors, default, default, o), "worked out");
                        for (var k = 0; k < 6; k++) { sums[m.Frames[i].Frame.I][k] += o[k]; sums[m.Frames[i].Frame.J][k] += o[6 + k]; }
                        for (var k = 0; k < 12; k++) if (k % 6 < 3) force = Math.Max(force, Math.Abs(o[k])); else moment = Math.Max(moment, Math.Abs(o[k]));
                    }
                    for (var j = 0; j < sums.Length; j++)
                        if (m.Xyz[3 * j + 2] > 1)
                            for (var k = 0; k < 6; k++)
                                if (Math.Abs(sums[j][k]) > 1e-6 * (k < 3 ? force : moment)) bad.Add($"{pattern}, joint {m.JointNames[j].Trim()} ({m.Frames.First(f => f.Frame.Beam && (f.Frame.I == j || f.Frame.J == j)).Frame.Name}), {k + 1}: {sums[j][k]:G4} of {(k < 3 ? force : moment):G4}");
                }
                Check(bad.Count == 0, bad.Count + " not in balance: " + string.Join("; ", bad.Take(40)));
                // a model with no floors or walls: a table of them has no rows, and opens (it stopped the results from opening)
                var loads = m.Patterns.Where(p => !p.StartsWith('~')).ToDictionary(p => p, p => (List<(string, double)>?)[(p, 1)]);
                var s = SolvedResults.Open(Path.Combine(folder, "ends.EDB"), folder, [.. loads.Keys], loads, "kN", "m", out var why);
                Check(s is not null, why ?? "");
                foreach (var call in new[] { "AreaForceShell", "AreaJointForceShell", "AreaStressShell", "AreaStrainShell" }) Check(s!.Rows(call, "Dead").Rows == 0, call + " has no rows");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        // RX7N, analysed by ETABS 23.2 on Ahmed's PC: a wall, a slab and frames of an anisotropic material, and frames that change along their length. Until 0.5.2 the
        // first were left to ETABS, and the second in a time history's reactions. In SAFE, whose own numbers have not been seen, they go the same way, and have every load case checked (2027-01-01).
        // RX10 the same way: membranes of concrete, orthotropic and anisotropic materials with modifiers unlike each way. The tie in a wall's plane goes by its f12 (until 0.5.2 by f22).
        foreach (var (name, zip, file, count) in new[] { ("anisotropic walls, slabs and frames, and frames that change along their length, have ETABS 23.2's own forces, and go the same way in SAFE with every load case checked (RX7N)", "solved-aslant.zip", "ways.Y_", 1000),
            ("membrane walls and slabs, and walls whose three modifiers are unlike, have ETABS 23.2's own forces, and go the same way in SAFE with every load case checked (RX10)", "solved-membrane.zip", "membrane.Y_", 800) })
        yield return ("frame ends: " + name, () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-aslant-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples", zip), folder);
                var m = SolvedMembers.Open(Path.Combine(folder, file)); m.LeaveAway();
                // kN and m in the tables, N and mm in the run's own files
                List<string[]> Table(string name) => [.. File.ReadLines(Path.Combine(folder, name + ".txt")).Skip(1).Select(l => l.Split('\t'))];
                static double N(string s) => double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
                var joints = m.JointNames.Select((n, i) => (n.Trim(), i)).ToDictionary(x => x.Item1, x => x.i);
                var moved = Table("JointDispl").GroupBy(r => r[1]).ToDictionary(g => g.Key, g =>
                {
                    var u = m.JointNames.Select(_ => new double[6]).ToArray();
                    foreach (var r in g) for (var k = 0; k < 6; k++) u[joints[r[0]]][k] = N(r[2 + k]) * (k < 3 ? 1000 : 1);
                    return u;
                });
                double[] Factors(string pattern) => [.. m.Patterns.Select(p => p.Trim() == pattern ? 1.0 : 0)];
                var frames = new SolvedFrames(m); var shells = new SolvedShells(m, true, ThickPlate.Ways[0]);
                var bad = new List<string>(); var same = 0; var met = new HashSet<string>();
                void Set(string table, int per, Func<string, string, double[]?> ours, Func<int, double> unit)
                {
                    if (!File.Exists(Path.Combine(folder, table + ".txt"))) return;
                    foreach (var g in Table(table).GroupBy(r => (Element: r[0], Case: r[2])))
                    {
                        met.Add(g.Key.Element);
                        if (ours(g.Key.Element, g.Key.Case) is not { } o) { if (g.Key.Element is not ("MWO3A" or "MWA0A")) bad.Add($"{table} {g.Key}: left to ETABS"); continue; } // these two are warmed and sheared by it
                        var theirs = g.SelectMany(r => Enumerable.Range(0, per).Select(k => N(r[3 + k]))).ToArray(); var most = theirs.Max(Math.Abs);
                        for (var k = 0; k < theirs.Length; k++) if (Math.Abs(o[k] * unit(k % per) - theirs[k]) <= 1e-9 + 1e-6 * most) same++; else bad.Add($"{table} {g.Key} {k}: {o[k] * unit(k % per):G7}, ETABS {theirs[k]:G7}");
                    }
                }
                static double Ends(int k) => k < 3 ? 1e-3 : 1e-6;
                Set("FrameJointForce", 6, (e, c) => { var o = new double[12]; return frames.Work(m.Frames.FindIndex(f => f.Frame.Name.Trim() == e), moved[c], Factors(c), default, default, o) ? o : null; }, Ends);
                Set("AreaJointForceShell", 6, (e, c) => { var o = new double[24]; return shells.Joints(m.Shells.FindIndex(x => x.Name.Trim() == e), moved[c], null, Factors(c), o) ? o : null; }, Ends);
                Set("AreaForceShell", 8, (e, c) => { var o = new double[32]; return shells.Work(m.Shells.FindIndex(x => x.Name.Trim() == e), moved[c], Factors(c), o) ? o : null; }, k => k is 3 or 4 or 5 ? 1e-3 : 1);
                Check(bad.Count == 0 && same > count, $"{same} equal, {bad.Count} not: " + string.Join("; ", bad.Take(12)));
                var safe = SolvedMembers.Open(Path.Combine(folder, file)); safe.LeaveAway(safe: true);
                var kept = safe.Frames.Where(f => f.Frame.Why is null).Select(f => f.Frame.Name.Trim()).Concat(safe.Shells.Where(x => x.Why is null).Select(x => x.Name.Trim())).ToHashSet(StringComparer.Ordinal);
                // what is left to ETABS itself, a membrane that a degree shears, is left to SAFE as well
                var etabs = SolvedMembers.Open(Path.Combine(folder, file)); etabs.LeaveAway();
                var away = etabs.Shells.Where(x => x.Why is not null).Select(x => x.Name.Trim()).ToHashSet(StringComparer.Ordinal);
                var gone = met.Where(e => !kept.Contains(e) && !away.Contains(e)).ToList();
                Check(safe.Assumed && gone.Count == 0, "left to SAFE: " + string.Join(" ", gone));
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        // RX11, analysed by ETABS 23.2 on Ahmed's PC: ribbed and waffle slabs of every size, along either axis, turned and with modifiers (gap 117).
        yield return ("frame ends: the stresses and strains of ribbed and waffle slabs are ETABS 23.2's own (RX11, 2027-01-01)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-ribs-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/solved-ribs.zip"), folder);
                var m = SolvedMembers.Open(Path.Combine(folder, "ribs.Y_"));
                var file = CsiProMax.ProgramFiles.EdbSave.Open(Path.Combine(folder, "ribs.EDB"));
                var tops = file.ShellSections.Where(p => p.Get("SLABTYPE") is "Ribbed" or "Waffle").ToDictionary(p => p.Name, p => SolvedResults.RibTops(p).Split('\u0001', StringSplitOptions.RemoveEmptyEntries).Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray());
                // element, then its 8 forces, 8 stresses and 8 strains (x 1000) in kN and m
                var (same, bad, slabs) = (0, new List<string>(), new HashSet<string>());
                foreach (var r in File.ReadLines(Path.Combine(folder, "ribs.txt")).Skip(1).Select(l => l.Split('\t')))
                {
                    var v = r.Skip(2).Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                    var sec = m.ShellSections[m.Shells.First(s => s.Name.Trim() == r[0]).Section];
                    slabs.Add(sec.Name);
                    foreach (var (call, from) in new[] { ("AreaStressShell", 8), ("AreaStrainShell", 16) })
                    {
                        if (sec.Thick && from == 16) continue; // a thick shell's strains change across it less than its forces do (ThickStrain)
                        // N and mm in the run's own files
                        var o = v.Take(8).Select((x, k) => k is 3 or 4 or 5 ? x * 1000 : x).ToArray();
                        SolvedResults.Face(call, m, sec, (tops[sec.Name][0], tops[sec.Name][1]), o);
                        var most = v.Skip(from).Take(8).Max(Math.Abs);
                        for (var k = 0; k < 8; k++) if (Math.Abs(o[k] * 1000 - v[from + k]) <= 1e-9 * most) same++; else bad.Add($"{r[0]} {sec.Name} {r[1]} {call} {k}: {o[k] * 1000:G9}, ETABS {v[from + k]:G9}");
                    }
                }
                Check(bad.Count == 0 && slabs.Count == 19 && same > 3000, $"{slabs.Count} slabs, {same} equal, {bad.Count} not: " + string.Join("; ", bad.Take(12)));
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        // The PC check of 2026-12-30, model RM in SAP2000 26.3: areas named "RM-2L00" were taken for pieces of an object "RM"
        yield return ("frame ends: an element's object is found when its own name has a dash", () =>
        {
            static string Of(bool always, params string[] n) => string.Join(" ", SolvedResults.ObjectsOf(n, always));
            Check(Of(false, "1", "RM-2L00", "RM-2L01", "7-1", "7-2", "A-7-1", "A-7-2", "B-3", "-4", "C-") == "1 RM-2L00 RM-2L01 7 7 A-7 A-7 B-3 -4 C-", Of(false, "1", "RM-2L00", "RM-2L01", "7-1", "7-2", "A-7-1", "A-7-2", "B-3", "-4", "C-"));
            Check(Of(true, "1-1", "RMXC0-1", "B-3-1") == "1 RMXC0 B-3", "SAP2000's frames always have their piece's number");
        });

        // The PC check of 2026-12-30, model RM in SAP2000 26.3: a design made the design combinations again, DCON3 for DCON1
        yield return ("frame ends: design combinations the program made again are read from it, not taken from the model's file", () =>
        {
            var link = new SafeMemory(new MemoryEtabs(), new MadeAgain());
            var file = Combos.Of([new() { Name = "LIN", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"DEAD\"", "SF", "1.2"]] }, new() { Name = "DCON1", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"DEAD\"", "SF", "1.4"]] }]);
            Check(ReferenceEquals(Combos.AsRan(link, file, ["LIN", "DCON1"]), file), "none is new: the file's");
            var after = Combos.AsRan(link, file, ["LIN", "DCON1"], designed: true);
            Check(after["DCON1"] is { Type: "envelope" } && after["LIN"].Parts.SequenceEqual([("DEAD", false, 1.2)]), "after a design the program's, though the names are the same");
            var at = Directory.CreateTempSubdirectory("cpm-combos-").FullName;
            try
            {
                Combos.Keep(at, "copy", "S", after);
                var kept = Combos.Kept(at, "copy", "S")!;
                Check(kept.Count == 2 && kept["DCON1"].Type == "envelope" && kept["DCON1"].Parts.SequenceEqual(after["DCON1"].Parts), "kept beside the copy");
                Check(Combos.Kept(at, "copy", "T") is null && Combos.Kept(at, "other", "S") is null, "only for the run it is of");
            }
            finally { Directory.Delete(at, true); }
            var ran = Combos.AsRan(link, file, ["LIN", "DCON3"]);
            Check(ran.Count == 2 && ran["LIN"].Parts.SequenceEqual([("DEAD", false, 1.2)]) && ran["DCON3"] is { Type: "envelope" } made && made.Parts.SequenceEqual([("DEAD", false, 1.4), ("LIN", true, 0.5)]), "read from the program: " + string.Join("; ", ran.Values.Select(d => d.Name + " " + d.Type + " " + string.Join(",", d.Parts))));
            var built = Combos.WithCombos(new TableData(["OutputCase", "CaseType", "StepType", "GlobalFZ"], [["DEAD", "LinStatic", "", "10"]]), ran, ["DCON3"], [], "Base Reactions");
            Check(built.Rows.Count == 3 && built.Rows[1][3] == "14", "built: " + string.Join(" / ", built.Rows.Select(r => string.Join(",", r))));
        });

        // The large model's check of 2026-12-30: ETABS answered 1, held no results, and crashed an hour later
        yield return ("frame ends: a program that answers the analysis with an error and gives no results has its copy saved and opened again, or the run stops", () =>
        {
            foreach (var (gives, wakes) in new[] { (true, true), (false, true), (false, false) })
            {
                var model = new NoHandles(gives, wakes);
                using var link = new ComEtabs(CsiProgram.Etabs, () => model);
                var said = new List<string>();
                if (gives) Check(NumericResults.Call(link, "JointDispl", "DEAD").Rows == 1, "rows");
                var lost = EngineRun.ResultsHeld(link, ["DEAD"], "copy.EDB", said.Add);
                Check((lost is null) == (gives || wakes), $"gives {gives}, wakes {wakes}: {lost}");
                Check(string.Join(",", model.File.Asked) == (gives ? "" : "save,open copy.EDB") && said.Count == (gives ? 0 : 1), string.Join(",", model.File.Asked));
            }
        });

        // OLD220 (kip and inch) of 2026-12-31: DStlS1, 1.4 Dead + 1.4 SDead, of a table written to two decimals
        yield return ("frame ends: a combination's table is held against the program's to the decimals it is written in", () =>
        {
            string[] f = ["Story", "OutputCase", "FYR"];
            double Off(string built, string own) => Combos.CompareRows(f, [["S", "C", built]], new TableData(f, [["S", "C", own]]), 2.8).Diff;
            Check(Off("5645.124", "5645.14") == 0, "the rounding of two load cases");
            Check(Math.Abs(Off("5645.10", "5645.14") - 0.04) < 1e-9, "more than that is a difference");
            Check(Math.Abs(Off("5645.1", "5645") - 0.1) < 1e-9, "a whole number says nothing of its decimals");
        });
        yield return ("frame ends: a principal direction is held against a combination only where the forces have one", () =>
        {
            static NumericResults.Read Of(double angle, double max, double min) => new() { Rows = 2, Texts = { ("Elm", ["1", "2"]) }, Numbers = { ("FMax", [100.0, max]), ("FMin", [-50.0, min]), ("FAngle", [10.0, angle]) } };
            double Off(double max, double min) => Combos.Compare(Of(1, max, min), Of(89.8, max, min)).First(x => x.Field == "FAngle").Diff;
            Check(Off(1e-9, 0) == 0, "rounding has no direction");
            // CW2 of 2026-12-31: every in-plane force of the slab is rounding, 1E-12 beside moments of 5
            static NumericResults.Read Flat(double angle) => new() { Rows = 1, Texts = { ("Elm", ["1"]) }, Numbers = { ("FMax", [3e-12]), ("FMin", [-1e-12]), ("FAngle", [angle]), ("M11", [5.0]) } };
            Check(Combos.Compare(Flat(1), Flat(89)).First(x => x.Field == "FAngle").Diff == 0, "forces of nothing but rounding have no direction");
            // the twist of beams that are not twisted, beside their bending in N-mm; and a real difference of the bending
            NumericResults.Read Beams(double t, double m) => new() { Rows = 2, Texts = [("Obj", ["1", "2"])], Numbers = [("T", [t, 0]), ("M3", [m, 3.2e8])] };
            Check(Combos.Compare(Beams(0.0003611, 5), Beams(0.00036108, 5)).All(x => x.Diff == 0), "a twist that is rounding");
            Check(Combos.Compare(Beams(4, 5), Beams(3, 5)).First(x => x.Field == "T").Diff == 1 && Combos.Compare(Beams(0, 5), Beams(0, 5000)).First(x => x.Field == "M3").Diff == 4995, "and one that is not");
            Check(Off(5, 1) > 80, "a force has");
        });

        // The PC check of 2026-12-30: O4's MODAL is set not to run, and eight calls were named as not read
        yield return ("frame ends: a load case the program has not analysed is not asked for", () =>
        {
            using var link = new ComEtabs(CsiProgram.Sap2000, () => new CaseStates());
            Check(string.Join(",", EtabsTools.CasesWithoutResults(link)) == "MODAL,LATE", "by the program's own status");
        });

        // The PC check of 2026-12-30: RM run again in the SAP2000 window that had run it brought no result table
        yield return ("frame ends: an analysed model whose result tables are all listed empty has its load cases selected, and is listed again", () =>
        {
            foreach (var (locked, wakes) in new[] { (true, true), (true, false), (false, false) })
            {
                var model = new StaleSelection(locked, wakes);
                using var link = new ComEtabs(CsiProgram.Sap2000, () => model);
                var t = link.Tables().ToDictionary(x => x.Name, x => x.Empty);
                Check(t["Base Reactions"] == !locked && t["Joint Displacements"] == !locked && t["Steel Design 1 - Summary Data - AISC 360-16"], $"locked {locked}, wakes {wakes}");
                Check(t["Element Forces - Frames"] == (!locked || wakes), "the list is taken again, and only not believed when it still says so");
                Check(string.Join(",", model.DatabaseTables.Selected) == (locked ? "DEAD,LIVE,LIN" : ""), "every load case and combination: " + string.Join(",", model.DatabaseTables.Selected));
            }
        });
    }
}

public sealed class MadeAgain
{
    public Combo RespCombo { get; } = new();
    public sealed class Combo
    {
        public int GetTypeOAPI(string Name, ref int ComboType) { ComboType = Name == "LIN" ? 0 : 1; return 0; }
        public int GetCaseList(string Name, ref int NumberItems, ref int[] CNameType, ref string[] CName, ref double[] SF)
        {
            (NumberItems, CNameType, CName, SF) = Name == "LIN" ? (1, [0], ["DEAD"], [1.2]) : (2, (int[])[0, 1], (string[])["DEAD", "LIN"], (double[])[1.4, 0.5]);
            return 0;
        }
    }
}

public sealed class CaseStates
{
    public sealed class Analysis { public int GetCaseStatus(ref int n, ref string[] names, ref int[] status) { names = ["DEAD", "MODAL", "LATE"]; status = [4, 1, 2]; n = 3; return 0; } }
    public Analysis Analyze { get; } = new();
}

public sealed class NoHandles(bool gives, bool wakes)
{
    public sealed class Files { public List<string> Asked { get; } = []; public int Save(string FileName) { Asked.Add("save"); return 0; } public int OpenFile(string FileName) { Asked.Add("open " + FileName); return 0; } }
    public sealed class SetupApi { public int DeselectAllCasesAndCombosForOutput() => 0; public int SetCaseSelectedForOutput(string Name, bool Selected) => 0; public int SetOptionMultiStepStatic(int Value) => 0; }
    public interface cAnalysisResults { int JointDispl(string Name, int ItemTypeElm, ref int NumberResults, ref string[] Obj, ref double[] U1); }
    public sealed class ResultsApi(NoHandles of) : cAnalysisResults
    {
        public SetupApi Setup { get; } = new();
        public int JointDispl(string Name, int ItemTypeElm, ref int NumberResults, ref string[] Obj, ref double[] U1)
        {
            NumberResults = of.Now ? 1 : 0; Obj = of.Now ? ["1"] : []; U1 = of.Now ? [0.5] : [];
            return 0;
        }
    }
    internal bool Now => gives || wakes && File.Asked.Count == 2;
    public Files File { get; } = new();
    public ResultsApi Results => new(this);
    public bool GetModelIsLocked() => true;
    public string GetModelFilename(bool IncludePath = true) => "copy.EDB";
}

public sealed class StaleSelection(bool locked, bool wakes)
{
    public sealed class Names(string[] names) { public int GetNameList(ref int n, ref string[] a) { a = names; n = names.Length; return 0; } }
    public sealed class TablesApi(bool wakes)
    {
        public List<string> Selected { get; } = [];
        public int GetAllTables(ref int n, ref string[] keys, ref string[] names, ref int[] import, ref bool[] empty)
        {
            var on = wakes && Selected.Count > 0;
            keys = ["Load Case Definitions", "Base Reactions", "Joint Displacements", "Element Forces - Frames", "Steel Design 1 - Summary Data - AISC 360-16"];
            names = [.. keys]; import = [2, 0, 0, 0, 0]; empty = [false, !on, !on, true, true]; n = keys.Length;
            return 0;
        }
        public int GetAvailableTables(ref int n, ref string[] keys, ref string[] names, ref int[] import) => 1;
        public int SetLoadCasesSelectedForDisplay(ref string[] a) { Selected.AddRange(a); return 0; }
        public int SetLoadCombinationsSelectedForDisplay(ref string[] a) { Selected.AddRange(a); return 0; }
    }
    public Names LoadCases { get; } = new(["DEAD", "LIVE"]);
    public Names RespCombo { get; } = new(["LIN"]);
    public TablesApi DatabaseTables { get; } = new(wakes);
    public bool GetModelIsLocked() => locked;
}
