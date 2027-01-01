using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

namespace CsiProMax.Assistant;

/// <summary>
/// The Modeler's part of the field test. It needs no CSI program, so it runs on every PC: a building is modelled with
/// every Modeler tool on a model of the test's own (never the one open in a Modeler window), each change is read back,
/// and the model is written as the files the CSI programs open (.e2k, .s2k, .f2k). The scratch windows then open them.
/// </summary>
public static class ModelerFieldSteps
{
    public const string Section = "The Modeler (no CSI program needed)";

    /// <summary>
    /// Steps that put another program's own tables into the model (SAP2000's or SAFE's forms, for the .s2k or .f2k the same
    /// field model writes) run with the model made for that program, and the model's program comes back after: an ETABS
    /// model takes only ETABS's input (Ahmed 2026-12-05, "exactly the ETABS input as is").
    /// </summary>
    public static void ForProgram(FieldContext ctx, string program, Action steps)
    {
        var was = (ctx.Link as OfflineEtabs)?.Model.Target is { Length: > 0 } t ? t : CsiProMax.Model.ProgramOptions.Etabs;
        if (was == program) { steps(); return; }
        ctx.Tool("set_model_program", $$"""{"program":{{Q(program)}}}""", step: $"tool set_model_program, the model made for {CsiProMax.Model.StructuralModel.TargetName(program)} for its own forms");
        try { steps(); }
        finally { ctx.Tool("set_model_program", $$"""{"program":{{Q(was)}}}""", step: "tool set_model_program, the model's own program back"); }
    }

    /// <summary>True on a model made for SAFE, whose Define menu has no hinges, nonlinear links, functions, auto lateral
    /// loads or response spectrum, time history and buckling cases (ToolPrograms.SafeTableRefusal, Ahmed 2026-12-17).</summary>
    internal static bool IsSafe(OfflineEtabs modeler) => modeler.Model.Target == CsiProMax.Model.ProgramOptions.Safe;

    /// <summary>The scratch model's name: its files, in every program, start with this.</summary>
    public const string ModelName = "cpm-field-test";

    /// <param name="modeler">The Engine model to work on (the command test gives one read from a real .EDB); a new one when null.</param>
    public static void Run(FieldContext ctx, OfflineEtabs? modeler = null)
    {
        ctx.Section(Section);
        modeler ??= new OfflineEtabs();
        var open = ctx.Link;
        var program = ctx.Program;
        var snapshots = ResultTools.SnapshotRoot;
        ctx.Link = modeler;
        ctx.Program = CsiProgram.Etabs;
        ResultTools.SnapshotRoot = Path.Combine(ctx.Folder, "snapshots", "modeler");
        try { Steps(ctx, modeler); }
        finally
        {
            ResultTools.SnapshotRoot = snapshots;
            ctx.Link = open;
            ctx.Program = program;
        }
    }

    /// <summary>
    /// The checker on models broken on purpose, one fault each (CsiProMax.Checks.Stability.BrokenModels): each fault is
    /// found by the check that promises it, naming the object, with a fix; the sound model gives no error. The same
    /// broken models open in the Modeler from the checker's window.
    /// </summary>
    private static void Instabilities(FieldContext ctx)
    {
        foreach (var c in CsiProMax.Checks.Stability.BrokenModels.All)
            ctx.Step($"the instability checker on a broken model: {c.What}", () =>
            {
                var report = CsiProMax.Checks.Stability.StabilityCheck.Run(CsiProMax.Checks.Stability.FromStructural.Read(c.Build(), c.Program));
                var found = string.Join(" | ", report.Findings.Take(6).Select(f => $"{f.Level} {f.Check}: {f.Message}"));
                if (c.Check.Length == 0)
                {
                    FieldContext.Expect(report.Errors == 0, "the sound model has errors: " + found);
                    return "no errors, as it should";
                }
                var hit = report.Findings.Where(f => f.Check == c.Check).ToList();
                FieldContext.Expect(hit.Count > 0, $"no '{c.Check}' finding: " + found);
                FieldContext.Expect(c.Object.Length == 0 || hit.Any(f => f.Objects.Any(o => o.Name.Split('@')[0] == c.Object) || f.Message.Contains(c.Object)), $"'{c.Object}' is not named: " + found);
                FieldContext.Expect(hit.All(f => f.Fix.Length > 0), "a finding has no fix");
                return hit[0].Message;
            });
    }

    private static string Q(string text) => JsonSerializer.Serialize(text);
    private static string List(IEnumerable<string> names) => "[" + string.Join(",", names.Select(Q)) + "]";
    private static int Int(JsonNode? node) => node?.GetValue<int>() ?? -1;
    private static List<string> Names(JsonNode answer) => answer["names"]!.AsArray().Select(n => n!.GetValue<string>()).ToList();

    private static void Steps(FieldContext ctx, OfflineEtabs modeler)
    {
        ctx.ClearTools();
        ctx.Offer(EtabsTools.All);
        ctx.Offer(ModelerTools.All);
        ctx.Offer(ProgramTools.Modeler);
        ctx.Offer(HandTools.All);
        ctx.Offer(TowerTools.All);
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
        var folder = Q(ctx.Folder);

        // A new model from the template: three stories, two bays each way.
        ctx.Tool("new_model", """{"title":"CPM field test","template":"concrete_frame","x_spans":[6,6],"y_spans":[5,5],"stories":3,"story_height":3.2,"sdl":2,"live":3}""", a =>
        {
            FieldContext.Expect(Int(a["stories"]) == 3, $"3 stories were asked for, the model has {a["stories"]}");
            FieldContext.Expect(Int(a["frames"]) == 63 && Int(a["areas"]) == 12, $"27 columns, 36 beams and 12 slabs were expected, the model has {a["frames"]} frames and {a["areas"]} areas");
        });
        var context = ctx.Tool("get_model_context", "{}", a =>
        {
            // The counts and units of the model under test (the new model's 27 columns, 36 beams and 12 floors in kN, m; any
            // model's own, so the steps run on a large real model too: Ahmed 2026-12-06).
            var c = a["counts"]!;
            int Count(string kind) => modeler.Frames().Count(f => f.Kind == kind);
            int Areas(string kind) => modeler.Areas().Count(x => x.Kind == kind);
            FieldContext.Expect(Int(c["columns"]) == Count("column") && Int(c["beams"]) == Count("beam") && Int(c["braces"]) == Count("brace") && Int(c["floors"]) == Areas("floor") && Int(c["walls"]) == Areas("wall"),
                $"the counts are not the model's {Count("column")} columns, {Count("beam")} beams, {Count("brace")} braces, {Areas("floor")} floors, {Areas("wall")} walls: " + c.ToJsonString());
            FieldContext.Expect(string.Equals(a["units"]!["force"]!.GetValue<string>(), modeler.Model.Units.Force, StringComparison.OrdinalIgnoreCase) && string.Equals(a["units"]!["length"]!.GetValue<string>(), modeler.Model.Units.Length, StringComparison.OrdinalIgnoreCase), $"the units are not the model's {modeler.Model.Units.Force}, {modeler.Model.Units.Length}: " + a["units"]!.ToJsonString());
            foreach (var key in new[] { "file", "program", "version", "locked", "stories", "frame_sections", "slab_and_wall_sections", "materials", "load_patterns", "load_cases", "combinations", "selected", "selected_count" })
                FieldContext.Expect(a[key] is not null, $"the answer has no '{key}'");
        });
        if (context is null && modeler.Stories().Count == 0) { ctx.Fail("the Modeler's model", "the model could not be started, so the Modeler's other tools were not run"); ctx.Coverage("every Modeler tool was run"); return; }
        // A model with no beams (SAFE 20.1's flat-plate example RC-PN, Ehab 2026-12-14) draws its test beams with the column section the steps define.
        var beamSection = modeler.Frames().FirstOrDefault(f => f.Kind == "beam")?.Section ?? "CPM-C400";
        // The instabilities the model has before the steps (none on a new model).
        var instabilityBefore = (ctx.Call(StabilityTools.Name, "{}")["findings"]?.AsArray() ?? []).Where(f => f!["level"]?.GetValue<string>() == "error").Select(f => f!["message"]!.GetValue<string>()).ToHashSet();
        var cases = modeler.LoadCases();

        // Detailing > Bar Selection and Curtailment Rule (ETABS 23.2 pictures in field/reference-forms/etabs/Detailing): a rule
        // set from its form is kept with the model and reads back the same; null puts ETABS's defaults back.
        ctx.Tool("set_detailing_rules", """{"form":"beam","values":{"main":{"curt":"rules","checkDev":true},"long":{"maxSp":0.2}}}""", _ => { });
        ctx.Tool("detailing_rules", "{}", a => FieldContext.Expect(a["rules"]?["beam"]?["main"]?["curt"]?.GetValue<string>() == "rules" && a["rules"]?["beam"]?["long"]?["maxSp"]?.GetValue<double>() == 0.2, "the beam rule did not read back: " + a.ToJsonString()));
        ctx.Tool("set_detailing_rules", """{"form":"beam","values":null}""", _ => { });
        ctx.Tool("detailing_rules", "{}", a => FieldContext.Expect(a["rules"]?["beam"] is null, "the beam rule is still set after defaults: " + a.ToJsonString()));

        // What ETABS's dialogs define.
        ctx.Tool("add_concrete", """{"name":"CPM-C35","fc":35000,"elastic_modulus":32000000,"unit_weight":25}""", _ => FieldContext.Expect(modeler.Materials().Contains("CPM-C35"), "the material CPM-C35 is not in the model"));
        ctx.Refused("add_concrete", """{"name":"CPM-C35","fc":35000,"elastic_modulus":32000000}""", "already", "tool add_concrete says no to a name that is taken");
        foreach (var (name, json) in new[]
        {
            ("CPM-C400", """{"name":"CPM-C400","kind":"column","depth":0.4,"width":0.4,"material":"CPM-C35"}"""),
            ("CPM-B250x500", """{"name":"CPM-B250x500","kind":"beam","depth":0.5,"width":0.25,"material":"CPM-C35"}"""),
            ("CPM-S180", """{"name":"CPM-S180","kind":"slab","thickness":0.18,"material":"CPM-C35"}"""),
            ("CPM-W200", """{"name":"CPM-W200","kind":"wall","thickness":0.2,"material":"CPM-C35"}"""),
        })
            ctx.Tool("add_section", json, _ => FieldContext.Expect(modeler.FrameSections().Concat(modeler.AreaSections()).Contains(name), $"the section {name} is not in the model"), $"tool add_section {name}");
        ctx.Refused("add_section", """{"name":"CPM-X","kind":"column","depth":0.4,"width":0.4,"material":"no such material"}""", "no material", "tool add_section says no to a material that is not there");
        // A story 3 m over the model's top story (12.6 on the new model).
        var roofZ = modeler.Stories()[^1].Elevation + 3;
        var firstStory = modeler.Stories()[Math.Min(1, modeler.Stories().Count - 1)].Name;
        ctx.Tool("add_stories", """{"stories":[{"name":"CPM-Roof","height":3}]}""", _ =>
        {
            var top = modeler.Stories()[^1];
            FieldContext.Expect(top.Name == "CPM-Roof" && Math.Abs(top.Elevation - roofZ) < 1e-6, $"the top story should be CPM-Roof at {roofZ}, it is {top.Name} at {top.Elevation}");
        });
        ctx.Tool("add_grids", """{"grids":[{"label":"CPM-X","direction":"X","coordinate":18},{"label":"CPM-Y","direction":"Y","coordinate":15}]}""", _ =>
            FieldContext.Expect(modeler.Grids().Any(g => g.Label == "CPM-X" && Math.Abs(g.Coordinate - 18) < 1e-9) && modeler.Grids().Any(g => g.Label == "CPM-Y"), "the grid lines CPM-X and CPM-Y are not in the model"));

        // A small roof structure over one bay, and a wall: every kind of member, each read back.
        List<string> columns = [], beams = [], slabs = [], walls = [];
        ctx.Tool("add_columns", """{"points":[[0,0],[6,0],[6,5],[0,5]],"stories":["CPM-Roof"],"section":"CPM-C400"}""", a =>
        {
            columns = Names(a);
            var made = modeler.Frames().Where(f => columns.Contains(f.Name)).ToList();
            FieldContext.Expect(columns.Count == 4 && made.Count == 4 && made.All(f => f.Kind == "column" && f.Section == "CPM-C400" && f.Story == "CPM-Roof" && Math.Abs(f.Z1 - (roofZ - 3)) < 1e-6 && Math.Abs(f.Z2 - roofZ) < 1e-6),
                $"4 columns from {roofZ - 3} to {roofZ} with section CPM-C400 were expected: " + string.Join("; ", made.Select(f => $"{f.Name} {f.Kind} {f.Section} {f.Z1}-{f.Z2}")));
        });
        ctx.Tool("add_beams", $$"""{"lines":[[0,0,6,0],[6,0,6,5],[6,5,0,5],[0,5,0,0]],"stories":["CPM-Roof"],"section":{{Q(beamSection)}}}""", a =>
        {
            beams = Names(a);
            var made = modeler.Frames().Where(f => beams.Contains(f.Name)).ToList();
            FieldContext.Expect(beams.Count == 4 && made.Count == 4 && made.All(f => f.Kind == "beam" && Math.Abs(f.Z1 - roofZ) < 1e-6), $"4 beams at {roofZ} were expected: " + string.Join("; ", made.Select(f => $"{f.Name} {f.Kind} at {f.Z1}")));
        });
        ctx.Tool("add_slabs", """{"outlines":[[[0,0],[6,0],[6,5],[0,5]]],"stories":["CPM-Roof"],"section":"CPM-S180"}""", a =>
        {
            slabs = Names(a);
            var made = modeler.Areas().Where(x => slabs.Contains(x.Name)).ToList();
            FieldContext.Expect(slabs.Count == 1 && made.Count == 1 && made[0].Kind == "floor" && made[0].Section == "CPM-S180" && made[0].Corners.Count == 4, "one floor with 4 corners and section CPM-S180 was expected");
        });
        ctx.Tool("add_walls", $$"""{"lines":[[12,0,12,5]],"stories":[{{Q(firstStory)}}],"section":"CPM-W200"}""", a =>
        {
            walls = Names(a);
            var made = modeler.Areas().Where(x => walls.Contains(x.Name)).ToList();
            FieldContext.Expect(walls.Count == 1 && made.Count == 1 && made[0].Kind == "wall" && made[0].Section == "CPM-W200", "one wall with section CPM-W200 was expected");
        });
        ctx.Refused("add_columns", """{"points":[[0,0]],"stories":["No such story"],"section":"CPM-C400"}""", "No story named", "tool add_columns says no to a story that is not there");
        ctx.Refused("add_beams", """{"lines":[[0,0,6,0]],"section":"No such section"}""", "no frame section", "tool add_beams says no to a section that is not there");

        if (beams.Count > 0)
            ctx.Tool("set_section", $$"""{"frames":{{List(beams)}},"section":"CPM-B250x500"}""", a =>
            {
                FieldContext.Expect(Int(a["done"]) == beams.Count && a["failed"]!.AsArray().Count == 0, "not every beam was changed: " + a.ToJsonString());
                FieldContext.Expect(modeler.Frames().Where(f => beams.Contains(f.Name)).All(f => f.Section == "CPM-B250x500"), "the beams do not have the section CPM-B250x500 when read back");
            }, "tool set_section on frames");
        if (slabs.Count > 0)
        {
            var other = modeler.AreaSections().First(s => s != "CPM-S180" && s != "CPM-W200");
            ctx.Tool("set_section", $$"""{"areas":{{List(slabs)}},"section":{{Q(other)}}}""", _ => FieldContext.Expect(modeler.Areas().First(x => x.Name == slabs[0]).Section == other, $"the slab does not have the section {other} when read back"), "tool set_section on areas");
        }

        // Supports: at the base, then one point by name.
        var baseZ = modeler.Stories()[0].Elevation;
        var basePoints = modeler.Points().Where(p => Math.Abs(p.Z - baseZ) < 1e-6).Select(p => p.Name).ToList();
        ctx.Tool("set_supports", """{"type":"pinned","at_base":true}""", a =>
        {
            FieldContext.Expect(Int(a["done"]) >= Math.Min(9, Math.Max(1, basePoints.Count)) && a["failed"]!.AsArray().Count == 0, "the column bases were not all set: " + a.ToJsonString());
            FieldContext.Expect(basePoints.Count > 0 && modeler.Restraint(basePoints[0]).SequenceEqual([true, true, true, false, false, false]), "a base point is not pinned when read back");
        }, "tool set_supports pinned at the base");
        ctx.Tool("set_supports", """{"type":"fixed","at_base":true}""", _ => FieldContext.Expect(basePoints.All(p => modeler.Restraint(p).All(r => r)), "not every base point is fixed when read back"), "tool set_supports fixed at the base");
        var topPoint = modeler.Points().OrderByDescending(p => p.Z).First().Name;
        ctx.Tool("set_supports", $$"""{"type":"pinned","points":[{{Q(topPoint)}}]}""", _ => FieldContext.Expect(modeler.Restraint(topPoint).SequenceEqual([true, true, true, false, false, false]), "the point is not pinned when read back"), "tool set_supports on a named point");
        ctx.Tool("set_supports", $$"""{"type":"free","points":[{{Q(topPoint)}}]}""", _ => FieldContext.Expect(modeler.Restraint(topPoint).All(r => !r), "the point is not free when read back"), "tool set_supports free");

        // Loads and a combination.
        ctx.Tool("add_load_pattern", """{"name":"CPM-SDL","type":"Super Dead","self_weight":0}""", _ =>
        {
            FieldContext.Expect(modeler.LoadPatterns().Any(p => p.Name == "CPM-SDL" && p.Type == "Super Dead"), "the pattern CPM-SDL is not in the model");
            FieldContext.Expect(modeler.LoadCases().Contains("CPM-SDL"), "the pattern CPM-SDL has no load case of its name");
        });
        ctx.Refused("add_load_pattern", """{"name":"CPM-SDL","type":"Super Dead"}""", "already", "tool add_load_pattern says no to a name that is taken");
        if (beams.Count > 0 && slabs.Count > 0)
        {
            var (beam, slab) = (beams[0].Split('@')[0], slabs[0].Split('@')[0]);
            ctx.Tool("set_loads", $$"""{"frames":{{List(beams)}},"areas":{{List(slabs)}},"pattern":"CPM-SDL","value":4}""", a =>
            {
                FieldContext.Expect(Int(a["done"]) == beams.Count + slabs.Count, "not every object was loaded: " + a.ToJsonString());
                var onBeam = modeler.Model.LineLoads.Where(l => l.Object == beam && l.Story == "CPM-Roof" && l.Pattern == "CPM-SDL").Sum(Fval);
                var onSlab = modeler.Model.AreaLoads.Where(l => l.Object == slab && l.Story == "CPM-Roof" && l.Pattern == "CPM-SDL").Sum(Fval);
                FieldContext.Expect(Math.Abs(onBeam - 4) < 1e-9 && Math.Abs(onSlab - 4) < 1e-9, $"4 was put on the beam and the slab; the model has {onBeam} and {onSlab}");
            });
            ctx.Tool("set_loads", $$"""{"frames":[{{Q(beams[0])}}],"pattern":"CPM-SDL","value":1.5,"add":true}""", _ =>
            {
                var onBeam = modeler.Model.LineLoads.Where(l => l.Object == beam && l.Story == "CPM-Roof" && l.Pattern == "CPM-SDL").Sum(Fval);
                FieldContext.Expect(Math.Abs(onBeam - 5.5) < 1e-9, $"1.5 was added to 4; the model has {onBeam}");
            }, "tool set_loads adds to the load there");
        }
        ctx.Refused("set_loads", """{"frames":["no such frame"],"pattern":"No such pattern","value":1}""", "no load pattern", "tool set_loads says no to a pattern that is not there");
        var factors = string.Join(",", cases.Take(2).Append("CPM-SDL").Select(c => $$"""{"case":{{Q(c)}},"factor":1.4}"""));
        ctx.Tool("add_combination", $$"""{"name":"CPM-ULS","cases":[{{factors}}]}""", _ => FieldContext.Expect(modeler.Combos().Contains("CPM-ULS"), "the combination CPM-ULS is not in the model"));
        ctx.Refused("add_combination", """{"name":"CPM-BAD","cases":[{"case":"No such case","factor":1}]}""", "No load case named", "tool add_combination says no to a case that is not there");

        // Reading: every filter of query_objects, the selection, the tables.
        var columnCount = modeler.Frames().Count(f => f.Kind == "column");
        ctx.Tool("query_objects", """{"kind":"column","limit":0}""", a => FieldContext.Expect(Int(a["count"]) == columnCount && a["objects"]!.AsArray().Count == 0, $"{columnCount} columns and no list were expected: {a["count"]}"), "tool query_objects by kind, counts only");
        ctx.Tool("query_objects", """{"kind":"beam","story":"CPM-Roof"}""", a => FieldContext.Expect(Int(a["count"]) == 4, $"4 beams on CPM-Roof were expected: {a["count"]}"), "tool query_objects by story");
        ctx.Tool("query_objects", """{"section":"CPM-C400"}""", a => FieldContext.Expect(Int(a["count"]) == 4, $"4 objects with CPM-C400 were expected: {a["count"]}"), "tool query_objects by section");
        ctx.Tool("query_objects", $$"""{"names":{{List(columns.Take(2).Concat(walls))}}}""", a =>
        {
            FieldContext.Expect(Int(a["count"]) == Math.Min(2, columns.Count) + walls.Count, $"the named objects were not all found: {a["count"]}");
            foreach (var o in a["objects"]!.AsArray())
                FieldContext.Expect(o!["name"] is not null && o["kind"] is not null && o["section"] is not null && (o["corners"] is not null || (o["from"] is not null && o["to"] is not null && o["length"] is not null && o["story"] is not null)), "an object is missing a field: " + o.ToJsonString());
        }, "tool query_objects by name, every field");
        ctx.Tool("select_objects", $$"""{"frames":{{List(columns.Take(2))}},"areas":{{List(slabs)}}}""", a =>
        {
            FieldContext.Expect(Int(a["selected"]) == Math.Min(2, columns.Count) + slabs.Count, "not everything was selected: " + a.ToJsonString());
            FieldContext.Expect(modeler.Selected().Count == Math.Min(2, columns.Count) + slabs.Count, $"the selection has {modeler.Selected().Count} objects when read back");
        });
        ctx.Tool("select_objects", $$"""{"frames":{{List(beams.Take(1))}},"keep_selection":true}""", _ => FieldContext.Expect(modeler.Selected().Count == Math.Min(2, columns.Count) + slabs.Count + Math.Min(1, beams.Count), $"the selection has {modeler.Selected().Count} objects after adding one"), "tool select_objects keeps the selection");
        ctx.Tool("query_objects", """{"selected_only":true}""", a => FieldContext.Expect(Int(a["count"]) == modeler.Selected().Count, $"{modeler.Selected().Count} objects are selected, the answer has {a["count"]}"), "tool query_objects, the selection only");
        ctx.Tool("select_objects", """{"frames":["no such frame"]}""", a => FieldContext.Expect(Int(a["selected"]) == 0 && a["failed"]!.AsArray().Count == 1 && modeler.Selected().Count == 0, "a name that is not there should be reported as failed, and the selection cleared: " + a.ToJsonString()), "tool select_objects reports a name that is not there");
        ctx.Tool("list_tables", "{}", a => FieldContext.Expect(Int(a["count"]) >= 5, $"the Modeler's own tables were expected: {a["count"]}"));
        ctx.Tool("list_tables", """{"contains":"story","include_empty":true}""", a => FieldContext.Expect(a["tables"]!.AsArray().Any(t => t!.GetValue<string>().Contains("Story Definitions", StringComparison.Ordinal)), "Story Definitions was not found by 'story'"), "tool list_tables with a search");
        foreach (var table in modeler.Tables())
            ctx.Tool("read_table", $$"""{"table":{{Q(table.Name)}},"limit":5}""", a => FieldContext.Expect(a["fields"]!.AsArray().Count > 0, "the table has no fields"), $"tool read_table {table.Name}");
        ctx.Tool("read_table", """{"table":"Frame Assignments - Section Properties","where":{"Story":"CPM-Roof"},"fields":["UniqueName","Section Property"],"offset":1,"limit":2}""", a =>
        {
            FieldContext.Expect(Int(a["row_count"]) == 8 && a["rows"]!.AsArray().Count == 2 && a["fields"]!.AsArray().Count == 2, "8 frames on CPM-Roof, 2 rows of 2 fields were expected: " + a.ToJsonString());
            FieldContext.Expect(a["note"] is not null, "no note says there are more rows");
        }, "tool read_table with where, fields, offset and limit");
        ctx.Refused("read_table", """{"table":"Story Drift"}""", "no table", "tool read_table says no to a table that is not there");

        Defining(ctx, modeler);
        Editing(ctx, modeler);
        DefineItems(ctx, modeler);
        Tables(ctx, modeler);
        FileExports(ctx, modeler);
        ModelerCheck.FieldSteps(ctx);
        Lateral(ctx, modeler);
        Analysis(ctx, modeler);

        // The checks and the quantities.
        ctx.Tool("check_model", "{}", a => FieldContext.Expect(Int(a["errors"]) == 0, "the model the test built has errors: " + a["findings"]!.ToJsonString()));
        // No instability but what the model had before the steps, or the bay the steps drew on CPM-Roof where the model under
        // test has no columns under it (a real model: Ahmed 2026-12-06).
        ctx.Tool(StabilityTools.Name, "{}", a => FieldContext.Expect(a["findings"]!.AsArray().Where(f => f!["level"]?.GetValue<string>() == "error").All(f => instabilityBefore.Contains(f!["message"]!.GetValue<string>()) || f!["message"]!.GetValue<string>().Contains("on CPM-Roof", StringComparison.Ordinal))
            && a["checked"]?["stiffness_check"]?.GetValue<bool>() == true,
            "the model the test built should have no instability, and the stiffness check should run: " + a["findings"]!.ToJsonString() + " " + a["notes"]!.ToJsonString()));
        Instabilities(ctx);
        ctx.Tool("model_quantities", "{}", a =>
        {
            var rows = a["rows"]!.AsArray();
            FieldContext.Expect(rows.Count >= 4 && rows.Any(r => r!["section"]!.GetValue<string>() == "CPM-C400" && Int(r["count"]) == 4), "4 columns with CPM-C400 were expected in the quantities: " + rows.ToJsonString());
        });

        // No analysis here: the result tools answer plainly, and the analysis says where it is run.
        foreach (var name in new[] { "results_overview", "check_drift", "check_torsion", "check_story_irregularity", "check_modal", "design_ratios", "check_report" })
            ctx.Tool(name, "{}", a => FieldContext.Expect(a.ToJsonString().Contains("not available", StringComparison.Ordinal), "with no analysis the answer should say 'not available'"), $"tool {name} with no analysis says so");
        ctx.Refused("run_analysis", "{}", "cannot analyse", "tool run_analysis says no in the Modeler");
        ctx.Refused("run_design", "{}", "cannot analyse or design", "tool run_design says no in the Modeler");

        // ETABS's Frame/Wall Nonlinear Hinges forms, read back in the scratch ETABS (EtabsHingeRoundTrip.Check).
        EtabsHingeRoundTrip.Define(ctx);
        // ETABS's Link Property Data forms (every type), kept as ETABS's own tables and read back field by field (EtabsLinkRoundTrip.Check).
        EtabsLinkRoundTrip.Define(ctx);

        // The files the programs open.
        var saved = ctx.Tool("save_model_as", $$"""{"name":"{{ModelName}}","folder":{{folder}}}""", a =>
        {
            var file = a["file"]!.GetValue<string>();
            FieldContext.Expect(File.Exists(file) && new FileInfo(file).Length > 1000, $"the file {file} was not written");
            FieldContext.Expect(File.Exists(a["modeler_file"]!.GetValue<string>()), "the Modeler's own file was not written beside it");
            FieldContext.Expect(a["modeler_file"]!.GetValue<string>().EndsWith(CsiProMax.Model.ModelFile.Etabs, StringComparison.OrdinalIgnoreCase), $"an ETABS model's own file is {a["modeler_file"]}, not a .cpme"); // ETABS itself
            FieldContext.Expect(Int(a["errors"]) == 0, "the saved model has errors: " + a["findings"]!.ToJsonString());
        });
        if (saved?["file"]?.GetValue<string>() is { } e2k)
        {
            ctx.Files[CsiProgram.Etabs.Key] = e2k;
            ctx.Written = (modeler.Stories().Count - 1, modeler.Frames().Count, modeler.Areas().Count);
            ctx.Tool("save_model", "{}", a => FieldContext.Expect(string.Equals(a["saved"]!.GetValue<string>(), e2k, StringComparison.OrdinalIgnoreCase), $"it saved to {a["saved"]}, not to the model's own file"));
        }

        // The other programs' files, each written by that program's own part of the test.
        Safe.SafeFieldSteps.Modeler(ctx);
        Sap2000.SapFieldSteps.Modeler(ctx);

        // Snapshots, a delete between them, and the files read back.
        ctx.Tool("model_snapshot", """{"name":"cpm-before"}""", a => FieldContext.Expect(Int(a["frames"]) == modeler.Frames().Count && Int(a["areas"]) == modeler.Areas().Count, "the snapshot does not hold every object: " + a.ToJsonString()));
        if (columns.Count > 0 && walls.Count > 0)
            ctx.Tool("delete_objects", $$"""{"frames":[{{Q(columns[^1])}}],"areas":{{List(walls)}}}""", a =>
            {
                FieldContext.Expect(Int(a["done"]) == 2 && a["failed"]!.AsArray().Count == 0, "the column and the wall were not both deleted: " + a.ToJsonString());
                FieldContext.Expect(!modeler.Frames().Any(f => f.Name == columns[^1]) && !modeler.Areas().Any(x => x.Name == walls[0]), "a deleted object is still in the model");
            });
        else ctx.Refused("delete_objects", "{}", "Give 'frames' or 'areas'", "tool delete_objects says no with nothing to delete");
        ctx.Tool("list_snapshots", "{}", a => FieldContext.Expect(Int(a["count"]) >= 1, "the snapshot is not listed"));
        ctx.Tool("compare_snapshots", """{"from":"cpm-before"}""", a =>
        {
            FieldContext.Expect(Int(a["frames"]!["removed"]) == 1 && Int(a["areas"]!["removed"]) == 1, "one frame and one area removed were expected: " + a.ToJsonString());
        });
        if (ctx.Files.TryGetValue(CsiProgram.Etabs.Key, out var written))
        {
            ctx.Tool("open_model_file", $$"""{"path":{{Q(CsiProMax.Model.ModelFile.Beside(written) ?? CsiProMax.Model.ModelFile.PathFor(written, "etabs"))}}}""", a => Same(ctx, a, "the Modeler's own file"), "tool open_model_file reads the .cpme back");
            ctx.Tool("open_model_file", $$"""{"path":{{Q(written)}}}""", a =>
            {
                Same(ctx, a, "the .e2k");
                FieldContext.Expect(modeler.Materials().Contains("CPM-C35") && modeler.FrameSections().Contains("CPM-C400") && modeler.AreaSections().Contains("CPM-W200") && modeler.LoadPatterns().Any(p => p.Name == "CPM-SDL") && modeler.Combos().Contains("CPM-ULS"),
                    "the material, the sections, the load pattern or the combination did not come back from the .e2k");
            }, "tool open_model_file reads the .e2k back");
        }
        // The SAP2000 and SAFE files the Modeler wrote open again just as they were (Ahmed 2026-11-26: "to and from the
        // csi promax ... the user does not feel anything"): the whole model, nothing to say about them.
        foreach (var (key, ext) in new[] { (CsiProgram.Sap2000.Key, ".s2k"), (CsiProgram.Safe.Key, ".f2k") })
            if (ctx.Files.TryGetValue(key, out var file) && File.Exists(file))
                ctx.Tool("open_model_file", $$"""{"path":{{Q(file)}}}""", a =>
                {
                    Same(ctx, a, "the " + ext);
                    FieldContext.Expect(a["not_read"] is null, $"the {ext} the Modeler wrote should open with nothing left out: " + a["not_read"]?.ToJsonString());
                }, $"tool open_model_file reads the {ext} back, the whole model");
        FileTypes(ctx, modeler);
        if (ctx.Files.TryGetValue(CsiProgram.Etabs.Key, out var e2kAgain))
            ctx.Tool("open_model_file", $$"""{"path":{{Q(e2kAgain)}}}""", a => Same(ctx, a, "the .e2k"), "tool open_model_file opens the .e2k again for the steps after");
        ctx.Refused("open_model_file", $$"""{"path":{{Q(Path.Combine(ctx.Folder, "no such file.e2k"))}}}""", "no file", "tool open_model_file says no to a file that is not there");

        ctx.Coverage("every Modeler tool was run");
    }

