using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// Assign > Shell > Reinforcement for Wall Hinge as the Engine keeps it: the row of ETABS's table "Area Assignments - Wall Hinge
/// Reinforcement", with the Additional Individual Bars, which that table leaves out, in one field (material, distance, area; the
/// bars parted by |). The .e2k has them as AREAWALLHINGEREINF lines (WH1, WH2 and WH4 of ETABS 23.2, 2027-01-02).
/// </summary>
public static class WallHingeBars
{
    public const string Table = "Area Assignments - Wall Hinge Reinforcement", Uniform = "Uniform Ratio", Layout = "Specified Rebar Layout", Added = "AddedBars";

    static readonly string[] UniformFields = ["VertRebar", "VertRebarMat", "HorizRebar", "HorizRebarMat"];
    static readonly string[] SpandrelFields = ["FlexBarSizeT", "FlexNumBarsT", "CoverToCenterT", "FlexBarSizeB", "FlexNumBarsB", "CoverToCenterB", "ShearBarSizeSpand", "ShearBarSpacingSpand"];

    /// <summary>The .e2k's word of each field, in ETABS's order, a line for each group.</summary>
    static readonly (string Word, string Field, bool Text)[][] Lines =
    [
        [("REBARMATFLEXURE", "RebarMatFlex", true), ("REBARMATSHEAR", "RebarMatShear", true), ("CLEARCOVER", "ClearCover", false), ("STARTZONESIZE", "StartZoneSize", false), ("ENDZONESIZE", "EndZoneSize", false)],
        [("FLEXSBARSIZE", "FlexBarSizeS", true), ("FLEXSNUMBARS", "FlexNumBarsS", false), ("FLEXCBARSIZE", "FlexBarSizeC", true), ("FLEXCSPACING", "FlexBarSpacingC", false), ("FLEXEBARSIZE", "FlexBarSizeE", true), ("FLEXENUMBARS", "FlexNumBarsE", false)],
        [("SHEARSBARSIZE", "ShearBarSizeS", true), ("SHEARSSPACING", "ShearBarSpacingS", false), ("SHEARSCONFINED", "ShearRebarConfinedS", true), ("SHEARCBARSIZE", "ShearBarSizeC", true), ("SHEARCSPACING", "ShearBarSpacingC", false),
            ("SHEARCCONFINED", "ShearRebarConfinedC", true), ("SHEAREBARSIZE", "ShearBarSizeE", true), ("SHEARESPACING", "ShearBarSpacingE", false), ("SHEARECONFINED", "ShearRebarConfinedE", true)],
    ];
    static readonly (string Word, string Field)[] UniformWords = [("VERTREBARRATIO", "VertRebar"), ("HORZREBARRATIO", "HorizRebar"), ("REBARMATFLEXURE", "VertRebarMat"), ("REBARMATSHEAR", "HorizRebarMat")];

    /// <summary>The fields an option has; what another option left in the row means nothing. Empty for From Current Design.</summary>
    public static Dictionary<string, string> Meaning(IReadOnlyDictionary<string, string>? row)
    {
        var o = new Dictionary<string, string>(StringComparer.Ordinal);
        var option = row?.GetValueOrDefault("ReinfOption") ?? "";
        var (uniform, layout) = (option.StartsWith("Uniform", StringComparison.OrdinalIgnoreCase), option.StartsWith("Specified", StringComparison.OrdinalIgnoreCase));
        if (!uniform && !layout) return o;
        o["ReinfOption"] = uniform ? Uniform : Layout;
        string V(string k) => (row!.GetValueOrDefault(k) ?? "").Trim();
        if (layout) o["WallDesignType"] = V("WallDesignType").StartsWith("Spandrel", StringComparison.OrdinalIgnoreCase) ? "Spandrel" : "Pier";
        var pier = Lines.SelectMany(l => l).Select(f => f.Field);
        foreach (var k in uniform ? UniformFields : o["WallDesignType"] == "Pier" ? pier : ["RebarMatFlex", "RebarMatShear", .. SpandrelFields])
            o[k] = k.StartsWith("ShearRebarConfined", StringComparison.Ordinal) ? V(k).StartsWith("Y", StringComparison.OrdinalIgnoreCase) ? "Yes" : "No"
                : !k.Contains("Mat", StringComparison.Ordinal) && !k.Contains("BarSize", StringComparison.Ordinal) && E2kText.TryNumber(V(k), out var n) ? E2kText.Number(n) : V(k);
        if (layout && Join(Split(V(Added))) is { Length: > 0 } more) o[Added] = more;
        return o;
    }

