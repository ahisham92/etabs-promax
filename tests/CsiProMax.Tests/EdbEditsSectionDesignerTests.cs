using System.Buffers.Binary;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Section designer sections and design strips written into an ETABS 23.2 model file without the program (Ahmed
/// 2026-12-04). Proven on ETABS 23.2's own saves of series 3 on Ahmed's PC (155b: an empty SD1 in 4000Psi through the
/// Section Designer table; the written file and ETABS's differ only in the colours ETABS cycles on every save and the
/// last digits of torsion constants it recomputes). The series is not in the public repo, only what it showed.
/// </summary>
static class EdbEditsSectionDesignerTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static readonly RecordLayouts Layouts = RecordLayouts.Shipped("ETABS");
    const int Version = 2305;

    static List<Value> Fields(IReadOnlyList<Field> fields)
    {
        var list = new List<Value>();
        foreach (var f in fields)
        {
            if (f.Kind == Kind.Named) list.AddRange(Fields(Layouts.Of(f.Name!, 0, Version)!));
            else if (f.Kind is Kind.Since or Kind.Before) { if ((Version >= f.Size) == (f.Kind == Kind.Since)) list.Add(new Value { Kind = Kind.Group, Name = f.Name, Items = Fields(f.Items!) }); }
            else list.Add(f.Kind switch
            {
                Kind.Double => new Value { Kind = f.Kind, Name = f.Name, Bytes = new byte[8] },
                Kind.Single => new Value { Kind = f.Kind, Name = f.Name, Bytes = new byte[4] },
                Kind.Text => new Value { Kind = f.Kind, Name = f.Name, Bytes = [] },
                Kind.Raw => new Value { Kind = f.Kind, Name = f.Name, Bytes = new byte[f.Size] },
                Kind.ListNoFlag => new Value { Kind = f.Kind, Name = f.Name, Items = [] },
                Kind.Group => new Value { Kind = f.Kind, Name = f.Name, Items = Fields(f.Items!) },
                Kind.GuidRecord => new Value { Kind = f.Kind, Name = f.Name, Class = RecordReader.NothingObject },
                _ => new Value { Kind = f.Kind, Name = f.Name },
            });
        }
        return list;
    }

    static Value Rec(string cls, int format, string? name = null) => new() { Kind = Kind.Record, Name = name, Class = cls, Format = format, Items = Fields(Layouts.Of(cls, format, Version)!) };
    static double D(Value v) => BinaryPrimitives.ReadDoubleLittleEndian(v.Bytes);
    static void Dbl(Value v, double d) { v.Bytes = new byte[8]; BinaryPrimitives.WriteDoubleLittleEndian(v.Bytes, d); }
    static ProgramModel Open(byte[] bytes) => ProgramModel.Open(ProgramFile.Read(bytes));

    static void Refused(Action edit, string why, string what)
    {
        try { edit(); }
        catch (InvalidDataException ex) { Check(ex.Message.Contains(why, StringComparison.Ordinal), what + ": " + ex.Message); return; }
        throw new Exception(what + ": not refused");
    }

    /// <summary>The shared test model with its COL400 given a concrete record of nine rebar layers, as every concrete
    /// section ETABS 23.2 writes has, and its material made a concrete.</summary>
    static ProgramModel Model()
    {
        var m = Open(EdbEditsTests.Model());
        m.Section(2).Field("Materials")!.Items![0].Field("Type")!.Number = 2;
        var col = m.Section(2).Field("FrameSections")!.Items![0];
        var concrete = Rec("ConcreteProperties", 6, "Concrete");
        concrete.Field("Layers")!.Items = Enumerable.Range(0, 9).Select(_ => Rec("S_RebarLayerNew", 2)).ToList();
        Dbl(concrete.Items![4], 50);
        concrete.Items[15].Number = 5;
        col.Items![col.Items.IndexOf(col.Field("Concrete")!)] = concrete;
        col.Items[57].Number = 1;
        col.Items[1].Bytes = System.Text.Encoding.UTF8.GetBytes("ImportedName");
        return Open(m.Write());
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("EDB edits (series 3): an empty section designer section, as ETABS keeps one made through its table", () =>
        {
            var m = Model();
            var before = m.Section(2).Field("FrameSections")!.Items!.Count;
            new EdbEdits(m).AddSdSection("SD1", "4000Psi");
            var back = Open(m.Write());
            var sections = back.Section(2).Field("FrameSections")!.Items!;
            Check(sections.Count == before + 1, "one frame section more, after the last");
            var sd = sections[^1];
            var f = sd.Items!;
            Check(f[0].Text == "SD1" && f[1].Text == "" && f[6].Number == 1 && f[8].Number == 13, "SD1, material 1, shape 13 (section designer)");
            Check(f[3].Text != sections[0].Items![3].Text, "a GUID of its own");
            Check(D(f[12]) == 900 && D(f[13]) == 600 && D(f[17]) == 600, "the program's 900 x 600 placeholder");
            Check(D(f[33]) == 540000 && D(f[35]) == 38032000000 && D(f[36]) == 36450000000 && D(f[37]) == 16200000000 && D(f[39]) == 450000, "its area, torsion, inertia and shear areas");
            Check(D(f[47]) == 259.8076211353316 && D(f[48]) == 173.20508075688772 && D(f[50]) == 0 && D(f[51]) == 0, "radii of gyration, no principal inertia");
            Check(f[57].Number == 0, "No Check/Design");
            Check(sd.Field("Polygons")!.Items is null && sd.Field("Rebars")!.Items is null && f[88].Number == 0 && f[90].Number == 0 && f[93].Number == 0, "no outline and no bars");
            var concrete = sd.Field("Concrete")!;
            Check(D(concrete.Items![4]) == 60 && concrete.Items[3].Number == 1 && concrete.Items[14].Number == 3 && concrete.Items[15].Number == 3, "the concrete record's defaults");
            var layers = concrete.Field("Layers")!.Items!;
            Check(layers.Take(6).All(l => D(l.Items![6]) == 48 && D(l.Items[8]) == 120) && layers.Skip(6).All(l => D(l.Items![6]) == 48 && D(l.Items[8]) == 144), "the rebar layers' 48/120 and 48/144");
            Check(D(sd.Field("TimeDependent")!.Items![1]) == 1, "notional size 1");
            Check(sections[0].Field("Concrete")!.Items![15].Number == 5 && sections[0].Items![8].Number == 8, "COL400 untouched");
            Check(back.Section(2).Field("SDSections")!.Items is null or { Count: 0 }, "the section designer list as it was");
            Refused(() => new EdbEdits(back).AddSdSection("SD1", "4000Psi"), "a second frame section named SD1", "a name used already");
            Refused(() => new EdbEdits(back).AddSdSection("SD2", "C99"), "no material C99", "a material the model lacks");
        });

        yield return ("EDB edits (series 3): a section designer section is refused without a concrete material or a concrete section to copy", () =>
        {
            var m = Model();
            m.Section(2).Field("Materials")!.Items![0].Field("Type")!.Number = 1;
            Refused(() => new EdbEdits(m).AddSdSection("SD1", "4000Psi"), "which is not a concrete", "a steel material");
            var plain = Open(EdbEditsTests.Model());
            plain.Section(2).Field("Materials")!.Items![0].Field("Type")!.Number = 2;
            Refused(() => new EdbEdits(plain).AddSdSection("SD1", "4000Psi"), "nothing to copy", "no concrete section with its rebar layers");
        });

        yield return ("EDB edits (series 4): a section designer section copied from one the program computed, with its shapes", () =>
        {
            var m = Model();
            new EdbEdits(m).AddSdSection("SD2", "4000Psi");
            var back = Open(m.Write());
            var shape = Rec("S_SDSection", 5);
            shape.Field("Name")!.Bytes = System.Text.Encoding.UTF8.GetBytes("SD2");
            shape.Field("NumShapes")!.Number = 1;
            var list = back.Section(2).Field("SDSections")!;
            list.Items = [shape];
            var sd2 = back.Section(2).Field("FrameSections")!.Items![^1];
            sd2.Items![88].Number = 1;
            sd2.Items[57].Number = 1;
            Dbl(sd2.Items[35], 3606665919.3452206);
            var again = Open(back.Write());
            new EdbEdits(again).AddSdSectionLike("SD3", "SD2");
            var last = Open(again.Write());
            var sections = last.Section(2).Field("FrameSections")!.Items!;
            var (a, b) = (sections[^2], sections[^1]);
            Check(b.Items![0].Text == "SD3" && b.Items[8].Number == 13 && D(b.Items[35]) == 3606665919.3452206 && b.Items[88].Number == 1, "SD3 with SD2's computed properties");
            Check(a.Items[57].Number == 1 && b.Items[57].Number == 2, "SD2 keeps place 1 in the section designer list, SD3 gets place 2");
            Check(b.Items[3].Text != a.Items![3].Text, "a GUID of its own");
            var shapes = last.Section(2).Field("SDSections")!.Items!;
            Check(shapes.Count == 2 && shapes[0].Field("Name")!.Text == "SD2" && shapes[1].Field("Name")!.Text == "SD3" && shapes[1].Field("NumShapes")!.Number == 1, "SD2's shapes copied as SD3's, after the last");
            Refused(() => new EdbEdits(last).AddSdSectionLike("SD4", "COL400"), "not a section designer section", "a section that is not SD");
            Refused(() => new EdbEdits(last).AddSdSectionLike("SD3", "SD2"), "a second frame section named SD3", "a name used already");
        });
        yield return ("EDB edits (strips 501-507): a design strip between two columns, its design values, stations and cuts, and the joints' connected objects", () =>
        {
            var m = Model();
            var materials = m.Section(2).Field("Materials")!.Items!;
            var rebar = materials[0].Clone();
            rebar.Field("Name")!.Bytes = System.Text.Encoding.UTF8.GetBytes("A615Gr60");
            rebar.Field("Type")!.Number = 6;
            materials.Add(rebar);
            // Columns under joints 1 and 3, from the base joint 7: the strip's ends stand on them.
            var frames = m.Section(4).Items![1].Items!;
            foreach (var (top, name) in new[] { (1, "C1"), (3, "C3") })
            {
                var column = frames[0].Clone();
                column.Items![1].Bytes = System.Text.Encoding.UTF8.GetBytes(name);
                column.Items[5].Items = [new Value { Kind = Kind.Int32, Number = 7 }, new Value { Kind = Kind.Int32, Number = top }];
                column.Items[7].Number = 1;
                frames.Add(column);
            }
            var back = Open(m.Write());
            var joints = back.Section(4).Items![0].Items!;
            var before = (joints[0].Items![14].Number, joints[2].Items![14].Number);
            Refused(() => new EdbEdits(back).AddStrip("CSA2", "1", "7", 1000, 1000), "on another level", "a strip from one level to another");
            Refused(() => new EdbEdits(back).AddStrip("CSA2", "1", "2", 1000, 1000), "no column stands", "a strip ending where no column is");
            new EdbEdits(back).AddStrip("CSA1", "1", "3", 1000, 1000);
            var again = Open(back.Write());
            var strip = again.Section(4).Items![5].Items!.Single();
            var f = strip.Items!;
            Check(f[0].Text == "CSA1" && f[1].Text == "" && f[2].Number == 1 && f[14].Number == 2, "CSA1, no GUID, the model's rebar material (2)");
            Check(string.Join(" ", f[6].Items!.Select(v => v.Number)) == "1 3", "from joint 1 to joint 3 by their places");
            Check(D(f[13]) == 750 && D(f[19]) == 24 && D(f[20]) == 24 && D(f[37]) == 1 && f[39].Number == 2 && f[40].Items!.Count == 2 && f[41].Items!.Count == 1, "the series' design values, two supports, one span");
            Check(f[33].Items!.Count == 10 && f[33].Items!.All(v => v.Number == 1), "ten flags set");
            var g = f[5].Items!.Single().Items!;
            Check(D(g[0]) == 0 && D(g[2]) == 12000 && D(g[4]) == 12000 && D(g[6]) == 1000 && D(g[9]) == 1000 && D(g[12]) == 3000 && D(g[13]) == 3000, "one segment, 12 m long, 1 m each side, at the level");
            // Columns at 0 and 12 m; the slab's corners at 6 m: two parts of 6 m, each in eight of 750.
            var st = g[11].Items!;
            Check(g[10].Number == 17 && st.Count == 17, "17 stations");
            Check(string.Join(" ", st.Select(s => D(s.Items![0]))) == string.Join(" ", Enumerable.Range(0, 17).Select(k => k * 750.0)), "every 750 from 0 to 12000");
            Check(string.Join(" ", st.Select(s => s.Items![7].Number)) == "6 0 0 0 0 0 0 0 2 0 0 0 0 0 0 0 6", "supports at the ends (6), the slab corner at 6 m (2)");
            Check(st[0].Items![4].Number == 1 && st[0].Items[5].Number == -1 && st[0].Items[6].Number == 1 && st[16].Items![4].Number == 2 && st[16].Items[5].Number == 1 && st[16].Items[6].Number == 2 && st[8].Items![5].Number == 1, "supports 1 and 2, span 1 between");
            var cut = st[1].Items![8].Items!;
            var e = cut[17].Items!;
            Check(D(cut[0]) == 746 && D(e[0]) == 746 && D(e[1]) == -1000 && D(e[3]) == 746 && D(e[4]) == 1000 && D(e[2]) == 3000, "a cut 4 before the station, from the right side to the left");
            Check(e[6].Number == 0 && e[7].Number == 0 && e[8].Number == 17658 && e[203].Number == 3 && e[204].Items!.Count == 3, "the whole width as a float (2000f), three empty checks");
            Check(D(st[1].Items![9].Items![0]) == 754, "the second cut 4 after");
            var j = again.Section(4).Items![0].Items!;
            Check(j[0].Items![14].Number == before.Item1 + 1 && j[2].Items![14].Number == before.Item2 + 1, "each end joint one connected object more");
            Check(j[0].Items![51].Items![44].Items![276].Items!.Last().Number == 43, "connected as a strip (43)");
            Refused(() => new EdbEdits(again).AddStrip("CSA1", "1", "3", 1000, 1000), "a second strip named CSA1", "a name used already");
            Refused(() => new EdbEdits(again).AddStrip("CSA2", "1", "3", 0, 1000), "no width", "a strip with no width");
        });
    }
}
