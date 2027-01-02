using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Bridge;

namespace CsiProMax.Host;

/// <summary>
/// The 3D view of the open model in a CSI ProMax window of its own (WebPages, WebWindow): the Viewer page, served on
/// 127.0.0.1 by the chat's own server under a secret address. In the Modeler it follows the model as the chat builds it. It only reads.
/// </summary>
internal static class ModelView
{
    /// <summary>Model files double-clicked while this Engine window was open: its page asks for them (pending-open) and opens them.</summary>
    internal static readonly System.Collections.Concurrent.ConcurrentQueue<string> PendingOpens = new();

    public static void Attach(McpHttpServer server)
    {
        server.ViewHandler = Handle;
        server.ViewPost = PostAsync;
    }

    /// <summary>
    /// The Modeler's hand edits (HandModel): run on the window's thread, one at a time with the chat's own tool calls,
    /// so the two never change the model at once.
    /// </summary>
    internal static Task<(byte[] Body, string ContentType)?> PostAsync(string path, byte[] body) =>
        path == "chat" ? ChatAsync(body) : path == "edit" ? EditAsync(body) : path == "check" ? CheckAsync(body) : path == "run" ? RunAsync(body) : path == "app" ? AppAsync(body) : path == "pick" ? PickAsync(body) : path == "capture" ? CaptureAsync(body) : path == "site" ? SiteLookup.AnswerAsync(body) : path == "start-page" ? StartAsync(body) : path == "backup" ? BackupAsync(body) : path == "manuals" ? ManualsAsync(body) : path == "windows" ? Task.Run(() => ((byte[] Body, string ContentType)?)Windows(body)) : path == "page-error" ? Task.FromResult<(byte[] Body, string ContentType)?>(PageError(body)) : Task.FromResult<(byte[] Body, string ContentType)?>(null);

