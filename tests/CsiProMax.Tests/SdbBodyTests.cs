using CsiProMax.CsiTables;
using CsiProMax.ProgramFiles;

/// <summary>A body constraint written into a SAP2000 .SDB as SAP2000 26.3 saved CPM-BODY in its P1 save of 2026-12-14
/// (pc-captures/tonight/results/P1: Define > Joint Constraints, Body, GLOBAL, UX UY RZ, on the pile model P01).
/// CPM_SAP_P01 = the pile base P01.sdb.</summary>
static class SdbBodyTests
{
    /// <summary>P1's CPM-BODY record, every byte as SAP2000 wrote it.</summary>
    const string P1Body = "010F434F4E53545241494E544152524159020000000843504D2D424F4459010000000000000001060000000100000001000000000000000000000000000000010000000100000000000000000000000001000000000000000000000000000000000000000000000000000000000000000000000000000000000000";

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SDB body constraint: CPM-BODY as the writer makes it is P1's record byte for byte, and reads back as its row (CPM_SAP_P01)", () =>
        {
            var p01 = Environment.GetEnvironmentVariable("CPM_SAP_P01");
            if (string.IsNullOrEmpty(p01) || !File.Exists(p01)) return;
            var m = ProgramModel.Open(ProgramFile.Read(p01));
            new SdbEdits(m).AddBody("CPM-BODY", [true, true, false, false, false, true]);
            var record = m.Section(1).Field("Constraints")!.Items!.Last(c => c.Field("Name")?.Text == "CPM-BODY");
            using var s = new MemoryStream();
            RecordReader.Write(record, s);
            Check(Convert.ToHexString(s.ToArray()) == P1Body, "not P1's record: " + Convert.ToHexString(s.ToArray()));
            var rows = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(m.Write())).Text)["CONSTRAINT DEFINITIONS - BODY"];
            Check(rows.Count == 1 && rows[0]["Name"] == "CPM-BODY" && rows[0]["UX"] == "Yes" && rows[0]["UY"] == "Yes" && rows[0]["UZ"] == "No"
                && rows[0]["RX"] == "No" && rows[0]["RY"] == "No" && rows[0]["RZ"] == "Yes", "the row read back: " + string.Join("; ", rows.Select(r => string.Join(" ", r))));
        });
    }

    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
}
