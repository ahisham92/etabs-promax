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
            else if (f.Kind == Kind.When) continue; // there only once the model is designed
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
            Check(System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(nl.Field("Hysteresis")!.Items![11].Bytes.AsSpan(4)) == 1, "kinematic hysteresis 1");
            var nf = H("J-M3-NOFORCE").Field("Nonlinear")!.Items!;
            Check(nf[4].Number == 0 && nf[5].Number == 1 && nf[6].Double == 1e8 && nf[8].Double == 1e8, "no yield force: its scale factor both ways");
            Check(H("J-P-BASE").Items![2].Number == 1, "axial P is degree of freedom 1");
            Check(EdbSave.HingeFromRows(model, "J-M3-PIVOT", out var pivot) is null && pivot!.Contains("pivot alphas"), "pivot without its values: " + pivot);
        });

        yield return ("EDB hinges: pivot, concrete, BRB and degrading hysteresis written where ETABS 23.2 keeps them (K01 of batch K)", () =>
        {
            var m = Open(EdbEditsTests.Model());
            var model = new CsiProMax.Model.StructuralModel();
            List<Dictionary<string, string>> Rows(string name, params (string, string)[] more)
            {
                var r = new Dictionary<string, string> { ["Name"] = name, ["IsSymmetric"] = "Yes", ["AddBC"] = "No", ["AddCD"] = "No", ["FDType"] = "Moment-Rotation", ["BeyondE"] = "Drops to Zero",
                    ["IOPos"] = "1", ["LSPos"] = "3", ["CPPos"] = "5", ["UseYldForce"] = "Yes", ["UseYldDispl"] = "Yes", ["Point"] = "A", ["Force"] = "0", ["Displ"] = "0" };
                foreach (var (k, v) in more) r[k] = v;
                return [r, .. new[] { ("B", "1", "0"), ("C", "1.2", "6"), ("D", "0.2", "6"), ("E", "0.2", "8") }
                    .Select(p => new Dictionary<string, string> { ["Name"] = name, ["Point"] = p.Item1, ["Force"] = p.Item2, ["Displ"] = p.Item3 })];
            }
            (string, string)[] deg = [("HysType", "Degrading"), ("DegSym", "No"), ("DegTensf0", "0.93"), ("DegTensf1", "0.92"), ("DegTensf2", "0.91"), ("DegTensx1", "5.5"), ("DegTensx2", "10.5"),
                ("DegTensADWF", "0.11"), ("DegCompf0", "0.96"), ("DegCompf1", "0.95"), ("DegCompf2", "0.94"), ("DegCompx1", "6.5"), ("DegCompx2", "11.5"), ("DegCompADWF", "0.12"), ("DegStiff", "0.21"), ("DegLargeSml", "0.31")];
            model.DefinitionTables = new(StringComparer.OrdinalIgnoreCase)
            {
                ["Hinge Definitions - Moment M3"] = [
                    .. Rows("K-M3-PIVOT", ("HysType", "Pivot"), ("PivotAlpha1", "11"), ("PivotAlpha2", "12"), ("PivotBeta1", "0.71"), ("PivotBeta2", "0.72"), ("PivotEta", "0.3")),
                    .. Rows("K-M3-CONC", ("HysType", "Concrete"), ("ConcreteFact", "0.4")), .. Rows("K-M3-BRB", ("HysType", "BRB Hardening"), ("BRBSym", "Yes"), ("BRBTensMPD", "25")),
                    .. Rows("K-M3-DEG", deg), .. Rows("K-M3-BRB2", ("HysType", "BRB Hardening"), ("BRBTensMPD", "30")), .. Rows("K-M3-ISO-PIVOT", ("HysType", "Isotropic"), ("PivotAlpha1", "11")),
                    .. Rows("K-M3-DEGSYM", [.. deg.Where(d => d.Item1 != "DegSym"), ("DegSym", "Yes")])],
            };
            foreach (var name in new[] { "K-M3-PIVOT", "K-M3-CONC", "K-M3-BRB", "K-M3-DEG" })
            {
                var h = EdbSave.HingeFromRows(model, name, out var why);
                Check(h is not null, name + ": " + why);
                new EdbEdits(m).AddUserHinge(name, h!);
            }
            var back = Open(m.Write());
            List<Value> Hyst(string n) => Hinges(back)!.Single(x => x.Field("Name")!.Text == n).Field("Nonlinear")!.Field("Hysteresis")!.Items!;
            int Type(string n) => System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(Hyst(n)[11].Bytes.AsSpan(4));
            Check(Type("K-M3-PIVOT") == 3 && Type("K-M3-CONC") == 4 && Type("K-M3-BRB") == 5 && Type("K-M3-DEG") == 6, "hysteresis numbers 3 to 6");
            Check(string.Join(" ", Hyst("K-M3-PIVOT").Skip(12).Take(5).Select(x => x.Double)) == "11 12 0.71 0.72 0.3", "pivot alphas, betas and eta in 12-16");
            Check(Hyst("K-M3-CONC")[19].Double == 0.4 && Hyst("K-M3-PIVOT")[19].Double == 0, "concrete factor in 19");
            var d = Hyst("K-M3-DEG");
            Check(Numbers(d[20]) == "0.93 0.92 0.91 5.5 10.5 0.11 0.96 0.95 0.94 6.5 11.5 0.12" && d[21].Number == 0 && d[22].Double == 0.21 && d[23].Double == 0.31, "degrading values in 20-23: " + Numbers(d[20]));
            Check(EdbSave.HingeFromRows(model, "K-M3-BRB2", out var brb) is { } hardening && !hardening.Brb.SequenceEqual(new double[] { 1, 25, 50, 0, 1, 25, 50, 0 }), "BRB values of its own: " + brb);
            Check(EdbSave.HingeFromRows(model, "K-M3-ISO-PIVOT", out var iso) is null && iso!.Contains("not pivot"), "pivot values on an isotropic hinge: " + iso);
            Check(EdbSave.HingeFromRows(model, "K-M3-DEGSYM", out var sym) is null && sym!.Contains("symmetric degrading"), "symmetric degrading with other compression: " + sym);
        });

        yield return ("EDB hinges: parametric concrete and steel PM2M3 hinges from the every-button test's rows are K02's own records; another Beta is written, a word or key the form does not have refused", () =>
        {
            var m = Open(EdbEditsTests.Model());
            var model = new CsiProMax.Model.StructuralModel { DefinitionTables = new(StringComparer.OrdinalIgnoreCase) };
            foreach (var (table, name, rows) in CsiProMax.Assistant.Etabs.EtabsHingeRoundTrip.All().Where(h => h.Name is "CPM-FH-PC" or "CPM-FH-PS"))
            {
                var named = rows.Select(r => new Dictionary<string, string>(r) { ["Name"] = name }).ToList();
                var beta = new Dictionary<string, string>(named[0]) { ["Name"] = name + "-BETA", ["Beta"] = "1.2" };
                var extra = new Dictionary<string, string>(named[0]) { ["Name"] = name + "-FSF", ["FSFTens"] = "2", ["SSRelLen"] = "0.11" };
                var word = new Dictionary<string, string>(named[0]) { ["Name"] = name + "-WORD", ["ShapeType"] = "Round" };
                var unknown = new Dictionary<string, string>(named[0]) { ["Name"] = name + "-KEY", ["Delta"] = "1" };
                model.DefinitionTables[table] = [.. named, beta, extra, word, unknown];
            }
            foreach (var (name, dof) in new[] { ("CPM-FH-PC", 13), ("CPM-FH-PS", 14) })
            {
                var h = EdbSave.ParametricHingeFromRows(model, name, out var why);
                Check(h?.Dof == dof, name + ": " + why);
                new EdbEdits(m).AddParametricHinge(name, h!);
                var beta = EdbSave.ParametricHingeFromRows(model, name + "-BETA", out var betaWhy);
                Check(beta is not null && beta.Numbers[dof == 13 ? 13 : 14] == 1.2, name + ": a Beta of its own: " + betaWhy);
                // Yield forces are used, so a force factor does not apply: left at ETABS's own, as ETABS does (GP9b).
                Check(EdbSave.ParametricHingeFromRows(model, name + "-FSF", out _) is { } fsf && !fsf.Numbers.ContainsKey(1), name + ": a force factor beside the yield forces is not written");
                Check(EdbSave.ParametricHingeFromRows(model, name + "-WORD", out var word) is null && word!.StartsWith("ShapeType Round"), name + ": a word the form does not have: " + word);
                Check(EdbSave.ParametricHingeFromRows(model, name + "-KEY", out var key) is null && key!.Contains("Delta"), name + ": a key the form does not have: " + key);
            }
            var back = Open(m.Write());
            Value H(string n) => Hinges(back)!.Single(x => x.Field("Name")!.Text == n);
            Check(H("CPM-FH-PC").Items![2].Number == 13 && H("CPM-FH-PS").Items![2].Number == 14, "degrees of freedom 13 and 14");
            Check(H("CPM-FH-PC").Field("ParametricConcrete")!.Items![13].Double == 1.1 && H("CPM-FH-PS").Field("ParametricSteel")!.Items![14].Double == 1.1, "Beta 1.1 where K02 keeps it");
            Check(H("CPM-FH-PC").Field("Guid")!.Text != H("CPM-FH-PS").Field("Guid")!.Text, "a GUID of its own");
        });

        yield return ("EDB hinges: force-controlled M3 and P-M2-M3 written as K02's own, RatioPos and CapFactor where ETABS 23.2 keeps them (K02 of batch K)", () =>
        {
            var m = Open(EdbEditsTests.Model());
            var model = new CsiProMax.Model.StructuralModel();
            const string M3 = "Hinge Definitions - Force Controlled - Moment M3", Pmm = "Hinge Definitions - Force Controlled - Interacting PM2M3";
            Dictionary<string, string> Fc(string name, params (string, string)[] more)
            {
                var r = new Dictionary<string, string> { ["Name"] = name, ["IsSymmetric"] = "Yes", ["MaxType"] = "Proportion", ["RatioPos"] = "1", ["RatioNeg"] = "-1", ["ForcePos"] = "0", ["ForceNeg"] = "0",
                    ["DropLoad"] = "No", ["IOPos"] = "1", ["LSPos"] = "1", ["CPPos"] = "1", ["IONeg"] = "-1", ["LSNeg"] = "-1", ["CPNeg"] = "-1" };
                foreach (var (k, v) in more) r[k] = v;
                return r;
            }
            Dictionary<string, string> Pm(string name, params (string, string)[] more)
            {
                // As ETABS's own table save reads K-FC-PMM-B back.
                var r = new Dictionary<string, string> { ["Name"] = name, ["CapFactor"] = "1.1", ["DropLoad"] = "No", ["IO"] = "1", ["LS"] = "1", ["CP"] = "1", ["IntSurfType"] = "ASCE 41-13", ["AxLoadDisp"] = "EPP" };
                foreach (var (k, v) in more) r[k] = v;
                return r;
            }
            model.DefinitionTables = new(StringComparer.OrdinalIgnoreCase)
            {
                [M3] = [Fc("FC-M3"), Fc("FC-M3-B", ("RatioPos", "1.1")), Fc("FC-M3-DROP", ("DropLoad", "Yes")), Fc("FC-M3-FORCE", ("MaxType", "Force"))],
                [Pmm] = [Pm("FC-PMM"), Pm("FC-PMM-USER", ("IntSurfType", "User Defined"))],
            };
            foreach (var name in new[] { "FC-M3", "FC-M3-B", "FC-PMM" })
            {
                var h = EdbSave.ForceControlledFromRows(model, name, out var why);
                Check(h is not null, name + ": " + why);
                new EdbEdits(m).AddForceControlledHinge(name, h!);
            }
            var back = Open(m.Write());
            Value H(string n) => Hinges(back)!.Single(x => x.Field("Name")!.Text == n);
            List<Value> Hyst(string n) => H(n).Field("Nonlinear")!.Field("Hysteresis")!.Items!;
            Check(H("FC-M3").Items![2].Number == 6 && H("FC-PMM").Items![2].Number == 10, "M3 and P-M2-M3 (6 and 10)");
            Check(Hyst("FC-M3")[7].Double == 1 && Hyst("FC-M3-B")[7].Double == 1.1 && Hyst("FC-M3-B")[8].Double == 1.1 && Hyst("FC-M3-B")[10].Double == -1, "RatioPos in fields 7 and 8");
            Check(Hyst("FC-PMM")[7].Double == 1.1 && Hyst("FC-PMM")[8].Double == 1, "CapFactor in field 7");
            Check(H("FC-M3").Field("Guid")!.Text != H("FC-M3-B").Field("Guid")!.Text, "a GUID of its own");
            Check(EdbSave.ForceControlledFromRows(model, "FC-M3-DROP", out var drop) is { DropsLoad: true }, "a hinge that drops its load (GP9e): " + drop);
            Check(EdbSave.ForceControlledFromRows(model, "FC-M3-FORCE", out var force) is null && force!.Contains("MaxType"), "MaxType Force refused: " + force);
            Check(EdbSave.ForceControlledFromRows(model, "FC-PMM-USER", out var user) is null && user!.Contains("IntSurfType"), "a word for the surface that ETABS does not have refused: " + user);
        });

        yield return ("EDB hinges: fiber P-M3 and P-M2-M3 hinges written as ETABS 23.2 saved K02 (batch K), a fiber's own curve refused", () =>
        {
            var m = Open(EdbEditsTests.Model());
            var model = new CsiProMax.Model.StructuralModel();
            Dictionary<string, string> F(string name, string num, string area, string c2, params (string, string)[] more)
            {
                var r = new Dictionary<string, string> { ["Name"] = name, ["FiberNum"] = num, ["Area"] = area, ["Coord2"] = c2, ["Material"] = "4000Psi", ["SSCurve"] = "" };
                foreach (var (k, v) in more) r[k] = v;
                return r;
            }
            model.DefinitionTables = new(StringComparer.OrdinalIgnoreCase)
            {
                ["Hinge Definitions - Fiber PM3"] = [F("K-F3-B", "1", "440", "-200"), F("K-F3-B", "2", "400", "200"), F("K-F3-C", "1", "400", "-200", ("SSCurve", "SSC2"))],
                ["Hinge Definitions - Fiber PM2M3"] = [
                    F("K-F23-B", "1", "400", "-200", ("FiberOpt", "User"), ("LengthType", "Relative"), ("SSRelLen", "0.11"), ("Coord3", "-100")),
                    F("K-F23-B", "2", "400", "200", ("Coord3", "100")), F("K-F23-B", "3", "300", "0", ("Coord3", "50")),
                    F("K-F23-ABS", "1", "400", "-200", ("FiberOpt", "User"), ("LengthType", "Absolute"), ("SSAbsLen", "300"), ("Coord3", "-100"))],
            };
            foreach (var name in new[] { "K-F3-B", "K-F23-B" })
            {
                var h = EdbSave.FiberHingeFromRows(model, name, out var why);
                Check(h is not null, name + ": " + why);
                new EdbEdits(m).AddFiberHinge(name, h!);
            }
            var back = Open(m.Write());
            Value H(string n) => Hinges(back)!.Single(x => x.Field("Name")!.Text == n);
            string Fibers(string n) => string.Join("; ", H(n).Field("FiberHinge")!.Field("Fibers")!.Items!.Select(f => $"{f.Field("Material")!.Number} {f.Field("Area")!.Double} {f.Field("Coord2")!.Double} {f.Field("Coord3")!.Double}"));
            Check(H("K-F3-B").Items![2].Number == 12 && H("K-F23-B").Items![2].Number == 11, "P-M3 is 12, P-M2-M3 is 11");
            Check(Fibers("K-F3-B") == "1 440 -200 0; 1 400 200 0", "P-M3 fibers: " + Fibers("K-F3-B"));
            Check(Fibers("K-F23-B") == "1 400 -200 -100; 1 400 200 100; 1 300 0 50" && H("K-F23-B").Field("FiberHinge")!.Field("NFibers")!.Number == 3, "P-M2-M3 fibers: " + Fibers("K-F23-B"));
            Check(H("K-F23-B").Field("Nonlinear")!.Items![10].Double == 0.11 && H("K-F3-B").Field("Nonlinear")!.Items![10].Double == 1, "relative length in nonlinear field 10 (P-M3 keeps 1)");
            Check(EdbSave.FiberHingeFromRows(model, "K-F3-C", out var ss) is null && ss!.Contains("SSCurve"), "a fiber's own curve refused: " + ss);
            Check(EdbSave.FiberHingeFromRows(model, "K-F23-ABS", out var abs) is { LengthAbsolute: true, Length: > 0 }, "an absolute length (GP9f): " + abs);
        });

        yield return ("EDB hinges: interacting M2M3, PM2 and PM2M3 hinges from the form's rows, as ETABS 23.2 saved K02 of batch K", () =>
        {
            var m = Open(EdbEditsTests.Model());
            var model = new CsiProMax.Model.StructuralModel();
            (string P, string M, string R)[] pts = [("A", "0", "0"), ("B", "1", "0"), ("C", "1.3", "6"), ("D", "0.2", "6"), ("E", "0.2", "8")];
            List<Dictionary<string, string>> Curve(string name, int c, Dictionary<string, string> first) => pts.Select((p, i) =>
            {
                var r = i == 0 ? new Dictionary<string, string>(first) : new Dictionary<string, string> { ["Name"] = name };
                (r["MRCurveNum"], r["CurveAngle"], r["MRPoint"], r["Moment"], r["Rotation"]) = (c.ToString(), "0", p.P, p.M, p.R);
                if (i == 0) (r["IO"], r["LS"], r["CP"]) = ("2", "4", "6");
                return r;
            }).ToList();
            Dictionary<string, string> Head(string name, params (string, string)[] more)
            {
                var r = new Dictionary<string, string> { ["Name"] = name, ["FDType"] = "Moment-Rotation", ["AddBC"] = "No", ["AddCD"] = "No", ["BeyondE"] = "Drops To Zero", ["SFType"] = "Yield Rotation",
                    ["LengthType"] = "Relative", ["SSRelLen"] = "0.1", ["NumAngles"] = "1", ["MRAngle"] = "0" };
                foreach (var (k, v) in more) r[k] = v;
                return r;
            }
            var mm = Curve("I-MM", 1, Head("I-MM", ("IntSurfType", "ASCE 41-13"), ("MRSymType", "Circular"), ("AxialForce", "0"), ("SymType", "Doubly Symmetric"), ("M2SF", "100"), ("M3SF", "100")));
            (string, string)[] pm2Head = [("IntSurfType", "ASCE 41-13"), ("IsMRSym", "Yes"), ("AxLoadDisp", "Elastic-Perfectly Plastic"), ("IsSymmetric", "Yes"), ("NumPoints", "11"), ("PSF", "1"), ("M2SF", "100"),
                ("POvSFFirst", "-1"), ("POvSFLast", "1"), ("M2OvSFFirst", "0"), ("M2OvSFLast", "0"), ("NumForces", "3")];
            var pm2 = Enumerable.Range(1, 3).SelectMany(c => Curve("I-PM2", c, c == 1 ? Head("I-PM2", pm2Head) : new() { ["Name"] = "I-PM2" })).ToList();
            foreach (var (r, f) in pm2.Take(3).Zip(new[] { "-200000", "0", "150000" })) r["MRForce"] = f;
            var pmm = Curve("I-PMM", 1, Head("I-PMM", ("IntSurfType", "User Definition"), ("MRSymType", "Circular"), ("AxLoadDisp", "Elastic-Perfectly Plastic"), ("SymType", "Doubly Symmetric"),
                ("NumCurves", "5"), ("NumPoints", "11"), ("PSF", "2"), ("M2SF", "300"), ("M3SF", "400"), ("NumForces", "1"), ("MRForce", "0")));
            for (var c = 1; c <= 5; c++)
                for (var p = 1; p <= 11; p++)
                    pmm.Add(new() { ["Name"] = "I-PMM", ["Point"] = p.ToString(), ["Curve"] = c.ToString(), ["POverSF"] = ((p - 6) / 5.0).ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                        ["M2OverSF"] = (p is 1 or 11 ? 0 : c * 0.01).ToString("R", System.Globalization.CultureInfo.InvariantCulture), ["M3OverSF"] = (p is 1 or 11 ? 0 : p * 0.001).ToString("R", System.Globalization.CultureInfo.InvariantCulture) });
            var bad = Curve("I-MM-USER", 1, Head("I-MM-USER", ("IntSurfType", "User Definition")));
            var two = Enumerable.Range(1, 2).SelectMany(c => Curve("I-PM2-TWO", c, c == 1 ? Head("I-PM2-TWO", [.. pm2Head.Where(h => h.Item1 != "NumForces"), ("NumForces", "2")]) : new() { ["Name"] = "I-PM2-TWO" })).ToList();
            model.DefinitionTables = new(StringComparer.OrdinalIgnoreCase)
            {
                ["Hinge Definitions - Interacting M2M3"] = [.. mm, .. bad], ["Hinge Definitions - Interacting PM2"] = [.. pm2, .. two], ["Hinge Definitions - Interacting PM2M3"] = pmm,
            };
            foreach (var name in new[] { "I-MM", "I-PM2", "I-PMM" })
            {
                var h = EdbSave.InteractingHingeFromRows(model, name, out var why);
                Check(h is not null, name + ": " + why);
                new EdbEdits(m).AddInteractingHinge(name, h!);
            }
            var back = Open(m.Write());
            Value H(string n) => Hinges(back)!.Single(x => x.Field("Name")!.Text == n);
            Check(H("I-MM").Items![2].Number == 9 && H("I-PM2").Items![2].Number == 7 && H("I-PMM").Items![2].Number == 10, "types 9 M2M3, 7 PM2, 10 PM2M3");
            var curves = H("I-PM2").Field("Nonlinear")!.Field("Curves")!.Items!;
            Check(curves.Count == 3 && curves.All(c => Numbers(c.Field("Force")!) == "-0.2 -0.2 -0.75 -1.3 -1.15 -1 0 1 1.15 1.3 0.75 0.2 0.2" && Numbers(c.Field("Displacement")!) == "-8 -6 -6 -6 -3 -0 0 0 3 6 6 6 8"),
                "three PM2 curves, mirrored: " + Numbers(curves[0].Field("Force")!));
            Check(Numbers(curves[2].Field("PositiveAcceptance")!) == "2 4 6" && Numbers(curves[2].Field("NegativeAcceptance")!) == "-2 -4 -6", "acceptance each way");
            Check(Numbers(H("I-PM2").Field("Nonlinear")!.Field("Hysteresis")!.Items![2].Items![2]) == "-200000 0 150000", "PM2 axial forces in hysteresis group 2");
            var s = H("I-PMM").Field("Interaction1")!.Items!;
            Check(s[6].Items![0].Double == -1 && s[7].Items![9].Double == 0.05 && s[8].Items![49].Double == 0.01 && s[15].Double == 2 && s[16].Double == 300 && s[17].Double == 400, "user surface point by point, curves inside, and its scale factors");
            Check(EdbSave.InteractingHingeFromRows(model, "I-MM-USER", out var user) is null && user!.Contains("without its points"), "a user surface on M2M3 without points refused: " + user);
            Check(EdbSave.InteractingHingeFromRows(model, "I-PM2-TWO", out var t2) is null && t2!.Contains("NumForces"), "two PM2 forces refused: " + t2);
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
