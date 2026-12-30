using CsiProMax.ProgramFiles;

/// <summary>Deletes as SAP2000 26.3 saved them in P15g from P15f (pc-captures/sap-forms/P15, 2026-12-15): function CPM-PSDU
/// with its points, rebar size CPM17, and frame 214 taken out of group CPM-SCG, tendon section CPM-TS. SdbEdits on P15f must give P15g's
/// Functions, TimeVaryings, RebarSizes and Groups lists byte for byte and the loads of the RS cases of CPM-RSW1, whose function place SAP2000 lowers. CPM_SAP_P15 = the P15 folder.</summary>
static class SdbP15gDeleteTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P15") is { Length: > 0 } p15 && File.Exists(Path.Combine(p15, "P15g", "P15g.sdb")))
            yield return ("sdb deletes: a function, a rebar size and a frame out of a group are P15g's lists byte for byte (CPM_SAP_P15)", () => Deletes(p15));
    }

    static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }

    static void Deletes(string p15)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15f", "P15f.sdb")));
        var e = new SdbEdits(m);
        // CPM-RSW1, after CPM-PSDU, is used by two RS cases, whose function place SAP2000 lowers (8 to 7; where, P16a).
        try { e.DeleteFunction("CPM-RSW1", n => n == "CPM-RSW1"); throw new Exception("deleting a function a case uses was not refused"); }
        catch (InvalidDataException x) when (x.Message.Contains("uses")) { }
        e.DeleteFunction("CPM-PSDU", n => n == "CPM-RSW1");
        e.DeleteRebarSize("CPM17");
        e.RemoveFromGroup("CPM-SCG", "frame", "214");
        e.DeleteTendonSection("CPM-TS");
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p15, "P15g", "P15g.sdb")));
        // The places of the cable and tendon sections, wherever the layout has them (2026-12-30).
        static Value Tendons(ProgramModel x) => new() { Kind = RecordLayouts.Kind.Group, Items = SdbEdits.PlacesAfter(x.Section(1), "LinkProperties") };
        foreach (var list in new[] { "Functions", "TimeVaryings", "RebarSizes", "Groups", "TendonSections" })
        {
            var a = Bytes(list == "TendonSections" ? Tendons(mine) : mine.Section(1).Field(list)!);
            var b = Bytes(list == "TendonSections" ? Tendons(sap) : sap.Section(1).Field(list)!);
            var diff = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).Take(8).ToList();
            if (!a.AsSpan().SequenceEqual(b)) throw new Exception($"{list}: writer {a.Length} bytes, SAP2000 {b.Length}; first differences at {string.Join(",", diff)}");
        }
        foreach (var name in new[] { "CPM-RSU2", "CPM-RSA" })
        {
            Value Loads(ProgramModel x) => x.Section(1).Field("LoadCases")!.Items!.First(c => c.Field("Name")?.Text == name).Field("Loads")!;
            if (!Bytes(Loads(mine)).AsSpan().SequenceEqual(Bytes(Loads(sap)))) throw new Exception($"{name}'s loads are not P15g's");
        }
    }
}
