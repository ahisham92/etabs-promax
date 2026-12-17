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
    // P01 and D19011 and the edit-carry test, 2026-12-03 to 2026-12-06). Tools SAP2000 26.3 may have in its own way
    // (curved frames, Quick Draw Area, links) are left out until their SAP2000
    // files are captured: they stay offered and say no on their own.
    private static readonly Dictionary<string, Only> Table = new(StringComparer.Ordinal)
    {
        // Wall openings: SAP2000's areas have no opening kind and its Draw menu no Draw Wall Openings.
        ["add_wall_openings"] = new([Etabs, Safe], "wall openings", new Dictionary<string, string> { [Sap] = "draw the wall as the areas round the opening (add_walls / draw areas), as in SAP2000 itself" }),
        // SAP2000 26.3 has no dimension lines and no steel connection settings (its menus on the PC, pc-captures/sap-kinds-am,
        // 2026-12-06).
        // The Engine's dimension lines are ETABS's own objects: on a SAFE model the tool said so (SAFE every-command test,
        // Ehab 2026-12-07), so they are hidden there too.
        ["add_dimension_lines"] = new([Etabs], "dimension lines"),
        ["delete_dimension_lines"] = new([Etabs], "dimension lines"),
        ["set_connection_preferences"] = new([Etabs], "Steel Connection Design"),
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
        ["set_reference_geometry"] = new([Etabs], "reference points or planes"),
        ["define_grid_system"] = new([Etabs], "grid systems with an origin, rotation and story range", new Dictionary<string, string> { [Sap] = "its grids belong to a coordinate system (define_grids)", [Safe] = "use define_grids" }),
        // A general reference line is SAP2000's (Draw > Draw/Edit General Reference Line): ETABS 23.2's tables have no
        // General Reference Line table (run copy dump), so an ETABS model takes none (0.4.113 run bug 4, Ehab 2026-12-07).
        ["general_reference_line"] = new([Sap], "general reference lines", new Dictionary<string, string> { [Etabs] = "use set_reference_geometry for ETABS's reference points and planes, or grids", [Safe] = "use grids" }), // ETABS itself
        ["set_developed_elevation"] = new([Etabs], "developed elevations"),
        // The Load Cases arrows (LC 1) and their .EDB order are read from ETABS 23.2's own save (E6, 2026-12-14) only.
        ["order_load_cases"] = new([Etabs], "load case order arrows in Define > Load Cases"),
        // File > Project Information and Comments and Log as ETABS 23.2 keeps them (its .e2k's PROJECTINFO and LOG, its
        // Project Information table; pictures 30-33, 2026-12-14). SAP2000 and SAFE keep theirs in their own tables.
        ["project_information"] = new([Etabs], "File > Project Information in this form"),
        ["set_project_information"] = new([Etabs], "File > Project Information in this form"),
        ["set_comments_and_log"] = new([Etabs], "File > Comments and Log in this form"),
        ["wall_stack_shapes"] = new([Etabs], "Draw Wall Stacks"),
        ["add_wall_stack"] = new([Etabs], "Draw Wall Stacks"),
        ["auto_draw_cladding"] = new([Etabs], "Auto Draw Cladding"),
        ["user_mesh"] = new([Etabs], "shell user meshes"),
        // File > Import > .DXF File of Floor Plan / 3D Model as ETABS 23.2 Ultimate imports them (FP1, 3D1, 2026-12-14):
        // beams, columns, braces, floors and walls on its stories, so SAP2000 and SAFE are not offered it.
        ["add_dxf_model"] = new([Etabs], "File > Import > .DXF File of Floor Plan or 3D Model"),
        // Joint constraints and moving loads are SAP2000's own (Define > Joint Constraints, Moving Loads); ETABS and SAFE
        // have none of them (edit-carry test).
        ["define_constraint"] = new([Sap], "joint constraints"),
        ["assign_joint_constraint"] = new([Sap], "joint constraints"),
        ["define_lane"] = new([Sap], "moving loads (lanes)"),
        ["define_vehicle"] = new([Sap], "moving loads (vehicles)"),
        ["define_vehicle_class"] = new([Sap], "moving loads (vehicle classes)"),
        ["define_moving_case"] = new([Sap], "moving load cases"),
        // SAP2000's own objects and forms: solids, cables, its foundation forms, its load and object tables and its .s2k.
        // SAFE has none of them (its objects are slabs, beams, columns, walls, tendons and strips), so they are hidden on a
        // SAFE model; ETABS keeps them as before (SAFE every-command test, Ehab 2026-12-07).
        ["add_solids_between_areas"] = new([Etabs, Sap], "solid objects"),
        ["convert_areas_to_solids"] = new([Etabs, Sap], "solid objects"),
        ["extrude_areas_to_solids"] = new([Etabs, Sap], "solid objects"),
        ["extrude_along_path"] = new([Etabs, Sap], "Extrude (frames and areas along a path)"),
        ["switch_solid_faces"] = new([Etabs, Sap], "solid objects"),
        ["set_cable_tendon_shape"] = new([Etabs, Sap], "cable objects or SAP2000's tendon shape form"),
        // draw_sap_object on an ETABS model put SAP2000's own link and tendon rows in the Engine that its .EDB has no place
        // for (every-option rerun 2026-12-15 on 00-base: kind=link and its options, silent drops; kind=tendon wrote only its
        // section). ETABS draws its own links and tendons with add_links and draw_tendon, and has no cables or solids, so
        // the tool is SAP2000's alone and says so on an ETABS model.
        ["draw_sap_object"] = new([Sap], "SAP2000's own object kinds (cables, solids, links drawn as SAP2000 draws them)", new Dictionary<string, string> { [Etabs] = "draw its links with add_links and its tendons with draw_tendon; it has no cable or solid objects" }),
        // draw_tendon's slab tendon on a story with ETABS's span profile has no SAP2000 table: on a SAP2000 model the .SDB
        // save dropped it and the next draw_tendon said "There is no tendon 'CPM-TN6' on Z2" (option test draw_tendon
        // delete on P01 and D19011, 2026-12-16). SAP2000 draws its tendons between two joints with their segments.
        ["draw_tendon"] = new([Etabs, Safe], "slab tendons drawn on a story with a span profile", new Dictionary<string, string> { [Sap] = "draw its tendons with draw_sap_object (kind tendon, with a tendon section) and change them with set_cable_tendon_shape and assign_sap_object_data (kind tendon)" }),
        ["draw_sap_foundation"] = new([Etabs, Sap], "SAP2000's foundation drawing forms", new Dictionary<string, string> { [Safe] = "draw the footing or mat as a slab with a footing or mat slab property (define_shell_type, add_slabs) and give it a soil support (add_soil_support)" }),
        ["sap_foundation_properties"] = new([Etabs, Sap], "SAP2000's foundation properties"),
        ["assign_sap_loads"] = new([Etabs, Sap], "SAP2000's load assignment tables"),
        ["assign_sap_object_data"] = new([Etabs, Sap], "SAP2000's object assignment tables"),
        ["save_model_s2k"] = new([Etabs, Sap], "SAP2000 .s2k file"),
        // ETABS's and SAP2000's own items that answered "these objects are ETABS's own" or that SAFE 20 has no form for:
        // links, braces (SAFE 20's frames are beams and columns, docs/SAFE-HANDOFF.md), Quick Draw Area and code lateral
        // loads (ProgramTools.Chat gives SAFE no lateral tools). Hidden on a SAFE model (SAFE every-command test, Ehab 2026-12-07).
        // SAP2000 draws its links with its own Draw 2 Joint / 1 Joint Link (draw_sap_object); these ETABS link tools only said so,
        // and the every-command test counted each as a failure (0.4.115 rerun on P01 and D19011, Ahmed 2026-12-14).
        ["add_links"] = new([Etabs], "link objects", new Dictionary<string, string> { [Safe] = "support a slab or beam on springs instead (define_spring, assign_joint_data / assign_shell_data spring)", [Sap] = "draw SAP2000 links with draw_sap_object (kind link, with a link property from define_link) and change them with assign_sap_object_data or reverse_objects (kind link)" }),
        ["assign_links"] = new([Etabs], "link objects", new Dictionary<string, string> { [Sap] = "draw SAP2000 links with draw_sap_object (kind link, with a link property from define_link) and change them with assign_sap_object_data or reverse_objects (kind link)" }),
        ["edit_links"] = new([Etabs], "link objects", new Dictionary<string, string> { [Sap] = "draw SAP2000 links with draw_sap_object (kind link, with a link property from define_link) and change them with assign_sap_object_data or reverse_objects (kind link)" }),
        ["define_link"] = new([Etabs, Sap], "link properties"),
        ["add_braces"] = new([Etabs, Sap], "braces", new Dictionary<string, string> { [Safe] = "its frames are beams and columns (add_beams, add_columns)" }),
        ["quick_area_around_point"] = new([Etabs, Sap], "Quick Draw Area around a point", new Dictionary<string, string> { [Safe] = "draw the slab by its corners (add_slabs)" }),
        ["set_lateral_load"] = new([Etabs, Sap], "automatic seismic or wind loads"),
        ["assign_shell_load_set"] = new([Etabs, Sap], "shell uniform load sets", new Dictionary<string, string> { [Safe] = "give the slab its uniform loads (assign_object_loads shell_uniform, set_loads)" }),
        ["frame_section_to_sd"] = new([Etabs, Sap], "Section Designer sections"),
        // ETABS's and SAFE's own slab objects: design strips, punching overwrites, slab line releases, slab openings and
        // slab rebar. SAP2000 has none of them (its Design menu has no slab design; the edit-carry test's known list says
        // so), and the tools said yes on a SAP2000 model with nothing for its .SDB to take: 44 silent drops in the
        // 0.4.115 every-command test on P01 and D19011 (Ahmed 2026-12-14 "Yes" to fixing them).
        ["define_strip"] = new([Etabs, Safe], "design strips"),
        ["set_punching_overwrite"] = new([Etabs, Safe], "punching shear overwrites"),
        ["set_slab_line_release"] = new([Etabs, Safe], "slab line releases"),
        ["draw_opening"] = new([Etabs, Safe], "slab openings", new Dictionary<string, string> { [Sap] = "draw the slab as the areas round the opening, as in SAP2000 itself" }),
        ["draw_slab_rebar"] = new([Etabs, Safe], "slab rebar"),
        // The sections of ETABS's .e2k the Engine's Define forms keep (auto construction sequence, walking vibrations,
        // named sets and modifiers): a SAP2000 model's .SDB has no place for them (0.4.115 every-command test, silent drop).
        ["define_e2k_item"] = new([Etabs, Safe], "ETABS .e2k sections", new Dictionary<string, string> { [Sap] = "these items are sections of ETABS's .e2k, which a SAP2000 model does not have" }), // ETABS itself
        // Deck sections (Define > Section Properties > Deck Sections) are ETABS's: SAP2000's area sections are Shell, Plane
        // and Asolid only ("Area Section Properties" AreaType in every SAP2000 table dump, dumps/sap2000-tables; no deck
        // table in any of them), and the .s2k writer already leaves decks out as having no SAP2000 equal. define_deck on
        // P01 and D19011 changed the Engine's model and nothing reached the .SDB (4 silent drops, every-command test
        // 2026-12-14). SAFE keeps the tool as before.
        // SAFE 20.1's Define > Load Cases has Linear Static, Nonlinear Static, Nonlinear Staged Construction, Modal (Eigen,
        // Ritz) and Hyperstatic only (Ehab's pictures of every load case type, issue 784, 2026-12-15): no response spectrum
        // or time history case, so no function for one. The SAFE every-command test counted 40 define_function steps as
        // failures on Ehab's SAFE 20.1 file (Ahmed 2026-12-17: hide what SAFE has not, don't build it).
        ["define_function"] = new([Etabs, Sap], "response spectrum or time history functions", new Dictionary<string, string> { [Safe] = "its load cases are static, modal and hyperstatic only, with no response spectrum or time history case to use a function" }),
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
            : Starts(table, "Link Property Definitions - ") && !(table.EndsWith("- Linear", StringComparison.OrdinalIgnoreCase) || table.EndsWith("- Summary", StringComparison.OrdinalIgnoreCase))
                ? table.Contains("Acceptance Criteria", StringComparison.OrdinalIgnoreCase) ? "link acceptance criteria" : "nonlinear link properties (its links are linear)"
            : Starts(table, "Functions - ") || Starts(table, "Function - ") ? "response spectrum or time history functions"
            : Starts(table, "Load Pattern Definitions - Auto ") ? "automatic seismic, wind or notional loads"
            : Starts(table, "Load Case Definitions - ") && (table.Contains("Response Spectrum", StringComparison.OrdinalIgnoreCase) || table.Contains("History", StringComparison.OrdinalIgnoreCase)
                || table.Contains("Buckling", StringComparison.OrdinalIgnoreCase) || table.Contains("Damping", StringComparison.OrdinalIgnoreCase)) ? "response spectrum, time history or buckling load cases"
            : Starts(table, "Shell Uniform Load Set") ? "shell uniform load sets"
            : null;
        return what is null ? null : $"{StructuralModel.TargetName(Safe)} has no {what}: table '{table}' is another program's, so it is hidden on a {StructuralModel.TargetName(Safe)} model.";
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
