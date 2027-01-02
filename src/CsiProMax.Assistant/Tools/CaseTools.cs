using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.E2k;
using CsiProMax.Lateral;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The Modeler's Define and Assign items for the analysis: functions (response spectrum and time history, from a code,
/// a wave or points), load cases of every type (static, nonlinear static, modal eigen and Ritz, response spectrum,
/// modal and direct histories, linear and nonlinear, buckling), the mass source, P-Delta, and every object load
/// (joint forces and ground displacements, frame point and trapezoid loads, temperature and strain). Modeler only.
/// </summary>
public static class CaseTools
{
    private static OfflineEtabs Offline(ICsiLink e) => e as OfflineEtabs
        ?? throw new ToolInputException("This is the Modeler's own Define item (no CSI program behind it). In a live program use its own tools or edit_table.");

    private static T Core<T>(Func<T> work)
    {
        try { return work(); }
        catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
    }

    public static IReadOnlyList<Tool> All { get; } =
    [
        new("define_function",
            "Adds or changes a response spectrum or time history function (Define > Functions). from 'points': the [x, y] pairs given (period and Sa in g, or time and value). from 'code': a code's spectrum (ASCE 7, IBC, Eurocode 8, ECP 201, IS 1893, UBC 97, NBCC, with the inputs lateral_codes lists for it; Italian NTC 2008 and 2018 with PGA, F0, TcStar of the site, SpecType, SoilType, Topography, hOverH, Xi, q). from 'sine', 'cosine' or 'ramp': a time history wave of the given period, cycles, amplitude and steps (a ramp with ramp_time and max_time: up to the amplitude at ramp_time, held to max_time). 'sawtooth' (period, ramp_time, cycles, amplitude), 'triangular' (period, cycles, amplitude), 'periodic' (points of one cycle, repeated cycles times). 'file': points read from a file by the form (file, header_lines, prefix_chars, ... kept with it). preview true returns the points and changes nothing (the form's Function Graph and Convert to User Defined).",
            """
            {"type":"object","required":["name","kind"],"properties":{
              "name":{"type":"string"},"was":{"type":"string"},"kind":{"type":"string","enum":["spectrum","history","psd","steady"],"description":"psd (power spectral density) and steady (steady state) are SAP2000's own: points [frequency, value], with sap_table."},
              "sap_table":{"type":"string","description":"SAP2000's own function table the function is kept in, e.g. 'Function - Response Spectrum - ASCE 7-16' (its code or type and parameters go back to SAP2000 as they are)."},
              "sap_values":{"type":"object","additionalProperties":{"type":["string","number"]},"description":"That table's parameter fields (SAP2000 field names) for this function."},
              "sap_points":{"type":"array","items":{"type":"array","items":{"type":"number"}},"description":"The points SAP2000's table keeps when they differ from the function's own (User Periodic: one cycle)."},
              "etabs_table":{"type":"string","description":"The etabs target's own function table the function is kept in, e.g. 'Functions - Response Spectrum - ASCE7-16' (its code or type and every parameter go back through its database tables)."},
              "etabs_values":{"type":"object","additionalProperties":{"type":["string","number"]},"description":"That table's parameter fields (the etabs table's field names) for this function."},
              "etabs_points":{"type":"array","items":{"type":"array","items":{"type":"number"}},"description":"The points the etabs table keeps when they differ from the function's own (User Periodic: one cycle)."},
              "etabs_form":{"type":"object","additionalProperties":{"type":["string","number"]},"description":"What the etabs form shows that its table has no field for (kept in the .cpm only)."},
              "from":{"type":"string","enum":["points","code","sine","cosine","ramp","sawtooth","triangular","periodic","file"],"description":"Default points."},
              "ramp_time":{"type":"number"},"max_time":{"type":"number"},"preview":{"type":"boolean"},"units":{"type":"string","description":"Frequency Units Hz or RPM (power spectral density, steady state), as the form shows the frequencies."},
              "file":{"type":"object","additionalProperties":{"type":["string","number","boolean"]},"description":"The From File form's fields, kept with the function."},
              "points":{"type":"array","items":{"type":"array","items":{"type":"number"}}},
              "code":{"type":"string"},"values":{"type":"object","additionalProperties":{"type":["string","number"]}},
              "damping":{"type":"number","description":"Spectrum damping ratio. Default 0.05."},
              "period":{"type":"number"},"cycles":{"type":"number"},"amplitude":{"type":"number"},"steps_per_cycle":{"type":"integer"},"last_period":{"type":"number"}}}
            """, Ask.Changes, DefineFunction, a => $"Define the function {a.Text("name")}"),
        new("define_load_case",
            "Adds or changes a load case of any type (Define > Load Cases): Linear Static, Nonlinear Static (P-Delta or large displacements, from an initial case), Modal - Eigen, Modal - Ritz, Response Spectrum (modal case, CQC/SRSS/ABS/GMC, directional SRSS/ABS/CQC3, damping, eccentricity), Linear Modal History, Linear Direct History, Nonlinear Modal History (FNA), Nonlinear Direct History (steps, step size, damping) and Buckling. Each load is a load pattern or an acceleration U1/U2/U3, with its scale factor, and its function for a spectrum or history.",
            """
            {"type":"object","required":["name","type"],"properties":{
              "name":{"type":"string"},"was":{"type":"string"},"type":{"type":"string"},
              "loads":{"type":"array","items":{"type":"object","properties":{"pattern":{"type":"string"},"accel":{"type":"string","enum":["U1","U2","U3"]},"factor":{"type":"number"},"function":{"type":"string"},"angle":{"type":"number"},"arrival":{"type":"number"}}}},
              "initial_case":{"type":"string"},"max_modes":{"type":"integer"},"min_modes":{"type":"integer"},"eigen_shift":{"type":"number","description":"Modal - Eigen: frequency shift, cyc/sec. Left out, the case keeps its own, as with the two after it."},"eigen_cutoff":{"type":"number"},"eigen_tolerance":{"type":"number"},"modal_case":{"type":"string"},
              "modal_combo":{"type":"string"},"dir_combo":{"type":"string"},"damping":{"type":"number"},"eccentricity":{"type":"number"},
              "steps":{"type":"integer"},"step_size":{"type":"number"},"geometric":{"type":"string","enum":["None","P-Delta","P-Delta and Large Displacements"]}}}
            """, Ask.Changes, DefineCase, a => $"Define the load case {a.Text("name")}"),
        new("define_mass_source",
            "Sets a mass source (Define > Mass Source): its name, the elements' own mass, the added mass, and load patterns with their factors (e.g. Dead 1, SDL 1, Live 0.25), and the mass options (lateral, vertical, lumped at the stories, centroid moved by a ratio of the diaphragm width). The seismic loads by code are worked out from the default one again. A model keeps several by name: add makes a new one, was names the one to change, default makes it the Default Mass Source; delete_definition kind mass_source takes one out.",
            """{"type":"object","properties":{"elements":{"type":"boolean","description":"Default true."},"added_mass":{"type":"boolean","description":"Default true."},"name":{"type":"string","description":"Mass Source Name; default the current one."},"was":{"type":"string","description":"the mass source to change (renamed to name); left out, the one called name, else the default."},"add":{"type":"boolean","description":"add name as a new mass source (Add New / Add Copy of Mass Source)."},"default":{"type":"boolean","description":"make it the Default Mass Source."},"lateral":{"type":"boolean","description":"Include Lateral Mass; default true."},"vertical":{"type":"boolean","description":"Include Vertical Mass; default false."},"lump":{"type":"boolean","description":"Lump Lateral Mass at Story Levels; default true."},"move":{"type":"boolean","description":"Adjust Diaphragm Lateral Mass to Move Mass Centroid by move_x and move_y (ratios of the diaphragm width)."},"move_x":{"type":"number"},"move_y":{"type":"number"},"loads":{"type":"array","items":{"type":"object","required":["pattern","factor"],"properties":{"pattern":{"type":"string"},"factor":{"type":"number"}}}}}}""",
            Ask.Changes, DefineMassSource, a => "Set the mass source"),
        new("define_pdelta",
            "Sets the P-Delta option (Define > P-Delta Options): none, non-iterative based on the mass, or iterative based on load patterns with factors (e.g. Dead 1.2, Live 0.5), with the iterations and tolerance.",
            """{"type":"object","required":["method"],"properties":{"method":{"type":"string","enum":["none","non-iterative","iterative"]},"loads":{"type":"array","items":{"type":"object","required":["pattern","factor"],"properties":{"pattern":{"type":"string"},"factor":{"type":"number"}}}},"iterations":{"type":"integer"},"tolerance":{"type":"number"}}}""",
            Ask.Changes, DefinePDelta, a => $"Set P-Delta to {a.Text("method")}"),
        new("assign_object_loads",
            "Assigns a load of any kind to joints, frames or shells (Assign > Joint, Frame or Shell Loads), names as label@story (joints: point@story): joint_force (fx..mz), joint_displacement (ux..rz), joint_temperature, frame_point (value or moment at relative distance), frame_trapezoid (start, end, from, to as relative distances), frame_uniform and shell_uniform in any direction, frame_temperature and shell_temperature (temperature change, gradient), frame_strain and shell_strain. dir: GRAV, X, Y, Z or a local axis 1, 2, 3. replace (default true) takes off the same kind of load in that pattern first. how (the Options of the Assign form): add (Add to Existing: a joint load's values are added to the joint's load of that kind in the pattern; a frame or shell load is added beside the ones there), replace (Replace Existing) or delete (Delete Existing: the load of that kind in that pattern is taken off; no values needed).",
            """
            {"type":"object","required":["kind","pattern","objects"],"properties":{
              "kind":{"type":"string"},"pattern":{"type":"string"},"objects":{"type":"array","items":{"type":"string"}},
              "values":{"type":"object","additionalProperties":{"type":"number"}},"dir":{"type":"string"},"replace":{"type":"boolean"},"how":{"type":"string","enum":["add","replace","delete"]},"gradients":{"type":"array","items":{"type":"number"},"description":"frame_temperature and shell_temperature: the gradient of each object, in the order of objects."}}}
            """, Ask.Changes, AssignLoads, a => $"Assign {a.Text("kind").Replace('_', ' ')} loads in {a.Text("pattern")}"),
        new("assign_shell_load_set",
            "Assign > Shell Loads > Uniform Load Sets: gives slabs and walls (label@story) a shell uniform load set (Define > Shell Uniform Load Sets), in place of the one they had; \"\" (None) takes it off.",
            """{"type":"object","required":["objects","set"],"properties":{"objects":{"type":"array","items":{"type":"string"}},"set":{"type":"string"}}}""",
            Ask.Changes, AssignLoadSet, a => a.Text("set") is { Length: > 0 } t ? $"Assign the load set {t}" : "Take the load sets off"),
        new("paste_object_loads",
            "Assign > Paste Assigns, its Loads items: puts the loads of one joint, frame or shell (from, label@story; joints point@story) on other objects of the same kind, in every load pattern, each kept exactly as the object has it. types: the loads' TYPE values to copy (FORCE, GROUNDDISP, TEMP for joints; POINTF, POINTM, UNIFF, UNIFM, TRAPF, TRAPM, TEMP for frames; UNIFF, TEMP for shells); the objects' loads of those types are replaced.",
            """{"type":"object","required":["from","objects","types"],"properties":{"from":{"type":"string"},"objects":{"type":"array","items":{"type":"string"}},"types":{"type":"array","items":{"type":"string"}}}}""",
            Ask.Changes, PasteLoads, a => $"Paste the loads of {a.Text("from")}"),
        new("assign_sap_loads",
            "SAP2000's Assign > Joint, Frame, Cable, Tendon, Area, Solid and Link/Support Loads forms: sets the rows of SAP2000's own table on each object (label@story; joints point@story; cables, tendons, solids and links by SAP2000 name, e.g. Cable Loads - Distributed, Tendon Loads - Tension Force Or Stress, Solid Loads - Surface Pressure, Link Loads - Gravity), " +
            "with option add (Add to Existing Loads), replace (Replace Existing Loads, the default: the object's loads of this table in that pattern go first) or delete (Delete Existing Loads). " +
            "table is SAP2000's table, e.g. Joint Loads - Force (CoordSys, F1..M3), Frame Loads - Distributed (CoordSys, Type, Dir, DistType, RelDistA, RelDistB, AbsDistA, AbsDistB, FOverLA, FOverLB, MOverLA, MOverLB), " +
            "Frame Loads - Point, Frame Loads - Temperature, Frame Loads - Strain, Frame Loads - Gravity, Frame Loads - Deformation, Frame Loads - Target Force, Overwrites - Auto Wave Loads - Frame, " +
            "Overwrites - Auto Wind Loads - Frame, Frame Fireproofing Assignments, Area Loads - Gravity, ...; rows give its fields by SAP2000's names (LoadPat comes from pattern). " +
            "Rows the Modeler holds as its own loads become them; every other row is kept as SAP2000 has it and goes into the .s2k.",
            """{"type":"object","required":["table","objects"],"properties":{"table":{"type":"string"},"objects":{"type":"array","items":{"type":"string"}},"pattern":{"type":"string"},"option":{"type":"string","enum":["add","replace","delete"]},"rows":{"type":"array","items":{"type":"object","additionalProperties":{"type":["string","number","boolean"]}}}}}""",
            Ask.Changes, AssignSapLoads, a => $"Assign {a.Text("table")}{(a.Text("pattern").Length > 0 ? " in " + a.Text("pattern") : "")}"),
        new("set_load_cases_to_run",
            "Analyze > Set Load Cases to Run: which load cases the next run runs. run lists the cases to run, not_run the cases to leave out; all true runs every case, all false none. A case not named keeps its choice. The run sets the program's own run flags before it starts (SAP2000's file gets RunCase=No).",
            """{"type":"object","properties":{"run":{"type":"array","items":{"type":"string"}},"not_run":{"type":"array","items":{"type":"string"}},"all":{"type":"boolean"}}}""",
            Ask.Changes, SetCasesToRun, a => "Set the load cases to run"),
        new("modify_undeformed_geometry",
            "Analyze > Modify Undeformed Geometry, in an etabs or sap2000 model. In an etabs model (2027-01-02): how target takes scale times the displacements of load case 'case' off the original place of every joint; how mode (Scaled Mode Shape) does as ETABS 23.2 does: it adds the deflected shape of 'shape_case', the case in the form's other list (the first static one, Dead), not the mode's, its largest displacement along 'direction' made 'max_displacement', and 'displacements' are then that case's: tell the user so; each of 'displacements' names its joint label@story; what stands on a joint moved by more than 0.1 mm gets a new label, as ETABS gives it; there is no stage, directions or joints. In a sap2000 model: how target (Target Displacement): moves every joint by scale times what is left between its target and where load case 'case' (with 'stage' of a staged case) takes it, so the loaded structure comes to the target; run again and repeat until it is close. The target is the original geometry, as in SAP2000's form. " + // ETABS itself
            "how mode (Scaled Mode Shape): the original geometry in the shape of 'mode' of the modal case, its largest displacement along 'direction' made 'max_displacement'. how reinstate: Reinstate Original Undeformed Geometry. how state only answers what the geometry was changed by. directions (X, Y, Z; all when left out) and joints (Apply to Selected Joints Only) limit what moves. " +
            "displacements are the program's own results of that case or mode from its Joint Displacements table, never worked out or guessed: [joint, U1, U2, U3] for every joint, in the model's length unit. The joints move, so the results no longer hold: run the analysis again.",
            """{"type":"object","required":["how"],"properties":{"how":{"type":"string","enum":["target","mode","reinstate","state"]},"case":{"type":"string"},"stage":{"type":"string"},"scale":{"type":"number"},"mode":{"type":"integer"},"max_displacement":{"type":"number"},"direction":{"type":"string","enum":["X","Y","Z","Resultant"]},"directions":{"type":"array","items":{"type":"string","enum":["X","Y","Z"]}},"joints":{"type":"array","items":{"type":"string"}},"displacements":{"type":"array","items":{"type":"array"}},"shape_case":{"type":"string"},"shape_step":{"type":"integer"},"run":{"type":"string"},"unique_names":{"type":"object"}}}""",
            Ask.Changes, ModifyUndeformed, a => a.Text("how") == "reinstate" ? "Put the original geometry back" : $"Modify the undeformed geometry by {a.Text("case")}"),
        new("order_load_cases",
            "Define > Load Cases, its up and down arrows: puts the model's load cases in the order given (every case's name, first to last); the program's own list and file take that order. Cases not named keep their places.",
            """{"type":"object","required":["order"],"properties":{"order":{"type":"array","items":{"type":"string"}}}}""",
            Ask.Changes, OrderCases, a => "Change the order of the load cases"),
        new("analysis_definitions",
            "What the analysis Define forms show: the functions with their points, every load case with its type, loads and options, the mass source and the P-Delta option.",
            """{"type":"object","properties":{}}""", Ask.Never, (_, e) => Definitions(Offline(e).Model)),
    ];

