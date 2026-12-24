using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>
/// A slab, deck, wall or diaphragm the file has, changed to another type of its kind (2026-12-23: 52 of 74 such single changes
/// were refused). The record stays where it is, so everything that uses it follows, and its name, GUID, colour, notes and
/// modifiers stay. The values are ETABS 23.2's own: GP5a and GP5b of results/GAPS are the same definitions before and after ETABS changed each of
/// them (stiff, mat, footing, ribbed, waffle and membrane slabs, a ribbed slab made plain, the three deck types, a wall, both
/// diaphragm types). ETABS changed the fields set here and the colour, which stays as it was here. A slab made through the
/// program's tables keeps membrane and bending thickness 0 (00-base's Slab1, H11's ribbed slab), and still does after.
/// SAFE 20.1 has the same fields at the same places in its format 8 (RC-PN's own ribbed fields 28 to 33 and deck record), and
/// no save of SAFE shows a change, so there it is said as not proven. Its format 8 has shown no layer record, so layers stay refused.
/// </summary>
public sealed partial class EdbEdits
{
    static int SlabTypeCode(string type) => type switch { "Slab" => 0, "Drop" => 1, "Stiff" => 2, "Ribbed" => 3, "Waffle" => 4, "Mat" => 5, "Footing" => 6, _ => throw Refused($"slab type {type}") };

    static int ModelingCode(string modeling) => modeling switch { "ShellThin" => 1, "ShellThick" => 2, "Membrane" => 3, _ => throw Refused($"modelling type {modeling}; a section of one thickness is ShellThin, ShellThick or Membrane") };

    /// <summary>Gives a slab property another slab type, modelling type, thickness or ribs.</summary>
    public void SetSlabForm(string name, string slabType, string modeling, double thickness, Ribs? ribs, WaffleRibs? waffle)
    {
        var p = SlabRecord(name);
        if (p.Items![4].Number != 1) throw Refused($"another slab type for {name}");
        if (!(thickness > 0)) throw Refused($"a thickness of {N(thickness)}");
        var (type, model) = (SlabTypeCode(slabType), ModelingCode(modeling));
        if ((type == 3) != (ribs is not null) || (type == WaffleSlab) != (waffle is not null)) throw Refused($"a {slabType.ToLowerInvariant()} slab with ribs that are not its own");
        if (ribs is { } r && (r.ParallelTo is not (1 or 2) || r.OverallDepth <= thickness || r.WidthTop <= 0 || r.WidthBottom <= 0 || r.Spacing <= r.WidthTop)
            || waffle is { } w && (w.OverallDepth <= thickness || w.WidthTop <= 0 || w.WidthBottom <= 0 || w.Spacing1 <= w.WidthTop || w.Spacing2 <= w.WidthTop)) throw Refused("ribs that do not fit the slab");
        var (f, kind) = (p.Items, p.Field("Deck")!.Items![19]);
        var fromTables = p.Field("MembraneThickness")!.Double == 0 && p.Field("BendingThickness")!.Double == 0;
        kind.Number = type;
        f[6].Number = model;
        ClearLayers(p);
        var depth = ribs?.OverallDepth ?? waffle?.OverallDepth ?? thickness;
        if (!fromTables) foreach (var field in new[] { "MembraneThickness", "BendingThickness" }) SetDouble(p.Field(field)!, depth);
        SetDouble(p.Field("SlabThickness")!, depth);
        if (ribs is not null) foreach (var (k, x) in new[] { (28, thickness), (29, ribs.Spacing), (31, ribs.WidthTop), (32, ribs.WidthBottom) }) SetDouble(f[k], x);
        if (ribs is not null) f[33].Number = ribs.ParallelTo;
        if (waffle is not null) foreach (var (k, x) in new[] { (28, thickness), (29, waffle.Spacing1), (30, waffle.Spacing2), (31, waffle.WidthTop), (32, waffle.WidthBottom) }) SetDouble(f[k], x);
        NotProven($"slab property {name} changed to {slabType}, {modeling}");
        Changed();
    }

