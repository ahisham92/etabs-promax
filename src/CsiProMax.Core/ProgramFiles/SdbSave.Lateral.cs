using System.Globalization;
using CsiProMax.Lateral;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class SdbSave
{
    // A seismic or wind code given by set_lateral_load (a pattern's LateralDef) on a SAP2000 model. The Engine's .s2k tables
    // carry no code (only the story forces it worked out, as joint loads), so the save found nothing to write and dropped
    // the code: 54 of the 0.4.113 every-command test's failures, 24 on the pile model and 30 on Model-B (Ehab 2026-12-07).
    // SAP2000 keeps a code as its own auto lateral record and works the forces out when it runs, so the forces are never
    // written as joint loads: the code is written as SAP2000's record where SAP2000 26.3's saves show every byte of it
    // (SdbEdits.SetAutoWindRow, SetAutoSeismicRow), and refused by name, with the reason, where they do not.

    const string JointForces = "JOINT LOADS - FORCE";

    /// <summary>Each pattern with a code: its story forces taken out of the Engine's joint loads (the file's own joint loads
    /// of the pattern stay as they are), and the code's step, or the refusal naming it.</summary>
    internal static List<(string What, Action<SdbEdits>? Step, string? Refusal)> CodeLoads(StructuralModel target,
        Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now)
    {
        var list = new List<(string, Action<SdbEdits>?, string?)>();
        var coded = target.LoadPatterns.Where(p => p.Auto is not null).ToList();
        if (coded.Count == 0) return list;
        var names = coded.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var forces = now.GetValueOrDefault(JointForces) ?? [];
        forces.RemoveAll(r => names.Contains(S(r, "LoadPat")));
        forces.AddRange((was.GetValueOrDefault(JointForces) ?? []).Where(r => names.Contains(S(r, "LoadPat"))).Select(r => new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase)));
        if (forces.Count > 0) now[JointForces] = forces; else now.Remove(JointForces);
        // The pattern's row of SAP2000's own auto seismic table, if the file has one, is the old load's: the step below writes the new.
        WithoutAuto(was, names);
        WithoutAuto(now, names);
        foreach (var p in coded)
        {
            var d = p.Auto!;
            var kind = d.Kind.Equals(LateralCodes.Wind, StringComparison.OrdinalIgnoreCase) ? "wind" : "seismic";
            var what = $"load pattern {p.Name}: the {kind} code {d.Code}";
            var sap = LateralCodes.Sap2000.GetValueOrDefault(d.Kind + "|" + d.Code);
            if (sap is null) { list.Add((what, null, $"{what} is not one SAP2000 26.3 has")); continue; }
            var why = new List<string>();
            if (kind == "wind" && SdbWind.Find(sap) is { } windCode && WindRow(d, windCode, why) is { } wind)
            {
                list.Add((what + ", as SAP2000's own auto wind load", e => e.SetAutoWindRow(p.Name, windCode.Table, wind.Row, wind.Forces), null));
                continue;
            }
            if (kind == "seismic" && sap == "User Loads" && UserSeismic(d, why) is { } user)
            {
                list.Add((what + ", as SAP2000's own auto seismic load", e => e.SetUserSeismicLoads(p.Name, user.Forces, user.Ecc), null));
                continue;
            }
            if (kind == "seismic" && sap != "User Loads" && SdbSeismic.Find(sap) is not null && SeismicRow(d, why) is { } row)
            {
                list.Add((what + ", as SAP2000's own auto seismic load", e => e.SetAutoSeismicRow(p.Name, sap, row), null));
                continue;
            }
            list.Add((what, null, why.Count > 0
                ? $"{what} is not written into the .SDB: SAP2000 26.3's saves of its auto {kind} record ({sap}) showed no place for {string.Join(", ", why)}"
                : $"{what} is not written into the .SDB: no SAP2000 26.3 save has shown its auto {kind} record ({sap}) yet"));
        }
        return list;
    }

    /// <summary>Takes the auto seismic and wind rows and the AutoLoad word of these patterns out of a set of tables: the Engine keeps
    /// their code itself (set_lateral_load), so its tables have none to compare.</summary>
    static Dictionary<string, List<Dictionary<string, string>>> WithoutAuto(Dictionary<string, List<Dictionary<string, string>>> tables, IReadOnlySet<string>? patterns)
    {
        if (patterns is null || patterns.Count == 0) return tables;
        foreach (var t in tables.Keys.Where(t => t.StartsWith("AUTO SEISMIC", StringComparison.OrdinalIgnoreCase) || t.StartsWith("AUTO WIND", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            tables[t] = tables[t].Where(r => !patterns.Contains(S(r, "LoadPat"))).ToList();
            if (tables[t].Count == 0) tables.Remove(t);
        }
        if (tables.TryGetValue("LOAD PATTERN DEFINITIONS", out var rows))
            tables["LOAD PATTERN DEFINITIONS"] = rows.Select(r => { if (!patterns.Contains(S(r, "LoadPat")) || !r.ContainsKey("AutoLoad")) return r; var c = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase); c.Remove("AutoLoad"); return c; }).ToList();
        return tables;
    }

    /// <summary>A code's value as given, else its default.</summary>
    static string Value(LateralDef d, string key) =>
        d.Get(key) ?? (LateralCodes.Find(d.Kind, d.Code) is { } code ? LateralCodes.Params(code, "sap2000") : [])?.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Default ?? "";

    static double? Number(LateralDef d, string key) =>
        double.TryParse(Value(d, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

    /// <summary>The Engine's wind code as a row of SAP2000's own table (SdbWind), or null with each value SAP2000's record has no
    /// place for, or no save has shown, named in <paramref name="why"/>. SAP2000 keeps ASCE's speed in mph and the others' in m/s.</summary>
    static (Dictionary<string, string> Row, List<SdbUserWind> Forces)? WindRow(LateralDef d, SdbWind.Code code, List<string> why)
    {
        var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var forces = new List<SdbUserWind>();
        foreach (var key in new[] { "TopStory", "BottomStory" }) if (Value(d, key).Length > 0) why.Add($"{key} {Value(d, key)} (SAP2000 keeps its own top and bottom; its form has the elevations)");
        if (code.User)
        {
            forces.AddRange(DiaphragmForces(d, why).Select(x => x.Force));
            return why.Count > 0 ? null : (row, forces);
        }
        void Put(string field, string key)
        {
            if (Number(d, key) is { } v) row[field] = N(v); else why.Add($"{key} {Value(d, key)} (not a number)");
        }
        if (Value(d, "Width").Length > 0) why.Add($"the exposure width {Value(d, "Width")} (the saves kept SAP2000's width from the diaphragms)");
        var speed = Number(d, "Speed");
        var unit = Value(d, "SpeedUnit").ToLowerInvariant();
        double? metres = speed is not { } s ? null : unit switch { "mph" => s * 0.44704, "m/s" => s, "km/h" => s / 3.6, _ => null };
        var asce = code.Table.StartsWith("ASCE", StringComparison.Ordinal);
        if (metres is not { } ms) why.Add($"the wind speed {Value(d, "Speed")} {Value(d, "SpeedUnit")}");
        else row["WindSpeed"] = N(!asce ? ms : unit switch { "mph" => speed!.Value, "km/h" => speed!.Value / 1.609344, _ => speed!.Value / 0.44704 });
        Put("Angle", "Angle");
        if (asce)
        {
            var later = code.Table == "ASCE 7-22";
            Put(later ? "WindwardCpAlongWind" : "WindwardCp", "Cpw"); Put(later ? "LeewardCpAlongWind" : "LeewardCp", "Cpl");
            Put("Kzt", "Kzt"); Put("Kd", "Kd"); Put("GustFactor", "G"); Put("E1", "ASCEe1"); Put("E2", "ASCEe2");
            row["Exposure"] = Value(d, "Exposure").Trim().ToUpperInvariant();
            var @case = Value(d, "ASCECase").Trim();
            if (later)
            {
                Put("Ke", "Ke");
                // The Engine's case 5 is SAP2000's Create All Cases; its case 2 at angle 0 with a positive e1 is SAP2000's 2x(+e1), which keeps e2 0.
                var name = @case == "5" ? "Create All Cases" : @case == "2" && Number(d, "Angle") == 0 && Number(d, "ASCEe1") > 0 ? "2x(+e1)" : null;
                if (name is null) why.Add($"ASCE case {@case} at angle {Value(d, "Angle")} (the saves showed Create All Cases and 2x(+e1) only)"); else row["ASCECase"] = name;
                if (@case == "2") row["E2"] = "0";
            }
            else
            {
                // SAP2000's importance factor (W14a: "I" in every one of these editions' tables).
                if (Value(d, "Iw").Length > 0) Put("I", "Iw");
                // ASCE 7-16's Ke has no field in SAP2000's table: only the value that changes nothing.
                if (Value(d, "Ke").Length > 0 && Number(d, "Ke") != 1) why.Add($"Ke {Value(d, "Ke")} (SAP2000's {code.Table} has none)");
                row["ASCECase"] = @case;
                // SAP2000 keeps 0 for an eccentricity the case has not: e1 and e2 in cases 1 and 3, e2 in case 2 (D05).
                if (@case is "1" or "3") row["E1"] = "0";
                if (@case is "1" or "2" or "3") row["E2"] = "0";
            }
            return why.Count > 0 ? null : (row, forces);
        }
        Put("WindwardCp", "Cpw"); Put("LeewardCp", "Cpl");
        if (code.Table == "EUROCODE1 2005") { row["TerrainCat"] = Value(d, "Terrain").Trim(); Put("OroFact", "Co"); Put("StructFact", "CsCd"); Put("AirDensity", "Rho"); }
        else if (code.Table is "IS875-1987" or "IS 875-2015")
        {
            row["TerrainCat"] = Value(d, "Category").Trim(); Put("k1", "k1"); Put("k3", "k3");
            if (code.Table == "IS 875-2015") Put("ImportanceFac", "k4");
        }
        else why.Add($"the code {code.Table}, whose values are given in SAP2000's own form");
        return why.Count > 0 ? null : (row, forces);
    }

    // The period SAP2000 kept in every P1 record: its own (Prog Calc) with the steel moment frame's Ct and x it shows.
    static readonly (string, string)[] Period = [("Dir", "X"), ("Period", "Program Calc"), ("System", "Steel moment frame"), ("Ct", ""), ("x", ""), ("UserT", "")];
    static readonly (string, string)[] Ibc = [.. Period, ("R", "8"), ("Omega", "3"), ("Cd", "5.5"), ("I", "1"), ("Ss", "2.29"), ("S1", "0.869"), ("TL", "8"), ("SiteClass", "B"), ("Fa", "1|"), ("Fv", "1|"), ("SDS", ""), ("SD1", "")];
    static readonly (string, string)[] Nbcc = [("Dir", "X"), ("Period", "Program Calc"), ("System", "Steel moment frame"), ("Ct", ""), ("x", ""), ("UserT", ""),
        ("Sa02", "1"), ("Sa05", "0.68"), ("Sa10", "0.34"), ("Sa20", "0.18"), ("IE", "1"), ("Mv", "1"), ("Rd", "5"), ("Ro", "1.5")];
    static readonly (string, string)[] Is1893 = [("Dir", "X"), ("Period", "Program Calc"), ("Ct", ""), ("x", ""), ("UserT", ""), ("Z", "0.36"), ("Soil", "II"), ("I", "1"), ("R", "5")];

    /// <summary>The values SAP2000 26.3 kept in its P1 save of each code (pc-captures/tonight/results/P1, its own table rows
    /// "Auto Seismic - ...", 2026-12-14), by the Engine's input: "" an input SAP2000 works out itself (blank in the Engine
    /// too), "a|" blank or a. These are the codes' defaults in SAP2000's form, and the Engine's defaults on a SAP2000 model
    /// (LateralCodes.SapDefaults). Another value goes where a save showed that field (SeismicRow, SdbSeismic's places); one with
    /// no place yet is refused by name.</summary>
    static readonly Dictionary<string, (string Key, string Saved)[]> SeismicSavedValues = new(StringComparer.Ordinal)
    {
        ["User Coefficient"] = [("Dir", "X"), ("C", "0.1"), ("K", "1")],
        // ASCE 7-22: P18b's row "Auto Seismic - ASCE 7-22" (pc-captures/sap-forms/P18, 2026-12-16), each field left blank:
        // Method 2, R 8, Omega 3, Cd 5.5, I 1, Sds 1.93, Sd1 1.45, S1 0.869, TL 1, SiteClass DEFAULT.
        ["ASCE 7-22"] = [.. Period, ("R", "8"), ("Omega", "3"), ("Cd", "5.5"), ("I", "1"), ("SDS", "1.93"), ("SD1", "1.45"), ("S1", "0.869"), ("TL", "1"), ("SiteClass", "DEFAULT")],
        // ASCE 7-16: D04 and P1.
        ["ASCE 7-16"] = [.. Period, ("R", "8"), ("Omega", "3"), ("Cd", "5.5"), ("I", "1"), ("Ss", "2.29"), ("S1", "0.869"), ("TL", "8"), ("SiteClass", "B"), ("Fa", "0.9|"), ("Fv", "0.8|"), ("SDS", ""), ("SD1", "")],
        ["IBC 2006"] = Ibc, ["IBC 2009"] = Ibc, ["IBC 2012"] = Ibc,
        ["KBC 2016"] = [.. Period, ("R", "8"), ("Omega", "3"), ("Cd", "5.5"), ("I", "1"), ("Ss", "2.29"), ("S1", "0.869"), ("SiteClass", "B"), ("Fa", "1|"), ("Fv", "1|"), ("SDS", ""), ("SD1", "")],
        ["UBC 97"] = [("Dir", "X"), ("Period", "Program Calc"), ("Ct", ""), ("x", ""), ("UserT", ""), ("Z", "0.4"), ("SoilType", "SC"), ("Ca", "0.4|"), ("Cv", "0.56|"), ("Na", "1"), ("Nv", "1"), ("R", "8.5"), ("I", "1")],
        ["Eurocode 8 2004"] = [("Dir", "X"), ("Period", "Program Calc"), ("Ct", ""), ("x", ""), ("UserT", ""), ("ag", "0.4"), ("Ground", "B"), ("SpectrumType", "1"), ("q", "2"), ("Beta", "0.2"),
            ("Lambda", "1|"), ("S", "1.2|"), ("TB", "0.15|"), ("TC", "0.5|"), ("TD", "2|")],
        ["NBCC 2020"] = [.. Nbcc, ("Sa50", "0.1"), ("Sa100", "0.1")],
        ["NBCC 2015"] = [.. Nbcc, ("Sa50", "0.1"), ("Sa100", "0.1")],
        ["NBCC 2010"] = Nbcc, ["NBCC 2005"] = Nbcc,
        ["IS 1893:2016"] = Is1893, ["IS 1893:2002"] = Is1893,
    };

    /// <summary>The Loads a person gave a user wind or seismic load, "D1 11 12 13; D2 21 22 23 4 5": the diaphragm, FX, FY and MZ,
    /// with the point's X and Y behind them or not.</summary>
    static List<(SdbUserWind Force, bool Point)> DiaphragmForces(LateralDef d, List<string> why)
    {
        var forces = new List<(SdbUserWind, bool)>();
        foreach (var item in Value(d, "Loads").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var words = item.Split(new[] { ' ', ',', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            var numbers = words.Skip(1).Select(w => double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN).ToArray();
            if (numbers.Length is not (3 or 5) || numbers.Any(double.IsNaN)) { why.Add($"the loads {item} (a diaphragm with FX, FY, MZ and the point's X and Y)"); continue; }
            forces.Add((new(words[0], numbers[0], numbers[1], numbers[2], numbers.Length == 5 ? numbers[3] : 0, numbers.Length == 5 ? numbers[4] : 0), numbers.Length == 5));
        }
        return forces;
    }

    /// <summary>User Loads as SAP2000 keeps them (P1; X7 and X7b, 2026-12-22): with no point given the loads are at each
    /// diaphragm's centre of mass with the code's eccentricity, one for the pattern; with a point for every load, there. Null
    /// with what SAP2000's record has no place for named in <paramref name="why"/>.</summary>
    static (List<SdbUserWind> Forces, double? Ecc)? UserSeismic(LateralDef d, List<string> why)
    {
        foreach (var key in new[] { "TopStory", "BottomStory" }) if (Value(d, key).Length > 0) why.Add($"{key} {Value(d, key)} (SAP2000 keeps its own top and bottom)");
        var forces = DiaphragmForces(d, why);
        if (forces.Any(x => x.Point) && !forces.TrueForAll(x => x.Point)) why.Add("loads at a point and at the centre of mass in one pattern");
        if (Value(d, "Ecc").Length > 0 && Number(d, "Ecc") is null) why.Add($"Ecc {Value(d, "Ecc")} (not a number)");
        return why.Count > 0 ? null : ([.. forces.Select(x => x.Force)], forces.Count == 0 || forces[0].Point ? null : Number(d, "Ecc") ?? 0.05);
    }

    /// <summary>Each value of a code that is not SAP2000's default, with the range of stories the Engine alone has refused.</summary>
    static void Changed(LateralDef d, List<string> why, Action<string, string, string> changed)
    {
        foreach (var key in new[] { "TopStory", "BottomStory" }) if (Value(d, key).Length > 0) why.Add($"{key} {Value(d, key)} (SAP2000 keeps its own top and bottom)");
        if (!SeismicSavedValues.TryGetValue(d.Code, out var values)) { why.Add("its values (no P1 row)"); return; }
        foreach (var (key, saved) in values)
        {
            var v = Value(d, key).Trim();
            var options = saved.Split('|');
            if (!options.Any(s => s.Length == 0 ? v.Length == 0 : v.Length > 0 && SdbSeismic.Same(s, v))) changed(key, v.Length == 0 ? "blank" : v, options[0].Length == 0 ? "its own" : options[0]);
        }
    }

    /// <summary>The Engine's seismic code as a row of SAP2000's own table (SdbSeismic): the values that are not SAP2000's
    /// defaults, each under SAP2000's name for it, or null with each value no save has a place for named in
    /// <paramref name="why"/>. S04 and S05 (2026-12-22) gave the period (Approximate; User was P20g's), direction Y, UBC 97's Ct,
    /// soil, Z, Ca, Cv, Na and Nv, IBC 2012's site class D and factors and IS 1893:2002's user Z their places.</summary>
    static Dictionary<string, string>? SeismicRow(LateralDef d, List<string> why)
    {
        var code = SdbSeismic.Find(LateralCodes.Sap2000[d.Kind + "|" + d.Code])!;
        var places = SdbSeismic.PlacesOf(code).Select(p => p.Field).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Number(d, "Ecc") is { } ecc) row["PercentEcc"] = N(ecc); else why.Add($"Ecc {Value(d, "Ecc")} (not a number)");
        double? ct = null, x = null;
        Changed(d, why, (key, v, saved) =>
        {
            void Refuse() => why.Add($"{key} {v} (SAP2000's saves kept {saved}; a save with another {key} is missing)");
            switch (key)
            {
                case "Dir": if (v.ToUpperInvariant() is "X" or "Y") row["Dir"] = v.ToUpperInvariant(); else Refuse(); break;
                case "Period": row["PeriodCalc"] = v.Equals("User", StringComparison.OrdinalIgnoreCase) ? "User" : "Approximate"; break;
                case "UserT": if (Value(d, "Period").Equals("User", StringComparison.OrdinalIgnoreCase)) row["UserT"] = v; else why.Add($"UserT {v} (SAP2000 keeps it only with a User period)"); break;
                // SAP2000's "0.028ft, 0.8" and "0.016ft, 0.9" are ASCE 7-16 Table 12.8-2's steel and concrete moment frames.
                case "System": if (code.Table == "ASCE 7-16" && v.Equals("Concrete moment frame", StringComparison.OrdinalIgnoreCase)) row["CtAndX"] = "0.016ft, 0.9"; else if (Value(d, "Ct").Length == 0) Refuse(); break;
                case "Ct": ct = Number(d, "Ct"); if (ct is null) Refuse(); break;
                case "x": x = Number(d, "x"); if (x is null) Refuse(); break;
                default:
                    var field = key switch { "SDS" => "Sds", "SD1" => "Sd1", "Z" when code.Table == "IS1893:2002" => "ZUser", _ => key };
                    if (places.Contains(field)) row[field] = v; else Refuse();
                    break;
            }
        });
        if (ct is { } c)
        {
            // The Engine's Ct is in metres. Tables 12.8-2: 0.0724 and 0.8, 0.0466 and 0.9; UBC 97's is SAP2000's in feet, with h^3/4.
            if (code.Table == "ASCE 7-16" && Math.Abs(c - 0.0724) <= 1e-4 && x is { } x8 && Math.Abs(x8 - 0.8) <= 1e-9) row["CtAndX"] = "0.028ft, 0.8";
            else if (code.Table == "ASCE 7-16" && Math.Abs(c - 0.0466) <= 1e-4 && x is { } x9 && Math.Abs(x9 - 0.9) <= 1e-9) row["CtAndX"] = "0.016ft, 0.9";
            else if (code.Table == "UBC97" && (x is null || Math.Abs(x.Value - 0.75) <= 1e-9)) row["Ct"] = N(Math.Round(c * Math.Pow(0.3048, 0.75), 4));
            else why.Add($"Ct {Value(d, "Ct")} and x {Value(d, "x")} (the saves had no other Ct for {d.Code})");
        }
        else if (x is not null) why.Add($"x {Value(d, "x")} without a Ct");
        return why.Count > 0 ? null : row;
    }

    /// <summary>The auto seismic loads of SAP2000's own tables (Define > Load Patterns > Modify Lateral Load in the Engine's
    /// SAP2000 form): a pattern whose code, row or eccentricity overrides are not the file's gets its record written anew
    /// (SdbEdits.SetAutoSeismicRow, S03 to S05 of 2026-12-22). A code taken off a pattern that keeps the pattern has no save yet.</summary>
    static void SeismicRows(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now,
        Action<string, Dictionary<string, string>> handled, Action<string, Action<SdbEdits>> step, Action<string> no)
    {
        const string patterns = "LOAD PATTERN DEFINITIONS", overrides = "AUTO SEISMIC ECCENTRICITY OVERRIDES";
        static List<Dictionary<string, string>> Of(Dictionary<string, List<Dictionary<string, string>>> t, string table, string name) =>
            (t.GetValueOrDefault(table) ?? []).Where(r => S(r, "LoadPat") == name).ToList();
        // Every code's row of a pattern, the code by its table's name.
        static List<(string Table, Dictionary<string, string> Row)> Rows(Dictionary<string, List<Dictionary<string, string>>> t, string name) =>
            t.Where(kv => kv.Key.StartsWith("AUTO SEISMIC - ", StringComparison.OrdinalIgnoreCase)).SelectMany(kv => kv.Value.Where(r => S(r, "LoadPat") == name).Select(r => (kv.Key, r))).ToList();
        foreach (var r in now.GetValueOrDefault(patterns) ?? [])
        {
            if (S(r, "DesignType") != "Quake") continue;
            var name = S(r, "LoadPat");
            var old = Of(was, patterns, name).FirstOrDefault();
            var (rowsWas, rowsNow) = (Rows(was, name), Rows(now, name));
            var (oversWas, oversNow) = (Of(was, overrides, name), Of(now, overrides, name));
            string Code(Dictionary<string, string>? p) => p is not null && SdbSeismic.Find(S(p, "AutoLoad")) is { } c ? c.Table : p is null || S(p, "AutoLoad") == "None" ? "" : S(p, "AutoLoad");
            var (codeWas, codeNow) = (Code(old), Code(r));
            // A row with no AutoLoad on its pattern (SAP2000's own export leaves UBC97 Isolated's out) names the code itself.
            if (codeNow.Length == 0 && rowsNow is [var only]) codeNow = SdbSeismic.Find(only.Table)?.Table ?? "";
            if (rowsNow.Count > 0 && rowsNow.TrueForAll(x => x.Table.Equals(SdbSeismic.UserTable, StringComparison.OrdinalIgnoreCase)) || codeNow.Replace(" ", "").Equals("USERLOADS", StringComparison.OrdinalIgnoreCase)) codeNow = SdbSeismic.UserWord;
            var row = rowsNow.Where(x => SdbSeismic.Find(x.Table)?.Table == codeNow && codeNow.Length > 0).Select(x => x.Row).FirstOrDefault();
            static string All(IEnumerable<Dictionary<string, string>> rows) => string.Join("\n", rows.Select(Row).Order(StringComparer.Ordinal));
            if (codeWas == codeNow && All(rowsWas.Select(x => x.Row)) == All(rowsNow.Select(x => x.Row)) && All(oversWas) == All(oversNow)) continue;
            foreach (var (table, x) in rowsWas.Concat(rowsNow)) handled(table, x);
            foreach (var x in oversWas.Concat(oversNow)) handled(overrides, x);
            if (codeNow.Length == 0) { no($"taking the auto seismic load {codeWas} off load pattern {name} (no SAP2000 26.3 save shows one taken off)"); continue; }
            // User Loads: a row for each diaphragm, at its centre of mass or at a point (X7, X7b, 2026-12-22).
            if (codeNow == SdbSeismic.UserWord)
            {
                var own = rowsNow.Where(x => x.Table.Equals(SdbSeismic.UserTable, StringComparison.OrdinalIgnoreCase) && S(x.Row, "Diaphragm").Length > 0).Select(x => x.Row).ToList();
                var mass = own.Select(x => S(x, "AppPoint") != "User").Distinct().ToList();
                var ecc = own.Where(x => S(x, "AppPoint") != "User").Select(x => S(x, "AddEcc").Length > 0 ? D(x, "AddEcc") : 0.05).Distinct().ToList();
                if (mass.Count > 1 || ecc.Count > 1) { no($"load pattern {name}: User Loads at a point on one diaphragm and the centre of mass, or another eccentricity, on another (SAP2000 keeps one for the pattern)"); continue; }
                var loads = own.Select(o => new SdbUserWind(S(o, "Diaphragm"), Z(o, "FX"), Z(o, "FY"), Z(o, "MZ"), Z(o, "X"), Z(o, "Y"))).ToList();
                step($"load pattern {name}: the {SdbSeismic.UserWord} auto seismic load", e => e.SetUserSeismicLoads(name, loads, ecc.Count == 0 ? null : ecc[0]));
                continue;
            }
            if (SdbSeismic.Find(codeNow) is not { } code) { no($"load pattern {name}: the auto seismic load {codeNow}"); continue; }
            var eccentricities = oversNow.Select(o => (S(o, "Diaphragm"), D(o, "Eccen"))).ToList();
            var values = row ?? new Dictionary<string, string>();
            step($"load pattern {name}: the {code.AutoLoad} auto seismic load", e => e.SetAutoSeismicRow(name, code.Table, values, eccentricities));
        }
    }

    /// <summary>Auto wind rows typed in by a person get SAP2000's own words and its defaults for what they leave out, as its export
    /// of the saved file has them (real-file test 2026-12-22).</summary>
    static void WindsAsExported(Dictionary<string, List<Dictionary<string, string>>> engine)
    {
        foreach (var table in engine.Keys.Where(t => t.StartsWith("AUTO WIND - ", StringComparison.OrdinalIgnoreCase)).ToList())
            if (SdbWind.Find(table) is { } code)
                engine[table] = engine[table].Select(r => SdbWind.AsExported(code, r) ?? r).ToList();
        // A bridge wind has its skew angles whether its row was typed in or saved: SAP2000's own six (SdbWind.Skew), the only ones a record gets.
        var patternsOfAngles = (engine.GetValueOrDefault(SdbWind.AnglesTable) ?? []).Select(r => S(r, "LoadPat")).ToHashSet(StringComparer.Ordinal);
        foreach (var name in engine.Where(kv => SdbWind.Find(kv.Key) is { Bridge: true } && kv.Key.StartsWith("AUTO WIND - ", StringComparison.OrdinalIgnoreCase)).SelectMany(kv => kv.Value).Select(r => S(r, "LoadPat")).Where(n => !patternsOfAngles.Contains(n)).Distinct().ToList())
        {
            if (!engine.TryGetValue(SdbWind.AnglesTable, out var angles)) engine[SdbWind.AnglesTable] = angles = [];
            for (var i = 0; i < SdbWind.Skew[0].Length; i++)
            {
                var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["LoadPat"] = name };
                if (i == 0) foreach (var k in new[] { "SymTran", "SymLong", "UserDef" }) r[k] = "No";
                foreach (var (k, list) in new[] { ("Angle", 0), ("TranCoeff", 1), ("LongCoeff", 2) }) r[k] = N(SdbWind.Skew[list][i]);
                angles.Add(r);
            }
        }
        // NBCC 1995's row as SAP2000 exports it: what it leaves out at the code's defaults, and the length Ds of an Other structure (1).
        if (SdbSeismic.Find("NBCC95") is { } nbcc && engine.TryGetValue(SdbSeismic.TableOf(nbcc), out var canada))
            foreach (var r in canada)
            {
                foreach (var (k, v) in nbcc.Defaults) if (S(r, k).Length == 0) r[k] = v;
                if (S(r, "StructType") == "Other" && S(r, "Ds").Length == 0) r["Ds"] = "1";
            }
        // A user seismic load says where it acts: the centre of mass with SAP2000's 0.05, or the point given (X7, X7b).
        foreach (var r in engine.GetValueOrDefault(SdbSeismic.UserTable) ?? [])
        {
            if (S(r, "Diaphragm").Length == 0) continue;
            if (S(r, "AppPoint").Length == 0) r["AppPoint"] = S(r, "X").Length + S(r, "Y").Length > 0 ? "User" : "CM";
            var mass = S(r, "AppPoint") != "User";
            foreach (var key in mass ? new[] { "FX", "FY", "MZ" } : ["FX", "FY", "MZ", "X", "Y"]) if (S(r, key).Length == 0) r[key] = "0";
            if (mass) { if (S(r, "AddEcc").Length == 0) r["AddEcc"] = "0.05"; r.Remove("X"); r.Remove("Y"); } else r.Remove("AddEcc");
        }
        // A diaphragm of the Engine becomes one constraint for each level it is on, "D1_Z3": where there is one, D1 means it.
        var constraints = (engine.GetValueOrDefault("CONSTRAINT DEFINITIONS - DIAPHRAGM") ?? []).Select(r => S(r, "Name")).ToList();
        foreach (var r in (engine.GetValueOrDefault("AUTO WIND - USER") ?? []).Concat(engine.GetValueOrDefault(SdbSeismic.UserTable) ?? []).Concat(engine.GetValueOrDefault(SdbWind.ExposureTable) ?? []))
            if (S(r, "Diaphragm") is { Length: > 0 } d && !constraints.Contains(d) && constraints.Where(c => c.StartsWith(d + "_", StringComparison.Ordinal)).ToList() is [var level]) r["Diaphragm"] = level;
        if (engine.TryGetValue("LOAD PATTERN DEFINITIONS", out var patterns))
            engine["LOAD PATTERN DEFINITIONS"] = patterns.Select(r => S(r, "DesignType").Equals("Wind", StringComparison.OrdinalIgnoreCase) && SdbWind.Find(S(r, "AutoLoad")) is { } code && code.Word != S(r, "AutoLoad")
                ? new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase) { ["AutoLoad"] = code.Word } : r).ToList();
    }

    /// <summary>The auto wind loads of SAP2000's own tables: a pattern whose code or row is not the file's gets its record
    /// written anew (SdbEdits.SetAutoWindRow; W14a to W14c of 2026-12-22). What SAP2000 works out for each diaphragm
    /// (the exposure table) and a bridge wind's skew angles stay as they are, and a change of them is named.</summary>
    static void WindRows(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now,
        Action<string, Dictionary<string, string>> handled, Action<string, Action<SdbEdits>> step, Action<string> no)
    {
        const string patterns = "LOAD PATTERN DEFINITIONS";
        static List<(string Table, Dictionary<string, string> Row)> Rows(Dictionary<string, List<Dictionary<string, string>>> t, string name) =>
            t.Where(kv => kv.Key.StartsWith("AUTO WIND - ", StringComparison.OrdinalIgnoreCase)).SelectMany(kv => kv.Value.Where(r => S(r, "LoadPat") == name).Select(r => (kv.Key, r))).ToList();
        foreach (var r in now.GetValueOrDefault(patterns) ?? [])
        {
            if (S(r, "DesignType") != "Wind") continue;
            var name = S(r, "LoadPat");
            var old = (was.GetValueOrDefault(patterns) ?? []).FirstOrDefault(x => S(x, "LoadPat") == name);
            var (rowsWas, rowsNow) = (Rows(was, name), Rows(now, name));
            string Code(Dictionary<string, string>? p) => p is not null && SdbWind.Find(S(p, "AutoLoad")) is { } c ? c.Table : p is null || S(p, "AutoLoad") == "None" ? "" : S(p, "AutoLoad");
            var (codeWas, codeNow) = (Code(old), Code(r));
            if (codeNow.Length == 0 && codeWas.Length == 0 && rowsNow is [var only]) codeNow = SdbWind.Find(only.Table)?.Table ?? "";
            static string All(IEnumerable<(string, Dictionary<string, string>)> rows) => string.Join("\n", rows.Select(x => Row(x.Item2)).Order(StringComparer.Ordinal));
            var own = rowsNow.Where(x => codeNow.Length > 0 && SdbWind.Find(x.Table)?.Table == codeNow).Select(x => x.Row).ToList();
            // The widths, depths and places by diaphragm are the Engine's to give only where the wind says they are the user's (C1f, 2026-12-23).
            List<Dictionary<string, string>> Exposure(Dictionary<string, List<Dictionary<string, string>>> t) => [.. (t.GetValueOrDefault(SdbWind.ExposureTable) ?? []).Where(x => S(x, "LoadPat") == name)];
            var userWidth = own.Exists(x => S(x, "ExpWidth").Equals("User", StringComparison.OrdinalIgnoreCase));
            var exposure = userWidth ? Exposure(now) : [];
            if (codeWas == codeNow && All(rowsWas) == All(rowsNow) && (!userWidth || All(Exposure(was).Select(x => ("", x))) == All(exposure.Select(x => ("", x))))) continue;
            if (userWidth) foreach (var x in Exposure(was).Concat(exposure)) handled(SdbWind.ExposureTable, x);
            foreach (var (table, x) in rowsWas.Concat(rowsNow)) handled(table, x);
            if (codeNow.Length == 0) { no($"taking the auto wind load {codeWas} off load pattern {name} (no SAP2000 26.3 save shows one taken off)"); continue; }
            if (SdbWind.Find(codeNow) is not { } code) { no($"load pattern {name}: the auto wind load {codeNow}"); continue; }
            var forces = code.User ? own.Where(o => S(o, "Diaphragm").Length > 0).Select(o => new SdbUserWind(S(o, "Diaphragm"), D(o, "FX"), D(o, "FY"), D(o, "MZ"), D(o, "X"), D(o, "Y"))).ToList() : [];
            var values = code.User ? [] : own.FirstOrDefault() ?? [];
            static double? Given(Dictionary<string, string> x, string key) => S(x, key).Length > 0 ? D(x, key) : null;
            var widths = exposure.Where(x => S(x, "Diaphragm").Length > 0).Select(x => new SdbWindWidth(S(x, "Diaphragm"), Given(x, "X"), Given(x, "Y"), Given(x, "TribWidth"), Given(x, "TribDepth"), Given(x, "TribHeight"))).ToList();
            step($"load pattern {name}: the {code.Word} auto wind load", e => e.SetAutoWindRow(name, code.Table, values, forces, widths));
        }
    }
}
