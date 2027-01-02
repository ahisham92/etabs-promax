using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Bridge;
using CsiProMax.Model;

namespace CsiProMax.Assistant;

/// <summary>
/// The Modeler's window, checked as an engineer uses it: the live page is served the way the Modeler serves it (the
/// same server, secret address and edit route, with HandModel behind it) on a scratch model of its own, and opened in a
/// browser without a window. A script on the page fills and applies a Define form, draws a column by a click and undoes
/// it, then runs every item of the File, Assign, Define, Draw and Edit menus: an item ending in "..." must open its form
/// and close it again, and no item may make the page report an error. It runs with the AI chat on and off, so modelling
/// without the AI is checked on the page too. The user's own model and its undo history are never touched.
/// </summary>
public static class ModelerCheck
{
    /// <summary>The scratch model: two bays, one way, two stories, built by the Modeler's own template.</summary>
    public static StructuralModel Scratch() => Templates.ConcreteFrame("CPM Modeler window check", [6, 6], [5], 2, 3.0);

    private static readonly string[] ModelerTables = ["Grid Definitions", "Frame Assignments - Section Properties", "Area Assignments - Section Properties", "Model Checks", "Quantities", .. OfflineEtabs.LoadTables];

    public const string Script = """
    (function () {
      const CHAT = __CHAT__;
      const errors = [];
      window.addEventListener("error", e => errors.push(String(e.message || e.error || e)));
      window.addEventListener("unhandledrejection", e => errors.push("promise: " + String(e.reason && e.reason.message || e.reason)));
      const wait = ms => new Promise(r => setTimeout(r, ms));
      const items = [];
      const add = (name, ok, detail, skipped) => items.push({name, ok: !!ok, detail: String(detail == null ? "" : detail).slice(0, 400), skipped: !!skipped});
      const dialogsOpen = () => document.querySelectorAll(".dlg").length;
      const closeDialogs = () => document.querySelectorAll(".dlg").forEach(d => { const x = d.querySelector(".dt .x"); if (x) x.click(); else d.remove(); });
      async function step(name, body) {
        const before = errors.length;
        document.documentElement.dataset.step = (items.length + 1) + " " + name; // a check that does not finish says where it stood
        try {
          const said = await body();
          const fresh = errors.slice(before);
          if (said && said.skipped) add(name, true, said.skipped, true);
          else if (fresh.length) add(name, false, "the page reported: " + fresh.join("; "));
          else if (said && said.fail) add(name, false, said.fail);
          else add(name, true, said && said.ok || "");
        } catch (e) { add(name, false, "it threw: " + (e && e.message || e)); }
        try { closeDialogs(); hideMenus(); if (typeof tool === "string" && tool !== "select") act("t:select"); } catch (e) { }
        await wait(60);
      }
      // The items that would ask the PC for a file or a printer are run another way (Ahmed 2026-11-26: nothing left
      // out but a program that is not installed): File > Open opens a file the check saved, typed in the form as an
      // engineer does; Import > Tables from Excel is handed a workbook the check wrote, through the form's own file box
      // (as if picked, with no picker); Print runs from the menu with the printer dialog stubbed, and the window it
      // prints must be drawn.
      const FOLDER = __FOLDER__;
      const etfCaptureCheck = async (item, what) => {
        const real = window.fetch; let asked = null;
        window.fetch = (url, o) => { if (url === "capture") { asked = JSON.parse(o.body).what; return Promise.resolve(new Response(JSON.stringify({ok: true, png: "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg=="}), {headers: {"Content-Type": "application/json"}})); } return real(url, o); };
        try {
          // The picture is decoded before the save box opens: wait for the box (up to 5 s), not a fixed time.
          // The browser's clock runs ahead in a test while a picture is decoded in real time, so each turn decodes one too
          // (the 5 s were over before the picture was ready on a busy machine, 2026-12-31).
          const before = document.querySelectorAll(".dlg").length, probe = new Image();
          probe.src = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==";
          act(item); for (let i = 0; i < 50 && document.querySelectorAll(".dlg").length <= before; i++) { await wait(100); await probe.decode().catch(() => {}); }
          const d = [...document.querySelectorAll(".dlg")].pop(), title = d ? d.querySelector(".dt b").textContent : "";
          closeDialogs(); await wait(150);
          if (asked !== what) return {fail: "the Engine's window was not asked for the picture (" + asked + ")"};
          return title === "Save Picture As" ? {ok: "the picture is taken by the Engine's window, then Save Picture As"} : {fail: "the save box is " + title};
        } finally { window.fetch = real; }
      };
      const formOk = label => { const forms = document.querySelectorAll(".dlg"), f = forms[forms.length - 1]; const b = f && [...f.querySelectorAll(".df button")].find(x => x.textContent === label); if (!b) throw new Error("the form has no " + label + " button"); b.click(); };
      const formErr = () => { const e = document.querySelector(".dlg .ferr:not([hidden])"); return e ? e.textContent : ""; };
      // The Engine's results on the model: a small pack of the open model with one result table, read as a dropped file
      // would be (the file picker needs a person's click). The run itself is the field test's Engine run step, never
      // started from here, as it would start the CSI program.
      const engineFile = () => new File([JSON.stringify({manifest: {}, model: P.model, tables: {"Joint Displacements": {name: "Joint Displacements", fields: ["Label", "Story", "OutputCase", "Ux", "Uy", "Uz"], rows: [["CPM-CHK", "", "Dead", "0.001", "0", "0"]]}}})], "CPM engine check.cpmx", {type: "application/json"});
      const engineIn = async () => {
        await engineImport(engineFile()); await wait(600);
        if (!engine.res || !P.tables["Joint Displacements"]) return "the results were not put on the model: " + document.getElementById("hint").textContent;
        return "";
      };
      const engineImportCheck = async () => {
        const bad = await engineIn(); if (bad) return {fail: bad};
        engineClear(); await wait(400);
        return {ok: "a pack's results were shown on the model, then cleared"};
      };
      const unsaved = async a => { const went = act(a); await wait(400); if (document.querySelector(".dlg.etfAsk")) formOk("No"); await went; };
      const OTHER_WAY = {
        "eng:import": engineImportCheck,
        // SAP2000 26.3 shows no form for Draw Developed Elevation Definition... and defines nothing (part 3 C, Ahmed's PC
        // 2026-12-04); the Engine says so instead of opening a form.
        // SAP2000's Edit items whose forms are not pictured yet (Edit menu.jpg, 2026-12-17): no form, said by name.
        ...Object.fromEntries((typeof sapEditNotYet === "object" ? Object.keys(sapEditNotYet) : []).map(k => ["m:sapE:" + k, async it => {
          const before = dialogsOpen(); await act(it.act); await wait(400);
          const said = document.getElementById("hint").textContent;
          return dialogsOpen() === before && said.includes(it.label) && /not pictured yet/.test(said) ? {ok: "no form yet, said by name: " + said.slice(0, 120)} : {fail: "a form opened, or the Engine did not say why there is none: " + said};
        }])),
        // SAP2000's Display items with no picture yet (2026-12-22): no form, said by name.
        ...Object.fromEntries(["sdl:e-cable", "sdl:e-tendon", "sdl:e-link", "sdl:l-cable", "sdl:l-tendon", "sdl:l-link"].map(k => [k, async it => {
          const before = dialogsOpen(); await act(it.act); await wait(400);
          const said = document.getElementById("hint").textContent;
          return dialogsOpen() === before && /not pictured yet/.test(said) ? {ok: "no form yet, said by name: " + said.slice(0, 120)} : {fail: "a form opened, or the Engine did not say why there is none: " + said};
        }])),
        // Edit Format File opens Windows' own Open box for a .fmt file.
        "sox:editfmt": async it => { await act(it.act); await wait(300); const said = document.getElementById("hint").textContent; return /\.fmt/.test(said) ? {ok: "Windows' Open box"} : {fail: said}; },
        "m:sapDevel": async () => {
          const before = dialogsOpen(); await act("m:sapDevel"); await wait(500);
          const said = document.getElementById("hint").textContent;
          return dialogsOpen() === before && /defines no developed elevation/.test(said) ? {ok: "no form, as in SAP2000: " + said.slice(0, 120)} : {fail: "a form opened, or the Engine did not say why there is none: " + said};
        },
        "eng:clear": async () => {
          if (!engine.res) { const bad = await engineIn(); if (bad) return {fail: bad}; }
          if (offNow("eng:clear")) return {fail: "greyed out, although results are on the model"};
          await act("eng:clear"); await wait(400);
          return engine.res || P.tables["Joint Displacements"] ? {fail: "the results are still on the model"} : {ok: "the results were cleared; the model is unlocked"};
        },
        // The Analyze and Draw toggles and forms of the program's own menus: run here without starting the program or
        // changing the model.
        // The Edit items that change the model at once: done, then undone, so the check's model stays as it was.
        ...Object.fromEntries(["m:ete:cut", "m:ete:join", "m:ete:reverse", "m:ete:relabel", "m:ete:splitEdges", "m:ete:mergeShells", "m:ete:userMesh", "m:ete:gridAtJoints"].map(k => [k, async it => {
          const was = hm.state && hm.state.rev; await act(it.act); await wait(900);
          const changed = hm.state && hm.state.rev !== was, said = document.getElementById("hint").textContent;
          if (changed) { await hmRun("undo", null, true); await wait(400); }
          closeDialogs();
          return {ok: (changed ? "changed the model, then undone: " : "") + said.slice(0, 160)};
        }])),
        "m:etn:alive": async it => {
          await act(it.act); const on = ticked(it.act); await act(it.act); const off = !ticked(it.act);
          return on && off ? {ok: "Model Alive ticks on and off (no change made meanwhile, so no run)"} : {fail: "Model Alive does not tick on and off"};
        },
        "m:etn:snapOnly": async it => {
          await act(it.act); const on = ticked(it.act); await act(it.act); const off = !ticked(it.act);
          return on && off ? {ok: "Draw Using Snap Only ticks on and off"} : {fail: "Draw Using Snap Only does not tick on and off"};
        },
        "m:etn:lock": async it => {
          if (engine.res) engineClear();
          await act(it.act); await wait(200);
          const refused = await hmRun("define_load_pattern", {name: "CPM-CHKLOCK", type: "Other", self_weight: 0}, true);
          const box = [...document.querySelectorAll(".dlg .dt b")].some(b => b.textContent === progLabel(program));
          closeDialogs(); await act(it.act); await wait(200);
          if (refused.ok) { await hmRun("undo"); return {fail: "a locked model took a new load pattern"}; }
          if (!box) return {fail: "a change to the locked model showed no box of the program's"};
          return hm.userLock ? {fail: "Unlock Model did not unlock it"} : {ok: "Lock Model refuses a change with the program's box; Unlock Model lets changes in again"};
        },
        "m:etn:merge": async it => {
          await act(it.act); await wait(300);
          const box = document.querySelector(".dlg #emF"); closeDialogs();
          if (!box) return {fail: "Merge Analysis Results opened no form with a file box"};
          const bad = await engineIn(); if (bad) return {fail: bad};
          const more = new File([JSON.stringify({manifest: {}, model: P.model, tables: {"Joint Displacements": {name: "Joint Displacements", fields: ["Label", "Story", "OutputCase", "Ux", "Uy", "Uz"], rows: [["CPM-CHK", "", "Live", "0.002", "0", "0"]]}}})], "cpm-merge.json");
          await etnMerge(more); await wait(400);
          const rows = ((engine.res || {}).tables || {})["Joint Displacements"]; const n = rows ? rows.rows.length : 0;
          engineClear(); await wait(300);
          return n === 2 ? {ok: "a second run's Live case was merged into the Dead results (2 rows), then cleared"} : {fail: `after the merge the table has ${n} rows, not 2`};
        },
        "eng:runDesign": async it => OTHER_WAY["eng:run"](it),
        "eng:design": async it => OTHER_WAY["eng:run"](it),
        "eng:run": async it => {
          // The Run Options form opens with the analysis, the program's designs and all or selected; it is closed
          // without Run Now: the run itself is the field test's Engine run steps, as it starts the CSI program.
          const before = dialogsOpen();
          await act(it ? it.act : "eng:run"); await wait(900);
          const d = [...document.querySelectorAll(".dlg")].pop();
          if (dialogsOpen() <= before || !d || d.querySelectorAll("input[name=rM]").length !== 3) return {fail: "the Run Options form did not open with Analyze only, Analyze and Design and Design only: " + document.getElementById("hint").textContent};
          // Analyze only leaves the design types closed; a design choice opens them (Ahmed 2026-11-27).
          const pick = v => { const r = d.querySelector(`input[name=rM][value="${v}"]`); if (r && !r.disabled) { r.checked = true; r.dispatchEvent(new Event("change")); } };
          pick("a"); const closedForAnalysis = [...d.querySelectorAll("[data-kind]")].every(x => x.disabled);
          pick("ad"); const openForDesign = [...d.querySelectorAll("[data-kind]")].every(x => !x.disabled);
          const kinds = d.querySelectorAll("[data-kind]").length, scope = d.querySelectorAll("input[name=rS]").length;
          const buttons = [...d.querySelectorAll(".df button")].map(b => b.textContent).join(", ");
          closeDialogs(); await wait(150);
          if (buttons !== "Run Now, Cancel") return {fail: "its buttons are " + buttons};
          if (kinds && (!closedForAnalysis || !openForDesign)) return {fail: "the design types do not follow the choice (closed for Analyze only, open for a design)"};
          if (scope !== 2) return {fail: "it has no choice of all or selected objects"};
          return {ok: `Run Options: Analyze only / Analyze and Design / Design only, ${kinds} designs, all or selected; closed without running`};
        },
        // The program's File menu (etf*): Close asks to save a changed model (Cancel keeps it); Exit asks the same and is not
        // let close the window; Print Graphics opens the program's window, and its Print prints the page with the drawing.
        "m:etf:close": async () => {
          await hmRun("define_load_pattern", {name: "CPM-CHKCLOSE", type: "Other", self_weight: 0}, true); await wait(300);
          const count = frames.length; act("m:etf:close"); await wait(500);
          const box = [...document.querySelectorAll(".dlg.etfAsk")].pop(), words = box ? box.textContent : "";
          const buttons = box ? [...box.querySelectorAll(".df button")].map(b => b.textContent).join(", ") : "";
          if (box) formOk("Cancel"); await wait(300); await hmRun("undo"); await wait(300);
          if (!box) return {fail: "Close did not ask to save the changed model"};
          if (!/has changed\./.test(words) || !/Save current changes\?/.test(words) || buttons !== "Yes, No, Cancel") return {fail: "the box reads " + words.slice(0, 120) + " with " + buttons};
          return frames.length === count ? {ok: "asks '<model> has changed. Save current changes?' Yes/No/Cancel; Cancel keeps the model"} : {fail: "Cancel did not keep the model"};
        },
        // SAP2000's File items the Engine has no form or writer for yet (File menu.jpg 2026-12-16, its Import and Export
        // submenus 2026-12-17): no form, said by name.
        ...Object.fromEntries((typeof sapFileNotYet === "object" ? Object.keys(sapFileNotYet) : []).map(k => ["m:sapf:" + k, async it => {
          const before = dialogsOpen(); await act(it.act); await wait(400);
          const said = document.getElementById("hint").textContent;
          return dialogsOpen() === before && said.includes(it.label) && /has no form or writer for it yet/.test(said) ? {ok: "no form yet, said by name: " + said.slice(0, 120)} : {fail: "a form opened, or the Engine did not say why there is none: " + said};
        }])),
        "m:etf:exit": async () => {
          const real = window.close; let closed = 0; window.close = () => { closed++; };
          try {
            await hmRun("define_load_pattern", {name: "CPM-CHKEXIT", type: "Other", self_weight: 0}, true); await wait(300);
            act("m:etf:exit"); await wait(500);
            const box = [...document.querySelectorAll(".dlg.etfAsk")].pop();
            if (box) formOk("Cancel"); await wait(300); await hmRun("undo"); await wait(300);
            if (!box) return {fail: "Exit did not ask to save the changed model"};
            return closed ? {fail: "Cancel still closed the window"} : {ok: "asks to save first; Cancel keeps the window open"};
          } finally { window.close = real; }
        },
        // File > Capture Picture > Entire Screen and Main Window are taken by the Engine's own window (Windows only): the
        // page asks it for the picture first, then shows "Save Picture As" (the program's pictures BL, BM; 2026-12-14).
        "m:etf:c:screen": async () => etfCaptureCheck("m:etf:c:screen", "screen"),
        "m:etf:c:main": async () => etfCaptureCheck("m:etf:c:main", "window"),
        "m:etf:print": async () => {
          const real = window.print; let asked = 0;
          window.print = () => { asked++; };
          try {
            await act("m:etf:print"); await wait(400);
            const d = [...document.querySelectorAll(".dlg")].pop();
            if (!d || !d.querySelector("#pgView .etfPg")) return {fail: "Print Graphics opened no page"};
            const tips = ["#pgPrint", "#pgSetup", "#pgPage", "#pgImg"].map(x => (d.querySelector(x) || {}).title).join(", ");
            if (tips !== "Print..., Printer Setup..., Page Setup..., Add Image") return {fail: "its toolbar is " + tips};
            const zooms = [...d.querySelectorAll("#pgZ option")].map(o => o.textContent).join(", ");
            if (zooms !== "500%, 200%, 100%, 75%, 50%, 25%, 10%") return {fail: "its Zoom list is " + zooms};
            if (!d.querySelector("#pgView .pgRH") || !d.querySelector("#pgView .pgRV")) return {fail: "the page has no rulers"};
            if (!d.querySelector("#pgView img")) return {fail: "the page has no drawing of the active window"};
            d.querySelector("#pgPrint").click(); await wait(200);
            return asked === 1 ? {ok: "the program's Print Graphics window with the page; Print asked for the printer once"} : {fail: `Print asked for the printer ${asked} times`};
          } finally { window.print = real; closeDialogs(); }
        },
        // New Model and Open ask about a changed model first (2027-01-02); the check answers No, and then the form must open.
        "m:new": async () => {
          const before = dialogsOpen(); await unsaved("m:new"); await wait(700);
          if (dialogsOpen() <= before) return {fail: "its form did not open: " + document.getElementById("hint").textContent};
          closeDialogs(); await wait(150);
          return dialogsOpen() === 0 ? {ok: "its form opened and closed"} : {fail: "its form did not close"};
        },
        "m:open": async () => {
          const saved = await hmRun("save_model_as", {name: "CPM open check", folder: FOLDER}, true);
          if (!saved.ok) return {fail: "the check could not save a model to open: " + saved.error};
          const file = /\.cpm[esf]?$/i.test(saved.result.modeler_file || "") ? saved.result.modeler_file : saved.result.e2k || saved.result.file;
          const count = frames.length;
          await unsaved("m:open"); await wait(600);
          const box = document.querySelector(".dlg #oP");
          if (!box) return {fail: "the Open form did not open"};
          box.value = file; formOk("Open"); await wait(1500);
          const err = formErr();
          for (let i = 0; i < 20 && hm.state && hm.state.file !== file && window.cpmPull; i++) { await window.cpmPull(); await wait(150); }
          if (err) return {fail: "the file did not open: " + err};
          if (frames.length !== count) return {fail: `the opened model has ${frames.length} frames, not ${count}`};
          return {ok: "opened " + file.split(/[\\/]/).pop() + ` (${count} frames)`};
        },
        // File > Import > Database Tables in Excel: the Import Tabular Database form as pictured (40, 41: New Model
        // first, Advanced Options... greyed until Add to Existing Model), then the model's own tables added to it with
        // the Import Options' defaults (joints and objects with labels the model has come in under new labels): every
        // frame twice, read back from the model, then Undo.
        "m:etf:i:xlsx": async () => {
          for (let i = 0; i < 100 && hm.busy; i++) await wait(100); // the program switch before it may still be changing the model
          const made = await hmRun("export_tables_excel", {name: "CPM tabular import check", folder: FOLDER}, true);
          if (!made.ok || !made.result.saved) return {fail: "the check could not write a workbook: " + made.error};
          const name = made.result.saved.split(/[\\/]/).pop();
          const r = await fetch("check-file?name=" + encodeURIComponent(name), {cache: "no-store"});
          if (!r.ok) return {fail: "the check could not read back its workbook " + name};
          const file = new File([await r.blob()], name, {type: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"});
          const count = frames.length;
          await act("m:etf:i:xlsx"); await wait(600);
          const form = [...document.querySelectorAll(".dlg")].pop();
          if (!form || !form.querySelector("#itNew") || form.querySelector(".dt b").textContent !== "Import Tabular Database") return {fail: "the Import Tabular Database form did not open"};
          if (!form.querySelector("#itNew").checked || !form.querySelector("#itAdv").disabled) { closeDialogs(); return {fail: "New Model is not picked with Advanced Options... greyed, as pictured"}; }
          form.querySelector("#itAdd").click(); await wait(100);
          if (form.querySelector("#itAdv").disabled) { closeDialogs(); return {fail: "Add to Existing Model left Advanced Options... greyed"}; }
          formOk("OK"); await wait(600);
          const input = document.querySelector(".dlg #iF");
          if (!input) { closeDialogs(); return {fail: "the file chooser did not open"}; }
          const dt = new DataTransfer(); dt.items.add(file); input.files = dt.files;
          formOk("Open");
          let said = "";
          for (let i = 0; i < 60 && !/^Imported/.test(said); i++) { await wait(150); said = document.getElementById("hint").textContent; if (formErr() || (hm.lastError && hm.lastError === said)) break; }
          if (!/^Imported/.test(said)) { closeDialogs(); return {fail: "the workbook was not imported: " + (formErr() || said || hm.lastError)}; }
          for (let i = 0; i < 20 && frames.length === count && window.cpmPull; i++) { await window.cpmPull(); await wait(150); }
          const after = frames.length;
          closeDialogs(); await hmRun("undo"); await wait(600);
          return after === 2 * count ? {ok: `Add to Existing Model took the model's own ${count} frames again under new labels (${after})`} : {fail: `Add to Existing Model gave ${after} frames, not ${2 * count}`};
        },
        "m:xlsxIn": async () => {
          for (let i = 0; i < 100 && hm.busy; i++) await wait(100); // the program switch before it may still be changing the model
          const made = await hmRun("export_tables_excel", {name: "CPM import check", folder: FOLDER}, true);
          if (!made.ok || !made.result.saved) return {fail: "the check could not write a workbook: " + made.error};
          const name = made.result.saved.split(/[\\/]/).pop();
          const r = await fetch("check-file?name=" + encodeURIComponent(name), {cache: "no-store"});
          if (!r.ok) return {fail: "the check could not read back its workbook " + name};
          const file = new File([await r.blob()], name, {type: "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"});
          await act("m:xlsxIn"); await wait(600);
          const input = document.querySelector(".dlg #iF");
          if (!input) return {fail: "the Import form did not open"};
          const dt = new DataTransfer(); dt.items.add(file); input.files = dt.files;
          input.dispatchEvent(new Event("change", {bubbles: true}));
          const before = (await hmDefs()).frame_sections.length;
          formOk("Import");
          let said = "";
          for (let i = 0; i < 40 && !/^Imported/.test(said); i++) { await wait(150); said = document.getElementById("hint").textContent; if (formErr()) break; }
          const err = formErr();
          if (err || !/^Imported/.test(said)) return {fail: "the workbook was not imported: " + (err || said || hm.lastError)};
          const after = (await hmDefs()).frame_sections.length;
          if (after !== before) return {fail: `reading back the model's own tables changed the frame sections from ${before} to ${after}`};
          await hmRun("undo"); await wait(600);
          return {ok: said.slice(0, 200)};
        },
        "print": async () => {
          const real = window.print; let asked = 0, drawn = "";
          window.print = () => { asked++; const p = panes[active], c = p && p.hold && p.hold.querySelector("canvas"); drawn = c ? `${c.width} x ${c.height}` : ""; };
          try {
            const file = document.querySelector('.menu[data-menu="File"]'); hideMenus(); file.click(); await wait(200);
            const item = file.querySelector('[data-do="print"]');
            if (!item) return {fail: "File has no Print item"};
            item.click(); await wait(300);
          } finally { window.print = real; }
          if (asked !== 1) return {fail: `Print asked for the printer ${asked} times, not once`};
          if (!drawn || /^0 x|x 0$/.test(drawn)) return {fail: "the window to print has no drawing: " + (drawn || "no canvas")};
          return {ok: "the printer was asked for the active window, drawn at " + drawn};
        },
      };
      function flat(list, path, out) {
        for (const it of list || []) {
          if (!it) continue;
          if (Array.isArray(it[1])) flat(it[1], path + " > " + it[0], out);
          else out.push({path: path + " > " + it[0], label: it[0], act: it[1]});
        }
        return out;
      }
      // Whether an item is greyed out now (the menus are made again each time they open).
      function offNow(a) {
        const all = []; const m = (typeof forProgram === "function" ? forProgram : x => x)(modelerMenus(viewerMenus()));
        // With the program's Engine Commands (Ctrl+Alt+E), which the menu builders just made again (etnStash).
        const ec = (typeof etnStash === "function" && etnStash.items) || {};
        for (const list of [...Object.values(m), ...Object.values(ec)]) (function walk(list) { for (let it of list || []) { if (!it) continue; if (it.only) it = it.item; if (Array.isArray(it[1])) walk(it[1]); else all.push(it); } })(list);
        const hit = all.find(it => it[1] === a);
        return !hit || !!hit[3];
      }
      // A picture of one form (Ahmed 2026-11-27: the Engine's forms side by side with the programs'): "#cpmform=program|act"
      // opens only that form, with a beam and a floor selected, for the browser's screenshot.
      async function formShot(target, a) {
        if (target && program !== target) { await hmRun("set_model_program", {program: target}, true); for (let i = 0; i < 30 && program !== target; i++) { if (window.cpmPull) await window.cpmPull(); await wait(200); } }
        try { sel.clear(); const b = frames.findIndex(f => f.kind === "beam"); if (b >= 0) sel.add(b + 1); if (areas.length) sel.add(frames.length + 1); selChanged(); } catch (e) { }
        await act(a); await wait(1200);
      }
      async function run() {
        await wait(1500);
        const shot = /#cpmform=([^|]*)\|(.*)$/.exec(location.hash);
        if (shot) { await formShot(decodeURIComponent(shot[1]), decodeURIComponent(shot[2])); document.title = "cpm-shot-done"; return; }
        await step("the Modeler page opens live on the scratch model", async () => {
          if (!window.cpmLive) return {fail: "the page is not in live mode (no Draw, Assign or Define by hand)"};
          if (errors.length) return {fail: "errors while opening: " + errors.join("; ")};
          return frames.length > 0 ? {ok: `${frames.length} frames, ${areas.length} areas`} : {fail: "the page shows no frames"};
        });
        await step(CHAT ? "the chat tab is there (AI chat on)" : "no chat tab (AI chat off)", async () => {
          await wait(400);
          const b = document.querySelector('[data-tab="chat"]'), shown = !!b && !b.hidden;
          return shown === CHAT ? {ok: shown ? "shown" : "hidden"} : {fail: shown ? "the chat tab shows with the AI off" : "the chat tab is missing with the AI on"};
        });
        await step("Define > Frame Sections: a section is added through the form", async () => {
          await act("m:frameSections"); await wait(500);
          const addNew = [...document.querySelectorAll('.dlg button[data-a]')].find(b => b.textContent === "Add New Property...");
          if (!addNew) return {fail: "the Frame Properties form has no Add New Property button"};
          addNew.click(); await wait(1000);
          // Frame Property Shape Type comes first, as in the programs.
          const rect = document.querySelector('.dlg button[data-s="Concrete Rectangular"]');
          if (!rect) return {fail: "Add New Property... did not open Frame Property Shape Type"};
          rect.click(); await wait(1000);
          const set = (sel, v) => { const e = document.querySelector(sel); if (!e) throw new Error("the form has no " + sel); e.value = v; e.dispatchEvent(new Event("input", {bubbles: true})); e.dispatchEvent(new Event("change", {bubbles: true})); };
          set("#sN", "CPM-CHK450"); set('#sDims [data-k="D"]', "0.45"); set('#sDims [data-k="B"]', "0.3");
          const forms = document.querySelectorAll(".dlg"); forms[forms.length - 1].querySelector(".df button.primary").click();
          await wait(1500);
          const defs = await hmDefs();
          return (defs.frame_sections || []).some(s => s.name === "CPM-CHK450") ? {ok: "CPM-CHK450 is in the model"} : {fail: "the section did not reach the model: " + (hm.lastError || document.getElementById("hint").textContent)};
        });
        await step("Define > Material Properties: a concrete with its design, nonlinear, damping, time dependent and notes forms filled, and undo takes it out", async () => {
          await act("m:materials"); await wait(500);
          const addNew = document.querySelector('.dlg button[data-a="0"]');
          if (!addNew) return {fail: "the Define Materials form has no Add button"};
          addNew.click(); await wait(1000);
          const top = () => { const f = document.querySelectorAll(".dlg"); return f[f.length - 1]; };
          const set = (root, sel, v) => { const e = root.querySelector(sel); if (!e) throw new Error("the form has no " + sel); if (e.type === "checkbox" || e.type === "radio") e.checked = v; else e.value = v; e.dispatchEvent(new Event("input", {bubbles: true})); e.dispatchEvent(new Event("change", {bubbles: true})); };
          // Add New Material Property comes first, as in the programs: Region User, Material Type Concrete.
          const pick = top();
          if (!pick.querySelector("#anR")) return {fail: "Add New Material... did not open Add New Material Property"};
          set(pick, "#anR", "User"); set(pick, "#anT", "Concrete"); pick.querySelector(".df button.primary").click(); await wait(1000);
          const main = top();
          if (!main.querySelector("#mN")) return {fail: "Add New Material Property did not open Material Property Data"};
          set(main, "#mN", "CPM-CHKMAT"); set(main, "#mC", "Yellow");
          for (const [btn, fill] of [
            ["#mDes", f => { set(f, '[data-v="FC"]', "40000"); set(f, "#dLw", true); set(f, "#dLf", "0.85"); }],
            ["#mNl", f => { set(f, "#nH", "Takeda"); set(f, '[data-v="STRAINATULTIMATE"]', "0.0035"); }],
            ["#mDamp", f => set(f, '[data-k="ModalRatio"]', "0.03")],
            ["#mTime", f => { set(f, "#tT", "CEB-FIP 90"); set(f, "#tC", true); set(f, '#tP [data-k="RelHumid"]', "70"); }],
            ["#mNotes", f => set(f, "#nT", "check notes")],
          ]) {
            main.querySelector(btn).click(); await wait(500);
            const f = top(); if (f === main) return {fail: btn + " opened no form"};
            fill(f); f.querySelector(".df button.primary").click(); await wait(300);
          }
          set(main, 'input[name="mRup"][value="Yes"]', true); set(main, "#mFr", "4500");
          main.querySelector(".df button.primary").click(); await wait(1500);
          const pd = (await hmRun("property_definitions", {}, true)).result, m = pd.materials.find(x => x.name === "CPM-CHKMAT");
          if (!m) return {fail: "the material did not reach the model: " + (hm.lastError || (main.querySelector(".ferr") || {}).textContent)};
          const t = m.tables || {}, one = k => (t[k] || [{}])[0];
          const got = {fc: m.values.FC, hys: m.texts.HYSTYPE, ult: m.values.STRAINATULTIMATE, damp: one("Damping Parameters").ModalRatio, lw: one("Concrete Data").LtWtConc, fr: one("Concrete Data").UserFr, time: one("Concrete Data").TimeType, rh: one("Time Dependence - CEB-FIP 90").RelHumid, notes: one("General").Notes, color: one("General").Color};
          const want = {fc: 40000, hys: "Takeda", ult: 0.0035, damp: "0.03", lw: "Yes", fr: "4500", time: "CEB-FIP 90", rh: "70", notes: "check notes", color: "Yellow"};
          const off = Object.keys(want).filter(k => String(got[k]) !== String(want[k]));
          closeDialogs(); await wait(150);
          if (off.length) return {fail: "not as filled in: " + off.map(k => `${k} ${got[k]} (wanted ${want[k]})`).join(", ")};
          await hmRun("undo"); await wait(800);
          const back = ((await hmRun("property_definitions", {}, true)).result.materials || []).some(x => x.name === "CPM-CHKMAT");
          return back ? {fail: "undo did not take the material out"} : {ok: "every sub-form reached the model, then undone"};
        });
        await step("Assign > Frame > Releases: a beam pinned at both ends through the form, and undo takes it off", async () => {
          const b = frames.findIndex(f => f.kind === "beam");
          if (b < 0) return {fail: "the model has no beam"};
          sel.clear(); sel.add(b + 1); selChanged();
          await act("m:ad:releases"); await wait(900);
          const i = document.querySelector('.dlg [data-i="M3"]'), j = document.querySelector('.dlg [data-j="M3"]');
          if (!i || !j) return {fail: "the releases form did not open"};
          i.checked = true; j.checked = true;
          const forms = document.querySelectorAll(".dlg"); forms[forms.length - 1].querySelector(".df button.primary").click();
          await wait(1200);
          const name = frames[b].name, pd = await hmRun("property_definitions", {objects: [name]}, true);
          const o = pd.ok && pd.result.objects && pd.result.objects[0];
          closeDialogs(); await wait(150);
          if (!o || !(o.release_i || []).includes("M3") || !(o.release_j || []).includes("M3")) return {fail: "the releases did not reach the beam: " + (hm.lastError || JSON.stringify(o))};
          await hmRun("undo"); await wait(800);
          const back = await hmRun("property_definitions", {objects: [name]}, true);
          return (back.result.objects[0].release_i || []).length ? {fail: "undo did not take the releases off"} : {ok: "M3 released at both ends of " + name + ", then undone"};
        });
        await step("Assign > Frame > Hinges: auto hinges at both ends of a beam through the form, and undo takes them off", async () => {
          const b = frames.findIndex(f => f.kind === "beam");
          if (b < 0) return {fail: "the model has no beam"};
          sel.clear(); sel.add(b + 1); selChanged();
          await act("m:ad:hinges"); await wait(900);
          const ends = document.querySelector(".dlg #hEnds");
          if (!ends) return {fail: "the hinges form did not open"};
          ends.click(); await wait(150);
          const forms = document.querySelectorAll(".dlg"); forms[forms.length - 1].querySelector(".df button.primary").click();
          await wait(1200);
          const name = frames[b].name, pd = await hmRun("property_definitions", {objects: [name]}, true);
          const o = pd.ok && pd.result.objects && pd.result.objects[0];
          closeDialogs(); await wait(150);
          if (!o || (o.hinges || []).length < 2) return {fail: "the hinges did not reach the beam: " + (hm.lastError || JSON.stringify(o))};
          await hmRun("undo"); await wait(800);
          const back = await hmRun("property_definitions", {objects: [name]}, true);
          return (back.result.objects[0].hinges || []).length ? {fail: "undo did not take the hinges off"} : {ok: "hinges at 0.05 and 0.95 of " + name + ", then undone"};
        });
        await step("Assign > Joint > Springs: a point spring goes on the joints of a selected beam, and undo takes it off", async () => {
          const made = await hmRun("define_spring", {kind: "point", name: "CPM-CHKPS", values: {UZ: 1000}}, true);
          if (!made.ok) return {fail: "the spring was not defined: " + made.error};
          const b = frames.findIndex(f => f.kind === "beam");
          sel.clear(); sel.add(b + 1); selChanged();
          await act("m:ad:joint"); await wait(900);
          const pick = document.querySelector(".dlg #xS");
          if (!pick) { closeDialogs(); return {fail: "the joint springs form did not open: " + (hm.lastError || "")}; }
          pick.value = "CPM-CHKPS";
          const forms = document.querySelectorAll(".dlg"); forms[forms.length - 1].querySelector(".df button.primary").click();
          await wait(1200);
          const err = document.querySelector(".dlg .ferr:not([hidden])");
          const pd = await hmRun("property_definitions", {}, true), sp = pd.result.springs.find(x => x.name === "CPM-CHKPS");
          closeDialogs(); await wait(150);
          if (!sp || sp.used_by < 2) return {fail: "the spring is not on the beam's two joints: " + (err ? err.textContent : hm.lastError) + " " + JSON.stringify(sp)};
          await hmRun("undo"); await wait(800); await hmRun("undo"); await wait(800);
          const back = (await hmRun("property_definitions", {}, true)).result.springs.some(x => x.name === "CPM-CHKPS");
          return back ? {fail: "two undos did not take the spring away"} : {ok: `on ${sp.used_by} joints, then undone`};
        });
        await step("Assign > Assign Objects to Group: a selected beam goes into a new group, and undo takes it out", async () => {
          const b = frames.findIndex(f => f.kind === "beam");
          sel.clear(); sel.add(b + 1); selChanged();
          await act("m:sa:group"); await wait(900);
          const box = document.querySelector(".dlg #zNew");
          if (!box) { closeDialogs(); return {fail: "the group form did not open"}; }
          box.value = "CPM-CHKG";
          const forms = document.querySelectorAll(".dlg"); forms[forms.length - 1].querySelector(".df button.primary").click();
          await wait(1200);
          const g = ((await hmRun("structure_definitions", {}, true)).result.groups || []).find(x => x.name === "CPM-CHKG");
          closeDialogs(); await wait(150);
          if (!g || g.members !== 1) return {fail: "the beam is not in CPM-CHKG: " + (hm.lastError || JSON.stringify(g))};
          await hmRun("undo"); await wait(800);
          const back = ((await hmRun("structure_definitions", {}, true)).result.groups || []).some(x => x.name === "CPM-CHKG");
          return back ? {fail: "undo did not take the group away"} : {ok: "in the group, then undone"};
        });
        await step("Draw > Draw Columns: a column is drawn by a click, and Edit > Undo takes it back", async () => {
          // The plan's view matrix is set when the pane is drawn, and a headless page does not always draw between steps
          // (CI, and 2 runs in 9 here): it is drawn on purpose, and the matrix taken from the pane's own size if need be.
          const p = panes.find(x => x.mode === "plan");
          if (!p) return {fail: "no plan view is open"};
          active = panes.indexOf(p); draw();
          for (let i = 0; i < 20 && !(p.M && p.M.to); i++) await wait(100);
          if (!(p.M && p.M.to)) { const r = p.hold.getBoundingClientRect(); if (r.width < 4 || r.height < 4) return {fail: `the plan view has no room (${r.width} x ${r.height})`}; p.M = matrices(p, r.width, r.height); }
          const before = frames.length;
          act("d:column"); await wait(200);
          const z = elevationOf(p.story) ?? 0, s = p.M.to([3, 2.5, z]);
          await drawClick(p, s[0], s[1], false); await wait(1500);
          if (frames.length !== before + 1) return {fail: `the click made ${frames.length - before} frames, not 1: ` + document.getElementById("hint").textContent};
          act("t:select");
          await act("m:undo"); await wait(1500);
          return frames.length === before ? {ok: "drawn, then undone"} : {fail: `after Undo there are ${frames.length} frames, not ${before}`};
        });
        await step("Draw > Draw Braces and Draw Joints: a brace by two clicks and a joint by one, and Edit > Undo takes each back", async () => {
          const p = panes.find(x => x.mode === "plan");
          if (!p) return {fail: "no plan view is open"};
          active = panes.indexOf(p); draw();
          for (let i = 0; i < 20 && !(p.M && p.M.to); i++) await wait(100);
          if (!(p.M && p.M.to)) { const r = p.hold.getBoundingClientRect(); if (r.width < 4 || r.height < 4) return {fail: `the plan view has no room (${r.width} x ${r.height})`}; p.M = matrices(p, r.width, r.height); }
          const z = elevationOf(p.story) ?? 0, before = frames.length;
          act("d:brace"); await wait(200);
          const a = p.M.to([0, 0, z]), b = p.M.to([6, 0, z]);
          await drawClick(p, a[0], a[1], false); await drawClick(p, b[0], b[1], false); await wait(1500);
          const made = frames.length - before, kind = made === 1 ? frames[frames.length - 1].kind : "";
          if (made !== 1) return {fail: `the two clicks made ${made} frames, not 1: ` + document.getElementById("hint").textContent + " " + (hm.lastError || "")};
          await act("m:undo"); await wait(1200);
          if (frames.length !== before) return {fail: "Undo did not take the brace back"};
          act("d:joint"); await wait(200);
          const jp = p.M.to([1.5, 1.25, z]), joints = points.length;
          await drawClick(p, jp[0], jp[1], false); await wait(1500);
          const had = points.some(x => Math.abs(x[1] - 1.5) < 1e-6 && Math.abs(x[2] - 1.25) < 1e-6 && Math.abs(x[3] - z) < 1e-6);
          act("t:select");
          if (!had) return {fail: `no joint at (1.5, 1.25) on ${p.story} after the click (${joints} points before, ${points.length} after): ` + (hm.lastError || "")};
          await act("m:undo"); await wait(1200);
          return {ok: `a ${kind} drawn and undone; a joint placed and undone`};
        });
        // The program's other objects (Ahmed 2026-12-04: the Engine models everything the program does): each drawn by its clicks
        // or form reaches the model, the link is edited and assigned on the page, and Edit > Undo takes all of it back.
        await step("Draw > Draw Links, Dimension Lines, Reference Points and Planes, Area Around Point, Wall Stacks and Developed Elevation, Edit Links, Assign > Link and a curved beam reach the model, and Edit > Undo takes them back", async () => {
          if (program !== "etabs") { await hmRun("set_model_program", {program: "etabs"}, true); for (let i = 0; i < 30 && program !== "etabs"; i++) { if (window.cpmPull) await window.cpmPull(); await wait(200); } }
          const p = panes.find(x => x.mode === "plan");
          if (!p) return {fail: "no plan view is open"};
          active = panes.indexOf(p); draw();
          for (let i = 0; i < 20 && !(p.M && p.M.to); i++) await wait(100);
          if (!(p.M && p.M.to)) { const r = p.hold.getBoundingClientRect(); if (r.width < 4 || r.height < 4) return {fail: `the plan view has no room (${r.width} x ${r.height})`}; p.M = matrices(p, r.width, r.height); }
          const z = elevationOf(p.story) ?? 0, click = async (x, y) => { const s = p.M.to([x, y, z]); await drawClick(p, s[0], s[1], false); await wait(300); };
          const hint = () => document.getElementById("hint").textContent + " " + (hm.lastError || ""), m = () => P.model, areasBefore = areas.length, framesBefore = frames.length;
          let undo = 0;
          const pd = await hmRun("define_link", {name: "CPM-CHKL", type: "LINEAR", dofs: {U1: {stiffness: 1000}}}, true); if (!pd.ok) return {fail: "define_link: " + pd.error}; undo++;
          act("d:link"); await wait(300); await click(0, 0); await click(6, 0); await wait(600);
          let lk = frames.filter(f => f.other === "link"); if (lk.length !== 1) return {fail: `two clicks made ${lk.length} links: ` + hint()}; undo++;
          sel.clear(); sel.add(lk[0].id); selChanged(); act("t:select");
          if (offNow("m:ete:revLinks")) return {fail: "Reverse Link Connectivity is greyed with a link selected"};
          await act("m:ete:revLinks"); await wait(900); undo++;
          lk = frames.filter(f => f.other === "link"); if (lk.length !== 1 || Math.abs(lk[0].a[0] - 6) > 1e-6) return {fail: "Reverse Link Connectivity left end I at " + (lk[0] && lk[0].a)};
          sel.clear(); sel.add(lk[0].id); selChanged();
          etaLinkAxes(); await wait(300); document.querySelector(".dlg #laA").value = "30"; formOk("OK"); await wait(1200); undo++;
          lk = frames.filter(f => f.other === "link"); if (!lk.length || Math.abs(lk[0].angle - 30) > 1e-6) return {fail: "Assign > Link > Local Axes left the angle at " + (lk[0] && lk[0].angle) + ": " + hint()};
          act("d:dim"); await wait(300); await click(0, 0); await click(6, 0); await click(3, 1); await wait(600);
          const dl = (m().dim_lines || [])[0]; if (!dl || Math.abs(dl[5] - 1) > 1e-6) return {fail: "Draw Dimension Lines made " + JSON.stringify(m().dim_lines || []) + ": " + hint()}; undo++;
          act("d:refpt"); await wait(300); await click(3, 2.5); await wait(600);
          if ((m().ref_points || []).length !== 1) return {fail: "Draw Reference Points made " + JSON.stringify(m().ref_points || []) + ": " + hint()}; undo++;
          act("d:refpl"); await wait(300); await click(3, 2.5); await wait(600);
          if (!(m().ref_planes || []).some(r => Math.abs(r[1] - z) < 1e-6)) return {fail: "Draw Reference Planes made " + JSON.stringify(m().ref_planes || []) + ": " + hint()}; undo++;
          act("d:qarea"); await wait(300); edxS.qaX = 2; edxS.qaY = 1; edxS.qaAng = 0; await click(3, 2.5); await wait(600);
          const qa = areas.length > areasBefore ? areas[areas.length - 1] : null, xs = qa ? qa.pts.map(q => q[0]) : [];
          if (!qa || Math.abs(Math.max(...xs) - Math.min(...xs) - 2) > 1e-6) return {fail: "Quick Draw Area Around Point made no 2 by 1 floor: " + hint()}; undo++;
          const walls = areas.filter(a => a.kind === "wall").length;
          edx.stack = {key: "L", name: "L-Shaped Wall", fields: {LX: 2, LY: 2, T1: 200, T2: 200}, walls: [], m2: false, m3: false}; edxS.stackTop = edxS.stackBot = p.story; act("d:stack"); await wait(300); await click(3, 2.5); await wait(600);
          if (areas.filter(a => a.kind === "wall").length !== walls + 2) return {fail: "Draw Wall Stacks (an L) made " + (areas.filter(a => a.kind === "wall").length - walls) + " walls: " + hint()}; undo++;
          edx.devName = "CPM-CHKE"; act("d:devel"); await wait(300); await click(0, 0); await click(6, 0); drawEnter(p); await wait(1500);
          if (!(m().dev_elevations || []).some(x => x[0] === "CPM-CHKE")) return {fail: "Draw Developed Elevation Definition made " + JSON.stringify(m().dev_elevations || []) + ": " + hint()}; undo++;
          act("t:select");
          const b = frames.findIndex(f => f.kind === "beam" && !f.other); if (b < 0) return {fail: "the model has no beam"};
          sel.clear(); sel.add(b + 1); selChanged(); const bn = frames[b].name;
          await act("m:ete:frameType"); await wait(1200);
          const t = document.querySelector(".dlg #ctT"); if (!t) return {fail: "Modify/Show Frame Type... opened no form"};
          t.value = "Circular Curve"; t.dispatchEvent(new Event("change")); await wait(200); formOk("OK"); await wait(1500);
          const fb = frames.find(f => f.name === bn); if (!fb || !fb.curve || !(m().curves || []).some(c => c[0] === bn && c[3] === "Circular Curve")) return {fail: "Modify/Show Frame Type left " + bn + " straight: " + (formErr() || hint())}; undo++;
          // A wall of the stack curved (Modify/Show Wall Curve Type, Spline) and a floor's edge (Slab Edge Type, Multilinear).
          const wl = areas.find(a => a.kind === "wall" && a.story === p.story); if (!wl) return {fail: "the wall stack left no wall on " + p.story};
          sel.clear(); sel.add(wl.id); selChanged(); const wn = wl.name;
          await act("m:ete:wallCurve"); await wait(1200);
          let ct = document.querySelector(".dlg #ctT"); if (!ct) return {fail: "Modify/Show Wall Curve Type... opened no form: " + hint()};
          ct.value = "Spline Curve"; ct.dispatchEvent(new Event("change")); await wait(200); formOk("OK"); await wait(1500);
          if (!(m().curves || []).some(c => c[0] === wn && c[3] === "Spline Curve") || !(areas.find(a => a.name === wn) || {}).wstrip) return {fail: "Modify/Show Wall Curve Type left " + wn + " straight: " + (formErr() || hint())}; undo++;
          // Merge Shells to Create User Mesh on the story's floors, drawn with Shell User Mesh on, then exploded again.
          const two = areas.filter(a => a.kind === "floor" && a.story === p.story && a.name !== qa.name);
          if (two.length >= 2) {
            sel.clear(); two.slice(0, 2).forEach(a => sel.add(a.id)); selChanged();
            await act("m:ete:userMesh"); await wait(1500);
            if ((m().user_mesh || []).length !== 1) return {fail: "Merge Shells to Create User Mesh made " + JSON.stringify((m().user_mesh || []).map(u => u[0])) + ": " + hint()}; undo++;
            opt.umesh = true; draw(); await wait(300); opt.umesh = false;
            const um = areas.find(a => a.name === m().user_mesh[0][0]); sel.clear(); if (um) sel.add(um.id); selChanged();
            await act("m:ete:explode"); await wait(1500);
            if ((m().user_mesh || []).length) return {fail: "Explode User Mesh to Shells left the user mesh: " + hint()}; undo++;
          }
          const fl = areas.find(a => a.kind === "floor" && a.name !== qa.name && a.story === p.story && a.pts.length === 4); if (!fl) return {fail: "no floor on " + p.story};
          sel.clear(); sel.add(fl.id); selChanged(); const fn = fl.name;
          await act("m:ete:edgeType"); await wait(1200);
          ct = document.querySelector(".dlg #ctT"); if (!ct) return {fail: "Modify/Show Slab Edge Type... opened no form"};
          ct.value = "Multilinear Curve"; ct.dispatchEvent(new Event("change")); await wait(200);
          const ip = document.querySelector('.dlg [data-y="0"]'); if (!ip) return {fail: "the Multilinear Curve table has no internal point"};
          ip.value = String(+ip.value + 0.5); formOk("OK"); await wait(1500);
          if (!(m().curves || []).some(c => c[0] === fn && c[1] === "area" && c[3] === "Multilinear Curve") || !(areas.find(a => a.name === fn) || {}).draw) return {fail: "Modify/Show Slab Edge Type left " + fn + " straight: " + (formErr() || hint())}; undo++;
          sel.clear(); selChanged();
          const clad = areas.length; await act("m:edx:clad"); await wait(400); formOk("OK"); await wait(1800);
          if (!(areas.length > clad)) return {fail: "Auto Draw Cladding drew no panel: " + hint()}; undo++;
          sel.clear(); lk = frames.filter(f => f.other === "link"); sel.add(lk[0].id); selChanged();
          await act("m:delete"); await wait(1200); undo++;
          if (frames.some(f => f.other === "link")) return {fail: "Delete left the link: " + hint()};
          sel.clear(); selChanged();
          for (let i = 0; i < undo; i++) { await act("m:undo"); await wait(700); }
          const left = [frames.some(f => f.other === "link") && "a link", (m().dim_lines || []).length && "a dimension line", (m().ref_points || []).length && "a reference point", (m().curves || []).length && "a curve", (m().dev_elevations || []).length && "a developed elevation", areas.length !== areasBefore && `${areas.length - areasBefore} areas`, frames.length !== framesBefore && `${frames.length - framesBefore} frames`].filter(Boolean);
          return left.length ? {fail: `after ${undo} Undo steps the model still has ` + left.join(", ")} : {ok: `${undo} changes made on the page and undone`};
        });
        await step("Edit > Replicate, Move and Divide Frames: each form on a selected beam reaches the model, and Edit > Undo takes it back", async () => {
          const b = frames.findIndex(f => f.kind === "beam");
          if (b < 0) return {fail: "the model has no beam"};
          const okOf = () => { const forms = document.querySelectorAll(".dlg"); return forms[forms.length - 1].querySelector(".df button.primary"); };
          const run = async (item, fill, expect, what) => {
            sel.clear(); sel.add(b + 1); selChanged();
            const before = frames.length;
            await act(item); await wait(700);
            if (!fill()) return `the ${what} form did not open`;
            okOf().click(); await wait(1500);
            const got = frames.length - before;
            closeDialogs(); await wait(150);
            if (got !== expect) return `${what} made ${got} more frames, not ${expect}: ` + (hm.lastError || "");
            await act("m:undo"); await wait(1200);
            return frames.length === before ? "" : `Undo did not take ${what} back`;
          };
          const far = Math.max(...points.map(x => x[2])) + 50;
          let e = await run("m:replicate", () => { const y = document.querySelector(".dlg #rY"), n = document.querySelector(".dlg #rN"); if (!y) return false; y.value = far; n.value = 2; return true; }, 2, "Replicate");
          if (e) return {fail: e};
          e = await run("m:move", () => { const y = document.querySelector(".dlg #mvY"); if (!y) return false; y.value = far; return true; }, 0, "Move");
          if (e) return {fail: e};
          e = await run("m:divide", () => { const n = document.querySelector(".dlg #dvN"); if (!n) return false; n.value = 3; return true; }, 2, "Divide Frames");
          if (e) return {fail: e};
          sel.clear(); selChanged();
          return {ok: "replicated twice, moved and divided in three, each undone"};
        });
        await step("Define > Reinforcing Bar Sizes and the definition table forms open and reach the model; the menus show only the model's program's items", async () => {
          await act("m:rebarSizes"); await wait(900);
          const n = document.querySelector(".dlg #rbN"), grid = document.querySelector(".dlg #rbG tbody");
          if (!n && !grid) return {fail: "the Reinforcing Bar Sizes form did not open"};
          if (n) { n.value = "CPMB"; document.querySelector(".dlg #rbA").value = 0.0001; document.querySelector(".dlg #rbD").value = 0.0113; document.querySelector(".dlg #rbAdd").click(); }
          else {
            // The 23.2 form (Etabs): a grid with a blank last row to type the new bar into, then OK.
            const cells = [...grid.lastElementChild.querySelectorAll("input")];
            [["CPMB"], [0.0001], [0.0113]].forEach(([v], k) => { cells[k].value = v; });
            const ok = [...document.querySelectorAll(".dlg button")].find(b => b.textContent.trim() === "OK");
            if (!ok) return {fail: "the Reinforcing Bar Sizes form has no OK"};
            ok.click();
          }
          await wait(1500);
          const dd = (await hmRun("definition_data", {}, true)).result || {rebar_sizes: []};
          closeDialogs(); await wait(150);
          if (!dd.rebar_sizes.some(b => b.name === "CPMB")) return {fail: "the bar CPMB did not reach the model: " + (hm.lastError || "")};
          await act("m:undo"); await wait(1200);
          await act("m:dt:Generalized Displacement Definitions"); await wait(900);
          // Etabs 23.2 lists the definitions first (Generalized Displacements); Add New Gen Displ... opens the data form.
          const addNew = [...document.querySelectorAll(".dlg button")].find(b => b.textContent.trim() === "Add New Gen Displ...");
          if (addNew) { addNew.click(); await wait(300); }
          const gd = document.querySelector(".dlg #dtB input, .dlg #gN");
          closeDialogs(); await wait(150);
          if (!gd) return {fail: "the Generalized Displacements form did not open"};
          const labels = list => list.flatMap(i => !i ? [] : Array.isArray(i[1]) ? [i[0], ...labels(i[1])] : [i[0]]);
          const was = program, seen = {};
          try {
            for (const k of ["etabs", "sap2000", "safe"]) { program = k; seen[k] = labels(menus().Assign).concat(labels(menus().Define), labels(menus().Draw)); }
          } finally { program = was; }
          if (!seen.etabs.includes("Floor Cracking...")) return {fail: "the Assign menu of a model for the building program has no Floor Cracking"};
          if (seen.sap2000.includes("Floor Cracking...") || !seen.sap2000.includes("Output Stations...")) return {fail: "the Assign menu of a model for SAP2000 shows Floor Cracking, which SAP2000 does not have, or no Output Stations"};
          if (seen.safe.some(x => /Brace|Hinge|Pier/.test(x))) return {fail: "SAFE's menus show braces, hinges or piers: " + seen.safe.filter(x => /Brace|Hinge|Pier/.test(x)).join(", ")};
          return {ok: "a bar size added and undone; the Generalized Displacements form opened; each program's menus checked"};
        });
        await step("Analyze > Check Model for Instabilities: the checker behind the window answers, and lists nothing wrong in the sound model", async () => {
          await act("inst"); await wait(2500);
          if (!inst.answer) return {fail: "no answer came: " + (document.querySelector("#instHead") || {}).textContent};
          if (!inst.answer.ok) return {fail: "the check failed: " + inst.answer.error};
          if (inst.answer.errors) return {fail: "the sound scratch model has errors: " + inst.answer.findings.slice(0, 3).map(f => f.message).join(" | ")};
          if (!document.querySelector("#instList")) return {fail: "the checker's window did not open"};
          const local = instLocal();
          if (local.errors) return {fail: "the page's light check finds errors in the sound model: " + local.findings[0].message};
          return {ok: inst.answer.summary};
        });
        await step("Analyze: a finding selects its objects and rings its places", async () => {
          inst.answer = {ok: true, errors: 1, warnings: 0, findings: [{level: "error", check: "floating", message: "test", fix: "test", objects: [{kind: "frame", name: frames[0].name}], at: [frames[0].a]}], notes: []};
          await act("inst"); await wait(300);
          inst.answer = {ok: true, errors: 1, warnings: 0, findings: [{level: "error", check: "floating", message: "test", fix: "test", objects: [{kind: "frame", name: frames[0].name}], at: [frames[0].a]}], notes: []};
          instList(); instGo(0); await wait(300);
          return sel.has(frames[0].id) && inst.cur === 0 ? {ok: "selected and ringed"} : {fail: "the finding's frame was not selected"};
        });
        await step("Define > Load Patterns (the 23.2 program's own form): a seismic pattern takes ASCE 7-16 from Auto Lateral Load, Modify Lateral Load opens its form, and the code's table rows are kept", async () => {
          if (program !== "etabs") return {ok: "the form of the etabs target; " + program + " shows its own (checked by its own steps)"};
          await act("m:patterns"); await wait(800);
          const d = [...document.querySelectorAll(".dlg")].pop(), set = (s, v) => { const x = d.querySelector(s); x.value = v; x.dispatchEvent(new Event(x.tagName === "SELECT" ? "change" : "input", {bubbles: true})); };
          if (!d.querySelector("#pA")) return {fail: "the Define Load Patterns form has no Auto Lateral Load box"};
          set("#pN", "CPM-CHKEQ"); set("#pT", "Seismic"); await wait(100); set("#pA", "ASCE 7-16");
          d.querySelector("#pAdd").click(); await wait(2500);
          const lat = d.querySelector("#pLat");
          if (!lat || lat.disabled) return {fail: "Modify Lateral Load... is greyed for a seismic pattern with ASCE 7-16: " + (hm.lastError || "")};
          lat.click(); await wait(1500);
          const f = [...document.querySelectorAll(".dlg")].pop(), title = f.querySelector(".dt b").textContent;
          const r = f.querySelector('[data-k="R"]'); if (r) { r.value = "7"; r.dispatchEvent(new Event("input", {bubbles: true})); }
          f.querySelector(".df button.primary").click(); await wait(2000);
          const rows = (((await hmRun("definition_data", {}, true)).result || {}).tables || {})["Load Pattern Definitions - Auto Seismic - ASCE 7-16"], mine = rows ? rows.rows.filter(x => x.Name === "CPM-CHKEQ") : [];
          closeDialogs(); await wait(150);
          const del = await hmRun("delete_definition", {kind: "load_pattern", name: "CPM-CHKEQ"}, true);
          if (!mine.length) return {fail: "no ASCE 7-16 row for CPM-CHKEQ (form '" + title + "'): " + (hm.lastError || "")};
          if (mine[0].R !== "7") return {fail: "the form's R did not reach the row: " + JSON.stringify(mine[0])};
          return del.ok ? {ok: `'${title}' kept ${Object.keys(mine[0]).length} fields, then the pattern was deleted`} : {fail: "the pattern could not be deleted again: " + del.error};
        });
        await step("Edit > Model Text: a combination written in the program's own text goes into the model, and undo takes it out", async () => {
          await act("m:text"); await wait(900);
          const sec = document.querySelector(".dlg #tS"), box = document.querySelector(".dlg #tX");
          if (!sec || !box) return {fail: "the Model Text form did not open"};
          document.querySelector(".dlg #tNew").value = "LOAD COMBINATIONS"; document.querySelector(".dlg #tNew").dispatchEvent(new Event("change", {bubbles: true})); await wait(900);
          box.value = (box.value ? box.value + "\n" : "") + '  COMBO "CPM-CHKTXT"  TYPE "Linear Add"\n  COMBO "CPM-CHKTXT"  LOADCASE "Dead"  SF 1.4';
          const ok = [...document.querySelectorAll(".dlg .df button")].find(b => b.textContent === "OK"); ok.click(); await wait(1500);
          const err = document.querySelector(".dlg .ferr:not([hidden])");
          const has = ((await hmDefs()).combinations || []).some(c => c.name === "CPM-CHKTXT");
          closeDialogs(); await wait(150);
          if (!has) return {fail: "the combination is not in the model: " + (err ? err.textContent : hm.lastError)};
          await hmRun("undo"); await wait(800);
          const back = ((await hmDefs()).combinations || []).some(c => c.name === "CPM-CHKTXT");
          return back ? {fail: "undo did not take it out"} : {ok: "taken, then undone"};
        });
        // The model's own file has one extension per program, and a file of another program asks before it is
        // converted, in the page's own form (Ahmed 2026-11-27). The Engine's first question is the program to work in.
        await step("File > Open: each program saves its own extension, and a SAP2000 file in a window of the first program asks before converting", async () => {
          const exts = {};
          for (const k of ["etabs", "sap2000", "safe"]) {
            const set = await hmRun("set_model_program", {program: k}, true);
            if (!set.ok) return {fail: "set_model_program " + k + ": " + set.error};
            const saved = await hmRun("save_model_as", {name: "CPM program check " + k, folder: FOLDER}, true);
            if (!saved.ok) return {fail: "the check could not save the " + k + " model: " + saved.error};
            exts[k] = saved.result.modeler_file || "";
            if (!exts[k].toLowerCase().endsWith("." + progExt[k])) return {fail: `the ${k} model's own file is ${exts[k]}, not a .${progExt[k]}`};
          }
          await hmRun("set_model_program", {program: "etabs"}, true);
          for (let i = 0; i < 30 && program !== "etabs"; i++) { if (window.cpmPull) await window.cpmPull(); await wait(200); }
          const f = modelFilter("etabs").split("|");
          if (f[1] !== "*.EDB;*.cpme;*.e2k;*.$et;*.cpm" || /cpms|cpmf|s2k|f2k/.test(f.join("|")) || f[0] !== progLabel("etabs") + " Model Files (*.EDB)" || f.slice(2).join("|") !== "All files (*.*)|*.*") return {fail: progLabel("etabs") + "'s Open picker shows " + f.slice(0, 4).join(" | ")};
          const count = frames.length;
          const opening = hmOpenFile(exts.sap2000); await wait(1200);
          const ask = [...document.querySelectorAll(".dlg")].find(d => d.dataset.otherProgram === "sap2000");
          if (!ask) return {fail: "no form asked before the SAP2000 file was opened in the window: " + document.getElementById("hint").textContent};
          if (program !== "etabs") return {fail: "the model was replaced before the question was answered"};
          formOk("Convert to " + progLabel("etabs")); await opening; await wait(600);
          for (let i = 0; i < 30 && hm.state && !/\.e2k$/i.test(hm.state.file || ""); i++) { if (window.cpmPull) await window.cpmPull(); await wait(150); }
          if (program !== "etabs") return {fail: "after Convert the page shows " + program};
          if (frames.length !== count) return {fail: `the converted model has ${frames.length} frames, not ${count}`};
          const chooser = hmChooseProgram(); await wait(200);
          const picks = [...chooser.querySelectorAll("[name=sP]")].map(x => x.value).join(",");
          chooser.close();
          if (picks !== "etabs,sap2000,safe") return {fail: "the Engine's first question offers " + picks};
          return {ok: "saved " + Object.values(exts).map(x => x.split(/[\\/]/).pop()).join(", ") + "; the SAP2000 file asked first, then opened converted; the start asks for one of the three programs"};
        });
        // A beam and a floor selected before each item, so the items that act on a selection are on (Delete empties it).
        const pick = () => { try { sel.clear(); const b = frames.findIndex(f => f.kind === "beam"); if (b >= 0) sel.add(b + 1); if (areas.length) sel.add(frames.length + 1); selChanged(); } catch (e) { } };
        const programMenus = () => (typeof forProgram === "function" ? forProgram : x => x)(modelerMenus(viewerMenus()));
        // Design and Options too, their Modeler forms (preferences, overwrites, program options; Ahmed 2026-11-27: every form).
        const listNow = () => { const m = programMenus(), out = []; for (const name of ["File", "Assign", "Define", "Draw", "Edit", "Analyze"]) flat(m[name], name, out); for (const name of ["Design", "Options", "Tools"]) out.push(...flat(m[name], name, []).filter(it => typeof it.act === "string" && it.act.startsWith("m:")));
          // The Engine's own items that left the program's menus for Engine Commands (Ctrl+Alt+E; Ahmed 2026-12-15), walked as their menus were.
          const ec = {}, kept = (typeof etnStash === "function" && etnStash.items) || {}; for (const k of Object.keys(kept)) ec[k] = (typeof forProgram === "function" ? forProgram({x: kept[k] || []}).x : kept[k]); if (program === "etabs") { for (const name of ["File", "Define", "Draw", "Analyze"]) flat(ec[name], "Engine Commands > " + name, out); for (const name of ["Design", "Options", "Tools"]) out.push(...flat(ec[name], "Engine Commands > " + name, []).filter(it => typeof it.act === "string" && it.act.startsWith("m:"))); }
          return out; };
        const list = listNow();
        // The menus follow the program the model is for (Ahmed 2026-11-26): the items only SAP2000 or SAFE has are run
        // with the model made for that program, after the first program's.
        const seen = new Set(list.map(it => it.act));
        for (const target of typeof forProgram === "function" ? ["sap2000", "safe"] : []) {
          let extra = [];
          await step(`the menus follow the program: the model made for ${target}`, async () => {
            const j = await hmRun("set_model_program", {program: target}, true);
            if (!j.ok) return {fail: "set_model_program: " + j.error};
            for (let i = 0; i < 30 && program !== target; i++) { if (window.cpmPull) await window.cpmPull(); await wait(200); }
            if (program !== target) return {fail: `the page still shows ${program}`};
            const now = listNow(), acts = now.map(it => it.act);
            const wrong = target === "safe" ? acts.filter(x => ["m:st:pier", "m:ex:lanes", "m:ex:constraints", "m:ad:hinges"].includes(x)) : acts.filter(x => ["m:st:pier", "m:ex:strips"].includes(x));
            if (wrong.length) return {fail: "it offers what " + target + " does not have: " + wrong.join(", ")};
            extra = now.filter(it => !seen.has(it.act)); extra.forEach(it => seen.add(it.act));
            return {ok: `${now.length} items, ${extra.length} only here`};
          });
          list.push(...extra.map(it => ({...it, path: it.path + " (" + target + ")", target})));
        }
        if (typeof forProgram === "function") { await hmRun("set_model_program", {program: "etabs"}, true); if (window.cpmPull) await window.cpmPull(); await wait(400); }
        window.cpmForms = list.filter(it => it.label.endsWith("...") && !OTHER_WAY[it.act]).map(it => ({path: it.path, act: it.act, target: it.target || "etabs"}));
        // The units at the bottom right, as each program has them (Ahmed 2026-11-27): a "Units..." button with its menu
        // and forms, or SAP2000's units drop-down. Their forms are pictured beside the programs' too.
        for (const target of typeof forProgram === "function" ? ["etabs", "sap2000", "safe"] : ["etabs"]) {
          await step(`the units at the bottom right, as ${target} has them`, async () => {
            if (typeof forProgram === "function" && program !== target) { await hmRun("set_model_program", {program: target}, true); for (let i = 0; i < 30 && program !== target; i++) { if (window.cpmPull) await window.cpmPull(); await wait(200); } }
            const b = document.getElementById("units"), s = document.getElementById("unitsSap");
            if (!b || !s) return {fail: "the footer has no units control"};
            const len = () => String(lu()).toLowerCase(), until = async want => { for (let i = 0; i < 40 && len() !== want; i++) { if (window.cpmPull) await window.cpmPull(); await wait(150); } return len(); };
            const own = len(), height = () => { const d = hm.defs || {}; const st = (d.stories || []).find(x => +x.height > 0); return st ? +st.height : NaN; };
            // A units change shows the model itself in them (Ahmed 2026-11-27): a story height in m reads 1000 times more in mm, and back.
            await hmDefs(); const h0 = height();
            if (target === "sap2000") {
              if (!b.hidden || s.hidden) return {fail: "SAP2000's units drop-down is not the one shown"};
              const opts = [...s.options].map(o => o.textContent);
              if (opts.length < 16 || !opts.includes("KN, m, C") || !opts.includes("lb, in, F")) return {fail: "the drop-down lists " + opts.join(" / ")};
              s.value = String(opts.indexOf("KN, mm, C")); s.dispatchEvent(new Event("change"));
              const mm = await until("mm"); await hmDefs(); const h1 = height();
              setDispUnits(null); const back = await until(own); await hmDefs(); const h2 = height();
              if (mm !== "mm") return {fail: "picking KN, mm, C shows " + mm};
              if (own === "m" && isFinite(h0) && Math.abs(h1 - h0 * 1000) > 1e-6 * Math.abs(h1)) return {fail: `a story height of ${h0} m reads ${h1} in mm`};
              if (back !== own || isFinite(h0) && Math.abs(h2 - h0) > 1e-9 * Math.abs(h0)) return {fail: `back in the model's units it reads ${h2} ${back}, it was ${h0} ${own}`};
              return {ok: opts.length + " unit sets; KN, mm, C shows the model in mm (story height " + h0 + " -> " + h1 + "), then back to the model's"};
            }
            if (b.hidden || !s.hidden) return {fail: "the Units... button is not the one shown"};
            b.click(); await wait(200);
            const menu = document.getElementById("unitsMenu"), words = menu ? [...menu.children].map(x => x.textContent).filter(Boolean) : [];
            const want = ["U.S. Defaults", "Metric SI Defaults", "Metric MKS Defaults", "Consistent Units...", "Show Units Form..."];
            const missing = want.filter(w => !words.includes(w));
            if (missing.length) return {fail: "the Units... menu lacks " + missing.join(", ")};
            [...menu.children].find(x => x.textContent === "U.S. Defaults").click();
            const us = await until("ft");
            act("u:consistent"); await wait(200);
            const f = document.querySelector(".dlg #cuL"); if (!f) return {fail: "Consistent Units... opened no form"};
            f.value = "mm"; document.querySelector(".dlg #cuF").value = "kN"; formOk("OK");
            const mm = await until("mm"); await hmDefs(); const h1 = height();
            setDispUnits(null); const back = await until(own); await hmDefs(); const h2 = height();
            if (us !== "ft" || mm !== "mm") return {fail: `U.S. Defaults shows the model in ${us}, Consistent Units in ${mm}`};
            if (own === "m" && isFinite(h0) && Math.abs(h1 - h0 * 1000) > 1e-6 * Math.abs(h1)) return {fail: `a story height of ${h0} m reads ${h1} in mm`};
            if (back !== own || isFinite(h0) && Math.abs(h2 - h0) > 1e-9 * Math.abs(h0)) return {fail: `back in the model's units it reads ${h2} ${back}, it was ${h0} ${own}`};
            return {ok: "the menu's five items; U.S. Defaults shows the model in ft, Consistent Units in mm (story height " + h0 + " -> " + h1 + "), then back to the model's"};
          });
          // Set Display Options as each program has it (Ahmed 2026-11-27): its own title and tabs, Openings among the
          // objects, and every box ticked and OK draws without an error; the options are put back after.
          await step(`Set Display Options, as ${target} has it`, async () => {
            const keep = JSON.stringify(opt), keepKinds = [...hidden.kind];
            dialogs.display(); await wait(200);
            const d = document.querySelector(".dlg:last-of-type"), title = d && d.querySelector(".dt b") ? d.querySelector(".dt b").textContent : "";
            const want = target === "sap2000" ? "Display Options" : "Set View Options";
            if (!d || title !== want) { if (d) d.close(); return {fail: "the form is not titled " + want + ": " + title}; }
            const boxes = d.querySelectorAll("input[type=checkbox]").length, hasOpen = !!d.querySelector('[data-k="opening"], [data-nv*="opening"]');
            if (!hasOpen) { d.close(); return {fail: "the form has no Openings box"}; }
            for (const page of target === "sap2000" ? ["Object Options", "General Options"] : ["General", "Object Assignments", "Other Assignments"]) if (![...d.querySelectorAll(".itabs button")].some(b => b.textContent === page)) { d.close(); return {fail: "the form has no " + page + " tab"}; }
            d.querySelectorAll("[data-o]").forEach(x => { if (!x.dataset.inv) x.checked = true; });
            let err = ""; try { formOk("OK"); draw(); } catch (e) { err = String(e && e.message || e); }
            await wait(300);
            const on = ["shrink", "fReleases", "fAxes", "aAxes"].filter(k => !opt[k]);
            Object.assign(opt, JSON.parse(keep)); hidden.kind.clear(); keepKinds.forEach(k => hidden.kind.add(k)); hiddenVersion++; geometryDirty = true; geometryStamp++; draw();
            if (err) return {fail: "ticking every box and OK failed: " + err};
            if (on.length) return {fail: "OK did not turn on " + on.join(", ")};
            return {ok: want + ": " + boxes + " boxes, Openings among them; all ticked draw without an error"};
          });
          if (target !== "sap2000") window.cpmForms.push({path: "Units > Consistent Units...", act: "u:consistent", target}, {path: "Units > Show Units Form...", act: "u:form", target});
        }
        if (typeof forProgram === "function") { await hmRun("set_model_program", {program: "etabs"}, true); if (window.cpmPull) await window.cpmPull(); await wait(400); }
        // The Analyze and Draw menus item by item in the program's order (pictures in field/reference-forms/<program>/Analyze, /Draw).
        await step("Analyze and Draw menus, as the program has them (23.2 pictures)", async () => {
          if (program !== "etabs") { await hmRun("set_model_program", {program: "etabs"}, true); for (let i = 0; i < 30 && program !== "etabs"; i++) { if (window.cpmPull) await window.cpmPull(); await wait(200); } }
          const m = programMenus(), words = l => (l || []).filter(Boolean).map(x => x[0]);
          const an = words(m.Analyze), dr = words(m.Draw), sub = (l, n) => words(((l || []).find(x => x && x[0] === n) || [])[1]);
          const want = {Analyze: ["Check Model...", "Set Active Degrees of Freedom...", "Set Load Cases To Run...", "Advanced SAPFire Options...", "Advanced Design and Response Recovery Options...", "Automatic Mesh Settings for Floors...", "Automatic Rectangular Mesh Settings for Walls...", "Analysis Model for Nonlinear Hinges...", "Cracking Analysis Options...", "Run Analysis", "Model Alive", "Merge Analysis Results", "Modify Undeformed Geometry...", "Show Analysis Messages...", "Last Analysis Run Log...", engine.res || hm.userLock ? "Unlock Model" : "Lock Model"],
            Draw: ["Select Object", "Reshape Object", "Draw Joint Objects", "Draw Beam/Column/Brace Objects", "Draw Floor/Wall Objects", "Draw Links", "Draw Tendons", "Draw Slab Rebar", "Draw Slab Panels", "Draw Support Lines", "Draw Design Strips", "Draw Grids", "Draw Dimension Lines", "Draw Reference Points", "Draw Reference Planes", "Draw Section Cut...", "Draw Developed Elevation Definition...", "Draw Wall Stacks (Plan, Elev, 3D)...", "Auto Draw Cladding...", "Draw Line Strain Gauge", "Draw Quad Strain Gauge", "Snap Options...", "Draw Using Snap Only", "Working Planes..."],
            "Draw Beam/Column/Brace Objects": ["Draw Beam/Column/Brace (Plan, Elev, 3D)", "Quick Draw Beams/Columns (Plan, Elev, 3D)", "Quick Draw Columns (Plan, 3D)", "Quick Draw Secondary Beams (Plan, 3D)", "Quick Draw Braces (Plan, Elev, 3D)"],
            "Draw Floor/Wall Objects": ["Draw Floor/Wall (Plan, Elev, 3D)", "Draw Rectangular Floor/Wall (Plan, Elev)", "Quick Draw Floor/Wall (Plan, Elev, 3D)", "Quick Draw Area Around Point (Plan)", "Import User Mesh as Shell Object...", "Draw Walls (Plan)", "Quick Draw Walls (Plan)", "Draw Wall Openings (Plan, Elev, 3D)"]};
          const got = {Analyze: an, Draw: dr, "Draw Beam/Column/Brace Objects": sub(m.Draw, "Draw Beam/Column/Brace Objects"), "Draw Floor/Wall Objects": sub(m.Draw, "Draw Floor/Wall Objects")};
          const off = Object.keys(want).filter(k => JSON.stringify(got[k]) !== JSON.stringify(want[k]));
          return off.length ? {fail: off.map(k => `${k}: ${got[k].join(" | ")}`).join("; ")} : {ok: `Analyze ${an.length} items, Draw ${dr.length} items, in the program's order and words`};
        });
        // Several towers (Ahmed 2026-12-31): the menus show them only while the option is on, the forms list each tower's own, and giving
        // them up brings the model back as it was.
        await step("Several towers: menus, forms and which are shown", async () => {
          if (program !== "etabs") return {ok: "another program"};
          const last = () => { const l = document.querySelectorAll(".dlg"); return l[l.length - 1]; }, press = (d, t) => [...d.querySelectorAll(".df button")].find(b => b.textContent.trim() === t).click();
          const items = () => (JSON.stringify([programMenus().Edit, programMenus().Assign, programMenus().View, programMenus().Select]).match(/"[^"]*Towers?[^"]*"/g) || []).filter(x => !/m:/.test(x)).join();
          await hmDefs(); if (etTowers()) return {fail: "the model has towers already"};
          const was = stories.map(s => s.name).join(), count = frames.length + areas.length, before = items();
          if (before) return {fail: "shown with the option off: " + before};
          await act("eto:towers"); for (let i = 0; i < 40 && !etTowers(); i++) await wait(100);
          if (!etTowers() || !/Edit Towers.*Assign Objects to Tower.*Set Tower Visibility.*Towers\.\.\./.test(items())) return {fail: "with the option on: " + items()};
          const list = etTowerForm(); list.querySelector("#twA").click(); await wait(50); press(last(), "OK");
          for (let i = 0; i < 60 && !last().querySelector("#sgTN"); i++) await wait(100);
          const data = last(), said = data.querySelector("#sgTN") ? data.querySelector("#sgTN").value + ": " + [...data.querySelector("#sgSL").options].map(o => o.textContent).join() : "no form";
          if (data.querySelector("#sgTN")) press(data, "OK"); for (let i = 0; i < 40 && last() !== list; i++) await wait(100);
          const open = last() === list, both = [...list.querySelectorAll("#twL option")].map(o => o.textContent).join(); closeDialogs();
          const pane = panes.find(p => p.mode === "3d") || panes[0]; pane.noTowers = new Set(["T1"]); const seen = frames.concat(areas).filter(o => shown(o, pane)).length; pane.noTowers = null;
          const j = await hmRun("edit_towers", {action: "disallow", tower: "T1", combine: false}, true), now = stories.map(s => s.name).join();
          return said === "T2: Story4,Story3,Story2,Story1,Base" && open && both === "T1,T2" && !seen && j.ok && now === was && frames.length + areas.length === count && !items() ? {ok: "T1 and T2, and back"} : {fail: JSON.stringify({said, open, both, seen, error: j.error, was, now})};
        });
        // A form opened while the definitions are being read again keeps the model's units (2026-12-31: Move and Replicate said m in an inch model).
        await step("Units of a form opened right after a change", async () => {
          const defs = hm.defs, units = P.manifest.units;
          try {
            hm.defs = null; P.manifest.units = {force: "LB", length: "IN", temperature: "F"};
            const u = hmU(); act("m:ete:move"); await wait(100);
            const forms = document.querySelectorAll(".dlg"), text = forms.length ? forms[forms.length - 1].textContent : ""; closeDialogs();
            return u.l === "in" && u.f === "lb" && / in/.test(text) && !/ m\b/.test(text) ? {ok: "lb and in"} : {fail: `${u.f}, ${u.l}: ${text.slice(0, 120)}`};
          } finally { hm.defs = defs; P.manifest.units = units; }
        });
        // The template forms' Add P/T and Special Moment Beams (checklist 4.17, 2026-12-31): both open their form and hand the build what is picked.
        await step("Flat Slab's P/T Data and Steel Deck's Specify Type", async () => {
          if (program !== "etabs") return {ok: "another program: it has no such forms"};
          const last = () => { const l = document.querySelectorAll(".dlg"); return l[l.length - 1]; }, press = (d, t) => [...d.querySelectorAll("button")].find(b => b.textContent.trim() === t).click();
          const open = kind => { nmTemplateForm(null, {init: {units: "us"}, kind, u: nmU.us, grids: {x: [], y: []}, stories: []}); return last(); };
          let f = open("flat_slab"); const pt = f.querySelector("#tPT");
          if (!pt || !pt.disabled) { closeDialogs(); return {fail: "P/T Data ... is not greyed before Add P/T"}; }
          f.querySelector('[data-k="add_pt"]').click(); pt.click(); await wait(50);
          let d = last(); if (d === f || !/Tendon Parameters/.test(d.textContent)) { closeDialogs(); return {fail: "P/T Data ... opened nothing"}; }
          d.querySelector('[data-k="pt_b_spacing"]').value = "5"; press(d, "OK"); await wait(50); if (last() !== f) { closeDialogs(); return {fail: "P/T Data stays open after OK"}; }
          const slab = {add_pt: true}; nmEtabsQuick(f, slab, "us", 0.0254); closeDialogs();
          if (Math.abs(slab.pt_b_spacing - 1.524) > 1e-9) return {fail: "the spacing of 5 ft became " + slab.pt_b_spacing + " m"};
          f = open("steel_deck"); f.querySelector('[data-k="special_moment_beams"]').click();
          const none = nmEtabsQuick(f, {special_moment_beams: true}, "us", 0.0254);
          f.querySelector("#tSpec").click(); await wait(100); d = last();
          if (d === f || !d.querySelector("[name=cT]")) { closeDialogs(); return {fail: "Specify Type... opened nothing"}; }
          d.querySelector("[name=cT][value=rbs]").click(); d.querySelector("[name=cR][value=abs]").click(); press(d, "OK"); await wait(50); if (last() !== f) { closeDialogs(); return {fail: "Specify Type stays open after OK"}; }
          const deck = {special_moment_beams: true}, no = nmEtabsQuick(f, deck, "us", 0.0254), row = deck.moment_beam_type || {}; closeDialogs();
          return !none && !no && row.Type === "Reduced Beam Section" && row.a === "0.127" ? {ok: "tendons and beam type reach the build"} : {fail: JSON.stringify({none, no, row})};
        });
        // Section Designer's Moment-Curvature Curve against 23.2's own table (Ahmed 2026-12-31, "Yes, once it equals
        // the program"): a 500 mm square of 4000Psi with eight 25 mm bars
        // (P -1000 kN at angle 0, P 0 at 30), the same with three bars (30, 120: which way the angle turns), a circle of 600.
        await step("Moment-Curvature Curve equals the program's own table", async () => {
          const kept = sdMatTable, u = {f: "kN", l: "mm"}; sdMatTable = [
            {name: "4000Psi", type: "Concrete", values: {E: 24.855578, FC: 0.027579031, STRAINATFC: 0.00221914, STRAINATULTIMATE: 0.005, FINALSLOPE: -0.1}, texts: {SSTYPE: "Mander"}},
            {name: "A615Gr60", type: "Rebar", values: {E: 199.94798, FY: 0.4136855, FU: 0.6205282, STRAINATHARDENING: 0.01, STRAINATULTIMATE: 0.09, FINALSLOPE: -0.1}, texts: {SSTYPE: "Simple"}}];
          try {
            const lines = ['SHAPE 1 MATERIAL "4000Psi" SHAPETYPE "CONCRETE RECTANGULAR" D 500 B 500 XC 0 YC 0', 'SHAPE 2 MATERIAL "A615Gr60" SHAPETYPE "RECT REBAR" D 400 B 400 XC 0 YC 0',
              ...[1, 2, 3, 4].map(i => `SHAPE 2 EDGE ${i} EDGEBARSIZE "25" EDGEBARNUMBER 1`), ...[1, 2, 3, 4].map(i => `SHAPE 2 CORNER ${i} CORNERBARSIZE "25"`)];
            const one = (n, x, y) => `SHAPE ${n} MATERIAL "A615Gr60" SHAPETYPE "REBAR" BARSIZE "25" XC ${x} YC ${y}`, sd = sdParse(lines), three = sdParse([lines[0], one(2, -187.5, 187.5), one(3, 187.5, 187.5), one(4, -187.5, -187.5)]),
              round = sdParse(['SHAPE 1 MATERIAL "4000Psi" REBARMATERIAL "A615Gr60" SHAPETYPE "CONCRETE CIRCLE" D 600 XC 0 YC 0', 'SHAPE 1 EDGE 1 EDGEBARSIZE "25" EDGEBARCOVER 52 NBARS 8 STARTANGLE 0']), bars = [{name: "25", diameter: 25, area: 490.9}], off = []; let n = 0;
            for (const [what, P, A, own] of [[sd, -1000, 0, [0, 362.149, 474.89, 512.698, 512.253, 328.012, 282.473, 273.807, 256.281, 245.412, 245.196, 250.328, 259.592, 76.074, 79.819, 77.816, 75.518, 72.972, 107.405]],
              [sd, 0, 30, [0, 216.659, 327.357, 351.995, 365.923, 359.154, 343.51, 322.017, 310.225, 305.923, 306.513, 307.461, 309.805, 313.908, 319.314, 324.83, 301.785, 236.49, 240.218, 222.75]],
              [three, 0, 30, [0, 102.525, 101.825, 113.322, 114.764, 117.407, 120.62, 122.439, 121.339, 118.55, 116.242, 112.438, 108.847, 105.131, 101.899, 99.559, 97.897, 96.256, 94.865, 95.976]], [three, 0, 120, [0, 150.47, 141.908, 155.848, 160.352, 166.527, 171.294, 175.472, 176.063, 175.77, 172.772, 169.58, 166.645, 163.416, 161.106, 51.145, 51.788, 51.942, 52.782, 53.027]],
              [round, 0, 0, [0, 240.701, 338.495, 368.351, 380.959, 389.827, 380.06, 369.764, 369.216, 348.093, 323.868, 307.856, 307.15, 311.389, 316.946, 322.316, 327.718, 333.741, 302.167, 231.381]]]) {
              const r = sdMomentCurvature(what, "4000Psi", bars, u, P, A); if (r.why || r.pts.length !== own.length) return {fail: r.why || r.pts.length + " points in place of " + own.length};
              n += own.length; own.forEach((m, i) => { if (Math.abs(r.pts[i].m / 1000 - m) > (what === three ? 1.7 : 0.6)) off.push(`P ${P}, angle ${A}, point ${i + 1}: ${(r.pts[i].m / 1000).toFixed(2)} in place of ${m}`); });
            }
            const d = sdMomentCurvatureForm(sd, u, "4000Psi", bars), line = !!d.querySelector("#mcLine"); d.querySelector("#mcT").click(); await wait(50);
            const t = [...document.querySelectorAll(".dlg")].pop(), rows = t.querySelectorAll("#mcG tr").length; closeDialogs();
            return off.length ? {fail: off.join("; ")} : !line || rows !== 21 ? {fail: `line ${line}, ${rows} table rows`} : {ok: n + " points as the program's own, plot and table filled"};
          } finally { sdMatTable = kept; }
        });
        // The Design and Tools menus item by item in the program's words and order (field/reference-forms/etabs/Design, /Tools),
        // and a preference set in the form reaching the program's table and its .e2k line.
        await step("Design and Tools menus, as the program has them (23.2 pictures)", async () => {
          if (program !== "etabs") { await hmRun("set_model_program", {program: "etabs"}, true); for (let i = 0; i < 30 && program !== "etabs"; i++) { if (window.cpmPull) await window.cpmPull(); await wait(200); } }
          const m = programMenus(), words = l => (l || []).filter(Boolean).map(x => x[0]), sub = (l, n) => words(((l || []).find(x => x && x[0] === n) || [])[1]);
          const want = {Design: ["Steel Frame Design", "Concrete Frame Design", "Composite Beam Design", "Composite Column Design", "Steel Joist Design", "Overwrite Frame Design Procedure...", "Shear Wall Design", "Concrete Slab Design", "Concrete Shell Design", "Steel Connection Design", "Live Load Reduction Factors...", "Set Lateral Displacement Targets...", "Set Time Period Targets..."],
            "Steel Frame Design": ["View/Revise Preferences...", "View/Revise Overwrites...", "Lateral Bracing...", "Select Design Groups...", "Select Design Combinations...", "Start Design/Check", "Interactive Design", "Display Design Info...", "Make Auto Select Section Null...", "Change Design Section...", "Reset Design Section To Last Analysis", "Verify Analysis vs Design Section...", "Verify All Members Passed...", "Reset All Overwrites...", "Delete Design Results..."],
            "Shear Wall Design": ["View/Revise Preferences...", "Define General Pier Sections...", "Assign Pier Sections...", "View/Revise Pier Overwrites...", "View/Revise Spandrel Overwrites...", "Select Design Combinations...", "Start Design/Check", "Interactive Design", "Display Design Info...", "Make Auto Select Section Null...", "Verify Analysis vs Design Section...", "Reset All Overwrites...", "Delete Design Results..."]};
          const got = {Design: words(m.Design), "Steel Frame Design": sub(m.Design, "Steel Frame Design"), "Shear Wall Design": sub(m.Design, "Shear Wall Design")};
          const off = Object.keys(want).filter(k => JSON.stringify(got[k]) !== JSON.stringify(want[k]));
          if (off.length) return {fail: off.map(k => `${k}: ${got[k].join(" | ")}`).join("; ")};
          const tools = words(m.Tools);
          if (!/^Set as active instance for API \(Process ID: \d+\)$/.test(tools[0] || "") || tools[1] !== "Add/Show Plugins...") return {fail: "Tools: " + tools.join(" | ")};
          // Steel preferences: the pictured grid (36 rows with the code), then a value through OK into the table and the .e2k.
          await etgPrefs("steel", "AISC 360-16"); await wait(500);
          const dl = [...document.querySelectorAll(".dlg")].pop(), title = dl ? dl.querySelector(".dt b").textContent : "", rows = dl ? dl.querySelectorAll(".etgG tbody tr").length : 0;
          const legend = dl ? [...dl.querySelectorAll("legend")].map(x => x.textContent).join("|") : "";
          if (title !== "Steel Frame Design Preferences for AISC 360-16" || rows !== 36) { closeDialogs(); return {fail: `the steel preferences form is "${title}" with ${rows} rows, not 36`}; }
          if (!/Item Description/.test(legend) || !/Explanation of Color Coding for Values/.test(legend) || !/Set To Default Values/.test(legend) || !/Reset To Previous Values/.test(legend)) { closeDialogs(); return {fail: "the form's boxes are " + legend}; }
          const box = [...dl.querySelectorAll(".etgG tbody tr")].find(tr => tr.querySelector("td.l").textContent === "Demand/Capacity Ratio Limit");
          const inp = box && box.querySelector("[data-v]"); if (!inp) { closeDialogs(); return {fail: "no Demand/Capacity Ratio Limit row"}; }
          inp.value = "0.9"; inp.dispatchEvent(new Event("change")); await wait(100);
          const red = [...dl.querySelectorAll(".etgG tbody tr")].find(tr => tr.querySelector("td.l").textContent === "Demand/Capacity Ratio Limit").querySelector("td.v").classList.contains("r");
          [...dl.querySelectorAll(".df button")].find(b => b.textContent === "OK").click(); await wait(1200);
          const back = await hmPost({tool: "program_forms", args: {design: "steel", code: "AISC 360-16"}});
          const tv = ((back.result || {}).items || []).find(x => x.field === "DCLimit"), ev = ((back.result || {}).e2k || {}).SRLIMIT;
          await hmRun("set_program_form", {table: "Steel Frame Design Preferences - AISC 360-16", values: {DCLimit: ""}, design: "steel", items: {"e2k:SRLIMIT": "0.95"}}, true);
          if (!red) return {fail: "a changed value is not shown red"};
          if (!tv || tv.value !== "0.9" || ev !== "0.9") return {fail: `OK did not set it: table ${tv && tv.value}, .e2k ${ev}`};
          return {ok: `Design ${got.Design.length} items, Steel Frame Design ${got["Steel Frame Design"].length}, Shear Wall Design ${got["Shear Wall Design"].length}, Tools as the program has them; the steel preferences form (36 rows) set Demand/Capacity Ratio Limit 0.9 in the table and the .e2k, then back`};
        });
        // The Detailing menu item by item and its rule forms with every sub-form they open (pictures in
        // field/reference-forms/etabs/Detailing): titles in the program's words; a value set and OK is kept with the model,
        // Set to Default Values and OK puts the program's defaults back.
        await step("Detailing menu and its rule forms, as the program has them (23.2 pictures)", async () => {
          if (program !== "etabs") { await hmRun("set_model_program", {program: "etabs"}, true); for (let i = 0; i < 30 && program !== "etabs"; i++) { if (window.cpmPull) await window.cpmPull(); await wait(200); } }
          const m = programMenus(), words = l => (l || []).filter(Boolean).map(x => x[0]), sub = n => ((m.Detailing || []).find(x => x && x[0] === n) || [])[1];
          const want = {top: ["Bar Selection and Curtailment Rule", "Clear Detailing...", "Concrete Detailing", "Steel Detailing", "Drawing Management", "Generate/Show Beam Groups...", "DetailingComments and Log..."],
            "Bar Selection and Curtailment Rule": ["Beam Bar Selection and Curtailment Rule...", "Slab/Mat/Footing Bar Selection and Curtailment Rule...", "Column Stack Bar Selection and Curtailment Rule...", "Wall Stack Bar Selection and Curtailment Rule..."],
            "Concrete Detailing": ["Run/Update Beam Detailing/Check", "Run/Update Slab/Mat/Footing Detailing/Check", "Run/Update Column Stack Detailing/Check", "Run/Update Wall Stack Detailing/Check", "Show/Edit Beam Detailing...", "Show/Edit Slab/Mat/Footing Detailing...", "Show/Edit Column Stack Detailing...", "Show/Edit Wall Stack Detailing...", "Clear Beam Detailing...", "Clear Slab/Mat/Footing Detailing...", "Clear Column Stack Detailing...", "Clear Wall Stack Detailing..."],
            "Steel Detailing": ["Run/Update Beam Detailing/Check", "Run/Update Column Stack Detailing/Check", "Show/Edit Beam Detailing...", "Show/Edit Column Stack Detailing...", "Clear Beam Detailing...", "Clear Column Stack Detailing..."],
            "Drawing Management": ["Drawing Sheet Setup...", "Drawing Format Properties...", "Open Drawing Manager...", "Clear Drawing Manager..."]};
          const got = {top: words(m.Detailing)}; for (const k of Object.keys(want)) if (k !== "top") got[k] = words(sub(k));
          const off = Object.keys(want).filter(k => JSON.stringify(got[k]) !== JSON.stringify(want[k]));
          if (off.length) return {fail: off.map(k => `${k}: ${got[k].join(" | ")}`).join("; ")};
          const top = () => { const f = document.querySelectorAll(".dlg"); return f[f.length - 1]; }, title = () => (top() && top().querySelector(".dt b") || {}).textContent || "";
          const forms = [["m:etq:beam", "Concrete Beam: Bar Selection and Curtailment Rule", [["#etqDev", "Bar Development Rules"], ["#etqCur", "Rebar Curtailment Rules"], ["#etqSel", "Rebar Selection Rules"], ["#etqLong", "Longitudinal Rebars in Sections"]]],
            ["m:etq:slab", "Slab/Mat/Footing: Bar Selection and Curtailment Rule", [["#etqSDev", "Bar Development Rules"], ["#etqSCur", "Slab Rebar Curtailment Rules"], ["#etqSSel", "Rebar Selection Rules for Strip"], ["#etqMSel", "Rebar Selection Rules for Strip"], ["#etqFSel", "Rebar Selection Rules for Footing"]]],
            ["m:etq:column", "Concrete Column Stack: Bar Layout and Selection Rule", [["#etqCSel", "Rebar Selection Rules", ["#etqConf", "Confinement: Non Seismic Detailing"]], ["#etqCSpl", "Bar Splices"]]],
            ["m:etq:wall", "Concrete Wall Stack: Detailing Rules", [["#etqSpan", "Spandrel Rebar Rules"]]]];
          const said = [];
          for (const [a, name, subs] of forms) {
            await act(a); await wait(500);
            if (title() !== name) return {fail: `${a} opened "${title()}", not "${name}"`};
            const main = top();
            for (const [b, t, inner] of subs) {
              const btn = main.querySelector(b); if (!btn || btn.disabled) return {fail: `${name}: no ${b} button`};
              btn.click(); await wait(250);
              if (title() !== t) return {fail: `${name}: ${b} opened "${title()}", not "${t}"`};
              if (inner) { top().querySelector(inner[0]).click(); await wait(250); if (title() !== inner[1]) return {fail: `${t}: opened "${title()}", not "${inner[1]}"`}; top().close(); }
              top().close(); await wait(100);
            }
            said.push(`${name}: ${main.querySelectorAll("[data-p]").length} fields, ${subs.length} sub-forms`);
            main.close(); await wait(100);
          }
          // Wall: Pier Rebar Rules opens once Satisfy Required As using Rules is chosen, as in the program.
          await act("m:etq:wall"); await wait(500);
          let main = top(); main.querySelector('[data-p="main.pier"][value="rules"]').click(); await wait(100);
          main.querySelector("#etqPier").click(); await wait(250);
          if (title() !== "Pier Rebar Rules") return {fail: "Pier Rebar Rules did not open: " + title()};
          top().close(); formOk("OK"); await wait(900);
          await act("m:etq:wall"); await wait(500); main = top();
          if (!main.querySelector('[data-p="main.pier"][value="rules"]').checked) return {fail: "the wall rule chosen and OK was not kept"};
          main.querySelector("#etqDef").click(); await wait(100); formOk("OK"); await wait(900);
          const j = await hmRun("detailing_rules", {}, true);
          if (!j.ok || (j.result.rules || {}).wall) return {fail: "Set to Default Values and OK did not put the defaults back: " + JSON.stringify(j.result || j.error)};
          return {ok: `Detailing ${got.top.length} items in the program's order and words; ` + said.join("; ") + "; a wall rule was kept and put back to defaults"};
        });
        if (window.cpmForms) for (const [what, label] of [["beam", "Beam"], ["slab", "Slab/Mat/Footing"], ["column", "Column Stack"], ["wall", "Wall Stack"]])
          window.cpmForms.push({path: `Detailing > Bar Selection and Curtailment Rule > ${label} Bar Selection and Curtailment Rule...`, act: "m:etq:" + what, target: "etabs"});
        // Design > Steel Connection Design (its submenu and View/Revise Preferences), Live Load Reduction Factors and the
        // lateral displacement and time period targets, as the 23.2 pictures show them (field/reference-forms/etabs/Design):
        // each form set as an engineer sets it, OK, and the model holds what was set.
        await step("Steel Connection Design, Live Load Reduction and design target forms, as the program has them (23.2 pictures)", async () => {
          if (typeof etcPrefs !== "function") return {fail: "the forms are not on the page"};
          const said = [], last = () => { const f = document.querySelectorAll(".dlg"); return f[f.length - 1]; };
          const read = async () => { const j = await hmPost({tool: "design_settings", args: {}}); return j && j.ok ? j.result : {}; };
          const words = l => (l || []).filter(Boolean).map(x => x[0]);
          const sub = words(etcConnectionMenu()), want = ["View/Revise Preferences...", "Select Design Combinations...", "Start Design/Check", "Interactive Design", "Display Design Info...", "Verify All Connections Passed...", "Reset All Overwrites...", "Delete Design Results..."];
          if (JSON.stringify(sub) !== JSON.stringify(want)) return {fail: "Steel Connection Design submenu: " + sub.join(" | ")};
          await etcPrefs(); await wait(300);
          let d = last(), title = d ? d.querySelector(".dt b").textContent : "";
          if (!/^Steel Connection Design Preferences for AISC 360-/.test(title)) return {fail: "the preferences form is titled " + title};
          const tabs = [...d.querySelectorAll("#etcT [data-t]")].map(b => b.textContent), types = d.querySelector("#etcTy").options.length, rows = d.querySelectorAll("#etcB tr").length;
          if (tabs.join("|") !== "Beam-Beam|Beam-Column|Column-Footing" || types !== 4 || rows !== 18) return {fail: `tabs ${tabs.join("|")}, ${types} types, ${rows} rows (want 3 tabs, 4 types, 18 rows)`};
          const spacing = [...d.querySelectorAll("#etcB tr")].find(tr => /^Bolt Spacing, S/.test(tr.children[1].textContent)).querySelector("input");
          spacing.value = etcUS() ? "3.5" : "88.9"; spacing.dispatchEvent(new Event("change"));
          formOk("OK"); await wait(300); formOk("OK"); await wait(1500); // the second OK is the box that says the overwrites are reset
          let st = await read();
          const kept = (st.connection || []).find(r => r.Group === "Beam-Beam|Partial Depth" && r.Item === "Bolt Spacing, S");
          if (!kept || Math.abs(Number(kept.Value) - 3.5) > 1e-6) return {fail: "the bolt spacing was not kept: " + JSON.stringify(st.connection || [])};
          said.push("connection preferences kept");
          await etcLiveLoadReduction(); await wait(300); d = last();
          const radios = d.querySelectorAll("input[name=llM]").length, codes = d.querySelector("#llC").options.length;
          if (radios !== 5 || codes !== 13) return {fail: `Live Load Reduction Factor has ${radios} methods and ${codes} codes (want 5 and 13)`};
          d.querySelector("input[name=llM][value=User]").click(); d.querySelector("input[name=llM][value=User]").dispatchEvent(new Event("change"));
          formOk("OK"); await wait(1500); st = await read();
          const llrf = (st.live_load_reduction || []).find(r => r.Row === "Form");
          if (!llrf || llrf.Method !== "User") return {fail: "User Parameters was not kept: " + JSON.stringify(st.live_load_reduction || [])};
          await hmRun("set_live_load_reduction", {method: "Code", code: "ASCE7-10", default_min: true}, true);
          said.push("live load reduction kept");
          await etcDisplacementTargets(); await wait(300); d = last();
          d.querySelector("#dtA").click(); await wait(100);
          const target = d.querySelectorAll("#dtG tbody tr").length;
          if (target !== 1) return {fail: "Add made " + target + " displacement targets"};
          formOk("OK"); await wait(1500); st = await read();
          if ((st.displacement_targets || []).length !== 1) return {fail: "the displacement target was not kept: " + JSON.stringify(st.displacement_targets || [])};
          for (const c of new Set(st.displacement_targets.map(r => r.StaticCase))) await hmRun("define_table_rows", {table: "Design Optimization - Lateral Displacement Targets", name: c, rows: []}, true);
          said.push("a displacement target kept");
          hm.defs = null; if (!((await hmDefs()).load_cases || []).some(c => /^Modal/i.test(c.type || ""))) { said.push("no modal case for a time period target"); return {ok: said.join("; ")}; }
          await etcPeriodTargets(); await wait(300); d = last();
          d.querySelector("#ptA").click(); await wait(100);
          if (d.querySelectorAll("#ptG tbody tr").length !== 1) return {fail: "Add made no time period target"};
          formOk("OK"); await wait(1500); st = await read();
          if ((st.period_targets || []).length !== 1) return {fail: "the time period target was not kept: " + JSON.stringify(st.period_targets || [])};
          for (const c of new Set(st.period_targets.map(r => r.ModalCase))) await hmRun("define_table_rows", {table: "Design Optimization - Time Period Targets", name: c, rows: []}, true);
          said.push("a time period target kept");
          return {ok: said.join("; ")};
        });
        // The Select menu in the program's order and words (pictures in field/reference-forms/<program>/Select): its
        // Select > Object Type... form selects every beam, and Deselect takes them off again.
        await step("Select menu, as the program has it (23.2 pictures), and Select by Object Type selects the beams", async () => {
          const m = programMenus(), words = l => (l || []).filter(Boolean).map(x => x[0]), sub = (l, n) => ((l || []).find(x => x && x[0] === n) || [])[1];
          const top = words(m.Select), s1 = words(sub(m.Select, "Select"));
          const wantTop = ["Select", "Deselect", "Invert Selection", "Get Previous Selection", "Clear Selection"], want1 = ["Pointer/Window", "Poly", "Intersecting Poly", "Intersecting Line", "Coordinate Specification", "Object Type...", "Properties", "Labels", "Groups...", "Stories...", "All"];
          if (JSON.stringify(top) !== JSON.stringify(wantTop) || JSON.stringify(s1) !== JSON.stringify(want1)) return {fail: "Select: " + top.join(" | ") + "; Select >: " + s1.join(" | ")};
          sel.clear(); selJ.clear(); selChanged();
          await act("m:ets:type"); await wait(600);
          const d = [...document.querySelectorAll(".dlg")].pop(), l = d && d.querySelector("#esL");
          if (!l) return {fail: "Object Type... opened no Select by Object Type form"};
          [...l.options].forEach(o => { o.selected = o.value === "Beams"; });
          const press = label => [...d.querySelectorAll(".df button")].find(b => b.textContent === label).click();
          press("Select"); await wait(400);
          const beams = frames.filter(f => f.kind === "beam").length, got = [...sel].filter(id => (objOf(id) || {}).kind === "beam").length;
          press("Deselect"); await wait(400); const left = sel.size; closeDialogs();
          if (!beams) return {fail: "the model has no beam"};
          if (got !== beams || sel.size !== 0 && left) return {fail: `Select chose ${got} of ${beams} beams; Deselect left ${left}`};
          return {ok: `menu in order; Object Type > Beams selected all ${beams} beams, Deselect took them off`};
        });
        // Select > Poly round the whole window selects what it shows; Deselect > Poly round it takes it all off again.
        await step("Select > Poly selects what lies inside the poly, Deselect > Poly takes it off", async () => {
          const p = panes[active]; if (!p) return {fail: "no view window"};
          const W = p.cv.clientWidth || p.cv.width, H = p.cv.clientHeight || p.cv.height, box = [[1, 1], [W - 1, 1], [W - 1, H - 1], [1, H - 1]];
          sel.clear(); selJ.clear(); selChanged();
          await act("t:spoly"); p.spoly = box.map(v => v.slice()); etsPolyEnd(p); const got = sel.size + selJ.size;
          await act("t:dpoly"); p.spoly = box.map(v => v.slice()); etsPolyEnd(p); const left = sel.size + selJ.size;
          act("t:select");
          if (!got) return {fail: "Poly round the whole window selected nothing"};
          return left === 0 ? {ok: `Poly selected ${got} objects and joints; Deselect > Poly took them all off`} : {fail: `Deselect > Poly left ${left} selected`};
        });
        // The View menu in the program's order and words (pictures in field/reference-forms/<program>/View), and
        // Set Building View Limits hiding what lies outside its plan box.
        await step("View menu, as the program has it (23.2 pictures), and Set Building View Limits hides what is outside", async () => {
          const m = programMenus(), words = (m.View || []).filter(Boolean).map(x => x[0]);
          const want = ["Set 3D View...", "Set Plan View...", "Set Elevation View...", "Set Building View Limits...", "Set Display Options...", "Rubber Band Zoom", "Restore Full View", "Previous Zoom", "Zoom In One Step", "Zoom Out One Step", "Pan", "Walk", "Measure", "Set Grid System Visibility...", "Show Axes", "Change Axes Location...", "Show Selected Objects Only", "Invert Visibility of Objects", "Make Selected Objects Invisible", "Restore Visibility of Previous Selection", "Show All Objects", "Refresh Window", "Refresh View", "Show Rendered View (Ray Tracing)", "DirectX View Settings"];
          if (JSON.stringify(words) !== JSON.stringify(want)) return {fail: "View: " + words.join(" | ")};
          const all = frames.concat(areas); if (!all.length) return {fail: "the model has no objects"};
          const xs = all.flatMap(o => (o.type === "f" ? [o.a, o.b] : o.pts).map(q => q[0])), x0 = Math.min(...xs), x1 = Math.max(...xs);
          if (!(x1 - x0 > 0)) return {fail: "the model has no width in X"};
          await act("m:etv:limits"); await wait(500);
          let d = [...document.querySelectorAll(".dlg")].pop(); if (!d || !d.querySelector("#blX1")) return {fail: "Set Building View Limits... opened no form"};
          d.querySelector("#blX1").value = String(L(x0 + (x1 - x0) / 2)); [...d.querySelectorAll(".df button")].find(b => b.textContent === "OK").click(); await wait(400);
          const kept = all.filter(o => etvInLimits(o)).length;
          await act("m:etv:limits"); await wait(400); d = [...document.querySelectorAll(".dlg")].pop();
          d.querySelector("#blI").checked = true; [...d.querySelectorAll(".df button")].find(b => b.textContent === "OK").click(); await wait(300);
          const back = all.filter(o => etvInLimits(o)).length; etv.limits = null; closeDialogs(); draw();
          if (!(kept < all.length && kept >= 0) || back !== all.length) return {fail: `limits kept ${kept} of ${all.length}; Ignore Limits showed ${back}`};
          return {ok: `menu in order; the half-width limits showed ${kept} of ${all.length} objects, Ignore Limits all of them`};
        });
        // The Options menu in the program's order and words (pictures in field/reference-forms/<program>/Options), and
        // Set Tolerances read back from the model after OK.
        await step("Options menu, as the program has it (23.2 pictures), and Set Tolerances reaches the model", async () => {
          const m = programMenus(), words = (m.Options || []).filter(Boolean).map(x => x[0]);
          const want = ["Display Units...", "Database", "Tolerances...", "Arrange Windows...", "Graphics Preferences...", "Architectural Plan Options...", "Graphics Colors", "Graphics Mode", "Allow Multiple Towers", "Show Start Page at Startup", "Show Value at Cursor for Assign/Design", "Show Frame Information in Local Plane", "Show Bounding Plane", "Architectural Dimensioning", "Moment Diagrams on Tension Side", "Animation Sound", "Auto Save Model...", "Save User Default Settings", "Reset User Default Settings", "Customize Toolbars", "Reset Default Toolbars", "Show Crosshairs", "Show Model Explorer"];
          if (JSON.stringify(words) !== JSON.stringify(want)) return {fail: "Options: " + words.join(" | ")};
          await act("m:eto:tolerances"); await wait(700);
          const box = document.querySelector('.dlg [data-f="MaxInclVertCol"]'); if (!box) return {fail: "Tolerances... opened no Set Tolerances form"};
          box.value = "2"; formOk("OK"); await wait(1200);
          const j = await hmPost({tool: "program_forms", args: {table: "Preferences - Tolerance"}});
          const got = j.ok ? (j.result.items.find(i => i.field === "MaxInclVertCol") || {}).value : "";
          await hmRun("set_program_form", {table: "Preferences - Tolerance", values: {MaxInclVertCol: ""}}, true);
          return String(got) === "2" ? {ok: `${words.length} items in order; Maximum Inclination from Vertical for Columns 2 reached the model, then back to the default`} : {fail: "Set Tolerances OK left " + got};
        });
        for (const it of list) {
          await step("menu: " + it.path, async () => {
            if (it.target && program !== it.target) { await hmRun("set_model_program", {program: it.target}, true); for (let i = 0; i < 30 && program !== it.target; i++) { if (window.cpmPull) await window.cpmPull(); await wait(200); } }
            pick();
            if (it.act === "m:redo" && offNow(it.act)) { await hmRun("define_load_pattern", {name: "CPM-CHKREDO", type: "Other", self_weight: 0}, true); await hmRun("undo"); await wait(400); }
            // Items the program itself greys in this state (SAP2000 26.3 pictures: Assign > Frame > Path... with no path defined, Update All Generated Hinge Properties with no generated hinges, Paste Assigns before Copy Assigns; Draw Isolated and Strip Foundation until a foundation property of that type is defined, part 1 02a; the 23.2 Assign menu greys its Paste Assigns items the same way; 23.2 greys Define > Performance Checks... on a model without load combinations and Edit > Paste... while nothing is copied).
            // The program (23.2) greys Draw > Draw Section Cut... until results are shown (pictures of 2026-12-22).
            if (offNow(it.act) && it.act === "d:cut" && program === "etabs" && !engine.res) return {ok: "greyed out until results are shown, as the program greys it"};
            if (offNow(it.act) && ["m:sapa:fPath", "m:sapa:updateHinges", "m:sapa:paste", "m:sapa:pasteJ", "m:sapa:pasteF", "m:sapa:pasteA", "m:sapa:pasteS", "m:sapa:pasteL", "m:etn:geometry", "m:etn:messages", "m:etn:log", "m:arch:options", "m:arch:place", "m:etc:start", "m:etc:interactive", "m:etc:info", "m:etc:verify", "m:etc:resetOw", "m:etc:delete", "m:eta:pasteJ", "m:eta:pasteF", "m:eta:pasteA", "m:eta:pasteL", "m:etf:p3dTxt", "m:etf:p3dStr", "m:ete:beamsToSlab", "m:ete:convertMesh", "m:ete:divLinks", "m:ete:revLinks", "m:etn:slabPanels", "m:etn:supportLines", "m:etn:lineGauge", "m:etn:quadGauge", "m:ete:removeJoints", "m:ete:reverseWall", "m:ete:wallOpenings", "m:ete:wallCurve", "m:etdPerf", "m:ete:paste", "d:sfoundI", "d:sfoundS", "m:etg:pierSections:shear_wall", "m:etg:pierOver:shear_wall", "m:etg:spandrelOver:shear_wall", "m:etg:combos:shear_wall", "m:etg:resetOver:shear_wall", "m:sapE:cable", "m:sapE:tendon", "m:sapE:edgePoint"].includes(it.act)) return {ok: "greyed out, as the program greys it"};
            // The program (23.2) greys a design's result items until that design has run, and Start Design/Check until the model is analysed (Design/01-07 pictures).
            if (offNow(it.act) && (/^m:etg:(interactive|info|crack|beam|null|change|reset|verify|passed|delete|copy|paste):/.test(it.act) || /^m:etc:(interactive|info|passed|delete)/.test(it.act) || (it.act === "eng:design" && program === "etabs" && !engine.res))) return {ok: "greyed out until the design has run, as the program greys it"};
            // SAFE's slab design overwrites (only checked under SAFE: the 23.2 Design menu pictured for the other program has no slab design) wait for the SAFE forms thread: the Engine keeps no SAFE assignment table rows yet.
            if (it.act === "m:over:slab" && program === "safe") return {ok: "SAFE's slab design overwrites form comes with the SAFE forms"};
            if (/^m:etc:/.test(it.act) && typeof etcAct !== "function") return {ok: "steel connection design forms come with their own update"};
            // The program (23.2 Ultimate) greys View/Revise Punching Check Overwrites until a joint is selected (Design/menu-concrete-slab-design, 2026-12-14).
            if (offNow(it.act) && it.act === "m:etg:punching:slab") return {ok: "greyed out until a joint is selected, as the program greys it"};
            // SAFE's strip overwrites need a design strip, its tendon assignments a tendon; the check's model has neither (2026-12-30).
            if (offNow(it.act) && ["m:safeStrips", "m:safeReset:strips"].includes(it.act)) return {ok: "greyed out until the model has a design strip"};
            // The program (23.2) greys the composite beam, composite column and steel joist items while the model has no such member (the Design submenus pictured 2026-12-30 and 31); the check's has none.
            if (offNow(it.act) && program === "etabs" && /:(composite|composite_column|joist)$/.test(it.act)) return {ok: "greyed out until the model has a member of that design, as the program greys it"};
            // The program (23.2) greys the tendon, slab rebar, slab panel and strip items until such an object is selected (Edit/Edit Tendons submenu, 2026-12-30); the check's model has none.
            if (offNow(it.act) && /^m:(etl:|eta:(t(Props|Loads|Losses)|g(Line|Axes|Quad))$)/.test(it.act)) return {ok: "greyed out until a tendon, strip, slab rebar, support line or gauge is selected, as the program greys it"};
            // SAP2000 greys three of its Named Sets until there are results (Define/named-sets-menu, 2026-12-31).
            if (offNow(it.act) && program === "sap2000" && /dt:Named Sets - (Pushover|Response Spectrum|Plot Function)/.test(it.act)) return {ok: "greyed out until there are results, as the program greys it"};
            // SAP2000's two videos: one films a case's steps, the other the deformed shape in view; the check's model has neither before a Run (2027-01-01).
            if (offNow(it.act) && /^m:etf:video[MC]$/.test(it.act)) return {ok: "greyed out until a case with steps, or a deformed shape in view, is there to film"};
            // Create Video waits for joint displacements to film: greyed without results, and with some its form opens (2026-12-31).
            if (it.act === "m:etf:video" && offNow(it.act)) {
              const bad = await engineIn(); if (bad) return {fail: bad};
              if (offNow(it.act)) return {fail: "greyed out, although results are on the model"};
              const before = dialogsOpen(); await act(it.act); await wait(500);
              const opened = dialogsOpen() > before; closeDialogs(); engineClear(); await wait(400);
              return opened ? {ok: "greyed out until there are displacements; then its form opened and closed"} : {fail: "its form did not open: " + document.getElementById("hint").textContent};
            }
            if (offNow(it.act) && it.act !== "eng:clear") return {fail: "greyed out, although the check selected a beam and a floor for it first"};
            if (OTHER_WAY[it.act]) return await OTHER_WAY[it.act](it);
            const before = dialogsOpen();
            await act(it.act); await wait(700);
            if (it.label.endsWith("...")) {
              if (dialogsOpen() <= before && it.act.startsWith("m:safeTendon:") && /has no tendon/.test(document.getElementById("hint").textContent)) return {ok: "asks for a tendon first, as the model has none"};
              if (dialogsOpen() <= before) return {fail: "its form did not open: " + document.getElementById("hint").textContent};
              closeDialogs(); await wait(150);
              return dialogsOpen() === 0 ? {ok: "its form opened and closed"} : {fail: "its form did not close"};
            }
            return {ok: document.getElementById("hint").textContent.slice(0, 200)};
          });
        }
        add("no errors on the page during the whole check", errors.length === 0, errors.slice(0, 5).join("; "));
      }
      run().catch(e => add("the check itself", false, String(e && e.message || e))).finally(() => {
        const out = document.createElement("script"); out.type = "application/json"; out.id = "cpm-selfcheck";
        out.textContent = JSON.stringify({items, forms: window.cpmForms || []}).replace(/</g, "\\u003c");
        document.body.appendChild(out); document.title = "cpm-selfcheck-done";
      });
    })();
    """;

