using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>Builds and edits a model in everyday terms (a column at x, y on a story; a slab on these corners), taking
/// care of ETABS's plan points, object labels and per-story assignments. Coordinates are in the model's length unit.</summary>
public static class ModelEdit
{
    /// <summary>Points closer than this in plan are the same point (model length units).</summary>
    public const double Tolerance = 1e-6;

    /// <summary>
    /// A new, empty model with ETABS 23's own defaults: its materials, rebar sizes, analysis options, mass source,
    /// design preferences and the Dead and Live load patterns, as ETABS exports a new model (kN, m). ETABS refuses a
    /// text file that lacks these, so every model starts from them. Stories, grids and members are yours to add.
    /// </summary>
    public static StructuralModel New(string title, double baseElevation = 0)
    {
        var m = Seed.Etabs23();
        m.Title = title;
        m.Stories = [new Story { Name = "Base", Elevation = baseElevation }];
        m.Grids.Clear(); m.Points.Clear(); m.Lines.Clear(); m.Areas.Clear();
        m.PointAssigns.Clear(); m.LineAssigns.Clear(); m.AreaAssigns.Clear();
        m.PointLoads.Clear(); m.LineLoads.Clear(); m.AreaLoads.Clear();
        var info = m.Passthrough.Find(s => s.Heading == "PROJECT INFORMATION");
        if (info is not null) info.Lines = [E2kText.Line(["PROJECTINFO", "MODELNAME", E2kText.Quote(title)])];
        return m;
    }

    /// <summary>The concrete ETABS's default model comes with.</summary>
    public const string DefaultConcrete = "C30/37";

    /// <summary>The concrete a tool takes when none is named: ETABS's default one when the model has it, else the model's
    /// own first concrete (a model read from SAP2000 or SAFE has only the file's materials, the audit of 2026-12-04).</summary>
    public static string ConcreteOf(StructuralModel m) =>
        m.Materials.Exists(x => x.Name == DefaultConcrete) ? DefaultConcrete : m.Materials.Find(x => x.IsConcrete)?.Name ?? DefaultConcrete;
    private const string DefaultRebar = "DefaultRebar_500";

    public static Story AddStory(this StructuralModel m, string name, double height)
    {
        // Coordinates are kept to five places: a story lower than that stands on the level below it, and the program's file loses it.
        if (!(Math.Round(height, 5) > 0)) throw new ArgumentException($"Story '{name}' needs a height above 0.");
        if (m.StoryIndex(name) >= 0) throw new ArgumentException($"There is already a story named '{name}'.");
        var story = new Story { Name = name, Height = height };
        m.Stories.Add(story);
        return story;
    }

    public static void AddGrid(this StructuralModel m, string label, string direction, double coordinate) =>
        m.Grids.Add(new GridLine
        {
            Label = label, Direction = direction.ToUpperInvariant(), Coordinate = coordinate,
            Extra = ["VISIBLE", "\"Yes\"", "BUBBLELOC", direction.Equals("X", StringComparison.OrdinalIgnoreCase) ? "\"End\"" : "\"Start\""],
        });

    /// <summary>A length given in metres, in the model's length unit (a model in mm or in takes its covers in mm or in).</summary>
    public static double FromMetres(this StructuralModel m, double metres) =>
        metres / (CsiProMax.CsiTables.ModelTables.UnitFactor(m.Units.Length) ?? 1);

    /// <summary>A weight per volume given in kN/m³, in the model's force per length³.</summary>
    public static double FromKnPerM3(this StructuralModel m, double knPerM3)
    {
        double toN = CsiProMax.CsiTables.ModelTables.UnitFactor(m.Units.Force) ?? 1000, toM = CsiProMax.CsiTables.ModelTables.UnitFactor(m.Units.Length) ?? 1;
        return knPerM3 * 1000 / toN * toM * toM * toM;
    }

    /// <summary>The usual normal-weight concrete, 25 kN/m³, in the model's units.</summary>
    public static double ConcreteUnitWeight(this StructuralModel m) => m.FromKnPerM3(25);

    public static Material AddConcrete(this StructuralModel m, string name, double fc, double elasticModulus, double weightPerVolume)
    {
        var material = new Material
        {
            Name = name,
            Lines =
            [
                ["TYPE", "\"Concrete\"", "GRADE", E2kText.Quote(name), "WEIGHTPERVOLUME", E2kText.Number(weightPerVolume)],
                ["SYMTYPE", "\"Isotropic\"", "E", E2kText.Number(elasticModulus), "U", "0.2", "A", E2kText.Number(9.9e-6 * ModelUnits.TempC(m.Units.Temperature))], // 9.9E-6 a degree Celsius is 5.5E-6 a degree Fahrenheit (2027-01-02)
                ["FC", E2kText.Number(fc)],
            ],
        };
        m.Materials.Add(material);
        return material;
    }

