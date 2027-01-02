using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Section designer sections and design strips (Ahmed 2026-12-04, the last tables of the .EDB writer). Each
/// edit copies what ETABS 23.2 saved for the same change on Ahmed's PC (series 3, samples/edits3); anything that
/// series did not show is refused.</summary>
public sealed partial class EdbEdits
{
    // FrameSection@19 fields the section designer's new section sets.
    const int FsMaterial = 6, FsShape = 8, FsT3 = 12, FsT2 = 13, FsWidth = 17, FsSdIndex = 57, FsPolygonCount = 88, FsRebarCount = 90, FsOutlines = 93;
    const int SdShape = 13, RectangleShape = 8;

    /// <summary>The values ETABS 23.2 gave a new, empty section designer section (155b of series 3: SD1 in 4000Psi
    /// through 'Frame Section Property Definitions - Section Designer', design type No Check/Design): the program's
    /// own 900 x 600 placeholder rectangle and its properties, no outline or bars, and the concrete record's defaults
    /// where they differ from a rectangular section's. Field number and value.</summary>
    static readonly (int Index, double Value)[] SdPlaceholder =
    [
        (FsT3, 900), (FsT2, 600), (FsWidth, 600), (27, 0), (28, 0), (29, 0), (30, 0),
        (33, 540000), (34, 540000), (35, 38032000000), (36, 36450000000), (37, 16200000000), (38, 0), (39, 450000), (40, 450000),
        (41, 81000000), (42, 81000000), (43, 54000000), (44, 54000000), (45, 121500000), (46, 81000000),
        (47, 259.8076211353316), (48, 173.20508075688772), (50, 0), (51, 0), (52, 0),
    ];

    // ConcreteProperties@6 fields: 3 and 14 vary with the section, 15 and the rebar layers' 6 and 8 too (155b).
    static readonly (int Index, long Value)[] SdConcreteInts = [(3, 1), (14, 3), (15, 3)];
    const int SdConcreteCover = 4; const double SdCover = 60;

    /// <summary>Adds an empty section designer section of a concrete material, as ETABS 23.2 kept one made through its
    /// 'Frame Section Property Definitions - Section Designer' table (155b of series 3: SD1 in 4000Psi, No Check/Design):
    /// a frame section after the last, of shape 13, with the program's 900 x 600 placeholder properties and no outline,
    /// bars or section designer shapes (the section designer list stays as it is). The record is a copy of a
    /// rectangular concrete section of the model, with every value the series showed differing set as ETABS set it;
    /// a model with no such section is refused. Shapes in the section (155c, 412) are not written yet.</summary>
    public void AddSdSection(string name, string material)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var index = materials.FindIndex(m => m.Field("Name")?.Text == material) + 1;
        if (index == 0) throw new InvalidDataException($"The model has no material {material}.");
        if (materials[index - 1].Field("Type")?.Number != 2) throw Refused($"a section designer section of {material}, which is not a concrete; the series used a concrete");

        var template = sections.LastOrDefault(s => Is(s, "FrameSection", 19) && s.Items![FsShape].Number == RectangleShape
                && s.Field("Concrete") is { } c && Is(c, "ConcreteProperties", 6) && c.Field("Layers")?.Items is { Count: 9 } layers
                && layers.All(l => Is(l, "S_RebarLayerNew", 2) && l.Items!.Count > 8)
                && s.Field("TimeDependent") is { } t && Is(t, "S_SectTimeDependentParam", 1))
            ?? throw NoTemplate("a rectangular concrete frame section with its nine rebar layers");

        var section = Fresh(template);
        var f = section.Items!;
        SetText(f[0], name);
        foreach (var i in new[] { 1, 2, 4, 5, 10, 11 }) SetText(f[i], "");
        f[9].Number = 0;
        f[FsMaterial].Number = index;
        f[FsShape].Number = SdShape;
        SetDoubles(f, SdPlaceholder);
        // No place in the section designer list: an empty section has no shapes (155b).
        f[FsSdIndex].Number = 0;
        f[FsPolygonCount].Number = 0;
        section.Field("Polygons")!.Items = null;
        f[FsRebarCount].Number = 0;
        section.Field("Rebars")!.Items = null;
        f[FsOutlines].Number = 0;
        section.Field("AutoSelectList")!.Items = null;

