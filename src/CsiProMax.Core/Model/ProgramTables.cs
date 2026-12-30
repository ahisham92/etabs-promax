using System.Globalization;

namespace CsiProMax.Model;

/// <summary>
/// The program's own database tables behind a definition's forms (Define > Material Properties and its Design, Nonlinear,
/// Damping and Time Dependent forms): ETABS 23's table and field names, read from its "Table and Field Keys" (2026-11-26),
/// so what the Modeler's forms hold goes into ETABS, SAP2000 and SAFE under the names each program has. A definition
/// keeps its rows in <see cref="Definition.Tables"/>, by the table's name after "Material Properties - ".
/// </summary>
public static class ProgramTables
{
    public const string MaterialGroup = "Material Properties - ";

    /// <summary>ETABS 23's material tables and their fields (the Material field left out): every material form's data.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> MaterialTables = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        // IgnoreTens: Nonlinear Material Data's "Ignore Tension Acceptance Criteria" (concrete); no ETABS 23.2 table field, kept in the .cpm.
        ["Acceptance Criteria"] = ["IOTens", "LSTens", "CPTens", "IOComp", "LSComp", "CPComp", "IgnoreTens"],
        ["Aluminum Data"] = ["AlumType", "Alloy", "Fcy", "Fty", "Ftu", "Fsu", "SSHysType"],
        ["Basic Mechanical Properties"] = ["DensityType", "UnitWeight", "UnitMass", "E1", "E2", "E3", "G12", "G13", "G23", "U12", "U13", "U23", "U14", "U24", "U34", "U15", "U25", "U35", "U45", "U16", "U26", "U36", "U46", "U56", "A1", "A2", "A3", "A12", "A13", "A23"], // the couplings: SAP2000 26.3 CPM-ANI (P4 2026-12-14),
        ["Coldformed Data"] = ["Fy", "Fu", "SSHysType"],
        ["Concrete Data"] = ["Fc", "eFc", "LtWtConc", "LtWtFact", "IsUserFr", "UserFr", "SSCurveOpt", "SSHysType", "SFc", "SCap", "FinalSlope", "FAngle", "DAngle", "TimeType", "TimeE", "EFact", "TimeCreep", "CreepFact", "TimeShrink", "ShrinkFact", "CreepType", "CreepTerms", "CoupModType"], // CoupModType: SAP2000 26.3 P4 CPM-COUP (2026-12-14)
        ["Damping Parameters"] = ["ModalRatio", "VisMass", "VisStiff"],
        ["General"] = ["Type", "SymType", "Grade", "Color", "GUID", "Notes"],
        ["Hysteresis Parameters - BRB Hardening"] = ["IsSymmetric", "TensHardFac", "TensMaxPDef", "TensAccPDef", "TensProAcc", "CompHardFac", "CompMaxPDef", "CompAccPDef", "CompProAcc"],
        ["Hysteresis Parameters - Concrete"] = ["EnrgyDegFac"],
        ["Hysteresis Parameters - Degrading"] = ["IsSymmetric", "Tensf0", "Tensf1", "Tensf2", "Tensx1", "Tensx2", "TensADWtFac", "Compf0", "Compf1", "Compf2", "Compx1", "Compx2", "CompADWtFac", "StiffWtFac", "LrgSmlWtFac"],
        ["Hysteresis Parameters - Pivot"] = ["Alpha1", "Alpha2", "Beta1", "Beta2", "Eta"],
        ["Masonry Data"] = ["Fm", "SSCurveOpt", "SSHysType", "SFm", "SCap", "FinalSlope", "FAngle", "DAngle"],
        ["Other Data"] = ["SSHysType", "FAngle", "DAngle"],
        ["Rebar Data"] = ["Fy", "Fu", "Fye", "Fue", "SSCurveOpt", "SSHysType", "SHard", "SCap", "FinalSlope"],
        // SAP2000 26.3's soil material (its Table and Field Keys, 2026-12-30): SAP2000 only, as SapOnlyTables says.
        ["Soil Data"] = ["SSHysType", "SoilType", "Cohesion", "FAngle", "DAngle", "PWaveDamp", "SWaveDamp", "StrainOpt", "CoupModType"],
        ["Soil User Strain Dependent Shear Data"] = ["Point", "Strain", "ModRedFact", "SWaveDamp"],
        ["Steel Data"] = ["Fy", "Fu", "Fye", "Fue", "SSCurveOpt", "SSHysType", "SHard", "SMax", "SRup", "FinalSlope", "CoupModType"], // CoupModType: P4 CPM-TD
        ["Tendon Data"] = ["Fy", "Fu", "SSCurveOpt", "SSHysType", "FinalSlope", "TimeType", "TimeRelax", "RelaxFact", "RelaxType", "RelaxTerms", "CoupModType"], // the relaxation: SAP2000's
        ["Time Dependence - ACI 209R-92"] = ["RelHumid", "ShrinkStart", "A", "Beta", "CuringType", "Slump", "FineAgg", "AirContent", "CementCont"],
        ["Time Dependence - AS 3600-2009"] = ["CompFactA", "CompFactB", "CreepCoeff", "Environment", "DryShrink"],
        ["Time Dependence - AS 3600-2018"] = ["CompFactA", "CompFactB", "CreepCoeff", "Environment", "DryShrink"],
        ["Time Dependence - CEB-FIP 2010"] = ["RelHumid", "ShrinkStart", "CementType", "LtwtGrade", "LtwtDensity"],
        ["Time Dependence - CEB-FIP 90"] = ["CementCoeff", "RelHumid", "NotionSize", "BetaSC", "ShrinkStart", "RelaxClass"],
        ["Time Dependence - Eurocode 2-2004"] = ["RelHumid", "ShrinkStart", "CementType", "LtwtGrade", "LtwtDensity"],
        ["Time Dependence - Eurocode 2-2023"] = ["RelHumid", "ShrinkStart", "CementType", "LtwtGrade", "LtwtDensity"], // SAP2000's
        ["Time Dependence - JTG D62-2004"] = ["RelHumid", "ShrinkStart", "CementCoeff"], // SAP2000's
        ["Time Dependence - GL2000"] = ["RelHumid", "ShrinkStart", "CementType", "StrDevParam", "Correction"],
        ["Time Dependence - NZS 3101-2006"] = ["DeltaF", "CementType", "RelHumid", "CreepCoeff", "AggTypeFact", "DryShrink"],
        ["Time Dependence - User Creep"] = ["A", "B", "Ho", "AgeAtLoad", "Days", "CreepCoeff"],
        ["Time Dependence - User Shrinkage"] = ["A", "B", "Ho", "Age", "ShrinkStrn"],
        ["Time Dependence - User Stiffness"] = ["Age", "Multiplier"],
        ["User Stress-Strain Curves"] = ["Point", "Strain", "Stress", "PointID"],
    };

    /// <summary>Fields only SAP2000's table has (its Expected Concrete Compressive Strength): ETABS and SAFE are not given them.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> SapOnlyFields = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase) { ["Concrete Data"] = ["eFc", "CoupModType"], ["Steel Data"] = ["CoupModType"],
        ["Tendon Data"] = ["TimeType", "TimeRelax", "RelaxFact", "RelaxType", "RelaxTerms", "CoupModType"], ["Time Dependence - CEB-FIP 90"] = ["NotionSize", "RelaxClass"] };

    /// <summary>Material tables only SAP2000 has (its field list, 2026-12-30): two time dependence codes and the soil material's.</summary>
    public static readonly string[] SapOnlyTables = ["Time Dependence - JTG D62-2004", "Time Dependence - Eurocode 2-2023", "Soil Data", "Soil User Strain Dependent Shear Data"];

    public static bool IsSapOnly(string table) => SapOnlyTables.Contains(table.StartsWith(MaterialGroup, StringComparison.OrdinalIgnoreCase) ? table[MaterialGroup.Length..] : table, StringComparer.OrdinalIgnoreCase);

    /// <summary>The material tables a program has, each with the fields it has there.</summary>
    public static Dictionary<string, string[]> MaterialTablesOf(string target) => MaterialTables.Where(t => target == ProgramOptions.Sap2000 || !IsSapOnly(t.Key))
        .ToDictionary(t => t.Key, t => target == ProgramOptions.Sap2000 || !SapOnlyFields.TryGetValue(t.Key, out var own) ? t.Value : t.Value.Except(own).ToArray(), StringComparer.OrdinalIgnoreCase);

    /// <summary>A material table row without the fields only SAP2000 has.</summary>
    public static Dictionary<string, string> WithoutSapOnly(string table, IReadOnlyDictionary<string, string> row)
    {
        var name = table.StartsWith(MaterialGroup, StringComparison.OrdinalIgnoreCase) ? table[MaterialGroup.Length..] : table;
        return row.Where(kv => !(SapOnlyFields.TryGetValue(name, out var s) && s.Contains(kv.Key, StringComparer.OrdinalIgnoreCase))).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
    }

    /// <summary>The tables a material may hold many rows in (a curve, a time series); the others hold one.</summary>
    public static readonly string[] ManyRows = ["User Stress-Strain Curves", "Soil User Strain Dependent Shear Data", "Time Dependence - User Creep", "Time Dependence - User Shrinkage", "Time Dependence - User Stiffness"];

    /// <summary>
    /// SAP2000's Material Properties are Temperature Dependent: one row per temperature, in SAP2000's own field names, with
    /// Temp and the values its tables 02 and 03 hold at that temperature. The first row stands for the material's own values,
    /// so only its Temp counts. No row means the material is not temperature dependent. Only SAP2000 has it (saves
    /// DB-TD-ST, -CO, -RB and -TN, SAP2000 26.3, 2026-12-23).
    /// </summary>
    public const string SapTemperatures = "Material Temperatures";

    /// <summary>SAP2000 26's name for an ETABS 23 material table (its numbered tables, one temperature), or null when it has none.</summary>
    public static string? SapMaterialTable(string table) => table.ToUpperInvariant() switch
    {
        "GENERAL" => "MATERIAL PROPERTIES 01 - GENERAL",
        "BASIC MECHANICAL PROPERTIES" => "MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES",
        "STEEL DATA" => "MATERIAL PROPERTIES 03A - STEEL DATA",
        "CONCRETE DATA" => "MATERIAL PROPERTIES 03B - CONCRETE DATA",
        "ALUMINUM DATA" => "MATERIAL PROPERTIES 03C - ALUMINUM DATA",
        "COLDFORMED DATA" => "MATERIAL PROPERTIES 03D - COLD FORMED DATA",
        "REBAR DATA" => "MATERIAL PROPERTIES 03E - REBAR DATA",
        "TENDON DATA" => "MATERIAL PROPERTIES 03F - TENDON DATA",
        "OTHER DATA" => "MATERIAL PROPERTIES 03G - OTHER DATA",
        "SOIL DATA" => "MATERIAL PROPERTIES 03H - SOIL DATA",
        "SOIL USER STRAIN DEPENDENT SHEAR DATA" => "MATERIAL PROPERTIES 03I - SOIL USER STRAIN DEPENDENT SHEAR DATA",
        "USER STRESS-STRAIN CURVES" => "MATERIAL PROPERTIES 04 - USER STRESS-STRAIN CURVES",
        "TIME DEPENDENCE - CEB-FIP 90" => "MATERIAL PROPERTIES 05A - TIME DEPENDENCE - CEB-FIP 90",
        "TIME DEPENDENCE - CEB-FIP 2010" => "MATERIAL PROPERTIES 05B - TIME DEPENDENCE - CEB-FIP 2010",
        "TIME DEPENDENCE - ACI 209R-92" => "MATERIAL PROPERTIES 05C - TIME DEPENDENCE - ACI 209R-92",
        "TIME DEPENDENCE - USER STIFFNESS" => "MATERIAL PROPERTIES 05D - TIME DEPENDENCE - USER STIFFNESS",
        "TIME DEPENDENCE - USER CREEP" => "MATERIAL PROPERTIES 05E - TIME DEPENDENCE - USER CREEP",
        "TIME DEPENDENCE - USER SHRINKAGE" => "MATERIAL PROPERTIES 05F - TIME DEPENDENCE - USER SHRINKAGE",
        "TIME DEPENDENCE - JTG D62-2004" => "MATERIAL PROPERTIES 05G - TIME DEPENDENCE - JTG D62-2004",
        "TIME DEPENDENCE - EUROCODE 2-2023" => "MATERIAL PROPERTIES 05H - TIME DEPENDENCE - EUROCODE 2-2023",
        "TIME DEPENDENCE - EUROCODE 2-2004" => "MATERIAL PROPERTIES 05H - TIME DEPENDENCE - EUROCODE 2-2004",
        "TIME DEPENDENCE - AS 3600-2009" => "MATERIAL PROPERTIES 05I - TIME DEPENDENCE - AS 3600-2009",
        "TIME DEPENDENCE - AS 3600-2018" => "MATERIAL PROPERTIES 05I - TIME DEPENDENCE - AS 3600-2018",
        "TIME DEPENDENCE - GL2000" => "MATERIAL PROPERTIES 05J - TIME DEPENDENCE - GL2000",
        "TIME DEPENDENCE - NZS 3101-2006" => "MATERIAL PROPERTIES 05K - TIME DEPENDENCE - NZS 3101-2006",
        "DAMPING PARAMETERS" => "MATERIAL PROPERTIES 06 - DAMPING PARAMETERS",
        "HYSTERESIS PARAMETERS - PIVOT" => "MATERIAL PROPERTIES 08A - HYSTERESIS PARAMETERS - PIVOT",
        "HYSTERESIS PARAMETERS - CONCRETE" => "MATERIAL PROPERTIES 08B - HYSTERESIS PARAMETERS - CONCRETE",
        "HYSTERESIS PARAMETERS - BRB HARDENING" => "MATERIAL PROPERTIES 08C - HYSTERESIS PARAMETERS - BRB HARDENING",
        "HYSTERESIS PARAMETERS - DEGRADING" => "MATERIAL PROPERTIES 08D - HYSTERESIS PARAMETERS - DEGRADING",
        "ACCEPTANCE CRITERIA" => "MATERIAL PROPERTIES 09 - ACCEPTANCE CRITERIA",
        _ => null,
    };

    /// <summary>
    /// A material table value as SAP2000 26.3 takes it: the compression acceptance strains (IOComp, LSComp, CPComp) are
    /// negative there. 0.4.67-test1 field test: its import log said "IOComp can not be positive; default value used" for
    /// each of them, so the Modeler's values were lost. The Modeler keeps them positive, as its .e2k does; the
    /// .s2k gives them negative and reads them back positive.
    /// </summary>
    public static string SapValue(string table, string field, string value, bool toSap)
    {
        if (!table.Equals("Acceptance Criteria", StringComparison.OrdinalIgnoreCase) || field is not ("IOComp" or "LSComp" or "CPComp")) return value;
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v == 0) return value;
        return N(toSap ? -Math.Abs(v) : Math.Abs(v));
    }

    /// <summary>SAP2000 26's name for an ETABS 23 field where they differ (its expected strengths).</summary>
    public static string SapField(string field) => field switch { "Fye" => "EffFy", "Fue" => "EffFu", _ => field };

    /// <summary>
    /// Checks and sets the rows a material holds for its forms: each table must be one of ETABS 23's material tables
    /// and each field one of that table's; a table given with no rows is taken off. Values are kept as text, as the
    /// programs' tables hold them (numbers in the model's units, invariant culture).
    /// </summary>
    public static void SetMaterialTables(Material m, IReadOnlyDictionary<string, List<Dictionary<string, string>>> tables)
    {
        foreach (var (table, rows) in tables)
        {
            if (table.Equals(SapTemperatures, StringComparison.OrdinalIgnoreCase)) { SetTemperatures(m, rows); continue; }
            if (!MaterialTables.TryGetValue(table, out var fields))
                throw new ArgumentException($"There is no material table '{table}'. The tables: {string.Join(", ", MaterialTables.Keys)}.");
            var name = MaterialTables.Keys.First(k => k.Equals(table, StringComparison.OrdinalIgnoreCase));
            if (rows.Count > 1 && !ManyRows.Contains(name)) throw new ArgumentException($"'{name}' holds one row for a material, not {rows.Count}.");
            foreach (var row in rows)
                foreach (var f in row.Keys)
                    if (!fields.Contains(f, StringComparer.OrdinalIgnoreCase))
                        throw new ArgumentException($"'{name}' has no field '{f}'. Its fields: {string.Join(", ", fields)}.");
            m.Tables ??= new(StringComparer.OrdinalIgnoreCase);
            var clean = rows.Select(r => r.Where(kv => kv.Value is not null).ToDictionary(kv => fields.First(x => x.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)), kv => kv.Value.Trim(), StringComparer.Ordinal))
                .Where(r => r.Values.Any(v => v.Length > 0)).ToList();
            if (clean.Count == 0) m.Tables.Remove(name);
            else m.Tables[name] = clean;
        }
        if (m.Tables is { Count: 0 }) m.Tables = null;
    }

    private static void SetTemperatures(Material m, List<Dictionary<string, string>> rows)
    {
        var at = new List<(double Temp, Dictionary<string, string> Row)>();
        foreach (var r in rows)
        {
            if (!double.TryParse(r.GetValueOrDefault("Temp"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t))
                throw new ArgumentException($"Material {m.Name}: each row of '{SapTemperatures}' needs its Temp, a number.");
            if (at.Exists(x => x.Temp == t)) throw new ArgumentException($"Material {m.Name} has properties at {r["Temp"]} degrees twice.");
            at.Add((t, r.Where(kv => kv.Value is { Length: > 0 } && kv.Key != "Material").ToDictionary(kv => kv.Key, kv => kv.Value.Trim(), StringComparer.Ordinal)));
        }
        m.Tables ??= new(StringComparer.OrdinalIgnoreCase);
        if (at.Count == 0) m.Tables.Remove(SapTemperatures);
        else m.Tables[SapTemperatures] = [.. at.OrderBy(x => x.Temp).Select(x => x.Row)];
    }

    /// <summary>The first row of a material's table, or an empty one.</summary>
    public static IReadOnlyDictionary<string, string> Row(Definition d, string table) =>
        d.Tables is not null && d.Tables.TryGetValue(table, out var rows) && rows.Count > 0 ? rows[0] : new Dictionary<string, string>();

    /// <summary>Every material's rows, by ETABS 23's full table name, each row with its Material field first.</summary>
    public static Dictionary<string, List<Dictionary<string, string>>> MaterialRows(StructuralModel model)
    {
        var all = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var mat in model.Materials)
            foreach (var (table, rows) in (mat.Tables ?? []).Where(t => !t.Key.Equals(SapTemperatures, StringComparison.OrdinalIgnoreCase)))
                foreach (var row in rows)
                {
                    var full = new Dictionary<string, string>(StringComparer.Ordinal) { ["Material"] = mat.Name };
                    foreach (var (k, v) in row) full[k] = v;
                    KeepOwn(mat, table, full);
                    (all.TryGetValue(MaterialGroup + table, out var list) ? list : all[MaterialGroup + table] = []).Add(full);
                }
        return all;
    }

    /// <summary>
    /// A material's data as the programs' tables hold it, by table name after "Material Properties - ": what its .e2k
    /// keywords say (the nonlinear curve, strains and acceptance criteria), with its own table rows over them.
    /// </summary>
    public static Dictionary<string, List<Dictionary<string, string>>> MaterialData(Material mat)
    {
        var o = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        void From(string table, params (string Field, string Key)[] map)
        {
            var row = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (field, key) in map) if (mat.Get(key) is { } v) row[field] = v;
            if (row.Count > 0) o[table] = [row];
        }
        switch (mat.Type)
        {
            case "Steel": From("Steel Data", ("SSCurveOpt", "SSTYPE"), ("SSHysType", "HYSTYPE"), ("SHard", "STRAINATHARDENING"), ("SMax", "STRAINATMAXSTRESS"), ("SRup", "STRAINATRUPTURE"), ("FinalSlope", "FINALSLOPE")); break;
            case "Concrete":
                From("Concrete Data", ("SSCurveOpt", "SSTYPE"), ("SSHysType", "HYSTYPE"), ("SFc", "STRAINATFC"), ("SCap", "STRAINATULTIMATE"), ("FinalSlope", "FINALSLOPE"));
                From("Hysteresis Parameters - Concrete", ("EnrgyDegFac", "ENERGYDEGFACT"));
                break;
            case "Rebar": From("Rebar Data", ("SSCurveOpt", "SSTYPE"), ("SSHysType", "HYSTYPE"), ("SHard", "STRAINATHARDENING"), ("SCap", "STRAINATULTIMATE"), ("FinalSlope", "FINALSLOPE")); break;
            case "Tendon": From("Tendon Data", ("SSCurveOpt", "SSTYPE"), ("SSHysType", "HYSTYPE"), ("FinalSlope", "FINALSLOPE")); break;
        }
        // The .e2k writes a tendon curve "270ksi"; the tables "270 ksi" (SAFE's own .f2k).
        foreach (var r in o.Values.SelectMany(x => x))
            if (r.TryGetValue("SSCurveOpt", out var c) && c is "250ksi" or "270ksi") r["SSCurveOpt"] = c[..3] + " ksi";
        From("Acceptance Criteria", ("IOTens", "IOTENSION"), ("LSTens", "LSTENSION"), ("CPTens", "CPTENSION"), ("IOComp", "IOCOMPRESSION"), ("LSComp", "LSCOMPRESSION"), ("CPComp", "CPCOMPRESSION"));
        foreach (var (table, rows) in mat.Tables ?? [])
        {
            if (table.Equals(SapTemperatures, StringComparison.OrdinalIgnoreCase)) continue;
            if (ManyRows.Contains(table, StringComparer.OrdinalIgnoreCase) || !o.TryGetValue(table, out var have)) { o[table] = rows.Select(r => new Dictionary<string, string>(r, StringComparer.Ordinal)).ToList(); continue; }
            foreach (var (k, v) in rows[0]) have[0][k] = v;
        }
        // The fields the material's own keywords hold are the material's, not the rows kept from the file it came from:
        // an Fc changed in the Engine went into SAP2000's "03b - Concrete Data" with the file's old value, because the
        // kept row was written over it (live-link thread on Ahmed's SAP2000 model, 2026-12-04). So the keywords win, and a
        // shear modulus or unit mass kept from a row whose modulus or weight has since changed is left for the program to
        // work out again.
        foreach (var (table, rows) in o) if (rows.Count > 0) KeepOwn(mat, table, rows[0]);
        return o;
    }

    private static readonly Dictionary<string, (string Field, string Key)[]> Owned = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Basic Mechanical Properties"] = [("UnitWeight", "WEIGHTPERVOLUME"), ("E1", "E"), ("U12", "U"), ("A1", "A")],
        ["Concrete Data"] = [("Fc", "FC")],
        ["Steel Data"] = [("Fy", "FY"), ("Fu", "FU"), ("Fye", "FYE"), ("Fue", "FUE"), ("EffFy", "FYE"), ("EffFu", "FUE")],
        ["Rebar Data"] = [("Fy", "FY"), ("Fu", "FU"), ("Fye", "FYE"), ("Fue", "FUE"), ("EffFy", "FYE"), ("EffFu", "FUE")],
        ["Tendon Data"] = [("Fy", "FY"), ("Fu", "FU")],
    };

    /// <summary>Puts the material's own keyword values over a kept row of one of its tables (see <see cref="MaterialData"/>).</summary>
    private static void KeepOwn(Material mat, string table, Dictionary<string, string> row)
    {
        if (!Owned.TryGetValue(table, out var map)) return;
        var changed = false;
        // SAP2000's expected concrete strength (eFc) is Fc's own value unless the engineer set it apart: a concrete whose
        // Fc changed in the Engine (define_material CPM-C40 -> CPM-C45) kept the old eFc, and SAP2000's save has the new
        // one (every-command test on P01 and Model-B, Ahmed 2026-12-06). An eFc set apart from Fc stays as it was.
        if (table.Equals("Concrete Data", StringComparison.OrdinalIgnoreCase) && mat.Get("FC") is { } fc && row.TryGetValue("Fc", out var oldFc)
            && !SameNumber(oldFc, fc) && row.TryGetValue("eFc", out var efc) && SameNumber(efc, oldFc))
            row["eFc"] = fc;
        foreach (var (field, key) in map)
            if (mat.Get(key) is { } v && row.TryGetValue(field, out var kept) && !SameNumber(kept, v)) { row[field] = v; changed = true; }
        if (changed && table.Equals("Basic Mechanical Properties", StringComparison.OrdinalIgnoreCase)) { row.Remove("G12"); row.Remove("UnitMass"); }
    }

    private static bool SameNumber(string a, string b) =>
        double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
            ? x == y || Math.Abs(x - y) <= 1e-9 * Math.Max(Math.Abs(x), Math.Abs(y))
            : a == b;

    /// <summary>A row of a writer's table with the fields of <paramref name="extra"/> put in (renamed by <paramref name="rename"/>).</summary>
    public static List<(string, string)> With(IEnumerable<(string, string)> row, IReadOnlyDictionary<string, string>? extra, Func<string, string>? rename = null)
    {
        var list = row.ToList();
        foreach (var (k0, v) in extra ?? new Dictionary<string, string>())
        {
            var k = rename?.Invoke(k0) ?? k0;
            var at = list.FindIndex(x => x.Item1.Equals(k, StringComparison.OrdinalIgnoreCase));
            if (at >= 0) list[at] = (list[at].Item1, v); else list.Add((k, v));
        }
        return list;
    }

    public static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
}
