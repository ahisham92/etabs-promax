using CsiProMax.E2k;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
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
                Console.WriteLine("  WORDS " + string.Join(" ", m.LineAssigns.SelectMany(x => x.Extra).Select(x => "f:" + x[0] + "=" + x.ElementAtOrDefault(1)).Concat(m.AreaAssigns.SelectMany(x => x.Extra).Select(x => "a:" + x[0] + "=" + x.ElementAtOrDefault(1))).Concat(m.PointAssigns.SelectMany(x => x.Extra).Select(x => "j:" + x[0] + "=" + x.ElementAtOrDefault(1))).GroupBy(x => x[..x.IndexOf('=')]).Select(g => g.First())));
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
            // A steel beam pinned at both ends along a filled deck is a composite one for ETABS, one with fixed ends across it is not (views-last 4, 2027-01-01).
            var floor = E2kReader.Read("""
                $ STORIES - IN SEQUENCE FROM TOP
                  STORY "S1"  HEIGHT 3
                  STORY "Base"  ELEV 0
                $ MATERIAL PROPERTIES
                  MATERIAL  "A992"    TYPE "Steel"
                $ FRAME SECTIONS
                  FRAMESECTION  "ST"  MATERIAL "A992"  SHAPE "Steel I/Wide Flange"  D 0.4 B 0.2 TF 0.015 TW 0.01
                $ DECK PROPERTIES
                  SHELLPROP  "DK"  PROPTYPE  "Deck"  DECKTYPE "Filled"  DECKSLABDEPTH 0.09
                $ POINT COORDINATES
                  POINT "1"  0 0
                  POINT "2"  7 0
                  POINT "3"  7 6
                  POINT "4"  0 6
                  POINT "5"  3.5 0
                  POINT "6"  3.5 6
                $ LINE CONNECTIVITIES
                  LINE  "B1"  BEAM  "4"  "3"  0
                  LINE  "B2"  BEAM  "5"  "6"  0
                  LINE  "B3"  BEAM  "1"  "2"  0
                $ AREA CONNECTIVITIES
                  AREA "F1"  FLOOR  4  "1"  "2"  "3"  "4"  0  0  0  0
                $ LINE ASSIGNS
                  LINEASSIGN  "B1"  "S1"  SECTION "ST"  RELEASE "PINNED"
                  LINEASSIGN  "B2"  "S1"  SECTION "ST"
                  LINEASSIGN  "B3"  "S1"  SECTION "ST"  RELEASE "M3I"
                $ AREA ASSIGNS
                  AREAASSIGN  "F1"  "S1"  SECTION "DK"
                """);
            Check(string.Join(";", ViewColours.DesignTypes(floor).Frames) == "[B1@S1, Composite Beam Design]", "composite: " + string.Join(";", ViewColours.DesignTypes(floor).Frames));
        });

        yield return ("view colours: the page draws the printers' colours, and takes a definition's own before the Engine's list", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            string Taken(string from, string to) { var i = html.IndexOf(from, StringComparison.Ordinal); return html[i..html.IndexOf(to, i, StringComparison.Ordinal)]; }
            var js = "let mode = 'printer', program = 'etabs', ownColours = {devices: [{DeviceType: 'Color Printer', ColorBeams: 'Red'}]}; const $ = () => ({value: mode}), rgb = x => x;\n" +
                Taken("const etoColorWord", "\n") + "\n" + Taken("const hmColorHex", "\n") + Taken("const sapColorWord", "\n") + "\n" + Taken("const sapColorHex", "\n") + "\n" + Taken("const sapInk = ", "\n") + "\n" + Taken("const printerDef", "function theme()") +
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
            var views = "const store = {}, localStorage = {getItem: k => store[k] ?? null, setItem: (k, v) => store[k] = v}; let P = null, active = 0; const hm = {state: {file: 'a'}}, colour = {value: 'section'}, $ = () => colour, opt = {names: true}, etv = {limits: null, zPlanes: {}}, stories = [{name: 'L1'}], topStory = () => 'L1', frames = [{id: 1, type: 'f', name: 'B1'}, {id: 2, type: 'f', name: 'B2'}], areas = [], objOf = id => frames.find(f => f.id === id), hidden = {kind: new Set(['wall']), section: new Set(), objs: new Set([2])}, syncTools = () => {}, draw = () => {}, hmSay = () => {}; const activeView = () => {}, saveView = () => {}; let hiddenVersion = 0, geometryDirty, colourDirty; const panes = [{mode: '3d', story: 'L1', cam: {hh: 5}}];\n" +
                Taken("const nvKey", "function nvForm()") + "nvSave([nvTake('A')]); panes[0].mode = 'plan'; panes[0].cam.hh = 9; opt.names = false; colour.value = 'kind'; hidden.kind.clear(); hidden.objs.clear(); frames[1].id = 7; nvShow(nvList()[0]); console.log([panes[0].mode, panes[0].cam.hh, opt.names, colour.value, [...hidden.kind], [...hidden.objs]].join());";
            if (SpectrumFormCurveTests.Node(views) is { } back) Check(back.Trim() == "3d,5,true,section,wall,7", "the view kept: " + back);
            foreach (var part in new[] { "etnStash(\"View\", [[\"Named Views...\", \"m:etv:named\"]", "\"Model\", \"View\", \"File\"", "etvMeasureDraw(p, g, to, T, w)", "`Length is ${of(L(len(dv)))}${un()}`", "`Angle is ${+deg.toFixed(3)}`", " and Perimeter is ${of(L(per))}${un()}`" }) Check(html.Contains(part), "viewer.html lost " + part);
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

        yield return ("views: Set Display Options writes the assignments that stand in the tables, and draws tendons' values, ribs, footings and soil", () =>
        {
            var m = Templates.ConcreteFrame("Words", [6, 5], [4], 2, 3);
            var beam = m.LineAssigns[0]; var floor = m.AreaAssigns[0]; var joint = m.PointAssigns[0];
            (beam.Tables ??= new(StringComparer.OrdinalIgnoreCase))["Frame Assignments - Additional Mass"] = [new() { ["AddedMass"] = "0.5" }];
            beam.Tables["Frame Assignments - Tension and Compression Limits"] = [new() { ["IncludeTens"] = "Yes", ["TensLimit"] = "0", ["IncludeComp"] = "No", ["CompLimit"] = "0" }];
            (floor.Tables ??= new(StringComparer.OrdinalIgnoreCase))["Area Assignments - Edge Releases"] = [new() { ["EdgeNumber"] = "1", ["RBending"] = "Yes" }, new() { ["EdgeNumber"] = "2", ["RInShear"] = "Yes" }];
            m.AreaLoads.Add(new() { Object = floor.Label, Story = floor.Story, Tokens = ["TYPE", "\"UNIFLOADSET\"", "\"Office\""] });
            var assign = Drawing.Assignments(m);
            Check((string?)assign["f"]![beam.Label + "@" + beam.Story]!["w"]!["fMass"] == "0.5" && (string?)assign["f"]![beam.Label + "@" + beam.Story]!["w"]!["fTC"] == "Yes", "a frame's mass and limits: " + assign["f"]![beam.Label + "@" + beam.Story]);
            var w = assign["a"]![floor.Label + "@" + floor.Story]!["w"]!;
            Check((string?)w["aRel"] == "Edge Number 1, Release Bending Yes; Edge Number 2, Release In Plane Shear Yes" && (string?)w["aLoadSet"] == "Office", "a floor's releases and load set: " + w);
            m.ShellSections[0].Lines = [["SLABRIBSPACING", "0.9", "SLABRIBPARALLELTOAXIS", "2"]];
            Check(ViewWords.Ribs(m)[m.ShellSections[0].Name] == (0, 0.9), "a ribbed slab's ribs along its axis 2");
            (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))["Spring Property Definitions - Point Springs"] = [new() { ["Name"] = "S1", ["Stiffness Option"] = "Soil Profile", ["Soil Profile"] = "P1", ["Isolated Column Footing"] = "F1" }];
            m.DefinitionTables["Spring Property Definitions - Isolated Column Footings"] = [new() { ["Name"] = "F1", ["Length"] = "2", ["Width"] = "1.5", ["Thickness"] = "0.5" }];
            m.DefinitionTables["Spring Property Definitions - Soil Profiles"] = [new() { ["Name"] = "P1", ["Elevation of Top of Layer"] = "-3", ["Layer Color"] = "Red" }, new() { ["Name"] = "P1", ["Elevation of Top of Layer"] = "0", ["Layer Color"] = "Yellow" }];
            var soil = ViewWords.Soil(m)["S1"];
            Check(soil.Layers is [(0, "Yellow"), (-3, "Red")] && soil.Footing is [2, 1.5, 0.5], "a joint's soil and footing");
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            string Taken(string from, string to) { var i = html.IndexOf(from, StringComparison.Ordinal); return html[i..html.IndexOf(to, i, StringComparison.Ordinal)]; }
            // An L-shaped slab, 10 by 10 with a 5 by 5 corner missing, ribs along X at 2.5: whole below, half as long above.
            var js = "const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2], sub = (a, b) => a.map((v, i) => v - b[i]), add = (a, b) => a.map((v, i) => v + b[i]), mul = (a, t) => a.map(v => v * t), shellAxes = () => [[1, 0, 0], [0, 1, 0]];\n" + Taken("function ribLines(", "function ribDraw(") +
                "const l = ribLines({pts: [[0, 0, 3], [10, 0, 3], [10, 5, 3], [5, 5, 3], [5, 10, 3], [0, 10, 3]]}, [2.5, 0], 0); console.log(l.map(([a, b]) => [a[1], b[0] - a[0], a[2]].join(' ')).join('|'));";
            if (SpectrumFormCurveTests.Node(js) is { } said) Check(said.Trim() == "2.5 10 3|5 5 3|7.5 5 3|10 5 3" || said.Trim() == "0 10 3|2.5 10 3|5 5 3|7.5 5 3", "the ribs: " + said);
            foreach (var part in new[] { "opt.tStrands && w.strands", "ribDraw(p, g, to, T); soilDraw(p, g, to, T);", "if (held && !held.has(key(...at))) continue;", "program !== \"safe\" || opt.dsWidth" }) Check(html.Contains(part), "viewer.html lost " + part);
        });

        yield return ("views: elongation, stations and connections come from the program's results, and the print's lines from the preferences", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            string Taken(string from, string to) { var i = html.IndexOf(from, StringComparison.Ordinal); return html[i..html.IndexOf(to, i, StringComparison.Ordinal)]; }
            var js = "const program = 'safe', num = String, isNum = x => x !== '' && isFinite(x), slabLevel = () => 7, opt = {}, look = {minLine: 1, printLine: 4};\n" + Taken("const norm = s =>", "\n") + "\n" + Taken("function col(fields", "\n") + "\n" +
                "const P = {tables: {a: {name: 'Tendon - Total Elongation', fields: ['Name', 'Jacking Location', 'Force - End J', 'Elongation - End J'], units: ['', '', 'kN', 'mm'], rows: [['T1', 'J End', 100, 42.5]]}, b: {name: 'Strip Forces', fields: ['Strip', 'Station', 'GlobalX', 'GlobalY'], rows: [['CSA1', 0, 0, 1], ['CSA1', 2, 2, 1], ['CSA1', 2, 2, 1]]}}};\n" +
                "const frames = [{id: 1, name: 'B1'}, {id: 2, name: 'B2'}, {id: 3, name: 'B3'}, {id: 4, name: 'C1', section: 'W', a: [0, 0, 3], b: [0, 0, 0]}], shapeOf = () => ({pts: [[-6, -155], [6, 155]]}), assign = {f: {B2: {w: {fConn: 'Type SidePlate, Connection Location I-End'}}}}, design = [{key: 'connection', items: new Map([['x', {objs: [1]}], ['y', {objs: [3], rows: [{fields: ['End', 'D/C Ratio'], raw: ['J', 0.53]}]}], ['z', {objs: [4], rows: [{fields: ['End', 'Between', 'D/C Ratio', 'Plate Width', 'Plate Depth', 'Plate Thickness', 'Column Width', 'Bolts'], raw: ['', 'Column-Footing', 0.408, 20, 18, 2, 10, '7 6 -18 1; -7 6 -18 1']}]}]])}];\n" +
                Taken("const rowsOfResult =", "function connDraw(") + Taken("let printing = null;", "function printed(") +
                "console.log([tendonElong('T1'), tendonElong('T9'), JSON.stringify(stripStations('CSA1')), stripStations('no').length, JSON.stringify(connEnds().map(e => [e[0].name, e[1], e[2]])), basePlates().map(b => [b.f.name, b.w, b.d, b.t, b.bolts[1]].join(' ')).join(), printerMin(1).toFixed(2), printerMin(0.5).toFixed(2), screenMin()].join(';'));";
            if (SpectrumFormCurveTests.Node(js) is { } said) Check(said.Trim() == "Elongation J 42.5 mm;;[[0,1,7],[2,1,7]];0;[[\"B1\",true,true],[\"B3\",false,0.53],[\"C1\",false,0.408],[\"B2\",true,false]];C1 620 558 62 -217,186,-558,31;0.64;1.28;1", "shown from results: " + said);
            foreach (var part in new[] { "opt.tElong && tendonElong(t.name)", "look.fillShade && program !== \"etabs\" ? {n, c: cen", "MinPLineThick: gfx.PLineThick", "printed(onPage, () => etfRShot(p, 3))", "\"beforeprint\"" }) Check(html.Contains(part), "viewer.html lost " + part);
        });

        yield return ("views: a toolbar let go near an edge docks there, elsewhere it floats, and the Properties panel's rows change what is selected", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            string Taken(string from, string to) { var i = html.IndexOf(from, StringComparison.Ordinal); return html[i..html.IndexOf(to, i, StringComparison.Ordinal)]; }
            var js = "const box = (l, t, r, b) => ({getBoundingClientRect: () => ({left: l, top: t, right: r, bottom: b, width: r - l, height: b - t})}), els = {iconsMore: box(0, 0, 0, 0), strip: box(0, 60, 28, 800), barsR: box(0, 0, 0, 0), barsB: box(0, 0, 0, 0), icons: box(0, 30, 1300, 60)}, $ = id => els[id], document = {querySelector: () => box(0, 60, 1300, 800)}, store = {}, localStorage = {getItem: k => store[k] ?? null, setItem: (k, v) => store[k] = v};\n" +
                "let program = 'etabs'; const window = {cpmLive: true}, assign = {f: {B1: {rel_i: 'M2 M3', rel_j: 'M2 M3', ang: 30, span: 'S1'}}, a: {}}, supportOf = new Map([['1@Base', {kind: 'fixed'}]]), hm = {defs: {frame_sections: [{name: 'C1'}, {name: 'C2'}], shell_sections: [{name: 'W', kind: 'wall'}, {name: 'S', kind: 'slab'}]}}, hmJoints = () => ['1@Base'];\n" +
                Taken("const barDocks =", "function barsPlace(") + Taken("function barState(", "// The buttons just drawn") + Taken("const barRoom =", "function barDrag(") + Taken("const pickRestraints =", "function pickEdit(") +
                "pickLists.sd = {piers: [{name: 'P1'}], spandrels: [{name: 'S1'}], diaphragms: [{name: 'D1'}]}; const out = [barSideAt(10, 400), barSideAt(1290, 400), barSideAt(600, 795), barSideAt(600, 40), barSideAt(600, 400)];\n" +
                "barState(m => m.Draw = {at: 'right'}); program = 'safe'; out.push(JSON.stringify(barState())); program = 'etabs'; out.push(barState().Draw.at);\n" +
                "const b1 = {type: 'f', name: 'B1', section: 'C1'}, b2 = {type: 'f', name: 'B2', section: 'C1'}, r = pickRows([b1], []), two = pickRows([b1, b2], []);\n" +
                "out.push(r.map(x => x.label + '=' + x.now).join(','), JSON.stringify(two[0].run('C2')), two[1].now, JSON.stringify(r[1].run('Continuous')), JSON.stringify(pickRows([], ['1@Base'])[0].run('Pinned')), pickRows([{type: 'a', name: 'F1', kind: 'floor', section: 'S'}], [])[0].values.join(' '), pickRows([b1, {type: 'a', name: 'F1'}], []).length);\n" +
                "console.log(out.join(';'));";
            if (SpectrumFormCurveTests.Node(js) is { } said) Check(said.Trim() == "left;right;bottom;top;;{};right;Section=C1,Moment Releases=Pinned,Angle, deg=30,Pier=None,Spandrel=S1;[\"set_section\",{\"frames\":[\"B1\",\"B2\"],\"section\":\"C2\"}];;[\"assign_frame_data\",{\"objects\":[\"B1\"],\"release_i\":[],\"release_j\":[]}];[\"assign_joint_data\",{\"objects\":[\"1@Base\"],\"restraint\":[\"UX\",\"UY\",\"UZ\"]}];None S;0", "toolbars and properties: " + said);
            foreach (var part in new[] { "From Cobalt, by Joey (cubicrootofi), Ui/ToolbarFloater.cs", "id=\"barsB\"", "id=\"barsR\"" }) Check(html.Contains(part), "viewer.html lost " + part);
        });

        // Checked on the page as well (2026-12-31): 269 changes of view, options, colours and selection in each of the three
        // programs, the picture kept or drawn in part against the whole drawing: not one pixel different.
        yield return ("views: a plan or elevation of a large model draws only what it shows, and a window whose picture is the same keeps it", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            string Taken(string from, string to) { var i = html.IndexOf(from, StringComparison.Ordinal); return html[i..html.IndexOf(to, i, StringComparison.Ordinal)]; }
            // Object 1 has vertices 0 to 5, 2 has 6 to 8, 3 has 9 to 14, and what belongs to no object (-1) 15 and 16.
            var js = Taken("function visibleOf(", "function drawBuf(") + Taken("const sceneNo =", "function sceneSig(") +
                "const own = [1, 0, 2, 6, 3, 9, -1, 15], a = {}, b = {}; console.log([visibleOf(own, 17, [0, 0, 1, 0]).join(' '), visibleOf(own, 17, [0, 1, 1, 0]), numberOf(a) === numberOf(a), numberOf(a) === numberOf(b), numberOf(null)].join(';'));";
            if (SpectrumFormCurveTests.Node(js) is { } said) Check(said.Trim() == "6 7 8 15 16;;true;false;null", "the vertices shown: " + said);
            // The members' lines are one row each, the object's number last. Checked on the page too (2027-01-01): a plan, an elevation and the
            // 3-D view of a tower drawn from rows and from corners, and after deletes and undos against the model read whole: not one pixel different.
            var rows = "const LROW = 10; " + Taken("function visibleRows(", "// The vertices of the objects a window shows") + "const row = id => [id, 0, 0, 0, 0, 0, 0, 0, 0, id], all = [1, 2, 3, 4].flatMap(row); console.log([[...visibleRows(all, 4, [0, 0, 1, 0, 0])].join(' '), visibleRows(all, 4, [0, 1, 1, 0, 0])].join(';'));";
            if (SpectrumFormCurveTests.Node(rows) is { } lines) Check(lines.Trim() == "2 0 0 0 0 0 0 0 0 2;", "the lines shown: " + lines);
            // The lists beside the picture wait for it, one after the other; what the status line says stays, and a later change begins them again.
            var late = "const line = {textContent: 'Ready'}, $ = () => line, did = [], requestAnimationFrame = f => setTimeout(f, 1); " + Taken("function afterPicture(", "// What follows the model (an open form") +
                "afterPicture([() => did.push('old')]); afterPicture([() => { did.push('a'); line.textContent = 'x'; }, () => { throw new Error('no'); }, () => did.push('b')]); did.push('shown'); console.error = () => {}; setTimeout(() => { console.log(did.join(), line.textContent); process.exit(0); }, 300);";
            if (SpectrumFormCurveTests.Node(late) is { } order) Check(order.Trim() == "shown,a,b Ready", "the lists: " + order);
            Check(html.Contains("sig === p.sig && keepScenes") && html.Contains("sceneWhole = true; draw();"), "a window's kept picture");
            Check(html.Contains(": sprungJoints())") && html.Contains("if (onObjects) for (const f of frames)"), "a tower's joints and members are looked through only when something asks for them");
        });

        yield return ("views: SAP2000 says an object by its label and a joint by its own name, and a question never stands in the way of an edit", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            string Taken(string from, string to) { var i = html.IndexOf(from, StringComparison.Ordinal); return html[i..html.IndexOf(to, i, StringComparison.Ordinal)]; }
            var js = "let program = 'sap2000'; const kindWord = () => 'Column', shownWords = {joints: [['J7', 1, 2, 3]]}, pointXyz = new Map([['12@Story1', [1, 2, 3]], ['13@Story1', [4, 2, 3]]]), document = {body: {classList: {add() {}, remove() {}}}}, etnLocked = () => false, hmMended = () => {}, hm = {busy: true}, posts = [], hmPost = async x => { posts.push(x.tool); return {ok: true, rev: 5}; };\n" +
                Taken("const key = (x, y, z)", "\n") + "\n" + Taken("const shortName =", "\n") + "\n" + Taken("function describe(o)", "// What the pointer shows of an object") + Taken("const onlyAsks =", "  const steps = (tool") +
                "return {ok: false, error: 'changed'}; }\nconst o = {name: 'C30@Story1', section: 'SC', story: 'Story1'}, said = [describe(o), jointSaid('12@Story1'), jointSaid('13@Story1')]; program = 'etabs'; said.push(describe(o), jointSaid('12@Story1'));\n" +
                "(async () => { said.push((await hmRun('definition_data', {}, true)).ok, (await hmRun('sap_foundation_properties', {delete: 'F1'})).ok, posts.join(), hm.state.rev); console.log(said.join(';')); })();";
            if (SpectrumFormCurveTests.Node(js) is { } said) Check(said.Trim() == "Column C30 \u00b7 SC;J7;13;Column C30@Story1 \u00b7 SC \u00b7 Story1;12@Story1;true;false;definition_data;5", "said: " + said);
            // Every tool asked that way only reads.
            foreach (Match x in Regex.Matches(Taken("const onlyAsks =", "\n"), "\"([a-z_]+)\"").Where(x => x.Groups[1].Value != "sap_foundation_properties"))
                Check(HandModel.Tools[x.Groups[1].Value].Ask == Ask.Never, x.Groups[1].Value + " only reads");
        });

        yield return ("views: SAP2000's extruded frames are flat plates until their thickness is asked for, and its grid stands at every Z with a post at every crossing", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            string Taken(string from, string to) { var i = html.IndexOf(from, StringComparison.Ordinal); return html[i..html.IndexOf(to, i, StringComparison.Ordinal)]; }
            var js = "let program = 'sap2000', sizes = {}, frames = []; const mul = (a, k) => a.map(x => x * k);\n" + Taken("const shapeCache =", "function memberAxes(") + "const beam = {kind: 'beam'}, sh = {d: 4}; console.log(['i', 'c', 't', 'l', 'rect', 'round'].map(kind => JSON.stringify(platesOf({kind, d: 4, b: 2}))).concat(beamDrop(beam, sh), (program = 'etabs', beamDrop(beam, sh))).join(';'));";
            if (SpectrumFormCurveTests.Node(js) is { } said) Check(said.Trim() == "[[[2,-1],[2,1]],[[-2,-1],[-2,1]],[[2,0],[-2,0]]];[[[2,-1],[2,1]],[[-2,-1],[-2,1]],[[2,-1],[-2,-1]]];[[[2,-1],[2,1]],[[2,0],[-2,0]]];[[[-2,-1],[-2,1]],[[2,-1],[-2,-1]]];null;null;0;2", "the plates: " + said);
            // Its pipe has twelve sides and it and the tube are hollow; two angles or channels stand on either side of their gap (a model of the six shapes, SAP2000 26.3, 2026-12-31).
            var shapes = "let program = 'sap2000', sizes = {P: ['Steel Pipe', 4, 0, 0, 0.5], T: ['Steel Tube', 4, 2, 0.2, 0.1], A: ['Steel Double Angle', 4, 6, 0.5, 0.5, 1], C: ['Steel Double Channel', 4, 6, 0.5, 0.5, 1], L: ['Steel Angle', 4, 2, 0.5, 0.25], R: ['Concrete Rectangular', 4, 2], O: ['Concrete Circle', 4, 4], W: ['Steel I/Wide Flange', 4, 2, 0.5, 0.25, 0.1], V: ['Steel I/Wide Flange', 4, 2, 0.5, 0.25]}, frames = []; const mul = (a, k) => a.map(x => x * k);\n"
                + Taken("const shapeCache =", "function memberAxes(") + """
                const area = t => Math.abs((t[1][0] - t[0][0]) * (t[2][1] - t[0][1]) - (t[1][1] - t[0][1]) * (t[2][0] - t[0][0])) / 2;
                const all = () => Object.keys(sizes).map(n => { const s = shapeOf(n), p = platesOf(s); return [n, s.kind, s.pts.length, s.next.filter((x, i) => x !== i + 1).length, s.tris.reduce((a, t) => a + area(t.map(k => s.pts[k])), 0).toFixed(3), s.long.length, p ? p.length : 0].join(' '); }).join(';');
                const sap = all(); console.log(sap); shapeCache.clear(); program = 'etabs'; console.log(all()); console.log(JSON.stringify(platesOf(shapeOf('A'))));
                """;
            if (SpectrumFormCurveTests.Node(shapes) is { } drawn) Check(drawn.Replace("\r", "").Trim() == "P pipe 24 2 5.250 0 12;T tube 8 2 1.520 8 4;A 2l 12 2 6.000 12 4;C 2c 16 2 8.000 16 6;L l 6 1 1.875 6 2;R rect 4 1 8.000 4 0;O round 12 1 12.000 0 0;W i 20 1 2.752 20 3;V i 12 1 2.750 12 3\n"
                + "P round 20 1 12.361 0 0;T rect 4 1 8.000 4 0;A 2l 12 2 6.000 12 4;C 2c 16 2 8.000 16 6;L l 6 1 1.875 4 2;R rect 4 1 8.000 4 0;O round 20 1 12.361 0 0;W i 12 1 2.750 4 3;V i 12 1 2.750 4 3\n[[[2,0.5],[2,3]],[[2,0.5],[-2,0.5]],[[2,-0.5],[2,-3]],[[2,-0.5],[-2,-0.5]]]", "the shapes: " + drawn);
            foreach (var part in new[] { "program === \"sap2000\" && !opt.fThick && platesOf(sh)", "drop = sh ? beamDrop(f, sh) : 0", "opt.fThick, opt.extrudeA", "if (sap) for (const g of grids.X) for (const h of grids.Y) rise(g.at, h.at)", "(sap || program === \"etabs\") && zt - z" }) Check(html.Contains(part), "viewer.html lost " + part);
        });

        yield return ("views: SAP2000's own size of a diagram, its camera and its plane views", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            string One(string from, string to) { var a = html.IndexOf(from, StringComparison.Ordinal); var b = html.IndexOf(to, a, StringComparison.Ordinal); Check(a >= 0 && b > a, "viewer.html lost " + from); return html[a..b]; }
            // RS2U's two windows: 4.5% of the height of the window in the model's units, whatever the zoom; the camera's angle is that of the window's shorter side (2027-01-02).
            var js = "let program = 'sap2000', geometryStamp = 1; const planeCam = () => ({}), fitCam = () => ({hh: 55}), FOV = 40 * Math.PI / 180;\n" + One("function sapAutoK(", "\n// A joint this window shows") + "\n" + One("const fovOf = ", "\n")
                + "\nconst p = {mode: 'elev', cam: {hh: 9}, hold: {getBoundingClientRect: () => ({width: 545, height: 708})}}, deg = a => (a * 180 / Math.PI).toFixed(1);"
                + "console.log([sapAutoK(p, 2.391).toFixed(3), sapAutoK(p, 0), deg(fovOf({fov: Math.PI / 3}, 545 / 708)), deg(fovOf({fov: Math.PI / 3}, 1363 / 708))].join(' '));";
            if (SpectrumFormCurveTests.Node(js) is { } said) Check(said.Trim() == "2.070 0 73.7 60.0", "sizes: " + said);
            foreach (var part in new[] { "persp: true, ap: sapView3dDefault[2]", "if (program === \"sap2000\" && !b.label) continue;", "opt.levels && program !== \"sap2000\"", ".filter(x => x.every(shown)).flat()", "[1, 0, 1], [1, 0, -1]], red", "const turned = other || !p.line", "const same = !other && p.mode", "(P.model.case_types || {})[K.case]" }) Check(html.Contains(part), "viewer.html lost " + part);
        });

        yield return ("views: an upright wall in a plan is drawn at its thickness and clicked before the slab it stands at (F6, as ETABS's plan of RS1P, 2027-01-02)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            var a = html.IndexOf("function planLine(", StringComparison.Ordinal); var b = html.IndexOf("\nfunction drawPlanWalls(", a, StringComparison.Ordinal);
            var c = html.IndexOf("function segDist(", StringComparison.Ordinal);
            Check(a >= 0 && b > a && c >= 0, "viewer.html lost the walls of a plan");
            var js = "let program = 'etabs', slabT = {WA: 0.25}; const areas = [{id: 1, kind: 'floor', pts: [[20,0,7],[24,0,7],[24,4,7],[20,4,7]]}, {id: 2, kind: 'wall', section: 'WA', pts: [[20,0,3.5],[24,0,3.5],[24,0,7],[20,0,7]]},"
                + "{id: 3, kind: 'wall', section: 'WA', pts: [[30,0,3.5],[34,0,3.5],[34,2,7],[30,2,7]]}, {id: 4, kind: 'wall', section: 'WA', pts: [[20,9,3.5],[24,9,3.5],[24,9,7],[20,9,7]]}];\n"
                + html[c..html.IndexOf('\n', c)] + "\n" + html[a..b] + "\nconst k = 24, to = q => [q[0] * k, -q[1] * k, 0, true], p = {vis: {1: 1, 2: 1, 3: 1}, M: {to}};"
                + "const w = planWalls(p, to); console.log(w.map(x => x[0].id).join(), w[0][2], planWallAt(p, 22 * k, 3), planWallAt(p, 22 * k, -20), planWallAt(p, 22 * k, -9 * k)); program = 'sap2000'; console.log(planWalls(p, to)[0][2]);";
            // the leaning wall (3) keeps its face, the one of another story (4) isn't there; 0.25 m at 24 dots a metre is 3 dots each way
            if (SpectrumFormCurveTests.Node(js) is { } said) Check(said.Trim().Replace("\n", " ") == "2 3 2 0 0 0", "walls: " + said);
            Check(html.Contains("o && o.type === \"f\" ? id : planWallAt(p, x, y) || id;"), "a click asks for the wall before the slab");
        });
        yield return ("views: the rows of a large result read as numbers are those written out, a step's number as it is written (the modes of the large building, 2027-01-02)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            var a = html.IndexOf("function figures(", StringComparison.Ordinal); var b = html.IndexOf("\nfunction engineSelected(", a, StringComparison.Ordinal);
            Check(a >= 0 && b > a, "viewer.html lost the rows of a large table");
            var js = html[a..b] + "\nconst t = k => ({count: 3, columns: [{names: ['a', 'b'], at: [0, 1, 0]}, {one: 'Mode'}, {values: [1, 1, 0.30000000000000004], digits: 6}, {values: [k, -0.0012345678, 0], digits: 6}]});"
                + "const r = columnRows(t(1234.5678)); r.addColumns({count: 2, columns: t(7).columns}, [3, 1, -1, 2]); const p = [...r.plain([2])], w = Array.from(r);"
                + "console.log(p.length, w.length, p.every((x, i) => x.every((v, k) => typeof v === 'number' ? Math.abs(v - parseFloat(w[i][k])) <= 1e-5 * Math.abs(v) : v === w[i][k])), p[2][2], p[0][3]);";
            if (SpectrumFormCurveTests.Node(js) is { } said) Check(said.Trim() == "5 5 true 0.3 1234.5678", "rows: " + said);
        });
        yield return ("views: the cases of a large result and the rows of one of them are found without writing out the others (Show Tables and the shell stresses of the large building, F122 and F123, 2027-01-02)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            var a = html.IndexOf("function figures(", StringComparison.Ordinal); var b = html.IndexOf("\nfunction engineSelected(", a, StringComparison.Ordinal);
            Check(a >= 0 && b > a, "viewer.html lost the rows of a large table");
            // Two cases of four rows: joint, case, step number, value; the second came with its columns in another order and without a step.
            var js = html[a..b] + "\nlet wrote = 0; const f0 = figures; figures = (v, d) => { wrote++; return f0(v, d); };"
                + "const r = columnRows({count: 4, columns: [{names: ['a', 'b'], at: [0, 1, 0, 1]}, {one: 'Mode'}, {values: [1, 1, 2, 2], digits: 6}, {values: [1.5, 2.5, 3.5, 4.5], digits: 6}]});"
                + "r.addColumns({count: 2, columns: [{values: [7, 8], digits: 6}, {names: ['a', 'b'], at: [0, 1]}, {one: 'Dead'}]}, [1, 2, -1, 0]);"
                + "const cases = [...r.changes([1, 2])].map(x => x[1] + x[2]), later = [...r.changes([1, 2], 4)].map(x => x[1] + x[2]), few = wrote;"
                + "const rows = k => [...r.where([1, 2, -1], x => x[1] + x[2] === k, [0, 3])].map(x => x[0] + x[3]).join('/');"
                + "console.log(cases.join(), later.join(), few, rows('Mode2'), rows('Dead'), rows('Live') === '');";
            if (SpectrumFormCurveTests.Node(js) is { } said) Check(said.Trim() == "Mode1,Mode2,Dead Dead 2 a3.5/b4.5 a7/b8 true", "rows: " + said);
            foreach (var part in new[] { "for (const r of rowsWhere(t, [c, st, sn], r => design ||", "for (const r of rowsWhere(t1, [c, st, sn]", "for (const r of t.rows.changes([c, st, sn])) out.add(", "head = t.rows.slice(0, 300);" }) Check(html.Contains(part), "viewer.html lost " + part);
        });
        yield return ("views: the numbers under Story Response Plots are never the same twice (F124, 2027-01-02)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            var a = html.IndexOf("    const e = Math.max(...ticks.map(Math.abs)), p10 =", StringComparison.Ordinal); var b = html.IndexOf('\n', Math.Max(a, 0));
            Check(a >= 0 && b > a, "viewer.html lost the numbers of a story plot");
            var js = "const say = ticks => {" + html[a..b] + " return ticks.map(v => (v / sc).toFixed(2)).join() + (sc !== 1 ? 'E' + pw : ''); };\nconsole.log([[0, 0.002, 0.004, 0.006], [0, 0.5, 1], [0, 20000], [0, 0.00002]].map(say).join(' '));";
            if (SpectrumFormCurveTests.Node(js) is { } said) Check(said.Trim() == "0.00,2.00,4.00,6.00E-3 0.00,0.50,1.00 0.00,2.00E4 0.00,2.00E-5", "numbers: " + said);
        });
        yield return ("views: SAP2000's contour scale goes by a half from 3 on: 45 for -453.013 to 133.836, and the steps of its other pictures", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n");
            var a = html.IndexOf("const rangeSteps = ", StringComparison.Ordinal); var b = html.IndexOf("\n// The numbers of a scale as the programs write them", a, StringComparison.Ordinal);
            Check(a >= 0 && b > a, "viewer.html lost the steps of a scale");
            // Smallest and largest value SAP2000 26.3 itself wrote under each picture, and the step of its scale (RS2U step 40, DM and RS6, 2027-01-01 and 02).
            var js = "const program = \"sap2000\";\n" + html[a..b] + "\nconsole.log([[-453.013, 133.836], [-915.953, 912.205], [-39.67, 52.834], [-36.49, -8.833], [-17.319, 7.699], [-6.094, 4.39]].map(([x, y]) => { const [s, e] = contourEnds(x, y, 15); return +((e - s) / 15).toFixed(6); }).join(\" \"));";
            if (SpectrumFormCurveTests.Node(js) is { } said) Check(said.Trim() == "45 140 7 2 1.8 0.75", "steps: " + said);
        });
        yield return ("views: ETABS's own size of a diagram goes by the shape of its window, and its deformed shape by the mesh", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            string One(string from, string to) { var a = html.IndexOf(from, StringComparison.Ordinal); var b = html.IndexOf(to, a, StringComparison.Ordinal); Check(a >= 0 && b > a, "viewer.html lost " + from); return html[a..b]; }
            // ETABS 23.2's own numbers, every one that was read (displays-0102, 2027-01-01 and 02): W for a window 1108 wide, N for one 552 wide, both 708 high. Moments and forces in kN and m,
            // the deformed shape by the largest movement in m (4.049 mm of AS0 is its beams' own bending), the values of load case Dead.
            var js = "let lo, hi, size = 30, geometryStamp = 0, stories; const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2], camAxes = c => c, visiblePoints = () => [];\n"
                + One("function etrStoryHigh()", "\n// ETABS 23.2's automatic size") + "\n" + One("const etrAutoUsed = ", "\n// SAP2000's automatic size") + """

                const box = (x, y, z, high) => { geometryStamp++; lo = [0, 0, 0]; hi = [x, y, z]; stories = high.map(height => ({height})); }, bad = [];
                const see = (what, view, w, top, own, moved) => { const p = {mode: view === "3d" ? "3d" : view, hold: {getBoundingClientRect: () => ({width: w === "W" ? 1108 : 552, height: 708})}, cam: {right: [1, 0, 0], up: view === "plan" ? [0, 1, 0] : [0, 0, 1]}};
                  const k = +(moved ? etrAutoK(p, top, ...(view === "3d" ? [0.079, 0.68] : [0.0782, 0.755])) : etrAutoK(p, top)).toPrecision(6); if (k !== own) bad.push(what + " " + view + " " + w + " " + top + ": " + k + ", ETABS " + own); };
                const same = (n, h) => Array(n).fill(h);
                box(18.3, 12.3, 14, same(4, 3.5)); see("AS0", "elev", "W", 288.84, 0.005); see("AS0", "3d", "W", 4.049e-3, 500, true); see("AS0", "3d", "W", 570.85, 0.003); see("AS0", "elev", "W", 4.049e-3, 400, true); see("AS0", "elev", "W", 16.01, 0.09); see("AS0", "plan", "W", 61.12, 0.02); see("AS0", "3d", "N", 4.049e-3, 500, true); see("AS0", "3d", "N", 61.12, 0.04); see("AS0", "elev", "N", 4.049e-3, 500, true); see("AS0", "elev", "N", 16.01, 0.1); see("AS0", "plan", "N", 4.049e-3, 500, true); see("AS0", "plan", "N", 61.12, 0.03);
                box(18.3, 12.3, 28, same(8, 3.5)); see("AS1", "elev", "W", 595.86, 0.004); see("AS1", "3d", "W", 6.767e-3, 300, true); see("AS1", "3d", "W", 1021.04, 0.002); see("AS1", "elev", "W", 6.767e-3, 300, true);
                box(18.3, 12.3, 28, same(4, 7)); see("AS2", "elev", "W", 307.25, 0.009); see("AS2", "3d", "W", 5.34e-3, 500, true); see("AS2", "3d", "W", 584.13, 0.005); see("AS2", "elev", "W", 5.34e-3, 500, true);
                box(36.3, 12.3, 14, same(4, 3.5)); see("AS3", "elev", "W", 552.41, 0.004); see("AS3", "3d", "W", 38.88e-3, 60, true); see("AS3", "3d", "W", 1101.43, 0.002); see("AS3", "elev", "W", 38.88e-3, 50, true); see("AS3", "3d", "N", 38.88e-3, 60, true); see("AS3", "3d", "N", 177.07, 0.01); see("AS3", "elev", "N", 38.88e-3, 60, true); see("AS3", "elev", "N", 77.06, 0.03); see("AS4", "elev", "W", 288.14, 0.007); see("AS4", "3d", "W", 4.049e-3, 500, true); see("AS4", "3d", "W", 571.43, 0.004);
                box(15.3, 10.3, 62, [5, ...same(19, 3)]); see("TOWER", "elev", "W", 1113.06, 0.002); see("TOWER", "3d", "W", 13.09e-3, 100, true); see("TOWER", "3d", "W", 1377.88, 0.001); see("TOWER", "3d", "W", 49.31, 0.04); see("TOWER", "elev", "N", 1113.06, 0.002); see("TOWER", "3d", "N", 13.09e-3, 100, true); see("TOWER", "3d", "N", 49.31, 0.04); see("TOWER", "elev", "N", 13.09e-3, 200, true); see("TOWER", "elev", "N", 34.66, 0.07);
                box(14, 25, 10.5, same(3, 3.5)); see("W7T", "3d", "N", 2.6511e-3, 800, true); see("W7T", "3d", "N", 34.6, 0.06); see("W7T", "elev", "N", 2.6511e-3, 600, true); see("W7T", "elev", "N", 30.99, 0.05);
                box(36, 10, 10.5, same(3, 3.5)); see("RS1P", "3d", "W", 2.392e-3, 900, true); see("RS1P", "3d", "W", 36.05e-3, 60, true); see("RS1P", "3d", "W", 26.797, 0.08);
                console.log(bad.join("; ") || "equal");
                """;
            if (SpectrumFormCurveTests.Node(js) is { } said) Check(said.Trim() == "equal", "sizes: " + said);
            foreach (var part in new[] { "res.mode === \"contour\" || etrOn() && res.mode === \"deformed\" || opt.amesh", "Joint Displacements (Including Internal Mesh Joints)", "plain = res.cubic === false, parts = plain ? 1", "meshWanted(), meshEdged(), meshCut()", "etrScaleSync(d, \"deformed\")", "etrScaleSync(d, \"forces\")" }) Check(html.Contains(part), "viewer.html lost " + part);
        });

        yield return ("views: a SAP2000 member held at both ends sags between three stations by w L^4 / 384 EI", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            var a = html.IndexOf("function loadedCurve(", StringComparison.Ordinal); var b = html.IndexOf("\n}", a, StringComparison.Ordinal); Check(a >= 0 && b > a, "viewer.html lost loadedCurve");
            // w = 12, L = 6, EI = 1000: the ends hold 36, the middle has 18, and the shear goes from -36 to 36. The moments alone, on straight lines, bent it upwards (a12-uz, 2027-01-02).
            var js = "const program = \"sap2000\";\n" + html[a..(b + 2)] + "\nconst z = [0, 0, 0], r = (s, M3, V2) => ({s, M3, V2, M2: 0, V3: 0}); console.log(loadedCurve({e2: [0, 0, 1], e3: [0, 1, 0]}, [[0, z], [6, z]], [r(0, -36, -36), r(3, 18, 0), r(6, -36, 36)], [1000, 1000], 8)[4][1][2].toFixed(4));";
            if (SpectrumFormCurveTests.Node(js) is { } said) Check(Math.Abs(double.Parse(said.Trim(), System.Globalization.CultureInfo.InvariantCulture) + 12 * 1296 / 384e3) < 0.001, "sag: " + said);
        });

        yield return ("views: each section goes to the page with its own flange, web and gap, so the page guesses none of them", () =>
        {
            var m = Templates.ConcreteFrame("Shapes", [6], [4], 1, 3);
            m.FrameSections.Add(new() { Name = "2L", Lines = [["SHAPE", "\"Steel Double Angle\"", "D", "4", "B", "2.5", "TF", "0.5", "TW", "0.25", "DIS", "0.5"]] });
            var sent = new CsiProMax.Assistant.Etabs.OfflineEtabs(m).FrameSizes().Single(s => s.Name == "2L");
            Check((sent.Depth, sent.Width, sent.Flange, sent.Web, sent.Gap) == (4, 2.5, 0.5, 0.25, 0.5), "sent: " + sent);
            // From a .SDB the fillet stands in the row of the section's own table (EXTR.sdb, 2027-01-02).
            m.FrameSections.Add(new() { Name = "W", Lines = [["SHAPE", "\"Steel I/Wide Flange\"", "D", "0.4", "B", "0.3", "TF", "0.02", "TW", "0.01"]], Tables = new() { ["Steel I/Wide Flange"] = [new() { ["SectionName"] = "W", ["FilletRad"] = "0.03" }] } });
            sent = new CsiProMax.Assistant.Etabs.OfflineEtabs(m).FrameSizes().Single(s => s.Name == "W"); Check(sent.Gap == 0.03, "fillet: " + sent);
        });

        // CPM_SAP_SHAPES: SAP2000 26.3's own save of a channel, a tee, an angle, a double angle, a pipe and a box (c-sap-shapes.sdb, 2026-12-31). No .sdb is in the repo.
        if (Environment.GetEnvironmentVariable("CPM_SAP_SHAPES") is { Length: > 0 } saved)
            yield return ("views: a SAP2000 double angle is read from the .SDB with its gap, and the file can be saved with an edit", () =>
            {
                var m = CsiProMax.ProgramFiles.SdbSave.Open(saved);
                var s = m.FrameSections.Single(x => x.Name == "DBLANGLE");
                Check(s.Shape == "Steel Double Angle" && s.Number("DIS") == 0.0127 && s.Number("B") == 0.2159 && s.Number("TW") == 0.00635, $"{s.Shape} {s.Number("DIS")}");
                m.LoadPatterns[0].SelfWeight = 0.25;
                var to = Path.Combine(Path.GetTempPath(), $"cpm-shapes-{Guid.NewGuid():N}.sdb");
                try
                {
                    var r = CsiProMax.ProgramFiles.SdbSave.Save(saved, m, to);
                    Check(r.Written, "not saved: " + string.Join("; ", r.Refused));
                    var back = CsiProMax.ProgramFiles.SdbSave.Open(to);
                    Check(back.LoadPatterns[0].SelfWeight == 0.25 && back.FrameSections.Single(x => x.Name == "DBLANGLE").Number("DIS") == 0.0127, "the save lost something");
                }
                finally { File.Delete(to); }
            });
    }
}