    /// <summary>
    /// CSI ProMax Engine's Analyze > Run (EngineRun): the Run form's {"analyse","kinds","selected"} (or {"design":bool}) starts it, on the window's thread for the model;
    /// {"status":true} (or {"take":true} once done, which hands over the results) says how it goes, with the Run Monitor;
    /// {"cancel"}, {"show_program"}, {"open_in_program"}, {"open_folder"} are the monitor's and the Run Report's buttons.
    /// </summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<(byte[] Body, string ContentType)?> RunAsync(byte[] body)
    {
        using var request = System.Text.Json.JsonDocument.Parse(body.Length == 0 ? "{}"u8.ToArray() : body);
        var root = request.RootElement;
        bool Flag(string name) => root.ValueKind == System.Text.Json.JsonValueKind.Object && root.TryGetProperty(name, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.True;
        JsonObject answer;
        if (Flag("status") || Flag("take"))
        {
            answer = EngineRun.Status(Flag("take"), whole: true);
            // The Run form asks for the versions installed, to offer the choice when there is more than one.
            if (Flag("installs"))
            {
                foreach (var kv in await Task.Run(EngineRun.Installs).ConfigureAwait(false)) answer[kv.Key] = kv.Value?.DeepClone();
                answer["model_version"] = await App.Dispatcher.InvokeAsync(app => (app.Link as OfflineEtabs)?.Model.ProgramVersion).ConfigureAwait(false);
            }
        }
        // The Run Monitor's and the Run Report's buttons.
        else if (Flag("cancel")) answer = await Task.Run(EngineRun.Cancel).ConfigureAwait(false);
        else if (Flag("show_program")) answer = await Task.Run(EngineRun.ShowProgram).ConfigureAwait(false);
        else if (Flag("open_in_program")) answer = await Task.Run(() => EngineRun.OpenInProgram()).ConfigureAwait(false);
        else if (Flag("open_folder")) answer = EngineRun.OpenFolder();
        else if (root.ValueKind == System.Text.Json.JsonValueKind.Object && root.TryGetProperty("later", out var laterAsked) && laterAsked.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            // A large model's joint and member results, read when they are shown: {"later":[tables], "cases":[cases or combinations]}; with "kept":true only what the run kept, no program opened.
            var names = laterAsked.EnumerateArray().Where(x => x.ValueKind == System.Text.Json.JsonValueKind.String).Select(x => x.GetString()!).ToList();
            var cases = root.TryGetProperty("cases", out var cs) && cs.ValueKind == System.Text.Json.JsonValueKind.Array
                ? cs.EnumerateArray().Where(x => x.ValueKind == System.Text.Json.JsonValueKind.String).Select(x => x.GetString()!).ToList() : [];
            var model = await App.Dispatcher.InvokeAsync(app => app.Link as OfflineEtabs).ConfigureAwait(false);
            var columns = Flag("columns") ? new NumericResults.Columns() : null;
            answer = model is null ? new JsonObject { ["ok"] = false, ["error"] = "No Engine model is open." }
                : await Task.Run(() => EngineRun.Later(model, names, cases, Flag("kept"), columns)).ConfigureAwait(false);
            if (columns?.With(answer) is { } whole) return (whole, "application/octet-stream");
        }
        else if (root.ValueKind == System.Text.Json.JsonValueKind.Object && root.TryGetProperty("cut", out var cut) && cut.ValueKind == System.Text.Json.JsonValueKind.Object)
        {
            // A response spectrum's forces at a cut drawn on a view, from the run's own files (EngineRun.DrawnCut).
            var model = await App.Dispatcher.InvokeAsync(app => app.Link as OfflineEtabs).ConfigureAwait(false);
            answer = model is null ? new JsonObject { ["ok"] = false, ["error"] = "No Engine model is open." } : await Task.Run(() => EngineRun.DrawnCut(model, cut)).ConfigureAwait(false);
        }
        else if (Flag("bending"))
        {
            // How stiff each member was in the run, for the deformed shape's bending between the joints (EngineRun.Bending).
            var model = await App.Dispatcher.InvokeAsync(app => app.Link as OfflineEtabs).ConfigureAwait(false);
            answer = model is null ? new JsonObject { ["ok"] = false, ["error"] = "No Engine model is open." } : await Task.Run(() => EngineRun.Bending(model)).ConfigureAwait(false);
        }
        else if (Flag("saved"))
        {
            // The model opened (or the page started) with no results on it: the results kept with it, when they are of this
            // model exactly as it is, come back and lock it (EngineRun.Saved). The stamp is taken on the window's thread.
            var model = await App.Dispatcher.InvokeAsync(app => app.Link as OfflineEtabs).ConfigureAwait(false);
            answer = model is null ? new JsonObject { ["ok"] = true }
                : await Task.Run(() => EngineRun.Saved(model, () => App.Dispatcher.InvokeAsync(_ =>
                {
                    try { return (string?)CsiProMax.Model.ModelFile.Stamp(model.Model); }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
                }).GetAwaiter().GetResult(), whole: true)).ConfigureAwait(false);
        }
        else if (Flag("unlock") || Flag("changed"))
        {
            // Analyze > Unlock Model, or the page saw the model move on: the results and their pack are removed.
            var unlock = Flag("unlock");
            var model = await App.Dispatcher.InvokeAsync(app => app.Link as OfflineEtabs).ConfigureAwait(false);
            answer = model is null ? new JsonObject { ["ok"] = false, ["error"] = "No Engine model is open." }
                : await Task.Run(() => unlock ? EngineRun.Unlock(model) : EngineRun.Changed(model)).ConfigureAwait(false);
        }
        else
        {
            // The Run form: {"analyse":bool, "kinds":[design kinds], "selected":[object names]}; {"design":true} is analysis and every design.
            List<string> Texts(string name) => root.ValueKind == System.Text.Json.JsonValueKind.Object && root.TryGetProperty(name, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.Array
                ? v.EnumerateArray().Where(x => x.ValueKind == System.Text.Json.JsonValueKind.String).Select(x => x.GetString()!).ToList() : [];
            var design = Flag("design");
            var form = root.ValueKind == System.Text.Json.JsonValueKind.Object && (root.TryGetProperty("analyse", out _) || root.TryGetProperty("kinds", out _));
            var analyse = !form || Flag("analyse");
            List<string> kinds = Texts("kinds"), selected = Texts("selected");
            // The Run form's "Keep the program open after the run": used for this run and kept as Settings > Runs.
            bool? keepOpen = root.ValueKind == System.Text.Json.JsonValueKind.Object && root.TryGetProperty("keep_open", out var ko) && ko.ValueKind is System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False ? ko.GetBoolean() : null;
            if (keepOpen is bool kv)
                try { var st = CsiProMax.Settings.AgentSettings.Load(); if (st.KeepProgramOpenAfterRun != kv) { st.KeepProgramOpenAfterRun = kv; st.KeepProgramOpenChosen = true; st.Save(); } }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            // The Run form's program version, when more than one is installed: its folder.
            var install = root.ValueKind == System.Text.Json.JsonValueKind.Object && root.TryGetProperty("install", out var iv) && iv.ValueKind == System.Text.Json.JsonValueKind.String ? iv.GetString() : null;
            answer = await App.Dispatcher.InvokeAsync(app => app.Link is OfflineEtabs offline
                ? form ? EngineRun.Start(offline, analyse, kinds, selected: selected, keepOpen: keepOpen, stopOnErrors: Flag("stop_on_errors"), install: install) : EngineRun.Start(offline, design)
                : new JsonObject { ["ok"] = false, ["error"] = "Run is the Engine's own: in a CSI program, run the analysis there." }).ConfigureAwait(false);
        }
        return (PackRows.Utf8(LaterRows.Given(answer)), "application/json");
    }

    /// <summary>
    /// The instability checker from the 3D window (Analyze > Check Model for Instabilities): find_instabilities on the
    /// model behind the window (the Modeler's, or the one open in the CSI program), on the window's thread like the
    /// chat's own tool calls. It only reads.
    /// </summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<(byte[] Body, string ContentType)?> CheckAsync(byte[] body)
    {
        var dispatcher = App.Dispatcher;
        var answer = await dispatcher.InvokeAsync(app => StabilityTools.Window(app.Link, body)).ConfigureAwait(false);
        return (PackRows.Utf8(answer), "application/json");
    }

    // Apart from PostAsync and ChatAsync, which are reached without WPF (the tests and the field test, chat off).
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<(byte[] Body, string ContentType)?> EditAsync(byte[] body)
    {
        var dispatcher = App.Dispatcher;
        using var request = System.Text.Json.JsonDocument.Parse(body);
        var element = request.RootElement.Clone();
        var tool = element.ValueKind == System.Text.Json.JsonValueKind.Object && element.TryGetProperty("tool", out var tv) && tv.ValueKind == System.Text.Json.JsonValueKind.String ? tv.GetString() : null;
        System.Text.Json.Nodes.JsonObject Do(CsiProMax.ETABS.EtabsApp app)
        {
            CrashNotes.Doing = CrashNotes.Words(tool); // what a crash report says the window was doing
            try { return HandModel.Handle(app.Link, element); }
            finally
            {
                CrashNotes.Doing = "";
                // Another file opened, or saved under another name: the other Engine windows know it from this moment.
                if (App.Modeler && app.Link is OfflineEtabs mine) { if (tool == "open_model_file") EngineWindows.Opening = ""; EngineWindows.Say(mine.FilePath); }
            }
        }
        // A save of a large model takes half a minute: beside the window's thread, so the window goes on answering (F126, 2027-01-02).
        var answer = await (tool is "save_model" or "save_model_as" ? dispatcher.InvokeAsideAsync(Do) : dispatcher.InvokeAsync(Do)).ConfigureAwait(false);
        // An edit unlocks the model: a run's pack of it is removed at once (EngineRun.Changed does nothing when it did not change).
        if (await dispatcher.InvokeAsync(app => app.Link as OfflineEtabs).ConfigureAwait(false) is { } edited) _ = Task.Run(() => EngineRun.Changed(edited));
        return (PackRows.Utf8(answer), "application/json");
    }

    /// <summary>
    /// The chat inside the Viewer page: {"after":n,"send":"text"} reads the open conversation from item n on and, with
    /// send, sends a message first. With the AI chat off on this PC the answer is {"off":true} and the page hides its tab.
    /// </summary>
    internal static Task<(byte[] Body, string ContentType)?> ChatAsync(byte[] body) => ChatAsync(body, AiMode.On);

    /// <param name="on">Whether the AI chat is on in this window (AiMode.On; the field test asks with it off).</param>
    internal static Task<(byte[] Body, string ContentType)?> ChatAsync(byte[] body, bool on) =>
        on ? ChatOnAsync(body) : Task.FromResult<(byte[] Body, string ContentType)?>((Encoding.UTF8.GetBytes("{\"off\":true}"), "application/json"));

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<(byte[] Body, string ContentType)?> ChatOnAsync(byte[] body)
    {
        var after = 0;
        string? send = null;
        using (var request = System.Text.Json.JsonDocument.Parse(body.Length == 0 ? "{}"u8.ToArray() : body))
        {
            var root = request.RootElement;
            if (root.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                if (root.TryGetProperty("after", out var a) && a.ValueKind == System.Text.Json.JsonValueKind.Number && a.TryGetInt32(out var n)) after = n;
                if (root.TryGetProperty("send", out var t) && t.ValueKind == System.Text.Json.JsonValueKind.String) send = t.GetString()?.Trim();
            }
        }
        var ui = App.Ui ?? throw new InvalidOperationException("The CSI ProMax window is not open.");
        var answer = await ui.InvokeAsync(() => Chat.ChatPane.ForViewer(after, send));
        return (PackRows.Utf8(answer), "application/json");
    }

    private static int Revision(ICsiLink link) => link is OfflineEtabs offline ? offline.Revision : 0;

    /// <summary>What the Engine's window has of the model, so that a change sends only what changed.</summary>
    private static readonly LiveView Live = new();

    /// <summary>One of the window's own menu items, chosen in the Engine's Tools or Help menu: {"id":"Help/Self test"}.</summary>
    /// <summary>File > Open, Save As, Import, Export: Windows' own picker (FilePicker).</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<(byte[] Body, string ContentType)?> ManualsAsync(byte[] body) =>
        (Encoding.UTF8.GetBytes((await Manuals.AnswerAsync(body).ConfigureAwait(false)).ToJsonString()), "application/json");

    /// <summary>{"show":path}: the other Engine window that has this file open comes forward (EngineWindows).</summary>
    private static (byte[] Body, string ContentType) Windows(byte[] body)
    {
        var path = "";
        try { path = JsonNode.Parse(body)?["show"]?.GetValue<string>() ?? ""; } catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException) { }
        var error = EngineWindows.HeldBy(path) is not { } window ? "That window has closed the file meanwhile. Open it again here." : EngineWindows.Surface(window) ? null : EngineWindows.NotAnswering;
        return (Encoding.UTF8.GetBytes(new JsonObject { ["ok"] = error is null, ["error"] = error }.ToJsonString()), "application/json");
    }

    private static async Task<(byte[] Body, string ContentType)?> PickAsync(byte[] body) =>
        (Encoding.UTF8.GetBytes((await FilePicker.ShowAsync(body).ConfigureAwait(false)).ToJsonString()), "application/json");

    /// <summary>
    /// File > Capture Picture > Entire Screen and Main Window (ETABS 23.2 picture BL, 2026-12-14): {"what":"screen"} or
    /// {"what":"window"} gives {"ok":true,"png":base64} of every screen or of the Engine's window, title bar included,
    /// taken before the page asks where to save it. Windows only, as the window itself is.
    /// </summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<(byte[] Body, string ContentType)?> CaptureAsync(byte[] body)
    {
        JsonObject answer;
        string what = "";
        try { what = JsonNode.Parse(body.Length == 0 ? "{}"u8.ToArray() : body)?["what"]?.GetValue<string>() ?? ""; }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException) { }
        if (!OperatingSystem.IsWindows() || System.Windows.Application.Current is not { } app) answer = new JsonObject { ["ok"] = false, ["error"] = "Only the Engine's own window on Windows takes this picture." };
        else
            try
            {
                var png = await app.Dispatcher.InvokeAsync(() =>
                {
                    if (what == "screen") return CsiProMax.Tools.ScreenGrab.ScreenPng();
                    // The model stands in the main window; a window of its own (the big 3D view) only when it is the one in front (F99 of the full test of 0.5.3, 2027-01-02).
                    var w = app.Windows.OfType<WebWindow>().FirstOrDefault(x => x.IsActive) ?? (System.Windows.Window?)app.Windows.OfType<MainWindow>().FirstOrDefault(x => x.HasModelView)
                        ?? app.Windows.OfType<WebWindow>().FirstOrDefault()
                        ?? throw new InvalidOperationException("The Engine's window was not found.");
                    return CsiProMax.Tools.ScreenGrab.WindowPng(new System.Windows.Interop.WindowInteropHelper(w).Handle);
                });
                answer = new JsonObject { ["ok"] = true, ["png"] = Convert.ToBase64String(png) };
            }
            catch (InvalidOperationException ex) { answer = new JsonObject { ["ok"] = false, ["error"] = ex.Message }; }
        return (PackRows.Utf8(answer), "application/json");
    }

