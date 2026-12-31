using System.Text.Json;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// A story deleted by the Engine's own Story Data (define_stories) and saved into the .EDB, top, middle and lowest, on Ahmed's
/// run copy and on 00-base (Ahmed 2026-12-23): written with nothing refused, and the file read back is the model the Engine
/// has. S04 and S05 (EdbSaveObjects2Tests) hold the top and a middle one against ETABS's own saves; ST2D and ST3D a
/// middle and the lowest one of a small model. Needs the big-test folder (CPM_BIG_TEST; CPM_00_BASE names 00-base when it is elsewhere).
/// </summary>
static class EdbStoryDeleteTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("story delete: columns of one label that run past the deleted story get a label of their own, with their load and group", PartedInEngine);
        yield return ("story delete: with its structure kept nothing moves, and loads, groups, openings and walls follow to the story above", KeptInEngine);
        // F01 to F03 of 2026-12-31 (ETABS 23.2 by hand): a wall and a column over two stories, Story1 and Story2 deleted with the structure kept.
        if (Environment.GetEnvironmentVariable("CPM_STORY_KEEP") is { Length: > 0 } keeps)
            foreach (var (save, gone, from) in new[] { ("F02", "Story1", "F01"), ("F03", "Story2", "F01"), ("F13", "Story1", "F13-0") })
                yield return ($"edb story delete: {gone} with its structure kept, as ETABS saved it ({save}; CPM_STORY_KEEP)", () => AsEtabs(Path.Combine(keeps, from + ".EDB"), Path.Combine(keeps, save + ".EDB"), gone, keep: true));
        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is not { Length: > 0 } folder) yield break;
        // ETABS 23.2's own saves of the delete (script ST1, 2026-12-23): ST1 before, ST2D Story2 deleted, ST3D Story1, the lowest, deleted, each
        // by Story Data > Delete Existing Structure at Story.
        var saves = Path.Combine(folder, "etabs-saves", "storydel");
        foreach (var (save, gone) in new[] { ("ST2D", "Story2"), ("ST3D", "Story1") })
            if (File.Exists(Path.Combine(saves, save + ".EDB")))
                yield return ($"edb story delete: {gone} under and past columns of one label, as ETABS saved it ({save})", () => AsEtabs(Path.Combine(saves, "ST1.EDB"), Path.Combine(saves, save + ".EDB"), gone));
        // The same two stories, by Keep Existing Structure at Story.
        foreach (var (save, gone) in new[] { ("ST2K", "Story2"), ("ST3K", "Story1") })
            if (File.Exists(Path.Combine(saves, save + ".EDB")))
                yield return ($"edb story delete: {gone} with its structure kept, as ETABS saved it ({save})", () => AsEtabs(Path.Combine(saves, "ST1.EDB"), Path.Combine(saves, save + ".EDB"), gone, keep: true));
        // The releases of ST1 (P at I, V2 at I, V3 at J, T at J on B1 to B4, by the API): taken off and given again, the records are ETABS's.
        if (File.Exists(Path.Combine(saves, "ST1.EDB")))
            yield return ("edb story delete: axial, shear and torsion releases as ETABS saved them (ST1)", () =>
            {
                var file = Path.Combine(saves, "ST1.EDB");
                var (names, model) = (EdbModel.E2kWithNames(ProgramFile.Read(file)).Names, ProgramModel.Open(file));
                var e = new EdbEdits(model);
                foreach (var (label, slot, end) in new[] { ("B1", 0, 1), ("B2", 1, 1), ("B3", 2, 2), ("B4", 3, 2) })
                {
                    var masks = new int[6]; masks[slot] = end;
                    e.SetFrameReleases(names.Frames[(label, "Story1")], new int[6], over: true);
                    e.SetFrameReleases(names.Frames[(label, "Story1")], masks, over: true);
                }
                var diffs = ProgramFileDiff.Of(model, ProgramModel.Open(file), new HashSet<int> { 9, 10, 11 }).ToList();
                Check(diffs.Count == 0, diffs.Count + ": " + string.Join(" | ", diffs.Take(12).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
            });
        var small = Environment.GetEnvironmentVariable("CPM_00_BASE") is { Length: > 0 } named ? named : Path.Combine(folder, "models", "etabs-small-00-base.EDB");
        foreach (var (file, of) in new[] { (small, "00-base"), (Path.Combine(folder, "models", "run-copy.EDB"), "the run copy") })
            foreach (var which in new[] { "top", "middle", "lowest" })
                if (File.Exists(file))
                    yield return ($"edb story delete: the {which} story of {of}, by Story Data", () => Delete(file, which));
        foreach (var (file, of) in new[] { (small, "00-base"), (Path.Combine(folder, "models", "run-copy.EDB"), "the run copy") })
            foreach (var which in new[] { "middle", "lowest" })
                if (File.Exists(file) && (which == "lowest" || file != small)) // 00-base has two stories: its middle one is the top
                    yield return ($"edb story delete: the {which} story of {of} with its structure kept", () => Delete(file, which, keep: true));
        foreach (var (what, gone, added) in new[] { ("one story", new[] { "LVL 02-TOC" }, false), ("two stories", new[] { "LVL 02-TOC", "LVL 03-TOC" }, false), ("a story inserted", Array.Empty<string>(), true) })
            if (File.Exists(Path.Combine(folder, "models", "run-copy.EDB")))
                yield return ($"edb story delete: a column label that runs past {what} at one level and not at another", () => Parted(Path.Combine(folder, "models", "run-copy.EDB"), gone, added));
    }

    static void PartedInEngine()
    {
        string[] names = ["Base", "S1", "S2", "S3", "S4", "S5"];
        var m = new StructuralModel { Stories = names.Select(n => new Story { Name = n, Height = 3 }).ToList() };
        m.Points.Add(new PlanPoint { Name = "1" });
        m.Lines.Add(new LineObject { Label = "C1", Kind = LineKind.Column, PointI = "1", PointJ = "1", StoriesBelowI = 2 });
        foreach (var s in new[] { "S3", "S4", "S5" })
        {
            m.LineAssigns.Add(new LineAssign { Label = "C1", Story = s });
            m.LineLoads.Add(new LineLoad { Object = "C1", Story = s });
        }
        m.Passthrough.Add(new RawSection { Heading = GroupDefs.Heading, Lines = ["  GROUP \"G\"  LINE \"C1\"  \"S3\"", "  GROUP \"G\"  LINE \"C1\"  \"S5\""] });
        // S2 goes: S3's column ran past it down to S1, S4's stood on it and comes down to S1, S5's stands on S3 as before.
        StorySpans.Keep(m, names, names.Where(n => n != "S2").ToList(), new Dictionary<string, string>());
        var said = string.Join("; ", m.Lines.Select(l => $"{l.Label} {l.StoriesBelowI}: {string.Join(" ", m.LineAssigns.Where(a => a.Label == l.Label).Select(a => a.Story))} / {string.Join(" ", m.LineLoads.Where(a => a.Object == l.Label).Select(a => a.Story))}"));
        Check(said == "C1 2: S4 S5 / S4 S5; C2 1: S3 / S3", said);
        Check(m.Passthrough[^1].Lines[0].Contains("\"C2\"") && m.Passthrough[^1].Lines[1].Contains("\"C1\""), string.Join(" | ", m.Passthrough[^1].Lines));
    }

    static void KeptInEngine()
    {
        StructuralModel Four()
        {
            var m = new StructuralModel { Target = ProgramOptions.Etabs, Stories = new[] { "Base", "S1", "S2", "S3" }.Select(n => new Story { Name = n, Height = n == "Base" ? 0 : 3 }).ToList() };
            foreach (var (n, x, y) in new[] { ("1", 0, 0), ("2", 6, 0), ("3", 6, 6) }) m.Points.Add(new PlanPoint { Name = n, X = x, Y = y });
            m.Lines.Add(new LineObject { Label = "C1", Kind = LineKind.Column, PointI = "1", PointJ = "1", StoriesBelowI = 1 });
            m.Lines.Add(new LineObject { Label = "B1", Kind = LineKind.Beam, PointI = "1", PointJ = "2" });
            m.Areas.Add(new AreaObject { Label = "W1", Kind = AreaKind.Wall, PointNames = ["2", "3", "3", "2"], StoriesBelow = [1, 1, 0, 0] });
            foreach (var s in new[] { "S1", "S2", "S3" })
            {
                m.LineAssigns.Add(new LineAssign { Label = "C1", Story = s }); m.LineAssigns.Add(new LineAssign { Label = "B1", Story = s });
                m.AreaAssigns.Add(new AreaAssign { Label = "W1", Story = s });
                m.LineLoads.Add(new LineLoad { Object = "B1", Story = s }); m.PointLoads.Add(new PointLoad { Object = "2", Story = s });
            }
            m.UnparsedLines["AREA CONNECTIVITIES"] = ["  AREA \"A1\"  AREA  3  \"1\"  \"2\"  \"3\"  0  0  0  "];
            m.AreaAssigns.Add(new AreaAssign { Label = "A1", Story = "S1" });
            m.Passthrough.Add(new RawSection { Heading = GroupDefs.Heading, Lines = ["  GROUP \"G\"  POINT \"1\"  \"S1\"", "  GROUP \"G\"  LINE \"B1\"  \"S1\"", "  GROUP \"G\"  AREA \"W1\"  \"S1\"", "  GROUP \"G\"  LINE \"B1\"  \"S2\""] });
            m.Passthrough.Insert(0, new RawSection { Heading = "STRIP OBJECT CONNECTIVITIES", Lines = ["  STRIP \"MS1\"  STORY \"S1\"  NUMSEGS 1  POINT \"1\"  WALEFT 1  WARIGHT 1", "  STRIP \"MS1\"  STORY \"S1\"  POINT \"2\"  WBLEFT 1  WBRIGHT 1",
                "  SUPPORTLINE \"1\"  \"S1\"  \"1\"  \"2\"", "  LINEGAUGEOBJECT \"1\"  \"S1\"  \"1\"  \"0\"  \"2\"  \"0\"", "  STRIP \"MS2\"  STORY \"S2\"  POINT \"2\"  WBLEFT 1  WBRIGHT 1"] });
            return m;
        }
        var m = Four();
        var was = Corners(m);
        var kept = StoryKeep.Apply(m, "S1") ?? throw new Exception("no story above S1");
        Check(kept.Objects == 4 && m.Stories.Count == 3 && m.Stories[1] is { Name: "S2", Height: 6 }, $"{kept.Objects} objects, {string.Join(" ", m.Stories.Select(s => $"{s.Name} {s.Height}"))}");
        Check(was.Order().SequenceEqual(Corners(m).Order()), "moved: " + string.Join(" | ", was.Except(Corners(m))));
        var points = string.Join(" ", m.Points.Select(p => $"{p.Name}:{p.X},{p.Y},{p.Below}"));
        Check(points == "1:0,0,0 2:6,0,0 3:6,6,0 4:0,0,3 5:6,0,3 6:6,6,3", points);
        var lines = string.Join("; ", m.LineAssigns.Select(a => m.Line(a.Label) is { } l ? $"{a.Label} {a.Story} {l.PointI} {l.PointJ} {l.StoriesBelowI}" : a.Label));
        Check(lines == "C2 S2 1 4 1; B2 S2 4 5 0; C3 S2 4 1 0; B1 S2 1 2 0; C1 S3 1 1 1; B1 S3 1 2 0", lines);
        Check(string.Join(" ", m.LineLoads.Select(l => l.Object + l.Story)) == "B2S2 B1S2 B1S3" && string.Join(" ", m.PointLoads.Select(l => l.Object + l.Story)) == "5S2 2S2 2S3", "loads");
        var groups = string.Join("|", m.Passthrough[^1].Lines.Select(l => string.Join(" ", l.Split(' ', StringSplitOptions.RemoveEmptyEntries))));
        Check(groups == "GROUP \"G\" POINT \"4\" \"S2\"|GROUP \"G\" LINE \"B2\" \"S2\"|GROUP \"G\" AREA \"W2\" \"S2\"|GROUP \"G\" LINE \"B1\" \"S2\"", groups);
        // Strips, support lines and gauges stay where they are too, on the kept points (F13, ETABS 23.2, 2026-12-31).
        var strips = string.Join("|", m.Passthrough[0].Lines.Select(l => string.Join(" ", l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Replace("\"", "")));
        Check(strips == "STRIP MS1 STORY S2 NUMSEGS 1 POINT 4 WALEFT 1 WARIGHT 1|STRIP MS1 STORY S2 POINT 5 WBLEFT 1 WBRIGHT 1|SUPPORTLINE 1 S2 4 5|LINEGAUGEOBJECT 1 S2 4 0 5 0|STRIP MS2 STORY S2 POINT 2 WBLEFT 1 WBRIGHT 1", strips);
        Check(m.UnparsedLines["AREA CONNECTIVITIES"].Single().Contains("\"A2\"") && m.UnparsedLines["AREA CONNECTIVITIES"].Single().Contains("\"6\""), m.UnparsedLines["AREA CONNECTIVITIES"].Single());
        // The top story's structure goes to the story below, above its level (F03, ETABS 23.2, 2026-12-31).
        m = Four();
        was = Corners(m);
        kept = StoryKeep.Apply(m, "S3") ?? throw new Exception("the top story's structure was not kept");
        Check(kept.Above == "S2" && m.Stories.Count == 3 && m.Stories[2] is { Name: "S2", Height: 3 }, string.Join(" ", m.Stories.Select(s => $"{s.Name} {s.Height}")));
        Check(was.Order().SequenceEqual(Corners(m).Order()), "moved: " + string.Join(" | ", was.Except(Corners(m))));
        Check(m.Points.Any(p => p.Below == -3), "no point above the story");
    }

    static void AsEtabs(string file, string etabs, string gone, bool keep = false)
    {
        var output = Path.Combine(Path.GetTempPath(), $"cpm-story-as-etabs-{Guid.NewGuid():N}.EDB");
        var dir = Directory.CreateTempSubdirectory("cpm-story-as-etabs-").FullName;
        try
        {
            var engine = new OfflineEtabs((ProgramModelOpen.ReadItself(file) ?? throw new Exception("not read")).Model);
            var ctx = new FieldContext(CsiProgram.Etabs, dir, engine);
            ctx.Offer(HandTools.All);
            var (under, up) = (engine.Model.Stories.Find(s => s.Name == gone)!.Height, engine.Model.Stories.ElementAtOrDefault(engine.Model.StoryIndex(gone) + 1)?.Name);
            ctx.Tool("define_stories", JsonSerializer.Serialize(new { keep_structure = keep ? new[] { gone } : [], stories = engine.Model.Stories.Skip(1).Where(s => s.Name != gone).Select(s => new { name = s.Name, was = s.Name, height = s.Height + (keep && s.Name == up ? under : 0) }) }));
            Check(ctx.Steps.All(s => s.Ok), string.Join("; ", ctx.Steps.Where(s => !s.Ok).Select(s => s.Name + ": " + s.Detail)));
            var theirs = EdbSave.Open(etabs);
            var said = EdbSave.Differences(engine.Model, theirs).Where(d => !d.Contains("File saved as") && !d.Contains(": WALKINGVIBRATION ")).ToList(); // ETABS leaves one of the story on the base (F13); ours goes with its floor
            Check(said.Count == 0, $"the Engine's model, {said.Count} differences: " + string.Join(" | ", said.Take(40)));
            var r = EdbSave.Save(file, engine.Model, output);
            Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused.Take(20)));
            var left = EdbSave.Differences(EdbSave.Open(output), theirs).Where(d => !d.Contains("File saved as") && !d.Contains(": WALKINGVIBRATION ")).ToList(); // ETABS leaves one of the story on the base (F13); ours goes with its floor
            Check(left.Count == 0, $"the file, {left.Count} differences: " + string.Join(" | ", left.Take(40)));
            // Record by record too: the bays and the objects are ETABS's, but for what an analysis left in the slab and what is selected.
            if (keep)
            {
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(etabs), new HashSet<int> { 1, 2, 5, 6, 7, 8, 9, 10, 11 }).Where(d => !d.Path.Contains("/Shell@30/") && !d.Path.EndsWith("/Selected", StringComparison.Ordinal)).ToList();
                // A gauge's story is left as it was by ETABS, as a walking vibration's is. The top story's mark on what rose to it: ETABS set it in F02 and ST3K and not in F13, so its own files hold both.
                if (Path.GetFileName(etabs) == "F13.EDB") diffs.RemoveAll(d => d.Path.EndsWith("/LineStrinGauge@5/Story", StringComparison.Ordinal) || d.Path.EndsWith("/Joint@8/20/0", StringComparison.Ordinal) || d.Path.EndsWith("/Frame@17/127/0", StringComparison.Ordinal));
                Check(diffs.Count == 0, $"the records, {diffs.Count} differences: " + string.Join(" | ", diffs.Take(30).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
            }
        }
        finally
        {
            foreach (var f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(output) + "*")) File.Delete(f);
            Directory.Delete(dir, true);
        }
    }

    static void Delete(string file, string which, bool keep = false)
    {
        var work = Path.Combine(Path.GetTempPath(), $"cpm-story-delete-{Guid.NewGuid():N}.EDB");
        var dir = Directory.CreateTempSubdirectory("cpm-story-delete-").FullName;
        File.Copy(file, work);
        try
        {
            var engine = new OfflineEtabs((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model);
            var stories = engine.Model.Stories.Skip(1).ToList();
            var gone = which == "top" ? stories[^1] : which == "lowest" ? stories[0] : stories[stories.Count / 2];
            var ctx = new FieldContext(CsiProgram.Etabs, dir, engine);
            ctx.Offer(HandTools.All);
            var (objects, was) = (engine.Model.LineAssigns.Count + engine.Model.AreaAssigns.Count, keep ? Corners(engine.Model) : []);
            ctx.Tool("define_stories", JsonSerializer.Serialize(new { keep_structure = keep ? new[] { gone.Name } : [],
                stories = stories.Where(s => s != gone).Select(s => new { name = s.Name, was = s.Name, height = s.Height + (keep && stories.IndexOf(s) == stories.IndexOf(gone) + 1 ? gone.Height : 0) }) }));
            Check(ctx.Steps.All(s => s.Ok), string.Join("; ", ctx.Steps.Where(s => !s.Ok).Select(s => s.Name + ": " + s.Detail)));
            // Kept: no object is lost, and each frame and area has its ends and corners where they were.
            if (keep)
            {
                Check(engine.Model.LineAssigns.Count + engine.Model.AreaAssigns.Count == objects, "objects lost in the Engine");
                var moved = was.Except(Corners(engine.Model)).ToList();
                Check(moved.Count == 0, $"{moved.Count} objects moved: " + string.Join(" | ", moved.Take(6)));
            }
            // The save takes out of the model what the file lost with the deleted objects, so what must stay is counted first.
            var supports = engine.Model.PointAssigns.Where(p => p.Restraint is { Length: > 0 } && EdbSave.StandsAt(engine.Model, p.Point, p.Story)).Select(p => $"{p.Point}@{p.Story} {p.Restraint}").Order().ToList();
            var output = work + ".out.EDB";
            var r = EdbSave.Save(work, engine.Model, output);
            Check(r.Written, $"{gone.Name} not written: " + string.Join(" | ", r.Refused.Take(60)));
            Check(r.Refused.Count == 0, $"{gone.Name} refused: " + string.Join(" | ", r.Refused.Take(60)));
            var back = EdbSave.Open(output);
            Check(back.Stories.All(s => s.Name != gone.Name) && back.Stories.Count == stories.Count, "stories: " + string.Join(", ", back.Stories.Select(s => s.Name)));
            var left = EdbSave.Differences(back, engine.Model).Where(d => !d.Contains("File saved as") && !d.Contains(": WALKINGVIBRATION ")).ToList(); // ETABS leaves one of the story on the base (F13); ours goes with its floor
            Check(left.Count == 0, $"{left.Count} differences: " + string.Join(" | ", left.Take(8)));
            var lost = supports.Except(back.PointAssigns.Where(p => p.Restraint is { Length: > 0 }).Select(p => $"{p.Point}@{p.Story} {p.Restraint}")).ToList();
            Check((supports.Count > 0 || which == "lowest") && lost.Count == 0, $"{lost.Count} of {supports.Count} supports lost: " + string.Join(", ", lost.Take(5)));
        }
        finally
        {
            foreach (var f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(work) + "*")) File.Delete(f);
            Directory.Delete(dir, true);
        }
    }

    // Each frame's ends and each area's corners in space, with its section: what no delete with the structure kept may change.
    static List<string> Corners(StructuralModel m)
    {
        var (points, lines, areas) = (m.Points.ToDictionary(p => p.Name), m.Lines.ToDictionary(l => l.Label), m.Areas.ToDictionary(a => a.Label));
        string At(string point, int story) => points[point] is var p ? FormattableString.Invariant($"{p.X:0.###},{p.Y:0.###},{m.Elevation(story) - p.Below:0.###}") : "";
        return m.LineAssigns.Select(a => lines[a.Label] is var l && m.StoryIndex(a.Story) is var s ? $"{l.Kind} {a.Section} {At(l.PointI, s - l.StoriesBelowI)} {At(l.PointJ, s)}" : "")
            .Concat(m.AreaAssigns.Where(a => areas.ContainsKey(a.Label)).Select(a => areas[a.Label] is var x && m.StoryIndex(a.Story) is var s
                ? $"{x.Kind} {a.Section} " + string.Join(" ", x.PointNames.Select((p, c) => At(p, Math.Max(0, s - x.StoriesBelow.ElementAtOrDefault(c))))) : "")).ToList();
    }

    /// <summary>A column label of the run copy that stands on every level from GF to the roof, its lowest column taken away and each
    /// other one stretched down one story more, in the file's own records: no save of ETABS's has a label like it. Returns the
    /// label, the stories its columns' heads are on and its plan point.</summary>
    static (string Label, string[] Levels, (double X, double Y) At) Stretched(string file, string output)
    {
        var m = EdbSave.Open(file);
        string[] levels = ["LVL 02-TOC", "LVL 03-TOC", "LVL 04-TOC", "LVL 05-TOC", "ROOF-TOC"];
        var line = m.Lines.First(l => l.Kind == LineKind.Column && l.StoriesBelowI == 1 && m.LineAssigns.Where(a => a.Label == l.Label).Select(a => a.Story).Order().SequenceEqual(levels.Append("LVL 01-TOC").Order()));
        var names = EdbModel.E2kWithNames(ProgramFile.Read(file)).Names;
        var model = ProgramModel.Open(file);
        var e = new EdbEdits(model);
        e.DeleteFrame(names.Frames[(line.Label, "LVL 01-TOC")]);
        // Frame@17: name 1, bay 2, story 3, joints 5, curve 6, bay list 8, length 20. Joint@8: number 1, story 2, Z 9.
        var frames = model.Section(4).Items![1].Items!;
        var joints = model.Section(4).Items![0].Items!;
        Value? bay = null;
        foreach (var level in levels)
        {
            var f = frames.First(x => x.Items![1].Text == names.Frames[(line.Label, level)]).Items!;
            var foot = f[5].Items!.MaxBy(j => joints[(int)j.Number - 1].Items![2].Number)!;
            var old = joints[(int)foot.Number - 1].Items!;
            var under = joints.FindIndex(j => j.Items![1].Number == old[1].Number && j.Items[2].Number == old[2].Number + 1);
            Check(under >= 0, $"no joint under {level}");
            foot.Number = under + 1;
            var (z, low) = (f[6].Items![6].Items!, joints[under].Items![9].Double);
            Put(z[z[0].Double < z[1].Double ? 0 : 1], low);
            Put(f[20], Math.Abs(z[1].Double - z[0].Double));
            bay = model.Section(3).Items![(int)f[8].Number].Items![(int)f[2].Number - 1];
        }
        bay!.Items![6].Number = 2;
        File.WriteAllBytes(output, model.Write());
        var p = m.Point(line.PointI)!;
        return (line.Label, levels, (p.X, p.Y));
        static void Put(Value v, double d) => v.Bytes = BitConverter.GetBytes(d);
    }

    /// <summary>One column label over two stories on five levels of the run copy;
    /// then stories go or one comes in, past some of its columns only (Ahmed 2026-12-23). Every column keeps its foot and head, its
    /// record in the file (name), section, group and load; past an inserted story no save of ETABS's shows it, and the save says so.</summary>
    static void Parted(string file, string[] gone, bool insert)
    {
        var work = Path.Combine(Path.GetTempPath(), $"cpm-story-parted-{Guid.NewGuid():N}.EDB");
        var dir = Directory.CreateTempSubdirectory("cpm-story-parted-").FullName;
        try
        {
            var (label, levels, at) = Stretched(file, work);
            var engine = new OfflineEtabs((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model);
            var ctx = new FieldContext(CsiProgram.Etabs, dir, engine);
            ctx.Offer(HandTools.All);
            var stories = engine.Model.Stories.Skip(1).ToList();
            // Each column by the story of its head, and the story its foot should stand on afterwards.
            var order = engine.Model.Stories.Select(s => s.Name).ToList();
            var expected = levels.Except(gone).ToDictionary(s => s, s =>
            {
                var foot = order.IndexOf(s) - 2;
                while (gone.Contains(order[foot])) foot--;
                // A foot on the story under the new one goes up onto it (S02).
                return insert && order[foot] == "LVL 01-TOC" ? "CPM-NEW" : order[foot];
            });
            var rows = stories.Where(s => !gone.Contains(s.Name)).Select(s => (object)new { name = s.Name, was = s.Name, height = s.Height }).ToList();
            if (insert) rows.Insert(stories.FindIndex(s => s.Name == "LVL 01-TOC") + 1, new { name = "CPM-NEW", height = 3 });
            ctx.Tool("define_stories", JsonSerializer.Serialize(new { stories = rows }));
            Check(ctx.Steps.All(s => s.Ok), string.Join("; ", ctx.Steps.Where(s => !s.Ok).Select(s => s.Name + ": " + s.Detail)));
            Feet(engine.Model, "the Engine");
            var output = work + ".out.EDB";
            var r = EdbSave.Save(work, engine.Model, output);
            Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused.Take(20)));
            var back = EdbSave.Open(output);
            Feet(back, "the file");
            var left = EdbSave.Differences(back, engine.Model).Where(d => !d.Contains("File saved as") && !d.Contains(": WALKINGVIBRATION ")).ToList(); // ETABS leaves one of the story on the base (F13); ours goes with its floor
            Check(left.Count == 0, $"{left.Count} differences: " + string.Join(" | ", left.Take(8)));
            Check(r.Edits.Any(x => x.StartsWith("label C", StringComparison.Ordinal) && x.EndsWith(EdbSave.NotProvenMark, StringComparison.Ordinal) == insert), "the new label is said to be proven or not, wrongly: " + string.Join(" | ", r.Edits.Take(8)));

            void Feet(StructuralModel x, string where)
            {
                var names = x.Stories.Select(s => s.Name).ToList();
                var ours = x.LineAssigns.Where(a => x.Line(a.Label) is { Kind: LineKind.Column } l && a.Story != "ST-00-GF-TOC" && x.Point(l.PointJ) is { } p && Math.Abs(p.X - at.X) < 1e-6 && Math.Abs(p.Y - at.Y) < 1e-6).ToList();
                var feet = string.Join(", ", ours.Select(a => $"{a.Story} on {names.ElementAtOrDefault(names.IndexOf(a.Story) - x.Line(a.Label)!.StoriesBelowI)}").Order());
                Check(feet == string.Join(", ", expected.Select(e => $"{e.Key} on {e.Value}").Order()), $"{where}: {feet}");
                Check(ours.Select(a => a.Label).Distinct().Count() > 1 && ours.Any(a => a.Label == label), $"{where}: labels {string.Join(", ", ours.Select(a => a.Label).Distinct())}");
            }
        }
        finally
        {
            foreach (var f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(work) + "*")) File.Delete(f);
            Directory.Delete(dir, true);
        }
    }
}