    /// <summary>A rectangular concrete column or beam section, with the reinforcement data ETABS keeps beside it
    /// (ETABS's defaults for a new section: designed, not checked).</summary>
    public static FrameSection AddRectangularSection(this StructuralModel m, string name, string material, double depth, double width, bool beam)
    {
        var section = new FrameSection
        {
            Name = name,
            Lines = [["MATERIAL", E2kText.Quote(material), "SHAPE", "\"Concrete Rectangular\"", "D", E2kText.Number(depth), "B", E2kText.Number(width)]],
        };
        m.FrameSections.Add(section);
        m.AddRebarLine(name, beam);
        return section;
    }

    /// <summary>The rebar line of a new concrete rectangle, a beam's or a column's, with the program's own defaults.</summary>
    public static void AddRebarLine(this StructuralModel m, string name, bool beam)
    {
        var rebar = m.Materials.Find(x => x.Type.Equals("Rebar", StringComparison.OrdinalIgnoreCase))?.Name ?? DefaultRebar;
        // A SAP2000 model may have no bar material at all, and a bar material no model has is refused at the save: the Engine's own comes with the section.
        if (m.Target == "sap2000" && !m.Materials.Exists(x => x.Name.Equals(rebar, StringComparison.OrdinalIgnoreCase))
            && ModelUnits.Known(m.Units) && ModelUnits.Convert(New("seed"), m.Units).Materials.Find(x => x.Name == DefaultRebar) is { } bar) m.Materials.Add(bar);
        string[] bars = ["CONCRETESECTION", E2kText.Quote(name), "LONGBARMATERIAL", E2kText.Quote(rebar), "CONFINEBARMATERIAL", E2kText.Quote(rebar)];
        // ETABS's defaults in SI (covers 60 and 40 mm, a 20 mm bar, 10 mm ties at 150 mm), in the model's own units: ETABS
        // reads these numbers in the model's units, so a model in mm or kip-in would otherwise get 0.06 mm covers.
        string L(double metres) => E2kText.Number(m.FromMetres(metres));
        string A(double squareMetres) => E2kText.Number(m.FromMetres(1) * m.FromMetres(1) * squareMetres);
        var line = beam
            ? E2kText.Line(bars, ["TYPE", "\"Beam\"", "COVERTOP", L(0.06), "COVERBOTTOM", L(0.06), "ATI", "0", "ABI", "0", "ATJ", "0", "ABJ", "0"])
            : E2kText.Line(bars, ["TYPE", "\"Column\"", "PATTERN", "\"R-5-3\"", "TRANSREINF", "\"TIES\"", "DESIGNCHECK", "\"DESIGN\"", "COVER", L(0.04),
                "LONGBARAREA", A(0.0003142), "CONFINEBARAREA", A(7.85E-05), "CONFINEBARSPACING", L(0.15), "NUMCONFINEBARS3", "3", "NUMCONFINEBARS2", "3"]);
        var concrete = m.Passthrough.Find(s => s.Heading == "CONCRETE SECTIONS");
        if (concrete is null) m.Passthrough.Add(concrete = new RawSection { Heading = "CONCRETE SECTIONS", After = "FRAME SECTIONS" });
        concrete.Lines.Add(line);
    }

    public static ShellSection AddSlabSection(this StructuralModel m, string name, string material, double thickness)
    {
        var section = new ShellSection
        {
            Name = name,
            Lines = [["PROPTYPE", "\"Slab\"", "MATERIAL", E2kText.Quote(material), "MODELINGTYPE", "\"ShellThin\"", "SLABTYPE", "\"Slab\"", "SLABTHICKNESS", E2kText.Number(thickness)]],
        };
        m.ShellSections.Add(section);
        return section;
    }

    public static ShellSection AddWallSection(this StructuralModel m, string name, string material, double thickness)
    {
        var section = new ShellSection
        {
            Name = name,
            Lines = [["PROPTYPE", "\"Wall\"", "MATERIAL", E2kText.Quote(material), "MODELINGTYPE", "\"ShellThin\"", "WALLTHICKNESS", E2kText.Number(thickness)]],
        };
        m.ShellSections.Add(section);
        return section;
    }

    /// <summary>The plan point at (x, y), made if there is none there yet.</summary>
    public static PlanPoint PointAt(this StructuralModel m, double x, double y)
    {
        var point = m.Points.Find(p => p.Below == 0 && Math.Abs(p.X - x) <= Tolerance && Math.Abs(p.Y - y) <= Tolerance);
        if (point is not null) return point;
        point = new PlanPoint { Name = NextName(m.Points.Select(p => p.Name), ""), X = x, Y = y };
        m.Points.Add(point);
        return point;
    }

    public static LineAssign AddColumn(this StructuralModel m, double x, double y, string story, string section)
    {
        var p = m.PointAt(x, y);
        return m.AssignLine(LineKind.Column, p, p, 1, "C", story, section);
    }

