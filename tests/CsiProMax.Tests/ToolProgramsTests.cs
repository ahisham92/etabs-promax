using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>
/// Options a program does not have are hidden on that program's model (Ahmed 2026-12-06): the chat's tool list, the
/// field steps and the SAP2000 button test follow ToolPrograms, and a hidden tool called anyway answers with the
/// program's own refusal before it reads its input. (every-command test 2026-12-06)
/// </summary>
static class ToolProgramsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static OfflineEtabs Model(string target)
    {
        var m = ModelEdit.New("t");
        m.AddStory("Story1", 3);
        m.Target = target;
        return new OfflineEtabs(m);
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("tool programs: each listed tool is a Modeler tool, and on a program it is not in it says so in that program's words, whatever its input", () =>
        {
            foreach (var tool in ToolPrograms.Listed)
            {
                Check(HandModel.Tools.ContainsKey(tool), "not a Modeler tool: " + tool);
                foreach (var target in StructuralModel.Targets)
                {
                    var link = Model(target);
                    if (ToolPrograms.Has(target, tool)) { Check(ToolPrograms.Refusal(tool, target) is null, $"{tool} refused on {target}"); continue; }
                    var before = ModelFile.ToJson(link.Model);
                    try { HandModel.Tools[tool].Invoke(JsonDocument.Parse("{}").RootElement, link); throw new Exception($"{tool} went through on a {target} model"); }
                    catch (ToolInputException ex)
                    {
                        Check(ex.Message.StartsWith(StructuralModel.TargetName(target) + " has no ", StringComparison.Ordinal), $"{tool} on {target}: {ex.Message}");
                    }
                    Check(ModelFile.ToJson(link.Model) == before, $"{tool} changed the {target} model while it refused");
                }
            }
        });

        yield return ("tool programs: the known ETABS-only items are hidden on a SAP2000 model, SAP2000's own on an ETABS model, and the ones SAP2000 may have stay", () =>
        {
            string[] etabsOnly = ["add_wall_openings", "define_pier_spandrel", "assign_pier_spandrel_data", "set_developed_elevation", "set_reference_geometry", "add_wall_stack",
                "auto_draw_cladding", "detailing_rules", "set_detailing_rules", "define_pdelta", "set_live_load_reduction", "define_spring", "add_dimension_lines", "delete_dimension_lines", "set_connection_preferences"];
            foreach (var t in etabsOnly) Check(!ToolPrograms.Has(ProgramOptions.Sap2000, t) && ToolPrograms.Has(ProgramOptions.Etabs, t), t + " is not hidden on SAP2000 only");
            foreach (var t in new[] { "define_constraint", "assign_joint_constraint", "define_lane", "define_vehicle", "define_vehicle_class", "define_moving_case",
                "add_solids_between_areas", "convert_areas_to_solids", "extrude_areas_to_solids", "extrude_along_path", "switch_solid_faces", "divide_solids", "merge_duplicates", "set_cable_tendon_shape",
                "draw_sap_foundation", "sap_foundation_properties", "assign_sap_object_data" })
                Check(!ToolPrograms.Has(ProgramOptions.Etabs, t) && ToolPrograms.Has(ProgramOptions.Sap2000, t), t + " is not SAP2000's own");
            // SAP2000 26.3 has curved frames and Quick Draw Area of its own (PC 2026-12-06): not hidden. Its links are drawn with
            // draw_sap_object, so ETABS's add_links, assign_links and edit_links are hidden there (2026-12-14).
            foreach (var t in new[] { "add_links", "assign_links", "edit_links" }) Check(!ToolPrograms.Has(ProgramOptions.Sap2000, t), t + " is offered on SAP2000");
            foreach (var t in new[] { "set_curve", "quick_area_around_point", "define_table_rows" })
                Check(ToolPrograms.Has(ProgramOptions.Sap2000, t), t + " was hidden on SAP2000");
            Check(ToolPrograms.Has("", "add_wall_openings") && !ToolPrograms.Has("", "define_constraint"), "a model with no program set is an ETABS model");
        });

        yield return ("tool programs: the every-option case lists hold no case of a tool hidden on that program (Ahmed 2026-12-17: hidden items are not built or tested)", () =>
        {
            foreach (var p in new[] { ProgramOptions.Etabs, ProgramOptions.Sap2000, ProgramOptions.Safe })
            {
                var hidden = EngineCases.Read(p).Select(c => c.Name.Split(' ')[0]).Where(t => !ToolPrograms.Has(p, t)).Distinct().ToList();
                Check(hidden.Count == 0, $"{p}: cases of hidden tools: {string.Join(", ", hidden)}");
            }
            // SAFE has ETABS's curved objects (2027-01-02) and none of its own Draw items; SAP2000 keeps its curved frames.
            Check(ToolPrograms.Has(ProgramOptions.Safe, "set_curve") && ToolPrograms.Has(ProgramOptions.Sap2000, "set_curve") && !ToolPrograms.Has(ProgramOptions.Safe, "etabs_objects") && !ToolPrograms.Has(ProgramOptions.Sap2000, "etabs_objects"), "set_curve / etabs_objects");
        });

        yield return ("tool programs: the chat's list follows the open model's program, and a call that changes it asks the chat to list again", () =>
        {
            var all = HandModel.Tools.Values.Select(t => new CsiProMax.Bridge.ConnectorTools.Def(t.Name, t.Description, JsonDocument.Parse(t.Schema).RootElement.Clone())).ToList();
            var sap = CsiProMax.Bridge.ChatMcp.Shown(all, ProgramOptions.Sap2000).Select(t => t.Name).ToHashSet();
            var etabs = CsiProMax.Bridge.ChatMcp.Shown(all, ProgramOptions.Etabs).Select(t => t.Name).ToHashSet();
            Check(!sap.Contains("add_wall_openings") && !sap.Contains("define_pier_spandrel") && sap.Contains("define_constraint"), "SAP2000's list");
            Check(etabs.Contains("add_wall_openings") && !etabs.Contains("define_constraint"), "ETABS's list");
            Check(all.Count - sap.Count == ToolPrograms.Listed.Count(t => !ToolPrograms.Has(ProgramOptions.Sap2000, t)), "SAP2000's list hides more than the table says");

            var target = ProgramOptions.Etabs;
            var endpoint = new CsiProMax.Bridge.McpEndpoint("t", "1", () => "", _ => CsiProMax.Bridge.ChatMcp.Shown(all, target).ToList(),
                (_, name, _, _) => { if (name == "set_model_program") target = ProgramOptions.Sap2000; return Task.FromResult(new CsiProMax.Bridge.ConnectorResult("{}", false)); },
                () => target);
            var session = new CsiProMax.Bridge.McpSession("s", null, null);
            CsiProMax.Bridge.McpEndpoint.Outcome Call(string name) =>
                endpoint.HandleAsync(JsonDocument.Parse("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"" + name + "\",\"arguments\":{}}}").RootElement, session, CancellationToken.None).GetAwaiter().GetResult();
            Check(!Call("list_frames").ListChanged, "a call that keeps the program asked for a new list");
            Check(Call("set_model_program").ListChanged, "a call that changed the program did not ask for a new list");
            var listed = endpoint.HandleAsync(JsonDocument.Parse("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""").RootElement, session, CancellationToken.None).GetAwaiter().GetResult().Response;
            Check(!listed.Contains("\"add_wall_openings\"", StringComparison.Ordinal) && listed.Contains("\"define_constraint\"", StringComparison.Ordinal), "the list after the change is not SAP2000's");
        });

        yield return ("tool programs: the field steps leave out a tool hidden on the model's program, and still call one it has", () =>
        {
            var link = Model(ProgramOptions.Sap2000);
            var ctx = new FieldContext(CsiProgram.Sap2000, Path.GetTempPath(), link);
            ctx.Offer(HandModel.Tools.Values);
            ctx.Section("hide");
            Check(ctx.Tool("add_wall_openings", """{"openings":[{"wall":"W1@Story1","from":1,"sill":0.5,"width":1,"height":1}]}""") is null, "a hidden tool gave an answer");
            ctx.Refused("define_spring", """{"kind":"line","name":"X","values":{"UX":5}}""", "not 'UX'");
            ctx.Refused("define_pdelta", """{"method":"non-iterative"}""", "SAP2000 has no P-Delta");
            ctx.Tool("define_constraint", """{"name":"C1","type":"Body"}""");
            var steps = ctx.Steps.Where(s => s.Section == "hide").ToList();
            Check(steps.All(s => s.Ok), string.Join(" | ", steps.Select(s => s.Name + ": " + s.Detail)));
            Check(steps[0].Detail.Contains("hidden in SAP2000", StringComparison.Ordinal) && steps[1].Detail.Contains("hidden in SAP2000", StringComparison.Ordinal), "the hidden tools were called");
            Check(steps[2].Detail.Contains("refused as it should", StringComparison.Ordinal), "the program's own refusal was not called: " + steps[2].Detail);
            Check(!ctx.NotRun.Contains("add_wall_openings") && !ctx.NotRun.Contains("define_spring"), "a hidden tool counts as not covered");
            Check(link.Model.Areas.Count == 0, "the hidden tool changed the model");
        });
    }
}
