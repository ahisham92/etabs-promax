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
public sealed class EdbEdits
{
    public ProgramModel Model { get; }
    readonly ProgramModel? shapes;

    /// <param name="model">The file to change, opened by <see cref="ProgramModel.Open(ProgramFile, RecordLayouts?)"/>.</param>
    /// <param name="shapes">Another file the same program version saved, used only for the shape of a record the model
    /// has none of yet (a model with no line load yet); its values are never kept.</param>
    public EdbEdits(ProgramModel model, ProgramModel? shapes = null)
    {
        if (!model.File.Program.StartsWith("ETABS", StringComparison.Ordinal)) // ETABS itself
            throw new InvalidDataException($"Record-level edits are proven only on {nameof(EdbEdits)}' own program's files, not {model.File.Program}.");
        if (shapes is not null && shapes.Version != model.Version)
            throw new InvalidDataException($"The file given for record shapes is version {shapes.Version}, the model {model.Version}.");
        Model = model;
        this.shapes = shapes;
    }

    // Where the records live (ETABS 23.2 layouts, sections numbered from 1).
    const int ObjectsSection = 4, BaysSection = 3, PropertiesSection = 2, LoadsSection = 6, GroupsSection = 7;
    const int JointList = 0, FrameList = 1, ShellList = 2;
    const int PointNameList = 0, BeamBayList = 2, FloorBayList = 7;
    const int LoadPatternList = 0, LoadCaseList = 3;

    // What a joint's list of connected objects calls each kind (the series: 2 a frame, 3 an area).
    const int FrameObject = 2, AreaObject = 3;

    // Joint@8 fields.
    const int JName = 0, JNumber = 1, JStory = 2, JX = 7, JY = 8, JZ = 9, JX2 = 10, JY2 = 11, JZ2 = 12, JConnected = 14, JUserJoint = 15, JRestraint = 35, JPunch = 51;
    // Frame@17 fields.
    const int FName = 1, FBay = 2, FStory = 3, FJoints = 5, FCurve = 6, FKind = 7, FAxes = 19, FLength = 20, FSection = 21, FStations = 26, FStationsByLength = 27,
        FMaxStation = 28, FMinStations = 29, FModifier = 136, FOffset = 137, FRebarRatio = 140, FLoads = 145, FLoads2 = 146;
    const int BeamKind = 5;
    // Shell@30 fields.
    const int SName = 1, SBay = 2, SStory = 3, SNumPoints = 5, SJoints = 6, SCurves = 7, SKind = 11, STributary = 21, SArea = 22, SPerimeter = 23, SCentreX = 24,
        SCentreY = 25, SPolar = 26, SProperty = 27;
    const int FloorKind = 3;

    // ---------------------------------------------------------------- joints

    /// <summary>Adds a joint not connected to anything at the base level, as ETABS does for a point added there: a new
    /// plan point after the last, the joint after the last, and the base joint's pinned restraint (UX UY UZ) the program
    /// gives a new base joint. Only the base level is proven (the series added joint 28 at (15, 0, 0) m).</summary>
    /// <returns>The joint's name.</returns>
    public string AddJoint(double x, double y, double z, string? name = null)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var stories = Stories();
        var story = StoryAt(stories, z);
        if (story != stories.Count)
            throw Refused($"a joint above the base level (z = {N(z)}); the series added one only at the base");
        var points = List(BaysSection, PointNameList, "plan points");
        if (PointAt(points, x, y) is { } existing)
            throw Refused($"a joint at plan point {existing.Field("Name")!.Text}, which is there already; the series added a joint only at a new plan point");
        name ??= NextNumber(joints, JName);
        Unique(joints, JName, name, "joint");

        var template = joints.LastOrDefault(j => Is(j, "Joint", 8) && j.Items![JStory].Number == story && j.Items[JRestraint].Class == "JointRestraint" && j.Items[JRestraint].Format == 1)
            ?? throw NoTemplate("a restrained joint at the base level");
        var point = AppendPoint(points, x, y, NextNumber(points, 1));

