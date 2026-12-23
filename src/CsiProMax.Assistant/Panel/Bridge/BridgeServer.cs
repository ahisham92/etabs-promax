using System.IO;
using System.IO.Pipes;
#if NETFRAMEWORK
using System.Security.AccessControl;
using System.Security.Principal;
#endif
using System.Text;
using System.Text.Json;
using CsiProMax.ETABS;
using CsiProMax.Tools;

namespace CsiProMax.Bridge;

/// <summary>
/// Lets the Claude desktop app (or Claude Code), through CsiProMax.Mcp.exe, use the ETABS tools.
/// Conversations run on the user's Claude plan; there is no API key.
///
/// Every ETABS process gets its own pipe and announces itself with a file in %APPDATA%\CsiProMax\sessions,
/// so several ETABS windows and versions can be connected at once; the MCP server picks one by model name.
///
/// Protocol: one JSON request line per connection, one JSON response line back.
///   {"method":"ping"}                                   -> {"ok":true,"pid":..,"etabsVersion":"2025","documents":[..]}
///   {"method":"activate_document","title":"..."}       -> {"ok":true} or {"text":"...","isError":true}
///   {"method":"open_document","path":"..."}            -> {"ok":true,"title":"...","text":"..."} (no title: still opening) or {"text":"...","isError":true}
///   {"method":"call_tool","name":"...","arguments":{}}  -> {"text":"...","isError":false,"pngBase64":null}
///   (call_tool may carry "origin":"chat" when the in-ETABS chat started the connector; see Approvals and ApprovalPolicy,
///   and "job":"<key>" when one of the chat's parallel jobs did; see JobTurns and Chat.JobBoard.)
/// The tool catalogue is written to %APPDATA%\CsiProMax\tools.json at startup so the MCP server can
/// list tools even before ETABS is running. The chat's own connection inside ETABS (ChatMcp) sends this window the same
/// requests without the pipe, straight to <see cref="Handle"/>.
/// </summary>
public sealed class BridgeServer
{
    public static int SessionId { get; } = System.Diagnostics.Process.GetCurrentProcess().Id;

    public static string PipeName => $"CsiProMax.ETABS.{Environment.UserName}.{SessionId}"; // ETABS itself

    private static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CsiProMax");

    private static string SessionFile => Path.Combine(Root, "sessions", $"{SessionId}.json");

    public bool IsListening { get; private set; }

    /// <summary>How many objects a change reported ("added", "done", "changed", "deleted" in its result); 1 when it says none of them.</summary>
    internal static int ChangedCount(string result)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(result);
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object) return 1;
            var total = 0;
            foreach (var key in new[] { "added", "done", "changed", "deleted", "assigned" })
                if (doc.RootElement.TryGetProperty(key, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.Number && v.TryGetInt32(out var n)) total += n;
            return Math.Max(1, total);
        }
        catch (System.Text.Json.JsonException) { return 1; }
    }

    public static string ToolsFile => Path.Combine(Root, "tools.json");

    /// <summary>
    /// One program's own catalogue (tools-etabs.json, tools-safe.json, tools-sap2000.json) beside the shared tools.json,
    /// which the last window to start overwrites: the Claude desktop app's server (DesktopMcp) lists the three together.
    /// </summary>
    public static string CatalogueFile(string folder, string programKey) => Path.Combine(folder, $"tools-{programKey}.json");

    private readonly ToolRegistry _registry;

    public ToolRegistry Registry => _registry;

    /// <summary>The program of the model the window works on now (ToolPrograms.TargetOf): the chat sees only its tools.</summary>
    public string Target => CsiProMax.Assistant.Tools.ToolPrograms.TargetOf(_dispatcher.Link);
    private readonly EtabsDispatcher _dispatcher;
    private readonly CancellationTokenSource _cts = new();
    /// <summary>The program's version, asked each time: the program has not answered yet when the bridge is made, so a value kept then stayed blank.</summary>
    private readonly Func<string> _etabsVersion;

    public BridgeServer(ToolRegistry registry, EtabsDispatcher dispatcher, Func<string> etabsVersion)
    {
        _registry = registry;
        _dispatcher = dispatcher;
        _etabsVersion = etabsVersion;
        // Nobody at the PC (an autopilot overnight): the jobs' calls follow each other with almost no breather.
        JobTurns.SinceInput = ETABS.SwitchGate.SinceInput;
        // The chat's calls to a model open in another ETABS window: that window doesn't know the chat's jobs, so this one
        // pins each job to its model, refuses a check job's changes, and delivers what the user sent it meanwhile.
        ETABSTargets.JobModel = Chat.ChatJobs.ModelOf;
        ETABSTargets.ExistingFor = LearnedTools.ExistingFor;
        ETABSTargets.StartFromFor = WorkedCode.StartFromFor;
        ETABSTargets.Touched = Chat.ChatJobs.Touched;
        ETABSTargets.RemoteGuard = (key, tool) => _registry.Find(tool) is { ModifiesModel: true } && Chat.ChatJobs.IsCheck(key)
            ? $"This job only reads (it checks work, or reads before the plan is approved), so it can't change the model ({tool} changes it). Read and check only, and put what needs changing in your answer, ending with the line your task asks for."
            : null;
        ETABSTargets.RemoteAfter = (key, tool, text) => key == Chat.ChatJobs.Shown ? JobNotes.Attach(tool, text)
            : Chat.ChatJobs.TakeAsides(key, tool) is { } aside ? JobText.Add(text, null, aside) : text;
        ETABSTargets.RemoteActivity = (key, activity) => Chat.ChatJobs.SetActivity(key, activity.Length > 0 ? Chat.JobBoard.Reading : "");
    }

    public void Start()
    {
        var ct = _cts.Token;
        Task.Run(() => AcceptLoop(ct));
        // The catalogue (every tool's schema, serialised) and the session file are written off ETABS's thread: the core
        // starts while ETABS may be opening a model. A connector asking before they land sees the previous ones.
        var started = DateTime.UtcNow;
        Task.Run(() =>
        {
            WriteToolCatalogue();
            if (ct.IsCancellationRequested) return; // stopped already: Stop may have removed the session file
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SessionFile)!);
                File.WriteAllText(SessionFile, JsonSerializer.Serialize(new
                {
                    pid = SessionId, pipe = PipeName, etabsVersion = _etabsVersion(), started, program = Csi.Program.Key,
                }));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            // A window of a newer version (the install line was run): the Claude desktop app moves to it too.
            DesktopConfig.RefreshQuietly();
        });
    }

    /// <summary>
    /// Stops listening. When ETABS closes the session file goes too; when an update is being switched to
    /// (<paramref name="keepSession"/>), it stays, since the new core takes over the same pipe name straight away.
    /// </summary>
    public void Stop(bool keepSession = false)
    {
        _cts.Cancel();
        IsListening = false;
        if (keepSession) return;
        try { File.Delete(SessionFile); } catch (IOException) { }
    }

    /// <summary>When the Claude app (through the connector) last talked to this ETABS window, for the ribbon.</summary>
    public static DateTime? LastContact { get; private set; }

    private void WriteToolCatalogue()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ToolsFile)!);
            var tools = _registry.All.Select(t => new
            {
                name = t.Name,
                description = ToolSchema.Description(t),
                inputSchema = ToolSchema.InputSchema(t),
            });
            // Written to a temp file and swapped in, so the MCP server never reads a half-written catalogue.
            var text = JsonSerializer.Serialize(tools, new JsonSerializerOptions { WriteIndented = true });
            foreach (var file in new[] { ToolsFile, CatalogueFile(Root, Csi.Program.Key) })
            {
                var temp = file + $".{SessionId}.tmp";
                File.WriteAllText(temp, text);
                try
                {
                    if (File.Exists(file)) File.Replace(temp, file, null);
                    else File.Move(temp, file);
                }
                catch (IOException)
                {
                    // Another ETABS window wrote it at the same moment; copying over is still better than a stale file.
                    File.Copy(temp, file, true);
                }
                finally
                {
                    try { File.Delete(temp); } catch (IOException) { }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            /* non-fatal: the MCP server reports that ETABS hasn't run yet */
        }
    }

    private async Task AcceptLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                // Several connections at once: a status ping must not wait behind a long tool call.
                pipe = CreatePipe();
                IsListening = true;
                await pipe.WaitForConnectionAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { pipe?.Dispose(); return; }
            catch (Exception)
            {
                // Whatever went wrong (pipe name taken, out of handles...), keep trying rather than go quiet for good.
                pipe?.Dispose();
                IsListening = false;
                try { await Task.Delay(2000, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
                continue;
            }
            _ = Task.Run(() => Serve(pipe, ct));
        }
    }

    /// <summary>A pipe only this Windows user can open, and never from another machine.</summary>
    private static NamedPipeServerStream CreatePipe()
    {
#if NETFRAMEWORK
        var security = new PipeSecurity();
        var user = WindowsIdentity.GetCurrent().User ?? throw new InvalidOperationException("No current Windows user.");
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl, AccessControlType.Deny));
        return new NamedPipeServerStream(PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);