    // ---- functions ----

    /// <summary>
    /// A function's points from the arguments, every way but a code: the points given (periodic: one cycle, repeated),
    /// or a wave (sine, cosine, ramp, sawtooth, triangular). The Modeler's define_function and the live programs' own
    /// (FunctionTools) build them the same.
    /// </summary>
    internal static List<(double, double)> Points(JsonElement a, string kind, string from)
    {
        List<(double, double)> points;
        if (from is "points" or "periodic" or "file")
        {
            points = [];
            if (a.TryGetProperty("points", out var p) && p.ValueKind == JsonValueKind.Array)
                foreach (var pair in p.EnumerateArray())
                {
                    var n = pair.ValueKind == JsonValueKind.Array ? pair.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Number).Select(x => x.GetDouble()).ToArray() : [];
                    if (n.Length != 2) throw new ToolInputException("Each point is [x, y].");
                    points.Add((n[0], n[1]));
                }
        }
        else if (from is not ("sine" or "cosine" or "ramp" or "sawtooth" or "triangular"))
            throw new ToolInputException($"There is no function type '{from}'.");
        else if (from == "ramp" && a.TryGetProperty("ramp_time", out _))
        {
            // ETABS's Ramp: Ramp Time, Amplitude, Maximum Time.
            double rt = a.Number("ramp_time", 1), max = a.Number("max_time", 2), amp = a.Number("amplitude", 1);
            if (kind != "history") throw new ToolInputException("A ramp is a time history: use kind history.");
            if (rt <= 0 || max <= rt) throw new ToolInputException("A ramp needs a ramp time above 0 and a maximum time above the ramp time.");
            points = [(0, 0), (rt, amp), (max, amp)];
        }
        else if (from is "sawtooth" or "triangular")
        {
            if (kind != "history") throw new ToolInputException($"A {from} wave is a time history: use kind history.");
            double period = a.Number("period", 1), cycles = a.Number("cycles", 1), amp = a.Number("amplitude", 1), rt = a.Number("ramp_time", period / 8);
            if (period <= 0 || cycles < 1 || cycles > 100000) throw new ToolInputException("A wave needs a period above 0 and 1 to 100000 cycles.");
            if (from == "sawtooth" && (rt <= 0 || rt > period / 4)) throw new ToolInputException("The sawtooth ramp time is above 0 and at most a quarter of the period.");
            var one = from == "sawtooth"
                ? new (double T, double Y)[] { (rt, amp), (period / 2 - rt, amp), (period / 2 + rt, -amp), (period - rt, -amp), (period, 0) }
                : new (double T, double Y)[] { (period / 4, amp), (3 * period / 4, -amp), (period, 0) };
            points = [(0, 0)];
            for (var c = 0; c < (int)Math.Round(cycles); c++)
                foreach (var (t, y) in one) points.Add((Math.Round(c * period + t, 9), y));
        }
        else
        {
            if (kind != "history") throw new ToolInputException($"A {from} wave is a time history: use kind history.");
            double period = a.Number("period", 1), cycles = a.Number("cycles", 1), amp = a.Number("amplitude", 1);
            var steps = a.Whole("steps_per_cycle", 16);
            if (period <= 0 || cycles <= 0 || steps < 2) throw new ToolInputException("A wave needs a period and cycles above 0 and 2 steps a cycle at least.");
            // Counted as a double first: cycles of 1e9 would wrap round an int (the robustness run found it).
            if (cycles * steps > 100000) throw new ToolInputException("That wave has more than 100000 points.");
            var n = (int)Math.Round(cycles * steps);
            points = Enumerable.Range(0, n + 1).Select(i =>
            {
                var t = i * period / steps;
                var y = from switch { "sine" => Math.Sin(2 * Math.PI * t / period), "cosine" => Math.Cos(2 * Math.PI * t / period), _ => Math.Min(1, t / (period * cycles)) };
                return (Math.Round(t, 9), Math.Round(amp * y, 9));
            }).ToList();
        }
        if (from == "periodic")
        {
            // User Periodic: one cycle of points, repeated Number of Cycles times.
            if (kind != "history") throw new ToolInputException("A user periodic function is a time history: use kind history.");
            var cycles = a.Number("cycles", 1);
            if (points.Count < 2 || points[0].Item1 != 0) throw new ToolInputException("One cycle of a user periodic function starts at time 0 and has two points at least.");
            if (cycles < 1 || cycles * points.Count > 100000) throw new ToolInputException("A user periodic function has 1 cycle at least and 100000 points at most.");
            var one = points; var span = one[^1].Item1;
            points = [.. one];
            for (var c = 1; c < (int)Math.Round(cycles); c++) points.AddRange(one.Skip(1).Select(p => (Math.Round(c * span + p.Item1, 9), p.Item2)));
        }
        return points;
    }

    private static JsonNode DefineFunction(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var name = a.Need("name").Trim();
        // The programs take UnifRS and UNIFRS for one name: the function there keeps its own letters (full test of 0.5.3, 2027-01-02).
        if (a.Text("was").Trim().Length == 0 && AnalysisDefs.ListFunctions(link.Model) is var there && !there.Exists(x => x.Name == name))
            name = there.Find(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Name ?? name;
        var kind = a.Need("kind").ToLowerInvariant();
        var from = a.Text("from", "points").ToLowerInvariant();
        if (kind is not ("spectrum" or "history" or "psd" or "steady")) throw new ToolInputException("kind is spectrum, history, psd or steady.");
        // A field the function's own form has not got is refused, not kept unseen: the form of a function from a code or
        // from points has no ramp or maximum time, a spectrum or history no frequency units, and SAP2000's own points go
        // with its table only (0.4.115 every-option test: these were kept on the Engine's function and nothing could
        // carry them into the .EDB).
        if (a.TryGetProperty("ramp_time", out _) && from is not ("ramp" or "sawtooth")) throw new ToolInputException("ramp_time is a field of a ramp or sawtooth function only.");
        if (a.TryGetProperty("max_time", out _) && from != "ramp") throw new ToolInputException("max_time is a field of a ramp function only.");
        if (a.Text("units").Length > 0 && kind is not ("psd" or "steady")) throw new ToolInputException("units (Hz or RPM) is a field of a power spectral density or steady state function only.");
        if (a.TryGetProperty("sap_points", out _) && a.Text("sap_table").Trim().Length == 0) throw new ToolInputException("sap_points go with a SAP2000 function table (sap_table).");
        // The same for ETABS's own points and the From File form's settings: kept on a function that is not from that
        // table or file, nothing carries them into the .EDB (0.4.115 every-option test: etabs_points and file on a code
        // spectrum read as silent drops).
        if (a.TryGetProperty("etabs_points", out _) && a.Text("etabs_table").Trim().Length == 0) throw new ToolInputException("etabs_points go with an ETABS function table (etabs_table)."); // ETABS itself
        if (a.TryGetProperty("file", out _) && from != "file") throw new ToolInputException("file (the From File form's settings) is a field of a function from a file only.");
        // SAP2000's own table for the function (its code or type and every parameter, written back to the .s2k as they are).
        var sapTable = a.Text("sap_table").Trim();
        if (sapTable.Length > 0)
        {
            sapTable = SapFunctions.Table(sapTable) ?? throw new ToolInputException($"There is no SAP2000 function table '{sapTable}'.");
            if (SapFunctions.KindOf(sapTable) != kind) throw new ToolInputException($"The table \"{sapTable}\" is for {SapFunctions.KindOf(sapTable)} functions, not {kind}.");
        }
        else if (kind is "psd" or "steady") throw new ToolInputException("A power spectral density or steady state function is SAP2000's own: give its sap_table.");
        var sapValues = new Dictionary<string, string>(StringComparer.Ordinal);
        if (a.TryGetProperty("sap_values", out var sv) && sv.ValueKind == JsonValueKind.Object)
            foreach (var x in sv.EnumerateObject()) sapValues[x.Name] = x.Value.ValueKind == JsonValueKind.String ? x.Value.GetString() ?? "" : x.Value.GetRawText();
        // SAP2000's own column for it is Ssd; Sds is what the code and the other tables say.
        if (sapTable.EndsWith("ASCE 7-22", StringComparison.Ordinal) && !sapValues.ContainsKey("Ssd") && sapValues.Remove("Sds", out var ssd)) sapValues["Ssd"] = ssd;
        // ETABS's own table for the function (its code or type and every parameter, put into ETABS through its tables).
        var etabsTable = a.Text("etabs_table").Trim();
        if (etabsTable.Length > 0)
        {
            etabsTable = EtabsFunctions.Table(etabsTable) ?? throw new ToolInputException($"There is no ETABS function table '{etabsTable}'."); // ETABS itself
            if (EtabsFunctions.KindOf(etabsTable) != kind) throw new ToolInputException($"The table \"{etabsTable}\" is for {EtabsFunctions.KindOf(etabsTable)} functions, not {kind}.");
            if (kind is "psd" or "steady") throw new ToolInputException("The Engine's ETABS forms make response spectrum and time history functions."); // ETABS itself
        }
        var etabsValues = new Dictionary<string, string>(StringComparer.Ordinal);
        if (a.TryGetProperty("etabs_values", out var ev) && ev.ValueKind == JsonValueKind.Object)
            foreach (var x in ev.EnumerateObject()) etabsValues[x.Name] = x.Value.ValueKind == JsonValueKind.String ? x.Value.GetString() ?? "" : x.Value.GetRawText();
        if (etabsTable.Length > 0 && etabsValues.Keys.FirstOrDefault(k => !EtabsFunctions.Tables[etabsTable].Contains(k, StringComparer.Ordinal) || k == "Name" || k == EtabsFunctions.PointFields(etabsTable).X || k == EtabsFunctions.PointFields(etabsTable).Y) is { } badField)
            throw new ToolInputException($"The table \"{etabsTable}\" has no field \"{badField}\" to set (its fields: {string.Join(", ", EtabsFunctions.Tables[etabsTable])}).");
        // A function given by its code or wave goes to ETABS as that code or wave (coordinator 2026-12-23); its own form says its table itself.
        var etabsForm = etabsTable.Length == 0 && sapTable.Length == 0 && link.Model.Target == "etabs";
        var curveNote = "";
        List<(double, double)>? ownPoints = null;
        if (kind is "psd" or "steady" && from is not ("points" or "file")) throw new ToolInputException("A power spectral density or steady state function is from points or a file.");
        List<(double, double)> points;
        if (from == "code")
        {
            if (kind != "spectrum") throw new ToolInputException("A code gives a spectrum: use kind spectrum.");
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (a.TryGetProperty("values", out var v) && v.ValueKind == JsonValueKind.Object)
                foreach (var x in v.EnumerateObject()) values[x.Name] = x.Value.ValueKind == JsonValueKind.String ? x.Value.GetString() ?? "" : x.Value.GetRawText();
            points = Core(() => LateralLoads.SpectrumPoints(a.Need("code"), values, a.Number("last_period", 8)));
            // On an ETABS model the function is the code's own, with its inputs, in the form ETABS has for it.
            if (etabsForm && Core(() => EtabsFunctionInputs.OfCode(a.Need("code"), values)) is { } own)
            {
                (etabsTable, etabsValues) = (own.Table, own.Values);
                if (own.Factor != 1)
                {
                    points = [.. points.Select(p => (p.Item1, Math.Round(p.Item2 * own.Factor, 6)))];
                    curveNote += $" ETABS's form of {a.Need("code")} gives {(own.Table.EndsWith("2002", StringComparison.Ordinal) ? "Z Sa/g" : "Z/2 I/R Sa/g")}, so scale the load case by g only."; // ETABS itself
                }
            }
        }
        else
        {
            points = Points(a, kind, from);
            var period = a.Number("period", 1);
            if (etabsForm && kind == "history" && EtabsFunctionInputs.OfWave(from, period, a.Number("cycles", 1), a.Number("amplitude", 1), a.Whole("steps_per_cycle", 16),
                    a.Number("ramp_time", from == "sawtooth" ? period / 8 : 1), a.TryGetProperty("ramp_time", out _) ? a.Number("max_time", 2) : null) is { } wave)
            {
                (etabsTable, etabsValues) = wave;
                if (from == "periodic") ownPoints = Points(a, kind, "points"); // one cycle, as its table keeps it
            }
        }
        if (a.Flag("preview"))
        {
            if (points.Count == 0) throw new ToolInputException("The function has no points.");
            return new JsonObject { ["points"] = new JsonArray(points.Select(p => (JsonNode)Pair(p)).ToArray()), ["note"] = curveNote.Length > 0 ? curveNote.Trim() : null };
        }
        if (kind is "psd" or "steady")
        {
            if (points.Count < 2) throw new ToolInputException($"The function {name} needs two points at least.");
            for (var i = 1; i < points.Count; i++)
                if (points[i].Item1 <= points[i - 1].Item1) throw new ToolInputException($"The function {name}: the frequencies must go up ({points[i].Item1} after {points[i - 1].Item1}).");
            var wasOther = a.Text("was").Trim();
            return link.Edit(m => Core(() =>
            {
                if (wasOther.Length > 0 && wasOther != name)
                {
                    if (!AnalysisDefs.DeleteFunction(m, wasOther)) throw new ArgumentException($"There is no function '{wasOther}'.");
                    foreach (var c in m.LoadCases) foreach (var l in c.Lines) for (var i = 0; i + 1 < l.Count; i++) if (l[i] == "FUNC" && E2kText.Unquote(l[i + 1]) == wasOther) l[i + 1] = E2kText.Quote(name);
                }
                // ETABS keeps its own power spectral density and steady state functions in the model file: SAP2000's form takes one over.
                var same = AnalysisDefs.ListFunctions(m).Find(x => x.Name == name);
                if (same is not null && same.Kind != (kind == "psd" ? "powerspecdensity" : "steadystate")) throw new ArgumentException($"There is already a function named {name}.");
                if (same is not null) AnalysisDefs.DeleteFunction(m, name);
                SapFunctions.Set(m, sapTable, name, sapValues, points);
                // The form's own choices the table has no field for (User's Frequency Units, From File's file settings).
                var keepSrc = new Dictionary<string, string> { ["Type"] = from };
                if (a.Text("units") is { Length: > 0 } units) keepSrc["units"] = units;
                if (from == "file" && a.TryGetProperty("file", out var ff) && ff.ValueKind == JsonValueKind.Object) foreach (var x in ff.EnumerateObject()) keepSrc["f:" + x.Name] = x.Value.ValueKind == JsonValueKind.String ? x.Value.GetString() ?? "" : x.Value.GetRawText();
                AnalysisDefs.SetFunctionSource(m, name, keepSrc);
                return (JsonNode)new JsonObject { ["done"] = $"The {(kind == "psd" ? "power spectral density" : "steady state")} function {name}, {points.Count} points.", ["points"] = points.Count, ["first"] = Pair(points[0]), ["last"] = Pair(points[^1]) };
            }));
        }
        var f = new FunctionDef(name, kind, points, a.Number("damping", 0.05));
        var was = a.Text("was").Trim();
        // What the definition form showed, so Modify/Show opens it again with the same fields.
        var source = new Dictionary<string, string> { ["Type"] = from };
        if (from == "code") { source["Code"] = a.Text("code"); if (a.TryGetProperty("values", out var vs) && vs.ValueKind == JsonValueKind.Object) foreach (var x in vs.EnumerateObject()) source["v:" + x.Name] = x.Value.ValueKind == JsonValueKind.String ? x.Value.GetString() ?? "" : x.Value.GetRawText(); }
        foreach (var k in new[] { "period", "cycles", "amplitude", "steps_per_cycle", "ramp_time", "max_time", "last_period" })
            if (a.TryGetProperty(k, out var x) && x.ValueKind == JsonValueKind.Number) source[k] = x.GetRawText();
        if (from == "periodic" && a.TryGetProperty("points", out var cyc)) source["cycle"] = cyc.GetRawText();
        if (from == "file" && a.TryGetProperty("file", out var fl) && fl.ValueKind == JsonValueKind.Object) foreach (var x in fl.EnumerateObject()) source["f:" + x.Name] = x.Value.ValueKind == JsonValueKind.String ? x.Value.GetString() ?? "" : x.Value.GetRawText();
        if (a.TryGetProperty("etabs_form", out var efm) && efm.ValueKind == JsonValueKind.Object) foreach (var x in efm.EnumerateObject()) source["e:" + x.Name] = x.Value.ValueKind == JsonValueKind.String ? x.Value.GetString() ?? "" : x.Value.GetRawText();
        return link.Edit(m => Core(() =>
        {
            if (was.Length > 0 && was != name)
            {
                if (!AnalysisDefs.DeleteFunction(m, was)) throw new ArgumentException($"There is no function '{was}'.");
                foreach (var c in m.LoadCases) foreach (var l in c.Lines) for (var i = 0; i + 1 < l.Count; i++) if (l[i] == "FUNC" && E2kText.Unquote(l[i + 1]) == was) l[i + 1] = E2kText.Quote(name);
            }
            if (SapFunctions.Find(m, name) is { } other && SapFunctions.KindOf(other) is "psd" or "steady") throw new ArgumentException($"There is already a function named {name}.");
            // A choice of SAP2000's code whose curve the Engine does not know (Q5, 2026-12-23): its values alone, as SAP2000's
            // own export has the function; SAP2000 works the curve out.
            if (points.Count == 0 && kind == "spectrum" && ProgramFiles.SapFunctionRecords.Of(sapTable) is { HasPoints: false })
            {
                AnalysisDefs.DeleteFunction(m, name);
                if (!sapValues.ContainsKey("FuncDamp") && SapFunctions.Tables[sapTable].Contains("FuncDamp")) sapValues["FuncDamp"] = f.Damping.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                SapFunctions.Set(m, sapTable, name, sapValues, points);
                return (JsonNode)new JsonObject { ["done"] = $"The {kind} function {name}: SAP2000 works out its curve from these values.", ["points"] = 0 }; // SAP2000 itself
            }
            AnalysisDefs.SetFunction(m, f);
            AnalysisDefs.SetFunctionSource(m, name, source);
            // SAP2000's own rows: set by the SAP2000 form; any other change of the function makes it a plain one again.
            SapFunctions.Remove(m, name);
            if (sapTable.Length > 0)
            {
                if (kind == "spectrum" && !sapValues.ContainsKey("FuncDamp") && SapFunctions.Tables[sapTable].Contains("FuncDamp")) sapValues["FuncDamp"] = f.Damping.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                var rowPoints = points;
                if (a.TryGetProperty("sap_points", out var sp) && sp.ValueKind == JsonValueKind.Array)
                    rowPoints = sp.EnumerateArray().Select(x => x.EnumerateArray().Select(y => y.GetDouble()).ToArray()).Where(x => x.Length == 2).Select(x => (x[0], x[1])).ToList();
                SapFunctions.Set(m, sapTable, name, sapValues, rowPoints);
            }
            // ETABS's own rows, the same way: set by the ETABS form, any other change makes the function a plain one again.
            EtabsFunctions.Remove(m, name);
            if (etabsTable.Length > 0)
            {
                if (kind == "spectrum" && !etabsValues.ContainsKey("DampRatio") && EtabsFunctions.Tables[etabsTable].Contains("DampRatio")) etabsValues["DampRatio"] = f.Damping.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                var rowPoints = ownPoints ?? points;
                if (a.TryGetProperty("etabs_points", out var ep) && ep.ValueKind == JsonValueKind.Array)
                    rowPoints = ep.EnumerateArray().Select(x => x.EnumerateArray().Select(y => y.GetDouble()).ToArray()).Where(x => x.Length == 2).Select(x => (x[0], x[1])).ToList();
                EtabsFunctions.Set(m, etabsTable, name, etabsValues, rowPoints);
            }
            return (JsonNode)new JsonObject { ["done"] = $"The {kind} function {name}, {points.Count} points.{curveNote}", ["points"] = points.Count, ["first"] = Pair(points[0]), ["last"] = Pair(points[^1]) };
        }));
    }

    private static JsonArray Pair((double X, double Y) p) => new(p.X, p.Y);

    // ---- load cases ----

    private static JsonNode DefineCase(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var loads = new List<CaseLoad>();
        if (a.TryGetProperty("loads", out var ls) && ls.ValueKind == JsonValueKind.Array)
            foreach (var l in ls.EnumerateArray())
            {
                var accel = l.Text("accel");
                var pattern = l.Text("pattern");
                if (accel.Length == 0 && pattern.Length == 0) throw new ToolInputException("Each load is a pattern or an acceleration (accel U1, U2 or U3).");
                loads.Add(new CaseLoad(accel.Length > 0 ? "accel" : "pattern", accel.Length > 0 ? accel.ToUpperInvariant() : pattern, l.Number("factor", 1),
                    l.Text("function") is { Length: > 0 } fn ? fn : null, l.Number("angle", 0), l.Number("arrival", 0)));
            }
        // SAFE's Define > Load Cases has no response spectrum, time history or buckling case (Ahmed 2026-12-17).
        if (ToolPrograms.SafeCaseRefusal(link.Model.Target, a.Need("type")) is { } noSafe) throw new ToolInputException(noSafe);
        var c = new CaseDef(a.Need("name").Trim(), a.Need("type"), loads)
        {
            InitialCase = a.Text("initial_case") is { Length: > 0 } i ? i : null,
            MaxModes = a.Whole("max_modes", 12), MinModes = a.Whole("min_modes", 1), ModalCase = a.Text("modal_case", "Modal"),
            ModalCombo = a.Text("modal_combo", "CQC"), DirCombo = a.Text("dir_combo", "SRSS"), Damping = a.Number("damping", 0.05),
            Eccentricity = a.Number("eccentricity", 0.05), Steps = a.Whole("steps", 100), StepSize = a.Number("step_size", 0.01), Geometric = a.Text("geometric", "None"),
        };
        var was = a.Text("was") is { Length: > 0 } w ? w : null;
        return link.Edit(m => Core(() =>
        {
            // "Modal" on a model whose case is MODAL is that case, not a second one: with both, the SAP2000 save stopped
            // on the two names (every-command run on Model-B, 2026-12-23).
            string Same(string name) => m.LoadCases.Exists(x => x.Name == name) ? name : m.LoadCases.Find(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Name ?? name;
            c = c with { Name = was is null ? Same(c.Name) : c.Name, ModalCase = Same(c.ModalCase), InitialCase = c.InitialCase is { } from ? Same(from) : null };
            var wasOff = was is not null && was != c.Name && !RunCases.Runs(m, was);
            // What is not given stays the case's own: until 2027-01-01 a modal case defined again lost its shift, cut-off and tolerance.
            var had = m.LoadCases.Find(x => x.Name == (was ?? c.Name)) is { } before ? AnalysisDefs.ReadCase(before) : null;
            c = c with { EigenShift = a.Number("eigen_shift", had?.EigenShift ?? 0), EigenCutoff = a.Number("eigen_cutoff", had?.EigenCutoff ?? 0), EigenTolerance = a.Number("eigen_tolerance", had?.EigenTolerance ?? 1e-9) };
            AnalysisDefs.SetCase(m, c, was);
            if (was is not null) SafeKept.RenameCase(m, was, c.Name);
            SafeRenameFollow.Now(m, "case", was, c.Name);
            if (wasOff) RunCases.Set(m, c.Name, false); // a renamed case keeps its Set Load Cases to Run choice
            return (JsonNode)new JsonObject { ["done"] = $"The {AnalysisDefs.CaseType(m.LoadCases.First(x => x.Name == c.Name))} case {c.Name}, {loads.Count} load{(loads.Count == 1 ? "" : "s")}." };
        }));
    }

    // ---- mass source and P-Delta ----

    private static List<(string, double)> PatternFactors(JsonElement a)
    {
        var list = new List<(string, double)>();
        if (a.TryGetProperty("loads", out var ls) && ls.ValueKind == JsonValueKind.Array)
            foreach (var l in ls.EnumerateArray()) list.Add((l.Need("pattern"), l.Number("factor")));
        return list;
    }

    private static JsonNode DefineMassSource(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var loads = PatternFactors(a);
        foreach (var (p, f) in loads)
        {
            if (!link.Model.LoadPatterns.Exists(x => x.Name == p)) throw new ToolInputException($"There is no load pattern '{p}'.");
            if (f < 0) throw new ToolInputException($"The factor of {p} is below 0.");
        }
        // SAP2000's Mass Source form has only the elements, the added mass and the load patterns: its mass acts in every
        // direction and is never lumped or moved, so these options would not reach SAP2000 (Ahmed 2026-12-04: every edit
        // reaches the program).
        if (link.Model.Target == "sap2000" && (a.Flag("lateral", true) != true || a.Flag("vertical", false) || a.Flag("lump", true) != true || a.Flag("move", false)))
            throw new ToolInputException("SAP2000's mass source has no lateral, vertical, lumped or moved mass options; give only elements, added_mass and loads.");
        var elements = a.Flag("elements", true);
        if (!elements && loads.Count == 0 && !a.Flag("added_mass", true)) throw new ToolInputException("A mass source with nothing in it gives the model no mass.");
        if (link.Model.Target == "sap2000") return link.Edit(m => SapMassSource(m, a, elements, loads));
        // ETABS 23.2 keeps several mass sources too (its .EDB list, PR 809, 2026-12-14): Add New, Add Copy, Modify/Show,
        // Delete and the Default Mass Source go the same way, each with ETABS's own mass options.
        if (link.Model.Target != "safe" && (a.Flag("add", false) || a.Text("was", "").Length > 0 || a.TryGetProperty("default", out _) || MassSource.All(link.Model).Count > 1))
            return link.Edit(m => SapMassSource(m, a, elements, loads, options: true));
        return link.Edit(m =>
        {
            var now = MassSource.Of(m);
            var name = a.Text("name", now.Name).Trim();
            if (name.Length == 0) name = now.Name;
            var move = a.Flag("move", now.Move);
            new MassSource(name, elements, a.Flag("added_mass", true), loads, a.Flag("lateral", now.Lateral), a.Flag("vertical", now.Vertical), a.Flag("lump", now.Lump),
                move, move ? a.Number("move_x", now.MoveX) : 0, move ? a.Number("move_y", now.MoveY) : 0).WriteTo(m);
            return (JsonNode)new JsonObject { ["done"] = $"The mass source {name}: {(elements ? "the elements, " : "")}{string.Join(", ", loads.Select(l => $"{l.Item1} × {E2kText.Number(l.Item2)}"))}".TrimEnd(',', ' ') };
        });
    }

    /// <summary>SAP2000's Mass Source form (pictured Define/Mass Source 1-3, 2026-11-27): several mass sources by name,
    /// Add New, Add Copy, Modify/Show, Delete and the Default Mass Source. Without add or was, the call changes the source
    /// called name, else the default one (renamed to name), as the tool did when the model kept one.</summary>
    private static JsonNode SapMassSource(StructuralModel m, JsonElement a, bool elements, List<(string, double)> loads, bool options = false)
    {
        var all = MassSource.All(m);
        if (all.Count == 0) all.Add(MassSource.Of(m));
        var now = all.Find(s => s.IsDefault) ?? all[0];
        var name = a.Text("name", "").Trim();
        var was = a.Text("was", "").Trim();
        var add = a.Flag("add", false);
        if (add && name.Length == 0) throw new ToolInputException("Give the new mass source's name.");
        var at = -1;
        if (!add && was.Length > 0) at = all.FindIndex(s => s.Name == was);
        else if (!add)
        {
            at = all.FindIndex(s => s.Name == (name.Length > 0 ? name : now.Name));
            if (at < 0) at = all.IndexOf(now);
        }
        if (!add && at < 0) throw new ToolInputException($"There is no mass source '{was}'. The mass sources: {string.Join(", ", all.Select(s => s.Name))}.");
        if (name.Length == 0) name = all[at].Name;
        if (all.Where((s, k) => k != at).Any(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new ToolInputException($"A mass source is already named '{name}'.");
        // The default stays where it was unless this one is made the default; the only one is the default.
        var makeDefault = a.Flag("default", at >= 0 && all[at].IsDefault);
        var like = at >= 0 ? all[at] : now;
        var move = options && a.Flag("move", like.Move);
        var source = (options
            ? new MassSource(name, elements, a.Flag("added_mass", true), loads, a.Flag("lateral", like.Lateral), a.Flag("vertical", like.Vertical), a.Flag("lump", like.Lump),
                move, move ? a.Number("move_x", like.MoveX) : 0, move ? a.Number("move_y", like.MoveY) : 0)
            : new MassSource(name, elements, a.Flag("added_mass", true), loads)) with { IsDefault = makeDefault };
        var list = all.Select((s, k) => k == at ? source : makeDefault ? s with { IsDefault = false } : s).ToList();
        if (at < 0) list.Add(source);
        if (!list.Exists(s => s.IsDefault)) list[0] = list[0] with { IsDefault = true };
        // Load cases that name the renamed source follow it (SAP2000's Load Case Definitions MassSource field).
        var oldName = at >= 0 ? all[at].Name : null;
        if (oldName is not null && oldName != name)
            foreach (var r in m.DefinitionTables?.GetValueOrDefault("Load Case Definitions") ?? [])
                if (r.GetValueOrDefault("MassSource") == oldName || oldName == "MsSrc1" && r.GetValueOrDefault("MassSource") == "MSSSRC1") r["MassSource"] = name;
        MassSource.WriteAll(m, list);
        var shown = list.Find(s => s.Name == name)!;
        return new JsonObject
        {
            ["done"] = $"The mass source {name}{(shown.IsDefault ? " (default)" : "")}: {(elements ? "the elements, " : "")}{string.Join(", ", loads.Select(l => $"{l.Item1} × {E2kText.Number(l.Item2)}"))}".TrimEnd(',', ' ', ':'),
            ["mass_sources"] = new JsonArray(list.Select(s => (JsonNode)s.Name).ToArray()),
        };
    }

    private static JsonNode DefinePDelta(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        // Only ETABS has Define > P-Delta Options; SAP2000 and SAFE have no place for it, so the setting would not reach
        // them (Ahmed 2026-12-03: every edit reaches the program). SAP2000 takes P-Delta in a load case.
        if (link.Model.Target is "sap2000" or "safe")
            throw new ToolInputException(link.Model.Target == "sap2000"
                ? "SAP2000 has no P-Delta Options; give a nonlinear static load case P-Delta instead (define_load_case with geometric \"P-Delta\") and start the other cases from it."
                : "SAFE has no P-Delta Options.");
        var method = a.Need("method");
        var loads = PatternFactors(a);
        return link.Edit(m => Core(() =>
        {
            AnalysisDefs.SetPDelta(m, method, loads, a.Whole("iterations", 5), a.Number("tolerance", 0.001));
            return (JsonNode)new JsonObject { ["done"] = $"P-Delta: {method}." };
        }));
    }

    // ---- object loads ----

    private static readonly string[] Dirs = ["GRAV", "X", "Y", "Z", "1", "2", "3", "XPROJ", "YPROJ", "GRAVPROJ"];

    private static JsonNode AssignLoads(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var kind = a.Need("kind").ToLowerInvariant();
        if (!AnalysisDefs.LoadKinds.Contains(kind)) throw new ToolInputException($"There is no load kind '{kind}'. Kinds: {string.Join(", ", AnalysisDefs.LoadKinds)}.");
        // ETABS 23.2 has no strain load on frames or shells: no API call, no table and no Assign > Frame Loads item (request
        // 21 on Ahmed's PC, 2026-12-06). An ETABS model takes only ETABS's input (Ahmed 2026-12-05), so a strain load is
        // SAP2000's only: a model made for it (set_model_program) takes it. SAFE has none either: its Assign menu's loads are
        // Point, Distributed and Temperature on frames, Uniform, Non-uniform and Temperature on shells (Ehab's pictures of
        // every form, issue 784), and a strain load given to a SAFE model was in no save (RC-PN and Model-A, 2026-12-24).
        if (kind.EndsWith("strain", StringComparison.Ordinal) && link.Model.Target is ProgramOptions.Etabs or ProgramOptions.Safe or "")
            throw new ToolInputException($"{StructuralModel.TargetName(link.Model.Target is ProgramOptions.Safe ? ProgramOptions.Safe : ProgramOptions.Etabs)} has no strain loads: they are {StructuralModel.TargetName(ProgramOptions.Sap2000)}'s. Make the model for it first (set_model_program).");
        var pattern = a.Need("pattern");
        if (!link.Model.LoadPatterns.Exists(p => p.Name == pattern)) throw new ToolInputException($"There is no load pattern '{pattern}'.");
        if (link.Model.LoadPatterns.First(p => p.Name == pattern).Auto is not null && kind.StartsWith("joint"))
            throw new ToolInputException($"{pattern} has a code load, whose joint loads are worked out: put these loads in another pattern.");
        var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        if (a.TryGetProperty("values", out var v) && v.ValueKind == JsonValueKind.Object)
            foreach (var x in v.EnumerateObject())
                values[x.Name.ToLowerInvariant()] = x.Value.ValueKind == JsonValueKind.Number ? x.Value.GetDouble() : throw new ToolInputException($"'{x.Name}' needs a number.");
        var how = a.Text("how", a.Flag("replace", true) ? "replace" : "add").ToLowerInvariant();
        if (how is not ("add" or "replace" or "delete")) throw new ToolInputException("how is add, replace or delete.");
        if (how == "delete") values["delete"] = 0;
        if (values.Count == 0) throw new ToolInputException("Give the load's values, e.g. {\"fx\":10} or {\"temperature\":20}.");
        if (values.Values.Any(d => double.IsNaN(d) || double.IsInfinity(d))) throw new ToolInputException("A value is not a number.");
        foreach (var k in new[] { "distance", "from", "to" })
            if (values.TryGetValue(k, out var r) && (r < 0 || r > 1)) throw new ToolInputException($"'{k}' is a relative distance, from 0 to 1.");
        var dir = a.Text("dir", kind.EndsWith("strain") ? "11" : "GRAV").ToUpperInvariant();
        if (!kind.EndsWith("strain") && !Dirs.Contains(dir)) throw new ToolInputException($"dir is one of {string.Join(", ", Dirs)}.");
        values.Remove("delete");
        var given = AnalysisDefs.LoadTokens(kind, pattern, values, dir);
        var tokens = given;
        var type = E2kText.Value(tokens, "TYPE");
        var objects = a.Texts("objects");
        if (objects.Count == 0) throw new ToolInputException("Name the objects, as label@story.");
        var m0 = link.Model;
        foreach (var o in objects)
        {
            var at = o.LastIndexOf('@');
            if (at <= 0) throw new ToolInputException($"'{o}' is not label@story.");
            var (label, story) = (o[..at], o[(at + 1)..]);
            var ok = kind.StartsWith("joint") ? m0.Point(label) is not null && m0.StoryIndex(story) >= 0
                : kind.StartsWith("frame") ? m0.LineOn(label, story) is not null
                : m0.AreaOn(label, story) is not null;
            if (!ok) throw new ToolInputException($"There is no {kind.Split('_')[0]} {o}.");
        }
        var replace = how != "add";
        // Each object's own gradient: one top and bottom temperature on objects of different depths, in one step.
        var gradients = a.TryGetProperty("gradients", out var gs) && gs.ValueKind == JsonValueKind.Array ? gs.EnumerateArray().Select(x => x.GetDouble()).ToList() : [];
        if (gradients.Count > 0 && (gradients.Count != objects.Count || kind is not ("frame_temperature" or "shell_temperature"))) throw new ToolInputException("gradients is one number for each object of a frame or shell temperature load.");
        return link.Edit(m =>
        {
            for (var g = 0; g < objects.Count; g++)
            {
                var o = objects[g];
                var at = o.LastIndexOf('@');
                var (label, story) = (o[..at], o[(at + 1)..]);
                bool Same(ObjectLoad l) => l.Object == label && l.Story == story && l.Pattern == pattern && E2kText.Value(l.Tokens, "TYPE") == type;
                var mine = gradients.Count > 0 ? AnalysisDefs.LoadTokens(kind, pattern, new Dictionary<string, double>(values) { ["gradient"] = gradients[g] }, dir) : tokens;
                // A load replaced goes in where the first one it replaces was, so a replacement with the same values leaves the
                // model as it was (0.4.115 every-option test: how=replace with the same temperature moved the line to the end,
                // and the save found a change with nothing to write).
                var place = kind.StartsWith("joint") ? m.PointLoads.FindIndex(l => Same(l)) : kind.StartsWith("frame") ? m.LineLoads.FindIndex(l => Same(l)) : m.AreaLoads.FindIndex(l => Same(l));
                // ETABS's Add to Existing Loads on a joint adds the values to the joint's load of that kind in the pattern.
                if (how == "add" && kind.StartsWith("joint") && m.PointLoads.Find(l => Same(l)) is { } had)
                {
                    mine = [.. tokens];
                    for (var i = 0; i + 1 < had.Tokens.Count; i++)
                    {
                        var k = had.Tokens[i];
                        if (k is "TYPE" or "LC" or "DIR" || !double.TryParse(had.Tokens[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var hv)) continue;
                        var j = mine.IndexOf(k);
                        if (j >= 0 && j + 1 < mine.Count && double.TryParse(mine[j + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var nv)) mine[j + 1] = E2kText.Number(nv + hv);
                        else if (j < 0) mine.AddRange([k, had.Tokens[i + 1]]);
                        i++;
                    }
                    m.PointLoads.RemoveAll(Same);
                }
                // SAFE's Add to Existing Temperature: one temperature load holds the sum (its file takes no second one on a floor).
                else if (how == "add" && m.Target == ProgramOptions.Safe && kind is "frame_temperature" or "shell_temperature")
                {
                    var there = (kind == "frame_temperature" ? m.LineLoads.Where(Same).Select(l => l.Tokens) : m.AreaLoads.Where(Same).Select(l => l.Tokens)).ToList();
                    double Sum(params string[] keys) => there.Append(mine).Sum(t => keys.Sum(k => E2kText.TryNumber(E2kText.Value(t, k), out var x) ? x : 0));
                    var (temp, grad) = (Math.Round(Sum("T", "TEMP"), 10), Math.Round(Sum("TEMPGRAD"), 10));
                    var sum = new Dictionary<string, double> { ["temperature"] = temp };
                    if (grad != 0) sum["gradient"] = grad;
                    mine = AnalysisDefs.LoadTokens(kind, pattern, sum, dir);
                    if (kind == "frame_temperature") m.LineLoads.RemoveAll(Same); else m.AreaLoads.RemoveAll(Same);
                    if (temp == 0 && grad == 0) continue;
                }
                else if (replace)
                {
                    if (kind.StartsWith("joint")) m.PointLoads.RemoveAll(Same); else if (kind.StartsWith("frame")) m.LineLoads.RemoveAll(Same); else m.AreaLoads.RemoveAll(Same);
                }
                if (how == "delete") continue;
                static void Put<T>(List<T> list, int at, T item) { if (at >= 0 && at <= list.Count) list.Insert(at, item); else list.Add(item); }
                var removed = replace || how == "add" && (kind.StartsWith("joint") || place >= 0 && m.Target == ProgramOptions.Safe && kind.EndsWith("_temperature"));
                var where = removed ? place : -1;
                if (kind.StartsWith("joint")) Put(m.PointLoads, where, new PointLoad { Object = label, Story = story, Tokens = [.. mine] });
                else if (kind.StartsWith("frame")) Put(m.LineLoads, where, new LineLoad { Object = label, Story = story, Tokens = [.. mine] });
                else Put(m.AreaLoads, where, new AreaLoad { Object = label, Story = story, Tokens = [.. mine] });
            }
            return (JsonNode)new JsonObject { ["done"] = $"{kind.Replace('_', ' ')} loads in {pattern} on {objects.Count} object{(objects.Count == 1 ? "" : "s")}.", ["objects"] = objects.Count };
        });
    }

    private static JsonNode AssignLoadSet(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var set = a.Text("set");
        // A set the .e2k holds (SHELLUNIFORMLOADSET) is named by the AREALOAD line; one defined in the Engine (Define >
        // Shell Uniform Load Sets, the program's table) goes in by the program's assignment table, after its definition.
        var inFile = set.Length > 0 && LoadSets.Sets(link.Model).ContainsKey(set);
        var inTable = set.Length > 0 && (link.Model.DefinitionTables?.GetValueOrDefault("Shell Uniform Load Sets") ?? []).Exists(r => string.Equals(r.GetValueOrDefault("Name"), set, StringComparison.OrdinalIgnoreCase));
        if (set.Length > 0 && !inFile && !inTable) throw new ToolInputException($"There is no shell uniform load set '{set}'. Define it with Define > Shell Uniform Load Sets first.");
        var objects = a.Texts("objects");
        if (objects.Count == 0) throw new ToolInputException("Name the slabs and walls, as label@story.");
        var at = objects.Select(o => { var i = o.LastIndexOf('@'); return i <= 0 ? throw new ToolInputException($"'{o}' is not label@story.") : (o[..i], o[(i + 1)..]); }).ToList();
        foreach (var (l, s) in at) if (link.Model.AreaOn(l, s) is null) throw new ToolInputException($"There is no slab or wall {l}@{s}.");
        return link.Edit(m =>
        {
            foreach (var (l, s) in at)
            {
                m.AreaLoads.RemoveAll(x => x.Object == l && x.Story == s && LoadSets.SetOf(x) is not null);
                var ar = m.AreaAssigns.First(x => x.Label == l && x.Story == s);
                ar.Tables?.Remove(AssignTables.AreaLoadSet);
                if (inFile) m.AreaLoads.Add(new AreaLoad { Object = l, Story = s, Tokens = ["TYPE", "\"UNIFLOADSET\"", E2kText.Quote(set)] });
                else if (inTable) (ar.Tables ??= new(StringComparer.OrdinalIgnoreCase))[AssignTables.AreaLoadSet] = [new(StringComparer.Ordinal) { ["LoadSet"] = set }];
            }
            return (JsonNode)new JsonObject { ["done"] = set.Length > 0 ? $"{set} on {at.Count} object{(at.Count == 1 ? "" : "s")}." : $"Load sets off {at.Count} object{(at.Count == 1 ? "" : "s")}.", ["objects"] = at.Count };
        });
    }

    private static JsonNode PasteLoads(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var from = a.Need("from");
        var types = a.Texts("types").Select(t => t.Trim('"').ToUpperInvariant()).ToHashSet(StringComparer.Ordinal);
        var objects = a.Texts("objects");
        if (objects.Count == 0) throw new ToolInputException("Name the objects, as label@story.");
        static (string, string) Split(string o) { var at = o.LastIndexOf('@'); if (at <= 0) throw new ToolInputException($"'{o}' is not label@story."); return (o[..at], o[(at + 1)..]); }
        var m0 = link.Model;
        // area:1@Story1 where a frame is 1 too: without the kind the frame's loads were looked for (2027-01-02).
        var (said, plain) = ModelOps.KindOf(m0, from);
        from = plain; objects = [.. objects.Select(o => ModelOps.KindOf(m0, o).Name)];
        var (fl, fs) = Split(from);
        string kind = said == "area" && m0.AreaOn(fl, fs) is not null ? "shell" : m0.LineOn(fl, fs) is not null ? "frame" : m0.AreaOn(fl, fs) is not null ? "shell" : m0.Point(fl) is not null ? "joint" : throw new ToolInputException($"There is no object {from}.");
        foreach (var o in objects)
        {
            var (l, s) = Split(o);
            var ok = kind == "joint" ? m0.Point(l) is not null && m0.StoryIndex(s) >= 0 : kind == "frame" ? m0.LineOn(l, s) is not null : m0.AreaOn(l, s) is not null;
            if (!ok) throw new ToolInputException($"There is no {kind} {o}: loads are pasted on objects of the same kind.");
        }
        return link.Edit(m =>
        {
            List<T> Paste<T>(List<T> list, Func<string, string, List<string>, T> make) where T : ObjectLoad
            {
                bool Typed(ObjectLoad x) => types.Contains((E2kText.Value(x.Tokens, "TYPE") ?? "").Trim('"').ToUpperInvariant());
                var src = list.Where(x => x.Object == fl && x.Story == fs && Typed(x)).ToList();
                foreach (var o in objects)
                {
                    var (l, s) = Split(o);
                    if (l == fl && s == fs) continue;
                    list.RemoveAll(x => x.Object == l && x.Story == s && Typed(x));
                    list.AddRange(src.Select(x => make(l, s, [.. x.Tokens])));
                }
                return src;
            }
            var n = kind == "joint" ? Paste(m.PointLoads, (l, s, t) => new PointLoad { Object = l, Story = s, Tokens = t }).Count
                : kind == "frame" ? Paste(m.LineLoads, (l, s, t) => new LineLoad { Object = l, Story = s, Tokens = t }).Count
                : Paste(m.AreaLoads, (l, s, t) => new AreaLoad { Object = l, Story = s, Tokens = t }).Count;
            return (JsonNode)new JsonObject { ["done"] = $"{n} load{(n == 1 ? "" : "s")} of {from} pasted on {objects.Count} object{(objects.Count == 1 ? "" : "s")}.", ["loads"] = n };
        });
    }

    private static JsonNode AssignSapLoads(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var rows = new List<Dictionary<string, string>>();
        if (a.TryGetProperty("rows", out var rs) && rs.ValueKind == JsonValueKind.Array)
            foreach (var r in rs.EnumerateArray())
                rows.Add(r.ValueKind == JsonValueKind.Object ? r.EnumerateObject().ToDictionary(x => x.Name, x => x.Value.ValueKind switch
                {
                    JsonValueKind.String => x.Value.GetString() ?? "", JsonValueKind.True => "Yes", JsonValueKind.False => "No", _ => x.Value.GetRawText(),
                }, StringComparer.Ordinal) : throw new ToolInputException("Each row is an object of SAP2000's fields."));
        var option = a.Text("option", "replace");
        var table = a.Need("table");
        var objects = a.Texts("objects");
        var pattern = a.Text("pattern");
        if (option != "delete" && rows.Count == 0) throw new ToolInputException("Give the rows the form sets.");
        // Checked on a copy first: a refusal leaves the model as it was.
        Core(() => SapObjectLoads.Assign(ModelFile.FromJson(ModelFile.ToJson(link.Model)), table, objects, pattern.Length > 0 ? pattern : null, rows, option));
        var n = link.Edit(m =>
        {
            // A joint has one added mass and one set of springs in SAP2000, given in one way: what it had in another way goes (the full test of 0.5.3, 2027-01-02).
            if (option != "delete" && SapObjectTables.OneOf.FirstOrDefault(g => g.Contains(table, StringComparer.OrdinalIgnoreCase)) is { } ways)
                foreach (var other in ways.Where(w => !w.Equals(table, StringComparison.OrdinalIgnoreCase)))
                    try { SapObjectLoads.Assign(m, other, objects, null, [], "delete"); } catch (ArgumentException) { } // none there
            return SapObjectLoads.Assign(m, table, objects, pattern.Length > 0 ? pattern : null, rows, option);
        });
        return new JsonObject { ["done"] = $"{table}: {option} on {n} object{(n == 1 ? "" : "s")}{(pattern.Length > 0 ? " in " + pattern : "")}.", ["objects"] = n };
    }

    // ---- Analyze > Set Load Cases to Run ----

    private static JsonNode ModifyUndeformed(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        if (link.Model.Target == ProgramOptions.Etabs) return ModifyUndeformedEtabs(a, link);
        if (link.Model.Target != ProgramOptions.Sap2000) throw new ToolInputException("This form is SAP2000's: the model is for " + link.Model.Target + "."); // SAP2000 itself
        var how = a.Need("how").ToLowerInvariant();
        if (how == "state") return Core(() => new JsonObject { ["type"] = S2k.SapUndeformed.State(link.Model) });
        var along = a.TryGetProperty("directions", out var ways) && ways.ValueKind == JsonValueKind.Array ? new[] { "X", "Y", "Z" }.Select(w => ways.EnumerateArray().Any(x => x.GetString() == w)).ToArray() : null;
        if (along?.Contains(true) == false) throw new ToolInputException("Pick at least one direction.");
        var only = a.TryGetProperty("joints", out var picked) && picked.ValueKind == JsonValueKind.Array ? picked.EnumerateArray().Select(x => x.ToString()).ToHashSet(StringComparer.Ordinal) : null;
        var u = new Dictionary<string, double[]>(StringComparer.Ordinal);
        if (how != "reinstate" && a.TryGetProperty("displacements", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var r in list.EnumerateArray())
            {
                if (r.ValueKind != JsonValueKind.Array || r.GetArrayLength() != 4 || Enumerable.Range(1, 3).Any(i => r[i].ValueKind != JsonValueKind.Number)) throw new ToolInputException("Each of 'displacements' is [joint, U1, U2, U3].");
                u[r[0].ValueKind == JsonValueKind.String ? r[0].GetString()! : r[0].ToString()] = [r[1].GetDouble(), r[2].GetDouble(), r[3].GetDouble()];
            }
        if (how != "reinstate" && u.Count == 0) throw new ToolInputException("Run the analysis first: the geometry is changed by the displacements the program worked out.");
        return Core(() => link.EditWhole(m =>
        {
            var done = how switch
            {
                "target" => S2k.SapUndeformed.ToTarget(m, a.Need("case"), a.Text("stage"), a.Number("scale", 1), u, along, only),
                "mode" => S2k.SapUndeformed.ToMode(m, a.Need("case"), (int)a.Number("mode", 1), a.Number("max_displacement", 0), a.Text("direction", "Resultant"), u, along, only),
                "reinstate" => S2k.SapUndeformed.Reinstate(m),
                _ => throw new ArgumentException("how is target, mode or reinstate."),
            };
            return (done.Model, (JsonNode)new JsonObject { ["joints_moved"] = done.Joints, ["largest_move"] = done.Largest, ["left_to_target_before"] = how == "target" ? done.Left : null });
        }));
    }

    /// <summary>ETABS's form (23.2's own saves and pictures, forms-054 2027-01-02): the joints go by label and story.</summary>
    private static JsonNode ModifyUndeformedEtabs(JsonElement a, OfflineEtabs link)
    {
        var how = a.Need("how").ToLowerInvariant();
        if (how == "state") return Core(() => new JsonObject { ["type"] = UndeformedGeometry.State(link.Model), ["case"] = link.Model.Undeformed is { } g ? g.Kind == 2 ? g.ModeCase : g.Case : null, ["scale"] = link.Model.Undeformed?.Factor, ["mode"] = link.Model.Undeformed?.Mode, ["max_displacement"] = link.Model.Undeformed?.Largest });
        var u = new Dictionary<(string, string), double[]>();
        if (how != "reinstate" && a.TryGetProperty("displacements", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var r in list.EnumerateArray())
            {
                if (r.ValueKind != JsonValueKind.Array || r.GetArrayLength() != 4 || Enumerable.Range(1, 3).Any(i => r[i].ValueKind != JsonValueKind.Number)) throw new ToolInputException("Each of 'displacements' is [joint, U1, U2, U3].");
                var name = r[0].ToString();
                if (name.IndexOf('@') is > 0 and var at) u[(name[..at], name[(at + 1)..])] = [r[1].GetDouble(), r[2].GetDouble(), r[3].GetDouble()];
            }
        if (how != "reinstate" && u.Count == 0) throw new ToolInputException("Run the analysis first: the geometry is changed by the displacements the program worked out, each joint by its label@story.");
        // The form says where the run's files are and each joint's unique name: the shape's digits are read there.
        if (how == "mode" && a.Text("run") is { Length: > 0 } run && a.TryGetProperty("unique_names", out var unique) && unique.ValueKind == JsonValueKind.Object)
            u = ProgramFiles.SolverModeShape.Of(run, a.Text("shape_case", a.Text("case")), a.Text("shape_case").Length > 0 ? (int)a.Number("shape_step", 1) : (int)a.Number("mode", 1), u, k => unique.TryGetProperty(k.Item1 + "@" + k.Item2, out var n) ? n.ToString() : null) ?? u;
        return link.Edit(m => Core(() =>
        {
            var done = how switch
            {
                "target" => UndeformedGeometry.ToTarget(m, a.Need("case"), a.Number("scale", 1), u),
                "mode" => UndeformedGeometry.ToMode(m, a.Need("case"), (int)a.Number("mode", 1), a.Number("max_displacement", 0), a.Text("direction", "Resultant"), u, a.Text("shape_case")),
                "reinstate" => UndeformedGeometry.Reinstate(m),
                _ => throw new ArgumentException("how is target, mode or reinstate."),
            };
            return (JsonNode)new JsonObject { ["joints_moved"] = done.Joints, ["largest_move"] = done.Largest };
        }));
    }

    private static JsonNode SetCasesToRun(JsonElement a, ICsiLink e)
    {
        static List<string> Given(JsonElement a, string key) =>
            a.ValueKind == JsonValueKind.Object && a.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList() : [];
        var run = Given(a, "run");
        var notRun = Given(a, "not_run");
        bool? all = a.ValueKind == JsonValueKind.Object && a.TryGetProperty("all", out var al) && al.ValueKind is JsonValueKind.True or JsonValueKind.False ? al.GetBoolean() : null;
        return Offline(e).Edit(m => Core(() =>
        {
            var cases = RunCases.List(m);
            if (run.Concat(notRun).FirstOrDefault(n => !cases.Exists(c => c.Name == n)) is { } bad) throw new ArgumentException($"The model has no load case {bad}.");
            var off = all switch { true => new HashSet<string>(StringComparer.Ordinal), false => cases.Select(c => c.Name).ToHashSet(StringComparer.Ordinal), _ => RunCases.NotRun(m) };
            foreach (var n in run) off.Remove(n);
            foreach (var n in notRun) off.Add(n);
            RunCases.SetNotRun(m, cases.Select(c => c.Name).Where(off.Contains));
            var count = cases.Count - off.Count;
            return (JsonNode)new JsonObject
            {
                ["done"] = $"{count} of {cases.Count} load case{(cases.Count == 1 ? "" : "s")} set to run.",
                ["not_run"] = new JsonArray(cases.Where(c => off.Contains(c.Name)).Select(c => (JsonNode)c.Name).ToArray()),
            };
        }));
    }

    /// <summary>The load cases in a new order (ETABS's Load Cases arrows, E6 of 2026-12-14): the named cases fill the places
    /// the named cases had, in the order given; the rest keep theirs. Only for a model of the program whose saves of this
    /// were read; another program's model is refused by name.</summary>
    private static JsonNode OrderCases(JsonElement a, ICsiLink e)
    {
        var order = a.TryGetProperty("order", out var o) && o.ValueKind == JsonValueKind.Array ? o.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList() : [];
        if (order.Count == 0) throw new ToolInputException("Give the load cases in their new order.");
        if (order.Distinct(StringComparer.Ordinal).Count() != order.Count) throw new ToolInputException("A load case is named twice.");
        var link = Offline(e);
        if (link.Model.Target is not ("etabs" or "safe" or "")) throw new ToolInputException("The load case order is changed only in an etabs or safe model: its file's order is the one read from the program's own save.");
        return link.Edit(m => Core(() =>
        {
            if (order.FirstOrDefault(n => !m.LoadCases.Exists(c => c.Name == n)) is { } bad) throw new ArgumentException($"The model has no load case {bad}.");
            var places = m.LoadCases.Select((c, i) => (c, i)).Where(x => order.Contains(x.c.Name)).Select(x => x.i).ToList();
            var cases = order.Select(n => m.LoadCases.Find(c => c.Name == n)!).ToList();
            for (var k = 0; k < places.Count; k++) m.LoadCases[places[k]] = cases[k];
            return (JsonNode)new JsonObject { ["order"] = new JsonArray(m.LoadCases.Select(c => (JsonNode)c.Name).ToArray()) };
        }));
    }

    // ---- what the forms show ----

    public static JsonObject Definitions(StructuralModel m)
    {
        var ms = MassSource.Of(m);
        var pd = AnalysisDefs.PDelta(m);
        return new JsonObject
        {
            ["functions"] = new JsonArray(AnalysisDefs.ListFunctions(m).Select(f => (JsonNode)new JsonObject
            {
                ["name"] = f.Name, ["kind"] = f.Kind, ["damping"] = f.Damping, ["points"] = new JsonArray(f.Points.Select(p => (JsonNode)Pair(p)).ToArray()),
                ["source"] = AnalysisDefs.FunctionSource(m, f.Name) is { } src ? new JsonObject(src.Where(x => x.Key != "Name").Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value))) : null,
                ["used_by"] = new JsonArray(AnalysisDefs.UsersOfFunction(m, f.Name).Select(x => (JsonNode)x).ToArray()),
                ["sap_table"] = SapFunctions.Find(m, f.Name),
                ["sap_values"] = SapFunctions.Find(m, f.Name) is { } st ? new JsonObject(SapFunctions.Parameters(m, st, f.Name).Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value))) : null,
                ["etabs_table"] = EtabsFunctions.Find(m, f.Name),
                ["etabs_values"] = EtabsFunctions.Find(m, f.Name) is { } et ? new JsonObject(EtabsFunctions.Parameters(m, et, f.Name).Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value))) : null,
                ["etabs_points"] = EtabsFunctions.Find(m, f.Name) is { } et2 ? new JsonArray(EtabsFunctions.Points(m, et2, f.Name).Select(p => (JsonNode)Pair(p)).ToArray()) : null,
            }).Concat(SapFunctions.Others(m).Select(f => (JsonNode)new JsonObject
            {
                // SAP2000's power spectral density and steady state functions.
                ["name"] = f.Name, ["kind"] = f.Kind, ["damping"] = 0, ["points"] = new JsonArray(f.Points.Select(p => (JsonNode)Pair(p)).ToArray()),
                ["source"] = AnalysisDefs.FunctionSource(m, f.Name) is { } src ? new JsonObject(src.Where(x => x.Key != "Name").Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value))) : null,
                ["used_by"] = new JsonArray(AnalysisDefs.UsersOfFunction(m, f.Name).Select(x => (JsonNode)x).ToArray()),
                ["sap_table"] = SapFunctions.Find(m, f.Name),
                ["sap_values"] = new JsonObject(SapFunctions.Parameters(m, SapFunctions.Find(m, f.Name)!, f.Name).Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value))),
            })).ToArray()),
            ["load_cases"] = new JsonArray(m.LoadCases.Select(c =>
            {
                var d = AnalysisDefs.ReadCase(c);
                return (JsonNode)new JsonObject
                {
                    ["name"] = d.Name, ["type"] = d.Type, ["initial_case"] = d.InitialCase, ["max_modes"] = d.MaxModes, ["min_modes"] = d.MinModes,
                    ["eigen_shift"] = d.EigenShift, ["eigen_cutoff"] = d.EigenCutoff, ["eigen_tolerance"] = d.EigenTolerance,
                    ["modal_case"] = d.ModalCase, ["modal_combo"] = d.ModalCombo, ["dir_combo"] = d.DirCombo, ["damping"] = d.Damping, ["eccentricity"] = d.Eccentricity,
                    ["steps"] = d.Steps, ["step_size"] = d.StepSize, ["geometric"] = d.Geometric, ["run"] = RunCases.Runs(m, d.Name),
                    ["loads"] = new JsonArray(d.Loads.Select(l => (JsonNode)new JsonObject
                    {
                        [l.Kind == "accel" ? "accel" : "pattern"] = l.Name, ["factor"] = l.Factor, ["function"] = l.Function, ["angle"] = l.Angle, ["arrival"] = l.Arrival,
                    }).ToArray()),
                };
            }).ToArray()),
            ["cases_to_run"] = new JsonArray(RunCases.List(m).Select(c => (JsonNode)new JsonObject { ["name"] = c.Name, ["type"] = c.Type, ["run"] = c.Run }).ToArray()),
            ["case_types"] = new JsonArray(ProgramOptions.CaseTypes(m.Target).Select(t => (JsonNode)t).ToArray()),
            ["modal_combos"] = new JsonArray(AnalysisDefs.ModalCombos.Select(t => (JsonNode)t).ToArray()),
            ["dir_combos"] = new JsonArray(AnalysisDefs.DirCombos.Select(t => (JsonNode)t).ToArray()),
            ["mass_source"] = new JsonObject
            {
                ["name"] = ms.Name, ["elements"] = ms.Elements, ["added_mass"] = ms.AddedMass,
                ["lateral"] = ms.Lateral, ["vertical"] = ms.Vertical, ["lump"] = ms.Lump, ["move"] = ms.Move, ["move_x"] = ms.MoveX, ["move_y"] = ms.MoveY,
                ["loads"] = new JsonArray(ms.Loads.Select(l => (JsonNode)new JsonObject { ["pattern"] = l.Pattern, ["factor"] = l.Factor }).ToArray()),
            },
            // Every mass source the model keeps (SAP2000 and ETABS keep several by name), the default one marked.
            ["mass_sources"] = new JsonArray(MassSource.All(m).DefaultIfEmpty(ms).Select(s => (JsonNode)new JsonObject
            {
                ["name"] = s.Name, ["elements"] = s.Elements, ["added_mass"] = s.AddedMass, ["is_default"] = s.IsDefault,
                ["lateral"] = s.Lateral, ["vertical"] = s.Vertical, ["lump"] = s.Lump, ["move"] = s.Move, ["move_x"] = s.MoveX, ["move_y"] = s.MoveY,
                ["loads"] = new JsonArray(s.Loads.Select(l => (JsonNode)new JsonObject { ["pattern"] = l.Pattern, ["factor"] = l.Factor }).ToArray()),
            }).ToArray()),
            ["pdelta"] = new JsonObject
            {
                ["method"] = pd.Method, ["iterations"] = pd.Iterations, ["tolerance"] = pd.Tolerance,
                ["loads"] = new JsonArray(pd.Loads.Select(l => (JsonNode)new JsonObject { ["pattern"] = l.Pattern, ["factor"] = l.Factor }).ToArray()),
            },
            ["load_kinds"] = new JsonArray(AnalysisDefs.LoadKinds.Select(t => (JsonNode)t).ToArray()),
        };
    }
}
