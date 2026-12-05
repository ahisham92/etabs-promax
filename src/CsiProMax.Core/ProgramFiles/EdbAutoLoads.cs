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
        if (code.Kind == LateralCodes.Wind) { why = $"the wind code {code.Name} is not written into the .EDB by the Engine yet"; return null; }
        if (m.Stories.Count < 2) { why = "the model has no stories above its base"; return null; }
        var top = Text("TopStory") is { Length: > 0 } t ? t : m.Stories[^1].Name;
        var bottom = Text("BottomStory") is { Length: > 0 } b ? b : m.Stories[0].Name;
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

    static double? Number(string text) => double.TryParse(text, NumberStyles.Float, Inv, out var v) ? v : null;
}
