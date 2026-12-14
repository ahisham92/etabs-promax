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
            foreach (var tip in new[] { "title=\"Print...\"", "title=\"Printer Setup...\"", "title=\"Page Setup...\"", "title=\"Add Image\"", ">Preview...</button>", "<b>Drawing Scale</b>", "<b style=\"margin-left:10px\">Zoom</b>" })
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

        // ---- File > Capture Picture, Project Information, Comments and Log, Show Input/Output Text Files and Print
        // Graphics, as pictured on Ahmed's PC (ETABS 23.2, field/reference-forms/etabs/File, 2026-11-28) ----

        yield return ("ETABS File > Capture Picture: each item's save box, its title, types and default as pictured (BL-BQ)", () =>
        {
            var v = Viewer();
            var types = new[] { "Bitmap Files (*.bmp,*.dib)", "JPEG (*.jpg,*.jpeg,*.jpe,*.jfif)", "GIF (*.gif)", "TIFF (*.tif,*.tiff)", "PNG (*.png)",
                "All Picture Files (*.bmp;*.dib;*.jpg;*.jpeg;*.jpe;*.jfif;gif;*.tif;*.tiff;*.png)", "All Files (*.*)" };
            var at = v.IndexOf("const etfPicTypes = ", StringComparison.Ordinal);
            Check(at > 0, "no picture types");
            var last = at;
            foreach (var t in types) { var i = v.IndexOf("[\"" + t + "\"", last, StringComparison.Ordinal); Check(i > last, "Save Picture As lacks or misorders " + t); last = i; }
            Check(v.Contains("pic: [\"Save Picture As\", etfPicTypes, \"bmp\", 6]", StringComparison.Ordinal), "Save Picture As does not show All Picture Files first with the model's name .bmp");
            Check(v.Contains("emf: [\"Save Enhanced Metafile As\", [[\"Enhanced Metafile Files (*.emf)\", \"*.emf\"]], \"emf\", 1]", StringComparison.Ordinal), "the Enhanced Metafile box (BO)");
            Check(v.Contains("dxf: [\"Save AutoCAD .DXF/DWG File As\", [[\"AutoCAD .DXF Files (*.DXF)\", \"*.DXF\"]], \"DXF\", 1]", StringComparison.Ordinal), "the DXF/DWG box (BP)");
            Check(v.Contains("pdf: [\"Save PDF File As\", [[\"PDF Files (*.PDF)\", \"*.PDF\"]], \"PDF\", 1]", StringComparison.Ordinal), "the PDF box (BQ)");
            foreach (var item in new[] { "\"Main Window...\", \"m:etf:c:main\", \"Shift+Ctrl+6\"", "\"Current Window w/ Titlebar...\", \"m:etf:c:win\", \"Shift+Ctrl+7\"", "\"Current Window w/o Titlebar...\", \"m:etf:c:winNo\", \"Shift+Ctrl+8\"",
                "\"Current Window as Enhanced Metafile...\", \"m:etf:c:emf\", \"Shift+Ctrl+9\"", "\"Current Window as DXF/DWG...\", \"m:etf:c:dxf\"" })
                Check(v.Contains(item, StringComparison.Ordinal), "the Capture Picture menu lacks " + item);
            Check(!v.Contains("File > Capture Picture: this ETABS form is not in the Engine yet", StringComparison.Ordinal), "Capture Picture is still a stub");
            Check(v.Contains("hmRun(\"write_picture_file\"", StringComparison.Ordinal) && v.Contains("fetch(\"capture\"", StringComparison.Ordinal), "the picture is not written, or the screen is not asked of the Engine's window");
            var host = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Panel", "Host", "ModelView.cs"));
            Check(host.Contains("path == \"capture\" ? CaptureAsync(body)", StringComparison.Ordinal) && host.Contains("OperatingSystem.IsWindows()", StringComparison.Ordinal), "the Engine's window takes no screen picture, or not only on Windows");
        });

        yield return ("ETABS File > Capture Picture: write_picture_file writes the picture's bytes, and only picture types", () =>
        {
            var folder = Folder();
            try
            {
                var link = new OfflineEtabs();
                var bytes = new byte[] { 66, 77, 1, 2, 3, 0, 255 };
                var bmp = Path.Combine(folder, "m.bmp");
                var r = Run(link, "write_picture_file", new { path = bmp, base64 = "data:image/bmp;base64," + Convert.ToBase64String(bytes) });
                Check(File.ReadAllBytes(bmp).SequenceEqual(bytes) && r["bytes"]!.GetValue<int>() == bytes.Length, "the .bmp is not the bytes given");
                var dxf = Path.Combine(folder, "m.DXF");
                Run(link, "write_picture_file", new { path = dxf, text = "0\r\nEOF\r\n" });
                Check(File.ReadAllText(dxf) == "0\r\nEOF\r\n", "the .DXF was not written as given");
                var refused = false;
                try { Run(link, "write_picture_file", new { path = Path.Combine(folder, "m.exe"), base64 = "AA==" }); }
                catch (ToolInputException) { refused = true; }
                Check(refused && !File.Exists(Path.Combine(folder, "m.exe")), "a .exe was written");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        yield return ("ETABS File > Project Information: the form's rows, groups, stars and buttons as pictured (30-32)", () =>
        {
            var labels = ProjectInformation.Fields.Select(f => f.Group + "|" + f.Label).ToArray();
            var pictured = new[] { "Project Information|Client Name", "Project Information|Project Name*", "Project Information|Project Number", "Company Information|Company Name",
                "Company Information|Company Logo", "Company Information|Engineer", "Company Information|Checker", "Company Information|Supervisor", "Model Information|Model GUID",
                "Model Information|Model Name*", "Model Information|Model Description", "Model Information|Revision Number*", "Model Information|Issue Number" };
            Check(labels.SequenceEqual(pictured), "the rows are " + string.Join(", ", labels));
            var v = Viewer();
            Check(v.Contains("dialog(\"Project Information\"", StringComparison.Ordinal) && v.Contains("* &nbsp;Item is used on Report cover page", StringComparison.Ordinal)
                && v.Contains("[[\"OK\", f => {", StringComparison.Ordinal) && v.Contains("q(d, \".df\").style.justifyContent = \"center\"", StringComparison.Ordinal), "the form's note or its OK, Cancel in the middle");
            Check(v.Contains("const etfLogoTypes = \"All Graphic Files (*.bmp);(*.emf);(*.gif);(*.jpg);(*.wmf)|*.bmp;*.emf;*.gif;*.jpg;*.wmf|Bitmap (*.bmp)|*.bmp|Enhanced Metafile (*.emf)|*.emf|GIF (*.gif)|*.gif|JPEG (*.jpg)|*.jpg|Windows Metafile (*.wmf)|*.wmf|All files (*.*)|*.*\"", StringComparison.Ordinal)
                && v.Contains("title: \"Company Logo\"", StringComparison.Ordinal), "the Company Logo chooser's title or types (31, 32)");
            Check(!v.Contains("File > Project Information: this ETABS form is not in the Engine yet", StringComparison.Ordinal), "Project Information is still a stub");
        });

        yield return ("ETABS File > Project Information: written, saved as .e2k and read back the same (round trip)", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Frame", [6], [4], 1, 3));
            var fields = new Dictionary<string, string> { ["Client Name"] = "Client A", ["ProjectName"] = "Tower 1", ["CompanyName"] = "ACME \"Ltd\"", ["ModelName"] = "M-01",
                ["Engineer"] = "E. One", ["RevisionNum"] = "3", ["ModelDesc"] = "Trial" };
            Run(link, "set_project_information", new { fields });
            var read = Run(link, "project_information", new { })["fields"]!.AsArray().ToDictionary(f => f!["key"]!.GetValue<string>(), f => f!["value"]!.GetValue<string>());
            foreach (var (k, want) in new[] { ("ClientName", "Client A"), ("ProjectName", "Tower 1"), ("CompanyName", "ACME \"Ltd\""), ("ModelName", "M-01"), ("Engineer", "E. One"), ("RevisionNum", "3"), ("ModelDesc", "Trial"), ("Checker", "") })
                Check(read[k] == want, $"{k} reads back '{read[k]}', not '{want}'");
            // The text file carries Company Name and Model Name on its own line, as the program writes it.
            var text = CsiProMax.E2k.E2kWriter.Write(link.Model);
            Check(text.Contains("PROJECTINFO  COMPANYNAME  \"ACME \"\"Ltd\"\"\"  MODELNAME  \"M-01\"", StringComparison.Ordinal), "the .e2k line: " + text.Split('\n').FirstOrDefault(l => l.Contains("PROJECTINFO")));
            var back = CsiProMax.E2k.E2kReader.Read(text);
            var info = ProjectInformation.Read(back);
            Check(info["CompanyName"] == "ACME \"Ltd\"" && info["ModelName"] == "M-01", "the .e2k read back gives " + info["CompanyName"] + " / " + info["ModelName"]);
            // The rest goes with the Engine's own model file and into the program's Project Information table.
            var again = ProjectInformation.Read(ModelFile.FromJson(ModelFile.ToJson(link.Model)));
            Check(again["ClientName"] == "Client A" && again["RevisionNum"] == "3" && again["ModelDesc"] == "Trial", "the Engine's model file loses the fields the .e2k has no word for");
            var row = CsiProMax.CsiTables.EtabsTableRows.Of(link.Model)["Project Information"].Single();
            Check(row["ClientName"] == "Client A" && row["CompanyName"] == "ACME \"Ltd\"" && row["ProjectName"] == "Tower 1" && row["RevisionNum"] == "3", "the program's table row: " + string.Join(", ", row.Select(kv => kv.Key + "=" + kv.Value)));
            Check(link.Model.Carried is { } c && c.Program == "etabs" && c.Keys["Project Information"] == "", "the row is not carried into the program by merging");
            var refused = false;
            try { Run(link, "set_project_information", new { fields = new Dictionary<string, string> { ["Colour"] = "x" } }); }
            catch (ToolInputException) { refused = true; }
            Check(refused, "a field the form has not was taken");
        });

        yield return ("ETABS File > Comments and Log: the Log window, written and read back through the .e2k (round trip, picture 33)", () =>
        {
            var v = Viewer();
            Check(v.Contains("dialog(\"Log\"", StringComparison.Ordinal) && v.Contains("hmRun(\"set_comments_and_log\"", StringComparison.Ordinal), "the Log window or its saving");
            Check(!v.Contains("File > Comments and Log: this ETABS form is not in the Engine yet", StringComparison.Ordinal), "Comments and Log is still a stub");
            var link = new OfflineEtabs(Templates.ConcreteFrame("Frame", [6], [4], 1, 3));
            var log = "ETABS Plus 23.2.0 File saved as C:\\Temp\\m.EDB at 11/27/2026 9:43:00 PM\r\nChecked by A. B. on 2026-12-14";
            Run(link, "set_comments_and_log", new { text = log });
            var text = CsiProMax.E2k.E2kWriter.Write(link.Model);
            Check(text.TrimEnd().EndsWith("$ END OF MODEL FILE", StringComparison.Ordinal) && text.Contains("$ LOG\r\n  STARTCOMMENTS\r\nETABS Plus 23.2.0 File saved as", StringComparison.Ordinal), "the .e2k's LOG: " + text[^300..]);
            var read = CsiProMax.E2k.E2kReader.Read(text);
            var back = ProjectInformation.Log(read);
            Check(back == log, "the log reads back as: " + back);
            // The section reads back line for line as it was kept (edit_model_text compares the sections it did not edit).
            Check(read.Passthrough.Single(x => x.Heading == "LOG").Lines.SequenceEqual(link.Model.Passthrough.Single(x => x.Heading == "LOG").Lines), "the LOG section reads back changed");
            Check(Run(link, "project_information", new { })["log"]!.GetValue<string>() == log, "project_information does not give the log");
            var refused = false;
            try { Run(link, "set_comments_and_log", new { text = "ok\n$ STORIES" }); }
            catch (ToolInputException) { refused = true; }
            Check(refused && ProjectInformation.Log(link.Model) == log, "a line the text file reads as a heading was taken");
        });

        yield return ("ETABS File > Show Input/Output Text Files: the Display Text File chooser as pictured (34, 35), and the file shown", () =>
        {
            var v = Viewer();
            Check(v.Contains("hostPick({kind: \"open\", title: \"Display Text File\", filter: \"DXF Files (*.DXF)|*.DXF\", folder, name})", StringComparison.Ordinal)
                && v.Contains("const name = etfModelName() + \".$et\"", StringComparison.Ordinal), "the chooser's title, its one type or the model's .$et name");
            Check(!v.Contains("File > Show Input/Output Text Files: this ETABS form is not in the Engine yet", StringComparison.Ordinal), "Show Input/Output is still a stub");
            var folder = Folder();
            try
            {
                Directory.CreateDirectory(folder);
                var et = Path.Combine(folder, "m.$et");
                File.WriteAllText(et, "$ PROGRAM INFORMATION\r\n  PROGRAM  \"ETABS\"\r\n");
                var r = Run(new OfflineEtabs(), "read_text_file", new { path = et });
                Check(r["text"]!.GetValue<string>().Contains("PROGRAM INFORMATION", StringComparison.Ordinal), "the .$et text was not given");
                var bin = Path.Combine(folder, "m.EDB");
                File.WriteAllBytes(bin, [1, 0, 2, 0]);
                var refused = false;
                try { Run(new OfflineEtabs(), "read_text_file", new { path = bin }); }
                catch (ToolInputException) { refused = true; }
                Check(refused, "a binary file was shown as text");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        yield return ("ETABS File > Print Graphics: Zoom list, rulers, toolbar, Page Setup and Print preview as pictured (20-27)", () =>
        {
            var v = Viewer();
            Check(v.Contains("const zooms = [\"500%\", \"200%\", \"100%\", \"75%\", \"50%\", \"25%\", \"10%\"];", StringComparison.Ordinal) && !v.Contains("\"Whole Page\", \"Page Width\"", StringComparison.Ordinal), "the Zoom list is not 500, 200, 100, 75, 50, 25, 10%");
            Check(v.Contains("etfRuler(q(view, \".pgRH\"), k, true); etfRuler(q(view, \".pgRV\"), k, false);", StringComparison.Ordinal), "the page has no rulers");
            var bar = v.IndexOf("<button id=\"pgPrint\"", StringComparison.Ordinal);
            Check(bar > 0, "no toolbar");
            var order = new[] { "id=\"pgPrint\"", "id=\"pgSetup\"", "id=\"pgPage\"", "id=\"pgImg\"", "id=\"pgA\"", "id=\"pgPrev\"", "id=\"pgDxf\"", "id=\"pgScl\"", "id=\"pgZ\"" };
            var last = 0;
            foreach (var o in order) { var i = v.IndexOf(o, bar, StringComparison.Ordinal); Check(i > last, o + " is missing or out of the picture's order"); last = i; }
            Check(v.Contains("q(d, \"#pgSetup\").onclick = () => etfPrinterSetup(redraw);", StringComparison.Ordinal), "Printer Setup still prints at once");
            Check(v.Contains("const etfPage = {paper: \"A4\", landscape: false, margins: {left: 0.96, right: 0.72, top: 0.48, bottom: 0.48}", StringComparison.Ordinal), "Page Setup's defaults are not A4, Portrait, 0.96, 0.72, 0.48, 0.48");
            foreach (var w in new[] { "dialog(\"Page Setup\"", "<legend>Paper</legend>", "<span>Size:</span>", "Source:</span><select id=\"psSrc\" disabled>", "<legend>Orientation</legend>", "> Portrait</label>", "> Landscape</label>",
                "<legend>Margins (inches)</legend>", "<span>Left:</span>", "<span>Right:</span>", "<span>Top:</span>", "<span>Bottom:</span>", "help.textContent = \"Help\"" })
                Check(v.Contains(w, StringComparison.Ordinal), "Page Setup lacks " + w);
            foreach (var w in new[] { "dialog(\"Print preview\"", "id=\"ppPrint\"", "id=\"ppZoom\"", "[1, 2, 3, 4, 6].map(lay)", ">Close</button>", "<span style=\"margin-left:auto\">Page</span><input id=\"ppPage\" type=\"number\"" })
                Check(v.Contains(w, StringComparison.Ordinal), "Print preview lacks " + w);
        });
    }
}
