using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Bridge;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Every form of every menu, as an engineer uses it: opened in a browser on one small model per program, one value changed, OK, and the model
/// saved into the program's own file and read back. A value that is refused at the save, or is not in the file that is read back, fails the test
/// before a release (Ahmed 2027-01-02, after the full test of 0.5.3 found the same kinds of fault again; from that test's own script, full-053/sweep).
/// What is known and not corrected yet stands in samples/form-sweep-known.txt with its number in the faults list; take a line out with its correction.
/// </summary>
static class FormSweepTests
{
    // Model, form and answer of one save.
    sealed record Found(string Form, string Said);

    const string Script = """
    (async () => {
      const SKIP = __SKIP__, ONLY = __ONLY__, FROM = __FROM__, EVERY = __EVERY__, items = [], errs = [], sent = []; let busy = 0;
      const wait = ms => new Promise(r => setTimeout(r, ms));
      window.addEventListener("error", e => errs.push(String(e.message)));
      window.addEventListener("unhandledrejection", e => errs.push(String(e.reason && e.reason.message || e.reason)));
      const post = hmPost; hmPost = async a => { busy++; const r = await post(a).finally(() => busy--); sent.push([a.tool, JSON.stringify(a.args || {}), r && r.ok ? "ok" : String(r && r.error)]); return r; };
      const reads = /^(list|program_forms|model_|design_codes|section_properties|query|read_|.*_definitions$|definition_data$|e2k_items$|extra_def|sap_object_data|sap_foundation_properties)/;
      const edits = () => sent.filter(s => s[0] && !reads.test(s[0]) && s[2] === "ok");
      const seen = e => e.offsetWidth > 0 && !e.disabled && !e.readOnly;
      const top = () => [...document.querySelectorAll(".dlg")].filter(d => d.getClientRects().length).pop();
      const title = () => { const d = top(); return d ? (d.querySelector(".dh,.dt") || d).textContent.trim().slice(0, 70) : ""; };
      const press = re => { const d = top(), b = d && [...d.querySelectorAll("button")].find(b => re.test(b.textContent.trim()) && seen(b)); if (b) b.click(); return b ? b.textContent.trim() : ""; };
      const close = () => { document.querySelectorAll(".dlg").forEach(d => { const x = d.querySelector(".dt .x"); if (x) x.click(); else d.remove(); }); document.querySelectorAll(".dlg").forEach(d => d.remove()); hideMenus(); try { if (tool !== "select") act("t:select"); } catch { } };
      const fire = e => { e.dispatchEvent(new Event("input", {bubbles: true})); e.dispatchEvent(new Event("change", {bubbles: true})); };
      // One value of the form on top: its first number, else its first tick, choice or list.
      const change = () => {
        const d = top(); if (!d) return "";
        const n = [...d.querySelectorAll("input")].filter(e => seen(e) && /^(text|number|)$/.test(e.getAttribute("type") || "") && e.value.trim() !== "" && !isNaN(+e.value.replace(/,/g, ""))), e = n.find(x => +x.value) || n[0];
        if (e) { const was = e.value, v = +was.replace(/,/g, ""); e.focus(); e.value = String(Number.isInteger(v) && v < 100 ? v + 1 : +(v * 1.1).toPrecision(4)); fire(e); e.blur(); return was + " to " + e.value; }
        const c = [...d.querySelectorAll("input[type=checkbox]")].find(seen); if (c) { c.click(); return "a tick"; }
        const r = [...d.querySelectorAll("input[type=radio]")].find(x => seen(x) && !x.checked); if (r) { r.click(); return "a choice"; }
        const s = [...d.querySelectorAll("select")].find(x => seen(x) && x.options.length > 1); if (s) { s.selectedIndex = (s.selectedIndex + 1) % s.options.length; fire(s); return "a list"; }
        return "";
      };
      // A beam, a floor and a joint; a column or a wall for a form that is about those.
      const pick = name => { sel.clear(); selJ.clear(); const f = frames.findIndex(o => o.kind === (/Column|Brace/.test(name) ? "column" : "beam")), a = areas.findIndex(o => o.kind === (/Wall|Pier|Spandrel/.test(name) ? "wall" : "floor")); if (frames.length) sel.add(Math.max(f, 0) + 1); if (areas.length) sel.add(Math.max(a, 0) + frames.length + 1); const j = [...pointXyz.keys()][0]; if (j !== undefined) selJ.add(j); selChanged(); };
      const ok = async () => { for (let k = 0; k < 4 && top(); k++) { const was = top(), b = press(/^(OK|Done|Yes)$/); await wait(450); if (!b || top() === was) break; } };
      const sweep = async () => {
        await wait(2500);
        const all = [], walk = (l, p) => { for (const i of l || []) { if (!i) continue; const n = p + " > " + String(i[0]).replace(/<[^>]*>/g, ""); if (Array.isArray(i[1])) walk(i[1], n); else if (/\.\.\.$/.test(n)) all.push([n, i[1]]); } }, M = menus();
        for (const m of ["Edit", "Define", "Draw", "Assign", "Analyze", "Design", "Options"]) walk(M[m], m);
        const mine = all.filter(([n], k) => (ONLY ? n.includes(ONLY) : [...n].reduce((h, c) => (h * 31 + c.charCodeAt(0)) % 99991, 7) % EVERY === FROM));
        for (const [name, a] of mine) {
          document.documentElement.dataset.step = (items.length + 1) + " " + name;
          if (SKIP.includes(name)) { items.push({name, ok: true, detail: "known to hang", skipped: true}); continue; }
          errs.length = sent.length = 0; let did = "", fail = "";
          try {
            pick(name); Promise.resolve(act(a)).catch(e => errs.push(String(e && e.message || e))); await wait(600);
            if (top()) { const t = title(); if (press(/^Modify(\/Show)?\b.*/)) await wait(450); did = change(); if (!did && press(/^Add\b/)) { await wait(450); did = change(); } if (press(/^Modify( Load( Pattern)?)?$/)) await wait(200); await ok(); if (!edits().length && top()) did += ", not taken: " + (top().querySelector(".err") || $("hint")).textContent.slice(0, 120); }
            const quiet = async () => { for (let k = 0, n = 0; k < 200 && n < 4; k++) { await wait(50); n = busy ? 0 : n + 1; } }; await quiet();
            close();
            if (edits().length) { const r = await (await fetch("sweep-save", {method: "POST", body: name, headers: {"Content-Type": "application/json", "X-CPM-View": "1"}})).json(); if (r.said || !r.saved) fail = r.said || "the save did not answer: " + JSON.stringify(r); if (window.cpmPull) await window.cpmPull(); }
          } catch (e) { fail = "it threw: " + (e && e.message || e); }
          if (!fail && errs.length) fail = "the page reported: " + errs.join("; ").slice(0, 300);
          items.push({name, ok: !fail, detail: (fail ? fail + " | " : "") + did + (edits().length ? " | " + edits().map(s => s[0] + " " + s[1]).join(" || ").slice(0, 300) : ""), skipped: !edits().length && !fail});
          close(); await wait(60);
        }
      };
      await sweep().catch(e => items.push({name: "the sweep", ok: false, detail: String(e && e.message || e), skipped: false}));
      const out = document.createElement("script"); out.type = "application/json"; out.id = "cpm-selfcheck"; out.textContent = JSON.stringify({items}).replace(/</g, "\\u003c"); document.body.appendChild(out);
    })();
    """;

