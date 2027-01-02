using System.Text.RegularExpressions;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The one place that says which programs a tool's item exists in. A tool listed here is hidden from the chat on a model
/// of a program it is not in, and the Modeler field steps leave it out there; a tool not listed is in every program.
/// Ahmed (2026-12-06): "we said we will hide all options that are not applicable": an option a program does not have is
/// hidden on that program's model, not offered and then refused, as the Modeler's menus already do. A hidden tool that
/// is called anyway (an older chat, a saved recipe) still answers with the refusal, before it reads its input.
/// (every-command test 2026-12-06)
/// </summary>
public static class ToolPrograms
{
    private const string Etabs = ProgramOptions.Etabs, Sap = ProgramOptions.Sap2000, Safe = ProgramOptions.Safe;

    /// <summary>A tool's programs and what it is, in words: "{0} has no {What}" is its refusal; Hint, when the
    /// program has another way to the same thing, says it.</summary>
    private sealed record Only(string[] Programs, string What, IReadOnlyDictionary<string, string>? Hint = null);

    private static readonly Dictionary<string, string> NoHint = [];

    // Each entry comes from the program's own menus and the refusals the tools already gave (the every-command test on
    // P01 and Model-B and the edit-carry test, 2026-12-03 to 2026-12-06). Tools SAP2000 26.3 may have in its own way
    // (curved frames, Quick Draw Area, links) are left out until their SAP2000
    // files are captured: they stay offered and say no on their own.
    private static readonly Dictionary<string, Only> Table = new(StringComparer.Ordinal)
    {
        // Wall openings: SAP2000's areas have no opening kind and its Draw menu no Draw Wall Openings.
        ["add_wall_openings"] = new([Etabs, Safe], "wall openings", new Dictionary<string, string> { [Sap] = "draw the wall as the areas round the opening (add_walls / draw areas), as in SAP2000 itself" }),
        // SAP2000 26.3 has no dimension lines and no steel connection settings (its menus on the PC, pc-captures/sap-kinds-am,
        // 2026-12-06).
        // SAFE has them: Draw Dimension Lines, the Reference Points and Edit Grid System Data forms, Shell Uniform Load Sets,
        // Project Information and the Load Cases arrows are all in SAFE 20.1's own pictures (reference-forms/safe). They were hidden
        // on a SAFE model, so the Engine's own forms were refused on OK (every-button run, Ahmed 2026-12-30).
        ["add_dimension_lines"] = new([Etabs, Safe], "dimension lines"),
        ["delete_dimension_lines"] = new([Etabs, Safe], "dimension lines"),
        ["set_connection_preferences"] = new([Etabs], "Steel Connection Design"),
        // The Design menu's own commands; SAFE picks its combinations in its own form (safeCombos) and has no design groups.
        ["design_menu"] = new([Etabs, Sap], "Design menu of frame designs"),
        ["set_design_menu"] = new([Etabs, Sap], "Design menu of frame designs"),
        // Pier and spandrel labels are for ETABS's shear wall design; SAP2000 and SAFE have none (edit-carry test).
        ["define_pier_spandrel"] = new([Etabs], "pier or spandrel labels"),
        ["assign_pier_spandrel_data"] = new([Etabs], "pier or spandrel labels"),
        // Define > P-Delta Options is ETABS's; SAP2000 takes P-Delta in a load case.
        ["define_pdelta"] = new([Etabs], "P-Delta Options", new Dictionary<string, string> { [Sap] = "give a nonlinear static load case P-Delta instead (define_load_case with geometric \"P-Delta\") and start the other cases from it" }),
        // SAP2000 26.3 has the live load reduction factor only per frame (LLRF in the frame design overwrites).
        ["set_live_load_reduction"] = new([Etabs, Safe], "Live Load Reduction Factors form", new Dictionary<string, string> { [Sap] = "its live load reduction factor is set per frame (LLRF) in the frame design overwrites" }),
        // SAP2000 26.3 has no named spring properties: springs are given on the objects themselves.
        ["define_spring"] = new([Etabs, Safe], "Spring Properties form", new Dictionary<string, string> { [Sap] = "springs are given on the objects themselves (Assign > Joint > Springs, Frame > Line Springs, Area > Area Springs)" }),
        // Detailing > Bar Selection and Curtailment Rules: ETABS's and SAFE's Detailing menu; SAP2000 has no Detailing menu.
        ["detailing_rules"] = new([Etabs, Safe], "Detailing menu"),
        ["set_detailing_rules"] = new([Etabs, Safe], "Detailing menu"),
        // ETABS's own drawing objects (its .e2k has them; EtabsObjectTools refuses them on the others' models).
        ["set_reference_geometry"] = new([Etabs, Safe], "reference points or planes"),
        ["edit_towers"] = new([Etabs], "several towers in one model", new Dictionary<string, string> { [Sap] = "it has no towers", [Safe] = "it has no towers" }),
        ["define_grid_system"] = new([Etabs, Safe], "grid systems with an origin, rotation and story range", new Dictionary<string, string> { [Sap] = "its grids belong to a coordinate system (define_grids)" }),
        // A general reference line is SAP2000's (Draw > Draw/Edit General Reference Line): ETABS 23.2's tables have no
        // General Reference Line table (run copy dump), so an ETABS model takes none (0.4.113 run bug 4, Ehab 2026-12-07).
        // Options > Save Model Settings (.sdbi) is SAP2000's.
        ["save_model_settings"] = new([Sap], "Save Model Settings"),
        ["read_table_formats"] = new([Sap], "SAP2000's table formats files (.fmt)"),
        ["save_table_formats"] = new([Sap], "SAP2000's table formats files (.fmt)"),
        ["modify_undeformed_geometry"] = new([Sap], "Analyze > Modify Undeformed Geometry in this form"),
        ["general_reference_line"] = new([Sap], "general reference lines", new Dictionary<string, string> { [Etabs] = "use set_reference_geometry for ETABS's reference points and planes, or grids", [Safe] = "use grids" }), // ETABS itself
        ["set_developed_elevation"] = new([Etabs], "developed elevations"),
        // ETABS's own Draw items (etabs_objects) and curved objects: SAFE has no curved beams, walls or floor edges and no
        // ETABS objects; the SAFE every-option cases all said so (EngineCases/safe.txt, 2026-12-17). SAP2000 keeps set_curve
        // (curved frames of its own, PC 2026-12-06); etabs_objects is ETABS's alone (SAP2000 cases said so too).
        ["etabs_objects"] = new([Etabs], "ETABS's own Draw items"), // ETABS itself
        ["set_curve"] = new([Etabs, Sap], "curved beams, walls or floor edges"),
        // The Load Cases arrows (LC 1): their order in the file is read from ETABS 23.2's own save (E6, 2026-12-14); SAFE keeps its
        // cases in the same records.
        ["order_load_cases"] = new([Etabs, Safe], "load case order arrows in Define > Load Cases"),
        // File > Project Information and Comments and Log as ETABS 23.2 keeps them (its .e2k's PROJECTINFO and LOG, its
        // Project Information table; pictures 30-33, 2026-12-14). SAP2000's own thirteen items are read
        // from its save PI1 (2026-12-23). SAP2000 and SAFE keep the comments and log their own way.
        ["set_comments_and_log"] = new([Etabs], "File > Comments and Log in this form"),
        ["wall_stack_shapes"] = new([Etabs], "Draw Wall Stacks"),
        ["add_wall_stack"] = new([Etabs], "Draw Wall Stacks"),
        ["auto_draw_cladding"] = new([Etabs], "Auto Draw Cladding"),
        ["user_mesh"] = new([Etabs], "shell user meshes"),
        // File > Import > .DXF File of Floor Plan / 3D Model as ETABS 23.2 Ultimate imports them (FP1, 3D1, 2026-12-14):
        // beams, columns, braces, floors and walls on its stories. SAFE's File menu has the floor plan and SAP2000's an AutoCAD .dxf
        // file, and their forms' OK was refused here (found 2026-12-31), so add_dxf_model is in all three and not in this list.
                // Joint constraints and moving loads are SAP2000's own (Define > Joint Constraints, Moving Loads); ETABS and SAFE
        // have none of them (edit-carry test).
        ["define_constraint"] = new([Sap], "joint constraints"),
        ["assign_joint_constraint"] = new([Sap], "joint constraints"),
        ["define_lane"] = new([Sap], "moving loads (lanes)"),
        ["define_vehicle"] = new([Sap], "moving loads (vehicles)"),
        ["define_vehicle_class"] = new([Sap], "moving loads (vehicle classes)"),
        ["define_moving_case"] = new([Sap], "moving load cases"),
        // SAP2000's own objects and forms: solids, cables, extrusion along a path, its foundation forms and its object
        // tables. SAFE has none of them (its objects are slabs, beams, columns, walls, tendons and strips), and neither has
        // ETABS 23.2 (no Solid Properties in its Define menu, no cable objects, no Edit > Extrude along a path, no
        // foundation forms: the every-option cases of EngineCases/etabs.txt all said so). They are hidden on both, not
        // offered and then refused (Ahmed 2026-12-17 "for all programs hide the unneeded items").
        ["add_solids_between_areas"] = new([Sap], "solid objects"),
        ["convert_areas_to_solids"] = new([Sap], "solid objects"),
        ["extrude_areas_to_solids"] = new([Sap], "solid objects"),
        ["extrude_along_path"] = new([Sap], "Extrude (frames and areas along a path)"),
        ["switch_solid_faces"] = new([Sap], "solid objects"),
        ["divide_solids"] = new([Sap], "solid objects"),
        ["merge_duplicates"] = new([Sap], "Merge Duplicates"),
        ["set_cable_tendon_shape"] = new([Sap], "cable objects or SAP2000's tendon shape form", new Dictionary<string, string> { [Etabs] = "change its tendons with draw_tendon" }),
        // draw_sap_object on an ETABS model put SAP2000's own link and tendon rows in the Engine that its .EDB has no place
        // for (every-option rerun 2026-12-15 on 00-base: kind=link and its options, silent drops; kind=tendon wrote only its
        // section). ETABS draws its own links and tendons with add_links and draw_tendon, and has no cables or solids, so
        // the tool is SAP2000's alone and says so on an ETABS model.
        ["draw_sap_object"] = new([Sap], "SAP2000's own object kinds (cables, solids, links drawn as SAP2000 draws them)", new Dictionary<string, string> { [Etabs] = "draw its links with add_links and its tendons with draw_tendon; it has no cable or solid objects" }),
        // draw_tendon's slab tendon on a story with ETABS's span profile has no SAP2000 table: on a SAP2000 model the .SDB
        // save dropped it and the next draw_tendon said "There is no tendon 'CPM-TN6' on Z2" (option test draw_tendon
        // delete on P01 and Model-B, 2026-12-16). SAP2000 draws its tendons between two joints with their segments.
        ["draw_tendon"] = new([Etabs, Safe], "slab tendons drawn on a story with a span profile", new Dictionary<string, string> { [Sap] = "draw its tendons with draw_sap_object (kind tendon, with a tendon section) and change them with set_cable_tendon_shape and assign_sap_object_data (kind tendon)" }),
        ["draw_sap_foundation"] = new([Sap], "SAP2000's foundation drawing forms", new Dictionary<string, string> { [Safe] = "draw the footing or mat as a slab with a footing or mat slab property (define_shell_type, add_slabs) and give it a soil support (add_soil_support)", [Etabs] = "draw the footing or mat as a floor with a slab property (add_slabs) and give it springs (define_spring, assign_shell_data)" }),
        ["sap_foundation_properties"] = new([Sap], "SAP2000's foundation properties"),
        ["assign_sap_loads"] = new([Etabs, Sap], "SAP2000's load assignment tables"),
        ["assign_sap_object_data"] = new([Sap], "SAP2000's object assignment tables"),
        ["save_model_s2k"] = new([Etabs, Sap], "SAP2000 .s2k file"),
        // ETABS's and SAP2000's own items that answered "these objects are ETABS's own" or that SAFE 20 has no form for:
        // links, braces (SAFE 20's frames are beams and columns, docs/SAFE-HANDOFF.md), Quick Draw Area and code lateral
        // loads (ProgramTools.Chat gives SAFE no lateral tools). Hidden on a SAFE model (SAFE every-command test, Ehab 2026-12-07).
        // SAP2000 draws its links with its own Draw 2 Joint / 1 Joint Link (draw_sap_object); these ETABS link tools only said so,
        // and the every-command test counted each as a failure (0.4.115 rerun on P01 and Model-B, Ahmed 2026-12-14).
        ["add_links"] = new([Etabs], "link objects", new Dictionary<string, string> { [Safe] = "support a slab or beam on springs instead (define_spring, assign_joint_data / assign_shell_data spring)", [Sap] = "draw SAP2000 links with draw_sap_object (kind link, with a link property from define_link) and change them with assign_sap_object_data or reverse_objects (kind link)" }),
        ["assign_links"] = new([Etabs], "link objects", new Dictionary<string, string> { [Sap] = "draw SAP2000 links with draw_sap_object (kind link, with a link property from define_link) and change them with assign_sap_object_data or reverse_objects (kind link)" }),
        ["edit_links"] = new([Etabs], "link objects", new Dictionary<string, string> { [Sap] = "draw SAP2000 links with draw_sap_object (kind link, with a link property from define_link) and change them with assign_sap_object_data or reverse_objects (kind link)" }),
        ["define_link"] = new([Etabs, Sap], "link properties"),
        ["add_braces"] = new([Etabs, Sap], "braces", new Dictionary<string, string> { [Safe] = "its frames are beams and columns (add_beams, add_columns)" }),
        ["quick_area_around_point"] = new([Etabs, Sap], "Quick Draw Area around a point", new Dictionary<string, string> { [Safe] = "draw the slab by its corners (add_slabs)" }),
        ["set_lateral_load"] = new([Etabs, Sap], "automatic seismic or wind loads"),
        ["frame_section_to_sd"] = new([Etabs, Sap], "Section Designer sections"),
        // ETABS's and SAFE's own slab objects: design strips, punching overwrites, slab line releases, slab openings and
        // slab rebar. SAP2000 has none of them (its Design menu has no slab design; the edit-carry test's known list says
        // so), and the tools said yes on a SAP2000 model with nothing for its .SDB to take: 44 silent drops in the
        // 0.4.115 every-command test on P01 and Model-B (Ahmed 2026-12-14 "Yes" to fixing them).
        ["define_strip"] = new([Etabs, Safe], "design strips"),
        ["set_punching_overwrite"] = new([Etabs, Safe], "punching shear overwrites"),
        ["set_slab_line_release"] = new([Etabs, Safe], "slab line releases"),
        ["draw_opening"] = new([Etabs, Safe], "slab openings", new Dictionary<string, string> { [Sap] = "draw the slab as the areas round the opening, as in SAP2000 itself" }),
        ["draw_slab_rebar"] = new([Etabs, Safe], "slab rebar"),
        ["lay_out_slab"] = new([Etabs, Safe], "design strips, slab panels, support lines and tendons laid out along lines"),
        ["draw_panel_object"] = new([Etabs, Safe], "strain gauges, slab panels and support lines"),
        // The sections of ETABS's .e2k the Engine's Define forms keep (auto construction sequence, walking vibrations,
        // named sets and modifiers): a SAP2000 model's .SDB has no place for them (0.4.115 every-command test, silent drop).
        ["define_e2k_item"] = new([Etabs, Safe], "ETABS .e2k sections", new Dictionary<string, string> { [Sap] = "these items are sections of ETABS's .e2k, which a SAP2000 model does not have" }), // ETABS itself
        // Diaphragms tie a floor's joints for lateral loads; SAFE's own .f2k exports have no diaphragm table and SAFE has no
        // Define > Diaphragms (Ehab's pictures, issue 784), so they are hidden on a SAFE model (SAFE every-command test on
        // Ehab's SAFE 20.1 file, 4 failures; Ahmed 2026-12-17: hide what SAFE has not).
        ["define_diaphragm"] = new([Etabs, Sap], "diaphragms"),
        ["assign_diaphragm_data"] = new([Etabs, Sap], "diaphragms"),
        // Deck sections (Define > Section Properties > Deck Sections) are ETABS's: SAP2000's area sections are Shell, Plane
        // and Asolid only ("Area Section Properties" AreaType in every SAP2000 table dump, dumps/sap2000-tables; no deck
        // table in any of them), and the .s2k writer already leaves decks out as having no SAP2000 equal. define_deck on
        // P01 and Model-B changed the Engine's model and nothing reached the .SDB (4 silent drops, every-command test
        // 2026-12-14). SAFE keeps the tool as before.
        // SAFE 20.1's Define > Load Cases has Linear Static, Nonlinear Static, Nonlinear Staged Construction, Modal (Eigen,
        // Ritz) and Hyperstatic only (Ehab's pictures of every load case type, issue 784, 2026-12-15): no response spectrum
        // or time history case, so no function for one. The SAFE every-command test counted 40 define_function steps as
        // failures on Ehab's SAFE 20.1 file (Ahmed 2026-12-17: hide what SAFE has not, don't build it).
        ["define_function"] = new([Etabs, Sap], "response spectrum or time history functions", new Dictionary<string, string> { [Safe] = "its load cases are static, modal and hyperstatic only, with no response spectrum or time history case to use a function" }),
        // SAFE 20.1's Draw and Define menus have no work plane (Ehab's pictures, issue 784, 2026-12-15), and no program file
        // holds one: hidden on a SAFE model (Ahmed 2026-12-21), and on a SAP2000 one, which has none either (Ahmed 2026-12-24:
        // nobody meets a refusal). ETABS keeps the tool and its own refusal on a model saved into its .EDB. // ETABS itself
        ["define_work_plane"] = new([Etabs], "work planes", new Dictionary<string, string> { [Sap] = "draw on its grids or a general reference line (general_reference_line)" }),
        ["define_deck"] = new([Etabs, Safe], "deck sections", new Dictionary<string, string> { [Sap] = "its area sections are Shell, Plane and Asolid (Define > Section Properties > Area Sections): give the slab a shell section of its own thickness (define_shell_type) instead" }),
    };

