using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// Modelling by hand in the Modeler's 3D window: its menus, forms and drawing clicks call the very tools the chat
/// calls (so a model built by hand and one built in the chat are the same thing, and either can carry on the other's
/// work), plus undo and redo of the hand edits. It runs on the Modeler's model only; it never reaches a CSI program.
/// </summary>
public static class HandModel
{
    /// <summary>The tools the window may call: the Modeler's model tools. No code, no files outside the model.</summary>
    public static IReadOnlyDictionary<string, Tool> Tools { get; } =
        EtabsTools.All.Concat(ModelerTools.All).Concat(ProgramTools.Modeler).Concat(HandTools.All).Concat(TowerTools.All).Concat(TableTools.All).Concat(LateralTools.All).Concat(CaseTools.All).Concat(ModelTextTools.All).Concat(PropertyTools.All).Concat(StructureTools.All).Concat(ExtraTools.All).Concat(EditTools.All).Concat(DefineTools.All).Concat(EtabsDefineTools.All).Concat(EtabsDesignTools.All).Concat(DetailingTools.All).Concat(EtabsObjectTools.All)
            .Where(t => t.Name is not ("run_analysis" or "run_design"))
            .GroupBy(t => t.Name).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

    private static OfflineEtabs? _of;

    /// <summary>Forgets the undo history of the model behind the window (tests).</summary>
    public static void Reset() { _of?.History.Clear(); _of = null; }

    /// <summary>The window's request, as JSON: {"tool":name,"args":{...}}, or {"undo":true}, or {"redo":true} (or how many steps: {"undo":3}), or
    /// {"start_program":"etabs"|"sap2000"|"safe"}.</summary>
    public static JsonObject Handle(ICsiLink link, JsonElement request)
    {
        if (link is not OfflineEtabs model)
            return Answer(false, "Modelling by hand is in the Modeler (no CSI program behind it). In ETABS, use ETABS's own commands.", null); // ETABS itself
        _of = model;
        (string, int, int)? Labels(string kind) => model.Model.Target == ProgramOptions.Sap2000 && request.TryGetProperty("labels", out var l) && l.ValueKind == JsonValueKind.Object && l.TryGetProperty(kind, out var k) && k.ValueKind == JsonValueKind.Object
            ? (k.Text("prefix"), k.Whole("next", 1), k.Whole("inc", 1)) : null;
        ModelEdit.NewLabels(Labels("frame"), Labels("area"));
        try { return Do(model, request); }
        finally { ModelEdit.NewLabels(null, null); }
    }

    /// <summary>
    /// The usual changes made on a small model of its own that nobody sees, once the page is open: the first edit of a session then
    /// takes no longer than the next ones (0.7 s against 0.3 s on a tower, Ahmed 2026-12-31). The engineer's model is not touched.
    /// </summary>
    internal static void WarmUp(string program)
    {
        // A small one many times over, then one whose lists are long enough to be compared in pieces side by side, as a tower's are.
        Run([6, 6], 2, 40);
        Run(Enumerable.Repeat(6.0, 20).ToArray(), 8, 6);

        void Run(double[] bays, int stories, int times)
        {
            var model = new OfflineEtabs(Templates.ConcreteFrame("Warm-up", bays, bays, stories, 3)); model.Model.Target = program;
            var view = new LiveView(model);
            var sections = model.FrameSections();
            int at = model.Revision;
            void Step(object request)
            {
                Do(model, JsonSerializer.SerializeToElement(request)).ToJsonString();
                view.Answer(model, $"rev={at}&late={at}"); at = model.Revision;
            }
            var name = model.Frames()[0].Name;
            for (var i = 0; i < times; i++)
            {
                Step(new { tool = "set_section", args = new { frames = new[] { name }, section = sections[i % sections.Count] } });
                Step(new { undo = true }); Step(new { redo = true });
                Step(new { tool = "delete_objects", args = new { frames = new[] { name } } });
                Step(new { undo = true });
            }
        }
    }

