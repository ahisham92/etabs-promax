using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Changes to an ETABS model file made at the record level, without the program (Ahmed 2026-12-04: the Engine changes
/// the .edb itself, with zero loss, and the program opens the result as if it had made the change itself).
///
/// Every change copies what ETABS 23.2 wrote when it made the same change, one change per save (the edit series of
/// 2026-12-04: add a joint, add a beam, change its section, delete it, add a slab panel, move a joint, add a section,
/// add a load pattern with a line load). A new record is a copy of a record of the same class the program wrote in the
/// same file, with only the fields the series showed changing set; nothing is made up byte by byte. Every cross
/// reference the program keeps is kept: list positions (1-based), each joint's count and list of connected objects,
/// story positions, bays. A change the series did not show, or a record with no copy to take, is refused with an
/// <see cref="InvalidDataException"/> naming what is missing, never guessed.
///
/// Coordinates, lengths and loads are in the file's own units (millimetres and newtons in the series). An analysed
/// (locked) model is not handled here: its results are cleared elsewhere first.
/// </summary>
public sealed partial class EdbEdits
{
    public ProgramModel Model { get; }
    readonly ProgramModel? shapes;

    /// <summary>
    /// SAFE's .fdb is written with these same edits (Ahmed 2026-12-06: build the SAFE writer from the files we have). On
    /// for the steps EdbSave.SafeWrites lists, each written into the 12 SAFE 23.01 project files and SAFE 22.7's and
    /// 23.1's own saves and read back as the change with every section byte for byte; every other step is refused by name.
    /// The colleague's modelling field test brings SAFE's own saves of single changes as the final proof.
    /// </summary>
    public static bool SafeProven { get; set; } = true;

    /// <summary>Whether this writer changes files of <paramref name="program"/> (the file's first 16 characters).</summary>
    public static bool Writes(string program) =>
        program.StartsWith("ETABS", StringComparison.Ordinal) || (SafeProven && program.StartsWith("SAFE", StringComparison.Ordinal)); // ETABS itself

    /// <param name="model">The file to change, opened by <see cref="ProgramModel.Open(ProgramFile, RecordLayouts?)"/>.</param>
    /// <param name="shapes">Another file the same program version saved, used only for the shape of a record the model
    /// has none of yet (a model with no line load yet); its values are never kept.</param>
    public EdbEdits(ProgramModel model, ProgramModel? shapes = null)
    {
        if (!model.File.Program.StartsWith("ETABS", StringComparison.Ordinal) // ETABS itself
            && !(SafeProven && model.File.Program.StartsWith("SAFE", StringComparison.Ordinal)))
            throw new InvalidDataException($"Record-level edits are proven only on {nameof(EdbEdits)}' own program's files, not {model.File.Program}.");
        // SAFE's versions of one kind give each other records, and ETABS 23.2 gives SAFE 22 and 23 theirs (BlankFiles.Firsts).
        if (shapes is not null && shapes.Version != model.Version && !(SafeVersions.Is20(shapes.File) && SafeVersions.Is20(model.File)) && !(shapes.Version == 2305 && Safe227Records.Is(model.File.Program, model.Version)))
            throw new InvalidDataException($"The file given for record shapes is version {shapes.Version}, the model {model.Version}.");
        Model = model;
        this.shapes = shapes;
    }

    // Where the records live (ETABS 23.2 layouts, sections numbered from 1).
    const int ObjectsSection = 4, BaysSection = 3, PropertiesSection = 2, LoadsSection = 6, GroupsSection = 7, DesignSection = 8;
    const int JointList = 0, FrameList = 1, ShellList = 2;
    const int PointNameList = 0, BeamBayList = 2, FloorBayList = 7;
    const int LoadPatternList = 0, LoadCaseList = 3;

    // What a joint's list of connected objects calls each kind (the series: 2 a frame, 3 an area).
    const int FrameObject = 2, AreaObject = 3;

    // Joint@8 fields.
    internal const int JName = 0, JNumber = 1, JStory = 2, JX = 7, JY = 8, JZ = 9, JX2 = 10, JY2 = 11, JZ2 = 12, JConnected = 14, JUserJoint = 15, JRestraint = 35, JForces = 36, JDisplacements = 37, JPunch = 51;
    // Frame@17 fields.
    const int FAngle = 17, FName = 1, FBay = 2, FStory = 3, FJoints = 5, FCurve = 6, FKind = 7, FAxes = 19, FLength = 20, FSection = 21, FStations = 26, FStationsByLength = 27,
        FMaxStation = 28, FMinStations = 29, FModifier = 136, FOffset = 137, FRebarRatio = 140, FPointLoads = 145, FLoads = 146, FLoads2 = 147;
    const int BeamKind = 5;
    // Shell@30 fields.
    const int SName = 1, SBay = 2, SStory = 3, SNumPoints = 5, SJoints = 6, SCurves = 7, SKind = 11, STributary = 21, SArea = 22, SPerimeter = 23, SCentreX = 24,
        SCentreY = 25, SPolar = 26, SProperty = 27, SProperty2 = 29, SUniformLoads = 79;
    const int FloorKind = 3;
    internal const int ShellCurvesField = SCurves;

    // ---------------------------------------------------------------- joints

    /// <summary>Adds a joint not connected to anything at the base level, as ETABS does for a point added there: a new
    /// plan point after the last, the joint after the last, and the base joint's pinned restraint (UX UY UZ) the program
    /// gives a new base joint. Only the base level is proven (the series added joint 28 at (15, 0, 0) m).</summary>
    /// <returns>The joint's name.</returns>
    /// <param name="dz">How far below the story level at <paramref name="z"/> the joint sits: its plan point's DZ (the
    /// run copy's facade points: joint Z = level - DZ, e.g. point 10, DZ 1.39321 on a 21 m level, Z 19.60679).</param>
    public string AddJoint(double x, double y, double z, string? name = null, double dz = 0)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var stories = Stories();
        var story = StoryAt(stories, z);
        // At the story's own level to the last digit, as a column's joints are (AddColumn): the model's sum of heights is another last
        // digit for stories of 12 ft, and a floor over old and new joints was then taken as a sloping one (Ahmed's test of 0.5.3, 2027-01-02).
        z = stories[story - 1].Field("Elevation")!.Double;
        // A floor ETABS exported to SAFE lies on the base level with no support there at all: a joint drawn on it is as free as its own.
        var atBase = story == stories.Count && !(IsSafe20 && joints.Any(j => Is(j, "Joint", 8) && j.Items![JStory].Number == story && j.Items[JForces].Items is null)
            && joints.All(j => j.Items![JRestraint].Class is null));
        var points = List(BaysSection, PointNameList, "plan points");
        // A plan point already there (another story's joint stands on it) is shared, as the text file has it: one POINT
        // per plan place, a joint per story (every-command test, run copy 2026-12-05).
        var existing = PointAt(points, x, y, dz);
        if (existing is not null && joints.Any(j => j.Items![JNumber].Number == points.IndexOf(existing) + 1 && j.Items[JStory].Number == story))
            throw Refused($"a second joint at plan point {existing.Field("Name")!.Text} on the same story");
        // SAFE 20.1 names a new object by the lowest free number (its own saves 02 and 03: joints 54 to 58, area 2).
        name ??= IsSafe20 ? FirstFreeNumber(joints, JName) : NextNumber(joints, JName);
        Unique(joints, JName, name, "joint");

        // At the base the program gave the new joint a pinned restraint; on a story above (30 of series 2: joint 31 at
        // (9, 9, 3) m) none, like the other joints there.
        var template = atBase
            ? joints.LastOrDefault(j => Is(j, "Joint", 8) && j.Items![JStory].Number == story && j.Items[JRestraint].Class == "JointRestraint" && j.Items[JRestraint].Format == 1)
                ?? OtherBases.Select(b => joints.LastOrDefault(j => Is(j, "Joint", 8) && j.Items![JStory].Number == b && j.Items[JRestraint].Class == "JointRestraint" && j.Items[JRestraint].Format == 1)).FirstOrDefault(j => j is not null)
                ?? (!Bare && joints.Any(j => Is(j, "Joint", 8)) ? null : ShapesList(ObjectsSection, JointList).LastOrDefault(j => Is(j, "Joint", 8) && j.Items![JStory].Number == ShapesStory(story, Stories().Count) && j.Items[JRestraint].Class == "JointRestraint" && j.Items[JRestraint].Format == 1))
                ?? JointOfColumnAlone(joints, true)
                ?? Firsts(ObjectsSection, JointList).LastOrDefault(j => j.Items![JStory].Number == FirstsStories && j.Items[JRestraint] is { Class: "JointRestraint", Format: 1 })
                ?? throw NoTemplate("a restrained joint at the base level")
            : OnStoryOrNear(joints, story, (j, st) => Is(j, "Joint", 8) && j.Items![JStory].Number == st && j.Items[JRestraint].Class is null && j.Items[JForces].Items is null)
                ?? (!Bare && joints.Any(j => Is(j, "Joint", 8)) ? null : OnStoryOrNear(ShapesList(ObjectsSection, JointList), ShapesStory(story, Stories().Count), (j, st) => Is(j, "Joint", 8) && j.Items![JStory].Number == st && j.Items[JRestraint].Class is null && j.Items[JForces].Items is null))
                ?? JointOfColumnAlone(joints, false) // every joint of the file carries a load (a SAFE 20.3 slab, 2026-12-31): one is copied without it
                ?? Firsts(ObjectsSection, JointList).LastOrDefault(j => j.Items![JStory].Number < FirstsStories && j.Items[JRestraint].Class is null && j.Items[JForces].Items is null)
                ?? throw NoTemplate($"a joint with no restraint or load at z = {N(z)}");
        int point;
        if (existing is not null) point = points.IndexOf(existing) + 1;
        else if (RestoreDroppedPoint(points, joints, x, y, dz) is { } restored) point = restored;
        else
        {
            point = AppendPoint(points, x, y, PointName(points), dz);
            points[point - 1].Field("Selected")!.Number = 1; // ETABS leaves the new plan point selected (R01)
        }

        var joint = Fresh(template);
        var f = joint.Items!;
        SetText(f[JName], name);
        f[JNumber].Number = point;
        f[JStory].Number = story;
        // A joint with nothing connected holds 0 in fields 29, 30, 32 and 47, whatever the joint copied held (Ahmed's run
        // copy R01, 2026-12-05: the base joint copied held 1, 5.67, 4501 and -1).
        // Fields 13 and 28 are 0 on a new joint too (R20).
        foreach (var k in new[] { 13, 28, 29, 30, 32, 47 }) Zero(f[k]);
        foreach (var (i, v) in new[] { (JX, x), (JY, y), (JZ, z - dz), (JX2, x), (JY2, y), (JZ2, z - dz) }) SetDouble(f[i], v);
        f[JConnected].Number = 0;
        f[JUserJoint].Number = 1;
        if (dz != 0) NotProven("an object with a joint between two levels, kept as ETABS keeps it");
        if (atBase && dz != 0 && f[5].Number == 12) f[5].Number = 7; // off the base level it is no base joint (F15 of refused-5, 2027-01-01)
        // Every joint SAFE 20.1 drew itself holds 7 in its flags field, where the model's own joints hold 0 (its saves 01
        // to 03 and 18, Ehab 2026-12-06).
        if (IsSafe20 && joint.Field("Flags") is { } jointFlags) jointFlags.Number = 7;
        var (types, numbers) = Connections(joint);
        types.Items = null;
        numbers.Items = null;
        if (!atBase)
        {
            // The first of field 20's flags: 1 on a joint with a column, 0 on a joint on its own (series 2, 30).
            if (f[20].Items is not { Count: > 0 } flags) throw NoTemplate("a joint's flags");
            flags[0].Number = 0;
            joints.Add(joint); added.Add(joint);
            Changed();
            return name;
        }
        // The restraint ETABS gave the new base joint: UX UY UZ, and 33 where a fixed base joint has 32.
        var restraint = f[JRestraint].Items!;
        var dofs = restraint[2].Items ?? throw NoTemplate("a joint restraint with its six directions");
        if (dofs.Count != 6) throw NoTemplate("a joint restraint with its six directions");
        for (var k = 0; k < 6; k++) dofs[k].Number = k < 3 ? 1 : 0;
        restraint[3].Number = 33;
        joints.Add(joint); added.Add(joint);
        return name;
    }

    /// <summary>Moves a joint in plan. Proven only for a joint not connected to anything, alone at its plan point,
    /// moved to a plan point not used yet, on its own level: ETABS then gives the plan point a new name and GUID in the
    /// same place of the list (the series moved joint 28 by 0.5 m in X).</summary>
    public void MoveJoint(string name, double dx, double dy, double dz)
    {
        if (dz != 0) throw Refused("a joint moved up or down; the series moved one only in plan");
        var joints = List(ObjectsSection, JointList, "joints");
        var joint = Find(joints, JName, name, "joint", "Joint", 8);
        var f = joint.Items!;
        if (f[JConnected].Number != 0 || Connections(joint).Types.Items is not null)
            throw Refused($"joint {name} has objects connected to it; the series moved only a joint with none");
        var point = (int)f[JNumber].Number;
        if (joints.Count(j => j != joint && j.Items![JNumber].Number == point) > 0)
            throw Refused($"joint {name} shares its plan point with other joints; the series moved only a joint alone at its point");
        var points = List(BaysSection, PointNameList, "plan points");
        double x = f[JX].Double + dx, y = f[JY].Double + dy;
        if (PointAt(points, x, y) is not null) throw Refused($"joint {name} moved onto a plan point used already");
        var bays = Model.Section(BaysSection).Items!;
        if (bays.Any(list => list.Items?.Any(b => (Is(b, "LineBay", 1) && (b.Items![4].Number == point || b.Items[5].Number == point))
                || (Is(b, "AreaBay", 1) && b.Items![5].Items?.Any(p => p.Number == point) == true)) == true))
            throw Refused($"joint {name}'s plan point is used by a bay");

        var old = Item(points, point, "plan point");
        var renamed = Fresh(old);
        SetText(renamed.Field("Name")!, NextNumber(points, 1));
        SetDouble(renamed.Field("X")!, x);
        SetDouble(renamed.Field("Y")!, y);
        points[point - 1] = renamed;
        foreach (var (i, v) in new[] { (JX, x), (JY, y), (JX2, x), (JY2, y) }) SetDouble(f[i], v);
        // ETABS put 0 in every plan point's and bay's flag when it moved the joint (06 of the series).
        AnalysisResults.ClearBayFlags(Model);
    }

    // ---------------------------------------------------------------- frames

    /// <summary>Adds a beam between two joints on the same level, with a frame section by name, as ETABS does: a beam
    /// bay between the two plan points (a new one after the last when there is none), the frame after the last, and both
    /// joints' connected objects. The series added beam 43 between joints 22 and 26 with BM300x500.</summary>
    /// <returns>The frame's name.</returns>
    public string AddFrame(string jointI, string jointJ, string section, string? name = null)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var i = Find(joints, JName, jointI, "joint", "Joint", 8);
        var j = Find(joints, JName, jointJ, "joint", "Joint", 8);
        if (i == j) throw Refused("a frame from a joint to itself");
        var (fi, fj) = (i.Items!, j.Items!);
        if (fi[JStory].Number != fj[JStory].Number || !SamePlace(fi[JZ].Double, fj[JZ].Double))
            throw Refused("a frame between two levels (a column or a brace); the series added only a beam on one level");
        // A joint with nothing connected yet (just added for this frame) gets its lists of connected objects, of the
        // kinds another joint's lists hold, and is no longer a joint on its own (field 15 at 0, as a new column's joints).
        foreach (var joint in new[] { i, j })
            if (Connections(joint).Types.Items is null)
            {
                var like = joints.Concat(ShapesList(ObjectsSection, JointList)).Select(Connections).FirstOrDefault(c => c.Types.Items is { Count: > 0 } && c.Numbers.Items is { Count: > 0 });
                if (like.Types is null) throw NoTemplate("a joint with something connected");
                var (types, numbers) = Connections(joint);
                types.Items = []; numbers.Items = [];
                lonely.Add((joint, like.Types.Items![0], like.Numbers.Items![0]));
                // SAFE 20.1 keeps a point the user drew before as the user's (its own save 02: joint 116 stayed 1).
                if (!IsSafe20 || added.Contains(joint)) joint.Items![JUserJoint].Number = 0;
            }
        var sectionIndex = SectionIndex(section);
        // SAFE 20.1 names a new object by the lowest free number (its own saves 02 and 03: joints 54 to 58, area 2).
        name ??= IsSafe20 ? FirstFreeNumber(frames, FName) : NextNumber(frames, FName);
        Unique(frames, FName, name, "frame");

        var template = FrameTemplate(frames, sectionIndex);
        int pi = (int)fi[JNumber].Number, pj = (int)fj[JNumber].Number;
        var bays = Bays();
        if (bays.Any(b => b.Items![4].Number == pj && b.Items[5].Number == pi && b.Items[6].Number == 0))
        {
            // ETABS keeps a beam turned the other way on a line of its own (X01, X02: one new line), so one drawn that way gets one too.
            if (IsSafe20) throw Refused("a beam drawn the other way along a bay that exists already");
            NotProvenInEtabs($"beam {name} drawn the other way along a line another beam has");
        }
        var bay = bays.FindIndex(b => b.Items![4].Number == pi && b.Items[5].Number == pj && b.Items[6].Number == 0) + 1;
        if (bay == 0)
        {
            var bayTemplate = bays.LastOrDefault(b => Is(b, "LineBay", 1) && b.Items![6].Number == 0) ?? Safe20BeamBay()
                ?? ShapesList(BaysSection, BeamBayList).LastOrDefault(b => Is(b, "LineBay", 1) && b.Items![6].Number == 0) ?? Firsts(BaysSection, BeamBayList).LastOrDefault(b => b.Items![6].Number == 0) ?? throw NoTemplate("a beam bay");
            var newBay = Fresh(bayTemplate);
            SetText(newBay.Items![1], BayLabel(bays, "B"));
            newBay.Items[4].Number = pi;
            newBay.Items[5].Number = pj;
            // ETABS leaves a new bay selected (R20, run copy 2026-12-05).
            if (newBay.Field("Selected") is { } selected) selected.Number = 1;
            bays.Add(newBay);
            bay = bays.Count;
        }

        var frame = Fresh(template);
        NoReleaseOrPier(frame);
        var f = frame.Items!;
        SetText(f[FName], name);
        f[FBay].Number = bay;
        f[FStory].Number = fi[JStory].Number;
        SetInts(f[FJoints], joints.IndexOf(i) + 1, joints.IndexOf(j) + 1);
        double xi = fi[JX].Double, yi = fi[JY].Double, zi = fi[JZ].Double, xj = fj[JX].Double, yj = fj[JY].Double, zj = fj[JZ].Double;
        StraightCurve(f[FCurve], xi, yi, zi, xj, yj, zj);
        var length = Math.Sqrt((xj - xi) * (xj - xi) + (yj - yi) * (yj - yi) + (zj - zi) * (zj - zi));
        SetDouble(f[FLength], length);
        BeamAxes(f[FAxes], (xj - xi) / length, (yj - yi) / length);
        GiveSection(f, sectionIndex);
        // The output stations of a beam: one per maximum spacing plus the two ends (the series: 6 m beams 14, the 8.49 m
        // beam 19, at 0.5 m). A frame crossing others gets more in the program; the program counts them again itself.
        // SAFE 20.1 counts whole spacings only: 177.6 at 24 gives 9, 288 gives 14 (its saves of beams, Ehab 2026-12-06).
        if (f[FStationsByLength].Number == 1)
            f[FStations].Number = Math.Max((long)(frame.Format == Safe20Frame ? Math.Floor(length / f[FMaxStation].Double + 1e-9) : Math.Ceiling(length / f[FMaxStation].Double)) + 2, f[FMinStations].Number);
        // What the analysis fills in starts at 0 on a new frame, whatever the frame copied held (R20: fields 15, 128,
        // One and Number, run copy 2026-12-05).
        foreach (var k in new[] { 15, frame.Format == Safe20Frame ? 120 : 128 }) Zero(f[k]);
        foreach (var n in new[] { "One", "Number" }) if (frame.Field(n) is { } v) Zero(v);
        frames.Add(frame);
        Connect(i, FrameObject, frames.Count);
        Connect(j, FrameObject, frames.Count);
        // SAFE 20.1's flags on a new beam's ends (its own save 02): a joint drawn with the beam gets the first flag, a
        // point drawn before gets flags 2 to 9.
        if (frame.Format == Safe20Frame)
            foreach (var end in new[] { i, j })
                if (end.Items![20].Items is { Count: > 9 } flags)
                {
                    if (added.Contains(end)) flags[0].Number = 1;
                    else for (var k = 2; k <= 9; k++) flags[k].Number = 1;
                }
        return name;
    }

    /// <summary>Adds a column from one story level to the next above, at a plan point not used yet, as ETABS 23.2 did for
    /// a column added by coordinates (117 of series 3: (9, 6) m from z = 3 to 6.5 m in COL400, frame 44): a new plan
    /// point and column bay, both left selected; a joint at each end named by the lowest free numbers, copied from a
    /// joint of a column alone on its level; and the frame after the last, copied from a column with nothing assigned,
    /// with the values the program gave a column made this way (its curve's end flags, field 127, its auto mesh
    /// record's 31.75, 1 and 256, and no frame numbering yet).</summary>
    /// <returns>The frame's name.</returns>
    public string AddColumn(double x, double y, double zBottom, double zTop, string section, string? name = null)
    {
        StartList(ObjectsSection, FrameList); StartList(BaysSection, ColumnBayList);
        if (IsSafe20) return Safe20AddColumn(x, y, zBottom, zTop, section, name);
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var points = List(BaysSection, PointNameList, "plan points");
        var stories = Stories();
        int bottom = StoryAt(stories, zBottom), top = StoryAt(stories, zTop);
        // One over several stories has their number in its bay (F01 and F04, ETABS 23.2's own drawing, 2026-12-31).
        var over = bottom - top;
        if (over < 1) throw Refused("a column that does not go up");
        // A plan point there already (a column stacked on one this save added, a template's column line) is shared: a
        // joint already on either level is the column's end, and a column bay on the point is its bay.
        var existing = PointAt(points, x, y);
        var sectionIndex = SectionIndex(section);
        name ??= FirstFreeNumber(frames, FName);
        Unique(frames, FName, name, "frame");

        // At the base the joint copied is a restrained one (Ahmed's run copy R02, 2026-12-05: ETABS gives the new base
        // joint the pinned restraint UX UY UZ, as for a joint added there alone).
        var baseLevel = stories.Count;
        bool Alone(Value j, int story) => Is(j, "Joint", 8) && j.Items![JStory].Number == story && j.Items[JForces].Items is null
            && (story == baseLevel || OtherBases.Contains(story) ? j.Items[JRestraint].Class == "JointRestraint" && j.Items[JRestraint].Format == 1 && j.Items[JRestraint].Items![2].Items?.Count == 6 : j.Items[JRestraint].Class is null)
            && j.Items[JConnected].Number == 1 && Connections(j).Types.Items is [{ Number: FrameObject }];
        // A model with no column alone on a level (00-base, every-command test 2026-12-06): a free joint of that level
        // joined only to frames is copied, made one of a column alone as ETABS made joints 29 and 30 of its own new column
        // at a free plan point (29 of series 2): one object connected, field 20's flags 2 to 9 at 0, the others as the copy.
        var madeAlone = new HashSet<Value>();
        bool Framed(Value j, int story) => Is(j, "Joint", 8) && j.Items![JStory].Number == story && j.Items[JForces].Items is null && j.Items[JRestraint].Class is null
            && j.Items[JConnected].Number >= 1 && Connections(j).Types.Items is { Count: > 0 } types && types.All(t => t.Number == FrameObject)
            && Connections(j).Numbers.Items?.Count == types.Count && j.Items[20].Items is { Count: >= 10 };
        // A model whose every joint above the base carries a floor or a wall (RS1P.EDB, 2026-12-31): such a joint is copied and made one of a
        // column alone too. It differs from one in what is set again below (14, 20, 29, 32, 48); one that holds more in 13, 28 or 39 to 46 is not taken.
        bool Floored(Value j, int story) => Is(j, "Joint", 8) && j.Items![JStory].Number == story && j.Items[JForces].Items is null && j.Items[JRestraint].Class is null
            && j.Items[JConnected].Number >= 1 && Connections(j) is { Types.Items: { Count: > 0 } kinds, Numbers.Items: { } which } && which.Count == kinds.Count && j.Items[20].Items is { Count: >= 10 }
            && Enumerable.Range(39, 8).Concat([13, 28]).All(k => j.Items[k] is { Class: null, Items: null, Number: 0 } v && (v.Kind != Kind.Double || v.Double == 0));
        Value? AloneOrFramed(int story)
        {
            if (story == baseLevel) return joints.LastOrDefault(j => Alone(j, story)) ?? OtherBases.Select(b => joints.LastOrDefault(j => Alone(j, b))).FirstOrDefault(j => j is not null) ?? FromShapes(story);
            if (OnStoryOrNear(joints, story, Alone) is { } alone) return alone;
            // A level whose joints all carry a floor or a load has neither: the joint is copied from the nearest other level, as on a
            // story with no joint yet (template staggered_truss on 00-base, whose Story2 has two floors, 2026-12-22).
            if (OnStoryOrNear(joints, story, Framed) is not { } framed)
            {
                if (OnStoryOrNear(joints, story, Alone, evenIfJointsThere: true) is { } far) return far;
                if ((OnStoryOrNear(joints, story, Framed, evenIfJointsThere: true) ?? OnStoryOrNear(joints, story, Floored, evenIfJointsThere: true)) is not { } farFramed) return FromShapes(story);
                framed = farFramed;
            }
            madeAlone.Add(framed);
            return framed;
        }
        // A model with no joint to copy (a new model saved into the program's own generic file once its objects are
        // deleted, Ehab 2026-12-07): the joint is copied from the shapes file, from the same place counted from the base.
        Value? FromShapes(int story)
        {
            if (joints.Any(j => Is(j, "Joint", 8))) return null;
            var (others, otherBase) = (ShapesList(ObjectsSection, JointList), shapes is not null ? StoriesOf(shapes).Count : Bare ? FirstsStories : 0);
            return From(others, otherBase, ShapesStory(story, baseLevel));
        }
        Value? From(List<Value> others, int otherBase, int at)
        {
            bool AloneThere(Value j, int st) => Is(j, "Joint", 8) && j.Items![JStory].Number == st && j.Items[JForces].Items is null
                && (st == otherBase ? j.Items[JRestraint].Class == "JointRestraint" && j.Items[JRestraint].Format == 1 && j.Items[JRestraint].Items![2].Items?.Count == 6 : j.Items[JRestraint].Class is null)
                && j.Items[JConnected].Number == 1 && Connections(j).Types.Items is [{ Number: FrameObject }];
            if (at == otherBase) return others.LastOrDefault(j => AloneThere(j, at));
            if (OnStoryOrNear(others, at, AloneThere) is { } alone) return alone;
            if (OnStoryOrNear(others, at, Framed) is not { } framed) return null;
            madeAlone.Add(framed);
            return framed;
        }
        var jointTemplates = new[] { bottom, top }.Select(story => AloneOrFramed(story) ?? JointOfColumnAlone(joints, story == baseLevel)
            ?? From(Firsts(ObjectsSection, JointList), FirstsStories, story == baseLevel ? FirstsStories : FirstsStories - 1)
            ?? throw NoTemplate($"a joint of a column alone on story level {story}")).ToList();
        // Not one without a section in SAFE: it stands in the null lines' list (SAFE 23.1, whose only columns were such, 2027-01-02).
        bool Plain(Value f, bool strict) => Is(f, "Frame", 17) && f.Items![FKind].Number == ColumnKind && !(IsSafeFile && f.Field("Kind2")?.Number == NullLineKind2) && f.Items[FModifier].Class is null && (!strict || f.Items[FOffset].Class is null)
            && (!strict || f.Items[FRebarRatio].Class is null) && (!strict || f.Items[FPointLoads].Items is null && f.Items[FLoads].Items is null && f.Items[FLoads2].Items is null)
            && f.Items[FJoints].Items?.Count == 2 && f.Items[FCurve].Class == "CurveData" && f.Items[FAutoMesh].Class == "S_FrameAutoMesh";
        // A real model's columns all carry an insertion offset, a creep ratio record or loads (Ahmed's run copy, 2026-12-05:
        // every column has a temperature load); a new column has none of them (R02), so one is copied without them.
        var template = frames.LastOrDefault(f => Plain(f, true)) ?? frames.LastOrDefault(f => Plain(f, false))
            ?? ShapesList(ObjectsSection, FrameList).LastOrDefault(f => Plain(f, true)) ?? ShapesList(ObjectsSection, FrameList).LastOrDefault(f => Plain(f, false))
            ?? FirstColumn(frames, 17) ?? Firsts(ObjectsSection, FrameList).LastOrDefault(f => Plain(f, true)) ?? throw NoTemplate("a column with nothing assigned");
        var columnBays = List(BaysSection, ColumnBayList, "column bays");
        bool ColumnBay(Value b) => Is(b, "LineBay", 1) && b.Items![4].Number == b.Items[5].Number && b.Items[6].Number == 1;
        var bayTemplate = columnBays.LastOrDefault(ColumnBay) ?? ShapesList(BaysSection, ColumnBayList).LastOrDefault(ColumnBay)
            ?? FirstColumnBay() ?? Firsts(BaysSection, ColumnBayList).LastOrDefault(ColumnBay) ?? throw NoTemplate("a column bay");

        int point;
        if (existing is not null) point = points.IndexOf(existing) + 1;
        else if (RestoreDroppedPoint(points, joints, x, y, 0) is { } restored) point = restored;
        else
        {
            point = AppendPoint(points, x, y, PointName(points));
            points[point - 1].Field("Selected")!.Number = 1;
        }
        var bayAt = existing is null ? 0 : columnBays.FindIndex(b => Is(b, "LineBay", 1) && b.Items![4].Number == point && b.Items[5].Number == point && b.Items[6].Number == over) + 1;
        if (bayAt > 0 && !secondOnLine && frames.Any(f => Is(f, "Frame", 17) && f.Items![FKind].Number == ColumnKind && f.Items[FBay].Number == bayAt && f.Items[FStory].Number == top))
            throw Refused($"a second column at plan point {existing!.Field("Name")!.Text} on the same story, which is there already");
        if (bayAt > 0)
        {
            if (NewLabel is { Length: > 0 } wanted && columnBays[bayAt - 1].Items![1].Text != wanted)
                throw Refused($"column label {wanted} on plan point {existing!.Field("Name")!.Text}, whose column line is labelled {columnBays[bayAt - 1].Items![1].Text}");
            NewLabel = null;
        }
        else
        {
            var bay = Fresh(bayTemplate);
            SetText(bay.Items![1], BayLabel(columnBays, "C"));
            bay.Items[4].Number = point;
            bay.Items[5].Number = point;
            bay.Items[6].Number = over;
            bay.Field("Selected")!.Number = 1;
            columnBays.Add(bay);
            bayAt = columnBays.Count;
        }

        var frameNumber = frames.Count + 1;
        var ends = new List<int>();
        LastColumnBase = null;
        LastColumnJoints = [];
        foreach (var (story, z, like) in new[] { (bottom, zBottom, jointTemplates[0]), (top, zTop, jointTemplates[1]) })
        {
            if (joints.FindIndex(j => Is(j, "Joint", 8) && j.Items![JNumber].Number == point && j.Items[JStory].Number == story) is var there && there >= 0)
            {
                Connect(joints[there], FrameObject, frameNumber);
                ends.Add(there + 1);
                continue;
            }
            var joint = Fresh(like);
            var f = joint.Items!;
            if (madeAlone.Contains(like))
            {
                f[JConnected].Number = 1;
                for (var k = 2; k <= 9; k++) f[20].Items![k].Number = 0;
                var (types, numbers) = Connections(joint);
                types.Items!.RemoveRange(1, types.Items.Count - 1);
                types.Items[0].Number = FrameObject;
                numbers.Items!.RemoveRange(1, numbers.Items.Count - 1);
            }
            // Field 20's first flag is 1 on the top story's joints only (29 of series 2): a joint copied from another level gets its own.
            if (story != baseLevel && f[JStory].Number != story && f[20].Items is { Count: > 0 } marks) marks[0].Number = story == 1 ? 1 : 0;
            SetText(f[JName], FirstFreeNumber(joints, JName));
            f[JNumber].Number = point;
            f[JStory].Number = story;
            foreach (var (i, v) in new[] { (JX, x), (JY, y), (JZ, z), (JX2, x), (JY2, y), (JZ2, z) }) SetDouble(f[i], v);
            // ETABS keeps the level's own elevation as Z, and 0 in fields 15, 29, 30, 32, 47 and 48 of a new column's
            // joints, whatever the joint copied held (Ahmed's run copy R02, 2026-12-05).
            SetDouble(f[JZ], stories[story - 1].Field("Elevation")!.Double);
            foreach (var k in new[] { JUserJoint, 29, 30, 32, 47, 48 })
                if (f[k].Kind == Kind.Double) SetDouble(f[k], 0);
                else if (f[k].Kind is Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64) f[k].Number = 0;
            Connections(joint).Numbers.Items![0].Number = frameNumber;
            if (story == baseLevel)
            {
                var restraint = f[JRestraint].Items!;
                for (var k = 0; k < 6; k++) restraint[2].Items![k].Number = k < 3 ? 1 : 0;
                restraint[1].Number = 0;
                restraint[3].Number = 33;
            }
            joints.Add(joint);
            ends.Add(joints.Count);
            if (story == baseLevel) LastColumnBase = f[JName].Text;
            LastColumnJoints.Add(f[JName].Text);
        }

        var frame = Fresh(template);
        NoReleaseOrPier(frame);
        var g = frame.Items!;
        foreach (var k in new[] { FOffset, FRebarRatio }) if (g[k].Class is not null) g[k] = new Value { Kind = g[k].Kind, Name = g[k].Name };
        foreach (var k in LoadListsAt(frame)) g[k].Items = null;
        SetText(g[FName], name);
        g[FBay].Number = bayAt;
        g[FStory].Number = top;
        SetInts(g[FJoints], ends[0], ends[1]);
        StraightCurve(g[FCurve], x, y, stories[bottom - 1].Field("Elevation")!.Double, x, y, stories[top - 1].Field("Elevation")!.Double);
        // A new column is not turned and holds 0 in fields 15 and 128, whatever the column copied held (R02).
        SetDouble(g[FAngle], 0);
        if (g[FAxes].Items is { Count: 9 } ax) { SetDouble(ax[1], 1); SetDouble(ax[2], 0); SetDouble(ax[4], 0); SetDouble(ax[5], 1); }
        if (g[15].Kind == Kind.Double) SetDouble(g[15], 0);
        if (g[128].Kind is Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64) g[128].Number = 0;
        var curve = g[FCurve].Items!;
        if (curve[8].Items is not { Count: 3 } atI || curve[9].Items is not { Count: 3 } atJ) throw NoTemplate("a column curve's end flags");
        SetDouble(atI[0], 1); SetDouble(atJ[1], 1);
        SetDouble(g[FLength], zTop - zBottom);
        GiveSection(g, sectionIndex);
        if (g[FMadeByCoordinates].Items is not { Count: > 0 } made) throw NoTemplate("a column's field 127");
        made[0].Number = 1;
        for (var k = 39; k <= 46; k++) g[k].Number = 0;
        frame.Field("One")!.Number = 0;
        frame.Field("Number")!.Number = 0;
        var mesh = g[FAutoMesh].Items?.ElementAtOrDefault(11)?.Items?.ElementAtOrDefault(3)?.Items; // ETABS 20.1 keeps a shorter record
        // A column copied from a model with no meshed record (29 of series 2, on 10-unlocked): ETABS's own new column kept
        // the auto mesh record of the column it is like, unchanged.
        // So does one whose place for it is empty: a file with design overwrites and no analysis (strips.EDB, 2026-12-31).
        if (mesh is null) { frames.Add(frame); Changed(); return name; }
        if (mesh is not { Count: > 94 }) throw NoTemplate("a column's auto mesh record");
        // 31.75 mm in the file's length unit: the auto mesh record's field 8 holds 76.2 mm (3 in) in every model seen, 76.2
        // in a millimetre file and 0.0762 in Ahmed's run copy, in metres (R02, 2026-12-05).
        var meshRecord = g[FAutoMesh].Items!;
        // Millimetres per file length unit, a power of ten (1 or 1000), so 31.75 / 1000 gives ETABS's 0.03175 exactly.
        var perUnit = meshRecord[8].Kind == Kind.Double && meshRecord[8].Double > 0 ? Math.Pow(10, Math.Round(Math.Log10(76.2 / meshRecord[8].Double))) : 1;
        SetDouble(mesh[15], 1); SetDouble(mesh[16], 1); SetDouble(mesh[33], 31.75 / perUnit);
        mesh[74].Number = 1;
        // "To be meshed": a byte of its own at place 95 in ETABS 23's record (AnalysisResults.ModelChanged clears the same
        // one). The older record, format 2, has no such byte and keeps the place it always had here.
        if (mesh.Count > 95 && mesh[95].Kind == Kind.Byte) mesh[95].Number = 1; else mesh[94].Number = 256;
        // The record's own section and field 9 (R02: the column's section, and 1 where the column copied held -3).
        if (meshRecord[11].Items?.ElementAtOrDefault(3)?.Field("Section") is { } meshSection) meshSection.Number = sectionIndex;
        if (mesh[9].Kind is Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64) mesh[9].Number = 1;
        frames.Add(frame);
        Changed();
        return name;
    }

    /// <summary>The joint the last AddColumn made at the base level (null when its bottom is on a story above), so a
    /// save can give it the restraint the Engine has (a replicated column keeps its own).</summary>
    public string? LastColumnBase { get; private set; }

    /// <summary>The joints the last AddColumn made, bottom then top, so a beam added in the same save can end on them.</summary>
    public List<string> LastColumnJoints { get; private set; } = [];

    const int ColumnKind = 1, ColumnBayList = 1, FMadeByCoordinates = 127, FAutoMesh = 150;

    /// <summary>The label the next new bay gets, when the caller names it (the Engine's own label for a beam, column, floor
    /// or wall it made: EdbSave); null gives the program's own, the lowest free number (NextLabel). Taken once.</summary>
    public string? NewLabel { get; set; }

    /// <summary>The name the next new plan point gets, when the caller names it (the Engine's own point name); null
    /// gives the program's own, the lowest free number. Taken once.</summary>
    public string? NewPointName { get; set; }

    string BayLabel(List<Value> bays, string prefix)
    {
        if (NewLabel is not { Length: > 0 } wanted) return NextLabel(bays, prefix);
        NewLabel = null;
        if (bays.Any(b => b.Items![1].Text == wanted)) return StandInFor(bays, wanted) ?? throw Refused($"label {wanted}, which another bay has");
        return wanted;
    }

    string PointName(List<Value> points)
    {
        if (NewPointName is not { Length: > 0 } wanted) return FirstFreeNumber(points, 1);
        NewPointName = null;
        // A joint the user drew alone stands on such a point too: that one keeps its name.
        var lone = points.FindIndex(p => p.Items is { Count: > 1 } i && i[1].Text == wanted) + 1;
        if (lone == 0 || !List(ObjectsSection, JointList, "joints").Any(j => Is(j, "Joint", 8) && j.Items![JNumber].Number == lone && j.Items[JUserJoint].Number != 0 && BitConverter.ToInt32(j.Items[28].Bytes, 0) == 0)) FreeOfCentre(points, wanted);
        if (points.Any(p => p.Items?[1].Text == wanted)) throw Refused($"plan point name {wanted}, which another plan point has");
        return wanted;
    }

    /// <summary>A run leaves a plan point at the centre of each diaphragm, marked with a 1 in its last place; no table or .e2k
    /// lists it, so the Engine may name a new joint as it is named, and the save was refused (RS1P.EDB, 2026-12-31: points 17 to
    /// 20 beside the 16 of the model). The file points at it by its place, so it takes the next free number.</summary>
    public static void FreeOfCentre(List<Value> points, string wanted)
    {
        if (points.Find(p => p.Items is { Count: > CentreMark } i && i[1].Text == wanted && i[CentreMark].Number == 1) is { } centre) SetText(centre.Items![1], FirstFreeNumber(points, 1));
    }
    const int CentreMark = 11;

    /// <summary>The lowest number name not used yet: the program's name for a joint, plan point or frame made by
    /// coordinates (117 of series 3: plan point 11 beside 12, joints 28 and then 32).</summary>
    static string FirstFreeNumber(List<Value> list, int field)
    {
        var used = new HashSet<long>();
        foreach (var v in list)
            if (long.TryParse(v.Items?[field].Text, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) used.Add(n);
        long next = 1;
        while (used.Contains(next)) next++;
        return next.ToString(CultureInfo.InvariantCulture);
    }

    static bool IsNoSection(string section) => section.Equals("None", StringComparison.OrdinalIgnoreCase);

    /// <summary>A beam between two joints, with a section or without one: a beam drawn and made into a slab before the save has none
    /// (2026-12-31). It is drawn with a section the file's beams have, and given None after it.</summary>
    internal string DrawBeam(string jointI, string jointJ, string section)
    {
        var ends = new[] { jointI, jointJ }.Select(n => Find(List(ObjectsSection, JointList, "joints"), JName, n, "joint", "Joint", 8).Items!).ToList();
        // One whose ends are at two heights (F12 and F17 of refused-5, ETABS 23.2's own, 2027-01-01).
        if ((IsEtabsFile || IsSafeFile) && (ends[0][JStory].Number != ends[1][JStory].Number || !SamePlace(ends[0][JZ].Double, ends[1][JZ].Double))) return AddBrace(jointI, jointJ, section, beam: true);
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? [];
        if (!IsNoSection(section) || sections.Exists(s => s.Field("Name")?.Text == section)) return AddFrame(jointI, jointJ, section);
        var beam = List(ObjectsSection, FrameList, "frames").Where(f => f.Items![FKind].Number == BeamKind && f.Items[FSection].Number > 0).Select(f => (int)f.Items![FSection].Number).FirstOrDefault(1);
        var made = AddFrame(jointI, jointJ, sections.ElementAtOrDefault(beam - 1)?.Field("Name")?.Text ?? throw NoTemplate("a frame section"));
        SetFrameSection(made, section);
        return made;
    }

    /// <summary>Gives a frame another frame section, by name: the one field the series changed (beam 43 to BM300x600).</summary>
    public void SetFrameSection(string frame, string section)
    {
        var record = FindFrame(frame);
        // No section (Convert Beams to Slab Areas, ETABS 23.2's own saves B0 to B3 of 2026-12-31): the section 0 and the
        // design procedure 7 (none), nothing else of the frame changed. SAFE 23.0.1's own files keep their 108 lines without a section
        // the same way (safe-samples, 2026-12-31); one made so by the Engine has not been opened in SAFE.
        if (IsNoSection(section) && Model.Section(PropertiesSection).Field("FrameSections")?.Items?.Exists(s => s.Field("Name")?.Text == section) != true)
        {
            record.Items![FSection].Number = 0;
            record.Items[FDesignProcedure].Number = NoDesign;
            SetDouble(record.Items[FAutoList], 0);
            return;
        }
        GiveSection(record.Items!, SectionIndex(section));
    }

    /// <summary>Deletes a frame as ETABS did in the series (beam 43): the frame, its place in both joints' connected
    /// objects, and its bay when no other frame uses it. Proven only for the last frame of the list, whose bay is the
    /// last bay, in a model whose groups list no frames: deleting another would renumber every later frame and bay,
    /// which the series did not show.</summary>
    public void DeleteFrame(string name) => DeleteFrameAnywhere(name);

    /// <summary>Adds a frame section the size of another rectangular concrete section times a scale (the series added
    /// COL500, 0.5 x 0.5 m, beside COL400): every property scales with the size, the bars keep their cover. Only a
    /// section of the same proportions is proven: the program's torsion constant and shear areas for another ratio of
    /// depth to width are not known here, so another size is refused.</summary>
    /// <summary>Whether ETABS computed the frame section: it has an outline (Polygons) of its own. A new model's ConcBm and
    /// ConcCol have none, only the program's rough defaults, until the engineer opens them (00-base).</summary>
    public static bool HasOutline(ProgramModel model, string name)
        => model.Section(PropertiesSection).Field("FrameSections")?.Items?.FirstOrDefault(s => s.Field("Name")?.Text == name)?.Field("Polygons")?.Items is { Count: > 0 };

    public void AddFrameSection(string name, string like, double depth, double width)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var sibling = sections.FirstOrDefault(s => s.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        // Field 6 is the material (EdbModel); the copy is of a concrete rectangle.
        // SAFE 20.1 keeps frame sections in format 14, with one more value before the area: every field from the area on
        // is one place later (Ehab 2026-12-06, its own save of CPM-B1 23.6 x 11.8 beside the column section COL).
        var safe20 = IsSafe20;
        var o = safe20 ? 1 : 0;
        if (!Is(sibling, "FrameSection", safe20 ? 14 : 19) || sibling.Field("ShapeType")!.Number != 2 && MaterialTypeAt((int)sibling.Items![FrameSectionMaterial].Number) != ConcreteType || sibling.Field("Shape")!.Number != 8)
            throw Refused($"a section like {like}, which is not a rectangular concrete section");
        var f = sibling.Items!;
        double t3 = f[12].Double, t2 = f[13].Double;
        if (f[17 + o].Double != t2 && !TakesSeeds) throw NoTemplate($"a rectangular section whose width is written twice ({like})");
        if (depth <= 0 || width <= 0) throw Refused($"a section {N(depth)} x {N(width)}");
        double k = depth / t3, kx = width / t2;
        var proportional = Math.Abs(kx - k) <= 1e-12 * Math.Max(1, k);
        // SAFE 20.1 turned COL (12 x 36) into CPM-B1 (23.6 x 11.8) itself, its outline and bars scaled the same way.
        if (!proportional && !safe20 && (depth > width && t3 < t2 || depth < width && t3 > t2))
            throw Refused($"a section {N(depth)} x {N(width)} turned the other way from {like} ({N(t3)} x {N(t2)})");

        var section = Fresh(sibling);
        var s = section.Items!;
        SetText(s[0], name);
        // One that came from a property file keeps that file's name of it (ConcCol of a model first made in ETABS 9): not the new one's.
        if (TakesSeeds) foreach (var t in new[] { 1, 4, 5, 10, 11 }) if (s[t].Kind == Kind.Text && s[t].Text.Length > 0) SetText(s[t], "");
        SetDouble(s[12], depth);
        SetDouble(s[13], width);
        SetDouble(s[17 + o], width);
        if (proportional)
        {
            // Area, torsion, inertia, shear areas, section moduli, plastic moduli, radii of gyration, principal inertia.
            foreach (var (index, power) in new[] { (33, 2), (34, 2), (35, 4), (36, 4), (37, 4), (38, 4), (39, 2), (40, 2), (41, 3), (42, 3), (43, 3), (44, 3), (45, 3), (46, 3), (47, 1), (48, 1), (50, 4), (51, 4) })
                SetDouble(s[index + o], s[index + o].Double * Math.Pow(k, power));
        }
        else
        {
            // Another shape of rectangle (R03 of the big test on Ahmed's run copy, 2026-12-05: 0.65 x 0.35 from
            // B1000x1700-T). The closed forms for area, inertia, moduli and radii; the shear areas keep the sibling's
            // share of the area (ETABS gives every rectangle 0.833333216667 of it); the torsion constant from
            // RectangleTorsion, the mesh ETABS 23.2 uses (it reproduces all 30 rectangles of the run copy).
            double area = depth * width, i33 = width * depth * depth * depth / 12, i22 = depth * width * width * width / 12;
            double shear2 = f[39 + o].Double / f[33 + o].Double, shear3 = f[40 + o].Double / f[33 + o].Double;
            var values = new (int, double)[]
            {
                (33, area), (34, area), (35, safe20 ? Safe20RectangleTorsion(depth, width) : RectangleTorsion(depth, width)), (36, i33), (37, i22), (38, safe20 ? -0.0 : 0),
                (39, shear2 * area), (40, shear3 * area), (41, width * depth * depth / 6), (42, width * depth * depth / 6),
                (43, depth * width * width / 6), (44, depth * width * width / 6), (45, width * depth * depth / 4), (46, depth * width * width / 4),
                (47, depth / Math.Sqrt(12)), (48, width / Math.Sqrt(12)), (50, Math.Max(i33, i22)), (51, Math.Min(i33, i22)),
            };
            foreach (var (index, value) in values) SetDouble(s[index + o], value);
            // SAFE 20.1 turns the principal axes by 90 degrees when I33 is the larger (its CPM-B1, 0 on COL, which is wider
            // than deep).
            if (safe20) SetDouble(section.Field("PrincipalAngle")!, i33 > i22 ? 90 : 0);
        }
        if (safe20) section.Field("Color")!.Number = Safe20SpringColour; // the colour SAFE 20.1 gave CPM-B1, as its new springs
        var polygons = section.Field("Polygons")?.Items ?? throw NoTemplate($"the outline of {like}");
        foreach (var polygon in polygons)
        {
            foreach (var point in polygon.Field("Points")?.Items ?? [])
            {
                SetDouble(point.Field("X")!, point.Field("X")!.Double * kx);
                SetDouble(point.Field("Y")!, point.Field("Y")!.Double * k);
            }
            // A curve's x values (field 4) and y values (field 5).
            foreach (var curve in polygon.Field("Curves")?.Items ?? [])
                for (var c = 4; c <= 5; c++)
                    foreach (var v in curve.Items![c].Items!) SetDouble(v, v.Double * (c == 4 ? kx : k));
        }
        var rebars = section.Field("Rebars")?.Items ?? [];
        if (rebars.Count > 0)
        {
            // The bars keep their cover: a bar at the low face stays, one at the high face moves with it, the ones
            // between are spread evenly again.
            double cx = rebars.Min(r => r.Field("X")!.Double), cy = rebars.Min(r => r.Field("Y")!.Double);
            foreach (var bar in rebars)
            {
                SetDouble(bar.Field("X")!, Spread(bar.Field("X")!.Double, cx, t2, width));
                SetDouble(bar.Field("Y")!, Spread(bar.Field("Y")!.Double, cy, t3, depth));
            }
        }
        // The notional size for creep and shrinkage, twice the area over the perimeter.
        if (section.Field("TimeDependent") is { Items: { Count: > 1 } time } && time[1].Kind == Kind.Double)
            SetDouble(time[1], proportional ? time[1].Double * k : depth * width / (depth + width));
        sections.Add(section);
    }

    /// <summary>The torsion constant of a solid rectangle as SAFE 20.1 works it out, the series formula a b^3 (1/3 - 0.21
    /// (b/a)(1 - b^4 / 12 a^4)), a the long side: it gives its COL (12 x 36, 16385.92) and CPM-B1 (23.6 x 11.8,
    /// 8874.95715241667) to the last digit (Ehab 2026-12-06).</summary>
    public static double Safe20RectangleTorsion(double depth, double width)
    {
        double a = Math.Max(depth, width), b = Math.Min(depth, width);
        return a * b * b * b * (1.0 / 3 - 0.21 * (b / a) * (1 - b * b * b * b / (12 * a * a * a * a)));
    }

    /// <summary>The torsion constant of a solid rectangle as ETABS 23.2 works it out: the warping function on a mesh
    /// of four-node squares, about 400 of them, ceil(sqrt(400 r)) along the long side and ceil(sqrt(400 / r)) along the
    /// short one (r the long side over the short), two by two Gauss points. Found from the 30 rectangles of Ahmed's run
    /// copy (2026-12-05); every one agrees to the last digit or two (C900x900 0.09243490272, 20 x 20).</summary>
    public static double RectangleTorsion(double depth, double width)
    {
        double a = Math.Max(depth, width), b = Math.Min(depth, width), r = a / b;
        int nb = (int)Math.Ceiling(Math.Sqrt(400 / r) - 1e-9), na = (int)Math.Ceiling(Math.Sqrt(400 * r) - 1e-9);
        // Nodes numbered across the short side first, so the stiffness is banded with half width nb + 2.
        int row = nb + 1, n = row * (na + 1), band = row + 2;
        var k = new double[n, band];
        var load = new double[n];
        double polar = 0, hx = b / nb, hy = a / na, g = 1 / Math.Sqrt(3);
        double[] gp = [-g, g];
        for (var j = 0; j < na; j++)
            for (var i = 0; i < nb; i++)
            {
                int[] ids = [j * row + i, j * row + i + 1, (j + 1) * row + i + 1, (j + 1) * row + i];
                double x0 = -b / 2 + i * hx, y0 = -a / 2 + j * hy;
                foreach (var xi in gp)
                    foreach (var eta in gp)
                    {
                        double[] dx = [-(1 - eta) / 2 / hx, (1 - eta) / 2 / hx, (1 + eta) / 2 / hx, -(1 + eta) / 2 / hx];
                        double[] dy = [-(1 - xi) / 2 / hy, -(1 + xi) / 2 / hy, (1 + xi) / 2 / hy, (1 - xi) / 2 / hy];
                        double x = x0 + (1 + xi) / 2 * hx, y = y0 + (1 + eta) / 2 * hy, w = hx * hy / 4;
                        polar += (x * x + y * y) * w;
                        for (var p = 0; p < 4; p++)
                        {
                            load[ids[p]] += (dx[p] * y - dy[p] * x) * w;
                            for (var q = 0; q < 4; q++)
                                if (ids[q] >= ids[p]) k[ids[p], ids[q] - ids[p]] += (dx[p] * dx[q] + dy[p] * dy[q]) * w;
                        }
                    }
            }
        // The warping function is free to within a constant: hold the first node.
        k[0, 0] += 1e10;
        // Banded Cholesky, then forward and back substitution.
        for (var i = 0; i < n; i++)
        {
            for (var m = Math.Max(0, i - band + 1); m < i; m++)
            {
                var lmi = k[m, i - m];
                for (var c = i; c < Math.Min(n, m + band); c++) k[i, c - i] -= lmi * k[m, c - m];
            }
            var d = Math.Sqrt(k[i, 0]);
            k[i, 0] = d;
            for (var c = i + 1; c < Math.Min(n, i + band); c++) k[i, c - i] /= d;
        }
        var z = (double[])load.Clone();
        for (var i = 0; i < n; i++)
        {
            for (var m = Math.Max(0, i - band + 1); m < i; m++) z[i] -= k[m, i - m] * z[m];
            z[i] /= k[i, 0];
        }
        for (var i = n - 1; i >= 0; i--)
        {
            for (var c = i + 1; c < Math.Min(n, i + band); c++) z[i] -= k[i, c - i] * z[c];
            z[i] /= k[i, 0];
        }
        var work = 0.0;
        for (var i = 0; i < n; i++) work += z[i] * load[i];
        return polar - work;
    }

    static double Spread(double c, double cover, double size, double newSize)
    {
        if (Math.Abs(c - cover) < 1e-9 * size) return cover;
        if (Math.Abs(c - (size - cover)) < 1e-9 * size) return newSize - cover;
        return cover + (c - cover) * (newSize - 2 * cover) / (size - 2 * cover);
    }

    // ---------------------------------------------------------------- areas

    /// <summary>The shell's fields with one entry per corner (R38 and every floor of 5 to 47 corners on Ahmed's run copy,
    /// 2026-12-06): the edges, fields 57 and 62, the leg materials, field 108 and the edge releases. The joints (field 6)
    /// are set from the corners themselves.</summary>
    static readonly int[] ManyCornerFields = [SCurves, 57, 62, 105, 108, 110];

    /// <summary>The same per-corner fields in SAFE 20.1's Shell@28: the leg materials, the joint offsets and the edge
    /// releases sit at 112, 115 and 117 there. SAFE 23.01's floors of 5 to 49 corners (pc-captures/safe-samples, Shell@29
    /// with the same records at 104, 107 and 109) hold one entry per corner in each, with field 21 four entries and the
    /// polar moment as FanPolar works it (2026-12-17).</summary>
    static readonly int[] Safe20ManyCornerFields = [SCurves, 57, 62, 112, 115, 117];

    /// <summary>The polar moment of an area of five or more corners about its centroid, as ETABS 23.2 works it (R38, and
    /// the run copy's floors of 6 and 19 corners, to the last bit): a fan of triangles from the first corner, in the plan's
    /// own coordinates, each triangle's own polar moment moved to the origin, then moved to the area's centroid.</summary>
    public static double FanPolar(IReadOnlyList<(double X, double Y)> p)
    {
        double a = 0, sx = 0, sy = 0, j = 0;
        for (var k = 1; k < p.Count - 1; k++)
        {
            var (x0, y0) = p[0]; var (x1, y1) = p[k]; var (x2, y2) = p[k + 1];
            var t = ((x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0)) / 2;
            double gx = (x0 + x1 + x2) / 3, gy = (y0 + y1 + y2) / 3;
            double ux0 = x0 - gx, ux1 = x1 - gx, ux2 = x2 - gx, uy0 = y0 - gy, uy1 = y1 - gy, uy2 = y2 - gy;
            var own = t * (ux0 * ux0 + ux1 * ux1 + ux2 * ux2 + uy0 * uy0 + uy1 * uy1 + uy2 * uy2) / 12;
            a += t; sx += t * gx; sy += t * gy; j += own + t * (gx * gx + gy * gy);
        }
        double cx = sx / a, cy = sy / a;
        return j - a * (cx * cx + cy * cy);
    }

    /// <summary>A per-corner list made n long: entries past the fourth are copies of the last.</summary>
    static void PerCorner(Value list, int n)
    {
        var items = list.Items!;
        while (items.Count < n) items.Add(items[^1].Clone());
        if (items.Count > n) items.RemoveRange(n, items.Count - n);
    }

    /// <summary>Adds a floor slab panel over four joints on one level, counter-clockwise, with a slab property by name,
    /// as ETABS did in the series (panel 2 at z = 6 m over (6, 0)-(12, 6) m with SLAB200): a floor bay after the last, the
    /// shell after the last with its edges, area, perimeter, centroid, polar moment and the area each corner carries, and
    /// each joint's connected objects. A copy is taken from a slab of the same property, since which of its fields name
    /// the property is not proven.</summary>
    /// <returns>The area's name.</returns>
    public string AddArea(IReadOnlyList<string> jointNames, string property, string? name = null)
    {
        // Four corners as the series added them, or three as ETABS 23.2 saved R13 on Ahmed's run copy (2026-12-05): the
        // shell keeps four slots, the last joint twice, the first edge again as the fourth, an empty fourth edge release.
        // Five or more corners as ETABS 23.2 saved R38 on Ahmed's run copy (2026-12-06, floor F57 of 12 corners deleted and
        // drawn again by AddByCoord): one slot per corner in the joints, the edges and every per-corner list of the shell
        // and the bay, as the run copy's floors of 5 to 47 corners all hold them, and no corner shares (field 21 stays four 0).
        if (jointNames.Count < 3) throw Refused($"an area of {jointNames.Count} joints");
        var three = jointNames.Count == 3;
        var many = jointNames.Count > 4;
        var joints = List(ObjectsSection, JointList, "joints");
        var shells = List(ObjectsSection, ShellList, "areas");
        var corners = jointNames.Select(n => Find(joints, JName, n, "joint", "Joint", 8)).ToList();
        if (corners.Distinct().Count() != jointNames.Count) throw Refused("an area with a joint twice");
        // A floor on a slope (A15, A19 and A20 of refused-5, ETABS 23.2's own, 2027-01-01): on its highest corner's story, each corner's
        // story counted down from it on its bay, and measured in its own plane.
        var story = corners.Min(c => c.Items![JStory].Number);
        (double Cx, double Cy, double[] Up)? slope = null;
        // One level to the last digit (a story's own sum against a joint's, as AddWall allows).
        if (corners.Any(c => c.Items![JStory].Number != story || !SamePlace(c.Items[JZ].Double, corners[0].Items![JZ].Double)))
            slope = (IsEtabsFile || IsSafeFile ? FreeArea(corners.Select(c => (c.Items![JNumber].Number, c.Items[JStory].Number, c.Items[JX].Double, c.Items[JY].Double, c.Items[JZ].Double)).ToArray()) : null)
                ?? throw Refused("an area whose joints are not in one plane");
        // A corner with nothing connected yet (just added for this floor: replace floors, a slab on new corners) gets
        // its lists of connected objects, as a new beam's ends do (AddFrame).
        foreach (var c in corners)
            if (Connections(c).Types.Items is null)
            {
                var like = joints.Concat(ShapesList(ObjectsSection, JointList)).Select(Connections).FirstOrDefault(x => x.Types.Items is { Count: > 0 } && x.Numbers.Items is { Count: > 0 });
                if (like.Types is null) throw NoTemplate("a joint with something connected");
                var (types, numbers) = Connections(c);
                types.Items = []; numbers.Items = [];
                lonely.Add((c, like.Types.Items![0], like.Numbers.Items![0]));
                c.Items![JUserJoint].Number = 0;
            }
        var pts = corners.Select(c => (X: c.Items![JX].Double, Y: c.Items[JY].Double)).ToArray();
        // Worked from the first corner, as far out as a real model's plan can be (R24: a 5 m square at x = 990 m gives
        // ETABS's 6.25 and 104.1666666666667 only so), and moved back for the centroid.
        var (ox, oy) = pts[0];
        var local = slope is not { } on ? pts.Select(p => (X: p.X - ox, Y: p.Y - oy)).ToArray()
            : corners.Select(c => (X: c.Items![JX].Double - ox, Y: c.Items[JY].Double - oy, Z: c.Items[JZ].Double - corners[0].Items![JZ].Double))
                .Select(p => (X: p.X * on.Cx + p.Y * on.Cy, Y: p.X * on.Up[0] + p.Y * on.Up[1] + p.Z * on.Up[2])).ToArray();
        // A ramp of five corners or more has its area in plan and level axes (A20 of refused-5, 45 degrees, 2027-01-01).
        var ramp = slope is not null;
        if (many && ramp) (slope, local) = (null, pts.Select(p => (X: p.X - ox, Y: p.Y - oy)).ToArray());
        var shape = Polygon(local);
        shape = (shape.Area, shape.Perimeter, slope is { } sx ? ox + shape.X * sx.Cx + shape.Y * sx.Up[0] : shape.X + ox, slope is { } sy ? oy + shape.X * sy.Cy + shape.Y * sy.Up[1] : shape.Y + oy, shape.Polar);
        // Four corners clockwise in plan are kept in their order, as three are (tonight's E5, Ahmed 2026-12-14: CPM-FCW by
        // AddByCoord from (-5, 0) up to (-5, 3), (-2, 3) and (-2, 0) m): axes 1 and 3 turned over, and the area, polar
        // moment and the area each corner carries positive.
        if (shape.Area == 0 || shape.Area < 0 && many) throw Refused("an area whose joints are not counter-clockwise");
        var clockwise = shape.Area < 0;
        if (slope is not null || clockwise && !three && IsSafe20) NotProven("a floor on a slope or drawn clockwise, kept as ETABS keeps it");
        var noSection = IsNoSectionFloor(property);
        var propertyIndex = noSection ? 0 : ShellPropertyIndex(property);
        // SAFE 20.1 names a new object by the lowest free number (its own saves 02 and 03: joints 54 to 58, area 2).
        name ??= IsSafe20 ? FirstFreeNumber(shells, SName) : NextNumber(shells, SName);
        Unique(shells, SName, name, "area");
        Value? first = null;
        var template = (noSection ? NoSectionFloorTemplate(shells) : null)
            ?? shells.LastOrDefault(s => Is(s, "Shell", ShellFormat) && s.Items![SKind].Number == FloorKind && s.Items[SProperty].Number == propertyIndex && s.Items[SNumPoints].Number == 4)
            ?? LikeFloor(shells, propertyIndex) ?? LikeFloor(ShapesList(ObjectsSection, ShellList), propertyIndex, shapes)
            ?? (first = noSection ? FirstArea("slab", 0) : FirstFloor(propertyIndex)) ?? throw NoTemplate($"a four-joint floor of {property}");

        var bays = noSection ? NullAreaBays() : FloorBays();
        var planPoints = corners.Select(c => c.Items![JNumber].Number).ToArray();
        var offsets = corners.Select(c => c.Items![JStory].Number - story).ToArray();
        var restoredBay = noSection ? null : RestoreDroppedFloorBay(bays, shells, planPoints);
        // The same panel a story up or down (add_slabs on two stories, a .dxf's floor at the base under one above it) stands
        // on the bay the file has and keeps its label, as ETABS's own floors of one label on several stories share theirs
        // in Ahmed's run copy (every-option rerun 2026-12-22: add_dxf_model 3d was refused on the run copy). One
        // that starts at another corner gets a bay and label of its own (the run copy's F170 and F301, and five more such
        // pairs); one whose corners go the other way round is not known.
        if (restoredBay is null && bays.FindIndex(b => b.Items![5].Items!.Select(v => v.Number).SequenceEqual(planPoints) && b.Items[6].Items!.Select(v => v.Number).SequenceEqual(offsets)) is var same and >= 0)
        {
            var label = bays[same].Items![1].Text;
            if (NewLabel is { Length: > 0 } asked && asked != label) throw Refused($"label {asked} on floor bay {label}");
            if (shells.Any(s => s.Items![SOpening].Number == 0 && (s.Items[SKind].Number == FloorKind || slope is not null && s.Items[SBayList].Number == FloorBayKind) && s.Items[SBay].Number == same + 1 && s.Items[SStory].Number == story))
                throw Refused($"a second area on floor bay {label} on one story");
            NewLabel = null;
            restoredBay = same + 1;
        }
        bool SameWayRound(List<long> p) => Enumerable.Range(1, p.Count - 1).Any(k => p.Skip(k).Concat(p.Take(k)).SequenceEqual(planPoints));
        if (restoredBay is null && bays.Any(b => b.Items![5].Items!.Select(v => v.Number).ToList() is var p && p.ToHashSet().SetEquals(planPoints) && !SameWayRound(p)))
            throw Refused("an area over a floor bay that exists already, its corners in another order");
        Value bay;
        if (restoredBay is { } kept) bay = bays[kept - 1];
        else
        {
            var bayTemplate = bays.LastOrDefault(b => Is(b, "AreaBay", 1) && b.Items![4].Number == 4) ?? (noSection ? FloorBays().LastOrDefault(b => Is(b, "AreaBay", 1) && b.Items![4].Number == 4) : null)
                ?? ShapesList(BaysSection, IsSafe20 ? Safe20FloorBayList : FloorBayList).LastOrDefault(b => Is(b, "AreaBay", 1) && b.Items![4].Number == 4) ?? SavedFloor("AreaBay@1", "floor") ?? throw NoTemplate("a four-point floor bay");
            bay = Fresh(bayTemplate);
            SetText(bay.Items![1], BayLabel(bays, noSection ? "A" : "F"));
            bay.Items[4].Number = jointNames.Count;
            foreach (var k in new[] { 5, 6 }) PerCorner(bay.Items[k], jointNames.Count);
            SetInts(bay.Items[5], planPoints);
            for (var k = 0; k < offsets.Length; k++) bay.Items[6].Items![k].Number = offsets[k];
            bays.Add(bay);
        }

        var shell = Fresh(template);
        NoSlabOverwrites(shell);
        var f = shell.Items!;
        SetText(f[SName], name);
        f[SBay].Number = restoredBay ?? bays.Count;
        f[SStory].Number = story;
        var slots = corners.Select(c => (long)(joints.IndexOf(c) + 1)).ToList();
        if (three) slots.Add(slots[2]);
        SetInts(f[SJoints], slots.ToArray());
        var n = pts.Length;
        if (many)
        {
            f[SNumPoints].Number = n;
            foreach (var k in shell.Format == Safe20Shell ? Safe20ManyCornerFields : ManyCornerFields)
                if (f[k].Items is { Count: 4 }) PerCorner(f[k], n);
                else if (f[k].Items is not null) throw NoTemplate($"a floor's per-corner field {k}");
        }
        var edges = f[SCurves].Items ?? throw NoTemplate("the edges of a floor");
        for (var e = 0; e < Math.Max(4, n); e++) StraightCurve(edges[e], pts[e % n].X, pts[e % n].Y, corners[e % n].Items![JZ].Double, pts[(e + 1) % n].X, pts[(e + 1) % n].Y, corners[(e + 1) % n].Items![JZ].Double);
        var tributary = three ? [Math.Abs(shape.Area) / 3, Math.Abs(shape.Area) / 3, Math.Abs(shape.Area) / 3, 0] : many ? new double[4] : Tributary(local).Select(Math.Abs).ToArray();
        for (var e = 0; e < 4; e++) SetDouble(f[STributary].Items![e], tributary[e]);
        if (three)
        {
            f[SNumPoints].Number = 3;
            f[SFloorMesh].Number = 0; // the default mesh, as a new floor has (R13)
            // Axes 1 and 3 turned over for corners clockwise in plan (R13), and the empty fourth edge release.
            if (f[SAxes].Items is { Count: 9 } ax)
            {
                double[] m = clockwise ? [-1, 0, 0, 0, 1, 0, 0, 0, -1] : [1, 0, 0, 0, 1, 0, 0, 0, 1];
                for (var k = 0; k < 9; k++) SetDouble(ax[k], m[k]);
            }
            SetDouble(shell.Field("Angle")!, 0);
            // SAFE 20.1 keeps the releases later in its record (EdgeReleases) and has no floor of three corners in any save.
            NotProvenIn227($"floor {name} of three corners");
            NoFourthRelease(shell);
        }
        SetDouble(f[SArea], Math.Abs(shape.Area));
        // The length round a ramp is the real one, also where its area is taken in plan (A20 of refused-5).
        SetDouble(f[SPerimeter], !ramp ? shape.Perimeter : corners.Select((c, k) => (A: c.Items!, B: corners[(k + 1) % corners.Count].Items!))
            .Sum(s => Math.Sqrt(Math.Pow(s.A[JX].Double - s.B[JX].Double, 2) + Math.Pow(s.A[JY].Double - s.B[JY].Double, 2) + Math.Pow(s.A[JZ].Double - s.B[JZ].Double, 2))));
        SetDouble(f[SCentreX], shape.X);
        SetDouble(f[SCentreY], shape.Y);
        SetDouble(f[SPolar], Math.Abs(many ? FanPolar(slope is null ? pts : local) : shape.Polar));
        var wasSelected = bay.Field("Selected")!.Number;
        // ETABS's own first floor has the values of one already; only its axes follow the way its corners go.
        if (first is null) NewFloorDefaults(shell, bay, clockwise);
        else
        {
            bay.Field("Selected")!.Number = 1;
            FloorAxes(f, clockwise);
        }
        if (slope is { } own && f[SAxes].Items is { Count: 9 } tilted)
        {
            double[] a = [own.Cx, own.Up[0], own.Cy * own.Up[2], own.Cy, own.Up[1], -own.Cx * own.Up[2], 0, own.Up[2], own.Cx * own.Up[1] - own.Cy * own.Up[0]];
            for (var k = 0; k < 9; k++) SetDouble(tilted[k], a[k] + 0.0);
        }
        // A ramp is of the kind of a sloping wall, in the floors' bays (A15, A19 and A20 of refused-5, 2027-01-01).
        if (ramp) f[SKind].Number = 2;
        if (noSection) NoSectionFloor(shell, template);
        // A bay taken back or shared keeps its own selection (R38: 0).
        if (restoredBay is not null) bay.Field("Selected")!.Number = wasSelected;
        // None on the new floor of 12 corners (R38), as on a new floor of four; SAFE's floors keep one entry a corner there
        // (SAFE 20.1's own four-corner floors and SAFE 23.01's floors of 5 to 49 corners).
        if (many && shell.Format != Safe20Shell) f[57].Items = null;
        // A corner whose area this save deleted, drawn on again: field 20's flag 1 goes to 0 and flags 2 to 9 to 1 (R38:
        // F57's eight corners still in use by other objects). Other corners keep their flags, so that a floor added and
        // deleted again gives back the same file (series 2).
        foreach (var c in corners)
            if (shell.Format != Safe20Shell && cornersOfDeletedAreas.Contains(c) && c.Items![20].Items is { Count: 10 } flags)
            {
                for (var k = 2; k < 10; k++) flags[k].Number = 1;
                flags[1].Number = 0;
            }
        if (shell.Format == Safe20Shell) Safe20NewFloor(shell, propertyIndex, corners, Safe20MeshSize());
        NoAssignmentsOfCopiedArea(shell);
        shells.Add(shell);
        // ETABS numbers the new area after every area it had in the session, the ones this save deleted included: the
        // joints' lists of connected objects keep those numbers (R38: 1381 with 1380 areas after F57's delete).
        foreach (var c in corners) Connect(c, AreaObject, shells.Count + deletedAreas);
        ClearStoryDiaphragms();
        Changed();
        return name;
    }

    /// <summary>The empty fourth edge release of an area of three corners (R13; W0 of 2026-12-31).</summary>
    void NoFourthRelease(Value shell)
    {
        if ((IsSafe20 ? EdgeReleases(shell) : shell.Items!.ElementAtOrDefault(110)?.Items) is not { Count: 4 } releases || releases[3].Items is not { Count: 3 } r) throw NoTemplate("a floor's four edge releases");
        r[1] = new Value { Kind = r[1].Kind, Name = r[1].Name };
        r[2] = new Value { Kind = r[2].Kind, Name = r[2].Name, Items = [new Value { Kind = Kind.Byte }] };
    }

    /// <summary>Which way axis 1 runs in plan on an upright wall of three corners, or of four that are no rectangle (a sloped top or bottom, sides out of
    /// plumb), its corners counter-clockwise from the front, as ETABS turned seven of them (W0 of 2026-12-31). Null for a rectangle, and for an area that does
    /// not stand upright within a story.</summary>
    static (double X, double Y)? OddWall((long Point, long Story, double X, double Y, double Z)[] c)
    {
        if (c.Max(p => p.Story) - c.Min(p => p.Story) > 1) return null;
        var far = c.MaxBy(p => Math.Pow(p.X - c[0].X, 2) + Math.Pow(p.Y - c[0].Y, 2));
        var length = Math.Sqrt(Math.Pow(far.X - c[0].X, 2) + Math.Pow(far.Y - c[0].Y, 2));
        if (!(length > 0)) return null;
        double dx = (far.X - c[0].X) / length, dy = (far.Y - c[0].Y) / length;
        if (c.Any(p => Math.Abs((p.X - c[0].X) * dy - (p.Y - c[0].Y) * dx) > 1e-6 * length)) return null;
        var plane = c.Select(p => (X: (p.X - c[0].X) * dx + (p.Y - c[0].Y) * dy, Y: p.Z - c[0].Z)).ToArray();
        if (plane.Length == 4)
        {
            // A rectangle has each edge level or plumb, to the last digits: AddWall's own rules are for it.
            bool Straight(int k) { var (a, b) = (plane[k], plane[(k + 1) % 4]); return Math.Abs(a.X - b.X) <= 1e-6 * length || Math.Abs(a.Y - b.Y) <= 1e-9 * Math.Max(1, Math.Abs(c[k].Z)); }
            if (Enumerable.Range(0, 4).All(Straight)) return null;
        }
        // Corners that turn one way all round: a wall that crosses itself or is hollow at a corner is none.
        var turns = Enumerable.Range(0, plane.Length).Select(k => (A: plane[k], B: plane[(k + 1) % plane.Length], C: plane[(k + 2) % plane.Length]))
            .Select(t => (t.B.X - t.A.X) * (t.C.Y - t.B.Y) - (t.B.Y - t.A.Y) * (t.C.X - t.B.X)).ToList();
        if (turns.All(t => t > 0)) return (dx, dy);
        return turns.All(t => t < 0) ? (-dx, -dy) : null;
    }

    /// <summary>The axes of an area of any corners in one plane that is not level: which way axis 1 runs in plan, always level, and axis 2 up
    /// the slope, its corners counter-clockwise from the front (the rule of R41's sloping wall and W0's seven odd ones). Null when they are not in one plane.</summary>
    static (double Cx, double Cy, double[] Up)? FreeArea((long Point, long Story, double X, double Y, double Z)[] c)
    {
        double nx = 0, ny = 0, nz = 0;
        for (var k = 0; k < c.Length; k++)
        {
            var (a, b) = (c[k], c[(k + 1) % c.Length]);
            double ax = a.X - c[0].X, ay = a.Y - c[0].Y, az = a.Z - c[0].Z, bx = b.X - c[0].X, by = b.Y - c[0].Y, bz = b.Z - c[0].Z;
            nx += ay * bz - az * by; ny += az * bx - ax * bz; nz += ax * by - ay * bx;
        }
        var n = Math.Sqrt(nx * nx + ny * ny + nz * nz);
        if (!(n > 0)) return null;
        (nx, ny, nz) = (nx / n, ny / n, nz / n);
        var size = c.Max(p => Math.Abs(p.X - c[0].X) + Math.Abs(p.Y - c[0].Y) + Math.Abs(p.Z - c[0].Z));
        if (c.Any(p => Math.Abs((p.X - c[0].X) * nx + (p.Y - c[0].Y) * ny + (p.Z - c[0].Z) * nz) > 1e-6 * size)) return null;
        var flat = Math.Sqrt(nx * nx + ny * ny);
        if (flat < 1e-9) return null;
        double cx = -ny / flat, cy = nx / flat;
        return Math.Abs(nz) < 1e-9 ? (cx, cy, [0, 0, 1]) : (cx, cy, [-nz * cy, nz * cx, nx * cy - ny * cx]);
    }

    /// <summary>Adds a straight wall panel over four joints, two on one level and the two above them on the next level,
    /// in the order base, base, top, top, with a wall property by name, as ETABS 23.2 did for a wall added by coordinates
    /// (119 of series 3: wall 2 on grid A from (0, 0) to (0, 6) m, z = 0 to 3 m, WALL200, bay W1). Copied from a floor of
    /// the model, since the series had no wall before: a wall bay (left selected) over the two plan points, the shell
    /// after the last with its edges, its area, perimeter, centroid in plan, polar moment and the area each corner carries
    /// worked in the wall's own plane, its local axes (1 along the wall, 2 up), each joint's connected objects, and the
    /// values the program gave a new wall: no slab mesh, no modifiers or loads, and its slab design record's defaults.</summary>
    /// <returns>The area's name.</returns>
    public string AddWall(IReadOnlyList<string> jointNames, string property, string? name = null) => AddWall(jointNames, property, name, false);

    /// <summary>An opening in a wall's plane (Draw > Draw Wall Openings), as ETABS 23.2 saved R35 (AreaObj.AddByCoord of a
    /// 1 x 1.5 m rectangle inside the R14 wall, then SetOpening): four joints of one story, each on a plan point of its
    /// own below the level (bottom two, then top two), an area bay of the null-area list labelled A, the shell of a wall
    /// with BayList 4, Opening 1 and no section (the wall property's place kept in field 29).</summary>
    public string AddWallOpening(IReadOnlyList<string> jointNames, string property, string? name = null) => AddWall(jointNames, property, name, true);

    string AddWall(IReadOnlyList<string> jointNames, string property, string? name, bool opening)
    {
        if (jointNames.Count != 4 && (opening || jointNames.Count < 3)) throw Refused($"a wall of {jointNames.Count} joints");
        var joints = List(ObjectsSection, JointList, "joints");
        var shells = List(ObjectsSection, ShellList, "areas");
        var corners = jointNames.Select(n => Find(joints, JName, n, "joint", "Joint", 8)).ToList();
        if (corners.Distinct().Count() != corners.Count) throw Refused("a wall with a joint twice");
        // A corner just added for this wall (a wall drawn on a new story, every-button test 2026-12-06) gets its lists
        // of connected objects as a new floor's corners do (AddArea, R24).
        foreach (var j in corners)
            if (Connections(j).Types.Items is null)
            {
                var like = joints.Concat(ShapesList(ObjectsSection, JointList)).Select(Connections).FirstOrDefault(x => x.Types.Items is { Count: > 0 } && x.Numbers.Items is { Count: > 0 });
                if (like.Types is null) throw NoTemplate("a joint with something connected");
                var (types, numbers) = Connections(j);
                types.Items = []; numbers.Items = [];
                lonely.Add((j, like.Types.Items![0], like.Numbers.Items![0]));
                j.Items![JUserJoint].Number = 0;
            }
        var c = corners.Select(j => (Point: j.Items![JNumber].Number, Story: j.Items[JStory].Number, X: j.Items[JX].Double, Y: j.Items[JY].Double, Z: j.Items[JZ].Double)).ToArray();
        var piece = false;
        (double Cx, double Cy, double[] Up)? free = null;
        // An upright wall that is no rectangle: three corners, or a top, bottom or side that slopes (W0 of 2026-12-31).
        var odd = opening ? null : OddWall(c);
        // A wall on a sloping plane (an area drawn by points up one story at 45 degrees: ETABS 23.2 has no ramp object and
        // keeps a wall, R41 2026-12-06): bottom, bottom on one level, top, top on the level above, each corner on a plan
        // point of its own, the bottom edge level and the top edge parallel to it.
        var sloped = !opening && odd is null && c.Select(x => x.Point).Distinct().Count() == 4 && c[0].Story == c[1].Story && c[2].Story == c[3].Story
            && c[2].Story == c[0].Story - 1 && SamePlace(c[0].Z, c[1].Z) && SamePlace(c[2].Z, c[3].Z) && c[2].Z > c[0].Z
            && Math.Abs((c[1].X - c[0].X) * (c[2].Y - c[3].Y) - (c[1].Y - c[0].Y) * (c[2].X - c[3].X)) <= 1e-9 * Math.Max(1, Math.Abs(c[1].X - c[0].X) + Math.Abs(c[1].Y - c[0].Y))
            && (c[1].X - c[0].X) * (c[2].X - c[3].X) + (c[1].Y - c[0].Y) * (c[2].Y - c[3].Y) > 0
            // A piece of a divided wall whose top corners are on plan points of their own (with DZ) right above its bottom
            // ones is upright, not sloping (every-command test on 00-base 2026-12-06: three pieces were written as sloped
            // walls, Kind 2, and their bays then read back under the next piece's label).
            && !(Math.Abs(c[1].X - c[2].X) <= 1e-9 * Math.Max(1, Math.Abs(c[1].X)) && Math.Abs(c[1].Y - c[2].Y) <= 1e-9 * Math.Max(1, Math.Abs(c[1].Y))
                 && Math.Abs(c[0].X - c[3].X) <= 1e-9 * Math.Max(1, Math.Abs(c[0].X)) && Math.Abs(c[0].Y - c[3].Y) <= 1e-9 * Math.Max(1, Math.Abs(c[0].Y)));
        if (opening)
        {
            // One plan place: the Engine works a piece's corners out from the wall's, so they can differ in the last digit.
            bool Same(int a, int b) => Math.Abs(c[a].X - c[b].X) <= 1e-9 * Math.Max(1, Math.Abs(c[a].X)) && Math.Abs(c[a].Y - c[b].Y) <= 1e-9 * Math.Max(1, Math.Abs(c[a].Y));
            if (c.Select(x => x.Point).Distinct().Count() != 4 || c.Any(x => x.Story != c[0].Story) || !SamePlace(c[0].Z, c[1].Z) || !SamePlace(c[2].Z, c[3].Z) || c[2].Z <= c[0].Z || !Same(1, 2) || !Same(0, 3) || Same(0, 1))
                throw Refused("a wall opening whose joints are not bottom, bottom, top, top on one story, each on its own plan point");
        }
        else if (sloped || odd is not null) { }
        else if (c.Length != 4) free = FreeArea(c) ?? throw Refused("an area whose joints are not in one plane");
        else if (c[0].Point != c[3].Point || c[1].Point != c[2].Point || c[0].Point == c[1].Point || c[0].Story != c[1].Story || c[2].Story != c[3].Story
            || c[2].Story >= c[0].Story || !SamePlace(c[0].Z, c[1].Z) || !SamePlace(c[2].Z, c[3].Z))
        {
            // A piece of a wall (Divide Walls for Openings), as ETABS 23.2 saved R37: bottom, bottom, top, top, a corner
            // between levels on a plan point of its own below its story's level, the bottom on that story or the one under.
            // Levels to the last digit (6.6 and 6.6000000000000005 on Ahmed's run copy: a story's own sum against a joint's).
            // One plan place: the Engine works a piece's corners out from the wall's, so they can differ in the last digit.
            bool Same(int a, int b) => Math.Abs(c[a].X - c[b].X) <= 1e-9 * Math.Max(1, Math.Abs(c[a].X)) && Math.Abs(c[a].Y - c[b].Y) <= 1e-9 * Math.Max(1, Math.Abs(c[a].Y));
            bool Level(int a, int b) => Math.Abs(c[a].Z - c[b].Z) <= 1e-9 * Math.Max(1, Math.Abs(c[a].Z));
            if (!Level(0, 1) || !Level(2, 3) || c[2].Z <= c[0].Z || !Same(1, 2) || !Same(0, 3) || Same(0, 1)
                || c[0].Story != c[1].Story || c[2].Story != c[3].Story || c[0].Story - c[2].Story is not (0 or 1))
                free = FreeArea(c) ?? throw Refused("an area whose joints are not in one plane");
            else piece = true;
        }
        // Any other shape in one plane (five corners, a three-cornered ramp, corners in another order): a wall of more or fewer corners
        // upright, a sloping wall otherwise, each by its own plane (the release after 0.5.2, Ahmed 2027-01-01: everything ETABS draws).
        if (free is { } own)
        {
            NotProvenInEtabs($"a wall or ramp of {c.Length} corners that is no upright rectangle");
            if (own.Up[2] == 1) odd = (own.Cx, own.Cy); else sloped = true;
        }
        var length = Math.Sqrt((c[1].X - c[0].X) * (c[1].X - c[0].X) + (c[1].Y - c[0].Y) * (c[1].Y - c[0].Y));
        double cx = (c[1].X - c[0].X) / length, cy = (c[1].Y - c[0].Y) / length;
        if (odd is { } run) (cx, cy) = run;
        if (free is { } plan) (cx, cy) = (plan.Cx, plan.Cy);
        // Draw Wall with Property None (N2 of refused-4, 2027-01-01): a wall's record but for its bay, which is a null area's, no property
        // and no slab design record.
        var noSection = !opening && IsNoSectionFloor(property);
        // Another shape is the wall of that shape with the same differences (the release after 0.5.2, Ahmed 2027-01-01).
        if (noSection && (sloped || piece || odd is not null)) NotProvenInEtabs("an area with no section that is not an upright rectangle from one story to the next");
        var propertyIndex = noSection ? 0 : ShellPropertyIndex(property);
        name ??= FirstFreeNumber(shells, SName);
        Unique(shells, SName, name, "area");
        // A floor with a slab design record to copy (on Ahmed's run copy the last floor has none, R14 2026-12-05).
        // SAFE 20.1 (Shell@28) copies any four-joint floor: it keeps no slab design record there (safe20-edits3/03 and 04,
        // Ehab 2026-12-06), and its wall and null-area bays are lists 5 and 7.
        var safe20 = IsSafe20;
        bool Safe20Floor(Value s) => Is(s, "Shell", Safe20Shell) && s.Items![SKind].Number == FloorKind && s.Items[SNumPoints].Number == 4;
        bool Floor(Value s) => Is(s, "Shell", 30) && s.Items![SKind].Number == FloorKind && s.Items[SNumPoints].Number == 4 && (IsSafe227 || s.Field("SlabDesign")?.Items?.ElementAtOrDefault(3)?.Items is { Count: > 8 });
        Value? first = null; // the first wall of a file with no area to copy, from ETABS's own first floor
        var template = safe20 ? shells.LastOrDefault(Safe20Floor) ?? ShapesList(ObjectsSection, ShellList).LastOrDefault(Safe20Floor) ?? throw NoTemplate("a four-joint floor")
            : shells.LastOrDefault(Floor) ?? ShapesList(ObjectsSection, ShellList).LastOrDefault(Floor)
            ?? (first = FirstArea("slab", propertyIndex)) ?? throw NoTemplate("a four-joint floor");
        var bays = Model.Section(BaysSection).Items![safe20 ? (opening || noSection ? NullAreaBayList - 1 : WallBayList - 1) : opening || noSection ? NullAreaBayList : WallBayList];
        bays.Items ??= [];
        // A wall over a wall bay the file has (the same wall a story up or down: a wall stack) stands on that bay, as the
        // walls of one label on several stories of Ahmed's run copy share theirs, and keeps the bay's label (0.4.115
        // every-option test: add_wall_stack was refused). One drawn the other way along it is not known.
        // A piece of a wall divided for its opening stands on its piece's bay the same way, one story up or down: the
        // pieces below and above the opening of tonight's wall stack CPM-WS11..14 and CPM-WS21..24 share bays W7 and W8
        // (E1, Ahmed 2026-12-14), the same plan points and story offsets in the same order.
        var topStory = c.Min(x => x.Story);
        var many = c.Length > 4;
        var shared = opening || sloped ? -1 : odd is not null ? bays.Items.FindIndex(b => Is(b, "AreaBay", 1) && b.Items![5].Items is { } op && b.Items[6].Items is { } od
            && op.Select(v => v.Number).SequenceEqual(c.Select(x => x.Point)) && od.Select(v => v.Number).SequenceEqual(c.Select(x => x.Story - topStory))) : piece ? bays.Items.FindIndex(b => Is(b, "AreaBay", 1) && b.Items![5].Items is { Count: 4 } bp && b.Items[6].Items is { Count: 4 } bd
            && Enumerable.Range(0, 4).All(k => bp[k].Number == c[k].Point && bd[k].Number == c[k].Story - c[2].Story))
            : bays.Items.FindIndex(b => Is(b, "AreaBay", 1) && b.Items![5].Items is { Count: 4 } bp && b.Items[6].Items is { Count: 4 } bd
            && bp[0].Number == c[0].Point && bp[1].Number == c[1].Point && bp[2].Number == c[1].Point && bp[3].Number == c[0].Point
            && bd[0].Number == c[0].Story - c[2].Story && bd[1].Number == bd[0].Number && bd[2].Number == 0 && bd[3].Number == 0);
        if (shared < 0 && !opening && !piece && odd is null && bays.Items.Any(b => Is(b, "AreaBay", 1) && b.Items![5].Items!.Select(v => v.Number).ToHashSet().SetEquals([c[0].Point, c[1].Point])))
            NotProvenInEtabs("a wall drawn the other way over another story's wall"); // a bay and label of its own, as a floor that starts at another corner has
        if (shared >= 0)
        {
            var label = bays.Items[shared].Items![1].Text;
            if (NewLabel is { Length: > 0 } asked && asked != label) throw Refused($"label {asked} on wall bay {label}");
            NewLabel = null;
        }

        var bay = shared >= 0 ? bays.Items[shared] : Blank("AreaBay", 1);
        if (shared < 0)
        {
            var b = bay.Items!;
            SetText(b[0], Guid.NewGuid().ToString("D"));
            SetText(b[1], BayLabel(bays.Items, opening || noSection ? "A" : "W"));
            b[2].Number = 1;
            bay.Field("Selected")!.Number = 1;
            bay.Field("NumPoints")!.Number = c.Length;
            b[5].Items = (opening || piece || sloped || odd is not null ? c.Select(x => x.Point) : new[] { c[0].Point, c[1].Point, c[1].Point, c[0].Point }).Select(n => new Value { Kind = Kind.Int32, Number = n }).ToList();
            b[6].Items = (opening ? new long[] { 0, 0, 0, 0 } : odd is not null || sloped ? c.Select(x => x.Story - topStory).ToArray() : piece ? c.Select(x => x.Story - c[2].Story).ToArray() : new long[] { c[0].Story - c[2].Story, c[1].Story - c[2].Story, 0, 0 }).Select(n => new Value { Kind = Kind.Int32, Number = n }).ToList();
            bay.Field("PanelPointI")!.Number = opening || noSection ? 0 : c[0].Point;
            bay.Field("PanelPointJ")!.Number = opening || noSection ? 0 : c[1].Point;
            bays.Items.Add(bay);
        }

        var shell = Fresh(template);
        NoSlabOverwrites(shell);
        var f = shell.Items!;
        SetText(f[SName], name);
        f[SBay].Number = shared >= 0 ? shared + 1 : bays.Items.Count;
        f[SStory].Number = topStory;
        f[SKind].Number = WallKind;
        f[SBayList].Number = opening || noSection ? NullAreaBayKind : WallBayKind;
        if (opening) shell.Field("Opening")!.Number = 1;
        if (!safe20 && !IsSafe227 && shell.Format >= 28 && f[SWallEdgeRestraints].Kind == Kind.Byte) f[SWallEdgeRestraints].Number = 1; // as every wall drawn in ETABS
        f[SNewAreaFlag].Number = safe20 ? 0 : 7;
        var three = c.Length == 3;
        SetInts(f[SJoints], (three ? [.. corners, corners[2]] : corners).Select(j => (long)(joints.IndexOf(j) + 1)).ToArray());
        if (many)
        {
            f[SNumPoints].Number = c.Length;
            foreach (var k in shell.Format == Safe20Shell ? Safe20ManyCornerFields : ManyCornerFields)
                if (f[k].Items is { Count: 4 }) PerCorner(f[k], c.Length);
                else if (f[k].Items is not null) throw NoTemplate($"a floor's per-corner field {k}");
        }
        var edges = f[SCurves].Items ?? throw NoTemplate("the edges of a floor");
        for (var e = 0; e < Math.Max(4, c.Length); e++) { var (from, to) = (c[e % c.Length], c[(e + 1) % c.Length]); StraightCurve(edges[e], from.X, from.Y, from.Z, to.X, to.Y, to.Z); }
        if (three)
        {
            f[SNumPoints].Number = 3;
            NoFourthRelease(shell);
        }
        // The wall in its own plane: along it from the first joint, and up (up the slope on a sloping wall: axis 2).
        double[] up = [0, 0, 1];
        if (free is not null) up = free.Value.Up;
        else if (sloped)
        {
            double ux = c[3].X - c[0].X, uy = c[3].Y - c[0].Y, uz = c[3].Z - c[0].Z;
            var along = ux * cx + uy * cy;
            ux -= along * cx; uy -= along * cy;
            var n = Math.Sqrt(ux * ux + uy * uy + uz * uz);
            up = [ux / n, uy / n, uz / n];
        }
        var plane = c.Select(p => (X: (p.X - c[0].X) * cx + (p.Y - c[0].Y) * cy, Y: (p.X - c[0].X) * up[0] + (p.Y - c[0].Y) * up[1] + (p.Z - c[0].Z) * up[2])).ToArray();
        var shape = Polygon(plane);
        var tributary = three ? [shape.Area / 3, shape.Area / 3, shape.Area / 3, 0] : many ? new double[4] : Tributary(plane); // none of more than four corners, as a floor's
        for (var e = 0; e < 4; e++) SetDouble(f[STributary].Items![e], tributary[e]);
        SetDouble(f[SArea], shape.Area);
        SetDouble(f[SPerimeter], shape.Perimeter);
        // A sloping wall's centre is its area's centroid in plan (R41); an upright wall's, its bottom edge's middle.
        SetDouble(f[SCentreX], sloped || odd is not null ? c[0].X + shape.X * cx + shape.Y * up[0] : (c[0].X + c[1].X) / 2);
        SetDouble(f[SCentreY], sloped || odd is not null ? c[0].Y + shape.X * cy + shape.Y * up[1] : (c[0].Y + c[1].Y) / 2);
        SetDouble(f[SPolar], many ? FanPolar(plane) : shape.Polar);
        // Local axes as a 3 x 3 table whose columns are axes 1, 2, 3: 1 along the wall, 2 up, 3 = 1 x 2.
        if (f[SAxes].Kind != Kind.Table || f[SAxes].Items?.Count != 9) throw NoTemplate("an area's local axes");
        double[] axes = [cx, up[0], cy * up[2] - 0 * up[1], cy, up[1], 0 * up[0] - cx * up[2], 0, up[2], cx * up[1] - cy * up[0]];
        if (safe20 || noSection) axes[6] = -0.0; // N2 has one too; SAFE 20.1 keeps a negative zero there (safe20-edits3/03)
        for (var k = 0; k < 9; k++) SetDouble(f[SAxes].Items![k], axes[k]);
        f[SProperty].Number = opening ? 0 : propertyIndex;
        f[SProperty2].Number = propertyIndex;
        f[SFloorMesh].Number = 0;
        f[66].Number = 0; f[67].Number = 0;
        // A new wall has no angle, diaphragm or load set of its own, whatever the floor copied had (R14, 2026-12-05).
        SetDouble(shell.Field("Angle")!, 0);
        // A sloping wall's Kind is 2 where an upright wall's is 1 (R41).
        if (sloped) shell.Field("Kind")!.Number = 2;
        shell.Field("Diaphragm")!.Number = 0;
        shell.Field("LoadSet")!.Number = 0;
        // Field 57 empty, and the wall's hinge reinforcement and legs at 1 and 5 where a floor holds 3 and 3 (R14).
        if (f[57].Items is { Count: 4 } || many) f[57].Items = null;
        foreach (var (field, index) in new[] { ("WallReinforcement", 3), ("Legs", 2) })
            if (first is null && shell.Field(field)?.Items is { } w && w.Count > index + 1 && w[index].Number == 3 && w[index + 1].Number == 3) { w[index].Number = 1; w[index + 1].Number = 5; }
        var modifiers = shell.Field("Modifiers")!;
        f[f.IndexOf(modifiers)] = new Value { Kind = modifiers.Kind, Name = modifiers.Name };
        foreach (var k in ShellLoadLists) f[ShellField(shell, k)].Items = null;
        if (safe20) Safe20NewFloor(shell, propertyIndex, [], Safe20MeshSize());
        else
        {
            var design = shell.Field("SlabDesign")?.Items?.ElementAtOrDefault(3)?.Items;
            if (Safe227Records.Turned(Model.File.Program, Model.Version) || shell.Field("SlabDesign")?.Absent == true) design = null; // SAFE 22.7's Shell@29, as ETABS 20.0 to 22.7's, ends before it
            else if (design is not { Count: > 8 }) throw NoTemplate("an area's slab design record");
            else
            {
            design[2].Number = 0; design[3].Number = 1;
            // 25.4 mm in the file's length unit (0.0254 in Ahmed's run copy, in metres: R14, 2026-12-05).
            for (var k = 5; k <= 8; k++) SetDouble(design[k], 25.4 / MillimetresPerUnit());
            }
        }
        if (noSection && shell.Field("SlabDesign") is { } none) f[f.IndexOf(none)] = new Value { Kind = none.Kind, Name = none.Name, Class = RecordReader.NothingObject };
        NoAssignmentsOfCopiedArea(shell);
        shells.Add(shell);
        foreach (var j in corners)
        {
            Connect(j, AreaObject, shells.Count);
            // Field 20's flags 2 to 9: 1 on a joint with a wall or a frame above the base (the base joints of 119 turned
            // to 1 with the wall).
            // An opening's joints keep a lone joint's flags (R35: 0 1 0 ...).
            // SAFE 20.1 marks a wall's corners as joints drawn with it (flag 0) and leaves 2 to 9, with no punching check
            // on them (item 4 of its punching record 0: safe20-edits3/03).
            if (safe20)
            {
                if (corners.IndexOf(j) >= 2 && j.Items![20].Items is { Count: > 0 } sflags) sflags[0].Number = 1;
                if (!opening && j.Items![JPunch].Items is { Count: 51 } punch && punch[4].Kind is Kind.Int32 or Kind.Byte) punch[4].Number = 0;
                continue;
            }
            // A wall piece (R37): a joint off its story's level (a plan point with DZ) keeps a lone joint's flags too.
            var offLevel = (piece || odd is not null) && PlanPoint(j).Field("DZ") is { } dzf && dzf.Double != 0;
            if (offLevel && j.Items![20].Items is { Count: 10 } lone) for (var k = 1; k < 10; k++) lone[k].Number = k == 1 ? 1 : 0;
            // A sloping wall's corners keep a lone joint's flags too (R41).
            else if (!opening && !sloped && j.Items![20].Items is { Count: 10 } flags) for (var k = 2; k < 10; k++) flags[k].Number = 1;
            // ...and ETABS took flag 1 of field 20 off every other corner of every piece (R37), as on an opening's host wall.
            if (piece && !offLevel && j.Items![20].Items is { Count: > 1 } f1) f1[1].Number = 0;
        }
        if (opening)
        {
            // ETABS emptied every story's diaphragm data, as for a floor (R34, R35), and took flag 1 of field 20 off the
            // corners of the wall the opening is in (R35: 1 on R14's new wall corners, 0 after the opening).
            ClearStoryDiaphragms();
            foreach (var host in shells.Where(s => Is(s, "Shell", 30) && s != shell && s.Items![SKind].Number == WallKind && s.Items[SBayList].Number == WallBayKind))
            {
                var hj = host.Items![SJoints].Items!.Select(v => joints[(int)v.Number - 1]).ToList();
                if (hj.Count != 4) continue;
                var (ax, ay) = (hj[0].Items![JX].Double, hj[0].Items![JY].Double);
                var (bx, by) = (hj[1].Items![JX].Double, hj[1].Items![JY].Double);
                double zlo = Math.Min(hj[0].Items![JZ].Double, hj[2].Items![JZ].Double), zhi = Math.Max(hj[0].Items![JZ].Double, hj[2].Items![JZ].Double);
                var len = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
                if (len == 0) continue;
                bool Inside((long Point, long Story, double X, double Y, double Z) p)
                {
                    var t = ((p.X - ax) * (bx - ax) + (p.Y - ay) * (by - ay)) / (len * len);
                    var off = Math.Abs((p.X - ax) * (by - ay) - (p.Y - ay) * (bx - ax)) / len;
                    return t > -1e-9 && t < 1 + 1e-9 && off < 1e-6 && p.Z >= zlo - 1e-9 && p.Z <= zhi + 1e-9;
                }
                if (!c.All(Inside)) continue;
                foreach (var j in hj) if (j.Items![20].Items is { Count: > 1 } flags) flags[1].Number = 0;
            }
        }
        else if (piece || sloped)
            // A wall piece (R37) or a sloping wall (R41): ETABS emptied every story's diaphragm data, as for an opening.
            ClearStoryDiaphragms();
        else
            // The program dropped every story diaphragm's joint list when the wall came (119), to fill them on the next save.
            foreach (var d in Model.Section(1).All("StoryDiaphragm")) if (d.Items is { Count: > 2 }) d.Items[2].Items = null;
        Changed();
        return name;
    }

    /// <summary>Adds an opening (a null area) over four new plan points on one level, counter-clockwise, as ETABS 23.2 did
    /// for an area added by coordinates with no property and then made an opening (120 of series 3: area 3 from (2, 2) to
    /// (4, 4) m at z = 6.5 m, bay A1): four plan points and joints named by the lowest free numbers (left selected), an
    /// opening bay, and the shell copied from a floor with no property, the opening flag, no slab design record, no
    /// modifiers or loads, its edges, area, perimeter, centroid, polar moment and the area each corner carries.</summary>
    /// <returns>The area's name.</returns>
    /// <summary>A flat floor made an opening (assign_shell_data opening), as ETABS 23.2's SetOpening left F1's CPM-OP1
    /// (2026-12-14): the floor goes and a null opening is drawn on its corners. Its corner joints are the new joints'
    /// pattern (the story may have no other joint with one object on it).</summary>
    public string FloorToOpening(string area, IReadOnlyList<(double X, double Y)> corners, double z, IReadOnlyList<string?> pointNames)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var shell = Find(List(ObjectsSection, ShellList, "areas"), SName, area, "area", "Shell", ShellFormat);
        var first = (int)(shell.Items![SJoints].Items ?? []).First().Number;
        var pattern = Fresh(joints[first - 1]);
        // ETABS keeps the floor's slab design holder on the opening (F1's CPM-OP1, field 178), where a drawn opening has none.
        var design = shell.Field("SlabDesign") is { Items: not null } d ? Fresh(d) : null;
        DeleteArea(area);
        var made = AddOpening(corners, z, null, pointNames, pattern);
        if (design is not null)
        {
            var g = List(ObjectsSection, ShellList, "areas")[^1].Items!;
            var at = g.FindIndex(v => v.Name == "SlabDesign");
            if (at >= 0) g[at] = design;
        }
        return made;
    }

    public string AddOpening(IReadOnlyList<(double X, double Y)> corners, double z, string? name = null, IReadOnlyList<string?>? pointNames = null, Value? jointPattern = null)
    {
        if (corners.Count != 4) throw Refused($"an opening of {corners.Count} corners; the series added one of four");
        var shape = Polygon(corners);
        if (shape.Area <= 0) throw Refused("an opening whose corners are not counter-clockwise");
        var joints = List(ObjectsSection, JointList, "joints");
        var shells = List(ObjectsSection, ShellList, "areas");
        var points = List(BaysSection, PointNameList, "plan points");
        var story = StoryAt(Stories(), z);
        foreach (var (x, y) in corners)
            if (PointAt(points, x, y) is { } existing) throw Refused($"an opening corner at plan point {existing.Field("Name")!.Text}, which is there already; the series added one at new plan points");
        name ??= FirstFreeNumber(shells, SName);
        Unique(shells, SName, name, "area");
        // SAFE 20.1: Shell@28, null-area bays in list 7, no slab design record (safe20-edits3/04, Ehab 2026-12-06).
        var safe20 = IsSafe20;
        var template = shells.LastOrDefault(s => Is(s, "Shell", ShellFormat) && s.Items![SKind].Number == FloorKind && s.Items[SNumPoints].Number == 4 && s.Items[SOpening].Number == 0)
            ?? throw NoTemplate("a four-joint floor");
        bool Free(Value j, int st) => Is(j, "Joint", 8) && j.Items![JStory].Number == st && j.Items[JRestraint].Class is null && j.Items[JForces].Items is null;
        bool One(Value j, int st) => Free(j, st) && j.Items![JConnected].Number == 1 && Connections(j).Types.Items?.Count == 1;
        // A story whose joints all carry more than one object, or a load, has none to copy (an opening on a story drawn in the
        // same save, 00-base, 2026-12-23): the joint is copied from another level, or a joint with more on it is made one of
        // an object alone as AddColumn makes it (series 2, 29).
        bool Several(Value j, int st) => Free(j, st) && Connections(j) is ({ Items.Count: > 0 } types, { } numbers) && types.Items.Count == numbers.Items?.Count && j.Items![20].Items is { Count: >= 10 };
        Value? MadeOne(Value? several)
        {
            if (several is null) return null;
            var one = Fresh(several);
            one.Items![JConnected].Number = 1;
            for (var k = 2; k <= 9; k++) one.Items[20].Items![k].Number = 0;
            var (types, numbers) = Connections(one);
            types.Items!.RemoveRange(1, types.Items.Count - 1);
            numbers.Items!.RemoveRange(1, numbers.Items.Count - 1);
            return one;
        }
        var jointTemplate = jointPattern is { } given && Is(given, "Joint", 8) && given.Items![JRestraint].Class is null && given.Items[JForces].Items is null && given.Items[JConnected].Number == 1
            && Connections(given).Types.Items?.Count == 1 ? given
            : OnStoryOrNear(joints, story, One) ?? OnStoryOrNear(joints, story, One, evenIfJointsThere: true)
                ?? MadeOne(OnStoryOrNear(joints, story, Several) ?? OnStoryOrNear(joints, story, Several, evenIfJointsThere: true))
                ?? throw NoTemplate($"a joint with one object connected at z = {N(z)}");

        var planPoints = new List<long>();
        var corner = new List<Value>();
        var at = 0;
        foreach (var (x, y) in corners)
        {
            NewPointName = pointNames?.ElementAtOrDefault(at++);
            var point = AppendPoint(points, x, y, PointName(points));
            points[point - 1].Field("Selected")!.Number = 1;
            planPoints.Add(point);
            var joint = Fresh(jointTemplate);
            var f = joint.Items!;
            SetText(f[JName], FirstFreeNumber(joints, JName));
            f[JNumber].Number = point;
            f[JStory].Number = story;
            foreach (var (i, v) in new[] { (JX, x), (JY, y), (JZ, z), (JX2, x), (JY2, y), (JZ2, z) }) SetDouble(f[i], v);
            var (types, numbers) = Connections(joint);
            types.Items![0].Number = AreaObject;
            numbers.Items![0].Number = shells.Count + 1;
            joints.Add(joint);
            corner.Add(joint);
        }

        var bays = Model.Section(BaysSection).Items![safe20 ? OpeningBayList - 1 : OpeningBayList];
        bays.Items ??= [];
        var bay = Blank("AreaBay", 1);
        var b = bay.Items!;
        SetText(b[0], Guid.NewGuid().ToString("D"));
        SetText(b[1], BayLabel(bays.Items, "A"));
        b[2].Number = 1;
        bay.Field("Selected")!.Number = 1;
        bay.Field("NumPoints")!.Number = 4;
        b[5].Items = planPoints.Select(n => new Value { Kind = Kind.Int32, Number = n }).ToList();
        b[6].Items = planPoints.Select(_ => new Value { Kind = Kind.Int32, Number = 0 }).ToList();
        bays.Items.Add(bay);

        var shell = Fresh(template);
        // An opening carries no load set of its own, whatever the floor copied had (every-button test, run copy 2026-12-05).
        if (shell.Field("LoadSet") is { } openingLoadSet) openingLoadSet.Number = 0;
        var g = shell.Items!;
        SetText(g[SName], name);
        g[SBay].Number = bays.Items.Count;
        g[SStory].Number = story;
        g[SBayList].Number = OpeningBayKind;
        g[SNewAreaFlag].Number = safe20 ? 0 : 7;
        g[SOpening].Number = 1;
        SetInts(g[SJoints], corner.Select(j => (long)(joints.IndexOf(j) + 1)).ToArray());
        var edges = g[SCurves].Items ?? throw NoTemplate("the edges of a floor");
        for (var e = 0; e < 4; e++) StraightCurve(edges[e], corners[e].X, corners[e].Y, z, corners[(e + 1) % 4].X, corners[(e + 1) % 4].Y, z);
        var tributary = Tributary(corners);
        for (var e = 0; e < 4; e++) SetDouble(g[STributary].Items![e], tributary[e]);
        SetDouble(g[SArea], shape.Area);
        SetDouble(g[SPerimeter], shape.Perimeter);
        SetDouble(g[SCentreX], shape.X);
        SetDouble(g[SCentreY], shape.Y);
        SetDouble(g[SPolar], shape.Polar);
        g[SProperty].Number = 0;
        g[SProperty2].Number = 0;
        g[SFloorMesh].Number = 0;
        if (g[64].Items is not { Count: > 0 } opening) throw NoTemplate("an area's field 64");
        opening[0].Number = 1;
        g[66].Number = 0; g[67].Number = 0;
        var modifiers = shell.Field("Modifiers")!;
        g[g.IndexOf(modifiers)] = new Value { Kind = modifiers.Kind, Name = modifiers.Name };
        foreach (var k in ShellLoadLists) g[ShellField(shell, k)].Items = null;
        if (safe20) { Safe20NewFloor(shell, 0, corner, Safe20MeshSize()); g[SProperty2].Number = 0; g[57].Items = null; }
        else
        {
            var design = shell.Field("SlabDesign")!;
            g[g.IndexOf(design)] = new Value { Kind = design.Kind, Name = design.Name, Class = RecordReader.NothingObject };
        }
        ClearAreaMass(shell);
        NoEdgeReleases(shell);
        shells.Add(shell);
        Changed();
        return name;
    }

    const int OpeningBayList = 8, OpeningBayKind = 4, SOpening = 17;

    const int WallBayList = 6, WallKind = 1, WallBayKind = 1, SBayList = 12, SNewAreaFlag = 13, SAxes = 20;
    // The null-area bays (labelled A) and their BayList code, where ETABS keeps a wall opening (R35, 2026-12-06).
    const int NullAreaBayList = 8, NullAreaBayKind = 4;

    /// <summary>Area, perimeter, centroid and polar moment about the centroid of a polygon, as the program keeps them
    /// for a floor (checked on the series and on real models to 1e-9).</summary>
    public static (double Area, double Perimeter, double X, double Y, double Polar) Polygon(IReadOnlyList<(double X, double Y)> p)
    {
        double a = 0, cx = 0, cy = 0, per = 0, ix = 0, iy = 0;
        for (var k = 0; k < p.Count; k++)
        {
            var (x1, y1) = p[k];
            var (x2, y2) = p[(k + 1) % p.Count];
            var c = x1 * y2 - x2 * y1;
            a += c; cx += (x1 + x2) * c; cy += (y1 + y2) * c;
            ix += (y1 * y1 + y1 * y2 + y2 * y2) * c; iy += (x1 * x1 + x1 * x2 + x2 * x2) * c;
            per += Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
        }
        a /= 2; cx /= 6 * a; cy /= 6 * a;
        var polar = (ix + iy) / 12 - a * (cx * cx + cy * cy);
        return (a, per, cx, cy, polar);
    }

    /// <summary>The area each corner of a four-joint area carries: its bilinear shape function integrated over the area
    /// at 2 x 2 Gauss points. This gives the program's numbers to the last bit on the series (8999999.999999998 at the
    /// first corner of a 6 m square) and to 1e-15 on real models.</summary>
    public static double[] Tributary(IReadOnlyList<(double X, double Y)> p)
    {
        var g = 1 / Math.Sqrt(3);
        double[] xi = [-1, 1, 1, -1], eta = [-1, -1, 1, 1];
        var result = new double[4];
        foreach (var r in new[] { -g, g })
            foreach (var s in new[] { -g, g })
            {
                double dxdr = 0, dydr = 0, dxds = 0, dyds = 0;
                for (var k = 0; k < 4; k++)
                {
                    dxdr += 0.25 * xi[k] * (1 + eta[k] * s) * p[k].X; dydr += 0.25 * xi[k] * (1 + eta[k] * s) * p[k].Y;
                    dxds += 0.25 * eta[k] * (1 + xi[k] * r) * p[k].X; dyds += 0.25 * eta[k] * (1 + xi[k] * r) * p[k].Y;
                }
                var jacobian = dxdr * dyds - dydr * dxds;
                for (var k = 0; k < 4; k++) result[k] += 0.25 * (1 + xi[k] * r) * (1 + eta[k] * s) * jacobian;
            }
        return result;
    }

    // ---------------------------------------------------------------- loads

    /// <summary>Adds a load pattern of a type a pattern in the model has already (3 is live, as LL2 in the series), and
    /// the linear static load case of the same name the program adds with it.</summary>
    public void AddLoadPattern(string name, int type, double selfWeight = 0)
    {
        var patterns = List(LoadsSection, LoadPatternList, "load patterns");
        var cases = List(LoadsSection, LoadCaseList, "load cases");
        Unique(patterns, 0, name, "load pattern");
        Unique(cases, 0, name, "load case");
        // A pattern of a type the model has none of is a copy of one added later, with the type set: ETABS 23.2's own
        // first seismic pattern (401 of series 4) was LL2's records but for the type and the case's kind.
        // The pattern copied is one with a linear static case of its own: generated patterns (EQX(1/2) on Model-C) have none.
        Value? CaseOf(Value p)
        {
            var at = patterns.IndexOf(p) + 1;
            return cases.LastOrDefault(c => Is(c, "LoadCase", 13) && c.Field("Type")!.Number == 1 && c.Field("NLoads")!.Number == 1
                && c.Items![18].Items is [{ Class: "LoadAssignment" } load] && load.Field("LoadType")!.Number == 1 && load.Field("LoadName")!.Number == at)
                // A floor ETABS exported to SAFE has the loads from above in the same case (SDL holds SDL and SDL_ABOVE), so no case has one
                // load alone: such a case is copied with its first load only (SAFE 20.3's real model, 2026-12-30).
                ?? (IsSafe20 && SafeVersions.Unchecked(Model.File) ? cases.LastOrDefault(c => Is(c, "LoadCase", 13) && c.Field("Type")!.Number == 1 && c.Items![18].Items is [{ Class: "LoadAssignment" } first, ..]
                    && c.Field("NLoads")!.Number == c.Items[18].Items!.Count && first.Field("LoadType")!.Number == 1 && first.Field("LoadName")!.Number == at) : null);
        }
        // Any other type the model has none of (Super Dead on Ahmed's run copy, 2026-12-05) is made the same way, from a
        // live pattern added later, else any live or dead one: the type and the case's kind are what differ.
        // A model with only the program's own Dead and Live (00-base, every-command test 2026-12-06) has no pattern added
        // later: the program's Live is copied the same way, as LL2 was (08 of the series), and the fields that differ on the
        // program's own (20, the case's 8 and 61) are set below as on one added later; a seismic or wind pattern made so is
        // the same as one made from LL2 (401/403 of series 4), as the test checks.
        // Each kind of pattern is tried in turn until one has a linear static case of its own: SAFE 20.1's hidden ~LLRF
        // pattern is a live one added later with no case, and stopped an Other pattern on Ehab's RC-PN, which has Dead and
        // Live of its own (SAFE every-command test, Ahmed 2026-12-17).
        List<Value>[] kinds =
        [
            patterns.Where(p => Is(p, "LoadPattern", 4) && p.Field("Type")!.Number == type).ToList(),
            patterns.Where(p => Is(p, "LoadPattern", 4) && p.Items![20].Number == 0 && p.Field("Type")!.Number == LivePatternType).ToList(),
            patterns.Where(p => Is(p, "LoadPattern", 4) && p.Field("Type")!.Number is LivePatternType or 1).ToList(),
            // A model whose dead and live cases were deleted: any other pattern that has its own (an ETABS 23.0 example, 2027-01-02).
            patterns.Where(p => Is(p, "LoadPattern", 4) && !p.Field("Name")!.Text.StartsWith('~')).ToList(),
        ];
        var candidates = kinds.FirstOrDefault(k => k.Count > 0) ?? throw NoTemplate($"a load pattern of type {type}");
        var template = kinds.Select(k => Enumerable.Reverse(k).FirstOrDefault(p => CaseOf(p) is not null)).FirstOrDefault(p => p is not null)
            ?? throw NoTemplate($"the linear static case of load pattern {candidates[^1].Field("Name")!.Text}");
        var caseTemplate = CaseOf(template)!;
        if (caseTemplate.Field("CaseIndex")!.Number != cases.IndexOf(caseTemplate)) throw NoTemplate("a load case whose index is its place in the list");

        var pattern = Fresh(template);
        SetText(pattern.Items![0], name);
        SetDouble(pattern.Field("SelfWeight")!, selfWeight);
        pattern.Items[20].Number = 0; // 1 on the program's own Dead and Live, 0 on a pattern added later (the series)
        // A new pattern has no automatic load of its own, even when the one copied has (401 of series 4: EQX added with none).
        foreach (var f in new[] { "AutoSeismic", "AutoWind", "NUserLateral" }) if (pattern.Field(f) is { } auto) auto.Number = 0;
        if (pattern.Items.Count > 19 && pattern.Items[19].Kind is Kind.List) pattern.Items[19].Items = null;
        patterns.Add(pattern);

        var loadCase = Fresh(caseTemplate);
        var c = loadCase.Items!;
        if (c[18].Items is { Count: > 1 } several) { several.RemoveRange(1, several.Count - 1); loadCase.Field("NLoads")!.Number = 1; }
        SetText(c[0], name);
        SetText(c[4], name);
        c[8].Number = 0;  // -1 on the program's own cases, 0 on one added later (the series)
        c[61].Number = 0; // 4 on the program's own linear cases, 0 on one added later (the series)
        if (IsSafe20)
        {
            // SAFE 20.1's own case for a pattern it added (CPM-LP, its save 05 of 2026-12-06): field 7 1 and field 16 0,
            // where its Dead and Live cases hold 0 and the double of bits 1.
            c[7].Number = 1;
            SetDouble(c[16], 0);
            // and 0 and -1 in 62 and 63, as on a case never run, whatever the case copied holds after an unlock (its save
            // 15 of safe20-edits3).
            c[62].Number = 0;
            c[63].Number = -1;
        }
        c[18].Items![0].Field("LoadName")!.Number = patterns.Count;
        pattern.Field("Type")!.Number = type;
        // The case's kind is its pattern's type where the model's cases carry one (L08 on the run copy: Notional 12), and
        // stays 0 where they carry none (08 and J02 on 00-base: LL2 and CPM-NOTX's cases 0, as Dead's and Live's).
        if (c[46].Field("CaseKind") is { Number: not 0 } kind) kind.Number = type;
        // A new case has never run, even when the one copied has (401: RunState and fields 53, 54 at 0).
        loadCase.Field("RunState")!.Number = 0;
        c[53].Number = 0; c[54].Number = 0;
        loadCase.Field("CaseIndex")!.Number = cases.Count;
        // The case of a Pattern Live - Auto pattern: ETABS's own (LC0, 2026-12-23) is of type 4, with the pattern's place
        // counted from 0 in field 56, field 7 at 0 and the initial conditions preset.
        if (type == PatternLiveAuto) (loadCase.Field("Type")!.Number, c[MultiStepPattern].Number, c[7].Number, c[8].Number) = (MultiStepStaticType, patterns.Count - 1, 0, -1);
        cases.Add(loadCase);
    }

    const int PatternLiveAuto = 36, MultiStepStaticType = 4, MultiStepPattern = 56;

    /// <summary>Adds a uniform gravity load along the whole of a frame, in the file's force per length (the series:
    /// 5 kN/m on beam 31 in pattern LL2, kept as 5 N/mm). Other directions and partial loads are not proven.</summary>
    public void AddFrameDistributedLoad(string frame, string pattern, double value)
    {
        var record = FindFrame(frame);
        var patterns = List(LoadsSection, LoadPatternList, "load patterns");
        var patternIndex = patterns.FindIndex(p => p.Items![0].Text == pattern) + 1;
        if (patternIndex == 0) throw new InvalidDataException($"The model has no load pattern {pattern}.");
        // Uniform (UNIFF), as the Engine gives it: field 7 at 1, the field SAFE 20.1's own file is read by (SAFE every-command
        // test, Ehab 2026-12-07: written as a trapezoid, it read back TRAPF where the Engine holds UNIFF).
        if (IsSafe20) { AddFrameDistributedLoad(frame, pattern, false, 6, 0, 1, value, value, true); return; }
        var template = FrameLoad(Model) ?? (shapes is null ? null : FrameLoad(shapes));
        var load = template is null ? FirstFrameLoad() : Fresh(template);
        var f = load.Items!;
        f[3].Number = patternIndex;
        f[5].Number = 1; // a force
        f[6].Number = 6; // gravity, as the program keeps it
        // Uniform (UNIFF), as the Engine gives it and the run copy keeps its uniform gravity loads (field 7 at 1); ETABS's
        // own load set through the API on 00-base (08) holds 0 and reads TRAPF (every-command test 2026-12-06).
        f[7].Number = 1;
        SetDouble(f[8], 0);
        SetDouble(f[9], 1);
        SetDouble(f[10], value);
        SetDouble(f[11], value);
        var loads = record.Items![FLoads];
        if (loads.Kind != Kind.List) throw NoTemplate("a frame's list of line loads");
        (loads.Items ??= []).Add(load);
    }

    /// <summary>Adds a distributed force or moment on a frame in a local direction (1, 2, 3) or gravity (6), over a part
    /// of it given by relative distances, from a start value to an end value. The record is the same as the gravity load
    /// above: Ahmed's run copy keeps 68 local-2 forces and 407 local-1 moments, four of them over part of the beam
    /// (0 to 0.238927 and 0.238927 to 1), in this shape. Field 7 is 1 for a load the .e2k gives as uniform (UNIFF,
    /// UNIFM), 0 for a trapezoid (TRAPF, TRAPM). Global X and Y are 4 and 5, between local 3 and gravity: a point load keeps
    /// global Y as 5 (T03), and AS1a (2026-12-23) has a line load in each of X, Y, gravity and the projected X, Y and gravity (7 to 9).</summary>
    public void AddFrameDistributedLoad(string frame, string pattern, bool moment, long dir, double rdStart, double rdEnd, double start, double end, bool uniform)
    {
        if (dir is not (>= 1 and <= 9)) throw Refused($"a frame load in direction {dir}; local 1, 2, 3, global X, Y, gravity and the three projected are known");
        if (dir is 4 or 5 or > 6) NotProven($"a line load in direction {dir} on frame {frame}");
        if (rdStart is < 0 or > 1 || rdEnd is < 0 or > 1 || rdEnd < rdStart) throw Refused($"a frame load from {rdStart} to {rdEnd}; relative distances run from 0 to 1");
        var record = FindFrame(frame);
        var patterns = List(LoadsSection, LoadPatternList, "load patterns");
        var patternIndex = patterns.FindIndex(p => p.Items![0].Text == pattern) + 1;
        if (patternIndex == 0) throw new InvalidDataException($"The model has no load pattern {pattern}.");
        static Value? Any(ProgramModel model) =>
            model.Section(ObjectsSection).Items?[FrameList].Items?.Where(f => Is(f, "Frame", 17)).SelectMany(f => f.Items![FLoads].Items ?? [])
                .FirstOrDefault(l => Is(l, "FrameDistributedLoad", 1));
        var like = IsSafe20 ? null : Any(Model) ?? (shapes is null ? null : Any(shapes));
        var load = IsSafe20 ? Safe20FrameLoad() : like is null ? FirstFrameLoad() : Fresh(like);
        var f = load.Items!;
        f[3].Number = patternIndex;
        f[5].Number = moment ? 2 : 1;
        f[6].Number = IsSafe20 && dir == 6 ? 10 : dir; // SAFE 20.1 keeps gravity on a frame as 10
        if (IsSafe20) f[1].Number = dir is 1 or 2 or 3 ? -1 : 1; // and a load in local axes with -1 (safe20-edits3/10)
        f[7].Number = uniform ? 1 : 0;
        SetDouble(f[8], rdStart);
        SetDouble(f[9], rdEnd);
        SetDouble(f[10], start);
        SetDouble(f[11], end);
        var loads = record.Items![IsSafe20 ? Safe20FrameLoads : FLoads];
        if (loads.Kind != Kind.List) throw NoTemplate("a frame's list of line loads");
        (loads.Items ??= []).Add(load);
        Changed();
    }

    /// <summary>A line load on a frame as SAFE 20.1 saves one (its own save of a gravity line load drawn on a new beam,
    /// Ehab 2026-12-06): the same FrameDistributedLoad@1 as ETABS, made here because a SAFE model seldom has one to copy.
    /// Fields 0 and 1 are 1, the frame field 0, and the rest are filled by the caller.</summary>
    static Value Safe20FrameLoad()
    {
        static Value D(double x) => new() { Kind = Kind.Double, Bytes = BitConverter.GetBytes(x) };
        static Value I(long n) => new() { Kind = Kind.Int32, Number = n };
        static Value B(long n) => new() { Kind = Kind.Byte, Number = n };
        var guid = new Value { Kind = Kind.Text, Name = "Guid" }; SetText(guid, Guid.NewGuid().ToString("D"));
        return new Value
        {
            Kind = Kind.Record, Class = "FrameDistributedLoad", Format = 1,
            Items = [B(1), I(1), I(0), I(0), I(0), I(1), I(10), B(0), D(0), D(1), D(0), D(0), B(0), guid],
        };
    }

    /// <summary>The first line load of a model with none to copy (00-base, every-command test 2026-12-06): ETABS 23.2's own
    /// record for the 5 kN/m it added on beam 31 of 00-base (08 of the series), 1 and 0 in fields 1 and 2, the same shape
    /// SAFE 20.1 saved; the caller sets the pattern, kind, direction, distances and values.</summary>
    static Value FirstFrameLoad()
    {
        var load = Safe20FrameLoad();
        load.Items![6].Number = 6;
        return load;
    }

    static Value? FrameLoad(ProgramModel model) =>
        model.Section(ObjectsSection).Items?[FrameList].Items?.Where(f => Is(f, "Frame", 17)).SelectMany(f => f.Items![FLoads].Items ?? [])
            .FirstOrDefault(l => Is(l, "FrameDistributedLoad", 1) && l.Items![5].Number == 1 && l.Items[6].Number == 6);

    // ---------------------------------------------------------------- edit series 2 (ETABS 23.2, 2026-12-04 15:42-15:52 Cairo)

    /// <summary>Keeps a copy of a support's record, for a model whose every support goes with the objects this save deletes (the lowest
    /// story of 00-base, 2026-12-23).</summary>
    public void KeepRestraintRecord() =>
        restraintRecord = List(ObjectsSection, JointList, "joints").Select(j => j.Items?.ElementAtOrDefault(JRestraint)).FirstOrDefault(r => r is not null && Is(r, "JointRestraint", 1))?.Clone();

    Value? restraintRecord;

    /// <summary>Sets a joint's restraint to fixed (all six) or pinned (UX UY UZ): the six flags and the code the program
    /// keeps beside them (32 fixed, 33 pinned; 11 of series 2 pinned base joint 7). Other combinations are refused until
    /// a save shows their code.</summary>
    public void SetRestraint(string joint, bool pinned)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var record = Find(joints, JName, joint, "joint", "Joint", 8);
        var restraint = record.Items![JRestraint];
        // A joint with no restraint yet gets a copy of another joint's record (the record holds only the flags and code).
        if (restraint.Class is null && (joints.Select(j => j.Items![JRestraint]).FirstOrDefault(r => Is(r, "JointRestraint", 1)) ?? restraintRecord) is { } other)
            record.Items[JRestraint] = restraint = Fresh(other);
        // No joint of the model has one (a floor ETABS exported to SAFE, a model made with no supports): the record holds only the flags
        // and code set below.
        else if (restraint.Class is null)
        {
            var made = Blank("JointRestraint", 1);
            made.Items![0].Number = 1; // 1 on each of the programs' own
            made.Items[2].Items = [.. Enumerable.Range(0, 6).Select(_ => new Value { Kind = Kind.Byte })];
            restraint = record.Items[JRestraint] = Named(made, restraint.Name);
        }
        if (!Is(restraint, "JointRestraint", 1) || restraint.Items![2].Items is not { Count: 6 } dofs)
            throw Refused($"joint {joint}, which has no restraint record yet, in a model with no restrained joint to copy");
        for (var k = 0; k < 6; k++) dofs[k].Number = k < 3 || !pinned ? 1 : 0;
        restraint.Items[3].Number = pinned ? 33 : 32;
        Changed();
    }

    /// <summary>The restraint record's code for a set of restrained directions, as ETABS 23.2 saves them: fixed 32, pinned
    /// 33 (series), UZ alone 35 (G07b, Ultimate 2026-12-14: a roller under a new column), RX RY 31 (56 joints of Ahmed's run
    /// copy). AS1a (2026-12-23) has a joint of each of the 63 sets: the three translations 33, or 32 with every rotation; the three rotations 34
    /// with any other translations; UZ with neither UX nor UY 35; any other mix 31. Null for no direction.</summary>
    public static long? RestraintCode(IReadOnlySet<string> dofs)
    {
        var (moves, turns) = (new[] { "UX", "UY", "UZ" }.Count(dofs.Contains), new[] { "RX", "RY", "RZ" }.Count(dofs.Contains));
        return moves + turns == 0 ? null : moves == 3 ? turns == 3 ? 32 : 33 : turns == 3 ? 34 : moves == 1 && dofs.Contains("UZ") ? 35 : 31;
    }

    /// <summary>A joint restrained in the given directions (UX..RZ), for a set RestraintCode knows.</summary>
    public void SetRestraint(string joint, IReadOnlySet<string> dofs)
    {
        var code = RestraintCode(dofs) ?? throw Refused($"a restraint in no direction on joint {joint}");
        if (!new[] { "UX UY UZ RX RY RZ", "UX UY UZ", "UZ", "RX RY" }.Any(s => dofs.SetEquals(s.Split(' ')))) NotProven($"restraint {string.Join(" ", new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }.Where(dofs.Contains))} on joint {joint}");
        SetRestraint(joint, code == 33);
        var restraint = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8).Items![JRestraint];
        string[] order = ["UX", "UY", "UZ", "RX", "RY", "RZ"];
        for (var k = 0; k < 6; k++) restraint.Items![2].Items![k].Number = dofs.Contains(order[k]) ? 1 : 0;
        restraint.Items![3].Number = code;
    }

    /// <summary>Takes a joint's restraint away: its record becomes "no record", as an unrestrained joint has it.</summary>
    /// <summary>The joint on the plan point at (x, y) with this DZ on the story level at z, or null.</summary>
    public string? JointAt(double x, double y, double z, double dz = 0)
    {
        var points = List(BaysSection, PointNameList, "plan points");
        if (PointAt(points, x, y, dz) is not { } p) return null;
        var story = StoryAt(Stories(), z);
        var number = points.IndexOf(p) + 1;
        return List(ObjectsSection, JointList, "joints").FirstOrDefault(j => Is(j, "Joint", 8) && j.Items![JNumber].Number == number && j.Items[JStory].Number == story)?.Items![JName].Text;
    }

    public void RemoveRestraint(string joint)
    {
        var record = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8);
        var restraint = record.Items![JRestraint];
        if (restraint.Class is null) return;
        record.Items[JRestraint] = new Value { Kind = restraint.Kind, Name = restraint.Name };
        Changed();
    }

    /// <summary>Adds a force at a joint in a load pattern, in global directions and the file's units (12 of series 2:
    /// 10 kN down at joint 22 in Dead, kept as -10000 N). The joint is named by its place in the list, which the series
    /// shows as 22 for joint 22.</summary>
    public void AddJointForce(string joint, string pattern, double fx, double fy, double fz, double mx, double my, double mz)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var record = Find(joints, JName, joint, "joint", "Joint", 8);
        var loads = record.Items![JForces];
        if (loads.Kind is not (Kind.List or Kind.ListNoFlag)) throw NoTemplate("a joint's list of forces");
        // More forces in other patterns are records side by side in pattern order, as the run copy's joints 11, 15 and
        // 29 hold them (six and nine, patterns 111 to 151); a second force in the same pattern is not known.
        var pi = PatternIndex(pattern);
        if (loads.Items?.Any(l => l.Class != "JointForceLoad" || l.Items?[2].Number == pi) == true) throw Refused($"a second force at joint {joint} in {pattern}; the program's files hold one force a pattern");
        var load = Blank("JointForceLoad", 1);
        var f = load.Items!;
        f[0].Number = 1;
        f[1].Number = joints.IndexOf(record) + 1;
        f[2].Number = PatternIndex(pattern);
        f[4].Items = new[] { fx, fy, fz, mx, my, mz }.Select(d => DoubleValue(d)).ToList();
        f[6].Bytes = [1, 0, 0, 0, 0, 0, 0, 0]; // as the program wrote it (series 2, 12)
        SetText(f[9], Guid.NewGuid().ToString("D"));
        loads.Items ??= [];
        loads.Items.Insert(loads.Items.Count(l => l.Items![2].Number < pi), load);
        Changed();
    }

    /// <summary>The size of a joint's force in a pattern (Joint Load Assignment - Force's "Size of Load for Punching Shear"):
    /// fields 7 and 8 of its record, which SAFE 22.7's own project files hold as column sizes (0.7 and 0.9, 0.6 and 0.8 m on
    /// a raft's 105572 forces, 0 on the rest). Which of the two is X rests on their order alone (2026-12-23).</summary>
    public void SetJointForceSize(string joint, string pattern, double x, double y)
    {
        var record = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8);
        var pi = PatternIndex(pattern);
        var load = record.Items![JForces].Items?.FirstOrDefault(l => Is(l, "JointForceLoad", 1) && l.Items![2].Number == pi)
            ?? throw Refused($"a load size at joint {joint} in {pattern}, where it has no force");
        SetDouble(load.Items![7], x);
        SetDouble(load.Items[8], y);
        NotProven("which side of a joint load's size is X");
        Changed();
    }

    /// <summary>Adds a ground displacement to a joint in a pattern (Assign > Joint Loads > Displacement), as ETABS 23.2
    /// wrote 0.01 UX at joint 12 in Dead (L09, run copy, 2026-12-05): a JointGroundDisplacementLoad in the joint's
    /// second list, with the joint's and the pattern's places and the six values.</summary>
    public void AddJointGroundDisplacement(string joint, string pattern, double ux, double uy, double uz, double rx, double ry, double rz)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var record = Find(joints, JName, joint, "joint", "Joint", 8);
        var loads = record.Items![JDisplacements];
        if (loads.Kind is not (Kind.List or Kind.ListNoFlag)) throw NoTemplate("a joint's list of ground displacements");
        // A second one goes after the first, as a joint keeps its forces of several patterns (joint 29 of the run copy has nine).
        if (loads.Items?.Count > 0) NotProven($"second ground displacement on joint {joint}"); // ETABS's own: AS1a, joint 256
        var load = Blank("JointGroundDisplacementLoad", 2);
        var f = load.Items!;
        f[0].Number = 1;
        f[1].Number = joints.IndexOf(record) + 1;
        f[2].Number = PatternIndex(pattern);
        f[4].Items = new[] { ux, uy, uz, rx, ry, rz }.Select(d => DoubleValue(d)).ToList();
        f[5].Number = 1;
        f[6].Bytes = new byte[7];
        SetText(f[7], Guid.NewGuid().ToString("D"));
        (loads.Items ??= []).Add(load);
        Changed();
    }

    /// <summary>A notional load pattern's data (Define > Load Patterns, Notional): its base pattern, ratio and direction,
    /// fields 12-14 of the pattern as ETABS 23.2 wrote Dead, 0.002, X (L08, run copy, 2026-12-05; J02 of batch J): the base
    /// pattern's place from 1, the ratio, and the direction X as 1, Y as 2 (J02b: Live, 0.003, Y as 2, 0.003, 2).</summary>
    public void SetNotional(string name, string basePattern, double ratio, string direction)
    {
        var patterns = List(LoadsSection, LoadPatternList, "load patterns");
        var p = patterns.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no load pattern {name}.");
        var dir = Array.IndexOf(NotionalDirections, direction);
        if (dir < 1) throw Refused($"notional direction {direction}; ETABS's own saves showed X and Y only");
        p.Items![12].Number = PatternIndex(basePattern);
        SetDouble(p.Items[13], ratio);
        p.Items[14].Number = dir;
        Changed();
    }

    /// <summary>A notional pattern the file has, given another base pattern, ratio or direction. ETABS marked the case of
    /// the pattern changed (RunState 0 to 10002) when J02's ratio went from 0.002 to 0.005 (J02c of batch J, 2026-12-05):
    /// each case that loads the pattern is marked so where it was 0.</summary>
    public void ChangeNotional(string name, string basePattern, double ratio, string direction)
    {
        SetNotional(name, basePattern, ratio, direction);
        var at = PatternIndex(name);
        foreach (var c in List(LoadsSection, LoadCaseList, "load cases"))
            if (c.Items is { Count: > 18 } ci && ci[18].Items is { } loads && loads.Any(l => l.Field("LoadType")?.Number == 1 && l.Field("LoadName")?.Number == at)
                && c.Field("RunState") is { Number: 0 } state)
                state.Number = 10002;
    }

    /// <summary>Adds a concrete material as a copy of another with a new strength, as the program did for C40 from
    /// 4000Psi (13 of series 2): a new name and GUIDs, the new f'c, the grey the program gives a new material, and an
    /// empty stress-strain curve, which the program draws again itself.</summary>
    public void AddConcreteMaterial(string name, string like, double fc)
    {
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        if (materials.Any(m => m.Field("Name")?.Text == name)) throw Refused($"a second material named {name}");
        var sibling = materials.FirstOrDefault(m => m.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no material {like}.");
        if (!Is(sibling, "MaterialProperty", 3) || sibling.Field("Type")!.Number != 2 || sibling.Field("Concrete") is not { Class: "MaterialPropertyConcrete", Format: 11 })
            throw Refused($"a material like {like}, which is not a concrete material of the proven format");
        var material = Fresh(sibling);
        SetText(material.Field("Name")!, name);
        material.Field("Color")!.Number = NewColour;
        SetDouble(material.Field("Concrete")!.Field("Fc")!, fc);
        foreach (var curve in material.Field("SSCurves")?.Items ?? [])
        {
            // SAFE 20.1 keeps its curves in format 5, format 7 without its last three fields (Ehab 2026-12-06).
            if (!Is(curve, "StressStrainCurve", 7) && !(IsSafe20 && Is(curve, "StressStrainCurve", 5))) throw NoTemplate("a stress-strain curve of format 7");
            curve.Items![2].Number = 0;
            curve.Items[3].Items = null;
            curve.Field("Strain")!.Items = null;
            curve.Field("Stress")!.Items = null;
            // The values the program gave the new material's curve (13 of series 2): hysteresis, its BRB and degrading
            // parts, two empty texts and the acceptance strains of a new curve.
            var hysteresis = curve.Field("Hysteresis") is { Class: "MaterialPropertyHysteresisParameters", Format: 4 } h ? h.Items! : throw NoTemplate("a curve's hysteresis of format 4");
            SetDoubles(hysteresis, (0, 10), (1, 10), (2, 0.7), (3, 0.7), (4, 0));
            hysteresis[6].Number = 1; hysteresis[7].Number = 0; hysteresis[9].Number = 1;
            SetDoubles(hysteresis[5].Items ?? throw NoTemplate("a curve's BRB hysteresis"), (0, 1), (1, 25), (2, 50), (3, 0), (4, 1), (5, 25), (6, 50), (7, 0));
            SetDoubles(hysteresis[8].Items ?? throw NoTemplate("a curve's degrading hysteresis"), (0, 1), (1, 1), (2, 1), (3, 5), (4, 10), (5, 0), (6, 1), (7, 1), (8, 1), (9, 5), (10, 10), (11, 0));
            SetText(curve.Items[16], "");
            SetText(curve.Items[17], "");
            SetDoubles(curve.Field("Acceptance")?.Items ?? throw NoTemplate("a curve's acceptance strains"), (0, 0.01), (1, 0.02), (2, 0.05), (3, -0.005), (4, -0.01), (5, -0.02));
            curve.Field("Acceptance")!.Items![6].Number = 0;
        }
        materials.Add(material);
        Changed();
    }

    /// <summary>Keeps a joint the Engine drew on its own as a point (USERJOINT) a user point in SAFE 20.1's own file, when
    /// an area or beam of the same save made it: SAFE 20.1 keeps the point drawn first as one (Ehab 2026-12-06, its
    /// saves 01-04). Other files are left as they were.</summary>
    public void SetSafe20UserJoint(string joint)
    {
        if (!IsSafe20) return;
        var j = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8).Items!;
        j[JUserJoint].Number = 1;
        // The flags SAFE 20.1 sets on a point of its own that an object then connects to (as for a beam drawn to one).
        if (j[20].Items is { Count: >= 10 } flags) for (var k = 2; k <= 9; k++) flags[k].Number = 1;
        Changed();
    }

    /// <summary>Moves a plan point in plan as SAFE 20.1 moved a beam's end (safe20-edits5/01, Ehab 2026-12-06): the point
    /// takes its new name and place, its joints their new place, and each frame on it its new end, curve, length and
    /// local axes (the curve's end flags at 0, as SAFE left them). Only a point no area uses is moved.</summary>
    public void Safe20MovePoint(string point, string newName, double x, double y)
    {
        if (!IsSafe20 && !IsSafe227) throw Refused($"moving plan point {point}; it is proven on SAFE 20.1's own file");
        var points = List(BaysSection, PointNameList, "plan points");
        var at = points.FindIndex(p => p.Field("Name")?.Text == point) + 1;
        if (at == 0) throw new InvalidDataException($"The model has no plan point {point}.");
        if (points.Any(p => p.Field("Name")?.Text == newName)) throw Refused($"plan point name {newName}, which another plan point has");
        var joints = List(ObjectsSection, JointList, "joints");
        var mine = joints.Where(j => j.Items![JNumber].Number == at).ToList();
        var shells = List(ObjectsSection, ShellList, "areas");
        var ids = mine.Select(j => (long)(joints.IndexOf(j) + 1)).ToHashSet();
        if (shells.Any(s => s.Items![SJoints].Items?.Any(v => ids.Contains(v.Number)) == true)) throw Refused($"moving plan point {point}, which an area uses");
        var pt = points[at - 1];
        SetText(pt.Field("Name")!, newName);
        SetDouble(pt.Field("X")!, x);
        SetDouble(pt.Field("Y")!, y);
        foreach (var j in mine) foreach (var (i, v) in new[] { (JX, x), (JY, y), (JX2, x), (JY2, y) }) SetDouble(j.Items![i], v);
        foreach (var f in List(ObjectsSection, FrameList, "frames"))
        {
            var ends = f.Items![FJoints].Items;
            if (ends is not { Count: 2 } || !ends.Any(v => ids.Contains(v.Number))) continue;
            var g = f.Items;
            var curve = g[FCurve].Items!;
            for (var k = 0; k < 2; k++)
                if (ids.Contains(ends[k].Number)) { SetDouble(curve[4].Items![k], x); SetDouble(curve[5].Items![k], y); }
            if (curve[8].Items is { Count: >= 1 } c8) SetDouble(c8[0], 0);
            if (curve[9].Items is { Count: >= 2 } c9) SetDouble(c9[1], 0);
            double x0 = curve[4].Items![0].Double, y0 = curve[5].Items![0].Double, z0 = curve[6].Items![0].Double;
            double x1 = curve[4].Items![1].Double, y1 = curve[5].Items![1].Double, z1 = curve[6].Items![1].Double;
            var length = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0) + (z1 - z0) * (z1 - z0));
            SetDouble(g[FLength], length);
            if (g[FKind].Number == BeamKind && z0 == z1) BeamAxes(g[FAxes], (x1 - x0) / length, (y1 - y0) / length);
            else if (g[FKind].Number != ColumnKind) throw Refused($"moving plan point {point}, the end of a sloping frame");
        }
        Changed();
    }

    /// <summary>Moves a column's top joint in plan as SAFE 20.1 does (Edit > Move of the top joint, safe20-edits4/12, rerun
    /// for Ehab's friend 2026-12-06): the column becomes a brace. The top joint goes onto a new plan point at its new
    /// place; the column's bay leaves the column bays (the later columns' bays one place down) and a brace bay from the
    /// old point to the new one takes the frame, which becomes a brace with its new end, length and local axes (axis 1
    /// along it, 2 in its vertical plane pointing up, 3 = 1 x 2, level), and the first curve end flag at 0, as SAFE saved it.</summary>
    public void Safe20MoveColumnTop(string frame, string newPoint, double x, double y, string braceLabel)
    {
        if (!IsSafe20 && !IsSafe227) throw Refused($"moving column {frame}'s top; it is proven on SAFE 20.1's own file");
        var frames = List(ObjectsSection, FrameList, "frames");
        var column = Find(frames, FName, frame, "frame", "Frame", FrameFormat);
        var g = column.Items!;
        if (g[FKind].Number != ColumnKind) throw Refused($"moving the top of frame {frame}, which is not a column");
        var joints = List(ObjectsSection, JointList, "joints");
        var ends = g[FJoints].Items;
        if (ends is not { Count: 2 }) throw NoTemplate("a column's two joints");
        var (j0, j1) = (joints[(int)ends[0].Number - 1], joints[(int)ends[1].Number - 1]);
        var topEnd = j1.Items![JZ].Double >= j0.Items![JZ].Double ? 1 : 0;
        var top = topEnd == 1 ? j1 : j0;
        if (joints.Count(j => j.Items![JNumber].Number == top.Items![JNumber].Number && j.Items[JStory].Number == top.Items[JStory].Number) != 1)
            throw Refused($"moving column {frame}'s top, whose joint is shared");
        var points = List(BaysSection, PointNameList, "plan points");
        if (points.Any(p => p.Field("Name")?.Text == newPoint)) throw Refused($"plan point name {newPoint}, which another plan point has");
        var oldPoint = (int)top.Items![JNumber].Number;
        var point = AppendPoint(points, x, y, newPoint);
        var t = top.Items!;
        t[JNumber].Number = point;
        foreach (var (i, v) in new[] { (JX, x), (JY, y), (JX2, x), (JY2, y), (JZ2, t[JZ].Double) }) SetDouble(t[i], v);

        // The column's bay leaves the column bays when no other column holds it; the brace bay takes its shape.
        var columnBays = List(BaysSection, ColumnBayList, "column bays");
        var bayAt = (int)g[FBay].Number;
        var oldBay = columnBays[bayAt - 1];
        bool OnColumnBays(Value f) => f.Field("Kind2") is { } k ? k.Number == ColumnBayList : f.Items![FKind].Number == ColumnKind;
        if (!frames.Any(f => f != column && OnColumnBays(f) && f.Items![FBay].Number == bayAt))
        {
            columnBays.RemoveAt(bayAt - 1);
            foreach (var f in frames.Where(f => f != column && OnColumnBays(f) && f.Items![FBay].Number > bayAt)) f.Items![FBay].Number--;
        }
        var bayList = Model.Section(BaysSection).Items![BraceBayList];
        if (bayList.Kind is Kind.List or Kind.ListNoFlag && bayList.Items is null) bayList.Items = [];
        var braceBays = List(BaysSection, BraceBayList, "brace bays");
        if (braceBays.Any(b => b.Items![1].Text == braceLabel)) throw Refused($"label {braceLabel}, which another brace bay has");
        var bay = Fresh(oldBay);
        SetText(bay.Items![1], braceLabel);
        bay.Items[4].Number = oldPoint;
        bay.Items[5].Number = point;
        braceBays.Add(bay);

        g[FBay].Number = braceBays.Count;
        g[FKind].Number = BraceKind;
        if (column.Field("Kind2") is { } kind2) kind2.Number = BraceBayList;
        var curve = g[FCurve].Items!;
        SetDouble(curve[4].Items![topEnd], x);
        SetDouble(curve[5].Items![topEnd], y);
        double xi = curve[4].Items![0].Double, yi = curve[5].Items![0].Double, zi = curve[6].Items![0].Double;
        double xj = curve[4].Items![1].Double, yj = curve[5].Items![1].Double, zj = curve[6].Items![1].Double;
        var length = Math.Sqrt((xj - xi) * (xj - xi) + (yj - yi) * (yj - yi) + (zj - zi) * (zj - zi));
        SetDouble(g[FLength], length);
        if (g[FAxes].Items is not { Count: 9 } ax) throw NoTemplate("a column's local axes");
        var a = new[] { (xj - xi) / length, (yj - yi) / length, (zj - zi) / length };
        var hn = Math.Sqrt(a[0] * a[0] + a[1] * a[1]);
        if (hn == 0) throw Refused($"moving column {frame}'s top onto its own plan place");
        // Axis 2's plan part is the plan direction times a[2], as SAFE rounds it (to the last digit of safe20-edits4/12).
        var h = Math.Sqrt((xj - xi) * (xj - xi) + (yj - yi) * (yj - yi));
        var b = new[] { -((xj - xi) / h) * a[2], -((yj - yi) / h) * a[2], hn };
        // Axis 3 = 1 x 2 is level: the plan direction turned a quarter, as SAFE writes it (to the last digit).
        var c = new[] { a[1] / hn, -(a[0] / hn), 0.0 };
        for (var r = 0; r < 3; r++) { SetDouble(ax[3 * r], a[r] + 0.0); SetDouble(ax[3 * r + 1], b[r] + 0.0); SetDouble(ax[3 * r + 2], c[r] + 0.0); }
        if (g[FAt(FMadeByCoordinates)].Items is { Count: > 0 } flags) flags[0].Number = 0;
        Changed();
    }

    /// <summary>Assigns an area spring property (soil support) to an area, or takes it off (null), as SAFE 20.1 keeps it:
    /// the property's 1-based place in field 32 of its Shell@28 (safe20-edits4/02, Ehab 2026-12-06).</summary>
    public void SetAreaSpring(string area, string? property)
    {
        var shell = FindArea(area);
        // ETABS 23.2's Shell@30 keeps it in the same field 32 (its own save FINALSAVES FS16, CPM-AS1 on F1@Story2, 2026-12-16).
        if (shell.Format != Safe20Shell && !(shell.Format == 30 && (IsEtabsFile || IsSafe227))) throw Refused($"an area spring on area {area}; it is proven on SAFE 20.1's and ETABS 23.2's own files"); // ETABS itself
        var springs = Model.Section(PropertiesSection).Field("AreaSprings")?.Items ?? [];
        var at = property is null ? 0 : springs.FindIndex(x => x.Field("Name")?.Text == property) + 1;
        if (property is not null && at == 0) throw new InvalidDataException($"The model has no area spring {property}.");
        shell.Items![32].Number = at;
        Changed();
    }

    /// <summary>Assigns a point spring property to a joint, or takes it off (null), as SAFE 20.1 keeps it: the property's
    /// 1-based place in the eight bytes of the joint's field 13 (safe20-edits4/04, Ehab 2026-12-06).</summary>
    public void SetPointSpring(string joint, string? property)
    {
        if (!IsSafe20) throw Refused($"a point spring on joint {joint}; it is proven on SAFE 20.1's own file");
        var j = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8);
        var springs = Model.Section(PropertiesSection).Field("PointSprings")?.Items ?? [];
        var at = property is null ? 0 : springs.FindIndex(x => x.Field("Name")?.Text == property) + 1;
        if (property is not null && at == 0) throw new InvalidDataException($"The model has no point spring {property}.");
        if (j.Items![13].Kind != Kind.Double) throw NoTemplate($"joint {joint}'s spring slot");
        j.Items[13].Bytes = BitConverter.GetBytes((long)at);
        Changed();
    }

    /// <summary>A value to a number of significant digits, rounded, or cut off (truncate) as SAFE 20.1 keeps a mass.</summary>
    static double Significant(double v, int digits, bool truncate = false)
    {
        if (v == 0 || double.IsNaN(v) || double.IsInfinity(v)) return v;
        var scale = Math.Pow(10, digits - 1 - (int)Math.Floor(Math.Log10(Math.Abs(v))));
        return (truncate ? Math.Truncate(v * scale) : Math.Round(v * scale)) / scale;
    }

    /// <summary>Gives a new concrete in SAFE 20.1's own file the hysteresis and stress-strain curve its line asks for. A
    /// concrete SAFE 20.1 adds itself is Takeda with a simple curve, its strains at f'c and ultimate rounded (0.0022,
    /// 0.0052), where the copied concrete is Concrete with a Mander curve (Ehab 2026-12-06, its own save of CPM-C40).
    /// ETABS keeps the copy's own, so this changes nothing in any other file.</summary>
    public void SetSafe20ConcreteCurve(string name, string? hysteresis, string? curve, double? strainAtFc, double? strainUltimate, double? finalSlope)
    {
        if (!IsSafe20) return;
        var material = Model.Section(PropertiesSection).Field("Materials")!.Items!.First(m => m.Field("Name")?.Text == name);
        var c = material.Field("Concrete")!;
        // SAFE 20.1 keeps one curve on a new concrete (the copied one has two) and gives it green, where ETABS gives grey.
        if (material.Field("SSCurves")?.Items is { Count: > 1 } curves) curves.RemoveRange(1, curves.Count - 1);
        // SAFE 20.1 works a new concrete's mass from its weight with g to 7 significant digits and keeps 10, cut off (CPM-C40:
        // 0.08680555556 / 386.0886 = 2.248332521E-4, its own save, Ehab 2026-12-06). g is the file's own, from the
        // concrete copied (weight over mass).
        if (material.Field("MassPerVolume") is { } mass && material.Field("WeightPerVolume") is { Double: > 0 } weight && mass.Double > 0)
            SetDouble(mass, Significant(weight.Double / Significant(weight.Double / mass.Double, 7), 10, truncate: true));
        material.Field("Color")!.Number = 65280;
        if (hysteresis is not null)
        {
            var at = Array.IndexOf(["Elastic", "Kinematic", "Takeda", "Pivot", "Concrete", "BRB Hardening", "Degrading", "Isotropic"], hysteresis);
            if (at < 0) throw Refused($"concrete {name} with hysteresis {hysteresis}");
            c.Field("HysType")!.Number = at;
        }
        if (curve is not null)
            c.Field("SSCurveType")!.Number = curve switch { "Simple" => 1, "Mander" => 2, _ => throw Refused($"concrete {name} with a {curve} stress-strain curve") };
        if (strainAtFc is { } a) SetDouble(c.Items![6], a);
        if (strainUltimate is { } u) SetDouble(c.Items![7], u);
        if (finalSlope is { } f) SetDouble(c.Items![8], f);
        Changed();
    }

    /// <summary>Sets a frame's stiffness modifiers (area, As2, As3, J, I22, I33, mass, weight), as 15 of series 2 did.</summary>
    public void SetFrameModifiers(string frame, IReadOnlyList<double> modifiers)
    {
        if (modifiers.Count != 8) throw Refused($"{modifiers.Count} frame modifiers; the program keeps 8");
        var record = FindFrame(frame);
        var at = record.Format == Safe20Frame ? FModifier - 8 : FModifier; // SAFE 20.1's Frame@14 keeps it at 128 (safe20-edits4/06)
        if (OverModifiers(record.Items![at], modifiers)) { Changed(); return; }
        var modifier = Blank("FrameModifier", 2);
        var f = modifier.Items!;
        f[0].Number = 1;
        SetDouble(f[9], 1);
        f[10].Items = modifiers.Select(DoubleValue).ToList();
        record.Items[at] = Named(modifier, record.Items[at].Name);
        Changed();
    }

    /// <summary>Turns a level beam's local axes about axis 1 by an angle in degrees: the angle and the two axes turned
    /// (26 of series 2: 30 degrees on beam 31).</summary>
    public void SetFrameAngle(string frame, double degrees)
    {
        var record = FindFrame(frame);
        var f = record.Items!;
        if (f[FKind].Number == BraceKind && f[FCurve].Items is { } bc
            && (bc[4].Items![0].Double != bc[4].Items![1].Double || bc[5].Items![0].Double != bc[5].Items![1].Double) && f[FAxes].Items is { Count: 9 } bax)
        {
            // A sloping brace: axis 1 along it, axes 2 and 3 turned about it from the brace's own (axis 2 in its vertical
            // plane, up): 2 = 2' cos + 3' sin, 3 = -2' sin + 3' cos. All 443 braces of Ahmed's run copy match this to the
            // 16th digit, at angles from -174.9 to 189.7 degrees (D432, D444-D450 among them).
            double dx = bc[4].Items![1].Double - bc[4].Items![0].Double, dy = bc[5].Items![1].Double - bc[5].Items![0].Double, dz = bc[6].Items![1].Double - bc[6].Items![0].Double;
            var len = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            var u = new[] { dx / len, dy / len, dz / len };
            var hn = Math.Sqrt(u[0] * u[0] + u[1] * u[1]);
            var b0 = new[] { -u[0] * u[2] / hn, -u[1] * u[2] / hn, hn };
            var c0 = new[] { u[1] * b0[2] - u[2] * b0[1], u[2] * b0[0] - u[0] * b0[2], u[0] * b0[1] - u[1] * b0[0] };
            var t = Math.PI * degrees / 180;
            for (var r = 0; r < 3; r++)
            {
                SetDouble(bax[3 * r + 1], b0[r] * Math.Cos(t) + c0[r] * Math.Sin(t) + 0.0);
                SetDouble(bax[3 * r + 2], -b0[r] * Math.Sin(t) + c0[r] * Math.Cos(t) + 0.0);
            }
            SetDouble(f[FAngle], degrees);
            Changed();
            return;
        }
        if (f[FKind].Number != BeamKind)
        {
            // A vertical column, at any angle before (Ahmed's run copy R04, 2026-12-05: column 681 from 167.197 to 30
            // degrees): axis 1 stays up, axis 2 is (cos, sin, 0) and axis 3 (-sin, cos, 0) in plan, nothing else changes.
            var cv = f[FCurve];
            if (cv.Items![4].Items![0].Double != cv.Items[4].Items![1].Double || cv.Items[5].Items![0].Double != cv.Items[5].Items![1].Double)
                throw Refused($"turning frame {frame}, which is neither a beam nor a vertical column");
            var axes = f[FAxes].Items!;
            if (axes.Count != 9 || axes[6].Double != 1 || axes[0].Double != 0 || axes[3].Double != 0) throw Refused($"turning column {frame}, whose axis 1 is not straight up");
            var t = Math.PI * degrees / 180;
            SetDouble(axes[1], Math.Cos(t)); SetDouble(axes[2], -Math.Sin(t));
            SetDouble(axes[4], Math.Sin(t)); SetDouble(axes[5], Math.Cos(t));
            SetDouble(f[FAngle], degrees);
            Changed();
            return;
        }
        // From the axes of a beam not turned, whatever angle it had: the run copy's column 681 went from one angle to another so (R04).
        var curve = f[FCurve];
        double x1 = curve.Items![4].Items![0].Double, x2 = curve.Items[4].Items![1].Double, y1 = curve.Items[5].Items![0].Double, y2 = curve.Items[5].Items![1].Double;
        if (curve.Items[6].Items![0].Double != curve.Items[6].Items![1].Double) throw Refused($"turning frame {frame}, which is not level");
        var length = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
        BeamAxes(f[FAxes], (x2 - x1) / length, (y2 - y1) / length);
        var a = Math.PI * degrees / 180;
        double c = Math.Cos(a), s = Math.Sin(a);
        var m = f[FAxes].Items!;
        for (var row = 0; row < 3; row++)
        {
            double a2 = m[row * 3 + 1].Double, a3 = m[row * 3 + 2].Double;
            SetDouble(m[row * 3 + 1], c * a2 + s * a3 + 0.0);
            SetDouble(m[row * 3 + 2], c * a3 - s * a2 + 0.0);
        }
        SetDouble(f[FAngle], degrees);
        Changed();
    }

    /// <summary>Adds a uniform load on an area in a load pattern, by gravity, in the file's force per area (18 of series 2:
    /// 2 kN/m2 on slab 1 in Live, kept as -0.002 N/mm2: the program keeps a gravity area load with its sign down).</summary>
    public void AddAreaGravityLoad(string area, string pattern, double value) => AddAreaUniformLoad(area, pattern, 6, -value);

    /// <summary>The same in a local direction (1, 2, 3), global X, Y (4, 5) or gravity (6), the value as the file keeps it.
    /// The reader knows 1, 2, 3 and 5 from real files; a pressure on a wall (local 3) is the usual one that is not gravity.</summary>
    public void AddAreaUniformLoad(string area, string pattern, long dir, double value)
    {
        if (dir is not (>= 1 and <= 9)) throw Refused($"an area load in direction {dir}; local 1, 2, 3, global X, Y, gravity and the three projected are known");
        if (dir != 6) NotProven($"a uniform load in {(dir < 4 ? $"local {dir}" : $"direction {dir}")} on area {area}"); // ETABS's own: AS1a, F12
        var record = FindArea(area);
        var loads = record.Items![ShellField(record, SUniformLoads)];
        if (loads.Kind is not (Kind.List or Kind.ListNoFlag)) throw NoTemplate("an area's list of uniform loads");
        var patternIndex = PatternIndex(pattern);
        // SAFE 20.1 keeps a slab's uniform loads of several patterns in one list of ShellUniformLoad@1 records (its own
        // RC-PN, F1 in Dead and Live): a load in another pattern goes after them. A load already there in the same pattern
        // is not shown by any SAFE save, and on ETABS only a first load is proven. set_loads and assign_object_loads on RC-PN took the
        // Dead load off and could not put the new one on beside the Live one (every-option test, Ehab 2026-12-14).
        var others = loads.Items ?? [];
        // A second one in the same pattern goes after the first, as ETABS 23.2 keeps two loads of one pattern on a frame (E2).
        if ((IsSafe20 || IsSafe227) && others.All(l => Is(l, "ShellUniformLoad", 1))) { if (others.Any(l => l.Items![3].Number == patternIndex)) NotProvenIn227($"second uniform load of one pattern on area {area}"); }
        var load = Blank("ShellUniformLoad", 1);
        var f = load.Items!;
        f[0].Number = 1;
        f[1].Number = 1;
        // The area's own place in the area list, as every uniform load SAFE itself wrote has it (all 34 of its RC-PN example
        // and all 22 of a SAFE 22.7 file; real-file fault hunt, 2026-12-23: a changed floor load was written with 0).
        if (IsSafe20 || IsSafe227) f[2].Number = List(ObjectsSection, ShellList, "areas").IndexOf(record) + 1;
        f[3].Number = patternIndex;
        f[5].Number = dir;
        SetDouble(f[6], value);
        SetText(f[^1], Guid.NewGuid().ToString("D"));
        loads.Items = [.. others, load];
        Changed();
    }

    /// <summary>Adds a slab property as a copy of another with a new thickness (19 of series 2: SLAB250 from SLAB200): the
    /// thicknesses, the program's colour for it, and the two values the program fills in later (0 and a notional size of 1).</summary>
    public void AddSlabProperty(string name, string like, double thickness)
    {
        var shells = Model.Section(PropertiesSection).Field("Shells")?.Items ?? throw NoTemplate("the slab and wall property list");
        if (shells.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second slab or wall property named {name}");
        var sibling = shells.FirstOrDefault(s => s.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no slab or wall property {like}.");
        // SAFE 20.1's slab properties are of format 8 (its own save 13 of CPM-S300, Ehab 2026-12-06): the same change,
        // with its value filled in later at field 43 and SAFE 20.1's colour for it.
        var safe20 = IsSafe20 && Is(sibling, "ShellProperty", 8);
        if (!Is(sibling, "ShellProperty", 10) && !safe20) throw Refused($"a property like {like}, which is not of the proven format");
        var copy = Fresh(sibling);
        SetText(copy.Field("Name")!, name);
        foreach (var field in new[] { "MembraneThickness", "BendingThickness", "SlabThickness" }) SetDouble(copy.Field(field)!, thickness);
        copy.Field("Color")!.Number = safe20 ? 16776960 : 16711935; // the program's colour for SLAB250 (series 2, 19); SAFE 20.1's for CPM-S300
        copy.Items![safe20 ? 43 : ShellFilledLater].Number = 0;
        ClearLayers(copy); // a slab that was layered once keeps its old layers; a new one has none (Z24 of NPZ, 2026-12-31)
        // The slab copied may be orthotropic (Model-A's stiff slabs, 2026-12-23); the new one is only when its own row says so (SetOrthotropic).
        if ((IsSafe20 || IsSafe227) && EdbSafeValues.Flag(copy) is { } orthotropic) copy.Items[orthotropic].Number = 0;
        if (copy.Field("TimeDependent") is { Items: { Count: > 1 } time } && time[1].Kind == Kind.Double) SetDouble(time[1], 1);
        shells.Add(copy);
        Changed();
    }

    /// <summary>A plain slab property's thickness changed: the membrane, bending and slab thicknesses, as a slab property
    /// of that thickness has them (AddSlabProperty, series 2's 19).</summary>
    public void SetSlabThickness(string name, double thickness)
    {
        var shells = Model.Section(PropertiesSection).Field("Shells")?.Items ?? throw NoTemplate("the slab and wall property list");
        var p = shells.FirstOrDefault(s => s.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no slab or wall property {name}.");
        // SAFE 20.1's slab properties are of format 8 (its own save of SLAB made 9 thick, safe20-edits4/13).
        if (!Is(p, "ShellProperty", 10) && !(IsSafe20 && Is(p, "ShellProperty", 8))) throw Refused($"property {name}, which is not of the proven format");
        var fields = new[] { "MembraneThickness", "BendingThickness", "SlabThickness" };
        // SAFE 22.7's own stiff slabs hold their thickness in all three; one the Engine wrote before 2026-12-23 may hold 0 in the first two.
        // ETABS's own Slab1, made through its tables, holds 0 there and keeps it (00-base, as a wall in L13a).
        if (!IsSafe20) fields = [.. fields.Where(f => p.Field(f)!.Double != 0)];
        if (fields.Select(f => p.Field(f)!.Double).Distinct().Count() != 1) throw Refused($"a new thickness for {name}, whose membrane, bending and slab thicknesses differ");
        foreach (var field in fields) SetDouble(p.Field(field)!, thickness);
        Changed();
    }

    /// <summary>Adds a wall property as a copy of another with a new thickness (118 of series 3: WALL200 from Wall1): the
    /// three thicknesses a wall keeps, grey, and the two values the program fills in later.</summary>
    public void AddWallProperty(string name, string like, double thickness)
    {
        var shells = Model.Section(PropertiesSection).Field("Shells")?.Items ?? throw NoTemplate("the slab and wall property list");
        if (shells.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second slab or wall property named {name}");
        var sibling = shells.FirstOrDefault(s => s.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no slab or wall property {like}.");
        // SAFE 20.1's walls are of format 8, thickness at 39 and the value filled in later at 43 (its own save of CPM-W8 from
        // Wall1, Ehab 2026-12-06).
        var safe20 = IsSafe20 && Is(sibling, "ShellProperty", 8);
        if (!Is(sibling, "ShellProperty", 10) && !safe20) throw Refused($"a property like {like}, which is not of the proven format");
        var (wallThickness, filledLater) = safe20 ? (39, 43) : (WallThickness, ShellFilledLater);
        // A wall of one thickness keeps it three times (series 3); one saved from the program's tables keeps only the wall
        // thickness, with membrane and bending 0 (00-base's Wall1, and CPM-W250 ETABS 23.2 added to it in L13a, 2026-12-05).
        var tableWall = sibling.Field("MembraneThickness")!.Double == 0 && sibling.Field("BendingThickness")!.Double == 0;
        if (sibling.Items![wallThickness].Double == 0 || !tableWall && sibling.Items[wallThickness].Double != sibling.Field("MembraneThickness")!.Double
            || IsWallAutoSelect(sibling))
            throw Refused($"a wall like {like}, which is not a wall of one thickness");
        if (thickness <= 0) throw Refused($"a thickness of {N(thickness)}");
        var copy = Fresh(sibling);
        SetText(copy.Field("Name")!, name);
        if (!tableWall)
        {
            SetDouble(copy.Field("MembraneThickness")!, thickness);
            SetDouble(copy.Field("BendingThickness")!, thickness);
        }
        SetDouble(copy.Items![wallThickness], thickness);
        copy.Field("Color")!.Number = safe20 ? 16776960 : NewColour;
        copy.Items[filledLater].Number = 0;
        if (copy.Field("TimeDependent") is { Items: { Count: > 1 } time } && time[1].Kind == Kind.Double) SetDouble(time[1], 1);
        shells.Add(copy);
        Changed();
    }

    const int WallThickness = 41;
    /// <summary>The shell property's whole number the program fills in later (0 in a new one, series 2 and 3): field 46,
    /// right after the auto select byte (edits2/19 SLAB200 1281, SLAB250 0; edits3/118 WALL200 0).</summary>
    const int ShellFilledLater = 46;

    /// <summary>Adds a uniform temperature change on an area (129 of series 3: 25 degrees on slab 1 in Dead). Only one on
    /// an area that had none is proven.</summary>
    public void AddAreaTemperatureLoad(string area, string pattern, double temperature)
    {
        var record = FindArea(area);
        var loads = record.Items![ShellField(record, STemperatureLoads)];
        if (loads.Kind is not (Kind.List or Kind.ListNoFlag)) throw NoTemplate("an area's list of temperature loads");
        // A second record after the first, as a frame's: ETABS 23.2 keeps both (AddFrameTemperatureLoad). AS1a has two and three
        // on an area (F13; Model-A 061520: floor F32 has a temperature load already, 2026-12-23).
        if (loads.Items?.Count > 0) NotProven($"second temperature load on area {area}");
        var load = Blank("ShellTemperatureLoad", 2);
        load.Items![0].Number = 1;
        load.Field("LoadPattern")!.Number = PatternIndex(pattern);
        load.Items[5].Number = 1;
        SetDouble(load.Field("T")!, temperature);
        SetText(load.Field("Guid")!, Guid.NewGuid().ToString("D"));
        if (loads.Items is { Count: > 0 } have) have.Add(load); else loads.Items = [load];
        Changed();
    }

    /// <summary>SAFE's temperature change on a floor, at its top and its bottom (EdbSave.SafeTemperatures.cs).</summary>
    public void AddSafeAreaTemperature(string area, string pattern, double top, double bottom)
    {
        AddAreaTemperatureLoad(area, pattern, 0);
        var record = FindArea(area);
        SafeTopAndBottom(record.Items![ShellField(record, STemperatureLoads)].Items![^1], top, bottom);
    }

    /// <summary>The same on a beam or column. SAFE 22.7's own files show the two. SAFE 20.1 itself saved a frame's one
    /// temperature, set by its API, in T with the two at 0 (Ehab's frame-temp.FDB, 2026-12-14), so that is written the same;
    /// two that differ go where SAFE 22.7 has them, and are said to be not proven.</summary>
    public void AddSafeFrameTemperature(string frame, string pattern, double top, double bottom)
    {
        if (IsSafe20 && top == bottom) { AddFrameTemperatureLoad(frame, pattern, top); return; }
        AddFrameTemperatureLoad(frame, pattern, 0);
        SafeTopAndBottom(FindFrame(frame).Field("TemperatureLoads")!.Items![^1], top, bottom);
        // Every frame temperature in Ahmed's SAFE 22.7 files has the two the same (22), so which one is the top is not shown.
        if (IsSafe20 || top != bottom) NotProven($"temperature gradient on frame {frame}");
    }

    void SafeTopAndBottom(Value load, double top, double bottom)
    {
        if (!IsSafe20 && !IsSafe227 || load.Format != 2) throw Refused("a top and a bottom temperature");
        SetDouble(load.Items![^3], top);
        SetDouble(load.Items[^2], bottom);
        Changed();
    }

    const int STemperatureLoads = 82;

    /// <summary>The lists of loads in an area's record: uniform, non-uniform, temperature, and the wind pressure coefficients (DIA, 2026-12-31).</summary>
    static readonly int[] ShellLoadLists = [SUniformLoads, SNonUniformLoads, STemperatureLoads, SWindPressures];

    /// <summary>Adds a pier label (163 of series 3: P2 after P1), a copy of the last with its own name.</summary>
    public void AddPierLabel(string name)
    {
        // ETABS leaves an empty list when the last label was deleted there (Z01 of NPZ, 2026-12-31).
        var piers = Model.Section(DesignSection).Items is { Count: > PierList } design && design[PierList] is { Kind: Kind.List } held && (held.Items ??= []) is var list && list.All(p => Is(p, "WallPier", 3))
            ? list : throw NoTemplate("a pier label of format 3");
        if (piers.Any(p => p.Field("Name")?.Text == name)) throw Refused($"a second pier label named {name}");
        var copy = piers.Count > 0 ? Fresh(piers[^1]) : FirstPier();
        SetText(copy.Field("Name")!, name);
        piers.Add(copy);
        Model.Section(DesignSection).Items![PierList].Rows = 1;
        Changed();
    }

    // A pier label as ETABS makes one: its GUID, its name, 1 and 0 (Z08 of NPZ, 2026-12-31).
    Value FirstPier()
    {
        var pier = Blank("WallPier", 3);
        SetText(pier.Field("Guid")!, Guid.NewGuid().ToString("D"));
        pier.Items![2].Number = 1;
        return pier;
    }

    /// <summary>Adds a spandrel label (165 of series 3: S1, SpandrelLabel.SetSpandrel with MultiStory false; the run copy
    /// keeps the same record): a GUID, the name, 1 and 0, after the last in section 8's spandrel list.</summary>
    public void AddSpandrelLabel(string name)
    {
        var design = Model.Section(DesignSection).Items;
        if (design is not { Count: > SpandrelList } || design[SpandrelList].Kind != Kind.List) throw NoTemplate("the spandrel label list");
        var list = design[SpandrelList].Items ??= [];
        if (!list.All(p => Is(p, "WallSpandrel", 3))) throw NoTemplate("spandrel labels of format 3");
        if (list.Any(p => p.Field("Name")?.Text == name)) throw Refused($"a second spandrel label named {name}");
        var record = Blank("WallSpandrel", 3);
        SetText(record.Field("Guid")!, Guid.NewGuid().ToString("D"));
        SetText(record.Field("Name")!, name);
        record.Items![2].Number = 1;
        record.Items[3].Number = 0;
        list.Add(record);
        // The list is one row of labels (R33: 1x1 to 1x2).
        design[SpandrelList].Rows = 1;
        design[SpandrelList].Columns = list.Count;
        Changed();
    }

    internal const int SpandrelList = 10;

    /// <summary>A material's modal damping ratio (149b of series 3: 4000Psi to 0.05, the rest kept).</summary>
    public void SetMaterialModalDamping(string material, double ratio)
    {
        if (ratio is < 0 or >= 1) throw Refused($"a damping ratio of {ratio}");
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var record = materials.FirstOrDefault(m => m.Field("Name")?.Text == material) ?? throw new InvalidDataException($"The model has no material {material}.");
        var damping = record.Field("Damping");
        if (damping is null || !Is(damping, "MaterialDamping", 1)) throw NoTemplate($"material {material}'s damping of format 1");
        SetDouble(damping.Field("ModalRatio")!, ratio);
        Changed();
    }

    /// <summary>A response spectrum case's constant modal damping (177b of series 3: RSX from 0.05 to 0.03).</summary>
    public void SetCaseModalDamping(string loadCase, double ratio)
    {
        if (ratio is < 0 or >= 1) throw Refused($"a damping ratio of {ratio}");
        var record = List(LoadsSection, CaseList, "load cases").FirstOrDefault(c => c.Items![0].Text == loadCase) ?? throw new InvalidDataException($"The model has no load case {loadCase}.");
        if (!Is(record, "LoadCase", 13) || record.Field("Type")!.Number != ResponseSpectrumType) throw Refused($"case {loadCase}, which is not a response spectrum case of format 13");
        SetDouble(record.Items![CaseConstantDamping], ratio);
        Changed();
    }

    const int CaseList = 3, ResponseSpectrumType = 8, CaseConstantDamping = 25;

    /// <summary>Adds a response spectrum case as a copy of one with a single U1 load, on another function (175 of series 3:
    /// RSA on RSASCE like RSX): its name, the function's place, not run, and the next case index.</summary>
    public void AddResponseSpectrumCase(string name, string like, string function)
    {
        var cases = List(LoadsSection, CaseList, "load cases");
        if (cases.Any(c => c.Items![0].Text == name)) throw Refused($"a second load case named {name}");
        var sibling = cases.FirstOrDefault(c => c.Items![0].Text == like) ?? throw new InvalidDataException($"The model has no load case {like}.");
        if (!Is(sibling, "LoadCase", 13) || sibling.Field("Type")!.Number != ResponseSpectrumType || sibling.Field("NLoads")!.Number != 1)
            throw Refused($"a case like {like}, which is not a response spectrum case of format 13 with one load");
        var functions = Model.Section(LoadsSection).Items![FunctionList].Items ?? throw NoTemplate("the function list");
        var index = functions.FindIndex(f => f.Field("Name")?.Text == function) + 1;
        if (index == 0) throw new InvalidDataException($"The model has no function {function}.");
        var copy = Fresh(sibling);
        SetText(copy.Items![0], name);
        copy.Items[18].Items![0].Items![5].Number = index;
        copy.Field("RunState")!.Number = 0;
        copy.Field("CaseIndex")!.Number = cases.Count;
        cases.Add(copy);
        Changed();
    }

    const int FunctionList = 9;

    /// <summary>Turns the program's eigen modal case into Ritz on one load pattern (178 of series 3: Modal on Dead, 0
    /// cycles, target 99 %), with every value the program changed beside it.</summary>
    public void SetModalRitz(string loadCase, string pattern)
    {
        var record = List(LoadsSection, CaseList, "load cases").FirstOrDefault(c => c.Items![0].Text == loadCase) ?? throw new InvalidDataException($"The model has no load case {loadCase}.");
        if (!Is(record, "LoadCase", 13) || record.Field("Type")!.Number != EigenType || record.Field("NLoads")!.Number != 0)
            throw Refused($"case {loadCase}, which is not an eigen modal case of format 13 with no loads");
        var f = record.Items!;
        SetText(record.Field("DesignName")!, "");
        record.Field("Type")!.Number = RitzType;
        f[7].Number = 0; f[8].Number = 0;
        record.Field("NLoads")!.Number = 1;
        var load = Blank("LoadAssignment", 2);
        load.Field("LoadType")!.Number = 1;
        load.Field("LoadName")!.Number = PatternIndex(pattern);
        SetDouble(load.Field("ScaleFactor")!, 1);
        load.Items![12].Number = 1;
        SetDouble(load.Items[18], 1);
        SetDouble(load.Field("TargetMassRatio")!, 99);
        f[18].Items = [load];
        record.Field("RunState")!.Number = 0;
        f[53].Number = 0; f[54].Number = 0; f[61].Number = 0; f[62].Number = 0;
        Changed();
    }

    const int EigenType = 6, RitzType = 7;

    /// <summary>A wall's rebar ratio for creep analysis given by the user (126 of series 3: wall 2 at 0.004). The program
    /// kept the analysis options' least tension ratio for cracking beside it (0.0025 then).</summary>
    public void SetWallCreepRebarRatio(string area, double ratio)
    {
        if (ratio is <= 0 or >= 1) throw Refused($"a rebar ratio of {ratio}");
        var record = FindArea(area);
        if (record.Items![SKind].Number == FloorKind) throw Refused($"area {area}, a floor; the series gave the ratio to a wall");
        var field = record.Field("RebarRatio")!;
        if (field.Class is not null)
        {
            // A wall that has a ratio record already (From Design) turns to User Ratio in it: field 6 to 1 and the
            // first ratio set, the rest kept (R09 of the big test on Ahmed's run copy, 2026-12-05, ETABS 23.2 wall 240).
            if (!Is(field, "ShellRebarRatio", 2) || field.Items![31].Items is not { Count: > 0 } ratios) throw Refused($"area {area}, whose creep rebar ratio record is not of the proven format");
            field.Items[6].Number = 1;
            SetDouble(ratios[0], ratio);
            Changed();
            return;
        }
        var run = Model.Section(1).All("RunArray").SingleOrDefault(r => r.Format == 11)?.Field("CrackingMinTension") ?? throw NoTemplate("the run options' least tension ratio for cracking");
        var data = Blank("ShellRebarRatio", 2);
        var f = data.Items!;
        SetText(f[0], Guid.NewGuid().ToString("D"));
        f[1].Number = 1;
        f[6].Number = 1;
        f[31].Items = new[] { ratio, 0, 0, 0, 0 }.Select(DoubleValue).ToList();
        f[32].Items = new[] { run.Double, 0, 0, 0, 0 }.Select(DoubleValue).ToList();
        record.Items[record.Items.IndexOf(field)] = Named(data, field.Name);
        Changed();
    }

    /// <summary>A wall's auto mesh into Nv x Nh pieces (125 of series 3: wall 2, 2 by 3, restraints at the new joints).</summary>
    public void SetWallMesh(string area, int vertical, int horizontal)
    {
        if (vertical is < 1 or > 1000 || horizontal is < 1 or > 1000) throw Refused($"a wall mesh of {vertical} x {horizontal}");
        var record = FindArea(area);
        if (record.Items![SKind].Number == FloorKind) throw Refused($"area {area}, a floor; the series meshed a wall");
        record.Field("WallMesh")!.Number = -1;
        record.Items[SWallMeshHorizontal].Number = horizontal;
        record.Items[SWallMeshVertical].Number = vertical;
        Changed();
    }

    const int SWallMeshHorizontal = 49, SWallMeshVertical = 50;

    /// <summary>A concrete beam section's top cover (153 of series 3: BM300x500 from 60 to 50 mm; the program also set
    /// the flag before it from 1 to 2) and a concrete column section's bars along the 3 axis (154: COL400 from 3 to 4).</summary>
    public void SetConcreteSectionRebar(string section, string what, double value)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        var record = sections.FirstOrDefault(x => x.Field("Name")?.Text == section) ?? throw new InvalidDataException($"The model has no frame section {section}.");
        var concrete = record.Field("Concrete");
        if (!Is(record, "FrameSection", 19) || concrete is null || !Is(concrete, "ConcreteProperties", 6)) throw Refused($"section {section}, which is not a concrete section of the proven format");
        var f = concrete.Items!;
        switch (what)
        {
            case "beam-cover-top":
                if (value <= 0) throw Refused($"a cover of {N(value)}");
                f[3].Number = 2;
                SetDouble(f[4], value);
                break;
            case "column-bars-3":
                if (value is < 2 or > 100 || value != Math.Floor(value)) throw Refused($"{value} bars");
                f[14].Number = (long)value;
                break;
            default:
                throw Refused($"section rebar {what}; the proven ones are beam-cover-top and column-bars-3");
        }
        Changed();
    }

    /// <summary>The analysis options proven one by one in series 3, kept in the run options record: all six degrees of
    /// freedom (102), nonlinear hinges in elements or in links (103), floor and wall mesh sizes in the file's length
    /// (104, 105), the least tension rebar ratio for cracking (106), design threads (107), the solver (108).</summary>
    public void SetAnalysisOption(string option, string value)
    {
        var run = Model.Section(1).All("RunArray").ToList();
        if (run.Count != 1 || run[0].Format != 11) throw NoTemplate("one run options record of format 11");
        Value Named(string name) => run[0].Field(name) ?? throw NoTemplate($"the run options' {name}");
        double Number(string text, double least, double most) =>
            double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v >= least && v <= most ? v : throw Refused($"{option} {text}");
        switch (option)
        {
            case "dof":
                if (value != "all") throw Refused($"degrees of freedom {value}; only all six are proven (the XZ plane also changed the views)");
                foreach (var d in Named("ActiveDOF").Items ?? throw NoTemplate("the active degrees of freedom")) d.Number = 1;
                break;
            case "hinges":
                Named("HingesInLinks").Number = value switch { "links" => 1, "elements" => 0, _ => throw Refused($"hinges {value}; give links or elements") };
                break;
            case "floor-mesh-size": SetDouble(Named("FloorMeshSize"), Number(value, 1e-9, 1e9)); break;
            case "wall-mesh-size": SetDouble(Named("WallMeshSize"), Number(value, 1e-9, 1e9)); break;
            case "cracking-min-tension": SetDouble(Named("CrackingMinTension"), Number(value, 0, 1)); break;
            case "cracking-min-compression":
                // The eight bytes after the tension ratio, read as two whole numbers, where the reader finds it
                // (EdbAnalysisOptions); no save changed it.
                var after = run[0].Items!.IndexOf(Named("CrackingMinTension")) + 1;
                var ratio = BitConverter.GetBytes(Number(value, 0, 1));
                if (after < 1 || run[0].Items![after].Kind != Kind.Int32 || run[0].Items![after + 1].Kind != Kind.Int32) throw NoTemplate("the least compression rebar for cracking");
                run[0].Items![after].Number = BitConverter.ToInt32(ratio, 0);
                run[0].Items![after + 1].Number = BitConverter.ToInt32(ratio, 4);
                NotProven("the least compression rebar for cracking");
                break;
            case "design-threads": Named("DesignThreads").Number = (int)Number(value, 0, 256); break;
            case "solver":
                Named("Solver").Number = value switch { "advanced" => 1, "standard" => 0, _ => throw Refused($"solver {value}; give advanced or standard") };
                break;
            default:
                throw Refused($"analysis option {option}; the proven ones are dof, hinges, floor-mesh-size, wall-mesh-size, cracking-min-tension, design-threads and solver");
        }
        Changed();
    }

    /// <summary>Iterative P-Delta based on loads (109 of series 3: Dead times 1, tolerance 0.001): the method, the
    /// tolerance, and each pattern's factor.</summary>
    public void SetPDeltaIterative(IReadOnlyList<(string Pattern, double Scale)> loads, double tolerance)
    {
        var run = Model.Section(1).All("RunArray").SingleOrDefault(r => r.Format == 11) ?? throw NoTemplate("one run options record of format 11");
        if (loads.Count == 0 || tolerance <= 0) throw Refused("a P-Delta with no loads or no tolerance");
        var patterns = List(LoadsSection, LoadPatternList, "load patterns");
        foreach (var (pattern, scale) in loads)
        {
            var record = patterns[PatternIndex(pattern) - 1];
            if (!Is(record, "LoadPattern", 4)) throw Refused($"pattern {pattern} of format {record.Format}");
            SetDouble(record.Field("PDeltaFactor")!, scale);
        }
        run.Field("PDeltaMethod")!.Number = 2;
        SetDouble(run.Field("PDeltaTolerance")!, tolerance);
        Changed();
    }

    /// <summary>Any P-Delta option the Engine sets (every-button test on Ahmed's run copy, 2026-12-05): 0 none, 1 non-iterative
    /// based on mass, 2 iterative based on loads. The method is RunArray's PDeltaMethod (ao-0 "NONE" 0, ao-2 "NONITERATIVE" 1,
    /// ao-1 and 109 "ITERATIVE" 2); iterative also sets the tolerance and each pattern's PDeltaFactor, the patterns not named
    /// going to 0, as the program's own P-Delta table leaves them. Other methods keep the factors as they are.</summary>
    public void SetPDelta(int method, IReadOnlyList<(string Pattern, double Scale)> loads, double tolerance)
    {
        if (method == 2) { ZeroPDeltaFactorsExcept(loads.Select(l => l.Pattern)); SetPDeltaIterative(loads, tolerance); return; }
        if (method is not (0 or 1)) throw Refused($"P-Delta method {method}");
        var run = Model.Section(1).All("RunArray").SingleOrDefault(r => r.Format == 11) ?? throw NoTemplate("one run options record of format 11");
        run.Field("PDeltaMethod")!.Number = method;
        Changed();
    }

    void ZeroPDeltaFactorsExcept(IEnumerable<string> keep)
    {
        var names = keep.ToHashSet(StringComparer.Ordinal);
        foreach (var p in List(LoadsSection, LoadPatternList, "load patterns"))
            if (Is(p, "LoadPattern", 4) && !names.Contains(p.Field("Name")?.Text ?? "") && p.Field("PDeltaFactor") is { } f && f.Double != 0) SetDouble(f, 0);
    }

    /// <summary>Adds a non-uniform gravity load on an area, value = A x + B y + C z + D in the file's units, negative
    /// values set to zero (128 of series 3: slab 1 in Live, B 0.5 kN/m2 per m and D 1 kN/m2, kept as 5E-07 and 0.001).
    /// Another direction takes the number an area's uniform load has for it; restriction 0 all values, 1 negative ones zero (both in the program's
    /// files), 2 positive ones zero by the form's order.</summary>
    public void AddAreaNonUniformLoad(string area, string pattern, double a, double b, double c, double d, long dir = 6, long restriction = 1)
    {
        var record = FindArea(area);
        var loads = record.Items![ShellField(record, SNonUniformLoads)];
        if (loads.Kind is not (Kind.List or Kind.ListNoFlag)) throw NoTemplate("an area's list of non-uniform loads");
        var load = Blank("ShellNonUniformLoad", 2);
        load.Items![0].Number = 1;
        load.Field("LoadPattern")!.Number = PatternIndex(pattern);
        SetDouble(load.Field("A")!, a); SetDouble(load.Field("B")!, b); SetDouble(load.Field("C")!, c); SetDouble(load.Field("D")!, d);
        load.Field("Dir")!.Number = dir;
        load.Field("Restriction")!.Number = restriction;
        SetText(load.Field("Guid")!, Guid.NewGuid().ToString("D"));
        (loads.Items ??= []).Add(load);
        Changed();
    }

    /// <summary>Takes an area's non-uniform load off.</summary>
    public void RemoveAreaNonUniformLoad(string area, string pattern, double[] v, long dir, long restriction)
    {
        var record = FindArea(area);
        var p = PatternIndex(pattern);
        RemoveLoad(record.Items![ShellField(record, SNonUniformLoads)], $"area {area}'s non-uniform load in {pattern}",
            l => l.Class == "ShellNonUniformLoad" && l.Field("LoadPattern")!.Number == p && (l.Field("Dir")!.Number == dir || dir == 6 && l.Field("Dir")!.Number == 10) && l.Field("Restriction")!.Number == restriction
                 && Same(l.Field("A")!.Double, v[0]) && Same(l.Field("B")!.Double, v[1]) && Same(l.Field("C")!.Double, v[2]) && Same(l.Field("D")!.Double, v[3]));
    }

    /// <summary>A shell's wind pressure coefficient in a wind pattern (Assign > Shell Loads > Wind Pressure Coefficient), the record as ETABS's own
    /// of W1 in DIA (2026-12-31). The list of what the wind gives each corner is the program's to fill at its run.</summary>
    public void AddAreaWindPressure(string area, string pattern, double cp, bool windward)
    {
        var record = FindArea(area);
        var loads = record.Items![ShellField(record, SWindPressures)];
        if (loads.Kind is not (Kind.List or Kind.ListNoFlag)) throw NoTemplate("an area's list of wind pressure coefficients");
        var load = Blank("ShellWindPressureLoad", 1);
        load.Items![0].Number = 1;
        load.Field("LoadPattern")!.Number = PatternIndex(pattern);
        SetDouble(load.Field("Cp")!, cp);
        load.Field("Windward")!.Number = windward ? 1 : 2;
        SetText(load.Field("Guid")!, Guid.NewGuid().ToString("D"));
        (loads.Items ??= []).Add(load);
        Changed();
    }

    /// <summary>Takes a shell's wind pressure coefficient off.</summary>
    public void RemoveAreaWindPressure(string area, string pattern, double cp, bool windward)
    {
        var record = FindArea(area);
        var p = PatternIndex(pattern);
        RemoveLoad(record.Items![ShellField(record, SWindPressures)], $"area {area}'s wind pressure coefficient in {pattern}",
            l => l.Class == "ShellWindPressureLoad" && l.Field("LoadPattern")!.Number == p && l.Field("Windward")!.Number == (windward ? 1 : 2) && Same(l.Field("Cp")!.Double, cp));
    }

    const int SWindPressures = 83;

    const int SNonUniformLoads = 81;

    /// <summary>Adds a shell uniform load set (130 of series 3: SET1 with Dead 1.1 and Live 2.2 kN/m2, kept in N/mm2).</summary>
    public void AddUniformLoadSet(string name, IReadOnlyList<(string Pattern, double Value)> loads)
    {
        if (loads.Count == 0) throw Refused("a load set with no loads");
        var field = Model.Section(LoadsSection).Items is { Count: > LoadSetList } items && items[LoadSetList].Kind is Kind.List or Kind.ListNoFlag
            ? items[LoadSetList] : throw NoTemplate("the shell uniform load set list");
        var sets = field.Items ??= [];
        if (sets.Any(x => x.Field("Name")?.Text == name)) throw Refused($"a second load set named {name}");
        var set = Blank("ShellUniformLoadSet", 1);
        SetText(set.Field("Guid")!, Guid.NewGuid().ToString("D"));
        set.Items![1].Number = 1;
        SetText(set.Field("Name")!, name);
        FillLoadSet(set, loads);
        sets.Add(set);
        Changed();
    }

    /// <summary>Other loads in a uniform load set the file has: its own record, in its place, so the areas that take it keep it.</summary>
    public void ChangeUniformLoadSet(string name, IReadOnlyList<(string Pattern, double Value)> loads)
    {
        if (loads.Count == 0) throw Refused("a load set with no loads");
        var sets = Model.Section(LoadsSection).Items is { Count: > LoadSetList } items ? items[LoadSetList].Items : null;
        var set = sets?.FirstOrDefault(x => name.Equals(x.Field("Name")?.Text, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException($"The model has no load set {name}.");
        if (!Is(set, "ShellUniformLoadSet", 1)) throw Refused($"load set {name} of format {set.Format}; ETABS's save has format 1"); // ETABS itself
        FillLoadSet(set, loads);
        Changed();
    }

    void FillLoadSet(Value set, IReadOnlyList<(string Pattern, double Value)> loads)
    {
        set.Field("NLoads")!.Number = loads.Count;
        set.Items![4].Items = loads.Select(l =>
        {
            var load = Blank("ShellUniformLoadSetLoad", 1);
            load.Field("LoadPattern")!.Number = PatternIndex(l.Pattern);
            SetDouble(load.Field("Value")!, l.Value);
            return load;
        }).ToList();
    }

    const int LoadSetList = 1;

    /// <summary>Gives an area a uniform load set (131 of series 3: slab 1 to SET1), the set's place in the list; "" takes
    /// it off (0, as every area without a set holds).</summary>
    public void SetAreaLoadSet(string area, string set)
    {
        var record = FindArea(area);
        var index = set.Length == 0 ? 0 : Model.Section(LoadsSection).Items![LoadSetList].Items?.FindIndex(x => x.Field("Name")?.Text == set) + 1 ?? 0;
        if (index <= 0 && set.Length > 0) throw new InvalidDataException($"The model has no load set {set}.");
        record.Field("LoadSet")!.Number = index;
        Changed();
    }

    /// <summary>Sets a frame's cardinal point with no offsets and the stiffness transformed (135 of series 3: beam 31 to
    /// 8, top centre): the point, the flag beside it and an offset record naming the frame.</summary>
    public void SetCardinalPoint(string frame, int point)
    {
        if (point is < 1 or > 11) throw Refused($"cardinal point {point}");
        var frames = List(ObjectsSection, FrameList, "frames");
        var record = Find(frames, FName, frame, "frame", "Frame", 17);
        var f = record.Items!;
        if (f[FOffset].Class is not null) throw Refused($"frame {frame}, which has an insertion offset already");
        record.Field("CardinalPoint")!.Number = point;
        f[FCardinalFlag].Number = 1;
        var offset = Blank("FrameOffset", 1);
        offset.Items![0].Number = 1;
        offset.Items[1].Number = frames.IndexOf(record) + 1;
        offset.Items[2].Items = [new Value { Kind = Kind.Int32, Number = 2 }, new Value { Kind = Kind.Int32 }, new Value { Kind = Kind.Int32 }];
        offset.Items[8].Number = -1;
        f[FOffset] = Named(offset, f[FOffset].Name);
        Changed();
    }

    const int FCardinalFlag = 61;

    /// <summary>Gives a new beam the cardinal point of a beam drawn in ETABS's window: the point alone, with no offset
    /// record and the stiffness flag left at 0, as the beams ETABS 23.2 drew on Ahmed's run copy hold CARDINALPT 8 (B608,
    /// B611, B613) with no TRANSFORMSTIFF and no OFFSETSYS line.</summary>
    public void SetDrawnCardinalPoint(string frame, int point)
    {
        if (point is < 1 or > 11) throw Refused($"cardinal point {point}");
        var record = Find(List(ObjectsSection, FrameList, "frames"), FName, frame, "frame", "Frame", FrameFormat);
        // SAFE 20.1's frame (format 14) holds the same fields eight places earlier: they are found by name, and the flag
        // is the byte after the cardinal point in both (SAFE every-command test, Ehab 2026-12-07).
        var cardinal = record.Field("CardinalPoint")!;
        if (record.Field("Offset")!.Class is not null || record.Items![record.Items.IndexOf(cardinal) + 1].Number != 0) throw Refused($"frame {frame}, copied with an insertion offset");
        cardinal.Number = point;
        Changed();
    }

    /// <summary>Changes the cardinal point of a frame that holds one already: the same field, with the frame's offset record
    /// and stiffness flag left as they are.</summary>
    public void ChangeCardinalPoint(string frame, int point)
    {
        if (point is < 1 or > 11) throw Refused($"cardinal point {point}");
        Find(List(ObjectsSection, FrameList, "frames"), FName, frame, "frame", "Frame", FrameFormat).Field("CardinalPoint")!.Number = point;
        Changed();
    }

    /// <summary>A frame's cardinal point as the file holds it.</summary>
    public int CardinalPointOf(string frame)
        => (int)Find(List(ObjectsSection, FrameList, "frames"), FName, frame, "frame", "Frame", FrameFormat).Field("CardinalPoint")!.Number;


    List<Value> PropertyList(string list, string what) => Model.Section(PropertiesSection).Field(list)?.Items ?? throw NoTemplate(what);

    Value CopyNamed(List<Value> list, string name, string like, string what, string cls, int format)
    {
        if (list.Any(p => p.Field("Name")?.Text == name)) throw Refused($"a second {what} named {name}");
        var sibling = list.FirstOrDefault(p => p.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no {what} {like}.");
        if (!Is(sibling, cls, format)) throw Refused($"a {what} like {like}, which is not of the proven format {cls}@{format}");
        var copy = Fresh(sibling);
        SetText(copy.Field("Name")!, name);
        return copy;
    }

    /// <summary>Adds a tendon section as a copy of another with its own area (156 of series 3: TEN1, 100 mm2). The program
    /// gives it a colour of its own; the writer gives grey.</summary>
    public void AddTendonProperty(string name, string like, double area, string? material = null, string? notes = null)
    {
        if (area <= 0) throw Refused($"a tendon area of {N(area)}");
        var list = PropertyList("Tendons", "the tendon section list");
        var copy = CopyNamed(list, name, like, "tendon section", "TendonProp", 1);
        SetDouble(copy.Field("Area")!, area);
        // Another tendon material: the section's material is the material's place in the list (156: 4 = A416Gr270).
        if (material is not null)
        {
            var (number, type) = MaterialOf(material);
            if (type != TendonType) throw Refused($"tendon section {name} in {material}, which is not a tendon material");
            copy.Field("Material")!.Number = number;
        }
        // SAFE 20.1 gave its own CPM-T1 yellow, as its Tendon1 (tendon-prop.FDB, Ehab 2026-12-14); ETABS a colour of its own.
        copy.Field("Color")!.Number = IsSafe20 ? Safe20TendonColour : NewColour;
        // Notes as ETABS 23.2 kept them in L05 of batch L (CPM-TEN2 "cpm").
        SetText(copy.Field("Notes")!, notes ?? "");
        list.Add(copy);
        Changed();
    }

    /// <summary>Changes a tendon section's strand area, material and notes: the numbers AddTendonProperty sets.</summary>
    public void SetTendonProperty(string name, double area, string material, string? notes)
    {
        if (area <= 0) throw Refused($"a tendon area of {N(area)}");
        var tendon = PropertyList("Tendons", "the tendon section list").FirstOrDefault(x => Is(x, "TendonProp", 1) && x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The file has no tendon section {name}.");
        var (number, type) = MaterialOf(material);
        if (type != TendonType) throw Refused($"tendon section {name} in {material}, which is not a tendon material");
        SetDouble(tendon.Field("Area")!, area);
        tendon.Field("Material")!.Number = number;
        SetText(tendon.Field("Notes")!, notes ?? "");
        Changed();
    }

    /// <summary>Adds a link with U1 only, linear (157 of series 3: LIN1, stiffness 1000 kN/m and damping 5) or a gap
    /// (158: GAP1, effective stiffness 2000, stiffness 3000, opening 10 mm), as a copy of a U1-only link of the program's.</summary>
    public void AddLink(string name, string like, bool gap, double effectiveStiffness, double second, double opening)
    {
        var list = PropertyList("Links", "the link property list");
        var copy = CopyNamed(list, name, like, "link property", "LinkProperty", 8);
        var f = copy.Items!;
        if (f[3].Number != 1) throw Refused($"a link like {like}, which is not linear");
        foreach (var k in new[] { 9, 11, 13, 14, 15 }) SetDouble(f[k].Items![0], 0);
        if (gap)
        {
            f[3].Number = 3;
            SetDouble(f[9].Items![0], effectiveStiffness);
            SetDouble(f[11].Items![0], second);
            SetDouble(f[15].Items![0], opening);
            f[18].Items![0].Number = 1;
        }
        else
        {
            SetDouble(f[13].Items![0], effectiveStiffness);
            SetDouble(f[14].Items![0], second);
        }
        f[LinkColour].Number = NewColour;
        list.Add(copy);
        Changed();
    }

    const int LinkColour = 30;

    const int JSpring = 13;

    /// <summary>Gives a joint a point spring property the file has, or takes it off with null (as edits2/28: only field
    /// 13 changes on the joint).</summary>
    public void SetJointSpring(string joint, string? spring)
    {
        var record = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8);
        long place = 0;
        if (spring is not null)
        {
            var list = Model.Section(PropertiesSection).Field("PointSprings")?.Items ?? throw new InvalidDataException("The model has no point springs.");
            place = list.FindIndex(p => p.Field("Name")?.Text == spring) + 1;
            if (place == 0) throw new InvalidDataException($"The model has no point spring {spring}.");
        }
        var f = record.Items![JSpring];
        // Only the slot's low four bytes are the place; the high four keep what the program had there (5 on the run
        // copy's ROOF-TOC joints 41, 396 and 399 with no spring, 2026-12-06).
        if (f.Kind == Kind.Double)
        {
            var bytes = f.Bytes.Length == 8 ? (byte[])f.Bytes.Clone() : new byte[8];
            BitConverter.GetBytes((int)place).CopyTo(bytes, 0);
            f.Bytes = bytes;
        }
        else f.Number = place;
        Changed();
    }

    /// <summary>Adds a point spring with six uncoupled stiffnesses as a copy of one kept inline (159 of series 3: PSP1 with
    /// 100, 200, 300 kN/m in U1-U3). The 21 terms are the upper triangle by rows, so the six sit at 0, 2, 5, 9, 14, 20.</summary>
    public void AddPointSpring(string name, string like, IReadOnlyList<double> stiffness)
    {
        if (stiffness.Count != 6) throw Refused($"{stiffness.Count} spring stiffnesses; give six");
        var field = Model.Section(PropertiesSection).Field("PointSprings") ?? throw NoTemplate("the point spring list");
        if (IsSafe20) { AddSafe20PointSpring(field, name, stiffness); return; }
        if (field.Items is null or { Count: 0 }) { AddFirstPointSpring(field, name, stiffness); return; }
        var list = field.Items;
        if (list.Any(p => p.Field("Name")?.Text == name)) throw Refused($"a second point spring named {name}");
        var sibling = like == "first" ? list.Find(p => Stiffness(p)?.Items is { Count: 21 }) ?? list.FirstOrDefault() : list.FirstOrDefault(p => p.Field("Name")?.Text == like);
        if (sibling is null || !Is(sibling, "PointSpringProperty", 5) || Stiffness(sibling)?.Items is not { Count: 21 }) throw Refused($"a point spring like {like}, which is not one kept inline");
        var copy = Fresh(sibling);
        SetText(copy.Field("Name")!, name);
        var terms = Stiffness(copy)!.Items!;
        foreach (var t in terms) SetDouble(t, 0);
        int[] diagonal = [0, 2, 5, 9, 14, 20];
        for (var k = 0; k < 6; k++) SetDouble(terms[diagonal[k]], stiffness[k]);
        // The one copied may be made of a soil profile and a footing (EdbSoil).
        foreach (var (part, at) in new[] { ("Option", 1), ("Soil", 0), ("Footing", 0) }) copy.Items![7].Field(part)!.Number = at;
        copy.Field("Color")!.Number = -1; // what the program kept for PSP1
        list.Add(copy);
        Changed();
    }

    /// <summary>The model's first point spring, as ETABS 23.2 saved N05 of the run copy (pc-captures/edb-named-sets,
    /// 2026-12-05: CPM-PS, user stiffness 1000, 1000, 50000, no rotations, linear): the spring's numbers inline (no links),
    /// colour 65280, and the values ETABS gave the rest.</summary>
    void AddFirstPointSpring(Value field, string name, IReadOnlyList<double> stiffness)
    {
        static Value D(double x, string? name = null) => new() { Kind = Kind.Double, Name = name, Bytes = BitConverter.GetBytes(x) };
        static Value I(long n, string? name = null) => new() { Kind = Kind.Int32, Name = name, Number = n };
        static Value B(long n) => new() { Kind = Kind.Byte, Number = n };
        var terms = Enumerable.Range(0, 21).Select(_ => D(0)).ToList();
        int[] diagonal = [0, 2, 5, 9, 14, 20];
        for (var k = 0; k < 6; k++) terms[diagonal[k]] = D(stiffness[k]);
        var nameValue = new Value { Kind = Kind.Text, Name = "Name" }; SetText(nameValue, name);
        var guid = new Value { Kind = Kind.Text, Name = "Guid" }; SetText(guid, Guid.NewGuid().ToString("D"));
        var colour = new Value { Kind = Kind.Int32, Name = "Color", Number = 65280 };
        var record = new Value
        {
            Kind = Kind.Record, Class = "PointSpringProperty", Format = 5, Items =
            [
                nameValue, guid, B(0), colour, B(0), B(1),
                new Value { Kind = Kind.Present },
                new Value { Kind = Kind.Otherwise, Items = [new Value { Kind = Kind.List, Name = "Stiffness", Items = terms }, I(1), I(1, "Option"), I(0, "Soil"), I(0, "Footing"), D(0.1, "Period"), I(0), D(1), D(1), D(1), D(1), I(0)] },
                I(1),
            ],
        };
        field.Items ??= [];
        field.Items.Add(Model.IsOlderEtabs ? Fitted(record) : record);
        Changed();
    }

    /// <summary>A point spring as SAFE 20.1 saves one made with Define > Point Springs (Ehab 2026-12-06, CPM-PS1 and
    /// CPM-PS2 of its own saves): format 4, the numbers inline with no links, and the values SAFE 20.1 gave the rest.
    /// Format 5 of ETABS 23.2 closes SAFE 20.1.</summary>
    void AddSafe20PointSpring(Value field, string name, IReadOnlyList<double> stiffness)
    {
        var list = field.Items ??= [];
        if (list.Any(p => p.Field("Name")?.Text == name)) throw Refused($"a second point spring named {name}");
        static Value D(double x, string? name = null) => new() { Kind = Kind.Double, Name = name, Bytes = BitConverter.GetBytes(x) };
        static Value I(long n, string? name = null) => new() { Kind = Kind.Int32, Name = name, Number = n };
        static Value B(long n) => new() { Kind = Kind.Byte, Number = n };
        var terms = Enumerable.Range(0, 21).Select(_ => D(0)).ToList();
        int[] diagonal = [0, 2, 5, 9, 14, 20];
        for (var k = 0; k < 6; k++) terms[diagonal[k]] = D(stiffness[k]);
        var nameValue = new Value { Kind = Kind.Text, Name = "Name" }; SetText(nameValue, name);
        var guid = new Value { Kind = Kind.Text, Name = "Guid" }; SetText(guid, Guid.NewGuid().ToString("D"));
        list.Add(new Value
        {
            Kind = Kind.Record, Class = "PointSpringProperty", Format = 4, Items =
            [
                nameValue, guid, B(0), new Value { Kind = Kind.Int32, Name = "Color", Number = Safe20SpringColour }, B(0), B(1),
                new Value { Kind = Kind.Present, Name = "Links" },
                new Value { Kind = Kind.Otherwise, Items = [new Value { Kind = Kind.List, Name = "Stiffness", Items = terms }, I(0), I(1, "Option"), I(0, "Soil"), I(0, "Footing"), D(0.1, "Period"), I(0), D(1), D(1), D(1), D(1), I(0)] },
            ],
        });
        Changed();
    }

    /// <summary>The colour SAFE 20.1 gave the first spring defined in a model (CPM-PS1, 2026-12-06).</summary>
    const long Safe20SpringColour = 16776960;

    /// <summary>The colour SAFE 20.1 gave a tendon section it made itself (CPM-T1, tendon-prop.FDB, Ehab 2026-12-14).</summary>
    const long Safe20TendonColour = 16776960;

    /// <summary>A SAFE 20.1 file (file format 19.16), whose definitions SAFE 20.1 writes in older formats than ETABS 23.2.</summary>
    internal bool IsSafe20 => SafeVersions.Is20(Model.File.Program, Model.Version);
    /// <summary>Whether the file is SAFE's own .FDB, any version.</summary>
    internal bool IsSafeFile => Model.File.Program.StartsWith("SAFE", StringComparison.Ordinal);

    static Value? Stiffness(Value spring) => spring.Items?.ElementAtOrDefault(7)?.Items?.FirstOrDefault(i => i.Name == "Stiffness");

    /// <summary>Adds an area spring with user stiffnesses per unit area and no nonlinearity (160 of series 3: ASP1 with
    /// U3 15000 kN/m/m2, the first area spring of the model), with the values the program gave the rest.</summary>
    public void AddAreaSpring(string name, double u1, double u2, double u3)
    {
        var field = Model.Section(PropertiesSection).Field("AreaSprings") ?? throw NoTemplate("the area spring list");
        var list = field.Items ??= [];
        if (list.Any(p => p.Field("Name")?.Text == name)) throw Refused($"a second area spring named {name}");
        if (IsSafe20)
        {
            // SAFE 20.1's own CPM-AS1 (U3 100, 2026-12-06): format 6, SAFE's red, and the values it gave the rest. Its
            // field 15 held U3 again (100) in that one save; the stiffness is taken there too until a second save says.
            var s20 = Blank("AreaSpringProperty", 6);
            var g = s20.Items!;
            SetText(g[0], name);
            SetText(g[1], Guid.NewGuid().ToString("D"));
            g[3].Number = 255;
            g[5].Number = 1;
            SetDouble(g[7], u1); SetDouble(g[8], u2); SetDouble(g[9], u3);
            g[10].Number = 1; g[17].Number = 2;
            SetDoubles(g, (13, 0.4), (14, 0.1), (15, u3), (18, 1), (19, 1), (20, 1), (21, 1));
            list.Add(s20);
            Changed();
            return;
        }
        var spring = Blank("AreaSpringProperty", 7);
        var f = spring.Items!;
        SetText(f[0], name);
        SetText(f[1], Guid.NewGuid().ToString("D"));
        f[3].Number = NewColour;
        f[5].Number = 1;
        SetDouble(f[7], u1); SetDouble(f[8], u2); SetDouble(f[9], u3);
        f[10].Number = 1; f[11].Number = 1;
        SetDoubles(f, (13, 0.4), (14, 0.1), (15, 1), (16, 1), (17, 1), (18, 1));
        list.Add(spring);
        Changed();
    }



    /// <summary>Gives an area another slab or wall property, by name: the two fields the program changed (20 of series 2).</summary>
    public void SetAreaProperty(string area, string property)
    {
        var record = FindArea(area);
        if (IsNoSectionFloor(property)) { TurnToNoSection(record); return; }
        var index = ShellPropertyIndex(property);
        if ((IsEtabsFile || IsSafeFile) && record.Items![SBayList].Number == NullAreaBayKind) { TurnToSection(record, index); return; }
        record.Items![SProperty].Number = index;
        // SAFE 20.1 changes the one field (its own save 10 of 2026-12-06: Section 5 to 6, field 29 left at 5).
        if (record.Format != Safe20Shell) record.Items[SProperty2].Number = index;
        Changed();
    }

    // SAFE 20.1's objects (file format 19.16, Ehab 2026-12-06): an area is a Shell of format 28 with its uniform loads one
    // field earlier than ETABS 23.2's format 30 (78, its own save 06), a frame a Frame of format 14 with its line loads at
    // 137 (its own save 07); the section fields are where ETABS keeps them (27 and 21, saves 10 and 11).
    /// <summary>The format of the file's frames: 14 in SAFE 20.1 and in some SAFE 20.3 models, 15 in others, with the same fields (2026-12-30).</summary>
    int Safe20Frame => safe20Frame ??= IsSafe20 && List(ObjectsSection, FrameList, "frames").FirstOrDefault(f => f.Class == "Frame") is { Format: 15 } ? 15 : 14;
    int? safe20Frame;
    const int Safe20Shell = 28, Safe20FramePointLoads = 137, Safe20FrameLoads = 138;
    // SAFE 20.1's frame keeps its point loads (137) and line loads (138) right after its hinge, then a byte (Frame.19.16@14:
    // its own save of a point load on a beam, safe20-edits3/11, Ehab 2026-12-06).
    int PointLoadsAt(Value frame) => Is(frame, "Frame", Safe20Frame) ? Safe20FramePointLoads : FPointLoads;
    int[] LoadListsAt(Value frame) => Is(frame, "Frame", Safe20Frame) ? [Safe20FramePointLoads, Safe20FrameLoads] : [FPointLoads, FLoads, FLoads2];

    /// <summary>What SAFE 20.1 gave a slab it drew itself where ETABS 23.2's new floor differs (SAFE 20.1's own save 03,
    /// Ehab 2026-12-06): field 13 0, the property kept twice (27 and 29), the mesh's 1 x 1 (46, 47), the legs' 2, fields
    /// 116 and 118 at 0 and 125 at 1, and each corner's first flag 1 (a joint with an area on it).</summary>
    static void Safe20NewFloor(Value shell, int propertyIndex, List<Value> corners, double meshSize)
    {
        var f = shell.Items!;
        f[SNewAreaFlag].Number = 0;
        f[SProperty2].Number = propertyIndex;
        f[46].Number = 1; f[47].Number = 1;
        // The auto mesh settings SAFE 20.1 gave both new slabs, whatever the slab copied held (saves 03 and 18): 0, 0 and
        // the maximum size its frames' auto mesh holds (48 in the inch model, both).
        f[43].Number = 0; f[44].Number = 0;
        if (meshSize > 0) SetDouble(f[45], meshSize);
        // By its record, not its name: SAFE 20.1's layout calls it Legs, SAFE 20.3's WallReinforcement (2026-12-30).
        if (f.FirstOrDefault(v => v.Class == "S_WallHingeReinforcement")?.Items is { Count: > 3 } legs) legs[3].Number = 2;
        f[116].Number = 0;
        SetDouble(f[118], 0);
        f[125].Number = 1;
        foreach (var c in corners)
            if (c.Items![20].Items is { Count: > 0 } flags) flags[0].Number = 1;
    }

    /// <summary>The maximum mesh size a SAFE 20.1 model's frames keep in their auto mesh record (field 6), or 0.</summary>
    double Safe20MeshSize()
    {
        foreach (var frame in List(ObjectsSection, FrameList, "frames"))
            if (frame.Field("AutoMesh") is { Class: "S_FrameAutoMesh" } mesh && mesh.Items is { Count: > 6 } m && m[6].Kind == Kind.Double && m[6].Double > 0)
                return m[6].Double;
        return 0;
    }

    /// <summary>The formats of the model's frames and groups: ETABS 23.2's 17 and 7, or 14 and 5 in a SAFE 20.1 file.</summary>
    int FrameFormat => IsSafe20 ? Safe20Frame : 17;
    int GroupFormat => IsSafe20 ? 5 : 7;

    /// <summary>The format of the model's areas: ETABS 23.2's 30, or 28 in a SAFE 20.1 file.</summary>
    int ShellFormat => IsSafe20 ? Safe20Shell : 30;

    /// <summary>A field of an area by ETABS 23.2's place in format 30: SAFE 20.1's format 28 has no byte between the hinge
    /// records, so its fields from the load set on are one place earlier (its uniform loads at 78, save 06).</summary>
    static int ShellField(Value shell, int etabs) => shell.Format == Safe20Shell && etabs >= 74 ? etabs - 1 : etabs;

    /// <summary>An area by name: a Shell of ETABS 23.2's format 30, or of format 28 in a SAFE 20.1 file.</summary>
    Value FindArea(string area) => Find(List(ObjectsSection, ShellList, "areas"), SName, area, "area", "Shell", IsSafe20 ? Safe20Shell : 30);

    /// <summary>A frame by name: a Frame of ETABS 23.2's format 17, or of format 14 in a SAFE 20.1 file.</summary>
    Value FindFrame(string frame) => Find(List(ObjectsSection, FrameList, "frames"), FName, frame, "frame", "Frame", IsSafe20 ? Safe20Frame : 17);

    /// <summary>Adds a linear static load case of load patterns with scale factors, as the program did for LC1 = Dead +
    /// 0.5 Live (21 of series 2), copied from a linear static case the model has.</summary>
    public void AddLinearStaticCase(string name, IReadOnlyList<(string Pattern, double Scale)> loads)
    {
        if (loads.Count == 0) throw Refused("a load case with no loads");
        var cases = List(LoadsSection, LoadCaseList, "load cases");
        Unique(cases, 0, name, "load case");
        var template = cases.LastOrDefault(c => Is(c, "LoadCase", 13) && c.Field("Type")!.Number == 1 && c.Items![18].Items is [{ Class: "LoadAssignment", Format: 2 }])
            ?? throw NoTemplate("a linear static load case with one load");
        var loadCase = Fresh(template);
        var c = loadCase.Items!;
        SetText(c[0], name);
        SetText(c[4], "");
        c[7].Number = 0;
        c[8].Number = -1;
        c.Find(v => v.Name == "NLoads")!.Number = loads.Count;
        var one = c[18].Items![0];
        c[18].Items = loads.Select(l =>
        {
            var load = one.Clone();
            load.Field("LoadType")!.Number = 1;
            load.Field("LoadName")!.Number = PatternIndex(l.Pattern);
            SetDouble(load.Items![18], l.Scale);
            return load;
        }).ToList();
        if (c[46].Field("CaseKind") is { } kind) kind.Number = 0;
        loadCase.Field("RunState")!.Number = 0;
        c[53].Number = 0;
        c[54].Number = 0;
        loadCase.Field("CaseIndex")!.Number = cases.Count;
        cases.Add(loadCase);
        Changed();
    }

    /// <summary>Makes the mass source take load patterns too, with their scale factors (23 of series 2: Live times 0.25
    /// added to a mass source of elements and added mass only).</summary>
    public void SetMassSourceLoads(IReadOnlyList<(string Pattern, double Scale)> loads)
    {
        var sources = Model.Section(1).All("S_MassSource").ToList();
        if (sources.Count != 1 || sources[0].Format != 4) throw Refused($"a model with {sources.Count} mass sources; the series had one of format 4");
        var f = sources[0].Items!;
        if (f[4].Number != 0 || f[6].Items?.Count > 0) throw Refused("a mass source that takes load patterns already; the series added them to one that took none");
        if (loads.Count == 0) throw Refused("a mass source with no load patterns");
        SetMassSource(null, null, loads, null, null, null);
    }

    /// <summary>Sets the one mass source's switches and its load patterns, each switch left as it is when null (every-button
    /// test on Ahmed's run copy, 2026-12-05: elements and a quarter of Live in place of its own patterns). The fields are the
    /// reader's (EdbModel.MassSource): 2 elements, 3 added mass, 4 loads, 5 the count, 6 the patterns by their places from 1,
    /// 7 the factors, 8 lateral, 9 vertical, 10 lumped at stories; series 2's 23 set 4 to 7 the same way.</summary>
    public void SetMassSource(bool? elements, bool? addedMass, IReadOnlyList<(string Pattern, double Scale)> loads, bool? lateral, bool? vertical, bool? lumped, string? name = null)
    {
        var sources = Model.Section(1).All("S_MassSource").ToList();
        if (sources.Count != 1 || sources[0].Format != 4) throw Refused($"a model with {sources.Count} mass sources; the series had one of format 4");
        var f = sources[0].Items!;
        if (name is { Length: > 0 }) SetText(sources[0].Field("Name")!, name);
        foreach (var (at, on) in new[] { (2, elements), (3, addedMass), (8, lateral), (9, vertical), (10, lumped) })
            if (on is { } yes) f[at].Number = yes ? 1 : 0;
        f[4].Number = loads.Count > 0 ? 1 : 0;
        f[5].Number = loads.Count;
        f[6].Items = loads.Count == 0 ? null : loads.Select(l => new Value { Kind = Kind.Int32, Number = PatternIndex(l.Pattern) }).ToList();
        f[7].Items = loads.Count == 0 ? null : loads.Select(l => DoubleValue(l.Scale)).ToList();
        Changed();
    }

    /// <summary>Adds a group of joints and frames, as the program did for G1 with beam 31 and joint 28 (25 of series 2):
    /// a copy of the group of everything with its own name, the program's colour for it, the joints and frames by
    /// their places in the lists, and no design group.</summary>
    public void AddGroup(string name, IReadOnlyList<string> joints, IReadOnlyList<string> frames) => AddGroup(name, joints, frames, [], true, true);

    /// <summary>The same with areas, and with the steel and concrete design group flags as the Engine has them (-1 is
    /// yes, as G1 of series 2 had them; 0 no, the text file then has no STEELDESIGN or CONCRETEDESIGN line).</summary>
    public void AddGroup(string name, IReadOnlyList<string> joints, IReadOnlyList<string> frames, IReadOnlyList<string> areas, bool steelDesign, bool concreteDesign, bool compositeDesign = false)
    {
        var groups = List(GroupsSection, 0, "groups");
        if (groups.Any(g => g.Field("Name")?.Text == name)) throw Refused($"a second group named {name}");
        var all = groups.FirstOrDefault(g => Is(g, "Group", GroupFormat) && g.Field("IsAll")!.Number == 1) ?? throw NoTemplate($"the group of everything, of format {GroupFormat}");
        var jointList = List(ObjectsSection, JointList, "joints");
        var frameList = List(ObjectsSection, FrameList, "frames");
        var group = Fresh(all);
        var f = group.Items!;
        SetText(group.Field("Name")!, name);
        group.Field("IsAll")!.Number = 0;
        group.Field("Color")!.Number = 16776960; // the program's colour for G1 (series 2, 25)
        group.Field("SteelDesign")!.Number = steelDesign ? -1 : 0;
        group.Field("ConcreteDesign")!.Number = concreteDesign ? -1 : 0;
        if (compositeDesign) group.Field("CompositeDesign")!.Number = 1; // CG-composite and CG-form of 2026-12-31
        group.Field("NPoints")!.Number = joints.Count;
        f[f.IndexOf(group.Field("NPoints")!) + 1].Items = joints.Count == 0 ? null : joints.Select(j => new Value { Kind = Kind.Int32, Number = jointList.IndexOf(Find(jointList, JName, j, "joint", "Joint", 8)) + 1 }).ToList();
        group.Field("NLines")!.Number = frames.Count;
        f[f.IndexOf(group.Field("NLines")!) + 1].Items = frames.Count == 0 ? null : frames.Select(n => new Value { Kind = Kind.Int32, Number = frameList.IndexOf(Find(frameList, FName, n, "frame", "Frame", FrameFormat)) + 1 }).ToList();
        var shellList = List(ObjectsSection, ShellList, "areas");
        group.Field("NAreas")!.Number = areas.Count;
        f[f.IndexOf(group.Field("NAreas")!) + 1].Items = areas.Count == 0 ? null : areas.Select(n => new Value { Kind = Kind.Int32, Number = shellList.IndexOf(Find(shellList, SName, n, "area", "Shell", ShellFormat)) + 1 }).ToList();
        groups.Add(group);
        if (group.Format == 5 && IsSafe20)
        {
            // SAFE 20.1's own group (CPM-G1, save 15): its default colour 255, and field 45 of every group the number of
            // groups (2 to 3 in that save).
            group.Field("Color")!.Number = 255;
            foreach (var g in groups.Where(g => Is(g, "Group", 5) && g.Items!.Count > 45)) g.Items![45].Number = groups.Count;
        }
        Changed();
    }

    /// <summary>Puts joints, frames and areas into a group the file has: each list's count and its places in the object
    /// lists, kept in order as the program keeps them (the run copy's groups list their members by rising place).</summary>
    public void AddToGroup(string name, IReadOnlyList<string> joints, IReadOnlyList<string> frames, IReadOnlyList<string> areas)
    {
        var groups = List(GroupsSection, 0, "groups");
        var group = groups.FirstOrDefault(g => g.Class == "Group" && g.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no group {name}.");
        if (group.Field("IsAll")?.Number == 1) throw Refused("a member added to the group of everything");
        var f = group.Items!;
        void Put(string count, List<Value> objects, int nameField, string what, string cls, int format, IReadOnlyList<string> add)
        {
            if (add.Count == 0) return;
            var n = group.Field(count) ?? throw NoTemplate($"a group's {what} count");
            var list = f[f.IndexOf(n) + 1];
            var have = (list.Items ?? []).Select(v => v.Number).ToHashSet();
            foreach (var a in add) have.Add(objects.IndexOf(Find(objects, nameField, a, what, cls, format)) + 1);
            list.Items = have.Order().Select(v => new Value { Kind = Kind.Int32, Number = v }).ToList();
            n.Number = list.Items.Count;
        }
        Put("NPoints", List(ObjectsSection, JointList, "joints"), JName, "joint", "Joint", 8, joints);
        Put("NLines", List(ObjectsSection, FrameList, "frames"), FName, "frame", "Frame", FrameFormat, frames);
        Put("NAreas", List(ObjectsSection, ShellList, "areas"), SName, "area", "Shell", ShellFormat, areas);
        Changed();
    }

    /// <summary>Takes joints, frames and areas out of a group, the objects kept: the group's count and list of each kind
    /// lose them, the list as AddToGroup keeps it (places from 1, in order; 0.4.113 run bug 13, Ehab 2026-12-07).</summary>
    public void RemoveFromGroup(string name, IReadOnlyList<string> joints, IReadOnlyList<string> frames, IReadOnlyList<string> areas)
    {
        var groups = List(GroupsSection, 0, "groups");
        var group = groups.FirstOrDefault(g => g.Class == "Group" && g.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no group {name}.");
        if (group.Field("IsAll")?.Number == 1) throw Refused("a member taken out of the group of everything");
        var f = group.Items!;
        void Take(string count, List<Value> objects, int nameField, string what, string cls, int format, IReadOnlyList<string> gone)
        {
            if (gone.Count == 0) return;
            var n = group.Field(count) ?? throw NoTemplate($"a group's {what} count");
            var list = f[f.IndexOf(n) + 1];
            var have = (list.Items ?? []).Select(v => v.Number).ToHashSet();
            foreach (var g in gone) have.Remove(objects.IndexOf(Find(objects, nameField, g, what, cls, format)) + 1);
            list.Items = have.Count == 0 ? null : have.Order().Select(v => new Value { Kind = Kind.Int32, Number = v }).ToList();
            n.Number = have.Count;
        }
        Take("NPoints", List(ObjectsSection, JointList, "joints"), JName, "joint", "Joint", 8, joints);
        Take("NLines", List(ObjectsSection, FrameList, "frames"), FName, "frame", "Frame", FrameFormat, frames);
        Take("NAreas", List(ObjectsSection, ShellList, "areas"), SName, "area", "Shell", ShellFormat, areas);
        Changed();
    }

    /// <summary>Adds a linear additive combination of load cases with scale factors, as the program did for COMB1 = 1.2
    /// Dead + 1.6 Live (22 of series 2). Only the first combination of a model is proven: the record's other values
    /// are the ones the program wrote for it.</summary>
    public void AddCombination(string name, IReadOnlyList<(string Case, double Scale)> cases)
    {
        var loadCases = List(LoadsSection, LoadCaseList, "load cases");
        var items = Model.Section(LoadsSection).Items!;
        if (items.Count <= ComboList || items[ComboList].Kind is not (Kind.List or Kind.ListNoFlag)) throw NoTemplate("the list of combinations");
        if (items[ComboList].Items?.Any(c => c.Items?[0].Text == name) == true) throw new InvalidDataException($"The model has a combination {name} already.");
        if (cases.Count == 0) throw Refused("a combination of nothing");
        // SAFE 20.1 (file format 19.16) keeps combinations of format 8, and closes on a file holding format 10 (Ehab
        // 2026-12-06: SAFE 20.1 ended at once on opening the Engine's combination; its own save of CPM-C1 holds Combo@8).
        var safe20 = SafeVersions.Is20(Model.File.Program, Model.Version);
        // SAFE 22.7 (format 23.01) keeps format 9: every combination of Ahmed's SAFE 22.7 models and of ETABS 22.7's own saves.
        // Until 2026-12-23 a new one went in as ETABS 23.2's format 10, which SAFE 22.7 does not know.
        var combo = Blank("Combo", safe20 ? 8 : Safe227Records.Turned(Model.File.Program, Model.Version) ? 9 : 10);
        var f = combo.Items!;
        SetText(f[0], name);
        SetText(f[1], Guid.NewGuid().ToString("D"));
        f[5].Number = cases.Count;
        f[6].Items = cases.Select(c =>
        {
            var load = Blank("ComboLoad", 2);
            var index = loadCases.FindIndex(l => l.Items![0].Text == c.Case) + 1;
            load.Items![1].Number = index > 0 ? index : throw new InvalidDataException($"The model has no load case {c.Case}.");
            load.Items[2].Number = -1;
            SetDouble(load.Items[8], c.Scale);
            return load;
        }).ToList();
        // The settings SAFE 20.1 gave its own new combination (CPM-C1, 2026-12-06); ETABS 23.2's for format 10.
        var settings = safe20
            ? new[] { (42, 1), (44, 1), (47, 1), (52, 1), (54, 1), (55, 4), (56, 1), (57, -1) }
            : new[] { (36, 1), (37, 3), (42, 1), (47, 1), (49, 1), (50, 4), (51, 1), (52, -1) };
        foreach (var (i, v) in settings) f[i].Number = v;
        // After the last one in a model with combinations (Ahmed's run copy R05, 2026-12-05: BT-COMB after 497).
        if (items[ComboList].Items is { Count: > 0 } existing) existing.Add(combo); else items[ComboList].Items = [combo];
        Changed();
    }

    const int ComboList = 5;

    /// <summary>Sets an area's stiffness modifiers (f11, f22, f12, m11, m22, m12, v13, v23, mass, weight), as 27 of
    /// series 2 did on slab 1 (m11 and m22 at 0.25).</summary>
    public void SetAreaModifiers(string area, IReadOnlyList<double> modifiers)
    {
        if (modifiers.Count != 10) throw Refused($"{modifiers.Count} area modifiers; the program keeps 10");
        var record = FindArea(area);
        var field = record.Field("Modifiers") ?? throw NoTemplate("an area's modifiers in its layout");
        if (OverModifiers(field, modifiers)) { Changed(); return; }
        var modifier = Blank("ShellModifier", 1);
        SetText(modifier.Field("Guid")!, Guid.NewGuid().ToString("D"));
        modifier.Items![1].Number = 1;
        modifier.Field("Values")!.Items = modifiers.Select(DoubleValue).ToList();
        record.Items![record.Items.IndexOf(field)] = Named(modifier, field.Name);
        Changed();
    }

    /// <summary>Deletes an area as ETABS did in the series (slab 2, 31 of series 2): the area, its place in its joints'
    /// connected objects, and its floor bay. Proven only for the last area of the list, whose bay is the last floor bay,
    /// in a model whose groups list no areas.</summary>
    public void DeleteArea(string name) => DeleteAreaAnywhere(name);

    /// <summary>Adds a diaphragm, as the program did for D2 (24 of series 2): the definition after the last, and on every
    /// story one more entry in each of its per-diaphragm lists and one more story diaphragm record. The program also
    /// emptied the lists the analysis had left in the story diaphragm records.</summary>
    public void AddDiaphragm(string name, bool semiRigid)
    {
        var items = Model.Section(1).Items!;
        var list = items[DiaphragmList];
        if (list.Kind is Kind.List && list.Items is null or { Count: 0 }) { AddFirstDiaphragm(list, name, semiRigid); return; }
        if (list.Kind is not (Kind.List or Kind.ListNoFlag) || list.Items is not { Count: > 0 } diaphragms || !diaphragms.All(d => Is(d, "Diaphragm", 1)))
            throw NoTemplate("a diaphragm of format 1");
        if (diaphragms.Any(d => d.Field("Name")!.Text == name)) throw Refused($"a second diaphragm named {name}");
        var stories = Stories();
        // The base keeps the entries of a diaphragm ETABS deleted (RN3, 2026-12-23), so it may have some to spare: the new one takes the first.
        if (stories.Count > 1 && stories[^1] is { Items: { } based } && Enumerable.Range(StoryDiaphragmFirst, StoryDiaphragms - StoryDiaphragmFirst + 1).All(k => based[k].Items?.Count > diaphragms.Count))
        {
            stories = stories.SkipLast(1).ToList();
            NotProvenInEtabs($"diaphragm {name} added after one was deleted");
        }
        foreach (var story in stories)
        {
            if (!Is(story, "Story", 3)) throw Refused($"story {story.Field("Name")?.Text} of format {story.Format}; the series had format 3");
            var f = story.Items!;
            for (var k = StoryDiaphragmFirst; k <= StoryDiaphragmLast; k++)
                if (f[k].Items?.Count != diaphragms.Count) throw NoTemplate($"story {story.Field("Name")!.Text}'s list {k} with one entry per diaphragm");
            if (f[StoryDiaphragms].Items?.Count != diaphragms.Count || !f[StoryDiaphragms].Items!.All(d => Is(d, "StoryDiaphragm", 1)))
                throw NoTemplate($"story {story.Field("Name")!.Text}'s story diaphragm records");
        }
        var diaphragm = Fresh(diaphragms[^1]);
        SetText(diaphragm.Field("Name")!, name);
        diaphragm.Field("SemiRigid")!.Number = semiRigid ? 1 : 0;
        diaphragms.Add(diaphragm);
        foreach (var story in stories)
        {
            var f = story.Items!;
            for (var k = StoryDiaphragmFirst; k <= StoryDiaphragmLast; k++)
            {
                var like = f[k].Items![^1];
                var entry = new Value { Kind = like.Kind, Name = like.Name, Number = 0, Bytes = new byte[like.Bytes.Length] };
                f[k].Items!.Add(entry);
            }
            foreach (var d in f[StoryDiaphragms].Items!) { d.Items![0].Number = 0; d.Items[1].Number = 1; d.Items[2].Items = null; }
            var record = f[StoryDiaphragms].Items![^1].Clone();
            record.Items![0].Number = 0;
            record.Items[1].Number = 1;
            f[StoryDiaphragms].Items!.Add(record);
        }
        Changed();
    }

    // The first diaphragm of a model whose last one was deleted in ETABS (Z01, then Z14 of NPZ, 2026-12-31): its record, and in each story one
    // entry of 0 in each per-diaphragm list (8 and 9 whole numbers, 10 to 20 of eight bytes) and one story diaphragm record.
    void AddFirstDiaphragm(Value list, string name, bool semiRigid)
    {
        var stories = Stories();
        foreach (var story in stories)
        {
            if (!Is(story, "Story", 3)) throw Refused($"story {story.Field("Name")?.Text} of format {story.Format}; the series had format 3");
            for (var k = StoryDiaphragmFirst; k <= StoryDiaphragms; k++)
                if (story.Items![k] is not { Kind: Kind.List, Items: null or { Count: 0 } }) throw NoTemplate($"story {story.Field("Name")!.Text}'s list {k} with one entry per diaphragm");
        }
        var diaphragm = Blank("Diaphragm", 1);
        SetText(diaphragm.Field("Guid")!, Guid.NewGuid().ToString("D"));
        SetText(diaphragm.Field("Name")!, name);
        diaphragm.Field("SemiRigid")!.Number = semiRigid ? 1 : 0;
        diaphragm.Items![3].Number = 1;
        (list.Items, list.Rows) = ([diaphragm], 1);
        foreach (var story in stories)
        {
            var f = story.Items!;
            for (var k = StoryDiaphragmFirst; k <= StoryDiaphragmLast; k++)
            {
                var whole = k < StoryDiaphragmFirst + 2;
                (f[k].Items, f[k].Rows) = ([new Value { Kind = whole ? Kind.Int32 : Kind.Double, Bytes = new byte[whole ? 4 : 8] }], 1);
            }
            var record = Blank("StoryDiaphragm", 1);
            record.Items![1].Number = 1;
            (f[StoryDiaphragms].Items, f[StoryDiaphragms].Rows) = ([record], 1);
        }
        Changed();
    }

    /// <summary>Gives an area a diaphragm, by name (24 of series 2: slab 2 to D2).</summary>
    public void SetAreaDiaphragm(string area, string diaphragm)
    {
        var record = FindArea(area);
        var index = Model.Section(1).Items![DiaphragmList].Items?.FindIndex(d => d.Field("Name")?.Text == diaphragm) + 1 ?? 0;
        if (index <= 0) throw new InvalidDataException($"The model has no diaphragm {diaphragm}.");
        record.Field("Diaphragm")!.Number = index;
        Changed();
    }

    /// <summary>Adds a point force on a frame in the gravity direction at a relative distance along it, the value kept as
    /// given in the file's own units (36 of series 2: 20 kN at mid-span of beam 31 in Live, kept as -20000 N). Only one
    /// point load on a frame that had none is proven.</summary>
    public void AddFramePointLoad(string frame, string pattern, double relativeDistance, double value) => AddFramePointLoad(frame, pattern, relativeDistance, value, false, 6);

    /// <summary>Adds a point force or moment on a frame in a local direction (1, 2, 3), global Y (5) or gravity (6). ETABS
    /// 23.2 kept a point moment of 4 about global Y at 0.25 on B608 of Ahmed's run copy (T03 of the big test, 2026-12-06)
    /// as ForceOrMoment 2, Dir 5, the rest as the gravity force above.</summary>
    public void AddFramePointLoad(string frame, string pattern, double relativeDistance, double value, bool moment, long dir)
    {
        if (dir is not (>= 1 and <= 6)) throw Refused($"a frame point load in direction {dir}; local 1, 2, 3, global X, Y and gravity are known");
        if (dir == 4) NotProven($"a point load in global X on frame {frame}");
        if (relativeDistance is < 0 or > 1) throw Refused($"a point load at relative distance {relativeDistance}; it runs from 0 to 1");
        var record = FindFrame(frame);
        var loads = record.Items![PointLoadsAt(record)];
        if (loads.Kind is not (Kind.List or Kind.ListNoFlag)) throw NoTemplate("a frame's list of point loads");
        // A second one goes after the first, as a frame keeps two line loads (the run copy) and two temperatures (E2).
        if (loads.Items?.Count > 0) NotProven($"second point load on frame {frame}");
        var load = Blank("FrameConcentratedLoad", 1);
        var f = load.Items!;
        f[0].Number = 1;
        f[1].Number = 1;
        load.Field("LoadPattern")!.Number = PatternIndex(pattern);
        load.Field("ForceOrMoment")!.Number = moment ? 2 : 1;
        load.Field("Dir")!.Number = IsSafe20 && dir == 6 ? 10 : dir; // SAFE 20.1 keeps gravity on a frame as 10
        SetDouble(load.Field("RelDist")!, relativeDistance);
        SetDouble(load.Field("Value")!, value);
        SetText(load.Field("Guid")!, Guid.NewGuid().ToString("D"));
        (loads.Items ??= []).Add(load);
        Changed();
    }

    /// <summary>Adds a uniform temperature change on a frame (37 of series 2: 20 degrees on beam 31 in Dead). A frame that
    /// has one already gets a second record after it, of the same pattern too, as ETABS 23.2 keeps both (tonight's E2,
    /// 2026-12-14: B5 at Story2 with 20 in Dead, then 7 added in Dead with Add, holds two records 20 and 7; the 0.4.115
    /// every-option test refused assign_object_loads how=add "a second temperature load").</summary>
    public void AddFrameTemperatureLoad(string frame, string pattern, double temperature)
    {
        var record = FindFrame(frame);
        var loads = record.Field("TemperatureLoads") ?? throw NoTemplate("a frame's list of temperature loads");
        if (loads.Kind is not (Kind.List or Kind.ListNoFlag)) throw NoTemplate("a frame's list of temperature loads");
        var load = Blank("TemperatureLoad", 2);
        var f = load.Items!;
        f[0].Number = 1;
        load.Field("LoadPattern")!.Number = PatternIndex(pattern);
        f[4].Number = 1;
        SetDouble(load.Field("T")!, temperature);
        SetText(load.Field("Guid")!, Guid.NewGuid().ToString("D"));
        if (loads.Items is { Count: > 0 } have) have.Add(load); else loads.Items = [load];
        Changed();
    }

    /// <summary>Sets the elastic modulus of an isotropic material, in the file's own units (38 of series 2: 4000Psi to
    /// 26000 N/mm2). The program changed only the first of the three moduli and left the shear modulus as it was, so the
    /// writer does the same.</summary>
    public void SetMaterialModulus(string material, double modulus)
    {
        if (modulus <= 0) throw Refused($"an elastic modulus of {modulus}");
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var record = materials.FirstOrDefault(m => m.Field("Name")?.Text == material) ?? throw new InvalidDataException($"The model has no material {material}.");
        if (!Is(record, "MaterialProperty", 3)) throw Refused($"material {material} of format {record.Format}; the series had format 3");
        var temperatures = record.Field("Temperatures")?.Items;
        if (temperatures is not { Count: 1 } || !Is(temperatures[0], "MaterialTemperature", 4)) throw Refused($"material {material} with {temperatures?.Count ?? 0} temperatures; the series had one");
        var moduli = temperatures[0].Field("E")?.Items;
        if (moduli is not { Count: 3 } || moduli[0].Double != moduli[1].Double || moduli[1].Double != moduli[2].Double)
            throw Refused($"material {material}, which is not isotropic");
        SetDouble(moduli[0], modulus);
        Changed();
    }

    /// <summary>Deletes a joint with nothing connected to it, as the program did for joint 28 (35 of series 2, a pinned
    /// base joint with a spring, in group G1): the joint, its point bay when no other joint stands on it, and every
    /// number after them moved one down: joints in frames, areas and groups, point bays in joints, line bays and floor
    /// bays. Joints after it that carry loads or an analysis number are refused, since the series showed neither.</summary>
    public void DeleteJoint(string name)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var joint = Find(joints, JName, name, "joint", "Joint", 8);
        var number = joints.IndexOf(joint) + 1;
        if (joint.Items![JConnected].Number != 0) throw Refused($"deleting joint {name}, which has objects connected; the series deleted a joint with none");
        foreach (var later in joints.Skip(number))
        {
            if (!Is(later, "Joint", 8)) throw Refused($"joint {later.Items![JName].Text} of format {later.Format}; the series had format 8");
            if (later.Items![JForces].Items?.Count > 0) throw Refused($"deleting joint {name} before joint {later.Items[JName].Text}, which carries loads that name it by number");
            if (later.Items[JAnalysisNumber].Number != 0) throw Refused($"deleting joint {name} before joint {later.Items[JName].Text}, which has an analysis number");
        }
        var frames = List(ObjectsSection, FrameList, "frames");
        var shells = List(ObjectsSection, ShellList, "areas");
        var references = frames.Select(f => f.Items![FJoints]).Concat(shells.Select(a => a.Items![SJoints])).SelectMany(l => l.Items ?? []).Concat(StripJoints()).Concat(LinkJoints()).ToList();
        if (references.Any(r => r.Number == number)) throw new InvalidDataException($"Joint {name} has no objects connected, yet an object names it.");
        var groups = Model.Section(GroupsSection).All("Group").Where(g => g.Field("IsAll")?.Number == 0).ToList();
        foreach (var group in groups)
            if (!Is(group, "Group", 7)) throw Refused($"group {group.Field("Name")?.Text} of format {group.Format}; the series had format 7");

        var pointBays = List(BaysSection, PointNameList, "point bays");
        var bay = (int)joint.Items[JNumber].Number;
        var ownBay = !joints.Any(j => j != joint && j.Items![JNumber].Number == bay);
        var lineBays = Model.Section(BaysSection).Items!.Where(l => l.Items is not null).SelectMany(l => l.Items!).Where(b => Is(b, "LineBay", 1)).ToList();
        var areaBays = Model.Section(BaysSection).Items!.Where(l => l.Items is not null).SelectMany(l => l.Items!).Where(b => Is(b, "AreaBay", 1)).ToList();
        var bayReferences = lineBays.SelectMany(b => new[] { b.Field("PointI")!, b.Field("PointJ")! }).Concat(areaBays.SelectMany(b => b.Items![5].Items ?? [])).ToList();
        if (ownBay)
        {
            if (bayReferences.Any(r => r.Number == bay)) throw Refused($"deleting joint {name}, whose point bay a line or floor bay still uses");
            if (areaBays.Any(b => b.Field("PanelPointI")!.Number != 0 || b.Field("PanelPointJ")!.Number != 0)) throw Refused("a floor bay with panel points, which the series did not show");
        }

        TargetsLeaveJoint($"joint {name} deleted", number);
        joints.RemoveAt(number - 1);
        foreach (var r in references) if (r.Number > number) r.Number--;
        foreach (var group in groups)
        {
            var count = group.Field("NPoints")!;
            var f = group.Items!;
            var list = f[f.IndexOf(count) + 1];
            if (list.Items is null) continue;
            list.Items.RemoveAll(i => i.Number == number);
            foreach (var i in list.Items) if (i.Number > number) i.Number--;
            count.Number = list.Items.Count;
            if (list.Items.Count == 0) list.Items = null;
        }
        if (ownBay)
        {
            pointBays.RemoveAt(bay - 1);
            foreach (var j in joints) if (j.Items![JNumber].Number > bay) j.Items[JNumber].Number--;
            foreach (var r in bayReferences) if (r.Number > bay) r.Number--;
        }
        Changed();
    }

    const int JAnalysisNumber = 32;

    /// <summary>Sets a story's height, as the program did for Story2 from 3 m to 3.5 m (33 of series 2): the story and the
    /// stories above it rise by the change, with their joints, the ends of the frames and the edges of the areas on them,
    /// and a column that spans the story gets its new length. A sloping frame or a wall that spans the story is refused,
    /// since the series showed neither.</summary>
    public void SetStoryHeight(string story, double height) => MoveStories(story, height, null);

    /// <summary>SetStoryHeight's body; with <paramref name="baseDelta"/> the base itself and everything on and above it move
    /// by that much and no height changes (EdbEdits.BaseElevation.cs, W12).</summary>
    void MoveStories(string story, double height, double? baseDelta)
    {
        if (baseDelta is null && height <= 0) throw Refused($"a story height of {N(height)}");
        var stories = Stories();
        var record = stories.FirstOrDefault(s => s.Field("Name")?.Text == story) ?? throw new InvalidDataException($"The model has no story {story}.");
        var number = stories.IndexOf(record) + 1;
        if (number == stories.Count && baseDelta is null) throw Refused("the base, which has no height");
        if (!stories.All(s => Is(s, "Story", 3))) throw Refused("stories not of format 3, the one the series had");
        var delta = baseDelta ?? height - record.Field("Height")!.Double;
        var joints = List(ObjectsSection, JointList, "joints");
        foreach (var j in joints) if (!Is(j, "Joint", 8)) throw Refused($"joint {j.Items![JName].Text} of format {j.Format}");
        bool Moves(Value j) => j.Items![JStory].Number <= number;
        var z = joints.Select(j => j.Items![JZ].Double + (Moves(j) ? delta : 0)).ToList();
        double Old(int joint) => joints[joint - 1].Items![JZ].Double;

        var frames = List(ObjectsSection, FrameList, "frames");
        var shells = List(ObjectsSection, ShellList, "areas");
        var frameZ = new List<(Value Frame, List<Value> Ends)>();
        var raised = new List<Value>();
        foreach (var frame in frames)
        {
            // A SAFE file's frames (format 14 in SAFE 20.1, 16 in SAFE 22.7) and areas (28 and the like) keep the joints,
            // curve, angle, axes and length in the same leading fields as ETABS 23.2's 17 and 30 (layouts-etabs.txt,
            // layouts-safe.txt), the only fields a story height or the base elevation changes, so they move the same way
            // (the SAFE every-command test on Ehab's SAFE 20.1 save and the SAFE 22.7 project files, Ahmed 2026-12-17).
            if (!Is(frame, "Frame", 17) && !(IsSafeFile && frame.Class == "Frame" && frame.Format is >= 14 and <= 17)) throw Refused($"frame {frame.Items![FName].Text} of format {frame.Format}");
            var f = frame.Items!;
            var ends = f[FJoints].Items!.Select(e => (int)e.Number).ToList();
            var curve = f[FCurve];
            // A curved beam goes up or down whole with its story: each point of its curve by the same change (2026-12-23).
            if (ends.Count == 2 && Is(curve, "CurveData", 1) && curve.Items![0].Number != 0 && curve.Items[6].Items is { Count: > 2 } bent && z[ends[0] - 1] - Old(ends[0]) == z[ends[1] - 1] - Old(ends[1]))
            {
                if (Moves(joints[ends[0] - 1])) { raised.AddRange(bent); NotProvenInEtabs($"curved beam {f[FName].Text} moved with its story"); }
                continue;
            }
            if (ends.Count != 2 || !Is(curve, "CurveData", 1) || curve.Items![6].Items is not { Count: 2 } zs) throw Refused($"frame {f[FName].Text}, which is not a straight frame between two joints");
            if (zs[0].Double != Old(ends[0]) || zs[1].Double != Old(ends[1])) throw Refused($"frame {f[FName].Text}, whose ends are not at its joints' heights");
            var (xi, yi, xj, yj) = (joints[ends[0] - 1].Items![JX].Double, joints[ends[0] - 1].Items![JY].Double, joints[ends[1] - 1].Items![JX].Double, joints[ends[1] - 1].Items![JY].Double);
            var stretched = z[ends[1] - 1] - z[ends[0] - 1] != Old(ends[1]) - Old(ends[0]);
            if (stretched) frameZ.Add((frame, ends.Select(e => DoubleValue(z[e - 1])).ToList()));
            else if (z[ends[0] - 1] != Old(ends[0])) frameZ.Add((frame, ends.Select(e => DoubleValue(z[e - 1])).ToList()));
        }
        var stretchedWalls = new List<Value>();
        foreach (var shell in shells)
        {
            if (!Is(shell, "Shell", 30) && !(IsSafeFile && shell.Class == "Shell" && shell.Format is >= 26 and <= 30)) throw Refused($"area {shell.Items![SName].Text} of format {shell.Format}");
            var corners = shell.Items![SJoints].Items!.Select(c => (int)c.Number).ToList();
            if (corners.Select(c => z[c - 1] - Old(c)).Distinct().Count() > 1)
            {
                // A wall across the story (R16 on Ahmed's run copy, 2026-12-05): its shape in its own plane again.
                if (shell.Items[SKind].Number != WallKind || shell.Items[SAxes].Items is not { Count: 9 } ax || ax[6].Double != 0) throw Refused($"area {shell.Items[SName].Text}, which spans the story and is not an upright wall");
                stretchedWalls.Add(shell);
            }
            // A curved edge rises whole with its two corners, a wall's top edge above the one that stays.
            if (shell.Items[SCurves].Items is { } edges && edges.Count == corners.Count)
                for (var k = 0; k < edges.Count; k++)
                    if (Is(edges[k], "CurveData", 1) && edges[k].Items![0].Number != 0 && edges[k].Items![6].Items is { Count: > 2 } arc
                        && Moves(joints[corners[k] - 1]) && Moves(joints[corners[(k + 1) % corners.Count] - 1])) raised.AddRange(arc);
        }

        // An automatic wind load keeps its top story's elevation (field 17); ETABS 23.2 moved it with the story (404 to
        // 405 of series 4: 6500 to 7000 when Story2 went from 3.5 m to 4 m).
        var moved = stories.Take(number).Select(s => s.Field("Elevation")!.Double).ToHashSet();
        Raise(TendonAndRebarHeights(n => n <= number, moved), delta);
        var winds = Model.Section(LoadsSection).Items is { Count: > AutoWindList } loads ? loads[AutoWindList].Items ?? [] : [];
        foreach (var w in winds)
            if (w.Items is { Count: > WTopElevation } wf && wf[WTopElevation].Kind == Kind.Double && moved.Contains(wf[WTopElevation].Double))
                SetDouble(wf[WTopElevation], wf[WTopElevation].Double + delta);
        // A design strip's stations and their cuts keep the story's elevation too; ETABS 23.2 moved them with it (404 to 405).
        foreach (var segment in Model.Section(ObjectsSection).All("S_StripSegment"))
            foreach (var k in new[] { 12, 13 })
                if (segment.Items is { } gf && gf.Count > k && gf[k].Kind == Kind.Double && moved.Contains(gf[k].Double)) SetDouble(gf[k], gf[k].Double + delta);
        // The slab design settings of each window get field 110 set when a story moves (404 to 405).
        foreach (var slab in Enumerable.Range(1, Model.SectionCount).SelectMany(n => Model.Section(n).All("SlabDesign")))
            if (slab.Format == 2 && slab.Items is { Count: > SlabStoryMoved } sd && sd[SlabStoryMoved].Kind is Kind.Byte or Kind.Int32) sd[SlabStoryMoved].Number = 1;
        foreach (var station in Model.Section(ObjectsSection).All("S_StripStation"))
        {
            if (station.Field("Z") is { Kind: Kind.Double } sz && moved.Contains(sz.Double)) SetDouble(sz, sz.Double + delta);
            foreach (var cut in station.All("S_StripStationCutDesign"))
                foreach (var k in new[] { 2, 5 })
                    if (cut.Items is { } cf && cf.Count > k && cf[k].Kind == Kind.Double && moved.Contains(cf[k].Double)) SetDouble(cf[k], cf[k].Double + delta);
        }
        foreach (var s in stories.Take(number)) SetDouble(s.Field("Elevation")!, s.Field("Elevation")!.Double + delta);
        if (baseDelta is null) SetDouble(record.Field("Height")!, height);
        for (var i = 0; i < joints.Count; i++) if (Moves(joints[i])) SetDouble(joints[i].Items![JZ], z[i]);
        foreach (var v in raised) SetDouble(v, v.Double + delta);
        foreach (var (frame, ends) in frameZ)
        {
            var f = frame.Items!;
            var zs = f[FCurve].Items![6].Items!;
            var stretched = ends[1].Double - ends[0].Double != zs[1].Double - zs[0].Double;
            var (xs, ys) = (f[FCurve].Items![4].Items!, f[FCurve].Items![5].Items!);
            double dx = xs[1].Double - xs[0].Double, dy = ys[1].Double - ys[0].Double, dz = ends[1].Double - ends[0].Double;
            if (stretched && (dx != 0 || dy != 0))
            {
                // A sloping frame across the story (R16 on Ahmed's run copy, 2026-12-05): its new length, and its axes
                // worked again from the new I to J vector and turned by its own angle, as ETABS 23.2 saved all of them.
                SetDouble(f[FLength], Math.Sqrt(dx * dx + dy * dy + dz * dz));
                StretchedAxes(f[FAxes], dx, dy, dz, f[FAngle].Double);
            }
            else if (stretched) SetDouble(f[FLength], Math.Abs(dz));
            SetDouble(zs[0], ends[0].Double);
            SetDouble(zs[1], ends[1].Double);
            // ETABS 23.2 cleared the curve's two plane vectors of every frame that moved (R16).
            if (f[FCurve].Items!.ElementAtOrDefault(8)?.Items is { Count: 3 } p8 && p8[0].Kind == Kind.Double && p8[0].Double == 1) SetDouble(p8[0], 0);
            if (f[FCurve].Items!.ElementAtOrDefault(9)?.Items is { Count: 3 } p9 && p9[1].Kind == Kind.Double && p9[1].Double == 1) SetDouble(p9[1], 0);
        }
        foreach (var shell in shells)
        {
            var corners = shell.Items![SJoints].Items!.Select(c => (int)c.Number).ToList();
            var edges = shell.Items[SCurves].Items ?? [];
            if (edges.Count != corners.Count) continue;
            for (var k = 0; k < corners.Count; k++)
            {
                var zs = edges[k].Items?[6].Items;
                if (zs is not { Count: 2 }) continue;
                SetDouble(zs[0], z[corners[k] - 1]);
                SetDouble(zs[1], z[corners[(k + 1) % corners.Count] - 1]);
            }
        }
        foreach (var wall in stretchedWalls)
        {
            var g = wall.Items!;
            var ax = g[SAxes].Items!;
            double ux = ax[0].Double, uy = ax[3].Double;
            var corners = g[SJoints].Items!.Select(c => joints[(int)c.Number - 1].Items!).ToList();
            double x0 = corners[0][JX].Double, y0 = corners[0][JY].Double, z0 = corners[0][JZ].Double;
            var plane = corners.Select(c => (X: (c[JX].Double - x0) * ux + (c[JY].Double - y0) * uy, Y: c[JZ].Double - z0)).ToArray();
            var shape = Polygon(plane);
            if (g[STributary].Items is { Count: 4 } tributary && plane.Length == 4)
            {
                var t = Tributary(plane);
                for (var k = 0; k < 4; k++) SetDouble(tributary[k], Math.Abs(t[k]));
            }
            SetDouble(g[SArea], Math.Abs(shape.Area));
            SetDouble(g[SPerimeter], shape.Perimeter);
            SetDouble(g[SCentreX], x0 + shape.X * ux);
            SetDouble(g[SCentreY], y0 + shape.X * uy);
            SetDouble(g[SPolar], Math.Abs(shape.Polar));
        }
        Changed();
    }

    /// <summary>Gives a frame a pier label that the model has, as the program did for column 1 and P1 (34 of series 2): the
    /// label's place in the pier list, kept in the sixth slot of the frame's label list. The program fills in the pier's
    /// design records on its next save (35 of series 2), as it does for its own pier assignment.</summary>
    public void SetFramePier(string frame, string pier)
    {
        var record = FindFrame(frame);
        var piers = Model.Section(DesignSection).Items is { Count: > PierList } design && design[PierList].Items is { } list && list.All(p => Is(p, "WallPier", 3))
            ? list : throw NoTemplate("the pier label list of format 3");
        var index = piers.FindIndex(p => p.Field("Name")?.Text == pier) + 1;
        if (index == 0) throw new InvalidDataException($"The model has no pier label {pier}.");
        var labels = record.Items![LabelsAt(record)];
        if (labels.Items is not { Count: 6 } slots || slots[FPierSlot].Kind != Kind.Double) throw NoTemplate("a frame's label list of six");
        var held = BitConverter.ToInt64(slots[FPierSlot].Bytes);
        if ((held & 0xFFFFFFFF) != 0) throw Refused($"frame {frame}, which has a pier label already; the series gave one to a frame with none");
        slots[FPierSlot].Bytes = BitConverter.GetBytes(held | (long)(uint)index);
        Changed();
    }

    /// <summary>Gives a frame a spandrel label that the model has, as ETABS did for beam B612 and S1 (R33 of the run copy)
    /// and B608 and CPM-S1 (SP1, 2026-12-05): the label's place in the spandrel list, in the upper half of the sixth slot
    /// of the frame's label list (the pier's place is the lower half).</summary>
    public void SetFrameSpandrel(string frame, string spandrel)
    {
        var record = FindFrame(frame);
        var spandrels = Model.Section(DesignSection).Items is { Count: > SpandrelList } design && design[SpandrelList].Items is { } list && list.All(p => Is(p, "WallSpandrel", 3))
            ? list : throw NoTemplate("the spandrel label list of format 3");
        var index = spandrels.FindIndex(p => p.Field("Name")?.Text == spandrel) + 1;
        if (index == 0) throw new InvalidDataException($"The model has no spandrel label {spandrel}.");
        var labels = record.Items![LabelsAt(record)];
        if (labels.Items is not { Count: 6 } slots || slots[FPierSlot].Kind != Kind.Double) throw NoTemplate("a frame's label list of six");
        var held = BitConverter.ToInt64(slots[FPierSlot].Bytes);
        if (held >> 32 != 0) throw Refused($"frame {frame}, which has a spandrel label already; the saves gave one to a frame with none");
        slots[FPierSlot].Bytes = BitConverter.GetBytes(held | ((long)index << 32));
        Changed();
    }

    internal const int PierList = 9;
    const int FLabels = 64, FPierSlot = 5;

    /// <summary>Releases a beam's major moment (M3) at its I end, its J end or both, with no partial fixity: the program
    /// keeps the ends in the upper half of the third of field 64's eight-byte slots, 1 for I, 2 for J, 3 for both (16 of
    /// series 2: beam 31 at both ends; 139 of series 3: beam 32 at I only). Releases of other directions are not
    /// proven, so a beam with a release already is refused.</summary>
    public void SetFrameMomentRelease(string frame, string ends)
    {
        var mask = ends switch { "i" => 1L, "j" => 2L, "both" => 3L, _ => throw Refused($"M3 released at '{ends}'; the series released i, j or both") };
        var record = FindFrame(frame);
        if (record.Items![FKind].Number != BeamKind) throw Refused($"releasing frame {frame}, which is not a beam");
        if (record.Items[LabelsAt(record)].Items is not { Count: 6 } slots || slots[FReleaseSlot].Kind != Kind.Double) throw NoTemplate("a frame's label list of six");
        if (BitConverter.ToInt64(slots[FReleaseSlot].Bytes) != 0) throw Refused($"frame {frame}, which has releases already; the series released a beam with none");
        slots[FReleaseSlot].Bytes = BitConverter.GetBytes(mask << 32);
        Changed();
    }

    /// <summary>Releases a frame's minor (M2) and major (M3) moments at its ends (as <see cref="SetFrameReleases(string, int[], bool)"/>).</summary>
    public void SetFrameReleases(string frame, int m2, int m3) => SetFrameReleases(frame, [0, 0, 0, 0, m2, m3]);

    /// <summary>Releases a frame's ends, with no partial fixity: the first three of field 64's eight-byte slots hold P and V2, V3 and
    /// T, M2 and M3, one in each half, each 1 for I, 2 for J, 3 for both (ETABS 23.2's saves of beam 711, 2026-12-05: R31 M2 at
    /// I = 1, R30 M2 and M3 at both ends = 3 and 3; T at I in ETABS 20.2's Default file, whose 72 beams ETABS 23.2 writes as "TI M2I
    /// M2J M3I M3J"; the named sets have the same order). All 0 with <paramref name="over"/> takes the releases away.</summary>
    public void SetFrameReleases(string frame, int[] masks, bool over = false)
    {
        if (masks.Length != 6 || masks.Any(m => m is < 0 or > 3) || !over && masks.All(m => m == 0)) throw Refused($"releases {string.Join(" ", masks)}; each is at I, J or both");
        var record = FindFrame(frame);
        if (record.Items![LabelsAt(record)].Items is not { Count: 6 } slots || slots.Take(3).Any(s => s.Kind != Kind.Double)) throw NoTemplate("a frame's label list of six");
        if (slots.Take(3).Any(s => BitConverter.ToInt64(s.Bytes) != 0))
        {
            if (!over) throw Refused($"frame {frame}, which has releases already; the saves released a frame with none");
            if (record.Field("Fixity")?.Class is not null) throw Refused($"frame {frame}, whose releases have partial fixity springs");
        }
        for (var k = 0; k < 3; k++) slots[k].Bytes = BitConverter.GetBytes(((long)masks[2 * k + 1] << 32) | (long)masks[2 * k]);
        Changed();
    }

    /// <summary>A frame's release masks of P, V2, V3, T, M2 and M3 (1 I, 2 J, 3 both), or null when it has none or the slots hold something else.</summary>
    public static int[]? ReleasesOf(IReadOnlyList<Value> slots)
    {
        var masks = slots.Take(3).Select(s => BitConverter.ToInt64(s.Bytes)).SelectMany(v => new[] { v & 0xFFFFFFFF, v >> 32 }).ToArray();
        return masks.Any(m => m is < 0 or > 3) || masks.All(m => m == 0) ? null : masks.Select(m => (int)m).ToArray();
    }

    const int LivePatternType = 3, NotionalPatternType = 12;
    /// <summary>A notional pattern's direction words by their number in field 14 (J02 X = 1, J02b Y = 2).</summary>
    internal static readonly string[] NotionalDirections = ["", "X", "Y"];
    const int WTopElevation = 17, WTopStory = 11, WBottomStory = 13, WBottomElevation = 18, WExposure = 27, SlabStoryMoved = 110, SeismicTopStory = 20, SeismicBottomStory = 22;
    const int AutoSeismicList = 6, AutoWindList = 7, SeismicPatternType = 5, WindPatternType = 6;

    /// <summary>The code numbers the file stores, as ETABS 23.2 saved them (168b to 171b of series 3, 2026-12-04). Only
    /// codes a saved file has shown are named; others are refused until a capture shows their number.</summary>
    static readonly Dictionary<string, int> SeismicCodes = new(StringComparer.OrdinalIgnoreCase) { ["ASCE 7-10"] = 18, ["Eurocode 8 2004"] = 15 };
    static readonly Dictionary<string, int> WindCodes = new(StringComparer.OrdinalIgnoreCase) { ["ASCE 7-10"] = 18, ["Eurocode 1 2005"] = 16 };

    /// <summary>Gives a seismic (or wind) load pattern an automatic lateral load of the named code, its other settings
    /// taken from another pattern that already has one (Ahmed 2026-12-04: the writer keeps the definition, the program
    /// builds the loads on its next run). ETABS 23.2's own save of this (168b to 171b of series 3) added only the record,
    /// the same for every code but its code number and pattern, and the pattern's number of it; nothing is worked out.
    /// The record holds every code's settings at once, so a pattern with none to copy from is refused for now.</summary>
    public void SetAutoLateralLoad(string pattern, bool wind, string code, string like)
    {
        var codes = wind ? WindCodes : SeismicCodes;
        if (!codes.TryGetValue(code, out var number))
            throw Refused($"the {(wind ? "wind" : "seismic")} code {code}: only {string.Join(", ", codes.Keys)} are known from the program's own files so far");
        var patterns = List(LoadsSection, LoadPatternList, "load patterns");
        var field = wind ? "AutoWind" : "AutoSeismic";
        var target = patterns.FirstOrDefault(p => p.Field("Name")?.Text == pattern) ?? throw new InvalidDataException($"The model has no load pattern {pattern}.");
        if (target.Field("Type")?.Number != (wind ? WindPatternType : SeismicPatternType))
            throw Refused($"an automatic {(wind ? "wind" : "seismic")} load on {pattern}, which is not a {(wind ? "wind" : "seismic")} pattern");
        if (target.Field(field)!.Number != 0) throw Refused($"a second automatic load on {pattern}");
        var lists = Model.Section(LoadsSection).Items!;
        var listAt = wind ? AutoWindList : AutoSeismicList;
        if (lists.Count <= listAt || lists[listAt].Kind is not (Kind.List or Kind.ListNoFlag)) throw new InvalidDataException($"Section {LoadsSection} has no list of automatic loads where the program keeps it.");
        var records = lists[listAt].Items ??= [];
        Value record;
        if (like is "" or "-") record = NewAutoRecord(wind, records);
        else
        {
            var source = patterns.FirstOrDefault(p => p.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no load pattern {like}.");
            var at = (int)source.Field(field)!.Number;
            if (at < 1 || at > records.Count) throw NoTemplate($"the automatic load of {like}");
            record = Fresh(records[at - 1]);
        }
        record.Field("Code")!.Number = number;
        record.Field("LoadPattern")!.Number = PatternIndex(pattern);
        records.Add(record);
        target.Field(field)!.Number = records.Count;
        Changed();
    }


    /// <summary>A new automatic seismic or wind record with ETABS 23.2's defaults, beside the model's own <paramref name="records"/>.</summary>
    Value NewAutoRecord(bool wind, List<Value> records)
    {
        // The first one in a model: the record ETABS 23.2 made for a new pattern with every default (402 of series 4, the
        // same on 168b, a model of other stories), with the model's own top story and base (Model-C, b12: fields 20 and 22).
        var stories = Stories();
        var bottom = stories.FindLastIndex(st => st.Field("Name") is { } n && n.Text != "~NothingString~");
        if (wind)
        {
            // The first wind load: ETABS 23.2's record with every default (404 of series 4), from the top story to the base.
            // The exposure widths come from the diaphragms, so the record keeps one empty exposure set at angle 0 and ETABS
            // works the widths out when it analyses (Ahmed 2026-12-04: the writer keeps the definition, ETABS generates the
            // rest; PC 2026-12-05: ETABS 23.2 opened such a file with no message, filled the widths on 404's model and on
            // Model-C when it analysed, and gave the story forces).
            if (records.FirstOrDefault(r => !Is(r, "AutoWindLoad", 11)) is { } olderWind)
                throw Refused($"a new automatic wind load beside ones of format {olderWind.Format}; the program's own save of this file turns them to format 11 first");
            var record = Seeded("AutoWindLoad", 11);
            var r = record.Items!;
            r[WTopStory].Number = 1;
            r[WBottomStory].Number = bottom + 1;
            SetDouble(r[WTopElevation], stories[0].Field("Elevation")!.Double);
            SetDouble(r[WBottomElevation], stories[bottom].Field("Elevation")!.Double);
            var exposure = Blank("WindExposure", 1);
            exposure.Field("NSets")!.Number = 1;
            var set = Blank("WindExposureSet", 1);
            var list = exposure.Items![1];
            list.Items = [set]; list.Rows = 1; list.Columns = 1;
            r[WExposure] = Named(exposure, r[WExposure].Name);
            return record;
        }
        if (records.FirstOrDefault(r => !Is(r, "AutoSeismicLoad", 10)) is { } older)
            throw Refused($"a new automatic seismic load beside ones of format {older.Format}; the program's own save of this file turns them to format 10 first");
        var seismic = Seeded("AutoSeismicLoad", 10);
        // The base is the last story with a name: a file first made in ETABS 19.1 keeps an empty one after it (Model-C).
        seismic.Items![SeismicTopStory].Number = 1;
        seismic.Items[SeismicBottomStory].Number = bottom + 1;
        return seismic;
    }

    const int FReleaseSlot = 2;
    /// <summary>A frame's six label slots: field 64, or 56 in SAFE 20.1's Frame@14 (safe20-edits4/07, Ehab 2026-12-06).</summary>
    static int LabelsAt(Value frame) => frame.Format <= 16 ? FLabels - 8 : FLabels;

    /// <summary>A new frame copied from one of the model's has no releases and no pier or spandrel label of the copy's
    /// (field 64 slots 2 and 5): the template could hold them once a truss's released verticals were saved (every-button
    /// test 2026-12-06, run copy: C385 read back PINNED, and the next truss's releases refused as "has releases already").</summary>
    void NoReleaseOrPier(Value frame)
    {
        NoAssignmentsOfCopied(frame);
        if (IsSafeFile) EdbSafeValues.NoOverwrites(frame);
        if (IsSafe227) Safe227NewFrame(frame);
        if (frame.Items![LabelsAt(frame)].Items is { Count: 6 } slots)
            foreach (var k in new[] { 0, 1, FReleaseSlot, FPierSlot }) if (slots[k].Kind == Kind.Double) slots[k].Bytes = new byte[8];
    }

    /// <summary>Adds a time history function of the user's, time and value pairs (174 of series 3: TH1 through (0, 0),
    /// (1, 1), (2, 0), (3, 0.5)), as a copy of the model's last time history function with its pairs. The program also
    /// filled fields 5 to 7 and 10 of every time history function then (the same bytes in each: 2 as eight bytes, two more
    /// eight-byte blocks, and 10), so those are written too, on the new function and on any time history function that
    /// still had them empty.</summary>
    public void AddTimeHistoryFunction(string name, IReadOnlyList<(double Time, double Value)> pairs)
    {
        if (pairs.Count < 2 || pairs.Zip(pairs.Skip(1)).Any(p => p.Second.Time <= p.First.Time)) throw Refused("a time history of fewer than two points or with times not rising");
        var functions = Model.Section(LoadsSection).Items![FunctionList].Items ?? throw NoTemplate("the function list");
        if (functions.Any(f => f.Field("Name")?.Text == name)) throw Refused($"a second function named {name}");
        var template = functions.LastOrDefault(f => Is(f, "Function", 13) && f.Field("FuncType")!.Number == TimeHistoryType && f.Items![FPairs].Items is { Count: > 0 } list && list.All(p => Is(p, "TimeValuePair", 2)))
            ?? throw NoTemplate("a time history function of format 13 with its pairs");
        var function = Fresh(template);
        SetText(function.Field("Name")!, name);
        function.Field("NPoints")!.Number = pairs.Count;
        var like = template.Items![FPairs].Items![0];
        function.Items![FPairs].Items = pairs.Select(p =>
        {
            var pair = Fresh(like);
            SetDouble(pair.Field("Time")!, p.Time);
            SetDouble(pair.Field("Value")!, p.Value);
            return pair;
        }).ToList();
        functions.Add(function);
        foreach (var f in functions.Where(f => Is(f, "Function", 13) && f.Field("FuncType")!.Number == TimeHistoryType))
        {
            var g = f.Items!;
            if (g[10].Number != 0 && g[10].Number != 10) continue;
            g[5].Bytes = BitConverter.GetBytes(2L);
            g[6].Bytes = BitConverter.GetBytes(1.999159027354973E+37);
            g[7].Bytes = BitConverter.GetBytes(2.649013339E-314);
            g[10].Number = 10;
        }
        Changed();
    }

    const int TimeHistoryType = 2, FPairs = 161;

    const int SpectrumType = 1, FSpectrumCode = 4, UserSpectrum = 1;

    /// <summary>Response spectrum codes by the number the file stores, as ETABS 23.2 saved them (172, 173 of series 3).</summary>
    static readonly Dictionary<string, int> SpectrumCodes = new(StringComparer.OrdinalIgnoreCase) { ["ASCE 7-10"] = 18, ["Eurocode 8 2004"] = 15 };

    /// <summary>Adds a response spectrum function of a code, its settings copied from another response spectrum function
    /// (Ahmed 2026-12-04: the writer keeps the definition, the program works the curve out). ETABS 23.2's own save of a
    /// Eurocode 8 2004 function (173 of series 3) was the user function RS1's record with the code number set and no
    /// points of its own. ASCE 7-10 takes Ss and S1 from the site's latitude and longitude, which the program looks up, so
    /// an ASCE 7-10 function is copied only from another ASCE 7-10 function, whose site and values it keeps.</summary>
    public void AddResponseSpectrumFunction(string name, string code, string like)
    {
        if (!SpectrumCodes.TryGetValue(code, out var number))
            throw Refused($"the response spectrum code {code}: only {string.Join(", ", SpectrumCodes.Keys)} are known from the program's own files so far");
        var functions = Model.Section(LoadsSection).Items![FunctionList].Items ?? throw NoTemplate("the function list");
        if (functions.Any(f => f.Field("Name")?.Text == name)) throw Refused($"a second function named {name}");
        var source = functions.FirstOrDefault(f => f.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no function {like}.");
        if (!Is(source, "Function", 13) || source.Field("FuncType")!.Number != SpectrumType) throw Refused($"copying {like}, which is not a response spectrum function of format 13");
        var from = source.Items![FSpectrumCode].Number;
        if (number == SpectrumCodes["ASCE 7-10"] && from != number) throw Refused($"an ASCE 7-10 function from {like}: its Ss and S1 come from the site the program looks up, so copy another ASCE 7-10 function");
        if (from != UserSpectrum && from != number) throw Refused($"a {code} function from {like}, which is of another code");
        var function = Fresh(source);
        SetText(function.Field("Name")!, name);
        function.Items![FSpectrumCode].Number = number;
        function.Field("NPoints")!.Number = 0;
        function.Items[FPairs].Items = null;
        functions.Add(function);
        Changed();
    }



    /// <summary>Adds a general pier section of a concrete material (164 of series 3: PS1 in 4000Psi) as ETABS 23.2 kept
    /// it: the material's place in the list (from 1; Model-A's CORE1 names its fourth material, a concrete), the flag
    /// beside it, an empty wall designer with its one "None" part, empty section designer properties and fibre hinge,
    /// one wall leg (1, 3, 3) and the leg materials' flag. Section 1's table at item 44, a column wider in that save, has a column for each
    /// pier label: 163 had just added P2, and OV01's two sections stand beside one column (2026-12-30), so it is left as it is.</summary>
    public void AddPierSection(string name, string material)
    {
        var list = Model.Section(PropertiesSection).Field("PierSections") ?? throw NoTemplate("the pier section list");
        list.Items ??= [];
        if (list.Items.Any(p => p.Field("Name")?.Text == name)) throw Refused($"a second pier section named {name}");
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var index = materials.FindIndex(m => m.Field("Name")?.Text == material) + 1;
        if (index == 0) throw new InvalidDataException($"The model has no material {material}.");
        if (materials[index - 1].Field("Type")?.Number != 2) throw Refused($"a pier section of {material}, which is not a concrete; the series used a concrete");
        var section = Blank("PierSection", 5);
        var f = section.Items!;
        SetText(f[0], Guid.NewGuid().ToString("D"));
        SetText(f[1], name);
        f[3].Number = index;
        f[5].Number = 1;
        var part = Blank("ju+i", 1);
        part.Items![9].Items = [new Value { Kind = Kind.Group, Items = [new Value { Kind = Kind.Int32, Number = 2 }, Text(""), Text(""), Text(""), Text("None")] }];
        var edited = Blank("WDEditedParts", 1);
        edited.Items![2] = Named(part, edited.Items[2].Name);
        var designer = Blank("WallDesignerObject", 2);
        designer.Items![designer.Items.IndexOf(designer.Field("EditedParts")!)] = Named(edited, "EditedParts");
        designer.Items[8].Number = 1;
        var legs = Blank("WallLegArray", 4);
        legs.Items![0].Number = 1; legs.Items[2].Number = 3; legs.Items[3].Number = 3;
        var legMaterials = Blank("WallLegMaterialArray", 1);
        legMaterials.Items![^1].Number = 1;
        foreach (var (field, record) in new[] { ("WallDesigner", designer), ("SDProperties", Blank("SDProperties", 1)), ("SDFiberHinge", Blank("SDFiberHinge", 1)), ("WallLegs", legs), ("WallLegMaterials", legMaterials) })
            f[f.IndexOf(section.Field(field)!)] = Named(record, field);
        list.Items.Add(section);
        Changed();

        static Value Text(string text) => new() { Kind = Kind.Text, Bytes = System.Text.Encoding.UTF8.GetBytes(text) };
    }

    /// <summary>A concrete material's stress-strain curve of the user's (151c of series 3: C40 through (-0.0035, -40 MPa),
    /// (0, 0) and (0.0001, 3 MPa)): the curve type 0, and the points kept as parts of the strain at f'c (strain x E / f'c)
    /// and of f'c, each with the program's point name (-5 the last point in compression, 1 the origin, 5 the last in
    /// tension, as 151b and 151c showed). Only curves of an origin and at most one point each side are proven.</summary>
    public void SetUserStressStrain(string material, IReadOnlyList<(double Strain, double Stress)> points)
    {
        var record = Model.Section(PropertiesSection).Field("Materials")?.Items?.FirstOrDefault(m => m.Field("Name")?.Text == material)
            ?? throw new InvalidDataException($"The model has no material {material}.");
        var concrete = record.Field("Concrete");
        var curve = record.Field("SSCurve2");
        if (!Is(record, "MaterialProperty", 3) || concrete is null || !Is(concrete, "MaterialPropertyConcrete", 11) || curve is null || !Is(curve, "StressStrainCurve", 7))
            throw Refused($"material {material}, which is not a concrete of the proven format with its curve record");
        var sorted = points.OrderBy(p => p.Strain).ToList();
        if (sorted.Count(p => p.Strain == 0 && p.Stress == 0) != 1 || sorted.Count(p => p.Strain < 0) > 1 || sorted.Count(p => p.Strain > 0) > 1
            || sorted.Any(p => Math.Sign(p.Strain) != Math.Sign(p.Stress)))
            throw Refused("a curve other than the origin and at most one point in compression and one in tension");
        var fc = concrete.Field("Fc")!.Double;
        var e = record.Field("Temperatures")?.Items?.FirstOrDefault()?.Field("E")?.Items?.FirstOrDefault()?.Double ?? throw NoTemplate($"material {material}'s modulus");
        concrete.Field("SSCurveType")!.Number = 0;
        var c = curve.Items!;
        if (curve.Field("Name")!.Text.Length == 0) SetText(curve.Field("Name")!, "SSC1");
        c[2].Number = sorted.Count;
        c[3].Items = sorted.Select(p => new Value { Kind = Kind.Int32, Number = p.Strain < 0 ? -5 : p.Strain == 0 ? 1 : 5 }).ToList();
        curve.Field("Strain")!.Items = sorted.Select(p => DoubleValue(p.Strain * e / fc)).ToList();
        curve.Field("Stress")!.Items = sorted.Select(p => DoubleValue(p.Stress / fc)).ToList();
        Changed();
    }

    /// <summary>Gives a joint a panel zone with its properties from the column, no link, beams to the other object, axes
    /// from the column (161 of series 3: joint 22): the program added a panel zone property after the last (PZone2 beside
    /// the template's PZone1), a copy of one with those options with new GUIDs, and the joint's field 39 names it.</summary>
    public string AddPanelZone(string joint)
    {
        var record = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8);
        if (record.Items![JPanelZone].Number != 0) throw Refused($"joint {joint}, which has a panel zone already");
        var zones = Model.Section(PropertiesSection).Field("PanelZones")?.Items ?? throw NoTemplate("a panel zone property");
        var name = NextLabel(zones, "PZone");
        SetPanelZone(name, new Dictionary<string, string> { ["Source"] = "Column" });
        record.Items[JPanelZone].Number = zones.Count;
        Changed();
        return name;
    }

    const int JPanelZone = 39;

    /// <summary>A frame's open structure wind with ice and a drag coefficient of the user's (138 of series 3: beam 31,
    /// ice 0.01 m, coefficient 1.6). The layouts read the record as b d i b b d, but the ice thickness is the eight bytes
    /// that end on the fourth field's byte (10 mm is 00 00 00 00 00 00 24 40 there), so it is written into those bytes;
    /// then 0 for the user's coefficient (1 is the program's) and the coefficient.</summary>
    public void SetOpenStructureWind(string frame, double iceThickness, double coefficient) => SetOpenStructureWind(frame, true, iceThickness, coefficient);

    /// <summary>The same with the frame not loaded by the wind at all, or with the program's own coefficient (null): what a frame
    /// never given any holds there.</summary>
    public void SetOpenStructureWind(string frame, bool loaded, double iceThickness, double? coefficient)
    {
        if (iceThickness < 0 || coefficient <= 0) throw Refused($"ice {N(iceThickness)} and a coefficient of {(coefficient is { } own ? N(own) : "the program's")}");
        var record = FindFrame(frame);
        var wind = record.Field("Wind")!;
        if (!Is(wind, "WindOverwrite", 1) || wind.Items!.Count != 6 || wind.Items[1].Kind != Kind.Double || wind.Items[2].Kind != Kind.Int32 || wind.Items[3].Kind != Kind.Byte)
            throw NoTemplate($"frame {frame}'s open structure wind record");
        var w = wind.Items;
        if (loaded != (w[0].Number == 1)) NotProvenInEtabs($"frame {frame} {(loaded ? "loaded" : "not loaded")} by open structure wind");
        w[0].Number = loaded ? 1 : 0;
        var block = w[1].Bytes.Concat(BitConverter.GetBytes((int)w[2].Number)).Append((byte)w[3].Number).ToArray();
        BitConverter.GetBytes(iceThickness).CopyTo(block, 5);
        w[1].Bytes = block[..8];
        w[2].Number = BitConverter.ToInt32(block, 8);
        w[3].Number = block[12];
        w[4].Number = coefficient is null ? 1 : 0;
        if (coefficient is { } given) SetDouble(w[5], given);
        Changed();
    }

    /// <summary>A frame's open structure wind as its record holds it, or null when it is not as known.</summary>
    internal static (bool Loaded, double Ice, double? Coefficient)? OpenWindOf(Value frame)
    {
        if (frame.Field("Wind") is not { Class: "WindOverwrite", Items: { Count: 6 } w } || w[1].Kind != Kind.Double || w[2].Kind != Kind.Int32 || w[3].Kind != Kind.Byte || w[0].Number is not (0 or 1)) return null;
        var block = w[1].Bytes.Concat(BitConverter.GetBytes((int)w[2].Number)).Append((byte)w[3].Number).ToArray();
        return (w[0].Number == 1, BitConverter.ToDouble(block, 5), w[4].Number == 0 ? w[5].Double : null);
    }

    /// <summary>A frame's auto mesh with a least number of segments (134 of series 3: beam 31, meshed at joints and
    /// frames as before, at least 4 pieces): the auto mesh record's flag for the least number, and the number.</summary>
    public void SetFrameMeshSegments(string frame, int segments)
    {
        if (segments is < 1 or > 1000) throw Refused($"{segments} mesh segments");
        var record = FindFrame(frame);
        var mesh = record.Items![FAutoMesh];
        if (!Is(mesh, "S_FrameAutoMesh", 1)) throw NoTemplate($"frame {frame}'s auto mesh record");
        if (mesh.Items![0].Number != 1) throw Refused($"frame {frame}, which is not meshed automatically; the series set the segments of a frame that was");
        mesh.Items[3].Number = 1;
        mesh.Items[5].Number = segments;
        Changed();
    }

    /// <summary>Gives a beam end offsets of its own instead of the automatic ones (133 of series 3: beam 31, 0.2 m at each
    /// end, rigid zone factor 0.5): automatic off, and three doubles in the bytes after it, each offset as a part of the
    /// beam's length (0.2 / 6 m), then the rigid zone factor. Series 2's 17 asked for automatic offsets with a factor of
    /// 0.5 and the program kept nothing, so only offsets of the user's are written.</summary>
    public void SetEndOffsets(string frame, double offsetI, double offsetJ, double rigidFactor)
    {
        if (rigidFactor is < 0 or > 1) throw Refused($"a rigid zone factor of {rigidFactor}");
        var record = FindFrame(frame);
        var f = record.Items!;
        if (f[FKind].Number != BeamKind && !IsSafe20 && !IsSafe227) NotProvenInEtabs($"end offsets on frame {frame}, which is not a beam");
        var length = f[FLength].Double;
        if (offsetI < 0 || offsetJ < 0 || offsetI + offsetJ >= length) throw Refused($"end offsets of {N(offsetI)} and {N(offsetJ)} on a frame {N(length)} long");
        var auto = record.Field("AutoOffset")!;
        var at = f.IndexOf(auto) + 1;
        if (record.Format == Safe20Frame)
        {
            // SAFE 20.1's Frame@14: 8 bytes (the I offset as a ratio of the length), OffsetJ, then 12 bytes whose first 8 are
            // taken as the rigid zone factor, the order ETABS 23.2 keeps the three in.
            if (record.Field("OffsetJ") is not { } offJ || f.IndexOf(offJ) != at + 8 || f.Skip(at).Take(8).Concat(f.Skip(at + 9).Take(8)).Any(v => v.Kind != Kind.Byte)) throw NoTemplate("the end offsets of a frame");
            auto.Number = 0;
            SetDouble(offJ, offsetJ / length);
            var (ratioI, rigid) = (BitConverter.GetBytes(offsetI / length), BitConverter.GetBytes(rigidFactor));
            for (var k = 0; k < 8; k++) { f[at + k].Number = ratioI[k]; f[at + 9 + k].Number = rigid[k]; }
            NotProvenIn227($"end offsets on frame {frame}");
            Changed();
            return;
        }
        if (f.Skip(at).Take(24).Any(v => v.Kind != Kind.Byte)) throw NoTemplate("the bytes after a frame's automatic offset flag");
        auto.Number = 0;
        var bytes = new[] { offsetI / length, offsetJ / length, rigidFactor }.SelectMany(BitConverter.GetBytes).ToArray();
        for (var k = 0; k < 24; k++) f[at + k].Number = bytes[k];
        CompositeUnbraced(record, 1 - (offsetI + offsetJ) / length);
        Changed();
    }

    // ---------------------------------------------------------------- edit series 3 (ETABS 23.2, 2026-12-04 17:12-17:45 Cairo)

    /// <summary>The record field at a path as <see cref="ProgramFileDiff.Dump"/> writes it ("/29/MiscOptions@6/17"): item
    /// names or places, with the class and format each record must have.</summary>
    Value At(int section, string path)
    {
        var here = Model.Section(section);
        foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var at = part.IndexOf('@');
            if (at > 0)
            {
                if (here.Class != part[..at] || here.Format.ToString(System.Globalization.CultureInfo.InvariantCulture) != part[(at + 1)..])
                    throw Refused($"a model whose {path} is {here.Class}@{here.Format}, not {part}");
                continue;
            }
            var items = here.Items ?? throw NoTemplate(path);
            here = items.FirstOrDefault(i => i.Name == part)
                ?? (int.TryParse(part, out var k) && k >= 0 && k < items.Count ? items[k] : throw NoTemplate(path));
        }
        return here;
    }

    /// <summary>The program options proven one by one in series 3, by the name the CLI gives them, with the values the
    /// program kept: crosshairs (110, Miscellaneous Options), largest font (112, Preferences - Graphics), first output
    /// contour colour (114, Options - Colors - Output), steel frame design code (115, Program Control) and company
    /// name (116, Project Information).</summary>
    public void SetOption(string option, string value)
    {
        switch (option)
        {
            // The other items of the same form, at the places EdbModel.OptionRows reads them from (Model-C and b8).
            case "MaxFontSize" or "MinFontSize" or "MinPLineThick" or "AutoZoomStep" or "ShrinkFactor":
                var item = At(1, "/7/DimensionData@2/" + option switch { "MaxFontSize" => 14, "MinFontSize" => 15, "MinPLineThick" => 11, "AutoZoomStep" => 13, _ => 16 });
                item.Number = int.TryParse(value, out var whole) && whole is > 0 and <= 100 ? whole : throw Refused($"the graphics preference {option} {value}");
                break;
            case "crosshairs":
                At(1, "/29/MiscOptions@6/17").Number = value switch { "yes" => 1, "no" => 0, _ => throw Refused($"crosshairs {value}; give yes or no") };
                break;
            case "max-font":
                var size = int.TryParse(value, out var n) && n is > 0 and < 100 ? n : throw Refused($"a font size of {value}");
                At(1, "/7/DimensionData@2/14").Number = size;
                break;
            case "contour-colour-1":
                At(1, "/11/ContourColors@3/4/0").Number = int.TryParse(value, out var c) && c is >= 0 and <= 0xFFFFFF ? c : throw Refused($"a colour {value}; give the program's number for it (16711935 is magenta)");
                break;
            case "steel-code":
                SetSteelCode(value);
                return;
            case "background-colour":
                // The screen colours are one block of bytes; the background is its first four (113 of series 3:
                // White FFFFFF to Gray1Light F0F0F0).
                var colour = int.TryParse(value, out var b) && b is >= 0 and <= 0xFFFFFF ? b : throw Refused($"a colour {value}");
                var block = At(1, "/8/Colors@6/1");
                if (block.Bytes.Length < 4) throw NoTemplate("the screen colour block");
                BitConverter.GetBytes(colour).CopyTo(block.Bytes, 0);
                break;
            case "company":
                SetText(At(1, "/2/ProjectInformation@6/Title1"), value.Length == 0 ? "~NothingString~" : value);
                break;
            default:
                throw Refused($"option {option}; the proven ones are crosshairs, max-font, contour-colour-1, background-colour, steel-code and company");
        }
        Changed();
    }

    /// <summary>An area's floor auto mesh (123 of series 3: Default 5, No Auto Mesh -2) and insertion point (124: Middle
    /// 0, Top 1), as the program kept them.</summary>
    public void SetAreaOption(string area, string option, string value)
    {
        var record = FindArea(area);
        switch (option)
        {
            case "floor-mesh":
                record.Items![SFloorMesh].Number = value switch { "default" => 5, "none" => -2, _ => throw Refused($"floor mesh {value}; give default or none") };
                break;
            case "insertion":
                record.Field("InsertionTop")!.Number = value switch { "middle" => 0, "top" => 1, _ => throw Refused($"insertion point {value}; give middle or top") };
                break;
            default:
                throw Refused($"area option {option}; the proven ones are floor-mesh and insertion");
        }
        Changed();
    }

    internal const int SFloorMesh = 40;

    /// <summary>Gives an area a pier label (127 of series 3: wall 2 to P1), the label's place in the pier list. A wall
    /// that has a label already gets the new one in the same field (R08 of the big test on Ahmed's run copy,
    /// 2026-12-05: ETABS 23.2 moved wall 240 from C4 to BT-P by changing only this number, 5 to 27). A wall that leans out of its own plane gets none
    /// from ETABS 23.2, whose answer is "done" all the same (LEAN0, 2027-01-01: five such walls, the least 300 mm in 4 m); one that leans along its plane does.</summary>
    public void SetAreaPier(string area, string pier)
    {
        var record = FindArea(area);
        var leans = LeanOf(record);
        if (leans > 0.05) throw Refused($"pier {pier} on wall {area}, which leans out of its own plane by {N(Math.Round(leans * 100, 1))} in 100: ETABS gives such a wall no pier either"); // ETABS itself
        if (leans > 1e-3) NoSaveShows($"a pier on wall {area}, which leans a little out of its own plane");
        var field = record.Field("Pier")!;
        field.Number = PierIndex(pier);
        Changed();
    }

    /// <summary>How far an area leans out of an upright plane, as a share of its height: 0 for an upright wall, and for one with no area.</summary>
    static double LeanOf(Value area)
    {
        var c = (area.Items![SCurves].Items ?? []).Select(k => (X: k.Items![4].Items![0].Double, Y: k.Items[5].Items![0].Double, Z: k.Items[6].Items![0].Double)).ToArray();
        double x = 0, y = 0, z = 0;
        for (var i = 0; i < c.Length; i++)
        {
            var (a, b) = (c[i], c[(i + 1) % c.Length]);
            x += (a.Y - b.Y) * (a.Z + b.Z); y += (a.Z - b.Z) * (a.X + b.X); z += (a.X - b.X) * (a.Y + b.Y);
        }
        return Math.Sqrt(x * x + y * y) is > 0 and var level ? Math.Abs(z) / level : 0;
    }

    int PierIndex(string pier)
    {
        var piers = Model.Section(DesignSection).Items is { Count: > PierList } design && design[PierList].Items is { } list && list.All(p => Is(p, "WallPier", 3))
            ? list : throw NoTemplate("the pier label list of format 3");
        var index = piers.FindIndex(p => p.Field("Name")?.Text == pier) + 1;
        return index > 0 ? index : throw new InvalidDataException($"The model has no pier label {pier}.");
    }

    /// <summary>A column's splice at a height of the user's (132 of series 3: column 1 at 1.2 m, kept as option 3).</summary>
    public void SetColumnSplice(string frame, double height)
    {
        var record = FindFrame(frame);
        if (height <= 0) throw Refused($"a splice height of {N(height)}");
        record.Field("ColumnSplice")!.Number = 3;
        SetDouble(record.Field("ColumnSpliceHeight")!, height);
        Changed();
    }

    /// <summary>A frame's maximum output station spacing, in the file's length unit (null when it has its stations by a least
    /// number instead).</summary>
    public double? MaxStationSpacingOf(string frame)
    {
        var f = FindFrame(frame).Items!;
        return f[FStationsByLength].Number == 1 ? f[FMaxStation].Double : null;
    }

    /// <summary>
    /// A new frame's output stations at a maximum spacing, with their count worked out as <see cref="AddFrame"/> does for
    /// the spacing of the frame it copied (SAFE 20.1 counts whole spacings only, its saves of beams, Ehab 2026-12-06).
    /// SAFE 20.1's new beam copies a beam of 24 in, and the Engine's beam asks 0.5 m (19.685 in), so the save's read back
    /// found MAXSTASPC 24 in the file and 19.685 in the Engine (every-option test on SAFE 20.1's RC-PN, Ehab 2026-12-14).
    /// </summary>
    public void SetNewFrameStationSpacing(string frame, double spacing)
    {
        if (!(spacing > 0) || !double.IsFinite(spacing)) throw Refused($"an output station spacing of {N(spacing)}");
        var record = FindFrame(frame);
        var f = record.Items!;
        f[FStationsByLength].Number = 1;
        SetDouble(f[FMaxStation], spacing);
        var length = f[FLength].Double;
        f[FStations].Number = Math.Max((long)(record.Format == Safe20Frame ? Math.Floor(length / spacing + 1e-9) : Math.Ceiling(length / spacing)) + 2, f[FMinStations].Number);
        Changed();
    }

    /// <summary>A frame's output stations at a least number (136 of series 3: beam 31 with at least 5, where the program
    /// kept 5 stations). Proven on a beam with no joints along it.</summary>
    public void SetMinimumStations(string frame, int count)
    {
        var record = FindFrame(frame);
        if (count is < 2 or > 1000) throw Refused($"{count} output stations");
        NotProvenIn227($"output stations of frame {frame}");
        var f = record.Items!;
        f[FStations].Number = count;
        f[FStationsByLength].Number = 0;
        f[FMinStations].Number = count;
        Changed();
    }

    /// <summary>A joint's diaphragm (140 of series 3: joint 19 to D2), the diaphragm's place kept in the joint's
    /// diaphragm slot. The program lists the joint in its story's diaphragm on the save after.</summary>
    public void SetJointDiaphragm(string joint, string diaphragm)
    {
        var record = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8);
        var slot = record.Items![JDiaphragm];
        if (slot.Kind != Kind.Double || BitConverter.ToInt64(slot.Bytes) != 0) throw Refused($"joint {joint}, which has a diaphragm already");
        // "Disconnect from all diaphragms" is -1 in the first four bytes, the other four 0 (Z15 of NPZ, ETABS 23.2, 2026-12-31).
        var index = diaphragm.Equals(Disconnected, StringComparison.OrdinalIgnoreCase) ? 0xFFFFFFFFL : Model.Section(1).Items![DiaphragmList].Items?.FindIndex(d => d.Field("Name")?.Text == diaphragm) + 1 ?? 0;
        if (index <= 0) throw new InvalidDataException($"The model has no diaphragm {diaphragm}.");
        slot.Bytes = BitConverter.GetBytes((long)index);
        Changed();
    }

    /// <summary>A joint included in the floor mesh (141 of series 3: joint 31).</summary>
    public void SetJointInFloorMesh(string joint, bool include)
    {
        var record = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8);
        record.Items![JFloorMesh].Number = include ? 1 : 0;
        Changed();
    }

    /// <summary>ETABS's word for a joint taken out of every diaphragm, its floor's too.</summary>
    internal const string Disconnected = "DISCONNECTED";

    const int JDiaphragm = 28, JFloorMesh = 48;

    /// <summary>A material's strength in the file's units: steel Fy (145 of series 3), rebar Fy (146), tendon Fu (147).
    /// The program changed only that value.</summary>
    public void SetMaterialStrength(string material, string kind, double value)
    {
        if (value <= 0) throw Refused($"a strength of {N(value)}");
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var record = materials.FirstOrDefault(m => m.Field("Name")?.Text == material) ?? throw new InvalidDataException($"The model has no material {material}.");
        var (sub, cls, format, field) = kind switch
        {
            "steel-fy" => ("Steel", "MaterialPropertySteel", 4, "Fy"),
            "rebar-fy" => ("Rebar", "MaterialPropertyRebar", 4, "Fy"),
            "tendon-fu" => ("Tendon", "MaterialPropertyTendon", 5, "Fu"),
            _ => throw Refused($"strength {kind}; the proven ones are steel-fy, rebar-fy and tendon-fu"),
        };
        var data = record.Field(sub);
        if (data is null || !Is(data, cls, format)) throw Refused($"material {material}, which is not a {sub.ToLowerInvariant()} of format {format}");
        SetDouble(data.Field(field)!, value);
        Changed();
    }

    /// <summary>The first acceptance strain of a concrete (150 of series 3: 4000Psi from 0.01 to 0.006).</summary>
    public void SetConcreteAcceptanceStrain(string material, double strain)
    {
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var record = materials.FirstOrDefault(m => m.Field("Name")?.Text == material) ?? throw new InvalidDataException($"The model has no material {material}.");
        var acceptance = record.Field("Concrete")?.Field("Acceptance");
        if (acceptance is null || !Is(acceptance, "MaterialAcceptanceCriteria", 2)) throw Refused($"material {material}, which is not a concrete with acceptance criteria of format 2");
        SetDouble(acceptance.Items![0], strain);
        Changed();
    }

    /// <summary>A column's rebar ratio for creep analysis given by the user (137b of series 3: column 1 at 0.012; the
    /// program's table lists columns only, 137).</summary>
    public void SetColumnCreepRebarRatio(string frame, double ratio)
    {
        var record = FindFrame(frame);
        if (record.Items![FKind].Number == BeamKind) throw Refused($"frame {frame}, a beam; the program keeps this ratio for columns");
        var data = record.Field("RebarRatio");
        if (ratio is <= 0 or >= 1) throw Refused($"a rebar ratio of {ratio}");
        // A column with no ratio record yet (00-base's, whose sections are designed) gets one as the run copy's columns have it.
        if (data is { Class: null })
        {
            var made = Blank("FrameRebarRatio", 2);
            made.Items![0].Number = 1;
            made.Items[22].Items = new[] { 0.0, 0, 0, 0, 0, 0 }.Select(DoubleValue).ToList();
            record.Items[record.Items.IndexOf(data)] = Named(made, data.Name);
            data = record.Field("RebarRatio");
            NotProven($"first rebar ratio record of frame {frame}");
        }
        if (data is null || !Is(data, "FrameRebarRatio", 2) || data.Items![22].Items is not { Count: > 0 } ratios) throw NoTemplate("a frame rebar ratio of format 2 with its ratios");
        data.Items[5].Number = 1;
        SetDouble(ratios[0], ratio);
        Changed();
    }

    const int DiaphragmList = 32, StoryDiaphragmFirst = 8, StoryDiaphragmLast = 20, StoryDiaphragms = 21;

    /// <summary>The program's colour for a new item it gives no colour of its own (grey, 13 of series 2).</summary>
    const int NewColour = 8421504;

    /// <summary>After any change to the model, the byte at the end of the wall design block goes to 0, as the program put
    /// it on the first change after the model had been analysed (11 of series 2).</summary>
    void Changed()
    {
        changes++;
        if (WallDesign(Model.Section(DesignSection)) is [.., { Kind: Kind.Byte } designed]) designed.Number = 0;
        // The program gave every rebar without a GUID one of its own on that save too.
        foreach (var rebar in Model.Section(PropertiesSection).Field("Rebars")?.Items ?? [])
            if (rebar.Field("Guid") is { Kind: Kind.Text } guid && guid.Text == "~NothingString~") SetText(guid, Guid.NewGuid().ToString("D"));
    }

    int PatternIndex(string pattern)
    {
        var index = List(LoadsSection, LoadPatternList, "load patterns").FindIndex(p => p.Items![0].Text == pattern) + 1;
        return index > 0 ? index : throw new InvalidDataException($"The model has no load pattern {pattern}.");
    }

    static void SetDoubles(List<Value> fields, params (int Index, double Value)[] values)
    {
        foreach (var (i, v) in values) SetDouble(fields[i], v);
    }

    static Value DoubleValue(double d)
    {
        var v = new Value { Kind = Kind.Double };
        SetDouble(v, d);
        return v;
    }

    static Value Named(Value record, string? name) => new() { Kind = record.Kind, Name = name, Class = record.Class, Format = record.Format, FileFormat = record.FileFormat, Items = record.Items };

    /// <summary>A record of a class and format with every field as the layout reads it, 0 or empty: only for records the
    /// series showed in full, whose fields other than the ones set were all 0 or empty.</summary>
    Value Blank(string cls, int format)
    {
        // An older ETABS file's record is made with the places that version has (Ahmed 2027-01-02: saved in the version it has).
        var own = Model.WrittenFormat(cls, format) ?? throw NoTemplate($"{cls} as this version keeps it");
        var fields = Model.Layouts.Of(cls, own, Model.Version) ?? throw NoTemplate($"the layout of {cls} format {own}");
        return new Value { Kind = Kind.Record, Class = cls, Format = format, FileFormat = own == format ? null : own, Items = BlankFields(fields) };
    }

    /// <summary>A record as the program writes it when a definition is first made, from Seeds/defaults-etabs.txt (learnt
    /// from the program's own saves; fields not listed are 0), with a new GUID.</summary>
    Value Seeded(string cls, int format)
    {
        var key = $"{cls}@{format}";
        var record = Blank(cls, format);
        var lines = Defaults.Value.Where(l => l.Record == key).ToList();
        if (lines.Count == 0) throw NoTemplate($"the program's defaults of {key}");
        foreach (var (_, path, text) in lines)
        {
            var v = record;
            Value? parent = null;
            var slot = -1;
            foreach (var step in path.Split('/'))
            {
                if (v.Absent) break; // a default of a field this version has not
                if (step.Contains('@'))
                {
                    // A record inside the record: made blank where the field has none yet.
                    var at = step.Split('@');
                    if (v.Class != at[0] && parent is not null)
                    {
                        var nested = Blank(at[0], int.Parse(at[1], CultureInfo.InvariantCulture));
                        v = new Value { Kind = v.Kind, Name = v.Name, Class = nested.Class, Format = nested.Format, FileFormat = nested.FileFormat, Items = nested.Items };
                        parent.Items![slot] = v;
                    }
                    continue;
                }
                var i = int.TryParse(step, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : v.Items?.FindIndex(f => f.Name == step) ?? -1;
                if (i < 0 || v.Items is null || i >= v.Items.Count) throw NoTemplate($"the field {path} of {key}");
                (parent, slot, v) = (v, i, v.Items[i]);
            }
            if (v.Absent) continue;
            if (text.StartsWith('"')) SetText(v, text.Trim('"'));
            else if (v.Kind is Kind.Double) SetDouble(v, double.Parse(text, CultureInfo.InvariantCulture));
            else v.Number = long.Parse(text, CultureInfo.InvariantCulture);
        }
        NewGuids(record);
        if (record.Field("Guid") is { } g) SetText(g, Guid.NewGuid().ToString("D"));
        return record;
    }

    static readonly Lazy<List<(string Record, string Path, string Value)>> Defaults = new(() =>
    {
        using var stream = typeof(EdbEdits).Assembly.GetManifestResourceStream("defaults-etabs.txt") ?? throw new InvalidOperationException("The defaults list defaults-etabs.txt is missing.");
        using var reader = new StreamReader(stream);
        var list = new List<(string, string, string)>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split(' ', 3);
            list.Add((parts[0], parts[1], parts[2]));
        }
        return list;
    });

    List<Value> BlankFields(IReadOnlyList<Field> fields)
    {
        var list = new List<Value>();
        foreach (var f in fields)
        {
            switch (f.Kind)
            {
                case Kind.Named: list.AddRange(BlankFields(Model.Layouts.Of(f.Name!, 0, Model.Version)!)); break;
                case Kind.Since or Kind.Before:
                    if ((Model.Version >= f.Size) == (f.Kind == Kind.Since)) list.Add(new Value { Kind = Kind.Group, Name = f.Name, Items = BlankFields(f.Items!) });
                    break;
                case Kind.Double: list.Add(new Value { Kind = f.Kind, Name = f.Name, Bytes = new byte[8] }); break;
                case Kind.Single: list.Add(new Value { Kind = f.Kind, Name = f.Name, Bytes = new byte[4] }); break;
                case Kind.Text: list.Add(new Value { Kind = f.Kind, Name = f.Name, Bytes = [] }); break;
                case Kind.Raw: list.Add(new Value { Kind = f.Kind, Name = f.Name, Bytes = new byte[f.Size + f.Pad], Pad = f.Pad }); break;
                // A block whose lists are all left out: each list is its 0 byte.
                case Kind.RawWithLists: list.Add(new Value { Kind = Kind.Raw, Name = f.Name, Bytes = new byte[f.Size] }); break;
                case Kind.Absent: list.Add(RecordReader.NotThere(f.Items![0])); break;
                case Kind.Aside: (list[^1].After ??= []).AddRange(BlankFields(f.Items!)); break;
                case Kind.ListNoFlag: list.Add(new Value { Kind = f.Kind, Name = f.Name, Items = [] }); break;
                case Kind.Group: list.Add(new Value { Kind = f.Kind, Name = f.Name, Items = BlankFields(f.Items!) }); break;
                case Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.List or Kind.Record or Kind.Table: list.Add(new Value { Kind = f.Kind, Name = f.Name }); break;
                // An optional value that is not there (the program writes 0), as a section designer shape's steel record has (V03).
                case Kind.Present or Kind.Overwritten: list.Add(new Value { Kind = f.Kind, Name = f.Name }); break;
                // The fields after a count of 0 are not there (a beam without web openings).
                case Kind.Otherwise when list.Count > 0 && list[^1].Kind == Kind.Int32: list.Add(new Value { Kind = f.Kind, Name = f.Name }); break;
                // The fields that stand in for an optional value that is not there (a wall's leg materials without legs).
                case Kind.Otherwise when list.Count > 0 && list[^1] is { Kind: Kind.Present, Items: null }: list.Add(new Value { Kind = f.Kind, Name = f.Name, Items = BlankFields(f.Items!) }); break;
                default: throw NoTemplate($"a blank field of kind {f.Kind}");
            }
        }
        return list;
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>The shapes file's list at that place (empty with none): where a record is copied from when the model has
    /// none of its kind, as in a new model saved into the program's own generic file once that file's objects are deleted
    /// (Ehab 2026-12-07: the first new column found no joint to copy).</summary>
    List<Value> ShapesList(int section, int index) => shapes is null && Bare ? Firsts(section, index)
        : shapes?.Section(section).Items is { } items && index < items.Count && items[index].Kind is Kind.List or Kind.ListNoFlag ? items[index].Items ?? [] : [];

    /// <summary>The same list of ETABS's own new model, for a file of ETABS where nothing of its own can be copied (a verification model of one
    /// beam whose joints all carry loads; Ahmed 2027-01-02: no refused saves); empty for a SAFE file.</summary>
    List<Value> Firsts(int section, int index) => !TakesSeeds ? [] : firsts.TryGetValue((section, index), out var own) ? own : firsts[(section, index)] = SeedList($"list-{section}-{index}");

    /// <summary>Whether this is a file of this ETABS that had no beam or column when it was opened (a blank one, or one of joints or
    /// areas alone): its first object is copied from ETABS's own new model, as the Engine's new model is from its start file
    /// (refused "nothing to copy" till Ahmed's ask of 2026-12-31).</summary>
    bool Bare => bare ??= TakesSeeds && Model.Section(ObjectsSection).Items is { } l && l.Count > FrameList && l[FrameList].Items is not { Count: > 0 };
    bool? bare;
    readonly Dictionary<(int, int), List<Value>> firsts = [];
    const int FirstsStories = 3; // two stories and the base, in ETABS's own new model

    /// <summary>The story of the shapes file a template for <paramref name="story"/> of the model is looked for on: the same
    /// place counted from the base (stories are numbered from the top, the base last).</summary>
    int ShapesStory(int story, int modelBase)
    {
        var shapesBase = shapes is not null ? StoriesOf(shapes).Count : Bare ? FirstsStories : 0;
        return Math.Max(1, shapesBase - (modelBase - story));
    }

    List<Value> List(int section, int index, string what)
    {
        var items = Model.Section(section).Items;
        if (items is null || index >= items.Count || items[index].Kind is not (Kind.List or Kind.ListNoFlag))
            throw new InvalidDataException($"Section {section} has no list of {what} where the program keeps it.");
        // A new model's file, its objects just taken out, has lists with nothing left in them: started again (SAFE 20.1 keeps
        // an emptied list as none at all; a new SAFE model, 2026-12-23).
        if (shapes is not null) items[index].Items ??= [];
        // An ETABS or SAFE file with no area, or no frame, has no list of them at all: an empty one until it is written, where it stays none
        // unless something came in (a beam deleted, or a first floor drawn, in a model of beams alone: Ahmed 2026-12-31).
        else if (section == ObjectsSection && index is ShellList or FrameList or JointList || !IsSafeFile && section == BaysSection && TakesSeeds) Model.Started(items[index]);
        return items[index].Items ?? throw NoTemplate(what);
    }

    List<Value> Bays()
    {
        // A SAFE 20.1 model of columns and slabs has no beam bay list yet: SAFE 20.1 started one with its first beam (its
        // own save 02, Ehab 2026-12-06).
        if (IsSafe20 && Model.Section(BaysSection).Items is { } items && items.Count > BeamBayList && items[BeamBayList].Kind == Kind.List && items[BeamBayList].Items is null)
            items[BeamBayList].Items = [];
        return List(BaysSection, BeamBayList, "beam bays");
    }
    // SAFE 20.1's section 3 holds eight lists, as ETABS 19.04's, and keeps its floor bays in the seventh (its own save 03
    // of a slab, Ehab 2026-12-06), where ETABS 23.2 has them in the eighth.
    List<Value> FloorBays()
    {
        // The last floor's delete takes ETABS's list out; a floor drawn again in the same save starts it again.
        if (!IsSafe20 && Model.Section(BaysSection).Items is { } lists && lists.Count > FloorBayList && lists[FloorBayList] is { Kind: Kind.List, Items: null } none) none.Items = [];
        return List(BaysSection, IsSafe20 ? Safe20FloorBayList : FloorBayList, "floor bays");
    }
    const int Safe20FloorBayList = 6;

    /// <summary>The stories of the model's one tower, top first, as joints and frames number them (1-based).</summary>
    List<Value> Stories() => StoriesOf(Model);

    /// <summary>A story's elevation in the file as it stands, or null when it has no such story yet.</summary>
    public double? LevelOf(string story) => Stories().Find(s => s.Field("Name")?.Text == story)?.Field("Elevation")?.Double;

    static List<Value> StoriesOf(ProgramModel model)
    {
        var towers = TowerRecords.TowersOf(model.Section(1));
        if (towers.Count == 0) throw NoTemplate("the tower's stories");
        // A model made in an older version can end its list with an empty story named ~NothingString~ below the base
        // (Ahmed's run copy, 2026-12-05); ETABS leaves it as it is, so it is not one of the model's stories.
        // Several towers: one list, the first tower's top first (TowerRecords). A change of it has to reach the tower's own (OwnStories).
        return towers.Count == 1 ? TowerRecords.StoriesOf(towers[0]) : [.. towers.SelectMany(TowerRecords.StoriesOf)];
    }

    static int StoryAt(List<Value> stories, double z)
    {
        var index = stories.FindIndex(s => Math.Abs(s.Field("Elevation")!.Double - z) <= 1e-9 * Math.Max(1, Math.Abs(z))) + 1;
        if (index == 0) throw Refused($"a joint at z = {N(z)}, which is not a story level");
        return index;
    }

    /// <summary>Two lengths the writer takes as one place.</summary>
    internal static bool SamePlace(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b));

    static Value? PointAt(List<Value> points, double x, double y, double dz = 0) => points.FirstOrDefault(p =>
        Math.Abs(p.Field("X")!.Double - x) <= 1e-9 * Math.Max(1, Math.Abs(x)) && Math.Abs(p.Field("Y")!.Double - y) <= 1e-9 * Math.Max(1, Math.Abs(y))
        && Math.Abs(p.Field("DZ")!.Double - dz) <= 1e-9 * Math.Max(1, Math.Abs(dz)));

    /// <summary>Gives a plan point another name, when the file still has it and no point has the new name.</summary>
    public void RenamePlanPoint(string from, string to)
    {
        var points = List(BaysSection, PointNameList, "plan points");
        if (points.Any(p => p.Field("Name")?.Text == to) || points.FirstOrDefault(p => p.Field("Name")?.Text == from) is not { } point) return;
        SetText(point.Field("Name")!, to);
        Changed();
    }

    /// <summary>The plan point a joint stands on (its field holds the point's number from 1).</summary>
    Value PlanPoint(Value joint) => List(BaysSection, PointNameList, "plan points")[(int)joint.Items![JNumber].Number - 1];

    int AppendPoint(List<Value> points, double x, double y, string name, double dz = 0)
    {
        var template = points.LastOrDefault(p => Is(p, "PointName", 1) && p.Field("DZ")!.Double == 0)
            ?? ShapesList(BaysSection, PointNameList).LastOrDefault(p => Is(p, "PointName", 1) && p.Field("DZ")!.Double == 0) ?? throw NoTemplate("a plan point");
        var point = Fresh(template);
        SetText(point.Field("Name")!, name);
        // Field 11 is 0 on a new plan point (R01 of Ahmed's run copy, where the point copied held 1).
        if (point.Items![11].Kind is Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64) point.Items[11].Number = 0;
        SetDouble(point.Field("X")!, x);
        SetDouble(point.Field("Y")!, y);
        if (dz != 0) SetDouble(point.Field("DZ")!, dz);
        points.Add(point);
        return points.Count;
    }

    Value FrameTemplate(List<Value> frames, int section)
    {
        // A null line has a beam's kind too, but its label is in a list of its own: a beam copied from one read back as "#23"
        // (SAFE 22.7's B1-060001, whose every beam has a load and whose null lines have none, 2026-12-23).
        bool Plain(Value f) => Is(f, "Frame", 17) && f.Items![FKind].Number == BeamKind && f.Field("Kind2")?.Number != NullLineKind2 && f.Items[FModifier].Class is null && f.Items[FOffset].Class is null
            && f.Items[FRebarRatio].Class is null && f.Items[FPointLoads].Items is null && f.Items[FLoads].Items is null && f.Items[FLoads2].Items is null
            && f.Items[FJoints].Items?.Count == 2 && f.Items[FCurve].Class == "CurveData";
        return frames.LastOrDefault(f => Plain(f) && f.Items![FSection].Number == section) ?? frames.LastOrDefault(Plain)
            ?? (IsSafe20 ? Safe20BeamFromColumn(frames) ?? Safe20BareBeam(frames) : null)
            ?? (IsSafe227 ? BareBeam(frames) : null)
            ?? ShapesList(ObjectsSection, FrameList).LastOrDefault(f => Plain(f) && f.Items![FSection].Number == section) ?? ShapesList(ObjectsSection, FrameList).LastOrDefault(Plain)
            // A new SAFE model's first beam: the file has no frame yet, so the start file's own column or beam is the pattern (Ahmed 2027-01-01).
            ?? (IsSafe20 ? Safe20BeamFromColumn(ShapesList(ObjectsSection, FrameList)) ?? Safe20BareBeam(ShapesList(ObjectsSection, FrameList)) : null)
            ?? (IsSafe227 ? BareBeam(ShapesList(ObjectsSection, FrameList)) : null)
            ?? Firsts(ObjectsSection, FrameList).LastOrDefault(Plain)
            ?? throw NoTemplate("a beam with no loads, modifiers or offsets");
    }

    /// <summary>In a SAFE 22.7 model whose every beam has something assigned (Model-A: temperature on all): the last beam
    /// without it, each of those fields as ETABS keeps it on a beam with nothing assigned.</summary>
    static Value? BareBeam(List<Value> frames)
    {
        if (frames.LastOrDefault(f => Is(f, "Frame", 17) && f.Items![FKind].Number == BeamKind && f.Field("Kind2")?.Number != NullLineKind2 && f.Items[FJoints].Items?.Count == 2 && f.Items[FCurve].Class == "CurveData") is not { } like) return null;
        var bare = like.Clone();
        foreach (var at in new[] { FModifier, FOffset, FRebarRatio, FPointLoads, FLoads, FLoads2 })
            bare.Items![at] = new Value { Kind = bare.Items[at].Kind, Name = bare.Items[at].Name };
        return bare;
    }

    /// <summary>In a SAFE 20 model with beams and no column (a floor ETABS exported, SAFE 20.3's real model): the last beam without what is
    /// assigned to it. Modifiers, offsets and rebar ratio stand 8 fields earlier than ETABS 23.2's, and three load lists from 137.</summary>
    Value? Safe20BareBeam(List<Value> frames)
    {
        if (frames.LastOrDefault(f => Is(f, "Frame", Safe20Frame) && f.Items![FKind].Number == BeamKind && f.Field("Kind2")?.Number != NullLineKind2 && f.Items[FJoints].Items?.Count == 2 && f.Items[FCurve].Class == "CurveData") is not { } like) return null;
        var bare = like.Clone();
        foreach (var name in new[] { "Modifier", "Offset", "RebarRatio", "PointLoads", "Loads", "TemperatureLoads" })
            if (bare.Field(name) is { } field) bare.Items![bare.Items.IndexOf(field)] = new Value { Kind = field.Kind, Name = field.Name };
        return bare;
    }

    /// <summary>SAFE 20.1's first beam bay, as its column bays are but on one level (its own save 02: B1, JStoryDelta 0).
    /// AddFrame names it, places it and leaves it selected.</summary>
    Value? Safe20BeamBay()
    {
        if (!IsSafe20) return null;
        var column = List(BaysSection, ColumnBayList, "column bays").Concat(ShapesList(BaysSection, ColumnBayList)).LastOrDefault(b => Is(b, "LineBay", 1) && b.Items![6].Number == 1);
        if (column is null) return null;
        var bay = column.Clone();
        bay.Items![6].Number = 0;
        return bay;
    }

    /// <summary>A SAFE 20.1 beam made from one of its columns, as SAFE 20.1 itself drew one in a model of columns and
    /// slabs only (its own save 02, Ehab 2026-12-06: beam 17 beside column 16). The two differ in the kind (5 and 2), field
    /// 11 (1), field 14 (1), field 15 (0), output stations by spacing, the curve's two end flags, field 56's fourth number
    /// (0), field 120 (0), no frame numbering, and no creep rebar ratio record; AddFrame then sets the beam's place.</summary>
    /// <summary>A column in SAFE 20.1's own file, as SAFE 20.1 saved one drawn below a slab (safe20-edits3/01, Ehab
    /// 2026-12-06): a copy of the last plain column with a new plan point, column bay and two joints. The column copied
    /// loses its rebar ratio and what the analysis filled in; its joints lose their punching results and are pinned at the
    /// base, as SAFE 20.1 gives them.</summary>
    string Safe20AddColumn(double x, double y, double zBottom, double zTop, string section, string? name)
    {
        bool columnBaysOn(long p) => List(BaysSection, ColumnBayList, "column bays").Any(b => b.Items![4].Number == p && b.Items[5].Number == p);
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var points = List(BaysSection, PointNameList, "plan points");
        var stories = Stories();
        int bottom = StoryAt(stories, zBottom), top = StoryAt(stories, zTop);
        if (top != bottom - 1) throw Refused("a column over more or less than one story; SAFE 20.1's save added one from a level to the next");
        // A column on a plan point the file has already (a slab's corner): SAFE 23.01's own files hold such columns (Model-A
        // ...062530: 7 of its 13 columns stand on floor corners), the point and the joint on it shared, the joint's lists of
        // connected objects holding the column too, as a floor drawn on joints the file has takes them (Ahmed 2026-12-17).
        var existing = PointAt(points, x, y);
        // On a column line the file has, on a story where nothing stands on it: the same bay and label, as ETABS keeps a
        // column line over its stories (a story added over SAFE's one; no SAFE save shows it, Ahmed 2026-12-23).
        var line = existing is null ? 0 : List(BaysSection, ColumnBayList, "column bays").FindIndex(b => Is(b, "LineBay", 1) && b.Items![4].Number == points.IndexOf(existing) + 1 && b.Items[5].Number == b.Items[4].Number && b.Items[6].Number == 1) + 1;
        // A column over several stories there has a bay of its own (story delta 2 or more), so a one-story column beside it
        // gets a new one: the Engine's Divide at story levels adds the pieces before the long one goes.
        var here = existing is null ? 0 : points.IndexOf(existing) + 1;
        var above = here > 0 && line == 0 && columnBaysOn(here);
        if (above && List(BaysSection, ColumnBayList, "column bays").Any(b => b.Items![4].Number == here && b.Items[5].Number == here && b.Items[6].Number < 2)
            || line > 0 && frames.Any(f => f.Items![FKind].Number == ColumnKind && f.Items[FBay].Number == line && f.Items[FStory].Number == top)) throw Refused("a column on a plan point that has a column already");
        var sectionIndex = SectionIndex(section);
        name ??= FirstFreeNumber(frames, FName);
        Unique(frames, FName, name, "frame");
        var template = frames.LastOrDefault(f => Is(f, "Frame", Safe20Frame) && f.Items![FKind].Number == ColumnKind && f.Items[FCurve].Class == "CurveData"
            && f.Items[FJoints].Items is { Count: 2 } && f.Items[Safe20FramePointLoads].Items is null && f.Items[Safe20FrameLoads].Items is null && f.Items[FModifier - 8].Class is null)
            ?? ShapesList(ObjectsSection, FrameList).LastOrDefault(f => Is(f, "Frame", Safe20Frame) && f.Items![FKind].Number == ColumnKind && f.Items[FCurve].Class == "CurveData"
                && f.Items[FJoints].Items is { Count: 2 } && f.Items[Safe20FramePointLoads].Items is null && f.Items[Safe20FrameLoads].Items is null && f.Items[FModifier - 8].Class is null)
            ?? FirstColumn(frames, Safe20Frame) ?? throw NoTemplate("a column with nothing assigned");
        var columnBays = List(BaysSection, ColumnBayList, "column bays");
        var bayTemplate = columnBays.LastOrDefault(b => Is(b, "LineBay", 1) && b.Items![4].Number == b.Items[5].Number)
            ?? ShapesList(BaysSection, ColumnBayList).LastOrDefault(b => Is(b, "LineBay", 1) && b.Items![4].Number == b.Items[5].Number) ?? FirstColumnBay() ?? throw NoTemplate("a column bay");
        var point = existing is not null ? points.IndexOf(existing) + 1 : AppendPoint(points, x, y, PointName(points));
        points[point - 1].Field("Selected")!.Number = 1;
        var bay = Fresh(bayTemplate);
        if (line == 0) SetText(bay.Items![1], BayLabel(columnBays, "C"));
        bay.Items![4].Number = point;
        bay.Items[5].Number = point;
        bay.Items[6].Number = 1;
        bay.Field("Selected")!.Number = 1;
        if (above) NotProven($"column {name} on the plan point of a column over several stories");
        if (line == 0) columnBays.Add(bay);
        else
        {
            if (NewLabel is { Length: > 0 } wanted && columnBays[line - 1].Items![1].Text != wanted) throw Refused($"column label {wanted} on column line {columnBays[line - 1].Items![1].Text}");
            NewLabel = null;
            NotProvenIn227($"column {name} on a column line that has one on another story");
        }
        var frameNumber = frames.Count + 1;
        var ends = new List<int>();
        var tj = template.Items![FJoints].Items!;
        // The copied column's joints are those of the file it is in: a new model's first column is copied from the start file.
        // The first column of a file that has none: two of the file's own free joints made a column's (EdbEdits.FirstOfKind.cs).
        var theirs = frames.Contains(template) ? joints : ShapesList(ObjectsSection, JointList);
        var baseLevel = stories.Count;
        var likes = theirs.Count > 0 && (frames.Contains(template) || shapes is not null) ? new[] { theirs[(int)tj[0].Number - 1], theirs[(int)tj[1].Number - 1] }
            : [.. new[] { bottom, top }.Select(level => JointOfColumnAlone(joints, level == baseLevel) ?? throw NoTemplate("a joint with something connected"))];
        foreach (var (story, z, like) in new[] { (bottom, zBottom, likes[0]), (top, zTop, likes[1]) })
        {
            if (existing is not null && joints.FirstOrDefault(j => j.Items![JNumber].Number == point && j.Items[JStory].Number == story) is { } held)
            {
                Connect(held, FrameObject, frameNumber);
                ends.Add(joints.IndexOf(held) + 1);
                if (story == baseLevel) LastColumnBase = held.Items![JName].Text;
                continue;
            }
            var joint = Fresh(like);
            var f = joint.Items!;
            // A new joint's punching record holds no design yet: the base joint's, which has none, with its field 197 of
            // item 46 at 0, as SAFE 20.1 saved them (safe20-edits3/01).
            if (story != bottom) { f[JPunch] = likes[0].Items![JPunch].Clone(); NewGuids(f[JPunch]); NoSafePunching(joint); }
            if (f[JPunch].Items is { Count: 51 } fresh && fresh[46].Items is { Count: > 197 } p46 && p46[197].Kind is Kind.Byte or Kind.Int32) p46[197].Number = 0;
            SetText(f[JName], FirstFreeNumber(joints, JName));
            f[JNumber].Number = point;
            f[JStory].Number = story;
            foreach (var (i, v) in new[] { (JX, x), (JY, y), (JZ, z), (JX2, x), (JY2, y), (JZ2, z) }) SetDouble(f[i], v);
            foreach (var k in new[] { 29, 30, 32, 47, 50 })
                if (f[k].Kind == Kind.Double) SetDouble(f[k], 0);
                else if (f[k].Kind is Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64) f[k].Number = 0;
            if (joint.Field("Flags") is { } flags) flags.Number = 7;
            if (f[JPunch].Items is { Count: 51 } punch)
            {
                foreach (var k in new[] { 4, 22, 23, 24, 26, 27, 28, 33 })
                    if (punch[k].Kind == Kind.Double) SetDouble(punch[k], 0); else if (punch[k].Kind is Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64) punch[k].Number = 0;
                if (f[JPunch].Field("Index") is { } index) index.Number = 0;
            }
            Connections(joint).Numbers.Items![0].Number = frameNumber;
            if (story == baseLevel && f[JRestraint].Items is { } restraint && restraint[2].Items is { Count: 6 } dofs)
            {
                for (var k = 0; k < 6; k++) dofs[k].Number = k < 3 ? 1 : 0;
                restraint[3].Number = 33;
            }
            joints.Add(joint);
            added.Add(joint);
            ends.Add(joints.Count);
            if (story == baseLevel) LastColumnBase = f[JName].Text;
        }
        var frame = template.Clone();
        NewGuids(frame);
        NoReleaseOrPier(frame); // the column copied can be a template's released one
        Safe20NewFrame(frame);
        var g = frame.Items!;
        SetText(g[FName], name);
        g[FBay].Number = line == 0 ? columnBays.Count : line;
        g[FStory].Number = top;
        // On a story added on top the copied column's first story flag is 0: SAFE 20.1 set it on the new column when it saved
        // our file again (safe20-not-proven-saved.FDB, Ehab 2026-12-23).
        if (top == 1 && g[FAt(127)].Items is { Count: > 0 } storyFlags) storyFlags[0].Number = 1;
        SetInts(g[FJoints], ends[0], ends[1]);
        GiveSection(g, sectionIndex);
        SetDouble(g[FLength], zTop - zBottom);
        SetDouble(g[14], 1);
        Zero(g[15]);
        var curve = g[FCurve].Items!;
        for (var k = 0; k < 2; k++) { SetDouble(curve[4].Items![k], x); SetDouble(curve[5].Items![k], y); SetDouble(curve[6].Items![k], k == 0 ? zBottom : zTop); }
        if (curve[8].Items is { Count: >= 2 } c8 && curve[9].Items is { Count: >= 2 } c9) { SetDouble(c8[0], 1); SetDouble(c9[1], 1); }
        if (g[56].Items is { Count: > 3 } f56 && f56[3].Kind == Kind.Double) SetDouble(f56[3], 0);
        Zero(g[120]);
        foreach (var n in new[] { "One", "Number" }) if (frame.Field(n) is { } v) Zero(v);
        if (frame.Field("RebarRatio") is { Class: not null } ratio) g[g.IndexOf(ratio)] = new Value { Kind = ratio.Kind, Name = ratio.Name };
        frames.Add(frame);
        Changed();
        return name;
    }

    Value? Safe20BeamFromColumn(List<Value> frames)
    {
        var column = frames.LastOrDefault(f => Is(f, "Frame", Safe20Frame) && f.Items![FKind].Number == ColumnKind && f.Items[FCurve].Class == "CurveData"
            && f.Items[FJoints].Items?.Count == 2 && f.Items[Safe20FramePointLoads].Items is null && f.Items[Safe20FrameLoads].Items is null && f.Items[FModifier - 8].Class is null);
        if (column is null) return null;
        var beam = column.Clone();
        Safe20NewFrame(beam);
        var f = beam.Items!;
        f[FKind].Number = BeamKind;
        f[FKind + 1].Number = 2;
        f[11].Number = 1;
        SetDouble(f[14], 1);
        Zero(f[15]);
        f[FStationsByLength].Number = 1;
        if (f[FCurve].Items is { } curve && curve.Count > 9 && curve[8].Items is { Count: >= 2 } c8 && curve[9].Items is { Count: >= 2 } c9) { SetDouble(c8[0], 1); SetDouble(c9[1], 1); }
        else return null;
        if (f[56].Items is { Count: > 3 } f56 && f56[3].Kind == Kind.Double) SetDouble(f56[3], 0);
        Zero(f[120]);
        foreach (var n in new[] { "One", "Number" }) if (beam.Field(n) is { } v) Zero(v);
        if (beam.Field("RebarRatio") is { Class: not null } ratio) f[f.IndexOf(ratio)] = new Value { Kind = ratio.Kind, Name = ratio.Name };
        return beam;
    }

    int SectionIndex(string name)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        var index = sections.FindIndex(s => s.Field("Name")?.Text == name) + 1;
        return index > 0 ? index : throw new InvalidDataException($"The model has no frame section {name}.");
    }

    /// <summary>A four-joint floor of another property of the same kind (no deck either, same field 40), for a floor of
    /// a property no floor uses yet (every-button test 2026-12-06: add_slabs with a new CPM-S180). Ahmed's run copy's
    /// 595 four-joint floors differ by property only in fields 27 and 29 (both the property's place), so the copy
    /// takes the new place in both.</summary>
    /// <remarks>A floor of the start file has a property of that file's list, not of this model's: looked up in the wrong list, a model's
    /// first floor was refused, "nothing to copy" (T4 to U1 of 2026-12-31).</remarks>
    Value? LikeFloor(List<Value> shells, int propertyIndex, ProgramModel? from = null)
    {
        if (Model.Section(PropertiesSection).Field("Shells")?.Items?.ElementAtOrDefault(propertyIndex - 1) is not { } want) return null;
        var props = (from ?? Model).Section(PropertiesSection).Field("Shells")?.Items;
        // A deck's floor has no slab design record and a slab's has one (A1 and A2 of refused-3): in ETABS each is copied from its own kind.
        bool Like(long index) => index > 0 && props?.ElementAtOrDefault((int)index - 1) is { } p && (!TakesSeeds || FloorType(p) == FloorType(want)) && (p.Field("Deck")?.Class is null) == (want.Field("Deck")?.Class is null)
            && p.Items?.ElementAtOrDefault(40)?.Number == want.Items?.ElementAtOrDefault(40)?.Number;
        var like = shells.LastOrDefault(s => Is(s, "Shell", ShellFormat) && s.Items![SKind].Number == FloorKind && s.Items[SNumPoints].Number == 4 && s.Items[17].Number == 0 && Like(s.Items[SProperty].Number));
        if (like is null) return null;
        var copy = Fresh(like);
        copy.Items![SProperty].Number = propertyIndex;
        copy.Items[SProperty2].Number = propertyIndex;
        return copy;
    }

    /// <summary>What a floor property is, as its record says: 1 a slab, 2 a deck, 3 a wall (field 4), and whether a slab is of planks (field 5).</summary>
    static (long Type, bool Plank) FloorType(Value property) => (property.Items![4].Number, property.Items[5].Number != 0);

    /// <summary>ETABS's own first floor of a slab, a deck or a plank, or its bay (Seeds/records-etabs.txt), for a file of this
    /// ETABS that has none to copy.</summary>
    Value? SavedFloor(string record, string key) => TakesSeeds ? Fresh(SeedRecord(record, key)) : null;

    /// <summary>The first floor of its kind in a file: ETABS's own plain floor with this property (A1 to A5 of refused-3,
    /// 2026-12-31). A deck's has no slab design record, a slab's and a plank's have one.</summary>
    Value? FirstFloor(int propertyIndex)
    {
        if (Model.Section(PropertiesSection).Field("Shells")?.Items?.ElementAtOrDefault(propertyIndex - 1) is not { } property) return null;
        var key = FloorType(property) switch { (1, false) => "slab", (1, true) => "plank", (2, _) => "deck", _ => null };
        return key is null ? null : FirstArea(key, propertyIndex);
    }

    Value? FirstArea(string key, int propertyIndex)
    {
        if (SavedFloor("Shell@30", key) is not { } floor) return null;
        floor.Items![SProperty].Number = propertyIndex;
        floor.Items[SProperty2].Number = propertyIndex;
        // The reinforcement of its hinges is the file's own rebar, by its place in the materials.
        var rebar = Model.Section(PropertiesSection).Items![0].Items?.FindIndex(m => m.Items is { Count: > 5 } f && f[5].Number == 6) + 1 ?? 0;
        foreach (var (field, index) in new[] { ("WallReinforcement", 3), ("Legs", 2) })
            if (floor.Field(field)?.Items is { } w) { w[index].Number = rebar; w[index + 1].Number = rebar; }
        return floor;
    }

    int ShellPropertyIndex(string name)
    {
        var shells = Model.Section(PropertiesSection).Field("Shells")?.Items ?? throw NoTemplate("the slab and wall property list");
        var index = shells.FindIndex(s => s.Field("Name")?.Text == name) + 1;
        return index > 0 ? index : throw new InvalidDataException($"The model has no slab or wall property {name}.");
    }

    /// <summary>A joint's list of connected objects: the kinds (2 a frame, 3 an area) and their 1-based numbers, sorted by
    /// kind and then number. The layouts read them as the last two lists of the joint's third punching record.</summary>
    static (Value Types, Value Numbers) Connections(Value joint)
    {
        var punch = joint.Items![JPunch];
        // SAFE writes the third result's two lists beside it, in the PunchResults record itself (layouts-safe.txt), as
        // fields 47 and 48: where SAFE 20.1's own saves of a new beam and slab added the joint's objects (Ehab 2026-12-06).
        if (Is(punch, "PunchResults", 2) && punch.Items!.Count == 51 && punch.Items[47].Kind == Kind.List && punch.Items[48].Kind == Kind.List)
            return (punch.Items[47], punch.Items[48]);
        if (!Is(punch, "PunchResults", 2) || punch.Items![44] is not { Class: "PunchResult", Format: 3 } last
            || last.Items![276].Kind != Kind.List || last.Items[277].Kind != Kind.List)
            throw NoTemplate($"joint {joint.Items[JName].Text}'s list of connected objects");
        return (last.Items[276], last.Items[277]);
    }

    readonly List<(Value Joint, Value Type, Value Number)> lonely = [];
    /// <summary>The joints this writer added (AddJoint), for what SAFE 20.1 does differently with a joint drawn before.</summary>
    readonly HashSet<Value> added = [];

    void Connect(Value joint, int type, int number)
    {
        var (types, numbers) = Connections(joint);
        // A joint with nothing connected (no lists at all) that a new column now stands on gets its lists as AddFrame gives
        // a beam's lone joint: of the kinds another joint's lists hold, and no longer a joint on its own (every-option
        // recount on Ahmed's run copy, 2026-12-21: 3D templates put a column on such a joint, 4788).
        if (types.Items is null && numbers.Items is null && !lonely.Any(l => l.Joint == joint))
        {
            var like = List(ObjectsSection, JointList, "joints").Concat(ShapesList(ObjectsSection, JointList)).Select(Connections)
                .FirstOrDefault(c => c.Types.Items is { Count: > 0 } && c.Numbers.Items is { Count: > 0 });
            if (like.Types is null) throw NoTemplate("a joint with something connected");
            types.Items = []; numbers.Items = [];
            lonely.Add((joint, like.Types.Items![0], like.Numbers.Items![0]));
            if (!IsSafe20 || added.Contains(joint)) joint.Items![JUserJoint].Number = 0;
        }
        if (types.Items is { Count: 0 } && lonely.FirstOrDefault(l => l.Joint == joint) is { Joint: not null } l)
        {
            types.Items.Add(Int(l.Type, type));
            numbers.Items!.Add(Int(l.Number, number));
            joint.Items![JConnected].Number = 1;
            return;
        }
        if (types.Items is null || numbers.Items is null || types.Items.Count != numbers.Items.Count) throw NoTemplate($"joint {joint.Items![JName].Text}'s connected objects");
        var at = 0;
        while (at < types.Items.Count && (types.Items[at].Number < type || (types.Items[at].Number == type && numbers.Items[at].Number < number))) at++;
        types.Items.Insert(at, Int(types.Items[0], type));
        numbers.Items.Insert(at, Int(numbers.Items[0], number));
        joint.Items![JConnected].Number = types.Items.Count;
    }

    static void Disconnect(Value joint, int type, int number)
    {
        var (types, numbers) = Connections(joint);
        var at = types.Items?.FindIndex(t => t.Number == type) ?? -1;
        while (at >= 0 && at < types.Items!.Count && !(types.Items[at].Number == type && numbers.Items![at].Number == number)) at++;
        if (at < 0 || at >= types.Items!.Count) throw new InvalidDataException($"Joint {joint.Items![JName].Text} does not list object {type} {number}.");
        if (types.Items.Count == 1) throw Refused($"leaving joint {joint.Items![JName].Text} with nothing connected");
        types.Items.RemoveAt(at);
        numbers.Items!.RemoveAt(at);
        joint.Items![JConnected].Number = types.Items.Count;
    }

    /// <summary>A straight CurveData from one end to the other: its X, Y and Z lists hold the two ends.</summary>
    /// <summary>A straight frame made a circular arc through (x, y, z), as F1's CPM-CB1 (ETABS 23.2 Ultimate, 2026-12-14):
    /// its CurveData's type 0 -> 1, point count 2 -> 3, the arc's point after the two ends; nothing else in the record.</summary>
    public void SetFrameCircularCurve(string frame, double x, double y, double z)
    {
        var ends = FrameCurveEnds(frame);
        SetFrameCurve(frame, 1, [ends[0], ends[1], [x, y, z]]);
    }

    /// <summary>The CurveData type numbers ETABS 23.2 saves (F1 circular 1; G06a multilinear 2, G06b spline 4 with tension 0).</summary>
    public static readonly Dictionary<string, int> CurveTypes = new() { ["Circular Curve"] = 1, ["Multilinear Curve"] = 2, ["Bezier Curve"] = 3, ["Spline Curve"] = 4 };

    double[][] FrameCurveEnds(string frame)
    {
        var c = Find(List(ObjectsSection, FrameList, "frames"), FName, frame, "frame", "Frame", 17).Items![FCurve];
        if (!Is(c, "CurveData", 1) || c.Items![0].Number != 0 || c.Items[4].Items is not { Count: >= 2 }) throw Refused($"a curve on frame {frame}, which is not a straight frame of two points");
        return [.. Enumerable.Range(0, 2).Select(i => new[] { c.Items[4].Items![i].Double, c.Items[5].Items![i].Double, c.Items[6].Items![i].Double })];
    }

    /// <summary>A straight frame made a curve of a type CurveTypes names, its points as the record keeps them: for a circular
    /// arc the I end, the J end and the arc's point (F1); for a multilinear or spline curve I, the inner points, J (G06a,
    /// G06b: B1 through (3000, 500)). Type, point count and the three lists of x, y and z change; nothing else.</summary>
    public void SetFrameCurve(string frame, int type, IReadOnlyList<double[]> points, double tension = 0)
    {
        var f = Find(List(ObjectsSection, FrameList, "frames"), FName, frame, "frame", "Frame", FrameFormat).Items!;
        var curve = f[FCurve];
        if (!Is(curve, "CurveData", 1) || curve.Items![4].Items is not { Count: >= 2 }) throw Refused($"a curve on frame {frame}, whose record is not as the program keeps it");
        // A Bezier curve (type 3): I, two control points, J (G06c, 2026-12-14); a longer one is not seen.
        if (type is not (1 or 2 or 3 or 4) || points.Count < 3 || type == 1 && points.Count != 3) throw Refused($"a curve of type {type} through {points.Count} points on frame {frame}");
        if (type == 3 && points.Count != 4) NotProven($"a Bezier curve of {points.Count} points on frame {frame}");
        PutCurve(curve, type, points, tension);
        Changed();
    }

    /// <summary>A floor's edge (1 from corner 1 to 2, ...) made a curve, as ETABS 23.2 Ultimate saved G05 (2026-12-14: F1's
    /// edge 1 a circular arc through (3000, -1000), the point's z as given, 0): the edge's CurveData as a frame's.</summary>
    public void SetAreaEdgeCurve(string area, int edge, int type, IReadOnlyList<double[]> points, double tension = 0)
    {
        var f = FindArea(area).Items!;
        if (f[SCurves].Items is not { } edges || edge < 1 || edge > Math.Min(edges.Count, f[SNumPoints].Number)) throw Refused($"edge {edge} of area {area}");
        var curve = edges[edge - 1];
        if (!Is(curve, "CurveData", 1) || curve.Items![4].Items is not { Count: >= 2 }) throw Refused($"edge {edge} of area {area}, whose record is not as the program keeps it");
        if (type is not (1 or 2 or 3 or 4) || points.Count < 3 || type == 1 && points.Count != 3) throw Refused($"a curve of type {type} through {points.Count} points on edge {edge} of area {area}");
        if (type == 3) NotProven($"a Bezier curve on edge {edge} of area {area}");
        PutCurve(curve, type, points, tension);
        Changed();
    }

    static void PutCurve(Value curve, int type, IReadOnlyList<double[]> points, double tension = 0)
    {
        curve.Items![0].Number = type;
        PutTension(curve, type == 4 ? tension : 0);
        curve.Items[3].Number = points.Count;
        for (var axis = 0; axis < 3; axis++)
        {
            var list = curve.Items[4 + axis].Items!;
            var template = list[0];
            list.Clear();
            foreach (var p in points) { var v = template.Clone(); SetDouble(v, p[axis]); list.Add(v); }
        }
    }

    static void StraightCurve(Value curve, double x1, double y1, double z1, double x2, double y2, double z2)
    {
        StraightenTemplate(curve);
        if (!Is(curve, "CurveData", 1) || curve.Items![4].Items?.Count != 2 || curve.Items[5].Items?.Count != 2 || curve.Items[6].Items?.Count != 2)
            throw NoTemplate("a straight curve with two ends");
        SetDouble(curve.Items[4].Items![0], x1); SetDouble(curve.Items[4].Items![1], x2);
        SetDouble(curve.Items[5].Items![0], y1); SetDouble(curve.Items[5].Items![1], y2);
        SetDouble(curve.Items[6].Items![0], z1); SetDouble(curve.Items[6].Items![1], z2);
    }

    /// <summary>A level beam's local axes as the program keeps them, a 3 x 3 table whose columns are axes 1, 2 and 3:
    /// 1 along the beam, 2 up, 3 = 1 x 2 (the series: (1, -0, 0, 0, 0, -1, 0, 1, 0) along X, with the -0).</summary>
    static void BeamAxes(Value table, double cx, double cy)
    {
        if (table.Kind != Kind.Table || table.Items?.Count != 9 || table.Rows != 3 || table.Columns != 3) throw NoTemplate("a frame's local axes");
        // Axis 3 = axis 1 x Z, axis 2 = axis 3 x axis 1, worked as the program does so the signs of zeros match.
        double ax = cy * 1 - 0 * 0, ay = 0 * 0 - cx * 1, az = cx * 0 - cy * 0;
        double bx = ay * 0 - az * cy, by = az * cx - ax * 0, bz = ax * cy - ay * cx;
        var nb = Math.Sqrt(bx * bx + by * by + bz * bz);
        bx /= nb; by /= nb; bz /= nb;
        double[] m = [cx, bx, ax, cy, by, ay, 0, bz, az];
        for (var k = 0; k < 9; k++) SetDouble(table.Items[k], m[k]);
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
        if (list.Any(v => v.Items?[field].Text == name)) throw Refused($"a second {what} named {name}");
    }

    /// <summary>The next free number name (the program names new objects one past the highest number).</summary>
    static string NextNumber(List<Value> list, int field)
    {
        long max = 0;
        foreach (var v in list)
            if (long.TryParse(v.Items?[field].Text, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) max = Math.Max(max, n);
        return (max + 1).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The next bay label for a prefix (B13 after B12, F2 after F1).</summary>
    static string NextLabel(List<Value> bays, string prefix)
    {
        // The lowest number free after the prefix, as ETABS names a new bay (Ahmed's run copy R02, 2026-12-05: column bay
        // C114, the first gap below C375). With no gap it is one past the highest (B13 after B12, series 2).
        var used = new HashSet<long>();
        foreach (var b in bays)
        {
            var label = b.Items![1].Text;
            if (label.StartsWith(prefix, StringComparison.Ordinal) && long.TryParse(label.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                used.Add(n);
        }
        long next = 1;
        while (used.Contains(next)) next++;
        return prefix + next.ToString(CultureInfo.InvariantCulture);
    }

    static bool Is(Value v, string cls, int format) => v.Class == cls && v.Format == format && v.Items is not null;

    /// <summary>A copy of a record the program wrote, with a new GUID in every field named Guid in it (the program gave
    /// the new frame's hinge, the new slab's design records, the new section's code records new GUIDs too).</summary>
    static Value Fresh(Value template)
    {
        var copy = template.Clone();
        NewGuids(copy);
        EdbSafeValues.NoDropPanel(copy); // a new section of SAFE's never takes the drop panel or design flange of the one copied
        if (copy.Class == "Joint")
        {
            NoSafePunching(copy);
            NoAssignmentsOfCopiedJoint(copy);
        }
        if (copy.Class == "Frame") NoOverwrites(copy); // DesignOverwrites.cs
        if (copy.Class == "Shell") foreach (var rib in new[] { "RibX", "RibY" }) if (copy.Field(rib) is { } at) SetDouble(at, 0); // the rib location of the floor copied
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

    static void Zero(Value v)
    {
        if (v.Kind == Kind.Double) SetDouble(v, 0);
        else if (v.Kind is Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64) v.Number = 0;
    }

    static Value Int(Value like, long n) => new() { Kind = like.Kind, Name = like.Name, Number = n };

    static void SetInts(Value list, params long[] values)
    {
        if (list.Kind is not (Kind.List or Kind.ListNoFlag) || list.Items is not { Count: > 0 } items) throw NoTemplate("a list of numbers");
        var like = items[0];
        list.Items = values.Select(n => Int(like, n)).ToList();
    }

    static void SetInts(Value list, int a, int b) => SetInts(list, (long)a, b);

    internal static void SetDouble(Value v, double d)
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

    static InvalidDataException Refused(string what) => new($"Not changed without the program: {what}.");
    /// <summary>A joint to copy for a new one on a story: one of that story's own, or, on a story with none yet (a story
    /// just added, as the every-button run's CPM-Roof, 2026-12-05), the nearest other story's above the base, the copy
    /// then taking the new story's number and level. A story with joints none of which will do gives none, unless
    /// evenIfJointsThere.</summary>
    Value? OnStoryOrNear(List<Value> joints, int story, Func<Value, int, bool> ok, bool evenIfJointsThere = false)
    {
        if (joints.LastOrDefault(j => ok(j, story)) is { } own) return own;
        if (!evenIfJointsThere && joints.Any(j => Is(j, "Joint", 8) && j.Items![JStory].Number == story)) return null;
        var baseLevel = joints.Where(j => Is(j, "Joint", 8)).Select(j => (int)j.Items![JStory].Number).DefaultIfEmpty(0).Max();
        // With another tower's joints out of sight, theirs are the farthest; no tower's base is among them.
        var others = sight is null ? Enumerable.Range(1, Math.Max(0, baseLevel - 1))
            : joints.Where(j => Is(j, "Joint", 8)).Select(j => (int)j.Items![JStory].Number).Distinct().Where(st => st > 0 && st != Stories().Count && !OtherBases.Contains(st)).ToList();
        foreach (var other in others.Where(st => st != story).OrderBy(st => Math.Abs(st - story)))
            if (joints.LastOrDefault(j => ok(j, other)) is { } near) return near;
        return null;
    }

    static InvalidDataException NoTemplate(string what) => new($"Not changed without the program: the model has nothing to copy for {what}.");
}
