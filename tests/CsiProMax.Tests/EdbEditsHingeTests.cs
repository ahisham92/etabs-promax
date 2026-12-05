using System.Buffers.Binary;
using System.Text;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Hinges written into an ETABS 23.2 model file without the program (Ahmed 2026-12-04). The model is the one
/// <see cref="EdbEditsTests"/> builds from the shipped layouts, with a hinge property of the layout's own fields put in
/// where the test needs one. The rules were proven on ETABS 23.2's own saves on Ahmed's PC (162 of edit series 3 and
/// the hinge saves of series 4), which are not put in the public repo.
/// </summary>
static class EdbEditsHingeTests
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
    static void Put(Value owner, string field, Value record) => owner.Items![owner.Items.IndexOf(owner.Field(field)!)] = new Value { Kind = Kind.Record, Name = field, Class = record.Class, Format = record.Format, Items = record.Items };
    static Value Dbl(double d) { var v = new Value { Kind = Kind.Double, Bytes = new byte[8] }; BinaryPrimitives.WriteDoubleLittleEndian(v.Bytes, d); return v; }
    static List<Value> Doubles(int n) => Enumerable.Range(0, n).Select(_ => Dbl(0)).ToList();
    static string Numbers(Value list) => string.Join(" ", list.Items!.Select(v => v.Double.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));

    /// <summary>An axial P hinge as 162 showed its shape: the two kind numbers 1 and 2, symmetric, a curve of 13 points
    /// and three acceptance criteria each way.</summary>
    static Value AxialP(string name)
    {
        var h = Rec("HingeProperty", 3);
        h.Field("Guid")!.Bytes = Encoding.UTF8.GetBytes(Guid.NewGuid().ToString("D"));
        h.Field("Name")!.Bytes = Encoding.UTF8.GetBytes(name);
        h.Items![2].Number = 1; h.Items[3].Number = 2;
        var nonlinear = Rec("HingeNonlinearProperty", 5);
        nonlinear.Field("NPoints")!.Number = 13; nonlinear.Field("IsSymmetric")!.Number = 1;
        // Inside a nonlinear property a curve has no hysteresis of its own: the property's follows all its curves (I02 of batch I).
        var curve = new Value { Kind = Kind.Record, Class = "HingeSSCurve", Format = 2, Items = Fields(Layouts.Of("HingeSSCurve<HingeNonlinearProperty", 2, Version)!) };
        curve.Field("Displacement")!.Items = Doubles(13); curve.Field("Force")!.Items = Doubles(13);
        curve.Field("PositiveAcceptance")!.Items = Doubles(3); curve.Field("NegativeAcceptance")!.Items = Doubles(3);
        nonlinear.Field("Curves")!.Items = [curve];
        var type = nonlinear.Items!.IndexOf(nonlinear.Field("CurveType")!);
        nonlinear.Items[type - 1].Number = 1; nonlinear.Items[type].Number = 1;
        Put(h, "Nonlinear", nonlinear);
        return h;
    }

    static ProgramModel Open(byte[] bytes) => ProgramModel.Open(ProgramFile.Read(bytes));
    static List<Value>? Hinges(ProgramModel m) => m.Section(6).Items![11].Items;

    static ProgramModel WithHinge()
    {
        var m = Open(EdbEditsTests.Model());
        m.Section(6).Items![11].Items = [AxialP("H1")];
        return Open(m.Write());
    }

    /// <summary>The test model with frame 1 a beam and frame 2 made a column, both of concrete, each with its default
    /// hinge after the overwrites as ETABS 23.2 keeps it (410 of series 4).</summary>
    static ProgramModel Frames(int materialType = 2)
    {
        var m = Open(EdbEditsTests.Model());
        m.Section(2).Field("Materials")!.Items![0].Field("Type")!.Number = materialType;
        foreach (var section in m.Section(2).Field("FrameSections")!.Items!) section.Items![6].Number = 1;
        var frames = m.Section(4).Items![1].Items!;
        frames[1].Items![7].Number = 1;
        foreach (var frame in frames)
        {
            var assign = frame.Items![144];
            var own = Rec("HingeProperty", 10);
            Put(own, "ASCE4117", Rec("HingeASCE4117", 5));
            own.Items![1].Bytes = [0, 0, 0, 0, 0, 0, 0, 0];
            Put(assign, "Property", own);
        }
        return Open(m.Write());
    }

    static Value Assign(ProgramModel m, string frame) => m.Section(4).Items![1].Items!.First(f => f.Items![1].Text == frame).Items![144];

    static void Refused(Action edit, string why, string what)
    {
        try { edit(); }
        catch (InvalidDataException ex) { Check(ex.Message.Contains(why, StringComparison.Ordinal), what + ": " + ex.Message); return; }
        throw new Exception(what + ": not refused");
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("EDB hinges: an axial P hinge keeps ETABS's 13 points, the half-way points included, and its acceptance both ways (162)", () =>
        {
            var m = WithHinge();
            new EdbEdits(m).AddAxialPHinge("H2", "H1", [(0, 0), (1, 0), (1.1, 0.02), (0.2, 0.02), (0.2, 0.04)], 0.003, 0.012, 0.015);
            var back = Open(m.Write());
            var h = Hinges(back)![^1];
            Check(Hinges(back)!.Count == 2 && h.Field("Name")!.Text == "H2", "H2 after H1");
            Check(h.Field("Guid")!.Text != Hinges(back)![0].Field("Guid")!.Text, "a GUID of its own");
            var curve = h.Field("Nonlinear")!.Field("Curves")!.Items![0];
            // 162 of series 3, as ETABS 23.2 saved H1.
            Check(Numbers(curve.Field("Displacement")!) == "-0.04 -0.02 -0.02 -0.02 -0.01 -0 0 0 0.01 0.02 0.02 0.02 0.04", "displacements: " + Numbers(curve.Field("Displacement")!));
            Check(Numbers(curve.Field("Force")!) == "-0.2 -0.2 -0.65 -1.1 -1.05 -1 0 1 1.05 1.1 0.65 0.2 0.2", "forces: " + Numbers(curve.Field("Force")!));
            Check(Numbers(curve.Field("PositiveAcceptance")!) == "0.003 0.012 0.015" && Numbers(curve.Field("NegativeAcceptance")!) == "-0.003 -0.012 -0.015", "acceptance");
        });

        yield return ("EDB hinges: user hinge definitions of one degree of freedom from the form's rows, as ETABS 23.2 saved J01 of batch J", () =>
        {
            var m = Open(EdbEditsTests.Model());
            var model = new CsiProMax.Model.StructuralModel();
            Dictionary<string, string> First(string name, params (string, string)[] more)
            {
                var r = new Dictionary<string, string> { ["Name"] = name, ["IsSymmetric"] = "Yes", ["AddBC"] = "No", ["AddCD"] = "No", ["FDType"] = "Moment-Rotation", ["BeyondE"] = "Drops To Zero",
                    ["LengthType"] = "Relative", ["SSRelLen"] = "0.1", ["IOPos"] = "1", ["LSPos"] = "3", ["CPPos"] = "5", ["IONeg"] = "-1", ["LSNeg"] = "-3", ["CPNeg"] = "-5", ["HysType"] = "Isotropic",
                    ["UseYldForce"] = "Yes", ["UseYldDispl"] = "Yes", ["Point"] = "E-", ["Force"] = "-0.2", ["Displ"] = "-8" };
                foreach (var (k, v) in more) r[k] = v;
                return r;
            }
            List<Dictionary<string, string>> Rows(Dictionary<string, string> first) => [first,
                .. new[] { ("D-", "-0.2", "-6"), ("C-", "-1.2", "-6"), ("B-", "-1", "0"), ("A", "0", "0"), ("B", "1", "0"), ("C", "1.2", "6"), ("D", "0.2", "6"), ("E", "0.2", "8") }
                    .Select(p => new Dictionary<string, string> { ["Name"] = first["Name"], ["Point"] = p.Item1, ["Force"] = p.Item2, ["Displ"] = p.Item3 })];
            model.DefinitionTables = new(StringComparer.OrdinalIgnoreCase)
            {
                ["Hinge Definitions - Moment M3"] = [.. Rows(First("J-M3-KIN", ("HysType", "Kinematic"))), .. Rows(First("J-M3-NOFORCE", ("UseYldForce", "No"), ("FDPosForSF", "100000000"))), .. Rows(First("J-M3-PIVOT", ("HysType", "Pivot")))],
                ["Hinge Definitions - Axial P"] = Rows(First("J-P-BASE", ("FDType", "Force-Displacement"))),
            };
            foreach (var name in new[] { "J-M3-KIN", "J-M3-NOFORCE", "J-P-BASE" })
            {
                var h = EdbSave.HingeFromRows(model, name, out var why);
                Check(h is not null, name + ": " + why);
                new EdbEdits(m).AddUserHinge(name, h!);
            }
            var back = Open(m.Write());
            Value H(string n) => Hinges(back)!.Single(x => x.Field("Name")!.Text == n);
            var kin = H("J-M3-KIN"); var nl = kin.Field("Nonlinear")!;
            var curve = nl.Field("Curves")!.Items![0];
            Check(kin.Items![2].Number == 6 && Numbers(curve.Field("Displacement")!) == "-8 -6 -6 -6 -3 -0 0 0 3 6 6 6 8" && Numbers(curve.Field("Force")!) == "-0.2 -0.2 -0.7 -1.2 -1.1 -1 0 1 1.1 1.2 0.7 0.2 0.2", "M3 curve as J01: " + Numbers(curve.Field("Force")!));
            Check(System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(nl.Items![^1].Items![0].Items![11].Bytes.AsSpan(4)) == 1, "kinematic hysteresis 1");
            var nf = H("J-M3-NOFORCE").Field("Nonlinear")!.Items!;
            Check(nf[4].Number == 0 && nf[5].Number == 1 && nf[6].Double == 1e8 && nf[8].Double == 1e8, "no yield force: its scale factor both ways");
            Check(H("J-P-BASE").Items![2].Number == 1, "axial P is degree of freedom 1");
            Check(EdbSave.HingeFromRows(model, "J-M3-PIVOT", out var pivot) is null && pivot!.Contains("Pivot"), "pivot hysteresis named: " + pivot);
        });

        yield return ("EDB hinges: the first hinge of a model needs another file's hinge to copy, and other shapes are refused", () =>
        {
            var m = Open(EdbEditsTests.Model());
            (double, double)[] points = [(0, 0), (1, 0), (1.1, 0.02), (0.2, 0.02), (0.2, 0.04)];
            Refused(() => new EdbEdits(m).AddAxialPHinge("H1", "H1", points, 0.003, 0.012, 0.015), "has a hinge property H1", "no hinge to copy");
            new EdbEdits(m, WithHinge()).AddAxialPHinge("H1", "H1", points, 0.003, 0.012, 0.015);
            Check(Hinges(Open(m.Write()))!.Single().Field("Name")!.Text == "H1", "copied from the shapes file");
            var w = WithHinge();
            Refused(() => new EdbEdits(w).AddAxialPHinge("H1", "H1", points, 0.003, 0.012, 0.015), "a second hinge property named H1", "a name used already");
            Refused(() => new EdbEdits(w).AddAxialPHinge("H2", "H1", [(0.1, 0), (1, 0), (1.1, 0.02), (0.2, 0.02), (0.2, 0.04)], 0.003, 0.012, 0.015), "point A is not (0, 0)", "A off the origin");
            Refused(() => new EdbEdits(w).AddAxialPHinge("H2", "H1", points, 0.02, 0.012, 0.015), "acceptance criteria", "IO above LS");
            Hinges(w)![0].Items![3].Number = 3;
            Refused(() => new EdbEdits(w).AddAxialPHinge("H2", "H1", points, 0.003, 0.012, 0.015), "not an axial P hinge", "another kind of hinge");
        });
        yield return ("EDB hinges: ETABS's automatic hinge on a concrete beam (M3) and column (P-M2-M3) is the frame's own default hinge with the place, table and degree of freedom set (410, 410b)", () =>
        {
            var m = Frames();
            var edits = new EdbEdits(m);
            edits.AddFrameHinge("1", 0.1, "M3");
            edits.AddFrameHinge("2", 0.9, "P-M2-M3");
            var back = Open(m.Write());
            foreach (var (frame, at, table, code) in new[] { ("1", 0.1, 1, 2), ("2", 0.9, 2, 6) })
            {
                var a = Assign(back, frame);
                Check(a.Items![2].Number == 1 && a.Field("Hinges")!.Items!.Count == 1, $"frame {frame}: one hinge, counted");
                var h = a.Field("Hinges")!.Items![0].Items!;
                Check(h[0].Bytes.SequenceEqual(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0 }) && h[1].Bytes.SequenceEqual(new byte[] { 6, 0, 0, 0, 0, 0, 0, 0 }), $"frame {frame}: the first two values as ETABS writes them");
                Check(h[2].Double == at && h[3].Double == 0 && h[5].Number == 0 && h[6].Double == 0 && h[7].Double == 0, $"frame {frame}: at {at}, the rest of the head 0");
                var asce = a.Field("Hinges")!.Items![0].Field("ASCE4117")!.Items!;
                Check(asce[0].Number == table && asce[1].Number == code, $"frame {frame}: ASCE 41-17 table {table}, degree of freedom {code}");
                Check(a.Field("Property")!.Items![2].Double == 0 && a.Field("Property")!.Field("ASCE4117")!.Items![0].Number == 0, $"frame {frame}: its own default hinge left as it was");
            }
            Check(Assign(back, "3").Items![2].Number == 0 && Assign(back, "3").Field("Hinges")!.Items is null, "other frames keep none");
        });

        yield return ("EDB hinges: a second hinge follows the first (N04); a degree of freedom not proven for the frame, a steel frame and a place off the frame are refused", () =>
        {
            var m = Frames();
            new EdbEdits(m).AddFrameHinge("1", 0.1, "M3");
            new EdbEdits(m).AddFrameHinge("1", 0.9, "M3");
            var two = Assign(m, "1");
            Check(two.Items![2].Number == 2 && two.Field("Hinges")!.Items!.Select(h => h.Items![2].Double).SequenceEqual([0.1, 0.9]), "two hinges on frame 1, in the order given");
            Refused(() => new EdbEdits(m).AddFrameHinge("2", 0.5, "M3"), "the M3 hinge on frame 2, a column", "M3 on a column");
            Refused(() => new EdbEdits(m).AddFrameHinge("3", 0.5, "P-M2-M3"), "the P-M2-M3 hinge on frame 3, a beam", "P-M2-M3 on a beam");
            Refused(() => new EdbEdits(m).AddFrameHinge("3", 1.5, "M3"), "relative distance 1.5", "beyond the end");
            Refused(() => new EdbEdits(Frames(materialType: 1)).AddFrameHinge("1", 0.1, "M3"), "not of a concrete", "a steel frame");
        });
    }
}
