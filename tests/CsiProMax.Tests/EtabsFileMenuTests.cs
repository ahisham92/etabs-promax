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

    }
}
