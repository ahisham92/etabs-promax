using CsiProMax.Assistant.Tools;

/// <summary>
/// Saves into an .EDB made while the model is shown in other display units (0.4.113 every-option run on the small sample,
/// Ehab 2026-12-07): the file read back after a save is in the file's units and must be taken in the shown ones, or the
/// next save sees every rebar size a thousand times off and refuses. CPM_EDB_SMALL = the small sample 00-base .EDB.
/// </summary>
static class EdbDisplayUnitsSaveTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SMALL") is not { Length: > 0 } small) yield break;
        yield return ("edb save: two saves in a row while the model is shown in kN, m", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-units-" + Guid.NewGuid().ToString("N") + ".EDB");
            var folder = Path.Combine(Path.GetTempPath(), "cpm-units-" + Guid.NewGuid().ToString("N"));
            File.Copy(small, work); Directory.CreateDirectory(folder);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
                foreach (var tools in new[] { EtabsTools.All, ModelerTools.All, ProgramTools.Modeler, HandTools.All }) ctx.Offer(tools);
                ctx.Call("set_display_units", """{"force":"kN","length":"m","temperature":"C"}""");
                ctx.Call("add_grids", """{"grids":[{"label":"CPM-GX","direction":"X","coordinate":995}]}""");
                var first = engine.SaveIntoOpenedFile() ?? "";
                if (!first.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception("first save: " + first);
                ctx.Call("add_grids", """{"grids":[{"label":"CPM-GY","direction":"Y","coordinate":995}]}""");
                var second = engine.SaveIntoOpenedFile() ?? "";
                if (!second.StartsWith("Saved 1 change", StringComparison.Ordinal)) throw new Exception("second save: " + second);
            }
            finally { File.Delete(work); Directory.Delete(folder, true); }
        });
        // A new wall, then another change: the wall the file holds (ADDRESTRAINT "Yes", R14) is not taken for a change.
        yield return ("edb save: the save after a new wall writes only the new change", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-wall-" + Guid.NewGuid().ToString("N") + ".EDB");
            var folder = Path.Combine(Path.GetTempPath(), "cpm-wall-" + Guid.NewGuid().ToString("N"));
            File.Copy(small, work); Directory.CreateDirectory(folder);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
                foreach (var tools in new[] { EtabsTools.All, ModelerTools.All, ProgramTools.Modeler, HandTools.All }) ctx.Offer(tools);
                var wall = engine.Model.ShellSections.First(x => x.Name.StartsWith("Wall", StringComparison.OrdinalIgnoreCase)).Name;
                var story = engine.Model.Stories[1].Name;
                ctx.Call("add_walls", "{\"lines\":[[50000,50000,54000,50000]],\"stories\":[\"" + story + "\"],\"section\":\"" + wall + "\"}");
                if (!(engine.SaveIntoOpenedFile() ?? "").StartsWith("Saved", StringComparison.Ordinal)) throw new Exception("wall not saved");
                ctx.Call("add_grids", """{"grids":[{"label":"CPM-GX","direction":"X","coordinate":99000}]}""");
                var said = engine.SaveIntoOpenedFile() ?? "";
                if (!said.StartsWith("Saved 1 change", StringComparison.Ordinal)) throw new Exception(said);
            }
            finally { File.Delete(work); Directory.Delete(folder, true); }
        });
        // A floor made an opening, then another change: the opening keeps none of the floor's own assignments in the file, and
        // they are not taken for a change (every-option run on the run copy, 2026-12-23: define_frame_rebar was refused for it).
        yield return ("edb save: the save after a floor made an opening writes only the new change", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-opening-" + Guid.NewGuid().ToString("N") + ".EDB");
            var folder = Path.Combine(Path.GetTempPath(), "cpm-opening-" + Guid.NewGuid().ToString("N"));
            File.Copy(small, work); Directory.CreateDirectory(folder);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
                foreach (var tools in new[] { EtabsTools.All, ModelerTools.All, ProgramTools.Modeler, HandTools.All }) ctx.Offer(tools);
                ctx.Offer(HandModel.Tools.Values.Where(t => t.Name == "assign_shell_data"));
                var slab = engine.Model.ShellSections.First(x => !x.IsWall && !x.IsDeck).Name;
                var story = engine.Model.Stories[1].Name;
                ctx.Call("add_slabs", "{\"outlines\":[[[50000,50000],[54000,50000],[54000,54000],[50000,54000]]],\"stories\":[\"" + story + "\"],\"section\":\"" + slab + "\"}");
                var floor = engine.Model.Areas[^1].Label;
                if (!(engine.SaveIntoOpenedFile() ?? "").StartsWith("Saved", StringComparison.Ordinal)) throw new Exception("floor not saved");
                ctx.Call("assign_shell_data", "{\"objects\":[\"" + floor + "@" + story + "\"],\"opening\":true}");
                if (!(engine.SaveIntoOpenedFile() ?? "").StartsWith("Saved", StringComparison.Ordinal)) throw new Exception("opening not saved");
                ctx.Call("add_grids", """{"grids":[{"label":"CPM-GX","direction":"X","coordinate":99000}]}""");
                var said = engine.SaveIntoOpenedFile() ?? "";
                if (!said.StartsWith("Saved 1 change", StringComparison.Ordinal)) throw new Exception(said);
            }
            finally { File.Delete(work); Directory.Delete(folder, true); }
        });
        // A code load up to a story drawn in the same save (every command of the run copy in one save, 2026-12-23: "The model
        // has no story CPM-Roof"): written once the story is there.
        yield return ("edb save: a new story and a seismic load up to it go into one save", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-eqstory-" + Guid.NewGuid().ToString("N") + ".EDB");
            var folder = Path.Combine(Path.GetTempPath(), "cpm-eqstory-" + Guid.NewGuid().ToString("N"));
            File.Copy(small, work); Directory.CreateDirectory(folder);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
                foreach (var tools in new[] { EtabsTools.All, ModelerTools.All, ProgramTools.Modeler, HandTools.All, LateralTools.All }) ctx.Offer(tools);
                ctx.Call("add_stories", """{"stories":[{"name":"CPM-Top","height":3500}]}""");
                ctx.Call("set_lateral_load", """{"name":"CPM-EQT","code":"ASCE 7-16"}""");
                var said = engine.SaveIntoOpenedFile() ?? "";
                if (!said.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception(said);
                var back = CsiProMax.E2k.E2kWriter.Write(CsiProMax.ProgramFiles.EdbSave.Open(work)).Split('\n');
                if (!back.Any(l => l.Contains("SEISMIC", StringComparison.Ordinal) && l.Contains("CPM-EQT", StringComparison.Ordinal) && l.Contains("CPM-Top", StringComparison.Ordinal))) throw new Exception("the seismic load up to CPM-Top is not in the file");
            }
            finally { File.Delete(work); Directory.Delete(folder, true); }
        });
        // The mass source by a new name is written in its record's Name (0.4.113 bug 9); moving its mass is said by name.
        yield return ("edb save: the mass source renamed is written; moving its mass centroid is said", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-ms-" + Guid.NewGuid().ToString("N") + ".EDB");
            var folder = Path.Combine(Path.GetTempPath(), "cpm-ms-" + Guid.NewGuid().ToString("N"));
            File.Copy(small, work); Directory.CreateDirectory(folder);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
                foreach (var tools in new[] { EtabsTools.All, ModelerTools.All, CaseTools.All }) ctx.Offer(tools);
                ctx.Call("define_mass_source", """{"name":"CPM-MS1","vertical":true,"lump":false}""");
                var said = engine.SaveIntoOpenedFile() ?? "";
                if (!said.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception(said);
                if (!CsiProMax.E2k.E2kWriter.Write(CsiProMax.ProgramFiles.EdbSave.Open(work)).Contains("MASSSOURCE  \"CPM-MS1\"")) throw new Exception("the file's mass source is not CPM-MS1");
                ctx.Call("define_mass_source", """{"name":"CPM-MS1","move":true,"move_x":0.05,"move_y":0.05}""");
                try { engine.SaveIntoOpenedFile(); throw new Exception("moved mass written"); }
                catch (CsiProMax.Assistant.Etabs.EtabsException ex) when (ex.Message.Contains("with its mass moved")) { }
            }
            finally { File.Delete(work); Directory.Delete(folder, true); }
        });
        // Members taken out of a group the file has (0.4.113 bug 13): written and read back.
        yield return ("edb save: members taken out of a group are written", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-grp-" + Guid.NewGuid().ToString("N") + ".EDB");
            var folder = Path.Combine(Path.GetTempPath(), "cpm-grp-" + Guid.NewGuid().ToString("N"));
            File.Copy(small, work); Directory.CreateDirectory(folder);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
                foreach (var tools in new[] { EtabsTools.All, ModelerTools.All, ProgramTools.Modeler, HandTools.All, StructureTools.All, EditTools.All, DefineTools.All, EtabsObjectTools.All }) ctx.Offer(tools);
                var beams = engine.Model.Lines.Where(l => l.Kind == CsiProMax.Model.LineKind.Beam).Select(l => l.Label).Take(2).ToList();
                var story = engine.Model.LineAssigns.First(a => a.Label == beams[0]).Story;
                var objs = string.Join(",", beams.Select(b => "\"" + b + "@" + story + "\""));
                ctx.Call("define_group", """{"name":"CPM-GR","color":"Red"}""");
                ctx.Call("assign_group_data", "{\"group\":\"CPM-GR\",\"objects\":[" + objs + "]}");
                if (!(engine.SaveIntoOpenedFile() ?? "").StartsWith("Saved", StringComparison.Ordinal)) throw new Exception("group not saved");
                ctx.Call("assign_group_data", "{\"group\":\"CPM-GR\",\"objects\":[\"" + beams[0] + "@" + story + "\"],\"remove\":true}");
                var said = engine.SaveIntoOpenedFile() ?? "";
                if (!said.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception(said);
                var text = CsiProMax.E2k.E2kWriter.Write(CsiProMax.ProgramFiles.EdbSave.Open(work));
                if (text.Contains("GROUP  \"CPM-GR\"  LINE  \"" + beams[0] + "\"") || !text.Contains("GROUP  \"CPM-GR\"  LINE  \"" + beams[1] + "\"")) throw new Exception("the file's group is not the Engine's");
            }
            finally { File.Delete(work); Directory.Delete(folder, true); }
        });
    }
}

