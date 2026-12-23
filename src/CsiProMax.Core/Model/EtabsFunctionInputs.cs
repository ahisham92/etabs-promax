using CsiProMax.Lateral;
using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// The row of ETABS's own function table for a function given to the Engine by its code and inputs, or by its wave, so ETABS
/// opens it in the code's or the type's own form and not as "User Defined" points (coordinator 2026-12-23, from the form check
/// FC-E2-R: all 15 spectra and all time histories opened as points).
/// </summary>
public static class EtabsFunctionInputs
{
    /// <summary>The code's table and values, and the factor from the Engine's curve to ETABS's own (its two Indian forms give Z Sa/g and
    /// Z/2 I/R Sa/g, the Engine's inputs Sa/g). Null when ETABS has no form of this very code, or when an input was given that its
    /// form works out itself (SDS and SD1 of ASCE 7-16; S, TB, TC, TD of Eurocode 8): one code or value never stands in for another.</summary>
    public static (string Table, Dictionary<string, string> Values, double Factor)? OfCode(string codeName, IReadOnlyDictionary<string, string> given)
    {
        const string rs = "Functions - Response Spectrum - ";
        var name = codeName.Trim();
        var all = new Dictionary<string, string>(given, StringComparer.OrdinalIgnoreCase);
        if (LateralLoads.NtcCodes.FirstOrDefault(x => x.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } ntc)
        {
            var v = LateralLoads.NtcInputs.ToDictionary(x => x.Key, x => all.GetValueOrDefault(x.Key) is { Length: > 0 } g ? g : x.Value, StringComparer.Ordinal);
            v["Source"] = "User Specified";
            return (rs + ntc.Replace("NTC ", "NTC"), v, 1);
        }
        if (LateralCodes.Find(LateralCodes.Seismic, name) is not { } code) return null;
        string W(string k) => all.GetValueOrDefault(k) is { Length: > 0 } g ? g : code.Params.FirstOrDefault(p => p.Key.Equals(k, StringComparison.OrdinalIgnoreCase))?.Default ?? "";
        double? N(string k) => E2kText.TryNumber(W(k), out var x) ? x : null;
        bool Has(params string[] keys) => keys.Any(k => all.GetValueOrDefault(k) is { Length: > 0 });
        static string T(double x) => Math.Round(x, 9).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        switch (code.Name)
        {
            case "ASCE 7-16" or "ASCE 7-10" or "ASCE 7-05" or "KBC 2016":
            {
                if (Has("SDS", "SD1") || N("Ss") is not { } ss || N("S1") is not { } s1) return null;
                var site = W("SiteClass");
                var (fa, fv) = LateralLoads.SiteFactors(code.Name, site, ss, s1, N("Fa"), N("Fv"));
                var v = new Dictionary<string, string> { ["Ss"] = T(ss), ["S1"] = T(s1), ["SiteClass"] = site, ["Fa"] = T(fa), ["Fv"] = T(fv) };
                if (code.Name == "KBC 2016")
                {
                    // ETABS's form has no long period; its curve turns at 5 s.
                    if (N("TL") != 5) return null;
                    v["SiteClass"] = "S" + site;
                    v["Depth"] = ">= 20 m";
                    return (rs + "Korean KBC 2016", v, 1);
                }
                v["TL"] = W("TL");
                if (code.Name != "ASCE 7-16") v["SsAndS1From"] = "User Specified";
                return (rs + code.Name.Replace(" ", ""), v, 1);
            }
            case "UBC 97":
            {
                var points = LateralLoads.UbcCoefficients(W("SoilType"), N("Z") ?? 0.4, N("Na") ?? 1, N("Nv") ?? 1, N("Ca"), N("Cv"));
                return (rs + "UBC 97", new() { ["Ca"] = T(points.Ca), ["Cv"] = T(points.Cv) }, 1);
            }
            case "Eurocode 8 2004":
                if (Has("S", "TB", "TC", "TD") || N("Beta") != 0.2 || N("ag") is not { } ag || N("GammaI") is not { } gamma) return null;
                return (rs + "Eurocode8-2004", new() { ["Country"] = "CEN Default", ["Direction"] = "Horizontal", ["Ag"] = T(ag * gamma), ["SpecType"] = W("SpectrumType"), ["GroundType"] = W("Ground"), ["q"] = W("q") }, 1);
            case "IS 1893:2002":
                return N("Z") is { } z2 ? (rs + "IS1893 2002", new() { ["Z"] = T(z2), ["SoilType"] = W("Soil") }, z2) : null;
            case "IS 1893:2016":
            {
                if (N("Z") is not { } z || N("I") is not { } i || N("R") is not > 0 || z switch { 0.10 => "II", 0.16 => "III", 0.24 => "IV", 0.36 => "V", _ => null } is not { } zone) return null;
                return (rs + "IS1893 2016", new() { ["Zone"] = zone, ["I"] = T(i), ["SoilType"] = W("Soil"), ["R"] = W("R") }, z / 2 * i / N("R")!.Value);
            }
            case "NBCC 2005" or "NBCC 2010" or "NBCC 2015" or "NBCC 2020":
            {
                // The Engine's inputs are the design values S(T), with the site in them: site class C, whose coefficients are 1, keeps them.
                var v = new Dictionary<string, string> { ["Sa02"] = W("Sa02"), ["Sa05"] = W("Sa05"), ["Sa1"] = W("Sa10"), ["Sa2"] = W("Sa20") };
                var year = code.Name[^4..];
                if (year is "2015" or "2020") (v["Sa5"], v["Sa10"]) = (W("Sa50"), W("Sa100"));
                if (year != "2020") (v["SiteClass"], v["PGA"]) = ("C", "0.5");
                if (year is "2005" or "2010") (v["Fa"], v["Fv"]) = ("1", "1");
                if (year == "2015") foreach (var f in new[] { "F02", "F05", "F1", "F2", "F5", "F10" }) v[f] = "1";
                return (rs + "NBCC" + year, v, 1);
            }
            default: return null;
        }
    }

    /// <summary>The time history table and values of a wave of define_function, or null for one ETABS's form does not have: part of a
    /// cycle, or less than 8 steps a cycle ("Value cannot be less than 8", ETABS 23.2, 2026-12-05).</summary>
    public static (string Table, Dictionary<string, string> Values)? OfWave(string type, double period, double cycles, double amplitude, int steps, double rampTime, double? maxTime)
    {
        static string T(double x) => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        const string th = "Functions - Time History - ";
        if (type != "ramp" && (cycles < 1 || cycles != Math.Floor(cycles))) return null;
        return type switch
        {
            "sine" or "cosine" when steps >= 8 => (th + (type == "sine" ? "Sine" : "Cosine"), new() { ["Period"] = T(period), ["StepsPerCyc"] = T(steps), ["NumCycles"] = T(cycles), ["Amplitude"] = T(amplitude) }),
            "ramp" when maxTime is { } max => (th + "Ramp", new() { ["RampTime"] = T(rampTime), ["Amplitude"] = T(amplitude), ["MaxTime"] = T(max) }),
            "sawtooth" => (th + "Sawtooth", new() { ["Period"] = T(period), ["RampTime"] = T(rampTime), ["NumCycles"] = T(cycles), ["Amplitude"] = T(amplitude) }),
            "triangular" => (th + "Triangular", new() { ["Period"] = T(period), ["NumCycles"] = T(cycles), ["Amplitude"] = T(amplitude) }),
            "periodic" => (th + "User Periodic", new() { ["NumCycles"] = T(cycles) }),
            _ => null,
        };
    }
}
