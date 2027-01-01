using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;
/// <summary>A floor of a slab section no floor uses yet, drawn on a new story, saved into Ahmed's run copy (CPM_BIG_TEST):
/// the every-button test 2026-12-06 refused add_slabs with CPM-S180 ("nothing to copy for a four-joint floor") and
/// add_walls W313 on CPM-Roof ("a corner joint not in the file yet").</summary>
static class EdbNewSlabSectionTests
{
    public static IEnumerable<(string, Action)> All()
    {
        yield return ("a new column, wall or brace that reaches the base gets the support ETABS gives it, and a wall starts at its first point (2026-12-31)", () =>
        {
            static void Is(bool ok, string what) { if (!ok) throw new Exception(what); }
            foreach (var target in new[] { "etabs", "safe" })
            {
                var m = new CsiProMax.Model.StructuralModel { Target = target };
                m.Stories.AddRange([new() { Name = "Base" }, new() { Name = "Story1", Height = 3 }, new() { Name = "Story2", Height = 3 }]);
                var e = new CsiProMax.Assistant.Etabs.OfflineEtabs(m);
                e.AddFrame(0, 0, 3, 0, 0, 6, "C"); // stands on Story1
                Is(e.Model.PointAssigns.Count == 0, target + ": nothing at the base yet");
                e.AddFrame(0, 0, 0, 0, 0, 3, "C");
                e.AddArea([(6, 0, 0), (9, 0, 0), (9, 0, 3), (6, 0, 3)], "W");
                string At(string p) => e.Model.Points.Find(x => x.Name == p) is { } q ? $"{q.X:0},{q.Y:0}" : "?";
                Is(e.Model.Areas.Single().PointNames.Take(2).Select(At).SequenceEqual(["6,0", "9,0"]), target + ": the wall starts at its first point");
                var held = string.Join(" ", e.Model.PointAssigns.Where(p => p.Story == "Base" && p.Restraint == "UX UY UZ").Select(p => At(p.Point)).Order());
                Is(held == (target == "etabs" ? "0,0 6,0 9,0" : ""), target + ": held at " + held);
                // A joint something stands on already keeps what it has: here its support was taken off.
                e.Model.PointAssigns.Clear();
                e.AddArea([(0, 0, 0), (6, 0, 0), (6, 0, 3), (0, 0, 3)], "W");
                Is(e.Model.PointAssigns.Count == 0, target + ": a joint in use is left as it is");
            }
        });
        // Draw Floor with Property None: ETABS's null area, AREA "A1" AREA at MIDDLE with no mesh words and no diaphragm (F6 of
        // refused-3, 2026-12-31). None is refused in SAFE.
        yield return ("model: a level area drawn with section None is ETABS's null area", () =>
        {
            static void Is(bool ok, string what) { if (!ok) throw new Exception(what); }
            static System.Text.Json.JsonElement Args(string t) => System.Text.Json.JsonDocument.Parse(t).RootElement;
            var tools = EtabsTools.All.Concat(EditTools.All).ToDictionary(t => t.Name);
            foreach (var target in new[] { "etabs", "safe" })
            {
                var m = new CsiProMax.Model.StructuralModel { Target = target };
                m.Stories.AddRange([new() { Name = "Base" }, new() { Name = "S1", Height = 3 }]);
                m.ShellSections.Add(new() { Name = "S" }); m.Diaphragms.Add(new() { Name = "D1" });
                var e = new CsiProMax.Assistant.Etabs.OfflineEtabs(m);
                string Said(string tool, string args) { try { tools[tool].Run(Args(args), e); return ""; } catch (Exception x) { return x.Message; } }
                var slab = Said("add_slabs", """{"section":"None","outlines":[[[0,0],[6,0],[6,5],[0,5]]],"stories":["S1"]}""");
                if (target == "safe") { Is(slab.Contains("no slab section 'None'"), "SAFE: " + slab); continue; }
                Is(slab == "", slab);
                Is(Said("add_areas_by_points", """{"section":"None","areas":[[[6,0,3],[9,0,3],[9,5,3]]]}""") == "", "by points");
                Is(Said("add_areas_by_points", """{"section":"None","areas":[[[6,0,0],[9,0,0],[9,0,3],[6,0,3]]]}""") == "", "upright");
                Is(Said("add_areas_by_points", """{"section":"None","areas":[[[6,0,0],[9,0,0],[9,0,3]]]}""") == "" && e.Model.AreaOn("A4", "S1") is { Section: "None" }, "three corners upright (A01 of refused-5)");
                // Shell Assignment - Slab Section: a slab to none and back, its load with it (N3 to N5 of refused-4, 2027-01-01).
                Is(Said("set_section", """{"section":"S","areas":["A2@S1"]}""") == "" && e.Model.AreaOn("F1", "S1") is { Section: "S" } && e.Model.AreaOn("A2", "S1") is null, "A2 is the slab F1");
                e.Model.AreaLoads.Add(new() { Object = "F1", Story = "S1" });
                Is(Said("set_section", """{"section":"None","areas":["F1@S1"]}""") == "" && e.Model.AreaOn("A5", "S1") is { Section: "None" } && e.Model.AreaLoads.Single().Object == "A5", "F1 is A5, and so is its load's area");
                Is(Said("set_section", """{"section":"S","areas":["A3@S1"]}""") == "" && e.Model.Areas.Find(x => x.Label == "W1") is { Kind: CsiProMax.Model.AreaKind.Wall }, "an upright one is a wall");
                // Of two walls under one label only the upper (M11 of refused-4).
                e.Model.Stories.Add(new() { Name = "S2", Height = 3 });
                e.AddArea([(6, 0, 3), (9, 0, 3), (9, 0, 6), (6, 0, 6)], "S");
                Is(Said("set_section", """{"section":"None","areas":["W1@S2"]}""") == "" && e.Model.AreaOn("W1", "S1") is { Section: "S" } && e.Model.AreaAssigns.Single(a => a.Story == "S2") is { Section: "None", Label: [ 'A', .. ] }, "the upper wall alone");
                Is(Said("set_section", $$"""{"section":"S","areas":["{{e.Model.AreaAssigns.Single(a => a.Story == "S2").Label}}@S2"]}""") == "" && e.Model.AreaOn("W1", "S2") is { Section: "S" }, "and back under its label");
                var text = System.Text.RegularExpressions.Regex.Replace(CsiProMax.E2k.E2kWriter.Write(e.Model), " +", " ");
                Is(text.Contains("AREA \"A1\" AREA 4 ") && text.Contains("AREA \"A4\" AREA 3 "), "the areas");
                var line = text.Split('\n').Single(l => l.Contains("AREAASSIGN") && l.Contains("\"A1\"")).Trim();
                Is(line.Contains("SECTION \"None\"") && line.Contains("CARDINALPOINT \"MIDDLE\"") && !line.Contains("OBJMESHTYPE") && !line.Contains("DIAPH"), line);
            }
        });
        // The first floor of a file that has none, with no start file to take shapes from: ETABS's own saves A1 to A5 of refused-3 on
        // its T0 (a slab, a deck, a plank, three and five corners; CPM_REFUSED names the folder), Ahmed 2026-12-31.
        if (Environment.GetEnvironmentVariable("CPM_REFUSED") is { Length: > 0 } first && File.Exists(Path.Combine(first, "A1.EDB")))
            // ...and the first wall and link there (F1, F5), and the first beam, column and brace of a file with
            // nothing in it (F2 to F4 on F0).
            foreach (var (n, on) in new[] { ("A1", "T0"), ("A2", "T0"), ("A3", "T0"), ("A4", "T0"), ("A5", "T0"), ("F1", "T0"), ("F5", "T0"), ("F2", "F0"), ("F3", "F0"), ("F4", "F0"), ("F6", "T0"), ("../refused-4/N1", "T0"), ("../refused-4/N2", "T0"), ("../refused-4/N3", "A1"), ("../refused-4/N4", "../refused-4/N3"), ("../refused-4/N5", "F6"),
                // A wall, a deck and a plank to none and back, a load, a pier, a diaphragm and an opening with them, and one of two stories.
                ("../refused-4/M1", "F1"), ("../refused-4/M2", "../refused-4/M1"), ("../refused-4/M3", "../refused-4/N2"), ("../refused-4/M4", "A2"), ("../refused-4/M5", "../refused-4/M4"), ("../refused-4/M6", "F6"),
                ("../refused-4/M7", "A3"), ("../refused-4/M8", "F6"), ("../refused-4/M9b", "../refused-4/M9a"), ("../refused-4/M9c", "../refused-4/M9b"), ("../refused-4/M10b", "../refused-4/M10a"), ("../refused-4/M10c", "../refused-4/M10b"),
                ("../refused-4/M11b", "../refused-4/M11a"), ("../refused-4/M11a", "../refused-4/M11b"), ("../refused-4/M12b", "../refused-4/M12a"), ("../refused-4/M13", "F6"), ("../refused-4/M14", "../refused-4/N2") })
                yield return ($"edb save: the first floor, wall, link, beam, column or brace of a file with none is written as ETABS wrote {n} (CPM_REFUSED)", () =>
                {
                    var made = Path.Combine(Path.GetTempPath(), $"cpm-first-{Guid.NewGuid():N}.EDB");
                    try
                    {
                        var theirs = EdbSave.Open(Path.Combine(first, n + ".EDB"));
                        var r = EdbSave.Save(Path.Combine(first, on + ".EDB"), EdbSave.Open(Path.Combine(first, n + ".EDB")), made, null);
                        if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join(" | ", r.Refused));
                        var left = EdbSave.Differences(EdbSave.Open(made), theirs).Where(d => !d.Contains("File saved as")).ToList();
                        if (left.Count > 0) throw new Exception(string.Join(" | ", left.Take(5)));
                        if (n[0] != 'A' && n != "F6" && !n.Contains("refused-4") || n.EndsWith("M11a")) return;
                        static string Of(string file, Func<Value, string> say) => say(ProgramModel.Open(file).Section(4).Items![2].Items![^1]);
                        static string Design(Value s) => $"{s.Field("SlabDesign")!.Class ?? "none"} {s.Items![17].Number} {s.Items[27].Number} {s.Items[29].Number}";
                        if (Of(made, Design) != Of(Path.Combine(first, n + ".EDB"), Design)) throw new Exception("the floor's record: " + Of(made, Design));
                    }
                    finally { File.Delete(made); }
                });
        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is not { Length: > 0 } big) yield break;
        const string script = """add_concrete|{"name":"CPM-C35","fc":35000,"elastic_modulus":32000000,"unit_weight":25};;add_section|{"name":"CPM-S180","kind":"slab","thickness":0.18,"material":"CPM-C35"};;add_stories|{"stories":[{"name":"CPM-Roof","height":3}]};;SAVE;;add_slabs|{"outlines":[[[0,0],[6,0],[6,5],[0,5]]],"stories":["CPM-Roof"],"section":"CPM-S180"};;SAVE;;add_section|{"name":"CPM-W200","kind":"wall","thickness":0.2,"material":"CPM-C35"};;add_walls|{"lines":[[12,0,12,5]],"stories":["CPM-Roof"],"section":"CPM-W200"};;SAVE""";
        // A material and a section the Engine renamed after they were saved (define_material / define_frame_section with
        // "was"): the copy for the new name is made from one the save keeps (every-button test 2026-12-06).
        const string renames = """define_material|{"name":"CPM-C40","fc":40000,"elastic_modulus":35000000};;SAVE;;define_material|{"name":"CPM-C45","was":"CPM-C40","fc":45000,"elastic_modulus":36000000};;define_frame_section|{"name":"CPM-B300","kind":"beam","depth":0.6,"width":0.3,"material":"CPM-C45"};;SAVE;;define_frame_section|{"name":"CPM-B350","was":"CPM-B300","kind":"beam","depth":0.65,"width":0.35,"material":"CPM-C45"};;SAVE""";
        foreach (var (title, steps) in new[] { ("edb save: a floor of a new slab section and a wall of a new wall section, both on a new story of the run copy, are written", script), ("edb save: a material and a section renamed after their save are written on the run copy", renames),
            ("edb save: a new combination converted to a nonlinear case in the same save is written on the run copy", """define_combination|{"name":"CPM-CNV","type":"Linear Add","cases":[{"case":"Dead","factor":1}]};;convert_combo_to_nonlinear|{"name":"CPM-CNV"};;SAVE"""),
            // F57 of LVL 02-TOC, a floor of group Drop, replaced by two floors, then Auto Relabel All: the old floor leaves the
            // group, so the floor relabelled F57 does not join it (every-button rerun 2026-12-06: GROUP "Drop" AREA "F57" refused).
            ("edb save: a floor of a group replaced, then Auto Relabel All, is written without the old floor's group line on the run copy", """replace_floors|{"objects":["F57@LVL 02-TOC"],"outlines":[[[173.53531,35.74752],[177.706255,35.74752],[177.706255,40.47999],[173.53531,40.47999]],[[177.706255,35.74752],[181.8772,35.74752],[181.8772,40.47999],[177.706255,40.47999]]]};;relabel_objects|{};;SAVE"""),
            // The same with a save between them, and one after (rerun 2026-12-06 11:05 UTC: the relabel's save gave a floor that
            // stayed a stand-in label, and the next save was refused).
            ("edb save: a floor replaced and saved, then Auto Relabel All saved, then another save, are written on the run copy", """replace_floors|{"objects":["F57@LVL 02-TOC"],"outlines":[[[173.53531,35.74752],[177.706255,35.74752],[177.706255,40.47999],[173.53531,40.47999]],[[177.706255,35.74752],[181.8772,35.74752],[181.8772,40.47999],[177.706255,40.47999]]]};;SAVE;;relabel_objects|{};;SAVE;;define_group|{"name":"CPM-X","color":"Blue"};;SAVE"""),
            // A 1 x 1.5 m opening in wall W29 of ST-00-GF-TOC, 0.5 m in and 0.5 m up, as ETABS saved one (R34; the every-button
            // test refused add_wall_openings W314, 2026-12-06).
            ("edb save: a wall opening drawn in a wall of the run copy is written", """add_wall_openings|{"openings":[{"wall":"W29@ST-00-GF-TOC","from":0.5,"sill":0.5,"width":1,"height":1.5}]};;SAVE"""),
            // ...and the wall divided round it into 8 pieces, as the every-button test does (R37 holds ETABS's own pieces).
            ("edb save: a wall divided for its opening on the run copy is written", """add_wall_openings|{"openings":[{"wall":"W29@ST-00-GF-TOC","from":0.5,"sill":0.5,"width":1,"height":1.5}]};;divide_walls_for_openings|{"objects":["W29@ST-00-GF-TOC"]};;SAVE"""),
            // A floor drawn in the same save as it joins a group the file has (Drop): the member goes in by the name the
            // writer gives the new floor (every-button rerun 2026-12-06: GROUP "Drop" AREA "F57" refused after F57 was redrawn).
            ("edb save: a new floor put into a group the file has is written on the run copy", """add_slabs|{"outlines":[[[300,300],[306,300],[306,305],[300,305]]],"stories":["LVL 02-TOC"],"section":"D600"};;assign_group_data|{"group":"Drop","objects":["LAST_AREA"]};;SAVE"""),
            // A point spring under a fixed base joint (every-button rerun 2026-12-06: joint 546 at Base with CPM-PS did not
            // read back); field 13 of the joint as ETABS saved edits2/28.
            ("edb save: a point spring given to a fixed base joint is written on the run copy", """define_spring|{"kind":"point","name":"CPM-PS","values":{"UX":1000,"UY":1000,"UZ":50000}};;SAVE;;assign_joint_data|{"objects":["546@Base"],"spring":"CPM-PS"};;SAVE"""),
            // A slab property whose modifiers are 1 but two (CPM-DROP of the every-button run): the 1s are the file's own.
            ("edb save: a slab property's modifiers with ones among them are written on the run copy", """define_shell_type|{"name":"CPM-DROP","kind":"slab","slab_type":"Drop","modeling":"ShellThick","thickness":0.3,"material":"C 50MPa","modifiers":{"M11MOD":0.25,"M22MOD":0.25}};;SAVE"""),
            ("edb save: a new diaphragm and pier label given to a floor and a wall in the same save are written on the run copy", """define_diaphragm|{"name":"CPM-D2","semi_rigid":true};;assign_diaphragm_data|{"objects":["F57@LVL 02-TOC"],"diaphragm":"CPM-D2"};;define_pier_spandrel|{"kind":"pier","name":"CPM-P1"};;assign_pier_spandrel_data|{"objects":["W29@ST-00-GF-TOC"],"pier":"CPM-P1"};;SAVE"""),
            // Auto Relabel All, then walls drawn in the same save: the new walls take labels the relabel took off the file's
            // walls (W259, W260 in the every-button test 2026-12-06), written once the relabel has freed them.
            ("edb save: walls drawn after a relabel, under labels the relabel freed, are written on the run copy", """add_stories|{"stories":[{"name":"CPM-Roof","height":3}]};;SAVE;;relabel_objects|{};;add_walls|{"lines":[[12,0,12,5],[20,0,20,5]],"stories":["CPM-Roof"],"section":"W300"};;SAVE"""),
            // A wall on a new story, an opening in it, the wall divided round it, then Auto Relabel All, in one save
            // (every-command test 2026-12-06 refused "new area A1 at CPM-Roof", the relabelled opening).
            ("edb save: a wall opening after Divide Walls for Openings and Auto Relabel All is written on the run copy", """add_stories|{"stories":[{"name":"CPM-Roof","height":3}]};;SAVE;;add_walls|{"lines":[[500,500,506,500]],"stories":["CPM-Roof"],"section":"W300"};;add_wall_openings|{"openings":[{"wall":"LAST_AREA","from":2,"sill":0.9,"width":1.5,"height":1.2}]};;divide_walls_for_openings|{"objects":["LAST_AREA"]};;relabel_objects|{};;SAVE"""),
            // Two trusses, each saved: the second's frames are copied from the first's released verticals, and take none of
            // their releases (every-button test 2026-12-06: C385 read back PINNED; D634 refused "has releases already").
            ("edb save: a second truss saved after a first one is written on the run copy", """add_template|{"kind":"2d_truss","type":"pratt","story":"ROOF-TOC","divisions":4,"length":2,"height":1.5,"chords":"D900","diagonals":"D900","verticals":"D900","x":990,"y":990,"angle":0};;SAVE;;add_template|{"kind":"2d_truss","type":"pratt","story":"ROOF-TOC","divisions":4,"length":2,"height":1.5,"chords":"D900","diagonals":"D900","verticals":"D900","x":1010,"y":990,"angle":0};;SAVE"""),
            // The Load Patterns and Load Cases forms' rows (EtabsFormRoundTrip), each with its pattern or case made first, as
            // the forms do (every-button test 2026-12-06 refused the Notional, Linear Static, Response Spectrum and Modal
            // Damping rows of CPM-NOTX, CPM-LS and CPM-RSE).
            ("edb save: a notional pattern's Auto Notional Loads row is written on the run copy", """add_load_pattern|{"name":"CPM-NOTX","type":"Notional","self_weight":0};;define_table_rows|{"table":"Load Pattern Definitions - Auto Notional Loads","name":"CPM-NOTX","rows":[{"BasePattern":"Dead","LoadRatio":"0.002","LoadDir":"Global X"}]};;SAVE"""),
            ("edb save: a linear static case's form row is written on the run copy", """define_load_case|{"name":"CPM-LS","type":"Linear Static","loads":[{"pattern":"Dead","factor":1.4}]};;define_table_rows|{"table":"Load Case Definitions - Linear Static","name":"CPM-LS","rows":[{"StiffType":"Preset P-Delta","LoadType":"Load Pattern","LoadName":"Dead","LoadSF":"1.4"}]};;SAVE"""),
            ("edb save: a response spectrum case's form rows and modal damping are written on the run copy", """define_function|{"name":"CPM-RSF","kind":"spectrum","points":[[0,0.5],[0.5,1],[1,0.6],[4,0.15]]};;define_load_case|{"name":"CPM-RSE","type":"Response Spectrum","modal_case":"Modal","modal_combo":"CQC","dir_combo":"SRSS","damping":0.05,"eccentricity":0.05,"loads":[{"accel":"U1","factor":9.80665,"function":"CPM-RSF"}]};;define_table_rows|{"table":"Load Case Definitions - Response Spectrum","name":"CPM-RSE","rows":[{"LoadName":"U1","Function":"CPM-RSF","TransAccSF":"9.80665","Angle":"0","ModalCase":"Modal","ModalCombo":"CQC","DirCombo":"SRSS","EccenRatio":"0.05"}]};;define_table_rows|{"table":"Load Case Definitions - Damping - Modal","name":"CPM-RSE","rows":[{"DampType":"Constant Damping","ConstDamp":"0.04"}]};;SAVE"""),
            // The rows of a case or pattern the model does not have (the every-button test's cascade: an earlier refusal put the
            // file's model back without the unsaved CPM-LS and CPM-NOTX): refused with the missing item named.
            ("edb save: form rows of a load case the model does not have are refused by name on the run copy", """define_table_rows|{"table":"Load Case Definitions - Linear Static","name":"CPM-LSX","rows":[{"StiffType":"Preset P-Delta","LoadType":"Load Pattern","LoadName":"Dead","LoadSF":"1.4"}]};;REFUSED|Linear Static rows (CPM-LSX) is not written into the .EDB: the model has no load case of that name""") })
        yield return (title, () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-scratch-" + Guid.NewGuid().ToString("N") + ".EDB");
            File.Copy(Path.Combine(big, "models", "run-copy.EDB"), work);
            var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
            engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
            var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, Path.GetTempPath(), engine);
        ctx.Offer(EtabsTools.All);
        ctx.Offer(ModelerTools.All);
        ctx.Offer(ProgramTools.Modeler);
        ctx.Offer(HandTools.All);
        ctx.Offer(TableTools.All);
        ctx.Offer(LateralTools.All);
        ctx.Offer(CaseTools.All);
        ctx.Offer(ModelTextTools.All);
        ctx.Offer(PropertyTools.All);
        ctx.Offer(StructureTools.All);
        ctx.Offer(ExtraTools.All);
        ctx.Offer(EditTools.All);
        ctx.Offer(DefineTools.All);
        ctx.Offer(EtabsDefineTools.All);
        ctx.Offer(DetailingTools.All);
        ctx.Offer(EtabsDesignTools.All);
            System.Text.Json.Nodes.JsonNode? last = null;
            foreach (var step in steps.Split(";;"))
            {
                var bar = step.IndexOf('|');
                // REFUSED|words: the save must be refused, its reason holding those words.
                if (step.TrimStart().StartsWith("REFUSED|", StringComparison.Ordinal))
                {
                    var words = step[(bar + 1)..];
                    try { engine.SaveIntoOpenedFile(); throw new Exception("saved, not refused: " + words); }
                    catch (Exception ex) when (!ex.Message.StartsWith("saved, not refused", StringComparison.Ordinal)) { if (!ex.Message.Contains(words, StringComparison.Ordinal)) throw new Exception("refused for another reason: " + ex.Message); }
                    continue;
                }
                if (step.Trim() == "SAVE") { var said = engine.SaveIntoOpenedFile() ?? ""; if (!said.StartsWith("Saved")) throw new Exception("not saved: " + said); continue; }
                // LAST_AREA: the first object the tool before gave back ("names"), as label@story.
                var args = step[(bar + 1)..];
                if (args.Contains("LAST_AREA") && last?["names"]?[0]?.GetValue<string>() is { } made) args = args.Replace("LAST_AREA", made);
                var got = ctx.Tool(step[..bar].Trim(), args);
                if (got?["names"] is not null || last is null) last = got;
            }
            if (ctx.Steps.FirstOrDefault(st => !st.Ok) is { } bad) throw new Exception(bad.Name + ": " + bad.Detail);
            File.Delete(work);
        });
    }
}
