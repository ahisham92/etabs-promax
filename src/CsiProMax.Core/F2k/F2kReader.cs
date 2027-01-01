using System.Globalization;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.S2k;
using static CsiProMax.E2k.E2kText;

namespace CsiProMax.F2k;

/// <summary>
/// Opens a SAFE text file (.f2k, .$fk) as a Modeler model. A file CSI ProMax wrote comes back exactly (the whole model
/// is carried in it, see <see cref="EmbeddedModel"/>). A file SAFE wrote is read from its tables, which are SAFE 20's
/// and later (as SAFE 20.1 and 23.1 export them): its floor becomes a story at the slab's level, with the base under it
/// where the columns and walls start, and its slabs, beams, columns, walls, supports, soil, tendons, design strips,
/// loads, load cases and combinations. SAFE's tables are put in SAP2000's words and read by the same reader, so a
/// member, a load or a case comes in the same way from either program. Nothing is asked; what has no place yet is
/// named in the notes.
/// </summary>
public static class F2kReader
{
    public static S2kReader.Result ReadFile(string path) => Read(File.ReadAllText(path), Path.GetFileNameWithoutExtension(path));

    public static S2kReader.Result Read(string text, string title = "Model")
    {
        if (EmbeddedModel.Read(text) is { } carried) return new S2kReader.Result(carried, true, []);
        var f = CsiTableText.Parse(text);
        if (f.Count == 0) throw new E2kFormatException("This is not a SAFE text file: it has no tables.");
        var notes = new List<string>();
        var (sap, used) = AsSap(f, notes);
        var m = S2kReader.Tables(sap, title, notes);
        // The notes name SAP2000's tables the translation made; say SAFE's instead.
        notes.RemoveAll(n => n.StartsWith("The table \"", StringComparison.Ordinal));
        SafeOnly(m, f, notes);
        used.UnionWith(SafeTables);
        m.Target = "safe";
        // Every other table (design preferences and overwrites, punching checks, insertion points, options, ...) is
        // kept as the file has it and goes back into the .f2k: nothing of the file is lost, and nothing is asked.
        foreach (var name in f.Keys.Where(k => !used.Contains(k) && !Derived(k)))
            KeptTables.Keep(m, "safe", name, f[name]);
        // Groups, offsets and insertion points were read for ETABS and SAP2000 too; SAFE gets them back as they were.
        foreach (var name in BothWays.Where(f.ContainsKey)) KeptTables.Keep(m, "safe", name, f[name]);
        // And the whole file, so saving it again gives SAFE back every table, row and field it wrote (F2kSource).
        F2kSource.Remember(m, f, CsiTableText.Names(text));
        return new S2kReader.Result(m, false, notes.Distinct().ToList());
    }

    /// <summary>What SAFE works out from the rest of the file each time it writes it (summaries, lists, discretized tendons).</summary>
    private static bool Derived(string table) =>
        table.EndsWith("SUMMARY", StringComparison.Ordinal) || table.StartsWith("MATERIAL LIST", StringComparison.Ordinal)
        || table is "TENDON DISCRETIZED POINTS" or "TENDON - TOTAL ELONGATION";

    /// <summary>Tables read into the model and also kept for the .f2k, which has no writer of its own for them yet.</summary>
    private static readonly string[] BothWays = ["GROUP DEFINITIONS", "GROUP ASSIGNMENTS", "FRAME ASSIGNMENTS - END LENGTH OFFSETS", "FRAME ASSIGNMENTS - INSERTION POINT", "LINK PROPERTY DEFINITIONS - LINEAR"];

    /// <summary>What SAFE writes about its own screen, options and summaries: nothing of the model is in them.</summary>
    private static bool Quiet(string table) =>
        table.StartsWith("PREFERENCES", StringComparison.Ordinal) || table.StartsWith("OPTIONS", StringComparison.Ordinal) || table.StartsWith("ANALYSIS OPTIONS", StringComparison.Ordinal)
        || table.EndsWith("SUMMARY", StringComparison.Ordinal) || table.StartsWith("MATERIAL LIST", StringComparison.Ordinal)
        || table is "MISCELLANEOUS OPTIONS" or "PROJECT INFORMATION" or "DATABASE TABLE NAMED SET DEFINITIONS" or "DIMENSION LINE OBJECT GEOMETRY" or "ANALYSIS MODELING OPTIONS"
            or "TENDON DISCRETIZED POINTS" or "TENDON - TOTAL ELONGATION" or "GRID DEFINITIONS - GENERAL"
            or "FRAME SECTION PROPERTY DEFINITIONS - AUTO SELECT LIST" or "FRAME ASSIGNMENTS - OUTPUT STATIONS" or "FRAME ASSIGNMENTS - FRAME AUTO MESH OPTIONS"
            or "FRAME ASSIGNMENTS - FRAME FLOOR MESHING OPTION" or "AREA ASSIGNMENTS - FLOOR AUTO MESH OPTIONS" or "AREA ASSIGNMENTS - AUTO EDGE CONSTRAINTS";

    private static string S(Dictionary<string, string> row, string key, string fallback = "") => row.TryGetValue(key, out var v) ? v : fallback;
    private static double D(Dictionary<string, string> row, string key, double fallback = 0) =>
        row.TryGetValue(key, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : fallback;
    private static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    private static (Dictionary<string, List<Dictionary<string, string>>> Sap, HashSet<string> Used) AsSap(Dictionary<string, List<Dictionary<string, string>>> f, List<string> notes)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<Dictionary<string, string>> T(string name) { used.Add(name); return f.TryGetValue(name, out var rows) ? rows : []; }
        var sap = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        void Put(string table, IEnumerable<Dictionary<string, string>> rows) { if (!sap.TryGetValue(table, out var l)) sap[table] = l = []; l.AddRange(rows); }
        static Dictionary<string, string> R(params (string K, string V)[] kv) { var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var (k, v) in kv) d[k] = v; return d; }
        static string Name(Dictionary<string, string> r) => S(r, "UniqueName", S(r, "Unique Name", S(r, "Name")));

        Put("PROGRAM CONTROL", T("PROGRAM CONTROL"));

        // Levels: the slab's level (SAFE's datum) and every other height a point is at, the base the lowest.
        var points = T("POINT OBJECT CONNECTIVITY");
        var general = T("GRID DEFINITIONS - GENERAL").FirstOrDefault();
        var datum = general is not null && general.ContainsKey("Model Datum") ? D(general, "Model Datum") : (double?)null;
        var zs = points.Select(p => D(p, "Z")).Append(datum ?? 0).Distinct().OrderBy(z => z).ToList();
        var levels = new List<double>();
        foreach (var z in zs) if (levels.Count == 0 || z - levels[^1] > 1e-4) levels.Add(z);
        var floor = datum ?? (points.Count > 0 ? points.GroupBy(p => Math.Round(D(p, "Z"), 6)).OrderByDescending(g => g.Count()).First().Key : 0);
        var floorName = general is not null && S(general, "Datum Name") is { Length: > 0 } dn ? dn : "Story1";
        var belowName = general is not null && S(general, "Story Name Below") is { Length: > 0 } bn ? bn : "Base";
        // A slab on the ground (nothing below it) still gets a base under it, a story height down.
        if (levels.Count > 0 && Math.Abs(levels[0] - floor) <= 1e-4)
        {
            var h = general is not null && D(general, "Story Height Below") > 0 ? D(general, "Story Height Below") : 1;
            levels.Insert(0, floor - h);
        }
        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Put("GRID LINES", levels.Select((z, i) =>
        {
            var n = Math.Abs(z - floor) <= 1e-4 ? floorName : i == 0 ? belowName : z < floor ? $"{belowName} {i}" : $"{floorName} Above {i}";
            if (!named.Add(n)) n = n + " " + i.ToString(CultureInfo.InvariantCulture);
            return R(("AxisDir", "Z"), ("GridID", n), ("XRYZCoord", N(z)));
        }));
        Put("GRID LINES", T("GRID DEFINITIONS - GRID LINES").Where(g => !OtherSystem(T, g)).Select(g => R(("AxisDir", S(g, "Grid Line Type").StartsWith("Y", StringComparison.OrdinalIgnoreCase) ? "Y" : "X"), ("GridID", S(g, "ID")), ("XRYZCoord", S(g, "Ordinate")),
            ("Visible", S(g, "Visible", "Yes")), ("BubbleLoc", S(g, "Bubble Location")))));

