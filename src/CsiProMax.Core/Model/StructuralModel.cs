using System.Text.Json.Serialization;

namespace CsiProMax.Model;

/// <summary>
/// A building model the way ETABS itself stores it in its text file: plan points, line and area objects that join
/// those points, and what each object is on each story (its assignments). Keeping ETABS's own shape means a file
/// read from ETABS and written back loses nothing, and what we write is what ETABS expects to import.
/// Numbers are in the model's own units (<see cref="Units"/>); nothing is converted.
/// </summary>
public sealed class StructuralModel
{
    public string Title { get; set; } = "";
    /// <summary>The ETABS version written into the file's header. ETABS imports files from its own version and older.</summary>
    public string ProgramVersion { get; set; } = "23.0.0";
    public Units Units { get; set; } = new();
    /// <summary>The other lines of the file's CONTROLS section (preferences), as read.</summary>
    public List<string> Controls { get; set; } = [];
    /// <summary>Bottom first: the base level (height 0, its elevation set), then each story going up. With several towers
    /// (<see cref="Towers"/>) it is the program's list turned over: the last tower's base and stories, then the one before it.</summary>
    public List<Story> Stories { get; set; } = [];
    /// <summary>ETABS's towers, in its own order; null while the model does not allow several (Options > Allow Multiple Towers).
    /// With two or more, every story and grid system goes by its full name, "T1-Story2", as ETABS writes it everywhere but in
    /// the lines that make them (<see cref="Model.Towers"/>).</summary>
    public List<TowerDef>? Towers { get; set; }
    public string GridSystem { get; set; } = "G1";
    public List<string> GridSystemExtra { get; set; } = ["TYPE", "\"CARTESIAN\"", "BUBBLESIZE", "1.25"];
    public List<GridLine> Grids { get; set; } = [];
    /// <summary>The model's other grid systems (ETABS keeps any number; the first one is <see cref="GridSystem"/>), each
    /// with the rest of its GRIDSYSTEM line as read. Their grid lines are in <see cref="Grids"/>, named by <see cref="GridLine.System"/>.</summary>
    public List<GridSystemDef> MoreGridSystems { get; set; } = [];
    public List<Diaphragm> Diaphragms { get; set; } = [];
    public List<Material> Materials { get; set; } = [];
    public List<FrameSection> FrameSections { get; set; } = [];
    public List<ShellSection> ShellSections { get; set; } = [];
    public List<PlanPoint> Points { get; set; } = [];
    public List<LineObject> Lines { get; set; } = [];
    public List<AreaObject> Areas { get; set; } = [];
    public List<PointAssign> PointAssigns { get; set; } = [];
    public List<LineAssign> LineAssigns { get; set; } = [];
    public List<AreaAssign> AreaAssigns { get; set; } = [];
    /// <summary>ETABS's link objects ($ LINK CONNECTIVITIES and $ LINK ASSIGNS); null when there are none.</summary>
    public List<LinkObject>? Links { get; set; }
    /// <summary>Curved beams and floor edges ($ LINE CURVE DATA, $ AREA CURVE DATA); null when every one is straight.</summary>
    public List<CurveData>? Curves { get; set; }
    /// <summary>The tendons' support points as the program's own text gave them ($ TENDON SUPPORT POINTS), each with what it is (a column, a wall, the user's own);
    /// null when there were none. A tendon still as it was read gets them back (SlabDefs.ForEtabs).</summary>
    public List<string>? TendonSupportPoints { get; set; }
    /// <summary>Shells meshed by the user (AREAUSERMESH lines under each area's assignment); null when there are none.</summary>
    public List<UserMesh>? UserMeshes { get; set; }
    /// <summary>Reference points and planes (REFERENCEPOINT, REFERENCEPLANE in $ GRIDS); null when there are none.</summary>
    public List<ReferencePoint>? ReferencePoints { get; set; }
    /// <summary>Grid lines at an angle (GENGRID in $ GRIDS); null when there are none.</summary>
    public List<GeneralGridLine>? GeneralGrids { get; set; }
    public List<ReferencePlane>? ReferencePlanes { get; set; }
    /// <summary>$ DIMENSION LINES: ETABS's default line per grid system and the lines drawn by the user; null when there are none.</summary>
    public List<DimensionLine>? DimensionLines { get; set; }
    /// <summary>$ DEVELOPED ELEVATIONS; null when there are none.</summary>
    public List<DevelopedElevation>? DevelopedElevations { get; set; }
    public List<LoadPattern> LoadPatterns { get; set; } = [];
    public List<PointLoad> PointLoads { get; set; } = [];
    public List<LineLoad> LineLoads { get; set; } = [];
    public List<AreaLoad> AreaLoads { get; set; } = [];
    public List<LoadCase> LoadCases { get; set; } = [];
    public List<LoadCombo> Combos { get; set; } = [];
    /// <summary>Sections of an ETABS file this version doesn't understand, kept word for word and written back.</summary>
    public List<RawSection> Passthrough { get; set; } = [];
    /// <summary>Rows of ETABS's own definition tables the .e2k has no keyword for, by table (<see cref="DefineTables"/>).</summary>
    public Dictionary<string, List<Dictionary<string, string>>>? DefinitionTables { get; set; }
    /// <summary>What ETABS's .e2k has no place for (SAP2000 joint constraints and moving loads, SAFE design strips):
    /// kept in the .cpm and written into the .s2k and .f2k. Null until one is defined.</summary>
    public ProgramExtras? Extras { get; set; }
    /// <summary>The SAP2000 (or SAFE) file the model was opened from, every table as the file had it, and what CSI ProMax
    /// wrote of the model as it was read (<see cref="CsiProMax.CsiTables.SourceTables"/>): the program's file is written
    /// back as the original, with only what was changed since put in, so nothing is lost. Null for other models.</summary>
    public ModelSource? Source { get; set; }
    /// <summary>Tables of a SAP2000 or SAFE file the Modeler opened that it has no form for (design preferences and
    /// overwrites, punching checks, insertion points, ...), kept as the file had them, by "program|TABLE NAME", and
    /// written back into that program's file, so nothing of the file is lost. Null when there are none.</summary>
    public Dictionary<string, List<Dictionary<string, string>>>? Kept { get; set; }
    /// <summary>What the program's model held that its text file does not carry, as rows of the program's own tables,
    /// put in after the text file every time the model goes into that program (<see cref="CarriedTables"/>). Null when nothing is.</summary>
    public CarriedTables? Carried { get; set; }
    /// <summary>The length unit the model is kept in while the Engine shows it in another (OfflineEtabs.ShowIn); null when it is shown in its own.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string? OwnLength { get; set; }
    /// <summary>The program's own model file (an ETABS .edb) this model was opened from, as it was then, and the model's
    /// stamp at that moment (<see cref="ModelFile.Stamp"/>). While the model is unchanged, its run in the program starts
    /// from a copy of that file, which keeps the analysis mesh the program saved in it: built from a text file, the mesh
    /// of Ahmed's real model took ETABS 12.5 minutes (2026-11-28). Null for a model not opened from a program's file.</summary>
    public OpenedFromFile? OpenedFrom { get; set; }
    /// <summary>The user hinge properties of the .EDB this model was just read from, as lines of ETABS's text, for an exported .e2k
    /// (2026-12-31); the Engine has no form rows of them, and the .EDB keeps them. Not kept in the Modeler's file.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public FileHinges? HingesOfFile { get; set; }
    /// <summary>The hinges ETABS made for walls, with their fibers, as the .EDB this model was read from has them (<see cref="GeneratedHinges"/>). Shown, never written.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public List<GeneratedHinge>? GeneratedHinges { get; set; }
    /// <summary>Joints of the .EDB that stand on their own, on points of the program's own: the Engine does not show them, the .EDB keeps them,
    /// and an exported .e2k has these POINT and POINTASSIGN lines of them (2026-12-31).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public List<(string Point, string Place, string Assign)>? LoneJointsForText { get; set; }
    /// <summary>Words of the .EDB's definitions that only an exported .e2k takes (EdbModel.DefinitionWords): notes and a steel I's fillet. The Engine's own model does not follow them, so a save never compares them.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public List<(string Kind, string Name, string Word, string Value)>? WordsOfDefinitions { get; set; }
    /// <summary>The colours of the file's definitions and of its three devices (EdbModel.ViewColours), for View by Colors of. Never compared by a save.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public ViewColours.OfFile? ColoursOfFile { get; set; }
    /// <summary>Automatic loads of the .EDB in words no text of ETABS's has shown: named when a .e2k is exported.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public List<string>? AutoLoadsLeftOut { get; set; }
    /// <summary>What ETABS's text says of the .EDB's links, sections, materials and load cases besides the Engine's own lines (EdbModel.TextLines), for an exported .e2k only, 2026-12-31.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public List<ProgramFiles.TextChange>? TextChanges { get; set; }
    /// <summary>And the CONCRETESECTION lines of its concrete trapezoids.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public List<(string Name, string Line)>? BarsForText { get; set; }
    /// <summary>The Modeler's work planes, to draw on in its 3-D view (Define > Work Planes). Kept in the Modeler's
    /// own file only: the programs' text files have no place for them. Null until one is defined.</summary>
    public List<WorkPlane>? WorkPlanes { get; set; }
    /// <summary>What ETABS's Modify Undeformed Geometry made of the model; null when it never was asked (<see cref="UndeformedGeometry"/>).</summary>
    public UndeformedGeometry? Undeformed { get; set; }
    /// <summary>The CSI program the model is made for in the Modeler: "etabs", "sap2000" or "safe" (Ahmed 2026-11-26:
    /// chosen at New Model; the Modeler then offers only what that program has, and saves its file). Kept in the .cpm.</summary>
    public string Target { get; set; } = Targets[0];