    /// <summary>
    /// The Define forms' tools (add, change, rename and delete, the way SAP2000's forms do) and the window's hand edits
    /// with undo. What is added here is deleted again, so the files the programs open are the ones the steps above built.
    /// </summary>
    private static void Defining(FieldContext ctx, OfflineEtabs modeler)
    {
        string Done(JsonNode a) => a["done"]?.GetValue<string>() ?? "";
        ctx.Tool("model_definitions", "{}", a =>
        {
            FieldContext.Expect(a["stories"]!.AsArray().Count == modeler.Stories().Count - 1, "the forms' story list does not match the model");
            FieldContext.Expect(a["combinations"]!.AsArray().Any(c => c!["name"]!.GetValue<string>() == "CPM-ULS" && c["cases"]!.AsArray().Count > 0), "CPM-ULS and its cases are not in the definitions: " + a["combinations"]!.ToJsonString());
            FieldContext.Expect(a["frame_sections"]!.AsArray().Any(x => x!["name"]!.GetValue<string>() == "CPM-C400" && x["used"]!.GetValue<int>() > 0), "CPM-C400 and its use are not in the definitions");
        });
        // The program the model is for (Ahmed 2026-11-26): changed and changed back, the model otherwise as it was.
        var target = modeler.Model.Target;
        ctx.Tool("set_model_program", """{"program":"sap2000"}""", a => FieldContext.Expect(modeler.Model.Target == "sap2000" && a["was"]?.GetValue<string>() == CsiProMax.Model.StructuralModel.TargetName(target), "the model is not made for SAP2000 now: " + a.ToJsonString()), "tool set_model_program, to SAP2000");
        ctx.Tool("set_model_program", $$"""{"program":{{Q(target)}}}""", a => FieldContext.Expect(modeler.Model.Target == target, "the model's program did not come back: " + a.ToJsonString()), "tool set_model_program, back");
        // A units change (Ahmed 2026-11-27): the model shown in N, mm, saved in its own units, and back exactly.
        var ownText = CsiProMax.E2k.E2kWriter.Write(modeler.Model);
        var ownLength = modeler.Model.Units.Length;
        var height = modeler.Model.Stories.Count > 1 ? modeler.Model.Stories[1].Height : 0;
        // Units other than the model's own: N, mm (kN, m for a model kept in mm).
        var (showForce, showLength) = string.Equals(ownLength, "mm", StringComparison.OrdinalIgnoreCase) ? ("kN", "m") : ("N", "mm");
        ctx.Tool("set_display_units", $$"""{"force":{{Q(showForce)}},"length":{{Q(showLength)}},"temperature":"C"}""", a => FieldContext.Expect(string.Equals(modeler.Model.Units.Length, showLength, StringComparison.OrdinalIgnoreCase) && modeler.SavedUnits is not null && (height == 0 || Math.Abs(modeler.Model.Stories[1].Height - height * CsiProMax.Model.ModelUnits.Factor(CsiProMax.Model.ModelUnits.Dim.Len, new CsiProMax.Model.Units { Force = "N", Length = ownLength }, new CsiProMax.Model.Units { Force = "N", Length = showLength })) < 1e-6 * Math.Max(1, Math.Abs(modeler.Model.Stories[1].Height))), $"the model is not shown in {showForce}, {showLength}: " + a.ToJsonString()), "tool set_display_units, N mm");
        ctx.Tool("set_display_units", """{"own":true}""", a => FieldContext.Expect(modeler.SavedUnits is null && Same(CsiProMax.E2k.E2kWriter.Write(modeler.Model), ownText), "back in its own units the model is not as it was: " + a.ToJsonString()), "tool set_display_units, back");
        // Several towers (Ahmed 2026-12-31), which only ETABS models have: allowed, one added, and given up again with the model as it was.
        ctx.Tool("set_model_program", """{"program":"etabs"}""", a => FieldContext.Expect(modeler.Model.Target == "etabs", "the model is not made for the first program: " + a.ToJsonString()), "tool set_model_program, for the towers");
        ownText = CsiProMax.E2k.E2kWriter.Write(modeler.Model);
        ctx.Tool("edit_towers", """{"action":"allow","tower":"T1"}""", a => FieldContext.Expect(modeler.Model.Towers?.Count == 1, "the model has no tower: " + a.ToJsonString()), "tool edit_towers allows several towers");
        ctx.Tool("edit_towers", """{"action":"add","tower":"T2","stories":2,"typical_height":3,"bottom_height":3}""", a => FieldContext.Expect(modeler.Model.Towers?.Count == 2 && modeler.Model.Stories.Count(x => x.Tower == "T2") == 3, "T2 and its two stories are not in the model: " + a.ToJsonString()), "tool edit_towers adds a tower");
        ctx.Tool("edit_towers", """{"action":"disallow","tower":"T1","combine":false}""", a => FieldContext.Expect(modeler.Model.Towers is null && Same(CsiProMax.E2k.E2kWriter.Write(modeler.Model), ownText), "without the towers the model is not as it was: " + a.ToJsonString()), "tool edit_towers gives them up");
        ctx.Tool("set_model_program", $$"""{"program":{{Q(target)}}}""", a => FieldContext.Expect(modeler.Model.Target == target, "the model's program did not come back: " + a.ToJsonString()), "tool set_model_program, back from the towers");
        // The story data sent back as it is, but the top story 0.1 higher, so the call changes the model (Ahmed 2026-12-06:
        // a step that changes nothing tests nothing).
        var topName = modeler.Model.Stories[^1].Name;
        var stories = modeler.Model.Stories.Skip(1).Select(x => $$"""{"name":{{Q(x.Name)}},"height":{{CsiProMax.E2k.E2kText.Number(x.Name == topName ? x.Height + 0.1 : x.Height)}},"was":{{Q(x.Name)}}}""");
        var frames = modeler.Frames().Count;
        ctx.Tool("define_stories", $$"""{"stories":[{{string.Join(",", stories)}}]}""", a => FieldContext.Expect(modeler.Frames().Count == frames, $"the story data was sent back as it is, and {frames - modeler.Frames().Count} objects went missing"));
        var grids = modeler.Model.Grids.Select(g => $$"""{"label":{{Q(g.Label)}},"direction":{{Q(g.Direction)}},"coordinate":{{CsiProMax.E2k.E2kText.Number(g.Coordinate)}}}""").ToList();
        var gridCount = grids.Count;
        ctx.Tool("define_grids", $$"""{"grids":[{{string.Join(",", grids.Append("""{"label":"CPM-G","direction":"X","coordinate":-3}"""))}}]}""", a => FieldContext.Expect(modeler.Model.Grids.Count == gridCount + 1, "the new grid line is not in the model"), "tool define_grids adds a grid line");
        ctx.Tool("define_grids", $$"""{"grids":[{{string.Join(",", grids)}}]}""", a => FieldContext.Expect(modeler.Model.Grids.Count == gridCount && !modeler.Model.Grids.Exists(g => g.Label == "CPM-G"), "the grid line was not deleted again"), "tool define_grids deletes it again");
        ctx.Tool("define_grid_system", """{"name":"CPM-GS","origin_x":10,"origin_y":5,"rotation":30,"grids":[{"label":"A","direction":"X","coordinate":0},{"label":"1","direction":"Y","coordinate":0}]}""",
            a => FieldContext.Expect(modeler.Model.MoreGridSystems.Exists(g => g.Name == "CPM-GS") && modeler.Model.Grids.Count(g => g.System == "CPM-GS") == 2, "CPM-GS with its two lines is not in the model"), "tool define_grid_system adds a grid system");
        ctx.Tool("define_grid_system", """{"name":"CPM-GS","delete":true}""",
            a => FieldContext.Expect(!modeler.Model.MoreGridSystems.Exists(g => g.Name == "CPM-GS") && modeler.Model.Grids.Count == gridCount, "CPM-GS was not deleted with its lines"), "tool define_grid_system deletes it again");
        ctx.Tool("define_material", """{"name":"CPM-C40","fc":40000,"elastic_modulus":35000000}""", a => FieldContext.Expect(modeler.Materials().Contains("CPM-C40"), "CPM-C40 was not added: " + Done(a)), "tool define_material adds a concrete");
        ctx.Tool("define_material", """{"name":"CPM-C45","was":"CPM-C40","fc":45000,"elastic_modulus":36000000}""", a => FieldContext.Expect(modeler.Model.Materials.Find(m => m.Name == "CPM-C45")?.Number("FC") == 45000, "CPM-C40 was not renamed and changed"), "tool define_material changes and renames it");
        ctx.Tool("define_frame_section", """{"name":"CPM-B300","kind":"beam","depth":0.6,"width":0.3,"material":"CPM-C45"}""", a => FieldContext.Expect(modeler.FrameSections().Contains("CPM-B300"), "CPM-B300 was not added"), "tool define_frame_section adds a beam section");
        ctx.Tool("define_frame_section", """{"name":"CPM-B350","was":"CPM-B300","kind":"beam","depth":0.65,"width":0.35,"material":"CPM-C45"}""", a => FieldContext.Expect(modeler.Model.FrameSections.Find(x => x.Name == "CPM-B350")?.Number("D") == 0.65, "CPM-B300 was not renamed and changed"), "tool define_frame_section changes and renames it");
        ctx.Tool("define_shell_section", """{"name":"CPM-S170","kind":"slab","thickness":0.18}""", a => FieldContext.Expect(modeler.AreaSections().Contains("CPM-S170"), "CPM-S170 was not added"), "tool define_shell_section adds a slab section");
        ctx.Tool("define_shell_section", """{"name":"CPM-S170","was":"CPM-S170","kind":"slab","thickness":0.19}""", a => FieldContext.Expect(modeler.Model.ShellSections.Find(x => x.Name == "CPM-S170")?.Thickness == 0.19, "CPM-S170's thickness did not change"), "tool define_shell_section changes it");
        ctx.Tool("define_load_pattern", """{"name":"CPM-WIND","type":"Wind","self_weight":0}""", a => FieldContext.Expect(modeler.LoadPatterns().Any(p => p.Name == "CPM-WIND"), "CPM-WIND was not added"), "tool define_load_pattern adds a pattern");
        ctx.Tool("define_load_pattern", """{"name":"CPM-W","was":"CPM-WIND","type":"Wind","self_weight":0}""", a => FieldContext.Expect(modeler.LoadPatterns().Any(p => p.Name == "CPM-W") && modeler.LoadCases().Contains("CPM-W"), "CPM-WIND and its case were not renamed"), "tool define_load_pattern renames it");
        ctx.Tool("define_combination", """{"name":"CPM-SLS","type":"Linear Add","cases":[{"case":"Dead","factor":1},{"case":"CPM-W","factor":0.6}]}""", a => FieldContext.Expect(modeler.Combos().Contains("CPM-SLS"), "CPM-SLS was not added"), "tool define_combination adds a combination");
        ctx.Tool("define_combination", """{"name":"CPM-ENV","type":"Envelope","cases":[{"case":"CPM-ULS","factor":1},{"case":"CPM-SLS","factor":1}]}""", a => FieldContext.Expect(modeler.Model.Combos.Find(c => c.Name == "CPM-ENV")?.Lines.Count(l => l[0] == "LOADCOMBO") == 2, "CPM-ENV does not hold the two combinations"), "tool define_combination makes an envelope of combinations");
        // A model saved into a program's own .EDB or .SDB keeps no work plane (HandTools.WorkPlaneRefusal): the tool says so
        // there, and there is no plane to rename or delete (every-option rerun 2026-12-15).
        var planesRefused = CsiProMax.Assistant.Tools.HandTools.WorkPlaneRefusal(modeler.Model) is not null;
        if (planesRefused)
            ctx.Refused("define_work_plane", """{"name":"CPM-WP1","points":[[0,0,0],[6,0,0],[0,6,3]]}""", "has no work planes", "tool define_work_plane says no on a model saved into the program's own file");
        else
        {
            ctx.Tool("define_work_plane", """{"name":"CPM-WP1","points":[[0,0,0],[6,0,0],[0,6,3]]}""", a => FieldContext.Expect(modeler.Model.WorkPlanes?.Exists(w => w.Name == "CPM-WP1") == true, "CPM-WP1 was not added: " + a.ToJsonString()), "tool define_work_plane adds a work plane by three points");
            ctx.Tool("define_work_plane", """{"name":"CPM-WP","was":"CPM-WP1"}""", a => FieldContext.Expect(modeler.Model.WorkPlanes?.Exists(w => w.Name == "CPM-WP") == true, "CPM-WP1 was not renamed"), "tool define_work_plane renames it");
            ctx.Refused("define_work_plane", """{"name":"CPM-WP2","points":[[0,0,0],[3,0,0],[6,0,0]]}""", "one line", "tool define_work_plane refuses three points on one line");
        }
        ctx.Refused("delete_definition", """{"kind":"frame_section","name":"CPM-C400"}""", "used by", "tool delete_definition keeps a section in use");
        CleanUpSteps(ctx, modeler);
        foreach (var (kind, name) in new[] { ("combination", "CPM-ENV"), ("combination", "CPM-SLS"), ("load_pattern", "CPM-W"), ("frame_section", "CPM-B350"), ("shell_section", "CPM-S170"), ("material", "CPM-C45"), ("work_plane", "CPM-WP") }.Where(d => !planesRefused || d.Item1 != "work_plane"))
            ctx.Tool("delete_definition", $$"""{"kind":"{{kind}}","name":"{{name}}"}""", a => FieldContext.Expect(Done(a).StartsWith("deleted", StringComparison.Ordinal), $"{name} was not deleted: " + a.ToJsonString()), $"tool delete_definition deletes {name}");

        // The window's own path: a hand edit and its undo, through HandModel as the window sends them.
        ctx.Step("a hand edit in the Modeler's window is undone and redone", () =>
        {
            HandModel.Reset();
            var before = modeler.LoadPatterns().Count;
            var add = HandModel.Handle(modeler, JsonDocument.Parse("""{"tool":"define_load_pattern","args":{"name":"CPM-HAND","type":"Other"}}""").RootElement);
            FieldContext.Expect(add["ok"]!.GetValue<bool>() && modeler.LoadPatterns().Count == before + 1, "the hand edit was not made: " + add.ToJsonString());
            var undo = HandModel.Handle(modeler, JsonDocument.Parse("""{"undo":true}""").RootElement);
            FieldContext.Expect(undo["ok"]!.GetValue<bool>() && modeler.LoadPatterns().Count == before, "undo did not take it back: " + undo.ToJsonString());
            var redo = HandModel.Handle(modeler, JsonDocument.Parse("""{"redo":true}""").RootElement);
            FieldContext.Expect(redo["ok"]!.GetValue<bool>() && modeler.LoadPatterns().Count == before + 1, "redo did not bring it back: " + redo.ToJsonString());
            HandModel.Handle(modeler, JsonDocument.Parse("""{"undo":true}""").RootElement);
            HandModel.Reset();
            FieldContext.Expect(modeler.LoadPatterns().Count == before, "the test's pattern was left in the model");
            return "made, undone, redone and undone again";
        });
    }

