using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>
/// The Modeler's workspace (its windows as the engineer left them: theme, view windows, panels) kept in the model's own
/// file at each save, and handed back to the page when the model opens, from that file or from the one beside an .e2k
/// (the user's ask, 2026-11-28).
/// </summary>
static class WorkspaceFileTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static JsonObject Ask(OfflineEtabs link, JsonObject request) => HandModel.Handle(link, JsonDocument.Parse(request.ToJsonString()).RootElement);

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("file types: a save keeps the Modeler's windows in the model's own file, and opening the model or its .e2k gives them back", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-workspace-" + Guid.NewGuid().ToString("N"));
            try
            {
                HandModel.Reset();
                var link = new OfflineEtabs(Templates.ConcreteFrame("Workspace", [6], [5], 2, 3.2));
                var ws = JsonNode.Parse("""{"v":1,"theme":"dark","layout":2,"panes":[{"mode":"plan","story":"Story2"},{"mode":"3d"}],"panels":{"explorer":false,"side":true}}""")!;
                var revision = link.Revision;
                Check(Ask(link, new JsonObject { ["workspace"] = ws.DeepClone() })["ok"]!.GetValue<bool>(), "the page's windows are taken");
                Check(link.Revision == revision, "handing the windows over is no change to the model");

                var e2k = link.SaveAs(Path.Combine(folder, "Workspace.e2k"));
                var own = ModelFile.PathFor(e2k, link.Model.Target);
                Check(JsonNode.DeepEquals(ModelFile.ReadWorkspaceFor(own), ws), "the model's own file keeps the windows");
                Check(JsonNode.DeepEquals(ModelFile.ReadWorkspaceFor(e2k), ws), "the .e2k finds them in the model file beside it");
                Check(ModelFile.Load(own).Stories.Count == link.Model.Stories.Count, "the model file still opens as the model");

                // Another window opens the .e2k: the page asks, and gets the windows as they were saved.
                HandModel.Reset();
                var other = new OfflineEtabs();
                Check(Ask(other, new JsonObject { ["tool"] = "open_model_file", ["args"] = new JsonObject { ["path"] = e2k } })["ok"]!.GetValue<bool>(), "the .e2k opens");
                var back = Ask(other, new JsonObject { ["workspace"] = true });
                Check(JsonNode.DeepEquals(back["workspace"], ws), "the page gets the windows back: " + back["workspace"]?.ToJsonString());

                // A model saved before any windows were handed over has none, and asking for them says so.
                HandModel.Reset();
                var plain = new OfflineEtabs(Templates.ConcreteFrame("Plain", [6], [5], 1, 3.2));
                var plainE2k = plain.SaveAs(Path.Combine(folder, "Plain.e2k"));
                Check(ModelFile.ReadWorkspaceFor(plainE2k) is null && Ask(plain, new JsonObject { ["workspace"] = true })["workspace"] is null, "a model saved without windows gives none");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
    }
}
