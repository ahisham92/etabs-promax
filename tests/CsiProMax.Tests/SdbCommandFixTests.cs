using System.Text.Json;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using CsiProMax.CsiTables;

/// <summary>
/// Fixes for the SAP2000 failures of the 0.4.115 every-command test on the pile model P01 and D19011 (Ahmed 2026-12-14
/// "Yes"): ETABS's and SAFE's slab objects hidden on a SAP2000 model, a changed mass source written into the .SDB, a
/// foundation property written where SAP2000's saves show it and refused by name where not, and align_joints no longer making a point where no joint was.
/// The .SDB tests run on the real model named by CPM_SAP_BUTTONS (first file), and are skipped without it.
/// </summary>
static class SdbCommandFixTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static OfflineEtabs Sap()
    {
        var m = ModelEdit.New("t");
        m.AddStory("Story1", 3);
        m.Target = ProgramOptions.Sap2000;
        return new OfflineEtabs(m);
    }

    static string Refusal(ICsiLink link, string tool, string args)
    {
        try { HandModel.Tools[tool].Invoke(JsonDocument.Parse(args).RootElement, link); }
        catch (ToolInputException ex) { return ex.Message; }
        catch (EtabsException ex) { return ex.Message; }
        throw new Exception($"{tool} went through");
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("sdb commands: strips, punching overwrites, slab line releases, slab openings, slab rebar and ETABS .e2k items are hidden on a SAP2000 model, kept on ETABS and SAFE", () =>
        {
            foreach (var t in new[] { "define_strip", "set_punching_overwrite", "set_slab_line_release", "draw_opening", "draw_slab_rebar", "define_e2k_item" })
            {
                Check(!ToolPrograms.Has(ProgramOptions.Sap2000, t), t + " is offered on SAP2000");
                Check(ToolPrograms.Has(ProgramOptions.Etabs, t) && ToolPrograms.Has(ProgramOptions.Safe, t), t + " is not on ETABS and SAFE");
                var before = ModelFile.ToJson(Sap().Model);
                var link = Sap();
                var why = Refusal(link, t, "{}");
                Check(why.StartsWith("SAP2000 has no ", StringComparison.Ordinal), $"{t}: {why}");
                Check(ModelFile.ToJson(link.Model) == before, t + " changed the SAP2000 model while it refused");
            }
        });

        yield return ("sdb commands: a foundation property on a model opened from a .SDB is kept for the save where SAP2000 26.3's saves show it, refused by name where they do not", () =>
        {
            var link = Sap();
            link.Model.OpenedFrom = new OpenedFromFile { Path = Path.Combine(Path.GetTempPath(), "cpm-none.sdb"), WrittenUtc = DateTime.UtcNow };
            // A field part 3 never changed (the mesh size) is refused, naming the save it needs, and nothing is kept.
            var why = Refusal(link, "sap_foundation_properties", """{"set":{"name":"F1","type":"Isolated Footing","lx":2,"ly":2,"t":0.6,"mesh_size":0.5}}""");
            Check(why.Contains("Not written into cpm-none.sdb", StringComparison.Ordinal) && why.Contains("Max Mesh Size", StringComparison.Ordinal) && why.Contains("save of a property with it changed is needed", StringComparison.Ordinal), why);
            Check(SapFoundations.Properties(link.Model).Count == 0, "the refused property was kept in the Engine's model");
            // The sizes, thickness and Ks the saves did change are kept, for the save to write (SdbEdits.AddFoundationProperty).
            HandModel.Tools["sap_foundation_properties"].Invoke(JsonDocument.Parse("""{"set":{"name":"F1","type":"Isolated Footing","lx":2,"ly":2,"t":0.6,"layers":[[2,25000,0.1],[2,36000,0.1]]}}""").RootElement, link);
            Check(SapFoundations.Properties(link.Model).Count == 1, "the property the saves show was not kept");
            // Changing it is refused: no save shows a property changed.
            why = Refusal(link, "sap_foundation_properties", """{"set":{"name":"F1","type":"Isolated Footing","lx":3,"ly":2,"t":0.6}}""");
            Check(why.Contains("not changed in cpm-none.sdb", StringComparison.Ordinal), why);
            // Listing them still answers, and a model not from a .SDB keeps any values as before.
            HandModel.Tools["sap_foundation_properties"].Invoke(JsonDocument.Parse("{}").RootElement, link);
            var plain = Sap();
            HandModel.Tools["sap_foundation_properties"].Invoke(JsonDocument.Parse("""{"set":{"name":"F1","type":"Isolated Footing","lx":2,"ly":2,"t":0.6,"mesh_size":0.5}}""").RootElement, plain);
            Check(SapFoundations.Properties(plain.Model).Count == 1, "a model not from a .SDB lost its property");
        });

        yield return ("sdb commands: align_joints at a place with no joint changes nothing and says so (it made a lone point, a silent drop in the .SDB)", () =>
        {
            var link = Sap();
            var points = link.Model.Points.Count;
            var before = ModelFile.ToJson(link.Model);
            try { HandModel.Tools["align_joints"].Invoke(JsonDocument.Parse("""{"mode":"x","joints":[[6,-60,"Story1"]],"value":6.5}""").RootElement, link); throw new Exception("went through"); }
            catch (ToolInputException ex) { Check(ex.Message.Contains("No selected joint moved", StringComparison.Ordinal), ex.Message); }
            Check(link.Model.Points.Count == points && ModelFile.ToJson(link.Model) == before, "the model changed");
        });

        // On the real model: the file's mass source given load patterns is written, and the file read back holds them
        // (SdbEdits.SetMassSource, proven against SAP2000's own save z007). Before, the pattern fields were dropped as
        // fields the file's table had not got, and the save was refused (8 checks of the 0.4.115 test).
        var model = (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (model is null || !File.Exists(model)) yield break;
        yield return ($"sdb commands: a mass source changed to take load patterns is written into {Path.GetFileName(model)} and read back", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-mass-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
            File.Copy(model, work);
            try
            {
                var engine = new OfflineEtabs();
                engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                var pattern = engine.Model.LoadPatterns[0].Name;
                HandModel.Tools["define_mass_source"].Invoke(JsonDocument.Parse($$"""{"elements":true,"loads":[{"pattern":"{{pattern}}","factor":0.25}]}""").RootElement, engine);
                var said = engine.SaveIntoOpenedFile() ?? "";
                Check(said.StartsWith("Saved", StringComparison.Ordinal), said);
                var back = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(work)).Text)["MASS SOURCE"];
                Check(back.Any(r => r.GetValueOrDefault("Loads") is "Yes" or "YES" && r.GetValueOrDefault("LoadPat") == pattern && r.GetValueOrDefault("Multiplier") == "0.25"),
                    "read back: " + string.Join("; ", back.Select(r => string.Join(" ", r.Select(kv => kv.Key + "=" + kv.Value)))));
            }
            finally { File.Delete(work); }
        });

        // The Trapezoidal and Steel Joist forms' rows written straight into the real model's .SDB (Ahmed 2026-12-14: every form
        // button applies its change to the model and is tested), in the records SAP2000 26.3 saved FSEC2 and JST1 with (P1).
        yield return ($"sdb commands: a Trapezoidal section and a Steel Joist from their forms are written into {Path.GetFileName(model)} and read back as SAP2000 saved FSEC2 and JST1", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-trap-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
            File.Copy(model, work);
            try
            {
                var engine = new OfflineEtabs();
                engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                var conc = engine.Model.FrameSections.First(f => f.Shape.Contains("Rectangular", StringComparison.OrdinalIgnoreCase) && engine.Model.Materials.Any(m => m.Name == f.Material && m.IsConcrete)).Material;
                var steel = engine.Model.Materials.First(m => m.Type.Equals("Steel", StringComparison.OrdinalIgnoreCase)).Name;
                void Rows(string table, string name, params Dictionary<string, object>[] rows) =>
                    HandModel.Tools["define_table_rows"].Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { table, name, rows })).RootElement, engine);
                Rows(DefineTables.SapFrameGeneral, "FSEC2", new Dictionary<string, object> { ["Material"] = conc, ["Shape"] = "Trapezoidal", ["t3"] = "0.4572", ["t2"] = "0.4064", ["t2b"] = "0.3048", ["CGOffset3"] = "0", ["CGOffset2"] = "0.010885714285714304", ["Color"] = "Magenta" });
                Rows(DefineTables.SapJoistGeneral, "JST1", new Dictionary<string, object> { ["Material"] = steel, ["Color"] = "Cyan", ["JoistType"] = "Standard", ["Depth"] = "0.254", ["UnitWt"] = "0.0074", ["AnalysisI33"] = "1.2E-05" });
                Rows(DefineTables.SapJoistData, "JST1", new Dictionary<string, object> { ["SpanLength"] = "2.438", ["TLCap"] = "0.8178123861623813", ["LLDeflCap"] = "0.8178123861623813", ["I33"] = "8.2E-06" });
                Rows(DefineTables.SapFrameGeneral, "JST1", new Dictionary<string, object> { ["Shape"] = "Joist" });
                // Envelope, as P4 saved CPM-JENV (2026-12-14): capacities and spans in table 10, no table 11 rows.
                Rows(DefineTables.SapJoistGeneral, "CPM-JENV", new Dictionary<string, object> { ["Material"] = steel, ["Color"] = "Green", ["JoistType"] = "Envelope", ["Depth"] = "0.254", ["UnitWt"] = "0.0074", ["AnalysisI33"] = "1.2E-05", ["MomCap"] = "1.9782494129114956", ["ShearCap"] = "0.8973502491557301", ["MinSpan"] = "2.438", ["MaxSpan"] = "4.876" });
                Rows(DefineTables.SapFrameGeneral, "CPM-JENV", new Dictionary<string, object> { ["Shape"] = "Joist" });
                var said = engine.SaveIntoOpenedFile() ?? "";
                Check(said.StartsWith("Saved", StringComparison.Ordinal), said);
                var back = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(work)).Text);
                string Show(string t, string n) => string.Join("; ", back.GetValueOrDefault(t, []).Where(r => r.GetValueOrDefault("SectionName") == n).Select(r => string.Join(" ", r.Select(kv => kv.Key + "=" + kv.Value))));
                var trap = back["FRAME SECTION PROPERTIES 01 - GENERAL"].FirstOrDefault(r => r.GetValueOrDefault("SectionName") == "FSEC2");
                double V(Dictionary<string, string> r, string k) => double.Parse(r[k], System.Globalization.CultureInfo.InvariantCulture);
                static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-12 * Math.Max(1, Math.Abs(b));
                // P1.$2k's FSEC2, SAP2000 26.3's own numbers (all but J and the shear areas, whose method is not learnt).
                Check(trap is not null && trap["Shape"] == "Trapezoidal" && trap["t3"] == "0.4572" && trap["t2"] == "0.4064" && trap["t2b"] == "0.3048"
                    && Near(V(trap, "Area"), 0.16258032) && Near(V(trap, "I33"), 0.0028127730509403424) && Near(V(trap, "I22"), 0.0017481719875200002)
                    && Near(V(trap, "S33Top"), 0.0129195612576) && Near(V(trap, "S33Bot"), 0.01174505568872727) && Near(V(trap, "Z33"), 0.018488439748568865)
                    && Near(V(trap, "Z22"), 0.014551712832000002) && Near(V(trap, "R33"), 0.1315325861697009) && Near(V(trap, "CGOffset2"), 0.010885714285714304),
                    "FSEC2 read back: " + Show("FRAME SECTION PROPERTIES 01 - GENERAL", "FSEC2"));
                Check(Show("FRAME SECTION PROPERTIES 13 - TIME DEPENDENT", "FSEC2") == "SectionName=FSEC2 TypeSize=Auto AutoSFSize=1", "FSEC2's time-dependent row: " + Show("FRAME SECTION PROPERTIES 13 - TIME DEPENDENT", "FSEC2"));
                Check(Show("FRAME SECTION PROPERTIES 01 - GENERAL", "JST1") == "SectionName=JST1 Shape=Joist", "JST1's general row: " + Show("FRAME SECTION PROPERTIES 01 - GENERAL", "JST1"));
                Check(Show("FRAME SECTION PROPERTIES 10 - STEEL JOIST GENERAL", "JST1") == $"SectionName=JST1 Material={steel} Color=Cyan JoistType=Standard Depth=0.254 UnitWt=0.0074 AnalysisI33=1.2E-05",
                    "JST1's joist row: " + Show("FRAME SECTION PROPERTIES 10 - STEEL JOIST GENERAL", "JST1"));
                Check(Show("FRAME SECTION PROPERTIES 11 - STEEL JOIST DATA", "JST1") == "SectionName=JST1 SpanLength=2.438 TLCap=0.8178123861623813 LLDeflCap=0.8178123861623813 I33=8.2E-06",
                    "JST1's capacity row: " + Show("FRAME SECTION PROPERTIES 11 - STEEL JOIST DATA", "JST1"));
                Check(!back.ContainsKey("FRAME SECTION PROPERTIES 13 - TIME DEPENDENT") || Show("FRAME SECTION PROPERTIES 13 - TIME DEPENDENT", "JST1") == "", "a joist has no time-dependent row, as JST1");
                Check(Show("FRAME SECTION PROPERTIES 10 - STEEL JOIST GENERAL", "CPM-JENV") == $"SectionName=CPM-JENV Material={steel} Color=Green JoistType=Envelope Depth=0.254 UnitWt=0.0074 AnalysisI33=1.2E-05 MomCap=1.9782494129114956 ShearCap=0.8973502491557301 MinSpan=2.438 MaxSpan=4.876",
                    "CPM-JENV's joist row: " + Show("FRAME SECTION PROPERTIES 10 - STEEL JOIST GENERAL", "CPM-JENV"));
                Check(Show("FRAME SECTION PROPERTIES 11 - STEEL JOIST DATA", "CPM-JENV") == "", "an envelope joist has no capacity rows");
            }
            finally { File.Delete(work); }
        });

        // New I, Box/Tube and Pipe sections (were refused in the .SDB; Ahmed 2026-12-14: every form button applies its change).
        // Proof: each of the real model's own sections of those shapes, made again from its row, is SAP2000's record to 1e-12.
        yield return ($"sdb commands: an I, tube or pipe section made from its row is SAP2000's own record on {Path.GetFileName(model)}, and one from the form is saved and read back", () =>
        {
            var file = ProgramFile.Read(model);
            var rows = CsiTableText.Parse(SdbModel.S2k(file).Text)["FRAME SECTION PROPERTIES 01 - GENERAL"];
            var tried = 0;
            foreach (var r in rows)
            {
                if (SdbSave.ShapeCode(r.GetValueOrDefault("Shape") ?? "") is not { } code || code == 10 || r.GetValueOrDefault("FromFile") == "Yes") continue;
                var name = r["SectionName"];
                var fields = SdbSave.ShapedFields(code, r) ?? throw new Exception($"{name}: no fields");
                var m = ProgramModel.Open(file);
                new SdbEdits(m).AddShapedSection("CPM-COPY", name, code, fields);
                var back = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(1).Field("FrameSections")!.Items!;
                var (a, b) = (back.First(x => x.Field("Name")!.Text == name), back.First(x => x.Field("Name")!.Text == "CPM-COPY"));
                for (var k = 3; k < a.Items!.Count; k++)
                {
                    var (x, y) = (a.Items[k], b.Items![k]);
                    var same = x.Kind == RecordLayouts.Kind.Double ? Math.Abs(x.Double - y.Double) <= 1e-12 * Math.Max(1e-30, Math.Abs(x.Double)) || x.Double == y.Double
                        : JsonSerializer.Serialize(x) == JsonSerializer.Serialize(y);
                    Check(same, $"{name} field {k} {x.Name}: SAP2000 {(x.Kind == RecordLayouts.Kind.Double ? x.Double : x.Number)}, made {(y.Kind == RecordLayouts.Kind.Double ? y.Double : y.Number)}");
                }
                tried++;
            }
            Check(tried > 0, "no I, tube or pipe section to check");
            var steel = rows.FirstOrDefault(r => r.GetValueOrDefault("Shape") == "I/Wide Flange" && r.GetValueOrDefault("FromFile") != "Yes");
            if (steel is null) return;
            var work = Path.Combine(Path.GetTempPath(), "cpm-isec-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
            File.Copy(model, work);
            try
            {
                var engine = new OfflineEtabs();
                engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                HandModel.Tools["define_table_rows"].Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { table = DefineTables.SapFrameGeneral, name = "CPM-I400", rows = new[] { new Dictionary<string, object> {
                    ["Material"] = steel["Material"], ["Shape"] = "I/Wide Flange", ["t3"] = "0.4", ["t2"] = "0.18", ["tf"] = "0.0135", ["tw"] = "0.0086", ["t2b"] = "0.18", ["tfb"] = "0.0135", ["FilletRadius"] = "0" } } })).RootElement, engine);
                var said = engine.SaveIntoOpenedFile() ?? "";
                Check(said.StartsWith("Saved", StringComparison.Ordinal), said);
                var back = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(work)).Text)["FRAME SECTION PROPERTIES 01 - GENERAL"].FirstOrDefault(r => r["SectionName"] == "CPM-I400");
                Check(back is not null && back["Shape"] == "I/Wide Flange" && back["t3"] == "0.4" && back["tw"] == "0.0086", "CPM-I400 read back: " + (back is null ? "none" : string.Join(" ", back.Select(kv => kv.Key + "=" + kv.Value))));
            }
            finally { File.Delete(work); }
        });

        // SAP2000's None section (Assign > Frame Sections / Area Sections) written into the .SDB as SAP2000 26.3 saved frame
        // 1011 and area 62 (P1 beside P01, 2026-12-14): place 0; the frame's design procedure No Design.
        yield return ($"sdb commands: SAP2000's None section on a frame and an area is written into {Path.GetFileName(model)} and read back as SAP2000 saved it", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-none-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
            File.Copy(model, work);
            try
            {
                var engine = new OfflineEtabs();
                engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                var was = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(work)).Text);
                var frame = was["FRAME SECTION ASSIGNMENTS"].First(r => r.GetValueOrDefault("AutoSelect") is null or "N.A." && was.GetValueOrDefault("FRAME DESIGN PROCEDURES", []).Any(d => d["Frame"] == r["Frame"]))["Frame"];
                var area = was["AREA SECTION ASSIGNMENTS"].First(r => r.GetValueOrDefault("MatProp") == "Default")["Area"];
                // The Engine names an object of a model without stories by its label and level (frame 213 is "213@...").
                var frameName = engine.Frames().Select(f => f.Name).First(n => n == frame || n.StartsWith(frame + "@", StringComparison.Ordinal));
                var areaName = engine.Areas().Select(x => x.Name).First(n => n == area || n.StartsWith(area + "@", StringComparison.Ordinal));
                var set = HandModel.Tools["set_section"].Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { frames = new[] { frameName }, areas = new[] { areaName }, section = "None" })).RootElement, engine);
                var said = engine.SaveIntoOpenedFile() ?? "";
                Check(said.StartsWith("Saved", StringComparison.Ordinal), said + " (set_section: " + set.ToJsonString() + ")");
                var back = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(work)).Text);
                string Row(string t, string k, string n) => string.Join("; ", back.GetValueOrDefault(t, []).Where(r => r.GetValueOrDefault(k) == n).Select(r => string.Join(" ", r.Select(kv => kv.Key + "=" + kv.Value))));
                Check(Row("FRAME SECTION ASSIGNMENTS", "Frame", frame).Contains("AnalSect=None", StringComparison.Ordinal), "frame read back: " + Row("FRAME SECTION ASSIGNMENTS", "Frame", frame));
                Check(Row("FRAME DESIGN PROCEDURES", "Frame", frame) == $"Frame={frame} DesignProc=No Design", "frame design read back: " + Row("FRAME DESIGN PROCEDURES", "Frame", frame));
                Check(Row("AREA SECTION ASSIGNMENTS", "Area", area) == $"Area={area} Section=None MatProp=Default", "area read back: " + Row("AREA SECTION ASSIGNMENTS", "Area", area));
            }
            finally { File.Delete(work); }
        });
    }
}