    public static string Join(IEnumerable<(string Material, double Distance, double Area)> bars) => string.Join("|", bars.Select(b => $"{b.Material};{E2kText.Number(b.Distance)};{E2kText.Number(b.Area)}"));

    public static IEnumerable<(string Material, double Distance, double Area)> Split(string? text) =>
        (text ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).Select(t => t.Split(';')).Where(p => p.Length >= 3)
            .Select(p => (string.Join(";", p[..^2]).Trim(), E2kText.TryNumber(p[^2].Trim(), out var d) ? d : 0, E2kText.TryNumber(p[^1].Trim(), out var a) ? a : 0));

    /// <summary>A wall's AREAWALLHINGEREINF lines as ETABS writes them. A spandrel's words are in no file seen, so its row is left to be named.</summary>
    public static IEnumerable<string> Text(AreaAssign a)
    {
        var row = Meaning(a.Tables?.GetValueOrDefault(Table)?.FirstOrDefault());
        var head = $"  AREAWALLHINGEREINF  {E2kText.Quote(a.Label)}  {E2kText.Quote(a.Story)}  ";
        string Q(string k) => E2kText.Quote(row[k]);
        if (row.Count == 0 || row.GetValueOrDefault("WallDesignType") == "Spandrel") yield break;
        if (row["ReinfOption"] == Uniform)
        {
            yield return $"{head}WALLHINGEREINFTYPE \"UNIFORMREBARPERCENT\"  VERTREBARRATIO {row["VertRebar"]} HORZREBARRATIO {row["HorizRebar"]} REBARMATFLEXURE {Q("VertRebarMat")}  REBARMATSHEAR {Q("HorizRebarMat")}";
            yield break;
        }
        yield return $"{head}WALLHINGEREINFTYPE \"SPECIFIEDREBARLAYOUT\"  WALLDESIGNTYPE \"Pier\"";
        foreach (var line in Lines) yield return head + string.Join("  ", line.Select(f => $"{f.Word} {(f.Text ? Q(f.Field) : row[f.Field])}"));
        foreach (var b in Split(row.GetValueOrDefault(Added))) yield return $"{head}ADDREBARMAT {E2kText.Quote(b.Material)}  ADDREBARDIST {E2kText.Number(b.Distance)}  ADDREBARAREA {E2kText.Number(b.Area)}";
    }

    /// <summary>One AREAWALLHINGEREINF line's words put into the wall's row; false for a word none of ETABS's saves shows (a spandrel's).</summary>
    public static bool Take(AreaAssign a, IReadOnlyList<string> words)
    {
        var row = a.Tables?.GetValueOrDefault(Table)?.FirstOrDefault() is { } had ? new Dictionary<string, string>(had, StringComparer.Ordinal) : [];
        var said = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i + 1 < words.Count; i += 2) said[words[i]] = E2kText.Unquote(words[i + 1]);
        if (said.Remove("WALLHINGEREINFTYPE", out var type))
        {
            if (type == "CURRENTDESIGN") return said.Count == 0;
            if (type is not ("UNIFORMREBARPERCENT" or "SPECIFIEDREBARLAYOUT")) return false;
            row["ReinfOption"] = type == "UNIFORMREBARPERCENT" ? Uniform : Layout;
        }
        if (said.Remove("WALLDESIGNTYPE", out var wall)) { if (wall != "Pier") return false; row["WallDesignType"] = wall; }
        if (said.Remove("ADDREBARMAT", out var material))
        {
            said.Remove("ADDREBARDIST", out var distance); said.Remove("ADDREBARAREA", out var area);
            row[Added] = string.Join("|", new[] { row.GetValueOrDefault(Added), $"{material};{distance ?? "0"};{area ?? "0"}" }.Where(t => t is { Length: > 0 }));
        }
        var fields = row.GetValueOrDefault("ReinfOption") == Uniform ? UniformWords : Lines.SelectMany(l => l).Select(f => (f.Word, f.Field));
        foreach (var (word, field) in fields) if (said.Remove(word, out var v)) row[field] = v;
        if (said.Count > 0) return false;
        if (row.Count > 0) AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [Table] = [row] });
        return true;
    }
}