    public static LineAssign AddBeam(this StructuralModel m, double x1, double y1, double x2, double y2, string story, string section)
    {
        var i = m.PointAt(x1, y1); var j = m.PointAt(x2, y2);
        if (i == j) throw new ArgumentException("A beam needs two different ends.");
        return m.AssignLine(LineKind.Beam, i, j, 0, "B", story, section);
    }

    /// <summary>A brace from (x1, y1) one story below to (x2, y2) on the story.</summary>
    public static LineAssign AddBrace(this StructuralModel m, double x1, double y1, double x2, double y2, string story, string section)
    {
        var i = m.PointAt(x1, y1); var j = m.PointAt(x2, y2);
        return m.AssignLine(LineKind.Brace, i, j, 1, "D", story, section);
    }

    private static LineAssign AssignLine(this StructuralModel m, LineKind kind, PlanPoint i, PlanPoint j, int below, string prefix, string story, string section)
    {
        m.RequireStory(story, kind == LineKind.Beam || below == 0 ? 0 : 1); // a brace in a floor's plane stands on its story
        var line = m.Lines.Find(l => l.Kind == kind && l.StoriesBelowI == below &&
                                     ((l.PointI == i.Name && l.PointJ == j.Name) || (kind == LineKind.Beam && below == 0 && l.PointI == j.Name && l.PointJ == i.Name)));
        if (line is null)
        {
            line = new LineObject { Label = NextName(m.Lines.Select(l => l.Label), prefix), Kind = kind, PointI = i.Name, PointJ = j.Name, StoriesBelowI = below };
            m.Lines.Add(line);
        }
        var assign = m.LineOn(line.Label, story);
        if (assign is null)
        {
            m.LineAssigns.Add(assign = new LineAssign { Label = line.Label, Story = story, Extra = [LineAssignDefaults(kind, m)] });
        }
        assign.Section = section;
        return assign;
    }

    /// <summary>The same for a model's own program: ETABS puts a new beam at insertion point 8 (top center), SAP2000 every new frame at 10 (centroid). Beams drawn
    /// in a SAP2000 model got ETABS's 8, which moves the beam down by half its depth in the analysis (F128's file, 2027-01-02).</summary>
    public static List<string> LineAssignDefaults(LineKind kind, StructuralModel m)
    {
        var words = LineAssignDefaults(kind, m.Units);
        if (m.Target == ProgramOptions.Sap2000 && words.IndexOf("CARDINALPT") is var at and >= 0) words.RemoveRange(at, 2);
        return words;
    }

    /// <summary>The same in the model's own length unit: a beam's 0.5 m station spacing is 500 in a model in millimetres,
    /// as ETABS 23.2 wrote MAXSTASPC 500 on the beam it added to 00-base (02-add-frame, every-command test 2026-12-06).</summary>
    public static List<string> LineAssignDefaults(LineKind kind, Units units)
    {
        var words = LineAssignDefaults(kind);
        var at = words.IndexOf("MAXSTASPC");
        if (at >= 0 && ModelUnits.LengthM(units.Length) is { } metres && metres != 1)
            words[at + 1] = E2kText.Number(0.5 / metres);
        return words;
    }

    /// <summary>What ETABS itself writes on a new member's assignment: output stations and automatic meshing.</summary>
    public static List<string> LineAssignDefaults(LineKind kind) => kind == LineKind.Beam
        ? ["CARDINALPT", "8", "MAXSTASPC", "0.5", "AUTOMESH", "\"YES\"", "MESHATINTERSECTIONS", "\"YES\""]
        : ["MINNUMSTA", "3", "AUTOMESH", "\"YES\"", "MESHATINTERSECTIONS", "\"YES\""];

    /// <summary>
    /// What the model's program writes on a new slab's or wall's assignment. SAFE 20.1 meshes a new floor and a new wall
    /// automatically (OBJMESHTYPE "AUTOMESH", where ETABS writes "DEFAULT"): the save's read back refused add_slabs,
    /// add_areas_by_points and reshape_object on SAFE 20.1's RC-PN for it, and the writer refused add_walls ("wall 2's mesh
    /// DEFAULT on a copy of an auto meshed wall", every-option test, Ehab 2026-12-14).
    /// </summary>
    public static List<string> AreaAssignDefaults(AreaKind kind, string target)
    {
        var words = AreaAssignDefaults(kind);
        if (target == "safe" && words.IndexOf("OBJMESHTYPE") is var at and >= 0) words[at + 1] = "\"AUTOMESH\"";
        return words;
    }

