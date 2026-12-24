using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A frame auto select list's sizes (Define > Frame Sections > Auto Select List), which the program's text has no line for:
/// read from its record on opening, so the form shows them, and written back where the form changed them (single-change test
/// on Ehab's RC-PN, 2026-12-23). The record keeps the places of the sizes from 1, their number and the starting size
/// (EdbEdits.AutoSelect.cs, ETABS's own FP1).
/// </summary>
public static partial class EdbSave
{
    const string AutoSelectTable = "Auto Select";

    static List<string> AutoSizes(FrameSection s) =>
        s.Shape == AutoSelectTable && s.Tables?.GetValueOrDefault(AutoSelectTable) is { } rows
            ? [.. rows.Select(r => r.GetValueOrDefault("IncludedSec") ?? "").Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)] : [];

    static string? AutoStart(FrameSection s) => s.Tables?.GetValueOrDefault(AutoSelectTable)?.Select(r => r.GetValueOrDefault("StartSect")).FirstOrDefault(n => !string.IsNullOrEmpty(n));

    /// <summary>Puts each list's sizes and start on the model read from the file.</summary>
    public static void TakeAutoSelect(StructuralModel model, ProgramModel records)
    {
        foreach (var s in model.FrameSections.Where(s => s.Shape == AutoSelectTable && s.Tables?.ContainsKey(AutoSelectTable) != true))
            if (EdbEdits.AutoSelectOf(records, s.Name) is { Sizes.Count: > 0 } held)
                (s.Tables ??= new(StringComparer.OrdinalIgnoreCase))[AutoSelectTable] =
                    [.. held.Sizes.Select((size, i) => i == 0 && held.Start is { } start ? new Dictionary<string, string> { ["StartSect"] = start, ["IncludedSec"] = size } : new Dictionary<string, string> { ["IncludedSec"] = size })];
    }

    /// <summary>The program's text names a list's sizes too (AUTOSECTION, eight a line): sizes the form changed go on those lines, or the
    /// file read back differed from the Engine's own text (RC-PN's A-LatCol, 2026-12-23). Lines something else changed stay as they are.</summary>
    static void AutoSelectLines(StructuralModel before, StructuralModel target)
    {
        static bool Its(string line, string name) => E2kText.Tokenize(line) is { Count: > 2 } t && t[0] == "AUTOSECTION" && E2kText.Unquote(t[1]) == name;
        static List<string> Named(StructuralModel m, string name) =>
            [.. m.Passthrough.SelectMany(p => p.Lines).Where(l => Its(l, name)).SelectMany(l => E2kText.Tokenize(l).Skip(2).Select(E2kText.Unquote))];
        foreach (var s in target.FrameSections)
        {
            if (AutoSizes(s) is not { Count: > 0 } sizes) continue;
            var said = Named(target, s.Name);
            if (said.Count == 0 && Named(before, s.Name).Count == 0)
            {
                // A new list, or a section made one: its lines, as the file read back has them (2026-12-24).
                var lists = target.Passthrough.Find(p => p.Heading == "AUTO SELECT SECTION LISTS");
                if (lists is null) target.Passthrough.Add(lists = new RawSection { Heading = "AUTO SELECT SECTION LISTS", After = "FRAME SECTIONS" });
                lists.Lines.AddRange(sizes.Chunk(8).Select(some => $"  AUTOSECTION {E2kText.Quote(s.Name)} {string.Join(" ", some.Select(E2kText.Quote))}"));
                continue;
            }
            if (said.Count == 0 || said.SequenceEqual(sizes) || !said.SequenceEqual(Named(before, s.Name))) continue;
            var block = target.Passthrough.First(p => p.Lines.Exists(l => Its(l, s.Name)));
            var at = block.Lines.FindIndex(l => Its(l, s.Name));
            block.Lines.RemoveAll(l => Its(l, s.Name));
            block.Lines.InsertRange(at, sizes.Chunk(8).Select(some => $"  AUTOSECTION {E2kText.Quote(s.Name)} {string.Join(" ", some.Select(E2kText.Quote))}"));
        }
    }

    static void AutoSelectPlan(StructuralModel target, ProgramFile file, List<(string What, Action<EdbEdits> Step)> plan, List<string> edits, List<string> refused)
    {
        ProgramModel? opened = null;
        foreach (var s in target.FrameSections)
        {
            if (AutoSizes(s) is not { Count: > 0 } sizes) continue;
            opened ??= ProgramModel.Open(file);
            // A list that is new in this save has no record to change: the section's own step says so.
            if (EdbEdits.AutoSelectOf(opened, s.Name) is not { } held || held.Sizes.SequenceEqual(sizes) && (AutoStart(s) ?? held.Start) == held.Start) continue;
            if (sizes.FirstOrDefault(n => !target.FrameSections.Exists(x => x.Name == n)) is { } gone) { refused.Add($"auto select list {s.Name}: there is no frame section {gone}"); continue; }
            var (name, start) = (s.Name, AutoStart(s));
            var what = $"frame section {name}: {sizes.Count} sizes in its auto select list{NotProvenMark}";
            plan.Add((what, e => e.SetAutoSelectSizes(name, sizes, start)));
            edits.Add(what);
        }
    }

    static IEnumerable<string> AutoSelectDifferences(StructuralModel target, byte[] written)
    {
        ProgramModel? back = null;
        foreach (var s in target.FrameSections)
        {
            if (AutoSizes(s) is not { Count: > 0 } sizes) continue;
            back ??= ProgramModel.Open(ProgramFile.Read(written));
            if (EdbEdits.AutoSelectOf(back, s.Name) is not { } held || !held.Sizes.SequenceEqual(sizes)) yield return $"auto select list {s.Name}: the file's sizes are not the Engine's";
        }
    }

    /// <summary>A list's rows without what AutoSelectPlan writes, for the check of rows the file has no place for.</summary>
    static Dictionary<string, List<Dictionary<string, string>>>? WithoutAutoSelect(FrameSection s, Dictionary<string, List<Dictionary<string, string>>>? tables)
    {
        if (s.Shape != AutoSelectTable || tables?.GetValueOrDefault(AutoSelectTable) is not { } rows) return tables;
        var left = rows.Select(r => r.Where(kv => kv.Value.Length > 0 && kv.Key is not ("IncludedSec" or "StartSect") && !(kv.Key == "DesignType" && kv.Value == (s.Get("AUTOSELECTDESIGNTYPE") ?? "Steel")))
            .ToDictionary(kv => kv.Key, kv => kv.Value)).Where(r => r.Count > 0).ToList();
        var copy = new Dictionary<string, List<Dictionary<string, string>>>(tables, StringComparer.OrdinalIgnoreCase);
        if (left.Count == 0) copy.Remove(AutoSelectTable); else copy[AutoSelectTable] = left;
        return copy.Count > 0 ? copy : null;
    }
}