    /// <summary>
    /// Engine Commands > Model: Compare Model Files, Delete Unused Sections and Materials, Rename Many (Ahmed, 2026-12-30:
    /// "add them yes"), on definitions made here, so the later steps find the model as it was.
    /// </summary>
    private static void CleanUpSteps(FieldContext ctx, OfflineEtabs modeler)
    {
        var file = Path.Combine(ctx.Folder, "CPM compare" + Path.GetExtension(CsiProMax.Model.ModelFile.PathFor("a.e2k", modeler.Model.Target)));
        CsiProMax.Model.ModelFile.Save(modeler.Model, file);
        ctx.Tool("program_checklist", "{}", a => FieldContext.Expect(a["steps"]!.AsArray().Count == 0 && a["note"]!.GetValue<string>().Contains(((ICsiLink)modeler).Program.Name), "a model in no file of the program has a checklist: " + a.ToJsonString()), "tool program_checklist asks for the program's file first");
        ctx.Tool("compare_models", $$"""{"before":{{Q(file)}}}""", a => FieldContext.Expect(a["changes"]!.AsArray().Count == 0, "the model just saved is not the same: " + a["changes"]!.ToJsonString()), "tool compare_models finds no change in the file just saved");
        ctx.Tool("define_material", """{"name":"CPM-UM","fc":40000,"elastic_modulus":35000000}""", null, "tool define_material, one nothing uses");
        ctx.Tool("define_shell_section", """{"name":"CPM-US","kind":"slab","thickness":0.2,"material":"CPM-UM"}""", null, "tool define_shell_section, one nothing uses");
        ctx.Tool("compare_models", $$"""{"before":{{Q(file)}},"all_names":true}""", a =>
        {
            var added = a["changes"]!.AsArray().Where(c => c!["what"]!.GetValue<string>() == "added").SelectMany(c => c!["names"]!.AsArray()).Select(n => n!.GetValue<string>()).ToList();
            FieldContext.Expect(added.Contains("CPM-UM") && added.Contains("CPM-US"), "the material and section added are not told: " + a["changes"]!.ToJsonString());
        }, "tool compare_models tells what was added");
        ctx.Refused("compare_models", """{"before":"CPM no such file.e2k"}""", "no file", "tool compare_models says no to a file that is not there");
        ctx.Tool("preview_renames", """{"kind":"shell_section","names":["CPM-US"],"suffix":"-R"}""", a => FieldContext.Expect(a["can_rename"]!.GetValue<bool>() && a["renames"]![0]!["new_name"]!.GetValue<string>() == "CPM-US-R", "the new name is not CPM-US-R: " + a.ToJsonString()), "tool preview_renames");
        ctx.Refused("rename_definitions", """{"kind":"material","new_names":{"CPM-UM":"CPM-C45"}}""", "CPM-C45", "tool rename_definitions says no to a name that is taken");
        ctx.Tool("rename_definitions", """{"kind":"material","find":"CPM-UM","replace":"CPM-UM2"}""", a => FieldContext.Expect(modeler.Model.ShellSections.Find(x => x.Name == "CPM-US")?.Material == "CPM-UM2", "the slab section did not take the material's new name: " + a.ToJsonString()), "tool rename_definitions carries the name to what uses it");
        ctx.Tool("rename_definitions", """{"kind":"shell_section","names":["CPM-US"],"suffix":"-R"}""", a => FieldContext.Expect(modeler.AreaSections().Contains("CPM-US-R") && !modeler.AreaSections().Contains("CPM-US"), "CPM-US was not renamed: " + a.ToJsonString()), "tool rename_definitions, a suffix");
        ctx.Tool("unused_definitions", "{}", a =>
        {
            var names = a["unused"]!.AsArray().Select(x => x!["name"]!.GetValue<string>()).ToList();
            FieldContext.Expect(names.Contains("CPM-US-R") && names.Contains("CPM-UM2") && !names.Contains("CPM-C400"), "the list is not right: " + string.Join(", ", names));
        }, "tool unused_definitions");
        ctx.Tool("definition_usage", """{"kind":"material","name":"CPM-UM2"}""", a => FieldContext.Expect(a["used"]!.AsArray().Any(x => x!["name"]?.GetValue<string>() == "CPM-US-R"), "the section made of it is not named: " + a.ToJsonString()), "tool definition_usage");
        ctx.Refused("delete_unused_definitions", """{"items":[{"kind":"frame_section","name":"CPM-C400"}]}""", "CPM-C400", "tool delete_unused_definitions keeps a section in use");
        ctx.Tool("delete_unused_definitions", """{"items":[{"kind":"shell_section","name":"CPM-US-R"},{"kind":"material","name":"CPM-UM2"}]}""", a =>
            FieldContext.Expect(!modeler.AreaSections().Contains("CPM-US-R") && !modeler.Materials().Contains("CPM-UM2") && modeler.Materials().Contains("CPM-C45"), "not deleted, or too much: " + a.ToJsonString()), "tool delete_unused_definitions, only the ones named");
    }

    /// <summary>
    /// Draw Braces, Draw Joints and Edit > Replicate, Move and Divide Frames (Ahmed 2026-11-26: every button). Each is
    /// checked on the model, and the model is put back as it was afterwards, so the later counts still hold.
    /// </summary>
    /// <summary>Define > Reinforcing Bar Sizes and Modify/Show Rebar stay in the model (the .e2k has keywords for them, and
    /// the program opens them); the definitions kept as table rows are tried and taken back.</summary>
    private static void DefineItems(FieldContext ctx, OfflineEtabs modeler)
    {
        var m = modeler.Model;
        ctx.Tool("define_rebar_size", """{"name":"CPM16","area":0.000201,"diameter":0.016}""",
            a => FieldContext.Expect(CsiProMax.Model.DefineTables.RebarSizes(m).Exists(x => x.Name == "CPM16"), "no bar CPM16: " + a.ToJsonString()), "tool define_rebar_size, Define > Reinforcing Bar Sizes");
        ctx.Refused("define_rebar_size", """{"name":"CPM20","area":0.0003}""", "diameter", "tool define_rebar_size says no to a bar with no diameter");
        var concrete = m.FrameSections.FirstOrDefault(x => CsiProMax.Model.DefineTables.Rebar(m, x.Name) is { } r && r.GetValueOrDefault("TYPE") == "Column");
        if (concrete is not null)
        {
            ctx.Tool("define_frame_rebar", $$$"""{"section":{{{Q(concrete.Name)}}},"values":{"COVER":0.045}}""",
                a => FieldContext.Expect(CsiProMax.Model.DefineTables.Rebar(m, concrete.Name)!["COVER"] == "0.045", "the cover did not change: " + a.ToJsonString()), "tool define_frame_rebar, Frame Section > Modify/Show Rebar");
            ctx.Refused("define_frame_rebar", $$$"""{"section":{{{Q(concrete.Name)}}},"values":{"PATTERN":"many"}}""", "PATTERN", "tool define_frame_rebar says no to a wrong bar pattern");
        }
        ctx.Snapshotting?.Invoke();
        var before = CsiProMax.Model.ModelFile.ToJson(m);
        var unsaved = modeler.Unsaved;
        try
        {
            // A whole hinge, as the form writes one (EtabsHingeRoundTrip's M3 rows): a row with only IsSymmetric is no hinge
            // the program's form makes, and the Engine cannot write it into an .EDB without knowing what the program fills
            // in for the rest (every-button test on Ahmed's run copy, Ahmed 2026-12-06).
            // A hinge definition only where the program has hinges (SAFE has none: Ahmed 2026-12-17).
            if (!IsSafe(modeler))
            {
            var m3 = CsiProMax.Assistant.Etabs.EtabsHingeRoundTrip.All().First(h => h.Table == "Hinge Definitions - Moment M3");
            var h1 = new System.Text.Json.Nodes.JsonObject { ["table"] = m3.Table, ["name"] = "CPM-H1", ["rows"] = new System.Text.Json.Nodes.JsonArray(m3.Rows.Select(r => (System.Text.Json.Nodes.JsonNode)new System.Text.Json.Nodes.JsonObject(r.Select(kv => KeyValuePair.Create(kv.Key, (System.Text.Json.Nodes.JsonNode?)kv.Value)))).ToArray()) };
            ctx.Tool("define_table_rows", h1.ToJsonString(),
                a => FieldContext.Expect(m.DefinitionTables?.GetValueOrDefault("Hinge Definitions - Moment M3")?.Exists(r => r["Name"] == "CPM-H1") == true, "no hinge row: " + a.ToJsonString()), "tool define_table_rows, a hinge definition kept as the program's table rows");
            ctx.Refused("define_table_rows", """{"table":"Hinge Definitions - Moment M3","name":"CPM-H2","rows":[{"Nope":1}]}""", "no field", "tool define_table_rows says no to a field the table does not have");
            }
            ctx.Tool("definition_data", "{}", a => FieldContext.Expect(a["rebar_sizes"]!.AsArray().Count > 0 && a["tables"]!.AsObject().Count > 0, "definition_data is empty: " + a.ToJsonString()), "tool definition_data reads the Define items");
        }
        finally { modeler.Rollback(CsiProMax.Model.ModelFile.FromJson(before), unsaved); ctx.PutBack?.Invoke(); }
    }

    /// <summary>Whether the model is the one in the JSON snapshot, the file it was read from aside: a save into that file
    /// since the snapshot gives it a new write time (OfflineEtabs.Rollback keeps it), and the model is still as it was
    /// (every-command test on 00-base 2026-12-06: "the model was not put back" after the Engine saved into its .EDB).</summary>
    private static bool SameBesidesFile(CsiProMax.Model.StructuralModel model, string snapshot)
    {
        var was = CsiProMax.Model.ModelFile.FromJson(snapshot);
        var opened = model.OpenedFrom;
        model.OpenedFrom = was.OpenedFrom;
        try { return CsiProMax.Model.ModelFile.ToJson(model) == snapshot; }
        finally { model.OpenedFrom = opened; }
    }

