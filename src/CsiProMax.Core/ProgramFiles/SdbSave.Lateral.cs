using System.Globalization;
using CsiProMax.Lateral;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class SdbSave
{
    // A seismic or wind code given by set_lateral_load (a pattern's LateralDef) on a SAP2000 model. The Engine's .s2k tables
    // carry no code (only the story forces it worked out, as joint loads), so the save found nothing to write and dropped
    // the code: 54 of the 0.4.113 every-command test's failures, 24 on the pile model and 30 on D19011 (Ehab 2026-12-07).
    // SAP2000 keeps a code as its own auto lateral record and works the forces out when it runs, so the forces are never
    // written as joint loads: the code is written as SAP2000's record where SAP2000 26.3's saves show every byte of it
    // (SdbEdits.SetAutoWindAsce7, SetAutoSeismicRow), and refused by name, with the reason, where they do not.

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
            if (kind == "wind" && d.Code is "ASCE 7-16" or "ASCE 7-10" or "ASCE 7-05" && Wind(d, why) is { } wind)
            {
                list.Add((what + ", as SAP2000's own auto wind load", e => e.SetAutoWindAsce7(p.Name, wind), null));
                continue;
            }
            if (kind == "wind" && d.Code == "ASCE 7-22" && Wind722(d, why) is { } w722)
            {
                list.Add((what + ", as SAP2000's own auto wind load", e => e.SetAutoWind722(p.Name, w722), null));
                continue;
            }
            if (kind == "wind" && sap is "Eurocode1 2005" or "IS875-1987" or "IS 875-2015" && OtherWind(d, sap, why) is { } other)
            {
                list.Add((what + ", as SAP2000's own auto wind load", e => e.SetAutoWindOther(p.Name, other), null));
                continue;
            }
            if (kind == "wind" && sap == "User")
            {
                // P1's CPM-W-USER had no loads: user wind with loads given has no save yet.
                foreach (var key in new[] { "TopStory", "BottomStory" }) if (Value(d, key).Length > 0) why.Add($"{key} {Value(d, key)} (SAP2000 keeps its own top and bottom)");
                if (Value(d, "Loads").Trim().Length == 0 && why.Count == 0) { list.Add((what + ", as SAP2000's own auto wind load", e => e.SetAutoWindUser(p.Name), null)); continue; }
                why.Add($"the loads {Value(d, "Loads")} (P1's user wind had none)");
            }
            if (kind == "seismic" && sap == "User Loads" && SavedSeismic(d, why) is not null)
            {
                list.Add((what + ", as SAP2000's own auto seismic load", e => e.SetAutoSeismicSaved(p.Name, sap, null), null));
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

    /// <summary>Takes the auto seismic rows and the AutoLoad word of these patterns out of a set of tables: the Engine keeps
    /// their code itself (set_lateral_load), so its tables have none to compare.</summary>
    static Dictionary<string, List<Dictionary<string, string>>> WithoutAuto(Dictionary<string, List<Dictionary<string, string>>> tables, IReadOnlySet<string>? patterns)
    {
        if (patterns is null || patterns.Count == 0) return tables;
        foreach (var t in tables.Keys.Where(t => t.StartsWith("AUTO SEISMIC", StringComparison.OrdinalIgnoreCase)).ToList())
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

    /// <summary>ASCE 7-16 or 7-10 wind in SAP2000's words, or null with each value no save has shown named in
    /// <paramref name="why"/>. SAP2000 keeps the speed in mph; the defaults it keeps are SdbWindAsce7's.</summary>
    static SdbWindAsce7? Wind(LateralDef d, List<string> why)
    {
        void Only(string key, double saved) { if (Number(d, key) is not { } v || Math.Abs(v - saved) > 1e-9) why.Add($"{key} {Value(d, key)} (SAP2000 keeps {N(saved)})"); }
        Only("Cpw", 0.8); Only("Cpl", 0.5); Only("Kzt", 1); Only("Kd", 0.85); Only("G", 0.85);
        // ASCE 7-16's Ke and ASCE 7-05's importance have no field in SAP2000's ASCE 7-16 and 7-10 wind (Auto Wind - ASCE 7-16:
        // ExposeFrom ... Kzt, GustFactor, Kd, SolidRatio, ExpWidth): only the values that change nothing.
        // (A SAP2000 model does not offer Ke on these editions, LateralCodes.Sap2000Lacks: only a value given is checked.)
        if (Value(d, "Ke").Length > 0) Only("Ke", 1);
        if (Value(d, "Iw").Length > 0) Only("Iw", 1);
        if (Value(d, "Width").Length > 0) why.Add($"the exposure width {Value(d, "Width")} (the saves kept SAP2000's width from the diaphragms)");
        foreach (var key in new[] { "TopStory", "BottomStory" }) if (Value(d, key).Length > 0) why.Add($"{key} {Value(d, key)} (the saves kept SAP2000's own top and bottom)");
        var speed = Number(d, "Speed");
        var unit = Value(d, "SpeedUnit").ToLowerInvariant();
        double? mph = speed is not { } s ? null : unit switch { "mph" => s, "m/s" => s / 0.44704, "km/h" => s / 1.609344, _ => null };
        if (mph is null) why.Add($"the wind speed {Value(d, "Speed")} {Value(d, "SpeedUnit")}");
        var exposure = Value(d, "Exposure").Trim().ToUpperInvariant();
        if (exposure is not ("B" or "C")) why.Add($"exposure {exposure} (the saves showed B and C)");
        var angle = Number(d, "Angle");
        if (angle is null) why.Add($"the wind angle {Value(d, "Angle")}");
        if (!int.TryParse(Value(d, "ASCECase"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var @case) || @case is < 1 or > 5) why.Add($"the ASCE case {Value(d, "ASCECase")}");
        var e1 = Number(d, "ASCEe1"); var e2 = Number(d, "ASCEe2");
        if (e1 is null || e2 is null) why.Add("the case's eccentricities");
        if (why.Count > 0) return null;
        var values = new SdbWindAsce7(d.Code, angle!.Value, mph!.Value, exposure, @case, e1!.Value, e2!.Value);
        // ASCE 7-10's record is ASCE 7-16's (AutoWind@14, the same table fields): sap-vars x007 against x001, the same
        // table import of each, differ only in the code's number and word, so every value goes where 7-16's does (Ehab 2026-12-07).
        return values;
    }

    /// <summary>ASCE 7-22 wind in SAP2000's words (P12, P14b), or null with each value those saves did not place named.
    /// The Engine's case 5 is SAP2000's Create All Cases; its case 2 at angle 0 with a positive e1 is SAP2000's 2x(+e1),
    /// which keeps e2 0. SAP2000's across-wind Cps keep their 0.8 and 0.5 (the Engine has none).</summary>
    static SdbEdits.SdbWind722? Wind722(LateralDef d, List<string> why)
    {
        double Need(string key) { if (Number(d, key) is { } v) return v; why.Add($"{key} {Value(d, key)} (not a number)"); return 0; }
        if (Value(d, "Width").Length > 0) why.Add($"the exposure width {Value(d, "Width")} (the saves kept SAP2000's width from the diaphragms)");
        foreach (var key in new[] { "TopStory", "BottomStory" }) if (Value(d, key).Length > 0) why.Add($"{key} {Value(d, key)} (the saves kept SAP2000's own top and bottom)");
        var speed = Number(d, "Speed");
        double? mph = speed is not { } s ? null : Value(d, "SpeedUnit").ToLowerInvariant() switch { "mph" => s, "m/s" => s / 0.44704, "km/h" => s / 1.609344, _ => null };
        if (mph is null) why.Add($"the wind speed {Value(d, "Speed")} {Value(d, "SpeedUnit")}");
        double angle = Need("Angle"), cpw = Need("Cpw"), cpl = Need("Cpl"), ke = Need("Ke"), kzt = Need("Kzt"), g = Need("G"), kd = Need("Kd"), e1 = Need("ASCEe1"), e2 = Need("ASCEe2");
        if (Math.Abs(g - kd) > 1e-12) why.Add($"G {Value(d, "G")} and Kd {Value(d, "Kd")} apart (P14b changed both alike, so which place is which is not shown)");
        var @case = Value(d, "ASCECase").Trim();
        var sapCase = @case == "5" ? 13 : @case == "2" && angle == 0 && e1 > 0 ? 3 : 0;
        if (sapCase == 0) why.Add($"ASCE case {@case} at angle {Value(d, "Angle")} (the saves showed Create All Cases and 2x(+e1) only)");
        if (sapCase == 3) e2 = 0;
        return why.Count > 0 ? null : new(angle, mph!.Value, Value(d, "Exposure"), ke, kzt, g, sapCase, e1, e2, cpw, cpl);
    }

    /// <summary>Eurocode 1 2005 or IS 875 wind in SAP2000's words (P12 and P14, 2026-12-14), or null with each value those
    /// saves did not place named in <paramref name="why"/>. SAP2000 keeps the speed in m/s.</summary>
    static SdbEdits.SdbWindOther? OtherWind(LateralDef d, string sap, List<string> why)
    {
        double Need(string key) { if (Number(d, key) is { } v) return v; why.Add($"{key} {Value(d, key)} (not a number)"); return 0; }
        if (Value(d, "Width").Length > 0) why.Add($"the exposure width {Value(d, "Width")} (the saves kept SAP2000's width from the diaphragms)");
        foreach (var key in new[] { "TopStory", "BottomStory" }) if (Value(d, key).Length > 0) why.Add($"{key} {Value(d, key)} (the saves kept SAP2000's own top and bottom)");
        var speed = Number(d, "Speed");
        double? ms = speed is not { } s ? null : Value(d, "SpeedUnit").ToLowerInvariant() switch { "m/s" => s, "km/h" => s / 3.6, "mph" => s * 0.44704, _ => null };
        if (ms is null) why.Add($"the wind speed {Value(d, "Speed")} {Value(d, "SpeedUnit")}");
        double angle = Need("Angle"), cpw = Need("Cpw"), cpl = Need("Cpl");
        if (sap == "Eurocode1 2005")
        {
            var terrain = Value(d, "Terrain").Trim().ToUpperInvariant() switch { "II" => 2, "III" => 3, _ => 0 };
            if (terrain == 0) why.Add($"terrain {Value(d, "Terrain")} (P14 showed II and III: a save with another terrain is missing)");
            double co = Need("Co"), cscd = Need("CsCd"), rho = Need("Rho");
            return why.Count > 0 ? null : new(sap, angle, cpw, cpl, ms!.Value, terrain, Orography: co, Density: rho, Structural: cscd);
        }
        var category = Value(d, "Category").Trim() switch { "2" => 2, "3" => 3, _ => 0 };
        if (category == 0) why.Add($"terrain category {Value(d, "Category")} (P14 showed 2 and 3: a save with another category is missing)");
        double k1 = Need("k1"), k3 = Need("k3");
        // IS 875-2015's importance factor (k4) kept SAP2000's 1.15 in P12 and P14; its place is not shown. IS875-1987 has none.
        // IS 875-2015's importance factor (k4): SAP2000's list 1.00, 1.15, 1.30 kept by place, 1.15 (P12) and 1.30 (P14b) seen.
        var importance = 2;
        if (sap == "IS 875-2015")
        {
            var k4 = Number(d, "k4");
            importance = k4 is { } k && Math.Abs(k - 1.15) < 1e-9 ? 2 : k4 is { } k2 && Math.Abs(k2 - 1.3) < 1e-9 ? 3 : 0;
            if (importance == 0) why.Add($"k4 {Value(d, "k4")} (SAP2000's importance factor list is 1.00, 1.15, 1.30; the saves showed 1.15 and 1.30)");
        }
        return why.Count > 0 ? null : new(sap, angle, cpw, cpl, ms!.Value, category, K1: k1, K3: k3, ImportanceClass: importance);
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
        ["User Loads"] = [("Loads", "")],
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

    /// <summary>User Loads at P1's values, or null with each other value named in <paramref name="why"/>.</summary>
    static double? SavedSeismic(LateralDef d, List<string> why)
    {
        Changed(d, why, (key, v, saved) => why.Add($"{key} {v} (SAP2000's P1 save kept {saved})"));
        return why.Count > 0 ? null : Number(d, "Ecc") ?? 0.05;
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
            var row = rowsNow.Where(x => SdbSeismic.Find(x.Table)?.Table == codeNow && codeNow.Length > 0).Select(x => x.Row).FirstOrDefault();
            static string All(IEnumerable<Dictionary<string, string>> rows) => string.Join("\n", rows.Select(Row).Order(StringComparer.Ordinal));
            if (codeWas == codeNow && All(rowsWas.Select(x => x.Row)) == All(rowsNow.Select(x => x.Row)) && All(oversWas) == All(oversNow)) continue;
            foreach (var (table, x) in rowsWas.Concat(rowsNow)) handled(table, x);
            foreach (var x in oversWas.Concat(oversNow)) handled(overrides, x);
            if (codeNow.Length == 0) { no($"taking the auto seismic load {codeWas} off load pattern {name} (no SAP2000 26.3 save shows one taken off)"); continue; }
            if (SdbSeismic.Find(codeNow) is not { } code) { no($"load pattern {name}: the auto seismic load {codeNow}"); continue; }
            var eccentricities = oversNow.Select(o => (S(o, "Diaphragm"), D(o, "Eccen"))).ToList();
            var values = row ?? new Dictionary<string, string>();
            step($"load pattern {name}: the {code.AutoLoad} auto seismic load", e => e.SetAutoSeismicRow(name, code.Table, values, eccentricities));
        }
    }
}
