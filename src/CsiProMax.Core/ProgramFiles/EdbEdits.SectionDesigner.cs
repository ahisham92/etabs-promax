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
    public void AddStrip(string name, string jointI, string jointJ, double width, double endWidth)
    {
        var items = Model.Section(ObjectsSection).Items;
        if (items is null || items.Count <= StripList || items[StripList].Kind is not (Kind.List or Kind.ListNoFlag))
            throw new InvalidDataException($"Section {ObjectsSection} has no list of strips where the program keeps it.");
        var strips = items[StripList].Items ??= [];
        if (strips.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second strip named {name}");
        if (width <= 0 || endWidth <= 0) throw Refused("a strip with no width");
        var joints = List(ObjectsSection, JointList, "joints");
        var a = Find(joints, JName, jointI, "joint", "Joint", 8);
        var b = Find(joints, JName, jointJ, "joint", "Joint", 8);
        if (a == b) throw Refused("a strip from a joint to itself");
        var fa = a.Items!; var fb = b.Items!;
        if (fa[JStory].Number != fb[JStory].Number || fa[JZ].Double != fb[JZ].Double)
            throw Refused($"a strip from joint {jointI} to joint {jointJ} on another level; the series drew one on a level");
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var rebars = materials.Select((m, k) => (m, k)).Where(t => t.m.Field("Type")?.Number == RebarMaterialType).ToList();
        // The first rebar material in the model's list: the run copy's N06 (2026-12-05), with FY 550 then FY 420, took FY 550.
        if (rebars.Count == 0) throw Refused("a strip in a model with no rebar material; the strips of ETABS's saves took the first one");

        double x1 = fa[JX].Double, y1 = fa[JY].Double, x2 = fb[JX].Double, y2 = fb[JY].Double, z = fa[JZ].Double;
        var length = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
        var segment = Blank("S_StripSegment", 2);
        var g = segment.Items!;
        SetDoubles(g, (0, x1), (1, y1), (2, x2), (3, y2), (4, length), (6, width), (7, width), (8, endWidth), (9, endWidth), (12, z), (13, z));
        var (stations, spacing) = StripStations(fa[JStory].Number, x1, y1, x2, y2, z, length, width, endWidth, joints);
        g[10].Number = stations.Count;
        g[11].Items = stations;

        var strip = Blank("S_PTStressCheckData", 2);
        var f = strip.Items!;
        SetText(f[0], name);
        f[2].Number = 1; f[3].Number = 1; f[4].Number = 1;
        f[5].Items = [segment];
        var ia = joints.IndexOf(a) + 1; var ib = joints.IndexOf(b) + 1;
        f[6].Items = [new Value { Kind = Kind.Int32, Number = ia }, new Value { Kind = Kind.Int32, Number = ib }];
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
        f[42].Number = fa[JStory].Number; f[43].Number = 1;
        strips.Add(strip);
        Connect(a, StripObject, strips.Count);
        Connect(b, StripObject, strips.Count);
        Changed();
    }

    const double OnLine = 1e-6;
    const int MarkNormal = 0, MarkBandCorner = 1, MarkAreaCorner = 2, MarkSupport = 6;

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
        if (pref.Count <= 114 || pref[114].Number is var bar && (bar < 1 || bar > rebars.Count)) throw NoTemplate("the slab preferences' bar size");
        var half = (rebars[(int)pref[114].Number - 1].Field("Diameter") ?? throw NoTemplate("a rebar diameter")).Double / 2;
        return (pref[112].Double + half, pref[113].Double + half);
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
    /// 750. Each station has two cuts 4 before and after it, across the strip's width there. What the series did not
    /// show is refused: an end without a column, a column within the strip's width off its line, a wall corner or a
    /// beam crossing inside it.</summary>
    (List<Value> Stations, double Spacing) StripStations(long story, double x1, double y1, double x2, double y2, double z, double length, double width, double endWidth, List<Value> joints)
    {
        double ux = (x2 - x1) / length, uy = (y2 - y1) / length;
        // Divided by the length last, as ETABS does (N07: 0.2715044878105723 to the last digit).
        double Along(Value j) => ((j.Items![JX].Double - x1) * (x2 - x1) + (j.Items[JY].Double - y1) * (y2 - y1)) / length;
        double Across(Value j) => -(j.Items![JX].Double - x1) * uy + (j.Items[JY].Double - y1) * ux;
        Value Joint(Value position) => joints[(int)position.Number - 1];
        bool OnLevel(Value j) => j.Items![JStory].Number == story && Math.Abs(j.Items[JZ].Double - z) <= OnLine * Math.Max(1, Math.Abs(z));
        var tolerance = OnLine * Math.Max(1, length);

        var supports = new List<double>();
        foreach (var frame in List(ObjectsSection, FrameList, "frames"))
        {
            var ff = frame.Items!;
            var ends = (ff[FJoints].Items ?? []).Select(Joint).Where(OnLevel).ToList();
            if (ends.Count == 0) continue;
            if (ff[FKind].Number == ColumnKind)
            {
                foreach (var j in ends)
                {
                    double t = Along(j), c = Math.Abs(Across(j));
                    if (t < -tolerance || t > length + tolerance) continue;
                    if (c <= tolerance) supports.Add(Math.Clamp(t, 0, length));
                    else if (c < Math.Max(width, endWidth)) throw Refused("a strip with a column within its width off its line; the series' columns were on the line");
                }
            }
            else if (ends.Count == 2)
            {
                // A beam whose ends lie on two sides of the strip line crosses it.
                double c0 = Across(ends[0]), c1 = Across(ends[1]);
                if (Math.Abs(c0) > tolerance && Math.Abs(c1) > tolerance && Math.Sign(c0) != Math.Sign(c1))
                {
                    var t = Along(ends[0]) + (Along(ends[1]) - Along(ends[0])) * c0 / (c0 - c1);
                    if (t > tolerance && t < length - tolerance) throw Refused("a strip that a beam crosses; the series' beams met it at columns");
                }
            }
        }
        if (!supports.Any(t => t <= tolerance) || !supports.Any(t => t >= length - tolerance))
            throw Refused("a strip with an end where no column stands; the series' strips ended at columns");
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
            foreach (var j in (sf[SJoints].Items ?? []).Select(Joint))
            {
                var t = Along(j);
                if (general)
                {
                    if (t <= tolerance || t >= length - tolerance) continue;
                    if (sf[SKind].Number == FloorKind) corners.Add((t, MarkAreaCorner));
                    else if (!supports.Any(s => Math.Abs(s - t) <= tolerance)) throw Refused("a strip along which a wall corner falls in a general floor mesh; the series had none");
                    continue;
                }
                var w = width + Math.Clamp(t / length, 0, 1) * (endWidth - width);
                if (Math.Abs(Across(j)) > w + tolerance) continue;
                if (t < -2 * offset || t > length + 2 * offset) continue;
                if (Math.Abs(t) <= tolerance || Math.Abs(t - length) <= tolerance) continue;
                if (t > length) throw Refused("a strip with an area corner just past its end; the captures showed one only before its start");
                corners.Add((t, MarkBandCorner));
            }
        }

        // Break points in order, a support winning over a corner at the same place.
        var breaks = supports.Select(t => (t, mark: MarkSupport)).Concat(corners)
            .OrderBy(p => p.t).ThenByDescending(p => p.mark).ToList();
        var points = new List<(double t, int mark)>();
        foreach (var p in breaks)
            if (points.Count == 0 || p.t - points[^1].t > tolerance) points.Add(p);
        var first = points.FindIndex(p => p.mark == MarkSupport);
        points[first] = (0, MarkSupport);
        points[^1] = (length, MarkSupport);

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
            if (mark == MarkSupport)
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
            var w = width + d / length * (endWidth - width);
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
                SetDoubles(e, (0, cx + w * sin), (1, cy - w * cos), (2, z), (3, cx - w * sin), (4, cy + w * cos), (5, z));
                // The whole width as a 4-byte float over fields 6 to 8 (17530 = the high half of 1000f, 17658 of 2000f).
                var total = BitConverter.GetBytes((float)(2 * w));
                e[6].Number = total[0]; e[7].Number = total[1]; e[8].Number = BitConverter.ToUInt16(total, 2);
                e[203].Number = 3;
                e[204].Items = Enumerable.Range(0, 3).Select(_ => StressCheck()).ToList();
                cut.Items[17] = Named(design, cut.Items[17].Name);
                return cut;
            }
        }
        return (list, spacing);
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
