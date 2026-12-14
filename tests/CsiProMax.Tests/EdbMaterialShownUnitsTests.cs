using CsiProMax.Assistant.Tools;

/// <summary>
/// A new concrete and steel saved into an .EDB while the model is shown in other units, then another change saved
/// (every-option test on 00-base, 2026-12-14: the case after the test setup was refused with "read back: only in the
/// file: MATERIAL "C30/37" TIMEDEPCONCCODE ..." and the HYSTYPE lines of C30/37 and S355). The lines ETABS keeps for
/// every new material are taken by the model after the first save (OfflineEtabs.SaveIntoOpenedFile), so the second save
/// writes only its own change. CPM_EDB_SMALL = the small sample 00-base .EDB (in mm, shown in kN, m).
/// </summary>
static class EdbMaterialShownUnitsTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SMALL") is not { Length: > 0 } small || !File.Exists(small)) yield break;
        yield return ("edb save: the save after a new concrete and steel, shown in kN, m, writes only its own change", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-mat-" + Guid.NewGuid().ToString("N") + ".EDB");
            var folder = Path.Combine(Path.GetTempPath(), "cpm-mat-" + Guid.NewGuid().ToString("N"));
            File.Copy(small, work); Directory.CreateDirectory(folder);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
                foreach (var tools in new[] { EtabsTools.All, ModelerTools.All, ProgramTools.Modeler, HandTools.All, PropertyTools.All, DefineTools.All, EtabsDefineTools.All }) ctx.Offer(tools);
                ctx.Call("set_display_units", """{"force":"kN","length":"m","temperature":"C"}""");
                // The every-option test's own setup steps for the templates' materials.
                ctx.Call("define_material", """{"name":"CPM-C30","fc":30000,"elastic_modulus":33000000,"unit_weight":25}""");
                ctx.Call("define_material_data", """{"name":"CPM-S355","type":"Steel","grade":"S355","values":{"WEIGHTPERVOLUME":77,"E":210000000,"U":0.3,"FY":355000,"FU":510000}}""");
                var first = engine.SaveIntoOpenedFile() ?? "";
                if (!first.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception("first save: " + first);
                var text = CsiProMax.E2k.E2kWriter.Write(CsiProMax.ProgramFiles.EdbSave.Open(work));
                if (!text.Contains("MATERIAL  \"CPM-C30\"", StringComparison.Ordinal) || !text.Contains("MATERIAL  \"CPM-S355\"", StringComparison.Ordinal))
                    throw new Exception("the new materials are not in the file");
                ctx.Call("add_grids", """{"grids":[{"label":"CPM-GX","direction":"X","coordinate":995}]}""");
                var second = engine.SaveIntoOpenedFile() ?? "";
                if (!second.StartsWith("Saved 1 change", StringComparison.Ordinal)) throw new Exception("second save: " + second);
            }
            finally { File.Delete(work); Directory.Delete(folder, true); }
        });
    }
}
