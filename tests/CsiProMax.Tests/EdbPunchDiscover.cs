using CsiProMax.ProgramFiles;

/// <summary>Where ETABS 23.2 keeps a point's punching shear overwrites, learnt from the Ultimate save U1 (a copy of F1 with
/// overwrites set through the table, pc-captures/tonight/results, 2026-12-14). Runs only where both saves are on disk;
/// it pins the field map that EdbSave.Punching.cs documents, so the writer can be built on it.</summary>
static class EdbPunchDiscover
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        const string r = "/mnt/project-files/pc-captures/tonight/results/";
        if (!File.Exists(r + "U1/U1.EDB") || !File.Exists(r + "F1/F1.EDB")) yield break;
        yield return ("ETABS 23.2 punching overwrites: U1's fields against F1", () =>
        {
            var f1 = ProgramFileDiff.Dump(ProgramModel.Open(r + "F1/F1.EDB"), 4).ToList();
            var u1 = ProgramFileDiff.Dump(ProgramModel.Open(r + "U1/U1.EDB"), 4).ToList();
            string At(List<string> lines, string path) => lines.First(l => l.StartsWith(path + ": ", StringComparison.Ordinal))[(path.Length + 2)..];
            const string p = "/Joint@8/51/PunchResults@2/34/PunchResult@3/";
            // Location (field 270): Auto 0, Edge 1 is 2, Corner 2 is 7 (point 1 and point 2 of U1.e2k).
            Check(At(f1, "/0/0" + p + "270") == "0" && At(u1, "/0/0" + p + "270") == "2", "Edge 1 at field 270");
            Check(At(u1, "/0/2" + p + "270") == "7", "Corner 2 at field 270");
            // Reinforcement (PunchOpenings field 11): Stud Rails 2 (point 3), Rebar Ties 1 (point 4); fy and diameter are
            // PunchOpenings 19 and 20, the spacing PunchResults 42, already at their defaults 345, 10 and 75 in F1.
            Check(At(u1, "/0/4" + p + "279/PunchOpenings@1/11") == "2" && At(u1, "/0/6" + p + "279/PunchOpenings@1/11") == "1", "reinforcement type at PunchOpenings 11");
            Check(At(f1, "/0/4" + p + "279/PunchOpenings@1/19") == "345" && At(f1, "/0/4" + p + "279/PunchOpenings@1/20") == "10" && At(f1, "/0/4/Joint@8/51/PunchResults@2/42") == "75", "rebar defaults");
            // Effective depth User 180 (point 6): PunchPerimeter byte 15 turns 1, bytes 16..23 hold the depth (250 -> 180).
            var pp = "/0/10" + p + "278/PunchPerimeter@1/";
            Check(At(f1, pp + "15") == "0" && At(u1, pp + "15") == "1", "user depth flag at PunchPerimeter 15");
            double Depth(List<string> lines) => BitConverter.ToDouble(Enumerable.Range(16, 8).Select(i => byte.Parse(At(lines, pp + i))).ToArray());
            Check(Depth(f1) == 250 && Depth(u1) == 180, $"depth at PunchPerimeter 16..23: {Depth(f1)} -> {Depth(u1)}");
        });
    }
}
