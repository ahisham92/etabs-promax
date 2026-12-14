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

        // File > Create Report, as pictured on Ahmed's PC (field/reference-forms/etabs/File 02, 03, B0-BK, 2026-11-28).
        yield return ("ETABS File > Create Report: the Report Viewer, the Reports tree and its menus, the User Report form, Project Information and the XML contents form as pictured", () =>
        {
            var v = Viewer();
            var at = v.IndexOf("// ==== etf block: Create Report", StringComparison.Ordinal);
            Check(at > 0, "no Create Report block");
            var block = v[at..v.IndexOf("// ==== etf block:", at + 10, StringComparison.Ordinal)];
            void Has(string what, params string[] parts) { foreach (var x in parts) Check(block.Contains(x, StringComparison.Ordinal), what + " lacks " + x); }
            void InOrder(string what, params string[] parts)
            {
                var last = -1;
                foreach (var x in parts) { var i = block.IndexOf(x, last + 1, StringComparison.Ordinal); Check(i > last, what + ": " + x + (i < 0 ? " is missing" : " is out of order")); last = i; }
            }
            // The menu's four items go to their forms (02, 03).
            Has("the Create Report items", "if (kind === \"project\") return etfRShow(etfRList()[0]);", "if (kind === \"summary\") return etfRShow(etfRSummary());", "if (kind === \"user\") return etfRUser();", "if (kind === \"xml\") return etfRXmlIn();");
            // The Report Viewer (B0, B1, BC, BD): its tab, toolbar, Page "1 of N" and the Zoom list.
            Has("the Report Viewer", "tab.textContent = \"Report Viewer\"", "title=\"Go to first page\"", "title=\"Go to previous page\"", "title=\"Go to next page\"", "title=\"Go to last page\"",
                "<span>Page</span>", "title=\"Select Page\"", "${i + 1} of ${built.N}", "<span>Zoom</span>", "title=\"Select Zoom\"", "title=\"Print\"", "title=\"Export Report to Word\"");
            Check(block.Contains("const etfRZooms = [\"10%\", \"25%\", \"50%\", \"75%\", \"100%\", \"150%\", \"200%\", \"400%\", \"Fit Width\", \"Fit Page\"];", StringComparison.Ordinal), "the Zoom list is not BC's");
            Check(block.Contains("zoom: \"Fit Page\"", StringComparison.Ordinal), "the Report Viewer does not open at Fit Page (B0)");
            // The cover and pages (B0, BI, BJ, BK).
            Has("the report pages", "<span>Model File: ${esc(info.MODELNAME || name)}, Revision ${esc(rev)}</span>", "<span>ETABS v23.2.0</span><span>Page ${i + 1} of ${N}</span>",
                "This chapter provides model geometry information, including items such as story levels, point coordinates, and element connectivity.", "`Table ${x.n} - `");
            InOrder("the Summary Report (BI)", "add(\"Structure Data\", \"Story Data\"", "add(\"Loads\", \"Load Patterns\"", "add(\"Loads\", \"Auto Wind Loading\"", "add(\"Loads\", \"Load Cases\"");
            Has("the Summary Report has no contents pages (BI)", "summary: true, toc: false, lof: false, lot: false");
            // The Reports tree and its right-click menus (B2, B3, BE, BH).
            InOrder("the Reports tree (B2)", "leaf(m + \"cover\", \"Cover Page\")", "leaf(m + \"toc\", \"Table of Contents\")", "leaf(m + \"lot\", \"List of Tables\")", "det(\"root\", \"Reports\"");
            Has("the Reports tree's root first lists the Summary Report, then the reports", "const reps = [etfRSummary(), ...etfRList()];");
            InOrder("the Reports root menu (BE)", "[\"Add New User Report...\", () => etfRUser()]", "[\"Add New From XML Contents File...\", () => etfRXmlIn()]");
            InOrder("the Summary Report menu (BH)", "id === \"S\" ? [[\"Show/Refresh Report\"", "null, [\"Print Report...\"", "[\"Export Report to Word...\"", "[\"Create XML Contents File...\"");
            InOrder("a report's menu (B3)", ": [[\"Show/Refresh Report\", () => etfRShow(repOf(id))], [\"Modify Report...\"", "[\"Add Copy of Report...\"", "null,\n          [\"Print Report...\"", "[\"Export Report to Word...\"", "[\"Create XML Contents File...\", () => etfRXmlOut(repOf(id))]]");
            // The User Report form (B4-B9, BA, BF).
            Has("the User Report form", "dialog(\"User Report\"", "etfRNew(next())", "\"User Report \" + i", ">Create</button>", ">Cancel</button>", ">Select/Deselect All</button>",
                "[\"Definitions\", \"Assignments\", \"Output\", \"Design\"].includes(tabNow())");
            InOrder("the User Report tabs", "[[\"General\", general], [\"Definitions\", defs], [\"Assignments\", asg], [\"Output\", out], [\"Design\", des], [\"Named Items\", named]]");
            InOrder("the General tab (BF)", "<legend>Settings</legend>", ">Report Name</span>", "Include Cover Page", "Include Table of Contents", "Include List of Figures", "Include List of Tables", "Modify Cover Page Data...",
                "<legend>Load Patterns</legend>", "<legend>Load Cases</legend>", "<legend>Content Settings</legend>", "Show Selection Only", "Show Only if Used in Model", "Show Numbers Unformatted",
                "<legend>Multi-step Output</legend>", "[\"Envelopes\", \"Step-by-Step\", \"Last Step\"]", "<legend>Load Combinations</legend>", "<legend>Groups</legend>", "<legend>Sort By</legend>", "<legend>Modes</legend>", "All Modes", ">Modes</span>", "<span>to</span>");
            Has("the General tab's defaults (BF)", "cover: true, toc: true, lof: true, lot: true, selOnly: false, used: true, unformatted: false, multi: \"Envelopes\", allModes: true, modeFrom: 1, modeTo: 1, sort: \"Default\"",
                "patterns: \"---{All}---\", cases: \"---{All Except Modal Cases}---\", combos: \"---{All}---\", groups: [\"All\"]",
                "[\"---{All}---\", \"---{None}---\", ...etfRPats()]", "[\"---{All Except Modal Cases}---\", \"---{All}---\", \"---{None}---\", ...etfRCases()]");
            Check(block.Contains("const etfRSorts = [\"Default\", \"Story\", \"Object\", \"Load\"];", StringComparison.Ordinal), "the Sort By list is not BA's");
            // Each tab's boxes and items in the picture's order, with the picture's ticks (1) and greyed items (last 1).
            InOrder("the Definitions tab (B5)", "[\"Structure Data\", [[\"Program Control\", 0,", "[\"Active Degrees of Freedom\", 0,", "[\"Story Data\", 1,", "[\"Grid Systems\", 1,", "[\"Point Coordinates\", 1,", "[\"Point Connectivity\", 0,",
                "[\"Line Connectivity\", 1,", "[\"Area Connectivity\", 1,", "[\"Link Connectivity\", 0, /^link object connectivity/, 1]", "[\"Strip Connectivity\", 0, /^strip object connectivity/, 1]", "[\"Tendon Connectivity\", 0, /^tendon object connectivity/, 1]",
                "[\"Slab Panel Connectivity\", 0,", "[\"Support Line Connectivity\", 0,", "[\"Mass\", 1,", "[\"Groups\", 1,", "[\"Section Cuts\", 0, /^section cut definitions/, 1]", "[\"Revit Unique Ids\", 0,",
                "[\"Properties\", [[\"Materials Summary\", 1,", "[\"Materials Details\", 0,", "[\"Frame Sections Summary\", 1,", "[\"Frame Sections Details\", 0,", "[\"Shell Sections Summary\", 1,", "[\"Shell Sections Details\", 0,",
                "[\"Reinforcement Sizes\", 1,", "[\"Links Summary\", 1,", "[\"Links Details\", 0,", "[\"Tendon Sections\", 1,", "[\"Springs\", 0, /^(point|line|area) spring property/, 1]", "[\"Diaphragms\", 1,",
                "[\"Loads\", [[\"Load Patterns\", 1,", "[\"Load Sets\", 0, /^shell uniform load sets/, 1]", "[\"Auto Wind Loads\", 0,", "[\"Auto Wind Calculations\", 1,", "[\"Auto Seismic Loads\", 0,", "[\"Auto Seismic Calculations\", 1,",
                "[\"Response Spectrum Functions\", 1,", "[\"Time History Functions\", 1,", "[\"Load Cases Summary\", 1,", "[\"Load Cases Details\", 0,", "[\"Load Combinations\", 0, /^load combination definitions/, 1]");
            InOrder("the Assignments tab (B6)", "[\"Joints\", [[\"Summary\", 0,", "[\"Joint Forces\", 1,", "[\"Joint Temperatures\", 0,", "[\"Frames\", [[\"Summary\", 1,", "[\"Frame Sections\", 0,", "[\"Releases\", 0,", "[\"Offsets\", 0,",
                "[\"Insertion Points\", 0,", "[\"Output Stations\", 0,", "[\"Local Axes\", 0,", "[\"Property Modifiers\", 0,", "[\"Piers/Spandrels\", 0,", "[\"Springs\", 0,", "[\"Additional Mass\", 0,", "[\"Mesh Options\", 0,",
                "[\"T/C Limits\", 0,", "[\"Hinges\", 0,", "[\"Hinge Overwrites\", 0,", "[\"Moment Frame Beams\", 0,", "[\"Point Loads\", 0,", "[\"Distributed Loads\", 1,", "[\"Temperature Loads\", 1,",
                "[\"Shells\", [[\"Summary\", 1,", "[\"Shell Sections\", 0,", "[\"Wall Hinges\", 0,", "[\"Mesh Options\", 0,", "[\"Distributed Loads\", 1,", "[\"Thickness Overwrites\", 0,", "[\"Insertion Point\", 0,", "[\"Edge Releases\", 0,",
                "[\"Tendons\", [[\"Tendon Sections\", 0,", "[\"Loads\", 0,", "[\"Losses\", 0,", "[\"Links\", [[\"Summary\", 0,", "[\"Properties\", 0,", "[\"Local Axes\", 0,");
            InOrder("the Output tab (B7)", "[\"Structure\", [[\"Base Reactions\"", "[\"Centers of Rigidity\"", "[\"Diaphragm CM Displacements\"", "[\"Diaphragm Drifts\"", "[\"Diaphragm Accelerations\"", "[\"Section Cut Forces\"", "[\"RS Modal Amplitudes\"",
                "[\"RS Accelerations\"", "[\"Buckling Factors\"", "[\"Energy Envelopes\"", "[\"Walking Vibration\"", "[\"Story\", [[\"Displacements\"", "[\"Drifts\"", "[\"Shears\"", "[\"Stiffness\"", "[\"Accelerations\"", "[\"Max/Avg Drifts\"",
                "[\"Lines\", [[\"Column Forces\"", "[\"Beam Forces\"", "[\"Brace Forces\"", "[\"Pier Forces\"", "[\"Spandrel Forces\"", "[\"Element Joint Forces\"", "[\"Modal\", [[\"Periods/Frequencies\"", "[\"Participating Mass Ratios\"",
                "[\"Participation Factors\"", "[\"Load Participation Ratios\"", "[\"Direction Factors\"", "[\"Points\", [[\"Reactions\"", "[\"Velocities\"", "[\"Panel Zone Forces\"", "[\"Panel Zone Deformations\"",
                "[\"Areas\", [[\"Forces\"", "[\"Stresses\"", "[\"Strains\"", "[\"Layer Stresses\"", "[\"Layer Strains\"", "[\"Links\", [[\"Link Forces\"", "[\"Link Deformations\"", "[\"Hinges\", [[\"Hinge States\"", "[\"Fiber Hinge Fiber States\"",
                "[\"Strips\", [[\"Summary Forces\"", "[\"Enveloping Forces\"", "[\"Forces\"");
            InOrder("the Design tab (B8)", "[[\"Steel Frame\", \"steel frame\", \"PO:EG SG CG\"]", "[\"Composite Beam\", \"composite beam\", \"P:OG EG SG CG\"]", "[\"Composite Column\", \"composite column\", \"P:OG SG CG\"]", "[\"Steel Joist\", \"steel joist\", \"PO:S C\"]",
                "[\"Concrete Frame\", \"concrete frame\", \"PO:EG SG CG\"]", "[\"Shear Wall\"", "\"P:OG SG CG\"]", "[\"Concrete Slab\"", "\"PO:SG DG CG\"]", "[\"Concrete Shell\", \"concrete shell\", \"PO:E CG\"]");
            Has("the Design tab's buttons (B8)", ">Select Piers</button>", ">Select Spandrels</button>", ">Select Groups</button>");
            Check(block.Contains("const etfRNamedBoxes = [\"Story Response Plots\", \"Plot Functions\", \"Named Displays\", \"Response Spectrum Curves\", \"Pushover Curves\", \"Quick Hysteresis Plots\"];", StringComparison.Ordinal), "the Named Items tab is not B9's");
            // Modify Cover Page Data: the Project Information form (BB).
            Has("Project Information (BB)", "dialog(\"Project Information\"", "*&nbsp; Item is used on Report cover page", "[[\"OK\"", "[\"Cancel\"]], {width: 520}");
            InOrder("Project Information's items (BB)", "[\"Project Information\"]", "[\"Client Name\", \"CLIENTNAME\"]", "[\"Project Name*\", \"PROJECTNAME\"]", "[\"Project Number\", \"PROJECTNUMBER\"]", "[\"Company Information\"]",
                "[\"Company Name\", \"COMPANYNAME\"]", "[\"Company Logo\", \"COMPANYLOGO\"]", "[\"Engineer\", \"ENGINEER\"]", "[\"Checker\", \"CHECKER\"]", "[\"Supervisor\", \"SUPERVISOR\"]", "[\"Model Information\"]",
                "[\"Model GUID\", \"MODELGUID\"]", "[\"Model Name*\", \"MODELNAME\"]", "[\"Model Description\", \"MODELDESCRIPTION\"]", "[\"Revision Number*\", \"REVISIONNUMBER\"]", "[\"Issue Number\", \"ISSUENUMBER\"]");
            Has("Project Information is kept in the model's PROJECT INFORMATION", "hmRun(\"edit_model_text\", {section: \"PROJECT INFORMATION\", text}", "hmPost({tool: \"model_text\", args: {section: \"PROJECT INFORMATION\"}})");
            // Report XML Contents File (BG).
            Has("Report XML Contents File (BG)", "dialog(\"Report XML Contents File\"", "<legend>Report Contents File</legend>", "C:\\\\Program Files\\\\Computers and Structures\\\\ETABS 23\\\\\\\\ETABSReportContents", ">Browse...</button>",
                "hmPost({tool: \"read_report_contents\", args: {path}})", "hmRun(\"write_report_file\", {path, format: \"xml\", content: etfRXmlText(r)}", "hmRun(\"write_report_file\", {path, format: \"word\"");
            // The Model Explorer's Reports tab is ETABS's tree for ETABS, its four tabs unchanged.
            Check(v.Contains("${etnOn() ? etfRTree(reports) : reports.map(", StringComparison.Ordinal) && v.Contains("if (etnOn()) etfRWire($(\"tree\"));", StringComparison.Ordinal), "the Reports tree is not in the Model Explorer");
        });

        yield return ("ETABS File > Create Report: Export Report to Word and the XML contents file written and read back", () =>
        {
            var folder = Folder();
            try
            {
                var link = new OfflineEtabs(Templates.ConcreteFrame("Frame", [6], [4], 1, 3));
                var docx = Path.Combine(folder, "Project Report.docx");
                Run(link, "write_report_file", new { path = docx, format = "word", title = "Project Report", subtitle = "Model File: Frame, Revision 0", content = "# 1 Structure Data\n\n## 1.1 Story Data\n\n**Table 1.1 - Story Definitions**\n\n| Story | Height |\n| --- | --- |\n| Story1 | 3 |" });
                using (var zip = System.IO.Compression.ZipFile.OpenRead(docx))
                {
                    var body = new StreamReader(zip.GetEntry("word/document.xml")!.Open()).ReadToEnd();
                    Check(body.Contains("Project Report", StringComparison.Ordinal) && body.Contains("Table 1.1 - Story Definitions", StringComparison.Ordinal) && body.Contains("Story1", StringComparison.Ordinal), "the Word file does not hold the report");
                }
                var xml = Path.Combine(folder, "User Report 1.xml");
                var text = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<ReportContents Name=\"User Report 1\" CoverPage=\"Yes\">\n  <Item Name=\"Definitions/Structure Data/Story Data\" Include=\"Yes\"/>\n</ReportContents>\n";
                Run(link, "write_report_file", new { path = xml, format = "xml", content = text });
                var back = Run(link, "read_report_contents", new { path = xml });
                Check(back["text"]!.GetValue<string>() == text, "the contents file did not read back as written");
                var refused = 0;
                try { Run(link, "write_report_file", new { path = Path.Combine(folder, "x.xml"), format = "xml", content = "<Other/>" }); } catch (ToolInputException) { refused++; }
                File.WriteAllText(Path.Combine(folder, "other.xml"), "<Other/>");
                try { Run(link, "read_report_contents", new { path = Path.Combine(folder, "other.xml") }); } catch (ToolInputException) { refused++; }
                Check(refused == 2 && !File.Exists(Path.Combine(folder, "x.xml")), "a file that is not a report contents file was written or read");
                Check(link.Path.Length == 0, "writing a report changed the open model's file");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        // Round trip of Modify Cover Page Data (BB): the line the page writes goes into the model's PROJECT INFORMATION,
        // reads back through model_text, and stays through the .e2k written and read again.
        yield return ("ETABS File > Create Report > Modify Cover Page Data: the project information written, read back and kept in the .e2k", () =>
        {
            var folder = Folder();
            try
            {
                var link = new OfflineEtabs(Templates.ConcreteFrame("Frame", [6], [4], 1, 3));
                Tool Text(string name) => ModelTextTools.All.Single(x => x.Name == name);
                JsonObject Call(string name, object args) => (JsonObject)Text(name).Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);
                var line = "   PROJECTINFO    CLIENTNAME \"Client A\"    PROJECTNAME \"Tower \"\"B\"\"\"    COMPANYNAME \"xx\"    ENGINEER \"M. A.\"    MODELNAME \"cpm-forms-scratch\"    REVISIONNUMBER \"2\"";
                Call("edit_model_text", new { section = "PROJECT INFORMATION", text = line });
                var read = Call("model_text", new { section = "PROJECT INFORMATION" })["text"]!.GetValue<string>();
                foreach (var part in new[] { "CLIENTNAME \"Client A\"", "PROJECTNAME \"Tower \"\"B\"\"\"", "COMPANYNAME \"xx\"", "ENGINEER \"M. A.\"", "MODELNAME \"cpm-forms-scratch\"", "REVISIONNUMBER \"2\"" })
                    Check(read.Contains(part, StringComparison.Ordinal), "the project information did not read back " + part + ": " + read);
                var e2k = Path.Combine(folder, "m.e2k");
                Run(link, "export_e2k", new { path = e2k });
                var again = CsiProMax.E2k.E2kWriter.Write(OfflineEtabs.Load(e2k));
                Check(again.Contains("PROJECTNAME \"Tower \"\"B\"\"\"", StringComparison.Ordinal) && again.Contains("REVISIONNUMBER \"2\"", StringComparison.Ordinal), "the project information was not kept in the .e2k");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
    }
}
