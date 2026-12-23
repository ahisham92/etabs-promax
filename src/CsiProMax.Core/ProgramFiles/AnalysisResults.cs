namespace CsiProMax.ProgramFiles;

/// <summary>
/// A model file's analysis results, as the file itself records them. When the Engine changes a model that has
/// results, the results no longer belong to it, so the file must say "not run" exactly as the program does when it
/// unlocks a model (Ahmed 2026-12-04: the writer drops old results the way the program does). Learnt from two files
/// saved by the program from the same model, one analysed and one unlocked after it (ETABS 23.2, 2026-12-04):
/// unlocking sets each load case's HasResults to 0, its RunState from 10005 (run) to 10002 (run before, results
/// gone) and its RunOrder to 0; removes the load pattern and load case "~LLRF" that the analysis adds; and sets the
/// window's ShowsResults to 0. A second pair (168c analysed, 168d unlocked, 2026-12-04) added what the analysis
/// generates from the definitions: the EQX(1/6) .. patterns of an auto seismic pattern with their auto seismic records,
/// the ~P-Delta case, story results, floor and wall meshes, run marks on cases and combinations, and the wall design.
/// Those are dropped, never worked out: the program builds them again on its next run. The solver's own files beside the model (.Y*, .K_*, .msh) are the caller's to remove.
/// </summary>
public static class AnalysisResults
{
    /// <summary>The load case format these rules were learnt on. Others are refused until a file shows them.</summary>
    const int CaseFormat = 13;
    const string LiveLoadReduction = "~LLRF", PDelta = "~P-Delta";
    const int RunState = 10005, RunStateCleared = 10002;
    /// <summary>Places learnt from 168c (analysed) and 168d (unlocked) of the edit series, ETABS 23.2, 2026-12-04.</summary>
    const int OpeningBayList = 8, PatternChildren = 19, AssignmentPatterns = 4, CaseRun1 = 59, CaseRun2 = 60,
        ComboLoadRun1 = 3, ComboLoadRun2 = 4, ComboRun1 = 7, ComboRun2 = 49, AutoSeismicCs = 16,
        StoryResultsFirst = 8, StoryResultsLast = 20, FrameKindColumn = 1, FrameMeshedFlags = 127, FrameCrackedRecord = 14,
        ShellMeshed = 96, WallSectionFlags = 3, WallSectionRun1 = 27, WallSectionRun2 = 28, WallGroupRun = 7;
    const string FrameMeshPieceClass = "2463542F-1FE4-4951-8C01-C19FC9D5E2B5";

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
        if (IsSafe20(model)) return Safe20Clear(model, cases);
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
        // What the analysis generates from the definitions is dropped, as ETABS 23.2 did on unlocking 168c (Ahmed
        // 2026-12-04: "we just need the definition and etabs will handle the generation"). The program builds them again
        // on the next run, so the writer never works them out.
        done.AddRange(DropGenerated(model));
        foreach (var section in Enumerable.Range(1, model.SectionCount).Select(model.Section))
            foreach (var list in Lists(section))
                foreach (var name in new[] { LiveLoadReduction, PDelta })
                {
                    var hits = list.Items!.Select((v, i) => (v, i)).Where(x => x.v.Class is "LoadPattern" or "LoadCase" && x.v.Field("Name")?.Text == name).Select(x => x.i).ToList();
                    if (hits.Count == 0) continue;
                    // A SAFE model keeps a ~LLRF pattern of its own, and the run adds a second one at the end: only that
                    // one goes, as SAFE 20.1 clears it (Safe20Clear). Ahmed's analysed SAFE 22.7 file 2 has its own first
                    // and the run's last; every save into it was refused for the first (Ahmed 2026-12-17).
                    var at = hits.Count > 1 && model.File.Program.StartsWith("SAFE", StringComparison.Ordinal) ? hits[^1] : hits[0];
                    // Others refer to patterns and cases by their place in the list, so only the last one is removed
                    // the way the file showed; anywhere else would need renumbering that no file has shown yet.
                    if (at != list.Items!.Count - 1)
                        throw new InvalidDataException($"{name} is not the last {list.Items[at].Class}; clearing results here is not learnt yet, and the file was not changed.");
                    done.Add($"{name} {list.Items[at].Class} removed");
                    list.Items.RemoveAt(at);
                    Resize(list);
                }
        done.AddRange(ZeroComputed(model));
        // The slab design settings the window keeps get four bytes of 255 when the model is analysed; unlocking puts 0.
        foreach (var slab in Enumerable.Range(1, model.SectionCount).SelectMany(s => model.Section(s).All("SlabDesign")))
            foreach (var name in new[] { "DesignRun1", "DesignRun2", "DesignRun3", "DesignRun4" })
                if (slab.Field(name) is { Number: not 0 } run) run.Number = 0;
        // Every plan point, beam bay and floor bay has a flag that analysing sets to 1 and unlocking puts back to 0
        // (09 to 10 of the edit series: 9 plan points, 21 line bays, 2 area bays).
        var flags = ClearBayFlags(model, keepOpenings: true);
        if (flags > 0) done.Add($"{flags} plan points and bays marked as the program marks them on unlock");
        foreach (var window in Enumerable.Range(1, model.SectionCount).SelectMany(s => model.Section(s).All("WindowState")))
            if (window.Field("ShowsResults") is { Number: not 0 } shows) { shows.Number = 0; done.Add("the window no longer shows results"); }
        return done;
    }

    /// <summary>A SAFE 20.1 file (format 19.16), whose results are cleared as SAFE 20.1 clears them.</summary>
    static bool IsSafe20(ProgramModel model) => model.File.Program.StartsWith("SAFE", StringComparison.Ordinal) && model.Version == 1916;

    /// <summary>Clears the results as SAFE 20.1 did on unlocking an analysed model (safe20-edits3/13 to 14, Ehab
    /// 2026-12-06): the second ~LLRF pattern and case the run added go; each case is marked not run, with fields 62 and 63
    /// at 1 and field 54's value (61 at 1 on the modal case); each combination's run fields go back to 0; the plan points' flags,
    /// the slab design runs and the window's results go. The mesh stays: SAFE 20.1 kept it, and meshes again on its run.</summary>
    static IReadOnlyList<string> Safe20Clear(ProgramModel model, List<Value> cases)
    {
        var done = new List<string>();
        foreach (var section in Enumerable.Range(1, model.SectionCount).Select(model.Section))
            foreach (var list in Lists(section).ToList())
            {
                if (list.Items is not { } items) continue;
                var named = items.Select((v, i) => (v, i)).Where(x => x.v.Class is "LoadPattern" or "LoadCase" && x.v.Field("Name")?.Text == LiveLoadReduction).ToList();
                // The run adds a second ~LLRF pattern after the model's own, and a ~LLRF case, each the last of its list.
                if (named.Count == 0 || named[0].v.Class == "LoadPattern" && named.Count < 2) continue;
                if (named[^1].i != items.Count - 1)
                    throw new InvalidDataException($"the second {LiveLoadReduction} is not the last {named[^1].v.Class}; clearing SAFE 20.1's results here is not learnt yet, and the file was not changed.");
                items.RemoveAt(items.Count - 1);
                Resize(list);
                done.Add($"the run's {LiveLoadReduction} {named[^1].v.Class} removed");
            }
        foreach (var c in Cases(model))
        {
            if (c.Format != CaseFormat || c.Items!.Count <= 63) throw new InvalidDataException($"Clearing SAFE 20.1's results is not learnt for load cases of format {c.Format}; the file was not changed.");
            c.Field("HasResults")!.Number = 0;
            if (c.Field("RunState") is { Number: RunState } state) state.Number = RunStateCleared;
            c.Field("RunOrder")!.Number = 0;
            // 61 is 1 on the modal case (type 6), and 63 takes the case's field 54 (12 modes on the sample's Modal).
            if (c.Field("Type")?.Number == 6) c.Items![61].Number = 1;
            c.Items![62].Number = 1;
            c.Items![63].Number = c.Items[54].Number;
        }
        done.Add($"{cases.Count} load cases marked not run");
        foreach (var s in Enumerable.Range(1, model.SectionCount).Select(model.Section))
        {
            foreach (var c in s.All("ComboLoad")) Zero(c, ComboLoadRun1, ComboLoadRun2);
            foreach (var c in s.All("Combo")) if (c.Format == 8) Zero(c, 7, 55, 56, 57);
        }
        foreach (var slab in Enumerable.Range(1, model.SectionCount).SelectMany(s => model.Section(s).All("SlabDesign")))
            foreach (var name in new[] { "DesignRun1", "DesignRun2", "DesignRun3", "DesignRun4" })
                if (slab.Field(name) is { Number: not 0 } run) run.Number = 0;
        var flags = ClearBayFlags(model, keepOpenings: true);
        if (flags > 0) done.Add($"{flags} plan points and bays marked as SAFE 20.1 marks them on unlock");
        foreach (var window in Enumerable.Range(1, model.SectionCount).SelectMany(s => model.Section(s).All("WindowState")))
            if (window.Field("ShowsResults") is { Number: not 0 } shows) { shows.Number = 0; done.Add("the window no longer shows results"); }
        return done;
    }

    /// <summary>Sets to 0 the flag every plan point, beam bay and floor bay carries (the layouts call it Selected), as
    /// ETABS 23.2 did on unlocking a model and on moving a joint (06 of the edit series). Gives the number changed.
    /// On unlocking 168c ETABS kept the flag on the opening bays (section 3 list 8), so <paramref name="keepOpenings"/> leaves them.</summary>
    public static int ClearBayFlags(ProgramModel model, bool keepOpenings = false)
    {
        var changed = 0;
        // SAFE 20.1 keeps its null-area (opening) bays one list earlier, in list 7 (safe20-edits3/13 to 14).
        var openingList = IsSafe20(model) ? OpeningBayList - 1 : OpeningBayList;
        var openings = keepOpenings && model.SectionCount >= 3 && model.Section(3).Items is { } bays && bays.Count > openingList
            ? bays[openingList].Items ?? [] : [];
        foreach (var s in Enumerable.Range(1, model.SectionCount).Select(model.Section))
            foreach (var cls in new[] { "PointName", "LineBay", "AreaBay" })
                foreach (var r in s.All(cls))
                    if (r.Format == 1 && !openings.Contains(r) && r.Field("Selected") is { Number: not 0 } flag) { flag.Number = 0; changed++; }
        return changed;
    }

    /// <summary>Removes the load patterns an auto seismic pattern generates for each lateral set (EQX(1/6) .. EQX(6/6))
    /// with their auto seismic records, as the program does on unlocking. The parent keeps its list of them (field 19)
    /// but its count goes to 0, and a load case that applied them keeps the count with each pattern number set to 0.</summary>
    static IEnumerable<string> DropGenerated(ProgramModel model)
    {
        var done = new List<string>();
        foreach (var section in Enumerable.Range(1, model.SectionCount).Select(model.Section))
        {
            var patterns = Lists(section).FirstOrDefault(l => l.Items!.Count > 0 && l.Items.All(v => v.Class == "LoadPattern"));
            if (patterns is null) continue;
            var generated = new HashSet<int>(); // pattern numbers, counted from 1
            foreach (var p in patterns.Items!)
                if (p.Field("NUserLateral") is { Number: > 0 } count && p.Items!.Count > PatternChildren && p.Items[PatternChildren].Items is { } children)
                {
                    foreach (var c in children) generated.Add((int)c.Number);
                    count.Number = 0;
                }
            if (generated.Count == 0) continue;
            var items = patterns.Items!;
            // Only patterns at the end of the list (before ~LLRF) are removed, as the file showed: anywhere else others
            // would need renumbering that no file has shown yet.
            var tail = items.Count(p => p.Field("Name")?.Text == LiveLoadReduction && items.IndexOf(p) == items.Count - 1);
            var first = items.Count - tail - generated.Count + 1;
            if (generated.Min() != first || generated.Max() != items.Count - tail)
                throw new InvalidDataException("The generated load patterns are not the last ones in the list; clearing results here is not learnt yet, and the file was not changed.");
            var seismic = generated.Select(n => items[n - 1].Field("AutoSeismic")?.Number ?? 0).Where(n => n > 0).Select(n => (int)n).ToHashSet();
            var records = Lists(section).FirstOrDefault(l => l.Items!.Count > 0 && l.Items.All(v => v.Class == "AutoSeismicLoad"));
            if (seismic.Count > 0)
            {
                if (records is null || seismic.Min() != records.Items!.Count - seismic.Count + 1 || seismic.Max() != records.Items.Count)
                    throw new InvalidDataException("The generated auto seismic records are not the last ones; clearing results here is not learnt yet, and the file was not changed.");
                records.Items.RemoveRange(seismic.Min() - 1, seismic.Count);
                Resize(records);
            }
            items.RemoveRange(first - 1, generated.Count);
            Resize(patterns);
            foreach (var a in section.All("LoadAssignment"))
                if (a.Items!.Count > AssignmentPatterns && a.Items[AssignmentPatterns].Items is { } used)
                    foreach (var u in used) if (generated.Contains((int)u.Number)) u.Number = 0;
            done.Add($"{generated.Count} generated load patterns and {seismic.Count} auto seismic records removed");
        }
        return done;
    }

    /// <summary>
    /// What ETABS 23.2 drops on any change to the model, results or not (Ahmed's run copy, 2026-12-05: R00 saved as it
    /// was, R10 the same with one beam deleted): the floors' and walls' mesh and what the analysis works out
    /// (ZeroComputed), the frame mesh pieces' flag 94 (256 to 0), and each wall section's design state (field 3's flag to
    /// 0, field 26 to 1, fields 27 and 28 to 0). Says what it changed.
    /// </summary>
    public static IReadOnlyList<string> ModelChanged(ProgramModel model)
    {
        // SAFE 20.1 kept its mesh when the model changed (safe20-edits3/14 to 15) and meshes again on its run.
        if (IsSafe20(model)) return [];
        // Only the mesh goes: ETABS 23.2 kept cases, combos and story results when a beam was deleted (R00 to R10).
        var done = new List<string>();
        var shells = Enumerable.Range(1, model.SectionCount).Sum(n => DropShellMesh(model.Section(n)));
        if (shells > 0) done.Add($"{shells} floor and wall meshes to be made again");
        var pieces = 0;
        foreach (var piece in Enumerable.Range(1, model.SectionCount).SelectMany(s => model.Section(s).All(FrameMeshPieceClass)))
            if (piece.Format == 3 && piece.Items!.Count > 94 && piece.Items[94] is { Kind: RecordLayouts.Kind.Int32 or RecordLayouts.Kind.Int64 or RecordLayouts.Kind.Int16 } flag && flag.Number != 0)
            { flag.Number = 0; pieces++; }
        if (pieces > 0) done.Add($"{pieces} frame mesh pieces marked to be meshed again");
        var walls = 0;
        foreach (var w in Enumerable.Range(1, model.SectionCount).SelectMany(s => model.Section(s).All("WallSection")))
        {
            if (w.Format != 3 || w.Items!.Count <= 28 || w.Items[3].Items is not { Count: > 1 } state || state[1].Number == 0) continue;
            state[0].Number = 0; state[1].Number = 0;
            if (w.Items[26].Kind == RecordLayouts.Kind.Double) SetDouble(w.Items[26], 1);
            w.Items[27].Number = 0;
            w.Items[28].Number = 0;
            walls++;
        }
        if (walls > 0) done.Add($"{walls} wall section designs cleared");
        return done;
    }

    static int DropShellMesh(Value s)
    {
        var changed = 0;
        foreach (var sh in s.All("Shell"))
        {
            if (sh.Items!.Count <= ShellMeshed || sh.Field("NumMeshPoints") is not { } points || sh.Field("NumMeshElements") is not { } elements) continue;
            if (sh.Items[ShellMeshed].Number == 0 && points.Number == 0 && elements.Number == 0) continue;
            // 1 is the engineer's user mesh (Merge Shells to Create User Mesh), not the analysis's (2): ETABS 23.2 kept
            // E6's user mesh on floor 12 when E7 reshaped another floor (tonight's E6 to E7, 2026-12-14), and the run copy's
            // analysed floors (R00) are all 2.
            if (sh.Items[ShellMeshed].Number == 1) continue;
            sh.Items[ShellMeshed].Number = 0;
            points.Number = 0; elements.Number = 0;
            foreach (var list in new[] { sh.Items[sh.Items.IndexOf(points) + 1], sh.Items[sh.Items.IndexOf(elements) + 1] })
            { list.Items = null; list.Rows = list.Columns = 0; }
            changed++;
        }
        return changed;
    }

    /// <summary>Puts back to 0 what the analysis works out and keeps in the model's own records, as 168c to 168d showed.</summary>
    static IEnumerable<string> ZeroComputed(ProgramModel model)
    {
        var changed = 0;
        foreach (var s in Enumerable.Range(1, model.SectionCount).Select(model.Section))
        {
            foreach (var c in s.All("LoadCase")) changed += Zero(c, CaseRun1, CaseRun2);
            foreach (var c in s.All("ComboLoad")) changed += Zero(c, ComboLoadRun1, ComboLoadRun2);
            foreach (var c in s.All("Combo")) changed += Zero(c, ComboRun1, ComboRun2);
            // The base shear coefficient the analysis worked out.
            foreach (var a in s.All("AutoSeismicLoad")) changed += Zero(a, AutoSeismicCs);
            // Each story's lists of results (story forces, stiffness, centres of mass and rigidity) keep their size.
            foreach (var story in s.All("Story")) changed += Zero(story, Enumerable.Range(StoryResultsFirst, StoryResultsLast - StoryResultsFirst + 1).ToArray());
            // A column's mesh flags: ETABS put them back to 0 on columns only; the beams kept theirs.
            foreach (var f in s.All("Frame"))
            {
                if (f.Field("Kind")?.Number == FrameKindColumn && f.Items!.Count > FrameMeshedFlags && f.Items[FrameMeshedFlags].Items is [{ Number: not 0 } meshed, ..])
                { meshed.Number = 0; changed++; }
            }
            // A frame mesh piece's factor the analysis sets below 1 goes back to 1. A negative one is the engineer's own
            // live load reduction overwrite (edits3 184: -0.7 for LLRF 0.7) and stays (every-button test, Ahmed 2026-12-06).
            foreach (var piece in s.All(FrameMeshPieceClass))
                if (piece.Items!.Count > FrameCrackedRecord && piece.Items[FrameCrackedRecord] is { Kind: RecordLayouts.Kind.Double } factor && factor.Double != 1 && factor.Double > 0)
                { SetDouble(factor, 1); changed++; }
            // A floor or wall's mesh made by the analysis.
            changed += DropShellMesh(s);
            // The wall design the analysis made for each wall section.
            foreach (var w in s.All("WallSection"))
            {
                if (w.Items!.Count > WallSectionFlags && w.Items[WallSectionFlags].Items is { } flags)
                    foreach (var b in flags) if (b.Number != 0) { b.Number = 0; changed++; }
                changed += Zero(w, WallSectionRun1, WallSectionRun2);
            }
        }
        // The flag after the wall sections in the wall design settings (section 8, 23.1 and later).
        if (model.SectionCount >= 8 && model.Section(8).Items is { } design)
            foreach (var group in design)
                if (group.Items is { Count: > WallGroupRun } g && g.Any(v => v.Items is { } l && l.Any(r => r.Class == "WallSection"))
                    && g[WallGroupRun] is { Kind: RecordLayouts.Kind.Byte, Number: not 0 } run)
                { run.Number = 0; changed++; }
        return changed > 0 ? [$"{changed} values the analysis works out put back to 0"] : [];
    }

    /// <summary>Sets the given fields of a record to 0 (each number in them, for a list). Gives the number changed.</summary>
    static int Zero(Value record, params int[] fields)
    {
        var changed = 0;
        foreach (var i in fields)
            if (record.Items is { } items && i < items.Count)
                foreach (var v in items[i].Items ?? [items[i]])
                    if (v.Kind is RecordLayouts.Kind.Double or RecordLayouts.Kind.Single ? v.Double != 0 : v.Number != 0)
                    {
                        if (v.Kind is RecordLayouts.Kind.Double or RecordLayouts.Kind.Single) v.Bytes = new byte[v.Bytes.Length];
                        else if (v.Items is null) v.Number = 0;
                        else continue;
                        changed++;
                    }
        return changed;
    }

    static void SetDouble(Value v, double d)
    {
        var bytes = new byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteDoubleLittleEndian(bytes, d);
        v.Bytes = bytes;
    }

    static void Resize(Value list) { list.Rows = 1; list.Columns = list.Items!.Count; }

    /// <summary>Every list under a value, at any depth.</summary>
    static IEnumerable<Value> Lists(Value v)
    {
        if (v.Items is null) yield break;
        if (v.Kind is RecordLayouts.Kind.List or RecordLayouts.Kind.ListNoFlag) yield return v;
        foreach (var item in v.Items)
            foreach (var inner in Lists(item)) yield return inner;
    }
}
