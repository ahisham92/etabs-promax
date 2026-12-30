using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

/// <summary>
/// ETABS 23.2's File > Export > .DXF/.DWG File (ETABS Drawing Generator and its Layer Names, Object Selection, Elevation
/// Selection and Drawing Setup), IFC File (Create IFC File), CIS/2 STEP File and Steel Detailing Neutral File in the
/// Engine, as pictured on Ahmed's PC (field/reference-forms/etabs/File, pictures 80-99 and A0-AI, 2026-12-14).
/// </summary>
static class EtabsFileExportFormTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Viewer() => File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));

    // The page's code from a function to the next top-level function.
    static string Fn(string v, string name)
    {
        var at = v.IndexOf("function " + name + "(", StringComparison.Ordinal);
        Check(at > 0, "no function " + name);
        var end = v.IndexOf("\nfunction ", at + 10, StringComparison.Ordinal);
        var end2 = v.IndexOf("\nasync function ", at + 10, StringComparison.Ordinal);
        if (end < 0 || (end2 > 0 && end2 < end)) end = end2;
        return v[at..(end > 0 ? end : v.Length)];
    }

    static void InOrder(string text, string what, params string[] items)
    {
        var last = -1;
        foreach (var item in items)
        {
            var i = text.IndexOf(item, last + 1, StringComparison.Ordinal);
            Check(i > last, what + ": " + item + (text.Contains(item, StringComparison.Ordinal) ? " is out of ETABS's order" : " is missing"));
            last = i;
        }
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("ETABS File > Export > .DXF/.DWG: the Drawing Generator as pictured (80-86)", () =>
        {
            var v = Viewer();
            Check(v.Contains("case \"xDxf\": return etfDrawingGenerator();", StringComparison.Ordinal), "File > Export > .DXF/.DWG File does not open the Drawing Generator");
            var f = Fn(v, "etfDrawingGenerator");
            InOrder(f, "Drawing Generator", "dialog(\"ETABS Drawing Generator\"", "<legend>Output DXF/DWG File Name</legend>", ">Browse..</button>", "<legend>Drawing Type</legend>",
                "Layer Names...", "Select Floors and Objects...", "Select Elevations...", "Drawing Options...", "etxButtons(\"Generate DXF/DWG\", \"Close\")");
            InOrder(v, "the drawing types", "[\"full3d\", \"Full 3D Model View\"]", "[\"colPlan\", \"Column Layout Plan\"]", "[\"floorPlan\", \"Floor Layout Plan\"]", "[\"beamElev\", \"Beam Elevation\"]",
                "[\"colElev\", \"Column Elevation\"]", "[\"wallElev\", \"Wall Elevation\"]", "[\"frameElev\", \"Full Frame Elevation\"]", "[\"sections\", \"Typical Frame Member Sections\"]");
            Check(f.Contains("k === \"wallElev\" ? \"disabled\" : \"\"", StringComparison.Ordinal), "Wall Elevation is not greyed");
            Check(v.Contains("const etxElevTypes = [\"beamElev\", \"colElev\", \"frameElev\"];", StringComparison.Ordinal) && f.Contains("q(d, \"#xdElev\").disabled = !etxElevTypes.includes(st.type)", StringComparison.Ordinal),
                "Select Elevations... is not on only for Beam, Column and Full Frame Elevation");
            Check(v.Contains("type: \"full3d\"", StringComparison.Ordinal) && v.Contains("path: etxPath(\"DXF\")", StringComparison.Ordinal), "the form does not open on Full 3D Model View with the model's .DXF");
            Check(f.Contains("hmRun(\"write_export_file\", {path, text})", StringComparison.Ordinal) && f.Contains("etxDxfText(st)", StringComparison.Ordinal), "Generate DXF/DWG does not write the drawing");
        });

        yield return ("ETABS File > Export > .DXF/.DWG: DXF Export layer names, Object and Elevation Selection as pictured (87-89)", () =>
        {
            var v = Viewer();
            InOrder(v, "the layer names", "[\"Grid\", \"GRID\"]", "[\"Columns\", \"COLS\"]", "[\"Beams\", \"BEAM\"]", "[\"Braces\", \"BRAC\"]", "[\"Walls\", \"WALL\"]", "[\"Floors\", \"SLAB\"]",
                "[\"Captions\", \"TEXT\"]", "[\"Dimensions\", \"DIMENSIONS\"]", "[\"Center Lines\", \"CENTERLINES\"]", "[\"Sections\", \"SECTIONS\"]");
            var l = Fn(v, "etxLayerNames");
            InOrder(l, "DXF Export", "dialog(\"DXF Export\"", ">${esc(progLabel(program))}</th>", ">Layer Names</th>", "id=\"xlNew\"", ">Add Layer</button>", "etxButtons(\"OK\", \"Cancel\")");
            Check(v.Contains("const etxObjects = [\"Beams\", \"Braces\", \"Columns\", \"Frame Sections\", \"Grid\", \"Slabs\", \"Walls\"];", StringComparison.Ordinal), "the object types are not ETABS's");
            var o = Fn(v, "etxObjectSelection");
            InOrder(o, "Object Selection", "dialog(\"Object Selection for DXF File\"", "<legend>Story Levels and Object Types  to be Included</legend>", "<span>Select Floors</span><span>Select Objects to be Included</span>",
                ">Select All</button>", ">Select All</button>", ">Deselect All</button>", ">Deselect All</button>", "<input type=\"checkbox\" checked disabled>Generate Seperate Drawing for Each Selected Floor", "etxButtons(\"OK\", \"Cancel\")");
            Check(v.Contains("const floors = [\"Base\", ...stories.map(s => s.name)]", StringComparison.Ordinal) && v.Contains("floors: floors.slice(), objects: etxObjects.slice()", StringComparison.Ordinal), "every floor and object type is not ticked at first");
            var e = Fn(v, "etxElevationSelection");
            InOrder(e, "Elevation Selection", "dialog(\"Elevation Selection for DXF File\"", "<legend>Elevations  to be Included</legend>", ">Select Elevations</div>", ">Select All</button>", ">Deselect All</button>", "etxButtons(\"OK\", \"Cancel\")");
            Check(v.Contains("elevList: allLines().map(g => g.label), elevs: allLines().map(g => g.label)", StringComparison.Ordinal), "the elevations are not the grid lines, all ticked");
        });

        yield return ("ETABS File > Export > .DXF/.DWG: Drawing Setup for DXF File as pictured (90-99)", () =>
        {
            var v = Viewer();
            var s = Fn(v, "etxDrawingSetup");
            InOrder(s, "Drawing Setup", "dialog(\"Drawing Setup for DXF File\"", "<legend>Drawing Size</legend>", "Drawing Size Type", "Drawing Size", "Drawing Width", "<span>in</span>", "Drawing Height",
                "<legend>Drawing Options</legend>", "<legend>Drawing Space</legend>", ">Model Space</label>", ">Paper Space</label>", "<legend>Drawing Scale</legend>", "1 AutoCAD Unit =", "Drawing Scale", "Custom Scale Factor",
                "etxButtons(\"OK\", \"Cancel\")", "Drawing Parameters (Paper Space)");
            InOrder(s, "Drawing Options", "\"Show Member Centerline\"", "\"Show Member Outline\"", "\"Show Member Captions\"", "\"Show Member Section Names\"", "\"Show Individual Member Length\"", "\"Show Drawing Border\"", "\"Show Composite Beam Results\"");
            InOrder(s, "Drawing Parameters", "\"Text Height\"", "\"Dimension Tick\"", "\"Gap Between Joints\"", "\"Gap Between Frames\"", "\"Grid Dimension\"");
            InOrder(v, "the size types", "\"Standard\": [[\"Letter\", 11, 8.5], [\"Folio\"", "[\"Legal\"", "[\"Tabloid\"", "\"Metric (ISO)\": [[\"A3\", 420, 297], [\"A2\"", "[\"A1\"", "[\"A0\"",
                "\"ANSI Engineering\": [[\"B\", 17, 11], [\"C\"", "[\"D\"", "[\"E\"", "\"ANSI Architectural\": [[\"1\"", "[\"2\"", "[\"3\"");
            Check(s.Contains("const sizeOpts = t => [...(etxSizes[t] || []).map(x => x[0]), \"Custom\"];", StringComparison.Ordinal), "the size lists do not end with Custom");
            InOrder(v, "the AutoCAD units", "[\"1 inch\", \"in\"]", "[\"1 ft\", \"ft\"]", "[\"1 mm\", \"mm\"]", "[\"1 cm\", \"cm\"]", "[\"1 m\", \"m\"]");
            InOrder(v, "the drawing scales", "[\"1\\\"= 32'-0\\\"\", 384]", "[\"1\\\"= 16'-0\\\"\", 192]", "[\"1\\\"= 8'-0\\\"\", 96]", "[\"1\\\"= 4'-0\\\"\", 48]", "[\"1\\\"= 3'-0\\\"\", 36]",
                "[\"1\\\"= 2'-0\\\"\", 24]", "[\"1\\\"= 1'-6\\\"\", 18]", "[\"1\\\"= 1'-0\\\"\", 12]", "[\"1\\\"= 0'-6\\\"\", 6]", "[\"Custom\", 0]");
            // Picture 90's defaults: ANSI Engineering, D, the model's extent, 1 inch, 1"= 8'-0", 96, Paper Space, centre line and section names ticked, 0.125 / 1.
            Check(v.Contains("setup: {sizeType: \"ANSI Engineering\", size: \"D\", w: ext[0], h: ext[1], acad: \"in\", scale: \"1\\\"= 8'-0\\\"\", factor: 96, space: \"paper\",", StringComparison.Ordinal) &&
                v.Contains("centerline: true, outline: false, captions: false, sectionNames: true, lengths: false, border: false, composite: false,", StringComparison.Ordinal) &&
                v.Contains("text: 0.125, tick: 0.125, gapJ: 0.125, gapF: 1, gridDim: 1}", StringComparison.Ordinal), "Drawing Setup does not open with picture 90's values");
            // Picture 96: Model Space greys the size and scale and multiplies the parameters by the scale factor.
            Check(s.Contains("for (const id of [\"#xsT\", \"#xsS\", \"#xsW\", \"#xsH\", \"#xsC\", \"#xsF\"]) q(d, id).disabled = model;", StringComparison.Ordinal) &&
                s.Contains("x.value = etfNum((+x.value || 0) * (model ? f : 1 / f))", StringComparison.Ordinal) && s.Contains("`Drawing Parameters (${model ? \"Model\" : \"Paper\"} Space)`", StringComparison.Ordinal),
                "Model Space does not grey the size and scale or scale the parameters as picture 96");
        });

        yield return ("ETABS File > Export > .DXF/.DWG: the DXF honours the drawing type, layers, floors, objects, elevations and setup", () =>
        {
            var v = Viewer();
            var t = Fn(v, "etxDxfText");
            foreach (var bit in new[] { "st.type === \"colPlan\" || st.type === \"floorPlan\") for (const n of st.floors) sheets.push(plan(n, st.type === \"colPlan\"))",
                         "etxElevTypes.includes(st.type)) for (const e of st.elevs)", "want.has(\"Frame Sections\")", "const want = new Set(st.objects), floors = new Set(st.floors);",
                         "k = s.space === \"paper\" ? kL / (s.factor || 1) : kL", "lenK[s.acad] / lenK[etxLenUnit(modelU().length)]", "p.gap && s.gapJ > 0", "const W = s.space === \"paper\" ? s.w : wd",
                         "if (s.border && s.space === \"paper\")", "\"$INSUNITS\", \"70\", String(insunits)", "(st.layers.find(r => r[0] === k) || [])[1]" })
                Check(t.Contains(bit, StringComparison.Ordinal), "the DXF writer lacks " + bit);
        });

        yield return ("ETABS File > Export > IFC File: Create IFC File as pictured (AF-AI), writing IFC 2x3 or 4 in the units picked", () =>
        {
            var v = Viewer();
            Check(v.Contains("case \"xIfc\": return etfCreateIfc();", StringComparison.Ordinal), "File > Export > IFC File does not open Create IFC File");
            var f = Fn(v, "etfCreateIfc");
            InOrder(f, "Create IFC File", "dialog(\"Create IFC File\"", "<legend>Save As</legend>", ">Browse...</button>", "<legend>File Format</legend>", "<legend>IFC Schema</legend>",
                "value=\"IFC2X3\" checked>IFC 2x3</label>", "value=\"IFC4\">IFC 4</label>", "<legend>Model View</legend>", "value=\"arch\" checked>Architectural Coordination</label>", "value=\"struct\">Structural Analysis</label>",
                "<legend>File Units</legend>", "opts([\"lb\", \"kip\"], \"lb\")", "<legend>File Contents</legend>", "etxButtons(\"OK\", \"Cancel\")");
            Check(f.Contains("lens = [\"in\", \"ft\", \"mm\", \"cm\", \"m\"]", StringComparison.Ordinal), "the length units are not ETABS's (in, ft, mm, cm, m)");
            InOrder(f, "File Contents", "\"Column\", \"Columns\"", "\"Beam\", \"Beams\"", "\"Brace\", \"Braces\"", "\"Wall\", \"Walls\"", "\"Floor\", \"Floors\"", "\"Point Load\", \"Point Loads\"", "\"Line Load\", \"Line Loads\"",
                "\"Area Load\", \"Area Loads\"", "\"Frame Eccentricity\", \"Frame Eccentricities\"", ">Entire Model</label>", ">Model Selection</label>");
            Check(v.Contains("return n ? `${n} ${n === 1 ? one : many}` : `No ${many}`;", StringComparison.Ordinal), "the counts do not read as ETABS's (1 Column, 3 Beams, No Braces)");
            Check(f.Contains("q(d, \"#xiF\").disabled = !struct;", StringComparison.Ordinal), "the force unit is not greyed for Architectural Coordination");
            var ifc = Fn(v, "etfIfc");
            Check(ifc.Contains("FILE_SCHEMA(('${v4 ? \"IFC4\" : \"IFC2X3\"}'));", StringComparison.Ordinal) && ifc.Contains("String((o && o.length) || modelU().length || \"m\")", StringComparison.Ordinal),
                "the IFC writer does not take the form's schema and length unit");
            Check(f.Contains("etxScaleSolids(etfSolids().filter(", StringComparison.Ordinal) && f.Contains("ids.has((o.line ? \"f:\" : \"a:\") + o.name)", StringComparison.Ordinal), "the IFC is not scaled to the units picked or limited to the selection");
            // The IGES, STL and OBJ exports keep their own route (another part fixes their Save As titles).
            Check(v.Contains("case \"xIges\": return etfExportGeometry(\"iges\");", StringComparison.Ordinal) && v.Contains("case \"xObj\": return etfExportGeometry(\"obj\");", StringComparison.Ordinal), "IGES/OBJ lost their route");
        });

        yield return ("ETABS File > Export > CIS/2 STEP File: Create CIS/2 STEP File and its forms as pictured (A0-AC); writes nothing", () =>
        {
            var v = Viewer();
            var f = Fn(v, "etfCis2");
            InOrder(f, "Create CIS/2 STEP File", "dialog(\"Create CIS/2 STEP File\"", "<legend>File Name</legend>", "readonly", ">Browse..</button>", "<legend>Modify/Show Standards</legend>",
                ">Modify/Show Standard Definitions...</button>", ">Modify/Show Material Property Standard Assigns...</button>", ">Modify/Show Frame Section Prop Standard Assigns...</button>",
                "<legend>Applied Load Export Options</legend>", "\"Do Not Export Applied Loads\"", "\"Export Member Loads Only\"", "\"Export Element Loads Only\"", "<legend>Other Export Options</legend>",
                "disabled>Export Analysis Results</label>", ">Export Beam End Length Offsets as Joint Offsets</label>", "disabled>Export Beam Camber</label>", "<legend>Export Applied Loads for these Load Patterns</legend>",
                ">Select Load Patterns...</button>", "<legend>Export Results for these Load Cases and Combinations</legend>", "<button disabled style=\"width:318px\">Select Load Cases and Combinations...</button>",
                ">Export Selected Objects Only</label>", ">File Units</span>", "etxButtons(\"OK\", \"Cancel\")");
            Check(v.Contains("const etxCisUnits = [\"lb, in, F\", \"lb, ft, F\", \"Kip, in, F\", \"Kip, ft, F\", \"KN, mm, C\", \"KN, m, C\", \"N, mm, C\", \"N, m, C\"];", StringComparison.Ordinal), "the file units are not ETABS's");
            Check(v.Contains("loadOpt: \"none\"", StringComparison.Ordinal), "Do Not Export Applied Loads is not the default");
            Check(f.Contains("the Engine does not write CIS/2 STEP files yet", StringComparison.Ordinal) && !f.Contains("write_export_file", StringComparison.Ordinal), "CIS/2 claims to write a file it has no sample of");
            InOrder(Fn(v, "etxCisStandards"), "Standards", "dialog(\"Standards\"", "<legend>Standards (Name and Year)</legend>", "<legend>Click to:</legend>", ">Add New Standard...</button>", ">Modify/Show Standard...</button>", ">Delete Standard</button>", ">OK</button>", ">Cancel</button>");
            Check(v.Contains("{name: \"AISC EDI Standard Nomenclature\", type: \"Standard\", org: \"AISC\", version: \"1\", year: \"2001\"", StringComparison.Ordinal) && v.Contains("{name: \"ASTM_A572\", type: \"Standard\", org: \"\", version: \"\", year: \"1994\"", StringComparison.Ordinal),
                "the standards ETABS lists at first are not AISC EDI Standard Nomenclature 2001 and ASTM_A572 1994");
            var sd = Fn(v, "etxCisStandardData");
            InOrder(sd, "Standard Data", "dialog(\"Standard Data\"", "<legend>Standard</legend>", "\"Name\"", "<span>Type</span>", "[\"Standard\", \"Proprietary\", \"Library\"]", "\"Organization\"", "\"Version\"", "<span>Date</span>", "<span>Year</span>", ">Month</span>", ">Day</span>",
                "<legend>Manufacturer</legend>", "fld(\"mid\", \"ID\")", "\"Description\"", "<legend>Person</legend>", "fld(\"pid\", \"ID\")", "\"Prefix Title\"", "\"First Name\"", "\"Middle Name\"", "\"Last Name\"", "\"Suffix Title\"", "etxButtons(\"OK\", \"Cancel\")");
            Check(sd.Contains("[\"Not Applicable\", \"January\", \"February\", \"March\", \"April\", \"May\", \"June\", \"July\", \"August\", \"September\", \"October\", \"November\", \"December\"]", StringComparison.Ordinal) &&
                sd.Contains("[\"Not Applicable\", ...Array.from({length: 31}, (_, i) => String(i + 1))]", StringComparison.Ordinal), "the Month and Day lists are not ETABS's");
            var a = Fn(v, "etxCisAssign");
            InOrder(a, "Standards Assignments", "\"Material Property Standards Assignments\" : \"Frame Section Standards Assignments\"", "<legend>Select One or More Properties</legend>", "\"Material Property List\" : \"Frame Section Property List\"",
                "<legend>Standards</legend>", "<span>Standard</span>", "<span>Ref Name</span>", "<span>Description</span>", ">Make 'Ref Name' Same as Section Name</label>", ">Modify/Show Standards</button>", ">Apply Standard to Selected Properties</button>", "etxButtons(\"OK\", \"Cancel\")");
            Check(a.Contains("[\"None\", ...etxCis.standards.map(etxStdName)]", StringComparison.Ordinal), "the Standard list does not start with None");
            var sl = Fn(v, "etxSelectLoads");
            InOrder(sl, "Select Loads", "dialog(\"Select Loads\"", "<legend>Select</legend>", "multiple", "data-x=\"OK\"", "data-x=\"Cancel\"", ">Clear All</button>");
            Check(f.Contains("if (!etxCis.loads) etxCis.loads = pats.slice();", StringComparison.Ordinal), "every load pattern is not picked at first");
        });

        yield return ("ETABS File > Export > Steel Detailing Neutral File: the form and its chooser as pictured (AD, AE); writes nothing", () =>
        {
            var v = Viewer();
            var f = Fn(v, "etfSdnf");
            InOrder(f, "Create Structural Steel Detailing Neutral File", "dialog(\"Create Structural Steel Detailing Neutral File\"", "<legend>File Name</legend>", "readonly", "etxPath(\"sdn\")", ">Browse...</button>",
                "<legend>Export Results for these Load Cases</legend>", "<button disabled style=\"width:318px\">Select Load Patterns...</button>", "<legend>Export Results for these Load Combinations</legend>",
                "<button disabled style=\"width:318px\">Select Load Combinations</button>", "disabled>Export Selected Objects Only</label>", "etxButtons(\"OK\", \"Cancel\")");
            Check(f.Contains("etfSaveAs(\"Open File for saving SDN File\", [[\"Steel Detailing Neutral File (*.sdn)\", \"sdn\"]]", StringComparison.Ordinal), "the SDNF chooser is not ETABS's (picture AE)");
            Check(f.Contains("the Engine does not write .sdn files yet", StringComparison.Ordinal) && !f.Contains("write_export_file", StringComparison.Ordinal), "SDNF claims to write a file it has no sample of");
        });

        yield return ("ETABS File > Export > .DXF/.DWG: a .dwg is written from the page's DXF and read back (round trip)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-dwg-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                // The page's DXF as etxDxfText writes it: R12 header, the layer table, a LINE, a TEXT, a POINT and a 3DFACE.
                string[] codes = ["0", "SECTION", "2", "HEADER", "9", "$ACADVER", "1", "AC1009", "9", "$INSUNITS", "70", "1", "0", "ENDSEC",
                    "0", "SECTION", "2", "TABLES", "0", "TABLE", "2", "LAYER", "70", "4",
                    "0", "LAYER", "2", "0", "70", "0", "62", "7", "6", "CONTINUOUS", "0", "LAYER", "2", "BEAM", "70", "0", "62", "7", "6", "CONTINUOUS",
                    "0", "LAYER", "2", "TEXT", "70", "0", "62", "7", "6", "CONTINUOUS", "0", "LAYER", "2", "SLAB", "70", "0", "62", "7", "6", "CONTINUOUS",
                    "0", "ENDTAB", "0", "ENDSEC", "0", "SECTION", "2", "ENTITIES",
                    "0", "LINE", "8", "BEAM", "10", "0.125", "20", "0", "30", "0", "11", "1.875", "21", "0", "31", "0",
                    "0", "TEXT", "8", "TEXT", "10", "1", "20", "0.125", "30", "0", "40", "0.125", "1", "W18X35", "50", "0", "72", "1", "11", "1", "21", "0.125", "31", "0",
                    "0", "POINT", "8", "BEAM", "10", "0", "20", "0", "30", "0",
                    "0", "3DFACE", "8", "SLAB", "10", "0", "20", "0", "30", "1", "11", "2", "21", "0", "31", "1", "12", "2", "22", "3", "32", "1", "13", "0", "23", "3", "33", "1",
                    "0", "ENDSEC", "0", "EOF"];
                var dxf = string.Join("\r\n", codes) + "\r\n";
                var path = Path.Combine(folder, "plan.dwg");
                var link = new OfflineEtabs();
                var r = (JsonObject)FileMenuTools.All.Single(x => x.Name == "write_export_file").Run(JsonDocument.Parse(JsonSerializer.Serialize(new { path, text = dxf })).RootElement, link);
                Check(File.Exists(path) && r["bytes"]!.GetValue<long>() > 0, "no .dwg written");
                Check(!File.ReadAllText(path).StartsWith("0\r\nSECTION", StringComparison.Ordinal), "the .dwg holds DXF text");
                using var reader = new ACadSharp.IO.DwgReader(path);
                var doc = reader.Read();
                var ents = doc.Entities.ToList();
                Check(ents.OfType<ACadSharp.Entities.Line>().Count() == 1 && ents.OfType<ACadSharp.Entities.TextEntity>().Count() == 1 && ents.OfType<ACadSharp.Entities.Point>().Count() == 1 && ents.OfType<ACadSharp.Entities.Face3D>().Count() == 1,
                    "the .dwg read back holds " + string.Join(", ", ents.Select(x => x.GetType().Name)));
                var line = ents.OfType<ACadSharp.Entities.Line>().Single();
                Check(line.Layer.Name == "BEAM" && Math.Abs(line.EndPoint.X - 1.875) < 1e-9, "the line came back on " + line.Layer.Name + " ending at " + line.EndPoint.X);
                Check(ents.OfType<ACadSharp.Entities.TextEntity>().Single().Value == "W18X35", "the caption came back wrong");
                var refused = false;
                try { FileMenuTools.All.Single(x => x.Name == "write_export_file").Run(JsonDocument.Parse(JsonSerializer.Serialize(new { path = Path.Combine(folder, "x.dwg"), text = "not a drawing" })).RootElement, link); }
                catch (ToolInputException) { refused = true; }
                Check(refused, "text that is not DXF was written as a .dwg");
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
    }
}
