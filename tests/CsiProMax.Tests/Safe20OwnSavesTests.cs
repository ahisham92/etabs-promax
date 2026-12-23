using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>The Engine's changes written into SAFE 20.1's own file must give the records SAFE 20.1 saved for the same
/// change (Ehab's one-change saves of SAFE 20's RC-PN example, branch ehab/safe20-own-saves, safe/saves/safe20/,
/// 2026-12-14; he handed line springs, temperature loads and groups to us on issue 784). Needs CPM_SAFE20_OWN = that
/// folder (the saves are not in the repository).</summary>
static class Safe20OwnSavesTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe20 own saves: a line spring is a SAFE 20.1 step, written only from its stiffnesses", () =>
        {
            Check(EdbSave.Safe20Writes("add line spring CPM-LS1"), "line springs are not a SAFE 20.1 step");
            Check(!EdbSave.SafeWrites("add line spring CPM-LS1"), "line springs were taken as proven on SAFE 23's files");
        });

        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        if (!File.Exists(start)) yield break;

        // The base with model text lines added under a heading, as the Engine gives them.
        StructuralModel With(string heading, params string[] lines)
        {
            var text = E2kWriter.Write(EdbSave.Open(start)).Split('\n').ToList();
            var at = text.FindIndex(l => l.TrimEnd() == "$ " + heading);
            if (at < 0) { at = text.FindIndex(l => l.TrimEnd() == "$ LOAD PATTERNS"); text.Insert(at, "$ " + heading); }
            text.InsertRange(at + 1, lines.Select(l => "  " + l));
            return E2kReader.Read(string.Join("\n", text));
        }

        static List<string> Dump(string file, int section, string under) =>
            ProgramFileDiff.Dump(ProgramModel.Open(file), section, under).Where(l => !l.Contains("/Guid:")).ToList();

        yield return ("safe20 own saves: a line spring (U3 5710) written into SAFE 20.1's RC-PN as SAFE 20.1 saved CPM-LS1", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-line-spring.FDB");
            try
            {
                var r = EdbSave.Save(start, With("LINE SPRING PROPERTIES", "LINESPRING \"CPM-LS1\" U3 5710"), output);
                Check(r.Written && r.Edits.Contains("add line spring CPM-LS1"), "not written: " + string.Join(" | ", r.Refused));
                var (ours, theirs) = (Dump(output, 2, "/Unknown8/"), Dump(Path.Combine(folder, "line-spring.FDB"), 2, "/Unknown8/"));
                Check(theirs.Count > 20, "SAFE 20.1's save holds no line spring");
                var differ = ours.Zip(theirs).Where(x => x.First != x.Second).Select(x => x.First + " / SAFE " + x.Second).ToList();
                Check(ours.Count == theirs.Count && differ.Count == 0, $"{ours.Count} / {theirs.Count} values; " + string.Join(" | ", differ.Take(6)));
            }
            finally { File.Delete(output); }
        });

<<<<<<< HEAD
        yield return ("safe20 own saves: a line spring with U1, U2 or R1 is refused by name (SAFE 20.1's save shows U3 only)", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-line-spring-u1.FDB");
            try
            {
                var r = EdbSave.Save(start, With("LINE SPRING PROPERTIES", "LINESPRING \"CPM-LS2\" U1 10 U3 5710"), output);
                Check(!r.Written && r.Refused.Any(x => x.Contains("CPM-LS2", StringComparison.Ordinal)), "U1 not refused: " + string.Join(" | ", r.Refused));
=======
        yield return ("safe20 own saves: a line spring with U1, U2, U3 and R1 written into SAFE 20.1's RC-PN as SAFE 20.1 saved CPM-LS2", () =>
        {
            if (!File.Exists(Path.Combine(folder, "line-spring2.FDB"))) return;
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-line-spring2.FDB");
            try
            {
                var r = EdbSave.Save(start, With("LINE SPRING PROPERTIES", "LINESPRING \"CPM-LS2\" U1 1001 U2 2002 U3 5710 R1 3003"), output);
                Check(r.Written && r.Edits.Contains("add line spring CPM-LS2"), "not written: " + string.Join(" | ", r.Refused));
                var (ours, theirs) = (Dump(output, 2, "/Unknown8/"), Dump(Path.Combine(folder, "line-spring2.FDB"), 2, "/Unknown8/"));
                Check(theirs.Any(l => l.EndsWith("/U1: 1001", StringComparison.Ordinal)) && theirs.Any(l => l.EndsWith("/R1: 3003", StringComparison.Ordinal)), "SAFE 20.1's CPM-LS2 does not read as U1 1001, R1 3003");
                var differ = ours.Zip(theirs).Where(x => x.First != x.Second).Select(x => x.First + " / SAFE " + x.Second).ToList();
                Check(ours.Count == theirs.Count && differ.Count == 0, $"{ours.Count} / {theirs.Count} values; " + string.Join(" | ", differ.Take(6)));
                var text = E2kWriter.Write(EdbModel.Read(ProgramFile.Read(Path.Combine(folder, "line-spring2.FDB"))));
                Check(text.Contains("LINESPRING  \"CPM-LS2\"  U1  1001  U2  2002  U3  5710  R1  3003", StringComparison.Ordinal), "CPM-LS2 is not read with its four stiffnesses");
>>>>>>> origin/main
            }
            finally { File.Delete(output); }
        });

        yield return ("safe20 own saves: a new empty group written into SAFE 20.1's RC-PN as SAFE 20.1 saved CPM-G2 (its colour aside)", () =>
        {
            var model = ProgramModel.Open(start);
            new EdbEdits(model).AddGroup("CPM-G2", [], []);
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-group.FDB");
            try
            {
                model.Write(output);
                // SAFE picks a group's colour itself when the API gives -1; the Engine picks its own.
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(Path.Combine(folder, "group-add.FDB")), new HashSet<int> { 1, 6, 8, 9, 10, 11 })
                    .Where(d => !d.Path.EndsWith("/Color", StringComparison.Ordinal)).ToList();
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
            }
            finally { File.Delete(output); }
        });
    }
}
