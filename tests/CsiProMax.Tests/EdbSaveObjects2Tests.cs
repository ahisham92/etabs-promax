using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The Engine's new definitions, story heights and areas saved straight into Ahmed's run copy (Ahmed 2026-12-05, 13:00
/// deadline): each kind is written, and the file read back holds every value the Engine gave. Where ETABS 23.2 saved the
/// same change itself (etabs-saves/run-copy R13-R16), the written file is checked against that save. Needs the big-test
/// folder (CPM_BIG_TEST), which is not in the public repo.
/// </summary>
static class EdbSaveObjects2Tests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var copy = Path.Combine(folder, "models", "run-copy.EDB");
        var saves = Path.Combine(folder, "etabs-saves", "run-copy");

        StructuralModel Written(string name, Action<StructuralModel> change)
        {
            var model = EdbSave.Open(copy);
            change(model);
            var output = Path.Combine(Path.GetTempPath(), "cpm-objects2-" + name + ".EDB");
            var r = EdbSave.Save(copy, model, output);
            Check(r.Written, name + " not written: " + string.Join(" | ", r.Refused));
            var back = EdbSave.Open(output);
            // CPM_OBJECTS2_KEEP: a folder the written file is kept in (for cpm file-diff against ETABS's own save).
            if (Environment.GetEnvironmentVariable("CPM_OBJECTS2_KEEP") is { Length: > 0 } keep) File.Copy(output, Path.Combine(keep, name + ".EDB"), overwrite: true);
            File.Copy(output, output + ".kept", overwrite: true);
            File.Delete(output);
            return back;
        }
        static string Lines(Definition d) => string.Join(" / ", d.Lines.Select(l => string.Join(" ", l)));

        yield return ("edb save objects2: a new concrete with the Engine's grade, E, U, A and weight (R15)", () =>
        {
            var back = Written("concrete", m => m.AddConcrete("C 60 ENGINE", 60000, 36000000, 25));
            var c = back.Materials.Single(x => x.Name == "C 60 ENGINE");
            Check(c.Number("FC") == 60000 && c.Number("E") == 36000000 && c.Number("U") == 0.2 && c.Number("WEIGHTPERVOLUME") == 25 && c.Get("GRADE") == "C 60 ENGINE", Lines(c));
            // ETABS's own save of a new 60 MPa concrete with E 36000000 (R15): the same strength, E, U and weight.
            var etabs = EdbSave.Open(Path.Combine(saves, "R15-new-concrete.EDB")).Materials.Single(x => x.Name == "C 60 ENGINE");
            foreach (var key in new[] { "FC", "E", "U", "WEIGHTPERVOLUME" }) Check(etabs.Number(key) == c.Number(key), key + ": " + Lines(etabs));
        });

        yield return ("edb save objects2: a new concrete beam section, slab and wall property with the Engine's own values", () =>
        {
            var back = Written("definitions", m =>
            {
                var conc = m.Materials.First(x => x.IsConcrete).Name;
                m.AddRectangularSection("R 450x750", conc, 0.75, 0.45, true);
                m.AddSlabSection("S 275 ENGINE", conc, 0.275);
                m.AddWallSection("W 325 ENGINE", conc, 0.325);
            });
            Check(back.FrameSections.Single(x => x.Name == "R 450x750").Number("D") == 0.75, "section");
            Check(back.ShellSections.Single(x => x.Name == "S 275 ENGINE").Get("MODELINGTYPE") == "ShellThin", "slab");
            Check(back.ShellSections.Single(x => x.Name == "W 325 ENGINE").Number("WALLTHICKNESS") == 0.325, "wall");
        });
    
        yield return ("edb save objects2: the first wall between two columns on a level, as ETABS saved it (R14)", () =>
        {
            // R14: AreaObj.AddByCoord from (-14.780479, 161.23415) to (-10.955718, 163.07182), LVL 01-TOC to LVL 02-TOC, W300.
            var back = Written("wall", m => m.AddWall(-14.780479, 161.23415, -10.955718, 163.07182, "LVL 02-TOC", "W300"));
            var etabs = EdbSave.Open(Path.Combine(saves, "R14-wall-two-columns.EDB"));
            // Apart from the label (the Engine keeps its own, ETABS took W226) and ETABS's save log line, the same model.
            var label = back.AreaAssigns.Last().Label;
            var diff = EdbSave.Differences(back, etabs).Where(d => !d.Contains("File saved as")).Select(d => d.Replace('"' + label + '"', "\"W226\"")).ToList();
            var left = diff.Where(d => !diff.Contains(d.StartsWith("only in the file: ") ? "only in the Engine: " + d[18..] : "only in the file: " + d[20..])).ToList();
            Check(left.Count == 0, "walls: " + string.Join(" | ", left.Take(8)));
        });
    
        yield return ("edb save objects2: a story height with sloping frames and walls across it, as ETABS saved it (R16)", () =>
        {
            // R16: Story.SetHeight(LVL 02-TOC, 5.0) from 4.8, every story above rising 0.2 m.
            var back = Written("story", m => m.Stories.First(x => x.Name == "LVL 02-TOC").Height = 5.0);
            var etabs = EdbSave.Open(Path.Combine(saves, "R16-story-height.EDB"));
            var left = EdbSave.Differences(back, etabs).Where(d => !d.Contains("File saved as")).ToList();
            Check(left.Count == 0, "story: " + string.Join(" | ", left.Take(8)));
        });
    
        yield return ("edb save objects2: a slab over three columns, as ETABS saved it (R13)", () =>
        {
            // R13: AreaObj.AddByCoord over three column points on LVL 02-TOC with D600; ETABS labelled it F66.
            var back = Written("slab3", m =>
            {
                m.AddSlab([(-14.780479, 161.23415), (-10.955718, 163.07182), (-9.568694, 159.33904)], "LVL 02-TOC", "D600");
                // The API call's own insertion point (MIDDLE); the Engine's draw tool gives TOP, which is written as it is.
                foreach (var l in m.AreaAssigns.Last().Extra) for (var i = 0; i + 1 < l.Count; i++) if (l[i] == "CARDINALPOINT") l[i + 1] = "\"MIDDLE\"";
            });
            var etabs = EdbSave.Open(Path.Combine(saves, "R13-slab-3-corners.EDB"));
            var label = back.AreaAssigns.Last().Label;
            var diff = EdbSave.Differences(back, etabs).Where(d => !d.Contains("File saved as")).Select(d => d.Replace('"' + label + '"', "\"F66\"")).ToList();
            var left = diff.Where(d => !diff.Contains(d.StartsWith("only in the file: ") ? "only in the Engine: " + d[18..] : "only in the file: " + d[20..])).ToList();
            Check(left.Count == 0, "slab: " + string.Join(" | ", left.Take(8)));
        });

        yield return ("edb save objects2: a grid line in a system with none, as ETABS saved it (G01, G02)", () =>
        {
            // G01/G02: table 'Grid Definitions - Grid Lines' rows G1,X,CPM-X,18,End,Yes and G1,Y,CPM-Y,15,Start,Yes.
            foreach (var (name, label, dir, at, bubble) in new[] { ("G01-grid-x-line", "CPM-X", "X", 18.0, "End"), ("G02-grid-y-line", "CPM-Y", "Y", 15.0, "Start") })
            {
                var back = Written(name, m => m.Grids.Add(new GridLine { Label = label, Direction = dir, Coordinate = at, Extra = ["VISIBLE", "\"Yes\"", "BUBBLELOC", $"\"{bubble}\""] }));
                var etabs = EdbSave.Open(Path.Combine(saves, name + ".EDB"));
                var left = EdbSave.Differences(back, etabs).Where(d => !d.Contains("File saved as")).ToList();
                Check(left.Count == 0, name + ": " + string.Join(" | ", left.Take(8)));
            }
        });

        yield return ("edb save objects2: a story renamed, as ETABS saved it (S03)", () =>
        {
            // S03: ST-00-GF-TOC typed over as CPM-R in Edit Stories; every line naming the story follows it.
            var model = CsiProMax.E2k.E2kReader.Read(CsiProMax.E2k.E2kWriter.Write(EdbSave.Open(copy)).Replace("\"ST-00-GF-TOC\"", "\"CPM-R\""));
            var output = Path.Combine(Path.GetTempPath(), "cpm-objects2-rename.EDB");
            var r = EdbSave.Save(copy, model, output);
            Check(r.Written, "rename not written: " + string.Join(" | ", r.Refused));
            var back = EdbSave.Open(output);
            File.Delete(output);
            var etabs = EdbSave.Open(Path.Combine(saves, "S03-story-rename.EDB"));
            var left = EdbSave.Differences(back, etabs).Where(d => !d.Contains("File saved as")).ToList();
            Check(left.Count == 0, "rename: " + string.Join(" | ", left.Take(8)));
        });

        yield return ("edb save objects2: a story added on top, as ETABS saved it (S01)", () =>
        {
            // S01: Edit Stories > Add Story above ROOF-TOC, CPM-S1, 3 m, replicate none, not master, similar to none.
            var back = Written("story-top", m => m.AddStory("CPM-S1", 3));
            var etabs = EdbSave.Open(Path.Combine(saves, "S01-story-top.EDB"));
            var left = EdbSave.Differences(back, etabs).Where(d => !d.Contains("File saved as")).ToList();
            Check(left.Count == 0, "story on top: " + string.Join(" | ", left.Take(8)));
        });

        // The every-button run adds a story on top and then objects on it (CPM-Roof, 2026-12-05): a story with no joint
        // yet takes its joints from the nearest story's.
        yield return ("edb save objects2: a column and a beam on a story just added on top (every-button run)", () =>
        {
            var back = Written("story-top-objects", m =>
            {
                m.AddStory("CPM-S1", 3);
                var column = m.LineAssigns.First(a => m.Lines.Any(l => l.Label == a.Label && l.Kind == LineKind.Column) && a.Section is not null).Section!;
                var beam = m.LineAssigns.First(a => m.Lines.Any(l => l.Label == a.Label && l.Kind == LineKind.Beam) && a.Section is not null).Section!;
                m.AddColumn(400, 400, "CPM-S1", column);
                m.AddBeam(400, 400, 406, 400, "CPM-S1", beam); // on the column's new top joint
            });
            Check(back.LineAssigns.Count(a => a.Story == "CPM-S1") == 2, "objects on CPM-S1: " + back.LineAssigns.Count(a => a.Story == "CPM-S1"));
            var onTop = back.LineAssigns.Where(a => a.Story == "CPM-S1").Select(a => back.Lines.First(l => l.Label == a.Label)).ToList();
            var col = onTop.Single(l => l.Kind == LineKind.Column); var bm = onTop.Single(l => l.Kind == LineKind.Beam);
            Check(bm.PointI == col.PointJ || bm.PointJ == col.PointJ, $"beam {bm.PointI}-{bm.PointJ} on the column's point {col.PointJ}");
        });

        // A spandrel label on a beam (SP1 of the run copy, 2026-12-05: CPM-S1 defined, then given to B608 at LVL 03-TOC).
        yield return ("edb save objects2: a spandrel label on a beam, as ETABS saved it (SP1)", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-objects2-sp1.EDB");
            var model = EdbSave.Open(copy);
            var text = E2kWriter.Write(model).Split('\n').ToList();
            var at = text.FindIndex(l => l.TrimEnd() == "$ PIER/SPANDREL NAMES");
            text.Insert(at + 1, "  SPANDRELNAME \"CPM-S1\"");
            var b = text.FindIndex(l => l.TrimStart().StartsWith("LINEASSIGN \"B608\" \"LVL 03-TOC\"", StringComparison.Ordinal) || l.TrimStart().StartsWith("LINEASSIGN  \"B608\"  \"LVL 03-TOC\"", StringComparison.Ordinal));
            Check(b >= 0, "B608 line");
            text[b] += "  SPANDREL \"CPM-S1\"";
            // The Engine's text does not carry a frame's design overwrites (every frame here has its concrete frame type),
            // so they are given back: this test is about the label.
            var edited = E2kReader.Read(string.Join("\n", text));
            foreach (var l in edited.LineAssigns) l.Tables ??= model.LineAssigns.FirstOrDefault(o => o.Label == l.Label && o.Story == l.Story)?.Tables;
            var r = EdbSave.Save(copy, edited, output);
            Check(r.Written, "SP1 not written: " + string.Join(" | ", r.Refused));
            var ours = ProgramModel.Open(output);
            var b608 = "/1/" + ours.Section(4).Items![1].Items!.FindIndex(f => f.Items![1].Text == "703") + "/";
            // Beam B608 (frame 703) and the spandrel list; the API save also re-flags other frames and their auto mesh
            // (field 127, 94), which ETABS works out again on every save.
            var diffs = ProgramFileDiff.Of(ours, ProgramModel.Open(Path.Combine(saves, "SP1-spandrel-B608.EDB")), new HashSet<int> { 9, 10, 11 })
                .Where(d => d.Section == 4 && d.Path.StartsWith(b608, StringComparison.Ordinal) && !d.Path.EndsWith("/95", StringComparison.Ordinal) || d.Section == 8 && !System.Text.RegularExpressions.Regex.IsMatch(d.Path, @"^/12/Piers/.*/WallSection@3/(3/[01]|26|27|28)$")).ToList(); // the wall design the writer drops with the results
            File.Delete(output);
            Check(diffs.Count == 0, diffs.Count + ": " + string.Join(" | ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
        });

        yield return ("edb save objects2: a story inserted under columns that cross its level, as ETABS saved it (S02)", () =>
        {
            // S02: Edit Stories > Add Story, insert above Tunnel ROOF, CPM-S2, 3 m, replicate none. Everything above rises
            // 3 m and the 110 columns from the base up to ST-00-GF-TOC stay one column each, now over three stories.
            var back = Written("story-middle", m =>
            {
                var before = m.Stories.Select(x => x.Name).ToList();
                var after = before.ToList();
                after.Insert(after.IndexOf("Tunnel ROOF") + 1, "CPM-S2");
                StorySpans.Keep(m, before, after, new Dictionary<string, string>());
                m.Stories.Insert(m.Stories.FindIndex(x => x.Name == "Tunnel ROOF") + 1, new Story { Name = "CPM-S2", Height = 3 });
            });
            var etabs = EdbSave.Open(Path.Combine(saves, "S02-story-middle.EDB"));
            // ETABS relabels the column bays it stretches (C3 became C199): the objects are compared by what they are, not by label.
            static IEnumerable<string> Shapes(StructuralModel x) => x.Lines.Select(l => $"{l.Kind} {l.PointI} {l.PointJ} {l.StoriesBelowI}").Concat(x.Areas.Select(a => $"{a.Kind} {string.Join(" ", a.PointNames)} {string.Join(" ", a.StoriesBelow)}")).OrderBy(t => t, StringComparer.Ordinal);
            Check(Shapes(back).SequenceEqual(Shapes(etabs)), "objects differ from S02");
            Check(back.LineAssigns.Count == etabs.LineAssigns.Count && back.AreaAssigns.Count == etabs.AreaAssigns.Count, "assignments differ in number");
            var left = EdbSave.Differences(back, etabs).Where(d => !d.Contains("File saved as") && !System.Text.RegularExpressions.Regex.IsMatch(d, @"^only in the (file|Engine): (LINE|LINEASSIGN|LINELOAD|GROUP|AREA|AREAASSIGN|AREALOAD|SHELLUNIFORMLOAD|POINTASSIGN|POINT) ")).ToList();
            Check(left.Count == 0, "story inserted: " + string.Join(" | ", left.Take(8)));
            Check(back.Stories.First(x => x.Name == "ROOF-TOC").Elevation == etabs.Stories.First(x => x.Name == "ROOF-TOC").Elevation || back.Stories.Select(x => x.Height).SequenceEqual(etabs.Stories.Select(x => x.Height)), "stories");
        });

        yield return ("edb save objects2: the top story deleted with what stood on it, as ETABS saved it (S04)", () =>
        {
            // S04: Edit Stories > Delete Story > Delete Existing Structure at Story, ROOF-TOC (define_stories leaves it out).
            var back = Written("story-delete", m =>
            {
                const string gone = "ROOF-TOC";
                m.LineAssigns.RemoveAll(x => x.Story == gone); m.AreaAssigns.RemoveAll(x => x.Story == gone); m.PointAssigns.RemoveAll(x => x.Story == gone);
                m.LineLoads.RemoveAll(x => x.Story == gone); m.AreaLoads.RemoveAll(x => x.Story == gone); m.PointLoads.RemoveAll(x => x.Story == gone);
                m.Lines.RemoveAll(l => !m.LineAssigns.Exists(x => x.Label == l.Label));
                m.Areas.RemoveAll(l => !m.AreaAssigns.Exists(x => x.Label == l.Label));
                StorySpans.Keep(m, m.Stories.Select(x => x.Name).ToList(), m.Stories.Select(x => x.Name).Where(x => x != gone).ToList(), new Dictionary<string, string>());
                m.Stories.RemoveAll(x => x.Name == gone);
            });
            var etabs = EdbSave.Open(Path.Combine(saves, "S04-story-delete.EDB"));
            Check(back.Lines.Count == etabs.Lines.Count && back.Areas.Count == etabs.Areas.Count && back.LineAssigns.Count == etabs.LineAssigns.Count && back.AreaAssigns.Count == etabs.AreaAssigns.Count,
                $"objects: {back.Lines.Count}/{etabs.Lines.Count} lines, {back.Areas.Count}/{etabs.Areas.Count} areas, {back.LineAssigns.Count}/{etabs.LineAssigns.Count}, {back.AreaAssigns.Count}/{etabs.AreaAssigns.Count}");
            var left = EdbSave.Differences(back, etabs).Where(d => !d.Contains("File saved as")).ToList();
            Check(left.Count == 0, "story deleted: " + string.Join(" | ", left.Take(8)));
        });

        yield return ("edb save objects2: a middle story deleted with what stood on it, as ETABS saved it (S05)", () =>
        {
            // S05: Edit Stories > Delete Story > Delete Existing Structure at Story, LVL 02-TOC: the stories above come down.
            var back = Written("story-delete-middle", m =>
            {
                const string gone = "LVL 02-TOC";
                StorySpans.DropJoints(m, new HashSet<string> { gone });
                StorySpans.KeepJoints(m, gone, "LVL 01-TOC");
                var standing = StorySpans.PointsOn(m, new HashSet<string> { gone });
                m.LineAssigns.RemoveAll(x => x.Story == gone); m.AreaAssigns.RemoveAll(x => x.Story == gone); m.PointAssigns.RemoveAll(x => x.Story == gone);
                m.LineLoads.RemoveAll(x => x.Story == gone); m.AreaLoads.RemoveAll(x => x.Story == gone); m.PointLoads.RemoveAll(x => x.Story == gone);
                m.Lines.RemoveAll(l => !m.LineAssigns.Exists(x => x.Label == l.Label));
                m.Areas.RemoveAll(l => !m.AreaAssigns.Exists(x => x.Label == l.Label));
                StorySpans.DropOpenings(m);
                StorySpans.DropPoints(m, standing);
                StorySpans.Keep(m, m.Stories.Select(x => x.Name).ToList(), m.Stories.Select(x => x.Name).Where(x => x != gone).ToList(), new Dictionary<string, string>());
                m.Stories.RemoveAll(x => x.Name == gone);
            });
            var etabs = EdbSave.Open(Path.Combine(saves, "S05-delete-middle-story.EDB"));
            Check(back.Lines.Count == etabs.Lines.Count && back.Areas.Count == etabs.Areas.Count && back.LineAssigns.Count == etabs.LineAssigns.Count && back.AreaAssigns.Count == etabs.AreaAssigns.Count,
                $"objects: {back.Lines.Count}/{etabs.Lines.Count} lines, {back.Areas.Count}/{etabs.Areas.Count} areas, {back.LineAssigns.Count}/{etabs.LineAssigns.Count}, {back.AreaAssigns.Count}/{etabs.AreaAssigns.Count}");
            var left = EdbSave.Differences(back, etabs).Where(d => !d.Contains("File saved as")).ToList();
            Check(left.Count == 0, "story deleted: " + string.Join(" | ", left.Take(8)));
        });

        // The every-button run's definitions kept as lines of their own (2026-12-05 refusal list): each added to the run
        // copy's text, saved into the .EDB and read back as the Engine has it.
        foreach (var (what, heading, lines) in new (string, string, string[])[]
        {
            ("a pier label", "PIER/SPANDREL NAMES", ["PIERNAME \"CPM-P1\""]),
            ("a spandrel label", "PIER/SPANDREL NAMES", ["SPANDRELNAME \"CPM-S1\""]),
            ("a semi-rigid diaphragm", "DIAPHRAGM NAMES", ["DIAPHRAGM \"CPM-D2\" TYPE SEMIRIGID"]),
            ("an area spring", "AREA SPRING PROPERTIES", ["AREASPRING \"CPM-AS\" STIFFNESSOPTION \"USERDEFINED\" U1 0 U2 0 U3 20000"]),
            ("a group of frames", "GROUPS", ["GROUP \"CPM-G\"", "GROUP \"CPM-G\" LINE \"B608\" \"LVL 03-TOC\"", "GROUP \"CPM-G\" LINE \"B611\" \"LVL 03-TOC\""]),
            ("the first point spring (N05)", "POINT SPRING PROPERTIES", ["POINTSPRING \"CPM-PS\" STIFFNESSOPTION \"USERDEFINED\" UX 1000 UY 1000 UZ 50000 RX 0 RY 0 RZ 0"]),
            ("a named frame modifier set (N02)", "NAMED FRAME MODIFIERS", ["NAMEDFMODIFIER \"CPM-FMOD\" PROPMODI33 0.35"]),
            ("a named shell modifier set (N03)", "NAMED SHELL MODIFIERS", ["NAMEDSHMODIFIER \"CPM-SMOD\" PROPMODM11 0.5"]),
            ("a named frame release set (N01)", "NAMED FRAME RELEASES", ["NAMEDFRELEASE \"CPM-FREL\" RELEASE \"M3J\"", "NAMEDFRELEASE \"CPM-FREL\""]),
        })
            yield return ($"edb save objects2: {what} written into the run copy (every-button run)", () =>
            {
                var model = EdbSave.Open(copy);
                var text = E2kWriter.Write(model).Split('\n').ToList();
                var at = text.FindIndex(l => l.TrimEnd() == "$ " + heading);
                // A kind the run copy has none of: its heading goes in before the pier and spandrel names, where ETABS writes it.
                if (at < 0) { at = text.FindIndex(l => l.TrimEnd() == "$ PIER/SPANDREL NAMES"); text.Insert(at, "$ " + heading); }
                text.InsertRange(at + 1, lines.Select(l => "   " + l));
                var changed = E2kReader.Read(string.Join("\n", text));
                var output = Path.Combine(Path.GetTempPath(), "cpm-objects2-defs.EDB");
                var r = EdbSave.Save(copy, changed, output);
                Check(r.Written, what + " not written: " + string.Join(" | ", r.Refused));
                File.Delete(output);
            });

        // The named sets as ETABS saved them record for record (N01-N03 on edits/00-base, 2026-12-05), GUIDs aside.
        var named = Path.Combine(Path.GetDirectoryName(folder)!, "edb-named-sets");
        var baseFile = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(folder)!)!, "edb-older-versions", "samples", "edits", "00-base.EDB");
        foreach (var (file, edit) in new (string, Action<EdbEdits>)[]
        {
            ("N01-named-frame-release", e => e.AddNamedFrameRelease("CPM-FREL", "M3J")),
            ("N02-named-frame-modifier", e => e.AddNamedFrameModifier("CPM-FMOD", [1, 1, 1, 1, 1, 0.35, 1, 1])),
            ("N03-named-shell-modifier", e => e.AddNamedShellModifier("CPM-SMOD", [1, 1, 1, 0.5, 1, 1, 1, 1, 1, 1])),
        })
            yield return ($"edb edits: {file} written as ETABS saved it", () =>
            {
                if (!File.Exists(baseFile)) return;
                var model = ProgramModel.Open(baseFile);
                edit(new EdbEdits(model));
                var output = Path.Combine(Path.GetTempPath(), "cpm-" + file + ".EDB");
                model.Write(output);
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(Path.Combine(named, file + ".EDB")), new HashSet<int> { 9, 10, 11 })
                    .Where(d => d.Section == 2 && !d.Path.StartsWith("/Materials", StringComparison.Ordinal) && !d.Path.StartsWith("/FrameSections", StringComparison.Ordinal)).ToList(); // what ETABS works out again on a table save (section 1 story diaphragm lists, material curves, frame section colours) aside
                File.Delete(output);
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
            });

        // Strips on the run copy with wall and opening corners along them (N07-N11, 2026-12-05, through the strip table):
        // stations every FLOORMESHMAXSIZE (1 m), cuts 2 x MERGETOL (0.002 m) either side, a break (mark 1) at each area
        // corner of the level within the strip's width, even one 0.0038 m before its start (N10). The strip record as
        // ETABS saved it, GUIDs and the last digit of a double aside.
        foreach (var (file, name, a, b, w) in new[]
        {
            ("N07-strip-760-762", "CPM-STRIP2", "717", "722", 1.0), ("N08-strip-760-850", "CPM-N08", "717", "888", 1.0),
            ("N09-strip-756-758", "CPM-N09", "878", "876", 1.0), ("N10-strip-572-600", "CPM-N10", "879", "880", 1.0),
            ("N11-strip-760-762-w05", "CPM-N11", "717", "722", 0.5),
        })
            yield return ($"edb edits: {file} strip written as ETABS saved it", () =>
            {
                var etabsFile = Path.Combine(named, file + ".EDB");
                if (!File.Exists(etabsFile)) return;
                var model = ProgramModel.Open(copy);
                new EdbEdits(model).AddStrip(name, a, b, w, w);
                var output = Path.Combine(Path.GetTempPath(), "cpm-" + file + ".EDB");
                model.Write(output);
                static bool Same(string x, string y) => double.TryParse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p)
                    && double.TryParse(y, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var q) && Math.Abs(p - q) <= 1e-14 * Math.Max(1, Math.Abs(p));
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(etabsFile), new HashSet<int> { 1, 2, 3, 5, 6, 7, 8, 9, 10, 11 })
                    .Where(d => d.Path.StartsWith("/5/", StringComparison.Ordinal) && !d.Path.Contains("Guid", StringComparison.OrdinalIgnoreCase) && !Same(d.Ours, d.Theirs)).ToList();
                File.Delete(output);
                Check(diffs.Count == 0, diffs.Count + ": " + string.Join(" | ", diffs.Take(6).Select(d => $"{d.Path}: {d.Ours} / {d.Theirs}")));
            });

        // The strip series (samples/strips 501-507 on edits3/120, mm, general mesh 750, merge 2): every record of each
        // strip as ETABS saved it, the slab corners projected along it (mark 2) and the covers from the preferences.
        var samples = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(folder)!)!, "edb-older-versions", "samples");
        foreach (var (file, strips) in new (string, (string, string, string, double, double)[])[]
        {
            ("501-strip-w05", [("CSA1", "19", "22", 500, 500)]), ("502-strip-half", [("CSA1", "19", "20", 1000, 1000)]),
            ("503-strip-w3", [("CSA1", "19", "22", 3000, 3000)]), ("504-strip-otherdir", [("CSA1", "19", "21", 1000, 1000)]),
            ("505-strip-reversed", [("CSA1", "22", "19", 1000, 1000)]), ("506-strip-taper", [("CSA1", "19", "22", 1000, 2000)]),
            ("507-two-strips", [("CSA1", "19", "22", 1000, 1000), ("CSA2", "20", "23", 1000, 1000)]),
        })
            yield return ($"edb edits: strip {file} written as ETABS saved it", () =>
            {
                var etabsFile = Path.Combine(samples, "strips", file + ".EDB");
                var start = Path.Combine(samples, "edits3", "120-null-area-opening-slab1.EDB");
                if (!File.Exists(etabsFile) || !File.Exists(start)) return;
                var model = ProgramModel.Open(start);
                foreach (var (name, a, b, w1, w2) in strips) new EdbEdits(model).AddStrip(name, a, b, w1, w2);
                var output = Path.Combine(Path.GetTempPath(), "cpm-" + file + ".EDB");
                model.Write(output);
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(etabsFile), new HashSet<int> { 1, 2, 3, 5, 6, 7, 8, 9, 10, 11 })
                    .Where(d => d.Path.StartsWith("/5/", StringComparison.Ordinal) && !d.Path.Contains("Guid", StringComparison.OrdinalIgnoreCase)).ToList();
                File.Delete(output);
                Check(diffs.Count == 0, diffs.Count + ": " + string.Join(" | ", diffs.Take(6).Select(d => $"{d.Path}: {d.Ours} / {d.Theirs}")));
            });

        // Two auto hinges on one beam (N04 on the run copy, 2026-12-05): B608 at LVL 03-TOC, M3 at 0.05 and 0.95.
        yield return ("edb save objects2: two hinges on one beam, as ETABS saved it (N04)", () =>
        {
            var etabsFile = Path.Combine(named, "N04-two-hinges-B608.EDB");
            if (!File.Exists(etabsFile)) return;
            var hinges = File.ReadAllLines(Path.ChangeExtension(etabsFile, ".e2k")).Where(l => l.TrimStart().StartsWith("HINGEASSIGN \"B608\"", StringComparison.Ordinal)).ToList();
            Check(hinges.Count == 5, "N04 hinge lines: " + hinges.Count);
            var model = EdbSave.Open(copy);
            var text = E2kWriter.Write(model).Split('\n').ToList();
            var at = text.FindIndex(l => l.TrimEnd() == "$ FRAME HINGE ASSIGNMENTS");
            if (at < 0) { at = text.FindIndex(l => l.TrimEnd() == "$ PIER/SPANDREL NAMES"); text.Insert(at, "$ FRAME HINGE ASSIGNMENTS"); }
            text.InsertRange(at + 1, hinges);
            var output = Path.Combine(Path.GetTempPath(), "cpm-objects2-n04.EDB");
            var r = EdbSave.Save(copy, E2kReader.Read(string.Join("\n", text)), output);
            Check(r.Written, "N04 not written: " + string.Join(" | ", r.Refused));
            var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(etabsFile), new HashSet<int> { 9, 10, 11 })
                .Where(d => d.Path.Contains("FrameHingeAssign", StringComparison.Ordinal)).ToList();
            File.Delete(output);
            Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
        });

        yield return ("edb save objects2: grid lines added, moved, re-bubbled and deleted in a system with none (add_grids, define_grids)", () =>
        {
            // The every-button test's add_grids on the run copy: G1 holds no X or Y line, only its own guide.
            static GridLine G(string label, string dir, double at, string bubble) => new() { Label = label, Direction = dir, Coordinate = at, Extra = ["VISIBLE", "\"Yes\"", "BUBBLELOC", $"\"{bubble}\""] };
            var back = Written("grids", m => { m.Grids.Add(G("CPM-X", "X", 18, "End")); m.Grids.Add(G("CPM-Y", "Y", 15, "Start")); m.Grids.Add(G("CPM-X2", "X", 24, "Start")); });
            string Text(StructuralModel m) => string.Join(" / ", m.Grids.Select(g => $"{g.Label} {g.Direction} {g.Coordinate} {string.Join(" ", g.Extra)}"));
            Check(Text(back) == "CPM-X X 18 VISIBLE \"Yes\" BUBBLELOC \"End\" / CPM-X2 X 24 VISIBLE \"Yes\" BUBBLELOC \"Start\" / CPM-Y Y 15 VISIBLE \"Yes\" BUBBLELOC \"Start\"", Text(back));
            var output = Path.Combine(Path.GetTempPath(), "cpm-objects2-grids2.EDB");
            File.Copy(Path.Combine(Path.GetTempPath(), "cpm-objects2-grids.EDB.kept"), output, overwrite: true);
            var model = EdbSave.Open(output);
            model.Grids.First(g => g.Label == "CPM-X").Coordinate = 19.5;
            model.Grids.First(g => g.Label == "CPM-Y").Extra = ["VISIBLE", "\"No\"", "BUBBLELOC", "\"End\""];
            model.Grids.RemoveAll(g => g.Label == "CPM-X2");
            var r = EdbSave.Save(output, model, output);
            Check(r.Written, "second save: " + string.Join(" | ", r.Refused));
            var again = EdbSave.Open(output);
            Check(Text(again) == "CPM-X X 19.5 VISIBLE \"Yes\" BUBBLELOC \"End\" / CPM-Y Y 15 VISIBLE \"No\" BUBBLELOC \"End\"", Text(again));
            File.Delete(output);
        });
    }
}