    /// <summary>The programs a Modeler model can be made for, by key.</summary>
    public static readonly string[] Targets = ["etabs", "sap2000", "safe"];

    /// <summary>The program's name for a target key.</summary>
    public static string TargetName(string target) => target switch { "sap2000" => "SAP2000", "safe" => "SAFE", _ => "ETABS" };
    /// <summary>The headings this version understands that the file the model came from had, in its order. A section
    /// the file did not have (combinations added later, say) is written straight after the one before it, ahead of
    /// the kept sections that followed that one.</summary>
    public List<string> SourceHeadings { get; set; } = [];
    /// <summary>Lines this version doesn't understand inside sections it does, by section heading, as read.</summary>
    public Dictionary<string, List<string>> UnparsedLines { get; set; } = [];

    [JsonIgnore] public Story Base => Stories[BaseOf(Stories.Count - 1)];

    public int StoryIndex(string name) => Stories.FindIndex(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The elevation of the top of a story (the base level's own elevation for index 0).</summary>
    public double Elevation(int storyIndex)
    {
        var first = BaseOf(storyIndex);
        var z = Stories[first].Elevation;
        for (var i = first + 1; i <= storyIndex; i++) z += Stories[i].Height;
        return z;
    }

    /// <summary>Is this level the bottom one of its tower (the model's base when there are no towers)?</summary>
    public bool IsBase(int storyIndex) => storyIndex == 0 || Towers is not null && storyIndex > 0 && Stories[storyIndex].Tower != Stories[storyIndex - 1].Tower;

    /// <summary>The place in <see cref="Stories"/> of the bottom level of the tower a story is in.</summary>
    public int BaseOf(int storyIndex)
    {
        while (storyIndex > 0 && !IsBase(storyIndex)) storyIndex--;
        return Math.Max(0, storyIndex);
    }

    /// <summary>The stories above a base: every level that has a height, in every tower.</summary>
    [JsonIgnore] public IEnumerable<Story> AboveBase => Stories.Where((_, i) => !IsBase(i));

    /// <summary>The tower what is drawn by its place alone goes into (Tower in Properties of Object); null is Auto. Of this session, not of the model.</summary>
    [JsonIgnore] public string? DrawTower { get; set; }

    /// <summary>The levels a height is looked up in, lowest first: the model's, or with several towers those of the tower of
    /// <paramref name="story"/>, else of the one drawn in, else of each tower in turn, the first tower first.</summary>
    public IEnumerable<int> Levels(string? story = null)
    {
        if (Towers is not { Count: > 1 } towers) return Enumerable.Range(0, Stories.Count);
        var own = story is not null && StoryIndex(story) is >= 0 and var i ? Stories[i].Tower : DrawTower;
        return (own is not null ? [own] : towers.Select(t => t.Name)).SelectMany(t => Enumerable.Range(0, Stories.Count).Where(k => Stories[k].Tower == t));
    }

    /// <summary>The level at each height, all in one tower (<see cref="Levels"/>), or null when no tower has them all.</summary>
    public int[]? LevelsAt(IReadOnlyList<double> heights, double tolerance, string? story = null) =>
        Levels(story).GroupBy(i => Stories[i].Tower).Select(own => heights.Select(z => own.FirstOrDefault(i => Math.Abs(Elevation(i) - z) <= tolerance, -1)).ToArray()).FirstOrDefault(at => at.All(i => i >= 0));

    /// <summary>A second hold of the same lists and items: for the kept copy of ModelHistory, whose lists and items are replaced and
    /// never changed, so what is made from this one stays as it was while the model moves on.</summary>
    public StructuralModel AsItStands() => (StructuralModel)MemberwiseClone();

    private readonly NameIndex<PlanPoint> _points = new(p => p.Name);
    private readonly NameIndex<LineObject> _lines = new(l => l.Label);
    private readonly NameIndex<AreaObject> _areas = new(a => a.Label);
    private readonly NameIndex<PointAssign> _pointsAt = new(a => a.Point, a => a.Story);
    private readonly NameIndex<LineAssign> _linesAt = new(a => a.Label, a => a.Story);
    private readonly NameIndex<AreaAssign> _areasAt = new(a => a.Label, a => a.Story);

    public PlanPoint? Point(string name) => _points.Find(Points, name);
    public LineObject? Line(string label) => _lines.Find(Lines, label);
    public AreaObject? Area(string label) => _areas.Find(Areas, label);

    /// <summary>What the joint, frame or area is on one story (its assignment), or null when it is not there.</summary>
    public PointAssign? PointOn(string point, string story) => _pointsAt.Find(PointAssigns, point, story);
    public LineAssign? LineOn(string label, string story) => _linesAt.Find(LineAssigns, label, story);
    public AreaAssign? AreaOn(string label, string story) => _areasAt.Find(AreaAssigns, label, story);
}

public sealed class Units
{
    public string Force { get; set; } = "KN";
    public string Length { get; set; } = "M";
    public string Temperature { get; set; } = "C";
}

public sealed class Story
{
    public string Name { get; set; } = "";
    /// <summary>Story height. 0 for the base level.</summary>
    public double Height { get; set; }
    /// <summary>Only the base level carries an elevation; the others follow from the heights.</summary>
    public double Elevation { get; set; }
    /// <summary>The tower the story is in; null when the model does not allow several.</summary>
    public string? Tower { get; set; }
    public List<string> Extra { get; set; } = [];
}

/// <summary>A tower of an ETABS model: a list of stories and grid systems of its own.</summary>
public sealed class TowerDef
{
    public string Name { get; set; } = "";
    /// <summary>Its colour (r,g,b) and notes, which ETABS keeps in its own file and tables only: its text has the name alone.</summary>
    public string? Color { get; set; }
    public string? Notes { get; set; }
    /// <summary>The name the tower had in the file the model was opened from: a tower renamed since is not one deleted and another added.</summary>
    public string? InFile { get; set; }
    public List<string> Extra { get; set; } = [];
}

public sealed class GridLine
{
    public string Label { get; set; } = "";
    /// <summary>"X": a line at x = Coordinate (lettered grids). "Y": a line at y = Coordinate (numbered grids).</summary>
    public string Direction { get; set; } = "X";
    public double Coordinate { get; set; }
    public List<string> Extra { get; set; } = [];
    /// <summary>The grid system the line belongs to when it is not the model's first one (<see cref="StructuralModel.MoreGridSystems"/>); null for the first.</summary>
    public string? System { get; set; }
}

/// <summary>A grid system after the model's first: its name and the rest of its GRIDSYSTEM line (TYPE, ORIGIN, ROTATION, ...).</summary>
public sealed class GridSystemDef
{
    public string Name { get; set; } = "";
    public List<string> Extra { get; set; } = [];
}

public sealed class Diaphragm
{
    public string Name { get; set; } = "";
    public string Type { get; set; } = "RIGID";
    /// <summary>The rest of the DIAPHRAGM line as read (what a newer ETABS writes after TYPE), written back as it was.</summary>
    public List<string> Extra { get; set; } = [];
}

/// <summary>A material, a frame section or a slab/wall section. ETABS spreads one over several lines of keywords;
/// the ones this version reasons about are named properties, and every line is kept as read in <see cref="Lines"/>.</summary>
public abstract class Definition
{
    public string Name { get; set; } = "";
    /// <summary>Each line's keywords and values after the name, as ETABS writes them.</summary>
    public List<List<string>> Lines { get; set; } = [];

    public string? Get(string key)
    {
        foreach (var line in Lines)
            for (var i = 0; i + 1 < line.Count; i += 2)
                if (line[i] == key) return E2k.E2kText.Unquote(line[i + 1]);
        return null;
    }

    public double? Number(string key) => E2k.E2kText.TryNumber(Get(key), out var d) ? d : null;

    /// <summary>What the program's forms hold for this definition that its .e2k line has no keyword for (a material's
    /// damping, notes, time dependence, user stress-strain curve, ...): rows of the program's own database tables, by
    /// the table's name after its group ("Damping Parameters" for ETABS 23's "Material Properties - Damping Parameters"),
    /// each row by field name, without the row's own name field. Kept in the .cpm; written into the .s2k and .f2k
    /// tables, and put into ETABS through its tables when CSI ProMax opens the model there. Null when there is none.</summary>
    public Dictionary<string, List<Dictionary<string, string>>>? Tables { get; set; }
}

public sealed class Material : Definition
{
    [JsonIgnore] public string Type => Get("TYPE") ?? "";
    [JsonIgnore] public bool IsConcrete => Type.Equals("Concrete", StringComparison.OrdinalIgnoreCase);
}

public sealed class FrameSection : Definition
{
    [JsonIgnore] public string Material => Get("MATERIAL") ?? "";
    [JsonIgnore] public string Shape => Get("SHAPE") ?? "";
    /// <summary>Cross-section area for the shapes whose size is in the file (rectangles and circles); null otherwise.</summary>
    [JsonIgnore] public double? Area
    {
        get
        {
            var d = Number("D"); var b = Number("B");
            if (Shape.Contains("Rectangular", StringComparison.OrdinalIgnoreCase) && d is not null && b is not null) return d * b;
            if (Shape.Contains("Circle", StringComparison.OrdinalIgnoreCase) && d is not null) return Math.PI * d * d / 4;
            return null;
        }
    }
}

public sealed class ShellSection : Definition
{
    [JsonIgnore] public string Material => Get("MATERIAL") ?? "";
    [JsonIgnore] public bool IsWall => string.Equals(Get("PROPTYPE"), "Wall", StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public bool IsDeck => string.Equals(Get("PROPTYPE"), "Deck", StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public double? Thickness => Number("SLABTHICKNESS") ?? Number("WALLTHICKNESS") ?? Number("DECKSLABDEPTH");
}

public sealed class PlanPoint
{
    public string Name { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    /// <summary>How far below its story level the point sits (ETABS's third number); 0 for almost every point.</summary>
    public double Below { get; set; }
    /// <summary>What follows the coordinates on the POINT line, as read (written back after them, the third number included).</summary>
    public List<string> Extra { get; set; } = [];
}

public enum LineKind { Column, Beam, Brace }

public sealed class LineObject
{
    public string Label { get; set; } = "";
    public LineKind Kind { get; set; }
    public string PointI { get; set; } = "";
    public string PointJ { get; set; } = "";
    /// <summary>How many stories below the assigned story end I is: 1 for a column or brace, 0 for a beam.</summary>
    public int StoriesBelowI { get; set; }
    /// <summary>How many stories its I end and its J end stand below the story it is assigned on, which is its upper end's. A column or
    /// brace reversed in the program has -1 for StoriesBelowI: its I end is on top and its J end that many stories below (REV1 of refused-5,
    /// ETABS 23.2's own, 2027-01-01; read until 0.5.2 as one story too high).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public int BelowI => Math.Max(0, StoriesBelowI);
    [System.Text.Json.Serialization.JsonIgnore] public int BelowJ => Math.Max(0, -StoriesBelowI);
    /// <summary>What follows on the LINE line, as read.</summary>
    public List<string> Extra { get; set; } = [];
}

/// <summary>An area object's kind as the .e2k names it: FLOOR, PANEL (a wall), RAMP, or AREA, a null area of no stiffness
/// (ETABS 23.2's Auto Draw Cladding makes these, section None; captured on Ahmed's PC 2026-12-04).</summary>
public enum AreaKind { Floor, Wall, Ramp, Null }

public sealed class AreaObject
{
    public string Label { get; set; } = "";
    public AreaKind Kind { get; set; }
    public List<string> PointNames { get; set; } = [];
    /// <summary>Per corner: how many stories below the assigned story it is (a wall's bottom corners are 1).</summary>
    public List<int> StoriesBelow { get; set; } = [];
    /// <summary>What follows the story offsets on the AREA line, as read.</summary>
    public List<string> Extra { get; set; } = [];
}

public abstract class Assign
{
    public string Story { get; set; } = "";
    /// <summary>The rest of each assignment line, as read (releases, meshing, modifiers, ...). The first goes on
    /// the same line as the named properties when written.</summary>
    public List<List<string>> Extra { get; set; } = [];
    /// <summary>Rows of the program's assignment tables that the .e2k has no keyword for (<see cref="AssignTables"/>).</summary>
    public Dictionary<string, List<Dictionary<string, string>>>? Tables { get; set; }
    /// <summary>The unique name the engineer typed in the object's Information form; null keeps the program's own number
    /// (<see cref="ProgramFiles.EdbObjectIds"/>).</summary>
    public string? UniqueName { get; set; }
}

public sealed class PointAssign : Assign
{
    public string Point { get; set; } = "";
    /// <summary>Restrained directions, e.g. "UX UY UZ RX RY RZ" (fixed) or "UX UY UZ" (pinned). Null: free.</summary>
    public string? Restraint { get; set; }
    public string? Diaphragm { get; set; }
    /// <summary>"Special Joint" as chosen in the joint's Information form; null leaves the file's own mark.</summary>
    public bool? Special { get; set; }
}

public sealed class LineAssign : Assign
{
    public string Label { get; set; } = "";
    public string? Section { get; set; }
    /// <summary>The other frames on the same line of the same story, in the program's order: a DXF line imported over a
    /// beam is a second frame under the beam's own label (ETABS 23.2's FP1, 2026-12-14; Ahmed 2026-12-23). They go
    /// where this frame goes: copied, renamed and deleted with it. Null when it is alone, as nearly always.</summary>
    public List<SecondFrame>? Seconds { get; set; }
}

/// <summary>A further frame on a line that has one already: its own section and assignments (<see cref="LineAssign.Seconds"/>).</summary>
public sealed class SecondFrame
{
    /// <summary>Drawn from the line's other end: no save of the program shows that one (it is put on the line as it runs).</summary>
    public bool Turned { get; set; }
    public string? Section { get; set; }
    public List<List<string>> Extra { get; set; } = [];
}

public sealed class AreaAssign : Assign
{
    public string Label { get; set; } = "";
    public string? Section { get; set; }
    public string? Diaphragm { get; set; }
}

public sealed class LoadPattern
{
    public string Name { get; set; } = "";
    public string Type { get; set; } = "Dead";
    public double SelfWeight { get; set; }
    public List<string> Extra { get; set; } = [];
    /// <summary>A seismic or wind load the Modeler computes for this pattern, by a code's own method (Define > Load
    /// Patterns > Modify Lateral Load). Its story forces are the pattern's point loads, made again after each change.
    /// Kept in the model file (.cpm); the .e2k carries the forces.</summary>
    public Lateral.LateralDef? Auto { get; set; }
}

/// <summary>A load on one object on one story. <see cref="Tokens"/> is the line after the story, as ETABS writes
/// it (TYPE, DIR, LC, FVAL, ...), so every load type ETABS has survives a read and write.</summary>
public abstract class ObjectLoad
{
    public string Object { get; set; } = "";
    public string Story { get; set; } = "";
    public List<string> Tokens { get; set; } = [];

    [JsonIgnore] public string Pattern => E2k.E2kText.Value(Tokens, "LC") ?? "";
}

public sealed class PointLoad : ObjectLoad;
public sealed class LineLoad : ObjectLoad;
public sealed class AreaLoad : ObjectLoad;

public sealed class LoadCase
{
    public string Name { get; set; } = "";
    public List<List<string>> Lines { get; set; } = [];
}

public sealed class LoadCombo
{
    public string Name { get; set; } = "";
    public List<List<string>> Lines { get; set; } = [];
    /// <summary>ETABS's Load Combination Notes (Modify/Show Notes...); its .e2k has no place for them, so they go in
    /// through the "Load Combination Definitions" table.</summary>
    public string? Notes { get; set; }
    /// <summary>An ETABS default design combination not converted to a user one ("Auto Combination: Yes (Not Editable)").
    /// ETABS's .e2k does not write these; they go in through the "Load Combination Definitions" table (Is Auto Yes).</summary>
    public bool Auto { get; set; }
}

/// <summary>The hinges an .EDB holds: each property's lines (null when a choice of it has no known word), the frames whose own hinges
/// the text leaves out, and the units the numbers are in.</summary>
public sealed record FileHinges(List<(string Name, List<string>? Lines)> Properties, List<string> Frames, string Force, string Length);

public sealed class RawSection
{
    /// <summary>The heading without its "$ ", e.g. "CONCRETE SECTIONS".</summary>
    public string Heading { get; set; } = "";
    /// <summary>The heading of the section before it in the file it came from ("" for the first), to put it back in place.</summary>
    public string After { get; set; } = "";
    public List<string> Lines { get; set; } = [];
}

/// <summary>The program's own model file a model was opened from: where it is, when it was last written, and the
/// model's stamp when it was read (see <see cref="StructuralModel.OpenedFrom"/>).</summary>
public sealed class OpenedFromFile
{
    public string Path { get; set; } = "";
    public DateTime WrittenUtc { get; set; }
    public string Stamp { get; set; } = "";
    /// <summary>A SAFE model's stamp without the rows the Engine keeps beside the .FDB (SafeKept); "" when not known.</summary>
    public string Rest { get; set; } = "";
    /// <summary>What was wrong in the file and is right in the model, in words (a SAP2000 file's design sections, 2027-01-01); null for none.
    /// The file itself is never run as it is then, and a save writes it even when nothing else changed.</summary>
    public string? Mended { get; set; }
}

/// <summary>The program file a model was opened from, kept packed (gzip, base64): the original tables, and the
/// tables CSI ProMax wrote of the model just after reading it (the base the changes since are measured from).</summary>
public sealed class ModelSource
{
    public string Program { get; set; } = "";
    public string Original { get; set; } = "";
    public string Written { get; set; } = "";
}
