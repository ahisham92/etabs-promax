using CsiProMax.ProgramFiles;

/// <summary>Assign > Solid > Switch Faces as SAP2000 26.3 saved it (pc-captures/sap-forms/P22, 2026-12-17): P22b is P19b with a
/// surface spring on face 1 of solid CPM-S1 (a 1 m cube), P22c the same with faces 1 and 3 switched. The files with the
/// spring are not read yet (its record is not learnt), so the test compares raw bytes: P19b with the faces switched by
/// SdbEdits.SwitchSolidFaces must be P22c's solid record byte for byte, all but the one byte the spring sets (offset 552
/// from the name, 1 on P19b, 0 on P22b and P22c). CPM_SAP_P22 = the P22 folder, CPM_SAP_P19 the P19 folder.</summary>
static class SdbP22SolidTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P22") is not { Length: > 0 } p22 || !File.Exists(Path.Combine(p22, "P22c", "P22c.sdb"))) yield break;
        if (Environment.GetEnvironmentVariable("CPM_SAP_P19") is not { Length: > 0 } p19 || !File.Exists(Path.Combine(p19, "P19b", "P19b.sdb"))) yield break;
        yield return ("sdb solids: faces 1 and 3 of CPM-S1 switched on P19b are P22c's solid record byte for byte (CPM_SAP_P22, CPM_SAP_P19)", () => Switched(p19, p22));
    }

    static byte[] Record(byte[] d, int length)
    {
        var name = System.Text.Encoding.ASCII.GetBytes("CPM-S1");
        for (var i = 1; i + name.Length < d.Length; i++)
            if (d[i - 1] == 6 && d.AsSpan(i, name.Length).SequenceEqual(name)) return d.AsSpan(i, length).ToArray();
        throw new Exception("no solid CPM-S1");
    }

    static void Switched(string p19, string p22)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p19, "P19b", "P19b.sdb")));
        new SdbEdits(m).SwitchSolidFaces("CPM-S1", 1, 3);
        const int length = 2626;
        var mine = Record(ProgramFile.Read(m.Write()).Data, length);
        var sap = Record(ProgramFile.Read(Path.Combine(p22, "P22c", "P22c.sdb")).Data, length);
        mine[552] = sap[552];
        var diff = Enumerable.Range(0, length).Where(i => mine[i] != sap[i]).Take(8).ToList();
        if (diff.Count > 0) throw new Exception("CPM-S1 differs from P22c's at " + string.Join(",", diff));
    }
}
