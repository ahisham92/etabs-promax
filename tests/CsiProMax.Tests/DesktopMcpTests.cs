using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Bridge;

/// <summary>
/// The Claude desktop app's way in (2026-12-01): the MCP server on standard input and output (DesktopMcp) and the line
/// that adds it to the app's config (DesktopConfig). No CSI program and no app: strings and a temp folder stand in.
/// </summary>
static class DesktopMcpTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{what}: expected {expected}, got {actual}");
    }

    static string Temp()
    {
        var folder = Path.Combine(Path.GetTempPath(), "cpm-desktop-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    static void Catalogue(string folder, string file, params (string Name, string Description)[] tools) =>
        File.WriteAllText(Path.Combine(folder, file), JsonSerializer.Serialize(tools.Select(t => new
        {
            name = t.Name, description = t.Description, inputSchema = new { type = "object", properties = new { } },
        })));

    /// <summary>The app's side of standard input: lines given to the server as it asks for them.</summary>
    sealed class Lines : TextReader
    {
        private readonly BlockingCollection<string?> _lines = new();
        public void Send(string? line) => _lines.Add(line);
        public override string? ReadLine() => _lines.Take();
        public override ValueTask<string?> ReadLineAsync(CancellationToken ct) => new(Task.Run(() => _lines.Take(ct), ct));
    }

    /// <summary>The app's side of standard output: what the server wrote, line by line.</summary>
    sealed class Written : TextWriter
    {
        private readonly StringBuilder _text = new();
        public override Encoding Encoding => Encoding.UTF8;
        public override void Write(char value) { lock (_text) _text.Append(value); }
        public override void Write(string? value) { lock (_text) _text.Append(value); }
        public List<JsonNode> Messages()
        {
            string text;
            lock (_text) text = _text.ToString();
            return text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonNode.Parse(l)!).ToList();
        }
        public JsonNode Wait(Func<JsonNode, bool> match, string what)
        {
            var until = DateTime.UtcNow.AddSeconds(15);
            while (DateTime.UtcNow < until)
            {
                if (Messages().FirstOrDefault(match) is { } found) return found;
                Thread.Sleep(20);
            }
            throw new Exception("no answer: " + what + "\n" + string.Join("\n", Messages().Select(m => m.ToJsonString())));
        }
        public JsonNode Answer(int id) => Wait(m => m["id"]?.GetValueKind() == JsonValueKind.Number && (int)m["id"]! == id, "id " + id);
    }

    /// <summary>
    /// A connected window that stands in: its session file, and a pipe that answers as BridgeServer does (its own Activate).
    /// The file's version is blank, as every window's was: it is written before the program has answered.
    /// </summary>
    static void Window(string folder, int pid, string program, string version, Func<string> title, List<string> calls, CancellationToken ct)
    {
        var pipe = "cpm-test-" + Guid.NewGuid().ToString("N");
        File.WriteAllText(Path.Combine(folder, pid + ".json"), JsonSerializer.Serialize(new { pid, pipe, etabsVersion = "", program }));
        System.IO.Pipes.NamedPipeServerStream Server() => new(pipe, System.IO.Pipes.PipeDirection.InOut, 8, System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous);
        async Task Serve(System.IO.Pipes.NamedPipeServerStream server)
        {
            using (server)
            {
                var ask = JsonNode.Parse((await new StreamReader(server, new UTF8Encoding(false), false, 4096, leaveOpen: true).ReadLineAsync(ct))!)!;
                string answer;
                switch ((string)ask["method"]!)
                {
                    case "ping": answer = JsonSerializer.Serialize(new { ok = true, pid, etabsVersion = version, documents = new[] { new { title = title(), path = "", active = true } } }); break;
                    case "activate_document": answer = BridgeServer.Activate((string)ask["title"]!, title()); break;
                    default: lock (calls) calls.Add(pid + ":" + (string)ask["name"]!); answer = JsonSerializer.Serialize(new { text = "ran in " + pid, isError = false }); break;
                }
                await server.WriteAsync(Encoding.UTF8.GetBytes(answer + "\n"), ct);
                await server.FlushAsync(ct);
                // Kept until the caller has read it and closed its end.
                try { _ = await server.ReadAsync(new byte[1], ct); } catch (IOException) { }
            }
        }
        var next = Server();
        Task.Run(async () =>
        {
            while (true)
            {
                var server = next;
                await server.WaitForConnectionAsync(ct);
                next = Server(); // the next one listens before this one is answered, so the pipe is always there
                _ = Serve(server);
            }
        }, ct);
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("several windows from outside: a chosen model's calls run in its own window, two SAP2000 windows with one title told apart by number", () =>
        {
            var folder = Temp();
            using var stop = new CancellationTokenSource();
            try
            {
                ETABSTargets.SessionsOverride = folder;
                // Live process ids for the session files: this one and two others of the PC's.
                var me = Environment.ProcessId;
                var pids = System.Diagnostics.Process.GetProcesses().Select(p => p.Id).Where(id => id != me && id > 0 && Alive(id)).Take(2).Append(me).ToList();
                Equal(3, pids.Count, "running processes to stand in");
                var (sapA, sapB, etabs) = (pids[0], pids[1], pids[2]);
                var calls = new List<string>();
                var titleA = "Untitled";
                Window(folder, sapA, "sap2000", "26.3.0", () => titleA, calls, stop.Token);
                Window(folder, sapB, "sap2000", "26.3.0", () => "Untitled", calls, stop.Token);
                Window(folder, etabs, "etabs", "23.2.0", () => "Tower", calls, stop.Token);
                var outside = new ETABSTargets(new ConnectorCaller(FromChat: false, Job: null, PreferredPid: null, Claude: null, Model: null));
                ConnectorResult Call(string name, object args) => outside.CallAsync(name, JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(args)), CancellationToken.None).GetAwaiter().GetResult();

                var list = Call("list_etabs_models", new { }).Text;
                Check(list.Contains($"SAP2000 26.3.0 (window {sapA})") && list.Contains($"SAP2000 26.3.0 (window {sapB})") && list.Contains($"ETABS 23.2.0 (window {etabs})"), "the list names each window's version and number: " + list);

                // The fault of 0.4.118: every call after a model was chosen failed, also on the model that is open.
                Check(!Call("use_etabs_model", new { model = "Tower" }).IsError, "the only model of that name is not chosen");
                var ran = Call("get_model_context", new { });
                Check(!ran.IsError && ran.Text == "ran in " + etabs, "a call after choosing the open model: " + ran.Text);

                // Two windows of one program, both with a blank model.
                var both = Call("use_etabs_model", new { model = "Untitled" });
                Check(both.IsError && both.Text.Contains("window " + sapA) && both.Text.Contains("window " + sapB), "one of two windows was taken without asking: " + both.Text);
                foreach (var pid in new[] { sapB, sapA })
                {
                    Check(!Call("use_etabs_model", new { model = "Untitled", window = pid }).IsError, "a window is not chosen by its number");
                    Equal("ran in " + pid, Call("get_model_context", new { }).Text, "the call in the chosen window");
                }
                Check(!Call("use_etabs_model", new { window = sapB }).IsError, "a window is not chosen by its number alone");
                Equal("ran in " + sapB, Call("get_model_context", new { }).Text, "the call in the window chosen by number alone");
                Check(Call("use_etabs_model", new { window = 1999999999 }).IsError, "a number no window has");

                // Another model is open there now: nothing runs on the wrong one, and the answer names the one that is open.
                Call("use_etabs_model", new { model = "Untitled", window = sapA });
                titleA = "Sibline";
                var before = calls.Count;
                var wrong = Call("delete_objects", new { });
                Check(wrong.IsError && wrong.Text.Contains("'Sibline' is") && calls.Count == before, "a call ran on another model than the chosen one: " + wrong.Text);
            }
            finally
            {
                stop.Cancel();
                ETABSTargets.SessionsOverride = null;
                Directory.Delete(folder, true);
            }
            static bool Alive(int id) { try { using var p = System.Diagnostics.Process.GetProcessById(id); return !p.HasExited; } catch (Exception) { return false; } }
        });

        yield return ("several windows from outside: the window's version and title are read from the program again, not kept from before it answered", () =>
        {
            // The wiring, read in the source: the version is asked for at each answer, and "work on this model" looks at the open one.
            string Source(string file) => File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Panel", file));
            var (bridgeText, appText) = (Source("Bridge/BridgeServer.cs"), Source("Host/App.cs"));
            Equal(3, bridgeText.Split("etabsVersion = _etabsVersion()").Length, "the window's file and its ping say the version as it is now");
            Check(appText.Contains("new BridgeServer(registry, Dispatcher, () => ETABSYear)") && appText.Contains("ETABSYear => Host.ModelWatch.Version"), "the bridge keeps the version from before the program answered");
            Check(bridgeText.Contains("return Activate(wanted, await Host.ModelWatch.TitleNow(wanted, ct)"), "choosing a model does not look at the one that is open");
            // The bridge itself, where the PC has the window types it is built with (not the build server's Linux).
            try { System.Reflection.Assembly.Load("WindowsBase, Version=8.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35"); }
            catch (Exception ex) when (ex is FileNotFoundException or FileLoadException) { return; }
            CsiProMax.Host.ModelWatch.Start(new CsiProMax.Assistant.Etabs.MemoryEtabs());
            try
            {
                var version = CsiProMax.Host.ModelWatch.Version;
                Check(version.Length > 0, "the version is not read with the model");
                Equal(version, CsiProMax.App.ETABSYear, "the version the window says");
                var title = CsiProMax.Host.ModelWatch.Current!.Title;
                Equal<string?>(title, CsiProMax.Host.ModelWatch.TitleNow(title.ToUpperInvariant(), CancellationToken.None).GetAwaiter().GetResult(), "the open model's title");
                var said = "";
                var bridge = new BridgeServer(CsiProMax.Tools.ToolRegistry.CreateDefault(), new CsiProMax.ETABS.EtabsDispatcher(), () => said);
                said = "26.3.0";
                Equal("26.3.0", (string?)JsonNode.Parse(bridge.Handle("""{"method":"ping"}""", CancellationToken.None).GetAwaiter().GetResult())!["etabsVersion"], "a version learned after the bridge was made");
                var ok = JsonNode.Parse(bridge.Handle(JsonSerializer.Serialize(new { method = "activate_document", title }), CancellationToken.None).GetAwaiter().GetResult())!;
                Check((bool?)ok["ok"] == true && ok["isError"] is null, "the open model is refused: " + ok.ToJsonString());
                var no = JsonNode.Parse(bridge.Handle("""{"method":"activate_document","title":"another"}""", CancellationToken.None).GetAwaiter().GetResult())!;
                Check((bool?)no["isError"] == true, "a model that is not open is taken");
            }
            finally { CsiProMax.Host.ModelWatch.Stop(); }
        });

        yield return ("claude desktop: the server answers initialize, lists every program's tools once, calls through and keeps stdout to JSON", () =>
        {
            var folder = Temp();
            var learned = Path.Combine(folder, "learned");
            var before = DesktopMcp.WatchMs;
            try
            {
                Catalogue(folder, "tools-etabs.json", ("get_model_context", "first program's words"), ("chat_jobs", "the chat's jobs"));
                Catalogue(folder, "tools-safe.json", ("get_model_context", "second program's words"), ("add_slab_section", "a slab"));
                DesktopMcp.WatchMs = 100;
                var input = new Lines();
                var output = new Written();
                var server = DesktopMcp.RunAsync(input, output, folder, learned, CancellationToken.None);

                input.Send("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"claude-ai","version":"1"}}}""");
                var init = output.Answer(1);
                Equal("2025-06-18", (string?)init["result"]?["protocolVersion"], "the protocol version the app asked for");
                Equal(DesktopMcp.ServerName, (string?)init["result"]?["serverInfo"]?["name"], "the server's name");
                Check(((string?)init["result"]?["instructions"] ?? "").Contains("list_etabs_models"), "the instructions say where to start");
                input.Send("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");

                input.Send("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
                var tools = output.Answer(2)["result"]!["tools"]!.AsArray();
                var names = tools.Select(t => (string)t!["name"]!).ToList();
                Check(names.Contains("list_etabs_models") && names.Contains("use_etabs_model") && names.Contains("wait_for_job"), "the connection and job tools: " + string.Join(",", names));
                Check(names.Contains("add_slab_section"), "the second program's own tool");
                Equal(1, names.Count(n => n == "get_model_context"), "a tool both programs have is listed once");
                Equal("first program's words", (string?)tools.First(t => (string)t!["name"]! == "get_model_context")!["description"], "in the first program's words");
                Check(!names.Contains("chat_jobs") && !names.Contains(PdfPartReader.ToolName), "the chat's own tools are left out");

                input.Send("not json");
                output.Wait(m => (int?)m["error"]?["code"] == -32700, "a parse error for a line that is not JSON");

                input.Send("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"etabs_promax_status","arguments":{}}}""");
                var status = output.Answer(3)["result"]!;
                Equal(true, (bool)status["isError"]!, "the setup tool's answer is a note");
                Check(((string?)status["content"]![0]!["text"] ?? "").Contains("CSI ProMax"), "it says what to do");

                input.Send("""{"jsonrpc":"2.0","id":"four","method":"ping"}""");
                output.Wait(m => (string?)m["id"]?.ToString() == "four" && m["result"] is not null, "a ping with a text id");

                // A window started after the app wrote a new catalogue: the app is told to read the list again.
                Catalogue(folder, "tools-sap2000.json", ("add_frames", "frames in 3D"));
                output.Wait(m => (string?)m["method"] == "notifications/tools/list_changed", "the list changed when a new program's catalogue arrived");
                input.Send("""{"jsonrpc":"2.0","id":5,"method":"tools/list"}""");
                Check(output.Answer(5)["result"]!["tools"]!.AsArray().Any(t => (string)t!["name"]! == "add_frames"), "the new program's tool is listed");

                input.Send(null); // the app closed the pipe
                Check(server.Wait(TimeSpan.FromSeconds(10)), "the server ends when the app closes its input");
                Check(output.Messages().All(m => (string?)m["jsonrpc"] == "2.0"), "every line written is a JSON-RPC message");
            }
            finally
            {
                DesktopMcp.WatchMs = before;
                Directory.Delete(folder, true);
            }
        });

        yield return ("claude desktop: with no catalogue yet only the setup tool is listed", () =>
        {
            var folder = Temp();
            try
            {
                var tools = DesktopMcp.Tools(folder, Path.Combine(folder, "learned"));
                Equal(ConnectorTools.StatusTool, string.Join(",", tools.Select(t => t.Name)), "the setup tool alone");
                Catalogue(folder, "tools.json", ("get_model_context", "from the shared catalogue of an older window"));
                Check(DesktopMcp.Tools(folder, Path.Combine(folder, "learned")).Any(t => t.Name == "get_model_context"), "an older window's shared catalogue still counts");
            }
            finally { Directory.Delete(folder, true); }
        });

        yield return ("claude desktop: the config gets one entry, keeps the rest, is saved once, and is never written when it isn't JSON", () =>
        {
            var folder = Temp();
            try
            {
                var file = Path.Combine(folder, "Claude", DesktopConfig.FileName);
                var dotnet = @"C:\Program Files\dotnet\dotnet.exe";
                var dll = @"C:\Users\x\Documents\CSI ProMax\CsiProMax.dll";

                Check(DesktopConfig.Add(file, dotnet, dll).EndsWith("CSI ProMax added."), "a new file");
                var made = JsonNode.Parse(File.ReadAllText(file))!;
                Equal(dotnet, (string?)made["mcpServers"]![DesktopMcp.ServerName]!["command"], "dotnet starts it");
                Equal($"{dll}|{DesktopMcp.Flag}", string.Join("|", made["mcpServers"]![DesktopMcp.ServerName]!["args"]!.AsArray().Select(a => (string)a!)), "the DLL with the server's switch");
                Check(!File.Exists(file + DesktopConfig.BackupSuffix), "nothing to keep from a file that wasn't there");
                Check(DesktopConfig.Add(file, dotnet, dll).EndsWith("was already in it."), "the same entry again changes nothing");

                // A file of the user's own, with another server, a comment and a trailing comma the app accepts.
                File.WriteAllText(file, "{\n  // mine\n  \"mcpServers\": { \"other\": { \"command\": \"node\", \"args\": [\"x.js\"] }, },\n  \"globalShortcut\": \"Ctrl+Space\"\n}");
                var original = File.ReadAllText(file);
                Check(DesktopConfig.Add(file, dotnet, dll).EndsWith("CSI ProMax added."), "added beside another server");
                var kept = JsonNode.Parse(File.ReadAllText(file))!;
                Equal("node", (string?)kept["mcpServers"]!["other"]!["command"], "the other server is kept");
                Equal("Ctrl+Space", (string?)kept["globalShortcut"], "the app's own setting is kept");
                Equal(original, File.ReadAllText(file + DesktopConfig.BackupSuffix), "the file as it was is saved beside it");
                Check(DesktopConfig.Add(file, dotnet, dll.Replace("x", "y")).EndsWith("CSI ProMax updated."), "another DLL updates the entry");
                Equal(original, File.ReadAllText(file + DesktopConfig.BackupSuffix), "and the first saved copy is not replaced");

                Check(DesktopConfig.Remove(file).EndsWith("CSI ProMax removed."), "taken out");
                var removed = JsonNode.Parse(File.ReadAllText(file))!;
                Check(removed["mcpServers"]![DesktopMcp.ServerName] is null && removed["mcpServers"]!["other"] is not null, "only our entry goes");
                Check(DesktopConfig.Remove(file).EndsWith("was not in it."), "taking it out twice");
                Check(DesktopConfig.Remove(Path.Combine(folder, "none.json")).EndsWith("was not in it.") && !File.Exists(Path.Combine(folder, "none.json")), "no file is made to take it out");

                File.WriteAllText(file, "{ not json");
                Check(DesktopConfig.Add(file, dotnet, dll).Contains(": not changed"), "a file that isn't JSON");
                Equal("{ not json", File.ReadAllText(file), "is left as it was");
                File.WriteAllText(file, "{\"mcpServers\": []}");
                Check(DesktopConfig.Add(file, dotnet, dll).Contains(": not changed"), "servers that aren't a list of servers");
            }
            finally { Directory.Delete(folder, true); }
        });

        yield return ("claude desktop: the app runs a copy of its own, moved to each newer version installed or downloaded (owner's review of PR 402)", () =>
        {
            var folder = Temp();
            try
            {
                var install = Path.Combine(folder, "CSI ProMax");
                var versions = Path.Combine(folder, "versions");
                var copies = Path.Combine(folder, "desktop-mcp");
                var file = Path.Combine(folder, "Claude", DesktopConfig.FileName);
                var other = Path.Combine(folder, "Store", DesktopConfig.FileName);
                var files = new List<string> { file, other };
                var dotnet = @"C:\Program Files\dotnet\dotnet.exe";
                Directory.CreateDirectory(Path.Combine(install, "Viewer"));
                File.Copy(typeof(DesktopConfig).Assembly.Location, Path.Combine(install, "CsiProMax.dll"));
                File.WriteAllText(Path.Combine(install, "CsiProMax.runtimeconfig.json"), "{}");
                File.WriteAllText(Path.Combine(install, "Viewer", "viewer.html"), "<html></html>");
                var installed = DesktopConfig.VersionOf(Path.Combine(install, "CsiProMax.dll"))!;

                Equal(0, DesktopConfig.Refresh(files, install, versions, copies, addWith: null).Count, "nothing happens while the app doesn't have CSI ProMax");
                Check(!Directory.Exists(copies), "and no copy is made for it");

                DesktopConfig.Refresh([file], install, versions, copies, addWith: dotnet);
                var first = Path.Combine(copies, installed.ToString());
                Equal(Path.Combine(first, "CsiProMax.dll"), DesktopConfig.EntryIn(file)?.Dll, "the app runs its own copy of the installed version, never the installed DLL");
                Equal(dotnet, DesktopConfig.EntryIn(file)?.Command, "with the dotnet that added it");
                Check(File.Exists(Path.Combine(first, "CsiProMax.runtimeconfig.json")) && File.Exists(Path.Combine(first, "Viewer", "viewer.html")), "the whole folder is copied");
                Check(File.Exists(Path.Combine(first, DesktopConfig.DoneMark)), "and marked finished");
                Check(DesktopConfig.EntryIn(other) is null, "a config without CSI ProMax is not given it by a refresh");

                // The hourly update downloads a newer version into versions\: the app moves to a copy of it.
                var newer = new Version(installed.Major, installed.Minor, installed.Build + 1);
                var download = Path.Combine(versions, newer.ToString());
                Directory.CreateDirectory(download);
                File.Copy(typeof(DesktopConfig).Assembly.Location, Path.Combine(download, "CsiProMax.dll"));
                File.WriteAllText(Path.Combine(download, CsiProMax.Update.UpdateResume.CompleteMark), newer.ToString());
                // A download that is not complete yet is not used.
                var partial = Path.Combine(versions, new Version(newer.Major, newer.Minor, newer.Build + 1).ToString());
                Directory.CreateDirectory(partial);
                File.Copy(typeof(DesktopConfig).Assembly.Location, Path.Combine(partial, "CsiProMax.dll"));

                DesktopConfig.Refresh(files, install, versions, copies, addWith: null);
                var second = Path.Combine(copies, newer.ToString());
                Equal(Path.Combine(second, "CsiProMax.dll"), DesktopConfig.EntryIn(file)?.Dll, "the app moves to a copy of the downloaded version");
                Check(Directory.Exists(download) && File.Exists(Path.Combine(download, "CsiProMax.dll")), "the download itself is left as the updater keeps it");
                Check(!Directory.Exists(first), "the copy nothing points to any more is deleted");
                Check(DesktopConfig.EntryIn(other) is null, "still not added where it wasn't");

                // The same again: nothing is copied twice.
                var made = Directory.GetCreationTimeUtc(second);
                DesktopConfig.Refresh(files, install, versions, copies, addWith: null);
                Equal(made, Directory.GetCreationTimeUtc(second), "an existing finished copy is used as it is");

                // A copy an earlier try left unfinished is made again.
                Directory.Delete(second, true);
                Directory.CreateDirectory(second);
                DesktopConfig.Refresh(files, install, versions, copies, addWith: null);
                Check(File.Exists(Path.Combine(second, DesktopConfig.DoneMark)) && File.Exists(Path.Combine(second, "CsiProMax.dll")), "an unfinished copy is replaced by a whole one");
                Check(!Directory.GetDirectories(copies).Any(d => d.Contains(".copying-")), "no half-made folder is left");
            }
            finally { Directory.Delete(folder, true); }
        });

        yield return ("claude desktop: the config files are the claude.ai app's and each Store app's", () =>
        {
            var folder = Temp();
            try
            {
                var appData = Path.Combine(folder, "Roaming");
                var local = Path.Combine(folder, "Local");
                Equal(Path.Combine(appData, "Claude", DesktopConfig.FileName), string.Join("|", DesktopConfig.Files(appData, local)), "no app folder yet: the claude.ai app's");
                Directory.CreateDirectory(Path.Combine(local, "Packages", "Claude_pzs8sxrjxfjjc"));
                Directory.CreateDirectory(Path.Combine(local, "Packages", "SomethingElse_1"));
                Equal(Path.Combine(local, "Packages", "Claude_pzs8sxrjxfjjc", "LocalCache", "Roaming", "Claude", DesktopConfig.FileName),
                    string.Join("|", DesktopConfig.Files(appData, local)), "only the Store app");
                Directory.CreateDirectory(Path.Combine(appData, "Claude"));
                Equal(2, DesktopConfig.Files(appData, local).Count, "both apps");
                Directory.CreateDirectory(Path.Combine(local, "Packages", "AnthropicPBC.Claude_fnn82j28hfe8t"));
                Check(DesktopConfig.Files(appData, local).Contains(Path.Combine(local, "Packages", "AnthropicPBC.Claude_fnn82j28hfe8t", "LocalCache", "Roaming", "Claude", DesktopConfig.FileName)),
                    "the Store app published as AnthropicPBC.Claude_...");
                Equal(3, DesktopConfig.Files(appData, local).Count, "and no package twice");
                Directory.CreateDirectory(Path.Combine(local, "Claude-Data", "anthropicpbc.claude_fnn82j28hfe8t"));
                Check(DesktopConfig.Files(appData, local).Contains(Path.Combine(local, "Claude-Data", "anthropicpbc.claude_fnn82j28hfe8t", DesktopConfig.FileName)),
                    "the Store app that moved its data to Claude-Data");
                Equal(4, DesktopConfig.Files(appData, local).Count, "all four");
            }
            finally { Directory.Delete(folder, true); }
        });
    }
}