        var joint = Fresh(template);
        var f = joint.Items!;
        SetText(f[JName], name);
        f[JNumber].Number = point;
        foreach (var (i, v) in new[] { (JX, x), (JY, y), (JZ, z), (JX2, x), (JY2, y), (JZ2, z) }) SetDouble(f[i], v);
        f[JConnected].Number = 0;
        f[JUserJoint].Number = 1;
        var (types, numbers) = Connections(joint);
        types.Items = null;
        numbers.Items = null;
        // The restraint ETABS gave the new base joint: UX UY UZ, and 33 where a fixed base joint has 32.
        var restraint = f[JRestraint].Items!;
        var dofs = restraint[2].Items ?? throw NoTemplate("a joint restraint with its six directions");
        if (dofs.Count != 6) throw NoTemplate("a joint restraint with its six directions");
        for (var k = 0; k < 6; k++) dofs[k].Number = k < 3 ? 1 : 0;
        restraint[3].Number = 33;
        joints.Add(joint);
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
        if (fi[JStory].Number != fj[JStory].Number || fi[JZ].Double != fj[JZ].Double)
            throw Refused("a frame between two levels (a column or a brace); the series added only a beam on one level");
        foreach (var joint in new[] { i, j })
            if (Connections(joint).Types.Items is null)
                throw Refused($"a frame to joint {joint.Items![JName].Text}, which has nothing connected yet; the series connected a beam only to joints with objects");
        var sectionIndex = SectionIndex(section);
        name ??= NextNumber(frames, FName);
        Unique(frames, FName, name, "frame");

        var template = FrameTemplate(frames, sectionIndex);
        int pi = (int)fi[JNumber].Number, pj = (int)fj[JNumber].Number;
        var bays = Bays();
        if (bays.Any(b => b.Items![4].Number == pj && b.Items[5].Number == pi && b.Items[6].Number == 0))
            throw Refused("a beam drawn the other way along a bay that exists already");
        var bay = bays.FindIndex(b => b.Items![4].Number == pi && b.Items[5].Number == pj && b.Items[6].Number == 0) + 1;
        if (bay == 0)
        {
            var bayTemplate = bays.LastOrDefault(b => Is(b, "LineBay", 1) && b.Items![6].Number == 0) ?? throw NoTemplate("a beam bay");
            var newBay = Fresh(bayTemplate);
            SetText(newBay.Items![1], NextLabel(bays, "B"));
            newBay.Items[4].Number = pi;
            newBay.Items[5].Number = pj;
            bays.Add(newBay);
            bay = bays.Count;
        }