    /// <summary>Gives a deck property another type or other values, as a new deck of that type has them (AddDeckOfType).</summary>
    public void SetDeckForm(string name, DeckOfType v)
    {
        var shells = Model.Section(PropertiesSection).Field("Shells")?.Items ?? throw NoTemplate("the slab and wall property list");
        var p = shells.FirstOrDefault(s => s.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no deck property {name}.");
        if (!Is(p, "ShellProperty", 10) && !(IsSafe20 && Is(p, "ShellProperty", 8)) || p.Items![4].Number != 2 || p.Field("Deck") is not { Items: { Count: > 18 } }) throw Refused($"deck {name}, which is not of the proven format");
        PutDeck(p, name, v);
        // The slab depth is its membrane and bending thickness too, unless the deck was made through the tables (0). An unfilled
        // deck has its sheet's thickness there, and the sheet's material as the property's own (C DECKU of GP5b).
        var unfilled = DeckTypeCode(v.Type) == 2;
        foreach (var field in new[] { "MembraneThickness", "BendingThickness" })
            if (p.Field(field)!.Double != 0) SetDouble(p.Field(field)!, unfilled ? v.ShearThickness!.Value : v.SlabDepth!.Value);
        if (unfilled) p.Items![ShellPropertyMaterial].Number = p.Field("Deck")!.Items![5].Number;
        NotProven($"deck property {name} changed");
        Changed();
    }

    /// <summary>Gives a slab or wall property layers: modelling type 6, no membrane or bending thickness, and the layer records
    /// (L10 to L12). One that is there keeps its type, ribs, membrane and bending thickness, as ETABS's own table left them on eight slabs and a wall (GP8). <paramref name="slabType"/> is null for a wall.</summary>
    public void SetShellLayers(string name, string? slabType, IReadOnlyList<ShellLayer> layers)
    {
        var p = SlabRecord(name);
        // SAFE 20.1's record (format 8) has the same 50 bytes where ETABS 23.2's has the count and the layers: written there, not proven.
        if (!Is(p, "ShellProperty", 10) && !(IsSafe20 && Is(p, "ShellProperty", 8))) throw Refused($"layers on {name}: no save of this format shows how it keeps them");
        if (p.Items![4].Number != (slabType is null ? 3 : 1)) throw Refused($"layers on {name}, which is another kind of property");
        if (layers.Count == 0) throw Refused($"layered property {name} without layers");
        var records = LayerRecords(layers);
        if (slabType is not null)
        {
            p.Field("Deck")!.Items![19].Number = SlabTypeCode(slabType);
            p.Items[5].Number = 0;
        }
        p.Items[6].Number = LayeredModel;
        p.Field("LayerCount")!.Number = layers.Count;
        p.Field("Layers")!.Items = records;
        NotProven($"layers of {(slabType is null ? "wall" : "slab")} property {name} changed");
        Changed();
    }

    /// <summary>A layered wall made one of a single thickness again.</summary>
    public void SetWallUnlayered(string name, string modeling, double thickness)
    {
        var p = SlabRecord(name);
        ClearLayers(p);
        SetWallModeling(name, modeling);
        SetWallThickness(name, thickness);
        NotProvenInEtabs($"wall property {name} changed from layers to one thickness");
    }

    /// <summary>A diaphragm made rigid or semi-rigid: the one field ETABS changed (C DIA1 and C DIA2 of GP5b).</summary>
    public void SetDiaphragmType(string name, bool semiRigid)
    {
        var d = Model.Section(1).Items![DiaphragmList].Items?.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no diaphragm {name}.");
        if (!Is(d, "Diaphragm", 1)) throw NoTemplate("a diaphragm of format 1");
        d.Field("SemiRigid")!.Number = semiRigid ? 1 : 0;
        Changed();
    }

    /// <summary>The thickness between the ribs a slab's record holds, or half the overall depth where that is not less than the depth.</summary>
    internal double PlateUnderLayers(string name, double depth) => SlabRecord(name).Items![28].Double is var t && t > 0 && t < depth ? t : depth / 2;

    /// <summary>A wall's automatic rigid zone: the last value of its time dependent record (C RZN and C RZY of GP8).</summary>
    public void SetWallRigidZone(string name, bool on)
    {
        var p = SlabRecord(name);
        if (p.Items![4].Number != 3 || p.Field("TimeDependent")?.Items is not { Count: 5 } t) throw NoTemplate($"the automatic rigid zone of {name}");
        t[4].Number = on ? 1 : 0;
        NotProven($"wall property {name}: automatic rigid zone {(on ? "Yes" : "No")}");
        Changed();
    }

    /// <summary>Takes the layers off every slab and wall of a SAFE 20.1 file: each is Shell-Thin again, of the thickness its record kept.
    /// The names of those that had any.</summary>
    internal static List<string> TakeSafe20LayersOut(ProgramModel model)
    {
        var gone = new List<string>();
        foreach (var p in model.Section(PropertiesSection).Field("Shells")?.Items ?? [])
            if (Is(p, "ShellProperty", 8) && p.Field("LayerCount") is { Number: not 0 })
            {
                ClearLayers(p);
                p.Items![6].Number = 1;
                gone.Add(p.Field("Name")!.Text);
            }
        return gone;
    }

    static void ClearLayers(Value p)
    {
        if (p.Field("LayerCount") is not { Number: not 0 } count) return;
        count.Number = 0;
        p.Field("Layers")!.Items = null;
    }
}
