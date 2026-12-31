using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

/// <summary>The quick look-ups of a large model (Ahmed 2026-12-31: edits, undo and redo at once on a tower) give what the
/// slow ones gave, also after the lists were changed behind their back.</summary>
static class EditSpeedTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static StructuralModel Tower(int bays = 6, int stories = 8) =>
        Templates.ConcreteFrame("Tower", Enumerable.Repeat(6.0, bays).ToArray(), Enumerable.Repeat(5.0, bays).ToArray(), stories, 3.2);

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edit speed: an item is found by name after renames, deletes, moves and a new list", () =>
        {
            var m = Tower();
            var random = new Random(12);
            void Same(string when)
            {
                foreach (var a in m.LineAssigns.Where((_, i) => i % 7 == 0).Concat(m.LineAssigns.TakeLast(3)).ToList())
                    Check(m.LineOn(a.Label, a.Story) == m.LineAssigns.Find(x => x.Label == a.Label && x.Story == a.Story), $"{when}: {a.Label}@{a.Story} is another frame");
                foreach (var l in m.Lines.ToList()) Check(m.Line(l.Label) == l, $"{when}: {l.Label} is another line");
                Check(m.LineOn("no such", "Story1") is null && m.Point("no such") is null, when + ": something was found that is not there");
            }
            Same("as built");
            for (var k = 0; k < 40; k++) m.LineAssigns.RemoveAt(random.Next(m.LineAssigns.Count));
            Same("after deletes");
            m.Lines[3].Label = "RENAMED"; m.LineAssigns.Where((_, i) => i % 11 == 0).ToList().ForEach(a => a.Label = "R" + a.Label);
            Same("after renames");
            m.LineAssigns.Reverse();
            Same("in another order");
            m.LineAssigns = m.LineAssigns.Skip(5).ToList();
            Same("in a new list");
            m.LineAssigns.Add(new LineAssign { Label = "NEW", Story = "Story1" });
            Check(m.LineOn("NEW", "Story1") is not null, "an added frame is not found");
        });
        yield return ("edit speed: a place in plan is the first point there, within the tolerance, on cell edges too", () =>
        {
            var random = new Random(5);
            var points = Enumerable.Range(0, 400).Select(i => new PlanPoint { Name = "P" + i, X = random.Next(-8, 8) + (i % 3 - 1) * 4e-4, Y = random.Next(-8, 8) + (i % 5 - 2) * 3e-4 }).ToList();
            var places = new PlanPlaces(points, 1e-3);
            for (var i = 0; i < 4000; i++)
            {
                var (x, y) = (random.Next(-9, 9) + (random.NextDouble() - 0.5) * 3e-3, random.Next(-9, 9) + (random.NextDouble() - 0.5) * 3e-3);
                Check(places.At(x, y) == points.Find(p => Math.Abs(p.X - x) <= 1e-3 && Math.Abs(p.Y - y) <= 1e-3), $"another point at {x}, {y}");
            }
        });
        yield return ("edit speed: joints and slabs of a model are listed as before", () =>
        {
            var e = new OfflineEtabs(Tower());
            e.Model.AreaAssigns[4].Extra.Add(["OPENING", "\"Yes\""]);
            var opening = e.Model.AreaAssigns[4];
            Check(e.Areas().Count == e.Model.AreaAssigns.Count - 1 && e.Areas().All(a => a.Name != opening.Label + "@" + opening.Story), "an opening is listed as a slab");
            var levels = new StoryLevels(e.Model);
            for (var i = 0; i < e.Model.Stories.Count; i++) Check(levels.Elevation(i) == e.Model.Elevation(i) && levels.Index(e.Model.Stories[i].Name.ToUpperInvariant()) == i, "a story stands elsewhere");
            Check(e.Points().Count == 49 * 9 && e.Points().DistinctBy(p => p.Name).Count() == 49 * 9, $"{e.Points().Count} joints");
        });
    }
}
