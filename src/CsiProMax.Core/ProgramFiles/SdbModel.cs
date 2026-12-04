using System.Globalization;
using System.Text;
using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.S2k;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The model held in a SAP2000 .sdb, read without SAP2000 into SAP2000's own table text (.s2k), which
/// <see cref="S2kReader"/> reads into the Engine's model (Ahmed 2026-12-04: the Engine works on the .sdb itself, with
/// nothing lost and no SAP2000 needed). This is for SAP2000 what <see cref="EdbModel"/> is for ETABS.
///
/// The records are read by <see cref="RecordReader"/> with the shipped SAP2000 layouts; this class turns them into the
/// tables SAP2000's File > Export > SAP2000 .s2k writes, with the program's own table and field names, words and
/// order. Every rule here was learnt by comparing a file's records with the .s2k SAP2000 exported from the same model
/// (PILE 1200 MM, saved by 24.2, exported by 26.3), never from program code. A field whose place in the records could
/// not be proven against that export (for instance a Yes that is the same on every row, with several bytes it could
/// be) is not written: it is named in <see cref="LeftOut"/> instead, so nothing here is a guess. A code (a material
/// type, a direction) that the export has not shown is left out the same way, with a note in
/// <see cref="Result.Notes"/>.
///
/// Every value written keeps where it came from (<see cref="Source"/>: the table, row and field, and the record and
/// field it was read from), so a writer can later put a changed value back into the same place in the file.
/// </summary>
public static class SdbModel
{
    /// <summary>Where one value of the table text came from: table, row (0-based, in the order written) and field, and
    /// the record path, as <c>List[i].Field</c> or <c>List[i].n</c> for a field with no name (n its 0-based place in
    /// its record's layout), with " -&gt; " where the value is a reference looked up in another list.</summary>
    public sealed record Source(string Table, int Row, string Field, string From);

    /// <summary>The table text, where each value came from, and what could not be written (codes not learnt yet).</summary>
    public sealed record Result(string Text, IReadOnlyList<Source> Sources, IReadOnlyList<string> Notes);