    /// <summary>A fault in the page's own script, kept in errors.txt with CSI ProMax's other errors: {"what","where"}.</summary>
    private static (byte[] Body, string ContentType) PageError(byte[] body)
    {
        string what = "", where = "";
        try { var j = JsonNode.Parse(body); what = j?["what"]?.GetValue<string>() ?? ""; where = j?["where"]?.GetValue<string>() ?? ""; }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException) { }
        static string Cut(string s, int n) => s.Length > n ? s[..n] : s;
        if (what.Length > 0) Assistant.Program.NoteFrom("the Engine's page", new InvalidOperationException(Cut(what, 500) + "\n" + Cut(where, 3000)));
        return ("{\"ok\":true}"u8.ToArray(), "application/json");
    }

    /// <summary>The Start Page's lists (StartPage). The model is read on the window's thread; the files are not.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<(byte[] Body, string ContentType)?> StartAsync(byte[] body)
    {
        var link = await App.Dispatcher.InvokeAsync(app => app.Link as OfflineEtabs).ConfigureAwait(false);
        string? webview = null;
        try { webview = Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
        return (Encoding.UTF8.GetBytes(StartPage.Post(body, link, Update.Updater.CurrentText, webview).ToJsonString()), "application/json");
    }

    /// <summary>The Automatic Backup form (AutoSave.Post), on the window's thread, where the model and the timer are.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<(byte[] Body, string ContentType)?> BackupAsync(byte[] body)
    {
        JsonObject ask;
        try { ask = JsonNode.Parse(body) as JsonObject ?? []; } catch (System.Text.Json.JsonException) { ask = []; }
        var answer = await (await App.Dispatcher.InvokeAsync(_ => AutoSave.Post(ask)).ConfigureAwait(false)).ConfigureAwait(false);
        return (PackRows.Utf8(answer), "application/json");
    }

    private static Task<(byte[] Body, string ContentType)?> AppAsync(byte[] body)
    {
        string id = "";
        try { id = JsonNode.Parse(body)?["id"]?.GetValue<string>() ?? ""; } catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException) { }
        var ok = id.Length > 0 && MainWindow.RunAppMenu(id);
        return Task.FromResult<(byte[] Body, string ContentType)?>((Encoding.UTF8.GetBytes(new JsonObject { ["ok"] = ok }.ToJsonString()), "application/json"));
    }

    internal static (byte[] Body, string ContentType)? Handle(string path, string query)
    {
        if (App.Etabs?.Link is not { } link) return null;
        var revision = Revision(link);
        switch (path)
        {
            case "":
                return (Encoding.UTF8.GetBytes(Pack.ScriptApart(link is OfflineEtabs own ? Live.Page(own, AiMode.On) : Pack.LiveViewerHtml(LiveView.Whole(link), revision, chat: AiMode.On))), "text/html; charset=utf-8");
            case "page.js":
                return (Pack.PageScript(), "text/javascript; charset=iso-8859-1");
            case "rows": // a large table of the results, asked for as a view or a table needs it
                return LaterRows.Answer(query) is { } rows ? (rows, "application/json") : null;
            case "start-page":
                return (Encoding.UTF8.GetBytes(StartPage.Html()), "text/html; charset=utf-8");
            case "pending-open":
                return (Encoding.UTF8.GetBytes((PendingOpens.TryDequeue(out var file) ? new JsonObject { ["path"] = file } : new JsonObject()).ToJsonString()), "application/json");
            case "pc-info":
                return (Encoding.UTF8.GetBytes(Assistant.PcInfo.Json(Csi.Name).ToJsonString()), "application/json");
            case "app-menu":
                return (Encoding.UTF8.GetBytes(MainWindow.AppMenu().ToJsonString()), "application/json");
            case "model":
                // A CSI program's model has no revision: the page never asks for it again.
                if (link is not OfflineEtabs moved) return ([], "application/json");
                var answer = Live.Answer(moved, query);
                // The model moved on (a hand edit, the chat, Undo): a run's pack of it is removed, as its results are gone.
                if (answer.Length > 0) _ = Task.Run(() => EngineRun.Changed(moved));
                return (answer, "application/json");
            default:
                return null;
        }
    }

    /// <summary>Opens the view in its CSI ProMax window (not a browser tab); the open one comes forward.</summary>
    public static void Open()
    {
        var server = ChatMcp.Ensure() ?? throw new InvalidOperationException("The view could not start on this PC (no local port).");
        WebPages.Open(server.ViewUrl, Kind);
    }

    /// <summary>Which window the view is: the Modeler itself, or the 3D view beside a CSI program.</summary>
    internal static WebPages.Kind Kind => App.Modeler ? WebPages.Kind.ModelerView : WebPages.Kind.ProgramView;

    /// <summary>Starts the Modeler in a window of its own: the same program, with no ETABS behind it.</summary>
    public static void StartModeler()
    {
        EngineWindows.Start();
    }
}
