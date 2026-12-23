using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The order of the load patterns (Define > Load Patterns; define_load_pattern's position). No save of a CSI program shows it
/// changed: the records move in their list as the load cases' do (<see cref="OrderLoadCases"/>), and every place a pattern
/// is named by its number follows, the same places <see cref="DeleteLoadPattern"/> brings down one. Not proven (2026-12-23).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Puts the load patterns in <paramref name="order"/>; a pattern it does not name (the run's own ~LLRF) stays at its place.</summary>
    public void OrderLoadPatterns(IReadOnlyList<string> order)
    {
        var list = List(LoadsSection, LoadPatternList, "load patterns");
        var named = order.Where(n => list.Exists(p => p.Items![0].Text == n)).Distinct(StringComparer.Ordinal).ToList();
        var places = list.Select((p, i) => (p, i)).Where(x => named.Contains(x.p.Items![0].Text)).Select(x => x.i).ToList();
        if (places.Count != named.Count) throw Refused("changing the order of load patterns two of which have one name");
        var now = list.ToList();
        for (var k = 0; k < places.Count; k++) now[places[k]] = list.Find(p => p.Items![0].Text == named[k])!;
        if (now.SequenceEqual(list)) return;
        // A user lateral load is not read so far that its pattern is known (DeleteLoadPattern refuses it too).
        if (list.Any(p => p.Field("NUserLateral")?.Number > 0)) throw Refused("changing the order of the load patterns in a model with user lateral loads");
        var moved = list.Select(p => now.IndexOf(p) + 1).ToArray();
        foreach (var place in PatternPlaces(list)) if (place.Number > 0 && place.Number <= moved.Length) place.Number = moved[place.Number - 1];
        // The multi-step case of a Pattern Live - Auto pattern names it a second time, counted from 0 (LC0, 2026-12-23).
        foreach (var c in List(LoadsSection, LoadCaseList, "load cases").Where(c => c.Field("Type")?.Number == MultiStepStaticType))
            if (c.Items is { Count: > MultiStepPattern } ci && ci[MultiStepPattern].Number >= 0 && ci[MultiStepPattern].Number < moved.Length) ci[MultiStepPattern].Number = moved[ci[MultiStepPattern].Number] - 1;
        list.Clear();
        list.AddRange(now);
        if (IsEtabsFile) NotProvenInEtabs("the order of the load patterns"); // SAFE's is said by its step
        Changed();
    }

    /// <summary>Every field that names a load pattern by its place in the list, from 1, each once.</summary>
    List<Value> PatternPlaces(List<Value> patterns)
    {
        var found = new List<Value?>();
        foreach (var c in List(LoadsSection, LoadCaseList, "load cases"))
            if (c.Items is { Count: > 18 } ci) found.AddRange((ci[18].Items ?? []).Where(l => l.Field("LoadType")?.Number == 1).Select(l => l.Field("LoadName")));
        foreach (var j in ItemsAt(ObjectsSection, JointList))
            foreach (var at in new[] { JForces, JDisplacements, JTemperatures })
                if (j.Items is { } ji && ji.Count > at) found.AddRange((ji[at].Items ?? []).Where(f => f.Items is { Count: > 2 }).Select(f => f.Items![2]));
        // A notional pattern's base pattern (L08).
        found.AddRange(patterns.Where(p => Is(p, "LoadPattern", 4) && p.Field("Type")!.Number == NotionalPatternType).Select(p => p.Items![12]));
        var loads = Model.Section(LoadsSection);
        found.AddRange(PatternLoads().Concat(loads.All("AutoSeismicLoad")).Concat(loads.All("AutoWindLoad")).Concat(loads.All("ShellUniformLoadSetLoad")).Select(l => l.Field("LoadPattern")));
        foreach (var m in Model.Section(1).All("S_MassSource")) if (m.Items is { Count: > 6 } mi) found.AddRange(mi[6].Items ?? []);
        foreach (var a in loads.All("AutoConstructionCaseFlags")) found.AddRange(a.Field("LoadPatterns")?.Items ?? []);
        if (Model.Section(ObjectsSection).Items is { Count: > EdbModel.TendonList } s4)
            foreach (var t in (s4[EdbModel.TendonList].Items ?? []).Select(t => t.Field("Load")).Where(l => l is { Class: "S_TendonLoad" })) found.AddRange([t!.Field("Transfer"), t.Field("Final")]);
        found.AddRange(TableSetPlaces(5).SelectMany(p => p));
        return found.OfType<Value>().Distinct(ReferenceEqualityComparer.Instance).Cast<Value>().ToList();
    }
}