    /// <summary>What ETABS itself writes on a new slab's or wall's assignment.</summary>
    public static List<string> AreaAssignDefaults(AreaKind kind) => kind == AreaKind.Null
        ? ["CARDINALPOINT", "\"MIDDLE\"", "TRANSFORMSTIFFNESSFOROFFSETS", "\"No\""]
        : kind == AreaKind.Wall
        ? ["OBJMESHTYPE", "\"DEFAULT\"", "ADDRESTRAINT", "\"No\"", "CARDINALPOINT", "\"MIDDLE\"", "TRANSFORMSTIFFNESSFOROFFSETS", "\"No\""]
        : ["OBJMESHTYPE", "\"DEFAULT\"", "ADDRESTRAINT", "\"No\"", "CARDINALPOINT", "\"TOP\"", "TRANSFORMSTIFFNESSFOROFFSETS", "\"No\""];

    /// <summary>A floor slab on the story, corners in order around its edge.</summary>
    public static AreaAssign AddSlab(this StructuralModel m, IReadOnlyList<(double X, double Y)> corners, string story, string section, string? diaphragm = null)
    {
        if (corners.Count < 3) throw new ArgumentException("A slab needs at least 3 corners.");
        m.RequireStory(story, 0);
        var names = corners.Select(c => m.PointAt(c.X, c.Y).Name).ToList();
        // A corner given again right after itself is one corner; what is then no more than a line is said here, not at the save (a line extruded by 0, full test of 0.5.3, 2027-01-02).
        names = names.Where((n, i) => n != names[(i + names.Count - 1) % names.Count]).ToList();
        if (names.Distinct().Count() < 3) throw new ArgumentException("The corners lie on one line or at one place, so the area has no size. Give it a distance.");
        return m.AssignArea(AreaKind.Floor, names, names.Select(_ => 0).ToList(), "F", story, section, diaphragm);
    }

    /// <summary>A wall between two plan points, from the story below up to the story.</summary>
    public static AreaAssign AddWall(this StructuralModel m, double x1, double y1, double x2, double y2, string story, string section)
    {
        m.RequireStory(story, 1);
        var i = m.PointAt(x1, y1).Name; var j = m.PointAt(x2, y2).Name;
        if (i == j) throw new ArgumentException("A wall needs two different ends.");
        return m.AssignArea(AreaKind.Wall, [i, j, j, i], [1, 1, 0, 0], "W", story, section, null);
    }

    /// <summary>A wall panel on its corner points as named, each so many stories below the story (0 or 1), as a wall
    /// stack's panels are (a corner may sit below its level by the point's own <see cref="PlanPoint.Below"/>).</summary>
    public static AreaAssign AddWallPanel(this StructuralModel m, List<string> points, List<int> storiesBelow, string story, string section)
    {
        m.RequireStory(story, storiesBelow.Max());
        return m.AssignArea(AreaKind.Wall, points, storiesBelow, "W", story, section, null);
    }

    /// <summary>A floor on corner points as named, all on the story's own level (each may sit below it by the point's own
    /// <see cref="PlanPoint.Below"/>).</summary>
    public static AreaAssign AddFloorOn(this StructuralModel m, List<string> points, string story, string section)
    {
        m.RequireStory(story, 0);
        return m.AssignArea(AreaKind.Floor, points, points.Select(_ => 0).ToList(), "F", story, section, null);
    }

    /// <summary>The plan point here that sits this far below its story, or a new one.</summary>
    public static PlanPoint PointAt(this StructuralModel m, double x, double y, double below)
    {
        if (Math.Abs(below) <= Tolerance) return m.PointAt(x, y);
        var point = m.Points.Find(p => Math.Abs(p.Below - below) <= Tolerance && Math.Abs(p.X - x) <= Tolerance && Math.Abs(p.Y - y) <= Tolerance);
        if (point is null) m.Points.Add(point = new PlanPoint { Name = NextName(m.Points.Select(p => p.Name), ""), X = x, Y = y, Below = below });
        return point;
    }

    /// <summary>
    /// Options > Tolerances' two inclinations in degrees (ETABS's MaxInclVertCol and MaxInclHorzBmFlr; blank is its
    /// default, 1 and 20). A frame within the first of vertical is a column, one within the second of horizontal a
    /// beam, else a brace; an area within the second of level is a floor, one within the first of upright a wall, else
    /// a ramp.
    /// </summary>
    public static (double FromVertical, double FromHorizontal) Inclinations(this StructuralModel m)
    {
        var row = m.DefinitionTables?.GetValueOrDefault("Preferences - Tolerance")?.FirstOrDefault();
        double Read(string key, double fallback) => row?.GetValueOrDefault(key) is { Length: > 0 } text &&
            double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v is >= 0 and <= 90 ? v : fallback;
        return (Read("MaxInclVertCol", 1), Read("MaxInclHorzBmFlr", 20));
    }

