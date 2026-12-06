using CsiProMax.ProgramFiles;
using CsiProMax.Model;
/// <summary>Forms' table rows the every-button rerun of 2026-12-06 08:15 UTC refused on Ahmed's run copy (CPM_BIG_TEST):
/// a linear link's force acceptance criteria given after the link was saved. A material's damping and notes, a steel I's
/// fillet radius, colour and notes and a deck's notes ("material", "steel-i", "deck" below) wait for ETABS's own saves
/// (request 17) and are not in the list yet. Each is set by the Engine's own tool, as the field steps set it,
/// and saved straight into the run copy's .EDB, one save after another as the Engine saves.</summary>
static class EdbSaveFormRowsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is not { Length: > 0 } d) yield break;
        foreach (var what in new[] { "link-accept" })
            yield return ($"edb save: form rows ({what}) by the Engine's tool on the run copy are written", () =>
            {
                var copy = Path.Combine(d, "models", "run-copy.EDB");
                var work = Path.Combine(Path.GetTempPath(), "zr-" + what + ".EDB"); File.Copy(copy, work, true);
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                var folder = Path.Combine(Path.GetTempPath(), "zrf-" + what); Directory.CreateDirectory(folder);
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, new CsiProMax.Assistant.Etabs.MemoryEtabs());
                ctx.Link = engine; ctx.Offer(CsiProMax.Assistant.Tools.HandModel.Tools.Values);
                string Q(string s) => "\"" + s + "\"";
                var conc = engine.Model.Materials.First(m => m.IsConcrete).Name;
                var saves = new List<string>();
                void Save() { try { saves.Add(engine.SaveIntoOpenedFile() ?? ""); } catch (Exception ex) { throw new Exception($"save {saves.Count + 1} refused: {ex.Message}"); } }
                const string steel = """{"name":"CPM-S355","type":"Steel","grade":"S355","values":{"WEIGHTPERVOLUME":77,"E":210000000,"U":0.3,"FY":355000,"FU":510000,"STRAINATHARDENING":0.02,"CPTENSION":0.06},"texts":{"HYSTYPE":"Kinematic","SSTYPE":"Simple"},"tables":{"Damping Parameters":[{"ModalRatio":"0.02"}],"General":[{"Notes":"CPM field test steel"}]}}""";
                try
                {
                    switch (what)
                    {
                        case "material": ctx.Call("define_material_data", steel); Save(); break;
                        case "steel-i":
                            ctx.Call("define_material_data", steel);
                            ctx.Call("define_frame_shape", """{"name":"CPM-W","shape":"Steel I/Wide Flange","material":"CPM-S355","dims":{"D":0.5,"B":0.2,"TF":0.016,"TW":0.01},"modifiers":{"I3MOD":0.9},"extras":{"Color":"Cyan","Notes":"field check","FilletRad":"0.012"}}""");
                            Save(); break;
                        case "deck":
                            ctx.Call("define_deck", """{"name":"CPM-DECK","deck_type":"Filled","slab_material":""" + Q(conc) + ""","deck_material":""" + Q(conc) + ""","slab_depth":0.0875,"rib_depth":0.075,"rib_width_top":0.175,"rib_width_bottom":0.125,"rib_spacing":0.3,"shear_thickness":0.001,"unit_weight":0.11,"stud_diameter":0.019,"stud_height":0.15,"stud_fu":400000,"extras":{"Notes":"field test"}}""");
                            Save(); break;
                        default:
                            var forms = CsiProMax.Assistant.Etabs.EtabsLinkRoundTrip.Forms.Where(f => f.Name == "CPM-LLIN").ToList();
                            foreach (var (_, table, name, rows) in forms)
                            {
                                var json = new System.Text.Json.Nodes.JsonObject { ["table"] = table, ["name"] = name, ["rows"] = new System.Text.Json.Nodes.JsonArray(rows.Select(r => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject(r.Select(kv => KeyValuePair.Create(kv.Key, (System.Text.Json.Nodes.JsonNode?)kv.Value)))).ToArray()) };
                                ctx.Call("define_table_rows", json.ToJsonString());
                                Save();
                            }
                            break;
                    }
                }
                finally { File.Delete(work); Directory.Delete(folder, true); }
            });
    }
}
