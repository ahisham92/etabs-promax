using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Text.Json;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Bridge;

/// <summary>
/// CSI ProMax for the Claude desktop app (asked 2026-12-01): an MCP server on standard input and output, started by the
/// app as <c>dotnet CsiProMax.dll --mcp</c>, from a copy of its own that DesktopConfig keeps on the newest version.
/// dotnet.exe is Microsoft's own signed program and the DLL is CSI ProMax's own, so a company PC that blocks unsigned
/// programs still starts it (the reason CsiProMax.Mcp.exe was never shipped, see ClaudeRegistration).
///
/// It holds no link to a CSI program of its own. Each ETABS, SAFE or SAP2000 window where CSI ProMax runs announces itself
/// (BridgeServer's session file and pipe); this server finds them with <see cref="ETABSTargets"/>, the same way the
/// in-window chat reaches another window, and forwards each tool call there. So every call still runs in the program's
/// own window, with that window's approvals: the engineer is asked there before a delete, a save or a run, and before
/// changes when they chose so. The tool list is the catalogue each window writes when it starts (BridgeServer.CatalogueFile),
/// all three programs together, read again at each listing; the app is told to read it again when a window writes a new one.
///
/// Protocol: MCP's stdio transport, one JSON-RPC message per line, UTF-8. Calls run side by side and their answers are
/// written whole, one line each, as they finish. Nothing else may write to standard output (Program.Main sends
/// Console.Out to standard error before this starts).
/// </summary>
internal static class DesktopMcp
{
    /// <summary>The command-line switch that starts this server.</summary>
    public const string Flag = "--mcp";

    /// <summary>The name the app shows for this server, and its key in the app's config (DesktopConfig).</summary>
    public const string ServerName = "csi-promax";

    /// <summary>How often the catalogues are looked at for a new one (a window started after the app).</summary>
    internal static int WatchMs { get; set; } = 5000;

    /// <summary>Tools of the in-window chat only (its jobs and its question list): they mean nothing to the desktop app.</summary>
    internal static readonly string[] ChatOnly = [CsiProMax.Tools.ChatJobsTool.ToolName, CsiProMax.Tools.ChatQuestionsTool.ToolName, PdfPartReader.ToolName];

    /// <summary>What the app's Claude is told about this server.</summary>
    internal static string Instructions
    {
        get
        {
            var names = string.Join(", ", CsiProgram.All.Select(p => p.Name));
            return $"CSI ProMax connects you to the {names} windows open on this PC where the engineer started CSI ProMax (Tools > CSI ProMax in the program). " +
                   "Call list_etabs_models first: it lists each connected window, its program and version, and its open model. When several are open, " +
                   "ask the engineer which model to work on and choose it with use_etabs_model. Each call runs in that program, on its open model. " +
                   "Every analysis and design value comes from the program's own tables: quote it, never work it out yourself, and name the load case or " +
                   "combination it is for. Check limits are the engineer's; when you use a default, say which. The programs have no undo: say what you will " +
                   "change before you change it. The engineer is asked in the program before deletes, saves and analysis runs, and before changes when they chose so.";
        }
    }