    /// <summary>A frame between two points, each at a story level (Draw Beam/Column/Brace in the 3-D view): a column,
    /// beam or brace by its inclination (<see cref="Inclinations"/>), one on a single level a beam. One object however
    /// many stories it spans. With <paramref name="brace"/> (Quick Draw Braces) it is a brace whatever its inclination,
    /// one on a single level too (bracing in a floor's plane).</summary>
    public static LineAssign AddFrame(this StructuralModel m, Xyz a, Xyz b, string section, bool brace = false)
    {
        var at = m.PlacesOf([a.Z, b.Z]);
        var ((la, da), (lb, db)) = (at[0], at[1]);
        var plan = Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
        var flat = la == lb && Math.Abs(da - db) <= 1e-4;
        if (flat && plan <= Tolerance) throw new ArgumentException("A frame needs two different ends.");
        if (brace && plan <= Tolerance) throw new ArgumentException("A brace's two ends are apart in plan (one above the other is a column).");
        var upward = la < lb || (la == lb && da >= db - 1e-4);
        var (low, high) = upward ? (a, b) : (b, a);
        var (lowDrop, highDrop) = upward ? (da, db) : (db, da);
        int bottom = Math.Min(la, lb), top = Math.Max(la, lb);
        var (fromVertical, fromHorizontal) = m.Inclinations();
        var tilt = Math.Atan2(plan, Math.Abs(b.Z - a.Z)) * 180 / Math.PI; // 0 upright, 90 level
        var (kind, prefix) = brace ? (LineKind.Brace, "D") : flat || 90 - tilt <= fromHorizontal + 1e-9 ? (LineKind.Beam, "B") : tilt <= fromVertical + 1e-9 ? (LineKind.Column, "C") : (LineKind.Brace, "D");
        var i = m.PointAt(low.X, low.Y, lowDrop); var j = plan <= Tolerance && Math.Abs(lowDrop - highDrop) <= Tolerance ? i : m.PointAt(high.X, high.Y, highDrop);
        if (section == "None" && m.Target is ("" or ProgramOptions.Etabs or ProgramOptions.Safe)) return NullFrames.Add(m, i, bottom, j, top);
        var made = m.AssignLine(kind, i, j, top - bottom, prefix, m.Stories[top].Name, section);
        // A beam between two heights has ETABS's three stations at least, as a brace has, not a largest spacing (F12 and F17 of refused-5).
        if (kind == LineKind.Beam && !flat && m.Target is ("" or ProgramOptions.Etabs))
            foreach (var words in made.Extra) if (words.IndexOf("MAXSTASPC") is var k and >= 0) (words[k], words[k + 1]) = ("MINNUMSTA", "3");
        return made;
    }

    /// <summary>The diaphragm a new floor starts with. ETABS gives it none, drawn by hand (A8 of refused-3) or by code, whatever diaphragms
    /// the model has: one nobody asked for changes the results (Ahmed 2026-12-31). A SAFE or SAP2000 model keeps what it had.</summary>
    public static string? NewFloorDiaphragm(this StructuralModel m) => m.Target is "" or "etabs" ? null : m.Diaphragms.FirstOrDefault()?.Name ?? "D1";

    /// <summary>An area on corners in one plane, each at a story level, in order round its edge (Draw Floor/Wall in the
    /// 3-D view): a floor or wall by its inclination (<see cref="Inclinations"/>), one on a single level a floor;
    /// an upright wall takes <paramref name="wallSection"/> when one is given. One object however many stories it spans.</summary>
    public static AreaAssign AddArea(this StructuralModel m, IReadOnlyList<Xyz> corners, string section, string? diaphragm = null, string? wallSection = null)
    {
        var places = m.PlacesOf(corners.Select(c => c.Z).ToList());
        var levels = places.Select(p => p.Level).ToList();
        var plane = new WorkPlane { Points = WorkPlanes.FromCorners(corners) }; // three or more, not on one line, flat
        for (var k = 0; k < corners.Count; k++)
            for (var l = k + 1; l < corners.Count; l++)
                if (levels[k] == levels[l] && Math.Abs(places[k].Below - places[l].Below) <= 1e-4 && Math.Abs(corners[k].X - corners[l].X) <= Tolerance && Math.Abs(corners[k].Y - corners[l].Y) <= Tolerance)
                    throw new ArgumentException("Two of the area's corners are at one place.");
        if (places.All(p => p.Level == levels[0] && p.Below == 0)) return m.AddSlab(corners.Select(c => (c.X, c.Y)).ToList(), m.Stories[levels[0]].Name, section, diaphragm);
        var (fromVertical, fromHorizontal) = m.Inclinations();
        var tilt = Math.Acos(Math.Min(1, Math.Abs(WorkPlanes.Normal(plane)[2]))) * 180 / Math.PI; // 0 level, 90 upright
        // ETABS 23.2 has no ramp object: an area on a sloping plane is a wall, with the section it was drawn with (R41 on
        // Ahmed's run copy, 2026-12-06: AreaObj.AddByCoord on a 45-degree plane up one story gave wall W226, section D600).
        var kind = tilt <= fromHorizontal + 1e-9 ? AreaKind.Floor : AreaKind.Wall;
        // A wall or ramp of ETABS's has three or four corners; it refuses more (A05 and A11 of refused-5), and keeps a sloped area of five as
        // a floor (A20).
        if (kind == AreaKind.Wall && corners.Count > 4 && m.Target is ("" or ProgramOptions.Etabs))
        {
            if (90 - tilt <= fromVertical + 1e-9) throw new ArgumentException($"An upright area of {corners.Count} corners is not one the program draws: its walls have three or four. Draw it as two.");
            kind = AreaKind.Floor;
        }
        var upright = 90 - tilt <= fromVertical + 1e-9;
        var top = levels.Max();
        var names = corners.Select((c, k) => m.PointAt(c.X, c.Y, places[k].Below).Name).ToList();
        return m.AssignArea(kind, names, levels.Select(l => top - l).ToList(), kind == AreaKind.Wall ? "W" : "F", m.Stories[top].Name,
            kind == AreaKind.Wall && upright && wallSection is { Length: > 0 } ? wallSection : section, null);
    }

