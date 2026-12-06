using CsiProMax.E2k;
using CsiProMax.Model;

/// <summary>
/// Draw > Draw Wall Openings and Edit > Edit Shells > Divide Walls for Openings (Ahmed 2026-12-04: every modelling
/// command does the real work): an opening is an area in the wall's plane marked an opening; dividing the wall meshes
/// it round the openings, keeps its section, assignments and loads on each piece, and the model goes out as .e2k and
/// comes back the same.
/// </summary>
static class WallOpeningTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static StructuralModel Wall()
    {
        var m = ModelEdit.New("w");
        m.AddStory("Story1", 3);
        m.AddWall(0, 0, 6, 0, "Story1", "Wall1");
        return m;
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("wall openings: an opening drawn in a wall is an opening area in its plane, and dividing the wall leaves 8 pieces round it", () =>
        {
            var m = Wall();
            var wall = m.Areas.Single();
            var made = WallOpenings.AddOpeningIn(m, wall.Label, "Story1", 2, 1, 1.5, 1.2);
            var opening = made.Split('@')[0];
            Check(made == opening + "@Story1", $"the opening is on the wall's story ({made})");
            var oa = m.AreaAssigns.Single(a => a.Label == opening);
            Check(SlabDefs.IsOpening(oa), "the opening is marked an opening");
            var oc = WallOpenings.Corners(m, m.Areas.Single(a => a.Label == opening), oa.Story);
            Check(oc.All(c => Math.Abs(c.Y) < 1e-9) && oc.Min(c => c.X) == 2 && oc.Max(c => c.X) == 3.5 && Math.Abs(oc.Min(c => c.Z) - 1) < 1e-9 && Math.Abs(oc.Max(c => c.Z) - 2.2) < 1e-9,
                "the opening is from 2 to 3.5 m along the wall and 1 to 2.2 m up, in its plane");

            // Auto Relabel All keeps an opening an A label, as ETABS has it (R35), not a floor's F.
            var relabelled = Wall();
            WallOpenings.AddOpeningIn(relabelled, relabelled.Areas.Single().Label, "Story1", 2, 1, 1.5, 1.2);
            ModelOps.Relabel(relabelled);
            Check(relabelled.Areas.Where(a => a.Kind == AreaKind.Null).All(a => a.Label.StartsWith('A')), "a relabelled opening keeps an A label");

            m.AreaLoads.Add(new AreaLoad { Object = wall.Label, Story = "Story1", Tokens = ["LOADPAT", "\"Dead\"", "UNIFORM", "-2"] });
            // The same wall read back from its .e2k, where the opening is ETABS's own AREA line, divides the same way.
            var read = E2kReader.Read(E2kWriter.Write(m));
            Check(WallOpenings.Divide(read, [(wall.Label, "Story1")]).Count == 8, "a wall read from a file divides round its opening");

            var pieces = WallOpenings.Divide(m, [(wall.Label, "Story1")]).Select(p => p.Split('@')[0]).ToList();
            Check(pieces.Count == 8, $"a 3 x 3 grid round the opening less the opening's cell: 8 pieces ({pieces.Count})");
            Check(!m.AreaAssigns.Any(a => a.Label == wall.Label && a.Story == "Story1"), "the whole wall is replaced by its pieces");
            Check(pieces.All(p => m.AreaAssigns.Single(a => a.Label == p).Section == "Wall1"), "each piece keeps the wall's section");
            Check(pieces.All(p => m.AreaLoads.Any(l => l.Object == p && l.Tokens.Contains("-2"))), "each piece keeps the wall's load");
            Check(m.AreaAssigns.Any(a => a.Label == opening), "the opening stays");
            double area = pieces.Sum(p => { var c = WallOpenings.Corners(m, m.Areas.Single(a => a.Label == p), "Story1"); return (c.Max(x => x.X) - c.Min(x => x.X)) * (c.Max(x => x.Z) - c.Min(x => x.Z)); });
            Check(Math.Abs(area - (6 * 3 - 1.5 * 1.2)) < 1e-9, $"the pieces cover the wall less the opening ({area})");

            var back = E2kReader.Read(E2kWriter.Write(m));
            // The opening is a null area labelled A, as ETABS keeps one (R35, 2026-12-06): it comes back as ETABS's own
            // AREA line, one of the openings (SlabDefs.Openings), the pieces as areas.
            Check(opening.StartsWith('A') && m.Areas.Single(a => a.Label == opening).Kind == AreaKind.Null, $"the opening is a null area labelled A ({opening})");
            Check(back.Areas.Count == m.Areas.Count - 1 && SlabDefs.Openings(back).Count(o => o.Name == opening) == 1 && back.AreaAssigns.Count(SlabDefs.IsOpening) == 1 && back.AreaLoads.Count == 8,
                $"the divided wall and its opening go out as .e2k and come back ({back.Areas.Count}/{m.Areas.Count}, {back.AreaLoads.Count} loads)");
        });

        yield return ("wall openings: an opening off the wall, a slanted opening are refused; a wall with no opening is left whole", () =>
        {
            var m = Wall();
            var wall = m.Areas.Single().Label;
            foreach (var bad in new Action[]
            {
                () => WallOpenings.AddOpeningIn(m, wall, "Story1", 5, 1, 2, 1),
                () => WallOpenings.AddOpening(m, [(0, 0, 0), (1, 0, 0), (1, 1, 1), (0, 1, 1)]),
            })
            {
                try { bad(); }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException) { continue; }
                throw new Exception("not refused");
            }
            Check(m.Areas.Count == 1, "the wall is untouched");
            Check(WallOpenings.Divide(m, [(wall, "Story1")]).Count == 0 && m.Areas.Count == 1, "a wall with no opening in it is left whole");
        });
    }
}
