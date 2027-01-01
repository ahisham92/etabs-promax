using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>
/// Modelling by hand in the Modeler's window (HandModel, HandTools): the same tools as the chat, the Define forms'
/// add, change and delete, undo and redo, and the page's own menus and forms. Ahmed: modelling by hand must be as
/// clear and easy as in the chat, and define everything the way SAP2000 does.
/// </summary>
static class HandModelTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{what}: expected {expected}, got {actual}");
    }

    static JsonObject Do(ICsiLink link, string tool, string args) =>
        HandModel.Handle(link, JsonDocument.Parse($$"""{"tool":"{{tool}}","args":{{args}}}""").RootElement);
    static JsonObject Ok(ICsiLink link, string tool, string args)
    {
        var a = Do(link, tool, args);
        Check(a["ok"]!.GetValue<bool>(), $"{tool} failed: {a["error"]}");
        return a;
    }
    static string Error(ICsiLink link, string tool, string args)
    {
        var a = Do(link, tool, args);
        Check(!a["ok"]!.GetValue<bool>(), $"{tool} should have been refused");
        return a["error"]!.GetValue<string>();
    }
    static JsonObject Undo(ICsiLink link, bool redo = false) => HandModel.Handle(link, JsonDocument.Parse(redo ? """{"redo":true}""" : """{"undo":true}""").RootElement);

    /// <summary>A Modeler with a 2 x 1 bay grid, two stories, and nothing drawn.</summary>
    static OfflineEtabs Grid()
    {
        HandModel.Reset();
        var link = new OfflineEtabs();
        Ok(link, "define_stories", """{"stories":[{"name":"L1","height":3},{"name":"L2","height":3}]}""");
        Ok(link, "define_grids", """{"grids":[{"label":"A","direction":"X","coordinate":0},{"label":"B","direction":"X","coordinate":6},{"label":"C","direction":"X","coordinate":12},{"label":"1","direction":"Y","coordinate":0},{"label":"2","direction":"Y","coordinate":5}]}""");
        return link;
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("hand model: aligning a joint keeps the beam's label and takes the joint's support and the column above with it (SAP2000 button test F, 2026-12-06)", () =>
        {
            var m = Grid();
            Ok(m, "add_beams", """{"lines":[[0,0,6,0]],"stories":["L1"],"section":"ConcBm"}""");
            Ok(m, "add_columns", """{"points":[[6,0]],"stories":["L2"],"section":"ConcCol"}""");
            var beam = m.Model.LineAssigns.Single(a => a.Story == "L1").Label;
            Ok(m, "align_joints", """{"mode":"y","joints":[[6,0,"L1"]],"value":0.5}""");
            var l = m.Model.Line(beam)!;
            Equal(0.5, m.Model.Point(l.PointJ)!.Y, "the beam's end moved");
            var col = m.Model.Line(m.Model.LineAssigns.Single(a => a.Story == "L2").Label)!;
            Equal(0.5, m.Model.Point(col.PointI)!.Y, "the column above stands on the moved joint");
            Equal(0.0, m.Model.Point(col.PointJ)!.Y, "its top stays");
        });
        yield return ("hand model: merging two corners of one floor leaves a triangle that names each joint once (SAP2000 button test G, 2026-12-06)", () =>
        {
            var m = Grid();
            Ok(m, "add_slabs", """{"outlines":[[[0,0],[6,0],[6,5],[0,5]]],"stories":["L1"],"section":"Slab1"}""");
            var a = m.Model.Areas.Single();
            Ok(m, "merge_joints", $$"""{"joints":["{{a.PointNames[0]}}","{{a.PointNames[1]}}"],"tolerance":6.01}""");
            var b = m.Model.Areas.Single();
            Equal(3, b.PointNames.Count, "corners left");
            Equal(3, b.PointNames.Distinct().Count(), "each joint once");
            Equal(3, b.StoriesBelow.Count, "one story offset per corner");
        });
        yield return ("hand model: the window draws with the chat's own tools, on one story or all", () =>
        {
            var m = Grid();
            Ok(m, "add_columns", """{"points":[[0,0],[6,0],[12,0],[0,5],[6,5],[12,5]],"stories":["L1","L2"],"section":"ConcCol"}""");
            Ok(m, "add_beams", """{"lines":[[0,0,6,0],[6,0,12,0]],"stories":["L2"],"section":"ConcBm"}""");
            Ok(m, "add_slabs", """{"outlines":[[[0,0],[6,0],[6,5],[0,5]]],"stories":["L1","L2"],"section":"Slab1"}""");
            Equal(14, m.Model.LineAssigns.Count, "12 columns and 2 beams"); Equal(2, m.Model.AreaAssigns.Count, "a floor on each story");
            Ok(m, "set_supports", """{"type":"fixed","at_base":true}""");
            Equal(6, m.Model.PointAssigns.Count(p => p.Restraint is not null), "a support under each column");
            Ok(m, "set_loads", """{"areas":["F1@L1","F1@L2"],"pattern":"Live","value":3}""");
            Equal(2, m.Model.AreaLoads.Count, "the floors are loaded");
            Ok(m, "delete_objects", """{"frames":["B1@L2"]}""");
            Equal(13, m.Model.LineAssigns.Count, "deleted by hand, with no question (Undo brings it back)");
            Check(Error(new MemoryEtabs(), "add_columns", """{"points":[[0,0]],"section":"C"}""").Contains("Modeler"), "only in the Modeler, never in a CSI program");
            Check(Error(m, "run_etabs_code", "{}").Contains("no Modeler command"), "no code from the page");
            Check(Error(m, "run_analysis", "{}").Contains("no Modeler command"), "no analysis from the page");
        });

        yield return ("hand model: beams, slabs and joints go on the base level when it is named; columns and walls there say why", () =>
        {
            // A plan view at the base level (Move Up from the top story comes round to it) draws there too.
            var m = Grid();
            var b = m.Stories()[0].Name;
            Ok(m, "add_beams", $$"""{"lines":[[0,0,6,0]],"stories":["{{b}}"],"section":"ConcBm"}""");
            Ok(m, "add_slabs", $$"""{"outlines":[[[0,0],[6,0],[6,5],[0,5]]],"stories":["{{b}}"],"section":"Slab1"}""");
            Ok(m, "add_joints", $$"""{"points":[[12,5]],"stories":["{{b}}"]}""");
            Equal(1, m.Model.LineAssigns.Count(l => l.Story == b), "a grade beam on the base level");
            Equal(1, m.Model.AreaAssigns.Count(x => x.Story == b), "a mat on the base level");
            var why = Error(m, "add_columns", $$"""{"points":[[0,0]],"stories":["{{b}}"],"section":"ConcCol"}""");
            Check(why.Contains("bottom level") && why.Contains("L1"), "a column on the base level says why, and where it can go: " + why);
            Check(Error(m, "add_walls", $$"""{"lines":[[0,0,6,0]],"stories":["{{b}}"],"section":"Slab1"}""").Contains("bottom level"), "a wall on the base level says why too");
            Ok(m, "add_beams", """{"lines":[[0,5,6,5]],"section":"ConcBm"}""");
            Equal(1, m.Model.LineAssigns.Count(l => l.Story == b), "with no story named, beams go on every story above the base, not on it");
        });

        yield return ("work planes: by three points, two frames or an area; renamed and deleted; in the Modeler's file only; in step with the units", () =>
        {
            var m = Grid(); // L1 at 3 m
            Ok(m, "add_columns", """{"points":[[0,0],[6,0]],"stories":["L1"],"section":"ConcCol"}""");
            Ok(m, "add_beams", """{"lines":[[0,0,6,0],[0,5,6,5]],"stories":["L1"],"section":"ConcBm"}""");
            Ok(m, "add_slabs", """{"outlines":[[[0,0],[6,0],[6,5],[0,5]]],"stories":["L1"],"section":"Slab1"}""");
            var frames = Physical.Frames(m.Model).ToList();
            static string Name(PhysicalFrame f) => f.Label + "@" + f.Story;
            var column = frames.First(f => f.Kind == LineKind.Column && Math.Abs(f.I.X) < 1e-9);
            var column6 = frames.First(f => f.Kind == LineKind.Column && Math.Abs(f.I.X - 6) < 1e-9);
            var beam0 = frames.First(f => f.Kind == LineKind.Beam && Math.Abs(f.I.Y) < 1e-9);
            var beam5 = frames.First(f => f.Kind == LineKind.Beam && Math.Abs(f.I.Y - 5) < 1e-9);
            var floor = Physical.Areas(m.Model).First();

            Ok(m, "define_work_plane", """{"name":"Sloped","points":[[0,0,0],[6,0,0],[0,5,3]]}""");
            Ok(m, "define_work_plane", $$"""{"name":"Level L1","frames":["{{Name(beam0)}}","{{Name(beam5)}}"]}""");
            Ok(m, "define_work_plane", $$"""{"name":"Grid 1","frames":["{{Name(column)}}","{{Name(beam0)}}"]}""");
            Ok(m, "define_work_plane", $$"""{"name":"Slab","area":"{{floor.Label}}@{{floor.Story}}"}""");
            Ok(m, "define_work_plane", $$"""{"name":"Grid B","frame":"{{Name(column6)}}","point":[6,5,3]}""");
            WorkPlane Plane(string n) => m.Model.WorkPlanes!.Single(w => w.Name == n);
            Equal(5, m.Model.WorkPlanes!.Count, "five work planes");
            Check(Math.Abs(WorkPlanes.Normal(Plane("Grid B"))[0]) > 0.999999, "a column and a point off it make the plane of their grid line (x = 6)");
            Check(Error(m, "define_work_plane", $$"""{"name":"Bad","frame":"{{Name(column6)}}","point":[6,0,1.5]}""").Contains("on the frame's line"), "a point on the frame's line makes no plane");
            Check(Error(m, "define_work_plane", $$"""{"name":"Bad","frame":"{{Name(column6)}}"}""").Contains("give the point"), "a frame needs its point");
            Ok(m, "delete_definition", """{"kind":"work_plane","name":"Grid B"}""");
            Check(Math.Abs(WorkPlanes.Normal(Plane("Level L1"))[2]) > 0.999999, "two parallel beams on a story make a level plane");
            Check(Math.Abs(WorkPlanes.Normal(Plane("Grid 1"))[1]) > 0.999999, "a column and the beam it meets make the plane of their grid line");
            Check(Math.Abs(WorkPlanes.Normal(Plane("Slab"))[2]) > 0.999999 && WorkPlanes.Distance(Plane("Slab"), new Xyz(3, 2, 3)) < 1e-9, "a floor makes the level plane it lies in");

            Check(Error(m, "define_work_plane", """{"name":"Bad","points":[[0,0,0],[1,1,1],[2,2,2]]}""").Contains("one line"), "three points on one line make no plane");
            Check(Error(m, "define_work_plane", $$"""{"name":"Bad","frames":["{{Name(column6)}}","{{Name(beam5)}}"]}""").Contains("skew"), "two skew frames make no plane");
            Check(Error(m, "define_work_plane", $$"""{"name":"Bad","frames":["{{Name(beam0)}}","{{Name(beam0)}}"]}""").Contains("one line"), "a frame with itself makes no plane");
            Check(Error(m, "define_work_plane", """{"name":"Sloped","points":[[0,0,0],[6,0,0],[0,5,1]]}""").Contains("already"), "names are the planes' own");
            Check(Error(m, "define_work_plane", """{"name":"New"}""").Contains("Give the plane"), "a new plane needs its points, frames or area");

            Ok(m, "define_work_plane", """{"name":"Ramp","was":"Sloped"}""");
            Check(m.Model.WorkPlanes!.Exists(w => w.Name == "Ramp") && !m.Model.WorkPlanes.Exists(w => w.Name == "Sloped"), "renamed, keeping its plane");
            Ok(m, "delete_definition", """{"kind":"work_plane","name":"Ramp"}""");
            Equal(3, m.Model.WorkPlanes!.Count, "deleted");
            Check(Error(m, "delete_definition", """{"kind":"work_plane","name":"Ramp"}""").Contains("no work plane"), "a plane that is not there");
            var defs = Ok(m, "model_definitions", "{}")["result"]!["work_planes"]!.AsArray();
            Equal(3, defs.Count, "the Define form lists them");

            var json = ModelFile.ToJson(m.Model);
            Check(json.Contains("\"workPlanes\"") && json.Contains("Grid 1"), "kept in the Modeler's file");
            Equal(3, ModelFile.FromJson(json).WorkPlanes!.Count, "and read back from it");
            Check(!CsiProMax.E2k.E2kWriter.Write(m.Model).Contains("Grid 1"), "not written to the .e2k");
            var ft = ModelUnits.Convert(m.Model, new CsiProMax.Model.Units { Force = "kip", Length = "ft", Temperature = "F" });
            Check(Math.Abs(ft.WorkPlanes!.Single(w => w.Name == "Level L1").Points[0][2] - 3 / 0.3048) < 1e-6, "a units change turns the planes' points too");
        });

        yield return ("drawing by points at story levels: frames and areas take their type from their inclination (Options > Tolerances), one object across stories; ends off the levels stand where they were drawn, in SAFE too", () =>
        {
            var m = Grid(); // Base 0, L1 3, L2 6
            List<string> Names(JsonNode r, string key) => r["result"]![key]!.AsArray().Select(x => x!.GetValue<string>()).ToList();
            var f = Names(Ok(m, "add_frames_by_points", """{"frames":[[0,0,3,6,0,3],[0,0,0,0,0,6],[0,0,0,6,0,6],[6,0,6,12,0,3],[0,5,0,12,5,3],[12,5,0,12.03,5,3]],"section":"ConcCol"}"""), "frames");
            LineObject L(int i) => m.Model.Line(f[i].Split('@')[0])!;
            Check(L(0).Kind == LineKind.Beam && f[0].EndsWith("@L1"), "two ends on one level make a beam on it");
            Check(L(1).Kind == LineKind.Column && L(1).StoriesBelowI == 2 && f[1].EndsWith("@L2"), "one end above the other makes a column, one object from the base to L2");
            Check(L(2).Kind == LineKind.Brace && L(2).StoriesBelowI == 2 && f[2].EndsWith("@L2"), "45 degrees makes a brace, across both stories");
            var down = Physical.Frames(m.Model).Single(x => x.Label + "@" + x.Story == f[3]);
            Check(L(3).Kind == LineKind.Brace && down.I == new Xyz(12, 0, 3) && down.J == new Xyz(6, 0, 6), "a brace drawn downwards runs from its lower end up");
            Check(L(4).Kind == LineKind.Beam && L(4).StoriesBelowI == 1 && f[4].EndsWith("@L1"), "14 degrees from horizontal is within the 20 of Options > Tolerances: a sloped beam, from the base to L1");
            Check(L(5).Kind == LineKind.Column && L(5).PointI != L(5).PointJ, "0.6 degrees from vertical is within the 1: a column, leaning");
            Ok(m, "set_program_form", """{"table":"Preferences - Tolerance","values":{"MaxInclHorzBmFlr":"10","MaxInclVertCol":"0.5"}}""");
            Check(m.Model.Inclinations() == (0.5, 10), "the tolerances are read from Options > Tolerances");
            var again = Names(Ok(m, "add_frames_by_points", """{"frames":[[6,5,0,18,5,3],[0,5,0,0.03,5,3]],"section":"ConcCol"}"""), "frames");
            Check(m.Model.Line(again[0].Split('@')[0])!.Kind == LineKind.Brace && m.Model.Line(again[1].Split('@')[0])!.Kind == LineKind.Brace, "with 10 and 0.5 degrees the sloped beam and the leaning column are braces");
            Ok(m, "set_program_form", """{"table":"Preferences - Tolerance","values":{"MaxInclHorzBmFlr":"","MaxInclVertCol":""}}""");
            Check(m.Model.Inclinations() == (1, 20), "blank is ETABS's default, 1 and 20");
            // ETABS draws it there (F12, A20 of its own saves, 2027-01-01); SAFE is taken to do the same (Ahmed 2027-01-01; docs/NOT-PROVEN.md).
            foreach (var program in new[] { ProgramOptions.Etabs, ProgramOptions.Safe })
            {
                var between = Grid(); between.Model.Target = program;
                Ok(between, "add_frames_by_points", """{"frames":[[0,0,1.5,6,0,3]],"section":"ConcCol"}""");
                var it = Physical.Frames(between.Model).Single();
                Check(it.I == new Xyz(0, 0, 1.5) && it.J == new Xyz(6, 0, 3) || it.J == new Xyz(0, 0, 1.5) && it.I == new Xyz(6, 0, 3), $"{program}: an end between levels: {it.I} {it.J}");
            }
            m.Model.Target = ProgramOptions.Etabs;
            Check(Error(m, "add_frames_by_points", """{"frames":[[6,5,3,6,5,3]],"section":"ConcCol"}""").Contains("two different ends"), "a frame needs two ends");
            Check(Error(m, "add_frames_by_points", """{"frames":[[0,0,3,6,0]],"section":"ConcCol"}""").Contains("6 numbers"), "each frame is six numbers");

            var a = Names(Ok(m, "add_areas_by_points", """{"areas":[[[0,0,3],[6,0,3],[6,5,3],[0,5,3]],[[0,0,0],[6,0,0],[6,0,6],[0,0,6]],[[0,0,0],[6,0,0],[6,5,3],[0,5,3]],[[12,0,0],[12,5,0],[12,5,6]],[[0,0,0],[12,0,0],[12,12,3],[0,12,3]]],"section":"Slab1","wall_section":"Wall1"}"""), "areas");
            AreaAssign S(int i) => m.Model.AreaAssigns.Single(x => x.Label + "@" + x.Story == a[i]);
            AreaObject A(int i) => m.Model.Area(a[i].Split('@')[0])!;
            Check(A(0).Kind == AreaKind.Floor && A(0).StoriesBelow.All(b => b == 0) && a[0].EndsWith("@L1"), "corners on one level make a floor on it");
            Check(A(1).Kind == AreaKind.Wall && A(1).StoriesBelow.SequenceEqual([2, 2, 0, 0]) && a[1].EndsWith("@L2"), "upright, a wall: one object from the base to L2");
            Check(A(2).Kind == AreaKind.Wall && A(2).StoriesBelow.SequenceEqual([1, 1, 0, 0]) && a[2].EndsWith("@L1") && a[2].StartsWith('W') && S(2).Section == "Slab1", "sloped, a wall with the section given, as ETABS 23.2 keeps it (no ramp object, R41)");
            Check(A(3).Kind == AreaKind.Wall && A(3).StoriesBelow.SequenceEqual([2, 2, 0]), "a three-cornered wall too");
            Check(A(4).Kind == AreaKind.Floor && A(4).StoriesBelow.SequenceEqual([1, 1, 0, 0]), "14 degrees from level is within the 20: a sloped floor, from the base to L1");
            Check(S(1).Section == "Wall1" && S(3).Section == "Wall1" && S(0).Section == "Slab1" && S(2).Section == "Slab1" && S(4).Section == "Slab1", "the walls take the wall section, the floors and the ramp the other");
            var ramp = Physical.Areas(m.Model).Single(x => x.Label + "@" + x.Story == a[2]);
            Check(ramp.Corners.SequenceEqual([new Xyz(0, 0, 0), new Xyz(6, 0, 0), new Xyz(6, 5, 3), new Xyz(0, 5, 3)]), "the ramp's corners are where they were drawn");
            Check(Error(m, "add_areas_by_points", """{"areas":[[[0,0,0],[6,0,0],[6,5,3],[0,5,0]]],"section":"Slab1"}""").Contains("not flat"), "corners not in one plane are refused");
            foreach (var program in new[] { ProgramOptions.Etabs, ProgramOptions.Safe })
            {
                var between = Grid(); between.Model.Target = program;
                Ok(between, "add_areas_by_points", """{"areas":[[[0,0,0],[6,0,0],[6,5,1]]],"section":"Slab1"}""");
                Check(Physical.Areas(between.Model).Single().Corners.SequenceEqual([new Xyz(0, 0, 0), new Xyz(6, 0, 0), new Xyz(6, 5, 1)]), program + ": a corner between levels stands where it was drawn");
            }
            Check(Error(m, "add_areas_by_points", """{"areas":[[[0,0,3],[6,0,3],[6,5,3],[6,0,3]]],"section":"Slab1"}""").Contains("at one place"), "two corners at one place are refused");
            Check(Error(m, "add_areas_by_points", """{"areas":[[[0,0,3],[6,0,3],[6,5,3]]],"section":"Nope"}""").Contains("no slab or wall section"), "the section must be there");

            var back = CsiProMax.E2k.E2kReader.Read(CsiProMax.E2k.E2kWriter.Write(m.Model));
            Check(back.Lines.Exists(l => l.Kind == LineKind.Brace && l.StoriesBelowI == 2) && back.Lines.Exists(l => l.Kind == LineKind.Beam && l.StoriesBelowI == 1) && back.Areas.Exists(x => x.Kind == AreaKind.Wall && x.StoriesBelow.SequenceEqual([2, 2, 0, 0])) && back.Areas.Exists(x => x.Kind == AreaKind.Wall && x.StoriesBelow.SequenceEqual([1, 1, 0, 0])),
                "the .e2k keeps them across their stories");
        });

        yield return ("hand model: undo and redo step through every change, the chat's too", () =>
        {
            var m = Grid();
            Ok(m, "add_columns", """{"points":[[0,0]],"stories":["L1"],"section":"ConcCol"}""");
            var a = Ok(m, "add_columns", """{"points":[[6,0]],"stories":["L1"],"section":"ConcCol"}""");
            Check(a["undo"]!.GetValue<string>().Contains("columns"), "the Edit menu names what Undo undoes");
            Equal(2, m.Model.LineAssigns.Count, "two columns");
            var u = Undo(m);
            Check(u["ok"]!.GetValue<bool>() && u["redo"] is not null, "undone, and it can be redone"); Equal(1, m.Model.LineAssigns.Count, "one column after undo");
            Undo(m); Equal(0, m.Model.LineAssigns.Count, "none after two undos");
            Undo(m, redo: true); Undo(m, redo: true); Equal(2, m.Model.LineAssigns.Count, "both back after two redos");
            Check(m.Unsaved, "an undo or redo counts as a change to save");
            // A change by the chat is a step like any other (Ahmed 2026-12-31): undone first, and the steps before it are still there.
            HandModel.Tools["add_beams"].Invoke(JsonDocument.Parse("""{"lines":[[0,0,6,0]],"stories":["L1"],"section":"ConcBm"}""").RootElement, m);
            m.AddFrame(0, 0, 3, 0, 6, 3, "ConcBm");
            Equal(4, m.Model.LineAssigns.Count, "the chat drew two beams");
            Undo(m); Equal(3, m.Model.LineAssigns.Count, "the last change is undone, though no tool of the window made it");
            Check(Undo(m)["did"]!.GetValue<string>().Contains("beam"), "the chat's step has its name"); Equal(2, m.Model.LineAssigns.Count, "the chat's beam is undone");
            Check(Undo(m)["ok"]!.GetValue<bool>(), "and the hand's step before it"); Equal(1, m.Model.LineAssigns.Count, "one column again");
            Undo(m, redo: true); Undo(m, redo: true); Undo(m, redo: true); Equal(4, m.Model.LineAssigns.Count, "all come back");
            // A new hand change starts the history again; reading never adds a step.
            Ok(m, "add_columns", """{"points":[[12,0]],"stories":["L1"],"section":"ConcCol"}""");
            var steps = Ok(m, "model_definitions", "{}")["undo"]!.GetValue<string>();
            Check(steps.Contains("columns"), "reading the definitions is not a step");
            Check(Undo(m)["ok"]!.GetValue<bool>(), "undo works again after a new hand change");
            HandModel.Reset();
            Check(!Undo(m)["ok"]!.GetValue<bool>(), "nothing to undo after a reset");
        });

        yield return ("hand model: story data renames, changes heights, adds and deletes stories with what stands on them", () =>
        {
            var m = Grid();
            Ok(m, "add_columns", """{"points":[[0,0]],"stories":["L1","L2"],"section":"ConcCol"}""");
            Ok(m, "define_stories", """{"base_name":"Base","base_elevation":-1,"stories":[{"name":"Ground","height":4,"was":"L1"},{"name":"Roof","height":3.5}]}""");
            Equal("Base,Ground,Roof", string.Join(",", m.Model.Stories.Select(s => s.Name)), "story names");
            Equal(3.0, m.Model.Elevation(1), "elevations follow the base and the heights");
            Equal(1, m.Model.LineAssigns.Count, "the column on the deleted story L2 went with it");
            Equal("Ground", m.Model.LineAssigns[0].Story, "the column on L1 follows its new name");
            Check(Error(m, "define_stories", """{"stories":[{"name":"A","height":0}]}""").Contains("height"), "a story needs a height");
            Check(Error(m, "define_stories", """{"stories":[{"name":"A","height":3},{"name":"A","height":3}]}""").Contains("Two stories"), "names are unique");
        });

        yield return ("hand model: grid data is replaced as the form shows it", () =>
        {
            var m = Grid();
            Ok(m, "define_grids", """{"grids":[{"label":"A","direction":"X","coordinate":0},{"label":"B","direction":"X","coordinate":8},{"label":"1","direction":"Y","coordinate":0}]}""");
            Equal("A:X:0,B:X:8,1:Y:0", string.Join(",", m.Model.Grids.Select(g => $"{g.Label}:{g.Direction}:{g.Coordinate}")), "grid lines");
            Check(Error(m, "define_grids", """{"grids":[{"label":"A","direction":"X","coordinate":0},{"label":"A","direction":"Y","coordinate":0}]}""").Contains("Two grid"), "labels are unique");
        });

        yield return ("hand model: an ETABS model keeps several mass sources from the Mass Source list: Add New, Modify/Show, Default Mass Source and Delete, each with ETABS's mass options (PR 809, 2026-12-14)", () =>
        {
            var m = Grid();
            Ok(m, "define_mass_source", """{"add":true,"name":"MsSrc2","elements":false,"added_mass":true,"loads":[{"pattern":"Dead","factor":1}],"move":true,"move_x":0.05,"move_y":0.03,"lump":false,"default":true}""");
            var all = CsiProMax.Lateral.MassSource.All(m.Model);
            Check(all.Count == 2 && all.Single(s => s.IsDefault).Name == "MsSrc2", "two sources, MsSrc2 the default: " + string.Join(", ", all.Select(s => s.Name + (s.IsDefault ? "*" : ""))));
            var two = all.Single(s => s.Name == "MsSrc2");
            Check(two.Move && two.MoveX == 0.05 && two.MoveY == 0.03 && !two.Lump && !two.Elements, "MsSrc2 keeps the ETABS options it was given");
            var first = all.Single(s => s.Name != "MsSrc2").Name;
            Ok(m, "define_mass_source", $$"""{"was":"{{first}}","name":"{{first}}","elements":true,"added_mass":true,"loads":[],"default":true}""");
            Check(CsiProMax.Lateral.MassSource.All(m.Model).Single(s => s.IsDefault).Name == first, "the Default Mass Source box moved the default back");
            var sources = Ok(m, "analysis_definitions", "{}")["result"]!["mass_sources"]!.AsArray();
            Check(sources.Count == 2 && sources.Any(x => x!["name"]!.GetValue<string>() == "MsSrc2" && x["move"]!.GetValue<bool>()), "the list the form reads gives each source's options");
            Ok(m, "delete_definition", """{"kind":"mass_source","name":"MsSrc2"}""");
            Check(CsiProMax.Lateral.MassSource.All(m.Model).Count <= 1, "Delete Mass Source took MsSrc2 out");
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("if (program === \"sap2000\" || program === \"etabs\") return hmSapMass(a, again);") && html.Contains("free(program === \"sap2000\" ? \"MSSSRC\" : \"MsSrc\")"), "the ETABS Mass Source list is not the several-sources one");
        });
        yield return ("hand model: Edit Stories and Grid Systems lists every grid system and each line's system, and its Add New / Copy / Delete / Modify buttons go through define_grid_system (E4, E7 2026-12-14)", () =>
        {
            var m = Grid();
            var g1 = m.Model.GridSystem;
            Ok(m, "define_grid_system", """{"name":"G2","type":"Cylindrical","grids":[{"label":"A","direction":"R","coordinate":0},{"label":"B","direction":"R","coordinate":6},{"label":"1","direction":"T","coordinate":0},{"label":"2","direction":"T","coordinate":30}]}""");
            Ok(m, "define_grid_system", $$"""{"name":"G3","copy_of":"{{g1}}"}""");
            var d = Ok(m, "model_definitions", "{}")["result"]!;
            var names = d["grid_systems"]!.AsArray().Select(n => n!.GetValue<string>()).ToList();
            Check(names.SequenceEqual(new[] { g1, "G2", "G3" }), "the grid systems listed: " + string.Join(", ", names));
            var g2 = d["grids"]!.AsArray().Where(g => g!["system"]!.GetValue<string>() == "G2").ToList();
            Equal(4, g2.Count, "G2's lines with their system");
            Check(g2.Count(g => g!["direction"]!.GetValue<string>() == "T") == 2, "G2 keeps its T lines");
            Ok(m, "define_grid_system", """{"name":"G2","grids":[{"label":"A","direction":"R","coordinate":0},{"label":"1","direction":"T","coordinate":0}]}""");
            Equal(2, Ok(m, "model_definitions", "{}")["result"]!["grids"]!.AsArray().Count(g => g!["system"]!.GetValue<string>() == "G2"), "Modify/Show Grid System replaced G2's lines");
            Ok(m, "define_grid_system", """{"name":"G3","delete":true}""");
            Check(!Ok(m, "model_definitions", "{}")["result"]!["grid_systems"]!.AsArray().Any(n => n!.GetValue<string>() == "G3"), "Delete Grid System took G3 out");
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var part in new[] { "<button id=\"sgGA\">Add New Grid System...</button>", "id=\"sgGD\"", "id=\"sgGC\"", "hmRun(\"define_grid_system\", {name: n, delete: true})", "q(d, \"#sgG\").onclick = () => hmGrids(q(d, \"#sgL\").value);", "submit(d, \"define_grid_system\", {name: sys" })
                Check(html.Contains(part), "Edit Stories and Grid Systems lacks " + part);
        });
        yield return ("hand model: define_grid_system adds, copies, places and deletes a grid system as ETABS's E4 save wrote them (2026-12-14)", () =>
        {
            var m = Grid();
            var g1 = m.Model.GridSystem;
            Ok(m, "define_grid_system", """{"name":"G2","origin_x":10,"origin_y":5,"rotation":30,"grids":[{"label":"A","direction":"X","coordinate":0},{"label":"1","direction":"Y","coordinate":0}]}""");
            Ok(m, "define_grid_system", $$"""{"name":"G3","copy_of":"{{g1}}"}""");
            Ok(m, "define_grid_system", $$"""{"name":"{{g1}}","origin_x":10,"origin_y":5,"rotation":30,"top_story":"L1","bottom_story":"{{m.Model.Stories[0].Name}}","reference_planes":[{"z":5,"label":"CPM-PL"}],"reference_points":[{"x":1,"y":2}]}""");
            var g2 = m.Model.MoreGridSystems.Single(g => g.Name == "G2");
            Equal("TYPE \"CARTESIAN\" UX 10 UY 5 RZ 30", string.Join(" ", g2.Extra.Take(8)), "G2's words in ETABS's order");
            Equal("A:X,1:Y", string.Join(",", m.Model.Grids.Where(g => g.System == "G2").Select(g => $"{g.Label}:{g.Direction}")), "G2's lines");
            Equal(5, m.Model.Grids.Count(g => g.System == "G3"), "G3 copies the first system's lines");
            Check(string.Join(" ", m.Model.GridSystemExtra).Contains("TOPSTORY \"L1\""), "the first system's story range");
            Equal("CPM-PL", m.Model.ReferencePlanes!.Single().Label, "the reference plane");
            Equal(5, m.Model.Grids.Count(g => string.IsNullOrEmpty(g.System) || g.System == g1), "the first system's lines stay");
            Ok(m, "define_grids", """{"grids":[{"label":"A","direction":"X","coordinate":0}]}""");
            Equal(5, m.Model.Grids.Count(g => g.System == "G3"), "define_grids leaves the other systems' lines");
            Ok(m, "define_grid_system", """{"name":"G3","delete":true}""");
            Check(m.Model.MoreGridSystems.All(g => g.Name != "G3") && m.Model.Grids.All(g => g.System != "G3"), "G3 deleted with its lines");
            Check(Error(m, "define_grid_system", $$"""{"name":"{{g1}}","delete":true}""").Contains("first grid system"), "the first system stays");
            // A cylindrical system as E7's G4: R lines and T lines in degrees, bubbles at the end.
            Ok(m, "define_grid_system", """{"name":"G4","type":"Cylindrical","grids":[{"label":"A","direction":"R","coordinate":0},{"label":"B","direction":"R","coordinate":6},{"label":"4","direction":"T","coordinate":0},{"label":"3","direction":"T","coordinate":30}]}""");
            Equal("TYPE \"CYLINDRICAL\"", string.Join(" ", m.Model.MoreGridSystems.Single(g => g.Name == "G4").Extra.Take(2)), "G4 cylindrical");
            Equal("A:R:End,B:R:End,4:T:End,3:T:End", string.Join(",", m.Model.Grids.Where(g => g.System == "G4").Select(g => $"{g.Label}:{g.Direction}:{StoryGridOptions.Bubble(g)}")), "G4's lines");
            Check(Error(m, "define_grid_system", """{"name":"G5","type":"Cylindrical","grids":[{"label":"A","direction":"X","coordinate":0}]}""").Contains("R or T"), "X lines refused in a cylindrical system");
            Check(Error(m, "define_grid_system", """{"name":"G4","type":"Cartesian"}""").Contains("keeps its type"), "a system keeps its type");
        });
        yield return ("hand model: Edit > Modify/Show Grid System is ETABS 23.2's Grid System Data (as pictured on Ahmed's PC, 2026-11-27) and reads back what it wrote: origin, story range, bubble size, reference points and planes (Ahmed 2026-12-15)", () =>
        {
            var m = Grid();
            var g1 = m.Model.GridSystem;
            var baseName = m.Model.Stories[0].Name;
            // What the form's OK sends for the first system: the settings through define_grid_system, the lines through define_grids.
            Ok(m, "define_grid_system", $$"""{"name":"{{g1}}","origin_x":10,"origin_y":5,"rotation":30,"top_story":"L1","bottom_story":"{{baseName}}","reference_points":[{"x":1,"y":2,"visible":false}],"reference_planes":[{"z":5,"label":"CPM-PL","visible":true}]}""");
            Ok(m, "define_grids", $$"""{"system_name":"{{g1}}","bubble_size":1.5,"grids":[{"label":"A","direction":"X","coordinate":0},{"label":"B","direction":"X","coordinate":6},{"label":"1","direction":"Y","coordinate":0,"visible":false,"bubble":"End"}]}""");
            var data = Ok(m, "model_definitions", "{}")["result"]!["grid_system_data"]!.AsArray();
            var s = data.Single(x => x!["name"]!.GetValue<string>() == g1)!;
            Equal(10.0, s["origin_x"]!.GetValue<double>(), "Global X read back");
            Equal(5.0, s["origin_y"]!.GetValue<double>(), "Global Y read back");
            Equal(30.0, s["rotation"]!.GetValue<double>(), "Rotation read back");
            Equal(1.5, s["bubble_size"]!.GetValue<double>(), "Bubble Size read back");
            Equal("L1", s["top_story"]!.GetValue<string>(), "Top Story read back");
            Equal(baseName, s["bottom_story"]!.GetValue<string>(), "Bottom Story read back");
            Check(s["reference_points"]!.AsArray().Single()!["visible"]!.GetValue<bool>() == false && s["reference_points"]!.AsArray().Single()!["y"]!.GetValue<double>() == 2, "Reference Points read back");
            Equal("CPM-PL", s["reference_planes"]!.AsArray().Single()!["label"]!.GetValue<string>(), "Reference Planes read back");
            var lines = Ok(m, "model_definitions", "{}")["result"]!["grids"]!.AsArray().Where(g => g!["system"]!.GetValue<string>() == g1).ToList();
            Equal("A:X:0:true,B:X:6:true,1:Y:0:false", string.Join(",", lines.Select(g => $"{g!["label"]}:{g["direction"]}:{g["coordinate"]}:{g["visible"]}")), "the lines read back");
            // Default - All Stories: both left out.
            Ok(m, "define_grid_system", $$"""{"name":"{{g1}}","top_story":null,"bottom_story":null}""");
            Check(Ok(m, "model_definitions", "{}")["result"]!["grid_system_data"]!.AsArray().Single(x => x!["name"]!.GetValue<string>() == g1)!["top_story"] is null, "Default - All Stories read back");
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var at = html.IndexOf("function etGridData(", StringComparison.Ordinal);
            Check(at > 0 && html.Contains("if (program === \"etabs\" && !cyl) return etGridData(defs, sys, first, mine);", StringComparison.Ordinal), "Edit's Modify/Show Grid System does not open ETABS's Grid System Data");
            var form = html[at..html.IndexOf("\n}\n", at, StringComparison.Ordinal)];
            var order = new[] { "<legend>Grid System Name</legend>", "<legend>System Origin</legend>", "Global X", "Global Y", "<span>Rotation</span>", "<span>deg</span>", "<legend>Story Range Option</legend>", ">Default - All Stories</label>", ">User Specified</label>",
                "Top Story", "Bottom Story", "<legend>Click to Modify/Show:</legend>", "Reference Points...</button>", "Reference Planes...</button>", "<legend>Options</legend>", "Bubble Size", "Grid Color", "id=\"gPic\"",
                "<legend>Rectangular Grids</legend>", "Display Grid Data as Ordinates", "Display Grid Data as Spacing", "Quick Start New Rectangular Grids...</button>",
                "<legend>General Grids</legend>", "<th>Grid ID</th><th>X1 (${ul})</th><th>Y1 (${ul})</th><th>X2 (${ul})</th><th>Y2 (${ul})</th><th>Visible</th><th>Bubble Loc</th>", ">Add</button>", ">Delete</button>", ">Sort by ID</button>" };
            var last = -1;
            foreach (var item in order)
            {
                var i = form.IndexOf(item, last + 1, StringComparison.Ordinal);
                Check(i > last, "Grid System Data: " + item + (form.Contains(item, StringComparison.Ordinal) ? " is out of ETABS's order" : " is missing"));
                last = i;
            }
            foreach (var part in new[] { "nmRefPoints(g, u)", "nmRefPlanes(g, u)", "nmQuickGrids(g, u, refill)", "hmRun(\"define_grid_system\", {name: sys, ...more}, true)", "hmRun(first ? \"define_grids\" : \"define_grid_system\"", "b.style.visibility = asSpacing() ? \"hidden\" : \"\"" })
                Check(form.Contains(part, StringComparison.Ordinal), "Grid System Data lacks " + part);
        });

        yield return ("hand model: materials and sections are added, changed, renamed and deleted the way SAP2000's forms do", () =>
        {
            var m = Grid();
            Ok(m, "define_material", """{"name":"C40","fc":40000,"elastic_modulus":35000000,"unit_weight":25}""");
            Ok(m, "define_frame_section", """{"name":"C600","kind":"column","depth":0.6,"width":0.6,"material":"C40"}""");
            Ok(m, "add_columns", """{"points":[[0,0]],"stories":["L1"],"section":"C600"}""");
            Ok(m, "define_frame_section", """{"name":"C650","was":"C600","kind":"column","depth":0.65,"width":0.6,"material":"C40"}""");
            Equal("C650", m.Model.LineAssigns[0].Section, "the column keeps its section under the new name");
            Equal(0.65, m.Model.FrameSections.Find(s => s.Name == "C650")!.Number("D"), "the new depth");
            Check(m.Model.Passthrough.Find(s => s.Heading == "CONCRETE SECTIONS")!.Lines.Any(l => l.Contains("\"C650\"")), "ETABS's reinforcement line follows the name");
            Ok(m, "define_material", """{"name":"C45","was":"C40","fc":45000,"elastic_modulus":36000000}""");
            Equal("C45", m.Model.FrameSections.Find(s => s.Name == "C650")!.Material, "the section follows the material's new name");
            Check(Error(m, "delete_definition", """{"kind":"frame_section","name":"C650"}""").Contains("used by 1"), "a section in use is not deleted");
            Check(Error(m, "delete_definition", """{"kind":"material","name":"C45"}""").Contains("used by"), "a material in use is not deleted");
            Ok(m, "define_shell_section", """{"name":"S250","kind":"slab","thickness":0.25}""");
            Ok(m, "define_shell_section", """{"name":"S260","was":"S250","kind":"slab","thickness":0.26}""");
            Equal(0.26, m.Model.ShellSections.Find(s => s.Name == "S260")!.Thickness, "slab thickness changed");
            Ok(m, "delete_definition", """{"kind":"shell_section","name":"S260"}""");
            Check(!m.Model.ShellSections.Exists(s => s.Name == "S260"), "an unused slab section is deleted");
            Check(Error(m, "define_frame_section", """{"name":"ConcBm","kind":"beam","depth":0.5,"width":0.3}""").Contains("already"), "no two sections with one name");
            var d = Ok(m, "model_definitions", "{}")["result"]!;
            Check(d["frame_sections"]!.AsArray().Any(s => s!["name"]!.GetValue<string>() == "C650" && s["used"]!.GetValue<int>() == 1 && s["editable"]!.GetValue<bool>()), "the forms see each section, its size and its use");
            Check(d["materials"]!.AsArray().Any(x => x!["name"]!.GetValue<string>() == "C45" && x["fc"]!.GetValue<double>() == 45000), "and each material's strength");
        });

        yield return ("hand model: load patterns and combinations are defined, renamed and deleted the way SAP2000 does", () =>
        {
            var m = Grid();
            Ok(m, "add_slabs", """{"outlines":[[[0,0],[6,0],[6,5],[0,5]]],"stories":["L1"],"section":"Slab1"}""");
            Ok(m, "define_load_pattern", """{"name":"SDL","type":"Super Dead","self_weight":0}""");
            Ok(m, "set_loads", """{"areas":["F1@L1"],"pattern":"SDL","value":1.5}""");
            Ok(m, "define_combination", """{"name":"ULS","type":"Linear Add","cases":[{"case":"Dead","factor":1.4},{"case":"SDL","factor":1.4},{"case":"Live","factor":1.6}]}""");
            Ok(m, "define_combination", """{"name":"ENV","type":"Envelope","cases":[{"case":"ULS","factor":1}]}""");
            Ok(m, "define_load_pattern", """{"name":"Finishes","was":"SDL","type":"Super Dead","self_weight":0}""");
            Equal("Finishes", m.Model.AreaLoads[0].Pattern, "the floor load follows the pattern's new name");
            Check(m.Model.LoadCases.Exists(c => c.Name == "Finishes") && !m.Model.LoadCases.Exists(c => c.Name == "SDL"), "and its load case");
            var uls = m.Model.Combos.Find(c => c.Name == "ULS")!;
            Check(uls.Lines.Any(l => l.Contains("\"Finishes\"")), "and the combinations that use it");
            Check(m.Model.Combos.Find(c => c.Name == "ENV")!.Lines.Any(l => l[0] == "LOADCOMBO"), "a combination of combinations");
            var also = Ok(m, "delete_definition", """{"kind":"load_pattern","name":"Finishes"}""")["result"]!["also_changed"]!.ToJsonString();
            Check(also.Contains("ULS") && !m.Model.Combos.Find(c => c.Name == "ULS")!.Lines.Any(l => l.Contains("\"Finishes\"")), "a pattern a combination uses is taken out of it, and the answer says so (Ahmed 2026-12-24): " + also);
            Undo(m);
            Check(m.Model.Combos.Find(c => c.Name == "ULS")!.Lines.Any(l => l.Contains("\"Finishes\"")), "and one undo brings both back");
            Check(Error(m, "delete_definition", """{"kind":"combination","name":"ULS"}""").Contains("other combinations"), "a combination inside another is not deleted");
            Ok(m, "define_combination", """{"name":"ULS2","was":"ULS","type":"Linear Add","cases":[{"case":"Dead","factor":1.35},{"case":"Live","factor":1.5}]}""");
            Check(m.Model.Combos.Find(c => c.Name == "ENV")!.Lines.Any(l => l.Contains("\"ULS2\"")), "renaming a combination follows into the envelope");
            Ok(m, "delete_definition", """{"kind":"load_pattern","name":"Finishes"}""");
            Check(m.Model.AreaLoads.Count == 0 && !m.Model.LoadCases.Exists(c => c.Name == "Finishes"), "a deleted pattern takes its loads and case");
            Check(Error(m, "define_combination", """{"name":"X","cases":[{"case":"Nope","factor":1}]}""").Contains("Nope"), "a combination of an unknown case is refused");
            Check(Error(m, "define_combination", """{"name":"X","type":"Product","cases":[{"case":"Dead","factor":1}]}""").Contains("types"), "only the programs' combination types");
            var d = Ok(m, "model_definitions", "{}")["result"]!;
            var env = d["combinations"]!.AsArray().First(c => c!["name"]!.GetValue<string>() == "ENV")!;
            Equal("Envelope", env["type"]!.GetValue<string>(), "the combination's type comes back for its form");
            Equal("ULS2", env["cases"]![0]!["case"]!.GetValue<string>(), "and its cases");
            Check(d["pattern_types"]!.AsArray().Count > 10, "the pattern types for the form's list");
            // What is defined by hand reaches ETABS's text file.
            var text = CsiProMax.E2k.E2kWriter.Write(m.Model);
            Check(System.Text.RegularExpressions.Regex.IsMatch(text, "COMBO\\s+\"ENV\"\\s+LOADCOMBO\\s+\"ULS2\"") && System.Text.RegularExpressions.Regex.IsMatch(text, "COMBO\\s+\"ENV\"\\s+TYPE\\s+\"Envelope\""), "the combinations are in the .e2k");
        });

        yield return ("hand model: the Modeler's view has the Define, Draw, Assign and Edit menus and sends edits safely", () =>
        {
            var page = Pack.ViewerHtml();
            foreach (var part in new[] { "data-menu=\"Draw\"", "data-menu=\"Assign\"", "Define Load Combinations", "Load Combination Data", "Define Load Patterns", "Define Grid System Data", "Story Data",
                         "Frame Section Property Data", "Material Property Data", "Assign Joint Restraints", "Shell Load Assignment - Uniform", "New Model Quick Templates",
                         "Quick Draw Floors", "Properties of Object", "\"X-CPM-View\": \"1\"", "m:undo", "m:redo", "id=\"similar\"" })
                Check(page.Contains(part, StringComparison.Ordinal), "the page lacks " + part);
            // Every tool the page calls is one the Modeler runs.
            foreach (System.Text.RegularExpressions.Match call in System.Text.RegularExpressions.Regex.Matches(page, "(?:hmRun|submit\\(d,)\\s*\\(?\"([a-z_0-9]+)\""))
            {
                var tool = call.Groups[1].Value;
                Check(tool is "undo" or "redo" || HandModel.Tools.ContainsKey(tool), "the page calls a tool the Modeler doesn't have: " + tool);
            }
            Check(!HandModel.Tools.ContainsKey("run_etabs_code") && !HandModel.Tools.ContainsKey("run_etabs_query_code"), "no code runs from the page");
        });

        yield return ("hand model: the edit address answers only its own page (secret, header, same origin)", () =>
        {
            var endpoint = new CsiProMax.Bridge.McpEndpoint("t", "1", () => "", _ => [], (_, _, _, _) => throw new InvalidOperationException());
            using var server = new CsiProMax.Bridge.McpHttpServer(endpoint);
            var seen = 0;
            server.ViewPost = (path, body) => { seen++; return Task.FromResult<(byte[], string)?>((Encoding.UTF8.GetBytes("{\"ok\":true}"), "application/json")); };
            server.Start();
            using var http = new HttpClient();
            HttpStatusCode Post(string url, string? origin, bool header)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
                if (origin is not null) request.Headers.Add("Origin", origin);
                if (header) request.Headers.Add("X-CPM-View", "1");
                return http.Send(request).StatusCode;
            }
            var own = $"http://127.0.0.1:{server.Port}";
            Equal(HttpStatusCode.OK, Post(server.ViewUrl + "edit", own, true), "its own page");
            Equal(HttpStatusCode.Forbidden, Post(server.ViewUrl + "edit", "https://example.com", true), "another site");
            Equal(HttpStatusCode.NotFound, Post(server.ViewUrl + "edit", own, false), "without the header (a plain form)");
            Equal(HttpStatusCode.NotFound, Post($"{own}/view/wrong/edit", own, true), "without the secret");
            Equal(1, seen, "only the first reached the Modeler");
        });
    }
}