    /// <summary>The object a new area on a story is drawn with: the one of the same plan that stands on other stories, whose label the programs
    /// give it too, or a new one. With a label of its own the save was refused ("label F41 on floor bay F24": a slab divided or meshed on
    /// two stories, the sweep of every menu line, 2027-01-02).</summary>
    internal static AreaObject AreaShape(this StructuralModel m, AreaKind kind, List<string> names, List<int> below, string story, string prefix, string not = "")
    {
        var like = m.Areas.Find(a => a.Label != not && a.Kind == kind && a.PointNames.SequenceEqual(names) && a.StoriesBelow.SequenceEqual(below) && m.AreaOn(a.Label, story) is null);
        if (like is null) m.Areas.Add(like = new AreaObject { Label = NextName(m.Areas.Select(a => a.Label).Append(not), prefix), Kind = kind, PointNames = names, StoriesBelow = below });
        return like;
    }

    private static AreaAssign AssignArea(this StructuralModel m, AreaKind kind, List<string> names, List<int> below, string prefix, string story, string section, string? diaphragm)
    {
        // An area drawn with Property None is ETABS's null area: AREA "A1" AREA, its own labels, MIDDLE and no mesh words
        // (W13 of 2026-12-17 and F6 of refused-3, level; N2 of refused-4, an upright one from a story to the next;
        // any other shape the same way, 2027-01-01).
        if (section == "None" && m.Target is "" or "etabs" or "safe")
        {
            (kind, prefix, diaphragm) = (AreaKind.Null, "A", null);
        }
        var area = m.Areas.Find(a => a.Kind == kind && a.PointNames.SequenceEqual(names) && a.StoriesBelow.SequenceEqual(below));
        if (area is null)
        {
            area = new AreaObject { Label = NextName(kind == AreaKind.Null ? m.Areas.Select(a => a.Label).Concat(SlabDefs.OpeningLineLabels(m)) : m.Areas.Select(a => a.Label), prefix), Kind = kind, PointNames = names, StoriesBelow = below };
            m.Areas.Add(area);
        }
        var assign = m.AreaOn(area.Label, story);
        if (assign is null)
        {
            m.AreaAssigns.Add(assign = new AreaAssign { Label = area.Label, Story = story, Extra = [AreaAssignDefaults(kind, m.Target)] });
        }
        assign.Section = section;
        if (diaphragm is not null)
        {
            if (m.Diaphragms.TrueForAll(d => d.Name != diaphragm)) m.Diaphragms.Add(new Diaphragm { Name = diaphragm });
            assign.Diaphragm = diaphragm;
        }
        return assign;
    }

    /// <summary>The places, of those a new column, brace or wall is about to stand on at the base, where ETABS starts a joint and gives it a
    /// support: nothing stands there yet and nothing is said of the joint. Only for ETABS.</summary>
    public static List<(double X, double Y)> NewAtBase(this StructuralModel m, int top, params (double X, double Y)[] places)
    {
        var at = top - 1; // the level under the story it is drawn on
        if (m.Target is not ("" or "etabs") || at < 0 || !m.IsBase(at)) return [];
        return [.. places.Distinct().Where(p => m.Points.Find(q => q.Below == 0 && Math.Abs(q.X - p.X) <= Tolerance && Math.Abs(q.Y - p.Y) <= Tolerance) is not { } point || !StandsOn(point.Name))];

        bool StandsOn(string point)
        {
            if (m.PointOn(point, m.Stories[at].Name) is not null) return true;
            var lines = m.Lines.Where(l => l.PointI == point || l.PointJ == point).ToDictionary(l => l.Label);
            var areas = m.Areas.Where(a => a.PointNames.Contains(point)).ToDictionary(a => a.Label);
            return lines.Count > 0 && m.LineAssigns.Exists(a => lines.TryGetValue(a.Label, out var l) && m.StoryIndex(a.Story) is var s && (l.PointJ == point && s - l.BelowJ == at || l.PointI == point && s - l.BelowI == at))
                || areas.Count > 0 && m.AreaAssigns.Exists(a => areas.TryGetValue(a.Label, out var x) && m.StoryIndex(a.Story) is var s
                    && x.PointNames.Select((n, c) => n == point && s - x.StoriesBelow.ElementAtOrDefault(c) == at).Any(on => on));
        }
    }

