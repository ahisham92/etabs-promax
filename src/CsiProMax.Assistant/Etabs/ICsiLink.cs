namespace CsiProMax.Assistant.Etabs;

/// <summary>
/// Everything the assistant asks of ETABS, in plain data. ComEtabs answers from the running ETABS; the tests answer
/// from memory. Lengths, coordinates and loads are in the model's present units (Info says which).
/// </summary>
public interface ICsiLink
{
    /// <summary>The CSI program behind this link. A link that is not told is ETABS (or its stand-in).</summary>
    CsiProgram Program => CsiProgram.Etabs;

    /// <summary>The title of a form open in the engineer's window of the program, null when there is none (<see cref="OpenForms"/>).</summary>
    string? OpenForm() => null;

    ModelInfo Info();
    IReadOnlyList<StoryRow> Stories();
    IReadOnlyList<FrameRow> Frames();
    IReadOnlyList<AreaRow> Areas();
    IReadOnlyList<PointRow> Points();
    /// <summary>The restraint of one point: UX UY UZ RX RY RZ.</summary>
    bool[] Restraint(string point);
    IReadOnlyList<(string Kind, string Name)> Selected();
    void ClearSelection();
    /// <summary>Selects one object. Kind is frame, area or point.</summary>
    void Select(string kind, string name);

    IReadOnlyList<string> FrameSections();
    IReadOnlyList<string> AreaSections();
    IReadOnlyList<string> Materials();
    IReadOnlyList<LoadPatternRow> LoadPatterns();
    IReadOnlyList<string> LoadCases();
    IReadOnlyList<string> Combos();

    string AddFrame(double x1, double y1, double z1, double x2, double y2, double z2, string section);
    string AddArea(IReadOnlyList<(double X, double Y, double Z)> corners, string section);
    void SetFrameSection(string name, string section);
    void SetAreaSection(string name, string section);
    void Delete(string kind, string name);
    void SetRestraint(string point, bool[] restraint);
    void AddLoadPattern(string name, string type, double selfWeight);
    /// <summary>A uniform load on a frame, in the gravity direction (positive is down).</summary>
    void SetFrameLoad(string frame, string pattern, double value, bool replace);
    /// <summary>A uniform load on an area, in the gravity direction (positive is down).</summary>
    void SetAreaLoad(string area, string pattern, double value, bool replace);
    void AddCombo(string name, IReadOnlyList<(string Case, double Factor)> cases);

    IReadOnlyList<TableName> Tables();
    TableData ReadTable(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos);

    /// <summary>A results table for these frames only, by a group of them that is taken away again; null where the program can't be asked so.</summary>
    TableData? ReadTableOf(string key, IReadOnlyList<string>? cases, IReadOnlyList<string>? combos, IReadOnlyCollection<string> frames) => null;

    /// <summary>Runs code against ETABS's own model object (cSapModel, by name), on the thread that talks to ETABS.</summary>
    object? Raw(string what, Func<dynamic, object?> work);

    void RunAnalysis();
    void Save();
    void Refresh();
}

public sealed record ModelInfo(string File, string Version, string Force, string Length, string Temperature, bool Locked);
public sealed record StoryRow(string Name, double Elevation, double Height);
public sealed record FrameRow(string Name, string Section, string Story, string Kind, double X1, double Y1, double Z1, double X2, double Y2, double Z2);
public sealed record AreaRow(string Name, string Section, string Kind, IReadOnlyList<(double X, double Y, double Z)> Corners);
public sealed record PointRow(string Name, double X, double Y, double Z);
public sealed record LoadPatternRow(string Name, string Type, double SelfWeight);
/// <param name="Import">The program's import type: 0 for a table that cannot be imported (results, design), more for a
/// model table, -1 when the link does not say.</param>
public sealed record TableName(string Key, string Name, bool Empty, int Import = -1);
public sealed record TableData(IReadOnlyList<string> Fields, IReadOnlyList<string[]> Rows);

/// <summary>
/// One table put together from pieces read a few load cases at a time. ETABS leaves out the columns a piece does not need:
/// the Diaphragm Forces of a plain load case have no StepType and StepNumber, those of the modes have. The pieces were
/// put one under the other by place, so on Ahmed's large model (timed run of 2026-12-23) the plain cases' forces stood two
/// columns to the left and no combination was built. Each value goes under its own column's name; what a piece lacks is blank.
/// </summary>
internal sealed class TablePieces
{
    private readonly List<string> _fields = [];
    private List<string[]> _rows = [];

    public int Rows => _rows.Count;

    public void Add(TableData piece)
    {
        if (piece.Fields.Count == 0) return;
        if (_fields.Count == 0) _fields.AddRange(piece.Fields);
        if (_fields.SequenceEqual(piece.Fields, StringComparer.Ordinal)) { _rows.AddRange(piece.Rows); return; }
        var was = _fields.ToList();
        for (int i = 0, after = -1; i < piece.Fields.Count; i++)
        {
            var at = _fields.IndexOf(piece.Fields[i]);
            // a column the pieces before did not have goes after the one it follows here
            if (at < 0) _fields.Insert(at = after + 1, piece.Fields[i]);
            after = at;
        }
        if (_fields.Count != was.Count) { var to = was.Select(f => _fields.IndexOf(f)).ToArray(); _rows = _rows.Select(r => Moved(r, to)).ToList(); }
        var own = piece.Fields.Select(f => _fields.IndexOf(f)).ToArray();
        _rows.AddRange(piece.Rows.Select(r => Moved(r, own)));
    }

    private string[] Moved(string[] row, int[] to)
    {
        var o = new string[_fields.Count];
        Array.Fill(o, "");
        for (var i = 0; i < row.Length && i < to.Length; i++) o[to[i]] = row[i];
        return o;
    }

    public TableData Whole() => new(_fields, _rows);
}

/// <summary>ETABS said no, or isn't there: the message is written for the engineer.</summary>
public sealed class EtabsException(string message) : Exception(message)
{
    /// <summary>What the program answered to Analyze > Run, when it was not 0; null for every other failure.</summary>
    public int? AnalysisAnswer { get; init; }

    /// <summary>The program did not come back from the call: it is still at it, so nothing else can be asked of it.</summary>
    public bool NoAnswer { get; init; }
}

public static class EtabsWords
{
    /// <summary>Load pattern types by the names ETABS shows, with the API's numbers.</summary>
    public static readonly (string Name, int Value)[] PatternTypes =
    [
        ("Dead", 1), ("Super Dead", 2), ("Live", 3), ("Reducible Live", 4), ("Seismic", 5), ("Wind", 6), ("Snow", 7),
        ("Other", 8), ("Temperature", 10), ("Roof Live", 11), ("Notional", 12),
    ];

    /// <summary>Column, beam or brace from the two ends: vertical, level, or neither.</summary>
    public static string FrameKind(double x1, double y1, double z1, double x2, double y2, double z2)
    {
        var plan = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
        var rise = Math.Abs(z2 - z1);
        var tol = 1e-6 * Math.Max(1, plan + rise);
        return plan <= tol ? "column" : rise <= tol ? "beam" : "brace";
    }
}