        // Materials: the same fields as SAP2000's, in tables of other names.
        Put("MATERIAL PROPERTIES 01 - GENERAL", T("MATERIAL PROPERTIES - GENERAL"));
        Put("MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES", T("MATERIAL PROPERTIES - BASIC MECHANICAL PROPERTIES"));
        Put("MATERIAL PROPERTIES 03A - STEEL DATA", T("MATERIAL PROPERTIES - STEEL DATA"));
        Put("MATERIAL PROPERTIES 03B - CONCRETE DATA", T("MATERIAL PROPERTIES - CONCRETE DATA"));
        Put("MATERIAL PROPERTIES 03E - REBAR DATA", T("MATERIAL PROPERTIES - REBAR DATA"));
        Put("MATERIAL PROPERTIES 03F - TENDON DATA", T("MATERIAL PROPERTIES - TENDON DATA"));

        // Frame sections, with their modifiers.
        (string, string)[] Mods(Dictionary<string, string> r) =>
        [
            ("AMod", S(r, "Area Modifier", "1")), ("A2Mod", S(r, "As2 Modifier", "1")), ("A3Mod", S(r, "As3 Modifier", "1")), ("JMod", S(r, "J Modifier", "1")),
            ("I2Mod", S(r, "I22 Modifier", "1")), ("I3Mod", S(r, "I33 Modifier", "1")), ("MMod", S(r, "Mass Modifier", "1")), ("WMod", S(r, "Weight Modifier", "1")),
        ];
        Put("FRAME SECTION PROPERTIES 01 - GENERAL", T("FRAME SECTION PROPERTY DEFINITIONS - CONCRETE RECTANGULAR").Select(r => R([("SectionName", S(r, "Name")), ("Material", S(r, "Material")), ("Shape", "Rectangular"),
            ("t3", S(r, "Depth")), ("t2", S(r, "Width")), ("ConcBeam", S(r, "Design Type") == "Beam" ? "Yes" : "No"), .. Mods(r)])));
        Put("FRAME SECTION PROPERTIES 01 - GENERAL", T("FRAME SECTION PROPERTY DEFINITIONS - CONCRETE CIRCLE").Select(r => R([("SectionName", S(r, "Name")), ("Material", S(r, "Material")), ("Shape", "Circle"),
            ("t3", S(r, "Diameter")), .. Mods(r)])));
        Put("FRAME SECTION PROPERTIES 01 - GENERAL", T("FRAME SECTION PROPERTY DEFINITIONS - CONCRETE TEE").Select(r => R([("SectionName", S(r, "Name")), ("Material", S(r, "Material")), ("Shape", "Tee"),
            ("t3", S(r, "Total Depth")), ("t2", S(r, "Total Width")), ("tf", S(r, "Flange Thickness")), ("tw", S(r, "Web Thickness at Flange")), ("ConcBeam", S(r, "Design Type") == "Beam" ? "Yes" : "No"), .. Mods(r)])));
        Put("FRAME SECTION PROPERTIES 01 - GENERAL", T("FRAME SECTION PROPERTY DEFINITIONS - CONCRETE L").Select(r => R([("SectionName", S(r, "Name")), ("Material", S(r, "Material")), ("Shape", "Concrete L"),
            ("t3", S(r, "Total Depth")), ("t2", S(r, "Total Width")), ("tf", S(r, "Horizontal Leg Thickness")), ("tw", S(r, "Vertical Leg Thickness at Corner")), ("ConcBeam", S(r, "Design Type") == "Beam" ? "Yes" : "No"), .. Mods(r)])));
        Put("FRAME SECTION PROPERTIES 01 - GENERAL", T("FRAME SECTION PROPERTY DEFINITIONS - STEEL I/WIDE FLANGE").Select(r => R([("SectionName", S(r, "Name")), ("Material", S(r, "Material")), ("Shape", "I/Wide Flange"),
            ("t3", S(r, "Total Depth")), ("t2", S(r, "Top Flange Width")), ("tf", S(r, "Top Flange Thickness")), ("tw", S(r, "Web Thickness")),
            ("t2b", S(r, "Bottom Flange Width")), ("tfb", S(r, "Bottom Flange Thickness")), .. Mods(r)])));

        // Slab and wall properties.
        (string, string)[] ShellMods(Dictionary<string, string> r) =>
        [
            ("F11Mod", S(r, "f11 Modifier", "1")), ("F22Mod", S(r, "f22 Modifier", "1")), ("F12Mod", S(r, "f12 Modifier", "1")), ("M11Mod", S(r, "m11 Modifier", "1")),
            ("M22Mod", S(r, "m22 Modifier", "1")), ("M12Mod", S(r, "m12 Modifier", "1")), ("V13Mod", S(r, "v13 Modifier", "1")), ("V23Mod", S(r, "v23 Modifier", "1")),
            ("MMod", S(r, "Mass Modifier", "1")), ("WMod", S(r, "Weight Modifier", "1")),
        ];
        Put("AREA SECTION PROPERTIES", T("SLAB PROPERTY DEFINITIONS").Select(r => R([("Section", S(r, "Name")), ("Material", S(r, "Material")), ("AreaType", "Shell"),
            ("Type", S(r, "Modeling Type", "Shell-Thick")), ("Thickness", S(r, "Slab Thickness")), ("SlabType", S(r, "Property Type", "Slab")), .. ShellMods(r)])));
        Put("AREA SECTION PROPERTIES", T("WALL PROPERTY DEFINITIONS - SPECIFIED").Select(r => R([("Section", S(r, "Name")), ("Material", S(r, "Material")), ("AreaType", "Shell"),
            ("Type", S(r, "Modeling Type", "Shell-Thin")), ("Thickness", S(r, "Wall Thickness")), .. ShellMods(r)])));

        // Groups, frame end offsets and insertion points, and linear links, in SAP2000's tables.
        Put("GROUPS 1 - DEFINITIONS", T("GROUP DEFINITIONS").Select(r => R(("GroupName", S(r, "Name")), ("Color", S(r, "Color")))));
        Put("GROUPS 2 - ASSIGNMENTS", T("GROUP ASSIGNMENTS").Select(r => R(("GroupName", S(r, "Group Name")), ("ObjectType", S(r, "Object Type") switch { "Point" => "Joint", "Line" or "Beam" or "Column" or "Brace" => "Frame", "Floor" or "Wall" or "Area" => "Area", var o => o }),
            ("ObjectLabel", S(r, "Object Unique Name", S(r, "Object Label"))))));
        Put("FRAME OFFSET ALONG LENGTH ASSIGNMENTS", T("FRAME ASSIGNMENTS - END LENGTH OFFSETS")
            .Where(r => !S(r, "Offset Option", "Auto").Equals("Auto", StringComparison.OrdinalIgnoreCase) || D(r, "Offset I") != 0 || D(r, "Offset J") != 0 || D(r, "Rigid Factor") != 0)
            .Select(r => R(("Frame", Name(r)), ("LengthType", "User Defined"), ("Offset1", S(r, "Offset I", "0")), ("Offset2", S(r, "Offset J", "0")), ("RZ", S(r, "Rigid Factor", "0")))));
        Put("FRAME INSERTION POINT ASSIGNMENTS", T("FRAME ASSIGNMENTS - INSERTION POINT").Select(r => R(("Frame", Name(r)), ("CardinalPt", S(r, "Cardinal Point", "10")))));
        var links = T("LINK PROPERTY DEFINITIONS - LINEAR");
        Put("LINK PROPERTY DEFINITIONS 01 - GENERAL", links.Select(r => R(("Link", S(r, "Name")), ("LinkType", "Linear"))));
        Put("LINK PROPERTY DEFINITIONS 02 - LINEAR", links.SelectMany(r => new[] { "U1", "U2", "U3", "R1", "R2", "R3" }
            .Where(d => S(r, d + " Status", S(r, d + "Status")).Equals("Active", StringComparison.OrdinalIgnoreCase))
            .Select(d => R(("Link", S(r, "Name")), ("DOF", d), (d[0] == 'U' ? "TransKE" : "RotKE", S(r, "Stiffness " + d, "0")), (d[0] == 'U' ? "TransCE" : "RotCE", S(r, "Damping " + d, "0"))))));