    /// <summary>The support ETABS 23.2 gives those joints: UX UY UZ, drawn by hand (F11 of refused-3: a column and a wall) or by code
    /// (F3 and F4: a column and a brace), 2026-12-31. Without it a new column stood on nothing.</summary>
    public static void PinAtBase(this StructuralModel m, int top, IEnumerable<(double X, double Y)> places)
    {
        foreach (var (x, y) in places) m.AddSupport(x, y, m.Stories[top - 1].Name, fixedSupport: false);
    }

    /// <summary>A support at (x, y) on a level: fixed (all six directions) or pinned (the three translations).</summary>
    public static PointAssign AddSupport(this StructuralModel m, double x, double y, string story, bool fixedSupport = true)
    {
        m.RequireStory(story, 0);
        var point = m.PointAt(x, y);
        var assign = m.PointOn(point.Name, story);
        if (assign is null) m.PointAssigns.Add(assign = new PointAssign { Point = point.Name, Story = story });
        assign.Restraint = fixedSupport ? "UX UY UZ RX RY RZ" : "UX UY UZ";
        return assign;
    }

    /// <summary>The load pattern types ETABS 23 offers, as it writes them. A type it does not know imports as "Other".</summary>
    public static readonly string[] LoadPatternTypes =
    [
        "Dead", "Super Dead", "Live", "Reducible Live", "Roof Live", "Pattern Live", "Pattern Live - Auto", "Notional", "Seismic",
        "Seismic (Drift)", "Wind", "Snow", "Construction", "Prestress-Final", "Prestress-Transfer", "Temperature", "Other",
    ];

    /// <summary>The type of the case ETABS makes with a Pattern Live - Auto pattern, one step for each loading of it.</summary>
    public const string MultiStepStatic = "Linear Multi-step Static";

    /// <summary>A load pattern and the linear static load case that runs it, as ETABS makes them together (a multi-step one
    /// for a Pattern Live - Auto pattern, ETABS's own save LC0, 2026-12-23).
    /// <paramref name="type"/> is one of <see cref="LoadPatternTypes"/>.</summary>
    public static LoadPattern AddLoadPattern(this StructuralModel m, string name, string type, double selfWeight = 0)
    {
        type = LoadPatternTypes.FirstOrDefault(t => t.Equals(type, StringComparison.OrdinalIgnoreCase))
               ?? throw new ArgumentException($"ETABS has no load pattern type '{type}'. Types: {string.Join(", ", LoadPatternTypes)}.");
        if (m.LoadPatterns.Exists(p => p.Name == name)) throw new ArgumentException($"There is already a load pattern named '{name}'.");
        // The pattern brings its own load case of the same name: a case or combination named so already would make two.
        if (m.LoadCases.Exists(c => c.Name == name)) throw new ArgumentException($"There is already a load case named '{name}'; give the pattern another name.");
        if (m.Combos.Exists(c => c.Name == name)) throw new ArgumentException($"There is already a combination named '{name}'; give the pattern another name.");
        var pattern = new LoadPattern { Name = name, Type = type, SelfWeight = selfWeight };
        m.LoadPatterns.Add(pattern);
        m.LoadCases.Add(new LoadCase
        {
            Name = name,
            Lines = type == "Pattern Live - Auto" ? [["TYPE", E2kText.Quote(MultiStepStatic)], ["LOADPAT", E2kText.Quote(name)]]
                : [["TYPE", "\"Linear Static\"", "INITCOND", "\"PRESET\""], ["LOADPAT", E2kText.Quote(name), "SF", "1"]],
        });
        return pattern;
    }

    /// <summary>A uniform gravity load on a slab (force per area), on one story.</summary>
    public static void AddAreaLoad(this StructuralModel m, string areaLabel, string story, string pattern, double value) =>
        m.AreaLoads.Add(new AreaLoad
        {
            Object = areaLabel, Story = story,
            Tokens = ["TYPE", "\"UNIFF\"", "DIR", "\"GRAV\"", "LC", E2kText.Quote(pattern), "FVAL", E2kText.Number(value)],
        });

    /// <summary>A uniform gravity load along a beam (force per length), on one story.</summary>
    public static void AddLineLoad(this StructuralModel m, string lineLabel, string story, string pattern, double value) =>
        m.LineLoads.Add(new LineLoad
        {
            Object = lineLabel, Story = story,
            Tokens = ["TYPE", "\"UNIFF\"", "DIR", "\"GRAV\"", "LC", E2kText.Quote(pattern), "FVAL", E2kText.Number(value)],
        });

