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
    const int RunState = 10005, RunStateCleared = 10002, RunStateOther = 10004; // the pushover of RS1P.EDB had 10004, and 10002 once ETABS unlocked it (2026-12-31)
    /// <summary>Places learnt from 168c (analysed) and 168d (unlocked) of the edit series, ETABS 23.2, 2026-12-04.</summary>
    const int OpeningBayList = 8, PatternChildren = 19, AssignmentPatterns = 4, CaseRun1 = 59, CaseRun2 = 60,
        ComboLoadRun1 = 3, ComboLoadRun2 = 4, ComboRun1 = 7, ComboRun2 = 49, AutoSeismicCs = 16, WalkingCase = 23,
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
            if (state.Number is RunState or RunStateOther) state.Number = RunStateCleared;
            order.Number = 0;
        }
        done.Add($"{cases.Count} load cases marked not run");
        // What the analysis generates from the definitions is dropped, as ETABS 23.2 did on unlocking 168c (Ahmed
        // 2026-12-04: "we just need the definition and etabs will handle the generation"). The program builds them again
        // on the next run, so the writer never works them out.
        done.AddRange(Enumerable.Range(1, model.SectionCount).SelectMany(s => DropWalking(model.Section(s))).ToList()); // first: they stand after ~LLRF
        if (model.File.Program.StartsWith("ETABS", StringComparison.Ordinal) && DropRunForces(model, _ => true) is > 0 and var forces) done.Add($"{forces} joint forces of automatic wind loads removed"); // ETABS itself
        done.AddRange(DropGenerated(model));
        done.AddRange(Enumerable.Range(1, model.SectionCount).SelectMany(s => DropWalking(model.Section(s))).ToList()); // again: generated patterns can stand after them
        // The cases first: a case names its pattern by its place.
        foreach (var cls in new[] { "LoadCase", "LoadPattern" })
            foreach (var list in Enumerable.Range(1, model.SectionCount).Select(model.Section).SelectMany(Lists).ToList())
                foreach (var name in new[] { LiveLoadReduction, PDelta })
                {
                    var hits = list.Items!.Select((v, i) => (v, i)).Where(x => x.v.Class == cls && x.v.Field("Name")?.Text == name).Select(x => x.i).ToList();
                    if (hits.Count == 0) continue;
                    // A SAFE model keeps a ~LLRF pattern of its own, and the run adds a second one at the end: only that
                    // one goes, as SAFE 20.1 cleared it in safe20-edits3/13 to 14. Ahmed's analysed SAFE 22.7 file 2 has its own first
                    // and the run's last; every save into it was refused for the first (Ahmed 2026-12-17).
                    var at = hits.Count > 1 && model.File.Program.StartsWith("SAFE", StringComparison.Ordinal) ? hits[^1] : hits[0];
                    done.Add($"{name} {cls} removed");
                    if (at == list.Items!.Count - 1)
                    {
                        // A table set that lists it lets it go too, or the next pattern added would stand in its place (an ETABS 23.0 example, 2027-01-02).
                        if (model.File.Program.StartsWith("ETABS", StringComparison.Ordinal)) new EdbEdits(model).LeaveTableSets(cls == "LoadCase" ? 3 : 5, at + 1, name); // ETABS itself
                        list.Items.RemoveAt(at); Resize(list); continue;
                    }
                    // Others name patterns and cases by their place in the list. A pattern added to a model saved with its
                    // results stands after ~LLRF, and ETABS 23.2 brought it and its places down one on unlocking (U3 to U4,
                    // 2027-01-01), the same as deleting a pattern does. SAFE has no save that shows it.
                    if (!model.File.Program.StartsWith("ETABS", StringComparison.Ordinal)) // ETABS itself
                        throw new InvalidDataException($"{name} is not the last {cls}; clearing results here is not learnt yet, and the file was not changed.");
                    var edits = new EdbEdits(model);
                    if (cls == "LoadCase") edits.DeleteLoadCase(name); else edits.DeleteLoadPattern(name);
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
    static bool IsSafe20(ProgramModel model) => SafeVersions.Is20(model.File.Program, model.Version);

    /// <summary>Clears the results as SAFE 20.1 does when an analysed file is opened and changed: each case is marked not
    /// run, each combination's and combination item's run marks go back to 0, and the plan points' flags, the slab design
    /// runs and the window's results go. The run's second ~LLRF pattern and its ~LLRF case stay, and so do the cases'
    /// fields 61 to 63 and the combinations' fields 55 to 57: all 59 of SAFE 20.1's own saves that began from its analysed
    /// safe20-RC-PN-asis.FDB (its window, API and tables, Ehab 2026-12-14 to 22) keep them. One earlier pair, unlocked
    /// after a run (safe20-edits3/13 to 14, Ehab 2026-12-06), dropped the ~LLRF pair, set 61 to 63 and cleared 55 to 57;
    /// nothing known in the file tells the two apart, so the saves of the many are followed (2026-12-23). The mesh
    /// stays: SAFE 20.1 kept it, and meshes again on its run.</summary>
    static IReadOnlyList<string> Safe20Clear(ProgramModel model, List<Value> cases)
    {
        var done = new List<string>();
        foreach (var c in Cases(model))
        {
            if (c.Format != CaseFormat || c.Items!.Count <= 63) throw new InvalidDataException($"Clearing SAFE 20.1's results is not learnt for load cases of format {c.Format}; the file was not changed.");
            c.Field("HasResults")!.Number = 0;
            if (c.Field("RunState") is { Number: RunState } state) state.Number = RunStateCleared;
            c.Field("RunOrder")!.Number = 0;
        }
        done.Add($"{cases.Count} load cases marked not run");
        foreach (var s in Enumerable.Range(1, model.SectionCount).Select(model.Section))
        {
            foreach (var c in s.All("ComboLoad")) Zero(c, ComboLoadRun1, ComboLoadRun2);
            foreach (var c in s.All("Combo")) if (c.Format == 8) Zero(c, 7);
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

    /// <summary>Removes the load patterns and load cases ETABS makes of a floor's walking vibration for its run (~WV-NAME-1 and on,
    /// ~WV-NAME, ~WV-Ritz-NAME), and the vibration's number of that case. Learnt from RS1P.EDB, analysed, and the same file
    /// unlocked in ETABS 23.2 (Ahmed's PC, 2026-12-31). They stand last in their lists; anywhere else the file is refused below.</summary>
    public static IReadOnlyList<string> DropWalking(Value section)
    {
        var done = new List<string>();
        var walks = section.All("WalkingVibration").Where(w => w.Format == 3 && w.Items!.Count > WalkingCase).ToList();
        foreach (var w in walks.Where(w => w.Items![WalkingCase].Number != 0)) w.Items![WalkingCase].Number = 0;
        var names = walks.Select(w => w.Field("Name")?.Text).ToHashSet();
        if (names.Count == 0) return done;
        bool Made(Value v)
        {
            if (v.Field("Name")?.Text is not { } name || !name.StartsWith("~WV-", StringComparison.Ordinal)) return false;
            name = name[4..];
            if (v.Class == "LoadCase") return names.Contains(name) || name.StartsWith("Ritz-", StringComparison.Ordinal) && names.Contains(name[5..]);
            return v.Class == "LoadPattern" && name.LastIndexOf('-') is > 0 and var dash && int.TryParse(name[(dash + 1)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _) && names.Contains(name[..dash]);
        }
        foreach (var list in Lists(section).Where(l => l.Items!.Count > 0 && l.Items[0].Class is ("LoadPattern" or "LoadCase")))
        {
            var keep = list.Items!.Count;
            while (keep > 0 && Made(list.Items[keep - 1])) keep--;
            if (keep == list.Items.Count) continue;
            done.Add($"{list.Items.Count - keep} {list.Items[keep].Class}s of walking vibrations removed");
            list.Items.RemoveRange(keep, list.Items.Count - keep);
            Resize(list);
        }
        return done;
    }

    /// <summary>Removes the load patterns an auto seismic or wind pattern generates for each lateral set (EQX(1/6) .. EQX(6/6))
    /// with their auto seismic and wind records, as the program does on unlocking. The parent keeps its list of them (field 19)
    /// but its count goes to 0, and a load case that applied them keeps the count with each pattern number set to 0. A
    /// pattern with one direction only lists itself as its one generated pattern: it stays, and its count goes to 0 too
    /// (EQ1 of R1 to R2, ETABS 23.2, 2027-01-01; every save into such a file was refused until then).</summary>
    static IEnumerable<string> DropGenerated(ProgramModel model)
    {
        var done = new List<string>();
        foreach (var section in Enumerable.Range(1, model.SectionCount).Select(model.Section))
        {
            var patterns = Lists(section).FirstOrDefault(l => l.Items!.Count > 0 && l.Items.All(v => v.Class == "LoadPattern"));
            if (patterns is null) continue;
            var items = patterns.Items!;
            var generated = new HashSet<int>(); // pattern numbers, counted from 1
            foreach (var p in items)
                if (p.Field("NUserLateral") is { Number: > 0 } count && p.Items!.Count > PatternChildren && p.Items[PatternChildren].Items is { } children)
                {
                    var own = p.Field("Name")?.Text + "(";
                    foreach (var n in children.Select(c => c.Number).Where(n => n >= 1 && n <= items.Count))
                        if (items[(int)n - 1].Field("Name")?.Text is { } part && part.StartsWith(own, StringComparison.Ordinal) && part.EndsWith(')')) generated.Add((int)n);
                    count.Number = 0;
                }
            if (generated.Count == 0) continue;
            var (seismic, wind) = (DropRecords("AutoSeismicLoad", "AutoSeismic"), DropRecords("AutoWindLoad", "AutoWind"));
            foreach (var a in section.All("LoadAssignment"))
                if (a.Items!.Count > AssignmentPatterns && a.Items[AssignmentPatterns].Items is { } used)
                    foreach (var u in used) if (generated.Contains((int)u.Number)) u.Number = 0;
            // ETABS makes them at the end of the list on every run, before or after its own ~ patterns. Should one of the
            // engineer's stand after them, its places come down as they do when a pattern is deleted.
            if (items.Skip(generated.Min()).Where((_, i) => !generated.Contains(generated.Min() + i + 1)).All(p => p.Field("Name")?.Text.StartsWith('~') == true))
            {
                foreach (var n in generated.OrderDescending()) items.RemoveAt(n - 1);
                Resize(patterns);
            }
            else
            {
                var edits = new EdbEdits(model);
                foreach (var name in generated.OrderDescending().Select(n => items[n - 1].Field("Name")!.Text).ToList()) edits.DeleteLoadPattern(name);
            }
            done.Add($"{generated.Count} generated load patterns, {seismic} auto seismic and {wind} auto wind records removed");

            // The records of the generated patterns; a later record's place in the patterns that stay comes down.
            int DropRecords(string cls, string field)
            {
                var gone = generated.Select(n => (int)(items[n - 1].Field(field)?.Number ?? 0)).Where(n => n > 0).ToHashSet();
                var records = Lists(section).FirstOrDefault(l => l.Items!.Count > 0 && l.Items.All(v => v.Class == cls));
                if (gone.Count == 0 || records is null || gone.Max() > records.Items!.Count) return 0;
                foreach (var n in gone.OrderDescending()) records.Items.RemoveAt(n - 1);
                Resize(records);
                foreach (var p in items.Where((_, i) => !generated.Contains(i + 1)))
                    if (p.Field(field) is { Number: > 0 } place) place.Number -= gone.Count(n => n < place.Number);
                return gone.Count;
            }
        }
        return done;
    }

    /// <summary>Takes off the joint forces the run itself made from automatic wind loads (JointForceLoad's field 5 is 1; 0 on
    /// the engineer's own), for the pattern numbers asked. ETABS 23.2 takes them all off on unlocking (R1 to R2, 2027-01-01).</summary>
    static int DropRunForces(ProgramModel model, Func<long, bool> gone)
    {
        var count = 0;
        foreach (var joint in Enumerable.Range(1, model.SectionCount).SelectMany(s => model.Section(s).All("Joint")))
        {
            if (joint.Items!.Count <= EdbEdits.JForces || joint.Items[EdbEdits.JForces] is not { Items: { } forces } list) continue;
            var off = forces.RemoveAll(f => f is { Class: "JointForceLoad", Items.Count: > 5 } && f.Items![5].Number != 0 && gone(f.Items[2].Number));
            if (off == 0) continue;
            count += off;
            if (forces.Count > 0) Resize(list); else { list.Items = null; list.Rows = list.Columns = 0; }
        }
        return count;
    }

    /// <summary>
    /// What ETABS 23.2 drops on any change to the model, results or not (Ahmed's run copy, 2026-12-05: R00 saved as it
    /// was, R10 the same with one beam deleted): the floors' and walls' mesh and what the analysis works out
    /// (ZeroComputed), the frame mesh pieces' flag 95 (1 to 0), and each wall section's design state (field 3's flag to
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
        // The Engine up to 0.5.1 left a run's own wind forces at the joints when it took the generated patterns off, so a
        // pattern added later could stand at their number: those of a pattern that has no automatic wind load go (2027-01-01).
        if (model.File.Program.StartsWith("ETABS", StringComparison.Ordinal)) // ETABS itself
        {
            var patterns = Enumerable.Range(1, model.SectionCount).SelectMany(s => model.Section(s).All("LoadPattern")).ToList();
            var stale = DropRunForces(model, n => n < 1 || n > patterns.Count || patterns[(int)n - 1].Field("AutoWind") is not { Number: > 0 });
            if (stale > 0) done.Add($"{stale} joint forces of automatic wind loads that are gone removed");
        }
        var pieces = 0;
        foreach (var piece in Enumerable.Range(1, model.SectionCount).SelectMany(s => model.Section(s).All(FrameMeshPieceClass)))
            if (piece.Format == 3 && piece.Items!.Count > 95 && piece.Items[95] is { Kind: RecordLayouts.Kind.Byte } flag && flag.Number != 0)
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
                if (group.Items is { Count: > WallGroupRun } g && group.All("WallSection").Any()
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
