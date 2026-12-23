using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    /// <summary>Plans a slab, deck or wall property changed to a type the steps of <see cref="SlabPropertyChanges"/> do not cover:
    /// a stiff, mat, footing, ribbed or waffle slab, any change of a deck, and layers put on or taken off (2026-12-23).
    /// True when the change is one of these, written or refused by name.</summary>
    static bool ShellReshape(ShellSection old, ShellSection sp, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        var (kind, n) = (sp.Get("PROPTYPE"), sp.Name);
        if (old.Get("PROPTYPE") != kind) return false;
        // The notional size is a step of its own (SectionChangePlan).
        string[] apart = [NotionalWord, RigidZoneWord, .. AreaModifierKeys];
        var (from, to) = (WithoutKeys(old.Lines, apart), WithoutKeys(sp.Lines, apart));
        if (from == to && kind != "Deck") return false; // the modifiers alone
        void Rest(string what)
        {
            if (sp.Material is { Length: > 0 } material && material != old.Material) Do($"{what} material {material}", e => e.SetSectionMaterial(n, material, frame: false));
            var mods = AreaModifiers(sp.Lines);
            if (!mods.SequenceEqual(AreaModifiers(old.Lines))) Do($"{what} modifiers", e => e.SetShellPropertyModifiers(n, mods));
        }
        if (kind == "Deck")
        {
            if (from == to) { Rest($"deck property {n}"); return true; }
            if (EdbEdits.DeckTypeCode(sp.Get("DECKTYPE")) == 0) return false;
            var deck = DeckOf(sp);
            Do($"deck property {n} changed ({sp.Get("DECKTYPE")})", e => e.SetDeckForm(n, deck));
            Rest($"deck property {n}");
            return true;
        }
        if (kind is not ("Slab" or "Wall") || IsWallAutoSelect(sp) || IsWallAutoSelect(old)) return false;
        var slabType = kind == "Slab" ? sp.Get("SLABTYPE") ?? "Slab" : null;
        if (Layered(sp))
        {
            if (LayersOf(sp, No, changed: true) is not { } layers) return true;
            Do($"{kind.ToLowerInvariant()} property {n} of {layers.Count} layers", e => { LayeredRibs(sp)?.Invoke(e); e.SetShellLayers(n, slabType, layers); });
            Rest($"{kind.ToLowerInvariant()} property {n}");
            return true;
        }
        if (sp.Get("MODELINGTYPE") is not ("ShellThin" or "ShellThick" or "Membrane") || sp.Thickness is not { } t) return false;
        var modeling = sp.Get("MODELINGTYPE")!;
        if (kind == "Wall")
        {
            if (!Layered(old)) return false;
            Do($"wall property {n} made {modeling}, {N(t)}", e => e.SetWallUnlayered(n, modeling, t));
            Rest($"wall property {n}");
            return true;
        }
        var was = old.Get("SLABTYPE") ?? "Slab";
        if (!Layered(old) && was is not ("Ribbed" or "Waffle") && (slabType is "Slab" or "Drop" || slabType == was)) return false;
        EdbEdits.Ribs? ribs = null;
        var waffle = slabType == "Waffle" ? WaffleRibsOf(sp) : null;
        if (slabType == "Ribbed" && (ribs = RibsOf(sp)) is null || slabType == "Waffle" && waffle is null) { No($"slab property {n} ({slabType} without its ribs)"); return true; }
        var oneWay = sp.Get("ONEWAYLOADDIST") == "Yes";
        Do($"slab property {n} slab type {slabType}, {modeling}, {N(t)}", e => { e.SetSlabForm(n, slabType!, modeling, t, ribs, waffle); e.SetSlabOneWay(n, oneWay); });
        Rest($"slab property {n}");
        return true;
    }

    /// <summary>A ribbed slab's ribs from its line, or null when one is missing.</summary>
    static EdbEdits.Ribs? RibsOf(ShellSection sp) =>
        sp.Number("OVERALLDEPTH") is { } depth && sp.Number("SLABRIBWIDTHTOP") is { } top && sp.Number("SLABRIBWIDTHBOTTOM") is { } bottom
            && sp.Number("SLABRIBSPACING") is { } spacing && sp.Number("SLABRIBPARALLELTOAXIS") is { } axis ? new(depth, top, bottom, spacing, (int)axis) : null;

    /// <summary>A diaphragm the file has made rigid or semi-rigid.</summary>
    static void DiaphragmTypePlan(StructuralModel was, StructuralModel now, List<string> lineDiffs, ICollection<string> takenLines, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var d in now.Diaphragms)
        {
            if (was.Diaphragms.Find(x => x.Name == d.Name) is not { } old || old.Type == d.Type || d.Type is not ("RIGID" or "SEMIRIGID") || !old.Extra.SequenceEqual(d.Extra)) continue;
            var (name, semi) = (d.Name, d.Type == "SEMIRIGID");
            Do($"diaphragm {name} made {(semi ? "semi-rigid" : "rigid")}", e => e.SetDiaphragmType(name, semi));
            foreach (var line in lineDiffs.Where(l => l.Contains($": DIAPHRAGM {E2kText.Quote(name)} ", StringComparison.Ordinal))) takenLines.Add(line);
        }
    }
}
