using CsiProMax.E2k;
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
    /// <summary>The section's bars by name are the ones its rebar line gives by area: the longitudinal and tie bars' own areas,
    /// and a corner bar that is the longitudinal one. A tie the model has no bar size for (a new column's, on a model of
    /// US bars) keeps the text's table from naming any of them, so the areas are compared here.</summary>
    static bool ColumnBarsSaid(StructuralModel m, string section, List<Dictionary<string, string>> rows)
    {
        if (rows is not [var row] || DefineTables.Rebar(m, section) is not { } said || row.Keys.Any(k => !DefineTables.ColumnBarSizeFields.Contains(k))) return false;
        bool Said(string bar, string word) => DefineTables.RebarArea(m, bar) is { } area && E2kText.TryNumber(area, out var a)
            && E2kText.TryNumber(said.GetValueOrDefault(word), out var b) && Math.Abs(a - b) <= 1e-9 * Math.Abs(a);
        return (row.GetValueOrDefault("BarSizeLong") is not { } bar || Said(bar, "LONGBARAREA")) && (row.GetValueOrDefault("BarSizeConf") is not { } tie || Said(tie, "CONFINEBARAREA"))
            && (row.GetValueOrDefault("BarSizeCorn") is not { } corner || corner == row.GetValueOrDefault("BarSizeLong"));
    }

    static void ColumnBarPlan(StructuralModel was, StructuralModel now, EdbModel.ObjectNames names, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var f in now.FrameSections)
        {
            var sizes = DefineTables.BarSizes(f);
            if (sizes.Count == 0) continue;
            var old = was.FrameSections.Find(w => w.Name == f.Name) is { } w ? DefineTables.BarSizes(w) : new Dictionary<string, string>();
            if (old.Count == sizes.Count && old.All(kv => sizes.GetValueOrDefault(kv.Key) == kv.Value)) continue;
            // The bars the file's own section has already: nothing to write.
            if (names.ColumnBars.GetValueOrDefault(f.Name) is { } held && sizes.All(kv => Array.IndexOf(DefineTables.ColumnBarSizeFields, kv.Key) is var at and >= 0 && held[at] == kv.Value)) continue;
            var (name, given) = (f.Name, new Dictionary<string, string>(sizes));
            Do($"section {name}: bar sizes {string.Join(", ", given.Select(kv => kv.Key + " " + kv.Value))}", e => e.SetColumnBarSizes(name, given));
        }
    }
}
