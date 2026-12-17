using CsiProMax.ProgramFiles;

/// <summary>P22a (pc-captures/sap-forms/P22, SAP2000 26.3, 2026-12-17): P01 with material CPM-C30 added (its seventh) and
/// the first foundation property CPM-FOOT3, Isolated Footing Lx 2, Ly 2, T 0.6, mesh 1, on CPM-C30 (Define > Foundation
/// Properties in the window). Taken off P22a and added again by SdbEdits.AddFoundationProperty, its record must be P22a's
/// byte for byte (its GUID set to SAP2000's): the footing's material is any of the model's, not only the second.
/// CPM_SAP_P22 = the P22 folder.</summary>
static class SdbP22FoundationTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P22") is not { Length: > 0 } p22 || !File.Exists(Path.Combine(p22, "P22a", "P22a.sdb"))) yield break;
        yield return ("sdb foundations: the first foundation property on the model's seventh material is P22a's record byte for byte (CPM_SAP_P22)", () => SeventhMaterial(p22));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void SeventhMaterial(string p22)
    {
        var file = ProgramFile.Read(Path.Combine(p22, "P22a", "P22a.sdb"));
        var sap = ProgramModel.Open(file).Section(1).Field("BridgeMisc")!.Field("FoundationProperties")!.Items![0];
        var m = ProgramModel.Open(file);
        var holder = m.Section(1).Field("BridgeMisc")!.Field("FoundationProperties")!;
        // As P01 had it before the footing: no list.
        holder.Items = null; holder.Columns = 0; holder.Rows = 0;
        new SdbEdits(m).AddFoundationProperty(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Name"] = "CPM-FOOT3", ["Type"] = "Isolated Footing", ["Material"] = "CPM-C30", ["Lx"] = "2", ["Ly"] = "2", ["T"] = "0.6", ["MeshSize"] = "1", ["SoilCover"] = "1",
            ["Layers"] = "2,1835.46,0.1;2,3670.92,0.1",
        });
        var mine = holder.Items![0];
        var (myGuid, sapGuid) = (mine.Field("Entity")!.Field("Guid")!.Text, sap.Field("Entity")!.Field("Guid")!.Text);
        var a = System.Text.Encoding.Latin1.GetString(Bytes(mine)).Replace(myGuid, sapGuid);
        var b = System.Text.Encoding.Latin1.GetString(Bytes(sap));
        if (a != b)
        {
            var at = Enumerable.Range(0, Math.Min(a.Length, b.Length)).FirstOrDefault(i => a[i] != b[i]);
            throw new Exception($"CPM-FOOT3: writer {a.Length} bytes, SAP2000 {b.Length}; first difference at {at}: '{a.Substring(Math.Max(0, at - 30), Math.Min(60, a.Length - Math.Max(0, at - 30)))}'");
        }
    }
}
