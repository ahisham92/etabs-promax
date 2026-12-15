using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    /// <summary>Labels of frames or areas every one of whose objects the save deletes while the Engine's model has a new
    /// object under the same label elsewhere (a floor deleted and another drawn, the label taken again as ETABS takes the
    /// lowest free one). The new bay is made under a stand-in label and takes its own once the deletes have run
    /// (EdbEdits.FreedLabels).</summary>
    static void FreedLabelSteps(StructuralModel was, StructuralModel now, List<(string What, Action<EdbEdits> Step)> plan, List<string> edits)
    {
        static IEnumerable<string> Freed(IEnumerable<(string Label, string Story)> before, IEnumerable<(string Label, string Story)> after)
        {
            var kept = after.ToHashSet();
            var reused = kept.Select(x => x.Label).ToHashSet(StringComparer.Ordinal);
            return before.GroupBy(x => x.Label, StringComparer.Ordinal).Where(g => reused.Contains(g.Key) && g.All(x => !kept.Contains(x))).Select(g => g.Key);
        }
        var freed = Freed(was.LineAssigns.Select(a => (a.Label, a.Story)), now.LineAssigns.Select(a => (a.Label, a.Story)))
            .Concat(Freed(was.AreaAssigns.Select(a => (a.Label, a.Story)), now.AreaAssigns.Select(a => (a.Label, a.Story)))).ToHashSet(StringComparer.Ordinal);
        if (freed.Count == 0) return;
        plan.Insert(0, ($"labels {string.Join(", ", freed.Order(StringComparer.Ordinal))} taken again after their deletes", e => e.FreedLater = freed));
        // After the object deletes, before the definition and story deletes that follow them.
        var what = $"new objects take the labels {string.Join(", ", freed.Order(StringComparer.Ordinal))} their deleted bays freed";
        plan.Add((what, e => { e.PutFreedLabels(); e.FreedLater = null; }));
        edits.Add(what);
    }
}
