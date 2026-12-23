using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// An assignment or a load an object has already, changed or taken off and saved into the .EDB (Ahmed 2026-12-23, the list of single
/// changes: the every-option test gave an object only its first one). Each case saves twice: the first value, then a change of it
/// into the file just written, which must read back as the Engine has it.
/// </summary>
static class EdbAssignChangeTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>ETABS 23.2's own small model; the save tests need it, the record test does not.</summary>
    static readonly string? Base = new[] { "/mnt/project-files/pc-captures/tonight/bases/00-base.EDB", "/tmp/models/etabs-small-00-base.EDB" }.FirstOrDefault(File.Exists);

    static void In(Action<string> work)
    {
        var dir = Directory.CreateTempSubdirectory("cpm-assign").FullName;
        try { work(dir); } finally { Directory.Delete(dir, true); }
    }

    static List<Value> Objects(string file, int list) => ProgramModel.Open(ProgramFile.Read(file)).Section(4).Items![list].Items!;

    /// <summary>Saves each change into the file of the one before it and gives the files.</summary>
    static List<string> Saves(string dir, params Action<StructuralModel>[] changes)
    {
        var files = new List<string> { Path.Combine(dir, "0.EDB") };
        File.Copy(Base!, files[0]);
        foreach (var change in changes)
        {
            var m = EdbSave.Open(files[^1]);
            change(m);
            var next = Path.Combine(dir, files.Count + ".EDB");
            var r = EdbSave.Save(files[^1], m, next);
            Check(r.Written, $"change {files.Count}: " + string.Join(" | ", r.Refused));
            Check(EdbSave.Differences(EdbSave.Open(next), m).Where(d => !d.Contains("File saved as")).ToList() is { Count: 0 }, $"change {files.Count} reads back otherwise");
            files.Add(next);
        }
        return files;
    }

    static void Words(List<List<string>> extra, params string[] words)
    {
        for (var i = 0; i < words.Length; i += 2)
        {
            foreach (var l in extra) if (l.IndexOf(words[i]) is >= 0 and var at) l.RemoveRange(at, 2);
            if (words[i + 1].Length > 0) extra.Add([words[i], words[i + 1]]);
        }
        extra.RemoveAll(l => l.Count == 0);
    }

    static void Row(Assign a, string table, params string[] kv) =>
        AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [table] = [Enumerable.Range(0, kv.Length / 2).ToDictionary(i => kv[2 * i], i => kv[2 * i + 1])] });

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb save: a load along global Z is gravity with its sign turned, as ETABS saved AS1a's (2026-12-23)", () =>
        {
            if (Base is null) return;
            In(dir =>
            {
                var m = EdbSave.Open(Base);
                var (f, a) = (m.LineAssigns[0], m.AreaAssigns[0]);
                m.LineLoads.Clear(); m.AreaLoads.Clear();
                m.LineLoads.Add(new LineLoad { Object = f.Label, Story = f.Story, Tokens = ["TYPE", "\"TRAPF\"", "DIR", "\"Z\"", "LC", "\"Dead\"", "FSTART", "6.5", "FEND", "2", "RDSTART", "0", "RDEND", "1"] });
                m.AreaLoads.Add(new AreaLoad { Object = a.Label, Story = a.Story, Tokens = ["TYPE", "\"UNIFF\"", "DIR", "\"Z\"", "LC", "\"Dead\"", "FVAL", "0.006"] });
                var next = Path.Combine(dir, "z.EDB");
                var r = EdbSave.Save(Base, m, next);
                Check(r.Written, string.Join(" | ", r.Refused));
                var back = EdbSave.Open(next);
                var said = string.Join(" ", back.LineLoads.Single().Tokens) + " / " + string.Join(" ", back.AreaLoads.Single().Tokens);
                Check(said.Contains("\"GRAV\"") && said.Contains("FSTART -6.5 FEND -2") && said.Contains("FVAL -0.006"), said);
            });
        });
        yield return ("edb edits: modifiers, a restraint, a line load in global X and ground displacements of an object that has some", () =>
        {
            var m = ProgramModel.Open(ProgramFile.Read(EdbEditsTests.Model()));
            List<Value> List(int list) => m.Section(4).Items![list].Items!;
            var e = new EdbEdits(m);
            e.SetFrameModifiers("1", [1, 1, 1, 1, 1, 0.35, 1, 1]);
            e.SetFrameModifiers("1", [1, 1, 1, 0.01, 1, 0.5, 1, 1]);
            e.SetAreaModifiers("1", [1, 1, 1, 0.25, 0.25, 1, 1, 1, 1, 1]);
            e.SetAreaModifiers("1", [1, 1, 1, 0.7, 0.7, 1, 1, 1, 1, 1]);
            Check(string.Join(" ", List(1)[0].Items!.Single(v => v.Class == "FrameModifier").Items![10].Items!.Select(v => v.Double)) == "1 1 1 0.01 1 0.5 1 1", "the frame's one record holds the new values");
            Check(string.Join(" ", List(2)[0].Items!.Single(v => v.Class == "ShellModifier").Field("Values")!.Items!.Select(v => v.Double)) == "1 1 1 0.7 0.7 1 1 1 1 1", "the area's one record holds the new values");
            Check(e.Unproven.Count == 0, "modifiers are proven places");
            e.AddFrameDistributedLoad("1", "Dead", false, 4, 0, 1, 2, 2, true);
            Check(e.Unproven.Count == 0 && List(1)[0].Items!.SelectMany(v => v.Items ?? []).Any(l => l.Class == "FrameDistributedLoad" && l.Items![6].Number == 4), "global X is 4 (AS1a)");
            e.AddJointGroundDisplacement("5", "Dead", 0, 0, -10, 0, 0, 0);
            e.AddJointGroundDisplacement("5", "Live", 5, 0, 0, 0, 0, 0);
            e.RemoveJointGroundDisplacement("5", "Dead", [0, 0, -10, 0, 0, 0]);
            Check(List(0)[4].Items![37].Items is [{ } left] && left.Items![2].Number == 2, "the one in Live is left");
            e.RemoveJointGroundDisplacement("5", "Live", [5, 0, 0, 0, 0, 0]);
            Check(List(0)[4].Items![37].Items is null, "none is no list");
        });
        if (Base is null) yield break;

        yield return ("edb save: the stiffness modifiers a frame and an area have are changed in their own record, once", () => In(dir =>
        {
            var files = Saves(dir,
                m => { Words(m.LineAssigns[0].Extra, "I3MOD", "0.35"); Words(m.AreaAssigns[0].Extra, "M11MOD", "0.25"); },
                m => { Words(m.LineAssigns[0].Extra, "I3MOD", "0.5", "JMOD", "0.01"); Words(m.AreaAssigns[0].Extra, "M11MOD", "0.7", "M22MOD", "0.7"); },
                m => { Words(m.LineAssigns[0].Extra, "I3MOD", "", "JMOD", ""); Words(m.AreaAssigns[0].Extra, "M11MOD", "", "M22MOD", ""); });
            var frames = Objects(files[2], 1).Where(f => f.Items!.Any(v => v.Class == "FrameModifier")).ToList();
            var areas = Objects(files[2], 2).Where(f => f.Items!.Any(v => v.Class == "ShellModifier")).ToList();
            Check(frames.Count == 1 && frames[0].Items!.Count(v => v.Class == "FrameModifier") == 1, "one frame with one modifier record");
            Check(string.Join(" ", frames[0].Field("Modifier")!.Items![10].Items!.Select(v => v.Double)) == "1 1 1 0.01 1 0.5 1 1", "the frame's new values");
            Check(areas.Count == 1 && areas[0].Items!.Count(v => v.Class == "ShellModifier") == 1, "one area with one modifier record");
            Check(string.Join(" ", areas[0].Field("Modifiers")!.Field("Values")!.Items!.Select(v => v.Double)) == "1 1 1 0.7 0.7 1 1 1 1 1", "the area's new values");
        }));

        yield return ("edb save: a frame's angle, stations, mesh, joint offsets and mass changed, then taken off", () => In(dir =>
        {
            var files = Saves(dir,
                m => { var a = m.LineAssigns[0]; Words(a.Extra, "ANG", "10", "MINNUMSTA", "7"); Row(a, "Frame Assignments - Frame Auto Mesh Options", "AutoMesh", "Yes", "AtIntJoints", "Yes", "AtIntersect", "No", "MinNumber", "Yes", "NumSegments", "3"); Row(a, "Frame Assignments - Additional Mass", "AddedMass", "0.05"); Row(a, "Frame Assignments - Insertion Point", "OffsetCSys", "Global", "ZI", "50", "ZJ", "50"); },
                m => { var a = m.LineAssigns[0]; Words(a.Extra, "ANG", "30", "MINNUMSTA", "", "MAXSTASPC", "500"); Row(a, "Frame Assignments - Frame Auto Mesh Options", "AutoMesh", "Yes", "AtIntJoints", "Yes", "AtIntersect", "Yes", "MaxLength", "Yes", "SegLength", "1500"); },
                m => { var a = m.LineAssigns[0]; Words(a.Extra, "ANG", "0"); Row(a, "Frame Assignments - Frame Auto Mesh Options", "AutoMesh", "No"); Row(a, "Frame Assignments - Additional Mass", "AddedMass", "0"); Row(a, "Frame Assignments - Insertion Point", "ZI", "0", "ZJ", "0"); });
            string Mesh(string file) => string.Join(" ", Objects(file, 1)[0].Items!.First(v => v.Class == "S_FrameAutoMesh").Items!.Take(7).Select(v => v.Kind == RecordLayouts.Kind.Double ? v.Double : v.Number));
            Check(Mesh(files[1]).StartsWith("1 1 0 1 0 3"), "at joints, into at least 3: " + Mesh(files[1]));
            Check(Mesh(files[2]).StartsWith("1 1 1 0 1 ") && Mesh(files[2]).EndsWith(" 1500"), "no longer than 1500: " + Mesh(files[2]));
            Check(Mesh(files[3]).StartsWith("0 "), "no mesh: " + Mesh(files[3]));
            var last = Objects(files[3], 1)[0];
            Check(last.Items!.All(v => v.Class is not ("FrameMass" or "FrameOffset")), "the mass and the offsets are gone");
        }));

        yield return ("edb save: a restraint changed to another set of directions, and a joint's mass", () => In(dir =>
        {
            PointAssign Joint(StructuralModel m) => m.PointAssigns.First(a => a.Restraint is { Length: > 0 });
            var name = "";
            var files = Saves(dir,
                m => { var a = Joint(m); name = a.Point; a.Restraint = "UX UY"; Row(a, "Joint Assignments - Additional Mass", "MassXY", "1.5"); },
                m => { var a = Joint(m); a.Restraint = "UX UY UZ RZ"; Row(a, "Joint Assignments - Additional Mass", "MassXY", "2.5", "MassZ", "1"); });
            long Code(string file) => Objects(file, 0).SelectMany(j => j.Items!.Where(v => v.Class == "JointRestraint")).First(r => r.Items![2].Items![5].Number == (file == files[2] ? 1 : 0) && r.Items[2].Items![3].Number == 0).Items![3].Number;
            Check(Code(files[1]) == 31 && Code(files[2]) == 33, $"codes {Code(files[1])} and {Code(files[2])}");
        }));

        yield return ("edb save: a second load of its own kind on a frame, an area and a joint, one in global X, and each changed or taken off", () => In(dir =>
        {
            static ObjectLoad L(ObjectLoad l, string obj, string story, params string[] t) { l.Object = obj; l.Story = story; l.Tokens = [.. t]; return l; }
            void Loads(StructuralModel m, string v, bool both)
            {
                var (f, a, j) = (m.LineAssigns[0], m.AreaAssigns[0], m.PointAssigns[0]);
                m.LineLoads.Clear(); m.AreaLoads.Clear(); m.PointLoads.Clear();
                LineLoad F(params string[] t) => (LineLoad)L(new LineLoad(), f.Label, f.Story, t);
                AreaLoad A(params string[] t) => (AreaLoad)L(new AreaLoad(), a.Label, a.Story, t);
                m.LineLoads.Add(F("TYPE", "\"UNIFF\"", "DIR", "\"X\"", "LC", "\"Dead\"", "FVAL", v));
                m.LineLoads.Add(F("TYPE", "\"POINTF\"", "DIR", "\"GRAV\"", "LC", "\"Dead\"", "FVAL", v, "RDIST", "0.5"));
                m.AreaLoads.Add(A("TYPE", "\"UNIFF\"", "DIR", "\"3\"", "LC", "\"Dead\"", "FVAL", v));
                m.PointLoads.Add((PointLoad)L(new PointLoad(), j.Point, j.Story, "TYPE", "\"GROUNDDISP\"", "LC", "\"Dead\"", "UZ", "-" + v));
                if (!both) return;
                m.LineLoads.Add(F("TYPE", "\"POINTF\"", "DIR", "\"GRAV\"", "LC", "\"Live\"", "FVAL", "7", "RDIST", "0.25"));
                m.AreaLoads.Add(A("TYPE", "\"UNIFF\"", "DIR", "\"GRAV\"", "LC", "\"Live\"", "FVAL", "7"));
                m.PointLoads.Add((PointLoad)L(new PointLoad(), j.Point, j.Story, "TYPE", "\"GROUNDDISP\"", "LC", "\"Live\"", "UX", "7"));
            }
            var files = Saves(dir, m => Loads(m, "2", false), m => Loads(m, "3", true), m => { m.LineLoads.Clear(); m.AreaLoads.Clear(); m.PointLoads.Clear(); });
            Check(Objects(files[2], 1)[0].Field("PointLoads")!.Items!.Count == 2, "two point loads");
            Check(Objects(files[1], 1)[0].Field("DistributedLoads")!.Items![0].Field("Dir")!.Number == 4, "global X is 4");
        }));

        // The first save of an object with values a new one does not usually have (the starts of the single changes, 2026-12-23).
        yield return ("edb save: a frame and an area drawn and given a mesh, a mass, modifiers and a ground displacement in the same save", () => In(dir =>
        {
            var files = Saves(dir, m =>
            {
                var (line, area) = (m.Lines.First(l => l.Kind == LineKind.Beam && m.LineAssigns.Any(a => a.Label == l.Label)), m.Areas.First(a => a.Kind == AreaKind.Floor));
                var (la, aa) = (m.LineAssigns.First(a => a.Label == line.Label), m.AreaAssigns.First(a => a.Label == area.Label));
                string P(string from) { var p = m.Point(from)!; var n = from + "00"; if (m.Point(n) is null) m.Points.Add(new PlanPoint { Name = n, X = p.X + 50000, Y = p.Y + 50000 }); return n; }
                m.Lines.Add(new LineObject { Label = "B900", Kind = LineKind.Beam, PointI = P(line.PointI), PointJ = P(line.PointJ) });
                var beam = new LineAssign { Label = "B900", Story = la.Story, Section = la.Section };
                Words(beam.Extra, "AUTOMESH", "\"YES\"", "MESHATINTERSECTIONS", "\"YES\"", "MESHMINSEGMENTS", "\"YES\"", "MINMESHSEGMENTS", "3", "MINNUMSTA", "7", "I3MOD", "0.35");
                Row(beam, "Frame Assignments - Additional Mass", "AddedMass", "0.05");
                m.LineAssigns.Add(beam);
                m.Areas.Add(new AreaObject { Label = "F900", Kind = AreaKind.Floor, PointNames = [.. area.PointNames.Select(P)], StoriesBelow = [.. area.StoriesBelow] });
                var slab = new AreaAssign { Label = "F900", Story = aa.Story, Section = aa.Section, Extra = [.. aa.Extra.Select(x => x.ToList())] };
                Words(slab.Extra, "M11MOD", "0.25", "M22MOD", "0.25");
                m.AreaAssigns.Add(slab);
                m.PointLoads.Add(new PointLoad { Object = P(line.PointI), Story = la.Story, Tokens = ["TYPE", "\"GROUNDDISP\"", "LC", "\"Dead\"", "UZ", "-2"] });
            });
            Check(Objects(files[1], 1).Count == Objects(files[0], 1).Count + 1 && Objects(files[1], 2).Count == Objects(files[0], 2).Count + 1, "one frame and one area more");
            Check(!File.Exists(files[1] + ".drawn"), "the first half's file is gone");
        }));
    }
}