    /// <summary>The load case types SAFE 20.1's Define > Load Cases offers of the Engine's (Ehab's pictures, issue 784,
    /// 2026-12-15); staged construction and hyperstatic cases have tools of their own.</summary>
    public static readonly string[] SafeCaseTypes = ["Linear Static", "Nonlinear Static", "Modal - Eigen", "Modal - Ritz"];

    /// <summary>The refusal of a load case type SAFE has not, on a SAFE model; null otherwise.</summary>
    public static string? SafeCaseRefusal(string target, string type) =>
        target != Safe || SafeCaseTypes.Contains(type, StringComparer.OrdinalIgnoreCase) || !AnalysisDefs.CaseTypes.Contains(type, StringComparer.OrdinalIgnoreCase) ? null
            : $"{StructuralModel.TargetName(Safe)} has no {type} load case: its Define > Load Cases offers {string.Join(", ", SafeCaseTypes)}, Nonlinear Staged Construction and Hyperstatic (define_hyperstatic_case).";

    /// <summary>
    /// The frame section shapes SAFE's Define > Section Properties > Frame Sections > Add New Property offers: the whole
    /// Section Shape list of Ehab's SAFE 20.1 picture (Frame Property Shape Type, 2026-12-21). The Engine's own form has
    /// the same list (safeShapes in viewer.html).
    /// </summary>
    public static readonly string[] SafeFrameShapes = ["Steel I/Wide Flange", "Steel Channel", "Steel Castellated", "Steel Cellular", "Concrete Rectangular", "Concrete Trapezoid", "Concrete Circle", "Concrete Tee", "Concrete L", "General", "Auto Select"];