    /// <summary>A small model with a beam, columns, a floor and a wall, saved as the program's own file.</summary>
    static string Small(string program, string dir)
    {
        var link = new OfflineEtabs(); if (program != "etabs") link.StartFor(program);
        if (program == "sap2000") ModelerTools.All.Single(x => x.Name == "new_model").Run(JsonDocument.Parse("""{"title":"Untitled","program":"sap2000","template":"concrete_frame","x_spans":[6,6],"y_spans":[6],"stories":2}""").RootElement, link);
        link.Edit(m =>
        {
            while (m.Stories.Count < (program == "safe" ? 2 : 3)) m.AddStory("Story" + m.Stories.Count, m.FromMetres(3));
            double L(double metres) => m.FromMetres(metres);
            string Frame(string a, string b) => (m.FrameSections.Find(x => x.Name.Contains(a)) ?? m.FrameSections.Find(x => x.Name.Contains(b)) ?? m.FrameSections[0]).Name;
            var wall = m.ShellSections.Find(x => x.Name.StartsWith("Wall")); var slab = m.ShellSections.Find(x => x.Name.StartsWith("Slab")) ?? m.ShellSections[0];
            if (program != "sap2000")
                foreach (var s in m.Stories.Skip(1).Select(s => s.Name).ToList())
                {
                    foreach (var (x, y) in new[] { (0, 0), (6, 0), (6, 6), (0, 6) }) m.AddColumn(L(x), L(y), s, Frame("Col", "COL"));
                    foreach (var (a, b, c, d) in new[] { (0, 0, 6, 0), (6, 0, 6, 6), (0, 6, 6, 6) }) m.AddBeam(L(a), L(b), L(c), L(d), s, Frame("Bm", "Beam"));
                }
            m.AddSlab([(L(0), L(0)), (L(6), L(0)), (L(6), L(6)), (L(0), L(6))], m.Stories[1].Name, slab.Name);
            if (wall is not null) m.AddWall(L(0), L(6), L(6), L(6), m.Stories[1].Name, wall.Name);
            return 0;
        });
        var path = Path.Combine(dir, "sweep" + BlankFiles.Extension(program)); link.SaveAsProgramFile(path); return path;
    }

