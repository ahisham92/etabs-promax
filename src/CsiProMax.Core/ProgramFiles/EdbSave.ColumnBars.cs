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

    /// <summary>Each concrete column section's longitudinal, corner and confinement bar by name, from the file's
    /// properties section (EdbEdits.ColumnBars.cs: the bar's place in Define > Reinforcing Bar Sizes, from 1).</summary>
    internal static Dictionary<string, string?[]> ColumnBarNames(Value properties)
    {
        var bars = properties.Field("Rebars")?.Items ?? [];
        var found = new Dictionary<string, string?[]>(StringComparer.Ordinal);
        foreach (var x in properties.Field("FrameSections")?.Items ?? [])
            if (x.Field("Name")?.Text is { } section && x.Field("Concrete") is { Class: "ConcreteProperties", Items: { Count: > 22 } c } && c[3].Number == 1)
                found.TryAdd(section, [.. Enumerable.Range(17, 3).Select(i => c[i].Number is > 0 and var n && n <= bars.Count ? bars[(int)n - 1].Field("Name")?.Text : null)]);
        return found;
    }

    /// <summary>
    /// Puts the file's own bar sizes by name on the model's concrete columns. The text the model is read from has the bars'
    /// areas only, so a bar picked by name (CPM20 beside a "20" of nearly the same area, or a corner bar of its own) was gone
    /// when the file was opened again (define_frame_rebar sizes on Model-A 061520, SAFE 22.7, 2026-12-23).
    /// </summary>
    public static void TakeColumnBars(StructuralModel model, Dictionary<string, string?[]> bars)
    {
        foreach (var s in model.FrameSections)
        {
            if (!bars.TryGetValue(s.Name, out var held) || DefineTables.Rebar(model, s.Name) is not { } said || said.GetValueOrDefault("TYPE") != "Column") continue;
            var row = new Dictionary<string, string>(StringComparer.Ordinal);
            bool Its(int k, string bar) => k == 1 || DefineTables.RebarArea(model, bar) is { } own && E2kText.TryNumber(own, out var a)
                && E2kText.TryNumber(said.GetValueOrDefault(k == 0 ? "LONGBARAREA" : "CONFINEBARAREA"), out var b) && Math.Abs(a - b) <= 1e-6 * Math.Abs(a);
            for (var k = 0; k < held.Length; k++)
                // Bars round a circle have no corner bar (Ahmed's run copy, D1000, 2026-12-05). A bar whose area is not the
                // section's (a new column's 10 mm tie in a model of US bars) is not its bar: the section keeps the area alone.
                if (held[k] is { Length: > 0 } bar && Its(k == 1 && bar == held[0] ? 0 : k, bar) && !(k == 1 && said.GetValueOrDefault("PATTERN")?.StartsWith("C-", StringComparison.Ordinal) == true)) row[DefineTables.ColumnBarSizeFields[k]] = bar;
            if (row.Count > 0) (s.Tables ??= new(StringComparer.OrdinalIgnoreCase))[DefineTables.ColumnReinforcing] = [row];
        }
    }

    /// <summary>Each bar the Engine's columns name that the written file holds under another name.</summary>
    static IEnumerable<string> ColumnBarDifferences(Dictionary<string, string?[]> file, StructuralModel target) =>
        from s in target.FrameSections
        where file.ContainsKey(s.Name)
        from kv in DefineTables.BarSizes(s)
        let held = Array.IndexOf(DefineTables.ColumnBarSizeFields, kv.Key) is var at and >= 0 ? file[s.Name][at] : null
        where held is not null && held != kv.Value
        select $"section {s.Name}: {kv.Key} is {held} in the file, {kv.Value} in the Engine";

    /// <summary>The same, from the file's records.</summary>
    public static void TakeColumnBars(StructuralModel model, ProgramModel records) => TakeColumnBars(model, ColumnBarNames(records.Section(2)));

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
