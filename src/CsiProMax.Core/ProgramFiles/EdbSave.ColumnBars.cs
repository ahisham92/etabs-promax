using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A concrete column's bar sizes by name the Engine changed or gave a new section (define_frame_rebar sizes), written as
/// ETABS 23.2 keeps them (EdbEdits.SetColumnBarSizes), after the section's rebar and any new bar size. The bar areas the
/// text file says (LONGBARAREA, CONFINEBARAREA) are the bars' own (DefineTables.SetBarSizes), so the read-back of the
/// text and its Concrete Column Reinforcing row prove them; a corner bar other than the longitudinal one, which the text
/// cannot say, stays refused by name (ObjectTableRefusals). Every-option rerun 2026-12-15.
/// </summary>
public static partial class EdbSave
{
    static void ColumnBarPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var f in now.FrameSections)
        {
            var sizes = DefineTables.BarSizes(f);
            if (sizes.Count == 0) continue;
            var old = was.FrameSections.Find(w => w.Name == f.Name) is { } w ? DefineTables.BarSizes(w) : new Dictionary<string, string>();
            if (old.Count == sizes.Count && old.All(kv => sizes.GetValueOrDefault(kv.Key) == kv.Value)) continue;
            var (name, given) = (f.Name, new Dictionary<string, string>(sizes));
            Do($"section {name}: bar sizes {string.Join(", ", given.Select(kv => kv.Key + " " + kv.Value))}", e => e.SetColumnBarSizes(name, given));
        }
    }
}
