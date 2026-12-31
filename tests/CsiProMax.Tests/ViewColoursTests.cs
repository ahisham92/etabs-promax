using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>View by Colors of: the model's own colours reach the page (2026-12-31).</summary>
static class ViewColoursTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("view colours: real files", () =>
        {
            if (Environment.GetEnvironmentVariable("CPM_COLOUR_FILES") is not { Length: > 0 } list) return;
            foreach (var file in list.Split(';'))
            {
                var m = ProgramModelOpen.ReadItself(file)!.Model;
                Console.WriteLine(file + "\n  " + string.Join("; ", ViewColours.Names(m).Take(40).Select(x => x.Key.Kind + ":" + x.Key.Name + "=" + x.Value)));
                foreach (var d in ViewColours.Devices(m)) Console.WriteLine("  " + string.Join(",", d.Select(x => x.Key + "=" + x.Value)));
                Console.WriteLine("  design " + string.Join(";", ViewColours.DesignTypes(m).Sections.Take(12)));
            }
        });

        yield return ("view colours: the file's own colours of sections, materials and printers go to the views (SAFE's blank file)", () =>
        {
            var m = CsiProMax.ProgramFiles.BlankFiles.NewModel("safe", "Colours") ?? throw new Exception("no blank SAFE file");
            var names = ViewColours.Names(m);
            Check(names.Keys.Any(k => k.Kind == ViewColours.Materials) && names.Values.All(v => v.Length > 0), "materials' colours: " + string.Join(";", names.Take(5)));
            var devices = ViewColours.Devices(m);
            Check(string.Join(",", devices.Select(d => d["DeviceType"])) == "Screen,Printer,Color Printer" && devices[1]["ColorColumns"] == "Black" && devices[2]["ColorWalls"] == "Blue", "the three devices: " + string.Join(";", devices.Select(d => d["ColorColumns"])));
            (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))["Options - Colors - Display"] = [new() { ["DeviceType"] = "Printer", ["ColorColumns"] = "Red" }];
            Check(ViewColours.Devices(m) is [_, { } p, _] && p["ColorColumns"] == "Red" && p["ColorBeams"] == "Black", "a colour changed in the form wins over the file's");
            Check(!ModelFile.ToJson(m).Contains("ColoursOfFile", StringComparison.OrdinalIgnoreCase), "the file's colours are not part of the model a save compares");
        });

        yield return ("view colours: a frame's design type is its material's, or the procedure chosen for it", () =>
        {
            var m = Templates.ConcreteFrame("Colours", [6, 5], [4], 2, 3);
            var section = m.LineAssigns[0].Section!;
            Check(ViewColours.DesignTypes(m).Sections[section] == "Concrete", "a concrete section");
            DesignChoices.Set(m, "procedure", m.LineAssigns[0].Label + "@" + m.LineAssigns[0].Story, "No Design");
            Check(ViewColours.DesignTypes(m).Frames.Values.Single() == "No Design", "the chosen procedure");
        });

        yield return ("view colours: the page draws the printers' colours, and takes a definition's own before the Engine's list", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            string Taken(string from, string to) { var i = html.IndexOf(from, StringComparison.Ordinal); return html[i..html.IndexOf(to, i, StringComparison.Ordinal)]; }
            var js = "let mode = 'printer', program = 'etabs', ownColours = {devices: [{DeviceType: 'Color Printer', ColorBeams: 'Red'}]}; const $ = () => ({value: mode}), rgb = x => x;\n" +
                Taken("const hmColorHex", "\n") + Taken("const sapColorWord", "\n") + "\n" + Taken("const sapColorHex", "\n") + "\n" + Taken("const sapInk = ", "\n") + "\n" + Taken("const printerDef", "function theme()") +
                "const a = deviceInk(); mode = 'bw'; const b = deviceInk(); program = 'sap2000'; const c = deviceInk(); mode = 'kind'; console.log([a.beam, a.column, b.column, b.wall, c.beam, c.floor, deviceInk()].join());";
            if (SpectrumFormCurveTests.Node(js) is not { } said) return; // a PC without node; GitHub's runners have it
            Check(said.Trim() == "#ff0000,#0000ff,#000000,#c0c0c0,#000000,#c0c0c0,", "the inks: " + said);
            Check(html.Contains("c = own(o.type, o.section) || palette") && html.Contains("c = own(\"mat\", m) || palette"), "the views lost the definitions' own colours");
        });

        yield return ("views: Building View Limits has a square to drag at the middle of each side, a named view comes back as it was, and Measure draws what it measures", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            string Taken(string from, string to) { var i = html.IndexOf(from, StringComparison.Ordinal); return html[i..html.IndexOf(to, i, StringComparison.Ordinal)]; }
            // The form of a 42 by 15 m plan (Set Building View Limits.jpg): the squares stand 91.5 and 32 of the picture's 164 apart.
            var js = "const lo = [0, 0], hi = [42, 15], etvM = x => x, num = String, L = x => x, vals = {'#blX0': {value: 0}, '#blX1': {value: 42}, '#blY0': {value: 0}, '#blY1': {value: 15}}, canvas = {style: {}, getBoundingClientRect: () => ({left: 0, top: 0, width: 160, height: 160}), setPointerCapture() {}}, d = {}, q = (x, id) => id === '#blC' ? canvas : vals[id], paint = () => {};\n" +
                Taken("  const blC = q(d", "  function paint() {") + "const h = blHandles(), out = [Math.round(h[1][0] - h[0][0]), Math.round(h[2][1] - h[3][1])];\n" +
                "blC.onpointerdown({clientX: h[1][0], clientY: h[1][1], preventDefault() {}}); blC.onpointermove({clientX: h[0][0] + 44.5, clientY: 0}); blC.onpointerup(); out.push(vals['#blX1'].value, vals['#blX0'].value); console.log(out.join());";
            if (SpectrumFormCurveTests.Node(js) is { } said) Check(said.Trim() == "89,32,21,0", "the squares and the side dragged: " + said);
            var views = "const store = {}, localStorage = {getItem: k => store[k] ?? null, setItem: (k, v) => store[k] = v}; let P = null, active = 0; const hm = {state: {file: 'a'}}, colour = {value: 'section'}, $ = () => colour, opt = {names: true}, etv = {limits: null, zPlanes: {}}, stories = [{name: 'L1'}], topStory = () => 'L1', frames = [{id: 1, type: 'f', name: 'B1'}, {id: 2, type: 'f', name: 'B2'}], areas = [], objOf = id => frames.find(f => f.id === id), hidden = {kind: new Set(['wall']), section: new Set(), objs: new Set([2])}, syncTools = () => {}, draw = () => {}, hmSay = () => {}; let hiddenVersion = 0, geometryDirty, colourDirty; const panes = [{mode: '3d', story: 'L1', cam: {hh: 5}}];\n" +
                Taken("const nvKey", "function nvForm()") + "nvSave([nvTake('A')]); panes[0].mode = 'plan'; panes[0].cam.hh = 9; opt.names = false; colour.value = 'kind'; hidden.kind.clear(); hidden.objs.clear(); frames[1].id = 7; nvShow(nvList()[0]); console.log([panes[0].mode, panes[0].cam.hh, opt.names, colour.value, [...hidden.kind], [...hidden.objs]].join());";
            if (SpectrumFormCurveTests.Node(views) is { } back) Check(back.Trim() == "3d,5,true,section,wall,7", "the view kept: " + back);
            foreach (var part in new[] { "etnStash(\"View\", [[\"Named Views...\", \"m:etv:named\"]]", "\"Model\", \"View\", \"File\"", "etvMeasureDraw(p, g, to, T, w)" }) Check(html.Contains(part), "viewer.html lost " + part);
        });

        yield return ("views: N takes the next snap near the pointer, parallels and intelligent snaps give their guides, and Drawing Scale reads its scales", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            string Taken(string from, string to) { var i = html.IndexOf(from, StringComparison.Ordinal); return html[i..html.IndexOf(to, i, StringComparison.Ordinal)]; }
            // A plan 10 points to a unit: grid A at 0 and B at 10, grid 1 at 0, and a sloped beam B7 of 1 in 2 from (4, 4) to (8, 6).
            var js = "const document = {addEventListener() {}}, window = {}, snapOpt = {joints: true, grid: true, snapTol: 12}, tol = () => 1e-6, elevationOf = () => 0, frames = [{id: 1, name: 'B7@L1', a: [4, 4, 0], b: [8, 6, 0]}], areas = [], visOf = () => [0, 1], points = [], edx = {umesh: []}, etoMisc = () => false, perM = () => 1;\n" +
                "const grids = {X: [{at: 0, label: 'A'}, {at: 10, label: 'B'}], Y: [{at: 0, label: '1'}]}, hm = {chain: []}, len2 = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1]), p = {story: 'L1', M: {to: q => [q[0] * 10, q[1] * 10, 0, 1], back: (x, y) => [x / 10, y / 10, 0]}}, gridPointName = (a, b, s) => a.label + b.label, snapBoth = h => h;\n" +
                "const segDist = (x, y, a, b) => { const l = len2(a, b) ** 2, t = Math.max(0, Math.min(1, ((x - a[0]) * (b[0] - a[0]) + (y - a[1]) * (b[1] - a[1])) / l)); return len2([x, y], [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t]); };\n" +
                Taken("function snapSegs(p, z)", "function snapAt(p, x, y)") + Taken("function snapAt(p, x, y)", "// The form as ETABS 23.2 has it (picture Draw/Snap Options)") +
                "const out = [snapAt(p, 2, 3).what]; Object.assign(snapOpt, {lines: true}); snapPassed = [snapAt(p, 2, 3)]; snapPassedAt = {p, x: 2, y: 3}; out.push(snapAt(p, 2, 3).what); snapPassed.push(snapAt(p, 2, 3)); out.push(snapAt(p, 2, 3).what); snapPassed.push(snapAt(p, 2, 3)); out.push(snapAt(p, 2, 3).what, snapPassed.length);\n" +
                "Object.assign(snapOpt, {lines: false, par: true}); hm.chain = [[1, 1]]; const a = snapAt(p, 51, 31); out.push(a.what, a.q.join(' '), a.guides.length); Object.assign(snapOpt, {par: false, smart: true}); const b = snapAt(p, 98, 70); out.push(b.what, b.q.join(' '));\n" +
                "out.push(Math.round(1 / snapScaleOf('1/16\" = 1 ft')), Math.round(1 / snapScaleOf('1:100')), snapScaleOf('x')); console.log(out.join('|'));";
            if (SpectrumFormCurveTests.Node(js) is not { } said) return; // a PC without node; GitHub's runners have it
            Check(said.Trim() == "A1|Grid Line A L1|Grid Line 1 L1|A1|0|parallel to B7|5.12 3.06|2|in line with B1 along Y|10 7|192|100|NaN", "the snaps: " + said);
            foreach (var part in new[] { "crossDraw(p, g, w, h); snapGuideDraw(p, g, M);", "if (snapNext()) { e.preventDefault();" }) Check(html.Contains(part), "viewer.html lost " + part);
        });
    }
}