        // Objects.
        // A point SAFE keeps on its own (IsSpecial Yes) goes across as a special joint, so a loose point is not lost
        // (Ahmed 2026-12-03, every edit carried in and out).
        Put("JOINT COORDINATES", points.Select(p => R(("Joint", Name(p)), ("XorR", S(p, "X")), ("Y", S(p, "Y")), ("Z", S(p, "Z")), ("SpecialJt", S(p, "IsSpecial", "No")))));
        foreach (var table in new[] { "COLUMN OBJECT CONNECTIVITY", "BEAM OBJECT CONNECTIVITY", "BRACE OBJECT CONNECTIVITY" })
            Put("CONNECTIVITY - FRAME", T(table).Select(r => R(("Frame", Name(r)), ("JointI", S(r, "UniquePtI")), ("JointJ", S(r, "UniquePtJ")))));
        foreach (var table in new[] { "FLOOR OBJECT CONNECTIVITY", "WALL OBJECT CONNECTIVITY" })
            Put("CONNECTIVITY - AREA", T(table).Select(r =>
            {
                var corners = Enumerable.Range(1, 64).Select(i => S(r, "UniquePt" + i.ToString(CultureInfo.InvariantCulture))).TakeWhile(c => c.Length > 0).ToList();
                var row = R(("Area", Name(r)), ("NumJoints", corners.Count.ToString(CultureInfo.InvariantCulture)));
                for (var i = 0; i < corners.Count; i++) row["Joint" + (i + 1).ToString(CultureInfo.InvariantCulture)] = corners[i];
                return row;
            }));
        Put("JOINT RESTRAINT ASSIGNMENTS", T("JOINT ASSIGNMENTS - RESTRAINTS").Select(r => R(("Joint", Name(r)), ("U1", S(r, "UX")), ("U2", S(r, "UY")), ("U3", S(r, "UZ")), ("R1", S(r, "RX")), ("R2", S(r, "RY")), ("R3", S(r, "RZ")))));
        Put("FRAME SECTION ASSIGNMENTS", T("FRAME ASSIGNMENTS - SECTION PROPERTIES").Select(r => R(("Frame", Name(r)), ("AnalSect", S(r, "Section Property")))));
        Put("AREA SECTION ASSIGNMENTS", T("AREA ASSIGNMENTS - SECTION PROPERTIES").Select(r => R(("Area", Name(r)), ("Section", S(r, "Section Property")))));

        // Property modifiers of slabs, walls and frames (Assign > Shell/Frame > Property Modifiers), in SAP2000's tables.
        // Before, SAFE's were not read, so the Engine showed none (Ahmed 2026-12-04: no modelling gap).
        Put("AREA STIFFNESS MODIFIERS", T("AREA ASSIGNMENTS - STIFFNESS MODIFIERS").Select(r => R(("Area", Name(r)), ("f11", S(r, "f11 Modifier", "1")), ("f22", S(r, "f22 Modifier", "1")),
            ("f12", S(r, "f12 Modifier", "1")), ("m11", S(r, "m11 Modifier", "1")), ("m22", S(r, "m22 Modifier", "1")), ("m12", S(r, "m12 Modifier", "1")), ("v13", S(r, "v13 Modifier", "1")),
            ("v23", S(r, "v23 Modifier", "1")), ("MassMod", S(r, "Mass Modifier", "1")), ("WeightMod", S(r, "Weight Modifier", "1")))));
        Put("FRAME PROPERTY MODIFIERS", T("FRAME ASSIGNMENTS - PROPERTY MODIFIERS").Select(r => R(("Frame", Name(r)), ("AMod", S(r, "Area Modifier", "1")), ("AS2Mod", S(r, "As2 Modifier", "1")),
            ("AS3Mod", S(r, "As3 Modifier", "1")), ("JMod", S(r, "J Modifier", "1")), ("I22Mod", S(r, "I22 Modifier", "1")), ("I33Mod", S(r, "I33 Modifier", "1")),
            ("MassMod", S(r, "Mass Modifier", "1")), ("WeightMod", S(r, "Weight Modifier", "1")))));

        // Section cuts by group, in SAP2000's tables (S2kReaderExtras reads them).
        Put("SECTION CUTS 1 - GENERAL", T("SECTION CUT DEFINITIONS").Where(r => !S(r, "Defined By", "Group").StartsWith("Quad", StringComparison.OrdinalIgnoreCase)).Select(r => R(("CutName", S(r, "Name")),
            ("DefinedBy", "Group"), ("Group", S(r, "Group")), ("ResultType", S(r, "Result Type", "Analysis")), ("DefaultLoc", S(r, "Result Location", "Default").StartsWith("Default", StringComparison.OrdinalIgnoreCase) ? "Yes" : "No"),
            ("GlobalX", S(r, "Location X", "0")), ("GlobalY", S(r, "Location Y", "0")), ("GlobalZ", S(r, "Location Z", "0")),
            ("AngleA", S(r, "Rotation About Z", "0")), ("AngleB", S(r, "Rotation About Y", "0")), ("AngleC", S(r, "Rotation About X", "0")))));

        // Frame end releases with their partial fixity springs, and local axis angles, in SAP2000's tables.
        var releases = T("FRAME ASSIGNMENTS - RELEASES AND PARTIAL FIXITY");
        string[] dofs = ["P", "V2", "V3", "T", "M2", "M3"];
        Put("FRAME RELEASE ASSIGNMENTS 1 - GENERAL", releases.Select(r => R([("Frame", Name(r)), .. dofs.SelectMany(d => new[] { (d + "I", S(r, d + "I", "No")), (d + "J", S(r, d + "J", "No")) })])));
        Put("FRAME RELEASE ASSIGNMENTS 2 - PARTIAL FIXITY", releases.Where(r => dofs.Any(d => D(r, d + "I Spring") != 0 || D(r, d + "J Spring") != 0))
            .Select(r => R([("Frame", Name(r)), .. dofs.SelectMany(d => new[] { (d + "I", S(r, d + "I Spring", "0")), (d + "J", S(r, d + "J Spring", "0")) })])));
        Put("FRAME LOCAL AXES ASSIGNMENTS 1 - TYPICAL", T("FRAME ASSIGNMENTS - LOCAL AXES").Select(r => R(("Frame", Name(r)), ("Angle", S(r, "Angle", "0")))));

