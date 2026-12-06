using System.Text.Json.Nodes;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>
/// The second every-command run on Ahmed's run copy (Ahmed 2026-12-06: every Engine button and every option of it must be
/// reflected in the .EDB; "nothing to write" is no pass). The field steps of the first run never call 19 ETABS commands and
/// try 27 with one set of options only, with inputs made for the small field-test model; here each of them, option by
/// option, runs on the run copy with the run copy's own stories and objects, and is saved: WRITTEN when the save wrote the
/// change, FAILED when the tool or the save refused, when the change was saved with nothing written (silent drop), or when
/// the input changed nothing (the case did not test the command). Only reinforcement detailing is skipped.
/// CPM_BIG_TEST and CPM_EVERY_OPTION=<report folder> (every-option-live.txt, every-option.md).
/// </summary>
static class EdbEveryOptionTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is not { Length: > 0 } big) yield break;
        if (Environment.GetEnvironmentVariable("CPM_EVERY_OPTION") is not { Length: > 0 } report) yield break;
        yield return ("edb save: every option of the commands the field steps leave out, on the run copy", () => Run(big, report));
    }

    // Each case: its name (command and option) and its steps, "tool|json" separated by ";;". "=>V" after a step keeps the
    // tool's names[0] as {V} and names[1] as {V2}; {BEAM:story}, {BEAM2:story}, {COL:story}, {FLOOR:story}, {WALL:story},
    // {JOINT:story} are run-copy objects; {LOADEDBEAM}, {LOADEDFLOOR}, {LOADEDJOINT} carry loads.
    private static readonly (string Name, string Steps)[] Cases =
    [
        ("add_grids X", """add_grids|{"grids":[{"label":"CPM-GX","direction":"X","coordinate":995}]}"""),
        ("add_grids Y", """add_grids|{"grids":[{"label":"CPM-GY","direction":"Y","coordinate":995}]}"""),
        ("add_joints", """add_joints|{"points":[[995,995]],"stories":["LVL 03-TOC"]}"""),
        ("add_stories two at once", """add_stories|{"stories":[{"name":"CPM-S1","height":3},{"name":"CPM-S2","height":3.5}]}"""),
        ("add_columns on the run copy's stories", """add_columns|{"points":[[1000,1000],[1004,1000]],"stories":["LVL 03-TOC","LVL 04-TOC"],"section":"D900"}"""),
        ("add_beams on the run copy's stories", """add_beams|{"lines":[[1000,1000,1004,1000]],"stories":["LVL 03-TOC"],"section":"D900"}"""),
        ("add_walls on the run copy's stories", """add_walls|{"lines":[[1000,1010,1004,1010]],"stories":["LVL 03-TOC"],"section":"W300"}"""),
        ("add_braces", """add_braces|{"braces":[[1000,1020,1004,1020]],"stories":["LVL 03-TOC"],"section":"D900"}"""),
        ("add_slabs three corners", """add_slabs|{"outlines":[[[1000,1030],[1004,1030],[1000,1034]]],"stories":["LVL 03-TOC"],"section":"S250"}"""),
        ("add_slabs five corners", """add_slabs|{"outlines":[[[1010,1030],[1014,1030],[1015,1032],[1014,1034],[1010,1034]]],"stories":["LVL 03-TOC"],"section":"S250"}"""),
        ("add_wall_openings in another wall", """add_wall_openings|{"openings":[{"wall":"{WALL:LVL 01-TOC}","from":0.3,"sill":0.3,"width":0.8,"height":1.2}]}"""),
        ("align_joints x", """add_joints|{"points":[[1040,1040]],"stories":["LVL 03-TOC"]};;align_joints|{"mode":"x","joints":[[1040,1040,"LVL 03-TOC"]],"value":1041}"""),
        ("align_joints y", """add_joints|{"points":[[1050,1050]],"stories":["LVL 03-TOC"]};;align_joints|{"mode":"y","joints":[[1050,1050,"LVL 03-TOC"]],"value":1051}"""),
        ("align_joints extend", """add_beams|{"lines":[[1060,1060,1064,1060]],"stories":["LVL 03-TOC"],"section":"D900"}=>A;;add_beams|{"lines":[[1066,1058,1066,1062]],"stories":["LVL 03-TOC"],"section":"D900"}=>B;;align_joints|{"mode":"extend","objects":["{A}"],"boundary":"{B}"}"""),
        ("align_joints trim", """add_beams|{"lines":[[1070,1070,1078,1070]],"stories":["LVL 03-TOC"],"section":"D900"}=>A;;add_beams|{"lines":[[1076,1068,1076,1072]],"stories":["LVL 03-TOC"],"section":"D900"}=>B;;align_joints|{"mode":"trim","objects":["{A}"],"boundary":"{B}"}"""),
        ("assign_diaphragm_data joints", """define_diaphragm|{"name":"CPM-DJ","semi_rigid":false};;assign_diaphragm_data|{"objects":["{JOINT:LVL 03-TOC}"],"joints":true,"diaphragm":"CPM-DJ"}"""),
        ("assign_group_data joints", """define_group|{"name":"CPM-G1","color":"Red"};;assign_group_data|{"group":"CPM-G1","objects":["{JOINT:LVL 03-TOC}"],"joints":true}"""),
        ("assign_group_data remove", """define_group|{"name":"CPM-G2","color":"Red"};;assign_group_data|{"group":"CPM-G2","objects":["{BEAM:LVL 03-TOC}","{BEAM2:LVL 03-TOC}"]};;SAVE;;assign_group_data|{"group":"CPM-G2","objects":["{BEAM:LVL 03-TOC}"],"remove":true}"""),
        ("assign_group_data replace", """define_group|{"name":"CPM-G3","color":"Red"};;assign_group_data|{"group":"CPM-G3","objects":["{BEAM:LVL 03-TOC}"]};;SAVE;;assign_group_data|{"group":"CPM-G3","objects":["{COL:LVL 03-TOC}"],"replace":true}"""),
        ("assign_shell_load_set", """assign_shell_load_set|{"objects":["{FLOOR:LVL 03-TOC}"],"set":"Inaccessible Roof"}"""),
        ("define_hyperstatic_case", """define_hyperstatic_case|{"name":"CPM-HYP","base_case":"Dead","scale":1}"""),
        ("define_lane", """define_lane|{"name":"CPM-LANE","frames":["{BEAM:LVL 03-TOC}"],"offset":0,"width":3}"""),
        ("define_moving_case", """define_lane|{"name":"CPM-LANE2","frames":["{BEAM:LVL 03-TOC}"],"offset":0,"width":3};;define_moving_case|{"name":"CPM-MOV","assignments":[{"lanes":["CPM-LANE2"],"scale":1,"min_loaded":1,"max_loaded":1}]}"""),
        ("define_mass_source vertical, not lumped", """define_mass_source|{"name":"CPM-MS1","vertical":true,"lump":false}"""),
        ("define_mass_source from loads, no elements", """define_mass_source|{"name":"CPM-MS2","elements":false,"added_mass":false,"loads":[{"pattern":"Dead","factor":1}]}"""),
        ("define_mass_source moved centroid", """define_mass_source|{"name":"CPM-MS3","move":true,"move_x":0.05,"move_y":0.05}"""),
        ("define_pdelta none", """define_pdelta|{"method":"none"}"""),
        ("define_pdelta non-iterative", """define_pdelta|{"method":"non-iterative"}"""),
        ("define_pdelta iterative", """define_pdelta|{"method":"iterative","loads":[{"pattern":"Dead","factor":1.2}],"iterations":5,"tolerance":0.001}"""),
        ("define_pier_spandrel spandrel", """define_pier_spandrel|{"kind":"spandrel","name":"CPM-SP1"}"""),
        ("define_pier_spandrel multistory spandrel", """define_pier_spandrel|{"kind":"spandrel","name":"CPM-SP2","multistory":true}"""),
        ("define_pier_spandrel rename", """define_pier_spandrel|{"kind":"pier","name":"CPM-P9"};;SAVE;;define_pier_spandrel|{"kind":"pier","name":"CPM-P10","was":"CPM-P9"}"""),
        ("define_pier_spandrel delete", """define_pier_spandrel|{"kind":"pier","name":"CPM-P11"};;SAVE;;define_pier_spandrel|{"kind":"pier","name":"CPM-P11","delete":true}"""),
        ("define_section_cut analysis", """define_group|{"name":"CPM-SCG","color":"Red"};;assign_group_data|{"group":"CPM-SCG","objects":["{BEAM:LVL 03-TOC}"]};;define_section_cut|{"name":"CPM-SC1","group":"CPM-SCG","result_type":"Analysis"}"""),
        ("define_section_cut design at a user location", """define_group|{"name":"CPM-SCG2","color":"Red"};;assign_group_data|{"group":"CPM-SCG2","objects":["{BEAM:LVL 03-TOC}"]};;define_section_cut|{"name":"CPM-SC2","group":"CPM-SCG2","result_type":"Design","user_location":true,"x":1,"y":2,"z":3,"rot_z":30}"""),
        ("define_section_cut delete", """define_group|{"name":"CPM-SCG3","color":"Red"};;assign_group_data|{"group":"CPM-SCG3","objects":["{BEAM:LVL 03-TOC}"]};;define_section_cut|{"name":"CPM-SC3","group":"CPM-SCG3"};;SAVE;;define_section_cut|{"name":"CPM-SC3","delete":true}"""),
        ("define_stories rename, master, similar, splice, colour", "STORIES"),
        ("frame_section_to_sd copy", """frame_section_to_sd|{"name":"D900","convert":false}"""),
        ("frame_section_to_sd convert", """add_section|{"name":"CPM-SDC","kind":"beam","depth":0.6,"width":0.3,"material":"C 50MPa"};;SAVE;;frame_section_to_sd|{"name":"CPM-SDC","convert":true}"""),
        ("join_frames", """add_beams|{"lines":[[1080,1080,1084,1080],[1084,1080,1088,1080]],"stories":["LVL 03-TOC"],"section":"D900"}=>J;;SAVE;;join_frames|{"objects":["{J}","{J2}"]}"""),
        ("merge_joints", """add_joints|{"points":[[1090,1090],[1090.001,1090]],"stories":["LVL 03-TOC"]}=>P;;merge_joints|{"joints":["{P:point}","{P2:point}"],"tolerance":0.01}"""),
        ("move_objects in plan", """add_beams|{"lines":[[1100,1100,1104,1100]],"stories":["LVL 03-TOC"],"section":"D900"}=>M;;SAVE;;move_objects|{"objects":["{M}"],"dx":1,"dy":2}"""),
        ("move_objects up a story", """add_beams|{"lines":[[1110,1110,1114,1110]],"stories":["LVL 03-TOC"],"section":"D900"}=>M;;SAVE;;move_objects|{"objects":["{M}"],"dz":{DZ:LVL 03-TOC:LVL 04-TOC}}"""),
        ("paste_object_loads frame", """paste_object_loads|{"from":"{LOADEDBEAM}","objects":["{BEAM2:LVL 03-TOC}"],"types":["UNIFF"]}"""),
        ("paste_object_loads shell", """paste_object_loads|{"from":"{LOADEDFLOOR}","objects":["{FLOOR2:LVL 03-TOC}"],"types":["UNIFF"]}"""),
        ("paste_object_loads joint", """paste_object_loads|{"from":"{LOADEDJOINT}","objects":["{JOINT:LVL 03-TOC}"],"types":["FORCE"]}"""),
        ("replace_floors one into two", """replace_floors|{"objects":["{FLOOR:LVL 04-TOC}"],"outlines":"{SPLIT:LVL 04-TOC}"}"""),
        ("reshape_object beam end", """add_beams|{"lines":[[1120,1120,1124,1120]],"stories":["LVL 03-TOC"],"section":"D900"}=>R;;SAVE;;reshape_object|{"object":"{R}","from":[1124,1120],"to":[1125,1121]}"""),
        ("reshape_object floor corner", """add_slabs|{"outlines":[[[1130,1130],[1134,1130],[1134,1134],[1130,1134]]],"stories":["LVL 03-TOC"],"section":"S250"}=>R;;SAVE;;reshape_object|{"object":"{R}","from":[1134,1134],"to":[1135,1135]}"""),
        ("reshape_object wall end", """add_walls|{"lines":[[1140,1140,1144,1140]],"stories":["LVL 03-TOC"],"section":"W300"}=>R;;SAVE;;reshape_object|{"object":"{R}","from":[1144,1140],"to":[1145,1140]}"""),
        ("reverse_frames", """reverse_frames|{"objects":["{BEAM:LVL 05-TOC}"]}"""),
        ("add_links in plan", """add_links|{"links":[[1150,1150,1152,1150]],"stories":["LVL 03-TOC"],"property":"Link1"}"""),
        ("add_links in space, turned", """add_links|{"links":[[1160,1160,{Z:LVL 02-TOC},1160,1160,{Z:LVL 03-TOC}]],"property":"Link1","angle":30}"""),
        ("assign_links property and angle", """add_links|{"links":[[1170,1170,1172,1170]],"stories":["LVL 03-TOC"],"property":"Link1"}=>K;;SAVE;;assign_links|{"links":["{K}"],"angle":45}"""),
        ("edit_links reverse", """add_links|{"links":[[1180,1180,1182,1180]],"stories":["LVL 03-TOC"],"property":"Link1"}=>K;;SAVE;;edit_links|{"links":["{K}"],"action":"reverse"}"""),
        ("edit_links divide", """add_links|{"links":[[1190,1190,1194,1190]],"stories":["LVL 03-TOC"],"property":"Link1"}=>K;;SAVE;;edit_links|{"links":["{K}"],"action":"divide","parts":2}"""),
        ("edit_links delete", """add_links|{"links":[[1200,1200,1202,1200]],"stories":["LVL 03-TOC"],"property":"Link1"}=>K;;SAVE;;edit_links|{"links":["{K}"],"action":"delete"}"""),
        ("add_wall_stack straight", """add_wall_stack|{"shape":"straight","at":[1300,1300],"bottom_story":"LVL 01-TOC","top_story":"LVL 03-TOC"}"""),
        ("add_wall_stack L turned", """add_wall_stack|{"shape":"L","at":[1320,1300],"angle":90,"bottom_story":"LVL 01-TOC","top_story":"LVL 03-TOC"}"""),
        ("add_wall_stack C mirrored", """add_wall_stack|{"shape":"C","at":[1340,1300],"bottom_story":"LVL 01-TOC","top_story":"LVL 03-TOC","mirror2":true}"""),
        ("add_wall_stack opening", """add_wall_stack|{"shape":"opening","at":[1360,1300],"bottom_story":"LVL 01-TOC","top_story":"LVL 03-TOC"}"""),
        ("add_wall_stack single cell", """add_wall_stack|{"shape":"single-cell","at":[1380,1300],"bottom_story":"LVL 01-TOC","top_story":"LVL 03-TOC"}"""),
        ("add_dimension_lines", """add_dimension_lines|{"lines":[[0,0,10,0]],"offset":1}"""),
        ("delete_dimension_lines", """add_dimension_lines|{"lines":[[0,5,10,5]],"offset":1};;SAVE;;delete_dimension_lines|{"numbers":[1]}"""),
        ("add_areas_between_lines", """add_beams|{"lines":[[1400,1400,1404,1400],[1400,1402,1404,1402]],"stories":["LVL 03-TOC"],"section":"D900"}=>L;;SAVE;;add_areas_between_lines|{"frames":["{L}","{L2}"],"section":"S250"}"""),
        ("auto_draw_cladding floors", """auto_draw_cladding|{"use":"floors","selected":["{FLOOR:LVL 03-TOC}"]}"""),
        ("auto_draw_cladding beams", """auto_draw_cladding|{"use":"beams","selected":["{BEAM:LVL 03-TOC}"]}"""),
        ("auto_draw_cladding columns", """auto_draw_cladding|{"use":"columns","selected":["{COL:LVL 03-TOC}"]}"""),
        ("quick_area_around_point", """quick_area_around_point|{"at":[1420,1420],"x":2,"y":3,"stories":["LVL 03-TOC"],"section":"S250"}"""),
        ("quick_area_around_point turned, no section", """quick_area_around_point|{"at":[1430,1430],"x":2,"y":3,"angle":30,"stories":["LVL 03-TOC"],"section":"None"}"""),
        ("general_reference_line", """general_reference_line|{"name":"CPM-RL","points":[[0,0],[10,10],[20,0]]}"""),
        ("set_reference_geometry points and planes", """set_reference_geometry|{"points":[{"x":1,"y":2,"visible":true}],"planes":[{"z":5,"label":"CPM-PL","visible":true}]}"""),
        ("set_developed_elevation", """set_developed_elevation|{"name":"CPM-DEV","points":[[0,0],[10,0],[10,10]]}"""),
        ("set_developed_elevation delete", """set_developed_elevation|{"name":"CPM-DEV2","points":[[0,0],[10,0]]};;SAVE;;set_developed_elevation|{"name":"CPM-DEV2","delete":true}"""),
        ("set_curve circular beam", """add_beams|{"lines":[[1440,1440,1448,1440]],"stories":["LVL 03-TOC"],"section":"D900"}=>C;;SAVE;;set_curve|{"object":"{C}","type":"Circular Curve","through":[[1444,1442]]}"""),
        ("set_curve spline beam", """add_beams|{"lines":[[1450,1450,1458,1450]],"stories":["LVL 03-TOC"],"section":"D900"}=>C;;SAVE;;set_curve|{"object":"{C}","type":"Spline Curve","through":[[1452,1451],[1456,1451]],"tension":0.5}"""),
        ("set_curve floor edge", """add_slabs|{"outlines":[[[1460,1460],[1468,1460],[1468,1466],[1460,1466]]],"stories":["LVL 03-TOC"],"section":"S250"}=>C;;SAVE;;set_curve|{"object":"{C}","edge":1,"type":"Circular Curve","through":[[1464,1459]]}"""),
        ("set_curve wall", """add_walls|{"lines":[[1470,1470,1478,1470]],"stories":["LVL 03-TOC"],"section":"W300"}=>C;;SAVE;;set_curve|{"object":"{C}","type":"Circular Curve","through":[[1474,1472]]}"""),
        ("user_mesh merge", """add_slabs|{"outlines":[[[1480,1480],[1484,1480],[1484,1484],[1480,1484]],[[1484,1480],[1488,1480],[1488,1484],[1484,1484]]],"stories":["LVL 03-TOC"],"section":"S250"}=>U;;SAVE;;user_mesh|{"action":"merge","objects":["{U}","{U2}"]}"""),
        ("user_mesh explode", """add_slabs|{"outlines":[[[1490,1490],[1494,1490],[1494,1494],[1490,1494]],[[1494,1490],[1498,1490],[1498,1494],[1494,1494]]],"stories":["LVL 03-TOC"],"section":"S250"}=>U;;user_mesh|{"action":"merge","objects":["{U}","{U2}"]}=>V;;SAVE;;user_mesh|{"action":"explode","objects":["{V}"]}"""),
        ("user_mesh remove", """add_slabs|{"outlines":[[[1500,1500],[1504,1500],[1504,1504],[1500,1504]],[[1504,1500],[1508,1500],[1508,1504],[1504,1504]]],"stories":["LVL 03-TOC"],"section":"S250"}=>U;;user_mesh|{"action":"merge","objects":["{U}","{U2}"]}=>V;;SAVE;;user_mesh|{"action":"remove","objects":["{V}"]}"""),
        ("reverse_objects area, global", """reverse_objects|{"kind":"area","objects":["{FLOOR2:LVL 04-TOC}"]}"""),
        ("reverse_objects area, local", """reverse_objects|{"kind":"area","objects":["{FLOOR2:LVL 05-TOC}"],"keep":"local"}"""),
        ("convert_combo_to_nonlinear existing combination", """convert_combo_to_nonlinear|{"name":"1.2DL+0.5LL"}"""),
        ("define_e2k_item", """define_e2k_item|{"section":"GROUPS","name":"CPM-E2K","lines":["GROUP  \"CPM-E2K\"  COLOR \"Red\""]}"""),
        ("set_live_load_reduction None", """set_live_load_reduction|{"method":"None"}"""),
        ("set_live_load_reduction Code", """set_live_load_reduction|{"method":"Code","code":"ASCE 7-16"}"""),
        ("set_live_load_reduction User", """set_live_load_reduction|{"method":"User","rate":0.0086,"min_area":14,"default_min":false,"single":0.5,"multiple":0.4,"all_forces":true}"""),
        ("set_live_load_reduction Stories", """set_live_load_reduction|{"method":"Stories","stories":[[1,1],[2,0.9],[3,0.8]]}"""),
        ("set_live_load_reduction Curves", """set_live_load_reduction|{"method":"Curves","curves":[{"dl_ll":1,"points":[[0,1],[100,0.6]]}]}"""),
        ("set_connection_preferences code", """set_connection_preferences|{"code":"AISC 360-16"}"""),
    ];

    private static void Run(string big, string report)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-every-option-" + Guid.NewGuid().ToString("N") + ".EDB");
        File.Copy(Path.Combine(big, "models", "run-copy.EDB"), work);
        var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
        string Text()
                {
                    // The whole Engine model, as the Engine saves it (every table it holds), detailing rules aside.
                    var kept = engine.Model.Kept; List<Dictionary<string, string>>? rules = null;
                    if (kept is not null && kept.Remove(CsiProMax.Assistant.Tools.DetailingTools.KeptName, out var r)) rules = r;
                    try { return CsiProMax.Model.ModelFile.ToJson(engine.Model).Replace("},", "},\n"); }
                    finally { if (rules is not null) kept![CsiProMax.Assistant.Tools.DetailingTools.KeptName] = rules; }
                }
        void Reload() => engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
        Reload();
        var folder = Path.Combine(Path.GetTempPath(), "cpm-every-option-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
        foreach (var tools in new[] { EtabsTools.All, ModelerTools.All, ProgramTools.Modeler, HandTools.All, TableTools.All, LateralTools.All, CaseTools.All, ModelTextTools.All, PropertyTools.All, StructureTools.All, ExtraTools.All, EditTools.All, DefineTools.All, EtabsDefineTools.All, EtabsDesignTools.All, EtabsObjectTools.All })
            ctx.Offer(tools);
        Directory.CreateDirectory(report);
        var live = Path.Combine(report, "every-option-live.txt");
        File.WriteAllText(live, "");
        var rows = new List<(string Case, string Outcome, string Detail)>();
        void Row(string c, string o, string d) { rows.Add((c, o, d)); File.AppendAllText(live, $"{c}\t{o}\t{d.Replace('\n', ' ')}\n"); }
        foreach (var (name, steps) in Cases)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var before = Text();
            var vars = new Dictionary<string, string>();
            try
            {
                var list = steps == "STORIES" ? new[] { StoriesStep(engine.Model) } : steps.Split(";;");
                foreach (var raw in list)
                {
                    var step = raw.Trim();
                    if (step == "SAVE") { engine.SaveIntoOpenedFile(); before = Text(); continue; }
                    var keep = step.LastIndexOf("}=>", StringComparison.Ordinal) is var k and > 0 ? step[(k + 3)..] : null;
                    if (keep is not null) step = step[..(step.Length - keep.Length - 2)];
                    var bar = step.IndexOf('|');
                    var args = Fill(step[(bar + 1)..], engine.Model, vars);
                    var answer = ctx.Call(step[..bar], args);
                    if (keep is not null)
                    {
                        var names = answer["names"]?.AsArray().Select(n => n!.GetValue<string>()).ToList() ?? [];
                        if (names.Count > 0) vars[keep] = names[0];
                        if (names.Count > 1) vars[keep + "2"] = names[1];
                    }
                }
                var now = Text();
                if (now == before) { Row(name, "FAILED", $"not tested: the input changed nothing in the Engine model ({watch.Elapsed.TotalSeconds:0.0} s)"); continue; }
                var said = engine.SaveIntoOpenedFile() ?? "";
                if (said.Contains("already holds")) Row(name, "FAILED", $"silent drop: the Engine model changed but nothing was written into the .EDB ({watch.Elapsed.TotalSeconds:0.0} s)");
                else Row(name, "WRITTEN", $"{said} ({watch.Elapsed.TotalSeconds:0.0} s)");
            }
            catch (Exception ex)
            {
                Row(name, "FAILED", "refused: " + ex.Message);
                Reload();
            }
        }
        var md = new System.Text.StringBuilder("# Every option on the run copy's .EDB\n\n| Command and option | Outcome | Detail |\n| --- | --- | --- |\n");
        foreach (var (c, o, d) in rows) md.Append($"| {c} | {o} | {d.Replace("|", "/").Replace('\n', ' ')} |\n");
        md.Append($"\nWritten {rows.Count(r => r.Outcome == "WRITTEN")}, failed {rows.Count(r => r.Outcome == "FAILED")}.\n");
        File.WriteAllText(Path.Combine(report, "every-option.md"), md.ToString());
        Directory.Delete(folder, true);
        File.Delete(work);
    }

    // Every story kept, with the top story renamed and coloured, LVL 05-TOC a master story, LVL 04-TOC similar to it and
    // LVL 03-TOC a splice story: one define_stories call with each of its options.
    private static string StoriesStep(StructuralModel m)
    {
        var stories = new JsonArray();
        foreach (var s in m.Stories.Skip(1))
        {
            var o = new JsonObject { ["name"] = s.Name == "ROOF-TOC" ? "CPM-ROOF" : s.Name, ["height"] = s.Height, ["was"] = s.Name };
            if (s.Name == "ROOF-TOC") o["color"] = "#ff8000";
            if (s.Name == "LVL 05-TOC") o["master"] = true;
            if (s.Name == "LVL 04-TOC") o["similar_to"] = "LVL 05-TOC";
            if (s.Name == "LVL 03-TOC") { o["splice"] = true; o["splice_height"] = 1; }
            stories.Add(o);
        }
        return "define_stories|" + new JsonObject { ["stories"] = stories }.ToJsonString();
    }

    private static string Fill(string args, StructuralModel m, Dictionary<string, string> vars)
    {
        foreach (var (k, v) in vars) args = args.Replace("{" + k + ":point}", v.Split('@')[0]).Replace("{" + k + "}", v);
        return System.Text.RegularExpressions.Regex.Replace(args, @"""?\{([A-Z]+2?|[A-Z]+):?([^}]*)\}""?", match =>
        {
            var key = match.Groups[1].Value; var story = match.Groups[2].Value;
            var quoted = match.Value.StartsWith('"');
            string Q(string s) => quoted ? System.Text.Json.JsonSerializer.Serialize(s) : s;
            List<string> Lines(LineKind kind) => m.LineAssigns.Where(a => a.Story == story).Select(a => a.Label)
                .Where(l => m.Lines.FirstOrDefault(o => o.Label == l)?.Kind == kind).Take(2).ToList();
            List<string> Areas(AreaKind kind) => m.AreaAssigns.Where(a => a.Story == story).Select(a => a.Label)
                .Where(l => m.Areas.FirstOrDefault(o => o.Label == l)?.Kind == kind && m.Areas.First(o => o.Label == l).PointNames.Count == 4).Take(2).ToList();
            double Z(string s) { var top = 0.0; foreach (var st in m.Stories) { top = st == m.Stories[0] ? st.Elevation : top + st.Height; if (st.Name == s) return top; } throw new Exception("no story " + s); }
            return key switch
            {
                "BEAM" => Q(Lines(LineKind.Beam)[0] + "@" + story),
                "BEAM2" => Q(Lines(LineKind.Beam)[1] + "@" + story),
                "COL" => Q(Lines(LineKind.Column)[0] + "@" + story),
                "FLOOR" => Q(Areas(AreaKind.Floor)[0] + "@" + story),
                "FLOOR2" => Q(Areas(AreaKind.Floor)[1] + "@" + story),
                "WALL" => Q(Areas(AreaKind.Wall)[0] + "@" + story),
                "JOINT" => Q(m.Lines.First(o => o.Label == Lines(LineKind.Beam)[0]).PointI + "@" + story),
                "LOADEDBEAM" => Q(m.LineLoads.First(l => l.Tokens.Contains("UNIFF")).Object + "@" + m.LineLoads.First(l => l.Tokens.Contains("UNIFF")).Story),
                "LOADEDFLOOR" => Q(m.AreaLoads.First(l => l.Tokens.Contains("UNIFF")).Object + "@" + m.AreaLoads.First(l => l.Tokens.Contains("UNIFF")).Story),
                "LOADEDJOINT" => Q(m.PointLoads.First().Object + "@" + m.PointLoads.First().Story),
                "Z" => Z(story).ToString(System.Globalization.CultureInfo.InvariantCulture),
                "DZ" => (Z(story.Split(':')[1]) - Z(story.Split(':')[0])).ToString(System.Globalization.CultureInfo.InvariantCulture),
                "SPLIT" => Split(m, story),
                _ => match.Value,
            };
        });
    }

    // The first four-corner floor of the story cut in two along its first edge's middle.
    private static string Split(StructuralModel m, string story)
    {
        var label = m.AreaAssigns.Where(a => a.Story == story).Select(a => a.Label).First(l => m.Areas.FirstOrDefault(o => o.Label == l) is { Kind: AreaKind.Floor, PointNames.Count: 4 });
        var p = m.Areas.First(o => o.Label == label).PointNames.Select(n => m.Points.First(q => q.Name == n)).ToList();
        string P(double x, double y) => $"[{x.ToString(System.Globalization.CultureInfo.InvariantCulture)},{y.ToString(System.Globalization.CultureInfo.InvariantCulture)}]";
        var a = ((p[0].X + p[1].X) / 2, (p[0].Y + p[1].Y) / 2); var b = ((p[2].X + p[3].X) / 2, (p[2].Y + p[3].Y) / 2);
        return $"[[{P(p[0].X, p[0].Y)},{P(a.Item1, a.Item2)},{P(b.Item1, b.Item2)},{P(p[3].X, p[3].Y)}],[{P(a.Item1, a.Item2)},{P(p[1].X, p[1].Y)},{P(p[2].X, p[2].Y)},{P(b.Item1, b.Item2)}]]";
    }
}
