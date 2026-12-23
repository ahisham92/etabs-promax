using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

/// <summary>
/// SAP2000 26.3's Define > Section Properties > Hinge Properties forms as pictured on the PC (field/reference-forms/
/// sap2000/Define/Hinge Properties, Add New 1 to 14, 2026-12-17), and each button that changes the model run as the form
/// sends it on fresh copies of Ahmed's real .SDB files, saved into the .SDB and read back (Ahmed 2026-12-17: "you test all
/// buttons and every single thing created or amended or deleted correct"). CPM_SAP_BUTTONS = the .SDB files.
/// </summary>
static class SapHingeFormTests
{
    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sap2000 forms: the hinge property forms are SAP2000 26.3's own, as pictured (Add New 4 to 14)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var w in new[]
            {
                // Interacting P-M2-M3 and M2-M3 (4, 7), Hinge Interaction Surface (5), Moment Rotation Data (6).
                "Frame Hinge Property Data for ${esc(name)} - ${esc(type)}", "<legend>Scale Factor for Rotation (SF)</legend>", "SF is Yield Rotation per ASCE 41-13 Eqn. 9-2", "(Steel Objects Only)",
                "Moment Rotation Dependence is Circular", "Moment Rotation Dependence is Doubly Symmetric about M2 and M3", "Moment Rotation Dependence has No Symmetry", "Requirements for Specified Symmetry Condition",
                "Specify curve at angle of 0°.", "<legend>Axial Forces for Moment Rotation Curves</legend>", "Modify/Show Axial Force Values...", "<legend>Curve Angles for Moment Rotation Curves</legend>", "Modify/Show Angles...",
                "Modify/Show Moment Rotation Curve Data...", "Interaction Surface Data...", "Hinge Interaction Surface for ${esc(name)} - ${esc(type)}", "Default from Material Property of Associated Line Object",
                "Steel, AISC-LRFD Equations H1-1a and H1-1b with phi = 1", "Steel, ASCE 41-13 Equation 9-4", "Concrete, ACI 318-02 with phi =1", "Define/Show User Interaction Surface...", "<legend>Axial Load - Displacement Relationship</legend>",
                "Proportional to Moment - Rotation", "Elastic - Perfectly Plastic", "Moment Rotation Data for ${esc(name)} - ${esc(type)}", "<th>Moment/Yield Mom</th><th>Rotation/SF</th>", "Copy Curve Data", "Paste Curve Data",
                "<legend>Acceptance Criteria (Plastic Deformation / SF)</legend>", "Show Acceptance Points on Current Curve", "<legend>Moment Rotation Information</legend>", "Total Number of Curves", "<legend>Angle Is Moment About</legend>",
                "= About ${m} Axis", "Highlight Current Curve", "[\"B\", 1, 0], [\"C\", 1.25, 6], [\"D\", 0.2, 6], [\"E\", 0.2, 8]",
                // Fiber P-M2-M3 (8).
                "<legend>Fiber Definition Options</legend>", "Default From Section", "Define/Show Fibers...", "sapHingePic(st, \"fiberLen\", 0.1)",
                // Parametric Concrete (9 to 13) and Steel (14).
                "Hinge Property Data for a Parametric ${kind} P-M2-M3 Hinge  (${esc(name)})", "Relative Hinge Length", "<legend>Force Scale Factors</legend>", "Use Yield Forces", "<legend>Deformation Scale Factors</legend>", "Use Yield Deformations",
                "Modify/Show Yield Surface Shape Parameters...", "Modify/Show Force-Deformation Relationship...", "Yield Surface Shape for Parametric P-M2-M3 Hinge", "P Exponent for P-M2 Interaction", "Tension,  AlphaT2", "Compression,  AlphaC3",
                "M Exponent for M-M Interaction", "AlphaT2: \"2\", AlphaC2: \"2\", AlphaT3: \"2\", AlphaC3: \"2\", Beta: \"1.1\", Gamma: \"1.4\"", "<legend>2-D Interaction Curve</legend>", "Force-Deformation Data for Parametric ${kind} P-M2-M3 Hinge",
                "Include Strength Loss&nbsp; (M2 and M3 only)", "Axial Force at Balance Point/Comp SF", "Force - Deformation Data&nbsp; (For Information Only - Not Editable -${program === \"sap2000\" ? \" \" : \"\"}Edit Parameters on Left Side of Form)", "Modify/Show Cyclic Degradation Parameters...",
                "Modify/Show Deformation Capacities...", "Cyclic Degradation Parameters for Parametric P-M2-M3 Hinge", "Based on BUCDE Points", "Energy<br>Degradation Factor", "Deformation Capacity for Parametric ${kind} P-M2-M3 Hinge",
                "Independent of ${dep}", "Dependent on ${dep}", "P and V Values on which Capacity Depends", "Deformation Capacity/Deformation SF for Bending about Axis 3", "Ratio of Axis 2 Capacity to Axis 3 Capacity&nbsp; (same for all levels)",
                // The forms pictured 2026-12-22: steel hinge, axial forces, angles, fibers and the user interaction surface.
                "etHgYield(name, par)", "etHgParFD(name, par, !conc)", "This Number of Axial Force Values Is Specified", "This Number of Angles Is Specified", "Angle in Degrees", "Order Rows",
                "Specify curves at angles of 0° and 90°.", "Specify curves at angles of 0°, 90°, 180° and 270°.", "Define Fibers for Hinge ", "Overlay Section on Plot", "Clean Fiber Data", "Delete Incomplete Rows",
                "Fiber Hinge Properties for Hinge ", "Only one P-M2-M3 curve is specified.", "A minimum of 8 P-M2-M3 curves are specified.", "FDOverBAx: \"0.3\", FDOverBBend: \"0.3\"",
                // Frame sections pictured 2026-12-22: Cold Formed C, Z and Hat, Hybrid I, Precast I and U; Cover Plated I by name.
                "Cold Formed C Section", "Cold Formed Hat Section", "Cold Formed Z Section", "Angle of Lip (Gamma)", "Built Up Hybrid I-Section", "Include Top Plate", "Include Bottom Plate",
                "Precast Concrete I / Bulb Tee Girder", "Precast Concrete U Girder", "[\"Cover Plated I\", \"Cover\"]",
                // OK refuses by name what no SAP2000 save shows.
                "why = sapHingeRefused(type, beh, own);", "no SAP2000 save shows where it goes in a .SDB yet.",
            })
                if (!html.Contains(w, StringComparison.Ordinal)) throw new Exception("the hinge forms lack " + w);
        });
        yield return ("sap2000 hinge form: each other hinge type left at its defaults gives the rows the .SDB is written with (S10, P1)", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var at = html.IndexOf("const sapHingeKindRows = {", StringComparison.Ordinal) + "const sapHingeKindRows = ".Length;
            using var js = JsonDocument.Parse(html[at..(html.IndexOf("};", at, StringComparison.Ordinal) + 1)]);
            foreach (var kind in SdbEdits.HingeKinds.Where(k => k.What != "Fiber P-M3"))   // S10's was made by table and is blank
            {
                var tables = js.RootElement.GetProperty(kind.What);
                Check(tables.EnumerateObject().Count() == kind.Tables.Length, kind.What + ": the form has other tables");
                foreach (var (table, rows) in kind.Tables)
                    Check(tables.GetProperty(table.Split(' ')[2].ToLowerInvariant()).EnumerateArray().Select(r => r.GetString()!.Replace('\'', '"')).SequenceEqual(rows), $"{kind.What}: the form's {table} rows are not the .SDB's");
            }
        });
        foreach (var model in (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var name = Path.GetFileName(model);
            yield return ($"sap2000 hinge form: Add New Property (Steel, Moment M3) OK adds the hinge on {name}, read back from the .SDB", () => Copy(model, work =>
            {
                var e = Open(work);
                Add(e, "CPM-FH1");
                Saved(e);
                Check(Rows(work, "HINGES DEF 01 - OVERVIEW", "CPM-FH1").Single().GetValueOrDefault("DOFType") is { } dof && dof.Contains("M3", StringComparison.Ordinal), "the hinge's overview row is not read back");
                Check(Rows(work, "HINGES DEF 03 - NONINTERACTING - DEFORM CONTROL - FORCE-DEFORM", "CPM-FH1").Count == 9, "the hinge's nine points are not read back");
            }));
            // The rows OK sends for these types: the overview, then the type's own tables with AssignHinge and, where the table names one, its type.
            yield return ($"sap2000 hinge form: OK on each other hinge type at its defaults saves into {name}, read back from the .SDB", () => Copy(model, work =>
            {
                var e = Open(work);
                var kinds = SdbEdits.HingeKinds.Where(k => k.What != "Fiber P-M3").ToArray();
                for (var i = 0; i < kinds.Length; i++)
                {
                    var force = kinds[i].What.StartsWith("Force Controlled ", StringComparison.Ordinal);
                    var dof = force ? kinds[i].What["Force Controlled ".Length..] : kinds[i].What;
                    Call(e, "define_table_rows", new { table = "Hinges Def 01 - Overview", name = "CPM-K" + i, rows = new[] { new { AssignHinge = "No", DOFType = dof, Behavior = force ? "Force Controlled" : "Deformation Controlled" } } });
                    foreach (var (table, rows) in kinds[i].Tables)
                        Call(e, "define_table_rows", new { table, name = "CPM-K" + i, rows = rows.Select(r => { var c = CsiProMax.CsiTables.CsiTableText.Parse("TABLE:  \"T\"\n   " + r + "\n")["T"][0]; var d = new Dictionary<string, string>(c) { ["AssignHinge"] = "No" }; if (d.ContainsKey("DOFType")) d["DOFType"] = dof; return d; }) });
                }
                Saved(e);
                for (var i = 0; i < kinds.Length; i++)
                    foreach (var (table, rows) in kinds[i].Tables)
                        Check(Rows(work, table, "CPM-K" + i).Count == rows.Length, $"{kinds[i].What}: {table} is not read back");
            }));
            yield return ($"sap2000 hinge form: Modify/Show Property with a changed point is refused by name on {name}, the .SDB unchanged", () => Copy(model, work =>
            {
                var e = Open(work);
                Add(e, "CPM-FH1");
                Saved(e);
                e = Open(work);
                var pts = Pts().Select(r => new Dictionary<string, string>(r)).ToArray();
                pts[7]["Force"] = "0.3";
                Call(e, "define_table_rows", new { table = "Hinges Def 03 - Noninteracting - Deform Control - Force-Deform", name = "CPM-FH1", rows = pts.Select(r => { var c = new Dictionary<string, string>(r) { ["DOFType"] = "Moment M3" }; return c; }) });
                var before = File.ReadAllBytes(work);
                try { e.Save(); }
                catch (Exception ex) when (ex.Message.Contains("CPM-FH1", StringComparison.Ordinal)) { Check(before.AsSpan().SequenceEqual(File.ReadAllBytes(work)), "the .SDB changed"); return; }
                throw new Exception("a changed hinge was saved: " + e.LastSave);
            }));
            yield return ($"sap2000 hinge form: Delete Property takes the hinge out on {name}, read back from the .SDB", () => Copy(model, work =>
            {
                var e = Open(work);
                Add(e, "CPM-FH1");
                Saved(e);
                e = Open(work);
                foreach (var t in new[] { "Hinges Def 01 - Overview", "Hinges Def 02 - Noninteracting - Deform Control - General", "Hinges Def 03 - Noninteracting - Deform Control - Force-Deform", "Hinges Def 04 - Noninteracting - Deform Control - Acceptance" })
                    Call(e, "define_table_rows", new { table = t, name = "CPM-FH1", rows = Array.Empty<object>() });
                Saved(e);
                Check(Rows(work, "HINGES DEF 01 - OVERVIEW", "CPM-FH1").Count == 0 && Rows(work, "HINGES DEF 03 - NONINTERACTING - DEFORM CONTROL - FORCE-DEFORM", "CPM-FH1").Count == 0, "the hinge is still in the .SDB");
            }));
        }
    }

    // The rows Hinge Property Data's OK sends for a new Deformation Controlled Moment M3 hinge with the Steel defaults
    // (hmSapHingeProps: seed and the define_table_rows of each Hinges Def table).
    static Dictionary<string, string>[] Pts()
    {
        string[] p = ["-E", "-D", "-C", "-B", "A", "B", "C", "D", "E"];
        double[][] v = [[-0.2, -8], [-0.2, -6], [-1.25, -6], [-1, 0], [0, 0], [1, 0], [1.25, 6], [0.2, 6], [0.2, 8]];
        return [.. p.Select((n, i) => new Dictionary<string, string> { ["FDPoint"] = n, ["Force"] = N(v[i][0]), ["Displ"] = N(v[i][1]) })];
    }

    static void Add(OfflineEtabs e, string name)
    {
        const string dof = "Moment M3";
        Call(e, "define_table_rows", new { table = "Hinges Def 01 - Overview", name, rows = new[] { new { AssignHinge = "No", DOFType = dof, Behavior = "Deformation Controlled" } } });
        Call(e, "define_table_rows", new { table = "Hinges Def 02 - Noninteracting - Deform Control - General", name, rows = new[] { new { Symmetric = "Yes", BeyondE = "To Zero", FDType = "Moment-Rot", UseYldForce = "Yes", UseYldDispl = "Yes", LengthType = "Absolute", SSAbsLen = "1", HysType = "Isotropic", DOFType = dof, AssignHinge = "No" } } });
        Call(e, "define_table_rows", new { table = "Hinges Def 03 - Noninteracting - Deform Control - Force-Deform", name, rows = Pts().Select(r => new Dictionary<string, string>(r) { ["DOFType"] = dof, ["AssignHinge"] = "No" }) });
        var ac = new[] { ("IO", 2.0), ("LS", 4.0), ("CP", 6.0) };
        Call(e, "define_table_rows", new { table = "Hinges Def 04 - Noninteracting - Deform Control - Acceptance", name, rows = ac.Select(a => new Dictionary<string, string> { ["ACPoint"] = a.Item1, ["ACPos"] = N(a.Item2), ["ACNeg"] = N(-a.Item2), ["DOFType"] = dof, ["AssignHinge"] = "No" }) });
    }

    static string N(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }

    static void Copy(string model, Action<string> body)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-saphinge-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        File.Copy(model, work);
        try { body(work); }
        finally { File.Delete(work); }
    }

    static OfflineEtabs Open(string work) => new((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself")).Model);

    static void Saved(OfflineEtabs e)
    {
        e.Save();
        if (!e.LastSave.StartsWith("Saved", StringComparison.Ordinal) || e.LastSave.Contains("already holds", StringComparison.Ordinal)) throw new Exception("not saved: " + e.LastSave);
    }

    static void Call(OfflineEtabs e, string tool, object args)
    {
        var r = new CsiProMax.Tools.ModelTool(CsiProMax.Assistant.Tools.HandModel.Tools[tool]).Execute(new CsiProMax.ETABS.EtabsApp(e),
            new CsiProMax.Tools.ToolArgs(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(args))!));
        if (r.IsError) throw new Exception($"{tool} failed: " + r.Text[..Math.Min(300, r.Text.Length)]);
    }

    static List<Dictionary<string, string>> Rows(string work, string table, string hinge) =>
        [.. CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(work)).Text).GetValueOrDefault(table, []).Where(r => r.GetValueOrDefault("HingeName") == hinge)];
}
