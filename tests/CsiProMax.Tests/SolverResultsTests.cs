using System.IO.Compression;
using System.Text;
using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;

/// <summary>
/// The analysis engine's result files read without the program (Ahmed 2026-12-04, step 3). The files here are built in
/// the layout read from an ETABS 23.2 run on Ahmed's PC (results-database version 84); his files are not put in the
/// public repo. The field test proves the reader against the program's own tables on real runs.
/// </summary>
static class SolverResultsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    // .Y$$ as the engine writes it (the right-hand number is the family's size in bytes).
    static string Index(params (string Family, string File, long Bytes)[] families) =>
        " SAPFire results-database version:           84\r\n Type    Result      File                  Records\r\n" +
        string.Concat(families.Select(f => $" Resp    {f.Family,-12}{f.File,-22}1{f.Bytes,22}\r\n"));

    // One case record of the .Y index: name (256), number (negative), kind, nine whole numbers, then per family the
    // marker (1, steps), the file letters (7) and each step's start and end.
    static byte[] CaseRecord(string name, int number, int kind, params (string File, (long, long)[] Steps)[] families) => CaseRecord(name, "", number, kind, families);

    static byte[] CaseRecord(string name, string startsFrom, int number, int kind, params (string File, (long, long)[] Steps)[] families)
    {
        var r = new MemoryStream();
        r.Write(Encoding.ASCII.GetBytes(name.PadRight(128))); r.Write(Encoding.ASCII.GetBytes(startsFrom.PadRight(128)));
        foreach (var i in new[] { -number, kind, -1, 0, 0, 10005, 1, families.Max(f => f.Steps.Length), 1, 0, -1 }) r.Write(BitConverter.GetBytes(i));
        foreach (var (file, steps) in families)
        {
            r.Write(BitConverter.GetBytes(1)); r.Write(BitConverter.GetBytes(steps.Length));
            foreach (var (a, b) in steps) { r.Write(Encoding.ASCII.GetBytes(file.PadRight(7))); r.Write(BitConverter.GetBytes(a)); r.Write(BitConverter.GetBytes(b)); }
            r.Write(BitConverter.GetBytes(0)); r.Write(BitConverter.GetBytes(-1));
        }
        return r.ToArray();
    }

    // The modal case's modes: 1001, the modes sought, 40 bytes, then per mode the eigenvalue, 1.0 and a whole number.
    static byte[] ModeRecords(int sought, params double[] eigenvalues)
    {
        var r = new MemoryStream();
        r.Write(BitConverter.GetBytes(1001)); r.Write(BitConverter.GetBytes(sought)); r.Write(new byte[40]);
        foreach (var e in eigenvalues) { r.Write(BitConverter.GetBytes(e)); r.Write(BitConverter.GetBytes(1.0)); r.Write(BitConverter.GetBytes(0)); }
        return r.ToArray();
    }

    static byte[] YFile(params byte[][] cases)
    {
        var r = new MemoryStream();
        foreach (var i in new[] { 84, 9231, 0, -5, 1 }) r.Write(BitConverter.GetBytes(i));
        r.Write(new byte[83]); r.Write(Encoding.ASCII.GetBytes(".K_J".PadRight(171))); // odd lengths: records off 4-byte lines
        foreach (var c in cases) r.Write(c);
        return r.ToArray();
    }

    static byte[] Msh(params string[] joints)
    {
        var r = new MemoryStream();
        r.Write(new byte[] { 3, 0, 0, 0, 4, 0, 0, 0, 11 }); r.Write(Encoding.ASCII.GetBytes("model-name!"));
        for (var i = 0; i < joints.Length; i++)
        {
            foreach (var v in new[] { 93, 3, 4, 2, 1, i + 1 }) r.Write(BitConverter.GetBytes(v));
            r.WriteByte((byte)joints[i].Length); r.Write(Encoding.ASCII.GetBytes(joints[i]));
            r.Write(BitConverter.GetBytes(i + 1)); r.Write(new byte[i % 2 == 0 ? 241 : 243]);
        }
        var packed = new MemoryStream();
        using (var z = new DeflateStream(packed, CompressionLevel.Optimal, leaveOpen: true)) z.Write(r.ToArray());
        return packed.ToArray();
    }

    static byte[] Steps(int joints, params double[][] steps)
    {
        var r = new MemoryStream();
        foreach (var s in steps) for (var j = 0; j < joints; j++) for (var k = 0; k < 6; k++) r.Write(BitConverter.GetBytes(s[j * 6 + k]));
        return r.ToArray();
    }

    static string Run(string name, string yss, byte[] y, byte[] msh, string? log, params (string File, byte[] Data)[] files)
    {
        var dir = Path.Combine(Path.GetTempPath(), "cpm-solver-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, name + ".Y$$"), yss, Encoding.Latin1);
        File.WriteAllBytes(Path.Combine(dir, name + ".Y"), y);
        File.WriteAllBytes(Path.Combine(dir, name + ".msh"), msh);
        if (log is not null) File.WriteAllText(Path.Combine(dir, name + ".LOG"), log, Encoding.Latin1);
        foreach (var (f, d) in files) File.WriteAllBytes(Path.Combine(dir, name + f), d);
        return Path.Combine(dir, name + ".EDB");
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("solver files: displacements and reactions of every case and modal step come back by joint name, in the engine's units", () =>
        {
            var joints = new[] { "1", "2", "~3" };
            double[] Dead() => [0, 0, 0, 0, 0, 0, -1.5, 2.25, -3e-5, 4, 5, 6, 0.1, 0.2, 0.3, 0.4, 0.5, 0.6];
            double[] Mode(int m) => Enumerable.Range(0, 18).Select(i => m * 100 + i + 0.125).ToArray();
            var displ = Steps(3, Dead(), Mode(1), Mode(2));
            var react = Steps(3, Enumerable.Range(0, 18).Select(i => i < 6 ? 1000.0 + i : 0).ToArray(), Mode(7), Mode(8));
            const int step = 3 * 48;
            var y = YFile(
                CaseRecord("DEAD", "P-DELTA", 1, 501, (".Y00", [(0, step)]), (".Y03", [(0, step)])),
                CaseRecord("MODAL", 2, 503, (".Y00", [(step, 2 * step), (2 * step, 3 * step)]), (".Y03", [(step, 2 * step), (2 * step, 3 * step)])),
                ModeRecords(12, 581.061462343913, 1070.4453767564562));
            var model = Run("m", Index(("Displ", ".Y00", displ.Length), ("React", ".Y03", react.Length)), y, Msh(joints),
                " UNITS (FORCE, LENGTH, TEMPERATURE, TIME)  = N, mm, C, sec\r\n", (".Y00", displ), (".Y03", react));
            Check(SolverResults.Takes(model), "the run's files are seen beside the model");
            var run = SolverResults.Open(model);
            Check(run.Joints.SequenceEqual(joints), "joint names in the engine's order: " + string.Join(",", run.Joints));
            Check(run.Cases.Select(c => c.Name).SequenceEqual(["DEAD", "MODAL"]), "cases: " + string.Join(",", run.Cases.Select(c => c.Name)));
            Check(run.Cases[0].Second == "P-DELTA", "the case DEAD starts from is kept apart from its name");
            Check(run.Cases[1].Kind == 503 && run.Cases[1].Number == 2, "the modal case's kind and number");
            Check(run.ForceUnit == "N" && run.LengthUnit == "mm", "units from the log");
            var d = run.JointResults("Displ", "Dead");
            Check(d.Count == 3 && d[1].Joint == "2" && d[1].V1 == -1.5 && d[1].V3 == -3e-5 && d[1].V6 == 6, "DEAD joint 2 displacement, every digit");
            var m = run.JointResults("Displ", "MODAL");
            Check(m.Count == 6 && m[3].Step == 2 && m[3].Joint == "1" && m[3].V1 == 200.125, "the second mode's first joint");
            var modes = run.Modes("MODAL");
            Check(modes.Count == 2 && modes[0].Period == 2 * Math.PI / Math.Sqrt(581.061462343913), "the first period from its eigenvalue");
            Check(Math.Abs(modes[1].Period - 0.192043) < 1e-6 && modes[1].Frequency == 1 / modes[1].Period, "the second mode as the program's Modal Periods give it");
            var r = run.JointResults("React", "DEAD");
            Check(r[0].V1 == 1000 && r[0].V6 == 1005 && r[2].V1 == 0, "reactions");
            // A shape the table rounds to 0.001 gets its digits back; one of another run, or a joint the run does not know, leaves the table as it is.
            var table = new Dictionary<string, double[]> { ["A"] = [0, 0, 0], ["B"] = [-0.002, 0.002, 0] };
            string? Name(string k) => k == "A" ? "1" : "2";
            var full = SolverModeShape.Of(model, "DEAD", 1, table, Name);
            Check(full is not null && Math.Abs(full["B"][1] / full["B"][0] + 1.5) < 1e-12, "the shape's own digits");
            Check(SolverModeShape.Of(model, "DEAD", 1, new Dictionary<string, double[]> { ["A"] = [0, 0, 0], ["B"] = [-0.002, -0.005, 0] }, Name) is null && SolverModeShape.Of(model, "DEAD", 1, table, _ => "9") is null
                && SolverModeShape.Of(Path.Combine(Path.GetTempPath(), "gone.EDB"), "DEAD", 1, table, Name) is null, "another run's digits are taken");
        });

        yield return ("solver files: an unknown database version, a short step or a missing joint is refused, never half read", () =>
        {
            static bool Refused(Action a) { try { a(); return false; } catch (InvalidDataException) { return true; } }
            Check(Refused(() => SolverResults.ReadFamilies(" SAPFire results-database version:           85\r\n", out _)), "version 85 is refused");
            var displ = Steps(2, new double[12]);
            var y = YFile(CaseRecord("DEAD", 1, 501, (".Y00", [(0, 2 * 48)])));
            var model = Run("m", Index(("Displ", ".Y00", displ.Length)), y, Msh("1", "2", "3"), null, (".Y00", displ));
            var run = SolverResults.Open(model);
            Check(Refused(() => run.JointResults("Displ", "DEAD")), "a step of 2 joints in a 3-joint model is refused");
            Check(Refused(() => run.JointResults("React", "DEAD")), "a family the run does not have is refused");
            Check(Refused(() => run.JointResults("Displ", "LIVE")), "a case the run does not have is refused");
            var gap = new MemoryStream();
            foreach (var v in new[] { 93, 3, 4, 2, 1, 1 }) gap.Write(BitConverter.GetBytes(v)); gap.WriteByte(1); gap.WriteByte((byte)'1');
            foreach (var v in new[] { 93, 3, 4, 2, 1, 3 }) gap.Write(BitConverter.GetBytes(v)); gap.WriteByte(1); gap.WriteByte((byte)'3');
            Check(Refused(() => SolverResults.ReadJointsUnpacked(gap.ToArray())), "joint 3 after joint 1 is refused");
        });

        yield return ("solver files in the run: a load case of a kind proven against the program comes from the files, in the program's rows, units and bits", () =>
        {
            var joints = new[] { "1", "~2" };
            double[] Dead() => [1.5, -2.25, 30, 0.001, 0, -0.002, 0, 0, 10000.000000000002, 0, 0, 0];
            double[] Live() => [3, 4.5, -6, 0.004, 0.005, 0, 7, 8, 9, 0, 0, 0];
            double[] Mode(int m) => Enumerable.Range(0, 12).Select(i => m * 10 + i + 0.5).ToArray();
            var displ = Steps(2, Dead(), Live(), Mode(1), Mode(2));
            var react = Steps(2, Dead(), Live(), Mode(3), Mode(4));
            const int step = 2 * 48;
            var y = YFile(
                CaseRecord("DEAD", 1, 501, (".Y00", [(0, step)]), (".Y03", [(0, step)])),
                CaseRecord("LIVE", 2, 501, (".Y00", [(step, 2 * step)]), (".Y03", [(step, 2 * step)])),
                CaseRecord("MODAL", 3, 503, (".Y00", [(2 * step, 3 * step), (3 * step, 4 * step)]), (".Y03", [(2 * step, 3 * step), (3 * step, 4 * step)])));
            var model = Run("m", Index(("Displ", ".Y00", displ.Length), ("React", ".Y03", react.Length)), y, Msh(joints),
                " UNITS (FORCE, LENGTH, TEMPERATURE, TIME)  = N, mm, C, sec\r\n", (".Y00", displ), (".Y03", react));
            var files = NumericFromFiles.For(SolverResults.Open(model));
            // The program's own factors to kN and m, as its numbers on Ahmed's PC show them (a kN is not exactly 0.001 N there).
            const double kN = 0.0009999999999999998, kNm = 9.999999999999997E-07;
            NumericResults.Read Api(string lc, string[] fields, (string Joint, string Type, double Num, double[] V)[] rows, double f1, double f2)
            {
                var r = new NumericResults.Read { Rows = rows.Length };
                r.Texts.Add(("Obj", rows.Select(x => x.Joint.StartsWith('~') ? "" : x.Joint).ToArray()));
                r.Texts.Add(("Elm", rows.Select(x => x.Joint).ToArray()));
                r.Texts.Add(("LoadCase", rows.Select(_ => lc).ToArray()));
                r.Texts.Add(("StepType", rows.Select(x => x.Type).ToArray()));
                r.Numbers.Add(("StepNum", rows.Select(x => x.Num).ToArray()));
                for (var k = 0; k < 6; k++) r.Numbers.Add((fields[k], rows.Select(x => x.V[k] * (k < 3 ? f1 : f2)).ToArray()));
                return r;
            }
            string[] reactFields = ["F1", "F2", "F3", "M1", "M2", "M3"], displFields = ["U1", "U2", "U3", "R1", "R2", "R3"];
            (string, string, double, double[])[] Single(double[] v) => [("1", "Single Value", 0, v[..6]), ("~2", "Single Value", 0, v[6..])];
            Check(!files.TryRead("JointReact", "Dead", out _, out var why) && why.Contains("not proven"), "nothing from the files before the program has given a load case: " + why);
            Check(files.Prove("JointReact", "Dead", Api("Dead", reactFields, Single(Dead()), kN, kNm)) is null, "DEAD's reactions match the program bit for bit through its kN factor");
            Check(files.TryRead("JointReact", "Live", out var live, out why) && why.Length == 0, "LIVE comes from the files: " + why);
            var want = Api("Live", reactFields, Single(Live()), kN, kNm);
            Check(live.Rows == 2 && live.Texts.Select(t => t.Name).SequenceEqual(["Obj", "Elm", "LoadCase", "StepType"]) && live.Texts[0].Values.SequenceEqual(["1", ""]) && live.Texts[2].Values.All(v => v == "Live"), "the program's fields and names, a mesh joint without an object");
            for (var k = 0; k < 7; k++) Check(live.Numbers[k].Name == want.Numbers[k].Name && live.Numbers[k].Values.SequenceEqual(want.Numbers[k].Values), "every number the same bits: " + want.Numbers[k].Name);
            Check(live.Numbers[1].Values[1] == 7 * kN && live.Numbers[1].Values[1] != 7 * 1e-3, "the program's factor, not 0.001");
            Check(!files.TryRead("JointReact", "MODAL", out _, out why) && why.Contains("modal"), "a modal case waits for a modal case proven: " + why);
            (string, string, double, double[])[] Modes(int a, int b) => [("1", "Mode", 1, Mode(a)[..6]), ("1", "Mode", 2, Mode(b)[..6]), ("~2", "Mode", 1, Mode(a)[6..]), ("~2", "Mode", 2, Mode(b)[6..])];
            Check(files.Prove("JointReact", "Modal", Api("Modal", reactFields, Modes(3, 4), kN, kNm)) is null, "the modes in the program's order");
            // Displacements: DEAD's moments-like numbers (rotations) are known, so is the length factor.
            Check(files.Prove("JointDispl", "Dead", Api("Dead", displFields, Single(Dead()), 1e-3, 1)) is null, "DEAD's displacements: mm to m, rotations as they are");
            Check(files.TryRead("JointDispl", "Live", out var ld, out _) && ld.Numbers[1].Values[0] == 3 * 1e-3 && ld.Numbers[4].Values[0] == 0.004, "LIVE displacements in m");
            Check(files.Lines().Any(l => l.StartsWith("JointReact: 1 load cases taken from the analysis files", StringComparison.Ordinal)), "the check says what came from the files: " + string.Join(" | ", files.Lines()));
        });

        yield return ("solver files in the run: a quantity not proven yet, or a load case that differs, is read by the program", () =>
        {
            var joints = new[] { "1" };
            var react = Steps(1, [2000, 0, 5000, 0, 0, 0], [1000, 0, 2000, 3e6, 0, 0], [7, 7, 7, 7, 7, 7]);
            var y = YFile(
                CaseRecord("DEAD", 1, 501, (".Y03", [(0, 48)])), CaseRecord("LIVE", 2, 501, (".Y03", [(48, 96)])), CaseRecord("WIND", 3, 501, (".Y03", [(96, 144)])));
            var model = Run("m", Index(("React", ".Y03", react.Length)), y, Msh(joints), null, (".Y03", react));
            var files = NumericFromFiles.For(SolverResults.Open(model));
            NumericResults.Read Api(string lc, double[] v)
            {
                var r = new NumericResults.Read { Rows = 1 };
                r.Texts.Add(("Obj", ["1"])); r.Texts.Add(("Elm", ["1"])); r.Texts.Add(("LoadCase", [lc])); r.Texts.Add(("StepType", ["Single Value"]));
                r.Numbers.Add(("StepNum", [0]));
                foreach (var (n, i) in new[] { "F1", "F2", "F3", "M1", "M2", "M3" }.Select((n, i) => (n, i))) r.Numbers.Add((n, [v[i]]));
                return r;
            }
            Check(files.Prove("JointReact", "Dead", Api("Dead", [2, 0, 5, 0, 0, 0])) is null, "DEAD proves the forces; its moments are all zero");
            Check(!files.TryRead("JointReact", "Live", out _, out var why) && why.Contains("M1"), "LIVE has a moment whose factor is not known yet: " + why);
            Check(files.Prove("JointReact", "Live", Api("Live", [1, 0, 2, 3, 0, 0])) is null, "LIVE read by the program proves the moments");
            Check(files.TryRead("JointReact", "Wind", out var w, out _) && w.Numbers[4].Values[0] == 7 * 1e-6, "WIND from the files now");
            var other = NumericFromFiles.For(SolverResults.Open(model));
            var said = other.Prove("JointReact", "Dead", Api("Dead", [2, 0, 5.000001, 0, 0, 0]));
            Check(said is not null && !other.TryRead("JointReact", "Live", out _, out why) && why.Contains("differed"), "a load case that differs stops the files for that call: " + said + " / " + why);
            Check(other.Lines().Single().Contains("read by the program from then on"), "and the results check says so");
            Check(files.Prove("JointReact", "Combo1", Api("Combo1", [1, 1, 1, 1, 1, 1])) is null && files.TryRead("JointReact", "Wind", out _, out _), "a combination is not in the files: nothing is proven or stopped by it");
        });
    }
}
