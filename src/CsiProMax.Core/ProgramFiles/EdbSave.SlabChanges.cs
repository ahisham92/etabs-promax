using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    /// <summary>A plain or drop slab property the file has, changed in place: its thickness (every-button test 2026-12-06:
    /// CPM-S170 0.18 -> 0.19), its slab type between Slab and Drop (H12: the deck record's field 19, 0 and 1), its modelling
    /// type between ShellThin and ShellThick, its material, its one-way load
    /// distribution and its modifiers (define_shell_type on D600 and SLAB200, 0.4.115 every-option test, refused as "a
    /// change the Engine has no step for"). Each field is one ETABS 23.2's own saves showed: the thicknesses as a slab
    /// of that thickness has them (19 of series 2; a drop panel keeps every thickness the drop's, H12), the modelling type
    /// at field 6 (H13: 1 ShellThin, 2 ShellThick), the material and modifiers as on a new property. A change of property
    /// type (slab to wall), to a ribbed slab or to another modelling type is left to the read-back comparison, which names it.</summary>
    static void SlabPropertyChanges(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do, Action<string> No, bool safe20)
    {
        string[] changeable = ["MATERIAL", "MODELINGTYPE", "SLABTYPE", "SLABTHICKNESS", "ONEWAYLOADDIST", NotionalWord, .. AreaModifierKeys];
        foreach (var sp in now.ShellSections)
        {
            if (was.ShellSections.Find(w => w.Name == sp.Name) is { } had && ShellReshape(had, sp, Do, No)) continue;
            // A slab made a wall of one thickness (EdbEdits.SetSlabToWall, tonight's E2 CPM-S2W), then its material and
            // modifiers as for a slab.
            if (was.ShellSections.Find(w => w.Name == sp.Name) is { } slab && slab.Get("PROPTYPE") == "Slab" && sp.Get("PROPTYPE") == "Wall"
                && (slab.Get("SLABTYPE") is "Slab" or "Drop" or "Stiff" or "Mat" or "Footing" || !safe20 && slab.Get("SLABTYPE") is "Ribbed" or "Waffle") && (sp.Get("MODELINGTYPE") is "ShellThin" or "ShellThick" || !safe20 && sp.Get("MODELINGTYPE") == "Membrane") && sp.Number("WALLTHICKNESS") is { } wt && wt > 0
                && WithoutKeys(sp.Lines, ["PROPTYPE", "MATERIAL", "MODELINGTYPE", "WALLTHICKNESS", "NOTIONALUSERVALUE", .. AreaModifierKeys]).Length == 0 && sp.Get("NOTIONALUSERVALUE") == slab.Get("NOTIONALUSERVALUE"))
            {
                var (wn, wm) = (sp.Name, sp.Get("MODELINGTYPE")!);
                Do($"slab property {wn} made a wall ({wm}, {N(wt)})", e => e.SetSlabToWall(wn, wm, wt));
                if (sp.Material is { } wmat && wmat != slab.Material) Do($"wall property {wn} material {wmat}", e => e.SetSectionMaterial(wn, wmat, frame: false));
                var wmods = AreaModifiers(sp.Lines);
                if (!wmods.SequenceEqual(AreaModifiers(slab.Lines))) Do($"wall property {wn} modifiers", e => e.SetShellPropertyModifiers(wn, wmods));
                continue;
            }
            // A wall made a plain slab or drop panel again (EdbEdits.SetWallToSlab), then its type, one-way load
            // distribution, material and modifiers as for a slab.
            if (was.ShellSections.Find(w => w.Name == sp.Name) is { } wall && wall.Get("PROPTYPE") == "Wall" && sp.Get("PROPTYPE") == "Slab"
                && wall.Get("MODELINGTYPE") is "ShellThin" or "ShellThick" && sp.Get("SLABTYPE") is "Slab" or "Drop" && sp.Get("MODELINGTYPE") is "ShellThin" or "ShellThick"
                && sp.Number("SLABTHICKNESS") is { } st && st > 0
                && WithoutKeys(sp.Lines, ["PROPTYPE", "MATERIAL", "MODELINGTYPE", "SLABTYPE", "SLABTHICKNESS", "ONEWAYLOADDIST", "NOTIONALUSERVALUE", .. AreaModifierKeys]).Length == 0 && sp.Get("NOTIONALUSERVALUE") == wall.Get("NOTIONALUSERVALUE"))
            {
                var (sn, sm, stype) = (sp.Name, sp.Get("MODELINGTYPE")!, sp.Get("SLABTYPE")!);
                Do($"wall property {sn} made a slab ({sm}, {N(st)})", e => e.SetWallToSlab(sn, sm, st));
                if (stype == "Drop") Do($"slab property {sn} slab type Drop", e => e.SetSlabType(sn, "Drop"));
                if (sp.Get("ONEWAYLOADDIST") == "Yes") Do($"slab property {sn} one-way load distribution on", e => e.SetSlabOneWay(sn, true));
                if (sp.Material is { } smat && smat != wall.Material) Do($"slab property {sn} material {smat}", e => e.SetSectionMaterial(sn, smat, frame: false));
                var smods = AreaModifiers(sp.Lines);
                if (!smods.SequenceEqual(AreaModifiers(wall.Lines))) Do($"slab property {sn} modifiers", e => e.SetShellPropertyModifiers(sn, smods));
                continue;
            }
            // A wall that stays a wall: its thickness, modelling type, material and modifiers (Wall1 of Ahmed's Model-A 061520,
            // SAFE every-option rerun 2026-12-23: refused as "a change the Engine has no step for").
            if (was.ShellSections.Find(w => w.Name == sp.Name) is { } from && from.Get("PROPTYPE") == "Wall" && sp.Get("PROPTYPE") == "Wall"
                && from.Get("MODELINGTYPE") is "ShellThin" or "ShellThick" && sp.Get("MODELINGTYPE") is "ShellThin" or "ShellThick" or "Membrane"
                && from.Number("WALLTHICKNESS") is { } t1 && sp.Number("WALLTHICKNESS") is { } t2 && t2 > 0)
            {
                string[] keys = ["MATERIAL", "MODELINGTYPE", "WALLTHICKNESS", NotionalWord, RigidZoneWord, .. AreaModifierKeys];
                if (WithoutKeys(sp.Lines, keys) != WithoutKeys(from.Lines, keys)) continue;
                var pn = sp.Name;
                if (t2 != t1) Do($"wall property {pn} thickness {N(t2)}", e => e.SetWallThickness(pn, t2));
                if (sp.Get("MODELINGTYPE") is { } pm && pm != from.Get("MODELINGTYPE")) Do($"wall property {pn} modelling type {pm}", e => e.SetSlabModeling(pn, pm));
                if (sp.Material is { } pmat && pmat != from.Material) Do($"wall property {pn} material {pmat}", e => e.SetSectionMaterial(pn, pmat, frame: false));
                var pmods = AreaModifiers(sp.Lines);
                if (!pmods.SequenceEqual(AreaModifiers(from.Lines))) Do($"wall property {pn} modifiers", e => e.SetShellPropertyModifiers(pn, pmods));
                continue;
            }
            if (was.ShellSections.Find(w => w.Name == sp.Name) is not { } old || old.Get("PROPTYPE") != "Slab" || sp.Get("PROPTYPE") != "Slab") continue;
            if ((old.Get("SLABTYPE") is not ("Slab" or "Drop" or "Stiff" or "Mat" or "Footing") || sp.Get("SLABTYPE") is not ("Slab" or "Drop"))
                && !(old.Get("SLABTYPE") is "Stiff" or "Mat" or "Footing" && sp.Get("SLABTYPE") == old.Get("SLABTYPE"))) continue;
            if (old.Get("MODELINGTYPE") is not ("ShellThin" or "ShellThick" or "Membrane") || sp.Get("MODELINGTYPE") is not ("ShellThin" or "ShellThick" or "Membrane")) continue;
            if (WithoutKeys(sp.Lines, changeable) != WithoutKeys(old.Lines, changeable)) continue;
            if (sp.Number("SLABTHICKNESS") is not { } t || old.Number("SLABTHICKNESS") is not { } t0 || t <= 0) continue;
            var spn = sp.Name;
            // The type before the thickness: a stiff slab made a plain one gets its membrane and bending thickness first (SetSlabType).
            if (sp.Get("SLABTYPE") is { } slabType && slabType != old.Get("SLABTYPE"))
                Do($"slab property {spn} slab type {slabType}", e => e.SetSlabType(spn, slabType));
            if (t != t0) Do($"slab property {spn} thickness {N(t)}", e => e.SetSlabThickness(spn, t));
            if (sp.Get("MODELINGTYPE") is { } modeling && modeling != old.Get("MODELINGTYPE"))
                Do($"slab property {spn} modelling type {modeling}", e => e.SetSlabModeling(spn, modeling));
            var oneWay = sp.Get("ONEWAYLOADDIST") == "Yes";
            if (oneWay != (old.Get("ONEWAYLOADDIST") == "Yes")) Do($"slab property {spn} one-way load distribution {(oneWay ? "on" : "off")}", e => e.SetSlabOneWay(spn, oneWay));
            if (sp.Material is { } material && material != old.Material) Do($"slab property {spn} material {material}", e => e.SetSectionMaterial(spn, material, frame: false));
            var mods = AreaModifiers(sp.Lines);
            if (!mods.SequenceEqual(AreaModifiers(old.Lines))) Do($"slab property {spn} modifiers", e => e.SetShellPropertyModifiers(spn, mods));
        }
    }

    /// <summary>A property's text lines with the given keys and their values left out, to compare what else is there.</summary>
    static string WithoutKeys(List<List<string>> lines, IReadOnlyCollection<string> keys) =>
        string.Join("\n", lines.Select(l => string.Join(" ", l.Where((_, i) => !(keys.Contains(l[i]) || i > 0 && keys.Contains(l[i - 1]))))).Where(l => l.Length > 0));
}
