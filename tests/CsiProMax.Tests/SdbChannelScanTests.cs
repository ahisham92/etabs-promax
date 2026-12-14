using CsiProMax.CsiTables;
using CsiProMax.ProgramFiles;



/// <summary>A channel's "Include Shear Center Offset in Analysis" (IncludeSCAn) set alone: the section record's field 76,
/// 1 ticked, 0 not (P5, pc-captures/sap-forms 2026-12-14: CPM-C4, unticked by the form, differs from CPM-C2 of the same
/// sizes in that byte and its colour only).</summary>
static class SdbChannelScanTests
{
    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SDB channel: Include Shear Center Offset unticked changes field 76 alone and reads back No (P5 CPM-C4; CPM_SAP_P01)", () =>
        {
            var p01 = Environment.GetEnvironmentVariable("CPM_SAP_P01");
            if (string.IsNullOrEmpty(p01) || !File.Exists(p01)) return;
            var m = ProgramModel.Open(ProgramFile.Read(p01));
            var rows = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(p01)).Text)["FRAME SECTION PROPERTIES 01 - GENERAL"];
            var steel = rows.FirstOrDefault(r => r.GetValueOrDefault("Shape") == "I/Wide Flange" && r.GetValueOrDefault("FromFile") != "Yes");
            if (steel is null) return;
            new SdbEdits(m).AddShapedSection("CPM-CHSC", steel["SectionName"], 2, new Dictionary<string, double> { ["T3"] = 0.3, ["T2"] = 0.09, ["Tf"] = 0.012, ["Tw"] = 0.007 });
            var m2 = ProgramModel.Open(ProgramFile.Read(m.Write()));
            var before = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(m.Write())).Text)["FRAME SECTION PROPERTIES 01 - GENERAL"];
            var row = before.FindIndex(r => r["SectionName"] == "CPM-CHSC");
            Check(row >= 0 && before[row]["IncludeSCAn"] == "Yes", "the new channel is not ticked: " + (row < 0 ? "none" : before[row]["IncludeSCAn"]));
            Bytes(m2, out var was);
            new SdbEdits(m2).SetField("FRAME SECTION PROPERTIES 01 - GENERAL", row, "IncludeSCAn", "No");
            Bytes(m2, out var now);
            var diff = Enumerable.Range(0, Math.Min(was.Length, now.Length)).Where(i => was[i] != now[i]).ToList();
            Check(was.Length == now.Length && diff.Count == 1 && now[diff[0]] == 0 && was[diff[0]] == 1, $"bytes changed: {string.Join(",", diff)}");
            var back = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(m2.Write())).Text)["FRAME SECTION PROPERTIES 01 - GENERAL"].First(r => r["SectionName"] == "CPM-CHSC");
            Check(back["IncludeSCAn"] == "No", "read back " + back["IncludeSCAn"]);
        });
    }

    static void Bytes(ProgramModel m, out byte[] b)
    {
        var s = m.Section(1).Field("FrameSections")!.Items!.First(x => x.Field("Name")?.Text == "CPM-CHSC");
        using var o = new MemoryStream();
        RecordReader.Write(s, o);
        b = o.ToArray();
    }

    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
}
