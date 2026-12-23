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
        // ETABS's own saves of request 17: each notes edit on the file before gives the record ETABS saved, value for value.
        var saves = Path.Combine(d, "etabs-saves", "run-copy");
        if (File.Exists(Path.Combine(saves, "U05-deck-notes.EDB")))
            foreach (var (from, to, kind, name, notes, list) in new[] { ("U01-mat-damping", "U02-mat-notes", "material", "CPM-S355", "CPM field test steel", "/Materials/"),
                ("U03-steel-fillet", "U04-steel-color-notes", "frame section", "CPM-W", "field check", "/FrameSections/"), ("U06-deck-nonotes", "U05-deck-notes", "shell property", "CPM-DECK", "field test", "/Shells/") })
                yield return ($"edb save: {kind} notes written as ETABS 23.2 saved them ({to})", () =>
                {
                    var model = ProgramModel.Open(Path.Combine(saves, from + ".EDB"));
                    new EdbEdits(model).SetDefinitionNotes(kind, name, notes);
                    model = ProgramModel.Open(ProgramFile.Read(model.Write()));
                    var theirs = ProgramModel.Open(Path.Combine(saves, to + ".EDB"));
                    List<string> Record(ProgramModel m) { var all = ProgramFileDiff.Dump(m, 2, list).ToList(); var at = all.FindIndex(l => l.EndsWith("/Name: \"" + name + "\"", StringComparison.Ordinal)); var prefix = all[at][..(all[at].IndexOf('@') + 1)]; prefix = prefix[..prefix.LastIndexOf('/')]; return all.Where(l => l.StartsWith(prefix + "/", StringComparison.Ordinal) && !l.Contains("/Guid:") && !l.Contains("/J:")).ToList(); }
                    var (a, b) = (Record(model), Record(theirs));
                    var differ = a.Zip(b).Where(x => x.First != x.Second).Select(x => x.First + " / ETABS " + x.Second).ToList(); // ETABS itself
                    Check(a.Count == b.Count && differ.Count == 0 && EdbEdits.NotesOf(model, kind, name) == notes, $"{a.Count} / {b.Count}; " + string.Join(" | ", differ.Take(6)));
                });
        // U03: a fillet radius of 0.012 on CPM-W (U02 has none). The outline's area, inertia, moduli and radii are ETABS's
        // to 1e-13 (FilletValues); its J and shear areas are ETABS's own from the size list (Ahmed 2026-12-22: "it should be
        // matched"). A radius ETABS was not seen to make on the size is refused by name.
        if (File.Exists(Path.Combine(saves, "U03-steel-fillet.EDB")))
            yield return ("edb save: a steel I's fillet outline is written as ETABS 23.2 saved it (U03); one it was not seen to make is refused", () =>
            {
                static List<CsiProMax.ProgramFiles.Value> Fields(ProgramModel m) => m.Section(2).Field("FrameSections")!.Items!.Single(x => x.Field("Name")?.Text == "CPM-W").Items!;
                var theirs = Fields(ProgramModel.Open(Path.Combine(saves, "U03-steel-fillet.EDB")));
                var off = new List<string>();
                foreach (var (k, v) in EdbEdits.FilletValues(0.5, 0.2, 0.016, 0.01, 0.012))
                    if (Math.Abs(v - theirs[k].Double) > 1e-13 * Math.Abs(theirs[k].Double)) off.Add($"{k}: {v} / ETABS {theirs[k].Double}"); // ETABS itself
                Check(off.Count == 0, string.Join(" | ", off));
                var model = ProgramModel.Open(Path.Combine(saves, "U02-mat-notes.EDB"));
                new EdbEdits(model).SetSteelFillet("CPM-W", 0.5, 0.2, 0.016, 0.01, 0.012);
                var ours = Fields(ProgramModel.Open(ProgramFile.Read(model.Write())));
                for (var k = 9; k < theirs.Count; k++)
                    if (theirs[k].Kind == RecordLayouts.Kind.Double && k != 38 && Math.Abs(ours[k].Double - theirs[k].Double) > Math.Max(1e-12 * Math.Abs(theirs[k].Double), 1e-15)) off.Add($"{k}: {ours[k].Double} / ETABS {theirs[k].Double}"); // ETABS itself
                Check(off.Count == 0, "written: " + string.Join(" | ", off));
                try { new EdbEdits(model).SetSteelFillet("CPM-W", 0.5, 0.2, 0.016, 0.01, 0.0951); throw new Exception("a fillet wider than the flange was written"); }
                catch (InvalidDataException e) { Check(e.Message.Contains("does not fit"), e.Message); }
            });
        foreach (var what in new[] { "material", "steel-i", "deck", "link-accept" })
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
                            ctx.Call("define_frame_shape", """{"name":"CPM-W","shape":"Steel I/Wide Flange","material":"CPM-S355","dims":{"D":0.5,"B":0.2,"TF":0.016,"TW":0.01},"modifiers":{"I3MOD":0.9},"extras":{"Color":"Cyan","Notes":"field check"}}""");
                            Save();
                            // The fillet radius ETABS made on this size (U03) is written; another is written by the rules and said to be not proven (Ahmed 2026-12-23).
                            ctx.Call("define_frame_shape", """{"name":"CPM-W","shape":"Steel I/Wide Flange","material":"CPM-S355","dims":{"D":0.5,"B":0.2,"TF":0.016,"TW":0.01},"modifiers":{"I3MOD":0.9},"extras":{"Color":"Cyan","Notes":"field check","FilletRad":"0.012"}}""");
                            Save();
                            Check(EdbEdits.FilletOf(ProgramModel.Open(work), "CPM-W") == 0.012, "the fillet radius is not in the file");
                            ctx.Call("define_frame_shape", """{"name":"CPM-W","shape":"Steel I/Wide Flange","material":"CPM-S355","dims":{"D":0.5,"B":0.2,"TF":0.016,"TW":0.01},"modifiers":{"I3MOD":0.9},"extras":{"Color":"Cyan","Notes":"field check","FilletRad":"0.0133"}}""");
                            Save();
                            Check(engine.LastSave.Contains("Not proven") && engine.LastSave.Contains("fillet radius"), engine.LastSave);
                            // On two different flanges no radius is written: said by name, not dropped (2026-12-23).
                            ctx.Call("define_frame_shape", """{"name":"CPM-W2","shape":"Steel I/Wide Flange","material":"CPM-S355","dims":{"D":0.5,"B":0.2,"TF":0.016,"TW":0.01,"BBOTTOM":0.25,"TFBOTTOM":0.02},"extras":{"FilletRad":"0.012"}}""");
                            var said = "saved with no word";
                            try { Save(); } catch (Exception ex) { said = ex.Message; }
                            Check(said.Contains("CPM-W2") && said.Contains("fillet radius"), said);
                            break;
                        case "deck":
                            ctx.Call("define_deck", """{"name":"CPM-DECK","deck_type":"Filled","slab_material":""" + Q(conc) + ""","deck_material":""" + Q(engine.Model.Materials.First(m => m.Type == "Steel").Name) + ""","slab_depth":0.0875,"rib_depth":0.075,"rib_width_top":0.175,"rib_width_bottom":0.125,"rib_spacing":0.3,"shear_thickness":0.001,"unit_weight":0.11,"stud_diameter":0.019,"stud_height":0.15,"stud_fu":400000,"extras":{"Notes":"field test"}}""");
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
