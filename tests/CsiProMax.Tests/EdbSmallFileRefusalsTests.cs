using System.Text.Json;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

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
            Check(said.Contains("which had no design record of its own", StringComparison.Ordinal), "the save does not say it is not proven: " + said);
            NothingLeft(work);
        });

        yield return ("edb save: a strip past a wall's corner in a general floor mesh is written, as ETABS's own save STW1 has it (00-base)", () =>
        {
            var link = Open(baseFile, out var work);
            Call(link, "add_slabs", new { outlines = new[] { new[] { new[] { 20000, 0 }, [32000, 0], [32000, 6000], [20000, 6000] } }, stories = new[] { "Story1" }, section = "SLAB200" });
            Call(link, "add_walls", new { lines = new[] { new[] { 26000, 2500, 26000, 5000 } }, stories = new[] { "Story1" }, section = link.Model.AreaAssigns.Find(a => link.Model.Areas.Find(x => x.Label == a.Label)?.Kind == AreaKind.Wall)?.Section ?? "Wall1" });
            Save(link);
            Call(link, "define_strip", new { name = "CPM-STRIP", layer = "A", points = new[] { new[] { 20000, 2500 }, [32000, 2500] }, width_left = 1000, width_right = 1000, story = "Story1" });
            var said = Save(link);
            Check(!said.Contains("ot proven", StringComparison.Ordinal), "the save says it is not proven, which ETABS's own save STW1 has shown since: " + said);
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

        // COL400 is ETABS's own 400 x 400 column in this file in mm: the Engine's must have the same bars drawn, bar for bar.
        yield return ("edb save: a new 400 x 400 column in a file in mm has the bars ETABS drew in its own COL400, and 5 x 4 bars at a cover of 50 stand where they should (00-base)", () =>
        {
            var link = Open(baseFile, out var work);
            Call(link, "add_section", new { name = "CPM-C400", kind = "column", depth = 400, width = 400, material = link.Model.FrameSections.Find(f => f.Name == "COL400")!.Material });
            Save(link);
            // ETABS holds the bar's 314.2 mm2 in single precision (314.20001220703125), so its bars are 4e-8 of ours apart.
            List<double[]> Bars(string section) => Drawn(work, section).Select(b => b.Items!.Where(v => v.Kind != Kind.Text).Select(v => v.Kind == Kind.Double ? v.Double : v.Number).ToArray()).ToList();
            var (ours, theirs) = (Bars("CPM-C400"), Bars("COL400"));
            var off = ours.Zip(theirs).Where(p => p.First.Length != p.Second.Length || p.First.Zip(p.Second).Any(v => Math.Abs(v.First - v.Second) > 1e-7 * Math.Max(1, Math.Abs(v.Second)))).ToList();
            Check(ours.Count == 12 && theirs.Count == 12 && off.Count == 0, $"{ours.Count} bars against ETABS's {theirs.Count}, {off.Count} off: " + string.Join(" | ", off.Take(3).Select(p => string.Join(" ", p.First) + " not " + string.Join(" ", p.Second))));
            Call(link, "define_frame_rebar", new { section = "CPM-C400", values = new Dictionary<string, object> { ["COVER"] = 50, ["PATTERN"] = "R-5-4" } });
            Save(link);
            var bars = Drawn(work, "CPM-C400").Select(b => (X: b.Field("X")!.Double, Y: b.Field("Y")!.Double, D: b.Field("Diameter")!.Double, A: b.Field("Area")!.Double)).ToList();
            var tie = Math.Sqrt(4 * 78.5 / Math.PI);
            Check(bars.Count == 14, bars.Count + " bars, not 14");
            Check(bars.All(b => Math.Abs(b.A - 314.2) < 1e-3 && Math.Abs(b.D - Math.Sqrt(4 * b.A / Math.PI)) < 1e-9), "the bars' own size");
            var inset = 50 + tie + bars[0].D / 2;
            Check(Math.Abs(bars.Min(b => b.X) - inset) < 1e-6 && Math.Abs(bars.Max(b => b.X) - (400 - inset)) < 1e-6 && Math.Abs(bars.Min(b => b.Y) - inset) < 1e-6 && Math.Abs(bars.Max(b => b.Y) - (400 - inset)) < 1e-6,
                $"bars from {bars.Min(b => b.X)} to {bars.Max(b => b.X)}, not {inset} from each face");
            NothingLeft(work);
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

    static List<Value> Drawn(string file, string section) => ProgramModel.ReadOnly(ProgramFile.Read(file)).Section(2).Field("FrameSections")!.Items!.First(f => f.Field("Name")?.Text == section).Field("Rebars")!.Items!;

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
