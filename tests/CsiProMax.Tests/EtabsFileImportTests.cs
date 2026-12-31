using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;

/// <summary>
/// ETABS 23.2's File > Import in the Engine, form by form as pictured on Ahmed's PC, 2026-11-28 (field/reference-forms/
/// etabs/File 40-69b; Ahmed 2026-12-14: identical and wired), and import_tables_file, which the Import Tabular Database
/// form runs: New Model from the tables, and Add to Existing Model by the Import Options' rules.
/// </summary>
static class EtabsFileImportTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static JsonObject Run(ICsiLink link, object args) =>
        (JsonObject)FileImportTools.All.Single(x => x.Name == "import_tables_file").Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);

    static string Folder() { var f = Path.Combine(Path.GetTempPath(), "cpm-import-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(f); return f; }

    static string Block()
    {
        var v = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
        var at = v.IndexOf("// ==== etf block: Import (pictures 01, 40-69b) ====", StringComparison.Ordinal);
        Check(at > 0, "no Import block");
        return v[at..v.IndexOf("// ==== etf block:", at + 10, StringComparison.Ordinal)];
    }

    static StructuralModel Frame() => Templates.ConcreteFrame("Frame", [6, 5], [4], 2, 3.2);

    static string Text(StructuralModel m) => FileMenuTools.Text("t.txt", ModelTables.Export(m).Where(t => t.Rows.Count > 0));

    static string E2k(StructuralModel m)
    {
        var was = E2kWriter.SavedAt;
        E2kWriter.SavedAt = new DateTime(2026, 12, 14, 12, 0, 0);
        try { return E2kWriter.Write(m); } finally { E2kWriter.SavedAt = was; }
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("ETABS File > Import > Database Tables: Import Tabular Database and its four-tab Import Options as pictured (40-45, 2026-11-28)", () =>
        {
            var b = Block();
            foreach (var s in new[] { "dialog(\"Import Tabular Database\"", "<legend>Import Type</legend>", "id=\"itNew\" value=\"new\" checked>New Model</label>", "id=\"itAdd\" value=\"add\">Add to Existing Model</label>",
                         "id=\"itAdv\" style=\"min-width:150px\" disabled>Advanced Options...</button>", "[[\"OK\"", "[\"Cancel\"]], {width: 190}",
                         "dialog(\"Tabular Database Import Options - Add to Existing Model\"",
                         "<button data-pg=\"xf\">Coordinate Transformation</button>", "<button data-pg=\"msg\" class=\"on\">Message Control</button><button data-pg=\"name\">Items with Same Name</button><button data-pg=\"loc\">Items in Same Location</button>",
                         "<legend>Message Control</legend>", "Display error messages", "Display warning messages", "Display informational messages",
                         "<legend>Import Control for Errors</legend>", "Never abort because of excessive errors", "<span>errors</span>", "<legend>Import Control for Warnings</legend>", "Never abort because of excessive warnings", "<span>warnings</span>",
                         "<legend>Items with Same Name in a DB Table</legend>", "Overwrite previous item", "Ignore subsequent items", "<legend>Items with Same Name in Model and Database</legend>",
                         "<legend>Joints and Structural Objects</legend>", "Replace element in model", "Ignore element in DB", "Add DB element to model with new name",
                         "<legend>Other Items</legend>", "Replace item in model", "Ignore item in DB", "Add DB item to model with new name",
                         "<legend>Joints</legend>", "Allow duplicates in the same location", "Replace old one", "Ignore new one", "Ignore new one except merge force loads &amp; masses",
                         "<legend>Structural Objects (Except Links)</legend>", "<legend>Links</legend>",
                         "<legend>Rotation about Global Origin</legend>", "Rotation about Global Z", "Note:&nbsp; Rotation about global origin is applied before<br>coordinate offsets are applied",
                         "<legend>Global Coordinate Offsets</legend>", "Global&nbsp; ${a} Coord Offset", ">Reset Tab Defaults</button>", ">Reset All Defaults</button>" })
                Check(b.Contains(s, StringComparison.Ordinal), "the tabular import forms lack " + s);
            // The defaults pictured: messages all on, abort after 20 errors and 200 warnings, overwrite, new name, ignore, allow, 0.
            Check(b.Contains("showErr: true, showWarn: true, showInfo: true, errAbort: \"after\", errN: \"20\", warnAbort: \"after\", warnN: \"200\"", StringComparison.Ordinal) &&
                  b.Contains("inTable: \"overwrite\", objName: \"rename\", otherName: \"ignore\", jointLoc: \"allow\", objLoc: \"allow\", linkLoc: \"allow\", rot: \"0\", dx: \"0\", dy: \"0\", dz: \"0\"", StringComparison.Ordinal),
                "the Import Options' defaults are not the pictured ones");
            Check(b.Contains("mdb: \"Import ETABS Microsoft Access Database\"", StringComparison.Ordinal) && b.Contains("mdb: [[\"MS Access Files(*.accdb;*.mdb)\", \"*.accdb;*.mdb\"]]", StringComparison.Ordinal), "the Access chooser (46)");
            Check(b.Contains("hmRun(\"import_tables_file\"", StringComparison.Ordinal), "the form does not run import_tables_file");
        });

        yield return ("ETABS File > Import: the .e2k, SAFE, Perform3D, IFC, IGES and STRUDL forms and the choosers as pictured (47-69b, 2026-11-28)", () =>
        {
            var b = Block();
            foreach (var s in new[] {
                         // 47-49: the save box, then Open ETABS Text File.
                         "if (!(await etfSaveFirst())) return;\n  const p = await etiOpen(\"Open ETABS Text File\", [[\"Input files (*.e2k;*.$et)\", \"*.e2k;*.$et\"], [\"All Files (*.*)\", \"*.*\"]]",
                         // 50-55.
                         "dialog(\"Import SAFE Model at Specified Story\"", "SAFE Model File Name (*.FDB)", ">Browse...</button>", "<legend>Tower and Story</legend>", "value=\"Not Applicable\"",
                         "<legend>Global Coordinate Offsets and Orientation (Plan)</legend>", "Global X Coordinate Offset", "Global Y Coordinate Offset", "Rotation about Z", "Note:&nbsp; Rotation about origin is applied before coordinate offsets are applied", ">Import Options...</button>",
                         "dialog(\"Options for SAFE Model Import\"", "\"Materials, and Section Properties\"", "\"Structural and Other Objects\"", "\"On Name Conflict\"", "\"On Location Conflict\"", "<u>Import?</u>",
                         "[\"Material Properties\", \"Deck Sections\"], [\"Frame Sections\", \"Wall Sections\"], [\"Tendon Sections\", \"Reinforcing Bar Sizes\"], [\"Slab Sections\", \"Link/Support Properties\"]",
                         "[\"Beams\", \"Tendons\"], [\"Columns/Braces\", \"Slab Panels\"], [\"Null Lines\", \"Support Lines\"], [\"Slabs/Decks\", \"Design Strips\"], [\"Walls\", \"Slab Rebars\"], [\"Null Areas\", \"\"]",
                         "const two = [\"Ignore Incoming\", \"Overwrite\"]", "[\"Ignore Incoming Loads\", \"Overwrite Existing Loads\", \"Add to Existing Loads\"]", "<legend>Load Patterns/Load Assignments</legend>", "<legend>Grid Systems</legend>", "Import Grids? ${box(\"i:Grids\", false)}",
                         // 56-58.
                         "dialog(\"Open an Existing Structure\"", "<legend>Source for Existing Structures</legend>", ">Recent Structures</label>", "value=\"default\" checked>Default Folder</label>", ">User-Defined Folder</label>",
                         "<legend>Existing Structures Available Under Specified Source/Folder</legend>", "List of Recent Structures", "<th>STRUCTURE Folder</th>", ">Structure Name</th>", "List of Structures in the Folder.", "<th>Name</th>", ">Data</th>",
                         ">Sort by Name</label>", "value=\"date\" checked>Sort by Date</label>",
                         // 60-65.
                         "etiOpen(\"Import EXR File\", [[\"EXR Files (*.exr)\", \"*.exr\"]])", "etiOpen(\"Import DXF/DWG File\", [...dxf, [\"DWG Files (*.DWG)\", \"*.DWG\"]])", "const dxf = [[\"DXF Files (*.DXF)\", \"*.DXF\"]]", "etiOpen(\"Import DXF File\", dxf)",
                         "etiOpen(\"Open CIS/2 STEP File\", [[\"CIS/2 STEP Files (*.STP)\", \"*.STP\"]])", "etiOpen(\"Open Steel Detailing Neutral File\", [[\"Steel Detailing Neutral File (*.sdn)\", \"*.sdn\"]])",
                         // 66-67.
                         "dialog(\"Import IFC File\"", "<legend>IFC File</legend>", "<legend>XML Property File</legend>", "value=\"AISC14.xml\"", "Structural Analysis Entities", "Architectural Coordination Entities",
                         "\"IfcStructuralPointConnections\", \"IfcStructuralCurveMembers\", \"IfcStructuralSurfaceMembers\", \"IfcStructuralPointActions\", \"IfcStructuralLinearActions\", \"IfcStructuralSurfaceActions\"",
                         "\"IfcColumns\", \"IfcBeams\", \"IfcMembers\", \"IfcWalls\", \"IfcSlabs\"", "[[\"Import\", () => etiNot(\"IFC File\"",
                         "dialog(\"IGES Import\"", "IGES File Name", "<legend>IGES Entities List</legend>", "All entities present in file", "Select file for IGES import", "Entities to import",
                         // 68-69b.
                         "dialog(\"STRUDL Input File -\"", ">OK</button><button id=\"stX\" style=\"width:52px\">Cancel</button>", "Press 'Read File...' to start.", ">Read File...</button>", "disabled>Convert Data...</button>",
                         "etiOpen(\"Open Strudl/Staad Input File\", [[\"Strudl Files (*.gti)\", \"*.gti\"], [\"Staad Files (*.std)\", \"*.std\"], [\"Strudl/Staad Input Files (*.gti;*.std)\", \"*.gti;*.std\"], [\"All Files (*.*)\", \"*.*\"]], {index: 3" })
                Check(b.Contains(s, StringComparison.Ordinal), "the Import forms lack " + s);
            foreach (var kind in new[] { "e2k", "xlsx", "mdb", "txt", "xml", "fdb", "p3d", "exr", "dxfPlan", "dxfGrids", "dxfFloor", "dxf3d", "cis2", "sdnf", "ifc", "iges", "std" })
                Check(b.Contains("case \"" + kind + "\"", StringComparison.Ordinal), "etfImport does not take " + kind);
        });

        yield return ("ETABS File > Import: Architectural Plan Import opens after the chooser as pictured (ETABS 23.2 Ultimate, Ahmed's PC 2026-12-14/15)", () =>
        {
            var b = Block();
            foreach (var s in new[] { "if (f) etiArchPlan(f.path);",
                         "dialog(\"Architectural Plan Import\"", "lg(\"CAD Entities Import\")", "Overwrite existing CAD entities", "Add to existing CAD entities", "lg(\"CAD Drawing Units\")",
                         "lg(\"Drawing Origin and Scale\")", "row(\"Global&nbsp; X Ordinate\", \"apX\", 0, U)", "row(\"Rotation\", \"apR\", 0, \"deg\")", "row(\"Scale Factor\", \"apF\", 1, \"\")",
                         "lg(\"Center Line Creation for Beams/Walls\")", "id=\"apC\" checked> Add Center Lines", "row(\"Max. Distance Between Parallel Lines\", \"apMx\", 1, U)", "row(\"Min. Distance Between Parallel Lines\", \"apMn\", 0.01, U)",
                         "const etiDxfUnits = [\"in\", \"ft\", \"mm\", \"cm\", \"m\"];", "opts(etiDxfUnits, \"mm\")",
                         "etiNot(\".DXF/.DWG File of Architectural Plan\"" })
                Check(b.Contains(s, StringComparison.Ordinal), "the DXF import forms lack " + s);
        });

        yield return ("Windows' Open picker starts on the type the page asks for (Strudl/Staad: the third, picture 69b)", () =>
        {
            var filter = "a|*.a|b|*.b|c|*.c;*.d|d|*.*";
            Check(CsiProMax.Host.FilePicker.FilterIndex(JsonNode.Parse($$"""{"filter":"{{filter}}","index":3}""")) == 3, "index 3");
            Check(CsiProMax.Host.FilePicker.FilterIndex(JsonNode.Parse($$"""{"filter":"{{filter}}","index":9}""")) == 1, "an index past the list is 1");
            Check(CsiProMax.Host.FilePicker.FilterIndex(JsonNode.Parse($$"""{"filter":"{{filter}}"}""")) == 1, "no index is 1");
        });

        yield return ("Interactive Database: model_tables gives the tables picked whole, and import_tables_file edit replaces them (a grid line left out is deleted)", () =>
        {
            var m = Frame();
            var link = new OfflineEtabs(Frame());
            var got = (JsonObject)TableTools.All.Single(x => x.Name == "model_tables").Run(JsonDocument.Parse("""{"rows":["Grid Definitions - Grid Lines","Story Definitions"]}""").RootElement, link);
            var tables = got["tables"]!.AsArray();
            Check(tables.Count == 2, $"{tables.Count} tables, not 2");
            var grids = tables.Single(t => t!["name"]!.GetValue<string>() == ModelTables.Grids)!;
            Check(grids["rows"]!.AsArray().Count == m.Grids.Count && grids["fields"]!.AsArray().Count > 0, "the grid lines whole");
            Check(((JsonObject)TableTools.All.Single(x => x.Name == "model_tables").Run(JsonDocument.Parse("{}").RootElement, link))["others"] is JsonArray, "the list names the program's own tables too");
            var t0 = ModelTables.Export(m, [ModelTables.Grids])[0];
            var cut = t0 with { Rows = t0.Rows.Take(t0.Rows.Count - 1).ToList() };
            var text = FileMenuTools.Text("t.txt", [cut]);
            var r = Run(link, new { mode = "edit", data = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(text)), file_name = "Interactive Database Editing.txt" });
            Check(r["mode"]!.GetValue<string>() == "Interactive Database", "mode");
            Check(link.Model.Grids.Count == m.Grids.Count - 1, $"{link.Model.Grids.Count} grid lines, not {m.Grids.Count - 1}");
            Check(link.Model.Lines.Count == m.Lines.Count && link.Model.Stories.Count == m.Stories.Count, "tables not in the file stay as they are");
        });

        foreach (var ext in new[] { ".mdb", ".accdb" })
            yield return ($"import_tables_file: New Model from the tables export_tables_file wrote to an Access {ext} gives the same tables back", () =>
            {
                var m = Frame();
                var folder = Folder();
                try
                {
                    var path = Path.Combine(folder, "tables" + ext);
                    FileMenuTools.All.Single(x => x.Name == "export_tables_file").Run(JsonDocument.Parse(JsonSerializer.Serialize(new { path, format = "access" })).RootElement, new OfflineEtabs(m));
                    var link = new OfflineEtabs(ModelEdit.New("Other"));
                    Run(link, new { path, mode = "new" });
                    string All(StructuralModel x) => Text(x);
                    var (was, now) = (All(m).Split('\n'), All(link.Model).Split('\n'));
                    Check(was.Order(StringComparer.Ordinal).SequenceEqual(now.Order(StringComparer.Ordinal)), $"the tables are not the same: lost {string.Join(" / ", was.Except(now).Take(12))}; new {string.Join(" / ", now.Except(was).Take(12))}");
                }
                finally { Directory.Delete(folder, true); }
            });

        yield return ("ETABS's own tables: loads, groups, cases and functions go to them and come back", () =>
        {
            var m = Frame();
            var (line, story) = (m.LineAssigns[0].Label, m.LineAssigns[0].Story);
            var pattern = m.LoadPatterns[0].Name;
            string Q(string s) => E2kText.Quote(s);
            var text = System.Text.RegularExpressions.Regex.Replace(E2kWriter.Write(m), @"\$ END OF MODEL FILE[\s\S]*", "") + $"""

                $ LOAD CASES
                  LOADCASE "Ritz"  TYPE  "Modal - Ritz"  INITCOND  "PRESET"
                  LOADCASE "Ritz"  ACCEL  "UX"
                  LOADCASE "Ritz"  ACCEL  "UY"
                  LOADCASE "Ritz"  MAXMODES  30  MINMODES  1

                $ AREA SPRING PROPERTIES
                  AREASPRING "Soil"  U1  1250  U2  1250  U3  12500

                $ LINE OBJECT LOADS
                  LINELOAD {Q(line)} {Q(story)} TYPE "UNIFF" DIR "GRAV" LC {Q(pattern)} FVAL 7.5
                  LINELOAD {Q(line)} {Q(story)} TYPE "UNIFM" DIR "2" LC {Q(pattern)} MVAL 1.25

                $ GROUPS
                  GROUP "Picked"
                  GROUP "Picked" LINE {Q(line)} {Q(story)}

                $ END OF MODEL FILE
                """;
            m = E2kReader.Read(text);
            var left = new List<string>();
            var tables = EtabsOwnTables.Of(m, left);
            Check(EtabsOwnTables.Are(tables), "they are ETABS's own tables");
            Check(!EtabsOwnTables.Are(ModelTables.Export(m, null)), "the Engine's own tables are not taken for ETABS's");
            Check(tables.Any(t => t.Name == "Frame Loads Assignments - Distributed"), $"no distributed loads; line objects {string.Join(",", Physical.Frames(m).Take(4).Select(f => f.Label + f.Story))}; {string.Join("|", m.LineLoads.Select(l => string.Join(" ", l.Tokens)))}; {string.Join("|", left)}");
            var loads = tables.Single(t => t.Name == "Frame Loads Assignments - Distributed");
            Check(loads.Rows.Count == 2, $"{loads.Rows.Count} rows of distributed loads, not 2");
            // ETABS refuses a tower without a colour, and with it the stories and grids (CK12, 2026-12-31); lengths go as numbers.
            foreach (var name in new[] { "Tower and Base Story Definitions", "Story Definitions", "Grid Definitions - General" })
                Check(tables.Single(t => t.Name == name) is var own && own.Field("Color") is >= 0 and var colour && own.Rows.All(r => r[colour].Length > 0), name + " has no colour");
            var access = FileMenuTools.ToAccess(tables, "etabs");
            foreach (var (name, field) in new[] { ("Story Definitions", "Height"), ("Tower and Base Story Definitions", "BSElev"), ("Point Bays", "X") })
                Check(access.Single(t => t.Name == name).Columns.Single(c => c.Name == field).Type == JetType.Double, $"{name} {field} is not a number");
            var notes = new List<string>();
            var back = EtabsOwnTables.Read(tables, m.Units, notes);
            string Loads(StructuralModel x) => string.Join("\n", x.LineLoads.Select(l => string.Join(" ", l.Tokens)).Order());
            Check(Loads(back) == Loads(m), Loads(m) + "\nand back\n" + Loads(back));
            var written = System.Text.RegularExpressions.Regex.Replace(E2kWriter.Write(back), " +", " ");
            foreach (var part in new[] { "\"Modal - Ritz\"", "\"UY\"", "\"Picked\"", "AREASPRING \"Soil\" U1 1250 U2 1250 U3 12500" }) Check(written.Contains(part, StringComparison.Ordinal), part + " is lost");
            Check(System.Text.RegularExpressions.Regex.IsMatch(written, $"GROUP\\s+\"Picked\"\\s+LINE\\s+{Q(line)}"), "the group lost its member");
        });

        yield return ("import_tables_file: New Model from the tables in a text file gives the same model back", () =>
        {
            var m = Frame();
            var folder = Folder();
            try
            {
                var path = Path.Combine(folder, "tables.txt");
                File.WriteAllText(path, Text(m));
                var link = new OfflineEtabs(ModelEdit.New("Other"));
                var r = Run(link, new { path, mode = "new" });
                Check(r["mode"]!.GetValue<string>() == "New Model", "mode");
                Check(link.Model.Lines.Count == m.Lines.Count && link.Model.Areas.Count == m.Areas.Count && link.Model.Points.Count == m.Points.Count, $"the new model has {link.Model.Lines.Count} lines, {link.Model.Areas.Count} areas, not {m.Lines.Count}, {m.Areas.Count}");
                Check(link.Model.Stories.Count == m.Stories.Count && Math.Abs(link.Model.Stories[^1].Height - 3.2) < 1e-9, "the stories");
                Check(link.Path.Length == 0, "a new model from tables is untitled");
            }
            finally { Directory.Delete(folder, true); }
        });

        yield return ("import_tables_file: Add to Existing Model with the pictured defaults adds the file's objects under new labels", () =>
        {
            var m = Frame();
            var folder = Folder();
            try
            {
                var path = Path.Combine(folder, "tables.txt");
                File.WriteAllText(path, Text(m));
                var link = new OfflineEtabs(Frame());
                var r = Run(link, new { path, mode = "add" });
                Check(link.Model.Lines.Count == 2 * m.Lines.Count && link.Model.Areas.Count == 2 * m.Areas.Count, $"{link.Model.Lines.Count} lines and {link.Model.Areas.Count} areas, not twice {m.Lines.Count} and {m.Areas.Count}");
                Check(link.Model.Points.Count == 2 * m.Points.Count, "joints in the same place are allowed twice by default");
                Check(link.Model.FrameSections.Count == m.FrameSections.Count && link.Model.Materials.Count == m.Materials.Count && link.Model.LoadPatterns.Count == m.LoadPatterns.Count, "other items with the model's names are ignored by default");
                Check(link.Model.LineAssigns.Count == 2 * m.LineAssigns.Count, "the new frames have their sections on their stories");
                Check(r["notes"]!.AsArray().Any(n => n!.GetValue<string>().Contains("new names", StringComparison.Ordinal)), "the notes say what was done");
            }
            finally { Directory.Delete(folder, true); }
        });

        yield return ("import_tables_file: Add to Existing Model, ignoring what the model has, leaves the model as it was", () =>
        {
            var m = Frame();
            var folder = Folder();
            try
            {
                var path = Path.Combine(folder, "tables.xml");
                File.WriteAllText(path, FileMenuTools.Xml("Frame", ModelTables.Export(m).Where(t => t.Rows.Count > 0)));
                var link = new OfflineEtabs(Frame());
                Run(link, new { path, mode = "add", options = new { objects_same_name = "ignore", other_same_name = "ignore", joints_same_location = "ignore", objects_same_location = "ignore" } });
                Check(E2k(link.Model) == E2k(m), "the model changed");
            }
            finally { Directory.Delete(folder, true); }
        });

        yield return ("import_tables_file: Add to Existing Model moves the file's joints by the rotation, then the offsets, and merges joints in the same place", () =>
        {
            static StructuralModel Even() => Templates.ConcreteFrame("Even", [6, 6], [4], 2, 3.2);
            var m = Even();
            var folder = Folder();
            try
            {
                var path = Path.Combine(folder, "tables.txt");
                File.WriteAllText(path, Text(m));
                var link = new OfflineEtabs(Even());
                // Rotated 180 degrees, then moved back by the frame's size: x 0, 6, 12 lands on 12, 6, 0 and y 0, 4 on 4, 0.
                Run(link, new { path, mode = "add", options = new { rotation_z = 180, dx = 12, dy = 4, joints_same_location = "ignore", objects_same_location = "ignore" } });
                Check(link.Model.Points.Count == m.Points.Count, $"{link.Model.Points.Count} joints, not {m.Points.Count}: the file's joints at the model's places were not merged");
                Check(link.Model.Lines.Count == m.Lines.Count, $"{link.Model.Lines.Count} lines, not {m.Lines.Count}: the file's objects on the model's joints were not ignored");
                var link2 = new OfflineEtabs(Frame());
                Run(link2, new { path, mode = "add", options = new { dx = 100, objects_same_name = "rename" } });
                var xs = link2.Model.Points.Select(p => p.X).ToList();
                Check(xs.Count(x => x >= 100 - 1e-9) == Frame().Points.Count, "the X offset was not applied to the file's joints");
            }
            finally { Directory.Delete(folder, true); }
        });

        yield return ("import_tables_file: a workbook in mm reads in the model's metres, and more warnings than the limit stop it", () =>
        {
            var folder = Folder();
            try
            {
                var mm = ModelUnits.Convert(Frame(), new CsiProMax.Model.Units { Force = "N", Length = "mm", Temperature = "C" });
                var path = Path.Combine(folder, "tables.xlsx");
                TableTools.Write(path, ModelTables.Export(mm));
                var link = new OfflineEtabs(ModelEdit.New("New"));
                Run(link, new { path, mode = "new" });
                Check(Math.Abs(link.Model.Stories[^1].Height - 3.2) < 1e-9, "the story heights did not come in metres: " + link.Model.Stories[^1].Height);
                var before = E2k(link.Model);
                try { Run(link, new { path, mode = "add", options = new { abort_warnings = 1 } }); throw new Exception("the warning limit did not stop the import"); }
                catch (ToolInputException ex) { Check(ex.Message.Contains("nothing was changed", StringComparison.Ordinal), ex.Message); }
                Check(E2k(link.Model) == before, "a stopped import changed the model");
            }
            finally { Directory.Delete(folder, true); }
        });

        yield return ("ModelerCheck: File > Import > Database Tables in Excel runs the pictured form and adds the model's tables to it", () =>
        {
            var c = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Field", "ModelerCheck.cs"));
            var at = c.IndexOf("\"m:etf:i:xlsx\": async () => {", StringComparison.Ordinal);
            Check(at > 0, "no check of its own for m:etf:i:xlsx");
            var body = c[at..c.IndexOf("\"m:xlsxIn\":", at, StringComparison.Ordinal)];
            Check(body.Contains("Import Tabular Database", StringComparison.Ordinal) && body.Contains("#itAdd", StringComparison.Ordinal) && body.Contains(".dlg #iF", StringComparison.Ordinal) && body.Contains("2 * count", StringComparison.Ordinal), "the check does not go through the form and read the frames back");
            Check(c.Contains("\"m:xlsxIn\": async () => {", StringComparison.Ordinal), "the Engine's own Tables from Excel check is gone");
        });
    }
}
