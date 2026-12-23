/// <summary>
/// SAP2000 26.3's Define > Load Cases and Load Combinations as pictured on Ahmed's PC on 2026-12-17
/// (field/reference-forms/sap2000/Define/Load Cases and Load Combinations): the Engine's forms must carry SAP2000's own
/// titles, groups, buttons and words, and a Moving Load case is reached from Load Cases (the Define menu has no Moving
/// Load Cases item in SAP2000 26.3).
/// </summary>
static class SapCaseFormsTests
{
    static string Viewer() => File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));

    static string Body(string text, string start)
    {
        var at = text.IndexOf(start, StringComparison.Ordinal);
        if (at < 0) throw new Exception("no " + start);
        var end = text.IndexOf("\nasync function ", at + start.Length, StringComparison.Ordinal);
        var end2 = text.IndexOf("\nfunction ", at + start.Length, StringComparison.Ordinal);
        if (end < 0 || (end2 >= 0 && end2 < end)) end = end2;
        return end < 0 ? text[at..] : text[at..end];
    }

    static void Has(string body, string where, params string[] words)
    {
        var missing = words.Where(w => !body.Contains(w, StringComparison.Ordinal)).ToList();
        if (missing.Count > 0) throw new Exception(where + " lacks: " + string.Join(" | ", missing));
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sap forms: Define Load Cases is SAP2000 26.3's list (Click to:, Display Load Cases)", () =>
        {
            var v = Viewer();
            Has(Body(v, "async function hmSapCases()"), "Define Load Cases", "\"Define Load Cases\"", "Load Case Name", "Load Case Type", "Add New Load Case...", "Add Copy of Load Case...",
                "Modify/Show Load Case...", "Delete Load Case", "Display Load Cases", "Show Load Case Tree...", "define_moving_case", "define_hyperstatic_case");
            Has(Body(v, "async function hmCases()"), "hmCases", "if (program === \"sap2000\") return hmSapCases();");
        });
        yield return ("sap forms: Load Case Data has SAP2000 26.3's type list, groups and words for every type pictured", () =>
        {
            var v = Viewer();
            Has(Body(v, "const sapCaseFams"), "type list", "\"Static\", \"Staged Construction\", \"Multi-step Static\", \"Modal\", \"Response Spectrum\", \"Time History\", \"Moving Load\", \"Buckling\", \"Steady State\", \"Power Spectral Density\", \"Hyperstatic\"");
            Has(Body(v, "async function hmSapCase("), "Load Case Data", "\"Load Case Data - \"", "Set Def Name", "Notes", "Design...", "Stiffness to Use", "Initial Conditions",
                "Zero Initial Conditions - Unstressed State", "Zero Initial Conditions - Start from Unstressed State", "Stiffness at End of Nonlinear Case", "Continue from State at End of Nonlinear Case",
                "Continue from State at End of Modal History", "Loads from the Nonlinear Case are NOT included in the current case", "Loads from this previous case are included in the current case",
                "Loads Applied", "Load Pattern", "\"Accel\"", "Show Advanced Load Parameters", "Analysis Type", "Linear", "Nonlinear", "Mass Source", "MSSSRC1", "Previous",
                "Number of Modes", "Maximum Number of Modes", "Minimum Number of Modes", "Type of Modes", "Eigen Vectors", "Ritz Vectors", "Frequency Shift (Center)", "Cutoff Frequency (Radius)",
                "Convergence Tolerance", "1.000E-09", "Allow Automatic Frequency Shifting",
                "Modal Combination", "CQC", "SRSS", "Absolute", "GMC", "NRC 10 Percent", "Double Sum", "GMC  f1", "GMC  f2", "Periodic + Rigid Type", "Directional Combination", "CQC3",
                "Modal Load Case", "Use Modes from this Modal Load Case", "Standard - Acceleration Loading", "Advanced - Displacement Inertia Loading", "Diaphragm Eccentricity", "Eccentricity Ratio", "Override...",
                "Modal Damping", "Constant at ", "Modify/Show...", "Solution Type", "Modal", "Direct Integration", "Frequency Domain", "\"Direct\"", "History Type", "Transient", "Periodic", "Consider Collapse",
                "Time Step Data", "Number of Output Time Steps", "Output Time Step Size", "Use Modes from Case", "All Modal Loads Applied Use Modes from Case",
                "Geometric Nonlinearity Parameters", "P-Delta plus Large Displacements", "Load Application", "Full Load", "Results Saved", "Final State Only", "Nonlinear Parameters", "Default",
                "Time Integration", "Hilber-Hughes-Taylor", "Number of Buckling Modes", "Eigenvalue Convergence Tolerance", "Frequency Step Data", "First Frequency", "Last Frequency", "Number of Increments",
                "Set Additional Frequencies", "Hysteretic Damping", "Base Case", "Linear Case Name", "Reactions from this linear case are applied as loads to an unsupported structure for hyperstatic analysis.",
                "Stage Definition", "Duration<br>(Days)", "Provide<br>Output", "Output<br>Label", "User<br>Comments", "Expand Stage Definition", "Data For Stage", "Operation", "Object Type", "Object Name", "Age At Add",
                "Add Structure", "Expand Stage Data", "End of Final Stage", "Material Properties Are Time Dependent", "Staged Construction Staged Construction", "+ \" Multi-step Static\"", "Steady-State",
                "Paths, Vehicles and Vehicle Classes must first be defined in order for you to define a Moving Load Load Case.  Currently there are no Paths defined.", "Do you want to define Paths now?",
                "hmExtras(\"lanes\")", "hmExtras(\"mcases\", {name: null, after})", "define_load_case", "define_hyperstatic_case");
        });
        yield return ("sap forms: every wind code of SAP2000 26.3's list has its own form, and each box fills a field its table has (2026-12-22)", () =>
        {
            var v = Viewer();
            var codes = System.Text.RegularExpressions.Regex.Matches(Body(v, "const sapWindCodes")[..v[v.IndexOf("const sapWindCodes", StringComparison.Ordinal)..].IndexOf("]];", StringComparison.Ordinal)], "\\[\"[^\"]*\", \"([^\"]+)\"\\]").Select(m => m.Groups[1].Value).Where(c => c != "User").ToList();
            if (codes.Count != 30) throw new Exception("30 wind codes, not " + codes.Count);
            var at = v.IndexOf("const sapWindABCD", StringComparison.Ordinal);
            var forms = v[at..v.IndexOf("async function sapDiaphragms(", StringComparison.Ordinal)];
            // The ones made in a loop or from another's form are named by their year or their title.
            var missing = codes.Where(c => !forms.Contains("\"" + c + "\"", StringComparison.Ordinal) && !(c is "NBCC 2015" or "NBCC 2020" && forms.Contains("[\"2015\", \"2020\"]", StringComparison.Ordinal))).ToList();
            if (missing.Count > 0) throw new Exception("no wind form: " + string.Join(", ", missing));
            var fields = codes.SelectMany(c => CsiProMax.Model.SapLoadTables.Fields["Auto Wind - " + c]).ToHashSet(StringComparer.Ordinal);
            var used = System.Text.RegularExpressions.Regex.Matches(forms, "sw[NS]\\(\"([A-Za-z0-9]+)\",").Select(m => m.Groups[1].Value).Distinct().ToList();
            var strange = used.Where(f => !fields.Contains(f)).ToList();
            if (used.Count < 60 || strange.Count > 0) throw new Exception($"{used.Count} fields; not in SAP2000's wind tables: {string.Join(", ", strange)}");
            Has(v[at..], "wind forms", "Wind Exposure Width Data", "Calculate from Diaphragm Extents", "User Defined", "Trib Width", "Trib Depth", "Trib Height", "Override Diaphragm Eccentricities", "Overrides (Length)", "X-Dir<br>(Eccen Y)", "Y-Dir<br>(Eccen X)");
        });
        yield return ("etabs forms: the cracking options, the table window's Export and Display lists and the composite wall sketch are ETABS 23.2's (2026-12-22)", () =>
        {
            var v = Viewer();
            Has(v, "cracking options", "(program === \"safe\" || program === \"etabs\") && /Cracking/i.test(t)");
            Has(v, "table window", "\"In Word as RTF File\"", "\"In Text Editor\"", "\"In Text Editor w/ No Splits\"", "\"In Default Browser as HTML\"", "[\"Exit\", () => d.close()]");
            if (v.Contains("\"To Text File\"", StringComparison.Ordinal)) throw new Exception("Export has To Excel only");
            Has(v, "composite wall", "(wallForm ? wpic : pic)(wall)");
        });
        yield return ("sap forms: the five foundation types have SAP2000 26.3's forms, and their values are kept (2026-12-22)", () =>
        {
            var v = Viewer();
            Has(Body(v, "const sapFoundRows"), "foundation rows", "Pile Cap", "Overhang, Ox", "Number of Piles - Nx", "Pile Vertical Length, H", "Batter Angle Along X - Ax", "Pile End Spring", "Pier Pile", "Shaft is Hollow", "Wall Thickness, T", "Base Diameter, Db", "Base Length, Hb", "Set at column points");
            Has(v, "foundation sub-forms", "Pile End Restraint", "Translation Along Z (Vertical)", "Partial Fixity", "Quick Start Parameters", "Average Ks", "Ks Depth Ratio");
            foreach (var type in CsiProMax.Model.SapFoundations.PropertyTypes)
            {
                var strange = CsiProMax.Model.SapFoundations.Default(type).Keys.Except(CsiProMax.Model.SapFoundations.PropertyFields).ToList();
                if (strange.Count > 0) throw new Exception(type + ": " + string.Join(", ", strange));
                var why = CsiProMax.ProgramFiles.SdbEdits.FoundationRefusal(CsiProMax.Model.SapFoundations.Default(type));
                if ((why is null) == type.StartsWith("Pile", StringComparison.Ordinal)) throw new Exception(type + ": the .SDB save writes the footings and refuses the pile types by name; it said " + (why ?? "nothing"));
            }
        });
        yield return ("sap forms: Load Case Data's sub-forms are SAP2000 26.3's own, as pictured 2026-12-22, and every value is kept", () =>
        {
            var v = Viewer();
            Has(v, "the sub-forms", "dialog(\"Modal Damping\"", "<legend>${legend}</legend>", "\"Constant Damping for all Modes\"", "\"Interpolated Damping by Period or Frequency\"", "\"Mass and Stiffness Proportional Damping by Coefficient\"",
                "\"Modal Damping Overrides\"", "Interpolated by Period", "Interpolated by Frequency", "dialog(\"Nonlinear Parameters\"", "\"SolutionControl\"", "Static Period", "Energy Convergence Tolerance (Relative)",
                "Iterative Event-to-Event", "Maximum Total Steps (Static Only)", "Use Correction for Large Unbalance (Static Only)", "\"Target Force Iteration\"", "Continue Analysis If No Convergence", "Reset To Defaults",
                "dialog(\"Direct Integration Damping\"", "\"Viscous Proportional Damping\"", "Specify As Period Ratio, T / T_mode, for This Mode", "Include Additional Modal Damping", "Recalculate<br>Coefficients",
                "dialog(\"Time Integration Parameters\"", "Hilber - Hughes - Taylor", "Chung and Hulbert", "dialog(\"Hysteretic Damping\"", "Constant Hysteretic Damping for all Frequencies",
                "Additional Frequencies for ${name}", "Signed Fractional Deviation", "Frequency (Hz)", "dialog(\"Results Saved for Nonlinear Static Load Cases\"", "Two or More Times In Each Stage",
                "Minimum Number of Steps for Analysis of Time Dependent Items", "StagedConst: \"Staged Construction\", LinMSStat: \"Multi-step Static\", NonMSStat: \"Multi-step Static\", LinSteady: \"Steady-State\", LinPower: \"Power Spectral Density\"");
            Has(Body(v, "async function hmSapCase("), "Load Case Data", "Nonlinear Modal History (FNA)", "\"Time Factor\"", "\"Arrival Time\"", "\"Phase Angle\"", "\"Coord Sys\"", "Show Stages In Tree View...", "of ${stages.length}", "sapPut(t, name, now)");
        });
        yield return ("sap forms: a case's interpolated damping and a staged case, kept as SAP2000's rows, go into the .s2k as SAP2000 writes them (W2, W7)", () =>
        {
            var m = CsiProMax.Assistant.ModelerCheck.Scratch();
            m.Target = CsiProMax.Model.ProgramOptions.Sap2000;
            CsiProMax.Model.AnalysisDefs.SetFunction(m, new CsiProMax.Model.FunctionDef("UNIFRS", "spectrum", [(0, 1), (1, 1)]));
            CsiProMax.Model.AnalysisDefs.SetCase(m, new CsiProMax.Model.CaseDef("RSI", "Response Spectrum", [new CsiProMax.Model.CaseLoad("accel", "U1", 9.80665, "UNIFRS", 0, 0)]) { ModalCase = "Modal", Damping = 0.05 }, null);
            static Dictionary<string, string> R(params string[] kv) => kv.Chunk(2).ToDictionary(x => x[0], x => x[1]);
            CsiProMax.Model.DefineTables.Set(m, "Case - Response Spectrum 3 - Interpolated Damping", "RSI", [R("Frequency", "10", "Damping", "0.02")]);
            CsiProMax.Model.DefineTables.Set(m, "Load Case Definitions", "STG", [R("Type", "StagedConst", "InitialCond", "Zero", "RunCase", "Yes")]);
            CsiProMax.Model.DefineTables.Set(m, "Case - Static 6 - Nonlinear Stage Data", "STG", [R("Stage", "1", "Operation", "Add Structure", "ObjType", "Group", "ObjName", "ALL", "Age", "0")]);
            var t = CsiProMax.CsiTables.CsiTableText.Parse(CsiProMax.S2k.S2kWriter.Write(m).Text);
            Dictionary<string, string> Row(string table, string name) => t[table].Find(r => r.GetValueOrDefault("Case") == name) ?? throw new Exception($"{table} has no {name}");
            if (Row("CASE - RESPONSE SPECTRUM 1 - GENERAL", "RSI").Keys.Any(k => k is "ConstDamp" or "DampingType")) throw new Exception("an interpolated damping goes in with a constant one too");
            if (Row("CASE - RESPONSE SPECTRUM 3 - INTERPOLATED DAMPING", "RSI")["Frequency"] != "10") throw new Exception("the frequency of the damping is lost");
            if (Row("LOAD CASE DEFINITIONS", "STG")["Type"] != "StagedConst" || Row("CASE - STATIC 6 - NONLINEAR STAGE DATA", "STG")["Operation"] != "Add Structure") throw new Exception("the staged case is lost");
        });
        yield return ("sap forms: the Define menu has no Moving Load Cases item, so Load Cases is the way to a moving case", () =>
        {
            var v = Viewer();
            var menu = Body(v, "function hmDefineMenu()");
            var sap = menu[menu.IndexOf("if (program === \"sap2000\") return", StringComparison.Ordinal)..menu.IndexOf("if (program === \"safe\") return", StringComparison.Ordinal)];
            if (sap.Contains("\"Moving Load Cases...\"", StringComparison.Ordinal)) throw new Exception("SAP2000's Define menu still has Moving Load Cases");
            Has(Body(v, "async function hmExtras(what, direct)"), "hmExtras", "if (direct) return k.form(direct.name ? find(direct.name) : null, direct.after || again);");
        });
        yield return ("sap forms: Define Load Combinations, Load Combination Data and Convert Combos to Nonlinear Cases are SAP2000 26.3's", () =>
        {
            var v = Viewer();
            Has(Body(v, "async function hmCombos()"), "Define Load Combinations", "\"Define Load Combinations\"", "Add New Combo...", "Add Copy of Combo...", "Modify/Show Combo...", "Delete Combo",
                "Add Default Design Combos...", "Convert Combos to Nonlinear Cases...");
            Has(Body(v, "function hmSapConvertCombos("), "Select Combos", "\"Select Combos to Convert to Nonlinear Cases\"", "<legend>Select</legend>", "Clear All", "convert_combo_to_nonlinear");
            Has(Body(v, "async function hmCombo("), "Load Combination Data", "Load Combination Name", "(User-Generated)", "Modify/Show Notes...", "Load Combination Type",
                "\"Linear Add\", \"Envelope\", \"Absolute Add\", \"SRSS\", \"Range Add\"", "<legend>Options</legend>", "Convert to User Load Combo", "Create Nonlinear Load Case from Load Combo",
                "Define Combination of Load Case Results", "<th>Load Case Name</th><th>Load Case Type</th><th>Mode</th><th>Scale Factor</th>", "\"COMB\"", "{notes}");
        });
    }
}
