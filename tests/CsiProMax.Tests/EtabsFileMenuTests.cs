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

        // Checklist 4.17 (2026-12-31): the two parts of ETABS's template forms that were greyed or did nothing.
        yield return ("etabs templates: Add P/T lays tendons on every floor, in a new model and in one in kip and ft", () =>
        {
            object Grids(string first, int n, double step) => Enumerable.Range(0, n).Select(i => new { label = first == "A" ? ((char)('A' + i)).ToString() : (i + 1).ToString(), at = i * step }).ToArray();
            var stories = new[] { new { name = "Story1", height = 3.0 }, new { name = "Story2", height = 3.0 } };
            var quick = new { slab_thickness = 0.25, column_size = 0.4, add_pt = true, pt_a_layout = "Banded", pt_b_layout = "Distributed", pt_b_spacing = 1.0 };
            var link = new OfflineEtabs();
            Modeler(link, "new_model", new { title = "P", template = "flat_slab", x_grids = Grids("A", 3, 8), y_grids = Grids("1", 3, 8), story_data = stories, quick });
            var all = SlabDefs.Tendons(link.Model);
            foreach (var s in new[] { "Story1", "Story2" }) Check(all.Count(t => t.Story == s && t.Layer == "A") == 15 && all.Count(t => t.Story == s && t.Layer == "B") == 16, $"{s} has not its five tendons a band and one a metre");
            Check(all.Select(t => t.Name).Distinct().Count() == all.Count, "two tendons have one name");
            // As the program's own Quick Tendon Layout placed them (Q1, 2026-12-31): 304.8 mm apart for a band of 1524, jacked at the end.
            var band = all.Where(t => t.Story == "Story1" && t.Layer == "A" && Math.Abs(t.Plan[0][1] - 8) < 1).Select(t => Math.Round(t.Plan[0][1] - 8, 4)).Order().ToList();
            Check(band.SequenceEqual([-0.6096, -0.3048, 0, 0.3048, 0.6096]) && all.TrueForAll(t => t.Jack!.End == "J" && t.Spans.All(s => s.Type == "Parabola" && s.A == 0 && s.B == 0)), "the band is " + string.Join(", ", band));
            var back = SlabDefs.Tendons(CsiProMax.E2k.E2kReader.Read(CsiProMax.E2k.E2kWriter.Write(link.Model)));
            Check(back.Count == all.Count && back.Sum(t => t.Strands) == all.Sum(t => t.Strands), "the tendons do not come back from the .e2k");

            // Edit > Add to Model from Template, on a model in kip and ft: the same slab gets the same strands and depths.
            var plain = new OfflineEtabs();
            Modeler(plain, "new_model", new { title = "Q", template = "flat_slab", x_grids = Grids("A", 3, 8), y_grids = Grids("1", 3, 8), story_data = stories, quick = new { slab_thickness = 0.25, column_size = 0.4 } });
            var us = ModelUnits.Convert(plain.Model, new CsiProMax.Model.Units { Force = "kip", Length = "ft", Temperature = "F" });
            QuickTemplates.AddTo(us, new QuickTemplate { Kind = "flat_slab", Use = { ["slab"] = "Slab1", ["column"] = "ConcCol" }, Tendons = new(new("Banded", 0.9144, 1.524), new("Distributed", 1, 1.524), "Parabola", 860, 1900, 0.8, 0.000098709, 1489269, 186159, 93079, 0.0254, 0.0254) },
                ["Story2"], [.. us.Grids.Where(g => g.Direction == "X").Select(g => g.Coordinate)], [.. us.Grids.Where(g => g.Direction == "Y").Select(g => g.Coordinate)]);
            var (mine, first) = (SlabDefs.Tendons(us), all.Where(t => t.Story == "Story2").ToList());
            Check(mine.Count == first.Count && mine.Sum(t => t.Strands) == first.Sum(t => t.Strands), $"in kip and ft it is {mine.Count} tendons of {mine.Sum(t => t.Strands)} strands, not {first.Count} of {first.Sum(t => t.Strands)}");
            Check(Math.Abs(mine[0].Spans[0].ZL * 0.3048 - first[0].Spans[0].ZL) < 1e-6 && Math.Abs(mine[0].Spans[0].ZC * 0.3048 - first[0].Spans[0].ZC) < 1e-6 && Math.Abs(mine[0].Jack!.Stress * 4.4482216152605 / (0.3048 * 0.3048) / 1489269 - 1) < 1e-6, "the depths or the jacking stress are not in the model's units");
        });

        yield return ("etabs templates: Special Moment Beams give the moment frames' beams the type picked, and the standard connection with none", () =>
        {
            object Grids(string first, int n) => Enumerable.Range(0, n).Select(i => new { label = first == "A" ? ((char)('A' + i)).ToString() : (i + 1).ToString(), at = i * 8.0 }).ToArray();
            JsonNode New(OfflineEtabs link, object quick) => Modeler(link, "new_model", new { title = "D", template = "steel_deck", x_grids = Grids("A", 3), y_grids = Grids("1", 3), story_data = new[] { new { name = "Story1", height = 3.0 } }, quick });
            var link = new OfflineEtabs();
            New(link, new { moment_frame = "perimeter", special_moment_beams = true, moment_beam_type = new { Type = "Reduced Beam Section", ConnLoc = "I-End Only", RBSOption = "Program Default" } });
            const string T = MomentBeam.Table;
            var with = link.Model.LineAssigns.Where(a => AssignTables.Row(a, T).Count > 0).ToList();
            Check(with.Count == 8 && with.All(a => a.Section == "A-LatBm" && AssignTables.Row(a, T)["RBSOption"] == "Program Default"), $"{with.Count} beams have the type, not the 8 of the perimeter's moment frames");
            var plain = new OfflineEtabs(); New(plain, new { moment_frame = "perimeter", special_moment_beams = true });
            Check(plain.Model.LineAssigns.Count > 0 && plain.Model.LineAssigns.All(a => MomentBeam.Of(a) is null), "a type nobody picked");
            foreach (var (quick, said) in new (object, string)[] { (new { special_moment_beams = true, moment_frame = "none", moment_beam_type = new { Type = "SidePlate" } }, "None") })
            {
                var no = ""; try { New(new OfflineEtabs(), quick); } catch (Exception e) { no = e.Message; }
                Check(no.Contains(said, StringComparison.Ordinal), "not refused: " + said);
            }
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
                "\"Project Information...\"", "\"Comments and Log...\", \"m:etf:log\", \"Shift+Ctrl+C\"", "\"Show Input/Output Text Files...\", \"m:etf:io\", \"Shift+Ctrl+F\"", "\"Exit\", \"m:etf:exit\"" };
            // ETABS has no Engine Extras: the Engine's own file items are in Engine Commands (Ctrl+Alt+E; Ahmed 2026-12-15).
            Check(!menu.Contains("Engine Extras", StringComparison.Ordinal) && menu.Contains("etnStash(\"File\", [[\"Model for ETABS (change)...\", \"m:program\"], [\"Results from a Review Pack (.cpmx)...\", \"eng:import\"], [\"SAP2000 .s2k Text File...\", \"m:s2k\"]]);", StringComparison.Ordinal),
                "the File menu still has Engine Extras, or its items left the Engine");
            var last = -1;
            foreach (var item in order)
            {
                // Searched after the item before it: Import and Export share names (ETABS .e2k Text File...).
                var i = menu.IndexOf(item, last + 1, StringComparison.Ordinal);
                Check(i > last, item + (menu.Contains(item, StringComparison.Ordinal) ? " is out of ETABS's order" : " is not in the File menu"));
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
            Check(v.Contains("dialog(progLabel(program), `<p style=\"margin:4px 8px 2px\">${esc(etfModelName())} has changed.</p><p style=\"margin:2px 8px 10px\">Save current changes?</p>`", StringComparison.Ordinal) &&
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

        // SAP2000 26.3's File > Export > SAP2000 .s2k Text File (pictured 2026-12-17): its Choose Tables form writes the
        // tables picked as an .s2k, in the same CSI table text, and they read back row for row.
        yield return ("SAP2000 File > Export > .s2k Text File: the tables picked are written to an .s2k and read back", () =>
        {
            var folder = Folder();
            try
            {
                var link = new OfflineEtabs(Templates.ConcreteFrame("Frame", [6], [4], 1, 3));
                var all = Run(link, "export_tables_file", new { path = Path.Combine(folder, "all.s2k"), format = "s2k" });
                var two = all["tables"]!.AsArray().Take(2).Select(t => t!["name"]!.GetValue<string>()).ToArray();
                var path = Path.Combine(folder, "picked.s2k");
                var r = Run(link, "export_tables_file", new { path, format = "s2k", tables = two });
                Check(r["saved"]!.GetValue<string>() == path && File.Exists(path), "the .s2k was not written where picked: " + r["saved"]);
                var back = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(path));
                Check(back.Keys.SequenceEqual(two, StringComparer.OrdinalIgnoreCase), "the .s2k holds " + string.Join(", ", back.Keys) + ", not " + string.Join(", ", two));
                Check(back.Values.Sum(t => t.Count) == r["tables"]!.AsArray().Sum(t => t!["rows"]!.GetValue<int>()), "the .s2k does not hold every row of the tables picked");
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
                "args.load_patterns = ", "args.objects = [...engineSelected(), ...selJ]", "submit(d, \"export_tables_file\", {...args, path, format: \"access\"}, said)",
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
            Check(host.Contains("OfType<MainWindow>().FirstOrDefault(x => x.HasModelView)", StringComparison.Ordinal), "the Engine's main window is not found for its picture (F99, 2027-01-02)");
            // Alt+F4 after a click in a view showed the undeformed shape and kept the window (F101, 2027-01-02).
            Check(v.Contains("e.key !== \"F4\" || !e.altKey", StringComparison.Ordinal) && v.Contains("k === \"F4\" && !e.altKey", StringComparison.Ordinal), "Alt+F4 does not close the Engine");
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

        yield return ("File > Create Video: greyed until there are displacements, one AVI written in parts, and the view's picture has the model in it (Ahmed 2026-12-31)", () =>
        {
            var v = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(v.Split("[\"Create Video...\", \"m:etf:video\", \"\", !resCan(\"deformed\")]").Length == 2, "Create Video is not in ETABS's File menu, greyed without displacements");
            // SAP2000's has two of them, one over a case's steps and one that swings the shape in view (create-video-menu, 2027-01-01).
            Check(v.Contains("[\"Create Multi-step Animation Video...\", \"m:etf:videoM\", \"\", !sapVideoCases().length], [\"Create Cyclic Animation Video...\", \"m:etf:videoC\", \"\", !swings()]", StringComparison.Ordinal), "SAP2000's File menu has not its two videos, greyed with nothing to film");
            Check(v.Contains("etfAvi(frames, all, h, o.fps)", StringComparison.Ordinal) && v.Contains("Plot beside the Model", StringComparison.Ordinal), "no plot beside the model");
            Check(v.Contains("if (a === \"video\") return etfVideo();", StringComparison.Ordinal) && v.Contains("append: i > 0", StringComparison.Ordinal), "the form does not open, or a long film goes in one message");
            var picture = v[v.IndexOf("function etfPaneCanvas(", StringComparison.Ordinal)..];
            Check(picture[..picture.IndexOf("\n}", StringComparison.Ordinal)].Contains("g.drawImage(glc,", StringComparison.Ordinal), "the picture of a docked view has no model in it");
            var folder = Folder();
            try
            {
                var link = new OfflineEtabs();
                var avi = Path.Combine(folder, "m.avi");
                Run(link, "write_picture_file", new { path = avi, base64 = Convert.ToBase64String([1, 2, 3]) });
                Run(link, "write_picture_file", new { path = avi, base64 = Convert.ToBase64String([4, 5]), append = true });
                Check(File.ReadAllBytes(avi).SequenceEqual(new byte[] { 1, 2, 3, 4, 5 }), "the parts are not one after the other");
                Run(link, "write_picture_file", new { path = avi, base64 = Convert.ToBase64String([9]), append = false });
                Check(File.ReadAllBytes(avi).SequenceEqual(new byte[] { 9 }), "a new video does not take the old one's place");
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
            // The text file carries the six fields it has words for on its own line, in ETABS 23.2's order (E8-1, 2026-12-14).
            var text = CsiProMax.E2k.E2kWriter.Write(link.Model);
            Check(text.Contains("PROJECTINFO  CLIENTNAME  \"Client A\"  PROJECTNAME  \"Tower 1\"  COMPANYNAME  \"ACME \"\"Ltd\"\"\"  ENGINEER  \"E. One\"  MODELNAME  \"M-01\"  MODELDESCRIPTION  \"Trial\"", StringComparison.Ordinal), "the .e2k line: " + text.Split('\n').FirstOrDefault(l => l.Contains("PROJECTINFO")));
            var back = CsiProMax.E2k.E2kReader.Read(text);
            var info = ProjectInformation.Read(back);
            Check(info["CompanyName"] == "ACME \"Ltd\"" && info["ModelName"] == "M-01" && info["ClientName"] == "Client A" && info["ModelDesc"] == "Trial", "the .e2k read back gives " + info["CompanyName"] + " / " + info["ModelName"]);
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