    /// <summary>What the save of <paramref name="model"/> refuses or loses; null when the file read back is the model.</summary>
    static string? Lost(string program, string file, StructuralModel model, string to)
    {
        var copy = ModelFile.FromJson(ModelFile.ToJson(model));
        try
        {
            if (program == "sap2000") { var s = SdbSave.Save(file, copy, to); if (s.Refused.Count > 0) return string.Join("; ", s.Refused); return s.Written || ModelFile.ToJson(ProgramModelOpen.ReadItself(file)!.Model) == ModelFile.ToJson(model) ? null : "the model changed and nothing was written"; }
            var r = EdbSave.Save(file, copy, to);
            if (r.Refused.Count > 0) return string.Join("; ", r.Refused);
            if (!r.Written || EngineCases.Reopened(to, model) is not { } apart) return null;
            if (!System.Text.RegularExpressions.Regex.IsMatch(apart, @"^\d+ differences: ")) return apart;
            // A program form's own table goes into the file and not into the Engine's text, so only what the form changed in that text is asked
            // of the file: a new line it has not got, or an old one it still has. The file keeps a number in seven digits (1.1699999959E-05 is 0.0000117).
            static string Seven(string line) => string.Join(" ", line.Split(' ').Select(w => double.TryParse(w, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v.ToString("G6", System.Globalization.CultureInfo.InvariantCulture) : w));
            var changed = EdbSave.Differences(ProgramModelOpen.ReadItself(file)!.Model, model).Select(Seven).ToHashSet();
            var left = EdbSave.Differences(ProgramModelOpen.ReadItself(to)!.Model, model).Select(Seven).ToList();
            // A line the file says more of is there; a line that is now the same on both sides too.
            var file2 = left.Where(l => l.StartsWith("only in the file: ", StringComparison.Ordinal)).Select(l => l[18..]).ToList();
            var engine = left.Where(l => l.StartsWith("only in the Engine: ", StringComparison.Ordinal)).Select(l => l[20..]).ToList();
            left = [.. left.Where(changed.Contains).Where(l => l[12] == 'f' ? !engine.Exists(e => l[18..].StartsWith(e, StringComparison.Ordinal)) : !file2.Exists(f => f.StartsWith(l[20..], StringComparison.Ordinal)))];
            left.RemoveAll(l => l.Contains(": POINTASSIGN ", StringComparison.Ordinal) && l.EndsWith(" USERJOINT \"Yes\"", StringComparison.Ordinal));
            return left.Count == 0 ? null : string.Join(" | ", left);
        }
        catch (Exception x) when (x is not OutOfMemoryException) { return "ERR " + x.Message; }
    }

    static IReadOnlyList<ViewerCheck.Item> Sweep(string program, int from, int every, IReadOnlyList<string> skip, string? only)
    {
        var dir = Directory.CreateTempSubdirectory("cpm-sweep-").FullName;
        try
        {
            var file = Small(program, dir);
            var link = new OfflineEtabs(ProgramModelOpen.ReadItself(file)!.Model, file);
            var (gate, view) = (new object(), new LiveView());
            var script = Script.Replace("__SKIP__", JsonSerializer.Serialize(skip)).Replace("__ONLY__", JsonSerializer.Serialize(only)).Replace("__FROM__", from.ToString()).Replace("__EVERY__", every.ToString());
            using var server = new McpHttpServer(new McpEndpoint("CSI ProMax form sweep", "1", () => "", _ => [], (_, _, _, _) => throw new InvalidOperationException("no tools here")));
            server.ViewHandler = (path, query) =>
            {
                lock (gate)
                    return path switch
                    {
                        "" => (Encoding.UTF8.GetBytes(view.Page(link, false).Replace("</body>", "<script>" + script + "</script></body>", StringComparison.Ordinal)), "text/html; charset=utf-8"),
                        "model" => (view.Answer(link, query), "application/json"),
                        _ => null,
                    };
            };
            server.ViewPost = (path, body) =>
            {
                JsonNode? answer = null;
                lock (gate)
                {
                    if (path == "edit") { using var request = JsonDocument.Parse(body); answer = HandModel.Handle(link, request.RootElement.Clone()); }
                    else if (path == "run") answer = EngineRun.Status(false);
                    else if (path == "chat") answer = JsonNode.Parse("""{"off":true}""");
                    else if (path == "sweep-save")
                    {
                        // Each form starts from the file as it was: a refusal names the form that made it, and nothing adds up.
                        answer = new JsonObject { ["saved"] = true, ["said"] = Lost(program, file, link.Model, Path.Combine(dir, "saved" + Path.GetExtension(file))) };
                        using var undo = JsonDocument.Parse("""{"undo":1}""");
                        for (var k = 0; k < 20 && HandModel.Handle(link, undo.RootElement)["ok"]?.GetValue<bool>() == true; k++) { }
                    }
                }
                return Task.FromResult<(byte[], string)?>(answer is null ? null : (Encoding.UTF8.GetBytes(answer.ToJsonString()), "application/json"));
            };
            HandModel.Reset(); server.Start();
            var (dom, error) = ViewerCheck.Browse(ViewerCheck.FindBrowser()!, Path.Combine(dir, "profile"), 280, "--dump-dom", "--virtual-time-budget=3000000", "--window-size=1400,900", server.ViewUrl);
            if (dom is not null && ViewerCheck.Read(dom) is { } items) return items;
            return [new("the sweep", false, error ?? "it did not end; it stood at " + System.Text.RegularExpressions.Regex.Match(dom ?? "", "data-step=\"([^\"]*)\"").Groups[1].Value)];
        }
        finally { HandModel.Reset(); try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    public static IEnumerable<(string, Action)> All()
    {
        if (ViewerCheck.FindBrowser() is null) yield break;
        const int parts = 6;
        foreach (var program in new[] { "etabs", "sap2000", "safe" })
            for (var k = 0; k < parts; k++)
            {
                var part = k;
                yield return ($"form sweep: every form of {program} changed in one value is saved and read back, part {part + 1} of {parts}", () =>
                {
                    var known = File.ReadAllLines(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples/form-sweep-known.txt")).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('|')).Where(l => l[0] == program).ToList();
                    var only = Environment.GetEnvironmentVariable("CPM_FORM") is { Length: > 0 } f ? f : null;
                    var items = Sweep(program, part, parts, [.. known.Where(l => l[2] == "HANG").Select(l => l[1])], only);
                    if (Environment.GetEnvironmentVariable("CPM_SWEEP_OUT") is { Length: > 0 } to) File.WriteAllLines(Path.Combine(to, $"{program}-{part}.txt"), items.Select(i => $"{program}|{i.Name}|{(i.Ok ? i.Skipped ? "nothing sent" : "ok" : "FAIL")}|{i.Detail}"));
                    var wrong = items.Where(i => !i.Ok && !known.Exists(l => l[1] == i.Name && i.Detail.Contains(l[2], StringComparison.Ordinal))).ToList();
                    if (wrong.Count > 0) throw new Exception($"{wrong.Count} form(s) whose change is refused or lost:\n" + string.Join("\n", wrong.Select(i => $"{i.Name}: {i.Detail}")));
                    if (only is null && items.Count(i => i.Ok && !i.Skipped) < 8) throw new Exception("hardly a form was changed: " + items.Count(i => i.Ok && !i.Skipped) + " of " + items.Count);
                });
            }
    }
}
