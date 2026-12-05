using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Layered slab and wall properties in the .EDB (samples defs-L L10-L12, ETABS 23.2, 2026-12-05). The Engine holds a
/// layered property as its SHELLPROP line (MODELINGTYPE "Layered") with one line per layer, as ETABS's own .e2k gives
/// them, or as the rows of "Slab/Wall Property Definitions - Layers" beside the line; rows are turned into the lines
/// first (in the model's units, as every definition row the Engine keeps), so the written file reads back as the lines.
/// </summary>
public static partial class EdbSave
{
    static readonly (string Main, string Layers)[] LayeredTables =
        [("Slab Property Definitions", "Slab Property Definitions - Layers"), ("Wall Property Definitions - Specified", "Wall Property Definitions - Layers")];

    static bool Layered(ShellSection s) => s.Get("MODELINGTYPE") == "Layered" && (s.Get("PROPTYPE") is "Slab" or "Wall");
    static bool LayerLine(List<string> line) => line.Contains("LAYERNAME");

    static List<Dictionary<string, string>> LayerRows(StructuralModel m, ShellSection s) =>
        (m.DefinitionTables?.FirstOrDefault(t => t.Key.Equals(LayeredTables[s.IsWall ? 1 : 0].Layers, StringComparison.OrdinalIgnoreCase)).Value ?? [])
            .Where(r => r.GetValueOrDefault("Name") == s.Name).ToList();

    static Dictionary<string, string>? MainRow(StructuralModel m, ShellSection s) =>
        m.DefinitionTables?.FirstOrDefault(t => t.Key.Equals(LayeredTables[s.IsWall ? 1 : 0].Main, StringComparison.OrdinalIgnoreCase)).Value?.FirstOrDefault(r => r.GetValueOrDefault("Name") == s.Name);

    /// <summary>A layer from one row, or why not.</summary>
    static EdbEdits.ShellLayer? LayerOfRow(Dictionary<string, string> r, out string? why)
    {
        double Num(string k, double none) => (r.GetValueOrDefault(k) ?? "") is { Length: > 0 } v ? (E2kText.TryNumber(v, out var x) ? x : double.NaN) : none;
        return EdbEdits.Layer(r.GetValueOrDefault("LayerName") ?? "", r.GetValueOrDefault("Material") ?? "", Num("Distance", 0), Num("Thickness", double.NaN),
            r.GetValueOrDefault("ModelType") ?? "", r.GetValueOrDefault("NumIntPts") ?? "", Num("MatAng", 0), r.GetValueOrDefault("Behavior") is { Length: > 0 } b ? b : "Directional",
            r.GetValueOrDefault("S11") ?? "", r.GetValueOrDefault("S22") ?? "", r.GetValueOrDefault("S12") ?? "", out why);
    }

    /// <summary>A layered property the Engine holds only as layer rows gets its layer lines from them (a row that is not
    /// proven is left as a row, and refused as one).</summary>
    static void LayerLines(StructuralModel m)
    {
        foreach (var s in m.ShellSections.Where(s => Layered(s) && !s.Lines.Any(LayerLine)))
        {
            var layers = LayerRows(m, s).Select(r => LayerOfRow(r, out _)).ToList();
            if (layers.Count == 0 || layers.Any(l => l is null)) continue;
            var at = s.Lines.FindIndex(l => l.Contains("MODELINGTYPE")) + 1;
            s.Lines.InsertRange(at, layers.Select(l => EdbEdits.LayerWords(l!)));
        }
    }

    /// <summary>The layered properties whose rows the text lines say in full, so the rows are no loss: every layer row is
    /// a layer line, and the main row says Layered in the line's material (its thickness ETABS itself drops, README-L10).</summary>
    static HashSet<string> RowLayered(StructuralModel m)
    {
        var said = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in m.ShellSections.Where(Layered))
        {
            var lines = s.Lines.Where(LayerLine).Select(l => EdbEdits.LayerFromWords(l, out _)).ToList();
            var rows = LayerRows(m, s).Select(r => LayerOfRow(r, out _)).ToList();
            if (lines.Any(l => l is null) || rows.Any(r => r is null) || !rows.All(r => lines.Contains(r))) continue;
            if (MainRow(m, s) is { } main && (main.GetValueOrDefault("ModelType") != "Layered" || main.GetValueOrDefault("Material") is { Length: > 0 } mat && mat != s.Material)) continue;
            said.Add(s.Name);
        }
        return said;
    }

    /// <summary>Plans a new layered slab or wall property: its layers from its lines, its colour from its row (a colour
    /// name the program's tables showed) or the program's grey for a new definition, its modifiers from its lines.</summary>
    static void LayeredPlan(StructuralModel now, ShellSection sp, List<double> modifiers, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        var layers = new List<EdbEdits.ShellLayer>();
        foreach (var line in sp.Lines.Where(LayerLine))
        {
            if (EdbEdits.LayerFromWords(line, out var why) is not { } l) { No($"layered property {sp.Name}: {why}"); return; }
            layers.Add(l);
        }
        if (layers.Count == 0) { No($"layered property {sp.Name} without its layers"); return; }
        if (sp.Material.Length == 0) { No($"layered property {sp.Name} without its MATERIAL"); return; }
        if (sp.Lines.SelectMany(l => l.Where((_, i) => i % 2 == 0)).FirstOrDefault(k => !LayeredKeys.Contains(k)) is { } other) { No($"layered property {sp.Name} with {other}"); return; }
        var colour = 8421504; // Gray8Dark, the program's colour for a new definition
        if (MainRow(now, sp)?.GetValueOrDefault("Color") is { Length: > 0 } name)
        {
            if (EdbModel.ColourNames.FirstOrDefault(kv => kv.Value == name) is { Value: not null } c) colour = c.Key;
            else { No($"layered property {sp.Name} of colour {name}"); return; }
        }
        var (n, wall, material) = (sp.Name, sp.IsWall, sp.Material);
        Do($"add layered {(wall ? "wall" : "slab")} property {n} ({layers.Count} layers)", e => { e.AddLayeredShellProperty(n, wall, material, colour, layers); e.SetShellPropertyModifiers(n, modifiers); });
    }

    static readonly HashSet<string> LayeredKeys = ["PROPTYPE", "MATERIAL", "MODELINGTYPE", "LAYERMATERIAL", "LAYERNAME", "LAYERDIST", "LAYERTHICK", "LAYERMODELINGTYPE", "LAYERNUMINTPOINTS",
        "LAYERMATANG", "LAYERMATS11", "LAYERMATS22", "LAYERMATS12", .. AreaModifierKeys];
}
