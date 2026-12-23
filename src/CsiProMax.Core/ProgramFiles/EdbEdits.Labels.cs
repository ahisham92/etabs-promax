using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Labels changed in ETABS 23.2's own file (relabel_objects, Edit > Auto Relabel All, 2026-12-05).</summary>
public sealed partial class EdbEdits
{
    /// <summary>Renames frame labels (the bays in section 3's line lists 1-4: columns, beams, braces, null lines) and area
    /// labels (lists 6-8: walls, floors, openings), all at once, so labels may swap. A label is the bay's name: every
    /// story's frame or area on that bay takes it. Each list must hold each label once afterwards.</summary>
    public void RenameLabels(IReadOnlyDictionary<string, string> lines, IReadOnlyDictionary<string, string> areas)
    {
        var lists = Model.Section(BaysSection).Items ?? throw NoTemplate("the bay lists");
        void Rename(int[] which, IReadOnlyDictionary<string, string> map, string what)
        {
            if (map.Count == 0) return;
            var bays = which.Where(i => i < lists.Count && lists[i].Items is not null).SelectMany(i => lists[i].Items!.Select(b => (List: i, Bay: b))).ToList();
            var found = bays.Where(b => map.ContainsKey(b.Bay.Items![1].Text)).ToList();
            var missing = map.Keys.Except(found.Select(b => b.Bay.Items![1].Text)).ToList();
            if (missing.Count > 0) throw new InvalidDataException($"The model has no {what} labelled {string.Join(", ", missing.Take(5))}.");
            foreach (var (_, bay) in found) SetText(bay.Items![1], map[bay.Items[1].Text]);
            foreach (var g in bays.GroupBy(b => b.List))
                if (g.GroupBy(b => b.Bay.Items![1].Text).FirstOrDefault(x => x.Count() > 1) is { } twice)
                    throw Refused($"{what} label {twice.Key} on two bays after the relabel");
        }
        Rename([1, 2, 3, 4], lines, "frame");
        Rename(IsSafe20 ? [5, 6, 7] : [6, 7, 8], areas, "area"); // SAFE 20.1 keeps walls, floors and openings one list earlier
        Changed();
    }
}
