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
        // The same for a floor (every-option rerun 2026-12-22: add_dxf_model 3d on the run copy). ETABS keeps the run copy's
        // floors of one label on several stories on one bay.
        yield return ("edb save: a floor on two stories over one panel stands on one floor bay", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-floorstack-" + Guid.NewGuid().ToString("N") + ".EDB");
            var folder = Path.Combine(Path.GetTempPath(), "cpm-floorstack-" + Guid.NewGuid().ToString("N"));
            File.Copy(Path.Combine(samples, "edits", "00-base.EDB"), work); Directory.CreateDirectory(folder);
            int Bays(string label) => CsiProMax.ProgramFiles.ProgramModel.ReadOnly(CsiProMax.ProgramFiles.ProgramFile.Read(work)).Section(3).Items!.Sum(l => l.Items?.Count(b => b.Class == "AreaBay" && b.Items?[1].Text == label) ?? 0);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
                foreach (var tools in new[] { EtabsTools.All, ModelerTools.All, ProgramTools.Modeler, HandTools.All }) ctx.Offer(tools);
                var section = engine.Model.ShellSections.First(x => !x.IsWall && !x.IsDeck).Name;
                // Both in one save, then the base in a save of its own.
                foreach (var stories in new[] { "\"Story1\",\"Story2\"", "\"Base\"" })
                {
                    ctx.Call("add_slabs", "{\"outlines\":[[[30000,30000],[36000,30000],[36000,36000],[30000,36000]]],\"stories\":[" + stories + "],\"section\":\"" + section + "\"}");
                    var said = engine.SaveIntoOpenedFile() ?? "";
                    if (!said.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception("save: " + said);
                }
                var back = CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model;
                var made = back.AreaAssigns.Where(a => back.Area(a.Label)?.PointNames.All(n => back.Point(n)!.X > 29000) == true).ToList();
                if (made.Count != 3 || made.Select(w => w.Label).Distinct().Count() != 1 || made.Select(w => w.Story).Distinct().Count() != 3)
                    throw new Exception("read back: " + string.Join(", ", made.Select(w => w.Label + "@" + w.Story)));
                if (Bays(made[0].Label) != 1) throw new Exception($"{Bays(made[0].Label)} bays labelled {made[0].Label}");
                // The same panel started at another corner has a bay and label of its own, as the run copy's F170 and F301.
                foreach (var story in new[] { "Story1", "Story2" })
                    ctx.Call("add_slabs", "{\"outlines\":[[[" + (story == "Story1" ? "40000,40000],[46000,40000],[46000,46000],[40000,46000" : "46000,40000],[46000,46000],[40000,46000],[40000,40000")
                        + "]]],\"stories\":[\"" + story + "\"],\"section\":\"" + section + "\"}");
                var turned = engine.SaveIntoOpenedFile() ?? "";
                if (!turned.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception("save: " + turned);
                back = CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model;
                made = back.AreaAssigns.Where(a => back.Area(a.Label)?.PointNames.All(n => back.Point(n)!.X > 39000) == true).ToList();
                if (made.Count != 2 || made[0].Label == made[1].Label) throw new Exception("read back turned: " + string.Join(", ", made.Select(w => w.Label + "@" + w.Story)));
            }
            finally { File.Delete(work); Directory.Delete(folder, true); }
        });
    }
}
