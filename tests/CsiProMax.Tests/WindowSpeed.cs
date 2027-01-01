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
        var name = args.ElementAtOrDefault(0) ?? "tower";
        var program = args.ElementAtOrDefault(1) ?? "etabs";
        if (ViewerCheck.FindBrowser() is not { } browser) { Console.WriteLine("No Edge or Chrome was found on this PC."); return 1; }
        var model = File.Exists(name) ? ModelFile.FromJson(File.ReadAllText(name)) : name == "floors" ? Floors() : Bays("Tower", 20, 20, 40);
        model.Target = program;
        var link = new OfflineEtabs(model);
        var view = new LiveView();
        var gate = new object();
        using var done = new ManualResetEventSlim();
        var slow = 0;
        using var server = new McpHttpServer(new McpEndpoint("CSI ProMax window speed", "1", () => "", _ => [], (_, _, _, _) => throw new InvalidOperationException("no tools here")));
        server.ViewHandler = (path, query) => path switch
        {
            "" => (Encoding.UTF8.GetBytes(view.Page(link, false).Replace("</body>", "<script>const ALL = " + (args.Contains("all") ? "true" : "false") + ", ONLY = " + JsonSerializer.Serialize(args.FirstOrDefault(a => a.StartsWith("only=", StringComparison.Ordinal))?[5..] ?? "") + ";" + Script + "</script></body>", StringComparison.Ordinal)), "text/html; charset=utf-8"),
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
        var profile = Path.Combine(Path.GetTempPath(), "cpm-speed-" + Guid.NewGuid().ToString("N")[..8]);
        server.Start();
        var info = new ProcessStartInfo(browser) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in new[] { "--headless=new", "--no-first-run", "--no-default-browser-check", "--disable-extensions", "--enable-unsafe-swiftshader", "--remote-debugging-port=0", "--window-size=1440,900", "--user-data-dir=" + profile }) info.ArgumentList.Add(a);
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
