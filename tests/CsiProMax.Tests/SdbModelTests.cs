using System.Text;
using CsiProMax.CsiTables;
using CsiProMax.ProgramFiles;
using CsiProMax.S2k;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// The model of a SAP2000 .sdb read without SAP2000 (Ahmed 2026-12-04): the records turned into SAP2000's own table
/// text. The records here are built by the test with the field places learnt from a real file (PILE 1200 MM, saved by
/// SAP2000 24.2, compared with SAP2000 26.3's export of it by <c>cpm file-model --compare</c>); that file is not put in
/// the public repo.
/// </summary>
static class SdbModelTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static Value Int(long n, string? name = null) => new() { Kind = Kind.Int32, Name = name, Number = n };
    static Value Byte(long n, string? name = null) => new() { Kind = Kind.Byte, Name = name, Number = n };
    static Value Dbl(double d, string? name = null) => new() { Kind = Kind.Double, Name = name, Bytes = BitConverter.GetBytes(d) };
    static Value Txt(string t, string? name = null) => new() { Kind = Kind.Text, Name = name, Bytes = Encoding.UTF8.GetBytes(t) };
    static Value Raw(byte[] bytes) => new() { Kind = Kind.Raw, Bytes = bytes };
    static Value List(string? name, params Value[] items) => new() { Kind = Kind.List, Name = name, Items = items.ToList() };
    static Value None(string? name = null) => new() { Kind = Kind.Record, Name = name };

    /// <summary>A record of <paramref name="size"/> fields, each a whole number 0 but those given.</summary>
    static Value Rec(string cls, int format, int size, string? name, params (int At, Value Value)[] fields)
    {
        var items = Enumerable.Range(0, size).Select(_ => Int(0)).ToList();
        foreach (var (at, v) in fields) items[at] = v;
        return new Value { Kind = Kind.Record, Name = name, Class = cls, Format = format, Items = items };
    }

    static Value Point(string name, int number, double x, double y, double z) =>
        Rec("S_POINTOBJECTS", 3, 38, null, (0, Txt(name, "Name")), (2, Txt("g-" + name, "Guid")), (4, Dbl(x, "X")), (5, Dbl(y, "Y")), (6, Dbl(z, "Z")), (34, Int(number, "Number")));

    /// <summary>A frame in SAP2000 26.3's record places (sap-vars, 2026-12-04): auto mesh at 26, 28 and in the 30-byte block
    /// at 29, output station flags in the block at 18 (0 = Yes), curved at 43, design procedure at 53, load transfer in the
    /// block at 58 (byte 64, 0 = Yes).</summary>
    static Value Frame(string name, int i, int j, int section, bool maxSpacing, int material = 0, bool noDesign = false, bool curved = false)
    {
        var mesh = new byte[30];
        mesh[0] = 1; // at frames
        BitConverter.GetBytes(4).CopyTo(mesh, 1);
        BitConverter.GetBytes(1.25).CopyTo(mesh, 5);
        BitConverter.GetBytes(17.0).CopyTo(mesh, 21);
        var stations = new byte[27];
        stations[1] = 1; // no output at point loads
        var transfer = new byte[83];
        transfer[64] = 1; // no load transfer
        var overwrite = new byte[8];
        BitConverter.GetBytes(material).CopyTo(overwrite, 4); // the material overwrite, in the last four bytes of field 11
        return Rec("S_LINEOBJECTS", 4, 58, null, (0, Txt(name, "Name")), (2, Txt("g-" + name, "Guid")), (6, Int(i, "JointI")), (7, Int(j, "JointJ")), (8, Int(section, "Section")),
            (11, new Value { Kind = Kind.Double, Bytes = overwrite }), (14, Byte(maxSpacing ? 1 : 0, "UseMaxSpacing")), (15, Dbl(0.5, "MaxStationSpacing")), (16, Int(9, "MinNumStations")),
            (9, Dbl(0)), (17, Raw(stations)), (25, Byte(1)), (39, Byte(1)), (27, Byte(0)), (28, Raw(mesh)), (42, Int(curved ? 1 : 0)), (52, Int(noDesign ? -9 : 2)), (57, Raw(transfer)),
            (18, Dbl(4)), (29, List("Releases", Int(0), Int(0), Int(0), Int(0), Int(0), Int(0))), (34, Raw(new byte[9])), (40, Int(10)));
    }

    static Value Acceptance(int ignoreTension) => Rec("MaterialAcceptanceCriteria", 1, 7, "Acceptance",
        (0, Dbl(0.01, "IOTension")), (1, Dbl(0.02, "LSTension")), (2, Dbl(0.05, "CPTension")), (3, Dbl(-0.005, "IOCompression")),
        (4, Dbl(-0.01, "LSCompression")), (5, Dbl(-0.02, "CPCompression")), (6, Int(ignoreTension, "IgnoreTension")));

    static Value Material(string name, int type, int sym, long color, Value? steel = null) =>
        Rec("S_Material", 2, 36, null, (22, Int(2)), (25, Byte(1)), (26, Dbl(5e6)), (1, Txt(name, "Name")), (2, Txt("", "Guid")), (3, Txt("Added by a test", "Notes")), (4, Int(color, "Color")), (5, Int(type, "Type")),
            (6, Txt("Grade 50", "Grade")), (7, Int(sym, "SymType")), (8, Byte(0, "TempDepend")),
            (10, List("Temperatures", Rec("S_MT", 5, 7, null, (0, Dbl(0, "Temperature")), (1, Dbl(0.8, "UnitMass")), (2, Dbl(7.85, "UnitWeight")),
                (3, List("E", Dbl(2e7), Dbl(2e7), Dbl(2e7))), (4, List("G", Dbl(7.7e6))), (5, List("U", Dbl(0.3))), (6, List("A", Dbl(1.17e-5)))))),
            (11, steel ?? None("Steel")),
            (21, Rec("S_MaterialDamping", 1, 5, "Damping", (0, Dbl(0, "ModalRatio")), (1, Dbl(0, "ViscousMass")), (2, Dbl(0, "ViscousStiff")), (3, Dbl(0, "HystereticMass")), (4, Dbl(0, "HystereticStiff")))),
            (32, Dbl(38668.8, "YieldStress")));

    static Value Steel() => Rec("S_MaterialPropertiesSteel", 3, 12, "Steel", (0, Dbl(35153.5, "Fy")), (1, Dbl(45699.5, "Fu")), (2, Dbl(38668.8, "EffFy")), (3, Dbl(50269.5, "EffFu")),
        (4, Int(1, "SSCurveOpt")), (5, Int(1, "SSHysType")), (7, Dbl(0.015, "StrainHardening")), (8, Dbl(0.11, "StrainMax")), (9, Dbl(0.17, "StrainRupture")), (10, Dbl(-0.1, "FinalSlope")),
        (11, Acceptance(0)));

    static Value Section(string name, int material, int shape, double t3, double t2) =>
        Rec("SECTIONARRAY", 6, 80, null, (0, Txt(name, "Name")), (2, Txt("", "Notes")), (3, Txt("", "LibraryFile")), (4, Txt("", "FileSection")), (5, Int(material, "Material")),
            (7, None("Concrete")), (8, Int(shape, "Shape")), (11, Dbl(t3, "T3")), (12, Dbl(t2, "T2")), (13, Dbl(0, "Tf")), (14, Dbl(0, "Tw")), (15, Dbl(0, "T2b")), (16, Dbl(0, "Tfb")),
            (27, Dbl(t3 * t2, "Area")), (28, Dbl(0.01, "J")), (29, Dbl(0.02, "I33")), (30, Dbl(0.03, "I22")), (31, Dbl(0.1, "As2")), (32, Dbl(0.1, "As3")), (33, Dbl(0.2, "Z33")),
            (34, Dbl(0.2, "Z22")), (35, Dbl(0.1, "R33")), (36, Dbl(0.1, "R22")), (43, Dbl(0.05, "S33Top")), (44, Dbl(0.05, "S33Bot")), (45, Dbl(0.04, "S22Left")), (46, Dbl(0.04, "S22Right")),
            (55, List("Modifiers", Enumerable.Range(0, 8).Select(_ => Dbl(1)).ToArray())), (59, Int(16711680, "Color")), (63, Dbl(0, "Cw")),
            (73, Rec("S_SectTimeDependentParam", 1, 4, "TimeDependent", (0, Int(0, "TypeSize")))));

    /// <summary>A load case's hysteretic damping block, where SAP2000 26.3 keeps its design type (byte 35), whether that
    /// is the user's (39), its design action (43) and whether it is run (92) (sap-vars v060 to v062).</summary>
    static byte[] Hysteretic(int design, bool user, int action, bool run)
    {
        var b = new byte[142];
        b[35] = (byte)design;
        b[39] = (byte)(user ? 1 : 0);
        b[47] = (byte)(user ? 1 : 0); // the design action is the user's too (sap-vars w004)
        b[43] = (byte)action;
        b[92] = (byte)(run ? 1 : 0);
        return b;
    }

    static Value Group(string name, Value joints, Value frames)
    {
        var design = new byte[16];
        BitConverter.GetBytes(-1).CopyTo(design, 8); // selected for aluminum design
        var fields = new List<(int, Value)> { (0, Txt(name, "Name")), (1, Int(255, "Color")), (5, Raw(design)), (14, Byte(1)), (13, Byte(0)), (7, Byte(1)), (12, Byte(1)) };
        for (var slot = 0; slot < 10; slot++)
        {
            var members = slot == 1 ? joints : slot == 2 ? frames : List(null);
            fields.Add((18 + slot, new Value { Kind = Kind.Group, Items = [Int(members.Items!.Count), members.Items.Count == 0 ? new Value { Kind = Kind.List } : members] }));
        }
        return Rec("GROUPARRAY", 2, 29, null, [.. fields]);
    }

    /// <summary>A small model's records in SAP2000's own record places: Tonf m C, three joints (one restrained), a
    /// column and a beam, a floor, a steel material and one of a type no export has shown, a rectangular section, a
    /// shell section, a pattern, a static and a modal case, a combination, a frame and an area load, a response
    /// spectrum function, a group and the dimensions record.</summary>
    static Value Model()
    {
        var dimensions = new byte[80];
        BitConverter.GetBytes(0.001).CopyTo(dimensions, 0);
        BitConverter.GetBytes(0.25).CopyTo(dimensions, 16);
        BitConverter.GetBytes(0.5).CopyTo(dimensions, 24);
        foreach (var (at, n) in new[] { (32, 3), (36, 12), (40, 2), (44, 4), (52, 10), (56, 8), (60, 5), (64, 70), (76, 240) }) BitConverter.GetBytes(n).CopyTo(dimensions, at);
        var modal = new byte[257];
        BitConverter.GetBytes(12).CopyTo(modal, 0);
        BitConverter.GetBytes(1e-9).CopyTo(modal, 12);
        BitConverter.GetBytes(2).CopyTo(modal, 4);
        BitConverter.GetBytes(1).CopyTo(modal, 8);
        BitConverter.GetBytes(0.4).CopyTo(modal, 20);
        BitConverter.GetBytes(0.3).CopyTo(modal, 28);
        modal[36] = 1;
        var items = new List<Value>
        {
            Rec("S_ProjectStartUp", 1, 2, "StartUp", (0, Int(12))),
            Rec("S_ProjectInfo", 1, 14, "ProjectInfo", Enumerable.Range(0, 13).Select(i => (i, Txt(i == 0 ? "ACME" : ""))).ToArray()),
            Rec("RUNARRAY", 7, 9, "RunOptions", (0, List("ActiveDOF", Int(1), Int(1), Int(1), Int(1), Int(1), Int(0)))),
            List("CoordSystems", Rec("COORDSYSTEMARRAY", 1, 35, null, (0, Txt("GLOBAL", "Name")), (1, Int(1)),
                (5, List("XGrids", Rec("S_GUIDE", 2, 22, null, (0, Txt("A", "GridID")), (3, Dbl(0, "Coordinate")), (11, Int(2)), (12, Int(8421504, "Color")), (15, Byte(1)), (16, Int(1)), (19, Byte(0))))),
                (6, List("YGrids")), (7, List("ZGrids")),
                (8, Dbl(0, "X")), (9, Dbl(0, "Y")), (10, Dbl(0, "Z")), (11, Dbl(0, "AboutX")), (12, Dbl(0, "AboutY")), (13, Dbl(30, "AboutZ")), (14, Dbl(3.25, "BubbleSize")), (34, Byte(0)))),
            List("Materials", Material("S50", 1, 0, 255, Steel()), Material("Glass", 99, 0, 255)),
            List("FrameSections", Section("COL", 1, 8, 0.5, 0.4), Section("BEAM", 1, 8, 0.6, 0.3)),
            List("RebarSizes", Rec("REBARARRAY", 1, 4, null, (0, Txt("#4", "Name")), (2, Dbl(1.29e-4, "Area")), (3, Dbl(0.0127, "Diameter")))),
            List("ShellSections", Rec("SHELLSECTIONARRAY", 1, 33, null, (0, Txt("SLAB", "Name")), (2, Txt("", "Notes")), (3, Int(1, "Material")), (4, Dbl(0, "MatAngle")),
                (6, Int(4, "Type")), (7, Dbl(0.2, "Thickness")), (8, Dbl(0.2, "BendThick")), (11, Int(65535, "Color")),
                (12, Dbl(0)), (15, List("Modifiers", Enumerable.Range(0, 10).Select(_ => Dbl(1)).ToArray())),
                (20, Raw(new byte[5])), (21, Int(0, "NumLayers")), (22, List("Layers")), (23, Byte(1, "RebarOpt")), (24, Raw(new byte[3])), (25, Dbl(0.04, "CoverTop1")), (26, Dbl(0.05, "CoverTop2")), (27, Dbl(0, "CoverBot1")), (28, Dbl(0, "CoverBot2")), (29, Int(1, "RebarMaterial")), (30, Int(1, "DrillDOF")),
                (32, Rec("S_SectTimeDependentParam", 1, 4, "TimeDependent", (0, Int(1, "TypeSize")), (1, Dbl(0)), (2, Dbl(1)), (3, Dbl(0.15)))))),
            List("Points", Point("1", 1, 0, 0, 0), Point("7", 2, 0, 0, 3), Point("9", 3, 4, 0, 3)),
            List("Frames", Frame("C1", 1, 2, 1, false), Frame("B1", 2, 3, 2, true, material: 1, noDesign: true)),
            List("Areas", Rec("S_AREAOBJECTS", 5, 30, null, (0, Txt("F1", "Name")), (1, Raw(Enumerable.Range(0, 120).Select(k => (byte)(k == 11 ? 11 : 0)).ToArray())),
                (2, Txt("g-F1", "Guid")), (5, List("Joints", Int(1), Int(2), Int(3))), (7, Int(1, "Section")), (8, Int(1)))),
            List("Restraints", Rec("TYRestraint", 1, 4, null, (1, Int(1, "Point")), (2, List("Restrained", Int(1), Int(1), Int(1), Int(0), Int(0), Int(0))))),
            List("LoadPatterns", Rec("LOADPATTERNARRAY", 3, 20, null, (0, Txt("DEAD", "Name")), (1, Txt("g-DEAD", "Guid")), (2, Txt("", "Notes")), (3, Int(1, "DesignType")), (12, Dbl(1, "SelfWeightMultiplier")))),
            List("LoadCases",
                Rec("ANALYSISCASEARRAY", 9, 25, null, (0, Txt("DEAD", "Name")), (1, Txt("g-case", "Guid")), (2, Txt("", "Notes")), (4, Int(1, "Type")), (6, Raw(new byte[13])),
                    (21, new Value { Kind = Kind.Record, Name = "HystereticDamping", Class = "HYSTERETICDAMPINGARRAY", Format = 1, Items = [Raw(Hysteretic(design: 3, user: true, action: 2, run: false))] }),
                    (10, List("Loads", Rec("LAARRAY", 2, 9, null, (1, Int(1, "LoadType")), (2, Int(1, "LoadPattern")), (7, Dbl(1, "ScaleFactor")))))),
                Rec("ANALYSISCASEARRAY", 9, 25, null, (0, Txt("MODAL", "Name")), (1, Txt("g-modal", "Guid")), (2, Txt("", "Notes")), (4, Int(3, "Type")), (10, List("Loads")),
                    (6, Raw([1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0])),
                    (14, new Value { Kind = Kind.Record, Name = "SolutionControl", Class = "SOLUTIONCONTROLARRAY", Format = 5, Items = [Raw(modal)] }))),
            List("Combinations", Rec("COMBOARRAY", 3, 29, null, (0, Txt("1.4D", "Name")), (1, Txt("g-combo", "Guid")), (2, Txt("", "Notes")), (3, Int(0, "Type")),
                (9, Int(2)), (10, Int(-1)), (11, Int(1)), (26, Int(257)),
                (6, List("Cases", Rec("CLARRAY", 1, 6, null, (1, Int(1, "Case")), (5, Dbl(1.4, "ScaleFactor"))))))),
            List("MassSources", Rec("S_MassSource", 1, 9, null, (0, Txt("MSSSRC1", "Name")), (2, Byte(1, "Elements")), (3, Byte(1, "Masses")), (4, Byte(0, "Loads")),
                    (6, List("LoadPatterns")), (7, List("ScaleFactors")), (8, Byte(0, "IsDefault"))),
                Rec("S_MassSource", 1, 9, null, (0, Txt("MSSRC1", "Name")), (2, Byte(0, "Elements")), (3, Byte(0, "Masses")), (4, Byte(1, "Loads")),
                    (6, List("LoadPatterns", Int(1), Int(1))), (7, List("ScaleFactors", Dbl(1), Dbl(0.25))), (8, Byte(1, "IsDefault")))),
            List("FrameDistributedLoads", Rec("TYFDLoad", 1, 17, null, (1, Int(1)), (5, Int(1)), (2, Int(2, "Frame")), (3, Int(1, "LoadPattern")), (6, Int(10, "Direction")), (7, Dbl(0, "RelDistA")), (8, Dbl(1, "RelDistB")),
                (9, Dbl(2.5, "ValueA")), (10, Dbl(2.5, "ValueB")), (16, Txt("g-load", "Guid")))),
            List("AreaUniformLoads", Rec("TYShULoad", 1, 8, null, (1, Int(-1)), (2, Int(1, "Area")), (3, Int(1, "LoadPattern")), (5, Int(10, "Direction")), (6, Dbl(0.5, "Value")))),
            List("Functions", Rec("FUNCSHUNARRAY", 7, 17, null, (0, Txt("RS1", "Name")), (2, Int(1, "Type")), (5, Dbl(0.05, "DampingRatio")))),
            List("TimeVaryings", Rec("TVARRAY", 1, 3, null, (0, Int(1, "Function")), (1, Dbl(0, "X")), (2, Dbl(1, "Value"))), Rec("TVARRAY", 1, 3, null, (0, Int(1, "Function")), (1, Dbl(2, "X")), (2, Dbl(0.4, "Value")))),
            List("Groups", Group("ALL", List(null), List(null)), Group("Frames", List(null, Int(3)), List(null, Int(2)))),
            new Value { Kind = Kind.Record, Name = "Dimensions", Class = "S_Dimensions", Format = 1, Items = [Raw(dimensions)] },
        };
        return new Value { Kind = Kind.Group, Name = "Section 1", Items = items };
    }

    static Dictionary<string, string>? Row(Dictionary<string, List<Dictionary<string, string>>> t, string table, Func<Dictionary<string, string>, bool> which) =>
        t.GetValueOrDefault(table)?.FirstOrDefault(which);

    static bool Has(Dictionary<string, List<Dictionary<string, string>>> t, string table, params (string Key, string Value)[] pairs) =>
        t.GetValueOrDefault(table)?.Any(r => pairs.All(p => r.TryGetValue(p.Key, out var v) && v == p.Value)) == true;

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("an .sdb's records give SAP2000's own tables: joints, frames and areas named by their place, sections, loads, cases", () =>
        {
            var result = SdbModel.S2k(Model(), "SAP2000", "24.2.0");
            var t = CsiTableText.Parse(result.Text);
            Check(Has(t, "PROGRAM CONTROL", ("ProgramName", "SAP2000"), ("CurrUnits", "Tonf, m, C")), "units Tonf m C");
            Check(Has(t, "ACTIVE DEGREES OF FREEDOM", ("UX", "Yes"), ("RZ", "No")), "active degrees of freedom");
            Check(Has(t, "PROJECT INFORMATION", ("Item", "Company Name"), ("Data", "ACME")) && t["PROJECT INFORMATION"].Count == 13, "project information");
            Check(Has(t, "JOINT COORDINATES", ("Joint", "9"), ("XorR", "4"), ("Y", "0"), ("Z", "3"), ("GUID", "g-9")), "a joint");
            Check(Has(t, "JOINT RESTRAINT ASSIGNMENTS", ("Joint", "1"), ("U1", "Yes"), ("R1", "No")), "a support, its joint named by its place");
            Check(Has(t, "CONNECTIVITY - FRAME", ("Frame", "B1"), ("JointI", "7"), ("JointJ", "9")), "a frame's joints by their place in the list");
            Check(Has(t, "FRAME SECTION ASSIGNMENTS", ("Frame", "B1"), ("AnalSect", "BEAM")), "a frame's section");
            Check(Has(t, "FRAME OUTPUT STATION ASSIGNMENTS", ("Frame", "C1"), ("StationType", "MinNumSta"), ("MinNumSta", "9"))
                && Has(t, "FRAME OUTPUT STATION ASSIGNMENTS", ("Frame", "B1"), ("StationType", "MaxStaSpcg"), ("MaxStaSpcg", "0.5")), "output stations");
            Check(Has(t, "CONNECTIVITY - AREA", ("Area", "F1"), ("Joint1", "1"), ("Joint2", "7"), ("Joint3", "9")), "an area's corners");
            Check(Has(t, "AREA SECTION ASSIGNMENTS", ("Area", "F1"), ("Section", "SLAB")), "an area's section");
            Check(Has(t, "AREA SECTION PROPERTIES", ("Section", "SLAB"), ("Material", "S50"), ("Type", "Shell-Thin"), ("Thickness", "0.2"), ("Color", "Yellow"), ("WMod", "1")), "the shell section");
            Check(Has(t, "MATERIAL PROPERTIES 01 - GENERAL", ("Material", "S50"), ("Type", "Steel"), ("SymType", "Isotropic"), ("Color", "Red"), ("Notes", "Added by a test")), "the material");
            Check(Row(t, "MATERIAL PROPERTIES 01 - GENERAL", r => r["Material"] == "S50")?.ContainsKey("GUID") == false, "an empty GUID is not written");
            Check(Has(t, "MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES", ("Material", "S50"), ("E1", "20000000"), ("G12", "7692307.692307692"), ("U12", "0.3")), "its mechanical properties, G from E and U as the export shows it");
            Check(Has(t, "MATERIAL PROPERTIES 03A - STEEL DATA", ("Material", "S50"), ("Fy", "35153.5"), ("SSCurveOpt", "Simple"), ("SSHysType", "Kinematic"), ("SHard", "0.015")), "its steel data");
            Check(Has(t, "MATERIAL PROPERTIES 03J - COUPLED NONLINEAR VON MISES DATA", ("Material", "S50"), ("YieldStress", "38668.8")), "its von Mises yield stress");
            Check(Has(t, "MATERIAL PROPERTIES 09 - ACCEPTANCE CRITERIA", ("Material", "S50"), ("IOComp", "-0.005"))
                && !Row(t, "MATERIAL PROPERTIES 09 - ACCEPTANCE CRITERIA", r => r["Material"] == "S50")!.ContainsKey("IgnoreTens"), "acceptance; ignore tension is concrete's only");
            Check(Has(t, "FRAME SECTION PROPERTIES 01 - GENERAL", ("SectionName", "COL"), ("Material", "S50"), ("Shape", "Rectangular"), ("t3", "0.5"), ("t2", "0.4"), ("TorsConst", "0.01"), ("Color", "Blue"), ("FromFile", "No"))
                && !Row(t, "FRAME SECTION PROPERTIES 01 - GENERAL", r => r["SectionName"] == "COL")!.ContainsKey("tf"), "a rectangle gives its depth and width only");
            Check(Has(t, "REBAR SIZES", ("RebarID", "#4"), ("Diameter", "0.0127")), "rebar");
            Check(Has(t, "LOAD PATTERN DEFINITIONS", ("LoadPat", "DEAD"), ("DesignType", "Dead"), ("SelfWtMult", "1")), "the pattern");
            Check(Has(t, "LOAD CASE DEFINITIONS", ("Case", "DEAD"), ("Type", "LinStatic")) && Has(t, "CASE - STATIC 1 - LOAD ASSIGNMENTS", ("Case", "DEAD"), ("LoadType", "Load pattern"), ("LoadName", "DEAD"), ("LoadSF", "1")), "the static case");
            Check(Has(t, "CASE - MODAL 1 - GENERAL", ("Case", "MODAL"), ("MaxNumModes", "12"), ("EigenTol", "1E-09")), "the modal case's modes and tolerance");
            Check(Has(t, "COMBINATION DEFINITIONS", ("ComboName", "1.4D"), ("ComboType", "Linear Add"), ("CaseName", "DEAD"), ("ScaleFactor", "1.4")), "the combination");
            Check(Has(t, "FRAME LOADS - DISTRIBUTED", ("Frame", "B1"), ("LoadPat", "DEAD"), ("Dir", "Gravity"), ("AbsDistB", "4"), ("FOverLA", "2.5")), "a frame load, its distances from the frame's length");
            Check(Has(t, "AREA LOADS - UNIFORM", ("Area", "F1"), ("Dir", "Gravity"), ("UnifLoad", "0.5")), "an area load");
            Check(Has(t, "FUNCTION - RESPONSE SPECTRUM - USER", ("Name", "RS1"), ("Period", "0"), ("Accel", "1"), ("FuncDamp", "0.05"))
                && Has(t, "FUNCTION - RESPONSE SPECTRUM - USER", ("Name", "RS1"), ("Period", "2"), ("Accel", "0.4")), "the spectrum's points");
            Check(Has(t, "GROUPS 2 - ASSIGNMENTS", ("GroupName", "Frames"), ("ObjectType", "Joint"), ("ObjectLabel", "9"))
                && Has(t, "GROUPS 2 - ASSIGNMENTS", ("GroupName", "Frames"), ("ObjectType", "Frame"), ("ObjectLabel", "B1")), "a group's joints and frames");
            Check(Has(t, "PREFERENCES - DIMENSIONAL", ("MergeTol", "0.001"), ("FineGrid", "0.25"), ("Nudge", "0.5"), ("MinFont", "5"), ("TextFileLen", "240")), "the dimensions record by place");
            Check(Has(t, "GRID LINES", ("CoordSys", "GLOBAL"), ("AxisDir", "X"), ("GridID", "A"), ("LineColor", "Gray8Dark")), "a grid line");
            Check(Has(t, "MASS SOURCE", ("MassSource", "MSSSRC1"), ("Elements", "Yes"), ("Masses", "Yes"), ("Loads", "No"), ("IsDefault", "No"))
                && Row(t, "MASS SOURCE", r => r["MassSource"] == "MSSSRC1")?.ContainsKey("LoadPat") == false, "a mass source from elements and masses");
            Check(Has(t, "MASS SOURCE", ("MassSource", "MSSRC1"), ("Loads", "Yes"), ("IsDefault", "Yes"), ("LoadPat", "DEAD"), ("Multiplier", "1"))
                && t["MASS SOURCE"].Count(r => r["MassSource"] == "MSSRC1") == 2 && Has(t, "MASS SOURCE", ("MassSource", "MSSRC1"), ("Multiplier", "0.25")), "a mass source from loads, each pattern on its own row");
        });

        yield return ("an .sdb's settings sit where SAP2000 26.3's one-change saves showed them (sap-vars 2026-12-04)", () =>
        {
            var result = SdbModel.S2k(Model(), "SAP2000", "26.3.0");
            var t = CsiTableText.Parse(result.Text);
            Check(Has(t, "FRAME AUTO MESH ASSIGNMENTS", ("Frame", "C1"), ("AutoMesh", "Yes"), ("AtJoints", "No"), ("AtFrames", "Yes"), ("NumSegments", "4"), ("MaxLength", "1.25"), ("MaxDegrees", "17")), "a frame's auto mesh");
            Check(Has(t, "FRAME DESIGN PROCEDURES", ("Frame", "C1"), ("DesignProc", "From Material")) && Has(t, "FRAME DESIGN PROCEDURES", ("Frame", "B1"), ("DesignProc", "No Design")), "design procedures");
            Check(Has(t, "FRAME LOAD TRANSFER OPTIONS", ("Frame", "C1"), ("Transfer", "No")), "load transfer, 0 = Yes");
            Check(Has(t, "FRAME OUTPUT STATION ASSIGNMENTS", ("Frame", "C1"), ("AddAtElmInt", "Yes"), ("AddAtPtLoad", "No")), "output station flags, 0 = Yes");
            Check(Has(t, "CONNECTIVITY - FRAME", ("Frame", "C1"), ("IsCurved", "No")), "a straight frame");
            Check(Has(t, "FRAME SECTION ASSIGNMENTS", ("Frame", "B1"), ("MatProp", "S50")) && Has(t, "FRAME SECTION ASSIGNMENTS", ("Frame", "C1"), ("MatProp", "Default")), "material overwrites");
            Check(Has(t, "AREA SECTION ASSIGNMENTS", ("Area", "F1"), ("MatProp", "S50")) && Has(t, "AREA DESIGN PROCEDURES", ("Area", "F1"), ("DesignProc", "Concrete Shell Design")), "an area's overwrite and design");
            Check(Has(t, "AREA SECTION PROPERTIES", ("Section", "SLAB"), ("AreaType", "Shell"), ("DrillDOF", "Yes")), "a shell section's kind and drilling");
            Check(Has(t, "AREA SECTION PROPERTY DESIGN PARAMETERS", ("Section", "SLAB"), ("RebarMat", "S50"), ("RebarOpt", "One Layer"), ("CoverTop1", "0.04"), ("CoverTop2", "0.05")), "a shell's design parameters");
            Check(Has(t, "AREA SECTION PROPERTY - TIME DEPENDENT", ("Section", "SLAB"), ("TypeSize", "User"), ("AutoSFSize", "1"), ("UserValSize", "0.15")), "a user time-dependent size");
            Check(Has(t, "JOINT COORDINATES", ("Joint", "1"), ("CoordSys", "GLOBAL"), ("CoordType", "Cartesian"), ("SpecialJt", "No")), "a joint's system and special flag");
            Check(Has(t, "LOAD CASE DEFINITIONS", ("Case", "DEAD"), ("InitialCond", "Zero"), ("DesTypeOpt", "User"), ("DesignType", "Live"), ("DesActOpt", "User"), ("DesignAct", "Short-Term Composite"), ("RunCase", "No")), "a case's design type, action and run flag");
            Check(Has(t, "LOAD CASE DEFINITIONS", ("Case", "MODAL"), ("InitialCond", "DEAD")), "a case started from another");
            Check(Has(t, "CASE - MODAL 1 - GENERAL", ("Case", "MODAL"), ("ModeType", "Eigen"), ("MinNumModes", "2"), ("EigenShift", "0.3"), ("EigenCutoff", "0.4"), ("AutoShift", "Yes")), "modal settings");
            Check(Has(t, "COMBINATION DEFINITIONS", ("ComboName", "1.4D"), ("AutoDesign", "Yes"), ("SteelDesign", "Deflection"), ("ConcDesign", "Strength"), ("AlumDesign", "None")), "a combination's design use");
            Check(Has(t, "GROUPS 1 - DEFINITIONS", ("GroupName", "ALL"), ("Selection", "Yes"), ("SectionCut", "No"), ("AutoSeismic", "Yes"), ("SelDesSteel", "No"), ("SelDesAlum", "Yes"), ("MassWeight", "Yes")), "a group's uses");
            Check(Has(t, "MATERIAL PROPERTIES 03A - STEEL DATA", ("Material", "S50"), ("CoupModType", "Von Mises")), "a steel's coupled model");
            Check(Has(t, "MATERIAL PROPERTIES 03J - COUPLED NONLINEAR VON MISES DATA", ("Material", "S50"), ("LinIsoHard", "Yes"), ("IsoHardMod", "5000000"), ("LinKinHard", "No")), "hardening, its modulus only when on");
            Check(Has(t, "COORDINATE SYSTEMS", ("Name", "GLOBAL"), ("Type", "Cartesian"), ("AboutZ", "30"), ("AboutX", "0")), "a system's rotation about Z is the third of the three");
            Check(Has(t, "GRID LINES", ("GridID", "A"), ("LineType", "Secondary"), ("Visible", "No"), ("BubbleLoc", "Start"), ("AllVisible", "No"), ("BubbleSize", "3.25")), "a grid line's type, visibility and bubble");
            Check(Has(t, "FRAME LOADS - DISTRIBUTED", ("Frame", "B1"), ("CoordSys", "GLOBAL"), ("Type", "Force"), ("DistType", "RelDist")), "a frame load's system and type");
            Check(Has(t, "AREA LOADS - UNIFORM", ("Area", "F1"), ("CoordSys", "Local")), "an area load in the area's own axes");
            Check(t.ContainsKey("DATABASE DOCUMENTATION") && Has(t, "DATABASE FORMAT TYPES", ("UnitsCurr", "Yes"), ("OverrideE", "No")), "the database tables");
        });

        yield return ("an .sdb's auto select lists, concrete overwrites and plot functions are read where sap-vars w006 to w014 showed them", () =>
        {
            var model = Model();
            // Frame C1 uses an auto select list, the second section (only the place is checked here), which lists the first.
            model.Field("Frames")!.Items![0].Items![9] = new Value { Kind = Kind.Double, Bytes = BitConverter.GetBytes(2L) };
            model.Items!.Add(List("AutoSelectLists", Rec("AUTOARRAY", 1, 2, null, (0, Int(2, "AutoSection")), (1, Int(1, "Section")))));
            // A concrete overwrite on frame B1: design section COL, Sway Special, RLLF 0.6 set, the rest the program's.
            var o = new byte[830];
            BitConverter.GetBytes(2).CopyTo(o, 0);
            BitConverter.GetBytes(-1).CopyTo(o, 4);
            BitConverter.GetBytes(-1).CopyTo(o, 8);
            BitConverter.GetBytes(-0.6).CopyTo(o, 24);
            for (var k = 1; k < 11; k++) BitConverter.GetBytes(1.0).CopyTo(o, 24 + 8 * k);
            model.Items.Add(new Value { Kind = Kind.Record, Name = "ConcretePreferences", Class = "S_ConcretePreferences", Format = 17, Items = [Txt("ACI 318-19", "Code"), Raw(new byte[1093])] });
            model.Items.Add(new Value { Kind = Kind.Group, Items = [new Value { Kind = Kind.Present, Items = [List("ConcreteOverwrites", Rec("S_ConcreteData", 12, 1, null, (0, Raw(o))))] }] });
            var plot = new byte[107];
            BitConverter.GetBytes(1).CopyTo(plot, 8);
            BitConverter.GetBytes(2).CopyTo(plot, 20);
            // An older file's has another tail, and one of a joint (type 3) is no energy though its component is 1 (2027-01-02).
            var joint = plot[..56];
            BitConverter.GetBytes(3).CopyTo(joint, 8);
            BitConverter.GetBytes(1).CopyTo(joint, 12);
            BitConverter.GetBytes(1).CopyTo(joint, 20);
            BitConverter.GetBytes(1).CopyTo(joint, 24);
            model.Items.Add(List("TimeFunctions", Rec("TIMEFUNCTIONARRAY", 3, 2, null, (0, Txt("PF2", "Name")), (1, Raw(plot))),
                Rec("TIMEFUNCTIONARRAY", 2, 4, null, (0, Txt("OLD", "Name")), (1, Raw(plot[..56])), (3, Raw(new byte[10]))), Rec("TIMEFUNCTIONARRAY", 2, 4, null, (0, Txt("Joint7", "Name")), (1, Raw(joint)), (3, Raw(new byte[10])))));
            var result = SdbModel.S2k(model, "SAP2000", "26.3.0");
            var t = CsiTableText.Parse(result.Text);
            Check(Has(t, "FRAME SECTION ASSIGNMENTS", ("Frame", "C1"), ("AutoSelect", "BEAM")) && Has(t, "FRAME SECTION ASSIGNMENTS", ("Frame", "B1"), ("AutoSelect", "N.A.")), "a frame's auto select list, N.A. for none");
            Check(Has(t, "FRAME SECTION PROPERTIES 04 - AUTO SELECT", ("ListName", "BEAM"), ("SectionName", "COL")), "the list's sections");
            Check(Has(t, "OVERWRITES - CONCRETE DESIGN - ACI 318-19", ("Frame", "B1"), ("DesignSect", "COL"), ("FrameType", "Sway Special"), ("RLLF", "0.6"), ("XLMajor", "0"), ("DsMinor", "0")), "an overwrite: set values are kept as minus themselves");
            Check(Has(t, "FUNCTION - PLOT FUNCTIONS", ("PlotFunc", "PF2"), ("Component", "Kinetic")), "a plot function's component");
            Check(Has(t, "FUNCTION - PLOT FUNCTIONS", ("PlotFunc", "OLD"), ("Type", "Energy"), ("Component", "Kinetic")), "an older file's plot function");
            Check(t["FUNCTION - PLOT FUNCTIONS"].Count == 3 && Has(t, "FUNCTION - PLOT FUNCTIONS", ("PlotFunc", "Joint7"), ("Type", "Joint"), ("Component", "RelDispU1"), ("Mode", "All")), "a joint's plot function");

            // A General section with I23, centre of gravity offsets and eccentricities, and a wind pattern (sap-vars x001, x008).
            model = Model();
            var general = Section("GEN1", 1, 10, 0.5, 0.3);
            foreach (var (at, v) in new[] { (22, 0.01), (23, 0.02), (24, 0.03), (25, 0.04), (47, 0.001) }) general.Items![at] = Dbl(v);
            model.Field("FrameSections")!.Items!.Add(general);
            model.Field("LoadPatterns")!.Items!.Add(Rec("LOADPATTERNARRAY", 3, 20, null, (0, Txt("WIND1", "Name")), (1, Txt("g-WIND1", "Guid")), (2, Txt("", "Notes")), (3, Int(6, "DesignType")), (12, Dbl(0, "SelfWeightMultiplier"))));
            t = CsiTableText.Parse(SdbModel.S2k(model, "SAP2000", "26.3.0").Text);
            Check(Has(t, "FRAME SECTION PROPERTIES 01 - GENERAL", ("SectionName", "GEN1"), ("Shape", "General"), ("I23", "0.001"), ("CGOffset3", "0.01"), ("CGOffset2", "0.02"), ("EccV2", "0.03"), ("EccV3", "0.04")), "a General section's I23, offsets and eccentricities");
            Check(Has(t, "FRAME SECTION PROPERTIES 13 - TIME DEPENDENT", ("SectionName", "GEN1"), ("TypeSize", "None")), "a General section has no notional size");
            Check(Has(t, "LOAD PATTERN DEFINITIONS", ("LoadPat", "WIND1"), ("DesignType", "Wind")), "a wind pattern");
        });

        yield return ("an .sdb's automatic design combinations, wave settings and plot function type are read where sap-vars y002 and y005 showed them", () =>
        {
            var model = Model();
            // Concrete, automatic, one limit state (Strength) using DEAD (2) and not MODAL (0): Design > Concrete Frame
            // Design > Select Design Combos (sap-vars y002b); a case moved out is 1 (y002).
            var strength = Rec("S_LimitStates", 1, 4, null, (0, Int(1)), (1, Byte(1)), (2, Int(2)),
                (3, List("CaseSelection", Rec("S_ComboLoadCaseSelectionState", 1, 2, null, (1, Int(2))), Rec("S_ComboLoadCaseSelectionState", 1, 2, null, (1, Int(0))))));
            var deflection = Rec("S_LimitStates", 1, 4, null, (0, Int(2)), (1, Byte(1)), (2, Int(2)),
                (3, List("CaseSelection", Rec("S_ComboLoadCaseSelectionState", 1, 2, null, (1, Int(1))), Rec("S_ComboLoadCaseSelectionState", 1, 2, null, (1, Int(0))))));
            model.Items!.Add(List("ComboOptions", Rec("S_ComboOptions", 2, 10, null, (0, Int(2)), (1, Byte(1)), (2, Int(2)), (3, List("LimitStates", strength, deflection)))));
            // The default wave, kinematics 0.9, Stokes of order 5 (sap-vars y005, the wave form).
            model.Items.Add(List("WaveCharacteristics", Rec("S_WaveCharacteristics", 1, 15, null, (0, Byte(1)), (1, Txt("Default", "Name")), (2, Dbl(0.9)), (3, Int(1)),
                (4, Dbl(18, "WaveHeight")), (5, Dbl(45, "WaterDepth")), (6, Dbl(12, "WavePeriod")), (7, Int(2)), (8, Int(1)), (9, Int(5)))));
            var plot = new byte[107];
            BitConverter.GetBytes(1).CopyTo(plot, 8);
            BitConverter.GetBytes(1).CopyTo(plot, 20);
            model.Items.Add(List("TimeFunctions", Rec("TIMEFUNCTIONARRAY", 3, 2, null, (0, Txt("Input Energy", "Name")), (1, Raw(plot)))));
            var t = CsiTableText.Parse(SdbModel.S2k(model, "SAP2000", "26.3.0").Text);
            Check(Has(t, "AUTO COMBINATION OPTION DATA 01 - GENERAL", ("DesignType", "Concrete"), ("AutoGen", "Yes")), "the design and its automatic flag");
            Check(Has(t, "AUTO COMBINATION OPTION DATA 02 - USER DATA", ("DesignType", "Concrete"), ("LSType", "Strength"), ("LCName", "DEAD")), "a case used for a limit state");
            Check(t["AUTO COMBINATION OPTION DATA 02 - USER DATA"].Count == 1, "only cases marked 2 are used: one moved out (1) and one not offered (0) are not");
            Check(Has(t, "AUTO WAVE 3 - WAVE CHARACTERISTICS - GENERAL", ("WaveChar", "Default"), ("WaveType", "From Theory"), ("KinFactor", "0.9"), ("WaveTheory", "Stokes"), ("TheoryOrd", "5")), "a wave's type, factor, theory and order");
            Check(Has(t, "FUNCTION - PLOT FUNCTIONS", ("PlotFunc", "Input Energy"), ("Type", "Energy"), ("Component", "Input"), ("Mode", "All")), "an energy plot function's type and mode");
            Check(!SdbModel.LeftOut.ContainsKey("FUNCTION - PLOT FUNCTIONS") && SdbModel.TablesNotWritten.Count == 0, "no table is left unwritten");
        });

        yield return ("an .sdb's tendons, combinations of combinations and areas of five joints are written as Ahmed's model Model-B showed them", () =>
        {
            var model = Model();
            // A tendon: a frame whose tendon data has segments, its section the tendon section's place (big test Model-B).
            var tendon = Frame("T1", 1, 3, 1, false);
            tendon.Items![47] = Rec("S_PTTendonData", 1, 7, "PTTendon", (1, List("Segments",
                    Rec("S_TendonSegmentData", 2, 5, null, (0, Int(1, "Type")), (1, Dbl(10.8, "X")), (2, Dbl(0, "Y")), (3, Dbl(18, "Z"))),
                    Rec("S_TendonSegmentData", 2, 5, null, (0, Int(6, "Type")), (1, Dbl(10.8, "X")), (2, Dbl(5, "Y")), (3, Dbl(17, "Z"))))),
                (2, Dbl(1.524, "MaxDiscLength")));
            model.Field("Frames")!.Items!.Add(tendon);
            model.Field("Frames")!.Items![0].Items![47] = Rec("S_PTTendonData", 1, 7, "PTTendon", (1, List("Segments")), (2, Dbl(1.524, "MaxDiscLength")));
            model.Items!.Add(new Value { Kind = Kind.Group, Items = [new Value { Kind = Kind.Present, Items = [new Value { Kind = Kind.ListNoFlag, Name = "TendonSections", Items =
                [Rec("TENDONPROPERTYARRAY", 1, 15, null, (0, Txt("6T22", "Name")), (1, Txt("g-t", "Guid")), (2, Txt("~NothingString~", "Notes")), (3, Int(1, "Material")), (4, Dbl(0.0185, "Area")),
                    (8, List("Modifiers", Enumerable.Range(0, 8).Select(_ => Dbl(1)).ToArray())), (10, Int(65280, "Color")))] }] }] });
            // A combination holding another combination (item kind 1), and an area of five joints.
            var combos = model.Field("Combinations")!.Items!;
            combos.Add(Rec("COMBOARRAY", 3, 29, null, (0, Txt("ENV", "Name")), (1, Txt("g-env", "Guid")), (2, Txt("", "Notes")), (3, Int(1, "Type")),
                (6, List("Cases", Rec("CLARRAY", 1, 6, null, (0, Int(1)), (1, Int(1, "Case")), (5, Dbl(1, "ScaleFactor")))))));
            model.Field("Areas")!.Items![0].Items![5] = List("Joints", Int(1), Int(2), Int(3), Int(1), Int(3));
            var t = CsiTableText.Parse(SdbModel.S2k(model, "SAP2000", "26.3.0").Text);
            Check(Has(t, "CONNECTIVITY - TENDON", ("Tendon", "T1"), ("JointI", "1"), ("JointJ", "9")) && !Has(t, "CONNECTIVITY - FRAME", ("Frame", "T1")) && Has(t, "CONNECTIVITY - FRAME", ("Frame", "C1")), "a tendon is in the tendon tables, not the frames'");
            Check(Has(t, "TENDON SECTION ASSIGNMENTS", ("Tendon", "T1"), ("TendonSect", "6T22")) && Has(t, "TENDON LAYOUT DATA 01 - GENERAL", ("Tendon", "T1"), ("MaxDiscLen", "1.524")), "a tendon's section and discretization");
            Check(Has(t, "TENDON LAYOUT DATA 02 - SEGMENTS", ("Tendon", "T1"), ("SegType", "Start of Tendon"), ("ZGlobal", "18")) && Has(t, "TENDON LAYOUT DATA 02 - SEGMENTS", ("SegType", "Parabola End Point"), ("YGlobal", "5")), "a tendon's segments");
            Check(Has(t, "TENDON SECTION DEFINITIONS", ("TendonSect", "6T22"), ("Material", "S50"), ("Area", "0.0185"), ("Color", "Green"), ("WMod", "1")) && !Has(t, "TENDON SECTION DEFINITIONS", ("Notes", "~NothingString~")), "a tendon section");
            Check(Has(t, "COMBINATION DEFINITIONS", ("ComboName", "ENV"), ("ComboType", "Envelope"), ("CaseName", "1.4D")), "a combination in a combination, and an envelope");
            Check(!t.ContainsKey("FRAME INSERTION POINT ASSIGNMENTS") && !t.ContainsKey("FRAME OFFSET ALONG LENGTH ASSIGNMENTS") && !t.ContainsKey("FRAME RELEASE ASSIGNMENTS 1 - GENERAL"), "no insertion, offset or release table when every frame has the default");
            // B1: top center, offsets of a quarter at I (of 4 m), turned 180 degrees, T, M2, M3 released at I and M3 at J.
            var b1 = model.Field("Frames")!.Items![1];
            b1.Items![40] = Int(8);
            var stations = (byte[])b1.Items[17].Bytes.Clone();
            BitConverter.GetBytes(0.25).CopyTo(stations, 3);
            b1.Items[17] = Raw(stations);
            var turned = new byte[9];
            BitConverter.GetBytes(180.0).CopyTo(turned, 0);
            b1.Items[34] = Raw(turned);
            b1.Items[29] = List("Releases", Int(0), Int(0), Int(0), Int(1), Int(1), Int(3));
            model.Items.Add(new Value { Kind = Kind.Group, Items = [List("JointForceLoads", Rec("TYJFLoad", 1, 9, null, (0, Byte(1)), (1, Int(2, "Point")), (2, Int(1, "Pattern")), (3, Int(0, "CoordSys")),
                (4, List("Values", Dbl(10), Dbl(0), Dbl(-20), Dbl(0), Dbl(0), Dbl(5))), (6, Int(1)), (8, Txt("g-jl", "Guid"))))] });
            t = CsiTableText.Parse(SdbModel.S2k(model, "SAP2000", "26.3.0").Text);
            Check(Has(t, "FRAME INSERTION POINT ASSIGNMENTS", ("Frame", "B1"), ("CardinalPt", "8 (top center)")) && Has(t, "FRAME INSERTION POINT ASSIGNMENTS", ("Frame", "C1"), ("CardinalPt", "10 (centroid)")), "insertion points, every frame once one differs");
            Check(Has(t, "FRAME OFFSET ALONG LENGTH ASSIGNMENTS", ("Frame", "B1"), ("LengthI", "1"), ("LengthJ", "0")) && Has(t, "FRAME OFFSET ALONG LENGTH ASSIGNMENTS", ("Frame", "C1"), ("LengthI", "0")), "end offsets as lengths");
            Check(Has(t, "FRAME LOCAL AXES ASSIGNMENTS 1 - TYPICAL", ("Frame", "B1"), ("Angle", "180")) && !Has(t, "FRAME LOCAL AXES ASSIGNMENTS 1 - TYPICAL", ("Frame", "C1")), "a turned frame's angle");
            Check(Has(t, "FRAME RELEASE ASSIGNMENTS 1 - GENERAL", ("Frame", "B1"), ("TI", "Yes"), ("M3I", "Yes"), ("M3J", "Yes"), ("M2J", "No"), ("PI", "No")) && !Has(t, "FRAME RELEASE ASSIGNMENTS 1 - GENERAL", ("Frame", "C1")), "releases: bit 0 end I, bit 1 end J");
            Check(Has(t, "JOINT LOADS - FORCE", ("Joint", "7"), ("LoadPat", "DEAD"), ("CoordSys", "GLOBAL"), ("F1", "10"), ("F3", "-20"), ("M3", "5")), "a joint force");
            Check(t["CONNECTIVITY - AREA"].Count(r => r["Area"] == "F1") == 2 && Has(t, "CONNECTIVITY - AREA", ("Area", "F1"), ("Joint1", "9")) , "a fifth joint on a row of its own");
        });

        yield return ("an .sdb's preferences, analysis options and colours are read by byte, only on the format they were learnt on", () =>
        {
            var steel = new byte[1206];
            BitConverter.GetBytes(2).CopyTo(steel, 0);      // Step-by-Step
            BitConverter.GetBytes(2).CopyTo(steel, 202);    // ASD
            BitConverter.GetBytes(2.0).CopyTo(steel, 306);  // OmegaTF
            BitConverter.GetBytes(0.91).CopyTo(steel, 1022);
            var run = new byte[63];
            run[3] = 2; run[25] = 1;
            BitConverter.GetBytes(77).CopyTo(run, 42);
            var colors = new byte[188];
            BitConverter.GetBytes(10504778).CopyTo(colors, 34 * 4);
            BitConverter.GetBytes(255).CopyTo(colors, 4 * 4);
            BitConverter.GetBytes(4711).CopyTo(colors, 6 * 4);
            BitConverter.GetBytes(0.37).CopyTo(colors, 144);
            var model = Model();
            model.Items!.Add(new Value { Kind = Kind.Record, Name = "SteelPreferences", Class = "S_SteelPreferences", Format = 10, Items = [Txt("AISC 360-16", "Code"), Raw(steel)] });
            model.Items.Add(new Value { Kind = Kind.Record, Name = "ConcretePreferences", Class = "S_ConcretePreferences", Format = 15, Items = [Txt("ACI 318-19", "Code"), Raw(new byte[1062])] });
            var aluminum = new byte[461];
            BitConverter.GetBytes(1).CopyTo(aluminum, 0);
            BitConverter.GetBytes(1).CopyTo(aluminum, 56);
            BitConverter.GetBytes(2).CopyTo(aluminum, 448); // Effective Length (sap-vars w010)
            BitConverter.GetBytes(1).CopyTo(aluminum, 452);
            BitConverter.GetBytes(3).CopyTo(aluminum, 456); // No Modification (w012)
            BitConverter.GetBytes(1).CopyTo(aluminum, 28);
            model.Items.Add(new Value { Kind = Kind.Record, Name = "AluminumPreferences", Class = "S_AluminumPreferences", Format = 5, Items = [Txt("AA 2015", "Code"), Raw(aluminum)] });
            model.Items.Add(new Value { Kind = Kind.Record, Name = "Colors", Class = "S_Colors", Format = 3, Items = [Raw(colors)] });
            var runOptions = model.Items.First(v => v.Name == "RunOptions");
            runOptions.Items![8] = Raw(run);
            runOptions.Items[2] = Int(1 << 16);
            var result = SdbModel.S2k(model, "SAP2000", "26.3.0");
            var t = CsiTableText.Parse(result.Text);
            Check(Has(t, "PREFERENCES - STEEL DESIGN - AISC 360-16", ("THDesign", "Step-by-Step"), ("Provision", "ASD"), ("OmegaTF", "2"), ("SRatioLimit", "0.91")), "steel preferences, safety factors under ASD");
            Check(!Row(t, "PREFERENCES - STEEL DESIGN - AISC 360-16", _ => true)!.ContainsKey("PhiB"), "no resistance factors under ASD");
            Check(result.Sources.Any(s => s.Field == "THDesign" && s.From == "SteelPreferences.1 bytes 0-3" && s.Words is { } w && w.Contains((2, "Step-by-Step"))), "a preference names its record's field, with its words");
            Check(!t.ContainsKey("PREFERENCES - CONCRETE DESIGN - ACI 318-19") && result.Notes.Any(n => n.Contains("ConcretePreferences format 15", StringComparison.Ordinal)), "a format not learnt is left out with a note");
            Check(Has(t, "PREFERENCES - ALUMINUM DESIGN - AA 2015", ("AMethod", "Effective Length"), ("SOMethod", "General 2nd Order"), ("SRMethod", "No Modification")), "aluminum methods (set by the API, sap-vars w010 to w012)");
            Check(Has(t, "ANALYSIS OPTIONS", ("Solver", "Multithreaded"), ("HingeOpt", "As Links"), ("MaxFileSize", "77"), ("StiffCase", "DEAD")), "analysis options");
            Check(Has(t, "OPTIONS - COLORS - DISPLAY", ("DeviceType", "Screen"), ("Points", "Red"), ("Selection", "10504778"), ("Darkness", "0.37")), "screen colours, a mixed colour as its number");
            Check(!Has(t, "OPTIONS - COLORS - DISPLAY", ("FrameEdges", "4711")) && SdbModel.ColoursOf(model, "SAP2000", "26.3.0").Devices[0] is var screen && screen["DeviceType"] == "Screen" && screen["FrameEdges"] == "4711", "Frame Edges, which SAP2000's table has no column for, is read for the view alone (2027-01-02)");
        });

                yield return ("an .sdb code no export has shown is left out with a note, never guessed", () =>
        {
            var result = SdbModel.S2k(Model(), "SAP2000", "24.2.0");
            var t = CsiTableText.Parse(result.Text);
            var glass = Row(t, "MATERIAL PROPERTIES 01 - GENERAL", r => r["Material"] == "Glass")!;
            Check(!glass.ContainsKey("Type"), "a material type no export has shown (99) is not written");
            Check(result.Notes.Any(n => n.Contains("Material Glass type code 99", StringComparison.Ordinal)), "and named in the notes");
            foreach (var (table, fields) in SdbModel.LeftOut)
                foreach (var f in fields.Where(f => !f.Contains(' ')))
                    Check(t.GetValueOrDefault(table)?.All(r => !r.ContainsKey(f)) ?? true, $"{table} {f} is listed as left out, so it is never written");
        });

        yield return ("an .sdb's tables keep where each value came from, for a writer to put it back", () =>
        {
            var result = SdbModel.S2k(Model(), "SAP2000", "24.2.0");
            Check(result.Sources.Any(s => s.Table == "CONNECTIVITY - FRAME" && s.Row == 1 && s.Field == "JointI" && s.From == "Frames[1].JointI -> Points"), "a reference");
            Check(result.Sources.Any(s => s.Table == "JOINT COORDINATES" && s.Field == "XorR" && s.From == "Points[2].X"), "a coordinate");
            Check(result.Sources.Any(s => s.Table == "CASE - MODAL 1 - GENERAL" && s.Field == "MaxNumModes" && s.From.Contains("SolutionControl", StringComparison.Ordinal)), "bytes inside a raw block");
            // One place for each value, and the word list for a code, so the writer can put a word back as its code
            // (asked by the SAP2000 writer thread, 2026-12-04).
            Check(result.Sources.Where(s => !s.From.StartsWith("fixed", StringComparison.Ordinal)).All(s => !s.From.Contains(" block ", StringComparison.Ordinal) && !System.Text.RegularExpressions.Regex.IsMatch(s.From, @"\.\d+-\d+ ")), "no source spans fields or names a block");
            Check(result.Sources.Any(s => s.Field == "RebarOpt" && s.From.EndsWith(".RebarOpt", StringComparison.Ordinal) && s.Words is { } w && w.Contains((1, "One Layer"))), "a code keeps its word list");
            Check(result.Sources.Any(s => s.Field == "RebarMat" && s.From.EndsWith(".RebarMaterial -> Materials", StringComparison.Ordinal)), "the rebar material is a field of its own");
            Check(result.Sources.Where(s => s.Field is "XorR" or "GroupName").All(s => s.Words is null), "a number or a name has no word list");
            var t = CsiTableText.Parse(result.Text);
            var cells = t.Values.Sum(rows => rows.Sum(r => r.Count));
            Check(cells == result.Sources.Count, $"every value has its source ({cells} values, {result.Sources.Count} sources)");
        });

        yield return ("an .sdb's tables are read by the SAP2000 text reader into the Engine's model", () =>
        {
            var model = S2kReader.Read(SdbModel.S2k(Model(), "SAP2000", "24.2.0").Text, "Test").Model;
            Check(model.Units.Force == "TONF" && model.Units.Length == "M", "units");
            Check(model.LineAssigns.Count == 2 && model.AreaAssigns.Count == 1, $"two frames and an area ({model.LineAssigns.Count}, {model.AreaAssigns.Count})");
            Check(model.LineAssigns.Any(a => a.Section == "BEAM"), "with their sections");
        });

        yield return ("an .sdb from another program, or one with a section table, is refused, not read in part", () =>
        {
            var threw = false;
            try { SdbModel.S2k(new ProgramFile { Program = "SAFE", Version = "20.0.0", Version2 = "20.00", Data = new byte[60] }); }
            catch (InvalidDataException) { threw = true; }
            Check(threw, "a SAFE file");
            threw = false;
            try { SdbModel.S2k(new ProgramFile { Program = "SAP2000", Version = "26.3.0", Version2 = "26.03", Sections = [0, 10], Data = new byte[60] }); }
            catch (InvalidDataException ex) { threw = ex.Message.Contains("section table", StringComparison.Ordinal); }
            Check(threw, "a SAP2000 file with a section table");
        });

        yield return ("table text compared table by table: order and number spelling do not matter, a changed value does", () =>
        {
            var export = "TABLE:  \"JOINT COORDINATES\"\r\n   Joint=1   XorR=0   Y=0   Z=3   SpecialJt=No\r\n   Joint=2   XorR=1.5   Y=0   Z=3   SpecialJt=No\r\n\r\nEND TABLE DATA\r\n";
            var read = "TABLE:  \"JOINT COORDINATES\"\r\n   Joint=2   XorR=1.50   Y=0   Z=3\r\n   Joint=1   XorR=0   Y=0   Z=3.0\r\n\r\nEND TABLE DATA\r\n";
            var r = S2kTableDiff.Compare(export, read).Single();
            Check(r.SameOnRead && !r.Same && r.NotRead.SequenceEqual(["SpecialJt"]) && r.Matched == 2, "the same on the fields read, SpecialJt not read");
            var changed = S2kTableDiff.Compare(export, read.Replace("Z=3.0", "Z=3.5", StringComparison.Ordinal)).Single();
            Check(changed.Missing.Count == 1 && changed.Extra.Count == 1 && changed.Extra[0].Contains("Z=3.5", StringComparison.Ordinal), "a changed value is missing and extra");
        });

        yield return ("SAP2000 layouts: field names proven against the export sit where the export's values are", () =>
        {
            var layouts = RecordLayouts.Shipped("SAP2000");
            Check(layouts.Of("S_LINEOBJECTS", 4)![16].Name == "MinNumStations" && layouts.Of("S_LINEOBJECTS", 4)![13].Name is null, "a frame's minimum stations, at the place the .sdb writer uses");
            // The writer batch's records (sap-writer x033 to x062, 2026-12-04): each class has its layout, and the model's
            // lists that hold them are named, so a model with springs, masses, modifiers, loads or a section cut is read.
            foreach (var (cls, format) in new[] { ("TYFModifier", 1), ("TYShModifier", 1), ("TYFOffset", 1), ("TYMass", 1), ("TYSpring", 1), ("TYCJoint", 1), ("CONSTRAINTARRAY", 2), ("TYJFLoad", 1), ("TYFCLoad", 2), ("TYTLoad", 1), ("SECTIONCUTARRAY", 1), ("AUTOARRAY", 1), ("AutoWind", 14), ("AutoExposure", 1), ("S_WindBridgeAngles", 2), ("AutoSeismic", 8), ("UserSeismicLoads", 1), ("S_AutoWave", 1) })
                Check(layouts.Of(cls, format) is not null, $"{cls}@{format} has a layout");
            var section = layouts.OfSection(1, 2622)!;
            string Names(IReadOnlyList<RecordLayouts.Field> fields) => string.Join(" ", fields.SelectMany(f => new[] { f.Name ?? "", f.Items is { } inner ? Names(inner) : "" }));
            var names = Names(section);
            foreach (var list in new[] { "Constraints", "ConstraintJoints", "JointSprings", "JointMasses", "FrameModifiers", "FrameOffsets", "AreaModifiers", "JointForceLoads", "FramePointLoads", "FrameTemperatureLoads", "SectionCuts", "AutoSelectLists", "AutoSeismicLoads", "AutoWindLoads", "AutoWaveLoads", "TendonSections", "SteelOverwrites" })
                Check(names.Contains(list, StringComparison.Ordinal), $"the model's list {list}");
            // A frame point load's relative distance and value start 4 bytes after the last named int (sap-writer x057:
            // 0.5 and 20 read as 5.3E-315 before; the writer thread saw it, 2026-12-04).
            // A combination SAP2000 made from Add Default Design Combos keeps its name a second time after the notes
            // (sap-vars y001: UDCON1); an ordinary one has an empty text there, the byte read as a flag before.
            var combo = layouts.Of("COMBOARRAY", 4)!;
            Check(combo[3] is { Kind: RecordLayouts.Kind.Text, Name: null } && combo[4].Name == "Type" && combo[5].Name == "NumCases" && layouts.Of("COMBOARRAY", 3) is { } older && older.Count == combo.Count && older[^1].Kind == RecordLayouts.Kind.Absent && combo[^1].Kind == RecordLayouts.Kind.Raw, "a combination's second name");
            // Ahmed's real model Model-B (big test, 2026-12-05) has tendon sections, tendon objects and steel overwrites:
            // each list is a present byte and a count, with no flag of its own, and a bridge code name sits inside the
            // bridge design record ("None" there, "AASHTO LRFD" on the pile model).
            foreach (var (cls, format) in new[] { ("TENDONPROPERTYARRAY", 1), ("S_TendonSegmentData", 2), ("S_SteelData", 11) })
                Check(layouts.Of(cls, format) is not null, $"{cls}@{format} has a layout");
            Check(layouts.Of("S_PTTendonData", 1)![1] is { Kind: RecordLayouts.Kind.List, Name: "Segments" }, "a tendon's segments");
            Check(layouts.Of("S_SteelPreferences", 10)![1].Size == 1206, "the steel preferences end where the overwrites' present byte starts");
            Check(layouts.Of("S_BridgeDesignPreferences", 6)!.Count(f => f.Kind == RecordLayouts.Kind.Text) == 5, "the bridge record's name inside");
            var point = layouts.Of("TYFCLoad", 2)!;
            Check(point.Count == 14 && point[9].Name == "RelDist" && point[10].Name == "Value" && point[8].Name is null && point[1].Name == "CoordSystem" && point[4].Name == "LoadPattern" && point[6].Name == "Type", "a frame point load's fields, in a frame line load's order");
            Check(layouts.Of("S_Material", 2)![32].Name == "YieldStress" && layouts.Of("S_Material", 2)![31].Name is null, "the von Mises yield stress");
            Check(layouts.Of("TVARRAY", 1)!.Select(f => f.Name).SequenceEqual(["Function", "X", "Value"]), "a function's points");
        });
    }
}
