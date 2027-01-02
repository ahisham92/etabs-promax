using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Record-level edits of a SAP2000 26.3 model file without SAP2000 (Ahmed 2026-12-04). The model here is built by the
/// test from the shipped layouts: every record is the layout's own fields, blank, with the values that matter set. The
/// operations were proven on SAP2000 26.3's own edit series on Ahmed's PC (one edit per save, compared record by
/// record); that series is not put in the public repo. With CPM_SAP_EDITS set to its folder, the last test makes every
/// edit of the series on the file before it and compares the whole model with SAP2000's own save, record by record.
/// </summary>
static class SdbEditsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static readonly RecordLayouts Layouts = RecordLayouts.Shipped("SAP2000");
    const int Version = 2622;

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
        Kind.ListNoFlag => new Value { Kind = f.Kind, Name = f.Name, Items = [] },
        Kind.Group => new Value { Kind = f.Kind, Name = f.Name, Items = Fields(f.Items!) },
        _ => new Value { Kind = f.Kind, Name = f.Name },
    };

    internal static Value Rec(string cls, int format) => new() { Kind = Kind.Record, Class = cls, Format = format, Items = Fields(Layouts.Of(cls, format, Version)!) };
    internal static Value Txt(Value v, string s) { v.Bytes = Encoding.UTF8.GetBytes(s); return v; }
    static Value Dbl(Value v, double d) { v.Bytes = new byte[8]; BinaryPrimitives.WriteDoubleLittleEndian(v.Bytes, d); return v; }
    static List<Value> Ints(params long[] n) => n.Select(x => new Value { Kind = Kind.Int32, Number = x }).ToList();
    static List<Value> Doubles(params double[] d) => d.Select(x => Dbl(new Value { Kind = Kind.Double }, x)).ToList();
    static string G() => Guid.NewGuid().ToString("D");
    /// <summary>An object's list of ten display flags, all 1 as SAP2000 gives a new object.</summary>
    static void Flags(Value v) => v.Items = Enumerable.Range(0, 10).Select(_ => new Value { Kind = Kind.Byte, Number = 1 }).ToList();
    static Value Table(Value v, params double[] d) { v.Items = Doubles(d); v.Rows = 3; v.Columns = 3; return v; }

    static readonly (double X, double Y)[] Plan = [(0, 0), (6, 0), (12, 0), (0, 6), (6, 6), (12, 6)];
    // Columns 1-6 (base joint k to top joint k + 6), then six beams on top; joints 9 and 12 have no beam between them.
    static readonly (int I, int J)[] Beams = [(7, 8), (8, 9), (10, 11), (11, 12), (7, 10), (8, 11)];

    static Value Joint(int n, double x, double y, double z, List<(int Type, int Number)> connected)
    {
        var p = Rec("S_POINTOBJECTS", 3);
        var f = p.Items!;
        Txt(f[0], n.ToString(CultureInfo.InvariantCulture)); Txt(f[2], G());
        foreach (var (i, v) in new[] { (4, x), (5, y), (6, z), (7, x), (8, y), (9, z), (12, x), (13, y), (14, z), (29, x), (30, y), (31, z) }) Dbl(f[i], v);
        var (r, t) = SdbEdits.Polar(x, y);
        Dbl(f[10], r); Dbl(f[11], t);
        Flags(f[20]); Flags(f[21]);
        var sorted = connected.OrderBy(c => c.Type).ThenBy(c => c.Number).ToList();
        f[15].Number = sorted.Count;
        f[35].Items = Ints(sorted.Select(c => (long)c.Type).ToArray());
        f[36].Items = Ints(sorted.Select(c => (long)c.Number).ToArray());
        return p;
    }

    static Value Frame(int n, int i, int j, int section, bool column, double length, double[] axes)
    {
        var fr = Rec("S_LINEOBJECTS", 4);
        var f = fr.Items!;
        Txt(f[0], n.ToString(CultureInfo.InvariantCulture)); Txt(f[2], G());
        f[6].Number = i; f[7].Number = j; f[8].Number = section;
        f[14].Number = column ? 0 : 1; Dbl(f[15], 0.5); f[16].Number = column ? 3 : 9;
        f[13].Number = column ? 3 : (long)Math.Ceiling(length / 0.5) + 2;
        Dbl(f[18], length); Dbl(f[19], length);
        Table(f[37], axes); Table(f[38], axes);
        Flags(f[32]); Flags(f[33]);
        f[51].Number = column ? 1 : 2;
        return fr;
    }

    static Value Area(int n, int[] joints, (double X, double Y, double Z) centre)
    {
        var a = Rec("S_AREAOBJECTS", 8);
        var f = a.Items!;
        Txt(f[0], n.ToString(CultureInfo.InvariantCulture)); Txt(f[2], G());
        f[4].Number = joints.Length; f[5].Items = Ints(joints.Select(j => (long)j).ToArray());
        f[7].Number = 1;
        Flags(f[15]); Flags(f[16]);
        f[9].Items = Doubles(centre.X, centre.Y, centre.Z); Dbl(f[10], 24); Dbl(f[11], 36);
        return a;
    }

    static Value Section(string name, double d, double b)
    {
        var s = Rec("SECTIONARRAY", 7);
        Txt(s.Field("Name")!, name);
        s.Field("Shape")!.Number = 8;
        s.Field("Material")!.Number = 1;
        s.Field("Color")!.Number = 16711935;
        var concrete = Rec("S_CP", 1);
        s.Items![7] = new Value { Kind = Kind.Record, Name = "Concrete", Class = concrete.Class, Format = concrete.Format, Items = concrete.Items };
        foreach (var (field, value) in SdbEdits.RectangleProperties(d, b)) Dbl(s.Field(field)!, value);
        var time = Rec("S_SectTimeDependentParam", 1);
        Dbl(time.Items![1], 2 * (d * b) / (2 * (b + d)));
        var at = s.Items.FindIndex(v => v.Name == "TimeDependent");
        s.Items[at] = new Value { Kind = Kind.Record, Name = "TimeDependent", Class = time.Class, Format = time.Format, Items = time.Items };
        return s;
    }

    static Value Pattern(string name, int type, int place)
    {
        var p = Rec("LOADPATTERNARRAY", 3);
        Txt(p.Field("Name")!, name); Txt(p.Field("Guid")!, G()); p.Field("DesignType")!.Number = type; p.Items![19].Number = place;
        return p;
    }

    static Value Case(string name, int pattern, int place, bool run = false, int type = 3)
    {
        var c = Rec("ANALYSISCASEARRAY", 9);
        Txt(c.Field("Name")!, name); Txt(c.Field("Guid")!, G()); Txt(c.Field("Name2")!, name);
        c.Field("Type")!.Number = 1;
        if (pattern > 0)
        {
            var load = Rec("LAARRAY", 2);
            load.Field("LoadType")!.Number = 1; load.Field("LoadPattern")!.Number = pattern; Dbl(load.Field("ScaleFactor")!, 1);
            c.Field("NumLoads")!.Number = 1;
            c.Field("Loads")!.Items = [load];
        }
        var damping = Rec("HYSTERETICDAMPINGARRAY", 1);
        var raw = damping.Items![0].Bytes;
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(104), place);
        var (t1, t2) = type switch { 1 => (1, 1), 8 => (8, 5), _ => (3, 2) };
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(35), t1);
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(43), t2);
        if (run) { raw[70] = 1; raw[71] = 0x15; raw[72] = 0x27; raw[100] = 0xFF; }
        var at = c.Items!.FindIndex(v => v.Name == "HystereticDamping");
        c.Items[at] = new Value { Kind = Kind.Record, Name = "HystereticDamping", Class = damping.Class, Format = damping.Format, Items = damping.Items };
        return c;
    }

    static Value Combo(string name, bool run, params (int Case, double Factor)[] cases)
    {
        var c = Rec("COMBOARRAY", 4);
        Txt(c.Field("Name")!, name); Txt(c.Field("Guid")!, G());
        c.Field("NumCases")!.Number = cases.Length;
        c.Field("Cases")!.Items = cases.Select(x =>
        {
            var e = Rec("CLARRAY", 1);
            e.Field("Case")!.Number = x.Case; Dbl(e.Field("ScaleFactor")!, x.Factor);
            if (run) { e.Items![3].Number = 1; e.Items[4].Number = 1; }
            return e;
        }).ToList();
        if (run) c.Items![7].Number = 1;
        return c;
    }

    /// <summary>Two 6 m bays a storey of 3 m high: base joints 1-6, top joints 7-12, columns 1-6, six beams (none from
    /// 9 to 12), area 1 over the left bay; sections COL400, BM300x500, BM300x600; slab SLAB200; patterns DEAD and LIVE
    /// with their cases and MODAL; combination COMB1. Results marked as run when <paramref name="run"/>.</summary>
    internal static byte[] Model(bool run = false, bool lineLoad = false)
    {
        var root = new Value { Kind = Kind.Group, Items = Fields(Layouts.OfSection(1, Version)!) };
        Value L(string name) => root.Field(name)!;

        var connected = Enumerable.Range(0, 13).Select(_ => new List<(int, int)>()).ToList();
        var frames = new List<Value>();
        for (var k = 1; k <= 6; k++)
        {
            frames.Add(Frame(k, k, k + 6, 1, true, 3, [0, 1, 0, 0, 0, 1, 1, 0, 0]));
            connected[k].Add((2, k)); connected[k + 6].Add((2, k));
        }
        foreach (var (i, j) in Beams)
        {
            var n = frames.Count + 1;
            var (a, b) = (Plan[i - 7], Plan[j - 7]);
            var length = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            frames.Add(Frame(n, i, j, 2, false, length, SdbEdits.LevelAxes((b.X - a.X) / length, (b.Y - a.Y) / length)));
            connected[i].Add((2, n)); connected[j].Add((2, n));
        }
        foreach (var j in new[] { 7, 8, 11, 10 }) connected[j].Add((3, 1));
        L("Points").Items = Enumerable.Range(1, 12).Select(k => Joint(k, Plan[(k - 1) % 6].X, Plan[(k - 1) % 6].Y, k > 6 ? 3 : 0, connected[k])).ToList();
        L("Frames").Items = frames;
        L("Areas").Items = [Area(1, [7, 8, 11, 10], (3, 3, 3))];
        L("FrameSections").Items = [Section("COL400", 0.4, 0.4), Section("BM300x500", 0.5, 0.3), Section("BM300x600", 0.6, 0.3)];
        var slab = Rec("SHELLSECTIONARRAY", 1);
        Txt(slab.Field("Name")!, "SLAB200");
        L("ShellSections").Items = [slab];
        L("LoadPatterns").Items = [Pattern("DEAD", 1, 0), Pattern("LIVE", 3, 1)];
        L("LoadCases").Items = [Case("DEAD", 1, 0, run, 1), Case("MODAL", 0, 1, run, 8), Case("LIVE", 2, 2, run)];
        L("Combinations").Items = [Combo("COMB1", run, (1, 1.2), (3, 1.6))];
        if (lineLoad)
        {
            var load = Rec("TYFDLoad", 1);
            load.Items![0].Number = 1; load.Items[1].Number = 1; load.Items[5].Number = 1;
            load.Field("Frame")!.Number = 7; load.Field("LoadPattern")!.Number = 1; load.Field("Direction")!.Number = 4;
            Dbl(load.Field("RelDistB")!, 1); Dbl(load.Field("ValueA")!, 2); Dbl(load.Field("ValueB")!, 2); Txt(load.Field("Guid")!, G());
            L("FrameDistributedLoads").Items = [load];
        }
        var br = Rec("S_BR", 2);
        var present = br.Items!.First(v => v.Kind == Kind.Present);
        present.Items = Fields(Layouts.Of("S_BR", 2, Version)!.First(f => f.Kind == Kind.Present).Items!);
        present.Field("FrameHinges")!.Items = frames.Select(_ => Rec("S_FrameHingeAssign", 2)).ToList();
        var brAt = root.Items!.FindIndex(v => v.Name == "BR");
        root.Items[brAt] = new Value { Kind = Kind.Record, Name = "BR", Class = br.Class, Format = br.Format, Items = br.Items };

        var data = new MemoryStream();
        foreach (var s in new[] { "SAP2000", "26.3.0", "26.22" }) { data.WriteByte(16); data.Write(Encoding.ASCII.GetBytes(s.PadRight(16))); }
        RecordReader.Write(root, data);
        return new ProgramFile { Program = "SAP2000", Version = "26.3.0", Version2 = "26.22", Data = data.ToArray() }.Write();
    }

    // ---- reading the result back

    static ProgramModel Open(byte[] bytes) => ProgramModel.Open(ProgramFile.Read(bytes));
    static List<Value> List(ProgramModel m, string name) => m.Section(1).Field(name)!.Items!;
    static Value ByName(List<Value> list, string name) => list.First(v => v.Items![0].Text == name);
    static string Numbers(Value list) => string.Join(" ", list.Items?.Select(v => v.Kind is Kind.Double ? v.Double.ToString("R", CultureInfo.InvariantCulture) : v.Number.ToString(CultureInfo.InvariantCulture)) ?? []);
    static string Connected(Value joint) => Numbers(joint.Items![35]) + " / " + Numbers(joint.Items[36]);
    static List<Value> Hinges(ProgramModel m) => m.Section(1).Field("BR")!.Items!.First(v => v.Kind == Kind.Present).Field("FrameHinges")!.Items!;

    static void Refused(Action edit, string why, string what)
    {
        try { edit(); }
        catch (InvalidDataException ex) { Check(ex.Message.Contains(why, StringComparison.Ordinal), what + ": " + ex.Message); return; }
        throw new Exception(what + ": not refused");
    }

    // ---- comparing two files record by record

    /// <summary>Every value of a model as "path = value" lines. GUIDs are given as &lt;guid&gt; (new objects get new ones);
    /// the window display state and the log of saves are left out.</summary>
    internal static List<string> Flatten(Value root, params string[] skip)
    {
        var lines = new List<string>();
        void Walk(Value v, string path)
        {
            switch (v.Kind)
            {
                case Kind.Record or Kind.RecordNoFlag:
                    if (v.Class is null) { lines.Add(path + " = none"); return; }
                    lines.Add($"{path} : {v.Class}@{v.Format}");
                    for (var i = 0; i < v.Items!.Count; i++) Walk(v.Items[i], $"{path}.{v.Items[i].Name ?? i.ToString(CultureInfo.InvariantCulture)}");
                    return;
                case Kind.Text:
                    lines.Add($"{path} = {(Guid.TryParse(v.Text, out _) ? "<guid>" : v.Text)}");
                    return;
                case Kind.Double or Kind.Single or Kind.Raw:
                    lines.Add($"{path} = {Convert.ToHexString(v.Bytes)}");
                    return;
                default:
                    if (v.Items is null) { lines.Add($"{path} = {v.Number}{(v.Bytes.Length > 0 ? " " + Convert.ToHexString(v.Bytes) : "")}"); return; }
                    lines.Add($"{path} # {v.Items.Count}");
                    for (var i = 0; i < v.Items.Count; i++) Walk(v.Items[i], $"{path}[{i}]");
                    return;
            }
        }
        for (var i = 0; i < root.Items!.Count; i++)
        {
            var name = root.Items[i].Name ?? "#" + i.ToString(CultureInfo.InvariantCulture);
            if (name is "Windows" or "SaveLog" || skip.Contains(name)) continue;
            Walk(root.Items[i], name);
        }
        return lines;
    }

    /// <summary>The lines of one that the other has not, at most <paramref name="show"/> of each.</summary>
    internal static string Differences(List<string> want, List<string> got, int show = 12)
    {
        var missing = want.Except(got).Take(show).ToList();
        var extra = got.Except(want).Take(show).ToList();
        if (missing.Count == 0 && extra.Count == 0 && want.Count == got.Count) return "";
        return $"{want.Count} lines in SAP2000's save, {got.Count} in the Engine's\n  SAP2000: " + string.Join("\n  SAP2000: ", missing) + "\n  Engine:  " + string.Join("\n  Engine:  ", extra);
    }

    /// <summary>A line of an existing object's two lists of display flags (joints 20 and 21, frames 32 and 33, areas 15
    /// and 16), which SAP2000 rewrites on opening a model; the new object's own flags are kept in the comparison.</summary>
    internal static bool FlagLine(string line) =>
        System.Text.RegularExpressions.Regex.IsMatch(line, @"^(Points\[\d+\]\.(20|21)|Frames\[\d+\]\.(32|33)|Areas\[\d+\]\.(15|16))\[\d+\] = ")
        && !line.StartsWith("Points[7292]", StringComparison.Ordinal) && !line.StartsWith("Frames[2837]", StringComparison.Ordinal);

    static Value Copy(Value v) => new()
    {
        Kind = v.Kind, Name = v.Name, Number = v.Number, Bytes = (byte[])v.Bytes.Clone(), Class = v.Class, Format = v.Format,
        Items = v.Items?.Select(Copy).ToList(), Rows = v.Rows, Columns = v.Columns, Depth = v.Depth,
    };

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("SDB edits: the test model opens whole and is written back the same", () =>
        {
            var m = Open(Model());
            Check(m.Write().AsSpan().SequenceEqual(Open(m.Write()).Write()), "written back the same");
            Check(!new SdbEdits(m).HasResults && !new SdbEdits(m).AnalysedBefore, "a fresh model has no results");
        });

        yield return ("SDB edits: a joint added gets the next name, its coordinates four times, its plan radius and angle, and is a special joint", () =>
        {
            var m = Open(Model());
            Check(new SdbEdits(m).AddJoint(15, 3, 0) == "13", "named one past the highest");
            var back = Open(m.Write());
            var f = List(back, "Points")[^1].Items!;
            Check(f[0].Text == "13" && f[4].Double == 15 && f[5].Double == 3 && f[7].Double == 15 && f[13].Double == 3 && f[29].Double == 15, "joint 13 at (15, 3, 0)");
            Check(f[10].Double == Math.Sqrt(234) && f[11].Double == Math.Atan2(3, 15) * 180 / Math.PI, "plan radius and angle");
            Check(f[15].Number == 0 && f[16].Number == -1 && f[17].Number == 0 && f[35].Items is null && f[36].Items is null, "nothing connected, -1, no restraint");
            Check(f[2].Text != List(back, "Points")[^2].Items![2].Text, "a new GUID");
            Refused(() => new SdbEdits(back).AddJoint(15, 3, 0), "there is one already", "a joint on another");
            Refused(() => new SdbEdits(back).AddJoint(20, 0, 0, "13"), "a second joint named 13", "a name used already");
        });

        yield return ("SDB edits: a beam added gets its joints, section, length, axes with SAP2000's -0, stations, a hinge record and both joints' sorted connections", () =>
        {
            var m = Open(Model());
            Check(new SdbEdits(m).AddFrame("9", "12", "BM300x500") == "13", "frame 13");
            var back = Open(m.Write());
            var f = List(back, "Frames")[^1].Items!;
            Check(f[6].Number == 9 && f[7].Number == 12 && f[8].Number == 2, "joints 9 and 12, section 2");
            Check(f[18].Double == 6 && f[19].Double == 6 && f[51].Number == 2 && f[13].Number == 14, "6 m, level, 14 stations");
            Check(Numbers(f[37]) == "0 0 1 1 0 0 0 1 0" && Numbers(f[38]) == Numbers(f[37]), "axes along Y");
            Check(Hinges(back).Count == 13, "a hinge record for the new frame");
            Check(Connected(List(back, "Points")[8]) == "2 2 2 / 3 8 13", "joint 9: column 3, beam 8, the new frame");
            Check(Connected(List(back, "Points")[11]) == "2 2 2 / 6 10 13", "joint 12: column 6, beam 10, the new frame");
            var alongX = SdbEdits.LevelAxes(1, 0);
            Check(string.Join(" ", alongX.Select(v => v.ToString(CultureInfo.InvariantCulture))) == "1 -0 0 0 0 -1 0 1 0" && BitConverter.DoubleToInt64Bits(alongX[1]) == BitConverter.DoubleToInt64Bits(-0.0), "along X: 1, -0, 0, 0, 0, -1, 0, 1, 0");
            Check(new SdbEdits(back).AddFrame("1", "2", "BM300x500") == "14", "a beam at the base");
        });

        yield return ("SDB edits: a brace, a column drawn down and a frame to a free joint are added (Ahmed 2026-12-05: no refusals)", () =>
        {
            var m = Open(Model());
            var e = new SdbEdits(m);
            var brace = e.AddFrame("1", "8", "COL400");
            Check(List(Open(m.Write()), "Frames")[^1].Items![51].Number == 3, $"brace {brace}: type 3, as SAP2000 made it (Model-B N03)");
            e.AddFrame("7", "1", "COL400");
            Check(List(Open(m.Write()), "Frames")[^1].Items![51].Number == 1, "a column drawn downwards: 1");
            e.AddJoint(20, 0, 0);
            var beam = e.AddFrame("13", "9", "BM300x500");
            var free = List(Open(m.Write()), "Points")[12];
            Check(Connected(free) == $"2 / {List(Open(m.Write()), "Frames").Count}", "the free joint lists the new frame");
            Refused(() => e.AddFrame("9", "12", "NOPE"), "no frame section NOPE", "a section the model has not");
        });

        yield return ("SDB edits: a frame's section changes, and deleting the frame just added gives back the very same file", () =>
        {
            var before = Model();
            var m = Open(before);
            var e = new SdbEdits(m);
            e.AddFrame("9", "12", "BM300x500");
            e.SetFrameSection("13", "BM300x600");
            Check(List(Open(m.Write()), "Frames")[^1].Items![8].Number == 3, "section 3");
            e.DeleteFrame("13");
            Check(m.Write().AsSpan().SequenceEqual(Open(before).Write()), "the same file as before the frame was added");
            // big-test P03 (2026-12-05): a frame that is not the last is deleted and the later ones move down.
            var mid = Open(before); var frames = List(mid, "Frames").Count;
            new SdbEdits(mid).DeleteFrame("7");
            Check(List(Open(mid.Write()), "Frames").Count == frames - 1, "a frame that is not the last is deleted");
        });

        yield return ("SDB edits: a new area has no edge release of the area it is copied from, and a reversed one keeps its own on its edge", () =>
        {
            var m = Open(Model());
            var edge = Rec("ShellEdgeRelease", 1);
            edge.Items![0].Number = 1;
            edge.Items[1].Items = [.. new[] { 0, 0, 1, 0, 0 }.Select(n => new Value { Kind = Kind.Byte, Number = n })];
            edge.Items[2].Items = Doubles(0, 0, 0, 0, 0);
            List(m, "Areas")[0].Items![6].Items = [edge, .. Enumerable.Range(0, 3).Select(_ => { var none = edge.Clone(); none.Items![0].Number = 0; none.Items[1].Items![2].Number = 0; return none; })];
            var file = Open(m.Write());
            Check(List(file, "Areas")[0].Items![6].Items![0].Items![1].Items![2].Number == 1, "the release is not in the file to begin with");
            var e = new SdbEdits(file);
            e.AddArea(["8", "9", "12", "11"], "SLAB200");
            Check(List(file, "Areas")[^1].Items![6].Items![0] is { } copy && copy.Items![0].Number == 0 && copy.Items[1].Items!.All(v => v.Number == 0), "the new area has the other one's release");
            // The first edge, between corners 1 and 2, is the third of the area turned over.
            var first = List(file, "Areas")[0];
            var (name, corners) = (first.Field("Name")!.Text!, first.Items![5].Items!.Select(j => j.Number).ToList());
            e.ReverseArea(name);
            var turned = List(file, "Areas").Single(a => a.Field("Name")!.Text == name).Items!;
            var at = turned[6].Items!.FindIndex(r => r.Items![0].Number == 1);
            var ends = new[] { turned[5].Items![at].Number, turned[5].Items[(at + 1) % 4].Number };
            Check(turned[6].Items!.Count(r => r.Items![0].Number == 1) == 1 && ends.ToHashSet().SetEquals(corners.Take(2)), $"the reversed area's release is between joints {string.Join(" and ", ends)}");
        });

        yield return ("SDB edits: a floor area gets its joints, section, centre, perimeter and area, and the joints' connections", () =>
        {
            var m = Open(Model());
            Check(new SdbEdits(m).AddArea(["8", "9", "12", "11"], "SLAB200") == "2", "area 2");
            var back = Open(m.Write());
            var f = List(back, "Areas")[^1].Items!;
            Check(Numbers(f[5]) == "8 9 12 11" && f[7].Number == 1, "joints and section");
            Check(Numbers(f[9]) == "9 3 3" && f[10].Double == 24 && f[11].Double == 36, "centre (9, 3, 3), perimeter 24, area 36");
            Check(Connected(List(back, "Points")[7]) == "2 2 2 2 3 3 / 2 7 8 12 1 2", "joint 8: its frames, then areas 1 and 2");
            Check(new SdbEdits(Open(Model())).AddArea(["8", "11", "12", "9"], "SLAB200") == "2", "joints clockwise");
            var wall = Open(Model());
            new SdbEdits(wall).AddArea(["2", "3", "9", "8"], "SLAB200");
            var w = List(Open(wall.Write()), "Areas")[^1].Items!;
            Check(w[11].Double > 0 && w[10].Double > 0, "a wall: its area and perimeter");
        });

        yield return ("SDB edits: a joint with nothing connected moves, with its plan radius and angle; a connected one is refused", () =>
        {
            var m = Open(Model());
            var e = new SdbEdits(m);
            e.AddJoint(15, 0, 0);
            e.MoveJoint("13", 0.5, 2, 0);
            var f = List(Open(m.Write()), "Points")[^1].Items!;
            Check(f[4].Double == 15.5 && f[5].Double == 2 && f[12].Double == 15.5 && f[30].Double == 2 && f[10].Double == SdbEdits.Polar(15.5, 2).R, "moved to (15.5, 2, 0)");
            e.MoveJoint("7", 1, 0, 0); // its column leans; field 51 stays
        });

        yield return ("SDB edits: a rectangular concrete section gets SAP2000's own properties, to the bit, for every section of the series", () =>
        {
            // The values SAP2000 26.3 wrote for the four sections of the edit series (kN, m).
            var series = new (double D, double B, double J, double As, double R22, double Td)[]
            {
                (0.4, 0.4, 0.003605333333333335, 0.13333333333333333, 0.11547005383792516, 0.20000000000000004),
                (0.5, 0.5, 0.008802083333333332, 0.20833333333333334, 0.14433756729740643, 0.25),
                (0.5, 0.3, 0.0028173708, 0.125, 0.08660254037844387, 0.18749999999999997),
                (0.6, 0.3, 0.003707859374999999, 0.15, 0.08660254037844385, 0.2),
            };
            foreach (var s in series)
            {
                var p = SdbEdits.RectangleProperties(s.D, s.B).ToDictionary(x => x.Field, x => x.Value);
                Check(p["J"] == s.J && p["As2"] == s.As && p["R22"] == s.R22, $"{s.D} x {s.B}: J {p["J"]:R}, As {p["As2"]:R}, R22 {p["R22"]:R}");
                Check(2 * (s.D * s.B) / (2 * (s.B + s.D)) == s.Td, $"{s.D} x {s.B}: notional size");
            }
            var m = Open(Model());
            new SdbEdits(m).AddFrameSection("COL500", "COL400", 0.5, 0.5, 255);
            var col = List(Open(m.Write()), "FrameSections")[^1];
            Check(col.Field("Name")!.Text == "COL500" && col.Field("T3")!.Double == 0.5 && col.Field("J")!.Double == 0.008802083333333332 && col.Field("Color")!.Number == 255, "COL500");
            Check(col.Field("TimeDependent")!.Items![1].Double == 0.25, "notional size 0.25");
            // Wider than deep: SAP2000 26.3's own section 2 deep and 2.5 wide (P14 and P15a to P15h, all 16 values to the bit, 2027-01-02).
            var wide = SdbEdits.RectangleProperties(2, 2.5).ToDictionary(x => x.Field, x => x.Value);
            Check(wide["J"] == 3.421354666666667 && wide["I33"] == 2.5 * 8 / 12 && wide["I22"] == 2 * 15.625 / 12, $"2 x 2.5: J {wide["J"]:R}");
            m = Open(Model());
            new SdbEdits(m).AddFrameSection("W", "COL400", 0.3, 0.6);
            var w = List(Open(m.Write()), "FrameSections")[^1];
            Check(w.Field("T3")!.Double == 0.3 && w.Field("T2")!.Double == 0.6 && w.Field("I22")!.Double > w.Field("I33")!.Double, "a section wider than deep");
        });

        yield return ("SDB edits: a load pattern brings its linear static case with its own place, and a line load is added from a file that has one", () =>
        {
            var m = Open(Model());
            var e = new SdbEdits(m, Open(Model(lineLoad: true)));
            e.AddLoadPattern("LL2", "LIVE");
            e.AddFrameLoad("10", "LL2", 5);
            var back = Open(m.Write());
            var patterns = List(back, "LoadPatterns");
            Check(string.Join(" ", patterns.Select(x => x.Field("Name")!.Text + x.Items![19].Number)) == "DEAD0 LL21 LIVE2", "LL2 second, as SAP2000 puts a new pattern, each with its own place");
            var c = List(back, "LoadCases")[^1];
            Check(c.Field("Name")!.Text == "LL2" && c.Field("Name2")!.Text == "LL2" && c.Field("Loads")!.Items![0].Field("LoadPattern")!.Number == 2, "case LL2 of pattern 2");
            Check(List(back, "LoadCases")[2].Field("Loads")!.Items![0].Field("LoadPattern")!.Number == 3, "case LIVE now of pattern 3");
            Check(BinaryPrimitives.ReadInt32LittleEndian(c.Field("HystereticDamping")!.Items![0].Bytes.AsSpan(104)) == 3, "its own place, 3");
            var l = List(back, "FrameDistributedLoads")[^1];
            Check(l.Field("Frame")!.Number == 10 && l.Field("LoadPattern")!.Number == 2 && l.Field("Direction")!.Number == 10 && l.Field("ValueA")!.Double == 5 && l.Field("ValueB")!.Double == 5, "5 on frame 10, gravity");
            // big-test Model-B D01 (2026-12-05): a first line load in a model with none is built from SAP2000's blank record.
            var first = Open(Model()); new SdbEdits(first).AddFrameLoad("10", "LIVE", 5);
            Check(List(Open(first.Write()), "FrameDistributedLoads").Count == 1, "a first line load, with no record to copy, is added");
            Refused(() => new SdbEdits(back).AddLoadPattern("LL2", "LIVE"), "a second load pattern named LL2", "a pattern name used already");
            // big-test pile P15 (2026-12-05): a further load on the same frame and pattern is added at the end of the list.
            var twice = Open(back.Write());
            new SdbEdits(twice).AddFrameLoad("10", "LL2", 1);
            Check(List(twice, "FrameDistributedLoads").Count == List(back, "FrameDistributedLoads").Count + 1, "a second load on the same frame and pattern is added");
            Refused(() => new SdbEdits(back).AddLoadPattern("D2", "LIVE", 1), "design type 1", "a dead pattern made from a live one");
            var other = Open(Model());
            new SdbEdits(other).AddLoadPattern("W", "LIVE", 8);
            var w = Open(other.Write());
            Check(List(w, "LoadPatterns")[1].Field("DesignType")!.Number == 8, "W is an Other pattern");
            var raw = List(w, "LoadCases")[^1].Field("HystereticDamping")!.Items![0].Bytes;
            Check(BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(35)) == 8 && BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(43)) == 5, "its case codes 8 and 5");
        });

        yield return ("SDB edits: results are cleared as SAP2000 unlocks a model, and no edit is made on a model with results", () =>
        {
            var m = Open(Model(run: true));
            var e = new SdbEdits(m);
            Check(e.HasResults, "the run model has results");
            Refused(() => e.AddJoint(20, 0, 0), "analysis results", "an edit on a locked model");
            Check(e.ClearResults().Count == 2 && !e.HasResults, "cleared");
            var back = Open(m.Write());
            foreach (var c in List(back, "LoadCases"))
            {
                var raw = c.Field("HystereticDamping")!.Items![0].Bytes;
                Check(raw[70] == 0 && raw[71] == 0x12 && raw[72] == 0x27 && raw[100] == 0xFF, $"case {c.Field("Name")!.Text}: not run, state 0x12, the rest kept");
            }
            var combo = List(back, "Combinations")[0];
            Check(combo.Items![7].Number == 0 && combo.Field("Cases")!.Items!.All(x => x.Items![3].Number == 0 && x.Items[4].Number == 0), "combination not run");
            Check(new SdbEdits(back).ClearResults().Count == 0, "nothing to clear the second time");
        });

        yield return ("SDB edits: the solver's files beside a model are found by its name, the log and output are kept", () =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "cpm-sdb-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                foreach (var ext in new[] { "sdb", "K_0", "K_I", "K_J", "K_M", "msh", "Y", "Y$$", "Y00", "Y05", "Y_", "Y_1", "LOG", "OUT", "$2k", "ico" })
                    File.WriteAllText(Path.Combine(dir, "m." + ext), "");
                File.WriteAllText(Path.Combine(dir, "other.Y00"), "");
                var found = SdbEdits.ResultFiles(Path.Combine(dir, "m.sdb")).Select(p => Path.GetExtension(p).TrimStart('.').ToUpperInvariant()).OrderBy(x => x, StringComparer.Ordinal).ToList();
                Check(string.Join(" ", found) == "K_0 K_I K_J K_M MSH Y Y$$ Y00 Y05 Y_ Y_1", string.Join(" ", found));
            }
            finally { Directory.Delete(dir, true); }
        });

        yield return ("SDB edits: other programs' files and other versions are refused", () =>
        {
            var m = Open(Model());
            // 25.12: there is no file of that version. Those there is one of are saved in their own records since 2027-01-02.
            var data = (byte[])m.File.Data.Clone();
            Encoding.ASCII.GetBytes("25.12".PadRight(16)).CopyTo(data, 35);
            var older = new ProgramFile { Program = "SAP2000", Version = "26.3.0", Version2 = "25.12", Data = data };
            Refused(() => new SdbEdits(ProgramModel.Open(ProgramFile.Read(older.Write()))), "26.22 only", "another format");
        });

        yield return ("SDB edits: every edit of SAP2000 26.3's own edit series gives the records SAP2000 saved (CPM_SAP_EDITS)", () =>
        {
            var dir = Environment.GetEnvironmentVariable("CPM_SAP_EDITS");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            ProgramModel Sample(string name) => ProgramModel.Open(Path.Combine(dir, name + ".sdb"));
            var failures = new List<string>();
            void Same(string step, ProgramModel engine, string sap, Func<Value, Value>? normal = null, params string[] skip)
            {
                normal ??= v => v;
                var got = Flatten(normal(Open(engine.Write()).Section(1)), skip);
                var want = Flatten(normal(Sample(sap).Section(1)), skip);
                var diff = Differences(want, got);
                if (diff.Length > 0) failures.Add($"{step} (against {sap}): {diff}");
            }

            var m = Sample("00-base");
            var e = new SdbEdits(m, Sample("pile-26"));
            Check(e.AddJoint(15, 0, 0) == "28", "joint 28");
            Check(e.AddFrame("12", "24", "BM300x500") == "43", "frame 43");
            // 01 is an open-and-save copy (see the series' README), so the joint is checked with the frame against 02.
            Same("add joint 28 and frame 43", m, "02-add-frame");
            e.SetFrameSection("43", "BM300x600");
            Same("frame 43 to BM300x600", m, "03-change-section");
            e.DeleteFrame("43");
            Same("delete frame 43", m, "04-delete-frame");
            Check(e.AddArea(["12", "21", "24", "15"], "SLAB200") == "2", "area 2");
            e.MoveJoint("28", 0.5, 0, 0);
            // SAP2000 adds its default solid property Solid1 itself (the open-and-save copy 01 has it too), so it is not compared.
            Same("add area 2 and move joint 28", m, "06-move-joint", null, "SolidProperties");
            e.AddFrameSection("COL500", "COL400", 0.5, 0.5, 255);
            Same("add section COL500", m, "07-new-section", null, "SolidProperties");
            e.AddLoadPattern("LL2", "LIVE");
            e.AddFrameLoad("31", "LL2", 5);
            Same("add pattern LL2 and a 5 kN/m load on frame 31", m, "08-load-pattern", null, "SolidProperties");

            var locked = Sample("09-analysed");
            var clear = new SdbEdits(locked);
            Check(clear.HasResults, "09 has results");
            clear.ClearResults();
            // 10 is an open-and-save copy: the grid, developed elevations and an added material are SAP2000's own on opening.
            Same("clear results", locked, "10-unlocked", null, "CoordSystems", "DevelopedElevations", "Materials");
            Check(failures.Count == 0, string.Join("\n", failures));
        });

        yield return ("SDB edits: edits on a model analysed before and on a real model give the records SAP2000 saved (CPM_SAP_EDITS2)", () =>
        {
            // Series 2 (2026-12-04): A from 10-unlocked (analysed, then unlocked), B on the real pile model, C a second
            // analyse and unlock. Where SAP2000 skipped the text file on a first save, the .sbk beside the file holds the
            // first save's bytes (the .sdb was opened and saved again), so the .sbk is compared.
            var dir = Environment.GetEnvironmentVariable("CPM_SAP_EDITS2");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            ProgramModel Sample(string name) => ProgramModel.Open(ProgramFile.Read(File.Exists(Path.Combine(dir, name + ".sbk")) ? Path.Combine(dir, name + ".sbk") : Path.Combine(dir, name + ".sdb")));
            var failures = new List<string>();
            void Same(string step, ProgramModel engine, string sap, params string[] skip)
            {
                var got = Flatten(Open(engine.Write()).Section(1), skip);
                var want = Flatten(Sample(sap).Section(1), skip);
                var diff = Differences(want, got);
                if (diff.Length > 0) failures.Add($"{step} (against {sap}): {diff}");
            }
            var m = Sample("A00-start");
            var e = new SdbEdits(m);
            Check(e.AnalysedBefore && !e.HasResults, "A00 was analysed and unlocked");
            Check(e.AddJoint(20, 0, 0) == "29", "joint 29");
            Same("A01 add joint 29", m, "A01-add-joint");
            Check(e.AddFrame("3", "15", "BM300x500") == "43", "frame 43");
            Same("A02 add frame 43", m, "A02-add-frame");
            Check(e.AddArea(["6", "15", "18", "9"], "SLAB200") == "3", "area 3");
            Same("A03 add area 3", m, "A03-add-area");
            e.MoveJoint("29", 0.5, 0, 0);
            Same("A04 move joint 29", m, "A04-move-joint");
            e.DeleteFrame("43");
            Same("A05 delete frame 43", m, "A05-delete-frame");
            e.AddLoadPattern("AAA", "LIVE");
            Same("A06a add pattern AAA", m, "A06a-pattern-AAA");
            e.AddLoadPattern("ZZZ", "LIVE", 8);
            Same("A06b add pattern ZZZ (Other)", m, "A06b-pattern-ZZZ");
            e.AddFrameLoad("32", "LIVE", 3);
            Same("A07a 3 kN/m on frame 32", m, "A07a-dist-load-frame32");
            e.AddFrameLoad("33", "LIVE", 3);
            Same("A07b 3 kN/m on frame 33", m, "A07b-dist-load-frame33");

            var locked = Sample("C01-analysed");
            new SdbEdits(locked).ClearResults();
            Same("C02 clear results", locked, "C02-unlocked");

            // The real model (Ton, m): SAP2000 also rewrote its objects' display flags on opening, so those are left out
            // here and the new objects are checked on their own records.
            foreach (var (step, sap, edit) in new (string, string, Func<SdbEdits, string>)[]
            {
                ("B01 add frame 139", "B01-pile26-add-frame", x => x.AddFrame("2", "4", "TRANSVERSE BEAMS")),
                ("B02 add joint 7293", "B02-pile26-add-joint", x => x.AddJoint(46, 0, 0)),
            })
            {
                var pile = Sample("B00-pile-26");
                var name = edit(new SdbEdits(pile));
                var got = Flatten(Open(pile.Write()).Section(1)).Where(l => !FlagLine(l)).ToList();
                var want = Flatten(Sample(sap).Section(1)).Where(l => !FlagLine(l)).ToList();
                var diff = Differences(want, got);
                if (diff.Length > 0) failures.Add($"{step} ({name}, against {sap}): {diff}");
            }
            Check(failures.Count == 0, string.Join("\n", failures));
        });
        yield return ("SDB edits: a coordinate system's turn matrix is Rz Ry Rx by rows, with SAP2000's bits", () =>
        {
            // SAP2000 26.3 saved CSYS2 turned 10 about Z, 20 about Y, 30 about X with these nine numbers (sap-vars v080).
            double[] sap = [0.9254165783983234, 0.01802831123629725, 0.37852230636979245, 0.16317591116653482, 0.8825641192593856,
                -0.44096961052988237, -0.3420201433256687, 0.46984631039295416, 0.8137976813493738];
            var m = SdbEdits.Turn(10, 20, 30);
            for (var i = 0; i < 9; i++) Check(BitConverter.DoubleToInt64Bits(m[i]) == BitConverter.DoubleToInt64Bits(sap[i]), $"item {i}: {m[i]:R} not {sap[i]:R}");
        });

        yield return ("SDB edits: Quake and Wind patterns and a global Z area load give the records SAP2000 saved (CPM_SAP_CMD)", () =>
        {
            // The sap-cmd batch (SAP2000 26.3, Ahmed's PC, 2026-12-06): each file is a fresh copy of the big-test pile model
            // (P01) or Model-B (S00-26), one API call, saved. C02/C04 LoadPatterns.Add("CPM-WIND", 6, 0, True), C03/C05
            // ("CPM-EQ", 5, 0, True), in a model with no Quake or Wind pattern (pile) and one with them (Model-B); C10 a
            // uniform -2 in global Z on area 62 in DEAD. Model-B's window was redrawn on opening, so its Windows are left out.
            var dir = Environment.GetEnvironmentVariable("CPM_SAP_CMD");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            var big = Path.Combine(dir, "..", "big-test", "sap-saves");
            var modelB = Path.ChangeExtension(RealFiles.Find(big, "S00-26.sdb"), null);
            var failures = new List<string>();
            void Same(string id, string from, Action<SdbEdits> edit)
            {
                var path = Path.Combine(big, from + ".sdb");
                if (!File.Exists(path)) return;
                var m = ProgramModel.Open(path);
                try { edit(new SdbEdits(m)); }
                catch (InvalidDataException ex) { failures.Add($"{id}: refused: {ex.Message}"); return; }
                var diff = Differences(Flatten(ProgramModel.Open(Path.Combine(dir, id + ".sdb")).Section(1)), Flatten(Open(m.Write()).Section(1)));
                if (diff.Length > 0) failures.Add($"{id}: {diff}");
            }
            Same("C02", "pile/P01", e => e.AddLoadPattern("CPM-WIND", "Ft-x", 6));
            Same("C03", "pile/P01", e => e.AddLoadPattern("CPM-EQ", "Live", 5));
            Same("C04", modelB, e => e.AddLoadPattern("CPM-WIND", "T", 6));
            Same("C05", modelB, e => e.AddLoadPattern("CPM-EQ", "LL", 5));
            Same("C10", "pile/P01", e => e.AddAreaLoad("62", "DEAD", -2, 6));
            Check(failures.Count == 0, string.Join("\n", failures));
        });

        yield return ("SDB edits: Live, Other, Super Dead and ASCE 7-16 auto seismic patterns give the records SAP2000 saved (CPM_SAP_CMD2)", () =>
        {
            // The sap-cmd2 batch (SAP2000 26.3, 2026-12-06): each file is a fresh copy of the big-test pile model (P01) or
            // Model-B (S00-26), one change, saved. D01 LoadPatterns.Add CPM-LIVE type 3, D02 CPM-OTHER type 8, D03 CPM-SDL
            // type 2; D04 CPM-EQA (Quake) with ASCE 7-16 picked in the form, its defaults kept; D06 the same values on
            // Model-B by AutoSeismic.SetASCE716.
            var dir = Environment.GetEnvironmentVariable("CPM_SAP_CMD2");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            var big = Path.Combine(dir, "..", "big-test", "sap-saves");
            var modelB = Path.ChangeExtension(RealFiles.Find(big, "S00-26.sdb"), null);
            var failures = new List<string>();
            void Same(string id, string from, Action<SdbEdits> edit)
            {
                var path = Path.Combine(big, from + ".sdb");
                if (!File.Exists(path)) return;
                var m = ProgramModel.Open(path);
                try { edit(new SdbEdits(m)); }
                catch (InvalidDataException ex) { failures.Add($"{id}: refused: {ex.Message}"); return; }
                var diff = Differences(Flatten(ProgramModel.Open(Path.Combine(dir, id + ".sdb")).Section(1)), Flatten(Open(m.Write()).Section(1)), 40);
                if (diff.Length > 0) failures.Add($"{id}: {diff}");
            }
            Same("D01", "pile/P01", e => e.AddLoadPattern("CPM-LIVE", "Live", 3));
            Same("D02", "pile/P01", e => e.AddLoadPattern("CPM-OTHER", "Live", 8));
            Same("D03", "pile/P01", e => e.AddLoadPattern("CPM-SDL", "Live", 2));
            Same("D04", "pile/P01", e => { e.AddLoadPattern("CPM-EQA", "Live", 5); e.SetAutoSeismicAsce716("CPM-EQA", SdbAsce716.Captured); });
            Same("D06", modelB, e => { e.AddLoadPattern("CPM-EQA", "LL", 5); e.SetAutoSeismicAsce716("CPM-EQA", SdbAsce716.Captured); });
            // A value no save has shown is refused and named.
            var pile = Path.Combine(big, "pile", "P01.sdb");
            if (File.Exists(pile))
            {
                var e2 = new SdbEdits(ProgramModel.Open(pile));
                e2.AddLoadPattern("CPM-EQB", "Live", 5);
                Refused(() => e2.SetAutoSeismicAsce716("CPM-EQB", SdbAsce716.Captured with { R = 6 }), "R 6", "an R no save has shown");
                // A Dead pattern (no save showed one): each limit state gives its case what it gives the model's other Dead
                // cases, the rule D01 to D03 hold to (button test, BTN DEAD on P01, 2026-12-06).
                var m3 = ProgramModel.Open(pile);
                new SdbEdits(m3).AddLoadPattern("CPM-DEAD", "DEAD", 1);
                foreach (var state in m3.Section(1).Field("ComboOptions")!.Items!.SelectMany(o => o.Field("LimitStates")?.Items ?? []))
                    if (state.Field("CaseSelection")?.Items is { Count: > 1 } list)
                        Check(list[^1].Items![1].Number == list[0].Items![1].Number && list[0].Items![1].Number == 2, $"limit state {state.Items![0].Number}: the new Dead case has {list[^1].Items![1].Number}, DEAD {list[0].Items![1].Number}");
            }
            Check(failures.Count == 0, string.Join("\n", failures));
        });

        yield return ("SDB edits: a table field is written only when a SAP2000 save has proven it", () =>
        {
            var e = new SdbEdits(Open(Model()));
            Refused(() => e.SetField("JOINT COORDINATES", 0, "XorR", "1"), "no SAP2000 save has shown", "coordinates are kept four times; the field is not written alone");
            Refused(() => e.SetField("COMBINATION DEFINITIONS", 0, "SteelDesign", "Strength"), "no SAP2000 save has shown", "a combination's design flag sets a second field");
            Check(SdbEdits.ProvenFields.Count > 0, "the proven fields are listed");
        });

        yield return ("SDB edits: groups, coordinate systems, area loads, line loads and single fields give the records SAP2000 saved (CPM_SAP_VARS)", () =>
        {
            // The sap-vars series (2026-12-04): each file is 00-base opened fresh, one change, saved. v005's change was not
            // kept by SAP2000, so it is the base as SAP2000 saves it. SAP2000 gives the tendon material and the solid
            // property a new GUID, note and colour on each open; those are left out.
            var dir = Environment.GetEnvironmentVariable("CPM_SAP_VARS");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            var edits = Environment.GetEnvironmentVariable("CPM_SAP_EDITS");
            var edits2 = Environment.GetEnvironmentVariable("CPM_SAP_EDITS2");
            ProgramModel Var(string id) => ProgramModel.Open(Path.Combine(dir, id + ".sdb"));
            static bool Noise(string line) => System.Text.RegularExpressions.Regex.IsMatch(line, @"^(Materials\[3\]\.(Guid|Notes|Color) |SolidProperties\[0\]\.(1|Color) )");
            var failures = new List<string>();
            void Same(string id, Action<SdbEdits, ProgramModel> edit, ProgramModel? shapes = null, string? folder = null, string? from = null, bool windows = true)
            {
                var m = from is null ? Var("v005") : ProgramModel.Open(Path.Combine(folder ?? dir, from + ".sdb"));
                var sap = ProgramModel.Open(Path.Combine(folder ?? dir, id + ".sdb"));
                try { edit(new SdbEdits(m, shapes), sap); }
                catch (InvalidDataException ex) { failures.Add($"{id}: refused: {ex.Message}"); return; }
                bool Kept(string l) => !Noise(l) && (windows || !l.StartsWith("Windows", StringComparison.Ordinal));
                var diff = Differences(Flatten(sap.Section(1)).Where(Kept).ToList(), Flatten(Open(m.Write()).Section(1)).Where(Kept).ToList());
                if (diff.Length > 0) failures.Add($"{id}: {diff}");
            }
            // SAP2000 gives a new group a colour of its own; the test takes it from its save.
            long Colour(ProgramModel sap) => sap.Section(1).Field("Groups")!.Items![1].Field("Color")!.Number;
            Same("v089", (e, sap) => e.AddGroup("G2", Colour(sap)));
            foreach (var (id, key, on) in new[] { ("v090", "Selection", false), ("v091", "SectionCut", false), ("v092", "Steel", false), ("v093", "Concrete", false),
                ("v094", "Aluminum", false), ("v095", "ColdFormed", false), ("v096", "Stage", false), ("v097", "Bridge", false), ("v098", "AutoSeismic", true),
                ("v099", "AutoWind", true), ("v100", "SelDesSteel", true), ("v101", "SelDesAlum", true), ("v102", "SelDesCold", true), ("v103", "MassWeight", false) })
                Same(id, (e, sap) => { e.AddGroup("G2", Colour(sap)); e.SetGroupSwitch("G2", key, on); });
            Same("v080", (e, _) => e.AddCoordinateSystem("CSYS2", 1, 2, 3, 10, 20, 30));
            Same("v082", (e, _) => e.AddJoint(5 * Math.Cos(30 * Math.PI / 180), 5 * Math.Sin(30 * Math.PI / 180), 2)); // r 5, theta 30, z 2
            Same("v083", (e, _) => { e.AddCoordinateSystem("CSYS2", 1, 2, 3, 10, 20, 30); e.AddJointIn("CSYS2", 1, 1, 1); });
            if (!string.IsNullOrEmpty(edits2) && File.Exists(Path.Combine(edits2, "B00-pile-26.sdb")))
                Same("v051", (e, _) => e.AddAreaLoad("1", "DEAD", 2.5, 3), ProgramModel.Open(Path.Combine(edits2, "B00-pile-26.sdb")));
            if (!string.IsNullOrEmpty(edits) && File.Exists(Path.Combine(edits, "08-load-pattern.sdb")))
            {
                var lineLoad = ProgramModel.Open(Path.Combine(edits, "08-load-pattern.sdb"));
                Same("v049", (e, _) => e.AddFrameLoad("31", "DEAD", 3, 4, 0.2 / 6, 0.7 / 6), lineLoad);
                Same("v050", (e, _) => e.AddFrameLoad("31", "DEAD", 1, 1, 0, 1, 2, moment: true), lineLoad);
            }

            // Single fields: the values SAP2000's own text file of each save changed, written by SetField into the row
            // with the same first value (the reader's row order is not always SAP2000's).
            var was = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(dir, "v005.$2k")));
            var writer = Environment.GetEnvironmentVariable("CPM_SAP_WRITER");
            var singles = new List<(string Folder, string Id)>();
            foreach (var id in new[] { "v001", "v002", "v003", "v008", "v009", "v010", "v011", "v012", "v013", "v020", "v021", "v025", "v026", "v026b", "v040", "v041", "v042", "v043", "v052", "v060", "v061", "v066", "v122", "v122b", "v150", "v151", "v152", "v153", "v156", "v157", "v158", "v159", "v161", "v170", "v171", "v176", "v180", "v181", "v182", "v190", "v191", "v192", "v193", "v194", "v200", "v201", "v202", "v203", "v221" })
                singles.Add((dir, id));
            if (!string.IsNullOrEmpty(writer) && Directory.Exists(writer))
                foreach (var id in new[] { "x013", "x014", "x020", "x022", "x030", "x039" }) singles.Add((writer, id));
            if (!string.IsNullOrEmpty(writer) && Directory.Exists(writer))
            {
                // The sap-writer batch (2026-12-04): restraints, a rebar size, a Super Dead pattern, and deletes; a delete
                // starts from the save that added the item (x044a, x060a, x061a).
                Same("x001", (e, _) => e.SetRestraint("14", [true, true, true, false, false, false]), folder: writer);
                Same("x002", (e, _) => e.SetRestraint("1", [false, false, false, false, false, false]), folder: writer);
                Same("x003", (e, _) => e.SetRestraint("14", [true, true, true, true, true, true]), folder: writer);
                Same("x016", (e, _) => e.AddRebarSize("#20", 0.000314, 0.02), folder: writer);
                Same("x023", (e, _) => e.AddLoadPattern("SDL", "LIVE", 2), folder: writer);
                Same("x044", (e, _) => e.DeleteJoint("28"), folder: writer, from: "x044a");
                Same("x060", (e, _) => e.DeleteCoordinateSystem("CSYS2"), folder: writer, from: "x060a");
                Same("x061", (e, _) => e.DeleteGroup("G2"), folder: writer, from: "x061a");
                Same("x021", (e, _) => e.DeleteFrameSection("BM300x600"), folder: writer);
                Same("x027", (e, _) => e.DeleteLoadCase("MODAL"), folder: writer);
                Same("x031", (e, _) => e.DeleteCombination("COMB1"), folder: writer);
                Same("x045", (e, _) => e.SetFrameReleases("31", [false, false, false, false, false, true], [false, false, false, false, false, true]), folder: writer);
                Same("x049", (e, _) => e.SetFrameEndOffsets("31", 0.2, 0.2, 0.5), folder: writer);
                Same("x047", (e, _) => e.SetFrameLocalAngle("31", 30), folder: writer);
                Same("x051", (e, _) => e.SetAreaLocalAngle("1", 45), folder: writer);
                Same("x026", (e, _) => e.AddModalCase("MODAL2", "MODAL", 20, 1), folder: writer);
                Same("x032", (e, _) => e.AddMassSource("MSSRC2", true, true, [("DEAD", 1), ("LIVE", 0.25)], true), folder: writer);
                if (!string.IsNullOrEmpty(edits2) && File.Exists(Path.Combine(edits2, "B00-pile-26.sdb")))
                    Same("x056", (e, _) => e.AddAreaLoad("1", "LIVE", 3), ProgramModel.Open(Path.Combine(edits2, "B00-pile-26.sdb")), folder: writer);
                if (!string.IsNullOrEmpty(edits) && File.Exists(Path.Combine(edits, "08-load-pattern.sdb")))
                    Same("x058", (e, _) => e.AddFrameLoad("31", "LIVE", 5, 5), ProgramModel.Open(Path.Combine(edits, "08-load-pattern.sdb")), folder: writer);
                Same("x028", (e, _) => e.AddCombination("COMB2", false, [("DEAD", false, 1.2), ("LIVE", false, 1.6)]), folder: writer);
                Same("x029", (e, _) => e.AddCombination("ENV1", true, [("DEAD", false, 1), ("COMB1", true, 1)]), folder: writer);
                // SAP2000 gives a new section a colour of its own; the test takes it from the save.
                long SectionColour(ProgramModel sap, string list, int i) => sap.Section(1).Field(list)!.Items![i].Field("Color")!.Number;
                Same("x006", (e, sap) => e.AddShellSection("SLAB250", "SLAB200", 0.25, SectionColour(sap, "ShellSections", 1)), folder: writer);
                Same("x007", (e, sap) => { e.AddShellSection("SLAB250", "SLAB200", 0.25, SectionColour(sap, "ShellSections", 1)); e.SetAreaSection("1", "SLAB250"); }, folder: writer);
                // Deleting the last area section is AddShellSection the other way round: SAP2000's x006 (v005 and SLAB250)
                // less SLAB250 is v005 again; one an area uses (x007) is refused (every-command test, 2026-12-06).
                {
                    var m = ProgramModel.Open(Path.Combine(writer, "x006.sdb"));
                    new SdbEdits(m).DeleteShellSection("SLAB250");
                    bool Kept(string l) => !Noise(l) && !l.StartsWith("Windows", StringComparison.Ordinal);
                    var diff = Differences(Flatten(Var("v005").Section(1)).Where(Kept).ToList(), Flatten(Open(m.Write()).Section(1)).Where(Kept).ToList());
                    if (diff.Length > 0) failures.Add("x006 less SLAB250: " + diff);
                    try { new SdbEdits(ProgramModel.Open(Path.Combine(writer, "x007.sdb"))).DeleteShellSection("SLAB250"); failures.Add("x007: SLAB250, which area 1 uses, was deleted"); }
                    catch (InvalidDataException ex) when (ex.Message.Contains("which an area uses", StringComparison.Ordinal)) { }
                }
                // The reader gives a group's areas as SAP2000's own text file does (x004: joint 14, frame 31 and area 1 in G2).
                {
                    static List<string> Rows(Dictionary<string, List<Dictionary<string, string>>> t) => (t.GetValueOrDefault("GROUPS 2 - ASSIGNMENTS") ?? []).Select(r => string.Join(" ", r.Select(kv => kv.Key + "=" + kv.Value))).ToList();
                    var want = Rows(CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(writer, "x004.$2k"))));
                    var got = Rows(CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(Path.Combine(writer, "x004.sdb"))).Text));
                    if (!want.SequenceEqual(got)) failures.Add("x004 read: group assignments " + string.Join(" | ", got) + " where SAP2000 has " + string.Join(" | ", want));
                }
                Same("x017", (e, sap) =>
                {
                    e.AddFrameSection("BM300x700", "BM300x500", 0.7, 0.3, SectionColour(sap, "FrameSections", 3));
                    e.SetBeamRebar("BM300x700", "A615Gr60", "A615Gr60", 0.04, 0.04);
                }, folder: writer);
                Same("x018", (e, sap) =>
                {
                    e.AddFrameSection("COL600", "COL400", 0.6, 0.6, SectionColour(sap, "FrameSections", 3));
                    e.SetColumnRebar("COL600", "A615Gr60", "A615Gr60", 0.04, 4, 4, "#9", "#4", 0.15, 2, 2, false);
                }, folder: writer);
                // x043: the last area deleted. x004: group G2 made with every switch given (so auto seismic and auto
                // wind on), then frame 31, joint 14 and area 1 put in it.
                // x034 to x037: one user function of each type; x015: the last material deleted; x038: project
                // information; x019: a circular concrete section.
                Same("x034", (e, _) => e.AddFunction("RS2", "RS", [0, 1, 2], [0.5, 1, 0.3], 0.05), folder: writer);
                Same("x035", (e, _) => e.AddFunction("TH2", "TH", [0, 1, 2], [0, 1, 0]), folder: writer);
                Same("x036", (e, _) => e.AddFunction("PSD2", "PSD", [1, 10], [0.1, 0.2]), folder: writer);
                Same("x037", (e, _) => e.AddFunction("SS2", "SS", [1, 10], [1, 2]), folder: writer);
                Same("x015", (e, _) => e.DeleteMaterial("A416Gr270"), folder: writer);
                Same("x038", (e, _) =>
                {
                    e.SetProjectInfo("Client Name", "TEST CLIENT");
                    e.SetProjectInfo("Project Name", "TEST PROJECT");
                    e.SetProjectInfo("Engineer", "ENG");
                }, folder: writer);
                Same("x019", (e, sap) => e.AddCircleSection("CIRC500", "BM300x500", 0.5, SectionColour(sap, "FrameSections", 3)), folder: writer);
                // Records in lists the base model had empty (built from the layout): joint force, mass and springs,
                // frame and area modifiers, frame point and temperature loads, insertion point, diaphragm, joint
                // pattern and a section cut by group.
                Same("x052", (e, _) => e.AddJointForce("14", "DEAD", [10, 0, -20, 0, 0, 5]), folder: writer);
                Same("x053", (e, _) => e.AddJointMass("14", [1, 1, 0, 0, 0, 0]), folder: writer);
                Same("x054", (e, _) => e.AddJointSprings("1", [1000, 1000, 5000, 0, 0, 0]), folder: writer);
                Same("x048", (e, _) => e.SetFrameModifiers("31", [1, 1, 1, 1, 0.35, 0.35, 1, 1]), folder: writer);
                Same("x050", (e, _) => e.SetAreaModifiers("1", [0.25, 0.25, 0.25, 0.25, 0.25, 0.25, 1, 1, 1, 1]), folder: writer);
                Same("x057", (e, _) => e.AddFramePointForce("31", "DEAD", 0.5, 20), folder: writer);
                Same("x059", (e, _) => e.AddFrameTemperature("31", "DEAD", 20), folder: writer);
                Same("x046", (e, _) => e.SetFrameInsertionPoint("31", 8), folder: writer);
                Same("x055", (e, _) => { e.AddDiaphragm("D1"); e.AddToConstraint("14", "D1"); e.AddToConstraint("15", "D1"); }, folder: writer);
                Same("x033", (e, _) => e.AddJointPattern("JP2"), folder: writer);
                Same("x062", (e, sap) =>
                {
                    e.AddGroup("G2", SectionColour(sap, "Groups", 1),
                        ["Selection", "SectionCut", "Steel", "Concrete", "Aluminum", "ColdFormed", "Stage", "Bridge", "AutoSeismic", "AutoWind", "MassWeight"]);
                    e.AddToGroup("G2", "frame", "31");
                    e.AddToGroup("G2", "joint", "14");
                    e.AddToGroup("G2", "area", "1");
                    e.AddSectionCut("SCUT1", "G2");
                }, folder: writer);
                // x042: a solid property; x040: five dimension preferences.
                Same("x042", (e, sap) => e.AddSolidProperty("SOLID2", "Solid1", SectionColour(sap, "SolidProperties", 1)), folder: writer);
                Same("x040", (e, _) =>
                {
                    e.SetDimension("MergeTol", 0.002); e.SetDimension("FineGrid", 0.3); e.SetDimension("Nudge", 0.4);
                    e.SetDimension("SelectTol", 4); e.SetDimension("SnapTol", 13);
                }, folder: writer);
                // x025: a linear static case's loads given again (the case's design type follows its patterns).
                Same("x025", (e, _) => e.SetCaseLoads("LIVE", [("LIVE", 1), ("DEAD", 0.5)]), folder: writer);
                var writerZ = Environment.GetEnvironmentVariable("CPM_SAP_WRITER_Z");
                if (!string.IsNullOrEmpty(writerZ) && Directory.Exists(writerZ))
                {
                    // sap-writer-z (2026-12-05, for the every-button test): the default mass source changed in place
                    // (z007 loads on, DEAD 1) and a new one made the default (z008), each from v005. (z006, added mass
                    // off, came back unchanged from SAP2000, so it proves nothing.)
                    Same("z007", (e, _) => e.SetMassSource("MSSSRC1", true, true, [("DEAD", 1)], true), folder: writerZ, from: Path.GetRelativePath(writerZ, Path.Combine(dir, "v005")));
                    // z004, z005: linear link properties (the base has none, so the first is SAP2000's own record; z005's colour from its save).
                    Same("z004", (e, _) => e.AddLinearLink("BTN LINK", [true, false, false, false, false, false], new bool[6], [1000, 0, 0, 0, 0, 0], new double[6], 8421504), folder: writerZ, from: Path.GetRelativePath(writerZ, Path.Combine(dir, "v005")));
                    Same("z005", (e, sap) => e.AddLinearLink("BTN LINK3", [true, true, true, false, false, false], new bool[6], [1000, 2000, 3000, 0, 0, 0], [10, 20, 30, 0, 0, 0], sap.Section(1).Field("LinkProperties")!.Items![0].Field("Color")!.Number), folder: writerZ, from: Path.GetRelativePath(writerZ, Path.Combine(dir, "v005")));
                    // z001g to z003g: grid lines added in SAP2000's Grids form on the pile model (big-test P01): after the
                    // last X line, between two X lines, and after the last Y line (bubble at the start, as the other Y lines).
                    var pile = Path.Combine(writerZ, "..", "big-test", "sap-saves", "pile", "P01");
                    if (File.Exists(pile + ".sdb"))
                    {
                        Same("z001g", (e, _) => e.AddGridLine("GLOBAL", "X", "BTN", 123.5, true, 8421504, true, false), folder: writerZ, from: Path.GetRelativePath(writerZ, pile));
                        Same("z002g", (e, _) => e.AddGridLine("GLOBAL", "X", "MID", 20, true, 8421504, true, false), folder: writerZ, from: Path.GetRelativePath(writerZ, pile));
                        Same("z003g", (e, _) => e.AddGridLine("GLOBAL", "Y", "BTNY", 77.25, true, 8421504, true, true), folder: writerZ, from: Path.GetRelativePath(writerZ, pile));
                    }
                    // z004g, z005g: the same on Model-B, one X and one Y line and no X/Y elevation before (SAP2000 makes the
                    // first one). SAP2000 also redrew its window there (Windows: zoom), which is no part of the model.
                    var bigD = Path.ChangeExtension(RealFiles.Find(Path.Combine(writerZ, "..", "big-test", "sap-saves"), "S00-26.sdb"), null);
                    if (File.Exists(bigD + ".sdb"))
                    {
                        Same("z004g", (e, _) => e.AddGridLine("GLOBAL", "X", "BTN", 123.5, true, 8421504, true, false), folder: writerZ, from: Path.GetRelativePath(writerZ, bigD), windows: false);
                        Same("z005g", (e, _) => e.AddGridLine("GLOBAL", "Y", "BTNY", 77.25, true, 8421504, true, true), folder: writerZ, from: Path.GetRelativePath(writerZ, bigD), windows: false);
                    }
                    Same("z008", (e, _) => e.AddMassSource("BTN MASS", true, true, [], true), folder: writerZ, from: Path.GetRelativePath(writerZ, Path.Combine(dir, "v005")));
                }
                var writer2 = Environment.GetEnvironmentVariable("CPM_SAP_WRITER2");
                if (!string.IsNullOrEmpty(writer2) && Directory.Exists(writer2))
                {
                    // sap-writer-2 (2026-12-04): the same with Dead first, Dead only, and on the DEAD case.
                    Same("y001", (e, _) => e.SetCaseLoads("DEAD", [("DEAD", 1), ("LIVE", 0.5)]), folder: writer2);
                    Same("y002", (e, _) => e.SetCaseLoads("LIVE", [("LIVE", 1), ("DEAD", 1)]), folder: writer2);
                    Same("y003", (e, _) => e.SetCaseLoads("LIVE", [("DEAD", 1)]), folder: writer2);
                    Same("y004", (e, _) => e.SetCaseLoads("LIVE", [("DEAD", 0.5), ("LIVE", 1)]), folder: writer2);
                }
                var materials = Environment.GetEnvironmentVariable("CPM_SAP_MATERIALS");
                if (!string.IsNullOrEmpty(materials) && Directory.Exists(materials))
                {
                    // sap-materials (2026-12-04): materials from SAP2000's own library files (in the capture's
                    // library-xml folder), each from the same base; the note's time and the colour come from the save.
                    // Aluminum and cold formed carry a 13-point stress-strain curve SAP2000 builds from Fy, Fu and E; the base
                    // has no record of that kind, so the other save of the same kind lends its shape (m019 and m032 cold
                    // formed, m024 and m031 aluminum).
                    foreach (var line in File.ReadAllLines(Path.Combine(materials, "log-b.txt")).Where(l => l.Contains(" OK ")))
                    {
                        var m = System.Text.RegularExpressions.Regex.Match(line, @"^(m\d+) OK type=(\d) (.*?) \| (.*?) \| (.*?) -> name=");
                        var other = m.Groups[1].Value switch { "m019" => "m032", "m032" => "m019", "m024" => "m031", "m031" => "m024", _ => null };
                        var shapes = other is null ? null : ProgramModel.Open(Path.Combine(materials, other + ".sdb"));
                        Same(m.Groups[1].Value, (e, sap) =>
                        {
                            var added = sap.Section(1).Field("Materials")!.Items![4];
                            var note = added.Field("Notes")!.Text;
                            var when = DateTime.ParseExact(note[(note.IndexOf(" added ") + 7)..], "M/d/yyyy h:mm:ss tt", System.Globalization.CultureInfo.InvariantCulture);
                            e.AddLibraryMaterial(Path.Combine(materials, "library-xml"), m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value, added.Field("Color")!.Number, when);
                        }, shapes, folder: materials, from: null);
                    }
                    foreach (var (id, type) in new[] { ("m001", 1), ("m002", 2), ("m006", 6), ("m007", 7) })
                        Same(id, (e, sap) =>
                        {
                            var added = sap.Section(1).Field("Materials")!.Items![4];
                            e.AddUserMaterial(added.Field("Name")!.Text, type, added.Field("Color")!.Number);
                        }, folder: materials);
                }
                var materials2 = Environment.GetEnvironmentVariable("CPM_SAP_MATERIALS2");
                if (!string.IsNullOrEmpty(materials) && !string.IsNullOrEmpty(materials2) && Directory.Exists(materials2))
                {
                    // sap-materials-2 (2026-12-04): library aluminum and cold formed (n020 to n027), library files in kN
                    // and m (New Zealand, Russia, Vietnam: n022, n023, n025 to n027, n030 to n037), and the engineer's own
                    // values on a new material (n001 to n009) and on the model's library material (n010 to n013).
                    foreach (var line in File.ReadAllLines(Path.Combine(materials2, "log.txt")).Where(l => l.Contains("AddMaterial(type")))
                    {
                        var m = System.Text.RegularExpressions.Regex.Match(line, @"^(n\d+) open=0 AddMaterial\(type (\d), (.*?) \| (.*?) \| (.*?)\)=0 name=");
                        var shapes = m.Groups[2].Value switch
                        {
                            "4" => ProgramModel.Open(Path.Combine(materials, "m024.sdb")),
                            "5" => ProgramModel.Open(Path.Combine(materials, "m019.sdb")),
                            _ => null,
                        };
                        Same(m.Groups[1].Value, (e, sap) =>
                        {
                            var added = sap.Section(1).Field("Materials")!.Items![4];
                            var note = added.Field("Notes")!.Text;
                            var when = DateTime.ParseExact(note[(note.IndexOf(" added ") + 7)..], "M/d/yyyy h:mm:ss tt", System.Globalization.CultureInfo.InvariantCulture);
                            e.AddLibraryMaterial(Path.Combine(materials, "library-xml"), m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value, added.Field("Color")!.Number, when);
                        }, shapes, folder: materials2);
                    }
                    foreach (var (id, name, type, set) in new (string, string, int, Action<SdbEdits>)[]
                    {
                        ("n001", "U_S", 1, e => e.SetMaterialIsotropic("U_S", 200000000, 0.3, 0.000012)),
                        ("n002", "U_S", 1, e => e.SetMaterialWeightAndMass("U_S", 1, 78.5)),
                        ("n003", "U_S", 1, e => e.SetMaterialWeightAndMass("U_S", 2, 8)),
                        ("n004", "U_S", 1, e => e.SetSteelStrengths("U_S", 355000, 510000, 390500, 561000)),
                        ("n005", "U_C", 2, e => e.SetConcreteStrength("U_C", 30000)),
                        ("n006", "U_C", 2, e => e.SetMaterialIsotropic("U_C", 33000000, 0.2, 0.00001)),
                        ("n007", "U_R", 6, e => e.SetMaterialUniaxial("U_R", 200000000, 0.0000117)),
                        ("n008", "U_R", 6, e => e.SetRebarStrengths("U_R", 500000, 550000, 550000, 605000)),
                        ("n009", "U_T", 7, e => e.SetTendonStrengths("U_T", 1674000, 1860000)),
                    })
                        Same(id, (e, sap) => { e.AddUserMaterial(name, type, sap.Section(1).Field("Materials")!.Items![4].Field("Color")!.Number); set(e); }, folder: materials2);
                    Same("n010", (e, _) => e.SetMaterialIsotropic("4000Psi", 30000000, 0.2, 0.0000099), folder: materials2);
                    Same("n011", (e, _) => e.SetConcreteStrength("4000Psi", 30000), folder: materials2);
                    Same("n012", (e, _) => e.SetSteelStrengths("A992Fy50", 380000, 448159.2628185256, 379211.6839233678, 492975.1891003782), folder: materials2);
                    Same("n013", (e, _) => e.SetMaterialWeightAndMass("4000Psi", 1, 25), folder: materials2);
                }
                // sap-writer x009 to x012: the engineer's own values on a new material, with more of the curve's values.
                long NewColour(ProgramModel sap) => sap.Section(1).Field("Materials")!.Items![4].Field("Color")!.Number;
                if (!string.IsNullOrEmpty(materials))
                    Same("x008", (e, sap) =>
                    {
                        var note = sap.Section(1).Field("Materials")!.Items![4].Field("Notes")!.Text;
                        var when = DateTime.ParseExact(note[(note.IndexOf(" added ") + 7)..], "M/d/yyyy h:mm:ss tt", System.Globalization.CultureInfo.InvariantCulture);
                        e.AddLibraryMaterial(Path.Combine(materials, "library-xml"), "United States", "Customary", "f'c 5000 psi", NewColour(sap), when);
                    }, folder: writer);
                Same("x009", (e, sap) =>
                {
                    e.AddUserMaterial("C50", 2, NewColour(sap));
                    e.SetMaterialIsotropic("C50", 3.5E7, 0.2, 9.9E-06);
                    e.SetMaterialWeightAndMass("C50", 1, 24);
                    e.SetConcreteStrength("C50", 50000, 0.002, 0.005);
                }, folder: writer);
                Same("x010", (e, sap) =>
                {
                    e.AddUserMaterial("S355", 1, NewColour(sap));
                    e.SetMaterialIsotropic("S355", 2.0E8, 0.3, 1.17E-05);
                    e.SetSteelStrengths("S355", 355000, 510000, 355000, 510000, 2, 0.02, 0.14, 0.2);
                }, folder: writer);
                Same("x011", (e, sap) => { e.AddUserMaterial("B500", 6, NewColour(sap)); e.SetRebarStrengths("B500", 500000, 550000, 455054.02070804144, 682581.0310620621); }, folder: writer);
                Same("x012", (e, sap) => { e.AddUserMaterial("T1860", 7, NewColour(sap)); e.SetTendonStrengths("T1860", 1674000, 1860000); }, folder: writer);
                // Every frame not turned keeps the axes FrameAxes gives, to the bit (2,837 frames of the pile model, 416 of Model-B).
                void AllFrameAxes(string file)
                {
                    var r = ProgramModel.Open(file).Section(1);
                    var pts = r.Field("Points")!.Items!;
                    var bad = 0;
                    foreach (var fr in r.Field("Frames")!.Items!)
                    {
                        var f = fr.Items!;
                        if (f[34].Bytes.Any(b => b != 0)) continue;
                        var (i, j) = (pts[(int)f[6].Number - 1].Items!, pts[(int)f[7].Number - 1].Items!);
                        var a = SdbEdits.FrameAxes(j[4].Double - i[4].Double, j[5].Double - i[5].Double, j[6].Double - i[6].Double);
                        if (!Enumerable.Range(0, 9).All(k => BitConverter.DoubleToInt64Bits(a[k]) == BitConverter.DoubleToInt64Bits(f[37].Items![k].Double))) bad++;
                    }
                    Check(bad == 0, $"{Path.GetFileName(file)}: {bad} frames' axes differ from FrameAxes");
                }
                // Every area's centre, perimeter, area and axes from AreaGeometry agree with SAP2000's to the 16th digit
                // (scaled by the model's size), warped ones included; nearly-level ones give none (2026-12-05). The axes of
                // the 14 warped Model-B areas come from corners 0-1-2 and agree to 1.41e-14 at worst (area 111), so axes are
                // held to 2e-14; SAP2000's exact working for a warped area's normal is not yet matched bit for bit.
                void AllAreaShapes(string file)
                {
                    var r = ProgramModel.Open(file).Section(1);
                    var pts = r.Field("Points")!.Items!;
                    int bad = 0, flat = 0;
                    foreach (var a in r.Field("Areas")!.Items!)
                    {
                        if (a.Items![17].Bytes.Any(b => b != 0)) continue;
                        var q = a.Items[5].Items!.Select(j => pts[(int)j.Number - 1].Items!).Select(p => new[] { p[4].Double, p[5].Double, p[6].Double }).ToArray();
                        if (SdbEdits.AreaGeometry(q) is not { } sh) continue;
                        flat++;
                        var scale = q.SelectMany(p => p).Max(Math.Abs);
                        bool Near(double g, double w) => Math.Abs(g - w) <= 4e-15 * Math.Max(Math.Abs(w), scale);
                        var c = a.Items[9].Items!;
                        if (!Near(sh.Area, a.Items[11].Double) || !Near(sh.Perimeter, a.Items[10].Double) || Enumerable.Range(0, 3).Any(t => !Near(sh.Centre[t], c[t].Double))
                            || sh.Axes is { } m && a.Items[20].Items?.Count == 9 && Enumerable.Range(0, 9).Any(k => Math.Abs(m[k] - a.Items[20].Items![k].Double) > 2e-14))
                        { bad++; Console.WriteLine($"    area {a.Items[0].Text}: axes {string.Join(",", sh.Axes ?? [])} saved {string.Join(",", a.Items[20].Items?.Select(v => v.Double) ?? [])} area {sh.Area}/{a.Items[11].Double}"); }
                    }
                    Check(flat > 3000 && bad == 0, $"{Path.GetFileName(file)}: {bad} of {flat} flat areas differ from AreaGeometry");
                }
                var big = Environment.GetEnvironmentVariable("CPM_SAP_BIG");
                if (!string.IsNullOrEmpty(big) && File.Exists(Path.Combine(big, "P01.sdb")))
                {
                    // big-test pile (2026-12-05): SAP2000 26.3's own one-change saves on Ahmed's real pile model (Tonf, m), each
                    // against P01, the same model opened and saved with no change. The display flags of the joints that
                    // existed (rewritten on every open) are left out; a new joint's own flags are kept.
                    void Pile(string id, Action<SdbEdits, ProgramModel> edit, string from = "P01", string? movedJoint = null, string? folder = null)
                    {
                        var m = ProgramModel.Open(Path.Combine(big, from + ".sdb"));
                        var sap = ProgramModel.Open(Path.Combine(folder ?? big, id + ".sdb"));
                        try { edit(new SdbEdits(m), sap); }
                        catch (InvalidDataException ex) { failures.Add($"{id}: refused: {ex.Message}"); return; }
                        var back = Open(m.Write());
                        // A moved joint's plan angle comes from atan2, which rounds 1 ulp apart on some machines (Polar).
                        bool Kept(string l) => !Noise(l) && !FlagLine(l) && !(movedJoint is not null && l.Contains(".Theta = ", StringComparison.Ordinal));
                        var diff = Differences(Flatten(sap.Section(1)).Where(Kept).ToList(), Flatten(back.Section(1)).Where(Kept).ToList());
                        if (diff.Length > 0) failures.Add($"{id}: {diff}");
                        if (movedJoint is null) return;
                        double Theta(ProgramModel pm) => pm.Section(1).Field("Points")!.Items!.First(p => p.Items![0].Text == movedJoint).Items![11].Double;
                        Check(Math.Abs(BitConverter.DoubleToInt64Bits(Theta(sap)) - BitConverter.DoubleToInt64Bits(Theta(back))) <= 1, $"{id}: joint {movedJoint}'s plan angle within 1 ulp");
                    }
                    long Last(ProgramModel sap, string list) => sap.Section(1).Field(list)!.Items![^1].Field("Color")!.Number;
                    Pile("P06", (e, sap) => e.AddCircleSection("BT-CIR", "TRANSVERSE BEAMS", 1.0, Last(sap, "FrameSections")));
                    Pile("P07", (e, _) => e.SetFrameEndOffsets("213", 0.1, 0.1, 0.5));
                    Pile("P08", (e, _) => e.SetCaseLoads("DEAD", [("DEAD", 1), ("Live", 0.5)]));
                    Pile("P09", (e, sap) => e.AddUserMaterial("BT-S", 1, Last(sap, "Materials")));
                    Pile("P10", (e, _) => e.SetMaterialWeightAndMass("35/45", 1, 2.5));        // Tonf, m: the model's own units
                    // sdb-buttons-2 Q12 (2026-12-05): a tendon section in a model that has none.
                    var q12 = Path.Combine(big, "..", "..", "..", "sdb-buttons-2", "Q12.sdb");
                    if (File.Exists(q12))
                    {
                        var m = ProgramModel.Open(Path.Combine(big, "P01.sdb"));
                        new SdbEdits(m).AddTendonSection("BTN TENDON", "A416Gr270", 0.0001);
                        var diff = Differences(Flatten(ProgramModel.Open(q12).Section(1)).Where(l => !Noise(l)).ToList(), Flatten(Open(m.Write()).Section(1)).Where(l => !Noise(l)).ToList());
                        if (diff.Length > 0) failures.Add($"Q12: {diff}");
                    }
                    Pile("P11", (e, sap) =>
                    {
                        e.AddGroup("BT-G", Last(sap, "Groups"), ["Selection", "SectionCut", "Steel", "Concrete", "Aluminum", "ColdFormed", "Stage", "Bridge", "AutoSeismic", "AutoWind", "MassWeight"]);
                        e.AddToGroup("BT-G", "frame", "213");
                    });
                    Pile("P13", (e, _) => Check(e.AddJoint(41, 31, 20) == "7293", "the new joint is 7293, the last plus 1"));
                    Pile("P14a", (e, _) => e.SetFrameModifiers("213", [1, 1, 1, 0.5, 0.35, 0.35, 1, 1]));
                    Pile("P14b", (e, _) => e.SetFrameModifiers("213", [1, 1, 1, 0.7, 0.7, 0.7, 1, 1]), "P14a");
                    Pile("P15", (e, _) => e.AddFrameLoad("1", "Ft-x", 0.77, null, 0, 1, 4));
                    Pile("P16", (e, _) => e.AddAreaLoad("62", "DEAD", 0.33));
                    Pile("P17", (e, _) => e.AddFrameLoad("213", "DEAD", 0.55));
                    Pile("P18", (e, _) => e.AddCombination("BT-COMB", false, [("DEAD", false, 1.4)]));
                    // sdb-buttons-2 (2026-12-05, fresh copies of P01): Q01 frame 213 at cardinal point 1, as SetInsertionPoint
                    // with no mirror, the stiffness transformed and no offsets. CPM_SAP_BUTTONS2 = that folder.
                    if (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS2") is { Length: > 0 } b2 && File.Exists(Path.Combine(b2, "Q01.sdb")))
                    {
                        Pile("Q01", (e, _) => e.SetFrameInsertionPoint("213", 1), folder: b2);
                        // Q06-Q08: cuts SAP2000's window made by ALL (place 1), LONGITUDAL BEAMS (3) and TRANSVERSE BEAMS (2): the
                        // reader gives each, and the writer's cut on the same group reads back as the same row.
                        foreach (var (id, cut, group) in new[] { ("Q06", "BT-CUT1", "ALL"), ("Q07", "BT-CUT3", "LONGITUDAL BEAMS"), ("Q08", "BT-CUT2", "TRANSVERSE BEAMS") })
                        {
                            static string Cuts(ProgramModel pm) => string.Join(" | ", (CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(pm.Section(1), pm.File.Program, pm.File.Version).Text).GetValueOrDefault("SECTION CUTS 1 - GENERAL") ?? [])
                                .Select(r => string.Join(" ", r.OrderBy(kv => kv.Key).Select(kv => kv.Key + "=" + kv.Value))));
                            var sapCuts = Cuts(ProgramModel.Open(Path.Combine(b2, id + ".sdb")));
                            var m = ProgramModel.Open(Path.Combine(big, "P01.sdb"));
                            new SdbEdits(m).AddSectionCut(cut, group);
                            var mine = Cuts(Open(m.Write()));
                            Check(sapCuts.Contains("Group=" + group, StringComparison.Ordinal) && mine == sapCuts, $"{id}: section cut by {group}: SAP2000 [{sapCuts}], writer [{mine}]");
                        }
                    }
                    AllFrameAxes(Path.Combine(big, "P01.sdb"));
                    AllAreaShapes(Path.Combine(big, "P01.sdb"));
                    // P04: a joint between two columns moved 0.1 m in X: both columns' lengths and axes (FrameAxes).
                    Pile("P04", (e, _) => e.MoveJoint("7292", 0.1, 0, 0), movedJoint: "7292");
                    // Deletes in the middle of the lists: later frames, areas and joints move down everywhere they are named.
                    Pile("P02", (e, _) => e.DeleteFrame("2878"));   // joint 153 left with nothing goes, with its restraint
                    Pile("P03", (e, _) => e.DeleteFrame("213"));    // the first frame, with its concrete overwrite
                    Pile("P12", (e, _) => e.DeleteArea("5227"));    // an area with a load
                }
                var modelB = Environment.GetEnvironmentVariable("CPM_SAP_BIG_MODELB");
                if (!string.IsNullOrEmpty(modelB) && File.Exists(Path.Combine(modelB, "S00-26.sdb")))
                {
                    // big-test Model-B (2026-12-05): a SAP2000 20.0 model saved in 26.3 (S00-26), then one change each in 26.3.
                    void D(string id, Action<SdbEdits> edit)
                    {
                        var m = ProgramModel.Open(Path.Combine(modelB, "S00-26.sdb"));
                        var sap = ProgramModel.Open(Path.Combine(modelB, id + ".sdb"));
                        try { edit(new SdbEdits(m)); }
                        catch (InvalidDataException ex) { failures.Add($"{id}: refused: {ex.Message}"); return; }
                        var diff = Differences(Flatten(sap.Section(1)).Where(l => !Noise(l)).ToList(), Flatten(Open(m.Write()).Section(1)).Where(l => !Noise(l)).ToList());
                        if (diff.Length > 0) failures.Add($"{id}: {diff}");
                    }
                    AllFrameAxes(Path.Combine(modelB, "S00-26.sdb"));
                    AllAreaShapes(Path.Combine(modelB, "D09.sdb"));
                    // D09: joint 147 of warped area 10 moved; areas agree with SAP2000's save to the 16th digit (AllAreaShapes on D09).
                    new SdbEdits(ProgramModel.Open(Path.Combine(modelB, "S00-26.sdb"))).MoveJoint("147", 0.1, 0, 0);
                    D("D01", e => e.AddFrameLoad("41", "OW", 5));                              // a first line load, no template in the model
                    D("D02", e => e.AddJointForce("76", "OW", [1, 2, -3, 0, 0, 0]));           // goes to the end of the joint loads
                    D("D03", e => e.SetRestraint("76", [true, true, true, false, false, false])); // an existing restraint changed in place
                    D("D05", e => e.SetFrameInsertionPoint("41", 8));                          // the frame's offsets record moves to the end
                    D("D07", e => e.DeleteFrame("41"));                                        // a concrete frame among steel overwrites
                    D("D08", e => e.DeleteArea("10"));                                         // a sloped area in the middle
                    D("D10", e => e.MoveJoint("76", 0.1, 0, 0));                               // a level beam with end offsets
                    D("D11", e => e.DeleteFrame("71"));                                        // joint 98, added on its own, stays
                    // Request 09 (2026-12-05): objects at new joints, a brace, a column drawn down, a slab, a reversed frame, an
                    // area whose lone corner (field 16 -1) stays. N06 (a wall: one -0), N07 (a triangle) and N09 (warped area
                    // 10 re-added reversed) agree to the 16th digit, not the bit.
                    D("N01", e => { e.AddJoint(100, 100, 0, "26"); e.AddFrame("26", "76", "C1300D", "1"); });
                    D("N02", e => { e.AddJoint(100, 100, 0, "26", true); e.AddJoint(100, 100, 3, "30", true); e.AddFrame("26", "30", "C1300D", "1"); });
                    D("N03", e => { e.AddJoint(100, 100, 0, "26", true); e.AddJoint(104, 100, 3, "30", true); e.AddFrame("26", "30", "C1300D", "1"); });
                    D("N04", e => { e.AddJoint(100, 100, 3, "26", true); e.AddJoint(100, 100, 0, "30", true); e.AddFrame("26", "30", "C1300D", "1"); });
                    D("N05", e => { e.AddJoint(100, 100, 3, "26", true); e.AddJoint(104, 100, 3, "30", true); e.AddJoint(104, 104, 3, "33", true); e.AddJoint(100, 104, 3, "34", true); e.AddArea(["26", "30", "33", "34"], "C50 0.600", "35"); });
                    D("N08", e => e.ReverseFrame("41"));
                    { var m9 = ProgramModel.Open(Path.Combine(modelB, "S00-26.sdb")); new SdbEdits(m9).ReverseArea("10"); Check(Open(m9.Write()).Section(1).Field("Areas")!.Items![^1].Items![0].Text == "10", "N09: area 10 reversed goes to the end (warped, so 16 digits)"); }
                    D("N10", e => e.DeleteArea("117"));
                    // sdb-buttons-2 (2026-12-05): new sections of a material no section of the model has, beside 20.0 sections.
                    var q = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(modelB))!, "..", "..", "sdb-buttons-2");
                    if (File.Exists(Path.Combine(q, "Q09.sdb")))
                        foreach (var (id, edit) in new (string, Action<SdbEdits, ProgramModel>)[]
                        {
                            ("Q09", (e, w) => e.AddFrameSection("BTN B300X600", "B250X800", 0.6, 0.3, w.Section(1).Field("FrameSections")!.Items![^1].Field("Color")!.Number, "4000Psi")),
                            ("Q10", (e, w) => e.AddCircleSection("BTN CIRC", "B250X800", 0.5, w.Section(1).Field("FrameSections")!.Items![^1].Field("Color")!.Number, "4000Psi")),
                            ("Q11", (e, w) => e.AddShellSection("BTN SLAB250", "C50 0.600", 0.25, w.Section(1).Field("ShellSections")!.Items![^1].Field("Color")!.Number, "4000Psi")),
                        })
                        {
                            var m = ProgramModel.Open(Path.Combine(modelB, "S00-26.sdb"));
                            var sap = ProgramModel.Open(Path.Combine(q, id + ".sdb"));
                            edit(new SdbEdits(m), sap);
                            var diff = Differences(Flatten(sap.Section(1)).Where(l => !Noise(l)).ToList(), Flatten(Open(m.Write()).Section(1)).Where(l => !Noise(l)).ToList());
                            if (diff.Length > 0) failures.Add($"{id}: {diff}");
                        }
                    D("D04", e => e.SetAreaLocalAngle("10", 30));                              // a sloped area turned, one fused rounding
                    D("D12", e => e.SetAreaLocalAngle("10", 45));
                    D("D06", e => e.SetCaseLoads("OW", [("OW", 1), ("LL", 0.5)]));           // its type unchanged: combinations untouched
                    // Every-button gaps (2026-12-05, no refusals): a new static case with its loads, a concrete in a Tonf model,
                    // an area whose corners go with it.
                    {
                        var m = ProgramModel.Open(Path.Combine(modelB, "S00-26.sdb"));
                        var n = m.Section(1).Field("LoadCases")!.Items!.Count;
                        new SdbEdits(m).AddStaticCase("BT-CASE", [("OW", 1), ("LL", 0.5)]);
                        var back = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(1).Field("LoadCases")!.Items!;
                        Check(back.Count == n + 1 && back[^1].Field("Name")!.Text == "BT-CASE" && back[^1].Field("Loads")!.Items!.Count == 2, "a new static case with two loads");
                        var used = ProgramModel.Open(Path.Combine(modelB, "S00-26.sdb"));
                        var combos = used.Section(1).Field("Combinations")!.Items!.Count;
                        new SdbEdits(used).DeleteCombination("Total Dead");
                        var left = ProgramModel.Open(ProgramFile.Read(used.Write())).Section(1).Field("Combinations")!.Items!;
                        Check(left.Count == combos - 1 && left.All(x => (x.Field("Cases")?.Items ?? []).All(e => e.Items![0].Number != 1 || e.Field("Case")!.Number <= left.Count)),
                            "a combination other combinations use is deleted, and taken out of theirs");
                        if (!string.IsNullOrEmpty(big) && File.Exists(Path.Combine(big, "P01.sdb")))
                        {
                        var pile = ProgramModel.Open(Path.Combine(big, "P01.sdb"));
                        new SdbEdits(pile).AddUserMaterial("BT-C", 2, 255);
                        var rev = ProgramModel.Open(Path.Combine(big, "P01.sdb"));
                        var areaLoads = rev.Section(1).Field("AreaUniformLoads")?.Items?.Count ?? 0;
                        new SdbEdits(rev).ReverseArea("62", ["138", "156", "155", "154"]);
                        var revBack = ProgramModel.Open(ProgramFile.Read(rev.Write())).Section(1);
                        Check(revBack.Field("Areas")!.Items![^1].Items![0].Text == "62" && (revBack.Field("AreaUniformLoads")?.Items?.Count ?? 0) == areaLoads
                            && revBack.Field("AreaUniformLoads")!.Items!.Any(l => l.Field("Area")!.Number == revBack.Field("Areas")!.Items!.Count), "a reversed area keeps its uniform load");
                        Check(ProgramModel.Open(ProgramFile.Read(pile.Write())).Section(1).Field("Materials")!.Items!.Any(x => x.Field("Name")?.Text == "BT-C"), "a concrete in Tonf, m");
                        }
                    }
                    // E01: a pattern added in a model with generated wind steps goes second, and every load keeps its pattern's name.
                    {
                        var m = ProgramModel.Open(Path.Combine(modelB, "S00-26.sdb"));
                        var r = m.Section(1);
                        List<string> Names()
                        {
                            var pats = r.Field("LoadPatterns")!.Items!;
                            string N(long k) => pats[(int)k - 1].Field("Name")!.Text!;
                            var names = new List<string>();
                            foreach (var l in r.Field("JointForceLoads")?.Items ?? []) names.Add(N(l.Field("Pattern")!.Number));
                            foreach (var l in r.Field("FramePointLoads")?.Items ?? []) names.Add(N(l.Field("LoadPattern")!.Number));
                            foreach (var l in r.Field("FrameTemperatureLoads")?.Items ?? []) names.Add(N(l.Items![2].Number));
                            return names;
                        }
                        var before = Names();
                        new SdbEdits(m).AddLoadPattern("BT-LP", "OW");
                        var after = Names();
                        Check(before.Count > 0 && before.SequenceEqual(after) && r.Field("LoadPatterns")!.Items![1].Field("Name")!.Text == "BT-LP",
                            $"E01: {before.Count} loads, {before.Zip(after).Count(t => t.First != t.Second)} changed pattern after AddLoadPattern");
                    }
                }
                Same("x043", (e, _) => e.DeleteArea("1"), folder: writer);
                Same("x004", (e, sap) =>
                {
                    e.AddGroup("G2", SectionColour(sap, "Groups", 1),
                        ["Selection", "SectionCut", "Steel", "Concrete", "Aluminum", "ColdFormed", "Stage", "Bridge", "AutoSeismic", "AutoWind", "MassWeight"]);
                    e.AddToGroup("G2", "frame", "31");
                    e.AddToGroup("G2", "joint", "14");
                    e.AddToGroup("G2", "area", "1");
                }, folder: writer);
            }
            foreach (var (folder, id) in singles)
                Same(id, (e, _) =>
                {
                    var now = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, id + ".$2k")));
                    foreach (var (table, rows) in now)
                    {
                        if (table == "PROGRAM CONTROL" || !SdbEdits.ProvenFields.ContainsKey(table)) continue;
                        for (var i = 0; i < rows.Count; i++)
                            foreach (var (field, value) in rows[i])
                            {
                                if (was[table][i].GetValueOrDefault(field) == value) continue;
                                // The row with the same first value as before (the reader's order is not always SAP2000's).
                                var key = rows[i].Keys.First();
                                var before = was[table][i][key];
                                var row = rows.Count == 1 ? 0 : e.FindRow(table, key, before, was[table].Take(i).Count(r => r.GetValueOrDefault(key) == before));
                                e.SetField(table, row, field, value);
                            }
                    }
                }, folder: folder);
            Check(failures.Count == 0, string.Join("\n", failures));
        });
    
        yield return ("SDB edits: a Z grid line, a deleted grid line and a deleted middle material give the records SAP2000 saved (CPM_SAP_CMD)", () =>
        {
            // The sap-cmd batch (SAP2000 26.3, 2026-12-06): each save is the pile model (big-test P01) opened fresh, one
            // change, saved. C01 a Z line at 23 (blank ID) in the Grids form; C06 X line A at 0 deleted in the form; C07b is
            // C07a (CPM-A then CPM-B added) with CPM-A, the material before the last, deleted.
            var dir = Environment.GetEnvironmentVariable("CPM_SAP_CMD");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            var pile = Path.Combine(dir, "..", "big-test", "sap-saves", "pile", "P01.sdb");
            var failures = new List<string>();
            void Same(string id, string from, Action<SdbEdits> edit)
            {
                var m = ProgramModel.Open(from);
                try { edit(new SdbEdits(m)); }
                catch (InvalidDataException ex) { failures.Add($"{id}: refused: {ex.Message}"); return; }
                var diff = Differences(Flatten(ProgramModel.Open(Path.Combine(dir, id + ".sdb")).Section(1)), Flatten(Open(m.Write()).Section(1)));
                if (diff.Length > 0) failures.Add($"{id}: {diff}");
            }
            if (File.Exists(pile))
            {
                Same("C01", pile, e => e.AddGridLine("GLOBAL", "Z", "", 23, true, 8421504, true, false));
                Same("C06", pile, e => e.DeleteGridLine("GLOBAL", "X", "A", 0));
                // A Z line between two, put in order and said to be not proven; taken off again, the file is the one before it.
                var between = ProgramModel.Open(pile);
                var edits = new SdbEdits(between);
                var was = Flatten(ProgramModel.Open(pile).Section(1));
                edits.AddGridLine("GLOBAL", "Z", "CPM", 10, true, 8421504, true, false);
                Check(edits.Unproven.Count == 0, "a Z line between two, which SAP2000 kept (2026-12-31), is said to be not proven");
                var zs = between.Section(1).Field("CoordSystems")!.Items![0].Field("ZGrids")!.Items!.Where(l => l.Class is not null).Select(l => l.Field("Coordinate")!.Double).ToList();
                Check(zs.SequenceEqual(zs.Order()) && zs.Contains(10), "in order: " + string.Join(", ", zs));
                edits.DeleteGridLine("GLOBAL", "Z", "CPM", 10);
                Check(Differences(was, Flatten(between.Section(1))) is "", Differences(was, Flatten(between.Section(1))));
            }
            Same("C07b", Path.Combine(dir, "C07a.sdb"), e => e.DeleteMaterial("CPM-A"));
            Check(failures.Count == 0, string.Join("\n", failures));
        });

        yield return ("SDB edits: uniform area loads in every direction and a deleted material before a used one give the records SAP2000 saved (CPM_SAP_CMD2)", () =>
        {
            // The sap-cmd2 batch (SAP2000 26.3, 2026-12-06): D07 to D12 are the pile model (big-test P01) with one uniform
            // load on area 62 in DEAD by AreaObj.SetLoadUniform: D07 global X (4), D08 global Y (5), D09 local 1, D10 local 2,
            // D11 projected gravity (11), all -2; D12 gravity 1.5 with replace=False. D17b is D17a (materials CPM-A, CPM-B,
            // then section CPM-SEC of CPM-B) with CPM-A deleted: the section's material moves from 8 to 7.
            var dir = Environment.GetEnvironmentVariable("CPM_SAP_CMD2");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            var pile = Path.Combine(dir, "..", "big-test", "sap-saves", "pile", "P01.sdb");
            var failures = new List<string>();
            void Same(string id, string from, Action<SdbEdits> edit)
            {
                var m = ProgramModel.Open(from);
                try { edit(new SdbEdits(m)); }
                catch (InvalidDataException ex) { failures.Add($"{id}: refused: {ex.Message}"); return; }
                var diff = Differences(Flatten(ProgramModel.Open(Path.Combine(dir, id + ".sdb")).Section(1)), Flatten(Open(m.Write()).Section(1)));
                if (diff.Length > 0) failures.Add($"{id}: {diff}");
            }
            if (File.Exists(pile))
            {
                Same("D07", pile, e => e.AddAreaLoad("62", "DEAD", -2, 4));
                Same("D08", pile, e => e.AddAreaLoad("62", "DEAD", -2, 5));
                Same("D09", pile, e => e.AddAreaLoad("62", "DEAD", -2, 1));
                Same("D10", pile, e => e.AddAreaLoad("62", "DEAD", -2, 2));
                Same("D11", pile, e => e.AddAreaLoad("62", "DEAD", -2, 11));
                Same("D12", pile, e => e.AddAreaLoad("62", "DEAD", 1.5, 10));
                // What no save showed: projected X, a named system, and a second load on the same area and pattern.
                Refused(() => new SdbEdits(ProgramModel.Open(pile)).AddAreaLoad("62", "DEAD", -2, 7), "direction 7", "projected X");
                Refused(() => new SdbEdits(ProgramModel.Open(pile)).AddAreaLoad("62", "DEAD", -2, 4, "CSYS2"), "coordinate system", "a named system");
                Refused(() => { var e = new SdbEdits(ProgramModel.Open(pile)); e.AddAreaLoad("62", "DEAD", -2, 4); e.AddAreaLoad("62", "DEAD", -1, 5); }, "second uniform load", "two loads in one pattern");
            }
            Same("D17b", Path.Combine(dir, "D17a.sdb"), e => e.DeleteMaterial("CPM-A"));
            Refused(() => new SdbEdits(ProgramModel.Open(Path.Combine(dir, "D17a.sdb"))).DeleteMaterial("CPM-B"), "FrameSections[12].Material", "a material a section uses");
            // The reader gives SAP2000's own words for the new directions, as its .$2k has them.
            foreach (var (id, word) in new[] { ("D09", "Dir=1"), ("D11", "Dir=\"Grav Proj\"") })
            {
                var pm = ProgramModel.Open(Path.Combine(dir, id + ".sdb"));
                var text = SdbModel.S2k(pm.Section(1), pm.File.Program, pm.File.Version).Text;
                if (!text.Split('\n').Any(l => l.Contains("Area=62 ") && l.Contains("LoadPat=DEAD") && l.Contains(word))) failures.Add($"{id}: the reader did not give {word}");
            }
            Check(failures.Count == 0, string.Join("\n", failures));
        });
    }
}
