using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Lateral;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The Engine's code load on a pattern (set_lateral_load, <see cref="LateralDef"/>) as the line ETABS's own .EDB reads
/// back to (SEISMIC "pattern" "code" ...), so that EdbSave writes ETABS's own automatic lateral load record and ETABS
/// works the loads out itself when it analyses (Ahmed 2026-12-04: the writer keeps the definition; house rule: results
/// come from the program). The Engine's story forces (the pattern's joint loads) are its own preview of them and are
/// not written.
/// </summary>
public static class EdbAutoLoads
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The line, or the reason there is none yet (<paramref name="why"/>).</summary>
    public static string? Line(StructuralModel m, LoadPattern p, out string why)
    {
        why = "";
        if (p.Auto is not { } def) { why = "it has no code load"; return null; }
        var code = LateralCodes.Find(def.Kind, def.Code);
        if (code is null) { why = $"the {def.Kind.ToLowerInvariant()} code {def.Code} is not one the Engine has"; return null; }
        string Text(string key) => def.Get(key) ?? code.Params.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Default ?? "";
        if (m.Stories.Count < 2) { why = "the model has no stories above its base"; return null; }
        var top = Text("TopStory") is { Length: > 0 } t ? t : m.Stories[^1].Name;
        var bottom = Text("BottomStory") is { Length: > 0 } b ? b : m.Stories[0].Name;
        if (code.Kind == LateralCodes.Wind) return Wind(p, code, Text, top, bottom, out why);
        var dir = Text("Dir").ToUpperInvariant().Replace(" ", "");
        if (dir is not ("X" or "Y" or "X+ECC" or "Y+ECC" or "X-ECC" or "Y-ECC")) { why = $"the direction {Text("Dir")}"; return null; }
        var head = new List<string> { "SEISMIC", E2kText.Quote(p.Name) };
        var tail = new List<string> { "DIR", E2kText.Quote(dir) };
        if (dir.Contains("ECC", StringComparison.Ordinal)) tail.AddRange(["ECC", E2kText.Number(Number(Text("Ecc")) ?? 0.05)]);
        tail.AddRange(["TOPSTORY", E2kText.Quote(top), "BOTTOMSTORY", E2kText.Quote(bottom)]);

        // User Coefficient is ETABS's own code: C and K as given.
        if (code.Family == "user-coefficient")
        {
            if (Number(Text("C")) is not { } c || Number(Text("K")) is not { } k) { why = "C and K must be numbers"; return null; }
            return E2kText.Line([.. head, E2kText.Quote("User Coefficient"), .. tail, "SHEARCOEFF", E2kText.Number(c), "HEIGHTEXPONENT", E2kText.Number(k)]);
        }
        // Any other code: ETABS's User Coefficient with the coefficient and height exponent the Engine worked out for it
        // (V / W and k), so ETABS gives the same base shear over its own weight, spread the same way.
        if (def.Error is { } error) { why = $"its forces could not be worked out ({error})"; return null; }
        if (!def.Results.TryGetValue("V", out var v) || !def.Results.TryGetValue("W", out var w) || w <= 0 || !def.Results.TryGetValue("k", out var exponent))
        { why = $"{code.Name} gives no base shear coefficient"; return null; }
        return E2kText.Line([.. head, E2kText.Quote("User Coefficient"), .. tail, "SHEARCOEFF", E2kText.Number(v / w), "HEIGHTEXPONENT", E2kText.Number(exponent)]);
    }

    /// <summary>A wind code ETABS has, exposure from the diaphragms at the Engine's angle (a WINDEXPOSURE line after the
    /// WIND line): ASCE 7-05 to 7-22 (speed in mph, the field's unit in any model units, request 11 L07), Eurocode 1 2005
    /// and IS 875. The Engine's own exposure width has no place: ETABS works the widths out from the diaphragms.</summary>
    static string? Wind(LoadPattern p, LateralCode code, Func<string, string> text, string top, string bottom, out string why)
    {
        why = "";
        if (text("Width").Length > 0) { why = "an exposure width of the Engine's own; ETABS takes the widths from the diaphragms"; return null; }
        var speed = Number(text("Speed")) ?? 0;
        var (cpw, cpl) = (Number(text("Cpw")) ?? 0.8, Number(text("Cpl")) ?? 0.5);
        var angle = Number(text("Angle")) ?? 0;
        var head = new List<string> { "WIND", E2kText.Quote(p.Name) };
        var stories = new[] { "TOPSTORY", E2kText.Quote(top), "BOTTOMSTORY", E2kText.Quote(bottom) };
        var cps = new[] { "WINDWARDCP", E2kText.Number(cpw), "LEEWARDCP", E2kText.Number(cpl) };
        string N(string key, double fallback) => E2kText.Number(Number(text(key)) ?? fallback);
        List<string> words;
        switch (code.Family)
        {
            case "asce7-wind" when code.Name is "ASCE 7-22" or "ASCE 7-16" or "ASCE 7-10" or "ASCE 7-05":
                var mph = text("SpeedUnit") switch { "m/s" => speed / 0.44704, "km/h" => speed / 1.609344, _ => speed };
                var etabs = code.Name == "ASCE 7-05" ? "ASCE 7-05" : code.Name;
                var c = text("ASCECase") is "5" or "" ? "ALL" : text("ASCECase");
                words = [.. head, E2kText.Quote(etabs), "EXPOSUREFROM", E2kText.Quote("DIAPHRAGMS"), .. cps, .. stories, "SPEED", E2kText.Number(mph), "EXPOSURE", E2kText.Quote(text("Exposure"))];
                if (code.Name == "ASCE 7-05") words.AddRange(["I", N("Iw", 1)]);
                if (code.Name is "ASCE 7-16" or "ASCE 7-22") words.AddRange(["KE", N("Ke", 1)]);
                words.AddRange(["KZT", N("Kzt", 1), "GUSTFACTOR", N("G", 0.85), "KD", N("Kd", 0.85), "CASE", c, "E1", N("ASCEe1", 0.15), "E2", N("ASCEe2", 0.15)]);
                break;
            case "ec1-wind" when code.Name == "Eurocode 1 2005":
                if (text("SpeedUnit") is { Length: > 0 } u && u != "m/s") { why = $"a speed in {u}"; return null; }
                words = [.. head, E2kText.Quote("EUROCODE1 2005"), "EXPOSUREFROM", E2kText.Quote("DIAPHRAGMS"), .. cps, .. stories, "VB", E2kText.Number(speed), "TERRAIN", E2kText.Quote(text("Terrain")),
                    "ORO", N("Co", 1), "CSCD", N("CsCd", 1), "RHO", N("Rho", 1.25)];
                break;
            case "is875-wind":
                if (text("SpeedUnit") is { Length: > 0 } iu && iu != "m/s") { why = $"a speed in {iu}"; return null; }
                if (Number(text("k4")) is { } k4 && k4 != 1) { why = "k4 other than 1, which ETABS's IS 875 has no place for"; return null; }
                words = [.. head, E2kText.Quote(code.Name == "IS 875:2015" ? "Indian IS 875:2015" : "Indian IS875:1987"), "EXPOSUREFROM", E2kText.Quote("DIAPHRAGMS"), .. cps, .. stories,
                    "VB", E2kText.Number(speed), "TERRAIN", E2kText.Quote(text("Category")), "K1", N("k1", 1), "K3", N("k3", 1)];
                break;
            default:
                why = $"the wind code {code.Name}, which ETABS 23.2 does not list as its own";
                return null;
        }
        return E2kText.Line(words) + "\n" + E2kText.Line(["WINDEXPOSURE", E2kText.Quote(p.Name), E2kText.Quote("SET"), E2kText.Quote("1"), "ANGLE", E2kText.Number(angle)]);
    }

    static double? Number(string text) => double.TryParse(text, NumberStyles.Float, Inv, out var v) ? v : null;
}
