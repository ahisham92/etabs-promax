using CsiProMax.ProgramFiles;

/// <summary>A link object given another link property, as SAP2000 26.3 saved it in P20a (pc-captures/sap-forms/P20,
/// 2026-12-16): P19a with LinkObj.SetProperty CPM-L1 CPM-SLLIN -> CPM-SLRUB. SdbEdits.SetLinkProperty on P19a must give
/// P20a byte for byte (window state, save log and the per-frame open-and-save flag aside), and SdbModel must read the new property back.
/// CPM_SAP_P19 = the P19 folder, CPM_SAP_P20 = the P20 folder.</summary>
static class SdbP20aLinkChangeTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_P19") is { Length: > 0 } p19 && File.Exists(Path.Combine(p19, "P19a", "P19a.sdb"))
            && Environment.GetEnvironmentVariable("CPM_SAP_P20") is { Length: > 0 } p20 && File.Exists(Path.Combine(p20, "P20a", "P20a.sdb")))
        {
            if (Environment.GetEnvironmentVariable("CPM_SAP_P20_DUMP") is { Length: > 0 })
                yield return ("sdb link change: dump P19a vs P20a", () => Dump(p19, p20));
            yield return ("sdb link change: CPM-L1's property CPM-SLLIN -> CPM-SLRUB is P20a byte for byte and reads back (CPM_SAP_P19, CPM_SAP_P20)", () => Change(p19, p20));
        }
    }

    static void Dump(string p19, string p20)
    {
        var a = ProgramModel.Open(ProgramFile.Read(Path.Combine(p19, "P19a", "P19a.sdb")));
        var b = ProgramModel.Open(ProgramFile.Read(Path.Combine(p20, "P20a", "P20a.sdb")));
        foreach (var d in ProgramFileDiff.Of(a, b).Where(d => !(d.Path.StartsWith("/Frames/") && d.Path.EndsWith("/33/0") || d.Path.StartsWith("/Windows/") || d.Path.StartsWith("/SaveLog"))).Take(60)) Console.WriteLine($"  {d.Path}: {d.Ours} | {d.Theirs}");
    }

    static void Change(string p19, string p20)
    {
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(p19, "P19a", "P19a.sdb")));
        new SdbEdits(m).SetLinkProperty("CPM-L1", "CPM-SLRUB");
        var mine = ProgramModel.Open(ProgramFile.Read(m.Write()));
        var sap = ProgramModel.Open(ProgramFile.Read(Path.Combine(p20, "P20a", "P20a.sdb")));
        // The per-frame flag (frame field 33) is SAP2000's open-and-save state, not the change's (P18a, see DeleteLoadCase):
        // P19a has it at 1 on 1936 frames, P20a at 0 as the base pile model; the writer leaves it as the file has it.
        var others = ProgramFileDiff.Of(mine, sap).Where(d => !d.Path.StartsWith("/Windows/", StringComparison.Ordinal) && !d.Path.StartsWith("/SaveLog", StringComparison.Ordinal)
            && !(d.Path.StartsWith("/Frames/", StringComparison.Ordinal) && d.Path.EndsWith("/33/0", StringComparison.Ordinal))).ToList();
        if (others.Count > 0) throw new Exception($"{others.Count} difference(s): " + string.Join("; ", others.Take(5).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
        var t = SdbModel.S2k(sap.Section(1), "SAP2000", "26.3.0").Text;
        const string want = "Link=CPM-L1   LinkProp=CPM-SLRUB   LinkFDProp=None   PropMod=1";
        if (!t.Contains(want, StringComparison.Ordinal)) throw new Exception($"read back: no '{want}'");
        if (!SdbModel.S2k(mine.Section(1), "SAP2000", "26.3.0").Text.Contains(want, StringComparison.Ordinal)) throw new Exception("the writer's file does not read back CPM-SLRUB");
    }
}
