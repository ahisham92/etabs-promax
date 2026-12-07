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
            if (kind == "wind" && d.Code is "ASCE 7-16" or "ASCE 7-10" && Wind(d, why) is { } wind)
            {
                list.Add((what + ", as SAP2000's own auto wind load", e => e.SetAutoWindAsce7(p.Name, wind), null));
                continue;
            }
            if (kind == "seismic" && d.Code == "ASCE 7-16" && Seismic(d, why) is { } seismic)
            {
                list.Add((what + ", as SAP2000's own auto seismic load", e => e.SetAutoSeismicAsce716(p.Name, seismic), null));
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
        d.Get(key) ?? LateralCodes.Find(d.Kind, d.Code)?.Params.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Default ?? "";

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
        Only("Ke", 1); Only("Iw", 1);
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
        // ASCE 7-10's record was saved only at SAP2000's defaults (sap-vars x007): any other value of its own is named.
        if (d.Code != "ASCE 7-16")
        {
            var dflt = SdbWindAsce7.Defaults(d.Code);
            if (Math.Abs(values.SpeedMph - dflt.SpeedMph) > 1e-9) why.Add($"wind speed {N(values.SpeedMph)} mph (its only save, x007, kept SAP2000's {N(dflt.SpeedMph)})");
            if (exposure != dflt.Exposure) why.Add($"exposure {exposure} (x007 kept {dflt.Exposure})");
            if (@case != dflt.Case || values.E1 != dflt.E1 || values.E2 != dflt.E2) why.Add($"case {@case} with e1 {N(values.E1)} and e2 {N(values.E2)} (x007 kept case 5, 0.15 and 0.15)");
            if (why.Count > 0) return null;
        }
        return values;
    }

    /// <summary>ASCE 7-16 seismic in SAP2000's words, or null with each value no save has shown named. The saves (sap-cmd2
    /// D04, D06, sap-vars x005, x006) all keep SAP2000's program-calculated period, which the Engine's Approximate (SAP2000's
    /// Approx) and User period are not.</summary>
    static SdbAsce716? Seismic(LateralDef d, List<string> why)
    {
        var c = SdbAsce716.Captured;
        var period = Value(d, "Period");
        why.Add($"the period {period} (SAP2000's {(period.Equals("User", StringComparison.OrdinalIgnoreCase) ? "User" : "Approx")}; every save kept its Prog Calc)");
        var dir = Value(d, "Dir").Replace(" ", "");
        if (!dir.Equals(c.Dir, StringComparison.OrdinalIgnoreCase)) why.Add($"direction {dir} (the saves had {c.Dir})");
        void Only(string key, double saved) { if (Number(d, key) is not { } v || Math.Abs(v - saved) > 1e-9) why.Add($"{key} {Value(d, key)} (the saves had {N(saved)})"); }
        Only("Ecc", c.PercentEcc); Only("R", c.R); Only("Omega", c.Omega); Only("Cd", c.Cd); Only("I", c.I); Only("TL", c.TL);
        if (!Value(d, "SiteClass").Equals(c.SiteClass, StringComparison.OrdinalIgnoreCase)) why.Add($"site class {Value(d, "SiteClass")} (the saves had {c.SiteClass})");
        foreach (var key in new[] { "SDS", "SD1", "TopStory", "BottomStory" }) if (Value(d, key).Length > 0) why.Add($"{key} {Value(d, key)} (the saves kept SAP2000's own)");
        if (!Value(d, "CuCap").Equals("Yes", StringComparison.OrdinalIgnoreCase)) why.Add($"CuCap {Value(d, "CuCap")}");
        return null;
    }
}
