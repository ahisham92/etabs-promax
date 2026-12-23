using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.F2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// A design strip whose widths differ, left from right and end from start (SAFE's Draw Design Strips; the coordinator's
/// round of 2026-12-23: nothing SAFE's form takes is left refused). ETABS 23.2's own strips 504 to 507 change width along
/// them; other widths left and right are in no save, so a save says "not proven" of them.
/// </summary>
static class StripWidthsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static bool Near(double a, double b) => Math.Abs(a - b) < 1e-6 * Math.Max(1, Math.Abs(b));
    static void Run(OfflineEtabs link, string tool, object args) => HandModel.Tools[tool].Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);
    static string Widths(SlabDefs.Strip s) => string.Join(" ", new[] { s.WidthLeft, s.WidthRight, s.AtEndLeft, s.AtEndRight }.Select(w => Math.Round(w, 6).ToString(System.Globalization.CultureInfo.InvariantCulture)));

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("strip widths 12-23: an end wider than the start is kept, goes through the .f2k and follows the units", () =>
        {
            var link = new OfflineEtabs();
            ModelerTools.All.Single(x => x.Name == "new_model").Run(JsonDocument.Parse("""{"title":"S","program":"safe","template":"flat_slab","x_grids":[{"label":"A","at":0},{"label":"B","at":8}],"y_grids":[{"label":"1","at":0},{"label":"2","at":8}],"story_data":[{"name":"Story1","height":3}],"quick":{"slab_thickness":0.2,"column_size":0.4,"floor_story":"Story1","restraints":"fixed"}}""").RootElement, link);
            Run(link, "define_strip", new { name = "T1", layer = "A", points = new[] { new[] { 0.0, 4 }, new[] { 2.0, 4 }, new[] { 8.0, 4 } }, width_left = 1.0, width_right = 0.5, end_width_left = 3.0, end_width_right = 0.9 });
            var s = SlabDefs.Strips(link.Model).Single(x => x.Name == "T1");
            Check(Widths(s) == "1 0.5 3 0.9" && s.WidthAt(1) is var w && Near(w.Left, 1.5) && Near(w.Right, 0.6), "the widths are not kept: " + Widths(s));
            var back = SlabDefs.Strips(F2kReader.Read(F2kWriter.Write(link.Model).Text).Model).Single(x => x.Name == "T1");
            Check(Widths(back) == "1 0.5 3 0.9", "the .f2k gives other widths: " + Widths(back));
            var mm = SlabDefs.Strips(ModelUnits.Convert(link.Model, new CsiProMax.Model.Units { Force = "kN", Length = "mm", Temperature = "C" })).Single(x => x.Name == "T1");
            Check(Widths(mm) == "1000 500 3000 900", "the widths do not follow the units: " + Widths(mm));
            Run(link, "define_strip", new { name = "T1", layer = "A", points = new[] { new[] { 0.0, 4 }, new[] { 8.0, 4 } }, width_left = 1.0, width_right = 1.0 });
            Check(SlabDefs.Strips(link.Model).Single(x => x.Name == "T1") is { EndLeft: null, EndRight: null }, "a strip of one width has end widths of its own");
        });

        var etabs = "/mnt/project-files/pc-captures/tonight/bases/00-base.EDB";
        var safe = Path.Combine(Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is { Length: > 0 } f ? f : "/none", "safe20-RC-PN-asis.FDB");
        foreach (var (program, file) in new[] { ("ETABS", etabs), ("SAFE", safe) })
        {
            if (!File.Exists(file)) continue;
            yield return ($"strip widths 12-23: {program}'s own file takes a strip of four widths, and other widths for one it has", () =>
            {
                var dir = Directory.CreateTempSubdirectory("cpm-strip-").FullName;
                try
                {
                    var work = Path.Combine(dir, "a" + Path.GetExtension(file));
                    File.Copy(file, work); File.SetAttributes(work, FileAttributes.Normal);
                    OfflineEtabs Open() => new(ProgramModelOpen.ReadItself(work)!.Model);
                    var engine = Open();
                    var story = engine.Model.AreaAssigns[0].Story;
                    var k = program == "SAFE" ? 1.0 : 10;
                    var points = new[] { new[] { 0.0, 130 * k }, new[] { 800 * k, 130 * k } };
                    void Strip(string name, double l, double r, double el, double er, double[][] at) =>
                        Run(engine, "define_strip", new { name, story, layer = "A", points = at, width_left = l * k, width_right = r * k, end_width_left = el * k, end_width_right = er * k });
                    string Now(string name) => Widths(SlabDefs.Strips(Open().Model).Single(s => s.Name == name));
                    string Of(double l, double r, double el, double er) => string.Join(" ", new[] { l, r, el, er }.Select(w => (w * k).ToString(System.Globalization.CultureInfo.InvariantCulture)));

                    Strip("CPM-T", 60, 60, 90, 90, points);
                    var said = engine.SaveIntoOpenedFile() ?? "";
                    Check(said.StartsWith("Saved", StringComparison.Ordinal) && Now("CPM-T") == Of(60, 60, 90, 90), "a wider end: " + said);
                    Check(said.Contains("ot proven", StringComparison.Ordinal) == (program == "SAFE"), "a wider end is proven in ETABS only: " + said);

                    Strip("CPM-T", 40, 70, 90, 30, points);
                    said = engine.SaveIntoOpenedFile() ?? "";
                    Check(said.StartsWith("Saved", StringComparison.Ordinal) && Now("CPM-T") == Of(40, 70, 90, 30), "other widths for a strip of the file: " + said);
                    Check(said.Contains("left and right differ", StringComparison.Ordinal) == (program == "SAFE") && said.Contains("ot proven", StringComparison.Ordinal) == (program == "SAFE"), "it is proven in ETABS only (its own STW3, 2026-12-23): " + said);

                    // The cuts across it run from the right edge to the left one, each side its own width there.
                    var model = ProgramModel.Open(work);
                    var segment = model.Section(4).Items![5].Items!.Single(s => s.Field("Name")?.Text == "CPM-T").Items![5].Items![0].Items!;
                    var last = segment[11].Items![^1].Items![9].Items![17].Items!;
                    var first = segment[11].Items![0].Items![8].Items![17].Items!;
                    Check(Near(Math.Round(first[1].Double / k), 60) && Near(Math.Round(first[4].Double / k), 170) && Near(Math.Round(last[1].Double / k), 100) && Near(Math.Round(last[4].Double / k), 220),
                        $"the cuts are {first[1].Double} to {first[4].Double} at the start, {last[1].Double} to {last[4].Double} at the end");

                    // Through three points, bent at the middle one, its segments' stations running on along it as a real SAFE 22.7
                    // strip of two segments holds them; other widths for it; and taken off again.
                    var bent = new[] { new[] { 0.0, 130 * k }, new[] { 400 * k, 130 * k }, new[] { 800 * k, 330 * k } };
                    Strip("CPM-3", 60, 60, 60, 60, bent);
                    said = engine.SaveIntoOpenedFile() ?? "";
                    var three = SlabDefs.Strips(Open().Model).Single(s => s.Name == "CPM-3");
                    Check(said.StartsWith("Saved", StringComparison.Ordinal) && three.Plan.Count == 3 && Near(three.Plan[1][0], 400 * k) && Near(three.Plan[2][1], 330 * k) && Widths(three) == Of(60, 60, 60, 60), $"a strip through three points: {three.Plan.Count} points, {Widths(three)}. {said}");
                    Check(said.Contains("ot proven", StringComparison.Ordinal) == (program == "SAFE") && said.Contains("more than two points", StringComparison.Ordinal) == (program == "SAFE"), "it is proven in ETABS only (its own STB1, 2026-12-23): " + said);
                    model = ProgramModel.Open(work);
                    var kept = model.Section(4).Items![5].Items!.Single(s => s.Field("Name")?.Text == "CPM-3").Items!;
                    var stations = kept[5].Items!.Select(g => g.Items![11].Items!.Select(st => st.Items!).ToList()).ToList();
                    Check(kept[6].Items!.Count == 3 && stations.Count == 2 && Near(stations[1][0][0].Double, stations[0][^1][0].Double) && Near(stations[1][^1][0].Double, (400 + Math.Sqrt(200000)) * k)
                        && stations[1].Max(st => st[4].Number) > stations[0].Max(st => st[4].Number), "the second segment's stations do not run on from the first's");
                    Check(Math.Abs(stations[1][0][9].Items![0].Double) < 100 * k, "the second segment's cuts are not measured in it");
                    Strip("CPM-3", 60, 60, 90, 90, bent);
                    said = engine.SaveIntoOpenedFile() ?? "";
                    Check(said.StartsWith("Saved", StringComparison.Ordinal) && Now("CPM-3") == Of(60, 60, 90, 90), "other widths for a strip of three points: " + said);
                    Run(engine, "define_strip", new { name = "CPM-3", delete = true });
                    said = engine.SaveIntoOpenedFile() ?? "";
                    Check(said.StartsWith("Saved", StringComparison.Ordinal) && !SlabDefs.Strips(Open().Model).Exists(s => s.Name == "CPM-3"), "a strip of three points is not taken off: " + said);
                }
                finally { Directory.Delete(dir, true); }
            });
        }
    }
}
