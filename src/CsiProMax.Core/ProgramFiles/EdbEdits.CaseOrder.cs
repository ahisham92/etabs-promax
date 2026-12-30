using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The order of the load cases (Define > Load Cases, its up and down arrows), as ETABS 23.2 saved it in E6 of
/// pc-captures/tonight (2026-12-14: Modal moved from third to first with the up arrow, giving Modal, Dead, Live).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>
    /// Puts the load cases in <paramref name="order"/>. As E6 has it, the case records themselves move in the list. Each
    /// record's CaseIndex is its new place, and every case whose kind (46.8) was still 0 gets one: the type of its first
    /// load pattern (Dead 1, Live 3), or 8 for a case with no pattern (Modal). Cases the order leaves out (ones the
    /// Engine keeps only as table rows) stay where they are, and the named ones fill the places that are left.
    /// Wherever a case is named by its place, the place moves with it, as DeleteLoadCase renumbers them. That covers a
    /// case's initial case (field 8), a modal case (field 9 of nonlinear static, response spectrum and linear modal
    /// history cases), a hyperstatic case's base case (field 10) and a combination's cases and a table set's. The design optimization targets follow too; a model where
    /// walking vibrations name cases by place is refused: no save of that is read.
    /// </summary>
    public void OrderLoadCases(IReadOnlyList<string> order)
    {
        var list = List(LoadsSection, LoadCaseList, "load cases");
        var named = order.Where(n => list.Exists(c => c.Items?[0].Text == n)).Distinct(StringComparer.Ordinal).ToList();
        var places = list.Select((c, i) => (c, i)).Where(x => named.Contains(x.c.Items?[0].Text ?? "")).Select(x => x.i).ToList();
        var now = list.ToList();
        for (var k = 0; k < places.Count; k++) now[places[k]] = list.Find(c => c.Items?[0].Text == named[k])!;
        if (now.SequenceEqual(list)) return;
        if (Model.Section(LoadsSection).All("WalkingVibration").Any(w => w.Items is { Count: > 19 } wi && wi[17].Number == 0))
            throw Refused("changing the order of the load cases in a model with walking vibrations, which name their modal case by its place (not captured yet)");
        foreach (var c in list)
            if (c.Field("CaseIndex") is { } index && index.Number != list.IndexOf(c)) throw NoTemplate("a load case whose index is its place in the list");
        // Old place (from 1) to new place (from 1).
        var moved = list.Select(c => now.IndexOf(c) + 1).ToArray();
        long Place(long old) => old > 0 && old <= moved.Length ? moved[old - 1] : old;
        var patterns = List(LoadsSection, LoadPatternList, "load patterns");
        foreach (var c in list)
        {
            var ci = c.Items!;
            if (ci.Count > 8 && ci[8].Number > 0) ci[8].Number = Place(ci[8].Number);
            var type = c.Field("Type")?.Number;
            if (ci.Count > 9 && type is NonlinearStaticType or ResponseSpectrumType or LinearModalHistoryType && ci[9].Number > 0) ci[9].Number = Place(ci[9].Number);
            if (ci.Count > 10 && type == HyperstaticType && ci[10].Number > 0) ci[10].Number = Place(ci[10].Number);
            c.Field("CaseIndex")!.Number = now.IndexOf(c);
            if (ci.Count > 46 && ci[46].Field("CaseKind") is { Number: 0 } kind)
            {
                var first = ci[18].Items?.FirstOrDefault(l => l.Field("LoadType")?.Number == 1);
                kind.Number = first is null ? NoPatternCaseKind : patterns[(int)first.Field("LoadName")!.Number - 1].Field("Type")!.Number;
            }
        }
        foreach (var combo in ItemsAt(LoadsSection, ComboList))
            foreach (var load in combo.Items is { Count: > 6 } ci && ci[6].Items is { } loads ? loads : new List<Value>())
                if (load.Field("Kind")?.Number == 0 && load.Field("Case") is { } place) place.Number = Place(place.Number);
        foreach (var (_, place) in PerformanceCheckCases()) place.Number = Place(place.Number);
        TargetsFollow(false, Place, "the order of the load cases changed");
        // The table sets of Show Tables name their cases by place too, and are renumbered as a case delete renumbers them
        // (LeaveTableSets). It was refused until 2026-12-30: Ehab's RC-PN has one, so its arrows never worked.
        foreach (var shown in TableSetPlaces(3))
        {
            if (shown.Any(v => Place(v.Number) != v.Number)) NotProvenInEtabs("the order of the load cases changed while a table set shows one");
            foreach (var v in shown) v.Number = Place(v.Number);
        }
        list.Clear();
        list.AddRange(now);
        Changed();
    }

    /// <summary>The kind E6 gave Modal, a case with no load pattern: 8 (Other).</summary>
    const int NoPatternCaseKind = 8;
}
