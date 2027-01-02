using System.Buffers.Binary;
using System.Text;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Record-level edits of an ETABS 23.2 model file without the program (Ahmed 2026-12-04). The model here is built by
/// the test from the shipped layouts: every record is the layout's own fields, blank, with the values that matter set.
/// The operations were proven on ETABS 23.2's own edit series on Ahmed's PC (one edit per save, compared record by
/// record); that series is not put in the public repo, only the rules it showed: list positions from 1, each joint's
/// sorted list of connected objects, new bays and plan points after the last, the corner areas of a slab.
/// </summary>
static partial class EdbEditsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static readonly RecordLayouts Layouts = RecordLayouts.Shipped("ETABS");
    const int Version = 2305;

    // ---- a model built from the layouts

    static List<Value> Fields(IReadOnlyList<Field> fields)
    {
        var list = new List<Value>();
        foreach (var f in fields)
        {
            if (f.Kind == Kind.Named) list.AddRange(Fields(Layouts.Of(f.Name!, 0, Version)!));
            else if (f.Kind == Kind.When) continue; // there only once the model is designed
            else if (f.Kind is Kind.Since or Kind.Before) { if ((Version >= f.Size) == (f.Kind == Kind.Since)) list.Add(new Value { Kind = Kind.Group, Name = f.Name, Items = Fields(f.Items!) }); }
            else list.Add(Blank(f));
        }
        return list;
    }

    static Value Blank(Field f) => f.Kind switch
    {
        Kind.Double => new Value { Kind = f.Kind, Name = f.Name, Bytes = new byte[8] },
        Kind.Single => new Value { Kind = f.Kind, Name = f.Name, Bytes = new byte[4] },
        Kind.Text => new Value { Kind = f.Kind, Name = f.Name, Bytes = [] },
        Kind.Raw => new Value { Kind = f.Kind, Name = f.Name, Bytes = new byte[f.Size] },
        Kind.RawWithLists => new Value { Kind = Kind.Raw, Name = f.Name, Bytes = new byte[f.Size] },
        Kind.Absent => RecordReader.NotThere(f.Items![0]),
        Kind.ListNoFlag => new Value { Kind = f.Kind, Name = f.Name, Items = [] },
        Kind.Group => new Value { Kind = f.Kind, Name = f.Name, Items = Fields(f.Items!) },
        Kind.GuidRecord => new Value { Kind = f.Kind, Name = f.Name, Class = RecordReader.NothingObject },
        Kind.RecordNoFlag or Kind.RawToRecord => throw new Exception("not in the records these tests build"),
        _ => new Value { Kind = f.Kind, Name = f.Name },
    };

    static Value Rec(string cls, int format) => new() { Kind = Kind.Record, Class = cls, Format = format, Items = Fields(Layouts.Of(cls, format, Version)!) };

    static Value Txt(Value v, string s) { v.Bytes = Encoding.UTF8.GetBytes(s); return v; }
    static Value Dbl(Value v, double d) { v.Bytes = new byte[8]; BinaryPrimitives.WriteDoubleLittleEndian(v.Bytes, d); return v; }
    static List<Value> Ints(Kind kind, params long[] n) => n.Select(x => new Value { Kind = kind, Number = x }).ToList();
    static List<Value> Doubles(params double[] d) => d.Select(x => Dbl(new Value { Kind = Kind.Double }, x)).ToList();
    static string G() => Guid.NewGuid().ToString("D");

    static Value Curve(double x1, double y1, double z1, double x2, double y2, double z2)
    {
        var c = Rec("CurveData", 1);
        c.Items![4].Items = Doubles(x1, x2); c.Items[5].Items = Doubles(y1, y2); c.Items[6].Items = Doubles(z1, z2);
        return c;
    }

    static readonly (double X, double Y)[] Plan = [(0, 0), (6000, 0), (12000, 0), (0, 6000), (6000, 6000), (12000, 6000)];
    static readonly (int I, int J)[] Beams = [(1, 2), (2, 3), (4, 5), (5, 6), (1, 4), (2, 5), (3, 6)];

    /// <summary>Two panels of 6 m on Story1 (z = 3 m): six plan points, joints 1-6 on them, seven beams, slab 1 over the
    /// left panel; joint 7 a fixed base joint at plan point 1. Frame sections COL400 and two beams, slab SLAB200, load
    /// patterns Dead and Live with their cases and Modal.</summary>
    internal static byte[] Model(bool withLineLoad = false)
    {
        var sections = Enumerable.Range(1, 11).Select(n => new Value { Kind = Kind.Group, Items = Fields(Layouts.OfSection(n, Version)!) }).ToList();

        // Stories, top first.
        var tower = Rec("Tower", 3);
        tower.Items![9].Number = 3; tower.Items[10].Items = new[] { ("Story2", 6000.0), ("Story1", 3000.0), ("Base", 0.0) }.Select(s =>
        {
            var story = Rec("Story", 3);
            Txt(story.Items![0], G()); Txt(story.Items[1], s.Item1); Dbl(story.Field("Elevation")!, s.Item2); Dbl(story.Field("Height")!, s.Item2 == 0 ? 0 : 3000);
            story.Items[8].Items = Ints(Kind.Int32, 0); story.Items[9].Items = Ints(Kind.Int32, 0);
            for (var k = 10; k <= 20; k++) story.Items[k].Items = Doubles(0);
            var sd = Rec("StoryDiaphragm", 1); sd.Items![1].Number = 1; sd.Items[2].Items = Ints(Kind.Int32, 0);
            story.Items[21].Items = [sd];
            return story;
        }).ToList();
        sections[0].Items![33].Items = [tower];
        var d1 = Rec("Diaphragm", 1); Txt(d1.Items![0], G()); Txt(d1.Items[1], "D1"); d1.Items[3].Number = 1;
        sections[0].Items![32].Items = [d1];
        var mass = Rec("S_MassSource", 4);
        Txt(mass.Items![0], "MsSrc1"); mass.Items[1].Number = 1; mass.Items[2].Number = 1; Txt(mass.Items[^1], G());
        sections[0].Items![5].Items = [mass]; // the mass sources after their count (E1-E5 of 2026-12-14 held two)

        // Frame sections, slab properties.
        var frameSections = sections[1].Field("FrameSections")!;
        frameSections.Items = [Column(), BeamSection("BM300x500"), BeamSection("BM300x600")];
        var concrete = Rec("MaterialProperty", 3);
        Txt(concrete.Field("Name")!, "4000Psi"); Txt(concrete.Field("Guid")!, G());
        var temperature = Rec("MaterialTemperature", 4);
        temperature.Field("E")!.Items = Doubles(24855.578060051776, 24855.578060051776, 24855.578060051776);
        temperature.Field("G")!.Items = Doubles(10356.490858354908, 10356.490858354908, 10356.490858354908);
        concrete.Field("Temperatures")!.Items = [temperature];
        var damping = Rec("MaterialDamping", 1);
        var dampingAt = concrete.Items!.IndexOf(concrete.Field("Damping")!);
        concrete.Items[dampingAt] = new Value { Kind = Kind.Record, Name = "Damping", Class = damping.Class, Format = damping.Format, Items = damping.Items };
        sections[1].Field("Materials")!.Items = [concrete];
        var pier = Rec("WallPier", 3);
        Txt(pier.Items![0], G()); Txt(pier.Items[1], "P1");
        sections[7].Items![9].Items = [pier];
        // Options series 3 changed one by one.
        void Put(int section, int index, Value record)
        {
            var at = sections[section - 1].Items!;
            at[index] = new Value { Kind = Kind.Record, Name = at[index].Name, Class = record.Class, Format = record.Format, Items = record.Items };
        }
        var info = Rec("ProjectInformation", 6); Txt(info.Items![0], G()); Txt(info.Field("Title1")!, "~NothingString~"); Put(1, 2, info);
        Put(1, 7, Rec("DimensionData", 2));
        var contours = Rec("ContourColors", 3); contours.Items![4].Items = Ints(Kind.Int32, 13107400); Put(1, 11, contours);
        Put(1, 29, Rec("MiscOptions", 6));
        var colours = Rec("Colors", 6); colours.Items![1].Bytes = Enumerable.Repeat((byte)0xFF, 493).ToArray(); Put(1, 8, colours);
        var steel = Rec("SteelPreferences", 15); Txt(steel.Items![0], G()); Txt(steel.Field("Code")!, "AISC 360-16"); Put(8, 0, steel);
        var wall = Rec("ShellProperty", 10);
        Txt(wall.Items![0], "Wall1"); Txt(wall.Items[1], G()); Dbl(wall.Field("MembraneThickness")!, 250); Dbl(wall.Field("BendingThickness")!, 250); Dbl(wall.Items[41], 250);
        var all = Rec("Group", 7);
        Txt(all.Field("Name")!, "ALL"); all.Field("IsAll")!.Number = 1; Txt(all.Field("Guid")!, G());
        sections[6].Items![0].Items = [all];
        var slab = Rec("ShellProperty", 10);
        Txt(slab.Items![0], "SLAB200"); Txt(slab.Items[1], G());
        sections[1].Field("Shells")!.Items = [slab, wall];

        // Plan points and bays.
        var s3 = sections[2].Items!;
        s3[0].Items = Plan.Select((p, k) =>
        {
            var point = Rec("PointName", 1);
            Txt(point.Items![0], G()); Txt(point.Items[1], (k + 1).ToString()); Dbl(point.Field("X")!, p.X); Dbl(point.Field("Y")!, p.Y);
            return point;
        }).ToList();
        s3[2].Items = Beams.Select((b, k) =>
        {
            var bay = Rec("LineBay", 1);
            Txt(bay.Items![0], G()); Txt(bay.Items[1], "B" + (k + 1)); bay.Items[4].Number = b.I; bay.Items[5].Number = b.J;
            bay.Items[9] = Curve(0, 0, 0, 0, 0, 0);
            return bay;
        }).ToList();
        var floor = Rec("AreaBay", 1);
        Txt(floor.Items![0], G()); Txt(floor.Items[1], "F1"); floor.Items[4].Number = 4;
        floor.Items[5].Items = Ints(Kind.Int32, 1, 2, 5, 4); floor.Items[6].Items = Ints(Kind.Int32, 0, 0, 0, 0);
        s3[7].Items = [floor];

        // Joints, frames, the slab.
        var connections = Enumerable.Range(1, 6).Select(_ => new List<(int Type, int Number)>()).ToList();
        for (var k = 0; k < Beams.Length; k++) { connections[Beams[k].I - 1].Add((2, k + 1)); connections[Beams[k].J - 1].Add((2, k + 1)); }
        foreach (var j in new[] { 1, 2, 5, 4 }) connections[j - 1].Add((3, 1));
        var joints = Plan.Select((p, k) => Joint((k + 1).ToString(), k + 1, 2, p.X, p.Y, 3000, connections[k], false)).ToList();
        joints.Add(Joint("7", 1, 3, 0, 0, 0, [], true));
        var s4 = sections[3].Items!;
        s4[0].Items = joints;
        s4[1].Items = Beams.Select((b, k) => Frame((k + 1).ToString(), k + 1, b.I, b.J, 2, withLineLoad && k == 0)).ToList();
        s4[2].Items = [Shell("1", 1, [1, 2, 5, 4])];

        // Load patterns and cases.
        var s6 = sections[5].Items!;
        s6[0].Items = [Pattern("Dead", 1, 1), Pattern("Live", 3, 0)];
        s6[3].Items = [Case("Dead", 1, 1, 0), Case("Live", 1, 2, 1), Case("Modal", 6, 0, 2)];

        // The file: the three header texts, then the sections.
        var data = new MemoryStream();
        foreach (var s in new[] { "ETABS", "23.05", "23.2.0" }) { data.WriteByte(16); data.Write(Encoding.ASCII.GetBytes(s.PadRight(16))); }
        var starts = new List<long>();
        foreach (var section in sections) { starts.Add(data.Position); RecordReader.Write(section, data); }
        return new ProgramFile { Program = "ETABS", Version = "23.05", Version2 = "23.2.0", Sections = starts.ToArray(), Data = data.ToArray() }.Write();
    }

    static Value Joint(string name, int point, int story, double x, double y, double z, List<(int Type, int Number)> connected, bool fixedBase)
    {
        var j = Rec("Joint", 8);
        var f = j.Items!;
        Txt(f[0], name); f[1].Number = point; f[2].Number = story; f[5].Number = fixedBase ? 12 : 7;
        foreach (var (i, v) in new[] { (7, x), (8, y), (9, z), (10, x), (11, y), (12, z) }) Dbl(f[i], v);
        f[14].Number = connected.Count;
        f[20].Items = Ints(Kind.Byte, connected.Count > 0 ? 1 : 0, 1, 0, 0, 0, 0, 0, 0, 0, 0);
        Txt(f[33], G());
        if (fixedBase)
        {
            var restraint = Rec("JointRestraint", 1);
            restraint.Items![0].Number = 1; restraint.Items[2].Items = Ints(Kind.Byte, 1, 1, 1, 1, 1, 1); restraint.Items[3].Number = 32;
            f[35] = restraint;
        }
        var punch = Rec("PunchResults", 2);
        var last = Rec("PunchResult", 3);
        var sorted = connected.OrderBy(c => c.Type).ThenBy(c => c.Number).ToList();
        if (sorted.Count > 0) { last.Items![276].Items = Ints(Kind.Int32, sorted.Select(c => (long)c.Type).ToArray()); last.Items[277].Items = Ints(Kind.Int32, sorted.Select(c => (long)c.Number).ToArray()); }
        punch.Items![44] = last;
        f[51] = punch;
        return j;
    }

    static Value Frame(string name, int bay, int i, int j, int section, bool lineLoad)
    {
        var fr = Rec("Frame", 17);
        var f = fr.Items!;
        var (pi, pj) = (Plan[i - 1], Plan[j - 1]);
        Txt(f[0], G()); Txt(f[1], name); f[2].Number = bay; f[3].Number = 2;
        f[5].Items = Ints(Kind.Int32, i, j);
        f[6] = Curve(pi.X, pi.Y, 3000, pj.X, pj.Y, 3000);
        f[7].Number = 5;
        f[64].Items = Doubles(0, 0, 0, 0, 0, 0);
        f[19] = new Value { Kind = Kind.Table, Rows = 3, Columns = 3, Items = Doubles(0, 0, 0, 0, 0, 0, 0, 0, 0) };
        Dbl(f[20], 6000); f[21].Number = section; f[26].Number = 14; f[27].Number = 1; Dbl(f[28], 500); f[29].Number = 3;
        var hinge = Rec("FrameHingeAssign", 2);
        Txt(hinge.Items![0], G());
        f[144] = hinge;
        if (lineLoad)
        {
            var load = Rec("FrameDistributedLoad", 1);
            load.Items![0].Number = 1; load.Items[1].Number = 1; load.Items[3].Number = 2; load.Items[5].Number = 1; load.Items[6].Number = 6;
            Dbl(load.Items[9], 1); Dbl(load.Items[10], 2); Dbl(load.Items[11], 2); Txt(load.Items[13], G());
            f[146].Items = [load];
        }
        return fr;
    }

    static Value Shell(string name, int bay, int[] joints)
    {
        var sh = Rec("Shell", 30);
        var f = sh.Items!;
        Txt(f[0], G()); Txt(f[1], name); f[2].Number = bay; f[3].Number = 2; f[5].Number = 4;
        f[6].Items = Ints(Kind.Int32, joints.Select(j => (long)j).ToArray());
        f[7].Items = Enumerable.Range(0, 4).Select(e => { var (a, b) = (Plan[joints[e] - 1], Plan[joints[(e + 1) % 4] - 1]); return Curve(a.X, a.Y, 3000, b.X, b.Y, 3000); }).ToList();
        f[11].Number = 3;
        f[21].Items = Doubles(1, 1, 1, 1);
        f[27].Number = 1; f[29].Number = 1;
        return sh;
    }

    static Value Column()
    {
        var s = Rec("FrameSection", 19);
        var f = s.Items!;
        Txt(f[0], "COL400"); Txt(f[3], G()); f[6].Number = 2; f[8].Number = 8;
        Dbl(f[12], 400); Dbl(f[13], 400); Dbl(f[17], 400);
        Dbl(f[33], 160000); Dbl(f[34], 160000); Dbl(f[35], 3606665919.3452363); Dbl(f[36], 2133333333.333334); Dbl(f[37], 2133333333.333334);
        Dbl(f[47], 115.47005383792518);
        var polygon = Rec("SectionPolygon", 1);
        polygon.Field("Points")!.Items = new[] { (0.0, 0.0), (0.0, 400.0), (400.0, 400.0), (400.0, 0.0) }.Select(p =>
        {
            var point = Rec("SectionPolygonPoint", 1);
            Dbl(point.Field("X")!, p.Item1); Dbl(point.Field("Y")!, p.Item2);
            return point;
        }).ToList();
        polygon.Field("Curves")!.Items = [Curve(0, 0, 0, 0, 400, 0)];
        s.Field("Polygons")!.Items = [polygon];
        s.Field("Rebars")!.Items = new[] { (60.0, 340.0), (200.0, 340.0), (340.0, 340.0), (340.0, 200.0), (340.0, 60.0), (200.0, 60.0), (60.0, 60.0), (60.0, 200.0) }.Select(p =>
        {
            var bar = Rec("SectionRebar", 2);
            Dbl(bar.Field("X")!, p.Item1); Dbl(bar.Field("Y")!, p.Item2); Dbl(bar.Field("Area")!, 314.2);
            return bar;
        }).ToList();
        var time = Rec("S_SectTimeDependentParam", 1);
        Dbl(time.Items![1], 200);
        f[s.Items!.IndexOf(s.Field("TimeDependent")!)] = new Value { Kind = Kind.Record, Name = "TimeDependent", Class = time.Class, Format = time.Format, Items = time.Items };
        return s;
    }

    static Value BeamSection(string name)
    {
        var s = Rec("FrameSection", 19);
        Txt(s.Items![0], name); Txt(s.Items[3], G()); s.Items[6].Number = 2; s.Items[8].Number = 8;
        return s;
    }

    static Value Pattern(string name, int type, double selfWeight)
    {
        var p = Rec("LoadPattern", 4);
        Txt(p.Items![0], name); Txt(p.Items[1], G()); p.Field("Type")!.Number = type; Dbl(p.Field("SelfWeight")!, selfWeight); p.Items[20].Number = 1;
        return p;
    }

    static Value Case(string name, int type, int pattern, int index)
    {
        var c = Rec("LoadCase", 13);
        var f = c.Items!;
        Txt(f[0], name); Txt(f[1], G()); Txt(f[2], "mass"); Txt(f[4], name); f[5].Number = type; f[8].Number = -1; f[61].Number = 4;
        if (pattern > 0)
        {
            var load = Rec("LoadAssignment", 2);
            load.Field("LoadType")!.Number = 1; load.Field("LoadName")!.Number = pattern;
            f[17].Number = 1; f[18].Items = [load];
        }
        c.Field("CaseIndex")!.Number = index;
        return c;
    }

    // ---- reading the result back

    static ProgramModel Open(byte[] bytes) => ProgramModel.Open(ProgramFile.Read(bytes));
    static List<Value> List(ProgramModel m, int section, int index) => m.Section(section).Items![index].Items!;
    static Value ByName(List<Value> list, int field, string name) => list.First(v => v.Items![field].Text == name);
    static string Numbers(Value list) => string.Join(" ", list.Items?.Select(v => v.Kind is Kind.Double ? v.Double.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : v.Number.ToString()) ?? []);
    static (string Types, string Numbers) Connected(Value joint) => (Numbers(joint.Items![51].Items![44].Items![276]), Numbers(joint.Items[51].Items![44].Items![277]));

    static void Refused(Action edit, string why, string what)
    {
        try { edit(); }
        catch (InvalidDataException ex) { Check(ex.Message.Contains(why, StringComparison.Ordinal), what + ": " + ex.Message); return; }
        throw new Exception(what + ": not refused");
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("EDB edits: the test model opens whole and a copied value is a copy, not the same record", () =>
        {
            var m = Open(Model());
            var frame = List(m, 4, 1)[0];
            var copy = frame.Clone();
            copy.Items![5].Items![0].Number = 99;
            Check(frame.Items![5].Items![0].Number == 1, "the original keeps its joint");
            Check(m.Write().AsSpan().SequenceEqual(Open(m.Write()).Write()), "written back the same");
        });

        yield return ("EDB edits: a joint added at the base gets a new plan point, the next name and the pinned restraint the program gives it", () =>
        {
            var m = Open(Model());
            Check(new EdbEdits(m).AddJoint(15000, 0, 0) == "8", "named one past the highest");
            var back = Open(m.Write());
            var point = List(back, 3, 0)[^1];
            Check(List(back, 3, 0).Count == 7 && point.Field("Name")!.Text == "7" && point.Field("X")!.Double == 15000, "plan point 7 at 15 m");
            var joint = List(back, 4, 0)[^1];
            var f = joint.Items!;
            Check(f[0].Text == "8" && f[1].Number == 7 && f[2].Number == 3 && f[7].Double == 15000 && f[10].Double == 15000, "joint 8 on plan point 7 at the base");
            Check(f[14].Number == 0 && f[15].Number == 1 && f[5].Number == 12, "nothing connected, a user joint, the base joint's flags");
            Check(Numbers(f[35].Items![2]) == "1 1 1 0 0 0" && f[35].Items![3].Number == 33, "pinned: UX UY UZ, and 33");
            Check(Connected(joint) == ("", ""), "no connected objects");
            Check(f[33].Text != List(back, 4, 0)[6].Items![33].Text, "a new GUID, not the copied joint's");
            Refused(() => new EdbEdits(back).AddJoint(20000, 0, 1500), "not a story level", "a joint between levels");
            Refused(() => new EdbEdits(back).AddJoint(0, 0, 0), "on the same story", "a second joint on a plan point on the same story");
            Refused(() => new EdbEdits(back).AddJoint(20000, 0, 0, "8"), "a second joint named 8", "a name used already");
        });

        yield return ("EDB edits: a beam added between two joints gets a new bay, its length, axes with the program's -0, stations and both joints' connections", () =>
        {
            var m = Open(Model());
            Check(new EdbEdits(m).AddFrame("1", "5", "BM300x500") == "8", "frame 8");
            var back = Open(m.Write());
            var bay = List(back, 3, 2)[^1];
            Check(List(back, 3, 2).Count == 8 && bay.Items![1].Text == "B8" && bay.Items[4].Number == 1 && bay.Items[5].Number == 5, "bay B8 from plan point 1 to 5");
            var frame = List(back, 4, 1)[^1].Items!;
            Check(frame[1].Text == "8" && frame[2].Number == 8 && frame[3].Number == 2 && Numbers(frame[5]) == "1 5" && frame[21].Number == 2, "frame 8 on bay 8, Story1, joints 1 and 5, BM300x500");
            Check(frame[20].Double == Math.Sqrt(72e6) && frame[26].Number == 19, "8.49 m long, 19 stations at 0.5 m");
            Check(Numbers(frame[6].Items![4]) == "0 6000" && Numbers(frame[6].Items![5]) == "0 6000" && Numbers(frame[6].Items![6]) == "3000 3000", "its curve from end to end");
            var axes = frame[19].Items!.Select(v => v.Double).ToArray();
            Check(axes[0] == axes[3] && Math.Abs(axes[0] - Math.Sqrt(0.5)) < 1e-15 && axes[7] == 1 && axes[2] == -axes[5], "axis 1 along, axis 2 up, axis 3 across");
            Check(BinaryPrimitives.ReadInt64LittleEndian(frame[19].Items![1].Bytes) == long.MinValue, "the -0 the program writes");
            Check(frame[144].Items![0].Text != List(back, 4, 1)[5].Items![144].Items![0].Text, "the hinge gets a new GUID");
            Check(Connected(List(back, 4, 0)[0]) == ("2 2 2 3", "1 5 8 1"), "joint 1: the frame among the frames, before the area");
            Check(List(back, 4, 0)[0].Items![14].Number == 4 && List(back, 4, 0)[4].Items![14].Number == 5, "the joints' counts");
            Refused(() => new EdbEdits(back).AddFrame("1", "7", "BM300x500"), "between two levels", "a column");
            var turned = new EdbEdits(back);
            turned.AddFrame("2", "1", "BM300x500"); // on a line of its own, said not proven (2026-12-23)
            Check(turned.Unproven.Any(u => u.Contains("the other way", StringComparison.Ordinal)), "a beam drawn the other way along a line is said not proven");
            Refused(() => new EdbEdits(back).AddFrame("1", "2", "W12"), "no frame section W12", "a section the model has not");
        });

        // Definition deletes (Ahmed 2026-12-05, the big test on his run copy refused deleting shell property CPM-S170):
        // a definition at the end of its list goes, and the file is the file before it was added, to the byte.
        yield return ("EDB edits: deleting a slab property, frame section, material, load pattern, load case or combination just added gives back the very same file", () =>
        {
            var before = Open(Model()).Write();
            void Same(Action<EdbEdits> add, Action<EdbEdits> delete, string what)
            {
                var m = Open(before);
                add(new EdbEdits(m));
                var added = m.Write();
                Check(!added.AsSpan().SequenceEqual(before), what + ": the add changed the file");
                var back = Open(added);
                delete(new EdbEdits(back));
                Check(back.Write().AsSpan().SequenceEqual(before), what + ": deleted, nothing else changed");
            }
            Same(e => e.AddSlabProperty("SLAB250", "SLAB200", 250), e => e.DeleteShellProperty("SLAB250"), "slab property SLAB250");
            Same(e => e.AddWallProperty("WALL200", "Wall1", 200), e => e.DeleteShellProperty("WALL200"), "wall property WALL200");
            Same(e => e.AddFrameSection("COL500", "COL400", 500, 500), e => e.DeleteFrameSection("COL500"), "frame section COL500");
            Same(e => e.AddLinearStaticCase("LC1", [("Dead", 1), ("Live", 0.5)]), e => e.DeleteLoadCase("LC1"), "load case LC1");
            Same(e => e.AddLoadPattern("LL2", 3), e => { e.DeleteLoadCase("LL2"); e.DeleteLoadPattern("LL2"); }, "load pattern LL2 and its case");
            Same(e => e.AddCombination("COMB1", [("Dead", 1.2), ("Live", 1.6)]), e => e.DeleteCombination("COMB1"), "combination COMB1");
            Same(e => { e.AddCombination("COMB1", [("Dead", 1)]); e.AddCombination("COMB2", [("Live", 1)]); }, e => { e.DeleteCombination("COMB2"); e.DeleteCombination("COMB1"); }, "two combinations");
            // A point spring (define_spring delete, every-option rerun 2026-12-15): the last one, no joint on it.
            Same(e => e.AddPointSpring("CPM-PSD", "first", [1000, 1000, 50000, 0, 0, 0]), e => e.DeletePointSpring("CPM-PSD"), "point spring CPM-PSD");
            // A material: copies in the list, as definitions added after the first (the model's sections name material 2,
            // so the third one is deleted).
            var m0 = Open(before);
            var materials = m0.Section(2).Field("Materials")!.Items!;
            foreach (var name in new[] { "5000Psi", "6000Psi" })
            {
                var copy = materials[0].Clone();
                Txt(copy.Field("Name")!, name);
                materials.Add(copy);
                if (name == "5000Psi") before = m0.Write();
            }
            var m2 = Open(m0.Write());
            new EdbEdits(m2).DeleteMaterial("6000Psi");
            Refused(() => new EdbEdits(Open(before)).DeleteMaterial("5000Psi"), "which frame section COL400 uses", "a material a frame section uses");
            Check(m2.Write().AsSpan().SequenceEqual(before), "material 6000Psi deleted, nothing else changed");
        });

        // ETABS 23.2's own deletes before the end of the list (PC 2026-12-05): Plank1, 4 of 5 slab properties, moved the
        // area on SLAB200 from 5 to 4 in both property fields; C1 of C1, C2 left only C2's record, unchanged.
        yield return ("EDB edits: deleting a slab property or combination before the end of its list moves the later ones as ETABS does", () =>
        {
            var m = Open(Model());
            var edits = new EdbEdits(m);
            edits.AddSlabProperty("SLAB250", "SLAB200", 250);
            edits.AddSlabProperty("SLAB300", "SLAB200", 300);
            edits.SetAreaProperty("1", "SLAB300");
            edits.AddCombination("COMB1", [("Dead", 1.4)]);
            edits.AddCombination("COMB2", [("Dead", 1.2), ("Live", 1.6)]);
            var added = Open(m.Write());
            var comb2 = added.Section(6).Items![5].Items![1].Clone();
            new EdbEdits(added).DeleteShellProperty("SLAB250");
            new EdbEdits(added).DeleteCombination("COMB1");
            var back = Open(added.Write());
            var shells = back.Section(2).Field("Shells")!.Items!;
            Check(shells.Count == 3 && shells[2].Field("Name")!.Text == "SLAB300", "SLAB300 is property 3");
            var area = List(back, 4, 2)[0].Items!;
            Check(area[27].Number == 3 && area[29].Number == 3, "the area on SLAB300 moved from 4 to 3 in both fields");
            var combos = back.Section(6).Items![5].Items!;
            Check(combos.Count == 1 && combos[0].Items![0].Text == "COMB2", "COMB2 left");
            var one = Open(Model());
            one.Section(6).Items![5].Items = [comb2];
            var expected = Open(one.Write()).Section(6).Items![5].Items![0];
            Check(Numbers(combos[0].Items![6].Items![1].Items![1]) == Numbers(expected.Items![6].Items![1].Items![1]) || combos[0].Items![6].Items![1].Items![1].Number == expected.Items![6].Items![1].Items![1].Number, "COMB2's loads unchanged");
        });

        // E1-E4 of 2026-12-05 (ETABS 23.2 on the PC): M1 of M1, M2 went with nothing else changed; S1 of S1, S2 moved
        // beam 10 on S2 down one; deleting case P1 then pattern P1 moved case P2's load, joint 1's force and CP2 down one.
        yield return ("EDB edits: deleting a material, frame section, load case or load pattern before the end of its list moves the later ones as ETABS does", () =>
        {
            var m = Open(Model());
            var edits = new EdbEdits(m);
            edits.AddFrameSection("COL500", "COL400", 500, 500);
            edits.AddFrameSection("COL600", "COL400", 600, 600);
            edits.SetFrameSection("1", "COL600");
            edits.AddLoadPattern("P1", 3);
            edits.AddLoadPattern("P2", 3);
            edits.AddJointForce("5", "P2", 0, 0, -10000, 0, 0, 0);
            edits.AddCombination("CP2", [("P2", 1)]);
            var back = Open(m.Write());
            var materials = back.Section(2).Field("Materials")!.Items!;
            foreach (var name in new[] { "5000Psi", "6000Psi", "7000Psi" }) { var copy = materials[0].Clone(); Txt(copy.Field("Name")!, name); materials.Add(copy); }
            back = Open(back.Write());
            var d = new EdbEdits(back);
            d.DeleteMaterial("6000Psi");
            d.DeleteFrameSection("COL500");
            d.DeleteLoadCase("P1");
            d.DeleteLoadPattern("P1");
            var after = Open(back.Write());
            Check(string.Join(" ", after.Section(2).Field("Materials")!.Items!.Select(x => x.Field("Name")!.Text)) == "4000Psi 5000Psi 7000Psi", "6000Psi gone");
            var sections = after.Section(2).Field("FrameSections")!.Items!;
            Check(sections.Count == 4 && sections[3].Field("Name")!.Text == "COL600" && List(after, 4, 1)[0].Items![21].Number == 4, "beam 1 on COL600, now section 4");
            Check(string.Join(" ", List(after, 6, 0).Select(x => x.Items![0].Text)) == "Dead Live P2", "patterns Dead Live P2");
            var cases = List(after, 6, 3);
            var p2 = cases.Single(c => c.Items![0].Text == "P2");
            Check(p2.Field("CaseIndex")!.Number == cases.IndexOf(p2) && p2.Items![18].Items![0].Field("LoadName")!.Number == 3, "case P2: its place as index, loads pattern 3");
            Check(List(after, 4, 0)[4].Items![36].Items![0].Items![2].Number == 3, "the force at joint 5 in pattern 3");
            var cp2 = after.Section(6).Items![5].Items![0];
            Check(cp2.Items![6].Items![0].Items![1].Number == cases.IndexOf(p2) + 1, "CP2 takes case P2 at its new place");
            Refused(() => new EdbEdits(after).DeleteMaterial("5000Psi"), "which frame section COL400 uses", "5000Psi, which the sections use");
        });

        // E6 of pc-captures/tonight (ETABS 23.2, 2026-12-14): Define > Load Cases' up arrow moved Modal from third to first;
        // the case records moved, each CaseIndex became its new place, and each case's kind was filled (Dead 1, Live 3,
        // Modal 8). Places that name a case (a combination's, an initial case) move with it, as DeleteLoadCase does.
        yield return ("EDB edits: the load case order moves the case records as ETABS 23.2 did in E6, with every place that names a case", () =>
        {
            var m = Open(Model());
            var edits = new EdbEdits(m);
            edits.AddLoadPattern("P1", 3);
            edits.AddLoadPattern("P2", 3);
            edits.AddCombination("CP2", [("P2", 1)]);
            var back = Open(m.Write());
            // Case P2 starting from case P1 stands for a case that names another by its place.
            var before = List(back, 6, 3);
            var names = before.Select(c => c.Items![0].Text).ToList();
            var p1 = names.IndexOf("P1") + 1;
            before[names.IndexOf("P2")].Items![8].Number = p1;
            back = Open(back.Write());
            var order = new List<string> { "P2" };
            order.AddRange(names.Where(n => n != "P2"));
            new EdbEdits(back).OrderLoadCases(order);
            var after = Open(back.Write());
            var cases = List(after, 6, 3);
            Check(string.Join(" ", cases.Select(c => c.Items![0].Text)) == string.Join(" ", order), "the cases in the new order");
            Check(cases.All(c => c.Field("CaseIndex")!.Number == cases.IndexOf(c)), "each CaseIndex is its new place");
            var nowP1 = cases.FindIndex(c => c.Items![0].Text == "P1") + 1;
            Check(cases[0].Items![8].Number == nowP1, "P2 still starts from P1, at its new place");
            var cp2 = after.Section(6).Items![5].Items![0];
            Check(cp2.Items![6].Items![0].Items![1].Number == 1, "CP2 takes P2 at place 1");
            // The sample's cases carry no hysteretic damping record (field 46 empty), so their kind is not there to fill;
            // where one is 0, a case of a pattern gets the pattern's type (Dead 1), as E6 has it.
            var kinds = cases.Select(c => c.Items is { Count: > 46 } ci ? ci[46].Field("CaseKind") : null).Where(k => k is not null).ToList();
            Check(kinds.All(k => k!.Number != 0), "a case's kind left at 0");
            new EdbEdits(after).OrderLoadCases(order);
            Check(Open(after.Write()).Write().AsSpan().SequenceEqual(after.Write()), "the same order again changes nothing");
        });

        // F1-F5 of 2026-12-05 (ETABS 23.2 on the PC): deleting P1 of P1, P2 moved P2's area and frame loads, the mass
        // source's P2 and EQX's automatic load down one; deleting C1 moved C3 = C2 x1 to combination 1.
        yield return ("EDB edits: deleting a pattern with loads and mass after it, and a combination a later one takes, move them as ETABS does", () =>
        {
            var m = Open(Model());
            var edits = new EdbEdits(m, Open(Model(withLineLoad: true)));
            edits.AddLoadPattern("P1", 3);
            edits.AddLoadPattern("P2", 3);
            edits.AddAreaGravityLoad("1", "P2", 0.002);
            edits.AddFrameDistributedLoad("2", "P2", 5);
            edits.SetMassSourceLoads([("Dead", 1), ("P2", 0.5)]);
            edits.AddUniformLoadSet("LS1", [("P2", 0.002)]);
            edits.AddCombination("C1", [("Dead", 1)]);
            edits.AddCombination("C2", [("Live", 1)]);
            edits.AddCombination("C3", [("Live", 1)]);
            var back = Open(m.Write());
            var c3 = back.Section(6).Items![5].Items![2].Items![6].Items![0];
            c3.Field("Kind")!.Number = 1;
            c3.Field("Case")!.Number = 2;
            // Case P2 (place 5) starting from itself stands for a case after the deleted one that starts from a later one (G5).
            List(back, 6, 3)[4].Items![8].Number = 5;
            back = Open(back.Write());
            Refused(() => new EdbEdits(back).DeleteCombination("C2"), "which combination C3 takes", "a combination another takes");
            var d = new EdbEdits(back);
            d.DeleteLoadCase("P1");
            d.DeleteLoadPattern("P1");
            d.DeleteCombination("C1");
            var after = Open(back.Write());
            Check(List(after, 4, 2)[0].Items![79].Items![0].Field("LoadPattern")!.Number == 3, "the area's load in pattern 3");
            Check(List(after, 4, 1)[1].Items![146].Items![0].Field("LoadPattern")!.Number == 3, "the frame's load in pattern 3");
            Check(Numbers(after.Section(1).All("S_MassSource").Single().Items![6]) == "1 3", "mass from Dead and pattern 3");
            var combos = after.Section(6).Items![5].Items!;
            Check(combos.Count == 2 && combos[1].Items![6].Items![0].Field("Case")!.Number == 1, "C3 takes combination 1");
            Check(after.Section(6).All("ShellUniformLoadSetLoad").Single().Field("LoadPattern")!.Number == 3, "LS1's load in pattern 3");
            var p2 = List(after, 6, 3)[3];
            Check(p2.Items![0].Text == "P2" && p2.Items[8].Number == 4 && p2.Field("CaseIndex")!.Number == 3 && p2.Field("RunState")!.Number == 10002, "case P2: initial case 4, index 3, marked changed");
            Refused(() => new EdbEdits(after).DeleteLoadPattern("P2"), "still loads", "P2, which its case loads");
        });

        yield return ("EDB edits: a definition still used, or before the end of its list, is refused by name", () =>
        {
            var m = Open(Model());
            var edits = new EdbEdits(m);
            edits.AddSlabProperty("SLAB250", "SLAB200", 250);
            edits.SetAreaProperty("1", "SLAB250");
            edits.AddFrameSection("COL500", "COL400", 500, 500);
            edits.SetFrameSection("1", "COL500");
            edits.AddLoadPattern("LL2", 3);
            edits.AddCombination("COMB1", [("LL2", 1)]);
            var back = Open(m.Write());
            Refused(() => new EdbEdits(back).DeleteShellProperty("SLAB250"), "which area 1 uses", "a slab property an area uses");
            Refused(() => new EdbEdits(back).DeleteFrameSection("COL500"), "which frame 1 uses", "a frame section a frame uses");
            Refused(() => new EdbEdits(back).DeleteLoadPattern("LL2"), "which load case LL2 still loads", "a pattern its case loads");
            Refused(() => new EdbEdits(back).DeleteLoadCase("LL2"), "which combination COMB1 takes", "a case a combination takes");
            Refused(() => new EdbEdits(back).DeleteCombination("NONE"), "no combination NONE", "a name the model has not");
        });

        yield return ("EDB edits: a beam's section changes, and deleting the beam just added gives back the very same file", () =>
        {
            var before = Open(Model()).Write();
            var m = Open(before);
            var edits = new EdbEdits(m);
            edits.AddFrame("1", "5", "BM300x500");
            edits.SetFrameSection("8", "BM300x600");
            var back = Open(m.Write());
            Check(List(back, 4, 1)[^1].Items![21].Number == 3, "BM300x600 is section 3");
            new EdbEdits(back).DeleteFrame("8");
            Check(back.Write().AsSpan().SequenceEqual(before), "the frame, its bay and the joints' connections gone, nothing else changed");
        });

        yield return ("EDB edits: a slab panel gets a floor bay, its edges, the program's corner areas to the bit, centroid and polar moment", () =>
        {
            var m = Open(Model());
            Check(new EdbEdits(m).AddArea(["2", "3", "6", "5"], "SLAB200") == "2", "area 2");
            var back = Open(m.Write());
            var bay = List(back, 3, 7)[^1];
            Check(bay.Items![1].Text == "F2" && Numbers(bay.Items[5]) == "2 3 6 5", "floor bay F2 over plan points 2 3 6 5");
            var shell = List(back, 4, 2)[^1].Items!;
            Check(shell[1].Text == "2" && shell[2].Number == 2 && shell[3].Number == 2 && Numbers(shell[6]) == "2 3 6 5", "shell 2 on its bay and joints");
            Check(Numbers(shell[21]) == "8999999.999999998 9000000 9000000 9000000", "corner areas as the program writes them: " + Numbers(shell[21]));
            Check(shell[22].Double == 36e6 && shell[23].Double == 24000 && shell[24].Double == 9000 && shell[25].Double == 3000 && shell[26].Double == 2.16e14, "area, perimeter, centroid, polar moment");
            Check(Numbers(shell[7].Items![1].Items![4]) == "12000 12000" && Numbers(shell[7].Items![1].Items![5]) == "0 6000", "the second edge");
            Check(Connected(List(back, 4, 0)[1]) == ("2 2 2 3 3", "1 2 6 1 2"), "joint 2 lists both areas");
            Refused(() => new EdbEdits(back).AddArea(["2", "3", "6", "5"], "SLAB200"), "on one story", "a second slab on the same bay");
            // Clockwise corners are kept since tonight's E5 (CPM-FCW): over the same bay they are refused as a second slab.
            Refused(() => new EdbEdits(back).AddArea(["2", "5", "6", "3"], "SLAB200"), "exists already", "clockwise joints on the same bay");
            Refused(() => new EdbEdits(back).AddArea(["1", "2", "5"], "SLAB200"), "four edge releases", "a triangle on a model whose floors keep no fourth edge release (R13 proved three corners on one that does)");
        });

        yield return ("EDB edits: a joint moved in plan gets its plan point renamed in place", () =>
        {
            var m = Open(Model());
            var edits = new EdbEdits(m);
            edits.AddJoint(15000, 0, 0);
            edits.MoveJoint("8", 500, 0, 0);
            var back = Open(m.Write());
            var point = List(back, 3, 0)[6];
            Check(List(back, 3, 0).Count == 7 && point.Field("Name")!.Text == "8" && point.Field("X")!.Double == 15500, "plan point 7 is now named 8, at 15.5 m");
            var joint = List(back, 4, 0)[^1].Items!;
            Check(joint[7].Double == 15500 && joint[10].Double == 15500 && joint[1].Number == 7, "the joint moved with it");
            Refused(() => new EdbEdits(back).MoveJoint("1", 100, 0, 0), "objects connected", "a joint with frames");
            Refused(() => new EdbEdits(back).MoveJoint("8", 0, 0, 100), "up or down", "a joint moved up");
        });

        yield return ("EDB edits: a section in the proportions of another scales its properties and keeps its bars' cover", () =>
        {
            var m = Open(Model());
            new EdbEdits(m).AddFrameSection("COL500", "COL400", 500, 500);
            var back = Open(m.Write());
            var s = back.Section(2).Field("FrameSections")!.Items![^1];
            var f = s.Items!;
            Check(f[0].Text == "COL500" && f[12].Double == 500 && f[13].Double == 500 && f[17].Double == 500 && f[33].Double == 250000, "name, size, area");
            Check(Math.Abs(f[36].Double / 5208333333.333333 - 1) < 1e-14 && Math.Abs(f[35].Double / 8805336717.151466 - 1) < 1e-14, "inertia and torsion scale by the fourth power");
            Check(Numbers(s.Field("Polygons")!.Items![0].Field("Points")!.Items![2]) == "500 500 0", "the outline scales");
            var bars = s.Field("Rebars")!.Items!.Select(b => (b.Field("X")!.Double, b.Field("Y")!.Double)).ToList();
            Check(bars[0] == (60, 440) && bars[1] == (250, 440) && bars[4] == (440, 60), "the bars keep 60 mm to their centres: " + string.Join(" ", bars));
            Check(s.Field("TimeDependent")!.Items![1].Double == 250, "notional size 2A/u");
            Check(f[3].Text != back.Section(2).Field("FrameSections")!.Items![0].Items![3].Text, "a new GUID");
            // Another ratio of depth to width works its properties out (the big test on Ahmed's run copy, 2026-12-05).
            var other = Open(back.Write());
            new EdbEdits(other).AddFrameSection("C", "COL400", 500, 300);
            var c = Open(other.Write()).Section(2).Field("FrameSections")!.Items![^1].Items!;
            Check(c[33].Double == 150000 && c[36].Double == 300 * 500.0 * 500 * 500 / 12 && c[35].Double == EdbEdits.RectangleTorsion(500, 300), "a 500 x 300 section from COL400");
            Refused(() => new EdbEdits(back).AddFrameSection("COL500", "COL400", 600, 600), "a second frame section named COL500", "a name used already");
        });

        yield return ("EDB edits: moving a joint puts 0 in every plan point's and bay's flag, as ETABS 23.2 did (06 of the series)", () =>
        {
            var m = Open(Model());
            var edits = new EdbEdits(m);
            edits.AddJoint(15000, 0, 0);
            foreach (var r in m.Section(3).All("PointName").Concat(m.Section(3).All("LineBay")).Concat(m.Section(3).All("AreaBay"))) r.Field("Selected")!.Number = 1;
            edits.MoveJoint("8", 500, 0, 0);
            var back = Open(m.Write());
            var flags = back.Section(3).All("PointName").Concat(back.Section(3).All("LineBay")).Concat(back.Section(3).All("AreaBay")).Select(r => r.Field("Selected")!.Number).ToList();
            Check(flags.Count == 7 + 7 + 1 && flags.All(f => f == 0), "every flag 0: " + string.Join(" ", flags));
        });

        yield return ("EDB edits: two files compared record by record name only real differences, GUIDs aside", () =>
        {
            var a = Open(Model());
            var b = Open(Model());
            Check(ProgramFileDiff.Of(a, b).Count == 0, "two builds of one model differ only in their GUIDs");
            new EdbEdits(b).SetFrameSection("1", "BM300x600");
            var diffs = ProgramFileDiff.Of(a, Open(b.Write()));
            Check(diffs.Count == 1 && diffs[0].Section == 4 && diffs[0].Path.EndsWith("/Frame@17/Section") && diffs[0].Ours == "2" && diffs[0].Theirs == "3", "the one field: " + string.Join("; ", diffs));
            new EdbEdits(a).AddJoint(15000, 0, 0);
            var counts = ProgramFileDiff.Of(Open(a.Write()), b, new HashSet<int> { 4 });
            Check(counts.Any(d => d.Section == 3 && d.Ours == "7 items" && d.Theirs == "6 items"), "a list one longer is named: " + string.Join("; ", counts));
        });

        yield return ("EDB edits (series 2): a base joint pinned, a joint force, frame modifiers, a turned beam and an area load, as ETABS 23.2 saved them", () =>
        {
            var m = Open(Model());
            var edits = new EdbEdits(m);
            edits.SetRestraint("7", pinned: true);
            edits.AddJointForce("5", "Dead", 0, 0, -10000, 0, 0, 0);
            edits.SetFrameModifiers("1", [1, 1, 1, 1, 1, 0.35, 1, 1]);
            edits.SetFrameAngle("1", 30);
            edits.AddAreaGravityLoad("1", "Live", 0.002);
            var back = Open(m.Write());
            var joint = List(back, 4, 0)[6].Items!;
            Check(Numbers(joint[35].Items![2]) == "1 1 1 0 0 0" && joint[35].Items![3].Number == 33, "pinned, code 33");
            var force = List(back, 4, 0)[4].Items![36].Items![0].Items!;
            Check(force[0].Number == 1 && force[1].Number == 5 && force[2].Number == 1 && Numbers(force[4]) == "0 0 -10000 0 0 0" && force[6].Bytes[0] == 1, "10 kN down at joint 5 in Dead");
            var frame = List(back, 4, 1)[0];
            var modifier = frame.Field("Modifier")!;
            Check(modifier.Class == "FrameModifier" && modifier.Items![0].Number == 1 && modifier.Items[9].Double == 1 && Numbers(modifier.Items[10]) == "1 1 1 1 1 0.35 1 1", "the modifiers");
            Check(frame.Items![17].Double == 30, "the angle");
            var axes = frame.Items[19].Items!.Select(v => v.Double).ToArray();
            Check(axes[4] == -0.49999999999999994 && axes[5] == -0.8660254037844387 && axes[7] == 0.8660254037844387 && axes[8] == -0.49999999999999994, "axes 2 and 3 turned: " + string.Join(" ", axes));
            var load = List(back, 4, 2)[0].Items![79].Items![0].Items!;
            Check(load[3].Number == 2 && load[5].Number == 6 && load[6].Double == -0.002, "-0.002 by gravity in Live");
            Refused(() => new EdbEdits(back).AddJointForce("5", "Dead", 1, 0, 0, 0, 0, 0), "a second force", "a second force");
            // A beam turned again takes its axes from the angle alone, and 0 gives back the ones it had (2026-12-23).
            new EdbEdits(back).SetFrameAngle("1", 0);
            new EdbEdits(back).SetFrameAngle("1", 30);
            Check(List(back, 4, 1)[0].Items![19].Items!.Select(v => v.Double).SequenceEqual(axes), "a beam turned again to 30 degrees");
        });

        yield return ("EDB edits (series 2): a slab property, an area given it, and a linear static case of two patterns", () =>
        {
            var m = Open(Model());
            var edits = new EdbEdits(m);
            edits.AddSlabProperty("SLAB250", "SLAB200", 250);
            edits.SetAreaProperty("1", "SLAB250");
            edits.AddLinearStaticCase("LC1", [("Dead", 1), ("Live", 0.5)]);
            var back = Open(m.Write());
            var slab = back.Section(2).Field("Shells")!.Items![^1];
            Check(slab.Field("Name")!.Text == "SLAB250" && slab.Field("SlabThickness")!.Double == 250 && slab.Field("MembraneThickness")!.Double == 250, "SLAB250 250 thick");
            var shell = List(back, 4, 2)[0].Items!;
            Check(shell[27].Number == 3 && shell[29].Number == 3, "the area on property 3 (after SLAB200 and Wall1)");
            var c = List(back, 6, 3)[^1];
            Check(c.Items![0].Text == "LC1" && c.Items[4].Text == "" && c.Items[8].Number == -1 && c.Field("NLoads")!.Number == 2 && c.Field("CaseIndex")!.Number == 3, "case LC1, index 3");
            Check(string.Join(" ", c.Items[18].Items!.Select(l => l.Field("LoadName")!.Number + ":" + l.Items![18].Double)) == "1:1 2:0.5", "Dead 1, Live 0.5");
            Refused(() => new EdbEdits(back).AddLinearStaticCase("LC1", [("Dead", 1)]), "a second load case named LC1", "a name used already");
        });

        yield return ("EDB edits (series 2): a combination, mass from a load pattern and a group of a joint and a beam", () =>
        {
            var m = Open(Model());
            var edits = new EdbEdits(m);
            edits.AddCombination("COMB1", [("Dead", 1.2), ("Live", 1.6)]);
            edits.SetMassSourceLoads([("Live", 0.25)]);
            var back = Open(m.Write());
            var combo = back.Section(6).Items![5].Items![0];
            Check(combo.Class == "Combo" && combo.Items![0].Text == "COMB1" && combo.Items[5].Number == 2, "COMB1 of two cases");
            Check(string.Join(" ", combo.Items[6].Items!.Select(l => l.Items![1].Number + ":" + l.Items[8].Double)) == "1:1.2 2:1.6", "1.2 Dead + 1.6 Live");
            var mass = back.Section(1).All("S_MassSource").Single().Items!;
            Check(mass[4].Number == 1 && mass[5].Number == 1 && Numbers(mass[6]) == "2" && Numbers(mass[7]) == "0.25", "Live times 0.25");
            // A second combination goes after the first (R05 of the big test on Ahmed's run copy, 2026-12-05); a name used is refused.
            var two = Open(back.Write());
            new EdbEdits(two).AddCombination("COMB2", [("Dead", 1)]);
            Check(Open(two.Write()).Section(6).Items![5].Items! is { Count: 2 } combos && combos[1].Items![0].Text == "COMB2", "COMB2 after COMB1");
            Refused(() => new EdbEdits(back).AddCombination("COMB1", [("Dead", 1)]), "COMB1", "a combination name used already");
            Refused(() => new EdbEdits(back).SetMassSourceLoads([("Dead", 1)]), "takes load patterns already", "loads twice");
        });

        yield return ("EDB edits (series 2): a joint on a story above the base has no restraint, and deleting the slab just added gives back the very same file", () =>
        {
            var before = Open(Model()).Write();
            var m = Open(before);
            var edits = new EdbEdits(m);
            Check(edits.AddJoint(20000, 0, 3000) == "8", "joint 8");
            var back = Open(m.Write());
            var joint = List(back, 4, 0)[^1].Items!;
            Check(joint[2].Number == 2 && joint[9].Double == 3000 && joint[35].Class is null && joint[14].Number == 0 && joint[15].Number == 1, "on Story1, no restraint, nothing connected, a user joint");
            Check(joint[20].Items![0].Number == 0 && List(back, 4, 0)[5].Items![20].Items![0].Number == 1, "flag 20 off on the joint on its own only");
            var m2 = Open(before);
            new EdbEdits(m2).AddArea(["2", "3", "6", "5"], "SLAB200");
            var added = Open(m2.Write());
            new EdbEdits(added).DeleteArea("2");
            // Adding an area empties every story's diaphragm data, as ETABS does (R14, R24 on Ahmed's run copy), so the
            // file to get back is the first one with that data emptied.
            var expected = Open(before);
            new EdbEdits(expected).ClearStoryDiaphragmData();
            Check(added.Write().AsSpan().SequenceEqual(expected.Write()), "the area, its floor bay and the joints' connections gone, nothing else changed");
            Refused(() => new EdbEdits(Open(before)).DeleteArea("9"), "no area 9", "an area the model has not");
        });

        yield return ("EDB edits (series 2): a diaphragm gets an entry on every story, and an area is given it", () =>
        {
            var m = Open(Model());
            var edits = new EdbEdits(m);
            edits.AddDiaphragm("D2", semiRigid: false);
            edits.SetAreaDiaphragm("1", "D2");
            var back = Open(m.Write());
            var list = back.Section(1).Items![32].Items!;
            Check(list.Count == 2 && list[1].Field("Name")!.Text == "D2" && list[1].Field("SemiRigid")!.Number == 0, "D2 after D1");
            var stories = back.Section(1).All("Story").ToList();
            Check(stories.Count == 3 && stories.All(st => st.Items![8].Items!.Count == 2 && st.Items[20].Items!.Count == 2 && st.Items[21].Items!.Count == 2), "two entries on every story");
            Check(stories.All(st => st.Items![21].Items!.All(d => d.Items![2].Items is null)), "the story diaphragm lists emptied, as the program did");
            Check(List(back, 4, 2)[0].Field("Diaphragm")!.Number == 2, "slab 1 on D2");
            Refused(() => new EdbEdits(back).AddDiaphragm("D1", true), "a second diaphragm named D1", "a name used already");
        });

        yield return ("EDB edits (series 2): a story's height moves the stories, joints, frame ends and slab edges above it", () =>
        {
            var m = Open(Model());
            // An automatic wind load keeps its top story's elevation, which moves with the story (404 to 405 of series 4).
            Value wind(double top) { var w = Rec("AutoWindLoad", 11); Txt(w.Field("Guid")!, G()); Dbl(w.Items![17], top); return w; }
            m.Section(6).Items![7].Items = [wind(6000), wind(0)];
            new EdbEdits(m).SetStoryHeight("Story1", 3500);
            var back = Open(m.Write());
            Check(back.Section(6).Items![7].Items!.Select(w => w.Items![17].Double).SequenceEqual([6500.0, 0.0]), "the wind load's top story elevation moved with Story2, the one at the base not");
            var stories = back.Section(1).All("Story").ToList();
            Check(stories[1].Field("Height")!.Double == 3500 && stories[1].Field("Elevation")!.Double == 3500 && stories[0].Field("Elevation")!.Double == 6500 && stories[2].Field("Elevation")!.Double == 0, "Story1 3.5 m high, Story2 above it 0.5 m up, the base where it was");
            var joints = List(back, 4, 0);
            Check(joints.Take(6).All(j => j.Items![9].Double == 3500 && j.Items[12].Double == 3000) && joints[6].Items![9].Double == 0, "the Story1 joints up (the second height as the program left it), the base joint not");
            Check(List(back, 4, 1).All(f => Numbers(f.Items![6].Items![6]) == "3500 3500" && f.Items[20].Double == 6000), "beam ends up, lengths as they were");
            Check(List(back, 4, 2)[0].Items![7].Items!.All(e => Numbers(e.Items![6]) == "3500 3500"), "slab edges up");
            Refused(() => new EdbEdits(back).SetStoryHeight("Base", 1000), "the base", "the base");
            Refused(() => new EdbEdits(back).SetStoryHeight("Story9", 1000), "no story Story9", "a story the model has not");
        });

        yield return ("EDB edits (series 2): a pier label, a frame point load and temperature, and a concrete modulus, as ETABS 23.2 saved them", () =>
        {
            var m = Open(Model());
            var edits = new EdbEdits(m);
            edits.SetFramePier("1", "P1");
            edits.AddFramePointLoad("1", "Live", 0.5, -20000);
            edits.AddFrameTemperatureLoad("1", "Dead", 20);
            edits.SetMaterialModulus("4000Psi", 26000);
            var back = Open(m.Write());
            var f = List(back, 4, 1)[0];
            Check(BitConverter.ToInt64(f.Items![64].Items![5].Bytes) == 1, "pier 1 in the sixth label slot");
            var point = f.Field("PointLoads")!.Items![0];
            Check(point.Field("LoadPattern")!.Number == 2 && point.Field("Dir")!.Number == 6 && point.Field("RelDist")!.Double == 0.5 && point.Field("Value")!.Double == -20000 && point.Items![0].Number == 1 && point.Items[1].Number == 1, "20 kN by gravity at mid-span in Live");
            var t = f.Field("TemperatureLoads")!.Items![0];
            Check(t.Field("LoadPattern")!.Number == 1 && t.Field("T")!.Double == 20 && t.Items![4].Number == 1, "20 degrees in Dead");
            var e = back.Section(2).Field("Materials")!.Items![0].Field("Temperatures")!.Items![0];
            Check(Numbers(e.Field("E")!) == "26000 24855.578060051776 24855.578060051776" && e.Field("G")!.Items![0].Double == 10356.490858354908, "the first modulus changed, the shear modulus kept, as the program did");
            Refused(() => new EdbEdits(back).SetFramePier("1", "P1"), "has a pier label already", "a second pier");
            Refused(() => new EdbEdits(back).SetFramePier("2", "P9"), "no pier label P9", "a pier the model has not");
            var second = new EdbEdits(back);
            second.AddFramePointLoad("1", "Live", 0.5, 1);
            Check(List(back, 4, 1)[0].Field("PointLoads")!.Items is [_, { } two] && two.Field("Value")!.Double == 1 && !second.Unproven.Any(u => u.Contains("second point load")), "a second point load after the first, as ETABS's own AS1a (2026-12-23)");
            Refused(() => new EdbEdits(back).AddFramePointLoad("2", "Live", 1.5, 1), "relative distance", "a point beyond the end");
            Refused(() => new EdbEdits(back).SetMaterialModulus("4000Psi", 30000), "not isotropic", "a material whose moduli now differ");
        });

        yield return ("EDB edits (series 2): deleting a joint with nothing connected renumbers the joints, plan points and groups after it", () =>
        {
            var m = Open(Model());
            var edits = new EdbEdits(m);
            Check(edits.AddJoint(15000, 0, 0) == "8" && edits.AddJoint(18000, 0, 0) == "9", "joints 8 and 9 at the base");
            edits.AddGroup("G1", ["8", "9"], []);
            edits.DeleteJoint("8");
            var back = Open(m.Write());
            var joints = List(back, 4, 0);
            Check(joints.Count == 8 && joints[7].Items![0].Text == "9" && joints[7].Items[1].Number == 7, "joint 9 eighth, on plan point 7");
            var points = List(back, 3, 0);
            Check(points.Count == 7 && points[6].Field("X")!.Double == 18000, "joint 8's plan point gone");
            var group = back.Section(7).All("Group").First(g => g.Field("Name")?.Text == "G1");
            Check(group.Field("NPoints")!.Number == 1 && Numbers(group.Items![group.Items.IndexOf(group.Field("NPoints")!) + 1]) == "8", "the group keeps joint 9, now eighth");
            Refused(() => new EdbEdits(back).DeleteJoint("1"), "has objects connected", "a joint with beams on it");
        });

        yield return ("EDB edits: a new tendon section in another tendon material takes that material's place in the list (156 of series 3)", () =>
        {
            var m = Open(Model());
            var props = m.Section(2);
            var tendonMaterial = Rec("MaterialProperty", 3);
            Txt(tendonMaterial.Field("Name")!, "CPM-A416"); Txt(tendonMaterial.Field("Guid")!, G()); tendonMaterial.Field("Type")!.Number = 7;
            props.Field("Materials")!.Items!.Add(tendonMaterial);
            var tendon = Rec("TendonProp", 1);
            Txt(tendon.Field("Name")!, "Tendon1"); Txt(tendon.Field("Guid")!, G()); tendon.Field("Material")!.Number = 1; Dbl(tendon.Field("Area")!, 98.70948);
            props.Field("Tendons")!.Items = [tendon];
            var back = Open(m.Write());
            new EdbEdits(back).AddTendonProperty("CPM-T15", "Tendon1", 140, "CPM-A416");
            back = Open(back.Write());
            var made = back.Section(2).Field("Tendons")!.Items!.Single(t => t.Field("Name")!.Text == "CPM-T15");
            Check(made.Field("Material")!.Number == 2 && made.Field("Area")!.Double == 140, "CPM-T15 in material 2 (CPM-A416), 140 mm2");
            Refused(() => new EdbEdits(back).AddTendonProperty("CPM-T16", "Tendon1", 140, "4000Psi"), "not a tendon material", "a tendon in a concrete");
            // Notes where ETABS 23.2 keeps them (L05 of batch L: CPM-TEN2 "cpm"), empty by default.
            new EdbEdits(back).AddTendonProperty("CPM-T17", "Tendon1", 100, "CPM-A416", "cpm");
            back = Open(back.Write());
            var tendons = back.Section(2).Field("Tendons")!.Items!;
            Check(tendons.Single(t => t.Field("Name")!.Text == "CPM-T17").Field("Notes")!.Text == "cpm" && tendons.Single(t => t.Field("Name")!.Text == "CPM-T15").Field("Notes")!.Text == "", "notes cpm on CPM-T17, none on CPM-T15");
        });

        yield return ("EDB edits: a new rebar material is a copy of one with its curve emptied, then the Engine's values (H09 of batch H)", () =>
        {
            var m = Open(Model());
            var rebar = Rec("MaterialProperty", 3);
            Txt(rebar.Field("Name")!, "A615Gr60"); Txt(rebar.Field("Guid")!, G()); rebar.Field("Type")!.Number = 6; rebar.Field("SymType")!.Number = 3;
            Txt(rebar.Field("Grade")!, "Grade 60"); Dbl(rebar.Field("MassPerVolume")!, 7.849047572366074e-09); Dbl(rebar.Field("WeightPerVolume")!, 7.697286394226484e-05);
            var temperature = Rec("MaterialTemperature", 4);
            temperature.Field("E")!.Items = Doubles(199947.97879595764, 0, 0); temperature.Field("G")!.Items = Doubles(0, 0, 0);
            temperature.Field("U")!.Items = Doubles(new double[15]); temperature.Field("A")!.Items = Doubles(1.17e-05, 0, 0, 0, 0, 0);
            rebar.Field("Temperatures")!.Items = [temperature];
            var data = Rec("MaterialPropertyRebar", 4);
            Dbl(data.Field("Fy")!, 413.6855); Dbl(data.Field("Fu")!, 620.5282); Dbl(data.Field("Fye")!, 455.05402); Dbl(data.Field("Fue")!, 682.58105);
            rebar.Items![rebar.Items.IndexOf(rebar.Field("Rebar")!)] = new Value { Kind = Kind.Record, Name = "Rebar", Class = data.Class, Format = data.Format, Items = data.Items };
            var curve = Rec("StressStrainCurve", 7);
            curve.Items![2].Number = 3; curve.Items[3].Items = Ints(Kind.Int32, 0, 1, 0); curve.Field("Strain")!.Items = Doubles(-1, 0, 1); curve.Field("Stress")!.Items = Doubles(-1, 0, 1);
            rebar.Field("SSCurves")!.Items = [curve];
            m.Section(2).Field("Materials")!.Items!.Add(rebar);
            var back = Open(m.Write());
            var edits = new EdbEdits(back);
            edits.AddUniaxialMaterial("CPM-REBAR", "A615Gr60");
            edits.SetUniaxialMaterial("CPM-REBAR", "Rebar", 0, 200000, 1.17e-05, 420, 620, 462, 682);
            back = Open(back.Write());
            var made = back.Section(2).Field("Materials")!.Items!.Single(x => x.Field("Name")!.Text == "CPM-REBAR");
            var c = made.Field("SSCurves")!.Items![0];
            Check(c.Items![1].Text == "SSC1" && c.Items[2].Number == 0 && c.Field("Strain")!.Items is null or { Count: 0 }, "the copy's curve named SSC1 with no points, as H09");
            Check(made.Field("Grade")!.Text == "Rebar" && made.Field("WeightPerVolume")!.Double == 0 && made.Field("MassPerVolume")!.Double == 0, "grade and weight");
            Check(made.Field("Temperatures")!.Items![0].Field("E")!.Items![0].Double == 200000 && made.Field("Rebar")!.Field("Fye")!.Double == 462, "E and Fye");
            Refused(() => new EdbEdits(back).AddUniaxialMaterial("CPM-C", "4000Psi"), "not a rebar or tendon", "a copy of a concrete");
            Refused(() => new EdbEdits(back).SetUniaxialMaterial("4000Psi", null, null, 1, null, null, null, null, null), "not a rebar or tendon", "a concrete's values");
        });

        yield return ("EDB edits: a new linear link with U1, U2 and R3 on the matrices' diagonals, as ETABS 23.2 saved H01 of batch H", () =>
        {
            var m = Open(Model());
            var link = Rec("LinkProperty", 8);
            var f = link.Items!;
            Txt(f[0], "Link1"); Txt(f[1], G()); f[3].Number = 1;
            foreach (var k in new[] { 9, 10, 11 }) f[k].Items = Doubles(1, 0, 0, 0, 0, 0);
            f[13].Items = Doubles(new double[21]); Dbl(f[13].Items![0], 1); f[14].Items = Doubles(new double[21]);
            foreach (var k in new[] { 12, 17, 18 }) f[k].Items = Ints(Kind.Byte, 0, 0, 0, 0, 0, 0);
            f[17].Items![0].Number = 1;
            m.Section(2).Field("Links")!.Items = [link];
            var back = Open(m.Write());
            new EdbEdits(back).AddLinearLink("CPM-LLIN", "Link1", [(0, 1000, 2), (1, 1000, 5), (5, 1e9, 0)]);
            back = Open(back.Write());
            var g = back.Section(2).Field("Links")!.Items!.Single(x => x.Items![0].Text == "CPM-LLIN").Items!;
            Check(g[9].Items![0].Double == 0 && g[13].Items![0].Double == 1000 && g[13].Items[2].Double == 1000 && g[13].Items[20].Double == 1e9, "stiffness on 0, 2 and 20, field 9 cleared");
            Check(g[14].Items![0].Double == 2 && g[14].Items[2].Double == 5 && string.Join("", g[17].Items!.Select(x => x.Number)) == "110001", "damping and the active directions");
            Refused(() => new EdbEdits(back).AddLinearLink("CPM-L2", "Link1", []), "without its directions", "no direction");
            // A rubber isolator with linear values only: its type, KE and CE per direction in fields 9 and 10 (H06).
            new EdbEdits(back).AddLinearLink("CPM-LINK", "Link1", [(0, 500000, 0), (1, 1000, 20)], 6);
            back = Open(back.Write());
            var r = back.Section(2).Field("Links")!.Items!.Single(x => x.Items![0].Text == "CPM-LINK").Items!;
            Check(r[3].Number == 6 && r[9].Items![0].Double == 500000 && r[9].Items[1].Double == 1000 && r[10].Items![1].Double == 20 && r[13].Items!.All(x => x.Double == 0), "the rubber isolator's KE and CE, the matrix 0");
            // A friction isolator with U1 only is written too since 2026-12-23 (it was refused): its stiffness, no direction of friction.
            new EdbEdits(back).AddLinearLink("CPM-L3", "Link1", [(0, 1, 0)], 7);
            var only = Open(back.Write()).Section(2).Field("Links")!.Items!.Single(x => x.Items![0].Text == "CPM-L3").Items!;
            Check(only[3].Number == 7 && only[9].Items![0].Double == 1 && string.Join("", only[17].Items!.Select(x => x.Number)) == "100000", "a friction isolator with U1 only");
        });

        yield return ("EDB edits: nonlinear links from the form's rows (gap, Wen, friction, multilinear elastic), as ETABS 23.2 saved I01 of batch I", () =>
        {
            var m = Open(Model());
            var link = Rec("LinkProperty", 8);
            var f = link.Items!;
            Txt(f[0], "Link1"); Txt(f[1], G()); f[3].Number = 1;
            foreach (var k in new[] { 9, 10, 11 }) f[k].Items = Doubles(0, 0, 0, 0, 0, 0);
            f[13].Items = Doubles(new double[21]); Dbl(f[13].Items![0], 1); f[14].Items = Doubles(new double[21]);
            f[15].Items = Doubles(Enumerable.Range(0, 30).Select(i => i is >= 6 and < 12 ? 1.0 : 0).ToArray());
            f[16].Items = Doubles(0, 0, 0, 0);
            foreach (var k in new[] { 12, 17, 18 }) f[k].Items = Ints(Kind.Byte, 0, 0, 0, 0, 0, 0);
            f[17].Items![0].Number = 1;
            f[29].Items = [new Value { Kind = Kind.Record }];
            Dbl(f[34], 1000); Dbl(f[35], 1e6);
            m.Section(2).Field("Links")!.Items = [link];
            var back = Open(m.Write());

            // The Engine's rows, in the file's units (N, mm), as I01's spec gave them in kN, m.
            var model = new CsiProMax.Model.StructuralModel();
            Dictionary<string, string> First(string name, string notes) => new() { ["Name"] = name, ["Mass"] = "0.01", ["Weight"] = "200", ["DefLength"] = "1000", ["DefArea"] = "1000000", ["PDM2I"] = "0.25", ["PDM2J"] = "0.25",
                ["RotInert1"] = "0", ["PDM3I"] = "0", ["StiffLOpt"] = "Effective from Zero", ["StiffDOpt"] = "Initial", ["StiffDFact"] = "1", ["Notes"] = notes, ["Fixed"] = "No" };
            model.DefinitionTables = new(StringComparer.OrdinalIgnoreCase)
            {
                ["Link Property Definitions - Plastic Wen"] = [new(First("CPM-LWEN", "wen")) { ["Direction"] = "U1", ["TransKE"] = "0", ["TransCE"] = "0", ["TransK"] = "1000", ["TransYield"] = "50000", ["TransRatio"] = "0.05", ["TransExp"] = "2" }],
                ["Link Property Definitions - Isolator - Friction"] =
                [
                    new(First("CPM-LFRI", "friction")) { ["Direction"] = "U1", ["TransKE"] = "10000", ["TransCE"] = "0", ["TransK"] = "10000", ["TransC"] = "0" },
                    new() { ["Name"] = "CPM-LFRI", ["Direction"] = "U2", ["Fixed"] = "No", ["TransKE"] = "50", ["TransCE"] = "0", ["DJ"] = "0", ["TransK"] = "1000", ["Slow"] = "0.03", ["Fast"] = "0.06", ["Rate"] = "0.001", ["Radius"] = "6000" },
                ],
                ["Link Property Definitions - Multilinear - Elastic"] =
                [
                    new(First("CPM-LMLE", "mle")) { ["Direction"] = "U1", ["TransKE"] = "100", ["TransCE"] = "0", ["Displ"] = "-10000", ["Force"] = "-1000" },
                    new() { ["Name"] = "CPM-LMLE", ["Direction"] = "U1", ["Displ"] = "0", ["Force"] = "0" },
                    new() { ["Name"] = "CPM-LMLE", ["Direction"] = "U1", ["Displ"] = "10000", ["Force"] = "1000" },
                ],
                ["Link Property Definitions - Damper - Exponential"] = [new(First("CPM-LDMP", "damper")) { ["Direction"] = "U1", ["TransK"] = "500", ["TransC"] = "10", ["TransCExp"] = "0.5" }],
                ["Link Property Definitions - Gap"] = [new(First("CPM-LGR", "gap")) { ["Direction"] = "R1", ["TransKE"] = "0" }],
            };
            foreach (var name in new[] { "CPM-LWEN", "CPM-LFRI", "CPM-LMLE" })
            {
                var spec = EdbSave.LinkFromRows(model, name, out var why);
                Check(spec is not null, name + " parses: " + why);
                new EdbEdits(back).AddNonlinearLink(name, "Link1", spec!.Value.Type, spec.Value.Common, spec.Value.Dirs);
            }
            back = Open(back.Write());
            List<Value> L(string n) => back.Section(2).Field("Links")!.Items!.Single(x => x.Items![0].Text == n).Items!;
            var w = L("CPM-LWEN");
            Check(w[3].Number == 5 && w[11].Items![0].Double == 1000 && w[15].Items![0].Double == 50000 && w[15].Items[6].Double == 0.05 && w[15].Items[7].Double == 0 && w[15].Items[12].Double == 2 && w[15].Items[17].Double == 2, "Wen: yield, ratio, exponent at 0, 6, 12; the other directions ratio 0 and exponent 2");
            Check(w[18].Items![0].Number == 1 && w[4].Double == 0.01 && w[6].Double == 200 && w[16].Items![1].Double == 0.25 && w[2].Text == "wen" && w[13].Items![0].Double == 0, "Wen: nonlinear flag, mass, weight, P-Delta, notes, matrix cleared");
            var fr = L("CPM-LFRI");
            Check(fr[3].Number == 7 && fr[9].Items![1].Double == 50 && fr[11].Items![1].Double == 1000 && fr[15].Items![0].Double == 0.03 && fr[15].Items[2].Double == 0.06 && fr[15].Items[4].Double == 0.001 && fr[15].Items[6].Double == 6000 && fr[15].Items[7].Double == 1, "friction U2: slow, fast, rate, radius at 0, 2, 4, 6");
            Check(string.Join("", fr[17].Items!.Select(x => x.Number)) == "110000" && string.Join("", fr[18].Items!.Select(x => x.Number)) == "110000", "friction: U1 and U2 active and nonlinear");
            var ml = L("CPM-LMLE");
            Check(ml[3].Number == 8 && ml[28].Number == 3 && ml[29].Items!.Count == 3 && ml[29].Items[0].Items![2].Double == -1000 && ml[29].Items[0].Items![3].Double == -10000 && ml[9].Items![0].Double == 100 && ml[18].Items![0].Number == 1, "multilinear: three points, force then deformation, KE 100");
            // A damper as ETABS's own form saved I11 (the table route garbled C): C and exponent at the direction's place
            // and six on, the fixed length damper off with ETABS's defaults in 12 to 15.
            var dmp = EdbSave.LinkFromRows(model, "CPM-LDMP", out var damper);
            Check(dmp is not null, "the damper parses: " + damper);
            new EdbEdits(back).AddNonlinearLink("CPM-LDMP", "Link1", dmp!.Value.Type, dmp.Value.Common, dmp.Value.Dirs);
            var dm = Open(back.Write()).Section(2).Field("Links")!.Items!.Single(x => x.Items![0].Text == "CPM-LDMP").Items!;
            Check(dm[3].Number == 2 && dm[11].Items![0].Double == 500 && string.Join(",", dm[15].Items!.Take(16).Select(x => x.Double)) == "10,0,0,0,0,0,0.5,1,1,1,1,1,1,2000,200000,650" && dm[18].Items![0].Number == 1,
                "damper: " + string.Join(",", dm[15].Items!.Take(16).Select(x => x.Double)));
            Check(EdbSave.LinkFromRows(model, "CPM-LGR", out var rot) is null && rot!.Contains("R1"), "a rotational direction is named: " + rot);
            var lone = EdbSave.LinkFromRows(model, "CPM-LWEN", out _)!.Value;
            Refused(() => new EdbEdits(back).AddNonlinearLink("CPM-L9", "Link1", 6, lone.Common, lone.Dirs), "rubber isolator", "a rubber isolator with U1 nonlinear refused");
        });

        yield return ("EDB edits: a section cut by group All for analysis, as ETABS 23.2 saved I08 of batch I; another group is named", () =>
        {
            var back = Open(Open(Model()).Write());
            new EdbEdits(back).AddSectionCut("CPM-SC", "All");
            back = Open(back.Write());
            var cut = back.Section(7).Field("SectionCuts")!.Items!.Single();
            Check(cut.Items![1].Text == "CPM-SC" && string.Join("", cut.Items.Skip(2).Take(5).Select(x => x.Number)) == "11011" && cut.Items[11].Number == 1 && EdbSectionCuts.Read(cut, ["All"]) is not null, "I08's flags");
            // After a run ETABS keeps the default place it worked out and the building's axes in it: such a cut was left out of the model (RS1N, 2026-12-31).
            foreach (var (i, v) in new[] { (12, 6000d), (13, 2500), (14, 3500) }) cut.Items[i].Bytes = BitConverter.GetBytes(v);
            foreach (var i in new[] { 0, 4, 8 }) cut.Items[21].Items![i].Bytes = BitConverter.GetBytes(1d);
            Check(EdbSectionCuts.Read(cut, ["All"]) is { At: null, TurnZ: 0 }, "the cut of a run model, at its default place");
            Refused(() => new EdbEdits(back).AddSectionCut("CPM-SC2", "G1"), "group G1", "another group refused");
        });

        yield return ("EDB save: forms' table rows the text model says in full are no loss; any other is named by its table (every-button test 2026-12-05)", () =>
        {
            var before = new CsiProMax.Model.StructuralModel();
            var target = new CsiProMax.Model.StructuralModel();
            target.Passthrough.Add(new CsiProMax.Model.RawSection { Heading = "SHELL UNIFORM LOAD SETS", Lines = ["  SHELLUNIFORMLOADSET \"SET1\" LOADPAT \"Dead\" VALUE 1.5"] });
            target.DefinitionTables = new(StringComparer.OrdinalIgnoreCase)
            {
                ["Shell Uniform Load Sets"] = [new() { ["Name"] = "SET1", ["LoadPattern"] = "Dead", ["LoadValue"] = "1.50" }],
            };
            Check(EdbSave.TableRowRefusals(before, target).Count == 0, "a load set row the text says: " + string.Join("; ", EdbSave.TableRowRefusals(before, target)));
            target.DefinitionTables!["Shell Uniform Load Sets"][0]["LoadValue"] = "2";
            target.DefinitionTables["Engine - Detailing Drawing Sheet Setup"] = [new() { ["Name"] = "Drawing Sheet Setup", ["SheetNoPrefix"] = "CPM-" }];
            var said = EdbSave.TableRowRefusals(before, target);
            // Ahmed 2026-12-05: detailing sheet setup does not matter in the analysis, so it is skipped, not refused.
            Check(said.Count == 1 && said[0].Contains("the Shell Uniform Load Sets rows (SET1)"), "named: " + string.Join("; ", said));
        });

        yield return ("EDB edits (H17, H18 of batch H): a walking vibration and a table set made as ETABS 23.2 saved them", () =>
        {
            var m = Open(Model());
            var edits = new EdbEdits(m);
            edits.AddWalkingVibration("CPM-WALK", "Story2", "Modal", 0.03, 734, 1.4, 2, 1524, 0.45, "User", 1, [(0, 0), (3000, 0)]);
            edits.AddTableSet("CPM-DBSET", ["Story Definitions"], [], [], ["Dead"], new EdbEdits.TableSetOptions(true, 0, 0, 0, false, 1, 12, false, 1, 6, "Stepped", "Envelopes", false, false));
            var back = Open(m.Write());
            var w = back.Section(6).Items![8].Items!.Single().Items!;
            Check(w[1].Text == "CPM-WALK" && w[6].Number == 1 && w[15].Number == 4 && w[17].Number == 0 && w[19].Number > 0 && w[21].Double == 0.03 && w[8].Items![1].Double == 3000, "story from the top, user threshold, the modal case, the path");
            var t = back.Section(10).Field("TableSets")!.Items!.Single().Items!;
            Check(t[1].Text == "CPM-DBSET" && t[2].Items!.Single().Text == "Story Definitions" && t[5].Items!.Single().Number == 1 && t[6].Number == 1 && t[18].Number == 2 && t[16].Number == 1, "the table, Dead from 1, user base reaction, multistep Stepped");
            Refused(() => new EdbEdits(back).AddWalkingVibration("CPM-W2", "Story1", null, 0.03, 734, 1.4, 2, 1524, 0.45, "Residential", 1, [(0, 0), (1, 0)]), "User and Office", "a threshold option no save showed");
            Refused(() => new EdbEdits(back).AddTableSet("CPM-S2", ["Story Definitions"], [], [], [], new EdbEdits.TableSetOptions(false, 0, 0, 0, true, 1, 12, false, 1, 6, "Middle", "Envelopes", false, false)), "Envelopes, Stepped or Last Step", "a multistep option ETABS does not have");
        });

        yield return ("EDB edits (H15a, H15b): steel code 360-22 to 360-16 puts back 360-16's defaults; the limit is read and set", () =>
        {
            var m = Open(Model());
            var pref = m.Section(8).All("SteelPreferences").Single();
            pref.Field("Code")!.Bytes = System.Text.Encoding.UTF8.GetBytes("AISC 360-22");
            pref.Items![6].Number = 3;
            var edits = new EdbEdits(m);
            edits.SetSteelCode("AISC 360-16");
            edits.SetSteelRatioLimit(0.9);
            var back = Open(m.Write());
            var p = back.Section(8).All("SteelPreferences").Single();
            Check(p.Field("Code")!.Text == "AISC 360-16" && p.Items![6].Number == 1 && p.Items[9].Number == 4 && p.Field("SystemR")!.Double == 8
                && p.Field("SystemCd")!.Double == 5.5 && p.Field("SRLimit")!.Double == 0.9, "360-16's frame type, category, R, Cd; the limit set after");
            // Another code is the name alone, as ETABS's own picks are (edits3 180, 182); no save showed this pair, so it is said.
            var other = new EdbEdits(back);
            other.SetSteelCode("CSA S16-19");
            Check(Open(back.Write()).Section(8).All("SteelPreferences").Single().Field("Code")!.Text == "CSA S16-19" && other.Unproven.Any(n => n.Contains("design code")), "another code is written, and said to be not proven");
        });

        yield return ("EDB edits (series 3): program options, one by one, as ETABS 23.2 kept them", () =>
        {
            var m = Open(Model());
            var edits = new EdbEdits(m);
            edits.SetOption("crosshairs", "yes");
            edits.SetOption("max-font", "9");
            edits.SetOption("contour-colour-1", "16711935");
            edits.SetOption("steel-code", "AISC 360-10");
            edits.SetOption("company", "Test Co");
            edits.SetOption("background-colour", "15790320");
            var back = Open(m.Write());
            var s1 = back.Section(1).Items!;
            Check(s1[29].Items![17].Number == 1 && s1[7].Items![14].Number == 9 && s1[11].Items![4].Items![0].Number == 16711935, "crosshairs on, font 9, magenta");
            Check(back.Section(8).All("SteelPreferences").Single().Field("Code")!.Text == "AISC 360-10" && s1[2].Field("Title1")!.Text == "Test Co", "the steel code and the company");
            Check(s1[8].Items![1].Bytes.Take(5).SequenceEqual(new byte[] { 0xF0, 0xF0, 0xF0, 0, 0xFF }), "the background Gray1Light, the rest of the block kept");
            new EdbEdits(back).SetOption("steel-code", "AISC 360-22");
            Check(Open(back.Write()).Section(8).All("SteelPreferences").Single().Field("Code")!.Text == "AISC 360-22", "a code no save showed is the name alone too");
            Refused(() => new EdbEdits(back).SetWallMesh("1", 2, 3), "a floor", "meshing a floor as a wall");
            Refused(() => new EdbEdits(back).SetConcreteSectionRebar("BM300x500", "beam-cover-top", 50), "not a concrete section", "a section without its concrete data");
            Refused(() => new EdbEdits(back).SetOption("units", "kN"), "the proven ones", "an option not proven");
        });

        yield return ("EDB edits (series 3): area, frame and joint assignments, area loads, a load set, a wall and an area spring", () =>
        {
            var m = Open(Model());
            var edits = new EdbEdits(m);
            edits.SetAreaOption("1", "floor-mesh", "none");
            edits.SetAreaOption("1", "insertion", "top");
            edits.SetAreaPier("1", "P1");
            edits.AddAreaTemperatureLoad("1", "Dead", 25);
            edits.AddAreaNonUniformLoad("1", "Live", 0, 5E-07, 0, 0.001);
            edits.AddUniformLoadSet("SET1", [("Dead", 0.0011), ("Live", 0.0022)]);
            edits.SetAreaLoadSet("1", "SET1");
            edits.SetColumnSplice("1", 1200);
            edits.SetMinimumStations("2", 5);
            edits.SetCardinalPoint("3", 8);
            edits.SetJointDiaphragm("1", "D1");
            edits.SetJointInFloorMesh("2", true);
            edits.AddWallProperty("WALL200", "Wall1", 200);
            edits.AddAreaSpring("ASP1", 0, 0, 0.015);
            var back = Open(m.Write());
            var a = List(back, 4, 2)[0];
            Check(a.Items![40].Number == -2 && a.Field("InsertionTop")!.Number == 1 && a.Field("Pier")!.Number == 1 && a.Field("LoadSet")!.Number == 1, "no auto mesh, top, pier P1, set 1");
            Check(a.Items[82].Items![0].Field("T")!.Double == 25 && a.Items[81].Items![0].Field("D")!.Double == 0.001 && a.Items[81].Items![0].Field("Dir")!.Number == 6, "a temperature and a non-uniform load");
            var set = back.Section(6).Items![1].Items![0];
            Check(set.Field("Name")!.Text == "SET1" && set.Field("NLoads")!.Number == 2 && set.Items![4].Items![1].Field("LoadPattern")!.Number == 2, "SET1 with Dead and Live");
            var frames = List(back, 4, 1);
            Check(frames[0].Field("ColumnSplice")!.Number == 3 && frames[0].Field("ColumnSpliceHeight")!.Double == 1200, "a splice at 1.2 m");
            Check(frames[1].Items![26].Number == 5 && frames[1].Field("StationBySpacing")!.Number == 0 && frames[1].Field("MinNumSta")!.Number == 5, "five stations");
            var offset = frames[2].Items![137];
            Check(frames[2].Field("CardinalPoint")!.Number == 8 && frames[2].Items[61].Number == 1 && offset.Class == "FrameOffset" && offset.Items![1].Number == 3 && offset.Items[8].Number == -1, "top centre, with the offset record naming frame 3");
            var joints = List(back, 4, 0);
            Check(BitConverter.ToInt64(joints[0].Items![28].Bytes) == 1 && joints[1].Items![48].Number == 1, "joint 1 on D1, joint 2 in the floor mesh");
            var wall = back.Section(2).Field("Shells")!.Items![^1];
            Check(wall.Field("Name")!.Text == "WALL200" && wall.Items![41].Double == 200 && wall.Field("BendingThickness")!.Double == 200, "WALL200");
            var spring = back.Section(2).Field("AreaSprings")!.Items![0];
            Check(spring.Field("Name")!.Text == "ASP1" && spring.Field("U3")!.Double == 0.015 && spring.Items![13].Double == 0.4, "ASP1");
            var more = new EdbEdits(back);
            more.AddPierLabel("P2");
            more.SetMaterialModalDamping("4000Psi", 0.05);
            var again = Open(back.Write());
            var piers = again.Section(8).Items![9].Items!;
            Check(piers.Count == 2 && piers[1].Field("Name")!.Text == "P2" && piers[1].Items![0].Text != piers[0].Items![0].Text, "P2 after P1, its own GUID");
            Check(again.Section(2).Field("Materials")!.Items![0].Field("Damping")!.Field("ModalRatio")!.Double == 0.05, "modal damping 0.05");
            Refused(() => new EdbEdits(again).AddPierLabel("P1"), "a second pier label named P1", "a pier name used already");
            Refused(() => new EdbEdits(again).SetAnalysisOption("dof", "XZ"), "run options", "options on a model without the run options record");
            // A wall that has a pier label takes another in the same field (R08 of the big test, 2026-12-05).
            new EdbEdits(Open(back.Write())).SetAreaPier("1", "P1");
            Refused(() => new EdbEdits(back).SetAreaOption("1", "floor-mesh", "fine"), "default or none", "a mesh option not proven");
            var second = new EdbEdits(back);
            second.AddAreaTemperatureLoad("1", "Dead", 5);
            Check(!second.Unproven.Any(u => u.Contains("second temperature load")), "a second temperature load is ETABS's own AS1a (2026-12-23)");
            Refused(() => new EdbEdits(back).SetCardinalPoint("3", 10), "has an insertion offset already", "a second offset");
            Refused(() => new EdbEdits(back).AddWallProperty("W2", "SLAB200", 200), "not a wall of one thickness", "a slab as the wall's model");
        });

        yield return ("EDB edits (series 3): grid lines moved and added, a response spectrum case, Ritz modes", () =>
        {
            var m = Open(Model());
            Value Guide(string name, double at)
            {
                var g = Rec("Guide", 2);
                Txt(g.Items![0], name); Txt(g.Items[1], G()); g.Items[2].Bytes = new byte[72]; BitConverter.GetBytes(at).CopyTo(g.Items[2].Bytes, 8);
                return g;
            }
            var grid = Rec("GridSystem", 2);
            Txt(grid.Items![0], "G1"); Txt(grid.Items[2], G());
            grid.Items[7].Items = [Guide("A", 0), Guide("B", 6000), Guide("C", 12000)]; grid.Items[4].Number = 3;
            grid.Items[8].Items = [Guide("1", 0), Guide("2", 6000)]; grid.Items[5].Number = 2;
            m.Section(1).Items![35].Items = [grid];
            var function = Rec("Function", 13);
            Txt(function.Field("Guid")!, G()); Txt(function.Field("Name")!, "RSASCE");
            m.Section(6).Items![9].Items = [Rec("Function", 13), function];
            Txt(m.Section(6).Items![9].Items![0].Field("Name")!, "RampTH");
            var rsx = Case("RSX", 8, 1, 3);
            rsx.Field("NLoads")!.Number = 1; rsx.Items![18].Items![0].Items![5].Number = 1;
            List(m, 6, 3).Add(rsx);
            var edits = new EdbEdits(m);
            edits.SetGridOrdinate("B", 6500);
            edits.AddGridLine("D", "C", 18000);
            edits.AddResponseSpectrumCase("RSA", "RSX", "RSASCE");
            edits.SetModalRitz("Modal", "Dead");
            var back = Open(m.Write());
            var g1 = back.Section(1).Items![35].Items![0].Items!;
            var x = g1[7].Items!;
            Check(BitConverter.ToDouble(x[1].Items![2].Bytes, 8) == 6500 && x.Count == 4 && g1[4].Number == 4, "B at 6.5 m, four X lines counted");
            Check(x[3].Field("Name")!.Text == "D" && BitConverter.ToDouble(x[3].Items![2].Bytes, 8) == 18000 && x[3].Items[1].Text != x[2].Items[1].Text, "D at 18 m with its own GUID");
            var cases = List(back, 6, 3);
            var rsa = cases[^1];
            Check(rsa.Items![0].Text == "RSA" && rsa.Items[18].Items![0].Items![5].Number == 2 && rsa.Field("CaseIndex")!.Number == 4 && rsa.Field("RunState")!.Number == 0, "RSA on the second function, case index 4");
            var modal = cases.First(c => c.Items![0].Text == "Modal");
            var load = modal.Items![18].Items![0];
            Check(modal.Field("Type")!.Number == 7 && modal.Field("NLoads")!.Number == 1 && load.Field("LoadName")!.Number == 1 && load.Field("TargetMassRatio")!.Double == 99, "Ritz on Dead to 99 %");
            Refused(() => new EdbEdits(back).AddGridLine("D", "A", 24000), "a second grid line D", "a grid name used already");
            Refused(() => new EdbEdits(back).SetModalRitz("Modal", "Dead"), "not an eigen modal case", "Ritz twice");
            Refused(() => new EdbEdits(back).AddResponseSpectrumCase("RS2", "Dead", "RSASCE"), "not a response spectrum case", "a static case as the model");
            Refused(() => new EdbEdits(back).SetWallCreepRebarRatio("1", 0.004), "a floor", "a creep ratio on a floor");
        });

        yield return ("EDB edits (series 3): a column added by coordinates, beside a column like it", () =>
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
            var back = Open(m.Write());

            var name = new EdbEdits(back).AddColumn(18000, 6000, 3000, 6000, "COL400");
            var again = Open(back.Write());
            var points = List(again, 3, 0);
            Check(name == "9" && points.Count == 8 && points[7].Items![1].Text == "8" && points[7].Field("Y")!.Double == 6000 && points[7].Field("Selected")!.Number == 1, "frame 9 at a new plan point 8, selected");
            var bays = List(again, 3, 1);
            Check(bays.Count == 2 && bays[1].Items![1].Text == "C2" && bays[1].Items[4].Number == 8 && bays[1].Items[5].Number == 8 && bays[1].Field("Selected")!.Number == 1, "column bay C2 at point 8");
            var joints = List(again, 4, 0);
            Check(joints.Count == 11 && joints[9].Items![0].Text == "10" && joints[9].Items[2].Number == 2 && joints[10].Items![0].Text == "11" && joints[10].Items[2].Number == 1, "joints 10 on Story1 and 11 on Story2");
            Check(Connected(joints[9]) == ("2", "9") && Connected(joints[10]) == ("2", "9") && joints[10].Items[9].Double == 6000, "both joints list frame 9");
            var added = List(again, 4, 1)[^1].Items!;
            Check(added[2].Number == 2 && added[3].Number == 1 && Numbers(added[5]) == "10 11" && added[20].Double == 3000 && added[21].Number == 1, "bay 2, Story2, joints 10 and 11, 3 m, COL400");
            Check(added[6].Items![8].Items![0].Double == 1 && added[6].Items[9].Items![1].Double == 1 && added[127].Items![0].Number == 1, "the curve's end flags and field 127");
            var addedMesh = added[150].Items![11].Items![3].Items!;
            Check(addedMesh[33].Double == 31.75 && addedMesh[74].Number == 1 && addedMesh[95].Number == 1 && addedMesh[94].Number == 0, "the auto mesh values of a column made by coordinates");
            Refused(() => new EdbEdits(again).AddColumn(18000, 6000, 3000, 6000, "COL400"), "which is there already", "a second column at the same point");
            Refused(() => new EdbEdits(again).AddColumn(24000, 0, 6000, 3000, "COL400"), "does not go up", "a column drawn downwards"); // one over several stories is written since F01 and F04 (2026-12-31)
        });

        yield return ("EDB edits (series 3): a wall panel and an opening added by coordinates", () =>
        {
            var m = Open(Model());
            var joints = List(m, 4, 0);
            joints[6] = Joint("7", 1, 3, 0, 0, 0, [(2, 8)], true);
            joints.Add(Joint("8", 2, 3, 6000, 0, 0, [(2, 9)], true));
            joints.Add(Joint("9", 3, 2, 12000, 0, 3000, [(2, 3)], false));
            var slab = List(m, 4, 2)[0];
            var inner = new Value { Kind = Kind.GuidRecord, Class = "19f8b16d-8238-4c68-9c16-2ab5e4ecb4e3", Format = 1, Items = Fields(Layouts.Of("G_19f8b16d_8238_4c68_9c16_2ab5e4ecb4e3", 1, Version)!) };
            inner.Items![3].Number = 5;
            var outer = new Value { Kind = Kind.GuidRecord, Class = "45fd7830-79d6-4613-8ba5-bbc84ba41b9b", Format = 1, Items = Fields(Layouts.Of("G_45fd7830_79d6_4613_8ba5_bbc84ba41b9b", 1, Version)!) };
            outer.Items![3] = inner;
            var at = slab.Items!.IndexOf(slab.Field("SlabDesign")!);
            slab.Items[at] = new Value { Kind = Kind.GuidRecord, Name = "SlabDesign", Class = outer.Class, Format = 1, Items = outer.Items };
            slab.Items[64].Items = Ints(Kind.Byte, 0);
            slab.Items[20] = new Value { Kind = Kind.Table, Rows = 3, Columns = 3, Items = Doubles(1, 0, 0, 0, 1, 0, 0, 0, 1) };
            var back = Open(m.Write());

            var edits = new EdbEdits(back);
            var wall = edits.AddWall(["7", "8", "2", "1"], "Wall1");
            var opening = edits.AddOpening([(2000, 2000), (4000, 2000), (4000, 4000), (2000, 4000)], 3000);
            var again = Open(back.Write());
            var shells = List(again, 4, 2);
            var w = shells[1].Items!;
            Check(wall == "2" && w[1].Text == "2" && w[11].Number == 1 && w[12].Number == 1 && w[3].Number == 2 && w[27].Number == 2 && w[29].Number == 2, "wall 2, a wall on Story1 in Wall1");
            Check(Numbers(w[6]) == "7 8 2 1" && w[22].Double == 18000000 && w[23].Double == 18000 && w[24].Double == 3000 && w[25].Double == 0 && w[26].Double == 67500000000000, "its joints, 6 x 3 m, centred at (3, 0) m");
            Check(Numbers(w[20]) == "1 0 0 0 0 -1 0 1 0" && w[7].Items![1].Items![6].Items![1].Double == 3000, "axis 1 along X, 2 up; the second edge going up");
            Check(w[68].Class is null && w[79].Items is null && shells[1].Field("SlabDesign")!.Items![3].Items![3].Number == 1 && shells[1].Field("SlabDesign")!.Items![3].Items![5].Double == 25.4, "no modifiers or loads, the slab design defaults");
            var wallBay = List(again, 3, 6)[0].Items!;
            Check(wallBay[1].Text == "W1" && Numbers(wallBay[5]) == "1 2 2 1" && Numbers(wallBay[6]) == "1 1 0 0", "bay W1 over plan points 1 and 2");
            var j = List(again, 4, 0);
            Check(Connected(j[6]) == ("2 3", "8 2") && j[6].Items![20].Items![2].Number == 1, "base joint 7 lists the wall");
            var o = shells[2].Items!;
            Check(opening == "3" && o[17].Number == 1 && o[12].Number == 4 && o[27].Number == 0 && shells[2].Field("SlabDesign")!.Class == RecordReader.NothingObject && o[64].Items![0].Number == 1, "opening 3 with no property and no slab design");
            Check(Math.Abs(o[22].Double - 4000000) < 1e-6 && j.Count == 13 && j[12].Items![0].Text == "13" && Connected(j[12]) == ("3", "3"), "2 x 2 m, four new joints 10 to 13 listing area 3");
            var points = List(again, 3, 0);
            Check(points.Count == 10 && points[6].Items![1].Text == "7" && points[6].Field("Selected")!.Number == 1 && List(again, 3, 8)[0].Items![1].Text == "A1", "plan points 7 to 10 and bay A1");
            Refused(() => new EdbEdits(again).AddWall(["7", "8", "1", "2"], "Wall1"), "not in one plane", "corners in another order");
            Refused(() => new EdbEdits(again).AddOpening([(2000, 2000), (4000, 2000), (4000, 4000), (2000, 4000)], 3000), "which is there already", "an opening on plan points used already");
            // Reverse Wall Local 3 Axis, as ETABS 23.2 saved G03 (2026-12-14): W1 becomes W2, corners swapped in pairs.
            Check(new EdbEdits(again).ReverseWall("2") == "W2", "the reversed wall's bay is W2");
            var rev = Open(again.Write());
            var rw = List(rev, 4, 2)[1].Items!;
            var ax = rw[20].Items!.Select(v => v.Double).ToArray();
            Check(Numbers(rw[6]) == "8 7 1 2" && ax[0] == -1 && ax[5] == 1 && ax[7] == 1 && double.IsNegative(ax[8]) && !double.IsNegative(ax[6]), "joints 8 7 1 2, axes -1 0 0 0 0 1 0 1 -0 as G03: " + string.Join(" ", ax));
            var rb = List(rev, 3, 6);
            Check(rb.Count == 1 && rb[0].Items![1].Text == "W2" && Numbers(rb[0].Items![5]) == "2 1 1 2" && Numbers(rb[0].Items![6]) == "1 1 0 0" && rw[2].Number == 1, "bay W2 over plan points 2 and 1");
            Refused(() => new EdbEdits(rev).ReverseWall("3"), "not a wall", "an opening reversed");
        });

        yield return ("EDB edits (series 3): a beam's moment release, end offsets, mesh segments and open structure wind", () =>
        {
            var m = Open(Model());
            var beam = List(m, 4, 1)[1];
            var mesh = Rec("S_FrameAutoMesh", 1);
            mesh.Items![0].Number = 1; mesh.Items[5].Number = 2;
            var at = beam.Items!.IndexOf(beam.Field("AutoMesh")!);
            beam.Items[at] = new Value { Kind = Kind.Record, Name = "AutoMesh", Class = mesh.Class, Format = mesh.Format, Items = mesh.Items };
            var wind = Rec("WindOverwrite", 1);
            wind.Items![0].Number = 1; wind.Items[4].Number = 1; Dbl(wind.Items[5], 1);
            at = beam.Items.IndexOf(beam.Field("Wind")!);
            beam.Items[at] = new Value { Kind = Kind.Record, Name = "Wind", Class = wind.Class, Format = wind.Format, Items = wind.Items };
            beam.Field("AutoOffset")!.Number = 1;
            var back = Open(m.Write());

            var edits = new EdbEdits(back);
            edits.SetFrameMomentRelease("1", "i");
            edits.SetFrameMomentRelease("2", "both");
            edits.SetEndOffsets("2", 200, 200, 0.5);
            edits.SetFrameMeshSegments("2", 4);
            edits.SetOpenStructureWind("2", 10, 1.6);
            var again = Open(back.Write());
            var frames = List(again, 4, 1);
            Check(BitConverter.ToInt64(frames[0].Items![64].Items![2].Bytes) == 1L << 32 && BitConverter.ToInt64(frames[1].Items![64].Items![2].Bytes) == 3L << 32, "M3 released at I on beam 1, at both ends on beam 2");
            var f = frames[1].Items!;
            var auto = f.IndexOf(frames[1].Field("AutoOffset")!);
            var bytes = f.Skip(auto + 1).Take(24).Select(v => (byte)v.Number).ToArray();
            Check(frames[1].Field("AutoOffset")!.Number == 0 && BitConverter.ToDouble(bytes, 0) == 200.0 / 6000 && BitConverter.ToDouble(bytes, 8) == 200.0 / 6000 && BitConverter.ToDouble(bytes, 16) == 0.5, "0.2 m offsets as parts of 6 m, factor 0.5");
            var m2 = frames[1].Field("AutoMesh")!.Items!;
            Check(m2[3].Number == 1 && m2[5].Number == 4, "at least 4 segments");
            var w = frames[1].Field("Wind")!.Items!;
            var block = w[1].Bytes.Concat(BitConverter.GetBytes((int)w[2].Number)).Append((byte)w[3].Number).ToArray();
            Check(BitConverter.ToDouble(block, 5) == 10 && w[4].Number == 0 && w[5].Double == 1.6, "ice 10 mm and the user's coefficient 1.6");
            Refused(() => new EdbEdits(again).SetFrameMomentRelease("2", "i"), "has releases already", "a second release");
            Refused(() => new EdbEdits(again).SetEndOffsets("3", 4000, 3000, 0.5), "on a frame 6000 long", "offsets longer than the beam");
            Refused(() => new EdbEdits(again).SetFrameMeshSegments("3", 4), "auto mesh record", "a frame without its auto mesh record");
            Refused(() => new EdbEdits(again).SetOpenStructureWind("3", 10, 1.6), "open structure wind record", "a frame without its wind record");
        });

        yield return ("EDB edits (series 3): a joint's panel zone from the column", () =>
        {
            var m = Open(Model());
            var zone = Rec("PanelZoneProperty", 7);
            var z = zone.Items!;
            z[0].Number = 1; Txt(z[1], "PZone1"); z[3].Number = 1; z[4].Number = 1; z[6].Number = 3; z[9].Number = 2; Txt(zone.Field("Guid")!, G());
            m.Section(2).Field("PanelZones")!.Items = [zone];
            var back = Open(m.Write());
            var name = new EdbEdits(back).AddPanelZone("2");
            var again = Open(back.Write());
            var zones = again.Section(2).Field("PanelZones")!.Items!;
            Check(name == "PZone2" && zones.Count == 2 && zones[1].Field("Name")!.Text == "PZone2" && zones[1].Field("Guid")!.Text != zones[0].Field("Guid")!.Text, "PZone2 with its own GUID");
            Check(List(again, 4, 0)[1].Items![39].Number == 2, "joint 2 names panel zone 2");
            Refused(() => new EdbEdits(again).AddPanelZone("2"), "has a panel zone already", "a second panel zone on a joint");
            // The file's last property is a spring one: the joint's own still takes the column's (2027-01-02).
            z[9].Number = 3; z[26].Number = 3;
            var spring = Open(m.Write());
            new EdbEdits(spring).AddPanelZone("2");
            var own = spring.Section(2).Field("PanelZones")!.Items![1].Items!;
            Check(own[9].Number == 2 && own[26].Number == 1, "a panel zone property beside one with other options");
        });

        yield return ("EDB edits (series 3): a concrete's stress-strain curve of the user's", () =>
        {
            var m = Open(Model());
            var material = m.Section(2).Field("Materials")!.Items![0];
            Value Put(string field, Value record)
            {
                var at = material.Items!.IndexOf(material.Field(field)!);
                return material.Items[at] = new Value { Kind = Kind.Record, Name = field, Class = record.Class, Format = record.Format, Items = record.Items };
            }
            var concrete = Rec("MaterialPropertyConcrete", 11);
            Dbl(concrete.Field("Fc")!, 40); concrete.Field("SSCurveType")!.Number = 2;
            Put("Concrete", concrete);
            Put("SSCurve2", Rec("StressStrainCurve", 7));
            var back = Open(m.Write());
            new EdbEdits(back).SetUserStressStrain("4000Psi", [(-0.0035, -40), (0, 0), (0.0001, 3)]);
            var again = Open(back.Write());
            var mat = again.Section(2).Field("Materials")!.Items![0];
            var curve = mat.Field("SSCurve2")!;
            var e = 24855.578060051776;
            Check(mat.Field("Concrete")!.Field("SSCurveType")!.Number == 0 && curve.Field("Name")!.Text == "SSC1" && curve.Items![2].Number == 3 && Numbers(curve.Items[3]) == "-5 1 5", "a user curve SSC1 of three points named -5, 1, 5");
            Check(curve.Field("Strain")!.Items![0].Double == -0.0035 * e / 40 && curve.Field("Stress")!.Items![2].Double == 3.0 / 40, "kept as parts of the strain at f'c and of f'c");
            Refused(() => new EdbEdits(again).SetUserStressStrain("4000Psi", [(-0.002, -30), (-0.0035, -40), (0, 0)]), "at most one point", "two points in compression");
        });

        yield return ("EDB edits (series 3): a general pier section", () =>
        {
            var m = Open(Model());
            m.Section(2).Field("Materials")!.Items![0].Field("Type")!.Number = 2;
            var t = m.Section(1).Items![44];
            t.Rows = 3; t.Columns = 1; t.Items = Ints(Kind.Int32, 0, 1, 0);
            var back = Open(m.Write());
            new EdbEdits(back).AddPierSection("PS1", "4000Psi");
            var again = Open(back.Write());
            var ps = again.Section(2).Field("PierSections")!.Items![0];
            Check(ps.Field("Name")!.Text == "PS1" && ps.Items![3].Number == 1 && ps.Items[5].Number == 1, "PS1 of material 1");
            Check(ps.Field("WallLegs")!.Items![2].Number == 3 && ps.Field("WallDesigner")!.Items![8].Number == 1, "one wall leg, the designer's flag");
            var table = again.Section(1).Items![44];
            Check(table.Columns == 1 && Numbers(table) == "0 1 0", "item 44, a column for each pier label, as it was");
            Refused(() => new EdbEdits(again).AddPierSection("PS1", "4000Psi"), "a second pier section named PS1", "a name used already");
        });

        yield return ("EDB edits (series 3): a time history function of the user's", () =>
        {
            var m = Open(Model());
            var ramp = Rec("Function", 13);
            Txt(ramp.Field("Guid")!, G()); Txt(ramp.Field("Name")!, "RampTH"); ramp.Field("FuncType")!.Number = 2; ramp.Field("NPoints")!.Number = 2;
            ramp.Items![161].Items = new[] { (0.0, 0.0), (1.0, 1.0) }.Select(p => { var pair = Rec("TimeValuePair", 2); Dbl(pair.Field("Time")!, p.Item1); Dbl(pair.Field("Value")!, p.Item2); return pair; }).ToList();
            m.Section(6).Items![9].Items = [ramp];
            var back = Open(m.Write());
            new EdbEdits(back).AddTimeHistoryFunction("TH1", [(0, 0), (1, 1), (2, 0), (3, 0.5)]);
            var again = Open(back.Write());
            var functions = again.Section(6).Items![9].Items!;
            var th = functions[1];
            Check(th.Field("Name")!.Text == "TH1" && th.Field("NPoints")!.Number == 4 && th.Items![161].Items![3].Field("Value")!.Double == 0.5, "TH1 of four points");
            Check(functions.All(f => f.Items![10].Number == 10 && BitConverter.ToInt64(f.Items[5].Bytes) == 2), "fields 5 and 10 filled on both time histories");
            Refused(() => new EdbEdits(again).AddTimeHistoryFunction("TH2", [(1, 0), (0, 1)]), "times not rising", "times going back");
        });

        yield return ("EDB edits (series 3): an automatic seismic and wind load copied from another pattern, with the code changed", () =>
        {
            // 168b to 169b and 170b to 171b of series 3 (ETABS 23.2, 2026-12-04): only the record and the pattern's number of it.
            var m = Open(Model());
            Value pattern(string name, int type, int seismic, int wind)
            {
                var p = Rec("LoadPattern", 4);
                Txt(p.Field("Name")!, name); Txt(p.Field("Guid")!, G()); p.Field("Type")!.Number = type;
                p.Field("AutoSeismic")!.Number = seismic; p.Field("AutoWind")!.Number = wind;
                return p;
            }
            var patterns = m.Section(6).Items![0].Items!;
            patterns.AddRange([pattern("EQX", 5, 1, 0), pattern("EQY", 5, 0, 0), pattern("WX", 6, 0, 1), pattern("WY", 6, 0, 0)]);
            var eqx = Rec("AutoSeismicLoad", 10); Txt(eqx.Field("Guid")!, G()); eqx.Field("Code")!.Number = 18; eqx.Field("LoadPattern")!.Number = patterns.Count - 3; Dbl(eqx.Field("R")!, 8);
            var wx = Rec("AutoWindLoad", 11); Txt(wx.Field("Guid")!, G()); wx.Field("Code")!.Number = 18; wx.Field("LoadPattern")!.Number = patterns.Count - 1;
            m.Section(6).Items![6].Items = [eqx];
            m.Section(6).Items![7].Items = [wx];
            var back = Open(m.Write());
            var edits = new EdbEdits(back);
            edits.SetAutoLateralLoad("EQY", false, "Eurocode 8 2004", "EQX");
            edits.SetAutoLateralLoad("WY", true, "Eurocode 1 2005", "WX");
            var again = Open(back.Write());
            var seismic = again.Section(6).Items![6].Items!;
            var all = again.Section(6).Items![0].Items!;
            Check(seismic.Count == 2 && seismic[1].Field("Code")!.Number == 15 && seismic[1].Field("LoadPattern")!.Number == all.Count - 2 && seismic[1].Field("R")!.Double == 8
                && seismic[1].Field("Guid")!.Text != seismic[0].Field("Guid")!.Text, "EQY: Eurocode 8 2004 with EQX's settings, a new GUID");
            Check(all[^3].Field("AutoSeismic")!.Number == 2 && all[^1].Field("AutoWind")!.Number == 2, "the patterns point at their records");
            Check(again.Section(6).Items![7].Items![1].Field("Code")!.Number == 16, "WY: Eurocode 1 2005");
            Refused(() => new EdbEdits(again).SetAutoLateralLoad("EQY", false, "ASCE 7-10", "EQX"), "a second automatic load", "a pattern that has one already");
            Refused(() => new EdbEdits(again).SetAutoLateralLoad("Dead", false, "ASCE 7-10", "EQX"), "not a seismic pattern", "a dead pattern");
            Refused(() => new EdbEdits(again).SetAutoLateralLoad("EQY", false, "UBC 97", "EQX"), "only ASCE 7-10", "a code no capture has shown");
        });

        yield return ("EDB edits (series 4): the first seismic pattern in a model and its first automatic seismic load, from the program's defaults", () =>
        {
            // 400 to 402 and 405 to 407 of series 4 (ETABS 23.2, 2026-12-04): the pattern is LL2's records with the type set,
            // and the automatic load is the record the program makes with every default, its base the model's own.
            var m = Open(Model());
            var edits = new EdbEdits(m);
            edits.AddLoadPattern("LL2", 3);
            edits.AddLoadPattern("EQX", 5);
            edits.SetAutoLateralLoad("EQX", false, "ASCE 7-10", "-");
            var back = Open(m.Write());
            var eqx = List(back, 6, 0)[^1];
            var c = List(back, 6, 3)[^1];
            Check(eqx.Field("Type")!.Number == 5 && eqx.Field("AutoSeismic")!.Number == 1 && c.Items![0].Text == "EQX" && (c.Items[46].Field("CaseKind")?.Number ?? 5) == 5 && c.Field("RunState")!.Number == 0, "EQX: seismic, its case of seismic kind, never run");
            var auto = back.Section(6).Items![6].Items!.Single();
            var stories = back.Section(1).All("Story").Count();
            Check(auto.Field("Code")!.Number == 18 && auto.Field("LoadPattern")!.Number == List(back, 6, 0).Count && auto.Items![20].Number == 1 && auto.Items[22].Number == stories
                && auto.Items[17].Double == 0.035 && auto.Field("ZipCode")!.Text == "94704" && auto.Items[221].Class == "UserLateralLoadSet", "ASCE 7-10 with the program's defaults, top story to the base");
            Refused(() => new EdbEdits(back).SetAutoLateralLoad("LL2", true, "ASCE 7-10", "-"), "not a wind pattern", "a live pattern");
            // The first wind load (403 to 404 of series 4): the program's default record, top story to the base, with one
            // empty exposure set that ETABS fills when it analyses (PC check 2026-12-05).
            var e2 = new EdbEdits(back);
            e2.AddLoadPattern("WX", 6);
            e2.SetAutoLateralLoad("WX", true, "ASCE 7-10", "-");
            var w = Open(back.Write());
            var wind = w.Section(6).Items![7].Items!.Single();
            var set = wind.Items![27].Items![1].Items!.Single();
            Check(wind.Field("Code")!.Number == 18 && wind.Items[11].Number == 1 && wind.Items[13].Number == stories && wind.Field("WindSpeed")!.Double == 85
                && w.Section(6).Items![0].Items![^1].Field("AutoWind")!.Number == 1, "WX: ASCE 7-10 defaults, top story to the base");
            Check(wind.Items[27].Field("NSets")!.Number == 1 && set.Field("NPoints")!.Number == 0 && set.Items![5].Items is null, "one exposure set, left for ETABS to fill");
        });

        yield return ("EDB edits: a seismic or wind pattern in a model with only the program's own Dead and Live is the one made from LL2", () =>
        {
            // 00-base has only the program's Dead and Live (every-command test on the small sample, 2026-12-06: "nothing to
            // copy for a load pattern of type 5"). Made from Live it must be the same records as made from LL2 (08 of the
            // series, itself Live's copy), which 401 and 403 of series 4 proved: the GUIDs, its place and its case's place aside.
            foreach (var type in new[] { 5, 6 })
            {
                var direct = Open(Model());
                new EdbEdits(direct).AddLoadPattern("EQX", type);
                var chain = Open(Model());
                var e = new EdbEdits(chain);
                e.AddLoadPattern("LL2", 3);
                e.AddLoadPattern("EQX", type);
                string Dump(Value v) => v.Name is "Guid" or "LoadName" or "CaseIndex" ? "" : $"{v.Kind}:{v.Number}:{Convert.ToHexString(v.Bytes)}[{string.Join(",", (v.Items ?? []).Select(Dump))}]";
                var a = Open(direct.Write()); var b = Open(chain.Write());
                Check(Dump(List(a, 6, 0)[^1]) == Dump(List(b, 6, 0)[^1]), $"type {type}: the pattern differs from the one made from LL2");
                Check(Dump(List(a, 6, 3)[^1]) == Dump(List(b, 6, 3)[^1]), $"type {type}: its case differs from the one made from LL2");
                Check(List(a, 6, 0)[^1].Field("Type")!.Number == type && List(a, 6, 3)[^1].Items![18].Items![0].Field("LoadName")!.Number == List(a, 6, 0).Count, $"type {type}: type and the case's pattern");
            }
        });

        yield return ("EDB edits (series 4): a staged construction case goes after the first case and the others move down", () =>
        {
            // 410 to 411 of series 4 (ETABS 23.2, 2026-12-05 check): SC1 with Stage1 adding group All went right after Dead;
            // the cases after it moved down one place, and the cases there were marked to run.
            var m = Open(Model());
            var edits = new EdbEdits(m);
            edits.AddLoadPattern("LL2", 3);
            edits.AddLoadPattern("LL3", 3);
            // A linear case of the program keeps one control displacement record (Dead and Live of 410).
            foreach (var c in List(m, 6, 3)) c.Items![20].Items = [Rec("ControlDisplacement", 1)];
            var back = Open(m.Write());
            var before = List(back, 6, 3).Select(c => c.Items![0].Text).ToList();
            new EdbEdits(back).AddStagedConstructionCase("SC1", "Stage1");
            var again = Open(back.Write());
            var cases = List(again, 6, 3);
            Check(cases.Select(c => c.Items![0].Text).SequenceEqual(before.Take(1).Append("SC1").Concat(before.Skip(1))), "SC1 right after the first case");
            Check(cases.Select((c, i) => c.Field("CaseIndex")!.Number == i).All(b => b), "every case's index is its place");
            var sc1 = cases[1];
            var stage = sc1.Items![20].Items![0].Items![5].Items!.Single();
            Check(sc1.Field("Type")!.Number == 3 && sc1.Field("NLoads")!.Number == 0 && sc1.Items[18].Items is null && sc1.Field("RunState")!.Number == 0
                && sc1.Items[20].Items![0].Field("NStages")!.Number == 1, "SC1: staged construction, no loads, one stage, not run");
            Check(stage.Field("Name")!.Text == "Stage1" && stage.Field("NOperations")!.Number == 1 && stage.Items![5].Items![0].Number == 1 && stage.Items[7].Items![0].Number == 1
                && stage.Items[11].Items![0].Double == 1, "Stage1 adds group All");
            Check(cases.Where(c => c != sc1).All(c => c.Field("RunState")!.Number != 0), "the other cases marked to run");
            Refused(() => new EdbEdits(again).AddStagedConstructionCase("SC2", "Stage1"), "only linear static, modal and response spectrum", "a second staged case");
            Refused(() => new EdbEdits(again).AddStagedConstructionCase("SC1", "Stage1"), "a second load case named SC1", "a name used already");
        });

        yield return ("EDB edits (series 4): an Other material with the program's defaults", () =>
        {
            // 412 to 413 of series 4 (PropMaterial.AddMaterial, type Other): OTHER1's records with a new name and GUIDs,
            // the API's note, white, no grade, the default isotropic values and an empty stress-strain curve.
            var m = Open(Model());
            var materials = m.Section(2).Field("Materials")!.Items!;
            Refused(() => new EdbEdits(m).AddOtherMaterial("OTHER2", ""), "nothing to copy for an Other material", "a model with no Other material");
            var other = Open(m.Write()).Section(2).Field("Materials")!.Items![0];
            Txt(other.Field("Name")!, "OTHER1"); other.Field("Type")!.Number = 3; other.Field("Color")!.Number = 255;
            var ot = other.Field("Temperatures")!.Items![0];
            ot.Field("U")!.Items = Doubles(0.3, 0.3, 0.3); ot.Field("A")!.Items = Doubles(1E-05, 1E-05, 1E-05);
            materials.Add(other);
            var back = Open(m.Write());
            new EdbEdits(back).AddOtherMaterial("OTHER2", "");
            var again = Open(back.Write());
            var o2 = again.Section(2).Field("Materials")!.Items![^1];
            var t = o2.Field("Temperatures")!.Items![0];
            Check(o2.Field("Name")!.Text == "OTHER2" && o2.Field("Type")!.Number == 3 && o2.Field("Color")!.Number == 16777215 && o2.Field("Grade")!.Text == "~NothingString~"
                && o2.Field("Notes")!.Text.StartsWith("   added ") && o2.Field("Guid")!.Text != other.Field("Guid")!.Text, "OTHER2: Other, white, no grade, the API's note, a new GUID");
            Check(t.Field("E")!.Items![0].Double == 24821.12840225681 && t.Field("U")!.Items![0].Double == 0.2 && o2.Field("WeightPerVolume")!.Double == 2.356312161497902E-05, "the program's default E, U and weight");
            Refused(() => new EdbEdits(again).AddOtherMaterial("OTHER3", materials[0].Field("Name")!.Text), "not an Other material", "a concrete material to copy");
        });

        yield return ("EDB edits (I03, I04 of batch I): sine, user periodic and UBC 97 functions and a user spectrum as ETABS 23.2 saved them", () =>
        {
            var m = Open(Model());
            Value User(string name, int type, double damp)
            {
                var f = Rec("Function", 13);
                Txt(f.Field("Guid")!, G()); Txt(f.Field("Name")!, name); f.Field("FuncType")!.Number = type; f.Items![4].Number = 1; f.Field("NPoints")!.Number = 2;
                Dbl(f.Field("DampRatio")!, damp);
                f.Items[161].Items = new[] { (0.0, 1.0), (1.0, 1.0) }.Select(p => { var pair = Rec("TimeValuePair", 2); Dbl(pair.Field("Time")!, p.Item1); Dbl(pair.Field("Value")!, p.Item2); return pair; }).ToList();
                return f;
            }
            m.Section(6).Items![9].Items = [User("UnifTH", 2, 0), User("UnifRS", 1, 0.05)];
            var back = Open(m.Write());
            var edits = new EdbEdits(back);
            edits.SetCodedFunction("CPM-SINE", "Functions - Time History - Sine", new Dictionary<string, string> { ["Period"] = "1", ["StepsPerCyc"] = "8", ["NumCycles"] = "2", ["Amplitude"] = "1" });
            edits.SetCodedFunction("CPM-PER", "Functions - Time History - User Periodic", new Dictionary<string, string> { ["NumCycles"] = "3" }, [(0, 0), (0.5, 1), (1, 0)]);
            edits.SetCodedFunction("CPM-UBC", "Functions - Response Spectrum - UBC 97", new Dictionary<string, string> { ["Ca"] = "0.4", ["Cv"] = "0.5", ["DampRatio"] = "0.05" });
            edits.SetUserFunction("CPM-RS", 1, [(0, 0.2), (1, 0.3), (2, 0.1)], 0.04);
            var again = Open(back.Write());
            var f = again.Section(6).Items![9].Items!;
            byte[] RunOf(Value r, int a, int b) => r.Items!.Skip(a).Take(b - a + 1).SelectMany(x => x.Kind == RecordLayouts.Kind.Int32 ? BitConverter.GetBytes((int)x.Number) : x.Kind == RecordLayouts.Kind.Byte ? [(byte)x.Number] : x.Kind == RecordLayouts.Kind.Text ? [0] : x.Bytes).ToArray();
            var sine = RunOf(f[2], 113, 159);
            Check(f[2].Items![4].Number == 2 && BitConverter.ToDouble(sine, 241) == 1 && BitConverter.ToInt32(sine, 249) == 8 && BitConverter.ToInt32(sine, 253) == 2 && BitConverter.ToDouble(sine, 257) == 1 && f[2].Items[161].Items is null,
                "sine: code 2, period, steps, cycles and amplitude at I03's places, no points");
            Check(f[3].Items![4].Number == 7 && BitConverter.ToInt32(RunOf(f[3], 113, 159), 361) == 3 && f[3].Field("NPoints")!.Number == 3, "user periodic: code 7, 3 cycles, its points");
            var ubc = RunOf(f[4], 12, 14);
            Check(f[4].Items![4].Number == 3 && BitConverter.ToDouble(ubc, 2) == 0.4 && BitConverter.ToDouble(ubc, 10) == 0.5, "UBC 97: code 3, Ca and Cv at I04's places");
            Check(f[5].Items![4].Number == 1 && f[5].Field("DampRatio")!.Double == 0.04 && f[5].Field("NPoints")!.Number == 3, "the user spectrum, its damping and points");
            Refused(() => new EdbEdits(again).SetCodedFunction("CPM-SAW", "Functions - Time History - Sawtooth", new Dictionary<string, string>()), "has no Period", "a sawtooth without its values");
            edits.SetUserFunction("CPM-UBC", 1, [(0, 0.2), (1, 0.3)], 0.05, replace: true);
            Check(EtabsFunctionRecords.Shaped(back.Section(6).Items![9].Items![4]) is null && EdbEdits.PointsOf(back.Section(6).Items![9].Items![4]).Count == 2, "a code's spectrum given points is a user function");
            Refused(() => new EdbEdits(again).SetUserFunction("CPM-RS", 1, [(0, 1), (1, 1)]), "a second function named CPM-RS", "a name used already");
        });

        yield return ("EDB edits (series 3): a Eurocode 8 response spectrum function copied from a user one", () =>
        {
            // 172 to 173 of series 3 (ETABS 23.2, 2026-12-04): the user function's record with the code number and no points.
            var m = Open(Model());
            var rs1 = Rec("Function", 13);
            Txt(rs1.Field("Guid")!, G()); Txt(rs1.Field("Name")!, "RS1"); rs1.Field("FuncType")!.Number = 1; rs1.Items![4].Number = 1; rs1.Field("NPoints")!.Number = 2;
            Dbl(rs1.Field("DampRatio")!, 0.05);
            rs1.Items[161].Items = new[] { (0.0, 0.1), (1.0, 0.2) }.Select(p => { var pair = Rec("TimeValuePair", 2); Dbl(pair.Field("Time")!, p.Item1); Dbl(pair.Field("Value")!, p.Item2); return pair; }).ToList();
            m.Section(6).Items![9].Items = [rs1];
            var back = Open(m.Write());
            new EdbEdits(back).AddResponseSpectrumFunction("RSEC8", "Eurocode 8 2004", "RS1");
            var again = Open(back.Write());
            var ec8 = again.Section(6).Items![9].Items![1];
            Check(ec8.Field("Name")!.Text == "RSEC8" && ec8.Items![4].Number == 15 && ec8.Field("NPoints")!.Number == 0 && ec8.Items[161].Items is null
                && ec8.Field("DampRatio")!.Double == 0.05 && ec8.Field("Guid")!.Text != rs1.Field("Guid")!.Text, "RSEC8: code 15, no points, RS1's damping, a new GUID");
            Refused(() => new EdbEdits(again).AddResponseSpectrumFunction("RSASCE", "ASCE 7-10", "RS1"), "copy another ASCE 7-10 function", "ASCE 7-10 needs the program's site lookup");
            Refused(() => new EdbEdits(again).AddResponseSpectrumFunction("RS2", "UBC 97", "RS1"), "only ASCE 7-10", "a code no capture has shown");
            Refused(() => new EdbEdits(again).AddResponseSpectrumFunction("RSEC8", "Eurocode 8 2004", "RS1"), "a second function named RSEC8", "a name used already");
        });

        yield return ("EDB edits: a load pattern brings its linear static case, and a line load is added from a file that has one", () =>
        {
            var m = Open(Model());
            var shapes = Open(Model(withLineLoad: true));
            var edits = new EdbEdits(m, shapes);
            edits.AddLoadPattern("LL2", 3);
            edits.AddFrameDistributedLoad("2", "LL2", 5);
            var back = Open(m.Write());
            var pattern = List(back, 6, 0)[^1];
            Check(List(back, 6, 0).Count == 3 && pattern.Items![0].Text == "LL2" && pattern.Field("Type")!.Number == 3 && pattern.Items[20].Number == 0, "pattern 3, live, not one of the program's own");
            var c = List(back, 6, 3)[^1];
            Check(c.Items![0].Text == "LL2" && c.Items[4].Text == "LL2" && c.Items[8].Number == 0 && c.Items[61].Number == 0 && c.Field("CaseIndex")!.Number == 3, "case 4, index 3");
            Check(c.Items[18].Items![0].Field("LoadName")!.Number == 3 && c.Items[1].Text != List(back, 6, 3)[1].Items![1].Text, "loads pattern 3, a new GUID");
            var load = List(back, 4, 1)[1].Items![146].Items![0].Items!;
            Check(load[3].Number == 3 && load[5].Number == 1 && load[6].Number == 6 && load[8].Double == 0 && load[9].Double == 1 && load[10].Double == 5 && load[11].Double == 5, "5 N/mm by gravity over the whole frame in LL2");
            // With no line load to copy, ETABS's own record of 08 (EdbSmallSampleTests checks it byte for byte).
            var fresh = Open(Model());
            new EdbEdits(fresh).AddFrameDistributedLoad("2", "Live", 5);
            var first = List(Open(fresh.Write()), 4, 1)[1].Items![146].Items![0].Items!;
            Check(first[1].Number == 1 && first[2].Number == 0 && first[5].Number == 1 && first[6].Number == 6 && first[10].Double == 5, "the first line load, as ETABS's 08");
            // A type the model has none of is copied from a live one with its type set (Super Dead on the run copy, 2026-12-05).
            new EdbEdits(back).AddLoadPattern("N", 8);
            Check(List(back, 6, 0)[^1].Field("Type")!.Number == 8, "the new pattern of type 8");
            Refused(() => new EdbEdits(back).AddLoadPattern("LL2", 3), "a second load pattern named LL2", "a name used already");
        });
    }
}
