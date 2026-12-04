namespace CsiProMax.ProgramFiles;

/// <summary>
/// A model file's analysis results, as the file itself records them. When the Engine changes a model that has
/// results, the results no longer belong to it, so the file must say "not run" exactly as the program does when it
/// unlocks a model (Ahmed 2026-12-04: the writer drops old results the way the program does). Learnt from two files
/// saved by the program from the same model, one analysed and one unlocked after it (ETABS 23.2, 2026-12-04):
/// unlocking sets each load case's HasResults to 0, its RunState from 10005 (run) to 10002 (run before, results
/// gone) and its RunOrder to 0; removes the load pattern and load case "~LLRF" that the analysis adds; and sets the
/// window's ShowsResults to 0. The solver's own files beside the model (.Y*, .K_*, .msh) are the caller's to remove.
/// </summary>
public static class AnalysisResults
{
    /// <summary>The load case format these rules were learnt on. Others are refused until a file shows them.</summary>
    const int CaseFormat = 13;
    const string LiveLoadReduction = "~LLRF";
    const int RunState = 10005, RunStateCleared = 10002;

    /// <summary>True when any load case in the file has results.</summary>
    public static bool Has(ProgramModel model) => Cases(model).Any(c => c.Field("HasResults")?.Number != 0);

    static IEnumerable<Value> Cases(ProgramModel model) =>
        Enumerable.Range(1, model.SectionCount).SelectMany(s => model.Section(s).All("LoadCase"));

    /// <summary>Clears the results the way the program does when a model is unlocked, and says what it changed. A file
    /// with no results is left as it is. A load case format the rules were not learnt on is refused, naming it.</summary>
    public static IReadOnlyList<string> Clear(ProgramModel model)
    {
        var cases = Cases(model).ToList();
        if (!cases.Any(c => c.Field("HasResults")?.Number != 0)) return [];
        var other = cases.FirstOrDefault(c => c.Format != CaseFormat);
        if (other is not null)
            throw new InvalidDataException($"Clearing analysis results is not learnt yet for load cases of format {other.Format}; the file was not changed.");
        var done = new List<string>();
        foreach (var c in cases)
        {
            if (c.Field("RunState") is not { } state || c.Field("HasResults") is not { } has || c.Field("RunOrder") is not { } order)
                throw new InvalidDataException("A load case has no result fields in its layout; the file was not changed.");
            if (has.Number == 0) continue;
            has.Number = 0;
            if (state.Number == RunState) state.Number = RunStateCleared;
            order.Number = 0;
        }
        done.Add($"{cases.Count} load cases marked not run");
        // The analysis adds a live load reduction pattern and case of its own; unlocking removes both.
        foreach (var section in Enumerable.Range(1, model.SectionCount).Select(model.Section))
            foreach (var list in Lists(section))
            {
                var at = list.Items!.FindIndex(v => v.Class is "LoadPattern" or "LoadCase" && v.Field("Name")?.Text == LiveLoadReduction);
                if (at < 0) continue;
                // Others refer to patterns and cases by their place in the list, so only the last one is removed
                // the way the file showed; anywhere else would need renumbering that no file has shown yet.
                if (at != list.Items.Count - 1)
                    throw new InvalidDataException($"{LiveLoadReduction} is not the last {list.Items[at].Class}; clearing results here is not learnt yet, and the file was not changed.");
                done.Add($"{LiveLoadReduction} {list.Items[at].Class} removed");
                list.Items.RemoveAt(at);
            }
        // The slab design settings the window keeps get four bytes of 255 when the model is analysed; unlocking puts 0.
        foreach (var slab in Enumerable.Range(1, model.SectionCount).SelectMany(s => model.Section(s).All("SlabDesign")))
            foreach (var name in new[] { "DesignRun1", "DesignRun2", "DesignRun3", "DesignRun4" })
                if (slab.Field(name) is { Number: not 0 } run) run.Number = 0;
        // Every plan point, beam bay and floor bay has a flag that analysing sets to 1 and unlocking puts back to 0
        // (09 to 10 of the edit series: 9 plan points, 21 line bays, 2 area bays).
        var flags = ClearBayFlags(model);
        if (flags > 0) done.Add($"{flags} plan points and bays marked as the program marks them on unlock");
        foreach (var window in Enumerable.Range(1, model.SectionCount).SelectMany(s => model.Section(s).All("WindowState")))
            if (window.Field("ShowsResults") is { Number: not 0 } shows) { shows.Number = 0; done.Add("the window no longer shows results"); }
        return done;
    }

    /// <summary>Sets to 0 the flag every plan point, beam bay and floor bay carries (the layouts call it Selected), as
    /// ETABS 23.2 did on unlocking a model and on moving a joint (06 of the edit series). Gives the number changed.</summary>
    public static int ClearBayFlags(ProgramModel model)
    {
        var changed = 0;
        foreach (var s in Enumerable.Range(1, model.SectionCount).Select(model.Section))
            foreach (var cls in new[] { "PointName", "LineBay", "AreaBay" })
                foreach (var r in s.All(cls))
                    if (r.Format == 1 && r.Field("Selected") is { Number: not 0 } flag) { flag.Number = 0; changed++; }
        return changed;
    }

    /// <summary>Every list under a value, at any depth.</summary>
    static IEnumerable<Value> Lists(Value v)
    {
        if (v.Items is null) yield break;
        if (v.Kind is RecordLayouts.Kind.List or RecordLayouts.Kind.ListNoFlag) yield return v;
        foreach (var item in v.Items)
            foreach (var inner in Lists(item)) yield return inner;
    }
}
