using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// An ETABS beam whose joints stand below their story, moved, replicated, divided and reshaped (Ahmed 2026-12-31: "fix the etabs edits
/// refused"). With CPM_BELOW naming pc-captures/refused-3 each step is done on ETABS 23.2's own B0.EDB and compared with its save.
/// </summary>
static class BelowStoryTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
    static void Equal(string want, string got, string what) { if (want != got) throw new Exception($"{what}: expected {want}, got {got}"); }
    static string Refused(Action a) { try { a(); } catch (ArgumentException x) { return x.Message; } throw new Exception("not refused"); }

    /// <summary>A beam from (x1, y1) to (x2, y2), this far below the story, in the section of the first beam.</summary>
    static ModelOps.Obj Beam(StructuralModel m, string story, double x1, double y1, double x2, double y2, double below, string label = "B77")
    {
        var like = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam);
        var l = new LineObject { Label = label, Kind = LineKind.Beam, PointI = m.PointAt(x1, y1, below).Name, PointJ = m.PointAt(x2, y2, below).Name };
        m.Lines.Add(l);
        m.LineAssigns.Add(new LineAssign { Label = l.Label, Story = story, Section = like.Section, Extra = [.. like.Extra.Select(x => x.ToList())] });
        return new ModelOps.Obj(true, l.Label, story);
    }

    static string At(StructuralModel m, IEnumerable<ModelOps.Obj> made) => string.Join("; ", made.Select(o =>
    {
        var l = m.Line(o.Label)!; var z = m.Elevation(m.StoryIndex(o.Story));
        string P(string n) => m.Point(n) is { } p ? FormattableString.Invariant($"{p.X:0.###} {p.Y:0.###} {z - p.Below:0.###}") : "?";
        return $"{o.Story} {P(l.PointI)} > {P(l.PointJ)}";
    }));

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("below the story: an ETABS beam between two levels moves, is replicated, divided and reshaped at its own height", () =>
        {
            // Two stories of 3 m; the beam is 1 m below Story2.
            static (StructuralModel, ModelOps.Obj) New() { var m = Templates.ConcreteFrame("T", [6], [5], 2, 3); return (m, Beam(m, "Story2", 0, 0, 6, 0, 1)); }
            var (m, o) = New();
            Equal("Story2 0 1 5 > 6 1 5", At(m, ModelOps.Move(m, [o], 0, 1, 0)), "moved in plan");
            Check(!m.Lines.Exists(l => l.Label == "B77") || m.LineAssigns.Count(a => a.Label == "B77") == 1, "the one moved stayed behind");
            (m, o) = New(); Equal("Story2 0 0 4.5 > 6 0 4.5", At(m, ModelOps.Move(m, [o], 0, 0, -0.5)), "moved down");
            (m, o) = New(); Equal("Story2 0 0.5 6 > 6 0.5 6", At(m, ModelOps.Move(m, [o], 0, 0.5, 1)), "moved up onto its story");
            (m, o) = New(); Equal("Story1 0 0 2.5 > 6 0 2.5", At(m, ModelOps.Move(m, [o], 0, 0, -2.5)), "moved down past a level");
            (m, o) = New(); Equal("Story1 0 0.5 3 > 6 0.5 3", At(m, ModelOps.Move(m, [o], 0, 0.5, -2)), "moved down onto the level below");
            (m, o) = New(); Equal("Story2 0 0 6.5 > 6 0 6.5", At(m, ModelOps.Move(m, [o], 0, 0, 1.5)), "moved above the top story, as F14 of refused-5 stands");
            (m, o) = New(); Equal("Story2 0 1.5 5 > 6 1.5 5; Story2 0 3 5 > 6 3 5", At(m, ModelOps.ReplicateLinear(m, [o], 0, 1.5, 2)), "replicated in plan");
            (m, o) = New(); Equal("Story2 0 0 4.5 > 6 0 4.5; Story2 0 0 4 > 6 0 4", At(m, ModelOps.ReplicateLinear(m, [o], 0, 0, -0.5, 2)), "replicated down");
            (m, o) = New(); Equal("Story1 0 0 2 > 6 0 2", At(m, ModelOps.ReplicateStories(m, [o], ["Story1"])), "replicated to a story");
            (m, o) = New(); Equal("Story2 0 0 5 > 3 0 5; Story2 3 0 5 > 6 0 5", At(m, ModelOps.Divide(m, o, 2)), "divided");
            (m, o) = New(); Equal("Story2 0 0 5 > 6 1 5", At(m, [ModelOps.Reshape(m, o, 6, 0, 6, 1)]), "reshaped");
            // One that lands on another takes its place and label, and what the other had goes; two moved together don't meet.
            (m, o) = New(); var top = m.LineAssigns.First(a => a.Story == "Story2" && m.Line(a.Label) is { Kind: LineKind.Beam } l && m.Point(l.PointI) is { X: 0, Y: 0 } && m.Point(l.PointJ) is { X: 6, Y: 0 });
            top.Extra.Add(["PROPMODI33", "0.5"]); m.LineLoads.Add(new LineLoad { Object = top.Label, Story = "Story2", Tokens = ["TYPE", "\"UNIFF\"", "DIR", "\"GRAV\"", "LC", "\"Dead\"", "FVAL", "3"] });
            var beams = m.LineAssigns.Count; var at = ModelOps.Move(m, [o], 0, 0, 1);
            Check(at[0].Label == top.Label && m.LineAssigns.Count == beams - 1 && !m.LineLoads.Exists(x => x.Object == top.Label) && PropertyDefs.Value(m.LineAssigns.First(a => a.Label == top.Label && a.Story == "Story2").Extra, "PROPMODI33") is null, "the one there stayed");
            (m, o) = New(); var under = m.LineAssigns.First(a => a.Story == "Story1" && m.Line(a.Label)!.Kind == LineKind.Beam); beams = m.LineAssigns.Count;
            Check(Refused(() => ModelOps.Move(m, [new(true, under.Label, "Story1")], 0, 0, 3)).Contains("already a frame") && m.LineAssigns.Count == beams, "moved onto a beam of another story");
            // A beam on its story may stop between two levels; a point too deep for the story it is copied to is refused.
            (m, o) = New(); var on = Beam(m, "Story2", 0, 1, 6, 1, 0, "B78");
            Equal("Story2 0 1 5.5 > 6 1 5.5", At(m, ModelOps.Move(m, [on], 0, 0, -0.5)), "a beam of the level moved down");
            m.Stories[1].Height = 0.8; Check(Refused(() => ModelOps.ReplicateStories(m, [o], ["Story1"])).Contains("under the bottom of Story1"), "too deep for the story");
            // SAFE the same, taken to be as ETABS (Ahmed 2027-01-01: "for safe assume and we will check later"; docs/NOT-PROVEN.md).
            (m, o) = New(); m.Target = ProgramOptions.Safe; Equal("Story2 0 1 5 > 6 1 5", At(m, ModelOps.Move(m, [o], 0, 1, 0)), "SAFE, moved in plan");
        });
        // ETABS 23.2's own C01b and C02b of refused-5 (Ahmed 2027-01-01): the area is drawn again under the next label, and the base joint's
        // support goes along with the wall's foot.
        yield return ("below the story: an ETABS wall's end at the base and a floor's corner onto a joint, reshaped", () =>
        {
            var m = Templates.ConcreteFrame("T", [6], [5], 2, 3);
            string P(double x, double y) => m.PointAt(x, y).Name;
            m.Areas.Add(new AreaObject { Label = "W90", Kind = AreaKind.Wall, PointNames = [P(20, 9), P(24, 9), P(24, 9), P(20, 9)], StoriesBelow = [1, 1, 0, 0] });
            m.AreaAssigns.Add(new AreaAssign { Label = "W90", Story = "Story1", Section = "None" });
            m.Areas.Add(new AreaObject { Label = "F90", Kind = AreaKind.Floor, PointNames = [P(20, 5), P(24, 5), P(24, 8), P(20, 8)], StoriesBelow = [0, 0, 0, 0] });
            m.AreaAssigns.Add(new AreaAssign { Label = "F90", Story = "Story1", Section = "None" });
            m.PointAssigns.Add(new PointAssign { Point = P(20, 9), Story = m.Stories[0].Name });
            var wall = ModelOps.Reshape(m, new ModelOps.Obj(false, "W90", "Story1"), 20, 9, 19, 9);
            string Corners(ModelOps.Obj o) => string.Join(" ", m.Area(o.Label)!.PointNames.Select(n => FormattableString.Invariant($"{m.Point(n)!.X},{m.Point(n)!.Y}")));
            Equal("19,9 24,9 24,9 19,9", Corners(wall), "the wall's end");
            Check(wall.Label != "W90" && m.Area("W90") is null && m.PointOn(P(19, 9), m.Stories[0].Name) is not null && !m.PointAssigns.Exists(a => a.Point == P(20, 9)), "the base joint goes along");
            var floor = ModelOps.Reshape(m, new ModelOps.Obj(false, "F90", "Story1"), 20, 5, 24, 9);
            Equal("24,9 24,5 24,8 20,8", Corners(floor), "the floor's corner onto the wall's joint");
        });
        if (Environment.GetEnvironmentVariable("CPM_BELOW") is not { Length: > 0 } folder || !File.Exists(Path.Combine(folder, "T0.EDB"))) yield break;
        StructuralModel Edb(string n) => EdbSave.Open(Path.Combine(folder, n + ".EDB"));
        static List<string> Differ(StructuralModel a, StructuralModel b) => EdbSave.Differences(a, b).Where(d => !d.Contains("File saved as")).ToList();
        static ModelOps.Obj Low(StructuralModel m) => m.LineAssigns.Select(a => new ModelOps.Obj(true, a.Label, a.Story)).First(o => m.Line(o.Label) is { Kind: LineKind.Beam } l && m.Point(l.PointI)!.Below != 0);
        foreach (var (to, how) in new (string, Action<StructuralModel>)[]
        {
            ("B1", m => ModelOps.Move(m, [Low(m)], 0, 1000, 0)), ("B2", m => ModelOps.Move(m, [Low(m)], 0, 0, -500)), ("B3", m => ModelOps.ReplicateLinear(m, [Low(m)], 0, 1500, 2)),
            ("B4", m => ModelOps.ReplicateStories(m, [Low(m)], ["Story1"])), ("B5", m => ModelOps.Divide(m, Low(m), 2)), ("B6", m => ModelOps.Move(m, [Low(m)], 0, 0, 1000)),
            ("B7", m => ModelOps.Reshape(m, Low(m), 6000, 0, 6000, 1000)),
            // A beam that lands on another: one of the two stays whole, with its section, loads, modifiers and releases (see ModelOps.Meets).
            ("M1", m => ModelOps.Move(m, [Low(m)], 0, 0, 1000)), ("M2", m => ModelOps.Move(m, [Low(m)], 0, 0, 1000)), ("M3", m => ModelOps.Move(m, [Low(m)], 0, 0, 1000)), ("M4", m => ModelOps.Move(m, [new ModelOps.Obj(true, "B1", "Story2")], 0, 5000, 0)),
            ("M5", m => ModelOps.Move(m, [new ModelOps.Obj(true, "B3", "Story2")], 0, -5000, 0)), ("M6", m => ModelOps.Move(m, [Low(m)], 0, 2500, 1000)),
            ("M7", m => ModelOps.Move(m, [new ModelOps.Obj(true, "B6", "Story2")], 0, -2500, 0)), ("M8", m => ModelOps.Move(m, [new ModelOps.Obj(true, "B6", "Story2")], 0, -2500, 0)),
        })
            yield return ($"below the story: {to} of the .EDB as ETABS did it (CPM_BELOW)", () =>
            {
                var start = to[0] == 'M' ? (to == "M5" ? "M4" : to == "M7" ? "M6" : to) + "-0.EDB" : "B0.EDB";
                if (to[0] == 'M' && !File.Exists(Path.Combine(folder, start))) return;
                var mine = !File.Exists(Path.Combine(folder, start));
                var from = Path.Combine(folder, mine ? "T0.EDB" : start);
                var output = Path.Combine(folder, "ours-" + to + ".EDB");
                var shapes = File.ReadAllBytes(Path.Combine(folder, "T0.EDB"));
                if (mine)
                {
                    var b0 = EdbSave.Open(from); Beam(b0, "Story2", 0, 0, 6000, 0, 1000);
                    var first = EdbSave.Save(from, b0, from = Path.Combine(folder, "ours-B0.EDB"), shapes);
                    Check(first.Written && first.Refused.Count == 0, "B0: " + string.Join(" | ", first.Refused));
                }
                var m = EdbSave.Open(from);
                how(m);
                var theirs = File.Exists(Path.Combine(folder, to + ".EDB")) ? Edb(to) : null;
                // A plan point on the level that a moved beam left stays in the Engine's list with nothing on it; the file has it no more.
                var said = theirs is null ? [] : Differ(m, theirs).Where(d => !d.StartsWith("only in the file: POINT ")).ToList();
                var r = EdbSave.Save(from, m, output, shapes);
                Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused.Take(10)));
                var left = Differ(EdbSave.Open(output), theirs ?? m);
                Check(left.Count == 0 && said.Count == 0, "the file: " + string.Join(" | ", left.Take(10)) + "\n      the model: " + string.Join(" | ", said.Take(10)));
            });
        // A beam of tower T2 on joints of T1 (U3.EDB): what is done to it leaves T1's own objects where they stand.
        if (File.Exists(Path.Combine(folder, "U3.EDB")))
            foreach (var (to, how) in new (string, Func<StructuralModel, ModelOps.Obj, IReadOnlyList<ModelOps.Obj>>)[]
            {
                ("moved", (m, o) => ModelOps.Move(m, [o], 0, 1000, 0)), ("lowered", (m, o) => ModelOps.Move(m, [o], 0, 0, -400)), ("replicated", (m, o) => ModelOps.ReplicateLinear(m, [o], 0, 1500, 2)), ("divided", (m, o) => ModelOps.Divide(m, o, 2)),
            })
                yield return ($"below the story: a beam on another tower's joints is {to}, and the other tower stays as it was (CPM_BELOW)", () =>
                {
                    var (from, output) = (Path.Combine(folder, "U3.EDB"), Path.Combine(folder, "ours-U3-" + to + ".EDB"));
                    var m = EdbSave.Open(from);
                    var o = Low(m);
                    string Others(StructuralModel x) => At(x, x.LineAssigns.Where(a => (a.Label, a.Story) != (o.Label, o.Story)).Select(a => new ModelOps.Obj(true, a.Label, a.Story)).OrderBy(a => a.ToString(), StringComparer.Ordinal));
                    var was = Others(m).Split("; ");
                    how(m, o);
                    var r = EdbSave.Save(from, m, output, File.ReadAllBytes(Path.Combine(folder, "T0.EDB")));
                    Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused.Take(10)));
                    var back = EdbSave.Open(output);
                    // The other tower's joint stays in the file with the plan point the beam had: a point with nothing on it in the model.
                    var left = Differ(back, m).Where(d => !d.StartsWith("only in the file: POINT ")).ToList();
                    Check(left.Count == 0, "the file: " + string.Join(" | ", left.Take(10)));
                    Check(was.All(Others(back).Split("; ").Contains), "another object moved");
                });
    }
}
