using System.Globalization;
using System.Text;
using CsiProMax.E2k;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// The model of an .edb read without the program (Ahmed 2026-12-04): the records of sections 1, 2 and 5 to 8 turned
/// into the lines of the program's text file. The records here are built by the test with the field places learnt
/// from real files (Model-A, Model-C, 2222 on Ahmed's PC, each compared with the program's own export by
/// <c>cpm file-model --compare</c>); CSI's and Ahmed's files are not put in the public repo.
/// </summary>
static class EdbModelTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static Value Int(long n, string? name = null) => new() { Kind = Kind.Int32, Name = name, Number = n };
    static Value Dbl(double d, string? name = null) => new() { Kind = Kind.Double, Name = name, Bytes = BitConverter.GetBytes(d) };
    static Value Txt(string t, string? name = null) => new() { Kind = Kind.Text, Name = name, Bytes = Encoding.UTF8.GetBytes(t) };
    static Value List(params Value[] items) => new() { Kind = Kind.List, Items = items.ToList() };

    /// <summary>A record of <paramref name="size"/> fields, each a whole number 0 but those given.</summary>
    static Value Rec(string cls, int format, int size, params (int At, Value Value)[] fields)
    {
        var items = Enumerable.Range(0, size).Select(_ => Int(0)).ToList();
        foreach (var (at, v) in fields) items[at] = v;
        return new Value { Kind = Kind.Record, Class = cls, Format = format, Items = items };
    }

    static Value Section(int size, params (int At, Value Value)[] items)
    {
        var all = Enumerable.Range(0, size).Select(_ => List()).ToList();
        foreach (var (at, v) in items) all[at] = v;
        return new Value { Kind = Kind.List, Items = all };
    }

    static Value Load(int type, int name, double sf, int function = 0) =>
        Rec("LoadAssignment", 2, 25, (1, Int(type, "LoadType")), (2, Int(name, "LoadName")), (5, Int(function)), (18, Dbl(sf)));

    /// <summary>A small model's records: units kN m C, two load patterns (one an automatic load's part), a load set, a
    /// mass source, a function, a modal and a linear static case and a combination for concrete design.</summary>
    static string Text(params Value[] moreCases)
    {
        var s1 = Section(36,
            (1, Rec("ProjectStartup", 1, 8, (1, Int(6)), (2, Int(4)), (3, Int(2)))),
            (2, Rec("ProjectInformation", 1, 4, (0, Txt("", "Title1")), (1, Txt("", "Title2")))),
            (5, Rec("S_MassSource", 4, 16, (0, Txt("MsSrc1", "Name")), (4, Int(1)), (6, List(Int(1))), (7, List(Dbl(1234.5))),
                (8, Int(1)), (9, Int(1)), (10, Int(1)), (11, Int(1)), (15, Txt("g", "Guid")))),
            (7, Rec("DimensionData", 1, 2, (1, Dbl(0.001)))),
            (31, Rec("LLRFPreferences", 1, 12, (2, Int(3)), (11, Int(1)))));
        var patterns = List(
            Rec("LoadPattern", 4, 26, (0, Txt("Dead", "Name")), (3, Int(1, "Type")), (16, Dbl(1, "SelfWeight")), (19, List(Int(2)))),
            Rec("LoadPattern", 4, 26, (0, Txt("Dead(1/1)", "Name")), (3, Int(1, "Type")), (16, Dbl(0, "SelfWeight")), (19, List())));
        var sets = List(Rec("ShellUniformLoadSet", 1, 5, (2, Txt("Offices", "Name")),
            (4, List(Rec("ShellUniformLoadSetLoad", 1, 2, (0, Int(1, "LoadPattern")), (1, Dbl(0.25, "Value")))))));
        var control = Rec("SolutionControl", 6, 2, (0, Int(12, "MaxModes")), (1, Int(1, "MinModes")));
        var cases = List(
            Rec("LoadCase", 13, 72, (0, Txt("Modal", "Name")), (5, Int(7, "Type")), (6, Int(1)), (8, Int(-1)), (18, List(Load(2, 1, 1))), (29, control)),
            Rec("LoadCase", 13, 72, (0, Txt("Dead", "Name")), (5, Int(1, "Type")), (8, Int(-1)), (18, List(Load(1, 1, 1.2)))),
            Rec("LoadCase", 13, 72, (0, Txt("~LLRF", "Name")), (5, Int(1, "Type")), (8, Int(-1)), (18, List())));
        cases.Items!.AddRange(moreCases);
        var combos = List(Rec("Combo", 9, 56, (0, Txt("1.4D", "Name")), (2, Txt("", "Notes")), (4, Int(0, "Type")), (13, Int(1)), (22, Int(1)),
            (6, List(Rec("ComboLoad", 2, 9, (0, Int(0, "Kind")), (1, Int(2, "Case")), (8, Dbl(1.4, "ScaleFactor")))))));
        var functions = List(Rec("Function", 13, 81, (1, Txt("RampTH", "Name")), (3, Int(2, "FuncType")), (4, Int(1)), (9, Dbl(0.05, "DampRatio")),
            (76, Int(2, "NPoints")), (77, List(Rec("TimeValuePair", 2, 2, (0, Dbl(0, "Time")), (1, Dbl(0, "Value"))), Rec("TimeValuePair", 2, 2, (0, Dbl(1.5, "Time")), (1, Dbl(1, "Value")))))));
        var s6 = Section(12, (0, patterns), (1, sets), (3, cases), (5, combos), (9, functions));
        var s7 = List(List(Rec("Group", 6, 30, (0, Txt("All", "Name")), (1, Int(1, "IsAll"))), Rec("Group", 6, 30, (0, Txt("Cores", "Name")), (1, Int(0, "IsAll")),
            (5, Int(0, "SteelDesign")), (6, Int(1, "ConcreteDesign")), (14, Int(0, "NPoints")), (16, Int(0, "NLines")), (18, Int(0, "NAreas")))));
        return EdbModel.E2k("ETABS", "23.2.0", s1, Section(14), Section(1), s6, s7, Section(1)); // ETABS itself
    }

    static bool Has(string text, string line) =>
        text.Split('\n').Any(l => E2kSectionDiff.Normal(l) == E2kSectionDiff.Normal(line));

    static readonly RecordLayouts Layouts = RecordLayouts.Shipped("etabs");

    /// <summary>A record built from the shipped layout of its class, every field empty or 0, with the given named fields
    /// set: the field places are the layouts' own, so a test of the objects does not count fields by hand.</summary>
    static Value Blank(string cls, int format, params (string Name, Value Value)[] set)
    {
        var items = new List<Value>();
        foreach (var f in Layouts.Of(cls, format)!) Add(f, items);
        var record = new Value { Kind = Kind.Record, Class = cls, Format = format, Items = items };
        foreach (var (name, v) in set)
        {
            var at = items.FindIndex(x => x.Name == name);
            if (at < 0) throw new Exception($"{cls}@{format} has no field {name}");
            items[at] = new Value { Kind = v.Kind, Name = name, Number = v.Number, Bytes = v.Bytes, Class = v.Class, Format = v.Format, Items = v.Items };
        }
        return record;
    }

    static void Add(Field f, List<Value> output)
    {
        switch (f.Kind)
        {
            case Kind.Named: foreach (var inner in Layouts.Of(f.Name!, 0)!) Add(inner, output); return;
            case Kind.Before or Kind.When: return;
            case Kind.Since or Kind.Group or Kind.Tail:
                var fields = new List<Value>();
                foreach (var inner in f.Items!) Add(inner, fields);
                output.Add(new Value { Kind = Kind.Group, Name = f.Name, Items = fields });
                return;
            case Kind.Double: output.Add(new Value { Kind = f.Kind, Name = f.Name, Bytes = new byte[8] }); return;
            case Kind.Single: output.Add(new Value { Kind = f.Kind, Name = f.Name, Bytes = new byte[4] }); return;
            case Kind.Text: output.Add(new Value { Kind = f.Kind, Name = f.Name, Bytes = [] }); return;
            case Kind.Raw: output.Add(new Value { Kind = f.Kind, Name = f.Name, Bytes = new byte[f.Size] }); return;
            case Kind.RawWithLists: output.Add(new Value { Kind = Kind.Raw, Name = f.Name, Bytes = new byte[f.Size] }); return;
            case Kind.List or Kind.ListNoFlag or Kind.Table or Kind.Cube: output.Add(new Value { Kind = f.Kind, Name = f.Name, Items = [] }); return;
            case Kind.Record or Kind.RecordNoFlag or Kind.GuidRecord or Kind.Present or Kind.RawToRecord: output.Add(new Value { Kind = f.Kind == Kind.RawToRecord ? Kind.Raw : f.Kind, Name = f.Name, Bytes = [] }); return;
            default: output.Add(new Value { Kind = f.Kind, Name = f.Name }); return;
        }
    }

    static Value At(Value record, int at, Value v) { record.Items![at] = v; return record; }

    /// <summary>A small model's objects: two points, a column between stories, a beam with a uniform load, a floor with a
    /// load set and a uniform load, a fixed joint with a point load and a group holding the beam.</summary>
    static string Objects(Action<Value>? floorEdit = null, int floorFormat = 30, Value? seismic = null, Value? wind = null)
    {
        var tower = Blank("Tower", 3);
        tower.Items![10] = List(Blank("Story", 3, ("Name", Txt("Story1")), ("Height", Dbl(3)), ("Elevation", Dbl(3))),
            Blank("Story", 3, ("Name", Txt("Base")), ("Elevation", Dbl(0))));
        var s1 = Section(36,
            (1, Rec("ProjectStartup", 1, 8, (1, Int(6)), (2, Int(4)), (3, Int(2)))),
            (2, Rec("ProjectInformation", 1, 4, (0, Txt("", "Title1")), (1, Txt("", "Title2")))),
            (7, Rec("DimensionData", 1, 2, (1, Dbl(0.001)))),
            (31, Rec("LLRFPreferences", 1, 12, (2, Int(3)), (11, Int(1)))),
            (33, List(tower)));
        var s3 = Section(9,
            (0, List(Blank("PointName", 1, ("Name", Txt("1")), ("X", Dbl(0)), ("Y", Dbl(0)), ("DZ", Dbl(0))),
                Blank("PointName", 1, ("Name", Txt("2")), ("X", Dbl(6)), ("Y", Dbl(0)), ("DZ", Dbl(-0.25))))),
            (1, List(Blank("LineBay", 1, ("Name", Txt("C1")), ("PointI", Int(1)), ("PointJ", Int(1)), ("JStoryDelta", Int(1))))),
            (2, List(Blank("LineBay", 1, ("Name", Txt("B1")), ("PointI", Int(1)), ("PointJ", Int(2))))),
            (7, List(At(At(Blank("AreaBay", 1, ("Name", Txt("F1")), ("NumPoints", Int(3))), 5, List(Int(1), Int(2), Int(1))), 6, List(Int(0), Int(0), Int(1))))));
        var restraint = At(Blank("JointRestraint", 1), 2, List(Int(1), Int(1), Int(1), Int(0), Int(0), Int(0)));
        var force = At(At(new Value { Kind = Kind.Record, Class = "JointForceLoad", Format = 1, Items = Blank("JointForceLoad", 1).Items }, 2, Int(1)), 4, List(Dbl(0), Dbl(0), Dbl(-50), Dbl(0), Dbl(0), Dbl(0)));
        var joint = Blank("Joint", 8, ("Number", Int(1)), ("Story", Int(2)));
        joint.Items![35] = restraint;
        joint.Items[36] = List(force);
        var column = Blank("Frame", 16, ("LineBay", Int(1)), ("Story", Int(1)), ("Kind2", Int(1)), ("Section", Int(1)), ("AutoOffset", Int(1)),
            ("CardinalPoint", Int(10)), ("MinNumSta", Int(3)), ("Angle", Dbl(90)));
        var uniform = Blank("FrameDistributedLoad", 1, ("LoadPattern", Int(1)), ("ForceOrMoment", Int(1)), ("Dir", Int(6)), ("FStart", Dbl(12.5)), ("FEnd", Dbl(12.5)));
        uniform.Items![7] = Int(1);
        var beam = Blank("Frame", 16, ("LineBay", Int(1)), ("Story", Int(1)), ("Kind2", Int(2)), ("Section", Int(1)), ("AutoOffset", Int(1)),
            ("CardinalPoint", Int(8)), ("StationBySpacing", Int(1)), ("MaxStaSpacing", Dbl(0.5)));
        beam.Items!.Add(List(uniform));
        var floorLoad = Blank("ShellUniformLoad", 1, ("LoadPattern", Int(1)), ("Dir", Int(6)), ("Load", Dbl(2.5)));
        var floor = Blank("Shell", floorFormat, ("AreaBay", Int(1)), ("Story", Int(1)), ("BayList", Int(2)), ("Section", Int(1)), ("Diaphragm", Int(1)), ("WallMesh", Int(-2)));
        var set = floor.Items!.FindIndex(x => x.Name == "LoadSet");
        if (set >= 0) floor.Items[set] = new Value { Kind = Kind.Byte, Name = "LoadSet", Number = 1 };
        floor.Items.Add(List(floorLoad));
        floorEdit?.Invoke(floor);
        var s4 = Section(3, (0, List(joint)), (1, List(column, beam)), (2, List(floor)));
        var s6 = Section(12, (0, List(Rec("LoadPattern", 4, 26, (0, Txt("Dead", "Name")), (3, Int(1, "Type")), (16, Dbl(1, "SelfWeight")), (19, List())))),
            (1, List(Rec("ShellUniformLoadSet", 1, 5, (2, Txt("Offices", "Name")), (4, List())))));
        if (seismic is not null || wind is not null)
        {
            // Each pattern names its record (AutoSeismic, AutoWind), as ETABS's own files do.
            s6.Items![0].Items!.Add(Rec("LoadPattern", 4, 26, (0, Txt("EQ", "Name")), (3, Int(5, "Type")), (8, Int(seismic is null ? 0 : 1, "AutoSeismic")), (16, Dbl(0, "SelfWeight")), (19, List())));
            s6.Items[0].Items!.Add(Rec("LoadPattern", 4, 26, (0, Txt("W", "Name")), (3, Int(6, "Type")), (9, Int(wind is null ? 0 : 1, "AutoWind")), (16, Dbl(0, "SelfWeight")), (19, List())));
            s6.Items[6] = seismic is null ? List() : List(seismic);
            s6.Items[7] = wind is null ? List() : List(wind);
        }
        var group = Rec("Group", 6, 30, (0, Txt("Beams", "Name")), (1, Int(0, "IsAll")), (5, Int(1, "SteelDesign")), (6, Int(0, "ConcreteDesign")),
            (14, Int(0, "NPoints")), (16, Int(1, "NLines")), (17, List(Int(2))), (18, Int(0, "NAreas")));
        return EdbModel.E2k("ETABS", "23.2.0", s1, Section(14), Section(1), s6, List(List(group)), Section(1), s3, s4); // ETABS itself
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("an .edb's colour records give ETABS 23.2's Options - Colors - Display and Output rows (tables-b b14, b15)", () =>
        {
            // b14 and b15 (Ahmed's PC, 2026-12-04) gave every cell its own number; these places are where the file held them.
            byte[] Bytes(int length, params (int At, int Value)[] ints) { var b = new byte[length]; foreach (var (at, v) in ints) BitConverter.GetBytes(v).CopyTo(b, at); return b; }
            byte[] Double(byte[] b, int at, double v) { BitConverter.GetBytes(v).CopyTo(b, at); return b; }
            var colours = Enumerable.Range(0, 4).Select(d => Double(Bytes(542, (342, 1001 + d), (346, 255), (49, 16777215), (177, 8001 + d)), 398, 0.11)).ToList();
            var steel = Enumerable.Range(0, 4).Select(d => Double(Bytes(99, (67, 5), (71, 4016), (91, 4021)), 34, 0.51)).ToList();
            var contours = new List<byte[]>();
            for (var d = 0; d < 4; d++) contours.Add(Double(Bytes(115, (40, 15), (44, 4001 + d)), 23, 0.15));
            for (var d = 0; d < 4; d++) contours.Add(Bytes(83, (40, 6), (44, 4023), (68, 4022)));
            for (var d = 0; d < 4; d++) contours.Add(Bytes(67, (40, 3), (44, 65280)));
            var rows = EdbModel.ColourRows(colours, steel, contours).ToList();
            var display = rows.Where(r => r.Table == "Options - Colors - Display").Select(r => r.Row).ToList();
            Check(display.Count == 3 && display[0]["DeviceType"] == "Screen" && display[0]["ColorColumns"] == "1001" && display[1]["ColorColumns"] == "1003"
                && display[0]["ColorBeams"] == "Red" && display[0]["ColorBackground"] == "White" && display[0]["TransColumns"] == "0.11", "display: " + string.Join("; ", display.Select(r => string.Join(",", r))));
            var output = rows.Where(r => r.Table == "Options - Colors - Output").Select(r => r.Row).ToList();
            Check(output.Count == 4 && output[1]["DeviceType"] == "Screen GrayScale" && output[1]["Contour1"] == "4002" && output[0]["TransContours"] == "0.15"
                && output[0]["Ratio1"] == "4016" && output[0]["RatioNotD"] == "4021" && output[0]["RatioVal1"] == "0.51" && output[0]["HState1"] == "4022" && output[0]["HState2"] == "4023"
                && output[0]["HStatus2"] == "Green" && !output[0].ContainsKey("HStatus1") && output[2]["DFillPos"] == "8003", "output: " + string.Join("; ", output.Select(r => string.Join(",", r))));
        });

        yield return ("an .edb's objects give the program's own lines (points, lines, areas, assigns, loads, group members)", () =>
        {
            var text = Objects();
            Check(Has(text, "POINT \"1\" 0 0") && Has(text, "POINT \"2\" 6 0 -0.25"), "points, DZ only when not 0");
            Check(Has(text, "LINE \"C1\" COLUMN \"1\" \"1\" 1") && Has(text, "LINE \"B1\" BEAM \"1\" \"2\" 0"), "line connectivities by bay list");
            Check(Has(text, "AREA \"F1\" FLOOR 3 \"1\" \"2\" \"1\" 0 0 1"), "area connectivity with its story deltas");
            Check(Has(text, "POINTASSIGN \"1\" \"Base\" RESTRAINT \"UX UY UZ\""), "the joint's restraint");
            Check(Has(text, "POINTLOAD \"1\" \"Base\" TYPE \"FORCE\" LC \"Dead\" FZ -50"), "the point load, only the forces not 0");
            Check(Has(text, "LINEASSIGN \"C1\" \"Story1\" SECTION \"#1\" ANG 90 MINNUMSTA 3"), "the column's assign");
            Check(Has(text, "LINEASSIGN \"B1\" \"Story1\" SECTION \"#1\" CARDINALPT 8 MAXSTASPC 0.5"), "the beam's assign");
            Check(Has(text, "LINELOAD \"B1\" \"Story1\" TYPE \"UNIFF\" DIR \"GRAV\" LC \"Dead\" FVAL 12.5"), "the beam's uniform load");
            Check(Has(text, "AREAASSIGN \"F1\" \"Story1\" SECTION \"#1\" DIAPH \"#1\" OBJMESHTYPE \"AUTOMESH\" ADDRESTRAINT \"No\" CARDINALPOINT \"MIDDLE\" TRANSFORMSTIFFNESSFOROFFSETS \"No\""), "the floor's assign");
            Check(Has(text, "AREALOAD \"F1\" \"Story1\" TYPE \"UNIFLOADSET\" \"Offices\"") && Has(text, "AREALOAD \"F1\" \"Story1\" TYPE \"UNIFF\" DIR \"GRAV\" LC \"Dead\" FVAL 2.5"), "the floor's loads");
            Check(Has(text, "GROUP \"Beams\" STEELDESIGN") && Has(text, "GROUP \"Beams\" LINE \"B1\" \"Story1\""), "the group's design flag and member");
            Check(EdbModel.Sources.Any(s => s.Heading == "LINE ASSIGNS") && EdbModel.Unread.Count > 0, "every item says where it comes from, and what is not read is named");
        });
        yield return ("an .edb's frame sections: a file section with its library once, an I section's plates, an auto select list", () =>
        {
            static Value Section19(string name, int shape, params (string, Value)[] more) => Blank("FrameSection", 19, [("Name", Txt(name)), ("Shape", Int(shape)), .. more]);
            var i = Section19("I500", 1, ("T3", Dbl(0.5)), ("T2", Dbl(0.2)));
            i.Items![14] = Dbl(0.02); i.Items[15] = Dbl(0.01); i.Items[17] = Dbl(0.25); i.Items[18] = Dbl(0.03);
            var sections = List(
                Section19("W14X90", 1, ("FileSection", Txt("W14X90")), ("LibraryFile", Txt("C:\\Sections\\AISC16.xml"))),
                Section19("W14X99", 1, ("FileSection", Txt("W14X99")), ("LibraryFile", Txt("C:\\Sections\\AISC16.xml"))),
                i,
                Section19("Columns", 12, ("AutoSelectList", List(Int(1), Int(2)))));
            var s1 = Section(36, (1, Rec("ProjectStartup", 1, 8, (1, Int(6)), (2, Int(4)), (3, Int(2)))), (2, Rec("ProjectInformation", 1, 4, (0, Txt("", "Title1")), (1, Txt("", "Title2")))),
                (7, Rec("DimensionData", 1, 2, (1, Dbl(0.001)))), (31, Rec("LLRFPreferences", 1, 12, (2, Int(3)), (11, Int(1)))));
            var text = EdbModel.E2k("ETABS", "23.2.0", s1, Section(14, (2, sections)), Section(1), Section(12), List(), Section(1)); // ETABS itself
            var lines = text.Split('\n').Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ")).ToList();
            var w90 = lines.Single(l => l.StartsWith("FRAMESECTION \"W14X90\""));
            var w99 = lines.Single(l => l.StartsWith("FRAMESECTION \"W14X99\""));
            Check(w90.Contains("SHAPE \"W14X90\"") && w90.EndsWith("FILE \"AISC16\"") && w99.Contains("SHAPE \"W14X99\"") && !w99.Contains("FILE"), "the library named once, without its folder and extension");
            Check(lines.Single(l => l.StartsWith("FRAMESECTION \"I500\"")).EndsWith("SHAPE \"Steel I/Wide Flange\" D 0.5 B 0.2 TF 0.02 TW 0.01 BB 0.25 TFB 0.03"), "the I section's plates, the bottom flange when it differs");
            Check(Has(text, "FRAMESECTION \"Columns\" SHAPE \"Auto Select\" AUTOSELECTDESIGNTYPE \"Steel\"") && Has(text, "AUTOSECTION \"Columns\" \"W14X90\" \"W14X99\""), "the auto select list");
        });
        yield return ("an .edb's steel with a user stress-strain curve: no strains on its line, its points after it", () =>
        {
            // ETABS writes SSTYPE "User" with the acceptance values only, then a STRAIN STRESS POINTID line per point
            // (A992Fy50 in capture b13-sscurves, Ahmed's PC 2026-12-04); a simple curve keeps its strains.
            Value Steel(string name, int curve)
            {
                var steel = Blank("MaterialPropertySteel", 4, ("Fy", Dbl(345)), ("Fu", Dbl(450)), ("Fye", Dbl(380)), ("Fue", Dbl(495)),
                    ("Acceptance", Blank("MaterialAcceptanceCriteria", 2)));
                steel.Items![4] = Int(curve); steel.Items[5] = Int(1);
                steel.Items[7] = Dbl(0.015); steel.Items[8] = Dbl(0.11); steel.Items[9] = Dbl(0.17); steel.Items[10] = Dbl(-0.1);
                var points = Blank("StressStrainCurve", 7, ("Strain", List(Dbl(-11.6), Dbl(0), Dbl(11.6))), ("Stress", List(Dbl(-1.16), Dbl(0), Dbl(1.16))));
                points.Items![3] = List(Int(0), Int(1), Int(0));
                var temperature = Blank("MaterialTemperature", 4, ("E", List(Dbl(200000))), ("G", List(Dbl(76923))), ("U", List(Dbl(0.3))), ("A", List(Dbl(1.17E-05))));
                return Blank("MaterialProperty", 3, ("Name", Txt(name)), ("Type", Int(1)), ("WeightPerVolume", Dbl(76.97)),
                    ("Temperatures", List(temperature)), ("Steel", steel), ("SSCurve2", points));
            }
            var s1 = Section(36, (1, Rec("ProjectStartup", 1, 8, (1, Int(6)), (2, Int(4)), (3, Int(2)))), (2, Rec("ProjectInformation", 1, 4, (0, Txt("", "Title1")), (1, Txt("", "Title2")))),
                (7, Rec("DimensionData", 1, 2, (1, Dbl(0.001)))), (31, Rec("LLRFPreferences", 1, 12, (2, Int(3)), (11, Int(1)))));
            var text = EdbModel.E2k("ETABS", "23.2.0", s1, Section(14, (0, List(Steel("UserSteel", 0), Steel("SimpleSteel", 1)))), Section(1), Section(12), List(), Section(1)); // ETABS itself
            var user = text.Split('\n').Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ")).Where(l => l.StartsWith("MATERIAL \"UserSteel\"")).ToList();
            Check(user.Any(l => l.StartsWith("MATERIAL \"UserSteel\" HYSTYPE \"Kinematic\" SSTYPE \"User\"") && !l.Contains("STRAINAT") && !l.Contains("FINALSLOPE")), "the user curve's line has no strains");
            Check(Has(text, "MATERIAL \"UserSteel\" STRAIN -11.6 STRESS -1.16") && Has(text, "MATERIAL \"UserSteel\" STRAIN 0 STRESS 0 POINTID \"A\"")
                && Has(text, "MATERIAL \"UserSteel\" STRAIN 11.6 STRESS 1.16"), "its points, the origin marked A");
            var simple = text.Split('\n').Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ")).Where(l => l.StartsWith("MATERIAL \"SimpleSteel\"")).ToList();
            Check(simple.Any(l => l.Contains("SSTYPE \"Simple\" STRAINATHARDENING 0.015 STRAINATMAXSTRESS 0.11 STRAINATRUPTURE 0.17 FINALSLOPE -0.1"))
                && !simple.Any(l => l.Contains(" STRAIN ")), "a simple curve keeps its strains and has no points");
        });
        yield return ("an .edb's load records give the program's own text lines (patterns, sets, mass, cases, combinations)", () =>
        {
            var text = Text();
            Check(Has(text, "UNITS \"KN\" \"M\" \"C\""), "units kN m C");
            Check(Has(text, "LOADPATTERN \"Dead\" TYPE \"Dead\" SELFWEIGHT 1"), "the pattern");
            Check(!text.Contains("Dead(1/1)"), "an automatic load's part is the program's own, not written");
            Check(Has(text, "SHELLUNIFORMLOADSET \"Offices\" LOADPAT \"Dead\" VALUE 0.25"), "the load set");
            Check(Has(text, "MASSSOURCELOAD \"MsSrc1\" \"Dead\" 1234.5"), "the mass source's pattern");
            Check(Has(text, "LOADCASE \"Modal\" TYPE \"Modal - Ritz\" INITCOND \"PRESET\"") && Has(text, "LOADCASE \"Modal\" ACCEL \"UX\"")
                && Has(text, "LOADCASE \"Modal\" MAXMODES 12 MINMODES 1"), "the modal case");
            Check(Has(text, "LOADCASE \"Dead\" LOADPAT \"Dead\" SF 1.2"), "the linear static case");
            Check(!text.Contains("~LLRF"), "the program's own case is not written");
            Check(Has(text, "COMBO \"1.4D\" TYPE \"Linear Add\"") && Has(text, "COMBO \"1.4D\" DESIGN \"Concrete\" COMBOTYPE \"Strength\"")
                && Has(text, "COMBO \"1.4D\" LOADCASE \"Dead\" SF 1.4"), "the combination");
            Check(Has(text, "FUNCTION \"RampTH\" TIMEVAL \"0  0  1.5  1\""), "the function's values");
            Check(Has(text, "GROUP \"Cores\"") && Has(text, "GROUP \"Cores\" CONCRETEDESIGN") && !Has(text, "GROUP \"All\""), "groups, not the program's own All");
            var model = E2kReader.Read(text);
            Check(model.LoadPatterns.Count == 1 && model.LoadPatterns[0].Name == "Dead", "the model holds the pattern");
        });
        yield return ("an .edb's staged construction case gives its stages: structure added by story, loads by pattern", () =>
        {
            // Field places learnt from Model-C (saved by 19.1) against the program's own .e2k (Ahmed 2026-12-04).
            var tower = Blank("Tower", 3);
            tower.Items![10] = List(Blank("Story", 3, ("Name", Txt("Story2")), ("Height", Dbl(3))), Blank("Story", 3, ("Name", Txt("Story1")), ("Height", Dbl(3))),
                Blank("Story", 3, ("Name", Txt("Base")), ("Elevation", Dbl(0))));
            var s1 = Section(36,
                (1, Rec("ProjectStartup", 1, 8, (1, Int(6)), (2, Int(4)), (3, Int(2)))),
                (2, Rec("ProjectInformation", 1, 4, (0, Txt("", "Title1")), (1, Txt("", "Title2")))),
                (7, Rec("DimensionData", 1, 2, (1, Dbl(0.001)))),
                (31, Rec("LLRFPreferences", 1, 12, (2, Int(3)), (11, Int(1)))),
                (33, List(tower)));
            var b = new Value { Kind = Kind.Byte, Number = 1 };
            var stage = Rec("Stage", 1, 12, (0, Dbl(0)), (2, b), (3, Txt("Stage1", "Name")), (4, Int(2)), (5, List(Int(1), Int(4))), (6, List(Int(9), Int(9))),
                (7, List(Int(10002), Int(10002))), (8, List(Dbl(1), Dbl(1))), (9, List(Int(0), Int(1))), (10, List(Int(0), Int(1))), (11, List(Dbl(1), Dbl(1.1))));
            // A stage with a duration and a comment that adds a group (ao-2, ETABS 23.2): object type 0 is a group by its
            // 1-based place in the group list.
            var stage2 = Rec("Stage", 1, 12, (0, Dbl(5)), (1, Txt("Story 2 + Dead")), (2, b), (3, Txt("Stage2", "Name")), (4, Int(1)), (5, List(Int(1))), (6, List(Int(0))),
                (7, List(Int(2))), (8, List(Dbl(0))), (9, List(Int(0))), (10, List(Int(0))), (11, List(Dbl(0))));
            var control = Rec("ControlDisplacement", 1, 15, (5, List(stage, stage2)));
            var patterns = List(Rec("LoadPattern", 4, 26, (0, Txt("OW", "Name")), (3, Int(1, "Type")), (16, Dbl(1, "SelfWeight")), (19, List())));
            var cases = List(Rec("LoadCase", 13, 72, (0, Txt("SC", "Name")), (5, Int(3, "Type")), (8, Int(-1)), (18, List()), (20, List(control))));
            var groups = Section(1, (0, List(Blank("Group", 7, ("Name", Txt("All")), ("IsAll", b)), Blank("Group", 7, ("Name", Txt("ST1"))))));
            var text = EdbModel.E2k("ETABS", "23.2.0", s1, Section(14), Section(1), Section(12, (0, patterns), (3, cases)), groups, Section(1)); // ETABS itself
            Check(Has(text, "LOADCASE \"SC\" STAGE \"Stage1\" PROVIDEOUTPUT \"Yes\""), "the stage and its output");
            Check(Has(text, "LOADCASE \"SC\" STAGE \"Stage1\" OPERATION \"Add Structure\" OBJECTTYPE \"Story\" OBJECTNAME \"Story1\" AGE 1"), "structure added on the second story from the top");
            Check(Has(text, "LOADCASE \"SC\" STAGE \"Stage1\" OPERATION \"Load Objects\" OBJECTTYPE \"Story\" OBJECTNAME \"Story1\" LOADTYPE \"Load Pattern\" LOADNAME \"OW\" SF 1.1"), "its load");
            Check(Has(text, "LOADCASE \"SC\" STAGE \"Stage2\" DURATION 5 PROVIDEOUTPUT \"Yes\" USERCOMMENT \"Story 2 + Dead\""), "a stage's duration and comment");
            Check(Has(text, "LOADCASE \"SC\" STAGE \"Stage2\" OPERATION \"Add Structure\" OBJECTTYPE \"Group\" OBJECTNAME \"ST1\" AGE 0"), "a group added");
            Check(Has(text, "LOADCASE \"SC\" TYPE \"Nonlinear Static Staged Construction\" INITCOND \"NONE\" MASSSOURCE \"Previous\""), "no initial case");
        });
        yield return ("an .edb's analysis options give the active DOF, hinges, P-delta and auto mesh as the program's own text", () =>
        {
            // The run record's bytes after its DOF list as ETABS 23.2 saved them in the analysis-options capture
            // (edb-older-versions/samples/analysis-options ao-1 and ao-2, Ahmed 2026-12-04), with the lines its .e2k holds.
            const string ao1 = "00000000000100000001400000000100000000010000000001000000010000000300000006000000010000000000000000000000002077400000000000e07a40000000000000e03f010056f146e6913f383f02000000000000000000000000000000000000000000000000000102000000000000000000000001000000060000000000000000c07240060000000000000000c0724092cb7f48bf7d5d3f0000000000000000000000000000000000000000000000000000000000000101000000";
            const string ao2 = "00000000000100000001400000000100000000010000000001000000030000000300000006000000010000000000000000000000001083400000000000207240000000000000e03f01002d431cebe2361a3f01000000000000000000000000000000000000000000000000000002000000000000000000000001000000060000000000000000c07240060000000000000000c0724092cb7f48bf7d5d3f0000000000000000000000000000000000000000000000000000000000000101000000";
            string Text(string hex, params long[] dof)
            {
                var run = new Value { Kind = Kind.Record, Class = "RunArray", Format = 11, Items =
                    [Txt("23522838-af53-4ec4-a481-a4e3065680f4"), List([.. dof.Select(d => Int(d))]), new Value { Kind = Kind.Raw, Bytes = Convert.FromHexString(hex) }] };
                var s1 = Section(36,
                    (1, Rec("ProjectStartup", 1, 8, (1, Int(6)), (2, Int(4)), (3, Int(2)))),
                    (2, Rec("ProjectInformation", 1, 4, (0, Txt("", "Title1")), (1, Txt("", "Title2")))),
                    (7, Rec("DimensionData", 1, 2, (1, Dbl(0.001)))),
                    (11, run),
                    (31, Rec("LLRFPreferences", 1, 12, (2, Int(3)), (11, Int(1)))));
                var patterns = List(Blank("LoadPattern", 4, ("Name", Txt("Dead")), ("Type", Int(1)), ("SelfWeight", Dbl(1)), ("PDeltaFactor", Dbl(1.3))),
                    Blank("LoadPattern", 4, ("Name", Txt("Live")), ("Type", Int(3)), ("PDeltaFactor", Dbl(0.7))));
                return EdbModel.E2k("ETABS", "23.2.0", s1, Section(14), Section(1), Section(12, (0, patterns)), List(List()), Section(1)); // ETABS itself
            }
            var one = Text(ao1, 1, 1, 1, 0, 0, 1);
            Check(Has(one, "ACTIVEDOF \"UX UY UZ RZ\""), "the active DOF");
            Check(Has(one, "MODELHINGESINLINKS \"Yes\" HINGEDAMPINGOPTION \"KT\""), "hinges in links");
            Check(Has(one, "PDELTA METHOD \"ITERATIVE\" TOL 0.00037") && Has(one, "PDELTA LOAD \"Dead\" FACTOR 1.3") && Has(one, "PDELTA LOAD \"Live\" FACTOR 0.7"), "iterative P-delta with its loads");
            Check(Has(one, "AUTOMESHOPTIONS MESHTYPE \"RECTANGULAR\" LOCALIZEDFLOORMESHING \"Yes\" FLOORMESHMERGEJOINTS \"Yes\" FLOORMESHMAXSIZE 370 WALLMESHMAXSIZE 430"), "rectangular mesh");
            var two = Text(ao2, 1, 1, 1, 1, 1, 1);
            Check(Has(two, "ACTIVEDOF \"UX UY UZ RX RY RZ\"") && Has(two, "MODELHINGESINLINKS \"No\""), "all DOF, hinges within elements");
            Check(Has(two, "PDELTA METHOD \"NONITERATIVE\"") && !two.Contains("PDELTA  LOAD"), "non-iterative P-delta, no loads");
            Check(Has(two, "AUTOMESHOPTIONS MESHTYPE \"GENERAL\" FLOORMESHMAXSIZE 610 WALLMESHMAXSIZE 290"), "general mesh");
            // A model first made in ETABS 2016 holds two texts at bytes 100 and 103 where a 23.2 model holds a 0 byte each
            // (Example01, reader thread 2026-12-04); the places after them are still read as the program's own saves.
            var raw = Convert.FromHexString(ao1);
            Value Raw(int from, int to) => new() { Kind = Kind.Raw, Bytes = raw[from..to] };
            var older = new Value { Kind = Kind.Record, Class = "RunArray", Format = 11, Items =
                [Txt("23522838-af53-4ec4-a481-a4e3065680f4"), List(Int(1), Int(1), Int(1), Int(0), Int(0), Int(1)),
                 Raw(0, 100), Txt("~NothingString~"), Raw(101, 103), Txt("C:\\Program Files\\ETABS\\Example.xml"), Raw(104, raw.Length)] };
            var s1Older = Section(36,
                (1, Rec("ProjectStartup", 1, 8, (1, Int(6)), (2, Int(4)), (3, Int(2)))),
                (2, Rec("ProjectInformation", 1, 4, (0, Txt("", "Title1")), (1, Txt("", "Title2")))),
                (7, Rec("DimensionData", 1, 2, (1, Dbl(0.001)))),
                (11, older),
                (31, Rec("LLRFPreferences", 1, 12, (2, Int(3)), (11, Int(1)))));
            var three = EdbModel.E2k("ETABS", "23.2.0", s1Older, Section(14), Section(1), Section(12), List(List()), Section(1)); // ETABS itself
            Check(Has(three, "MODELHINGESINLINKS \"Yes\" HINGEDAMPINGOPTION \"KT\"")
                && Has(three, "AUTOMESHOPTIONS MESHTYPE \"RECTANGULAR\" LOCALIZEDFLOORMESHING \"Yes\" FLOORMESHMERGEJOINTS \"Yes\" FLOORMESHMAXSIZE 370 WALLMESHMAXSIZE 430"),
                "a model from an older version, its texts counted as one byte each");
        });
        yield return ("an .edb's settings give ETABS 23.2's SAPFire, cracking, recovery, miscellaneous and graphics rows", () =>
        {
            // The run record's bytes after its DOF list, misc options and font sizes as ETABS 23.2 saved them: tables-a
            // (multithreaded solver, separate process, 2 parallel, 4 threads, cracking 0.003 / 0.001, crosshairs, fonts 10 and 3)
            // and tables-b b6 (design threads 3, recovery threads 5, memory-mapped files Yes), Ahmed 2026-12-04.
            const string tablesA = "00000000000200000001400000000100000000010200000002000000030000000300000006000000010000000000000000000000008893400000000000889340000000000000e03f01002d431cebe2361a3f01000000000000000000000000000000000000000000000000000102000000000000000000000001000000060000000000000000c07240060000000000000000c07240fa7e6abc7493683ffca9f1d24d62503f000400000000000000000000000000000000000000000101000000";
            const string b6 = "00000000000100000001400000000100000000010000000001000000030000000300000006000000010000000000000000000000008893400000000000889340000000000000e03f01002d431cebe2361a3f00000000000000000000000000000000000000000000000000000102000000000000000000000001000000060000000000000000c07240060000000000000000c0724092cb7f48bf7d5d3f0000000000000000000000000000000000030000000500000001000000010101000000";
            Dictionary<string, Dictionary<string, string>> Rows(string hex, params long[] misc)
            {
                var run = new Value { Kind = Kind.Record, Class = "RunArray", Format = 11, Items =
                    [Txt("23522838-af53-4ec4-a481-a4e3065680f4"), List(Int(1), Int(1), Int(1), Int(0), Int(0), Int(1)), new Value { Kind = Kind.Raw, Bytes = Convert.FromHexString(hex) }] };
                var s1 = Section(36, (7, Rec("DimensionData", 1, 22, (11, Int(5)), (13, Int(15)), (14, Int(10)), (15, Int(3)), (16, Int(60)))), (11, run),
                    (12, Rec("MiscOptions", 6, 19, misc.Select((v, i) => (i, Int(v))).ToArray())));
                return EdbModel.OptionRows(s1, ["6", "8", "10", "12", "14", "16", "18", "20"]).ToDictionary(x => x.Table, x => x.Row);
            }
            var a = Rows(tablesA, 1, 0, 1, 1, 0, 0, 196865, 0, 0, 1, 1, 65793, 0, 0, 131072, 0, 0, 1, 65793);
            var sap = a["Analysis Options - SAPFire Options"];
            Check(sap["SolverOpt"] == "Multithreaded" && sap["AnalysisPro"] == "Separate Process" && sap["NumParallel"] == "2" && sap["NumAThreads"] == "4" && sap["MaxFileSize"] == "0", "SAPFire options");
            Check(a["Analysis Options - Cracking Analysis Options"]["ReinfSource"] == "User and Designed" && a["Analysis Options - Cracking Analysis Options"]["TopSpacing"] == "", "cracking from user and designed rebar");
            var crack = a["Analysis Options - Cracking Analysis Options"];
            Check(crack["MinTenRat"] == "0.003" && crack["MinCompRat"] == "0.001", "cracking ratios");
            var misc = a["Miscellaneous Options"];
            Check(misc["Crosshairs"] == "Yes" && misc["MomentTens"] == "Yes" && misc["ModelExp"] == "Yes" && !misc.ContainsKey("AniSound"), "miscellaneous options");
            var graphics = a["Preferences - Graphics"];
            Check(graphics["MaxFontSize"] == "10" && graphics["MinFontSize"] == "3" && graphics["MinPLineThick"] == "5" && graphics["AutoZoomStep"] == "15" && graphics["ShrinkFactor"] == "60", "graphics");
            var b = Rows(b6, 1, 0, 1, 0, 1, 1, 196865, 0, 0, 1, 1, 65793, 0, 0, 131072, 0, 0, 0, 65792);
            var recovery = b["Analysis Options - Design and Response Recovery Options"];
            Check(recovery["NumDThreads"] == "3" && recovery["NumRThreads"] == "5" && recovery["UseMMFiles"] == "Yes" && recovery["AllowDiff"] == "Yes", "design and recovery threads");
            Check(b["Analysis Options - SAPFire Options"] is { } adv && adv["SolverOpt"] == "Advanced" && adv["AnalysisPro"] == "Auto" && adv["NumParallel"] == "", "the advanced solver shows no parallel count");
            // tables-b b9 (multithreaded in the GUI process, max file size 500, Quick cracking rebar at 200 and 250) and b10
            // (memory-mapped files No, allow model differences Yes).
            var nine = Rows("00000000000200000001400000000100000000010100000001000000030000000300000006000000010000000000000000000000008893400000000000889340000000000000e03f01002d431cebe2361a3f00000000000000000000000000000000000000000000000000000102000000000000000000000002000000060000000000000000006940080000000000000000406f4092cb7f48bf7d5d3f00000000000000000000000000f4010000000000000000000000000000000101000000", 1, 0, 1, 1, 1, 0, 196865, 0, 0, 1, 1, 65793, 0, 0, 131072, 0, 0, 0, 65793);
            Check(nine["Analysis Options - SAPFire Options"] is { } gui && gui["SolverOpt"] == "Multithreaded" && gui["AnalysisPro"] == "GUI Process" && gui["NumParallel"] == "" && gui["MaxFileSize"] == "500", "SAPFire in the GUI process");
            Check(nine["Analysis Options - Cracking Analysis Options"] is { } quick && quick["ReinfSource"] == "Quick" && quick["TopSpacing"] == "200" && quick["BotSpacing"] == "250" && quick["TopBarSize"] == "16" && quick["BotBarSize"] == "20", "quick cracking rebar");
            var ten = Rows("00000000000100000001400000000100000000010000000001000000030000000300000006000000010000000000000000000000008893400000000000889340000000000000e03f01002d431cebe2361a3f00000000000000000000000000000000000000000000000000000102000000000000000000000001000000060000000000000000c07240060000000000000000c0724092cb7f48bf7d5d3f00000000000000000000000000000000000000000000000000ffffffff010101000000", 1, 0, 1, 1, 1, 0, 196865, 0, 0, 1, 1, 65793, 0, 0, 131072, 0, 0, 0, 65793)["Analysis Options - Design and Response Recovery Options"];
            Check(ten["UseMMFiles"] == "No" && ten["AllowDiff"] == "Yes" && ten["NumDThreads"] == "0", "memory-mapped files no, model differences allowed");
            Check(b["Miscellaneous Options"]["MomentTens"] == "No" && b["Miscellaneous Options"]["ModelExp"] == "No", "Model-C's options");
        });
        yield return ("an .edb floor's auto mesh and Add Restraints tick give the program's own words (tables-b b1, ao-1, edits3/123)", () =>
        {
            static string Floor(long mesh, long restraint, Action<Value>? more = null, int format = 30) => Objects(f =>
            {
                f.Items![f.Items.FindIndex(x => x.Name == "WallMesh")] = Int(0, "WallMesh");
                f.Items[40] = Int(mesh); f.Items[46] = Int(4); f.Items[47] = Int(3); f.Items[52] = Int(restraint);
                more?.Invoke(f);
            }, format);
            const string Head = "AREAASSIGN \"F1\" \"Story1\" SECTION \"#1\" DIAPH \"#1\" ";
            const string Tail = " CARDINALPOINT \"MIDDLE\" TRANSFORMSTIFFNESSFOROFFSETS \"No\"";
            Check(Has(Floor(-3, 1), Head + "OBJMESHTYPE \"MESHN1XN2\" MESHFLOORN1 4 MESHFLOORN2 3 ADDRESTRAINT \"Yes\"" + Tail), "N1 x N2 with Add Restraints ticked");
            Check(Has(Floor(-3, 0), Head + "OBJMESHTYPE \"MESHN1XN2\" MESHFLOORN1 4 MESHFLOORN2 3 ADDRESTRAINT \"No\"" + Tail), "and not ticked");
            Check(Has(Floor(-2, 0), Head + "OBJMESHTYPE \"NOAUTOMESH\" ADDRESTRAINT \"No\"" + Tail), "no auto mesh");
            Check(Has(Floor(0, 0), Head + "OBJMESHTYPE \"DEFAULT\" ADDRESTRAINT \"No\"" + Tail), "the default");
            Check(Has(Floor(5, 0), Head + "ADDRESTRAINT \"No\"" + Tail), "a floor from before these options writes no mesh word");
            Check(Has(Floor(-4, 1, f => { f.Items![41] = Int(1); f.Items[42] = Int(1); f.Items[44] = Int(1); f.Items[45] = Dbl(0.37); }),
                Head + "OBJMESHTYPE \"AUTOMESH\" MESHAT \"BEAMS\" MESHAT \"WALLS\" MAXMESHSIZE 0.37 ADDRESTRAINT \"Yes\"" + Tail), "auto at beams and walls with a largest size");
            Check(Has(Floor(-4, 0, f => { f.Items![41] = Int(1); f.Items[42] = Int(1); f.Items[45] = Dbl(0.37); }),
                Head + "OBJMESHTYPE \"AUTOMESH\" MESHAT \"BEAMS\" MESHAT \"WALLS\" ADDRESTRAINT \"No\"" + Tail), "the size only when its tick is on");
            // Format 26 (Model-C, first made in ETABS 19.1) has no Add Restraints byte: field 52 there is the next byte, and
            // ETABS reads every such floor as "Yes" (table-reading thread 2026-12-04).
            Check(Has(Floor(5, 0, format: 26), Head + "ADDRESTRAINT \"Yes\"" + Tail), "a floor of format 26 is always Yes");
        });

        yield return ("an .edb's automatic seismic and wind definitions give the program's own lines (tables-b b11)", () =>
        {
            // Stories top first: Story1 (1), Base (2). Patterns: Dead (1), EQ (2), W (3).
            var asce = Rec("AutoSeismicLoad", 10, 230, (1, Int(18)), (4, Int(2)), (8, Int(1)), (10, Int(1)), (12, Int(1)), (15, Int(3)), (18, Dbl(0.83)),
                (20, Int(1)), (22, Int(2)), (27, Dbl(0.051)), (111, Int(2)), (112, Int(4)), (116, Dbl(1.11)), (117, Dbl(0.41)), (118, Dbl(12)),
                (121, Dbl(6.5)), (122, Dbl(2.75)), (123, Dbl(4.25)), (124, Dbl(1.5)));
            var text = Objects(seismic: asce);
            Check(Has(text, "SEISMIC \"EQ\" \"ASCE 7-10\" DIR \"X X+ECC X-ECC\" ECC 0.051 TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" PERIODTYPE \"USER\" USERT 0.83 " +
                "OPTION USER R 6.5 OMEGA 2.75 CD 4.25 I 1.5 SITECLASS \"D\" Ss 1.11 S1 0.41 TL 12"), "ASCE 7-10 with a user period and site class D");
            var ec8 = Rec("AutoSeismicLoad", 10, 230, (1, Int(15)), (4, Int(2)), (9, Int(1)), (15, Int(1)), (20, Int(1)), (22, Int(2)), (27, Dbl(0.052)),
                (162, Dbl(0.23)), (163, Int(10)), (164, Int(1)), (165, Int(4)), (171, Dbl(3.3)), (172, Dbl(0.85)), (173, Dbl(0.065)));
            Check(Has(Objects(seismic: ec8), "SEISMIC \"EQ\" \"EUROCODE8 2004\" DIR \"Y\" TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" PERIODTYPE \"APPROXIMATE\" CT 0.065 " +
                "COUNTRY \"Portugal\" AG 0.23 SPECTRUMTYPE 1 GROUNDTYPE D Q 3.3 LAMBDA 0.85"), "Eurocode 8 approximate, Portugal, ground D");
            var user = Rec("AutoSeismicLoad", 10, 230, (1, Int(9)), (4, Int(2)), (8, Int(1)), (15, Int(2)), (20, Int(1)), (22, Int(2)), (27, Dbl(0.053)), (219, Dbl(0.037)), (220, Dbl(1.6)));
            Check(Has(Objects(seismic: user), "SEISMIC \"EQ\" \"User Coefficient\" DIR \"X\" TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" SHEARCOEFF 0.037 HEIGHTEXPONENT 1.6"), "user coefficient, no period");
            Check(!Objects(seismic: Rec("AutoSeismicLoad", 10, 230, (1, Int(3)), (4, Int(2)))).Contains("SEISMIC"), "a code not learnt writes no line");
            var noEcc = Rec("AutoSeismicLoad", 10, 230, (1, Int(9)), (4, Int(2)), (8, Int(1)), (20, Int(1)), (22, Int(2)), (27, Dbl(0.05)), (219, Dbl(0.037)), (220, Dbl(1.6)));
            Check(Has(Objects(seismic: noEcc), "SEISMIC \"EQ\" \"User Coefficient\" DIR \"X\" TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" SHEARCOEFF 0.037 HEIGHTEXPONENT 1.6"), "no ECC without an eccentric direction (b12)");

            // The other codes from b13-autocodes (2026-12-04): a code's word list, an option by its place, an unseen one refused.
            var nbcc = Rec("AutoSeismicLoad", 10, 265, (1, Int(26)), (4, Int(2)), (10, Int(1)), (15, Int(3)), (18, Dbl(0.51)), (20, Int(1)), (22, Int(2)), (27, Dbl(0.058)),
                (242, Int(4)), (243, Int(1)), (244, Dbl(0.511)), (245, Dbl(1.18)), (246, Dbl(0.683)), (247, Dbl(0.343)), (248, Dbl(0.183)), (250, Dbl(0.026)), (251, Dbl(0.0093)),
                (259, Dbl(5.05)), (260, Dbl(1.53)), (261, Dbl(1.25)), (262, Dbl(1.26)));
            Check(Has(Objects(seismic: nbcc), "SEISMIC \"EQ\" \"NBCC 2015\" DIR \"X+ECC\" ECC 0.058 TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" PERIODTYPE \"USER\" USERT 0.51 " +
                "STRUCTURETYPE \"CMF\" Rd 5.05 Ro 1.53 IE 1.25 Mv 1.26 SITECLASS \"D\" PGA 0.511 S02 1.18 S05 0.683 S1 0.343 S2 0.183 S5 0.026 S10 0.0093"), "NBCC 2015 as b13-1 writes it");
            var as1170 = Rec("AutoSeismicLoad", 10, 265, (1, Int(16)), (4, Int(2)), (10, Int(1)), (15, Int(3)), (18, Dbl(0.502)), (20, Int(1)), (22, Int(2)), (27, Dbl(0.052)),
                (175, Int(4)), (176, Dbl(1.32)), (177, Dbl(0.091)), (178, Dbl(0.771)), (179, Dbl(2.01)));
            Check(Has(Objects(seismic: as1170), "SEISMIC \"EQ\" \"AS 1170 2007\" DIR \"X+ECC\" ECC 0.052 TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" PERIODTYPE \"USER\" USERT 0.502 " +
                "SITECLASS D KP 1.32 Z 0.091 SP 0.771 MU 2.01"), "AS 1170 2007's site class unquoted, as ETABS writes it");
            var chinese = Rec("AutoSeismicLoad", 10, 265, (1, Int(8)), (4, Int(2)), (8, Int(1)), (15, Int(3)), (18, Dbl(0.601)), (20, Int(1)), (22, Int(2)),
                (68, Dbl(0.161)), (69, Int(5)), (70, Dbl(0.057)), (71, Dbl(0.402)), (72, Dbl(1)), (73, Dbl(1.09)));
            Check(Has(Objects(seismic: chinese), "SEISMIC \"EQ\" \"Chinese 2010\" DIR \"X\" TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" PERIODTYPE \"USER\" USERT1 0.601 " +
                "ALPHAMAX 0.161 SI \"8 (0.30g)\" DAMPRATIO 0.057 TG 0.402 PTDF 1 ENHANCEFAC 1.09"), "Chinese 2010 with its intensity");
            chinese.Items![69] = Int(2);
            Check(!Objects(seismic: chinese).Contains("SEISMIC"), "an intensity not seen writes no line");
            // Program calculated and approximate periods from b16 and b17 (2026-12-04): NBCC writes its Ct type for both.
            nbcc.Items![15] = Int(2);
            Check(Has(Objects(seismic: nbcc), "SEISMIC \"EQ\" \"NBCC 2015\" DIR \"X+ECC\" ECC 0.058 TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" PERIODTYPE \"PROGCALC\" CTTYPE 0 " +
                "STRUCTURETYPE \"CMF\" Rd 5.05 Ro 1.53 IE 1.25 Mv 1.26 SITECLASS \"D\" PGA 0.511 S02 1.18 S05 0.683 S1 0.343 S2 0.183 S5 0.026 S10 0.0093"), "NBCC 2015 program calculated, as b16 writes it");
            nbcc.Items![15] = Int(1);
            Check(Has(Objects(seismic: nbcc), "SEISMIC \"EQ\" \"NBCC 2015\" DIR \"X+ECC\" ECC 0.058 TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" PERIODTYPE \"APPROXIMATE\" CTTYPE 0 " +
                "STRUCTURETYPE \"CMF\" Rd 5.05 Ro 1.53 IE 1.25 Mv 1.26 SITECLASS \"D\" PGA 0.511 S02 1.18 S05 0.683 S1 0.343 S2 0.183 S5 0.026 S10 0.0093"), "NBCC 2015 approximate, as b17 writes it");
            nbcc.Items![15] = Int(0);
            Check(!Objects(seismic: nbcc).Contains("SEISMIC"), "a period type not seen for the code writes no line");

            var exposure = Rec("WindExposure", 1, 2, (0, Int(1)), (1, List(Rec("WindExposureSet", 1, 10, (0, Dbl(90))))));
            var a710 = Rec("AutoWindLoad", 11, 113, (1, Int(18)), (4, Int(3)), (11, Int(1)), (13, Int(2)), (19, Int(1)), (20, Dbl(0.75)), (21, Dbl(0.45)), (27, exposure),
                (36, Int(1)), (40, Dbl(91)), (41, Int(1)), (44, Dbl(1.07)), (45, Dbl(0.88)), (46, Dbl(0.83)), (48, Int(2)), (49, Dbl(0.12)), (50, Dbl(0.17)));
            text = Objects(wind: a710);
            Check(Has(text, "WIND \"W\" \"ASCE 7-10\" EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.75 LEEWARDCP 0.45 TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" " +
                "SPEED 91 EXPOSURE \"B\" KZT 1.07 GUSTFACTOR 0.83 KD 0.88 CASE 2 E1 0.12 E2 0.17"), "ASCE 7-10 wind with the user's Cp");
            Check(Has(text, "WINDEXPOSURE \"W\" \"SET\" \"1\" ANGLE 90"), "its exposure set and angle");
            var a716 = Rec("AutoWindLoad", 11, 113, (1, Int(27)), (4, Int(3)), (11, Int(1)), (13, Int(2)), (14, Int(1)), (15, Dbl(2.5)), (19, Int(1)), (27, exposure),
                (40, Dbl(103)), (41, Int(2)), (42, Dbl(0.93)), (44, Dbl(1.04)), (45, Dbl(0.86)), (46, Dbl(0.84)), (48, Int(5)), (49, Dbl(0.13)), (50, Dbl(0.16)));
            Check(Has(Objects(wind: a716), "WIND \"W\" \"ASCE 7-16\" EXPOSUREFROM \"DIAPHRAGMS\" USERCP \"No\" TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" PARAPETHEIGHT 2.5 " +
                "SPEED 103 EXPOSURE \"C\" KE 0.93 KZT 1.04 GUSTFACTOR 0.84 KD 0.86 CASE ALL E1 0.13 E2 0.16"), "ASCE 7-16 with a parapet, all cases");
            var area = Rec("AutoWindLoad", 11, 113, (1, Int(18)), (4, Int(3)), (11, Int(1)), (13, Int(2)), (19, Int(2)), (27, exposure),
                (40, Dbl(97)), (41, Int(3)), (44, Dbl(1.03)), (45, Dbl(0.82)), (46, Dbl(0.86)), (48, Int(1)));
            text = Objects(wind: area);
            Check(Has(text, "WIND \"W\" \"ASCE 7-10\" EXPOSUREFROM \"AREAS\" TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" SPEED 97 EXPOSURE \"D\" KZT 1.03 GUSTFACTOR 0.86 KD 0.82")
                && !text.Contains("WINDEXPOSURE"), "exposure from the areas: no Cp, case or exposure sets");
            // An open structure, exposure from the frames (T17, 2026-12-31).
            (area.Items![19], area.Items[47]) = (Int(3), Dbl(0.21));
            text = Objects(wind: area);
            Check(Has(text, "WIND \"W\" \"ASCE 7-10\" EXPOSUREFROM \"FRAMES\" TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" SPEED 97 EXPOSURE \"D\" KZT 1.03 GUSTFACTOR 0.86 KD 0.82 SGRATIO 0.21")
                && !text.Contains("WINDEXPOSURE"), "exposure from the frames");
            var ec1 = Rec("AutoWindLoad", 11, 113, (1, Int(16)), (4, Int(3)), (11, Int(1)), (13, Int(2)), (19, Int(1)), (20, Dbl(0.7)), (21, Dbl(0.4)), (27, exposure),
                (87, Dbl(1.2)), (88, Dbl(31)), (89, Int(3)), (90, Dbl(1.15)), (91, Dbl(0.9)), (92, Dbl(0.95)));
            Check(Has(Objects(wind: ec1), "WIND \"W\" \"EUROCODE1 2005\" EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.7 LEEWARDCP 0.4 TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" " +
                "VB 31 TERRAIN \"III\" ORO 1.15 K11 0.9 CSCD 0.95 RHO 1.2"), "Eurocode 1 terrain III");
            // Wind codes from b13-4 and b13-5: Cp always for NBCC, Chinese 2010's own words before the stories and its
            // options in the two halves of field 60, a code with exposure from the areas refused.
            var nbccW = Rec("AutoWindLoad", 11, 113, (1, Int(24)), (4, Int(3)), (11, Int(1)), (13, Int(2)), (19, Int(1)), (20, Dbl(0.806)), (21, Dbl(0.506)), (27, exposure),
                (29, Dbl(1.09)), (30, Dbl(0.703)), (31, Dbl(2.03)), (32, Int(2)), (35, Dbl(1.08)), (48, Int(2)), (49, Dbl(0.151)), (50, Dbl(0.152)));
            text = Objects(wind: nbccW);
            Check(Has(text, "WIND \"W\" \"NBCC 2015\" EXPOSUREFROM \"DIAPHRAGMS\" WINDWARDCP 0.806 LEEWARDCP 0.506 TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" " +
                "VELOCITYPRESSURE 0.703 CG 2.03 CT 1.08 IW 1.09 TERRAINTYPE \"ROUGH\" CASE 2 E1 0.151 E2 0.152") && Has(text, "WINDEXPOSURE \"W\" \"SET\" \"1\" ANGLE 90"), "NBCC 2015 wind as b13-5 writes it");
            var options = new byte[8]; BitConverter.GetBytes(1).CopyTo(options, 4);
            var chineseW = Rec("AutoWindLoad", 11, 113, (1, Int(10)), (4, Int(3)), (11, Int(1)), (13, Int(2)), (19, Int(1)), (27, exposure),
                (55, Dbl(0.451)), (56, Dbl(0.001)), (57, Dbl(1.36)), (58, Int(3)), (59, Dbl(0.051)), (60, new Value { Kind = Kind.Double, Bytes = options }), (61, Dbl(0.602)),
                (68, Dbl(12001)), (69, Int(1)), (72, Dbl(0.701)), (73, Dbl(0.101)), (74, Int(1)), (76, Dbl(0.601)));
            Check(Has(Objects(wind: chineseW), "WIND \"W\" \"Chinese 2010\" EXPOSUREFROM \"DIAPHRAGMS\" BLDGWIDTH 0.001 SHAPECOEFUS 1.36 TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" " +
                "BLDGDEPTH 12001 CONSIDERACROSSWIND \"Yes\" RATIOB 0.101 LATERALPERIOD 0.701 CONSIDERTORSIONWIND \"Yes\" TORSIONPERIOD 0.601 BASICPRES 0.451 GRNDROUGH \"C\" " +
                "PHIZOPT \"MODAL ANALYSIS\" T1OPT \"USER\" DAMPRATIO 0.051 USERT1 0.602"), "Chinese 2010 wind with a user T1");
            chineseW.Items![60] = new Value { Kind = Kind.Double, Bytes = new byte[8] }; chineseW.Items[69] = Int(0); chineseW.Items[74] = Int(0);
            Check(Has(Objects(wind: chineseW), "WIND \"W\" \"Chinese 2010\" EXPOSUREFROM \"DIAPHRAGMS\" BLDGWIDTH 0.001 SHAPECOEFUS 1.36 TOPSTORY \"Story1\" BOTTOMSTORY \"Base\" " +
                "BASICPRES 0.451 GRNDROUGH \"C\" PHIZOPT \"MODAL ANALYSIS\" T1OPT \"MODAL ANALYSIS\" DAMPRATIO 0.051"), "Chinese 2010 wind with its defaults, as b16 writes it");
            chineseW.Items[69] = Int(1);
            Check(!Objects(wind: chineseW).Contains("WIND \""), "across wind on and torsion off, not captured, writes no line");
            nbccW.Items![19] = Int(2);
            Check(!Objects(wind: nbccW).Contains("WIND \""), "exposure from the areas, not captured for these codes, writes no line");
            Check(EdbModel.Reads("LOAD PATTERNS", "SEISMIC \"EQ\" \"ASCE 7-10\"") && EdbModel.Reads("LOAD PATTERNS", "WINDEXPOSURE \"W\" \"SET\" \"1\" ANGLE 0"), "the lines are compared");
        });

        yield return ("an .edb's eigen modal case gives its modes, shift, cutoff and tolerance (tables-b b7)", () =>
        {
            var control = Rec("SolutionControl", 6, 6, (0, Int(15)), (1, Int(2)), (3, Dbl(1e-8)), (4, Dbl(0.3)), (5, Dbl(0.7)));
            var text = Text(Rec("LoadCase", 13, 72, (0, Txt("Eigen", "Name")), (5, Int(6, "Type")), (8, Int(-1)), (18, List()), (29, control)));
            Check(Has(text, "LOADCASE \"Eigen\" TYPE \"Modal - Eigen\" INITCOND \"PRESET\""), "the case");
            Check(Has(text, "LOADCASE \"Eigen\" MAXMODES 15 MINMODES 2 EIGENSHIFTFREQ 0.7 EIGENCUTOFF 0.3 EIGENTOL 1E-08"), "fields 0, 1, 5, 4 and 3 of its solution control");
        });

        yield return ("an .edb's staged construction case gives how it saves results and is solved", () =>
        {
            // Field places learnt from ETABS 23.2's staged capture (pc-captures/etabs-tables-a, tables-a-SC-C, Ahmed 2026-12-04):
            // SC-B start and end of each stage, SC-C end of each stage solved by events only with steps 210 / 55 / 26.
            var s1 = Section(36,
                (1, Rec("ProjectStartup", 1, 8, (1, Int(6)), (2, Int(4)), (3, Int(2)))),
                (2, Rec("ProjectInformation", 1, 4, (0, Txt("", "Title1")), (1, Txt("", "Title2")))),
                (7, Rec("DimensionData", 1, 2, (1, Dbl(0.001)))),
                (31, Rec("LLRFPreferences", 1, 12, (2, Int(3)), (11, Int(1)))));
            Value Control(long saved, long scheme, long total, long nulls, long events)
            {
                var c = Blank("SolutionControl", 6);
                c.Items![44] = new Value { Kind = Kind.Double, Bytes = BitConverter.GetBytes(saved) };
                c.Items[48] = new Value { Kind = Kind.Byte, Number = scheme };
                c.Items[13] = Int(total); c.Items[12] = Int(nulls); c.Items[47] = Int(events);
                return c;
            }
            Value Case(string name, Value control) => Rec("LoadCase", 13, 72, (0, Txt(name, "Name")), (5, Int(3, "Type")), (8, Int(-1)), (18, List()), (20, List()), (29, control));
            var cases = List(Case("SC-B", Control(2, 1, 200, 50, 24)), Case("SC-C", Control(1, 0, 210, 55, 26)));
            var text = EdbModel.E2k("ETABS", "23.2.0", s1, Section(14), Section(1), Section(12, (0, List()), (3, cases)), List(List()), Section(1)); // ETABS itself
            Check(Has(text, "LOADCASE \"SC-B\" RESULTSSAVEDSTAGED \"StartAndEndEachStage\""), "start and end of each stage");
            Check(Has(text, "LOADCASE \"SC-B\" SOLUTIONSCHEME \"Iterative Events\" MAXTOTALSTEPS 200 MAXNULLSTEPS 50 MAXEVENTSPERSTEP 24"), "the default scheme");
            Check(Has(text, "LOADCASE \"SC-C\" RESULTSSAVEDSTAGED \"EachStageEnd\""), "end of each stage");
            Check(Has(text, "LOADCASE \"SC-C\" SOLUTIONSCHEME \"Events Only\" MAXTOTALSTEPS 210 MAXNULLSTEPS 55 MAXEVENTSPERSTEP 26"), "events only with its steps");
        });
        yield return ("an .edb's numbers are written the same on a German or Arabic Windows", () =>
        {
            var before = CultureInfo.CurrentCulture;
            var invariant = Text();
            var objects = Objects();
            try
            {
                foreach (var name in new[] { "de-DE", "ar-SA" })
                {
                    CultureInfo.CurrentCulture = new CultureInfo(name);
                    var text = Text();
                    Check(text == invariant && Objects() == objects, name + ": the same text");
                    Check(text.Contains("1234.5") && text.Contains("0.25") && !text.Contains("0,25") && !text.Contains("1.234,5"), name + ": a point, no thousands separator");
                }
            }
            finally { CultureInfo.CurrentCulture = before; }
        });
        yield return ("the section compare: numbers by value, spacing ignored, a line counted once, lines not read left out", () =>
        {
            var expected = "$ LOAD PATTERNS\r\n  LOADPATTERN \"A\"  TYPE  \"Dead\"  SELFWEIGHT  1\r\n  LOADPATTERN \"A\"  TYPE  \"Dead\"  SELFWEIGHT  1\r\n  SEISMIC \"A\" \"IBC2012\"\r\n$ GROUPS\r\n  GROUP \"G\"\r\n  GROUP \"G\"  LINE \"B1\"  \"Story1\"\r\n";
            var actual = "$ LOAD PATTERNS\r\n LOADPATTERN \"A\" TYPE \"Dead\" SELFWEIGHT 1.0000000001\r\n$ GROUPS\r\n GROUP \"G\"\r\n GROUP \"H\"\r\n";
            var results = E2kSectionDiff.Compare(expected, actual, null, EdbModel.Reads);
            var loads = results.Single(r => r.Heading == "LOAD PATTERNS");
            // The automatic load lines are compared since they are read (2026-12-04): a code not learnt shows as missing.
            Check(loads is { Expected: 3, Matched: 1 } && loads.Missing.Count == 2, "the second line and the SEISMIC line are missing");
            var groups = results.Single(r => r.Heading == "GROUPS");
            Check(groups is { Expected: 2, Matched: 1 } && groups.Missing.Single().Contains("LINE") && groups.Extra.Single().Contains("\"H\""), "a group's members are compared; an extra group is named");
            Check(E2kSectionDiff.Normal("SF  2.000000") == E2kSectionDiff.Normal("SF 2") && E2kSectionDiff.Normal("\"2.0\"") != E2kSectionDiff.Normal("\"2\""), "numbers by value, quoted names whole");
        });
    }
}