    /// <summary>A linear-add combination: each case with its factor.</summary>
    public static LoadCombo AddCombo(this StructuralModel m, string name, params (string Case, double Factor)[] cases)
    {
        var combo = new LoadCombo { Name = name, Lines = [["TYPE", "\"Linear Add\""]] };
        foreach (var (loadCase, factor) in cases)
            combo.Lines.Add(["LOADCASE", E2kText.Quote(loadCase), "SF", E2kText.Number(factor)]);
        m.Combos.Add(combo);
        return combo;
    }

    private static void RequireStory(this StructuralModel m, string story, int levelsBelowNeeded)
    {
        var index = m.StoryIndex(story);
        if (index < 0) throw new ArgumentException($"There is no story named '{story}'. Stories: {string.Join(", ", m.Stories.Select(s => s.Name))}.");
        if (index - m.BaseOf(index) < levelsBelowNeeded) throw new ArgumentException($"'{story}' is the base level: nothing can hang below it.");
    }

    /// <summary>Where joints at these elevations hang: each one's story and how far below that story's level it is. SAP2000 has no stories, so
    /// on its model a joint goes anywhere: on the lowest level at or above it, as the file's own joints are read, and one above
    /// the highest level that far above it. In the programs with stories an end is on a level. (Checking the .dxf import on a
    /// SAP2000 file, 2026-12-31: a frame at a height without a level was refused, drawn or imported.)</summary>
    public static (int Level, double Below)[] PlacesOf(this StructuralModel m, IReadOnlyList<double> heights)
    {
        // ETABS has joints between its levels too: each hangs under the lowest level above it (the release after 0.5.2, Ahmed 2027-01-01). One
        // above the top story is that far over it, and one under the base hangs under the base's own level (F14 and F15 of refused-5). Not where
        // towers' levels differ. SAFE is taken to keep them the same way (not proven, Ahmed 2027-01-01: "for safe assume and we will check later").
        var between = m.Target is ("" or ProgramOptions.Etabs or ProgramOptions.Safe) && m.Stories.Count > 1 && m.BaseOf(m.Stories.Count - 1) == 0 && m.LevelsAt(heights, 1e-4) is null;
        if (m.Target != ProgramOptions.Sap2000 && !between || m.Stories.Count == 0) return [.. m.LevelsOf(heights).Select(l => (l, 0.0))];
        return [.. heights.Select(z =>
        {
            var at = Enumerable.Range(0, m.Stories.Count).FirstOrDefault(i => m.Elevation(i) >= z - 1e-4, m.Stories.Count - 1);
            var below = m.Elevation(at) - z;
            return (at, Math.Abs(below) <= 1e-4 ? 0 : below);
        })];
    }

    /// <summary>The stories whose levels are at these elevations (to 1e-4 of the model's length unit), all of one tower.</summary>
    private static int[] LevelsOf(this StructuralModel m, IReadOnlyList<double> heights)
    {
        if (m.LevelsAt(heights, 1e-4) is { } at) return at;
        if (heights.Where(h => m.LevelsAt([h], 1e-4) is null).Select(h => (double?)h).FirstOrDefault() is not { } z)
            throw new ArgumentException("The member's joints are on levels of different towers: its ends are in one tower.");
        string N(double v) => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        throw new ArgumentException($"Elevation {N(z)} is not a story level: members join at story levels. The levels are: {string.Join(", ", m.Stories.Select((s, i) => $"{s.Name} {N(m.Elevation(i))}"))}.");
    }

    /// <summary>SAP2000's Draw > New Labels while a command of the window is made: the names frames and areas made by it get, the first free one from Next on. Null:
    /// the Engine's own (full test, 2027-01-02: the form named cables, solids and links only).</summary>
    public static void NewLabels((string Prefix, int Next, int Increment)? frame, (string Prefix, int Next, int Increment)? area) => (FrameLabels, AreaLabels) = (frame, area);
    [ThreadStatic] private static (string Prefix, int Next, int Increment)? FrameLabels;
    [ThreadStatic] private static (string Prefix, int Next, int Increment)? AreaLabels;

    /// <summary>The next free name: prefix plus the smallest number above every name of that form in use.</summary>
    internal static string NextName(IEnumerable<string> used, string prefix)
    {
        if ((prefix is "B" or "C" or "D" ? FrameLabels : prefix is "F" or "W" or "A" ? AreaLabels : null) is { } own)
        {
            var taken = used.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var at = own.Next;
            while (taken.Contains(own.Prefix + at.ToString(System.Globalization.CultureInfo.InvariantCulture))) at += Math.Max(1, own.Increment);
            return own.Prefix + at.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        var max = 0;
        foreach (var name in used)
            if (name.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(name.AsSpan(prefix.Length), out var n) && n > max) max = n;
        return prefix + (max + 1);
    }
}
