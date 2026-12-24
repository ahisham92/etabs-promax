using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The 0.4.113 every-option test's bugs 5, 6, 10 and 11 (Ehab 2026-12-07): section cuts deleted, pier labels renamed
/// and deleted, master stories and similar stories written straight into the .EDB and proven against ETABS 23.2's own
/// saves record by record; curves, user meshes, a multistory spandrel, a spandrel deleted, a cut at a user location
/// and a story's splice and colour (no save of the program's own) named one by one with why. Needs the small-sample
/// saves (CPM_EDB_SAMPLES = the samples folder: defs-Q, edits3), which are not in the public repo.
/// </summary>
static class EdbGeoStoriesTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static StructuralModel Edited(StructuralModel m, Func<string, string> change) => E2kReader.Read(change(E2kWriter.Write(m)));

    static (EdbSave.Result Result, string Output) SaveTo(string source, StructuralModel target, string name)
    {
        var output = Path.Combine(Path.GetTempPath(), $"cpm-geo-{name}-{Guid.NewGuid():N}.EDB");
        return (EdbSave.Save(source, target, output), output);
    }

    static string Joined(IEnumerable<string> list) => string.Join(" | ", list);

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples) yield break;
        var q00 = Path.Combine(samples, "defs-Q", "Q00-resave.EDB");
        var q01 = Path.Combine(samples, "defs-Q", "Q01-cut-group.EDB");
        var e162 = Path.Combine(samples, "edits3", "162-hinge-axialP-H1.EDB");
        var e163 = Path.Combine(samples, "edits3", "163-pier-label-P2.EDB");
        if (!File.Exists(q00) || !File.Exists(q01) || !File.Exists(e163)) yield break;

        yield return ("edb save: a section cut deleted, as ETABS 23.2's Q00 has no cut (Q01 less its cut)", () =>
        {
            var m = EdbSave.Open(q01);
            m.Passthrough.ForEach(s => s.Lines.RemoveAll(l => l.Contains("SECTIONCUT", StringComparison.Ordinal)));
            StructureExtras.Remove(m, StructureExtras.CutTable, "CPM-SC");
            var (r, output) = SaveTo(q01, m, "cut-delete");
            try
            {
                Check(r.Written, "not written: " + Joined(r.Refused));
                Check(r.Edits.Any(e => e.Contains("delete section cut CPM-SC", StringComparison.Ordinal)), "no delete step: " + Joined(r.Edits));
                var ours = ProgramModel.Open(output);
                // Section 7: only the group list may differ from Q00 (Q01 added group CPM-G); the cut list is "none" again.
                var left = ProgramFileDiff.Of(ours, ProgramModel.Open(q00)).Where(d => d.Section == 7 && !d.Path.StartsWith("/0", StringComparison.Ordinal)).ToList();
                Check(left.Count == 0, Joined(left.Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
                Check(ours.Section(7).Field("SectionCuts")!.Items is null, "the cut list is none, as in Q00");
            }
            finally { File.Delete(output); }
        });

        yield return ("edb save: a section cut for design at a user location is written with its place and angle", () =>
        {
            var m = EdbSave.Open(q01);
            m.Passthrough.Find(x => x.Heading == EdbSectionCuts.Heading)!.Lines.Add("  SECTIONCUT \"CPM-SC2\" GROUP \"CPM-G\"");
            Check(m.Passthrough.Any(s => s.Lines.Any(l => l.Contains("CPM-SC2", StringComparison.Ordinal))), "the second cut is in the model");
            StructureExtras.Set(m, StructureExtras.CutTable, "CPM-SC2", new Dictionary<string, string> { ["ResultType"] = "Design", ["ResultLoc"] = "User", ["LocX"] = "1", ["LocY"] = "2", ["LocZ"] = "3", ["RotAboutZ"] = "30", ["RotAboutY"] = "0", ["RotAboutX"] = "0" });
            var (r, output) = SaveTo(q01, m, "cut-user");
            // Written since ETABS 23.2's own save of one (E1 of 2026-12-14: Wall axes, a user place, angle 30); refused by name before it.
            try
            {
                Check(r.Written && r.Refused.Count == 0, "refused: " + Joined(r.Refused));
                var line = EdbModel.E2k(ProgramFile.Read(output)).Split('\n').Single(l => l.Contains("SECTIONCUT \"CPM-SC2\"", StringComparison.Ordinal));
                Check(string.Join(" ", line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) == "SECTIONCUT \"CPM-SC2\" DEFINEDBY \"Group\" GROUP \"CPM-G\" CUTFOR \"Wall Design\" X 1 Y 2 Z 3 DESIGNANGLE 30 CUTSIDE \"Top\"", line);
            }
            finally { File.Delete(output); }
        });

        yield return ("edb save: a pier label renamed in place and the last one deleted, against ETABS 23.2's 162 and 163", () =>
        {
            // Rename: P2 of 163 to CPM-P9; the record keeps its place and GUID, the name alone changes.
            var (r, output) = SaveTo(e163, Edited(EdbSave.Open(e163), t => t.Replace("PIERNAME  \"P2\"", "PIERNAME  \"CPM-P9\"", StringComparison.Ordinal).Replace("PIERNAME \"P2\"", "PIERNAME \"CPM-P9\"", StringComparison.Ordinal)), "pier-rename");
            try
            {
                Check(r.Written, "rename not written: " + Joined(r.Refused));
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(e163)).Where(d => d.Section == 8).ToList();
                Check(diffs.Count == 1 && diffs[0].Path.EndsWith("/Name", StringComparison.Ordinal) && diffs[0].Ours.Contains("CPM-P9", StringComparison.Ordinal), Joined(diffs.Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
                Check(EdbSave.Differences(EdbSave.Open(output), EdbSave.Open(e163)).Count(d => d.Contains("PIERNAME", StringComparison.Ordinal)) == 2, "the read-back has the new name");
            }
            finally { File.Delete(output); }
            // Delete: P2 of 163 (last, on nothing) taken away gives 162's pier list back.
            (r, output) = SaveTo(e163, Edited(EdbSave.Open(e163), t => string.Join("\n", t.Split('\n').Where(l => !l.Contains("PIERNAME  \"P2\"", StringComparison.Ordinal) && !l.Contains("PIERNAME \"P2\"", StringComparison.Ordinal)))), "pier-delete");
            try
            {
                Check(r.Written, "delete not written: " + Joined(r.Refused));
                var left = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(e162)).Where(d => d.Section == 8 && d.Path.StartsWith("/9", StringComparison.Ordinal)).ToList();
                Check(left.Count == 0, Joined(left.Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
            }
            finally { File.Delete(output); }
            // P1, the first, labels the wall (127): named, not written.
            (r, output) = SaveTo(e163, Edited(EdbSave.Open(e163), t => string.Join("\n", t.Split('\n').Where(l => !l.Contains("PIERNAME  \"P1\"", StringComparison.Ordinal) && !l.Contains("PIERNAME \"P1\"", StringComparison.Ordinal)))), "pier-first");
            File.Delete(output);
            Check(!r.Written && Joined(r.Refused).Contains("pier label P1", StringComparison.Ordinal), "P1: " + Joined(r.Refused));
        });

        yield return ("edb save: the only spandrel label deleted leaves the free S1 of a new model and is said; one made multistory is written as ETABS 23.2's E1 has it", () =>
        {
            var (r, output) = SaveTo(q00, Edited(EdbSave.Open(q00), t => string.Join("\n", t.Split('\n').Where(l => !l.Contains("SPANDRELNAME", StringComparison.Ordinal)))), "spandrel-delete");
            // Refused until 2026-12-24, when Ahmed asked for every case closed: ETABS always keeps one label.
            Check(r.Written && r.Refused.Count == 0, Joined(r.Refused));
            Check(ProgramModel.Open(output).Section(8).Items![10].Items!.Select(x => x.Field("Name")!.Text).SequenceEqual(["S1"]), "S1 alone is left");
            File.Delete(output);
            var m = EdbSave.Open(q00);
            StructureExtras.Set(m, StructureExtras.SpandrelTable, "S1", new Dictionary<string, string> { ["MultiStory"] = "Yes" });
            (r, output) = SaveTo(q00, m, "spandrel-multi");
            try
            {
                Check(r.Written && r.Refused.Count == 0, "multistory refused: " + Joined(r.Refused));
                var left = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(q00)).ToList();
                Check(left.Count == 1 && left[0].Path.EndsWith("/3", StringComparison.Ordinal) && left[0].Ours.Contains("-1", StringComparison.Ordinal), "the label's one field: " + Joined(left.Select(d => $"{d.Section} {d.Path}: {d.Ours} | {d.Theirs}")));
            }
            finally { File.Delete(output); }
        });

        yield return ("edb save: master and similar stories written into the fields ETABS 23.2's 00-base holds them in", () =>
        {
            // Off: Story2 no longer a master, Story1 similar to none; then on again from that file: Q00's records back.
            var off = EdbSave.Open(q00);
            foreach (var st in off.Stories) StoryGridOptions.SetMaster(st, false, null);
            var (r, first) = SaveTo(q00, off, "story-off");
            try
            {
                Check(r.Written, "off not written: " + Joined(r.Refused));
                var text = E2kWriter.Write(EdbSave.Open(first));
                Check(!text.Contains("MASTERSTORY", StringComparison.Ordinal) && !text.Contains("SIMILARTO", StringComparison.Ordinal), "read back still has a master or similar story");
                var on = EdbSave.Open(first);
                StoryGridOptions.SetMaster(on.Stories.Single(s => s.Name == "Story2"), true, null);
                StoryGridOptions.SetMaster(on.Stories.Single(s => s.Name == "Story1"), false, "Story2");
                var (r2, second) = SaveTo(first, on, "story-on");
                try
                {
                    Check(r2.Written, "on not written: " + Joined(r2.Refused));
                    var left = ProgramFileDiff.Of(ProgramModel.Open(second), ProgramModel.Open(q00)).Where(d => d.Section == 1 && d.Path.StartsWith("/33/", StringComparison.Ordinal)).ToList();
                    Check(left.Count == 0, Joined(left.Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
                }
                finally { File.Delete(second); }
            }
            finally { File.Delete(first); }
        });

        yield return ("edb save: a story's splice is named; its colour goes into the bytes ETABS 23.2's S01 shows", () =>
        {
            var m = EdbSave.Open(q00);
            StoryGridOptions.SetSplices(m, [("Story1", true, 1500, null)]);
            var (r, output) = SaveTo(q00, m, "story-splice");
            File.Delete(output);
            // Written since the splice story's own step (EdbEdits.Stories.cs); refused by name before it.
            Check(r.Written && r.Edits.Any(x => x.Contains("story Story1: a splice story, splice height 1500", StringComparison.Ordinal)), Joined(r.Edits) + " / " + Joined(r.Refused));
            foreach (var (given, number) in new[] { ("#ff8000", 0x0080FF), ("Cyan", 16776960) })
            {
                m = EdbSave.Open(q00);
                StoryGridOptions.SetSplices(m, [("Story2", false, 0, given)]);
                (r, output) = SaveTo(q00, m, "story-colour");
                try
                {
                    Check(r.Written, given + " not written: " + Joined(r.Refused));
                    var ours = ProgramModel.Open(output);
                    Check(EdbEdits.StoryColourOf(ours, "Story2") == number, $"{given}: {EdbEdits.StoryColourOf(ours, "Story2")}");
                    // Only Story2's colour bytes differ from Q00 in the stories.
                    var left = ProgramFileDiff.Of(ours, ProgramModel.Open(q00)).Where(d => d.Section == 1 && d.Path.StartsWith("/33/", StringComparison.Ordinal)).ToList();
                    Check(left.Count == 1 && left[0].Path.EndsWith("/22", StringComparison.Ordinal), Joined(left.Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
                }
                finally { File.Delete(output); }
            }
            Check(EdbEdits.ColourNumber("Red") == 255 && EdbEdits.ColourNumber("#0000ff") == 16711680 && EdbEdits.ColourNumber("nonsense") is null, "colour numbers");
        });

        yield return ("edb save: a floor reversed or reshaped is named, never called nothing to save", () =>
        {
            var m = EdbSave.Open(q00);
            var f1 = m.Areas.Single(a => a.Label == "F1");
            f1.PointNames.Reverse();
            var (r, output) = SaveTo(q00, m, "area-reverse");
            File.Delete(output);
            Check(!r.Written && Joined(r.Refused).Contains("reversing area F1 at Story2", StringComparison.Ordinal), Joined(r.Refused));
        });

        yield return ("edb save: active degrees of freedom and the merge tolerance, as ETABS 23.2 saved edits3 101 and 111", () =>
        {
            var e101 = Path.Combine(samples, "edits3", "101-dof-plane-XZ.EDB");
            var e111 = Path.Combine(samples, "edits3", "111-tolerance-merge-0.002.EDB");
            if (!File.Exists(e101) || !File.Exists(e111)) return;
            var m = EdbSave.Open(q00);
            (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))["Analysis Options - Active Degrees of Freedom"] = [new() { ["UX"] = "Yes", ["UY"] = "No", ["UZ"] = "Yes", ["RX"] = "No", ["RY"] = "Yes", ["RZ"] = "No" }];
            m.DefinitionTables["Preferences - Tolerance"] = [new() { ["MergeTol"] = "2" }];
            var (r, output) = SaveTo(q00, m, "options");
            try
            {
                Check(r.Written, "not written: " + Joined(r.Refused));
                var (ours, dof, tol) = (ProgramModel.Open(output), ProgramModel.Open(e101), ProgramModel.Open(e111));
                static string Flags(ProgramModel p) => string.Join(",", p.Section(1).All("RunArray").Single().Field("ActiveDOF")!.Items!.Select(x => x.Number));
                Check(Flags(ours) == Flags(dof), Flags(ours) + " | " + Flags(dof));
                static double Merge(ProgramModel p) => p.Section(1).Items!.First(v => v.Class == "DimensionData").Items![1].Double;
                Check(Merge(ours) == Merge(tol) && Merge(ours) == 2, Merge(ours) + " | " + Merge(tol));
                var text = E2kWriter.Write(EdbSave.Open(output));
                Check(text.Contains("ACTIVEDOF \"UX UZ RY\"", StringComparison.Ordinal) || System.Text.RegularExpressions.Regex.IsMatch(text, @"ACTIVEDOF\s+""UX UZ RY"""), "ACTIVEDOF read back");
            }
            finally { File.Delete(output); }
        });

        yield return ("edb save: curved objects and user meshes are named object by object", () =>
        {
            var m = EdbSave.Open(q00);
            m.Curves = [new CurveData { Kind = "line", Label = "B1", Story = "Story2", Type = "Circular Curve", Points = [[0, 0, 6000], [6000, 0, 6000], [3000, 1000, 6000]] },
                new CurveData { Kind = "area", Label = "F1", Story = "Story2", Edge = 1, Type = "Circular Curve", Points = [[0, 0, 6000], [6000, 0, 6000], [3000, -1000, 6000]] }];
            m.UserMeshes = [new UserMesh { Label = "F1", Story = "Story2", Points = [[0, 0, 6000], [1, 0, 6000], [1, 1, 6000], [0, 1, 6000]], Quads = [[1, 2, 3, 4]] }];
            var (r, output) = SaveTo(q00, m, "curves");
            File.Delete(output);
            var said = Joined(r.Refused);
            Check(!r.Written, "written");
            // A level beam's circular arc is written since F1 (ETABS 23.2 Ultimate, 2026-12-14: CurveData type 1), so it is no
            // longer named; the user mesh on a floor the file has still is.
            Check(!said.Contains("curving beam B1 at Story2", StringComparison.Ordinal), said);
            // A floor edge's arc is written since G05 (ETABS 23.2 Ultimate, 2026-12-14), so it is no longer named either.
            Check(!said.Contains("curving edge 1 of floor F1 at Story2", StringComparison.Ordinal), said);
            Check(said.Contains("a user mesh on floor F1 at Story2 (4 points, 1 quads", StringComparison.Ordinal), said);
            Check(!said.Contains("LINECURVEDATA", StringComparison.Ordinal) && !said.Contains("AREAUSERMESH", StringComparison.Ordinal), "lines listed instead: " + said);
        });
    }
}
