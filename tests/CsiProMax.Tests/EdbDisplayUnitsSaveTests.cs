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
    }
}

/// <summary>A new wall's assignment is ETABS's own (big-test R14: ADDRESTRAINT "Yes"), so the save after it does not read
/// the file's wall as changed (0.4.113 small sample, add_grids X after the setup's wall, Ehab 2026-12-07).</summary>
static class NewWallDefaultsTests
{
    public static IEnumerable<(string, Action)> All()
    {
        yield return ("model edit: a new wall's assignment restrains its joints as ETABS writes it", () =>
        {
            var d = CsiProMax.Model.ModelEdit.AreaAssignDefaults(CsiProMax.Model.AreaKind.Wall);
            var i = d.IndexOf("ADDRESTRAINT");
            if (i < 0 || d[i + 1] != "\"Yes\"") throw new Exception("wall ADDRESTRAINT is " + (i < 0 ? "missing" : d[i + 1]));
            var f = CsiProMax.Model.ModelEdit.AreaAssignDefaults(CsiProMax.Model.AreaKind.Floor);
            if (f[f.IndexOf("ADDRESTRAINT") + 1] != "\"No\"") throw new Exception("a floor's ADDRESTRAINT changed");
        });
    }
}
