using System.IO.Compression;
using System.Text;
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
    }
}
