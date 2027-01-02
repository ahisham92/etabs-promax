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
    /// its record's layout), with " -&gt; " where the value is a reference looked up in another list. A value kept
    /// inside a field's bytes says which ones, "List[i].n bytes a-b" or "List[i].n byte k", always in one field. For a
    /// code the export writes as a word, <paramref name="Words"/> lists every code learnt and its word, so a writer can
    /// put a word back as its code (asked by the SAP2000 writer thread, 2026-12-04).</summary>
    public sealed record Source(string Table, int Row, string Field, string From, IReadOnlyList<(long Code, string Word)>? Words = null);

    /// <summary>The table text, where each value came from, and what could not be written (codes not learnt yet).</summary>
    public sealed record Result(string Text, IReadOnlyList<Source> Sources, IReadOnlyList<string> Notes);

    /// <summary>The fields of SAP2000's export that this version does not write, per table, because their place in
    /// the records is not proven yet (each is the same on every row of the files compared, or was not in them).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> LeftOut = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["LOAD CASE DEFINITIONS"] = ["AutoType"],
        ["SECTION CUTS 1 - GENERAL"] = ["GlobalX", "GlobalY", "GlobalZ", "AngleA", "AngleB", "AngleC", "AdvanceAxes", "DesignType", "DesignAngle", "ElemSide", "NumQuads"],
        ["TENDON SECTION DEFINITIONS"] = ["ModelOpt", "PreType", "Specify", "Diameter"],
        ["MATERIAL PROPERTIES 01 - GENERAL"] = ["GUID (SAP2000 24 leaves it empty)"],
        ["FRAME SECTION PROPERTIES 01 - GENERAL"] = ["AutoType", "IncludeSCAn"],
    };

    /// <summary>Tables of SAP2000's export this version does not write at all yet: design settings, preferences,
    /// colours and per-object design defaults kept in records whose bytes are not read field by field yet.</summary>
    public static readonly IReadOnlyList<string> TablesNotWritten = [];

    /// <summary>The model in the file, as SAP2000's text file of it gives it.</summary>
    /// <param name="beside">Values the Engine keeps beside the file, shown in their rows as if the file held them (SapKept).</param>
    public static StructuralModel Read(ProgramFile file, string title = "Model", IReadOnlyList<SapKept.Item>? beside = null)
    {
        var section = Section(file);
        var writer = new Writer(section, file.Program, file.Version) { Beside = beside ?? [] };
        var model = S2kReader.Read(writer.Write().Text, title).Model;
        model.ColoursOfFile = Colours(writer, section);
        // Define > Foundation Properties: SAP2000's text file has no rows of them, so the Engine's own table is filled from
        // the records (SdbEdits.Foundations, sap2000-objects part 3, 2026-12-04), and a save writes back what changed.
        // Drawn sections (Section Designer): their shapes in the Engine's own lines, so they are shown and edited there (SDS, 2026-12-24).
        foreach (var (name, lines) in SdbEdits.DrawnLines(section))
            if (model.FrameSections.Find(x => x.Name == name) is { } drawn)
            {
                drawn.Lines = [["MATERIAL", E2k.E2kText.Quote(drawn.Material), "SHAPE", E2k.E2kText.Quote("SD Section")], .. drawn.Lines.Where(l => l.Count > 0 && PropertyDefs.FrameModifiers.Contains(l[0]))];
                SectionDesigner.Set(model, name, lines);
            }
        if (SdbEdits.FoundationRows(section) is { } foundations)
            (model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[SapFoundations.PropertyTable] = foundations;
        if (SdbEdits.FoundationAssemblies(section) is { Count: > 0 } drawn3)
            (model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[SapFoundationAssemblies.Table] = drawn3;
        return model;
    }

    /// <summary>The colours of the file's definitions and devices, for View by Colors of (2026-12-31).</summary>
    static ViewColours.OfFile Colours(Writer w, Value section)
    {
        var all = new ViewColours.OfFile();
        void Put(string kind, string table, string named)
        {
            foreach (var row in w.RowsOf(table))
                if (row.Find(c => c.Key == named).Value is { Length: > 0 } name && row.Find(c => c.Key == "Color").Value is { Length: > 0 } colour) all.Names[(kind, name)] = colour;
        }
        Put(ViewColours.Materials, "MATERIAL PROPERTIES 01 - GENERAL", "Material"); Put(ViewColours.Frames, "FRAME SECTION PROPERTIES 01 - GENERAL", "SectionName");
        Put(ViewColours.Shells, "AREA SECTION PROPERTIES", "Section"); Put(ViewColours.Groups, "GROUPS 1 - DEFINITIONS", "GroupName");
        all.Devices.AddRange(w.RowsOf("OPTIONS - COLORS - DISPLAY").Select(r => r.ToDictionary(c => c.Key, c => c.Value)));
        // Frame Edges, the colour of an extruded frame's edges, is in the record and in no column of SAP2000's table (2027-01-02).
        foreach (var (device, record) in new[] { ("Screen", "Colors"), ("Printer", "Colors2"), ("Color Printer", "Colors3") })
            if (all.Devices.Find(r => r.GetValueOrDefault("DeviceType") == device) is { } row && section.Field(record) is { Format: 3, Items: [{ Kind: Kind.Raw, Bytes.Length: 188 } raw] })
                row["FrameEdges"] = BitConverter.ToInt32(raw.Bytes, 24).ToString(CultureInfo.InvariantCulture);
        return all;
    }

    /// <summary>The colours of a model record alone.</summary>
    public static ViewColours.OfFile ColoursOf(Value section, string program, string version) { var w = new Writer(section, program, version); w.Write(); return Colours(w, section); }

    /// <summary>The file's model as SAP2000's table text.</summary>
    public static Result S2k(ProgramFile file)
    {
        var section = Section(file);
        return S2k(section, file.Program, file.Version);
    }

    static Value Section(ProgramFile file)
    {
        if (!file.Program.Equals("SAP2000", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"This is a {file.Program} file, not a SAP2000 one.");
        // SAP2000 files up to 26 have no section table: the model data after the three header texts (51 bytes) is
        // one section. A file with a section table is not learnt yet.
        if (file.Sections is not null)
            throw new InvalidDataException($"A SAP2000 file with a section table (format {file.Version2}) is not read yet; files saved by SAP2000 up to 26 are.");
        var reader = new RecordReader(file.Data, RecordLayouts.For(file), RecordCoverage.FormatVersion(file));
        var section = reader.ReadSection(1, 51, file.Data.Length);
        var format = RecordCoverage.FormatVersion(file);
        return SapOlderRecords.Is(file.Program, format) ? SapOlderRecords.UpSection(section, RecordLayouts.For(file), format) : section;
    }

    /// <summary>The table text of a model section already read by the SAP2000 layouts.</summary>
    public static Result S2k(Value model, string program, string version) => new Writer(model, program, version).Write();

    /// <summary>The same tables as rows, with no text made of them: for a writer that reads the file back after every value it
    /// tries (SdbEdits.SetField), where making the text and reading it again was most of a save's time (one field changed on P01
    /// took 22 seconds, 2026-12-23).</summary>
    internal static Dictionary<string, List<List<(string Key, string Value, string From)>>> Rows(Value model, string program, string version, out Func<string, IReadOnlyList<(long Code, string Word)>?> words)
    {
        var w = new Writer(model, program, version);
        words = w.Words;
        return w.AllRows();
    }

    /// <summary>The words SAP2000 writes for a colour, for the colours an export has shown (Windows colour numbers:
    /// red in the low byte). A colour not here is left out, with a note.</summary>
    /// <summary>A nonprismatic frame section's shape number, and SAP2000's words for its parts. SAP2000 exported each of these numbers with its word (WD, 2026-12-31),
    /// as its API help has them (PropFrame.SetNonPrismatic).</summary>
    internal const long NonprismaticShape = 14;
    internal static readonly (long, string)[] NonprismaticLengths = [(1, "Variable"), (2, "Absolute")], NonprismaticVariations = [(1, "Linear"), (2, "Parabolic"), (3, "Cubic")];

    internal static readonly Dictionary<long, string> Colors = new()
    {
        [255] = "Red", [65280] = "Green", [16711680] = "Blue", [65535] = "Yellow", [16776960] = "Cyan", [16711935] = "Magenta", [8421504] = "Gray8Dark",
        // From the options' colours (pile-26 and sap-vars, 2026-12-04): the printer's contour ramp names the greys.
        [0] = "Black", [16777215] = "White", [128] = "DarkRed", [33023] = "Orange", [9474192] = "Gray7", [10526880] = "Gray6", [11579568] = "Gray5",
        [12632256] = "Gray4", [13684944] = "Gray3", [14737632] = "Gray2", [15790320] = "Gray1Light",
    };

    /// <summary>The units a file's values are in (ProjectStartUp's first number), as PROGRAM CONTROL writes them.</summary>
    /// <remarks>The numbers of the program's API list of units (eUnits): the examples of SAP2000 20.1 to 26.3 are in
    /// eight of them, each with the sizes and strengths its unit gives (2026-12-30). With 12 alone a model in kip and inch
    /// opened as if it were in kN and m.</remarks>
    public static readonly Dictionary<long, string> Units = new()
    {
        [1] = "Lb, in, F", [2] = "Lb, ft, F", [3] = "Kip, in, F", [4] = "Kip, ft, F", [5] = "KN, mm, C", [6] = "KN, m, C", [7] = "Kgf, mm, C", [8] = "Kgf, m, C",
        [9] = "N, mm, C", [10] = "N, m, C", [11] = "Tonf, mm, C", [12] = "Tonf, m, C", [13] = "KN, cm, C", [14] = "Kgf, cm, C", [15] = "N, cm, C", [16] = "Tonf, cm, C",
    };

    sealed class Writer(Value model, string program, string version)
    {
        sealed class Table(string name)
        {
            public string Name { get; } = name;
            public List<List<(string Key, string Value, string From)>> Rows { get; } = [];
        }

        readonly Dictionary<string, Table> tables = new(StringComparer.Ordinal);
        readonly List<string> notes = [];
        // The word list of the code just turned into a word, kept for the Add that writes it (see Source.Words).
        (long Code, string Word)[]? lastWords;
        readonly Dictionary<string, (long Code, string Word)[]> words = new(StringComparer.Ordinal);
        // The place of each settings record's raw block in its record (see Settings).
        readonly Dictionary<string, int> blocks = new(StringComparer.Ordinal);
        List<Value> points = [], frames = [], areas = [], materials = [], sections = [], rebars = [], shells = [], patterns = [], cases = [];

        List<(string Key, string Value, string From)> Row(string table)
        {
            if (!tables.TryGetValue(table, out var t)) tables[table] = t = new Table(table);
            var row = new List<(string, string, string)>(t.Rows.Count > 0 ? Math.Max(4, t.Rows[^1].Count) : 4);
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
            foreach (var (c, w) in known) if (c == code) { lastWords = known; return w; }
            lastWords = null;
            notes.Add($"{what} code {code} is not learnt yet; left out.");
            return null;
        }

        // A material of an older file can have curve option 0, "user defined" in CSI's API, and no points of a curve (30 files, 2027-01-02). SAP2000 26.3
        // says User Defined for it and makes a curve of its own, which the file has not (older-values): the Engine makes no such values, so it is named.
        string? CurveWord(string kind, string name, long code, params (long Code, string Word)[] known)
        {
            if (code != 0) return Word(kind + " stress-strain curve", code, known);
            lastWords = null;
            notes.Add($"{kind} material {name} has stress-strain curve option 0 (user defined) without points of a curve: SAP2000 makes its own curve for it when it opens the file; the option stays in the file.");
            return null;
        }

        string? Color(string what, long code) => Colors.TryGetValue(code, out var word) ? word : Word(what + " colour", code);

        /// <summary>A colour as the export writes it: its name when it has one, else its number (a colour the user
        /// mixed, as the options' colours are: 10504778, 16744703 on the samples).</summary>
        static string ColorOrNumber(long code) => Colors.TryGetValue(code, out var word) ? word : code.ToString(CultureInfo.InvariantCulture);

        readonly Dictionary<string, SdbOlderDesign.Gap[]> older = [];

        /// <summary>Where a place of the newest settings record is in this file's; -1 when its version has none.</summary>
        int OwnPlace(string record, int at) => older.TryGetValue(record, out var gaps) ? SdbOlderDesign.OwnPlace(at, gaps) : at;

        /// <summary>The one raw block of a settings record (the field after its code name), when the record is the format
        /// the places were learnt on; else null, with a note.</summary>
        byte[]? Settings(string field, int format, int length)
        {
            if (model.Field(field) is not { Items: not null } r) return null;
            var at = r.Items.FindLastIndex(v => v.Kind == Kind.Raw);
            // An older version's list is the newest with pieces missing (SdbOlderDesign): its values are put at the newest places, and the pieces kept in mind.
            if (r.Format < format && at >= 0 && SdbOlderDesign.Missing(field, r.Format, r.Items[at].Bytes.Length, length) is { } gaps)
            {
                blocks[field] = at;
                older[field] = gaps;
                return SdbOlderDesign.Widened(r.Items[at].Bytes, gaps);
            }
            if (r.Format != format || at < 0 || r.Items[at].Bytes.Length != length) { notes.Add($"{field} format {r.Format} is not learnt yet (format {format} is); its table is left out."); return null; }
            blocks[field] = at;
            return r.Items[at].Bytes;
        }

        static string I32(byte[] b, int at) => BitConverter.ToInt32(b, at).ToString(CultureInfo.InvariantCulture);
        static string D64(byte[] b, int at) => N(BitConverter.ToDouble(b, at));

        void Add(List<(string, string, string)> row, string key, string? value, string from)
        {
            if (value is not null)
            {
                row.Add((key, value, from));
                // Only a word the list just made, and only for this value: a word made earlier and used later carries none.
                if (lastWords is not null && lastWords.Any(w => w.Word == value)) words[from] = lastWords;
            }
            lastWords = null;
        }

        /// <summary>The words of the code read from a place, null when that place has no list of them.</summary>
        public IReadOnlyList<(long Code, string Word)>? Words(string from) => words.GetValueOrDefault(from);

        public Dictionary<string, List<List<(string Key, string Value, string From)>>> AllRows()
        {
            Fill();
            return tables.ToDictionary(t => t.Key.ToUpperInvariant(), t => t.Value.Rows, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>One table's rows, after <see cref="Write"/>.</summary>
        public List<List<(string Key, string Value, string From)>> RowsOf(string table) => tables.TryGetValue(table, out var t) ? t.Rows : [];

        /// <summary>Values the Engine keeps beside the file, put into their rows.</summary>
        public IReadOnlyList<SapKept.Item> Beside { get; init; } = [];

        void TakeBeside(IReadOnlyList<SapKept.Item> Beside)
        {
            // Whole rows take the place of the file's rows of the same name (a reference line's straight stand-in).
            foreach (var table in Beside.Where(k => k.WholeRow).GroupBy(k => (k.Table, k.Key)))
            {
                var first = table.Key.Key[1..];
                var names = table.Where(k => k.Field == first).Select(k => k.Value).ToHashSet(StringComparer.Ordinal);
                var name = tables.Keys.FirstOrDefault(t => t.Equals(table.Key.Table, StringComparison.OrdinalIgnoreCase)) ?? table.Key.Table;
                tables.GetValueOrDefault(name)?.Rows.RemoveAll(r => r.Exists(c => c.Key == first && names.Contains(c.Value)));
                foreach (var row in table.GroupBy(k => k.Object)) Row(name).AddRange(row.Select(k => (k.Field, k.Value, "beside the file")));
            }
            var found = new Dictionary<(string, string, string), List<(string Key, string Value, string From)>>();
            foreach (var k in Beside.Where(k => !k.WholeRow))
            {
                var name = tables.Keys.FirstOrDefault(t => t.Equals(k.Table, StringComparison.OrdinalIgnoreCase)) ?? k.Table;
                // The first row of each name, looked up once for a table (a model has thousands of joints).
                if (k.Key.Length > 0 && !found.ContainsKey((name, k.Key, "")))
                {
                    found[(name, k.Key, "")] = [];
                    foreach (var r in tables.GetValueOrDefault(name)?.Rows ?? []) foreach (var c in r) if (c.Key == k.Key) found.TryAdd((name, k.Key, c.Value), r);
                }
                var row = k.Key.Length == 0 ? tables.GetValueOrDefault(name)?.Rows.FirstOrDefault() : found.GetValueOrDefault((name, k.Key, k.Object));
                if (row is null) { row = Row(name); if (k.Key.Length > 0) { row.Add((k.Key, k.Object, "beside the file")); found[(name, k.Key, k.Object)] = row; } }
                row.RemoveAll(c => c.Key.Equals(k.Field, StringComparison.OrdinalIgnoreCase));
                row.Add((k.Field, k.Value, "beside the file"));
            }
        }

        void Fill()
        {
            Tables();
            // What the records hold in places known by their defaults only (SapPlaces) is shown with what is kept beside the file.
            List<SapKept.Item> placed = [.. SapPlaces.Read(model, Beside), .. SapRecords.Read(model, Beside)];
            if (placed.Count + Beside.Count > 0) TakeBeside([.. Beside, .. placed]);
        }

        void Tables()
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
            // Link objects are read (sap2000-objects part 3, 2026-12-04); a link between two joints with SAP2000's defaults
            // (P19a's CPM-L1, 2026-12-16) is written as table rows in LinkObjects below. Any other stays in the file as it
            // is, and is named here.
            if (List(model, "Links").Count(l => !SdbEdits.IsPlainLink(l)) is var links and > 0) notes.Add($"The file's {links} link object(s) of a kind not learnt yet are not written as tables; they stay in the file as they are.");

            ProgramControl();
            ActiveDegrees();
            AnalysisOptions();
            DesignPreferences();
            FrameOverwrites();
            AutoSelectLists();
            NonprismaticSegments();
            PlotFunctions();
            ColorOptions();
            ProjectInformation();
            CoordinateSystems();
            ReferenceLines();
            KeptOnly();
            GeneralizedDisplacements();
            Materials();
            SoilProfiles();
            RebarSizes();
            Links();
            FdLinks();
            FrameSections();
            Joists();
            AreaSections();
            NamedSets();
            Solids();
            Joints();
            Frames();
            TendonSections();
            CableSections();
            Lanes();
            Vehicles();
            MovingResults();
            FloorVibrationSets();
            HingeProperties();
            FrameHinges();
            Areas();
            SolidObjects();
            AreaSprings();
            FrameSprings();
            AreaAssigns();
            LinkObjects();
            ObjectModifiers();
            FrameMasses();
            Patterns();
            Cases();
            Combinations();
            ComboOptions();
            LinkLoads();
            FrameStrainLoads();
            MassSource();
            JointLoads();
            GroundDisplacementsAndGravity();
            FrameLoads();
            FramePointAndTemperatureLoads();
            AreaLoads();
            OtherAreaLoads();
            SolidLoads();
            Functions();
            Groups();
            Constraints();
            SectionCuts();
            Waves();
            Dimensions();
            Database();
            TendonForcesAndLimits();
            CableAndTendonTables();
        }

        public Result Write()
        {
            Fill();
            var text = new StringBuilder();
            var sources = new List<Source>();
            text.Append("File written by CSI ProMax from ").Append(program).Append(' ').Append(version).Append(" model file\r\n\r\n");
            foreach (var t in tables.Values.OrderBy(t => t.Name, StringComparer.Ordinal))
            {
                text.Append(CsiTableText.Table(t.Name, t.Rows.Select(r => (IReadOnlyList<(string, string)>)r.Select(c => (c.Key, c.Value)).ToList())));
                for (var i = 0; i < t.Rows.Count; i++)
                    foreach (var (key, _, from) in t.Rows[i]) sources.Add(new Source(t.Name, i, key, from, words.GetValueOrDefault(from)));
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
            // Regenerate hinges: byte 3 of the last block of the zero formats record (sap-vars v130).
            // The block is followed by the named sets (MD of 2026-12-31).
            if (model.Field("InDBZeroFormat") is { Items.Count: 103 } zero && zero.Items[98] is { Kind: Kind.Raw, Bytes.Length: 9 } z)
                Add(row, "RegenHinge", z.Bytes[3] != 0 ? "Yes" : "No", "InDBZeroFormat.98 byte 3");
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

        /// <summary>Analyze > Set Analysis Options: the run record's last block, by byte (sap-vars v001 to v013). Two
        /// fields SAP2000 26.3 would not change on the samples (Force32Bit: v005 kept No; GeomMod: v014, not in its
        /// editable table) are written as it shows them, with that said in their source.</summary>
        void AnalysisOptions()
        {
            if (model.Field("RunOptions") is not { Items: not null } run || (run.FileFormat ?? run.Format) != 7 || At(run, 8) is not { Kind: Kind.Raw, Bytes.Length: 63 } raw) return;
            var b = raw.Bytes;
            var row = Row("ANALYSIS OPTIONS");
            Add(row, "Solver", Word("Solver", b[3], (0, "Standard"), (1, "Advanced"), (2, "Multithreaded")), "RunOptions.8 byte 3");
            Add(row, "SolverProc", Word("Solver process", b[17], (0, "Auto"), (1, "GUI Process"), (2, "Analysis Process")), "RunOptions.8 byte 17"); // SAP2000's table says Analysis Process, its form Separate Process (Q07, 2026-12-31)
            // SAP2000 shows these three only where they are in use, as ETABS does: the parallel cores for a process of its own with any solver (S-options, Q07-2),
            // and the hinges' damping for hinges as links (sap-vars v007: 2 is Tangent Stiffness), its fraction for Mixed. // ETABS itself
            if (b[17] == 2) Add(row, "NumParallel", I32(b, 21), "RunOptions.8 bytes 21-24");
            Add(row, "Force32Bit", "No", "fixed: SAP2000 26.3 kept No when asked for Yes (sap-vars v005)");
            var stiff = At(run, 2).Number >> 16;
            Add(row, "StiffCase", stiff == 0 ? "None" : Name(cases, stiff, "The stiffness case"), "RunOptions.2 bytes 2-3 -> LoadCases (sap-vars v006)");
            Add(row, "GeomMod", Word("Geometry modification", model.Field("UndeformedGeometry")?.Field("Kind")?.Number ?? 0, (0, "None"), (1, "Target Displacement"), (2, "Scaled Mode Shape")), "UndeformedGeometry.Kind (UG1 to UG3, 2026-12-31)");
            Add(row, "HingeOpt", Word("Hinge option", b[25], (0, "In Elements"), (1, "As Links")), "RunOptions.8 byte 25");
            if (b[25] == 1)
            {
                Add(row, "HingeLnkOpt", Word("Hinge damping", BitConverter.ToInt32(b, 26), (1, "Initial Stiffness"), (2, "Tangent Stiffness"), (3, "Mixed")), "RunOptions.8 bytes 26-29");
                if (b[26] == 3) Add(row, "LinkF0", D64(b, 30), "RunOptions.8 bytes 30-37");
            }
            Add(row, "NumAThreads", I32(b, 38), "RunOptions.8 bytes 38-41");
            Add(row, "MaxFileSize", I32(b, 42), "RunOptions.8 bytes 42-45");
            Add(row, "NumDThreads", I32(b, 46), "RunOptions.8 bytes 46-49");
            Add(row, "NumRThreads", I32(b, 50), "RunOptions.8 bytes 50-53");
            Add(row, "UseMMFiles", Word("Memory-mapped files", b[54], (0, "Program Determined"), (1, "Yes"), (255, "No")), "RunOptions.8 byte 54");
            Add(row, "AllowDiff", b[58] != 0 ? "Yes" : "No", "RunOptions.8 byte 58");
        }

        /// <summary>A preference field: a whole-number code at a byte of the record's block, or a number there.</summary>
        void Code(List<(string, string, string)> row, string record, byte[] b, string key, int at, params (long Code, string Word)[] words)
        {
            if (OwnPlace(record, at) is not (>= 0 and var own)) return;
            // The rest of SAP2000's own list for the item, after the words a save has shown (SapDesign).
            if (SapDesign.Kinds.FirstOrDefault(k => k.Record == record).Kind is { } kind && model.Field(record)?.Field("Code")?.Text is { } code) words = SapDesign.WithListed(kind, 'P', code, key, words);
            else if (record == "ConcreteShellEurocode2") words = SapDesign.WithListed("Concrete Shell", 'P', "Eurocode 2-2004", key, words);
            Add(row, key, Word($"{record} {key}", BitConverter.ToInt32(b, at), words), $"{record}.{blocks[record]} bytes {own}-{own + 3}");
        }

        void Number(List<(string, string, string)> row, string record, byte[] b, string key, int at, bool whole = false)
        {
            if (OwnPlace(record, at) is >= 0 and var own) Add(row, key, whole ? I32(b, at) : D64(b, at), $"{record}.{blocks[record]} bytes {own}-{own + (whole ? 3 : 7)}");
        }

        static readonly (long, string)[] Envelopes = [(1, "Envelopes"), (2, "Step-by-Step")];
        static readonly (long, string)[] NoYes = [(1, "No"), (2, "Yes")];
        static readonly (long, string)[] Provisions = [(1, "LRFD"), (2, "ASD")];

        /// <summary>Frame design overwrites, one record per frame. Concrete (830 bytes, format 12; sap-vars w006 to w008, set through
        /// SAP2000's API) and steel (format 11, two blocks; Model-B's sixteen frames). Each value is kept as minus itself when the user
        /// set it, and the program's own (0 or a positive number) when not, which the export shows as 0 or "Program Determined"; the
        /// design section is minus its 1-based place in the sections list, and a choice minus its number in the code's own list. Every
        /// code keeps an item at the same place (SapDesign). Aluminum (format 8) and cold formed (format 7) have one
        /// block after the frame's place (DS15 and DS03, 2026-12-24).</summary>
        void FrameOverwrites()
        {
            // A beam is a frame whose concrete section is designed as one.
            bool Beam(long frame) => frame > 0 && frame <= frames.Count && frames[(int)frame - 1].Field("Section") is { Number: > 0 and var at } && at <= sections.Count
                && sections[(int)at - 1].Field("Concrete") is { Items: not null } concrete && At(concrete, 3).Number == 2;
            var shown = new HashSet<long>();
            foreach (var kind in SapDesign.Kinds.Where(k => k.Overwrites.Length > 0))
            {
                if (model.Field(kind.Record)?.Field("Code")?.Text is not { } code || SapDesign.Items(kind.Kind, 'O', code) is not { Length: > 0 } items) continue;
                if (Nested(model, kind.Overwrites) is not { Items: { Count: > 0 } list }) continue;
                var table = SapDesign.Table('O', kind.Kind, code);
                var placed = items.Select(i => (Item: i, At: SapDesign.PlaceOf(kind.Kind, 'O', code, i.Name))).Where(i => i.At is not null).Select(i => (i.Item, At: i.At!.Value)).ToList();
                var fresh = SdbEdits.FreshOverwrite(model, kind.Kind, code, (kind.Record, kind.Length));
                for (var i = 0; i < list.Count; i++)
                {
                    if (SdbEdits.OverwriteOf(kind.Kind, list[i], fresh) is not var (frame, blocks, raws, stretches)) { notes.Add($"{kind.Kind} overwrite {i + 1} is not the record learnt (format {list[i].Format}); its table is left out."); tables.Remove(table); break; }
                    if (kind.Kind == "Steel")
                    {
                        var (braces, why) = SapBracing.Of(list[i]);
                        var braced = Name(frames, frame, $"{kind.Kind} overwrite {i + 1}'s frame");
                        if (braces is null) notes.Add($"Frame {braced}'s lateral bracing is given {why}; it stays in the file and is not shown.");
                        if (braces is null or { Count: > 0 }) shown.Add(frame);
                        foreach (var (of, fields) in SapBracing.Rows(braced ?? "", braced is null ? [] : braces ?? []))
                        {
                            var brace = Row(of);
                            foreach (var (field, value) in fields) Add(brace, field, value, $"{kind.Overwrites}[{i}].Braces");
                        }
                    }
                    var row = Row(table);
                    string From(SapDesign.Place p)
                    {
                        var size = p.Type is 'D' or 'U' ? 8 : 4;
                        if (stretches is null) return $"{kind.Overwrites}[{i}].{raws[p.Block]} bytes {p.At}-{p.At + size - 1}";
                        return SdbOlderDesign.OwnPlace(stretches, p.Block, p.At, size) is var (item, own) ? $"{kind.Overwrites}[{i}].{item} bytes {own}-{own + size - 1}" : "SAP2000's own: this version's file has no place for it";
                    }
                    Add(row, "Frame", Name(frames, frame, $"{kind.Kind} overwrite {i + 1}'s frame"), $"{kind.Overwrites}[{i}] -> Frames");
                    foreach (var (item, p) in placed)
                    {
                        if (p.Type == 'U')
                        {
                            if (SapDesign.Sane(BitConverter.ToDouble(blocks[p.Block], p.At))) Add(row, item.Name, N(BitConverter.ToDouble(blocks[p.Block], p.At)), From(p));
                            continue;
                        }
                        if (p.Type == 'D')
                        {
                            var v = BitConverter.ToDouble(blocks[p.Block], p.At);
                            if (SapDesign.Sane(v)) Add(row, item.Name, double.IsNegative(v) && v != 0 ? N(-v) : SapDesign.ShowsOwnNumber(kind.Kind, code, item.Name) ? N(v) : "0", From(p) + " (minus the value when set)");
                            continue;
                        }
                        var n = BitConverter.ToInt32(blocks[p.Block], p.At);
                        // SAP2000's own table has torsion on beams only, and leaves it out of a column's row (Model-B's export; V03 of 2026-12-31).
                        if (n >= 0 && item.Name == "CTorsion" && !Beam(frame)) continue;
                        if (n > 0 && SapDesign.ShowsOwnWord(code, item.Name) && SapDesign.Words(kind.Kind, 'O', code, item.Name) is var own && n <= own.Length && own[n - 1].Length > 0) Add(row, item.Name, SapDesign.OwnWord(kind.Kind, item.Name, n) ?? own[n - 1], From(p) + " (minus the number when set)");
                        else if (n < 0 && p.Type == 'B') Add(row, item.Name, Name(rebars, -(long)n, $"{kind.Kind} overwrite {i + 1}'s bar"), From(p) + " (minus the bar's place when set)");
                        else if (n >= 0) Add(row, item.Name, "Program Determined", From(p) + " (minus the number when set)");
                        else if (p.Type == 'S') Add(row, item.Name, Name(sections, -(long)n, $"{kind.Kind} overwrite {i + 1}'s design section"), From(p) + " (minus the section's place when set)");
                        else if (SapDesign.Words(kind.Kind, 'O', code, item.Name) is var words && -(long)n <= words.Length && words[-n - 1].Length > 0) Add(row, item.Name, words[-n - 1], From(p) + " (minus the number when set)");
                        else notes.Add($"{kind.Kind} overwrite {i + 1} {item.Name} number {-(long)n} is not in {code}'s list; left out.");
                    }
                }
            }
            foreach (var (brace, i) in (model.Field("BR")?.Field("LateralBraces")?.Items ?? []).Select((b, i) => (b, i)))
            {
                var (frame, braces, why) = SapBracing.OfList(brace);
                if (shown.Contains(frame) || Name(frames, frame, $"Lateral bracing {i + 1}'s frame") is not { } braced) continue;
                if (braces is null) notes.Add($"Frame {braced}'s lateral bracing is given {why}; it stays in the file and is not shown.");
                foreach (var (of, fields) in SapBracing.Rows(braced, braces ?? []))
                {
                    var row = Row(of);
                    foreach (var (field, value) in fields) Add(row, field, value, $"BR.LateralBraces[{i}]");
                }
            }
        }

        /// <summary>The preferences of a code other than the four learnt ones, where the learnt code keeps the items of the same name
        /// (SapDesign says why). A value that cannot be one is left out with a note.</summary>
        void OtherCodePreferences(string kind, string learnt)
        {
            var own = SapDesign.Kinds.First(k => k.Kind == kind);
            if (model.Field(own.Record)?.Field("Code")?.Text is not { } code || code == learnt || SapDesign.Items(kind, 'P', code) is not { Length: > 0 } items || Settings(own.Record, own.Format, own.Length) is not { } b) return;
            var row = Row(SapDesign.Table('P', kind, code));
            // A code with both resistance and safety factors shows the ones of its provision only.
            var both = items.Any(i => i.Name == "Provision") && SapDesign.PlaceOf(kind, 'P', code, "Provision") is { } at ? BitConverter.ToInt32(b, at.At) : 0;
            foreach (var item in items)
            {
                if (SapDesign.PlaceOf(kind, 'P', code, item.Name) is not { } p)
                {
                    if (SapDesign.OnlyWord(kind, 'P', code, item.Name) is { } only) Add(row, item.Name, only, "SAP2000's one choice");
                    continue;
                }
                if (both == 1 && item.Name.StartsWith("Omega", StringComparison.Ordinal) && item.Name != "Omega0" || both == 2 && item.Name.StartsWith("Phi", StringComparison.Ordinal)) continue;
                if (p.Type == 'D') { if (SapDesign.Sane(BitConverter.ToDouble(b, p.At))) Number(row, own.Record, b, item.Name, p.At); }
                else if (p.Type == 'I') Number(row, own.Record, b, item.Name, p.At, whole: true);
                else if (p.Type == 'B')
                {
                    if (OwnPlace(own.Record, p.At) is >= 0 and var place && BitConverter.ToInt32(b, p.At) is > 0 and var bar && bar <= rebars.Count) Add(row, item.Name, Name(rebars, bar, $"{own.Record} {item.Name}"), $"{own.Record}.{blocks[own.Record]} bytes {place}-{place + 3} -> RebarSizes");
                }
                else
                {
                    (long, string)[] words = SapDesign.Words(kind, 'P', code, item.Name).Select((w, k) => ((long)k + 1, w)).ToArray();
                    if (BitConverter.ToInt32(b, p.At) is var n && n >= 1 && n <= words.Length && words[n - 1].Item2.Length > 0) Code(row, own.Record, b, item.Name, p.At, words);
                }
            }
        }

        /// <summary>Auto select lists: one record per section in a list, the list and the section by their 1-based place in
        /// the sections (sap-vars w014: AUTO1 with ISEC1 and ISEC2).</summary>
        void AutoSelectLists()
        {
            var list = List(model, "AutoSelectLists");
            for (var i = 0; i < list.Count; i++)
            {
                var row = Row("FRAME SECTION PROPERTIES 04 - AUTO SELECT");
                var from = $"AutoSelectLists[{i}]";
                Add(row, "ListName", Name(sections, list[i].Field("AutoSection")!.Number, $"Auto select entry {i + 1}'s list"), from + ".AutoSection -> FrameSections");
                Add(row, "SectionName", Name(sections, list[i].Field("Section")!.Number, $"Auto select entry {i + 1}'s section"), from + ".Section -> FrameSections");
            }
        }

        /// <summary>The parts of nonprismatic sections: one record a part, with the section, its two ends' sections by place, its length and how it varies (B-sets-5, 2026-12-31).</summary>
        void NonprismaticSegments()
        {
            var list = List(model, "NonprismaticSegments");
            for (var i = 0; i < list.Count; i++)
            {
                var p = list[i];
                var row = Row("FRAME SECTION PROPERTIES 05 - NONPRISMATIC");
                var from = $"NonprismaticSegments[{i}]";
                var name = Name(sections, p.Field("Section")!.Number, $"Nonprismatic part {i + 1}'s section");
                Add(row, "SectionName", name, from + ".Section -> FrameSections");
                Add(row, "StartSect", Name(sections, p.Field("StartSect")!.Number, $"Section {name}'s start section"), from + ".StartSect -> FrameSections");
                Add(row, "EndSect", Name(sections, p.Field("EndSect")!.Number, $"Section {name}'s end section"), from + ".EndSect -> FrameSections");
                var variable = p.Field("LengthType")!.Number == 1;
                Add(row, "LengthType", Word($"Section {name} length type", p.Field("LengthType")!.Number, NonprismaticLengths), from + ".LengthType");
                Add(row, variable ? "VarLength" : "AbsLength", N(p.Field("Length")!.Double), from + ".Length");
                Add(row, "EI33Var", Word($"Section {name} EI33 variation", p.Field("EI33")!.Number, NonprismaticVariations), from + ".EI33");
                Add(row, "EI22Var", Word($"Section {name} EI22 variation", p.Field("EI22")!.Number, NonprismaticVariations), from + ".EI22");
            }
        }

        /// <summary>Display > Plot functions: a name and a 107-byte block. The component is the whole number at byte 20 (sap-vars
        /// w013: 1 Input, 2 Kinetic, both of type Energy). Type and Mode were the same on every sample, so their places
        /// are not known and they are left out.</summary>
        void PlotFunctions()
        {
            var list = List(model, "TimeFunctions");
            for (var i = 0; i < list.Count; i++)
            {
                var f = list[i];
                if (f is not { Items: [_, { Kind: Kind.Raw, Bytes.Length: >= 56 } raw, ..] }) { notes.Add($"Plot function {i + 1} is of a shape no save shows; left out."); continue; }
                var name = f.Field("Name")!.Text;
                // SAP2000 up to 26.2 writes another tail; the first 56 bytes are the same in every version (59 older files, 2027-01-02): the
                // type at byte 8 (1 energy; joint, area and link ones have others), its object's place at 12 and the component at 20. Up to
                // then a joint's function of component 1 or 2 was shown as an energy one.
                if (BitConverter.ToInt32(raw.Bytes, 8) != 1) { ObjectPlot(raw.Bytes, name, $"TimeFunctions[{i}]"); continue; }
                var row = Row("FUNCTION - PLOT FUNCTIONS");
                Add(row, "PlotFunc", name, $"TimeFunctions[{i}].Name");
                var component = BitConverter.ToInt32(raw.Bytes, 20);
                // Input and Kinetic are energy components, so the type is Energy (sap-vars w013). SAP2000 26.3 made no
                // other plot function on the PC (the API has none; Display > Show Plot Functions is greyed before analysis,
                // and the table edit refused every other component, sap-vars y003, 2026-12-04), and the mode was All on
                // every one, so the mode is written as SAP2000 shows it and the Engine keeps these read-only.
                if (component is 1 or 2) Add(row, "Type", "Energy", $"TimeFunctions[{i}].1 bytes 20-23");
                Add(row, "Component", Word($"Plot function {name} component", component, (1, "Input"), (2, "Kinetic")), $"TimeFunctions[{i}].1 bytes 20-23");
                if (component is 1 or 2) Add(row, "Mode", "All", "fixed: All on every plot function SAP2000 26.3 made (sap-vars w013, y003)");
            }
        }

        /// <summary>A plot function of a joint or an area, in the words of SAP2000 26.3's own text of a 25.0 file (older-values, 2027-01-02): a joint's RelDispU1 and
        /// RelAccelU3, an area's F11 at one of its joints. Of the kinds no text shows, the acceleration of kind 7 (the absolute one, by its units) is written and
        /// named as not proven; the rest stays in the file, named.</summary>
        void ObjectPlot(byte[] b, string name, string from)
        {
            int At(int place) => BitConverter.ToInt32(b, place);
            var (type, place, kind, direction) = (At(8), At(12), At(20), At(24));
            var joint = type == 3 && direction is >= 1 and <= 6 ? kind switch { 1 => "RelDisp", 3 => "RelAccel", 7 => "AbsAccel", _ => null } : null;
            var area = type == 5 && (kind, direction) == (1, 1) && place >= 1 && place <= areas.Count && At(48) == 1;
            if (joint is null && !area) { notes.Add($"Plot function {name} is of a kind no save shows the words of; it stays in the file and is left out."); return; }
            if (joint == "AbsAccel") notes.Add($"Plot function {name} is taken as an absolute acceleration, which is not proven in SAP2000.");
            var row = Row("FUNCTION - PLOT FUNCTIONS");
            Add(row, "PlotFunc", name, from + ".Name");
            Add(row, "Type", area ? "AreaShell" : "Joint", from + ".1 bytes 8-11");
            Add(row, "ObjectLabel", Object(area ? areas : points, place, $"Plot function {name}'s object"), from + ".1 bytes 12-15");
            Add(row, "Component", area ? "F11" : joint + (direction > 3 ? "R" : "U") + (direction > 3 ? direction - 3 : direction).ToString(CultureInfo.InvariantCulture), from + ".1 bytes 20-27");
            Add(row, "Mode", "All", "fixed: All on every plot function seen");
            if (!area) return;
            if (At(16) is >= 1 and var corner && List(areas[place - 1], "Joints") is var joints && corner <= joints.Count) Add(row, "RefItem", Object(points, joints[corner - 1].Number, $"Plot function {name}'s joint"), from + ".1 bytes 16-19");
            Add(row, "CoordSys", "GLOBAL", from + ".1 bytes 48-51");
            foreach (var axis in new[] { "OffsetX", "OffsetY", "OffsetZ" }) Add(row, axis, "0", "fixed: 0 on the one seen");
            Add(row, "ClosestJt", "No", "fixed: No on the one seen");
        }

        /// <summary>A list kept inside the file's optional groups (W2600, Z: present or not), found by its name.</summary>
        static Value? Nested(Value record, string name)
        {
            foreach (var v in record.Items ?? [])
            {
                if (v.Name == name) return v;
                if (v.Kind is Kind.Group or Kind.Present && Nested(v, name) is { } inner) return inner;
            }
            return null;
        }

        /// <summary>Design preferences, each code's record by byte (sap-vars v150 to v204: every number changed in one
        /// file, every choice in a file of its own). Only the codes these samples use (AISC 360-16, ACI 318-19,
        /// AA 2015, AISI-16, Eurocode 2-2004 shells) are learnt.</summary>
        void DesignPreferences()
        {
            const string steel = "SteelPreferences";
            if (model.Field(steel)?.Field("Code")?.Text == "AISC 360-16" && Settings(steel, 10, 1206) is { } b)
            {
                var row = Row("PREFERENCES - STEEL DESIGN - AISC 360-16");
                Code(row, steel, b, "THDesign", 0, Envelopes);
                Code(row, steel, b, "FrameType", 12, (1, "SMF"), (2, "IMF"));
                Number(row, steel, b, "PatLLF", 1010);
                Number(row, steel, b, "SRatioLimit", 1022);
                Number(row, steel, b, "MaxIter", 1018, whole: true);
                Code(row, steel, b, "SDC", 20, (4, "D"), (5, "E"));
                Code(row, steel, b, "SeisCode", 190, NoYes);
                Code(row, steel, b, "SeisLoad", 194, NoYes);
                Number(row, steel, b, "ImpFactor", 24);
                Number(row, steel, b, "SystemRho", 32);
                Number(row, steel, b, "SystemSds", 40);
                Number(row, steel, b, "SystemR", 48);
                Number(row, steel, b, "SystemCd", 64);
                Number(row, steel, b, "Omega0", 56);
                Code(row, steel, b, "Provision", 202, Provisions);
                Code(row, steel, b, "AMethod", 206, (1, "Direct Analysis"), (2, "Effective Length"));
                Code(row, steel, b, "SOMethod", 210, (1, "General 2nd Order"), (2, "Amplified 1st Order"));
                Code(row, steel, b, "SRMethod", 214, (2, "Tau-b Fixed"), (1, "Tau-b Variable"));
                Number(row, steel, b, "NLCoeff", 218);
                // LRFD gives the resistance factors, ASD the safety factors 56 bytes on, in the same order (sap-vars v156:
                // OmegaTF 2 and OmegaVRolledI 1.5 sit where their order says).
                var asd = BitConverter.ToInt32(b, 202) == 2;
                foreach (var (key, at) in new[] { ("B", 226), ("C", 234), ("TY", 242), ("TF", 250), ("V", 258), ("VRolledI", 266), ("VT", 274) })
                    Number(row, steel, b, (asd ? "Omega" : "Phi") + key, asd ? at + 56 : at);
                Code(row, steel, b, "PlugWeld", 198, NoYes);
                Code(row, steel, b, "HSSWelding", 338, (1, "ERW"), (2, "SAW"));
                Code(row, steel, b, "HSSReduceT", 342, NoYes);
                Code(row, steel, b, "CheckDefl", 874, NoYes);
                foreach (var (key, at) in new[] { ("DLRat", 882), ("SDLAndLLRat", 890), ("LLRat", 898), ("TotalRat", 906), ("NetRat", 914) }) Number(row, steel, b, key, at);
            }
            const string concrete = "ConcretePreferences";
            if (model.Field(concrete)?.Field("Code")?.Text == "ACI 318-19" && Settings(concrete, 17, 1093) is { } c)
            {
                var row = Row("PREFERENCES - CONCRETE DESIGN - ACI 318-19");
                Code(row, concrete, c, "THDesign", 0, Envelopes);
                Number(row, concrete, c, "NumCurves", 12, whole: true);
                Number(row, concrete, c, "NumPoints", 16, whole: true);
                Code(row, concrete, c, "MinEccen", 36, NoYes);
                Code(row, concrete, c, "BCCDesign", 40, NoYes);
                Code(row, concrete, c, "IgnoreBPu", 44, NoYes);
                Code(row, concrete, c, "CTorsion", 52, NoYes);
                Number(row, concrete, c, "PatLLF", 857);
                Number(row, concrete, c, "UFLimit", 865);
                Code(row, concrete, c, "SeisCat", 112, (4, "D"), (5, "E"));
                foreach (var (key, at) in new[] { ("Rho", 120), ("Sds", 128), ("PhiT", 136), ("PhiCTied", 144), ("PhiCSpiral", 152), ("PhiV", 160), ("PhiVSeismic", 168), ("PhiVJoint", 176), ("TanTheta", 56) }) Number(row, concrete, c, key, at);
            }
            const string aluminum = "AluminumPreferences";
            if (model.Field(aluminum)?.Field("Code")?.Text == "AA 2015" && Settings(aluminum, 5, 461) is { } a)
            {
                var row = Row("PREFERENCES - ALUMINUM DESIGN - AA 2015");
                // The methods: SAP2000 26.3 kept table edits of these unchanged (v185 to v187), its API changed them
                // (sap-vars w010 to w012, preference items 14 to 16).
                Code(row, aluminum, a, "AMethod", 448, (1, "Direct Analysis"), (2, "Effective Length"));
                Code(row, aluminum, a, "SOMethod", 452, (1, "General 2nd Order"), (2, "Amplified 1st Order"));
                Code(row, aluminum, a, "SRMethod", 456, (2, "Tau-b Fixed"), (3, "No Modification"));
                Code(row, aluminum, a, "THDesign", 0, Envelopes);
                Number(row, aluminum, a, "SRatioLimit", 432);
                Code(row, aluminum, a, "Provision", 56, Provisions);
                Number(row, aluminum, a, "LatFact", 16);
                Code(row, aluminum, a, "UseLatFact", 24, NoYes);
                Code(row, aluminum, a, "Bridge", 28, NoYes);
                var asd = BitConverter.ToInt32(a, 56) == 2; // ASD: the safety factors 56 bytes on (sap-vars v182)
                foreach (var (key, at) in new[] { ("Ty", 60), ("Tr", 68), ("C", 76), ("Bo", 84), ("Br", 92), ("Vo", 100), ("Vr", 108) })
                    Number(row, aluminum, a, (asd ? "Omega" : "Phi") + key, asd ? at + 56 : at);
            }
            const string cold = "ColdFormedPreferences";
            if (model.Field(cold)?.Field("Code")?.Text == "AISI-16" && Settings(cold, 4, 481) is { } f)
            {
                var row = Row("PREFERENCES - COLD FORMED DESIGN - AISI-16");
                Code(row, cold, f, "THDesign", 0, Envelopes);
                Code(row, cold, f, "FrameType", 12, (2, "Braced Frame"), (1, "Moment Frame"));
                Number(row, cold, f, "SRatioLimit", 276);
                Code(row, cold, f, "SOMethod", 396, (1, "General 2nd Order"), (2, "Amplified 1st Order"));
                Code(row, cold, f, "Provision", 284, Provisions);
                Number(row, cold, f, "LatFact", 288);
                Code(row, cold, f, "UseLatFact", 296, NoYes);
                var asd = BitConverter.ToInt32(f, 284) == 2; // ASD: the safety factors 48 bytes on (sap-vars v194: OmegaTr 2, OmegaC 1.8, OmegaV 1.6)
                foreach (var (key, at) in new[] { ("Ty", 300), ("Tr", 308), ("C", 316), ("B", 324), ("BPipe", 332), ("V", 340) })
                    Number(row, cold, f, (asd ? "Omega" : "Phi") + key, asd ? at + 48 : at);
            }
            const string shell = "ConcreteShellEurocode2";
            if (model.Field("ConcreteShellPreferences")?.Field("Code")?.Text == "Eurocode 2-2004" && model.Field(shell) is { Format: 3, Items: [{ Kind: Kind.Raw, Bytes.Length: 56 } raw] })
            {
                var e = raw.Bytes;
                blocks[shell] = 0;
                var row = Row("PREFERENCES - CONCRETE SHELL DESIGN - EUROCODE 2-2004");
                Code(row, shell, e, "Country", 0, (1, "CEN Default"), (2, "United Kingdom"));
                foreach (var (key, at) in new[] { ("GammaS", 12), ("GammaC", 4), ("AlphaCC", 20), ("AlphaCT", 28) }) Number(row, shell, e, key, at);
                Code(row, shell, e, "CrackCond", 36, (1, "Program Determined"), (2, "Cracked"));
                Code(row, shell, e, "ShrDesMet", 40, (1, "Method 1"), (2, "Method 2"));
                Number(row, shell, e, "CotTheta", 44);
                Code(row, shell, e, "AddTenForce", 52, NoYes);
            }
            // ACI 350-20 shells: the design's time history choice is in the preferences' own record, the rest in the code's (DS13, 2026-12-24), before its list of design requests.
            if (model.Field("ConcreteShellPreferences") is { } shells && shells.Field("Code")?.Text == "ACI 350-20" && model.Field("ConcreteShellACI") is { Format: 1, Items: [{ Kind: Kind.Raw, Bytes.Length: 24 }, ..] } aci)
            {
                var row = Row("PREFERENCES - CONCRETE SHELL DESIGN - ACI 350-20");
                var main = shells.Items!.FindLastIndex(v => v.Kind == Kind.Raw);
                foreach (var item in SapDesign.Items("Concrete Shell", 'P', "ACI 350-20"))
                {
                    if (SapDesign.PlaceOf("Concrete Shell", 'P', "ACI 350-20", item.Name) is not { } p || p.Block == 0 && main < 0) continue;
                    var (record, own) = p.Block == 0 ? ("ConcreteShellPreferences", shells.Items[main].Bytes) : ("ConcreteShellACI", aci.Items[0].Bytes);
                    blocks[record] = p.Block == 0 ? main : 0;
                    if (own.Length < p.At + (p.Type == 'D' ? 8 : 4)) continue;
                    if (p.Type == 'D') { if (SapDesign.Sane(BitConverter.ToDouble(own, p.At))) Number(row, record, own, item.Name, p.At); }
                    else if (BitConverter.ToInt32(own, p.At) is var n && SapDesign.Words("Concrete Shell", 'P', "ACI 350-20", item.Name) is var words && n >= 1 && n <= words.Length)
                        Code(row, record, own, item.Name, p.At, words.Select((w, k) => ((long)k + 1, w)).ToArray());
                }
            }
            OtherCodePreferences("Steel", "AISC 360-16"); OtherCodePreferences("Concrete", "ACI 318-19"); OtherCodePreferences("Aluminum", "AA 2015"); OtherCodePreferences("Cold Formed", "AISI-16");
        }

        static readonly string[] Devices = ["Screen", "Printer", "Color Printer"];

        /// <summary>Options > Colors: three records each (screen, printer, colour printer; sap-vars v221 and v222 changed each
        /// on its own). The display colours are 36 whole numbers and five numbers; each colour's slot was proven by giving every
        /// colour a number of its own (sap-vars w001). Spring links are kept in two slots at once.</summary>
        void ColorOptions()
        {
            string[] displayRecords = ["Colors", "Colors2", "Colors3"];
            var display = new (string Key, int At, string? Or)[]
            {
                ("Points", 4, null), ("LinesFrame", 5, null), ("LinesFrmDL", 7, null), ("LinesCable", 8, null), ("LinesTendon", 9, null),
                ("SpringLinks", 21, "or 22 as well"), ("Restraints", 23, null), ("Releases", 24, null), ("Axes", 25, null), ("Text", 31, null),
                ("ShadowLines", 30, null), ("GuideLines", 32, null), ("Highlight", 33, null), ("Selection", 34, null), ("AreaFillBot", 10, null),
                ("AreaFillTop", 11, null), ("AreaFillSd", 12, null), ("AreaEdge", 13, null), ("SolidF1", 14, null), ("SolidF2", 15, null),
                ("SolidF3", 16, null), ("SolidF4", 17, null), ("SolidF5", 18, null), ("SolidF6", 19, null), ("SolidEdge", 20, null), ("Floor", 35, null),
                ("Background", 0, null), ("BGLowLeft", 1, null), ("BGLowRight", 2, null), ("BGUpRight", 3, null),
            };
            for (var d = 0; d < 3; d++)
            {
                if (model.Field(displayRecords[d]) is not { Format: 3, Items: [{ Kind: Kind.Raw, Bytes.Length: 188 } raw] }) continue;
                var b = raw.Bytes;
                var row = Row("OPTIONS - COLORS - DISPLAY");
                Add(row, "DeviceType", Devices[d], displayRecords[d]);
                foreach (var (key, at, or) in display)
                    Add(row, key, ColorOrNumber(BitConverter.ToInt32(b, at * 4)), $"{displayRecords[d]}.0 bytes {at * 4}-{at * 4 + 3}" + (or is null ? "" : $" ({or}: SAP2000 keeps the colour in both, sap-vars w001)"));
                Add(row, "Darkness", D64(b, 144), $"{displayRecords[d]}.0 bytes 144-151");
            }

            string[] contours = ["ContourColors", "ContourColors2", "ContourColors3"];
            string[] ratios = ["SteelColors", "SteelColors2", "SteelColors3"];
            for (var d = 0; d < 3; d++)
            {
                if (model.Field(contours[d]) is not { Items: not null } c || model.Field(ratios[d]) is not { Items: not null } r) continue;
                if (model.Field(displayRecords[d]) is not { Items: [{ Kind: Kind.Raw, Bytes.Length: 188 } raw] }) continue;
                var row = Row("OPTIONS - COLORS - OUTPUT");
                Add(row, "DeviceType", Devices[d], contours[d]);
                var colors = List(c, "Colors");
                for (var k = 0; k < colors.Count; k++) Add(row, "Contour" + (k + 1).ToString(CultureInfo.InvariantCulture), ColorOrNumber(colors[k].Number), $"{contours[d]}.Colors[{k}]");
                Add(row, "Transpare", N(At(c, 1).Double), contours[d] + ".1");
                var ratioColors = List(r, "Colors");
                for (var k = 0; k < ratioColors.Count; k++) Add(row, "Ratio" + (k + 1).ToString(CultureInfo.InvariantCulture), ColorOrNumber(ratioColors[k].Number), $"{ratios[d]}.Colors[{k}]");
                Add(row, "RatioNotD", ColorOrNumber(At(r, 3).Number), ratios[d] + ".3");
                Add(row, "RatioNotC", ColorOrNumber(At(r, 4).Number), ratios[d] + ".4");
                var values = List(r, "Ratios");
                for (var k = 1; k < values.Count; k++) Add(row, "RatioVal" + k.ToString(CultureInfo.InvariantCulture), N(values[k].Double), $"{ratios[d]}.Ratios[{k}]");
                var b = raw.Bytes;
                Add(row, "DFillPos", ColorOrNumber(BitConverter.ToInt32(b, 104)), $"{displayRecords[d]}.0 bytes 104-107");
                Add(row, "DFillNeg", ColorOrNumber(BitConverter.ToInt32(b, 108)), $"{displayRecords[d]}.0 bytes 108-111");
                // SAP2000 has the two range colours in two places (a new model: 9498256 and 9109504), and takes them so from its table (sap-vars v222: 1010 and 1011). Its export alone gives the
                // positive one for both, so an .sdb is read as it is and not as its export says (2026-12-31).
                Add(row, "DFillRPos", ColorOrNumber(BitConverter.ToInt32(b, 112)), $"{displayRecords[d]}.0 bytes 112-115");
                Add(row, "DFillRNeg", ColorOrNumber(BitConverter.ToInt32(b, 116)), $"{displayRecords[d]}.0 bytes 116-119");
            }
        }

        /// <summary>The thirteen items SAP2000's export lists are the record's first thirteen texts, in the same order
        /// (save PI1 of 2026-12-23, a different word typed in each). An empty one is exported with no data.</summary>
        void ProjectInformation()
        {
            if (model.Field("ProjectInfo") is not { Items.Count: > 0 } info) return;
            var texts = Items(info);
            for (var i = 0; i < CsiProMax.Model.ProjectInformation.SapItems.Count; i++)
            {
                var row = Row("PROJECT INFORMATION");
                Add(row, "Item", CsiProMax.Model.ProjectInformation.SapItems[i], "fixed");
                if (texts[i].Text.Length > 0) Add(row, "Data", texts[i].Text, "ProjectInfo." + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            // The rows added by the user follow, in the form's order (PI2).
            if (model.Field("ProjectInfoByUser") is { } own)
                foreach (var r in Items(own))
                {
                    var row = Row("PROJECT INFORMATION");
                    Add(row, "Item", r.Items![0].Text, "ProjectInfoByUser.0");
                    if (r.Items[1].Text.Length > 0) Add(row, "Data", r.Items[1].Text, "ProjectInfoByUser.1");
                }
        }

        /// <summary>What the file has and the Engine keeps in it, but has no table of SAP2000's for yet: said, so nobody takes it as
        /// missing (F4, 2027-01-02).</summary>
        void KeptOnly()
        {
            void Said(string list, string one, string many)
            {
                var n = List(model, list).Count;
                if (n > 0) notes.Add(n == 1 ? $"{one} stays in the file as it is and is not shown." : $"{n} {many} stay in the file as they are and are not shown.");
            }
            Said("ReferenceLines", "A reference line of an older version", "reference lines of an older version");
        }

        /// <summary>Draw > Draw/Edit General Reference Line (sap-kinds-am R01 and sap-kind-abcm S00-C1, SAP2000 26.3,
        /// 2026-12-06): the line's coordinate system, discretization, colour and visibility, its plan points and its
        /// elevation points (S along the line, Z), each with curve type None, the only one the saves showed.</summary>
        void ReferenceLines()
        {
            var all = List(model, "GeneralReferenceLines");
            var systems = List(model, "CoordSystems");
            for (var i = 0; i < all.Count; i++)
            {
                var l = all[i];
                var from = $"GeneralReferenceLines[{i}]";
                var name = l.Field("Name")!.Text;
                var row = Row("GENERAL REFERENCE LINE 01 - GENERAL");
                Add(row, "GRLName", name, from + ".Name");
                Add(row, "CoordSys", Name(systems, At(l, 2).Number, $"Reference line {name}'s coordinate system"), from + ".2 -> CoordSystems");
                Add(row, "DiscLength", N(l.Field("DiscLength")!.Double), from + ".DiscLength");
                Add(row, "DiscAngle", N(l.Field("DiscAngle")!.Double), from + ".DiscAngle");
                Add(row, "Color", Color($"Reference line {name}", l.Field("Color")!.Number), from + ".Color");
                Add(row, "Visible", Yes(l.Field("Visible")!.Number), from + ".Visible");
                var plan = List(l, "PlanPoints");
                for (var k = 0; k < plan.Count; k++)
                {
                    var p = Row("GENERAL REFERENCE LINE 02 - PLAN POINTS");
                    Add(p, "GRLName", name, from + ".Name");
                    Add(p, "X", N(plan[k].Field("X")!.Double), $"{from}.PlanPoints[{k}].X");
                    Add(p, "Y", N(plan[k].Field("Y")!.Double), $"{from}.PlanPoints[{k}].Y");
                    Curve(p, plan[k], $"{from}.PlanPoints[{k}]");
                }
                var elevation = List(l, "ElevationPoints");
                for (var k = 0; k < elevation.Count; k++)
                {
                    var p = Row("GENERAL REFERENCE LINE 03 - ELEVATION POINTS");
                    Add(p, "GRLName", name, from + ".Name");
                    Add(p, "S", N(elevation[k].Field("S")!.Double), $"{from}.ElevationPoints[{k}].S");
                    Add(p, "Z", N(elevation[k].Field("Z")!.Double), $"{from}.ElevationPoints[{k}].Z");
                    Curve(p, elevation[k], $"{from}.ElevationPoints[{k}]");
                }
                // A point's curve (DD2, 2026-12-23: GR6's plan point with a Circular Curve of radius 4, GR30's elevation point with a
                // Highway Curve of radius 6 and length 5): its kind, then its length and radius, after S.
                void Curve(List<(string Key, string Value, string From)> p, Value point, string at)
                {
                    var kind = point.Field("CurveType")!.Number;
                    Add(p, "CurveType", Word($"Reference line {name}'s curve type", kind, [(0, "None"), .. SdbEdits.ReferenceCurves.Select(c => ((long)c.Kind, c.Word))]), at + ".CurveType");
                    // Its values: learn-curve-parabolic, -bezier and -bspline of MD (2026-12-31).
                    foreach (var field in SdbEdits.ReferenceCurves.FirstOrDefault(c => c.Kind == kind).Fields ?? [])
                        Add(p, field, point.Field(field)!.Kind == RecordLayouts.Kind.Double ? N(point.Field(field)!.Double) : point.Field(field)!.Number.ToString(CultureInfo.InvariantCulture), $"{at}.{field}");
                }
            }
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
                // 1 Cartesian; 2 Cylindrical (S09b CSYS2, 2026-12-22), whose X lines are its R ones and Y lines its T ones, at angles.
                var cylindrical = At(cs, 1).Number == 2;
                Add(row, "Type", Word($"Coordinate system {name} type", At(cs, 1).Number, (1, "Cartesian"), (2, "Cylindrical"), (3, "General")), from + ".1");
                foreach (var f in new[] { "X", "Y", "Z", "AboutZ", "AboutY", "AboutX" }) Add(row, f, N(cs.Field(f)!.Double), $"{from}.{f}");
                // A general system's lines (F5 GEN1, 2026-12-22). A Cartesian one keeps its plan lines here too, and SAP2000 has no row for those.
                if (At(cs, 1).Number == 3)
                    foreach (var (line, g) in List(cs, "GeneralGrids").Select((x, n) => (x, n)).Where(x => x.x.Class is not null))
                    {
                        var at = $"{from}.GeneralGrids[{g}]";
                        var r = Row("GENERAL GRIDS");
                        Add(r, "CoordSys", name, from + ".Name");
                        Add(r, "GridID", line.Field("GridID")!.Text, at + ".GridID");
                        Add(r, "LineType", Word("General grid line type", At(line, 10).Number, (1, "Straight"), (2, "Arc")), at + ".10"); // F8 GC, 2026-12-22
                        foreach (var (k, field) in new[] { (4, "X1"), (5, "Y1"), (6, "X2"), (7, "Y2") }) Add(r, field, N(At(line, k).Double), $"{at}.{k}");
                        if (At(line, 10).Number == 2) { Add(r, "XC", N(At(line, 8).Double), at + ".8"); Add(r, "YC", N(At(line, 9).Double), at + ".9"); }
                        Add(r, "PrimaryGrid", At(line, 11).Number == 2 ? "No" : "Yes", at + ".11");
                        Add(r, "LineColor", Color("Grid line", line.Field("Color")!.Number), at + ".Color");
                        Add(r, "ColorByUser", Yes(At(line, 13).Number), at + ".13");
                        Add(r, "BubbleSize", N(At(line, 14).Double), at + ".14");
                        Add(r, "SwitchBub", Yes(At(line, 15).Number), at + ".15");
                        Add(r, "Visible", Yes(At(line, 19).Number), at + ".19");
                    }
                // A system turned General keeps its X, Y and Z lines in the file, and SAP2000's tables no longer show them (F8b, S5a, 2026-12-22).
                if (At(cs, 1).Number == 3) continue;
                var first = true;
                foreach (var (axis, list) in new[] { (cylindrical ? "R" : "X", "XGrids"), (cylindrical ? "T" : "Y", "YGrids"), ("Z", "ZGrids") })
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
                        Add(r, axis == "T" ? "TAngle" : "XRYZCoord", N(guide.Field("Coordinate")!.Double), at + ".Coordinate");
                        // Line type, shown or not and the bubble's end (sap-vars v131: Secondary, not visible, at the start).
                        Add(r, "LineType", Word("Grid line type", At(guide, 11).Number, (1, "Primary"), (2, "Secondary")), at + ".11");
                        Add(r, "LineColor", Color("Grid line", guide.Field("Color")!.Number), at + ".Color");
                        Add(r, "Visible", Yes(At(guide, 19).Number), at + ".19");
                        // Field 15 decides it: a line added in SAP2000's Grids form has 16 = 2 whatever its end, and 15 = 1 is exported
                        // Start (sap-writer-z z003g); on every older sample 16 went with 15.
                        // An X line with 15 = 1 and 16 = 2, as the Engine once wrote it, is exported End: its end is field 16 (NP5, 2026-12-24).
                        // SAP2000 20 has no field 16: 15 decides there for every line (2026-12-30).
                        Add(r, "BubbleLoc", axis == "X" && !At(guide, 16).Absent ? Word("Grid bubble place", At(guide, 16).Number, (1, "Start"), (2, "End")) : Word("Grid bubble place", At(guide, 15).Number, (1, "Start"), (0, "End")), at + (axis == "X" ? ".16" : ".15"));
                        // The system's bubble size is given on its first grid line (sap-vars v131: 3.25).
                        // Whether all lines are shown is a flag of the system, given on its first line (sap-vars w003: No is 0).
                        if (first) Add(r, "AllVisible", Yes(At(cs, 34).Number), from + ".34");
                        if (first) Add(r, "BubbleSize", N(cs.Field("BubbleSize")!.Double), from + ".BubbleSize");
                        first = false;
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
                var typeWord = Word($"Material {name} type", type, (1, "Steel"), (2, "Concrete"), (3, "Other"), (4, "Aluminum"), (5, "ColdFormed"), (6, "Rebar"), (7, "Tendon"), (9, "Soil")); // 9: learn-soils (2026-12-31); 3: big test Model-B (2026-12-05); 4 and 5: SC1e (2026-12-23)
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
                // A temperature-dependent material (P4 save, 2026-12-14) keeps its whole block of properties once per
                // temperature: the first in the record itself, the others in MoreTemperatures (S_Material@2's F/E). SAP2000
                // lists the temperatures in table 01T and gives each block's rows with Temp, in the same order.
                var temps = List(m, "Temperatures");
                var more = m.Field("MoreTemperatures")?.Items ?? [];
                if (temps.Count != 1) { notes.Add($"Material {name} has {temps.Count} temperatures in its first list; its mechanical properties are left out."); continue; }
                var blocks = new List<(Value H, int Off, string HFrom, Value T, string At)> { (m, 0, from, temps[0], from + ".Temperatures[0]") };
                for (var k = 0; k < more.Count; k++) blocks.Add((more[k], 10, $"{from}.MoreTemperatures[{k}]", more[k].Field("MT")!, $"{from}.MoreTemperatures[{k}].MT"));
                var byTemp = m.Field("TempDepend")!.Number != 0;
                if (byTemp)
                    foreach (var bl in blocks)
                    {
                        var r = Row("MATERIAL PROPERTIES 01T - MATERIAL TEMPERATURES");
                        Add(r, "Material", name, from + ".Name");
                        Add(r, "Temp", N(bl.T.Field("Temperature")!.Double), bl.At + ".Temperature");
                    }
                foreach (var (h, off, hf, t, at) in blocks)
                {
                // The coupled model, for the type's table: 1 none, 2 von Mises, 3 modified Darwin-Pecknold (sap-vars v110 to v112).
                // A file older than SAP2000 22 has none.
                var coupled = At(h, 22 - off).Absent ? null : Word($"Material {name} coupled model", At(h, 22 - off).Number, (1, "None"), (2, "Von Mises"), (3, "Modified Darwin-Pecknold"));
                void Temp(List<(string, string, string)> r) { if (byTemp) Add(r, "Temp", N(t.Field("Temperature")!.Double), at + ".Temperature"); }
                var mech = Row("MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES");
                Add(mech, "Material", name, from + ".Name");
                Temp(mech);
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
                        var s = h.Field("Steel")!;
                        var sf = hf + ".Steel";
                        var r = Row("MATERIAL PROPERTIES 03A - STEEL DATA");
                        Add(r, "Material", name, from + ".Name");
                        Temp(r);
                        foreach (var (k, f) in new[] { ("Fy", "Fy"), ("Fu", "Fu"), ("EffFy", "EffFy"), ("EffFu", "EffFu") }) Add(r, k, N(s.Field(f)!.Double), $"{sf}.{f}");
                        Add(r, "SSCurveOpt", CurveWord("Steel", name, s.Field("SSCurveOpt")!.Number, (1, "Simple")), sf + ".SSCurveOpt");
                        Add(r, "SSHysType", Word("Hysteresis", s.Field("SSHysType")!.Number, (1, "Kinematic"), (2, "Takeda")), sf + ".SSHysType");
                        foreach (var (k, f) in new[] { ("SHard", "StrainHardening"), ("SMax", "StrainMax"), ("SRup", "StrainRupture"), ("FinalSlope", "FinalSlope") }) Add(r, k, N(s.Field(f)!.Double), $"{sf}.{f}");
                        Add(r, "CoupModType", coupled, hf + "." + (22 - off));
                        acceptance = s.Field("Acceptance"); accFrom = sf + ".Acceptance";
                        break;
                    }
                    case 2:
                    {
                        var c = h.Field("Concrete")!;
                        var cf = hf + ".Concrete";
                        var r = Row("MATERIAL PROPERTIES 03B - CONCRETE DATA");
                        Add(r, "Material", name, from + ".Name");
                        Temp(r);
                        Add(r, "Fc", N(c.Field("Fc")!.Double), cf + ".Fc");
                        Add(r, "eFc", N(c.Field("EffFc")!.Double), cf + ".EffFc");
                        Add(r, "LtWtConc", Yes(c.Field("Lightweight")!.Number), cf + ".Lightweight");
                        if (c.Field("Lightweight")!.Number == 1) Add(r, "LtWtFact", N(c.Field("LightweightFactor")!.Double), cf + ".LightweightFactor"); // U07 (NPQ5, 2026-12-31): 0.83
                        Add(r, "SSCurveOpt", CurveWord("Concrete", name, c.Field("SSCurveOpt")!.Number, (1, "Simple"), (2, "Mander")), cf + ".SSCurveOpt");
                        Add(r, "SSHysType", Word("Hysteresis", c.Field("SSHysType")!.Number, (0, "Elastic"), (1, "Kinematic"), (2, "Takeda")), cf + ".SSHysType");
                        Add(r, "SFc", N(c.Field("StrainAtFc")!.Double), cf + ".StrainAtFc");
                        Add(r, "SCap", N(c.Field("UltimateStrain")!.Double), cf + ".UltimateStrain");
                        Add(r, "FinalSlope", N(c.Field("FinalSlope")!.Double), cf + ".FinalSlope");
                        Add(r, "FAngle", N(At(c, 23).Double), cf + ".23 (sap-vars v111)");
                        Add(r, "DAngle", N(At(c, 24).Double), cf + ".24 (sap-vars v111)");
                        Add(r, "CoupModType", coupled, hf + "." + (22 - off));
                        // The concrete record has two acceptance criteria: the first is empty, the second is the one
                        // the export gives (its 41st field).
                        acceptance = At(c, 41); accFrom = cf + ".41";
                        break;
                    }
                    case 6:
                    {
                        var s = h.Field("Rebar")!;
                        var sf = hf + ".Rebar";
                        var r = Row("MATERIAL PROPERTIES 03E - REBAR DATA");
                        Add(r, "Material", name, from + ".Name");
                        Temp(r);
                        foreach (var (k, f) in new[] { ("Fy", "Fy"), ("Fu", "Fu"), ("EffFy", "EffFy"), ("EffFu", "EffFu") }) Add(r, k, N(s.Field(f)!.Double), $"{sf}.{f}");
                        Add(r, "SSCurveOpt", Word("Rebar stress-strain curve", s.Field("SSCurveOpt")!.Number, (1, "Simple")), sf + ".SSCurveOpt");
                        Add(r, "SSHysType", Word("Hysteresis", s.Field("SSHysType")!.Number, (1, "Kinematic")), sf + ".SSHysType");
                        Add(r, "SHard", N(s.Field("StrainHardening")!.Double), sf + ".StrainHardening");
                        Add(r, "SCap", N(s.Field("StrainCap")!.Double), sf + ".StrainCap");
                        Add(r, "FinalSlope", N(s.Field("FinalSlope")!.Double), sf + ".FinalSlope");
                        Add(r, "UseCTDef", Yes(s.Field("UseCaltransDef")!.Number), sf + ".UseCaltransDef");
                        Add(r, "CoupModType", coupled, hf + "." + (22 - off));
                        acceptance = s.Field("Acceptance"); accFrom = sf + ".Acceptance";
                        break;
                    }
                    case 4:
                    {
                        // SC1e's SC alumin (6061-T6, 2026-12-23). The record's names Fcy, Fty and Ftu hold the export's Ftu, Fty and
                        // Fcy, in that order (SdbEdits.AddLibraryMaterial); the alloy is shown with its temper.
                        var s = h.Field("Aluminum")!;
                        var sf = hf + ".Aluminum";
                        var r = Row("MATERIAL PROPERTIES 03C - ALUMINUM DATA");
                        Add(r, "Material", name, from + ".Name");
                        Temp(r);
                        Add(r, "AlumType", Word($"Material {name} aluminum type", s.Field("AlloyType")!.Number, (1, "Wrought"), (2, "Cast")), sf + ".AlloyType");
                        var temper = string.Concat(new[] { s.Field("Temper")!.Text, At(s, 3).Text }.Where(t => t != "~NothingString~"));
                        Add(r, "Alloy", s.Field("Alloy")!.Text + (temper.Length > 0 ? "-" + temper : ""), $"{sf}.Alloy, {sf}.Temper and {sf}.3");
                        foreach (var (k, f) in new[] { ("Fcy", "Ftu"), ("Fty", "Fty"), ("Ftu", "Fcy"), ("Fsu", "Fsu") }) Add(r, k, N(s.Field(f)!.Double), $"{sf}.{f}");
                        Add(r, "SSHysType", Word("Hysteresis", s.Field("SSHysType")!.Number, (1, "Kinematic")), sf + ".SSHysType");
                        Add(r, "CoupModType", coupled, hf + "." + (22 - off));
                        acceptance = s.Field("Acceptance"); accFrom = sf + ".Acceptance";
                        break;
                    }
                    case 5:
                    {
                        // SC1e's SC cold (A653 SQ Grade 33, 2026-12-23).
                        var s = h.Field("ColdFormed")!;
                        var sf = hf + ".ColdFormed";
                        var r = Row("MATERIAL PROPERTIES 03D - COLD FORMED DATA");
                        Add(r, "Material", name, from + ".Name");
                        Temp(r);
                        foreach (var k in new[] { "Fy", "Fu" }) Add(r, k, N(s.Field(k)!.Double), $"{sf}.{k}");
                        Add(r, "SSHysType", Word("Hysteresis", s.Field("SSHysType")!.Number, (1, "Kinematic")), sf + ".SSHysType");
                        Add(r, "CoupModType", coupled, hf + "." + (22 - off));
                        acceptance = s.Field("Acceptance"); accFrom = sf + ".Acceptance";
                        break;
                    }
                    case 7:
                    {
                        var s = h.Field("Tendon")!;
                        var sf = hf + ".Tendon";
                        var r = Row("MATERIAL PROPERTIES 03F - TENDON DATA");
                        Add(r, "Material", name, from + ".Name");
                        Temp(r);
                        Add(r, "Fy", N(s.Field("Fy")!.Double), sf + ".Fy");
                        Add(r, "Fu", N(s.Field("Fu")!.Double), sf + ".Fu");
                        Add(r, "SSCurveOpt", Word("Tendon stress-strain curve", s.Field("SSCurveOpt")!.Number, (2, "270 ksi")), sf + ".SSCurveOpt");
                        Add(r, "SSHysType", Word("Hysteresis", s.Field("SSHysType")!.Number, (1, "Kinematic")), sf + ".SSHysType");
                        Add(r, "FinalSlope", N(s.Field("FinalSlope")!.Double), sf + ".FinalSlope");
                        Add(r, "CoupModType", coupled, hf + "." + (22 - off));
                        acceptance = s.Field("Acceptance"); accFrom = sf + ".Acceptance";
                        break;
                    }
                    case 3:
                    {
                        // Other (big test Model-B: "Default Material" and "Unknown", both Takeda): the hysteresis is the
                        // whole number in bytes 4-7 of the first field (2, as concrete's Takeda). The two angles are 0
                        // in every save (SC1e too), so they are read in a concrete's order.
                        var o = h.Field("Other")!;
                        var of = hf + ".Other";
                        var r = Row("MATERIAL PROPERTIES 03G - OTHER DATA");
                        Add(r, "Material", name, from + ".Name");
                        Temp(r);
                        Add(r, "SSHysType", Word("Hysteresis", BitConverter.ToInt32(At(o, 0).Bytes, 4), (0, "Elastic"), (1, "Kinematic"), (2, "Takeda")), of + ".0 bytes 4-7");
                        Add(r, "FAngle", N(At(o, 2).Double), of + ".2");
                        Add(r, "DAngle", N(At(o, 3).Double), of + ".3");
                        Add(r, "CoupModType", coupled, hf + "." + (22 - off));
                        acceptance = o.Field("Acceptance"); accFrom = of + ".Acceptance";
                        break;
                    }
                }

                // Coupled von Mises: the yield stress (the material record's 33rd field, 0-based); the export lists it for steel,
                // rebar and tendon, not for concrete.
                // A steel, rebar or tendon material whose coupled model is none has no row (sap-vars v110, v112).
                if (type is 1 or 4 or 5 or 6 or 7 && At(h, 22 - off).Number == 2)
                {
                    var r = Row("MATERIAL PROPERTIES 03J - COUPLED NONLINEAR VON MISES DATA");
                    Add(r, "Material", name, from + ".Name");
                    // The yield stress shown is the material's expected yield (EffFy; a tendon's Fy), not the number kept
                    // after the hardening fields: when those are edited that number changes and the export's does not
                    // (sap-vars v113 to v115; on every other sample the two are equal).
                    var yield = type switch { 1 => h.Field("Steel")!.Field("EffFy")!, 4 => h.Field("Aluminum")!.Field("Ftu")!, 5 => h.Field("ColdFormed")!.Field("Fy")!, 6 => h.Field("Rebar")!.Field("EffFy")!, _ => h.Field("Tendon")!.Field("Fy")! };
                    Add(r, "YieldStress", N(yield.Double), hf + (type switch { 1 => ".Steel.EffFy", 4 => ".Aluminum.Ftu", 5 => ".ColdFormed.Fy", 6 => ".Rebar.EffFy", _ => ".Tendon.Fy" }));
                    // Hardening: one byte each (sap-vars v113 to v115).
                    // Each on/off byte is followed by its numbers, given only when on (sap-vars v113 to v115).
                    Add(r, "LinIsoHard", Yes(At(h, 25 - off).Number), hf + "." + (25 - off));
                    if (At(h, 25 - off).Number != 0) Add(r, "IsoHardMod", N(At(h, 26 - off).Double), hf + "." + (26 - off));
                    Add(r, "LinKinHard", Yes(At(h, 30 - off).Number), hf + "." + (30 - off));
                    if (At(h, 30 - off).Number != 0) Add(r, "KinHardMod", N(At(h, 31 - off).Double), hf + "." + (31 - off));
                    Add(r, "NLIsoSaHard", Yes(At(h, 27 - off).Number), hf + "." + (27 - off));
                    if (At(h, 27 - off).Number != 0)
                    {
                        Add(r, "UltStress", N(At(h, 28 - off).Double), hf + "." + (28 - off));
                        Add(r, "HardRate", N(At(h, 29 - off).Double), hf + "." + (29 - off));
                    }
                }

                if (h.Field("Damping") is { Items: not null } damping)
                {
                    var r = Row("MATERIAL PROPERTIES 06 - DAMPING PARAMETERS");
                    Add(r, "Material", name, from + ".Name");
                        Temp(r);
                    foreach (var (k, f) in new[] { ("ModalRatio", "ModalRatio"), ("VisMass", "ViscousMass"), ("VisStiff", "ViscousStiff"), ("HysMass", "HystereticMass"), ("HysStiff", "HystereticStiff") })
                        Add(r, k, N(damping.Field(f)!.Double), $"{hf}.Damping.{f}");
                }

                if (acceptance is { Items: not null })
                {
                    var r = Row("MATERIAL PROPERTIES 09 - ACCEPTANCE CRITERIA");
                    Add(r, "Material", name, from + ".Name");
                        Temp(r);
                    foreach (var (k, f) in new[] { ("IOTens", "IOTension"), ("LSTens", "LSTension"), ("CPTens", "CPTension"), ("IOComp", "IOCompression"), ("LSComp", "LSCompression"), ("CPComp", "CPCompression") })
                        Add(r, k, N(acceptance.Field(f)!.Double), $"{accFrom}.{f}");
                    // Ignore tension is a concrete setting, kept in the concrete record's own byte after its acceptance strains: SC1l's
                    // 35/45 has 1 there and the export says Yes, its 4000Psi 0 and No (2026-12-23).
                    // An Other material gives it as Yes or No (Model-B: No on both).
                    if (type == 3) Add(r, "IgnoreTens", Yes(acceptance.Field("IgnoreTension")!.Number), accFrom + ".IgnoreTension");
                    if (type == 2) Add(r, "IgnoreTens", Yes(At(h.Field("Concrete")!, 42).Number), hf + ".Concrete.42");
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

        // Frequency dependent link properties (NLLINKFDPROPARRAY@1, P1 CPM-FD1, pc-captures/tonight 2026-12-14): SAP2000's
        // .$2k gives one "01 - General" row each, its name, colour, GUID and notes. Only a link with the window's defaults
        // (no frequency points) is read; any other is left out and named, as its points are not learnt yet.
        void FdLinks()
        {
            var links = model.Field("FDLinkProperties")?.Items ?? [];
            for (var i = 0; i < links.Count; i++)
            {
                var l = links[i];
                var name = l.Field("Name")!.Text;
                if (SdbEdits.FdPoints(l) is not { } points) { notes.Add($"Frequency dependent link property {name} has a record of a form no save shows, so it is left out."); continue; }
                var from = $"FDLinkProperties[{i}]";
                var g = Row("LINK FREQUENCY DEPENDENT PROPERTIES 01 - GENERAL");
                Add(g, "Link", name, from + ".Name");
                Add(g, "Color", Color($"Frequency dependent link {name}", l.Field("Color")!.Number), from + ".Color");
                if (l.Field("Guid")!.Text is { Length: > 0 } guid) Add(g, "GUID", guid, from + ".Guid");
                if (l.Field("Notes")!.Text is { Length: > 0 } note) Add(g, "Notes", note, from + ".Notes");
                foreach (var p in points)
                {
                    // S14c (2026-12-22): one row a point.
                    var d = Row("LINK FREQUENCY DEPENDENT PROPERTIES 02 - DETAILS");
                    Add(d, "Link", name, from + ".Name");
                    var term = from + $".Terms[{Array.IndexOf(SdbEdits.FdDofs, p.Dof)}]";
                    var kind = SdbEdits.FdField(p.Dof); // V4: a rotation's are RotK and RotC; Y3b: U1R2's TransRotK and TransRotC
                    Add(d, "DOF", p.Dof, term);
                    Add(d, "Frequency", N(p.Frequency), term + ".1");
                    Add(d, kind + "K", N(p.K), term + ".2");
                    Add(d, kind + "C", N(p.C), term + ".3");
                }
            }
        }

        // Link properties (NLLINKPROPARRAY@5; SdbEdits.ReadLink says which saves showed each field). One whose record holds more than the
        // fields say is left out and named.
        void Links()
        {
            var links = model.Field("LinkProperties")?.Items ?? [];
            for (var i = 0; i < links.Count; i++)
            {
                var l = links[i];
                var name = l.Field("Name")!.Text;
                if (SdbEdits.OlderLinkMark(l)) notes.Add($"Link property {name} holds a mark of older versions whose meaning is not known; the link is shown and the mark stays in the file.");
                if (SdbEdits.ReadLink(l) is not { } link) { notes.Add($"Link property {name} is of a kind whose fields are not learnt yet, so it is left out."); continue; }
                foreach (var (table, fields) in SdbEdits.LinkRows(name, link, Color($"Link {name}", link.Color)))
                {
                    var r = Row(table);
                    foreach (var (field, value, at) in fields) Add(r, field, value, $"LinkProperties[{i}].{at}");
                    if (table.EndsWith(" 01 - GENERAL", StringComparison.OrdinalIgnoreCase) && l.Field("Guid")!.Text is { Length: > 0 } guid) Add(r, "GUID", guid, $"LinkProperties[{i}].Guid"); // SC3a
                    if (table.EndsWith(" 01 - GENERAL", StringComparison.OrdinalIgnoreCase) && l.Field("Notes")?.Text is { Length: > 0 } note) Add(r, "Notes", note, $"LinkProperties[{i}].Notes");
                }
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
                // An auto select list (shape 12) gives only its name, shape and colour; its sections are in their own table
                // (sap-vars w014). AutoType (Steel on every sample) is not placed yet.
                if (shape == 12)
                {
                    Add(row, "Shape", "Auto Select", from + ".Shape (12)");
                    // SAP2000's tables have no starting section (Z6a and Z6b export the same): the Engine's own column, given only for a
                    // list that starts from a section chosen with Overwrite... (field 57's first byte), whose place ends field 56.
                    if ((At(s, 57).Number & 1) == 1 && At(s, 56).Kind == Kind.Double) Add(row, "StartSection", Name(sections, BitConverter.DoubleToInt64Bits(At(s, 56).Double) >> 32, $"Section {name}'s starting section"), from + ".56 bytes 4-7 -> FrameSections");
                    Add(row, "Color", Color($"Section {name}", s.Field("Color")!.Number), from + ".Color");
                    continue;
                }
                // A nonprismatic section (shape 14) gives its name, shape, colour and notes; its parts are in table 05, one record a part (B-sets-5, 2026-12-31: NPA).
                if (shape == NonprismaticShape)
                {
                    Add(row, "Shape", "Nonprismatic", from + ".Shape (14)");
                    Add(row, "Color", Color($"Section {name}", s.Field("Color")!.Number), from + ".Color");
                    if (At(s, 1).Text is { Length: > 0 } npGuid) Add(row, "GUID", npGuid, from + ".1");
                    if (s.Field("Notes")!.Text is { Length: > 0 } npNote) Add(row, "Notes", npNote, from + ".Notes");
                    continue;
                }
                // A steel joist (shape 15) gives only its name, shape and GUID in this table; its material, depth, unit weight
                // and capacities are in tables 10 and 11, from the joist list (SAP2000 26.3 save P1, JST1, 2026-12-14).
                if (shape == 15)
                {
                    Add(row, "Shape", "Joist", from + ".Shape (15)");
                    if (At(s, 1).Text is { Length: > 0 } joistGuid) Add(row, "GUID", joistGuid, from + ".1");
                    continue;
                }
                Add(row, "Material", Name(materials, s.Field("Material")!.Number, $"Section {name}'s material"), from + ".Material -> Materials");
                // 28: the Trapezoidal FSEC2 of the SAP2000 26.3 save P1 (2026-12-14).
                Add(row, "Shape", Word($"Section {name} shape", shape, (1, "I/Wide Flange"), (2, "Channel"), (3, "Tee"), (4, "Angle"), (5, "Double Angle"), (6, "Box/Tube"), (7, "Pipe"), (8, "Rectangular"), (9, "Circle"), (10, "General"), (11, "Double Channel"), (23, "Built Up I"), (13, "SD Section"), (28, "Trapezoidal"),
                    // P6, P9 and P10 (pc-captures/sap-forms, 2026-12-14).
                    (17, "Cold Formed C"), (19, "Cold Formed Z"), (20, "Cold Formed L"), (22, "Cold Formed Hat"), (29, "Cold Formed Box"), (30, "Cold Formed Pipe"), (31, "Cold Formed I"), (32, "Cold Formed T")), from + ".Shape"); // 6: big test Model-B; 2 to 4: P4 2026-12-14
                // The dimensions each shape's row gives, as the export writes them.
                string[] dims = shape switch
                {
                    1 => ["T3", "T2", "Tf", "Tw", "T2b", "Tfb"],
                    2 or 3 or 4 or 5 or 6 or 11 => ["T3", "T2", "Tf", "Tw"],
                    7 => ["T3", "Tw"],
                    8 => ["T3", "T2"],
                    9 => ["T3"],
                    10 or 23 => ["T3", "T2"],
                    28 => ["T3", "T2", "T2b"],
                    _ => [],
                };
                foreach (var d in dims) Add(row, d.ToLowerInvariant(), N(s.Field(d)!.Double), $"{from}.{d}");
                var cold = SdbSave.ColdFormedCodes.FirstOrDefault(x => x.Value == shape).Key;
                if (cold is not null) foreach (var (k, at) in SdbSave.ColdFormedSizes(cold)) { var v = int.TryParse(at, out var i19) ? At(s, i19) : s.Field(at)!; Add(row, k, N(v.Double), $"{from}.{at}"); }
                // Two angles (5) or channels (11) back to back: t2 is the width over all and field 17 what stands between them; SAP2000's table
                // gives the width of one as well (its own double angle and double channel, 2026-12-31: opened as a 1 x 1 General until then).
                if (shape is 5 or 11)
                {
                    var gap = At(s, 17).Double;
                    Add(row, shape == 5 ? "SngAngWid" : "SngChnWid", N((s.Field("T2")!.Double - gap) / 2), from + ".T2, .17");
                    Add(row, "dis", N(gap), from + ".17");
                }
                if (shape is 1 or 2 or 3 or 4 or 5 or 6 or 11) Add(row, "FilletRadius", N(At(s, 18).Double), from + ".18 (sap-vars v120; a box's: 0 on Model-B; channel, tee, angle: P4)");
                foreach (var (k, f) in new[] { ("Area", "Area"), ("TorsConst", "J"), ("I33", "I33"), ("I22", "I22"), ("AS2", "As2"), ("AS3", "As3"), ("S33Top", "S33Top"), ("S33Bot", "S33Bot"),
                    ("S22Left", "S22Left"), ("S22Right", "S22Right"), ("Z33", "Z33"), ("Z22", "Z22"), ("R33", "R33"), ("R22", "R22"), ("Cw", "Cw") })
                    // SAP2000 20 kept one modulus an axis, before the plastic ones, and 0 in today's four (W18X50 of its own examples: 88.9 and 10.7).
                    Add(row, k, N(s.Field("As3")!.After is { Count: 2 } one && f.StartsWith("S", StringComparison.Ordinal) && s.Field(f)!.Double == 0 ? one[f.StartsWith("S33", StringComparison.Ordinal) ? 0 : 1].Double : s.Field(f)!.Double), $"{from}.{f}");
                // The product of inertia, centre of gravity offsets and shear centre eccentricities (sap-vars x008: a General
                // section with I23 0.001 and the four 0.01 to 0.04, set by table).
                foreach (var (k, at) in new[] { ("I23", 47), ("CGOffset3", 22), ("CGOffset2", 23), ("EccV2", 24), ("EccV3", 25) })
                    Add(row, k, N(At(s, at).Double), $"{from}.{at}");
                // A channel's Include Shear Center Offset in Analysis: field 76, 1 Yes (P5 CPM-C2 Yes, CPM-C4 No, 2026-12-14).
                if (shape is 2 or 17 or 22) Add(row, "IncludeSCAn", At(s, 76).Number != 0 ? "Yes" : "No", from + ".76");   // P5 CPM-C2/C4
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
                if (At(s, 1).Text is { Length: > 0 } guid) Add(row, "GUID", guid, from + ".1");
                if (s.Field("Notes")!.Text is { Length: > 0 } note) Add(row, "Notes", note, from + ".Notes");

                // A Cover Plated I's own table: its I with the overwritten yield stresses, then its plates (Z3 CPM-CP1 and
                // CPM-CP2, SAPSAVES26, 2026-12-23).
                if (shape == 23 && s.Field("Bridge")?.Field("Parts")?.Items is { } parts)
                    for (var k = 0; k < parts.Count; k++)
                    {
                        var p = parts[k];
                        var pf = $"{from}.Parts[{k}]";
                        var part = Row("FRAME SECTION PROPERTIES 07 - BUILT UP I");
                        var type = p.Field("Type")!.Number;
                        Add(part, "SectionName", name, from + ".Name");
                        Add(part, "ItemType", Word($"Section {name} part", type, (1, "I Section"), (2, "Top Cover Plate"), (3, "Bottom Cover Plate")), pf + ".Type");
                        if (type == 1)
                        {
                            Add(part, "ISection", Name(sections, p.Field("Section")!.Number, $"Section {name}'s I"), pf + ".Section -> FrameSections");
                            foreach (var (w, f) in new[] { ("FyTF", "FyTop"), ("FyW", "FyWeb"), ("FyBF", "FyBottom") })
                                if (p.Field(f)!.Double is > 0 and var fy) Add(part, w, N(fy), $"{pf}.{f}");
                            continue;
                        }
                        Add(part, "Material", Name(materials, p.Field("Material")!.Number, $"Section {name}'s cover plate"), pf + ".Material -> Materials");
                        Add(part, "Width", N(p.Field("Width")!.Double), pf + ".Width");
                        Add(part, "Thick", N(p.Field("Thick")!.Double), pf + ".Thick");
                    }

                if (s.Field("Concrete") is { Items: not null } c && s.Field("Shape")!.Number != 13) // of a drawn one SAP2000 shows only Check or Design, in its own table
                {
                    var cf = from + ".Concrete";
                    // Design type 2 is a beam, which has its own table and no column row (P1 LONGITUDAL BEAMS, x017, DC-T1).
                    var beam = At(c, 3).Number == 2;
                    var circular = c.Field("ReinfConfig")!.Number == 2;
                    var r = Row(beam ? "FRAME SECTION PROPERTIES 03 - CONCRETE BEAM" : "FRAME SECTION PROPERTIES 02 - CONCRETE COLUMN");
                    Add(r, "SectionName", name, from + ".Name");
                    Add(r, "RebarMatL", Name(materials, c.Field("RebarMatL")!.Number, $"Section {name}'s rebar material"), cf + ".RebarMatL -> Materials");
                    Add(r, "RebarMatC", Name(materials, c.Field("RebarMatC")!.Number, $"Section {name}'s rebar material"), cf + ".RebarMatC -> Materials");
                    if (beam) foreach (var (f, at) in new[] { ("TopCover", 4), ("BotCover", 5), ("TopLeftArea", 6), ("TopRghtArea", 8), ("BotLeftArea", 7), ("BotRghtArea", 9) }) Add(r, f, N(At(c, at).Double), $"{cf}.{at}");
                    else
                    {
                        Add(r, "ReinfConfig", Word($"Section {name} reinforcement", c.Field("ReinfConfig")!.Number, (1, "Rectangular"), (2, "Circular")), cf + ".ReinfConfig");
                        Add(r, "LatReinf", Word($"Section {name} lateral reinforcement", c.Field("LateralReinf")!.Number, (1, "Ties"), (2, "Spiral")), cf + ".LateralReinf");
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
                        Add(r, "ReinfType", At(c, 16).Number != 0 ? "Design" : "Check", cf + ".16 (sap-vars v121)");
                        if (!circular)
                        {
                            Add(r, "NumCBars2", c.Field("NumCBars2")!.Number.ToString(CultureInfo.InvariantCulture), cf + ".NumCBars2");
                            Add(r, "NumCBars3", c.Field("NumCBars3")!.Number.ToString(CultureInfo.InvariantCulture), cf + ".NumCBars3");
                        }
                    }
                }

                if (s.Field("TimeDependent") is { Items: not null } td)
                {
                    var r = Row("FRAME SECTION PROPERTIES 13 - TIME DEPENDENT");
                    Add(r, "SectionName", name, from + ".Name");
                    // A General section has no notional size: the export says None where the record keeps 0 (sap-vars x008).
                    if (shape == 10) Add(r, "TypeSize", "None", from + ".TimeDependent.TypeSize (None for a General section)");
                    else TimeDependent(r, td, from + ".TimeDependent");
                }
            }
        }

        /// <summary>The steel joists' own tables, 10 (general) and 11 (capacity per span), from the joist list, in the words
        /// SAP2000 26.3 exported JST1 (P1, 2026-12-14): JoistType 1 is Standard.</summary>
        void Joists()
        {
            var joists = List(model, "Joists");
            for (var i = 0; i < joists.Count; i++)
            {
                var j = joists[i];
                var from = $"Joists[{i}]";
                var name = j.Field("Name")!.Text;
                var row = Row("FRAME SECTION PROPERTIES 10 - STEEL JOIST GENERAL");
                Add(row, "SectionName", name, from + ".Name");
                // The material is the section record's: the joist's own field 1 is the place in name order when the joist was made, which
                // SAP2000 leaves as it was when materials are added (P1, P4, P10, DJ, 2026-12-23).
                var section = List(model, "FrameSections").Find(s => s.Field("Name")!.Text == name);
                if (section is not null) Add(row, "Material", Name(materials, section.Field("Material")!.Number, $"Joist {name}'s material"), "FrameSections.Material -> Materials");
                Add(row, "Color", Color($"Joist {name}", j.Field("Color")!.Number), from + ".Color");
                // 2: Envelope (P4 CPM-JENV, 2026-12-14), with its capacities and spans in this row and no table 11 rows.
                var envelope = j.Field("JoistType")!.Number == 2;
                Add(row, "JoistType", Word($"Joist {name} type", j.Field("JoistType")!.Number, (1, "Standard"), (2, "Envelope")), from + ".JoistType");
                Add(row, "Depth", N(j.Field("Depth")!.Double), from + ".Depth");
                Add(row, "UnitWt", N(j.Field("UnitWt")!.Double), from + ".UnitWt");
                Add(row, "AnalysisI33", N(j.Field("AnalysisI33")!.Double), from + ".AnalysisI33");
                if (envelope) foreach (var f in new[] { "MomCap", "ShearCap", "MinSpan", "MaxSpan" }) Add(row, f, N(j.Field(f)!.Double), $"{from}.{f}");
                var caps = List(j, "Capacities");
                for (var k = 0; k < caps.Count; k++)
                {
                    var c = caps[k];
                    var cf = $"{from}.Capacities[{k}]";
                    var r = Row("FRAME SECTION PROPERTIES 11 - STEEL JOIST DATA");
                    Add(r, "SectionName", name, from + ".Name");
                    foreach (var f in new[] { "SpanLength", "TLCap", "LLDeflCap", "I33" }) Add(r, f, N(c.Field(f)!.Double), $"{cf}.{f}");
                }
            }
        }

        /// <summary>A section's time-dependent size: the type (0 auto, 1 user), the automatic size factor (third field) and,
        /// for a user size, the size (fourth field) (sap-vars v026, v026b, v122, v122b).</summary>
        void TimeDependent(List<(string, string, string)> row, Value td, string from)
        {
            var type = td.Field("TypeSize")!.Number;
            Add(row, "TypeSize", Word("Time-dependent size", type, (0, "Auto"), (1, "User"), (2, "None")), from + ".TypeSize");
            Add(row, "AutoSFSize", N(At(td, 2).Double), from + ".2");
            if (type == 1) Add(row, "UserValSize", N(At(td, 3).Double), from + ".3");
        }

        // The named property sets (S01, 2026-12-22): SAP2000 writes the springs of released ends only.
        void NamedSets()
        {
            foreach (var (list, table, fields) in new[] { ("NamedFrameModifiers", "FRAME PROPERTY MODIFIER DEFINITIONS", SdbEdits.FrameModifierFields), ("NamedAreaModifiers", "AREA STIFFNESS MODIFIER DEFINITIONS", SdbEdits.AreaModifierFields) })
            {
                var sets = List(model, list);
                for (var i = 0; i < sets.Count; i++)
                {
                    var row = Row(table);
                    Add(row, "Name", sets[i].Field("Name")!.Text, $"{list}[{i}].Name");
                    var values = List(sets[i], "Modifiers");
                    for (var k = 0; k < fields.Length && k < values.Count; k++) Add(row, fields[k], N(values[k].Double), $"{list}[{i}].Modifiers[{k}]");
                }
            }
            var releases = List(model, "NamedFrameReleases");
            for (var i = 0; i < releases.Count; i++)
            {
                var from = $"NamedFrameReleases[{i}]";
                var row = Row("FRAME RELEASE DEFINITIONS");
                Add(row, "Name", releases[i].Field("Name")!.Text, from + ".Name");
                List<Value> codes = List(releases[i], "Releases"), springs = List(releases[i], "Springs");
                if (codes.Count != 6 || springs.Count != 12) continue;
                for (var end = 0; end < 2; end++)
                    for (var k = 0; k < 6; k++) Add(row, SdbEdits.ReleaseWords[k] + "IJ"[end], Yes(codes[k].Number >> end & 1), $"{from}.Releases[{k}]");
                for (var end = 0; end < 2; end++)
                    for (var k = 0; k < 6; k++)
                        if ((codes[k].Number >> end & 1) == 1) Add(row, "Stiff" + SdbEdits.ReleaseWords[k] + "IJ"[end], N(springs[k * 2 + end].Double), $"{from}.Springs[{k * 2 + end}]");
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
                // Shell, plane or asolid: the low whole number of field 12 (sap-vars v023, DB 2026-12-23), whose high whole number
                // is 1 on a plane or asolid without incompatible modes. The material angle is field 10 (DB-PN 15, DB-AS2 10):
                // SAP2000 kept a 1 the Engine wrote in the field once named MatAngle of a shell and exported 0 (NP5, 2026-12-24).
                var areaType = BitConverter.ToInt32(At(s, 12).Bytes, 0);
                var shell = areaType == 0;
                Add(row, "MatAngle", N(At(s, 10).Double), from + ".10");
                Add(row, "AreaType", Word($"Area section {name} kind", areaType, (0, "Shell"), (1, "Plane"), (2, "Asolid")), from + ".12 bytes 0-3");
                if (shell)
                {
                    // Plate-Thick 3 and Membrane 2: SAP2000's P15a (pc-captures/sap-forms/P15, 2026-12-15). A Plate-Thick has no
                    // DrillDOF in SAP2000's own tables (field 28 is 0).
                    var type = s.Field("Type")!.Number;
                    Add(row, "Type", Word($"Area section {name} type", type, (4, "Shell-Thin"), (1, "Shell-Thick"), (3, "Plate-Thick"), (2, "Membrane"), (6, "Plate-Thin"), (7, "Shell-Layered")), from + ".Type");
                    if (type is not (3 or 6 or 7)) Add(row, "DrillDOF", Yes(s.Field("DrillDOF")!.Number), from + ".DrillDOF (sap-vars v024)");
                }
                if (areaType == 1) Add(row, "Type", Word($"Area section {name} type", s.Field("Type")!.Number, (1, "Plane-Stress"), (2, "Plane-Strain")), from + ".Type");
                if (areaType == 2) Add(row, "Arc", N(At(s, 9).Double), from + ".9");
                else Add(row, "Thickness", N(s.Field("Thickness")!.Double), from + ".Thickness");
                if (!shell) Add(row, "InComp", Yes(1 - BitConverter.ToInt32(At(s, 12).Bytes, 4)), from + ".12 bytes 4-7");
                // Field 13 is 1 on every save, all in the global system (DB-AS, DB-AS2).
                if (areaType == 2) Add(row, "CoordSys", Word($"Area section {name} coordinate system", At(s, 13).Number, (1, "GLOBAL")), from + ".13");
                if (shell) Add(row, "BendThick", N(s.Field("BendThick")!.Double), from + ".BendThick");
                Add(row, "Color", Color($"Area section {name}", s.Field("Color")!.Number), from + ".Color");
                var mods = List(s, "Modifiers");
                for (var k = 0; areaType != 2 && k < modifiers.Length && k < mods.Count; k++) Add(row, modifiers[k], N(mods[k].Double), $"{from}.Modifiers[{k}]");
                if (At(s, 1).Text is { Length: > 0 } guid) Add(row, "GUID", guid, from + ".1");
                if (s.Field("Notes")!.Text is { Length: > 0 } note) Add(row, "Notes", note, from + ".Notes");

                // A layered shell's layers (S09 LAY1 and LAY2, 2026-12-22).
                var layers = List(s, "Layers");
                for (var k = 0; k < layers.Count; k++)
                {
                    var l = layers[k]; var lf = $"{from}.Layers[{k}]"; var what = $"Area section {name}'s layer {l.Field("Name")!.Text}";
                    var r = Row("AREA SECTION PROPERTY LAYERS");
                    Add(r, "Section", name, from + ".Name");
                    Add(r, "LayerName", l.Field("Name")!.Text, lf + ".Name");
                    Add(r, "Distance", N(l.Field("Distance")!.Double), lf + ".Distance");
                    Add(r, "Thickness", N(l.Field("Thickness")!.Double), lf + ".Thickness");
                    Add(r, "Type", Word(what + " type", l.Field("Type")!.Number, (1, "Shell"), (2, "Membrane"), (3, "Plate")), lf + ".Type");
                    Add(r, "NumIntPts", l.Field("NumPoints")!.Number.ToString(CultureInfo.InvariantCulture), lf + ".NumPoints");
                    Add(r, "Material", Name(materials, l.Field("Material")!.Number, what + "'s material"), lf + ".Material -> Materials");
                    Add(r, "MatAngle", N(l.Field("MatAngle")!.Double), lf + ".MatAngle");
                    Add(r, "MatBehave", Word(what + " behaviour", l.Field("Behavior")!.Number, (0, "Directional"), (1, "Coupled")), lf + ".Behavior");
                    foreach (var o in new[] { "S11", "S22", "S12" }) Add(r, o + "Opt", Word($"{what} {o}", l.Field(o)!.Number, (0, "Inactive"), (1, "Linear"), (2, "Nonlinear")), lf + "." + o);
                }

                // Design parameters: the rebar option is byte 10 of the 50 bytes from field 20 (0 default, 1 one layer) and
                // the rebar material the whole number at byte 46, 0 for none (sap-vars v021, v022); the layout gives each its
                // own field, so each has one place.
                if (!shell) continue; // a plane section has no design or time-dependent row (sap-vars v023)
                var p = Row("AREA SECTION PROPERTY DESIGN PARAMETERS");
                Add(p, "Section", name, from + ".Name");
                var rebar = s.Field("RebarMaterial")!.Number;
                Add(p, "RebarMat", rebar == 0 ? "None" : Name(materials, rebar, $"Area section {name}'s rebar material"), from + ".RebarMaterial -> Materials");
                Add(p, "RebarOpt", Word($"Area section {name} rebar option", s.Field("RebarOpt")!.Number, (0, "Default"), (1, "One Layer"), (2, "Two Layers")), from + ".RebarOpt");
                // Two Layers is 2, and the four doubles between the option and the material are the covers in the order of SAP2000's table:
                // SAP2000 26.3's own save and .$2k of one model with covers of 0.041, 0.052, 0.063 and 0.074 (PC check, 2026-12-30).
                // It lists Top 1 and Top 2 for one layer, and its form greys all of them for Default.
                if (s.Field("RebarOpt")!.Number is var layersOfBars and (1 or 2))
                    foreach (var cover in layersOfBars == 1 ? new[] { "CoverTop1", "CoverTop2" } : ["CoverTop1", "CoverTop2", "CoverBot1", "CoverBot2"])
                        Add(p, cover, N(s.Field(cover)!.Double), from + "." + cover);
                if (s.Field("TimeDependent") is { Items: not null } td)
                {
                    var r = Row("AREA SECTION PROPERTY - TIME DEPENDENT");
                    Add(r, "Section", name, from + ".Name");
                    TimeDependent(r, td, from + ".TimeDependent");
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
                Add(row, "InComp", Yes(s.Field("NoIncompatible")!.Number == 0 ? 1 : 0), from + ".NoIncompatible (NP3b)");
                Add(row, "Color", Color($"Solid property {name}", s.Field("Color")!.Number), from + ".Color");
                if (At(s, 1).Text is { Length: > 0 } guid) Add(row, "GUID", guid, from + ".1");
                if (s.Field("Notes") is { Text: { Length: > 0 } note }) Add(row, "Notes", note, from + ".Notes");
            }
        }

        // ---- objects ----

        bool IsCable(long place) => place >= 1 && place <= frames.Count && At(frames[(int)place - 1], 42).Number == 2;

        /// <summary>The added mass along a frame (Q3a, 2026-12-23: frames 214 and 215, 0.05 and 0.06), and along a cable, which
        /// is a frame in the file.</summary>
        void FrameMasses()
        {
            var all = Nested(model, "FrameMasses")?.Items ?? [];
            for (var i = 0; i < all.Count; i++)
            {
                if (all[i].Field("Frame") is not { } place || all[i].Field("MassPerLen") is not { } mass) continue;
                var (from, key) = ($"FrameMasses[{i}]", IsCable(place.Number) ? "Cable" : "Frame");
                var row = Row(key.ToUpperInvariant() + " ADDED MASS ASSIGNMENTS");
                Add(row, "Frame", Object(frames, place.Number, "Added mass's frame"), from + ".Frame -> Frames");
                if (key == "Cable") Add(row, "Cable", "Yes", "fixed: the object is a cable");
                Add(row, "MassPerLen", N(mass.Double), from + ".MassPerLen");
            }
        }

        /// <summary>Frame and area modifiers, one record per object with its place and the list of factors, as SdbEdits
        /// SetFrameModifiers/SetAreaModifiers write them (button test on Ahmed's pile model, 2026-12-05: the Engine's area
        /// modifiers did not read back).</summary>
        void ObjectModifiers()
        {
            foreach (var (listName, table, key, objects, names) in new[]
            {
                ("FrameModifiers", "FRAME PROPERTY MODIFIERS", "Frame", frames, new[] { "AMod", "AS2Mod", "AS3Mod", "JMod", "I22Mod", "I33Mod", "MassMod", "WeightMod" }),
                ("AreaModifiers", "AREA STIFFNESS MODIFIERS", "Area", areas, new[] { "f11", "f22", "f12", "m11", "m22", "m12", "v13", "v23", "MassMod", "WeightMod" }),
            })
            {
                var all = Nested(model, listName)?.Items ?? [];
                for (var i = 0; i < all.Count; i++)
                {
                    var r = all[i];
                    if (r.Field(key) is not { } place || r.Field("Modifiers") is null) continue;
                    var from = $"{listName}[{i}]";
                    // A cable is a frame in the file, and its table has three of the eight (SdbEdits.SetCableModifiers).
                    if (key == "Frame" && IsCable(place.Number))
                    {
                        var cable = Row("CABLE PROPERTY MODIFIERS");
                        Add(cable, "Frame", Object(objects, place.Number, "Cable modifiers' object"), from + ".Frame -> Frames");
                        Add(cable, "Cable", "Yes", "fixed: the object is a cable");
                        var eight = List(r, "Modifiers");
                        foreach (var (name, k) in new[] { ("AMod", 0), ("MassMod", 6), ("WeightMod", 7) }) if (k < eight.Count) Add(cable, name, N(eight[k].Double), $"{from}.Modifiers[{k}]");
                        continue;
                    }
                    var row = Row(table);
                    Add(row, key, Object(objects, place.Number, $"{key} modifiers' object"), from + "." + key + " -> " + key + "s");
                    var mods = List(r, "Modifiers");
                    for (var k = 0; k < names.Length && k < mods.Count; k++) Add(row, names[k], N(mods[k].Double), $"{from}.Modifiers[{k}]");
                }
            }
        }

        /// <summary>Joints, frames and areas are named elsewhere in the file by their 1-based place in their list.</summary>
        string? Object(List<Value> list, long n, string what) =>
            n >= 1 && n <= list.Count ? list[(int)n - 1].Field("Name")!.Text : Name([], n, what);

        void Joints()
        {
            var firstJoint = CsiProMax.S2k.SapUndeformed.FirstJoint(points.Select(p => p.Field("Name")!.Text));
            for (var i = 0; i < points.Count; i++)
            {
                var p = points[i];
                var from = $"Points[{i}]";
                var row = Row("JOINT COORDINATES");
                Add(row, "Joint", p.Field("Name")!.Text, from + ".Name");
                // One added through the API in cylindrical coordinates (sap-vars v082) or in another system (v083) is kept and exported as
                // GLOBAL, Cartesian. One given by table keeps its own system (field 28), its three numbers there (29 to 31) and
                // whether they are X, Y, Z or R, T, Z (32), beside its place in GLOBAL (C2b, 2026-12-23).
                var (system, round) = (At(p, 28).Number, At(p, 32).Number == 2);
                var own = system > 1 || round;
                Add(row, "CoordSys", own ? Name(List(model, "CoordSystems"), Math.Max(1, system), "A joint's coordinate system") : "GLOBAL", from + ".28 -> CoordSystems (C2b)");
                Add(row, "CoordType", round ? "Cylindrical" : "Cartesian", from + ".32 (C2b)");
                Add(row, "XorR", N(own ? At(p, 29).Double : p.Field("X")!.Double), from + (own ? ".29" : ".X"));
                Add(row, round ? "T" : "Y", N(own ? At(p, 30).Double : p.Field("Y")!.Double), from + (own ? ".30" : ".Y"));
                Add(row, "Z", N(own ? At(p, 31).Double : p.Field("Z")!.Double), from + (own ? ".31" : ".Z"));
                Add(row, "SpecialJt", Yes(At(p, 16).Number), from + ".16 (-1 = Yes, sap-vars v081)");
                foreach (var (field, value) in SapRecords.OfJoint(model, p, p.Field("Name")!.Text == firstJoint)) Add(row, field, value, from + ".12 to 14, UndeformedGeometry (UG1, UG3)");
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
            JointAssigns(jointPatterns);
        }

        /// <summary>A joint's local axes, merge number, added mass and joint pattern values (SdbEdits.JointAssigns; Q1p to Q1s, 2026-12-23).
        /// SAP2000's export has a row only for a joint that has one.</summary>
        void JointAssigns(List<Value> jointPatterns)
        {
            for (var i = 0; i < points.Count; i++)
            {
                if (!SdbEdits.IsJoint(points[i])) continue;
                var (from, name) = ($"Points[{i}]", points[i].Field("Name")!.Text);
                var (a, b, c, advanced) = SdbEdits.JointAngles(points[i]);
                if (a != 0 || b != 0 || c != 0 || advanced)
                {
                    var axes = Row("JOINT LOCAL AXES ASSIGNMENTS 1 - TYPICAL");
                    Add(axes, "Joint", name, from + ".Name");
                    Add(axes, "AngleA", N(a), from + ".22 bytes 0-7");
                    Add(axes, "AngleB", N(b), from + ".22 bytes 8-15");
                    Add(axes, "AngleC", N(c), from + ".22 bytes 16-23");
                    if (advanced) Add(axes, "AdvanceAxes", "Yes", from + ".22 bytes 24-27");
                }
                if (SdbEdits.MergeNumber(points[i]) is var merge and not 0)
                {
                    var row = Row("JOINT MERGE NUMBER ASSIGNMENTS");
                    Add(row, "Joint", name, from + ".Name");
                    Add(row, "MergeNumber", merge.ToString(CultureInfo.InvariantCulture), from + ".33 bytes 33-36");
                }
            }
            var masses = List(model, "JointMasses");
            for (var i = 0; i < masses.Count; i++)
            {
                var from = $"JointMasses[{i}]";
                var (system, kind) = SdbEdits.MassKind(masses[i]);
                if (kind is not (0 or 1)) { notes.Add($"{from}: a joint's added mass of kind {kind} is not read yet; left out."); continue; }
                var row = Row(kind == 1 ? SdbEdits.MassByWeightTable : SdbEdits.MassTable);
                Add(row, "Joint", Object(points, masses[i].Field("Point")!.Number, "Joint with added mass"), from + ".Point -> Points");
                Add(row, "CoordSys", system == -1 ? SdbEdits.MassLocal : Name(List(model, "CoordSystems"), system, "A joint's added mass's coordinate system"), from + ".3 bytes 0-3 -> CoordSystems");
                var keys = SdbEdits.MassFields(kind == 1);
                var six = List(masses[i], "Mass");
                for (var k = 0; k < 6 && k < six.Count; k++) Add(row, keys[k], N(six[k].Double), $"{from}.Mass[{k}]");
            }
            // A joint's springs (x054): the upper triangle of the 6 x 6 stiffness by columns, only the diagonal when they are uncoupled. They
            // were written and never read back, so a model's joint springs did not show in the Engine (every-command test on Model-B, 2026-12-23).
            var springs = List(model, "JointSprings");
            for (var i = 0; i < springs.Count; i++)
            {
                var from = $"JointSprings[{i}]";
                var given = List(springs[i], "Springs");
                if (given.Count != 21) { notes.Add($"{from}: a joint's springs of {given.Count} numbers are not read yet; left out."); continue; }
                var coupled = Enumerable.Range(0, 21).Any(k => !SdbEdits.SpringDiagonal.Contains(k) && given[k].Double != 0);
                var row = Row(coupled ? SdbEdits.CoupledSpringTable : SdbEdits.SpringTable);
                Add(row, "Joint", Object(points, springs[i].Field("Point")!.Number, "Joint with springs"), from + ".Point -> Points");
                var system = springs[i].Items![3].Number;
                Add(row, "CoordSys", system == -1 ? "Local" : Name(List(model, "CoordSystems"), system, "A joint's springs' coordinate system"), from + ".3 -> CoordSystems");
                foreach (var k in coupled ? Enumerable.Range(0, 21) : SdbEdits.SpringDiagonal) Add(row, SdbEdits.SpringFields[k], N(given[k].Double), $"{from}.Springs[{k}]");
            }
            var zones = List(model, "JointPanelZones");
            for (var i = 0; i < zones.Count; i++)
            {
                var from = $"JointPanelZones[{i}]";
                if (SdbEdits.PanelZoneRow(zones[i], n => Name(List(model, "LinkProperties"), n, "A panel zone's link property")) is not { } zone) { notes.Add($"{from}: a panel zone of a kind no save has shown; left out."); continue; }
                var row = Row(SdbEdits.PanelZoneTable);
                Add(row, "Joint", Object(points, zones[i].Field("Point")!.Number, "Joint with a panel zone"), from + ".Point -> Points");
                foreach (var (k, v) in zone) Add(row, k, v, from);
            }
            var values = List(model, "JointPatternValues");
            // Joint by joint, each with its patterns in order, as SAP2000's export has them (S9ug).
            foreach (var i in Enumerable.Range(0, values.Count).OrderBy(i => values[i].Field("Point")!.Number).ThenBy(i => values[i].Field("Pattern")!.Number))
            {
                var from = $"JointPatternValues[{i}]";
                var row = Row(SdbEdits.PatternValueTable);
                Add(row, "Joint", Object(points, values[i].Field("Point")!.Number, "Joint with a joint pattern value"), from + ".Point -> Points");
                Add(row, "Pattern", Name(jointPatterns, values[i].Field("Pattern")!.Number, "A joint's joint pattern"), from + ".Pattern -> JointPatterns");
                Add(row, "Value", N(values[i].Field("Value")!.Double), from + ".Value");
            }
        }

        /// <summary>Tendon sections (big test Model-B, 2026-12-05): material, area, colour, the eight modifiers. How the size is
        /// given, the model option and the prestress type are fields 5 to 7 (DB-T1 to DB-T4, 2026-12-23).</summary>
        void TendonSections()
        {
            var all = Nested(model, "TendonSections")?.Items ?? [];
            for (var i = 0; i < all.Count; i++)
            {
                var t = all[i];
                var from = $"TendonSections[{i}]";
                var row = Row("TENDON SECTION DEFINITIONS");
                Add(row, "TendonSect", t.Field("Name")!.Text, from + ".Name");
                Add(row, "ModelOpt", Word($"Tendon section {t.Field("Name")!.Text}'s model option", At(t, 6).Number, (1, "Loads"), (2, "Elements")), from + ".6");
                Add(row, "PreType", Word($"Tendon section {t.Field("Name")!.Text}'s prestress type", At(t, 7).Number, (1, "Prestress"), (2, "Post Tension")), from + ".7");
                Add(row, "Material", Name(materials, t.Field("Material")!.Number, $"Tendon section {t.Field("Name")!.Text}'s material"), from + ".Material -> Materials");
                Add(row, "Specify", At(t, 5).Number == 1 ? "Area" : "Diameter", from + ".5");
                Add(row, "Diameter", N(Math.Sqrt(4 * t.Field("Area")!.Double / Math.PI)), from + ".Area as a circle");
                Add(row, "Area", N(t.Field("Area")!.Double), from + ".Area");
                Add(row, "Color", Color($"Tendon section {t.Field("Name")!.Text}", t.Field("Color")!.Number), from + ".Color");
                var mods = List(t, "Modifiers");
                var keys = new[] { "AMod", "A2Mod", "A3Mod", "JMod", "I2Mod", "I3Mod", "MMod", "WMod" };
                for (var k = 0; k < keys.Length && k < mods.Count; k++) Add(row, keys[k], N(mods[k].Double), $"{from}.Modifiers[{k}]");
                Add(row, "GUID", t.Field("Guid")!.Text, from + ".Guid");
                if (t.Field("Notes")!.Text is { Length: > 0 } note && note != "~NothingString~") Add(row, "Notes", note, from + ".Notes");
            }
        }

        /// <summary>Cable sections (sap-kinds-am C01, SAP2000 26.3, 2026-12-06: PropCable.SetProp CAB1, A992Fy50, 0.001):
        /// material, area, colour, the eight modifiers. How the size is given (Specify) is field 5 (DB-CB3 by diameter, 2026-12-23);
        /// the diameter is that of a circle of the area.</summary>
        void CableSections()
        {
            var all = Nested(model, "CableSections")?.Items ?? [];
            for (var i = 0; i < all.Count; i++)
            {
                var c = all[i];
                var from = $"CableSections[{i}]";
                var name = c.Field("Name")!.Text;
                var row = Row("CABLE SECTION DEFINITIONS");
                Add(row, "CableSect", name, from + ".Name");
                Add(row, "Material", Name(materials, c.Field("Material")!.Number, $"Cable section {name}'s material"), from + ".Material -> Materials");
                Add(row, "Specify", At(c, 5).Number == 1 ? "Area" : "Diameter", from + ".5");
                Add(row, "Diameter", N(Math.Sqrt(4 * c.Field("Area")!.Double / Math.PI)), from + ".Area as a circle");
                Add(row, "Area", N(c.Field("Area")!.Double), from + ".Area");
                Add(row, "Color", Color($"Cable section {name}", c.Field("Color")!.Number), from + ".Color");
                var mods = List(c, "Modifiers");
                var keys = new[] { "AMod", "A2Mod", "A3Mod", "JMod", "I2Mod", "I3Mod", "MMod", "WMod" };
                for (var k = 0; k < keys.Length && k < mods.Count; k++) Add(row, keys[k], N(mods[k].Double), $"{from}.Modifiers[{k}]");
                if (c.Field("Guid")!.Text is { Length: > 0 } guid) Add(row, "GUID", guid, from + ".Guid");
                if (c.Field("Notes")!.Text is { Length: > 0 } note && note != "~NothingString~") Add(row, "Notes", note, from + ".Notes");
            }
        }

        /// <summary>Vehicles and vehicle classes (P1, pc-captures/tonight 2026-12-14): a standard vehicle by its type, with
        /// scale 1 when its record is the save's HL-93K; a class lists its vehicles by place, each with its scale.</summary>
        // Frame hinge properties: a Moment M3 hinge with SAP2000's Steel defaults (P9's CPM-H9) gives its rows in
        // SAP2000's words (SdbSave.DefaultHingeM3Rows); any other one, a generated hinge too, is left out and named.
        void HingeProperties()
        {
            var br = model.Field("BR");
            var hinges = br?.Field("HingeProperties")?.Items ?? [];
            for (var i = 0; i < hinges.Count; i++)
            {
                var h = SdbEdits.WidenedHinge(hinges[i]);
                var name = h.Field("Name")!.Text;
                // A hinge SAP2000 generated for a frame (P12: kind 2 at byte 7395 of the record) is its own, not input.
                if (SdbEdits.Generated(h)) continue;
                if (SdbEdits.KindOf(h) is { } kind)
                {
                    // One of the window's other hinge types with SAP2000's values (S10, 2026-12-22).
                    foreach (var (table, rows) in kind.Tables)
                        foreach (var fields in rows)
                        {
                            var r = Row(table);
                            Add(r, "HingeName", name, $"BR.HingeProperties[{i}].Name");
                            foreach (var (k, v) in SdbEdits.HingeKind.Fields(fields)) Add(r, k, v, $"BR.HingeProperties[{i}] as S10's {kind.What}");
                        }
                    continue;
                }
                if (SdbEdits.ReadHingeM3(h) is null && SdbEdits.ReadHingeRows(h, materials) is { } own)
                {
                    // Force controlled, interacting, fibre and parametric hinges with values of their own (Z1, Z2, 2026-12-23).
                    foreach (var (table, rows) in own.Tables)
                        foreach (var fields in rows)
                        {
                            var r = Row(table);
                            Add(r, "HingeName", name, $"BR.HingeProperties[{i}].Name");
                            foreach (var (k, v) in fields) Add(r, k, v, $"BR.HingeProperties[{i}] (Z1, Z2)");
                        }
                    continue;
                }
                if (SdbEdits.ReadHingeM3(h) is not { } m3) { notes.Add($"Hinge property {name} is not a Moment M3 hinge of known fields or one of SAP2000's default hinges; its fields are not learnt yet, so it is left out."); continue; }
                foreach (var (table, rows) in SdbSave.HingeM3Rows(m3))
                    foreach (var fields in rows)
                    {
                        var r = Row(table);
                        Add(r, "HingeName", name, $"BR.HingeProperties[{i}].Name");
                        if (fields[0].Key != "AssignHinge") Add(r, "AssignHinge", "No", "the Engine's tables' column (a hinge not made by Assign)");
                        foreach (var (k, v) in fields) Add(r, k, v, $"BR.HingeProperties[{i}] (P9 CPM-H9, S14a and S14b H1)");
                    }
            }
        }

        // Frames with a user-defined hinge (P12, 2026-12-14): Assign > Frame > Hinges' rows, the property assigned being the
        // one at the first place of its record (Y1c, 2026-12-23: 2 became 1 when the property before it went), the generated hinge at the second.
        void FrameHinges()
        {
            var br = model.Field("BR");
            var assigns = (br?.Field("FrameHinges") ?? br?.Items?.Where(v => v.Kind == Kind.Present).Select(v => v.Field("FrameHinges")).FirstOrDefault(v => v is not null))?.Items ?? [];
            var frames = model.Field("Frames")?.Items ?? [];
            var props = br?.Field("HingeProperties")?.Items ?? [];
            List<string>? caseNames = null;
            for (var i = 0; i < assigns.Count && i < frames.Count; i++)
            {
                var a = assigns[i];
                // SAP2000's default is Nonlinear Beam Column, not relative, 0.3 long: a frame of no hinges with it has no row, any other spread is one
                // (P19e, HA2d); 0 is a new frame of an analysed model (B01).
                if (a.Field("DistType") is not { } dt || dt.Number == 0) continue;
                var frame = frames[i].Field("Name")!.Text;
                var held = a.Field("Hinges")?.Items ?? [];
                var spread = SdbHingeSpread.Read(a);
                if (spread is null) { notes.Add($"Frame {frame}'s hinge distribution is of a kind no save shows; left out."); continue; }
                if (held.Count == 0 && (spread.IsDefault || spread.Placed)) continue;
                void Spread()
                {
                    var r0 = Row(SdbHingeSpread.Table);
                    Add(r0, "Frame", frame, $"Frames[{i}].Name");
                    foreach (var (field, value) in spread.Row()) Add(r0, field, value, $"BR.FrameHinges[{i}].DistType {spread.Type} and its last 38 bytes (HA2d)");
                }
                if (held.Count == 0) { Spread(); continue; }
                // Automatic hinges, which name no property (HA1, HA2 and P20e): a row each, or one for the frame where the program places them.
                if (held.TrueForAll(SdbEdits.IsAutoHinge))
                {
                    caseNames ??= [.. (model.Field("LoadCases")?.Items ?? []).Select(c => c.Field("Name")!.Text)];
                    var auto = held.Select(h => SdbAutoHinge.Read(h, caseNames)).ToList();
                    if (auto.Contains(null)) { notes.Add($"Frame {frame}'s automatic hinge has a choice no save shows; left out."); continue; }
                    Overwritten();
                    foreach (var h in spread.Placed ? auto : auto.Take(1))
                    {
                        var r = Row(h!.Table);
                        Add(r, "Frame", frame, $"Frames[{i}].Name");
                        foreach (var (field, value) in h.Row(spread.Placed)) Add(r, field, value, $"BR.FrameHinges[{i}].Hinges (HA2)");
                    }
                    continue;
                }
                if (dt.Number != 5 || held.Count == 0 || held.Any(h => h.Items?[0].Bytes is not { Length: 56 } b || BitConverter.ToInt32(b, 8) is not (6 or 0)))
                { notes.Add($"Frame {frame}'s hinges are not user-defined ones; they are not learnt yet, so they are left out."); continue; }
                // The property of each hinge: a generated one names the property it was made from.
                var sources = held.Select(h =>
                {
                    var k = BitConverter.ToInt32(h.Items![0].Bytes, 0);
                    if (k >= 1 && k <= props.Count && SdbEdits.Generated(props[k - 1])) k = SdbEdits.GeneratedFrom(props[k - 1]);
                    return k >= 1 && k <= props.Count ? props[k - 1] : null;
                }).ToList();
                if (sources.Contains(null)) { notes.Add($"Frame {frame}'s hinge names no hinge property; left out."); continue; }
                var from = $"BR.FrameHinges[{i}]";
                Overwritten();
                for (var n = 0; n < held.Count; n++)
                {
                    var r = Row("FRAME HINGE ASSIGNS 02 - USER DEFINED PROPERTIES");
                    Add(r, "Frame", frame, $"Frames[{i}].Name");
                    Add(r, "HgeDistrTyp", "User Defined", from + ".DistType 5");
                    Add(r, "AssignProp", sources[n]!.Field("Name")!.Text, from + $".Hinges[{n}] byte 0 (the hinge property's place)");
                    var at = SdbEdits.PlaceOf(held[n]);
                    Add(r, "SaveFibResp", at.Fibres ? "Yes" : "No", from + $".Hinges[{n}] last byte (NQ1)");
                    Add(r, "DistType", Word("Hinge location type", at.Kind, (1, "RelDist"), (2, "IEndOffset"), (3, "JEndOffset")), from + $".Hinges[{n}] byte 32");
                    Add(r, at.Kind == 1 ? "RelDist" : "DistFromEnd", N(at.Distance), from + $".Hinges[{n}] byte {(at.Kind == 1 ? 16 : 24)}");
                    Add(r, "LenOWType", Word("Hinge length overwrite", at.Over, (1, "None"), (2, "AbsLen"), (3, "RelLen")), from + $".Hinges[{n}] byte 36");
                    // SAP2000's own text says the kind of length but not the length.
                    if (at.Over is 2 or 3) Add(r, at.Over == 2 ? "LenOWAbs" : "LenOWRel", N(at.Length), from + $".Hinges[{n}] byte {(at.Over == 2 ? 48 : 40)}");
                }
                // Its hinge overwrites as SAP2000 exports them (HO1 to HO5, 2026-12-23): the length only with the division, the stiffness ratio only
                // where a hinge may drop load; then the kind of distribution.
                void Overwritten()
                {
                    var from = $"BR.FrameHinges[{i}]";
                    if (a.Field("Overwrites")?.Items is { Count: 5 } over)
                    {
                        static string YesNo(Value v) => v.Number != 0 ? "Yes" : "No";
                        var ro = Row("FRAME HINGE ASSIGNS 09 - HINGE OVERWRITES");
                        Add(ro, "Frame", frame, $"Frames[{i}].Name");
                        Add(ro, "AutoDivide", YesNo(over[0]), from + ".Overwrites 0");
                        if (over[0].Number != 0) { Add(ro, "RelLength", N(over[1].Double), from + ".Overwrites 1"); Add(ro, "UseHngLenOW", YesNo(over[2]), from + ".Overwrites 2"); }
                        Add(ro, "NoLoadDrop", YesNo(over[3]), from + ".Overwrites 3");
                        if (over[3].Number == 0) Add(ro, "LimNegStiff", N(over[4].Double), from + ".Overwrites 4");
                    }
                    Spread();
                }
            }
        }

        /// <summary>Moving Load Case Results Saved (S02, 2026-12-22), in SAP2000's own Bridge Response fields; SAP2000's export
        /// leaves the table out, so it is here only when it is not as a new model has it.</summary>
        void MovingResults()
        {
            if (model.Field("BR") is not { } br) return;
            var (cuts, level) = (br.Field("SectionCuts")!.Number, br.Field("RefinementLevel")!.Number);
            var (group, frames, reduce) = (br.Field("DisplacementGroup")?.Number ?? 1, br.Field("FrameCorrespondence")?.Number ?? 0, br.Field("Reduce")!.Number);
            var kept = br.Items![1].Bytes is { Length: 31 } b ? SdbEdits.MovingResultPlaces.ToDictionary(p => p.Field, p => (long)BitConverter.ToInt32(b, p.At)) : [];
            var with = SdbEdits.MovingResultCorrespondence.Where(p => br.Items![p.Block].Bytes is { } x && x.Length > p.At && x[p.At] == 1).Select(p => p.Field).ToList();
            if (cuts == 0 && level == 0 && group == 1 && frames == 0 && reduce == 0 && with.Count == 0 && kept.Values.All(k => k == 1)) return;
            var row = Row("BRIDGE RESPONSE");
            foreach (var f in SdbEdits.MovingResultGroups)
                if ((f == "Displs" ? group : kept.GetValueOrDefault(f, 1)) == 0) Add(row, f, "None", "0, not proven");
                else if (f == "Displs") Add(row, f, Name(List(model, "Groups"), group, "Moving Load Case Results Saved's displacement group"), "BR.DisplacementGroup -> Groups (W8)");
                else if (kept.TryGetValue(f, out var place) && place != 1) Add(row, f, Name(List(model, "Groups"), place, $"Moving Load Case Results Saved's group for {f}"), "BR.1 -> Groups (X10a, X10b, Y7a to Y7e)");
                else Add(row, f, "ALL", "ALL in every save");
            if (frames != 0) Add(row, "Correspond", "Yes", "BR.FrameCorrespondence (W8)");
            foreach (var f in with) Add(row, f, "Yes", "not proven");
            Add(row, "SectCut", Yes(cuts), "BR.SectionCuts");
            Add(row, "CalcMethod", level == 0 ? "Exact" : N(level), "BR.RefinementLevel");
            Add(row, "NegLoadsOK", Yes(reduce), "BR.Reduce (W8)");
        }

        /// <summary>The floor vibration excitation sets (S02's exset, 2026-12-22).</summary>
        void FloorVibrationSets()
        {
            var all = List(model, "FloorVibrations");
            for (var i = 0; i < all.Count; i++)
            {
                var (x, from) = (all[i], $"FloorVibrations[{i}]");
                var row = Row("FLOOR VIBRATION EXCITATION SETS");
                Add(row, "Name", x.Field("Name")!.Text, from + ".Name");
                Add(row, "Type", Word("Excitation type", x.Field("Type")!.Number, (1, "Walking")), from + ".Type");
                Add(row, "Ejoint", x.Field("ExcitationJoint")!.Text, from + ".ExcitationJoint");
                Add(row, "Rjoint", x.Field("ResponseJoint")!.Text, from + ".ResponseJoint");
                if (x.Field("Active")!.Number != 0) Add(row, "Function", x.Field("Function")!.Text, from + ".Function");
                Add(row, "ModalCase", x.Field("ModalCase")!.Text, from + ".ModalCase");
                Add(row, "Damping", N(x.Field("Damping")!.Double), from + ".Damping");
                Add(row, "LastFreq", N(x.Field("LastFrequency")!.Number), from + ".LastFrequency");
            }
        }

        void Vehicles()
        {
            var misc = model.Field("BridgeMisc");
            var vehicles = misc?.Field("Vehicles")?.Items ?? [];
            for (var i = 0; i < vehicles.Count; i++)
            {
                var v = vehicles[i];
                var type = v.Field("Type")!.Text;
                if (type == "GEN")
                {
                    // A general vehicle's loads as SAP2000 exports them (P2, P17b, S02).
                    var g = Row("VEHICLES 2 - GENERAL VEHICLES 1 - GENERAL");
                    Add(g, "VehName", v.Field("Name")!.Text, $"BridgeMisc.Vehicles[{i}].Name");
                    Add(g, "StayInLane", Yes(v.Field("StayInLane")!.Number), $"BridgeMisc.Vehicles[{i}].StayInLane (W4)");
                    var loads = List(v, "Axles");
                    for (var k = 0; k < loads.Count; k++)
                    {
                        var (at, code) = ($"BridgeMisc.Vehicles[{i}].Axles[{k}]", loads[k].Field("LoadType")!.Number);
                        var l = Row("VEHICLES 3 - GENERAL VEHICLES 2 - LOADS");
                        Add(l, "VehName", v.Field("Name")!.Text, $"BridgeMisc.Vehicles[{i}].Name");
                        Add(l, "LoadType", Word("Load length type", code, SdbEdits.LoadTypes), at + ".LoadType");
                        Add(l, "InterUnif", N(loads[k].Field("Uniform")!.Double), at + ".Uniform");
                        if (code != 2) Add(l, "InterAxle", N(loads[k].Field("Axle")!.Double), at + ".Axle");
                        if (code >= 3) Add(l, "InterMinD", N(loads[k].Field("MinDistance")!.Double), at + ".MinDistance");
                        if (code == 4 && loads[k].Field("MaxDistance")!.Double != 0) Add(l, "InterMaxD", N(loads[k].Field("MaxDistance")!.Double), at + ".MaxDistance");
                    }
                    continue;
                }
                var row = Row("VEHICLES 1 - STANDARD VEHICLES");
                Add(row, "VehName", v.Field("Name")!.Text, $"BridgeMisc.Vehicles[{i}].Name");
                Add(row, "Type", type, $"BridgeMisc.Vehicles[{i}].Type");
                var (scale, allowance) = SdbEdits.StandardVehicleHead(v);
                Add(row, "ScaleFactor", N(scale), $"BridgeMisc.Vehicles[{i}].2 bytes 5-8");
                if (allowance is > 0 and < 1000) Add(row, "DynAllow", N(allowance), $"BridgeMisc.Vehicles[{i}].2 bytes 9-16");
            }
            var classes = misc?.Field("VehicleClasses")?.Items ?? [];
            for (var i = 0; i < classes.Count; i++)
            {
                var items = classes[i].Field("Vehicles")?.Items ?? [];
                for (var k = 0; k < items.Count; k++)
                {
                    var from = $"BridgeMisc.VehicleClasses[{i}].Vehicles[{k}]";
                    var place = items[k].Field("Vehicle")!.Number;
                    var row = Row("VEHICLES 4 - VEHICLE CLASSES");
                    Add(row, "VehClass", classes[i].Field("Name")!.Text, $"BridgeMisc.VehicleClasses[{i}].Name");
                    Add(row, "VehName", place >= 1 && place <= vehicles.Count ? vehicles[(int)place - 1].Field("Name")!.Text : throw new InvalidDataException($"A vehicle class names vehicle {place}, which is not in the file."), from + ".Vehicle -> Vehicles");
                    Add(row, "ScaleFactor", N(items[k].Field("Scale")!.Double), from + ".Scale");
                }
            }
        }

        /// <summary>Lanes defined from frames (sap-kinds-am L01/L02, SAP2000 26.3, 2026-12-06): one row per frame, its
        /// offset and width, and the lane's discretization and colour (S02 of 2026-12-22, P23b). Its load group and edge
        /// types are Default and Interior in every save.</summary>
        void Lanes()
        {
            var all = model.Field("BridgeMisc")?.Field("Lanes")?.Items ?? [];
            for (var i = 0; i < all.Count; i++)
            {
                var lane = all[i];
                var name = lane.Field("Name")!.Text;
                var los = List(lane, "Frames");
                for (var k = 0; k < los.Count; k++)
                {
                    var from = $"BridgeMisc.Lanes[{i}].Frames[{k}]";
                    var row = Row("LANE DEFINITION DATA");
                    Add(row, "Lane", name, $"BridgeMisc.Lanes[{i}].Name");
                    Add(row, "LaneFrom", "Frame", "fixed: Frame on every lane SAP2000 26.3 made from frames (sap-kinds-am L01/L02)");
                    Add(row, "Frame", Name(frames, los[k].Field("Frame")!.Number, $"Lane {name}'s frame"), from + ".Frame -> Frames");
                    Add(row, "Width", N(los[k].Field("Width")!.Double), from + ".Width");
                    Add(row, "Offset", N(los[k].Field("Offset")!.Double), from + ".Offset");
                    var own = $"BridgeMisc.Lanes[{i}]";
                    var (span, disc) = (lane.Field("DiscSpan")!.Number, lane.Field("DiscLane")!.Number);
                    var group = lane.Field("LoadGroup")!.Number;
                    Add(row, "LoadGroup", group == 0 ? "Default" : Name(List(model, "Groups"), group, $"Lane {name}'s load group"), own + ".LoadGroup -> Groups (W4)");
                    if (k > 0) continue; // the rest is on the first frame's row (L02)
                    Add(row, "DiscAlong", N(lane.Field("DiscAlong")!.Double), own + ".DiscAlong");
                    Add(row, "DiscAcross", N(lane.Field("DiscAcross")!.Double), own + ".DiscAcross");
                    Add(row, "DiscSpan", Yes(span), own + ".DiscSpan");
                    if (span != 0) Add(row, "DiscSpanFac", N(lane.Field("DiscSpanFac")!.Double), own + ".DiscSpanFac");
                    Add(row, "DiscLane", Yes(disc), own + ".DiscLane");
                    if (disc != 0) Add(row, "DiscLaneFac", N(lane.Field("DiscLaneFac")!.Double), own + ".DiscLaneFac");
                    Add(row, "LeftType", Word($"Lane {name}'s left edge", lane.Field("LeftEdge")!.Number, (0, "Interior"), (1, "Exterior")), own + ".LeftEdge (W4)");
                    Add(row, "RightType", Word($"Lane {name}'s right edge", lane.Field("RightEdge")!.Number, (0, "Interior"), (1, "Exterior")), own + ".RightEdge (W12)");
                    Add(row, "Color", Color($"Lane {name}", lane.Field("Color")!.Number), own + ".Color");
                }
            }
        }

        static readonly (long, string)[] SegmentTypes = [(1, "Start of Tendon"), (3, "Linear"), (6, "Parabola End Point"), (7, "Parabola Intermediate Point"), (8, "Circle End Point"), (9, "Circle Intermediate Point")]; // 8, 9: Z5 TC1, 2026-12-23; // 3: sap-kinds-am T01

        /// <summary>A tendon's tables (big test Model-B, Ahmed's real model, 2026-12-05): its joints, its section (the
        /// frame's section number is the tendon section's place), the discretization length and its segments, the
        /// type and point of each in global coordinates.</summary>
        void Tendon(Value f, Value pt, string from, string name)
        {
            var c = Row("CONNECTIVITY - TENDON");
            Add(c, "Tendon", name, from + ".Name");
            Add(c, "JointI", Object(points, f.Field("JointI")!.Number, $"Tendon {name}'s joint"), from + ".JointI -> Points");
            Add(c, "JointJ", Object(points, f.Field("JointJ")!.Number, $"Tendon {name}'s joint"), from + ".JointJ -> Points");
            Add(c, "GUID", f.Field("Guid")!.Text, from + ".Guid");
            var a = Row("TENDON SECTION ASSIGNMENTS");
            Add(a, "Tendon", name, from + ".Name");
            Add(a, "TendonSect", Name(Nested(model, "TendonSections")?.Items ?? [], f.Field("Section")!.Number, $"Tendon {name}'s section"), from + ".Section -> TendonSections");
            // Its local axis angle, kept as a frame's: only a tendon turned has a row (S11 CPM-TN at 30, 2026-12-22).
            if (BitConverter.ToDouble(f.Items![34].Bytes, 0) is var turned && turned != 0)
            {
                var la = Row("TENDON LOCAL AXES ASSIGNMENTS 1 - TYPICAL");
                Add(la, "Tendon", name, from + ".Name");
                Add(la, "Angle", N(turned), from + ".34 bytes 0-7");
            }
            var g = Row("TENDON LAYOUT DATA 01 - GENERAL");
            Add(g, "Tendon", name, from + ".Name");
            Add(g, "MaxDiscLen", N(pt.Field("MaxDiscLength")!.Double), from + ".PTTendon.MaxDiscLength");
            if (pt.Field("LoadGroup") is { } loads) Add(g, "LoadGroup", Name(List(model, "Groups"), loads.Number, $"Tendon {name}'s load group"), from + ".PTTendon.LoadGroup -> Groups");
            var segments = List(pt, "Segments");
            for (var k = 0; k < segments.Count; k++)
            {
                var sg = segments[k];
                var sf = $"{from}.PTTendon.Segments[{k}]";
                var r = Row("TENDON LAYOUT DATA 02 - SEGMENTS");
                Add(r, "Tendon", name, from + ".Name");
                Add(r, "SegType", Word($"Tendon {name} segment type", sg.Field("Type")!.Number, SegmentTypes), sf + ".Type");
                Add(r, "XGlobal", N(sg.Field("X")!.Double), sf + ".X");
                Add(r, "YGlobal", N(sg.Field("Y")!.Double), sf + ".Y");
                Add(r, "ZGlobal", N(sg.Field("Z")!.Double), sf + ".Z");
            }
        }

        void Frames()
        {
            // SAP2000 writes the insertion point and end offset tables only when some frame has one other than the
            // default (centroid, no offsets), and then for every frame (Model-B: 185 rows; the samples: no table).
            static bool IsTendon(Value f) => f.Field("PTTendon") is { Items: not null } pt && pt.Field("Segments")?.Items is { Count: > 0 };
            // A cable is kept in the frames' list too: field 51 is 5 as on a tendon, with no tendon segments (sap-kinds-am C02).
            // A curved frame has 5 there too once SAP2000 has opened and saved it again (X2a, 2026-12-22), so field 42 tells
            // them apart: 0 straight, 1 curved, 2 a cable, 3 a tendon.
            static bool IsCable(Value f) => !IsTendon(f) && At(f, 42).Number == 2;
            string[] FixityForces = ["P", "V2", "V3", "T", "M2", "M3"];
            var fixities = (Nested(model, "FrameFixities")?.Items ?? []).Where(x => x.Field("Springs")?.Items is { Count: 12 }).ToDictionary(x => x.Field("Frame")!.Number, x => x.Field("Springs")!.Items!);
            // The frames' joint offsets (CK-all, 2026-12-31): a record for each frame ever given an insertion point, most of them all noughts.
            var moved = (Nested(model, "FrameOffsets")?.Items ?? []).Where(x => x.Class is not null).Select(x => (Frame: x.Field("Frame")!.Number, Of: SdbEdits.InsertionOffsets(x)))
                .Where(x => x.Of is { } o && o.I.Concat(o.J).Any(v => v != 0)).GroupBy(x => x.Frame).ToDictionary(g => g.Key, g => g.First().Of!.Value);
            var anyInsertion = frames.Any(f => !IsTendon(f) && !IsCable(f) && (At(f, 40).Number != 10 || At(f, SdbEdits.FTransform).Number == 0 || Mirrored(f))) || moved.Count > 0;
            static bool Mirrored(Value f) => At(f, SdbEdits.FMirror2).Number != 0 || At(f, SdbEdits.FMirror2 + 1).Number != 0;
            var anyOffset = frames.Any(f => !IsTendon(f) && !IsCable(f) && (At(f, 17).Bytes[2] != 0 || BitConverter.ToDouble(At(f, 17).Bytes, 3) != 0 || BitConverter.ToDouble(At(f, 17).Bytes, 11) != 0 || BitConverter.ToDouble(At(f, 17).Bytes, 19) != 0));
            for (var i = 0; i < frames.Count; i++)
            {
                var f = frames[i];
                var from = $"Frames[{i}]";
                var name = f.Field("Name")!.Text;
                // A tendon is kept in the frames' list, its tendon data holding segments (a frame's has none); SAP2000 writes it in the tendon tables.
                if (IsTendon(f)) { Tendon(f, f.Field("PTTendon")!, from, name); continue; }
                if (IsCable(f)) { Cable(f, from, name); continue; }
                var row = Row("CONNECTIVITY - FRAME");
                Add(row, "Frame", name, from + ".Name");
                Add(row, "JointI", Object(points, f.Field("JointI")!.Number, $"Frame {name}'s joint"), from + ".JointI -> Points");
                Add(row, "JointJ", Object(points, f.Field("JointJ")!.Number, $"Frame {name}'s joint"), from + ".JointJ -> Points");
                // Curved: the whole number before the curve's point count (11-extras: 1 on CURVED1, 0 on every straight frame).
                var curved = At(f, 42).Number != 0;
                Add(row, "IsCurved", curved ? "Yes" : "No", from + ".43");
                Add(row, "GUID", f.Field("Guid")!.Text, from + ".Guid");
                if (curved) FrameCurve(f, from, name);

                var mesh = Row("FRAME AUTO MESH ASSIGNMENTS");
                var meshBytes = At(f, 28).Bytes;
                Add(mesh, "Frame", name, from + ".Name");
                Add(mesh, "AutoMesh", Yes(At(f, 25).Number), from + ".25");
                Add(mesh, "AtJoints", Yes(At(f, 27).Number), from + ".27");
                Add(mesh, "AtFrames", Yes(meshBytes[0]), from + ".28 byte 0");
                Add(mesh, "NumSegments", I32(meshBytes, 1), from + ".28 bytes 1-4");
                Add(mesh, "MaxLength", D64(meshBytes, 5), from + ".28 bytes 5-12");
                Add(mesh, "MaxDegrees", D64(meshBytes, 21), from + ".28 bytes 21-28");

                // A curved frame has no design procedure or load transfer row (11-extras: CURVED1).
                if (!curved)
                {
                    var d = Row("FRAME DESIGN PROCEDURES");
                    Add(d, "Frame", name, from + ".Name");
                    Add(d, "DesignProc", Word($"Frame {name} design procedure", At(f, 52).Number, (1, "From Material"), (2, "From Material"), (7, "From Material"), (8, "From Material"), (9, "No Design"), (-9, "No Design")), from + ".52"); // 1 (steel frames), 9: big test Model-B
                    var t = Row("FRAME LOAD TRANSFER OPTIONS");
                    Add(t, "Frame", name, from + ".Name");
                    Add(t, "Transfer", At(f, 57).Bytes[64] == 0 ? "Yes" : "No", from + ".57 byte 64");
                }

                var a = Row("FRAME SECTION ASSIGNMENTS");
                Add(a, "Frame", name, from + ".Name");
                // The auto select list: the whole number in the first bytes of field 9, the list's place in the sections, 0
                // for none (sap-vars w014: AUTO1, the sixth section, on frame 1).
                // Place 0 is SAP2000's None, no section: its row is the frame and "AnalSect=None" alone (P1 2026-12-14: frame 1011).
                var place = f.Field("Section")!.Number;
                var auto = BitConverter.ToInt32(At(f, 9).Bytes, 0);
                if (place != 0) Add(a, "AutoSelect", auto == 0 ? "N.A." : Name(sections, auto, $"Frame {name}'s auto select list"), from + ".9 bytes 0-3 -> FrameSections");
                Add(a, "AnalSect", place == 0 ? "None" : Name(sections, place, $"Frame {name}'s section"), from + ".Section -> FrameSections (0 None)");
                // The material overwrite is the material's number, 0 for none (11-extras: C40 on frame 1, "Default" on the rest).
                // It is the whole number in the last four bytes of field 11 (the layout keeps the field numbers the .sdb
                // writer uses).
                var overwrite = BitConverter.ToInt32(At(f, 11).Bytes, 4);
                if (place != 0) Add(a, "MatProp", overwrite == 0 ? "Default" : Name(materials, overwrite, $"Frame {name}'s material overwrite"), from + ".11 bytes 4-7 -> Materials");
                // A nonprismatic section laid along the frame from a place of its own: Advanced, with the section's whole length and where the frame begins in it (B-sets-5, 2026-12-31: frames 213 and 214).
                byte[] along = [.. At(f, 9).Bytes, .. At(f, 10).Bytes, .. At(f, 11).Bytes];
                var whole = along.Length == 24 ? BitConverter.ToDouble(along, 12) : 0;
                if (whole > 0 || place >= 1 && place <= sections.Count && sections[(int)place - 1].Field("Shape")?.Number == NonprismaticShape)
                {
                    Add(a, "NPSectType", whole > 0 ? "Advanced" : "Default", from + ".10 bytes 4-7, .11 bytes 0-3");
                    if (whole > 0) { Add(a, "NPSectLen", N(whole), from + ".10 bytes 4-7, .11 bytes 0-3"); Add(a, "NPSectRD", N(BitConverter.ToDouble(along, 4)), from + ".9 bytes 4-7, .10 bytes 0-3"); }
                }

                // Releases: one whole number per force (P, V2, V3, T, M2, M3), 1 at end I, 3 at both ends (sap-writer x045:
                // M3 both ends; Model-B: T, M2, M3 at I), so bit 0 is end I and bit 1 end J. A frame with none has no row.
                var releases = List(f, "Releases");
                if (releases.Count == 6 && releases.Any(v => v.Number != 0))
                {
                    var r = Row("FRAME RELEASE ASSIGNMENTS 1 - GENERAL");
                    Add(r, "Frame", name, from + ".Name");
                    string[] forces = ["P", "V2", "V3", "T", "M2", "M3"];
                    foreach (var (end, bit) in new[] { ("I", 1L), ("J", 2L) })
                        for (var k = 0; k < 6; k++) Add(r, forces[k] + end, Yes(releases[k].Number & bit), $"{from}.Releases[{k}] bit {(bit == 1 ? 0 : 1)}");
                }
                // Partly fixed releases: a record of its own per frame, the springs of the six forces by the two ends (X1c). SAP2000
                // writes the released ends that have one.
                if (fixities.GetValueOrDefault(i + 1L) is { } springs)
                {
                    var r = Row("FRAME RELEASE ASSIGNMENTS 2 - PARTIAL FIXITY");
                    Add(r, "Frame", name, from + ".Name");
                    foreach (var (end, bit) in new[] { ("I", 0), ("J", 1) })
                        for (var k = 0; k < 6; k++)
                            if (springs[2 * k + bit].Double != 0) Add(r, FixityForces[k] + end, N(springs[2 * k + bit].Double), $"FrameFixities (frame {i + 1}).Springs[{k},{bit}]");
                }
                // Insertion point: the cardinal point is field 40 (Model-B: 8 top center, 10 centroid), the stiffness transform
                // field 39 and the mirrors fields 20 and 21; the joint offsets are in the frame's own record.
                if (anyInsertion)
                {
                    var ip = Row("FRAME INSERTION POINT ASSIGNMENTS");
                    Add(ip, "Frame", name, from + ".Name");
                    Add(ip, "CardinalPt", Word($"Frame {name} cardinal point", At(f, 40).Number, (1, "1 (bottom left)"), (2, "2 (bottom center)"), (3, "3 (bottom right)"), (4, "4 (middle left)"), (5, "5 (middle center)"), (6, "6 (middle right)"),
                        (7, "7 (top left)"), (8, "8 (top center)"), (9, "9 (top right)"), (10, "10 (centroid)"), (11, "11 (shear center)")), from + ".40 (words: sdb-buttons-2 Q02)");
                    if (moved.TryGetValue(i + 1L, out var joints))
                    {
                        var held = $"FrameOffsets (frame {i + 1})";
                        Add(ip, "CoordSys", joints.System == -1 ? "Local" : Name(List(model, "CoordSystems"), joints.System, "A frame's joint offsets' coordinate system"), held + " bytes 57-60 -> CoordSystems");
                        foreach (var (end, values) in new[] { ("I", joints.I), ("J", joints.J) })
                            for (var k = 0; k < 3; k++) Add(ip, "JtOffset" + "XYZ"[k] + end, N(values[k]), held + " bytes 9-56");
                    }
                    if (moved.ContainsKey(i + 1L) || Mirrored(f) || At(f, 40).Number != 0 && At(f, SdbEdits.FTransform).Number == 0)
                    {
                        Add(ip, "Mirror2", At(f, SdbEdits.FMirror2).Number != 0 ? "Yes" : "No", from + ".20");
                        Add(ip, "Mirror3", At(f, SdbEdits.FMirror2 + 1).Number != 0 ? "Yes" : "No", from + ".21");
                        Add(ip, "Transform", At(f, SdbEdits.FTransform).Number == 0 ? "No" : "Yes", from + ".39");
                    }
                }
                // End offsets: relative to the length (field 18) in bytes 3-10 and 11-18 of field 17; the export gives
                // them as lengths (Model-B: frame 34, 0.0324 of 27 = 0.875; frame 60, J 1/6 of 6.8).
                var offsets = At(f, 17).Bytes;
                var length = At(f, 18).Double;
                if (anyOffset)
                {
                    var o = Row("FRAME OFFSET ALONG LENGTH ASSIGNMENTS");
                    Add(o, "Frame", name, from + ".Name");
                    if (offsets[2] != 0) Add(o, "Type", "Automatic", from + ".17 byte 2");
                    else Add(o, "LengthI", N(BitConverter.ToDouble(offsets, 3) * length), from + ".17 bytes 3-10 x .18");
                    if (offsets[2] == 0) Add(o, "LengthJ", N(BitConverter.ToDouble(offsets, 11) * length), from + ".17 bytes 11-18 x .18");
                    // The rigid zone factor, where SdbEdits.SetFrameEndOffsets writes it (x049, pile P07 frame 213). Without
                    // it every save took each offset frame for a change and set its factor to 0 (Model-B, 2026-12-06).
                    Add(o, "RigidFactor", N(BitConverter.ToDouble(offsets, 19)), from + ".17 bytes 19-26");
                }
                // Local axis angle: bytes 0-7 of field 34, in degrees; only a frame turned has a row (Model-B: 60, 66 at 180).
                var angle = BitConverter.ToDouble(At(f, 34).Bytes, 0);
                // A mirrored one has it too, of no angle (CK2-insertion, 2026-12-31).
                if (angle != 0 || Mirrored(f))
                {
                    var la = Row("FRAME LOCAL AXES ASSIGNMENTS 1 - TYPICAL");
                    Add(la, "Frame", name, from + ".Name");
                    Add(la, "Angle", N(angle), from + ".34 bytes 0-7");
                }
                AdvancedAxes("Frame", f, from + ".34 byte 8, .35 and .36");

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
                // Each is 0 when on (sap-vars v046, v047).
                Add(s, "AddAtElmInt", At(f, 17).Bytes[0] == 0 ? "Yes" : "No", from + ".17 byte 0");
                Add(s, "AddAtPtLoad", At(f, 17).Bytes[1] == 0 ? "Yes" : "No", from + ".17 byte 1");
            }
        }

        /// <summary>A cable's tables (sap-kinds-am C02, SAP2000 26.3, 2026-12-06: CableObj.AddByCoord, CAB1, 5 m): its
        /// joints, its section (the frame's section number is the cable section's place), its output stations and its
        /// shape (the type's code, the tensions and sags SAP2000 worked out, the undeformed length and its ratio).</summary>
        /// <summary>A curved frame's row of FRAME CURVE DATA, as SAP2000 26.3 saved and exported it (sap-kinds-am V01, Ahmed's
        /// PC 2026-12-06: frame 1002 of the pile model made a Circular Arc - 3rd Point Coords through (26.25, 28.805, 20) with
        /// 10 segments in Edit > Edit Lines > Edit Curved Frame Geometry). The curve type is the whole number in the first 8
        /// bytes of the curve data (2 for that type; P1's 1002 and 1003 are 3 and 5), the third point its next three numbers, and
        /// the segments one less than the curve's point count (field 43: 11 for 10 segments). The radius is the number after
        /// the third point, given for the type that has one.</summary>
        void FrameCurve(Value f, string from, string name)
        {
            var r = Row("FRAME CURVE DATA");
            Add(r, "Frame", name, from + ".Name");
            var data = f.Field("Curve")?.Items;
            if (data is not { Count: >= 4 }) { notes.Add($"Frame {name}'s curve data is not where the saves had it; left out."); return; }
            Add(r, "CurveType", Word($"Frame {name} curve type", BitConverter.DoubleToInt64Bits(data[0].Double), [.. SapCurve.Types.Select(t => ((int)t.Code, t.Name))]), from + ".Curve.0");
            Add(r, "NumSegs", (At(f, 43).Number - 1).ToString(CultureInfo.InvariantCulture), from + ".43 less 1");
            Add(r, "XGlobal", N(data[1].Double), from + ".Curve.1");
            Add(r, "YGlobal", N(data[2].Double), from + ".Curve.2");
            Add(r, "ZGlobal", N(data[3].Double), from + ".Curve.3");
            // The other types' records can hold a radius SAP2000 does not use or show (F1a's parabola: 5.5).
            if (data.Count > 4 && data[4].Double != 0 && BitConverter.DoubleToInt64Bits(data[0].Double) == 3) Add(r, "Radius", N(data[4].Double), from + ".Curve.4 (P1's 1002)");
        }

        void Cable(Value f, string from, string name)
        {
            var c = Row("CONNECTIVITY - CABLE");
            Add(c, "Cable", name, from + ".Name");
            Add(c, "JointI", Object(points, f.Field("JointI")!.Number, $"Cable {name}'s joint"), from + ".JointI -> Points");
            Add(c, "JointJ", Object(points, f.Field("JointJ")!.Number, $"Cable {name}'s joint"), from + ".JointJ -> Points");
            Add(c, "GUID", f.Field("Guid")!.Text, from + ".Guid");
            var a = Row("CABLE SECTION ASSIGNMENTS");
            Add(a, "Cable", name, from + ".Name");
            Add(a, "CableSect", Name(Nested(model, "CableSections")?.Items ?? [], f.Field("Section")!.Number, $"Cable {name}'s section"), from + ".Section -> CableSections");
            var overwrite = BitConverter.ToInt32(At(f, 11).Bytes, 4);
            Add(a, "MatProp", overwrite == 0 ? "Default" : Name(materials, overwrite, $"Cable {name}'s material overwrite"), from + ".11 bytes 4-7 -> Materials");
            var s = Row("CABLE OUTPUT STATION ASSIGNMENTS");
            Add(s, "Cable", name, from + ".Name");
            Add(s, "StationType", "MinNumSta", "fixed: MinNumSta on the cable SAP2000 26.3 drew (C02)");
            Add(s, "MinNumSta", f.Field("MinNumStations")!.Number.ToString(CultureInfo.InvariantCulture), from + ".MinNumStations");
            Add(s, "AddAtElmInt", At(f, 17).Bytes[0] == 0 ? "Yes" : "No", from + ".17 byte 0");
            Add(s, "AddAtPtLoad", At(f, 17).Bytes[1] == 0 ? "Yes" : "No", from + ".17 byte 1");
            var d = f.Field("Cable")!.Items!;
            var tail = At(f, 49).Bytes;
            var shape = Row("CABLE SHAPE DATA");
            Add(shape, "Cable", name, from + ".Name");
            Add(shape, "CableType", Word($"Cable {name} type", d[2].Number, (1, "Minimum Tension At I-End"), (2, "Minimum Tension At J-End"), (3, "Tension At I-End"), (4, "Tension At J-End"), (5, "Horizontal Tension Component"),
                (6, "Maximum Vertical Sag"), (7, "Low-Point Vertical Sag"), (8, "Undeformed Length"), (9, "Undeformed Relative Length")), from + ".Cable.2"); // C03, C02, F9
            Add(shape, "NumSegs", d[0].Number.ToString(CultureInfo.InvariantCulture), from + ".Cable.0");
            string[] keys = ["TensionI", "TensionJ", "TensionHorz", "SagMax", "SagLow"];
            for (var k = 0; k < keys.Length; k++) Add(shape, keys[k], N(d[3 + k].Double), $"{from}.Cable.{3 + k}");
            Add(shape, "UnDefLength", N(BitConverter.ToDouble(tail, tail.Length - 16)), from + $".49 bytes {tail.Length - 16}-{tail.Length - 9}");
            Add(shape, "UnDefRelLen", N(BitConverter.ToDouble(tail, tail.Length - 8)), from + $".49 bytes {tail.Length - 8}-{tail.Length - 1}");
            // Added weight and projected load: the first two doubles of field 49 (P22f CPM-CAB1/2 and CPM-CAB3/4, 2026-12-17).
            if (tail.Length >= 32 && BitConverter.ToDouble(tail, 0) is var added and not 0) Add(shape, "AddedWt", N(added), from + ".49 bytes 0-7 (P22f)");
            if (tail.Length >= 32 && BitConverter.ToDouble(tail, 8) is var projected and not 0) Add(shape, "ProjLoad", N(projected), from + ".49 bytes 8-15 (P22f)");
            // The form's two switches (F3 CB-DEF and CB-FRM, 2026-12-22), kept when on.
            if (tail.Length >= 32 && tail[^17] != 0) Add(shape, "UseDefGeom", "Yes", from + $".49 byte {tail.Length - 17} (F3)");
            if (d[1].Number != 0) Add(shape, "UseFrames", "Yes", from + ".Cable.1 (F3)");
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
                for (var k = 0; k < joints.Count && k < 4; k++)
                    Add(row, "Joint" + (k + 1).ToString(CultureInfo.InvariantCulture), Object(points, joints[k].Number, $"Area {name}'s joint"), $"{from}.Joints[{k}] -> Points");
                Add(row, "GUID", a.Field("Guid")!.Text, from + ".Guid");
                // An area of more than four joints goes on in rows of its own, four joints each, with only the name
                // (big test Model-B: area 10699, five joints, the fifth as Joint1 of a second row).
                for (var k = 4; k < joints.Count; k += 4)
                {
                    var more = Row("CONNECTIVITY - AREA");
                    Add(more, "Area", name, from + ".Name");
                    for (var j = k; j < joints.Count && j < k + 4; j++)
                        Add(more, "Joint" + (j - k + 1).ToString(CultureInfo.InvariantCulture), Object(points, joints[j].Number, $"Area {name}'s joint"), $"{from}.Joints[{j}] -> Points");
                }

                if (At(a, 17).Bytes is { Length: 9 } axes && BitConverter.ToDouble(axes, 0) is var turned && turned != 0)
                {
                    var la = Row("AREA LOCAL AXES ASSIGNMENTS 1 - TYPICAL");
                    Add(la, "Area", name, from + ".Name");
                    Add(la, "Angle", N(turned), from + ".17 bytes 0-7 (x051)");
                }
                AdvancedAxes("Area", a, from + ".17 byte 8, .18 and .19");
                // A record an edge: whether it lets anything go, which of the five, and their springs (Q3b, 2026-12-23).
                var edges = a.Field("EdgeReleases")?.Items ?? [];
                for (var k = 0; k < edges.Count; k++)
                    if (edges[k].Items is [{ Number: not 0 }, { Items: { } let }, { Items: { } springs }])
                        for (var d = 0; d < let.Count && d < springs.Count && d < SdbEdits.EdgeReleases.Length; d++)
                        {
                            if (let[d].Number == 0) continue;
                            var er = Row("AREA EDGE RELEASE ASSIGNMENTS");
                            Add(er, "Area", name, from + ".Name");
                            Add(er, "Edge", (k + 1).ToString(CultureInfo.InvariantCulture), $"{from}.EdgeReleases[{k}]");
                            Add(er, "ReleasedDOF", SdbEdits.EdgeReleases[d].Name, $"{from}.EdgeReleases[{k}].1[{d}]");
                            Add(er, SdbEdits.EdgeReleases[d].Spring, N(springs[d].Double), $"{from}.EdgeReleases[{k}].2[{d}]");
                        }

                var s = Row("AREA SECTION ASSIGNMENTS");
                Add(s, "Area", name, from + ".Name");
                // Place 0 is SAP2000's None, no section (P1 2026-12-14: area 62).
                var shellPlace = a.Field("Section")!.Number;
                Add(s, "Section", shellPlace == 0 ? "None" : Name(shells, shellPlace, $"Area {name}'s section"), from + ".Section -> ShellSections (0 None)");
                // The material overwrite: the material's number after the section, 0 for none (sap-vars v052).
                var mat = At(a, 8).Number;
                Add(s, "MatProp", mat == 0 ? "Default" : Name(materials, mat, $"Area {name}'s material overwrite"), from + ".8 -> Materials");

                // Design procedure: byte 11 of the block after the name, 11 for concrete shell design, 9 for none (sap-vars v020).
                // SAP2000 20 to 25 write 0 in most areas: 26.3 shows them as concrete shell design (older-values, 2027-01-02).
                // An area whose section is a plane has no design procedure (sap-vars v023).
                var section = a.Field("Section")!.Number;
                if (section >= 1 && section <= shells.Count && BitConverter.ToInt32(At(shells[(int)section - 1], 12).Bytes, 0) != 0) continue;
                var p = Row("AREA DESIGN PROCEDURES");
                Add(p, "Area", name, from + ".Name");
                Add(p, "DesignProc", Word($"Area {name} design procedure", At(a, 1).Bytes[11], (11, "Concrete Shell Design"), (0, "Concrete Shell Design"), (9, "No Design")), from + ".1 byte 11");
            }
        }

        /// <summary>Solids: their joints, property and edge constraint (sap-kinds-am S02 to S06, SAP2000 26.3, 2026-12-06:
        /// the export lists the edge constraint only for a solid that has it on, -1 in the record).</summary>
        void SolidObjects()
        {
            var solids = List(model, "Solids");
            var props = List(model, "SolidProperties");
            for (var i = 0; i < solids.Count; i++)
            {
                var s = solids[i];
                var from = $"Solids[{i}]";
                var name = s.Field("Name")!.Text;
                var row = Row("CONNECTIVITY - SOLID");
                Add(row, "Solid", name, from + ".Name");
                var joints = List(s, "Joints");
                for (var k = 0; k < joints.Count && k < 8; k++)
                    Add(row, "Joint" + (k + 1).ToString(CultureInfo.InvariantCulture), Object(points, joints[k].Number, $"Solid {name}'s joint"), $"{from}.Joints[{k}] -> Points");
                Add(row, "GUID", s.Field("Guid")!.Text, from + ".Guid");
                var p = Row("SOLID PROPERTY ASSIGNMENTS");
                Add(p, "Solid", name, from + ".Name");
                Add(p, "SolidProp", Name(props, s.Field("Property")!.Number, $"Solid {name}'s property"), from + ".Property -> SolidProperties");
                SolidAxes(s, name, from);
                if (SdbEdits.SolidMeshRow(s) is { } meshed) { var m = Row(SdbEdits.SolidMeshTable); foreach (var (k, v) in meshed) Add(m, k, v, from + ".17"); }
                if (s.Field("EdgeConstraint")!.Number == 0) continue;
                var c = Row("SOLID EDGE CONSTRAINT ASSIGNMENTS");
                Add(c, "Solid", name, from + ".Name");
                Add(c, "Constrained", "Yes", from + ".EdgeConstraint");
            }
            FaceSprings("SolidSprings", "SOLID SPRING ASSIGNMENTS", "Solid", solids);
        }

        /// <summary>A solid's three angles, in a row where one is not 0 or the axes are advanced, and the advanced row (SR01, SR02, SAP2000 26.3, 2027-01-02).</summary>
        void SolidAxes(Value s, string name, string from)
        {
            if (At(s, 7).Bytes is not { Length: 28 } b) return;
            double[] angles = [.. Enumerable.Range(0, 3).Select(k => BitConverter.ToDouble(b, 8 * k))];
            if (angles.Any(a => a != 0) || SdbEdits.IsAdvanced("Solid", s))
            {
                var row = Row(SdbEdits.SolidAxesTable);
                Add(row, "Solid", name, from + ".Name");
                for (var k = 0; k < 3; k++) Add(row, "Angle" + "ABC"[k], N(angles[k]), from + ".7");
            }
            AdvancedAxes("Solid", s, from + ".7 to .10");
        }

        /// <summary>The "Local Axes Assignments 2 - Advanced" row of a frame, area or link whose axes are advanced (SdbEdits.LocalAxes).</summary>
        void AdvancedAxes(string kind, Value record, string from)
        {
            if (SdbEdits.AdvancedRow(kind, record, n => Object(points, n, $"{kind} {record.Items![0].Text}'s advanced axes") ?? "None", n => Name(List(model, "CoordSystems"), n, "The advanced axes' coordinate system") ?? "") is not { } axes) return;
            var row = Row($"{kind.ToUpperInvariant()} LOCAL AXES ASSIGNMENTS 2 - ADVANCED");
            foreach (var (k, v) in axes) Add(row, k, v, from);
        }

        /// <summary>The springs on areas' faces, as the export of a drawn footing gives them (sap2000-objects part 3 02, SAP2000
        /// 26.3, 2026-12-04: Simple, "Compression Only", Bottom and the edge faces 1 to 4, normal to the face, inward).
        /// Tension only, the top face and outward are the API's own numbers beside those.</summary>
        void AreaSprings() => FaceSprings("AreaSprings", "AREA SPRING ASSIGNMENTS", "Area", List(model, "Areas"));

        /// <summary>The springs of an area's or a solid's faces: one record for both (P22b, 2026-12-17, has a solid's simple one, normal to its face, outward).</summary>
        void FaceSprings(string list, string table, string owner, List<Value> owners)
        {
            var springs = model.Field(list)?.Items ?? [];
            for (var i = 0; i < springs.Count; i++)
            {
                var r = springs[i];
                var from = $"{list}[{i}]";
                var row = Row(table);
                string Kind(string field, long n) => $"{field} {n.ToString(CultureInfo.InvariantCulture)}";
                Add(row, owner, Object(owners, r.Field("Solid")!.Number, "A spring's " + owner.ToLowerInvariant()), from + ".Solid");
                var type = r.Field("Type")!.Number;
                Add(row, "Type", type switch { 1 => "Simple", 2 => "Link Property", _ => Kind("Type", type) }, from + ".Type");
                if (type == 2)
                    Add(row, "LinkProp", Object(List(model, "LinkProperties"), r.Items![SdbEdits.SpringLink].Number, "An area spring's link property"), from + ".5");
                else
                {
                    Add(row, "Stiffness", N(r.Field("Stiffness")!.Double), from + ".Stiffness");
                    Add(row, "SimpleType", r.Items![3].Number switch { 1 => "Tension and Compression", 2 => "Compression Only", 3 => "Tension Only", var n => Kind("SimpleType", n) }, from + ".3");
                }
                Add(row, "Face", r.Field("Face")!.Number switch { -1 => "Bottom", -2 => "Top", var n => n.ToString(CultureInfo.InvariantCulture) }, from + ".Face");
                var way = r.Field("LocalOneType")!.Number;
                Add(row, "Dir1Type", way is >= 1 and <= 3 ? SdbEdits.SpringDirections[way - 1] : Kind("Dir1Type", way), from + ".LocalOneType");
                switch (way)
                {
                    case 1: Add(row, "Dir", r.Items![8].Number.ToString(CultureInfo.InvariantCulture), from + ".8"); break;
                    case 3:
                        var system = r.Items![SdbEdits.SpringSystem].Number;
                        Add(row, "CoordSys", system == -1 ? SdbEdits.SpringLocal : Object(List(model, "CoordSystems"), system, "An area spring's coordinate system"), from + ".LinkProp");
                        foreach (var v in new[] { "VecX", "VecY", "VecZ" }) Add(row, v, N(r.Field(v)!.Double), $"{from}.{v}");
                        break;
                    default: Add(row, "NormalDir", r.Field("Outward")!.Number == 0 ? "Inward" : "Outward", from + ".Outward"); break;
                }
                if (type == 2) Add(row, "Axis2Angle", N(r.Field("Angle")!.Double), from + ".Angle");
            }
        }

        /// <summary>Define > Generalized Displacements: a row for each joint of each, in the table of its type.</summary>
        void GeneralizedDisplacements()
        {
            var (names, terms, points) = (List(model, "GeneralizedDisplacements"), List(model, "GeneralizedDisplacementTerms"), List(model, "Points"));
            for (var k = 0; k < names.Count; k++)
                for (var i = 0; i < terms.Count; i++)
                {
                    if (terms[i].Field("Displacement")!.Number != k + 1) continue;
                    var (t, from) = (terms[i], $"GeneralizedDisplacementTerms[{i}]");
                    var row = Row(names[k].Field("Type")!.Number == 2 ? SdbEdits.GeneralizedRotation : SdbEdits.GeneralizedTranslation);
                    Add(row, "GenDispl", names[k].Field("Name")!.Text, $"GeneralizedDisplacements[{k}].Name");
                    Add(row, "Joint", Object(points, t.Field("Joint")!.Number, "A generalized displacement's joint"), from + ".Joint");
                    var factors = t.Field("Factors")!.Items ?? [];
                    for (var f = 0; f < factors.Count && f < SdbEdits.GeneralizedFactors.Length; f++) Add(row, SdbEdits.GeneralizedFactors[f], N(factors[f].Double), $"{from}.Factors[{f}]");
                }
        }

        /// <summary>A frame's P-delta forces and its wave and open structure wind parameters (SR07 to SR10, SAP2000 26.3, 2027-01-02).</summary>
        void FrameRows(List<Value> frames)
        {
            var forces = List(model, "FramePDeltaForces");
            for (var i = 0; i < forces.Count; i++)
            {
                var (r, from) = (forces[i], $"FramePDeltaForces[{i}]");
                var row = Row(SdbEdits.FramePDeltaTable);
                Add(row, "Frame", Object(frames, r.Field("Frame")!.Number, "A P-delta force's frame"), from + ".Frame");
                Add(row, "CoordSys", Object(List(model, "CoordSystems"), r.Field("CoordSystem")!.Number, "A P-delta force's coordinate system"), from + ".CoordSystem");
                var way = r.Field("Direction")!.Number;
                Add(row, "Direction", way is >= 0 and <= 3 ? SdbEdits.PDeltaDirections[way] : $"Direction {way.ToString(CultureInfo.InvariantCulture)}", from + ".Direction");
                Add(row, "Force", N(r.Field("Force")!.Double), from + ".Force");
            }
            foreach (var (list, table) in new[] { ("FrameWaveOverwrites", SdbEdits.FrameWaveTable), ("FrameWindOverwrites", SdbEdits.FrameWindTable) })
            {
                var rows = List(model, list);
                for (var i = 0; i < rows.Count; i++)
                {
                    var (r, from) = (rows[i], $"{list}[{i}]");
                    var row = Row(table);
                    Add(row, "Frame", Object(frames, r.Field("Frame")!.Number, "A wave or wind parameter's frame"), from + ".Frame");
                    foreach (var (field, word, _) in SdbEdits.OverwriteFields(table)) Add(row, field, word ? r.Field(field)!.Number != 0 ? "Yes" : "No" : N(r.Field(field)!.Double), $"{from}.{field}");
                }
            }
        }

        /// <summary>The springs along frames (CK-all, 2026-12-31).</summary>
        void FrameSprings()
        {
            var springs = model.Field("FrameSprings")?.Items ?? [];
            for (var i = 0; i < springs.Count; i++)
            {
                var (r, from) = (springs[i], $"FrameSprings[{i}]");
                var row = Row("FRAME SPRING ASSIGNMENTS");
                string Of(string[] words, string field) => r.Field(field)!.Number is var n && n >= 1 && n <= words.Length ? words[n - 1] : $"{field} {n.ToString(CultureInfo.InvariantCulture)}";
                Add(row, "Frame", Object(frames, r.Field("Frame")!.Number, "A frame spring's frame"), from + ".Frame -> Frames");
                var linked = r.Field("Type")!.Number == 2;
                Add(row, "Type", Of(["Simple", "Link Property"], "Type"), from + ".Type");
                if (linked) Add(row, "LinkProp", Object(List(model, "LinkProperties"), r.Field("LinkProp")!.Number, "A frame spring's link property"), from + ".LinkProp -> LinkProperties");
                else
                {
                    Add(row, "Stiffness", N(r.Field("Stiffness")!.Double), from + ".Stiffness");
                    Add(row, "SimpleType", Of(SdbEdits.SpringTypes, "SimpleType"), from + ".SimpleType");
                }
                Add(row, "Dir1Type", Of(SdbEdits.FrameSpringDirections, "LocalOneType"), from + ".LocalOneType");
                switch (r.Field("LocalOneType")!.Number)
                {
                    case 1: Add(row, "Dir", r.Field("Dir")!.Number.ToString(CultureInfo.InvariantCulture), from + ".Dir"); break;
                    case 2: Add(row, "Axis1Angle", N(r.Field("PlaneAngle")!.Double), from + ".PlaneAngle"); break;
                    case 3:
                        var system = r.Field("CoordSystem")!.Number;
                        Add(row, "CoordSys", system == -1 ? SdbEdits.SpringLocal : Object(List(model, "CoordSystems"), system, "A frame spring's coordinate system"), from + ".CoordSystem");
                        foreach (var v in new[] { "VecX", "VecY", "VecZ" }) Add(row, v, N(r.Field(v)!.Double), $"{from}.{v}");
                        break;
                }
                if (linked) Add(row, "Axis2Angle", N(r.Field("Angle")!.Double), from + ".Angle");
                if (r.Field("AutoBridge")!.Number != 0) Add(row, "AutoBridge", "Yes", from + ".AutoBridge");
            }
        }

        /// <summary>Assign > Area's small kinds as SAP2000 26.3's exports of Q1h to Q1o give them (2026-12-23; SdbEdits.AreaAssigns).</summary>
        void AreaAssigns()
        {
            var objects = List(model, "Areas");
            string? Pattern(long at) => at > 0 ? Name(List(model, "JointPatterns"), at, "An area assign's joint pattern") : "None";
            string I(long n) => n.ToString(CultureInfo.InvariantCulture);
            var masses = Nested(model, "AreaMasses")?.Items ?? [];
            for (var i = 0; i < masses.Count; i++)
            {
                var row = Row(SdbEdits.AreaMassTable);
                Add(row, "Area", Object(objects, masses[i].Field("Area")!.Number, "An added mass's area"), $"AreaMasses[{i}].Area");
                Add(row, "MassPerArea", N(masses[i].Field("MassPerArea")!.Double), $"AreaMasses[{i}].MassPerArea");
            }
            var temperatures = Nested(model, "MaterialTemperatures")?.Items ?? [];
            for (var i = 0; i < temperatures.Count; i++)
            {
                var (t, from) = (temperatures[i], $"MaterialTemperatures[{i}]");
                if (Word("A material temperature's object", t.Field("Kind")!.Number, (SdbEdits.TemperatureFrame, "Frame"), (SdbEdits.TemperatureArea, "Area"), (SdbEdits.TemperatureSolid, "Solid")) is not { } kind) continue;
                var row = Row(kind switch { "Frame" => SdbEdits.FrameTemperatureTable, "Solid" => SdbEdits.SolidTemperatureTable, _ => SdbEdits.AreaTemperatureTable });
                Add(row, kind, Object(kind == "Frame" ? List(model, "Frames") : kind == "Solid" ? List(model, "Solids") : objects, t.Field("Object")!.Number, "A material temperature's object"), from + ".Object");
                Add(row, "Temp", N(t.Field("Temp")!.Double), from + ".Temp");
                Add(row, "JtPattern", Pattern(t.Field("JtPattern")!.Number), from + ".JtPattern");
            }
            var frames = List(model, "Frames");
            FrameRows(frames);
            for (var i = 0; i < frames.Count; i++)
                if (frames[i].Field("RebarRatio")?.Items is [_, { Items: [{ } ratio, ..] }, ..])
                {
                    var row = Row(SdbEdits.FrameCreepTable);
                    Add(row, "Frame", frames[i].Field("Name")!.Text, $"Frames[{i}].Name");
                    Add(row, "IsUser", "Yes", $"Frames[{i}].RebarRatio");
                    Add(row, "UserRatio", N(ratio.Double), $"Frames[{i}].RebarRatio.UserRatio");
                }
            var meshes = Nested(model, "AreaMeshes")?.Items ?? [];
            for (var i = 0; i < meshes.Count; i++)
            {
                var (m, from) = (meshes[i], $"AreaMeshes[{i}]");
                var type = m.Field("Type")!.Number;
                if (Word("An area's automatic mesh", type, [.. SdbEdits.MeshTypes.Select((w, k) => (k + 1L, w))]) is not { } word) continue;
                var row = Row(SdbEdits.AreaMeshTable);
                void Yes(string field) => Add(row, field, m.Field(field)!.Number != 0 ? "Yes" : "No", from + "." + field);
                void Size(string field) => Add(row, field, N(m.Field(field)!.Double), from + "." + field);
                Add(row, "Area", Object(objects, m.Field("Area")!.Number, "An automatic mesh's area"), from + ".Area");
                Add(row, "MeshType", word, from + ".Type");
                Add(row, "MeshGroup", Name(List(model, "Groups"), m.Field("MeshGroup")!.Number, "An automatic mesh's group"), from + ".MeshGroup");
                if (type == 1) { Add(row, "Number1", I(m.Field("Number1")!.Number), from + ".Number1"); Add(row, "Number2", I(m.Field("Number2")!.Number), from + ".Number2"); }
                if (type == 2) { Size("Max1"); Size("Max2"); }
                if (type == 3) { Yes("PtsFromLine"); Yes("PtsFromPt"); }
                if (type == 5) Size("RotAngle");
                if (type == 6) Size("GenMaxSize");
                foreach (var k in new[] { "LocalEdge", "LocalFace", "SuppEdge", "SuppFace", "SubMesh" }) Yes(k);
                if (m.Field("SubMesh")!.Number != 0) Size("SubMeshSize");
            }
            for (var i = 0; i < objects.Count; i++)
            {
                var (a, from) = (objects[i], $"Areas[{i}]");
                var name = a.Field("Name")!.Text;
                if (a.Items!.Count < 26 || At(a, 22).Bytes is not { Length: 20 } edge || At(a, 24).Bytes is not { Length: 16 } offset) continue;
                if (BitConverter.ToInt32(edge, 0) != 0)
                {
                    var row = Row(SdbEdits.AreaEdgeTable);
                    Add(row, "Area", name, from + ".Name");
                    Add(row, "Constrained", "Yes", from + ".22 bytes 0-3");
                }
                Overwrites(SdbEdits.AreaThickTable, "Thick", edge, 4, 23);
                Overwrites(SdbEdits.AreaOffsetTable, "Offset", offset, 0, 25);
                if (a.Field("RebarRatio")?.Items is [_, { Items: [{ } ratio, ..] }, ..])
                {
                    var row = Row(SdbEdits.AreaCreepTable);
                    Add(row, "Area", name, from + ".Name");
                    Add(row, "UserRatio", N(ratio.Double), from + ".RebarRatio.UserRatio");
                }
                void Overwrites(string table, string field, byte[] block, int at, int values)
                {
                    var how = BitConverter.ToInt32(block, at);
                    if (how == 0 || Word($"Area {name}'s {field}Over", how, (1, "Pattern"), (2, "Object")) is not { } word) return;
                    var numbers = At(a, values).Items ?? [];
                    for (var k = 0; k < (how == 2 ? numbers.Count : 1); k += 4)
                    {
                        var row = Row(table);
                        Add(row, "Area", name, from + ".Name");
                        Add(row, field + "Over", word, $"{from}.{values - 1} byte {at}");
                        if (how == 1)
                        {
                            Add(row, field + "Pat", Pattern(BitConverter.ToInt32(block, at + 4)), $"{from}.{values - 1} byte {at + 4}");
                            Add(row, field + "PatSF", N(BitConverter.ToDouble(block, at + 8)), $"{from}.{values - 1} byte {at + 8}");
                        }
                        else for (var c = k; c < numbers.Count && c < k + 4; c++) Add(row, field + I(c - k + 1), N(numbers[c].Double), $"{from}.{values}[{c}]");
                    }
                }
            }
        }

        /// <summary>Links between two joints as SAP2000 26.3 saved CPM-L1 in P19a (pc-captures/sap-forms/P19, 2026-12-16): the
        /// .$2k gives its joints and GUID, and its property with no frequency dependent property and a modifier of 1.</summary>
        void LinkObjects()
        {
            var links = List(model, "Links");
            var props = List(model, "LinkProperties");
            for (var i = 0; i < links.Count; i++)
            {
                var l = links[i];
                if (!SdbEdits.IsPlainLink(l)) continue;
                var from = $"Links[{i}]";
                var name = l.Field("Name")!.Text;
                var joints = List(l, "Joints");
                var row = Row("CONNECTIVITY - LINK");
                Add(row, "Link", name, from + ".Name");
                Add(row, "JointI", Object(points, joints[0].Number, $"Link {name}'s joint I"), from + ".Joints[0] -> Points");
                Add(row, "JointJ", Object(points, joints[1].Number, $"Link {name}'s joint J"), from + ".Joints[1] -> Points");
                Add(row, "GUID", l.Field("Guid")!.Text, from + ".Guid");
                var p = Row("LINK PROPERTY ASSIGNMENTS");
                Add(p, "Link", name, from + ".Name");
                Add(p, "LinkProp", Name(props, l.Field("Property")!.Number, $"Link {name}'s property"), from + ".Property -> LinkProperties");
                Add(p, "LinkFDProp", l.Items![4].Number == 0 ? "None" : Name(List(model, "FDLinkProperties"), l.Items[4].Number, $"Link {name}'s frequency dependent property"), from + ".4 -> FDLinkProperties (P19a: 0; X4c: 1)");
                Add(p, "PropMod", N(l.Items[5].Double), from + ".5 (P19a: 1; Y3c: 2)");
                if (BitConverter.ToDouble(l.Items[11].Bytes, 0) is var turned && turned != 0)
                {
                    var la = Row("LINK LOCAL AXES ASSIGNMENTS 1 - TYPICAL");
                    Add(la, "Link", name, from + ".Name");
                    Add(la, "Angle", N(turned), from + ".11 bytes 0-7");
                }
                AdvancedAxes("Link", l, from + ".11 byte 8, .12 to .14");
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
                Add(row, "DesignType", Word($"Load pattern {name} type", p.Field("DesignType")!.Number, (1, "Dead"), (2, "Super Dead"), (3, "Live"), (5, "Quake"), (6, "Wind"), (8, "Other"), (14, "Wave"), (34, "Prestress"), (59, "Transportation"), (4, "Reducible Live"), (7, "Snow"), (10, "Temperature"), (11, "Roof Live"), (12, "Notional")), from + ".DesignType"); // 4, 7, 10 to 12: the API's eLoadPatternType, as every number above is; // 5, 6: sap-vars w005, x001, x005; 14: y005; 2, 34: big test Model-B
                Add(row, "SelfWtMult", N(p.Field("SelfWeightMultiplier")!.Double), from + ".SelfWeightMultiplier");
                Add(row, "GUID", p.Field("Guid")!.Text, from + ".Guid");
                if (p.Field("Notes")!.Text is { Length: > 0 } note) Add(row, "Notes", note, from + ".Notes");
                AutoSeismic(p, name, from, row);
                AutoWind(p, name, from, row);
            }
        }

        // The pattern's auto wind load as its rows of SAP2000's own "AUTO WIND - ..." tables (P12, P14, W14a to W14c: SdbWind).
        void AutoWind(Value p, string name, string from, List<(string, string, string)> pattern)
        {
            if (p.Field("DesignType")!.Number != 6 || p.Items is not { Count: > 5 } pf || pf[5].Bytes is not { Length: 8 } place) return;
            var at = BitConverter.ToInt32(place, 4);
            var loads = List(model, "AutoWindLoads");
            if (at <= 0 || at > loads.Count) return;
            var constraints = List(model, "Constraints");
            if (SdbWind.Read(loads[at - 1], n => n >= 1 && n <= constraints.Count ? constraints[n - 1].Field("Name")?.Text : null) is not { } wind)
            {
                notes.Add($"Load pattern {name} has SAP2000's auto wind load {loads[at - 1].Field("Code")?.Text} with a value not learnt yet: it stays in the file as it is, and its values are not shown.");
                return;
            }
            var source = $"AutoWindLoads[{at - 1}]";
            pattern.Insert(3, ("AutoLoad", wind.Code.Word, from + ".5 -> " + source));
            foreach (var (table, fields) in wind.Rows)
            {
                var row = Row(table);
                Add(row, "LoadPat", name, from + ".Name");
                foreach (var (field, value) in fields) Add(row, field, value, source);
            }
        }

        // The pattern's auto seismic load as its row of SAP2000's own "AUTO SEISMIC - ..." table, and its eccentricity
        // overrides (S03 to S05 of 2026-12-22, P1: SdbSeismic). A record with a byte no save explains gives no row.
        void AutoSeismic(Value p, string name, string from, List<(string, string, string)> pattern)
        {
            if (p.Field("DesignType")!.Number != 5 || p.Items is not { Count: > 5 } pf || pf[5].Bytes is not { Length: 8 } place) return;
            var at = BitConverter.ToInt32(place, 0);
            var loads = List(model, "AutoSeismicLoads");
            // User Loads: a row for each diaphragm (X7, X7b).
            if (at >= 1 && at <= loads.Count && SdbSeismic.ReadUserLoads(loads[at - 1], n => Name(List(model, "Constraints"), n, $"Load pattern {name}'s diaphragm")) is { } own)
            {
                pattern.Insert(3, ("AutoLoad", SdbSeismic.UserWord, $"{from}.5 -> AutoSeismicLoads[{at - 1}]"));
                foreach (var fields in own)
                {
                    var r = Row(SdbSeismic.UserTable);
                    Add(r, "LoadPat", name, from + ".Name");
                    foreach (var (field, value) in fields) Add(r, field, value, $"AutoSeismicLoads[{at - 1}].User");
                }
                return;
            }
            if (at < 1 || at > loads.Count || SdbSeismic.Read(loads[at - 1], n => n >= 1 && n <= List(model, "Functions").Count ? List(model, "Functions")[n - 1].Field("Name")?.Text : null) is not { } seismic)
            {
                if (at > 0) notes.Add($"Load pattern {name} has an auto seismic load with a value not learnt yet; its code is left out.");
                return;
            }
            var source = $"AutoSeismicLoads[{at - 1}]";
            var on = loads[at - 1].Field("EccDiaphragms")?.Items ?? []; var values = loads[at - 1].Field("EccValues")?.Items ?? [];
            var overridden = loads[at - 1].Field("EccOverrides")?.Number > 0; // the number of them: 3 for three diaphragms (Q11, 2026-12-31)
            // S04's one diaphragm does not tell a value for each diaphragm from a value for each override.
            if (overridden && on.Count != values.Count) { notes.Add($"Load pattern {name}'s eccentricity overrides are on some of its diaphragms only, which is not learnt yet; its auto seismic load is left out."); return; }
            pattern.Insert(3, ("AutoLoad", seismic.Code.AutoLoad, from + ".5 -> " + source));
            var row = Row(SdbSeismic.TableOf(seismic.Code));
            Add(row, "LoadPat", name, from + ".Name");
            foreach (var (field, value) in seismic.Row) Add(row, field, value, source);
            for (var i = 0; overridden && i < on.Count; i++)
            {
                var over = Row("AUTO SEISMIC ECCENTRICITY OVERRIDES");
                Add(over, "LoadPat", name, from + ".Name");
                Add(over, "Diaphragm", Name(List(model, "Constraints"), (int)on[i].Number, $"Load pattern {name}'s eccentricity override"), source + ".EccDiaphragms");
                Add(over, "Eccen", N(values[i].Double), source + ".EccValues");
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
                Add(row, "Type", Word($"Load case {name} type", type, (1, "LinStatic"), (2, "NonStatic"), (3, "LinModal"), (4, "LinRespSpec"), (5, "LinModHist"), (6, "NonModHist"), (7, SdbEdits.IsFrequencyHistory(c) ? "LinFreqHist" : "LinDirHist"), (8, "NonDirHist"), (10, "LinBuckling"), (11, "LinSteady"), (12, "LinPower"), (16, "StagedConst"), (13, "LinMSStat"), (17, "NonMSStat"), (14, "Hyperstatic"), (9, "LinMoving")), from + ".Type"); // 13: a wave pattern's own case (sap-vars y005); 4, 7: P16a; 9: P17c
                // The initial condition: the first number of the block after the type, the case it starts from (1-based),
                // 0 for zero (sap-vars v063: LS2 from NL1). An RS case has none in SAP2000's export but its modal case,
                // the place at bytes 4-7 (P17a CPM-RSM on CPM-MOD); a hyperstatic case its base case at bytes 8-11 (P17a CPM-HYP).
                var initial = BitConverter.ToInt32(At(c, 6).Bytes, 0);
                if (type == 4) Add(row, "ModalCase", Name(cases, BitConverter.ToInt32(At(c, 6).Bytes, 4), $"Load case {name}'s modal case"), from + ".6 bytes 4-7 -> LoadCases");
                // A steady state or PSD case solved by modes shows its modal case in place of a start (W7).
                else if (type is not (11 or 12) || BitConverter.ToInt32(At(c, 6).Bytes, 4) == 0) Add(row, "InitialCond", initial == 0 ? "Zero" : Name(cases, initial, $"Load case {name}'s initial case"), from + ".6 bytes 0-3 -> LoadCases");
                if (type is 5 or 6 || type is 7 or 8 or 11 or 12 && BitConverter.ToInt32(At(c, 6).Bytes, 4) != 0) Add(row, "ModalCase", Name(cases, BitConverter.ToInt32(At(c, 6).Bytes, 4), $"Load case {name}'s modal case"), from + ".6 bytes 4-7 -> LoadCases (S06)");
                if (SdbEdits.IsFrequencyHistory(c) && c.Field("SSIControl")?.Field("SoilProfile") is { } profile) Add(row, "IncludeSSI", profile.Number > 0 && c.Items![24] is { Bytes.Length: 41 } own && own.Bytes[SdbEdits.IncludesSoil] != 0 ? "Yes" : "No", from + ".SSIControl.SoilProfile, .24 byte 24");
                if (type == 14) Add(row, "BaseCase", Name(cases, BitConverter.ToInt32(At(c, 6).Bytes, 8), $"Load case {name}'s base case"), from + ".6 bytes 8-11 -> LoadCases");
                // Design type and action, and whether each is the program's or the user's, and whether the case is run:
                // whole numbers in the hysteretic damping block (sap-vars v060, v061, v062; the types are the load
                // pattern's codes).
                if (c.Field("HystereticDamping") is { Items: [{ Kind: Kind.Raw } hd] } && hd.Bytes.Length >= 96)
                {
                    var b = hd.Bytes;
                    Add(row, "DesTypeOpt", Word($"Load case {name} design type option", BitConverter.ToInt32(b, 39), (0, "Prog Det"), (1, "User")), from + ".HystereticDamping[0] bytes 39-42");
                    Add(row, "DesignType", Word($"Load case {name} design type", BitConverter.ToInt32(b, 35), (1, "Dead"), (2, "Super Dead"), (3, "Live"), (5, "Quake"), (6, "Wind"), (8, "Other"), (14, "Wave"), (34, "Prestress"), (59, "Transportation"), (9, "Vehicle Live"), (4, "Reducible Live"), (7, "Snow"), (10, "Temperature"), (11, "Roof Live"), (12, "Notional")), from + ".HystereticDamping[0] bytes 35-38"); // 9: a moving load case (P17c)
                    // Whether the design action is the program's or the user's: the whole number at byte 47 (sap-vars w004, User with Short-Term Composite).
                    Add(row, "DesActOpt", Word($"Load case {name} design action option", BitConverter.ToInt32(b, 47), (0, "Prog Det"), (1, "User")), from + ".HystereticDamping[0] bytes 47-50");
                    Add(row, "DesignAct", Word($"Load case {name} design action", BitConverter.ToInt32(b, 43), (1, "Non-Composite"), (2, "Short-Term Composite"), (3, "Long-Term Composite"), (4, "Staged"), (5, "Other")), from + ".HystereticDamping[0] bytes 43-46");
                    // Byte 92 is proven for the static, nonlinear, modal and hyperstatic (Model-B), response spectrum, history, buckling, steady state and PSD (W1, W3, W7) and moving load (C1n) cases only: the wave pattern's own multi-step
                    // case has 1 there too while SAP2000 shows it not run (sap-vars y005), so its run flag is elsewhere; one of its own (field 5
                    // 0) has it here (Z4 MSL and MSN, 2026-12-23).
                    if (type is 1 or 2 or 3 or 9 or 14 or (>= 4 and <= 8) or 10 or 11 or 12 or 16 or 17 || type == 13 && At(c, 5).Number == 0) Add(row, "RunCase", b[92] != 0 ? "Yes" : "No", from + ".HystereticDamping[0] byte 92");
                }
                Add(row, "GUID", c.Field("Guid")!.Text, from + ".Guid");
                if (c.Field("Notes")!.Text is { Length: > 0 } note) Add(row, "Notes", note, from + ".Notes");
                if (type == 3 && c.Field("SolutionControl") is { Items: [{ Kind: Kind.Raw } control] } && control.Bytes.Length >= 37)
                {
                    // Modal: the solution control's raw bytes start with the most modes (a whole number) and, at
                    // byte 12, the eigenvalue tolerance. The other settings there are not proven yet.
                    var m = Row("CASE - MODAL 1 - GENERAL");
                    Add(m, "Case", name, from + ".Name");
                    var b = control.Bytes;
                    Add(m, "ModeType", Word($"Modal case {name} type", BitConverter.ToInt32(b, 8), (1, "Eigen"), (2, "Ritz")), from + ".SolutionControl.0 bytes 8-11");
                    Add(m, "MaxNumModes", BitConverter.ToInt32(b, 0).ToString(CultureInfo.InvariantCulture), from + ".SolutionControl.0 bytes 0-3");
                    Add(m, "MinNumModes", BitConverter.ToInt32(b, 4).ToString(CultureInfo.InvariantCulture), from + ".SolutionControl.0 bytes 4-7 (sap-vars v064)");
                    // A Ritz case gives no eigen settings (sap-vars v066).
                    if (BitConverter.ToInt32(b, 8) == 1)
                    {
                        Add(m, "EigenShift", N(BitConverter.ToDouble(b, 28)), from + ".SolutionControl.0 bytes 28-35 (sap-vars v064)");
                        Add(m, "EigenCutoff", N(BitConverter.ToDouble(b, 20)), from + ".SolutionControl.0 bytes 20-27 (sap-vars v064)");
                        Add(m, "EigenTol", N(BitConverter.ToDouble(b, 12)), from + ".SolutionControl.0 bytes 12-19");
                        Add(m, "AutoShift", b[36] != 0 ? "Yes" : "No", from + ".SolutionControl.0 byte 36 (sap-vars v065)");
                    }
                }
                if (type == 9) MovingCase(c, name, from);
                if (SdbEdits.IsFrequencyHistory(c)) { FrequencyHistory(c, from, name); continue; }
                if (type is >= 4 and <= 8) { SpectrumOrHistory(c, from, name, type); continue; }
                if (type == 10) { Buckling(c, from, name); continue; }
                if (type == 16) { Settings(c, from, name, 16); Stages(c, from, name); continue; }
                if (type is 11 or 12) { SteadyOrPower(c, from, name, type == 11 ? "STEADY STATE" : "POWER SPECTRAL DENSITY"); continue; }
                if (type is 13 or 17) { if (type == 17) Settings(c, from, name, 17); MultiStep(c, from, name); continue; }
                if (type is not (1 or 2)) continue; // a nonlinear static case lists its loads in the same table (SAP2000 26.3 export)
                if (type == 2) Settings(c, from, name, 2);
                var loads = List(c, "Loads");
                for (var k = 0; k < loads.Count; k++)
                {
                    var l = loads[k];
                    var lf = $"{from}.Loads[{k}]";
                    var loadType = l.Field("LoadType")!.Number;
                    // A load whose pattern is gone (place 0) has no row: SAP2000 26.3 leaves it out of its own text too (older-values, 2027-01-02).
                    if (loadType == 1 && l.Field("LoadPattern")!.Number == 0) { notes.Add($"Load case {name} has a load without a pattern; SAP2000 counts it as none, so it is left out."); continue; }
                    var r = Row("CASE - STATIC 1 - LOAD ASSIGNMENTS");
                    Add(r, "Case", name, from + ".Name");
                    Add(r, "LoadType", Word($"Load case {name} load type", loadType, (1, "Load pattern")), lf + ".LoadType");
                    if (loadType == 1) Add(r, "LoadName", Name(patterns, l.Field("LoadPattern")!.Number, $"Load case {name}'s pattern"), lf + ".LoadPattern -> LoadPatterns");
                    Add(r, "LoadSF", N(l.Field("ScaleFactor")!.Double), lf + ".ScaleFactor");
                }
            }
        }

        /// <summary>A moving load case's lane assignments, the lanes each loads and its MultiLane factors, as SAP2000 26.3
        /// exported P17c, P17e and P17f (2026-12-16): the class and lanes by place from 1, and one factor for each lane of
        /// the model, its number of lanes loaded the factor's place.</summary>
        void MovingCase(Value c, string name, string from)
        {
            var misc = model.Field("BridgeMisc");
            var laneList = misc?.Field("Lanes")?.Items ?? [];
            var classList = misc?.Field("VehicleClasses")?.Items ?? [];
            var assigns = List(c, "MovingAssignments");
            for (var k = 0; k < assigns.Count; k++)
            {
                var a = assigns[k];
                var af = $"{from}.MovingAssignments[{k}]";
                var num = (k + 1).ToString(CultureInfo.InvariantCulture);
                var r = Row("CASE - MOVING LOAD 1 - LANE ASSIGNMENTS");
                Add(r, "Case", name, from + ".Name");
                Add(r, "AssignNum", num, af);
                Add(r, "VehClass", Name(classList, a.Field("Class")!.Number, $"Moving load case {name}'s vehicle class"), af + ".Class -> BridgeMisc.VehicleClasses");
                Add(r, "ScaleFactor", N(a.Field("Scale")!.Double), af + ".Scale");
                Add(r, "MinLoaded", a.Field("MinLoaded")!.Number.ToString(CultureInfo.InvariantCulture), af + ".MinLoaded");
                Add(r, "MaxLoaded", a.Field("MaxLoaded")!.Number.ToString(CultureInfo.InvariantCulture), af + ".MaxLoaded");
                var lanes = List(a, "Lanes");
                for (var j = 0; j < lanes.Count; j++)
                {
                    var l = Row("CASE - MOVING LOAD 2 - LANES LOADED");
                    Add(l, "Case", name, from + ".Name");
                    Add(l, "AssignNum", num, af);
                    Add(l, "Lane", Name(laneList, lanes[j].Number, $"Moving load case {name}'s lane"), $"{af}.Lanes[{j}] -> BridgeMisc.Lanes");
                }
            }
            var factors = List(c, "LaneFactors");
            for (var k = 0; k < factors.Count; k++)
            {
                var f = Row("CASE - MOVING LOAD 3 - MULTILANE FACTORS");
                Add(f, "Case", name, from + ".Name");
                Add(f, "NumberLanes", (k + 1).ToString(CultureInfo.InvariantCulture), $"{from}.LaneFactors[{k}] (its place)");
                Add(f, "ScaleFactor", N(factors[k].Items![2].Double), $"{from}.LaneFactors[{k}].2");
            }
        }

        // An RS case (type 4) and a linear direct integration history case (type 7) as SAP2000 26.3 saved them in P16a and
        // P17a (CPM-RSX, CPM-RSY, CPM-RSA, CPM-RSM, CPM-THL; SdbEdits.AddResponseSpectrumCase and AddLinearHistoryCase).
        // The settings of both are read by SdbEdits.CaseFields.
        void SpectrumOrHistory(Value c, string from, string name, long type)
        {
            var functions = List(model, "Functions");
            var loads = List(c, "Loads");
            Settings(c, from, name, (int)type);
            Damping(c, from, name, (int)type);
            if (type == 8) Collapse(c, from, name);
            if (type == 4)
            {
                for (var k = 0; k < loads.Count; k++)
                {
                    var l = loads[k]; var lf = $"{from}.Loads[{k}]";
                    var r = Row("CASE - RESPONSE SPECTRUM 2 - LOAD ASSIGNMENTS");
                    Add(r, "Case", name, from + ".Name");
                    if (l.Field("LoadType")!.Number == 5) // Displacement Inertia Loading: a load pattern, with no direction (DIL2, 2026-12-23).
                    {
                        Add(r, "LoadName", Name(List(model, "LoadPatterns"), l.Field("LoadPattern")!.Number, $"RS case {name}'s load pattern"), lf + ".LoadPattern -> LoadPatterns");
                        Add(r, "Function", Name(functions, BitConverter.ToInt32(At(l, 3).Bytes, 0), $"RS case {name}'s function"), lf + ".3 bytes 0-3 -> Functions");
                        Add(r, "Angle", N(At(l, 6).Double), lf + ".6");
                        Add(r, "LoadSF", N(l.Field("ScaleFactor")!.Double), lf + ".ScaleFactor");
                        continue;
                    }
                    Add(r, "LoadName", Word($"RS case {name} direction", l.Field("LoadPattern")!.Number, AccelWays), lf + ".LoadPattern");
                    Add(r, "CoordSys", LoadSystem(At(l, 5).Number, $"RS case {name}'s coordinate system"), lf + ".5 -> CoordSystems (C1k)");
                    Add(r, "Function", Name(functions, BitConverter.ToInt32(At(l, 3).Bytes, 0), $"RS case {name}'s function"), lf + ".3 bytes 0-3 -> Functions");
                    Add(r, "Angle", N(At(l, 6).Double), lf + ".6");
                    Add(r, l.Field("LoadPattern")!.Number > 3 ? "RotAccSF" : "TransAccSF", N(l.Field("ScaleFactor")!.Double), lf + ".ScaleFactor");
                }
                // Override Eccentricities (F7 RS-NRC, 2026-12-22): the diaphragms' places among the constraints and a value for each.
                if (c.Field("HystereticDamping")?.Items?[0].Items is { Count: > 0 } lists && lists.Find(x => x.Name == "EccDiaphragms")?.Items is { } on && lists.Find(x => x.Name == "EccValues")?.Items is { } values && on.Count == values.Count)
                    for (var k = 0; k < on.Count; k++)
                    {
                        var r = Row(SdbEdits.SpectrumOverrides);
                        Add(r, "Case", name, from + ".Name");
                        Add(r, "Diaphragm", Name(List(model, "Constraints"), on[k].Number, $"RS case {name}'s diaphragm"), from + $".HystereticDamping.EccDiaphragms[{k}] -> Constraints");
                        Add(r, "Eccen", N(values[k].Double), from + $".HystereticDamping.EccValues[{k}]");
                    }
                return;
            }
            HistoryLoads(type is 5 or 6 ? SdbEdits.ModalHistory : SdbEdits.DirectHistory, c, from, name);
        }

        static (long, string)[] AccelWays => [.. SdbEdits.AccelWays.Select((w, i) => (i + 1L, w))];

        /// <summary>A linear history in the frequency domain (C1j FD1, SAP2000 26.3, 2026-12-23; SdbEdits.FrequencyHistory.cs).</summary>
        void FrequencyHistory(Value c, string from, string name)
        {
            const string table = SdbEdits.FrequencyHistory;
            if (SdbEdits.FrequencyHistoryOf(c, model) is not { } x) { Word($"Load case {name}, a history in the frequency domain with settings", 0); return; }
            void Put(string part, params (string Key, string Value, string From)[] fields)
            {
                var row = Row(table + part);
                Add(row, "Case", name, from + ".Name");
                foreach (var (key, value, place) in fields) Add(row, key, value, from + place);
            }
            static string I(int n) => n.ToString(CultureInfo.InvariantCulture);
            Put("1 - GENERAL", ("HistoryType", x.Periodic ? "Periodic" : "Transient", ".NonlinearDisp bytes 104-107"), ("OutSteps", I(x.Steps), ".SolutionControl.0 bytes 44-47"),
                ("StepSize", N(x.StepSize), ".SolutionControl.0 bytes 48-55"), ("DampingType", x.Damping.ByFrequency.Count > 0 ? "Interpolated" : "Constant", ".HystereticDamping bytes 0-3 (1, 2)"));
            if (x.Damping.ByFrequency.Count > 0) DampingByFrequency(table + "4 - INTERPOLATED DAMPING", x.Damping, from, name);
            else Put("3 - CONSTANT DAMPING", ("MassCoeff", N(x.Damping.Mass), ".HystereticDamping bytes 4-11"), ("StiffCoeff", N(x.Damping.Stiffness), ".HystereticDamping bytes 12-19"));
            Put("5 - INTEGRATION PARAMETERS", ("SubSteps", I(x.SubSteps), ".24 bytes 25-28"), ("PadFact", N(x.PadFactor), ".24 bytes 29-36"), ("TimeStepAdj", SdbEdits.TimeStepAdjustments[x.Adjust], ".24 bytes 37-40"));
            HistoryLoads(table, c, from, name);
            if (x.Soil is not { } s) return;
            static string YesNo(bool on) => on ? "Yes" : "No";
            Put("6 - SSI CONTROL PARAMETERS", [("SoilProfile", s.Profile, ".SSIControl.SoilProfile -> SoilProfiles"), ("TopSoilElev", N(s.TopElevation), ".SSIControl.TopElevation"), ("X", N(s.X), ".SSIControl.X"), ("Y", N(s.Y), ".SSIControl.Y"),
                ("ZLayer", s.Layer, ".SSIControl.ZLayer -> the profile's Layers"), ("RadiusType", s.Radius is null ? "Auto" : "User", ".SSIControl.AutoRadius"), .. s.Radius is { } own ? new[] { ("UserRadius", N(own), ".SSIControl.UserRadius") } : [],
                ("NumLayersHS", I(s.HalfSpaceLayers), ".SSIControl.HalfSpaceLayers")]);
            // The waves of the case's own type alone (CK3-soil), and at each frequency the shares of those it includes.
            var rsp = s.WaveType == 1;
            Put("7 - SSI WAVE FIELD PARAMETERS", [("WaveType", rsp ? SdbEdits.WavesRSP : SdbEdits.WavesSHL, ".WaveField.WaveType"), ("AngleProp", N(s.PropagationAngle), ".WaveField.PropagationAngle"), .. rsp
                ? new[] { ("IncludeR", YesNo(s.R), ".WaveField.IncludeR"), ("IncludeSV", YesNo(s.SV), ".WaveField.IncludeSV"), ("IncludeP", YesNo(s.P), ".WaveField.IncludeP"), ("IncAngleSV", N(s.AngleSV), ".WaveField.AngleSV"), ("IncAngleP", N(s.AngleP), ".WaveField.AngleP") }
                : [("IncludeSH", YesNo(s.SH), ".WaveField.IncludeSH"), ("IncludeL", YesNo(s.L), ".WaveField.IncludeL"), ("IncAngleSH", N(s.AngleSH), ".WaveField.AngleSH")]]);
            foreach (var q in s.Ratios)
                Put("8 - SSI WAVE COMPOSITION RATIOS", [("Frequency", N(q.Frequency), ".WaveField.CompositionRatios"), .. new[] { (rsp && s.R, "RWaveRatio", q.R), (rsp && s.SV, "SVWaveRatio", q.SV), (rsp && s.P, "PWaveRatio", q.P), (!rsp && s.SH, "SHWaveRatio", q.SH), (!rsp && s.L, "LWaveRatio", q.L) }
                    .Where(w => w.Item1).Select(w => (w.Item2, N(w.Item3), ".WaveField.CompositionRatios"))]);
            var a = s.Response;
            const string at = ".SSIFrequencyResponse";
            var fields = new List<(string, string, string)>();
            // SAP2000's own row of a case that works out every frequency has the case's name alone (CK3-soil).
            if (a.Interpolate) fields.Add(("IsFreqReInt", "Yes", at));
            if (a.Interpolate || !a.Limit || a.Max != 500) { fields.Add(("IsMaxFreq", YesNo(a.Limit), at)); if (a.Limit) fields.Add(("MaxFreq", N(a.Max), at)); }
            if (a.Interpolate)
            {
                if (a.ModalCase is { } modal) fields.Add(("ModalCase", modal, at + ".ModalCase -> LoadCases"));
                fields.Add(("IsUnifInc", YesNo(a.Even), at));
                if (a.Even) fields.AddRange([("FirstFreq", N(a.First), at), ("LastFreq", N(a.Last), at), ("NumFreqInc", I(a.Steps), at)]);
                fields.AddRange([("IsModalFreq", YesNo(a.AtModes), at), ("IsDeviation", YesNo(a.ByDeviation), at), ("IsSpecFreq", YesNo(a.AtSpecified), at)]);
            }
            for (var k = 0; k < Math.Max(1, Math.Max(a.Deviations.Count, a.Specified.Count)); k++)
                Put("9 - SSI RESPONSE INTERPOLATION", [.. k == 0 ? fields : [], .. k < a.Deviations.Count ? new[] { ("Deviation", N(a.Deviations[k]), at + ".Deviation") } : [], .. k < a.Specified.Count ? new[] { ("SpecFreq", N(a.Specified[k]), at + ".Frequency") } : []]);
        }

        /// <summary>Hysteretic damping by frequency; SAP2000 names the units in the first row only (CK3-damping, 2026-12-31).</summary>
        void DampingByFrequency(string table, SdbEdits.HystereticDamping damping, string from, string name)
        {
            for (var k = 0; k < damping.ByFrequency.Count; k++)
            {
                var (at, row) = (damping.ByFrequency[k], Row(table));
                Add(row, "Case", name, from + ".Name");
                if (k == 0) Add(row, "FreqUnits", damping.Rpm ? "RPM" : "Hz", from + ".HystereticDamping bytes 20-23 (1, 2)");
                Add(row, "Frequency", N(at.Frequency), from + $".HystereticDamping.DampFrequencies[{k}]");
                Add(row, "MassCoeff", N(at.Mass), from + $".HystereticDamping.DampMass[{k}]");
                Add(row, "StiffCoeff", N(at.Stiffness), from + $".HystereticDamping.DampStiffness[{k}]");
            }
        }

        /// <summary>Define > Soil Profiles, a row for each layer (CK3-profiles, 2026-12-31).</summary>
        void SoilProfiles()
        {
            var materials = List(model, "Materials");
            var profiles = model.Field("SoilProfiles")?.Items ?? [];
            for (var i = 0; i < profiles.Count; i++)
            {
                var (p, from) = (profiles[i], $"SoilProfiles[{i}]");
                var name = p.Field("Name")!.Text;
                var layers = p.Field("Layers")?.Items ?? [];
                for (var k = 0; k < layers.Count; k++)
                {
                    var (l, lf, r) = (layers[k], $"{from}.Layers[{k}]", Row("SOIL PROFILE DEFINITIONS"));
                    Add(r, "SoilProName", name, from + ".Name");
                    Add(r, "LayerName", l.Field("Name")!.Text, lf + ".Name");
                    Add(r, "Material", Name(materials, l.Field("Material")!.Number, $"Soil profile {name}'s material"), lf + ".Material -> Materials");
                    Add(r, "Thickness", N(l.Field("Thickness")!.Double), lf + ".Thickness");
                    Add(r, "Color", ColorOrNumber(l.Field("Color")!.Number), lf + ".Color");
                    if (k > 0) continue;
                    var half = p.Field("IsHalfSpace")!.Number != 0;
                    Add(r, "IsHalfSpace", half ? "Yes" : "No", from + ".IsHalfSpace");
                    if (half) Add(r, "HSMaterial", Name(materials, p.Field("HalfSpaceMaterial")!.Number, $"Soil profile {name}'s half space"), from + ".HalfSpaceMaterial -> Materials");
                    if (p.Field("Notes")!.Text is { Length: > 0 } notes) Add(r, "Notes", notes, from + ".Notes");
                }
            }
        }

        /// <summary>The loads of a history, in the table of its kind.</summary>
        void HistoryLoads(string history, Value c, string from, string name)
        {
            var functions = List(model, "Functions");
            var loads = List(c, "Loads");
            for (var k = 0; k < loads.Count; k++)
            {
                var l = loads[k]; var lf = $"{from}.Loads[{k}]";
                var twelve = At(l, 3).Bytes.Concat(BitConverter.GetBytes((int)At(l, 4).Number)).ToArray();
                var r = Row(history + "2 - LOAD ASSIGNMENTS");
                Add(r, "Case", name, from + ".Name");
                // A load pattern (1, S06) or a ground acceleration (2, P16a). Before S06 every load was read as an acceleration.
                var pattern = l.Field("LoadType")!.Number == 1;
                Add(r, "LoadType", Word($"History case {name} load type", l.Field("LoadType")!.Number, (1, "Load pattern"), (2, "Accel")), lf + ".LoadType");
                if (pattern) Add(r, "LoadName", Name(patterns, l.Field("LoadPattern")!.Number, $"History case {name}'s pattern"), lf + ".LoadPattern -> LoadPatterns");
                else Add(r, "LoadName", "Accel " + Word($"History case {name} direction", l.Field("LoadPattern")!.Number, AccelWays), lf + ".LoadPattern");
                Add(r, "Function", Name(functions, BitConverter.ToInt32(twelve, 0), $"History case {name}'s function"), lf + ".3 bytes 0-3 -> Functions");
                Add(r, pattern ? "LoadSF" : l.Field("LoadPattern")!.Number > 3 ? "RotAccSF" : "TransAccSF", N(l.Field("ScaleFactor")!.Double), lf + ".ScaleFactor");
                Add(r, "TimeFactor", N(BitConverter.ToDouble(twelve, 4)), lf + ".3 bytes 4-7 and .4");
                Add(r, "ArrivalTime", N(BitConverter.ToDouble(At(l, 8).Bytes, 0)), lf + ".8 bytes 0-7");
                if (pattern) continue;
                Add(r, "CoordSys", LoadSystem(At(l, 5).Number, $"History case {name}'s coordinate system"), lf + ".5 -> CoordSystems");
                Add(r, "Angle", N(At(l, 6).Double), lf + ".6 (V1)");
            }
        }

        // A steady state (type 11) and a power spectral density case (type 12) as SAP2000 26.3 saved CPM-SS and CPM-PSD, at its
        // defaults (S08) and with frequencies, damping and two loads (V5, 2026-12-22). Every save solved directly, so where
        // the record keeps the solution type came from W7, the same two cases solved by modes (1; 2 directly).
        void SteadyOrPower(Value c, string from, string name, string kind)
        {
            var functions = List(model, "Functions");
            var steps = At(c, 24).Bytes;
            var g = Row($"CASE - {kind} 1 - GENERAL");
            Add(g, "Case", name, from + ".Name");
            if (SdbEdits.CaseBlock(c, "NonlinearDisp") is { Bytes.Length: >= 74 } solve)
                Add(g, "SolType", Word($"Load case {name} solution type", BitConverter.ToInt32(solve.Bytes, 70), (1, "Modal"), (2, "Direct")), from + ".NonlinearDisp bytes 75-78 (W7)");
            Add(g, "FirstFreq", N(BitConverter.ToDouble(steps, 0)), from + ".24 bytes 0-7");
            Add(g, "LastFreq", N(BitConverter.ToDouble(steps, 8)), from + ".24 bytes 8-15");
            Add(g, "NumFreqInc", BitConverter.ToInt32(steps, 16).ToString(CultureInfo.InvariantCulture), from + ".24 bytes 16-19");
            if (SdbEdits.HystereticOf(c) is { ByFrequency.Count: > 0 } byFrequency)
            {
                Add(g, "DampingType", "Interpolated", from + ".HystereticDamping bytes 0-3 (2)");
                DampingByFrequency($"CASE - {kind} 7 - INTERPOLATED DAMPING", byFrequency, from, name);
            }
            else if (c.Field("HystereticDamping")?.Items is [{ Kind: Kind.Raw, Bytes.Length: >= 20 } hd] && BitConverter.ToInt32(hd.Bytes, 0) == 1)
            {
                Add(g, "DampingType", "Constant", from + ".HystereticDamping bytes 0-3 (1)");
                var d = Row($"CASE - {kind} 6 - CONSTANT DAMPING");
                Add(d, "Case", name, from + ".Name");
                Add(d, "MassCoeff", N(BitConverter.ToDouble(hd.Bytes, 4)), from + ".HystereticDamping bytes 4-11");
                Add(d, "StiffCoeff", N(BitConverter.ToDouble(hd.Bytes, 12)), from + ".HystereticDamping bytes 12-19");
            }
            // Frequencies asked for beside the even ones: which kinds (three flags) and the two lists, in the order of SAP2000's tables 3 to 5.
            if (SdbEdits.AddedFrequencies(c) is { } added && (added.Modes || added.Deviations || added.Specified))
            {
                var at = from + ".AdditionalFrequencies";
                var a = Row($"CASE - {kind} 3 - ADDED FREQUENCIES GENERAL");
                Add(a, "Case", name, from + ".Name");
                Add(a, "AddMFreq", added.Modes ? "Yes" : "No", at + " byte 0");
                Add(a, "AddMDev", added.Deviations ? "Yes" : "No", at + " byte 1");
                Add(a, "AddSpFreq", added.Specified ? "Yes" : "No", at + " byte 2");
                foreach (var (table, field, values) in new[] { ("4 - ADDED FREQUENCY DEVIATIONS", "Deviation", added.Deviation), ("5 - ADDED SPECIFIED FREQUENCIES", "Frequency", added.Frequency) })
                    foreach (var v in values) { var x = Row($"CASE - {kind} {table}"); Add(x, "Case", name, from + ".Name"); Add(x, field, N(v), at); }
            }
            var loads = List(c, "Loads");
            for (var k = 0; k < loads.Count; k++)
            {
                var l = loads[k]; var lf = $"{from}.Loads[{k}]";
                var r = Row($"CASE - {kind} 2 - LOAD ASSIGNMENTS");
                Add(r, "Case", name, from + ".Name");
                var pattern = l.Field("LoadType")!.Number == 1;
                Add(r, "LoadType", Word($"Load case {name} load type", l.Field("LoadType")!.Number, (1, "Load pattern"), (2, "Accel")), lf + ".LoadType");
                Add(r, "LoadName", pattern ? Name(patterns, l.Field("LoadPattern")!.Number, $"Load case {name}'s pattern")
                    : "Accel " + Word($"Load case {name} direction", l.Field("LoadPattern")!.Number, (1, "U1"), (2, "U2"), (3, "U3")), lf + ".LoadPattern");
                Add(r, "Function", Name(functions, BitConverter.ToInt32(At(l, 3).Bytes, 0), $"Load case {name}'s function"), lf + ".3 bytes 0-3 -> Functions");
                Add(r, pattern ? "LoadSF" : "TransAccSF", N(l.Field("ScaleFactor")!.Double), lf + ".ScaleFactor");
                Add(r, "PhaseAngle", N(BitConverter.ToDouble(At(l, 8).Bytes, 21)), lf + ".8 bytes 21-28");
                if (pattern) continue;
                Add(r, "CoordSys", "GLOBAL", lf);
                Add(r, "Angle", N(At(l, 6).Double), lf + ".6");
            }
        }

        /// <summary>The loads of a multi-step static case, linear or nonlinear, with the steps each uses where they are not
        /// SAP2000's own (Z4 MSL and MSN, 2026-12-23).</summary>
        void MultiStep(Value c, string from, string name)
        {
            var loads = List(c, "Loads");
            for (var k = 0; k < loads.Count; k++)
            {
                var (l, lf) = (loads[k], $"{from}.Loads[{k}]");
                var r = Row(SdbSave.MultiStepTable);
                Add(r, "Case", name, from + ".Name");
                var kind = l.Field("LoadType")!.Number;
                Add(r, "LoadType", Word($"Load case {name} load type", kind, (1, "Load pattern")), lf + ".LoadType");
                if (kind != 1) continue;
                var pattern = Name(patterns, l.Field("LoadPattern")!.Number, $"Load case {name}'s pattern");
                Add(r, "LoadName", pattern, lf + ".LoadPattern -> LoadPatterns");
                Add(r, "LoadSF", N(l.Field("ScaleFactor")!.Double), lf + ".ScaleFactor");
                if (SdbEdits.StepsOf(l, pattern ?? "") is not { } s) { notes.Add($"Load case {name}: the steps of its load {pattern} are not learnt yet; left out."); continue; }
                if (!s.User && s.Start == 1 && s.Extrapolate == "Last Step") continue;
                Add(r, "StepRange", s.User ? "User" : "All", lf + ".8 byte 29");
                if (s.User) { Add(r, "FirstStep", s.First.ToString(CultureInfo.InvariantCulture), lf + ".8 byte 33"); Add(r, "LastStep", s.Last.ToString(CultureInfo.InvariantCulture), lf + ".8 byte 37"); }
                Add(r, "StartStep", s.Start.ToString(CultureInfo.InvariantCulture), lf + ".8 byte 41");
                Add(r, "Extrapolate", s.Extrapolate, lf + ".8 byte 45");
            }
        }

        // Every setting of the case, by SAP2000's tables (SdbEdits.CaseFields; V1 and V2, 2026-12-22).
        void Settings(Value c, string from, string name, int type)
        {
            foreach (var table in SdbEdits.CaseFields.Where(f => f.Types.Contains(type)).GroupBy(f => f.Table, StringComparer.Ordinal))
            {
                var g = Row(table.Key);
                Add(g, "Case", name, from + ".Name");
                foreach (var w in SdbEdits.CaseWords.Where(w => w.Types.Contains(type) && w.Table == table.Key)) Add(g, w.Field, w.Value, from + " (every save)");
                foreach (var f in table)
                    if (SdbEdits.CaseValue(c, f) is { } value) Add(g, f.Field, f.Field == "MonitorJt" ? int.Parse(value, CultureInfo.InvariantCulture) is > 0 and var j && j <= points.Count ? points[j - 1].Field("Name")!.Text : "" : value, $"{from}.{f.Block} byte {f.At}");
            }
        }

        /// <summary>A history's or response spectrum's damping other than constant, and its overrides by mode, in SAP2000's own
        /// tables (W2, W3 of 2026-12-22).</summary>
        void Damping(Value c, string from, string name, int type)
        {
            if (type is 7 or 8 && SdbEdits.CaseDamping.Of(c, additional: true) is { } added) Rows(added, SdbEdits.CaseDamping.Additional);
            if (SdbEdits.CaseDamping.Of(c) is { } d) Rows(d, type);
            void Rows(SdbEdits.CaseDamping damping, int of)
            {
            foreach (var (table, rows) in damping.Rows(of))
                foreach (var fields in rows)
                {
                    var r = Row(table);
                    Add(r, "Case", name, from + ".Name");
                    foreach (var (field, value) in fields) Add(r, field, value, from + " damping (W2, W3)");
                }
            }
        }

        /// <summary>The objects a nonlinear direct history removes, Consider Collapse on its first row as SAP2000 exports it (CD2, CD3 of
        /// 2026-12-23). SAP2000 also says No for the cases without once one case has it; that row holds nothing and is not given.</summary>
        void Collapse(Value c, string from, string name)
        {
            var first = true;
            foreach (var o in SdbEdits.Collapse(model, c, odd => notes.Add($"Load case {name} removes {odd}, which is not learnt yet; left out.")))
            {
                var r = Row(SdbEdits.CollapseTable);
                Add(r, "Case", name, from + ".Name");
                if (first) Add(r, "IsCollapse", "Yes", from + ".NonlinearDisp.NumRemoved");
                first = false;
                Add(r, "ObjectType", o.ObjectType, from + ".NonlinearDisp.Removed (CD3)");
                Add(r, "ObjectName", o.ObjectName, from + ".NonlinearDisp.Removed");
                Add(r, "RemoveTime", N(o.RemoveTime), from + ".NonlinearDisp.Removed");
                Add(r, "Duration", N(o.Duration), from + ".NonlinearDisp.Removed");
            }
        }

        // A staged construction case (type 16) as S08 and V5 saved CPM-STG: stages that add the group ALL (1), take a frame away (2)
        // and load a group with a pattern (4). What no save shows is left out by name.
        void Stages(Value c, string from, string name)
        {
            var groups = List(model, "Groups");
            var stages = c.Field("NonlinearDisp")?.Items is [{ } disp] ? List(disp, "Stages") : [];
            for (var k = 0; k < stages.Count; k++)
            {
                var s = stages[k]; var sf = $"{from}.NonlinearDisp.Stages[{k}]"; var stage = (k + 1).ToString(CultureInfo.InvariantCulture);
                var d = Row("CASE - STATIC 5 - NONLINEAR STAGE DEFINITIONS");
                Add(d, "Case", name, from + ".Name");
                Add(d, "Stage", stage, sf);
                Add(d, "Duration", N(s.Field("Duration")!.Double), sf + ".Duration");
                Add(d, "Output", Yes(s.Field("Output")!.Number), sf + ".Output");
                if (s.Field("Name")!.Text.Trim() is { Length: > 0 } output) Add(d, "OutputName", output, sf + ".Name");
                if (s.Field("Comment")!.Text.Trim() is { Length: > 0 } comment) Add(d, "Comment", comment, sf + ".Comment");
                List<Value> operations = List(s, "Operations"), types = List(s, "ObjTypes"), objects = List(s, "Objects"), ages = List(s, "Ages"),
                    loadTypes = At(s, 9).Items ?? [], loadNames = At(s, 10).Items ?? [], factors = List(s, "Factors");
                for (var j = 0; j < operations.Count; j++)
                {
                    var operation = operations[j].Number switch { 1 => "Add Structure", 2 => "Remove Structure", 3 => SdbEdits.LoadIfAdded, 4 => "Load Objects", _ => null };
                    var staged = j < types.Count ? SdbEdits.StagedTypes.FirstOrDefault(t => t.Number == types[j].Number) : default;
                    var on = staged.Word is null ? [] : List(model, staged.List);
                    var loaded = operation is "Load Objects" or SdbEdits.LoadIfAdded;
                    if (operation is null || staged.Word is null || j >= objects.Count || j >= ages.Count || objects[j].Number > on.Count
                        || loaded && (j >= loadTypes.Count || loadTypes[j].Number != 1 || j >= loadNames.Count || j >= factors.Count))
                    { notes.Add($"Staged case {name}, stage {stage}: operation {operations[j].Number} is not learnt yet; left out."); continue; }
                    var r = Row("CASE - STATIC 6 - NONLINEAR STAGE DATA");
                    Add(r, "Case", name, from + ".Name");
                    Add(r, "Stage", stage, sf);
                    Add(r, "Operation", operation, $"{sf}.Operations[{j}]");
                    Add(r, "ObjType", staged.Word, $"{sf}.ObjTypes[{j}]");
                    Add(r, "ObjName", Name(on, objects[j].Number, $"Staged case {name}'s object"), $"{sf}.Objects[{j}]");
                    if (operation == "Add Structure") Add(r, "Age", N(ages[j].Double), $"{sf}.Ages[{j}]");
                    if (!loaded) continue;
                    Add(r, "LoadType", "Load pattern", $"{sf}.9[{j}] (1)");
                    Add(r, "LoadName", Name(patterns, loadNames[j].Number, $"Staged case {name}'s pattern"), $"{sf}.10[{j}] -> LoadPatterns");
                    Add(r, "LoadSF", N(factors[j].Double), $"{sf}.Factors[{j}]");
                }
            }
        }

        // A buckling case (type 10) as S06 saved CPM-BUC: its modes at byte 40 of the solution control and its load patterns.
        void Buckling(Value c, string from, string name)
        {
            Settings(c, from, name, 10);
            var loads = List(c, "Loads");
            for (var k = 0; k < loads.Count; k++)
            {
                var l = loads[k]; var lf = $"{from}.Loads[{k}]";
                var r = Row("CASE - BUCKLING 2 - LOAD ASSIGNMENTS");
                Add(r, "Case", name, from + ".Name");
                Add(r, "LoadType", Word($"Buckling case {name} load type", l.Field("LoadType")!.Number, (1, "Load pattern")), lf + ".LoadType");
                if (l.Field("LoadType")!.Number == 1) Add(r, "LoadName", Name(patterns, l.Field("LoadPattern")!.Number, $"Buckling case {name}'s pattern"), lf + ".LoadPattern -> LoadPatterns");
                Add(r, "LoadSF", N(l.Field("ScaleFactor")!.Double), lf + ".ScaleFactor");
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
                    if (k == 0) Add(row, "ComboType", Word($"Combination {name} type", c.Field("Type")!.Number, (0, "Linear Add"), (1, "Envelope"), (2, "Abs Add"), (3, "SRSS"), (4, "Range Add")), from + ".Type"); // 1: big test Model-B (Wind-E)
                    // A combination's item is a load case (its first number 0, as every item compared has it).
                    // An item is a load case (first number 0) or a combination (1: big test Model-B, 0-PT-Hyperstatic in DStlS1).
                    var kind = At(item, 0).Number;
                    Add(row, "CaseName", kind == 0 ? Name(cases, item.Field("Case")!.Number, $"Combination {name}'s case") : kind == 1 ? Name(combos, item.Field("Case")!.Number, $"Combination {name}'s combination") : Word($"Combination {name} item kind", kind), cf + (kind == 1 ? ".Case -> Combinations" : ".Case -> LoadCases"));
                    Add(row, "ScaleFactor", N(item.Field("ScaleFactor")!.Double), cf + ".ScaleFactor");
                    if (k == 0)
                    {
                        // Design use: the second byte of field 26 is the automatic design flag (sap-vars v070); each
                        // design's use is the second of a pair of whole numbers, 0 none, 1 strength, 2 deflection
                        // (v071 to v075).
                        Add(row, "AutoDesign", ((At(c, 26).Number >> 8) & 0xFF) != 0 ? "Yes" : "No", from + ".26 byte 1");
                        foreach (var (key, at) in new[] { ("SteelDesign", 9), ("ConcDesign", 11), ("AlumDesign", 13), ("ColdDesign", 15) })
                            Add(row, key, Word($"Combination {name} {key}", At(c, at).Number, (0, "None"), (1, "Strength"), (2, "Deflection")), $"{from}.{at}");
                        Add(row, "GUID", c.Field("Guid")!.Text, from + ".Guid");
                        if (c.Field("Notes")!.Text is { Length: > 0 } note) Add(row, "Notes", note, from + ".Notes");
                    }
                }
            }
        }

        /// <summary>The automatic design combination options, which SAP2000 writes once Design > (a design) > Select
        /// Design Combos is OK'd (sap-vars y002, y002b, 2026-12-04; the pile model has steel). Per design: field 0 the
        /// design (1 Steel, 2 Concrete), field 1 the automatic flag; per limit state: field 0 the kind (1 Strength,
        /// 2 Deflection) and one selection per load case in the model's case order, 2 where the case is used (y002 moved
        /// LIVE out: 2 -> 1; MODAL, not offered, is 0).</summary>
        void ComboOptions()
        {
            var all = List(model, "ComboOptions");
            for (var i = 0; i < all.Count; i++)
            {
                var o = all[i];
                var from = $"ComboOptions[{i}]";
                var design = At(o, 0).Number;
                string? Design() => Word($"Automatic combinations design", design, SdbEdits.DesignWords);
                var row = Row("AUTO COMBINATION OPTION DATA 01 - GENERAL");
                Add(row, "DesignType", Design(), from + ".0");
                Add(row, "AutoGen", Word("Automatic combinations flag", At(o, 1).Number, (0, "No"), (1, "Yes")), from + ".1");
                var states = List(o, "LimitStates");
                for (var k = 0; k < states.Count; k++)
                {
                    var ls = states[k];
                    var lf = $"{from}.LimitStates[{k}]";
                    var picks = List(ls, "CaseSelection");
                    for (var c = 0; c < picks.Count; c++)
                    {
                        if (At(picks[c], 1).Number != 2) continue;
                        var r = Row("AUTO COMBINATION OPTION DATA 02 - USER DATA");
                        Add(r, "DesignType", Design(), from + ".0");
                        Add(r, "LSType", Word("Automatic combinations limit state", At(ls, 0).Number, (1, "Strength"), (2, "Deflection")), lf + ".0");
                        Add(r, "LCName", Name(cases, c + 1, "Automatic combinations case"), $"{lf}.CaseSelection[{c}] -> LoadCases");
                    }
                }
            }
        }

        /// <summary>Joint forces (sap-writer x052, big test Model-B's 144): the joint and pattern by place, the six values.
        /// The system is 0 on every load seen, GLOBAL.</summary>
        void JointLoads()
        {
            var all = Nested(model, "JointForceLoads")?.Items ?? [];
            string[] keys = ["F1", "F2", "F3", "M1", "M2", "M3"];
            for (var i = 0; i < all.Count; i++)
            {
                var l = all[i];
                var from = $"JointForceLoads[{i}]";
                var row = Row("JOINT LOADS - FORCE");
                Add(row, "Joint", Object(points, l.Field("Point")!.Number, "A joint load's joint"), from + ".Point -> Points");
                Add(row, "LoadPat", Name(patterns, l.Field("Pattern")!.Number, "A joint load's pattern"), from + ".Pattern -> LoadPatterns");
                Add(row, "CoordSys", LoadSystem(Word("Joint load system", l.Field("CoordSys")!.Number, (0, "GLOBAL")) is null ? 0 : At(l, 6).Number, "A joint load's coordinate system"), from + ".6 -> CoordSystems");
                var values = List(l, "Values");
                for (var k = 0; k < keys.Length && k < values.Count; k++) Add(row, keys[k], N(values[k].Double), $"{from}.Values[{k}]");
                Add(row, "GUID", l.Field("Guid")!.Text, from + ".Guid");
            }
        }

        /// <summary>Joint ground displacements (TYJGDLoad) and frame gravity loads (TYGLoad), as SAP2000 26.3 saved them in
        /// P1 (pc-captures/tonight, 2026-12-14: joint 52 DEAD U3 -0.01; frame 213 DEAD MultiplierZ -1), both in GLOBAL.</summary>
        void GroundDisplacementsAndGravity()
        {
            var disps = List(model, "JointGroundDisplacements");
            string[] keys = ["U1", "U2", "U3", "R1", "R2", "R3"];
            for (var i = 0; i < disps.Count; i++)
            {
                var l = disps[i];
                var from = $"JointGroundDisplacements[{i}]";
                var row = Row("JOINT LOADS - GROUND DISPLACEMENT");
                Add(row, "Joint", Object(points, l.Field("Point")!.Number, "A ground displacement's joint"), from + ".Point -> Points");
                Add(row, "LoadPat", Name(patterns, l.Field("Pattern")!.Number, "A ground displacement's pattern"), from + ".Pattern -> LoadPatterns");
                Add(row, "CoordSys", LoadSystem(l.Items![^1].Bytes is { Length: 8 } x ? BitConverter.ToInt32(x) : 1, "A ground displacement's coordinate system"), from + " -> CoordSystems");
                var values = List(l, "Values");
                for (var k = 0; k < keys.Length && k < values.Count; k++) Add(row, keys[k], N(values[k].Double), $"{from}.Values[{k}]");
            }
            var gravity = List(model, "FrameGravityLoads");
            for (var i = 0; i < gravity.Count; i++)
            {
                var l = gravity[i];
                var from = $"FrameGravityLoads[{i}]";
                var row = Row("FRAME LOADS - GRAVITY");
                Add(row, "Frame", Object(frames, l.Field("Frame")!.Number, "A gravity load's frame"), from + ".Frame -> Frames");
                Add(row, "LoadPat", Name(patterns, l.Field("Pattern")!.Number, "A gravity load's pattern"), from + ".Pattern -> LoadPatterns");
                Add(row, "CoordSys", LoadSystem(l.Field("CoordSys")!.Number, "A gravity load's coordinate system"), from + ".CoordSys -> CoordSystems");
                Add(row, "MultiplierX", N(l.Field("X")!.Double), from + ".X");
                Add(row, "MultiplierY", N(l.Field("Y")!.Double), from + ".Y");
                Add(row, "MultiplierZ", N(l.Field("Z")!.Double), from + ".Z");
            }
        }

        /// <summary>The loads of links in SAP2000's three tables (C2f, 2026-12-23): gravity, a deformation, and a target force with where along the
        /// link each force is. Only the parts a load has are said.</summary>
        void LinkLoads()
        {
            var links = List(model, "Links");
            List<(string Key, string Value, string From)> Start(string table, Value l, string field, string from)
            {
                var row = Row(table);
                Add(row, "Link", Object(links, l.Field(field)!.Number, "A link load's link"), $"{from}.{field} -> Links");
                Add(row, "LoadPat", Name(patterns, l.Field("Pattern")!.Number, "A link load's pattern"), from + ".Pattern -> LoadPatterns");
                return row;
            }
            var gravity = model.Field("LinkGravityLoads")?.Items ?? [];
            for (var i = 0; i < gravity.Count; i++)
            {
                var (l, from) = (gravity[i], $"LinkGravityLoads[{i}]");
                var row = Start("LINK LOADS - GRAVITY", l, "Frame", from);
                Add(row, "CoordSys", LoadSystem(l.Field("CoordSys")!.Number, "A link gravity load's coordinate system"), from + ".CoordSys -> CoordSystems");
                foreach (var way in "XYZ") Add(row, "Multiplier" + way, N(l.Field(way.ToString())!.Double), $"{from}.{way}");
            }
            SixPartLoads("LinkDeformationLoads", "LINK LOADS - DEFORMATION", SdbEdits.DeformationNames, Start);
            SixPartLoads("LinkTargetForceLoads", "LINK LOADS - TARGET FORCE", SdbEdits.TargetForceNames, Start);
        }

        /// <summary>The deformations or target forces of links or frames: which of the six a load has, each one's value and, for a force, where it is.</summary>
        void SixPartLoads(string list, string table, string[] names, Func<string, Value, string, string, List<(string Key, string Value, string From)>> start)
        {
            var loads = model.Field(list)?.Items ?? [];
            for (var i = 0; i < loads.Count; i++)
            {
                var (l, from) = (loads[i], $"{list}[{i}]");
                var row = start(table, l, "Link", from);
                var (on, values, places) = (List(l, "Include"), List(l, "Values"), l.Field("RelLoc")?.Items ?? []);
                for (var k = 0; k < 6; k++) Add(row, "Include" + names[k], on[k].Number != 0 ? "Yes" : "No", $"{from}.Include[{k}]");
                for (var k = 0; k < 6; k++) if (on[k].Number != 0) Add(row, names[k], N(values[k].Double), $"{from}.Values[{k}]");
                for (var k = 0; k < places.Count; k++) if (on[k].Number != 0) Add(row, "RelLoc" + names[k], N(places[k].Double), $"{from}.RelLoc[{k}]");
            }
        }

        /// <summary>The strain, deformation and target force loads of frames (Q1b to Q1d, 2026-12-23).</summary>
        void FrameStrainLoads()
        {
            List<(string Key, string Value, string From)> Start(string table, Value l, string field, string from)
            {
                var row = Row(table);
                Add(row, "Frame", Object(frames, l.Field(field)!.Number, "A frame load's frame"), $"{from}.{field} -> Frames");
                Add(row, "LoadPat", Name(patterns, l.Field("Pattern")!.Number, "A frame load's pattern"), from + ".Pattern -> LoadPatterns");
                return row;
            }
            var strains = model.Field("FrameStrainLoads")?.Items ?? [];
            for (var i = 0; i < strains.Count; i++)
            {
                var (l, from) = (strains[i], $"FrameStrainLoads[{i}]");
                var row = Start("FRAME LOADS - STRAIN", l, "Frame", from);
                var kind = (int)l.Field("Component")!.Number;
                var known = kind >= 1 && kind <= SdbEdits.StrainComponents.Length;
                Add(row, "Component", known ? SdbEdits.StrainComponents[kind - 1] : Word("Frame strain load component", kind), from + ".Component");
                Add(row, kind > 3 ? "Curvature" : "Strain", N(l.Field("Value")!.Double), from + ".Value");
                var by = l.Field("JtPattern")!.Number;
                Add(row, "JtPattern", by > 0 ? Name(List(model, "JointPatterns"), by, "A frame strain load's joint pattern") : "None", from + ".JtPattern -> JointPatterns");
            }
            SixPartLoads("FrameDeformationLoads", "FRAME LOADS - DEFORMATION", SdbEdits.DeformationNames, Start);
            SixPartLoads("FrameTargetForceLoads", "FRAME LOADS - TARGET FORCE", SdbEdits.TargetForceNames, Start);
        }

        /// <summary>The prestress of tendons and the force limits of tendons and frames (TQ2 and TQ3, 2026-12-23).</summary>
        void TendonForcesAndLimits()
        {
            var loads = model.Field("TendonForceLoads")?.Items ?? [];
            for (var i = 0; i < loads.Count; i++)
            {
                var (l, from) = (loads[i], $"TendonForceLoads[{i}]");
                var p = SdbEdits.PrestressIn(l);
                var row = Row(SdbSave.TendonForces);
                Add(row, "Tendon", Object(frames, l.Field("Frame")!.Number, "A prestress's tendon"), from + ".Frame -> Frames");
                Add(row, "LoadPat", Name(patterns, l.Field("Pattern")!.Number, "A prestress's pattern"), from + ".Pattern -> LoadPatterns");
                Add(row, "LoadType", Word("Prestress type", l.Field("Kind")!.Number, (0, "Force"), (1, "Stress")), from + ".Kind");
                Add(row, p.Stress ? "Stress" : "Force", N(p.Value), from + ".Value");
                Add(row, "JackFrom", Word("Prestress jacked from", p.Jack, (1, "I-End"), (2, "J-End"), (3, "Both")), from + ".JackFrom");
                for (var k = 0; k < SdbEdits.PrestressLosses.Length; k++) Add(row, SdbEdits.PrestressLosses[k], N(p.Losses[k]), $"{from}.{SdbEdits.PrestressLosses[k]}");
                Add(row, "AutoBridge", "No", "TQ3");
            }
            for (var i = 0; i < frames.Count; i++)
            {
                if (frames[i].Items is not { } f || f.Count <= SdbEdits.FLimits || f[SdbEdits.FLimits].Bytes is not { Length: 18 } b || b[0] == 0 && b[1] == 0) continue;
                var (row, from) = (Row(SdbSave.ForceLimits), $"Frames[{i}].{SdbEdits.FLimits}");
                Add(row, "Frame", f[0].Text, $"Frames[{i}].Name");
                Add(row, "TensLimit", b[0] != 0 ? "Yes" : "No", from + " byte 0");
                Add(row, "CompLimit", b[1] != 0 ? "Yes" : "No", from + " byte 1");
                if (b[0] != 0) Add(row, "Tension", N(BitConverter.ToDouble(b, 2)), from + " bytes 2-9");
                if (b[1] != 0) Add(row, "Compression", N(BitConverter.ToDouble(b, 10)), from + " bytes 10-17");
            }
        }

        /// <summary>Cables and tendons are frames in the file; SAP2000 exports their loads, temperatures and limits in tables of their own, named by
        /// Cable or Tendon, with the load along them only (TQ2, TQ4 and TQ5, 2026-12-23).</summary>
        void CableAndTendonTables()
        {
            var kinds = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var f in frames)
                if (At(f, 42).Number == 2) kinds[f.Items![0].Text] = "Cable";
                else if (f.Field("PTTendon")?.Field("Segments")?.Items is { Count: > 0 }) kinds[f.Items![0].Text] = "Tendon";
            if (kinds.Count == 0) return;
            foreach (var end in SdbSave.FrameKinds)
                foreach (var name in new[] { "FRAME" + end, "CABLE" + end })
                {
                    if (!tables.TryGetValue(name, out var t)) continue;
                    foreach (var row in t.Rows.Where(r => r.Count > 0 && r[0].Key == "Frame" && kinds.ContainsKey(r[0].Value)).ToList())
                    {
                        var kind = kinds[row[0].Value];
                        t.Rows.Remove(row);
                        var own = Row(kind.ToUpperInvariant() + end);
                        foreach (var (key, value, from) in row)
                        {
                            if (key is "Cable" or "Tendon") continue;
                            if (end is " LOADS - DEFORMATION" && key is not ("Frame" or "LoadPat" or "IncludeU1" or "U1")) continue;
                            if (end is " LOADS - TARGET FORCE" && key is not ("Frame" or "LoadPat" or "IncludeP" or "P" or "RelLocP")) continue;
                            if (end is " LOADS - DISTRIBUTED" && (key.Contains("Dist", StringComparison.Ordinal) || key is "FOverLB" or "MOverLB")) continue;
                            own.Add((key == "Frame" ? kind : key is "FOverLA" or "MOverLA" ? key[..^1] : key, value, from));
                        }
                    }
                    if (t.Rows.Count == 0) tables.Remove(name);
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

        static readonly (long, string)[] Directions = [(1, "1"), (2, "2"), (3, "3"), (4, "X"), (5, "Y"), (6, "Z"), (7, "X Projected"), (8, "Y Projected"), (9, "Z Projected"), (10, "Gravity"), (11, "Grav Proj")]; // 1, 2, 3: local axes (sap-vars v050, v051; sap-cmd2 D09); 6: big test Model-B; 11: sap-cmd2 D11, as its .$2k writes it

        /// <summary>A load's coordinate system: the system's 1-based place, -1 for the object's own axes (sap-vars v050, v051).</summary>
        string? LoadSystem(long n, string what) => n == -1 ? "Local" : Name(List(model, "CoordSystems"), n, what);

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
                Add(row, "CoordSys", LoadSystem(At(l, 1).Number, "A frame load's coordinate system"), from + ".1 -> CoordSystems");
                var force = At(l, 5).Number;
                Add(row, "Type", Word("Frame load type", force, (1, "Force"), (2, "Moment")), from + ".5");
                // As SAP2000 26.3 exports it: X Proj here, X Projected in Area Loads - Uniform (its own text, 2026-12-24).
                Add(row, "Dir", Word("Frame load direction", l.Field("Direction")!.Number, Directions)?.Replace(" Projected", " Proj", StringComparison.Ordinal), from + ".Direction");
                // Given as absolute distances, the load is still exported as relative ones (sap-vars v049).
                Add(row, "DistType", "RelDist", "fixed (sap-vars v049)");
                double a = l.Field("RelDistA")!.Double, b = l.Field("RelDistB")!.Double;
                Add(row, "RelDistA", N(a), from + ".RelDistA");
                Add(row, "RelDistB", N(b), from + ".RelDistB");
                // The absolute distances are the relative ones times the frame's length, from its joints.
                if (Length(n) is { } length)
                {
                    Add(row, "AbsDistA", N(a * length), from + ".RelDistA x length");
                    Add(row, "AbsDistB", N(b * length), from + ".RelDistB x length");
                }
                var per = force == 2 ? "MOverL" : "FOverL";
                Add(row, per + "A", N(l.Field("ValueA")!.Double), from + ".ValueA");
                Add(row, per + "B", N(l.Field("ValueB")!.Double), from + ".ValueB");
                Add(row, "GUID", l.Field("Guid")!.Text, from + ".Guid");
            }
        }

        /// <summary>Frame point forces and uniform temperatures, as SdbEdits AddFramePointForce/AddFrameTemperature write them
        /// (sap-writer x057, x059), so an Engine point or temperature load reads back (button test, 2026-12-05).</summary>
        void FramePointAndTemperatureLoads()
        {
            var points = List(model, "FramePointLoads");
            for (var i = 0; i < points.Count; i++)
            {
                var l = points[i];
                if (l.Field("RelDist") is not { Kind: Kind.Double } rel || l.Field("Value") is not { Kind: Kind.Double } value || l.Items is not { Count: 14 } f) continue;
                var from = $"FramePointLoads[{i}]";
                var n = l.Field("Frame")!.Number;
                var row = Row("FRAME LOADS - POINT");
                Add(row, "Frame", Object(frames, n, "Loaded frame"), from + ".Frame -> Frames");
                Add(row, "LoadPat", Name(patterns, f[4].Number, "A frame point load's pattern"), from + ".4 -> LoadPatterns");
                Add(row, "CoordSys", LoadSystem(f[1].Number, "A frame point load's coordinate system"), from + ".1 -> CoordSystems");
                Add(row, "Type", Word("Frame point load type", f[6].Number, (1, "Force"), (2, "Moment")), from + ".6");
                Add(row, "Dir", Word("Frame point load direction", f[7].Number, Directions), from + ".7");
                Add(row, "DistType", "RelDist", "fixed (sap-vars v049)");
                Add(row, "RelDist", N(rel.Double), from + ".RelDist");
                if (Length(n) is { } length) Add(row, "AbsDist", N(rel.Double * length), from + ".RelDist x length");
                Add(row, f[6].Number == 2 ? "Moment" : "Force", N(value.Double), from + ".Value");
                if (l.Field("Guid") is { } g) Add(row, "GUID", g.Text, from + ".Guid");
            }
            var temps = List(model, "FrameTemperatureLoads");
            for (var i = 0; i < temps.Count; i++)
            {
                var l = temps[i];
                if (l.Items is not { Count: > 5 } f || f[5].Kind != Kind.Double) continue;
                var from = $"FrameTemperatureLoads[{i}]";
                var row = Row("FRAME LOADS - TEMPERATURE");
                Add(row, "Frame", Object(frames, l.Field("Frame")!.Number, "Heated frame"), from + ".Frame -> Frames");
                Add(row, "LoadPat", Name(patterns, f[2].Number, "A frame temperature load's pattern"), from + ".2 -> LoadPatterns");
                // The type's number, 1 the uniform one (x059); the gradients and the joint pattern before it as SAP2000 keeps them (C1h, C1i, 2026-12-23).
                var kind = (int)f[4].Number;
                Add(row, "Type", kind >= 1 && kind <= SdbEdits.TemperatureTypes.Length ? SdbEdits.TemperatureTypes[kind - 1] : Word("Frame temperature load type", kind), from + ".4");
                Add(row, kind >= 1 && kind <= SdbEdits.TemperatureFields.Length ? SdbEdits.TemperatureFields[kind - 1] : "Temp", N(f[5].Double), from + ".5");
                // The joint pattern's place is the first whole number of the last block, 0 for none (C1i: JP1).
                var by = BitConverter.ToInt32(f[6].Bytes, 0);
                Add(row, "JtPattern", by > 0 ? Name(List(model, "JointPatterns"), by, "A frame temperature load's joint pattern") : "None", from + ".6 bytes 0-3 -> JointPatterns (C1h, C1i)");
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
                Add(row, "CoordSys", LoadSystem(At(l, 1).Number, "An area load's coordinate system"), from + ".1 -> CoordSystems");
                Add(row, "Dir", Word("Area load direction", l.Field("Direction")!.Number, Directions), from + ".Direction");
                Add(row, "UnifLoad", N(l.Field("Value")!.Double), from + ".Value");
            }
            // Surface pressures (S9ug, 2026-12-23, and on every face RSK2, 2027-01-01).
            var pressures = List(model, "AreaPressureLoads");
            for (var i = 0; i < pressures.Count; i++)
            {
                var l = pressures[i];
                var from = $"AreaPressureLoads[{i}]";
                var row = Row("AREA LOADS - SURFACE PRESSURE");
                Add(row, "Area", Object(areas, l.Field("Area")!.Number, "Area with a surface pressure"), from + ".Area -> Areas");
                Add(row, "LoadPat", Name(patterns, l.Field("LoadPattern")!.Number, "A surface pressure's pattern"), from + ".LoadPattern -> LoadPatterns");
                Add(row, "Face", Word("Surface pressure face", l.Field("Face")!.Number, SdbEdits.PressureFaces), from + ".Face");
                Add(row, "Pressure", N(l.Field("Pressure")!.Double), from + ".Pressure");
                Add(row, "JtPattern", l.Field("JointPattern")!.Number is > 0 and var by ? Name(List(model, "JointPatterns"), by, "A surface pressure's joint pattern") : "None", from + ".JointPattern -> JointPatterns");
            }
        }

        /// <summary>Solids' gravity, surface pressure and pore pressure loads (SdbEdits.SolidLoads, 2026-12-31).</summary>
        void SolidLoads()
        {
            foreach (var (table, list, solid, pattern, what) in SdbEdits.SolidLoadLists)
            {
                var loads = model.Field(list)?.Items ?? [];
                for (var i = 0; i < loads.Count; i++)
                {
                    var (l, from) = (loads[i], $"{list}[{i}]");
                    var row = Row(table);
                    Add(row, "Solid", Object(List(model, "Solids"), l.Field(solid)!.Number, "Loaded solid"), from + " -> Solids");
                    Add(row, "LoadPat", Name(patterns, SdbEdits.SolidLoadPattern(l, pattern).Number, $"A solid's {what}'s pattern"), from + " -> LoadPatterns");
                    if (list == "SolidGravityLoads")
                    {
                        Add(row, "CoordSys", LoadSystem(l.Field("CoordSys")!.Number, "A solid gravity load's coordinate system"), from + ".CoordSys -> CoordSystems");
                        foreach (var k in new[] { "X", "Y", "Z" }) Add(row, "Multiplier" + k, N(l.Field(k)!.Double), $"{from}.{k}");
                        continue;
                    }
                    string Joint(long at) => at > 0 ? Name(List(model, "JointPatterns"), at, $"A solid's {what}'s joint pattern") ?? "None" : "None";
                    if (list == "SolidTemperatureLoads")
                    {
                        Add(row, "Temp", N(l.Items![5].Double), from + ".5");
                        Add(row, "JtPattern", Joint(BitConverter.ToInt32(l.Items[6].Bytes, 0)), from + ".6 bytes 0-3 -> JointPatterns");
                        continue;
                    }
                    if (list == "SolidStrainLoads")
                    {
                        var which = l.Field("Component")!.Number;
                        Add(row, "Component", which >= 1 && which <= SdbEdits.SolidStrains.Length ? SdbEdits.SolidStrains[which - 1] : Word("Solid strain load component", which), from + ".Component");
                        Add(row, "Strain", N(l.Field("Value")!.Double), from + ".Value");
                        Add(row, "JtPattern", Joint(l.Field("JtPattern")!.Number), from + ".JtPattern -> JointPatterns");
                        continue;
                    }
                    if (list == "SolidPressureLoads") Add(row, "Face", l.Field("Face")!.Number.ToString(CultureInfo.InvariantCulture), from + ".Face");
                    Add(row, "Pressure", N(l.Field("Pressure")!.Double), from + ".Pressure");
                    Add(row, "JtPattern", l.Field("JointPattern")!.Number is > 0 and var by ? Name(List(model, "JointPatterns"), by, $"A solid's {what}'s joint pattern") : "None", from + ".JointPattern -> JointPatterns");
                }
            }
        }

        /// <summary>Areas' gravity, temperature and uniform-to-frame loads (Q1e, Q1f and Q1g of P01, 2026-12-23).</summary>
        void OtherAreaLoads()
        {
            List<(string Key, string Value, string From)> Start(string table, long area, long pattern, string from)
            {
                var row = Row(table);
                Add(row, "Area", Object(areas, area, "Loaded area"), from + " -> Areas");
                Add(row, "LoadPat", Name(patterns, pattern, "An area load's pattern"), from + " -> LoadPatterns");
                return row;
            }
            var gravity = model.Field("AreaGravityLoads")?.Items ?? [];
            for (var i = 0; i < gravity.Count; i++)
            {
                var (l, from) = (gravity[i], $"AreaGravityLoads[{i}]");
                var row = Start("AREA LOADS - GRAVITY", l.Field("Frame")!.Number, l.Field("Pattern")!.Number, from);
                Add(row, "CoordSys", LoadSystem(l.Field("CoordSys")!.Number, "An area gravity load's coordinate system"), from + ".CoordSys -> CoordSystems");
                foreach (var k in new[] { "X", "Y", "Z" }) Add(row, "Multiplier" + k, N(l.Field(k)!.Double), $"{from}.{k}");
            }
            var temps = model.Field("AreaTemperatureLoads")?.Items ?? [];
            for (var i = 0; i < temps.Count; i++)
            {
                var (f, from) = (temps[i].Items!, $"AreaTemperatureLoads[{i}]");
                var row = Start("AREA LOADS - TEMPERATURE", temps[i].Field("Frame")!.Number, f[2].Number, from);
                var kind = (int)f[4].Number;
                var (type, field) = SdbEdits.AreaTemperature(kind) ?? (Word("Area temperature load type", kind)!, "Temp");
                Add(row, "Type", type, from + ".4");
                Add(row, field, N(f[5].Double), from + ".5");
                var by = BitConverter.ToInt32(f[6].Bytes, 0);
                Add(row, "JtPattern", by > 0 ? Name(List(model, "JointPatterns"), by, "An area temperature load's joint pattern") : "None", from + ".6 bytes 0-3 -> JointPatterns");
            }
            // Pore pressure, strain, rotate and wind pressure coefficients (CK2-loads, 2026-12-31).
            string Joint(long at, string what) => at > 0 ? Name(List(model, "JointPatterns"), at, $"An area {what}'s joint pattern") ?? "None" : "None";
            foreach (var (l, i) in (model.Field("AreaPorePressureLoads")?.Items ?? []).Select((l, i) => (l, i)))
            {
                var from = $"AreaPorePressureLoads[{i}]";
                var row = Start("AREA LOADS - PORE PRESSURE", l.Field("Object")!.Number, l.Field("LoadPattern")!.Number, from);
                Add(row, "Pressure", N(l.Field("Pressure")!.Double), from + ".Pressure");
                Add(row, "JtPattern", Joint(l.Field("JointPattern")!.Number, "pore pressure"), from + ".JointPattern -> JointPatterns");
            }
            foreach (var (l, i) in (model.Field("AreaStrainLoads")?.Items ?? []).Select((l, i) => (l, i)))
            {
                var from = $"AreaStrainLoads[{i}]";
                var row = Start("AREA LOADS - STRAIN", l.Field("Frame")!.Number, l.Field("Pattern")!.Number, from);
                var which = l.Field("Component")!.Number;
                var (word, field) = which >= 1 && which <= SdbEdits.AreaStrains.Length ? SdbEdits.AreaStrains[which - 1] : (Word("Area strain load component", which)!, "Strain");
                Add(row, "Component", word, from + ".Component");
                Add(row, field, N(l.Field("Value")!.Double), from + ".Value");
                Add(row, "JtPattern", Joint(l.Field("JtPattern")!.Number, "strain load"), from + ".JtPattern -> JointPatterns");
            }
            foreach (var (l, i) in (model.Field("AreaRotateLoads")?.Items ?? []).Select((l, i) => (l, i)))
                Add(Start("AREA LOADS - ROTATE", l.Field("Area")!.Number, l.Field("LoadPattern")!.Number, $"AreaRotateLoads[{i}]"), "AngularVel", N(l.Field("AngularVel")!.Double), $"AreaRotateLoads[{i}].AngularVel");
            foreach (var (l, i) in (model.Field("AreaWindLoads")?.Items ?? []).Select((l, i) => (l, i)))
            {
                var from = $"AreaWindLoads[{i}]";
                var row = Start("AREA LOADS - WIND PRESSURE COEFFICIENTS", l.Field("Area")!.Number, l.Field("LoadPattern")!.Number, from);
                Add(row, "Windward", l.Field("Windward")!.Number == 1 ? "Yes" : "No", from + ".Windward");
                Add(row, "Cp", N(l.Field("Cp")!.Double), from + ".Cp");
                Add(row, "DistType", Word("Wind pressure distribution", l.Field("DistType")!.Number, (1, "To Joints")), from + ".DistType");
            }
            var shared = model.Field("AreaUniformToFrameLoads")?.Items ?? [];
            for (var i = 0; i < shared.Count; i++)
            {
                var (l, from) = (shared[i], $"AreaUniformToFrameLoads[{i}]");
                var row = Start("AREA LOADS - UNIFORM TO FRAME", l.Field("Area")!.Number, l.Field("Pattern")!.Number, from);
                Add(row, "CoordSys", LoadSystem(l.Field("CoordSys")!.Number, "A uniform to frame load's coordinate system"), from + ".CoordSys -> CoordSystems");
                Add(row, "Dir", Word("Area load direction", l.Field("Direction")!.Number, Directions)?.Replace(" Projected", " Proj", StringComparison.Ordinal), from + ".Direction");
                Add(row, "UnifLoad", N(l.Field("Value")!.Double), from + ".Value");
                Add(row, "DistType", SdbEdits.ToFrameWays.ElementAtOrDefault((int)l.Field("DistType")!.Number - 1) ?? Word("Uniform to frame distribution", l.Field("DistType")!.Number), from + ".DistType");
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
                // A code's spectrum or a generated history has the code's number after its type (Q1t to Q1x, Q2, 2026-12-23).
                var code = f.Items![3].Number;
                if (type == 2 && code == 8 && Matched(f, name, from, functions)) continue;
                var shape = SapFunctionRecords.Of(type, code);
                if (shape is null && code != 1) notes.Add($"Function {name} is of a code or kind not learnt yet (type {type}, number {code}); read as a user function.");
                (string Table, string X, string Y)? kind = type switch
                {
                    1 => ("FUNCTION - RESPONSE SPECTRUM - USER", "Period", "Accel"),
                    2 => ("FUNCTION - TIME HISTORY - USER", "Time", "Value"),
                    3 => ("FUNCTION - POWER SPECTRAL DENSITY - USER", "Frequency", "Value"),
                    4 => ("FUNCTION - STEADY STATE - USER", "Frequency", "Value"),
                    _ => null,
                };
                if (kind is not { } k) { notes.Add($"Function {name} is of type {type}, which the export has no table for; left out."); continue; }
                if (shape is not null) k = (shape.Table.ToUpperInvariant(), k.X, k.Y);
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
                    if (first && shape is not null) foreach (var (column, value) in SapFunctionRecords.Read(f, shape)) Add(row, column, value, from + " (Q2)");
                    first = false;
                }
                // SAP2000 works out a code's curve from its values and saves no points of it: its export is one row (Q2).
                if (first && shape is not null)
                {
                    var row = Row(k.Table);
                    Add(row, "Name", name, from + ".Name");
                    if (type == 1) Add(row, "FuncDamp", N(f.Field("DampingRatio")!.Double), from + ".DampingRatio");
                    foreach (var (column, value) in SapFunctionRecords.Read(f, shape)) Add(row, column, value, from + " (Q2)");
                }
            }
        }

        /// <summary>A time history matched to a response spectrum (SAP2000 26.3's own saves L418-M1 and M2, 2026-12-31): the record keeps
        /// the matched history itself, its time step and what was chosen on the form. SAP2000's text file leaves such a function out, so
        /// the names are those of the table list; until then a file with one did not open.</summary>
        bool Matched(Value f, string name, string from, List<Value> functions)
        {
            if (f.Items!.Find(v => v?.Class == "THSCALING") is not { } kept || kept.Field("History")?.Items is not { Count: > 0 } history || kept.Field("Step")?.Double is not > 0) return false;
            var step = kept.Field("Step")!.Double;
            string Of(string field) => kept.Field(field)!.Number is var at && at >= 1 && at <= functions.Count ? functions[(int)at - 1].Field("Name")!.Text : "Program Default";
            string? Units(string field) => Word("Acceleration units of a matched time history", kept.Field(field)!.Number, (3, "g Units"));
            for (var k = 0; k < history.Count; k++)
            {
                var row = Row("FUNCTION - TIME HISTORY - MATCHED TO RESPONSE SPECTRUM");
                Add(row, "Name", name, from + ".Name");
                Add(row, "Time", N(Math.Round(k * step, 9)), from + ".Step");
                Add(row, "Value", N(history[k].Double), from + ".History");
                if (k > 0) continue;
                Add(row, "TargetRS", Of("Target"), from + ".Target -> Functions");
                Add(row, "RSAccUnits", Units("TargetUnits"), from + ".TargetUnits");
                Add(row, "RefAccTH", Of("Reference"), from + ".Reference -> Functions");
                Add(row, "RefTHAccUnits", Units("ReferenceUnits"), from + ".ReferenceUnits");
                Add(row, "SpecMatchMethod", Word("Spectral matching", kept.Field("Method")!.Number, (1, "Frequency Domain"), (2, "Time Domain")), from + ".Method");
                Add(row, "FreqRangeOption", Word("Frequency range", kept.Field("Range")!.Number, (1, "Program Determined"), (2, "User Defined")), from + ".Range");
                if (kept.Field("Range")!.Number == 2) { Add(row, "FreqF1", N(kept.Field("F1")!.Double), from + ".F1"); Add(row, "FreqF2", N(kept.Field("F2")!.Double), from + ".F2"); }
                Add(row, "nRecur", N(kept.Field("Recursions")!.Number), from + ".Recursions");
                Add(row, "RecurFact", N(kept.Field("Factor")!.Double), from + ".Factor");
            }
            return true;
        }

        /// <summary>Diaphragm constraints about global Z and the joints in them (sap-writer x055: ConstraintDef.SetDiaphragm(D1, Z,
        /// Global), joints 14 and 15 put in it): type 2, axis 3, and the bytes after the axis as x055 saved them. A constraint
        /// of any other kind or shape is not learnt yet and left out, with a note.</summary>
        void Constraints()
        {
            var all = List(model, "Constraints");
            var known = new HashSet<long>();
            var systems = List(model, "CoordSystems");
            for (var i = 0; i < all.Count; i++)
            {
                var c = all[i];
                var from = $"Constraints[{i}]";
                var name = c.Field("Name")!.Text;
                // A body constraint in GLOBAL, as SAP2000 26.3's P1 save shows it (SdbEdits.BodyDofs, 2026-12-14).
                if (SdbEdits.BodyDofs(c) is { } dofs)
                {
                    known.Add(i + 1);
                    var body = Row("CONSTRAINT DEFINITIONS - BODY");
                    Add(body, "Name", name, from + ".Name");
                    Add(body, "CoordSys", Name(systems, SdbEdits.ConstraintSystemOf(c), $"Constraint {name}'s coordinate system"), from + ".4 bytes 12-15 -> CoordSystems");
                    string[] keys = ["UX", "UY", "UZ", "RX", "RY", "RZ"];
                    for (var k = 0; k < 6; k++) Add(body, keys[k], dofs[k] ? "Yes" : "No", from + ".3-4 (P1)");
                    continue;
                }
                // A plate, rod, beam, equal, local, weld or line constraint, in the same places (SdbEdits.Constraints.cs, 2026-12-23).
                if (SdbEdits.OtherConstraint(c) is { } other)
                {
                    known.Add(i + 1);
                    var of = Row("CONSTRAINT DEFINITIONS - " + other.Kind.ToUpperInvariant());
                    Add(of, "Name", name, from + ".Name");
                    if (other.Kind != "Local") Add(of, "CoordSys", Name(systems, SdbEdits.ConstraintSystemOf(c), $"Constraint {name}'s coordinate system"), from + ".4 bytes 18-21 -> CoordSystems");
                    if (other.Axis.Length > 0) Add(of, "Axis", other.Axis, from + ".Axis");
                    var keys = Array.Find(SdbEdits.ConstraintKinds, k => k.Name == other.Kind).Dofs;
                    for (var k = 0; k < keys.Length; k++) Add(of, keys[k], Yes(other.Dofs[k] ? 1 : 0), from + ".3-4");
                    if (other.Kind == "Weld") Add(of, "Tolerance", N(other.Tolerance), from + ".4 bytes 22-29");
                    continue;
                }
                // A diaphragm: its axis 1 to 4 (X, Y, Z, Auto), its system's place and one for each level or not (DD1, 2026-12-23);
                // every other byte after the axis as x055 saved them.
                var rest = SdbEdits.ConstraintRest(c);
                if (rest.Length > 0) { Array.Clear(rest, SdbEdits.ConstraintSystem, 4); rest[SdbEdits.ConstraintMultiLevel] = rest[SdbEdits.ConstraintSemiRigid] = 0; }
                var plain = (byte[])SdbEdits.DiaphragmZ.Clone();
                Array.Clear(plain, SdbEdits.ConstraintSystem, 4);
                // Older files have every direction's switch on for a diaphragm, 26.3 none; a diaphragm is said by its axis alone (2027-01-02).
                if (rest.Length > 0 && Enumerable.Range(0, 4).All(k => BitConverter.ToInt32(rest, 2 + 4 * k) == 1)) Array.Clear(rest, 0, SdbEdits.ConstraintSystem);
                if (c.Field("Type")?.Number != 2 || c.Field("Axis")?.Number is not (>= 1 and <= 4) || !rest.AsSpan().SequenceEqual(plain))
                {
                    notes.Add($"Constraint {name} is of a kind not learnt yet (a record of another shape); left out.");
                    continue;
                }
                known.Add(i + 1);
                var row = Row("CONSTRAINT DEFINITIONS - DIAPHRAGM");
                Add(row, "Name", name, from + ".Name");
                Add(row, "CoordSys", Name(systems, SdbEdits.ConstraintSystemOf(c), $"Constraint {name}'s coordinate system"), from + ".4 bytes 18-21 -> CoordSystems");
                Add(row, "Axis", SdbEdits.DiaphragmAxes[c.Field("Axis")!.Number - 1], from + ".Axis");
                Add(row, "MultiLevel", Yes(c.Items![10].Number), from + ".10");
                // SAP2000 leaves the field out while no diaphragm is semi-rigid (Q4a, Q4b).
                if (all.Exists(Semi)) Add(row, "SemiRigid", Yes(Semi(c) ? 1 : 0), from + ".12 byte 13 (Q4b)");
            }
            static bool Semi(Value c) => c.Field("Type")!.Number == 2 && SdbEdits.ConstraintRest(c) is { Length: > SdbEdits.ConstraintSemiRigid } rest && rest[SdbEdits.ConstraintSemiRigid] != 0;
            var joints = List(model, "ConstraintJoints");
            for (var i = 0; i < joints.Count; i++)
            {
                var r = joints[i];
                var c = r.Field("Constraint")!.Number;
                if (!known.Contains(c)) continue;
                var row = Row("JOINT CONSTRAINT ASSIGNMENTS");
                Add(row, "Joint", Object(points, r.Field("Point")!.Number, "Constrained joint"), $"ConstraintJoints[{i}].Point -> Points");
                Add(row, "Constraint", all[(int)c - 1].Field("Name")!.Text, $"ConstraintJoints[{i}].Constraint -> Constraints");
            }
        }

        /// <summary>Section cuts by a group, for analysis results at the default location (sap-writer x062: SCUT1 by G2, from
        /// the Section Cuts 1 - General table; sdb-buttons-2 Q06-Q08 from the window): the group's place is bytes 6 to 9 of
        /// the record's first block, the rest as those saved them. The location SAP2000 exports for such a cut (GlobalX, Y, Z) is worked out from the group's
        /// objects, not kept, so it is left out. A cut of any other shape is not learnt yet and left out, with a note.</summary>
        void SectionCuts()
        {
            var all = List(model, "SectionCuts");
            var groups = List(model, "Groups");
            for (var i = 0; i < all.Count; i++)
            {
                var c = all[i];
                var from = $"SectionCuts[{i}]";
                var name = c.Field("Name")!.Text;
                // The 88 bytes before the vectors as one block, for a cut by a group and for one by quadrilaterals (byte 2: 0 or 1; their
                // corners in a list of their own: P15f CPM-SC13, S11 SC-2Q).
                var quads = c.Field("Quads")?.Items ?? [];
                var block = SdbEdits.CutBlock(c);
                // Bytes 32 to 55: the default location the window worked out (the import keeps zeros); the tail: zero axes
                // from the import, unit axes from the window (Q06-Q08). Neither is exported apart from that location.
                var tail = c.Items![^1].Bytes.ToArray();
                // P15f (2026-12-15): byte 2 0 by group, 10-13 the result type, 18-25 the design angle, 31 the default
                // location, 32-55 X Y Z, 56-79 the angles; the tail the axes those give (SdbEdits.AddSectionCut).
                var type = block.Length == SdbEdits.CutByGroup.Length ? BitConverter.ToInt32(block, 10) : 0;
                double At8(int k) => BitConverter.ToDouble(block, k);
                var cut = type is >= 1 and <= 4 && block[2] == (quads.Count > 0 ? 1 : 0) && block.AsSpan(0, 2).SequenceEqual(SdbEdits.CutByGroup.AsSpan(0, 2))
                    ? new SdbEdits.SdbCut(name, "", type, At8(18), block[31] == 1, At8(32), At8(40), At8(48), At8(56), At8(64), At8(72)) : null;
                var advanced = cut is null ? null : SdbEdits.AxesRow(c, n => n == 0 ? "None" : Object(points, n, $"Section cut {name}'s axes") ?? "None");
                var xyz = quads.Select(q => new[] { "X", "Y", "Z" }.Select(k => q.Field(k)?.Items?.Select(v => BitConverter.ToDouble(v.Bytes)).ToArray() ?? []).ToArray()).ToArray();
                var known = cut is not null && BitConverter.ToInt32(block, 14) is 0 or 1 && (type != 1 || quads.Count > 0 || block[14] == 0) && BitConverter.ToInt32(block, 26) == quads.Count && xyz.All(q => q.All(a => a.Length == 4))
                    && (advanced is not null || block.AsSpan(80).SequenceEqual(SdbEdits.CutByGroup.AsSpan(80)))
                    // Beside a user's vectors SAP2000 has axes of its own there, which its export does not show (T07 of 2026-12-31).
                    && (advanced is not null && tail.Length == SdbEdits.CutTail.Length && tail.AsSpan(0, 9).SequenceEqual(SdbEdits.CutTail.AsSpan(0, 9)) || tail.SequenceEqual(SdbEdits.CutTail) || tail.SequenceEqual(SdbEdits.CutTailWindow) || SdbEdits.AreCutAxes(tail, cut!));
                var group = known ? Name(groups, BitConverter.ToInt32(block, 6), $"Section cut {name}'s group") : null;
                if (group is null || cut is null)
                {
                    notes.Add($"Section cut {name} is of a kind not learnt yet (axes not those its angles give); left out.");
                    continue;
                }
                var row = Row("SECTION CUTS 1 - GENERAL");
                Add(row, "CutName", name, from + ".Name");
                Add(row, "DefinedBy", quads.Count > 0 ? "Quad" : "Group", from + ".1 byte 2");
                Add(row, "Group", group, from + ".1 bytes 6-9 -> Groups");
                Add(row, "ResultType", type == 1 ? "Analysis" : "Design", from + ".1 bytes 10-13");
                Add(row, "DefaultLoc", cut.DefaultLoc ? "Yes" : "No", from + ".1 byte 31");
                // The window keeps the default location it worked out at 32-55 (Q06-Q08): shown only for a user location.
                if (!cut.DefaultLoc) { Add(row, "GlobalX", N(cut.X), from + ".1 bytes 32-39"); Add(row, "GlobalY", N(cut.Y), from + ".1 bytes 40-47"); Add(row, "GlobalZ", N(cut.Z), from + ".1 bytes 48-55"); }
                if (advanced is not null)
                {
                    var axes = Row("SECTION CUTS 2 - ADVANCED LOCAL AXES");
                    Add(axes, "SectionCut", name, from + ".Name");
                    foreach (var (k, v) in advanced) Add(axes, k, v, from + ".4 bytes 49-56, .Vector1 and .Vector2 (S11 SC-ADV)");
                }
                if (type == 1)
                {
                    if (cut.A != 0) Add(row, "AngleA", N(cut.A), from + ".1 bytes 56-63");
                    if (cut.B != 0) Add(row, "AngleB", N(cut.B), from + ".1 bytes 64-71");
                    if (cut.C != 0) Add(row, "AngleC", N(cut.C), from + ".1 bytes 72-79");
                }
                else
                {
                    Add(row, "DesignType", type switch { 2 => "Wall", 3 => "Spandrel", _ => "Slab" }, from + ".1 bytes 10-13");
                    Add(row, "DesignAngle", N(cut.DesignAngle), from + ".1 bytes 18-25");
                }
                if (type != 1 || quads.Count > 0) Add(row, "ElemSide", block[14] == 1 ? "Negative" : "Positive", from + ".1 bytes 14-17 (V3)");
                for (var n = 0; n < quads.Count; n++)
                for (var k = 0; k < 4; k++)
                {
                    var corner = Row("SECTION CUTS 3 - QUADRILATERAL DEFINITIONS");
                    Add(corner, "SectionCut", name, from + ".Name");
                    Add(corner, "X", N(xyz[n][0][k]), $"{from}.Quads[{n}].X[{k}]");
                    Add(corner, "Y", N(xyz[n][1][k]), $"{from}.Quads[{n}].Y[{k}]");
                    Add(corner, "Z", N(xyz[n][2][k]), $"{from}.Quads[{n}].Z[{k}]");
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
                // What the group is for: one byte each (sap-vars v090 to v103, each flag changed on its own); the
                // selection for steel, aluminum and cold-formed design are whole numbers (-1 = Yes) in the 16-byte block.
                foreach (var (key, at) in new[] { ("Selection", 14), ("SectionCut", 13), ("Steel", 15), ("Concrete", 11), ("Aluminum", 6), ("ColdFormed", 10), ("Stage", 16), ("Bridge", 9), ("AutoSeismic", 7), ("AutoWind", 8) })
                    Add(row, key, Yes(At(g, at).Number), $"{from}.{at}");
                var design = At(g, 5).Bytes;
                foreach (var (key, at) in new[] { ("SelDesSteel", 0), ("SelDesAlum", 8), ("SelDesCold", 12) })
                    Add(row, key, Yes(BitConverter.ToInt32(design, at)), $"{from}.5 bytes {at}-{at + 3}");
                Add(row, "MassWeight", Yes(At(g, 12).Number), from + ".12");
                Add(row, "Color", ColorOrNumber(g.Field("Color")!.Number), from + ".Color");
                // Ten (count, list) pairs from field 18 on, one per kind of object: the second holds joints, the
                // third frames, cables and tendons, the fourth areas (by their 1-based place in their lists: sap-writer x004, area 1 in G2),
                // the fifth solids and the sixth links. The others are not learnt yet.
                for (var slot = 0; slot < 10; slot++)
                {
                    var pair = At(g, 18 + slot);
                    // The list can be longer than its count: SAP2000's import of a text file leaves empty places, 0, after the objects (CK13, 2026-12-31).
                    var members = Items(At(pair, 1)).Where(v => v.Number > 0).ToList();
                    if (members.Count == 0) continue;
                    var (type, list) = slot switch { 1 => ("Joint", points), 2 => ("Frame", frames), 3 => ("Area", areas), 4 => ("Solid", List(model, "Solids")), 5 => ("Link", List(model, "Links")), _ => ((string?)null, (List<Value>?)null) };
                    if (type is null) { notes.Add($"Group {name} holds objects of kind {slot}, which is not learnt yet; they are left out."); continue; }
                    for (var k = 0; k < members.Count; k++)
                    {
                        var r = Row("GROUPS 2 - ASSIGNMENTS");
                        Add(r, "GroupName", name, from + ".Name");
                        // SAP2000 keeps cables and tendons among the frames, and calls them frames in this table (CK13-all).
                        Add(r, "ObjectType", type, $"{from}.{18 + slot}");
                        Add(r, "ObjectLabel", Object(list!, members[k].Number, $"Group {name}'s {type.ToLowerInvariant()}"), $"{from}.{18 + slot}.1[{k}] -> {(slot switch { 1 => "Points", 2 => "Frames", 3 => "Areas", 4 => "Solids", _ => "Links" })}");
                    }
                }
            }
        }

        /// <summary>Options > Dimensions/Tolerances: the record's 80 raw bytes, by place. The fine grid and nudge, and the select
        /// tolerance and smallest font, are the same in most files; SC1d has them apart (0.31 and 0.37, 5 and 7, 2026-12-23).</summary>
        void Dimensions()
        {
            if (model.Field("Dimensions") is not { Items: [{ Kind: Kind.Raw } raw] } || raw.Bytes.Length != 80) return;
            var b = raw.Bytes;
            string D(int at) => N(BitConverter.ToDouble(b, at));
            string I(int at) => BitConverter.ToInt32(b, at).ToString(CultureInfo.InvariantCulture);
            var row = Row("PREFERENCES - DIMENSIONAL");
            Add(row, "MergeTol", D(0), "Dimensions.0 bytes 0-7");
            Add(row, "FineGrid", D(16), "Dimensions.0 bytes 16-23");
            Add(row, "Nudge", D(24), "Dimensions.0 bytes 24-31");
            Add(row, "SelectTol", I(32), "Dimensions.0 bytes 32-35");
            Add(row, "SnapTol", I(36), "Dimensions.0 bytes 36-39");
            Add(row, "SLineThick", I(40), "Dimensions.0 bytes 40-43");
            Add(row, "PLineThick", I(44), "Dimensions.0 bytes 44-47");
            Add(row, "MaxFont", I(56), "Dimensions.0 bytes 56-59");
            Add(row, "MinFont", I(60), "Dimensions.0 bytes 60-63");
            Add(row, "AutoZoom", I(52), "Dimensions.0 bytes 52-55");
            Add(row, "ShrinkFact", I(64), "Dimensions.0 bytes 64-67");
            Add(row, "TextFileLen", I(76), "Dimensions.0 bytes 76-79");
        }

        /// <summary>The export's database tables: the documentation table is empty on every sample, and SAP2000 26.3
        /// would not change the format types (sap-vars v030, v031), so they are written as it shows them.</summary>
        void Database()
        {
            if (!tables.ContainsKey("DATABASE DOCUMENTATION")) tables["DATABASE DOCUMENTATION"] = new Table("DATABASE DOCUMENTATION");
            var row = Row("DATABASE FORMAT TYPES");
            Add(row, "UnitsCurr", "Yes", "fixed: SAP2000 26.3 would not change it (sap-vars v030)");
            Add(row, "OverrideE", "No", "fixed: SAP2000 26.3 would not change it (sap-vars v031)");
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
                // Wave type, kinematics factor, theory and its order (sap-vars y005, the wave form, 2026-12-04): field 2
                // the factor (1 -> 0.9), field 7 the theory (1 Linear, 2 Stokes), field 9 the order, written by the export
                // only for Stokes. Field 3 is the type; only From Theory (1) has been seen.
                Add(row, "WaveType", Word($"Wave {w.Field("Name")!.Text} type", At(w, 3).Number, (1, "From Theory")), from + ".3");
                Add(row, "KinFactor", N(At(w, 2).Double), from + ".2");
                Add(row, "SWaterDepth", N(w.Field("WaterDepth")!.Double), from + ".WaterDepth");
                Add(row, "WaveHeight", N(w.Field("WaveHeight")!.Double), from + ".WaveHeight");
                Add(row, "WavePeriod", N(w.Field("WavePeriod")!.Double), from + ".WavePeriod");
                var theory = At(w, 7).Number;
                Add(row, "WaveTheory", Word($"Wave {w.Field("Name")!.Text} theory", theory, (1, "Linear"), (2, "Stokes")), from + ".7");
                if (theory == 2) Add(row, "TheoryOrd", At(w, 9).Number.ToString(CultureInfo.InvariantCulture), from + ".9");
            }
        }
    }
}
