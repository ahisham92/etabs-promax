using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A new object under a label whose bay the same save deletes. ETABS names a new bay by the lowest free label, and a bay
/// goes when its last object does, so a floor drawn after its label's floor was deleted takes that label again (F1).
/// The save adds new objects before it deletes old ones, so the label is still the old bay's when the new one is made:
/// the new bay takes a stand-in label, and the wanted label once the deletes have freed it (every-command rerun on
/// 00-base, 2026-12-15: define_rebar_size refused over "new area F1 at Story2 ... label F1, which another bay has").
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Labels whose bays this save deletes, so a new bay asked for one of them takes a stand-in until
    /// <see cref="PutFreedLabels"/>.</summary>
    public HashSet<string>? FreedLater { get; set; }

    readonly List<(string StandIn, string Wanted)> standIns = [];

    /// <summary>The stand-in for <paramref name="wanted"/> when a bay of <paramref name="bays"/> has it and the save frees
    /// it later; null when it is not one of those labels.</summary>
    string? StandInFor(List<Value> bays, string wanted)
    {
        if (FreedLater?.Contains(wanted) != true) return null;
        var t = "CPM~new~" + wanted;
        while (bays.Any(b => b.Items![1].Text == t) || standIns.Any(s => s.StandIn == t)) t += "~";
        standIns.Add((t, wanted));
        return t;
    }

    /// <summary>Gives each new bay that took a stand-in the label it was asked for; refused when a bay of the same list
    /// still has it (the old bay was not deleted after all).</summary>
    public void PutFreedLabels()
    {
        if (standIns.Count == 0) return;
        var lists = Model.Section(BaysSection).Items ?? throw NoTemplate("the bay lists");
        foreach (var (standIn, wanted) in standIns)
        {
            var list = lists.FirstOrDefault(l => l.Items?.Any(b => b.Items?.Count > 1 && b.Items[1].Text == standIn) == true)
                ?? throw Refused($"the new bay labelled {wanted}, which is not in the file");
            if (list.Items!.Any(b => b.Items?.Count > 1 && b.Items[1].Text == wanted)) throw Refused($"label {wanted}, which another bay still has after the deletes");
            SetText(list.Items!.First(b => b.Items?.Count > 1 && b.Items[1].Text == standIn).Items![1], wanted);
        }
        standIns.Clear();
        Changed();
    }
}