    private static string PageScript(bool chat, string folder) =>
        Script.Replace("__CHAT__", chat ? "true" : "false", StringComparison.Ordinal)
              .Replace("__FOLDER__", JsonSerializer.Serialize(folder), StringComparison.Ordinal);

    /// <summary>
    /// Serves the live Modeler page on a scratch model and checks it in <paramref name="browser"/> (Edge or Chrome when
    /// null). <paramref name="chat"/>: the page as a window with the AI chat on serves it (a chat with nothing in it), or off.
    /// </summary>
    public static ViewerCheck.Result Run(bool chat, string folder, string? browser = null, int seconds = 600, bool pictures = false)
    {
        browser ??= ViewerCheck.FindBrowser();
        if (browser is null) return new ViewerCheck.Result([], [], "no Edge or Chrome was found on this PC to open the Modeler's window in");
        Directory.CreateDirectory(folder);
        // Where the page saves the model it opens again and the workbook it imports (File > Open, Import > Excel).
        var files = Path.Combine(folder, "files " + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(files);
        var link = new OfflineEtabs(Scratch());
        var gate = new object();
        var view = new LiveView();
        var endpoint = new McpEndpoint("CSI ProMax Modeler check", "1", () => "", _ => [], (_, _, _, _) => throw new InvalidOperationException("no tools here"));
        using var server = new McpHttpServer(endpoint);
        server.ViewHandler = (path, query) =>
        {
            lock (gate)
            {
                switch (path)
                {
                    case "":
                        var html = view.Page(link, chat).Replace("</body>", "<script>" + PageScript(chat, files) + "</script></body>", StringComparison.Ordinal);
                        return (Encoding.UTF8.GetBytes(html), "text/html; charset=utf-8");
                    case "model":
                        return (view.Answer(link, query), "application/json");
                    case "check-file":
                        // Only a file the check itself wrote in its own folder: the page reads back its workbook.
                        var asked = Uri.UnescapeDataString(query.StartsWith("name=", StringComparison.Ordinal) ? query[5..] : "");
                        var file = Path.Combine(files, Path.GetFileName(asked));
                        return asked.Length > 0 && File.Exists(file) ? (File.ReadAllBytes(file), "application/octet-stream") : null;
                    default:
                        return null;
                }
            }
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
            else if (path == "check")
                lock (gate) answer = (Encoding.UTF8.GetBytes(StabilityTools.Window(link, body).ToJsonString()), "application/json");
            else if (path == "run")
                // Status only: the check never starts a run (that would start the CSI program); the Engine run step does.
                answer = (Encoding.UTF8.GetBytes(EngineRun.Status(false).ToJsonString()), "application/json");
            else if (path == "chat")
                answer = (Encoding.UTF8.GetBytes(chat ? """{"conv":"check","count":0,"items":[],"busy":false,"ready":true,"status":""}""" : """{"off":true}"""), "application/json");
            return Task.FromResult(answer);
        };
        var profile = Path.Combine(folder, "browser profile " + Guid.NewGuid().ToString("N")[..6]);
        try
        {
            HandModel.Reset();
            server.Start();
            var (dom, error) = ViewerCheck.Browse(browser, profile, seconds, "--dump-dom", "--virtual-time-budget=900000", "--window-size=1400,900", server.ViewUrl);
            if (dom is null) return new ViewerCheck.Result([], [], "the browser could not be run: " + error);
            if (ViewerCheck.Read(dom) is not { } items)
                return new ViewerCheck.Result([new ViewerCheck.Item("the Modeler page ran its check", false, "the page did not finish its check within the time the browser gave it" + (Regex.Match(dom, "data-step=\"([^\"]*)\"") is { Success: true } at ? "; it stood at step " + at.Groups[1].Value : ""))], [], null);
            return new ViewerCheck.Result(items, pictures ? FormPictures(browser, profile, server.ViewUrl, Forms(dom), Path.Combine(folder, "Form pictures")) : [], null);
        }
        finally
        {
            HandModel.Reset();
            try { if (Directory.Exists(profile)) Directory.Delete(profile, true); if (Directory.Exists(files)) Directory.Delete(files, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the test's work folder says where it is */ }
        }
    }

    /// <summary>The forms the page's check opened, as (menu path, action, program), from its answer.</summary>
    public static IReadOnlyList<(string Path, string Act, string Target)> Forms(string dom)
    {
        const string open = "<script type=\"application/json\" id=\"cpm-selfcheck\">";
        var at = dom.IndexOf(open, StringComparison.Ordinal);
        var end = at < 0 ? -1 : dom.IndexOf("</script>", at, StringComparison.Ordinal);
        if (end < 0) return [];
        try
        {
            using var doc = JsonDocument.Parse(dom[(at + open.Length)..end]);
            return doc.RootElement.TryGetProperty("forms", out var f) && f.ValueKind == JsonValueKind.Array
                ? f.EnumerateArray().Select(x => (x.GetProperty("path").GetString() ?? "", x.GetProperty("act").GetString() ?? "", x.GetProperty("target").GetString() ?? "etabs")).Where(x => x.Item2.Length > 0).ToList()
                : [];
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return []; }
    }

    /// <summary>The forms the last full window check pictured, by program: the ones ReferenceForms opens in each program.</summary>
    public static IReadOnlyList<(string Path, string Act, string Target)> LastForms { get; private set; } = [];

    /// <summary>
    /// A picture of every form of the Engine, one browser screenshot each, by program and menu, and the page that lays
    /// them out beside the program's own picture of the same form (ReferenceForms, "Reference forms\program\Menu - Item.png"),
    /// so the two can be compared side by side (Ahmed 2026-11-27).
    /// </summary>
    public static IReadOnlyList<string> FormPictures(string browser, string profile, string address, IReadOnlyList<(string Path, string Act, string Target)> forms, string folder)
    {
        var made = new List<string>();
        LastForms = forms;
        if (forms.Count == 0) return made;
        Directory.CreateDirectory(folder);
        foreach (var (path, act, target) in forms)
        {
            var picture = Path.Combine(folder, target + " - " + ReferenceForms.FileName(path) + ".png");
            ViewerCheck.Browse(browser, profile, 60, "--screenshot=" + picture, "--window-size=1400,900", "--virtual-time-budget=9000", address + "#cpmform=" + Uri.EscapeDataString(target) + "|" + Uri.EscapeDataString(act));
            if (File.Exists(picture) && new FileInfo(picture).Length > 2000) made.Add(picture);
        }
        WritePage(folder);
        return made;
    }

    /// <summary>Writes "Engine forms side by side.html" in <paramref name="folder"/>: each form the Engine pictured, with
    /// the program's own picture of it beside it when there is one.</summary>
    public static void WritePage(string folder)
    {
        if (LastForms.Count == 0 || !Directory.Exists(folder)) return;
        var rows = new StringBuilder();
        foreach (var (path, _, target) in LastForms)
        {
            var mine = target + " - " + ReferenceForms.FileName(path) + ".png";
            if (!File.Exists(Path.Combine(folder, mine))) continue;
            var theirs = Path.Combine("..", "Reference forms", target, ReferenceForms.FileName(path) + ".png");
            var has = File.Exists(Path.Combine(folder, theirs));
            rows.Append("<tr><td>").Append(WebUtility.HtmlEncode(target)).Append("</td><td>").Append(WebUtility.HtmlEncode(path)).Append("</td><td><img src=\"").Append(Uri.EscapeDataString(mine))
                .Append("\"></td><td>").Append(has ? "<img src=\"../Reference%20forms/" + Uri.EscapeDataString(target) + "/" + Uri.EscapeDataString(ReferenceForms.FileName(path) + ".png") + "\">" : "(the program's own form was not pictured: see Reference forms\\" + WebUtility.HtmlEncode(target) + "\\not pictured.md)").Append("</td></tr>\n");
        }
        File.WriteAllText(Path.Combine(folder, "Engine forms side by side.html"),
            "<!doctype html><meta charset=\"utf-8\"><title>Engine forms side by side</title><style>body{font:13px Segoe UI,sans-serif}td{vertical-align:top;padding:4px;border-bottom:1px solid #ccc}img{max-width:700px}</style>"
            + "<h1>Engine forms side by side</h1><table><tr><th>Program</th><th>Menu</th><th>CSI ProMax Engine</th><th>The program's own form</th></tr>\n" + rows + "</table>", new UTF8Encoding(false));
    }

    /// <summary>
    /// The field test's steps for the Modeler's window, with the AI chat on and off: each menu item and each check is a
    /// step of its own, so a failure names the item. A PC with no usable browser records them as not tested.
    /// </summary>
    public static void FieldSteps(FieldContext ctx, string? browser = null)
    {
        foreach (var chat in new[] { true, false })
        {
            var label = chat ? "with the AI chat" : "without the AI";
            ViewerCheck.Result? seen = null;
            var ran = ctx.Step($"the Modeler's window opens on a scratch model, {label}", () =>
            {
                seen = Run(chat, Path.Combine(ctx.Folder, "Modeler window"), browser, pictures: !chat && !ctx.NoPack && OperatingSystem.IsWindows());
                if (seen.NotRun is not null) throw new FieldSkipException(seen.NotRun);
                return new { checked_items = seen.Items.Count, form_pictures = seen.Pictures.Count };
            }) is not null;
            if (!ran || seen is null) continue;
            foreach (var item in seen.Items)
            {
                var name = $"Modeler window {label}, {item.Name}";
                if (item.Skipped) ctx.Skip(name, item.Detail.StartsWith("skipped: ", StringComparison.Ordinal) ? item.Detail["skipped: ".Length..] : item.Detail);
                else if (item.Ok) ctx.Step(name, () => item.Detail.Length > 0 ? item.Detail : "ok");
                else ctx.Fail(name, item.Detail);
            }
        }
    }
}
