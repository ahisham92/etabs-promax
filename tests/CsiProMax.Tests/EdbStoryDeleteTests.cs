using System.Text.Json;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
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
        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is not { Length: > 0 } folder) yield break;
        // ETABS 23.2's own saves of the delete (script ST1, 2026-12-23): ST1 before, ST2D Story2 deleted, ST3D Story1, the lowest, deleted, each
        // by Story Data > Delete Existing Structure at Story.
        var saves = Path.Combine(folder, "etabs-saves", "storydel");
        foreach (var (save, gone) in new[] { ("ST2D", "Story2"), ("ST3D", "Story1") })
            if (File.Exists(Path.Combine(saves, save + ".EDB")))
                yield return ($"edb story delete: {gone} under and past columns of one label, as ETABS saved it ({save})", () => AsEtabs(Path.Combine(saves, "ST1.EDB"), Path.Combine(saves, save + ".EDB"), gone));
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

    static void AsEtabs(string file, string etabs, string gone)
    {
        var output = Path.Combine(Path.GetTempPath(), $"cpm-story-as-etabs-{Guid.NewGuid():N}.EDB");
        var dir = Directory.CreateTempSubdirectory("cpm-story-as-etabs-").FullName;
        try
        {
            var engine = new OfflineEtabs((ProgramModelOpen.ReadItself(file) ?? throw new Exception("not read")).Model);
            var ctx = new FieldContext(CsiProgram.Etabs, dir, engine);
            ctx.Offer(HandTools.All);
            ctx.Tool("define_stories", JsonSerializer.Serialize(new { stories = engine.Model.Stories.Skip(1).Where(s => s.Name != gone).Select(s => new { name = s.Name, was = s.Name, height = s.Height }) }));
            Check(ctx.Steps.All(s => s.Ok), string.Join("; ", ctx.Steps.Where(s => !s.Ok).Select(s => s.Name + ": " + s.Detail)));
            var theirs = EdbSave.Open(etabs);
            var said = EdbSave.Differences(engine.Model, theirs).Where(d => !d.Contains("File saved as")).ToList();
            Check(said.Count == 0, $"the Engine's model, {said.Count} differences: " + string.Join(" | ", said.Take(40)));
            var r = EdbSave.Save(file, engine.Model, output);
            Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused.Take(20)));
            var left = EdbSave.Differences(EdbSave.Open(output), theirs).Where(d => !d.Contains("File saved as")).ToList();
            Check(left.Count == 0, $"the file, {left.Count} differences: " + string.Join(" | ", left.Take(40)));
        }
        finally
        {
            foreach (var f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(output) + "*")) File.Delete(f);
            Directory.Delete(dir, true);
        }
    }

    static void Delete(string file, string which)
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
            ctx.Tool("define_stories", JsonSerializer.Serialize(new { stories = stories.Where(s => s != gone).Select(s => new { name = s.Name, was = s.Name, height = s.Height }) }));
            Check(ctx.Steps.All(s => s.Ok), string.Join("; ", ctx.Steps.Where(s => !s.Ok).Select(s => s.Name + ": " + s.Detail)));
            // The save takes out of the model what the file lost with the deleted objects, so what must stay is counted first.
            var supports = engine.Model.PointAssigns.Where(p => p.Restraint is { Length: > 0 } && EdbSave.StandsAt(engine.Model, p.Point, p.Story)).Select(p => $"{p.Point}@{p.Story} {p.Restraint}").Order().ToList();
            var output = work + ".out.EDB";
            var r = EdbSave.Save(work, engine.Model, output);
            Check(r.Written, $"{gone.Name} not written: " + string.Join(" | ", r.Refused.Take(60)));
            Check(r.Refused.Count == 0, $"{gone.Name} refused: " + string.Join(" | ", r.Refused.Take(60)));
            var back = EdbSave.Open(output);
            Check(back.Stories.All(s => s.Name != gone.Name) && back.Stories.Count == stories.Count, "stories: " + string.Join(", ", back.Stories.Select(s => s.Name)));
            var left = EdbSave.Differences(back, engine.Model).Where(d => !d.Contains("File saved as")).ToList();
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
            var left = EdbSave.Differences(back, engine.Model).Where(d => !d.Contains("File saved as")).ToList();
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
