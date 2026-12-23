using System.Text.Json;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>What the every-option and every-command run of 2026-12-23 still found refused, or said differently, on the
/// small real file 00-base. Needs CPM_EDB_SAMPLES (edits/00-base.EDB).</summary>
static class EdbSmallFileRefusalsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "edits", "00-base.EDB"))) yield break;
        var baseFile = Path.Combine(samples, "edits", "00-base.EDB");

        yield return ("edb save: a floor made an opening, then a change after it, are written (00-base)", () =>
        {
            var file = EdbRerun1Tests.Run(baseFile, "opening",
                ("add_slabs", """{"outlines":[[[20000,0],[26000,0],[26000,6000],[20000,6000]]],"stories":["Story1"],"section":"SLAB200"}"""), ("SAVE", ""),
                ("assign_shell_data", """{"objects":["F2@Story1"],"opening":true}"""), ("SAVE", ""),
                ("define_load_pattern", """{"name":"CPM-AFTER","type":"Live"}"""));
            NothingLeft(file);
        });

        yield return ("edb save: a beam copied with its hinge is written with the hinge (00-base)", () =>
        {
            var link = Open(baseFile, out var work);
            var beam = Beam(link.Model);
            Call(link, "assign_frame_data", new { objects = new[] { beam.Label + "@" + beam.Story }, hinge_lines = new[] { "HINGEDISTRTYPE \"User Defined\"", "AUTOHINGETYPE \"ASCE41-17\"  TABLEITEM \"Concrete Beams\"  DOF \"M3\"  LOCATIONTYPE \"RelDist\"  RDISTANCE 0.05" } });
            Save(link);
            var before = link.Model.LineAssigns.Count;
            Call(link, "replicate_objects", new { objects = new[] { beam.Label + "@" + beam.Story }, mode = "linear", dy = 30000, number = 1 });
            Save(link);
            Check(link.Model.LineAssigns.Count == before + 1, "one more beam was expected");
            Check(Hinges(EdbSave.Open(work)) == 2, "two hinges were expected, " + Hinges(EdbSave.Open(work)));
        });

        yield return ("edb save: a beam with a second frame on its line is reversed with it (00-base)", () =>
        {
            var link = Open(baseFile, out var work);
            var beam = Beam(link.Model);
            var line = link.Model.Line(beam.Label)!;
            beam.Seconds = [new SecondFrame { Section = beam.Section!, Extra = [ModelEdit.LineAssignDefaults(LineKind.Beam, link.Model.Units)] }];
            Save(link);
            var ends = (line.PointI, line.PointJ);
            Call(link, "reverse_frames", new { objects = new[] { beam.Label + "@" + beam.Story } });
            var said = Save(link);
            Check(said.Contains("second frame", StringComparison.Ordinal), "the save does not say the second frame is not proven: " + said);
            var back = EdbSave.Open(work);
            Check(back.LineAssigns.Count(a => a.Seconds is { Count: 1 } && back.Line(a.Label) is { } l && (l.PointJ, l.PointI) == ends) == 1, "the reversed beam and its second frame were not read back");
            NothingLeft(work);
        });

        yield return ("edb save: the live load reduction factor goes on a beam with no design record of its own (00-base)", () =>
        {
            var link = Open(baseFile, out var work);
            var beam = Beam(link.Model);
            Call(link, "assign_frame_data", new { objects = new[] { beam.Label + "@" + beam.Story }, tables = new Dictionary<string, object> { ["Concrete Beam Overwrites - ACI 318-08"] = new[] { new { LLRF = "0.8" } } } });
            var said = Save(link);
            Check(said.Contains("LLRF of beam", StringComparison.Ordinal), "the save does not say it is not proven: " + said);
            NothingLeft(work);
        });

        yield return ("edb save: a strip past a wall's corner in a general floor mesh is written, and said as not proven (00-base)", () =>
        {
            var link = Open(baseFile, out var work);
            Call(link, "add_slabs", new { outlines = new[] { new[] { new[] { 20000, 0 }, [32000, 0], [32000, 6000], [20000, 6000] } }, stories = new[] { "Story1" }, section = "SLAB200" });
            Call(link, "add_walls", new { lines = new[] { new[] { 26000, 2500, 26000, 5000 } }, stories = new[] { "Story1" }, section = link.Model.AreaAssigns.Find(a => link.Model.Areas.Find(x => x.Label == a.Label)?.Kind == AreaKind.Wall)?.Section ?? "Wall1" });
            Save(link);
            Call(link, "define_strip", new { name = "CPM-STRIP", layer = "A", points = new[] { new[] { 20000, 2500 }, [32000, 2500] }, width_left = 1000, width_right = 1000, story = "Story1" });
            var said = Save(link);
            Check(said.Contains("wall's corner", StringComparison.Ordinal), "the save does not say it is not proven: " + said);
            NothingLeft(work);
        });

        yield return ("edb save: an opening on a story added in the same save, whose joints each carry two objects, is written (00-base)", () =>
        {
            var file = EdbRerun1Tests.Run(baseFile, "new-story",
                ("add_stories", """{"stories":[{"name":"CPM-Roof","height":3000}]}"""),
                ("add_slabs", """{"outlines":[[[20000,0],[26000,0],[26000,6000],[20000,6000]]],"stories":["CPM-Roof"],"section":"SLAB200"}"""),
                ("add_beams", """{"lines":[[20000,0,26000,0],[26000,6000,20000,6000]],"stories":["CPM-Roof"],"section":"BM300x500"}"""),
                ("draw_opening", """{"name":"CPM-OPEN","story":"CPM-Roof","points":[[22000,2000],[23000,2000],[23000,3000],[22000,3000]]}"""));
            Check(SlabDefs.Openings(EdbSave.Open(file)).Count(o => o.Story == "CPM-Roof") == 1, "one opening on CPM-Roof was expected");
            NothingLeft(file);
        });

        yield return ("export .e2k: a code load is said in ETABS's own SEISMIC line, saved or not (00-base)", () =>
        {
            var link = Open(baseFile, out var work);
            Call(link, "define_load_pattern", new { name = "CPM-EQ", type = "Seismic" });
            Call(link, "set_lateral_load", new { name = "CPM-EQ", kind = "seismic", code = "ASCE 7-16" });
            foreach (var saved in new[] { false, true })
            {
                if (saved) Save(link);
                var text = E2kWriter.Write(link.ForText());
                Check(text.Split('\n').Any(l => E2kText.Tokenize(l.Trim()) is ["SEISMIC", "\"CPM-EQ\"", ..]), (saved ? "saved" : "not saved") + ": no SEISMIC line. " + string.Join(" | ", text.Split('\n').Where(l => l.Contains("CPM-EQ", StringComparison.Ordinal)).Take(5)));
            }
        });
    }

    static OfflineEtabs Open(string baseFile, out string work)
    {
        var folder = Path.Combine(Path.GetTempPath(), "cpm-small-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        work = Path.Combine(folder, "small.EDB");
        File.Copy(baseFile, work);
        var link = new OfflineEtabs();
        link.Replace(ProgramModelOpen.ReadItself(work)!.Model, "");
        return link;
    }

    static LineAssign Beam(StructuralModel m) => m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam);

    static void Call(OfflineEtabs link, string tool, object args)
    {
        var ctx = new FieldContext(CsiProgram.Etabs, Path.GetTempPath(), link);
        ctx.Offer(HandModel.Tools.Values);
        ctx.Call(tool, JsonSerializer.Serialize(args));
    }

    static string Save(OfflineEtabs link)
    {
        var said = link.SaveIntoOpenedFile() ?? "";
        Check(said.StartsWith("Saved", StringComparison.Ordinal), said);
        return said;
    }

    static int Hinges(StructuralModel m) => E2kWriter.Write(m).Split('\n').Count(l => l.TrimStart().StartsWith("HINGEASSIGN ", StringComparison.Ordinal) && l.Contains("AUTOHINGETYPE", StringComparison.Ordinal));

    /// <summary>The file opened and saved again with nothing changed has nothing to write.</summary>
    static void NothingLeft(string file)
    {
        var again = EdbSave.Save(file, EdbSave.Open(file), file + ".2.EDB");
        Check(again.Refused.Count == 0 && again.Edits.Count == 0, "a save after: " + string.Join(" | ", again.Refused.Concat(again.Edits)));
    }
}
