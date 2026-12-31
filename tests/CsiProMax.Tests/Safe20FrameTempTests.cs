using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>A temperature load on a frame in SAFE 20.1's own file: read, and written as SAFE 20.1 saved it (Ehab's
/// one-change save frame-temp.FDB of SAFE 20's RC-PN example, branch ehab/safe20-own-saves, 2026-12-14; he handed
/// temperature loads to us on issue 784). Needs CPM_SAFE20_OWN = the saves folder (not in the repository).</summary>
static class Safe20FrameTempTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe20 frame temperature: SAFE 20.1's frame keeps its temperature loads after its line loads", () =>
        {
            var line = File.ReadAllLines(Path.Combine(SourceText.Root(), "src/CsiProMax.Core/Seeds/layouts-safe.txt")).Single(l => l.StartsWith("Frame.19.16@14:", StringComparison.Ordinal));
            Check(line.Contains("L(o):Loads L(o):TemperatureLoads o:Wind", StringComparison.Ordinal), "SAFE 20.1's frame layout has no temperature load list");
        });

        // SAFE 22.7's files (written as 23.01) did not open for one night of work on 2026-12-31: ETABS's section 8 took the
        // floor vibration list's byte that SAFE's own story list still read. Both lines must end at the same byte.
        yield return ("safe records: the stories chosen for slab design end in SAFE's own line where section 8, taken from ETABS, goes on", () =>
        {
            string Line(string program, string start) => File.ReadAllLines(Path.Combine(SourceText.Root(), $"src/CsiProMax.Core/Seeds/layouts-{program}.txt")).Single(l => l.StartsWith(start, StringComparison.Ordinal)).Split("   #")[0].Trim();
            Check(!File.ReadAllLines(Path.Combine(SourceText.Root(), "src/CsiProMax.Core/Seeds/layouts-safe.txt")).Any(l => l.StartsWith("Section@8:", StringComparison.Ordinal)), "SAFE has its own section 8 now: check the two again");
            Check(Line("etabs", "Section@8:").Contains("o:SelectedStories V2121(L(o):FloorVibrationSets)", StringComparison.Ordinal), "section 8 no longer reads the floor vibration list from 21.21 on");
            Check(Line("safe", "SelectedStoryList@1:").EndsWith("d b*5", StringComparison.Ordinal), "SAFE's story list reads the floor vibration list's byte: " + Line("safe", "SelectedStoryList@1:"));
        });

        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        var theirs = Path.Combine(folder, "frame-temp.FDB");
        if (!File.Exists(start) || !File.Exists(theirs)) yield break;

        yield return ("safe20 frame temperature: SAFE 20.1's own frame-temp.FDB reads whole, with C1's 20 in Dead", () =>
        {
            var file = ProgramFile.Read(theirs);
            var failed = RecordCoverage.Check(file, RecordLayouts.Shipped(file.Program)).Where(r => !r.Same).ToList();
            Check(failed.Count == 0, string.Join("; ", failed.Select(r => $"section {r.Section}: {r.Stopped ?? "not the same"}")));
            var text = E2kWriter.Write(EdbModel.Read(file));
            Check(text.Contains("LINELOAD  \"C1\"  \"Story1\"  TYPE  \"TEMP\"  LC  \"Dead\"  T  20", StringComparison.Ordinal), "C1's temperature load is not read");
        });

        yield return ("safe20 frame temperature: 20 in Dead on C1 written into SAFE 20.1's RC-PN as SAFE 20.1 saved it", () =>
        {
            var text = E2kWriter.Write(EdbSave.Open(start)).Split('\n').ToList();
            var at = text.FindIndex(l => l.TrimEnd() == "$ FRAME OBJECT LOADS");
            if (at < 0) { at = text.FindIndex(l => l.TrimEnd() == "$ SHELL UNIFORM LOAD SETS"); text.Insert(at, "$ FRAME OBJECT LOADS"); }
            text.Insert(at + 1, "  LINELOAD  \"C1\"  \"Story1\"  TYPE  \"TEMP\"  LC  \"Dead\"  T  20");
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-frame-temp.FDB");
            try
            {
                var r = EdbSave.Save(start, E2kReader.Read(string.Join("\n", text)), output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                // SAFE's own save cleared the base's results and redrew its views (sections 1, 6, 8 to 11): the objects are what count.
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(theirs), new HashSet<int> { 1, 6, 8, 9, 10, 11 });
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
            }
            finally { File.Delete(output); }
        });
    }
}