    /// <summary>The fields of SAP2000's export that this version does not write, per table, because their place in
    /// the records is not proven yet (each is the same on every row of the files compared, or was not in them).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> LeftOut = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["PROGRAM CONTROL"] = ["RegenHinge"],
        ["COORDINATE SYSTEMS"] = ["Type"],
        ["GRID LINES"] = ["LineType", "Visible", "BubbleLoc", "AllVisible", "BubbleSize"],
        ["JOINT COORDINATES"] = ["CoordSys", "CoordType", "SpecialJt"],
        ["CONNECTIVITY - FRAME"] = ["IsCurved"],
        ["FRAME SECTION ASSIGNMENTS"] = ["AutoSelect"],
        ["AREA SECTION ASSIGNMENTS"] = ["MatProp"],
        ["FRAME OUTPUT STATION ASSIGNMENTS"] = ["AddAtElmInt", "AddAtPtLoad"],
        ["FRAME LOADS - DISTRIBUTED"] = ["CoordSys", "Type", "DistType"],
        ["AREA LOADS - UNIFORM"] = ["CoordSys"],
        ["LOAD CASE DEFINITIONS"] = ["InitialCond", "DesTypeOpt", "DesignType", "DesActOpt", "DesignAct", "AutoType", "RunCase"],
        ["COMBINATION DEFINITIONS"] = ["AutoDesign", "SteelDesign", "ConcDesign", "AlumDesign", "ColdDesign"],
        ["MATERIAL PROPERTIES 01 - GENERAL"] = ["GUID (SAP2000 24 leaves it empty)"],
        ["MATERIAL PROPERTIES 03A - STEEL DATA"] = ["CoupModType"],
        ["MATERIAL PROPERTIES 03B - CONCRETE DATA"] = ["FAngle", "DAngle", "CoupModType"],
        ["MATERIAL PROPERTIES 03E - REBAR DATA"] = ["CoupModType"],
        ["MATERIAL PROPERTIES 03F - TENDON DATA"] = ["CoupModType"],
        ["MATERIAL PROPERTIES 03J - COUPLED NONLINEAR VON MISES DATA"] = ["LinIsoHard", "LinKinHard", "NLIsoSaHard"],
        ["FRAME SECTION PROPERTIES 01 - GENERAL"] = ["I23", "CGOffset3", "CGOffset2", "EccV2", "EccV3", "FilletRadius", "GUID (SAP2000 24 leaves it empty)"],
        ["FRAME SECTION PROPERTIES 02 - CONCRETE COLUMN"] = ["ReinfType"],
        ["FRAME SECTION PROPERTIES 13 - TIME DEPENDENT"] = ["AutoSFSize"],
        ["AREA SECTION PROPERTIES"] = ["AreaType", "DrillDOF", "GUID (SAP2000 24 leaves it empty)"],
        ["AREA SECTION PROPERTY - TIME DEPENDENT"] = ["AutoSFSize"],
        ["SOLID PROPERTY DEFINITIONS"] = ["GUID (SAP2000 24 leaves it empty)"],
        ["GROUPS 1 - DEFINITIONS"] = ["Selection", "SectionCut", "Steel", "Concrete", "Aluminum", "ColdFormed", "Stage", "Bridge", "AutoSeismic", "AutoWind", "SelDesSteel", "SelDesAlum", "SelDesCold", "MassWeight"],
        ["AUTO WAVE 3 - WAVE CHARACTERISTICS - GENERAL"] = ["WaveType", "KinFactor", "WaveTheory"],
        ["CASE - MODAL 1 - GENERAL"] = ["ModeType", "MinNumModes", "EigenShift", "EigenCutoff", "AutoShift"],
    };

    /// <summary>Tables of SAP2000's export this version does not write at all yet: design settings, preferences,
    /// colours and per-object design defaults kept in records whose bytes are not read field by field yet.</summary>
    public static readonly IReadOnlyList<string> TablesNotWritten =
    [
        "ANALYSIS OPTIONS", "AREA DESIGN PROCEDURES", "AREA SECTION PROPERTY DESIGN PARAMETERS", "AUTO COMBINATION OPTION DATA 01 - GENERAL",
        "AUTO COMBINATION OPTION DATA 02 - USER DATA", "DATABASE FORMAT TYPES", "FRAME AUTO MESH ASSIGNMENTS",
        "FRAME DESIGN PROCEDURES", "FRAME LOAD TRANSFER OPTIONS", "FUNCTION - PLOT FUNCTIONS", "OPTIONS - COLORS - DISPLAY", "OPTIONS - COLORS - OUTPUT",
        "OVERWRITES - CONCRETE DESIGN - ACI 318-19", "PREFERENCES - ALUMINUM DESIGN - AA 2015", "PREFERENCES - COLD FORMED DESIGN - AISI-16",
        "PREFERENCES - CONCRETE DESIGN - ACI 318-19", "PREFERENCES - CONCRETE SHELL DESIGN - EUROCODE 2-2004",
        "PREFERENCES - STEEL DESIGN - AISC 360-16",
    ];

    /// <summary>The model in the file, as SAP2000's text file of it gives it.</summary>
    public static StructuralModel Read(ProgramFile file, string title = "Model") => S2kReader.Read(S2k(file).Text, title).Model;

    /// <summary>The file's model as SAP2000's table text.</summary>
    public static Result S2k(ProgramFile file)
    {
        if (!file.Program.Equals("SAP2000", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"This is a {file.Program} file, not a SAP2000 one.");
        // SAP2000 files up to 26 have no section table: the model data after the three header texts (51 bytes) is
        // one section. A file with a section table is not learnt yet.
        if (file.Sections is not null)
            throw new InvalidDataException($"A SAP2000 file with a section table (format {file.Version2}) is not read yet; files saved by SAP2000 up to 26 are.");
        var reader = new RecordReader(file.Data, RecordLayouts.Shipped(file.Program), RecordCoverage.FormatVersion(file));
        return S2k(reader.ReadSection(1, 51, file.Data.Length), file.Program, file.Version);
    }

    /// <summary>The table text of a model section already read by the SAP2000 layouts.</summary>
    public static Result S2k(Value model, string program, string version) => new Writer(model, program, version).Write();

    /// <summary>The words SAP2000 writes for a colour, for the colours an export has shown (Windows colour numbers:
    /// red in the low byte). A colour not here is left out, with a note.</summary>
    internal static readonly Dictionary<long, string> Colors = new()
    {
        [255] = "Red", [65280] = "Green", [16711680] = "Blue", [65535] = "Yellow", [16776960] = "Cyan", [16711935] = "Magenta", [8421504] = "Gray8Dark",
    };

    /// <summary>The units a file's values are in (ProjectStartUp's first number), as PROGRAM CONTROL writes them.</summary>
    internal static readonly Dictionary<long, string> Units = new() { [12] = "Tonf, m, C" };

    sealed class Writer(Value model, string program, string version)
    {
        sealed class Table(string name)
        {
            public string Name { get; } = name;
            public List<List<(string Key, string Value, string From)>> Rows { get; } = [];
        }

        readonly Dictionary<string, Table> tables = new(StringComparer.Ordinal);
        readonly List<string> notes = [];
        List<Value> points = [], frames = [], areas = [], materials = [], sections = [], rebars = [], shells = [], patterns = [], cases = [];

        List<(string Key, string Value, string From)> Row(string table)
        {
            if (!tables.TryGetValue(table, out var t)) tables[table] = t = new Table(table);
            var row = new List<(string, string, string)>();
            t.Rows.Add(row);
            return row;
        }

        static List<Value> List(Value record, string name) => record.Field(name)?.Items ?? [];
        static List<Value> Items(Value v) => v.Items ?? [];
        static Value At(Value record, int n) => record.Items![n];
        static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
        static string Yes(long v) => v != 0 ? "Yes" : "No";

        /// <summary>The name of the n-th (1-based) record of a list, or null (with a note) when there is none.</summary>
        string? Name(List<Value> list, long n, string what)
        {
            if (n >= 1 && n <= list.Count && list[(int)n - 1].Field("Name") is { } name) return name.Text;
            notes.Add($"{what} {n} is not in the file's list; left out.");
            return null;
        }

        /// <summary>The word for a code the export has shown, or null (with a note) for one not learnt yet.</summary>
        string? Word(string what, long code, params (long Code, string Word)[] known)
        {
            foreach (var (c, w) in known) if (c == code) return w;
            notes.Add($"{what} code {code} is not learnt yet; left out.");
            return null;
        }

        string? Color(string what, long code) => Colors.TryGetValue(code, out var word) ? word : Word(what + " colour", code);

        static void Add(List<(string, string, string)> row, string key, string? value, string from)
        {
            if (value is not null) row.Add((key, value, from));
        }

        public Result Write()
        {
            points = List(model, "Points");
            frames = List(model, "Frames");
            areas = List(model, "Areas");
            materials = List(model, "Materials");
            sections = List(model, "FrameSections");
            rebars = List(model, "RebarSizes");
            shells = List(model, "ShellSections");
            patterns = List(model, "LoadPatterns");
            cases = List(model, "LoadCases");

            ProgramControl();
            ActiveDegrees();
            ProjectInformation();
            CoordinateSystems();
            Materials();
            RebarSizes();
            FrameSections();
            AreaSections();
            Solids();
            Joints();
            Frames();
            Areas();
            Patterns();
            Cases();
            Combinations();
            MassSource();
            FrameLoads();
            AreaLoads();
            Functions();
            Groups();
            Waves();
            Dimensions();

            var text = new StringBuilder();
            var sources = new List<Source>();
            text.Append("File written by CSI ProMax from ").Append(program).Append(' ').Append(version).Append(" model file\r\n\r\n");
            foreach (var t in tables.Values.OrderBy(t => t.Name, StringComparer.Ordinal))
            {
                text.Append(CsiTableText.Table(t.Name, t.Rows.Select(r => (IReadOnlyList<(string, string)>)r.Select(c => (c.Key, c.Value)).ToList())));
                for (var i = 0; i < t.Rows.Count; i++)
                    foreach (var (key, _, from) in t.Rows[i]) sources.Add(new Source(t.Name, i, key, from));
            }
            text.Append("END TABLE DATA\r\n");
            return new Result(text.ToString(), sources, notes.Distinct().ToList());
        }

        // ---- the program, units and settings ----

        void ProgramControl()
        {
            var row = Row("PROGRAM CONTROL");
            Add(row, "ProgramName", program, "header");
            Add(row, "Version", version, "header");
            if (model.Field("StartUp") is { Items: not null } start)
                Add(row, "CurrUnits", Units.TryGetValue(At(start, 0).Number, out var u) ? u : Word("Units", At(start, 0).Number), "StartUp.0");
            foreach (var (key, record) in new[] { ("SteelCode", "SteelPreferences"), ("ConcCode", "ConcretePreferences"), ("AlumCode", "AluminumPreferences"), ("ColdCode", "ColdFormedPreferences"), ("ConcSCode", "ConcreteShellPreferences") })
                if (model.Field(record)?.Field("Code") is { } code) Add(row, key, code.Text, record + ".Code");
        }

        void ActiveDegrees()
        {
            if (model.Field("RunOptions") is not { Items: not null } run) return;
            var dof = List(run, "ActiveDOF");
            if (dof.Count != 6) { notes.Add("The active degrees of freedom are not six numbers; left out."); return; }
            var row = Row("ACTIVE DEGREES OF FREEDOM");
            string[] keys = ["UX", "UY", "UZ", "RX", "RY", "RZ"];
            for (var i = 0; i < 6; i++) Add(row, keys[i], Yes(dof[i].Number), $"RunOptions.ActiveDOF[{i}]");
        }

        /// <summary>The thirteen items SAP2000's export lists, in its order. Only the company name's place is proven;
        /// the other items are written (with no data) only when every other text of the record is empty.</summary>
        static readonly string[] ProjectItems = ["Company Name", "Client Name", "Project Name", "Project Number", "Model Name", "Model Description",
            "Revision Number", "Frame Type", "Engineer", "Checker", "Supervisor", "Issue Code", "Design Code"];

        void ProjectInformation()
        {
            if (model.Field("ProjectInfo") is not { Items.Count: > 0 } info) return;
            var texts = Items(info);
            var row = Row("PROJECT INFORMATION");
            Add(row, "Item", ProjectItems[0], "fixed");
            if (texts[0].Text.Length > 0) Add(row, "Data", texts[0].Text, "ProjectInfo.CompanyName");
            if (texts.Skip(1).Any(t => t.Text.Length > 0)) { notes.Add("The project information has items other than the company name; their places are not learnt yet, so they are left out."); return; }
            foreach (var item in ProjectItems.Skip(1)) Add(Row("PROJECT INFORMATION"), "Item", item, "fixed (ProjectInfo.1-16 empty)");
        }

        void CoordinateSystems()
        {
            var all = List(model, "CoordSystems");
            for (var c = 0; c < all.Count; c++)
            {
                var cs = all[c];
                var name = cs.Field("Name")!.Text;
                var from = $"CoordSystems[{c}]";
                var row = Row("COORDINATE SYSTEMS");
                Add(row, "Name", name, from + ".Name");
                foreach (var f in new[] { "X", "Y", "Z", "AboutZ", "AboutY", "AboutX" }) Add(row, f, N(cs.Field(f)!.Double), $"{from}.{f}");
                foreach (var (axis, list) in new[] { ("X", "XGrids"), ("Y", "YGrids"), ("Z", "ZGrids") })
                {
                    var guides = List(cs, list);
                    for (var g = 0; g < guides.Count; g++)
                    {
                        var guide = guides[g];
                        if (guide.Class is null) continue; // a model with no grid lines keeps one empty place in each list (SAP2000 26 sample), and its export has no row for it
                        var at = $"{from}.{list}[{g}]";
                        var r = Row("GRID LINES");
                        Add(r, "CoordSys", name, from + ".Name");
                        Add(r, "AxisDir", axis, from + "." + list);
                        if (guide.Field("GridID")!.Text is { Length: > 0 } id) Add(r, "GridID", id, at + ".GridID"); // a grid line with no label has no GridID in the export (SAP2000 26 sample)
                        Add(r, "XRYZCoord", N(guide.Field("Coordinate")!.Double), at + ".Coordinate");
                        Add(r, "LineColor", Color("Grid line", guide.Field("Color")!.Number), at + ".Color");
                    }
                }
            }
        }

        // ---- materials ----

        void Materials()
        {
            for (var i = 0; i < materials.Count; i++)
            {
                var m = materials[i];
                var from = $"Materials[{i}]";
                var name = m.Field("Name")!.Text;
                var type = m.Field("Type")!.Number;
                var typeWord = Word($"Material {name} type", type, (1, "Steel"), (2, "Concrete"), (6, "Rebar"), (7, "Tendon"));
                var sym = m.Field("SymType")!.Number;
                var row = Row("MATERIAL PROPERTIES 01 - GENERAL");
                Add(row, "Material", name, from + ".Name");
                Add(row, "Type", typeWord, from + ".Type");
                if (m.Field("Grade")!.Text is { Length: > 0 } grade) Add(row, "Grade", grade, from + ".Grade"); // no Grade in the export when it is empty
                Add(row, "SymType", Word($"Material {name} symmetry", sym, (0, "Isotropic"), (3, "Uniaxial")), from + ".SymType");
                Add(row, "TempDepend", Yes(m.Field("TempDepend")!.Number), from + ".TempDepend");
                Add(row, "Color", Color($"Material {name}", m.Field("Color")!.Number), from + ".Color");
                if (m.Field("Guid")!.Text is { Length: > 0 } guid) Add(row, "GUID", guid, from + ".Guid");
                if (m.Field("Notes")!.Text is { Length: > 0 } note) Add(row, "Notes", note, from + ".Notes");

                // One temperature only: a temperature-dependent material is not learnt yet.
                var temps = List(m, "Temperatures");
                if (temps.Count != 1) { notes.Add($"Material {name} has {temps.Count} temperatures; its mechanical properties are left out."); continue; }
                var t = temps[0];
                var at = from + ".Temperatures[0]";
                var mech = Row("MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES");
                Add(mech, "Material", name, from + ".Name");
                Add(mech, "UnitWeight", N(t.Field("UnitWeight")!.Double), at + ".UnitWeight");
                Add(mech, "UnitMass", N(t.Field("UnitMass")!.Double), at + ".UnitMass");
                Add(mech, "E1", N(List(t, "E")[0].Double), at + ".E[0]");
                if (sym == 0)
                {
                    // An isotropic material's shear modulus is shown from E and U, not the one kept in the file: a
                    // material whose E was changed keeps its old G there (C40 on the SAP2000 26.3 sample, 2026-12-04).
                    var e = List(t, "E")[0].Double;
                    var u = List(t, "U")[0].Double;
                    Add(mech, "G12", N(e / (2 * (1 + u))), $"{at}.E[0] / (2 (1 + {at}.U[0]))");
                    Add(mech, "U12", N(List(t, "U")[0].Double), at + ".U[0]");
                }
                Add(mech, "A1", N(List(t, "A")[0].Double), at + ".A[0]");

                Value? acceptance = null;
                var accFrom = "";
                switch (type)
                {
                    case 1:
                    {
                        var s = m.Field("Steel")!;
                        var sf = from + ".Steel";
                        var r = Row("MATERIAL PROPERTIES 03A - STEEL DATA");
                        Add(r, "Material", name, from + ".Name");
                        foreach (var (k, f) in new[] { ("Fy", "Fy"), ("Fu", "Fu"), ("EffFy", "EffFy"), ("EffFu", "EffFu") }) Add(r, k, N(s.Field(f)!.Double), $"{sf}.{f}");
                        Add(r, "SSCurveOpt", Word("Steel stress-strain curve", s.Field("SSCurveOpt")!.Number, (1, "Simple")), sf + ".SSCurveOpt");
                        Add(r, "SSHysType", Word("Hysteresis", s.Field("SSHysType")!.Number, (1, "Kinematic")), sf + ".SSHysType");
                        foreach (var (k, f) in new[] { ("SHard", "StrainHardening"), ("SMax", "StrainMax"), ("SRup", "StrainRupture"), ("FinalSlope", "FinalSlope") }) Add(r, k, N(s.Field(f)!.Double), $"{sf}.{f}");
                        acceptance = s.Field("Acceptance"); accFrom = sf + ".Acceptance";
                        break;
                    }
                    case 2:
                    {
                        var c = m.Field("Concrete")!;
                        var cf = from + ".Concrete";
                        var r = Row("MATERIAL PROPERTIES 03B - CONCRETE DATA");
                        Add(r, "Material", name, from + ".Name");
                        Add(r, "Fc", N(c.Field("Fc")!.Double), cf + ".Fc");
                        Add(r, "eFc", N(c.Field("EffFc")!.Double), cf + ".EffFc");
                        Add(r, "LtWtConc", Yes(c.Field("Lightweight")!.Number), cf + ".Lightweight");
                        Add(r, "SSCurveOpt", Word("Concrete stress-strain curve", c.Field("SSCurveOpt")!.Number, (2, "Mander")), cf + ".SSCurveOpt");
                        Add(r, "SSHysType", Word("Hysteresis", c.Field("SSHysType")!.Number, (2, "Takeda")), cf + ".SSHysType");
                        Add(r, "SFc", N(c.Field("StrainAtFc")!.Double), cf + ".StrainAtFc");
                        Add(r, "SCap", N(c.Field("UltimateStrain")!.Double), cf + ".UltimateStrain");
                        Add(r, "FinalSlope", N(c.Field("FinalSlope")!.Double), cf + ".FinalSlope");
                        // The concrete record has two acceptance criteria: the first is empty, the second is the one
                        // the export gives (its 41st field).
                        acceptance = At(c, 41); accFrom = cf + ".41";
                        break;
                    }
                    case 6:
                    {
                        var s = m.Field("Rebar")!;
                        var sf = from + ".Rebar";
                        var r = Row("MATERIAL PROPERTIES 03E - REBAR DATA");
                        Add(r, "Material", name, from + ".Name");
                        foreach (var (k, f) in new[] { ("Fy", "Fy"), ("Fu", "Fu"), ("EffFy", "EffFy"), ("EffFu", "EffFu") }) Add(r, k, N(s.Field(f)!.Double), $"{sf}.{f}");
                        Add(r, "SSCurveOpt", Word("Rebar stress-strain curve", s.Field("SSCurveOpt")!.Number, (1, "Simple")), sf + ".SSCurveOpt");
                        Add(r, "SSHysType", Word("Hysteresis", s.Field("SSHysType")!.Number, (1, "Kinematic")), sf + ".SSHysType");
                        Add(r, "SHard", N(s.Field("StrainHardening")!.Double), sf + ".StrainHardening");
                        Add(r, "SCap", N(s.Field("StrainCap")!.Double), sf + ".StrainCap");
                        Add(r, "FinalSlope", N(s.Field("FinalSlope")!.Double), sf + ".FinalSlope");
                        Add(r, "UseCTDef", Yes(s.Field("UseCaltransDef")!.Number), sf + ".UseCaltransDef");
                        acceptance = s.Field("Acceptance"); accFrom = sf + ".Acceptance";
                        break;
                    }
                    case 7:
                    {
                        var s = m.Field("Tendon")!;
                        var sf = from + ".Tendon";
                        var r = Row("MATERIAL PROPERTIES 03F - TENDON DATA");
                        Add(r, "Material", name, from + ".Name");
                        Add(r, "Fy", N(s.Field("Fy")!.Double), sf + ".Fy");
                        Add(r, "Fu", N(s.Field("Fu")!.Double), sf + ".Fu");
                        Add(r, "SSCurveOpt", Word("Tendon stress-strain curve", s.Field("SSCurveOpt")!.Number, (2, "270 ksi")), sf + ".SSCurveOpt");
                        Add(r, "SSHysType", Word("Hysteresis", s.Field("SSHysType")!.Number, (1, "Kinematic")), sf + ".SSHysType");
                        Add(r, "FinalSlope", N(s.Field("FinalSlope")!.Double), sf + ".FinalSlope");
                        acceptance = s.Field("Acceptance"); accFrom = sf + ".Acceptance";
                        break;
                    }
                }

                // Coupled von Mises: the yield stress (the material record's 33rd field, 0-based); the export lists it for steel,
                // rebar and tendon, not for concrete.
                if (type is 1 or 6 or 7)
                {
                    var r = Row("MATERIAL PROPERTIES 03J - COUPLED NONLINEAR VON MISES DATA");
                    Add(r, "Material", name, from + ".Name");
                    Add(r, "YieldStress", N(m.Field("YieldStress")!.Double), from + ".YieldStress");
                }

                if (m.Field("Damping") is { Items: not null } damping)
                {
                    var r = Row("MATERIAL PROPERTIES 06 - DAMPING PARAMETERS");
                    Add(r, "Material", name, from + ".Name");
                    foreach (var (k, f) in new[] { ("ModalRatio", "ModalRatio"), ("VisMass", "ViscousMass"), ("VisStiff", "ViscousStiff"), ("HysMass", "HystereticMass"), ("HysStiff", "HystereticStiff") })
                        Add(r, k, N(damping.Field(f)!.Double), $"{from}.Damping.{f}");
                }

                if (acceptance is { Items: not null })
                {
                    var r = Row("MATERIAL PROPERTIES 09 - ACCEPTANCE CRITERIA");
                    Add(r, "Material", name, from + ".Name");
                    foreach (var (k, f) in new[] { ("IOTens", "IOTension"), ("LSTens", "LSTension"), ("CPTens", "CPTension"), ("IOComp", "IOCompression"), ("LSComp", "LSCompression"), ("CPComp", "CPCompression") })
                        Add(r, k, N(acceptance.Field(f)!.Double), $"{accFrom}.{f}");
                    // Ignore tension is a concrete setting: the export gives it for concrete only, and only when on
                    // (a tendon's record holds a 1 there that the export does not show).
                    if (type == 2)
                    {
                        if (acceptance.Field("IgnoreTension")!.Number != 0) Add(r, "IgnoreTens", "Yes", accFrom + ".IgnoreTension");
                        else notes.Add($"Concrete {name} does not ignore tension; how the export says so is not learnt yet, so it is left out.");
                    }
                }
            }
        }

        void RebarSizes()
        {
            for (var i = 0; i < rebars.Count; i++)
            {
                var r = Row("REBAR SIZES");
                var b = rebars[i];
                Add(r, "RebarID", b.Field("Name")!.Text, $"RebarSizes[{i}].Name");
                Add(r, "Area", N(b.Field("Area")!.Double), $"RebarSizes[{i}].Area");
                Add(r, "Diameter", N(b.Field("Diameter")!.Double), $"RebarSizes[{i}].Diameter");
            }
        }

        // ---- frame, area and solid properties ----

        void FrameSections()
        {
            string[] modifiers = ["AMod", "A2Mod", "A3Mod", "JMod", "I2Mod", "I3Mod", "MMod", "WMod"];
            for (var i = 0; i < sections.Count; i++)
            {
                var s = sections[i];
                var from = $"FrameSections[{i}]";
                var name = s.Field("Name")!.Text;
                var shape = s.Field("Shape")!.Number;
                var row = Row("FRAME SECTION PROPERTIES 01 - GENERAL");
                Add(row, "SectionName", name, from + ".Name");
                Add(row, "Material", Name(materials, s.Field("Material")!.Number, $"Section {name}'s material"), from + ".Material -> Materials");
                Add(row, "Shape", Word($"Section {name} shape", shape, (1, "I/Wide Flange"), (7, "Pipe"), (8, "Rectangular"), (9, "Circle")), from + ".Shape");
                // The dimensions each shape's row gives, as the export writes them.
                string[] dims = shape switch
                {
                    1 => ["T3", "T2", "Tf", "Tw", "T2b", "Tfb"],
                    7 => ["T3", "Tw"],
                    8 => ["T3", "T2"],
                    9 => ["T3"],
                    _ => [],
                };
                foreach (var d in dims) Add(row, d.ToLowerInvariant(), N(s.Field(d)!.Double), $"{from}.{d}");
                foreach (var (k, f) in new[] { ("Area", "Area"), ("TorsConst", "J"), ("I33", "I33"), ("I22", "I22"), ("AS2", "As2"), ("AS3", "As3"), ("S33Top", "S33Top"), ("S33Bot", "S33Bot"),
                    ("S22Left", "S22Left"), ("S22Right", "S22Right"), ("Z33", "Z33"), ("Z22", "Z22"), ("R33", "R33"), ("R22", "R22"), ("Cw", "Cw") })
                    Add(row, k, N(s.Field(f)!.Double), $"{from}.{f}");
                Add(row, "Color", Color($"Section {name}", s.Field("Color")!.Number), from + ".Color");
                var file = s.Field("LibraryFile")!.Text;
                Add(row, "FromFile", file.Length > 0 ? "Yes" : "No", from + ".LibraryFile");
                if (file.Length > 0)
                {
                    Add(row, "SectInFile", s.Field("FileSection")!.Text, from + ".FileSection");
                    Add(row, "FileName", file, from + ".LibraryFile");
                }
                var mods = List(s, "Modifiers");
                for (var k = 0; k < modifiers.Length && k < mods.Count; k++) Add(row, modifiers[k], N(mods[k].Double), $"{from}.Modifiers[{k}]");
                if (s.Field("Notes")!.Text is { Length: > 0 } note) Add(row, "Notes", note, from + ".Notes");

                if (s.Field("Concrete") is { Items: not null } c)
                {
                    var cf = from + ".Concrete";
                    var circular = c.Field("ReinfConfig")!.Number == 2;
                    var r = Row("FRAME SECTION PROPERTIES 02 - CONCRETE COLUMN");
                    Add(r, "SectionName", name, from + ".Name");
                    Add(r, "RebarMatL", Name(materials, c.Field("RebarMatL")!.Number, $"Section {name}'s rebar material"), cf + ".RebarMatL -> Materials");
                    Add(r, "RebarMatC", Name(materials, c.Field("RebarMatC")!.Number, $"Section {name}'s rebar material"), cf + ".RebarMatC -> Materials");
                    Add(r, "ReinfConfig", Word($"Section {name} reinforcement", c.Field("ReinfConfig")!.Number, (1, "Rectangular"), (2, "Circular")), cf + ".ReinfConfig");
                    Add(r, "LatReinf", Word($"Section {name} lateral reinforcement", c.Field("LateralReinf")!.Number, (1, "Ties")), cf + ".LateralReinf");
                    Add(r, "Cover", N(c.Field("Cover")!.Double), cf + ".Cover");
                    if (circular) Add(r, "NumBarsCirc", c.Field("NumBarsCirc")!.Number.ToString(CultureInfo.InvariantCulture), cf + ".NumBarsCirc");
                    else
                    {
                        Add(r, "NumBars3Dir", c.Field("NumBars3Dir")!.Number.ToString(CultureInfo.InvariantCulture), cf + ".NumBars3Dir");
                        Add(r, "NumBars2Dir", c.Field("NumBars2Dir")!.Number.ToString(CultureInfo.InvariantCulture), cf + ".NumBars2Dir");
                    }
                    Add(r, "BarSizeL", Name(rebars, c.Field("BarSizeL")!.Number, $"Section {name}'s bar size"), cf + ".BarSizeL -> RebarSizes");
                    Add(r, "BarSizeC", Name(rebars, c.Field("BarSizeC")!.Number, $"Section {name}'s bar size"), cf + ".BarSizeC -> RebarSizes");
                    Add(r, "SpacingC", N(c.Field("SpacingC")!.Double), cf + ".SpacingC");
                    if (!circular)
                    {
                        Add(r, "NumCBars2", c.Field("NumCBars2")!.Number.ToString(CultureInfo.InvariantCulture), cf + ".NumCBars2");
                        Add(r, "NumCBars3", c.Field("NumCBars3")!.Number.ToString(CultureInfo.InvariantCulture), cf + ".NumCBars3");
                    }
                }

                if (s.Field("TimeDependent") is { Items: not null } td)
                {
                    var r = Row("FRAME SECTION PROPERTIES 13 - TIME DEPENDENT");
                    Add(r, "SectionName", name, from + ".Name");
                    Add(r, "TypeSize", Word("Time-dependent size", td.Field("TypeSize")!.Number, (0, "Auto")), from + ".TimeDependent.TypeSize");
                }
            }
        }

        void AreaSections()
        {
            string[] modifiers = ["F11Mod", "F22Mod", "F12Mod", "M11Mod", "M22Mod", "M12Mod", "V13Mod", "V23Mod", "MMod", "WMod"];
            for (var i = 0; i < shells.Count; i++)
            {
                var s = shells[i];
                var from = $"ShellSections[{i}]";
                var name = s.Field("Name")!.Text;
                var row = Row("AREA SECTION PROPERTIES");
                Add(row, "Section", name, from + ".Name");
                Add(row, "Material", Name(materials, s.Field("Material")!.Number, $"Area section {name}'s material"), from + ".Material -> Materials");
                Add(row, "MatAngle", N(s.Field("MatAngle")!.Double), from + ".MatAngle");
                Add(row, "Type", Word($"Area section {name} type", s.Field("Type")!.Number, (4, "Shell-Thin")), from + ".Type");
                Add(row, "Thickness", N(s.Field("Thickness")!.Double), from + ".Thickness");
                Add(row, "BendThick", N(s.Field("BendThick")!.Double), from + ".BendThick");
                Add(row, "Color", Color($"Area section {name}", s.Field("Color")!.Number), from + ".Color");
                var mods = List(s, "Modifiers");
                for (var k = 0; k < modifiers.Length && k < mods.Count; k++) Add(row, modifiers[k], N(mods[k].Double), $"{from}.Modifiers[{k}]");
                if (s.Field("Notes")!.Text is { Length: > 0 } note) Add(row, "Notes", note, from + ".Notes");
                if (s.Field("TimeDependent") is { Items: not null } td)
                {
                    var r = Row("AREA SECTION PROPERTY - TIME DEPENDENT");
                    Add(r, "Section", name, from + ".Name");
                    Add(r, "TypeSize", Word("Time-dependent size", td.Field("TypeSize")!.Number, (0, "Auto")), from + ".TimeDependent.TypeSize");
                }
            }
        }

        void Solids()
        {
            var solids = List(model, "SolidProperties");
            for (var i = 0; i < solids.Count; i++)
            {
                var s = solids[i];
                var from = $"SolidProperties[{i}]";
                var name = s.Field("Name")!.Text;
                var row = Row("SOLID PROPERTY DEFINITIONS");
                Add(row, "SolidProp", name, from + ".Name");
                Add(row, "Material", Name(materials, s.Field("Material")!.Number, $"Solid property {name}'s material"), from + ".Material -> Materials");
                var angles = List(s, "MaterialAngles");
                string[] keys = ["MatAngleA", "MatAngleB", "MatAngleC"];
                for (var k = 0; k < 3 && k < angles.Count; k++) Add(row, keys[k], N(angles[k].Double), $"{from}.MaterialAngles[{k}]");
                Add(row, "InComp", Yes(s.Field("IncompatibleModes")!.Number), from + ".IncompatibleModes");
                Add(row, "Color", Color($"Solid property {name}", s.Field("Color")!.Number), from + ".Color");
            }
        }

        // ---- objects ----

        /// <summary>Joints, frames and areas are named elsewhere in the file by their 1-based place in their list.</summary>
        string? Object(List<Value> list, long n, string what) =>
            n >= 1 && n <= list.Count ? list[(int)n - 1].Field("Name")!.Text : Name([], n, what);

        void Joints()
        {
            for (var i = 0; i < points.Count; i++)
            {
                var p = points[i];
                var from = $"Points[{i}]";
                var row = Row("JOINT COORDINATES");
                Add(row, "Joint", p.Field("Name")!.Text, from + ".Name");
                Add(row, "XorR", N(p.Field("X")!.Double), from + ".X");
                Add(row, "Y", N(p.Field("Y")!.Double), from + ".Y");
                Add(row, "Z", N(p.Field("Z")!.Double), from + ".Z");
                Add(row, "GUID", p.Field("Guid")!.Text, from + ".Guid");
            }
            var restraints = List(model, "Restraints");
            string[] keys = ["U1", "U2", "U3", "R1", "R2", "R3"];
            for (var i = 0; i < restraints.Count; i++)
            {
                var r = restraints[i];
                var from = $"Restraints[{i}]";
                var dofs = List(r, "Restrained");
                var row = Row("JOINT RESTRAINT ASSIGNMENTS");
                Add(row, "Joint", Object(points, r.Field("Point")!.Number, "Restrained joint"), from + ".Point -> Points");
                for (var k = 0; k < 6 && k < dofs.Count; k++) Add(row, keys[k], Yes(dofs[k].Number), $"{from}.Restrained[{k}]");
            }
            var jointPatterns = List(model, "JointPatterns");
            for (var i = 0; i < jointPatterns.Count; i++) Add(Row("JOINT PATTERN DEFINITIONS"), "Pattern", jointPatterns[i].Field("Name")!.Text, $"JointPatterns[{i}].Name");
        }

        void Frames()
        {
            for (var i = 0; i < frames.Count; i++)
            {
                var f = frames[i];
                var from = $"Frames[{i}]";
                var name = f.Field("Name")!.Text;
                var row = Row("CONNECTIVITY - FRAME");
                Add(row, "Frame", name, from + ".Name");
                Add(row, "JointI", Object(points, f.Field("JointI")!.Number, $"Frame {name}'s joint"), from + ".JointI -> Points");
                Add(row, "JointJ", Object(points, f.Field("JointJ")!.Number, $"Frame {name}'s joint"), from + ".JointJ -> Points");
                Add(row, "GUID", f.Field("Guid")!.Text, from + ".Guid");

                var a = Row("FRAME SECTION ASSIGNMENTS");
                Add(a, "Frame", name, from + ".Name");
                Add(a, "AnalSect", Name(sections, f.Field("Section")!.Number, $"Frame {name}'s section"), from + ".Section -> FrameSections");
                // The material overwrite is the material's number, 0 for none (11-extras: C40 on frame 1, "Default" on the rest).
                if (f.Field("MaterialOverwrite") is { } mat)
                    Add(a, "MatProp", mat.Number == 0 ? "Default" : Name(materials, mat.Number, $"Frame {name}'s material overwrite"), from + ".MaterialOverwrite -> Materials");

                var s = Row("FRAME OUTPUT STATION ASSIGNMENTS");
                Add(s, "Frame", name, from + ".Name");
                if (f.Field("UseMaxSpacing")!.Number != 0)
                {
                    Add(s, "StationType", "MaxStaSpcg", from + ".UseMaxSpacing");
                    Add(s, "MaxStaSpcg", N(f.Field("MaxStationSpacing")!.Double), from + ".MaxStationSpacing");
                }
                else
                {
                    Add(s, "StationType", "MinNumSta", from + ".UseMaxSpacing");
                    Add(s, "MinNumSta", f.Field("MinNumStations")!.Number.ToString(CultureInfo.InvariantCulture), from + ".MinNumStations");
                }
            }
        }

        void Areas()
        {
            for (var i = 0; i < areas.Count; i++)
            {
                var a = areas[i];
                var from = $"Areas[{i}]";
                var name = a.Field("Name")!.Text;
                var row = Row("CONNECTIVITY - AREA");
                Add(row, "Area", name, from + ".Name");
                var joints = List(a, "Joints");
                for (var k = 0; k < joints.Count; k++)
                    Add(row, "Joint" + (k + 1).ToString(CultureInfo.InvariantCulture), Object(points, joints[k].Number, $"Area {name}'s joint"), $"{from}.Joints[{k}] -> Points");
                Add(row, "GUID", a.Field("Guid")!.Text, from + ".Guid");

                var s = Row("AREA SECTION ASSIGNMENTS");
                Add(s, "Area", name, from + ".Name");
                Add(s, "Section", Name(shells, a.Field("Section")!.Number, $"Area {name}'s section"), from + ".Section -> ShellSections");
            }
        }

        // ---- loads ----

        void Patterns()
        {
            for (var i = 0; i < patterns.Count; i++)
            {
                var p = patterns[i];
                var from = $"LoadPatterns[{i}]";
                var name = p.Field("Name")!.Text;
                var row = Row("LOAD PATTERN DEFINITIONS");
                Add(row, "LoadPat", name, from + ".Name");
                Add(row, "DesignType", Word($"Load pattern {name} type", p.Field("DesignType")!.Number, (1, "Dead"), (3, "Live"), (8, "Other")), from + ".DesignType");
                Add(row, "SelfWtMult", N(p.Field("SelfWeightMultiplier")!.Double), from + ".SelfWeightMultiplier");
                Add(row, "GUID", p.Field("Guid")!.Text, from + ".Guid");
                if (p.Field("Notes")!.Text is { Length: > 0 } note) Add(row, "Notes", note, from + ".Notes");
            }
        }

        void Cases()
        {
            for (var i = 0; i < cases.Count; i++)
            {
                var c = cases[i];
                var from = $"LoadCases[{i}]";
                var name = c.Field("Name")!.Text;
                var type = c.Field("Type")!.Number;
                var row = Row("LOAD CASE DEFINITIONS");
                Add(row, "Case", name, from + ".Name");
                Add(row, "Type", Word($"Load case {name} type", type, (1, "LinStatic"), (2, "NonStatic"), (3, "LinModal")), from + ".Type");
                Add(row, "GUID", c.Field("Guid")!.Text, from + ".Guid");
                if (c.Field("Notes")!.Text is { Length: > 0 } note) Add(row, "Notes", note, from + ".Notes");
                if (type == 3 && c.Field("SolutionControl") is { Items: [{ Kind: Kind.Raw } control] } && control.Bytes.Length >= 20)
                {
                    // Modal: the solution control's raw bytes start with the most modes (a whole number) and, at
                    // byte 12, the eigenvalue tolerance. The other settings there are not proven yet.
                    var m = Row("CASE - MODAL 1 - GENERAL");
                    Add(m, "Case", name, from + ".Name");
                    Add(m, "MaxNumModes", BitConverter.ToInt32(control.Bytes, 0).ToString(CultureInfo.InvariantCulture), from + ".SolutionControl.0 bytes 0-3");
                    Add(m, "EigenTol", N(BitConverter.ToDouble(control.Bytes, 12)), from + ".SolutionControl.0 bytes 12-19");
                }
                if (type is not (1 or 2)) continue; // a nonlinear static case lists its loads in the same table (SAP2000 26.3 export)
                var loads = List(c, "Loads");
                for (var k = 0; k < loads.Count; k++)
                {
                    var l = loads[k];
                    var lf = $"{from}.Loads[{k}]";
                    var r = Row("CASE - STATIC 1 - LOAD ASSIGNMENTS");
                    Add(r, "Case", name, from + ".Name");
                    var loadType = l.Field("LoadType")!.Number;
                    Add(r, "LoadType", Word($"Load case {name} load type", loadType, (1, "Load pattern")), lf + ".LoadType");
                    if (loadType == 1) Add(r, "LoadName", Name(patterns, l.Field("LoadPattern")!.Number, $"Load case {name}'s pattern"), lf + ".LoadPattern -> LoadPatterns");
                    Add(r, "LoadSF", N(l.Field("ScaleFactor")!.Double), lf + ".ScaleFactor");
                }
            }
        }

        void Combinations()
        {
            var combos = List(model, "Combinations");
            for (var i = 0; i < combos.Count; i++)
            {
                var c = combos[i];
                var from = $"Combinations[{i}]";
                var name = c.Field("Name")!.Text;
                var items = List(c, "Cases");
                for (var k = 0; k < items.Count; k++)
                {
                    var item = items[k];
                    var cf = $"{from}.Cases[{k}]";
                    var row = Row("COMBINATION DEFINITIONS");
                    Add(row, "ComboName", name, from + ".Name");
                    if (k == 0) Add(row, "ComboType", Word($"Combination {name} type", c.Field("Type")!.Number, (0, "Linear Add")), from + ".Type");
                    // A combination's item is a load case (its first number 0, as every item compared has it).
                    Add(row, "CaseName", At(item, 0).Number == 0 ? Name(cases, item.Field("Case")!.Number, $"Combination {name}'s case") : Word($"Combination {name} item kind", At(item, 0).Number), cf + ".Case -> LoadCases");
                    Add(row, "ScaleFactor", N(item.Field("ScaleFactor")!.Double), cf + ".ScaleFactor");
                    if (k == 0)
                    {
                        Add(row, "GUID", c.Field("Guid")!.Text, from + ".Guid");
                        if (c.Field("Notes")!.Text is { Length: > 0 } note) Add(row, "Notes", note, from + ".Notes");
                    }
                }
            }
        }

        void MassSource()
        {
            var all = List(model, "MassSources");
            for (var i = 0; i < all.Count; i++)
            {
                var from = $"MassSources[{i}]";
                var name = all[i].Field("Name")!.Text;
                var row = Row("MASS SOURCE");
                Add(row, "MassSource", name, from + ".Name");
                foreach (var f in new[] { "Elements", "Masses", "Loads" }) Add(row, f, Yes(all[i].Field(f)!.Number), $"{from}.{f}");
                Add(row, "IsDefault", Yes(all[i].Field("IsDefault")!.Number), from + ".IsDefault");
                // A mass source from loads: the first pattern on the same row, each other one on a row of its own with the
                // name (SAP2000 26.3 export, Ahmed 2026-12-04).
                var loads = List(all[i], "LoadPatterns");
                var factors = List(all[i], "ScaleFactors");
                for (var k = 0; k < loads.Count; k++)
                {
                    var r = k == 0 ? row : Row("MASS SOURCE");
                    if (k > 0) Add(r, "MassSource", name, from + ".Name");
                    Add(r, "LoadPat", Name(patterns, loads[k].Number, $"Mass source {name}'s pattern"), $"{from}.LoadPatterns[{k}] -> LoadPatterns");
                    Add(r, "Multiplier", N(factors[k].Double), $"{from}.ScaleFactors[{k}]");
                }
            }
        }

        static readonly (long, string)[] Directions = [(4, "X"), (5, "Y"), (10, "Gravity")];

        void FrameLoads()
        {
            var loads = List(model, "FrameDistributedLoads");
            for (var i = 0; i < loads.Count; i++)
            {
                var l = loads[i];
                var from = $"FrameDistributedLoads[{i}]";
                var n = l.Field("Frame")!.Number;
                var row = Row("FRAME LOADS - DISTRIBUTED");
                Add(row, "Frame", Object(frames, n, "Loaded frame"), from + ".Frame -> Frames");
                Add(row, "LoadPat", Name(patterns, l.Field("LoadPattern")!.Number, "A frame load's pattern"), from + ".LoadPattern -> LoadPatterns");
                Add(row, "Dir", Word("Frame load direction", l.Field("Direction")!.Number, Directions), from + ".Direction");
                double a = l.Field("RelDistA")!.Double, b = l.Field("RelDistB")!.Double;
                Add(row, "RelDistA", N(a), from + ".RelDistA");
                Add(row, "RelDistB", N(b), from + ".RelDistB");
                // The absolute distances are the relative ones times the frame's length, from its joints.
                if (Length(n) is { } length)
                {
                    Add(row, "AbsDistA", N(a * length), from + ".RelDistA x length");
                    Add(row, "AbsDistB", N(b * length), from + ".RelDistB x length");
                }
                Add(row, "FOverLA", N(l.Field("ValueA")!.Double), from + ".ValueA");
                Add(row, "FOverLB", N(l.Field("ValueB")!.Double), from + ".ValueB");
                Add(row, "GUID", l.Field("Guid")!.Text, from + ".Guid");
            }
        }

        double? Length(long frame)
        {
            if (frame < 1 || frame > frames.Count) return null;
            var f = frames[(int)frame - 1];
            long i = f.Field("JointI")!.Number, j = f.Field("JointJ")!.Number;
            if (i < 1 || i > points.Count || j < 1 || j > points.Count) return null;
            Value a = points[(int)i - 1], b = points[(int)j - 1];
            double dx = b.Field("X")!.Double - a.Field("X")!.Double, dy = b.Field("Y")!.Double - a.Field("Y")!.Double, dz = b.Field("Z")!.Double - a.Field("Z")!.Double;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        void AreaLoads()
        {
            var loads = List(model, "AreaUniformLoads");
            for (var i = 0; i < loads.Count; i++)
            {
                var l = loads[i];
                var from = $"AreaUniformLoads[{i}]";
                var row = Row("AREA LOADS - UNIFORM");
                Add(row, "Area", Object(areas, l.Field("Area")!.Number, "Loaded area"), from + ".Area -> Areas");
                Add(row, "LoadPat", Name(patterns, l.Field("LoadPattern")!.Number, "An area load's pattern"), from + ".LoadPattern -> LoadPatterns");
                Add(row, "Dir", Word("Area load direction", l.Field("Direction")!.Number, Directions), from + ".Direction");
                Add(row, "UnifLoad", N(l.Field("Value")!.Double), from + ".Value");
            }
        }

        // ---- functions, groups, waves ----

        void Functions()
        {
            var functions = List(model, "Functions");
            var values = List(model, "TimeVaryings");
            for (var i = 0; i < functions.Count; i++)
            {
                var f = functions[i];
                var from = $"Functions[{i}]";
                var name = f.Field("Name")!.Text;
                var type = f.Field("Type")!.Number;
                (string Table, string X, string Y)? kind = type switch
                {
                    1 => ("FUNCTION - RESPONSE SPECTRUM - USER", "Period", "Accel"),
                    2 => ("FUNCTION - TIME HISTORY - USER", "Time", "Value"),
                    3 => ("FUNCTION - POWER SPECTRAL DENSITY - USER", "Frequency", "Value"),
                    4 => ("FUNCTION - STEADY STATE - USER", "Frequency", "Value"),
                    _ => null,
                };
                if (kind is not { } k) { notes.Add($"Function {name} is of type {type}, which the export has no table for; left out."); continue; }
                var first = true;
                for (var v = 0; v < values.Count; v++)
                {
                    if (values[v].Field("Function")!.Number != i + 1) continue;
                    var vf = $"TimeVaryings[{v}]";
                    var row = Row(k.Table);
                    Add(row, "Name", name, from + ".Name");
                    Add(row, k.X, N(values[v].Field("X")!.Double), vf + ".X");
                    Add(row, k.Y, N(values[v].Field("Value")!.Double), vf + ".Value");
                    if (first && type == 1) Add(row, "FuncDamp", N(f.Field("DampingRatio")!.Double), from + ".DampingRatio");
                    first = false;
                }
            }
        }

        void Groups()
        {
            var groups = List(model, "Groups");
            for (var i = 0; i < groups.Count; i++)
            {
                var g = groups[i];
                var from = $"Groups[{i}]";
                var name = g.Field("Name")!.Text;
                var row = Row("GROUPS 1 - DEFINITIONS");
                Add(row, "GroupName", name, from + ".Name");
                Add(row, "Color", Color($"Group {name}", g.Field("Color")!.Number), from + ".Color");
                // Ten (count, list) pairs from field 18 on, one per kind of object: the second holds joints, the
                // third frames (by their 1-based place in their lists). The others are not learnt yet.
                for (var slot = 0; slot < 10; slot++)
                {
                    var pair = At(g, 18 + slot);
                    var members = Items(At(pair, 1));
                    if (members.Count == 0) continue;
                    var (type, list) = slot switch { 1 => ("Joint", points), 2 => ("Frame", frames), _ => ((string?)null, (List<Value>?)null) };
                    if (type is null) { notes.Add($"Group {name} holds objects of kind {slot}, which is not learnt yet; they are left out."); continue; }
                    for (var k = 0; k < members.Count; k++)
                    {
                        var r = Row("GROUPS 2 - ASSIGNMENTS");
                        Add(r, "GroupName", name, from + ".Name");
                        Add(r, "ObjectType", type, $"{from}.{18 + slot}");
                        Add(r, "ObjectLabel", Object(list!, members[k].Number, $"Group {name}'s {type.ToLowerInvariant()}"), $"{from}.{18 + slot}.1[{k}] -> {(slot == 1 ? "Points" : "Frames")}");
                    }
                }
            }
        }

        /// <summary>Options > Dimensions/Tolerances: the record's 80 raw bytes, by place. The fine grid and nudge are
        /// both 0.25 in the file compared, and the select tolerance and smallest font both 3, so which of each pair
        /// is first is taken from the export's order (FineGrid before Nudge, SelectTol before MinFont); the provenance
        /// says so.</summary>
        void Dimensions()
        {
            if (model.Field("Dimensions") is not { Items: [{ Kind: Kind.Raw } raw] } || raw.Bytes.Length != 80) return;
            var b = raw.Bytes;
            string D(int at) => N(BitConverter.ToDouble(b, at));
            string I(int at) => BitConverter.ToInt32(b, at).ToString(CultureInfo.InvariantCulture);
            var row = Row("PREFERENCES - DIMENSIONAL");
            Add(row, "MergeTol", D(0), "Dimensions.0 bytes 0-7");
            Add(row, "FineGrid", D(16), "Dimensions.0 bytes 16-23 (or 24-31: the same in the file compared)");
            Add(row, "Nudge", D(24), "Dimensions.0 bytes 24-31 (or 16-23: the same in the file compared)");
            Add(row, "SelectTol", I(32), "Dimensions.0 bytes 32-35 (or 60-63: the same in the file compared)");
            Add(row, "SnapTol", I(36), "Dimensions.0 bytes 36-39");
            Add(row, "SLineThick", I(40), "Dimensions.0 bytes 40-43");
            Add(row, "PLineThick", I(44), "Dimensions.0 bytes 44-47");
            Add(row, "MaxFont", I(56), "Dimensions.0 bytes 56-59");
            Add(row, "MinFont", I(60), "Dimensions.0 bytes 60-63 (or 32-35: the same in the file compared)");
            Add(row, "AutoZoom", I(52), "Dimensions.0 bytes 52-55");
            Add(row, "ShrinkFact", I(64), "Dimensions.0 bytes 64-67");
            Add(row, "TextFileLen", I(76), "Dimensions.0 bytes 76-79");
        }

        void Waves()
        {
            var waves = List(model, "WaveCharacteristics");
            for (var i = 0; i < waves.Count; i++)
            {
                var w = waves[i];
                var from = $"WaveCharacteristics[{i}]";
                var row = Row("AUTO WAVE 3 - WAVE CHARACTERISTICS - GENERAL");
                Add(row, "WaveChar", w.Field("Name")!.Text, from + ".Name");
                Add(row, "SWaterDepth", N(w.Field("WaterDepth")!.Double), from + ".WaterDepth");
                Add(row, "WaveHeight", N(w.Field("WaveHeight")!.Double), from + ".WaveHeight");
                Add(row, "WavePeriod", N(w.Field("WavePeriod")!.Double), from + ".WavePeriod");
            }
        }
    }
}