        var frame = Fresh(template);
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
        f[FSection].Number = sectionIndex;
        // The output stations of a beam: one per maximum spacing plus the two ends (the series: 6 m beams 14, the 8.49 m
        // beam 19, at 0.5 m). A frame crossing others gets more in the program; the program counts them again itself.
        if (f[FStationsByLength].Number == 1)
            f[FStations].Number = Math.Max((long)Math.Ceiling(length / f[FMaxStation].Double) + 2, f[FMinStations].Number);
        frames.Add(frame);
        Connect(i, FrameObject, frames.Count);
        Connect(j, FrameObject, frames.Count);
        return name;
    }

    /// <summary>Gives a frame another frame section, by name: the one field the series changed (beam 43 to BM300x600).</summary>
    public void SetFrameSection(string frame, string section)
    {
        var record = Find(List(ObjectsSection, FrameList, "frames"), FName, frame, "frame", "Frame", 17);
        record.Items![FSection].Number = SectionIndex(section);
    }

    /// <summary>Deletes a frame as ETABS did in the series (beam 43): the frame, its place in both joints' connected
    /// objects, and its bay when no other frame uses it. Proven only for the last frame of the list, whose bay is the
    /// last bay, in a model whose groups list no frames: deleting another would renumber every later frame and bay,
    /// which the series did not show.</summary>
    public void DeleteFrame(string name)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var frame = Find(frames, FName, name, "frame", "Frame", 17);
        var number = frames.IndexOf(frame) + 1;
        if (number != frames.Count) throw Refused($"deleting frame {name}, which is not the last frame; the frames after it would be renumbered");
        var f = frame.Items!;
        if (f[FKind].Number != BeamKind) throw Refused($"deleting frame {name}, which is not a beam");
        foreach (var group in Model.Section(GroupsSection).All("Group"))
            if (group.Field("IsAll")?.Number == 0 && (group.Field("NLines")?.Number ?? 0) != 0)
                throw Refused($"deleting a frame in a model whose group {group.Field("Name")?.Text} lists frames");
        var bays = Bays();
        var bay = (int)f[FBay].Number;
        var shared = frames.Any(o => o != frame && o.Items![FKind].Number == BeamKind && o.Items[FBay].Number == bay);
        if (!shared && bay != bays.Count) throw Refused($"deleting frame {name}, whose bay is not the last; the bays after it would be renumbered");

        foreach (var end in f[FJoints].Items!)
            Disconnect(Item(joints, (int)end.Number, "joint"), FrameObject, number);
        frames.RemoveAt(number - 1);
        if (!shared) bays.RemoveAt(bay - 1);
    }

    /// <summary>Adds a frame section the size of another rectangular concrete section times a scale (the series added
    /// COL500, 0.5 x 0.5 m, beside COL400): every property scales with the size, the bars keep their cover. Only a
    /// section of the same proportions is proven: the program's torsion constant and shear areas for another ratio of
    /// depth to width are not known here, so another size is refused.</summary>
    public void AddFrameSection(string name, string like, double depth, double width)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var sibling = sections.FirstOrDefault(s => s.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        if (!Is(sibling, "FrameSection", 19) || sibling.Field("ShapeType")!.Number != 2 || sibling.Field("Shape")!.Number != 8)
            throw Refused($"a section like {like}, which is not a rectangular concrete section");
        var f = sibling.Items!;
        double t3 = f[12].Double, t2 = f[13].Double;
        if (f[17].Double != t2) throw NoTemplate($"a rectangular section whose width is written twice ({like})");
        var k = depth / t3;
        if (depth <= 0 || width <= 0 || Math.Abs(width / t2 - k) > 1e-12 * Math.Max(1, k))
            throw Refused($"a section {N(depth)} x {N(width)}, not in the proportions of {like} ({N(t3)} x {N(t2)})");

        var section = Fresh(sibling);
        var s = section.Items!;
        SetText(s[0], name);
        SetDouble(s[12], depth);
        SetDouble(s[13], width);
        SetDouble(s[17], width);
        // Area, torsion, inertia, shear areas, section moduli, plastic moduli, radii of gyration, principal inertia.
        foreach (var (index, power) in new[] { (33, 2), (34, 2), (35, 4), (36, 4), (37, 4), (38, 4), (39, 2), (40, 2), (41, 3), (42, 3), (43, 3), (44, 3), (45, 3), (46, 3), (47, 1), (48, 1), (50, 4), (51, 4) })
            SetDouble(s[index], s[index].Double * Math.Pow(k, power));
        var polygons = section.Field("Polygons")?.Items ?? throw NoTemplate($"the outline of {like}");
        foreach (var polygon in polygons)
        {
            foreach (var point in polygon.Field("Points")?.Items ?? [])
                foreach (var axis in new[] { "X", "Y" }) SetDouble(point.Field(axis)!, point.Field(axis)!.Double * k);
            foreach (var curve in polygon.Field("Curves")?.Items ?? [])
                for (var c = 4; c <= 5; c++) foreach (var v in curve.Items![c].Items!) SetDouble(v, v.Double * k);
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
            SetDouble(time[1], time[1].Double * k);
        sections.Add(section);
    }

    static double Spread(double c, double cover, double size, double newSize)
    {
        if (Math.Abs(c - cover) < 1e-9 * size) return cover;
        if (Math.Abs(c - (size - cover)) < 1e-9 * size) return newSize - cover;
        return cover + (c - cover) * (newSize - 2 * cover) / (size - 2 * cover);
    }

    // ---------------------------------------------------------------- areas

    /// <summary>Adds a floor slab panel over four joints on one level, counter-clockwise, with a slab property by name,
    /// as ETABS did in the series (panel 2 at z = 6 m over (6, 0)-(12, 6) m with SLAB200): a floor bay after the last, the
    /// shell after the last with its edges, area, perimeter, centroid, polar moment and the area each corner carries, and
    /// each joint's connected objects. A copy is taken from a slab of the same property, since which of its fields name
    /// the property is not proven.</summary>
    /// <returns>The area's name.</returns>
    public string AddArea(IReadOnlyList<string> jointNames, string property, string? name = null)
    {
        if (jointNames.Count != 4) throw Refused($"an area of {jointNames.Count} joints; the series added one of four (the corner areas of other shapes are not proven)");
        var joints = List(ObjectsSection, JointList, "joints");
        var shells = List(ObjectsSection, ShellList, "areas");
        var corners = jointNames.Select(n => Find(joints, JName, n, "joint", "Joint", 8)).ToList();
        if (corners.Distinct().Count() != 4) throw Refused("an area with a joint twice");
        var story = corners[0].Items![JStory].Number;
        var z = corners[0].Items![JZ].Double;
        if (corners.Any(c => c.Items![JStory].Number != story || c.Items[JZ].Double != z)) throw Refused("an area not flat on one level");
        foreach (var c in corners)
            if (Connections(c).Types.Items is null) throw Refused($"an area at joint {c.Items![JName].Text}, which has nothing connected yet");
        var pts = corners.Select(c => (X: c.Items![JX].Double, Y: c.Items[JY].Double)).ToArray();
        var shape = Polygon(pts);
        if (shape.Area <= 0) throw Refused("an area whose joints are not counter-clockwise");
        var propertyIndex = ShellPropertyIndex(property);
        name ??= NextNumber(shells, SName);
        Unique(shells, SName, name, "area");
        var template = shells.LastOrDefault(s => Is(s, "Shell", 30) && s.Items![SKind].Number == FloorKind && s.Items[SProperty].Number == propertyIndex && s.Items[SNumPoints].Number == 4)
            ?? throw NoTemplate($"a four-joint floor of {property}");

        var bays = FloorBays();
        var planPoints = corners.Select(c => c.Items![JNumber].Number).ToArray();
        if (bays.Any(b => b.Items![5].Items!.Select(v => v.Number).ToHashSet().SetEquals(planPoints)))
            throw Refused("an area over a floor bay that exists already (a second level of the same panel)");
        var bayTemplate = bays.LastOrDefault(b => Is(b, "AreaBay", 1) && b.Items![4].Number == 4) ?? throw NoTemplate("a four-point floor bay");
        var bay = Fresh(bayTemplate);
        SetText(bay.Items![1], NextLabel(bays, "F"));
        SetInts(bay.Items[5], planPoints);
        foreach (var v in bay.Items[6].Items!) v.Number = 0;
        bays.Add(bay);

        var shell = Fresh(template);
        var f = shell.Items!;
        SetText(f[SName], name);
        f[SBay].Number = bays.Count;
        f[SStory].Number = story;
        SetInts(f[SJoints], corners.Select(c => (long)(joints.IndexOf(c) + 1)).ToArray());
        var edges = f[SCurves].Items ?? throw NoTemplate("the edges of a floor");
        for (var e = 0; e < 4; e++) StraightCurve(edges[e], pts[e].X, pts[e].Y, z, pts[(e + 1) % 4].X, pts[(e + 1) % 4].Y, z);
        var tributary = Tributary(pts);
        for (var e = 0; e < 4; e++) SetDouble(f[STributary].Items![e], tributary[e]);
        SetDouble(f[SArea], shape.Area);
        SetDouble(f[SPerimeter], shape.Perimeter);
        SetDouble(f[SCentreX], shape.X);
        SetDouble(f[SCentreY], shape.Y);
        SetDouble(f[SPolar], shape.Polar);
        shells.Add(shell);
        foreach (var c in corners) Connect(c, AreaObject, shells.Count);
        return name;
    }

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
        var template = patterns.LastOrDefault(p => Is(p, "LoadPattern", 4) && p.Field("Type")!.Number == type)
            ?? throw NoTemplate($"a load pattern of type {type}");
        var templateIndex = patterns.IndexOf(template) + 1;
        var caseTemplate = cases.LastOrDefault(c => Is(c, "LoadCase", 13) && c.Field("Type")!.Number == 1 && c.Field("NLoads")!.Number == 1
            && c.Items![18].Items is [{ Class: "LoadAssignment" } load] && load.Field("LoadType")!.Number == 1 && load.Field("LoadName")!.Number == templateIndex)
            ?? throw NoTemplate($"the linear static case of load pattern {template.Field("Name")!.Text}");
        if (caseTemplate.Field("CaseIndex")!.Number != cases.IndexOf(caseTemplate)) throw NoTemplate("a load case whose index is its place in the list");

        var pattern = Fresh(template);
        SetText(pattern.Items![0], name);
        SetDouble(pattern.Field("SelfWeight")!, selfWeight);
        pattern.Items[20].Number = 0; // 1 on the program's own Dead and Live, 0 on a pattern added later (the series)
        patterns.Add(pattern);

        var loadCase = Fresh(caseTemplate);
        var c = loadCase.Items!;
        SetText(c[0], name);
        SetText(c[4], name);
        c[8].Number = 0;  // -1 on the program's own cases, 0 on one added later (the series)
        c[61].Number = 0; // 4 on the program's own linear cases, 0 on one added later (the series)
        c[18].Items![0].Field("LoadName")!.Number = patterns.Count;
        loadCase.Field("CaseIndex")!.Number = cases.Count;
        cases.Add(loadCase);
    }

    /// <summary>Adds a uniform gravity load along the whole of a frame, in the file's force per length (the series:
    /// 5 kN/m on beam 31 in pattern LL2, kept as 5 N/mm). Other directions and partial loads are not proven.</summary>
    public void AddFrameDistributedLoad(string frame, string pattern, double value)
    {
        var record = Find(List(ObjectsSection, FrameList, "frames"), FName, frame, "frame", "Frame", 17);
        var patterns = List(LoadsSection, LoadPatternList, "load patterns");
        var patternIndex = patterns.FindIndex(p => p.Items![0].Text == pattern) + 1;
        if (patternIndex == 0) throw new InvalidDataException($"The model has no load pattern {pattern}.");
        var template = FrameLoad(Model) ?? (shapes is null ? null : FrameLoad(shapes))
            ?? throw NoTemplate("a frame line load (give a file of the same version that has one, for its shape)");
        var load = Fresh(template);
        var f = load.Items!;
        f[3].Number = patternIndex;
        f[5].Number = 1; // a force
        f[6].Number = 6; // gravity, as the program keeps it
        SetDouble(f[8], 0);
        SetDouble(f[9], 1);
        SetDouble(f[10], value);
        SetDouble(f[11], value);
        var loads = record.Items![FLoads];
        if (loads.Kind != Kind.List) throw NoTemplate("a frame's list of line loads");
        (loads.Items ??= []).Add(load);
    }

    static Value? FrameLoad(ProgramModel model) =>
        model.Section(ObjectsSection).Items?[FrameList].Items?.Where(f => Is(f, "Frame", 17)).SelectMany(f => f.Items![FLoads].Items ?? [])
            .FirstOrDefault(l => Is(l, "FrameDistributedLoad", 1) && l.Items![5].Number == 1 && l.Items[6].Number == 6);

    // ---------------------------------------------------------------- helpers

    List<Value> List(int section, int index, string what)
    {
        var items = Model.Section(section).Items;
        if (items is null || index >= items.Count || items[index].Kind is not (Kind.List or Kind.ListNoFlag))
            throw new InvalidDataException($"Section {section} has no list of {what} where the program keeps it.");
        return items[index].Items ?? throw NoTemplate(what);
    }

    List<Value> Bays() => List(BaysSection, BeamBayList, "beam bays");
    List<Value> FloorBays() => List(BaysSection, FloorBayList, "floor bays");

    /// <summary>The stories of the model's one tower, top first, as joints and frames number them (1-based).</summary>
    List<Value> Stories()
    {
        var towers = Model.Section(1).All("Tower").ToList();
        if (towers.Count != 1) throw Refused($"a model with {towers.Count} towers; the series had one");
        return towers[0].Items!.FirstOrDefault(v => v.Items is { Count: > 0 } list && list.All(s => s.Class == "Story"))?.Items
            ?? throw NoTemplate("the tower's stories");
    }

    static int StoryAt(List<Value> stories, double z)
    {
        var index = stories.FindIndex(s => Math.Abs(s.Field("Elevation")!.Double - z) <= 1e-9 * Math.Max(1, Math.Abs(z))) + 1;
        if (index == 0) throw Refused($"a joint at z = {N(z)}, which is not a story level");
        return index;
    }

    static Value? PointAt(List<Value> points, double x, double y) => points.FirstOrDefault(p =>
        Math.Abs(p.Field("X")!.Double - x) <= 1e-9 * Math.Max(1, Math.Abs(x)) && Math.Abs(p.Field("Y")!.Double - y) <= 1e-9 * Math.Max(1, Math.Abs(y)));

    int AppendPoint(List<Value> points, double x, double y, string name)
    {
        var template = points.LastOrDefault(p => Is(p, "PointName", 1) && p.Field("DZ")!.Double == 0) ?? throw NoTemplate("a plan point");
        var point = Fresh(template);
        SetText(point.Field("Name")!, name);
        SetDouble(point.Field("X")!, x);
        SetDouble(point.Field("Y")!, y);
        points.Add(point);
        return points.Count;
    }

    Value FrameTemplate(List<Value> frames, int section)
    {
        bool Plain(Value f) => Is(f, "Frame", 17) && f.Items![FKind].Number == BeamKind && f.Items[FModifier].Class is null && f.Items[FOffset].Class is null
            && f.Items[FRebarRatio].Class is null && f.Items[FLoads].Items is null && f.Items[FLoads2].Items is null
            && f.Items[FJoints].Items?.Count == 2 && f.Items[FCurve].Class == "CurveData";
        return frames.LastOrDefault(f => Plain(f) && f.Items![FSection].Number == section) ?? frames.LastOrDefault(Plain)
            ?? throw NoTemplate("a beam with no loads, modifiers or offsets");
    }

    int SectionIndex(string name)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        var index = sections.FindIndex(s => s.Field("Name")?.Text == name) + 1;
        return index > 0 ? index : throw new InvalidDataException($"The model has no frame section {name}.");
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
        if (!Is(punch, "PunchResults", 2) || punch.Items![44] is not { Class: "PunchResult", Format: 3 } last
            || last.Items![276].Kind != Kind.List || last.Items[277].Kind != Kind.List)
            throw NoTemplate($"joint {joint.Items[JName].Text}'s list of connected objects");
        return (last.Items[276], last.Items[277]);
    }

    static void Connect(Value joint, int type, int number)
    {
        var (types, numbers) = Connections(joint);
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
    static void StraightCurve(Value curve, double x1, double y1, double z1, double x2, double y2, double z2)
    {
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

    /// <summary>The next bay label: the prefix and one past its highest number (B13 after B12, F2 after F1).</summary>
    static string NextLabel(List<Value> bays, string prefix)
    {
        long max = 0;
        foreach (var b in bays)
        {
            var label = b.Items![1].Text;
            if (label.StartsWith(prefix, StringComparison.Ordinal) && long.TryParse(label.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                max = Math.Max(max, n);
        }
        return prefix + (max + 1).ToString(CultureInfo.InvariantCulture);
    }

    static bool Is(Value v, string cls, int format) => v.Class == cls && v.Format == format && v.Items is not null;

    /// <summary>A copy of a record the program wrote, with a new GUID in every field named Guid in it (the program gave
    /// the new frame's hinge, the new slab's design records, the new section's code records new GUIDs too).</summary>
    static Value Fresh(Value template)
    {
        var copy = template.Clone();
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

    static Value Int(Value like, long n) => new() { Kind = like.Kind, Name = like.Name, Number = n };

    static void SetInts(Value list, params long[] values)
    {
        if (list.Kind is not (Kind.List or Kind.ListNoFlag) || list.Items is not { Count: > 0 } items) throw NoTemplate("a list of numbers");
        var like = items[0];
        list.Items = values.Select(n => Int(like, n)).ToList();
    }

    static void SetInts(Value list, int a, int b) => SetInts(list, (long)a, b);

    static void SetDouble(Value v, double d)
    {
        if (v.Kind != Kind.Double) throw new InvalidDataException($"Field {v.Name} is a {v.Kind}, not a double.");
        var bytes = new byte[8];
        BinaryPrimitives.WriteDoubleLittleEndian(bytes, d);
        v.Bytes = bytes;
    }

    static void SetText(Value v, string text)
    {
        if (v.Kind != Kind.Text) throw new InvalidDataException($"Field {v.Name} is a {v.Kind}, not a text.");
        v.Bytes = Encoding.UTF8.GetBytes(text);
    }

    static string N(double d) => d.ToString("R", CultureInfo.InvariantCulture);

    static InvalidDataException Refused(string what) => new($"Not changed without the program: {what}.");
    static InvalidDataException NoTemplate(string what) => new($"Not changed without the program: the model has nothing to copy for {what}.");
}
