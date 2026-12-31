using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Sap2000;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using CsiProMax.S2k;
using Rows = System.Collections.Generic.List<System.Collections.Generic.Dictionary<string, string>>;

/// <summary>SAP2000 definitions the Engine did not have (Ahmed 2026-12-30): the Named Sets, soil materials, Eurocode 2-2023 and JTG D62 time dependence,
/// tendon relaxation, reference line curves, target joint positions, nonprismatic parameters, a vehicle's dynamic allowance and fireproofing.
/// Each is made by its command, goes into the .s2k and comes back; and on the real .SDB files of CPM_SAP_BUTTONS it is saved, opened again and is still there.</summary>
static class SapMoreDefinitionsTests
{
    static void Check(bool good, string what) { if (!good) throw new Exception(what); }
    static string At(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k) ?? "";
    static Dictionary<string, Rows> Of(string s2k) => CsiProMax.CsiTables.CsiTableText.Parse(s2k);

    static string Call(OfflineEtabs engine, string tool, object args)
    {
        var r = new CsiProMax.Tools.ModelTool(CsiProMax.Assistant.Tools.HandModel.Tools[tool]).Execute(new CsiProMax.ETABS.EtabsApp(engine),
            new CsiProMax.Tools.ToolArgs(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(args))!));
        Check(!r.IsError, $"{tool}: {r.Text[..Math.Min(400, r.Text.Length)]}");
        return r.Text;
    }

    static bool Refused(OfflineEtabs engine, string tool, object args) =>
        new CsiProMax.Tools.ModelTool(CsiProMax.Assistant.Tools.HandModel.Tools[tool]).Execute(new CsiProMax.ETABS.EtabsApp(engine),
            new CsiProMax.Tools.ToolArgs(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(args))!)).IsError;

    static string Frame(OfflineEtabs e) { var b = e.Model.LineAssigns.First(x => e.Model.Line(x.Label) is not null); return b.Label + "@" + b.Story; }
    static string Joint(OfflineEtabs e) { var a = e.Model.LineAssigns.First(x => e.Model.Line(x.Label) is not null); return e.Model.Line(a.Label)!.PointI + "@" + a.Story; }

    /// <summary>Displacements for every joint of the model, as a run gives them: a few millimetres, no two alike.</summary>
    static object[][] Bent(OfflineEtabs e) => SdbSave.Tables(e.Model)["JOINT COORDINATES"].Select((r, i) => new object[] { At(r, "Joint"), 0.001 * (i % 7), 0.0005 * (i % 5), -0.002 - 0.0003 * (i % 11) }).ToArray();

    static object Table(string table, string name, params object[] rows) => new { table, name, rows };

    /// <summary>One item: how it is made, and the rows (table, field=value ...) that must be in the .s2k afterwards.</summary>
    sealed record One(string Name, Action<OfflineEtabs> Make, (string Table, string Row)[] Rows, bool Kept = true, (string Table, string Row)[]? InFile = null)
    {
        /// <summary>The fields that go into the .SDB's own records (SapPlaces), so not one of them stands in the Engine's file beside it.</summary>
        public string[] Placed { get; init; } = [];
    }

    static IEnumerable<One> Items()
    {
        yield return new("named sets", e =>
        {
            Call(e, "define_table_rows", Table("Named Sets - Database Tables 1 - General", "DBS1", new { SortOrder = "Elem, Cases", Unformatted = "Yes", ModalHist = "Envelopes" }));
            Call(e, "define_table_rows", Table("Named Sets - Database Tables 2 - Selections", "DBS1", new { SelectType = "Table", Selection = "Joint Displacements" }, new { SelectType = "LoadCase", Selection = "DEAD" }));
            Call(e, "define_table_rows", Table("Named Sets - Virtual Work", "VW1", new { ForceCase = "DEAD", DisplCase = "DEAD", ShowValues = "Yes" }));
            Call(e, "define_table_rows", Table("Named Sets - Plot Function Traces 1 - General", "PF1", new { Case = "DEAD", HorizFunc = "Step" }));
            Call(e, "define_table_rows", Table("Named Sets - Response Spectrum 1 - General", "RS1", new { CoordSys = "GLOBAL", Dir = "UX", OrdType = "PSA" }));
            Call(e, "define_table_rows", Table("Named Sets - Response Spectrum 3 - Damping", "RS1", new { Damping = "0.02" }, new { Damping = "0.05" }));
        }, [("NAMED SETS - DATABASE TABLES 1 - GENERAL", "SortOrder=Elem, Cases|Unformatted=Yes"), ("NAMED SETS - DATABASE TABLES 2 - SELECTIONS", "SelectType=Table|Selection=Joint Displacements"), ("NAMED SETS - DATABASE TABLES 2 - SELECTIONS", "SelectType=LoadCase|Selection=DEAD"),
            ("NAMED SETS - VIRTUAL WORK", "ForceCase=DEAD|ShowValues=Yes"), ("NAMED SETS - PLOT FUNCTION TRACES 1 - GENERAL", "HorizFunc=Step"), ("NAMED SETS - RESPONSE SPECTRUM 1 - GENERAL", "Dir=UX|OrdType=PSA"), ("NAMED SETS - RESPONSE SPECTRUM 3 - DAMPING", "Damping=0.05")]);
        yield return new("a soil material", e => Call(e, "define_material_data", new { name = "CLAY1", type = "Soil", values = new { WEIGHTPERVOLUME = 18, E = 50000, U = 0.35, A = 0.00001 },
                tables = new Dictionary<string, object[]> { ["Soil Data"] = [new { SSHysType = "Takeda", SoilType = "Clay", Cohesion = "25", FAngle = "20", DAngle = "2", PWaveDamp = "0.04", SWaveDamp = "0.05", StrainOpt = "User" }],
                    ["Soil User Strain Dependent Shear Data"] = [new { Point = "1", Strain = "0.0001", ModRedFact = "1", SWaveDamp = "0.02" }, new { Point = "2", Strain = "0.01", ModRedFact = "0.3", SWaveDamp = "0.15" }] } }),
            [("MATERIAL PROPERTIES 01 - GENERAL", "Material=CLAY1|Type=Soil"), ("MATERIAL PROPERTIES 03H - SOIL DATA", "Material=CLAY1|SoilType=Clay|Cohesion=25|FAngle=20"), ("MATERIAL PROPERTIES 03I - SOIL USER STRAIN DEPENDENT SHEAR DATA", "Point=2|ModRedFact=0.3|SWaveDamp=0.15"),
                ("MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES", "Material=CLAY1|E1=50000|UnitWeight=18")]) { Kept = false, Placed = ["Cohesion", "FAngle", "DAngle", "PWaveDamp", "SWaveDamp", "SSHysType", "SoilType", "StrainOpt", "Type", "Strain", "ModRedFact"] };
        // Every hysteresis the soil's form offers: Elastic and Kinematic were refused for a material of type Other in the file (2026-12-30).
        yield return new("soils of the other types", e =>
        {
            foreach (var (name, type, hys) in new[] { ("SOIL-R", "Rock", "Elastic"), ("SOIL-S", "Sand", "Kinematic") })
                Call(e, "define_material_data", new { name, type = "Soil", values = new { WEIGHTPERVOLUME = 18, E = 50000, U = 0.35, A = 0.00001 },
                    tables = new Dictionary<string, object[]> { ["Soil Data"] = [new { SSHysType = hys, SoilType = type, Cohesion = "11", FAngle = "21", DAngle = "1", PWaveDamp = "0.03", SWaveDamp = "0.11", StrainOpt = "None" }] } });
        }, [("MATERIAL PROPERTIES 03H - SOIL DATA", "Material=SOIL-R|SSHysType=Elastic|SoilType=Rock"), ("MATERIAL PROPERTIES 03H - SOIL DATA", "Material=SOIL-S|SSHysType=Kinematic|Cohesion=11")]) { Kept = false, Placed = ["Cohesion", "SSHysType", "SoilType", "Type"] };
        yield return new("time dependence JTG D62 and Eurocode 2-2023", e =>
        {
            foreach (var (name, code, row) in new (string, string, object)[] { ("TD1", "JTG D62-2004", new { RelHumid = "60", ShrinkStart = "3", CementCoeff = "0.25" }), ("TD2", "Eurocode 2-2023", new { RelHumid = "70", ShrinkStart = "7" }) })
                Call(e, "define_material_data", new { name, type = "Concrete", values = new { WEIGHTPERVOLUME = 25, E = 3e7, U = 0.2, A = 0.00001, FC = 30000 }, texts = new { TIMEDEPCONCCODE = code },
                    tables = new Dictionary<string, object[]> { ["Concrete Data"] = [new { TimeType = code, TimeE = "Yes", CreepFact = "1.2", CreepTerms = "14" }], ["Time Dependence - " + code] = [row] } });
        }, [("MATERIAL PROPERTIES 03B - CONCRETE DATA", "Material=TD1|TimeType=JTG D62-2004|TimeE=Yes|CreepFact=1.2|CreepTerms=14"), ("*JTG D62-2004", "Material=TD1|RelHumid=60|ShrinkStart=3|CementCoeff=0.25"), ("*Eurocode 2-2023", "Material=TD2|RelHumid=70|ShrinkStart=7"), ("MATERIAL PROPERTIES 03B - CONCRETE DATA", "Material=TD2|TimeType=Eurocode 2-2023")]) { Placed = ["CementCoeff", "CreepFact", "CreepTerms", "TimeE", "RelHumid"] };
        yield return new("time dependence of every other code", e =>
        {
            foreach (var (name, code, row) in new (string, string, object)[] { ("TC1", "CEB-FIP 90", new { RelHumid = "61", ShrinkStart = "4", BetaSC = "6", CementCoeff = "0.2", NotionSize = "0.3" }), ("TC2", "CEB-FIP 2010", new { RelHumid = "62", ShrinkStart = "5", LtwtDensity = "2100" }),
                ("TC3", "ACI 209R-92", new { RelHumid = "63", ShrinkStart = "6", A = "2.4", Beta = "0.9", Slump = "0.08", FineAgg = "45", AirContent = "5", CementCont = "650" }), ("TC4", "GL2000", new { RelHumid = "64", ShrinkStart = "8", StrDevParam = "0.35", Correction = "0.7" }),
                ("TC5", "AS 3600-2018", new { CreepCoeff = "4", DryShrink = "0.0007", CompFactA = "2.2", CompFactB = "0.91" }), ("TC6", "NZS 3101-2006", new { RelHumid = "65", CreepCoeff = "4.1", AggTypeFact = "1.1", DryShrink = "0.0009", DeltaF = "9" }) })
                Call(e, "define_material_data", new { name, type = "Concrete", values = new { WEIGHTPERVOLUME = 25, E = 3e7, U = 0.2, A = 0.00001, FC = 30000 }, texts = new { TIMEDEPCONCCODE = code },
                    tables = new Dictionary<string, object[]> { ["Concrete Data"] = [new { TimeType = code, TimeCreep = "Yes" }], ["Time Dependence - " + code] = [row] } });
        }, [("*CEB-FIP 90", "Material=TC1|RelHumid=61|ShrinkStart=4|BetaSC=6|CementCoeff=0.2|NotionSize=0.3"), ("*CEB-FIP 2010", "Material=TC2|RelHumid=62|ShrinkStart=5|LtwtDensity=2100"), ("*ACI 209R-92", "Material=TC3|A=2.4|Beta=0.9|Slump=0.08|FineAgg=45|AirContent=5|CementCont=650"),
            ("*GL2000", "Material=TC4|ShrinkStart=8|StrDevParam=0.35|Correction=0.7"), ("*AS 3600-2018", "Material=TC5|CreepCoeff=4|DryShrink=0.0007|CompFactA=2.2|CompFactB=0.91"), ("*NZS 3101-2006", "Material=TC6|RelHumid=65|CreepCoeff=4.1|AggTypeFact=1.1|DryShrink=0.0009|DeltaF=9")])
            { Placed = ["RelHumid", "ShrinkStart", "BetaSC", "NotionSize", "LtwtDensity", "Slump", "StrDevParam", "CompFactA", "DeltaF", "TimeCreep"] };
        yield return new("tendon relaxation", e => Call(e, "define_material_data", new { name = "TN1", type = "Tendon", values = new { WEIGHTPERVOLUME = 77, E = 1.95e8, A = 1.17e-5, FY = 1690000, FU = 1860000 },
                tables = new Dictionary<string, object[]> { ["Tendon Data"] = [new { TimeType = "CEB-FIP 90", TimeRelax = "Yes", RelaxFact = "1.1", RelaxType = "Dirichlet Series", RelaxTerms = "12" }], ["Time Dependence - CEB-FIP 90"] = [new { RelaxClass = "2" }] } }),
            [("MATERIAL PROPERTIES 03F - TENDON DATA", "Material=TN1|Fy=1690000|TimeRelax=Yes|RelaxFact=1.1|RelaxType=Dirichlet Series|RelaxTerms=12"), ("*CEB-FIP 90", "Material=TN1|RelaxClass=2")], Kept: false) { Placed = ["TimeRelax", "RelaxFact", "RelaxTerms", "RelaxClass", "RelaxType", "Material"] };
        yield return new("reference line curves", e => Call(e, "general_reference_line", new { name = "GRC1", points = new[] { new[] { 0.0, 0 }, [30, 0], [60, 10], [90, 10] }, curves = new object[] { new { CurveType = "None" }, new { CurveType = "Parabolic Curve", AngleSym = "0", SlopeRate = "0.01" }, new { CurveType = "None" }, new { CurveType = "None" } },
                elevation = new object[] { new { S = "0", Z = "0" }, new { S = "40", Z = "2" }, new { S = "90", Z = "1" } } }),
            [("GENERAL REFERENCE LINE 02 - PLAN POINTS", "GRLName=GRC1|X=30|CurveType=Parabolic Curve|SlopeRate=0.01"), ("GENERAL REFERENCE LINE 03 - ELEVATION POINTS", "GRLName=GRC1|S=40|Z=2")], Kept: false) { Placed = ["CurveType"] };
        yield return new("the other reference line curves", e =>
        {
            foreach (var (name, curve) in new (string, object)[] { ("GRH", new { CurveType = "Highway Curve", CurveLength = "11" }), ("GRZ", new { CurveType = "Bezier Curve", NumContPts = "4", NumDiscPts = "17" }), ("GRS", new { CurveType = "BSpline Curve", NumContPts = "4", NumDiscPts = "19", CurveOrder = "3" }) })
                Call(e, "general_reference_line", new { name, points = new[] { new[] { 0.0, 0 }, [30, 0], [60, 10], [90, 10] }, curves = new[] { new { CurveType = "None" }, curve, new { CurveType = "None" }, new { CurveType = "None" } }, elevation = new object[] { new { S = "0", Z = "0" }, new { S = "90", Z = "1" } } });
        }, [("GENERAL REFERENCE LINE 02 - PLAN POINTS", "GRLName=GRH|X=30|CurveType=Highway Curve|CurveLength=11"), ("GENERAL REFERENCE LINE 02 - PLAN POINTS", "GRLName=GRZ|CurveType=Bezier Curve|NumContPts=4|NumDiscPts=17"),
            ("GENERAL REFERENCE LINE 02 - PLAN POINTS", "GRLName=GRS|CurveType=BSpline Curve|NumDiscPts=19|CurveOrder=3")], Kept: false) { Placed = ["CurveType"] };
        // SAP2000 writes a short line's last elevation twice and takes the plan on to a longer one's: such a line was refused (2026-12-30).
        yield return new("reference lines whose elevations end elsewhere", e =>
        {
            foreach (var (name, end) in new[] { ("GRSHORT", "90"), ("GRLONG", "120") })
                Call(e, "general_reference_line", new { name, points = new[] { new[] { 0.0, 0 }, [30, 0], [60, 10], [90, 10] }, curves = new object[] { new { CurveType = "None" }, new { CurveType = "Circular Curve", Radius = "41" }, new { CurveType = "None" }, new { CurveType = "None" } },
                    elevation = new object[] { new { S = "0", Z = "0" }, new { S = end, Z = "1" } } });
        }, [("GENERAL REFERENCE LINE 02 - PLAN POINTS", "GRLName=GRSHORT|X=30|CurveType=Circular Curve|Radius=41"), ("GENERAL REFERENCE LINE 03 - ELEVATION POINTS", "GRLName=GRLONG|S=120|Z=1")], Kept: false);
        yield return new("the geometry changed to a target displacement", e => Call(e, "modify_undeformed_geometry", new { how = "target", @case = SdbSave.Tables(e.Model)["LOAD CASE DEFINITIONS"].Select(r => At(r, "Case")).First(), scale = 1, displacements = Bent(e) }),
            [("JOINT COORDINATES", "TargetSF=1")], Kept: false) { Placed = ["TargetGX", "TargetCase", "TargetSF"] };
        yield return new("nonprismatic parameters", e => Call(e, "assign_sap_loads", new { table = "Frame Nonprismatic Section Assignments", objects = new[] { Frame(e) }, rows = new[] { new { NPSectType = "Advanced", NPSectLen = "1.7", NPSectRD = "0.23" } } }),
            [("FRAME SECTION ASSIGNMENTS", "NPSectType=Advanced|NPSectLen=1.7|NPSectRD=0.23")], Kept: false) { Placed = ["NPSectType", "NPSectLen", "NPSectRD"] };
        yield return new("a nonprismatic section", e =>
        {
            var on = e.Model.FrameSections.First(s => s.Shape is "Rectangular" or "Concrete Rectangular" or "Circle" or "Concrete Circle").Name;
            Call(e, "define_table_rows", Table("Frame Section Properties 05 - Nonprismatic", "NP1", new { StartSect = on, EndSect = on, LengthType = "Variable", VarLength = "1.3", EI33Var = "Linear", EI22Var = "Linear" },
                new { StartSect = on, EndSect = on, LengthType = "Absolute", AbsLength = "0.7", EI33Var = "Parabolic", EI22Var = "Cubic" }));
            Call(e, "define_table_rows", Table("Frame Section Properties 01 - General", "NP1", new { Shape = "Nonprismatic", Color = "Green", Notes = "two parts" }));
        }, [("FRAME SECTION PROPERTIES 05 - NONPRISMATIC", "SectionName=NP1|LengthType=Variable|VarLength=1.3|EI33Var=Linear"), ("FRAME SECTION PROPERTIES 05 - NONPRISMATIC", "SectionName=NP1|LengthType=Absolute|AbsLength=0.7|EI33Var=Parabolic|EI22Var=Cubic"),
            ("FRAME SECTION PROPERTIES 01 - GENERAL", "SectionName=NP1|Shape=Nonprismatic|Color=Green|Notes=two parts")], Kept: false);
        // Words SAP2000's own saves of 2026-12-31 show (MD2, MD3), all of them into the file.
        yield return new("named sets in the file itself", e =>
        {
            Call(e, "define_table_rows", Table("Named Sets - Virtual Work", "VW2", new { ForceCase = "DEAD", DisplCase = "DEAD", ShowValues = "No" }));
            Call(e, "define_table_rows", Table("Named Sets - Database Tables 1 - General", "DBS2", new { SortOrder = "Cases, Elem", Unformatted = "No", ModeStart = "2", ModeEnd = "7", ModalHist = "LastStep", NLStatic = "LastStep", BaseReacX = "1.7", BaseReacZ = "3.7", Combo = "Correspondence", Steady = "Envelopes", SteadyOpt = "Phases", Multistep = "StepByStep" }));
            Call(e, "define_table_rows", Table("Named Sets - Database Tables 2 - Selections", "DBS2", new { SelectType = "Table", Selection = "Joint Displacements" }, new { SelectType = "Table", Selection = "Joint Reactions" }, new { SelectType = "LoadPattern", Selection = "DEAD" },
                new { SelectType = "LoadCase", Selection = "DEAD" }, new { SelectType = "VWNamedSet", Selection = "VW2" }));
            Call(e, "define_table_rows", Table("Named Sets - Response Spectrum 1 - General", "RS2", new { Case = "DEAD", CoordSys = "GLOBAL", Dir = "UZ", AbsType = "Period", OrdType = "PSV", SpcWidening = "7", OrdSF = "1.5", DefFreqPer = "Yes", StrFreqPer = "No", AbsScale = "Log", OrdScale = "Log", GridOverlay = "No" }));
            Call(e, "define_table_rows", Table("Named Sets - Response Spectrum 2 - Joints", "RS2", new { Joint = SdbSave.Tables(e.Model)["JOINT COORDINATES"].Select(r => At(r, "Joint")).Last() }));
            Call(e, "define_table_rows", Table("Named Sets - Response Spectrum 3 - Damping", "RS2", new { Damping = "0.03" }, new { Damping = "0.07" }));
            Call(e, "define_table_rows", Table("Named Sets - Response Spectrum 4 - User Freq/Periods", "RS2", new { FreqOrPer = "Period", Period = "0.4" }));
        }, [("NAMED SETS - DATABASE TABLES 1 - GENERAL", "DBNamedSet=DBS2|SortOrder=Cases, Elem|Unformatted=No|ModeStart=2|ModeEnd=7|ModalHist=LastStep|NLStatic=LastStep|BaseReacZ=3.7|Combo=Correspondence|SteadyOpt=Phases"), ("NAMED SETS - DATABASE TABLES 2 - SELECTIONS", "DBNamedSet=DBS2|SelectType=VWNamedSet|Selection=VW2"),
            ("NAMED SETS - DATABASE TABLES 2 - SELECTIONS", "DBNamedSet=DBS2|SelectType=LoadPattern|Selection=DEAD"), ("NAMED SETS - RESPONSE SPECTRUM 1 - GENERAL", "RSNamedSet=RS2|Dir=UZ|OrdType=PSV|SpcWidening=7|AbsScale=Log|OrdScale=Log|GridOverlay=No"), ("NAMED SETS - RESPONSE SPECTRUM 3 - DAMPING", "RSNamedSet=RS2|Damping=0.07"),
            ("NAMED SETS - RESPONSE SPECTRUM 4 - USER FREQ/PERIODS", "RSNamedSet=RS2|FreqOrPer=Period|Period=0.4")], Kept: false) { Placed = ["DBNamedSet", "RSNamedSet", "VWNamedSet"] };
        yield return new("reference line curves in elevation", e =>
        {
            foreach (var (name, curve) in new (string, object)[] { ("GEC", new { S = "30", Z = "2", CurveType = "Circular Curve", Radius = "41" }), ("GEH", new { S = "30", Z = "2", CurveType = "Highway Curve", CurveLength = "11" }), ("GEP", new { S = "30", Z = "2", CurveType = "Parabolic Curve", AngleSym = "12", SlopeRate = "0.013" }),
                ("GEZ", new { S = "30", Z = "2", CurveType = "Bezier Curve", NumContPts = "4", NumDiscPts = "17" }) })
                Call(e, "general_reference_line", new { name, points = new[] { new[] { 0.0, 0 }, [90, 0] }, elevation = new[] { new { S = "0", Z = "0" }, curve, new { S = "60", Z = "1" }, new { S = "90", Z = "1" } } });
        }, [("GENERAL REFERENCE LINE 03 - ELEVATION POINTS", "GRLName=GEC|S=30|CurveType=Circular Curve|Radius=41"), ("GENERAL REFERENCE LINE 03 - ELEVATION POINTS", "GRLName=GEH|CurveType=Highway Curve|CurveLength=11"),
            ("GENERAL REFERENCE LINE 03 - ELEVATION POINTS", "GRLName=GEP|CurveType=Parabolic Curve|AngleSym=12|SlopeRate=0.013"), ("GENERAL REFERENCE LINE 03 - ELEVATION POINTS", "GRLName=GEZ|CurveType=Bezier Curve|NumContPts=4|NumDiscPts=17")], Kept: false) { Placed = ["CurveType"] };
        yield return new("a vehicle's dynamic allowance", e => Call(e, "define_vehicle", new { name = "VDA", standard = "HL-93K", scale = 1, dyn_allow = 33 }), [("VEHICLES 1 - STANDARD VEHICLES", "VehName=VDA|DynAllow=33")], Kept: false,
            // In the .SDB it is a general vehicle, as a scaled one is: the truck's 32 kip axles times 1.33 (AASHTO LRFD 3.6.1.2.3 and 3.6.2.1), in kN (P01) or tonnes (Model-B).
            InFile: [("VEHICLES 3 - GENERAL VEHICLES 2 - LOADS", "VehName=VDA|InterAxle=189.31631~19.30489")]);
        yield return new("fireproofing", e => Call(e, "assign_sap_loads", new { table = "Frame Fireproofing Assignments", objects = new[] { Frame(e) }, rows = new[] { new { Type = "Sprayed Auto", Density = "2.5", Thickness = "0.05", TopFlange = "No", SelfWt = "Yes", GravLoad = "Yes" } } }),
            [("FRAME FIREPROOFING ASSIGNMENTS", "Type=Sprayed (Auto Perimeter)|Density=2.5|Thickness=0.05")], Kept: false) { Placed = ["Density", "Type", "Frame"] };
    }

    /// <summary>The tables of these definitions, the field that names a row, and the fields looked at (none: all of them).</summary>
    static readonly (string Table, string Key, string[] Fields)[] OwnTables =
    [
        ("MATERIAL PROPERTIES 01 - GENERAL", "Material", ["Type"]), ("MATERIAL PROPERTIES 03B", "Material", []), ("MATERIAL PROPERTIES 03F", "Material", []), ("MATERIAL PROPERTIES 03H", "Material", []),
        ("MATERIAL PROPERTIES 03I", "Material", []), ("MATERIAL PROPERTIES 05", "Material", []), ("GENERAL REFERENCE LINE", "GRLName", []), ("FRAME FIREPROOFING", "Frame", []), ("NAMED SETS - VIRTUAL WORK", "VWNamedSet", []),
        ("NAMED SETS - DATABASE", "DBNamedSet", []), ("NAMED SETS - PLOT", "PFNamedSet", []), ("NAMED SETS - RESPONSE", "RSNamedSet", []), ("FRAME SECTION PROPERTIES 05", "SectionName", []), ("FRAME SECTION ASSIGNMENTS", "Frame", ["AnalSect", "NPSectType", "NPSectLen", "NPSectRD"]),
        ("ANALYSIS OPTIONS", "Solver", []), ("JOINT COORDINATES", "Joint", ["TargetGX", "TargetGY", "TargetGZ", "TargetCase", "TargetSF", "OriginalGX", "OriginalGY", "OriginalGZ", "SModeCase", "SModeNumber", "SModeDispl", "ModCSys", "ModDirX", "ModDirY", "ModDirZ"]),
    ];

    static void Has(Dictionary<string, Rows> tables, One one, string where)
    {
        foreach (var (table, row) in one.Rows)
        {
            var rows = tables.Where(t => table[0] == '*' ? t.Key.EndsWith(table[1..], StringComparison.OrdinalIgnoreCase) : t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value).ToList();
            var want = row.Split('|').Select(x => x.Split('=', 2)).ToList();
            Check(rows.TrueForAll(r => table.Contains("NAMED SETS") || r.ContainsKey("Frame") || r.ContainsKey("SectionName") || r.ContainsKey("Joint") || !table.StartsWith("FRAME SECTION") && !table.StartsWith("JOINT")), $"{where}: a row of {table} lost its name");
            Check(rows.Exists(r => want.All(w => At(r, w[0]) == w[1] || w[1].Split('~').Any(v => double.TryParse(At(r, w[0]), System.Globalization.CultureInfo.InvariantCulture, out var a) && double.TryParse(v, System.Globalization.CultureInfo.InvariantCulture, out var b) && Math.Abs(a - b) <= 1e-5 * Math.Abs(b)))),
                $"{where}: {table} has no row {row}; nearest: " + string.Join(" ", (rows.Find(r => At(r, want[0][0]) == want[0][1]) ?? rows.LastOrDefault() ?? []).Select(k => k.Key + "=" + k.Value)));
        }
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        foreach (var one in Items())
            yield return ($"sap2000 more definitions: {one.Name}, by its command, into the .s2k and back", () =>
            {
                var engine = new OfflineEtabs(Templates.ConcreteFrame("Sap", [6, 5], [4], 2, 3.2));
                engine.Model.Target = "sap2000";
                Call(engine, "define_load_pattern", new { name = "DEAD", type = "Dead", self_weight = 1 });
                one.Make(engine);
                var text = S2kWriter.Write(engine.Model, "a.s2k").Text;
                Has(Of(text), one, "the .s2k");
                Has(Of(S2kWriter.Write(S2kReader.Read(text, "a").Model, "b.s2k").Text), one, "the .s2k read and written again");
            });

        yield return ("sap2000 more definitions: Modify Undeformed Geometry moves the joints to the target and back", () =>
        {
            var engine = new OfflineEtabs(Templates.ConcreteFrame("Sap", [6, 5], [4], 2, 3.2));
            engine.Model.Target = "sap2000";
            Call(engine, "define_load_pattern", new { name = "DEAD", type = "Dead", self_weight = 1 });
            Rows JointRows() => Of(S2kWriter.Write(engine.Model, "a.s2k").Text)["JOINT COORDINATES"];
            static double N(Dictionary<string, string> r, string k) => double.Parse(At(r, k), System.Globalization.CultureInfo.InvariantCulture);
            var first = JointRows();
            var frames = engine.Model.LineAssigns.Count;
            // Every joint above the ground 2 mm along X and 3 mm down, the last one twice that; a hand-set target 10 mm up on the last.
            var up = first.Where(r => N(r, "Z") > 0).Select(r => At(r, "Joint")).ToList();
            double[] U(string j) => up.Contains(j) ? j == up[^1] ? [0.004, 0, -0.006] : [0.002, 0, -0.003] : [0, 0, 0];
            var last = first.Find(r => At(r, "Joint") == up[^1])!;
            engine.Edit(m => { var story = m.Stories.Find(s => Math.Abs(m.Elevation(m.Stories.IndexOf(s)) - N(last, "Z")) < 1e-6)!.Name; var p = m.Points.Find(q => Math.Abs(q.X - N(last, "XorR")) < 1e-6 && Math.Abs(q.Y - N(last, "Y")) < 1e-6 && q.Below == 0)!.Name;
                
                // SAP2000 has no form for it, so neither has the Engine; a SAP2000 file can hold one.
                try { SapObjectLoads.Assign(m, "Joint Target Position", [p + "@" + story], "", [new() { ["TargetGX"] = "1" }], "replace"); throw new Exception("a joint's target was typed"); } catch (ArgumentException ex) when (ex.Message.Contains("Modify Undeformed Geometry")) { }
                Check(!SapObjectLoads.Forms.Contains("Joint Target Position"), "the form is offered");
                var on = m.PointAssigns.Find(x => x.Point == p && x.Story == story); if (on is null) m.PointAssigns.Add(on = new() { Point = p, Story = story });
                (on.Tables ??= [])["Joint Target Position"] = [new() { ["TargetGX"] = At(last, "XorR"), ["TargetGY"] = At(last, "Y"), ["TargetGZ"] = CsiProMax.E2k.E2kText.Number(N(last, "Z") + 0.01) }]; return 1; });
            var said = Call(engine, "modify_undeformed_geometry", new { how = "target", @case = "DEAD", scale = 1.5, displacements = first.Select(r => { var u = U(At(r, "Joint")); return new object[] { At(r, "Joint"), u[0], u[1], u[2] }; }) });
            Check(said.Contains($"\"joints_moved\":{up.Count}") || said.Contains($"\"joints_moved\": {up.Count}"), "joints moved: " + said);
            foreach (var r in JointRows())
            {
                var was = first.Find(x => At(x, "Joint") == At(r, "Joint"))!; var u = U(At(r, "Joint")); var extra = At(r, "Joint") == up[^1] ? 0.01 : 0;
                // SAP2000's help: xn = xc + sf (xo - (xc + dx)).
                foreach (var (k, i, more) in new[] { ("XorR", 0, 0.0), ("Y", 1, 0), ("Z", 2, extra) }) Check(Math.Abs(N(r, k) - (N(was, k) + 1.5 * (more - u[i]))) < 1e-8, $"joint {At(r, "Joint")} {k} {At(r, k)}, it was {At(was, k)}");
                // As SAP2000 26.3 exports it (UG1): every joint's target, the original place only where a target set by hand is another, and what was asked on the first joint.
                Check((extra == 0 ? At(r, "OriginalGZ").Length == 0 : Math.Abs(N(r, "OriginalGZ") - N(was, "Z")) < 1e-9) && Math.Abs(N(r, "TargetGZ") - N(was, "Z") - extra) < 1e-9
                    && (At(r, "Joint") == "1" ? At(r, "TargetCase") == "DEAD" && At(r, "TargetSF") == "1.5" && At(r, "ModDirZ") == "Yes" : At(r, "TargetCase").Length == 0), "what is kept of it: " + string.Join(" ", r));
            }
            Check(engine.Model.LineAssigns.Count == frames, "a frame was lost");
            Check(Refused(engine, "modify_undeformed_geometry", new { how = "mode", @case = "DEAD", mode = 1, max_displacement = 0.1, displacements = new[] { new object[] { up[0], 1, 0, 0 } } }), "a mode shape on top of a target displacement");
            Call(engine, "modify_undeformed_geometry", new { how = "reinstate" });
            foreach (var r in JointRows())
            {
                var was = first.Find(x => At(x, "Joint") == At(r, "Joint"))!;
                foreach (var k in new[] { "XorR", "Y", "Z" }) Check(Math.Abs(N(r, k) - N(was, k)) < 1e-8, $"joint {At(r, "Joint")} is not back");
                Check(At(r, "OriginalGX").Length + At(r, "TargetCase").Length == 0 && At(r, "TargetGZ").Length > 0 == (At(r, "Joint") == up[^1]), "left over: " + string.Join(" ", r));
            }
            Call(engine, "modify_undeformed_geometry", new { how = "mode", @case = "DEAD", mode = 2, max_displacement = 0.05, direction = "X", displacements = up.Select((j, i) => new object[] { j, i == 0 ? -2.0 : 1.0, 0.7, 0 }) });
            var bent = JointRows();
            Check(Math.Abs(N(bent.Find(r => At(r, "Joint") == up[0])!, "XorR") - N(first.Find(r => At(r, "Joint") == up[0])!, "XorR") + 0.05) < 1e-8 && Math.Abs(N(bent.Find(r => At(r, "Joint") == up[1])!, "XorR") - N(first.Find(r => At(r, "Joint") == up[1])!, "XorR") - 0.025) < 1e-8, "the mode shape");
            // Along X the joints move along X alone (UG3: 7,292 joints, not one moved in Y or Z).
            Check(bent.TrueForAll(r => Math.Abs(N(r, "Y") - N(first.Find(x => At(x, "Joint") == At(r, "Joint"))!, "Y")) < 1e-9) && At(bent.Find(r => At(r, "Joint") == "1")!, "ModDirY") == "No", "a mode along X moved a joint in Y");
            Check(Refused(engine, "modify_undeformed_geometry", new { how = "target", @case = "DEAD", displacements = Array.Empty<object>() }), "no results");
        });

        yield return ("sap2000 more definitions: Modify Undeformed Geometry moves only the directions and joints the form names", () =>
        {
            var engine = new OfflineEtabs(Templates.ConcreteFrame("Sap", [6], [4], 1, 3.2));
            engine.Model.Target = "sap2000";
            Call(engine, "define_load_pattern", new { name = "DEAD", type = "Dead", self_weight = 1 });
            Rows JointRows() => Of(S2kWriter.Write(engine.Model, "a.s2k").Text)["JOINT COORDINATES"];
            static double N(Dictionary<string, string> r, string k) => double.Parse(At(r, k), System.Globalization.CultureInfo.InvariantCulture);
            string State() => Call(engine, "modify_undeformed_geometry", new { how = "state" });
            Check(State().Contains("None"), State());
            var first = JointRows();
            var up = first.Where(r => N(r, "Z") > 0).Select(r => At(r, "Joint")).ToList();
            var moves = up.Select(j => new object[] { j, 0.002, 0.004, -0.003 });
            void Moved(double x, double z, string what)
            {
                foreach (var r in JointRows())
                {
                    var was = first.Find(o => At(o, "Joint") == At(r, "Joint"))!; var one = At(r, "Joint") == up[0];
                    Check(Math.Abs(N(r, "XorR") - N(was, "XorR") - (one ? x : 0)) < 1e-8 && Math.Abs(N(r, "Y") - N(was, "Y")) < 1e-8 && Math.Abs(N(r, "Z") - N(was, "Z") - (one ? z : 0)) < 1e-8, $"{what}: joint {string.Join(" ", r)}");
                }
            }
            Call(engine, "modify_undeformed_geometry", new { how = "target", @case = "DEAD", scale = 1, directions = new[] { "X" }, joints = new[] { up[0] }, displacements = moves });
            Moved(-0.002, 0, "the target");
            Check(State().Contains("Target Displacement"), State());
            Call(engine, "modify_undeformed_geometry", new { how = "reinstate" });
            Moved(0, 0, "put back");
            // The largest displacement is that of the directions and joints named.
            Call(engine, "modify_undeformed_geometry", new { how = "mode", @case = "DEAD", mode = 1, max_displacement = 0.05, directions = new[] { "Z" }, joints = new[] { up[0] }, displacements = moves });
            Moved(0, -0.05, "the mode shape");
            Check(State().Contains("Scaled Mode Shape"), State());
            Check(Refused(engine, "modify_undeformed_geometry", new { how = "mode", @case = "DEAD", mode = 1, max_displacement = 0.05, directions = Array.Empty<string>(), displacements = moves }), "no direction");
        });

        yield return ("sap2000 more definitions: a soil is SAP2000's alone, and wrong words are refused", () =>
        {
            var engine = new OfflineEtabs(Templates.ConcreteFrame("Etabs", [6], [4], 1, 3.2)) { };
            Check(Refused(engine, "define_material_data", new { name = "S1", type = "Soil", values = new { E = 50000 } }), "an ETABS model took a soil"); // ETABS itself
            engine.Model.Target = "sap2000";
            Check(Refused(engine, "assign_sap_loads", new { table = "Frame Nonprismatic Section Assignments", objects = new[] { Frame(engine) }, rows = new[] { new { NPSectType = "Other" } } }), "a made-up nonprismatic word");
            Check(Refused(engine, "general_reference_line", new { name = "L", points = new[] { new[] { 0.0, 0 }, [9, 0] }, curves = new[] { new { CurveType = "Clothoid" }, new { CurveType = "None" } } }), "a made-up curve");
            Check(Refused(engine, "define_vehicle", new { name = "V", standard = "HS20-44", dyn_allow = 33 }), "an allowance on a vehicle that has none");
        });

        // SAP2000 26.3's own saves of each (MD and UG, 2026-12-31): the file, read by the Engine, says what SAP2000's export of it says.
        if (Environment.GetEnvironmentVariable("CPM_SAP_MD") is { Length: > 0 } own)
            foreach (var sdb in own.Split('|').SelectMany(d => Directory.GetFiles(d, "*.sdb")).Where(f => File.Exists(Path.ChangeExtension(f, ".$2k")) && !Path.GetFileName(f).StartsWith("engine-", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
                yield return ($"sap2000's own saves of more definitions: {Path.GetFileName(sdb)} reads as SAP2000 exports it", () =>
                {
                    var (mine, theirs) = (Of(SdbModel.S2k(ProgramFile.Read(File.ReadAllBytes(sdb))).Text), Of(File.ReadAllText(Path.ChangeExtension(sdb, ".$2k"))));
                    var wrong = new List<string>();
                    var (rows, values) = (0, 0);
                    foreach (var (table, key, fields) in OwnTables)
                        // SAP2000 exports both Eurocode 2 tables for either edition; the Engine shows the one it was given, or the 2004 one.
                        foreach (var name in theirs.Keys.Where(t => t.StartsWith(table, StringComparison.OrdinalIgnoreCase) && !t.EndsWith("EUROCODE 2-2023", StringComparison.OrdinalIgnoreCase)))
                        {
                            var got = mine.GetValueOrDefault(name) ?? [];
                            foreach (var group in theirs[name].GroupBy(r => At(r, key)))
                            {
                                var has = got.Where(r => At(r, key) == group.Key).ToList();
                                foreach (var (r, i) in group.Select((r, i) => (r, i)))
                                {
                                    rows++;
                                    foreach (var (k, v) in r.Where(x => fields.Length == 0 ? x.Key != "GUID" : fields.Contains(x.Key)))
                                    {
                                        // SAP2000 exports ShowValues as Yes always, and keeps the No in its file (WD). A material with no effect considered says its usual values only where another has one.
                                        if (k == "ShowValues" || i < has.Count && At(has[i], k).Length == 0 && (k, v) is ("TimeE" or "TimeCreep" or "TimeShrink" or "TimeRelax", "No") or ("EFact" or "CreepFact" or "ShrinkFact" or "RelaxFact", "1") or ("CreepType" or "RelaxType", "Full Integration") or ("TimeType", "CEB-FIP 90")) continue;
                                        values++;
                                        var mineIs = i < has.Count ? At(has[i], k) : "no row";
                                        if (!(mineIs == v || double.TryParse(mineIs, System.Globalization.CultureInfo.InvariantCulture, out var a) && double.TryParse(v, System.Globalization.CultureInfo.InvariantCulture, out var b) && Math.Abs(a - b) <= 1e-8 * Math.Max(1, Math.Abs(b)))) wrong.Add($"{name} {group.Key} {k}: {mineIs}, SAP2000 {v}");
                                    }
                                }
                            }
                        }
                    Console.WriteLine($"      {rows} rows, {values} values");
                    Check(wrong.Count == 0, $"{wrong.Count} different: " + string.Join("; ", wrong.Take(6)));
                });

        yield return ("sap2000 named sets: the pushover named sets have their own list, so a model with one opens (NPQ15, 2026-12-31)", () =>
        {
            var layouts = RecordLayouts.Shipped("SAP2000");
            string Names(string cls, int format) => string.Join(" ", (layouts.Of(cls, format) ?? throw new Exception("no layout " + cls)).Where(f => f.Name is { Length: > 0 }).Select(f => f.Name));
            Check(Names("S_InDBZeroFormat", 2) == "ResponseSets PushoverSets TraceSets EnergyNamedSets NamedTableSets RunSets", "the lists of named sets: " + Names("S_InDBZeroFormat", 2));
            Check(Names("PONAMEDSETARRAY", 1) == "Name Case Kind Param", "the pushover named set: " + Names("PONAMEDSETARRAY", 1));
        });

        // SAP2000's own change, made by the Engine: a list of "before.sdb after.sdb", each pair saved by SAP2000 26.3 around one change (NPQ8, 2026-12-31).
        // The Engine reads the second file, saves it into the first, and SAP2000's text of both must be the same.
        if (Environment.GetEnvironmentVariable("CPM_SAP_NPQ") is { Length: > 0 } pairs && File.Exists(pairs))
            foreach (var pair in File.ReadAllLines(pairs).Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(p => p.Length == 2))
                yield return ($"sap2000's own change, made by the Engine: {Path.GetFileName(pair[1])}", () =>
                {
                    var folder = Path.GetDirectoryName(Path.GetFullPath(pairs))!;
                    var (before, after, output) = (Path.Combine(folder, pair[0]), Path.Combine(folder, pair[1]), Path.Combine(Path.GetTempPath(), "cpm-npq-" + Guid.NewGuid().ToString("N")[..8] + ".sdb"));
                    try
                    {
                        var saved = SdbSave.Save(before, S2kReader.Read(S2kWriter.Write(SdbSave.Open(after)).Text, "m").Model, output, null);
                        Check(saved.Written, "not written: " + string.Join("; ", saved.Refused));
                        var (mine, theirs) = (Of(SdbModel.S2k(ProgramFile.Read(output)).Text), Of(SdbModel.S2k(ProgramFile.Read(after)).Text));
                        var wrong = theirs.Keys.Union(mine.Keys).Where(t => !t.StartsWith("PROGRAM CONTROL", StringComparison.OrdinalIgnoreCase))
                            // A standard vehicle with a scale is written as a general one of the same loads, on purpose.
                            .Where(t => !(Path.GetFileName(after).StartsWith("V1-", StringComparison.Ordinal) && t.StartsWith("VEHICLES ", StringComparison.OrdinalIgnoreCase)))
                            .Where(t => !Lines(mine, t).SequenceEqual(Lines(theirs, t))).ToList();
                        Check(wrong.Count == 0, "different: " + string.Join("; ", wrong.Take(6).Select(t => t + ": " + string.Join(" / ", Lines(theirs, t).Except(Lines(mine, t)).Take(2).Concat(["ours:"]).Concat(Lines(mine, t).Except(Lines(theirs, t)).Take(2))))));
                    }
                    finally { File.Delete(output); }
                    static List<string> Lines(IReadOnlyDictionary<string, Rows> all, string table) =>
                        [.. (all.GetValueOrDefault(table) ?? []).Select(r => string.Join(" ", r.Where(x => x.Key != "GUID").OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + Round(x.Value)))).Order(StringComparer.Ordinal)];
                    static string Round(string v) => double.TryParse(v, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d.ToString("G9", System.Globalization.CultureInfo.InvariantCulture) : v;
                });

        // The files for the PC check: every definition in one copy of a model, the named sets in another (CPM_SAP_PC=<out folder>).
        if (Environment.GetEnvironmentVariable("CPM_SAP_PC") is { Length: > 0 } outTo)
            foreach (var sdb in (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
                foreach (var part in new[] { "definitions", "sets" })
                    yield return ($"sdb pc files: {part} in {Path.GetFileName(sdb)}", () =>
                    {
                        var work = Path.Combine(outTo, Path.GetFileNameWithoutExtension(sdb) + "-" + part + ".sdb");
                        File.Copy(sdb, work, true);
                        var engine = new OfflineEtabs((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model);
                        if (!engine.Model.LoadPatterns.Exists(p => p.Name == "DEAD")) Call(engine, "define_load_pattern", new { name = "DEAD", type = "Dead", self_weight = 0 });
                        var items = Items().Where(i => part == "sets" ? i.Name == "named sets in the file itself" : !i.Name.Contains("named sets") && !i.Name.Contains("geometry")).ToList();
                        foreach (var i in items) i.Make(engine);
                        engine.Save();
                        Check(engine.LastSave.StartsWith("Saved", StringComparison.Ordinal), "not saved: " + engine.LastSave);
                        var again = SdbSave.Tables((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read again")).Model);
                        foreach (var i in items) Has(again, i.InFile is { } f ? i with { Rows = f } : i, "opened again");
                        File.WriteAllText(Path.ChangeExtension(work, ".note.txt"), engine.LastSave);
                    });

        foreach (var sdb in (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            foreach (var one in Items())
                yield return ($"sdb more definitions: {one.Name} on {Path.GetFileName(sdb)}", () =>
                {
                    var work = Path.Combine(Path.GetTempPath(), "cpm-more-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                    File.Copy(sdb, work);
                    try
                    {
                        StructuralModel Open() => (ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model;
                        var engine = new OfflineEtabs(Open());
                        // The values are given in kN and m.
                        var dead = engine.Model.LoadPatterns[0].Name;
                        if (dead != "DEAD" && !engine.Model.LoadPatterns.Exists(p => p.Name == "DEAD")) Call(engine, "define_load_pattern", new { name = "DEAD", type = "Dead", self_weight = 0 });
                        var before = SdbSave.Tables(engine.Model).ToDictionary(t => t.Key, t => t.Value.Count);
                        one.Make(engine);
                        Has(SdbSave.Tables(engine.Model), one, "the model");
                        engine.Save();
                        Check(engine.LastSave.StartsWith("Saved", StringComparison.Ordinal) || engine.LastSave.Contains("beside", StringComparison.Ordinal), "not saved: " + engine.LastSave);
                        Check(!File.Exists(Path.ChangeExtension(work, ".s2k")), "a .s2k was written");
                        Console.WriteLine($"      {one.Name}: {engine.LastSave[..Math.Min(420, engine.LastSave.Length)]}");
                        var again = Open();
                        var beside = File.Exists(SapKept.FileFor(work)) ? File.ReadAllText(SapKept.FileFor(work)) : "";
                        foreach (var field in one.Placed) Check(!beside.Contains($"\"Field\":\"{field}\""), $"{field} is beside the file, not in it");
                        var tables = SdbSave.Tables(again);
                        Has(tables, one.InFile is { } inFile ? one with { Rows = inFile } : one, "opened again");
                        foreach (var (t, n) in before) Check((tables.GetValueOrDefault(t)?.Count ?? 0) >= n, $"{t}: {n} rows before, {tables.GetValueOrDefault(t)?.Count ?? 0} after");
                        // Nothing more to save, and what the Run puts in has every value kept but a target's.
                        var second = new OfflineEtabs(again); second.Save();
                        Check(second.LastSave.Contains("already", StringComparison.Ordinal) || second.LastSave.Contains("No change", StringComparison.OrdinalIgnoreCase), "a second save changed it: " + second.LastSave);
                        var put = SapDesignAtRun.ToPut(tables, new HashSet<string>());
                        Check(put.Count > 0 == one.Kept, $"{put.Count} values for the Run to put in");
                        Console.WriteLine($"      for the Run: {string.Join(", ", put.GroupBy(p => p.Table).Select(g => g.Key + " " + g.Count()))}");
                    }
                    finally { foreach (var f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileNameWithoutExtension(work) + "*")) File.Delete(f); }
                });
    }
}
