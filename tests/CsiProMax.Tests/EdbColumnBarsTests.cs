using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// define_frame_rebar sizes (every-option rerun 2026-12-15 on 00-base and the run copy: "a change to the Concrete Column
/// Reinforcing rows of frame section CPM-RC1 is not written into the .EDB"). A bar picked gives the column that bar's
/// area, as ETABS's own .e2k says it; the row is then the text's own and the .EDB takes the bar's place and area
/// (EdbEdits.SetColumnBarSizes, as ETABS 23.2's 00-base keeps ConcCol's bars). A corner bar the text cannot say stays
/// refused by name.
/// </summary>
static class EdbColumnBarsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static void Run(OfflineEtabs link, string tool, string json) => HandModel.Tools[tool].Invoke(JsonDocument.Parse(json).RootElement, link);

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("define_frame_rebar sizes: the bars' areas go on the column, and the row is the text's own unless the corner bar differs", () =>
        {
            var text = File.ReadAllText(Path.Combine(SourceText.Root(), "tests", "CsiProMax.Tests", "samples", "etabs23-default.e2k"));
            var before = CsiProMax.E2k.E2kReader.Read(text);
            var link = new OfflineEtabs(CsiProMax.E2k.E2kReader.Read(text));
            Run(link, "define_rebar_size", """{"name":"CPM20","area":0.000314,"diameter":0.02}""");
            Run(link, "define_frame_rebar", """{"section":"ConcCol","values":{"COVER":0.045},"sizes":{"BarSizeLong":"CPM20","BarSizeCorn":"CPM20","BarSizeConf":"8"}}""");
            var bars = DefineTables.Rebar(link.Model, "ConcCol")!;
            Check(bars["LONGBARAREA"] == "0.000314" && bars["CONFINEBARAREA"] == "5.03E-05", "the bars' own areas: " + string.Join(", ", bars));
            var said = EdbSave.ObjectTableRefusals(before, link.Model);
            Check(said.Count == 0, "the row is the text's own: " + string.Join("; ", said));
            Run(link, "define_frame_rebar", """{"section":"ConcCol","values":{"COVER":0.045},"sizes":{"BarSizeCorn":"10"}}""");
            said = EdbSave.ObjectTableRefusals(before, link.Model);
            Check(said.Exists(s => s.Contains("Concrete Column Reinforcing") && s.Contains("ConcCol")), "a corner bar the text cannot say is refused by name: " + string.Join("; ", said));
        });
        var small = new[] { Environment.GetEnvironmentVariable("CPM_COMMANDS_MODEL"), "/tmp/models/etabs-small-00-base.EDB" }.FirstOrDefault(p => p is { Length: > 0 } && File.Exists(p) && p.Contains("small"));
        if (small is not null)
            yield return ("edb save: a column's bar sizes by name go into the .EDB as ETABS keeps them (00-base)", () =>
            {
                var work = Path.Combine(Path.GetTempPath(), "cpm-colbars-" + Guid.NewGuid().ToString("N") + ".EDB");
                File.Copy(small, work);
                try
                {
                    var m = EdbSave.Open(work);
                    var link = new OfflineEtabs(m);
                    Run(link, "define_rebar_size", """{"name":"CPM20","area":314,"diameter":20}""");
                    Run(link, "define_frame_rebar", """{"section":"ConcCol","values":{"COVER":45},"sizes":{"BarSizeLong":"CPM20","BarSizeCorn":"CPM20","BarSizeConf":"8"}}""");
                    var r = EdbSave.Save(work, link.Model, work);
                    Check(r.Written, "not written: " + string.Join("; ", r.Refused));
                    var file = ProgramModel.Open(ProgramFile.Read(work));
                    var rebars = file.Section(2).Field("Rebars")!.Items!;
                    var at = rebars.FindIndex(b => b.Field("Name")?.Text == "CPM20") + 1;
                    var c = file.Section(2).Field("FrameSections")!.Items!.First(f => f.Field("Name")?.Text == "ConcCol").Field("Concrete")!.Items!;
                    Check(c[17].Number == at && c[18].Number == at && c[19].Number == 2, $"bar places {c[17].Number} {c[18].Number} {c[19].Number}, CPM20 is {at}");
                    // The drawn bars follow: the first is the top left one, the cover, the tie and half a bar in from each face.
                    var drawn = file.Section(2).Field("FrameSections")!.Items!.First(f => f.Field("Name")?.Text == "ConcCol").Field("Rebars")!.Items!;
                    var inset = 45 + Math.Sqrt(4 * c[22].Double / Math.PI) + Math.Sqrt(4 * 314 / Math.PI) / 2;
                    Check(drawn.All(b => b.Field("Area")!.Double == 314) && Math.Abs(drawn[0].Field("X")!.Double - inset) < 1e-9 * inset, $"the drawn bars: {drawn[0].Field("X")!.Double} and {drawn[0].Field("Area")!.Double}, not {inset} and 314");
                    // Opened again, the names are on the column (SAFE 22.7's Model-A 061520, 2026-12-23), and a second save has nothing to write.
                    var again = EdbSave.Open(work);
                    var named = DefineTables.BarSizes(again.FrameSections.Find(f => f.Name == "ConcCol")!);
                    Check(named.GetValueOrDefault("BarSizeLong") == "CPM20" && named.GetValueOrDefault("BarSizeCorn") == "CPM20" && named.GetValueOrDefault("BarSizeConf") == "8", "opened again: " + string.Join(", ", named));
                    var second = EdbSave.Save(work, again, work);
                    Check(second.Edits.Count == 0 && second.Refused.Count == 0, "a second save: " + string.Join("; ", second.Edits.Concat(second.Refused)));
                    // An area typed for the bar takes the name with it.
                    DefineTables.SetRebar(again, "ConcCol", new Dictionary<string, string> { ["LONGBARAREA"] = CsiProMax.E2k.E2kText.Number(DefineTables.RebarSizes(again).Find(b => b.Name == "20").Area) });
                    named = DefineTables.BarSizes(again.FrameSections.Find(f => f.Name == "ConcCol")!);
                    Check(named.GetValueOrDefault("BarSizeLong") == "20" && named.GetValueOrDefault("BarSizeCorn") == "20", "after a typed area: " + string.Join(", ", named));
                    Check(c[20].Double == 314 && c[21].Double == 314 && c[22].Double == rebars[1].Field("Area")!.Double, "the bars' areas");
                }
                finally { File.Delete(work); }
            });
    }
}
