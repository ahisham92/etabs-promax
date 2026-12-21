using CsiProMax.CsiTables;
using CsiProMax.Model;

/// <summary>
/// Fixes from the ETABS every-option recount of 2026-12-21 on 00-base (Ahmed "nothing is working"): each one made every
/// later save on the same file refuse.
/// - A floor drawn at Base by a 3D DXF reads back with its CARDINALPOINT inline, where the Engine keeps it on a line of
///   its own: the save called that "other assignments" (EdbSave.SameRest).
/// - Excel/table import of the grid lines put a second grid system's line "A" with the first's (ModelTables, Grids).
/// - Story Data after a curved wall put the wall's bottom edge at its top (EtabsObjects.FollowLevels).
/// </summary>
static class EtabsRecount1221Tests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("recount 12-21: other assignments in another order or on other lines are the same", () =>
        {
            var same = typeof(CsiProMax.ProgramFiles.EdbSave).GetMethod("SameRest", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            bool Same(List<List<string>> a, List<List<string>> b) => (bool)same.Invoke(null, [a, b, "PIER", Array.Empty<string>()])!;
            var file = new List<List<string>> { new() { "OBJMESHTYPE", "\"DEFAULT\"", "ADDRESTRAINT", "\"No\"", "CARDINALPOINT", "\"TOP\"", "TRANSFORMSTIFFNESSFOROFFSETS", "\"No\"" } };
            var engine = new List<List<string>> { new() { "OBJMESHTYPE", "\"DEFAULT\"", "ADDRESTRAINT", "\"No\"", "TRANSFORMSTIFFNESSFOROFFSETS", "\"No\"" }, new() { "CARDINALPOINT", "\"TOP\"" } };
            Check(Same(file, engine), "the same words in another order were called a change");
            var changed = new List<List<string>> { new() { "OBJMESHTYPE", "\"DEFAULT\"", "ADDRESTRAINT", "\"Yes\"", "TRANSFORMSTIFFNESSFOROFFSETS", "\"No\"" }, new() { "CARDINALPOINT", "\"TOP\"" } };
            Check(!Same(file, changed), "a changed value was taken as the same");
        });

        yield return ("recount 12-21: grid lines of a second grid system go through the tables with their system", () =>
        {
            var m = Templates.ConcreteFrame("Grids", [6, 5], [4], 3, 3.2);
            var first = m.Grids[0];
            m.MoreGridSystems.Add(new GridSystemDef { Name = "G2", Extra = ["TYPE", "\"CARTESIAN\"", "BUBBLESIZE", "1.25"] });
            m.Grids.Add(new GridLine { Label = first.Label, Direction = first.Direction, Coordinate = first.Coordinate + 100, System = "G2", Extra = ["VISIBLE", "\"Yes\"", "BUBBLELOC", "\"End\""] });
            var tables = ModelTables.Export(m, [ModelTables.Grids]);
            var copy = ModelFile.FromJson(ModelFile.ToJson(m));
            ModelTables.Import(copy, tables);
            Check(copy.Grids.Count == m.Grids.Count, $"{copy.Grids.Count} grid lines came back of {m.Grids.Count}");
            Check(copy.Grids.Count(g => g.Label == first.Label) == 2, "line " + first.Label + " is not in both grid systems");
            Check(copy.Grids.Single(g => g.System == "G2").Coordinate == first.Coordinate + 100, "the second system's line moved");
        });

        yield return ("recount 12-21: Story Data keeps a wall's curved bottom edge on the story below", () =>
        {
            var m = Templates.ConcreteFrame("Levels", [6], [4], 2, 3);
            double E(string s) => m.Elevation(m.StoryIndex(s));
            var (top, below) = (m.Stories[2].Name, m.Stories[1].Name);
            var (zTop, zBelow) = (E(top), E(below));
            m.Curves = [new CurveData { Kind = "area", Label = "W1", Story = top, Edge = 1, Type = "Circular Curve", Points = [[0, 0, zBelow], [3, 1, zBelow], [6, 0, zBelow]] },
                        new CurveData { Kind = "area", Label = "W1", Story = top, Edge = 3, Type = "Circular Curve", Points = [[0, 0, zTop], [3, 1, zTop], [6, 0, zTop]] }];
            var before = Enumerable.Range(0, m.Stories.Count).ToDictionary(i => m.Stories[i].Name, m.Elevation);
            m.Stories[1].Height += 0.5;   // the lower story taller: both levels go up 0.5
            CsiProMax.Model.EtabsObjects.FollowLevels(m, before);
            Check(m.Curves[0].Points.All(p => Math.Abs(p[2] - (zBelow + 0.5)) < 1e-9), $"the bottom edge is at {m.Curves[0].Points[0][2]}, not {zBelow + 0.5}");
            Check(m.Curves[1].Points.All(p => Math.Abs(p[2] - (zTop + 0.5)) < 1e-9), $"the top edge is at {m.Curves[1].Points[0][2]}, not {zTop + 0.5}");
        });
    }
}
