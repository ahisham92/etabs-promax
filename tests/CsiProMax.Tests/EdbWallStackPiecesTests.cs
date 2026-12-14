using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;

/// <summary>A wall stack round an opening, or of cells, into the .EDB without the program (every-option test: add_wall_stack
/// opening and single cell refused "label W8, which another bay has"). ETABS 23.2 keeps the pieces below and above an
/// opening one story up on the same bays as the story below (tonight's E1, CPM-WS11..14 over CPM-WS21..24 on bays W5..W8,
/// Ahmed 2026-12-14): each wall bay the stack makes is used by one wall on each story. Needs CPM_EDB_SAMPLES
/// (edits/00-base.EDB).</summary>
static class EdbWallStackPiecesTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "edits", "00-base.EDB"))) yield break;
        foreach (var shape in new[] { "opening", "single-cell" })
            yield return ($"edb save: a wall stack ({shape}) over two stories shares its wall bays between the stories, as ETABS keeps them (00-base)", () =>
            {
                var folder = Path.Combine(Path.GetTempPath(), "cpm-wallstack-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                try
                {
                    var work = Path.Combine(folder, "w.EDB");
                    File.Copy(Path.Combine(samples, "edits", "00-base.EDB"), work);
                    var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                    engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                    var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
                    ctx.Offer(HandModel.Tools.Values);
                    var shellsBefore = ProgramModel.Open(ProgramFile.Read(work)).Section(4).Items![2].Items!.Count;
                    ctx.Call("set_display_units", """{"force":"kN","length":"m","temperature":"C"}""");
                    ctx.Call("add_wall_stack", $$"""{"shape":"{{shape}}","at":[13.6,13],"bottom_story":"Story1","top_story":"Story2"}""");
                    var said = engine.SaveIntoOpenedFile() ?? "";
                    if (!said.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception("save: " + said);
                    var shells = ProgramModel.Open(ProgramFile.Read(work)).Section(4).Items![2].Items!.Skip(shellsBefore).ToList();
                    var byBay = shells.GroupBy(s => (s.Field("BayList")!.Number, s.Field("AreaBay")!.Number)).ToList();
                    if (shells.Count == 0 || byBay.Any(g => g.Count() != 2 || g.Select(s => s.Field("Story")!.Number).Distinct().Count() != 2))
                        throw new Exception($"{shells.Count} new walls on {byBay.Count} bays: " + string.Join(", ", byBay.Select(g => $"bay {g.Key.Item2} x{g.Count()}")));
                    var again = EdbSave.Save(work, EdbSave.Open(work), work + ".2.EDB");
                    if (again.Refused.Count > 0 || again.Edits.Count > 0) throw new Exception("second save: " + string.Join(" | ", again.Refused.Concat(again.Edits)));
                }
                finally { Directory.Delete(folder, true); }
            });
    }
}
