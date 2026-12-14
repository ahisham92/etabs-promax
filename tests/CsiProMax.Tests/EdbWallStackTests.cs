using CsiProMax.Assistant.Tools;

/// <summary>A wall on two stories over one plan line (a wall stack, add_walls on two stories) is saved into the .EDB
/// with one wall bay that both walls stand on, as the walls of one label on several stories of Ahmed's run copy share
/// theirs (0.4.115 every-option test: add_wall_stack refused "a wall over a wall bay that exists already"). Needs
/// CPM_EDB_SAMPLES (edits/00-base.EDB).</summary>
static class EdbWallStackTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "edits", "00-base.EDB"))) yield break;
        yield return ("edb save: a wall on two stories over one plan line stands on one wall bay", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-wallstack-" + Guid.NewGuid().ToString("N") + ".EDB");
            var folder = Path.Combine(Path.GetTempPath(), "cpm-wallstack-" + Guid.NewGuid().ToString("N"));
            File.Copy(Path.Combine(samples, "edits", "00-base.EDB"), work); Directory.CreateDirectory(folder);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
                foreach (var tools in new[] { EtabsTools.All, ModelerTools.All, ProgramTools.Modeler, HandTools.All }) ctx.Offer(tools);
                ctx.Call("add_walls", """{"lines":[[30000,30000,36000,30000]],"stories":["Story1","Story2"],"section":"Wall1"}""");
                var said = engine.SaveIntoOpenedFile() ?? "";
                if (!said.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception("save: " + said);
                var back = CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model;
                var walls = back.AreaAssigns.Where(a => back.Area(a.Label)?.Kind == CsiProMax.Model.AreaKind.Wall).ToList();
                if (walls.Count != 2 || walls[0].Label != walls[1].Label || walls.Select(w => w.Story).Distinct().Count() != 2)
                    throw new Exception("read back: " + string.Join(", ", walls.Select(w => w.Label + "@" + w.Story)));
                var bays = CsiProMax.ProgramFiles.ProgramModel.ReadOnly(CsiProMax.ProgramFiles.ProgramFile.Read(work)).Section(3).Items!.Sum(l => l.Items?.Count(b => b.Class == "AreaBay" && b.Items?[1].Text == walls[0].Label) ?? 0);
                if (bays != 1) throw new Exception($"{bays} bays labelled {walls[0].Label}");
            }
            finally { File.Delete(work); Directory.Delete(folder, true); }
        });
    }
}
