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

    /// <summary>Gives frames that share a label (a bay) a new one on the same two plan points, reaching down as many stories, as
    /// a story deleted or inserted past some of them needs (Ahmed's fault hunt, 2026-12-23). ETABS gives a column it stretches a new
    /// label too (S02: C3 became C199); and parts the label past a deleted story (ST2D, ST3D: C10 became C10 and C11).</summary>
    public void SplitLabel(IReadOnlyList<string> unique, string label)
    {
        var records = unique.Select(FindFrame).ToList();
        var of = records.Select(f => (List: (int)f.Items![8].Number, Bay: (int)f.Items[FBay].Number)).Distinct().ToList();
        if (of.Count != 1) throw Refused($"label {label} for frames of {of.Count} labels");
        var bays = Model.Section(BaysSection).Items!.ElementAtOrDefault(of[0].List)?.Items;
        if (bays?.ElementAtOrDefault(of[0].Bay - 1) is not { } bay || !Is(bay, "LineBay", 1)) throw NoTemplate($"the line of frame {unique[0]}");
        if (new[] { 1, 2, 3, 4 }.Any(i => Model.Section(BaysSection).Items!.ElementAtOrDefault(i)?.Items?.Any(b => b.Items![1].Text == label) == true)) throw Refused($"a second line labelled {label}");
        var fresh = Fresh(bay);
        SetText(fresh.Items![1], label);
        bays.Add(fresh);
        foreach (var f in records) f.Items![FBay].Number = bays.Count;
        Changed();
    }
}