    /// <summary>
    /// The refusal of a punching check Yes: SAFE 20.1's Check Punching Shear list has Program Determined and No only (Ehab's
    /// punch-check-no save and his list of the form, issue 784, 2026-12-22), and so has ETABS's, as CSI's own help for the
    /// form Punching Shear Design Overwrites says (2026-12-23) and its saves show (No is 1 in both). Null otherwise.
    /// </summary>
    public static string? SafePunchingCheckRefusal(StructuralModel model, string check) =>
        check.Trim().Equals("Yes", StringComparison.OrdinalIgnoreCase)
            ? $"{StructuralModel.TargetName(model.Target)} has no punching check Yes: its Check Punching Shear offers Program Determined and No." : null;

    /// <summary>
    /// The refusal of a frame section shape SAFE has not (a steel pipe or angle, a nonprismatic section, ...), on a SAFE
    /// model; null otherwise. A section the model already holds in that shape can still be changed, so a file that came with
    /// one is not locked.
    /// </summary>
    public static string? SafeShapeRefusal(StructuralModel model, string name, string shape) =>
        model.Target != Safe || SafeFrameShapes.Contains(shape, StringComparer.OrdinalIgnoreCase)
            || !(FrameTableShapes.Is(shape) || PropertyDefs.Shape(shape) is not null)
            || model.FrameSections.Exists(s => s.Name == name && s.Shape == shape) ? null
            : $"{StructuralModel.TargetName(Safe)} has no {shape} section: its Add New Property offers {string.Join(", ", SafeFrameShapes)}.";

