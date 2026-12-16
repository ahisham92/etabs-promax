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
    // (SdbEdits.SetAutoWindAsce7, SetAutoSeismicAsce716), and refused by name, with the reason, where they do not.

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
            if (kind == "seismic" && d.Code == "ASCE 7-16" && Seismic(d, why) is { } seismic)
            {
                list.Add((what + ", as SAP2000's own auto seismic load", e => e.SetAutoSeismicAsce716(p.Name, seismic), null));
                continue;
            }
            if (kind == "seismic" && d.Code == "ASCE 7-22")
            {
                if (Seismic722(d, why) is { } s722) { list.Add((what + ", as SAP2000's own auto seismic load", e => e.SetAutoSeismic722(p.Name, s722), null)); continue; }
            }
            else if (kind == "seismic" && SdbEdits.SeismicCodesSaved.Contains(sap) && SavedSeismic(d, why) is { } ecc)
            {
                list.Add((what + ", as SAP2000's own auto seismic load", e => e.SetAutoSeismicSaved(p.Name, sap, sap == "User Loads" ? null : ecc), null));
                continue;
            }
            list.Add((what, null, why.Count > 0
                ? $"{what} is not written into the .SDB: SAP2000 26.3's saves of its auto {kind} record ({sap}) showed no place for {string.Join(", ", why)}"
                : $"{what} is not written into the .SDB: no SAP2000 26.3 save has shown its auto {kind} record ({sap}) yet"));
        }
        return list;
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

    /// <summary>ASCE 7-16 seismic in SAP2000's words, or null with each value no save shows named. Every save (sap-cmd2
    /// D04, D06, sap-vars x005, x006) keeps SAP2000's program-calculated period, direction X, Ct and x "0.028ft, 0.8" and
    /// site class B, so only those are written (a SAP2000 model offers Program Calc as its period, LateralCodes.Params);
    /// R, Omega, Cd, I, TL, Ss, S1, Fa, Fv and the eccentricity go where SdbEdits.SetAutoSeismicAsce716 says (Ehab 2026-12-07).</summary>
    static SdbAsce716? Seismic(LateralDef d, List<string> why)
    {
        var c = SdbAsce716.Captured;
        var period = Value(d, "Period");
        if (!period.Equals("Program Calc", StringComparison.OrdinalIgnoreCase))
            why.Add($"the period {period} (SAP2000's {(period.Equals("User", StringComparison.OrdinalIgnoreCase) ? "User" : "Approx")}; every save kept its Prog Calc: a save with Approx or User is missing)");
        var dir = Value(d, "Dir").Replace(" ", "");
        if (!dir.Equals(c.Dir, StringComparison.OrdinalIgnoreCase)) why.Add($"direction {dir} (every save had X: a save with another direction is missing)");
        // SAP2000's "0.028ft, 0.8" is ASCE 7-16 Table 12.8-2's steel moment frame: Ct 0.0724 in metres, x 0.8.
        var system = Value(d, "System");
        var ct = Number(d, "Ct"); var x = Number(d, "x");
        var steel = system.Equals("Steel moment frame", StringComparison.OrdinalIgnoreCase);
        // P1 (2026-12-14) adds SAP2000's "0.016ft, 0.9", ASCE 7-16 Table 12.8-2's concrete moment frame: Ct 0.0466 in metres.
        var concrete = system.Equals("Concrete moment frame", StringComparison.OrdinalIgnoreCase);
        string? ctAndX = ct is null && x is null ? (steel ? "0.028ft, 0.8" : concrete ? "0.016ft, 0.9" : null)
            : ct is { } ctv && x is { } xv ? (Math.Abs(ctv - 0.0724) <= 1e-4 && Math.Abs(xv - 0.8) <= 1e-9 ? "0.028ft, 0.8" : Math.Abs(ctv - 0.0466) <= 1e-4 && Math.Abs(xv - 0.9) <= 1e-9 ? "0.016ft, 0.9" : null) : null;
        if (ctAndX is null)
            why.Add($"Ct and x of {(ct is null ? system : $"{Value(d, "Ct")} and {Value(d, "x")}")} (the saves had 0.028ft, 0.8, a steel moment frame, and 0.016ft, 0.9, a concrete one: a save with another Ct is missing)");
        var site = Value(d, "SiteClass").Trim().ToUpperInvariant();
        if (site is not ("B" or "D")) why.Add($"site class {Value(d, "SiteClass")} (the saves had B and D: a save with another site class is missing)");
        foreach (var key in new[] { "SDS", "SD1", "TopStory", "BottomStory" }) if (Value(d, key).Length > 0) why.Add($"{key} {Value(d, key)} (the saves kept SAP2000's own)");
        double Need(string key) { if (Number(d, key) is { } v) return v; why.Add($"{key} {Value(d, key)} (not a number)"); return 0; }
        double ecc = Need("Ecc"), r = Need("R"), omega = Need("Omega"), cd = Need("Cd"), i = Need("I"), ss = Need("Ss"), s1 = Need("S1"), tl = Need("TL");
        // Blank Fa and Fv: the site class's from ASCE 7-16 Tables 11.4-1 and 11.4-2, as SAP2000's form works them out (D04
        // B: 0.9 and 0.8; P1 D at Ss 2.29, S1 0.869: 1 and 1.7).
        double Table(Func<double> look, string key) { try { return look(); } catch (ArgumentException ex) { why.Add($"{key}: {ex.Message}"); return 0; } }
        var fa = Value(d, "Fa").Length == 0 ? Table(() => SiteCoefficients.Fa("ASCE 7-16", site, ss), "Fa") : Need("Fa");
        var fv = Value(d, "Fv").Length == 0 ? Table(() => SiteCoefficients.Fv("ASCE 7-16", site, s1), "Fv") : Need("Fv");
        if (why.Count > 0) return null;
        return c with { PercentEcc = ecc, R = r, Omega = omega, Cd = cd, I = i, Ss = ss, S1 = s1, TL = tl, Fa = fa, Fv = fv, CtAndX = ctAndX!, SiteClass = site };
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
    /// (LateralCodes.SapDefaults). The eccentricity ratio has its place (SdbEdits.SetAutoSeismicSaved); any other value
    /// than P1's is refused by name, as no save shows where it goes.</summary>
    static readonly Dictionary<string, (string Key, string Saved)[]> SeismicSavedValues = new(StringComparer.Ordinal)
    {
        ["User Coefficient"] = [("Dir", "X"), ("C", "0.1"), ("K", "1")],
        ["User Loads"] = [("Loads", "")],
        // ASCE 7-22: P18b's row "Auto Seismic - ASCE 7-22" (pc-captures/sap-forms/P18, 2026-12-16), each field left blank:
        // Method 2, R 8, Omega 3, Cd 5.5, I 1, Sds 1.93, Sd1 1.45, S1 0.869, TL 1, SiteClass DEFAULT.
        // Its other values are Seismic722's (P20g).
        ["ASCE 7-22"] = [.. Period, ("R", "8"), ("Omega", "3"), ("Cd", "5.5"), ("I", "1"), ("SDS", "1.93"), ("SD1", "1.45"), ("S1", "0.869"), ("TL", "1"), ("SiteClass", "DEFAULT")],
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

    /// <summary>ASCE 7-22 seismic in SAP2000's words, or null with each value no save shows named. P18b (the form's defaults)
    /// and P20g (every value changed, pc-captures/sap-forms/P20, 2026-12-16) place the eccentricity, the user period, R,
    /// Omega, Cd, I, Sds, Sd1, S1, TL and the site classes DEFAULT and D (SdbEdits.SetAutoSeismic722). Dir and the period
    /// moved together in P20g, so only X with Program Calc and Y with User are written. Ct and x stay SAP2000's steel
    /// moment frame ("0.028ft, 0.8"): no save changed them.</summary>
    static SdbAsce722? Seismic722(LateralDef d, List<string> why)
    {
        foreach (var key in new[] { "TopStory", "BottomStory" }) if (Value(d, key).Length > 0) why.Add($"{key} {Value(d, key)} (SAP2000 keeps its own top and bottom)");
        var dir = Value(d, "Dir").Replace(" ", "").ToUpperInvariant();
        var period = Value(d, "Period").Trim();
        var user = period.Equals("User", StringComparison.OrdinalIgnoreCase);
        var prog = period.Equals("Program Calc", StringComparison.OrdinalIgnoreCase);
        if (!(dir == "X" && prog) && !(dir == "Y" && user))
            why.Add($"direction {dir} with the period {period} (P18b had X with Prog Calc and P20g Y with User; they moved together, so which byte is which no save shows)");
        if (!Value(d, "System").Equals("Steel moment frame", StringComparison.OrdinalIgnoreCase)) why.Add($"the system {Value(d, "System")} (the saves kept SAP2000's 0.028ft, 0.8, a steel moment frame)");
        foreach (var key in new[] { "Ct", "x" }) if (Value(d, key).Length > 0) why.Add($"{key} {Value(d, key)} (the saves kept SAP2000's 0.028ft, 0.8)");
        double? userT = null;
        if (user) { if (Number(d, "UserT") is { } t && t > 0) userT = t; else why.Add($"UserT {Value(d, "UserT")} (a User period needs it)"); }
        else if (Value(d, "UserT").Length > 0) why.Add($"UserT {Value(d, "UserT")} (SAP2000 keeps it only with a User period)");
        var site = Value(d, "SiteClass").Trim().ToUpperInvariant();
        if (site is not ("DEFAULT" or "D")) why.Add($"site class {Value(d, "SiteClass")} (the saves had DEFAULT and D: a save with another site class is missing)");
        double Need(string key) { if (Number(d, key) is { } v) return v; why.Add($"{key} {Value(d, key)} (not a number)"); return 0; }
        double ecc = Need("Ecc"), r = Need("R"), omega = Need("Omega"), cd = Need("Cd"), i = Need("I"), sds = Need("SDS"), sd1 = Need("SD1"), s1 = Need("S1"), tl = Need("TL");
        if (why.Count > 0) return null;
        return new(dir, ecc, user ? "User" : "Prog Calc", userT, r, omega, cd, i, sds, sd1, s1, tl, site);
    }

    /// <summary>The eccentricity ratio of a code P1 shows, or null with each value P1 did not keep named in <paramref name="why"/>.</summary>
    static double? SavedSeismic(LateralDef d, List<string> why)
    {
        if (!SeismicSavedValues.TryGetValue(d.Code, out var values)) { why.Add("its values (no P1 row)"); return null; }
        foreach (var key in new[] { "TopStory", "BottomStory" }) if (Value(d, key).Length > 0) why.Add($"{key} {Value(d, key)} (SAP2000 keeps its own top and bottom)");
        foreach (var (key, saved) in values)
        {
            var v = Value(d, key).Trim();
            var options = saved.Split('|');
            bool Same(string s) => s.Length == 0 ? v.Length == 0
                : double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var b) ? Math.Abs(a - b) < 1e-9
                : s.Equals(v, StringComparison.OrdinalIgnoreCase);
            if (!options.Any(Same)) why.Add($"{key} {(v.Length == 0 ? "blank" : v)} (SAP2000's P1 save kept {(options[0].Length == 0 ? "its own" : options[0])})");
        }
        var ecc = Number(d, "Ecc");
        if (ecc is null) why.Add($"Ecc {Value(d, "Ecc")} (not a number)");
        return why.Count > 0 ? null : ecc;
    }
}
