using CsiProMax.ProgramFiles;

/// <summary>The base elevation written into the .EDB (define_stories base_elevation; every-option test on 00-base and the
/// run copy, 2026-12-16: refused as a change with no step). E6 with Base lowered from 0 to -1000 must give ETABS 23.2's
/// own FS18 of 2026-12-16. Needs CPM_TONIGHT (pc-captures/tonight/results).</summary>
static class EdbBaseElevationTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_TONIGHT") is not { Length: > 0 } tonight) yield break;
        var e6 = Path.Combine(tonight, "E6", "E6.EDB");
        var e7 = Path.Combine(tonight, "E7", "E7.EDB");
        var fs18 = Path.Combine(tonight, "FINALSAVES", "FS18", "FS18.EDB");
        if (!File.Exists(e6) || !File.Exists(fs18) || !File.Exists(e7)) yield break;
        yield return ("edb edits: E6's base lowered to -1000 gives ETABS's FS18", () =>
        {
            var model = ProgramModel.Open(e6);
            new EdbEdits(model).SetBaseElevation(-1000);
            AnalysisResults.ModelChanged(model);
            var written = Path.Combine(Path.GetTempPath(), $"cpm-base-elevation-{Guid.NewGuid():N}.EDB");
            model.Write(written);
            model = ProgramModel.Open(written);
            File.Delete(written);
            // What a save of E6 changes whatever the edit: E7 (E6 with other edits) shows the story guides' first field
            // change the same way, and every save sets the project information's field 14.
            var left = ProgramFileDiff.Of(model, ProgramModel.Open(fs18), new HashSet<int> { 9, 10, 11 })
                .Where(d => !d.Path.EndsWith("/Selected") && !(d.Section == 1 && (d.Path.EndsWith("/ProjectInformation@6/14") || System.Text.RegularExpressions.Regex.IsMatch(d.Path, @"/Tower@3/8/\d+/Guide@2/2$"))))
                // The writer's own clearing of the analysis's wall design flags (AnalysisResults.ModelChanged, on every
                // change); ETABS kept E6's.
                .Where(d => !(d.Section == 8 && d.Path.Contains("/WallSection@3/3/")))
                // The walls' tributary areas, area and polar moment worked again: ETABS's sums are in another order, so they
                // differ in the 15th-17th digit only, as R35, R37 and R41's walls did (EdbSaveTests: 1e-14 for these fields).
                .Where(d => !(System.Text.RegularExpressions.Regex.IsMatch(d.Path, @"/Shell@30/(21/\d|22|23|26)$") && double.TryParse(d.Ours, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var o)
                    && double.TryParse(d.Theirs, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t)
                    && Math.Abs(o - t) <= 1e-14 * Math.Max(1, Math.Max(Math.Abs(o), Math.Abs(t)))))
                .ToList();
            if (Environment.GetEnvironmentVariable("CPM_DIFF_DUMP") is { Length: > 0 } dump) File.WriteAllLines(Path.Combine(dump, "FS18.diff.txt"), left.Select(d => $"{d.Section}{d.Path}: {d.Ours} | {d.Theirs}"));
            if (left.Count > 0) throw new Exception($"{left.Count} differences, first {string.Join("; ", left.Take(6).Select(d => $"{d.Section}{d.Path}: {d.Ours} | {d.Theirs}"))}");
        });
        yield return ("edb edits: a base raised to the story over it is refused by name", () =>
        {
            var model = ProgramModel.Open(e6);
            try { new EdbEdits(model).SetBaseElevation(3000); }
            catch (Exception x) when (x.Message.Contains("at or above story")) { return; }
            throw new Exception("not refused");
        });
    }
}