    /// <summary>
    /// The definition table families SAFE has not (none of SAFE's own .f2k exports or its forms has them): nonlinear hinges,
    /// link types other than Linear and their acceptance criteria, functions, auto seismic, wind and notional loads, the
    /// response spectrum, time history and buckling case tables, and shell uniform load sets. The SAFE every-command test ran
    /// ETABS's forms of these on SAFE files and counted each as a failure (Ahmed 2026-12-17: hide what SAFE has not).
    /// </summary>
    public static string? SafeTableRefusal(string target, string table)
    {
        if (target != Safe) return null;
        static bool Starts(string t, string p) => t.StartsWith(p, StringComparison.OrdinalIgnoreCase);
        string? what =
            Starts(table, "Hinge") || Starts(table, "Frame Hinge") ? "nonlinear hinges"
            : Regex.IsMatch(table, @"^Link Property Definitions \d\d - ", RegexOptions.IgnoreCase) && !table.EndsWith("- General", StringComparison.OrdinalIgnoreCase) && !table.EndsWith("- Linear", StringComparison.OrdinalIgnoreCase)
                ? "nonlinear link properties (its links are linear)"
            : Starts(table, "Link Property Definitions - ") && !(table.EndsWith("- Linear", StringComparison.OrdinalIgnoreCase) || table.EndsWith("- Summary", StringComparison.OrdinalIgnoreCase))
                ? table.Contains("Acceptance Criteria", StringComparison.OrdinalIgnoreCase) ? "link acceptance criteria" : "nonlinear link properties (its links are linear)"
            : Starts(table, "Functions - ") || Starts(table, "Function - ") ? "response spectrum or time history functions"
            : Starts(table, "Load Pattern Definitions - Auto ") ? "automatic seismic, wind or notional loads"
            : Starts(table, "Load Case Definitions - ") && (table.Contains("Response Spectrum", StringComparison.OrdinalIgnoreCase) || table.Contains("History", StringComparison.OrdinalIgnoreCase)
                || table.Contains("Buckling", StringComparison.OrdinalIgnoreCase) || table.Contains("Damping", StringComparison.OrdinalIgnoreCase)) ? "response spectrum, time history or buckling load cases"
            : null;
        return what is null ? null : $"{StructuralModel.TargetName(Safe)} has no {what}: table '{table}' is another program's, so it is hidden on a {StructuralModel.TargetName(Safe)} model.";
    }

