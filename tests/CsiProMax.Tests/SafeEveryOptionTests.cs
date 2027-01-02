using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Every Engine command and option offered on a SAFE model, run on SAFE 20.1's own .FDB and saved into it (Ehab
/// 2026-12-07, the final push: "wire every SAFE option and command into the Engine and the .FDB writer, the same way
/// ETABS and SAP2000 are"). Each case runs on a fresh copy of the file, through the Engine (OfflineEtabs), FieldContext
/// and SaveIntoOpenedFile, and ends WRITTEN (the save wrote it), NOTHING TO WRITE (the input changed nothing, so the case
/// tests nothing: its input is the fault), REFUSED (the tool or the save said no) or FAILED (anything else, a silent drop
/// included). A command SAFE offers that no case calls is listed as NOT CALLED.
/// CPM_SAFE_EVERY=<report folder> (every-option-live.txt, every-option.md) and CPM_SAFE_MODEL=<.FDB>, several separated
/// by '|'. CPM_SAFE_EVERY_ONLY=<regex> runs only the cases whose name matches.
/// </summary>
static class SafeEveryOptionTests
{
    public static IEnumerable<(string, Action)> All()
    {
        // Which commands SAFE offers is checked without any file: every one has a case here (or is said to read only).
        yield return ("SAFE every option: each Engine command offered on a SAFE model that changes it has a case", () =>
        {
            var missing = Offered().Where(t => !Cases.Any(c => c.Tool == t) && !NotModelling.ContainsKey(t)).ToList();
            if (missing.Count > 0) throw new Exception("no case for: " + string.Join(", ", missing));
            var stale = Cases.Select(c => c.Tool).Concat(NotModelling.Keys).Distinct().Where(t => !HandModel.Tools.ContainsKey(t)).ToList();
            if (stale.Count > 0) throw new Exception("cases for commands the Engine has not: " + string.Join(", ", stale));
        });
        if (Environment.GetEnvironmentVariable("CPM_SAFE_EVERY_LIST") is { Length: > 0 } listPath)
            yield return ("SAFE every option: list", () => File.WriteAllLines(listPath, Offered().Select(t => t + "\t" + HandModel.Tools[t].Ask + "\t" + HandModel.Tools[t].Schema)));
        if (Environment.GetEnvironmentVariable("CPM_SAFE_EVERY") is not { Length: > 0 } report) yield break;
        foreach (var model in (Environment.GetEnvironmentVariable("CPM_SAFE_MODEL") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            yield return ($"SAFE every option on {Path.GetFileName(model)}: each command written into the .FDB", () => Run(model, report));
    }

    /// <summary>The Engine's commands that a SAFE model offers (ToolPrograms) and that change the model (Ask not Never).</summary>
    public static List<string> Offered() =>
        HandModel.Tools.Values.Where(t => t.Ask != Ask.Never && ToolPrograms.Has(ProgramOptions.Safe, t.Name)).Select(t => t.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();

    /// <summary>Commands that ask first but change no model: files, views, settings of the window, documents.</summary>
    static readonly Dictionary<string, string> NotModelling = new(StringComparer.Ordinal)
    {
        ["new_model"] = "puts a new model in place of the file's", ["open_model_file"] = "opens another file", ["save_model"] = "the save itself",
        ["save_model_as"] = "a save to another file", ["save_model_settings"] = "SAP2000's settings file", ["save_table_formats"] = "SAP2000's table formats file", ["export_e2k"] = "an export", ["export_tables_excel"] = "an export", ["export_tables_file"] = "an export",
        ["write_export_file"] = "an export", ["write_picture_file"] = "a picture of the window", ["write_report_file"] = "a report file (File > Create Report)", ["import_tables_excel"] = "brings another model's tables in", ["import_tables_file"] = "brings another model's tables in", ["set_model_program"] = "makes the model another program's",
        // Detailing is left out of the every-command tests (Ahmed 2026-12-06): the Engine's own detailing tables.
        ["set_detailing_rules"] = "detailing, left out as in the ETABS and SAP2000 tests",
    };

    /// <summary>Each case: its name, the command, and its steps ("tool|json" separated by ";;"; the first tool is the
    /// command the case is for). Placeholders are filled from the model (Fill).</summary>
    static readonly List<(string Name, string Tool, string Steps)> Cases =
    [
        // Definitions (Define menu).
        ("add_concrete", "add_concrete", """add_concrete|{"name":"CPM-C1","fc":{FC},"elastic_modulus":{EC},"unit_weight":{GAMMA}}"""),
        ("define_material new", "define_material", """define_material|{"name":"CPM-C2","fc":{FC2},"elastic_modulus":{EC},"unit_weight":{GAMMA}}"""),
        ("define_material change", "define_material", """define_material|{"name":"{MAT}","was":"{MAT}","fc":{FC2},"elastic_modulus":{EC},"unit_weight":{GAMMA}}"""),
        ("define_material_data rebar", "define_material_data", """define_material_data|{"name":"CPM-R1","type":"Rebar","values":{"E":{ES},"Fy":{FY},"Fu":{FU}}}"""),
        ("add_section beam", "add_section", """add_section|{"name":"CPM-B1","kind":"beam","depth":{DEPTH},"width":{WIDTH},"material":"{MAT}"}"""),
        ("add_section column", "add_section", """add_section|{"name":"CPM-K1","kind":"column","depth":{WIDTH},"width":{WIDTH},"material":"{MAT}"}"""),
        ("add_section slab", "add_section", """add_section|{"name":"CPM-S1","kind":"slab","thickness":{THICK},"material":"{MAT}"}"""),
        ("add_section wall", "add_section", """add_section|{"name":"CPM-W1","kind":"wall","thickness":{THICK},"material":"{MAT}"}"""),
        ("define_frame_section beam", "define_frame_section", """define_frame_section|{"name":"CPM-B2","kind":"beam","depth":{DEPTH},"width":{WIDTH},"material":"{MAT}"}"""),
        ("define_frame_section rename", "define_frame_section", """define_frame_section|{"name":"CPM-B3","kind":"beam","depth":{DEPTH},"width":{WIDTH},"material":"{MAT}"};;SAVE;;define_frame_section|{"name":"CPM-B4","was":"CPM-B3","kind":"beam","depth":{DEPTH},"width":{WIDTH},"material":"{MAT}"}"""),
        ("define_frame_shape circle", "define_frame_shape", """define_frame_shape|{"name":"CPM-CIR","shape":"Concrete Circle","material":"{MAT}","dims":{"D":{DEPTH}}}"""),
        ("define_frame_rebar", "define_frame_rebar", """add_section|{"name":"CPM-BR","kind":"beam","depth":{DEPTH},"width":{WIDTH},"material":"{MAT}"};;SAVE;;define_frame_rebar|{"section":"CPM-BR","values":{"CoverTop":{COVER},"CoverBottom":{COVER}}}"""),
        ("define_shell_section slab", "define_shell_section", """define_shell_section|{"name":"CPM-S2","kind":"slab","thickness":{THICK},"material":"{MAT}"}"""),
        ("define_shell_section wall", "define_shell_section", """define_shell_section|{"name":"CPM-W2","kind":"wall","thickness":{THICK},"material":"{MAT}"}"""),
        ("define_shell_section thicker", "define_shell_section", """define_shell_section|{"name":"{SLABSEC}","was":"{SLABSEC}","kind":"slab","thickness":{THICK2},"material":"{MAT}"}"""),
        ("define_shell_type drop", "define_shell_type", """define_shell_type|{"name":"CPM-D1","kind":"slab","slab_type":"Drop","thickness":{THICK2},"material":"{MAT}"}"""),
        ("define_shell_type footing", "define_shell_type", """define_shell_type|{"name":"CPM-F1","kind":"slab","slab_type":"Footing","thickness":{THICK2},"material":"{MAT}"}"""),
        ("define_shell_type mat", "define_shell_type", """define_shell_type|{"name":"CPM-M1","kind":"slab","slab_type":"Mat","thickness":{THICK2},"material":"{MAT}"}"""),
        ("define_shell_type stiff", "define_shell_type", """define_shell_type|{"name":"CPM-ST1","kind":"slab","slab_type":"Stiff","thickness":{THICK2},"material":"{MAT}"}"""),
        ("define_shell_type ribbed", "define_shell_type", """define_shell_type|{"name":"CPM-RB1","kind":"slab","slab_type":"Ribbed","thickness":{THICK},"overall_depth":{DEPTH},"rib_width_top":{WIDTH},"rib_width_bottom":{WIDTH},"rib_spacing":{SPACING},"material":"{MAT}"}"""),
        ("define_shell_type waffle", "define_shell_type", """define_shell_type|{"name":"CPM-WF1","kind":"slab","slab_type":"Waffle","thickness":{THICK},"overall_depth":{DEPTH},"rib_width_top":{WIDTH},"rib_width_bottom":{WIDTH},"rib_spacing":{SPACING},"rib_spacing_2":{SPACING},"material":"{MAT}"}"""),
        ("define_deck", "define_deck", """define_deck|{"name":"CPM-DK1","deck_type":"Filled","slab_material":"{MAT}","deck_material":"{MAT}","slab_depth":{THICK},"rib_depth":{THICK},"rib_width_top":{WIDTH},"rib_width_bottom":{WIDTH},"rib_spacing":{SPACING},"shear_thickness":0.05}"""),
        ("define_spring point", "define_spring", """define_spring|{"kind":"point","name":"CPM-PS1","values":{"UX":{K},"UY":{K},"UZ":{K}}}"""),
        ("define_spring area", "define_spring", """define_spring|{"kind":"area","name":"CPM-AS1","values":{"U3":{KA}}}"""),
        ("define_spring line", "define_spring", """define_spring|{"kind":"line","name":"CPM-LS1","values":{"U3":{K}}}"""),
        ("define_rebar_size", "define_rebar_size", """define_rebar_size|{"name":"CPM-25","area":{BARAREA},"diameter":{BARDIA}}"""),
        ("define_tendon_section", "define_tendon_section", """define_material_data|{"name":"CPM-TM1","type":"Tendon","values":{"E":{ES},"Fy":{FPY},"Fu":{FPU}}};;SAVE;;define_tendon_section|{"name":"CPM-T1","material":"CPM-TM1","strand_area":{BARAREA}}"""),
        ("define_grid_system", "define_grid_system", """define_grid_system|{"name":"CPM-GS","type":"Cartesian","origin_x":5,"origin_y":6,"rotation":10,"grids":[{"label":"A","direction":"X","coordinate":0},{"label":"B","direction":"X","coordinate":4},{"label":"1","direction":"Y","coordinate":0}]}"""),
        ("set_reference_geometry", "set_reference_geometry", """set_reference_geometry|{"points":[{"x":1,"y":2,"visible":true}],"planes":[{"z":0.5,"label":"CPM-RP","visible":true}]}"""),
        ("set_project_information", "set_project_information", """set_project_information|{"fields":{"Client Name":"CPM client"}}"""),
        ("order_load_cases", "order_load_cases", """define_load_case|{"name":"CPM-O1","type":"Linear Static","loads":[{"pattern":"{PATTERN}","factor":1}]};;SAVE;;order_load_cases|{"order":["CPM-O1"]}"""),
        ("define_group", "define_group", """define_group|{"name":"CPM-G1"}"""),
        ("define_group rename", "define_group", """define_group|{"name":"CPM-G2"};;SAVE;;define_group|{"name":"CPM-G3","was":"CPM-G2"}"""),
        ("define_group delete", "define_group", """define_group|{"name":"CPM-G4"};;SAVE;;define_group|{"name":"CPM-G4","delete":true}"""),
        // No define_diaphragm or assign_diaphragm_data case: SAFE has no diaphragms, so both are hidden on a SAFE model (Ahmed 2026-12-17).
        ("define_section_cut", "define_section_cut", """define_group|{"name":"CPM-SCG"};;assign_group_data|{"group":"CPM-SCG","objects":["{FLOOR}"]};;SAVE;;define_section_cut|{"name":"CPM-SC1","group":"CPM-SCG"}"""),
        // No define_function case: SAFE has no functions, so the command is hidden on a SAFE model (ToolPrograms, Ahmed 2026-12-17).
        ("define_link", "define_link", """define_link|{"name":"CPM-L1","type":"Linear","dofs":{"U1":{"stiffness":{K}}}}"""),
        ("define_mass_source", "define_mass_source", """define_mass_source|{"name":"CPM-MS1","elements":true,"added_mass":true}"""),
        ("define_work_plane", "define_work_plane", """define_work_plane|{"name":"CPM-WP1","points":[[{X0},{Y0},0],[{X1},{Y0},0],[{X0},{Y1},0]]}"""),
        ("define_table_rows", "define_table_rows", """define_table_rows|{"table":"Load Pattern Definitions","name":"CPM-TP","rows":[{"LoadPat":"CPM-TP","DesignType":"Live","SelfWtMult":"0"}]}"""),
        ("define_e2k_item", "define_e2k_item", """define_e2k_item|{"section":"DATABASE TABLE NAMED SETS","name":"CPM-DBS","lines":["DBTABLESET \"CPM-DBS\"  ISUSERBASEREAC \"No\"  ISALLMODES \"No\"  STARTMODE 1  ENDMODE 12  ISALLBUCKLINGMODES \"No\"  STARTBUCKLINGMODE 1  ENDBUCKLINGMODE 6  MULTISTEP \"Envelopes\"  NLSTATIC \"Envelopes\"  MODALHIST \"Envelopes\"  DIRECTHIST \"Envelopes\"  LOADCOMBO \"Envelopes\"  UNFORMATTED  \"No\"  EXPOSEALL  \"No\"","DBTABLESETTABLEKEY \"CPM-DBS\"  \"Story Definitions\""]}"""),
        ("delete_definition load pattern", "delete_definition", """add_load_pattern|{"name":"CPM-DEL","type":"Live"};;SAVE;;delete_definition|{"kind":"load_pattern","name":"CPM-DEL"}"""),
        ("delete_unused_definitions a slab property", "delete_unused_definitions", """add_section|{"name":"CPM-DELU","kind":"slab","thickness":{THICK},"material":"{MAT}"};;SAVE;;delete_unused_definitions|{"items":[{"kind":"shell_section","name":"CPM-DELU"}]}"""),
        ("rename_definitions load patterns", "rename_definitions", """add_load_pattern|{"name":"CPM-RNM","type":"Live"};;SAVE;;rename_definitions|{"kind":"load_pattern","find":"CPM-RNM","replace":"CPM-RN2"}"""),
        ("delete_definition combination", "delete_definition", """add_combination|{"name":"CPM-DELC","cases":[{"case":"{PATTERN}","factor":1.4}]};;SAVE;;delete_definition|{"kind":"combination","name":"CPM-DELC"}"""),
        ("delete_definition frame section", "delete_definition", """add_section|{"name":"CPM-DELS","kind":"beam","depth":{DEPTH},"width":{WIDTH},"material":"{MAT}"};;SAVE;;delete_definition|{"kind":"frame_section","name":"CPM-DELS"}"""),
        ("delete_definition slab property", "delete_definition", """add_section|{"name":"CPM-DELA","kind":"slab","thickness":{THICK},"material":"{MAT}"};;SAVE;;delete_definition|{"kind":"shell_section","name":"CPM-DELA"}"""),
        ("delete_definition material", "delete_definition", """add_concrete|{"name":"CPM-DELM","fc":{FC},"elastic_modulus":{EC},"unit_weight":{GAMMA}};;SAVE;;delete_definition|{"kind":"material","name":"CPM-DELM"}"""),
        // Loads: patterns, cases, combinations.
        ("add_load_pattern live", "add_load_pattern", """add_load_pattern|{"name":"CPM-LL","type":"Live"}"""),
        ("add_load_pattern super dead", "add_load_pattern", """add_load_pattern|{"name":"CPM-SDL","type":"Super Dead","self_weight":0}"""),
        ("add_load_pattern dead with self weight", "add_load_pattern", """add_load_pattern|{"name":"CPM-DL2","type":"Dead","self_weight":1}"""),
        ("add_load_pattern reducible live", "add_load_pattern", """add_load_pattern|{"name":"CPM-RL","type":"Reducible Live"}"""),
        ("add_load_pattern temperature", "add_load_pattern", """add_load_pattern|{"name":"CPM-TMP","type":"Temperature"}"""),
        ("add_load_pattern other", "add_load_pattern", """add_load_pattern|{"name":"CPM-OTH","type":"Other"}"""),
        ("define_load_pattern new", "define_load_pattern", """define_load_pattern|{"name":"CPM-LP2","type":"Live","self_weight":0}"""),
        ("define_load_pattern rename", "define_load_pattern", """define_load_pattern|{"name":"CPM-LP3","type":"Live"};;SAVE;;define_load_pattern|{"name":"CPM-LP4","was":"CPM-LP3","type":"Live"}"""),
        ("define_load_pattern type", "define_load_pattern", """define_load_pattern|{"name":"CPM-LP5","type":"Live"};;SAVE;;define_load_pattern|{"name":"CPM-LP5","was":"CPM-LP5","type":"Super Dead"}"""),
        ("define_load_case linear static", "define_load_case", """define_load_case|{"name":"CPM-LC1","type":"Linear Static","loads":[{"pattern":"{PATTERN}","factor":1}]}"""),
        ("define_load_case nonlinear static", "define_load_case", """define_load_case|{"name":"CPM-LC2","type":"Nonlinear Static","loads":[{"pattern":"{PATTERN}","factor":1}]}"""),
        ("define_load_case modal", "define_load_case", """define_load_case|{"name":"CPM-MOD","type":"Modal - Eigen","max_modes":12,"min_modes":1}"""),
        ("define_load_case rename", "define_load_case", """define_load_case|{"name":"CPM-LC3","type":"Linear Static","loads":[{"pattern":"{PATTERN}","factor":1}]};;SAVE;;define_load_case|{"name":"CPM-LC4","was":"CPM-LC3","type":"Linear Static","loads":[{"pattern":"{PATTERN}","factor":1}]}"""),
        ("define_hyperstatic_case", "define_hyperstatic_case", """add_load_pattern|{"name":"CPM-PT","type":"Prestress-Final","self_weight":0};;SAVE;;define_hyperstatic_case|{"name":"CPM-HYP","base_case":"CPM-PT","scale":1}"""),
        ("add_combination", "add_combination", """add_combination|{"name":"CPM-U1","cases":[{"case":"{PATTERN}","factor":1.4}]}"""),
        ("define_combination linear add", "define_combination", """define_combination|{"name":"CPM-U2","type":"Linear Add","cases":[{"case":"{PATTERN}","factor":1.2},{"case":"{LIVE}","factor":1.6}]}"""),
        ("define_combination envelope", "define_combination", """define_combination|{"name":"CPM-E1","type":"Envelope","cases":[{"case":"{PATTERN}","factor":1}]}"""),
        ("define_combination SRSS", "define_combination", """define_combination|{"name":"CPM-Q1","type":"SRSS","cases":[{"case":"{PATTERN}","factor":1}]}"""),
        ("define_combination absolute", "define_combination", """define_combination|{"name":"CPM-A1","type":"Absolute Add","cases":[{"case":"{PATTERN}","factor":1}]}"""),
        ("define_combination rename", "define_combination", """define_combination|{"name":"CPM-U3","type":"Linear Add","cases":[{"case":"{PATTERN}","factor":1.4}]};;SAVE;;define_combination|{"name":"CPM-U4","was":"CPM-U3","type":"Linear Add","cases":[{"case":"{PATTERN}","factor":1.4}]}"""),
        ("convert_combo_to_nonlinear", "convert_combo_to_nonlinear", """add_combination|{"name":"CPM-NL","cases":[{"case":"{PATTERN}","factor":1.4}]};;SAVE;;convert_combo_to_nonlinear|{"name":"CPM-NL"}"""),
        ("set_load_cases_to_run", "set_load_cases_to_run", """set_load_cases_to_run|{"not_run":["{CASE}"]}"""),
        ("set_live_load_reduction None", "set_live_load_reduction", """set_live_load_reduction|{"method":"Code","code":"ASCE7-10"};;SAVE;;set_live_load_reduction|{"method":"None"}"""),
        ("set_live_load_reduction Code", "set_live_load_reduction", """set_live_load_reduction|{"method":"Code","code":"ASCE7-10"}"""),
        ("set_live_load_reduction User", "set_live_load_reduction", """set_live_load_reduction|{"method":"User","rate":0.0086,"min_area":14,"default_min":false,"single":0.5,"multiple":0.4,"all_forces":true}"""),
        ("set_lateral_load", "set_lateral_load", """set_lateral_load|{"name":"CPM-EQ","kind":"seismic","code":"User Coefficient","values":{"C":"0.05"}}"""),
        // Drawing (Draw menu).
        ("add_joints", "add_joints", """add_joints|{"points":[[{X0},{Y0}]],"stories":["{STORY}"]}"""),
        ("add_beams new joints", "add_beams", """add_beams|{"lines":[[{X0},{Y0},{X2},{Y0}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}"""),
        ("add_beams between existing points", "add_beams", """add_beams|{"lines":[[{AX},{AY},{BX},{BY}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}"""),
        ("add_frames_by_points", "add_frames_by_points", """add_frames_by_points|{"frames":[[{X0},{Y3},{Z},{X2},{Y3},{Z}]],"section":"{BEAMSEC}"}"""),
        ("add_columns", "add_columns", """add_columns|{"points":[[{X4},{Y4}]],"stories":["{STORY}"],"section":"{COLSEC}"}"""),
        ("add_braces", "add_braces", """add_braces|{"braces":[[{X0},{Y5},{X2},{Y5}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}"""),
        ("add_slabs four corners", "add_slabs", """add_slabs|{"outlines":[[[{X0},{Y6}],[{X2},{Y6}],[{X2},{Y8}],[{X0},{Y8}]]],"stories":["{STORY}"],"section":"{SLABSEC}"}"""),
        ("add_slabs three corners", "add_slabs", """add_slabs|{"outlines":[[[{X3},{Y6}],[{X5},{Y6}],[{X3},{Y8}]]],"stories":["{STORY}"],"section":"{SLABSEC}"}"""),
        ("add_slabs five corners", "add_slabs", """add_slabs|{"outlines":[[[{X6},{Y6}],[{X8},{Y6}],[{X9},{Y7}],[{X8},{Y8}],[{X6},{Y8}]]],"stories":["{STORY}"],"section":"{SLABSEC}"}"""),
        ("add_areas_by_points", "add_areas_by_points", """add_areas_by_points|{"areas":[[[{X0},{Y9},{Z}],[{X2},{Y9},{Z}],[{X2},{Y11},{Z}],[{X0},{Y11},{Z}]]],"section":"{SLABSEC}"}"""),
        ("add_areas_between_lines", "add_areas_between_lines", """add_beams|{"lines":[[{X4},{Y9},{X6},{Y9}],[{X4},{Y11},{X6},{Y11}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}=>L;;SAVE;;add_areas_between_lines|{"frames":["{L}","{L2}"],"section":"{SLABSEC}"}"""),
        ("quick_area_around_point", "quick_area_around_point", """quick_area_around_point|{"at":[{X8},{Y10}],"x":{U},"y":{U},"stories":["{STORY}"],"section":"{SLABSEC}"}"""),
        ("add_walls", "add_walls", """add_walls|{"lines":[[{X0},{Y12},{X2},{Y12}]],"stories":["{STORY}"],"section":"{WALLSEC}"}"""),
        ("add_wall_openings", "add_wall_openings", """add_walls|{"lines":[[{X3},{Y12},{X7},{Y12}]],"stories":["{STORY}"],"section":"{WALLSEC}"}=>W;;SAVE;;add_wall_openings|{"openings":[{"wall":"{W}","from":{U},"sill":{SILL},"width":{U},"height":{SILL}}]}"""),
        ("divide_walls_for_openings", "divide_walls_for_openings", """add_walls|{"lines":[[{X8},{Y12},{X12},{Y12}]],"stories":["{STORY}"],"section":"{WALLSEC}"}=>W;;add_wall_openings|{"openings":[{"wall":"{W}","from":{U},"sill":{SILL},"width":{U},"height":{SILL}}]};;SAVE;;divide_walls_for_openings|{"objects":["{W}"]}"""),
        ("draw_opening", "draw_opening", """draw_opening|{"name":"CPM-OP1","story":"{STORY}","points":[[{IX0},{IY0}],[{IX1},{IY0}],[{IX1},{IY1}],[{IX0},{IY1}]]}"""),
        ("draw_opening delete", "draw_opening", """draw_opening|{"name":"CPM-OP2","story":"{STORY}","points":[[{IX0},{IY0}],[{IX1},{IY0}],[{IX1},{IY1}],[{IX0},{IY1}]]};;SAVE;;draw_opening|{"name":"CPM-OP2","delete":true}"""),
        ("define_strip", "define_strip", """define_strip|{"name":"CPM-STR1","story":"{STORY}","layer":"A","points":[[{IX0},{IY0}],[{IX1},{IY0}]],"width_left":{U},"width_right":{U}}"""),
        ("lay_out_slab strip widths", "lay_out_slab", """define_strip|{"name":"CPM-STR3","story":"{STORY}","layer":"A","points":[[{IX0},{IY0}],[{IX1},{IY0}]],"width_left":{U},"width_right":{U}};;SAVE;;lay_out_slab|{"what":"strip_widths","strips":["CPM-STR3"],"widths":[{U},{U},{U2},{U2}]}"""),
        ("define_strip delete", "define_strip", """define_strip|{"name":"CPM-STR2","story":"{STORY}","layer":"B","points":[[{IX0},{IY0}],[{IX0},{IY1}]],"width_left":{U},"width_right":{U}};;SAVE;;define_strip|{"name":"CPM-STR2","delete":true}"""),
        ("draw_slab_rebar", "draw_slab_rebar", """draw_slab_rebar|{"name":"CPM-RB1","story":"{STORY}","from":[{IX0},{IY0}],"to":[{IX1},{IY0}],"width_left":{U},"width_right":{U},"layer":"A","bar_size":"{BAR}","material":"{REBARMAT}","total_bars":6}"""),
        ("draw_panel_object slab panel", "draw_panel_object", """draw_panel_object|{"kind":"slab_panel","name":"CPM-SP1","story":"{STORY}","points":[[{IX0},{IY0}],[{IX1},{IY0}],[{IX1},{IY1}]]}"""),
        ("draw_panel_object support line", "draw_panel_object", """draw_panel_object|{"kind":"support_line","name":"CPM-SL1","story":"{STORY}","points":[[{IX0},{IY0}],[{IX1},{IY0}]]}"""),
        ("draw_tendon", "draw_tendon", """define_material_data|{"name":"CPM-TM2","type":"Tendon","values":{"E":{ES},"Fy":{FPY},"Fu":{FPU}}};;define_tendon_section|{"name":"CPM-T2","material":"CPM-TM2","strand_area":{BARAREA}};;add_load_pattern|{"name":"CPM-PTT","type":"Prestress-Transfer","self_weight":0};;add_load_pattern|{"name":"CPM-PTF","type":"Prestress-Final","self_weight":0};;SAVE;;draw_tendon|{"name":"CPM-TD1","story":"{STORY}","points":[[{IX0},{IY0}],[{IX1},{IY0}]],"spans":[{"depth_left":{COVER},"depth_low":{OFFSET},"depth_right":{COVER}}],"section":"CPM-T2","strands":4}"""),
        ("set_slab_line_release", "set_slab_line_release", """set_slab_line_release|{"name":"CPM-SLR1","story":"{STORY}","points":[[{IX0},{IY0}],[{IX1},{IY0}]],"moment_left":true}"""),
        ("set_punching_overwrite", "set_punching_overwrite", """set_punching_overwrite|{"point":"{COLPOINT}","story":"{STORY}","check":"No"}"""),
        ("add_dimension_lines", "add_dimension_lines", """add_dimension_lines|{"lines":[[{X0},{Y0},{X2},{Y0}]],"offset":{U}}"""),
        ("delete_dimension_lines", "delete_dimension_lines", """add_dimension_lines|{"lines":[[{X0},{Y1},{X2},{Y1}]],"offset":{U}};;SAVE;;delete_dimension_lines|{"numbers":[1]}"""),
        ("add_links", "add_links", """define_link|{"name":"CPM-L2","type":"Linear","dofs":{"U1":{"stiffness":{K}}}};;SAVE;;add_links|{"links":[[{X0},{Y2},{X1},{Y2}]],"stories":["{STORY}"],"property":"CPM-L2"}"""),
        ("assign_links", "assign_links", """define_link|{"name":"CPM-L3","type":"Linear","dofs":{"U1":{"stiffness":{K}}}};;add_links|{"links":[[{X2},{Y2},{X3},{Y2}]],"stories":["{STORY}"],"property":"CPM-L3"}=>K;;SAVE;;assign_links|{"links":["{K}"],"angle":45}"""),
        ("edit_links reverse", "edit_links", """define_link|{"name":"CPM-L4","type":"Linear","dofs":{"U1":{"stiffness":{K}}}};;add_links|{"links":[[{X4},{Y2},{X5},{Y2}]],"stories":["{STORY}"],"property":"CPM-L4"}=>K;;SAVE;;edit_links|{"links":["{K}"],"action":"reverse"}"""),
        ("add_grids X", "add_grids", """add_grids|{"grids":[{"label":"CPM-GX","direction":"X","coordinate":{X12}}]}"""),
        ("add_grids Y", "add_grids", """add_grids|{"grids":[{"label":"CPM-GY","direction":"Y","coordinate":{Y12}}]}"""),
        ("define_grids", "define_grids", """define_grids|{"grids":{GRIDS}}"""),
        ("add_stories", "add_stories", """add_stories|{"stories":[{"name":"CPM-S1","height":{HEIGHT}}]}"""),
        ("define_stories rename", "define_stories", """define_stories|{"stories":{STORIES}}"""),
        ("add_template", "add_template", """add_grids|{"grids":[{"label":"CPM-GA","direction":"X","coordinate":{X6}},{"label":"CPM-G1","direction":"Y","coordinate":{Y4}}]};;define_material|{"name":"C30/37","fc":{FC},"elastic_modulus":{EC},"unit_weight":{GAMMA}};;add_template|{"kind":"flat_slab","x":{X6},"y":{Y4},"story":"{STORY}","top_story":"{STORY}","bottom_story":"{STORY}"}"""),
        // Assign menu.
        ("set_section frame", "set_section", """set_section|{"frames":["{BEAM}"],"section":"{FRAMESEC2}"}"""),
        ("set_section area", "set_section", """set_section|{"areas":["{FLOOR}"],"section":"{SLABSEC2}"}"""),
        ("set_supports pinned", "set_supports", """set_supports|{"type":"pinned","points":["{JOINT}"]}"""),
        ("set_supports fixed", "set_supports", """set_supports|{"type":"pinned","points":["{JOINT}"]};;SAVE;;set_supports|{"type":"fixed","points":["{JOINT}"]}"""),
        ("set_supports free", "set_supports", """set_supports|{"type":"free","points":["{HELD}"]}"""),
        ("assign_joint_data restraint", "assign_joint_data", """assign_joint_data|{"objects":["{JOINT}"],"restraint":["UX","UY","UZ"]}"""),
        ("assign_joint_data spring", "assign_joint_data", """define_spring|{"kind":"point","name":"CPM-PS2","values":{"UZ":{K}}};;SAVE;;assign_joint_data|{"objects":["{JOINT}"],"spring":"CPM-PS2"}"""),
        ("assign_frame_data modifiers", "assign_frame_data", """assign_frame_data|{"objects":["{BEAM}"],"modifiers":{"I2MOD":0.35,"I3MOD":0.35,"JMOD":0.5}}"""),
        ("assign_frame_data releases", "assign_frame_data", """assign_frame_data|{"objects":["{BEAM}"],"release_j":["M3"]}"""),
        ("assign_frame_data angle", "assign_frame_data", """assign_frame_data|{"objects":["{BEAM}"],"angle":30}"""),
        ("assign_frame_data cardinal", "assign_frame_data", """assign_frame_data|{"objects":["{BEAM}"],"cardinal":8};;SAVE;;assign_frame_data|{"objects":["{BEAM}"],"cardinal":5}"""),
        ("assign_frame_data end offsets", "assign_frame_data", """assign_frame_data|{"objects":["{BEAM}"],"offset_i":{OFFSET},"offset_j":{OFFSET},"rigid_zone":0.5}"""),
        ("assign_frame_data line spring", "assign_frame_data", """define_spring|{"kind":"line","name":"CPM-LS2","values":{"U3":{K}}};;SAVE;;assign_frame_data|{"objects":["{BEAM}"],"spring":"CPM-LS2"}"""),
        ("assign_shell_data modifiers", "assign_shell_data", """assign_shell_data|{"objects":["{FLOOR}"],"modifiers":{"M11MOD":0.25,"M22MOD":0.25,"M12MOD":0.25}}"""),
        ("assign_shell_data area spring", "assign_shell_data", """define_spring|{"kind":"area","name":"CPM-AS2","values":{"U3":{KA}}};;SAVE;;assign_shell_data|{"objects":["{FLOOR}"],"spring":"CPM-AS2"}"""),
        ("assign_shell_data opening", "assign_shell_data", """assign_shell_data|{"objects":["{FLOOR2}"],"opening":true}"""),
        ("assign_group_data", "assign_group_data", """define_group|{"name":"CPM-G5"};;SAVE;;assign_group_data|{"group":"CPM-G5","objects":["{BEAM}","{FLOOR}"]}"""),
        ("assign_group_data joints", "assign_group_data", """define_group|{"name":"CPM-G6"};;SAVE;;assign_group_data|{"group":"CPM-G6","objects":["{JOINT}"],"joints":true}"""),
        ("assign_group_data remove", "assign_group_data", """define_group|{"name":"CPM-G7"};;assign_group_data|{"group":"CPM-G7","objects":["{BEAM}","{BEAM2}"]};;SAVE;;assign_group_data|{"group":"CPM-G7","objects":["{BEAM}"],"remove":true}"""),
        ("assign_shell_load_set", "assign_shell_load_set", """assign_shell_load_set|{"objects":["{FLOOR}"],"set":"CPM-SET"}"""),
        ("set_loads frame", "set_loads", """set_loads|{"frames":["{BEAM}"],"pattern":"{PATTERN}","value":{LINELOAD},"add":true}"""),
        ("set_loads area", "set_loads", """set_loads|{"areas":["{FLOOR}"],"pattern":"{PATTERN}","value":{AREALOAD},"add":true}"""),
        ("assign_object_loads joint force", "assign_object_loads", """assign_object_loads|{"kind":"joint_force","pattern":"{PATTERN}","objects":["{JOINT}"],"values":{"fz":{PLOAD}}}"""),
        ("assign_object_loads joint force and moments", "assign_object_loads", """assign_object_loads|{"kind":"joint_force","pattern":"{PATTERN}","objects":["{JOINT}"],"values":{"fx":{PLOAD},"fy":{PLOAD},"fz":{PLOAD},"mx":{PLOAD},"my":{PLOAD}}}"""),
        ("assign_object_loads joint displacement", "assign_object_loads", """assign_object_loads|{"kind":"joint_displacement","pattern":"{PATTERN}","objects":["{HELD}"],"values":{"uz":-0.01}}"""),
        ("assign_object_loads frame point", "assign_object_loads", """assign_object_loads|{"kind":"frame_point","pattern":"{PATTERN}","objects":["{BEAM}"],"values":{"value":{PLOAD},"distance":0.5},"dir":"GRAV"}"""),
        ("assign_object_loads frame uniform gravity", "assign_object_loads", """assign_object_loads|{"kind":"frame_uniform","pattern":"{PATTERN}","objects":["{BEAM}"],"values":{"value":{LINELOAD}},"dir":"GRAV"}"""),
        ("assign_object_loads frame uniform local 2", "assign_object_loads", """assign_object_loads|{"kind":"frame_uniform","pattern":"{PATTERN}","objects":["{BEAM}"],"values":{"value":{LINELOAD}},"dir":"2"}"""),
        ("assign_object_loads frame trapezoid", "assign_object_loads", """assign_object_loads|{"kind":"frame_trapezoid","pattern":"{PATTERN}","objects":["{BEAM}"],"values":{"start":{LINELOAD},"end":{LINELOAD2},"from":0.25,"to":0.75},"dir":"GRAV"}"""),
        ("assign_object_loads frame temperature", "assign_object_loads", """assign_object_loads|{"kind":"frame_temperature","pattern":"{PATTERN}","objects":["{BEAM}"],"values":{"temperature":20}}"""),
        ("assign_object_loads shell uniform", "assign_object_loads", """assign_object_loads|{"kind":"shell_uniform","pattern":"{PATTERN}","objects":["{FLOOR}"],"values":{"value":{AREALOAD}},"dir":"GRAV"}"""),
        ("assign_object_loads shell temperature", "assign_object_loads", """assign_object_loads|{"kind":"shell_temperature","pattern":"{PATTERN}","objects":["{FLOOR}"],"values":{"temperature":20}}"""),
        ("assign_object_loads shell temperature gradient", "assign_object_loads", """assign_object_loads|{"kind":"shell_temperature","pattern":"{PATTERN}","objects":["{FLOOR}"],"values":{"temperature":0,"gradient":0.5}}"""),
        ("assign_object_loads delete existing", "assign_object_loads", """assign_object_loads|{"kind":"shell_uniform","pattern":"{PATTERN}","objects":["{FLOOR}"],"values":{"value":{AREALOAD}},"dir":"GRAV"};;SAVE;;assign_object_loads|{"kind":"shell_uniform","pattern":"{PATTERN}","objects":["{FLOOR}"],"how":"delete"}"""),
        ("paste_object_loads frame", "paste_object_loads", """add_beams|{"lines":[[{X0},{Y4},{X2},{Y4}],[{X0},{Y6},{X2},{Y6}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}=>P;;set_loads|{"frames":["{P}"],"pattern":"{PATTERN}","value":{LINELOAD},"add":true};;SAVE;;paste_object_loads|{"from":"{P}","objects":["{P2}"],"types":["UNIFF"]}"""),
        ("paste_object_loads shell", "paste_object_loads", """assign_object_loads|{"kind":"shell_uniform","pattern":"{PATTERN}","objects":["{FLOOR}"],"values":{"value":{AREALOAD}},"dir":"GRAV"};;SAVE;;paste_object_loads|{"from":"{FLOOR}","objects":["{FLOOR2}"],"types":["UNIFF"]}"""),
        // Edit menu.
        ("delete_objects frame", "delete_objects", """delete_objects|{"frames":["{BEAM}"]}"""),
        ("delete_objects area", "delete_objects", """delete_objects|{"areas":["{FLOOR}"]}"""),
        ("move_objects in plan", "move_objects", """add_beams|{"lines":[[{X0},{Y4},{X2},{Y4}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}=>M;;SAVE;;move_objects|{"objects":["{M}"],"dx":{U},"dy":{U}}"""),
        ("replicate_objects linear", "replicate_objects", """replicate_objects|{"objects":["{BEAM}"],"mode":"linear","dx":0,"dy":{U},"number":1}"""),
        ("divide_frames", "divide_frames", """add_beams|{"lines":[[{X0},{Y7},{X4},{Y7}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}=>D;;SAVE;;divide_frames|{"objects":["{D}"],"parts":2}"""),
        ("add_dxf_model", "add_dxf_model", """add_dxf_model|{"kind":"plan","story":"{STORY}","frames":[[{X5},{Y5},{STORYZ},{X7},{Y5},{STORYZ}]],"areas":[[[{X5},{Y5},{STORYZ}],[{X7},{Y5},{STORYZ}],[{X7},{Y7},{STORYZ}],[{X5},{Y7},{STORYZ}]]],"beam":"{BEAMSEC}","column":"{BEAMSEC}","brace":"{BEAMSEC}","floor":"{SLABSEC}"}"""),
        ("beams_to_slabs", "beams_to_slabs", """add_section|{"name":"CPM-BS","kind":"beam","depth":{DEPTH},"width":{WIDTH},"material":"{MAT}"};;add_beams|{"lines":[[{X5},{Y5},{X7},{Y5}]],"stories":["{STORY}"],"section":"CPM-BS"}=>J;;SAVE;;beams_to_slabs|{"objects":["{J}"]}"""),
        ("join_frames", "join_frames", """add_beams|{"lines":[[{X5},{Y5},{X7},{Y5}],[{X7},{Y5},{X9},{Y5}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}=>J;;SAVE;;join_frames|{"objects":["{J}","{J2}"]}"""),
        ("merge_joints", "merge_joints", """add_joints|{"points":[[{X10},{Y0}],[{X10E},{Y0}]],"stories":["{STORY}"]}=>P;;SAVE;;merge_joints|{"joints":["{P:point}","{P2:point}"],"tolerance":{TOL}}"""),
        ("align_joints x", "align_joints", """add_joints|{"points":[[{X11},{Y1}]],"stories":["{STORY}"]}=>P;;SAVE;;align_joints|{"mode":"x","joints":[[{X11},{Y1},"{STORY}"]],"value":{X12}}"""),
        ("reshape_object beam end", "reshape_object", """add_beams|{"lines":[[{X0},{Y10},{X2},{Y10}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}=>R;;SAVE;;reshape_object|{"object":"{R}","from":[{X2},{Y10}],"to":[{X3},{Y11}]}"""),
        ("reshape_object floor corner", "reshape_object", """add_slabs|{"outlines":[[[{X9},{Y9}],[{X11},{Y9}],[{X11},{Y11}],[{X9},{Y11}]]],"stories":["{STORY}"],"section":"{SLABSEC}"}=>R;;SAVE;;reshape_object|{"object":"{R}","from":[{X11},{Y11}],"to":[{X12},{Y12}]}"""),
        ("replace_floors", "replace_floors", """replace_floors|{"objects":["{FLOOR}"],"outlines":{SPLIT}}"""),
        // SAFE's curved objects, ETABS's own record (Ahmed 2027-01-02).
        ("set_curve Circular Curve", "set_curve", """add_beams|{"lines":[[{X0},{Y8},{X4},{Y8}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}=>V;;SAVE;;set_curve|{"object":"{V}","type":"Circular Curve","through":[[{X2},{Y9}]]}"""),
        ("set_curve Multilinear Curve", "set_curve", """add_beams|{"lines":[[{X0},{Y8},{X4},{Y8}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}=>V;;SAVE;;set_curve|{"object":"{V}","type":"Multilinear Curve","through":[[{X1},{Y9}],[{X3},{Y9}]]}"""),
        ("set_curve Spline Curve", "set_curve", """add_beams|{"lines":[[{X0},{Y8},{X4},{Y8}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}=>V;;SAVE;;set_curve|{"object":"{V}","type":"Spline Curve","through":[[{X1},{Y9}],[{X3},{Y9}]],"tension":0.5}"""),
        ("set_curve Bezier Curve", "set_curve", """add_beams|{"lines":[[{X0},{Y8},{X4},{Y8}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}=>V;;SAVE;;set_curve|{"object":"{V}","type":"Bezier Curve","through":[[{X1},{Y9}],[{X3},{Y9}]]}"""),
        ("set_curve slab edge", "set_curve", """add_slabs|{"outlines":[[[{X0},{Y8}],[{X4},{Y8}],[{X4},{Y11}],[{X0},{Y11}]]],"stories":["{STORY}"],"section":"{SLABSEC}"}=>V;;SAVE;;set_curve|{"object":"{V}","edge":1,"type":"Circular Curve","through":[[{X2},{Y7}]]}"""),
        ("reverse_frames", "reverse_frames", """add_beams|{"lines":[[{X0},{Y8},{X2},{Y8}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}=>V;;SAVE;;reverse_frames|{"objects":["{V}"]}"""),
        ("reverse_objects area", "reverse_objects", """reverse_objects|{"kind":"area","objects":["{FLOOR}"]}"""),
        ("relabel_objects", "relabel_objects", """add_beams|{"lines":[[{X0},{Y4},{X2},{Y4}],[{X0},{Y6},{X2},{Y6}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}=>L;;SAVE;;delete_objects|{"frames":["{L}"]};;SAVE;;relabel_objects|{}"""),
        ("edit_model_text", "edit_model_text", """edit_model_text|{"section":"LOAD PATTERNS","text":"{PATTERNTEXT}"}"""),
        ("set_program_form", "set_program_form", """set_program_form|{"design":"slab","code":"ACI 318-14"};;SAVE;;set_program_form|{"design":"slab","code":"ACI 318-19"}"""),
    ];

    static void Run(string model, string report)
    {
        Directory.CreateDirectory(report);
        var stem = Path.GetFileNameWithoutExtension(model);
        var live = Path.Combine(report, $"every-option-live-{stem}.txt");
        File.WriteAllText(live, "");
        var rows = new List<(string Case, string Outcome, string Detail)>();
        void Row(string c, string o, string d) { rows.Add((c, o, d)); File.AppendAllText(live, $"{c}\t{o}\t{d.Replace('\n', ' ')}\n"); }
        var only = Environment.GetEnvironmentVariable("CPM_SAFE_EVERY_ONLY") is { Length: > 0 } rx ? new System.Text.RegularExpressions.Regex(rx) : null;
        // A file the Engine does not read: every case FAILED at once with the reader's reason (0.4.114 report gap F6).
        if (ModelReadable.Why(model) is { } unread)
        {
            foreach (var (name, _, _) in Cases.Where(c => only is null || only.IsMatch(c.Name))) Row(name, "FAILED", ModelReadable.Failure(model, unread));
            throw new Exception($"{rows.Count} of {rows.Count} cases FAILED: " + ModelReadable.Failure(model, unread));
        }
        var map = Map(model);
        // CPM_SHARD_IN=i/n: every n-th case from the i-th, as CPM_SHARD does for whole tests (this list is one test).
        var shard = Environment.GetEnvironmentVariable("CPM_SHARD_IN")?.Split('/').Select(int.Parse).ToArray() is [var i, var n] ? (i, n) : (0, 1);
        foreach (var (name, tool, steps) in Cases.Where((_, at) => at % shard.Item2 == shard.Item1))
        {
            if (only is not null && !only.IsMatch(name)) continue;
            // A case that calls a command hidden on a SAFE model (ToolPrograms: links, braces, auto lateral loads, dimension
            // lines, work planes...) tests what SAFE has not: SAFE's chat never offers it, so it is not run (Ahmed 2026-12-17,
            // "hide what SAFE has not"; the 2026-12-21 recount counted 11 such cases as refusals).
            if (steps.Split(";;").Select(x => x.Trim()).Where(x => x != "SAVE" && x.Contains('|')).Select(x => x[..x.IndexOf('|')]).Any(t => !ToolPrograms.Has(ProgramOptions.Safe, t))) continue;
            var (outcome, detail) = One(model, map, steps);
            Row(name, outcome, detail);
        }
        foreach (var t in Offered().Where(t => !Cases.Any(c => c.Tool == t) && !NotModelling.ContainsKey(t)))
            Row(t, "NOT CALLED", "no case for this command");
        var md = new System.Text.StringBuilder($"# Every SAFE option on {Path.GetFileName(model)}\n\n| Command and option | Outcome | Detail |\n| --- | --- | --- |\n");
        foreach (var (c, o, d) in rows) md.Append($"| {c} | {o} | {d.Replace("|", "/").Replace('\n', ' ')} |\n");
        string Count(string o) => $"{o.ToLowerInvariant()} {rows.Count(r => r.Outcome == o)}";
        var total = string.Join(", ", new[] { "WRITTEN", "NOTHING TO WRITE", "KEPT BESIDE", "REFUSED", "FAILED", "NOT CALLED" }.Select(Count));
        md.Append($"\n{total}.\n");
        File.AppendAllText(live, "TOTAL\t" + total + "\n");
        File.WriteAllText(Path.Combine(report, $"every-option-{stem}.md"), md.ToString());
        // The same names the ETABS harness writes, for the last model run.
        File.Copy(live, Path.Combine(report, "every-option-live.txt"), true);
        File.WriteAllText(Path.Combine(report, "every-option.md"), md.ToString());
        var bad = rows.Where(r => r.Outcome is not ("WRITTEN" or "KEPT BESIDE")).ToList();
        if (bad.Count > 0) throw new Exception($"{bad.Count} of {rows.Count}: " + string.Join("; ", bad.Take(10).Select(r => $"{r.Case}: {r.Outcome} {r.Detail}")));
    }

    /// <summary>One case on a fresh copy of the model.</summary>
    static (string Outcome, string Detail) One(string model, Dictionary<string, string> map, string steps)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-safe-every-" + Guid.NewGuid().ToString("N")[..10] + ".FDB");
        File.Copy(model, work);
        File.SetAttributes(work, FileAttributes.Normal);
        var folder = Path.Combine(Path.GetTempPath(), "cpm-safe-every-run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var engine = new OfflineEtabs((ProgramModelOpen.ReadItself(work) ?? throw new Exception("the .FDB is not read by CSI ProMax itself")).Model);
            if (engine.Model.Target != ProgramOptions.Safe) throw new Exception("the model read is not SAFE's: " + engine.Model.Target);
            var ctx = new CsiProMax.Assistant.FieldContext(CsiProgram.Safe, folder, engine);
            foreach (var tools in new[] { HandModel.Tools.Values.ToList() }) ctx.Offer(tools);
            string Text() => ModelFile.ToJson(engine.Model);
            var before = Text();
            var vars = new Dictionary<string, string>(map);
            var list = steps.Split(";;");
            for (var i = 0; i < list.Length; i++)
            {
                var step = list[i].Trim();
                if (step == "SAVE")
                {
                    var s = engine.SaveIntoOpenedFile() ?? "";
                    // A setup that sets what the file has already (its beam's insertion point is 8, its code ACI 318-14) has nothing to save.
                    if (!s.StartsWith("Saved", StringComparison.Ordinal) && !s.Contains("already holds the model", StringComparison.Ordinal)) return ("FAILED", "the setup's save: " + s);
                    before = Text();
                    continue;
                }
                var keep = step.LastIndexOf("}=>", StringComparison.Ordinal) is var k and > 0 ? step[(k + 3)..] : null;
                if (keep is not null) step = step[..(step.Length - keep.Length - 2)];
                var bar = step.IndexOf('|');
                var args = Fill(step[(bar + 1)..], vars);
                JsonNode answer;
                try { answer = ctx.Call(step[..bar], args); }
                catch (Exception ex) { return ("REFUSED", $"{step[..bar]}: {ex.Message}"); }
                if (keep is not null)
                {
                    var names = Made(answer);
                    if (names.Count > 0) vars[keep] = names[0];
                    if (names.Count > 1) vars[keep + "2"] = names[1];
                }
            }
            if (Text() == before) return ("NOTHING TO WRITE", $"the input changed nothing in the Engine model ({watch.Elapsed.TotalSeconds:0.0} s)");
            string said;
            try { said = engine.SaveIntoOpenedFile() ?? "not saved into the .FDB"; }
            catch (Exception ex) { return ("REFUSED", "the save: " + ex.Message + (ex.Message.Contains("not one the Engine writes", StringComparison.Ordinal) ? " Changed: " + EngineCases.Changed(before, Text()) : "")); }
            if (said.Contains("already holds", StringComparison.Ordinal)) return ("FAILED", $"silent drop: the Engine model changed but nothing was written into the .FDB ({watch.Elapsed.TotalSeconds:0.0} s)");
            // Slab panels and support lines have no known place in the .FDB (docs/NOT-PROVEN.md): kept beside it and said, and
            // there again when the file is opened.
            if (said.Contains("are saved beside it", StringComparison.Ordinal))
                return PanelsKept.Lines(ProgramModelOpen.ReadItself(work)!.Model).SequenceEqual(PanelsKept.Lines(engine.Model)) ? ("KEPT BESIDE", said) : ("FAILED", "opened again without what was kept beside the file");
            if (!said.StartsWith("Saved", StringComparison.Ordinal)) return ("REFUSED", "the save: " + said);
            // The written file reads back whole, every section byte for byte.
            var file = ProgramFile.Read(work);
            var whole = RecordCoverage.Check(file, RecordLayouts.Shipped(file.Program)).Where(r => !r.Same).ToList();
            if (whole.Count > 0) return ("FAILED", "the written file does not read back whole: " + string.Join("; ", whole.Select(r => $"section {r.Section}: {r.Stopped ?? "not the same"}")));
            if (EngineCases.Reopened(work, engine.Model) is { } lost) return ("FAILED", "opened again, the file is not the Engine's model: " + lost);
            return ("WRITTEN", $"{said} ({watch.Elapsed.TotalSeconds:0.0} s)");
        }
        catch (Exception ex) { return ("FAILED", ex.GetType().Name + ": " + ex.Message); }
        finally
        {
            try { Directory.Delete(folder, true); } catch { }
            foreach (var f in Directory.GetFiles(Path.GetDirectoryName(work)!, Path.GetFileNameWithoutExtension(work) + "*")) try { File.Delete(f); } catch { }
        }
    }

    // The objects a tool made, from its answer: the first list of names in it.
    internal static List<string> Made(JsonNode? answer)
    {
        if (answer is JsonObject o)
            foreach (var key in new[] { "names", "frames", "floors", "areas", "walls", "links", "joints", "points", "objects", "floor" })
                switch (o[key])
                {
                    case JsonArray a when a.Count > 0 && a[0] is JsonValue: return a.Select(n => n!.ToString()).ToList();
                    case JsonValue v when v.TryGetValue<string>(out var one): return [one];
                }
        return [];
    }

    internal static string Fill(string json, Dictionary<string, string> vars)
    {
        // {P:point} is a joint's plan point name alone (merge_joints takes points, add_joints gives "101@Story1"), as the
        // ETABS harness has it (EdbEveryOptionTests).
        foreach (var (k, v) in vars.OrderByDescending(kv => kv.Key.Length)) json = json.Replace("{" + k + ":point}", v.Split('@')[0]).Replace("{" + k + "}", v);
        return json;
    }

    static string N(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The model's own objects and names the cases use.</summary>
    internal static Dictionary<string, string> Map(string model)
    {
        var m = (ProgramModelOpen.ReadItself(model) ?? throw new Exception("not read")).Model;
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        LineKind? KindOf(string label) => m.Lines.Find(o => o.Label == label)?.Kind;
        var story = m.Stories.Count > 1 ? m.Stories[^1].Name : m.Stories[0].Name;
        map["STORY"] = story;
        map["STORYZ"] = N(m.Elevation(m.Stories.Count - 1));
        map["BASESTORY"] = m.Stories[0].Name;
        var beams = m.LineAssigns.Where(a => KindOf(a.Label) == LineKind.Beam && a.Section is { Length: > 0 }).ToList();
        if (beams.Count > 0) { map["BEAM"] = beams[0].Label + "@" + beams[0].Story; map["BEAMLABEL"] = beams[0].Label; map["BEAMSEC"] = beams[0].Section!; }
        if (beams.Count > 1) map["BEAM2"] = beams[1].Label + "@" + beams[1].Story;
        var cols = m.LineAssigns.Where(a => KindOf(a.Label) == LineKind.Column && a.Section is { Length: > 0 }).ToList();
        if (cols.Count > 0) { map["COL"] = cols[0].Label + "@" + cols[0].Story; map["COLSEC"] = cols[0].Section!; }
        var floors = m.AreaAssigns.Where(a => m.Areas.Find(o => o.Label == a.Label) is { Kind: AreaKind.Floor } && a.Section is { Length: > 0 }).ToList();
        if (floors.Count > 0) { map["FLOOR"] = floors[0].Label + "@" + floors[0].Story; map["SLABSEC"] = floors[0].Section!; }
        if (floors.Count > 1) map["FLOOR2"] = floors[1].Label + "@" + floors[1].Story;
        var other = m.AreaAssigns.Select(a => a.Section).FirstOrDefault(s => s is { Length: > 0 } && floors.Count > 0 && s != floors[0].Section);
        map["SLABSEC2"] = other ?? (floors.Count > 0 ? floors[0].Section! : "");
        var frameSecs = m.FrameSections.Select(f => f.Name).ToList();
        map["FRAMESEC"] = frameSecs.FirstOrDefault() ?? "";
        map["FRAMESEC2"] = frameSecs.FirstOrDefault(s => !map.TryGetValue("BEAMSEC", out var b) || s != b) ?? map["FRAMESEC"];
        var joint = m.PointAssigns.FirstOrDefault(p => string.IsNullOrEmpty(p.Restraint) && p.Story == story) ?? m.PointAssigns.First();
        map["JOINT"] = joint.Point + "@" + joint.Story;
        map["POINT"] = joint.Point;
        var held = m.PointAssigns.FirstOrDefault(p => !string.IsNullOrEmpty(p.Restraint));
        map["HELD"] = held is null ? map["JOINT"] : held.Point + "@" + held.Story;
        map["PATTERN"] = m.LoadPatterns.First(p => !p.Name.StartsWith('~')).Name;
        map["LIVE"] = m.LoadPatterns.FirstOrDefault(p => p.Type.Contains("Live", StringComparison.OrdinalIgnoreCase))?.Name ?? map["PATTERN"];
        map["MAT"] = m.Materials.FirstOrDefault(q => q.IsConcrete)?.Name ?? m.Materials[0].Name;
        map["COMBO"] = m.Combos.FirstOrDefault()?.Name ?? "";
        map["CASE"] = m.LoadCases.FirstOrDefault(c => !c.Name.StartsWith('~'))?.Name ?? map["PATTERN"];
        // A free place well outside the model, in its own units, for new objects.
        var xs = m.Points.Select(p => p.X).DefaultIfEmpty(0).ToList();
        var ys = m.Points.Select(p => p.Y).DefaultIfEmpty(0).ToList();
        var span = Math.Max(xs.Max() - xs.Min(), ys.Max() - ys.Min());
        var unit = span > 0 ? span / 20 : 1;
        var (x0, y0) = (xs.Max() + 2 * unit, ys.Min());
        for (var i = 0; i <= 12; i++) { map[$"X{i}"] = N(x0 + i * unit); map[$"Y{i}"] = N(y0 + i * unit); }
        map["U"] = N(unit);
        map["U2"] = N(2 * unit);
        map["X10E"] = N(x0 + 10 * unit + unit / 1000);
        map["TOL"] = N(unit / 100);
        // Values in the model's own units: SAFE 20.1's files are in lb-in or kip-in, SAFE 23's often in kN-m.
        var len = m.Units.Length.ToUpperInvariant();
        var force = m.Units.Force.ToUpperInvariant();
        var l = len switch { "IN" => 1 / 0.0254, "FT" => 1 / 0.3048, "MM" => 1000.0, "CM" => 100.0, _ => 1.0 }; // per m
        var f = force switch { "LB" => 1 / 0.0044482216, "KIP" => 1 / 4.4482216, "N" => 1000.0, "TONF" => 1 / 9.80665, "KGF" => 1 / 0.00980665, _ => 1.0 }; // per kN
        string R(double v) => N(Math.Round(v, 6));
        string Stress(double kPa) => R(kPa * f / (l * l));
        map["FC"] = Stress(28000); map["FC2"] = Stress(35000); map["EC"] = Stress(25000000); map["GAMMA"] = R(24 * f / (l * l * l));
        map["FY"] = Stress(420000); map["FU"] = Stress(620000);
        map["DEPTH"] = R(0.6 * l); map["WIDTH"] = R(0.3 * l); map["THICK"] = R(0.25 * l); map["THICK2"] = R(0.4 * l); map["COVER"] = R(0.04 * l);
        map["SPACING"] = R(0.9 * l); map["HEIGHT"] = R(3 * l); map["SILL"] = R(0.9 * l); map["OFFSET"] = R(0.1 * l);
        map["K"] = R(1000 * f / l); map["KA"] = R(10000 * f / (l * l * l)); map["BARAREA"] = R(0.000491 * l * l); map["BARDIA"] = R(0.025 * l);
        map["LINELOAD"] = R(10 * f / l); map["LINELOAD2"] = R(20 * f / l); map["AREALOAD"] = R(2.5 * f / (l * l)); map["PLOAD"] = R(50 * f);
        map["ES"] = Stress(200000000); map["FPY"] = Stress(1670000); map["FPU"] = Stress(1860000);
        map["REBARMAT"] = m.Materials.FirstOrDefault(q => q.Type.Equals("Rebar", StringComparison.OrdinalIgnoreCase))?.Name ?? map["MAT"];
        // The load patterns as the .e2k's LOAD PATTERNS section holds them, with one more.
        map["PATTERNTEXT"] = string.Join("\\n", m.LoadPatterns.Select(q => $"LOADPATTERN \\\"{q.Name}\\\"  TYPE  \\\"{q.Type}\\\"  SELFWEIGHT  {N(q.SelfWeight)}").Append("LOADPATTERN \\\"CPM-TXT\\\"  TYPE  \\\"Live\\\"  SELFWEIGHT  0"));
        // The model's own bar sizes as the Engine reads them (a SAFE 23 file names them 6, 8, 10...; 0.4.115 test: '#8' refused).
        map["BAR"] = CsiProMax.Model.DefineTables.RebarSizes(m).Select(x => x.Name).FirstOrDefault() ?? (m.DefinitionTables is { } dt && dt.TryGetValue("Reinforcing Bar Sizes", out var bars) && bars.Count > 0 && bars[0].TryGetValue("Name", out var bn) ? bn : "#8");
        // The story's elevation and objects.
        var zs = m.Stories[0].Elevation + m.Stories.TakeWhile(q => q.Name != story).Sum(q => q.Height) + (m.Stories.Count > 1 ? m.Stories.First(q => q.Name == story).Height : 0);
        map["Z"] = N(zs);
        map["WALLSEC"] = m.AreaAssigns.Where(a => m.Areas.Find(o => o.Label == a.Label) is { Kind: AreaKind.Wall }).Select(a => a.Section).FirstOrDefault(x => x is { Length: > 0 }) ?? map["SLABSEC"];
        if (!map.ContainsKey("COLSEC")) map["COLSEC"] = map["FRAMESEC"];
        if (!map.ContainsKey("BEAMSEC")) map["BEAMSEC"] = map["FRAMESEC"];
        if (!map.ContainsKey("BEAM")) { map["BEAM"] = map.GetValueOrDefault("COL") ?? ""; }
        if (!map.ContainsKey("BEAM2")) map["BEAM2"] = map["BEAM"];
        if (!map.ContainsKey("FLOOR2")) map["FLOOR2"] = map.GetValueOrDefault("FLOOR") ?? "";
        // Two existing points of a floor's first edge, for a beam between existing points.
        var floorArea = floors.Count > 0 ? m.Areas.Find(o => o.Label == floors[0].Label) : null;
        var corners = floorArea?.PointNames.Select(n => m.Points.Find(p => p.Name == n)).Where(p => p is not null).ToList() ?? [];
        if (corners.Count >= 3) { map["AX"] = N(corners[0]!.X); map["AY"] = N(corners[0]!.Y); map["BX"] = N(corners[2]!.X); map["BY"] = N(corners[2]!.Y); }
        else { map["AX"] = N(xs.Min()); map["AY"] = N(ys.Min()); map["BX"] = N(xs.Max()); map["BY"] = N(ys.Max()); }
        // Points inside the model's plan, for openings, strips, rebar, tendons and line releases.
        double Xi(double t) => xs.Min() + t * (xs.Max() - xs.Min());
        double Yi(double t) => ys.Min() + t * (ys.Max() - ys.Min());
        map["IX0"] = N(Math.Round(Xi(0.3), 3)); map["IX1"] = N(Math.Round(Xi(0.45), 3)); map["IY0"] = N(Math.Round(Yi(0.3), 3)); map["IY1"] = N(Math.Round(Yi(0.45), 3));
        // A column's top point.
        var colLine = cols.Count > 0 ? m.Lines.Find(o => o.Label == cols[0].Label) : null;
        map["COLPOINT"] = colLine?.PointI ?? joint.Point;
        // The model's grids with one more line, and its stories with the top one renamed.
        var grids = new JsonArray();
        foreach (var g in m.Grids.Where(g => g.System is null)) grids.Add(new JsonObject { ["label"] = g.Label, ["direction"] = g.Direction, ["coordinate"] = g.Coordinate });
        grids.Add(new JsonObject { ["label"] = "CPM-G9", ["direction"] = "X", ["coordinate"] = x0 + 12 * unit });
        map["GRIDS"] = grids.ToJsonString();
        var stories = new JsonArray();
        foreach (var q in m.Stories.Skip(1)) stories.Add(new JsonObject { ["name"] = q.Name == m.Stories[^1].Name ? "CPM-TOP" : q.Name, ["height"] = q.Height, ["was"] = q.Name });
        map["STORIES"] = stories.ToJsonString();
        // The floor split in two along its first and third corners' middle (four corners), for replace_floors.
        if (corners.Count == 4)
        {
            var c = corners.Select(p => (p!.X, p.Y)).ToList();
            (double, double) Mid((double X, double Y) a, (double X, double Y) b) => ((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            var m01 = Mid(c[0], c[1]); var m32 = Mid(c[3], c[2]);
            string P((double X, double Y) q) => $"[{N(q.X)},{N(q.Y)}]";
            map["SPLIT"] = $"[[{P(c[0])},{P(m01)},{P(m32)},{P(c[3])}],[{P(m01)},{P(c[1])},{P(c[2])},{P(m32)}]]";
        }
        else map["SPLIT"] = "[]";
        return map;
    }
}
