using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>
/// ETABS 23.2's File menu in the Engine (Ahmed 2026-11-27: every form identical, every button working as in ETABS):
/// the menu item for item as pictured, and the Export items writing their files without touching the open model.
/// </summary>
static class EtabsFileMenuTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static JsonObject Run(ICsiLink link, string tool, object args) =>
        (JsonObject)FileMenuTools.All.Single(x => x.Name == tool).Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);

    static string Folder() => Path.Combine(Path.GetTempPath(), "cpm-file-" + Guid.NewGuid().ToString("N")[..8]);

    static string Viewer() => File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));

    static string Part(string v, string from, string to)
    {
        var a = v.IndexOf(from, StringComparison.Ordinal);
        Check(a >= 0, "viewer.html has no " + from);
        var b = v.IndexOf(to, a + from.Length, StringComparison.Ordinal);
        Check(b > a, "viewer.html has no " + to + " after " + from);
        return v[a..b];
    }

    static JsonObject Modeler(ICsiLink link, string tool, object args) =>
        (JsonObject)ModelerTools.All.Concat(EtabsObjectTools.All).Single(x => x.Name == tool).Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("ETABS File > New Model > Quick Templates and Grid Labeling Options as pictured (New Model 2 and 3, Ahmed's PC 2026-11-27)", () =>
        {
            var v = Viewer();
            var quick = Part(v, "function nmQuick(init)", "function nmLabel(");
            // ETABS greys only the Edit Story Data... button while Simple Story Data is on; its label stays black.
            Check(quick.Contains("<span class=\"nmkeep\">Specify Custom Story Data</span><button id=\"qStory\" type=\"button\" disabled>Edit Story Data...</button>", StringComparison.Ordinal)
                && quick.Contains("querySelectorAll(\"span:not(.nmkeep)\")", StringComparison.Ordinal), "Specify Custom Story Data is greyed with its button");
            Check(quick.Contains("<span class=\"dis\">Specify Data for Grid Lines</span>", StringComparison.Ordinal), "Specify Data for Grid Lines is not greyed as ETABS greys it");
            var labels = Part(v, "function nmLabels(st)", "\n}\n");
            Check(!labels.Contains("display:flex", StringComparison.Ordinal) && labels.IndexOf("<legend>X Grid</legend>", StringComparison.Ordinal) < labels.IndexOf("<legend>Y Grid</legend>", StringComparison.Ordinal),
                "X Grid and Y Grid are not stacked, X above Y");
            foreach (var t in new[] { "Beginning X ID", "Label Left to Right", "Label Right to Left", "Beginning Y ID", "Label Bottom to Top", "Label Top to Bottom" })
                Check(labels.Contains(t, StringComparison.Ordinal), "Grid Labeling Options lacks " + t);
        });

        yield return ("ETABS File > New Model > Edit Grid Data... > Grid System Data as pictured (New Model 4), with Reference Points, Reference Planes and Quick Cartesian Grids (Edit/Stories and Grids pictures, 2026-11-27)", () =>
        {
            var v = Viewer();
            var g = Part(v, "function nmGridData(st, u)", "const nmGridRow");
            var order = new[] { "<legend>Grid System Name</legend>", "<legend class=\"dis\">System Origin</legend>", "Global X", "Global Y", "Rotation</span>", ">deg</span>",
                "<legend class=\"dis\">Story Range Option</legend>", "disabled>Default</label>", "disabled>User Specified</label>", "Top Story", "Bottom Story",
                "<legend>Click to Modify/Show:</legend>", "Reference Points...</button>", "Reference Planes...</button>", "<legend>Options</legend>", "Bubble Size", "${u.S}", "Grid Color", "id=\"gPic\"",
                "<legend>Rectangular Grids</legend>", "Display Grid Data as Ordinates", "Display Grid Data as Spacing", "Quick Start New Rectangular Grids...</button>" };
            var last = -1;
            foreach (var item in order)
            {
                var i = g.IndexOf(item, StringComparison.Ordinal);
                Check(i > last, "Grid System Data: " + item + (i < 0 ? " is missing" : " is out of ETABS's order"));
                last = i;
            }
            Check(!g.Contains("Default - All Stories", StringComparison.Ordinal) && !g.Contains("Rotation, deg", StringComparison.Ordinal), "Grid System Data keeps the Engine's own words");
            Check(!g.Contains("button\" disabled>Reference", StringComparison.Ordinal) && !g.Contains("disabled>Quick Start", StringComparison.Ordinal), "Reference Points/Planes or Quick Start are greyed (ETABS has them on)");
            Check(g.Contains("Global X</span><input disabled value=\"0\"><span class=\"dis\">${u.L}</span>", StringComparison.Ordinal), "System Origin has no length unit");
            Check(g.Contains("<th>Grid ID</th><th>${axis} <span class=\"nmord\">Ordinate</span> (${u.L})</th><th>Visible</th><th>Bubble Loc</th>", StringComparison.Ordinal), "the grid table headers are not ETABS's (X Ordinate (ft))");
            var row = Part(v, "const nmGridRow", "\n");
            Check(row.Contains("opts([\"Yes\", \"No\"]", StringComparison.Ordinal) && !row.Contains("checkbox", StringComparison.Ordinal) && !row.Contains("${i + 1}", StringComparison.Ordinal),
                "Visible is not Yes/No, or the rows have a number column");
            Check(v.Contains("function nmGridPicture(g)", StringComparison.Ordinal) && g.Contains("nmGridPicture(g)", StringComparison.Ordinal), "no grid picture");
            Check(v.Contains("nmRefTable(\"Reference Points\", \"Location of Reference Point (Relative to Grid System Origin)\", [[\"x\", \"X Ordinate\", 1], [\"y\", \"Y Ordinate\", 1], [\"vis\", \"Visible\"]]", StringComparison.Ordinal)
                && v.Contains("[[\"Sort by X\", \"x\"], [\"Sort by Y\", \"y\"]]", StringComparison.Ordinal), "Reference Points is not ETABS's");
            Check(v.Contains("nmRefTable(\"Reference Planes\", \"Location of Reference Plane  (Horizontal)\", [[\"z\", \"Z Ordinate\", 1], [\"vis\", \"Visible\"], [\"label\", \"ID\"]]", StringComparison.Ordinal), "Reference Planes is not ETABS's");
            var qc = Part(v, "function nmQuickGrids(", "\n}\n");
            foreach (var t in new[] { "\"Quick Cartesian Grids\"", "Grid Dimensions (Plan)", "Number of Grid Lines in X Direction", "Number of Grid Lines in Y Direction", "Spacing of Grids in X Direction",
                "Spacing of Grids in Y Direction", "X Grid Labeling", "First Grid Label", "Labeling Direction", "Left to Right", "Y Grid Labeling", "Bottom to Top" })
                Check(qc.Contains(t, StringComparison.Ordinal), "Quick Cartesian Grids lacks " + t);
            var build = Part(v, "async function nmBuild(", "\n}\n");
            Check(build.Contains("hmRun(\"set_reference_geometry\"", StringComparison.Ordinal), "the reference points and planes do not reach the new model");
        });

        yield return ("ETABS File > New Model > Edit Story Data... > Story Data as pictured (New Model 5, 2026-11-27)", () =>
        {
            var v = Viewer();
            var s = Part(v, "function nmStoryData(st, u)", "function nmQuickOk(");
            Check(s.Contains("Note:  Right Click on Grid for Options", StringComparison.Ordinal), "the note lacks Note:");
            Check(v.Contains("const nmStoryColors = [\"#ffff00\", \"#ff00ff\", \"#ff0000\", \"#00ffff\"];", StringComparison.Ordinal) && s.Contains("r.color || nmStoryColors[i]", StringComparison.Ordinal),
                "the stories do not take ETABS's own colours (Story1 yellow, Story2 magenta, Story3 red, Story4 cyan)");
            Check(s.Contains("<td class=\"nmrs\">", StringComparison.Ordinal) && s.Contains("<th style=\"width:18px\"></th><th>Story</th>", StringComparison.Ordinal), "no row selector column");
            foreach (var t in new[] { "<th>Story</th>", "<th>Height<br>${u.L}</th>", "<th>Elevation<br>${u.L}</th>", "<th>Master Story</th>", "<th>Similar To</th>", "<th>Splice Story</th>", "<th>Splice Height<br>${u.L}</th>", "<th>Story Color</th>" })
                Check(s.Contains(t, StringComparison.Ordinal), "Story Data lacks " + t);
        });

        yield return ("ETABS File > New Model > Steel Deck and Staggered Truss: SteelCol and SteelBm as ETABS's defaults (New Model 7 and 8), and the build uses them", () =>
        {
            var v = Viewer();
            var form = Part(v, "function nmTemplateForm(", "\n}\n");
            Check(form.Contains("sec(\"s_gravcol\", \"Gravity Column\", deckSecs, \"SteelCol\")", StringComparison.Ordinal) && form.Contains("sec(\"s_gravbm\", \"Gravity Beam\", deckSecs, \"SteelBm\")", StringComparison.Ordinal),
                "Steel Deck's gravity column and beam are not SteelCol and SteelBm");
            Check(form.Contains("\"SteelCol\", \"SteelBm\", \"Deck1\"]", StringComparison.Ordinal) && form.Contains("\"A-TrWebW10\", \"SteelCol\",", StringComparison.Ordinal), "SteelCol/SteelBm are not in the lists");
            foreach (var (k, l) in new[] { ("t1", "Top Truss Chord Typical"), ("t2", "Top Chord at Vierendeel"), ("t3", "Bot Truss Chord Typical"), ("t4", "Bot Chord at Vierendeel"), ("t5", "Truss Diagonals"),
                         ("t6", "Truss Verticals"), ("t7", "Truss  Hangers"), ("t8", "Truss  Posts"), ("t9", "Truss Knee Braces at Bot") })
                Check(form.Contains($"sec(\"{k}\", \"{l}\", trussSecs, \"SteelCol\")", StringComparison.Ordinal), l + " does not default to SteelCol");
            Check(v.Contains("vierendeel_width: us ? 7 : 2,", StringComparison.Ordinal), "Vierendeel Panel Width is not 7 ft");
            Check(v.Contains("use[nmUseKey[k] || k] = x.value", StringComparison.Ordinal) && v.Contains("nmBuild(parent, plan, quick, f, use);", StringComparison.Ordinal), "the form's section picks do not reach the build");

            object Grids(string first, int n, double step) => Enumerable.Range(0, n).Select(i => new { label = first == "A" ? ((char)('A' + i)).ToString() : (i + 1).ToString(), at = i * step }).ToArray();
            var stories = new[] { new { name = "Story1", height = 3.0 }, new { name = "Story2", height = 3.0 } };
            var deck = new OfflineEtabs();
            Modeler(deck, "new_model", new { title = "D", template = "steel_deck", x_grids = Grids("A", 3, 8), y_grids = Grids("1", 3, 8), story_data = stories,
                quick = new { moment_frame = "perimeter", secondary_beams = false }, use = new { grav_col = "SteelCol", grav_bm = "SteelBm" } });
            var m = deck.Model;
            Check(m.FrameSections.Exists(f => f.Name == "SteelCol") && m.FrameSections.Exists(f => f.Name == "SteelBm"), "the new model has no SteelCol or SteelBm");
            Check(m.LineAssigns.Count(a => a.Section == "SteelCol") == 2 && m.LineAssigns.Count(a => a.Section == "A-LatCol") == 16, "the inner column is not SteelCol on each story");
            Check(m.LineAssigns.Exists(a => a.Section == "SteelBm") && m.LineAssigns.Exists(a => a.Section == "A-LatBm") && !m.FrameSections.Exists(f => f.Name == "A-GravCol"), "the gravity beams are not SteelBm");
            var truss = new OfflineEtabs();
            Modeler(truss, "new_model", new { title = "T", template = "staggered_truss", x_grids = Grids("A", 2, 8), y_grids = Grids("1", 2, 20), story_data = stories,
                quick = new { vierendeel_width = 7 * 0.3048 }, use = new { t1 = "SteelCol", t2 = "SteelCol", t3 = "SteelCol", t4 = "SteelCol", t5 = "SteelCol", t6 = "SteelCol" } });
            Check(truss.Model.LineAssigns.Exists(a => a.Section == "SteelCol" && truss.Model.Line(a.Label)!.Kind == LineKind.Brace) && !truss.Model.LineAssigns.Exists(a => a.Section is "A-TrChdW10" or "A-TrWebW10"),
                "the truss members are not SteelCol");
            var refused = "";
            try { Modeler(new OfflineEtabs(), "new_model", new { title = "X", template = "steel_deck", x_grids = Grids("A", 2, 8), y_grids = Grids("1", 2, 8), story_data = stories, use = new { grav_col = "NoSuch" } }); }
            catch (Exception e) { refused = e.Message; }
            Check(refused.Contains("NoSuch", StringComparison.Ordinal), "a pick of a section the model lacks is not refused: " + refused);
            // Reference Points... and Reference Planes... of Grid System Data go into the new model.
            Modeler(deck, "set_reference_geometry", new { points = new[] { new { x = 4.0, y = 4.0, visible = true } }, planes = new[] { new { z = 1.5, label = "RP1", visible = false } } });
            Check(deck.Model.ReferencePoints is { Count: 1 } && deck.Model.ReferencePlanes is { Count: 1 }, "the reference points and planes are not in the model");
        });

        yield return ("ETABS File > Open and Save As: the type lists ETABS shows (pictures 12 and 14, 2026-11-28), the Engine's own files still open", () =>
        {
            var v = Viewer();
            var filter = Part(v, "function modelFilter", "const modelFolder");
            Check(filter.Contains("if (k === \"etabs\") return `${L} Model Files (*.${progFile[k]})|${extList(own)}|All files (*.*)|*.*`;", StringComparison.Ordinal), "Open Model File's list is not ETABS's");
            var save = Part(v, "async function hmSave", "async function hmExport");
            Check(save.Contains("k === \"etabs\" ? `${progLabel(k)} Model Files (*.${own.toLowerCase()})|*.${own}|All files (*.*)|*.*`", StringComparison.Ordinal), "Save Model File As's list is not ETABS's");
            Check(save.Contains("{file: p.path.replace(/\\.[^.\\\\/]*$/, \"\") + \".\" + text}", StringComparison.Ordinal), "a name typed with another extension no longer saves the text file");
        });

        yield return ("ETABS File menu: its items in ETABS 23.2's order, with its shortcuts", () =>
        {
            var v = Viewer();
            var at = v.IndexOf("function etfFileMenu()", StringComparison.Ordinal);
            Check(at > 0, "no etfFileMenu");
            var menu = v[at..v.IndexOf("\n}\n", at, StringComparison.Ordinal)];
            var order = new[] { "\"New Model...\", \"m:new\", \"Ctrl+N\"", "\"Open...\", \"m:open\", \"Ctrl+O\"", "\"Close...\", \"m:etf:close\", \"Shift+Ctrl+E\"", "\"Save\", \"m:save\", \"Ctrl+S\"",
                "\"Save As...\", \"m:saveAs\", \"Shift+Ctrl+S\"", "[\"Import\"", "[\"Export\"", "\"ETABS .e2k Text File...\"", "\"ETABS Database Tables to Excel...\"", "\"ETABS Database Tables to Text...\"",
                "\"ETABS Database Tables to XML...\"", "\"Story as SAFE V12 .f2k File...\"", "\".DXF/.DWG File...\"", "\"IFC File...\"", "\"IGES .igs File...\"", "\"3D Printing .stl File...\"",
                "\"3D Image .obj File...\"", "\"Export Web Graphics...\"", "\"Perform3D Text File...\"", "\"Perform3D Structure File...\"", "\"Create Video...\"", "\"Print Graphics...\", \"m:etf:print\", \"Ctrl+P\"",
                "[\"Create Report\"", "\"Show Project Report\"", "\"Show Summary Report\"", "\"Add New User Report...\"", "[\"Advanced\"", "\"Add New From XML Contents File...\"",
                "[\"Capture Picture\"", "\"Entire Screen...\", \"m:etf:c:screen\", \"Shift+Ctrl+5\"", "\"Current Window as PDF...\"",
                "\"Project Information...\"", "\"Comments and Log...\", \"m:etf:log\", \"Shift+Ctrl+C\"", "\"Show Input/Output Text Files...\", \"m:etf:io\", \"Shift+Ctrl+F\"", "\"Exit\", \"m:etf:exit\"", "\"Engine Extras\"" };
            var last = -1;
            foreach (var item in order)
            {
                var i = menu.IndexOf(item, StringComparison.Ordinal);
                Check(i > last, item + (i < 0 ? " is not in the File menu" : " is out of ETABS's order"));
                last = i;
            }
            var imp = menu[menu.IndexOf("[\"Import\"", StringComparison.Ordinal)..menu.IndexOf("[\"Export\"", StringComparison.Ordinal)];
            var importOrder = new[] { "ETABS .e2k Text File...", "ETABS Database Tables in Excel...", "ETABS Database Tables in Access...", "ETABS Database Tables in Text File...", "ETABS Database Tables in XML File...",
                "SAFE .fdb File...", "Perform3D Structure File...", "Revit .exr File...", ".DXF/.DWG File of Architectural Plan...", ".DXF File of Architectural Grids...", ".DXF File of Floor Plan...", ".DXF File of 3D Model...",
                "CIS/2 STEP File...", "Steel Detailing Neutral File...", "IFC File...", "IGES .igs File...", "STAAD/STRUDL .std/.gti File..." };
            var lastI = -1;
            foreach (var item in importOrder)
            {
                var i = imp.IndexOf("\"" + item + "\"", StringComparison.Ordinal);
                Check(i > lastI, "Import > " + item + (i < 0 ? " is missing" : " is out of ETABS's order"));
                lastI = i;
            }
            Check(menu.Contains("\"Close...\", \"m:etf:close\", \"Shift+Ctrl+E\", no]", StringComparison.Ordinal) && menu.Contains("\"Print Graphics...\", \"m:etf:print\", \"Ctrl+P\", no]", StringComparison.Ordinal),
                "with no model open, Close and Print Graphics are not greyed as ETABS greys them");
            Check(v.Contains("if (etnOn()) m.File = etfFileMenu();", StringComparison.Ordinal), "the ETABS File menu is not the one shown for ETABS");
            Check(v.Contains("\"ETABS\", `<p style=\"margin:4px 8px 2px\">${esc(etfModelName())} has changed.</p><p style=\"margin:2px 8px 10px\">Save current changes?</p>`", StringComparison.Ordinal) &&
                v.Contains("[[\"Yes\", () => { hmSave(false)", StringComparison.Ordinal), "the save box is not ETABS's");
            Check(v.Contains("\"Export ETABS Model Text File As\", [[\"ETABS Model Files (*.e2k)\", \"e2k\"]]", StringComparison.Ordinal), "the e2k Save As is not ETABS's");
            Check(v.Contains("dialog(\"Consistent Units\"", StringComparison.Ordinal) && v.Contains("Length Unit</td>", StringComparison.Ordinal) && v.Contains("Force Unit</td>", StringComparison.Ordinal) && v.Contains("Temperature Unit</td>", StringComparison.Ordinal), "the Consistent Units form");
            foreach (var tip in new[] { "title=\"Print\"", "title=\"Printer Setup\"", "title=\"Page Setup\"", "title=\"Add Image\"", ">Preview...</button>", "<b>Drawing Scale</b>", "<b>Zoom</b>" })
                Check(v.Contains(tip, StringComparison.Ordinal), "Print Graphics lacks " + tip);
            Check(v.Contains("title: \"Open Model\" + (program === \"etabs\" ? \" File\" : \"\")", StringComparison.Ordinal) && v.Contains("title: \"Save Model As\".replace(\"Model\", k === \"etabs\" ? \"Model File\" : \"Model\")", StringComparison.Ordinal), "Open and Save As are not titled as ETABS's");
        });

        yield return ("ETABS File > Export > .e2k: written in the Consistent Units form's units, the open model unchanged", () =>
        {
            var folder = Folder();
            try
            {
                var link = new OfflineEtabs(Templates.ConcreteFrame("Frame", [6, 5], [4], 2, 3.2));
                var path = Path.Combine(folder, "out.e2k");
                var r = Run(link, "export_e2k", new { path, length = "mm", force = "N", temperature = "C" });
                Check(File.Exists(path), "no file");
                var text = File.ReadAllText(path);
                Check(text.Contains("UNITS  \"N\"  \"mm\"", StringComparison.OrdinalIgnoreCase) || text.Contains("UNITS \"N\" \"mm\"", StringComparison.OrdinalIgnoreCase), "the file is not in N, mm: " + text.Split('\n').FirstOrDefault(l => l.Contains("UNITS")));
                var back = OfflineEtabs.Load(path);
                Check(Math.Abs(back.Stories.Sum(s => s.Height) - 6400) < 1e-6, "the stories read back " + back.Stories.Sum(s => s.Height) + " mm high, not 6400");
                Check(link.Model.Units.Length.Equals("m", StringComparison.OrdinalIgnoreCase) && link.Path.Length == 0, "the open model changed its units or file");
                Check(r["saved"]!.GetValue<string>() == path, "the answer does not name the file");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        yield return ("ETABS File > Export > Database Tables to Text and XML: every table picked, read back", () =>
        {
            var folder = Folder();
            try
            {
                var link = new OfflineEtabs(Templates.ConcreteFrame("Frame", [6], [4], 1, 3));
                var txt = Path.Combine(folder, "t.txt");
                Run(link, "export_tables_file", new { path = txt, format = "text" });
                var tables = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(txt));
                Check(tables.Count > 3, "only " + tables.Count + " tables in the text file");
                Check(File.ReadAllText(txt).TrimEnd().EndsWith("END TABLE DATA", StringComparison.Ordinal), "no END TABLE DATA");
                var xml = Path.Combine(folder, "t.xml");
                var r = Run(link, "export_tables_file", new { path = xml, format = "xml" });
                var doc = System.Xml.Linq.XDocument.Load(xml);
                Check(doc.Root!.Elements("Table").Count() == r["tables"]!.AsArray().Count, "the XML does not hold every table");
                Check(doc.Root.Elements("Table").Sum(t => t.Elements("Row").Count()) == r["tables"]!.AsArray().Sum(t => t!["rows"]!.GetValue<int>()), "the XML does not hold every row");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        yield return ("ETABS File > Export > Database Tables to Excel/Access/Text/XML: ETABS's Choose Tables form, as pictured on Ahmed's PC, 2026-11-28 (pictures 70-73, AN, AO, AP)", () =>
        {
            var v = Viewer();
            foreach (var part in new[] { "excel: \"Choose Tables for Export to Excel\"", "access: \"Choose Tables for Export to Access\"", "text: \"Choose Tables for Export to Text File\"", "xml: \"Choose Tables for Export to XML File\"",
                "<button data-m=\"edit\">Edit</button>", "popMenu(e.target, [[\"Select Load Patterns...\", pickPats]])", "<legend>Load Patterns (Model Def.)</legend><button id=\"exP\">Select Load Patterns...</button>", "of ${pats.length} Selected",
                "<legend>Options</legend><label><input type=\"checkbox\" id=\"exSel\" ${hasSel ? \"\" : \"disabled\"}>Selection Only</label><label><input type=\"checkbox\" id=\"exUsed\">Show if Used in Model</label><label><input type=\"checkbox\" id=\"exOpen\">Open File After Export</label>",
                "value=\"text\" checked>Use Text Editor</label>", "value=\"word\">Use Microsoft Word</label>", "<label><input type=\"checkbox\" id=\"exAll\">Expose All Input Tables</label>",
                "<legend>Named Sets</legend><button id=\"exNS\" disabled>Show Named Set...</button>", "<button id=\"exOK\" class=\"primary\">OK</button><button id=\"exCa\">Cancel</button>",
                "[\"MODEL DEFINITION\", new Map(groups.map(g => [g, new Map()]))], [\"DESIGN DATA\", new Map([[\"Design Definition Data\", new Map()]])]",
                // The Engine's tables go out through its own exports, with the rows the form keeps.
                "submit(d, \"export_tables_excel\", {...args, name: x.name, folder: x.folder, format: \"model\"}, said)", "submit(d, \"export_tables_file\", {...args, path, format: xml ? \"xml\" : \"text\"}, said)",
                "args.load_patterns = ", "args.objects = [...engineSelected(), ...selJ]", "The Engine cannot write an Access database",
                "case \"xlsxOut\": return etnOn() ? etfChooseTables(\"excel\") : hmTablesOut();", "case \"mdb\": return etfChooseTables(\"access\");", "async function etfExportTables(format) { return etfChooseTables(format === \"xml\" ? \"xml\" : \"text\"); }",
                // Select Load Patterns (picture 73): Select, the list, OK, Cancel, Clear All.
                "<fieldset><legend>Select</legend><select id=\"slL\" multiple", "<button id=\"slOK\">OK</button><button id=\"slCa\">Cancel</button><span></span><button id=\"slClr\">Clear All</button>" })
                Check(v.Contains(part, StringComparison.Ordinal), "Choose Tables for Export lacks " + part);
            Check(v.Contains("const etfCTGroups = [\"System Data\", \"Property Definitions\", \"Load Pattern Definitions\", \"Other Definitions\", \"Load Case Definitions\", \"Connectivity Data\", \"Joint Assignments\", \"Frame Assignments\", \"Area Assignments\", \"Options and Preferences Data\", \"Miscellaneous Data\"];", StringComparison.Ordinal),
                "MODEL DEFINITION's groups are not picture 70's");
            Check(v.Contains("const etfCTGroupsAll = [\"System Data\", \"Property Definitions\", \"Load Pattern Definitions\", \"Other Definitions\", \"Load Case Definitions\", \"Connectivity Data\", \"Joint Assignments\", \"Frame Assignments\", \"Tendon Assignments\", \"Area Assignments\", \"Link Assignments\", \"Line Gauge Assignments\", \"Quad Gauge Assignments\", \"Slab Rebar Assignments\", \"Options and Preferences Data\", \"Miscellaneous Data\"];", StringComparison.Ordinal),
                "MODEL DEFINITION's groups with Expose All Input Tables are not picture 72's");
            // Every Engine table finds its place under a group the pictures show (etrTreeRules' MODEL DEFINITION and DESIGN DATA).
            var rules = v[v.IndexOf("const etrTreeRules = [", StringComparison.Ordinal)..v.IndexOf("const etrTopOrder", StringComparison.Ordinal)];
            foreach (var name in CsiProMax.CsiTables.ModelTables.Names)
            {
                var placed = System.Text.RegularExpressions.Regex.Matches(rules, @"\[""(MODEL DEFINITION|DESIGN DATA)"", ""([^""]+)"", ""[^""]+"", /(.+?)/\]")
                    .FirstOrDefault(m => System.Text.RegularExpressions.Regex.IsMatch(name.ToLowerInvariant(), m.Groups[3].Value));
                Check(placed is not null && placed.Groups[2].Value != "Miscellaneous Data", name + " has no group of its own in the tree");
            }
        });

        yield return ("ETABS File > Export: Partial .edb, Options for Export to SAFE, Select Load Cases, Revit .exr, IGES/STL/OBJ and Web Graphics as pictured on Ahmed's PC, 2026-11-28 (pictures 74-79, AJ-AM)", () =>
        {
            var v = Viewer();
            foreach (var part in new[] {
                "dialog(\"Export Partial ETABS .edb File\", `<fieldset><legend>Export Options</legend>", "value=\"story\" checked> Export Story</label><select id=\"epS\">", "value=\"sel\" ${hasSel ? \"\" : \"disabled\"}> Export Selected Objects</label>",
                "The Engine cannot write a part of the model as an .edb file",
                "dialog(\"Options for Export to SAFE\", `<fieldset><legend>Story to Export</legend>", "<span>Story</span><select id=\"xs\">${opts(names, names[names.length - 1])}</select>",
                "<legend>Loads to Export</legend>", "value=\"floor\" checked> Export Floor Loads Only</label>", "value=\"above\" disabled> Export Floor Loads and Loads from Above</label>", "value=\"distort\" disabled> Export Floor Loads plus Column and Wall Distortions</label>",
                "<legend>Load Cases and Load Combinations to Export</legend>", "<button id=\"xsC\">Select Load Cases...</button>", "<button id=\"xsK\" ${combos.length ? \"\" : \"disabled\"}>Select Load Combinations...</button>",
                "`${pickC.size} of ${cases.length} Cases Selected`", "\"No Combos Available\"", "submit(f, \"save_safe_file\", {story, name: x.name, folder: x.folder}",
                "if (etnOn()) return etfSafeExport();",
                "etfSafeCases(\"Select Load Cases to Export to SAFE\", \"Load Cases\"", "<option value=\"*all\">---(All)---</option><option value=\"*none\" ${none ? \"selected\" : \"\"}>---(None)---</option>",
                "dialog(\"Export to Revit EXR File\", `<fieldset><legend>File Name</legend>", "<button id=\"erB\">Browse...</button>", "> Selected Objects Only</label><label><input type=\"checkbox\" id=\"erOld\"> Export to Revit 2019 and Earlier</label>",
                "The Engine cannot write Revit's .exr file",
                "iges: [\"Save IGES .igs File As\", [[\"IGES .igs Files (*.igs)\", \"igs\"]]]", "stl: [\"Save STL .stl File As\", [[\"STL .stl Files (*.stl)\", \"stl\"]]]", "obj: [\"Save OBJ .obj File As\", [[\"OBJ .obj Files (*.obj)\", \"obj\"]]]",
                "etfSaveAs(\"Save .html File As\", [[\"Web Files (*.html)\", \"html\"]], etfModelName())", "hmRun(\"write_export_file\", {path, text: etfWebHtml(etfSolids(), etfModelName())})" })
                Check(v.Contains(part, StringComparison.Ordinal), "the Export forms lack " + part);
            // The web page is written inside the Viewer's own script: its script end is escaped, and its names are its own.
            var web = v[v.IndexOf("function etfWebHtml(", StringComparison.Ordinal)..v.IndexOf("// ==== etf block: Export > CIS/2", StringComparison.Ordinal)];
            Check(web.Contains("<\\/script><\\/body><\\/html>", StringComparison.Ordinal) && !web.Contains("</script>", StringComparison.Ordinal) && !web.Contains("</body>", StringComparison.Ordinal), "the web page's script or body end would end the Viewer's own");
        });

        yield return ("ETABS File > Export > Database Tables: the Load Patterns pick and Selection Only keep only their rows, in the text and in Excel", () =>
        {
            var folder = Folder();
            try
            {
                var link = new OfflineEtabs(Templates.ConcreteFrame("Frame", [6, 5], [4], 2, 3.2));
                var all = CsiProMax.CsiTables.ModelTables.Export(link.Model);
                var loads = all.Where(t => t.Field("LoadPattern") >= 0 && t.Rows.Count > 0).ToList();
                Check(loads.Count > 0, "the model has no loads to filter");
                var pattern = loads[0].Rows[0][loads[0].Field("LoadPattern")];
                var txt = Path.Combine(folder, "p.txt");
                var r = Run(link, "export_tables_file", new { path = txt, format = "text", tables = new[] { CsiProMax.CsiTables.ModelTables.Patterns, loads[0].Name }, load_patterns = new[] { pattern } });
                var back = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(txt));
                var rows = r["tables"]!.AsArray().ToDictionary(t => t!["name"]!.GetValue<string>(), t => t!["rows"]!.GetValue<int>());
                Check(rows[CsiProMax.CsiTables.ModelTables.Patterns] == 1, "Load Pattern Definitions kept " + rows[CsiProMax.CsiTables.ModelTables.Patterns] + " rows, not the one picked");
                Check(rows[loads[0].Name] == loads[0].Rows.Count(x => x[loads[0].Field("LoadPattern")] == pattern), loads[0].Name + " kept rows of other patterns");
                Check(back.Count == 2, "the text file holds " + back.Count + " tables");
                // Selection Only: one beam, its connectivity and its two points; the definitions whole.
                var assign = link.Model.LineAssigns[0];
                var xml = Path.Combine(folder, "s.xml");
                var s = Run(link, "export_tables_file", new { path = xml, format = "xml", tables = new[] { CsiProMax.CsiTables.ModelTables.Stories, CsiProMax.CsiTables.ModelTables.Points, CsiProMax.CsiTables.ModelTables.Frames, CsiProMax.CsiTables.ModelTables.FrameSections }, objects = new[] { assign.Label + "@" + assign.Story } });
                var got = s["tables"]!.AsArray().ToDictionary(t => t!["name"]!.GetValue<string>(), t => t!["rows"]!.GetValue<int>());
                var frame = all.First(t => t.Name == CsiProMax.CsiTables.ModelTables.Frames);
                var line = frame.Rows.First(r => r[frame.Field("Label")] == assign.Label);
                var ends = new[] { line[frame.Field("PointI")], line[frame.Field("PointJ")] }.Distinct().Count(); // a column's two ends are one point label
                Check(got[CsiProMax.CsiTables.ModelTables.FrameSections] == 1 && got[CsiProMax.CsiTables.ModelTables.Frames] == 1 && got[CsiProMax.CsiTables.ModelTables.Points] == ends, "Selection Only kept " + s["tables"]!.ToJsonString());
                Check(got[CsiProMax.CsiTables.ModelTables.Stories] == all.First(t => t.Name == CsiProMax.CsiTables.ModelTables.Stories).Rows.Count, "Selection Only cut the story definitions");
                // Excel: the same pick through export_tables_excel.
                var x = (JsonObject)TableTools.All.Single(t => t.Name == "export_tables_excel").Run(JsonDocument.Parse(JsonSerializer.Serialize(new { name = "x", folder, tables = new[] { loads[0].Name }, load_patterns = new[] { pattern } })).RootElement, link);
                var sheet = TableTools.Read(x["saved"]!.GetValue<string>()).Single(t => t.Name == loads[0].Name);
                Check(sheet.Rows.Count == rows[loads[0].Name] && sheet.Rows.All(row => row[sheet.Field("LoadPattern")] == pattern), "the workbook kept rows of other patterns");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        yield return ("ETABS File > Export geometry: only the export file types are written", () =>
        {
            var folder = Folder();
            try
            {
                var link = new OfflineEtabs();
                var ok = Path.Combine(folder, "m.ifc");
                Run(link, "write_export_file", new { path = ok, text = "ISO-10303-21;" });
                Check(File.ReadAllText(ok) == "ISO-10303-21;", "the IFC file was not written as given");
                var refused = false;
                try { Run(link, "write_export_file", new { path = Path.Combine(folder, "m.exe"), text = "x" }); }
                catch (ToolInputException) { refused = true; }
                Check(refused && !File.Exists(Path.Combine(folder, "m.exe")), "a .exe was written");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
    }
}
