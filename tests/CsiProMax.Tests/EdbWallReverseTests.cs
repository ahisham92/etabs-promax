using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Edit > Edit Shells > Reverse Wall Local 3 Axis written into the .EDB, as ETABS 23.2 Ultimate saved G03 on G02a
/// (2026-12-14): AREA "W1" PANEL 4 "3" "6" "6" "3" became AREA "W2" PANEL 4 "6" "3" "3" "6", nothing else. The plain
/// record test is in EdbEditsTests (series 3 wall); this one needs the saves.
/// </summary>
static class EdbWallReverseTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    const string Tonight = "/mnt/project-files/pc-captures/tonight";

    public static IEnumerable<(string, Action)> All()
    {
        var g02a = Path.Combine(Tonight, "results", "G02", "G02a.EDB");
        var g03 = Path.Combine(Tonight, "results", "G03");
        if (!File.Exists(g02a) || !File.Exists(Path.Combine(g03, "G03.e2k")) || !File.Exists(Path.Combine(g03, "G03.EDB"))) yield break;
        yield return ("edb save: the Engine's reverse of wall W1 on G02a reads back as ETABS's G03 (W2, corners 6 3 3 6)", () =>
        {
            var target = EdbSave.Open(g02a);
            var w = target.Area("W1")!;
            // The Engine's reverse_objects: corner 1 kept, the others the other way round (3 3 6 6, below 1 0 0 1).
            w.PointNames = [w.PointNames[0], .. Enumerable.Reverse(w.PointNames.Skip(1))];
            w.StoriesBelow = [w.StoriesBelow[0], .. Enumerable.Reverse(w.StoriesBelow.Skip(1))];
            var output = Path.Combine(Path.GetTempPath(), "VD18-g03-wall-reverse.EDB");
            var r = EdbSave.Save(g02a, target, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            // The written file reads back as ETABS's own G03.EDB, line for line (G03.e2k's W2 lines, in the file's units).
            var g03Edb = Path.Combine(g03, "G03.EDB");
            var differ = EdbSave.Differences(EdbSave.Open(output), EdbSave.Open(g03Edb)).Where(d => !d.Contains("File saved as")).ToList();
            Check(differ.Count == 0, differ.Count + ": " + string.Join(" | ", differ.Take(6)));
            static string N(string l) => string.Join(" ", l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            var ours = EdbModel.E2k(ProgramFile.Read(output)).Split('\n').Select(N).ToHashSet();
            foreach (var l in File.ReadAllLines(Path.Combine(g03, "G03.e2k")).Select(N).Where(l => l.StartsWith("AREA \"W2\"", StringComparison.Ordinal)))
                Check(ours.Contains(l), "not as G03.e2k: " + l);
            // The wall's records as G03's, selection flags and the window aside.
            {
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(g03Edb), new HashSet<int> { 9, 10, 11 })
                    .Where(d => d.Section is 3 or 4 && !d.Path.EndsWith("/Selected", StringComparison.Ordinal)).ToList();
                Check(diffs.Count == 0, diffs.Count + ": " + string.Join(" | ", diffs.Take(8).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
            }
            if (Environment.GetEnvironmentVariable("CPM_G03_KEEP") is { Length: > 0 } keep) File.Copy(output, Path.Combine(keep, "VD18-g03-wall-reverse.EDB"), overwrite: true);
            File.Delete(output);
        });
    }
}
