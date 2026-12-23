using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Faults found in SAFE 20.1's own file writing on 2026-12-23 (after PRs 1106 and 1110), each with what it did wrong. The ones on
/// a file need CPM_SAFE20_OWN = the folder of Ehab's saves (issue 784).
/// </summary>
static class Safe20FaultsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static List<Value> Frames(ProgramModel m) => m.Section(4).Items![1].Items!;
    static Value Frame(ProgramModel m, string name) => Frames(m).Single(f => f.Field("Name")!.Text == name);
    static List<Value> Columns(ProgramModel m) => [.. Frames(m).Where(f => f.Field("Kind")!.Number == 1)];

    /// <summary>The model saved into a copy of a file, and what the save said.</summary>
    static (EdbSave.Result Saved, ProgramModel File, StructuralModel Back) Save(string file, StructuralModel model)
    {
        var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-faults-" + Guid.NewGuid().ToString("N")[..8] + ".FDB");
        try
        {
            var r = EdbSave.Save(file, model, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            return (r, ProgramModel.Open(output), EdbSave.Open(output));
        }
        finally { File.Delete(output); }
    }

    static void Said(EdbSave.Result r, string words) => Check((r.Unproven ?? []).Any(u => u.Contains(words, StringComparison.Ordinal)), $"\"{words}\" is not said to be not proven: " + string.Join(" | ", r.Unproven ?? []));

    /// <summary>A change made to every plain column of a file, so the one a new frame is copied from has it.</summary>
    static ProgramModel WithColumns(string file, Action<EdbEdits, string> change)
    {
        var m = ProgramModel.Open(file);
        var e = new EdbEdits(m);
        foreach (var c in Columns(m).Select(c => c.Field("Name")!.Text).ToList()) change(e, c);
        return m;
    }

    static string SectionOf(ProgramModel m, Value frame) => m.Section(2).Field("FrameSections")!.Items![(int)frame.Field("Section")!.Number - 1].Field("Name")!.Text;

    static void NothingAssigned(Value f, long cardinal = 10)
    {
        var i = f.Items!;
        Check(f.Field("Mass")!.Class is null, "the new frame has the column's added mass");
        Check(f.Field("Fixity")!.Class is null, "the new frame has the column's partial fixity");
        Check(i[129].Class is null, "the new frame has the column's insertion point offsets");
        Check(i[25].Number == 0, "the new frame has the column's line spring");
        Check(f.Field("AutoOffset")!.Number == 1 && f.Field("OffsetJ")!.Double == 0 && Enumerable.Range(31, 17).All(k => k == 39 || i[k].Number == 0), "the new frame has the column's end offsets");
        Check(f.Field("CardinalPoint")!.Number == cardinal && i[54].Number == 0, "the new frame is mirrored as the column");
        Check(f.Field("MinNumSta")!.Number == 3, "the new frame has the column's stations");
    }

    static void AssignAll(EdbEdits e, string column)
    {
        e.SetFrameMass(column, 0.02);
        e.SetFramePartialFixity(column, new double[6, 2] { { 0, 0 }, { 0, 0 }, { 0, 0 }, { 0, 0 }, { 0, 0 }, { 0, 1000 } });
        e.SetFrameInsertion(column, true, -2, -2);
        e.SetEndOffsets(column, 4, 5, 0.5);
        e.SetMinimumStations(column, 7);
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe20 faults: every step that is not proven is named, the same kind once with all its objects", () =>
        {
            var said = EdbSave.NotProvenSaid([], "SAFE", ["end offsets on frame 5", "added mass on frame 5", "end offsets on frame 7", "null line L1", "null line L2", "story A added", "display colours ColorText",
                "the end of beam 3 moved to another joint", "the end of beam 4 moved to another joint", "partial fixity on frame 9", "temperature gradient on area 2"]);
            foreach (var part in new[] { "end offsets on frame 5, 7", "added mass on frame 5", "null line L1, L2", "story A added", "display colours ColorText", "the end of beam 3, 4 moved to another joint", "partial fixity on frame 9", "temperature gradient on area 2" })
                Check(said.Contains(part, StringComparison.Ordinal), $"\"{part}\" is not in: {said}");
            Check(!said.Contains(" more", StringComparison.Ordinal), said);
        });
        yield return ("safe20 faults: a tendon goes up with its story when a height changes or a story is put in below", () =>
        {
            var m = E2kReader.Read(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", "etabs-PT-SL-v20.e2k")));
            var before = SlabDefs.Tendons(m);
            Check(before.Count > 0, "the sample has no tendon");
            var stories = ModelTables.Export(m, [ModelTables.Stories]).Single();
            var height = stories.Fields.IndexOf("Height");
            var row = stories.Rows[^1]; // the lowest story
            row[height] = E2kText.Number(m.Stories[1].Height + 10);
            ModelTables.Import(m, [stories]);
            var higher = SlabDefs.Tendons(m);
            Check(before.Zip(higher).All(t => Math.Abs(t.Second.Datum - t.First.Datum - 10) < 1e-6 && t.First.Spans.Zip(t.Second.Spans).All(s => Math.Abs(s.Second.ZL - s.First.ZL - 10) < 1e-6 && Math.Abs(s.Second.ZC - s.First.ZC - 10) < 1e-6 && Math.Abs(s.Second.ZR - s.First.ZR - 10) < 1e-6)),
                $"the first tendon was at {before[0].Datum} and is at {higher[0].Datum}");
            var under = new List<string>(row) { [0] = "CPM-Under" };
            under[height] = "5";
            stories.Rows.Add(under);
            ModelTables.Import(m, [stories]);
            Check(Math.Abs(SlabDefs.Tendons(m)[0].Datum - before[0].Datum - 15) < 1e-6, $"over a new story the tendon is at {SlabDefs.Tendons(m)[0].Datum}");
        });

        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        if (!File.Exists(start)) yield break;

        yield return ("safe20 faults: a story renamed keeps the file's display colours, and one changed with it is written", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-safe20-faults-colours.FDB");
            Dictionary<string, string> Colours(StructuralModel m) => m.DefinitionTables!["Options - Colors - Display"][0];
            try
            {
                var own = ProgramModel.Open(start);
                new EdbEdits(own).SetDisplayColour("ColorText", "255");
                File.WriteAllBytes(work, own.Write());
                var model = EdbSave.Open(work);
                var renamed = E2kReader.Read(E2kWriter.Write(model).Replace("\"Story1\"", "\"CPM-S\""));
                renamed.Target = model.Target;
                renamed.DefinitionTables = new(StringComparer.OrdinalIgnoreCase) { ["Options - Colors - Display"] = [new(Colours(model))] };
                Colours(renamed)["ColorBeams"] = "255";
                var back = Save(work, renamed).Back;
                Check(back.Stories[1].Name == "CPM-S", "the story is " + back.Stories[1].Name);
                Check(Colours(back).GetValueOrDefault("ColorText") == "Red", "the file's own colour went");
                Check(Colours(back).GetValueOrDefault("ColorBeams") == "Red", "the colour changed in the same save is lost");
            }
            finally { File.Delete(work); }
        });

        yield return ("safe20 faults: a frame copied from a column has nothing of what the column has assigned", () =>
        {
            var m = WithColumns(start, AssignAll);
            var e = new EdbEdits(m);
            var column = Columns(m)[0];
            var (section, xy) = (SectionOf(m, column), 1000.0);
            var beam = e.AddFrame(e.AddJoint(xy, xy, 144), e.AddJoint(xy + 100, xy, 144), section);
            NothingAssigned(Frame(m, beam));
            var line = e.AddNullLine(e.AddJoint(xy, xy + 50, 144), e.AddJoint(xy + 100, xy + 50, 144));
            e.SetEndOffsets(line, 4, 5, 0.5);
            var second = e.AddNullLine(e.AddJoint(xy, xy + 80, 144), e.AddJoint(xy + 100, xy + 80, 144)); // copied from the line before it
            var i = Frame(m, second).Items!;
            Check(i[39].Double == 0 && Enumerable.Range(40, 8).All(k => i[k].Number == 0), "a null line keeps part of the end offsets of the frame it was copied from");
            NothingAssigned(Frame(m, e.AddColumn(xy, xy, 0, 144, section)));
        });

        yield return ("safe20 faults: a beam's end moved to another joint takes its curve with it", () =>
        {
            var m = ProgramModel.Open(start);
            var e = new EdbEdits(m);
            var section = SectionOf(m, Columns(m)[0]);
            var (a, b, c) = (e.AddJoint(1000, 1000, 144), e.AddJoint(1100, 1000, 144), e.AddJoint(1100, 1050, 144));
            var beam = e.AddFrame(a, b, section);
            e.ReconnectFrameEnd(beam, 1, c);
            var curve = Frame(m, beam).Field("Curve")!.Items!;
            Check(curve[4].Items!.Select(v => v.Double).SequenceEqual([1000, 1100]) && curve[5].Items!.Select(v => v.Double).SequenceEqual([1000, 1050]) && curve[6].Items!.All(v => v.Double == 144),
                $"the curve ends at {curve[4].Items![1].Double}, {curve[5].Items![1].Double}");
            Check(curve[8].Items![0].Double == 0 && curve[9].Items![1].Double == 0, "the curve's end flags are not SAFE's own of a moved end");
        });

        yield return ("safe20 faults: the last floor of a bay list made an opening leaves no list", () =>
        {
            var m = ProgramModel.Open(start);
            var e = new EdbEdits(m);
            var floors = m.Section(4).Items![2].Items!.Where(s => s.Field("Kind")!.Number == 3 && s.Field("Opening")!.Number == 0).Select(s => s.Field("Name")!.Text).ToList();
            foreach (var (f, k) in floors.Select((f, k) => (f, k))) e.FloorToOpeningInPlace(f, "CPM-O" + k);
            Check(m.Section(3).Items![6].Items is null, $"the floor bay list holds {m.Section(3).Items![6].Items?.Count} after {floors.Count} floor(s)");
        });

        yield return ("safe20 faults: a fillet that fits the flange it is under is written, and a steel I's creep lengths are in the file's unit", () =>
        {
            void Define(StructuralModel m, double k)
            {
                PropertyDefs.SetShape(m, "FSec1", null, "Steel I/Wide Flange", "A992Fy50", new Dictionary<string, double> { ["D"] = 4 * k, ["B"] = 10 * k, ["TF"] = 1.5 * k, ["TW"] = 0.5 * k, ["BBOTTOM"] = 8 * k, ["TFBOTTOM"] = 0.5 * k });
                PropertyDefs.SetFrameExtras(m.FrameSections.Find(x => x.Name == "FSec1")!, new Dictionary<string, string> { ["FilletRad"] = E2kText.Number(0.9 * k) });
            }
            List<double> Creep(ProgramModel m) { var t = m.Section(2).Field("FrameSections")!.Items!.Single(s => s.Field("Name")!.Text == "FSec1").Field("TimeDependent")!; return [.. new[] { "Capital2", "Drop2", "FlangeWidth" }.Select(f => t.Field(f)!.Double)]; }
            var model = EdbSave.Open(start);
            Define(model, 1);
            var file = Save(start, model).File;
            Check(Creep(file).SequenceEqual([20, 40, 10]), "in inches: " + string.Join(", ", Creep(file)));
            var metric = Path.Combine(Path.GetTempPath(), "cpm-safe20-faults-metric.FDB");
            try
            {
                Safe20SectionTests.Metric(start, metric);
                model = EdbSave.Open(metric);
                Define(model, 0.0254);
                file = Save(metric, model).File;
                Check(Creep(file).Zip([0.508, 1.016, 0.254]).All(x => Math.Abs(x.First - x.Second) < 1e-9), "in metres: " + string.Join(", ", Creep(file)));
            }
            finally { File.Delete(metric); }
        });

        var tendon = Path.Combine(folder, "tendon-new.FDB");
        if (File.Exists(tendon))
            foreach (var engine in new[] { true, false })
                yield return ($"safe20 faults: a story's height moves its tendon in the file{(engine ? "" : ", also from a model whose tendon stayed behind")}", () =>
                {
                    var model = EdbSave.Open(tendon);
                    var was = SlabDefs.StoryLevels(model);
                    var t0 = SlabDefs.Tendons(model).Single();
                    model.Stories[1].Height += 12;
                    if (engine) SlabDefs.TendonsFollowStories(model, was);
                    List<double> Heights(ProgramModel m)
                    {
                        var t = m.Section(4).Items![6].Items!.Single();
                        List<Value> z = [.. t.Field("Curves")!.Items!.SelectMany(c => c.Items![6].Items!), .. t.Field("Spans")!.Items!.SelectMany(s => new[] { s.Field("ZL")!, s.Field("ZC")!, s.Field("ZR")!, s.Items![8] }), .. t.Field("Drawing")!.Items!.Select(p => p.Field("Z")!)];
                        return z.ConvertAll(v => v.Double);
                    }
                    var (saved, file, back) = Save(tendon, model);
                    var off = Heights(ProgramModel.Open(tendon)).Zip(Heights(file)).Where(z => Math.Abs(z.Second - z.First - 12) > 1e-6).ToList();
                    Check(off.Count == 0, $"{off.Count} height(s) of the tendon did not move: " + string.Join(", ", off.Take(3)));
                    Check(Math.Abs(SlabDefs.Tendons(back).Single().Datum - t0.Datum - 12) < 1e-6, "the tendon reads back at another height");
                    Said(saved, "the height of tendon");
                    Check(!saved.Edits.Any(x => x.StartsWith("draw tendon", StringComparison.Ordinal)), "the tendon was drawn again");
                });
        var rebar = Path.Combine(folder, "slab-rebar.FDB");
        if (File.Exists(rebar))
            yield return ("safe20 faults: slab rebar goes up with its story, and is not proven in a file of two stories", () =>
            {
                static List<Value> Rebars(ProgramModel m) => m.Section(4).Items![11].Items!;
                var model = EdbSave.Open(rebar);
                model.Stories[1].Height += 12;
                var (saved, file, _) = Save(rebar, model);
                Check(Rebars(file).Single().Items![7].Items!.All(z => z.Double == 156), $"the slab rebar is at {Rebars(file).Single().Items![7].Items![0].Double}");
                Said(saved, "the height of slab rebar");

                model = EdbSave.Open(rebar);
                model.AddStory("CPM-Top", 120);
                var one = SlabDefs.SlabRebars(model).Single();
                SlabDefs.SetSlabRebar(model, one with { Name = "CPM-R", From = [288, 200], To = [576, 200] });
                Said(Save(rebar, model).Saved, "slab rebar CPM-R in a file of more than one story");
            });
    }
}