        var concrete = section.Field("Concrete")!.Items!;
        foreach (var (i, v) in SdConcreteInts) concrete[i].Number = v;
        SetDouble(concrete[SdConcreteCover], SdCover);
        // Each rebar layer's 6 and 8: 48 and 120 for the first six layers, 48 and 144 for the last three, twice a
        // rectangular section's (155b).
        var layers = section.Field("Concrete")!.Field("Layers")!.Items!;
        for (var k = 0; k < layers.Count; k++)
        {
            var l = layers[k].Items!;
            SetNumber(l[6], 48);
            SetNumber(l[8], k < 6 ? 120 : 144);
        }
        // The notional size for creep and shrinkage of an empty section: 1.
        SetDouble(section.Field("TimeDependent")!.Items![1], 1);
        sections.Add(section);
        Changed();
    }

    /// <summary>Adds a section designer section the same as another one of the model, under a new name: the frame
    /// section copied with GUIDs of its own, and the other's shapes in the section designer list copied after the last,
    /// renamed. The program computes an SD section's properties (torsion constant, shear areas) by its own method, so a
    /// section with shapes is only ever written as a copy of one it computed (412 of series 4: SD2, a 400 x 400 C40
    /// rectangle). The copy gets its own place in the list in field 57, as ETABS gave SD3 (415).</summary>
    public void AddSdSectionLike(string name, string like)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var source = sections.FirstOrDefault(s => s.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        if (!Is(source, "FrameSection", 19) || source.Items![FsShape].Number != SdShape) throw Refused($"a section like {like}, which is not a section designer section");
        var list = Model.Section(PropertiesSection).Field("SDSections") ?? throw NoTemplate("the section designer list");
        var shapes = list.Items?.Where(s => s.Field("Name")?.Text == like).ToList() ?? [];
        if (shapes.Count > 1) throw Refused($"{like}, which the section designer list holds twice");
        if (shapes.Count == 0 && source.Items[FsPolygonCount].Number != 0) throw NoTemplate($"the section designer shapes of {like}");

        if (shapes.Count == 1 && source.Items[FsSdIndex].Number != list.Items!.IndexOf(shapes[0]) + 1)
            throw NoTemplate($"{like}'s place in the section designer list");
        var section = Fresh(source);
        SetText(section.Items![0], name);
        sections.Add(section);
        if (shapes.Count == 1)
        {
            // Field 57 is the section's place in the section designer list, from 1 (415 of series 4: SD2 1, SD3 2).
            // A copy left pointing at the original's place makes the program keep one entry on its next save.
            var copy = Fresh(shapes[0]);
            SetText(copy.Field("Name")!, name);
            list.Items!.Add(copy);
            section.Items![FsSdIndex].Number = list.Items.Count;
        }
        Changed();
    }

    // FrameSection@19's shape numbers that Copy to SD Section was saved for (V03, V03b): I, angle, pipe; the copy's
    // section designer shape takes the same number.
    const int IShape = 1, AngleShape = 4, PipeShape = 7, SteelMaterialType = 1;

    /// <summary>
    /// Frame Sections' Copy to SD Section as ETABS 23.2 saved it (V03: CPM-ANGLE copied to FSec1; V03b: CPM-W to FSec2 and
    /// CPM-PIPE to FSec3 in one save; the big test of 2026-12-06): the frame record is the source's own, every value
    /// equal (properties, colour, modifiers, its design records), with its name, shape 13 and its place in the section
    /// designer list (field 57) changed; the section designer list gets an entry after the last holding the one steel
    /// shape, every other value as those saves held it. ETABS's save kept the source's GUIDs on the copy and gave it new
    /// ones when the file was opened again (V03b's FSec1); the copy here takes new ones at once. Only a steel equal-leg
    /// angle of one thickness, an I with equal flanges and a pipe are written, as the saves showed; any other is refused.
    /// </summary>
    public void CopyToSdSection(string name, string source)
    {
        var properties = Model.Section(PropertiesSection);
        var sections = properties.Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var from = sections.FirstOrDefault(s => s.Field("Name")?.Text == source) ?? throw new InvalidDataException($"The model has no frame section {source}.");
        if (!Is(from, "FrameSection", 19)) throw NoTemplate($"the frame section record of {source}");
        var f = from.Items!;
        var materials = properties.Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var material = f[FsMaterial].Number;
        if (material < 1 || material > materials.Count || materials[(int)material - 1].Field("Type")?.Number != SteelMaterialType)
            throw Refused($"a copy to a section designer section of {source}, which is not of a steel material; the saves copied steel sections");
        double d = f[FsT3].Double, b = f[FsT2].Double, tf = f[14].Double, tw = f[15].Double;
        var shape = f[FsShape].Number;
        (string Name, double[] Steel, double Low, double High)? kind = shape switch
        {
            // V03's CPM-ANGLE 0.1 x 0.1 x 0.01 x 0.01: D, B, TF, TW, then B and TF again. Only legs and thicknesses of one
            // size were saved, so which of them the last two are is not known for another angle.
            AngleShape when d == b && tf == tw => ("Angle1", [d, b, tf, tw, b, tf], b / 2, b / 2),
            // V03b's CPM-W: D, B, TF, TW, then the bottom flange (fields 17 and 18 of the frame record).
            IShape when f[17].Double == b && f[18].Double == tf => ("ISection1", [d, b, tf, tw, b, tf], b / 2, b / 2),
            // V03b's CPM-PIPE: the diameter twice and the wall (field 15) twice. Its fibre hinge box (below) is a half
            // diameter each way but one, which is the half diameter times cos 0.5 degrees.
            PipeShape => ("Pipe1", [d, d, tw, tw, 0, 0], d / 2 * Math.Cos(Math.PI / 360), d / 2),
            _ => null,
        };
        if (kind is not { } k) throw Refused($"a copy to a section designer section of {source} (shape {shape}); the saves copied an equal-leg angle, an I with equal flanges and a pipe");

        var copy = Fresh(from);
        SetText(copy.Items![0], name);
        copy.Items[FsShape].Number = SdShape;
        var list = properties.Field("SDSections") ?? throw NoTemplate("the section designer list");
        list.Items ??= [];
        list.Items.Add(SdOneShape(name, material, (int)shape, k.Name, k.Steel, d / 2, k.Low, k.High));
        copy.Items[FsSdIndex].Number = list.Items.Count;
        sections.Add(copy);
        Changed();
    }

    /// <summary>The section designer list's entry for a section of one steel shape, as V03 and V03b held FSec1-FSec3:
    /// every value the same in the three but the name, the shape's name, type and sizes, and the fibre hinge box (the
    /// shape's half depth and half width, kept as single-precision numbers). The material is the frame record's (field 6).</summary>
    Value SdOneShape(string name, long material, int shapeType, string shapeName, double[] steel, double halfDepth, double halfWidthLow, double halfWidth)
    {
        var sd = Blank("S_SDSection", 5);
        var s = sd.Items!;
        SetText(s[0], name);
        s[1].Number = 1; s[2].Number = material; s[3].Number = 1; s[4].Number = 1;
        SetDouble(s[6], 90);
        s[9].Number = 1; s[11].Number = 1; s[12].Number = 8;
        s[13].Items = new[] { 0.002, 0.009000000000000001, 0.018333333333333333, 0.030000000000000006, 0.044000000000000004, 0.060333333333333336, 0.079, 0.1 }.Select(DoubleValue).ToList();
        SetDouble(s[14], 0.1); SetDouble(s[15], 0.002);
        s[16].Number = 11; s[17].Number = 24; s[18].Number = 8; s[19].Number = 3;
        s[25] = Named(Blank("S_SDProperties", 3), s[25].Name);
        var layout = Blank("S_SDFiberLayout", 1);
        layout.Items![0].Number = 3; layout.Items[1].Number = 3;
        layout.Items[5].Items = [DoubleValue(-1), DoubleValue(-1), DoubleValue(-1)];
        layout.Items[6].Items = [DoubleValue(-1), DoubleValue(-1), DoubleValue(-1)];
        s[37] = Named(layout, s[37].Name);
        var hinge = Blank("S_SDFiberHinge", 1);
        hinge.Items![12].Number = 32;
        SetDoubles(hinge.Items, (13, (float)-halfDepth), (14, (float)halfDepth), (15, (float)-halfWidthLow), (16, (float)halfWidth));
        s[38] = Named(hinge, s[38].Name);

        var o = Blank("S_SDSectionObject", 2);
        var g = o.Items!;
        g[0].Number = 1;
        SetText(g[1], shapeName);
        g[2].Number = shapeType;
        // DimGray (6908265), the program's own shape colour in all three saves.
        g[4].Number = 6908265;
        g[6].Number = 1; g[7].Number = 1;
        g[8].Items = [SdMaterial(material)];
        g[9].Items = [SdMaterial(-1)];
        g[15].Number = 1; g[16].Number = 1; g[17].Number = 1;
        var caltrans = Blank("S_SDCaltransObject", 1);
        caltrans.Items![11].Items = [DoubleValue(0), DoubleValue(0), DoubleValue(0)];
        g[19] = Named(caltrans, g[19].Name);
        var structSteel = Blank("S_SDStructSteelObject", 2);
        SetDoubles(structSteel.Items!, steel.Select((v, i) => (i, v)).ToArray());
        g[20] = Named(structSteel, g[20].Name);
        var rebar = Blank("S_SDRebarObject", 3);
        rebar.Items![^1] = Named(Blank("S_SDRebar", 2), rebar.Items[^1].Name);
        g[21] = Named(rebar, g[21].Name);
        var solid = Blank("S_SDSolidObject", 6);
        for (var i = 26; i <= 29; i++) solid.Items![i] = Named(Blank("S_SDRebar", 2), solid.Items[i].Name);
        g[22] = Named(solid, g[22].Name);
        g[23] = Named(Blank("S_SDPiePieArcObject", 1), g[23].Name);
        g[24] = Named(Blank("S_SDRefObject", 1), g[24].Name);
        g[25] = Named(Blank("S_SDProperties", 3), g[25].Name);
        s[5].Items = [o];
        return sd;
    }

    /// <summary>A section designer shape's material entry (its 1-based material, or -1 for no rebar material).</summary>
    Value SdMaterial(long material)
    {
        var m = Blank("S_SDMaterialModel", 1);
        m.Items![0].Number = material;
        m.Items[3] = Named(Blank("S_SDRebar", 2), m.Items[3].Name);
        m.Items[10] = Named(Blank("S_SDRebar", 2), m.Items[10].Name);
        return m;
    }

    // ---------------------------------------------------------------- design strips

    const int StripList = 5, StripObject = 43, RebarMaterialType = 6;

    /// <summary>Adds a design strip of one segment between two joints of one level, the same width on each side, the
    /// width at the end may differ from the start (a taper), as ETABS 23.2 kept strips made through its 'Strip Object
    /// Connectivity' table (121 of series 3; 501-507 of the strip series, 2026-12-05: widths 0.5, 1, 3 and 1 to 2 m,
    /// along x and y, reversed, two strips): a strip after the last with the series' design values (design type Column,
    /// RLLF 1, design Yes, ignore PT No, cover from the preferences, the model's first rebar material), its two supports
    /// and one span, each end joint's connected objects (43, the strip's place), and the design stations and cuts the
    /// program computes along it. ETABS 23.2 does not rebuild the stations on open or save (PC proof 2026-12-04), so
    /// they are written here as its saves hold them. Widths in the file's units.</summary>
    public void AddStrip(string name, string jointI, string jointJ, double width, double endWidth) => AddStrip(name, jointI, jointJ, new StripWidths(width, width, endWidth, endWidth));

    /// <summary>A strip's widths to its left and right, at its start and at its end.</summary>
    public readonly record struct StripWidths(double Left, double Right, double EndLeft, double EndRight)
    {
        public double LeftAt(double t) => Left + t * (EndLeft - Left);
        public double RightAt(double t) => Right + t * (EndRight - Right);
        public bool OneEachSide => Left == Right && EndLeft == EndRight;
    }

    /// <summary>What of a strip's widths no save shows: other widths left and right (every strip of the saves has the same
    /// on both), and in SAFE 20.1 a width that changes along it (ETABS 23.2's strips 504 to 507 have one; Ahmed 2026-12-23).</summary>
    void StripWidthsNotProven(StripWidths w)
    {
        if (!w.OneEachSide) NotProven("a strip whose widths left and right differ");
        else if (IsSafe20 && w.Left != w.EndLeft) NotProven("a strip whose width at its end differs from its start");
    }

    /// <summary>Other widths for a strip the file has: its segment's four widths, with the stations and cuts worked again
    /// as for a new strip of these widths, its place, overwrites and joints as they are.</summary>
    public void SetStripWidths(string name, StripWidths w)
    {
        SetStripWidths(name, [w]);
    }

    /// <summary>The same for a strip through more points: the widths of each of its segments.</summary>
    public void SetStripWidths(string name, IReadOnlyList<StripWidths> widths)
    {
        var strips = List(ObjectsSection, StripList, "strips");
        var strip = strips.FirstOrDefault(s => s.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The file has no strip {name}.");
        if (strip.Items![5].Items is not { } segments || segments.Count != widths.Count || strip.Items[6].Items is not { } ends || ends.Count != widths.Count + 1) throw Refused($"strip {name}'s widths: its segments are not the {widths.Count} given");
        foreach (var w in widths) CheckStripWidths(w);
        var joints = List(ObjectsSection, JointList, "joints");
        // SAFE 20.1's own cut records are copied from the strip before its stations are worked again.
        var like = IsSafe20 ? Fresh(strip) : strip;
        SetDouble(strip.Items[13], StripSegments(strip, segments, ends.Select(e => joints[(int)e.Number - 1]).ToList(), widths, joints, like));
        foreach (var w in widths) StripWidthsNotProven(w);
        if (widths.Count > 1) NotProven(MorePoints);
        Changed();
    }

    const string MorePoints = "a strip through more than two points";

    /// <summary>
    /// The segments of a strip from joint to joint, each with its place, widths and stations. A strip through more than two
    /// points is written as two strips of a real SAFE 22.7 raft hold their two segments (Ahmed 2026-12-23: from the
    /// nearest evidence): one segment after the other, both with a station at the joint between them (in ETABS the second one a support of its own, mark 4: its own STB1, 2026-12-23); a station's distance
    /// (field 0) and its support numbers (fields 4 to 6) run on along the whole strip, its two cuts' distances start again
    /// in each segment. Returns the station spacing.
    /// </summary>
    double StripSegments(Value strip, List<Value> segments, List<Value> through, IReadOnlyList<StripWidths> widths, List<Value> joints, Value? like)
    {
        double along = 0, spacing = 0;
        long support = 0;
        for (var k = 0; k < segments.Count; k++)
        {
            var g = segments[k].Items!; var fa = through[k].Items!; var fb = through[k + 1].Items!; var w = widths[k];
            double x1 = fa[JX].Double, y1 = fa[JY].Double, x2 = fb[JX].Double, y2 = fb[JY].Double, z = fa[JZ].Double;
            var length = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
            SetDoubles(g, (0, x1), (1, y1), (2, x2), (3, y2), (4, length), (6, w.Left), (7, w.Right), (8, w.EndLeft), (9, w.EndRight), (12, z), (13, z));
            (var stations, spacing) = StripStations(fa[JStory].Number, x1, y1, x2, y2, z, length, w, joints, strip, bend: k > 0);
            if (IsSafe20) Safe20Cuts(stations, like!);
            if (k > 0)
                foreach (var s in stations.Select(s => s.Items!))
                {
                    SetDouble(s[0], along + s[0].Double);
                    if (support == 0) continue;
                    if (s[4].Number > 0) s[4].Number += support;
                    foreach (var n in new[] { 5, 6 }) s[n].Number = s[n].Number < 0 ? support : s[n].Number + support;
                }
            support = Math.Max(support, stations.Max(s => s.Items![4].Number));
            along += length;
            g[10].Number = stations.Count;
            g[11].Items = stations;
        }
        return spacing;
    }

    static void CheckStripWidths(StripWidths w)
    {
        if (w.Left < 0 || w.Right < 0 || w.EndLeft < 0 || w.EndRight < 0 || w.Left + w.Right <= 0 || w.EndLeft + w.EndRight <= 0) throw Refused("a strip with no width");
    }

    public void AddStrip(string name, string jointI, string jointJ, StripWidths widths) => AddStrip(name, [jointI, jointJ], [widths]);

    /// <summary>The joints a strip runs through, all on one level, no two in a row at one place.</summary>
    List<Value> StripJoints(List<Value> joints, IReadOnlyList<string> names)
    {
        var through = names.Select(n => Find(joints, JName, n, "joint", "Joint", 8)).ToList();
        for (var k = 1; k < through.Count; k++)
        {
            if (through[k] == through[k - 1]) throw Refused("a strip from a joint to itself");
            var fa = through[0].Items!; var fb = through[k].Items!;
            if (fa[JStory].Number != fb[JStory].Number || !SamePlace(fa[JZ].Double, fb[JZ].Double))
                throw Refused($"a strip from joint {names[0]} to joint {names[k]} on another level; the series drew one on a level");
        }
        return through;
    }

    /// <summary>A strip through two joints or more, with the widths of each segment between them.</summary>
    public void AddStrip(string name, IReadOnlyList<string> jointNames, IReadOnlyList<StripWidths> widths)
    {
        if (jointNames.Count < 2 || widths.Count != jointNames.Count - 1) throw new ArgumentException("A strip runs through at least two joints, with widths for each segment.");
        var items = Model.Section(ObjectsSection).Items;
        if (items is null || items.Count <= StripList || items[StripList].Kind is not (Kind.List or Kind.ListNoFlag))
            throw new InvalidDataException($"Section {ObjectsSection} has no list of strips where the program keeps it.");
        var strips = items[StripList].Items ??= [];
        if (strips.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second strip named {name}");
        foreach (var w in widths) { CheckStripWidths(w); StripWidthsNotProven(w); }
        if (widths.Count > 1) NotProven(MorePoints);
        if (IsSafe20) { Safe20AddStrip(strips, name, jointNames, widths); return; }
        var joints = List(ObjectsSection, JointList, "joints");
        var through = StripJoints(joints, jointNames);
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var rebars = materials.Select((m, k) => (m, k)).Where(t => t.m.Field("Type")?.Number == RebarMaterialType).ToList();
        // The first rebar material in the model's list: the run copy's N06 (2026-12-05), with FY 550 then FY 420, took FY 550.
        if (rebars.Count == 0) throw Refused("a strip in a model with no rebar material; the strips of ETABS's saves took the first one");

        var segments = widths.Select(_ => Blank("S_StripSegment", 2)).ToList();
        var strip = Blank("S_PTStressCheckData", 2);
        var f = strip.Items!;
        SetText(f[0], name);
        f[2].Number = 1; f[3].Number = 1; f[4].Number = segments.Count;
        f[5].Items = segments;
        f[6].Items = through.Select(j => new Value { Kind = Kind.Int32, Number = joints.IndexOf(j) + 1 }).ToList();
        var spacing = StripSegments(strip, segments, through, widths, joints, null);
        foreach (var k in new[] { 7, 9, 10, 11, 12, 31, 35 }) f[k].Number = 1;
        SetDouble(f[13], spacing);
        f[14].Number = rebars[0].k + 1;
        // Top and bottom distance to the outer layer: the slab preferences' covers plus half the preferred bar
        // (series 15 + 18/2 = 24 mm; run copy N06-N11 0.07 + 0.018/2 = 0.079 m).
        var (top, bottom) = StripCovers();
        SetDouble(f[19], top); SetDouble(f[20], bottom);
        f[33].Items = Enumerable.Range(0, 10).Select(_ => new Value { Kind = Kind.Byte, Number = 1 }).ToList();
        f[34].Items = Enumerable.Range(0, 10).Select(_ => new Value { Kind = Kind.Byte, Number = 1 }).ToList();
        SetDouble(f[37], 1);
        // Two supports and one span whatever the columns along it (501 with a column half way holds the same).
        f[39].Number = 2;
        f[40].Items = [Blank("S_Support", 1), Blank("S_Support", 1)];
        var span = Blank("S_Span", 1);
        span.Items![12] = Named(Blank("S_StripSpanDesignData", 1), span.Items[12].Name);
        f[41].Items = [span];
        // The strip's story number (series one story: 1; run copy N06 LVL 03-TOC 4, N07-N11 LVL 02-TOC 5).
        f[42].Number = through[0].Items![JStory].Number; f[43].Number = 1;
        strips.Add(strip);
        ConnectStrip(joints, through, strips.Count);
        Changed();
    }

    /// <summary>A design strip in SAFE 20.1's own file (S_PTStressCheckData@2 of its format, with no story of its own):
    /// a copy of the last strip of one segment with the new name, ends, widths and stations, joined to its two joints as
    /// SAFE 20.1 joined CPM-S1 added through its Strip Object Connectivity table (safe20-edits6/01, Ehab 2026-12-06). The
    /// stations are worked as for ETABS; SAFE 20.1 works its strips' stations again when it changes them.</summary>
    void Safe20AddStrip(List<Value> strips, string name, IReadOnlyList<string> jointNames, IReadOnlyList<StripWidths> widths)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var through = StripJoints(joints, jointNames);
        var fa = through[0].Items!; var fb = through[1].Items!;
        // The copy is of a strip running the same way (its layer, A or B, and its covers go with the direction: CSA5 for
        // CPM-S1 along x).
        double dx = fb[JX].Double - fa[JX].Double, dy = fb[JY].Double - fa[JY].Double;
        double Along(Value x) { var sg = x.Items![5].Items![0].Items!; double ex = sg[2].Double - sg[0].Double, ey = sg[3].Double - sg[1].Double; return Math.Abs(ex * dx + ey * dy) / (Math.Sqrt(ex * ex + ey * ey) * Math.Sqrt(dx * dx + dy * dy) + 1e-30); }
        // (a new model's file has none left: the one it started from has; a file whose strips all have more segments gives one of
        // them, with the segments too many left out, 2027-01-02)
        var like = strips.Concat(ShapesList(ObjectsSection, StripList)).Where(x => Is(x, "S_PTStressCheckData", 2) && x.Items![5].Items is { Count: >= 1 } && x.Items[6].Items is { Count: >= 2 }).OrderBy(x => x.Items![5].Items!.Count > 1).ThenByDescending(Along).FirstOrDefault()
            ?? throw NoTemplate("a strip of one segment in SAFE 20.1's own file");
        var strip = Fresh(like);
        var f = strip.Items!;
        SetText(f[0], name);
        while (f[6].Items!.Count < through.Count) f[6].Items!.Add(new Value { Kind = f[6].Items![0].Kind });
        while (f[5].Items!.Count < widths.Count) f[5].Items!.Add(Fresh(like.Items![5].Items![0]));
        if (f[6].Items!.Count > through.Count) f[6].Items!.RemoveRange(through.Count, f[6].Items!.Count - through.Count);
        if (f[5].Items!.Count > widths.Count) f[5].Items!.RemoveRange(widths.Count, f[5].Items!.Count - widths.Count);
        f[4].Number = widths.Count;
        for (var k = 0; k < through.Count; k++) f[6].Items![k].Number = joints.IndexOf(through[k]) + 1;
        SetDouble(f[13], StripSegments(strip, f[5].Items!, through, widths, joints, like));
        foreach (var k in new[] { 24, 38 }) if (f[k].Kind is Kind.Byte or Kind.Int32) f[k].Number = 0;
        foreach (var span in f[35].Items ?? [])
            if (span.Items is { Count: > 12 } sp && sp[12].Items is { Count: > 1 } design) { design[0].Number = 0; design[1].Items = null; }
        strips.Add(strip);
        // A strip drawn between two new points, as SAFE 20.1's own Draw > Design Strips put CSA1 on its new joints 37 and 54
        // (Ehab's strip-new.FDB, issue 784, 2026-12-17): each joint lists the strip alone, holds 0 in field 15 and 1 first
        // in field 20, and its plan point is left unselected.
        foreach (var end in through.Distinct())
            if (added.Contains(end) && Connections(end).Types.Items is null)
            {
                var e = end.Items!;
                if (e[15].Kind == Kind.Byte) e[15].Number = 0;
                if (e[20].Items is { Count: > 0 } flags) flags[0].Number = 1;
                var points = List(BaysSection, PointNameList, "plan points");
                if (e[JNumber].Number >= 1 && e[JNumber].Number <= points.Count && points[(int)e[JNumber].Number - 1].Field("Selected") is { } selected) selected.Number = 0;
            }
        ConnectStrip(joints, through, strips.Count);
        Changed();
    }

    /// <summary>Every joint a strip runs through lists it, the ones between its segments as its ends do.</summary>
    void ConnectStrip(List<Value> joints, List<Value> through, int number)
    {
        var each = through.Distinct().ToArray();
        // A joint made for the strip is not the user's own (field 15 = 0) in SAFE 22.7's file either: a real raft's strips stand
        // on such joints, with nothing else at them, beside a few on the user's own points.
        if (IsSafe227) foreach (var end in each) if (added.Contains(end) && Connections(end).Types.Items is null) end.Items![JUserJoint].Number = 0;
        StripEndsConnectable(joints, each);
        foreach (var joint in each) Connect(joint, StripObject, number);
    }

    /// <summary>The cuts of worked stations given SAFE 20.1's own design record, from a strip of the file.</summary>
    void Safe20Cuts(List<Value> stations, Value like)
    {
        // Each cut's design record in SAFE 20.1's own format (S_StripStationCutDesign@5), a copy of the strip copied:
        // SAFE 20.1 closed at once on ETABS 23.2's @6 (2026-12-06). The strip carries no design yet.
        var cutDesign = like.Items![5].Items![0].Items![11].Items?.FirstOrDefault()?.Items?.ElementAtOrDefault(8)?.Items?.ElementAtOrDefault(17)
            ?? throw NoTemplate("a strip station's cut design record");
        foreach (var station in stations)
            foreach (var k in new[] { 8, 9 })
                if (station.Items![k].Items is { Count: > 17 } cut)
                {
                    // The cut's line across the strip and its width (fields 0 to 8) are the ones worked out for it, as SAFE 20.1
                    // wrote them for CSA1 of strip-new.FDB (issue 784, 2026-12-17); the rest is the copied strip's.
                    var copy = Fresh(cutDesign);
                    if (cut[17].Items is { Count: > 8 } worked)
                        for (var e = 0; e <= 8; e++) copy.Items![e] = worked[e];
                    cut[17] = new Value { Kind = cut[17].Kind, Name = cut[17].Name, Class = copy.Class, Format = copy.Format, Items = copy.Items };
                }
    }

    /// <summary>An end on a joint with nothing connected yet (a point drawn for the strip where nothing stands: every-button
    /// test 2026-12-06, CPM-STRIP) gets its lists of connected objects, of the kinds another joint's lists hold; it stays a
    /// point on its own, as the lone plan point PR 606 reads back.</summary>
    void StripEndsConnectable(List<Value> joints, params Value[] ends)
    {
        foreach (var joint in ends)
            if (Connections(joint).Types.Items is null)
            {
                var like = joints.Select(Connections).FirstOrDefault(c => c.Types.Items is { Count: > 0 } && c.Numbers.Items is { Count: > 0 });
                if (like.Types is null) throw NoTemplate("a joint with something connected");
                var (types, numbers) = Connections(joint);
                types.Items = []; numbers.Items = [];
                lonely.Add((joint, like.Types.Items![0], like.Numbers.Items![0]));
            }
    }

    /// <summary>Takes a strip off: its record and its two joints' links to it, the exact undoing of AddStrip for the
    /// last one (edits3 121 with CSA1 taken off is 120 again); a strip before others renumbers theirs (EdbEdits.Strips,
    /// tonight's E4).</summary>
    public void RemoveStrip(string name)
    {
        var strips = List(ObjectsSection, StripList, "strips");
        var at = strips.FindIndex(s => s.Field("Name")?.Text == name);
        if (at < 0) throw new InvalidDataException($"The file has no strip {name}.");
        if (IsSafe20) CheckSafe20StripUncrossed(strips[at], name);
        var joints = List(ObjectsSection, JointList, "joints");
        foreach (var j in strips[at].Items![6].Items ?? [])
            if (j.Number >= 1 && j.Number <= joints.Count) DisconnectStrip(joints[(int)j.Number - 1], at + 1);
        strips.RemoveAt(at);
        RenumberStrips(joints, at + 1);
        // A SAFE file with no strip keeps no list of them, as it does for its bays (its own save 16).
        if ((IsSafe20 || IsSafe227) && strips.Count == 0) Model.Section(ObjectsSection).Items![StripList].Items = null;
        Changed();
    }

    /// <summary>A strip's own GUID, kept when it is drawn again under its name.</summary>
    internal string? StripGuid(string name) => List(ObjectsSection, StripList, "strips").Find(s => s.Field("Name")?.Text == name)?.Field("Guid")?.Text;
    internal void SetStripGuid(string name, string? guid)
    {
        if (guid is not null && List(ObjectsSection, StripList, "strips").Find(s => s.Field("Name")?.Text == name)?.Field("Guid") is { } own) SetText(own, guid);
    }

    /// <summary>A strip's design overwrites: layer A or B (field 2 = 1 or 2), its live load reduction factor (field 37;
    /// edits3 199 set 0.8) and its rebar material (field 14, its place in the material list from 1). A layer B strip's
    /// two covers (fields 19 and 20) sit one bar below layer A's: every one of the 114 layer B strips of Model-C as ETABS
    /// 23.2 saved it (0.064 m) is its layer A twin's (0.048 m) plus the preferences' bar (16 mm). Covers the user gives are
    /// field 15 at 1 with fields 19 and 20 as given (OW04, OW11 and OW18, 2026-12-23: 45.07 and 46.44); 0 is From Preferences.
    /// A strip on neither layer (Other) is field 2 at 0 with the covers it had (U29 of ETABS 23.2, 2026-12-31).</summary>
    public void SetStripOverwrites(string name, bool layerB, double llrf, string rebarMaterial) => SetStripOverwrites(name, layerB, llrf, rebarMaterial, "Column", true);

    public void SetStripOverwrites(string name, bool layerB, double llrf, string rebarMaterial, string designType, bool design, bool ignorePT = false, (double Top, double Bottom)? covers = null, bool otherLayer = false)
    {
        var strips = List(ObjectsSection, StripList, "strips");
        var strip = strips.FirstOrDefault(s => s.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The file has no strip {name}.");
        var f = strip.Items!;
        if (IsSafe20 && f.Count <= 42)
        {
            if (otherLayer) throw Refused($"strip {name} on neither layer A nor B, which no SAFE 20.1 save showed");
            // The user's own covers in the fields of the same record in ETABS (OW11): 15 the cover type, 19 and 20 the covers, which
            // hold the preferences' in every strip of RC-PN (Ahmed 2026-12-30; no SAFE save shows a strip with its own).
            if (f[15].Number is not (0 or 1)) throw Refused($"strip {name}, whose cover type no save showed");
            if (covers is null && f[15].Number == 1)
            {
                var (top, bottom) = StripCovers();
                SetDouble(f[19], top); SetDouble(f[20], bottom);
                f[StripLayer].Number = 1; // layer A's covers; the step for the layer puts layer B's a bar lower
                f[15].Number = 0;
                NotProven($"strip {name}'s covers back to the preferences");
            }
            SetSafe20StripOverwrites(f, name, layerB, llrf, rebarMaterial, designType, design, ignorePT);
            if (covers is var (t20, b20))
            {
                SetDouble(f[19], t20); SetDouble(f[20], b20);
                f[15].Number = 1;
                NotProven($"strip {name}'s user specified covers");
                Changed();
            }
            return;
        }
        if (covers is not null) NotProvenIn227($"strip {name}'s user specified covers");
        if (f.Count <= 37 || f[2].Number is not (0 or 1 or 2)) throw Refused($"strip {name}, whose layer field no save showed");
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var at = materials.FindIndex(m => m.Field("Name")?.Text == rebarMaterial);
        if (at < 0) throw new InvalidDataException($"The file has no material {rebarMaterial}.");
        var layer = otherLayer ? 0 : layerB ? 2 : 1;
        if (f[15].Number is not (0 or 1)) throw Refused($"strip {name}, whose cover type no save showed");
        var had = f[15].Number == 1;
        if (covers is null && had)
        {
            var (top, bottom) = StripCovers();
            SetDouble(f[19], top); SetDouble(f[20], bottom);
            f[2].Number = 1; // layer A's covers; the step below puts layer B's a bar lower
            f[15].Number = 0;
            NotProvenInEtabs($"strip {name}'s covers back to the preferences");
        }
        if (covers is var (userTop, userBottom))
        {
            SetDouble(f[19], userTop); SetDouble(f[20], userBottom);
            f[15].Number = 1;
            f[2].Number = layer;
        }
        else if (otherLayer) f[2].Number = 0;
        else if (f[2].Number != layer)
        {
            if (f[2].Number == 0)
            {
                // From neither layer: the preferences' covers, which are layer A's; the step below puts layer B's a bar lower.
                var (top, bottom) = StripCovers();
                SetDouble(f[19], top); SetDouble(f[20], bottom);
                f[2].Number = 1;
                NotProvenInEtabs($"strip {name} moved from layer Other to {(layerB ? "B" : "A")}");
            }
            var pref = Model.Section(8).Field("ConcreteSlab")?.Items ?? throw NoTemplate("the concrete slab design preferences");
            var rebars = Model.Section(PropertiesSection).Field("Rebars")?.Items ?? throw NoTemplate("the rebar sizes");
            if (pref.Count <= 114 || pref[114].Number is var bar && (bar < 1 || bar > rebars.Count)) throw NoTemplate("the slab preferences' bar size");
            var diameter = (rebars[(int)pref[114].Number - 1].Field("Diameter") ?? throw NoTemplate("a rebar diameter")).Double;
            var step = layerB ? diameter : -diameter;
            if (f[2].Number != layer) foreach (var k in new[] { 19, 20 }) SetDouble(f[k], f[k].Double + step);
            f[2].Number = layer;
        }
        SetDouble(f[37], llrf);
        f[14].Number = at + 1;
        SetStripDesign(f, name, designType, design, ignorePT);
        Changed();
    }

    const double OnLine = 1e-6;
    const int MarkNormal = 0, MarkBandCorner = 1, MarkAreaCorner = 2, MarkFreeStart = 3, MarkFreeEnd = 4, MarkSupport = 6, MarkStripSupport = 7;

    /// <summary>The station spacing and the cut offset of a new strip: the floor mesh's largest size and twice the merge
    /// tolerance (series 750 and 2 -> 4 mm; the run copy's N07-N11, 2026-12-05: 1 and 0.001 -> 0.002 m).</summary>
    (double Spacing, double Offset) StripMesh()
    {
        var s1 = Model.Section(1);
        var run = s1.Items?.FirstOrDefault(v => v.Class == "RunArray") ?? throw NoTemplate("the run options");
        var bytes = EdbModel.RunBytes(run);
        if (bytes.Length < 64) throw NoTemplate("the floor mesh size");
        var spacing = BitConverter.ToDouble(bytes, 48);
        var merge = s1.Items![7].Items![1].Double;
        if (!(spacing > 0) || !(merge > 0)) throw Refused("a strip in a model with no floor mesh size or merge tolerance");
        return (spacing, 2 * merge);
    }

    (double Top, double Bottom) StripCovers()
    {
        var pref = Model.Section(8).Field("ConcreteSlab")?.Items ?? throw NoTemplate("the concrete slab design preferences");
        var rebars = Model.Section(PropertiesSection).Field("Rebars")?.Items ?? throw NoTemplate("the rebar sizes");
        // SAFE 20.1's bar is at 109 (RC-PN: #6, with 0.75 for each cover before it), five before ETABS's; the covers go with it.
        var at = IsSafe20 ? Safe20PreferredBar : 114;
        if (pref.Count <= at || pref[at].Number is var bar && (bar < 1 || bar > rebars.Count) || pref[at - 2].Kind != Kind.Double || pref[at - 1].Kind != Kind.Double) throw NoTemplate("the slab preferences' bar size");
        var half = (rebars[(int)pref[at].Number - 1].Field("Diameter") ?? throw NoTemplate("a rebar diameter")).Double / 2;
        return (pref[at - 2].Double + half, pref[at - 1].Double + half);
    }

    /// <summary>Whether the floor mesh is general (run record byte 28 = 3) rather than rectangular (1).</summary>
    bool StripMeshGeneral()
    {
        var run = Model.Section(1).Items?.FirstOrDefault(v => v.Class == "RunArray") ?? throw NoTemplate("the run options");
        return EdbModel.RunBytes(run)[28] switch { 3 => true, 1 => false, var b => throw Refused($"a strip in a model whose floor mesh type ({b}) no capture showed") };
    }

    /// <summary>The design stations of a one-segment strip as ETABS 23.2 saves them (121, 414, 501-507). The strip is
    /// broken at its ends and at each column on its line (supports, numbered from 1, mark 6) and where a corner of a
    /// floor or opening of its level falls along it (mark 2, also for corners away from the strip: CSA2 of 507 on
    /// y = 6 m breaks at 2 and 4 m from the opening at y 2-4 m). Each part is split into equal parts no longer than
    /// 750. Each station has two cuts 4 before and after it, across the strip's width there. An end without a column is
    /// kept as N06 kept its ends (start mark 3, end mark 4 numbered as a support). What the series did not show is
    /// refused: a column within the strip's width off its line or a wall corner inside it. A beam crossing it is a
    /// break of mark 4 numbered as a support (N06).</summary>
    (List<Value> Stations, double Spacing) StripStations(long story, double x1, double y1, double x2, double y2, double z, double length, StripWidths widths, List<Value> joints, Value? self = null, bool bend = false)
    {
        double ux = (x2 - x1) / length, uy = (y2 - y1) / length;
        // Divided by the length last, as ETABS does (N07: 0.2715044878105723 to the last digit).
        double Along(Value j) => ((j.Items![JX].Double - x1) * (x2 - x1) + (j.Items[JY].Double - y1) * (y2 - y1)) / length;
        double Across(Value j) => -(j.Items![JX].Double - x1) * uy + (j.Items[JY].Double - y1) * ux;
        Value Joint(Value position) => joints[(int)position.Number - 1];
        bool OnLevel(Value j) => j.Items![JStory].Number == story && Math.Abs(j.Items[JZ].Double - z) <= OnLine * Math.Max(1, Math.Abs(z));
        var tolerance = OnLine * Math.Max(1, length);
        bool AlongOrSquare(Value a, Value b)
        {
            double ex = b.Items![JX].Double - a.Items![JX].Double, ey = b.Items[JY].Double - a.Items[JY].Double, e = Math.Sqrt(ex * ex + ey * ey);
            return e > 0 && Math.Min(Math.Abs(ex * uy - ey * ux), Math.Abs(ex * ux + ey * uy)) <= 1e-3 * e;
        }

        var supports = new List<double>();
        var crossings = new List<double>();
        var startOnBeam = false;
        foreach (var frame in List(ObjectsSection, FrameList, "frames"))
        {
            var ff = frame.Items!;
            var ends = (ff[FJoints].Items ?? []).Select(Joint).Where(OnLevel).ToList();
            if (ends.Count == 0) continue;
            if (ff[FKind].Number == ColumnKind)
            {
                foreach (var j in ends)
                {
                    double t = Along(j), across = Across(j), c = Math.Abs(across);
                    if (t < -tolerance || t > length + tolerance) continue;
                    if (c <= tolerance) supports.Add(Math.Clamp(t, 0, length));
                    else if (c < (across > 0 ? Math.Max(widths.Left, widths.EndLeft) : Math.Max(widths.Right, widths.EndRight)))
                    {
                        // Such a column is no support of the strip in SAFE 20.1's file, as one outside its width is not (Ahmed 2026-12-23).
                        if (!IsSafe20 && !IsSafe227) throw Refused("a strip with a column within its width off its line; the series' columns were on the line");
                        NotProvenIn227("a strip with a column beside its line");
                    }
                }
            }
            else if (ends.Count == 2)
            {
                // A beam whose ends lie on two sides of the strip line crosses it.
                double c0 = Across(ends[0]), c1 = Across(ends[1]);
                if (Math.Abs(c0) > tolerance && Math.Abs(c1) > tolerance && Math.Sign(c0) != Math.Sign(c1))
                {
                    var t = Along(ends[0]) + (Along(ends[1]) - Along(ends[0])) * c0 / (c0 - c1);
                    // ETABS breaks the strip there as at an end of its own: mark 4, numbered as a support (N06 on the
                    // run copy, 2026-12-05: B591, B606, B36, B10 and B73 of its level cross it at 4.7409, 18.3196,
                    // 30.2208, 32.1672 and 90.7092 m, each a station of mark 4; define_strip refused this in the 0.4.115
                    // every-command test).
                    if (t > tolerance && t < length - tolerance) crossings.Add(t);
                    // One the strip starts on (a floor's edge beam) makes its start a mark 4 too, numbered 1 (STW1 of 2026-12-23).
                    else if (Math.Abs(t) <= tolerance) startOnBeam = true;
                }
            }
        }
        // SAFE 20.1 also supports a strip where a strip of the other direction crosses it, as a station of mark 7, and marks
        // a column there 7 as well: CSA1 of Ehab's strip-new.FDB (issue 784, 2026-12-17) on no column line has its four
        // supports where CSB5 to CSB8 cross it, and RC-PN's CSA5-CSA8 have 7 at their columns, which turn 6 once CSB5-CSB8
        // are deleted (strip-nocross-base.FDB).
        var stripSupports = IsSafe20 ? StripCrossings(x1, y1, x2, y2, length, tolerance, self) : [];
        // An end where no column stands (every-button test 2026-12-06: CPM-STRIP, drawn by hand on the run copy) is kept
        // as ETABS's N06 kept its ends, neither on a column: the start a station of its own (mark 3) counted with no
        // support, the end one (mark 4) numbered as the next support.
        var held = supports.Concat(stripSupports).ToList();
        var (startFree, endFree) = (!held.Any(t => t <= tolerance), !held.Any(t => t >= length - tolerance));
        var (spacing, offset) = StripMesh();

        // Two rules, by the floor mesh. A general mesh (the series, mm): every corner of a floor or opening of the level
        // projected along the strip, however far off it (mark 2). A rectangular mesh (the run copy, m; N07-N11,
        // 2026-12-05): only corners of the level's areas (walls, floors, openings) within the strip's width either
        // side (mark 1), even a hair before its start (N10: F50's corner 0.0038 m before it, within twice the cut
        // offset); corners further off (N07 c -1.05, N09 c 2.1, floor corners 2.3 m away) and corners well before the
        // start (N08 t -0.36, N10 -0.37) make no break.
        var general = StripMeshGeneral();
        var corners = new List<(double t, int mark)>();
        foreach (var shell in List(ObjectsSection, ShellList, "shells"))
        {
            var sf = shell.Items!;
            if (sf[SStory].Number != story) continue;
            var around = (sf[SJoints].Items ?? []).Select(Joint).ToList();
            // A floor with no edge along the strip or square to it makes no break: ETABS's own bent strip STB1 (2026-12-23) runs
            // at 45 degrees over a square floor, whose corners fall on both its segments, and has none.
            if (general && !around.Where((j, i) => AlongOrSquare(j, around[(i + 1) % around.Count])).Any()) continue;
            foreach (var j in around)
            {
                var t = Along(j);
                if (general)
                {
                    if (t <= tolerance || t >= length - tolerance) continue;
                    if (sf[SKind].Number == FloorKind) corners.Add((t, MarkAreaCorner));
                    // A wall's corner makes none, on the strip's line or beside it (STW1 and STW2 of 2026-12-23).
                    continue;
                }
                var (at, across) = (Math.Clamp(t / length, 0, 1), Across(j));
                if (Math.Abs(across) > (across > 0 ? widths.LeftAt(at) : widths.RightAt(at)) + tolerance) continue;
                if (t < -2 * offset || t > length + 2 * offset) continue;
                if (Math.Abs(t) <= tolerance || Math.Abs(t - length) <= tolerance) continue;
                if (t > length) throw Refused("a strip with an area corner just past its end; the captures showed one only before its start");
                corners.Add((t, MarkBandCorner));
            }
        }

        // Break points in order, a support winning over a corner at the same place.
        var breaks = supports.Select(t => (t, mark: MarkSupport)).Concat(stripSupports.Select(t => (t, mark: MarkStripSupport))).Concat(crossings.Select(t => (t, mark: MarkFreeEnd))).Concat(corners)
            .OrderBy(p => p.t).ThenByDescending(p => p.mark).ToList();
        var points = new List<(double t, int mark)>();
        foreach (var p in breaks)
            if (points.Count == 0 || p.t - points[^1].t > tolerance) points.Add(p);
        if (startFree)
        {
            points.RemoveAll(p => Math.Abs(p.t) <= tolerance);
            points.Insert(points.FindIndex(p => p.t > 0) is var at && at >= 0 ? at : points.Count, (0, (startOnBeam || bend) && !IsSafe20 && !IsSafe227 ? MarkFreeEnd : MarkFreeStart));
        }
        else
        {
            var first = points.FindIndex(p => p.mark is MarkSupport or MarkStripSupport);
            points[first] = (0, points[first].mark);
        }
        if (endFree)
        {
            points.RemoveAll(p => p.t >= length - tolerance);
            points.Add((length, MarkFreeEnd));
        }
        else points[^1] = (length, points.Last(p => p.mark is MarkSupport or MarkStripSupport).mark);

        // A station holds all its checks, some 130 kB: strips over a very wide grid with a fine mesh came to 74,000 of them and 10 GB (fault
        // F24, 2027-01-02). A strip takes no more than the file has room for, and the save says that they stand further apart.
        var most = List(ObjectsSection, StripList, "strips").Where(x => x != self).Sum(x => StripStationsOf(x.Items!).Count()) switch { < 2000 => 400, < 6000 => 100, _ => 25 };
        if (length / spacing > most)
        {
            var apart = $"a strip {N(length)} long with {most} stations, further apart than the floor mesh of {N(spacing)}";
            NotProven(apart); NotProvenInEtabs(apart);
            spacing = length / most;
        }
        var stations = new List<(double d, int mark)> { points[0] };
        for (var k = 1; k < points.Count; k++)
        {
            double from = points[k - 1].t, to = points[k].t;
            var parts = (int)Math.Ceiling((to - from) / spacing - 1e-9);
            for (var p = 1; p < parts; p++) stations.Add((from + p * (to - from) / parts, MarkNormal));
            stations.Add((to, points[k].mark));
        }

        var theta = Math.Atan2(y2 - y1, x2 - x1);
        double sin = Math.Sin(theta), cos = Math.Cos(theta);
        var list = new List<Value>();
        var support = 0;
        foreach (var (d, mark) in stations)
        {
            var station = Blank("S_StripStation", 2);
            var s = station.Items!;
            SetDoubles(s, (0, d), (1, x1 + d / length * (x2 - x1)), (2, y1 + d / length * (y2 - y1)), (3, z));
            if (mark is MarkSupport or MarkStripSupport or MarkFreeEnd)
            {
                support++;
                s[4].Number = support;
                s[5].Number = support == 1 ? -1 : support - 1;
                s[6].Number = support;
            }
            else
            {
                // Before the first support (N10: an area corner 0.0038 m before the start) both read -1.
                s[4].Number = 0;
                s[5].Number = support == 0 ? -1 : support;
                s[6].Number = support == 0 ? -1 : support;
            }
            s[7].Number = mark;
            var (left, right) = (widths.LeftAt(d / length), widths.RightAt(d / length));
            s[8] = Named(StripCut(d - offset), s[8].Name);
            s[9] = Named(StripCut(d + offset), s[9].Name);
            list.Add(station);

            Value StripCut(double c)
            {
                double cx = x1 + c / length * (x2 - x1), cy = y1 + c / length * (y2 - y1);
                var cut = Blank("S_StripStationCut", 1);
                SetDouble(cut.Items![0], c);
                var design = Blank("S_StripStationCutDesign", 6);
                var e = design.Items!;
                // From the right side of the strip to its left (502 along y: x +1 m first; 505 reversed: y +1 m first).
                SetDoubles(e, (0, cx + right * sin), (1, cy - right * cos), (2, z), (3, cx - left * sin), (4, cy + left * cos), (5, z));
                // The whole width as a 4-byte float over fields 6 to 8 (17530 = the high half of 1000f, 17658 of 2000f).
                var total = BitConverter.GetBytes((float)(left + right));
                e[6].Number = total[0]; e[7].Number = total[1]; e[8].Number = BitConverter.ToUInt16(total, 2);
                e[203].Number = 3;
                e[204].Items = Enumerable.Range(0, 3).Select(_ => StressCheck()).ToList();
                cut.Items[17] = Named(design, cut.Items[17].Name);
                return cut;
            }
        }
        return (list, spacing);
    }

    /// <summary>Where the strips of the file cross a new strip's line (from x1, y1 along it), each within its own segment:
    /// SAFE 20.1's supports of mark 7.</summary>
    List<double> StripCrossings(double x1, double y1, double x2, double y2, double length, double tolerance, Value? self)
    {
        var found = new List<double>();
        double dx = x2 - x1, dy = y2 - y1;
        foreach (var strip in List(ObjectsSection, StripList, "strips").Where(s => s != self))
            foreach (var segment in strip.Items![5].Items ?? [])
            {
                var g = segment.Items!;
                double ax = g[0].Double, ay = g[1].Double, ex = g[2].Double - ax, ey = g[3].Double - ay;
                var cross = dx * ey - dy * ex;
                if (Math.Abs(cross) <= 1e-9 * length * Math.Sqrt(ex * ex + ey * ey)) continue; // parallel
                var t = ((ax - x1) * ey - (ay - y1) * ex) / cross; // along the new strip, 0 to 1
                var u = ((ax - x1) * dy - (ay - y1) * dx) / cross; // along the other strip's segment, 0 to 1
                if (t * length < -tolerance || t * length > length + tolerance || u < 0 || u > 1) continue;
                found.Add(Math.Clamp(t * length, 0, length));
            }
        return found;
    }

    /// <summary>One of a cut's three empty stress checks: four zero records of 29 bytes (121, 501-507).</summary>
    Value StressCheck()
    {
        var check = Blank("S_PTStressCheck", 1);
        var fields = Model.Layouts.Of("S_PTStressCheckData<S_PTStressCheck", 2, Model.Version) ?? throw NoTemplate("the layout of a stress check's data");
        for (var k = 2; k <= 5; k++)
            check.Items![k] = new Value { Kind = check.Items[k].Kind, Name = check.Items[k].Name, Class = "S_PTStressCheckData", Format = 2, Items = BlankFields(fields) };
        return check;
    }

    /// <summary>Sets an integer or double field as the template holds it.</summary>
    static void SetNumber(Value v, double d)
    {
        if (v.Kind is Kind.Double) SetDouble(v, d);
        else v.Number = (long)d;
    }
}
