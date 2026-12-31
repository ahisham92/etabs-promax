namespace CsiProMax.E2k;

/// <summary>The section headings of an ETABS text file that this version reads and writes, in the order ETABS writes them.</summary>
internal static class E2kSections
{
    public const string Program = "PROGRAM INFORMATION";
    public const string Controls = "CONTROLS";
    public const string Towers = "TOWERS";
    public const string Stories = "STORIES - IN SEQUENCE FROM TOP";
    /// <summary>The same section in a model that allows several towers.</summary>
    public const string TowerStories = "STORIES - IN SEQUENCE FROM TOP - FOR EACH TOWER";
    public const string Grids = "GRIDS";
    public const string Diaphragms = "DIAPHRAGM NAMES";
    public const string Materials = "MATERIAL PROPERTIES";
    public const string FrameSections = "FRAME SECTIONS";
    public const string SlabProperties = "SLAB PROPERTIES";
    public const string DeckProperties = "DECK PROPERTIES";
    public const string WallProperties = "WALL PROPERTIES";
    public const string Points = "POINT COORDINATES";
    public const string Lines = "LINE CONNECTIVITIES";
    public const string Areas = "AREA CONNECTIVITIES";
    public const string PointAssigns = "POINT ASSIGNS";
    public const string LineAssigns = "LINE ASSIGNS";
    public const string AreaAssigns = "AREA ASSIGNS";
    public const string LoadPatterns = "LOAD PATTERNS";
    public const string PointLoads = "POINT OBJECT LOADS";
    public const string FrameLoads = "FRAME OBJECT LOADS";
    public const string ShellLoads = "SHELL OBJECT LOADS";
    public const string LoadCases = "LOAD CASES";
    public const string Combos = "LOAD COMBINATIONS";
    public const string LinkConnectivities = "LINK CONNECTIVITIES";
    public const string LineCurves = "LINE CURVE DATA";
    public const string AreaCurves = "AREA CURVE DATA";
    public const string LinkAssigns = "LINK ASSIGNS";
    public const string DimensionLines = "DIMENSION LINES";
    public const string DevelopedElevations = "DEVELOPED ELEVATIONS";
    public const string End = "END OF MODEL FILE";

    public static readonly string[] Order =
    [
        Program, Controls, Towers, Stories, Grids, Diaphragms, Materials, FrameSections, SlabProperties, DeckProperties,
        WallProperties, Points, Lines, Areas, LinkConnectivities, PointAssigns, LineAssigns, LineCurves, AreaAssigns, AreaCurves,
        LinkAssigns, LoadPatterns, PointLoads, FrameLoads, ShellLoads, LoadCases, Combos, DimensionLines, DevelopedElevations,
    ];

    /// <summary>Headings older ETABS versions used for the same section.</summary>
    public static string Canonical(string heading) => heading switch
    {
        "LINE OBJECT LOADS" => FrameLoads,
        "AREA OBJECT LOADS" => ShellLoads,
        "STORIES" or TowerStories => Stories,
        "STATIC LOADS" => LoadPatterns,
        _ => heading,
    };

    public static bool IsKnown(string heading) => Array.IndexOf(Order, heading) >= 0;
}
