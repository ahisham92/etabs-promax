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

    /// <summary>The copy of a SAFE 20.1 file whose slabs and walls have one thickness in place of their layers.</summary>
    public static string NoLayersCopy(string path) => Path.Combine(Path.GetDirectoryName(path) ?? "", $"{Path.GetFileNameWithoutExtension(path)} (no layers){Path.GetExtension(path)}");

    /// <summary>
    /// Writes the program's file at <paramref name="path"/> to <paramref name="output"/> without the records that could stop the program
    /// opening it: slab panels, support lines, and the layers of SAFE 20.1's slabs and walls, whose record is ETABS 23.2's (2026-12-24).
    /// Returns the layered slabs and walls, or null, with nothing written, when it holds none of these.
    /// </summary>
    public static List<string>? WithoutGuesses(string path, string output)
    {
        var file = ProgramFile.Read(path);
        var layered = file.Program.StartsWith("SAFE", StringComparison.Ordinal) && file.Data.AsSpan().IndexOf("ShellPropertyLayer"u8) >= 0;
        if (!layered && !HoldsPanels(file)) return null;
        var records = ProgramModel.Open(file);
        var layers = layered && EdbEdits.IsSafe20File(records) ? EdbEdits.TakeSafe20LayersOut(records) : [];
        if (!EdbEdits.TakePanelsOut(records) && layers.Count == 0) return null;
        records.Write(output);
        return layers;
    }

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
            var at = s.Lines.FindIndex(l => l.Contains("MODELINGTYPE"));
            // The form's own line says a thickness and a plain slab type too, which ETABS's line of a layered property does not
            // (L10 to L12); without a material it gets its first layer's.
            var line = s.Lines[at];
            foreach (var key in new[] { "SLABTHICKNESS", "WALLTHICKNESS", "SLABTYPE" })
                if (line.IndexOf(key) is >= 0 and var k && k + 1 < line.Count && (key != "SLABTYPE" || E2kText.Unquote(line[k + 1]) == "Slab")) line.RemoveRange(k, 2);
            if (s.Material.Length == 0) line.InsertRange(2, ["MATERIAL", E2kText.Quote(layers[0]!.Material)]);
            s.Lines.InsertRange(at + 1, layers.Select(l => EdbEdits.LayerWords(l!)));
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
        if (LayersOf(sp, No) is not { } layers) return;
        var colour = 8421504; // Gray8Dark, the program's colour for a new definition
        if (MainRow(now, sp)?.GetValueOrDefault("Color") is { Length: > 0 } name)
        {
            if (EdbModel.ColourNames.FirstOrDefault(kv => kv.Value == name) is { Value: not null } c) colour = c.Key;
            else { No($"layered property {sp.Name} of colour {name}"); return; }
        }
        var (n, wall, material) = (sp.Name, sp.IsWall, sp.Material);
        var slabType = wall ? "Slab" : sp.Get("SLABTYPE") ?? "Slab"; // "Slab" for a wall: nothing more to set
        Do($"add layered {(wall ? "wall" : "slab")} property {n} ({layers.Count} layers)", e => { e.AddLayeredShellProperty(n, wall, material, colour, layers); LayeredRibs(sp)?.Invoke(e); if (slabType != "Slab") e.SetShellLayers(n, slabType, layers); e.SetShellPropertyModifiers(n, modifiers); });
    }

    /// <summary>The ribs a ribbed or waffle slab keeps under its layers (C RIB120 and N WAFM of GP8), as a slab of that type without layers has them; null for any other. The slab's own
    /// thickness between the ribs, which a layered slab's form does not show, stays as the file has it.</summary>
    static Action<EdbEdits>? LayeredRibs(ShellSection sp)
    {
        if (sp.IsWall || sp.Get("SLABTYPE") is not ("Ribbed" or "Waffle")) return null;
        var (n, type, ribs, waffle) = (sp.Name, sp.Get("SLABTYPE")!, sp.Get("SLABTYPE") == "Ribbed" ? RibsOf(sp) : null, sp.Get("SLABTYPE") == "Waffle" ? WaffleRibsOf(sp) : null);
        return ribs is null && waffle is null ? null : e => e.SetSlabForm(n, type, "ShellThin", e.PlateUnderLayers(n, ribs?.OverallDepth ?? waffle!.OverallDepth), ribs, waffle);
    }

    /// <summary>A layered property's layers from its lines, or null when they cannot be written, which <paramref name="No"/> says. One the file
    /// has (<paramref name="changed"/>) keeps its notional size, which SectionChangePlan writes on its own.</summary>
    static List<EdbEdits.ShellLayer>? LayersOf(ShellSection sp, Action<string> No, bool changed = false)
    {
        var layers = new List<EdbEdits.ShellLayer>();
        foreach (var line in sp.Lines.Where(LayerLine))
        {
            if (EdbEdits.LayerFromWords(line, out var why) is not { } l) { No($"layered property {sp.Name}: {why}"); return null; }
            layers.Add(l);
        }
        if (layers.Count == 0) { No($"layered property {sp.Name} without its layers (give it at least one)"); return null; }
        if (sp.Material.Length == 0) { No($"layered property {sp.Name} without its MATERIAL"); return null; }
        if (sp.Lines.SelectMany(l => l.Where((_, i) => i % 2 == 0)).FirstOrDefault(k => !LayeredKeys.Contains(k) && !(changed && k == NotionalWord) && k != RigidZoneWord) is { } other) { No($"layered property {sp.Name} with {other}"); return null; }
        return layers;
    }

    static readonly HashSet<string> LayeredKeys = ["OVERALLDEPTH", "SLABTHICKNESS", "SLABRIBWIDTHTOP", "SLABRIBWIDTHBOTTOM", "SLABRIBSPACING", "SLABRIBPARALLELTOAXIS", "SLABRIBSPACING1", "SLABRIBSPACING2", "SLABTYPE", "PROPTYPE", "MATERIAL", "MODELINGTYPE", "LAYERMATERIAL", "LAYERNAME", "LAYERDIST", "LAYERTHICK", "LAYERMODELINGTYPE", "LAYERNUMINTPOINTS",
        "LAYERMATANG", "LAYERMATS11", "LAYERMATS22", "LAYERMATS12", .. AreaModifierKeys];
}