    /// <summary>Runs the server on the process's own standard input and output until the app closes them.</summary>
    public static int RunOnConsole()
    {
        var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = false, NewLine = "\n" };
        // Anything else that writes to the console goes to standard error, which the app keeps as a log.
        Console.SetOut(Console.Error);
        var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        // A newer version on the PC since the app last started: its copy is made now, for the app's next start.
        DesktopConfig.RefreshQuietly();
        try { RunAsync(input, output, CatalogueFolder, CsiProMax.Tools.LearnedTools.Folder, CancellationToken.None).GetAwaiter().GetResult(); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Console.Error.WriteLine("CSI ProMax MCP server stopped: " + ex);
            return 1;
        }
        return 0;
    }

    /// <summary>Where the windows write their catalogues and session files (%APPDATA%\CsiProMax).</summary>
    internal static string CatalogueFolder => Path.GetDirectoryName(BridgeServer.ToolsFile)!;

    /// <summary>The server itself, on any reader and writer (the tests give it strings).</summary>
    internal static async Task RunAsync(TextReader input, TextWriter output, string catalogueFolder, string learnedFolder, CancellationToken stop)
    {
        var gate = new object();
        void Send(string line)
        {
            lock (gate)
            {
                output.Write(line);
                output.Write('\n');
                output.Flush();
            }
        }

        var targets = new ETABSTargets(new ConnectorCaller(FromChat: false, Job: null, PreferredPid: null, Claude: null, Model: null));
        string? listedSignature = null; // null until the app first read the list
        var endpoint = new McpEndpoint(ServerName, Update.Updater.CurrentText, () => Instructions,
            _ =>
            {
                listedSignature = Signature(catalogueFolder);
                return Tools(catalogueFolder, learnedFolder);
            },
            (_, name, args, ct) => targets.CallAsync(name, args, ct));
        var session = new McpSession("desktop", null, null);
        var running = new ConcurrentDictionary<Task, byte>();
        using var done = CancellationTokenSource.CreateLinkedTokenSource(stop);

        // A window started after the app wrote a new catalogue: the app reads the list again.
        var initialized = false;
        var watch = Task.Run(async () =>
        {
            while (!done.IsCancellationRequested)
            {
                try { await Task.Delay(WatchMs, done.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
                if (!initialized || listedSignature is null) continue;
                var now = Signature(catalogueFolder);
                if (now != listedSignature)
                {
                    listedSignature = now;
                    Send(McpEndpoint.ListChangedNotification);
                }
            }
        });

        while (!stop.IsCancellationRequested)
        {
            var line = await input.ReadLineAsync(stop).ConfigureAwait(false);
            if (line is null) break; // the app closed the pipe: it is quitting or restarting the server
            if (line.Trim().Length == 0) continue;

            JsonDocument doc;
            try { doc = JsonDocument.Parse(line); }
            catch (JsonException)
            {
                Send(Encoding.UTF8.GetString(McpEndpoint.Error(null, -32700, "Parse error")));
                continue;
            }
            using (doc)
            {
                var message = doc.RootElement;
                if (message.ValueKind != JsonValueKind.Object)
                {
                    Send(Encoding.UTF8.GetString(McpEndpoint.Error(null, -32600, "Send one JSON-RPC message per line")));
                    continue;
                }
                var method = message.TryGetProperty("method", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
                var hasId = message.TryGetProperty("id", out var id) && id.ValueKind is JsonValueKind.String or JsonValueKind.Number;
                if (method is null || !hasId)
                {
                    // A notification (initialized, cancelled) or the app's answer to something: nothing to send back.
                    if (method == "notifications/initialized") initialized = true;
                    if (method == "notifications/cancelled" && message.TryGetProperty("params", out var p) && p.ValueKind == JsonValueKind.Object
                        && p.TryGetProperty("requestId", out var cancelled))
                        session.Cancel(cancelled.GetRawText());
                    continue;
                }

                var request = message.Clone();
                var key = id.GetRawText();
                var call = CancellationTokenSource.CreateLinkedTokenSource(done.Token);
                session.Track(key, call);
                var work = Task.Run(async () =>
                {
                    try
                    {
                        var outcome = await endpoint.HandleAsync(request, session, call.Token).ConfigureAwait(false);
                        // A learned tool was saved or deleted: the app reads the list again.
                        if (outcome.ListChanged) Send(McpEndpoint.ListChangedNotification);
                        Send(outcome.Response);
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        Send(Encoding.UTF8.GetString(McpEndpoint.Error(request.GetProperty("id"), -32603, ex.Message)));
                    }
                    finally
                    {
                        session.Untrack(key, call);
                        call.Dispose();
                    }
                });
                running[work] = 0;
                _ = work.ContinueWith(t => running.TryRemove(t, out _), TaskScheduler.Default);
            }
        }

        // The app is gone: calls still waiting for a window are dropped (a running one stops at its next check).
        session.CancelAll();
        done.Cancel();
        try { await Task.WhenAll(running.Keys.Append(watch)).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException) { }
    }

    /// <summary>
    /// The tool list: every program's catalogue (ETABS's first, then SAP2000's and SAFE's, a tool listed once, in the
    /// words of the first program that has it), the shared one written before catalogues were kept per program, and the
    /// connection, job and learned tools (ConnectorTools.Compose). Only the setup tool when no window has written one yet.
    /// </summary>
    internal static List<ConnectorTools.Def> Tools(string catalogueFolder, string learnedFolder)
    {
        var tools = new List<ConnectorTools.Def>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in CatalogueFiles(catalogueFolder))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                if (doc.RootElement.ValueKind != JsonValueKind.Array) continue;
                foreach (var t in doc.RootElement.EnumerateArray())
                {
                    if (t.ValueKind != JsonValueKind.Object || !t.TryGetProperty("name", out var n) || n.ValueKind != JsonValueKind.String) continue;
                    var name = n.GetString()!;
                    if (ChatOnly.Contains(name) || !seen.Add(name)) continue;
                    var description = t.TryGetProperty("description", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
                    var schema = t.TryGetProperty("inputSchema", out var s) && s.ValueKind == JsonValueKind.Object
                        ? s.Clone() : JsonDocument.Parse("""{"type":"object","properties":{}}""").RootElement.Clone();
                    tools.Add(new ConnectorTools.Def(name, description, schema));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        }
        if (tools.Count == 0) return [ConnectorTools.Status];
        var composed = ConnectorTools.Compose(tools, learnedFolder);
        composed.RemoveAll(t => ChatOnly.Contains(t.Name));
        return composed;
    }

    /// <summary>The catalogue files there are, in the order their tools are taken.</summary>
    internal static IEnumerable<string> CatalogueFiles(string folder)
    {
        foreach (var program in CsiProgram.All)
        {
            var file = BridgeServer.CatalogueFile(folder, program.Key);
            if (File.Exists(file)) yield return file;
        }
        var shared = Path.Combine(folder, Path.GetFileName(BridgeServer.ToolsFile));
        if (File.Exists(shared)) yield return shared;
    }

    /// <summary>The catalogues' names, sizes and times: a new signature means a window wrote a new list.</summary>
    internal static string Signature(string folder)
    {
        var sb = new StringBuilder();
        foreach (var file in CatalogueFiles(folder))
        {
            try
            {
                var info = new FileInfo(file);
                sb.Append(info.Name).Append(':').Append(info.Length).Append(':').Append(info.LastWriteTimeUtc.Ticks).Append(';');
            }
            catch (IOException) { }
        }
        return sb.ToString();
    }
}
