using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;
using CsiProMax.CsiTables;
using CsiProMax.Model;

/// <summary>
/// Fixes from the ETABS every-option recount of 2026-12-21 on 00-base (Ahmed "nothing is working"): each one made every
/// later save on the same file refuse.
/// - A floor drawn at Base by a 3D DXF reads back with its CARDINALPOINT inline, where the Engine keeps it on a line of
///   its own: the save called that "other assignments" (EdbSave.SameRest).
/// - Excel/table import of the grid lines put a second grid system's line "A" with the first's (ModelTables, Grids).
/// - Story Data after a curved wall put the wall's bottom edge at its top (EtabsObjects.FollowLevels).
/// - A save left an empty table list, so the next save with nothing changed was refused (ModelFile.Stamp).
/// - Excel/table import of the area sections refused a null area's own section "None" (ModelTables, AreaSections).
/// - A 3D template's column on a joint with nothing connected was refused for want of that joint's lists (EdbEdits.Connect).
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

        yield return ("recount 12-21: a column on a joint with nothing connected gets that joint's lists", () =>
        {
            static CsiProMax.ProgramFiles.ProgramModel Open(byte[] b) => CsiProMax.ProgramFiles.ProgramModel.Open(CsiProMax.ProgramFiles.ProgramFile.Read(b));
            var m = Open(EdbEditsTests.ModelWithColumn());
            Check(new CsiProMax.ProgramFiles.EdbEdits(m).AddJoint(18000, 6000, 3000) == "10", "a lone joint 10 on Story1");
            var back = Open(m.Write());
            var edits = new CsiProMax.ProgramFiles.EdbEdits(back);
            edits.AddColumn(18000, 6000, 3000, 6000, "COL400");
            var again = Open(back.Write());
            var joint = again.Section(4).Items![0].Items!.Single(j => j.Items![0].Text == "10");
            var lists = joint.Items![51].Items![44];
            Check(lists.Items![276].Items is [{ Number: 2 }] && lists.Items[277].Items?.Count == 1, "joint 10 lists the column");
            Check(joint.Items[14].Number == 1 && joint.Items[15].Number == 0, "one object connected, no longer a joint on its own");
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

        yield return ("recount 12-21: a null area's section None goes through the tables", () =>
        {
            var m = Templates.ConcreteFrame("Null", [6, 5], [4], 3, 3.2);
            var a = m.AreaAssigns.First();
            a.Section = "None";
            var tables = ModelTables.Export(m, [ModelTables.AreaSections]);
            var copy = ModelFile.FromJson(ModelFile.ToJson(m));
            ModelTables.Import(copy, tables);
            Check(copy.AreaAssigns.Single(x => x.Label == a.Label && x.Story == a.Story).Section == "None", "the area's section None did not come back");
        });

        yield return ("recount 12-21: an empty table list is no change of the model, a table with a row is", () =>
        {
            var m = Templates.ConcreteFrame("Stamp", [6, 5], [4], 3, 3.2);
            m.DefinitionTables = null; m.Kept = null;
            var none = ModelFile.Stamp(m);
            m.DefinitionTables = new(StringComparer.OrdinalIgnoreCase); m.Kept = new();
            Check(ModelFile.Stamp(m) == none, "an empty table list read as a change");
            Check(m.DefinitionTables is not null, "the stamp changed the model itself");
            m.DefinitionTables["CPM table"] = [new() { ["Name"] = "A" }];
            Check(ModelFile.Stamp(m) != none, "a table with a row did not read as a change");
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

static partial class EdbEditsTests
{
    /// <summary>The test model with a column at plan point 7 (18, 0) m from Story1 to Story2, as the series 3 column test
    /// makes it: something to copy a new column from.</summary>
    internal static byte[] ModelWithColumn()
    {
        var m = Open(Model());
        // A column at plan point 7 (18, 0) m from Story1 to Story2: joints 8 and 9, frame 8, column bay C1.
        var point = Rec("PointName", 1);
        Txt(point.Items![0], G()); Txt(point.Items[1], "7"); Dbl(point.Field("X")!, 18000);
        List(m, 3, 0).Add(point);
        var bay = Rec("LineBay", 1);
        Txt(bay.Items![0], G()); Txt(bay.Items[1], "C1"); bay.Items[4].Number = 7; bay.Items[5].Number = 7; bay.Items[6].Number = 1;
        bay.Items[9] = Curve(0, 0, 0, 0, 0, 0);
        (m.Section(3).Items![1].Items ??= []).Add(bay);
        List(m, 4, 0).Add(Joint("8", 7, 2, 18000, 0, 3000, [(2, 8)], false));
        List(m, 4, 0).Add(Joint("9", 7, 1, 18000, 0, 6000, [(2, 8)], false));
        var column = Frame("8", 1, 1, 2, 1, false);
        var f = column.Items!;
        f[3].Number = 1; f[5].Items = Ints(Kind.Int32, 8, 9); f[7].Number = 1; Dbl(f[20], 3000);
        f[6] = Curve(18000, 0, 3000, 18000, 0, 6000);
        f[6].Items![8].Items = Doubles(0, 0, 0); f[6].Items[9].Items = Doubles(0, 0, 0);
        f[127].Items = Ints(Kind.Byte, 0);
        var inner = new Value { Kind = Kind.GuidRecord, Class = "2463542F-1FE4-4951-8C01-C19FC9D5E2B5", Format = 3, Items = Fields(Layouts.Of("G_2463542F_1FE4_4951_8C01_C19FC9D5E2B5", 3, Version)!) };
        inner.Items![^1] = new Value { Kind = Kind.GuidRecord, Class = RecordReader.NothingObject };
        Dbl(inner.Items[33], 27.3); inner.Items[74].Number = 2;
        var outer = new Value { Kind = Kind.GuidRecord, Class = "F515121A-D220-4BC6-8782-0080413075A1", Format = 1, Items = Fields(Layouts.Of("G_F515121A_D220_4BC6_8782_0080413075A1", 1, Version)!) };
        outer.Items![3] = inner;
        var mesh = Rec("S_FrameAutoMesh", 1);
        mesh.Items![11] = outer;
        f[150] = new Value { Kind = Kind.Record, Name = f[150].Name, Class = mesh.Class, Format = mesh.Format, Items = mesh.Items };
        List(m, 4, 1).Add(column);
        return m.Write();
    }

}