        // Patterns, cases and combinations.
        Put("LOAD PATTERN DEFINITIONS", T("LOAD PATTERN DEFINITIONS").Select(r => R(("LoadPat", S(r, "Name")), ("DesignType", S(r, "Type")), ("SelfWtMult", S(r, "Self Weight Multiplier", "0")))));
        var summary = T("LOAD CASE DEFINITIONS - SUMMARY");
        var statics = T("LOAD CASE DEFINITIONS - LINEAR STATIC");
        var modal = T("MODAL CASE DEFINITIONS - EIGEN");
        var cases = new List<Dictionary<string, string>>();
        foreach (var name in statics.Select(r => S(r, "Name")).Distinct()) cases.Add(R(("Case", name), ("Type", "LinStatic")));
        // Nonlinear static cases, through SAP2000's tables of the same (written from ETABS 23.2's field names, which SAFE shares).
        var nonlinearCases = T("LOAD CASE DEFINITIONS - NONLINEAR STATIC");
        foreach (var g in nonlinearCases.GroupBy(r => S(r, "Name")))
        {
            var first = g.First();
            var init = S(first, "Initial Condition", "Unstressed");
            cases.Add(R(("Case", g.Key), ("Type", "NonStatic"), ("InitialCond", init.Equals("Unstressed", StringComparison.OrdinalIgnoreCase) ? "Zero" : init)));
        }
        Put("CASE - STATIC 4 - NONLINEAR PARAMETERS", nonlinearCases.GroupBy(r => S(r, "Name")).Select(g => R(("Case", g.Key), ("GeoNonLin", S(g.First(), "Geometric Nonlinearity", "None")))));
        Put("CASE - STATIC 1 - LOAD ASSIGNMENTS", nonlinearCases.Where(r => S(r, "Load Name").Length > 0).Select(r => R(("Case", S(r, "Name")), ("LoadType", "Load pattern"), ("LoadName", S(r, "Load Name")), ("LoadSF", S(r, "Load SF", "1")))));
        foreach (var r in modal) cases.Add(R(("Case", S(r, "Name")), ("Type", "LinModal")));
        // Response spectrum cases and modes by Ritz vectors, as the writer names them (not seen in a .f2k of SAFE's, 2027-01-01).
        var spectrum = T("LOAD CASE DEFINITIONS - RESPONSE SPECTRUM");
        var ritz = T("MODAL CASE DEFINITIONS - RITZ");
        var damped = T("LOAD CASE DEFINITIONS - DAMPING - MODAL").GroupBy(r => S(r, "Name")).ToDictionary(g => g.Key, g => S(g.First(), "Constant Damping", "0.05"), StringComparer.Ordinal);
        foreach (var name in ritz.Select(r => S(r, "Name")).Distinct()) cases.Add(R(("Case", name), ("Type", "LinModal")));
        foreach (var g in spectrum.GroupBy(r => S(r, "Name"))) cases.Add(R(("Case", g.Key), ("Type", "LinRespSpec"), ("ModalCase", S(g.First(), "Modal Case", "Modal"))));
        Put("CASE - MODAL 1 - GENERAL", ritz.GroupBy(r => S(r, "Name")).Select(g => R(("Case", g.Key), ("ModeType", "Ritz"), ("MaxNumModes", S(g.First(), "Max Modes", "12")), ("MinNumModes", S(g.First(), "Min Modes", "1")))));
        Put("CASE - RESPONSE SPECTRUM 1 - GENERAL", spectrum.GroupBy(r => S(r, "Name")).Select(g => R(("Case", g.Key), ("ModalCombo", S(g.First(), "Modal Combo Method", "CQC")), ("DirCombo", S(g.First(), "Directional Combo Type", "SRSS")),
            ("DampingType", "Constant"), ("ConstDamp", damped.GetValueOrDefault(g.Key, "0.05")), ("EccenRatio", S(g.First(), "Eccentricity Ratio", "0")))));
        Put("CASE - RESPONSE SPECTRUM 2 - LOAD ASSIGNMENTS", spectrum.Select(r => R(("Case", S(r, "Name")), ("LoadType", "Acceleration"), ("LoadName", S(r, "Load Name")), ("CoordSys", "GLOBAL"), ("Angle", S(r, "Angle", "0")),
            ("TransAccSF", S(r, "Trans Accel SF", "1")), ("Function", S(r, "Function")))));
        Put("FUNCTION - RESPONSE SPECTRUM - USER", T("FUNCTIONS - RESPONSE SPECTRUM - USER DEFINED").GroupBy(r => S(r, "Name")).SelectMany(g => g.Select(r => R(("Name", g.Key), ("Period", S(r, "Period")), ("Accel", S(r, "Value")), ("FuncDamp", S(g.First(), "Damping Ratio", "0.05"))))));
        foreach (var r in summary.Where(r => S(r, "Type") is not ("Linear Static" or "Modal - Eigen" or "Hyperstatic" or "Nonlinear Static" or "Response Spectrum" or "Modal - Ritz")))
            notes.Add($"Load case {S(r, "Name")} is SAFE's {S(r, "Type")} case, which this reader does not take yet; it was not read.");
        Put("LOAD CASE DEFINITIONS", cases);
        Put("CASE - STATIC 1 - LOAD ASSIGNMENTS", statics.Where(r => S(r, "Load Type", "Load") == "Load").Select(r => R(("Case", S(r, "Name")), ("LoadType", "Load pattern"), ("LoadName", S(r, "Load Name")), ("LoadSF", S(r, "Load SF", "1")))));
        Put("CASE - MODAL 1 - GENERAL", modal.Select(r => R(("Case", S(r, "Name")), ("ModeType", "Eigen"), ("MaxNumModes", S(r, "Max Modes", "12")), ("MinNumModes", S(r, "Min Modes", "1")), ("SafeShift", S(r, "Freq Shift", "0")), ("SafeCutoff", S(r, "Cutoff Freq", "0")), ("SafeTol", S(r, "Convergence Tol", "1E-09")))));
        Put("SAFE RITZ LOADS", ritz.Where(r => S(r, "Load Name").Length > 0).Select(r => R(("Case", S(r, "Name")), ("LoadType", S(r, "Load Type")), ("LoadName", S(r, "Load Name")))));
        var combos = T("LOAD COMBINATION DEFINITIONS");
        var comboNames = combos.Select(r => S(r, "Name")).ToHashSet(StringComparer.Ordinal);
        var comboType = new Dictionary<string, string>(StringComparer.Ordinal);
        Put("COMBINATION DEFINITIONS", combos.Select(r =>
        {
            var name = S(r, "Name");
            if (S(r, "Type") is { Length: > 0 } t) comboType[name] = t;
            var item = S(r, "Load Name");
            return R(("ComboName", name), ("ComboType", comboType.GetValueOrDefault(name, "Linear Add")), ("CaseName", item), ("ScaleFactor", S(r, "SF", "1")),
                ("CaseType", comboNames.Contains(item) ? "Response Combo" : "Linear Static"));
        }));

