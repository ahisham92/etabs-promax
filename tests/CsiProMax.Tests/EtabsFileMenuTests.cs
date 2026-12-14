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

    public static IEnumerable<(string Name, Action Body)> All()
    {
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
