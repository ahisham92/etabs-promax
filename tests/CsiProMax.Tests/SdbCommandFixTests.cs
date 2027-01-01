using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using CsiProMax.CsiTables;

/// <summary>
/// Fixes for the SAP2000 failures of the 0.4.115 every-command test on the pile model P01 and Model-B (Ahmed 2026-12-14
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
                // P1.$2k's FSEC2, SAP2000 26.3's own numbers ; J within 0.7% and the shear areas within 0.02% (SdbSave.SapTrapezoid).
                Check(trap is not null && trap["Shape"] == "Trapezoidal" && trap["t3"] == "0.4572" && trap["t2"] == "0.4064" && trap["t2b"] == "0.3048"
                    && Near(V(trap, "Area"), 0.16258032) && Near(V(trap, "I33"), 0.0028127730509403424) && Near(V(trap, "I22"), 0.0017481719875200002)
                    && Near(V(trap, "S33Top"), 0.0129195612576) && Near(V(trap, "S33Bot"), 0.01174505568872727) && Near(V(trap, "Z33"), 0.018488439748568865)
                    && Near(V(trap, "Z22"), 0.014551712832000002) && Near(V(trap, "R33"), 0.1315325861697009) && Near(V(trap, "CGOffset2"), 0.010885714285714304)
                    && Math.Abs(V(trap, "TorsConst") / 0.003595054158162638 - 1) < 0.007 && Math.Abs(V(trap, "AS2") / 0.14514389536013514 - 1) < 2e-4,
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
            if (tried == 0) return; // a model with no I, tube or pipe section has none to check (s5.sdb, 2027-01-01)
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

        // The first foundation property of a model with none, as SAP2000 26.3 saved CPM-FOOT in P7 (pc-captures/sap-forms
        // 2026-12-14: Isolated Footing Lx 2, Ly 2, T 0.6 on P01, Tonf, m; material 35/45, Ks 1835.46 and 3670.92).
        yield return ($"sdb commands: the first foundation property of a model is P7's CPM-FOOT on {Path.GetFileName(model)}", () =>
        {
            var file = ProgramFile.Read(model);
            if (SapFoundations.Properties(SdbModel.Read(file)) is { Count: > 0 }) return;
            var target = SdbSave.Open(model);
            // P7's 35/45 where the model has it, else its first concrete (Model-B: 4000Psi, its 35th material; P22a showed a
            // footing on any material differs by the material's GUID alone).
            var concrete = target.Materials.Any(q => q.Name == "35/45") ? "35/45" : target.Materials.First(q => q.Type.Equals("Concrete", StringComparison.OrdinalIgnoreCase)).Name;
            ((target.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[SapFoundations.PropertyTable] = []).Add(new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = "CPM-FOOT", ["Type"] = "Isolated Footing", ["Material"] = concrete,
                ["Lx"] = "2", ["Ly"] = "2", ["T"] = "0.6", ["MeshSize"] = "1", ["SoilCover"] = "1", ["Layers"] = "2,18000,0.1;2,36000,0.1" });
            var output = Path.Combine(Path.GetTempPath(), "cpm-firstfoot-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
            try
            {
                var r = SdbSave.Save(model, target, output);
                Check(r.Written, "refused: " + string.Join(" | ", r.Refused.Take(4)));
                var back = SapFoundations.Properties(SdbModel.Read(ProgramFile.Read(output)));
                Check(back.Count == 1 && back[0]["Name"] == "CPM-FOOT" && back[0]["Lx"] == "2" && back[0]["Ly"] == "2" && back[0]["T"] == "0.6" && back[0]["Material"] == concrete,
                    "read back: " + string.Join(" / ", back.Select(b => string.Join(", ", b))));
            }
            finally { File.Delete(output); }
        });

        // An existing concrete rectangle given an I shape keeps its place and name, as SAP2000 26.3 saved TRANSVERSE BEAMS
        // in P7 (pc-captures/sap-forms 2026-12-14: I 0.5/0.2/0.016/0.01 of A992Fy50, I3 modifier 0.9; area 0.01108,
        // I33 0.00046036549333333335, J 6.725082133333335E-07).
        yield return ($"sdb commands: a rectangle section changed to an I keeps its place, as P7 saved TRANSVERSE BEAMS, on {Path.GetFileName(model)}", () =>
        {
            var rows = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(model)).Text)["FRAME SECTION PROPERTIES 01 - GENERAL"];
            var steel = rows.FirstOrDefault(r => r.GetValueOrDefault("Shape") == "I/Wide Flange" && r.GetValueOrDefault("FromFile") != "Yes");
            var rect = rows.FirstOrDefault(r => r.GetValueOrDefault("Shape") == "Rectangular" && r.GetValueOrDefault("FromFile") != "Yes");
            if (steel is null || rect is null) return;
            var name = rect["SectionName"];
            var place = rows.FindIndex(r => r["SectionName"] == name);
            var work = Path.Combine(Path.GetTempPath(), "cpm-ishape-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
            File.Copy(model, work);
            try
            {
                var engine = new OfflineEtabs();
                engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                HandModel.Tools["define_table_rows"].Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { table = DefineTables.SapFrameGeneral, name, rows = new[] { new Dictionary<string, object> {
                    ["Material"] = steel["Material"], ["Shape"] = "I/Wide Flange", ["t3"] = "0.5", ["t2"] = "0.2", ["tf"] = "0.016", ["tw"] = "0.01", ["t2b"] = "0.2", ["tfb"] = "0.016", ["FilletRadius"] = "0", ["I3Mod"] = "0.9" } } })).RootElement, engine);
                var said = engine.SaveIntoOpenedFile() ?? "";
                Check(said.StartsWith("Saved", StringComparison.Ordinal), said);
                var after = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(work)).Text)["FRAME SECTION PROPERTIES 01 - GENERAL"];
                var back = after.FirstOrDefault(r => r["SectionName"] == name);
                Check(back is not null && back["Shape"] == "I/Wide Flange" && after.FindIndex(r => r["SectionName"] == name) == place && after.Count == rows.Count, $"{name} read back: " + (back is null ? "none" : string.Join(" ", back.Select(kv => kv.Key + "=" + kv.Value))));
                static bool Near(string v, double w) => Math.Abs(double.Parse(v, System.Globalization.CultureInfo.InvariantCulture) - w) <= 1e-12 * Math.Abs(w);
                Check(back is not null && Near(back["Area"], 0.01108) && Near(back["I33"], 0.00046036549333333335) && Near(back["TorsConst"], 6.725082133333335E-07) && Near(back["I3Mod"], 0.9), $"{name}'s properties are P7's: " + (back is null ? "" : string.Join(" ", back.Select(kv => kv.Key + "=" + kv.Value))));
            }
            finally { File.Delete(work); }
        });

        // A steel channel, tee and angle written into the .SDB as SAP2000 26.3 saved CPM-CHN, CPM-TEE and CPM-ANG (P4,
        // 2026-12-14): every number field of those records, the known gaps (Ahmed's card, 2026-12-14) within their size.
        yield return ($"sdb commands: a tee and angle made from their rows are SAP2000's own P4 records, a channel the API's, on {Path.GetFileName(model)}, and one from the form is saved and read back", () =>
        {
            var p4 = new (string Name, string Shape, double D, double B, double Tf, double Tw, (int At, double Value, double Gap)[] Want, double Notional)[]
            {
                ("CPM-ANG", "Angle", 0.1, 0.1, 0.01, 0.01, [(22, 0.021315789473684215, 0), (23, -0.02131578947368421, 0), (24, 0.02316366258111031, 0), (25, -0.023163662581110314, 0),
                    (27, 0.0019000000000000002, 0), (28, 6.088333333333335E-08, 0), (29, 1.800043859649123E-06, 0), (30, 1.8000438596491232E-06, 0), (31, 0.001, 0), (32, 0.001, 0),
                    (33, 4.547500000000001E-05, 0), (34, 4.547500000000001E-05, 0), (35, 0.03077972555235809, 0), (36, 0.030779725552358094, 0), (39, 0.028684210526315788, 0), (40, 0.02868421052631579, 0),
                    (43, 2.5240467404674046E-05, 0), (44, 6.275382262996942E-05, 0), (45, 6.275382262996943E-05, 0), (46, 2.524046740467405E-05, 0),
                    (47, 1.0657894736842106E-06, 0), (48, 2.865833333333334E-06, 0), (49, 7.342543859649127E-07, 0), (54, 2.356194490192345, 0), (62, 0, 0), (63, 4.763194444444446E-11, 0)], 0.0095),
                ("CPM-TEE", "Tee", 0.2, 0.15, 0.012, 0.008, [(22, 0, 0), (23, 0.048479418886198555, 0), (24, 0, 0), (25, 0.045283475504850706, 0),
                    (27, 0.003304, 0), (28, 1.1577429333333333E-07, 0), (29, 1.2645085933817598E-05, 0), (30, 3.3830213333333327E-06, 0), (31, 0.0016, 0), (32, 0.0014999999999999998, 0),
                    (33, 0.00015202997333333337, 0), (34, 7.0508E-05, 0), (35, 0.061864409685861745, 0), (36, 0.03199870104304692, 0), (39, 0, 0), (40, 0.05152058111380145, 0),
                    (43, 0.0002454375641820974, 0), (44, 8.516389698096388E-05, 0), (45, 4.5106951111111105E-05, 0), (46, 4.5106951111111105E-05, 0),
                    (47, 0, 0), (54, 0, 0), (62, 0, 0), (63, 1.4434190577777776E-10, 0)], 0.00944),
            };
            // P5's unequal angle and second tee, torsion constants SAP2000's own; a channel and an angle with two leg thicknesses
            // are refused until their warping constants are learnt.
            foreach (var (shape, d, b, tf, tw, j) in new[] { ("Angle", 0.15, 0.09, 0.01, 0.01, 7.421666666666667e-08), ("Tee", 0.25, 0.2, 0.015, 0.01, 2.9671458333333326e-07), ("Tee", 0.1, 0.1, 0.008, 0.006, 2.315522666666667e-08),
                // A web thicker than the flange: the API's CPM-ZT0 and ZT12, and DC-T1 (2026-12-23).
                ("Tee", 0.3499, 0.2652, 0.0162, 0.0189, 1.1153452223835E-06), ("Tee", 0.2928, 0.1627, 0.0085, 0.0092, 1.0624411343366668E-07), ("Tee", 0.8, 0.6, 0.2, 0.3, 0.0066235) })
            {
                var x = SdbSave.ShapedFields(SdbSave.ShapeCode(shape)!.Value, new() { ["t3"] = d.ToString("R", CultureInfo.InvariantCulture), ["t2"] = b.ToString("R", CultureInfo.InvariantCulture), ["tf"] = tf.ToString("R", CultureInfo.InvariantCulture), ["tw"] = tw.ToString("R", CultureInfo.InvariantCulture) })!;
                Check(Math.Abs(x["J"] - j) <= 1e-12 * j, $"{shape} {d}x{b}: J SAP2000 {j:R}, made {x["J"]:R}");
            }
            // Channels and angles of two thicknesses as SAP2000 26.3's API gave them (pc-captures/tonight/sap-sectprops.csv,
            // 2026-12-14): a channel's area, I33, torsion and warping constants to the last digits; an angle's torsion
            // and warping constants with two thicknesses too (2026-12-23).
            foreach (var (name, d, b, tf, tw, area, i33, j, cw) in new[] {
                ("CPM-ZC0", 0.215, 0.1097, 0.0149, 0.0046, 0.004120980000000001, 3.521878228659998E-05, 2.2713504118199998E-07, 3.9141805133761195E-08),
                ("CPM-ZC1", 0.3415, 0.0668, 0.018, 0.0043, 0.00371845, 7.31988025427083E-05, 2.2365314801233328E-07, 3.19065420854035E-08),
                ("CPM-ZC10", 0.3802, 0.0768, 0.018, 0.0145, 0.0077557, 0.00014002654996433323, 5.950043252083334E-07, 7.417057423360451E-08),
                ("CPM-ZC11", 0.224, 0.1085, 0.0087, 0.0134, 0.00465634, 3.173711912753335E-05, 2.0415513251533336E-07, 3.6512010813996756E-08),
                ("CPM-ZC12", 0.3876, 0.0659, 0.0121, 0.0072, 0.00421126, 8.502981878113331E-05, 1.1347593035533331E-07, 3.652642767904804E-08) })
            {
                var x = SdbSave.ShapedFields(2, new() { ["t3"] = d.ToString("R", CultureInfo.InvariantCulture), ["t2"] = b.ToString("R", CultureInfo.InvariantCulture), ["tf"] = tf.ToString("R", CultureInfo.InvariantCulture), ["tw"] = tw.ToString("R", CultureInfo.InvariantCulture) });
                Check(x is not null, name + " is refused");
                foreach (var (k, want) in new[] { ("Area", area), ("I33", i33), ("J", j), ("Cw", cw) })
                    Check(x is not null && Math.Abs(x[k] - want) <= 1e-12 * want, $"{name} {k}: SAP2000 {want:R}, made {(x is null ? double.NaN : x[k]):R}");
            }
            foreach (var (d, b, tf, tw, j, cw) in new[] { (0.1233, 0.1852, 0.0049, 0.024, 5.226341561123334E-07, 4.0073703717524986E-10), (0.1994, 0.1631, 0.0077, 0.014, 1.968688995723333E-07, 4.4066909121984963E-10), (0.0812, 0.1491, 0.0175, 0.012, 2.8568102937500004E-07, 3.525859107019602E-10) })
            {
                Check(Math.Abs(SdbSave.AngleTorsion(d, b, tf, tw) - j) <= 1e-12 * j, $"angle {d}x{b} tf {tf} tw {tw}: J SAP2000 {j:R}, made {SdbSave.AngleTorsion(d, b, tf, tw):R}");
                var l = SdbSave.ShapedFields(4, new() { ["t3"] = d.ToString("R", CultureInfo.InvariantCulture), ["t2"] = b.ToString("R", CultureInfo.InvariantCulture), ["tf"] = tf.ToString("R", CultureInfo.InvariantCulture), ["tw"] = tw.ToString("R", CultureInfo.InvariantCulture) })!;
                Check(l["J"] == SdbSave.AngleTorsion(d, b, tf, tw) && Math.Abs(l["Cw"] - cw) <= 1e-12 * cw, $"angle {d}x{b}: Cw SAP2000 {cw:R}, made {l["Cw"]:R}");
            }
            var file = ProgramFile.Read(model);
            var rows = CsiTableText.Parse(SdbModel.S2k(file).Text)["FRAME SECTION PROPERTIES 01 - GENERAL"];
            var steel = rows.FirstOrDefault(r => r.GetValueOrDefault("Shape") is "I/Wide Flange" or "Box/Tube" or "Pipe" && r.GetValueOrDefault("FromFile") != "Yes");
            if (steel is null) return;
            foreach (var (name, shape, d, b, tf, tw, want, notional) in p4)
            {
                var row = new Dictionary<string, string> { ["t3"] = d.ToString("R", CultureInfo.InvariantCulture), ["t2"] = b.ToString("R", CultureInfo.InvariantCulture),
                    ["tf"] = tf.ToString("R", CultureInfo.InvariantCulture), ["tw"] = tw.ToString("R", CultureInfo.InvariantCulture), ["FilletRadius"] = "0" };
                var code = SdbSave.ShapeCode(shape) ?? throw new Exception(shape + ": no shape code");
                var fields = SdbSave.ShapedFields(code, row) ?? throw new Exception(name + ": no fields");
                var m = ProgramModel.Open(file);
                new SdbEdits(m).AddShapedSection(name, steel["SectionName"], code, fields);
                var rec = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(1).Field("FrameSections")!.Items!.First(x => x.Field("Name")!.Text == name);
                Check(rec.Field("Shape")!.Number == code, $"{name} shape {rec.Field("Shape")!.Number}");
                Check(rec.Items![18].Double == 0 && rec.Items[15].Double == 0 && rec.Items[16].Double == 0, $"{name}: fillet, T2b or Tfb kept from the copy");
                foreach (var (at, value, gap) in want)
                {
                    var got = rec.Items[at].Double;
                    Check(Math.Abs(got - value) <= Math.Max(gap, 1e-9) * Math.Abs(value) + 1e-15, $"{name} field {at}: SAP2000 {value:R}, made {got:R}");
                }
                var td = rec.Field("TimeDependent")!.Items![1].Double;
                Check(Math.Abs(td - notional) <= 1e-12, $"{name} notional size: SAP2000 {notional}, made {td}");
                var read = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(m.Write())).Text)["FRAME SECTION PROPERTIES 01 - GENERAL"].First(r => r["SectionName"] == name);
                Check(read["Shape"] == shape && read["t3"] == row["t3"] && read["tw"] == row["tw"] && read["FilletRadius"] == "0", $"{name} read: " + string.Join(" ", read.Select(kv => kv.Key + "=" + kv.Value)));
            }
            var work = Path.Combine(Path.GetTempPath(), "cpm-open-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
            File.Copy(model, work);
            try
            {
                var engine = new OfflineEtabs();
                engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                HandModel.Tools["define_table_rows"].Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { table = DefineTables.SapFrameGeneral, name = "CPM-L100", rows = new[] { new Dictionary<string, object> {
                    ["Material"] = steel["Material"], ["Shape"] = "Angle", ["t3"] = "0.1", ["t2"] = "0.1", ["tf"] = "0.01", ["tw"] = "0.01", ["FilletRadius"] = "0" } } })).RootElement, engine);
                var said = engine.SaveIntoOpenedFile() ?? "";
                Check(said.StartsWith("Saved", StringComparison.Ordinal), said);
                var back = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(work)).Text)["FRAME SECTION PROPERTIES 01 - GENERAL"].FirstOrDefault(r => r["SectionName"] == "CPM-L100");
                Check(back is not null && back["Shape"] == "Angle" && back["t3"] == "0.1" && back["tw"] == "0.01", "CPM-L100 read back: " + (back is null ? "none" : string.Join(" ", back.Select(kv => kv.Key + "=" + kv.Value))));
            }
            finally { File.Delete(work); }
        });

        // Aluminum's tiles and the concrete Tube open the steel shape's form with that family's materials, and the section is
        // the steel shape's record in that material, as SAP2000 26.3 saved CPM-ALI and CPM-CTUBE (P10, 2026-12-14).
        yield return ($"sdb commands: a concrete Tube from its tile is written into {Path.GetFileName(model)} as SAP2000's Box/Tube record of that material, and the Aluminum and concrete Tube tiles are open", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("\"Aluminum\": [[\"I Section\", \"Steel I/Wide Flange\"], [\"Channel\", \"Steel Channel\"], [\"Tee\", \"Steel Tee\"], [\"Angle\", \"Steel Angle\"], [\"Pipe\", \"Steel Pipe\"], [\"Tube\", \"Steel Tube\"]]")
                && html.Contains("[\"Tube\", \"Steel Tube\"], [\"Trapezoidal\"") && html.Contains("family === \"Concrete\""), "the Aluminum and concrete Tube tiles are not open");
            var rows = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(model)).Text);
            var conc = rows["MATERIAL PROPERTIES 01 - GENERAL"].FirstOrDefault(r => r.GetValueOrDefault("Type") == "Concrete")?["Material"];
            if (conc is null || !rows["FRAME SECTION PROPERTIES 01 - GENERAL"].Any(r => r.GetValueOrDefault("Shape") == "Box/Tube" && r.GetValueOrDefault("FromFile") != "Yes")) return;
            var work = Path.Combine(Path.GetTempPath(), "cpm-ctube-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
            File.Copy(model, work);
            try
            {
                var engine = new OfflineEtabs();
                engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                var j = HandModel.Tools["define_frame_shape"].Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { name = "CPM-CTUBE", shape = "Steel Tube", material = conc,
                    dims = new Dictionary<string, double> { ["D"] = 0.1524, ["B"] = 0.1016, ["TF"] = 0.00635, ["TW"] = 0.00635 } })).RootElement, engine);
                var said = engine.SaveIntoOpenedFile() ?? "";
                Check(said.StartsWith("Saved", StringComparison.Ordinal), said);
                var back = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(work)).Text)["FRAME SECTION PROPERTIES 01 - GENERAL"].FirstOrDefault(r => r["SectionName"] == "CPM-CTUBE");
                Check(back is not null && back["Shape"] == "Box/Tube" && back["Material"] == conc && back["t3"] == "0.1524" && back["tf"] == "0.00635", "CPM-CTUBE read back: " + (back is null ? "none" : string.Join(" ", back.Select(kv => kv.Key + "=" + kv.Value))));
                // SAP2000's own numbers for this tube (P10 CPM-CTUBE).
                foreach (var (k, v) in new[] { ("Area", 0.0030645100000000003), ("TorsConst", 1.0185432860205594E-05), ("I33", 9.770599141558331E-06), ("I22", 5.140024531758334E-06), ("AS2", 0.00193548), ("AS3", 0.00129032) })
                    Check(Math.Abs(double.Parse(back![k], CultureInfo.InvariantCulture) - v) <= 1e-9 * v, $"CPM-CTUBE {k}: SAP2000 {v:R}, written {back[k]}");
            }
            finally { File.Delete(work); }
        });

        // SAP2000's Cold Formed Pipe and Box tiles (P10, 2026-12-14): their rows are SAP2000's own words, and a .SDB model
        // is saved with them and reads them back with SAP2000's own properties (2026-12-23).
        yield return ($"sdb commands: a Cold Formed Pipe row keeps SAP2000's words and {Path.GetFileName(model)} saves it", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("[\"I Section\", \"Sap Cold Formed I\"], [\"Tee Section\", \"Sap Cold Formed T\"], [\"Angle Section\", \"Sap Cold Formed L\"], [\"Box section\", \"Sap Cold Formed Box\"], [\"Pipe section\", \"Sap Cold Formed Pipe\"]") && html.Contains("\"Half Top Flange Width (B)\"") && html.Contains("\"Lip Depth (d)\"") && html.Contains("title: \"Cold Formed Pipe Section\"") && html.Contains("\"Outside Diameter (D)\""), "the Cold Formed Pipe and Box tiles are not open");
            Check(html.Contains("calc: [\"Cold Formed Box\", {}]") && !html.Contains("spec.dimsOf"), "the Cold Formed forms do not use SAP2000's own properties");
            var work = Path.Combine(Path.GetTempPath(), "cpm-cf-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
            File.Copy(model, work);
            try
            {
                var engine = new OfflineEtabs();
                engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                var mat = engine.Model.Materials.First(m => !m.IsConcrete).Name;
                HandModel.Tools["define_table_rows"].Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { table = DefineTables.SapFrameGeneral, name = "CPM-CFPIPE", rows = new[] { new Dictionary<string, object> {
                    ["Material"] = mat, ["Shape"] = "Cold Formed Pipe", ["t3"] = "0.2286", ["tw"] = "0.001524", ["Area"] = "0.001087191567151591", ["TorsConst"] = "1.4014853250301456E-05", ["I33"] = "7.007426625150728E-06", ["I22"] = "7.007426625150728E-06" } } })).RootElement, engine);
                var text = CsiProMax.S2k.S2kWriter.Write(engine.Model).Text;
                Check(text.Contains("SectionName=CPM-CFPIPE") && text.Contains("Shape=\"Cold Formed Pipe\""), "the .s2k has no Cold Formed Pipe row");
                engine.SaveIntoOpenedFile();
                var back = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(work)).Text)["FRAME SECTION PROPERTIES 01 - GENERAL"].FirstOrDefault(r => r.GetValueOrDefault("SectionName") == "CPM-CFPIPE") ?? throw new Exception("the saved .SDB has no CPM-CFPIPE");
                Check(back["Shape"] == "Cold Formed Pipe" && Math.Abs(double.Parse(back["TorsConst"], CultureInfo.InvariantCulture) / 1.4014853250301456E-05 - 1) < 1e-6, "not read back: " + back["Shape"] + " " + back["TorsConst"]);
            }
            finally { File.Delete(work); }
        });

        // SAP2000's girder tiles (P10 2026-12-14 pictures): Hybrid U, Precast Super-T and Precast Box keep their own rows
        // ("12 - Hybrid Steel U Section", "17 - PCC Super-T", "18 - PCC Box Girder") beside the General row, in SAP2000's words.
        yield return ($"sdb commands: the Hybrid U, Super-T and Box girder rows keep SAP2000's words and {Path.GetFileName(model)} refuses them by name", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("[\"Hybrid U\", \"Sap Hybrid U Girder\"]") && html.Contains("[\"Precast Super-T\", \"Sap PC Conc Super-T Girder\"], [\"Precast Box\", \"Sap PC Conc Box Girder\"]")
                && html.Contains("\"Web Spacing at Top (CL to CL)\"") && html.Contains("\"Lip (Web CL to Flange Edge)\"") && html.Contains("\"Right Web Thickness (twr)\"") && html.Contains("Define BLmax and BRmax"), "the girder tiles are not open");
            Check(html.Contains("const sapGirderRefused = true;") && html.Contains("if (sapGirderRefused) return formError(d, `${name} is not written"), "the girder forms write estimated properties (exact or refused)");
            var work = Path.Combine(Path.GetTempPath(), "cpm-gird-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
            File.Copy(model, work);
            try
            {
                var engine = new OfflineEtabs();
                engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                var steel = engine.Model.Materials.First(m => !m.IsConcrete).Name;
                void Rows(string table, string name, Dictionary<string, object> row) =>
                    HandModel.Tools["define_table_rows"].Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { table, name, rows = new[] { row } })).RootElement, engine);
                Rows(DefineTables.SapFrameGeneral, "CPM-HYU", new() { ["Material"] = steel, ["Shape"] = "Hybrid U Girder", ["t3"] = "1.3208", ["t2"] = "2.0066", ["Area"] = "0.16378170336684744", ["TorsConst"] = "9.793597065137193E-05", ["I33"] = "0.047096928927525344", ["I22"] = "0.06427039463950059" });
                Rows("Frame Section Properties 12 - Hybrid Steel U Section", "CPM-HYU", new() { ["WebMat"] = steel, ["TFMat"] = steel, ["BFMat"] = steel, ["D1"] = "1.2192", ["B1"] = "1.6256", ["B2"] = "1.2192", ["B3"] = "0.381", ["B4"] = "0.0381", ["tw"] = "0.0254", ["tf"] = "0.0508", ["tfb"] = "0.0508" });
                var text = CsiProMax.S2k.S2kWriter.Write(engine.Model).Text;
                Check(text.Contains("Shape=\"Hybrid U Girder\"") && text.Contains("SectionName=CPM-HYU   WebMat=" + steel), "the .s2k has no Hybrid U rows");
                var before = File.ReadAllBytes(work);
                string said;
                try { said = engine.SaveIntoOpenedFile() ?? ""; } catch (Exception e) { said = e.Message; }
                Check(!said.StartsWith("Saved", StringComparison.Ordinal) && said.Contains("CPM-HYU"), "not refused by name: " + said);
                Check(File.ReadAllBytes(work).SequenceEqual(before), "the .SDB changed after a refusal");
            }
            finally { File.Delete(work); }
        });

        // SAP2000's Assign > Paste Assigns submenu and Frame Assigns Paste Options (pictured 2026-12-14): a ticked box pastes
        // the copied frame's own table rows (here P-Delta Force) onto the selected frames, as the form sends them.
        yield return ($"sdb commands: Paste Assigns > Frame/Cable/Tendon pastes the copied frame's P-Delta Force rows on {Path.GetFileName(model)}", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("it(\"Frame/Cable/Tendon...\", \"pasteF\")") && html.Contains("Frame Assigns Paste Options (Copied From Frame ") && html.Contains("[\"Veh Resp Comp\",") && html.Contains("<legend>Selected Load Patterns</legend>")
                && html.Contains("pasteF: () => hmSapPasteFrame()"), "the Paste Assigns submenu or its frame form is missing");
            var work = Path.Combine(Path.GetTempPath(), "cpm-paste-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
            File.Copy(model, work);
            try
            {
                var engine = new OfflineEtabs();
                engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                var frames = engine.Frames().Select(f => f.Name).Take(2).ToArray();
                const string T = "Frame P-Delta Force Assignments";
                var row = new Dictionary<string, object> { ["CoordSys"] = "GLOBAL", ["Direction"] = "X", ["Force"] = "12.5" };
                HandModel.Tools["assign_frame_data"].Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { objects = new[] { frames[0] }, tables = new Dictionary<string, object> { [T] = new[] { row } } })).RootElement, engine);
                JsonNode? Of(string n) => ((JsonObject)PropertyTools.All.Single(x => x.Name == "property_definitions").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { objects = new[] { n } })).RootElement, engine))["objects"]?[0];
                var copied = Of(frames[0])?["tables"]?[T] ?? throw new Exception("the copied frame has no P-Delta Force rows");
                HandModel.Tools["assign_frame_data"].Invoke(JsonDocument.Parse(new JsonObject { ["objects"] = new JsonArray(frames[1]), ["tables"] = new JsonObject { [T] = copied.DeepClone() } }.ToJsonString()).RootElement, engine);
                var pasted = Of(frames[1])?["tables"]?[T]?.ToJsonString() ?? "";
                Check(pasted.Contains("12.5") && pasted.Contains("GLOBAL"), "not pasted: " + pasted);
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

        // Two values of the file were lost and the save refused (the 0.5.2 test on s5.sdb, 2027-01-01): an area's axis angle and material
        // overwrite when it was reversed, and the start from zero of a new modal history and hyperstatic case copied from one that starts from P-DELTA.
        yield return ($"sdb commands: a reversed area of {Path.GetFileName(model)} keeps its axis angle and material, and new modal history and hyperstatic cases start from zero", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-kept-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
            File.Copy(model, work);
            try
            {
                var engine = new OfflineEtabs();
                engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                void Tool(string tool, object args) => HandModel.Tools[tool].Invoke(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, engine);
                void Save() { var said = engine.SaveIntoOpenedFile() ?? ""; Check(said.StartsWith("Saved", StringComparison.Ordinal), said); }
                var was = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(work)).Text);
                var area = was["AREA SECTION ASSIGNMENTS"].First(r => r.GetValueOrDefault("Section") != "None")["Area"];
                var areaName = engine.Areas().Select(x => x.Name).First(n => n == area || n.StartsWith(area + "@", StringComparison.Ordinal));
                var material = engine.Model.Materials.First(m => m.IsConcrete).Name;
                Tool("assign_shell_data", new { objects = new[] { areaName }, tables = new Dictionary<string, object> { ["Area Assignments - Local Axes"] = new[] { new { Angle = "30" } }, ["Area Assignments - Material Overwrites"] = new[] { new { Material = material } } } });
                Save();
                Tool("reverse_objects", new { objects = new[] { areaName } });
                var modal = was["LOAD CASE DEFINITIONS"].First(r => r["Type"] == "LinModal")["Case"];
                Tool("define_function", new { kind = "history", name = "CPM-TH", from = "sine", period = 0.5, cycles = 4, amplitude = 0.2 });
                Tool("define_load_case", new { name = "CPM-THX", type = "Linear Modal History", modal_case = modal, steps = 10, step_size = 0.1, loads = new[] { new { accel = "U1", factor = 1, function = "CPM-TH" } } });
                Tool("add_load_pattern", new { name = "CPM-PTF", type = "Prestress-Final", self_weight = 0 });
                Tool("define_hyperstatic_case", new { name = "CPM-HYP", base_case = "CPM-PTF" });
                Save();
                var back = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(work)).Text);
                string Of(string t, string k, string n, string f) => back[t].Where(r => r[k] == n).Select(r => r.GetValueOrDefault(f)).FirstOrDefault() ?? "none";
                Check(Of("AREA LOCAL AXES ASSIGNMENTS 1 - TYPICAL", "Area", area, "Angle") == "30", "the axis angle read back: " + Of("AREA LOCAL AXES ASSIGNMENTS 1 - TYPICAL", "Area", area, "Angle"));
                Check(Of("AREA SECTION ASSIGNMENTS", "Area", area, "MatProp").Equals(material, StringComparison.OrdinalIgnoreCase), "the material read back: " + Of("AREA SECTION ASSIGNMENTS", "Area", area, "MatProp"));
                foreach (var c in new[] { "CPM-THX", "CPM-HYP" }) Check(Of("LOAD CASE DEFINITIONS", "Case", c, "InitialCond") == "Zero", $"{c} starts from {Of("LOAD CASE DEFINITIONS", "Case", c, "InitialCond")}");
            }
            finally { File.Delete(work); }
        });
    }
}
