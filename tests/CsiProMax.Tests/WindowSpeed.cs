using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Tools;
using CsiProMax.Bridge;
using CsiProMax.Model;

/// <summary>
/// How long the Engine's window takes on a large model: opening, a plan, an elevation, the 3-D view, Select All, an edit,
/// Undo and Redo, Show Tables, a whole frame table, and forms from the menus. Brought over from Cobalt by Joey
/// (cubicrootofi), tools/Cobalt.Checks/WindowSpeedChecks.cs, with his approval (Ahmed 2026-12-31): the same stages, the
/// same ten common forms and the same one-second limit. Not one of the tests, as a time says something of the PC too:
///   dotnet run -c Release --project tests/CsiProMax.Tests -- window-speed [tower|floors|a saved model] [etabs|sap2000|safe] [all|only=words of the menu path]
/// tower: 51,240 frames in 40 stories. floors: about 42,000 slabs and 12,000 frames. all: every form of the menus, not the ten.
/// </summary>
static class WindowSpeed
{
    public static int Run(string[] args)
    {
        var memory = args.Contains("memory"); // what this program and the page hold at each stage instead of the times (Ahmed 2027-01-02: "reduce very low memory")
        args = args.Where(a => a != "memory").ToArray();
        if (memory) Held("nothing opened");
        if (memory && args.ElementAtOrDefault(0) is { } pack && pack.EndsWith(".cpmx", StringComparison.OrdinalIgnoreCase)) return args.Contains("page") ? ResultsPage(pack, args.Contains("whole")) : Results(pack);
        var name = args.ElementAtOrDefault(0) ?? "tower";
        var program = args.ElementAtOrDefault(1) ?? "etabs";
        if (ViewerCheck.FindBrowser() is not { } browser) { Console.WriteLine("No Edge or Chrome was found on this PC."); return 1; }
        var model = File.Exists(name) ? ModelFile.FromJson(File.ReadAllText(name)) : name == "floors" ? Floors() : name == "empty" ? new StructuralModel() : Bays("Tower", 20, 20, 40);
        model.Target = program;
        if (memory) Held("the model alone");
        var link = new OfflineEtabs(model);
        if (memory) Held("with its undo copy");
        var view = new LiveView();
        var gate = new object();
        using var done = new ManualResetEventSlim();
        var slow = 0;
        var profile = Path.Combine(Path.GetTempPath(), "cpm-speed-" + Guid.NewGuid().ToString("N")[..8]);
        using var server = new McpHttpServer(new McpEndpoint("CSI ProMax window speed", "1", () => "", _ => [], (_, _, _, _) => throw new InvalidOperationException("no tools here")));
        server.ViewHandler = (path, query) => path switch
        {
            "" => (Encoding.UTF8.GetBytes(view.Page(link, false).Replace("</body>", "<script>const ALL = " + (args.Contains("all") ? "true" : "false") + ", ONLY = " + JsonSerializer.Serialize(args.FirstOrDefault(a => a.StartsWith("only=", StringComparison.Ordinal))?[5..] ?? "") + ";" + (memory ? Stages : Script) + "</script></body>", StringComparison.Ordinal)), "text/html; charset=utf-8"),
            "model" => (view.Answer(link, query), "application/json"),
            _ => null,
        };
        server.ViewPost = (path, body) =>
        {
            (byte[], string)? answer = null;
            if (path == "edit")
                lock (gate)
                {
                    using var request = JsonDocument.Parse(body);
                    answer = (Encoding.UTF8.GetBytes(HandModel.Handle(link, request.RootElement.Clone()).ToJsonString()), "application/json");
                }
            else if (path == "run") answer = (Encoding.UTF8.GetBytes(EngineRun.Status(false).ToJsonString()), "application/json");
            else if (path == "speed")
            {
                var said = JsonNode.Parse(body)!;
                if (said["done"] is not null) done.Set();
                else if (said["stage"] is { } stage) Held(stage.ToString(), profile, (double?)said["js"]);
                else
                {
                    var ms = (int?)said["ms"];
                    var late = ms > 1000 && (string?)said["name"] != "Open";
                    if (late || ms is null) slow++;
                    Console.WriteLine($"{(ms is null ? "failed" : late ? "slow  " : "ok    ")} {ms,6} ms  {said["name"]}{(said["extra"] is { } x ? "  " + x : "")}");
                }
                answer = (Encoding.UTF8.GetBytes("{}"), "application/json");
            }
            return Task.FromResult(answer);
        };
        server.Start();
        var info = new ProcessStartInfo(browser) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in new[] { "--headless=new", "--no-first-run", "--no-default-browser-check", "--disable-extensions", "--enable-unsafe-swiftshader", "--remote-debugging-port=0", "--window-size=1440,900", "--js-flags=--expose-gc", "--user-data-dir=" + profile }) info.ArgumentList.Add(a);
        if (!OperatingSystem.IsWindows()) info.ArgumentList.Add("--no-sandbox");
        info.ArgumentList.Add(server.ViewUrl);
        using var process = Process.Start(info)!;
        process.BeginErrorReadLine(); process.BeginOutputReadLine();
        try
        {
            if (!done.Wait(TimeSpan.FromMinutes(args.Contains("all") ? 10 : 3))) { Console.WriteLine("failed: the page did not finish in time"); slow++; }
        }
        finally
        {
            try { process.Kill(true); process.WaitForExit(5000); if (Directory.Exists(profile)) Directory.Delete(profile, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { /* the browser's own scratch folder */ }
        }
        Console.WriteLine(slow == 0 ? "All within a second." : $"{slow} over a second or failed.");
        return slow == 0 ? 0 : 1;
    }

    /// <summary>One line: this program's memory as it stands and what of it is really in use, and the page's processes (Linux names them by their command line).</summary>
    private static void Held(string stage, string? profile = null, double? script = null)
    {
        static double Mb(double b) => b / 1048576;
        using var own = Process.GetCurrentProcess();
        double all = own.WorkingSet64, kept = GC.GetGCMemoryInfo().TotalCommittedBytes, live = GC.GetTotalMemory(true);
        var page = new SortedDictionary<string, double>();
        if (profile is not null && OperatingSystem.IsLinux())
            foreach (var at in Directory.GetDirectories("/proc").Where(d => int.TryParse(Path.GetFileName(d), out _)))
                try
                {
                    var line = File.ReadAllText(at + "/cmdline");
                    if (!line.Contains(profile)) continue;
                    var kind = System.Text.RegularExpressions.Regex.Match(line, "--type=([a-z-]+)") is { Success: true } t ? t.Groups[1].Value : "browser";
                    var own2 = File.ReadLines(at + "/smaps_rollup").Where(l => l.StartsWith("Private_", StringComparison.Ordinal) && !l.StartsWith("Private_Hugetlb", StringComparison.Ordinal)).Sum(l => double.Parse(l.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]) * 1024);
                    page[kind] = page.GetValueOrDefault(kind) + own2;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { }
        Console.WriteLine($"{stage,-34} program {Mb(all),6:N0} MB ({Mb(kept):N0} kept by .NET, {Mb(live):N0} in use)" + (page.Count > 0 ? $"   page {Mb(page.Values.Sum()),6:N0} MB ({string.Join(", ", page.Select(x => $"{x.Key} {Mb(x.Value):N0}"))}; script {Mb(script ?? 0):N0})" : ""));
    }

    /// <summary>A pack's tables as a Run holds them: an object for every value as it was up to 0.5.3, and as the text they are written in (PackRows).</summary>
    private static int Results(string file)
    {
        static List<(string Name, List<string[]> Rows)> Read(string file) =>
            (CsiProMax.Assistant.Tools.Pack.Read(File.ReadAllBytes(file))["tables"] as JsonObject ?? []).Select(t => (t.Key, CsiProMax.Assistant.Tools.PackRows.Texts(t.Value?["rows"] as JsonArray))).ToList();
        var tables = Read(file);
        Held($"{tables.Count} tables, {tables.Sum(t => (long)t.Rows.Sum(r => r.Length)):N0} values, as read");
        long before = GC.GetTotalMemory(true);
        var old = tables.Select(t => new JsonArray(t.Rows.Select(r => (JsonNode)new JsonArray(r.Select(v => (JsonNode)v).ToArray())).ToArray())).ToList();
        var nodes = GC.GetTotalMemory(true) - before;
        var wrong = 0;
        var clock = Stopwatch.StartNew(); var now = tables.Select(t => CsiProMax.Assistant.Tools.PackRows.Of(t.Rows)).ToList(); var ms = clock.ElapsedMilliseconds;
        var text = GC.GetTotalMemory(true) - before - nodes;
        clock.Restart(); for (var i = 0; i < old.Count; i++) { if (old[i].ToJsonString() != now[i].ToJsonString()) wrong++; }
        Console.WriteLine($"an object for every value {nodes / 1048576:N0} MB, as text {text / 1048576:N0} MB (made in {ms} ms); tables that differ: {wrong}");
        clock.Restart(); var all = tables.Sum(t => t.Rows.Count) - now.Sum(a => CsiProMax.Assistant.Tools.PackRows.Each(a).Count()); Console.WriteLine($"read row by row in {clock.ElapsedMilliseconds} ms, rows missing: {all}");
        return wrong == 0 && all == 0 ? 0 : 1;
    }

    /// <summary>The page with a pack's results as a Run hands them over: their time, what the page holds, and which large tables are read for what ("whole": as up to 0.5.3).</summary>
    private static int ResultsPage(string file, bool whole)
    {
        if (ViewerCheck.FindBrowser() is not { } browser) return 1;
        var profile = Path.Combine(Path.GetTempPath(), "cpm-speed-" + Guid.NewGuid().ToString("N")[..8]);
        using var done = new ManualResetEventSlim();
        using var server = new McpHttpServer(new McpEndpoint("CSI ProMax window speed", "1", () => "", _ => [], (_, _, _, _) => throw new InvalidOperationException("no tools here")));
        var bare = Pack.Read(File.ReadAllBytes(file)); bare["tables"] = new JsonObject();
        var page = Encoding.UTF8.GetBytes(Pack.ViewerHtml(bare).Replace("</body>", "<script>window.cpmLive = true;" + ResultStages + "</script></body>"));
        bare = null;
        server.ViewHandler = (path, query) => path switch { "" => (page, "text/html; charset=utf-8"), "rows" => Rows(query) is { } rows ? (rows, "application/json") : null, _ => null };
        server.ViewPost = (path, body) =>
        {
            var answer = new JsonObject();
            if (path == "run" && Encoding.UTF8.GetString(body).Contains("take")) { answer["pack"] = Pack.Read(File.ReadAllBytes(file)); var clock = Stopwatch.StartNew(); if (!whole) answer = LaterRows.Given(answer); Console.WriteLine($"large tables put on the disk: {LaterRows.Held}, {clock.ElapsedMilliseconds} ms"); }
            else if (path == "speed")
            {
                var said = JsonNode.Parse(body)!;
                if (said["done"] is not null) done.Set(); else if (said["stage"] is { } stage) Held(stage.ToString(), profile, (double?)said["js"]); else Console.WriteLine("  " + said["say"]);
            }
            return Task.FromResult<(byte[], string)?>((PackRows.Utf8(answer), "application/json"));
        };
        static byte[]? Rows(string query) { var clock = Stopwatch.StartNew(); var rows = LaterRows.Answer(query); if (query.Contains("with=")) Console.WriteLine($"    {query}: {rows?.Length:N0} bytes in {clock.ElapsedMilliseconds} ms"); return rows; }
        server.Start();
        var info = new ProcessStartInfo(browser) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in new[] { "--headless=new", "--no-first-run", "--disable-extensions", "--enable-unsafe-swiftshader", "--remote-debugging-port=0", "--window-size=1440,900", "--js-flags=--expose-gc", "--enable-precise-memory-info", "--user-data-dir=" + profile }) info.ArgumentList.Add(a);
        if (!OperatingSystem.IsWindows()) info.ArgumentList.Add("--no-sandbox");
        info.ArgumentList.Add(server.ViewUrl);
        using var process = Process.Start(info)!;
        process.BeginErrorReadLine(); process.BeginOutputReadLine();
        done.Wait(TimeSpan.FromSeconds(100));
        try { process.Kill(entireProcessTree: true); process.WaitForExit(5000); Directory.Delete(profile, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { }
        return done.IsSet ? 0 : 1;
    }

    private const string ResultStages = """
    (async function () {
      const wait = ms => new Promise(r => setTimeout(r, ms)), tell = o => fetch("speed", {method: "POST", headers: {"X-CPM-View": "1"}, body: JSON.stringify(o)}).catch(() => {});
      const stage = async name => { if (window.gc) gc(); await wait(300); await tell({stage: name, js: performance.memory && performance.memory.usedJSHeapSize}); };
      addEventListener("error", e => tell({say: "ERROR " + e.message}));
      const open = XMLHttpRequest.prototype.open; XMLHttpRequest.prototype.open = function (m, u, a) { if (/part=0/.test(u)) tell({say: u + " read for " + new Error().stack.split("\n").slice(2, 9).map(x => x.trim().split(" ").slice(1, 2)[0]).join(" < ")}); return open.call(this, m, u, a); };
      while (typeof frames === "undefined" || !frames.length) await wait(50);
      await wait(1000); await stage("the window, no results");
      const timed = async (name, f) => { const t = performance.now(); let r; try { r = await f(); } catch (e) { r = "ERR " + e.message; } await tell({say: name + ": " + Math.round(performance.now() - t) + " ms" + (typeof r === "string" ? "  " + r : "")}); };
      let j; await timed("results taken", async () => { j = await enginePost({take: true}); });
      await timed("put on the model", () => { engine.res = j.pack; engine.from = "x"; j = null; load(engine.base || P, true); buildTree(); });
      await wait(6000); await stage("the results on the model");
      const big = Object.values(P.tables).sort((a, b) => b.rows.length * b.fields.length - a.rows.length * a.fields.length);
      await timed("Show Tables", () => { fillTables(); etrTableViewer([big[big.length - 1].name]); }); await wait(300);
      for (const f of (window.STEPS || [])) await timed(f[0], f[1]);
      const sum = (m, f) => { let n = 0, a = 0; for (const x of m.values()) for (const y of f(x)) { n++; a += Math.abs(y); } return m.size + " joints or members, " + n + " values, " + a.toPrecision(12); };
      for (const k of [[...shellRes.keys()][1], [...shellRes.keys()][1], [...shellRes.keys()].pop()]) await timed("shell contour of " + k, () => sum(shellRes.get(k), o => Object.values(o).flat()));
      for (const k of [[...disp.keys()][1], [...disp.keys()].pop()]) await timed("movements of " + k, () => sum(disp.get(k), d => [...d, ...(d.turn || [])]));
      await timed("lists of load cases", () => [shellRes, disp, dispSteps, forces].map(m => m.size + " " + [...m.keys()].join("|").length).join(", "));
      await stage("after two contours");
      await timed("the joints' movements, deformed shape", () => { const s = Object.values(P.tables).find(t => norm(t.name) === "jointdisplacements"); return tableCases(s).length + " load cases"; });
      await timed("an area's rows of every table", () => { const r = objectRows(areas[5]); return r.map(x => x.rows.length).join(" "); });
      await timed("a joint's rows of every table", () => { const r = jointRows(String(points[9][0])); return r.map(x => x.rows.length).join(" "); });
      await timed("a beam's forces, all cases", () => [...forces.keys()].filter(c => forces.get(c).has(frames[5].name)).length + "");
      await timed("a large table opened: " + big[0].name, () => { etrTableViewer([big[0].name]); }); await wait(1500);
      await timed("the same again", () => { etrTableViewer([big[0].name]); }); await wait(3000); await stage("with that table open");
      await timed("every shell case", () => { let a = 0, n = 0; for (const m of [...shellRes.values()]) for (const o of m.values()) for (const e of Object.values(o)) { n++; a += Math.abs(e[0]) / e[1]; } return n + " values, " + a.toPrecision(12); });
      await tell({done: true});
    })();
    """;

    private const string Stages = """
    (async function () {
      const wait = ms => new Promise(r => setTimeout(r, ms)), tell = o => fetch("speed", {method: "POST", headers: {"X-CPM-View": "1"}, body: JSON.stringify(o)}).catch(() => {});
      const stage = async name => { if (window.gc) gc(); await wait(300); await tell({stage: name, js: performance.memory && performance.memory.usedJSHeapSize}); };
      while (typeof frames === "undefined" || typeof hmDefs !== "function") await wait(25);
      for (let i = 0; i < 40 && !frames.length && !areas.length; i++) await wait(200);
      if (!frames.length && areas.length === 0) { await wait(7000); await stage("the window, an empty model"); await tell({done: true}); return; }
      await wait(7000); await stage("the model opened");
      await hmDefs(true); await wait(2000); await stage("its definitions read by the page");
      const f = frames[100], name = f.name, was = f.section, other = P.model.frame_sections.find(s => s !== was);
      for (let i = 0; i < 50; i++) await hmRun("set_section", {frames: [name], section: i % 2 ? was : other});
      await wait(7000); await stage("after 50 edits");
      for (let i = 0; i < 25; i++) await hmRun("undo");
      await wait(7000); await stage("after 25 undos");
      await hmRun("set_section", {frames: frames.slice(0, 10000).map(x => x.name), section: other}); await wait(7000); await stage("after an edit of 10,000 frames");
      const list = etrAllTables(), big = Object.keys(list).sort((a, b) => list[b].rows.length - list[a].rows.length)[0];
      etrTableViewer([big]); await wait(3000); await stage("its largest table open: " + big.slice(0, 20));
      await tell({done: true});
    })();
    """;

    private static StructuralModel Bays(string name, int x, int y, int stories) =>
        Templates.ConcreteFrame(name, Enumerable.Repeat(6.0, x).ToArray(), Enumerable.Repeat(6.0, y).ToArray(), stories, 3.2);

    private static StructuralModel Floors()
    {
        var m = Bays("Floors", 32, 33, 40);
        // Few frames under many slabs, as a building of flat slabs drawn piece by piece has them.
        var keep = m.LineAssigns.Take(11_915).ToList();
        m.LineAssigns.Clear(); m.LineAssigns.AddRange(keep);
        return m;
    }

    private const string Script = """
    (async function () {
      const tell = o => fetch("speed", {method: "POST", headers: {"X-CPM-View": "1"}, body: JSON.stringify(o)}).catch(() => {}), wait = ms => new Promise(r => setTimeout(r, ms));
      const painted = () => new Promise(r => requestAnimationFrame(() => setTimeout(() => { if (gl) gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array(4)); r(); }))); // the graphics card done too
      const errors = []; window.addEventListener("error", e => errors.push(e.message)); window.addEventListener("unhandledrejection", e => errors.push(String(e.reason && e.reason.message || e.reason)));
      async function time(name, body, extra) {
        const t = performance.now(), had = errors.length;
        try {
          await body(); await painted();
          const ms = Math.round(performance.now() - t);
          await tell(errors.length > had ? {name, extra: errors.slice(had).join("; ")} : {name, ms, extra: extra && extra()});
        } catch (e) { await tell({name, extra: String(e && e.message || e)}); }
      }
      const must = (ok, what) => { if (!ok) throw new Error(what); };
      const close = () => document.querySelectorAll(".dlg").forEach(d => d.close ? d.close() : d.remove());
      while (typeof frames === "undefined" || !frames.length || typeof hmDefs !== "function") await wait(25);
      await painted();
      await tell({name: "Open", ms: Math.round(performance.now()), extra: `${frames.length} frames, ${points.length} joints, ${areas.length} shells, drawn by ${(e => e ? gl.getParameter(e.UNMASKED_RENDERER_WEBGL) : "?")(gl.getExtension("WEBGL_debug_renderer_info"))}`});
      await hmDefs(true); await wait(1500); // what the page asks for once, in the background, after it opens
      const p = panes[active];
      await time("Plan", () => { active = panes.indexOf(p); setMode(p, "plan"); setStory(stories[stories.length - 1].name); });
      await time("Elevation", () => setLine(grids.Y[1]), () => visOf(panes[active]).reduce((n, v) => n + v, 0) + " objects in " + panes[active].mode);
      close();
      await time("3D", () => { setMode(panes[active], "3d"); });
      setMode(panes[active], "plan"); active = Math.max(0, panes.findIndex(x => x.mode === "3d")); await painted(); await wait(300); // as the page opens: a plan and the 3-D view, which is the active one
      await time("SelectAll", () => { act("selAll"); must(sel.size >= frames.length, "not all were selected"); });
      act("selNone"); await painted(); await wait(700); // the lists follow the selection a little later: not the edit's time
      const f = frames[100], was = f.section, name = f.name, other = P.model.frame_sections.find(s => s !== was);
      const now = () => frames.find(x => x.name === name).section;
      // Until the picture shows the change; what the page asks for after it is let end before the next one. "handed over" is when the page
      // had given its picture to the graphics card: the rest is the drawing itself, long where there is no card.
      let shows = null, given = 0; const real = render; render = function () { const r = real.apply(this, arguments); if (shows && shows()) { shows = null; given = performance.now(); } return r; };
      let listed = 0; const notes = drawComments; drawComments = function () { notes.apply(this, arguments); listed = performance.now(); }; // the last of the lists
      const step = async (label, run, seen) => {
        let going; const from = performance.now(); shows = seen;
        listed = 0;
        await time(label, async () => { going = run(); while (shows) await wait(2); }, () => "handed over at " + Math.round(given - from) + " ms");
        await going; await wait(1400); // the lists, and the whole drawing that follows a partly kept one 0.6 s later (sceneTimer), long where there is no card
        if (listed) await tell({name: label + ", the lists beside it", ms: Math.round(listed - from)});
      };
      await step("Edit", () => hmRun("set_section", {frames: [name], section: other}), () => now() === other);
      await step("Undo", () => hmRun("undo"), () => now() === was);
      await step("Redo", () => hmRun("redo"), () => now() === other);
      await step("Edit back", () => hmRun("set_section", {frames: [name], section: was}), () => now() === was);
      await step("Edit again", () => hmRun("set_section", {frames: [name], section: other}), () => now() === other);
      await hmRun("undo"); await hmRun("undo"); await wait(1400);
      const x0 = f.a[0], at = () => (frames.find(x => x.name === name) || {a: [x0]}).a[0], count = frames.length;
      await step("Delete a frame", () => hmRun("delete_objects", {frames: [name]}), () => frames.length < count);
      await step("Undo the delete", () => hmRun("undo"), () => frames.length === count);
      await hmRun("undo"); await wait(1200);
      const all = [], walk = (list, at) => { for (const it of list || []) { if (!Array.isArray(it)) continue; if (Array.isArray(it[1])) walk(it[1], at + "/" + it[0]); else if (typeof it[1] === "string" && !it[3]) all.push([at + "/" + it[0], it[1]]); } };
      const m = menus(); for (const k of Object.keys(m)) if (Array.isArray(m[k])) walk(m[k], k);
      const forms = async (label, doIt) => {
        let note;
        await time(label, async () => { hmSay(""); const was = $("hint").textContent; doIt(); for (let i = 0; i < 1000 && !document.querySelector(".dlg") && $("hint").textContent === was; i++) await wait(5); if (!document.querySelector(".dlg")) { must($("hint").textContent !== was, "no form opened"); note = "said: " + $("hint").textContent; } }, () => note);
        close(); await wait(30);
      };
      const tables = all.find(x => /Show Tables/.test(x[0])); if (tables) await forms(tables[0], () => act(tables[1]));
      const list = etrAllTables(), sum = Object.keys(list).find(n => /^Frame (Assignments - Summary|Section Assignments|Assigns)/.test(n)) || Object.keys(list).sort((a, b) => list[b].rows.length - list[a].rows.length)[0];
      await forms("Table: " + sum, () => etrTableViewer([sum]));
      const common = [/^View\/Set Display Options/, /Material/, /(Frame Sections|Beam Sections|Beam Properties)/, /(Slab Sections|Area Sections|Slab Properties|Slab and Wall Sections)/, /(Wall Sections|Wall Properties)/, /(Diaphragms|Joint Constraints)\.\.\./, /Mass Source/, /^Define\/.*Load Patterns/, /^Define\/.*Load Cases/, /^Define\/.*Load Combinations/];
      // Left out of "all": what asks the PC for a file, a printer or another program, or starts a run.
      const leave = /^File|Import|Export|Print|Capture|Run |Open|Save|Picture|Video|Report|Update|Help|License|Chat|Excel/i;
      const only = ONLY;
      const pick = only ? all.filter(x => new RegExp(only, "i").test(x[0]) && /\.\.\.$/.test(x[0])) : ALL ? all.filter(x => /\.\.\.$/.test(x[0]) && !leave.test(x[0]) && !/^(t|r|o):/.test(x[1])) : common.map(re => all.find(x => /\.\.\.$/.test(x[0]) && re.test(x[0]))).filter(Boolean);
      const no = ALL ? common.filter(re => !all.some(x => re.test(x[0]))) : [];
      for (const [label, a] of pick) {
        if ((ALL || only) && /^(Assign|Edit)/.test(label)) { sel.clear(); selJ.clear(); if (/^Assign\/Joint/.test(label)) selJ.add(String(points[100][0])); else sel.add(/^Assign\/(Shell|Area|Slab)/.test(label) ? areas[100].id : frames[100].id); selChanged(); await painted(); await painted(); }
        await forms(label, () => act(a));
      }
      await tell({done: true});
    })();
    """;
}
