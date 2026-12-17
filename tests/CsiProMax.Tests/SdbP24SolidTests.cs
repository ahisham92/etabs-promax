using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>Switch Faces for every pair of faces as SAP2000 26.3 saved it (pc-captures/sap-forms/P24, 2026-12-17): P24a is
/// P19b with the cubes CPM-F12 .. CPM-F56, P24b the same after Assign > Solid > Switch Faces of faces a and b on CPM-Fab,
/// the form's defaults. SdbEdits.SetSolidJoints with SapOtherObjects.SwitchedCorners must give P24b's solids byte for
/// byte. CPM_SAP_P24 = the P24 folder.</summary>
static class SdbP24SolidTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P24") is not { Length: > 0 } p24 || !File.Exists(Path.Combine(p24, "P24b", "P24b.sdb"))) yield break;
        yield return ("sdb solids: the 15 face switches of P24a are P24b's solids byte for byte (CPM_SAP_P24)", () => Switches(p24));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void Switches(string p24)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p24, "P24a", "P24a.sdb")));
        var e = new SdbEdits(m);
        var points = m.Section(1).Field("Points")!.Items!;
        foreach (var s in m.Section(1).Field("Solids")!.Items!.ToList())
        {
            var name = s.Field("Name")?.Text ?? s.Items![0].Text;
            if (!name.StartsWith("CPM-F", StringComparison.Ordinal)) continue;
            var (a, b) = (name[5] - '0', name[6] - '0');
            var old = s.Field("Joints")!.Items!.Select(j => points[(int)j.Number - 1].Items![0].Text).ToArray();
            e.SetSolidJoints(name, SapOtherObjects.SwitchedCorners[(a, b)].Select(k => old[k - 1]).ToList());
        }
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(1).Field("Solids")!;
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p24, "P24b", "P24b.sdb"))).Section(1).Field("Solids")!;
        for (var i = 0; i < sap.Items!.Count; i++)
            if (!Bytes(mine.Items![i]).AsSpan().SequenceEqual(Bytes(sap.Items[i]))) throw new Exception($"solid {i + 1} differs from P24b's");
    }
}