    /// <summary>An option of a tool, by its place in the tool's input ("units", "composite", "stories[].master"), or one
    /// value of it (Value); it is in Programs only.</summary>
    private sealed record Option(string Tool, string Path, string? Value, string[] Programs);

    // Options inside a tool that a program has not: each is a case of the every-option lists that the program refused
    // (EngineCases/*.txt NOTIN rows, 2026-12-17). They are taken out of the tool's input as that program's chat sees it,
    // so each program offers its own options only (Ahmed 2026-12-17 09:55 Cairo "each program should have his own
    // options only"). A call that gives one anyway still gets the tool's own refusal.
    private static readonly Option[] Options =
    [
        // Define > Functions in ETABS 23.2 and SAFE has response spectrum and time history only.
        new("define_function", "kind", "psd", [Sap]),
        new("define_function", "kind", "steady", [Sap]),
        new("define_function", "units", null, [Sap]),
        // Cables and SAP2000's own links are SAP2000's objects.
        new("reverse_objects", "kind", "cable", [Sap]),
        new("reverse_objects", "kind", "link", [Sap]),
        // The Composite wall (steel plate with concrete) is ETABS's own shell modeling type.
        new("define_shell_type", "composite", null, [Etabs]),
        // SAP2000 26.3 has no deck sections, named spring properties, auto hinges by line, named grid systems, vertical or
        // moved mass, or stories (its base is a Z level).
        new("add_template", "kind", "steel_deck", [Etabs, Safe]),
        new("add_template", "sap", null, [Sap]),
        new("add_template", "kind", "sap_beam", [Sap]),
        new("add_template", "kind", "sap_2d_trusses", [Sap]),
        new("add_template", "kind", "sap_3d_trusses", [Sap]),
        new("add_template", "kind", "sap_2d_frames", [Sap]),
        new("add_template", "kind", "sap_3d_frames", [Sap]),
        new("add_template", "kind", "sap_wall", [Sap]),
        new("add_template", "kind", "sap_flat_slab", [Sap]),
        new("add_template", "kind", "sap_shells", [Sap]),
        new("add_template", "kind", "sap_staircases", [Sap]),
        new("add_template", "kind", "sap_storage", [Sap]),
        new("add_template", "kind", "sap_solid_models", [Sap]),
        new("new_model", "template", "steel_deck", [Etabs, Safe]),
        new("new_model", "start_from", null, [Sap]),
        new("assign_frame_data", "spring", null, [Etabs, Safe]),
        new("assign_frame_data", "hinge_lines", null, [Etabs]),
        new("assign_shell_data", "spring", null, [Etabs, Safe]),
        new("define_grids", "system_name", null, [Etabs, Safe]),
        new("define_mass_source", "vertical", null, [Etabs, Safe]),
        new("define_mass_source", "move", null, [Etabs, Safe]),
        new("define_stories", "base_name", null, [Etabs, Safe]),
        new("define_stories", "tower", null, [Etabs]),
        new("define_stories", "stories[].master", null, [Etabs]),
        new("define_stories", "stories[].similar_to", null, [Etabs]),
        // SAFE's story is its grid system's datum (its own .f2k has no Story Definitions table), so it has no splice story or
        // story colour either; the SAFE every-option test counted 3 failures for them on Ehab's SAFE 20.1 file (Ahmed 2026-12-17).
        new("define_stories", "stories[].splice", null, [Etabs]),
        new("define_stories", "stories[].splice_height", null, [Etabs]),
        new("define_stories", "stories[].color", null, [Etabs]),
        // SAFE has no nonlinear hinges, no master or similar stories (its story is its grid system's datum: SAFE's own .f2k
        // has no Story Definitions table) and no response spectrum, time history or buckling case (Ehab's pictures of every
        // SAFE 20.1 Define > Load Cases type, issue 784, 2026-12-15): hidden on a SAFE model (Ahmed 2026-12-17).
        new("assign_frame_data", "hinges", null, [Etabs, Sap]),
        new("delete_definition", "kind", "function", [Etabs, Sap]),
        // Rename Many: the kinds each program has and its file takes the names of (NameKinds.For, 2026-12-30).
        new("preview_renames", "kind", "solid_property", [Sap]),
        new("preview_renames", "kind", "cable_section", [Sap]),
        new("preview_renames", "kind", "pier", [Etabs]),
        new("preview_renames", "kind", "spandrel", [Etabs]),
        new("preview_renames", "kind", "diaphragm", [Etabs]),
        new("preview_renames", "kind", "point_spring", [Etabs, Safe]),
        new("preview_renames", "kind", "line_spring", [Etabs, Safe]),
        new("preview_renames", "kind", "area_spring", [Etabs, Safe]),
        new("preview_renames", "kind", "function", [Etabs]),
        new("rename_definitions", "kind", "solid_property", [Sap]),
        new("rename_definitions", "kind", "cable_section", [Sap]),
        new("rename_definitions", "kind", "pier", [Etabs]),
        new("rename_definitions", "kind", "spandrel", [Etabs]),
        new("rename_definitions", "kind", "diaphragm", [Etabs]),
        new("rename_definitions", "kind", "point_spring", [Etabs, Safe]),
        new("rename_definitions", "kind", "line_spring", [Etabs, Safe]),
        new("rename_definitions", "kind", "area_spring", [Etabs, Safe]),
        new("rename_definitions", "kind", "function", [Etabs]),
        new("define_load_case", "type", "Response Spectrum", [Etabs, Sap]),
        new("define_load_case", "type", "Linear Modal History", [Etabs, Sap]),
        new("define_load_case", "type", "Linear Direct History", [Etabs, Sap]),
        new("define_load_case", "type", "Nonlinear Modal History (FNA)", [Etabs, Sap]),
        new("define_load_case", "type", "Nonlinear Direct History", [Etabs, Sap]),
        new("define_load_case", "type", "Buckling", [Etabs, Sap]),
        // Each program's own curve types (Ahmed 2026-12-24: what SAP2000 has not is hidden, so nobody meets a refusal): SAP2000's curved frames are arcs
        // and a parabola through a third point, with no floor edges and no spline tension; ETABS's have no segments or radius. // ETABS itself
        new("set_curve", "type", "Straight Line", [Etabs]),
        new("set_curve", "type", "Circular Curve", [Etabs]),
        new("set_curve", "type", "Multilinear Curve", [Etabs]),
        new("set_curve", "type", "Spline Curve", [Etabs]),
        new("set_curve", "type", "Bezier Curve", [Etabs]),
        new("set_curve", "edge", null, [Etabs]),
        new("set_curve", "tension", null, [Etabs]),
        new("set_curve", "type", "Straight Frame", [Sap]),
        new("set_curve", "type", "Circular Arc - 3rd Point Coords", [Sap]),
        new("set_curve", "type", "Circular Arc - Planar Point & Radius", [Sap]),
        new("set_curve", "type", "Parabolic Arc - 3rd Point Coords", [Sap]),
        new("set_curve", "radius", null, [Sap]),
        new("set_curve", "segments", null, [Sap]),
        // SAP2000's hyperstatic case has no scale factor (P17a's own save).
        new("define_hyperstatic_case", "scale", null, [Etabs, Safe]),
        new("define_hyperstatic_case", "support", null, [Safe]), // no ETABS save shows one on restraints
    ];

