using CsiProMax.ProgramFiles;

/// <summary>The every-button test's form rows on Ahmed's run copy (2026-12-06): material CPM-S355's Damping Parameters
/// and General rows, frame section CPM-W's Steel I/Wide Flange row, shell property CPM-DECK's Deck Property Definitions
/// row and link CPM-LLIN's Acceptance Criteria - Force row, set by the field steps' own tool calls, must save without a
/// refusal of their rows (CPM_BIG_TEST = the big-test capture folder, as <see cref="EdbSaveAnalysisTests"/>).</summary>
static class EdbFormRowsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        yield return ("edb form rows: the field steps' material damping and link rows on the run copy are saved, the unproven rows refused by name", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-edbsave-formrows.EDB");
            File.Copy(Path.Combine(folder, "models", "run-copy.EDB"), work, true);
            var dir = Path.Combine(Path.GetTempPath(), "cpm-edbsave-formrows-run");
            Directory.CreateDirectory(dir);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model);
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, dir, engine);
                ctx.Offer(CsiProMax.Assistant.Tools.EtabsTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.ModelerTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.ProgramTools.Modeler);
                ctx.Offer(CsiProMax.Assistant.Tools.DefineTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.EtabsDefineTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.ExtraTools.All);
                ctx.Offer(CsiProMax.Assistant.Tools.PropertyTools.All);
                // The same calls as the Modeler's field steps (ModelerFieldSteps: Steel, Definitions).
                ctx.Tool("define_material_data", """{"name":"CPM-S355","type":"Steel","grade":"S355","values":{"WEIGHTPERVOLUME":77,"E":210000000,"U":0.3,"FY":355000,"FU":510000,"STRAINATHARDENING":0.02,"CPTENSION":0.06},"texts":{"HYSTYPE":"Kinematic","SSTYPE":"Simple"},"tables":{"Damping Parameters":[{"ModalRatio":"0.02"}],"General":[{"Notes":"CPM field test steel"}]}}""");
                ctx.Tool("define_frame_shape", """{"name":"CPM-W","shape":"Steel I/Wide Flange","material":"CPM-S355","dims":{"D":0.5,"B":0.2,"TF":0.016,"TW":0.01},"modifiers":{"I3MOD":0.9},"extras":{"Color":"Cyan","Notes":"field check","FilletRad":"0.012"}}""");
                var conc = engine.Model.Materials.First(m => m.IsConcrete).Name;
                ctx.Tool("define_deck", """{"name":"CPM-DECK","deck_type":"Filled","slab_material":""" + Q(conc) + ""","deck_material":""" + Q(engine.Model.Materials.First(m => m.Type == "Steel").Name) + ""","slab_depth":0.0875,"rib_depth":0.075,"rib_width_top":0.175,"rib_width_bottom":0.125,"rib_spacing":0.3,"shear_thickness":0.001,"unit_weight":0.11,"stud_diameter":0.019,"stud_height":0.15,"stud_fu":400000,"extras":{"Notes":"field test"}}""");
                // Link CPM-LLIN's two forms, as EtabsLinkRoundTrip.Define sends them.
                foreach (var (_, table, name, rows) in CsiProMax.Assistant.Etabs.EtabsLinkRoundTrip.Forms.Where(f => f.Name == "CPM-LLIN"))
                    ctx.Tool("define_table_rows", System.Text.Json.JsonSerializer.Serialize(new { table, name, rows }));
                Check(ctx.Steps.All(s => s.Ok), string.Join("; ", ctx.Steps.Where(s => !s.Ok).Select(s => s.Name + ": " + s.Detail)));
                // The rows ETABS's saves prove are no refusal: the damping row (series 3, 149b) and link CPM-LLIN's
                // Linear and Acceptance Criteria - Force rows (I01). The rest have no ETABS save yet and stay refused by name.
                var trial = Path.Combine(Path.GetTempPath(), "cpm-edbsave-formrows-trial.EDB");
                var copy = System.Text.Json.JsonSerializer.Deserialize<CsiProMax.Model.StructuralModel>(System.Text.Json.JsonSerializer.Serialize(engine.Model))!;
                var refused = EdbSave.Save(work, copy, trial).Refused.ToList();
                File.Delete(trial);
                // Notes and colour (request 17, EdbSave.DefinitionNotes.cs) are written; CPM-W's fillet radius is refused by name
                // (Ahmed 2026-12-14: ETABS's J and shear areas with a fillet are not known exactly).
                var unproven = new[] { EdbEdits.FilletRefusal };
                Check(!refused.Any(r => r.Contains("Damping Parameters") || r.Contains("CPM-LLIN")), "refused: " + string.Join(" | ", refused));
                Check(unproven.All(u => refused.Any(r => r.Contains(u))) && refused.Where(r => !unproven.Any(r.Contains)).ToList() is [], "refused: " + string.Join(" | ", refused));
                // Without the rows no ETABS save proves, the run copy saves them all and reads the damping and link back.
                // CPM-W itself (its modifier line) is the steel sections' own work, not a row: left out here.
                engine.Model.FrameSections.RemoveAll(f => f.Name == "CPM-W");
                var said = engine.SaveIntoOpenedFile();
                Check(said?.StartsWith("Saved", StringComparison.Ordinal) == true && engine.LastSave?.Contains("not written") != true, "saved: " + said + " / " + engine.LastSave);
                var back = EdbSave.Open(work);
                Check(back.Materials.Single(m => m.Name == "CPM-S355").Number("MODALRATIO") == 0.02, "CPM-S355's modal damping is not 0.02");
                Check(CsiProMax.CsiTables.EtabsTableRows.Of(back).GetValueOrDefault("Material Properties - Damping Parameters")?.Any(r => r["Material"] == "CPM-S355" && r["ModalRatio"] == "0.02") == true, "the damping row does not come back");
                // The link record ETABS's I01 proves value for value (EdbLinearLinkTests) is in the file.
                Check(CsiProMax.E2k.E2kWriter.Write(back).Contains("LINKPROP  \"CPM-LLIN\"", StringComparison.Ordinal) || ProgramModel.Open(work).Section(2).Field("Links")?.Items?.Any(l => l.Field("Name")?.Text == "CPM-LLIN") == true, "CPM-LLIN is not in the file: " + engine.LastSave);
                var opened = ProgramModel.Open(work);
                Check(EdbEdits.NotesOf(opened, "material", "CPM-S355") == "CPM field test steel" && EdbEdits.NotesOf(opened, "shell property", "CPM-DECK") == "field test", "the notes are not in the file");
                Check(EdbSave.TableRowRefusals(back, engine.Model).Count == 0 && EdbSave.ObjectTableRefusals(back, engine.Model).Count == 0, "rows differ from the file read back");
            }
            finally { Directory.Delete(dir, true); File.Delete(work); }
        });

        // The damping record against ETABS's own: series 3's 149 (before) given 4000Psi's modal ratio 0.05 is 149b.
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples) yield break;
        var (from, etabs) = (Path.Combine(samples, "edits3", "149-damping-4000Psi-0.05.EDB"), Path.Combine(samples, "edits3", "149b-damping-4000Psi-0.05.EDB"));
        if (!File.Exists(from) || !File.Exists(etabs)) yield break;
        yield return ("edb form rows: a material's modal damping is ETABS's own record (series 3, 149b)", () =>
        {
            var ours = ProgramModel.Open(from);
            new EdbEdits(ours).SetMaterialModalDamping("4000Psi", 0.05);
            static List<string> Damping(ProgramModel m) => ProgramFileDiff.Dump(m, 2, "/Materials/").Where(l => l.Contains("/Damping", StringComparison.Ordinal)).ToList();
            var (a, b) = (Damping(ProgramModel.Open(ProgramFile.Read(ours.Write()))), Damping(ProgramModel.Open(etabs)));
            Check(a.Count > 0 && a.SequenceEqual(b), $"{a.Count} / {b.Count} damping values; " + string.Join(" | ", a.Zip(b).Where(x => x.First != x.Second).Take(6)));
        });
    }

    static string Q(string s) => System.Text.Json.JsonSerializer.Serialize(s);
}
