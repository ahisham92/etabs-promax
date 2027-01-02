using System.Buffers.Binary;
using System.Globalization;
using StructureExtras = CsiProMax.Model.StructureExtras;
using System.Text;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Changes to a SAP2000 model file (.sdb) made at the record level, without SAP2000 (Ahmed 2026-12-04: the Engine
/// changes the program's own file itself, with zero loss, and SAP2000 opens the result as if it had made the change).
/// This is for SAP2000 what <c>EdbEdits</c> is for ETABS.
///
/// Every change copies what SAP2000 26.3 wrote when it made the same change, one change per save (the sap-edits series
/// of 2026-12-04 on Ahmed's PC: add a joint, add a beam, change its section, delete it, add a floor area, move a joint,
/// add a section, add a load pattern with a line load, analyse, unlock). A new record is a copy of a record of the same
/// class SAP2000 wrote in the same file, with only the fields the series showed changing set; nothing is made up byte by
/// byte. The references SAP2000 keeps are kept: list places (1-based), each joint's sorted list of connected objects,
/// each frame's hinge assignment, each load case's own place. A change the series did not show, or a record with no copy
/// to take, is refused with an <see cref="InvalidDataException"/> naming what is missing, never guessed.
///
/// What the series showed and these rules follow:
/// <list type="bullet">
/// <item>A joint keeps its coordinates four times (X Y Z and three copies), its plan radius and angle in degrees, the
/// number and the sorted list (kind, place) of the objects connected to it (2 a frame, 3 an area); a joint with nothing
/// connected has -1 in the field after the count, and SAP2000 marks it a special joint.</item>
/// <item>A frame keeps its two joints' places, its section's place, its length twice, its local axes twice (columns are
/// axes 1, 2, 3 as X Y Z rows, with the -0 SAP2000's cross products give), a 1 for a vertical frame and a 2 for a level
/// one, and its number of output stations: the minimum for a column, the spacing count plus two for a beam. Each frame
/// has a hinge assignment record in the same place of the bridge/hinge list.</item>
/// <item>An area keeps its joints' places, its section's place, its centre, perimeter and area.</item>
/// <item>A rectangular concrete section keeps its area, torsion constant, moments, shear areas, moduli and radii, worked
/// out with the very operations that give SAP2000's bits on all four sections of the series (J = d t^3/3 - 0.21 t^4 +
/// 0.0175 t^8/d^4 for t the smaller side).</item>
/// <item>A load pattern brings a linear static case of its own name; the case keeps its own 0-based place in its
/// hysteretic damping record. Analysis results are marked in each case (has results, run state) and each combination.</item>
/// </list>
/// Values are in the file's own units (kN and m in the series). The display state SAP2000 keeps per window (the list of
/// objects drawn) is left as it is: SAP2000 redraws it, and the series shows it changing even when only a section was
/// changed.
/// </summary>
public sealed partial class SdbEdits
{
    public ProgramModel Model { get; }
    readonly ProgramModel? shapes;
    ProgramModel? shipped;
    bool noShipped;

    /// <summary>The shapes file, or with none the 26.3 file that comes with CSI ProMax: a model with no bar material, area or hinge list of its
    /// own takes the first one's record from it at once (Ahmed, 2027-01-02: no refused saves).</summary>
    ProgramModel? ShapesPart()
    {
        if (shapes is not null || noShipped) return shapes;
        if (shipped is null)
        {
            shipped = BlankFiles.Shipped("sap2000") is { } bytes ? ProgramModel.Open(ProgramFile.Read(bytes)) : null;
            if (shipped?.Version != ProvenVersion) (shipped, noShipped) = (null, true);
        }
        return shipped;
    }
    readonly Value root;

    /// <summary>What was written the way the nearest SAP2000 save does it, with no save of its own (Ahmed 2026-12-23: do not wait for every
    /// save). The Engine names these when it saves, and a list of them is not counted as proven.</summary>
    public IReadOnlyList<string> Unproven => unproven;
    readonly List<string> unproven = [];
    /// <summary>Says something of a section that no save shows (the save's message names it).</summary>
    internal void SectionNotProven(string what) => NotProven(what);
    void NotProven(string what) { if (!unproven.Contains(what)) unproven.Add(what); }

    /// <summary>The file format these rules were learnt on: SAP2000 26.3 writes "26.22".</summary>
    public const int ProvenVersion = 2622;

    /// <param name="model">The file to change, opened by <see cref="ProgramModel.Open(ProgramFile, RecordLayouts?)"/>.</param>
    /// <param name="shapes">Another file the same SAP2000 version saved, used only for the shape of a record the model has
    /// none of yet (a model with no line load yet); its values are never kept.</param>
    public SdbEdits(ProgramModel model, ProgramModel? shapes = null) : this(model, shapes, mend: true) { }

    /// <summary>The design sections that stood on a wrong section in the file and are put right; null for none.</summary>
    public AstraySections? Mended { get; }

    SdbEdits(ProgramModel model, ProgramModel? shapes, bool mend)
    {
        if (!model.File.Program.Equals("SAP2000", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{nameof(SdbEdits)} changes SAP2000 files, not {model.File.Program} ones.");
        if (model.Version != ProvenVersion && SafeVersions.NotWritten(model.File) is not null)
            throw Refused($"a file of format {model.Version / 100}.{model.Version % 100:00}; the rules were learnt on SAP2000 26.3's format 26.22 only");
        if (model.SectionCount != 1) throw Refused("a SAP2000 file with a section table");
        if (shapes is not null && shapes.Version != model.Version && shapes.Version != ProvenVersion)
            throw new InvalidDataException($"The file given for record shapes is format {shapes.Version}, the model {model.Version}.");
        Model = model;
        this.shapes = shapes;
        root = SapOlderRecords.Is(model.File.Program, model.Version) ? model.Raised() : model.Section(1);
        // Until SAP2000 itself has opened a file saved this way, every change of an older one says so.
        if (SapOlderRecords.Is(model.File.Program, model.Version)) NotProven($"kept in the file's own version, {SafeVersions.Name(model.File)}: SAP2000 has not opened a file the Engine changed in this version yet"); // SAP2000 itself
        // First of all, as every change of a section after this counts on them.
        if (mend) Mended = MendDesignSections();
    }

    // Joint (S_POINTOBJECTS@3) fields by place.
    const int JName = 0, JX = 4, JY = 5, JZ = 6, JX2 = 7, JY2 = 8, JZ2 = 9, JR = 10, JTheta = 11, JX3 = 12, JY3 = 13, JZ3 = 14, JConnected = 15, JFree = 16,
        JRestraint = 17, JFlags = 20, JFlags2 = 21, JX4 = 29, JY4 = 30, JZ4 = 31, JSystem = 28, JRound = 32, JNumber = 34, JTypes = 35, JObjects = 36;
    // Frame (S_LINEOBJECTS@4) fields by place.
    const int FName = 0, FJointI = 6, FJointJ = 7, FSection = 8, FStations = 13, FUseMaxSpacing = 14, FMaxSpacing = 15, FMinStations = 16, FLength = 18,
        FLength2 = 19, FMeshed = 12, FAnalysed = 26, FFlags = 32, FFlags2 = 33, FAxes = 37, FAxes2 = 38, FOrientation = 51, FMesh = 53, FMesh2 = 55, FMesh3 = 56, FRef = 22, FOverwrite = 52, FOptions = 17, FReleases = 29, FAngle = 34;
    const int Vertical = 1, Level = 2;
    // Area (S_AREAOBJECTS@8) fields by place.
    const int AName = 0, ANumJoints = 4, AJoints = 5, ASection = 7, ACentre = 9, APerimeter = 10, AArea = 11, AFlags = 15, AFlags2 = 16, AAnalysed = 27, AAngle = 17, AAxes = 20, AAxes2 = 21;
    // A joint's connected object kinds.
    const int JointObject = 1, FrameObject = 2, AreaObject = 3;
    // A load case's hysteretic damping record: its "has results" byte, run state byte, the run block, its own place.
    const int CaseHasResults = 70, CaseRunState = 71, CaseRunEnd = 80, CaseRunId = 100, CasePlace = 104, CaseRecordLength = 142;
    const byte RunDone = 0x15, RunCleared = 0x12;
    const int CaseType = 35, CaseType2 = 43;
    /// <summary>The two codes a linear static case keeps for its pattern's design type (Dead 1 1, Super Dead 2 3 (sap-writer
    /// x023), Live 3 2, Other 8 5 in the files).</summary>
    static readonly Dictionary<long, (long Type, long Second)> CaseCodes = new() { [1] = (1, 1), [2] = (2, 3), [3] = (3, 2), [5] = (5, 2), [6] = (6, 2), [8] = (8, 5), [34] = (34, 5),
        // Snow, Roof Live and Temperature act as Live does: SAP2000 26.3 put Temperature's 2 where the Engine had Other's 5 (NPQ7 F03, 2026-12-31).
        [4] = (4, 2), [7] = (7, 2), [11] = (11, 2), [10] = (10, 2), [12] = (12, 2) }; // Notional the same: SAP2000's own new one (NPQ12 W1 and T5, 2026-12-31)
    /// <summary>Reduce Live 4, Snow 7, Temperature 10, Roof Live 11 and Notional 12: the API's eLoadPatternType numbers, which every
    /// type a save did show keeps too (1 to 3, 5, 6, 8, 14, 34). Each one added in SAP2000 26.3 itself is the same (NPQ12 W1, 2026-12-31).</summary>
    static readonly long[] NewTypes = [4, 7, 10, 11, 12];
    // Prestress 34: P16a (SAP2000 26.3, LoadPatterns.Add with its case, pile model, 2026-12-16).
    // Quake 5 and Wind 6: sap-cmd C02 to C05 (SAP2000 26.3, LoadPatterns.Add with no auto lateral load, pile and Model-B).
    // A load pattern's own 0-based place.
    const int PatternPlace = 19;
    const long Gravity = 10;

    List<Value> List(string name, bool create = false)
    {
        var list = root.Field(name) ?? throw new InvalidDataException($"The model has no {name} list.");
        if (list.Items is null)
        {
            if (!create) return name == "Combinations" ? [] : throw new InvalidDataException($"The model's {name} list is empty."); // a model need not have a combination
            list.Items = [];
            list.Columns = 0;
            list.Rows = 1;
        }
        return list.Items;
    }

    /// <summary>The shapes file's list of that name (empty with none): where a record is copied from when the model has
    /// none of its kind, as in a new model saved into SAP2000's own generic file once that file's objects are deleted
    /// (Ehab 2026-12-07: the first new joint found nothing to copy).</summary>
    List<Value> Shapes(string name) => ShapesPart()?.Section(1).Field(name)?.Items ?? [];

    static void Count(Value list) { list.Rows = 1; list.Columns = list.Items!.Count; }
    void Recount(string name) => Count(root.Field(name)!);

    // ---------------------------------------------------------------- any field of SAP2000's table text

    /// <summary>The table text the file gives now (<see cref="SdbModel"/>), with where each value is kept.</summary>
    SdbModel.Result Tables() => SdbModel.S2k(root, Model.File.Program, Model.File.Version);

    /// <summary>The same as rows of (field, value, place), with no text made.</summary>
    Dictionary<string, List<List<(string Key, string Value, string From)>>> TableRows() => TableRows(out _);
    Dictionary<string, List<List<(string Key, string Value, string From)>>> TableRows(out Func<string, IReadOnlyList<(long Code, string Word)>?> words) => SdbModel.Rows(root, Model.File.Program, Model.File.Version, out words);

    /// <summary>Sets one value of SAP2000's table text in the file, as SAP2000's own Interactive Database Editing does for
    /// one field of one row (Ahmed 2026-12-04: the writer toward every table of SAP2000's export). The place of the value is
    /// the one the reader takes it from (<see cref="SdbModel.Result.Sources"/>), so the writer knows exactly what the reader
    /// knows and no more. The new value is written in the record's own kind (a number, a text, a code, the place of a named
    /// item, a slice of a block of bytes) and kept only if reading the file back gives that value in that row and
    /// nothing else changes outside the row; otherwise the file is left as it was and the change is refused. A value read
    /// from more than one place, worked out from others, or whose place is not proven yet is refused too.</summary>
    /// <param name="row">The 0-based row of the table, in SAP2000's order (see <see cref="FindRow"/>).</param>
    /// <returns>The record path written.</returns>
    public string SetField(string table, int row, string field, string text)
    {
        if (!Proven(table, field)) throw Refused($"{table} {field}: no SAP2000 save has shown this field changed alone yet");
        if (SapDesign.NotShown(table, field, text)) NotProven($"{table[..1]}{table[1..].ToLowerInvariant()}: {field} {text}");
        return PutField(table, row, field, text).Place;
    }

    /// <summary>A shell section's reinforcing layers and its four covers: SAP2000 26.3's own save and .$2k of one model hold them in our places
    /// (PC check, 2026-12-30). They change as one row, a cover only where its layer is, so they are not in <see cref="ProvenFields"/>.</summary>
    static bool ProvenTogether(string table) => table.Equals("AREA SECTION PROPERTY DESIGN PARAMETERS", StringComparison.OrdinalIgnoreCase);

    static bool Proven(string table, string field) => new[] { ProvenFields, KeptFields, KeptAlone }.Any(t => t.TryGetValue(table, out var proven) && proven.Contains(field, StringComparer.OrdinalIgnoreCase));

    /// <summary>Changes fields of one row of SAP2000's table text in the places the reader has for them, also where no save has shown the
    /// field changed alone (Ahmed 2026-12-23: try what has no save): those are named as not proven. The rest of
    /// <see cref="SetField"/>'s rules stand, so a value with no single place, or one that changes anything else, is refused.</summary>
    /// <param name="was">The row as it is.</param>
    /// <param name="ownOnly">The row is of a definition just added: the file's other materials are left as they are, not written again
    /// as SAP2000's import of the whole table does (C2i: a steel added in SAP2000 leaves Y1p's rebar and tendon alone, 2026-12-23).</param>
    public void ChangeRow(string table, IReadOnlyDictionary<string, string> was, IReadOnlyDictionary<string, string> to, bool ownOnly = false)
    {
        Unlocked();
        var held = TableRows(out var words);
        var rows = held.GetValueOrDefault(table)?.Select(r => { var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (var (k, v, _) in r) d[k] = v; return d; }).ToList()
            ?? throw Refused($"the table {table}: it is not read from the file yet");
        var keys = was.Where(k => k.Key != "GUID" && k.Value.Length > 0).ToList();
        var name = keys.Count > 0 ? $"{keys[0].Key} {keys[0].Value}" : "its row";
        // The row with every field of the old one; else the only one of its first field, the name of what the row is for.
        var row = rows.FindIndex(r => keys.All(k => !r.TryGetValue(k.Key, out var v) || Same(v, k.Value)) && keys.Take(1).All(k => r.ContainsKey(k.Key)));
        // An earlier step of the same save may have changed the row: a pattern given another type changes its case's design type, and the
        // case set not to run was then refused (Model-B's SDL, 2026-12-23). The one row of that name is still the row.
        if (row < 0 && keys.Count > 0 && rows.Count(r => r.GetValueOrDefault(keys[0].Key) == keys[0].Value) == 1) row = rows.FindIndex(r => r.GetValueOrDefault(keys[0].Key) == keys[0].Value);
        if (row < 0) throw new InvalidDataException($"{table} has no row of {name} as it was.");
        foreach (var (field, text) in to)
        {
            held = PutField(table, row, field, text, ownOnly, held, words).Rows;
            if (ProvenTogether(table)) continue;
            if (SapDesign.Of(table) is var (kind, code) ? !SapDesign.Shown(kind, 'P', code, field, text) && (!Proven(table, field) || SapDesign.NotShown(table, field, text)) : !Proven(table, field)) NotProven($"{table[..1]}{table[1..].ToLowerInvariant()}, {name}: {field} {text}");
        }
        if (table.Equals("FRAME OUTPUT STATION ASSIGNMENTS", StringComparison.OrdinalIgnoreCase)) StationCount(was.GetValueOrDefault("Frame") ?? "");
    }

    /// <summary>A frame's count of stations beside its two choices, as SAP2000 26.3's own change leaves it: the number given, or 3 with a
    /// spacing (NPQ12 W2, 2026-12-31).</summary>
    void StationCount(string frame)
    {
        if (List("Frames").FirstOrDefault(x => x.Field("Name")?.Text == frame)?.Items is not { } f) return;
        f[FUseMaxSpacing].Number = f[FUseMaxSpacing].Number == 0 ? 0 : 1;
        f[FStations].Number = f[FUseMaxSpacing].Number == 0 ? f[FMinStations].Number : 3;
    }

    /// <summary>Rows of things just added, by their first field: only the values the new record does not have already are written.</summary>
    internal void GiveRows(string table, IReadOnlyList<Dictionary<string, string>> rows)
    {
        Unlocked();
        var held = TableRows(out var words);
        foreach (var r in rows)
        {
            var key = r.Keys.First();
            var at = held.GetValueOrDefault(table)?.FindIndex(x => x.Any(c => c.Key == key && c.Value == r[key])) ?? -1;
            if (at < 0) continue;
            foreach (var (field, value) in r.Skip(1))
                if (field != "GUID" && value.Length > 0 && held[table][at].FirstOrDefault(c => c.Key == field) is { Key: not null } had && !Same(had.Value, value)) held = PutField(table, at, field, value, true, held, words).Rows;
        }
    }

    /// <summary>The place written and the file's rows after it; <paramref name="before"/> are its rows now, when the caller has them.</summary>
    (string Place, Dictionary<string, List<List<(string Key, string Value, string From)>>> Rows) PutField(string table, int row, string field, string text, bool ownOnly = false,
        Dictionary<string, List<List<(string Key, string Value, string From)>>>? before = null, Func<string, IReadOnlyList<(long Code, string Word)>?>? words = null)
    {
        if (before is null || words is null) before = TableRows(out words);
        table = before.Keys.FirstOrDefault(k => k.Equals(table, StringComparison.OrdinalIgnoreCase)) ?? table;
        var read = before.GetValueOrDefault(table) is { } had && row < had.Count ? had[row].FirstOrDefault(c => c.Key.Equals(field, StringComparison.OrdinalIgnoreCase)).From : null;
        var source = (Table: table, From: read ?? throw Refused($"{table} row {row + 1} {field}: its place in the file is not read yet"));
        // Spring links' colour, which SAP2000 keeps in two places beside each other with the same number (sap-vars w001): both are written.
        var twice = System.Text.RegularExpressions.Regex.Match(source.From, @"^(\S+ bytes (\d+)-\d+) \(or (\d+) as well: SAP2000 keeps the colour in both");
        // A place followed by the save that showed it is that place; so is the likelier of two that held the same number in every save (named not
        // proven when written).
        var cited = System.Text.RegularExpressions.Regex.Match(source.From, @"^(\S+(?: bytes? [\d-]+)?) \((?:sap-vars [vw]\d+|or [\d-]+: the same in the file compared)\)$");
        var place = Locate(twice.Success ? twice.Groups[1].Value : cited.Success ? cited.Groups[1].Value : source.From) ?? throw Refused($"{source.Table} {field}: it is read from \"{source.From}\", not from one place");
        var (leaf, from, length, shift, list) = place;
        var kept = leaf.Bytes;
        var keptNumber = leaf.Number;
        // The place's own list of words, where the reader has one: the word's code alone is tried, not each small code in turn.
        var codes = list is null && words(source.From) is { } known && !long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out _) ? known.Where(w => w.Word.Equals(text, StringComparison.OrdinalIgnoreCase)).Select(w => w.Code).ToList() : null;
        foreach (var write in codes is not null && shift == 0 ? codes.Select(n => SetCode(leaf, from, length, n)) : shift > 0 ? Shifted(leaf, shift, text) : Candidates(leaf, from, length, list, text))
        {
            write();
            if (twice.Success)
            {
                var b = (byte[])leaf.Bytes.Clone();
                b.AsSpan(from, length).CopyTo(b.AsSpan(4 * int.Parse(twice.Groups[3].Value, CultureInfo.InvariantCulture)));
                leaf.Bytes = b;
            }
            if (Gives(before, source.Table, row, field, text) is { } after)
            {
                if (!ownOnly && source.Table.Equals("MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES", StringComparison.OrdinalIgnoreCase)) UniaxialAsTableImport();
                return (source.From, after);
            }
            leaf.Bytes = kept;
            leaf.Number = keptNumber;
        }
        throw Refused($"{source.Table} {field} = {text}: the value is not one the file's {source.From} is known to hold");
    }

    /// <summary>SAP2000 26.3 writes back every row of Material Properties 02 when one is edited (sap-writer x014: "4 of 4
    /// records successfully read"). A rebar or tendon row has only E1 and A1, so their second and third E and A, and their
    /// G and U, become 0; the table text reads the same.</summary>
    void UniaxialAsTableImport()
    {
        foreach (var m in List("Materials"))
        {
            if (m.Field("Type")?.Number is not (6 or 7) || m.Field("Temperatures")?.Items is not { } temps) continue;
            // A temperature-dependent material's other temperatures, each in its own block (P4 save, 2026-12-14).
            foreach (var t in temps.Concat((m.Field("MoreTemperatures")?.Items ?? []).Select(b => b.Field("MT")!)))
                foreach (var (field, from) in new[] { ("E", 1), ("A", 1), ("G", 0), ("U", 0) })
                    if (t.Field(field)?.Items is { Count: >= 3 } list)
                        for (var i = from; i < 3; i++) SetDouble(list[i], 0);
        }
    }

    /// <summary>The fields <see cref="SetField"/> writes: each one changed alone by SAP2000 26.3 in a save of its own
    /// (sap-vars and sap-writer, 2026-12-04) and written by the Engine to the very same records. A field the reader reads but no save
    /// has shown is refused, because SAP2000 may keep the value in a second place the reader does not need (a joint's
    /// coordinates are kept four times) or set another field with it (a combination's design flags set the field
    /// before the code to -1, v071 to v075).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> ProvenFields = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        // Table = fields, // the saves (sap-vars vNNN and wNNN, sap-writer xNNN) that proved them
        ["ACTIVE DEGREES OF FREEDOM"] = ["UY", "RX", "RZ"], // x039
        ["ANALYSIS OPTIONS"] = ["Solver", "SolverProc", "NumAThreads", "MaxFileSize", "NumDThreads", "NumRThreads", "UseMMFiles", "AllowDiff"], // v001, v002, v003, v008, v009, v010, v011, v012, v013
        ["AREA DESIGN PROCEDURES"] = ["DesignProc"], // v020
        ["AREA SECTION ASSIGNMENTS"] = ["MatProp"], // v052
        ["AREA SECTION PROPERTIES"] = ["Type", "Thickness", "BendThick", // v025; sap-cmd C08 (membrane alone, SetShell_1); BendThick: its own field, set with Thickness in x006/x007
            // Tonight's saves (2026-12-14): P2 changed CPM-PLATE's colour alone (Yellow to Cyan: the record's Color, bytes
            // 84-86, nothing else); P1 changed SLAB 350 MM's modifiers alone (PropArea.SetModifiers: one double of the
            // Modifiers list, nothing else).
            // The material: the section record's one Material place, the same AddShellSection writes for a new section in
            // another material (SetMaterialOf).
            // The notes: the record's one Notes text (the Engine's forms note a change there).
            "Material", "Notes", "Color", "F11Mod", "F22Mod", "F12Mod", "M11Mod", "M22Mod", "M12Mod", "V13Mod", "V23Mod", "MMod", "WMod"],
        ["AREA SECTION PROPERTY - TIME DEPENDENT"] = ["TypeSize", "UserValSize", "AutoSFSize"], // v026, v026b
        ["AREA SECTION PROPERTY DESIGN PARAMETERS"] = ["RebarMat"], // v021
        ["CASE - MODAL 1 - GENERAL"] = ["ModeType"], // v066
        ["COMBINATION DEFINITIONS"] = ["ScaleFactor"], // x030
        ["FRAME AUTO MESH ASSIGNMENTS"] = ["AutoMesh", "AtJoints", "AtFrames", "NumSegments", "MaxLength", "MaxDegrees"], // v040, v041, v042, v043
        // IncludeSCAn: a channel's "Include Shear Center Offset in Analysis" is the record's field 76 alone, 1 ticked, 0 not
        // (P5, pc-captures/sap-forms 2026-12-14: CPM-C4 unticked by the form differs from CPM-C2 of the same sizes there and
        // in its colour only).
        ["FRAME SECTION PROPERTIES 01 - GENERAL"] = ["I2Mod", "I3Mod", "IncludeSCAn"], // x020; P5
        ["FRAME SECTION PROPERTIES 13 - TIME DEPENDENT"] = ["TypeSize", "UserValSize", "AutoSFSize"], // v122, v122b
        ["LOAD CASE DEFINITIONS"] = ["RunCase", "DesTypeOpt", "DesignType", "DesActOpt", "DesignAct"], // v060, v061, w004
        ["LOAD PATTERN DEFINITIONS"] = ["SelfWtMult"], // x022
        ["MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES"] = ["UnitWeight"], // x014: the table edit keeps the mass as it was
        ["PREFERENCES - DIMENSIONAL"] = ["FineGrid", "Nudge", "SelectTol", "MinFont"], // SC1d: the four given other values in SAP2000
        ["MATERIAL PROPERTIES 06 - DAMPING PARAMETERS"] = ["ModalRatio"], // x013
        ["OPTIONS - COLORS - DISPLAY"] = ["Selection", "AreaFillTop", "Darkness"], // v221
        ["PREFERENCES - ALUMINUM DESIGN - AA 2015"] = ["SRatioLimit", "LatFact", "PhiTy", "PhiTr", "PhiC", "PhiBo", "PhiBr", "PhiVo", "PhiVr", "THDesign", "Provision", "OmegaTy", "OmegaTr", "OmegaC", "OmegaBo", "OmegaBr", "OmegaVo", "OmegaVr", "AMethod", "SOMethod", "SRMethod"], // v180, v181, v182, w010, w011, w012
        ["PREFERENCES - COLD FORMED DESIGN - AISI-16"] = ["SRatioLimit", "LatFact", "PhiTy", "PhiTr", "PhiC", "PhiB", "PhiBPipe", "PhiV", "THDesign", "FrameType", "SOMethod", "Provision", "OmegaTy", "OmegaTr", "OmegaC", "OmegaB", "OmegaBPipe", "OmegaV"], // v190, v191, v192, v193, v194
        ["PREFERENCES - CONCRETE DESIGN - ACI 318-19"] = ["NumCurves", "NumPoints", "PatLLF", "UFLimit", "Rho", "Sds", "PhiT", "PhiCTied", "PhiCSpiral", "PhiV", "PhiVSeismic", "PhiVJoint", "TanTheta", "THDesign", "SeisCat"], // v170, v171, v176
        ["PREFERENCES - CONCRETE SHELL DESIGN - EUROCODE 2-2004"] = ["GammaS", "GammaC", "AlphaCC", "AlphaCT", "CotTheta", "Country", "CrackCond", "ShrDesMet"], // v200, v201, v202, v203
        ["PREFERENCES - STEEL DESIGN - AISC 360-16"] = ["PatLLF", "SRatioLimit", "MaxIter", "ImpFactor", "SystemRho", "SystemSds", "SystemR", "SystemCd", "Omega0", "NLCoeff", "PhiB", "PhiC", "PhiTY", "PhiTF", "PhiV", "PhiVRolledI", "PhiVT", "DLRat", "SDLAndLLRat", "LLRat", "TotalRat", "NetRat", "THDesign", "FrameType", "SDC", "Provision", "OmegaB", "OmegaC", "OmegaTY", "OmegaTF", "OmegaV", "OmegaVRolledI", "OmegaVT", "AMethod", "SOMethod", "SRMethod", "HSSWelding"], // v150, v151, v152, v153, v156, v157, v158, v159, v161
    };

    /// <summary>More fields SAP2000 26.3 kept as the Engine wrote them, in 35 files it opened and saved again (NP5, 2026-12-24).</summary>
    static readonly IReadOnlyDictionary<string, string[]> KeptFields = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        ["ACTIVE DEGREES OF FREEDOM"] = ["RY", "UZ"],
        ["AREA SECTION PROPERTIES"] = ["DrillDOF"],
        ["AUTO COMBINATION OPTION DATA 01 - GENERAL"] = ["AutoGen"],
        ["AUTO WAVE 3 - WAVE CHARACTERISTICS - GENERAL"] = ["KinFactor", "SWaterDepth", "WaveHeight", "WavePeriod"],
        ["CASE - MODAL 1 - GENERAL"] = ["AutoShift", "MaxNumModes"],
        ["CONNECTIVITY - TENDON"] = ["JointI", "JointJ"],
        ["FRAME DESIGN PROCEDURES"] = ["DesignProc"],
        ["FRAME LOAD TRANSFER OPTIONS"] = ["Transfer"],
        ["FRAME OUTPUT STATION ASSIGNMENTS"] = ["AddAtElmInt", "AddAtPtLoad", "MaxStaSpcg", "MinNumSta", "StationType"], // StationType: NPQ12 T1, T3 and W2
        ["FRAME SECTION ASSIGNMENTS"] = ["MatProp"],
        ["FRAME SECTION PROPERTIES 01 - GENERAL"] = ["A2Mod", "A3Mod", "AMod", "AS2", "AS3", "Area", "CGOffset2", "CGOffset3", "Color", "Cw",
            "EccV2", "EccV3", "I22", "I23", "I33", "JMod", "MMod", "Material", "R22", "R33", "S22Left", "S22Right", "S33Bot", "S33Top", "TorsConst",
            "WMod", "Z22", "Z33", "t2", "t2b", "t3", "tf", "tfb", "tw"],
        ["GRID LINES"] = ["AllVisible"],
        ["GROUPS 1 - DEFINITIONS"] = ["Aluminum", "AutoSeismic", "AutoWind", "Bridge", "ColdFormed", "Color", "Concrete", "MassWeight", "SectionCut",
            "SelDesAlum", "SelDesCold", "SelDesSteel", "Selection", "Stage", "Steel"],
        ["LOAD CASE DEFINITIONS"] = ["BaseCase"],
        ["LOAD PATTERN DEFINITIONS"] = ["DesignType"],
        ["MATERIAL PROPERTIES 01 - GENERAL"] = ["Color"],
        ["MATERIAL PROPERTIES 03J - COUPLED NONLINEAR VON MISES DATA"] = ["LinIsoHard", "LinKinHard", "NLIsoSaHard"], // NPQ7 F06 to F08, 2026-12-31
        ["MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES"] = ["UnitMass"],
        ["MATERIAL PROPERTIES 03A - STEEL DATA"] = ["FinalSlope", "SHard", "SMax", "SRup", "SSHysType"],
        ["MATERIAL PROPERTIES 03B - CONCRETE DATA"] = ["DAngle", "FAngle", "Fc", "FinalSlope", "LtWtConc", "SCap", "SFc", "SSCurveOpt", "eFc"],
        ["MATERIAL PROPERTIES 03E - REBAR DATA"] = ["FinalSlope", "SCap", "SHard", "UseCTDef"],
        ["MATERIAL PROPERTIES 03F - TENDON DATA"] = ["FinalSlope"],
        ["MATERIAL PROPERTIES 06 - DAMPING PARAMETERS"] = ["HysMass", "HysStiff", "VisMass", "VisStiff"],
        ["MATERIAL PROPERTIES 09 - ACCEPTANCE CRITERIA"] = ["CPComp", "CPTens", "IOComp", "IOTens", "IgnoreTens", "LSComp", "LSTens"],
        ["OPTIONS - COLORS - DISPLAY"] = ["AreaEdge", "AreaFillBot", "AreaFillSd", "Axes", "GuideLines", "Highlight", "LinesCable", "LinesFrame",
            "LinesFrmDL", "LinesTendon", "Points", "Releases", "Restraints", "ShadowLines", "SolidEdge", "SolidF1", "SolidF2", "SolidF3", "SolidF4",
            "SolidF5", "SolidF6", "SpringLinks"],
        ["OPTIONS - COLORS - OUTPUT"] = ["Contour1", "Contour10", "Contour11", "Contour12", "Contour13", "Contour14", "Contour15", "Contour2",
            "Contour3", "Contour4", "Contour5", "Contour6", "Contour7", "Contour8", "Contour9", "DFillNeg", "DFillPos", "DFillRNeg", "DFillRPos", "Ratio1",
            "Ratio2", "Ratio3", "Ratio4", "Ratio5", "RatioNotC", "RatioVal1", "RatioVal2", "RatioVal3", "RatioVal4", "Transpare"],
        ["PREFERENCES - ALUMINUM DESIGN - AA 2015"] = ["Bridge", "UseLatFact"],
        ["PREFERENCES - COLD FORMED DESIGN - AISI-16"] = ["UseLatFact"],
        ["PREFERENCES - CONCRETE DESIGN - ACI 318-19"] = ["BCCDesign", "CTorsion", "IgnoreBPu", "MinEccen"],
        ["PREFERENCES - CONCRETE SHELL DESIGN - EUROCODE 2-2004"] = ["AddTenForce"],
        ["PREFERENCES - DIMENSIONAL"] = ["AutoZoom", "MaxFont", "MergeTol", "PLineThick", "SLineThick", "ShrinkFact", "SnapTol", "TextFileLen"],
        ["PREFERENCES - STEEL DESIGN - AISC 360-16"] = ["CheckDefl", "HSSReduceT", "PlugWeld", "SeisCode", "SeisLoad"],
        ["PROGRAM CONTROL"] = ["RegenHinge"],
        ["REBAR SIZES"] = ["Area", "Diameter"],
        ["TENDON LAYOUT DATA 01 - GENERAL"] = ["MaxDiscLen"],
        ["TENDON LAYOUT DATA 02 - SEGMENTS"] = ["SegType", "XGlobal", "YGlobal", "ZGlobal"],
    };

    /// <summary>More of them: 14 files with 277 fields each changed alone, opened, saved and listed by SAP2000 26.3 with the value given (NPQ13,
    /// 2026-12-31). A vehicle class given a factor gets a "-1" after its name when a vehicle has the same one: SAP2000 keeps that name for the vehicle's own class.</summary>
    static readonly IReadOnlyDictionary<string, string[]> KeptAlone = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
    {
        // A named release's ends and a plane section's incompatible modes: NPQ14 G3, after the numbers were put right.
        ["FRAME RELEASE DEFINITIONS"] = ["PI", "V2I", "V3I", "TI", "M2I", "M3I", "PJ", "V2J", "V3J", "TJ", "M2J", "M3J", "StiffPI", "StiffV2I", "StiffV3I", "StiffTI", "StiffM2I", "StiffM3I",
            "StiffPJ", "StiffV2J", "StiffV3J", "StiffTJ", "StiffM2J", "StiffM3J"],
        ["AREA ADDED MASS ASSIGNMENTS"] = ["MassPerArea"],
        ["AREA AUTO MESH ASSIGNMENTS"] = ["LocalEdge", "LocalFace", "Max1", "Max2", "SubMesh", "SubMeshSize", "SuppEdge", "SuppFace"],
        ["AREA EDGE RELEASE ASSIGNMENTS"] = ["StiffRot"],
        ["AREA LOADS - GRAVITY"] = ["MultiplierX", "MultiplierY", "MultiplierZ"],
        ["AREA LOADS - TEMPERATURE"] = ["Temp"],
        ["AREA LOADS - UNIFORM"] = ["UnifLoad"],
        ["AREA LOADS - UNIFORM TO FRAME"] = ["UnifLoad"],
        ["AREA MATERIAL TEMPERATURES"] = ["Temp"],
        ["AREA OVERWRITES - JOINT OFFSETS"] = ["Offset1", "Offset2", "Offset3", "Offset4"],
        ["AREA OVERWRITES - THICKNESS"] = ["Thick1", "Thick2", "Thick3", "Thick4"],
        ["AREA SECTION PROPERTIES"] = ["InComp", "Arc", "MatAngle"],
        ["AREA SECTION PROPERTY LAYERS"] = ["Distance", "Thickness"],
        ["AREA STIFFNESS MODIFIER DEFINITIONS"] = ["MassMod", "WeightMod", "f11", "f12", "f22", "m11", "m12", "m22", "v13", "v23"],
        ["CASE - BUCKLING 2 - LOAD ASSIGNMENTS"] = ["LoadSF"],
        ["CASE - FREQUENCY HISTORY 2 - LOAD ASSIGNMENTS"] = ["ArrivalTime", "LoadSF"],
        ["CASE - FREQUENCY HISTORY 5 - INTEGRATION PARAMETERS"] = ["PadFact", "SubSteps"],
        ["CASE - MODAL 1 - GENERAL"] = ["EigenTol", "MinNumModes"],
        ["CASE - MOVING LOAD 1 - LANE ASSIGNMENTS"] = ["ScaleFactor"],
        ["CASE - MOVING LOAD 3 - MULTILANE FACTORS"] = ["ScaleFactor"],
        ["CASE - POWER SPECTRAL DENSITY 1 - GENERAL"] = ["FirstFreq", "LastFreq"],
        ["CASE - POWER SPECTRAL DENSITY 2 - LOAD ASSIGNMENTS"] = ["LoadSF", "PhaseAngle"],
        ["CASE - STATIC 1 - LOAD ASSIGNMENTS"] = ["LoadSF"],
        ["CASE - STEADY STATE 1 - GENERAL"] = ["FirstFreq", "LastFreq"],
        ["CASE - STEADY STATE 2 - LOAD ASSIGNMENTS"] = ["LoadSF", "PhaseAngle"],
        ["CONSTRAINT DEFINITIONS - DIAPHRAGM"] = ["MultiLevel"],
        ["CONSTRAINT DEFINITIONS - WELD"] = ["Tolerance"],
        ["COORDINATE SYSTEMS"] = ["AboutZ", "X", "Y"],
        ["FLOOR VIBRATION EXCITATION SETS"] = ["Damping", "Ejoint", "Rjoint"],
        ["FRAME ADDED MASS ASSIGNMENTS"] = ["MassPerLen"],
        ["FRAME CURVE DATA"] = ["XGlobal", "YGlobal", "ZGlobal"],
        ["FRAME LOADS - DEFORMATION"] = ["IncludeR1", "IncludeR2", "IncludeR3", "IncludeU1", "IncludeU2", "IncludeU3"],
        ["FRAME LOADS - DISTRIBUTED"] = ["FOverLA", "FOverLB"],
        ["FRAME LOADS - GRAVITY"] = ["MultiplierZ"],
        ["FRAME LOADS - TARGET FORCE"] = ["IncludeM2", "IncludeM3", "IncludeP", "IncludeT", "IncludeV2", "IncludeV3"],
        ["FRAME LOADS - TEMPERATURE"] = ["Temp", "TempGrad2", "TempGrad3"],
        ["FRAME PROPERTY MODIFIER DEFINITIONS"] = ["AMod", "AS2Mod", "AS3Mod", "I22Mod", "I33Mod", "JMod", "MassMod", "WeightMod"],
        ["FRAME SECTION PROPERTIES 02 - CONCRETE COLUMN"] = ["Cover", "SpacingC"],
        ["FRAME SECTION PROPERTIES 03 - CONCRETE BEAM"] = ["BotCover", "BotLeftArea", "BotRghtArea", "TopCover", "TopLeftArea", "TopRghtArea"],
        ["FRAME SECTION PROPERTIES 10 - STEEL JOIST GENERAL"] = ["AnalysisI33", "Color", "Depth", "UnitWt"],
        ["FRAME SECTION PROPERTIES 11 - STEEL JOIST DATA"] = ["I33", "LLDeflCap", "SpanLength", "TLCap"],
        ["FUNCTION - POWER SPECTRAL DENSITY - USER"] = ["Frequency", "Value"],
        ["FUNCTION - RESPONSE SPECTRUM - AASHTO 2006"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - AASHTO 2007"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - AASHTO 2012"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - ARGENTINA INPRES-CIRSOC 103"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - ASCE 7-16"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - BOCA96"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - CHILE NORMA NCH2369-2003"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - CHILE NORMA NCH433+DS61"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - CHINESE 2010"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - CJJ1662011"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - COLOMBIA NSR-10"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - COSTA RICA SEISMIC CODE 2010"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - DOMINICAN REPUBLIC R-001"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - ECUADOR NEC-11 CAPITULO 2"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - ECUADOR NORMA NEC-SE-DS 2015"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - EUROCODE8"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - EUROCODE8 2004"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - GB501112006"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - GUATEMALA AGIES NSE 2-10"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - IBC2003"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - IBC2006"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - IBC2009"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - IBC2012"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - IS 1893:2016"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - IS1893:2002"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - ITALIAN 3274"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - ITALIAN NTC 2008"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - ITALIAN NTC 2018"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - JTGT2231-01-2020"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - JTGTB02-2013"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - KBC 2016"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - KDS 41 17 00-2019"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - KOREAN KBC 2009"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - MEXICO CFE-2008"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - MEXICO CFE-93"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - MEXICO NTC 2004"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - NBCC 2005"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - NBCC 2010"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - NBCC 2015"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - NBCC 2020"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - NBCC95"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - NCHRP 20-07"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - NEHRP97"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - NZS 1170.5-2016"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - NZS4203"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - PERU NORMA E.030"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - PERU NTE E.030 2014"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - SI 413(1995)"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - SP 14_13330_2014"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - TCVN 9386-2012"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - TSC-2007"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - TSC-2018"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - UBC94"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - UBC97"] = ["FuncDamp"],
        ["FUNCTION - RESPONSE SPECTRUM - USER"] = ["Accel", "FuncDamp", "Period"],
        ["FUNCTION - RESPONSE SPECTRUM - VENEZUELA COVENIN 1756-2:2001"] = ["FuncDamp"],
        ["FUNCTION - STEADY STATE - USER"] = ["Frequency", "Value"],
        ["FUNCTION - TIME HISTORY - USER"] = ["Time", "Value"],
        ["FUNCTION - TIME HISTORY - USER PERIODIC"] = ["Time", "Value"],
        ["GENERAL REFERENCE LINE 01 - GENERAL"] = ["Color", "DiscAngle", "DiscLength", "Visible"],
        ["GENERAL REFERENCE LINE 02 - PLAN POINTS"] = ["X", "Y"],
        ["GENERAL REFERENCE LINE 03 - ELEVATION POINTS"] = ["S"],
        ["GRID LINES"] = ["BubbleSize", "Visible", "XRYZCoord"],
        ["JOINT ADDED MASS BY WEIGHT ASSIGNMENTS"] = ["WMI1", "WMI2", "WMI3", "Weight1", "Weight2", "Weight3"],
        ["JOINT LOADS - GROUND DISPLACEMENT"] = ["U3"],
        ["JOINT LOCAL AXES ASSIGNMENTS 1 - TYPICAL"] = ["AngleA", "AngleB", "AngleC"],
        ["JOINT RESTRAINT ASSIGNMENTS"] = ["R1", "R2", "R3", "U1", "U2", "U3"],
        ["LANE DEFINITION DATA"] = ["Color", "DiscAcross", "DiscAlong", "DiscLane", "DiscLaneFac", "Width"],
        ["LINK FREQUENCY DEPENDENT PROPERTIES 01 - GENERAL"] = ["Color"],
        ["LINK LOADS - DEFORMATION"] = ["IncludeR1", "IncludeR2", "IncludeR3", "IncludeU1", "IncludeU2", "IncludeU3"],
        ["LINK LOADS - TARGET FORCE"] = ["IncludeM2", "IncludeM3", "IncludeP", "IncludeT", "IncludeV2", "IncludeV3"],
        ["LINK PROPERTY DEFINITIONS 01 - GENERAL"] = ["Color"],
        ["MASS SOURCE"] = ["Elements", "Loads", "Masses"],
        ["MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES"] = ["A1", "E1", "U12"],
        ["MATERIAL PROPERTIES 03A - STEEL DATA"] = ["EffFu", "Fu", "Fy"],
        ["MATERIAL PROPERTIES 03E - REBAR DATA"] = ["EffFu", "Fu", "Fy"],
        ["MATERIAL PROPERTIES 03F - TENDON DATA"] = ["Fu"],
        ["SECTION CUTS 3 - QUADRILATERAL DEFINITIONS"] = ["X", "Z"],
        ["SOLID PROPERTY DEFINITIONS"] = ["Color"],
        ["TENDON SECTION DEFINITIONS"] = ["A2Mod", "A3Mod", "AMod", "Color", "I2Mod", "I3Mod", "JMod", "MMod", "WMod"],
        ["VEHICLES 3 - GENERAL VEHICLES 2 - LOADS"] = ["InterAxle", "InterMaxD", "InterMinD", "InterUnif"],
        ["VEHICLES 4 - VEHICLE CLASSES"] = ["ScaleFactor"]
    };

    /// <summary>The 0-based row of a table whose field <paramref name="key"/> is <paramref name="value"/>, as the reader
    /// lists it (rows of the same key, as a combination's cases, give the first).</summary>
    /// <param name="occurrence">Which of the rows with that value, from 0 (a combination's second case is occurrence 1).</param>
    public int FindRow(string table, string key, string value, int occurrence = 0)
    {
        var rows = CsiTables.CsiTableText.Parse(Tables().Text).GetValueOrDefault(table.ToUpperInvariant())
            ?? throw Refused($"the table {table}: it is not read from the file yet");
        for (var i = 0; i < rows.Count; i++)
            if (rows[i].TryGetValue(key, out var v) && v == value && occurrence-- == 0) return i;
        throw new InvalidDataException($"{table} has no row with {key} = {value}.");
    }

    /// <summary>The file's rows, when it now reads as before with only the one value (and values of the same row worked out from
    /// it) different; else null.</summary>
    Dictionary<string, List<List<(string Key, string Value, string From)>>>? Gives(Dictionary<string, List<List<(string Key, string Value, string From)>>> was, string table, int row, string field, string text)
    {
        var now = TableRows();
        if (now.Count != was.Count) return null;
        foreach (var (name, rows) in was)
        {
            if (!now.TryGetValue(name, out var got) || got.Count != rows.Count) return null;
            for (var i = 0; i < rows.Count; i++)
            {
                if (name == table && i == row)
                {
                    if (got[i].FindIndex(c => c.Key.Equals(field, StringComparison.OrdinalIgnoreCase)) is var at && (at < 0 || !Same(got[i][at].Value, text))) return null;
                    continue;
                }
                if (got[i].Count != rows[i].Count) return null;
                for (var k = 0; k < rows[i].Count; k++)
                    if (got[i][k].Key != rows[i][k].Key || got[i][k].Value != rows[i][k].Value) return null;
            }
        }
        return now;
    }

    /// <summary>The same value: the same text, or the same number however it is written (0.15 and 1.5E-01).</summary>
    static bool Same(string a, string b) =>
        a == b || (double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                   && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && x == y);

    /// <summary>The value a reader's path names: <c>List[i].Field</c>, <c>Record.n</c> for the n-th item, an optional
    /// <c> bytes a-b</c> or <c> byte k</c> slice of a block of bytes, or <c> &gt;&gt; n</c> for a code in a number's high bits, and an optional <c> -&gt; List</c> for the place of a named item. Null
    /// for a path with more than that (a value read from two places, or worked out).</summary>
    (Value Leaf, int From, int Length, int Shift, List<Value>? Named)? Locate(string path)
    {
        List<Value>? named = null;
        var arrow = path.IndexOf(" -> ", StringComparison.Ordinal);
        if (arrow >= 0)
        {
            named = root.Field(path[(arrow + 4)..].Trim())?.Items;
            if (named is null) return null;
            path = path[..arrow];
        }
        int from = -1, length = 0, shift = 0;
        var m = System.Text.RegularExpressions.Regex.Match(path, @"^(\S+) bytes (\d+)-(\d+)$");
        var one = System.Text.RegularExpressions.Regex.Match(path, @"^(\S+) byte (\d+)$");
        var shifted = System.Text.RegularExpressions.Regex.Match(path, @"^(\S+) >> (\d+)$");
        if (m.Success)
        {
            path = m.Groups[1].Value;
            from = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            length = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) - from + 1;
        }
        else if (one.Success)
        {
            path = one.Groups[1].Value;
            from = int.Parse(one.Groups[2].Value, CultureInfo.InvariantCulture);
            length = 1;
        }
        else if (shifted.Success)
        {
            path = shifted.Groups[1].Value;
            shift = int.Parse(shifted.Groups[2].Value, CultureInfo.InvariantCulture);
            if (shift is < 1 or > 31) return null;
        }
        if (!System.Text.RegularExpressions.Regex.IsMatch(path, @"^[A-Za-z_]\w*(\[\d+\])?(\.\w+(\[\d+\])?)*$")) return null;
        Value? at = root;
        foreach (var part in path.Split('.'))
        {
            var p = System.Text.RegularExpressions.Regex.Match(part, @"^(\w+)(?:\[(\d+)\])?$");
            var name = p.Groups[1].Value;
            at = int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
                ? (at!.Items is { } items && n < items.Count ? items[n] : null)
                : Nested(at!, name);
            if (at is null) return null;
            if (p.Groups[2].Success)
            {
                var i = int.Parse(p.Groups[2].Value, CultureInfo.InvariantCulture);
                if (at.Items is not { } list || i >= list.Count) return null;
                at = list[i];
            }
        }
        if (at!.Items is not null) return null;
        if (from >= 0 && (at.Kind is not (Kind.Raw or Kind.Double) || from + length > at.Bytes.Length || length is not (1 or 2 or 4 or 8))) return null;
        if (shift > 0 && at.Kind is not (Kind.Int32 or Kind.Int64)) return null;
        return (at, from, length, shift, named);
    }

    /// <summary>The ways to write a value into the record's own kind, the likeliest first; each is checked by reading back.</summary>
    static IEnumerable<Action> Candidates(Value leaf, int from, int length, List<Value>? named, string text)
    {
        var isNumber = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d);
        if (named is not null)
        {
            var i = named.FindIndex(v => v.Field("Name")?.Text == text);
            // No item of the list: the file keeps 0 (a frame's or area's material left to its section).
            if (i < 0 && text is ("Default" or "None")) { yield return SetCode(leaf, from, length, 0); yield break; }
            if (i < 0) yield break;
            foreach (var n in new long[] { i + 1, i }) yield return SetCode(leaf, from, length, n);
            yield break;
        }
        if (from >= 0)
        {
            if (length == 8 && isNumber) yield return () => { var b = (byte[])leaf.Bytes.Clone(); BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(from), d); leaf.Bytes = b; };
            foreach (var n in Codes(text)) yield return SetCode(leaf, from, length, n);
            yield break;
        }
        switch (leaf.Kind)
        {
            case Kind.Double:
                if (isNumber) yield return () => SetDouble(leaf, d);
                yield break;
            case Kind.Single:
                if (isNumber) yield return () => { var b = new byte[4]; BinaryPrimitives.WriteSingleLittleEndian(b, (float)d); leaf.Bytes = b; };
                yield break;
            case Kind.Text:
                yield return () => SetText(leaf, text);
                yield break;
            case Kind.Raw or Kind.Group or Kind.Present or Kind.Since or Kind.Before or Kind.Named or Kind.GuidRecord or Kind.RawToRecord or Kind.Tail:
                yield break;
            default:
                foreach (var n in Codes(text)) yield return () => leaf.Number = n;
                yield break;
        }
    }

    /// <summary>A code kept in the high bits of a number (the reader's <c>&gt;&gt; n</c>): the low bits are kept.</summary>
    static IEnumerable<Action> Shifted(Value leaf, int shift, string text)
    {
        var low = leaf.Number & ((1L << shift) - 1);
        foreach (var n in Codes(text)) yield return () => leaf.Number = low | (n << shift);
    }

    static Action SetCode(Value leaf, int from, int length, long n) => from < 0
        ? () => leaf.Number = n
        : () =>
        {
            var b = (byte[])leaf.Bytes.Clone();
            switch (length)
            {
                case 1: b[from] = unchecked((byte)n); break;
                case 2: BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(from), unchecked((short)n)); break;
                case 4: BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(from), unchecked((int)n)); break;
                default: BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(from), n); break;
            }
            leaf.Bytes = b;
        };

    /// <summary>The codes a word or a whole number may be kept as: the number itself; Yes and No as 1, -1 and 0; any other
    /// word as each small code in turn, kept only when the reader gives that word for it.</summary>
    static IEnumerable<long> Codes(string text)
    {
        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole)) { yield return whole; yield break; }
        // A colour by its word, as SAP2000's tables give it (SdbModel.Colors: P2's CPM-PLATE Cyan, 2026-12-14).
        if (SdbModel.Colors.FirstOrDefault(kv => kv.Value.Equals(text, StringComparison.OrdinalIgnoreCase)) is { Value: not null } colour) { yield return colour.Key; yield break; }
        // 0 where the file keeps the opposite (a plane section's incompatible modes), 2 and 3 where one number holds both ends of a frame (a named
        // release's start and end). -1 read as Yes there too, and SAP2000 took it for No (NPQ13, 2026-12-31), so it comes last.
        if (text == "Yes") { yield return 1; yield return 0; yield return 2; yield return 3; yield return -1; yield break; }
        if (text == "No") { yield return 0; yield return 1; yield return 2; yield break; } // 1 where the file keeps the opposite (a frame's load transfer)
        for (long n = -2; n <= 64; n++) yield return n;
    }

    // ---------------------------------------------------------------- restraints and rebar sizes

    /// <summary>The restraints SAP2000's saves showed with the code it keeps beside them: all six fixed (32) and the three
    /// translations pinned (33) (sap-writer x001, x003); a roller, U3 alone, 35, and U1 with U3 or U2 with U3, 31 (SAP2000 26.3's
    /// own underground section templates with holes and trucks: 96 rollers and 12 of the two others in three saves). The other
    /// mixes are its saves X1a to X1a6 of P1 (2026-12-22), and the code goes by the translations: all three with every rotation
    /// 32, all three otherwise 33 (111101, 111001), U3 alone 35 with rotations too (001110), one or two that hold U1 or U2 31
    /// (100000, 010000, 110000). Rotations alone (Y5a to Y5c, 2026-12-23): all three 34, one or two 31.</summary>
    static long? RestraintCode(bool[] r) => (r[0], r[1], r[2]) switch
    {
        (true, true, true) => r[3] && r[4] && r[5] ? 32 : 33,
        (false, false, true) => 35,
        (false, false, false) => r[3] && r[4] && r[5] ? 34 : r[3] || r[4] || r[5] ? 31 : null,
        _ => 31,
    };

    /// <summary>The last restraint taken out in this save: what a new one is copied from when every support went first (P01, 2026-12-24).</summary>
    Value? lastRestraint;

    /// <summary>Restrains a joint, or frees it, as PointObj.SetRestraint does: a fixed or pinned joint with no restraint gets a
    /// restraint record after the last one and the record's 1-based place (x001, x003); freeing a restrained joint takes its
    /// record out and every later joint's place moves down one (x002). Changing one restraint to another was not in the
    /// saves and is refused.</summary>
    public void SetRestraint(string joint, bool[] restrained)
    {
        if (restrained.Length != 6) throw new ArgumentException("A restraint is six switches: U1 U2 U3 R1 R2 R3.", nameof(restrained));
        Unlocked();
        var points = List("Points");
        var p = Find(points, JName, joint, "joint", "S_POINTOBJECTS", 3);
        var list = List("Restraints", create: true);
        var place = p.Items![JRestraint].Number;
        if (place > 0)
        {
            if (restrained.Any(x => x))
            {
                // big-test D03 (Model-B joint 76, fixed to pinned): the joint's record keeps its place, with the new switches
                // and code.
                var had = list[(int)place - 1];
                var code2 = RestraintCode(restrained) ?? throw Refused("a restraint that holds nothing");
                var sw = had.Field("Restrained")!.Items ?? throw NoTemplate("a restraint's six switches");
                for (var i = 0; i < 6; i++) sw[i].Number = restrained[i] ? 1 : 0;
                had.Items![3].Number = code2;
                return;
            }
            lastRestraint = list[(int)place - 1];
            list.RemoveAt((int)place - 1);
            p.Items[JRestraint].Number = 0;
            foreach (var other in points)
                if (other.Items?[JRestraint] is { Number: var n } f && n > place) f.Number = n - 1;
            Recount("Restraints");
            return;
        }
        if (!restrained.Any(x => x)) return;
        var code = RestraintCode(restrained) ?? throw Refused("a restraint that holds nothing");
        var template = list.LastOrDefault(r => Is(r, "TYRestraint", 1)) ?? lastRestraint ?? Shapes("Restraints").LastOrDefault(r => Is(r, "TYRestraint", 1)) ?? throw NoTemplate("a restraint");
        var record = Clone(template);
        record.Field("Point")!.Number = points.IndexOf(p) + 1;
        var switches = record.Field("Restrained")!.Items ?? throw NoTemplate("a restraint's six switches");
        for (var i = 0; i < 6; i++) switches[i].Number = restrained[i] ? 1 : 0;
        record.Items![3].Number = code;
        list.Add(record);
        Recount("Restraints");
        p.Items[JRestraint].Number = list.Count;
    }

    /// <summary>Adds a rebar size after the last one, as PropRebar.SetProp does (x016: #20, 0.000314 m2, 0.02 m).</summary>
    public void AddRebarSize(string name, double area, double diameter)
    {
        var sizes = List("RebarSizes");
        if (sizes.Any(r => r.Field("Name")?.Text == name)) throw new InvalidDataException($"The model already has a rebar size {name}.");
        var template = sizes.LastOrDefault(r => Is(r, "REBARARRAY", 2)) ?? throw NoTemplate("a rebar size");
        var r = Clone(template);
        SetText(r.Field("Name")!, name);
        r.Items![1].Number = 1;
        SetDouble(r.Field("Area")!, area);
        SetDouble(r.Field("Diameter")!, diameter);
        SetText(r.Field("Units")!, "");
        sizes.Add(r);
        Recount("RebarSizes");
    }

    /// <summary>The function types SAP2000 keeps in field 2 (Type) of a function record, by the Func.Func..SetUser call that
    /// makes a user function (sap-writer x034 to x037).</summary>
    static readonly Dictionary<string, int> FunctionTypes = new(StringComparer.OrdinalIgnoreCase) { ["RS"] = 1, ["TH"] = 2, ["PSD"] = 3, ["SS"] = 4 };

    /// <summary>Adds a user function given by its points, as Func.FuncTH/FuncPSD/FuncSS.SetUser do (sap-writer x035 time
    /// history TH2, x036 power spectral density PSD2, x037 steady state SS2). The record is a copy of the model's first
    /// function of the same type with the name set and byte 4 of field 6 set to 1, as SAP2000 sets it on a user
    /// function (x034 response spectrum RS2 likewise, with its damping ratio); the points go after the last ones in the TimeVaryings list, each holding the new function's place.
    /// With <paramref name="noPoints"/> it has none: a code's spectrum, whose curve SAP2000 works out (Q2).</summary>
    public void AddFunction(string name, string type, double[] x, double[] y, double? damping = null, bool noPoints = false)
    {
        if (damping is not null && !type.Equals("RS", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Only a response spectrum function has a damping ratio.");
        if (!FunctionTypes.TryGetValue(type, out var code)) throw Refused($"a function of type {type}; the saves showed {string.Join(", ", FunctionTypes.Keys)}");
        if (x.Length != y.Length || (x.Length == 0 && !noPoints)) throw new ArgumentException("A function needs the same number of X and value points, at least one.");
        var functions = List("Functions");
        if (functions.Any(f => f.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true))
            throw new InvalidDataException($"The model already has a function {name}.");
        var template = functions.FirstOrDefault(f => Is(f, "FUNCSHUNARRAY", 8) && f.Field("Type")?.Number == code) ?? throw NoTemplate($"a {type} function");
        var points = List("TimeVaryings");
        var point = points.LastOrDefault(p => Is(p, "TVARRAY", 1));
        if (point is null && !noPoints) throw NoTemplate("a function point");
        var fn = Clone(template);
        SetText(fn.Field("Name")!, name);
        var flags = fn.Items![6];
        if (flags.Kind != Kind.Raw || flags.Bytes.Length < 6) throw Refused("a function record of a shape not seen");
        var b = (byte[])flags.Bytes.Clone();
        b[4] = 1;
        flags.Bytes = b;
        if (damping is { } d) SetDouble(fn.Field("DampingRatio")!, d); // x034: RS2 at 0.05
        // The new function's auto seismic blocks start empty where the model's own functions hold values (x034 to x037,
        // the same in all four): NBCC95 bytes 4-7, 12-15 and the double at 16; IBC2003 the doubles at 12 and 20.
        Clear(fn.Field("NBCC95"), 56, (4, 4), (12, 4), (16, 8));
        Clear(fn.Field("IBC2003"), 212, (12, 8), (20, 8)); // 212 bytes since PR 460 (305 before, with the next 93)
        functions.Add(fn);
        Recount("Functions");
        var place = functions.Count;
        for (var i = 0; i < x.Length; i++)
        {
            var p = Clone(point!);
            p.Field("Function")!.Number = place;
            SetDouble(p.Field("X")!, x[i]);
            SetDouble(p.Field("Value")!, y[i]);
            points.Add(p);
        }
        Recount("TimeVaryings");
    }

    static void Clear(Value? block, int length, params (int At, int Count)[] spans)
    {
        if (block?.Items is not [{ Kind: Kind.Raw } raw] || raw.Bytes.Length != length) throw Refused("a function's auto seismic block of a shape not seen");
        var b = (byte[])raw.Bytes.Clone();
        foreach (var (at, count) in spans) Array.Clear(b, at, count);
        raw.Bytes = b;
    }

    // ---------------------------------------------------------------- materials from SAP2000's own library
    // SAP2000 26.3 fills a library material from its CSiMaterialLibrary*.xml files (in its "Property Libraries"
    // folder). The saves (pc-captures/sap-materials m010 to m041, 2026-12-04: United States, Europe, India, China and
    // Canada) show every value converted from the file's units to the model's kN and m by one factor per kind, to the
    // bit, and the rest of the record as the model's own library material of that type.

    /// <summary>The factors SAP2000 multiplies a library value by, per the file's units: stress, weight per volume and
    /// mass per volume (measured on 37, 11 and 11 values in kip and inch, 74, 21 and 21 in N and mm). A thermal
    /// coefficient in a kip and inch file is per degree F and is divided by 5/9 held as a 4-byte number; in an N and mm
    /// file it is kept as it is. A file in m and kN (New Zealand, Russia, Vietnam: sap-materials-2 n022, n023, n025 to n027,
    /// n030 to n037) is kept as it is in the kN and m model.</summary>
    static readonly Dictionary<(string Length, string Force), (double Stress, double Weight, double Mass, bool Fahrenheit)> LibraryUnits = new()
    {
        [("in", "Kip")] = (6894.7578895157785, 271447.1610045582, 10686896.102541663, true),
        [("mm", "N")] = (999.9999999999999, 999999.9999999998, 999999999.9999996, false),
        [("m", "kN")] = (1, 1, 1, false),
    };

    static readonly Dictionary<string, int> LibraryTypes = new(StringComparer.OrdinalIgnoreCase) { ["Steel"] = 1, ["Concrete"] = 2, ["Aluminum"] = 4, ["ColdFormed"] = 5, ["Rebar"] = 6, ["Tendon"] = 7 };

    /// <summary>Finds a material in SAP2000's library files in a folder: the material's own name, type, values, and the
    /// file's units.</summary>
    public static (string Name, int Type, Dictionary<string, string> Values, string Length, string Force) LibraryMaterial(string folder, string region, string standard, string grade)
    {
        foreach (var file in Directory.GetFiles(folder, "CSiMaterialLibrary*.xml"))
        {
            var doc = System.Xml.Linq.XDocument.Load(file);
            foreach (var reg in doc.Descendants().Where(e => e.Name.LocalName == "region" && (string?)e.Attribute("name") == region))
                foreach (var std in reg.Descendants().Where(e => e.Name.LocalName == "standard" && (string?)e.Attribute("name") == standard))
                    foreach (var m in std.Elements().Where(e => e.Name.LocalName == "material" && (string?)e.Attribute("grade") == grade))
                    {
                        var kind = (string?)m.Attribute("type") ?? "";
                        if (!LibraryTypes.TryGetValue(kind, out var type)) throw Refused($"a library material of type {kind}; the saves had steel, concrete, aluminum, cold formed, rebar and tendon");
                        return ((string?)m.Attribute("name") ?? grade, type, m.Elements().ToDictionary(e => e.Name.LocalName, e => e.Value.Trim()),
                            (string?)reg.Attribute("lengthUnits") ?? "", (string?)reg.Attribute("forceUnits") ?? "");
                    }
        }
        throw new InvalidDataException($"SAP2000's material library in {folder} has no {region} | {standard} | {grade}.");
    }

    /// <summary>Adds a material from SAP2000's library, as PropMaterial.AddMaterial does: the record is a copy of the
    /// model's last library material of the same type (or of the shapes file's), with the library's values. A name the
    /// model has already gets "-1" (m012: A992Fy50-1). The note is SAP2000's: region, standard, grade, "added" and the
    /// time. Returns the name given.</summary>
    public string AddLibraryMaterial(string folder, string region, string standard, string grade, long color, DateTime when)
    {
        Unlocked();
        var (libName, type, x, length, force) = LibraryMaterial(folder, region, standard, grade);
        if (!LibraryUnits.TryGetValue((length, force), out var units)) throw Refused($"a library file in {length} and {force}; only kip and inch, N and mm, and kN and m were in the saves");
        var materials = List("Materials");
        var name = libName;
        for (var k = 1; materials.Any(m => m.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true); k++) name = $"{libName}-{k}";
        static bool Library(Value m, int t) => Is(m, "S_Material", 2) && m.Field("Type")?.Number == t && m.Field("Guid")?.Text.Length > 0 && m.Field("Grade")?.Text.Length > 0;
        var template = materials.LastOrDefault(m => Library(m, type)) ?? (ShapesPart()?.Section(1).Field("Materials")?.Items ?? []).LastOrDefault(m => Library(m, type))
            // A steel's record has the aluminum and cold formed parts too, the same as theirs but for the strengths and curve (SC1e).
            ?? (type is 4 or 5 ? materials.LastOrDefault(m => Library(m, 1)) : null)
            ?? throw NoTemplate($"a library material of type {type} (give a file that has one)");
        var m = Clone(template);
        m.Field("Type")!.Number = type;
        double D(string key) => double.Parse(x.TryGetValue(key, out var t) ? t : throw new InvalidDataException($"The library's {libName} has no {key}."), CultureInfo.InvariantCulture);
        double Stress(string key) => D(key) * units.Stress;

        SetText(m.Field("Name")!, name);
        SetText(m.Field("Guid")!, Guid.NewGuid().ToString("D"));
        SetText(m.Field("Notes")!, $"{region} {standard} {grade} added {when.ToString("M/d/yyyy h:mm:ss tt", CultureInfo.InvariantCulture)}");
        m.Field("Color")!.Number = color;
        SetText(m.Field("Grade")!, grade);
        var temps = m.Field("Temperatures")!.Items;
        if (temps is not [{ } t0] || MoreTemperatures(m)) throw Refused("a material with more than one temperature");
        var e = D("modulusOfElasticity") * units.Stress;
        var u = D("poissonsRatio");
        var a = units.Fahrenheit ? D("coefficientOfThermalExpansion") / (double)(5f / 9f) : D("coefficientOfThermalExpansion");
        SetDouble(t0.Field("UnitWeight")!, D("weightDensity") * units.Weight);
        SetDouble(t0.Field("UnitMass")!, D("massDensity") * units.Mass);
        foreach (var (field, value) in new[] { ("E", e), ("G", e / (2 * (1 + u))), ("U", u), ("A", a) })
        {
            var list = t0.Field(field)!.Items ?? throw NoTemplate($"a material's {field}");
            if (list.Count < 3) throw NoTemplate($"a material's {field}");
            for (var i = 0; i < 3; i++) SetDouble(list[i], value);
        }
        switch (type)
        {
            case 1:
            {
                var st = m.Field("Steel")!;
                SetDouble(st.Field("Fy")!, Stress("minimumYieldStress"));
                SetDouble(st.Field("Fu")!, Stress("minimumTensileStress"));
                SetDouble(st.Field("EffFy")!, Stress("effectiveYieldStress"));
                SetDouble(st.Field("EffFu")!, Stress("effectiveTensileStress"));
                SetDouble(st.Field("StrainHardening")!, D("strainAtHardening"));
                SetDouble(st.Field("StrainMax")!, D("strainAtMaxStress"));
                SetDouble(st.Field("StrainRupture")!, D("strainAtRupture"));
                SetDouble(m.Field("YieldStress")!, Stress("effectiveYieldStress"));
                break;
            }
            case 2:
            {
                var c = m.Field("Concrete")!;
                if (x.GetValueOrDefault("isLightWeight") != "false") throw Refused("a lightweight library concrete; the saves had none");
                SetDouble(c.Field("Fc")!, Stress("compressiveStrength"));
                // m039 (Canada): a library concrete with no expected strength takes its strength.
                SetDouble(c.Field("EffFc")!, Stress(x.ContainsKey("expectedCompressiveStrength") ? "expectedCompressiveStrength" : "compressiveStrength"));
                SetDouble(c.Field("StrainAtFc")!, D("strainAtfc"));
                SetDouble(c.Field("UltimateStrain")!, D("strainAtUltimate"));
                break;
            }
            case 4:
            {
                // m024, m031, n021: the reader's names Fcy, Fty, Ftu hold the tensile ultimate, the tensile yield and
                // the compressive yield, in that order. YieldStress and the curve's unit are the compressive yield (n021,
                // 5052 H34: 24 ksi compressive, 26 tensile); with the compressive yield higher it could be the smaller
                // one instead, which no save showed, so that is refused. A library aluminum with no temper (n023,
                // Russia АД1М) has SAP2000's "~NothingString~" in both temper texts.
                var al = m.Field("Aluminum")!;
                var fcy = Stress("compressiveYieldStrength");
                var fty = Stress("tensileYieldStrength");
                if (fcy > fty) throw Refused("a library aluminum whose compressive yield is above its tensile yield; the saves had it equal or below");
                al.Field("AlloyType")!.Number = (long)D("aluminumType");
                SetText(al.Field("Alloy")!, x["aluminumAlloy"]);
                SetText(al.Field("Temper")!, x.GetValueOrDefault("temperDesignationAlpha", "~NothingString~"));
                SetText(al.Items![3], x.GetValueOrDefault("temperDesignationNumeric", "~NothingString~"));
                SetDouble(al.Field("Fcy")!, Stress("tensileUltimateStrength"));
                SetDouble(al.Field("Fty")!, fty);
                SetDouble(al.Field("Ftu")!, fcy);
                SetDouble(al.Field("Fsu")!, Stress("shearUltimateStrength"));
                SetDouble(m.Field("YieldStress")!, fcy);
                YieldCurve(m, e, fcy, fty, Stress("tensileUltimateStrength"));
                break;
            }
            case 5:
            {
                var cf = m.Field("ColdFormed")!;
                SetDouble(cf.Field("Fy")!, Stress("minimumYieldStress"));
                SetDouble(cf.Field("Fu")!, Stress("minimumTensileStress"));
                SetDouble(m.Field("YieldStress")!, Stress("minimumYieldStress"));
                YieldCurve(m, e, Stress("minimumYieldStress"), Stress("minimumYieldStress"), Stress("minimumTensileStress"));
                break;
            }
            case 6:
            {
                var r = m.Field("Rebar")!;
                SetDouble(r.Field("Fy")!, Stress("minimumYieldStress"));
                SetDouble(r.Field("Fu")!, Stress("minimumTensileStress"));
                SetDouble(r.Field("EffFy")!, Stress("expectedYieldStress"));
                SetDouble(r.Field("EffFu")!, Stress("expectedTensileStress"));
                SetDouble(r.Field("StrainHardening")!, D("strainAtHardening"));
                SetDouble(r.Field("StrainCap")!, D("strainAtUltimate"));
                SetDouble(m.Field("YieldStress")!, Stress("expectedYieldStress"));
                break;
            }
            case 7:
            {
                var td = m.Field("Tendon")!;
                SetDouble(td.Field("Fy")!, Stress("minimumYieldStress"));
                SetDouble(td.Field("Fu")!, Stress("minimumTensileStress"));
                td.Field("SSCurveOpt")!.Number = (long)D("tendonStressStrainCurveType");
                SetDouble(m.Field("YieldStress")!, Stress("minimumYieldStress"));
                break;
            }
        }
        materials.Add(m);
        Recount("Materials");
        return name;
    }

    /// <summary>The stress-strain curve SAP2000 keeps with an aluminum or cold formed material, as strain over the yield
    /// strain and stress over the yield stress (m019, m024, m031, m032): 13 points, the tension side 0, 1, then the
    /// strains 0.02, 0.05, 0.08 and 0.1 over Fy/E at 1, Fu/Fy, Fu/Fy and 1, and 10 further at 0; the compression side
    /// mirrors it. The point ids are SAP2000's own, the same in every save.</summary>
    static void YieldCurve(Value material, double e, double fy, double fy2, double fu)
    {
        var curve = material.Field("SSCurve");
        if (curve is not { Class: "S_SSCurve", Format: 3 } || curve.Field("PointIds") is not { } ids || curve.Field("Strain") is not { } strain || curve.Field("Stress") is not { } stress)
            throw NoTemplate("a material's stress-strain curve");
        // Strains are in yield strains (fy / E) and stresses in fy. fy2 is the tensile yield where it differs from fy
        // (n021 aluminum 5052 H34: 26 / 24 gives points B and E at 1.0833 and the last strain 0.1 / ey + 10 x 1.0833).
        var ey = fy / e;
        var r = fu / fy;
        var r1 = fy2 / fy;
        double[] ts = [0, r1, 0.02 / ey, 0.05 / ey, 0.08 / ey, 0.1 / ey, 0.1 / ey + 10 * r1];
        double[] tf = [0, r1, r1, r, r, r1, 0];
        var strains = ts.Skip(1).Reverse().Select(v => -v).Concat(ts).ToArray();
        var stresses = tf.Skip(1).Reverse().Select(v => -v).Concat(tf).ToArray();
        long[] pointIds = [0, -5, -4, -3, 0, -2, 1, 2, 0, 3, 4, 5, 0];
        var like = ids.Items is { Count: > 0 } has ? has[0] : throw NoTemplate("a material's stress-strain point ids");
        ids.Items = pointIds.Select(n => new Value { Kind = like.Kind, Number = n }).ToList();
        ids.Rows = 1; ids.Columns = 13;
        SetDoubles(strain, strains);
        SetDoubles(stress, stresses);
        curve.Items![0].Number = 13;
    }

    /// <summary>The values SAP2000 26.3 gives a material made with PropMaterial.SetMaterial and nothing else, per type, in
    /// a kN and m model (pc-captures/sap-materials m001 steel, m002 concrete, m006 rebar, m007 tendon): unit mass and
    /// weight, then E, G, U and A each for the three directions, then the type's own values and YieldStress.</summary>
    static readonly Dictionary<int, (double Mass, double Weight, double[] E, double[] G, double[] U, double[] A, (string Record, string Field, double Value)[] Own, double Yield)> UserMaterials = new()
    {
        [1] = (7.849047379959918, 76.97286394226478, [199947978.79595757, 199947978.79595757, 199947978.79595757], [76903068.76767598, 76903068.76767598, 76903068.76767598],
            [0.3, 0.3, 0.3], [1.1699999442100551E-05, 1.1699999442100551E-05, 1.1699999442100551E-05],
            [("Steel", "Fy", 344737.8944757889), ("Steel", "Fu", 448159.2628185256), ("Steel", "EffFy", 379211.6839233679), ("Steel", "EffFu", 492975.1891003782),
             ("Steel", "StrainHardening", 0.015), ("Steel", "StrainMax", 0.11), ("Steel", "StrainRupture", 0.17)], 379211.6839233679),
        [2] = (2.402769606110179, 23.56312161497901, [24855578.28476539, 24855578.28476539, 24855578.28476539], [10356490.951985579, 10356490.951985579, 10356490.951985579],
            [0.2, 0.2, 0.2], [9.899999527931235E-06, 9.899999527931235E-06, 9.899999527931235E-06],
            [("Concrete", "Fc", 27579.031558063114), ("Concrete", "EffFc", 27579.031558063114), ("Concrete", "StrainAtFc", 0.0022191422176620207), ("Concrete", "UltimateStrain", 0.005)], 414999.99999999994),
        // Other as SC1e's SC OTHER OWN (2026-12-23): a concrete's weight and elastic values, no coupled model, steel's record otherwise.
        // Its E is 3600 ksi; the saved file is in Tonf and m.
        [3] = (2.402769606110179, 23.56312161497901, [24821128.4022568, 24821128.4022568, 24821128.4022568], [10342136.834273668, 10342136.834273668, 10342136.834273668],
            [0.2, 0.2, 0.2], [9.899999527931235E-06, 9.899999527931235E-06, 9.899999527931235E-06], [], 414999.99999999994),
        // Aluminum and cold formed: SAP2000's library 6061 T6 and A653 SQ Grade 33 (SC1e). SetMaterial's own defaults are in no save.
        [4] = (2.7144716217, 26.6018216, [69637054.68, 69637054.68, 69637054.68], [26179343.86, 26179343.86, 26179343.86], [0.33, 0.33, 0.33],
            [2.3579998875618035E-05, 2.3579998875618035E-05, 2.3579998875618035E-05],
            [("Aluminum", "AlloyType", 1), ("Aluminum", "Fcy", 262000.7998), ("Aluminum", "Fty", 241316.5261), ("Aluminum", "Ftu", 241316.5261), ("Aluminum", "Fsu", 165474.1893)], 241316.5261),
        [5] = (7.849047379959918, 76.97286394226478, [203395357.7407835, 203395357.7407835, 203395357.7407835], [78228983.7464552, 78228983.7464552, 78228983.7464552], [0.3, 0.3, 0.3],
            [1.1699999442100551E-05, 1.1699999442100551E-05, 1.1699999442100551E-05],
            [("ColdFormed", "Fy", 227527.0103), ("ColdFormed", "Fu", 310264.1050)], 227527.0103),
        [6] = (7.849047379959918, 76.97286394226478, [199947978.79595757, 0, 0], [0, 0, 0], [0, 0, 0], [1.1699999442100551E-05, 0, 0],
            [("Rebar", "Fy", 413685.4733709467), ("Rebar", "Fu", 620528.2100564201), ("Rebar", "EffFy", 455054.02070804144), ("Rebar", "EffFu", 682581.0310620621),
             ("Rebar", "StrainHardening", 0.01), ("Rebar", "StrainCap", 0.09)], 455054.02070804144),
        [7] = (7.849047379959918, 76.97286394226478, [196500599.8511997, 196500599.8511997, 196500599.8511997], [0, 0, 0], [0, 0, 0],
            [1.1699999442100551E-05, 1.1699999442100551E-05, 1.1699999442100551E-05],
            [("Tendon", "Fy", 1689905.1587203173), ("Tendon", "Fu", 1861584.6301692603), ("Tendon", "SSCurveOpt", 2)], 1689905.1587203173),
    };

    /// <summary>What a kN/m2 and a kN/m3 are divided by to be in the file's own units, the Celsius degrees of one of its degrees the other way
    /// (1.8 in Fahrenheit) and gravity in its length. In kN, m and Tonf, m exactly as the saves have them.</summary>
    (double Stress, double Weight, double Degree, double Gravity) MaterialUnits()
    {
        var units = root.Field("StartUp")?.Items?[0].Number ?? 6;
        if (units is 6) return (1, 1, 1, MaterialGravity);
        if (units is 12) return (MaterialGravity, MaterialGravity, 1, MaterialGravity);
        var words = (SdbModel.Units.GetValueOrDefault(units) ?? throw Refused($"a material in a model whose units are {units}")).Split(',');
        var metre = SapPushover.Metre(string.Join(",", words));
        var force = words[0].Trim().ToUpperInvariant() switch { "LB" => 0.0044482216152605, "KIP" => 4.4482216152605, "N" => 0.001, "KGF" => MaterialGravity / 1000, "TONF" => MaterialGravity, _ => 1.0 };
        return (force * metre * metre, force * metre * metre * metre, words[2].Trim() == "F" ? 1.8 : 1, MaterialGravity * metre);
    }

    /// <summary>Adds a material with SAP2000's own defaults for its type, as PropMaterial.SetMaterial does (m001, m002,
    /// m006, m007): a copy of the model's last library material of that type with no GUID, note, grade or library
    /// factor (field 31), and the defaults above. SAP2000's defaults follow the model's units; only kN and m were in the
    /// saves, so a model in other units is refused. The engineer's own values are then set on it.</summary>
    public void AddUserMaterial(string name, int type, long color)
    {
        Unlocked();
        if (!UserMaterials.TryGetValue(type, out var d)) throw Refused($"a material of type {type}; the saves had steel (1), concrete (2), other (3), aluminum (4), cold formed (5), rebar (6) and tendon (7)");
        // big-test pile P09 (Tonf, m: units 12): a new steel has the kN values divided by the gravity SAP2000 uses
        // (9.80665019960652, the gravity SetWeightAndMass uses), with G worked out again as E / (2 (1 + U)) and the
        // expected strengths as 1.1 times the converted Fy and Fu.
        // Concrete, rebar and tendon in Tonf, m take the same division as steel (Model-B and the pile model's own Tonf
        // concretes are kept that way; Ahmed 2026-12-05: no refusals); only steel has the 1.1 expected strengths below.
        // Every other unit by the same rule since 2027-01-02 (Ahmed: no refused saves): f is a kN/m2 in the file's stress, fw a kN/m3 in its weight.
        var (f, fw, degree, gravity) = MaterialUnits();
        var materials = List("Materials");
        if (materials.Any(m => m.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true)) throw new InvalidDataException($"The model already has a material {name}.");
        var template = materials.LastOrDefault(m => Is(m, "S_Material", 2) && m.Field("Type")?.Number == type)
            ?? Shapes("Materials").LastOrDefault(m => Is(m, "S_Material", 2) && m.Field("Type")?.Number == type)
            // Every material's record has the parts of every type: SC1e's first steel holds the same aluminum and cold formed parts as its aluminum.
            ?? (type is 3 or 4 or 5 ? materials.LastOrDefault(m => Is(m, "S_Material", 2) && m.Field("Type")?.Number == 1) : null)
            ?? throw NoTemplate($"a material of type {type} (give a file that has one)");
        var mat = Clone(template);
        mat.Field("Type")!.Number = type;
        SetText(mat.Field("Name")!, name);
        SetText(mat.Field("Guid")!, "");
        SetText(mat.Field("Notes")!, "");
        SetText(mat.Field("Grade")!, "");
        mat.Field("Color")!.Number = color;
        if (mat.Items![31].Kind != Kind.Double) throw Refused("a material record of a shape not seen");
        SetDouble(mat.Items[31], 0);
        if (mat.Field("Temperatures")!.Items is not [{ } t0] || MoreTemperatures(mat)) throw Refused("a material with more than one temperature");
        SetDouble(t0.Field("UnitMass")!, d.Mass / fw * MaterialGravity / gravity);
        SetDouble(t0.Field("UnitWeight")!, d.Weight / fw);
        var e = d.E.Select(v => v / f).ToArray();
        var g = f == 1 ? d.G : d.G.Select((v, i) => v == 0 ? 0 : e[i] / (2 * (1 + d.U[i]))).ToArray();
        foreach (var (field, values) in new[] { ("E", e), ("G", g), ("U", d.U), ("A", degree == 1 ? d.A : d.A.Select(v => v / degree).ToArray()) })
            for (var i = 0; i < 3; i++) SetDouble(t0.Field(field)!.Items![i], values[i]);
        // One copied from a steel gets that part's own defaults back, as every material that is not a steel has them (SC1e).
        foreach (var (record, field, value) in type is 3 or 4 or 5 ? UserMaterials[1].Own.Concat(d.Own) : d.Own)
        {
            var own = mat.Field(record)!.Field(field)!;
            var stress = !field.StartsWith("Strain") && field != "UltimateStrain" && field is not ("SSCurveOpt" or "AlloyType");
            if (own.Kind == Kind.Double) SetDouble(own, stress ? value / f : value); else own.Number = (long)value;
        }
        SetDouble(mat.Field("YieldStress")!, d.Yield / f);
        if (type == 3) mat.Items[22].Number = 1; // no coupled model, though the steel it is copied from has von Mises (SC1e)
        if (type is 4 or 5)
        {
            var own = d.Own.ToDictionary(x => x.Field, x => x.Value / f);
            if (type == 4)
            {
                var al = mat.Field("Aluminum")!;
                SetText(al.Field("Alloy")!, "6061"); SetText(al.Field("Temper")!, "T"); SetText(al.Items![3], "6");
            }
            mat.Items[22].Number = 2; // von Mises, as both of SC1e's
            if (type == 4) YieldCurve(mat, e[0], own["Ftu"], own["Fty"], own["Fcy"]); else YieldCurve(mat, e[0], own["Fy"], own["Fy"], own["Fu"]);
        }
        if (f != 1 && type == 1)
        {
            var st = mat.Field("Steel")!;
            SetDouble(st.Field("EffFy")!, st.Field("Fy")!.Double * 1.1);
            SetDouble(st.Field("EffFu")!, st.Field("Fu")!.Double * 1.1);
            SetDouble(mat.Field("YieldStress")!, st.Field("EffFy")!.Double);
        }
        materials.Add(mat);
        Recount("Materials");
    }

    /// <summary>A material about to be given another type steps aside: the new one takes its name, then its place
    /// (<see cref="PutMaterialInPlace"/>).</summary>
    public void SetMaterialAside(string name) => SetText((List("Materials").Find(m => m.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no material {name}.")).Field("Name")!, "\u0001" + name);

    /// <summary>The new material, last in the list, in the place of the one set aside, without a GUID: sections and objects name a
    /// material by place, so they stay on it. SAP2000 did the same with SC1f's A992Fy50 made concrete (2026-12-23).</summary>
    public void PutMaterialInPlace(string name)
    {
        var materials = List("Materials");
        var at = materials.FindIndex(m => m.Field("Name")?.Text == "\u0001" + name);
        var made = materials[^1];
        if (at < 0 || made.Field("Name")?.Text != name) throw new InvalidDataException($"The model has no material {name} to change.");
        materials.RemoveAt(materials.Count - 1);
        materials[at] = made;
        Recount("Materials");
    }

    // ---------------------------------------------------------------- the engineer's own material values
    // pc-captures/sap-materials-2 (2026-12-04, SAP2000 26.3, a kN and m model): each call after SetMaterial (n001 to n009)
    // and on the model's own library material (n010 to n013) changes only the values below. The note, GUID, colour,
    // YieldStress, G and the second and third directions stay as they were.

    Value MaterialNamed(string name, int? type = null)
    {
        Unlocked();
        var m = List("Materials").FirstOrDefault(v => v.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no material {name}.");
        if (!Is(m, "S_Material", 2)) throw Refused($"material {name}, a {m.Class} of format {m.Format}");
        if (type is { } t && m.Field("Type")?.Number != t) throw Refused($"material {name} as type {t}; it is type {m.Field("Type")?.Number}");
        if (m.Field("Temperatures")!.Items is not [_] || MoreTemperatures(m)) throw Refused("a material with more than one temperature");
        return m;
    }

    /// <summary>A temperature-dependent material: its other temperatures' blocks follow the first (P4 save, 2026-12-14).
    /// Kept byte for byte, never edited: only the first temperature would change.</summary>
    static bool MoreTemperatures(Value m) => m.Field("MoreTemperatures")?.Items is { Count: > 0 };

    Value MaterialTemperature(Value m) => m.Field("Temperatures")!.Items![0];

    /// <summary>Sets an isotropic material's E, Poisson's ratio and thermal coefficient, as PropMaterial.SetMPIsotropic
    /// does (n001 steel, n006 concrete, n010 library 4000Psi): SAP2000 writes the first direction's E and A only and
    /// leaves G as it was. A new ratio writes U and G = E / (2 (1 + U)) (P1, 2026-12-14).</summary>
    public void SetMaterialIsotropic(string name, double e, double u, double a)
    {
        var m = MaterialNamed(name);
        if (m.Field("Type")?.Number is not (>= 1 and <= 5)) throw Refused($"SetMPIsotropic on a material of type {m.Field("Type")?.Number}; the saves had steel and concrete");
        var t0 = MaterialTemperature(m);
        // A new ratio: tonight's P1 save (2026-12-14) made CPM-C40 with SetMPIsotropic E 3100000, U 0.25 and SAP2000 kept
        // G12 1240000, E / (2 (1 + U)) exactly; so U and G are written together.
        if (t0.Field("U")!.Items![0].Double != u)
        {
            if (!(u > -1 && u < 0.5)) throw new ArgumentException($"Poisson's ratio {u} of {name} is not between -1 and 0.5.");
            SetDouble(t0.Field("U")!.Items![0], u);
            SetDouble(t0.Field("G")!.Items![0], e / (2 * (1 + u)));
        }
        SetDouble(t0.Field("E")!.Items![0], e);
        SetDouble(t0.Field("A")!.Items![0], a);
    }

    /// <summary>Sets a rebar's or tendon's E and thermal coefficient, as PropMaterial.SetMPUniaxial does (n007): the first
    /// direction's E and A of the first temperature, which every material type keeps alike (a tendon's too: every-option
    /// test 2026-12-15 refused CPM-TEND here as not a rebar).</summary>
    public void SetMaterialUniaxial(string name, double e, double a)
    {
        var m = MaterialNamed(name);
        if (m.Field("Type")?.Number is not (6 or 7)) throw Refused($"SetMPUniaxial on material {name} of type {m.Field("Type")?.Number}; only rebar and tendon are uniaxial");
        var t0 = MaterialTemperature(m);
        SetDouble(t0.Field("E")!.Items![0], e);
        SetDouble(t0.Field("A")!.Items![0], a);
    }

    /// <summary>The gravity SAP2000 26.3 turns weight into mass with in a kN and m model, measured to the bit on three
    /// saves (n002: 78.5 kN/m3, n003: 8 kN-s2/m4, n013: 25 kN/m3).</summary>
    const double MaterialGravity = 9.80665019960652;

    /// <summary>Sets a material's weight or mass per volume, as PropMaterial.SetWeightAndMass does: option 1 gives the
    /// weight and SAP2000 works out the mass (n002, n013), option 2 the mass and SAP2000 works out the weight (n003).
    /// Only a kN and m model was in the saves.</summary>
    public void SetMaterialWeightAndMass(string name, int option, double value)
    {
        var m = MaterialNamed(name);
        // Weight and mass are kept in the model's own units, so Tonf, m works the same way (pile P10, 2026-12-05).
        var gravity = MaterialUnits().Gravity;
        var t0 = MaterialTemperature(m);
        switch (option)
        {
            case 1: SetDouble(t0.Field("UnitWeight")!, value); SetDouble(t0.Field("UnitMass")!, value / gravity); break;
            case 2: SetDouble(t0.Field("UnitMass")!, value); SetDouble(t0.Field("UnitWeight")!, value * gravity); break;
            default: throw Refused($"SetWeightAndMass option {option}; 1 (weight) and 2 (mass) were in the saves");
        }
    }

    /// <summary>Sets a steel's strengths, as PropMaterial.SetOSteel_1 does (n004 and the library A992Fy50 in n012, with
    /// its curve values as they were): Fy, Fu and the expected Fy and Fu. YieldStress stays. sap-writer x010 gave the
    /// hysteresis type (2) and the strains at hardening, at the largest stress and at rupture too.</summary>
    public void SetSteelStrengths(string name, double fy, double fu, double effFy, double effFu,
        int? hysteresis = null, double? strainHardening = null, double? strainMax = null, double? strainRupture = null)
    {
        var st = MaterialNamed(name, 1).Field("Steel")!;
        SetDouble(st.Field("Fy")!, fy);
        SetDouble(st.Field("Fu")!, fu);
        SetDouble(st.Field("EffFy")!, effFy);
        SetDouble(st.Field("EffFu")!, effFu);
        if (hysteresis is { } h) st.Field("SSHysType")!.Number = h;
        if (strainHardening is { } s1) SetDouble(st.Field("StrainHardening")!, s1);
        if (strainMax is { } s2) SetDouble(st.Field("StrainMax")!, s2);
        if (strainRupture is { } s3) SetDouble(st.Field("StrainRupture")!, s3);
    }

    /// <summary>Sets a concrete's strength, as PropMaterial.SetOConcrete_1 does with its other values as they were (n005,
    /// and the library 4000Psi in n011): Fc, and the expected Fc with it. sap-writer x009 gave the strain at Fc (0.002)
    /// and the ultimate strain too.</summary>
    public void SetConcreteStrength(string name, double fc, double? strainAtFc = null, double? ultimateStrain = null)
    {
        var c = MaterialNamed(name, 2).Field("Concrete")!;
        SetDouble(c.Field("Fc")!, fc);
        SetDouble(c.Field("EffFc")!, fc);
        if (strainAtFc is { } s1) SetDouble(c.Field("StrainAtFc")!, s1);
        if (ultimateStrain is { } s2) SetDouble(c.Field("UltimateStrain")!, s2);
    }

    /// <summary>Sets a rebar's strengths, as PropMaterial.SetORebar_1 does with its curve values as they were (n008).</summary>
    public void SetRebarStrengths(string name, double fy, double fu, double effFy, double effFu)
    {
        var r = MaterialNamed(name, 6).Field("Rebar")!;
        SetDouble(r.Field("Fy")!, fy);
        SetDouble(r.Field("Fu")!, fu);
        SetDouble(r.Field("EffFy")!, effFy);
        SetDouble(r.Field("EffFu")!, effFu);
    }

    /// <summary>Sets a tendon's strengths, as PropMaterial.SetOTendon_1 does with its curve values as they were (n009).</summary>
    public void SetTendonStrengths(string name, double fy, double fu)
    {
        var t = MaterialNamed(name, 7).Field("Tendon")!;
        SetDouble(t.Field("Fy")!, fy);
        SetDouble(t.Field("Fu")!, fu);
    }

    /// <summary>Sets an aluminum's strengths where SAP2000 keeps them (SC1e, m024 and n021 have the names of the first and third
    /// exchanged), with its yield stress and curve, which follow the strengths as its library materials' do.</summary>
    public void SetAluminumStrengths(string name, double fcy, double fty, double ftu, double fsu)
    {
        var m = MaterialNamed(name, 4);
        var al = m.Field("Aluminum")!;
        SetDouble(al.Field("Ftu")!, fcy);
        SetDouble(al.Field("Fty")!, fty);
        SetDouble(al.Field("Fcy")!, ftu);
        SetDouble(al.Field("Fsu")!, fsu);
        SetDouble(m.Field("YieldStress")!, fcy);
        YieldCurve(m, MaterialTemperature(m).Field("E")!.Items![0].Double, fcy, fty, ftu);
    }

    /// <summary>Sets an aluminum's type and alloy: "6061-T6" is kept as 6061, T and 6 (SC1e).</summary>
    public void SetAluminumAlloy(string name, string type, string alloy)
    {
        var al = MaterialNamed(name, 4).Field("Aluminum")!;
        if (type.Length > 0) al.Field("AlloyType")!.Number = type switch { "Wrought" => 1, "Cast" => 2, _ => throw Refused($"aluminum type {type}; SAP2000 has Wrought and Cast") };
        if (alloy.Length == 0) return;
        var dash = alloy.IndexOf('-');
        var temper = dash < 0 ? "" : alloy[(dash + 1)..];
        var letters = temper.TakeWhile(char.IsLetter).Count();
        SetText(al.Field("Alloy")!, dash < 0 ? alloy : alloy[..dash]);
        SetText(al.Field("Temper")!, letters > 0 ? temper[..letters] : "~NothingString~");
        SetText(al.Items![3], temper.Length > letters ? temper[letters..] : "~NothingString~");
    }

    /// <summary>Sets a cold formed steel's strengths, with its yield stress and curve (SC1e).</summary>
    public void SetColdFormedStrengths(string name, double fy, double fu)
    {
        var m = MaterialNamed(name, 5);
        SetDouble(m.Field("ColdFormed")!.Field("Fy")!, fy);
        SetDouble(m.Field("ColdFormed")!.Field("Fu")!, fu);
        SetDouble(m.Field("YieldStress")!, fy);
        YieldCurve(m, MaterialTemperature(m).Field("E")!.Items![0].Double, fy, fy, fu);
    }

    /// <summary>Deletes a material nothing refers to, as PropMaterial.Delete does. The last material (sap-writer x015: tendon
    /// material A416Gr270, the last of four) goes and nothing else changes. A material before the last goes the same way
    /// (sap-cmd C07a to C07b, 2026-12-06: CPM-A deleted with CPM-B after it; CPM-B moves up one place), and every reference
    /// to a material after it drops by one, as SAP2000 renumbers them (sap-cmd2 D17a to D17b, 2026-12-06: CPM-A deleted
    /// with frame section CPM-SEC of CPM-B after it; the section's Material went from 8 to 7 and nothing else changed).
    /// The references renumbered are the ones the reader shows to be a material's 1-based place: a frame section's material
    /// (D17b) and its concrete rebar materials, an area section's material and rebar material, a solid property's material,
    /// and a frame's or area's material overwrite (0 there is none and stays). Any other field named as a material that
    /// refers to the deleted material or one after it is refused by its path, since those were not in the saves; so is a
    /// model with tendons or cables. Ahmed 2026-12-06: each kind of change in general, refusing only what no capture shows.</summary>
    public void DeleteMaterial(string name)
    {
        Unlocked();
        var materials = List("Materials");
        var m = materials.FirstOrDefault(v => v.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no material {name}.");
        var place = materials.IndexOf(m) + 1;
        foreach (var list in new[] { "Tendons", "TendonSections", "Cables", "CableSections" })
            if (root.Field(list)?.Items is { Count: > 0 }) throw Refused($"deleting a material in a model with {list}, whose references were not in the saves");

        // The known references: a whole-number field, or the four bytes from 4 of a frame's field 11 (an 8-byte field the
        // layout reads as a number; the reader takes the overwrite from those bytes, 11-extras).
        var known = new List<(string Path, Value Field, int At)>();
        void Field(string path, Value? v) { if (v is { Items: null, Kind: Kind.Int16 or Kind.Int32 or Kind.Int64 }) known.Add((path, v, -1)); }
        var sections = root.Field("FrameSections")?.Items ?? [];
        for (var i = 0; i < sections.Count; i++)
        {
            Field($"FrameSections[{i}].Material", sections[i].Field("Material"));
            // A Cover Plated I's plates keep a material each (Z3 CPM-CP1, 2026-12-23).
            if (sections[i].Field("Bridge")?.Field("Parts")?.Items is { } parts)
                for (var k = 0; k < parts.Count; k++) if (parts[k].Field("Material") is { Number: > 0 } pm) Field($"FrameSections[{i}].Parts[{k}].Material", pm);
            if (sections[i].Field("Concrete") is { Items: not null } c)
            {
                Field($"FrameSections[{i}].Concrete.RebarMatL", c.Field("RebarMatL"));
                Field($"FrameSections[{i}].Concrete.RebarMatC", c.Field("RebarMatC"));
            }
        }
        var shells = root.Field("ShellSections")?.Items ?? [];
        for (var i = 0; i < shells.Count; i++)
        {
            Field($"ShellSections[{i}].Material", shells[i].Field("Material"));
            Field($"ShellSections[{i}].RebarMaterial", shells[i].Field("RebarMaterial"));
            var layers = shells[i].Field("Layers")?.Items ?? [];
            for (var k = 0; k < layers.Count; k++) Field($"ShellSections[{i}].Layers[{k}].Material", layers[k].Field("Material"));
        }
        var solids = root.Field("SolidProperties")?.Items ?? [];
        for (var i = 0; i < solids.Count; i++) Field($"SolidProperties[{i}].Material", solids[i].Field("Material"));
        var frames = root.Field("Frames")?.Items ?? [];
        for (var i = 0; i < frames.Count; i++)
        {
            var block = frames[i].Items![11];
            if (block.Kind is not (Kind.Raw or Kind.Double) || block.Bytes.Length < 8) throw Refused($"deleting a material: frame {frames[i].Items![FName].Text}'s material overwrite is kept in a block not seen");
            known.Add(($"Frames[{i}].11", block, 4));
        }
        var areas = root.Field("Areas")?.Items ?? [];
        for (var i = 0; i < areas.Count; i++)
        {
            if (areas[i].Items![8] is not { Items: null, Kind: Kind.Int16 or Kind.Int32 or Kind.Int64 } overwrite)
                throw Refused($"deleting a material: area {areas[i].Items![AName].Text}'s material overwrite is kept in a field not seen");
            known.Add(($"Areas[{i}].8", overwrite, -1));
        }

        foreach (var (path, field) in SoilMaterials()) Field(path, field);

        long Of((string Path, Value Field, int At) r) => r.At < 0 ? r.Field.Number : BitConverter.ToInt32(r.Field.Bytes, r.At);
        if (known.FirstOrDefault(r => Of(r) == place) is { Path: not null } used) throw Refused($"deleting material {name}, which {used.Path} refers to");

        // Any other field named as a material, at the deleted place or after it, is a reference not seen renumbered.
        var skip = new HashSet<Value>(known.Where(r => r.At < 0).Select(r => r.Field), ReferenceEqualityComparer.Instance);
        string[] names = ["Material", "RebarMaterial", "RebarMatL", "RebarMatC", "Mat", "MatProp"];
        if (OtherReference(root, "", place, names, skip) is { } other)
            throw Refused($"deleting material {name}: {other} refers to it or to a material after it, and renumbering that reference was not in the saves");

        foreach (var r in known)
        {
            var at = Of(r);
            if (at <= place) continue;
            if (r.At < 0) r.Field.Number = at - 1;
            else
            {
                var b = (byte[])r.Field.Bytes.Clone();
                BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(r.At), (int)(at - 1));
                r.Field.Bytes = b;
            }
        }
        materials.RemoveAt(place - 1);
        Recount("Materials");
    }

    /// <summary>The path of a whole-number field with one of the names, not one of those skipped, holding the place or a
    /// later one; null when there is none.</summary>
    static string? OtherReference(Value v, string path, long place, string[] names, HashSet<Value> skip)
    {
        var items = v.Items ?? [];
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var at = v.Kind is Kind.Record or Kind.RecordNoFlag ? $"{path}{(path.Length > 0 ? "." : "")}{item.Name ?? i.ToString(CultureInfo.InvariantCulture)}" : $"{path}[{i}]";
            if (item.Items is null && item.Name is { } n && names.Contains(n) && item.Kind is Kind.Int32 or Kind.Int16 or Kind.Int64
                && item.Number >= place && !skip.Contains(item)) return at;
            if (OtherReference(item, at, place, names, skip) is { } found) return found;
        }
        return null;
    }

    /// <summary>Sets one project information item, as SapModel.SetProjectInfo does (sap-writer x038) and as the form does: the
    /// ProjectInfo record's first thirteen texts are the form's thirteen items in its order (save PI1, 2026-12-23).</summary>
    public void SetProjectInfo(string item, string text)
    {
        var field = CsiProMax.Model.ProjectInformation.SapItems.ToList().FindIndex(i => i.Equals(item, StringComparison.OrdinalIgnoreCase));
        if (field < 0) throw Refused($"the project information item {item}; SAP2000's are {string.Join(", ", CsiProMax.Model.ProjectInformation.SapItems)}");
        var info = root.Field("ProjectInfo");
        if (info is null || !Is(info, "S_ProjectInfo", 1) || info.Items!.Count <= field) throw NoTemplate("the project information");
        SetText(info.Items[field], text);
    }

    /// <summary>Puts the rows the user added to the project information (Add Row), in their order: a record each, and their
    /// number in the ProjectInfo record (save PI2, 2026-12-23).</summary>
    public void SetProjectInfoOwn(IReadOnlyList<(string Item, string Data)> rows)
    {
        var info = root.Field("ProjectInfo");
        if (info is null || !Is(info, "S_ProjectInfo", 1) || root.Field("ProjectInfoByUser") is not { } list) throw NoTemplate("the project information");
        SetList(list, rows.Select(r =>
        {
            var v = Blank("S_ProjectInfoByUser", 1);
            SetText(v.Items![0], r.Item); SetText(v.Items[1], r.Data);
            return v;
        }).ToList());
        info.Field("UserItems")!.Number = rows.Count;
    }

    // ---------------------------------------------------------------- frame and area assignments

    /// <summary>Releases a frame's end actions, as FrameObj.SetReleases does with no springs: each of the six actions (P V2 V3 T
    /// M2 M3) keeps 1 when released at I, 2 at J, 3 at both (sap-writer x045: M3 at both ends of frame 31) and 0 when held. Model-B
    /// as SAP2000 saved it has 64 frames released at I alone (T, M2 and M3, or M2 and M3), and 2 is J in SAP2000's named release
    /// sets, whose six numbers are the same (S01).</summary>
    public void SetFrameReleases(string frame, bool[] iEnd, bool[] jEnd)
    {
        if (iEnd.Length != 6 || jEnd.Length != 6) throw new ArgumentException("Releases are six switches per end: P V2 V3 T M2 M3.");
        Unlocked();
        var f = Find(List("Frames"), FName, frame, "frame", "S_LINEOBJECTS", 4);
        var codes = f.Items![FReleases].Items ?? throw NoTemplate("a frame's releases");
        if (codes.Count != 6 || codes.Any(c => c.Number is < 0 or > 3)) throw Refused($"frame {frame}'s releases, which hold codes not seen");
        for (var i = 0; i < 6; i++) codes[i].Number = (iEnd[i] ? 1 : 0) + (jEnd[i] ? 2 : 0);
    }

    /// <summary>The springs of a frame's partly fixed releases, as FrameObj.SetReleases keeps them (SAP2000 26.3's save X1c of
    /// P1, 2026-12-22: frame 214 with 100 on M2 and 200 on M3 at both ends): a record with the frame's place and a table of the
    /// six actions (P V2 V3 T M2 M3) by the two ends. All zeros take the record out.</summary>
    public void SetFrameFixity(string frame, double[] iEnd, double[] jEnd)
    {
        if (iEnd.Length != 6 || jEnd.Length != 6) throw new ArgumentException("Partial fixity is six springs per end: P V2 V3 T M2 M3.");
        Unlocked();
        var f = Find(List("Frames"), FName, frame, "frame", "S_LINEOBJECTS", 4);
        var codes = f.Items![FReleases].Items ?? throw NoTemplate("a frame's releases");
        for (var i = 0; i < 6; i++)
            if (iEnd[i] != 0 && (codes[i].Number & 1) == 0 || jEnd[i] != 0 && (codes[i].Number & 2) == 0) throw new InvalidDataException($"Frame {frame} has a spring on {"P V2 V3 T M2 M3".Split(' ')[i]}, which is not released at that end.");
        var place = FramePlace(frame);
        var had = root.Field("FrameFixities")?.Items?.FirstOrDefault(x => x.Field("Frame")?.Number == place);
        if (iEnd.Concat(jEnd).All(x => x == 0))
        {
            if (had is null) return;
            var all = root.Field("FrameFixities")!;
            all.Items!.Remove(had);
            if (all.Items.Count == 0) { all.Items = null; all.Rows = all.Columns = 0; } else Count(all);
            return;
        }
        var r = had ?? Blank("TYFFixity", 1);
        r.Items![0].Number = 1;
        r.Field("Frame")!.Number = place;
        var table = r.Field("Springs")!;
        table.Items = Enumerable.Range(0, 12).Select(k => { var d = new Value { Kind = Kind.Double, Bytes = new byte[8] }; SetDouble(d, (k % 2 == 0 ? iEnd : jEnd)[k / 2]); return d; }).ToList();
        (table.Rows, table.Columns) = (6, 2);
        if (had is null) Append("FrameFixities", r, "Frame", place, "partial fixity", atEnd: true);
    }

    /// <summary>Gives a frame end length offsets in metres and a rigid zone factor, as FrameObj.SetEndLengthOffset does
    /// with no automatic offsets (x049: 0.2 and 0.2 on the 6 m frame 31, factor 0.5): the block of field 17 keeps them as
    /// parts of the length from byte 3 and the factor from byte 19.</summary>
    public void SetFrameEndOffsets(string frame, double lengthI, double lengthJ, double rigidFactor, bool automatic = false)
    {
        Unlocked();
        var f = Find(List("Frames"), FName, frame, "frame", "S_LINEOBJECTS", 4);
        var block = f.Items![FOptions];
        if (block.Kind != Kind.Raw || block.Bytes.Length != 27) throw Refused($"frame {frame}'s end offsets, kept in a block not seen");
        var length = f.Items[FLength].Double;
        if (lengthI < 0 || lengthJ < 0 || lengthI + lengthJ >= length) throw Refused($"end offsets of {N(lengthI)} and {N(lengthJ)} on a frame {N(length)} long");
        var b = (byte[])block.Bytes.Clone();
        b[2] = automatic ? (byte)1 : (byte)0; // Automatic from Connectivity (CK2-insertion, 2026-12-31: frame 213)
        if (automatic) lengthI = lengthJ = 0;
        BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(3), lengthI / length);
        BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(11), lengthJ / length);
        BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(19), rigidFactor);
        block.Bytes = b;
    }

    /// <summary>Turns a frame's local axes 2 and 3 about axis 1 by an angle in degrees, as FrameObj.SetLocalAxes does on a
    /// frame not turned before (x047: 30 degrees on frame 31): the angle is kept in the first 8 bytes of field 34 and both axes
    /// tables turn, axis 2 to cos a2 + sin a3 and axis 3 to cos a3 - sin a2.</summary>
    public void SetFrameLocalAngle(string frame, double degrees)
    {
        Unlocked();
        var f = Find(List("Frames"), FName, frame, "frame", "S_LINEOBJECTS", 4);
        var block = f.Items![FAngle];
        if (block.Kind != Kind.Raw || block.Bytes.Length != 9) throw NoTemplate("a frame's local axes");
        if (block.Bytes[8] != 0) { SetLocalAxes("Frame", frame, degrees, AdvancedRow("Frame", f, PointName)); return; }
        var b = (byte[])block.Bytes.Clone();
        // One turned already turns by the difference (SAP2000 the same, 17 to -31 degrees: NPQ8 L1-loads-17, 2026-12-31).
        var had = BinaryPrimitives.ReadDoubleLittleEndian(b);
        BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(0), degrees);
        block.Bytes = b;
        degrees -= had;
        double c = Math.Cos(degrees * Math.PI / 180), s = Math.Sin(degrees * Math.PI / 180);
        foreach (var at in new[] { FAxes, FAxes2 })
        {
            var m = f.Items[at].Items ?? throw NoTemplate("a frame's local axes");
            // Rows X, Y, Z; columns axis 1, 2, 3.
            for (var row = 0; row < 3; row++)
            {
                double a2 = m[row * 3 + 1].Double, a3 = m[row * 3 + 2].Double;
                SetDouble(m[row * 3 + 1], c * a2 + s * a3);
                SetDouble(m[row * 3 + 2], c * a3 - s * a2);
            }
        }
    }

    /// <summary>Turns a level area's local axes 1 and 2 about Z by an angle in degrees, as AreaObj.SetLocalAxes does on an
    /// area not turned before (x051: 45 degrees on area 1): the angle is kept in the first 8 bytes of field 17 and both axes tables
    /// become cos -sin 0 / sin cos 0 / 0 0 1 by rows.</summary>
    public void SetAreaLocalAngle(string area, double degrees)
    {
        Unlocked();
        var areas = List("Areas");
        var a = Find(areas, AName, area, "area", "S_AREAOBJECTS", 8);
        var block = a.Items![AAngle];
        if (block.Kind != Kind.Raw || block.Bytes.Length != 9) throw NoTemplate("an area's local axes");
        if (block.Bytes[8] != 0) { SetLocalAxes("Area", area, degrees, AdvancedRow("Area", a, PointName)); return; }
        var b = (byte[])block.Bytes.Clone();
        var had = BinaryPrimitives.ReadDoubleLittleEndian(b);
        BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(0), degrees);
        block.Bytes = b;
        double c = Math.Cos(degrees * Math.PI / 180), s = Math.Sin(degrees * Math.PI / 180);
        // An area turned before is turned on by the difference: its axes stand where the old angle put them (NPQ8 L1, 17 to -31 degrees, 2026-12-31).
        double c2 = Math.Cos((degrees - had) * Math.PI / 180), s2 = Math.Sin((degrees - had) * Math.PI / 180);
        // Axes 1 and 2 turn about axis 3 (rows X, Y, Z; columns axis 1, 2, 3): axis 1 to c a1 + s a2, axis 2 to c a2 - s a1
        // with one rounding (a fused multiply-add), as SAP2000's bits show on sloping area 10 of Model-B at 30 and 45 degrees
        // (D04, D12, 2026-12-05) and on level area 1 at 45 (x051).
        foreach (var at in new[] { AAxes, AAxes2 })
        {
            var m = a.Items[at].Items ?? throw NoTemplate("an area's local axes");
            if (m.Count != 9) throw NoTemplate("an area's local axes");
            if (m[8].Double == 1)
            {
                // A level area: cos -sin 0 / sin cos 0 / 0 0 1 by rows, with +0 where the turn would give -0 (x051).
                double[] turned = [c, -s, 0, s, c, 0, 0, 0, 1];
                for (var i = 0; i < 9; i++) SetDouble(m[i], turned[i]);
                continue;
            }
            for (var row = 0; row < 3; row++)
            {
                double a1 = m[row * 3].Double, a2 = m[row * 3 + 1].Double;
                SetDouble(m[row * 3], c2 * a1 + s2 * a2);
                SetDouble(m[row * 3 + 1], Math.FusedMultiplyAdd(c2, a2, -(s2 * a1)));
            }
        }
    }

    // ---------------------------------------------------------------- concrete section rebar

    Value ConcreteData(string section)
    {
        var s = List("FrameSections").FirstOrDefault(x => x.Field("Name")?.Text == section) ?? throw new InvalidDataException($"The model has no frame section {section}.");
        return s.Field("Concrete") is { Class: "S_CP", Format: 1, Items: not null } c ? c : throw Refused($"rebar of section {section}, which has no concrete data as the saves showed");
    }

    long RebarSize(string name)
    {
        var place = List("RebarSizes").FindIndex(r => r.Field("Name")?.Text == name);
        return place >= 0 ? place + 1 : throw new InvalidDataException($"The model has no rebar size {name}.");
    }

    long MaterialPlace(string name)
    {
        var place = List("Materials").FindIndex(r => r.Field("Name")?.Text == name);
        return place >= 0 ? place + 1 : throw new InvalidDataException($"The model has no material {name}.");
    }

    /// <summary>Makes a concrete section a beam with its top and bottom covers and its rebar areas, as PropFrame.SetRebarBeam does
    /// (sap-writer x017: BM300x700, 0.04 and 0.04, no areas; P1 LONGITUDAL BEAMS, 0.071 and 0.083 with four areas, 2026-12-14):
    /// the design type field becomes 2 (a beam), the areas go top and bottom at the left end, then at the right one, and the
    /// column data the section had stays.</summary>
    public void SetBeamRebar(string section, string longitudinal, string confinement, double coverTop, double coverBottom, (double TopLeft, double BottomLeft, double TopRight, double BottomRight) areas = default)
    {
        Unlocked();
        var c = ConcreteData(section);
        c.Field("RebarMatL")!.Number = MaterialPlace(longitudinal);
        c.Field("RebarMatC")!.Number = MaterialPlace(confinement);
        c.Items![3].Number = 2;
        SetDouble(c.Items[4], coverTop);
        SetDouble(c.Items[5], coverBottom);
        SetDouble(c.Items[6], areas.TopLeft); SetDouble(c.Items[7], areas.BottomLeft);
        SetDouble(c.Items[8], areas.TopRight); SetDouble(c.Items[9], areas.BottomRight);
    }

    /// <summary>Gives a concrete column rectangular rebar with ties, as PropFrame.SetRebarColumn does (x018: COL600, cover
    /// 0.04, 4 and 4 bars of #9, #4 ties at 0.15 with 2 and 2 legs, to be checked): the design type field becomes 1 (a
    /// column), the last switch 1 to be designed and 0 to be checked.</summary>
    public void SetColumnRebar(string section, string longitudinal, string confinement, double cover, long bars3, long bars2,
        string barSize, string tieSize, double tieSpacing, long tieLegs2, long tieLegs3, bool toBeDesigned)
    {
        Unlocked();
        var c = ConcreteData(section);
        c.Field("RebarMatL")!.Number = MaterialPlace(longitudinal);
        c.Field("RebarMatC")!.Number = MaterialPlace(confinement);
        RebarArrangement(section, c, circular: false, spiral: false);
        c.Items![3].Number = 1;
        SetDouble(c.Field("Cover")!, cover);
        c.Field("NumBars3Dir")!.Number = bars3;
        c.Field("NumBars2Dir")!.Number = bars2;
        c.Items[16].Number = toBeDesigned ? 1 : 0;
        c.Field("BarSizeL")!.Number = RebarSize(barSize);
        c.Field("BarSizeC")!.Number = RebarSize(tieSize);
        SetDouble(c.Field("SpacingC")!, tieSpacing);
        c.Field("NumCBars2")!.Number = tieLegs2;
        c.Field("NumCBars3")!.Number = tieLegs3;
    }

    /// <summary>Gives a circular concrete column its rebar with ties, as PropFrame.SetRebarColumn does (P21b from P21a,
    /// pc-captures/sap-forms/P21 2026-12-16: CPM-CC, a 1.3 m circle, cover 0.05, 16 bars of #9, #4 ties at 0.2, to be
    /// checked): the design type field becomes 1 (a column), the last switch 1 to be designed and 0 to be checked.</summary>
    public void SetCircularColumnRebar(string section, string longitudinal, string confinement, double cover, long bars,
        string barSize, string tieSize, double tieSpacing, bool toBeDesigned, bool spiral = false)
    {
        Unlocked();
        var c = ConcreteData(section);
        RebarArrangement(section, c, circular: true, spiral);
        c.Field("RebarMatL")!.Number = MaterialPlace(longitudinal);
        c.Field("RebarMatC")!.Number = MaterialPlace(confinement);
        c.Items![3].Number = 1;
        SetDouble(c.Field("Cover")!, cover);
        c.Field("NumBarsCirc")!.Number = bars;
        c.Items[16].Number = toBeDesigned ? 1 : 0;
        c.Field("BarSizeL")!.Number = RebarSize(barSize);
        c.Field("BarSizeC")!.Number = RebarSize(tieSize);
        SetDouble(c.Field("SpacingC")!, tieSpacing);
    }

    // ---------------------------------------------------------------- area sections

    /// <summary>Adds a shell section after the last one, a copy of another with a new name and thickness (membrane and
    /// bending the same), as PropArea.SetShell_1 does for a section of the same shell type and material (sap-writer x006,
    /// x007: SLAB250 like SLAB200, 0.25 m; SAP2000 kept the material and every modifier of the copy). SAP2000 picks a
    /// colour of its own for a section given none, so the colour is asked for (a Windows BGR number).</summary>
    public void AddShellSection(string name, string like, double thickness, long color, string? material = null)
        => AddShellSection(name, like, null, thickness, thickness, color, material);

    /// <summary>SAP2000's code of each shell type in a SHELLSECTIONARRAY@1 record (its Type field) and its DrillDOF
    /// (field 28), from SAP2000's P15a (pc-captures/sap-forms/P15, 2026-12-15: CPM-PLATE, CPM-STHK, CPM-MEMB, CPM-STHK2 made
    /// by PropArea.SetShell_1 beside P01's Shell-Thin SLAB 350 MM). Plate-Thin is DB-S3Y and DB-S3N's; Shell-Thin, Shell-Thick and
    /// Membrane without the drilling freedom are DB-S1N, DB-S2N and DB-S5N's, with 0 there (2026-12-23).</summary>
    public static readonly IReadOnlyDictionary<string, (int Code, int Drill)> ShellTypes = new Dictionary<string, (int, int)>
    {
        ["Shell-Thin"] = (4, 1), ["Shell-Thick"] = (1, 1), ["Membrane"] = (2, 1), ["Plate-Thin"] = (6, 0), ["Plate-Thick"] = (3, 0), ["Shell-Layered"] = (7, 0), // its layers: SetShellLayers (S09)
    };

    /// <summary>Adds a shell section after the last one, a copy of another of any learnt shell type given the new type
    /// (null: the copy's own), membrane and bending thicknesses, colour and material, as PropArea.SetShell_1 does (P15a:
    /// only Name, GUID and notes cleared, Material, Type, the two thicknesses, Color and DrillDOF differ from the copy). No
    /// colour keeps the copy's.</summary>
    public void AddShellSection(string name, string like, string? type, double thickness, double bendThick, long? color, string? material = null, bool? drill = null)
    {
        var shells = List("ShellSections");
        if (shells.Any(x => x.Field("Name")?.Text == name)) throw new InvalidDataException($"The model already has an area section {name}.");
        var template = shells.FirstOrDefault(x => x.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no area section {like}.");
        if (!Is(template, "SHELLSECTIONARRAY", 1)) throw Refused($"an area section like {like}, a {template.Class} of format {template.Format}");
        var copy = Fresh(template);
        SetText(copy.Field("Name")!, name);
        SetDouble(copy.Field("Thickness")!, thickness);
        SetDouble(copy.Field("BendThick")!, bendThick);
        if (type is not null)
        {
            var (code, drilling) = ShellTypes.TryGetValue(type, out var t) ? t : throw Refused($"a {type} shell section (no SAP2000 26.3 save shows one made)");
            if (code != template.Field("Type")!.Number && !ShellTypes.Values.Any(x => x.Code == template.Field("Type")!.Number && x.Drill >= template.Field("DrillDOF")!.Number))
                throw Refused($"a {type} shell section like {like}, whose shell type code {template.Field("Type")!.Number} is not learnt");
            copy.Field("Type")!.Number = code;
            copy.Field("DrillDOF")!.Number = drilling;
            if (code != 7 && copy.Field("Layers") is { Items: not null } layers) { layers.Items = null; layers.Rows = layers.Columns = 0; copy.Field("NumLayers")!.Number = 0; }
        }
        if (drill is { } on && copy.Field("Type")!.Number is 4 or 1 or 2) copy.Field("DrillDOF")!.Number = on ? 1 : 0;
        SetMaterialOf(copy, material);
        SetText(copy.Items![1], ""); // PropArea.SetShell_1 gives no GUID (Model-B Q11)
        SetText(copy.Field("Notes")!, ""); // nor notes (P15a)
        if (color is { } c) copy.Field("Color")!.Number = c;
        shells.Add(copy);
        Recount("ShellSections");
    }

    /// <summary>Gives an area another area section, as AreaObj.SetProperty does (x007).</summary>
    public void SetAreaSection(string area, string section)
    {
        Unlocked();
        var a = Find(List("Areas"), AName, area, "area", "S_AREAOBJECTS", 8);
        // SAP2000's None (P1 2026-12-14, area 62 beside P01): place 0, nothing else changed.
        if (section.Equals("None", StringComparison.OrdinalIgnoreCase)) { a.Items![ASection].Number = 0; return; }
        var place = List("ShellSections").FindIndex(x => x.Field("Name")?.Text == section);
        if (place < 0) throw new InvalidDataException($"The model has no area section {section}.");
        a.Items![ASection].Number = place + 1;
    }

    // ---------------------------------------------------------------- modal cases and mass sources

    /// <summary>Adds an eigen modal case after the last case, a copy of a modal case of the model with its number of modes,
    /// as LoadCases.ModalEigen.SetCase and SetNumberModes do (sap-writer x026: MODAL2 with 20 and 1 modes): no name of
    /// a pattern beside it (Name2 empty, field 5 0), no run block, its own place.</summary>
    public void AddModalCase(string name, string like, int maxModes, int minModes, bool ritz = false)
    {
        Unlocked();
        var cases = List("LoadCases");
        if (cases.Any(c => c.Field("Name")?.Text == name)) throw new InvalidDataException($"The model already has a load case {name}.");
        var template = cases.FirstOrDefault(c => c.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no load case {like}.");
        if (!Is(template, "ANALYSISCASEARRAY", 9) || template.Field("Type")!.Number != 3) throw Refused($"a modal case like {like}, which is not a modal case");
        var control = template.Field("SolutionControl") is { Class: "SOLUTIONCONTROLARRAY", Format: 5, Items: [{ Kind: Kind.Raw } raw] } ? raw : throw NoTemplate("a modal case's solution control");
        if (BinaryPrimitives.ReadInt32LittleEndian(control.Bytes.AsSpan(8)) is not (1 or 2)) throw Refused($"a modal case like {like}, which is neither an eigen nor a Ritz case");
        if (minModes < 1 || maxModes < minModes) throw Refused($"{minModes} to {maxModes} modes");
        // Each design limit state that lists every case takes an entry of 0 and 0 (P17a CPM-MOD); an empty list stays empty.
        var states = LimitStateLists();
        var c = Fresh(template);
        SetText(c.Field("Name")!, name);
        SetText(c.Field("Name2")!, "");
        c.Items![5].Number = 0;
        var sc = c.Field("SolutionControl")!.Items![0];
        var b = (byte[])sc.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(0), maxModes);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), minModes);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(8), ritz ? 2 : 1); // W9's MOD-ST and RITZ-ST differ in this alone
        sc.Bytes = b;
        var bytes = CaseBytes(c);
        Array.Clear(bytes, CaseHasResults, CaseRunEnd - CaseHasResults);
        Array.Clear(bytes, CaseRunId, 4);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CasePlace), cases.Count);
        cases.Add(c);
        Recount("LoadCases");
        AddLimitStateEntries(states);
    }

    /// <summary>Adds a mass source after the last one, as SourceMass.SetMassSource does (x032: MSSRC2 from elements,
    /// added masses and DEAD 1 + LIVE 0.25, made the default). A new default takes the old one's place in every load case
    /// that used it (field 7, the 1-based place).</summary>
    public void AddMassSource(string name, bool elements, bool masses, IReadOnlyList<(string Pattern, double Factor)> loads, bool makeDefault, bool? useLoads = null)
    {
        Unlocked();
        var sources = List("MassSources");
        if (sources.Any(m => m.Field("Name")?.Text == name)) throw new InvalidDataException($"The model already has a mass source {name}.");
        var template = sources.FirstOrDefault(m => Is(m, "S_MassSource", 1)) ?? throw NoTemplate("a mass source");
        var patterns = List("LoadPatterns");
        var m = Clone(template);
        SetText(m.Field("Name")!, name);
        m.Field("Elements")!.Number = elements ? 1 : 0;
        m.Field("Masses")!.Number = masses ? 1 : 0;
        // "Specified load patterns" ticked with none in the list, or patterns in the list and not ticked: the tick is its own place.
        m.Field("Loads")!.Number = useLoads ?? loads.Count > 0 ? 1 : 0;
        m.Field("NumLoads")!.Number = loads.Count;
        var places = loads.Select(l =>
        {
            var p = patterns.FindIndex(x => x.Field("Name")?.Text == l.Pattern);
            return p >= 0 ? (long)p + 1 : throw new InvalidDataException($"The model has no load pattern {l.Pattern}.");
        }).ToList();
        // The lists keep 4-byte places and 8-byte factors (x032); an empty list is none.
        var pl = m.Field("LoadPatterns")!;
        var sf = m.Field("ScaleFactors")!;
        if (loads.Count == 0) { pl.Items = null; sf.Items = null; pl.Rows = pl.Columns = sf.Rows = sf.Columns = 0; }
        else
        {
            pl.Items = places.Select(n => new Value { Kind = Kind.Int32, Number = n }).ToList();
            sf.Items = loads.Select(l => { var v = new Value { Kind = Kind.Double }; SetDouble(v, l.Factor); return v; }).ToList();
            Count(pl);
            Count(sf);
        }
        var oldDefault = sources.FindIndex(x => x.Field("IsDefault")?.Number == 1) + 1;
        m.Field("IsDefault")!.Number = makeDefault ? 1 : 0;
        sources.Add(m);
        Recount("MassSources");
        if (!makeDefault) return;
        if (oldDefault > 0) sources[oldDefault - 1].Field("IsDefault")!.Number = 0;
        foreach (var c in List("LoadCases"))
            if (c.Items?[7] is { } used && used.Number == oldDefault) used.Number = sources.Count;
    }

    // ---------------------------------------------------------------- combinations

    /// <summary>Adds a combination after the last one, as RespCombo.Add and SetCaseList do: linear (x028: COMB2 = 1.2 DEAD +
    /// 1.6 LIVE) or envelope (x029: ENV1 of case DEAD and combination COMB1). The record is a copy of a combination with no
    /// design flags and no results (the base's COMB1); each entry names a load case or, in an envelope, a combination.</summary>
    public void AddCombination(string name, bool envelope, IReadOnlyList<(string Name, bool IsCombination, double Factor)> entries) => AddCombination(name, envelope ? 1 : 0, entries);

    /// <summary>The combination types by their number in the file: 2 to 4 as S07 saved CB-ABS, CB-SRSS and CB-RNG (SAP2000 26.3,
    /// 2026-12-22). They are an envelope's record with the type's number, field 22 at 1 and field 28 at 0 (1 for Range Add).</summary>
    internal static readonly string[] ComboTypes = ["Linear Add", "Envelope", "Abs Add", "SRSS", "Range Add"];

    /// <summary><see cref="AddCombination(string, bool, IReadOnlyList{ValueTuple{string, bool, double}})"/> for any of <see cref="ComboTypes"/>.</summary>
    public void AddCombination(string name, int type, IReadOnlyList<(string Name, bool IsCombination, double Factor)> entries)
    {
        if (type is < 0 or > 4) throw Refused($"combination {name} of type {type}");
        var envelope = type > 0;
        Unlocked();
        if (entries.Count == 0) throw Refused("a combination with nothing in it");
        var combos = List("Combinations", create: true);
        if (combos.Any(c => c.Field("Name")?.Text == name)) throw new InvalidDataException($"The model already has a combination {name}.");
        var cases = List("LoadCases");
        if (cases.Any(c => c.Field("Name")?.Text == name)) throw Refused($"a combination named {name}, which a load case is named already");
        // Since PR 473 the reader puts an empty text at field 3 and Type after it, so an envelope reads 1; the layout before
        // read the same bytes as one number, 256. The template must have that text empty (the base's COMB1 does).
        // The first combination of a file is SAP2000's own one that the shipped file holds (its new model has none, 2027-01-01).
        var template = combos.Concat(FirstCombinations()).FirstOrDefault(c => Is(c, "COMBOARRAY", 4) && c.Field("Type")!.Number == 0
                && (c.Items![3].Kind != Kind.Text || c.Items[3].Bytes.Length == 0)
                && Enumerable.Range(7, 9).All(i => c.Items![i].Number == 0) && c.Items![26].Number == 1 && c.Field("Cases")?.Items is { Count: > 0 })
            ?? throw NoTemplate("a linear combination with no design flags and no results");
        var c = Fresh(template);
        SetText(c.Field("Name")!, name);
        if (type > 1 && c.Items![3].Kind != Kind.Text) throw NoTemplate("a combination record of the shape SAP2000 26.3 saved");
        c.Field("Type")!.Number = envelope ? (c.Items![3].Kind == Kind.Text ? type : 256) : 0;
        ComboEntries(c, entries);
        // big-test pile P18 (BT-COMB = 1.4 DEAD in a model whose combinations carry design flags): a new combination has
        // field 16 at 0 and field 22 at the largest case type among its cases, as SetCaseLoads keeps it.
        if (c.Items![16].Kind is Kind.Int32 or Kind.Int16 or Kind.Byte) c.Items[16].Number = 0;
        if (type > 1) { c.Items[8].Number = 0; c.Items[28].Number = type == 4 && !HasSpectrum(c) ? 1 : 0; }
        combos.Add(c);
        Recount("Combinations");
    }

    /// <summary>The concrete rectangle of the shipped file (Seeds/blank-sap2000.sdb), for a file with none to copy; its lengths go in the file's own unit.</summary>
    internal const string SpareRectangle = "~Rectangular column";

    /// <summary>Runs <paramref name="add"/>, which copies <see cref="SpareRectangle"/>, with that record in the model, its bars of <paramref name="bars"/>; it is out again after.</summary>
    internal void WithSpareRectangle(string bars, Action add)
    {
        var spare = BlankFiles.Shipped("sap2000") is { } bytes && ProgramModel.Open(ProgramFile.Read(bytes)) is var start && start.Version == ProvenVersion
            ? start.Section(1).Field("FrameSections")!.Items!.Find(x => x.Field("Name")?.Text == SpareRectangle) : null;
        if (spare?.Field("Concrete") is not { } concrete) throw NoTemplate("a concrete rectangle");
        concrete.Field("RebarMatL")!.Number = concrete.Field("RebarMatC")!.Number = bars.Length == 0 ? 0 : MaterialPlace(bars);
        if (FoundationUnits(root).Length is var metre && metre != 1)
        {
            foreach (var k in new[] { 4, 5, 12, 19 }) SetDouble(concrete.Items![k], concrete.Items[k].Double * metre); // its covers and the spacing of its ties
            foreach (var layout in spare.Field("Tendons")?.Items ?? [])
                foreach (var v in layout.Items!.Skip(5).Take(14).Where(v => v.Kind == Kind.Double)) SetDouble(v, v.Double * metre);
        }
        var sections = List("FrameSections", create: true);
        sections.Add(spare);
        try { add(); } finally { sections.Remove(spare); Recount("FrameSections"); }
    }

    /// <summary>The area section of the shipped file, a thin shell, for a file with no area section to copy (CSI's own frame examples, 2027-01-02).</summary>
    internal const string SpareShell = "~Shell";

    /// <summary>Runs <paramref name="add"/>, which copies <see cref="SpareShell"/>, with that record in the model; it is out again after.</summary>
    internal void WithSpareShell(double thickness, Action add)
    {
        var spare = BlankFiles.Shipped("sap2000") is { } bytes ? ProgramModel.Open(ProgramFile.Read(bytes)).Section(1).Field("ShellSections")?.Items?.Find(x => Is(x, "SHELLSECTIONARRAY", 1) && x.Field("Type")!.Number == 4) : null;
        if (spare is null) throw NoTemplate("an area section");
        SetText(spare.Field("Name")!, SpareShell);
        if (spare.Items!.Count > 32 && spare.Items[32].Items is { Count: > 1 } time && time[1].Kind == Kind.Double) SetDouble(time[1], thickness);
        var shells = List("ShellSections", create: true);
        shells.Add(spare);
        try { add(); } finally { shells.Remove(spare); Recount("ShellSections"); }
    }

    List<Value> FirstCombinations() => BlankFiles.Shipped("sap2000") is { } bytes && ProgramModel.Open(ProgramFile.Read(bytes)) is var start && start.Version == ProvenVersion
        && start.Section(1).Field("Combinations")?.Items is { } held ? held : [];

    /// <summary>Whether a combination envelopes: any type but Linear Add, or a linear one that takes in such a combination.</summary>
    bool Envelopes(Value combo) => combo.Field("Type")!.Number != 0 || (combo.Field("Cases")?.Items ?? []).Any(e => e.Items![0].Number == 1 && Envelopes(List("Combinations")[(int)e.Field("Case")!.Number - 1]));

    /// <summary>Whether a response spectrum case is in a combination, itself or through another combination.</summary>
    bool HasSpectrum(Value combo) => (combo.Field("Cases")?.Items ?? []).Any(e => e.Items![0].Number == 1
        ? HasSpectrum(List("Combinations")[(int)e.Field("Case")!.Number - 1]) : List("LoadCases")[(int)e.Field("Case")!.Number - 1].Field("Type")?.Number == 4);

    /// <summary>Gives a combination its load cases and combinations, in any type of combination, as SAP2000 26.3 keeps them in all 225
    /// of Model-B's and in V2's CB-ABS, CB-SRSS and CB-RNG (2026-12-22): an entry's third number is 4 in a combination that is not
    /// Linear Add, and in a linear one 0 for a case, 1 for a Linear Add combination and 4 for one of another type (a Linear Add one that takes in an
    /// Envelope is 1: SAP2000 put NP4 A07's 4 back to 1, 2026-12-23, and Model-B has none); its fifth is
    /// -1 for a combination. Field 22 is the largest design type among them, field 23's middle byte whether it envelopes, field
    /// 24 is 1 for a linear combination of load cases only. A response spectrum case counts as enveloping (its entry's third
    /// number is 4 in any combination, and fields 24 and 28 are 0 even where it comes in through another combination), field
    /// 18 is 1 where one is named directly, and field 21 is 1 with a Quake case and 2 with a Wind case named directly: what
    /// SAP2000 put there itself on opening the Engine's files (EN4, EN5, 2026-12-22).</summary>
    void ComboEntries(Value c, IReadOnlyList<(string Name, bool IsCombination, double Factor)> entries)
    {
        List<Value> combos = List("Combinations"), cases = List("LoadCases");
        var linear = c.Field("Type")!.Number == 0;
        var like = (c.Field("Cases")?.Items ?? []).FirstOrDefault(e => Is(e, "CLARRAY", 1)) ?? throw NoTemplate($"an entry of combination {c.Field("Name")?.Text}");
        if (c.Items![22].Kind is not (Kind.Int32 or Kind.Int16 or Kind.Byte) || c.Items[23] is not { Kind: Kind.Raw, Bytes.Length: 3 }) throw NoTemplate("a combination record of the shape SAP2000 26.3 saved");
        var list = new List<Value>();
        long design = 0, lateral = 0, spectra = 0;
        foreach (var (entry, isCombination, factor) in entries)
        {
            var from = isCombination ? combos : cases;
            var place = from.FindIndex(x => x.Field("Name")?.Text == entry);
            if (place < 0) throw new InvalidDataException($"The model has no {(isCombination ? "combination" : "load case")} {entry}.");
            if (isCombination && from[place] == c) throw new InvalidDataException($"Combination {entry} cannot use itself.");
            var e = Clone(like);
            e.Items![0].Number = isCombination ? 1 : 0;
            e.Field("Case")!.Number = place + 1;
            var spectrum = !isCombination && from[place].Field("Type")?.Number == 4;
            e.Items[2].Number = !linear || spectrum ? 4 : !isCombination ? 0 : from[place].Field("Type")!.Number != 0 ? 4 : 1;
            e.Items[4].Number = isCombination ? -1 : 0;
            SetDouble(e.Field("ScaleFactor")!, factor);
            var kind = isCombination ? from[place].Items![22].Number : BinaryPrimitives.ReadInt32LittleEndian(CaseBytes(from[place]).AsSpan(CaseType));
            design = Math.Max(design, kind);
            if (spectrum) spectra = 1;
            if (!isCombination && kind is 5 or 6) lateral = Math.Max(lateral, kind - 4);
            list.Add(e);
        }
        var cl = c.Field("Cases")!;
        cl.Items = list;
        Count(cl);
        c.Field("NumCases")!.Number = list.Count;
        c.Items[18].Number = spectra;
        c.Items[21].Number = lateral;
        c.Items[22].Number = design;
        var b23 = (byte[])c.Items[23].Bytes.Clone();
        var spectral = HasSpectrum(c);
        b23[1] = (byte)(Envelopes(c) || spectral ? 1 : 0);
        c.Items[23].Bytes = b23;
        c.Items[24].Number = linear && !entries.Any(x => x.IsCombination) && !spectral ? 1 : 0;
        if (spectral) c.Items[28].Number = 0;
    }

    // ---------------------------------------------------------------- deleting

    /// <summary>Deletes the last joint when nothing refers to it (no object, restraint, load or group), as
    /// PointObj.DeleteSpecialPoint does: the file is the one before the joint was added (sap-writer x044a, x044).</summary>
    public void DeleteJoint(string name)
    {
        Unlocked();
        var points = List("Points");
        var p = Find(points, JName, name, "joint", "S_POINTOBJECTS", 3);
        if (p.Items![JConnected].Number != 0) throw Refused($"deleting joint {name}, which has objects");
        var place = points.IndexOf(p) + 1;
        // Its loads and its restraint go with it (2027-01-02, Ahmed: no refused saves): the model has the joint no more.
        if (root.Field("JointForceLoads") is { Items: { } loads } held && loads.RemoveAll(r => r.Field("Point")?.Number == place) > 0)
            if (loads.Count == 0) { held.Items = null; held.Rows = held.Columns = 0; } else Count(held);
        if (p.Items[JRestraint].Number != 0) { RemoveJoint(place); return; }
        if (References(root, place, "Point", "Joint")) throw Refused($"deleting joint {name}, which a load or assignment refers to");
        if (CollapseObjects(CollapsePoint).FirstOrDefault(x => x.Place.Number == place) is { Place: not null } removed) throw Refused($"deleting joint {name}, which load case {removed.Case} removes");
        if (place == points.Count) { points.RemoveAt(points.Count - 1); Recount("Points"); return; }
        // A joint before others (sap-kind-fg G02, Model-B 2026-12-06: free joint 212 deleted with DeleteSpecialPoint; G01 the
        // joint Merge Joints takes away): the joints after it move down one place, and so does every reference to them in
        // the frames, areas, restraints, joint loads and groups (RemoveJoint, as a corner left alone goes with its area).
        // Any other field naming a joint at or after it was not in the saves and is refused.
        var skip = new HashSet<Value>(ReferenceEqualityComparer.Instance);
        foreach (var fr in root.Field("Frames")?.Items ?? []) { skip.Add(fr.Items![FJointI]); skip.Add(fr.Items[FJointJ]); }
        foreach (var r in root.Field("Restraints")?.Items ?? []) if (r.Field("Point") is { } rp) skip.Add(rp);
        foreach (var r in root.Field("JointForceLoads")?.Items ?? []) if (r.Field("Point") is { } lp) skip.Add(lp);
        foreach (var list in JointAssignLists) foreach (var r in root.Field(list)?.Items ?? []) if (r.Field("Point") is { } ap) skip.Add(ap);
        foreach (var list in new[] { "ConstraintJoints", "JointGroundDisplacements" }) foreach (var r in root.Field(list)?.Items ?? []) if (r.Field("Point") is { } cp) skip.Add(cp); // RemoveJoint moves these too
        foreach (var r in root.Field("GeneralizedDisplacementTerms")?.Items ?? []) if (r.Field("Joint") is { } gp) skip.Add(gp);
        if (OtherReference(root, "", place, ["Point", "Joint"], skip) is { } other)
            throw Refused($"deleting joint {name}: {other} refers to a joint after it, and renumbering that reference was not in the saves");
        RemoveJoint(place);
    }

    /// <summary>Deletes the last area when nothing loads it and no group lists it, as AreaObj.Delete does (sap-writer
    /// x043: area 1, the only one, leaves no list): its joints no longer list it.</summary>
    public void DeleteArea(string name) => DeleteArea(name, keepJoints: false);

    static bool NotZero(Value v) => v.Items is { } items ? items.Any(NotZero) : v.Number != 0 || v.Bytes.Any(b => b != 0);

    void DeleteArea(string name, bool keepJoints)
    {
        Unlocked();
        var points = List("Points");
        var areas = List("Areas");
        var a = Find(areas, AName, name, "area", "S_AREAOBJECTS", 8);
        var place = areas.IndexOf(a) + 1;
        var joints = (a.Items![AJoints].Items ?? throw NoTemplate("an area's joints")).Select(j => j.Number).Distinct().ToList();
        // A corner left with nothing connected goes with the area as a frame's end does (pile P02, Model-B D11): one made
        // with its objects (field 16 0) is deleted, one added on its own (-1) stays, and so does one with a joint load.
        var orphans = joints.Where(j => !keepJoints && Item(points, (int)j, "joint").Items![JTypes].Items?.Count == 1
            && Item(points, (int)j, "joint").Items![JFree].Number == 0
            && !(root.Field("JointForceLoads")?.Items ?? []).Any(r => r.Field("Point")?.Number == j)).ToList();
        foreach (var j in joints) Disconnect(Item(points, (int)j, "joint"), AreaObject, place);
        StagedObjectGoes(StagedArea, place, $"area {areas[place - 1].Field("Name")!.Text}");
        areas.RemoveAt(place - 1);
        Renumbered(AreaObject, place);
        var list = root.Field("Areas")!;
        if (areas.Count == 0) { list.Items = null; list.Rows = list.Columns = 0; }
        else Recount("Areas");
        foreach (var j in orphans.OrderDescending()) RemoveJoint((int)j);
    }

    /// <summary>The loads that name an area by place: uniform ones, and surface pressures (S9ug, 2026-12-23).</summary>

    /// <summary>After an object of a kind is removed from place <paramref name="place"/>: its own loads go, and every place
    /// after it in the joints' connected objects, the loads and the groups moves down by one (pile P12, 2026-12-05).</summary>
    void Renumbered(int kind, int place)
    {
        foreach (var p in List("Points"))
        {
            var (types, numbers) = (p.Items![JTypes].Items, p.Items[JObjects].Items);
            for (var k = 0; k < (types?.Count ?? 0); k++)
                if (types![k].Number == kind && numbers![k].Number > place) numbers[k].Number--;
        }
        FoundationsAfter(kind, place);
        // An area's springs name it by place as a solid's do (sap2000-objects part 3 02: 30 springs under a footing), and so do its loads.
        if (kind == FrameObject) { DropAndShift("Frame", place); FrameLoadsAfter(place); TemperatureGone(TemperatureFrame, place); LanesAfter(place); } // loads, offsets, steel overwrites (Model-B D07)
        else if (kind == AreaObject) AreaGone(place);
        GroupsAfter(kind, place);
    }

    /// <summary>After a frame left its place: no lane runs on it any more, and a later frame's place in a lane moves down one. Without it the lanes of a bridge
    /// read the frame after their own, and the save was refused (one-file test, 2027-01-02).</summary>
    void LanesAfter(int place)
    {
        foreach (var lane in root.Field("BridgeMisc")?.Field("Lanes")?.Items ?? [])
        {
            if (lane.Field("Frames") is not { Items: { } on } list) continue;
            if (on.RemoveAll(f => f.Field("Frame")!.Number == place) > 0)
            {
                lane.Field("NumFrames")!.Number = on.Count;
                if (on.Count == 0) { list.Items = null; list.Rows = list.Columns = 0; } else Count(list);
            }
            foreach (var f in on) if (f.Field("Frame")!.Number > place) f.Field("Frame")!.Number--;
        }
    }

    /// <summary>The object lists of every group for one kind of object (joints 19, frames, cables and tendons 20, areas 21: x004; solids 22, links 23).</summary>
    IEnumerable<List<long>> GroupLists(int kind) =>
        (root.Field("Groups")?.Items ?? []).Select(g => g.Items?[GroupObjects(kind)].Items is [_, { Items: { } l }] ? l.Select(v => v.Number).ToList() : []);

    static int GroupObjects(int kind) => kind switch { JointObject => 19, FrameObject => 20, AreaObject => 21, SolidObject => 22, LinkObject => 23, _ => throw new ArgumentOutOfRangeException(nameof(kind)) };

    /// <summary>An object's kind and place as a group keeps it: a cable or tendon among the frames, a solid or link in a list of its own.</summary>
    (int Kind, int Place) InGroup(string kind, string name) => kind.ToLowerInvariant() switch
    {
        "joint" => (JointObject, List("Points").IndexOf(Find(List("Points"), JName, name, "joint", "S_POINTOBJECTS", 3)) + 1),
        "frame" or "cable" or "tendon" => (FrameObject, List("Frames").IndexOf(Find(List("Frames"), FName, name, kind.ToLowerInvariant(), "S_LINEOBJECTS", 4)) + 1),
        "area" => (AreaObject, List("Areas").IndexOf(Find(List("Areas"), AName, name, "area", "S_AREAOBJECTS", 8)) + 1),
        "solid" => (SolidObject, List("Solids").IndexOf(Find(List("Solids"), 0, name, "solid", "S_SOLIDOBJECTS", 3)) + 1),
        "link" => (LinkObject, List("Links").IndexOf(Find(List("Links"), 0, name, "link", "S_NLLINKOBJECTS", 3)) + 1),
        _ => throw new ArgumentException("A group takes a joint, frame, cable, tendon, area, solid or link here.", nameof(kind)),
    };

    /// <summary>After an object left place <paramref name="place"/> of its list: the groups no longer hold it, and the later ones' places move down one.</summary>
    void GroupsAfter(int kind, int place)
    {
        foreach (var g in root.Field("Groups")?.Items ?? [])
            if (g.Items?[GroupObjects(kind)].Items is [var n, { Items: { } l } holder])
            {
                l.RemoveAll(v => v.Number == place || v.Number == 0);
                foreach (var v in l) if (v.Number > place) v.Number--;
                n.Number = l.Count;
                Count(holder);
            }
    }

    /// <summary>Puts a joint, frame or area in a group, as PointObj/FrameObj/AreaObj.SetGroupAssign do (x004: joint 14,
    /// frame 31 and area 1 in G2): the group's list for that kind keeps the object's 1-based place, in order, and its count.
    /// Group ALL is kept by SAP2000 itself and is refused.</summary>
    public void AddToGroup(string group, string kind, string name)
    {
        if (group.Equals("ALL", StringComparison.OrdinalIgnoreCase)) throw Refused("adding to group ALL, which SAP2000 keeps itself");
        var g = List("Groups").FirstOrDefault(x => x.Field("Name")?.Text == group) ?? throw new InvalidDataException($"The model has no group {group}.");
        if (!Is(g, "GROUPARRAY", 3)) throw Refused("a group record of a shape not seen");
        var (k, place) = InGroup(kind, name);
        if (g.Items![GroupObjects(k)] is not { Kind: Kind.Group, Items: [{ } count, { } objects] }) throw Refused("a group record of a shape not seen");
        var list = objects.Items ?? [];
        list.RemoveAll(v => v.Number == 0); // the empty places a text import leaves
        if (list.Any(v => v.Number == place)) return;
        var item = new Value { Kind = Kind.Int32, Number = place };
        var at = list.FindIndex(v => v.Number > place);
        if (at < 0) list.Add(item); else list.Insert(at, item);
        objects.Items = list;
        Count(objects);
        count.Number = list.Count;
    }

    /// <summary>Takes a joint, frame or area out of a group, as Point/Frame/AreaObj.SetGroupAssign(..., remove) does (P15g,
    /// 2026-12-15: frame 214 out of CPM-SCG): its place leaves the group's list for that kind and the count drops.</summary>
    public void RemoveFromGroup(string group, string kind, string name)
    {
        if (group.Equals("ALL", StringComparison.OrdinalIgnoreCase)) throw Refused("taking an object out of group ALL, which SAP2000 keeps itself");
        var g = List("Groups").FirstOrDefault(x => x.Field("Name")?.Text == group) ?? throw new InvalidDataException($"The model has no group {group}.");
        if (!Is(g, "GROUPARRAY", 3)) throw Refused("a group record of a shape not seen");
        var (k, place) = InGroup(kind, name);
        if (g.Items![GroupObjects(k)] is not { Kind: Kind.Group, Items: [{ } count, { } objects] }) throw Refused("a group record of a shape not seen");
        var list = objects.Items ?? [];
        list.RemoveAll(v => v.Number == 0); // the empty places a text import leaves
        if (list.RemoveAll(v => v.Number == place) == 0) return;
        objects.Items = list;
        Count(objects);
        count.Number = list.Count;
    }

    /// <summary>Deletes a rebar size, as the Rebar Sizes table's delete does (P15g, 2026-12-15: CPM17, the last; X8c, 2026-12-22:
    /// one before the last, nothing else changed: sections name theirs by name). One a frame section names is refused.</summary>
    public void DeleteRebarSize(string name)
    {
        var sizes = List("RebarSizes");
        var r = sizes.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no rebar size {name}.");
        if (List("FrameSections").Any(f => Names(f).Contains(name))) throw Refused($"deleting rebar size {name}, which a frame section uses");
        sizes.Remove(r);
        Recount("RebarSizes");
    }

    static IEnumerable<string> Names(Value v) => v.Kind == Kind.Text ? [v.Text] : (v.Items ?? []).SelectMany(Names);

    /// <summary>Deletes a function with its points, as Func.Delete does (P15g, 2026-12-15: CPM-PSDU, 7th of 8): the points
    /// of the functions after it point one place lower. Load cases name functions by place too (P15g: CPM-RSW1 8 to 7 in its
    /// RS cases; P16a showed where), and point one lower as well; usedByCase says which names the model's load cases use.</summary>
    public void DeleteFunction(string name, Func<string, bool> usedByCase)
    {
        var functions = List("Functions");
        var f = functions.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no function {name}.");
        var place = functions.IndexOf(f) + 1;
        if (usedByCase(name)) throw Refused($"deleting function {name}, which a load case uses");
        // A load case's acceleration load names its function by place in the first four bytes after the direction (P16a,
        // SAP2000 26.3, 2026-12-16: 8 for CPM-RSW1, the 8th function, in CPM-RSX and CPM-RSY; 1 for RAMPTH in CPM-THL),
        // which P15g's delete moved one lower. Those after it point one lower; an entry of another shape is refused.
        var accel = new List<Value>();
        foreach (var c in List("LoadCases"))
            foreach (var l in c.Field("Loads")?.Items ?? [])
            {
                // A pattern's load names a function in a history, steady state or power spectral density case (V1, V5); 0 is none.
                if (l.Field("LoadType")?.Number != 2 && !(l.Items is { Count: 9 } p && p[3] is { Kind: Kind.Double, Bytes.Length: 8 } n && BinaryPrimitives.ReadInt32LittleEndian(n.Bytes) != 0)) continue;
                if (!Is(l, "LAARRAY", 2) || l.Items is not { Count: 9 } || l.Items[3] is not { Kind: Kind.Double, Bytes.Length: 8 })
                    throw Refused($"deleting function {name}: case {c.Field("Name")?.Text} has a load of a shape not seen");
                var at = BinaryPrimitives.ReadInt32LittleEndian(l.Items[3].Bytes);
                if (at == place) throw Refused($"deleting function {name}, which case {c.Field("Name")?.Text} uses");
                if (at > place) accel.Add(l.Items[3]);
            }
        // A matched time history names its target spectrum and its reference history by place too (L418-M2, 2026-12-31).
        var matched = functions.Where(x => x != f && Is(x, "FUNCSHUNARRAY", 8) && x.Items![3].Number == 8).SelectMany(x => new[] { (x, V: MatchedPart(x)?.Field("Target")), (x, V: MatchedPart(x)?.Field("Reference")) }).ToList();
        if (matched.Find(m => m.V?.Number == place) is { V: not null } by) throw Refused($"deleting function {name}, which the matched time history {by.x.Field("Name")?.Text} uses");
        foreach (var (_, v) in matched) if (v?.Number > place) v.Number -= 1;
        foreach (var v in accel) { var b = (byte[])v.Bytes.Clone(); BinaryPrimitives.WriteInt32LittleEndian(b, BinaryPrimitives.ReadInt32LittleEndian(b) - 1); v.Bytes = b; }
        functions.Remove(f);
        Recount("Functions");
        var points = List("TimeVaryings");
        points.RemoveAll(p => Is(p, "TVARRAY", 1) && p.Field("Function")?.Number == place);
        foreach (var p in points.Where(p => Is(p, "TVARRAY", 1) && p.Field("Function")?.Number > place)) p.Field("Function")!.Number -= 1;
        Recount("TimeVaryings");
    }

    /// <summary>Deletes a coordinate system but GLOBAL, as CoordSys.Delete does (x060a, x060: the last one, nothing else in the file
    /// changed). Joints given in it are given in GLOBAL, where they stay. One a load, constraint, reference line or an object's axes
    /// are in is refused by its name (SAP2000 refuses it for a constraint too: CU, 2026-12-23). One before others moves the places after it
    /// down by one everywhere they are named (<see cref="NamedSystems"/>), as SAP2000's own save does (CB, CD, 2026-12-23), but for a joint
    /// given in a later one: SAP2000 leaves its old place there and so shows it in GLOBAL; here it stays in its own system.</summary>
    public void DeleteCoordinateSystem(string name)
    {
        var systems = List("CoordSystems");
        var c = systems.FirstOrDefault(v => v.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no coordinate system {name}.");
        var place = systems.IndexOf(c) + 1;
        if (place == 1) throw Refused("deleting the global system");
        var named = NamedSystems().ToList();
        if (named.Find(x => x.Place == place) is { What: not null } user) throw Refused($"deleting {name}, the system of {user.What}");
        // A joint defined in it is given in GLOBAL, where it stays.
        foreach (var f in List("Points").Where(p => Is(p, "S_POINTOBJECTS", 3)).Select(p => p.Items!))
        {
            if (f[JSystem].Number > place) f[JSystem].Number--;
            else if (f[JSystem].Number == place)
            {
                (f[JSystem].Number, f[JRound].Number) = (1, 1);
                SetPlace(f, f[JX].Double, f[JY].Double, f[JZ].Double);
            }
        }
        foreach (var x in named) if (x.Place > place) x.Set(x.Place - 1);
        systems.RemoveAt(place - 1);
        Recount("CoordSystems");
    }

    /// <summary>Everything of the file that names a coordinate system by its place, but the joints' own coordinates: what it is, the
    /// place, and how to give it another. These are the records whose CoordSys the reader gives (SdbModel); a load's own axes are -1 or 0.</summary>
    IEnumerable<(string What, long Place, Action<long> Set)> NamedSystems()
    {
        static (string, long, Action<long>) Whole(string what, Value v) => (what, v.Number, n => v.Number = n);
        static (string, long, Action<long>) Inside(string what, Value v, int at) => (what, BitConverter.ToInt32(v.Bytes, at), n =>
        {
            var b = (byte[])v.Bytes.Clone();
            BitConverter.TryWriteBytes(b.AsSpan(at), (int)n);
            v.Bytes = b;
        });
        IEnumerable<Value> All(string list) => root.Field(list)?.Items ?? [];
        foreach (var l in All("GeneralReferenceLines")) yield return Whole($"general reference line {l.Field("Name")?.Text}", l.Items![2]);
        foreach (var x in All("Constraints"))
            if (ConstraintRest(x).Length > 0) yield return ($"constraint {x.Field("Name")?.Text}", ConstraintSystemOf(x), n =>
            {
                var rest = ConstraintRest(x);
                BitConverter.TryWriteBytes(rest.AsSpan(ConstraintSystem), (int)n);
                SetConstraintRest(x, rest);
            });
        foreach (var x in All("JointMasses")) if (x.Items is { Count: > 3 } i && i[3].Bytes.Length >= 4) yield return Inside("a joint's added mass", i[3], 0);
        foreach (var l in All("JointForceLoads")) if (l.Items is { Count: > 6 } i) yield return Whole("a joint load", i[6]);
        foreach (var l in All("JointGroundDisplacements")) if (l.Items?[^1] is { Bytes.Length: 8 } i) yield return Inside("a joint's ground displacement", i, 0);
        foreach (var (list, what) in new[] { ("FrameGravityLoads", "a frame gravity load"), ("LinkGravityLoads", "a link gravity load"), ("AreaGravityLoads", "an area gravity load"), ("SolidGravityLoads", "a solid gravity load"), ("AreaUniformToFrameLoads", "an area uniform to frame load") })
            foreach (var l in All(list)) if (l.Field("CoordSys") is { } v) yield return Whole(what, v);
        foreach (var (list, what) in new[] { ("FrameDistributedLoads", "a frame distributed load"), ("FramePointLoads", "a frame point load"), ("AreaUniformLoads", "an area uniform load") })
            foreach (var l in All(list)) yield return Whole(what, l.Items![1]);
        foreach (var x in All("ShellSections")) if (x.Items is { Count: > 13 } i && i[12].Bytes is { Length: >= 4 } kind && BitConverter.ToInt32(kind, 0) == 2) yield return Whole($"area section {x.Field("Name")?.Text}", i[13]);
        foreach (var x in All("JointSprings")) if (x.Items is { Count: > 3 } i) yield return Whole("a joint's springs", i[3]);
        // Along a direction of a system; an area's own directions and a user vector name none (AreaSprings, PR 1162).
        foreach (var x in All("AreaSprings")) if (x.Field("LocalOneType")?.Number == 3) yield return Whole("a spring on an area", x.Items![SpringSystem]);
        foreach (var x in All("FrameSprings")) if (x.Field("LocalOneType")?.Number == 3) yield return Whole("a spring along a frame", x.Field("CoordSystem")!);
        foreach (var x in All("FrameOffsets")) if (KnownInsertion(x)) yield return Inside("a frame's joint offsets", x.Items![2], InsertionSystem);
        foreach (var x in All("LoadCases"))
            foreach (var l in x.Field("Loads")?.Items ?? []) if (l.Items is { Count: > 5 } i) yield return Whole($"load case {x.Field("Name")?.Text}", i[5]);
        foreach (var (kind, list) in new[] { ("Frame", "Frames"), ("Area", "Areas"), ("Link", "Links") })
            foreach (var x in All(list))
            {
                var at = AxesAt(kind);
                if (x.Items is null || x.Items.Count <= at.Angle || x.Items[at.Angle].Bytes is not { Length: 9 } angle || angle[8] == 0) continue;
                if (at.Axis is { } axis && x.Items[axis].Items is { Count: > 1 } a) yield return Whole($"{kind.ToLowerInvariant()} {x.Items[0].Text}'s local axes", a[1]);
                if (x.Items[at.InPlane].Items is { Count: > 1 } b) yield return Whole($"{kind.ToLowerInvariant()} {x.Items[0].Text}'s local axes", b[1]);
            }
    }

    /// <summary>Deletes a group, as GroupDef.Delete does (x061a, x061: G2, the last and empty; sap-cmd4 F04, Ahmed
    /// 2026-12-06: TRANSVERSE BEAMS of the pile model, 693 objects, not the last): the group's record goes with its object
    /// lists (the objects stay), and a section cut naming a group after it by place points one lower. A section cut of the
    /// group itself is refused, as is group ALL.</summary>
    public void DeleteGroup(string name)
    {
        var groups = List("Groups");
        var g = groups.FirstOrDefault(v => v.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no group {name}.");
        if (groups.IndexOf(g) == 0) throw Refused("deleting group ALL");
        if (!Is(g, "GROUPARRAY", 3)) throw Refused("a group record of a shape not seen");
        var place = groups.IndexOf(g) + 1;
        var cuts = new List<(Value Cut, byte[] Block)>();
        foreach (var c in root.Field("SectionCuts")?.Items ?? [])
        {
            var block = CutBlock(c);
            if (block.Length != CutByGroup.Length || !block.AsSpan(0, 6).SequenceEqual(CutByGroup.AsSpan(0, 6)))
                throw Refused($"deleting group {name} in a model with section cut {c.Field("Name")?.Text} of a kind not learnt");
            if (BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(6)) == place) throw Refused($"deleting group {name}, which section cut {c.Field("Name")?.Text} uses");
            cuts.Add((c, block));
        }
        foreach (var (c, block) in cuts)
            if (BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(6)) is var at && at > place) { BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(6), at - 1); SetCutBlock(c, block); }
        StagedObjectGoes(0, place, $"group {name}");
        TendonGroupGone(place);
        // An area's automatic mesh names its group by place (Q1m2: ALL is 1).
        foreach (var mesh in root.Field("AreaMeshes")?.Items ?? [])
            if (mesh.Field("MeshGroup")!.Number is var by && by == place) throw Refused($"deleting group {name}, which the automatic mesh of area {List("Areas")[(int)mesh.Field("Area")!.Number - 1].Items![AName].Text} uses");
            else if (by > place) mesh.Field("MeshGroup")!.Number--;
        // A lane's load group (W4) and the groups moving load results are saved for (W8, X10a, X10b) are places in the list too.
        foreach (var lane in root.Field("BridgeMisc")?.Field("Lanes")?.Items ?? [])
            if (lane.Field("LoadGroup") is { } of)
            {
                if (of.Number == place) throw Refused($"deleting group {name}, which lane {lane.Field("Name")?.Text} has as its load group");
                if (of.Number > place) of.Number--;
            }
        if (root.Field("BR") is { } br)
        {
            if (br.Field("DisplacementGroup") is { } shown)
            {
                if (shown.Number == place) throw Refused($"deleting group {name}, which moving load displacements are saved for");
                if (shown.Number > place) shown.Number--;
            }
            if (br.Items![1].Bytes is { Length: 31 } kept)
                for (var at = 0; at < 28; at += 4)
                {
                    var of = BitConverter.ToInt32(kept, at);
                    if (of == place) throw Refused($"deleting group {name}, which moving load results are saved for");
                    if (of > place) SetBytes(br.Items[1], at, BitConverter.GetBytes(of - 1));
                }
        }
        groups.Remove(g);
        Recount("Groups");
    }

    /// <summary>Deletes a frame section no frame uses, as PropFrame.Delete does (x021: BM300x600, the last; sap-cmd3 E01 pile
    /// and E03 Model-B, Ahmed 2026-12-06: CPM-DEL1, not the last): the sections after it move up one place, and every frame
    /// and every other record that names a section after it by place points one lower. One a frame or another record uses
    /// is refused.</summary>
    public void DeleteFrameSection(string name)
    {
        Unlocked();
        var sections = List("FrameSections");
        var s = sections.FirstOrDefault(v => v.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no frame section {name}.");
        var place = sections.IndexOf(s) + 1;
        // Cables (field 42 2) and tendons (3) are in the frames' list, but their sections are their own lists'.
        // A model with no frame drawn yet has no list of them, and its sections go all the same (2026-12-31).
        var frames = (root.Field("Frames")?.Items ?? []).Where(f => f.Items?[FCurved].Number is 0 or 1).ToList();
        if (frames.Any(f => f.Items?[FSection].Number == place)) throw Refused($"deleting section {name}, which a frame uses");
        // Areas name their area section in a field also called Section, and frames theirs at FSection: both are left to
        // their own lists here, so an area's section place is never taken for a frame section's.
        var others = root.Items!.Where(v => v.Name is not ("Frames" or "Areas")).ToList();
        if (others.Any(v => References(v, place, "Section", "AutoSection", "AnalSect", "DesignSect"))) throw Refused($"deleting section {name}, which something refers to");
        // A nonprismatic section's parts go with it, and one another section's part starts or ends with stays.
        if (root.Field("NonprismaticSegments") is { Items: { Count: > 0 } parts } held)
        {
            if (parts.Exists(p => p.Field("Section")!.Number != place && (p.Field("StartSect")!.Number == place || p.Field("EndSect")!.Number == place))) throw Refused($"deleting section {name}, which a nonprismatic section uses");
            Fill(held, parts.FindAll(p => p.Field("Section")!.Number != place));
        }
        // An auto select list keeps the section it starts from in the last half of its field 56, and a frame its list in the first of
        // its field 9 (Z6a, Z6b): places too, in fields read as numbers.
        static int Half(Value v, int at) => v.Bytes.Length == 8 ? BinaryPrimitives.ReadInt32LittleEndian(v.Bytes.AsSpan(at)) : 0;
        var halves = frames.Where(f => f.Items?.Count > 9).Select(f => (Value: f.Items![9], At: 0))
            .Concat(sections.Where(x => x != s && x.Field("Shape")?.Number == 12 && x.Items!.Count > 56).Select(x => (Value: x.Items![56], At: 4))).ToList();
        if (halves.Exists(h => Half(h.Value, h.At) == place)) throw Refused($"deleting section {name}, which a frame's auto select list or its start is");
        // A frame's design overwrite names its design section by place too. Left as they were, SAP2000 opened the file, said "Error cleaning
        // Frame Section Arrays - Error No.9" at the analysis and analysed the frames wrong (C4: the pile model without its unused sections, 2026-12-31).
        var designs = OverwriteSections();
        if (designs.Exists(o => OverwriteSection(o) == -place)) throw Refused($"deleting section {name}, which a frame's design overwrites choose");
        DropDrawn(s);
        sections.Remove(s);
        Recount("FrameSections");
        // A steel joist's own record goes with it.
        if (root.Field("Joists") is { Items: { } joists } && joists.FindIndex(j => j.Field("Name")?.Text == name) is >= 0 and var gone)
        {
            joists.RemoveAt(gone);
            Recount("Joists");
            foreach (var left in sections.Where(v => v.Field("Shape")!.Number == 15 && v.Items![6].Number > gone + 1)) left.Items![6].Number--;
            // J1b (2026-12-23): the joist's own record goes with it, and the later ones' places move down.
        }
        foreach (var f in frames) if (f.Items?[FSection] is { } at && at.Number > place) at.Number--;
        var all = (root.Field("Frames")?.Items ?? []);
        foreach (var o in designs)
            if (OverwriteSection(o) is var of && of == place) OverwriteSection(o, o.Frame >= 1 && o.Frame <= all.Count ? (int)all[(int)o.Frame - 1].Items![FSection].Number : 0);
            else if (Math.Abs(of) > place) OverwriteSection(o, of - Math.Sign(of));
        foreach (var (v, at) in halves)
            if (Half(v, at) is var of && of > place) { v.Bytes = (byte[])v.Bytes.Clone(); BinaryPrimitives.WriteInt32LittleEndian(v.Bytes.AsSpan(at), of - 1); }
        foreach (var v in others) Lower(v, place, "Section", "AutoSection", "AnalSect", "DesignSect", "StartSect", "EndSect");
    }

    /// <summary>Deletes an area section no area uses, as PropArea.Delete does (sap-cmd3 E02 pile and E04 Model-B, Ahmed
    /// 2026-12-06: CPM-SDEL1, not the last): the sections after it move up one place and every area's section place after
    /// it points one lower. One an area uses is refused.</summary>
    public void DeleteShellSection(string name)
    {
        Unlocked();
        var shells = List("ShellSections");
        var s = shells.FirstOrDefault(v => v.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no area section {name}.");
        if (!Is(s, "SHELLSECTIONARRAY", 1)) throw Refused($"deleting area section {name}, a {s.Class} of format {s.Format}");
        var place = shells.IndexOf(s) + 1;
        var areas = root.Field("Areas")?.Items ?? [];
        if (areas.Any(a => a.Items?[ASection].Number == place)) throw Refused($"deleting area section {name}, which an area uses");
        shells.Remove(s);
        Recount("ShellSections");
        foreach (var a in areas) if (a.Items?[ASection] is { } at && at.Number > place) at.Number--;
    }

    /// <summary>Lowers by one every whole-number field of these names past a place (a deleted item's followers).</summary>
    static void Lower(Value v, long place, params string[] names)
    {
        foreach (var item in v.Items ?? [])
        {
            if (item.Items is null && item.Name is { } n && names.Contains(n) && item.Kind is Kind.Int32 or Kind.Int16 or Kind.Int64 && item.Number > place) item.Number--;
            Lower(item, place, names);
        }
    }

    /// <summary>Deletes a load case, as LoadCases.Delete does (x027: MODAL, the second of three): the cases after it move
    /// up one place, each keeping its own 0-based place in its hysteretic damping record, and combinations' case places
    /// after it move down one. A case a combination uses, or the case the analysis takes its stiffness from, is refused.</summary>
    public void DeleteLoadCase(string name)
    {
        Unlocked();
        var cases = List("LoadCases");
        var c = cases.FirstOrDefault(v => v.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no load case {name}.");
        if (!Is(c, "ANALYSISCASEARRAY", 9)) throw Refused($"deleting case {name}, a {c.Class} of format {c.Format}");
        // A moving load case (type 9) goes as any other (P17d, SAP2000 26.3, 2026-12-16: LoadCases.Delete CPM-MOVE on P17c).
        // P17d also has a per-frame flag (the second list of booleans after the releases) at 0 on 1936 of the 2837 frames,
        // but that is not the delete's: P18a, P17c opened and saved with no change, has the very same flags, which are the
        // base pile model's (P01): a state SAP2000 keeps in a session and sets again on open, so the writer leaves
        // them as the file has them (SdbP18MovingDeleteTests: P18a less CPM-MOVE is P17d byte for byte but the save log).
        var place = cases.IndexOf(c) + 1;
        if (root.Field("RunOptions")?.Items?[2] is { Number: var stiff } && stiff >> 16 != 0)
            throw Refused("deleting a load case while the analysis takes its stiffness from a case, whose place would move");
        var entries = CaseEntries().ToList();
        if (entries.Any(e => e.Field("Case")!.Number == place)) throw Refused($"deleting case {name}, which a combination uses");
        // A nonlinear static case names a modal case it does not need: the last modal case gone, it names none (C1l NL-NOM).
        if (c.Field("Type")?.Number == 3 && cases.Count(o => o.Field("Type")?.Number == 3) == 1)
            foreach (var o in cases.Where(o => o.Field("Type")?.Number == 2 && o.Items is { Count: > 6 } oi && oi[6] is { Kind: Kind.Raw, Bytes.Length: >= 12 } six && BinaryPrimitives.ReadInt32LittleEndian(six.Bytes.AsSpan(4)) == place))
                BinaryPrimitives.WriteInt32LittleEndian(o.Items![6].Bytes.AsSpan(4), 0);
        if (cases.FirstOrDefault(o => o != c && o.Items is { Count: > 6 } oi && oi[6] is { Kind: Kind.Raw, Bytes.Length: >= 12 } six
                && new[] { 0, 4, 8 }.Any(at => BinaryPrimitives.ReadInt32LittleEndian(six.Bytes.AsSpan(at)) == place)) is { } user)
            throw Refused($"deleting case {name}, which case {user.Field("Name")?.Text} starts from or takes as its modal or base case");
        foreach (var other in cases)
            if (other.Field("SSIFrequencyResponse")?.Field("ModalCase") is { Number: > 0 } modes)
            {
                if (modes.Number == place && other != c) throw Refused($"deleting case {name}, whose modes the soil-structure interaction of case {other.Field("Name")?.Text} takes");
                if (modes.Number > place) modes.Number--;
            }
        // The case's entry in each design limit state that lists every case goes too (sap-cmd4 F01: the pile model's
        // two limit states; Model-B's lists are empty, F02). A list of another length is not one a save has shown.
        var states = new List<(Value State, Value Count, List<Value> List)>();
        foreach (var options in root.Field("ComboOptions")?.Items ?? [])
            foreach (var state in options.Field("LimitStates")?.Items ?? [])
            {
                if (state.Field("CaseSelection") is not { } selection || state.Items is not { Count: > 2 } sf || sf[2].Kind != Kind.Int32) throw NoTemplate("a design limit state's case list");
                var list = selection.Items ?? [];
                if (list.Count == 0 && sf[2].Number == 0) continue;
                if (list.Count != cases.Count || sf[2].Number != cases.Count) throw NoTemplate("a design limit state's case list as the saves showed it");
                states.Add((state, sf[2], list));
            }
        foreach (var (state, count, list) in states)
        {
            list.RemoveAt(place - 1);
            count.Number = list.Count;
            Count(state.Field("CaseSelection")!);
        }
        cases.RemoveAt(place - 1);
        Recount("LoadCases");
        for (var k = place - 1; k < cases.Count; k++)
        {
            var bytes = CaseBytes(cases[k]);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CasePlace), k);
        }
        foreach (var e in entries)
            if (e.Field("Case")!.Number > place) e.Field("Case")!.Number--;
        // Field 6 names other cases by their 1-based places: the initial case (bytes 0-3), the modal case of an RS or
        // nonlinear case (bytes 4-7, P17a CPM-RSM on CPM-MOD at 17) and a hyperstatic case's base case (bytes 8-11,
        // P17a CPM-HYP on CPM-PT8 at 13). A place after the deleted case moves up one, as a combination's does.
        foreach (var other in cases)
            if (other.Items is { Count: > 6 } oi && oi[6] is { Kind: Kind.Raw, Bytes.Length: >= 12 } six)
                for (var at = 0; at <= 8; at += 4)
                    if (BinaryPrimitives.ReadInt32LittleEndian(six.Bytes.AsSpan(at)) is var r && r > place)
                    {
                        six.Bytes = (byte[])six.Bytes.Clone();
                        BinaryPrimitives.WriteInt32LittleEndian(six.Bytes.AsSpan(at), r - 1);
                    }
        OverridePlaces();
    }

    readonly List<string> casesAside = [];

    /// <summary>The cases set aside whose new record was not made.</summary>
    public IReadOnlyList<string> CasesAside => casesAside;

    /// <summary>A load case about to be given another type steps aside: the new case takes its name, then its place
    /// (<see cref="PutCasesInPlace"/>). One another case starts from, or takes as its modal or base case, is refused: what that case may take
    /// depends on the type.</summary>
    public void SetCaseAside(string name)
    {
        Unlocked();
        var cases = List("LoadCases");
        var place = cases.FindIndex(v => v.Field("Name")?.Text == name) + 1;
        if (place == 0) throw new InvalidDataException($"The model has no load case {name}.");
        if (!Is(cases[place - 1], "ANALYSISCASEARRAY", 9)) throw Refused($"case {name} given another type, a {cases[place - 1].Class} of format {cases[place - 1].Format}");
        if (cases.Find(o => o != cases[place - 1] && o.Items is { Count: > 6 } oi && oi[6] is { Kind: Kind.Raw, Bytes.Length: >= 12 } six
                && new[] { 0, 4, 8 }.Any(at => BinaryPrimitives.ReadInt32LittleEndian(six.Bytes.AsSpan(at)) == place)) is { } user)
            throw Refused($"load case {name} given another type while case {user.Field("Name")?.Text} starts from it or takes it as its modal or base case");
        SetText(cases[place - 1].Field("Name")!, "\u0001" + name);
        casesAside.Add(name);
    }

    /// <summary>Each new case whose name a case set aside had, last in the list, in that case's place: combinations, stages and design limit
    /// states name a case by place, so they stay on it. No save shows a case's type changed, so it is named not proven (2026-12-23).</summary>
    public void PutCasesInPlace()
    {
        foreach (var name in casesAside.ToList())
        {
            var cases = List("LoadCases");
            var made = cases.FindIndex(v => v.Field("Name")?.Text == name);
            if (made < 0) continue;
            var at = cases.FindIndex(v => v.Field("Name")?.Text == "\u0001" + name);
            if (at < 0 || made != cases.Count - 1) throw Refused($"load case {name} given another type");
            var record = cases[made];
            // The new case's own entry in the limit states that list every case takes the old one's place too.
            foreach (var state in (root.Field("ComboOptions")?.Items ?? []).SelectMany(o => o.Field("LimitStates")?.Items ?? []))
                if (state.Field("CaseSelection") is { Items: { } list } selection && state.Items is { Count: > 2 } sf && list.Count == cases.Count)
                {
                    list[at] = list[^1];
                    list.RemoveAt(list.Count - 1);
                    sf[2].Number = list.Count;
                    Count(selection);
                }
            cases.RemoveAt(made);
            cases[at] = record;
            Recount("LoadCases");
            BinaryPrimitives.WriteInt32LittleEndian(CaseBytes(record).AsSpan(CasePlace), at);
            casesAside.Remove(name);
        }
        OverridePlaces();
    }

    /// <summary>Every combination's entries that name a load case (CLARRAY field 0 is 0 for a case, 1 for a combination;
    /// sap-writer x029).</summary>
    IEnumerable<Value> CaseEntries() =>
        (root.Field("Combinations")?.Items ?? []).SelectMany(c => c.Field("Cases")?.Items ?? []).Where(e => e.Items?[0].Number == 0);

    /// <summary>Adds a linear static case with its own load patterns and factors (the Engine's CASE - STATIC 1 - LOAD
    /// ASSIGNMENTS for a new case): a copy of the model's last linear static case of one pattern, as AddLoadPattern makes
    /// one (no run block, its own place, after the last case), then <see cref="SetCaseLoads"/>.</summary>
    public void AddStaticCase(string name, IReadOnlyList<(string Pattern, double Factor)> loads)
    {
        if (loads.Count == 0) throw new ArgumentException("A case needs at least one load.");
        Unlocked();
        CopyStaticCase(name);
        SetCaseLoads(name, loads);
    }

    /// <summary>A new linear static case of its own (Define > Load Cases > Add New, not the case a new pattern brings):
    /// <see cref="AddStaticCase"/>, plus an entry of 0 and 0 in each design limit state's case list that lists every case
    /// (S12a, SAP2000 26.3, Ahmed's PC 2026-12-22: LS-NEW with Bollard 1 on the pile P01, both limit states). A model
    /// whose lists are empty (Model-B) keeps them empty. Field 5 is 0 for a case of its own and 1 for the one a pattern brought
    /// (S12a, and sap-vars v063 LS2 through the API). The load entry's last 49 bytes and the run state stay empty, as the
    /// API leaves them in v063; the window writes four ones and "not run" there.</summary>
    public void AddOwnStaticCase(string name, IReadOnlyList<(string Pattern, double Factor)> loads)
    {
        var states = LimitStateLists();
        AddStaticCase(name, loads);
        if (List("LoadCases")[^1].Items![5] is not { Kind: Kind.Int32 or Kind.Int16 or Kind.Byte } own) throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        own.Number = 0;
        AddLimitStateEntries(states);
    }

    /// <summary>A copied case starts from zero, whatever the case it was copied from starts from; the save gives it its own start after
    /// (<see cref="SetInitialCase"/>). A new modal history and a new hyperstatic case kept the copied case's P-DELTA and the save was
    /// refused (the 0.5.2 test on s5.sdb, 2027-01-01).</summary>
    static void FromZero(Value loadCase)
    {
        if (loadCase.Items![6] is not { Kind: Kind.Raw, Bytes.Length: >= 4 } six) return;
        six.Bytes = (byte[])six.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(six.Bytes, 0);
    }

    /// <summary>A new case after the last: a copy of the model's last linear static case of one pattern with no run block
    /// and its own place (what <see cref="AddStaticCase"/> starts from).</summary>
    Value CopyStaticCase(string name)
    {
        var cases = List("LoadCases");
        if (cases.Any(c => c.Field("Name")?.Text == name)) throw new InvalidDataException($"The model already has a load case {name}.");
        var template = cases.LastOrDefault(c => Is(c, "ANALYSISCASEARRAY", 9) && c.Field("Type")?.Number == 1 && c.Field("NumLoads")?.Number == 1
                && c.Field("Loads")?.Items is [{ } load] && load.Field("LoadType")?.Number == 1)
            ?? throw NoTemplate("a linear static case of one load pattern");
        var loadCase = Fresh(template);
        FromZero(loadCase);
        SetText(loadCase.Field("Name")!, name);
        SetText(loadCase.Field("Name2")!, name);
        var bytes = CaseBytes(loadCase);
        if (BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(CasePlace)) != cases.IndexOf(template))
            throw NoTemplate($"load case {template.Field("Name")?.Text}'s own place in its record");
        Array.Clear(bytes, CaseHasResults, CaseRunEnd - CaseHasResults);
        Array.Clear(bytes, CaseRunId, 4);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CasePlace), cases.Count);
        cases.Add(loadCase);
        Recount("LoadCases");
        return loadCase;
    }

    /// <summary>Adds a moving load case of one lane assignment, as LoadCases.Moving.SetCase and the Lane Assignments and
    /// Lanes Loaded imports did (P17c CPM-MOVE, P17e CPM-MV3, P17f CPM-MV1, SAP2000 26.3, 2026-12-16). The record is the
    /// copy <see cref="AddStaticCase"/> starts from, with only what those saves showed differing from a linear static
    /// case: type 9, no second name, field 5 0, no loads, the assignment (vehicle class and lanes by place from 1, scale,
    /// min and max lanes loaded, then 1), one lane factor (0, 1, 1.0) for each lane of the model (SAP2000's MultiLane
    /// factors k -> 1), and design type 9 (Vehicle Live) with second code 2 (Short-Term Composite) in its run record.
    /// Each design limit state's case list takes an entry (0, 0), as for a new nonlinear case. More assignments: the
    /// overload below (P23b-d).</summary>
    public void AddMovingCase(string name, string vehicleClass, double scale, int minLoaded, int maxLoaded, IReadOnlyList<string> lanes)
        => AddMovingCase(name, [new MovingAssignment(vehicleClass, scale, minLoaded, maxLoaded, lanes)]);

    /// <summary>One lane assignment of a moving load case: vehicle class, scale, min and max lanes loaded, lanes.</summary>
    public sealed record MovingAssignment(string Class, double Scale, int MinLoaded, int MaxLoaded, IReadOnlyList<string> Lanes);

    /// <summary>The S_AD records of a moving load case's assignments as SAP2000 26.3 saved them (P17c one; P23c two and
    /// P23d three on CPM-MOVE, 2026-12-17): 0, the class and lanes by place from 1, scale, min and max lanes loaded (min 0
    /// in P23d's third), the lanes, then the assignment's own number from 1.</summary>
    List<Value> MovingAssignmentRecords(string name, IReadOnlyList<MovingAssignment> assignments)
    {
        if (assignments.Count == 0) throw new ArgumentException("A moving load case needs at least one lane assignment.");
        var misc = root.Field("BridgeMisc") ?? throw NoTemplate("the lanes' place");
        var allLanes = misc.Field("Lanes")?.Items ?? [];
        var classes = misc.Field("VehicleClasses")?.Items ?? [];
        static Value Int(string? field, long n) => new() { Kind = Kind.Int32, Name = field, Number = n };
        var records = new List<Value>();
        foreach (var a in assignments)
        {
            var places = a.Lanes.Select(l => allLanes.FindIndex(x => x.Field("Name")?.Text == l) is var k and >= 0 ? k + 1 : throw new InvalidDataException($"The model has no lane {l}.")).ToList();
            var cls = classes.FindIndex(x => x.Field("Name")?.Text == a.Class) is var c and >= 0 ? c + 1 : throw new InvalidDataException($"The model has no vehicle class {a.Class}.");
            if (a.MinLoaded < 0 || a.MaxLoaded < Math.Max(1, a.MinLoaded) || a.MaxLoaded > Math.Max(1, a.Lanes.Count)) throw Refused($"moving load case {name} loading {a.MinLoaded} to {a.MaxLoaded} of its {a.Lanes.Count} lanes");
            var scaleValue = new Value { Kind = Kind.Double, Name = "Scale" };
            SetDouble(scaleValue, a.Scale);
            var r = new Value
            {
                Kind = Kind.Record, Class = "S_AD", Format = 1,
                Items = [Int(null, 0), Int("Class", cls), scaleValue, Int("MinLoaded", a.MinLoaded), Int("MaxLoaded", a.MaxLoaded), Int("NumLanes", places.Count),
                    new Value { Kind = Kind.List, Name = "Lanes", Items = places.Select(p => Int(null, p)).ToList() }, Int(null, records.Count + 1)],
            };
            Count(r.Field("Lanes")!);
            records.Add(r);
        }
        return records;
    }

    /// <summary>Adds a moving load case of one or more lane assignments (P17c one, P23b one over six lanes; P23c, P23d
    /// two and three), as the one-assignment summary above says.</summary>
    /// <param name="multiLane">Its MultiLane scale factors for one lane loaded, two and so on; null for SAP2000's 1.</param>
    public void AddMovingCase(string name, IReadOnlyList<MovingAssignment> assignments, IReadOnlyList<double>? multiLane = null)
    {
        Unlocked();
        var allLanes = root.Field("BridgeMisc")?.Field("Lanes")?.Items ?? [];
        var records = MovingAssignmentRecords(name, assignments);
        var states = NewCaseLimitStates();
        var loadCase = CopyStaticCase(name);
        if (loadCase.Items![5].Kind is not (Kind.Int32 or Kind.Int16 or Kind.Byte) || loadCase.Field("NumLoads") is not { } numLoads || loadCase.Field("Loads") is not { } loads
            || loadCase.Field("NumMovingAssignments") is not { Number: 0 } numMoving || loadCase.Field("MovingAssignments") is not { Items: null } moving
            || loadCase.Field("LaneFactors")?.Items is not { } factors || factors.Count != allLanes.Count || loadCase.Field("NumLaneFactors")?.Number != allLanes.Count
            || factors.Any(f => f.Items is not [{ Number: 0 }, { Kind: Kind.Int32 }, { Kind: Kind.Double }]))
            throw NoTemplate("a linear static case of the shape SAP2000 26.3 saved, with a lane factor for each lane");
        SetText(loadCase.Field("Name2")!, "");
        loadCase.Field("Type")!.Number = 9;
        loadCase.Items[5].Number = 0;
        numLoads.Number = 0;
        loads.Items = null;
        numMoving.Number = records.Count;
        moving.Items = records;
        Count(moving);
        foreach (var f in factors) { f.Items![1].Number = 1; SetDouble(f.Items[2], 1); }
        for (var k = 0; k < factors.Count && k < (multiLane?.Count ?? 0); k++) SetDouble(factors[k].Items![2], multiLane![k]);
        if (multiLane?.Any(v => v != 1) == true) NumberLaneFactors(loadCase, factors);
        var bytes = CaseBytes(loadCase);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CaseType), 9);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CaseType2), 2);
        AddToLimitStates(states);
    }

    /// <summary>A moving load case's lane assignments replaced, as the Lane Assignments and Lanes Loaded imports changed
    /// CPM-MOVE from one assignment (P17c) to two (P23c) and three (P23d), SAP2000 26.3 2026-12-17: only its assignment
    /// list and count change; its lane factors and run record stay.</summary>
    public void SetMovingAssignments(string name, IReadOnlyList<MovingAssignment> assignments)
    {
        Unlocked();
        var c = List("LoadCases").FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no load case {name}.");
        if (c.Field("Type")?.Number != 9 || c.Field("NumMovingAssignments") is not { } num || c.Field("MovingAssignments") is not { } list) throw Refused($"lane assignments of load case {name}, which is not a moving load case");
        var records = MovingAssignmentRecords(name, assignments);
        num.Number = records.Count;
        list.Items = records;
        Count(list);
    }

    /// <summary>Factors of the engineer's own are numbered by the lanes loaded, and field 19 says how many there are (C1n, SAP2000 26.3,
    /// 2026-12-23: CPM-MOVE at 1.2 and 1.1).</summary>
    static void NumberLaneFactors(Value loadCase, List<Value> factors)
    {
        loadCase.Items![19].Number = factors.Count;
        for (var k = 0; k < factors.Count; k++) factors[k].Items![1].Number = k + 1;
    }

    /// <summary>Gives a moving load case other MultiLane scale factors, for one lane loaded, two and so on (C1n).</summary>
    public void SetMultiLaneFactors(string name, IReadOnlyList<double> multiLane)
    {
        Unlocked();
        var c = List("LoadCases").FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no load case {name}.");
        if (!IsMovingCase(c) || c.Field("LaneFactors")?.Items is not { } factors || factors.Count < multiLane.Count) throw Refused($"{multiLane.Count} MultiLane scale factors in load case {name}");
        // One the rows leave out is SAP2000's 1.
        for (var k = 0; k < factors.Count; k++) SetDouble(factors[k].Items![2], k < multiLane.Count ? multiLane[k] : 1);
        NumberLaneFactors(c, factors);
    }

    /// <summary>Each design limit state's case list that lists every case (sap-kinds-am N01: the pile's two limit states;
    /// Model-B's are empty and stay so), checked before a new case goes in.</summary>
    List<(Value State, Value Count, List<Value> List)> NewCaseLimitStates()
    {
        var before = List("LoadCases").Count;
        var states = new List<(Value State, Value Count, List<Value> List)>();
        foreach (var options in root.Field("ComboOptions")?.Items ?? [])
            foreach (var state in options.Field("LimitStates")?.Items ?? [])
            {
                if (state.Field("CaseSelection") is not { } selection || state.Items is not { Count: > 2 } sf || sf[2].Kind != Kind.Int32) throw NoTemplate("a design limit state's case list");
                var list = selection.Items ?? [];
                if (list.Count == 0 && sf[2].Number == 0) continue;
                if (list.Count != before || sf[2].Number != before || list[0] is not { Class: "S_ComboLoadCaseSelectionState", Format: 1, Items.Count: 2 })
                    throw NoTemplate("a design limit state's case list as the saves showed it");
                states.Add((state, sf[2], list));
            }
        return states;
    }

    /// <summary>The new case's entry in each of those lists: both numbers 0 (N01, P17c).</summary>
    void AddToLimitStates(List<(Value State, Value Count, List<Value> List)> states)
    {
        foreach (var (state, count, list) in states)
        {
            var entry = Clone(list[0]);
            entry.Items![0].Number = 0;
            entry.Items[1].Number = 0;
            list.Add(entry);
            count.Number = list.Count;
            Count(state.Field("CaseSelection")!);
        }
    }

    /// <summary>Adds a nonlinear static case with its load patterns and factors and P-Delta geometric nonlinearity, as
    /// StaticNonlinear.SetCase, SetLoads and SetGeometricNonlinearity(P-Delta) do (sap-kinds-am N01 against the pile
    /// P01, SAP2000 26.3, Ahmed's PC 2026-12-06: ULT-NL with DEAD 1.2 and Live 1.7). The record is the linear static case
    /// <see cref="AddStaticCase"/> makes, with only what N01 showed changing: case type 2, no second name, field 5 0,
    /// bytes 4-7 of field 6 the first modal case's place (2 on the pile), the first byte of geometric nonlinearity 1 (P-Delta) and, in the load application block,
    /// the monitored joint's place (1-based): SAP2000's default, the first joint at the highest Z (joint 183 of the pile,
    /// U1). Every other nonlinear parameter stays SAP2000's default the record holds. Bytes 4-7 of field 6 are the modal
    /// case's place (P17a, 2026-12-16: an RS case on CPM-MOD has CPM-MOD's 17 there), the first modal case's. The same byte is 0 for no geometric
    /// nonlinearity and 2 for P-Delta plus large displacements, and the first four bytes of field 6 name the case it
    /// starts from by its place (1-based, 0 for zero): P15f (SAP2000 26.3, 2026-12-15) CPM-NL0, CPM-NLG2 after
    /// SetGeometricNonlinearity 2, and CPM-NLI after SetInitialCase CPM-NL0 (10, CPM-NL0's place) differ in nothing else.</summary>
    public void AddNonlinearStaticCase(string name, IReadOnlyList<(string Pattern, double Factor)> loads, string geometric = "P-Delta", string? initialCase = null)
    {
        byte geo = geometric.ToUpperInvariant() switch { "NONE" => 0, "P-DELTA" => 1, "LARGE DISPL" or "P-DELTA AND LARGE DISPLACEMENTS" or "P-DELTA PLUS LARGE DISPLACEMENTS" => 2, _ => 255 };
        if (geo == 255) throw Refused($"nonlinear static case {name} with geometric nonlinearity {geometric} (not in SAP2000's saves)");
        var initial = 0;
        if (initialCase is { Length: > 0 } && !initialCase.Equals("Zero", StringComparison.OrdinalIgnoreCase))
        {
            initial = List("LoadCases").FindIndex(x => x.Field("Name")?.Text == initialCase) + 1;
            if (initial == 0) throw Refused($"nonlinear static case {name} starting from {initialCase}, which the file has no case of");
            if (List("LoadCases")[initial - 1].Field("Type")?.Number != 2) throw Refused($"nonlinear static case {name} starting from {initialCase}, which is not a nonlinear static case (only that was in SAP2000's save)");
        }
        // Bytes 4-7 of field 6 are the modal case's place (1-based): P17a's CPM-RSM on CPM-MOD has 17 there, the RS cases
        // on MODAL 2. N01 and P15f's nonlinear cases had 2, MODAL's place on the pile: the first modal case's place.
        var modal = List("LoadCases").FindIndex(x => x.Field("Type")?.Number == 3) + 1;
        // With no modal case in the file the place is 0 (C1l NL-NOM, SAP2000 26.3, 2026-12-23).
        var joints = List("Points");
        if (joints.Count == 0) throw NoTemplate("a joint to monitor");
        var top = 0;
        for (var i = 1; i < joints.Count; i++) if (joints[i].Items![JZ].Double > joints[top].Items![JZ].Double) top = i;
        var states = LimitStateLists();
        AddStaticCase(name, loads);
        AddLimitStateEntries(states);
        var c = List("LoadCases")[^1];
        var block = c.Field("NonlinearDisp")?.Items is [{ Items: [{ Kind: Kind.Raw } disp, ..] }] ? disp : null;
        if (c.Items![5].Kind is not (Kind.Int32 or Kind.Int16 or Kind.Byte) || c.Items[6] is not { Kind: Kind.Raw, Bytes.Length: > 4 } six
            || c.Field("Nonlinearity")?.Items is not [{ Kind: Kind.Raw, Bytes.Length: > 1 } nonlinear] || block is not { Bytes.Length: >= 8 })
            throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        SetText(c.Field("Name2")!, "");
        c.Field("Type")!.Number = 2;
        c.Items[5].Number = 0;
        six.Bytes = (byte[])six.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(six.Bytes.AsSpan(4), modal);
        BinaryPrimitives.WriteInt32LittleEndian(six.Bytes.AsSpan(0), initial);
        nonlinear.Bytes = (byte[])nonlinear.Bytes.Clone(); nonlinear.Bytes[1] = geo;
        block.Bytes = (byte[])block.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(block.Bytes.AsSpan(4), top + 1);
    }

    /// <summary>Adds a linear direct integration history case of ground accelerations, as LoadCases.DirHistLinear.SetCase,
    /// SetTimeStep and SetLoads do (P16a, SAP2000 26.3, Ahmed's PC 2026-12-16: CPM-THL, 20 steps of 0.01, Accel U1 with
    /// RAMPTH, 9.80665, arrival 0.5). The record is the linear static case <see cref="AddStaticCase"/> makes, with what
    /// CPM-THL showed changing: case type 7, no second name, field 5 0, case codes 5 and 2, byte 75 of the load
    /// application block 0, the output steps and step size at bytes 44 and 48 of the solution control, and the loads:
    /// each entry load type 2, its direction 1 to 3 in the pattern's place, the function's place (1-based) in the four
    /// bytes after it, the time factor in the eight after those, the arrival time in the first eight bytes of the entry's
    /// last block, whose bytes 33, 37, 41 and 45 are 0. An angle and a time factor: <see cref="AddHistoryCase"/>.</summary>
    public void AddLinearHistoryCase(string name, int steps, double stepSize, IReadOnlyList<(string Direction, string Function, double Factor, double Arrival)> loads) =>
        AddHistoryCase(name, 7, null, steps, stepSize, [.. loads.Select(l => new TimedLoad(true, l.Direction, l.Function, l.Factor, 1, l.Arrival))]);

    /// <summary>Where the second part of a case's load application block starts, after its number of stages and their list
    /// (S08, 2026-12-22) and its number of objects to remove and theirs (CD2, 2026-12-23): the byte places named in this file count from the start of the block of a case with neither.</summary>
    internal const int Disp = 30;

    /// <summary>The modal combinations by their number from 1, in SAP2000's words.</summary>
    internal static readonly string[] ModalCombos = ["CQC", "SRSS", "ABS", "GMC", "10 Percent", "Double Sum"];

    /// <summary>Adds a history case of load patterns, or a buckling case, as S06 saved CPM-LMH (5, linear modal), CPM-FNA (6,
    /// nonlinear modal), CPM-LD (7, linear direct), CPM-NLD (8, nonlinear direct) and CPM-BUC (10) with SAP2000's own
    /// settings (SAP2000 26.3, 2026-12-22). The record is the linear static case <see cref="AddStaticCase"/> makes, with
    /// the type's number, no second name, field 5 0, case code 2 (5 for buckling); a modal history names its modal case at
    /// bytes 4-7 of field 6; a direct history has byte 75 of the load application block 0. A history's steps and step size
    /// are at bytes 44 and 48 of the solution control, and each load has the function's place, the time factor and the
    /// arrival time where a ground acceleration has them (<see cref="AddLinearHistoryCase"/>). Buckling's six modes are
    /// the 6 at byte 40 every case has.</summary>
    public void AddPatternCase(string name, int type, string? modalCase, int steps, double stepSize, IReadOnlyList<(string Pattern, string? Function, double Factor, double Arrival)> loads)
    {
        if (type is not (5 or 6 or 7 or 8 or 10)) throw Refused($"load case {name} of type {type}");
        if (loads.Count == 0) throw new ArgumentException("A case needs at least one load.");
        var history = type != 10;
        if (history && (steps < 1 || !(stepSize > 0))) throw Refused($"history case {name} with {steps} steps of {stepSize}");
        var modal = 0;
        if (type is 5 or 6)
        {
            var cases = List("LoadCases");
            modal = cases.FindIndex(x => x.Field("Name")?.Text == modalCase) + 1;
            if (modal == 0) throw new InvalidDataException($"The model has no load case {modalCase}.");
            if (cases[modal - 1].Field("Type")?.Number != 3) throw Refused($"modal history case {name} on {modalCase}, which is not a modal case");
        }
        var functions = List("Functions");
        var places = loads.Select(l => history ? functions.FindIndex(x => x.Field("Name")?.Text == l.Function) + 1 : 0).ToList();
        if (history && places.IndexOf(0) is >= 0 and var none) throw new InvalidDataException($"The model has no function {loads[none].Function}.");
        var states = LimitStateLists();
        AddStaticCase(name, [.. loads.Select(l => (l.Pattern, l.Factor))]);
        AddLimitStateEntries(states);
        var c = List("LoadCases")[^1];
        var block = CaseBlock(c, "NonlinearDisp") is { Bytes.Length: > 75 - Disp } disp ? disp : null;
        var control = c.Field("SolutionControl")?.Items is [{ Kind: Kind.Raw, Bytes.Length: >= 56 } sc] ? sc : null;
        var items = c.Field("Loads")!.Items!;
        if (c.Items![5].Kind is not (Kind.Int32 or Kind.Int16 or Kind.Byte) || block is null || control is null || c.Items[6] is not { Kind: Kind.Raw, Bytes.Length: >= 8 } six || items.Count != loads.Count
            || items.Any(e => e.Items is not [{ Kind: Kind.Int32 }, _, _, { Kind: Kind.Double, Bytes.Length: 8 }, { Kind: Kind.Int32 }, _, _, _, { Kind: Kind.Raw, Bytes.Length: 49 }]))
            throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        SetText(c.Field("Name2")!, "");
        c.Field("Type")!.Number = type;
        c.Items[5].Number = 0;
        six.Bytes = (byte[])six.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(six.Bytes.AsSpan(4), modal);
        BinaryPrimitives.WriteInt32LittleEndian(CaseBytes(c).AsSpan(CaseType2), history ? 2 : 5);
        if (type is 7 or 8) { block.Bytes = (byte[])block.Bytes.Clone(); block.Bytes[75 - Disp] = 0; }
        if (!history) return;
        control.Bytes = (byte[])control.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(control.Bytes.AsSpan(44), steps);
        BinaryPrimitives.WriteDoubleLittleEndian(control.Bytes.AsSpan(48), stepSize);
        for (var i = 0; i < items.Count; i++)
        {
            var twelve = new byte[12];
            BinaryPrimitives.WriteInt32LittleEndian(twelve, places[i]);
            BinaryPrimitives.WriteDoubleLittleEndian(twelve.AsSpan(4), 1); // the time factor
            items[i].Items![3].Bytes = twelve[..8];
            items[i].Items![4].Number = BinaryPrimitives.ReadInt32LittleEndian(twelve.AsSpan(8));
            var last = new byte[49];
            BinaryPrimitives.WriteDoubleLittleEndian(last, loads[i].Arrival);
            items[i].Items![8].Bytes = last;
        }
    }

    /// <summary>Adds a response spectrum case on a modal case, as LoadCases.ResponseSpectrum.SetCase, SetModalCase,
    /// SetLoads, SetDirComb, SetDampConstant and SetEccentricity do (P16a CPM-RSX and CPM-RSY on MODAL, P17a CPM-RSM on
    /// CPM-MOD, SAP2000 26.3, Ahmed's PC 2026-12-16). The record is the linear static case <see cref="AddStaticCase"/>
    /// makes, with what those cases showed changing: case type 4, no second name, field 5 0, case codes 5 and 2, the modal
    /// case's place (1-based) at bytes 4-7 of field 6; the direction combination at byte 31 of the load application block
    /// (1 SRSS, 2 ABS) with its factor as a double at byte 35 (1 for SRSS, the ABS factor), the constant damping at byte 92;
    /// the eccentricity at byte 55 of the case's own block; each load type 2, its direction 1 to 3 in the pattern's place,
    /// the function's place in the first four bytes of the next block, the angle in the entry's sixth item. The design
    /// limit states take entries (0, 2) and (0, 0). The modal combination is the whole number at byte 43 of the load
    /// application block (<see cref="ModalCombos"/>, S07 RS-SRSS to RS-DSUM, 2026-12-22) and CQC3 is direction 3 (S07
    /// RS-CQC3), all with SAP2000's GMC factors (1 and 0), rigid response SRSS and td 60. Only global loads and a time
    /// factor of 1 were in the saves; others are refused.</summary>
    public void AddResponseSpectrumCase(string name, string modalCase, string dirCombo, double absFactor, double damping, double eccentricity,
        IReadOnlyList<(string Direction, string Function, double Factor, double Angle)> loads, string modalCombo = "CQC")
    {
        if (loads.Count == 0) throw new ArgumentException("A case needs at least one load.");
        var cases = List("LoadCases");
        var modal = cases.FindIndex(x => x.Field("Name")?.Text == modalCase) + 1;
        if (modal == 0) throw new InvalidDataException($"The model has no load case {modalCase}.");
        if (cases[modal - 1].Field("Type")?.Number != 3) throw Refused($"response spectrum case {name} on {modalCase}, which is not a modal case");
        var dir = dirCombo.ToUpperInvariant() switch { "SRSS" => 1, "ABS" => 2, "CQC3" => 3, _ => 0 };
        if (dir == 0) throw Refused($"response spectrum case {name} with direction combination {dirCombo} (only SRSS, ABS and CQC3 were in SAP2000's saves)");
        var modes = Array.FindIndex(ModalCombos, x => x.Equals(modalCombo, StringComparison.OrdinalIgnoreCase)) + 1;
        if (modes == 0) throw Refused($"response spectrum case {name} with modal combination {modalCombo}");
        var patterns = List("LoadPatterns");
        if (patterns.Count == 0) throw NoTemplate("a load pattern");
        var functions = List("Functions");
        var entries = new List<(int Direction, int Function, double Factor, double Angle)>();
        foreach (var (direction, function, factor, angle) in loads)
        {
            var d = Array.IndexOf(AccelWays, direction.ToUpperInvariant()) + 1;
            if (d == 0) throw Refused($"response spectrum case {name} with a load {direction} (U1 to U3 and R1 to R3 are SAP2000's)");
            var f = functions.FindIndex(x => x.Field("Name")?.Text == function) + 1;
            if (f == 0) throw new InvalidDataException($"The model has no function {function}.");
            entries.Add((d, f, factor, angle));
        }
        var states = LimitStateLists();
        AddStaticCase(name, [(patterns[0].Field("Name")!.Text, 1)]);
        AddLimitStateEntries(states, first: 2);
        var c = List("LoadCases")[^1];
        var block = CaseBlock(c, "NonlinearDisp") is { Bytes.Length: >= 100 - Disp } disp ? disp : null;
        var list = c.Field("Loads")!;
        if (c.Items![5].Kind is not (Kind.Int32 or Kind.Int16 or Kind.Byte) || block is null || c.Items[6] is not { Kind: Kind.Raw, Bytes.Length: >= 8 } six
            || list.Items is not [{ Items: [{ Kind: Kind.Int32 }, _, _, { Kind: Kind.Double, Bytes.Length: 8 }, { Kind: Kind.Int32 }, _, { Kind: Kind.Double }, _, { Kind: Kind.Raw, Bytes.Length: 49 }] } first])
            throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        SetText(c.Field("Name2")!, "");
        c.Field("Type")!.Number = 4;
        c.Items[5].Number = 0;
        six.Bytes = (byte[])six.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(six.Bytes.AsSpan(4), modal);
        var bytes = CaseBytes(c);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CaseType), 5);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CaseType2), 2);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(55), eccentricity);
        block.Bytes = (byte[])block.Bytes.Clone();
        block.Bytes[31 - Disp] = (byte)dir;
        BinaryPrimitives.WriteDoubleLittleEndian(block.Bytes.AsSpan(35 - Disp), dir == 2 ? absFactor : 1);
        BinaryPrimitives.WriteInt32LittleEndian(block.Bytes.AsSpan(43 - Disp), modes);
        BinaryPrimitives.WriteDoubleLittleEndian(block.Bytes.AsSpan(92 - Disp), damping);
        var items = new List<Value>();
        foreach (var (direction, function, factor, angle) in entries)
        {
            var e = Clone(first);
            e.Field("LoadType")!.Number = 2;
            e.Field("LoadPattern")!.Number = direction;
            var eight = new byte[8];
            BinaryPrimitives.WriteInt32LittleEndian(eight, function);
            e.Items![3].Bytes = eight;
            e.Items[4].Number = 0;
            SetDouble(e.Items[6], angle);
            SetDouble(e.Field("ScaleFactor")!, factor);
            items.Add(e);
        }
        list.Items = items;
        c.Field("NumLoads")!.Number = items.Count;
        Count(list);
    }

    /// <summary>Adds a hyperstatic case of a linear static base case, as LoadCases.HyperStatic.SetCase and SetBaseCase do
    /// (P17a, SAP2000 26.3, Ahmed's PC 2026-12-16: CPM-HYP on CPM-PT8). The record is the linear static case
    /// <see cref="AddStaticCase"/> makes, with what CPM-HYP showed changing: case type 14, no second name, field 5 0, no
    /// loads, the base case's place (1-based) at bytes 8-11 of field 6, case codes 8 (Other) and 3 (Long-Term Composite),
    /// and an entry of 0 and 0 in each design limit state's case list. SAP2000's hyperstatic case has no scale factor. One with no
    /// base case yet (<paramref name="baseCase"/> null) has 0 there (C1m HYP-NL, 2026-12-23: SAP2000's SetBaseCase refused the nonlinear
    /// static case NL1, so the base is a linear static case only).</summary>
    public void AddHyperstaticCase(string name, string? baseCase)
    {
        var cases = List("LoadCases");
        var b = cases.FindIndex(x => x.Field("Name")?.Text == baseCase) + 1;
        if (b == 0 && baseCase is not null) throw new InvalidDataException($"The model has no load case {baseCase}.");
        if (b > 0 && cases[b - 1].Field("Type")?.Number != 1) throw Refused($"hyperstatic case {name} on {baseCase}, which is not a linear static case (SAP2000 26.3 takes no other, C1m)");
        var patterns = List("LoadPatterns");
        if (patterns.Count == 0) throw NoTemplate("a load pattern");
        var states = LimitStateLists();
        AddStaticCase(name, [(patterns[0].Field("Name")!.Text, 1)]);
        AddLimitStateEntries(states);
        var c = List("LoadCases")[^1];
        if (c.Items![5].Kind is not (Kind.Int32 or Kind.Int16 or Kind.Byte) || c.Items[6] is not { Kind: Kind.Raw, Bytes.Length: >= 12 } six)
            throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        SetText(c.Field("Name2")!, "");
        c.Field("Type")!.Number = 14;
        c.Items[5].Number = 0;
        six.Bytes = (byte[])six.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(six.Bytes.AsSpan(8), b);
        var list = c.Field("Loads")!;
        list.Items = null; list.Rows = list.Columns = 0;
        c.Field("NumLoads")!.Number = 0;
        var bytes = CaseBytes(c);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CaseType), 8);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CaseType2), 3);
    }

    /// <summary>Each design limit state's case list, which takes an entry for a new case with both numbers 0 (N01: the
    /// pile's two limit states, though its DEAD and Live cases have 2 there).</summary>
    List<(Value State, Value Count, List<Value> List)> LimitStateLists()
    {
        var before = List("LoadCases").Count;
        var states = new List<(Value State, Value Count, List<Value> List)>();
        foreach (var options in root.Field("ComboOptions")?.Items ?? [])
            foreach (var state in options.Field("LimitStates")?.Items ?? [])
            {
                if (state.Field("CaseSelection") is not { } selection || state.Items is not { Count: > 2 } sf || sf[2].Kind != Kind.Int32) throw NoTemplate("a design limit state's case list");
                var list = selection.Items ?? [];
                if (list.Count == 0 && sf[2].Number == 0) continue;
                if (list.Count != before || sf[2].Number != before || list[0] is not { Class: "S_ComboLoadCaseSelectionState", Format: 1, Items.Count: 2 })
                    throw NoTemplate("a design limit state's case list as the saves showed it");
                states.Add((state, sf[2], list));
            }
        return states;
    }

    /// <summary>Puts a load case in an automatic design combination limit state (design 1 steel, 2 concrete, 3 aluminum, 4 cold formed;
    /// kind 1 strength, 2 deflection), or takes it out: its entry's second number becomes 2, as for every case a limit state uses (y002;
    /// W9's LS-ST), or 1, as y002 left the LIVE moved out. A design the file has no such options for yet gets the steel ones' record,
    /// every case left out; the numbers of aluminum and cold formed follow the combinations table's own order. Neither is proven.</summary>
    public void UseInLimitState(string name, long design, int kind, bool use = true)
    {
        Unlocked();
        var place = List("LoadCases").FindIndex(x => x.Field("Name")?.Text == name);
        if (place < 0) throw new InvalidDataException($"The model has no load case {name}.");
        DesignOptions(design);
        var state = (root.Field("ComboOptions")?.Items ?? []).Where(o => o.Items![0].Number == design).SelectMany(o => o.Field("LimitStates")?.Items ?? []).FirstOrDefault(s => s.Items![0].Number == kind);
        var list = state?.Field("CaseSelection")?.Items;
        if (list is null || place >= list.Count) throw NoTemplate("a design limit state's case list with that case");
        list[place].Items![1].Number = use ? 2 : 1;
        // The limit state says whether it has any case (C1r, 2026-12-23: 0 once DEAD and Live were out of it).
        state!.Items![1].Number = list.Exists(x => x.Items![1].Number == 2) ? 1 : 0;
    }

    /// <summary>The words of the automatic combinations' designs, by their number from 1.</summary>
    internal static readonly (long Number, string Word)[] DesignWords = [(1, "Steel"), (2, "Concrete"), (7, "Aluminum"), (8, "Coldformed")]; // 7 and 8 and their words: Q06 of 2026-12-31 (they were 3 and 4 here)
    public static long DesignNumber(string word) => Array.Find(DesignWords, w => w.Word.Equals(word.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)).Number;

    /// <summary>Whether SAP2000 makes a design's combinations itself (the tick of Select Design Combos), in a file that has no such options for the design yet.</summary>
    public void SetAutomaticCombinations(string design, bool on)
    {
        Unlocked();
        var number = DesignNumber(design);
        DesignOptions(number);
        root.Field("ComboOptions")!.Items!.First(o => o.Items![0].Number == number).Items![1].Number = on ? 1 : 0;
    }

    /// <summary>
    /// Analyze > Set Analysis Options, Design and Response Recovery Options and Analysis Model for Nonlinear Hinges: the run record, by byte.
    /// A field no save of SAP2000's shows changed alone (sap-vars v001 to v013) is named not proven: the parallel cores, the process of its
    /// own, no memory-mapped files, initial stiffness or mixed hinge damping. Their places and numbers are those of the same record in
    /// ETABS's file, whose other fields stand in the same order (2026-12-31). // ETABS itself
    /// </summary>
    public void SetAnalysisOptions(IReadOnlyDictionary<string, string> to)
    {
        Unlocked();
        var run = root.Field("RunOptions");
        if (run is not { Format: 7, Items.Count: > 8 } || run.Items[8] is not { Kind: Kind.Raw, Bytes.Length: 63 } raw) throw NoTemplate("the analysis options' record");
        var b = (byte[])raw.Bytes.Clone();
        void Int(int at, int v) => BitConverter.GetBytes(v).CopyTo(b, at);
        foreach (var (key, value) in to)
        {
            int Choice(params (string Word, int Number)[] list) => list.FirstOrDefault(c => c.Word.Equals(value, StringComparison.OrdinalIgnoreCase)) is { Word: not null } c ? c.Number
                : throw Refused($"the analysis option {key} {value}; it is one of {string.Join(", ", list.Select(c => c.Word))}");
            int Whole(int most) => E2k.E2kText.TryNumber(value, out var v) && v == Math.Floor(v) && v >= 0 && v <= most ? (int)v : throw Refused($"the analysis option {key} {value}");
            var free = value.Trim().Length == 0;
            switch (key)
            {
                case "Solver": b[3] = (byte)(free ? 1 : Choice(("Standard", 0), ("Advanced", 1), ("Multithreaded", 2))); break;
                case "SolverProc": b[17] = (byte)(free ? 0 : Choice(("Auto", 0), ("GUI Process", 1), ("Analysis Process", 2), ("Separate Process", 2))); break;
                case "NumParallel": Int(21, free ? 1 : Whole(256)); break;
                case "HingeOpt": b[25] = (byte)(free ? 0 : Choice(("In Elements", 0), ("As Links", 1))); break;
                case "HingeLnkOpt": Int(26, free ? 2 : Choice(("Initial Stiffness", 1), ("Tangent Stiffness", 2), ("Mixed", 3))); break;
                case "LinkF0": BitConverter.GetBytes(free ? 0 : E2k.E2kText.TryNumber(value, out var f) && f is >= 0 and <= 1 ? f : throw Refused($"the analysis option {key} {value}")).CopyTo(b, 30); break;
                case "NumAThreads": Int(38, free ? 0 : Whole(256)); break;
                case "MaxFileSize": Int(42, free ? 0 : Whole(int.MaxValue)); break;
                case "NumDThreads": Int(46, free ? 0 : Whole(256)); break;
                case "NumRThreads": Int(50, free ? 0 : Whole(256)); break;
                case "UseMMFiles": Int(54, free ? 0 : Choice(("Program Determined", 0), ("Yes", 1), ("No", -1))); break;
                case "AllowDiff": b[58] = (byte)(free ? 0 : Choice(("No", 0), ("Yes", 1))); break;
                case "StiffCase":
                    var place = free || value.Equals("None", StringComparison.OrdinalIgnoreCase) ? 0 : List("LoadCases").FindIndex(c => c.Field("Name")?.Text == value) + 1;
                    if (place == 0 && !free && !value.Equals("None", StringComparison.OrdinalIgnoreCase)) throw Refused($"the stiffness case {value}, which is not a load case of the model");
                    run.Items[2].Number = run.Items[2].Number & 0xFFFF | (long)place << 16; // sap-vars v006
                    break;
                default: throw Refused($"the analysis option {key} {value}");
            }
            // HingeLnkOpt Initial Stiffness and Mixed with its LinkF0: SAP2000 26.3 opened, kept and listed each (NPQ12 T7 and T8, 2026-12-31).
        }
        raw.Bytes = b;
    }

    /// <summary>A design's automatic combination options, made when the file has none for it.</summary>
    void DesignOptions(long design)
    {
        var all = root.Field("ComboOptions") ?? throw NoTemplate("the automatic combinations' place");
        if ((all.Items ?? []).Exists(o => o.Items![0].Number == design)) return;
        if (!Array.Exists(DesignWords, w => w.Number == design)) throw Refused($"the automatic combinations of design {design}");
        var cases = List("LoadCases");
        Value made;
        if (all.Items?.FirstOrDefault() is { } like)
        {
            made = Clone(like);
            // A modal case is not offered (0); the others are left out (1).
            foreach (var state in made.Field("LimitStates")?.Items ?? [])
                foreach (var entry in state.Field("CaseSelection")?.Items ?? []) if (entry.Items![1].Number == 2) entry.Items[1].Number = 1;
        }
        else
        {
            made = Blank("S_ComboOptions", 2);
            made.Items![1].Number = 1;
            var states = new List<Value>();
            foreach (var kind in new[] { 1, 2 })
            {
                var state = Blank("S_LimitStates", 1);
                state.Items![0].Number = kind;
                state.Items[1].Number = 1;
                state.Items[2].Number = cases.Count;
                SetList(state.Field("CaseSelection")!, [.. cases.Select(c => { var e = Blank("S_ComboLoadCaseSelectionState", 1); e.Items![1].Number = c.Field("Type")?.Number == 3 ? 0 : 1; return e; })]);
                states.Add(state);
            }
            made.Items[2].Number = states.Count;
            SetList(made.Field("LimitStates")!, states);
        }
        if (design == 2)
        {
            // Concrete has the strength combinations only (Q06, 2026-12-31).
            var strength = made.Field("LimitStates")!.Items!.Where(s => s.Items![0].Number == 1).ToList();
            made.Items![2].Number = strength.Count;
            SetList(made.Field("LimitStates")!, strength);
        }
        made.Items![0].Number = design;
        SetList(all, [.. (all.Items ?? []).Append(made).OrderBy(o => o.Items![0].Number)]);
        // Steel and concrete ones came back from SAP2000 as written (NPQ2, 2026-12-31); its own save of the other two is the same record (Q06).
    }

    /// <summary>An RS case's entry in the first limit state is (0, 2), in the others (0, 0) (P16a, P17a: first = 2).</summary>
    void AddLimitStateEntries(List<(Value State, Value Count, List<Value> List)> states, int first = 0)
    {
        var k = 0;
        foreach (var (state, count, list) in states)
        {
            var entry = Clone(list[0]);
            entry.Items![0].Number = 0;
            entry.Items[1].Number = k++ == 0 ? first : 0;
            list.Add(entry);
            count.Number = list.Count;
            Count(state.Field("CaseSelection")!);
        }
    }

    /// <summary>Gives a linear static case its list of load patterns and scale factors, as StaticLinear.SetLoads does
    /// (sap-writer x025, sap-writer-2 y001 to y004, SAP2000 26.3, 2026-12-04). Each entry is a copy of the case's first
    /// one with the pattern and factor set and its last 49 bytes empty (SAP2000 empties them on every entry it keeps).
    /// The case's design type becomes Dead when any pattern is Dead, else that of its patterns (all the saves had was
    /// Dead and Live); its second code follows the first pattern (y004 Dead first gives 1, x025 Live first keeps 2).
    /// Each combination that uses the case takes the largest design type of its cases (COMB1: 3 with LIVE, 1 when LIVE
    /// became Dead). Patterns of other design types, and combinations that use combinations, were not in the saves.</summary>
    public void SetCaseLoads(string loadCase, IReadOnlyList<(string Pattern, double Factor)> loads)
    {
        if (loads.Count == 0) throw new ArgumentException("A case needs at least one load.");
        Unlocked();
        var cases = List("LoadCases");
        var c = cases.FirstOrDefault(x => x.Field("Name")?.Text == loadCase) ?? throw new InvalidDataException($"The model has no load case {loadCase}.");
        if (!Is(c, "ANALYSISCASEARRAY", 9) || c.Field("Type")?.Number is not (1 or 10 or 13 or 17)) throw Refused($"the loads of case {loadCase}, which is not a linear static or buckling case");
        var list = c.Field("Loads")!;
        if (list.Items is not { Count: > 0 } old || old.Any(l => !Is(l, "LAARRAY", 2) || l.Field("LoadType")?.Number != 1 || l.Items![8].Kind != Kind.Raw))
            throw Refused($"the loads of case {loadCase}, which hold entries other than load patterns");
        var patterns = List("LoadPatterns");
        var types = new List<long>();
        var entries = new List<Value>();
        foreach (var (pattern, factor) in loads)
        {
            var p = patterns.FindIndex(x => x.Field("Name")?.Text == pattern);
            if (p < 0) throw new InvalidDataException($"The model has no load pattern {pattern}.");
            var type = patterns[p].Field("DesignType")!.Number;
            // Dead (1) and Live (3) were in the saves; any other type with known case codes is taken the same way (Ahmed
            // 2026-12-05: no refusals).
            if (!CaseCodes.ContainsKey(type)) throw NoTemplate($"the case codes of design type {type}");
            types.Add(type);
            var e = Clone(old[0]);
            e.Field("LoadPattern")!.Number = p + 1;
            SetDouble(e.Field("ScaleFactor")!, factor);
            e.Items![8].Bytes = new byte[e.Items[8].Bytes.Length];
            entries.Add(e);
        }
        var caseType = types.Contains(1) ? 1 : types[0];
        var place = cases.IndexOf(c) + 1;
        var combos = (root.Field("Combinations")?.Items ?? []).Where(x => (x.Field("Cases")?.Items ?? []).Any(e => e.Items?[0].Number == 0 && e.Field("Case")!.Number == place)).ToList();
        foreach (var combo in combos)
            if (combo.Items![22].Kind != Kind.Int32 && combo.Items[22].Kind != Kind.Int16 && combo.Items[22].Kind != Kind.Byte)
                throw Refused($"changing case {loadCase}, which combination {combo.Field("Name")?.Text} uses, a combination of a shape not seen");
        // Field 22 of a combination is the highest case type of its cases (P18). One that also uses combinations kept its
        // value in Model-B D06 (DStlS1, the case's type unchanged); a case type change there is refused, unseen.
        var kept = new List<(Value Combo, long Max)>();
        var typeChanges = BinaryPrimitives.ReadInt32LittleEndian(CaseBytes(c).AsSpan(CaseType)) != CaseCodes[caseType].Type;
        foreach (var combo in combos)
        {
            var max = 0L;
            foreach (var e in combo.Field("Cases")!.Items!.Where(e => e.Items?[0].Number == 0))
            {
                var k = cases[(int)e.Field("Case")!.Number - 1];
                max = Math.Max(max, k == c ? CaseCodes[caseType].Type : BinaryPrimitives.ReadInt32LittleEndian(CaseBytes(k).AsSpan(CaseType)));
            }
            // One that also takes in combinations is worked out again below, with those that take it in.
            if (combo.Field("Cases")!.Items!.Any(e => e.Items?[0].Number != 0)) continue;
            kept.Add((combo, max));
        }
        var bytes = CaseBytes(c);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CaseType), (int)CaseCodes[caseType].Type);
        // A buckling case's design action is Other whatever its loads (S06, V1 CPM-BUC).
        if (c.Field("Type")!.Number == 1) BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CaseType2), (int)CaseCodes[types[0]].Second);
        list.Items = entries;
        list.Rows = 1;
        list.Columns = entries.Count;
        c.Field("NumLoads")!.Number = entries.Count;
        // With the case's type unchanged SAP2000 leaves its combinations as they were (Model-B D06: 1 kept where the highest
        // type of the cases is 2).
        if (!typeChanges) return;
        foreach (var (combo, max) in kept) combo.Items![22].Number = max;
        foreach (var user in UsersOf([.. combos]).Where(u => !kept.Exists(k => k.Combo == u)))
        {
            RefreshCombination(user);
            NotProven($"combination {user.Field("Name")?.Text} after the design type of case {loadCase} in it changed");
        }
    }

    /// <summary>The given combinations and every one that takes one of them in, each after those it takes in.</summary>
    List<Value> UsersOf(List<Value> changed)
    {
        var combos = List("Combinations");
        var all = new List<Value>(changed);
        for (var i = 0; i < all.Count; i++)
        {
            var place = combos.IndexOf(all[i]) + 1;
            foreach (var other in combos)
                if ((other.Field("Cases")?.Items ?? []).Any(e => e.Items![0].Number == 1 && e.Field("Case")!.Number == place) && !all.Contains(other)) all.Add(other);
        }
        var order = new List<Value>();
        void Put(Value c)
        {
            if (order.Contains(c)) return;
            foreach (var e in c.Field("Cases")?.Items ?? []) if (e.Items![0].Number == 1 && combos[(int)e.Field("Case")!.Number - 1] is var inner && all.Contains(inner) && inner != c) Put(inner);
            if (!order.Contains(c)) order.Add(c);
        }
        foreach (var c in all) Put(c);
        return order;
    }

    /// <summary>A combination's own entries given to it again, so what SAP2000 keeps beside them (<see cref="ComboEntries"/>) follows a
    /// change to a case or combination in it.</summary>
    void RefreshCombination(Value combo)
    {
        List<Value> combos = List("Combinations"), cases = List("LoadCases");
        ComboEntries(combo, [.. (combo.Field("Cases")?.Items ?? []).Select(e => ((e.Items![0].Number == 1 ? combos : cases)[(int)e.Field("Case")!.Number - 1].Field("Name")!.Text, e.Items[0].Number == 1, e.Field("ScaleFactor")!.Double))]);
    }

    /// <summary>Changes a combination's type (Linear Add, Envelope, Abs Add, SRSS or Range Add): the record a new one of that type has
    /// (<see cref="AddCombination(string, int, IReadOnlyList{ValueTuple{string, bool, double}})"/>), and every combination that takes it in is
    /// worked out again, as those keep whether what is in them envelopes. C1p (SAP2000 26.3, 2026-12-23) made IN1, used in OUT1, an Envelope;
    /// SAP2000 opened one
    /// made SRSS, and one made an Envelope two combinations deep, and saved them the same (NP4 A06 and A07); the other types are not proven.</summary>
    public void SetCombinationType(string name, int type)
    {
        Unlocked();
        if (type < 0 || type >= ComboTypes.Length) throw Refused($"combination {name} of type {type}");
        var c = List("Combinations").Find(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no combination {name}.");
        if (c.Items![3].Kind != Kind.Text) throw NoTemplate("a combination record of the shape SAP2000 26.3 saved");
        var had = c.Field("Type")!.Number;
        c.Field("Type")!.Number = type;
        var users = UsersOf([c]);
        foreach (var user in users) RefreshCombination(user);
    }

    /// <summary>A combination's design use, automatic design flag and notes: the flag is the second byte of field 26 (sap-vars v070); each
    /// design's use is a pair of whole numbers, -1 and 1 (strength) or 2 (deflection), 0 and 0 for none (v071 to v075).</summary>
    public void SetCombinationOption(string name, string field, string value)
    {
        Unlocked();
        var c = List("Combinations").Find(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no combination {name}.");
        var at = field.ToUpperInvariant() switch { "STEELDESIGN" => 8, "CONCDESIGN" => 10, "ALUMDESIGN" => 12, "COLDDESIGN" => 14, _ => 0 };
        if (at > 0)
        {
            var use = value.ToUpperInvariant() switch { "" or "NONE" => 0, "STRENGTH" => 1, "DEFLECTION" => 2, _ => throw Refused($"combination {name} with {field} {value}") };
            c.Items![at].Number = use == 0 ? 0 : -1;
            c.Items[at + 1].Number = use;
        }
        else if (field.Equals("AutoDesign", StringComparison.OrdinalIgnoreCase))
            c.Items![26].Number = (c.Items[26].Number & ~0xFF00L) + (value.Equals("Yes", StringComparison.OrdinalIgnoreCase) ? 0x100 : 0);
        else if (field.Equals("Notes", StringComparison.OrdinalIgnoreCase)) SetText(c.Field("Notes")!, value);
        else throw Refused($"combination {name} with {field} {value}");
    }

    /// <summary>A code combination, made by the program, has its own name a second time in its record (DSTL1, DCON1, DALM1, DCLD1 and QR1_DCONS1 in SAP2000 26.3's
    /// saves, 2026-12-31); one of the user's has nothing there.</summary>
    internal void SetCombinationMade(string name)
    {
        Unlocked();
        if (List("Combinations").Find(x => x.Field("Name")?.Text == name) is { } c && c.Items![3].Kind == Kind.Text) SetText(c.Items[3], name);
    }

    /// <summary>Deletes a combination no other combination uses, as RespCombo.Delete does (x031: COMB1, the only one, leaves
    /// no list). Only the last combination is deleted, while combinations that use combinations would move.</summary>
    public void DeleteCombination(string name)
    {
        Unlocked();
        var combos = List("Combinations");
        var c = combos.FirstOrDefault(v => v.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no combination {name}.");
        var place = combos.IndexOf(c) + 1;
        var comboEntries = combos.SelectMany(x => x.Field("Cases")?.Items ?? []).Where(e => e.Items?[0].Number == 1).ToList();
        // A combination that another uses is taken out of that one's list, and later combination places move down
        // (Ahmed 2026-12-05: no refusals; Model-B Total Dead).
        foreach (var other in combos)
        {
            if (other == c || other.Field("Cases") is not { Items: { } entries } caseList) continue;
            if (entries.RemoveAll(e => e.Items?[0].Number == 1 && e.Field("Case")!.Number == place) > 0)
            {
                if (entries.Count == 0) { caseList.Items = null; caseList.Rows = caseList.Columns = 0; } else Count(caseList);
                if (other.Field("NumCases") is { } n) n.Number = entries.Count;
            }
            foreach (var e in entries) if (e.Items?[0].Number == 1 && e.Field("Case")!.Number > place) e.Field("Case")!.Number--;
        }
        combos.RemoveAt(place - 1);
        var list = root.Field("Combinations")!;
        if (combos.Count == 0) { list.Items = null; list.Rows = list.Columns = 0; }
        else Recount("Combinations");
    }

    /// <summary>True when an integer field of one of the given names anywhere in the model holds the place.</summary>
    static bool References(Value v, long place, params string[] names)
    {
        foreach (var item in v.Items ?? [])
        {
            if (item.Items is null && item.Name is { } n && names.Contains(n) && item.Kind is Kind.Int32 or Kind.Int16 or Kind.Int64 && item.Number == place) return true;
            if (References(item, place, names)) return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- groups and coordinate systems

    /// <summary>The fields of a group (GROUPARRAY@3) SAP2000 26.3 sets for each "used for" switch, one switch per save
    /// (sap-vars v089 to v103, 2026-12-04): a field of 1 or 0, or a 4-byte slot of field 5 that is -1 when on.</summary>
    static readonly Dictionary<string, (int Field, int Slot)> GroupSwitches = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Selection"] = (14, -1), ["SectionCut"] = (13, -1), ["Steel"] = (15, -1), ["Concrete"] = (11, -1), ["Aluminum"] = (6, -1),
        ["ColdFormed"] = (10, -1), ["Stage"] = (16, -1), ["Bridge"] = (9, -1), ["AutoSeismic"] = (7, -1), ["AutoWind"] = (8, -1),
        ["MassWeight"] = (12, -1), ["SelDesSteel"] = (5, 0), ["SelDesAlum"] = (5, 8), ["SelDesCold"] = (5, 12),
    };

    /// <summary>The switches a new group has, as SAP2000's GroupDef.SetGroup gives them (v089): every "used for" switch on
    /// but auto seismic, auto wind and the three design selections.</summary>
    static readonly string[] GroupSwitchesOn = ["Selection", "SectionCut", "Steel", "Concrete", "Aluminum", "ColdFormed", "Stage", "Bridge", "MassWeight"];

    /// <summary>Adds an empty group after the last one, as SAP2000's GroupDef.SetGroup does (sap-vars v089: group G2 in a
    /// model with only ALL). The record is a copy of the first group with its object lists emptied, the name and colour
    /// set and the default switches. SAP2000 picks a colour of its own for a group given none, so the colour is asked for
    /// (a Windows BGR number, as the file keeps it). The switches to turn on can be given: SAP2000's own default depends
    /// on how the group was made (v089 has auto seismic and auto wind off, sap-writer x004 and x061a, made with every
    /// switch given, have them on); left out, the new group has v089's.</summary>
    public void AddGroup(string name, long color, IEnumerable<string>? switchesOn = null)
    {
        var on = switchesOn?.ToArray() ?? GroupSwitchesOn;
        foreach (var key in on)
            if (!GroupSwitches.ContainsKey(key)) throw Refused($"the group switch {key}; the saves showed {string.Join(", ", GroupSwitches.Keys)}");
        var groups = List("Groups");
        if (groups.Any(g => g.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true))
            throw new InvalidDataException($"The model already has a group {name}.");
        var template = groups.FirstOrDefault(g => Is(g, "GROUPARRAY", 3)) ?? throw NoTemplate("a group");
        var g = Clone(template);
        SetText(g.Field("Name")!, name);
        g.Field("Color")!.Number = color;
        var f = g.Items!;
        // The object lists (fields 18 to 27): a count and a list each, empty in the new group.
        for (var i = 18; i <= 27; i++)
        {
            if (f[i].Kind != Kind.Group || f[i].Items is not [{ } count, { } objects]) throw Refused("a group record of a shape not seen");
            count.Number = 0;
            objects.Items = null;
            objects.Rows = objects.Columns = 0;
        }
        foreach (var flag in f[28].Items ?? []) flag.Number = 0;
        foreach (var (key, _) in GroupSwitches) SetSwitch(g, key, on.Contains(key, StringComparer.OrdinalIgnoreCase));
        groups.Add(g);
        Recount("Groups");
    }

    /// <summary>Turns one of a group's "used for" switches on or off (v090 to v103; the names are those of SAP2000's
    /// GROUPS 1 - DEFINITIONS table). Group ALL keeps its switches: SAP2000 refuses to change them.</summary>
    public void SetGroupSwitch(string group, string key, bool on)
    {
        if (!GroupSwitches.ContainsKey(key)) throw Refused($"the group switch {key}; the saves showed {string.Join(", ", GroupSwitches.Keys)}");
        if (group.Equals("ALL", StringComparison.OrdinalIgnoreCase)) throw Refused("a switch of group ALL, which SAP2000 keeps as it is");
        var g = List("Groups").FirstOrDefault(x => x.Field("Name")?.Text == group) ?? throw new InvalidDataException($"The model has no group {group}.");
        if (!Is(g, "GROUPARRAY", 3)) throw Refused("a group record of a shape not seen");
        SetSwitch(g, key, on);
    }

    static void SetSwitch(Value group, string key, bool on)
    {
        var (field, slot) = GroupSwitches[key];
        var v = group.Items![field];
        if (slot < 0) { v.Number = on ? 1 : 0; return; }
        var b = (byte[])v.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(slot), on ? -1 : 0);
        v.Bytes = b;
    }

    /// <summary>Adds a Cartesian coordinate system with no grid lines, as SAP2000's CoordSys.SetCoordSys does (sap-vars
    /// v080: CSYS2 at (1, 2, 3) turned 10 degrees about Z, 20 about Y, 30 about X). The record is a copy of the first
    /// system with its grids emptied, its own 1-based place kept, the origin, the angles in degrees and the turn matrix
    /// R = Rz Ry Rx by rows.</summary>
    public void AddCoordinateSystem(string name, double x, double y, double z, double aboutZ, double aboutY, double aboutX) =>
        AddCoordinateSystem(name, x, y, z, aboutZ, aboutY, aboutX, false, [], null, true);

    /// <summary>A grid line of a new system: its axis (0 X or R, 1 Y or T, 2 Z), label, place (an angle in degrees for T) and looks.</summary>
    public sealed record SystemLine(int Axis, string Id, double At, bool Primary, long Color, bool Visible, bool BubbleAtStart);

    /// <summary>Adds a system, Cartesian or cylindrical, with its grid lines, as SAP2000 26.3 saved S09b's CSYS1 and CSYS2
    /// (2026-12-22): the lines in order and their counts, no plan lines or developed elevations of its own, fields 15 to 17
    /// at 0 and 33 at 1, each line as the Grids form leaves a new one (AddGridLine) with 2 in its field 17.</summary>
    public void AddCoordinateSystem(string name, double x, double y, double z, double aboutZ, double aboutY, double aboutX, bool cylindrical,
        IReadOnlyList<SystemLine> gridLines, double? bubbleSize, bool allVisible)
    {
        var systems = List("CoordSystems");
        if (systems.Any(c => c.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true))
            throw new InvalidDataException($"The model already has a coordinate system {name}.");
        var template = systems.FirstOrDefault(c => Is(c, "COORDSYSTEMARRAY", 1)) ?? throw NoTemplate("a coordinate system");
        var c = Clone(template);
        var f = c.Items!;
        SetText(c.Field("Name")!, name);
        if (f[1].Number != 1) throw Refused("a coordinate system that is not Cartesian to copy");
        // Grid counts and lists (2 to 4, XGrids, YGrids, ZGrids): none, each list one empty record.
        foreach (var i in new[] { 2, 3, 4 }) f[i].Number = 0;
        foreach (var list in new[] { "XGrids", "YGrids", "ZGrids" })
        {
            var grids = c.Field(list)!;
            if (grids.Items is not { Count: > 0 } items) throw Refused("a coordinate system with no grid list to copy");
            grids.Items = [new Value { Kind = items[0].Kind, Name = items[0].Name }];
            grids.Rows = 1;
            grids.Columns = 1;
        }
        foreach (var i in new[] { 18, 19, 20 }) SetDouble(f[i], 0);
        f[30].Number = 0;
        if (c.Field("GeneralGrids") is { } general) general.Items = null;
        SetDouble(c.Field("X")!, x);
        SetDouble(c.Field("Y")!, y);
        SetDouble(c.Field("Z")!, z);
        // The angles are kept about X, Y, Z in fields 11, 12, 13 (v080: 30, 20, 10 for SAP2000's AboutZ=10 AboutY=20
        // AboutX=30); taken by place, as the layout's names for them were corrected on the same save.
        SetDouble(f[11], aboutX);
        SetDouble(f[12], aboutY);
        SetDouble(f[13], aboutZ);
        var m = Turn(aboutZ, aboutY, aboutX);
        var table = f[29].Items ?? throw Refused("a coordinate system with no turn matrix");
        for (var i = 0; i < 9; i++) SetDouble(table[i], m[i] + 0.0); // -0 as 0 (S09b)
        f[33].Number = systems.Count + 1;
        f[1].Number = cylindrical ? 2 : 1;
        if (gridLines.Count > 0)
        {
            var like = systems.SelectMany(s => new[] { "XGrids", "YGrids", "ZGrids" }.SelectMany(g => s.Field(g)?.Items ?? [])).FirstOrDefault(g => g.Class is not null) ?? throw NoTemplate("a grid line to copy");
            for (var axis = 0; axis < 3; axis++)
            {
                var mine = gridLines.Where(l => l.Axis == axis).OrderBy(l => l.At).ToList();
                if (mine.Count == 0) continue;
                var holder = c.Field(axis switch { 0 => "XGrids", 1 => "YGrids", _ => "ZGrids" })!;
                holder.Items = [.. mine.Select(l =>
                {
                    var g = Clone(like);
                    SetText(g.Field("GridID")!, l.Id);
                    SetDouble(g.Field("Coordinate")!, l.At);
                    g.Field("Color")!.Number = l.Color;
                    foreach (var (k, v) in new[] { (1, 0), (2, 0), (11, l.Primary ? 1 : 2), (15, l.BubbleAtStart ? 1 : 0), (16, 2), (17, 2), (19, l.Visible ? 1 : 0) }) g.Items![k].Number = v;
                    return g;
                })];
                Count(holder);
                f[2 + axis].Number = mine.Count;
            }
            foreach (var i in new[] { 15, 16, 17 }) f[i].Number = 0;
            f[33].Number = 1;
            if (bubbleSize is { } size) SetDouble(c.Field("BubbleSize")!, size);
            f[34].Number = allVisible ? 1 : 0;
        }
        systems.Add(c);
        Recount("CoordSystems");
    }

    /// <summary>Adds a system, or makes one the file has anew in its own place, so what is given in it keeps it (one-file test, 2027-01-02: a
    /// system turned cylindrical, or given its first line along an axis). The joints of it stay where they are in GLOBAL.</summary>
    public void SetCoordinateSystem(string name, double x, double y, double z, double aboutZ, double aboutY, double aboutX, bool cylindrical,
        IReadOnlyList<SystemLine> gridLines, double? bubbleSize, bool allVisible)
    {
        var systems = List("CoordSystems");
        var at = systems.FindIndex(c => c.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true);
        if (at < 0) { AddCoordinateSystem(name, x, y, z, aboutZ, aboutY, aboutX, cylindrical, gridLines, bubbleSize, allVisible); return; }
        if (at == 0) throw Refused("making the global system anew");
        AddCoordinateSystem("\u0001" + name, x, y, z, aboutZ, aboutY, aboutX, cylindrical, gridLines, bubbleSize, allVisible);
        var made = systems[^1];
        systems.RemoveAt(systems.Count - 1);
        SetText(made.Field("Name")!, name);
        if (gridLines.Count == 0) made.Items![33].Number = at + 1;
        systems[at] = made;
        Recount("CoordSystems");
        foreach (var j in List("Points").Where(p => Is(p, "S_POINTOBJECTS", 3) && p.Items![JSystem].Number == at + 1).Select(p => p.Items!))
            SetPlace(j, j[JX].Double, j[JY].Double, j[JZ].Double);
    }

    /// <summary>A line of a general grid: its two points in the system's plan, an arc's centre (F8 GC), and its looks (F8 GA: a
    /// colour of the user's).</summary>
    public sealed record GeneralLine(string Id, double X1, double Y1, double X2, double Y2, bool Primary, long Color, double Bubble, bool SwitchBubble, bool Visible, (double X, double Y)? Centre = null, bool OwnColor = false);

    /// <summary>Adds a general system (Convert to General Grid) with its straight lines, as SAP2000 26.3 saved F5's GEN1 (Ahmed's PC,
    /// 2026-12-22): type 3, no X, Y or Z lines, the lines in the list a Cartesian system keeps its plan lines in, in order, and
    /// the bubble size SAP2000 gives a system of its own (8 ft).</summary>
    public void AddGeneralSystem(string name, double x, double y, double z, double aboutZ, double aboutY, double aboutX, IReadOnlyList<GeneralLine> gridLines)
    {
        var like = List("CoordSystems").SelectMany(s => s.Field("GeneralGrids")?.Items ?? []).FirstOrDefault(g => g.Class is not null) ?? throw NoTemplate("a plan grid line to copy");
        AddCoordinateSystem(name, x, y, z, aboutZ, aboutY, aboutX);
        var c = List("CoordSystems")[^1];
        var f = c.Items!;
        f[1].Number = 3;
        foreach (var i in new[] { 15, 16, 17, 31 }) f[i].Number = 0;
        f[33].Number = 1;
        f[34].Number = 1;
        SetDouble(c.Field("BubbleSize")!, like.Items![14].Double);
        SetGeneralLines(c, like, gridLines);
    }

    /// <summary>Turns a system of the file into a general one, or gives a general one other lines, as SAP2000 26.3 did with S09b's
    /// CSYS1 (F8b) and with GLOBAL in its window (S5a, 2026-12-22): type 3 and the lines in the list of plan lines. Its X, Y and Z
    /// lines stay in the file as they were; a plan line on one of them keeps its place and axis, and the end its bubble is at.</summary>
    public void SetGeneralSystem(string name, IReadOnlyList<GeneralLine> gridLines)
    {
        var c = Find(List("CoordSystems"), 0, name, "coordinate system", "COORDSYSTEMARRAY", 1);
        var like = List("CoordSystems").SelectMany(s => s.Field("GeneralGrids")?.Items ?? []).FirstOrDefault(g => g.Class is not null) ?? throw NoTemplate("a plan grid line to copy");
        c.Items![1].Number = 3;
        SetGeneralLines(c, like, gridLines);
    }

    void SetGeneralLines(Value c, Value like, IReadOnlyList<GeneralLine> gridLines)
    {
        var f = c.Items!;
        var holder = c.Field("GeneralGrids")!;
        f[30].Number = gridLines.Count;
        if (gridLines.Count == 0) { holder.Items = null; return; }
        List<Value> Axis(string list) => (c.Field(list)?.Items ?? []).Where(g => g.Class is not null).ToList();
        var (xs, ys, levels) = (Axis("XGrids"), Axis("YGrids"), Axis("ZGrids").Count);
        // The X or Y line a plan line lies on: its place in its list from 1, its axis, and the end its bubble is at.
        (int Place, int Axis, long End) On(GeneralLine l)
        {
            if (l.Centre is not null) return (0, 0, 2);
            var x = l.X1 == l.X2 ? xs.FindIndex(g => g.Field("Coordinate")!.Double == l.X1) : -1;
            if (x >= 0) return (x + 1, 1, xs[x].Items![16].Number);
            var y = l.Y1 == l.Y2 ? ys.FindIndex(g => g.Field("Coordinate")!.Double == l.Y1) : -1;
            return y >= 0 ? (y + 1, 2, ys[y].Items![16].Number) : (0, 0, 2);
        }
        holder.Items = [.. gridLines.Select(l =>
        {
            var g = Clone(like);
            SetText(g.Field("GridID")!, l.Id);
            foreach (var (k, v) in new[] { (3, 0), (4, l.X1), (5, l.Y1), (6, l.X2), (7, l.Y2), (8, l.Centre?.X ?? 0), (9, l.Centre?.Y ?? 0), (14, l.Bubble) }) SetDouble(g.Items![k], v);
            g.Field("Color")!.Number = l.Color;
            var (place, axis, end) = On(l);
            foreach (var (k, v) in new[] { (1, place), (2, axis), (10, l.Centre is null ? 1 : 2), (11, l.Primary ? 1 : 2), (13, l.OwnColor ? 1 : 0), (15, l.SwitchBubble ? 1 : 0), (16, (int)end), (17, Math.Max(2, levels)), (18, 1), (19, l.Visible ? 1 : 0), (20, 0), (21, 1) }) g.Items![k].Number = v;
            return g;
        })];
        Count(holder);
    }

    /// <summary>Adds a joint given in a coordinate system of the model, as PointObj.AddCartesian with a system name does
    /// (sap-vars v083: (1, 1, 1) in CSYS2). The joint is kept in global coordinates, origin + R p, the sum taken as
    /// SAP2000 takes it to the last bit.</summary>
    public string AddJointIn(string system, double x, double y, double z, string? name = null)
    {
        var c = List("CoordSystems").FirstOrDefault(v => v.Field("Name")?.Text == system)
            ?? throw new InvalidDataException($"The model has no coordinate system {system}.");
        if (!Is(c, "COORDSYSTEMARRAY", 1) || c.Items![1].Number != 1) throw Refused($"a joint in {system}, which is not a Cartesian system as the saves showed");
        var r = (c.Items[29].Items ?? throw Refused("a coordinate system with no turn matrix")).Select(v => v.Double).ToArray();
        double gx = c.Field("X")!.Double + (r[0] * x + r[1] * y + r[2] * z);
        double gy = c.Field("Y")!.Double + (r[3] * x + r[4] * y + r[5] * z);
        double gz = c.Field("Z")!.Double + (r[6] * x + r[7] * y + r[8] * z);
        return AddJoint(gx, gy, gz, name);
    }

    /// <summary>The turn matrix R = Rz(a) Ry(b) Rx(c) by rows, angles in degrees (v080 gives these bits).</summary>
    public static double[] Turn(double aboutZ, double aboutY, double aboutX)
    {
        double a = aboutZ * Math.PI / 180, b = aboutY * Math.PI / 180, g = aboutX * Math.PI / 180;
        double ca = Math.Cos(a), sa = Math.Sin(a), cb = Math.Cos(b), sb = Math.Sin(b), cg = Math.Cos(g), sg = Math.Sin(g);
        return [ca * cb, ca * sb * sg - sa * cg, ca * sb * cg + sa * sg,
                sa * cb, sa * sb * sg + ca * cg, sa * sb * cg - ca * sg,
                -sb, cb * sg, cb * cg];
    }

    // ---------------------------------------------------------------- area loads

    /// <summary>Adds a uniform load on an area in a load pattern, after the last one, as SAP2000's AreaObj.SetLoadUniform
    /// does. The direction is SAP2000's own number: 1, 2, 3 along the area's local axes (sap-cmd2 D09, D10; sap-vars v051:
    /// 2.5 on area 1 in DEAD), 4, 5, 6 along global X, Y, Z (sap-cmd2 D07, D08; sap-cmd C10), 10 gravity (the real pile
    /// model's loads; sap-cmd2 D12) and 11 projected gravity (sap-cmd2 D11), each -2 or 1.5 on area 62 in DEAD of the pile
    /// model, 2026-12-06. Field 1 of the record is the system: -1 the area's own for 1 to 3, 1 the global one for the rest,
    /// the system SetLoadUniform is given for those; projected X, Y, Z are 7 to 9, and another system and a second load of an area
    /// in one pattern are SAP2000's own too (NPQ8 L1, 2026-12-31). The record is a copy of an area load of the model, or of the
    /// shapes file, or a new one when neither has one.
    /// D12 (replace=False on an area with no load in that pattern) is the same record as a first load.</summary>
    public void AddAreaLoad(string area, string pattern, double value, long direction = Gravity, string system = "GLOBAL")
    {
        // Local 1 to 3, global 4 to 6, gravity (10) and projected gravity (11) were in the saves.
        if (direction is < 1 or > 11) throw Refused($"an area load in direction {direction}");
        Unlocked();
        var areas = List("Areas");
        var patterns = List("LoadPatterns");
        var a = Find(areas, AName, area, "area", "S_AREAOBJECTS", 8);
        var p = patterns.FindIndex(x => x.Field("Name")?.Text == pattern);
        if (p < 0) throw new InvalidDataException($"The model has no load pattern {pattern}.");
        var loads = List("AreaUniformLoads", create: true);
        // A second load of an area in one pattern: a record of its own, as a frame's further line load is (big-test pile P15; NPQ8 L1, 2026-12-31).
        static bool Fits(Value l) => Is(l, "TYShULoad", 1);
        var template = loads.LastOrDefault(Fits) ?? Shapes("AreaUniformLoads").LastOrDefault(Fits)
            ?? AreaLoad();
        var load = Fresh(template);
        load.Field("Area")!.Number = areas.IndexOf(a) + 1;
        load.Field("LoadPattern")!.Number = p + 1;
        load.Field("Direction")!.Number = direction;
        // Field 1 is the system: 1 the global one (pile model; D07, D08, D11, D12, C10), -1 the area's own (D09, D10, v051).
        load.Items![1].Number = LoadSystem(direction, system);
        SetDouble(load.Field("Value")!, value);
        loads.Add(load);
        Recount("AreaUniformLoads");
    }

    /// <summary>A model's first area load, as SAP2000 26.3 saved one in a model that had none (NPQ8 L1-loads-1, 2026-12-31): 1, the system, and the rest 0.</summary>
    Value AreaLoad()
    {
        var load = Blank("TYShULoad", 1);
        load.Items![0].Number = 1;
        return load;
    }

    // ---------------------------------------------------------------- joint and frame assignments in lists of their own
    // Each of these lists was empty in the model SAP2000 started from, so a new record is built from the layout
    // (every field 0 or empty) with the values the save showed set (sap-writer x033 to x062, SAP2000 26.3, 2026-12-04).
    // A record goes after the last one; one for an object before the last object listed is refused, since the order
    // SAP2000 keeps for several records was not in the saves.

    /// <summary>A record of a class and format with every field as the layout reads it, 0 or empty.</summary>
    Value Blank(string cls, int format)
    {
        var fields = Model.Layouts.Of(cls, format, ProvenVersion) ?? throw NoTemplate($"the layout of {cls} format {format}");
        return new Value { Kind = Kind.Record, Class = cls, Format = format, Items = BlankFields(fields) };
    }

    internal static List<Value> BlankFields(IReadOnlyList<Field> fields)
    {
        var list = new List<Value>();
        foreach (var f in fields)
        {
            list.Add(f.Kind switch
            {
                Kind.Double => new Value { Kind = f.Kind, Name = f.Name, Bytes = new byte[8] },
                Kind.Text => new Value { Kind = f.Kind, Name = f.Name, Bytes = [] },
                Kind.Raw => new Value { Kind = f.Kind, Name = f.Name, Bytes = new byte[f.Size] },
                // Blocks with lists inside are read as raw ones: one of a fixed size, and one as long as its lists, which its maker fills.
                Kind.RawWithLists => new Value { Kind = Kind.Raw, Name = f.Name, Bytes = new byte[f.Size] },
                Kind.Block => new Value { Kind = Kind.Raw, Name = f.Name, Bytes = [] },
                Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.List or Kind.Record or Kind.Table or Kind.Present => new Value { Kind = f.Kind, Name = f.Name },
                _ => throw NoTemplate($"a blank field of kind {f.Kind}"),
            });
        }
        return list;
    }

    static void SetDoubles(Value list, IReadOnlyList<double> values)
    {
        if (list.Kind != Kind.List) throw NoTemplate("a list of numbers");
        list.Items = values.Select(v => { var d = new Value { Kind = Kind.Double, Bytes = new byte[8] }; SetDouble(d, v); return d; }).ToList();
        list.Rows = 1;
        list.Columns = values.Count;
    }

    static void SetBytes(Value raw, int at, ReadOnlySpan<byte> bytes)
    {
        if (raw.Kind != Kind.Raw || raw.Bytes.Length < at + bytes.Length) throw NoTemplate("a raw block of the size the saves showed");
        var b = (byte[])raw.Bytes.Clone();
        bytes.CopyTo(b.AsSpan(at));
        raw.Bytes = b;
    }

    /// <summary>Adds a record to one of these lists after checking the object comes after every object listed.</summary>
    void Append(string listName, Value record, string objectField, long objectPlace, string what, bool atEnd = false)
    {
        var list = List(listName, create: true);
        // A frame temperature load and a frame point load put so came back from SAP2000 as written (2026-12-31).
        if (!atEnd && !what.StartsWith("a frame temperature", StringComparison.OrdinalIgnoreCase) && !what.StartsWith("a frame point load", StringComparison.OrdinalIgnoreCase) && list.Any(r => r.Field(objectField)?.Number >= objectPlace))
            NotProven($"{what} on an object before one that has its own already, put at the end of the list as joint forces are");
        list.Add(record);
        Recount(listName);
    }

    string PointName(long place) => Item(List("Points"), (int)place, "joint").Items![JName].Text;
    int PointPlace(string joint) { var points = List("Points"); return points.IndexOf(Find(points, JName, joint, "joint", "S_POINTOBJECTS", 3)) + 1; }
    int FramePlace(string frame) { var frames = List("Frames"); return frames.IndexOf(Find(frames, FName, frame, "frame", "S_LINEOBJECTS", 4)) + 1; }
    int AreaPlace(string area) { var areas = List("Areas"); return areas.IndexOf(Find(areas, AName, area, "area", "S_AREAOBJECTS", 8)) + 1; }

    int PatternPlace1(string pattern)
    {
        var p = List("LoadPatterns").FindIndex(x => x.Field("Name")?.Text == pattern);
        return p < 0 ? throw new InvalidDataException($"The model has no load pattern {pattern}.") : p + 1;
    }

    /// <summary>A joint force in the global system, as PointObj.SetLoadForce does (x052: joint 14 in DEAD, F1 10, F3 -20,
    /// M3 5): the six values, and fields 5 to 7 as 0, 1, 0, as the save had them.</summary>
    public void AddJointForce(string joint, string pattern, double[] values, string system = "GLOBAL")
    {
        if (values.Length != 6) throw new ArgumentException("A joint force is six values: F1 F2 F3 M1 M2 M3.");
        Unlocked();
        var r = Blank("TYJFLoad", 1);
        r.Items![0].Number = 1;
        var place = PointPlace(joint);
        r.Field("Point")!.Number = place;
        r.Field("Pattern")!.Number = PatternPlace1(pattern);
        SetDoubles(r.Field("Values")!, values);
        r.Items[6].Number = LoadSystem(4, system);
        SetText(r.Field("Guid")!, Guid.NewGuid().ToString("D"));
        // big-test D02 (Model-B joint 76, before joints that have forces): SAP2000 adds it at the end of the list.
        Append("JointForceLoads", r, "Point", place, "a joint force", atEnd: true);
    }

    /// <summary>A joint ground displacement in the global system, as PointObj.SetLoadDispl does (P1, pc-captures/tonight
    /// 2026-12-14: joint 52 DEAD U3 -0.01): the six values, and the eight bytes after them as the save had them.</summary>
    public void AddJointGroundDisplacement(string joint, string pattern, double[] values, string system = "GLOBAL")
    {
        if (values.Length != 6) throw new ArgumentException("A ground displacement is six values: U1 U2 U3 R1 R2 R3.");
        Unlocked();
        var r = Blank("TYJGDLoad", 1);
        r.Items![0].Number = 1;
        var place = PointPlace(joint);
        r.Field("Point")!.Number = place;
        r.Field("Pattern")!.Number = PatternPlace1(pattern);
        SetDoubles(r.Field("Values")!, values);
        // The system, 1 for the global one, then 0, as a frame gravity load has them.
        r.Items[^1].Bytes = [.. BitConverter.GetBytes((int)LoadSystem(4, system)), 0, 0, 0, 0];
        Append("JointGroundDisplacements", r, "Point", place, "a joint ground displacement");
    }

    /// <summary>A frame gravity load in the global system, as FrameObj.SetLoadGravity does (P1: frame 213 DEAD,
    /// MultiplierZ -1): the system field 1 and the next int 0, as the save had them.</summary>
    public void AddFrameGravity(string frame, string pattern, double x, double y, double z, string system = "GLOBAL")
    {
        Unlocked();
        var r = Blank("TYGLoad", 1);
        r.Items![0].Number = 1;
        var place = FramePlace(frame);
        r.Field("Frame")!.Number = place;
        r.Field("Pattern")!.Number = PatternPlace1(pattern);
        r.Field("CoordSys")!.Number = LoadSystem(4, system);
        // Its fields were put right by NP3 and by the other loads' order; SAP2000 opened one in another pattern and saved it the same (NP4 M04, 2026-12-23).
        SetDouble(r.Field("X")!, x);
        SetDouble(r.Field("Y")!, y);
        SetDouble(r.Field("Z")!, z);
        Append("FrameGravityLoads", r, "Frame", place, "a frame gravity load");
    }

    static bool IsGlobal(string system) => system.Length == 0 || system.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase);

    /// <summary>A load's coordinate system as its record keeps it: -1 the object's own axes (directions 1 to 3), else the system's place in
    /// the model's list, 1 for the global one.</summary>
    long LoadSystem(long direction, string system)
    {
        if (direction is >= 1 and <= 3) return -1;
        if (IsGlobal(system)) return 1;
        var at = List("CoordSystems").FindIndex(c => c.Field("Name")?.Text.Equals(system, StringComparison.OrdinalIgnoreCase) == true);
        return at >= 0 ? at + 1 : throw new InvalidDataException($"The model has no coordinate system {system}.");
    }

    static string LoadWay(long direction, string system) => (direction switch { 1 or 2 or 3 => $"along local axis {direction}", 4 or 7 => "along X", 5 or 8 => "along Y", 6 or 9 => "along Z", _ => "gravity" })
        + (direction is 7 or 8 or 9 or 11 ? ", projected" : "") + (direction <= 3 || IsGlobal(system) ? "" : " of " + system);

    /// <summary>The joint force record of a joint in a pattern, in the global system, with these six values (as the file's
    /// table gives them), or a refusal naming it.</summary>
    Value JointForce(string joint, string pattern, double[] was)
    {
        var place = PointPlace(joint);
        var pat = PatternPlace1(pattern);
        static bool Same(double a, double b) => a == b || Math.Abs(a - b) <= 1e-12 * Math.Max(Math.Abs(a), Math.Abs(b));
        return (root.Field("JointForceLoads")?.Items ?? []).FirstOrDefault(r => Is(r, "TYJFLoad", 1) && r.Field("Point")?.Number == place && r.Field("Pattern")?.Number == pat
                && r.Field("CoordSys")?.Number == 0 && r.Field("Values")?.Items is { } v && v.Count == was.Length && v.Select((x, i) => Same(x.Double, was[i])).All(b => b))
            ?? throw new InvalidDataException($"The file has no joint force on joint {joint} in {pattern} of those values.");
    }

    /// <summary>Changes the six values of a joint force already in the file, in its own record (its place, pattern, system
    /// and GUID stay): a code's story forces given again (set_lateral_load called twice on Model-B, every-command test
    /// 2026-12-06) change each joint's force in the pattern. The read-back proves the table.</summary>
    public void ChangeJointForce(string joint, string pattern, double[] was, double[] values)
    {
        if (values.Length != 6 || was.Length != 6) throw new ArgumentException("A joint force is six values: F1 F2 F3 M1 M2 M3.");
        Unlocked();
        SetDoubles(JointForce(joint, pattern, was).Field("Values")!, values);
    }

    /// <summary>Takes a joint force out of the file's list (nothing else names a joint force by its place).</summary>
    public void DeleteJointForce(string joint, string pattern, double[] was)
    {
        Unlocked();
        root.Field("JointForceLoads")!.Items!.Remove(JointForce(joint, pattern, was));
        Recount("JointForceLoads");
    }

    /// <summary>A joint's added mass, as PointObj.SetMass does in the joint's own system (x053: joint 14, 1 and 1 in U1 and
    /// U2): the 20 bytes after the masses start with a 1, as the save had them.</summary>
    public void AddJointMass(string joint, double[] masses)
    {
        if (masses.Length != 6) throw new ArgumentException("A joint mass is six values: U1 U2 U3 R1 R2 R3.");
        Unlocked();
        var r = Blank("TYMass", 1);
        r.Items![0].Number = 1;
        var place = PointPlace(joint);
        r.Field("Point")!.Number = place;
        SetDoubles(r.Field("Mass")!, masses);
        SetBytes(r.Items[3], 0, [1]);
        Append("JointMasses", r, "Point", place, "a joint mass");
    }

    /// <summary>A joint's uncoupled springs, as PointObj.SetSpring does (x054: joint 1, 1000, 1000, 5000 in U1 to U3): the
    /// 21 numbers are the upper triangle of the 6 x 6 stiffness by columns, the six given on its diagonal (places 0, 2, 5,
    /// 9, 14, 20); the last field is 1, as the save had it.</summary>
    public void AddJointSprings(string joint, double[] springs)
    {
        if (springs.Length != 6) throw new ArgumentException("Uncoupled springs are six values: U1 U2 U3 R1 R2 R3.");
        Unlocked();
        var r = Blank("TYSpring", 1);
        r.Items![0].Number = 1;
        var place = PointPlace(joint);
        r.Field("Point")!.Number = place;
        var all = new double[21];
        int[] diagonal = [0, 2, 5, 9, 14, 20];
        for (var i = 0; i < 6; i++) all[diagonal[i]] = springs[i];
        SetDoubles(r.Field("Springs")!, all);
        r.Items[3].Number = 1;
        Append("JointSprings", r, "Point", place, "joint springs");
    }

    /// <summary>A frame's property modifiers, as FrameObj.SetModifiers does (x048: frame 31, 0.35 for I22 and I33): eight
    /// values, area, shear 2, shear 3, torsion, I22, I33, mass, weight.</summary>
    public void SetFrameModifiers(string frame, double[] modifiers)
    {
        if (modifiers.Length != 8) throw new ArgumentException("Frame modifiers are eight values.");
        Unlocked();
        var r = Blank("TYFModifier", 1);
        r.Items![0].Number = 1;
        var place = FramePlace(frame);
        // big-test pile P14b: a frame that has modifiers already keeps its record, with the new values.
        if (root.Field("FrameModifiers")?.Items?.FirstOrDefault(x => Is(x, "TYFModifier", 1) && x.Field("Frame")?.Number == place) is { } had)
        {
            SetDoubles(had.Field("Modifiers")!, modifiers);
            return;
        }
        r.Field("Frame")!.Number = place;
        SetDoubles(r.Field("Modifiers")!, modifiers);
        Append("FrameModifiers", r, "Frame", place, "frame modifiers");
    }

    /// <summary>An area's stiffness modifiers, as AreaObj.SetModifiers does (x050: area 1, 0.25 for the first six): ten
    /// values, f11 f22 f12 m11 m22 m12 v13 v23, mass, weight.</summary>
    public void SetAreaModifiers(string area, double[] modifiers)
    {
        if (modifiers.Length != 10) throw new ArgumentException("Area modifiers are ten values.");
        Unlocked();
        var r = Blank("TYShModifier", 1);
        r.Items![0].Number = 1;
        var place = AreaPlace(area);
        // An area that has modifiers already keeps its record, with the new values, as a frame does (single changes test, 2026-12-23: a second
        // record was added beside the first).
        if (root.Field("AreaModifiers")?.Items?.FirstOrDefault(x => Is(x, "TYShModifier", 1) && x.Field("Area")?.Number == place) is { } had)
        {
            SetDoubles(had.Field("Modifiers")!, modifiers);
            return;
        }
        r.Field("Area")!.Number = place;
        SetDoubles(r.Field("Modifiers")!, modifiers);
        Append("AreaModifiers", r, "Area", place, "area modifiers");
    }

    /// <summary>A point force on a frame at a relative distance, in the global system, as FrameObj.SetLoadPoint does
    /// (x057: frame 31 in DEAD, 20 down (gravity, 10) at 0.5). The reader's layout splits the doubles 4 bytes off, so the
    /// distance and value are written by their place in the bytes after field 7: the distance at 4, the value at 12. With
    /// the reader's corrected layout (PR 471) they are written by name.</summary>
    /// <remarks>A point moment, and a force or moment along global X, Y or Z, are the same record with field 6 a moment (2)
    /// and field 7 the direction: derived from the frame line load record, whose force/moment field and direction numbers
    /// sap-vars v049/v050 show (moment 2; X 4, Y 5), and read back by SdbModel as Type=Moment (0.4.113 SAP2000 report bug 3,
    /// Ehab 2026-12-07; proved by the save's read-back on P01 and Model-B).</remarks>
    public void AddFramePointForce(string frame, string pattern, double relativeDistance, double value, long direction = Gravity, bool moment = false, string system = "GLOBAL")
    {
        if (direction is < 1 or > 11) throw Refused($"a frame point load in direction {direction}");
        // SAP2000 has no projected point load: it opened one (NP3, 2026-12-23) and named its direction "Force".
        if (direction is 7 or 8 or 9 or 11) throw new ArgumentException("A frame point load has no projected direction in SAP2000.");
        if (relativeDistance is < 0 or > 1) throw new ArgumentException("A relative distance is from 0 to 1.");
        Unlocked();
        var r = Blank("TYFCLoad", 2);
        var f = r.Items!;
        var named = r.Field("RelDist") is { Kind: Kind.Double } && r.Field("Value") is { Kind: Kind.Double };
        if (f.Count != 14 || f[12].Kind != Kind.Raw || (!named && f[8..12].Any(x => x.Kind != Kind.Double)))
            throw Refused("a frame point load record of a shape not seen");
        f[0].Number = 1;
        // As a frame line load has them: x057 has 1 in all three (GLOBAL, DEAD, force), and NP1, opened by SAP2000 with other values, told them apart (2026-12-23).
        f[1].Number = LoadSystem(direction, system); // 1: the global system
        var place = FramePlace(frame);
        r.Field("Frame")!.Number = place;
        f[4].Number = PatternPlace1(pattern);
        f[6].Number = moment ? 2 : 1; // a force (1) or a moment (2)
        f[7].Number = direction;
        if (named)
        {
            // The reader's layout since PR 471: an int, then RelDist and Value by name.
            SetDouble(r.Field("RelDist")!, relativeDistance);
            SetDouble(r.Field("Value")!, value);
        }
        else
        {
            var bytes = new byte[39];
            BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(4), relativeDistance);
            BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(12), value);
            for (var i = 0; i < 4; i++) f[8 + i].Bytes = bytes[(i * 8)..(i * 8 + 8)];
            f[12].Bytes = bytes[32..];
        }
        SetText(r.Field("Guid")!, Guid.NewGuid().ToString("D"));
        Append("FramePointLoads", r, "Frame", place, "a frame point load");
    }

    /// <summary>A uniform temperature change on a frame, as FrameObj.SetLoadTemperature does with no joint pattern (x059:
    /// frame 31 in DEAD, 20): the pattern, 0, type 1 and the value.</summary>
    public void AddFrameTemperature(string frame, string pattern, double value) => AddFrameTemperature(frame, pattern, value, TemperatureTypes[0], null);

    /// <summary>The temperature load types by their number from 1, in SAP2000's own words, and the field that holds each one's value.</summary>
    internal static readonly string[] TemperatureTypes = ["Temperature", "Gradient2", "Gradient3"], TemperatureFields = ["Temp", "TempGrad2", "TempGrad3"];

    /// <summary><see cref="AddFrameTemperature(string, string, double)"/> for a gradient along local axis 2 or 3 (type 2 or 3, as
    /// FrameObj.SetLoadTemperature numbers them), or for a value a joint pattern multiplies (its place at the head
    /// of the last block, 0 for none). A frame has one record for each load pattern and type, and may have several of one type by different
    /// joint patterns (C1h, C1i, 2026-12-23).</summary>
    public void AddFrameTemperature(string frame, string pattern, double value, string type, string? jointPattern)
    {
        Unlocked();
        var kind = Array.FindIndex(TemperatureTypes, t => t.Equals(type, StringComparison.OrdinalIgnoreCase)) + 1;
        if (kind == 0) throw Refused($"a temperature load of type {type} on frame {frame}");
        var by = 0;
        if (jointPattern is { Length: > 0 } && !jointPattern.Equals("None", StringComparison.OrdinalIgnoreCase))
        {
            by = List("JointPatterns").FindIndex(x => x.Field("Name")?.Text == jointPattern) + 1;
            if (by == 0) throw new InvalidDataException($"The model has no joint pattern {jointPattern}.");
        }
        var r = Blank("TYTLoad", 1);
        var f = r.Items!;
        f[0].Number = 1;
        var place = FramePlace(frame);
        r.Field("Frame")!.Number = place;
        f[2].Number = PatternPlace1(pattern);
        BitConverter.GetBytes(by).CopyTo(f[6].Bytes, 0);
        f[4].Number = kind;
        SetDouble(f[5], value);
        Append("FrameTemperatureLoads", r, "Frame", place, "a frame temperature load");
    }

    /// <summary>The bytes of a frame's insertion point record with no mirror, the stiffness transformed and no offsets in
    /// the frame's own system, as x046 saved them; the cardinal point itself is the frame's field 40 (10 by default).</summary>
    static readonly byte[] InsertionNoOffsets = Convert.FromHexString("010300000002000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000FFFFFFFF000000000000000000");

    const int FCardinal = 40;

    /// <summary>A frame's cardinal point and its joint offsets, as FrameObj.SetInsertionPoint_1 does (x046: frame 31, point 8,
    /// top centre; CK-all of 2026-12-31: a beam with six joint offsets along GLOBAL). The offsets are I and J in turn for each of the
    /// three directions; without them the record is SAP2000's own plain one. The mirrors are two marks of the frame itself (CK2-insertion, 2026-12-31).</summary>
    public void SetFrameInsertionPoint(string frame, int cardinal, double[]? endI = null, double[]? endJ = null, string system = "Local", bool transform = true, bool mirror2 = false, bool mirror3 = false)
    {
        if (cardinal is < 1 or > 11) throw new ArgumentException("A cardinal point is 1 to 11.");
        Unlocked();
        var frames = List("Frames");
        var fr = Find(frames, FName, frame, "frame", "S_LINEOBJECTS", 4);
        var bytes = (byte[])InsertionNoOffsets.Clone();
        if (endI is not null && endJ is not null && endI.Concat(endJ).Any(v => v != 0))
        {
            for (var k = 0; k < 3; k++) { BitConverter.TryWriteBytes(bytes.AsSpan(9 + 16 * k), endI[k]); BitConverter.TryWriteBytes(bytes.AsSpan(17 + 16 * k), endJ[k]); }
            if (!system.Equals("Local", StringComparison.OrdinalIgnoreCase)) BitConverter.TryWriteBytes(bytes.AsSpan(InsertionSystem), (int)SystemPlace(system));
        }
        // A frame whose cardinal point is set already has its insertion record: SAP2000 changes only field 40 and leaves the
        // record where it is (sap-cmd C09b: pile frame 213 from 8 to 2).
        var offsets = root.Field("FrameOffsets")?.Items;
        var own = offsets?.FirstOrDefault(x => x.Field("Frame")?.Number == frames.IndexOf(fr) + 1);
        if (own is not null && !KnownInsertion(own)) throw Refused($"frame {frame}'s insertion point, kept in a record not seen");
        if (fr.Items![FCardinal].Number != 10 && own is null) throw Refused($"frame {frame}'s insertion point, which has no record of its own");
        // big-test D05 (Model-B frame 41, which has an offsets record already): SAP2000 moves the frame's record to the end
        // of the list and sets field 39 (transform stiffness for offsets, True in the call) with the cardinal point.
        if (own is not null)
        {
            if (fr.Items[FCardinal].Number == 10) { offsets!.Remove(own); offsets.Add(own); }
            bytes.CopyTo(own.Items![2].Bytes, 0);
        }
        else
        {
            var r = Blank("TYFOffset", 1);
            r.Items![0].Number = 1;
            r.Field("Frame")!.Number = frames.IndexOf(fr) + 1;
            SetBytes(r.Items[2], 0, bytes);
            Append("FrameOffsets", r, "Frame", frames.IndexOf(fr) + 1, "an insertion point");
        }
        fr.Items[FTransform].Number = transform ? 1 : 0;
        fr.Items[FMirror2].Number = mirror2 ? 1 : 0;
        fr.Items[FMirror2 + 1].Number = mirror3 ? 1 : 0;
        fr.Items[FCardinal].Number = cardinal;
    }

    /// <summary>Field 39 of a frame: transform the frame's stiffness for offsets from its centroid.</summary>
    internal const int FTransform = 39;

    /// <summary>Fields 20 and 21 of a frame: mirrored about its axis 2, and about its axis 3 (CK2-insertion, 2026-12-31).</summary>
    internal const int FMirror2 = 20;

    /// <summary>Where a frame's insertion record holds the coordinate system of its joint offsets: -1 the frame's own, else its place.</summary>
    internal const int InsertionSystem = 57;

    /// <summary>A frame's joint offsets as its record holds them (CK-all, 2026-12-31): end I and end J along each of the three
    /// directions, and the system; null when the record has bytes no save explains.</summary>
    internal static (double[] I, double[] J, int System)? InsertionOffsets(Value own)
    {
        if (!KnownInsertion(own)) return null;
        var b = own.Items![2].Bytes;
        double At(int place) => BitConverter.ToDouble(b, 9 + 8 * place);
        return ([At(0), At(2), At(4)], [At(1), At(3), At(5)], BitConverter.ToInt32(b, InsertionSystem));
    }

    /// <summary>True for a frame's insertion record: its joint offsets, their system and noughts after them.</summary>
    static bool KnownInsertion(Value own) =>
        Is(own, "TYFOffset", 1) && own.Items![2].Kind == Kind.Raw && own.Items[2].Bytes is var b && b.Length >= InsertionNoOffsets.Length
        && b.AsSpan(0, 9).SequenceEqual(InsertionNoOffsets.AsSpan(0, 9)) && b.AsSpan(InsertionSystem + 4).IndexOfAnyExcept((byte)0) < 0;

    /// <summary>The bytes after a diaphragm constraint's axis about global Z, as x055 saved them.</summary>
    internal static readonly byte[] DiaphragmZ = Convert.FromHexString("0000000000000000000000000000000000000100000000000000000000000001000000000000000000000000000000000000000000000000000000000000000000000000000000000000");

    /// <summary>SAP2000's code of a diaphragm's axis (DD1, 2026-12-23: DXGLOBAL 1, DYGLOBAL 2, DZGLOBAL 3, DAutoGLOBAL 4).</summary>
    internal static readonly string[] DiaphragmAxes = ["X", "Y", "Z", "Auto"];

    /// <summary>The place of a constraint's coordinate system in the bytes after its switches (1 GLOBAL, then the systems in
    /// their order: DD1's DXCSYS1 2, DXCSYS2 3), and of a diaphragm's "assign a different diaphragm to each level" (DMULTI)
    /// and "semi-rigid" (Q4b, 2026-12-23: Q-D2, the only change from Q4a).</summary>
    internal const int ConstraintSystem = 18, ConstraintMultiLevel = 58, ConstraintSemiRigid = 73;

    /// <summary>A constraint's coordinate system, by its place.</summary>
    internal static long ConstraintSystemOf(Value c) => BitConverter.ToInt32(ConstraintRest(c), ConstraintSystem);

    int SystemPlace(string? system) => system is null or "" ? 1 : List("CoordSystems").FindIndex(v => v.Field("Name")?.Text.Equals(system, StringComparison.OrdinalIgnoreCase) == true) is >= 0 and var at ? at + 1
        : throw new InvalidDataException($"The model has no coordinate system {system}.");

    /// <summary>Adds a diaphragm constraint about global Z, as ConstraintDef.SetDiaphragm does (x055: D1): type 2, axis 3,
    /// six zero switches. Joints are put in it with <see cref="AddToConstraint"/>.</summary>
    public void AddDiaphragm(string name) => AddDiaphragm(name, "Z", null, false);

    /// <summary>Adds a diaphragm constraint about an axis (X, Y, Z or Auto) of a coordinate system, one for each level or not,
    /// as the Constraint Definitions - Diaphragm table saved DD1's thirteen (2026-12-23).</summary>
    public void AddDiaphragm(string name, string axis, string? system, bool multiLevel, bool semiRigid = false)
    {
        var code = Array.FindIndex(DiaphragmAxes, a => a.Equals(axis, StringComparison.OrdinalIgnoreCase)) + 1;
        if (code == 0) throw Refused($"diaphragm {name} about axis {axis}");
        var place = SystemPlace(system);
        Unlocked();
        var list = List("Constraints", create: true);
        if (list.Any(c => c.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true)) throw new InvalidDataException($"The model already has a constraint {name}.");
        var c = Blank("CONSTRAINTARRAY", 2);
        SetText(c.Field("Name")!, name);
        c.Field("Type")!.Number = 2;
        c.Field("Axis")!.Number = code;
        var switches = c.Items![3];
        switches.Items = Enumerable.Range(0, 6).Select(_ => new Value { Kind = Kind.Byte }).ToList();
        switches.Rows = 1; switches.Columns = 6;
        var rest = (byte[])DiaphragmZ.Clone();
        BitConverter.TryWriteBytes(rest.AsSpan(ConstraintSystem), place);
        rest[ConstraintMultiLevel] = (byte)(multiLevel ? 1 : 0);
        rest[ConstraintSemiRigid] = (byte)(semiRigid ? 1 : 0);
        SetConstraintRest(c, rest);
        list.Add(c);
        Recount("Constraints");
    }

    /// <summary>Puts a joint in a constraint, as PointObj.SetConstraint does (x055: joints 14 and 15 in D1). SAP2000 keeps
    /// the list in the order the joints were put in, not by joint (sap-cmd C11: joint 3, then joint 1), so a new entry
    /// always goes at the end.</summary>
    public void AddToConstraint(string joint, string constraint)
    {
        Unlocked();
        var c = List("Constraints").FindIndex(x => x.Field("Name")?.Text == constraint);
        if (c < 0) throw new InvalidDataException($"The model has no constraint {constraint}.");
        var r = Blank("TYCJoint", 1);
        r.Items![0].Number = 1;
        var place = PointPlace(joint);
        r.Field("Point")!.Number = place;
        r.Field("Constraint")!.Number = c + 1;
        if (List("ConstraintJoints", create: true).Any(x => x.Field("Point")?.Number == place && x.Field("Constraint")?.Number == c + 1))
            throw new InvalidDataException($"Joint {joint} is in constraint {constraint} already.");
        Append("ConstraintJoints", r, "Point", place, "a joint constraint", atEnd: true);
    }

    /// <summary>Takes a joint out of a constraint, as PointObj.DeleteConstraint does (sap-cmd C14: joint 1 out of D1, its
    /// entry taken from the list, the others kept in their order). A joint in several constraints leaves only the one named.</summary>
    public void RemoveFromConstraint(string joint, string constraint)
    {
        Unlocked();
        var c = List("Constraints").FindIndex(x => x.Field("Name")?.Text == constraint);
        if (c < 0) throw new InvalidDataException($"The model has no constraint {constraint}.");
        var place = PointPlace(joint);
        var list = List("ConstraintJoints");
        var entry = list.FirstOrDefault(x => x.Field("Point")?.Number == place && x.Field("Constraint")?.Number == c + 1)
            ?? throw new InvalidDataException($"Joint {joint} is not in constraint {constraint}.");
        list.Remove(entry);
        Recount("ConstraintJoints");
    }

    /// <summary>Deletes a constraint, as ConstraintDef.Delete does (sap-cmd C16: D1 of D1, D2; C17: D2, the last): its
    /// definition and its joints' entries go, and the entries of the constraints after it point one place lower.</summary>
    public void DeleteConstraint(string name)
    {
        Unlocked();
        var list = List("Constraints");
        var c = list.FindIndex(x => x.Field("Name")?.Text == name);
        if (c < 0) throw new InvalidDataException($"The model has no constraint {name}.");
        ConstraintLeavesLoads(name, c + 1);
        list.RemoveAt(c);
        Recount("Constraints");
        if (root.Field("ConstraintJoints")?.Items is not { } joints) return;
        joints.RemoveAll(x => x.Field("Constraint")?.Number == c + 1);
        foreach (var x in joints) if (x.Field("Constraint") is { } f && f.Number > c + 1) f.Number--;
        // With no joint left in any, SAP2000 writes no list (DGD, 2026-12-23).
        if (joints.Count > 0) Recount("ConstraintJoints");
        else if (root.Field("ConstraintJoints") is { } empty) { empty.Items = null; empty.Rows = empty.Columns = 0; }
    }

    /// <summary>Adds a joint pattern, as PatternDef.SetPattern does (x033: JP2 after Default): a copy of the first one.</summary>
    public void AddJointPattern(string name)
    {
        var list = List("JointPatterns");
        if (list.Any(x => x.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true)) throw new InvalidDataException($"The model already has a joint pattern {name}.");
        var template = list.FirstOrDefault(x => Is(x, "PATTERNARRAY", 2)) ?? throw NoTemplate("a joint pattern");
        var p = Clone(template);
        SetText(p.Field("Name")!, name);
        list.Add(p);
        Recount("JointPatterns");
    }

    /// <summary>Takes out a joint pattern (X8g, 2026-12-22: the second of three beside Default; nothing else changed). Default stays, as
    /// in SAP2000; the caller refuses one a table of the model names.</summary>
    public void DeleteJointPattern(string name)
    {
        Unlocked();
        var list = List("JointPatterns");
        var p = list.FindIndex(x => x.Field("Name")?.Text == name);
        if (p < 0) throw new InvalidDataException($"The model has no joint pattern {name}.");
        if (p == 0) throw Refused($"deleting joint pattern {name}, SAP2000's own first one");
        var pressures = new[] { "AreaPressureLoads", "AreaPorePressureLoads", "SolidPressureLoads", "SolidPorePressureLoads" }.SelectMany(n => root.Field(n)?.Items ?? []).Select(l => l.Field("JointPattern")!).ToList();
        if (pressures.Exists(v => v.Number == p + 1)) throw Refused($"deleting joint pattern {name}, which a surface pressure uses");
        foreach (var v in pressures) if (v.Number > p + 1) v.Number--;
        // A temperature load names its joint pattern by place (C1i).
        foreach (var l in (root.Field("FrameTemperatureLoads")?.Items ?? []).Concat(root.Field("AreaTemperatureLoads")?.Items ?? []).Concat(root.Field("SolidTemperatureLoads")?.Items ?? []))
            if (Is(l, "TYTLoad", 1) && BitConverter.ToInt32(l.Items![6].Bytes, 0) is var by && by > p)
                if (by == p + 1) throw Refused($"deleting joint pattern {name}, which a temperature load uses");
                else BitConverter.GetBytes(by - 1).CopyTo(l.Items[6].Bytes, 0);
        foreach (var l in (root.Field("FrameStrainLoads")?.Items ?? []).Concat(root.Field("SolidStrainLoads")?.Items ?? []).Concat(root.Field("AreaStrainLoads")?.Items ?? []))
            if (l.Field("JtPattern") is { } by && by.Number > p)
                if (by.Number == p + 1) throw Refused($"deleting joint pattern {name}, which a strain load uses");
                else by.Number--;
        PatternValuesAfter(name, p + 1);
        // So do an area's material temperature, thickness and joint offset overwrites (Q1i, Q1j, Q1k).
        foreach (var x in root.Field("MaterialTemperatures")?.Items ?? [])
            if (x.Field("JtPattern")!.Number is var at && at == p + 1) throw Refused($"deleting joint pattern {name}, which a material temperature uses");
            else if (at > p) x.Field("JtPattern")!.Number--;
        foreach (var a in root.Field("Areas")?.Items ?? [])
            foreach (var (block, byte0) in new[] { (AEdgeThick, 8), (AOffsetHow, 4) })
                if (a.Items!.Count > block && a.Items[block].Bytes is { } b && b.Length >= byte0 + 4 && BitConverter.ToInt32(b, byte0) is var at && at > p)
                    if (at == p + 1) throw Refused($"deleting joint pattern {name}, which area {a.Items[AName].Text}'s overwrites use");
                    else SetInt(a.Items[block], byte0, at - 1);
        list.RemoveAt(p);
        Recount("JointPatterns");
    }

    /// <summary>The bytes of a section cut by group, analysis results, default location, as x062 saved them for group G2
    /// at place 2; the group's place is bytes 6 to 9.</summary>
    internal static readonly byte[] CutByGroup = Convert.FromHexString("01010000000002000000010000000000000000000000000000000000000000010000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000");
    /// <summary>The tail of a cut the Define > Section Cuts window saved: unit axes (sdb-buttons-2 Q06-Q08).</summary>
    internal static readonly byte[] CutTailWindow = Convert.FromHexString("010300000003000000000000000000F03F000000000000000000000000000000000000000000000000000000000000F03F000000000000000000000000000000000000000000000000000000000000F03F");
    internal static readonly byte[] CutTail = Convert.FromHexString("010300000003000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000");

    /// <summary>What S11's SC-ADV (SAP2000 26.3, 2026-12-22) has where every other cut has zeros: the last 8 bytes of its
    /// block (-1, then local plane 31) and the first four numbers of its two vectors: Coord Dir (1), GLOBAL (1), then Z (3)
    /// for the axis, and X (1) and Y (2) for the plane.</summary>
    internal static readonly byte[] CutAdvancedEnd = Convert.FromHexString("FFFFFFFF1F000000");
    internal static readonly int[] CutAdvancedAxis = [1, 1, 3, 0], CutAdvancedPlane = [1, 1, 1, 2];

    /// <summary>True for a cut whose advanced local axes are SAP2000's defaults, as S11 saved SC-ADV.</summary>
    internal static bool IsCutAdvanced(Value c) =>
        c.Items![4].Bytes.AsSpan(49).SequenceEqual(CutAdvancedEnd) && Vector(c, "Vector1", CutAdvancedAxis) && Vector(c, "Vector2", CutAdvancedPlane);

    static bool Vector(Value c, string field, int[] first) =>
        c.Field(field)?.Items is { Count: 8 } v && Enumerable.Range(0, 4).All(k => v[k].Number == first[k]) && v.Skip(4).All(x => x.Double == 0);

    /// <summary>Adds a section cut defined by a group, for analysis results at the default location, as the Section Cuts
    /// 1 - General table import does (x062: SCUT1 by G2). The group's place is bytes 6 to 9: SAP2000's own window saves
    /// on the pile model put 1 there for ALL, 2 for TRANSVERSE BEAMS and 3 for LONGITUDAL BEAMS (sdb-buttons-2 Q06-Q08).
    /// The window also keeps the default location it worked out and unit axes; the import keeps zeros, as here.</summary>
    public void AddSectionCut(string name, string group) => AddSectionCut(new SdbCut(name, group));

    /// <summary>A section cut by a group: its result type (1 Analysis, 2 Wall, 3 Spandrel, 4 Slab design), the wall design
    /// angle, a user location, the element side of a design cut or one by quadrilaterals (V3, 2026-12-22: 1 at bytes 14 to
    /// 17 for Negative, which SAP2000 calls Bottom too, 0 for Positive or Top) and the analysis cut's rotation about Z (A), Y (B) or X (C), in degrees.</summary>
    public sealed record SdbCut(string Name, string Group, int Type = 1, double DesignAngle = 0, bool DefaultLoc = true,
        double X = 0, double Y = 0, double Z = 0, double A = 0, double B = 0, double C = 0, IReadOnlyList<double[]>? Quad = null,
        bool Advanced = false, bool Negative = false, CutOwnAxes? Axes = null);

    /// <summary>A cut's advanced local axes other than SAP2000's defaults: the local plane (31, 12...) and its two vectors, each a choice
    /// (1 Coord Dir, 2 Two Joints, 3 User Vector), its two directions (1 X, 2 Y, 3 Z, negative the other way), and its vector or the places of its two joints
    /// (where an object's own axes keep them, AX1, 2026-12-23). S11 shows the defaults only; the places of the rest are read from that record's own fields (Ahmed 2026-12-23: try what has no save).</summary>
    public sealed record CutOwnAxes(int Plane, (int Choice, long One, long Two, double[] Vector) Axis, (int Choice, long One, long Two, double[] Vector) InPlane, string Say);

    static readonly string[] AxisChoices = ["Coord Dir", "Two Joints", "User Vector"];

    /// <summary>The advanced axes of a "Section Cuts 2" row, null when they are SAP2000's defaults.</summary>
    public CutOwnAxes? OwnAxes(IReadOnlyDictionary<string, string> row)
    {
        string V(string k) => row.TryGetValue(k, out var v) ? v.Trim() : "";
        int Way(string w) => w.TrimStart('+', '-').ToUpperInvariant() switch { "X" => 1, "Y" => 2, "Z" => 3, _ => 0 } * (w.StartsWith('-') ? -1 : 1);
        double Num(string k) => double.TryParse(V(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;
        long Joint(string k) => V(k) is "" or "None" ? 0 : PointPlace(V(k));
        (int, long, long, double[]) One(string option, string d1, string d2, string pre)
        {
            var choice = Math.Max(0, Array.FindIndex(AxisChoices, c => c.Equals(V(option), StringComparison.OrdinalIgnoreCase))) + 1;
            return choice switch { 2 => (2, Joint(pre + "VecJt1"), Joint(pre + "VecJt2"), new double[3]), 3 => (3, pre == "Ax" ? 3 : 1, pre == "Ax" ? 0 : 2, [Num(pre + "VecX"), Num(pre + "VecY"), Num(pre + "VecZ")]), _ => (1, Way(V(d1)), Way(V(d2)), new double[3]) };
        }
        var plane = int.TryParse(V("LocalPlane"), out var p) ? p : 31;
        var (axis, inPlane) = (One("AxOption1", "AxCoordDir", "", "Ax"), One("PlOption1", "CoordDir1", "CoordDir2", "Pl"));
        if (V("AxCoordSys") is { Length: > 0 } s1 && !s1.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase) || V("PlCoordSys") is { Length: > 0 } s2 && !s2.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase))
            throw Refused($"a section cut's advanced local axes in {V("AxCoordSys")}, {V("PlCoordSys")}");
        if (plane == 31 && axis is (1, 3, 0, _) && inPlane is (1, 1, 2, _)) return null;
        return new(plane, axis, inPlane, string.Join(" ", row.Where(k => k.Key is not ("SectionCut" or "GUID") && k.Value is not ("" or "0" or "None")).Select(k => k.Value)));
    }

    /// <summary>The "Section Cuts 2" row a cut's record says, SAP2000's defaults (S11) or others; null when it has no advanced axes.</summary>
    internal static Dictionary<string, string>? AxesRow(Value c, Func<long, string> joint)
    {
        var end = c.Items![4].Bytes.AsSpan(49);
        if (BitConverter.ToInt32(end) != -1 || c.Field("Vector1")?.Items is not { Count: 8 } a || c.Field("Vector2")?.Items is not { Count: 8 } b || a[0].Number is < 1 or > 3 || b[0].Number is < 1 or > 3 || a[1].Number != 1 || b[1].Number != 1) return null;
        static string Way(long n) => (n < 0 ? "-" : "") + (Math.Abs(n) switch { 1 => "X", 2 => "Y", 3 => "Z", _ => "" });
        static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
        var row = StructureExtras.CutAxesDefault.ToDictionary(k => k.Key, k => k.Value);
        row["LocalPlane"] = BitConverter.ToInt32(end[4..]).ToString(CultureInfo.InvariantCulture);
        foreach (var (v, pre, option) in new[] { (a, "Ax", "AxOption1"), (b, "Pl", "PlOption1") })
        {
            row[option] = AxisChoices[v[0].Number - 1];
            if (v[0].Number == 2) (row[pre + "VecJt1"], row[pre + "VecJt2"]) = (joint(VectorJoints(pre == "Ax" ? c.Field("Vector1")! : c.Field("Vector2")!).First), joint(VectorJoints(pre == "Ax" ? c.Field("Vector1")! : c.Field("Vector2")!).Second));
            else if (v[0].Number == 3) for (var k = 0; k < 3; k++) row[pre + "Vec" + "XYZ"[k]] = N(v[5 + k].Double);
            else if (pre == "Ax") row["AxCoordDir"] = Way(v[2].Number);
            else (row["CoordDir1"], row["CoordDir2"]) = (Way(v[2].Number), Way(v[3].Number));
        }
        return row;
    }

    /// <summary>Adds a section cut by a group as the Section Cuts 1 - General import saves it (P15f, pile P01, 2026-12-15:
    /// cuts SC4-SC21). The 88-byte block: byte 2 0 (by group), bytes 6-9 the group's place, 10-13 the result type
    /// (1 Analysis, 2 Wall, 3 Spandrel, 4 Slab), 18-25 the design angle, 31 1 at the default location, 32-55 the user
    /// location X, Y, Z, 56-79 the angles A, B, C. The tail holds the cut's axes, row by row: unit axes turned by the one
    /// angle given (A about Z, B about Y, C about X); a wall cut's (0, cos t, -sin t / 0, sin t, cos t / 1, 0, 0) for design
    /// angle t; a spandrel's or slab's (1, -0, 0 / 0, 0, -1 / 0, 1, 0). A plain analysis cut at the default place keeps the
    /// zero axes x062 showed. Two angles at once were not in the save and are named not proven.</summary>
    public void AddSectionCut(SdbCut cut)
    {
        var (name, group) = (cut.Name, cut.Group);
        if (cut.Type is < 1 or > 4) throw Refused($"section cut {name} of result type {cut.Type}");
        if (cut.Type != 1 && (cut.A != 0 || cut.B != 0 || cut.C != 0)) throw Refused($"design section cut {name} with analysis angles");
        Unlocked();
        var g = List("Groups").FindIndex(x => x.Field("Name")?.Text == group);
        if (g < 0) throw new InvalidDataException($"The model has no group {group}.");
        var list = List("SectionCuts", create: true);
        if (list.Any(c => c.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true)) throw new InvalidDataException($"The model already has a section cut {name}.");
        // A cut by a quadrilateral, as SAP2000 26.3 saved CPM-SC13 (P15f, 2026-12-15): byte 2 1, the group's place still at
        // 6-9, NumQuads 1, one SECTIONCUTQUADARRAY of its four corners' X, Y and Z, the default location and unit axes.
        // S11 (2026-12-22, SC-2Q) has two: NumQuads 2 and two SECTIONCUTQUADARRAY, the rest the same. Only that was in the
        // saves: quadrilaterals of four corners, analysis results at the default place, not turned.
        if (cut.Quad is { } quad && (quad.Count == 0 || quad.Count % 4 != 0 || quad.Any(p => p.Length != 3))) throw Refused($"section cut {name} by quadrilaterals other than ones of four corners");
        if (cut is { Quad: not null } and not { Type: 1, Advanced: false }) NotProven($"section cut {name} by quadrilaterals, for design or with advanced axes");
        // Advanced local axes as SAP2000 26.3 saved SC-ADV (S11): its defaults, axis 1 to coordinate Z and plane 31 to X and Y.
        if (cut.Advanced && cut is not { Type: 1, DefaultLoc: true, A: 0, B: 0, C: 0 })
            NotProven($"section cut {name} with advanced local axes on a design cut, a user location or a turned cut");
        if (new[] { cut.A, cut.B, cut.C }.Count(v => v != 0) > 1) NotProven($"section cut {name} turned by two or three angles");
        // Two joints and a user's vectors are as SAP2000 saved them (T07 of 2026-12-31).
        var c = Blank("SECTIONCUTARRAY", 1);
        SetText(c.Field("Name")!, name);
        var block = (byte[])CutByGroup.Clone();
        if (cut.Quad is not null) { block[2] = 1; BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(26), cut.Quad.Count / 4); }
        if (cut.Advanced) CutAdvancedEnd.CopyTo(block, 80);
        if (cut.Axes is { } plane) BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(84), plane.Plane);
        BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(6), g + 1);
        BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(10), cut.Type);
        BinaryPrimitives.WriteDoubleLittleEndian(block.AsSpan(18), cut.DesignAngle);
        if (cut.Negative && cut.Type == 1 && cut.Quad is null) throw Refused($"the negative side of section cut {name}, an analysis cut by a group, which has no side");
        block[14] = (byte)(cut.Negative ? 1 : 0);
        block[31] = (byte)(cut.DefaultLoc ? 1 : 0);
        var at = 32;
        foreach (var v in new[] { cut.X, cut.Y, cut.Z, cut.A, cut.B, cut.C }) { BinaryPrimitives.WriteDoubleLittleEndian(block.AsSpan(at), v); at += 8; }
        SetCutBlock(c, block);
        foreach (var v in new[] { "Vector1", "Vector2" })
        {
            var vec = Blank("TYVectorSpecification", 1);
            vec.Items![1].Number = 1;
            if (cut.Advanced) for (var k = 0; k < 4; k++) vec.Items[k].Number = (v == "Vector1" ? CutAdvancedAxis : CutAdvancedPlane)[k];
            if (cut.Axes is { } axes)
            {
                var (choice, one, two, vector) = v == "Vector1" ? axes.Axis : axes.InPlane;
                vec.Items[0].Number = choice;
                // Two joints stand beside the directions, which stay SAP2000's defaults.
                if (choice == 2) PutVectorJoints(vec, (int)one, (int)two); else (vec.Items[2].Number, vec.Items[3].Number) = (one, two);
                for (var k = 0; k < 3; k++) SetDouble(vec.Items[5 + k], vector[k]);
            }
            c.Items![c.Items.FindIndex(x => x.Name == v)] = new Value { Kind = Kind.Record, Name = v, Class = vec.Class, Format = vec.Format, Items = vec.Items };
        }
        if (cut.Quad is { } corners)
        {
            var quads = c.Field("Quads")!;
            quads.Items = [.. corners.Chunk(4).Select(four =>
            {
                var q = Blank("SECTIONCUTQUADARRAY", 1);
                for (var k = 0; k < 3; k++) SetDoubles(q.Field(new[] { "X", "Y", "Z" }[k])!, four.Select(p => p[k]).ToList());
                return q;
            })];
            quads.Rows = 1;
            quads.Columns = quads.Items.Count;
        }
        SetBytes(c.Items![^1], 0, (cut.Quad is not null || cut.Advanced) && cut is { Type: 1, A: 0, B: 0, C: 0 } ? CutTailWindow : cut is { Type: 1, DefaultLoc: true, X: 0, Y: 0, Z: 0, A: 0, B: 0, C: 0 } ? CutTail : CutAxes(cut));
        list.Add(c);
        Recount("SectionCuts");
    }

    /// <summary>A cut's 88 bytes before its vectors as one block, for a cut by a group: the 26 bytes, NumQuads, an empty
    /// quadrilateral list (one 0 byte) and the 57 after it (x062, P15f). One by quadrilaterals gives the same block, its list apart.</summary>
    internal static byte[] CutBlock(Value c)
    {
        if (c.Items is not { Count: > 4 }) return [];
        var block = new byte[88];
        c.Items[1].Bytes.AsSpan(0, 26).CopyTo(block);
        BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(26), (int)c.Field("NumQuads")!.Number);
        c.Items[4].Bytes.AsSpan(0, 57).CopyTo(block.AsSpan(31));
        return block;
    }

    static void SetCutBlock(Value c, byte[] block)
    {
        if (block[30] != 0) throw new InvalidDataException("A section cut by a group has no quadrilateral list.");
        SetBytes(c.Items![1], 0, block.AsSpan(0, 26));
        c.Field("NumQuads")!.Number = BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(26));
        SetBytes(c.Items[4], 0, block.AsSpan(31));
    }

    /// <summary>The tail of a cut: the list header of CutTail and its nine axes, row by row (see <see cref="AddSectionCut(SdbCut)"/>).</summary>
    internal static byte[] CutAxes(SdbCut cut)
    {
        static (double C, double S) Turn(double deg) => (Math.Cos(deg * Math.PI / 180), Math.Sin(deg * Math.PI / 180));
        double[] m;
        if (cut.Type == 2) { var (c, s) = Turn(cut.DesignAngle); m = [0, c, 0.0 - s, 0, s, c, 1, 0, 0]; }
        else if (cut.Type is 3 or 4 && cut.DesignAngle != 0) { var (c, s) = Turn(cut.DesignAngle); m = [c, 0, s, s, 0, 0.0 - c, 0, 1, 0]; } // about Z, as a wall's
        else if (cut.Type is 3 or 4) m = [1, -0.0, 0, 0, 0, -1, 0, 1, 0];
        else if (new[] { cut.A, cut.B, cut.C }.Count(a => a != 0) > 1)
        {
            // A about Z, then B about the turned Y, then C about the turned X, as SAP2000's local axes angles go.
            var ((ca, sa), (cb, sb), (cc, sc)) = (Turn(cut.A), Turn(cut.B), Turn(cut.C));
            m = [ca * cb, ca * sb * sc - sa * cc, ca * sb * cc + sa * sc, sa * cb, sa * sb * sc + ca * cc, sa * sb * cc - ca * sc, 0.0 - sb, cb * sc, cb * cc];
        }
        else if (cut.A != 0) { var (c, s) = Turn(cut.A); m = [c, 0.0 - s, 0, s, c, 0, 0, 0, 1]; }
        else if (cut.B != 0) { var (c, s) = Turn(cut.B); m = [c, 0, s, 0, 1, 0, 0.0 - s, 0, c]; }
        else if (cut.C != 0) { var (c, s) = Turn(cut.C); m = [1, 0, 0, 0, c, 0.0 - s, 0, s, c]; }
        else m = [1, 0, 0, 0, 1, 0, 0, 0, 1];
        var tail = (byte[])CutTail.Clone();
        for (var k = 0; k < 9; k++) BinaryPrimitives.WriteDoubleLittleEndian(tail.AsSpan(tail.Length - 72 + 8 * k), m[k]);
        return tail;
    }

    /// <summary>Whether a cut's tail holds the axes its angles give: SAP2000's own last digit of three turns together is not always ours (SGT, SQ6 and SQ7 of RS8, 2027-01-01).</summary>
    internal static bool AreCutAxes(ReadOnlySpan<byte> tail, SdbCut cut)
    {
        var want = CutAxes(cut);
        var head = want.Length - 72;
        if (tail.Length != want.Length || !tail[..head].SequenceEqual(want.AsSpan(0, head))) return false;
        for (var k = head; k < want.Length; k += 8) if (!(Math.Abs(BitConverter.ToDouble(tail[k..]) - BitConverter.ToDouble(want, k)) < 1e-12)) return false;
        return true;
    }

    /// <summary>Deletes a section cut, as SAP2000 26.3 does it (P15g: CPM-SC13 out of P15f): its record goes and the list
    /// is counted again; nothing else names a cut.</summary>
    public void DeleteSectionCut(string name)
    {
        Unlocked();
        var list = List("SectionCuts");
        var c = list.FirstOrDefault(x => x.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true) ?? throw new InvalidDataException($"The model has no section cut {name}.");
        list.Remove(c);
        Recount("SectionCuts");
    }

    /// <summary>Adds a solid property, as PropSolid.SetProp does (x042: SOLID2 of 4000Psi, no angles, incompatible modes):
    /// a copy of a solid property of the model with the name set, its GUID empty and the colour given.</summary>
    public void AddSolidProperty(string name, string like, long color)
    {
        var list = List("SolidProperties");
        if (list.Any(x => x.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true)) throw new InvalidDataException($"The model already has a solid property {name}.");
        var template = list.FirstOrDefault(x => x.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no solid property {like}.");
        if (!Is(template, "SOLIDPROPERTYARRAY", 1) || template.Items![1].Kind != Kind.Text) throw Refused("a solid property record of a shape not seen");
        var sp = Clone(template);
        SetText(sp.Field("Name")!, name);
        SetText(sp.Items![1], "");
        sp.Field("Color")!.Number = color;
        list.Add(sp);
        Recount("SolidProperties");
    }

    /// <summary>The dimension preferences by their byte place in the Dimensions record (x040: the five changed in one
    /// save through the Preferences - Dimensional table): doubles, or whole numbers of 4 bytes.</summary>
    static readonly Dictionary<string, (int At, bool Whole)> Dimensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MergeTol"] = (0, false), ["FineGrid"] = (16, false), ["Nudge"] = (24, false), ["SelectTol"] = (32, true), ["SnapTol"] = (36, true),
    };

    /// <summary>Sets one dimension preference (x040).</summary>
    public void SetDimension(string field, double value)
    {
        if (!Dimensions.TryGetValue(field, out var d)) throw Refused($"the dimension preference {field}; the saves showed {string.Join(", ", Dimensions.Keys)}");
        var rec = root.Field("Dimensions");
        if (rec is null || !Is(rec, "S_Dimensions", 1) || rec.Items is not [{ Kind: Kind.Raw } raw] || raw.Bytes.Length != 80) throw NoTemplate("the dimension preferences");
        var bytes = new byte[d.Whole ? 4 : 8];
        if (d.Whole)
        {
            if (value != Math.Round(value) || value < 0) throw new ArgumentException($"{field} is a whole number.");
            BinaryPrimitives.WriteInt32LittleEndian(bytes, (int)value);
        }
        else BinaryPrimitives.WriteDoubleLittleEndian(bytes, value);
        SetBytes(raw, d.At, bytes);
    }

    // ---------------------------------------------------------------- state

    /// <summary>True when the file holds analysis results (SAP2000 locks such a model): a load case says it has them.</summary>
    public bool HasResults => (root.Field("LoadCases")?.Items ?? []).Any(c => CaseBytes(c)[CaseHasResults] != 0);

    /// <summary>True when the model has been analysed at some time: SAP2000 then keeps mesh numbers in every joint, frame
    /// and area, and keeps them after unlocking. The series added objects only to a model never analysed, so those
    /// numbers for a new object are not known yet.</summary>
    public bool AnalysedBefore =>
        (root.Field("Points")?.Items ?? []).Any(p => p.Items?[JNumber].Number != 0)
        || (root.Field("Frames")?.Items ?? []).Any(f => f.Items?[FAnalysed].Number != 0)
        || (root.Field("Areas")?.Items ?? []).Any(a => a.Items?[AAnalysed].Number != 0);

    void Unlocked()
    {
        if (HasResults) throw Refused("a model with analysis results; clear them first (ClearResults), as SAP2000 does when it unlocks a model");
    }

    /// <summary>A new object's mesh numbers are those of an object never analysed, and its two lists of ten display flags
    /// are all 1: what SAP2000 gave the joint, frame and area added to a model analysed before (series 2, A01 to A03, and
    /// the real pile model, B01 and B02), and what every object of the first series has.</summary>
    static void NewObject(Value record, params int[] flagLists)
    {
        foreach (var at in flagLists)
            foreach (var flag in record.Items![at].Items ?? throw NoTemplate("an object's display flags")) flag.Number = 1;
    }

    // ---------------------------------------------------------------- joints

    /// <summary>Adds a joint with nothing connected, as SAP2000's PointObj.AddCartesian does (the series added joint 28 at
    /// (15, 0, 0)): the next number name, no restraint, a special joint.</summary>
    /// <returns>The joint's name.</returns>
    public string AddJoint(double x, double y, double z, string? name = null, bool forObject = false)
    {
        Unlocked();
        var points = List("Points");
        name ??= NextNumber(points, JName);
        Unique(points, JName, name, "joint");
        if (points.Any(p => Is(p, "S_POINTOBJECTS", 3) && p.Items![JX].Double == x && p.Items[JY].Double == y && p.Items[JZ].Double == z))
            throw Refused($"a joint at ({N(x)}, {N(y)}, {N(z)}), where there is one already");
        var template = points.LastOrDefault(p => Is(p, "S_POINTOBJECTS", 3) && p.Items![JRestraint].Number == 0 && p.Items[JTypes].Items is not null)
            ?? points.LastOrDefault(p => Is(p, "S_POINTOBJECTS", 3))
            ?? Shapes("Points").LastOrDefault(p => Is(p, "S_POINTOBJECTS", 3) && p.Items![JRestraint].Number == 0 && p.Items[JTypes].Items is not null)
            ?? Shapes("Points").LastOrDefault(p => Is(p, "S_POINTOBJECTS", 3)) ?? throw NoTemplate("a joint");
        var joint = Fresh(template);
        var f = joint.Items!;
        SetText(f[JName], name);
        (f[JSystem].Number, f[JRound].Number) = (1, 1); // GLOBAL, X Y Z, whatever the joint copied was in
        SetPlace(f, x, y, z);
        f[JConnected].Number = 0;
        // -1 for a joint added on its own; 0 for one made with a frame or area (FrameObj/AreaObj.AddByCoord, Model-B N02-N07).
        f[JFree].Number = forObject ? 0 : -1;
        f[JRestraint].Number = 0;
        f[JTypes].Items = null;
        f[JObjects].Items = null;
        f[JNumber].Number = 0;
        NewObject(joint, JFlags, JFlags2);
        NoJointAssigns(joint);
        points.Add(joint);
        Recount("Points");
        return name;
    }

    /// <summary>A frame's local axes from its I to J vector, by rows X, Y, Z and columns axis 1, 2, 3, as SAP2000 26.3 keeps
    /// them for a frame not turned: axis 1 along the frame, axis 3 = 1 x Z (1 x X for a vertical frame) and axis 2 = 3 x 1, each
    /// scaled by the reciprocal of its length. Every frame of the pile model and Model-B matches to the bit (2026-12-05;
    /// dividing instead came out 1 ulp off on pile P04).</summary>
    public static double[] FrameAxes(double dx, double dy, double dz)
    {
        var r1 = 1 / Math.Sqrt(dx * dx + dy * dy + dz * dz);
        double[] a1 = [dx * r1, dy * r1, dz * r1];
        // Axis 3 = 1 x Z; within SAP2000's vertical tolerance (the sine of axis 1 from Z under 0.001) 1 x X instead.
        var vertical = Math.Sqrt(a1[0] * a1[0] + a1[1] * a1[1]) < 1e-3;
        double[] a3 = vertical
            ? [a1[1] * 0 - a1[2] * 0, a1[2] * 1 - a1[0] * 0, a1[0] * 0 - a1[1] * 1]
            : [a1[1] * 1 - a1[2] * 0, a1[2] * 0 - a1[0] * 1, a1[0] * 0 - a1[1] * 0];
        var r3 = 1 / Math.Sqrt(a3[0] * a3[0] + a3[1] * a3[1] + a3[2] * a3[2]);
        a3 = [a3[0] * r3, a3[1] * r3, a3[2] * r3];
        double[] a2 = [a3[1] * a1[2] - a3[2] * a1[1], a3[2] * a1[0] - a3[0] * a1[2], a3[0] * a1[1] - a3[1] * a1[0]];
        var r2 = 1 / Math.Sqrt(a2[0] * a2[0] + a2[1] * a2[1] + a2[2] * a2[2]);
        a2 = [a2[0] * r2, a2[1] * r2, a2[2] * r2];
        return [a1[0], a2[0], a3[0], a1[1], a2[1], a3[1], a1[2], a2[2], a3[2]];
    }

    // The save says so by name: AR1's flat ones were gone after SAP2000's own save.
    void Crossed(string area) => NotProven($"area {area}, whose edges cross: SAP2000 takes such an area off by itself when it saves the model, so put its corners in order");

    /// <summary>Areas whose edges cross for now, while the joints of one save move one after the other.</summary>
    readonly SortedSet<string> _crossed = new(StringComparer.Ordinal);

    /// <summary>Moves a joint (the series moved free joint 28 by 0.5 m in X with EditGeneral.Move; pile P04 a joint between
    /// two columns): its four copies of the coordinates, its plan radius and angle, and the lengths and axes of the frames
    /// connected to it. more: other joints move in the same save (a story), so an area whose edges cross between two moves is looked at
    /// again when the last one has moved.</summary>
    public void MoveJoint(string name, double dx, double dy, double dz, bool more = false)
    {
        Unlocked();
        var joint = Find(List("Points"), JName, name, "joint", "S_POINTOBJECTS", 3);
        var f = joint.Items!;
        var points = List("Points");
        double x = f[JX].Double + dx, y = f[JY].Double + dy, z = f[JZ].Double + dz;
        if (points.Any(p => p != joint && p.Items![JX].Double == x && p.Items[JY].Double == y && p.Items[JZ].Double == z))
            throw Refused($"joint {name} moved onto another joint");
        // big-test pile P04 (2026-12-05): moving joint 7292 between two columns rewrote only each frame's two lengths and
        // two axes tables (FrameAxes); Model-B D10 the same for a level beam with end offsets. Anything else connected, a
        // turned frame, or a frame whose orientation code might change is refused: none was in the saves.
        var frames = new List<Value>();
        var shells = new List<Value>();
        var (links, solids) = (new List<Value>(), new List<Value>());
        var types = f[JTypes].Items ?? [];
        for (var k = 0; k < types.Count; k++)
        {
            var at = (int)f[JObjects].Items![k].Number;
            if (types[k].Number == FrameObject) frames.Add(Item(List("Frames"), at, "frame"));
            else if (types[k].Number == AreaObject) shells.Add(Item(List("Areas"), at, "area"));
            else if (types[k].Number == LinkObject) links.Add(Item(List("Links"), at, "link"));
            else if (types[k].Number == SolidObject) solids.Add(Item(List("Solids"), at, "solid"));
            else throw Refused($"moving joint {name}, which has an object other than a frame, an area, a link or a solid connected");
        }
        // Areas (Model-B D09): each flat area's centre, perimeter, area and axes are worked out again (AreaGeometry). A
        // warped area (its corners off one plane) or a turned one is refused: SAP2000's working for those is not matched.
        var reshaped = new List<(Value Area, AreaShape Shape)>();
        foreach (var a in shells)
        {
            if (!Is(a, "S_AREAOBJECTS", 8)) throw NoTemplate("an area");
            var corners = (a.Items![AJoints].Items ?? throw NoTemplate("an area's joints")).Select(j => Item(points, (int)j.Number, "joint")).ToList();
            var before = corners.Select(c => new[] { c.Items![JX].Double, c.Items[JY].Double, c.Items[JZ].Double }).ToArray();
            var after = corners.Select(c => c == joint ? new[] { x, y, z } : new[] { c.Items![JX].Double, c.Items[JY].Double, c.Items[JZ].Double }).ToArray();
            var area = a.Items[AName].Text;
            if (!EdgesCross(after)) _crossed.Remove(area);
            else if (!EdgesCross(before)) _crossed.Add(area);
            var shape = AreaGeometry(after) ?? throw NoTemplate($"area {a.Items[AName].Text}'s corners");
            var level = before.All(q => q[2] == before[0][2]) && after.All(q => q[2] == after[0][2]);
            // A turned area's axes turn about its new axis 3 by its own angle (SetAreaLocalAngle); no save moved one.
            if (a.Items[AAngle].Bytes[8] != 0)
            {
                // Advanced axes follow the area's new axis 3 and their own vector, as C2e has them (SdbEdits.LocalAxes).
                reshaped.Add((a, shape with { Axes = AxesAtPlaces("Area", a, after) }));
                continue;
            }
            if (!level && BinaryPrimitives.ReadDoubleLittleEndian(a.Items[AAngle].Bytes) is var turn && a.Items[AAngle].Bytes.Any(b => b != 0) && shape.Axes is { Length: 9 } m0)
            {
                double c = Math.Cos(turn * Math.PI / 180), s = Math.Sin(turn * Math.PI / 180);
                shape = shape with { Axes = [.. Enumerable.Range(0, 9).Select(k => (k % 3) switch { 0 => c * m0[k] + s * m0[k + 1], 1 => c * m0[k] - s * m0[k - 1], _ => m0[k] })] };
            }
            // A level area keeps its axes, unless the move turned it over (AR2's ML0X).
            var over = level && AreaGeometry(before)?.Axes is { } had && shape.Axes is { } has && had[8] * has[8] < 0;
            reshaped.Add((a, level && !over ? shape with { Axes = null } : shape));
        }
        if (!more && _crossed.Count > 0)
        {
            // SAP2000 lets its user do it, so the file has it too and the answer says what SAP2000 does with it (Ahmed 2026-12-24: whatever SAP2000 allows is saved).
            foreach (var area in _crossed) Crossed(area);
            _crossed.Clear();
        }
        var moved = new List<(Value Frame, double Length, double[] Axes)>();
        var lengthOnly = new List<(Value Frame, double Length)>();
        foreach (var fr in frames)
        {
            var g = fr.Items!;
            var frameName = g[FName].Text;
            if (!Is(fr, "S_LINEOBJECTS", 4) || g[FAxes].Items?.Count != 9 || g[FAxes2].Items?.Count != 9) throw NoTemplate("a frame's local axes");
            // Field 17 (end offsets) stays as it was (Model-B D10: frame 41 with offsets).
            Value Other(int at) => Item(points, (int)g[at].Number, "joint");
            (double X, double Y, double Z) End(int at) => Other(at) == joint ? (x, y, z) : (Other(at).Items![JX].Double, Other(at).Items![JY].Double, Other(at).Items![JZ].Double);
            (double X, double Y, double Z) Was(int at) => (Other(at).Items![JX].Double, Other(at).Items![JY].Double, Other(at).Items![JZ].Double);
            var (i, j) = (End(FJointI), End(FJointJ));
            double ex = j.X - i.X, ey = j.Y - i.Y, ez = j.Z - i.Z;
            var length = Math.Sqrt(ex * ex + ey * ey + ez * ez);
            // Field 51 stays as it was where the pile model keeps 2 on its 66 sloping frames and 1 on columns off plumb; a level beam or a
            // column that a moved joint tilts becomes a brace (LM2, 2026-12-23), as one made there is.
            var (wasI, wasJ) = (Was(FJointI), Was(FJointJ));
            var (old, turnedTo) = (OrientationOf(wasJ.X - wasI.X, wasJ.Y - wasI.Y, wasJ.Z - wasI.Z), OrientationOf(ex, ey, ez));
            if (old != turnedTo && g[FOrientation].Number == old) g[FOrientation].Number = turnedTo;
            if (g[FAngle].Bytes[8] != 0 && length > 0)
            {
                // Advanced axes follow the frame's new axis 1 and their own vector, as C2e and AX3 have them (SdbEdits.LocalAxes).
                moved.Add((fr, length, AxesAtPlaces("Frame", fr, [[i.X, i.Y, i.Z], [j.X, j.Y, j.Z]])));
                continue;
            }
            if (g[FAngle].Bytes.Any(b => b != 0))
            {
                // A turned frame that keeps its direction (a column whose top joint goes up) changes only its two lengths
                // (sap-kind-fg F02, Model-B 2026-12-06: column 60 at angle 180, joint 21 up 0.5 m). A turned frame that
                // changes direction was not in the saves and is refused.
                var (wi, wj) = (Was(FJointI), Was(FJointJ));
                double wx = wj.X - wi.X, wy = wj.Y - wi.Y, wz = wj.Z - wi.Z; var wl = Math.Sqrt(wx * wx + wy * wy + wz * wz);
                if (length <= 0 || wl <= 0 || Math.Abs(ex / length - wx / wl) > 1e-12 || Math.Abs(ey / length - wy / wl) > 1e-12 || Math.Abs(ez / length - wz / wl) > 1e-12)
                {
                    // It turns with its joint: its new axes, axis 2 and 3 turned about axis 1 by its own angle (SetFrameLocalAngle).
                    if (length <= 0) throw Refused($"moving joint {name}, which leaves frame {frameName} with no length");
                    var turn = BinaryPrimitives.ReadDoubleLittleEndian(g[FAngle].Bytes) * Math.PI / 180;
                    var (m, c, s) = (FrameAxes(ex, ey, ez), Math.Cos(turn), Math.Sin(turn));
                    moved.Add((fr, length, [.. Enumerable.Range(0, 9).Select(k => (k % 3) switch { 1 => c * m[k] + s * m[k + 1], 2 => c * m[k] - s * m[k - 1], _ => m[k] })]));
                    continue;
                }
                lengthOnly.Add((fr, length));
                continue;
            }
            var sine = Math.Sqrt(ex * ex + ey * ey) / length;
            // Its stations stay as they were, by spacing too (Model-B D09: frame 85).
            moved.Add((fr, length, FrameAxes(ex, ey, ez)));
        }
        SetPlace(f, x, y, z);
        // A link's length and axes, and a solid's joint volumes and centre, as a new one's (AddLink, AddSolid); a turned area, a turned frame and
        // a link moved as SAP2000 26.3 moved them (NPQ8 L2, 2026-12-31), no save moved a solid.
        foreach (var link in links)
        {
            var g = link.Items!;
            var ends = g[2].Items!.Where(j => j.Number > 0).Select(j => Item(points, (int)j.Number, "joint").Items!).ToList();
            if (ends.Count < 2 || ends[0] == ends[1])
            {
                // A one-joint link turns only when its advanced axes point at joints.
                if (g[11].Bytes is { Length: 9 } one && one[8] != 0) { var m = AxesAtPlaces("Link", link, PlacesOf("Link", link)); SetAxes(g[15], m); SetAxes(g[16], m); }
                continue;
            }
            double lx = ends[1][JX].Double - ends[0][JX].Double, ly = ends[1][JY].Double - ends[0][JY].Double, lz = ends[1][JZ].Double - ends[0][JZ].Double;
            SetDouble(g[6], Math.Sqrt(lx * lx + ly * ly + lz * lz));
            var turnedLink = g[11].Bytes.Any(b => b != 0) ? AxesAtPlaces("Link", link, PlacesOf("Link", link)) : FrameAxes(lx, ly, lz);
            SetAxes(g[15], turnedLink);
            SetAxes(g[16], turnedLink);
        }
        foreach (var solid in solids)
        {
            var (volumes, centre) = SolidGeometry(solid.Field("Joints")!.Items!.Select(j => Item(points, (int)j.Number, "joint").Items!).Select(p => new[] { p[JX].Double, p[JY].Double, p[JZ].Double }).ToArray());
            SetDoubles(solid.Field("Weights")!, volumes);
            SetDoubles(solid.Field("Centre")!, centre);
            NotProven($"joint {name} moved with solid {solid.Field("Name")!.Text}");
        }
        foreach (var (fr, length) in lengthOnly) { SetDouble(fr.Items![FLength], length); SetDouble(fr.Items[FLength2], length); }
        foreach (var (fr, length, axes) in moved)
        {
            SetDouble(fr.Items![FLength], length);
            SetDouble(fr.Items[FLength2], length);
            SetAxes(fr.Items[FAxes], axes);
            SetAxes(fr.Items[FAxes2], axes);
        }
        foreach (var (a, shape) in reshaped)
        {
            var g = a.Items!;
            if (g[ACentre].Items?.Count != 3) throw NoTemplate("an area's centre");
            for (var t = 0; t < 3; t++) SetDouble(g[ACentre].Items![t], shape.Centre[t]);
            SetDouble(g[APerimeter], shape.Perimeter);
            SetDouble(g[AArea], shape.Area);
            if (shape.Axes is { } m) { SetAxes(g[AAxes], m); SetAxes(g[AAxes2], m); }
        }
    }

    /// <summary>Column, level beam or brace, as SAP2000's own frames have it.</summary>
    static long OrientationOf(double dx, double dy, double dz)
    {
        double across = Math.Sqrt(dx * dx + dy * dy), length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        return length == 0 ? 0 : across / length < 1e-3 ? Vertical : Math.Abs(dz) / length < 1e-3 ? Level : 3;
    }

    /// <summary>The corners moved onto the plane through their mean that fits them best (least squares): its normal is the
    /// covariance matrix's eigenvector of the smallest eigenvalue.</summary>
    static double[][] OntoBestPlane(double[][] q)
    {
        var n = q.Length;
        double[] m = [q.Average(p => p[0]), q.Average(p => p[1]), q.Average(p => p[2])];
        var a = new double[3, 3];
        foreach (var p in q)
            for (var i = 0; i < 3; i++)
                for (var j = 0; j < 3; j++) a[i, j] += (p[i] - m[i]) * (p[j] - m[j]);
        // The adjugate of the covariance matrix maps any vector towards the eigenvector of the smallest eigenvalue (inverse
        // iteration without dividing by the near-zero determinant); start from the diagonals' cross product.
        var adj = new double[3, 3];
        for (var i = 0; i < 3; i++)
            for (var j = 0; j < 3; j++)
            {
                int i1 = (j + 1) % 3, i2 = (j + 2) % 3, j1 = (i + 1) % 3, j2 = (i + 2) % 3;
                adj[i, j] = a[i1, j1] * a[i2, j2] - a[i1, j2] * a[i2, j1];
            }
        double[] d1 = [q[2][0] - q[0][0], q[2][1] - q[0][1], q[2][2] - q[0][2]], d2 = [q[3 % n][0] - q[1][0], q[3 % n][1] - q[1][1], q[3 % n][2] - q[1][2]];
        double[] nv = [d1[1] * d2[2] - d1[2] * d2[1], d1[2] * d2[0] - d1[0] * d2[2], d1[0] * d2[1] - d1[1] * d2[0]];
        // A bow tie's diagonals are parallel and gave no plane, so its crossed edges were not seen (2026-12-31): its first edge does.
        if (nv[0] * nv[0] + nv[1] * nv[1] + nv[2] * nv[2] <= 1e-18 * (d1[0] * d1[0] + d1[1] * d1[1] + d1[2] * d1[2]) * (d2[0] * d2[0] + d2[1] * d2[1] + d2[2] * d2[2]))
        {
            double[] e = [q[1][0] - q[0][0], q[1][1] - q[0][1], q[1][2] - q[0][2]];
            nv = [d1[1] * e[2] - d1[2] * e[1], d1[2] * e[0] - d1[0] * e[2], d1[0] * e[1] - d1[1] * e[0]];
        }
        // Six turns are enough for a nearly flat area; a corner far off its plane (LM2's area 1086, 2026-12-23) needs more.
        for (var it = 0; it < 500; it++)
        {
            var before = nv;
            double[] x = [adj[0, 0] * nv[0] + adj[0, 1] * nv[1] + adj[0, 2] * nv[2], adj[1, 0] * nv[0] + adj[1, 1] * nv[1] + adj[1, 2] * nv[2], adj[2, 0] * nv[0] + adj[2, 1] * nv[1] + adj[2, 2] * nv[2]];
            var xl = Math.Sqrt(x[0] * x[0] + x[1] * x[1] + x[2] * x[2]);
            nv = [x[0] / xl, x[1] / xl, x[2] / xl];
            if (it >= 5 && Math.Abs(Math.Abs(nv[0] * before[0] + nv[1] * before[1] + nv[2] * before[2]) - 1) < 1e-16 && Enumerable.Range(0, 3).All(i => Math.Abs(Math.Abs(nv[i]) - Math.Abs(before[i])) < 1e-16)) break;
        }
        var len = Math.Sqrt(nv[0] * nv[0] + nv[1] * nv[1] + nv[2] * nv[2]);
        nv = [nv[0] / len, nv[1] / len, nv[2] / len];
        return q.Select(p =>
        {
            var h = (p[0] - m[0]) * nv[0] + (p[1] - m[1]) * nv[1] + (p[2] - m[2]) * nv[2];
            return new[] { p[0] - h * nv[0], p[1] - h * nv[1], p[2] - h * nv[2] };
        }).ToArray();
    }

    /// <summary>A flat area's centre, perimeter, area and (sloped) axes, as SAP2000 keeps them.</summary>
    public sealed record AreaShape(double[] Centre, double Perimeter, double Area, double[]? Axes);

    /// <summary>True when two edges of an area cross. SAP2000 26.3 does not keep such an area: it took 16 of AR1's 20 off when it saved the file
    /// (every flat one), and gave the other four sizes that are not theirs (2026-12-23).</summary>
    public static bool EdgesCross(double[][] corners)
    {
        var n = corners.Length;
        if (n < 4) return false;
        var q = OntoBestPlane(corners);
        static double[] Sub(double[] a, double[] b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
        static double[] Cross(double[] a, double[] b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
        static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        double[] up = [0, 0, 0];
        for (var i = 1; i < n - 1; i++) if (Cross(Sub(q[i], q[0]), Sub(q[i + 1], q[0])) is var c && Dot(c, c) > Dot(up, up)) up = c;
        var small = 1e-9 * Dot(up, up);
        double Side(double[] a, double[] b, double[] p) => Dot(Cross(Sub(b, a), Sub(p, a)), up) is var s && Math.Abs(s) > small ? s : 0;
        for (var i = 0; i < n; i++)
            for (var j = i + 2; j < n; j++)
            {
                if (i == 0 && j == n - 1) continue;
                var (a, b, c, d) = (q[i], q[i + 1], q[j], q[(j + 1) % n]);
                if (Side(a, b, c) * Side(a, b, d) < 0 && Side(c, d, a) * Side(c, d, b) < 0) return true;
            }
        return false;
    }

    /// <summary>Works out a flat area's shape from its corners: the area and centre from the triangles fanned from the
    /// first corner, the perimeter from its sides, and axis 3 along (P1 - P0) x (P2 - P0) (see below for an inward corner), axis 1 = Z x 3 and axis 2 = 3 x 1
    /// (both scaled by the reciprocal of their length). A warped area's size and centre are taken on its least-squares plane.
    /// On every area of Model-B and the pile model these agree with SAP2000's to the 15th-16th significant digit
    /// (2026-12-05; Ahmed 2026-12-04: a 16th or 17th digit difference counts as written). Null for a nearly-but-not-exactly
    /// level area, whose axes are not matched.</summary>
    public static AreaShape? AreaGeometry(double[][] q)
    {
        static double[] Sub(double[] a, double[] b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
        static double[] Cross(double[] a, double[] b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
        static double Len(double[] v) => Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
        var n = q.Length;
        if (n < 3) return null;
        var normal = Cross(Sub(q[1], q[0]), Sub(q[2], q[0]));
        // The plane is that of the first three corners, unless the area turns inwards at its second corner, where they face the other way: then
        // it is that of the last corner and the first two (85 areas of AR1 and AR2, 2026-12-23: level, sloped, upright and warped).
        double[] whole = [0, 0, 0];
        for (var k = 1; k < n - 1; k++) { var c = Cross(Sub(q[k], q[0]), Sub(q[k + 1], q[0])); whole = [whole[0] + c[0], whole[1] + c[1], whole[2] + c[2]]; }
        if (n > 3 && (Len(normal) == 0 || normal[0] * whole[0] + normal[1] * whole[1] + normal[2] * whole[2] < 0)) normal = Cross(Sub(q[1], q[0]), Sub(q[n - 1], q[0]));
        var nl = Len(normal);
        var warped = false;
        for (var k = 2; k < n; k++)
        {
            var d = Sub(q[k], q[0]);
            if (Math.Abs(normal[0] * d[0] + normal[1] * d[1] + normal[2] * d[2]) / nl > 1e-9) warped = true;
        }
        // A warped area's size and centre are those of its corners projected onto their least-squares plane, and so is
        // its perimeter (Model-B's 24 warped areas, to the 16th digit, 2026-12-05); its axes come from the corners as they are.
        var flatCorners = warped ? OntoBestPlane(q) : q;
        double area = 0, cx = 0, cy = 0, cz = 0, perimeter = 0;
        for (var k = 1; k < n - 1; k++)
        {
            var (p0, p1, p2) = (flatCorners[0], flatCorners[k], flatCorners[k + 1]);
            var c = Cross(Sub(p1, p0), Sub(p2, p0));
            // A triangle turned against the area's own normal counts negative (a notched area: D09 area 4953).
            var t = Len(c) / 2 * (c[0] * normal[0] + c[1] * normal[1] + c[2] * normal[2] < 0 ? -1 : 1);
            area += t;
            cx += t * ((p0[0] + p1[0] + p2[0]) / 3);
            cy += t * ((p0[1] + p1[1] + p2[1]) / 3);
            cz += t * ((p0[2] + p1[2] + p2[2]) / 3);
        }
        for (var k = 0; k < n; k++) perimeter += Len(Sub(flatCorners[(k + 1) % n], flatCorners[k]));
        double[] a3 = [normal[0] / nl, normal[1] / nl, normal[2] / nl];
        double[]? axes = null;
        var flat = Math.Sqrt(a3[0] * a3[0] + a3[1] * a3[1]) < 1e-3;
        // Nearly level but not exactly: SAP2000's tiny axis terms there match only to the 15th digit (pile model); a level
        // area facing down takes axis 1 from Y x 3 as one facing up does (Ahmed 2026-12-05: no refusals).
        {
            // A level area keeps axis 1 from Y x 3.
            var a1 = Cross(flat ? [0, 1.0, 0] : [0, 0, 1.0], a3);
            var r1 = 1 / Len(a1);
            a1 = [a1[0] * r1, a1[1] * r1, a1[2] * r1];
            var a2 = Cross(a3, a1);
            var r2 = 1 / Len(a2);
            a2 = [a2[0] * r2, a2[1] * r2, a2[2] * r2];
            axes = [a1[0], a2[0], a3[0], a1[1], a2[1], a3[1], a1[2], a2[2], a3[2]];
        }
        return new AreaShape([cx / area, cy / area, cz / area], perimeter, area, axes);
    }

    /// <summary>Makes a joint a special one, which SAP2000 keeps when nothing is joined to it, or an ordinary one: the field the SpecialJt
    /// column is read from (-1 = Yes, sap-vars v081). No save shows it changed on a joint that was there.</summary>
    public void SetSpecialJoint(string name, bool special)
    {
        Unlocked();
        Find(List("Points"), JName, name, "joint", "S_POINTOBJECTS", 3).Items![16].Number = special ? -1 : 0;
        // Made one: SAP2000 kept it (NPQ2). Made none again: its own record (NPQ8 L1-loads-19, 2026-12-31).
    }

    /// <summary>Gives a joint its place in the coordinate system it is defined in, as "JOINT COORDINATES" says it (C2b, 2026-12-23: J-CS1 in
    /// CSYS1 and J-CYL in CSYS2 at R 6, T 45): the system's place, the three numbers and whether they are X, Y, Z (1) or R, T, Z (2).
    /// Its place in GLOBAL is the one it already has.</summary>
    public void SetJointSystem(string name, string system, bool cylindrical, double a, double b, double c)
    {
        Unlocked();
        var f = Find(List("Points"), JName, name, "joint", "S_POINTOBJECTS", 3).Items!;
        var at = List("CoordSystems").FindIndex(s => s.Field("Name")?.Text.Equals(system, StringComparison.OrdinalIgnoreCase) == true) + 1;
        if (at == 0) throw new InvalidDataException($"The model has no coordinate system {system}.");
        f[JSystem].Number = at;
        f[JRound].Number = cylindrical ? 2 : 1;
        SetDouble(f[JX4], a);
        SetDouble(f[JY4], b);
        SetDouble(f[JZ4], c);
    }

    /// <summary>A place in GLOBAL as a joint's own system says it.</summary>
    (double A, double B, double C) InSystem(long system, bool cylindrical, double x, double y, double z)
    {
        if (system > 1)
        {
            var s = Item(List("CoordSystems"), (int)system, "coordinate system");
            var m = (s.Items![29].Items ?? throw Refused("a coordinate system with no turn matrix")).Select(v => v.Double).ToArray();
            var (dx, dy, dz) = (x - s.Field("X")!.Double, y - s.Field("Y")!.Double, z - s.Field("Z")!.Double);
            (x, y, z) = (m[0] * dx + m[3] * dy + m[6] * dz, m[1] * dx + m[4] * dy + m[7] * dz, m[2] * dx + m[5] * dy + m[8] * dz);
        }
        if (!cylindrical) return (x, y, z);
        var (r, t) = Polar(x, y);
        return (r, t, z);
    }

    void SetPlace(List<Value> f, double x, double y, double z)
    {
        foreach (var (i, v) in new[] { (JX, x), (JY, y), (JZ, z), (JX2, x), (JY2, y), (JZ2, z), (JX3, x), (JY3, y), (JZ3, z) })
            SetDouble(f[i], v);
        // A joint defined in another system moves in it (C2b).
        var own = InSystem(f[JSystem].Number, f[JRound].Number == 2, x, y, z);
        SetDouble(f[JX4], own.A);
        SetDouble(f[JY4], own.B);
        SetDouble(f[JZ4], own.C);
        var (r, theta) = Polar(x, y);
        SetDouble(f[JR], r);
        SetDouble(f[JTheta], theta);
    }

    /// <summary>A joint's plan radius and its angle from X in degrees, 0 to 360, as SAP2000 keeps them (every joint of the
    /// series matches to the bit; Model-B keeps 270 for a joint on -Y, 2026-12-05). The angle can be 1 ulp off SAP2000's on a
    /// machine whose atan2 rounds differently: Linux's differs on about 1 joint in 8 of the pile model.</summary>
    public static (double R, double Theta) Polar(double x, double y)
    {
        var t = Math.Atan2(y, x);
        return (Math.Sqrt(x * x + y * y), (t < 0 ? t + 2 * Math.PI : t) * 180 / Math.PI);
    }

    // ---------------------------------------------------------------- frames

    /// <summary>The hinge assignment of a new frame: a copy of the last one with no hinges, or of the last one with its hinges taken off. A frame
    /// drawn after one that has hinges took a copy of them (K1 of refusals-sap, 2027-01-01).</summary>
    Value NoHingesFrom(List<Value> hinges)
    {
        static bool Bare(Value h) => h.Field("Hinges")?.Items is not { Count: > 0 };
        var hinge = Clone(hinges.LastOrDefault(Bare) ?? (hinges.Count > 0 ? hinges[^1] : null) ?? ShapesHinges().LastOrDefault() ?? throw NoTemplate("a frame hinge assignment"));
        if (Bare(hinge)) return hinge;
        hinge.Field("Generated")!.Number = 0;
        SetList(hinge.Field("Hinges")!, []);
        if (hinge.Field("Results") is { } results) SetList(results, []);
        return hinge;
    }

    /// <summary>Adds a level beam or a column between two joints that have objects connected, with a frame section by
    /// name, as SAP2000's FrameObj.AddByPoint does (the series added frame 43 from joint 12 to 24 with BM300x500): the next
    /// number name, the output stations, length and axes of its kind, a hinge assignment record, and both joints'
    /// connected objects. A sloping frame is refused: its axes were not in the series.</summary>
    /// <returns>The frame's name.</returns>
    public string AddFrame(string jointI, string jointJ, string section, string? name = null)
    {
        Unlocked();
        var points = List("Points");
        var frames = List("Frames", create: true);
        var i = Find(points, JName, jointI, "joint", "S_POINTOBJECTS", 3);
        var j = Find(points, JName, jointJ, "joint", "S_POINTOBJECTS", 3);
        if (i == j) throw Refused("a frame from a joint to itself");
        // A joint with nothing connected yet (added on its own, field 16 -1) takes the frame too: Model-B keeps 6,992
        // connected joints with -1 there, so the field stays as it is, and its connected lists start (2026-12-05).
        var sectionPlace = SectionPlace(section);
        name ??= NextNumber(frames, FName);
        Unique(frames, FName, name, "frame");
        var (fi, fj) = (i.Items!, j.Items!);
        double xi = fi[JX].Double, yi = fi[JY].Double, zi = fi[JZ].Double, xj = fj[JX].Double, yj = fj[JY].Double, zj = fj[JZ].Double;
        double dx = xj - xi, dy = yj - yi, dz = zj - zi;
        // Field 51 on SAP2000's own frames (pile model and Model-B, 2026-12-05): 1 for every column, drawn up or down and
        // the 463 pile columns less than 1e-3 off plumb, 2 for level beams and the 66 sloping pile frames. A brace is
        // kept as the pile model keeps its sloping frames; its axes come from FrameAxes, exact on all 3,253 frames.
        var lengthFirst = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        // SAP2000's own brace (Model-B N03, 2026-12-05: 4 across, 3 up) is type 3 with 3 output stations, none by spacing.
        var brace = Math.Sqrt(dx * dx + dy * dy) / lengthFirst >= 1e-3 && Math.Abs(dz) / lengthFirst >= 1e-3;
        var kind = Math.Sqrt(dx * dx + dy * dy) / lengthFirst < 1e-3 ? Vertical : Level;
        // A frame with none of the three references after its lengths set, as a new frame has them (the real pile model's
        // last beam has a 1 there, its new beam 0).
        bool Fits(Value f) => f.Items![FOrientation].Number == kind && Any(f);
        bool Whole(Value f) => Is(f, "S_LINEOBJECTS", 4) && f.Items![FAxes].Items?.Count == 9;
        bool Any(Value f) => Whole(f) && f.Items![FRef].Number == 0 && f.Items[FRef + 1].Number == 0 && f.Items[FRef + 2].Number == 0;
        // A new frame has no end offsets, no releases and field 39 1 (Model-B N02, N04: the last column there had offsets,
        // releases and 0), so a frame without them is taken when the model has one.
        bool Plain(Value f) => f.Items![FOptions] is { Kind: Kind.Raw } o && o.Bytes.All(b => b == 0) && f.Items[39].Number == 1
            && (f.Items[FReleases].Items ?? []).All(r => r.Items is not null || r.Number == 0);
        var template = frames.LastOrDefault(f => Fits(f) && Plain(f)) ?? frames.LastOrDefault(Fits)
            ?? Shapes("Frames").LastOrDefault(f => Fits(f) && Plain(f)) ?? Shapes("Frames").LastOrDefault(Fits)
            // One of its kind with references of its own, which the copy does not take (s5.sdb, every beam of it, 2027-01-01).
            ?? frames.LastOrDefault(f => Whole(f) && f.Items![FOrientation].Number == kind);
        // The first beam of a model of columns alone, or the first column of one of beams, is a copy of a frame of the other kind with what
        // its own kind has (the 0.5.2 test on s5.sdb, 2027-01-01): the kind, and the output stations below.
        var other = template is null;
        template ??= frames.LastOrDefault(f => Any(f) && Plain(f)) ?? frames.LastOrDefault(Any) ?? throw NoTemplate(kind == Level ? "a level frame" : "a column");
        var hinges = HingeList();
        if (hinges.Count != frames.Count) throw NoTemplate("a hinge assignment for every frame");

        var length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        var frame = Fresh(template);
        if (frame.Field("RebarRatio")?.Items is not null) SetCreepRatio(frame, null); // the other frame's own
        var f = frame.Items!;
        SetText(f[FName], name);
        f[FJointI].Number = points.IndexOf(i) + 1;
        f[FJointJ].Number = points.IndexOf(j) + 1;
        f[FSection].Number = sectionPlace;
        for (var at = FRef; at < FRef + 3; at++) f[at].Number = 0;
        f[FMeshed].Number = 2;
        f[FAnalysed].Number = 0;
        f[FMesh].Number = 0;
        f[FMesh2].Number = 0;
        f[FMesh3].Number = 0;
        // A model with concrete design overwrites keeps one per frame (field 53 its 1-based place, 0 for none); SAP2000
        // adds none for a new frame and puts 1 in the design procedure field 52 (the real pile model, B01), where a frame
        // with its overwrite, or any frame of a model with none, has 2 (From Material). A 2 there sends SAP2000 to an overwrite that is not there ("an indexing error in the Concrete Design
        // Overwrites was detected and corrected", on opening the Engine's pile file, 2026-12-04).
        // But in Model-B (N01-N04, 2026-12-05) a new frame of a section that other frames design as concrete (52 = 2) gets
        // its own overwrite at the end of the list: its frame place, its section place, then SAP2000 26.3's own defaults
        // (NewConcreteOverwrite, the same in all four saves; the 20.0 records there keep other values).
        var concreteList = Nested(root, "ConcreteOverwrites");
        Value? newOverwrite = null;
        // The pile model, where every frame has an overwrite, got none for its new beam (B01); Model-B, where 166 of 418
        // have one, got one in each of N01-N04. That count is the line taken between them.
        if (concreteList is { Items: { Count: > 0 } overwrites } && overwrites.Count < frames.Count
            && frames.Any(x => x.Items![FSection].Number == sectionPlace && x.Items[FOverwrite].Number == 2 && x.Items[FMesh].Number > 0)
            && overwrites[^1].Items is [{ Kind: Kind.Raw } last, ..] && last.Bytes.Length == NewConcreteOverwrite.Length)
        {
            newOverwrite = Clone(overwrites[^1]);
            var b = (byte[])NewConcreteOverwrite.Clone();
            BinaryPrimitives.WriteInt32LittleEndian(b, frames.Count + 1);
            BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), sectionPlace);
            newOverwrite.Items![0].Bytes = b;
            f[FOverwrite].Number = 2;
            f[FMesh].Number = overwrites.Count + 1;
        }
        else if (concreteList is { Items: not null }) f[FOverwrite].Number = 1;
        // A copied frame of no section says No Design; SAP2000 puts From Material back for one with a section (J1 of refusals-sap, 2027-01-01).
        else if (sectionPlace > 0 && f[FOverwrite].Number == 9) f[FOverwrite].Number = frames.FirstOrDefault(x => x.Items![FSection].Number == sectionPlace && x.Items[FOverwrite].Number is 1 or 2)?.Items![FOverwrite].Number ?? 2;
        NewObject(frame, FFlags, FFlags2);
        SetDouble(f[FLength], length);
        SetDouble(f[FLength2], length);
        // FrameAxes is exact on every frame of the pile model and Model-B; LevelAxes came out 1 ulp off on N01's diagonal.
        var axes = FrameAxes(dx, dy, dz);
        SetAxes(f[FAxes], axes);
        SetAxes(f[FAxes2], axes);
        // No end offsets, no releases, field 39 1, whatever the template had (Model-B N02, N04).
        if (f[FOptions] is { Kind: Kind.Raw } options) options.Bytes = new byte[options.Bytes.Length];
        foreach (var r in f[FReleases].Items ?? []) if (r.Items is null && r.Kind is Kind.Int32 or Kind.Int16 or Kind.Byte or Kind.Int64) r.Number = 0;
        f[39].Number = 1;
        // A new frame's cardinal point is 10 (centroid), with no insertion record: a template with its cardinal point set
        // (P01's CPM-Roof beams at 8, top centre) gave a copy 8 and no record, and setting its insertion point was then
        // refused (replicate_objects, every-command test 2026-12-06). SetFrameInsertionPoint adds the record.
        f[FCardinal].Number = 10;
        if (other)
        {
            // The series' beams have at least 2 stations and one every 0.5 m, its columns 3 and no spacing.
            f[FOrientation].Number = kind;
            f[FUseMaxSpacing].Number = kind == Level ? 1 : 0;
            f[FMinStations].Number = kind == Level ? 2 : 3;
            if (kind == Level) SetDouble(f[FMaxSpacing], UnitsNow is >= 1 and <= 4 ? 24 * Inch() : 0.5 * Math.Round(Inch() / 0.0254, 9));
            NotProven($"frame {name}, the model's first {(kind == Level ? "that is not a column" : "column")}");
        }
        if (brace)
        {
            f[FOrientation].Number = 3;
            f[FUseMaxSpacing].Number = 0;
            f[FMinStations].Number = 3;
        }
        if (f[FUseMaxSpacing].Number == 0) f[FStations].Number = f[FMinStations].Number;
        else
        {
            // The series: 6 m beams 14 stations, the 8.49 m beam 19, at 0.5 m.
            // Rounded, not raised (Model-B N01: 126.15 m at 0.5 m has 254).
            var stations = (long)Math.Round(length / f[FMaxSpacing].Double) + 2;
            f[FStations].Number = Math.Max(stations, f[FMinStations].Number);
        }
        frames.Add(frame);
        Recount("Frames");
        if (newOverwrite is not null) { concreteList!.Items!.Add(newOverwrite); Count(concreteList); }
        // A new frame's hinge assignment: a copy of the others' in a model never analysed (series 1), but blank (every
        // raw block 0, the overwrites kept) in a model analysed before (series 2, A02, and the real pile model, B01).
        var hinge = NoHingesFrom(hinges);
        if (AnalysedBefore) ZeroRaw(hinge);
        hinges.Add(hinge);
        Count(Hinges());
        Connect(i, FrameObject, frames.Count);
        Connect(j, FrameObject, frames.Count);
        // Both ends' display flags come on with it (Model-B N01: joint 76 had them off).
        NewObject(i, JFlags, JFlags2);
        NewObject(j, JFlags, JFlags2);
        return name;
    }

    /// <summary>A frame's output stations, where the .sdb's reader finds them: a largest spacing, or a smallest number.</summary>
    public void SetOutputStations(string frame, double? spacing, long least, bool atElements, bool atLoads)
    {
        Unlocked();
        var record = Find(List("Frames"), FName, frame, "frame", "S_LINEOBJECTS", 4);
        var f = record.Items!;
        f[FUseMaxSpacing].Number = spacing is null ? 0 : 1;
        if (spacing is { } s) SetDouble(f[FMaxSpacing], s); else if (least > 0) f[FMinStations].Number = least;
        f[FStations].Number = spacing is null ? f[FMinStations].Number : 3;
        var flags = record.Items![17];
        flags.Bytes = (byte[])flags.Bytes.Clone();
        (flags.Bytes[0], flags.Bytes[1]) = ((byte)(atElements ? 0 : 1), (byte)(atLoads ? 0 : 1));
    }

    /// <summary>Reverses a frame's direction, as EditFrame.ChangeConnectivity(frame, J, I) does (Model-B N08, frame 41,
    /// 2026-12-05): its two joints swap and both axes tables are worked again from J to I; nothing else changes.</summary>
    public void ReverseFrame(string frame)
    {
        Unlocked();
        var points = List("Points");
        var f = Find(List("Frames"), FName, frame, "frame", "S_LINEOBJECTS", 4).Items!;
        (f[FJointI].Number, f[FJointJ].Number) = (f[FJointJ].Number, f[FJointI].Number);
        var (i, j) = (Item(points, (int)f[FJointI].Number, "joint").Items!, Item(points, (int)f[FJointJ].Number, "joint").Items!);
        var axes = FrameAxes(j[JX].Double - i[JX].Double, j[JY].Double - i[JY].Double, j[JZ].Double - i[JZ].Double);
        SetAxes(f[FAxes], axes);
        SetAxes(f[FAxes2], axes);
    }

    /// <summary>Puts a frame on other joints: its two joints, the frames each joint lists, its lengths and its axes, as a new frame has them;
    /// everything else of it stays. No save shows it (Ahmed 2026-12-23: try what has no save).</summary>
    public void SetFrameJoints(string frame, string jointI, string jointJ)
    {
        Unlocked();
        var (points, frames) = (List("Points"), List("Frames"));
        var record = Find(frames, FName, frame, "frame", "S_LINEOBJECTS", 4);
        var f = record.Items!;
        var (i, j) = (Find(points, JName, jointI, "joint", "S_POINTOBJECTS", 3), Find(points, JName, jointJ, "joint", "S_POINTOBJECTS", 3));
        if (i == j) throw Refused($"frame {frame} from a joint to itself");
        var place = frames.IndexOf(record) + 1;
        foreach (var at in new[] { FJointI, FJointJ }) Disconnect(Item(points, (int)f[at].Number, "joint"), FrameObject, place);
        (f[FJointI].Number, f[FJointJ].Number) = (points.IndexOf(i) + 1, points.IndexOf(j) + 1);
        Connect(i, FrameObject, place);
        Connect(j, FrameObject, place);
        double dx = j.Items![JX].Double - i.Items![JX].Double, dy = j.Items[JY].Double - i.Items[JY].Double, dz = j.Items[JZ].Double - i.Items[JZ].Double;
        var length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        SetDouble(f[FLength], length);
        SetDouble(f[FLength2], length);
        var axes = f[FAngle].Bytes.Any(b => b != 0) ? AxesAtPlaces("Frame", record, PlacesOf("Frame", record)) : FrameAxes(dx, dy, dz);
        SetAxes(f[FAxes], axes);
        SetAxes(f[FAxes2], axes);
    }

    /// <summary>Reverses an area's joints, as SAP2000 does it by AreaObj.Delete then AddByPoint with the joints in reverse
    /// order (Model-B N09, 2026-12-05): the area goes to the end of the list under the same name and section, and its
    /// corners stay even when it was all they had.</summary>
    /// <param name="corners">The new corner order, when the Engine gives one (its own start corner); else the old order reversed.</param>
    public void ReverseArea(string name, IReadOnlyList<string>? corners = null)
    {
        Unlocked();
        var points = List("Points");
        var areas = List("Areas");
        var record = Find(areas, AName, name, "area", "S_AREAOBJECTS", 8);
        var a = record.Items!;
        var joints = (a[AJoints].Items ?? throw NoTemplate("an area's joints")).Select(j => Item(points, (int)j.Number, "joint").Items![JName].Text!).ToList();
        // Other corners than its own: the area is taken off and put back on them in the same way, with what SAP2000 keeps (NPQ8 L2, 2026-12-31).
        var order = corners?.ToList() ?? Enumerable.Reverse(joints).ToList();
        var section = Item(List("ShellSections"), (int)a[ASection].Number, "area section").Field("Name")!.Text!;
        // Its uniform loads and assigns stay with it (the Engine keeps them; pile area 62), moved to its new place at the end.
        var kept = AreaKept(record, areas.IndexOf(record) + 1);
        if (root.Field("AreaPressureLoads")?.Items?.Exists(l => l.Field("Area")?.Number == areas.IndexOf(record) + 1) == true) NotProven($"area {name} turned over with a surface pressure, which stays on the same face");
        // So do its local axes when they are turned or advanced, on other joints (C2d A-AX, moved on new joints, 2026-12-23) and when it is
        // only turned over: the angle of an area reversed was gone and the save refused (the 0.5.2 test on s5.sdb, 2027-01-01).
        var moved = corners is not null && corners.Except(joints).Any();
        var (angle, axes) = (BitConverter.ToDouble(a[AAngle].Bytes, 0), AdvancedRow("Area", record, PointName));
        // Each edge keeps its releases: the edge between the same two joints, or the same edge when it goes to other joints.
        List<Value>? edges = null;
        if (a[AEdgeReleases].Items is { } had && had.Count == joints.Count && had.Any(NotZero))
        {
            var (n, m) = (joints.Count, order.Count);
            // With a corner fewer or more, an edge between two joints that had none takes the one of its own number.
            int Was(int k) => !moved && Enumerable.Range(0, n).FirstOrDefault(e => new[] { joints[e], joints[(e + 1) % n] }.ToHashSet().SetEquals([order[k], order[(k + 1) % m]]), -1) is >= 0 and var same ? same : Math.Min(k, n - 1);
            edges = [.. Enumerable.Range(0, m).Select(k => Clone(had[Was(k)]))];
        }
        DeleteArea(name, keepJoints: true);
        AddArea(order, section, name, record);
        areas = List("Areas"); // taking the only area off takes the list with it
        if (edges is not null) areas[^1].Items![AEdgeReleases].Items = edges;
        if (angle != 0 || axes is not null) SetLocalAxes("Area", name, angle, axes);
        kept(areas[^1], areas.Count);
        PerCorner(areas[^1], order.Count);
    }

    /// <summary>The lists of an area with an entry a corner have as many as it has corners (NPQ8 L2, 2026-12-31: a four-cornered area put on three joints).</summary>
    static void PerCorner(Value area, int corners)
    {
        foreach (var at in new[] { 14, 23, 25, AEdgeReleases })
            if (area.Items![at] is { Items: { Count: >= 3 } each } list && each.Count != corners)
                SetList(list, [.. Enumerable.Range(0, corners).Select(k => k < each.Count ? each[k] : Clone(each[^1]))]);
    }

    /// <summary>The concrete design overwrite SAP2000 26.3 adds for a new frame (Model-B N01-N04, 2026-12-05), after its
    /// frame place and section place (bytes 0-7, set by <see cref="AddFrame"/>).</summary>
    static readonly byte[] NewConcreteOverwrite = Convert.FromHexString("A30100000100000001000000010000000100000001000000000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F020000000200000002000000000000000000F03F000000000000E03F000000000000E03F000000000000F03F000000000000F03FA8C64B378941A03F0000000000000000000000000000000000000000000000000000000000000000000000000000F03F000000000000F03F000000000000F03F000000000000F03F333333333333EB3F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03FCDCCCCCCCCCCEC3F010000009A9999999999D93F333333333333D33F040000000400000002000000010F000000000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000010A0000000100000002000000030000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000A60A462575029A3F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F00000000000020400000000000002040000000000000F03F000000000000F03F333333333333D33F333333333333D33F5C8FC2F5285CF33F00000000000000000000000000000000000000000000F03F000000000000F03F000000000000F03F000000000000F03F00000000000020400000000000002040000000000000F03F000000000000F03F333333333333D33F333333333333D33F333333333333D33F00000000000000000000000000000000000000000000000000000000333333333333E33F9A9999999999E93F010000001FA2D11DC4CE843F0000000000003C400100000002000000000000000000000000000000A60A462575029A3F010000000000000000000000");

    /// <summary>A level frame's axes as SAP2000 keeps them: rows X, Y, Z of axes 1 (along), 2 (up) and 3 = 1 x 2, worked
    /// in the order that gives SAP2000's -0 (along X the series has 1, -0, 0, 0, 0, -1, 0, 1, 0).</summary>
    public static double[] LevelAxes(double cx, double cy)
    {
        // Axis 3 = axis 1 x Z, then axis 2 = axis 3 x axis 1.
        double ax = cy * 1 - 0 * 0, ay = 0 * 0 - cx * 1, az = cx * 0 - cy * 0;
        double bx = ay * 0 - az * cy, by = az * cx - ax * 0, bz = ax * cy - ay * cx;
        // Axis 2 is made a unit vector (the series' diagonal beam has 1 where the cross product gives 1.0000000000000002).
        var nb = Math.Sqrt(bx * bx + by * by + bz * bz);
        bx /= nb; by /= nb; bz /= nb;
        return [cx, bx, ax, cy, by, ay, 0, bz, az];
    }

    static void SetAxes(Value table, double[] m)
    {
        if (table.Items?.Count != 9) throw NoTemplate("a frame's local axes");
        for (var k = 0; k < 9; k++) SetDouble(table.Items[k], m[k]);
    }

    /// <summary>Gives a frame another frame section, by name: the one field the series changed (frame 43 to BM300x600).</summary>
    public void SetFrameSection(string frame, string section)
    {
        Unlocked();
        var record = Find(List("Frames"), FName, frame, "frame", "S_LINEOBJECTS", 4);
        // SAP2000's None (P1 2026-12-14, frame 1011 beside P01): place 0, the design procedure 9 (No Design) and field 53 0.
        if (section.Equals("None", StringComparison.OrdinalIgnoreCase))
        {
            record.Items![FSection].Number = 0;
            record.Items[52].Number = 9;
            record.Items[53].Number = 0;
            return;
        }
        var place = SectionPlace(section);
        // An auto select list (Z6a and Z6b B1, AUTO1 of I1 to I5, 2026-12-23): the list's place is in the first bytes of field 9 and the
        // frame's section is the list's Median, also where the list starts from another; any other section clears field 9.
        var list = List("FrameSections")[(int)place - 1];
        if (record.Items![9] is { Kind: Kind.Double } nine)
        {
            var auto = list.Field("Shape")!.Number == 12;
            SetDouble(nine, BitConverter.Int64BitsToDouble(auto ? place : 0));
            if (auto) place = MedianOf((int)place) + 1;
        }
        else if (list.Field("Shape")!.Number == 12) throw NoTemplate("a frame's auto select list");
        record.Items![FSection].Number = place;
        // The design section of its design overwrite is the frame's own while SAP2000 chooses it: the same in every record of 38 files
        // SAP2000 26.3 saved (2026-12-31).
        if (SapDesign.Kinds.FirstOrDefault(k => k.Overwrites.Length > 0 && OverwriteShape(k.Kind).Procedure == record.Items[FOverwrite].Number) is { Kind: not null } kind
            && Nested(root, kind.Overwrites)?.Items is { } own && (int)record.Items[FMesh].Number is > 0 and var at && at <= own.Count && OverwriteBlocks(own[at - 1]) is { } blocks
            && blocks.Frame == List("Frames").IndexOf(record) + 1 && (blocks.Frame, own[at - 1].Items![blocks.At[0]], OverwriteShape(kind.Kind).Section) is var design && OverwriteSection(design) > 0)
            OverwriteSection(design, (int)place);
    }

    /// <summary>The place, from 0, of the section an auto select list starts at when nothing else is chosen: the middle one by
    /// area (<paramref name="list"/>: the list's own place, from 1).</summary>
    int MedianOf(int list)
    {
        var sections = List("FrameSections");
        var listed = (root.Field("AutoSelectLists")?.Items ?? []).Where(x => x.Field("AutoSection")!.Number == list).Select(x => (int)x.Field("Section")!.Number - 1).ToList();
        if (listed.Count == 0) throw Refused($"auto select list {sections[list - 1].Field("Name")?.Text}, which has no sections");
        if (listed.Count % 2 == 0) NotProven($"the Median section of auto select list {sections[list - 1].Field("Name")?.Text}, which has an even number of sections");
        return listed.OrderBy(k => sections[k].Field("Area")!.Double).ElementAt((listed.Count - 1) / 2);
    }

    /// <summary>Adds an auto select list, or gives an existing one other sections or another starting section, as SAP2000 26.3 saved
    /// AUTO1 in Z6a (Median) and Z6b (Overwrite... to I5) (SAPSAVES26, Ahmed's PC 2026-12-23): the Median section's own record under
    /// the list's name with shape 12; the last four bytes of field 56 hold the starting section's place (from 1), and field 57 is
    /// 256 for Median and 257 for a section chosen; one AUTOARRAY entry for each section.</summary>
    public void SetAutoSelect(string name, IReadOnlyList<string> sectionsOf, string? start = null, long? color = null)
    {
        Unlocked();
        var sections = List("FrameSections");
        if (sectionsOf.Count == 0) throw Refused($"auto select list {name} with no sections");
        var places = sectionsOf.Select(n => sections.FindIndex(s => s.Field("Name")?.Text == n) is >= 0 and var k ? k : throw new InvalidDataException($"The model has no frame section {n}.")).ToList();
        if (sectionsOf.FirstOrDefault(n => sections[places[sectionsOf.ToList().IndexOf(n)]].Field("Shape")!.Number == 12) is { } nested) throw Refused($"auto select list {name} holding the list {nested}");
        if (start is not null && !sectionsOf.Contains(start)) throw Refused($"auto select list {name} starting from {start}, which is not in it");
        if (Model.Layouts.Of("AUTOARRAY", 1, ProvenVersion) is null || root.Field("AutoSelectLists") is not { } lists) throw NoTemplate("an auto select list");
        var median = places.OrderBy(k => sections[k].Field("Area")!.Double).ElementAt((places.Count - 1) / 2);
        if (start is null && places.Count % 2 == 0) NotProven($"the Median section of auto select list {name}, which has an even number of sections");
        var section = Clone(sections[median]);
        var f = section.Items!;
        if (!Is(section, "SECTIONARRAY", 7) || f[56] is not { Kind: Kind.Double } first || f[57].Items is not null) throw NoTemplate("a frame section record of the shape SAP2000 26.3 saved");
        SetText(section.Field("Name")!, name);
        SetText(f[1], "");
        foreach (var k in new[] { "Notes", "LibraryFile", "FileSection" }) SetText(section.Field(k)!, "");
        section.Field("Shape")!.Number = 12;
        SetDouble(first, BitConverter.Int64BitsToDouble((long)((start is null ? median : places[sectionsOf.ToList().IndexOf(start)]) + 1) << 32));
        f[57].Number = start is null ? 256 : 257;
        foreach (var m in section.Field("Modifiers")?.Items ?? []) if (m.Kind == Kind.Double) SetDouble(m, 1);
        var at = sections.FindIndex(s => s.Field("Name")?.Text == name);
        if (at >= 0 && sections[at].Field("Shape")!.Number != 12) throw Refused($"frame section {name} turned into an auto select list");
        section.Field("Color")!.Number = color ?? (at >= 0 ? sections[at] : section).Field("Color")!.Number;
        if (at >= 0) sections[at] = section; else { at = sections.Count; sections.Add(section); }
        Recount("FrameSections");
        lists.Items ??= [];
        lists.Items.RemoveAll(x => x.Field("AutoSection")!.Number == at + 1);
        foreach (var k in places)
        {
            var entry = Blank("AUTOARRAY", 1);
            entry.Field("AutoSection")!.Number = at + 1;
            entry.Field("Section")!.Number = k + 1;
            lists.Items.Add(entry);
        }
        lists.Rows = lists.Items.Count;
        Recount("AutoSelectLists");
    }

    /// <summary>A part of a nonprismatic section: the sections at its two ends, its length type (1 Variable, 2 Absolute), its length and how EI33 and EI22 vary (1 Linear, 2 Parabolic, 3 Cubic).</summary>
    public sealed record NonprismaticPart(string Start, string End, long LengthType, double Length, long EI33, long EI22);

    /// <summary>Adds a nonprismatic section, or gives an existing one other parts, as SAP2000 26.3 saved NPA in B-sets-5 (PropFrame.SetNonPrismatic, 2026-12-31): a frame section of shape 14 with no
    /// material and SAP2000's usual 0.5 by 0.3 m rectangle in its sizes, and one record a part. SAP2000 opened one the
    /// Engine wrote with an absolute length and a parabolic and a cubic stiffness, and exported it the same (WD, 2026-12-31).</summary>
    public void SetNonprismatic(string name, IReadOnlyList<NonprismaticPart> parts, long? color = null, string notes = "")
    {
        Unlocked();
        var sections = List("FrameSections");
        var held = root.Field("NonprismaticSegments") ?? throw NoTemplate("a nonprismatic section's parts");
        int At(string n) => sections.FindIndex(s => s.Field("Name")?.Text == n) is >= 0 and var k ? k : throw new InvalidDataException($"The model has no frame section {n}.");
        foreach (var n in parts.SelectMany(p => new[] { p.Start, p.End }))
            if (sections[At(n)].Field("Shape")!.Number is 12 or SdbModel.NonprismaticShape) throw Refused($"nonprismatic section {name} holding {n}, an auto select list or a nonprismatic section");
        var at = sections.FindIndex(s => s.Field("Name")?.Text == name);
        if (at >= 0 && sections[at].Field("Shape")!.Number != SdbModel.NonprismaticShape) throw Refused($"frame section {name} turned into a nonprismatic section");
        if (at < 0)
        {
            var section = Clone(sections.Find(s => Is(s, "SECTIONARRAY", 7) && s.Field("Shape")!.Number == 8) ?? throw NoTemplate("a rectangular section to start a nonprismatic one from"));
            var i = section.Items!;
            // SAP2000's rectangle, in the model's own unit of length.
            var m = TwoFeet / 0.6096;
            foreach (var (field, power, value) in new[] { ("T3", 1, 0.5), ("T2", 1, 0.3), ("Area", 2, 0.15), ("J", 4, 0.0028173708), ("I33", 4, 0.003125), ("I22", 4, 0.001125), ("As2", 2, 0.125), ("As3", 2, 0.125), ("Z33", 3, 0.01875), ("Z22", 3, 0.01125),
                ("R33", 1, 0.14433756729740643), ("R22", 1, 0.086602540378443865), ("S33Top", 3, 0.0125), ("S33Bot", 3, 0.0125), ("S22Left", 3, 0.0075), ("S22Right", 3, 0.0075) }) SetDouble(section.Field(field)!, value * Math.Pow(m, power));
            foreach (var field in new[] { "Notes", "LibraryFile", "FileSection" }) SetText(section.Field(field)!, "");
            SetText(section.Field("Name")!, name);
            SetText(i[1], "");
            section.Field("Material")!.Number = 0;
            section.Field("Shape")!.Number = SdbModel.NonprismaticShape;
            if (section.Field("Concrete") is { } c && i.IndexOf(c) is var ci) i[ci] = new Value { Kind = c.Kind, Name = c.Name };
            if (section.Field("Bridge")?.Field("HasParts") is { } has) has.Number = 0;
            if (section.Field("TimeDependent")?.Items is { Count: > 1 } td && td[1].Kind == Kind.Double) SetDouble(td[1], 0.25);
            foreach (var k in new[] { 77, 78, 79 }) if (i.Count > k && i[k].Items is null && i[k].Kind is Kind.Byte or Kind.Int32) i[k].Number = 0;
            foreach (var x in section.Field("Modifiers")?.Items ?? []) if (x.Kind == Kind.Double) SetDouble(x, 1);
            section.Field("Color")!.Number = color ?? 16711935;
            at = sections.Count;
            sections.Add(section);
            Recount("FrameSections");
        }
        SetText(sections[at].Field("Notes")!, notes);
        if (color is { } own) sections[at].Field("Color")!.Number = own;
        var list = (held.Items ?? []).FindAll(p => p.Field("Section")!.Number != at + 1);
        foreach (var p in parts)
        {
            var v = Blank("VSARRAY", 1);
            v.Field("Section")!.Number = at + 1;
            v.Field("StartSect")!.Number = At(p.Start) + 1;
            v.Field("EndSect")!.Number = At(p.End) + 1;
            SetDouble(v.Field("Length")!, p.Length);
            (v.Field("LengthType")!.Number, v.Field("EI33")!.Number, v.Field("EI22")!.Number) = (p.LengthType, p.EI33, p.EI22);
            list.Add(v);
        }
        Fill(held, list);
    }

    /// <summary>Deletes a frame as SAP2000 did in the series (frame 43): the frame, its hinge assignment, and its place in
    /// both joints' connected objects. Proven only for the last frame of the list, with no load on it, in a model whose
    /// groups list no objects by name: deleting another would renumber every later frame, which the series did not show.</summary>
    public void DeleteFrame(string name)
    {
        Unlocked();
        var points = List("Points");
        var frames = List("Frames");
        var frame = Find(frames, FName, name, "frame", "S_LINEOBJECTS", 4);
        var place = frames.IndexOf(frame) + 1;
        // Gravity loads name their frame by place, as every other load of a frame does: they go with it or move down one (Renumbered),
        // as SAP2000 saved it: frame 215 of 214, 215 and 216, each with gravity, strain and deformation loads (Q4d, 2026-12-23).
        var hinges = HingeList();
        if (hinges.Count != frames.Count) throw NoTemplate("a hinge assignment for every frame");
        if (StagedObjects(1).FirstOrDefault(x => x.Place.Number == place) is { Place: not null } staged) throw Refused($"deleting frame {name}, which load case {staged.Case} names");
        var ends = new[] { frame.Items![FJointI].Number, frame.Items[FJointJ].Number };
        // A joint left with nothing connected is deleted with the frame, and every later joint moves down (pile P02). One
        // with a load stays, as with an area, and goes by itself (DeleteJoint) when the model has it no more. Its restraint goes with it (P02: joint 153).
        // Field 16 is -1 on a joint added on its own (PointObj.AddCartesian), which SAP2000 keeps with nothing connected
        // (Model-B D11: joint 98 stayed); 0 on one made with its objects, which goes (pile P02: joint 153).
        var orphans = ends.Distinct().Where(end => Item(points, (int)end, "joint").Items![JTypes].Items?.Count == 1
            && Item(points, (int)end, "joint").Items![JFree].Number == 0
            && !(root.Field("JointForceLoads")?.Items ?? []).Any(r => r.Field("Point")?.Number == end)).ToList();
        foreach (var end in ends) Disconnect(Item(points, (int)end, "joint"), FrameObject, place);
        // Its concrete design overwrite goes too, and the later frames' overwrite places move down (pile P03).
        // Design overwrites: field 52 is the frame's design procedure (2 concrete, 1 steel, 9 none) and field 53 its place in
        // that procedure's overwrite list. The frame's own overwrite goes, the later places of the same procedure move down,
        // and every overwrite's frame place after this frame moves down (pile P03 concrete; Model-B D07 with steel).
        var (procedure, overwrite) = (frame.Items[FOverwrite].Number, frame.Items[FMesh].Number);
        if (overwrite > 0 && procedure is not (1 or 2 or 7 or 8)) throw Refused($"deleting frame {name}, whose design overwrite is of procedure {procedure}");
        if (Nested(root, "ConcreteOverwrites") is { Items: { } concrete } concreteList)
        {
            if (procedure == 2 && overwrite > 0)
            {
                if (overwrite > concrete.Count) throw new InvalidDataException($"Frame {name} names concrete overwrite {overwrite}, which is not there.");
                concrete.RemoveAt((int)overwrite - 1);
                Count(concreteList);
            }
            // Each concrete overwrite starts with its frame's place, an int32.
            foreach (var record in concrete)
            {
                if (record.Items is not [{ Kind: Kind.Raw, Bytes.Length: >= 4 } head, ..]) throw NoTemplate("a concrete design overwrite");
                var at = BinaryPrimitives.ReadInt32LittleEndian(head.Bytes);
                if (at == place) throw new InvalidDataException($"Frame {name} has a second concrete overwrite.");
                if (at > place)
                {
                    var bytes = (byte[])head.Bytes.Clone();
                    BinaryPrimitives.WriteInt32LittleEndian(bytes, at - 1);
                    head.Bytes = bytes;
                }
            }
        }
        else if (procedure == 2 && overwrite > 0) throw NoTemplate("the concrete design overwrites");
        // Steel overwrites name their frame in a Frame field: DropAndShift (in Renumbered) takes this one out.
        if (overwrite > 0)
            foreach (var other in frames)
                if (other.Items![FOverwrite].Number == procedure && other.Items[FMesh].Number > overwrite) other.Items[FMesh].Number--;
        GeneratedHingesAfter(name, place, hinges[place - 1]);
        frames.RemoveAt(place - 1);
        Recount("Frames");
        hinges.RemoveAt(place - 1);
        Count(Hinges());
        Renumbered(FrameObject, place);
        StagedObjectGoes(1, place, $"frame {name}");
        foreach (var end in orphans.OrderDescending()) RemoveJoint((int)end);
    }

    /// <summary>A frame set to No Design has no concrete design overwrite: kept, SAP2000 said "An indexing error in the Concrete Design Overwrites
    /// was detected and corrected" when it opened the file, and took it off (P01plus-07, 2026-12-24).</summary>
    public void RemoveConcreteOverwrite(string name)
    {
        Unlocked();
        var frames = List("Frames");
        var place = frames.FindIndex(x => x.Items![FName].Text == name) + 1;
        if (place == 0) throw new InvalidDataException($"The model has no frame {name}.");
        if (Nested(root, "ConcreteOverwrites") is not { Items: { } concrete } list) return;
        var at = concrete.FindIndex(o => o.Items is [{ Kind: Kind.Raw, Bytes.Length: >= 4 } head, ..] && BinaryPrimitives.ReadInt32LittleEndian(head.Bytes) == place) + 1;
        if (at == 0) return;
        concrete.RemoveAt(at - 1);
        Count(list);
        frames[place - 1].Items![FMesh].Number = 0;
        foreach (var other in frames)
            if (other.Items![FOverwrite].Number == 2 && other.Items[FMesh].Number > at) other.Items[FMesh].Number--;
    }

    /// <summary>Removes a joint with nothing connected and no load, with its restraint, takes it out of its groups, and moves every later joint's place down by
    /// one in the frames, areas, restraints, joint loads and groups (pile P02, 2026-12-05).</summary>
    void RemoveJoint(int place)
    {
        var points = List("Points");
        // Link objects name their joints by place, as frames do (X4d of X4a, 2026-12-22: a joint before L1's and L2's).
        if ((root.Field("Links")?.Items ?? []).FirstOrDefault(l => (l.Field("Joints")?.Items ?? []).Any(j => j.Number == place)) is { } tied)
            throw Refused($"deleting joint {points[place - 1].Items![JName].Text}, which link {tied.Items![0].Text} is on");
        // A generalized displacement names its joints by place too (CSI's examples of SAP2000 20.1, 2027-01-02).
        if ((root.Field("GeneralizedDisplacementTerms")?.Items ?? []).Any(t => t.Field("Joint")?.Number == place))
            throw Refused($"deleting joint {points[place - 1].Items![JName].Text}, which a generalized displacement uses");
        StagedObjectGoes(CollapsePoint, place, $"joint {points[place - 1].Items![JName].Text}");
        AxesJointGoes(place, points[place - 1].Items![JName].Text);
        points.RemoveAt(place - 1);
        Recount("Points");
        FoundationsAfter(JointObject, place);
        void Down(Value? v) { if (v is not null && v.Number > place) v.Number--; }
        foreach (var fr in root.Field("Frames")?.Items ?? []) { Down(fr.Items![FJointI]); Down(fr.Items[FJointJ]); }
        foreach (var l in root.Field("Links")?.Items ?? []) foreach (var j in l.Field("Joints")?.Items ?? []) Down(j);
        foreach (var a in root.Field("Areas")?.Items ?? []) foreach (var j in a.Items![AJoints].Items ?? []) Down(j);
        foreach (var so in root.Field("Solids")?.Items ?? []) foreach (var j in so.Field("Joints")?.Items ?? []) Down(j);
        if (root.Field("Restraints") is { Items: { } restraints } rl)
        {
            restraints.RemoveAll(r => r.Field("Point")?.Number == place);
            foreach (var r in restraints) Down(r.Field("Point"));
            if (restraints.Count == 0) { rl.Items = null; rl.Rows = rl.Columns = 0; } else Count(rl);
        }
        // A joint in a constraint (a diaphragm's floor joint) goes with its objects, and its entries with it; the constraint
        // stays (S13b from S13a, 2026-12-22: the four joints of the deleted area CPM-S13A, in CPM-DIA).
        if (root.Field("ConstraintJoints") is { Items: { } constrained } cl)
        {
            constrained.RemoveAll(x => x.Field("Point")?.Number == place);
            foreach (var x in constrained) Down(x.Field("Point"));
            if (constrained.Count == 0) { cl.Items = null; cl.Rows = cl.Columns = 0; } else Count(cl);
        }
        foreach (var r in root.Field("JointForceLoads")?.Items ?? []) Down(r.Field("Point"));
        foreach (var t in root.Field("GeneralizedDisplacementTerms")?.Items ?? []) Down(t.Field("Joint"));
        foreach (var r in root.Field("JointGroundDisplacements")?.Items ?? []) Down(r.Field("Point"));
        JointAssignsAfter(place);
        // The joint a nonlinear static case, multi-step or not, monitors is a place too (W5, W10; Z4 MSN); when it goes itself, the case monitors SAP2000's
        // own choice for a new case, the first joint at the highest Z.
        foreach (var c in root.Field("LoadCases")?.Items ?? [])
            if (c.Field("Type")?.Number is 2 or 17 && CaseBlock(c, "Monitor") is { Bytes.Length: > MonitoredJoint + 4 } monitor && BitConverter.ToInt32(monitor.Bytes, MonitoredJoint) is var watched && watched >= place)
            {
                if (watched > place) watched--;
                else if (points.Count > 0) watched = points.FindIndex(p => p.Field("Z")!.Double == points.Max(q => q.Field("Z")!.Double)) + 1;
                monitor.Bytes = (byte[])monitor.Bytes.Clone();
                BinaryPrimitives.WriteInt32LittleEndian(monitor.Bytes.AsSpan(MonitoredJoint), watched);
            }
        foreach (var g in root.Field("Groups")?.Items ?? [])
            if (g.Items?[GroupObjects(JointObject)].Items is [var n, { Items: { } l } holder])
            {
                l.RemoveAll(v => v.Number == place || v.Number == 0);
                foreach (var v in l) Down(v);
                n.Number = l.Count;
                Count(holder);
            }
    }

    Value Hinges()
    {
        // BR keeps the list after a byte 1 (a Z(...) block): look inside it as well as in the record's own fields.
        var br = root.Field("BR") ?? throw NoTemplate("the frame hinge assignments");
        return br.Field("FrameHinges") ?? br.Items?.Where(v => v.Kind == Kind.Present).Select(v => v.Field("FrameHinges")).FirstOrDefault(v => v is not null)
            ?? throw NoTemplate("the frame hinge assignments");
    }

    List<Value> HingeList()
    {
        // A file that never had a frame has no list at all (CSI's Example 3-002 in 24.5, 2027-01-02): it starts as the shipped file's, without its hinges.
        if (root.Field("BR") is { } br && br.Field("FrameHinges") is null && br.Items?.Find(v => v.Kind == Kind.Present) is { Items: null } none
            && ShapesPart()?.Section(1).Field("BR")?.Items?.Find(v => v.Kind == Kind.Present && v.Field("FrameHinges") is not null) is { } like)
        {
            none.Items = Clone(like).Items;
            // And an assignment without a hinge for each frame it has, as every other file keeps one.
            var blank = none.Field("FrameHinges")!.Items?.Find(a => a.Field("Hinges")?.Items is not { Count: > 0 });
            none.Field("FrameHinges")!.Items = blank is null ? [] : [.. (root.Field("Frames")?.Items ?? []).Select(_ => Clone(blank))];
            Count(none.Field("FrameHinges")!);
        }
        return Hinges().Items ??= [];
    }

    /// <summary>The shapes file's frame hinge assignments (<see cref="Hinges"/>'s place in it).</summary>
    List<Value> ShapesHinges()
    {
        var br = ShapesPart()?.Section(1).Field("BR");
        return (br?.Field("FrameHinges") ?? br?.Items?.Where(v => v.Kind == Kind.Present).Select(v => v.Field("FrameHinges")).FirstOrDefault(v => v is not null))?.Items ?? [];
    }

    // ---------------------------------------------------------------- areas

    /// <summary>Adds a level four-joint area over joints that have objects connected, with an area section by name, as
    /// SAP2000's AreaObj.AddByPoint does (the series added area 2 over joints 12, 21, 24, 15 with SLAB200): the next number
    /// name, its centre, perimeter and area, and the joints' connected objects. Only a rectangle with sides along X and Y,
    /// its joints counter-clockwise seen from above, is proven (an area's axes follow the order of its joints).</summary>
    /// <returns>The area's name.</returns>
    public string AddArea(IReadOnlyList<string> joints, string section, string? name = null) => AddArea(joints, section, name, null);

    string AddArea(IReadOnlyList<string> joints, string section, string? name, Value? spare)
    {
        Unlocked();
        var points = List("Points");
        var areas = List("Areas", create: true);
        if (joints.Count < 3) throw new ArgumentException("An area needs three joints or more.");
        var corners = joints.Select(n => Find(points, JName, n, "joint", "S_POINTOBJECTS", 3)).ToList();
        if (corners.Distinct().Count() != corners.Count) throw new ArgumentException("An area names a joint twice.");
        // Any shape on any joints, walls and slopes included (Ahmed 2026-12-05: no refusals): its centre, perimeter, area
        // and axes come from AreaGeometry, which agrees with SAP2000's own on every area of Model-B and the pile model; a
        // joint with nothing connected yet starts its lists as a frame's does.
        var q = corners.Select(c => new[] { c.Items![JX].Double, c.Items[JY].Double, c.Items[JZ].Double }).ToArray();
        if (EdgesCross(q)) Crossed(name ?? $"on joints {string.Join(", ", joints)}");
        var shape = AreaGeometry(q) ?? throw NoTemplate("the area's corners");
        var shellPlace = ShellSectionPlace(section);
        name ??= NextNumber(areas, AName);
        Unique(areas, AName, name, "area");
        var level = q.All(p => p[2] == q[0][2]);
        bool Plain(Value a) => Is(a, "S_AREAOBJECTS", 8) && a.Items![AAngle].Bytes.All(b => b == 0);
        var template = areas.LastOrDefault(a => Plain(a) && a.Items![ANumJoints].Number == corners.Count && IsLevel(a, points) == level)
            ?? areas.LastOrDefault(a => Plain(a) && a.Items![ANumJoints].Number == corners.Count)
            ?? areas.LastOrDefault(a => Plain(a) && a.Items![ANumJoints].Number == 4)
            ?? Shapes("Areas").LastOrDefault(a => Plain(a) && a.Items![ANumJoints].Number == corners.Count)
            ?? Shapes("Areas").LastOrDefault(a => Plain(a) && a.Items![ANumJoints].Number == 4)
            // A model whose every area is turned, or whose only one is being put on other joints (NPQ8 L2, 2026-12-31): its angle is not the new one's.
            ?? areas.LastOrDefault(a => Is(a, "S_AREAOBJECTS", 8)) ?? spare
            ?? throw NoTemplate("an area");

        var area = Fresh(template);
        var f = area.Items!;
        if (!Plain(area)) f[AAngle].Bytes = new byte[f[AAngle].Bytes.Length];
        PerCorner(area, corners.Count);
        SetText(f[AName], name);
        f[ANumJoints].Number = corners.Count;
        SetIntList(f[AJoints], corners.Select(c => (long)(points.IndexOf(c) + 1)).ToArray());
        WithoutAreaAssigns(area);
        f[ASection].Number = shellPlace;
        f[AAnalysed].Number = 0;
        // The copied area's design procedure is not its own: with a concrete section it is Concrete Shell Design (11), as all 48,561 such areas
        // looked at in SAP2000's saves have it and as SAP2000 26.3 put it in a new model of ours that said No Design (new-3, 2027-01-01). 0 is
        // how SAP2000 20 to 25 leave it.
        if (f[1].Bytes is { Length: > 11 } own && own[11] == 9 && List("ShellSections")[shellPlace - 1].Field("Material")?.Number is { } made && made >= 1 && made <= List("Materials").Count
            && List("Materials")[(int)made - 1].Field("Type")?.Number == 2)
            f[1].Bytes = [.. own[..11], 11, .. own[12..]];
        // The copied area's edge releases are not its own: all 0, as each of the 405,812 edges with none in SAP2000's saves has them.
        static void NoRelease(Value v) { if (v.Items is { } items) items.ForEach(NoRelease); else if (v.Kind == Kind.Double) SetDouble(v, 0); else v.Number = 0; }
        foreach (var edge in (f[AEdgeReleases].Items ?? []).Where(NotZero)) edge.Items!.ForEach(NoRelease);
        area.Field("Number2")!.Number = 0;
        NewObject(area, AFlags, AFlags2);
        if (f[ACentre].Items?.Count != 3) throw NoTemplate("an area's centre");
        for (var t = 0; t < 3; t++) SetDouble(f[ACentre].Items![t], shape.Centre[t]);
        SetDouble(f[APerimeter], shape.Perimeter);
        SetDouble(f[AArea], shape.Area);
        // A level area facing up keeps its template's axes only when the template is one too: one facing down, or a sloped one, gave it its own
        // (found with AR1's areas, 2026-12-23).
        var alike = new[] { AAxes, AAxes2 }.All(at => f[at].Items is not { Count: 9 } t || t[8].Double > 1 - 1e-12 && t[0].Double > 1 - 1e-12);
        if (shape.Axes is { } m && !(level && m[8] > 0 && alike))
            foreach (var at in new[] { AAxes, AAxes2 })
            {
                // A level area facing up keeps its template's (SAP2000's fixed matrix, x051); any other takes its own, in a
                // list shaped like another area's where the template keeps none.
                if (f[at].Items?.Count != 9)
                {
                    var like = (areas.FirstOrDefault(x => x.Items![at].Items?.Count == 9) ?? Shapes("Areas").FirstOrDefault(x => x.Items![at].Items?.Count == 9))?.Items![at];
                    if (like is null) continue;
                    f[at] = Clone(like);
                }
                SetAxes(f[at], m);
            }
        areas.Add(area);
        Recount("Areas");
        foreach (var c in corners) { Connect(c, AreaObject, areas.Count); NewObject(c, JFlags, JFlags2); }
        return name;
    }

    static bool IsLevel(Value area, List<Value> points)
    {
        var joints = area.Items![AJoints].Items;
        if (joints is null) return false;
        var z = joints.Select(j => j.Number >= 1 && j.Number <= points.Count ? points[(int)j.Number - 1].Items![JZ].Double : double.NaN).ToList();
        return z.All(v => v == z[0]);
    }

    // ---------------------------------------------------------------- sections

    /// <summary>Adds a rectangular concrete frame section like another (its material, bars, cover, modifiers and design
    /// type), of another depth and width (the series added COL500 beside COL400). Its properties are worked out with the
    /// operations that give SAP2000's own bits on every section of the series. SAP2000 picks a colour of its own for a new
    /// section; the colour given is used, or the other section's when none is.</summary>
    public void AddFrameSection(string name, string like, double depth, double width, long? color = null, string? material = null)
    {
        Unlocked();
        var sections = List("FrameSections");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var sibling = sections.FirstOrDefault(s => s.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        if (!Is(sibling, "SECTIONARRAY", 7) || sibling.Field("Shape")!.Number != 8 || sibling.Field("Concrete")?.Class is null)
            throw Refused($"a section like {like}, which is not a rectangular concrete section");
        if (depth <= 0 || width <= 0) throw Refused($"a section {N(depth)} x {N(width)}");

        var section = Clone(sibling);
        SetText(section.Field("Name")!, name);
        SetMaterialOf(section, material);
        NewSectionDefaults(section);
        foreach (var (field, value) in RectangleProperties(depth, width)) SetDouble(section.Field(field)!, value);
        var time = section.Field("TimeDependent") ?? throw NoTemplate("a section's time-dependent record");
        if (time.Items is not { Count: > 1 } || time.Items[1].Kind != Kind.Double) throw NoTemplate("a section's notional size");
        SetDouble(time.Items[1], 2 * (depth * width) / (2 * (width + depth)));
        if (color is { } c) section.Field("Color")!.Number = c;
        sections.Add(section);
        Recount("FrameSections");
    }

    /// <summary>What PropFrame.SetRectangle and SetCircle give a new concrete section whatever it is copied from (Model-B
    /// Q09, Q10, 2026-12-05, beside sections made in 20.0): no GUID, field 10 blank, fields 48-52 0, modifiers 1, bridge
    /// flag 6 and field 74 1, and SAP2000's default tendon layout (in metres) where the copied section has none.</summary>
    void NewSectionDefaults(Value section)
    {
        var f = section.Items!;
        SetText(f[1], "");
        if (f[10].Kind == Kind.Text && f[10].Text is { Length: 2 }) SetText(f[10], "  ");
        foreach (var at in new[] { 48, 49, 50, 52 }) if (f[at].Kind == Kind.Double) SetDouble(f[at], 0);
        foreach (var m in section.Field("Modifiers")?.Items ?? []) if (m.Kind == Kind.Double) SetDouble(m, 1);
        if (section.Field("Bridge")?.Items is { Count: > 6 } bridge) bridge[6].Number = 1;
        if (f.Count > 74 && f[74].Kind is Kind.Int32 or Kind.Int16 or Kind.Byte) f[74].Number = 1;
        if (section.Field("Tendons") is { Items: null } tendons && Model.Layouts.Of("S_TendonLayoutData", 4, ProvenVersion) is not null)
        {
            var layout = Blank("S_TendonLayoutData", 4);
            var t = layout.Items!;
            long[] ints = [2, 1, 1, 1, 1];
            for (var k = 0; k < 5; k++) t[k].Number = ints[k];
            double[] metres = [0.2, 0.2, 0.1, 0.1, 0.0508, 0.0508, 0.0508, 0.0635, 0.49529999999999996, 0.0508, 0.0508, 0.0508];
            var metre = FoundationUnits(root).Length;
            for (var k = 0; k < metres.Length; k++) SetDouble(t[5 + k], metres[k] * metre);
            SetDouble(t[18], 1.524 * metre);
            if (Model.Layouts.Of("S_TendonPickData", 2, ProvenVersion) is not null)
            {
                // Field 19 is present-or-not: its fields go straight in when present.
                var pick = Blank("S_TendonPickData", 2).Items!;
                pick[8].Number = 1;
                pick[9].Items = [new Value { Kind = Kind.Byte, Number = 0 }];
                Count(pick[9]);
                t[19] = new Value { Kind = t[19].Kind, Name = t[19].Name, Class = "S_TendonPickData", Format = 2, Items = pick };
            }
            tendons.Items = [layout];
            Count(tendons);
        }
    }

    /// <summary>Deletes a tendon section, as PropTendon.Delete does (P15g, 2026-12-15: CPM-TS, the last; X8b, 2026-12-22: one
    /// before the last). Tendons name sections by place, as frames do theirs: a later one's moves down one. One a tendon uses is refused.</summary>
    public void DeleteTendonSection(string name)
    {
        Unlocked();
        var list = SectionPlace(1).Items?.FirstOrDefault(x => x.Name == "TendonSections");
        var t = list?.Items?.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no tendon section {name}.");
        var place = list!.Items!.IndexOf(t) + 1;
        var tendons = (root.Field("Frames")?.Items ?? []).Where(x => x.Items![FCurved].Number == 3).ToList();
        if (tendons.Find(x => x.Items![FSection].Number == place) is { } user) throw Refused($"deleting tendon section {name}, which tendon {user.Items![FName].Text} uses");
        foreach (var x in tendons) if (x.Items![FSection].Number > place) x.Items[FSection].Number--;
        list.Items.Remove(t);
        Count(list);
        // The last one gone, the list is gone too, as in a model that never had one (P15g).
        if (list.Items.Count == 0) SectionPlace(1).Items = null;
    }

    /// <summary>Deletes a cable section, as <see cref="DeleteTendonSection"/> a tendon's: cables name theirs by place too. One a cable uses is refused.</summary>
    public void DeleteCableSection(string name)
    {
        Unlocked();
        var list = SectionPlace(0).Items?.FirstOrDefault(x => x.Name == "CableSections");
        var c = list?.Items?.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no cable section {name}.");
        var place = list!.Items!.IndexOf(c) + 1;
        var cables = (root.Field("Frames")?.Items ?? []).Where(x => x.Items![FCurved].Number == 2).ToList();
        if (cables.Find(x => x.Items![FSection].Number == place) is { } user) throw Refused($"deleting cable section {name}, which cable {user.Items![FName].Text} uses");
        foreach (var x in cables) if (x.Items![FSection].Number > place) x.Items[FSection].Number--;
        list.Items.Remove(c);
        Count(list);
        if (list.Items.Count == 0) SectionPlace(0).Items = null;
        NotProven($"cable section {name} deleted");
    }

    /// <summary>Deletes a solid property no solid has; solids name theirs by place, so a later one's moves down one.</summary>
    public void DeleteSolidProperty(string name)
    {
        Unlocked();
        var list = List("SolidProperties");
        var at = list.FindIndex(x => x.Field("Name")?.Text == name);
        if (at < 0) throw new InvalidDataException($"The model has no solid property {name}.");
        var solids = (root.Field("Solids")?.Items ?? []).Where(s => s.Field("Property") is not null).ToList();
        if (solids.Find(s => s.Field("Property")!.Number == at + 1) is { } user) throw Refused($"deleting solid property {name}, which solid {user.Field("Name")?.Text} has");
        foreach (var s in solids) if (s.Field("Property")!.Number > at + 1) s.Field("Property")!.Number--;
        list.RemoveAt(at);
        Recount("SolidProperties");
        NotProven($"solid property {name} deleted");
    }

    /// <summary>Adds a tendon section, as PropTendon.SetProp(name, material, 1, area) does (sdb-buttons-2 Q12 on the pile
    /// model, 2026-12-05: "BTN TENDON", A416Gr270, modelled as loads, 0.0001): no GUID or note, the material's place, the
    /// area, fields 5 to 7 1, 1, 2, eight modifiers of 1, the colour (Gray8Dark 8421504 by default), then 1, 0, 0. The list
    /// is made when the model has none. Fields 5 to 7 are Specify (1 area, 0 diameter), the model option (1 loads, 2 elements) and the
    /// prestress type (1 prestress, 2 post tension), told apart by DB-T1 to DB-T4 (2026-12-23), as are the modifiers.</summary>
    public void AddTendonSection(string name, string material, double area, long color = 8421504, bool elements = false, bool postTension = true, bool byDiameter = false, IReadOnlyList<double>? modifiers = null)
    {
        Unlocked();
        if (area <= 0) throw new ArgumentException("A tendon's area is more than 0.");
        var mat = List("Materials").FindIndex(m => m.Field("Name")?.Text == material);
        if (mat < 0) throw new InvalidDataException($"The model has no material {material}.");
        // The list sits, present or not, in the version block that holds the link properties, after the cables' one.
        var present = SectionPlace(1);
        var list = present.Items?.FirstOrDefault(x => x.Name == "TendonSections");
        if (list is null)
        {
            list = new Value { Kind = Kind.ListNoFlag, Name = "TendonSections", Items = [] };
            present.Items = [list];
        }
        list.Items ??= [];
        if (list.Items.Any(t => t.Field("Name")?.Text == name)) throw new InvalidDataException($"The model already has a tendon section {name}.");
        var t = Blank("TENDONPROPERTYARRAY", 1);
        var f = t.Items!;
        SetText(t.Field("Name")!, name);
        SetText(t.Field("Guid")!, "");
        SetText(t.Field("Notes")!, "");
        t.Field("Material")!.Number = mat + 1;
        SetDouble(t.Field("Area")!, area);
        f[5].Number = byDiameter ? 0 : 1;
        f[6].Number = elements ? 2 : 1;
        f[7].Number = postTension ? 2 : 1;
        SetDoubles(f[8], EightModifiers(modifiers));
        t.Field("Color")!.Number = color;
        f[11].Number = 1;
        list.Items.Add(t);
        Count(list);
    }

    /// <summary>Gives a section copied from another its own material by name, when one is given: the "Material" field holds
    /// the material's place, as the reader takes it (a model with no section of that material to copy, Model-B buttons,
    /// 2026-12-05).</summary>
    void SetMaterialOf(Value section, string? material)
    {
        if (material is null) return;
        var at = List("Materials").FindIndex(m => m.Field("Name")?.Text == material);
        if (at < 0) throw new InvalidDataException($"The model has no material {material}.");
        (section.Field("Material") ?? throw NoTemplate("a section's material")).Number = at + 1;
    }

    /// <summary>Adds a solid circular concrete section, as PropFrame.SetCircle does (sap-writer x019: CIRC500, 0.5 m of
    /// 4000Psi, in a model whose sections are rectangles). The record is a copy of a rectangular concrete section with
    /// shape 9, the diameter in T3 and T2, the circle's properties and reinforcement layout 2 (circular); the rest of its
    /// rebar data stayed as the copied section's in the save.</summary>
    public void AddCircleSection(string name, string like, double diameter, long? color = null, string? material = null)
    {
        Unlocked();
        var sections = List("FrameSections");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var sibling = sections.FirstOrDefault(s => s.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        if (!Is(sibling, "SECTIONARRAY", 7) || sibling.Field("Shape")!.Number != 8 || sibling.Field("Concrete")?.Class is null)
            throw Refused($"a section like {like}, which is not a rectangular concrete section");
        if (diameter <= 0) throw Refused($"a circle of diameter {N(diameter)}");
        var section = Clone(sibling);
        SetText(section.Field("Name")!, name);
        SetMaterialOf(section, material);
        NewSectionDefaults(section);
        section.Field("Shape")!.Number = 9;
        section.Field("Concrete")!.Field("ReinfConfig")!.Number = 2;
        // big-test pile P06 (BT-CIR beside a section made in an older version): PropFrame.SetCircle gives the new section
        // no GUID and no note, and sets the bridge flag 6 and field 76 (both 1 in x019's copied section already).
        SetText(section.Items![1], "");
        SetText(section.Field("Notes")!, "");
        if (section.Field("Bridge")?.Items is { Count: > 6 } bridge) bridge[6].Number = 1;
        if (section.Items.Count > 76 && section.Items[76].Kind is Kind.Int32 or Kind.Int16 or Kind.Byte) section.Items[76].Number = 1;
        foreach (var (field, value) in CircleProperties(diameter)) SetDouble(section.Field(field)!, value);
        var time = section.Field("TimeDependent") ?? throw NoTemplate("a section's time-dependent record");
        if (time.Items is not { Count: > 1 } || time.Items[1].Kind != Kind.Double) throw NoTemplate("a section's notional size");
        SetDouble(time.Items[1], diameter / 2);
        if (color is { } c) section.Field("Color")!.Number = c;
        sections.Add(section);
        Recount("FrameSections");
    }

    /// <summary>Adds a concrete trapezoid section, as Define > Frame Sections > Trapezoidal saved FSEC2 in SAP2000 26.3 (P1,
    /// 2026-12-14, beside the rectangle TRANSVERSE BEAMS): a copy of a rectangular concrete section with shape 28, the depth
    /// in T3, the top width in T2 and the bottom width in T2b, the centre of gravity's offset along 2 in field 23 and its
    /// height from the bottom in field 40, fields 77 to 79 0, and the notional size 2A over the perimeter. Area, inertias,
    /// section and plastic moduli are SAP2000's to the last bits; the torsion constant and shear areas are as close as is
    /// known (<see cref="SdbSave.SapTrapezoid"/>).</summary>
    public void AddTrapezoidSection(string name, string like, double depth, double top, double bottom, long? color = null, string? material = null)
    {
        Unlocked();
        var sections = List("FrameSections");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var sibling = sections.FirstOrDefault(s => s.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        if (!Is(sibling, "SECTIONARRAY", 7) || sibling.Field("Shape")!.Number != 8 || sibling.Field("Concrete")?.Class is null)
            throw Refused($"a section like {like}, which is not a rectangular concrete section");
        if (depth <= 0 || top <= 0 || bottom <= 0) throw Refused($"a trapezoid {N(depth)} deep, {N(top)} at the top and {N(bottom)} at the bottom");
        var section = Clone(sibling);
        SetText(section.Field("Name")!, name);
        SetMaterialOf(section, material);
        NewSectionDefaults(section);
        section.Field("Shape")!.Number = 28;
        var p = CsiProMax.S2k.S2kWriter.Trapezoid(depth, top, bottom);
        var (j, as2, as3) = SdbSave.SapTrapezoid(depth, top, bottom);
        // The centre's height from the bottom as the rectangle on the bottom width plus the side triangles: FSEC2's own bits
        // (0.2394857142857143; d(b2 + 2b)/3(b + b2) is 1 ulp lower).
        var yc = (bottom * depth * depth / 2 + (top - bottom) * depth / 2 * (2 * depth / 3)) / p.A;
        // A form's section has no GUID or note from the API, and FSEC2's bridge flags are all 0.
        SetText(section.Items![1], "");
        SetText(section.Field("Notes")!, "");
        foreach (var flag in section.Field("Bridge")?.Items ?? []) if (flag.Kind is Kind.Int32 or Kind.Int16 or Kind.Byte) flag.Number = 0;
        foreach (var (field, value) in new (string, double)[]
        {
            ("T3", depth), ("T2", top), ("T2b", bottom), ("Area", p.A), ("J", j), ("I33", p.I33), ("I22", p.I22), ("As2", as2), ("As3", as3),
            ("Z33", p.Z33), ("Z22", p.Z22), ("R33", Math.Sqrt(p.I33 / p.A)), ("R22", Math.Sqrt(p.I22 / p.A)),
            ("S33Top", p.S33Top), ("S33Bot", p.S33Bot), ("S22Left", p.S22Left), ("S22Right", p.S22Right),
        })
            SetDouble(section.Field(field)!, value);
        var f = section.Items!;
        SetDouble(f[23], yc - depth / 2);
        SetDouble(f[40], yc);
        for (var at = 77; at <= 79 && at < f.Count; at++) if (f[at].Kind is Kind.Int32 or Kind.Int16 or Kind.Byte) f[at].Number = 0;
        var time = section.Field("TimeDependent") ?? throw NoTemplate("a section's time-dependent record");
        if (time.Items is not { Count: > 1 } || time.Items[1].Kind != Kind.Double) throw NoTemplate("a section's notional size");
        SetDouble(time.Items[1], 2 * p.A / (top + bottom + 2 * Math.Sqrt(depth * depth + Math.Pow((top - bottom) / 2, 2))));
        if (color is { } c) section.Field("Color")!.Number = c;
        sections.Add(section);
        Recount("FrameSections");
    }

    /// <summary>Adds an I/Wide Flange (1), Box/Tube (6), Pipe (7) or General (10) section like one of the same shape in the
    /// file (its record copied, as the rectangles are): the sizes and properties given go in, the library link, GUID and
    /// note go. The properties are the caller's (S2kWriter.PropsOf for the steel shapes, the row's own for a General); on
    /// the real files they are SAP2000's own: TUBE 500x500x30 (Model-B) to the last bit, STEEL PIPE (pile) but the shear
    /// areas (0.03% under), FSEC1 (pile) with <see cref="SapITorsion"/>. A section with a fillet radius is refused: its
    /// properties are not learnt.</summary>
    public void AddShapedSection(string name, string? like, long shape, IReadOnlyDictionary<string, double> fields, long? color = null, string? material = null)
    {
        Unlocked();
        var sections = List("FrameSections");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        // A cold formed shape's record is an I's again with its shape and fields set (P6 CPM-CFC and P10's five beside P6's I CPM-IFIL; DA).
        var cold = SdbSave.ColdFormedCodes.Values.Contains((int)shape);
        // No section to copy (like null): an I/Wide Flange, a channel, a tee, an angle, a tube, a pipe or a cold formed shape starts from SAP2000 26.3's own I record, CPM-W10 as
        // PropFrame.SetISection saved it in P19c (pc-captures/sap-forms/P19, 2026-12-16), in the given material. DA's eight
        // tubes made so are SAP2000's records field for field, and so are the pile's five pipes in their sizes and values (2026-12-23).
        if (like is null && (material is null || shape is not (1 or 2 or 3 or 4 or 5 or 6 or 7 or 10 or 11) && !cold)) throw Refused($"a new section of shape {shape} in a file with no section of that shape to copy");
        if (like is null && sections.Any(s => s.Class == "SECTIONARRAY" && s.Format != 7)) throw Refused($"a new steel section {name} in a file whose sections are not SAP2000 26.3's record (P19c's)");
        var sibling = like is null ? Model.Layouts.ReadRecord(ISectionSeed, ProvenVersion)
            : sections.FirstOrDefault(s => s.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        var open = shape is 2 or 3 or 4 or 5 or 11 || cold || (like is null && shape is (6 or 7) || shape == 10) && sibling.Field("Shape")!.Number != shape;
        if (!Is(sibling, "SECTIONARRAY", 7) || (open ? sibling.Field("Concrete")?.Class is not null || sibling.Field("Shape")!.Number is var own && own is not (1 or 6 or 7) && own != shape : sibling.Field("Shape")!.Number != shape)
            || !open && shape is not (1 or 6 or 7 or 10))
            throw Refused($"a section like {like} of shape {shape}");
        var section = Clone(sibling);
        var f = section.Items!;
        SetText(section.Field("Name")!, name);
        SetText(f[1], "");
        SetText(section.Field("Notes")!, "");
        SetText(section.Field("LibraryFile")!, "");
        SetText(section.Field("FileSection")!, "");
        SetMaterialOf(section, material);
        if (shape is 1 or 6 && f[18].Kind == Kind.Double) SetDouble(f[18], 0);
        // A channel, tee or angle (P4, 2026-12-14): a steel I, tube or pipe record with the shape set, every size and derived
        // field the copy had cleared (T2b, Tfb, the fillet, 17 to 26, 37 to 54, 62, 63) and the new ones put in.
        if (open)
        {
            section.Field("Shape")!.Number = shape;
            // A General section from a steel shape's record, in a file with none (single changes test, 2026-12-23).
            foreach (var at in Enumerable.Range(11, 16).Concat(Enumerable.Range(37, 18)).Append(62).Append(63)) if (f[at].Kind == Kind.Double) SetDouble(f[at], 0);
        }
        PutShapedFields(section, fields);
        // Include Shear Center Offset in Analysis is ticked on a new section (field 76; SetShearCentreOffset unticks it).
        if (cold) f[76].Number = 1;
        // A cold formed L keeps fields 77 and 78 at 0, the other seven shapes at 1 (DA, eight of each).
        if (cold) f[77].Number = f[78].Number = shape == 20 ? 0 : 1;
        // An I section's centre height (field 40): FSEC1 keeps d/2.
        if (shape == 1 && !fields.ContainsKey("40") && fields.TryGetValue("T3", out var d) && f[40].Kind == Kind.Double && f[40].Double != 0) SetDouble(f[40], d / 2);
        if (color is { } c) section.Field("Color")!.Number = c;
        sections.Add(section);
        Recount("FrameSections");
    }

    static void PutShapedFields(Value section, IReadOnlyDictionary<string, double> fields)
    {
        var f = section.Items!;
        foreach (var (field, value) in fields)
        {
            if (field == "Notional")
            {
                var time = section.Field("TimeDependent") is { Items: { Count: > 1 } ti } ? ti : throw NoTemplate("a section's time-dependent record");
                SetDouble(time[1], value);
                continue;
            }
            if (int.TryParse(field, NumberStyles.Integer, CultureInfo.InvariantCulture, out var at)) { if (f[at].Kind != Kind.Double) throw NoTemplate($"a number at field {at}"); SetDouble(f[at], value); }
            else SetDouble(section.Field(field) ?? throw NoTemplate($"a section's {field}"), value);
        }
    }

    /// <summary>Puts a steel shape's values into its record, worked out from its new sizes (SdbSave.Resized); its name, material, colour, notes and modifiers stay.</summary>
    public void SetShapedFields(string name, IReadOnlyDictionary<string, double> fields)
    {
        Unlocked();
        var section = List("FrameSections").FirstOrDefault(s => s.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no frame section {name}.");
        PutShapedFields(section, fields);
        // An I's own centre height, half its depth (AddShapedSection).
        if (section.Field("Shape")!.Number == 1 && !fields.ContainsKey("40") && section.Items![40].Kind == Kind.Double && section.Items[40].Double != 0) SetDouble(section.Items[40], fields["T3"] / 2);
    }

    /// <summary>Unticks Include Shear Center Offset in Analysis of a channel, a cold formed C or a hat, or ticks it: the record's field 76
    /// alone (P5's CPM-C4 beside CPM-C2, 2026-12-14; DA's DA-CN2 beside DA-CN1, both new, 2026-12-23).</summary>
    public void SetShearCentreOffset(string name, bool on)
    {
        Unlocked();
        var section = List("FrameSections").FirstOrDefault(s => s.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no frame section {name}.");
        if (!Is(section, "SECTIONARRAY", 7) || section.Field("Shape")!.Number is not (2 or 17 or 22)) throw Refused($"the shear centre offset of {name}, which is not a channel, a cold formed C or a hat");
        section.Items![76].Number = on ? 1 : 0;
    }


    /// <summary>SAP2000 26.3's record of the I CPM-W10 (0.247 x 0.202, flanges 0.011, web 0.0074) of A992Fy50, made by
    /// PropFrame.SetISection and saved in P19c (pc-captures/sap-forms/P19, 2026-12-16): the seed of a new I in a file with
    /// no I to copy. Its name, sizes, properties, material and colour are set over it.</summary>
    static readonly byte[] ISectionSeed = Convert.FromHexString("010C53454354494F4E4152524159070000000743504D2D57313000000000010000000000000000010000000000000002202004560E2DB29DCF3F4260E5D022DBC93FBA490C022B87863FACADD85F764F7E3F4260E5D022DBC93FBA490C022B87863F00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000005C566133C005793F316B0A5F043A8B3E78609C56F912123F11826575C7B4EF3E2CEF4F4E59F25D3F79F9B0F173566E3FE667B3829040443F62BE7072B5D12D3F4E9471C14F32BB3F01CE556D8378A93F00000000000000000000000000000000000000000000000004560E2DB29DBF3F00000000000000000000000000000000E568F70A2C4B423FE568F70A2C4B423FD77CCB65C29E233FD77CCB65C29E233F000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000108000000000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000000000000000008080800000010000000000000000059DF1DF843D8C3E00000000000000000000000000000000000000000000000000000000000000000000000000000000000000010F535F53656374696F6E4272696467650100000000000000000000000000000000000000000000000001000000000000000000000118535F5365637454696D65446570656E64656E74506172616D010000000000000012FE905BE3548C3F000000000000F03F000000000000F03F0100000001010000000112535F54656E646F6E4C61796F7574446174610400000002000000010101019A9999999999C93F9A9999999999C93F9A9999999999B93F9A9999999999B93FA60A46257502AA3FA60A46257502AA3FA60A46257502AA3FA8C64B378941B03FFA5C6DC5FEB2DF3FA60A46257502AA3FA60A46257502AA3FA60A46257502AA3F00FCA9F1D24D62F83F0110535F54656E646F6E5069636B4461746102000000000000000000000000000000000000000000000000000000000000000001000000010100000000000101010100000000000000000000000000000000000000000000000000000000000000000000000000000000");

    /// <summary>Puts the last section (<paramref name="added"/>, just made) in the place of <paramref name="name"/>, under that
    /// name and with these modifiers, as SAP2000 keeps a section given another shape (P7 TRANSVERSE BEAMS, 2026-12-14): frames
    /// and the other lists name sections by place, so the place stays.</summary>
    public void ReplaceFrameSection(string name, string added, double[] modifiers)
    {
        Unlocked();
        var sections = List("FrameSections");
        var at = sections.FindIndex(s => s.Field("Name")?.Text == name);
        if (at < 0 || sections.Count == 0 || sections[^1].Field("Name")?.Text != added) throw new InvalidDataException($"The model has no frame section {name} to change.");
        var section = sections[^1];
        // A drawn section's drawing goes when it is drawn anew or given another shape, and the new one's drawing takes its name.
        DropDrawn(sections[at]);
        sections.RemoveAt(sections.Count - 1);
        if (section.Field("Shape")!.Number == DrawnShape && DrawnPlace(section) is var drawing && drawing >= 1 && drawing <= List("SDSections").Count) SetText(List("SDSections")[drawing - 1].Field("Name")!, name);
        SetText(section.Field("Name")!, name);
        var m = section.Field("Modifiers")!.Items!;
        for (var i = 0; i < m.Count && i < modifiers.Length; i++) SetDouble(m[i], modifiers[i]);
        sections[at] = section;
        Recount("FrameSections");
    }

    /// <summary>Puts the area section just added in the place of another, under its name, id and notes, so the areas keep it
    /// (as <see cref="ReplaceFrameSection"/> does). <paramref name="shellAngle"/>: a shell's material angle; null for a plane or asolid.</summary>
    public void ReplaceAreaSection(string name, string added, string notes, double? shellAngle)
    {
        Unlocked();
        var shells = List("ShellSections");
        var at = shells.FindIndex(s => s.Field("Name")?.Text == name);
        if (at < 0 || shells[^1].Field("Name")?.Text != added) throw new InvalidDataException($"The model has no area section {name} to change.");
        var section = shells[^1];
        shells.RemoveAt(shells.Count - 1);
        SetText(section.Field("Name")!, name);
        SetText(section.Items![1], shells[at].Items![1].Text);
        SetText(section.Field("Notes")!, notes);
        if (shellAngle is { } angle)
        {
            // A plane or asolid turned into a shell: its kind, arc and own angle go.
            section.Items[12].Bytes = new byte[section.Items[12].Bytes.Length];
            SetDouble(section.Items[9], 0); SetDouble(section.Items[10], angle);
        }
        shells[at] = section;
        Recount("ShellSections");
    }

    /// <summary>An I section's torsion constant as SAP2000 keeps it: each plate L t³ (1/3 - 0.21 t/L), the web between the
    /// flanges (FSEC1 on the pile model, 9.651176780539531E-08, to the last bit).</summary>
    public static double SapITorsion(double d, double b, double tf, double tw, double bb, double tfb)
    {
        // Written as l t³/3 - 0.21 t⁴ in this order: FSEC1 (pile) and P19c's CPM-W10 (0.247/0.202/0.011/0.0074,
        // 2.0285419523733333E-07; the form l t³ (1/3 - 0.21 t/l) is 5 ulp under there) to the last bit.
        static double Plate(double l, double t) => l * t * t * t / 3 - 0.21 * t * t * t * t;
        return Plate(b, tf) + Plate(bb, tfb) + Plate(b == bb && tf == tfb ? d - 2 * tf : d - tf - tfb, tw);
    }

    /// <summary>One cover plate of a Cover Plated I: its width, thickness and material.</summary>
    public sealed record CoverPlate(double Width, double Thick, string Material);

    /// <summary>Adds a Cover Plated I (shape 23, "Built Up I"), as SAP2000 26.3 saved CPM-CP1 (both plates) and CPM-CP2 (the
    /// top one alone) in Z3 (pc-captures/tonight SAPSAVES26, 2026-12-23): the section record in the I's material with its own
    /// sizes 0 but the total depth and width, and its parts in the record's list: the I (type 1, its place and three yield
    /// stresses, 0 for the material's own), the top plate (2) and the bottom plate (3). The steel I <paramref name="like"/>
    /// itself is the record copied. The properties are the row's.</summary>
    public void AddCoverPlatedSection(string name, string like, (double Top, double Web, double Bottom) fy, CoverPlate? top, CoverPlate? bottom, IReadOnlyDictionary<string, double> fields, long? color = null)
    {
        Unlocked();
        var sections = List("FrameSections");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        if (top is null && bottom is null) throw Refused($"Cover Plated I {name} with no cover plate");
        var place = sections.FindIndex(s => s.Field("Name")?.Text == like);
        if (place < 0) throw new InvalidDataException($"The model has no frame section {like}.");
        var sibling = sections[place];
        if (!Is(sibling, "SECTIONARRAY", 7) || sibling.Field("Shape")!.Number != 1 || sibling.Field("Concrete")?.Class is not null) throw Refused($"Cover Plated I {name} on {like}, which is not a steel I section");
        if (Model.Layouts.Of("S_BuiltUpItem", 1, ProvenVersion) is null) throw NoTemplate("a Cover Plated I's part");
        var section = Clone(sibling);
        var f = section.Items!;
        SetText(section.Field("Name")!, name);
        SetText(f[1], "");
        SetText(section.Field("Notes")!, "");
        SetText(section.Field("LibraryFile")!, "");
        SetText(section.Field("FileSection")!, "");
        section.Field("Shape")!.Number = 23;
        foreach (var at in Enumerable.Range(11, 16).Concat(Enumerable.Range(27, 28)).Append(62).Append(63)) if (f[at].Kind == Kind.Double) SetDouble(f[at], 0);
        for (var at = 77; at <= 79 && at < f.Count; at++) if (f[at].Kind is Kind.Int32 or Kind.Int16 or Kind.Byte) f[at].Number = 0;
        foreach (var (field, value) in fields)
            SetDouble(int.TryParse(field, NumberStyles.Integer, CultureInfo.InvariantCulture, out var at) ? f[at] : section.Field(field) ?? throw NoTemplate($"a section's {field}"), value);
        foreach (var m in section.Field("Modifiers")?.Items ?? []) if (m.Kind == Kind.Double) SetDouble(m, 1);
        if (section.Field("TimeDependent") is { Items: { Count: 4 } time } && time[1].Kind == Kind.Double) { time[0].Number = 0; SetDouble(time[1], 0.25); SetDouble(time[2], 1); SetDouble(time[3], 1); }
        Value Part(int type)
        {
            var part = Blank("S_BuiltUpItem", 1);
            part.Field("Type")!.Number = type;
            return part;
        }
        long Material(string material) => sections.Count >= 0 && List("Materials").FindIndex(m => m.Field("Name")?.Text == material) is >= 0 and var m ? m + 1 : throw new InvalidDataException($"The model has no material {material}.");
        var items = new List<Value> { Part(1) };
        items[0].Field("Section")!.Number = place + 1;
        SetDouble(items[0].Field("FyTop")!, fy.Top); SetDouble(items[0].Field("FyWeb")!, fy.Web); SetDouble(items[0].Field("FyBottom")!, fy.Bottom);
        foreach (var (type, plate) in new[] { (2, top), (3, bottom) })
            if (plate is not null)
            {
                if (plate.Width <= 0 || plate.Thick <= 0) throw Refused($"a cover plate {N(plate.Width)} x {N(plate.Thick)}");
                var part = Part(type);
                SetDouble(part.Field("Thick")!, plate.Thick); SetDouble(part.Field("Width")!, plate.Width);
                part.Field("Material")!.Number = Material(plate.Material);
                items.Add(part);
            }
        var bridge = section.Field("Bridge") ?? throw NoTemplate("a section's list of parts");
        bridge.Field("HasParts")!.Number = 1;
        bridge.Field("PartCount")!.Number = items.Count;
        var list = bridge.Field("Parts")!;
        list.Rows = items.Count; list.Items = items;
        if (color is { } c) section.Field("Color")!.Number = c;
        sections.Add(section);
        Recount("FrameSections");
    }

    /// <summary>A doubly symmetric I's I22, Z22 and Z33 in SAP2000's own arithmetic, to the last bit on FSEC1 (pile, 26.3)
    /// and P19c's CPM-W10 (pc-captures/sap-forms/P19, 2026-12-16): I22 = (2 b³ tf + hw tw³)/12, Z22 = (d tw² + 2 (tf b² -
    /// tf tw²))/4, Z33 = tw d²/4 + (b - tw) tf (d - tf), hw = d - 2 tf.</summary>
    public static (double I22, double Z22, double Z33) SapSymmetricI(double d, double b, double tf, double tw)
    {
        var hw = d - 2 * tf;
        return ((2 * (b * b * b * tf) + hw * tw * tw * tw) / 12, (d * tw * tw + 2 * (tf * b * b - tf * tw * tw)) / 4, tw * d * d / 4 + (b - tw) * tf * (d - tf));
    }

    /// <summary>One span of a steel joist's capacity table (SAP2000's table 11).</summary>
    public readonly record struct JoistCapacity(double SpanLength, double TLCap, double LLDeflCap, double I33);

    /// <summary>Adds a steel joist, as Define > Frame Sections > Steel Joist saved JST1 (Standard, P1) and CPM-JENV (Envelope, P4)
    /// in SAP2000 26.3 (2026-12-14), and DJ seven in one file (2026-12-23). Two records: a section record (a copy of a steel
    /// section with shape 15, the joist's material, field 6 its place in the joist list, the depth in T3, every other dimension
    /// and property 0 but I33 = the analysis I33 and J = I22 = a thousandth of it, the centre field 40 0, the bridge flags,
    /// field 74 and fields 77 to 79 0, no tendon layout, notional size 1) and a joist record in the joist list (type 1 Standard
    /// or 2 Envelope, depth, unit weight, analysis I33, colour, the spans and the capacities).</summary>
    public void AddJoistSection(string name, string material, double depth, double unitWeight, double analysisI33, IReadOnlyList<JoistCapacity> capacities, long color = 16776960,
        (double MomCap, double ShearCap, double MinSpan, double MaxSpan)? envelope = null)
    {
        Unlocked();
        var sections = List("FrameSections");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        if (depth <= 0 || unitWeight < 0 || analysisI33 <= 0) throw Refused($"a joist {N(depth)} deep of unit weight {N(unitWeight)} and I33 {N(analysisI33)}");
        if (envelope is null && (capacities.Count == 0 || capacities.Any(c => c.SpanLength <= 0))) throw Refused($"joist {name} with no span in its capacity table");
        if (envelope is { } ev && (ev.MinSpan <= 0 || ev.MaxSpan < ev.MinSpan)) throw Refused($"envelope joist {name} with spans {N(ev.MinSpan)} to {N(ev.MaxSpan)}");
        var mat = List("Materials").FindIndex(m => m.Field("Name")?.Text == material);
        if (mat < 0) throw new InvalidDataException($"The model has no material {material}.");
        if (Model.Layouts.Of("JOISTDATAARRAY", 1, ProvenVersion) is null || Model.Layouts.Of("JOISTCAPACITYARRAY", 1, ProvenVersion) is null)
            throw NoTemplate("a steel joist record");
        // Like any steel section, or SAP2000's own I record in a file with none.
        if (sections.Any(s => s.Class == "SECTIONARRAY" && s.Format != 7)) throw Refused($"a new steel joist {name} in a file whose sections are not SAP2000 26.3's record");
        var sibling = sections.FirstOrDefault(s => Is(s, "SECTIONARRAY", 7) && s.Field("Concrete")?.Class is null && s.Field("Shape")!.Number is 1 or 6 or 7);
        if (sibling is null) { sibling = Model.Layouts.ReadRecord(ISectionSeed, ProvenVersion); SetMaterialOf(sibling, material); }
        var section = Clone(sibling);
        var f = section.Items!;
        SetText(section.Field("Name")!, name);
        SetText(f[1], "");
        SetText(section.Field("Notes")!, "");
        SetText(section.Field("LibraryFile")!, "");
        SetText(section.Field("FileSection")!, "");
        section.Field("Material")!.Number = mat + 1;
        f[6].Number = (root.Field("Joists")?.Items?.Count ?? 0) + 1; // the joist's place in the joist list (DJ: 1 to 7)
        section.Field("Shape")!.Number = 15;
        // T2 is SAP2000's own 0.127 m, whatever the depth, in a file with no steel section too (J1, DJ, NPQ10C J3); every other size and property is 0.
        for (var at = 11; at <= 54; at++) if (at != 12 && f[at].Kind == Kind.Double) SetDouble(f[at], 0);
        SetDouble(section.Field("T2")!, 0.127 * SapPushover.Metre(SdbModel.Units.GetValueOrDefault(root.Field("StartUp")?.Items?[0].Number ?? 0) ?? ""));
        SetDouble(section.Field("T3")!, depth);
        SetDouble(section.Field("I33")!, analysisI33);
        SetDouble(section.Field("J")!, analysisI33 / 1000);
        SetDouble(section.Field("I22")!, analysisI33 / 1000);
        SetDouble(section.Field("Cw")!, 0);
        foreach (var m in section.Field("Modifiers")?.Items ?? []) if (m.Kind == Kind.Double) SetDouble(m, 1);
        foreach (var b in section.Field("Bridge")?.Items ?? []) if (b.Kind is Kind.Int32 or Kind.Int16 or Kind.Byte) b.Number = 0;
        var time = section.Field("TimeDependent") ?? throw NoTemplate("a section's time-dependent record");
        if (time.Items is not { Count: 4 } t || t[1].Kind != Kind.Double) throw NoTemplate("a section's notional size");
        t[0].Number = 0; SetDouble(t[1], 1); SetDouble(t[2], 1); SetDouble(t[3], 1);
        if (f.Count > 74 && f[74].Kind is Kind.Int32 or Kind.Int16 or Kind.Byte) f[74].Number = 0;
        if (section.Field("Tendons") is { } tendons) { tendons.Items = null; tendons.Rows = 0; tendons.Columns = 0; }
        for (var at = 77; at <= 79 && at < f.Count; at++) if (f[at].Kind is Kind.Int32 or Kind.Int16 or Kind.Byte) f[at].Number = 0;
        section.Field("Color")!.Number = color;

        var joist = Blank("JOISTDATAARRAY", 1);
        var j = joist.Items!;
        SetText(joist.Field("Name")!, name);
        // 5 in every joist of every save, whatever its material; the material's own place comes later (1 in P1, P4 and DJ, 3 in NPQ10C J3, 2026-12-31).
        j[1].Number = 5;
        // Envelope (P4 CPM-JENV): type 2, its capacities and spans, no capacity list (NumCapacities 0).
        joist.Field("JoistType")!.Number = envelope is null ? 1 : 2;
        SetDouble(joist.Field("Depth")!, depth);
        SetDouble(joist.Field("UnitWt")!, unitWeight);
        j[6].Number = mat + 1;
        joist.Field("Color")!.Number = color;
        SetDouble(joist.Field("AnalysisI33")!, analysisI33);
        if (envelope is { } env)
        {
            SetDouble(joist.Field("MinSpan")!, env.MinSpan);
            SetDouble(joist.Field("MaxSpan")!, env.MaxSpan);
            SetDouble(joist.Field("MomCap")!, env.MomCap);
            SetDouble(joist.Field("ShearCap")!, env.ShearCap);
            j[^1].Number = 1;
            sections.Add(section);
            Recount("FrameSections");
            List("Joists", create: true).Add(joist);
            Recount("Joists");
            return;
        }
        SetDouble(joist.Field("MinSpan")!, capacities.Min(c => c.SpanLength));
        SetDouble(joist.Field("MaxSpan")!, capacities.Max(c => c.SpanLength));
        joist.Field("NumCapacities")!.Number = capacities.Count;
        var list = joist.Field("Capacities")!;
        list.Items = [];
        foreach (var c in capacities)
        {
            var cap = Blank("JOISTCAPACITYARRAY", 1);
            SetDouble(cap.Field("SpanLength")!, c.SpanLength);
            SetDouble(cap.Field("TLCap")!, c.TLCap);
            SetDouble(cap.Field("LLDeflCap")!, c.LLDeflCap);
            SetDouble(cap.Field("I33")!, c.I33);
            list.Items.Add(cap);
        }
        Count(list);
        j[^1].Number = 1;
        sections.Add(section);
        Recount("FrameSections");
        List("Joists", create: true).Add(joist);
        Recount("Joists");
    }

    /// <summary>Changes a steel joist: <paramref name="add"/> makes it anew under another name, and both its records take the old
    /// ones' places (frames name a section by its place), with the old one's GUID, notes and modifiers.</summary>
    public void ChangeJoist(string name, Action<string> add)
    {
        Unlocked();
        var (sections, joists) = (List("FrameSections"), List("Joists"));
        var (old, at) = (sections.FirstOrDefault(s => s.Field("Name")?.Text == name), joists.FindIndex(j => j.Field("Name")?.Text == name));
        if (old is null || at < 0) throw new InvalidDataException($"The model has no steel joist {name}.");
        var (guid, notes) = (old.Items![1].Text, old.Field("Notes")!.Text);
        var modifiers = old.Field("Modifiers")!.Items!.Select(v => v.Double).ToArray();
        var temp = "\u0001" + name;
        add(temp);
        ReplaceFrameSection(name, temp, modifiers);
        var made = sections.First(s => s.Field("Name")?.Text == name);
        SetText(made.Items![1], guid);
        SetText(made.Field("Notes")!, notes);
        made.Items[6].Number = at + 1;
        var joist = joists[^1];
        joists.RemoveAt(joists.Count - 1);
        SetText(joist.Field("Name")!, name);
        joists[at] = joist;
        Recount("Joists");
    }

    /// <summary>A solid circle's properties as SAP2000 keeps them (x019): shear areas are 0.9 of the area.</summary>
    public static IReadOnlyList<(string Field, double Value)> CircleProperties(double d)
    {
        var area = Math.PI * d * d / 4;
        var i = Math.PI * Math.Pow(d, 4) / 64;
        var s = Math.PI * Math.Pow(d, 3) / 32;
        return
        [
            ("T3", d), ("T2", d), ("Area", area), ("J", Math.PI * Math.Pow(d, 4) / 32), ("I33", i), ("I22", i), ("As2", 0.9 * area), ("As3", 0.9 * area),
            ("Z33", d * d * d / 6), ("Z22", d * d * d / 6), ("R33", d / 4), ("R22", d / 4),
            ("S33Top", s), ("S33Bot", s), ("S22Left", s), ("S22Right", s),
        ];
    }

    /// <summary>A rectangle's properties as SAP2000 keeps them, depth d (along 2) and width b (along 3).</summary>
    public static IReadOnlyList<(string Field, double Value)> RectangleProperties(double d, double b)
    {
        var area = d * b;
        double s = Math.Max(d, b), t = Math.Min(d, b);
        var j = s * Math.Pow(t, 3) / 3 - 0.21 * Math.Pow(t, 4) + 0.0175 * Math.Pow(t, 8) / Math.Pow(s, 4);
        var i33 = b * Math.Pow(d, 3) / 12;
        var i22 = d * Math.Pow(b, 3) / 12;
        return
        [
            ("T3", d), ("T2", b), ("Area", area), ("J", j), ("I33", i33), ("I22", i22), ("As2", 5 * b * d / 6), ("As3", 5 * b * d / 6), // in this order: x017's 0.7 x 0.3 gives 0.17499999999999996
            ("Z33", b * d * d / 4), ("Z22", d * b * b / 4), ("R33", Math.Sqrt(i33 / area)), ("R22", Math.Sqrt(i22 / area)),
            ("S33Top", i33 / (d / 2)), ("S33Bot", i33 / (d / 2)), ("S22Left", i22 / (b / 2)), ("S22Right", i22 / (b / 2)),
        ];
    }

    /// <summary>The name of a frame section of the model, for a frame that is given its own after it is drawn.</summary>
    internal string AnyFrameSection() => List("FrameSections").Select(s => s.Field("Name")?.Text).FirstOrDefault(n => n is { Length: > 0 }) ?? throw NoTemplate("a frame section");

    int SectionPlace(string section)
    {
        var sections = List("FrameSections");
        var at = sections.FindIndex(s => s.Field("Name")?.Text == section);
        return at >= 0 ? at + 1 : section == "None" ? 0 /* SAP2000's None (P1: frame 1011) */ : throw new InvalidDataException($"The model has no frame section {section}.");
    }

    int ShellSectionPlace(string section)
    {
        var sections = List("ShellSections");
        var at = sections.FindIndex(s => s.Field("Name")?.Text == section);
        return at >= 0 ? at + 1 : section == "None" ? 0 : throw new InvalidDataException($"The model has no area section {section}.");
    }

    // ---------------------------------------------------------------- loads

    /// <summary>Deletes a load pattern, as LoadPatterns.Delete does once nothing uses it (sap-cmd4 F01 pile, F02 Model-B,
    /// Ahmed 2026-12-06: Wind pattern CPM-W added second, its case deleted, then the pattern): the patterns after it move up
    /// one place, each keeping its own 0-based place, and every load list that names a pattern by place points one lower,
    /// the same lists <see cref="AddLoadPattern"/> renumbers. A pattern a load case, a load or a mass source still uses is
    /// refused (SAP2000 refuses it too: sap-writer x024, LIVE used by case LIVE).</summary>
    public void DeleteLoadPattern(string name)
    {
        Unlocked();
        var patterns = List("LoadPatterns");
        var p = patterns.FindIndex(x => x.Field("Name")?.Text == name);
        if (p < 0) throw new InvalidDataException($"The model has no load pattern {name}.");
        if (patterns.Count == 1) throw Refused($"deleting load pattern {name}, the model's only one");
        if (!Is(patterns[p], "LOADPATTERNARRAY", 3)) throw Refused($"deleting load pattern {name}, a {patterns[p].Class} of format {patterns[p].Format}");
        var place = p + 1;
        // Every field that names a pattern by place: (field, whether it is this pattern's place, then lower it if after).
        var places = new List<Value>();
        void Collect(Value v)
        {
            if (v.Items is null) return;
            foreach (var item in v.Items)
            {
                if (item.Name == "LoadPattern" && item.Items is null && item.Kind is Kind.Int32 && v.Field("LoadType") is not { Number: not (1 or 5) }) places.Add(item); // an acceleration keeps its direction there (P16a)
                Collect(item);
            }
        }
        foreach (var list in new[] { "LoadCases", "FrameDistributedLoads", "FramePointLoads", "AreaUniformLoads", "AreaPressureLoads", "SolidPressureLoads", "SolidPorePressureLoads", "AreaPorePressureLoads", "AreaRotateLoads", "AreaWindLoads" }) if (root.Field(list) is { } l) Collect(l);
        foreach (var l in new[] { "JointForceLoads", "JointGroundDisplacements", "FrameGravityLoads", "AreaGravityLoads", "SolidGravityLoads", "AreaUniformToFrameLoads", "LinkGravityLoads", "LinkDeformationLoads", "LinkTargetForceLoads", "SolidStrainLoads", "AreaStrainLoads", "FrameStrainLoads", "FrameDeformationLoads", "FrameTargetForceLoads", "TendonForceLoads" }.SelectMany(n => root.Field(n)?.Items ?? []))
            if (l.Field("Pattern") is { Kind: Kind.Int32 } f) places.Add(f);
        foreach (var (list, at) in new[] { ("FrameTemperatureLoads", 2), ("AreaTemperatureLoads", 2), ("SolidTemperatureLoads", 2) })
            foreach (var l in root.Field(list)?.Items ?? [])
                if (l.Items is { } f && f.Count > at && f[at].Kind is Kind.Int32) places.Add(f[at]);
        places.AddRange(StagedPatterns());
        foreach (var source in root.Field("MassSources")?.Items ?? [])
            foreach (var m in source.Field("LoadPatterns")?.Items ?? []) places.Add(m);
        if (places.Any(v => v.Number == place)) throw Refused($"deleting load pattern {name}, which a load case, a load or a mass source still uses");
        foreach (var v in places) if (v.Number > place) v.Number--;
        // Its auto wind goes with it and the later ones move up (X8h of P1, 2026-12-22); an auto seismic load is kept the same way.
        if (patterns[p].Items![5].Bytes is { Length: 8 } auto)
            foreach (var (wind, list) in new[] { (true, "AutoWindLoads"), (false, "AutoSeismicLoads") })
            {
                int Place(byte[] b) => BitConverter.ToInt32(b, wind ? 4 : 0);
                var at = Place(auto);
                if (at <= 0) continue;
                var loads = List(list);
                if (at > loads.Count) throw NoTemplate($"load pattern {name}'s auto load {at}");
                loads.RemoveAt(at - 1);
                Recount(list);
                foreach (var other in patterns.Where(o => o != patterns[p]))
                    if (other.Items![5].Bytes is { Length: 8 } b && Place(b) > at)
                    {
                        var moved = (byte[])b.Clone();
                        BitConverter.GetBytes(Place(b) - 1).CopyTo(moved, wind ? 4 : 0);
                        other.Items[5].Bytes = moved;
                    }
            }
        patterns.RemoveAt(p);
        for (var k = 0; k < patterns.Count; k++) patterns[k].Items![PatternPlace].Number = k;
        AutoLoadPlaces();
        Recount("LoadPatterns");
    }

    /// <summary>Adds a load pattern of the same kind as another (its design type and self weight), with the linear static
    /// case of the same name SAP2000 adds with it (the series added LL2 like LIVE). SAP2000 puts a new pattern second, right
    /// after the first (LL2 after DEAD; then AAA and ZZZ each second in series 2), and every pattern after it moves down
    /// one: so each pattern's own place, each case load's and line load's pattern and each mass source's patterns are
    /// renumbered. The new case goes after the last case.</summary>
    /// <param name="designType">Another design type for the new pattern: Live (3) or Other (8), from a pattern of one of
    /// those (series 2 added ZZZ as Other; it differs from a Live pattern only in its type, and its case in two codes).</param>
    public void AddLoadPattern(string name, string like, long? designType = null)
    {
        Unlocked();
        var patterns = List("LoadPatterns");
        var cases = List("LoadCases");
        if (patterns.Any(p => p.Field("Name")?.Text == name)) throw Refused($"a second load pattern named {name}");
        if (cases.Any(c => c.Field("Name")?.Text == name)) throw Refused($"a load pattern named {name}, which a load case is named already");
        // big-test Model-B E01 (2026-12-05): in a model with automatic multi-step wind, SAP2000 lists the generated step
        // patterns ("W0+ve(1/12)") after the engineer's own, and joint loads name them by place. The first try left the
        // joint loads' places as they were, so SAP2000 showed them under the next step's name; every load list that names
        // a pattern by place is renumbered below, joint forces, frame point and temperature loads included (Ahmed
        // 2026-12-05: no refusals).
        var template = patterns.FirstOrDefault(p => p.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no load pattern {like}.");
        if (!Is(template, "LOADPATTERNARRAY", 3)) throw Refused($"a load pattern like {like}, a {template.Class} of format {template.Format}");
        var templatePlace = patterns.IndexOf(template) + 1;
        var type = designType ?? template.Field("DesignType")!.Number;
        var likeType = template.Field("DesignType")!.Number;
        // sap-cmd C02 to C05 (Ahmed 2026-12-06): a Quake (5) or Wind (6) pattern with no auto lateral load, in a model with
        // none of that type, differs from an Other one only in its type, its two fields after the auto load ones and its case.
        var lateral = type is 5 or 6;
        // P16a (2026-12-16): a Prestress (34) pattern by LoadPatterns.Add differs from the pile's Live one only in its
        // type, its two fields after the auto load ones, its place and its case's codes.
        if (type != likeType && !(type is 2 or 3 or 8 && likeType is 2 or 3 or 8) && !((lateral || type == 34 || NewTypes.Contains(type)) && likeType is 3 or 8) && likeType != 1)
            throw Refused($"a load pattern of design type {type} made from {like}; only Super Dead (2), Live (3) and Other (8) from one another, and Quake (5), Wind (6) and Prestress (34) from Live or Other, were in the saves");
        // Its case by its name, or, for a pattern renamed in this same save (SAP2000's DEAD made SELF), the one that has that pattern alone.
        var caseTemplate = cases.OrderBy(c => c.Field("Name")?.Text == like ? 0 : 1).FirstOrDefault(c => Is(c, "ANALYSISCASEARRAY", 9) && c.Field("NumLoads")?.Number == 1
                && c.Field("Loads")?.Items is [{ } load] && load.Field("LoadPattern")?.Number == templatePlace && load.Field("LoadType")?.Number == 1)
            ?? throw NoTemplate($"the linear static case of load pattern {like}");

        // Patterns are referred to by place: every reference past the first moves down one.
        void Renumber(Value v)
        {
            if (v.Items is null) return;
            foreach (var item in v.Items)
            {
                // Only a load of a pattern (LoadType 1, or 5 in a displacement inertia spectrum): a response spectrum's acceleration load (2) keeps its direction
                // there (P16a, 2026-12-16: CPM-RSU2's U2 stayed 2 when SAP2000 added CPM-PT8 in place 2).
                if (item.Name == "LoadPattern" && item.Items is null && item.Kind is Kind.Int32 && item.Number >= 2 && v.Field("LoadType") is not { Number: not (1 or 5) }) item.Number++;
                Renumber(item);
            }
        }
        foreach (var list in new[] { "LoadCases", "FrameDistributedLoads", "FramePointLoads", "AreaUniformLoads", "AreaPressureLoads", "SolidPressureLoads", "SolidPorePressureLoads", "AreaPorePressureLoads", "AreaRotateLoads", "AreaWindLoads" }) if (root.Field(list) is { } l) Renumber(l);
        // Joint forces name their pattern in "Pattern"; temperature loads in their 3rd field.
        foreach (var l in new[] { "JointForceLoads", "JointGroundDisplacements", "FrameGravityLoads", "AreaGravityLoads", "SolidGravityLoads", "AreaUniformToFrameLoads", "LinkGravityLoads", "LinkDeformationLoads", "LinkTargetForceLoads", "SolidStrainLoads", "AreaStrainLoads", "FrameStrainLoads", "FrameDeformationLoads", "FrameTargetForceLoads", "TendonForceLoads" }.SelectMany(n => root.Field(n)?.Items ?? []))
            if (l.Field("Pattern") is { Kind: Kind.Int32 } f && f.Number >= 2) f.Number++;
        foreach (var (list, at) in new[] { ("FrameTemperatureLoads", 2), ("AreaTemperatureLoads", 2), ("SolidTemperatureLoads", 2) })
            foreach (var l in root.Field(list)?.Items ?? [])
                if (l.Items is { } f && f.Count > at && f[at].Kind is Kind.Int32 && f[at].Number >= 2) f[at].Number++;
        foreach (var p in StagedPatterns()) if (p.Number >= 2) p.Number++;
        foreach (var source in root.Field("MassSources")?.Items ?? [])
            foreach (var p in source.Field("LoadPatterns")?.Items ?? [])
                if (p.Number >= 2) p.Number++;
        var pattern = Fresh(template);
        SetText(pattern.Field("Name")!, name);
        // A new pattern has no notes of its own: the template's are not copied (.SDB thread, pile model, 2026-12-05).
        if (pattern.Field("Notes") is { } notes) SetText(notes, "");
        pattern.Field("DesignType")!.Number = type;
        // A new pattern has no auto lateral load, whatever its template has (field 5: the auto seismic and auto wind
        // places, 0 in every new pattern of P1, 2026-12-14; a copy of a coded pattern took over its load, rerun 2026-12-15).
        if (pattern.Items!.Count <= 5 || pattern.Items[5].Kind != Kind.Double || pattern.Items[5].Bytes.Length != 8) throw NoTemplate($"load pattern {like}'s auto load field");
        pattern.Items[5].Bytes = new byte[8];
        // SAP2000 gives every new pattern 0 in its fields 14 and 15, where the pile model's older patterns keep -1 (sap-cmd
        // C02, C03 Wind and Quake; sap-cmd2 D01 to D03 Live, Other and Super Dead; Model-B's patterns all have 0 there).
        if (pattern.Items!.Count <= 15 || pattern.Items[14].Kind != Kind.Int32 || pattern.Items[15].Kind != Kind.Int32 || pattern.Items[14].Number is not (0 or -1) || pattern.Items[15].Number is not (0 or -1))
            throw NoTemplate($"load pattern {like}'s fields after its auto load ones");
        pattern.Items[14].Number = 0;
        pattern.Items[15].Number = 0;
        patterns.Insert(1, pattern);
        for (var k = 0; k < patterns.Count; k++) patterns[k].Items![PatternPlace].Number = k;
        AutoLoadPlaces();
        Recount("LoadPatterns");
        var place = 2;

        var loadCase = Fresh(caseTemplate);
        FromZero(loadCase);
        SetText(loadCase.Field("Name")!, name);
        SetText(loadCase.Field("Name2")!, name);
        loadCase.Field("Loads")!.Items![0].Field("LoadPattern")!.Number = place;
        var bytes = CaseBytes(loadCase);
        if (BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(CasePlace)) != cases.IndexOf(caseTemplate))
            throw NoTemplate($"load case {like}'s own place in its record");
        // A new case has no run block (the bytes an analysis set in the series: 70 to 79 and 100 to 103; LL2, and
        // NLSTAT added after an analysis) and its own place.
        Array.Clear(bytes, CaseHasResults, CaseRunEnd - CaseHasResults);
        Array.Clear(bytes, CaseRunId, 4);
        var codes = CaseCodes.TryGetValue(type, out var known) ? known : throw NoTemplate($"the case codes of design type {type}");
        if (BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(CaseType)) != CaseCodes[template.Field("DesignType")!.Number].Type)
            throw NoTemplate($"load case {like}'s design type in its record");
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CaseType), (int)codes.Type);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CaseType2), (int)codes.Second);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(CasePlace), cases.Count);
        if (lateral) NewLateralCase(loadCase);
        // SAP2000's own new cases of these types have 1 in field 5, also where the model's others have 0 (NPQ12 W1, 2026-12-31).
        else if (NewTypes.Contains(type) && loadCase.Items is { Count: > 5 } own && own[5] is { Kind: Kind.Int32, Number: 0 }) own[5].Number = 1;
        NewLimitStateEntries(type, cases.Count);
        cases.Add(loadCase);
        Recount("LoadCases");
    }

    /// <summary>Adds a Prestress load pattern (design type 34) as SAP2000 26.3's table import adds one (P15f: CPM-PT1,
    /// Prestress, self weight 0, on the pile model, pc-captures/sap-forms/P15, 2026-12-15): after the last pattern, with
    /// its own place, no notes, field 14 = 0 and field 15 = -1, and no load case (the import made none). Copied from any
    /// pattern with no auto load whose other fields are the ones P15f's record has.</summary>
    public void AddPrestressPattern(string name, double selfWeight)
    {
        Unlocked();
        var patterns = List("LoadPatterns");
        if (patterns.Any(p => p.Field("Name")?.Text == name)) throw Refused($"a second load pattern named {name}");
        if (List("LoadCases").Any(c => c.Field("Name")?.Text == name)) throw Refused($"a load pattern named {name}, which a load case is named already");
        static bool Plain(Value p) => Is(p, "LOADPATTERNARRAY", 3) && p.Items is { Count: 20 } f
            && Enumerable.Range(4, 7).Append(13).All(k => f[k].Kind == Kind.Double && f[k].Bytes.Length == 8 && f[k].Bytes.All(b => b == 0))
            && f[11] is { Kind: Kind.Byte, Number: 0 } && f[12].Kind == Kind.Double && f[14].Kind == Kind.Int32 && f[15].Kind == Kind.Int32
            && f[16] is { Kind: Kind.Int32, Number: 0 } && f[17] is { Kind: Kind.Int32, Number: 1 } && f[18] is { Kind: Kind.Byte, Number: 0 } && f[19].Kind == Kind.Int32;
        var template = patterns.FirstOrDefault(p => Plain(p) && p.Field("DesignType")?.Number == 34) ?? patterns.FirstOrDefault(Plain)
            ?? throw NoTemplate("a load pattern with no auto load, as P15f's Prestress pattern is");
        var pattern = Fresh(template);
        SetText(pattern.Field("Name")!, name);
        if (pattern.Field("Notes") is { } notes) SetText(notes, "");
        pattern.Field("DesignType")!.Number = 34;
        BinaryPrimitives.WriteDoubleLittleEndian(pattern.Items![12].Bytes, selfWeight);
        pattern.Items[14].Number = 0;
        pattern.Items[15].Number = -1;
        pattern.Items[PatternPlace].Number = patterns.Count;
        patterns.Add(pattern);
        Recount("LoadPatterns");
    }

    /// <summary>What SAP2000 26.3 writes for the new case of a Quake or Wind pattern beyond the copy (sap-cmd C02 to C05):
    /// field 5 is 1 and byte 238 of its solution control 0 (Model-B's cases have 0 and 1 there, the pile's already 1 and 0).</summary>
    static void NewLateralCase(Value loadCase)
    {
        if (loadCase.Items is not { Count: > 5 } f || f[5].Kind != Kind.Int32 || f[5].Number is not (0 or 1)) throw NoTemplate("the new case's field 5");
        var control = loadCase.Field("SolutionControl")?.Items is [{ Kind: Kind.Raw } raw] && raw.Bytes.Length == 257 && raw.Bytes[238] is 0 or 1 ? raw.Bytes : throw NoTemplate("the new case's solution control");
        f[5].Number = 1;
        control[238] = 0;
    }

    /// <summary>What each design limit state gets for a new case, by the pattern's design type: SAP2000 adds an entry of
    /// 0 and this choice to every limit state whose case list holds every case, in the first limit state (1) and the
    /// second (2). Live and Super Dead 2 and 2, Other 0 and 0, Quake and Wind 2 and 0 (pile model: sap-cmd C02, C03 and
    /// sap-cmd2 D01 to D03, Ahmed 2026-12-06). A new Dead pattern's was not in a save: it gets 2 and 2, as the pile model's own DEAD has.
    /// Any other type gets Other's, so that no save is refused for it (Ahmed 2027-01-02); both are named as not proven.</summary>
    static readonly Dictionary<long, (long First, long Second)> LimitStateChoices = new() { [2] = (2, 2), [3] = (2, 2), [5] = (2, 0), [6] = (2, 0), [8] = (0, 0), [34] = (0, 0),
        [4] = (2, 2), [7] = (2, 2), [11] = (2, 2), [10] = (0, 0), [12] = (0, 0) }; // Snow, Temperature and Roof Live opened and kept (F03, 2026-12-31), Notional too (NPQ12 T5)

    /// <summary>Adds the new case's entry to each design limit state that lists every case (an empty list is left as it
    /// is, as on Model-B). Anything else there is refused.</summary>
    void NewLimitStateEntries(long designType, int casesBefore, long? given = null)
    {
        var states = new List<(Value State, Value Count, List<Value> List, long Choice)>();
        foreach (var options in root.Field("ComboOptions")?.Items ?? [])
            foreach (var state in options.Field("LimitStates")?.Items ?? [])
            {
                if (state.Field("CaseSelection") is not { } selection || state.Items is not { Count: > 2 } sf || sf[2].Kind != Kind.Int32) throw NoTemplate("a design limit state's case list");
                var list = selection.Items ?? [];
                if (list.Count == 0 && sf[2].Number == 0) continue;
                if (list.Count != casesBefore || sf[2].Number != casesBefore || sf[0].Number is not (1 or 2)
                    || list[0] is not { Class: "S_ComboLoadCaseSelectionState", Format: 1, Items.Count: 2 })
                    throw NoTemplate("a design limit state's case list as the saves showed it");
                long choice;
                if (given is { } g) choice = g;
                else if (LimitStateChoices.TryGetValue(designType, out var choices)) choice = sf[0].Number == 1 ? choices.First : choices.Second;
                // A type no save showed (Dead): the choice the limit state already gives every case of a pattern of that
                // type in this model, when they all agree. It holds for each type a save did show (pile model: DEAD and
                // Live 2, the Other patterns 0, in both limit states; button test P01 BTN DEAD, 2026-12-06).
                else if (SameTypeChoices(list, designType) is [var only]) choice = only;
                else
                {
                    choice = designType == 1 ? 2 : 0;
                    NotProven($"the design limit states' choice for a new case of a pattern of design type {designType}");
                }
                states.Add((state, sf[2], list, choice));
            }
        foreach (var (state, count, list, choice) in states)
        {
            var entry = Clone(list[0]);
            entry.Items![0].Number = 0;
            entry.Items[1].Number = choice;
            list.Add(entry);
            count.Number = list.Count;
            Count(state.Field("CaseSelection")!);
        }
    }

    /// <summary>The distinct choices a limit state's case list gives the linear static cases of one pattern each of a design
    /// type (the list holds one entry per case, in the cases' order).</summary>
    List<long> SameTypeChoices(List<Value> list, long designType)
    {
        var cases = List("LoadCases"); var patterns = List("LoadPatterns");
        var found = new SortedSet<long>();
        for (var k = 0; k < list.Count && k < cases.Count; k++)
        {
            if (list[k].Items is not [{ Number: 0 }, { } choice]) continue;
            if (cases[k].Field("NumLoads")?.Number != 1 || cases[k].Field("Loads")?.Items is not [{ } load] || load.Field("LoadType")?.Number != 1) continue;
            if (load.Field("LoadPattern")?.Number is not { } place || place < 1 || place > patterns.Count) continue;
            if (patterns[(int)place - 1].Field("DesignType")?.Number == designType) found.Add(choice.Number);
        }
        return [.. found];
    }

    /// <summary>Adds a line load on a frame in a load pattern, from relative distance a to b, in global X (4), Y (5) or
    /// gravity (10), or a line moment about the frame's local 2 axis (sap-vars v050), after the last line load (the series: 5 kN/m gravity on frame 31 in LL2, the whole length). The record
    /// is copied from a line load in one of those directions in the model, or in the shapes file when the model has none:
    /// SAP2000 writes the same fields around the direction for all three (the series' gravity load and the real pile
    /// model's X loads).</summary>
    public void AddFrameLoad(string frame, string pattern, double valueA, double? valueB = null, double relA = 0, double relB = 1, long direction = Gravity, bool moment = false, string system = "GLOBAL")
    {
        // Forces in global X (4), Y (5), Z (6, big test Model-B) and gravity (10) and a moment about local 2 were in the files. The other
        // directions have the numbers the area loads have (sap-cmd2 D07 to D12), and another system its place in the model's list.
        if (direction is < 1 or > 11) throw Refused($"a line {(moment ? "moment" : "load")} in direction {direction}");
        Unlocked();
        var frames = List("Frames");
        var patterns = List("LoadPatterns");
        var f = Find(frames, FName, frame, "frame", "S_LINEOBJECTS", 4);
        var p = patterns.FindIndex(x => x.Field("Name")?.Text == pattern);
        if (p < 0) throw new InvalidDataException($"The model has no load pattern {pattern}.");
        if (relA < 0 || relB > 1 || relA >= relB) throw Refused($"a line load from {N(relA)} to {N(relB)} of the length");
        var loads = List("FrameDistributedLoads", create: true);
        // big-test pile P15: a further load on a frame that has some in the same pattern (SetLoadDistributed with Replace
        // False) is added at the end of the list, as any other line load is.
        static bool Fits(Value l) => Is(l, "TYFDLoad", 1) && l.Field("Direction")?.Number is >= 1 and <= 11;
        var template = loads.LastOrDefault(Fits) ?? Shapes("FrameDistributedLoads").LastOrDefault(Fits);
        Value load;
        if (template is not null) load = Fresh(template);
        else
        {
            // big-test D01 (Model-B, which has no line load): the record built from its layout, as SAP2000 saved it.
            load = Blank("TYFDLoad", 1);
            load.Items![0].Number = 1;
            SetText(load.Field("Guid")!, Guid.NewGuid().ToString("D"));
        }
        load.Field("Frame")!.Number = frames.IndexOf(f) + 1;
        load.Field("LoadPattern")!.Number = p + 1;
        load.Field("Direction")!.Number = direction;
        // Field 1 is the system (1 global, -1 the frame's own) and field 5 a force (1) or a moment (2): sap-vars v049, v050.
        load.Items![1].Number = LoadSystem(direction, system);
        load.Items![5].Number = moment ? 2 : 1;
        SetDouble(load.Field("RelDistA")!, relA);
        SetDouble(load.Field("RelDistB")!, relB);
        SetDouble(load.Field("ValueA")!, valueA);
        SetDouble(load.Field("ValueB")!, valueB ?? valueA);
        loads.Add(load);
        Recount("FrameDistributedLoads");
    }

    // ---------------------------------------------------------------- results

    /// <summary>Clears the analysis results the way SAP2000 26.3 does when it unlocks a model (09 to 10 of the series):
    /// each case's "has results" byte 1 to 0 and its run state 0x15 to 0x12, and each combination's run marks (the two
    /// after each case's place, and the one after the case list) to 0. The mesh numbers in joints, frames and areas stay,
    /// as SAP2000 keeps them. A file with no results is left as it is. The solver's files beside the model are removed by
    /// <see cref="DeleteResultFiles"/>.</summary>
    /// <returns>What was changed.</returns>
    public IReadOnlyList<string> ClearResults()
    {
        ClearDesign();
        if (!HasResults) return [];
        var cases = List("LoadCases");
        foreach (var c in cases)
        {
            var bytes = CaseBytes(c);
            if (bytes[CaseHasResults] is not (0 or 1)) throw Refused($"load case {c.Field("Name")?.Text}, whose results mark is {bytes[CaseHasResults]}");
            if (bytes[CaseHasResults] == 1 && bytes[CaseRunState] != RunDone)
                throw Refused($"load case {c.Field("Name")?.Text}, whose run state is 0x{bytes[CaseRunState]:X2}; only 0x15 (run) was in the series");
        }
        var done = 0;
        foreach (var c in cases)
        {
            var bytes = CaseBytes(c);
            if (bytes[CaseHasResults] == 0) continue;
            bytes[CaseHasResults] = 0;
            bytes[CaseRunState] = RunCleared;
            done++;
        }
        var combos = root.Field("Combinations")?.Items ?? [];
        foreach (var combo in combos)
        {
            if (!Is(combo, "COMBOARRAY", 4)) throw Refused($"combination {combo.Field("Name")?.Text}, a {combo.Class} of format {combo.Format}");
            foreach (var entry in combo.Field("Cases")?.Items ?? [])
            {
                if (!Is(entry, "CLARRAY", 1)) throw Refused($"a case of combination {combo.Field("Name")?.Text}, a {entry.Class}");
                entry.Items![3].Number = 0;
                entry.Items[4].Number = 0;
            }
            combo.Items![7].Number = 0;
        }
        return [$"{done} load cases marked not run", $"{combos.Count} combinations marked not run"];
    }

    /// <summary>The concrete design's results go with the analysis: their list, and the last byte of the concrete preferences
    /// that says it is there (0 in every save made before a design, 1 in the DR save after one, 2026-12-24).</summary>
    void ClearDesign()
    {
        Clear("ConcreteDesignResults", "ConcretePreferences", 1);
        // The steel design's list goes the same way; its byte is the one before "has overwrites" (Records.cs, 2026-12-30).
        Clear("SteelDesignResults", "SteelPreferences", 2);
        // And the aluminum and the cold-formed design's (RM and RMEC, 2027-01-02).
        Clear("AluminumDesignResults", "AluminumPreferences", 1);
        Clear("ColdFormedDesignResults", "ColdFormedPreferences", 1);
        // A concrete design also leaves the interaction curves of its columns' drawn sections, and the concrete shell design of each area in the area itself. Both go back
        // to what an area or section never designed holds: nothing, its 52 bytes 0 and one byte more after it (DM of 2027-01-01, the same model before and after its shell design).
        foreach (var section in root.Field("SDSections")?.Items ?? [])
            if (section.Field("InteractionCurves") is { Items: not null } curves) curves.Items = null;
        foreach (var area in root.Field("Areas")?.Items ?? [])
            if (Designed(area) is { Items: { } held } && held.FindIndex(v => v.Name == "ConcreteShellDesign") is var at && held[at].Items is not null
                && held[at - 1] is { Kind: Kind.Raw } had && held[at + 1].Kind == Kind.Otherwise)
            {
                held[at] = new Value { Kind = Kind.GuidRecord, Name = "ConcreteShellDesign", Class = RecordReader.NothingObject };
                had.Bytes = new byte[had.Bytes.Length];
                held[at + 1].Items = [new Value { Kind = Kind.Byte }];
            }

        // The record stands inside the area's hinge record, not in the area's own fields.
        static Value? Designed(Value v) => v.Items is not { } inner ? null : v.Kind == Kind.GuidRecord && v.Field("ConcreteShellDesign") is not null ? v
            : inner.Where(x => x.Kind is Kind.GuidRecord or Kind.Record or Kind.RecordNoFlag).Select(Designed).FirstOrDefault(x => x is not null);

        void Clear(string list, string preferences, int fromEnd)
        {
            if (root.Items!.SelectMany(v => v.Kind == Kind.Group ? v.Items ?? [] : [v]).FirstOrDefault(v => v?.Name == list) is not { Items: not null } results) return;
            results.Items = null;
            root.Field(preferences)!.Items![^1].Bytes[^fromEnd] = 0;
        }
    }

    /// <summary>The solver's files beside a model that SAP2000 deletes when it unlocks it (the series: .K_0, .K_I, .K_J,
    /// .K_M, .msh, .Y, .Y$$, .Y00 to .Y05, .Y_, .Y_1; the .LOG and .OUT stay).</summary>
    public static IReadOnlyList<string> ResultFiles(string modelPath)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(modelPath))!;
        var stem = Path.GetFileNameWithoutExtension(modelPath);
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder, stem + ".*")
            .Where(p => Path.GetFileNameWithoutExtension(p).Equals(stem, StringComparison.OrdinalIgnoreCase))
            .Where(p =>
            {
                var ext = Path.GetExtension(p).TrimStart('.').ToUpperInvariant();
                return ext == "MSH" || ext.StartsWith("K_", StringComparison.Ordinal) || ext == "Y" || ext.StartsWith("Y$", StringComparison.Ordinal)
                    || ext.StartsWith("Y_", StringComparison.Ordinal) || (ext.Length == 3 && ext[0] == 'Y' && char.IsDigit(ext[1]) && char.IsDigit(ext[2]));
            })
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Deletes <see cref="ResultFiles"/> and returns them.</summary>
    public static IReadOnlyList<string> DeleteResultFiles(string modelPath)
    {
        var files = ResultFiles(modelPath);
        foreach (var f in files) File.Delete(f);
        return files;
    }

    static byte[] CaseBytes(Value loadCase)
    {
        var record = loadCase.Field("HystereticDamping");
        if (record is not { Class: "HYSTERETICDAMPINGARRAY", Format: 1 } || record.Items is not [{ Kind: Kind.Raw } raw] || raw.Bytes.Length != CaseRecordLength)
            throw NoTemplate($"load case {loadCase.Field("Name")?.Text}'s run record");
        return raw.Bytes;
    }

    // ---------------------------------------------------------------- shared

    /// <summary>A joint's list of connected objects: kinds (2 a frame, 3 an area) and 1-based places, sorted by kind and
    /// then place (the series put frame 43 before area 1 at joint 12).</summary>
    void Connect(Value joint, int type, int number)
    {
        var f = joint.Items!;
        var (types, numbers) = (f[JTypes], f[JObjects]);
        if (types.Items is null && numbers.Items is null)
        {
            // A joint with nothing connected yet: its lists start with this object, numbers of the kind other joints keep.
            var like = (List("Points").FirstOrDefault(p => p.Items![JTypes].Items is { Count: > 0 } && p.Items[JObjects].Items is { Count: > 0 })
                ?? Shapes("Points").FirstOrDefault(p => p.Items![JTypes].Items is { Count: > 0 } && p.Items[JObjects].Items is { Count: > 0 }))?.Items
                ?? throw NoTemplate("a joint with connected objects");
            types.Items = [Int(like[JTypes].Items![0], type)];
            numbers.Items = [Int(like[JObjects].Items![0], number)];
            Count(types);
            Count(numbers);
            f[JConnected].Number = 1;
            return;
        }
        if (types.Items is null || numbers.Items is null || types.Items.Count != numbers.Items.Count) throw NoTemplate($"joint {f[JName].Text}'s connected objects");
        var at = 0;
        while (at < types.Items.Count && (types.Items[at].Number < type || (types.Items[at].Number == type && numbers.Items[at].Number < number))) at++;
        types.Items.Insert(at, Int(types.Items[0], type));
        numbers.Items.Insert(at, Int(numbers.Items[0], number));
        Count(types);
        Count(numbers);
        f[JConnected].Number = types.Items.Count;
    }

    static void Disconnect(Value joint, int type, int number)
    {
        var f = joint.Items!;
        var (types, numbers) = (f[JTypes], f[JObjects]);
        var at = -1;
        for (var k = 0; k < (types.Items?.Count ?? 0); k++)
            if (types.Items![k].Number == type && numbers.Items![k].Number == number) { at = k; break; }
        if (at < 0) throw new InvalidDataException($"Joint {f[JName].Text} does not list object {type} {number}.");
        types.Items!.RemoveAt(at);
        numbers.Items!.RemoveAt(at);
        f[JConnected].Number = types.Items.Count;
        // A joint left with nothing keeps both lists empty, as a joint added on its own has them (Model-B D07).
        if (types.Items.Count == 0) { types.Items = null; numbers.Items = null; return; }
        Count(types);
        Count(numbers);
    }

    static Value Find(List<Value> list, int field, string name, string what, string cls, int format)
    {
        var found = list.FirstOrDefault(v => v.Items?[field].Text == name) ?? throw new InvalidDataException($"The model has no {what} {name}.");
        if (!Is(found, cls, format)) throw Refused($"{what} {name}, a {found.Class} of format {found.Format} (proven on {cls} format {format})");
        return found;
    }

    static Value Item(List<Value> list, int number, string what) =>
        number >= 1 && number <= list.Count ? list[number - 1] : throw new InvalidDataException($"A reference to {what} {number} is outside the list of {list.Count}.");

    static void Unique(List<Value> list, int field, string name, string what)
    {
        if (string.IsNullOrWhiteSpace(name)) throw Refused($"a {what} with no name");
        if (list.Any(v => v.Items?[field].Text == name)) throw Refused($"a second {what} named {name}");
    }

    /// <summary>The next free number name: SAP2000 gives a new object the lowest whole number no object of its kind has
    /// (28 after 1 to 27; 139 for a new frame in the real pile model, whose frames run to 2878 with 139 free).</summary>
    static string NextNumber(List<Value> list, int field)
    {
        var used = new HashSet<long>();
        foreach (var v in list)
            if (long.TryParse(v.Items?[field].Text, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) used.Add(n);
        long next = 1;
        while (used.Contains(next)) next++;
        return next.ToString(CultureInfo.InvariantCulture);
    }

    static bool Is(Value v, string cls, int format) => v.Class == cls && v.Format == format && v.Items is not null;

    /// <summary>A deep copy of a value: a new record never shares a value with the one it was copied from.</summary>
    static Value Clone(Value v) => new()
    {
        Kind = v.Kind, Name = v.Name, Number = v.Number, Bytes = (byte[])v.Bytes.Clone(), Class = v.Class, Format = v.Format,
        Items = v.Items?.Select(Clone).ToList(), Rows = v.Rows, Columns = v.Columns, Depth = v.Depth,
        // An older version's own record: its format, the places it has not got and the fields only it has.
        FileFormat = v.FileFormat, Absent = v.Absent, Pad = v.Pad, After = v.After?.Select(Clone).ToList(),
    };

    /// <summary>A copy of a record SAP2000 wrote, with a new GUID in every field named Guid in it (SAP2000 gave the new
    /// joint, frame, area, pattern, case and load new GUIDs, and the new area's hinge too).</summary>
    static Value Fresh(Value template)
    {
        var copy = Clone(template);
        NewGuids(copy);
        return copy;
    }

    static void NewGuids(Value v)
    {
        if (v.Items is null) return;
        foreach (var item in v.Items)
        {
            if (item.Kind == Kind.Text && item.Name == "Guid" && Guid.TryParse(item.Text, out _)) SetText(item, Guid.NewGuid().ToString("D"));
            else NewGuids(item);
        }
    }

    /// <summary>The first value of this name under a value's own fields, groups and blocks (not inside lists or records).</summary>
    /// <summary>Every list, at any depth of groups, whose records have a field of this name.</summary>
    static IEnumerable<Value> ListsWithField(Value v, string field)
    {
        foreach (var item in v.Items ?? [])
        {
            var listLike = item.Kind is Kind.List or Kind.ListNoFlag or Kind.Table;
            if (listLike && item.Items is [{ } first, ..] && first.Field(field) is not null) yield return item;
            // Into groups and records, and into a list of one record (SteelOverwrites sits in one, Model-B D07); not into
            // the long object lists.
            else if (item.Items is { Count: > 0 } && (!listLike || item.Items.Count == 1))
                foreach (var inner in ListsWithField(item, field)) yield return inner;
        }
    }

    /// <summary>Takes out the records of one object and moves later objects' places down by one, in every list whose
    /// records name objects in this field.</summary>
    void DropAndShift(string field, long place, Func<Value, bool>? onDropped = null)
    {
        // An area's, a solid's and a link's gravity and temperature records are a frame's, with their own place in the field called Frame.
        var others = AreaLists.Where(x => x.Area == field).Select(x => x.List).Concat(LinkLoadLists.Where(x => x.Link == field).Select(x => x.List)).Concat(SolidLoadLists.Where(x => x.Solid == field).Select(x => x.List)).ToHashSet();
        foreach (var list in ListsWithField(root, field).Where(l => l.Name is null || !others.Contains(l.Name)).ToList())
        {
            var items = list.Items!;
            foreach (var r in items.Where(r => r.Field(field)!.Number == place).ToList()) { onDropped?.Invoke(r); items.Remove(r); }
            foreach (var r in items) if (r.Field(field)!.Number > place) r.Field(field)!.Number--;
            if (items.Count == 0) { list.Items = null; list.Rows = list.Columns = 0; } else Count(list);
        }
    }

    static Value? Nested(Value v, string name)
    {
        foreach (var item in v.Items ?? [])
        {
            if (item.Name == name) return item;
            if (item.Kind is Kind.Group or Kind.Present && Nested(item, name) is { } inner) return inner;
        }
        return null;
    }

    static void ZeroRaw(Value v)
    {
        if (v.Kind == Kind.Raw) Array.Clear(v.Bytes);
        // A frame hinge record's first 8 bytes were raw until P12 (2026-12-14) named them: they are cleared as before.
        if (v.Class == "S_FrameHingeAssign") foreach (var n in new[] { "DistType", "Generated" }) if (v.Field(n) is { } f) f.Number = 0;
        foreach (var item in v.Items ?? []) ZeroRaw(item);
    }

    static Value Int(Value like, long n) => new() { Kind = like.Kind, Name = like.Name, Number = n };

    static void SetIntList(Value list, long[] values)
    {
        if (list.Items is not { Count: > 0 } items) throw NoTemplate("a list of numbers");
        var like = items[0];
        list.Items = values.Select(n => Int(like, n)).ToList();
        Count(list);
    }

    static void SetDouble(Value v, double d)
    {
        if (v.Kind != Kind.Double) throw new InvalidDataException($"Field {v.Name} is a {v.Kind}, not a double.");
        var bytes = new byte[8];
        BinaryPrimitives.WriteDoubleLittleEndian(bytes, d);
        v.Bytes = bytes;
    }

    internal static void SetText(Value v, string text)
    {
        if (v.Kind != Kind.Text) throw new InvalidDataException($"Field {v.Name} is a {v.Kind}, not a text.");
        v.Bytes = Encoding.UTF8.GetBytes(text);
    }

    static string N(double d) => d.ToString("R", CultureInfo.InvariantCulture);

    static InvalidDataException Refused(string what) => new($"Not changed without SAP2000: {what}.");

    static InvalidDataException NoTemplate(string what) => new($"Not changed without SAP2000: the model has nothing to copy for {what}.");
}