    /// <summary>True when the option at <paramref name="path"/> (or that one value of it) of <paramref name="tool"/> is in
    /// <paramref name="target"/> (an unlisted option is in every program that has the tool).</summary>
    public static bool HasOption(string target, string tool, string path, string? value = null)
    {
        if (target is not { Length: > 0 }) target = Etabs;
        return !Options.Any(o => o.Tool == tool && o.Path == path && o.Value == value && !o.Programs.Contains(target));
    }

    /// <summary>The options of <paramref name="tool"/> hidden on <paramref name="target"/>, as "path" or "path=value".</summary>
    public static IReadOnlyList<string> HiddenOptions(string target, string tool) =>
        [.. Options.Where(o => o.Tool == tool && !HasOption(target, tool, o.Path, o.Value)).Select(o => o.Value is null ? o.Path : o.Path + "=" + o.Value)];

    /// <summary>The tool's input schema as <paramref name="target"/>'s chat sees it: without the options it has not.</summary>
    public static JsonElement Schema(string tool, JsonElement schema, string target)
    {
        if (target is not { Length: > 0 }) target = Etabs;
        var hide = Options.Where(o => o.Tool == tool && !o.Programs.Contains(target)).ToList();
        if (hide.Count == 0 || schema.ValueKind != JsonValueKind.Object) return schema;
        var root = JsonNode.Parse(schema.GetRawText())!.AsObject();
        foreach (var o in hide)
        {
            JsonObject? at = root;
            var parts = o.Path.Split('.');
            foreach (var part in parts[..^1])
            {
                var list = part.EndsWith("[]", StringComparison.Ordinal);
                var name = list ? part[..^2] : part;
                at = at?["properties"]?[name] as JsonObject;
                if (list) at = at?["items"] as JsonObject;
            }
            if (at?["properties"] is not JsonObject props) continue;
            var last = parts[^1];
            if (o.Value is null)
            {
                props.Remove(last);
                if (at["required"] is JsonArray req && req.FirstOrDefault(r => r?.GetValue<string>() == last) is { } r) req.Remove(r);
            }
            else if (props[last]?["enum"] is JsonArray values && values.FirstOrDefault(v => v?.GetValue<string>() == o.Value) is { } v) values.Remove(v);
        }
        return JsonSerializer.SerializeToElement(root);
    }

