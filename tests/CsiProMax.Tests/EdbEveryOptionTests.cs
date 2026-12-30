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
        ("define_hyperstatic_case", """add_load_pattern|{"name":"CPM-PT9","type":"Prestress-Final","self_weight":0};;SAVE;;define_hyperstatic_case|{"name":"CPM-HYP","base_case":"CPM-PT9","scale":1}"""),
        // Lanes and moving cases are SAP2000's; on an ETABS model the Engine says no, as ETABS has none.
        ("define_lane refused on an ETABS model", """REFUSED|define_lane|{"name":"CPM-LANE","frames":["{BEAM:LVL 03-TOC}"],"offset":0,"width":3}|SAP2000's"""),
        ("define_mass_source vertical, not lumped", """define_mass_source|{"name":"CPM-MS1","vertical":true,"lump":false}"""),
        ("define_mass_source from loads, no elements", """define_mass_source|{"name":"CPM-MS2","elements":false,"added_mass":false,"loads":[{"pattern":"Dead","factor":1}]}"""),
        ("define_mass_source add a second source, made default", """define_mass_source|{"name":"CPM-MS4","add":true,"default":true,"vertical":true}"""),
        ("define_grid_system add", """define_grid_system|{"name":"CPM-GS","origin_x":10,"origin_y":5,"rotation":30,"grids":[{"label":"A","direction":"X","coordinate":0},{"label":"1","direction":"Y","coordinate":0}]}"""),
        // File > Import > .DXF File of Floor Plan / 3D Model, as FP1 and 3D1 (ETABS 23.2 Ultimate, 2026-12-14, on VD02): cpm-test.dxf's
        // y = 0 line and its closed 6 x 5 polyline, at Story2 (6 m in the Engine's model) and at the base.
        ("add_dxf_model plan", """add_dxf_model|{"kind":"plan","frames":[[0,0,{DXFZ},6,0,{DXFZ}]],"areas":[[[0,0,{DXFZ}],[6,0,{DXFZ}],[6,5,{DXFZ}],[0,5,{DXFZ}]]],"beam":"A-LatBm","column":"A-LatCol","brace":"A-LatCol","floor":"Deck1"}"""),
        ("add_dxf_model 3d", """add_dxf_model|{"kind":"3d","frames":[[0,0,{BASEZ},6,0,{BASEZ}]],"areas":[[[0,0,{BASEZ}],[6,0,{BASEZ}],[6,5,{BASEZ}],[0,5,{BASEZ}]]],"beam":"A-LatBm","column":"A-LatCol","brace":"A-LatCol","floor":"Deck1","wall":"Wall1"}"""),
        ("define_mass_source moved centroid", """define_mass_source|{"name":"CPM-MS3","move":true,"move_x":0.05,"move_y":0.05}"""),
        // From another method first, so "none" changes the model whatever the model had (the small sample has none already).
        ("define_pdelta none", """define_pdelta|{"method":"non-iterative"};;SAVE;;define_pdelta|{"method":"none"}"""),
        ("define_pdelta non-iterative", """define_pdelta|{"method":"non-iterative"}"""),
        // Define > Load Cases' arrows (E6 of 2026-12-14): two new cases swapped, every place that names them moving too.
        ("order_load_cases", """add_load_pattern|{"name":"CPM-O1","type":"Dead","self_weight":0};;add_load_pattern|{"name":"CPM-O2","type":"Live","self_weight":0};;SAVE;;order_load_cases|{"order":["CPM-O2","CPM-O1"]}"""),
        ("set_project_information", """set_project_information|{"fields":{"Client Name":"CPM client","Project Name":"CPM project","Engineer":"CPM eng","Model Description":"CPM desc","Company Name":"CPM company"}}"""),
        ("set_comments_and_log", """set_comments_and_log|{"text":"CPM log check\nsecond line"}"""),
        ("define_pdelta iterative", """define_pdelta|{"method":"iterative","loads":[{"pattern":"Dead","factor":1.2}],"iterations":5,"tolerance":0.001}"""),
        ("define_pier_spandrel spandrel", """define_pier_spandrel|{"kind":"spandrel","name":"CPM-SP1"}"""),
        ("define_pier_spandrel multistory spandrel", """define_pier_spandrel|{"kind":"spandrel","name":"CPM-SP2","multistory":true}"""),
        ("define_pier_spandrel rename", """define_pier_spandrel|{"kind":"pier","name":"CPM-P9"};;SAVE;;define_pier_spandrel|{"kind":"pier","name":"CPM-P10","was":"CPM-P9"}"""),
        ("define_pier_spandrel delete", """define_pier_spandrel|{"kind":"pier","name":"CPM-P11"};;SAVE;;define_pier_spandrel|{"kind":"pier","name":"CPM-P11","delete":true}"""),
        ("define_section_cut analysis", """define_group|{"name":"CPM-SCG","color":"Red"};;assign_group_data|{"group":"CPM-SCG","objects":["{BEAM:LVL 03-TOC}"]};;define_section_cut|{"name":"CPM-SC1","group":"CPM-SCG","result_type":"Analysis"}"""),
        ("define_section_cut design at a user location", """define_group|{"name":"CPM-SCG2","color":"Red"};;assign_group_data|{"group":"CPM-SCG2","objects":["{BEAM:LVL 03-TOC}"]};;define_section_cut|{"name":"CPM-SC2","group":"CPM-SCG2","result_type":"Design","user_location":true,"x":1,"y":2,"z":3,"rot_z":30}"""),
        ("define_section_cut delete", """define_group|{"name":"CPM-SCG3","color":"Red"};;assign_group_data|{"group":"CPM-SCG3","objects":["{BEAM:LVL 03-TOC}"]};;define_section_cut|{"name":"CPM-SC3","group":"CPM-SCG3"};;SAVE;;define_section_cut|{"name":"CPM-SC3","delete":true}"""),
        // One option a case (Ehab 2026-12-07): the rename (S03) and master and similar stories (00-base's fields) are
        // written; a splice story (E1 of 2026-12-14) and a story's colour (S01) are written too.
        ("define_stories rename", "STORIES:rename"),
        ("define_stories master and similar", "STORIES:master"),
        ("define_stories splice", "STORIES:splice"),
        ("define_stories colour", "STORIES:color"),
        ("frame_section_to_sd copy", """frame_section_to_sd|{"name":"D900","convert":false}"""),
        ("frame_section_to_sd convert", """add_section|{"name":"CPM-SDC","kind":"beam","depth":0.6,"width":0.3,"material":"C 50MPa"};;SAVE;;frame_section_to_sd|{"name":"CPM-SDC","convert":true}"""),
        ("join_frames", """add_beams|{"lines":[[1080,1080,1084,1080],[1084,1080,1088,1080]],"stories":["LVL 03-TOC"],"section":"D900"}=>J;;SAVE;;join_frames|{"objects":["{J}","{J2}"]}"""),
        ("merge_joints", """add_joints|{"points":[[1090,1090],[1090.001,1090]],"stories":["LVL 03-TOC"]}=>P;;merge_joints|{"joints":["{P:point}","{P2:point}"],"tolerance":0.01}"""),
        ("move_objects in plan", """add_beams|{"lines":[[1100,1100,1104,1100]],"stories":["LVL 03-TOC"],"section":"D900"}=>M;;SAVE;;move_objects|{"objects":["{M}"],"dx":1,"dy":2}"""),
        ("move_objects up a story", """add_beams|{"lines":[[1110,1110,1114,1110]],"stories":["LVL 02-TOC"],"section":"D900"}=>M;;SAVE;;move_objects|{"objects":["{M}"],"dz":{DZ:LVL 02-TOC:LVL 03-TOC}}"""),
        ("paste_object_loads frame", """paste_object_loads|{"from":"{LOADEDBEAM}","objects":["{BEAM2:LVL 03-TOC}"],"types":["UNIFF"]}"""),
        ("paste_object_loads shell", """assign_object_loads|{"kind":"shell_uniform","pattern":"Dead","objects":["{FLOOR:LVL 03-TOC}"],"values":{"value":1.5},"dir":"GRAV"};;SAVE;;paste_object_loads|{"from":"{FLOOR:LVL 03-TOC}","objects":["{FLOOR2:LVL 03-TOC}"],"types":["UNIFF"]}"""),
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
        // ETABS 23.2's Edit Links has no Divide Links: the Engine says no on an ETABS model.
        ("edit_links divide refused on an ETABS model", """REFUSED|edit_links|{"links":["K1"],"action":"divide","parts":2}|no Divide Links"""),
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
        ("auto_draw_cladding beams", """auto_draw_cladding|{"use":"beams","selected":["{ALLBEAMS:LVL 03-TOC}"]}"""),
        ("auto_draw_cladding columns", """auto_draw_cladding|{"use":"columns","selected":["{ALLCOLS:LVL 03-TOC}"]}"""),
        ("quick_area_around_point", """quick_area_around_point|{"at":[1420,1420],"x":2,"y":3,"stories":["LVL 03-TOC"],"section":"S250"}"""),
        ("quick_area_around_point turned, no section", """quick_area_around_point|{"at":[1430,1430],"x":2,"y":3,"angle":30,"stories":["LVL 03-TOC"],"section":"None"}"""),
        // SAP2000's: ETABS has no general reference lines, so the Engine says no on an ETABS model.
        ("general_reference_line refused on an ETABS model", """REFUSED|general_reference_line|{"name":"CPM-RL","points":[[0,0],[10,10],[20,0]]}|no general reference lines"""),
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
        // ETABS 23.2 has no floor reverse (F1, 2026-12-14): the floor cases are the other program's; a wall is reversed in
        // ETABS's own way (Reverse Wall Local 3 Axis, G03).
        ("reverse_objects area, global", """NOTIN|reverse_objects|{"kind":"area","objects":["{FLOOR2:LVL 04-TOC}"]}|ETABS has no floor reverse|reverse_objects on a floor is SAP2000's Assign > Area > Reverse Local 3; ETABS 23.2 reverses walls only (Reverse Wall Local 3 Axis, greyed for a floor: F1, 2026-12-14)"""),
        ("reverse_objects area, local", """NOTIN|reverse_objects|{"kind":"area","objects":["{FLOOR2:LVL 05-TOC}"],"keep":"local"}|ETABS has no floor reverse|reverse_objects on a floor is SAP2000's Assign > Area > Reverse Local 3; ETABS 23.2 reverses walls only (Reverse Wall Local 3 Axis, greyed for a floor: F1, 2026-12-14)"""),
        ("convert_combo_to_nonlinear existing combination", """convert_combo_to_nonlinear|{"name":"1.2DL+0.5LL"}"""),
        ("define_e2k_item", """define_e2k_item|{"section":"NAMED FRAME RELEASES","name":"CPM-FREL","lines":["NAMEDFRELEASE  \"CPM-FREL\"  RELEASE \"M3J\"","NAMEDFRELEASE  \"CPM-FREL\""]}"""),
        ("set_live_load_reduction None", """set_live_load_reduction|{"method":"None"}"""),
        ("set_live_load_reduction Code", """set_live_load_reduction|{"method":"Code","code":"ASCE7-10"}"""),
        ("set_live_load_reduction User", """set_live_load_reduction|{"method":"User","rate":0.0086,"min_area":14,"default_min":false,"single":0.5,"multiple":0.4,"all_forces":true}"""),
        ("set_live_load_reduction Stories", """set_live_load_reduction|{"method":"Stories","stories":[[1,1],[2,0.9],[3,0.8]]}"""),
        ("set_live_load_reduction Stories all_forces", """set_live_load_reduction|{"method":"Stories","all_forces":true,"stories":[[1,1],[2,0.8]]}"""),
        ("set_live_load_reduction Curves", """set_live_load_reduction|{"method":"Curves","curves":[{"dl_ll":1,"points":[[0,1],[100,0.6]]}]}"""),
        ("set_connection_preferences code", """set_connection_preferences|{"code":"AISC 360-16"}"""),
    ];

    private static void Run(string big, string report)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-every-option-" + Guid.NewGuid().ToString("N") + ".EDB");
        File.Copy(Environment.GetEnvironmentVariable("CPM_COMMANDS_MODEL") is { Length: > 0 } other ? other : Path.Combine(big, "models", "run-copy.EDB"), work);
        var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
        string Text()
                {
                    // The whole Engine model, as the Engine saves it (every table it holds), detailing rules aside.
                    var kept = engine.Model.Kept; List<Dictionary<string, string>>? rules = null;
                    if (kept is not null && kept.Remove(CsiProMax.Assistant.Tools.DetailingTools.KeptName, out var r)) rules = r;
                    // Kept tables that held the detailing rules only are no tables (0.4.115 test: set_detailing_rules form=slab
                    // read as a silent drop of "kept": {}).
                    if (kept is { Count: 0 }) engine.Model.Kept = null;
                    try { return CsiProMax.Model.ModelFile.ToJson(engine.Model).Replace("},", "},\n"); }
                    finally { engine.Model.Kept = kept; if (rules is not null) kept![CsiProMax.Assistant.Tools.DetailingTools.KeptName] = rules; }
                }
        var folder = Path.Combine(Path.GetTempPath(), "cpm-every-option-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
        var offered = new HashSet<string>();
        foreach (var tools in new[] { EtabsTools.All, ModelerTools.All, ProgramTools.Modeler, HandTools.All, TableTools.All, LateralTools.All, CaseTools.All, ModelTextTools.All, PropertyTools.All, StructureTools.All, ExtraTools.All, EditTools.All, DefineTools.All, EtabsDefineTools.All, EtabsDesignTools.All, EtabsObjectTools.All })
        {
            ctx.Offer(tools);
            offered.UnionWith(tools.Select(t => t.Name));
        }
        // Every other Engine tool too (detailing, ETABS's objects), for the cases of EngineCases/etabs.txt (Ehab 2026-12-07).
        ctx.Offer(HandModel.Tools.Values.Where(t => !offered.Contains(t.Name)));
        // The cases are written in metres (kN, m), whatever the model's own units: a model in mm is shown in m first, as
        // ETABS's Display Units do; the file keeps its own units.
        void Reload()
        {
            engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
            if (!string.Equals(engine.Model.Units.Length, "m", StringComparison.OrdinalIgnoreCase))
                ctx.Call("set_display_units", """{"force":"kN","length":"m","temperature":"C"}""");
        }
        Reload();
        var (setup, map) = Prepare(engine.Model);
        var cases = new List<(string Name, string Steps)>();
        if (setup.Count > 0) cases.Add(("test setup: what this model lacks for the cases (" + string.Join(", ", setup.Select(x => x.Why)) + ")", string.Join(";;", setup.Select(x => x.Step))));
        // CPM_EVERY_OPTION_ONLY=<regex>: only the cases whose name matches (the setup case always runs), to rerun the failed ones.
        var onlyCases = Environment.GetEnvironmentVariable("CPM_EVERY_OPTION_ONLY") is { Length: > 0 } rx ? new System.Text.RegularExpressions.Regex(rx) : null;
        // The ETABS cases kept in EngineCases/etabs.txt too, which the coverage test reads (Ehab 2026-12-07).
        foreach (var (n, st) in Cases.Concat(EngineCases.Read("etabs")).Concat(EdbOwnDefinitionCases.All)) if (onlyCases is null || onlyCases.IsMatch(n)) cases.Add((n, map.Aggregate(st, (t, kv) => t.Replace(kv.Key, kv.Value))));
        // CPM_EVERY_OPTION_SHARD=k/n: only every n-th case from the k-th (0-based) after the setup, so n runs side by side
        // cover them all sooner (Ahmed 2026-12-23: the whole run in parallel parts). Each case makes what it needs itself.
        if ((Environment.GetEnvironmentVariable("CPM_EVERY_OPTION_SHARD") ?? "").Split('/') is [var k0, var n0] && int.TryParse(k0, out var part) && int.TryParse(n0, out var parts0) && parts0 > 0)
        {
            var first = setup.Count > 0 ? 1 : 0;
            cases = cases.Where((_, i) => i < first || (i - first) % parts0 == part).ToList();
        }
        // CPM_EVERY_OPTION_DONE=<a live report>: the cases it has rows for are left out, so a stopped part goes on where it was.
        if (Environment.GetEnvironmentVariable("CPM_EVERY_OPTION_DONE") is { Length: > 0 } doneFile)
        {
            var done = File.ReadAllLines(doneFile).Select(l => l.Split('\t')[0]).Where(n => !n.StartsWith("test setup", StringComparison.Ordinal)).ToHashSet();
            cases = cases.Where(c => !done.Contains(c.Name)).ToList();
        }
        // CPM_EVERY_OPTION_REOPEN=1: after each written case the .EDB is opened again as the Engine opens any file, and its
        // text must hold every line the Engine's model has, and no other: LOST rows name what differs (Ahmed 2026-12-23).
        var reopen = Environment.GetEnvironmentVariable("CPM_EVERY_OPTION_REOPEN") == "1";
        void Reopened(string name)
        {
            if (!reopen) return;
            try
            {
                var file = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                // After save_model_as the Engine works in the file it saved as, so that one is opened (2026-12-23: the next case's
                // row said LOST because the file before it was read).
                var saved = engine.FilePath.EndsWith(".EDB", StringComparison.OrdinalIgnoreCase) && File.Exists(engine.FilePath) ? engine.FilePath : work;
                file.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(saved)!.Model, "");
                // The model shown in other units differs in every number: only that the file opens is told then.
                if (file.Model.Units.Length != engine.Model.Units.Length || file.Model.Units.Force != engine.Model.Units.Force) { Row(name, "REOPENED", "opens again (shown in other units, not compared)"); return; }
                // Compared as the save compares its own read-back (words in any order), here on the file opened anew. A joint on
                // its own has no line in ETABS's text (EdbSave: USERJOINT), so its line is the Engine's only; a
                // tendon's points have one in the file only (EdbSave.Tendons).
                var differ = CsiProMax.ProgramFiles.EdbSave.Differences(file.Model, engine.Model)
                    .Where(d => !(System.Text.RegularExpressions.Regex.IsMatch(d, @"POINTASSIGN\s+""[^""]*""\s+""[^""]*""\s+USERJOINT\s+""Yes""\s*$"))).ToList();
                Row(name, differ.Count == 0 ? "REOPENED" : "LOST", differ.Count == 0 ? "the same model" : $"{differ.Count} lines differ: {string.Join(" / ", differ.Take(4))}");
            }
            catch (Exception ex) { Row(name, "LOST", "does not open again: " + ex.Message); }
        }
        Directory.CreateDirectory(report);
        var live = Path.Combine(report, "every-option-live.txt");
        File.WriteAllText(live, "");
        var rows = new List<(string Case, string Outcome, string Detail)>();
        void Row(string c, string o, string d) { rows.Add((c, o, d)); File.AppendAllText(live, $"{c}\t{o}\t{d.Replace('\n', ' ')}\n"); }
        // CPM_COMMANDS_NOSAVE=1: the cases' steps only, no save: what the test itself gets wrong, in minutes.
        var dry = Environment.GetEnvironmentVariable("CPM_COMMANDS_NOSAVE") == "1";
        void Restore()
        {
            Reload();
            // A dry pass saves nothing, so the file lacks the test setup: it is put in again.
            if (dry) foreach (var (_, st) in setup) try { var bar = st.IndexOf('|'); ctx.Call(st[..bar], Fill(st[(bar + 1)..], engine.Model, [])); } catch { }
        }
        // A case on the model's own story, grids or definitions (EdbOwnDefinitionCases) changes what the cases after it name:
        // the file is put back as it was before the next one.
        string? putBack = null;
        foreach (var (name, steps) in cases)
        {
            if (putBack is not null) { File.Copy(putBack, work, true); File.Delete(putBack); putBack = null; Restore(); }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var before = Text();
            var vars = new Dictionary<string, string>();
            var refusedOk = false;
            string? notIn = null;
            try
            {
                var own = steps.StartsWith(EdbOwnDefinitionCases.Prefix, StringComparison.Ordinal);
                if (own)
                {
                    File.Copy(work, putBack = work + ".own", true);
                    var said0 = new List<string>();
                    var taken = false;
                    foreach (var (tool, args) in EdbOwnDefinitionCases.Calls(engine.Model, steps[EdbOwnDefinitionCases.Prefix.Length..]))
                        try { ctx.Call(tool, args); taken = true; break; }
                        catch (Exception ex) { said0.Add(ex.Message); }
                    if (!taken) { Row(name, "SKIPPED", said0.Count == 0 ? "this model has none" : $"every one is still in use or refused ({said0.Count}): {said0[0]}"); continue; }
                }
                var list = own ? [] : steps.StartsWith("STORIES:", StringComparison.Ordinal) ? new[] { StoriesStep(engine.Model, steps["STORIES:".Length..]) } : steps.Split(";;");
                foreach (var raw in list)
                {
                    var step = raw.Trim();
                    // REFUSED|tool|json|words: the tool must say no, its reason holding those words.
                    if (step.StartsWith("REFUSED|", StringComparison.Ordinal))
                    {
                        var parts = step.Split('|');
                        try { ctx.Call(parts[1], Fill(parts[2], engine.Model, vars)); throw new Exception("went through, not refused"); }
                        catch (Exception ex) when (ex.Message != "went through, not refused") { if (!ex.Message.Contains(parts[3], StringComparison.Ordinal)) throw new Exception("refused for another reason: " + ex.Message); }
                        refusedOk = true;
                        continue;
                    }
                    // NOTIN|tool|json|words|why: an option the program has not (EngineCases.NotIn): refused with those words, or
                    // with words "-" taken and nothing changed; the case is counted as the other program's, with why.
                    if (step.StartsWith("NOTIN|", StringComparison.Ordinal))
                    {
                        var parts = step.Split('|');
                        notIn = EngineCases.NotIn(() => ctx.Call(parts[1], Fill(parts[2], engine.Model, vars)), Text, parts[3], parts[4]);
                        continue;
                    }
                    if (step == "SAVE") { if (!dry) engine.SaveIntoOpenedFile(); before = Text(); continue; }
                    var keep = step.LastIndexOf("}=>", StringComparison.Ordinal) is var k and > 0 ? step[(k + 3)..] : null;
                    if (keep is not null) step = step[..(step.Length - keep.Length - 2)];
                    var bar = step.IndexOf('|');
                    var args = EngineCases.MergeSame(Fill(step[(bar + 1)..], engine.Model, vars));
                    var answer = ctx.Call(step[..bar], args);
                    if (keep is not null)
                    {
                        var names = Made(answer);
                        if (names.Count > 0) vars[keep] = names[0];
                        if (names.Count > 1) vars[keep + "2"] = names[1];
                    }
                }
                var now = Text();
                if (notIn is not null && now == before) { Row(name, EngineCases.Outcome(notIn), notIn); continue; }
                if (refusedOk && now == before) { Row(name, "WRITTEN", "refused as it should be, nothing changed"); continue; }
                // A case of a command that only reads the model or writes a file of it (EngineCases, Ehab 2026-12-07).
                if (now == before && EngineCases.ReadsOnly(steps)) { Row(name, "WRITTEN", "answered: the command reads the model or writes a file of it"); continue; }
                if (now == before) { Row(name, "FAILED", $"not tested: the input changed nothing in the Engine model ({watch.Elapsed.TotalSeconds:0.0} s)"); continue; }
                // new_model and open_model_file put another model in place of the file's: nothing of it goes into this .EDB
                // (a new model's own save is the engine new file test's), so the case passes when the model was made or
                // opened, and the file's model is read again for the next case.
                if (EngineCases.Replaces(steps)) { Row(name, "WRITTEN", $"another model made or opened in the Engine ({watch.Elapsed.TotalSeconds:0.0} s)"); Restore(); continue; }
                if (dry) { Row(name, "CHANGED", ""); continue; }
                var said = engine.SaveIntoOpenedFile() ?? "";
                // A command that only reads (Ask.Never) but shows the model in other units (set_display_units): the values
                // are converted for the view only, and the file, in its own units, must take nothing (0.4.115 test:
                // temperature=F read as a silent drop). As EngineCases answers such a case.
                if (EngineCases.ReadsOnly(steps)) { if (said.Contains("already holds")) Row(name, "WRITTEN", $"shown only: the file keeps its own units and took nothing ({watch.Elapsed.TotalSeconds:0.0} s)"); else Row(name, "FAILED", "a command that only reads wrote into the .EDB: " + said); continue; }
                if (said.Contains("already holds")) Row(name, "FAILED", $"silent drop: the Engine model changed but nothing was written into the .EDB: {Changed(before, now)} ({watch.Elapsed.TotalSeconds:0.0} s)");
                else
                {
                    Row(name, "WRITTEN", $"{said} ({watch.Elapsed.TotalSeconds:0.0} s)");
                    Reopened(name);
                    ReopenCheck.Row(name, engine.Model, work);
                    // CPM_EVERY_OPTION_KEEP=<folder>: a copy of the .EDB each written case made, for opening in the program itself.
                    if (Environment.GetEnvironmentVariable("CPM_EVERY_OPTION_KEEP") is { Length: > 0 } keepDir)
                    {
                        Directory.CreateDirectory(keepDir);
                        File.Copy(work, Path.Combine(keepDir, string.Concat(name.Take(80).Select(c => char.IsLetterOrDigit(c) ? c : '-')) + ".EDB"), true);
                    }
                }
            }
            catch (Exception ex)
            {
                Row(name, "FAILED", "refused: " + ex.Message);
                Restore();
            }
        }
        var md = new System.Text.StringBuilder("# Every option on the run copy's .EDB\n\n| Command and option | Outcome | Detail |\n| --- | --- | --- |\n");
        foreach (var (c, o, d) in rows) md.Append($"| {c} | {o} | {d.Replace("|", "/").Replace('\n', ' ')} |\n");
        md.Append($"\nWritten {rows.Count(r => r.Outcome == "WRITTEN")}, failed {rows.Count(r => r.Outcome == "FAILED")}.\n");
        File.WriteAllText(Path.Combine(report, "every-option.md"), md.ToString());
        if (putBack is not null) File.Delete(putBack);
        Directory.Delete(folder, true);
        File.Delete(work);
    }

    // The first lines that differ, so a silent drop says what was dropped.
    private static string Changed(string was, string now)
    {
        var before = was.Split('\n').ToHashSet();
        return string.Join(" / ", now.Split('\n').Where(l => !before.Contains(l)).Take(3).Select(l => l.Trim()));
    }

    // The objects a tool made, from its answer: the first list of names in it (names, frames, floors, links, joints...).
    private static List<string> Made(JsonNode? answer)
    {
        if (answer is JsonObject o)
            foreach (var key in new[] { "names", "frames", "floors", "areas", "walls", "links", "joints", "points", "objects", "floor" })
                switch (o[key])
                {
                    case JsonArray a when a.Count > 0 && a[0] is JsonValue: return a.Select(n => n!.ToString()).ToList();
                    case JsonValue v when v.TryGetValue<string>(out var one): return [one];
                }
        if (answer is JsonObject any)
            foreach (var (_, v) in any)
                if (v is JsonArray a && a.Count > 0 && a[0] is JsonValue first && first.TryGetValue<string>(out _)) return a.Select(n => n!.ToString()).ToList();
        return [];
    }

    // Every story kept, with one option of Story Data changed: the top story renamed, the story under it a master story
    // and the top similar to it, the first story above the base a splice story, or the top story coloured.
    private static string StoriesStep(StructuralModel m, string option)
    {
        var stories = new JsonArray();
        var top = m.Stories[^1].Name;
        var master = m.Stories.Count > 2 ? m.Stories[^2].Name : null;
        foreach (var s in m.Stories.Skip(1))
        {
            var o = new JsonObject { ["name"] = s.Name == top && option == "rename" ? "CPM-ROOF" : s.Name, ["height"] = s.Height, ["was"] = s.Name };
            if (s.Name == top && option == "color") o["color"] = "#ff8000";
            if (s.Name == top && option == "master" && master is not null) o["similar_to"] = master;
            if (s.Name == master && option == "master") o["master"] = true;
            if (s == m.Stories[1] && option == "splice") { o["splice"] = true; o["splice_height"] = 0.5 * s.Height; }
            stories.Add(o);
        }
        return "define_stories|" + new JsonObject { ["stories"] = stories }.ToJsonString();
    }

    // The cases name the run copy's stories (LVL 01-TOC to LVL 05-TOC), sections, material, link property, combination,
    // load set and the Dead pattern; on any other model each becomes this model's own (Ahmed 2026-12-06: the test applies to
    // large and small models). SB is the story above the base with the most beams and floors, SA the one under it, SC and
    // SD the ones above it (or the top). What a model lacks for the cases (two beams and two four-corner floors on SB, SC
    // and SD, a column on SB, a wall on SA, a loaded beam and joint, a link property, a combination, a load set) is added
    // first, as a case of its own that is saved and counted like the others.
    private static (List<(string Why, string Step)> Setup, List<KeyValuePair<string, string>> Map) Prepare(StructuralModel m)
    {
        string Q(string s) => System.Text.Json.JsonSerializer.Serialize(s);
        LineKind? KindOf(string label) => m.Lines.Find(o => o.Label == label)?.Kind;
        int Beams(string s) => m.LineAssigns.Count(a => a.Story == s && KindOf(a.Label) == LineKind.Beam);
        int Cols(string s) => m.LineAssigns.Count(a => a.Story == s && KindOf(a.Label) == LineKind.Column);
        int Areas(string s, AreaKind k) => m.AreaAssigns.Count(a => a.Story == s && m.Areas.Find(o => o.Label == a.Label) is { } o && o.Kind == k && o.PointNames.Count == 4);
        var first = m.Stories.Count > 2 ? 2 : 1;
        if (m.Stories.Count < 2) throw new Exception("the model has no story above the base");
        var b = Enumerable.Range(first, m.Stories.Count - first).OrderByDescending(i => Beams(m.Stories[i].Name) + Areas(m.Stories[i].Name, AreaKind.Floor)).ThenBy(i => i).First();
        var last = m.Stories.Count - 1;
        string sa = m.Stories[b - 1].Name, sb = m.Stories[b].Name, sc = m.Stories[Math.Min(b + 1, last)].Name, sd = m.Stories[Math.Min(b + 2, last)].Name;
        var beamSec = m.LineAssigns.Where(a => KindOf(a.Label) == LineKind.Beam).Select(a => a.Section).FirstOrDefault(x => x is { Length: > 0 } && m.FrameSections.Exists(f => f.Name == x))
            ?? m.FrameSections.FirstOrDefault()?.Name ?? throw new Exception("the model has no frame section");
        var colSec = m.LineAssigns.Where(a => KindOf(a.Label) == LineKind.Column).Select(a => a.Section).FirstOrDefault(x => x is { Length: > 0 } && m.FrameSections.Exists(f => f.Name == x)) ?? beamSec;
        var slabSec = m.AreaAssigns.Where(a => m.Areas.Find(o => o.Label == a.Label)?.Kind == AreaKind.Floor).Select(a => a.Section).FirstOrDefault(x => m.ShellSections.Exists(f => f.Name == x && !f.IsWall && !f.IsDeck))
            ?? m.ShellSections.FirstOrDefault(f => !f.IsWall && !f.IsDeck)?.Name ?? throw new Exception("the model has no slab section");
        var wallSec = m.AreaAssigns.Where(a => m.Areas.Find(o => o.Label == a.Label)?.Kind == AreaKind.Wall).Select(a => a.Section).FirstOrDefault(x => m.ShellSections.Exists(f => f.Name == x && f.IsWall))
            ?? m.ShellSections.FirstOrDefault(f => f.IsWall)?.Name ?? throw new Exception("the model has no wall section");
        var concrete = m.Materials.FirstOrDefault(x => x.IsConcrete)?.Name ?? throw new Exception("the model has no concrete");
        var dead = m.LoadPatterns.FirstOrDefault(x => x.Name == "Dead")?.Name ?? m.LoadPatterns.FirstOrDefault(x => x.Type.Equals("Dead", StringComparison.OrdinalIgnoreCase))?.Name ?? throw new Exception("the model has no Dead pattern");
        var setup = new List<(string, string)>();
        foreach (var s in new[] { sb, sc, sd }.Distinct())
        {
            var x = 3000 + 20 * setup.Count;
            if (Beams(s) < 2) setup.Add(($"two beams on {s}", $$"""add_beams|{"lines":[[{{x}},3000,{{x + 6}},3000],[{{x}},3006,{{x + 6}},3006]],"stories":[{{Q(s)}}],"section":{{Q(beamSec)}}}"""));
            if (Areas(s, AreaKind.Floor) < 2) setup.Add(($"two floors on {s}", $$"""add_slabs|{"outlines":[[[{{x}},3000],[{{x + 3}},3000],[{{x + 3}},3006],[{{x}},3006]],[[{{x + 3}},3000],[{{x + 6}},3000],[{{x + 6}},3006],[{{x + 3}},3006]]],"stories":[{{Q(s)}}],"section":{{Q(slabSec)}}}"""));
        }
        if (Cols(sb) < 1) setup.Add(($"a column on {sb}", $$"""add_columns|{"points":[[3000,3000]],"stories":[{{Q(sb)}}],"section":{{Q(colSec)}}}"""));
        if (Areas(sa, AreaKind.Wall) < 1) setup.Add(($"a wall on {sa}", $$"""add_walls|{"lines":[[3000,3020,3006,3020]],"stories":[{{Q(sa)}}],"section":{{Q(wallSec)}}}"""));
        if (!m.LineLoads.Exists(l => l.Tokens.Any(t => t.Contains("UNIFF")))) setup.Add(("a uniform load on a beam", $$"""assign_object_loads|{"kind":"frame_uniform","pattern":{{Q(dead)}},"objects":["{BEAM:{{sb}}}"],"values":{"value":2},"dir":"GRAV"}"""));
        if (m.PointLoads.Count == 0) setup.Add(("a load on a joint", "assign_object_loads|{\"kind\":\"joint_force\",\"pattern\":" + Q(dead) + ",\"objects\":[\"{JOINTJ:" + sb + "}\"],\"values\":{\"fz\":-10}}"));
        var link = PropertyDefs.Links(m).Select(l => l.Name).FirstOrDefault();
        if (link is null) { link = "CPM-LINKP"; setup.Add(("a link property", """define_link|{"name":"CPM-LINKP","type":"LINEAR","dofs":{"U1":{"stiffness":1000}}}""")); }
        var combo = m.Combos.FirstOrDefault()?.Name;
        if (combo is null) { combo = "CPM-COMBO"; setup.Add(("a combination", $$"""add_combination|{"name":"CPM-COMBO","cases":[{"case":{{Q(m.LoadCases.FirstOrDefault()?.Name ?? dead)}},"factor":1.2}]}""")); }
        var set = m.AreaLoads.SelectMany(l => l.Tokens.SkipWhile(t => t != "\"UNIFLOADSET\"" && t != "UNIFLOADSET").Skip(1).Take(1)).Select(t => t.Trim('"')).FirstOrDefault(t => t.Length > 0);
        if (set is null) { set = "CPM-LSET"; setup.Add(("a shell load set", $$"""define_table_rows|{"table":"Shell Uniform Load Sets","name":"CPM-LSET","rows":[{"LoadPattern":{{Q(dead)}},"LoadValue":"1"}]}""")); }
        // A tendon and a rebar material (tendon sections, slab rebar), and the materials add_template's slab and truss
        // templates take by name (C30/37, S355), when the model has none of them.
        string? OfType(string type) => m.Materials.FirstOrDefault(x => x.Type.Equals(type, StringComparison.OrdinalIgnoreCase))?.Name;
        var tendon = OfType("Tendon");
        if (tendon is null) { tendon = "CPM-TEND"; setup.Add(("a tendon material", """define_material_data|{"name":"CPM-TEND","type":"Tendon","values":{"E":196500000,"Fy":1675000,"Fu":1860000}}""")); }
        var rebar = OfType("Rebar");
        if (rebar is null) { rebar = "CPM-REBAR"; setup.Add(("a rebar material", """define_material_data|{"name":"CPM-REBAR","type":"Rebar","values":{"E":200000000,"Fy":420000,"Fu":620000}}""")); }
        if (!m.Materials.Exists(x => x.Name == "C30/37")) setup.Add(("the templates' concrete C30/37", """define_material|{"name":"C30/37","fc":30000,"elastic_modulus":33000000,"unit_weight":25}"""));
        if (!m.Materials.Exists(x => x.Name == "S355")) setup.Add(("the templates' steel S355", """define_material_data|{"name":"S355","type":"Steel","grade":"S355","values":{"WEIGHTPERVOLUME":77,"E":210000000,"U":0.3,"FY":355000,"FU":510000}}"""));
        // Grid lines each way in the first grid system, which add_template builds over (the run copy's are all in a named one).
        if (!m.Grids.Exists(g => g.System is null && g.Direction == "X") || !m.Grids.Exists(g => g.System is null && g.Direction == "Y"))
            setup.Add(("grid lines each way", """add_grids|{"grids":[{"label":"CPM-A","direction":"X","coordinate":6000},{"label":"CPM-1","direction":"Y","coordinate":6000}]}"""));
        // Prestress patterns for tendons' jacking (transfer and final), when the model has none.
        string Pattern(string type, string name)
        {
            if (m.LoadPatterns.FirstOrDefault(x => x.Type.Equals(type, StringComparison.OrdinalIgnoreCase))?.Name is { } has) return has;
            setup.Add(($"a {type} pattern", $$"""add_load_pattern|{"name":"{{name}}","type":"{{type}}","self_weight":0}"""));
            return name;
        }
        var ptTransfer = Pattern("Prestress-Transfer", "CPM-PTT");
        var ptFinal = Pattern("Prestress-Final", "CPM-PTF");
        var map = new List<KeyValuePair<string, string>>
        {
            new("\"CPM-PTT\"", Q(ptTransfer)), new("\"CPM-PTF\"", Q(ptFinal)),
            new("\"CPM-TEND\"", Q(tendon)), new("\"CPM-REBAR\"", Q(rebar)),
            new("LVL 01-TOC", sa), new("LVL 02-TOC", sa), new("LVL 03-TOC", sb), new("LVL 04-TOC", sc), new("LVL 05-TOC", sd),
            new("\"D900\"", Q(beamSec)), new("\"S250\"", Q(slabSec)), new("\"W300\"", Q(wallSec)), new("\"C 50MPa\"", Q(concrete)),
            new("\"Link1\"", Q(link)), new("\"1.2DL+0.5LL\"", Q(combo)), new("\"Inaccessible Roof\"", Q(set)), new("\"Dead\"", Q(dead)),
        };
        // The .dxf rows name 00-base's own steel sections; a model without them (the run copy) takes its own beam, column, slab and wall.
        if (!m.FrameSections.Exists(f => f.Name == "A-LatBm")) map.Add(new("\"A-LatBm\"", Q(beamSec)));
        if (!m.FrameSections.Exists(f => f.Name == "A-LatCol")) map.Add(new("\"A-LatCol\"", Q(colSec)));
        if (!m.ShellSections.Exists(f => f.Name == "Deck1")) map.Add(new("\"Deck1\"", Q(slabSec)));
        if (!m.ShellSections.Exists(f => f.Name == "Wall1")) map.Add(new("\"Wall1\"", Q(wallSec)));
        return (setup, map);
    }

    private static string Fill(string args, StructuralModel m, Dictionary<string, string> vars)
    {
        args = EngineCases.OwnFile(args, m);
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
                "ALLBEAMS" => string.Join(",", m.LineAssigns.Where(a => a.Story == story && m.Lines.Find(o => o.Label == a.Label)?.Kind == LineKind.Beam).Select(a => System.Text.Json.JsonSerializer.Serialize(a.Label + "@" + story))),
                "ALLCOLS" => string.Join(",", m.LineAssigns.Where(a => a.Story == story && m.Lines.Find(o => o.Label == a.Label)?.Kind == LineKind.Column).Select(a => System.Text.Json.JsonSerializer.Serialize(a.Label + "@" + story))),
                "COL" => Q(Lines(LineKind.Column)[0] + "@" + story),
                // The plan point a column of the story stands on (a punching overwrite's point).
                "COLPT" => Q(m.Lines.First(o => o.Label == Lines(LineKind.Column)[0]).PointI),
                // {BASE:path}: the bytes of a file an earlier step wrote, base64 (import_tables_excel's data).
                "BASE" => Q(Convert.ToBase64String(File.ReadAllBytes(story))),
                "FLOOR" => Q(Areas(AreaKind.Floor)[0] + "@" + story),
                "FLOOR2" => Q(Areas(AreaKind.Floor)[1] + "@" + story),
                "WALL" => Q(Areas(AreaKind.Wall)[0] + "@" + story),
                "JOINT" => Q(m.Lines.First(o => o.Label == Lines(LineKind.Beam)[0]).PointI + "@" + story),
                "JOINTJ" => Q(m.Lines.First(o => o.Label == Lines(LineKind.Beam)[0]).PointJ + "@" + story),
                "LOADEDBEAM" => Q(m.LineLoads.First(l => l.Tokens.Any(t => t.Contains("UNIFF"))).Object + "@" + m.LineLoads.First(l => l.Tokens.Any(t => t.Contains("UNIFF"))).Story),
                "LOADEDFLOOR" => Q(m.AreaLoads.First(l => l.Tokens.Any(t => t.Contains("UNIFF"))).Object + "@" + m.AreaLoads.First(l => l.Tokens.Any(t => t.Contains("UNIFF"))).Story),
                "LOADEDJOINT" => Q(m.PointLoads.First().Object + "@" + m.PointLoads.First().Story),
                // The .dxf rows' levels: 6 m where the model has a level there (00-base's Story2), else its second level; and the base.
                "DXFZ" => (m.Stories.Exists(s => Math.Abs(Z(s.Name) - 6) < 1e-6) ? 6 : Z(m.Stories[Math.Min(2, m.Stories.Count - 1)].Name)).ToString(System.Globalization.CultureInfo.InvariantCulture),
                "BASEZ" => m.Stories[0].Elevation.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "Z" => Z(story).ToString(System.Globalization.CultureInfo.InvariantCulture),
                // {ZP:story:offset}: that story's level plus the offset (a point between two levels, as a wall opening's corner).
                "ZP" => (Z(story.Split(':')[0]) + double.Parse(story.Split(':')[1], System.Globalization.CultureInfo.InvariantCulture)).ToString(System.Globalization.CultureInfo.InvariantCulture),
                "ALLSTORIES" or "ALLGRIDS" => EngineCases.Whole(m, key),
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