        // Loads.
        Put("AREA LOADS - UNIFORM", T("AREA LOAD ASSIGNMENTS - UNIFORM").Select(r => R(("Area", Name(r)), ("LoadPat", S(r, "Load Pattern")), ("Dir", S(r, "Direction", "Gravity")), ("UnifLoad", S(r, "Load")))));
        Put("FRAME LOADS - DISTRIBUTED", T("FRAME LOADS ASSIGNMENTS - DISTRIBUTED").Select(r => R(("Frame", Name(r)), ("LoadPat", S(r, "Load Pattern")), ("Type", S(r, "Load Type", "Force")),
            ("Dir", S(r, "Direction", "Gravity")), ("DistType", S(r, "Distance Type", "Relative").StartsWith("Abs", StringComparison.OrdinalIgnoreCase) ? "AbsDist" : "RelDist"),
            ("RelDistA", S(r, "Relative Distance A", "0")), ("RelDistB", S(r, "Relative Distance B", "1")), ("AbsDistA", S(r, "Absolute Distance A", "0")), ("AbsDistB", S(r, "Absolute Distance B", "0")),
            ("FOverLA", S(r, "Force A", S(r, "Force"))), ("FOverLB", S(r, "Force B", S(r, "Force"))))));
        Put("FRAME LOADS - POINT", T("FRAME LOADS ASSIGNMENTS - POINT").Select(r => R(("Frame", Name(r)), ("LoadPat", S(r, "Load Pattern")), ("Type", S(r, "Load Type", "Force")),
            ("Dir", S(r, "Direction", "Gravity")), ("DistType", "RelDist"), ("RelDist", S(r, "Relative Distance", "0.5")), ("Force", S(r, "Force", S(r, "Moment"))))));
        Put("JOINT LOADS - FORCE", T("JOINT LOADS ASSIGNMENTS - FORCE").Select(r => R(("Joint", Name(r)), ("LoadPat", S(r, "Load Pattern")),
            ("F1", S(r, "FX", "0")), ("F2", S(r, "FY", "0")), ("F3", S(r, "FZ", "0")), ("M1", S(r, "MX", "0")), ("M2", S(r, "MY", "0")), ("M3", S(r, "MZ", "0")))));
        return (sap, used);
    }

    private static readonly string[] SafeTables =
    [
        "LOAD CASE DEFINITIONS - HYPERSTATIC", "SPRING PROPERTY DEFINITIONS - AREA SPRINGS", "AREA ASSIGNMENTS - AREA SPRINGS", "SPRING PROPERTY DEFINITIONS - LINE SPRINGS", "FRAME ASSIGNMENTS - LINE SPRINGS",
        "AREA LOAD ASSIGNMENTS - TEMPERATURE", "FRAME LOADS ASSIGNMENTS - TEMPERATURE", "TENDON SECTION PROPERTIES",
        "TENDON ASSIGNMENTS - PROPERTIES", "TENDON LOAD ASSIGNMENTS - JACKING STRESS", "TENDON LOAD ASSIGNMENTS - LOSS OPTIONS", "TENDON OBJECT CONNECTIVITY",
        "CONCRETE SLAB DESIGN OVERWRITES - STRIP BASED", "CONCRETE SLAB DESIGN OVERWRITES - FINITE ELEMENT BASED", "STRIP OBJECT CONNECTIVITY", "NULL LINE OBJECT CONNECTIVITY", "AREA ASSIGNMENTS - SLAB LINE RELEASES",
        "NULL AREA OBJECT CONNECTIVITY", "CONCRETE SLAB DESIGN OVERWRITES - PUNCHING SHEAR - GENERAL", "CONCRETE SLAB DESIGN OVERWRITES - PUNCHING SHEAR - PERIMETER",
        "SLAB REBAR OBJECT GEOMETRY", "SLAB REBAR PROPERTY ASSIGNMENTS", "REINFORCING BAR SIZES", "MASS SOURCE DEFINITION",
    ];

    /// <summary>What SAFE has that SAP2000's tables do not: hyperstatic cases, soil, tendons, design strips, null lines with
    /// their slab line releases, openings, punching overwrites, slab rebar, bar sizes and the mass source.</summary>
    private static void SafeOnly(StructuralModel m, Dictionary<string, List<Dictionary<string, string>>> f, List<string> notes)
    {
        List<Dictionary<string, string>> T(string name) => f.TryGetValue(name, out var rows) ? rows : [];
        // Decks, as ETABS keeps them (SHELLPROP ... PROPTYPE "Deck"), so slabs that use one keep their section.
        foreach (var r in T("DECK PROPERTY DEFINITIONS"))
        {
            var name = S(r, "Name");
            m.ShellSections.RemoveAll(x => x.Name == name);
            string Num(string key) => E2kText.Number(D(r, key));
            m.ShellSections.Add(new ShellSection { Name = name, Lines = [["PROPTYPE", E2kText.Quote("Deck"), "DECKTYPE", E2kText.Quote(S(r, "Deck Type", "Filled")), "CONCMATERIAL", E2kText.Quote(S(r, "Slab Material")),
                "DECKMATERIAL", E2kText.Quote(S(r, "Deck Material")), "DECKSLABDEPTH", Num("Slab Depth"), "DECKRIBDEPTH", Num("Rib Depth"), "DECKRIBWIDTHTOP", Num("Rib Width Top"),
                "DECKRIBWIDTHBOTTOM", Num("Rib Width Bottom"), "DECKRIBSPACING", Num("Rib Spacing"), "DECKSHEARTHICKNESS", Num("Deck Shear Thickness"), "DECKUNITWEIGHT", Num("Deck Unit Weight"),
                "SHEARSTUDDIAM", Num("Shear Stud Diameter"), "SHEARSTUDHEIGHT", Num("Shear Stud Height"), "SHEARSTUDFU", Num("Shear Stud Tensile Strength")]] });
        }
        // Read by SAFE's own rule: its base is any linear static case (the model is not marked as SAFE's before it is read whole).
        var target = m.Target; m.Target = ProgramOptions.Safe;
        foreach (var r in T("LOAD CASE DEFINITIONS - HYPERSTATIC"))
            try { SlabDefs.SetHyperstatic(m, S(r, "Name"), S(r, "Base Case"), D(r, "Relative SF", 1), S(r, "Support Type") is var sup && sup.Contains("Restraint", StringComparison.OrdinalIgnoreCase) ? "Restraints" : "Springs"); }
            catch (ArgumentException ex) { notes.Add($"Hyperstatic case {S(r, "Name")}: {ex.Message}"); }
        m.Target = target;
        // SAFE keeps the combinations' order with the cases they name; one naming a hyperstatic case read now is fine.

        // Soil under the slabs: area springs.
        foreach (var r in T("SPRING PROPERTY DEFINITIONS - AREA SPRINGS"))
            try { PropertyDefs.SetSpring(m, "area", S(r, "Name"), new Dictionary<string, double> { ["U1"] = D(r, "Stiffnes U1", D(r, "Stiffness U1")), ["U2"] = D(r, "Stiffnes U2", D(r, "Stiffness U2")), ["U3"] = D(r, "Stiffnes U3", D(r, "Stiffness U3")) }); }
            catch (ArgumentException ex) { notes.Add($"Area spring {S(r, "Name")}: {ex.Message}"); }
        var floorStory = m.Stories.Count > 1 ? m.Stories.Select((s, i) => (s.Name, i)).OrderByDescending(x => m.AreaAssigns.Count(a => a.Story == x.Name)).First().Name : m.Stories[0].Name;
        var areaAssigns = m.AreaAssigns.GroupBy(a => a.Label).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var r in T("AREA ASSIGNMENTS - AREA SPRINGS"))
            if (areaAssigns.TryGetValue(S(r, "UniqueName", S(r, "Unique Name")), out var a)) PropertyDefs.Put(a.Extra, "SPRINGPROP", Quote(S(r, "Spring Property")));

        // The slabs' design overwrites (finite element based), into the rows the form sets (Ahmed 2026-12-30).
        foreach (var r in T("CONCRETE SLAB DESIGN OVERWRITES - FINITE ELEMENT BASED"))
        {
            if (!areaAssigns.TryGetValue(S(r, "Unique Name", S(r, "UniqueName")), out var a)) continue;
            var row = new Dictionary<string, string>();
            void Keep(string key, string label, string usual) { if (S(r, label) is { Length: > 0 } v && v != usual) row[key] = v; }
            Keep("RebarMat", "Rebar Material", ""); Keep("CoverType", "Cover Specification Type", "From Preferences"); Keep("LLRF", "LLRF", "1"); Keep("DoDesign", "Design?", "Yes"); Keep("IgnorePT", "Ignote PT?", "No");
            if (row.ContainsKey("CoverType")) foreach (var (key, label) in F2kSafeTables.SlabCovers) Keep(key, label, "");
            if (row.Count > 0) AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [ProgramForms.SlabOverwrites] = [row] });
        }

        // Shell uniform load sets and the slabs that have one, as the Engine's forms keep them.
        var sets = T("SHELL UNIFORM LOAD SETS").Select(r => new Dictionary<string, string> { ["Name"] = S(r, "Name"), ["LoadPattern"] = S(r, "Load Pattern"), ["LoadValue"] = S(r, "Load Value", "0") }).Where(r => r["Name"].Length > 0).ToList();
        if (sets.Count > 0)
        {
            (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))["Shell Uniform Load Sets"] = sets;
            foreach (var r in T("AREA LOAD ASSIGNMENTS - UNIFORM LOAD SETS"))
                if (areaAssigns.TryGetValue(S(r, "UniqueName", S(r, "Unique Name")), out var a))
                    AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [AssignTables.AreaLoadSet] = [new() { ["LoadSet"] = S(r, "Load Set") }] });
        }

        // The size of each point load for punching (F2kWriter's X and Y Dimension).
        foreach (var r in T("JOINT LOADS ASSIGNMENTS - FORCE").Where(r => D(r, "X Dimension") > 0 || D(r, "Y Dimension") > 0))
        {
            var (joint, pattern) = (S(r, "UniqueName", S(r, "Unique Name")), S(r, "Load Pattern"));
            if (m.PointLoads.Find(l => l.Object == joint && l.Pattern == pattern) is not { } load) continue;
            if (m.PointOn(joint, load.Story) is not { } at) m.PointAssigns.Add(at = new PointAssign { Point = joint, Story = load.Story });
            at.Tables ??= new(StringComparer.OrdinalIgnoreCase);
            if (!at.Tables.TryGetValue(AssignTables.JointForceSize, out var sizes)) at.Tables[AssignTables.JointForceSize] = sizes = [];
            sizes.Add(new() { ["LoadPattern"] = pattern, ["XDim"] = N(D(r, "X Dimension")), ["YDim"] = N(D(r, "Y Dimension")) });
        }

        // Line springs with the beams and columns on them, and temperatures with their gradient (F2kWriter's own tables).
        var lineAssigns = m.LineAssigns.GroupBy(a => a.Label).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        // A frame left out of the floors' mesh. SAFE lists every frame, and says Include in Mesh of one nobody set too, so only the other word says something.
        foreach (var r in T("FRAME ASSIGNMENTS - FRAME FLOOR MESHING OPTION"))
            if (AssignTables.InFloorMesh(S(r, "Offset Option")) == false && lineAssigns.GetValueOrDefault(S(r, "UniqueName", S(r, "Unique Name"))) is { } leftOut) AssignTables.SetFloorMesh(leftOut, false);
        void Options(string kind, string name, params (string Key, string Value)[] options)
        {
            var row = new Dictionary<string, string> { ["Name"] = name };
            foreach (var (k, v) in options) if (v.Length > 0 && v != "Linear") row[k] = v;
            if (row.Count == 1) return;
            m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            var table = StructureExtras.SpringTable(kind);
            (m.DefinitionTables.TryGetValue(table, out var list) ? list : m.DefinitionTables[table] = []).Add(row);
        }
        foreach (var r in T("SPRING PROPERTY DEFINITIONS - AREA SPRINGS")) Options("area", S(r, "Name"), ("NonlinOpt3", S(r, "Nonlinear Option for U3")));
        foreach (var r in T("SPRING PROPERTY DEFINITIONS - LINE SPRINGS"))
            try
            {
                PropertyDefs.SetSpring(m, "line", S(r, "Name"), new[] { "U1", "U2", "U3", "R1" }.ToDictionary(k => k, k => D(r, "Stiffnes " + k, D(r, "Stiffness " + k))));
                Options("line", S(r, "Name"), ("NonlinOpt2", S(r, "Nonlinear Option for U2")), ("NonlinOpt3", S(r, "Nonlinear Option for U3")));
            }
            catch (ArgumentException ex) { notes.Add($"Line spring {S(r, "Name")}: {ex.Message}"); }
        foreach (var r in T("FRAME ASSIGNMENTS - LINE SPRINGS"))
            if (lineAssigns.TryGetValue(S(r, "UniqueName", S(r, "Unique Name")), out var a)) PropertyDefs.Put(a.Extra, "SPRINGPROP", Quote(S(r, "Spring Property")));
        foreach (var (table, area) in new[] { ("AREA LOAD ASSIGNMENTS - TEMPERATURE", true), ("FRAME LOADS ASSIGNMENTS - TEMPERATURE", false) })
            foreach (var g in T(table).GroupBy(r => (Name: S(r, "UniqueName", S(r, "Unique Name")), Pattern: S(r, "Load Pattern"))))
            {
                var on = area ? areaAssigns.TryGetValue(g.Key.Name, out var aa) ? aa.Story : null : lineAssigns.TryGetValue(g.Key.Name, out var la) ? la.Story : null;
                if (on is null) continue;
                double t = g.Sum(r => D(r, "Temperature Change", D(r, "Temperature"))), grad = g.Sum(r => D(r, "Temperature Gradien 3-3", D(r, "Temperature Gradien 2-2")));
                var v = new Dictionary<string, double> { ["temperature"] = t };
                if (grad != 0) v["gradient"] = grad;
                var tokens = AnalysisDefs.LoadTokens(area ? "shell_temperature" : "frame_temperature", g.Key.Pattern, v, "");
                if (area) m.AreaLoads.Add(new AreaLoad { Object = g.Key.Name, Story = on, Tokens = tokens }); else m.LineLoads.Add(new LineLoad { Object = g.Key.Name, Story = on, Tokens = tokens });
            }

        // Points by name, for strips and tendons.
        var points = T("POINT OBJECT CONNECTIVITY").GroupBy(p => S(p, "UniqueName", S(p, "Unique Name"))).ToDictionary(g => g.Key, g => new[] { D(g.First(), "X"), D(g.First(), "Y") }, StringComparer.OrdinalIgnoreCase);

        // Tendon sections, then the tendons with their profile, jacking and losses.
        // A new model starts with a Tendon1 of its own: the file's list takes its place, or a Tendon1 renamed in the Engine came back beside it.
        if (T("TENDON SECTION PROPERTIES").Count > 0) SlabDefs.ClearTendonSections(m);
        foreach (var r in T("TENDON SECTION PROPERTIES"))
            try { if (S(r, "Material").Trim().Length == 0) SlabDefs.KeepTendonSection(m, S(r, "Name"), D(r, "StrandArea"), S(r, "Notes")); else SlabDefs.SetTendonSection(m, S(r, "Name"), S(r, "Material"), D(r, "StrandArea"), S(r, "Notes")); }
            catch (ArgumentException ex) { notes.Add($"Tendon section {S(r, "Name")}: {ex.Message}"); }
        var props = T("TENDON ASSIGNMENTS - PROPERTIES").GroupBy(r => S(r, "Name")).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var jacks = T("TENDON LOAD ASSIGNMENTS - JACKING STRESS").GroupBy(r => S(r, "Name")).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var losses = T("TENDON LOAD ASSIGNMENTS - LOSS OPTIONS").GroupBy(r => S(r, "Name")).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var g in T("TENDON OBJECT CONNECTIVITY").GroupBy(r => S(r, "Name")))
        {
            var plan = new List<double[]>();
            foreach (var r in g)
            {
                double[]? p = r.ContainsKey("Global X") ? [D(r, "Global X"), D(r, "Global Y")] : S(r, "Point Name") is { Length: > 0 } pn && points.TryGetValue(pn, out var pp) ? pp : null;
                if (p is not null && (plan.Count == 0 || Math.Abs(plan[^1][0] - p[0]) + Math.Abs(plan[^1][1] - p[1]) > 1e-9)) plan.Add(p);
            }
            var spans = g.Where(r => r.ContainsKey("Span Number") && D(r, "L") > 0).Select(r =>
            {
                var l = D(r, "L");
                var type = Array.Find(SlabDefs.SpanTypes, x => x.Equals(S(r, "Span Profile"), StringComparison.OrdinalIgnoreCase)) ?? "Reverse Parabola";
                var has = SlabDefs.SpanColumns(type);
                double Of(char k, double none) => has.Contains(k) || r.ContainsKey(k.ToString()) ? D(r, k.ToString()) / l : none;
                return new SlabDefs.SpanInput(l, -D(r, "ZL"), -D(r, "ZC"), -D(r, "ZR"), Of('A', 0.1), Of('B', 0.1), Of('C', 0.5), type, Of('D', 0.7), r.ContainsKey("ZD") ? -D(r, "ZD") : null);
            }).ToList();
            try
            {
                var p = props.GetValueOrDefault(g.Key);
                var jack = jacks.TryGetValue(g.Key, out var j)
                    ? new SlabDefs.TendonJack(S(j, "Transfer Load Pattern"), S(j, "Final Load Pattern"), D(j, "Jacking Stress"), SlabDefs.JackEnds.FirstOrDefault(e => e.F2k == S(j, "Jacking Location")).Key ?? "J")
                    : null;
                var loss = losses.TryGetValue(g.Key, out var lo)
                    ? S(lo, "Loss Method") == "Percent"
                        ? new SlabDefs.TendonLoss("Percent", D(lo, "Stressing Loss"), D(lo, "Long Term Loss"))
                        : new SlabDefs.TendonLoss("Fixed", D(lo, "Stressing Loss Fixed"), D(lo, "Long Term Loss Fixed"))
                    : null;
                SlabDefs.SetTendon(m, g.Key, floorStory, plan, spans, p is null ? "" : S(p, "Tendon Property"), p is null ? 1 : (int)D(p, "Number Strands", 1),
                    p is not null && S(p, "Bonding Options") == "Bonded", jack, loss, S(g.First(), "Layer") is "A" or "B" ? S(g.First(), "Layer") : null);
            }
            catch (ArgumentException ex) { notes.Add($"Tendon {g.Key}: {ex.Message}"); }
        }

        // Design strips and their overwrites.
        var overwrites = T("CONCRETE SLAB DESIGN OVERWRITES - STRIP BASED").GroupBy(r => S(r, "Strip Name")).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var g in T("STRIP OBJECT CONNECTIVITY").GroupBy(r => S(r, "Name")))
        {
            var first = g.First();
            var names = new List<string> { S(first, "Strip Start Point") };
            names.AddRange(g.Select(r => S(r, "Segment End Point")));
            var plan = names.Where(points.ContainsKey).Select(n => points[n]).ToList();
            var ow = overwrites.GetValueOrDefault(g.Key);
            try
            {
                SlabDefs.SetStrip(m, g.Key, floorStory, S(first, "Layer", "A") is "B" ? "B" : "A", plan, D(first, "Start Width Left"), D(first, "Start Width Right"),
                    ow is null ? "Column" : S(ow, "Strip Design Type", "Column Strip"), ow is null || S(ow, "Design?", "Yes") == "Yes", ow is not null && S(ow, "Ignote PT?", S(ow, "Ignore PT?")) == "Yes",
                    ow is null ? "" : S(ow, "Rebar Material"), ow is null ? 1 : D(ow, "LLRF", 1),
                    S(g.Last(), "End Width Left").Length > 0 ? D(g.Last(), "End Width Left") : null, S(g.Last(), "End Width Right").Length > 0 ? D(g.Last(), "End Width Right") : null,
                    ow is not null && S(ow, "Cover Specification Type") == "User Specified" ? (D(ow, "Top Cover"), D(ow, "Bottom Cover")) : null);
            }
            catch (ArgumentException ex) { notes.Add($"Design strip {g.Key}: {ex.Message}"); }
        }
        SlabObjects(m, T, points, floorStory, notes);

        // The grid system's name and bubble size (SAP2000's tables, which the file is read through, have no name for it).
        if (T("GRID DEFINITIONS - GENERAL").FirstOrDefault() is { } grid)
        {
            if (S(grid, "Name") is { Length: > 0 } gridName) m.GridSystem = gridName;
            if (grid.ContainsKey("Bubble Size") && D(grid, "Bubble Size") > 0) StoryGridOptions.Set(m.GridSystemExtra, "BUBBLESIZE", E2kText.Number(D(grid, "Bubble Size")), quoted: false);
            Place(grid, m.GridSystemExtra);
            foreach (var more in T("GRID DEFINITIONS - GENERAL").Skip(1).Where(r => S(r, "Name").Length > 0 && OtherSystem(T, r)))
            {
                var system = new GridSystemDef { Name = S(more, "Name"), Extra = ["TYPE", E2kText.Quote(S(more, "Type", "Cartesian").ToUpperInvariant())] };
                Place(more, system.Extra);
                if (D(more, "Bubble Size") > 0) StoryGridOptions.Set(system.Extra, "BUBBLESIZE", E2kText.Number(D(more, "Bubble Size")), quoted: false);
                m.MoreGridSystems.Add(system);
            }
            foreach (var g in T("GRID DEFINITIONS - GRID LINES").Where(g => OtherSystem(T, g)))
            {
                var line = new GridLine { Label = S(g, "ID"), Direction = S(g, "Grid Line Type", "X")[..1].ToUpperInvariant(), Coordinate = D(g, "Ordinate"), System = S(g, "Name") };
                StoryGridOptions.SetGrid(line, S(g, "Visible", "Yes") != "No", S(g, "Bubble Location", line.Direction == "Y" ? "Start" : "End"));
                m.Grids.Add(line);
            }

            void Place(Dictionary<string, string> r, List<string> extra)
            {
                if (D(r, "Ux") == 0 && D(r, "Uy") == 0 && D(r, "Rz") == 0) return;
                foreach (var (k, f) in new[] { ("UX", "Ux"), ("UY", "Uy"), ("RZ", "Rz") }) StoryGridOptions.Set(extra, k, E2kText.Number(D(r, f)), quoted: false);
            }
        }

        // Wall sections and one-way slabs: SAP2000's area sections, which the file is read through, have no wall kind and
        // no one-way load, so SAFE's own rows give them back (Ahmed 2026-12-04: nothing lost going in or out).
        foreach (var r in T("WALL PROPERTY DEFINITIONS - SPECIFIED"))
            if (m.ShellSections.Find(x => x.Name == S(r, "Name")) is { IsWall: false } wall)
                try { PropertyDefs.SetShellType(m, wall.Name, wall.Name, true, "Slab", wall.Get("MODELINGTYPE") ?? "ShellThin", wall.Thickness ?? D(r, "Wall Thickness"), wall.Material, false); }
                catch (ArgumentException ex) { notes.Add($"Wall section {wall.Name}: {ex.Message}"); }
        foreach (var r in T("WALL PROPERTY DEFINITIONS - SPECIFIED").Where(r => S(r, "Include Auto Rigid Zone?").Equals("Yes", StringComparison.OrdinalIgnoreCase)))
            if (m.ShellSections.Find(x => x.Name == S(r, "Name")) is { IsWall: true, Lines.Count: > 0 } zoned && zoned.Get("AUTORIGIDZONEAREA") is null) zoned.Lines[0].AddRange(["AUTORIGIDZONEAREA", E2kText.Quote("Yes")]);
        foreach (var r in T("SLAB PROPERTY DEFINITIONS").Where(r => S(r, "One Way Load Distribution?").Equals("Yes", StringComparison.OrdinalIgnoreCase)))
            if (m.ShellSections.Find(x => x.Name == S(r, "Name")) is { IsWall: false } slab && slab.Lines.Count > 0 && slab.Get("ONEWAYLOADDIST") is null)
            {
                var line = slab.Lines[0];
                var at = line.FindIndex(t => t.Equals("MODELINGTYPE", StringComparison.OrdinalIgnoreCase));
                line.InsertRange(at >= 0 && at + 2 <= line.Count ? at + 2 : line.Count, ["ONEWAYLOADDIST", E2kText.Quote("Yes")]);
            }
    }

    /// <summary>True for a grid system, or a grid line of one, after the file's first: read as systems of their own (2026-12-30).</summary>
    private static bool OtherSystem(Func<string, List<Dictionary<string, string>>> T, Dictionary<string, string> row) =>
        T("GRID DEFINITIONS - GENERAL").FirstOrDefault() is { } first && S(first, "Name") is { Length: > 0 } name && S(row, "Name") is { Length: > 0 } own && own != name;

    /// <summary>
    /// SAFE's own slab objects and definitions, read into the model as the Engine's tools make them, so the Engine shows
    /// them and an edit to one reaches SAFE. Before, they were only kept as SAFE wrote them: the Engine had none, and a
    /// null line, release, opening, punching overwrite, slab rebar, bar size or mass source made in the Engine came back
    /// missing (Ahmed 2026-12-04: "make sure that we don't have any modelling gap in the three programs").
    /// </summary>
    private static void SlabObjects(StructuralModel m, Func<string, List<Dictionary<string, string>>> T, Dictionary<string, double[]> points, string floorStory, List<string> notes)
    {
        double[]? At(string name) => points.TryGetValue(name, out var p) ? p : null;
        static bool Yes(Dictionary<string, string> r, string key) => S(r, key).Equals("Yes", StringComparison.OrdinalIgnoreCase);

        // Bar sizes: SAFE's list replaces the Modeler's own.
        var bars = T("REINFORCING BAR SIZES");
        if (bars.Count > 0)
        {
            m.Passthrough.Find(x => x.Heading == "REBAR DEFINITIONS")?.Lines.Clear();
            foreach (var r in bars.Where(r => S(r, "Name").Length > 0))
                try { DefineTables.SetRebarSize(m, S(r, "Name"), D(r, "Area"), D(r, "Diameter")); }
                catch (ArgumentException ex) { notes.Add($"Bar size {S(r, "Name")}: {ex.Message}"); }
        }

        // The mass source: SAFE's default one (or its first), with the load patterns it takes.
        var mass = T("MASS SOURCE DEFINITION");
        if (mass.Count > 0)
        {
            var name = S(mass.FirstOrDefault(r => Yes(r, "Is Default")) ?? mass[0], "Name");
            var mine = mass.Where(r => S(r, "Name") == name || S(r, "Name").Length == 0).ToList();
            var first = mine[0];
            var loads = mine.Where(r => S(r, "Load Pattern").Length > 0).Select(r => (S(r, "Load Pattern"), D(r, "Multiplier", 1))).ToList();
            var move = Yes(first, "Move Mass Centroid?");
            new Lateral.MassSource(name.Length > 0 ? name : "MsSrc1", S(first, "Source Self Mass?", "Yes") != "No", S(first, "Source Added Mass?", "Yes") != "No",
                S(first, "Source Load Patterns?", "No") == "Yes" ? loads : [], S(first, "Include Lateral Mass?", "Yes") != "No", Yes(first, "Include Vertical Mass?"),
                S(first, "Lump Mass?", "Yes") != "No", move, move ? D(first, "Move Ratio X") : 0, move ? D(first, "Move Ratio Y") : 0).WriteTo(m);
        }

        // Null lines, and the slab line releases on them.
        foreach (var r in T("NULL LINE OBJECT CONNECTIVITY"))
        {
            var name = S(r, "Unique Name", S(r, "UniqueName"));
            if (At(S(r, "UniquePtI")) is not { } i || At(S(r, "UniquePtJ")) is not { } j) { notes.Add($"Null line {name}: its points are not in the file."); continue; }
            try { SlabDefs.SetNullLine(m, name, floorStory, i, j); }
            catch (ArgumentException ex) { notes.Add($"Null line {name}: {ex.Message}"); }
        }
        foreach (var r in T("AREA ASSIGNMENTS - SLAB LINE RELEASES"))
        {
            var name = S(r, "UniqueName", S(r, "Unique Name"));
            try { SlabDefs.SetLineRelease(m, new SlabDefs.LineRelease(name, floorStory, Yes(r, "Shear Left"), Yes(r, "Moment Left"), Yes(r, "Shear Right"), Yes(r, "Moment Right"))); }
            catch (ArgumentException ex) { notes.Add($"Slab line release on {name}: {ex.Message}"); }
        }

        // Openings (null areas).
        foreach (var r in T("NULL AREA OBJECT CONNECTIVITY"))
        {
            var name = S(r, "Unique Name", S(r, "UniqueName"));
            var plan = Enumerable.Range(1, 64).Select(k => S(r, "UniquePt" + k.ToString(CultureInfo.InvariantCulture))).TakeWhile(c => c.Length > 0).Select(At).ToList();
            if (plan.Any(p => p is null)) { notes.Add($"Opening {name}: its points are not in the file."); continue; }
            try { SlabDefs.SetOpening(m, name, floorStory, plan!); }
            catch (ArgumentException ex) { notes.Add($"Opening {name}: {ex.Message}"); }
        }

        // Punching shear overwrites, at the model's point where SAFE's point is. SAFE (as ETABS 23.2's table keys) keeps
        // the yield stress under "Reinforcement Diameter" and the diameter under "Reinforcement Fy" (F2kWriter writes them so).
        var corners = T("CONCRETE SLAB DESIGN OVERWRITES - PUNCHING SHEAR - PERIMETER").GroupBy(r => S(r, "Unique Name", S(r, "UniqueName")))
            .ToDictionary(g => g.Key, g => g.OrderBy(r => D(r, "Point Number")).Select(r => new[] { D(r, "X Coord"), D(r, "Y Coord"), D(r, "Radius") }).ToList(), StringComparer.Ordinal);
        foreach (var r in T("CONCRETE SLAB DESIGN OVERWRITES - PUNCHING SHEAR - GENERAL"))
        {
            var name = S(r, "Unique Name", S(r, "UniqueName"));
            if (At(name) is not { } xy) { notes.Add($"Punching overwrite at {name}: the point is not in the file."); continue; }
            var point = m.Points.FirstOrDefault(p => Math.Abs(p.X - xy[0]) < 1e-6 && Math.Abs(p.Y - xy[1]) < 1e-6)?.Name ?? m.PointAt(xy[0], xy[1]).Name;
            var user = S(r, "Perimeter Type").Equals("User Perimeter", StringComparison.OrdinalIgnoreCase);
            try
            {
                SlabDefs.SetPunching(m, new SlabDefs.Punching(point, floorStory, S(r, "Check Punching Shear?", "Program Determined"), S(r, "Location Type", "Auto"),
                    user ? corners.GetValueOrDefault(name) : null, S(r, "Reinforcement Type", "None"), S(r, "Reinforcement Pattern", "Radial"),
                    D(r, "Reinforcement Diameter"), D(r, "Reinforcement Fy"), D(r, "Reinforcement Spacing")));
            }
            catch (ArgumentException ex) { notes.Add($"Punching overwrite at {name}: {ex.Message}"); }
        }

        // Slab rebar: its band, and its bars.
        var props = T("SLAB REBAR PROPERTY ASSIGNMENTS").GroupBy(r => S(r, "Name")).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var r in T("SLAB REBAR OBJECT GEOMETRY"))
        {
            var name = S(r, "Name");
            var p = props.GetValueOrDefault(name) ?? [];
            var total = S(p, "Bar Number Type").Equals("Total Bars", StringComparison.OrdinalIgnoreCase);
            try
            {
                SlabDefs.SetSlabRebar(m, new SlabDefs.SlabRebar(name, floorStory, [D(r, "X1"), D(r, "Y1")], [D(r, "X2"), D(r, "Y2")], D(r, "Width Left"), D(r, "Width Right"),
                    D(r, "Vertical Offset"), S(r, "Layer", "A"), S(p, "Rebar Size"), S(p, "Material"), total ? (int)D(p, "Total Bars") : 0, total ? 0 : D(p, "Max Spacing")));
            }
            catch (ArgumentException ex) { notes.Add($"Slab rebar {name}: {ex.Message}"); }
        }
    }
}