    /// <summary>The tools listed here, for tests.</summary>
    public static IReadOnlyCollection<string> Listed => Table.Keys;

    /// <summary>The program a link works in: the Engine's model's own (etabs when not set), or the live program's key.</summary>
    public static string TargetOf(ICsiLink? link) => link switch
    {
        OfflineEtabs o => o.Model.Target is { Length: > 0 } t ? t : Etabs,
        null => Etabs,
        _ => link.Program.Key,
    };

    /// <summary>True when <paramref name="tool"/> is in <paramref name="target"/> (an unlisted tool is in every program).</summary>
    public static bool Has(string target, string tool) =>
        !Table.TryGetValue(tool, out var only) || only.Programs.Contains(target is { Length: > 0 } ? target : Etabs);

    /// <summary>The tools of <paramref name="tools"/> that are in the link's program.</summary>
    public static IEnumerable<T> For<T>(IEnumerable<T> tools, Func<T, string> name, ICsiLink? link)
    {
        var target = TargetOf(link);
        return tools.Where(t => Has(target, name(t)));
    }

    /// <summary>The refusal of a tool the program has not, in that program's own words; null when it has it.</summary>
    public static string? Refusal(string tool, string target)
    {
        if (target is not { Length: > 0 }) target = Etabs;
        if (!Table.TryGetValue(tool, out var only) || only.Programs.Contains(target)) return null;
        var name = StructuralModel.TargetName(target);
        var theirs = string.Join(" and ", only.Programs.Select(StructuralModel.TargetName));
        return (only.Hint ?? NoHint).TryGetValue(target, out var hint)
            ? $"{name} has no {only.What}; {hint}."
            : $"{name} has no {only.What}: {(only.Programs.Length == 1 ? "it is" : "they are")} {theirs}'s own, so this item is hidden on a {name} model. Make the model for {theirs} first (set_model_program) to use it.";
    }

    /// <summary>Refuses a tool the link's program has not (ToolCall does it before the tool reads its input).</summary>
    public static void Check(string tool, ICsiLink link)
    {
        if (Refusal(tool, TargetOf(link)) is { } why) throw new ToolInputException(why);
    }
}