    private static void Editing(FieldContext ctx, OfflineEtabs modeler)
    {
        ctx.Snapshotting?.Invoke();
        var before = CsiProMax.Model.ModelFile.ToJson(modeler.Model);
        var unsaved = modeler.Unsaved;
        try
        {
            var m = modeler.Model;
            var stories = m.Stories.Select(s => s.Name).ToList();
            var top = stories[^1];
            var beam = m.LineAssigns.FirstOrDefault(x => x.Story == top && m.Line(x.Label)?.Kind == CsiProMax.Model.LineKind.Beam);
            var column = m.LineAssigns.FirstOrDefault(x => m.Line(x.Label)?.Kind == CsiProMax.Model.LineKind.Column);
            var section = column?.Section ?? m.FrameSections[0].Name;
            var (minX, maxX) = (m.Points.Min(p => p.X), m.Points.Max(p => p.X));
            var (minY, maxY) = (m.Points.Min(p => p.Y), m.Points.Max(p => p.Y));
            var far = maxY - minY + 50;
            ctx.Tool("add_braces", $$"""{"braces":[[{{minX}},{{minY}},{{maxX}},{{minY}}]],"stories":[{{Q(top)}}],"section":{{Q(section)}}}""",
                a => FieldContext.Expect(a["braces"]!.AsArray().Count == 1 && m.Line(a["braces"]![0]!.GetValue<string>().Split('@')[0])?.Kind == CsiProMax.Model.LineKind.Brace, "no brace: " + a.ToJsonString()),
                "tool add_braces, Draw > Draw Braces");
            ctx.Refused("add_braces", $$"""{"braces":[[1,1,1,1]],"stories":[{{Q(top)}}],"section":{{Q(section)}}}""", "apart in plan", "tool add_braces says no to a brace with both ends at one place");
            ctx.Tool("add_joints", $$"""{"points":[[{{minX - 5}},{{minY - 5}}]],"stories":[{{Q(top)}}]}""",
                a => FieldContext.Expect(m.PointAssigns.Exists(p => p.Story == top && p.Point == a["joints"]![0]!.GetValue<string>().Split('@')[0]), "no joint: " + a.ToJsonString()),
                "tool add_joints, Draw > Draw Joints");
            if (beam is null) { ctx.Step("Edit > Replicate, Move and Divide Frames on a beam", () => throw new Exception("the Modeler's model has no beam on " + top)); return; }
            var name = Q(beam.Label + "@" + top);
            var loads = m.LineLoads.Count(l => l.Object == beam.Label && l.Story == top);
            List<string> copies = [];
            ctx.Tool("replicate_objects", $$"""{"objects":[{{name}}],"mode":"linear","dy":{{far}},"number":2}""", a =>
            {
                var made = a["made"]!.AsArray().Select(x => x!.GetValue<string>().Split('@')[0]).ToList();
                FieldContext.Expect(made.Count == 2, "two copies were expected: " + a.ToJsonString());
                copies = made;
                foreach (var c in made)
                {
                    FieldContext.Expect(m.LineAssigns.Single(x => x.Label == c && x.Story == top).Section == beam.Section, $"{c} lost the section");
                    FieldContext.Expect(m.LineLoads.Count(l => l.Object == c && l.Story == top) == loads, $"{c} lost its loads");
                }
            }, "tool replicate_objects, Edit > Replicate linear, with the section and loads");
            ctx.Refused("replicate_objects", $$"""{"objects":[{{name}}],"mode":"story","stories":[{{Q(top)}}]}""", "already on", "tool replicate_objects says no to a copy onto the object itself");
            ctx.Tool("move_objects", $$"""{"objects":[{{name}}],"dx":0,"dy":{{-far}}}""", a =>
            {
                var moved = a["moved"]![0]!.GetValue<string>().Split('@')[0];
                FieldContext.Expect(m.LineOn(beam.Label, top) is null, "the beam is still where it was");
                FieldContext.Expect(m.LineLoads.Count(l => l.Object == moved && l.Story == top) == loads, "its loads did not go with it");
                name = Q(moved + "@" + top);
            }, "tool move_objects, Edit > Move, with the section and loads");
            // Edit > Edit Frames > Convert Beams to Slab Areas, on the second copy, where the model's beam is one it converts.
            if (copies.Count == 2 && BeamSlabs.Converts(m, beam.Section))
                ctx.Tool("beams_to_slabs", $$"""{"objects":[{{Q(copies[1] + "@" + top)}}]}""", a => FieldContext.Expect(a["floors"]!.AsArray().Count == 1 && m.AreaAssigns.Exists(x => x.Label + "@" + x.Story == a["floors"]![0]!.GetValue<string>()),
                    "one floor was expected: " + a.ToJsonString()), "tool beams_to_slabs, Edit > Edit Frames > Convert Beams to Slab Areas");
            else if (column is not null) ctx.Refused("beams_to_slabs", $$"""{"objects":[{{Q(column.Label + "@" + column.Story)}}]}""", "None of the selected objects", "tool beams_to_slabs says no to a column");
            var lineLoads = m.LineLoads.Where(l => l.Story == top && Q(l.Object + "@" + top) == name).ToList();
            m.LineLoads.RemoveAll(l => lineLoads.Contains(l) && !string.Equals(CsiProMax.E2k.E2kText.Unquote(CsiProMax.E2k.E2kText.Value(l.Tokens, "TYPE") ?? ""), "UNIFF", StringComparison.OrdinalIgnoreCase));
            var parts = new List<string>();
            ctx.Tool("divide_frames", $$"""{"objects":[{{name}}],"parts":3}""",
                a => { parts = a["parts"]!.AsArray().Select(p => p!.GetValue<string>()).ToList(); FieldContext.Expect(a["parts"]!.AsArray().Count == 3 && a["parts"]!.AsArray().All(p => m.LineAssigns.Exists(x => x.Label + "@" + x.Story == p!.GetValue<string>() && x.Section == beam.Section)), "three beams with the section were expected: " + a.ToJsonString()); },
                "tool divide_frames, Edit > Divide Frames into 3");
            {
                var first = modeler.Model.LineAssigns.Where(x => x.Story == top && modeler.Model.Line(x.Label)?.Kind == CsiProMax.Model.LineKind.Beam).Select(x => (x, l: modeler.Model.Line(x.Label)!)).FirstOrDefault();
                if (first.l is not null)
                {
                    var pi = modeler.Model.Point(first.l.PointI)!;
                    ctx.Tool("reshape_object", $$"""{"object":{{Q(first.x.Label + "@" + top)}},"from":[{{pi.X.ToString(System.Globalization.CultureInfo.InvariantCulture)}},{{pi.Y.ToString(System.Globalization.CultureInfo.InvariantCulture)}}],"to":[{{(pi.X + 0.25).ToString(System.Globalization.CultureInfo.InvariantCulture)}},{{pi.Y.ToString(System.Globalization.CultureInfo.InvariantCulture)}}]}""",
                        a => FieldContext.Expect(m.LineAssigns.Exists(x => x.Label + "@" + x.Story == a["reshaped"]!.GetValue<string>() && x.Section == first.x.Section), "the reshaped beam lost its section: " + a.ToJsonString()),
                        "tool reshape_object, Draw > Reshape Object moves a beam's end");
                }
            }
            // ETABS divides a column (DIV1 of its own saves, 2027-01-01): done below on the radial copy, as the steps after this use the column itself.
            var divides = modeler.Model.Target is "" or CsiProMax.Model.ProgramOptions.Etabs;
            string? copied = null;
            if (column is not null && !divides) ctx.Refused("divide_frames", $$"""{"objects":[{{Q(column.Label + "@" + column.Story)}}],"parts":2}""", "divides beams", "tool divide_frames says no to a column");
            // The rest of the Edit menu (ETABS 23.2 pictures): radial and mirror Replicate, Join, Reverse, Merge Joints, Align,
            // the Edit Shells reshapes and Auto Relabel All.
            static string N(double v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (parts.Count == 3)
            {
                ctx.Tool("join_frames", $$"""{"objects":[{{Q(parts[0])}},{{Q(parts[1])}}]}""",
                    a => FieldContext.Expect(a["frames"]!.AsArray().Count == 1 && m.LineAssigns.Exists(x => x.Label + "@" + x.Story == a["frames"]![0]!.GetValue<string>() && x.Section == beam.Section), "one beam with the section was expected: " + a.ToJsonString()),
                    "tool join_frames, Edit > Edit Frames > Join Frames joins two parts back");
                var lastPart = parts[2]; var lp = m.Line(lastPart.Split('@')[0]);
                var (wasI, wasJ) = (lp?.PointI, lp?.PointJ);
                ctx.Tool("reverse_frames", $$"""{"objects":[{{Q(lastPart)}}]}""",
                    a => { var r = m.Line(a["reversed"]![0]!.GetValue<string>().Split('@')[0])!; FieldContext.Expect(r.PointI == wasJ && r.PointJ == wasI, "the ends did not change round: " + a.ToJsonString()); },
                    "tool reverse_frames, Edit > Edit Frames > Reverse Frame Connectivity");
                var rp = m.Line(lastPart.Split('@')[0]) is { } rl ? m.Point(rl.PointI) : null;
                if (rp is not null)
                    ctx.Tool("align_joints", $$"""{"mode":"x","joints":[[{{N(rp.X)}},{{N(rp.Y)}},{{Q(top)}}]],"value":{{N(rp.X + 0.5)}}}""",
                        a => FieldContext.Expect(a["aligned"]!.GetValue<int>() == 1, "one joint should have moved: " + a.ToJsonString()),
                        "tool align_joints, Edit > Align Joints to X-Ordinate moves the joint and its beam's end");
            }
            if (column is not null)
                ctx.Tool("replicate_objects", $$"""{"objects":[{{Q(column.Label + "@" + column.Story)}}],"mode":"radial","cx":{{N(minX - 20)}},"cy":{{N(minY - 20)}},"angle":180,"number":1}""",
                    a => { FieldContext.Expect(a["made"]!.AsArray().Count == 1, "one radial copy was expected: " + a.ToJsonString()); copied = a["made"]![0]!.GetValue<string>(); },
                    "tool replicate_objects, Edit > Replicate radial");
            if (divides && copied is not null)
                ctx.Tool("divide_frames", $$"""{"objects":[{{Q(copied)}}],"parts":2}""",
                    a => FieldContext.Expect(a["parts"]!.AsArray().Count == 2 && a["parts"]!.AsArray().All(p => m.LineAssigns.Exists(x => x.Label + "@" + x.Story == p!.GetValue<string>() && x.Section == column!.Section)), "a column in two with its section was expected: " + a.ToJsonString()),
                    "tool divide_frames, a column in two");
            if (column is not null)
                ctx.Tool("replicate_objects", $$"""{"objects":[{{Q(column.Label + "@" + column.Story)}}],"mode":"mirror","x1":{{N(minX - 30)}},"y1":0,"x2":{{N(minX - 30)}},"y2":1,"skip":["Frames:Hinges"]}""",
                    a => FieldContext.Expect(a["made"]!.AsArray().Count == 1, "one mirrored copy was expected: " + a.ToJsonString()),
                    "tool replicate_objects, Edit > Replicate mirror, with Replicate Assigns options");
            {
                // Two joints of their own on a story, drawn as ETABS draws them (Draw > Draw Joints), merged as in tonight's E2
                // (CPM-P2 into CPM-P1 at Story2). Two bare plan points with no joint on a story are no part of an ETABS model:
                // merged, the .EDB had nothing to take, and the every-command rerun on 00-base read it as a silent drop
                // (point 28 at 12040, 12040; 2026-12-15).
                ctx.Tool("add_joints", $$"""{"points":[[{{N(maxX + 40)}},{{N(maxY + 40)}}],[{{N(maxX + 40.001)}},{{N(maxY + 40)}}]],"stories":[{{Q(top)}}]}""",
                    a => FieldContext.Expect(a["joints"]!.AsArray().Count == 2, "two joints were expected: " + a.ToJsonString()),
                    "tool add_joints, two joints for Merge Joints");
                var p1 = m.PointAt(maxX + 40, maxY + 40); var p2 = m.PointAt(maxX + 40.001, maxY + 40);
                ctx.Tool("merge_joints", $$"""{"joints":[{{Q(p1.Name)}},{{Q(p2.Name)}}],"tolerance":0.01}""",
                    a => FieldContext.Expect(a["merged"]!.GetValue<int>() == 1 && m.Point(p2.Name) is null, "the two joints were not merged: " + a.ToJsonString()),
                    "tool merge_joints, Edit > Merge Joints");
            }
            var floor = m.AreaAssigns.FirstOrDefault(x => m.Area(x.Label) is { Kind: not CsiProMax.Model.AreaKind.Wall } fa && fa.StoriesBelow.All(b => b == 0));
            if (floor is not null)
            {
                var pts = m.Area(floor.Label)!.PointNames.Select(n => m.Point(n)!).ToList();
                var (x0, x1, y0, y1) = (pts.Min(p => p.X), pts.Max(p => p.X), pts.Min(p => p.Y), pts.Max(p => p.Y)); var xm = (x0 + x1) / 2;
                ctx.Tool("replace_floors", $$"""{"objects":[{{Q(floor.Label + "@" + floor.Story)}}],"outlines":[[[{{N(x0)}},{{N(y0)}}],[{{N(xm)}},{{N(y0)}}],[{{N(xm)}},{{N(y1)}}],[{{N(x0)}},{{N(y1)}}]],[[{{N(xm)}},{{N(y0)}}],[{{N(x1)}},{{N(y0)}}],[{{N(x1)}},{{N(y1)}}],[{{N(xm)}},{{N(y1)}}]]]}""",
                    a => FieldContext.Expect(a["floors"]!.AsArray().Count == 2 && a["floors"]!.AsArray().All(f => m.AreaAssigns.Exists(x => x.Label + "@" + x.Story == f!.GetValue<string>() && x.Section == floor.Section)), "two floors with the section were expected: " + a.ToJsonString()),
                    "tool replace_floors, Edit > Edit Shells > Divide Shells into 2 by 1");
            }
            {
                var slabSec = m.ShellSections.FirstOrDefault(x => !x.IsWall && !x.IsDeck)?.Name;
                var low = stories.Count > 2 ? stories[^2] : top;
                ctx.Tool("add_template", $$"""{"kind":"2d_frame","type":"eccentric","top_story":{{Q(top)}},"bottom_story":{{Q(low)}},"bays":2,"bay_width":6,"gap_width":1,"columns":{{Q(section)}},"beams":{{Q(section)}},"braces":{{Q(section)}},"restraints":"pinned","x":{{N(maxX + 60)}},"y":{{N(maxY + 60)}},"angle":30}""",
                    a => FieldContext.Expect(a["frames"]!.AsArray().Count == (low == top ? 1 : 2) * 9, "a 2-bay braced frame on each story was expected: " + a.ToJsonString()),
                    "tool add_template, Edit > Add to Model from Template > 2D Frame");
                ctx.Tool("add_template", $$"""{"kind":"2d_truss","type":"pratt","story":{{Q(top)}},"divisions":4,"length":2,"height":1.5,"chords":{{Q(section)}},"diagonals":{{Q(section)}},"verticals":{{Q(section)}},"x":{{N(maxX + 80)}},"y":{{N(maxY + 80)}},"angle":0}""",
                    a => FieldContext.Expect(a["frames"]!.AsArray().Count == 4 * 3 + 5, "a 4-panel truss was expected: " + a.ToJsonString()),
                    "tool add_template, Edit > Add to Model from Template > 2D Truss");
                ctx.Refused("add_template", $$"""{"kind":"2d_wall","top_story":{{Q(top)}},"bottom_story":{{Q(top)}},"bays":1,"bay_width":3,"section":"No such wall"}""", "no wall section", "tool add_template says no to a wall section the model does not have");
                // Over the model's own grid lines, with an edge round them, so a real model with one grid line each way
                // (Ahmed's run copy has none but the test's CPM-X and CPM-Y) still gets floors.
                if (slabSec is not null)
                    ctx.Tool("add_template", $$$"""{"kind":"flat_slab","top_story":{{{Q(top)}}},"bottom_story":{{{Q(top)}}},"use":{"column":{{{Q(section)}}},"slab":{{{Q(slabSec)}}}},"quick":{"drop_panels":false,"restraints":"none","left_edge":2,"right_edge":2,"top_edge":2,"bottom_edge":2}}""",
                        a => FieldContext.Expect(a["floors"]!.GetValue<int>() > 0, "no floor was added: " + a.ToJsonString()),
                        "tool add_template, Edit > Add to Model from Template > 3D Flat Slab with the model's own sections");
            }
            // Draw > Draw Wall Openings and Edit > Edit Shells > Divide Walls for Openings: a wall of its own, away from
            // the rest, an opening in it, and the wall meshed round it (8 pieces, each with the wall's section).
            var wallSec = m.ShellSections.FirstOrDefault(x => x.IsWall)?.Name;
            if (wallSec is not null && stories.Count > 1)
            {
                var ti = m.StoryIndex(top); var sh = m.Elevation(ti) - m.Elevation(ti - 1);
                double wx = maxX + 100, wy = maxY + 100;
                var wallName = "";
                ctx.Tool("add_walls", $$"""{"lines":[[{{N(wx)}},{{N(wy)}},{{N(wx + 6)}},{{N(wy)}}]],"stories":[{{Q(top)}}],"section":{{Q(wallSec)}}}""",
                    a => { wallName = a["names"]![0]!.GetValue<string>(); }, "tool add_walls, a wall for the openings");
                if (wallName.Length > 0)
                {
                    ctx.Tool("add_wall_openings", $$"""{"openings":[{"wall":{{Q(wallName)}},"from":2,"sill":{{N(sh * 0.3)}},"width":1.5,"height":{{N(sh * 0.4)}}}]}""",
                        a => FieldContext.Expect(a["openings"]!.AsArray().Count == 1 && m.AreaAssigns.Exists(x => x.Label + "@" + x.Story == a["openings"]![0]!.GetValue<string>() && CsiProMax.Model.SlabDefs.IsOpening(x)), "one opening in the wall was expected: " + a.ToJsonString()),
                        "tool add_wall_openings, Draw > Draw Wall Openings");
                    ctx.Tool("divide_walls_for_openings", $$"""{"objects":[{{Q(wallName)}}]}""",
                        a => FieldContext.Expect(a["pieces"]!.AsArray().Count == 8 && a["pieces"]!.AsArray().All(p => m.AreaAssigns.Exists(x => x.Label + "@" + x.Story == p!.GetValue<string>() && x.Section == wallSec)), "8 wall pieces with the wall's section were expected: " + a.ToJsonString()),
                        "tool divide_walls_for_openings, Edit > Edit Shells > Divide Walls for Openings");
                }
            }
            ctx.Tool("relabel_objects", "{}", a => FieldContext.Expect(a["relabelled"] is not null, "no count: " + a.ToJsonString()), "tool relabel_objects, Edit > Auto Relabel All");
            // Drawing by points at story levels, as on a work plane in the 3-D view: a brace from the base to the top as
            // one object (R40), and an area up one story on a sloping plane, a wall as ETABS keeps it (R41).
            {
                // At 45 degrees, so a brace and a ramp by Options > Tolerances in any length unit.
                double x = minX - 60, y = minY - 60, z0 = m.Elevation(0), z1 = m.Elevation(1), zt = m.Elevation(stories.Count - 1), h = z1 - z0;
                var shell = floor?.Section ?? m.ShellSections[0].Name;
                ctx.Tool("add_frames_by_points", $$"""{"frames":[[{{N(x)}},{{N(y)}},{{N(z0)}},{{N(x + zt - z0)}},{{N(y)}},{{N(zt)}}]],"section":{{Q(section)}}}""",
                    a => { var f = a["frames"]![0]!.GetValue<string>().Split('@'); FieldContext.Expect(m.Line(f[0]) is { Kind: CsiProMax.Model.LineKind.Brace } l && l.StoriesBelowI == stories.Count - 1 && f[1] == top, "one brace from the base to the top was expected: " + a.ToJsonString()); },
                    "tool add_frames_by_points, a brace from the base to the top story as one object");
                // An end between two levels is drawn in an ETABS model, hanging under the level above it (F12 of refused-5, 2027-01-01).
                if (m.Target is not ("" or "etabs")) ctx.Refused("add_frames_by_points", $$"""{"frames":[[{{N(x)}},{{N(y)}},{{N(z0 + 0.37)}},{{N(x + zt - z0)}},{{N(y)}},{{N(zt)}}]],"section":{{Q(section)}}}""", "not a story level", "tool add_frames_by_points says no to an end between story levels");
                else ctx.Tool("add_frames_by_points", $$"""{"frames":[[{{N(x)}},{{N(y)}},{{N(z0 + 0.37)}},{{N(x + zt - z0)}},{{N(y)}},{{N(zt)}}]],"section":{{Q(section)}}}""",
                    a => { var f = a["frames"]![0]!.GetValue<string>().Split('@'); FieldContext.Expect(m.Line(f[0]) is { } l && m.Point(l.PointI)?.Below > 0, "a frame whose lower end hangs under the level above it was expected: " + a.ToJsonString()); },
                    "tool add_frames_by_points, a brace from between two levels to the top story");
                ctx.Tool("add_areas_by_points", $$"""{"areas":[[[{{N(x)}},{{N(y)}},{{N(z0)}}],[{{N(x + h)}},{{N(y)}},{{N(z0)}}],[{{N(x + h)}},{{N(y + h)}},{{N(z1)}}],[{{N(x)}},{{N(y + h)}},{{N(z1)}}]]],"section":{{Q(shell)}}}""",
                    a => { var r = a["areas"]![0]!.GetValue<string>().Split('@'); FieldContext.Expect(m.Area(r[0]) is { Kind: CsiProMax.Model.AreaKind.Wall } && r[0].StartsWith('W') && r[1] == stories[1], "a sloping wall up to the first story was expected (the program has no ramp object, R41): " + a.ToJsonString()); },
                    "tool add_areas_by_points, an area on a sloped plane (a wall, as the program keeps it)");
                ctx.Refused("add_areas_by_points", $$"""{"areas":[[[{{N(x)}},{{N(y)}},{{N(z0)}}],[{{N(x + h)}},{{N(y)}},{{N(z0)}}],[{{N(x + h)}},{{N(y + h)}},{{N(z1)}}],[{{N(x)}},{{N(y + h)}},{{N(z0)}}]]],"section":{{Q(shell)}}}""", "not flat", "tool add_areas_by_points says no to corners not in one plane");
            }
        }
        finally
        {
            modeler.Rollback(CsiProMax.Model.ModelFile.FromJson(before), unsaved);
            ctx.PutBack?.Invoke();
            ctx.Step("the Modeler's model is as it was after the Draw and Edit checks", () => FieldContext.Expect(SameBesidesFile(modeler.Model, before), "the model was not put back"));
        }
    }

    /// <summary>The model's tables to Excel and back, the way SAP2000 does it: the workbook the Modeler writes reads back
    /// into the very same model, and SAP2000's own tables go to Excel too.</summary>
    /// <summary>Every seismic and wind code the Modeler lists, set on a pattern with its defaults: the forces must
    /// come out and add up. Ahmed: wind and seismic "should cover all options as csi programs gives them".</summary>
    private static void Lateral(FieldContext ctx, OfflineEtabs modeler)
    {
        ctx.Tool("lateral_codes", """{"kind":"seismic"}""", a => FieldContext.Expect(a["codes"]!.AsArray().Count >= (modeler.Model.Target == "etabs" ? 31 : modeler.Model.Target == "sap2000" ? 16 : 25), "the seismic codes are missing: " + a["codes"]!.AsArray().Count));
        ctx.Tool("lateral_codes", """{"kind":"wind","code":"ASCE 7-16"}""", a => FieldContext.Expect(a["inputs"]!.AsArray().Count > 5, "ASCE 7-16 wind has no inputs: " + a.ToJsonString()), "tool lateral_codes gives one code's inputs");
        foreach (var code in CsiProMax.Lateral.LateralCodes.All.Where(c => CsiProMax.Lateral.LateralCodes.Of(c.Kind, modeler.Model.Target).Contains(c)))
        {
            var name = code.Kind == CsiProMax.Lateral.LateralCodes.Wind ? "CPM-WIND" : "CPM-EQ";
            // ASCE 7-22 has no Fa and Fv tables: its SDS and SD1 are given (the USGS geodatabase's in a real model).
            var values = code.Name == "ASCE 7-22" && code.Kind == CsiProMax.Lateral.LateralCodes.Seismic ? ""","values":{"SDS":"1.0","SD1":"0.6"}""" : "";
            ctx.Tool("set_lateral_load", $$"""{"name":"{{name}}","kind":"{{code.Kind.ToLowerInvariant()}}","code":{{Q(code.Name)}}{{values}}}""", a =>
            {
                FieldContext.Expect(a["error"] is null, $"{code.Name} could not be computed: {a["error"]}");
                var forces = a["story_forces"]!.AsArray();
                FieldContext.Expect(code.Family is "user-loads" or CsiProMax.Lateral.LateralCodes.ProgramFamily || forces.Sum(f => Math.Abs(f!["fx"]!.GetValue<double>()) + Math.Abs(f["fy"]!.GetValue<double>())) > 0, $"{code.Name} gave no story forces: " + a.ToJsonString());
                var shear = modeler.Model.PointLoads.Where(l => l.Pattern == name).Sum(l => CsiProMax.E2k.E2kText.TryNumber(CsiProMax.E2k.E2kText.Value(l.Tokens, "FX"), out var v) ? v : 0);
                var expected = forces.Sum(f => f!["fx"]!.GetValue<double>());
                FieldContext.Expect(Math.Abs(shear - expected) <= 1e-3 * Math.Max(1, Math.Abs(expected)), $"the joint loads add up to {shear}, the story forces to {expected}");
            }, $"tool set_lateral_load, {code.Kind.ToLowerInvariant()} {code.Name}");
        }
        foreach (var name in new[] { "CPM-EQ", "CPM-WIND" })
        {
            ctx.Tool("set_lateral_load", $$"""{"name":"{{name}}","code":"None"}""", _ => FieldContext.Expect(!modeler.Model.PointLoads.Any(l => l.Pattern == name), $"{name}'s forces are still there"), $"tool set_lateral_load takes the code load off {name}");
            ctx.Tool("delete_definition", $$"""{"kind":"load_pattern","name":"{{name}}"}""", null, $"tool delete_definition takes {name} out again");
        }
        ctx.Refused("set_lateral_load", """{"name":"CPM-EQ","code":"ASCE 7-99"}""", "codes", "tool set_lateral_load says no to a code that is not there");
    }

    /// <summary>The load cases the scratch programs must find in the files the Modeler wrote (CsiFieldSteps checks them).</summary>
    public static readonly string[] Cases = ["CPM-RSX", "CPM-THX", "CPM-NLS", "CPM-BUCK"];

    /// <summary>Functions, a case of each kind, the mass source, P-Delta and temperature: they stay in the model the
    /// programs open, so their scratch parts show whether each program reads them.</summary>
    private static void Analysis(FieldContext ctx, OfflineEtabs modeler)
    {
        // SAFE has no functions and no response spectrum, time history or buckling case (ToolPrograms.SafeCaseTypes): on a
        // SAFE model only its own cases are made (Ahmed 2026-12-17: hide what SAFE has not; the SAFE every-command test).
        var safe = IsSafe(modeler);
        if (!safe)
        {
        ctx.Tool("define_function", """{"name":"CPM-RS","kind":"spectrum","from":"code","code":"ASCE 7-16","values":{"Ss":"1.0","S1":"0.4","SiteClass":"D"}}""", a => FieldContext.Expect(Int(a["points"]) > 50, "the spectrum has few points: " + a.ToJsonString()), "tool define_function, the ASCE 7-16 spectrum");
        ctx.Tool("define_function", """{"name":"CPM-TH","kind":"history","from":"sine","period":0.5,"cycles":4,"amplitude":0.2}""", a => FieldContext.Expect(Int(a["points"]) == 65, "4 cycles of 16 steps: " + a.ToJsonString()), "tool define_function, a sine history");
        ctx.Refused("define_function", """{"name":"CPM-BAD","kind":"spectrum","points":[[1,1],[0.5,1]]}""", "must go up", "tool define_function says no to periods that go back");
        // ETABS's own function forms' tables, read back by ETABS's scratch part (EtabsFunctionRoundTrip.Check).
        EtabsFunctionRoundTrip.Define(ctx);
        }
        if (!modeler.Model.LoadCases.Exists(c => c.Name == "Modal"))
            ctx.Tool("define_load_case", """{"name":"Modal","type":"Modal - Eigen","max_modes":12}""", null, "tool define_load_case, the modal case");
        if (!safe) ctx.Tool("define_load_case", """{"name":"CPM-RSX","type":"Response Spectrum","modal_case":"Modal","modal_combo":"CQC","dir_combo":"SRSS","damping":0.05,"eccentricity":0.05,"loads":[{"accel":"U1","factor":9.80665,"function":"CPM-RS"}]}""", null, "tool define_load_case, a response spectrum case");
        if (!safe) ctx.Tool("define_load_case", """{"name":"CPM-THX","type":"Linear Modal History","modal_case":"Modal","steps":100,"step_size":0.02,"loads":[{"accel":"U1","factor":9.80665,"function":"CPM-TH"}]}""", null, "tool define_load_case, a linear modal history");
        ctx.Tool("define_load_case", """{"name":"CPM-NLS","type":"Nonlinear Static","geometric":"P-Delta","loads":[{"pattern":"Dead","factor":1.2},{"pattern":"Live","factor":0.5}]}""", null, "tool define_load_case, a nonlinear static case with P-Delta");
        if (!safe) ctx.Tool("define_load_case", """{"name":"CPM-BUCK","type":"Buckling","max_modes":3,"loads":[{"pattern":"Dead","factor":1}]}""", null, "tool define_load_case, a buckling case");
        if (safe) ctx.Refused("define_load_case", """{"name":"CPM-BAD","type":"Response Spectrum","loads":[{"accel":"U1","factor":1,"function":"CPM-TH"}]}""", "has no Response Spectrum load case", "tool define_load_case says SAFE has no response spectrum case");
        else ctx.Refused("define_load_case", """{"name":"CPM-BAD","type":"Response Spectrum","loads":[{"accel":"U1","factor":1,"function":"CPM-TH"}]}""", "spectrum function", "tool define_load_case says no to a history in a spectrum case");
        ctx.Tool("define_mass_source", """{"elements":true,"loads":[{"pattern":"Live","factor":0.25}]}""", _ => FieldContext.Expect(CsiProMax.Lateral.MassSource.Of(modeler.Model).Loads.Count == 1, "the mass source has no Live"), "tool define_mass_source, the elements and a quarter of the live load");
        ctx.Tool("define_pdelta", """{"method":"non-iterative"}""", _ => FieldContext.Expect(CsiProMax.Model.AnalysisDefs.PDelta(modeler.Model).Method == "non-iterative", "P-Delta was not set"), "tool define_pdelta, non-iterative from the mass");
        // Analyze > Set Load Cases to Run: the buckling case left out, then every case runs again.
        // On a SAFE model (no buckling case) the nonlinear static case is left out instead.
        var leftOut = safe ? "CPM-NLS" : "CPM-BUCK";
        ctx.Tool("set_load_cases_to_run", $$"""{"not_run":["{{leftOut}}"]}""", _ => FieldContext.Expect(!CsiProMax.Model.RunCases.Runs(modeler.Model, leftOut) && CsiProMax.Model.RunCases.NotRun(modeler.Model).Count == 1, $"{leftOut} is still set to run"), safe ? "tool set_load_cases_to_run leaves the nonlinear static case out" : "tool set_load_cases_to_run leaves the buckling case out");
        ctx.Tool("set_load_cases_to_run", """{"all":true}""", _ => FieldContext.Expect(CsiProMax.Model.RunCases.NotRun(modeler.Model).Count == 0, "a case is still set not to run"), "tool set_load_cases_to_run runs every case again");
        // Define > Load Cases' arrows: CPM-BUCK to the top and back to the end (the order ETABS 23.2's E6 save keeps).
        {
            var names = modeler.Model.LoadCases.Select(c => c.Name).ToList();
            var top = new List<string> { "CPM-BUCK" }; top.AddRange(names.Where(n => n != "CPM-BUCK"));
            ctx.Tool("order_load_cases", System.Text.Json.JsonSerializer.Serialize(new { order = top }), _ => FieldContext.Expect(modeler.Model.LoadCases[0].Name == "CPM-BUCK", "CPM-BUCK is not first"), "tool order_load_cases moves the buckling case to the top");
            ctx.Tool("order_load_cases", System.Text.Json.JsonSerializer.Serialize(new { order = names }), _ => FieldContext.Expect(modeler.Model.LoadCases.Select(c => c.Name).SequenceEqual(names), "the cases are not back in order"), "tool order_load_cases puts the cases back");
        }
        var beam = modeler.Model.LineAssigns.FirstOrDefault(x => modeler.Model.Line(x.Label)?.Kind == CsiProMax.Model.LineKind.Beam);
        if (beam is not null)
        {
            if (!modeler.Model.LoadPatterns.Exists(p => p.Name == "CPM-TEMP")) modeler.AddLoadPattern("CPM-TEMP", "Temperature", 0);
            var obj = Q(beam.Label + "@" + beam.Story);
            ctx.Tool("assign_object_loads", """{"kind":"frame_temperature","pattern":"CPM-TEMP","objects":[""" + obj + """],"values":{"temperature":20}}""", null, "tool assign_object_loads, a temperature on a beam");
            ctx.Tool("assign_object_loads", """{"kind":"frame_point","pattern":"Live","objects":[""" + obj + """],"values":{"value":10,"distance":0.5}}""", null, "tool assign_object_loads, a point load mid-span");
            // Assign > Paste Assigns > Frame: the beam's point loads go on another beam, word for word.
            var other = modeler.Model.LineAssigns.FirstOrDefault(x => x != beam && modeler.Model.Line(x.Label)?.Kind == CsiProMax.Model.LineKind.Beam);
            if (other is not null)
                ctx.Tool("paste_object_loads", """{"from":""" + obj + ""","objects":[""" + Q(other.Label + "@" + other.Story) + """],"types":["POINTF","POINTM"]}""",
                    _ => FieldContext.Expect(modeler.Model.LineLoads.Exists(x => x.Object == other.Label && x.Story == other.Story && (CsiProMax.E2k.E2kText.Value(x.Tokens, "TYPE") ?? "").Contains("POINTF")), "the point load was not pasted"),
                    "tool paste_object_loads, a beam's point load pasted on another beam");
        }
        // Assign > Shell Loads > Uniform Load Sets: None takes a slab's load set off (a slab that has one, when the model
        // has one: on a real model the first slab may have none, and None would change nothing).
        var slab = modeler.Model.AreaLoads.FirstOrDefault(l => l.Tokens.Contains("\"UNIFLOADSET\"")) is { } withSet
            ? modeler.Model.AreaOn(withSet.Object, withSet.Story) ?? modeler.Model.AreaAssigns.FirstOrDefault()
            : modeler.Model.AreaAssigns.FirstOrDefault();
        if (slab is not null)
        {
            // A model with no load set on any slab (a new model, a small one) first gets one (Define > Shell Uniform Load
            // Sets) on that slab, so None takes off a set that is there and the step changes the model.
            if (!modeler.Model.AreaLoads.Exists(l => l.Tokens.Contains("\"UNIFLOADSET\"")) && !IsSafe(modeler))
            {
                // Steps of their own, so a refusal is a failed step and the rest of the run goes on.
                var deadPattern = modeler.Model.LoadPatterns.FirstOrDefault(x => x.Name == "Dead")?.Name ?? modeler.Model.LoadPatterns.FirstOrDefault(x => x.Type.Equals("Dead", StringComparison.OrdinalIgnoreCase))?.Name ?? "Dead";
                ctx.Tool("define_table_rows", """{"table":"Shell Uniform Load Sets","name":"CPM-LSET","rows":[{"LoadPattern":""" + Q(deadPattern) + ""","LoadValue":"1"}]}""", null, "tool define_table_rows, a shell load set");
                ctx.Tool("assign_shell_load_set", """{"set":"CPM-LSET","objects":[""" + Q(slab.Label + "@" + slab.Story) + """]}""", null, "tool assign_shell_load_set, the set on a slab");
            }
            ctx.Tool("assign_shell_load_set", """{"set":"","objects":[""" + Q(slab.Label + "@" + slab.Story) + """]}""", null, "tool assign_shell_load_set, None on a slab");
        }
        ctx.Tool("analysis_definitions", "{}", a =>
        {
            var cases = a["load_cases"]!.AsArray().Select(c => c!["name"]!.GetValue<string>()).ToHashSet();
            FieldContext.Expect((IsSafe(modeler) ? ["CPM-NLS"] : Cases).All(cases.Contains), "the cases are not all listed: " + string.Join(", ", cases));
            FieldContext.Expect(IsSafe(modeler) || a["functions"]!.AsArray().Any(f => f!["name"]!.GetValue<string>() == "CPM-RS"), "CPM-RS is not listed");
        });
        ModelText(ctx, modeler);
        Properties(ctx, modeler);
        Structure(ctx, modeler);
        Extras(ctx, modeler);
        Robustness(ctx);
    }

    /// <summary>The standalone never crashes or corrupts the model (Ahmed 2026-11-25): every Modeler tool with bent input,
    /// on a model of its own (the test's model is left alone), then tools at random one after the other.</summary>
    private static void Robustness(FieldContext ctx)
    {
        static OfflineEtabs Fresh() => new(CsiProMax.Model.Templates.ConcreteFrame("Robustness", [6, 5], [4], 2, 3.2));
        static string Say(List<ModelFuzz.Finding> f) => $"{f.Count} finding(s): " + string.Join(" | ", f.Take(5).Select(x => $"{x.Tool} {(x.Args.Length > 160 ? x.Args[..160] + "..." : x.Args)} -> {x.What}"));
        var seed = Environment.TickCount;
        ctx.Step("the Modeler takes bent input to every tool (20 calls each) without crashing or a half-done edit", () =>
        {
            var found = ModelFuzz.Run(Fresh, HandModel.Tools.Values, 20, seed, TimeSpan.FromMinutes(3));
            FieldContext.Expect(found.Count == 0, $"seed {seed}: " + Say(found));
            return $"{HandModel.Tools.Values.Count(ModelFuzz.Fuzzed)} tools, seed {seed}";
        });
        ctx.Step("the Modeler takes 600 tool calls at random in a row and its model still saves and writes", () =>
        {
            var found = ModelFuzz.RunMixed(Fresh, HandModel.Tools.Values, 600, seed, TimeSpan.FromMinutes(3));
            FieldContext.Expect(found.Count == 0, $"seed {seed}: " + Say(found));
            return $"seed {seed}";
        });
    }

    /// <summary>SAP2000's joint constraints and moving loads and SAFE's own strips, named CPM- for the program checks:
    /// they stay in the model, so SAP2000's scratch part sees whether it knows their tables and fields.</summary>
    private static void Extras(FieldContext ctx, OfflineEtabs modeler)
    {
        var m = modeler.Model;
        var beams = m.LineAssigns.Where(x => m.Line(x.Label)?.Kind == CsiProMax.Model.LineKind.Beam).ToList();
        var top = beams.Where(b => b.Story == beams[^1].Story).Select(b => b.Label + "@" + b.Story).Take(2).ToList();
        var joints = beams.Count == 0 ? [] : new[] { m.Line(beams[0].Label)!.PointI, m.Line(beams[0].Label)!.PointJ }.Select(p => p + "@" + beams[0].Story).ToList();
        // SAP2000's own joint constraints and moving loads, with the model made for SAP2000 (an ETABS model takes none).
        ForProgram(ctx, CsiProMax.Model.ProgramOptions.Sap2000, () =>
        {
            ctx.Tool("define_constraint", """{"name":"CPM-BODY","type":"Body","dofs":["UX","UY","RZ"]}""", null, "tool define_constraint, a body constraint");
            ctx.Tool("define_constraint", """{"name":"CPM-WELD","type":"Weld","tolerance":0.01}""", null, "tool define_constraint, a weld");
            ctx.Refused("define_constraint", """{"name":"CPM-BAD","type":"Weld"}""", "tolerance", "tool define_constraint says no to a weld with no tolerance");
            ctx.Refused("define_constraint", """{"name":"CPM-BAD","type":"Glue"}""", "constraint type", "tool define_constraint says no to a type SAP2000 does not have");
            if (joints.Count == 2) ctx.Tool("assign_joint_constraint", """{"objects":""" + List(joints) + ""","constraint":"CPM-BODY"}""", a => FieldContext.Expect(Int(a["assigned"]) == 2, "2 joints: " + a.ToJsonString()), "tool assign_joint_constraint, a beam's two ends");
            ctx.Refused("assign_joint_constraint", """{"objects":["NOPE@NOPE"],"constraint":"CPM-BODY"}""", "no point", "tool assign_joint_constraint says no to a joint that is not there");
            if (top.Count > 0) ctx.Tool("define_lane", """{"name":"CPM-LANE","frames":""" + List(top) + ""","offset":0,"width":3}""", null, "tool define_lane, along beams");
            ctx.Tool("define_vehicle", """{"name":"CPM-HL93","standard":"HL-93K"}""", null, "tool define_vehicle, a standard truck");
            ctx.Tool("define_vehicle", """{"name":"CPM-TRUCK","axles":[{"load":35},{"load":145,"spacing":4.3},{"load":145,"spacing":4.3}]}""", null, "tool define_vehicle, a general truck by its axles");
            ctx.Refused("define_vehicle", """{"name":"CPM-BAD"}""", "axles", "tool define_vehicle says no to a general vehicle with no load");
            ctx.Tool("define_vehicle_class", """{"name":"CPM-CLASS","vehicles":[{"vehicle":"CPM-HL93"},{"vehicle":"CPM-TRUCK","scale":1.25}]}""", null, "tool define_vehicle_class");
            if (top.Count > 0)
            {
                ctx.Tool("define_moving_case", """{"name":"CPM-MOVE","assignments":[{"class":"CPM-CLASS","lanes":["CPM-LANE"]}]}""", null, "tool define_moving_case");
                ctx.Refused("define_vehicle_class", """{"name":"CPM-CLASS","delete":true}""", "CPM-MOVE", "tool define_vehicle_class says no to deleting a class a case uses");
            }
            // Analyze > Modify Undeformed Geometry there and back (2026-12-30): one joint 2 mm along X by a target displacement, then the original again.
            // The displacement is given here, as no analysis runs without a program; the model is put back as it was either way.
            var shapeBefore = CsiProMax.Model.ModelFile.ToJson(modeler.Model);
            var joint = CsiProMax.ProgramFiles.SdbSave.Tables(modeler.Model).GetValueOrDefault("JOINT COORDINATES")?[^1].GetValueOrDefault("Joint");
            var moveCase = CsiProMax.Model.RunCases.List(modeler.Model).Select(c => c.Name).FirstOrDefault();
            if (joint is { } moved && moveCase is not null)
            {
                ctx.Tool("modify_undeformed_geometry", $$"""{"how":"target","case":{{Q(moveCase)}},"displacements":[[{{Q(moved)}},0.002,0,0]]}""",
                    a => FieldContext.Expect(Int(a["joints_moved"]) == 1, "1 joint: " + a.ToJsonString()), "tool modify_undeformed_geometry, towards a target");
                ctx.Tool("modify_undeformed_geometry", """{"how":"reinstate"}""", a => FieldContext.Expect(Int(a["joints_moved"]) == 1, "1 joint back: " + a.ToJsonString()), "tool modify_undeformed_geometry, the original geometry back");
                modeler.EditWhole(_ => (CsiProMax.Model.ModelFile.FromJson(shapeBefore), true));
            }
            ctx.Refused("modify_undeformed_geometry", """{"how":"target","case":"CPM-NONE"}""", "Run the analysis", "tool modify_undeformed_geometry says no without displacements");
            // Listed while the model is made for SAP2000, which holds them: an ETABS model takes none, so a model read from an
            // .EDB is read again without them once it is ETABS's again, and the one check at the end asked for them there
            // (every-command test on 00-base and the run copy, 2026-12-16).
            ctx.Tool("extra_definitions", "{}", a =>
            {
                FieldContext.Expect(a["constraints"]!.AsArray().Count >= 2 && a["vehicles"]!.AsArray().Count >= 2,
                    $"not all listed: {a["constraints"]!.AsArray().Count} constraints, {a["vehicles"]!.AsArray().Count} vehicles: " + a.ToJsonString());
                if (joints.Count == 2) FieldContext.Expect(a["constraints"]!.AsArray().FirstOrDefault(c => (string?)c!["name"] == "CPM-BODY")?["joints"]?.AsArray().Count == 2, "CPM-BODY's joints are not listed");
            }, "tool extra_definitions lists SAP2000's constraints and vehicles");
        });
        ctx.Tool("define_strip", """{"name":"CPM-STRIP","layer":"A","points":[[0,2.5],[12,2.5]],"width_left":1,"width_right":1}""", null, "tool define_strip, a hand-drawn strip for SAFE");
        ctx.Refused("define_strip", """{"name":"CPM-BAD","points":[[0,0]],"width_left":1}""", "two points", "tool define_strip says no to a strip of one point");
        // Post-tensioning (Ahmed 2026-11-26): a tendon section of a tendon material, the two prestress patterns, a draped
        // tendon jacked from both ends with fixed losses, and the hyperstatic case, written as ETABS 20 writes them.
        ctx.Tool("define_material_data", """{"name":"CPM-A416","type":"Tendon","values":{"E":196500000,"FY":1675000,"FU":1862000}}""", null, "tool define_material_data, a tendon material");
        ctx.Tool("define_tendon_section", """{"name":"CPM-T15","material":"CPM-A416","strand_area":0.00014}""", null, "tool define_tendon_section");
        ctx.Refused("define_tendon_section", """{"name":"CPM-BADT","material":"CPM-S355","strand_area":0.00014}""", "Tendon material", "tool define_tendon_section says no to a steel material");
        ctx.Tool("add_load_pattern", """{"name":"CPM-PTT","type":"Prestress-Transfer","self_weight":0}""", null, "tool add_load_pattern, the transfer prestress pattern");
        ctx.Tool("add_load_pattern", """{"name":"CPM-PTF","type":"Prestress-Final","self_weight":0}""", null, "tool add_load_pattern, the final prestress pattern");
        ctx.Tool("draw_tendon", """{"name":"CPM-TEN","story":"CPM-Roof","points":[[0,2.5],[6,2.5]],"spans":[{"depth_left":0.05,"depth_low":0.1,"depth_right":0.05}],"section":"CPM-T15","strands":4,""" +
            """ "jacking":{"transfer_pattern":"CPM-PTT","final_pattern":"CPM-PTF","stress":1400000,"end":"Both"},"losses":{"method":"Fixed","stressing":100000,"long_term":150000}}""",
            a => FieldContext.Expect((int?)a["spans"] == 1 && (int?)a["strands"] == 4, "not the tendon asked for: " + a.ToJsonString()), "tool draw_tendon, a draped tendon jacked from both ends");
        ctx.Refused("draw_tendon", """{"name":"CPM-BADT","story":"CPM-Roof","points":[[0,2.5],[6,2.5]],"spans":[{"depth_left":0.05,"depth_low":""" + CsiProMax.E2k.E2kText.Number(5 * CsiProMax.Model.ModelUnits.Factor(CsiProMax.Model.ModelUnits.Dim.Len, new CsiProMax.Model.Units { Force = "kN", Length = "m" }, modeler.Model.Units)) + ""","depth_right":0.05}],"section":"CPM-T15"}""", "below the slab", "tool draw_tendon says no to a tendon below the slab");
        ctx.Tool("define_hyperstatic_case", """{"name":"CPM-PTF-HP","base_case":"CPM-PTF"}""", null, "tool define_hyperstatic_case, of the final prestress case");
        // ETABS 23.2's own export (2026-11-26): percentage and detailed losses, a punching overwrite with a user perimeter and
        // stud rails, an opening and a ribbed slab, as ETABS writes them.
        ctx.Tool("draw_tendon", """{"name":"CPM-TEN2","story":"CPM-Roof","points":[[0,3.5],[6,3.5]],"spans":[{"depth_left":0.05,"depth_low":0.1,"depth_right":0.05,"a":0,"b":0}],"section":"CPM-T15","strands":2,""" +
            """ "jacking":{"transfer_pattern":"CPM-PTT","final_pattern":"CPM-PTF","stress":1400000,"end":"I"},"losses":{"method":"Detailed","curvature":0.07,"wobble":0.0003,"anchor_slip":0.006,"elastic_shortening":7000,"creep":48000,"shrinkage":41000,"relaxation":21000}}""",
            a => FieldContext.Expect(((string?)a["losses"])?.StartsWith("Detailed", StringComparison.Ordinal) == true, "not detailed losses: " + a.ToJsonString()), "tool draw_tendon, a parabola with detailed losses");
        // A vertical profile copied from one tendon to another and put back (Edit > Add/Edit Tendons; Ahmed 2026-12-31).
        ctx.Tool("lay_out_slab", """{"what":"paste_profile","from":"CPM-TEN","tendons":["CPM-TEN2"]}""", a => FieldContext.Expect((int?)a["changed"] == 1, "not one tendon changed: " + a.ToJsonString()), "tool lay_out_slab, a tendon's vertical profile pasted");
        ctx.Refused("lay_out_slab", """{"what":"tendons","strips":["CPM-NONE"],"section":"CPM-T15"}""", "CPM-NONE", "tool lay_out_slab says no to a strip the model does not have");
        var slabStory = CsiProMax.Model.SlabDefs.Tendons(modeler.Model).Find(t => t.Name == "CPM-TEN")?.Story ?? "";
        var at = modeler.Model.Points.Find(p => p.Below == 0 && Math.Abs(p.X) < 1e-6 && Math.Abs(p.Y - 2.5) < 1e-6)?.Name ?? "";
        ctx.Tool("set_punching_overwrite", """{"point":""" + Q(at) + ""","story":""" + Q(slabStory) + ""","location":"Edge 1","perimeter":[[-0.3,-0.3],[0.3,-0.3],[0.3,0.3],[-0.3,0.3]],""" +
            """ "reinforcement":{"type":"Stud Rails","pattern":"Radial","fy":420000,"diameter":0.01,"spacing":0.08}}""",
            a => FieldContext.Expect((string?)a["perimeter"] == "4 corners", "not the user perimeter: " + a.ToJsonString()), "tool set_punching_overwrite, a user perimeter with stud rails");
        // Listed right after it is set: a save into ETABS's .EDB refuses the overwrite by name (its own row says so) and the
        // model is read again before the next change, so the check at the end no longer found it (every-command test, 2026-12-16).
        ctx.Tool("extra_definitions", "{}", a => FieldContext.Expect(a["punching_overwrites"]!.AsArray().Count >= 1, "the punching overwrite is not listed: " + a.ToJsonString()),
            "tool extra_definitions lists the punching overwrite");
        ctx.Refused("set_punching_overwrite", """{"point":""" + Q(at) + ""","story":""" + Q(slabStory) + ""","reinforcement":{"type":"Stud Rails"}}""", "yield stress", "tool set_punching_overwrite says no to studs with no size");
        ctx.Tool("draw_opening", """{"name":"CPM-OPEN","story":""" + Q(slabStory) + ""","points":[[4,1],[5,1],[5,2],[4,2]]}""", null, "tool draw_opening");
        ctx.Refused("draw_opening", """{"name":"CPM-BADO","story":""" + Q(slabStory) + ""","points":[[4,1],[5,1]]}""", "3 corners", "tool draw_opening says no to two corners");
        // ETABS 23.2 (Ahmed's PC, the J export): a slab line release has no .e2k keyword, only its table, and ETABS Plus
        // refuses slab rebar; both are kept in the Modeler's file and written into the .f2k.
        ctx.Tool("set_slab_line_release", """{"name":"CPM-LR","story":""" + Q(slabStory) + ""","points":[[3,0],[3,5]],"shear_left":true,"moment_left":true}""",
            a => FieldContext.Expect((string?)a["released"] == "shear left, moment left", "not the release asked for: " + a.ToJsonString()), "tool set_slab_line_release, on a null line it draws");
        ctx.Refused("set_slab_line_release", """{"name":"CPM-LR"}""", "at least one", "tool set_slab_line_release says no to a release of nothing");
        // 0.4.58 full field test: a null line drawn on the beam at x = 6 made ETABS stop opening the .e2k on its "Log".
        // On a beam the model has at that story: the scratch model's beam at x = 6, or the real model's own (every-command
        // test on 00-base, 2026-12-14: nothing was at x = 6 there, so the line went through).
        var beamUnder = modeler.Model.LineAssigns.Where(x => x.Story == slabStory).Select(x => modeler.Model.Lines.Find(l => l.Label == x.Label))
            .Select(l => l is null ? ((CsiProMax.Model.PlanPoint? I, CsiProMax.Model.PlanPoint? J)?)null : (modeler.Model.Point(l.PointI), modeler.Model.Point(l.PointJ)))
            .FirstOrDefault(e => e is { I: { Below: 0 } pi, J: { Below: 0 } pj } && (Math.Abs(pi.X - pj.X) + Math.Abs(pi.Y - pj.Y)) > 1e-6);
        if (beamUnder is { I: { } bi, J: { } bj })
            ctx.Refused("set_slab_line_release", $$"""{"name":"CPM-LR3","story":{{Q(slabStory)}},"points":[[{{bi.X.ToString(System.Globalization.CultureInfo.InvariantCulture)}},{{bi.Y.ToString(System.Globalization.CultureInfo.InvariantCulture)}}],[{{bj.X.ToString(System.Globalization.CultureInfo.InvariantCulture)}},{{bj.Y.ToString(System.Globalization.CultureInfo.InvariantCulture)}}]],"shear_left":true}""", "on top of another", "tool set_slab_line_release says no to a null line on top of a beam");
        ctx.Tool("define_material_data", """{"name":"CPM-REBAR","type":"Rebar","values":{"E":200000000,"FY":420000,"FU":620000}}""", null, "tool define_material_data, a rebar material");
        var bar = CsiProMax.Model.DefineTables.RebarSizes(modeler.Model).Select(x => x.Name).FirstOrDefault() ?? "16";
        ctx.Tool("draw_slab_rebar", """{"name":"CPM-SR","story":""" + Q(slabStory) + ""","from":[1,1.5],"to":[5,1.5],"width_left":0.5,"width_right":0.5,"vertical_offset":0.03,"layer":"A","bar_size":""" + Q(bar) + ""","material":"CPM-REBAR","total_bars":6}""",
                a => FieldContext.Expect(((string?)a["bars"])?.StartsWith("6 x", StringComparison.Ordinal) == true, "not 6 bars: " + a.ToJsonString()), "tool draw_slab_rebar, six bars in a band");
        ctx.Refused("draw_slab_rebar", """{"name":"CPM-SR2","story":""" + Q(slabStory) + ""","from":[1,1.5],"to":[5,1.5],"width_left":0.5,"bar_size":""" + Q(bar) + ""","material":"CPM-REBAR","total_bars":6,"max_spacing":0.2}""", "not both", "tool draw_slab_rebar says no to both a number of bars and a spacing");
        ctx.Tool("draw_panel_object", """{"kind":"slab_panel","name":"CPM-SP","story":""" + Q(slabStory) + ""","points":[[0,0],[5,0],[5,4]]}""", null, "tool draw_panel_object, a slab panel");
        ctx.Tool("draw_panel_object", """{"kind":"slab_panel","name":"CPM-SP","delete":true}""", null, "tool draw_panel_object, the slab panel deleted");
        ctx.Tool("extra_definitions", "{}", a =>
        {
            // At least the ones the steps made (a real model may hold its own as well).
            // SAP2000's constraints and vehicles and the punching overwrite are listed where the model holds them (above).
            int N(string key) => a[key]!.AsArray().Count;
            FieldContext.Expect(N("strips") >= 1 && N("tendons") >= 2 && a["tendons"]!.AsArray().Any(t => t!["shape"]!.AsArray().Count > 2)
                && N("openings") >= 1 && N("slab_line_releases") >= 1 && N("slab_rebar") >= 1,
                $"not all listed: {N("strips")} strips, {N("tendons")} tendons, {N("openings")} openings, {N("slab_line_releases")} slab line releases, {N("slab_rebar")} slab rebar: " + a.ToJsonString());
        });
    }

    /// <summary>A pier label and a story where a wall carries it: the only rows ETABS's pier overwrite tables have.</summary>
    internal static (string Name, string Story) PierOnWall(CsiProMax.Model.StructuralModel m) =>
        m.AreaAssigns.Where(x => m.Area(x.Label)?.Kind == CsiProMax.Model.AreaKind.Wall)
            .Select(x => (Name: CsiProMax.Model.PropertyDefs.Value(x.Extra, "PIER") ?? "", x.Story))
            .FirstOrDefault(x => x.Name.Length > 0 && Tools.StructureTools.Labels(m).Contains(("pier", x.Name)));

    /// <summary>Diaphragms, pier and spandrel labels, groups and a section cut, named CPM- for the program checks.</summary>
    private static void Structure(FieldContext ctx, OfflineEtabs modeler)
    {
        var m = modeler.Model;
        var floors = m.AreaAssigns.Where(x => m.Area(x.Label)?.Kind == CsiProMax.Model.AreaKind.Floor).Select(x => x.Label + "@" + x.Story).ToList();
        var beams = m.LineAssigns.Where(x => m.Line(x.Label)?.Kind == CsiProMax.Model.LineKind.Beam).Select(x => x.Label + "@" + x.Story).ToList();
        ctx.Tool("define_diaphragm", """{"name":"CPM-D2","semi_rigid":true}""", null, "tool define_diaphragm, a semi-rigid diaphragm");
        if (floors.Count > 0) ctx.Tool("assign_diaphragm_data", """{"objects":[""" + Q(floors[0]) + """],"diaphragm":"CPM-D2"}""", null, "tool assign_diaphragm_data, on a floor");
        ctx.Tool("define_diaphragm", """{"name":"CPM-D3"}""", null, "tool define_diaphragm, one to delete");
        if (floors.Count > 1) ctx.Tool("assign_diaphragm_data", """{"objects":[""" + Q(floors[1]) + """],"diaphragm":"CPM-D3"}""", null, "tool assign_diaphragm_data, the one to delete on a floor");
        ctx.Tool("define_diaphragm", """{"name":"CPM-D3","delete":true}""", a => FieldContext.Expect(floors.Count < 2 || a["also_changed"] is not null, "it does not say what it was taken off"), "tool define_diaphragm deletes one in use and says what it was on");
        ctx.Tool("define_pier_spandrel", """{"kind":"pier","name":"CPM-P1"}""", null, "tool define_pier_spandrel, a pier label");
        // The pier on a wall: ETABS lists a pier's design overwrite rows only for the stories where walls carry it
        // (0.4.68 full test: "Shear Wall Pier Design Overwrites - ACI 318-19 ... the table is as it was (0 rows)").
        var walls = m.AreaAssigns.Where(x => m.Area(x.Label)?.Kind == CsiProMax.Model.AreaKind.Wall).Select(x => x.Label + "@" + x.Story).ToList();
        if (walls.Count > 0) ctx.Tool("assign_pier_spandrel_data", """{"objects":[""" + Q(walls[0]) + """],"pier":"CPM-P1"}""", null, "tool assign_pier_spandrel_data, a pier on a wall");
        if (beams.Count > 0) ctx.Tool("assign_pier_spandrel_data", """{"objects":[""" + Q(beams[0]) + """],"spandrel":"CPM-S1"}""", null, "tool assign_pier_spandrel_data, a spandrel on a beam");
        ctx.Tool("define_group", """{"name":"CPM-G","color":"Blue"}""", null, "tool define_group");
        ctx.Tool("assign_group_data", """{"group":"CPM-G","objects":""" + List(beams.Take(3)) + "}", a => FieldContext.Expect(Int(a["members"]) == Math.Min(3, beams.Count), "the group has " + a["members"]), "tool assign_group_data, three beams");
        ctx.Tool("define_section_cut", """{"name":"CPM-SC","group":"CPM-G"}""", null, "tool define_section_cut, from the group");
        ctx.Tool("define_group", """{"name":"CPM-G9"}""", null, "tool define_group, one to delete");
        ctx.Tool("assign_group_data", """{"group":"CPM-G9","objects":""" + List(beams.Take(1)) + "}", null, "tool assign_group_data, the group to delete");
        ctx.Tool("define_section_cut", """{"name":"CPM-SC9","group":"CPM-G9"}""", null, "tool define_section_cut, from the group to delete");
        ctx.Tool("define_group", """{"name":"CPM-G9","delete":true}""", a => FieldContext.Expect(a["also_changed"]?.ToJsonString().Contains("CPM-SC9") == true, "it does not say that CPM-SC9 went"), "tool define_group deletes a group a section cut uses, with the cut");
        ctx.Tool("structure_definitions", "{}", a => FieldContext.Expect(a["groups"]!.AsArray().Any(g => g!["name"]!.GetValue<string>() == "CPM-G"), "CPM-G is not listed"));
    }

    /// <summary>The property items: a steel, a steel I section with modifiers, a cracked drop panel, releases and more on a
    /// beam, and a spring under a base joint. Their names start with CPM- so the program checks can find them.</summary>
    public static readonly string[] Shapes = ["CPM-W", "CPM-PIPE", "CPM-ANGLE"];

    /// <summary>The steel shapes the steps make on a program's model: SAFE has no pipe or angle (ToolPrograms.SafeFrameShapes).</summary>
    public static string[] ShapesOf(string target) => target == CsiProMax.Model.ProgramOptions.Safe ? ["CPM-W"] : Shapes;

    /// <summary>define_frame_shape's arguments for the steel pipe and angle above, by name: SAP2000's Auto Selection Sections
    /// form lists them too (SapFormRoundTrip.Define).</summary>
    internal static readonly Dictionary<string, string> SteelShape = new(StringComparer.Ordinal)
    {
        ["CPM-PIPE"] = """{"name":"CPM-PIPE","shape":"Steel Pipe","material":"CPM-S355","dims":{"D":0.3,"TW":0.01}}""",
        ["CPM-ANGLE"] = """{"name":"CPM-ANGLE","shape":"Steel Angle","material":"CPM-S355","dims":{"D":0.1,"B":0.1,"TF":0.01,"TW":0.01}}""",
    };

    /// <summary>The segments of a nonprismatic section: its table's rows as the Engine keeps them, or its NONPRISMATICSECTION
    /// lines as ETABS's .e2k says them, which a save into the .EDB turns the rows into (EdbSave.NonprismaticLines) and an
    /// .EDB read gives (every-command test on 00-base, 2026-12-16: the check counted the one placeholder row after the save).</summary>
    internal static int NonprismaticSegments(CsiProMax.Model.StructuralModel m, string name)
    {
        if (m.FrameSections.Find(s => s.Name == name) is not { } section) return 0;
        if (section.Tables is not null) return CsiProMax.Model.FrameTableShapes.Rows(section).Count;
        return m.Passthrough.SelectMany(p => p.Lines).Count(l => CsiProMax.E2k.E2kText.Tokenize(l) is { Count: > 1 } t && t[0] == "NONPRISMATICSECTION" && CsiProMax.E2k.E2kText.Unquote(t[1]) == name);
    }

    private static void Properties(FieldContext ctx, OfflineEtabs modeler)
    {
        // The whole Material Property Data form (Ahmed 2026-11-26): nonlinear data by the .e2k's keywords, and damping and
        // notes as rows of the program's own tables, which each program must show after opening the Modeler's file.
        ctx.Tool("define_material_data", """{"name":"CPM-S355","type":"Steel","grade":"S355","values":{"WEIGHTPERVOLUME":77,"E":210000000,"U":0.3,"FY":355000,"FU":510000,"STRAINATHARDENING":0.02,"CPTENSION":0.06},"texts":{"HYSTYPE":"Kinematic","SSTYPE":"Simple"},"tables":{"Damping Parameters":[{"ModalRatio":"0.02"}],"General":[{"Notes":"CPM field test steel"}]}}""",
            _ => FieldContext.Expect(modeler.Model.Materials.Exists(m => m.Name == "CPM-S355" && m.Type == "Steel" && m.Tables is not null), "CPM-S355 is not a steel with its table rows in the model"));
        ctx.Refused("define_material_data", """{"name":"CPM-BAD","type":"Steel","values":{"E":200000000,"FY":355000,"FU":100}}""", "Fu at least Fy", "tool define_material_data says no to Fu below Fy");
        // The sizes in the model's own length unit: in 00-base, a model in millimetres, 0.5 made a steel I half a millimetre
        // deep, refused for its size (every-command rerun, 2026-12-22).
        string InModelUnits(string json)
        {
            var part = JsonNode.Parse(json)!;
            var perMetre = 1 / (CsiProMax.Model.ModelUnits.LengthM(modeler.Model.Units.Length) ?? 1);
            foreach (var (key, size) in part["dims"]!.AsObject().ToList()) part["dims"]![key] = Math.Round(size!.GetValue<double>() * perMetre, 9);
            if (part["extras"]?["FilletRad"] is { } radius) part["extras"]!["FilletRad"] = CsiProMax.E2k.E2kText.Number(Math.Round(double.Parse(radius.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture) * perMetre, 9));
            return part.ToJsonString();
        }
        ctx.Tool("define_frame_shape", InModelUnits("""{"name":"CPM-W","shape":"Steel I/Wide Flange","material":"CPM-S355","dims":{"D":0.5,"B":0.2,"TF":0.016,"TW":0.01},"modifiers":{"I3MOD":0.9},"extras":{"Color":"Cyan","Notes":"field check","FilletRad":"0.012"}}"""), null, "tool define_frame_shape, a steel I with a modifier, colour, notes and fillet radius");
        ctx.Tool("section_properties", """{"shape":"Steel I/Wide Flange","dims":{"D":0.5,"B":0.2,"TF":0.016,"TW":0.01}}""", a =>
            FieldContext.Expect(Math.Abs(a["A"]!.GetValue<double>() - (2 * 0.2 * 0.016 + 0.468 * 0.01)) < 1e-9, "the area of a 500x200 I is not 2*200*16 + 468*10 mm2: " + a.ToJsonString()), "tool section_properties, a steel I's area");
        // SAFE has no pipe, angle or nonprismatic section (ToolPrograms.SafeFrameShapes; Ehab's SAFE 20.1 picture, 2026-12-21),
        // so a SAFE model leaves these steps out.
        if (!IsSafe(modeler))
        {
            ctx.Tool("define_frame_shape", InModelUnits(SteelShape["CPM-PIPE"]), null, "tool define_frame_shape, a pipe");
            ctx.Tool("define_frame_shape", InModelUnits(SteelShape["CPM-ANGLE"]), null, "tool define_frame_shape, an angle");
            ctx.Refused("define_frame_shape", """{"name":"CPM-BAD","shape":"Steel Pipe","material":"CPM-S355","dims":{"D":0.3}}""", "needs TW", "tool define_frame_shape says no to a missing dimension");
        }
        // The shapes the .e2k has no line for, kept by their ETABS table fields (FrameTableShapes); the ETABS part reads them back.
        var concTrap = modeler.Model.Materials.FirstOrDefault(m => m.IsConcrete)?.Name ?? "";
        ctx.Tool("define_frame_shape", """{"name":"CPM-TRAP","shape":"Concrete Trapezoid","material":""" + Q(concTrap) + ""","extras":{"t3":"0.6","t2":"0.4","t2b":"0.3","Color":"Red"}}""",
            _ => FieldContext.Expect(modeler.Model.FrameSections.Find(s => s.Name == "CPM-TRAP")?.Shape == "Concrete Trapezoid", "CPM-TRAP is not a trapezoid in the model"), "tool define_frame_shape, a concrete trapezoid by its table fields");
        // The segments are the concrete beam and column sections the steps made first (CPM-B250x500, CPM-C400), not the steel
        // shapes above: a save into ETABS's .EDB refuses CPM-W and CPM-PIPE by name (their shear areas and outline are not
        // known exactly), and the nonprismatic section on them then failed for their refusal, not its own (every-command
        // test on 00-base and the run copy, 2026-12-16).
        if (!IsSafe(modeler))
            ctx.Tool("define_frame_shape", """{"name":"CPM-NP","shape":"Nonprismatic","rows":[{"StartSect":"CPM-B250x500","EndSect":"CPM-B250x500","LengthType":"Proportional","Length":"1","EI33Var":"Parabolic","EI22Var":"Linear"},{"StartSect":"CPM-B250x500","EndSect":"CPM-C400","LengthType":"Proportional","Length":"1","EI33Var":"Linear","EI22Var":"Linear"}]}""",
                _ => FieldContext.Expect(NonprismaticSegments(modeler.Model, "CPM-NP") == 2, "CPM-NP does not have its 2 segments"), "tool define_frame_shape, a nonprismatic section of 2 segments");
        // Copy to SD Section of the concrete beam section the steps made first (CPM-B250x500, a rectangle with beam rebar, as
        // ETABS 23.2 copied ConcBm in tonight's E1), not of CPM-ANGLE: a save into the .EDB refuses the angle by name (its
        // shear areas are not known exactly), and the copy then failed for that, not its own (every-command test, 2026-12-16).
        ctx.Tool("frame_section_to_sd", """{"name":"CPM-B250x500","convert":false}""",
            // ETABS 23.2 names the copy FSec1 (the first free FSec<n>), not SD + its name (V03 of the big test, 2026-12-06).
            a => FieldContext.Expect(a["name"]?.GetValue<string>() is { } made && made.StartsWith("FSec", StringComparison.Ordinal)
                && modeler.Model.FrameSections.Find(s => s.Name == made)?.Shape == "SD Section"
                && CsiProMax.Model.SectionDesigner.Lines(modeler.Model, made).Count == 2, "Copy to SD Section made no FSec<n> holding CPM-B250x500's shape: " + a.ToJsonString()), "tool frame_section_to_sd, Copy to SD Section");
        // ETABS's Define > Load Patterns (every auto seismic and wind code) and Define > Load Cases forms, as the forms set them;
        // the ETABS part reads every value back (EtabsFormRoundTrip.Check).
        EtabsFormRoundTrip.Define(ctx, modeler);
        // ETABS's Define > Load Combinations, Auto Construction Sequence Case, Walking Vibrations, Floor Vibrations, Table Named
        // Sets and Named Assignment Sets, as the forms set them; the ETABS part reads each back (EtabsDefineRoundTrip.Check).
        EtabsDefineRoundTrip.Define(ctx, modeler);
        // ETABS's Design > Live Load Reduction Factors, Steel Connection Design preferences and the design targets, as the
        // forms set them; the ETABS part reads the targets back (EtabsDesignRoundTrip.Check).
        EtabsDesignRoundTrip.Define(ctx, modeler);
        // ETABS's Detailing > Drawing Management > Drawing Format Properties and Drawing Sheet Setup, as the forms keep them
        // (the Engine's own tables: ETABS's .e2k and tables do not carry them); never put into the program's tables.
        if (modeler.Model.Target == CsiProMax.Model.ProgramOptions.Etabs)
        {
            ctx.Tool("define_table_rows", """{"table":"Engine - Detailing Drawing Format Properties","name":"Drawing Format Properties","rows":[{"Group":"General","Tab":"Line","Item":"Grid Lines","Color":"#ff0000","Thickness":"2.0-Double"},{"Group":"Beams","Tab":"Text","Item":"Beam Number","Size":"12","Bold":"No"}]}""",
                _ => FieldContext.Expect(modeler.Model.DefinitionTables?.GetValueOrDefault(CsiProMax.Model.EtabsDetailingTables.DrawingFormat)?.Count == 2, "the Drawing Format Properties form's 2 changed items are not in the model"),
                "Detailing > Drawing Format Properties, two items changed");
            ctx.Tool("define_table_rows", """{"table":"Engine - Detailing Drawing Sheet Setup","name":"Drawing Sheet Setup","rows":[{"SheetType":"ANSI Engineering","SheetSize":"E","SheetWidth":"40","SheetHeight":"30","MarginLeft":"1.5","Border":"Predefined","Position":"Right","TitleBlockSize":"4","SheetNoPrefix":"CPM-"}]}""",
                _ => FieldContext.Expect(modeler.Model.DefinitionTables?.GetValueOrDefault(CsiProMax.Model.EtabsDetailingTables.SheetSetup)?.FirstOrDefault()?.GetValueOrDefault("SheetNoPrefix") == "CPM-", "the Drawing Sheet Setup form's row is not in the model"),
                "Detailing > Drawing Sheet Setup");
        }
        var conc = modeler.Model.Materials.FirstOrDefault(m => m.IsConcrete)?.Name ?? "";
        ctx.Tool("define_shell_type", """{"name":"CPM-DROP","kind":"slab","slab_type":"Drop","modeling":"ShellThick","thickness":0.3,"material":""" + Q(conc) + ""","modifiers":{"M11MOD":0.25,"M22MOD":0.25}}""", null, "tool define_shell_type, a cracked drop panel");
        ctx.Tool("define_shell_type", """{"name":"CPM-RIB","kind":"slab","slab_type":"Ribbed","modeling":"ShellThin","thickness":0.1,"material":""" + Q(conc) + ""","overall_depth":0.4,"rib_width_top":0.15,"rib_width_bottom":0.125,"rib_spacing":0.9,"rib_direction":1}""", null, "tool define_shell_type, a ribbed slab");
        ctx.Refused("define_shell_type", """{"name":"CPM-RIB2","kind":"slab","slab_type":"Ribbed","thickness":0.1,"material":""" + Q(conc) + """}""", "ribs", "tool define_shell_type says no to a ribbed slab with no ribs");
        // The deck material is a steel (the deck writer takes a steel deck material only; a concrete one was refused, every-button test 2026-12-06).
        var deckSteel = modeler.Model.Materials.FirstOrDefault(m => m.Type == "Steel")?.Name ?? conc;
        ctx.Tool("define_deck", """{"name":"CPM-DECK","deck_type":"Filled","slab_material":""" + Q(conc) + ""","deck_material":""" + Q(deckSteel) + ""","slab_depth":0.0875,"rib_depth":0.075,"rib_width_top":0.175,"rib_width_bottom":0.125,"rib_spacing":0.3,"shear_thickness":0.001,"unit_weight":0.11,"stud_diameter":0.019,"stud_height":0.15,"stud_fu":400000,"extras":{"Notes":"field test"}}""", null, "tool define_deck, a filled deck");
        ctx.Refused("define_deck", """{"name":"CPM-DECK2","deck_type":"Corrugated"}""", "deck type", "tool define_deck says no to a deck type the programs do not have");
        // Analyze and Design forms with the program's own items (Ahmed 2026-11-27): a design code's preferences and
        // Set Active Degrees of Freedom, as rows of the program's tables, put into the program with the model.
        ctx.Tool("program_forms", "{}", null, "tool program_forms, the Analyze and Design menu forms");
        var (fDesign, fCode, fTable, fValues) = modeler.Model.Target switch
        {
            "sap2000" => ("steel", "AISC 360-16", "Preferences - Steel Design - AISC 360-16", """{"PatLLF":"0.7"}"""),
            "safe" => ("slab", "ACI 318-19", "Concrete Slab Design Preferences - ACI 318-19", """{"PhiShear":"0.7"}"""), // SAFE has no PatLLF in this table
            _ => ("steel", "AISC 360-16", "Steel Frame Design Preferences - AISC 360-16", """{"PatLLF":"0.7"}"""),
        };
        ctx.Tool("set_program_form", $$$"""{"design":{{{Q(fDesign)}}},"code":{{{Q(fCode)}}},"table":{{{Q(fTable)}}},"values":{{{fValues}}}}""", null, "tool set_program_form, a design code and one of its preferences");
        var dofTable = CsiProMax.Model.ProgramForms.AnalysisForms(modeler.Model.Target).Select(f => f.Table).FirstOrDefault(t => t.Contains("Degrees of Freedom", StringComparison.Ordinal));
        if (dofTable is not null)
            ctx.Tool("set_program_form", $$$"""{"table":{{{Q(dofTable)}}},"values":{"UX":"Yes","UY":"Yes","UZ":"Yes","RX":"Yes","RY":"Yes","RZ":"No"}}""", null, "tool set_program_form, Set Active Degrees of Freedom");
        ctx.Refused("set_program_form", $$$"""{"table":{{{Q(fTable)}}},"values":{"No Such Item":"1"}}""", "no item", "tool set_program_form says no to an item the form does not have");
        // ETABS keeps every design preference on its .e2k lines too (some only there): Design > Steel Frame Design >
        // View/Revise Preferences sets them as the form shows them; 0.95 is ETABS's own default D/C limit.
        if (modeler.Model.Target == CsiProMax.Model.ProgramOptions.Etabs)
        {
            ctx.Tool("set_program_form", """{"design":"steel","items":{"e2k:SRLIMIT":"0.93"}}""", null, "tool set_program_form, a steel preference on the design's .e2k line (Demand/Capacity Ratio Limit)");
            ctx.Refused("set_program_form", """{"design":"steel","items":{"e2k:BAD WORD":"1"}}""", "not an .e2k word", "tool set_program_form says no to a word the .e2k cannot hold");
        }
        // The Options menu's forms (Preferences, Colors) are forms of the same kind; a blank value goes back to the default.
        var tolTable = modeler.Model.Target == CsiProMax.Model.ProgramOptions.Sap2000 ? "Preferences - Dimensional" : "Preferences - Tolerance";
        ctx.Tool("set_program_form", $$$"""{"table":{{{Q(tolTable)}}},"values":{"Auto Merge Tolerance":"0.0013"}}""", null, "tool set_program_form, Options > Preferences > Dimensions/Tolerances");
        ctx.Tool("set_program_form", $$$"""{"table":"Options - Colors - Display","values":{"Darkness":"0.5"}}""", null, "tool set_program_form, Options > Colors > Display");
        ctx.Tool("set_program_form", $$$"""{"table":"Options - Colors - Display","values":{"Darkness":""}}""", null, "tool set_program_form, a colour form back to the program's default");
        ctx.Tool("define_spring", """{"kind":"point","name":"CPM-PS","values":{"UX":1000,"UY":1000,"UZ":50000}}""", null, "tool define_spring, a point spring");
        ctx.Tool("define_spring", """{"kind":"area","name":"CPM-AS","values":{"U3":20000}}""", null, "tool define_spring, an area spring");
        ctx.Refused("define_spring", """{"kind":"line","name":"CPM-BAD","values":{"UX":5}}""", "not 'UX'", "tool define_spring says no to a value the kind does not have");
        var beam = modeler.Model.LineAssigns.FirstOrDefault(x => modeler.Model.Line(x.Label)?.Kind == CsiProMax.Model.LineKind.Beam);
        if (beam is not null)
        {
            var obj = Q(beam.Label + "@" + beam.Story);
            ctx.Tool("assign_frame_data", """{"objects":[""" + obj + """],"release_i":["M3"],"release_j":["M3"],"angle":0,"cardinal":8,"modifiers":{"I3MOD":0.35,"JMOD":0.01}}""", null, "tool assign_frame_data, pinned ends, top center and cracked");
            ctx.Refused("assign_frame_data", """{"objects":[""" + obj + """],"release_i":["T"],"release_j":["T"]}""", "unstable", "tool assign_frame_data says no to torsion released at both ends");
            // Releases/Partial Fixity springs on the released ends, and Insertion Point's mirror and joint offsets (Ahmed 2026-11-27).
            ctx.Tool("assign_frame_data", """{"objects":[""" + obj + """],"partial_fixity":{"M3I":5000,"M3J":5000}}""", null, "tool assign_frame_data, partial fixity springs on the released ends");
            ctx.Refused("assign_frame_data", """{"objects":[""" + obj + """],"partial_fixity":{"M2I":100}}""", "needs its release", "tool assign_frame_data says no to a partial fixity spring on an end not released");
            ctx.Tool("assign_frame_data", """{"objects":[""" + obj + """],"tables":{"Frame Assignments - Insertion Point":[{"Mirror2":"Yes","OffsetCSys":"Global","ZI":"0.05","ZJ":"0.05"}]}}""", null, "tool assign_frame_data, insertion point mirror and joint offsets");
            // Design > Concrete Frame Design > View/Revise Overwrites: the beam's row of the code's overwrite table (Ahmed 2026-11-27).
            var sapX = modeler.Model.Target == CsiProMax.Model.ProgramOptions.Sap2000;
            // SAFE has no concrete frame design (its one design is slab): asking for its code stopped the SAFE command test
            // halfway (0.4.115 test, "There is no concrete design here"; Ahmed 2026-12-14 "Make Test for everything").
            var cCode = modeler.Model.Target == CsiProMax.Model.ProgramOptions.Safe ? "" : CsiProMax.Model.ProgramForms.Code(modeler.Model, "concrete") is { Length: > 0 } cc ? cc : CsiProMax.Model.ProgramForms.Codes(modeler.Model.Target, "concrete").FirstOrDefault() ?? "";
            if (modeler.Model.Target != CsiProMax.Model.ProgramOptions.Safe && CsiProMax.Model.ProgramForms.OverwriteTables(modeler.Model.Target, "concrete", cCode).FirstOrDefault(t => !t.Contains("Column", StringComparison.Ordinal)) is { } owTable)
                ctx.Tool("assign_frame_data", """{"objects":[""" + obj + """],"tables":{""" + Q(owTable) + """:[{""" + Q(sapX ? "RLLF" : "LLRF") + """:"0.8"}]}}""", null, "tool assign_frame_data, a concrete beam's design overwrite (View/Revise Overwrites)");
            // Design > Overwrite Frame Design Procedure and Select Design Combinations (2026-12-30); SAFE has neither (ToolPrograms).
            ctx.Tool("set_design_menu", """{"procedure":"No Design","frames":[""" + obj + """]}""", null, "tool set_design_menu, a beam's design procedure");
            if (modeler.Model.Combos.FirstOrDefault()?.Name is { } designCombo)
                ctx.Tool("set_design_menu", """{"design":"concrete","combinations":{"Strength":[""" + Q(designCombo) + """]}}""", null, "tool set_design_menu, a concrete strength combination");
            ctx.Tool("design_menu", "{}", a => FieldContext.Expect(a["procedure_of"]?[beam.Label + "@" + beam.Story]?.ToString() == "No Design", "the beam's design procedure is not read back"), "tool design_menu, what the Design menu picked");
            ctx.Tool("set_design_menu", """{"procedure":"Program Determined","frames":[""" + obj + """]}""", null, "tool set_design_menu, the procedure back to Program Determined");
            ctx.Refused("set_design_menu", """{"design":"concrete","combinations":{"Strength":["CPM-NONE"]}}""", "CPM-NONE", "tool set_design_menu says no to a combination the model does not have");
            // Design > Shear Wall Design > View/Revise Pier Overwrites: a pier label's row for a story (ETABS only).
            // Only on a pier label the model has: ETABS takes an overwrite for its own piers only (SAP2000 has no shear wall
            // design, so its code is not asked for there: the every-command test on SAP2000's .SDB, 2026-12-06).
            if (modeler.Model.Target == CsiProMax.Model.ProgramOptions.Etabs
                && (CsiProMax.Model.ProgramForms.Code(modeler.Model, "shear_wall") is { Length: > 0 } wc ? wc : CsiProMax.Model.ProgramForms.Codes("etabs", "shear_wall").FirstOrDefault() ?? "") is var wCode
                && CsiProMax.Model.ProgramForms.OverwriteTables("etabs", "shear_wall", wCode).FirstOrDefault() is { } pierTable
                && PierOnWall(modeler.Model) is var (pierName, pierStory) && !string.IsNullOrEmpty(pierName))
                ctx.Tool("define_table_rows", """{"table":""" + Q(pierTable) + ""","name":""" + Q(pierName) + ""","rows":[{"Story":""" + Q(pierStory) + ""","LLRF":"0.9"}]}""", null, "tool define_table_rows, a pier's shear wall design overwrite (View/Revise Pier Overwrites)");
// SAFE has no nonlinear hinges (Ahmed 2026-12-17: hidden on a SAFE model).
            if (!IsSafe(modeler))
            {
                        ctx.Tool("assign_frame_data", """{"objects":[""" + obj + """],"hinges":[{"at":0.05,"dof":"M3"},{"at":0.95,"dof":"M3"},{"at":0.5,"dof":""" + Q(modeler.Model.Target is "sap2000" or "safe" ? "V2" : "M3") + """}]}""", null, "tool assign_frame_data, auto hinges at both ends and a third at midspan (M3 in ETABS, whose ASCE 41-17 beam table has no V2)"); // ETABS itself
            ctx.Refused("assign_frame_data", """{"objects":[""" + obj + """],"hinges":[{"at":1.5,"dof":"M3"}]}""", "0 to 1", "tool assign_frame_data says no to a hinge beyond the member");
            ctx.Tool("property_definitions", """{"objects":[""" + obj + """]}""", a =>
                FieldContext.Expect(a["objects"]![0]!["hinges"]!.AsArray().Count == 3, "the beam does not show its 3 hinges: " + a["objects"]!.ToJsonString()), "tool property_definitions, the beam's hinges");
            }
            // Assign > Frame items the .e2k has no keyword for, as rows of ETABS's own tables (Ahmed 2026-11-26: every button).
            ctx.Tool("assign_frame_data", """{"objects":[""" + obj + """],"tables":{"Frame Assignments - Additional Mass":[{"AddedMass":"0.05"}],"Frame Assignments - Output Stations":[{"StationOpt":"Min Stations","MinStations":"7"}]}}""",
                // The beam as the model holds it now: a save into the program's own file takes the file's assignments in place of
                // the ones the step began with (every-command test on 00-base, 2026-12-14).
                _ => FieldContext.Expect(CsiProMax.Model.AssignTables.Row(modeler.Model.LineOn(beam.Label, beam.Story) ?? beam, "Frame Assignments - Additional Mass").GetValueOrDefault("AddedMass") == "0.05", "the beam's added mass is not kept"),
                "tool assign_frame_data, added mass and output stations by the program's assignment tables");
            ctx.Refused("assign_frame_data", """{"objects":[""" + obj + """],"tables":{"Frame Assignments - Additional Mass":[{"Mass":"1"}]}}""", "no field", "tool assign_frame_data says no to a field the table does not have");
        }
        var floor = modeler.Model.AreaAssigns.FirstOrDefault(x => modeler.Model.Area(x.Label)?.Kind == CsiProMax.Model.AreaKind.Floor);
        if (floor is not null)
        {
            ctx.Tool("assign_shell_data", """{"objects":[""" + Q(floor.Label + "@" + floor.Story) + """],"modifiers":{"M11MOD":0.25,"M22MOD":0.25}}""", null, "tool assign_shell_data, cracked slab modifiers");
            ctx.Tool("assign_shell_data", """{"objects":[""" + Q(floor.Label + "@" + floor.Story) + """],"tables":{"Area Assignments - Additional Mass":[{"AddedMass":"0.02"}]}}""", null, "tool assign_shell_data, added mass by the program's assignment table");
            // SAP2000's shell edge release (its own table, PR 207) and an auto edge constraint: SAP2000 resets an area's edge
            // constraints on every edge-release import, so the release goes in by the .s2k and the constraint after it (Ahmed
            // 2026-11-26: are they tested?). The SAP2000 part reads both back.
            ctx.Tool("assign_shell_data", """{"objects":[""" + Q(floor.Label + "@" + floor.Story) + """],"tables":{"Area Edge Release Assignments":[{"Edge":"1","ReleasedDOF":"Moment","StiffRot":"0"}],"Area Assignments - Auto Edge Constraints":[{"Constraint":"Yes"}]}}""",
                null, "tool assign_shell_data, a shell edge release and an auto edge constraint");
        }
        var support = modeler.Model.PointAssigns.FirstOrDefault(p => p.Restraint is not null);
        if (support is not null)
        {
            ctx.Tool("assign_joint_data", """{"objects":[""" + Q(support.Point + "@" + support.Story) + """],"spring":"CPM-PS"}""", null, "tool assign_joint_data, a spring under a support");
            ctx.Tool("assign_joint_data", """{"objects":[""" + Q(support.Point + "@" + support.Story) + """],"tables":{"Joint Assignments - Additional Mass":[{"MassXY":"1.5","MassZ":"0"}]}}""", null, "tool assign_joint_data, added mass by the program's assignment table");
            // SAP2000's joint panel zone (its own table, PR 207), at the top of the support's column. SAFE has no panel zones
            // (assign_joint_data refuses one there, Ahmed 2026-12-21), so a SAFE model leaves the step out.
            var above = modeler.Stories().Count > 1 ? modeler.Stories()[1].Name : support.Story;
            if (modeler.Model.Target != CsiProMax.Model.ProgramOptions.Safe)
                ctx.Tool("assign_joint_data", """{"objects":[""" + Q(support.Point + "@" + above) + """],"tables":{"Joint Panel Zone Assignments":[{"PZFrom":"Elastic","DoublerPl":"0","PZConnect":"Beams to Other Objects","AxesFrom":"Column"}]}}""",
                null, "tool assign_joint_data, a joint panel zone");
        }
        ctx.Tool("define_link", """{"name":"CPM-LINK","type":"RUBBER ISOLATOR","dofs":{"U1":{"stiffness":500000},"U2":{"stiffness":1000,"damping":20},"U3":{"stiffness":1000,"damping":20}}}""", null, "tool define_link, a rubber isolator");
        ctx.Refused("define_link", """{"name":"CPM-BAD","type":"SPRINGY","dofs":{"U1":{"stiffness":1}}}""", "link type", "tool define_link says no to a type the programs do not have");
        ctx.Tool("property_definitions", "{}", a =>
        {
            // Every frame section the model holds, the steel shapes above among them. On a model saved into ETABS's .EDB after
            // each change the shapes are not there when that save refused them by name (their own rows say so), and the
            // check asked for them all the same, failing for their refusal (every-command test, 2026-12-16).
            var shapes = ShapesOf(modeler.Model.Target);
            var listed = a["frame_sections"]!.AsArray().Select(s => s!["name"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
            var held = modeler.Model.FrameSections.Select(s => s.Name).ToList();
            FieldContext.Expect(held.All(listed.Contains) && shapes.Where(held.Contains).All(listed.Contains) && (modeler.Model.OpenedFrom is not null || shapes.All(held.Contains)),
                "the new sections are not all listed: missing " + string.Join(", ", held.Concat(shapes).Distinct().Where(x => !listed.Contains(x))));
            FieldContext.Expect(a["springs"]!.AsArray().Count >= 2, "the springs are not listed");
        });
    }

    /// <summary>Edit > Model Text: the safety net reads every section, takes a hand-written combination, and refuses text that breaks the model.</summary>
    private static void ModelText(FieldContext ctx, OfflineEtabs modeler)
    {
        ctx.Tool("model_text", "{}", a => FieldContext.Expect(a["sections"]!.AsArray().Any(s => s!["section"]!.GetValue<string>() == "LOAD CASES"), "LOAD CASES is not listed: " + a.ToJsonString()));
        var combos = "";
        ctx.Tool("model_text", """{"section":"LOAD COMBINATIONS"}""", a => combos = a["text"]?.GetValue<string>() ?? "", "tool model_text, one section");
        var text = (combos.Length > 0 ? combos + "\n" : "") + "  COMBO \"CPM-TXT\"  TYPE \"Linear Add\"\n  COMBO \"CPM-TXT\"  LOADCASE \"" + (modeler.Model.LoadCases.Find(c => c.Name.Equals("Dead", StringComparison.OrdinalIgnoreCase)) ?? modeler.Model.LoadCases.FirstOrDefault(c => !c.Name.Equals("Modal", StringComparison.OrdinalIgnoreCase)))?.Name + "\"  SF 1.4"; // the model's own case: Model-B has no Dead
        ctx.Tool("edit_model_text", """{"section":"LOAD COMBINATIONS","text":""" + Q(text) + "}", _ =>
            FieldContext.Expect(modeler.Combos().Contains("CPM-TXT"), "the combination written as text is not in the model"), "tool edit_model_text, a combination written by hand");
        ctx.Refused("edit_model_text", """{"section":"LINE CONNECTIVITIES","text":"  LINE \"B1\" BEAM \"no such point\""}""", "Nothing was changed", "tool edit_model_text says no to text that breaks the model");
    }

    /// <summary>The program's File > Export items: the .e2k in the Consistent Units form's units, the database tables as
    /// text and XML, and a geometry file the page made; each a copy, the open model's file and units untouched.</summary>
    private static void FileExports(FieldContext ctx, OfflineEtabs modeler)
    {
        var path = modeler.Path; var units = modeler.Model.Units.Length;
        var e2k = Path.Combine(ctx.Folder, "CPM export check.e2k");
        ctx.Tool("export_e2k", $$"""{"path":{{Q(e2k)}},"length":"mm","force":"N","temperature":"C"}""", a =>
        {
            FieldContext.Expect(File.Exists(e2k) && File.ReadLines(e2k).Any(l => l.Contains("\"mm\"", StringComparison.OrdinalIgnoreCase) && l.TrimStart().StartsWith("UNITS", StringComparison.OrdinalIgnoreCase)), "the .e2k was not written in N, mm: " + a.ToJsonString());
            FieldContext.Expect(modeler.Path == path && modeler.Model.Units.Length == units, "the export changed the open model's file or units");
        }, "tool export_e2k writes the .e2k in the units asked, the model unchanged");
        var txt = Path.Combine(ctx.Folder, "CPM export check tables.txt");
        ctx.Tool("export_tables_file", $$"""{"path":{{Q(txt)}},"format":"text"}""", a =>
            FieldContext.Expect(File.Exists(txt) && CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(txt)).Count == a["tables"]!.AsArray().Count, "the text file does not hold every table: " + a.ToJsonString()), "tool export_tables_file writes the tables as text");
        var xml = Path.Combine(ctx.Folder, "CPM export check tables.xml");
        ctx.Tool("export_tables_file", $$"""{"path":{{Q(xml)}},"format":"xml"}""", a =>
            FieldContext.Expect(File.Exists(xml) && System.Xml.Linq.XDocument.Load(xml).Root!.Elements("Table").Count() == a["tables"]!.AsArray().Count, "the XML file does not hold every table: " + a.ToJsonString()), "tool export_tables_file writes the tables as XML");
        var obj = Path.Combine(ctx.Folder, "CPM export check.obj");
        ctx.Tool("write_export_file", $$"""{"path":{{Q(obj)}},"text":"v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n"}""", a =>
            FieldContext.Expect(File.Exists(obj) && File.ReadAllText(obj).Contains("f 1 2 3", StringComparison.Ordinal), "the .obj was not written: " + a.ToJsonString()), "tool write_export_file writes the page's geometry file");
        ctx.Refused("write_export_file", $$"""{"path":{{Q(Path.Combine(ctx.Folder, "CPM export check.exe"))}},"text":"x"}""", "writes only", "tool write_export_file says no to a file type it does not write");
        // File > Capture Picture, Project Information, Comments and Log, Show Input/Output Text Files (ETABS 23.2 pictures
        // 30-35, BL-BQ, 2026-12-14): the picture written as given, the project information and log kept with the model and
        // read back, put back as they were, and the model's text file shown.
        var bmp = Path.Combine(ctx.Folder, "CPM capture check.bmp");
        ctx.Tool("write_picture_file", $$"""{"path":{{Q(bmp)}},"base64":"Qk0AAA=="}""", a =>
            FieldContext.Expect(File.Exists(bmp) && File.ReadAllBytes(bmp).Length == 4, "the picture was not written: " + a.ToJsonString()), "tool write_picture_file writes the captured picture");
        ctx.Refused("write_picture_file", $$"""{"path":{{Q(Path.Combine(ctx.Folder, "CPM capture check.exe"))}},"base64":"AA=="}""", "writes only", "tool write_picture_file says no to a file type it does not write");
        var info = ProjectInformation.Read(modeler.Model); var log = ProjectInformation.Log(modeler.Model);
        ctx.Tool("set_project_information", """{"fields":{"Client Name":"CPM client","CompanyName":"CPM company"}}""", _ => { });
        ctx.Tool("project_information", "{}", a => FieldContext.Expect(a["fields"]!.AsArray().Any(f => f!["key"]!.GetValue<string>() == "ClientName" && f["value"]!.GetValue<string>() == "CPM client")
            && CsiProMax.E2k.E2kWriter.Write(modeler.Model).Contains("COMPANYNAME  \"CPM company\"", StringComparison.Ordinal), "the project information did not read back: " + a.ToJsonString()), "tool project_information reads back what set_project_information wrote");
        ctx.Tool("set_comments_and_log", """{"text":"CPM log check"}""", a => FieldContext.Expect(a["log"]?.GetValue<string>() == "CPM log check", "the log did not read back: " + a.ToJsonString()), "tool set_comments_and_log keeps the log with the model");
        ctx.Tool("set_project_information", $$$"""{"fields":{"ClientName":{{{Q(info["ClientName"])}}},"CompanyName":{{{Q(info["CompanyName"])}}}}}""", _ => { }, "tool set_project_information puts the fields back");
        ctx.Tool("set_comments_and_log", $$"""{"text":{{Q(log)}}}""", _ => { }, "tool set_comments_and_log puts the log back");
        ctx.Tool("read_text_file", $$"""{"path":{{Q(e2k)}}}""", a => FieldContext.Expect(a["text"]!.GetValue<string>().Contains("$ END OF MODEL FILE", StringComparison.Ordinal), "the .e2k text was not given"), "tool read_text_file shows the model's text file");
        // File > Import > .DXF/.DWG File of Architectural Plan: a drawing of one line on one layer, read for the background of the views.
        var planDxf = Path.Combine(ctx.Folder, "CPM architectural plan check.dxf");
        File.WriteAllText(planDxf, string.Join("\n", "0", "SECTION", "2", "ENTITIES", "0", "LINE", "8", "WALLS", "10", "0", "20", "0", "11", "6000", "21", "0", "0", "ENDSEC", "0", "EOF", ""));
        ctx.Tool("read_plan_drawing", $$"""{"path":{{Q(planDxf)}}}""", a => FieldContext.Expect(a["layers"]!.AsArray().Count == 1 && a["paths"]!.AsArray().Count == 1,
            "the plan's one line was not read: " + a.ToJsonString()), "tool read_plan_drawing reads an architectural plan");
        // Engine Commands > Checklist: a model in no file of the program yet says so; one in a file lists its steps (Ahmed 2026-12-31).
        ctx.Tool("program_checklist", "{}", a => FieldContext.Expect(a["steps"] is JsonArray && a["note"]!.GetValue<string>().Length > 0,
            "the checklist gave no steps and no note: " + a.ToJsonString()), "tool program_checklist lists what the program's file does not take");
        // File > Create Report: Export Report to Word, and the report's XML contents file written and read back.
        var docx = Path.Combine(ctx.Folder, "CPM export check report.docx");
        ctx.Tool("write_report_file", $$"""{"path":{{Q(docx)}},"format":"word","title":"Project Report","content":"# 1 Structure Data\n\n| Story | Height |\n| --- | --- |\n| Story1 | 3 |"}""", a =>
            FieldContext.Expect(File.Exists(docx) && new FileInfo(docx).Length > 1000, "the Word file was not written: " + a.ToJsonString()), "tool write_report_file writes the report to Word");
        var contents = Path.Combine(ctx.Folder, "CPM export check report.xml");
        ctx.Tool("write_report_file", $$"""{"path":{{Q(contents)}},"format":"xml","content":"<ReportContents Name=\"User Report 1\"><Item Name=\"Definitions/Loads/Load Patterns\" Include=\"Yes\"/></ReportContents>"}""", a =>
            FieldContext.Expect(File.Exists(contents), "the contents file was not written: " + a.ToJsonString()), "tool write_report_file writes the report's XML contents file");
        ctx.Tool("read_report_contents", $$"""{"path":{{Q(contents)}}}""", a =>
            FieldContext.Expect((a["text"]?.GetValue<string>() ?? "").Contains("User Report 1", StringComparison.Ordinal), "the contents file did not read back: " + a.ToJsonString()), "tool read_report_contents reads the contents file back");
    }

    private static void Tables(FieldContext ctx, OfflineEtabs modeler)
    {
        ctx.Tool("model_tables", "{}", a => FieldContext.Expect(a["tables"]!.AsArray().Any(t => t!["name"]!.GetValue<string>() == "Frame Assignments - Section Properties" && t["rows"]!.GetValue<int>() == modeler.Model.LineAssigns.Count),
            "the table list does not count the model's frames: " + a.ToJsonString()));
        var before = CsiProMax.Model.ModelFile.ToJson(modeler.Model);
        string? saved = null;
        ctx.Tool("export_tables_excel", $$"""{"name":"CPM field test tables","folder":{{Q(ctx.Folder)}}}""", a =>
        {
            saved = a["saved"]?.GetValue<string>();
            FieldContext.Expect(saved is not null && File.Exists(saved), "the workbook was not written: " + a.ToJsonString());
            // Every model table, and on a model read from a program's file the program's own tables it keeps too (ExtraTables):
            // counted exactly, those made the check fail on SAP2000's .SDB (0.4.113 SAP2000 report bug 8, Ehab 2026-12-07).
            var written = a["tables"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = CsiProMax.CsiTables.ModelTables.Names.Where(n => !written.Contains(n)).ToList();
            FieldContext.Expect(missing.Count == 0, "not every table went to the workbook: " + string.Join(", ", missing));
        }, "tool export_tables_excel writes the model's tables");
        if (saved is not null)
            ctx.Tool("import_tables_excel", $$"""{"path":{{Q(saved)}}}""", a =>
            {
                FieldContext.Expect(a["read"]!.AsArray().Count >= CsiProMax.CsiTables.ModelTables.Names.Length, "not every table was read back: " + a.ToJsonString());
                var after = CsiProMax.Model.ModelFile.ToJson(modeler.Model);
                // The first lines that differ, whitespace aside, so the report says what changed.
                static string[] Lines(string text) => text.Split('\n').Select(l => l.Trim()).ToArray();
                var (b, f) = (Lines(before), Lines(after));
                var line = 0;
                while (line < Math.Min(b.Length, f.Length) && b[line] == f[line]) line++;
                FieldContext.Expect(after == before, $"the workbook read back did not give the same model: {b.ElementAtOrDefault(line)} became {f.ElementAtOrDefault(line)}, near {string.Join(" ", b.Skip(Math.Max(0, line - 8)).Take(8))}");
            }, "tool import_tables_excel reads the workbook back into the same model");
        // File > Import > Database Tables in Excel through the Import Tabular Database form (Add to Existing Model): with
        // the Import Options set to keep what the model has, the model's own tables change nothing (pictures 40-45).
        if (saved is not null)
        {
            var kept = CsiProMax.Model.ModelFile.ToJson(modeler.Model);
            ctx.Tool("import_tables_file", $$$"""{"path":{{{Q(saved)}}},"mode":"add","options":{"objects_same_name":"ignore","other_same_name":"ignore","joints_same_location":"ignore","objects_same_location":"ignore"}}""", a =>
                FieldContext.Expect(a["mode"]?.GetValue<string>() == "Add to Existing Model" && CsiProMax.Model.ModelFile.ToJson(modeler.Model) == kept,
                    "adding the model's own tables, ignoring what it has, changed the model: " + a.ToJsonString()),
                "tool import_tables_file adds the model's own tables to it and, ignoring what it has, changes nothing");
        }
        ctx.Tool("export_tables_excel", $$"""{"name":"CPM field test SAP2000 tables","folder":{{Q(ctx.Folder)}},"format":"sap2000"}""", a =>
        {
            var path = a["saved"]?.GetValue<string>();
            FieldContext.Expect(path is not null && TableTools.Read(path).Exists(t => t.Name == "Joint Coordinates" && t.Rows.Count > 0), "SAP2000's joint table is not in the workbook");
        }, "tool export_tables_excel writes SAP2000's own tables");
        ctx.Refused("import_tables_excel", $$"""{"path":{{Q(Path.Combine(ctx.Folder, "no such workbook.xlsx"))}}}""", "There is no file", "tool import_tables_excel refuses a file that is not there");
    }

    private static void Same(FieldContext ctx, JsonNode answer, string what) =>
        FieldContext.Expect(Int(answer["stories"]) == ctx.Written.Stories && Int(answer["frames"]) == ctx.Written.Frames && Int(answer["areas"]) == ctx.Written.Areas,
            $"{what} was written with {ctx.Written.Stories} stories, {ctx.Written.Frames} frames and {ctx.Written.Areas} areas, and read back with {answer["stories"]}, {answer["frames"]} and {answer["areas"]}");

    /// <summary>
    /// The Modeler's own file has one extension per program (Ahmed 2026-11-27): each program's model saves its own
    /// (.cpme, .cpms, .cpmf), a file saved before that (.cpm) still opens with its program and the next save writes the
    /// new extension beside it without removing the old file, and a file of another program than the window's is
    /// recognised before anything is replaced. Each save is under a name of its own, so the scratch model's files stay.
    /// </summary>
    private static void FileTypes(FieldContext ctx, OfflineEtabs modeler)
    {
        var folder = Q(ctx.Folder);
        var was = modeler.Model.Target;
        var own = new Dictionary<string, string>();
        foreach (var key in CsiProMax.Model.StructuralModel.Targets)
        {
            var ext = CsiProMax.Model.ModelFile.ExtensionFor(key);
            ctx.Tool("set_model_program", $$"""{"program":{{Q(key)}}}""", step: $"tool set_model_program makes the model for {CsiProMax.Model.StructuralModel.TargetName(key)}");
            ctx.Tool("save_model_as", $$"""{"name":{{Q(ModelName + " " + key)}},"folder":{{folder}}}""", a =>
            {
                var file = a["modeler_file"]!.GetValue<string>();
                FieldContext.Expect(file.EndsWith(ext, StringComparison.OrdinalIgnoreCase) && File.Exists(file), $"the {CsiProMax.Model.StructuralModel.TargetName(key)} model's own file is {file}, not a {ext} that was written");
                foreach (var other in CsiProMax.Model.ModelFile.Extensions.Where(x => x != ext))
                    FieldContext.Expect(!File.Exists(Path.ChangeExtension(file, other)), $"a {other} was written beside the {ext} too");
                own[key] = file;
            }, $"tool save_model_as writes a {CsiProMax.Model.StructuralModel.TargetName(key)} model as {ext}");
            if (own.TryGetValue(key, out var saved))
                ctx.Tool("open_model_file", $$"""{"path":{{Q(saved)}}}""", a =>
                {
                    Same(ctx, a, "the " + ext);
                    FieldContext.Expect(modeler.Model.Target == key, $"the {ext} opened as a model for {modeler.Model.Target}");
                }, $"tool open_model_file opens the {ext} for {CsiProMax.Model.StructuralModel.TargetName(key)}");
        }

        // An old .cpm, of SAP2000, written as the versions before wrote it.
        var old = Path.Combine(ctx.Folder, ModelName + " old" + CsiProMax.Model.ModelFile.Legacy);
        ctx.Step("write a Modeler file of the old kind (.cpm) for SAP2000", () =>
        {
            var m = CsiProMax.Model.ModelFile.FromJson(CsiProMax.Model.ModelFile.ToJson(modeler.Model));
            m.Target = "sap2000";
            CsiProMax.Model.ModelFile.Save(m, old);
        });
        if (File.Exists(old))
        {
            ctx.Tool("open_model_file", $$"""{"path":{{Q(old)}}}""", a =>
            {
                Same(ctx, a, "the old .cpm");
                FieldContext.Expect(modeler.Model.Target == "sap2000", $"the old .cpm of a SAP2000 model opened for {modeler.Model.Target}");
            }, "tool open_model_file opens an old .cpm, for the program it holds");
            // SAP2000's saved model settings (.sdbi): the list as it is on this PC, and nothing written to its folder.
            ctx.Tool("list_model_settings", "{}", a => FieldContext.Expect(a["settings"] is System.Text.Json.Nodes.JsonArray && a["folder"] is not null, "no list of settings: " + a.ToJsonString()));
            ctx.Refused("save_model_settings", """{"name":"a/b"}""", "cannot be a file's name", "tool save_model_settings says no to a name no file can have");
            // SAP2000's table formats file: one written into the test's folder, and read back.
            var formats = Path.Combine(ctx.Folder, "CPM formats.fmt");
            ctx.Tool("save_table_formats", $$"""{"path":{{Q(formats)}},"tables":[{"name":"CPM table","fields":[{"name":"Joint"},{"name":"U1","number":true}],"format":{"hide":["U1"],"where":"Joint > 1"} }]}""", a => FieldContext.Expect(File.Exists(formats) && a["not_kept"] is null, "the table formats file was not written: " + a.ToJsonString()));
            ctx.Tool("read_table_formats", $$"""{"path":{{Q(formats)}},"tables":["CPM table"]}""", a => FieldContext.Expect((string?)a["tables"]?["CPM table"]?["where"] == "Joint > 1" && (string?)a["tables"]!["CPM table"]!["hide"]![0] == "U1", "the table formats came back otherwise: " + a.ToJsonString()));
            ctx.Tool("save_model", "{}", _ =>
            {
                var now = Path.ChangeExtension(old, CsiProMax.Model.ModelFile.Sap2000);
                FieldContext.Expect(File.Exists(now), "saving the model opened from the old .cpm did not write a .cpms beside it");
                FieldContext.Expect(File.Exists(old), "the old .cpm was removed by the save");
            }, "tool save_model writes the new .cpms beside the old .cpm, and keeps the old file");
        }

        // A SAP2000 file in a window that works in ETABS: recognised, nothing replaced until the person chooses.
        if (own.TryGetValue("sap2000", out var sap) && own.TryGetValue("etabs", out var etabsFile))
        {
            ctx.Tool("open_model_file", $$"""{"path":{{Q(etabsFile)}}}""", step: "tool open_model_file opens the ETABS model again"); // ETABS itself
            var revision = modeler.Revision;
            ctx.Tool("open_model_file", $$"""{"path":{{Q(sap)}},"for_program":"etabs"}""", a =>
            {
                FieldContext.Expect(a["needs_choice"]?.GetValue<bool>() == true && a["file_program"]?.GetValue<string>() == "SAP2000", "a SAP2000 file was not recognised in an ETABS window: " + a.ToJsonString()); // ETABS itself
                FieldContext.Expect(modeler.Revision == revision && modeler.Model.Target == "etabs", "the model was replaced before the person chose");
            }, "tool open_model_file recognises a SAP2000 file in an ETABS window and asks first"); // ETABS itself
            ctx.Tool("open_model_file", $$"""{"path":{{Q(sap)}},"for_program":"etabs","convert":true}""", a =>
            {
                Same(ctx, a, "the .cpms");
                FieldContext.Expect(modeler.Model.Target == "etabs" && a["converted_from"]?.GetValue<string>() == "SAP2000", "the SAP2000 file was not converted to an ETABS model: " + a.ToJsonString()); // ETABS itself
            }, "tool open_model_file converts it to ETABS when the person says so"); // ETABS itself
            ctx.Tool("open_model_file", $$"""{"path":{{Q(sap)}},"for_program":"etabs","convert":false}""", a =>
                FieldContext.Expect(modeler.Model.Target == "sap2000", "the SAP2000 file did not keep its program"), "tool open_model_file keeps the file's own program when the person says so");
        }
        ctx.Tool("set_model_program", $$"""{"program":{{Q(was.Length > 0 ? was : "etabs")}}}""", step: "tool set_model_program puts the model's program back");
    }

    /// <summary>The value of a load as the Modeler keeps it (the number after FVAL); 0 when it has none.</summary>
    private static double Fval(CsiProMax.Model.ObjectLoad load) =>
        CsiProMax.E2k.E2kText.TryNumber(CsiProMax.E2k.E2kText.Value(load.Tokens, "FVAL"), out var value) ? value : 0;

    // Two .e2k texts the same but for the line with the time they were written.
    private static bool Same(string a, string b)
    {
        static string Body(string t) => string.Join("\n", t.Split('\n').Where(l => !l.StartsWith("$ File", StringComparison.Ordinal)));
        return Body(a) == Body(b);
    }
}