#else
        // CurrentUserOnly gives the pipe an ACL for this user alone.
        return new NamedPipeServerStream(PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
#endif
    }

    private async Task Serve(NamedPipeServerStream pipe, CancellationToken ct)
    {
        using (pipe)
        using (var request = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            try
            {
                var reader = new StreamReader(pipe, new UTF8Encoding(false), false, 4096, leaveOpen: true);
                var line = await reader.ReadLineAsync().ConfigureAwait(false);
                // If the connector goes away (Claude cancelled the call), work still queued for ETABS is dropped.
                _ = WatchForDisconnect(pipe, request);
                var response = line is null ? Error("empty request") : await Handle(line, request.Token).ConfigureAwait(false);
                var bytes = new UTF8Encoding(false).GetBytes(response + "\n");
                await pipe.WriteAsync(bytes, 0, bytes.Length, ct).ConfigureAwait(false);
                await pipe.FlushAsync(ct).ConfigureAwait(false);
                pipe.WaitForPipeDrain();
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException) { }
        }
    }

    /// <summary>
    /// The connector sends one line and then only reads, so a read that ends means it disconnected. Cancels the request
    /// then. Once the response is sent the pipe is disposed, which ends this read too; the request is over by then.
    /// </summary>
    private static async Task WatchForDisconnect(Stream pipe, CancellationTokenSource request)
    {
        var gone = false;
        try
        {
            var buffer = new byte[1];
            while (await pipe.ReadAsync(buffer, 0, 1, request.Token).ConfigureAwait(false) > 0) { }
            gone = true;
        }
        catch (IOException) { gone = true; }
        catch (Exception) { /* disposed or cancelled: the request finished normally */ }
        if (!gone) return;
        try { request.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    // The open models as of the last time ETABS answered, for pings that arrive while ETABS is busy.
    private volatile object _lastDocuments = Array.Empty<object>();

    /// <summary>
    /// The answer to "work on this model": a CSI program window holds one model, so it is ok when that one is open, and
    /// otherwise says which one is (0.4.118 refused also the open model, so every call after use_etabs_model failed).
    /// </summary>
    internal static string Activate(string wanted, string? open) =>
        Host.ModelWatch.Same(open, wanted) ? JsonSerializer.Serialize(new { ok = true })
            : Error($"'{wanted}' is not the model open in this {Csi.Name} window now" + (open is null ? "" : $" ('{open}' is)") + ", so nothing was run. " +
                    $"Call list_etabs_models and choose again with use_etabs_model, or open the model with {ConnectorTools.OpenTool}.");

    internal async Task<string> Handle(string line, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            LastContact = DateTime.UtcNow;
            switch (root.GetProperty("method").GetString())
            {
                case "ping":
                    var lookup = Task.FromResult<object>(Host.ModelWatch.Current is { } open
                        ? new[] { new { title = open.Title, path = open.Path, active = true } }
                        : Array.Empty<object>());
                    // ETABS only answers when idle; a busy ETABS still reports itself, with the last known models.
                    // Busy means a tool is actually running. A lookup that is merely waiting its turn gets a little
                    // longer, since the dispatcher wakes an idle ETABS on its own; it is never reported as busy.
                    var answered = await Task.WhenAny(lookup, Task.Delay(1500)).ConfigureAwait(false) == lookup;
                    if (!answered && !_dispatcher.IsRunning)
                        answered = await Task.WhenAny(lookup, Task.Delay(2500)).ConfigureAwait(false) == lookup;
                    var busy = !answered && _dispatcher.IsRunning;
                    if (answered) _lastDocuments = await lookup.ConfigureAwait(false);
                    // Not answered and nothing of ours running: say what holds ETABS (a dialog, a long operation, an edit mode).
                    var blocked = answered || busy ? null : Blocked(_dispatcher.Blocker());
                    return JsonSerializer.Serialize(new { ok = true, pid = SessionId, etabsVersion = _etabsVersion(), busy, blocked, documents = _lastDocuments });

                case "activate_document":
                {
                    var wanted = root.TryGetProperty("title", out var wt) && wt.ValueKind == JsonValueKind.String ? wt.GetString() ?? "" : "";
                    return Activate(wanted, await Host.ModelWatch.TitleNow(wanted, ct).ConfigureAwait(false));
                }

                case "open_document":
                {
                    // Opened in this window by the open_model tool, so the user is asked first as for any tool that closes the model.
                    var file = root.TryGetProperty("path", out var fp) && fp.ValueKind == JsonValueKind.String ? fp.GetString() ?? "" : "";
                    var chatOpens = root.TryGetProperty("origin", out var o) && o.ValueKind == JsonValueKind.String && o.GetString() == "chat";
                    var input = new Dictionary<string, JsonElement> { ["path"] = JsonSerializer.SerializeToElement(file) };
                    var opened = await CallTool("open_model", input, chatOpens, ct).ConfigureAwait(false);
                    if (opened.IsError) return JsonSerializer.Serialize(new { text = opened.Text, isError = true });
                    // Named only when the program shows it under that name: a text model comes in as an untitled one.
                    var title = Path.GetFileNameWithoutExtension(file);
                    if (!Host.ModelWatch.Same(await Host.ModelWatch.TitleNow(title, ct).ConfigureAwait(false), title)) title = null;
                    return JsonSerializer.Serialize(new { ok = true, title, text = opened.Text });
                }

                case "call_tool":
                    var name = root.GetProperty("name").GetString() ?? "";
                    var args = root.TryGetProperty("arguments", out var a) && a.ValueKind == JsonValueKind.Object
                        ? a.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone())
                        : new Dictionary<string, JsonElement>();
                    var fromChat = root.TryGetProperty("origin", out var origin) && origin.ValueKind == JsonValueKind.String && origin.GetString() == "chat";
                    // One of the chat's parallel jobs (its own session): its changes take turns with the other jobs'.
                    var jobKey = fromChat && root.TryGetProperty("job", out var jk) && jk.ValueKind == JsonValueKind.String && jk.GetString() is { Length: > 0 } k ? k : null;
                    // The chat shown in the pane is the main chat; a chat left working in the background takes turns like a job.
                    jobKey = Chat.JobBoard.Caller(jobKey, Chat.ChatJobs.Shown);
                    // Pause all (Chat.JobPause): a job's call while paused runs nothing; one that runs counts as in ETABS, so
                    // the job's process is ended only once it has none (never in the middle of a change).
                    var paused = jobKey is not null && !Chat.JobBoard.IsChatKey(jobKey) ? Chat.JobPause.Enter(jobKey) : null;
                    ToolResult result;
                    if (paused is not null) result = ToolResult.Error(paused);
                    else
                    {
                        try { result = await CallTool(name, args, fromChat, ct, jobKey: jobKey).ConfigureAwait(false); }
                        finally { if (jobKey is not null && !Chat.JobBoard.IsChatKey(jobKey)) Chat.JobPause.Exit(jobKey); }
                    }
                    // Messages the user typed while the chat task ran go with the answer Claude reads now (any tool's,
                    // "still running" too). Not when the caller has gone: they then stay queued, and the chat sends
                    // what is left when the turn ends. A job's calls never take them: they are the main chat's.
                    // A view the chat looked at: it goes to the phone with the reply when the phone asked (PhonePictures).
                    if (fromChat && result is { IsError: false, PngImage: { Length: > 0 } png } && name.EndsWith("capture_view_image", StringComparison.Ordinal)
                        && (jobKey is null || Chat.JobBoard.IsChatKey(jobKey)))
                        Phone.PhonePictures.Keep(jobKey, png, DateTime.UtcNow);
                    if (fromChat && jobKey is null && !ct.IsCancellationRequested) result = result with { Text = JobNotes.Attach(name, result.Text) };
                    // A job's own: what the user or a teammate sent it while it worked goes with this step's answer.
                    else if (fromChat && jobKey is not null && !ct.IsCancellationRequested && Chat.ChatJobs.TakeAsides(jobKey, name) is { } aside)
                        result = result with { Text = JobText.Add(result.Text, null, aside) };
                    return JsonSerializer.Serialize(new
                    {
                        text = result.Text,
                        isError = result.IsError,
                        pngBase64 = result.PngImage is null ? null : Convert.ToBase64String(result.PngImage),
                    });

                default:
                    return Error("unknown method");
            }
        }
        catch (Exception ex)
        {
            return Error($"{ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>How long a call waits for ETABS to pick it up before concluding ETABS is in an edit mode or a dialog.</summary>
    private const int StartWaitMs = 20000;

    /// <summary>A read ETABS didn't take is tried this many more times, this long each, before the user is asked.</summary>
    private const int ReadRetries = 2, ReadRetryMs = 8000;

    /// <summary>A modal dialog open this long ends the wait early: ETABS runs no add-in work behind one.</summary>
    private const int DialogWaitMs = 4000;

    /// <summary>A short "why ETABS isn't answering" for pings, or null when there is nothing to say.</summary>
    private static string? Blocked(ETABSBlock.State state) => state.Kind switch
    {
        ETABSBlock.Kind.Dialog => string.IsNullOrWhiteSpace(state.Title) ? $"a dialog is open in {Csi.Name}" : $"a dialog is open in {Csi.Name}: '{state.Title!.Trim()}'",
        ETABSBlock.Kind.NotResponding => $"{Csi.Name} is busy with a long operation of its own",
        ETABSBlock.Kind.EditMode => $"{Csi.Name} is in an edit mode",
        _ => null,
    };

    /// <summary>How long a call waits for its result before returning "still running" (the connector gives up later than this).</summary>
    private const int InlineWaitMs = 45000;

    private async Task<ToolResult> CallTool(string name, Dictionary<string, JsonElement> args, bool fromChat, CancellationToken ct, int handoffs = 0,
        string? jobKey = null)
    {
        // A PC without a valid key runs no tools (Licensing/LicenseState; TritoETABS's shared tools aren't licensed).
        if (!Licensing.LicenseState.Allowed)
            return ToolResult.Error("CSI ProMax isn't licensed on this PC, so its tools are off. Tell the user to click License on the " +
                                    "CSI ProMax tab and send the PC code shown there to whoever gave them CSI ProMax, for a key.");
        // Job questions are answered here, without ETABS's thread, so they work while ETABS is busy.
        if (name == "wait_for_job") return await WaitForJobTool.AnswerAsync(new ToolArgs(args), ct).ConfigureAwait(false);
        if (name == "cancel_job") return CancelJobTool.Cancel(new ToolArgs(args));
        // The chat's parallel jobs: only the main chat of the pane manages them (not a job, not the desktop app).
        // A chat working in the background (its chat key) manages its own jobs as the shown chat does.
        if (name == ChatJobsTool.ToolName) return ChatJobsTool.Answer(new ToolArgs(args), coordinator: fromChat && (jobKey is null || Chat.JobBoard.IsChatKey(jobKey)), jobKey: fromChat ? jobKey : null);
        // The chat's Questions tab: the coordinator's and the jobs' questions to the user.
        // A note needs nothing from ETABS: while ETABS is busy it is saved here instead of waiting (bug 116).
        if (name == "memory_note" && (Jobs.Running is not null || _dispatcher.IsRunning)) return MemoryNoteTool.Answer(new ToolArgs(args));
        if (name == ChatQuestionsTool.ToolName) return ChatQuestionsTool.Answer(new ToolArgs(args), fromChat, fromChat ? jobKey : null);
        // An autopilot's question to the user on their phone: answered here, it may wait for the reply.
        if (name == AskUserTool.ToolName) return await AskUserTool.AnswerAsync(new ToolArgs(args), fromChat, jobKey, ct).ConfigureAwait(false);
        // A call of the main chat's task (its card, Pause, Skip step, Stop, Undo all and typed notes); a job's calls are its own.
        var task = fromChat && jobKey is null;

        if (name == "run_learned_tool" && args.TryGetValue("name", out var inner) && inner.ValueKind == JsonValueKind.String
            && LearnedTools.Load(inner.GetString()!) is { } learned)
        {
            // Run the learned tool itself, so it gets its own approval, transaction and log entry.
            name = learned.Name;
            args = args.TryGetValue("arguments", out var a) && a.ValueKind == JsonValueKind.Object
                ? a.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone())
                : new Dictionary<string, JsonElement>();
        }
        var tool = _registry.Find(name);
        if (tool is null) return ToolResult.Error($"Unknown tool '{name}'.");
        // A job that only reads (a check of a teammate's work, a goal reviewer, reading before a plan): it reports what needs fixing.
        if (tool.ModifiesModel && fromChat && jobKey is not null && Chat.ChatJobs.IsCheck(jobKey))
            return ToolResult.Error($"This job only reads (it checks work, or reads before the plan is approved), so it can't change the model ({tool.Name} changes it). " +
                                    "Read and check only, and put what needs changing in your answer, ending with the line your task asks for.");
        // Another chat already works on this model (an Autopilot run, or a coordinator with jobs): the shown chat's change goes to it.
        if (tool.ModifiesModel && fromChat && Chat.ChatJobs.ChangeRefusal(jobKey) is { } handed) return ToolResult.Error(handed);
        // A job that changes the model gets its work checked when it finishes (JobReview.Wanted); one that only reads doesn't.
        if (tool.ModifiesModel && fromChat && jobKey is not null) Chat.ChatJobs.ChangesModel(jobKey);

        var key = HandoffKeys.Call(name, args);
        if (Jobs.Running is { Continuation: { } rest } held && held.Key == key)
        {
            // The same call again (Claude retried it) while its hand-off waits for the user: wait for that one, so the
            // user sees one card or window and Continue runs the work once.
            await Task.WhenAny(rest, Task.Delay(InlineWaitMs, ct)).ConfigureAwait(false);
            if (rest.IsCompleted) return rest.Status == TaskStatus.RanToCompletion ? rest.Result : Jobs.Status(held);
            return StillRunning(held);
        }
        // The chat task's Pause, Skip step and Stop between steps: a pause waits here, off ETABS's thread, so ETABS stays free.
        if (task && JobControl.Current is { } control && await BeforeStep(control, tool.Name, ct).ConfigureAwait(false) is { } early) return early;

        // Auto sync (Settings > Chat, ETABS.AutoSync): while the model is synchronized every call waits, and a model that
        // reached the set number of changes is synchronized before the next change; then the work carries on.
        string? synced = null;
        if (tool.ModifiesModel && ETABS.AutoSync.MaybeDue()) synced = await SyncFirstAsync(jobKey, ct).ConfigureAwait(false);
        else if (jobKey is null) await AfterSyncAsync(ct).ConfigureAwait(false);
        ToolResult Noted(ToolResult r) => synced is null ? r : r with { Text = "Auto sync: " + synced + "\n\n" + r.Text };

        Job? job;
        JobTurns.Ticket? turn = null;
        if (jobKey is null)
        {
            // One job at a time: say what is running (or queued) instead of waiting behind it until the call times out.
            if (Jobs.Running is { } running) return Jobs.Busy(running);
            if (_dispatcher.IsRunning) return Jobs.Busy(null);
            job = Jobs.TryCreate(tool.Name, out var inTheWay);
            if (job is null) return Jobs.Busy(inTheWay);
        }
        else
        {
            // A parallel job waits instead: a change for its turn in the one line (the applier), any call for ETABS to be free and rested.
            (job, turn) = await TakeTurnAsync(jobKey, tool, ct).ConfigureAwait(false);
            if (job is null) return ToolResult.Error(ct.IsCancellationRequested ? "The call was cancelled while it waited its turn; nothing was run."
                : $"{tool.Name} waited more than {(int)TurnWait.TotalMinutes} minutes for its turn in {Csi.Name}, so nothing was run. Call it again to wait again.");
        }
        job.Key = key;
        // From here until job.Task is set, an exception would leave a job that holds ETABS "busy" for ever (bug 87: the
        // dispatcher refuses work while CSI ProMax switches to an update): it ends the job with the reason instead.
        CancellationTokenSource queued;
        Task<ToolResult> firstCall;
        try
        {
        // Dropped while still queued if the caller goes away or cancel_job asks; once started it runs to the end.
        queued = CancellationTokenSource.CreateLinkedTokenSource(ct, job.Abandon.Token);
        job.CanContinue = true;
        firstCall = _dispatcher.InvokeAsync(app =>
        {
            if (!job.TryStart()) return ToolResult.Error($"Dropped before {Csi.Name} started it; nothing was changed.");
            Jobs.Running = job;
            job.StartedSignal.TrySetResult(true);
            // The chat task this call belongs to, for its whole run (a later task gets a control of its own).
            var chat = task ? JobControl.Current : null;
            JobControl.Tool = chat;
            if (task)
            {
                JobFeed.StepStarted(tool.Name);
                JobUndo.BeginTool();
            }
            // Every way out of a chat call ends its step (the feed, and a skip is used up), rejected or not.
            ToolResult Ended(ToolResult r) => task && job.Continuation is null ? AfterStep(chat, tool.Name, r) : r;
            try
            {
                // Time saved and AI time: from here (the approval wait included) to the end of the run.
                TimeLog.BeginTool(app, tool, fromChat);
                if (app.ActiveUIDocument is null) return Ended(ToolResult.Error($"No model is open in this {Csi.Name} window. Open one with open_etabs_model (its file path), or ask the user to open one."));
                // A batch of this call may stop at an item boundary to synchronize (auto sync); nothing else may.
                ETABS.AutoSync.Seen(app.ActiveUIDocument.Document);
                // An autopilot (this window's, or another window's reaching this one) backs up each model before its first change.
                if (fromChat && tool.ModifiesModel && Chat.Autopilot.Unattended) ETABS.AutopilotBackups.Ensure(app.ActiveUIDocument.Document);
                ETABS.AutoSync.InCallNow(true);
                // Whether to ask first (Approvals, ApprovalPolicy): risky calls and the always-asked ones always; normal
                // changes per the approval level, unless the task is approved or the user said not to ask about the tool
                // again. From the chat this dialog is the only prompt the user sees (Claude Code runs there without its own).
                var decision = Approvals.Decide(app, tool, args, fromChat, chat);
                var askHere = decision.Ask;
                Approvals.Call = new Approvals.CallState(decision, chat, askHere);
                if (askHere && !Approvals.Ask(tool, args, decision, chat)) return Ended(ToolResult.Error(Approvals.PhoneLine ?? $"The user rejected this change in {Csi.Name}. Ask them how to proceed."));
                RunningCall.Begin(fromChat ? "the chat" : "Claude", tool.Name, app.ActiveUIDocument.Document.Title, args);
                ToolResult result;
                try
                {
                    result = FailureGuard.Run(() =>
                    {
                        try { return tool.Execute(app, new ToolArgs(args)); }
                        catch (ManualStepException manual) { return Handoff.FromException(tool, app, new ToolArgs(args), manual); }
                        catch (OperationCanceledException ex) when (job.CancelRequested || chat?.Halting == true) { return ToolResult.Error(JobControl.EndedEarly(ex.Message)); }
                        catch (Exception ex) { return ToolResult.Error(Describe(tool, ex)); }
                    });
                }
                finally { RunningCall.End(); }
                result = ETABS.AutoSync.Noted(result);
                ActivityLog.Write(app.ActiveUIDocument?.Document?.Title ?? "", tool, args, result);
                // Changes that worked, with their whole arguments, so redo_steps can do the work again after a crash.
                if (tool.ModifiesModel && !result.IsError) ETABS.JobUndo.Changed(ChangedCount(result.Text));
                if (tool.ModifiesModel && !result.IsError)
                    RedoLog.Write(app.ActiveUIDocument?.Document?.Title ?? "", tool.Name, System.Text.Json.JsonSerializer.Serialize(args), result.Text);
                TimeLog.EndTool(result);
                return Ended(Capped(result));
            }
            finally
            {
                TimeLog.EndTool(null); // rejected or no model: only the wait is counted (no-op once ended above)
                ETABS.AutoSync.InCallNow(false);
                Approvals.Call = null;
                if (task) JobUndo.EndTool();
                JobControl.Tool = null;
                // The chat step of a call that handed on ends with its continuation (Jobs.Follow).
                if (task && job.Continuation is not null) job.AfterContinuation = r => AfterStep(chat, tool.Name, r);
                // A tool that handed on to a continuation (the field test) is still running: the continuation ends the job.
                if (job.Continuation is null)
                {
                    job.Finished = DateTime.UtcNow;
                    Jobs.Running = null;
                }
            }
        }, queued.Token);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (turn is not null) JobTurns.Shared.Leave(turn);
            ActivityLog.Note("job_not_queued", $"job {job.Id} ({tool.Name}): {ex.GetBaseException().Message}");
            return job.FailBeforeStart(ex is InvalidOperationException ? ex.Message : $"{Csi.Name} couldn't take the call ({ex.GetBaseException().Message}).");
        }
        job.Task = Jobs.Follow(job, firstCall);
        // A parallel job's call holds its turn until its ETABS job ends (a "still running" answer doesn't give it back),
        // and ETABS gets its breather before the next job's call, after any call (the main chat's too).
        _ = job.Task.ContinueWith(_ =>
        {
            // A change that brought the model to the auto-sync limit: synchronize now, before the next call of any job.
            if (tool.ModifiesModel && ETABS.AutoSync.MaybeDue()) _ = SyncFirstAsync(null, CancellationToken.None);
            JobTurns.Shared.Rested(job.Elapsed);
            if (turn is not null) JobTurns.Shared.Leave(turn);
            if (jobKey is not null) Chat.ChatJobs.SetActivity(jobKey, ""); // thinking again
        }, TaskScheduler.Default);

        // ETABS picks work up within a second when idle. If it doesn't, it is showing a dialog (said within a few seconds,
        // with its title), busy with a long operation of its own, in an edit mode, or running a command of its own: say
        // which rather than time out. The wait asks ETABS again every second.
        var pickedUp = Task.WhenAny(job.Task, job.StartedSignal.Task);
        var why = await _dispatcher.WaitForPickupAsync(pickedUp, $"{tool.Name} (job {job.Id})", StartWaitMs, DialogWaitMs, ct).ConfigureAwait(false);
        // A parallel job's call isn't dropped or handed to a card nobody sees: it stays queued and runs as soon as ETABS
        // takes work again, the job shows Waiting for ETABS to be free (JobWatch leaves it alone), and the chat says once
        // what holds ETABS (19 Nov 2026: ETABS took nothing for 32 minutes and two jobs were stopped and split).
        if (why is not null && jobKey is not null && !ct.IsCancellationRequested && !pickedUp.IsCompleted)
            why = await WaitWhileHeldAsync(pickedUp, tool, job.Id, why, jobKey, ct).ConfigureAwait(false);
        // A read changes nothing, so before asking the user it is tried again quietly (it stays queued and ETABS is asked
        // again), unless a dialog or a hung ETABS says waiting can't help.
        for (var retry = 0; why is not null && !tool.ModifiesModel && retry < ReadRetries && !ct.IsCancellationRequested
                            && !pickedUp.IsCompleted && _dispatcher.Blocker().Kind is not (ETABSBlock.Kind.Dialog or ETABSBlock.Kind.NotResponding); retry++)
            why = await _dispatcher.WaitForPickupAsync(pickedUp, $"{tool.Name} (job {job.Id}, try {retry + 2})", ReadRetryMs, DialogWaitMs, ct).ConfigureAwait(false);
        // Only "dropped" when the bridge, not ETABS, won the race: otherwise the job is running and is waited for below.
        if (why is not null && !ct.IsCancellationRequested && job.TryAbandon())
        {
            // A job's call that waited the whole time: nothing ran; it says so (WaitWhileHeldAsync told the user already).
            if (jobKey is not null) return ToolResult.Error(why);
            // Only the user can end an edit mode or answer a dialog: hand it over, and send the call again on Continue.
            if (handoffs >= 3) return ToolResult.Error(why);
            return await HandOverBlocked(key + "\n#" + handoffs, name, args, fromChat, tool.Name, why, handoffs, ct, jobKey).ConfigureAwait(false);
        }

        await Task.WhenAny(job.Task, Task.Delay(InlineWaitMs, ct)).ConfigureAwait(false);
        if (job.Task.IsCompleted) return Noted(job.Task.Status == TaskStatus.RanToCompletion ? job.Task.Result : Jobs.Status(job));
        return Noted(StillRunning(job));
    }

    // ---- ETABS taking no work ------------------------------------------------------------------------------------

    /// <summary>
    /// A parallel job's call ETABS didn't pick up (<see cref="StartWaitMs"/>): ETABS takes no work at all, held by a
    /// command, a dialog or an edit mode of its own. The call stays queued for up to <see cref="TurnWait"/> and runs the
    /// moment ETABS is free; meanwhile the job shows <see cref="Chat.JobBoard.Blocked"/> and the chat says once what holds
    /// ETABS and how to free it. Null when the call was picked up, else why it never was (nothing ran).
    /// </summary>
    private async Task<string?> WaitWhileHeldAsync(Task pickedUp, IEtabsTool tool, int id, string why, string jobKey, CancellationToken ct)
    {
        var state = await _dispatcher.BlockerAsync().ConfigureAwait(false);
        var busy = "";
        try { busy = ETABS.FreezeWatch.Cause().What; } catch (Exception) { /* the journal can't be read: no name */ }
        Chat.ChatJobs.SetActivity(jobKey, Chat.JobBoard.Blocked);
        var line = ETABSBlock.HeldLine(state, busy);
        ActivityLog.Note("etabs_held", $"{tool.Name} (job {id}) waits for {Csi.Name}: {state.Kind}, last command {busy}");
        Chat.ChatPane.ETABSHeld(line);
        var started = DateTime.UtcNow;
        var tries = 0;
        var heard = _dispatcher.Heard;
        var heldSince = started - TimeSpan.FromMilliseconds(StartWaitMs);
        try
        {
            while (!pickedUp.IsCompleted && !ct.IsCancellationRequested && DateTime.UtcNow - started < TurnWait)
            {
                await _dispatcher.WaitForPickupAsync(pickedUp, $"{tool.Name} (job {id}, still waiting)", HeldStepMs, int.MaxValue / 2, ct).ConfigureAwait(false);
                if (pickedUp.IsCompleted || ct.IsCancellationRequested) break;
                // Nobody at ETABS and a command left open (no dialog, no edit mode): Esc ends it, so the jobs don't wait for
                // nothing (19 Nov 2026: a Spot Elevation left open held every job for 16 minutes while the user was away).
                // ETABS idled or ran other work meanwhile: it isn't held by a command, only busy; start the count again.
                if (_dispatcher.Heard != heard) { heard = _dispatcher.Heard; heldSince = DateTime.UtcNow; continue; }
                var now = await _dispatcher.BlockerAsync().ConfigureAwait(false);
                var activity = ETABS.FreezeWatch.Activity();
                var cause = ETABS.FreezeWatch.Cause();
                if (!ETABSBlock.EndCommandNow(now.Kind, DateTime.UtcNow - heldSince, tries, Chat.Away.NobodyThere(Chat.Away.On || Chat.Autopilot.Unattended, ETABS.SwitchGate.SinceInput()),
                        activity.Quiet, ETABS.FreezeCause.IsLongWork(cause)))
                {
                    if (Chat.Away.On || Chat.Autopilot.Unattended)
                        ActivityLog.Note("etabs_esc_skipped", $"{tool.Name} (job {id}): {Csi.Name} held {(int)(DateTime.UtcNow - heldSince).TotalSeconds} s, {now.Kind}, " +
                                                              $"{FreezeCause.Verdict(activity)} ({activity.CpuPercent}% processor), last command {cause.What}: not ended");
                    continue;
                }
                tries++;
                ETABS.FreezeWatch.EndLeftCommand();
                ActivityLog.Note("etabs_esc", $"{tool.Name} (job {id}): {Csi.Name} took no work for {(int)(DateTime.UtcNow - heldSince).TotalMinutes} min while nobody was there " +
                                              $"(last command {cause.What}, {FreezeCause.Verdict(activity)}, {activity.CpuPercent}% processor); Esc pressed twice to end it (try {tries})");
                if (tries == 1)
                    Chat.Away.Note($"{Csi.Name} took no work for two minutes{(busy.Length > 0 ? $" ({busy} was still open)" : "")}; Esc ended it so the jobs could carry on");
            }
        }
        catch (OperationCanceledException) { }
        if (pickedUp.IsCompleted)
        {
            Chat.ChatJobs.SetActivity(jobKey, tool.ModifiesModel ? Chat.JobBoard.Applying : Chat.JobBoard.Reading);
            return null;
        }
        Chat.ChatJobs.SetActivity(jobKey, "");
        return $"{Csi.Name} took no work for {(int)TurnWait.TotalMinutes} minutes ({why}) Nothing was run. Tell the user in one sentence what " +
               $"holds {Csi.Name} (" + line + $"); don't start other {Csi.Name} work meanwhile.";
    }

    /// <summary>How long each wait step of a held call lasts (one activity-log line per step).</summary>
    private const int HeldStepMs = 60_000;

    // ---- Auto sync ----------------------------------------------------------------------------------------------

    private readonly SemaphoreSlim _syncGate = new(1, 1);
    private int _syncWanted;

    /// <summary>True from the moment a call decides the model is due a sync until the sync ended: no new ETABS work starts.</summary>
    private bool SyncPending => Volatile.Read(ref _syncWanted) > 0;

    /// <summary>
    /// Auto sync (ETABS.AutoSync): pauses every job (no call starts ETABS work while it is pending; one already running
    /// ends first), synchronizes the model with central from ETABS's external event, and lets the work carry on. One sync
    /// at a time; a call that waited behind another's sync finds nothing due and goes on. The job's card says
    /// Synchronizing with central meanwhile. What happened, for the call's result, or null when nothing was synchronized.
    /// </summary>
    private async Task<string?> SyncFirstAsync(string? jobKey, CancellationToken ct)
    {
        Interlocked.Increment(ref _syncWanted);
        if (jobKey is not null) Chat.ChatJobs.SetActivity(jobKey, Chat.JobBoard.Syncing);
        var entered = false;
        try
        {
            await _syncGate.WaitAsync(ct).ConfigureAwait(false);
            entered = true;
            if (!ETABS.AutoSync.MaybeDue()) return null;
            var started = DateTime.UtcNow;
            while (Jobs.Running is not null || _dispatcher.IsRunning)
            {
                if (DateTime.UtcNow - started > TurnWait) return null;
                await Task.Delay(200, ct).ConfigureAwait(false);
            }
            return await _dispatcher.InvokeFromEventAsync(app => ETABS.AutoSync.RunDue(app), ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { return null; }
        catch (Exception ex)
        {
            ActivityLog.Note("auto_sync", "didn't run: " + ex.Message);
            return null;
        }
        finally
        {
            Interlocked.Decrement(ref _syncWanted);
            if (entered) _syncGate.Release();
            if (jobKey is not null) Chat.ChatJobs.SetActivity(jobKey, "");
        }
    }

    /// <summary>A call of the main chat or the desktop app waits while a sync is pending instead of being told ETABS is busy.</summary>
    private async Task AfterSyncAsync(CancellationToken ct)
    {
        var started = DateTime.UtcNow;
        try
        {
            while (SyncPending && DateTime.UtcNow - started < TurnWait) await Task.Delay(200, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>The longest a parallel job's call waits for its turn and for ETABS (its session allows longer: ClaudeCli.JobStart).</summary>
    internal static readonly TimeSpan TurnWait = TimeSpan.FromMinutes(30);

    /// <summary>A read lets the change at the front of the line go first once that change has waited this long for ETABS.</summary>
    private static readonly TimeSpan ReadYieldsAfter = TimeSpan.FromSeconds(2);

    /// <summary>
    /// A parallel job's call waits its turn. A change takes a ticket in the one line (JobTurns, the applier: changes are
    /// applied one at a time) and waits to be at the front; a read takes none and runs between changes, unless the change at
    /// the front has waited for ETABS more than <see cref="ReadYieldsAfter"/>. Then any call waits for ETABS to be free of
    /// other work and for ETABS's breather after the last call, and creates its ETABS job. The job's card and animation
    /// follow along (ChatJobs.SetActivity: waiting to apply, applying, reading; thinking again when the call ends). Returns
    /// the ETABS job and the ticket (the caller gives it back when the job ends); a null job when the wait was cancelled or
    /// too long (no ticket is kept then).
    /// </summary>
    private async Task<(Job? Job, JobTurns.Ticket? Turn)> TakeTurnAsync(string jobKey, IEtabsTool tool, CancellationToken ct)
    {
        var turns = JobTurns.Shared;
        var ticket = tool.ModifiesModel ? turns.Enter(jobKey, tool.Name) : null;
        bool waited = false, got = false, syncing = false;
        var started = DateTime.UtcNow;
        try
        {
            if (ticket is not null && turns.Position(ticket) > 1)
            {
                waited = true;
                void Moved() => Chat.ChatJobs.SetActivity(jobKey, Chat.JobBoard.WaitingToApply, Math.Max(1, turns.Position(ticket)));
                turns.Changed += Moved;
                try
                {
                    Moved();
                    if (!await turns.WaitAsync(ticket, TurnWait, ct).ConfigureAwait(false)) return (null, null);
                }
                finally { turns.Changed -= Moved; }
            }
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                // A read lets a change that has waited for ETABS a while go first; otherwise it runs between changes.
                if (Jobs.Running is null && !_dispatcher.IsRunning && !SyncPending && turns.RestLeft == TimeSpan.Zero
                    && (ticket is not null || !turns.ChangeOverdue(ReadYieldsAfter)) && Jobs.TryCreate(tool.Name, out _) is { } job)
                {
                    var keep = ticket;
                    if (keep is not null) turns.Began(keep);
                    ticket = null; // handed to the caller
                    got = true;
                    Chat.ChatJobs.SetActivity(jobKey, keep is not null ? Chat.JobBoard.Applying : Chat.JobBoard.Reading);
                    return (job, keep);
                }
                if (DateTime.UtcNow - started > TurnWait) return (null, null);
                // Every job pauses while the model is synchronized with central (auto sync).
                if (SyncPending && !syncing)
                {
                    syncing = waited = true;
                    Chat.ChatJobs.SetActivity(jobKey, Chat.JobBoard.Syncing);
                }
                else if (!SyncPending && syncing)
                {
                    syncing = false;
                    if (ticket is not null) Chat.ChatJobs.SetActivity(jobKey, Chat.JobBoard.WaitingToApply, Math.Max(1, turns.Position(ticket)));
                    else Chat.ChatJobs.SetActivity(jobKey, "");
                }
                if (!waited && ticket is not null)
                {
                    waited = true;
                    Chat.ChatJobs.SetActivity(jobKey, Chat.JobBoard.WaitingToApply, 1);
                }
                await Task.Delay(Math.Max(50, Math.Min(400, (int)turns.RestLeft.TotalMilliseconds)), ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { return (null, null); }
        finally
        {
            if (ticket is not null) turns.Leave(ticket);
            // Gave up waiting (cancelled or too long): back to thinking. A call that got ETABS says so until it ends.
            if (!got && waited) Chat.ChatJobs.SetActivity(jobKey, "");
        }
    }

    /// <summary>How long a call waits at a paused chat task before telling Claude to send it again (the connector waits longer).</summary>
    private const int PauseWaitMs = 40000;

    /// <summary>
    /// Before a chat tool call starts: waits while the task is paused, and answers for the step when the user pressed
    /// Skip step or Stop meanwhile (nothing runs then). Null: run the call.
    /// </summary>
    private static async Task<ToolResult?> BeforeStep(JobControl control, string tool, CancellationToken ct)
    {
        if (control.EnterPause() || control.State == JobState.Paused)
        {
            JobFeed.SetPaused(true);
            try { await control.WaitWhilePausedAsync(PauseWaitMs, ct).ConfigureAwait(false); }
            finally { JobFeed.SetPaused(false); }
            if (control.State == JobState.Paused) return ToolResult.Error(JobControl.PausedText);
        }
        switch (control.State)
        {
            case JobState.Skipping:
                control.StepEnded();
                JobFeed.StepEnded(tool, "skipped", "skipped by the user before it started");
                return new ToolResult(JobControl.SkippedText + " (It was skipped before it started; nothing was run.)");
            case JobState.Stopping:
                JobFeed.StepEnded(tool, "stopped", "the user stopped the task before it started");
                return ToolResult.Error(JobControl.StoppedText + " (Nothing of this step was run.)");
        }
        return null;
    }

    /// <summary>
    /// A chat tool call ended: says Skip step or Stop first and ends the step in the job feed. The user's messages are
    /// added where the answer goes back to Claude (a result collected later by wait_for_job carries them then).
    /// </summary>
    private static ToolResult AfterStep(JobControl? control, string tool, ToolResult result)
    {
        var text = JobControl.AfterStep(control, tool, result.Text, result.IsError, out var state, notes: false);
        var reason = state == "failed" ? (result.Text.Replace("\r", "").Split('\n').FirstOrDefault(l => l.Trim().Length > 0) ?? "") : "";
        JobFeed.StepEnded(tool, state, reason.Length > 200 ? reason.Substring(0, 200) + "…" : reason);
        // A skipped step is not an error: Claude should move on, not try it again.
        return result with { Text = text, IsError = state != "skipped" && result.IsError };
    }

    private static ToolResult StillRunning(Job job) => new(JsonSerializer.Serialize(new
    {
        status = $"still running in {Csi.Name}",
        job = job.Id, tool = job.Tool, elapsed = Jobs.Duration(job.Elapsed), progress = job.Progress(),
        next = $"Call wait_for_job (a csi-promax tool) with job_id {job.Id} to wait for the result; it is kept when it finishes. Don't send other model work meanwhile, " +
               "and use cancel_job if it should stop.",
    }));

    /// <summary>One hand-off for a call ETABS didn't take, shared by every identical call while it is open.</summary>
    private sealed class BlockedCall
    {
        public readonly CancellationTokenSource Stop = new();
        public readonly TaskCompletionSource<ToolResult> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Waiters;
    }

    private readonly Dictionary<string, BlockedCall> _blocked = new();

    /// <summary>
    /// Hands a call ETABS didn't take to the user, once per identical call: a retry while the step is open waits for the
    /// same answer (one card or window), and Continue sends the call again once; every waiter gets that one result.
    /// The step closes as Stop only when every caller has gone.
    /// </summary>
    private async Task<ToolResult> HandOverBlocked(string key, string name, Dictionary<string, JsonElement> args, bool fromChat, string tool, string why,
        int handoffs, CancellationToken ct, string? jobKey)
    {
        BlockedCall entry;
        bool first;
        lock (_blocked)
        {
            first = !_blocked.TryGetValue(key, out entry!);
            if (first) _blocked[key] = entry = new BlockedCall();
            entry.Waiters++;
        }
        if (first) _ = Task.Run(() => RunBlocked(entry, key, name, args, fromChat, tool, why, handoffs, jobKey));
        try
        {
            var gone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (ct.Register(() => gone.TrySetResult(true)))
            {
                if (await Task.WhenAny(entry.Result.Task, gone.Task).ConfigureAwait(false) != entry.Result.Task)
                    return ToolResult.Error($"The call was cancelled while the user was asked to free {Csi.Name}.");
            }
            return await entry.Result.Task.ConfigureAwait(false);
        }
        finally
        {
            lock (_blocked)
            {
                if (--entry.Waiters == 0 && !entry.Result.Task.IsCompleted)
                    try { entry.Stop.Cancel(); } catch (ObjectDisposedException) { }
            }
        }
    }

    private async Task RunBlocked(BlockedCall entry, string key, string name, Dictionary<string, JsonElement> args, bool fromChat, string tool, string why, int handoffs,
        string? jobKey)
    {
        ToolResult result;
        try
        {
            var step = await BlockedStep(tool).ConfigureAwait(false);
            result = await Handoff.AskBlocked(step, entry.Stop.Token).ConfigureAwait(false)
                ? await CallTool(name, args, fromChat, entry.Stop.Token, handoffs + 1, jobKey).ConfigureAwait(false)
                : ToolResult.Error(why);
        }
        catch (Exception ex) { result = ToolResult.Error($"{ex.GetType().Name}: {ex.Message}"); }
        finally
        {
            lock (_blocked) { if (_blocked.TryGetValue(key, out var open) && open == entry) _blocked.Remove(key); }
        }
        entry.Result.TrySetResult(result);
    }

    /// <summary>
    /// The hand-off for a call ETABS didn't take: what is holding ETABS and how the user frees it, in one short line each,
    /// naming the step as the user would ("reading your model"), never by its tool id (ETABSBlock.Card).
    /// </summary>
    private async Task<HandoffStep> BlockedStep(string tool)
    {
        var state = await _dispatcher.BlockerAsync().ConfigureAwait(false);
        return ETABSBlock.Card(state, ETABSBlock.Friendly(tool, _registry.Find(tool)?.ModifiesModel ?? true));
    }

    /// <summary>
    /// Asks the user before a tool runs whose code is new (a learned tool started from the ribbon or a recipe) or that is
    /// always asked about. Call on ETABS's main thread. Approving a learned tool also approves its code, so it isn't asked
    /// about again until the code changes. <paramref name="reason"/>: why it is asked.
    /// </summary>
    internal static bool Approve(IEtabsTool tool, IReadOnlyDictionary<string, JsonElement> args, string? reason = null) =>
        Approvals.Ask(tool, args, new ApprovalDecision(true, AskKind.Risky,
            reason ?? (tool is LearnedTool ? "This learned tool's code has not been allowed on this PC yet, or it changed since. Read it in the details." : "Check the details before you allow it.")),
            null);

    /// <summary>An unexpected exception, with where it happened so a bug report can be fixed without guessing.</summary>
    internal static string Describe(IEtabsTool tool, Exception ex)
    {
        if (ex is System.Reflection.TargetInvocationException { InnerException: { } inner }) ex = inner;
        var expected = ex is ArgumentException and not ArgumentNullException || ex is InvalidOperationException;
        if (expected) return ex.Message;
        var frame = new System.Diagnostics.StackTrace(ex, false).GetFrames()?
            .Select(f => f.GetMethod())
            .FirstOrDefault(m => m?.DeclaringType?.Namespace?.StartsWith("CsiProMax", StringComparison.Ordinal) == true);
        var where = frame is null ? "" : $" in {frame.DeclaringType!.Name}.{frame.Name}";
        return $"{tool.Name} hit an internal error ({ex.GetType().Name}{where}: {ex.Message}). This is a CSI ProMax bug; " +
               "tell the user, and try another way for now (for example run_etabs_code).";
    }

    private const int MaxResultChars = 24000;

    /// <summary>A safety net for any tool: a huge result floods the chat, so it is cut with a note on how to ask for less.</summary>
    private static ToolResult Capped(ToolResult result)
    {
        if (result.Text.Length <= MaxResultChars) return result;
        return result with
        {
            Text = result.Text.Substring(0, MaxResultChars) +
                   $"\n…[cut at {MaxResultChars:N0} of {result.Text.Length:N0} characters. Ask for less: use a filter such as " +
                   "name_contains, category or level, or limit and offset to page through.]",
        };
    }

    private static string Error(string message) => JsonSerializer.Serialize(new { text = message, isError = true });
}