    private static JsonObject Do(OfflineEtabs model, JsonElement request)
    {
        // The lists of the Undo and Redo buttons, after a change that did not come from this page (the chat).
        if (request.TryGetProperty("steps", out _)) return Answer(true, null, model);
        if (Steps(request, "undo") is > 0 and var u) return Go(model, true, u);
        if (Steps(request, "redo") is > 0 and var r) return Go(model, false, r);
        // The program the Engine works in, chosen when it starts with no file: the new, empty model is made for it. It is
        // no change to undo or to save, as choosing the program at the start of a CSI program is not.
        if (request.TryGetProperty("start_program", out var sp) && sp.ValueKind == JsonValueKind.String)
        {
            if (!StructuralModel.Targets.Contains(sp.GetString())) return Answer(false, "The program is ETABS, SAP2000 or SAFE.", model); // ETABS itself
            model.StartFor(sp.GetString()!);
            return Answer(true, null, model);
        }
        // The page's workspace (its windows as the engineer left them), kept in the model's own file: {"workspace":{...}}
        // hands it over before a save; {"workspace":true} asks for the one the open model's file kept. Neither changes
        // the model.
        if (request.TryGetProperty("workspace", out var ws))
        {
            if (ws.ValueKind == JsonValueKind.Object) { model.Workspace = JsonNode.Parse(ws.GetRawText()); return Answer(true, null, model); }
            model.Workspace ??= ModelFile.ReadWorkspaceFor(model.Path);
            var kept = Answer(true, null, model);
            kept["workspace"] = model.Workspace?.DeepClone();
            return kept;
        }
        var name = request.TryGetProperty("tool", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : "";
        if (!Tools.TryGetValue(name, out var tool)) return Answer(false, $"There is no Modeler command named '{name}'.", model);
        var args = request.TryGetProperty("args", out var a) && a.ValueKind == JsonValueKind.Object ? a.Clone() : JsonDocument.Parse("{}").RootElement.Clone();
        JsonNode result;
        // {"join":true}: the page finishes what it drew (pinned ends, an offset), so one Undo takes back both (F44, 2027-01-02).
        model.JoinStep = request.TryGetProperty("join", out var jn) && jn.ValueKind == JsonValueKind.True;
        try { result = tool.Invoke(args, model); }
        catch (Exception ex) when (ex is ToolInputException or EtabsException or InvalidOperationException or FormatException or KeyNotFoundException or ArgumentException or IndexOutOfRangeException)
        {
            return Answer(false, ex.Message, model);
        }
        finally { model.JoinStep = false; }
        var answer = Answer(true, null, model);
        answer["result"] = result;
        return answer;
    }

    internal static string Describe(Tool tool, JsonElement args)
    {
        try { return tool.Summary?.Invoke(args) ?? tool.Name.Replace('_', ' '); }
        catch (Exception) { return tool.Name.Replace('_', ' '); }
    }

    private static int Steps(JsonElement request, string key) => !request.TryGetProperty(key, out var v) ? 0
        : v.ValueKind == JsonValueKind.True ? 1 : v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 0;

    /// <summary>One step, or as many as the drop-down list of the Undo or Redo button was pointed down to.</summary>
    private static JsonObject Go(OfflineEtabs model, bool back, int steps)
    {
        var verb = back ? "Undo" : "Redo";
        var did = model.GoSteps(back, steps);
        if (did.Count == 0) return Answer(false, $"Nothing to {verb.ToLowerInvariant()}.", model);
        var answer = Answer(true, null, model);
        answer["did"] = verb + ": " + (did.Count == 1 ? did[0] : $"{did.Count} steps, the last {did[^1]}");
        return answer;
    }

    private static JsonObject Answer(bool ok, string? error, OfflineEtabs? model)
    {
        var o = new JsonObject { ["ok"] = ok };
        if (error is not null) o["error"] = error;
        if (model is not null)
        {
            o["rev"] = model.Revision;
            var (undos, redos) = (model.History.Undos, model.History.Redos);
            o["undo"] = undos.FirstOrDefault();
            o["redo"] = redos.FirstOrDefault();
            // The buttons' lists, the next step first.
            o["undo_list"] = new JsonArray(undos.Select(x => (JsonNode)x).ToArray());
            o["redo_list"] = new JsonArray(redos.Select(x => (JsonNode)x).ToArray());
            o["saved"] = !model.Unsaved;
            // The file Save writes: the program's own file (.EDB, .SDB, .FDB) the model was opened from or saved as, so
            // Save goes into it rather than asking Save As for a text file (Ahmed 2026-12-07).
            o["file"] = model.FilePath;
            // A file our own clean-up left wrong and that was put right on opening: the page says it in a box until it is saved (2027-01-01).
            if (model.Model.OpenedFrom?.Mended is { } mended) o["mended"] = mended;
            // The Engine started with no file asks which program to work in, once the page is up.
            if (model.ChooseProgram) o["choose_program"] = true;
        }
        return o;
    }
}
