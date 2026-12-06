using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>The .EDB writer on the small sample 00-base (every-command test 2026-12-06), checked against ETABS 23.2's own
/// saves. Needs CPM_EDB_SAMPLES = the samples folder of edb-older-versions.</summary>
static class EdbSmallSampleTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static ProgramModel Open(string path) => ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(path)));
    static Value Section(ProgramModel m, string name) => m.Section(2).Field("FrameSections")!.Items!.Single(x => x.Field("Name")?.Text == name);
    static string Dump(Value v) => v.Name is "Guid" ? "" : $"{v.Kind}:{v.Number}:{Convert.ToHexString(v.Bytes)}[{string.Join(",", (v.Items ?? []).Select(Dump))}]";

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "edits3", "153-beam-rebar-cover-BM300x500.EDB"))) yield break;
        yield return ("edb edits: a beam's rebar on a column rectangle is ETABS's own SetRebarBeam (152 to 153 of series 3)", () =>
        {
            var m = Open(Path.Combine(samples, "edits3", "152-rebar-size-40.EDB"));
            new EdbEdits(m).SetBeamRebar("BM300x500", "A615Gr60", "A615Gr60", 50, 60);
            var theirs = Open(Path.Combine(samples, "edits3", "153-beam-rebar-cover-BM300x500.EDB"));
            Check(Dump(Section(ProgramModel.Open(ProgramFile.Read(m.Write())), "BM300x500")) == Dump(Section(theirs, "BM300x500")), "BM300x500 differs from ETABS's 153");
        });
        yield return ("edb edits: a column at a free plan point of a model with no column alone on a level is ETABS's own (28 to 29 of series 2)", () =>
        {
            // 28 has no joint of a column alone above the base (00-base's case): the column's joints are copied from framed
            // joints of the level and must be ETABS's own joints 29 and 30, GUIDs aside.
            var m = Open(Path.Combine(samples, "edits2", "28-joint-spring.EDB"));
            new EdbEdits(m).AddColumn(3000, 0, 3000, 6000, "COL400");
            var ours = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(4).Items![0].Items!;
            var theirs = Open(Path.Combine(samples, "edits2", "29-new-column.EDB")).Section(4).Items![0].Items!;
            Check(ours.Count == theirs.Count, $"{ours.Count} joints, ETABS {theirs.Count}");
            for (var k = ours.Count - 2; k < ours.Count; k++) Check(Dump(ours[k]) == Dump(theirs[k]), $"joint {k + 1} differs from ETABS's");
            var oursFrames = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(4).Items![1].Items!;
            var theirFrames = Open(Path.Combine(samples, "edits2", "29-new-column.EDB")).Section(4).Items![1].Items!;
            Check(Dump(oursFrames[^1]) == Dump(theirFrames[^1]), "the column differs from ETABS's frame 43");
        });
        yield return ("edb edits: 00-base's ConcBm (never computed by ETABS) is not a section to copy, BM300x500 is", () =>
        {
            var m = Open(Path.Combine(samples, "edits", "00-base.EDB"));
            Check(!EdbEdits.HasOutline(m, "ConcBm") && EdbEdits.HasOutline(m, "BM300x500") && EdbEdits.HasOutline(m, "COL400"), "outlines");
        });
    }
}
