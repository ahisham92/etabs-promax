using System.Globalization;
using CsiProMax.E2k;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Layered slab and wall properties (Ahmed 2026-12-05, samples defs-L: L10 a layered slab, L11 the same with a layer
/// at 90 degrees, L12 a layered wall, each made through ETABS 23.2's own tables and saved). ETABS keeps a layered
/// property as the default new slab or wall (Slab1 or Wall1 of the default model, membrane and bending thickness 0)
/// with modelling type 6 and its layers in a list of ShellPropertyLayer records; nothing else of the record changes but
/// the name, GUID and colour. Only the layer options those saves showed are written: a Shell layer with 2 integration
/// points, a Membrane layer with 1, Directional behaviour, S11/S22/S12 Nonlinear or Inactive. Anything else is
/// refused by name.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>One layer, as the .e2k says it: the material by name, sizes in the file's units, the codes the file keeps
    /// (modelling type 1 Shell, 2 Membrane; behaviour 0 Directional; S11/S22/S12 0 Inactive, 1 Linear, 2 Nonlinear).</summary>
    public sealed record ShellLayer(string Name, string Material, double Distance, double Thickness, int ModelType, int Points, double Angle, int Behavior, int S11, int S22, int S12);

    const int LayeredModel = 6, LayerShell = 1, LayerMembrane = 2;

    /// <summary>The words of a layer's line after SHELLPROP and the name, in ETABS 23.2's order (L10-L12's .e2k): the
    /// distance and angle only when not 0, the modelling type only when not Shell, the integration points only when not 2.
    /// A code no save has shown is given as its number.</summary>
    public static List<string> LayerWords(ShellLayer l)
    {
        static string N(double v) => EdbModel.N(v);
        var w = new List<string> { "LAYERMATERIAL", E2kText.Quote(l.Material), "LAYERNAME", E2kText.Quote(l.Name) };
        if (l.Distance != 0) w.AddRange(["LAYERDIST", N(l.Distance)]);
        w.AddRange(["LAYERTHICK", N(l.Thickness)]);
        if (l.ModelType != LayerShell) w.AddRange(["LAYERMODELINGTYPE", E2kText.Quote(l.ModelType == LayerMembrane ? "Membrane" : l.ModelType.ToString(CultureInfo.InvariantCulture))]);
        if (l.Points != 2) w.AddRange(["LAYERNUMINTPOINTS", l.Points.ToString(CultureInfo.InvariantCulture)]);
        if (l.Angle != 0) w.AddRange(["LAYERMATANG", N(l.Angle)]);
        // Not seen in a save: the number the file holds, so nothing is lost and the writer refuses it.
        if (l.Behavior != 0) w.AddRange(["LAYERMATBEHAVIOR", l.Behavior.ToString(CultureInfo.InvariantCulture)]);
        // Linear is what the text leaves out (Z22 of NPZ, ETABS 23.2, 2026-12-31).
        foreach (var (word, code) in new[] { ("LAYERMATS11", l.S11), ("LAYERMATS22", l.S22), ("LAYERMATS12", l.S12) }) if (code != 1) w.AddRange([word, E2kText.Quote(SWord(code))]);
        return w;
    }

    static string SWord(int s) => s switch { 0 => "Inactive", 1 => "Linear", 2 => "Nonlinear", _ => s.ToString(CultureInfo.InvariantCulture) };

    /// <summary>A layer from its .e2k words (after SHELLPROP and the name), or why not: only what L10-L12 showed.</summary>
    public static ShellLayer? LayerFromWords(List<string> words, out string? why)
    {
        why = null;
        var v = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i + 1 < words.Count; i += 2) v[words[i]] = E2kText.Unquote(words[i + 1]);
        string[] known = ["LAYERMATERIAL", "LAYERNAME", "LAYERDIST", "LAYERTHICK", "LAYERMODELINGTYPE", "LAYERNUMINTPOINTS", "LAYERMATANG", "LAYERMATS11", "LAYERMATS22", "LAYERMATS12"];
        if (v.Keys.FirstOrDefault(k => !known.Contains(k)) is { } other) { why = $"the layer word {other}, which no save has shown yet"; return null; }
        double Num(string k, double none) => v.TryGetValue(k, out var s) ? (E2kText.TryNumber(s, out var x) ? x : double.NaN) : none;
        return Layer(v.GetValueOrDefault("LAYERNAME") ?? "", v.GetValueOrDefault("LAYERMATERIAL") ?? "", Num("LAYERDIST", 0), Num("LAYERTHICK", double.NaN),
            v.GetValueOrDefault("LAYERMODELINGTYPE") ?? "Shell", v.TryGetValue("LAYERNUMINTPOINTS", out var p) ? p : "2", Num("LAYERMATANG", 0), "Directional",
            v.GetValueOrDefault("LAYERMATS11") ?? "Linear", v.GetValueOrDefault("LAYERMATS22") ?? "Linear", v.GetValueOrDefault("LAYERMATS12") ?? "Linear", out why);
    }

    /// <summary>A layer from the words of ETABS's "Slab/Wall Property Definitions - Layers" rows (README-L10: Shell or
    /// Membrane, Directional, Nonlinear or Inactive), or why not.</summary>
    public static ShellLayer? Layer(string name, string material, double distance, double thickness, string model, string points, double angle, string behavior,
        string s11, string s22, string s12, out string? why)
    {
        why = null;
        var type = model switch { "Shell" => LayerShell, "Membrane" => LayerMembrane, _ => 0 };
        int.TryParse(points, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n);
        int S(string w) => w switch { "Nonlinear" => 2, "Linear" => 1, "Inactive" => 0, _ => -1 };
        if (name.Length == 0 || material.Length == 0) why = "a layer without its name or material";
        else if (!(thickness > 0) || double.IsNaN(distance) || double.IsNaN(angle)) why = $"layer {name} without a thickness above 0, or a distance or angle that is not a number";
        else if (type == 0) why = $"layer {name} of modelling type {model}; Shell and Membrane are proven";
        else if (n != (type == LayerShell ? 2 : 1)) why = $"layer {name} with {points} integration points; a Shell layer with 2 and a Membrane layer with 1 are proven";
        else if (behavior != "Directional") why = $"layer {name} of material behaviour {behavior}; Directional is proven";
        else if (S(s11) < 0 || S(s22) < 0 || S(s12) < 0) why = $"layer {name} with S11/S22/S12 {s11}/{s22}/{s12}; Linear, Nonlinear and Inactive are proven";
        return why is null ? new ShellLayer(name, material, distance, thickness, type, n, angle, 0, S(s11), S(s22), S(s12)) : null;
    }

    /// <summary>Adds a layered slab (<paramref name="wall"/> false) or wall property as ETABS 23.2 saved L10-L12: a copy of
    /// the file's slab or wall property still at ETABS's defaults (Shell-Thin, membrane and bending thickness 0, not
    /// one-way, a plain slab, no layers) in <paramref name="material"/>, given modelling type 6, the colour and the layers.</summary>
    public void AddLayeredShellProperty(string name, bool wall, string material, int colour, IReadOnlyList<ShellLayer> layers)
    {
        var shells = Model.Section(PropertiesSection).Field("Shells")?.Items ?? throw NoTemplate("the slab and wall property list");
        if (shells.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second slab, deck or wall property named {name}");
        if (layers.Count == 0) throw Refused($"layered property {name} without layers");
        var (shellMaterial, _) = MaterialOf(material);
        var sibling = shells.FirstOrDefault(s => Is(s, "ShellProperty", 10) && s.Items!.Count > 26 && s.Items[4].Number == (wall ? 3 : 1) && s.Items[ShellPropertyMaterial].Number == shellMaterial
            && s.Items[5].Number == 0 && s.Items[6].Number == 1 && s.Field("MembraneThickness")!.Double == 0 && s.Field("BendingThickness")!.Double == 0
            && s.Field("LayerCount")?.Number == 0 && s.Field("Layers") is { Items: null } && s.Field("Deck")?.Items is { Count: > 19 } d && d[19].Number == 0);
        // No such property in this material: any of the file's of one thickness, given the material (SetShellLayers clears the rest).
        if (sibling is null)
        {
            sibling = shells.FirstOrDefault(s => Is(s, "ShellProperty", 10) && s.Items![4].Number == (wall ? 3 : 1) && s.Items[6].Number is >= 1 and <= 3 && s.Field("AutoSelect")?.Number != 1 && s.Field("Deck")?.Items is { Count: > 19 } k && k[19].Number is not (3 or 4))
                ?? throw Refused($"layered {(wall ? "wall" : "slab")} {name}: the file has no {(wall ? "wall" : "slab")} property of one thickness to copy");
            var made = Fresh(sibling);
            SetText(made.Field("Name")!, name);
            made.Items![ShellPropertyMaterial].Number = shellMaterial;
            made.Field("Color")!.Number = colour;
            shells.Add(made);
            SetShellLayers(name, wall ? null : "Slab", layers);
            SetDouble(made.Field("MembraneThickness")!, 0); // as a new one of ETABS's form (L10 to L12)
            SetDouble(made.Field("BendingThickness")!, 0);
            return;
        }
        var copy = Fresh(sibling);
        SetText(copy.Field("Name")!, name);
        copy.Items![6].Number = LayeredModel;
        copy.Field("Color")!.Number = colour;
        copy.Field("LayerCount")!.Number = layers.Count;
        copy.Field("Layers")!.Items = LayerRecords(layers);
        shells.Add(copy);
        Changed();
    }

    /// <summary>The records of a property's layers, as L10 to L12 hold them.</summary>
    List<Value> LayerRecords(IReadOnlyList<ShellLayer> layers)
    {
        var list = new List<Value>();
        foreach (var l in layers)
        {
            var (m, _) = MaterialOf(l.Material);
            var r = Blank("ShellPropertyLayer", 4);
            var f = r.Items!;
            SetText(f[0], l.Name);
            SetDouble(f[1], l.Distance);
            SetDouble(f[2], l.Thickness);
            // The material's place stands before the angle and the type after the behaviour. L10 to L12 had their shell layer in the second material and their
            // membrane in the third, so the two read the same the other way round until Z22 and Z25 of NPZ (2026-12-31).
            f[3].Number = m;
            SetDouble(f[4], l.Angle);
            f[5].Number = l.Behavior;
            f[6].Number = l.ModelType;
            (f[7].Number, f[8].Number, f[9].Number, f[10].Number) = (l.S11, l.S22, l.S12, l.Points);
            // The same in every layer of L10-L12, whatever the layer.
            SetDouble(f[15], 0.1);
            f[18].Number = 2;
            f[19].Number = 1;
            list.Add(r);
        }
        return list;
    }
}
