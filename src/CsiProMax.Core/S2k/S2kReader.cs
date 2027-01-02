using System.Globalization;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.E2k.E2kText;

namespace CsiProMax.S2k;

/// <summary>
/// Opens a SAP2000 text file (.s2k, .$2k) as a Modeler model. A file CSI ProMax wrote comes back exactly (the model is
/// carried in it, see <see cref="EmbeddedModel"/>). A file SAP2000 wrote is read from its tables: SAP2000 has no
/// stories, so the levels come from the Z grid lines (or the joints' heights), each member goes on the level of its
/// top end, and what is level is a beam or a floor, what is upright a column or a wall, the rest braces and ramps.
/// What the Modeler has no place for is named in <see cref="Result.Notes"/>, quietly: nothing is asked.
/// </summary>
public static partial class S2kReader
{
    public sealed record Result(StructuralModel Model, bool Exact, IReadOnlyList<string> Notes);

    private const double Tol = 1e-6;

    public static Result ReadFile(string path) => Read(File.ReadAllText(path), Path.GetFileNameWithoutExtension(path));

    public static Result Read(string text, string title = "Model")
    {
        if (EmbeddedModel.Read(text) is { } carried) return new Result(carried, true, []);
        var tables = CsiTableText.Parse(text);
        if (tables.Count == 0) throw new E2kFormatException("This is not a SAP2000 text file: it has no tables.");
        var notes = new List<string>();
        foreach (var r in tables.Where(t => t.Key.StartsWith(S2kWriter.ItalianSteel, StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value))
            foreach (var (theirs, ours) in new[] { ("Psi", "C1"), ("PsiC2C3Option", "C1C2C3Option") }) if (r.Remove(theirs, out var v)) r[ours] = v;
        var m = Tables(tables, title, notes, keep: true);
        m.Target = "sap2000";
        // Every table of the file is kept as it was, and what the writer makes of the model just read is the base the
        // changes are measured from: the file goes back out as it came in, with only the changes put in.
        m.Source = SourceTables.Capture("sap2000", text, S2kWriter.WriteOwn(m).Text);
        return new Result(m, false, notes.Distinct().ToList());
    }

    private static List<Dictionary<string, string>> T(Dictionary<string, List<Dictionary<string, string>>> t, string name) =>
        t.TryGetValue(name, out var rows) ? rows : [];

    private static string S(Dictionary<string, string> row, string key, string fallback = "") => row.TryGetValue(key, out var v) ? v : fallback;

    /// <summary>
    /// The constraint type of a row of Joint Constraint Assignments: its Type field when the file has one (CSI ProMax
    /// wrote it up to 0.4.115), else the type whose Constraint Definitions table names the constraint. SAP2000 24's own
    /// export has no Type field and SAP2000 24 refuses a row that has one (gap S8 of the 0.4.114 rerun, Ehab 2026-12-13).
    /// </summary>
    private static Func<Dictionary<string, string>, string> ConstraintTypeOf(Func<string, List<Dictionary<string, string>>> use)
    {
        var byName = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var type in ExtrasDefs.ConstraintTypes)
            foreach (var r in use("CONSTRAINT DEFINITIONS - " + type.ToUpperInvariant()))
                byName.TryAdd(S(r, "Name"), type);
        return r => S(r, "Type") is { Length: > 0 } t ? t : byName.GetValueOrDefault(S(r, "Constraint"), "");
    }
    /// <summary>The diaphragms that are no floor's: about X or Y, or in a coordinate system of their own. Read as floors, they came back about
    /// the global Z (Ahmed 2026-12-23). One with no joint in it is no floor's either: it did not show in the Engine and could not be deleted
    /// after a save (option row on P01 and Model-B, 2026-12-23). Nor is one whose joints stand at more than one level, or not at the level its
    /// name says: read as floors it became one for each level, which cut it in two (Modify Undeformed Geometry, 2026-12-30).</summary>
    private static HashSet<string> OwnDiaphragms(Func<string, List<Dictionary<string, string>>> use)
    {
        var used = use("JOINT CONSTRAINT ASSIGNMENTS").Select(r => S(r, "Constraint")).ToHashSet(StringComparer.Ordinal);
        var levels = use("GRID LINES").Where(g => S(g, "AxisDir").Equals("Z", StringComparison.OrdinalIgnoreCase)).Select(g => (Name: S(g, "GridID"), Z: D(g, "XRYZCoord"))).OrderBy(l => l.Z).ToList();
        var cut = new HashSet<string>(StringComparer.Ordinal);
        if (levels.Count > 0 && used.Count > 0)
        {
            var z = use("JOINT COORDINATES").GroupBy(r => S(r, "Joint")).ToDictionary(g => g.Key, g => g.First().ContainsKey("GlobalZ") ? D(g.First(), "GlobalZ") : D(g.First(), "Z"), StringComparer.OrdinalIgnoreCase);
            foreach (var g in use("JOINT CONSTRAINT ASSIGNMENTS").Where(r => z.ContainsKey(S(r, "Joint"))).GroupBy(r => S(r, "Constraint")))
            {
                // A joint above the highest level is the top story's, as the objects on it are: a floor moved above it lost the whole story's diaphragm (2027-01-02).
                var on = g.Select(r => levels.FindIndex(l => l.Z >= z[S(r, "Joint")] - 1e-4) is >= 0 and var at ? at : levels.Count - 1).Distinct().Take(2).ToList();
                // "D1_Story2" whose joints are no longer at Story2 would come back as another story's.
                if (on.Count > 1 || levels.FindIndex(l => l.Name.Length > 0 && g.Key.EndsWith("_" + l.Name, StringComparison.Ordinal)) is >= 0 and var named && Math.Abs(levels[named].Z - levels[on[0]].Z) > 1e-4) cut.Add(g.Key);
            }
        }
        return use("CONSTRAINT DEFINITIONS - DIAPHRAGM").Where(r => OwnDiaphragm(r) || !used.Contains(S(r, "Name")) || cut.Contains(S(r, "Name"))).Select(r => S(r, "Name")).ToHashSet(StringComparer.Ordinal);
    }
    private static double D(Dictionary<string, string> row, string key, double fallback = 0) =>
        row.TryGetValue(key, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : fallback;
    private static bool Yes(Dictionary<string, string> row, string key) => S(row, key).Equals("Yes", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The areas with every joint of one area in one row. SAP2000 writes an area of more than four joints as rows of four,
    /// the later ones with only the name (SF1.$2k: "Area=2 Joint1=4 ... Joint4=9", then "Area=2 Joint1=5"); read a row at
    /// a time, such an area lost its fifth corner (2026-12-23).
    /// </summary>
    internal static List<Dictionary<string, string>> WholeAreas(List<Dictionary<string, string>> rows)
    {
        if (rows.GroupBy(r => S(r, "Area"), StringComparer.Ordinal).All(g => g.Count() == 1)) return rows;
        static string Joint(int k) => "Joint" + k.ToString(CultureInfo.InvariantCulture);
        return [.. rows.GroupBy(r => S(r, "Area"), StringComparer.Ordinal).Select(g =>
        {
            if (g.Count() == 1) return g.First();
            var joints = g.SelectMany(r => Enumerable.Range(1, r.Count).Select(k => S(r, Joint(k))).TakeWhile(j => j.Length > 0)).ToList();
            var whole = new Dictionary<string, string>(g.First(), g.First().Comparer) { ["NumJoints"] = joints.Count.ToString(CultureInfo.InvariantCulture) };
            for (var k = 0; k < joints.Count; k++) whole[Joint(k + 1)] = joints[k];
            return whole;
        })];
    }

    internal static StructuralModel Tables(Dictionary<string, List<Dictionary<string, string>>> t, string title, List<string> notes, bool keep = false)
    {
        var m = ModelEdit.New(title);
        m.LoadPatterns.Clear(); m.LoadCases.Clear(); m.Combos.Clear();
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (t.TryGetValue("CONNECTIVITY - AREA", out var areaRows)) t = new(t, t.Comparer) { ["CONNECTIVITY - AREA"] = WholeAreas(areaRows) };
        List<Dictionary<string, string>> Use(string name) { known.Add(name); return T(t, name); }

        // Units: "KN, m, C".
        if (Use("PROGRAM CONTROL").FirstOrDefault() is { } control && S(control, "CurrUnits").Split(',', StringSplitOptions.TrimEntries) is { Length: >= 2 } u)
        {
            m.Units.Force = u[0].ToUpperInvariant();
            m.Units.Length = u[1].ToUpperInvariant();
            if (u.Length > 2) m.Units.Temperature = u[2].ToUpperInvariant();
            // Each design's code, as Design > ... > View/Revise Preferences shows it.
            foreach (var (kind, field) in ProgramForms.SapCodeFields)
                if (S(control, field) is { Length: > 0 } code) { m.Kept ??= new(StringComparer.OrdinalIgnoreCase); (m.Kept.TryGetValue(ProgramForms.CodesKept, out var codes) ? codes : m.Kept[ProgramForms.CodesKept] = []).Add(new() { ["Kind"] = kind, ["Code"] = code }); }
        }
        // Analyze > Set Active Degrees of Freedom: kept as the form's row when one of them is off.
        if (Use("ACTIVE DEGREES OF FREEDOM").FirstOrDefault() is { } activeDofRow && activeDofRow.Any(dofKv => dofKv.Value.Equals("No", StringComparison.OrdinalIgnoreCase)))
        {
            m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            m.DefinitionTables["Active Degrees of Freedom"] = [activeDofRow.Where(dofKv => dofKv.Value.Length > 0).ToDictionary(dofKv => dofKv.Key.ToUpperInvariant(), dofKv => dofKv.Value, StringComparer.Ordinal)];
        }
        // The systems other than GLOBAL, and their grid lines, are kept as Define > Coordinate Systems/Grids has them.
        var otherSystems = Use("COORDINATE SYSTEMS").Where(cs => S(cs, "Name").Length > 0 && !S(cs, "Name").Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)).ToList();
        void KeepSap(string keepTable, IEnumerable<Dictionary<string, string>> keepRows)
        {
            var keepFields = DefineTables.SapHinges[keepTable];
            var keptRows = keepRows.Select(kr => kr.Where(kv => kv.Value.Length > 0 && keepFields.Contains(kv.Key, StringComparer.OrdinalIgnoreCase))
                .ToDictionary(kv => keepFields.First(f => f.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)), kv => kv.Value, StringComparer.Ordinal)).Where(kr => kr.Count > 0).ToList();
            if (keptRows.Count == 0) return;
            m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            m.DefinitionTables[keepTable] = keptRows;
        }
        KeepSap("Coordinate Systems", otherSystems);
        KeepSap("General Grids", Use("GENERAL GRIDS"));

        // Joints.
        var joints = new Dictionary<string, Xyz>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in Use("JOINT COORDINATES"))
        {
            var name = S(r, "Joint");
            if (name.Length == 0) continue;
            // A joint in another coordinate system, or in radius and angle, with no global place of its own beside it.
            joints[name] = !SapJointSystem.IsGlobal(r) && SapJointSystem.ToGlobal(r, T(t, "COORDINATE SYSTEMS")) is { } placed ? new Xyz(placed.X, placed.Y, placed.Z) : r.ContainsKey("GlobalX")
                ? new Xyz(D(r, "GlobalX"), D(r, "GlobalY"), D(r, "GlobalZ"))
                : new Xyz(D(r, "XorR"), D(r, "Y"), D(r, "Z"));
        }

        // Grids and levels: the Z grid lines are the levels; without them, every height a joint is at.
        var levels = new List<(string Name, double Z)>();
        var gridRows = Use("GRID LINES").ToList();
        if (gridRows.FirstOrDefault(gl => gl.ContainsKey("BubbleSize")) is { } sized && D(sized, "BubbleSize") > 0)
            StoryGridOptions.Set(m.GridSystemExtra, "BUBBLESIZE", Number(D(sized, "BubbleSize")), quoted: false);
        // GLOBAL converted to a general grid has no Grid Lines rows (S5a, 2026-12-22): its straight lines along X or Y still stand as the plan's grids.
        foreach (var r in T(t, "GENERAL GRIDS").Where(gg => S(gg, "CoordSys").Equals("GLOBAL", StringComparison.OrdinalIgnoreCase) && S(gg, "LineType") is ("" or "Straight")))
            if (S(r, "X1") == S(r, "X2")) m.AddGrid(S(r, "GridID"), "X", D(r, "X1")); else if (S(r, "Y1") == S(r, "Y2")) m.AddGrid(S(r, "GridID"), "Y", D(r, "Y1"));
        KeepSap("Grid Lines", gridRows.Where(gl => DefineTables.IsGlobalRound(gl) || otherSystems.Any(o => S(o, "Name").Equals(S(gl, "CoordSys"), StringComparison.OrdinalIgnoreCase))));
        foreach (var r in gridRows.Where(gl => !otherSystems.Any(o => S(o, "Name").Equals(S(gl, "CoordSys"), StringComparison.OrdinalIgnoreCase))))
        {
            var dir = S(r, "AxisDir").ToUpperInvariant();
            if (dir == "Z") levels.Add((S(r, "GridID"), D(r, "XRYZCoord")));
            else if (dir is "X" or "Y")
            {
                m.AddGrid(S(r, "GridID"), dir, D(r, "XRYZCoord"));
                // Hidden or with its bubble elsewhere, as the file has it.
                var g = m.Grids[^1];
                void Set(string key, string value) { var at = g.Extra.IndexOf(key); if (at >= 0 && at + 1 < g.Extra.Count) g.Extra[at + 1] = Quote(value); else g.Extra.AddRange([key, Quote(value)]); }
                if (S(r, "Visible") is { Length: > 0 } vis) Set("VISIBLE", vis.Equals("No", StringComparison.OrdinalIgnoreCase) ? "No" : "Yes");
                if (S(r, "BubbleLoc") is { Length: > 0 } bub) Set("BUBBLELOC", bub);
            }
        }
        if (levels.Count == 0)
        {
            var zs = joints.Values.Select(j => j.Z).Distinct().OrderBy(z => z).ToList();
            var merged = new List<double>();
            foreach (var z in zs) if (merged.Count == 0 || z - merged[^1] > 1e-4) merged.Add(z);
            levels = merged.Select((z, i) => (i == 0 ? "Base" : "Story" + i.ToString(CultureInfo.InvariantCulture), z)).ToList();
            if (levels.Count == 0) levels.Add(("Base", 0));
        }
        levels = levels.GroupBy(l => Math.Round(l.Z / 1e-4)).Select(g => g.First()).OrderBy(l => l.Z).ToList();
        // A joint above the top level makes a level of its own.
        var top = joints.Count > 0 ? joints.Values.Max(j => j.Z) : levels[^1].Z;
        if (top > levels[^1].Z + 1e-4) levels.Add(("Story" + levels.Count.ToString(CultureInfo.InvariantCulture), top));
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        m.Stories = [];
        for (var i = 0; i < levels.Count; i++)
        {
            var n = levels[i].Name.Length > 0 && names.Add(levels[i].Name) ? levels[i].Name : Unique(names, "Story" + i.ToString(CultureInfo.InvariantCulture));
            m.Stories.Add(i == 0 ? new Story { Name = n, Elevation = levels[0].Z } : new Story { Name = n, Height = levels[i].Z - levels[i - 1].Z });
        }
        var levelZ = levels.Select(l => l.Z).ToArray();

        // Where a joint is: its level (the first at or above it) and how far below that level, and its plan point.
        var plan = new Dictionary<(long, long, long), PlanPoint>();
        var at = new Dictionary<string, (int Level, PlanPoint Point)>(StringComparer.OrdinalIgnoreCase);
        (int Level, PlanPoint Point) Where(string joint)
        {
            if (at.TryGetValue(joint, out var w)) return w;
            var p = joints[joint];
            var level = Array.FindIndex(levelZ, z => z >= p.Z - 1e-4);
            if (level < 0) level = levelZ.Length - 1;
            var below = Math.Abs(levelZ[level] - p.Z) <= 1e-4 ? 0 : Math.Round(levelZ[level] - p.Z, 9);
            var key = (Key(p.X), Key(p.Y), Key(below));
            if (!plan.TryGetValue(key, out var point))
            {
                point = new PlanPoint { Name = (plan.Count + 1).ToString(CultureInfo.InvariantCulture), X = p.X, Y = p.Y, Below = below };
                plan[key] = point;
                m.Points.Add(point);
            }
            return at[joint] = (level, point);
        }

        Materials(m, Use, notes);
        var concreteBeams = Use("FRAME SECTION PROPERTIES 01 - GENERAL").Where(r => Yes(r, "ConcBeam")).Select(r => S(r, "SectionName")).ToHashSet(StringComparer.Ordinal);
        concreteBeams.UnionWith(T(t, "FRAME SECTION PROPERTIES 03 - CONCRETE BEAM").Select(r => S(r, "SectionName")));
        FrameSections(m, T(t, "FRAME SECTION PROPERTIES 01 - GENERAL"), concreteBeams, notes);
        ConcreteRebar(m, t);

        // Frames: what is level is a beam, upright a column, else a brace; on the level of the top end.
        var overwrites = Use("FRAME SECTION ASSIGNMENTS").Where(r => S(r, "MatProp") is { Length: > 0 } mp && !mp.Equals("Default", StringComparison.OrdinalIgnoreCase)).GroupBy(r => S(r, "Frame")).ToDictionary(g => g.Key, g => S(g.First(), "MatProp"), StringComparer.OrdinalIgnoreCase);
        var sections = Use("FRAME SECTION ASSIGNMENTS").GroupBy(r => S(r, "Frame")).ToDictionary(g => g.Key, g => S(g.First(), "AnalSect", S(g.First(), "DesignSect")), StringComparer.OrdinalIgnoreCase);
        var lines = new Dictionary<string, LineObject>(StringComparer.Ordinal);
        var frameAt = new Dictionary<string, (string Label, string Story)>(StringComparer.OrdinalIgnoreCase);
        var storyNames = m.Stories.Select(s => s.Name).ToList();
        foreach (var r in Use("CONNECTIVITY - FRAME"))
        {
            string name = S(r, "Frame"), ji = S(r, "JointI"), jj = S(r, "JointJ");
            if (!joints.ContainsKey(ji) || !joints.ContainsKey(jj)) { notes.Add($"Frame {name} names a joint that is not in the file; left out."); continue; }
            var (a, b) = (joints[ji], joints[jj]);
            var kind = Math.Abs(a.Z - b.Z) <= 1e-4 ? LineKind.Beam : Math.Abs(a.X - b.X) <= Tol && Math.Abs(a.Y - b.Y) <= Tol ? LineKind.Column : LineKind.Brace;
            // The ends stay as the file has them: a column or brace whose I end is on top was turned here, but not its releases, offsets, loads and
            // hinges, which then stood at the wrong end (found beside SAP2000's own reversed frames, REV1 of gaps-053, 2027-01-01).
            var (wi, wj) = (Where(ji), Where(jj));
            if (kind == LineKind.Beam && wi.Level != wj.Level) kind = LineKind.Brace;
            var story = storyNames[Math.Max(wi.Level, wj.Level)];
            var below = kind == LineKind.Beam ? 0 : wj.Level - wi.Level;
            var label = Label(name, story, storyNames);
            var line = new LineObject { Label = label, Kind = kind, PointI = wi.Point.Name, PointJ = wj.Point.Name, StoriesBelowI = below };
            if (lines.TryGetValue(label, out var had) && !Same(had, line) || frameAt.Values.Contains((label, story)))
            {
                label = Unique(lines.Keys, name);
                line.Label = label;
            }
            if (!lines.ContainsKey(label)) { lines[label] = line; m.Lines.Add(line); }
            var assign = new LineAssign { Label = label, Story = story, Extra = [ModelEdit.LineAssignDefaults(kind)] };
            PropertyDefs.Remove(assign.Extra, "CARDINALPT"); // a file that says nothing has the program's own, the centroid
            if (sections.TryGetValue(name, out var sec) && sec.Length > 0) assign.Section = sec;
            if (overwrites.TryGetValue(name, out var material)) AssignTables.Set(assign, new Dictionary<string, List<Dictionary<string, string>>> { ["Frame Assignments - Material Overwrites"] = [new() { ["Material"] = material }] });
            m.LineAssigns.Add(assign);
            frameAt[name] = (label, story);
        }
        // Curved frames: kept as set_curve makes them. Left in the file's text alone, a second curve drawn took the first off and a curve
        // of the file could not be changed or taken off (2027-01-01).
        foreach (var r in Use("FRAME CURVE DATA"))
        {
            if (!frameAt.TryGetValue(S(r, "Frame"), out var held) || SapCurve.Type(S(r, "CurveType")) is not { } type || m.Lines.Find(l => l.Label == held.Label) is not { } line) continue;
            double[] End(string point, int below) { var p = m.Point(point)!; return [p.X, p.Y, m.Elevation(m.StoryIndex(held.Story) - below) - p.Below]; }
            var c = new CurveData { Kind = "line", Label = held.Label, Story = held.Story, Type = type, Extra = ["NUMSEGS", S(r, "NumSegs", "10")], Points = [End(line.PointI, line.BelowI), End(line.PointJ, line.BelowJ), [D(r, "XGlobal"), D(r, "YGlobal"), D(r, "ZGlobal")]] };
            if (type == SapCurve.PlanarRadius) c.Extra.AddRange(["RADIUS", S(r, "Radius")]);
            (m.Curves ??= []).Add(c);
        }

        ShellSections(m, Use, t, joints, notes);

        // Areas: level ones are floors, upright ones walls, the rest ramps; on the level of their highest corner.
        var areaSections = Use("AREA SECTION ASSIGNMENTS").GroupBy(r => S(r, "Area")).ToDictionary(g => g.Key, g => S(g.First(), "Section"), StringComparer.OrdinalIgnoreCase);
        var areas = new Dictionary<string, AreaObject>(StringComparer.Ordinal);
        var areaAt = new Dictionary<string, (string Label, string Story)>(StringComparer.OrdinalIgnoreCase);
        var areaJoints = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in Use("CONNECTIVITY - AREA"))
        {
            var name = S(r, "Area");
            var count = (int)D(r, "NumJoints", r.Keys.Count(k => k.StartsWith("Joint", StringComparison.OrdinalIgnoreCase)));
            var corners = Enumerable.Range(1, count).Select(i => S(r, "Joint" + i.ToString(CultureInfo.InvariantCulture))).ToList();
            if (corners.Count < 3 || corners.Exists(c => !joints.ContainsKey(c))) { notes.Add($"Area {name} names a joint that is not in the file; left out."); continue; }
            var xyz = corners.Select(c => joints[c]).ToList();
            var kind = AreaKindOf(xyz);
            var where = corners.Select(Where).ToList();
            var level = where.Max(w => w.Level);
            var story = storyNames[level];
            var label = Label(name, story, storyNames);
            var area = new AreaObject { Label = label, Kind = kind, PointNames = where.Select(w => w.Point.Name).ToList(), StoriesBelow = where.Select(w => level - w.Level).ToList() };
            if (areas.TryGetValue(label, out var had) && !(had.Kind == area.Kind && had.PointNames.SequenceEqual(area.PointNames) && had.StoriesBelow.SequenceEqual(area.StoriesBelow)) || areaAt.Values.Contains((label, story)))
            {
                label = Unique(areas.Keys, name);
                area.Label = label;
            }
            if (!areas.ContainsKey(label)) { areas[label] = area; m.Areas.Add(area); }
            var assign = new AreaAssign { Label = label, Story = story, Extra = [ModelEdit.AreaAssignDefaults(kind == AreaKind.Wall ? AreaKind.Wall : AreaKind.Floor)] };
            if (areaSections.TryGetValue(name, out var sec) && sec.Length > 0) assign.Section = sec;
            m.AreaAssigns.Add(assign);
            areaAt[name] = (label, story);
            areaJoints[name] = corners;
        }

        // Assign > Area: stiffness modifiers, added mass, the typical local axis angle and the material overwrite
        // (Area Section Assignments' MatProp), onto each area, so its forms show what the file has.
        var areaAssignsByName = new Dictionary<string, AreaAssign>(StringComparer.OrdinalIgnoreCase);
        foreach (var (an, aw) in areaAt) if (m.AreaOn(aw.Label, aw.Story) is { } aa) areaAssignsByName[an] = aa;
        void AreaRow(AreaAssign a, string table, Dictionary<string, string> row) => AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [table] = [row] });
        foreach (var r in t.GetValueOrDefault("AREA SECTION ASSIGNMENTS") ?? [])
            if (areaAssignsByName.TryGetValue(S(r, "Area"), out var aa) && S(r, "MatProp") is { Length: > 0 } mp && !mp.Equals("Default", StringComparison.OrdinalIgnoreCase))
                AreaRow(aa, "Area Assignments - Material Overwrites", new() { ["Material"] = mp });
        foreach (var r in Use("AREA STIFFNESS MODIFIERS"))
            if (areaAssignsByName.TryGetValue(S(r, "Area"), out var aa))
                PropertyDefs.SetModifiers(aa.Extra, PropertyDefs.ShellModifiers, new Dictionary<string, double>
                {
                    ["F11MOD"] = D(r, "f11", 1), ["F22MOD"] = D(r, "f22", 1), ["F12MOD"] = D(r, "f12", 1), ["M11MOD"] = D(r, "m11", 1), ["M22MOD"] = D(r, "m22", 1),
                    ["M12MOD"] = D(r, "m12", 1), ["V13MOD"] = D(r, "v13", 1), ["V23MOD"] = D(r, "v23", 1), ["MMOD"] = D(r, "MassMod", 1), ["WMOD"] = D(r, "WeightMod", 1),
                });
        foreach (var r in Use("AREA ADDED MASS ASSIGNMENTS"))
            if (areaAssignsByName.TryGetValue(S(r, "Area"), out var aa) && S(r, "MassPerArea").Length > 0) AreaRow(aa, "Area Assignments - Additional Mass", new() { ["AddedMass"] = S(r, "MassPerArea") });
        // An edge release is a row for each direction an edge lets go (it stayed off the area until 2026-12-23, so none could be taken off).
        foreach (var r in Use("AREA EDGE RELEASE ASSIGNMENTS"))
            if (areaAssignsByName.TryGetValue(S(r, "Area"), out var aa))
            {
                var row = r.Where(kv => !kv.Key.Equals("Area", StringComparison.OrdinalIgnoreCase) && kv.Value.Length > 0).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
                aa.Tables ??= [];
                (aa.Tables.TryGetValue("Area Edge Release Assignments", out var rows) ? rows : aa.Tables["Area Edge Release Assignments"] = []).Add(row);
            }
        foreach (var r in Use("AREA LOCAL AXES ASSIGNMENTS 1 - TYPICAL"))
            if (areaAssignsByName.TryGetValue(S(r, "Area"), out var aa) && S(r, "Angle").Length > 0) AreaRow(aa, "Area Assignments - Local Axes", new() { ["Angle"] = S(r, "Angle") });

        // Joint assignments: supports and diaphragms.
        var pointAssigns = new Dictionary<(string, string), PointAssign>();
        PointAssign PointOf(string joint)
        {
            var w = Where(joint);
            var key = (w.Point.Name, storyNames[w.Level]);
            if (!pointAssigns.TryGetValue(key, out var pa)) { pointAssigns[key] = pa = new PointAssign { Point = w.Point.Name, Story = storyNames[w.Level] }; m.PointAssigns.Add(pa); }
            return pa;
        }
        foreach (var r in Use("JOINT RESTRAINT ASSIGNMENTS"))
        {
            var j = S(r, "Joint");
            if (!joints.ContainsKey(j)) continue;
            var dofs = new[] { ("U1", "UX"), ("U2", "UY"), ("U3", "UZ"), ("R1", "RX"), ("R2", "RY"), ("R3", "RZ") }.Where(d => Yes(r, d.Item1)).Select(d => d.Item2).ToList();
            if (dofs.Count > 0) PointOf(j).Restraint = string.Join(" ", dofs);
        }
        // A panel zone is the joint's own row (Assign > Joint > Panel Zones), so changing it or taking it off does (Ahmed 2026-12-23): kept only as a
        // table of the file, the old row stayed beside the new one.
        const string panelZones = "Joint Panel Zone Assignments";
        if ((t.GetValueOrDefault(panelZones.ToUpperInvariant()) ?? []).All(r => joints.ContainsKey(S(r, "Joint"))))
            foreach (var r in Use(panelZones.ToUpperInvariant()))
                AssignTables.Set(PointOf(S(r, "Joint")), new Dictionary<string, List<Dictionary<string, string>>>
                    { [panelZones] = [r.Where(kv => AssignTables.Tables[panelZones].Fields.Any(f => f.Key.Equals(kv.Key, StringComparison.OrdinalIgnoreCase))).ToDictionary(kv => kv.Key, kv => kv.Value)] });
        // A special joint no frame or area uses (one put there by itself) is kept as a joint of its level, so it is not
        // lost on the way through (Ahmed 2026-12-03: every edit reaches the program and comes back).
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in Use("CONNECTIVITY - FRAME")) { used.Add(S(r, "JointI")); used.Add(S(r, "JointJ")); }
        foreach (var r in Use("CONNECTIVITY - AREA")) foreach (var (k, v) in r) if (k.StartsWith("Joint", StringComparison.Ordinal)) used.Add(v);
        foreach (var r in Use("JOINT COORDINATES"))
            if (S(r, "SpecialJt").Equals("Yes", StringComparison.OrdinalIgnoreCase) && joints.ContainsKey(S(r, "Joint")) && !used.Contains(S(r, "Joint"))) PointOf(S(r, "Joint"));
        Diaphragms(m, Use, joints, areaAt, areaJoints, storyNames, PointOf, notes);

        // Define > Generalized Displacements, as the form has them: one table for both types, a joint as label@story.
        foreach (var (table, pre, type) in new[] { (ProgramFiles.SdbEdits.GeneralizedTranslation, "Trans", "Translational"), (ProgramFiles.SdbEdits.GeneralizedRotation, "Rot", "Rotational") })
            foreach (var r in Use(table))
            {
                if (!joints.ContainsKey(S(r, "Joint"))) { notes.Add($"The generalized displacement {S(r, "GenDispl")} names joint {S(r, "Joint")}, which is not in the file; that row was left out."); continue; }
                var (level, point) = Where(S(r, "Joint"));
                m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
                if (!m.DefinitionTables.TryGetValue("Generalized Displacement Definitions", out var list)) m.DefinitionTables["Generalized Displacement Definitions"] = list = [];
                var row = new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = S(r, "GenDispl"), ["Type"] = type, ["PointName"] = point.Name + "@" + storyNames[level] };
                foreach (var f in ProgramFiles.SdbEdits.GeneralizedFactors) row[pre + f] = S(r, f, "0");
                list.Add(row);
            }

        Releases(m, Use, frameAt, notes);
        Patterns(m, Use, notes);
        Functions(m, t, Use, notes);
        m.Target = "sap2000"; // before its cases: a spectrum of load patterns is SAP2000's alone
        Cases(m, Use, notes);
        // Groups, constraints, springs, links, hinges, the mass source and moving loads.
        Extras(m, Use, t, joints, j => { var w = Where(j); return w.Point.Name + "@" + storyNames[w.Level]; }, frameAt, areaAt, storyNames, notes);
        // A joint the springs made an assignment for keeps it: a second one held its local axes, mass, pattern and merge number, which the forms did
        // not find, as they read the first (CK-all joint 14, 2026-12-31).
        foreach (var held in m.PointAssigns) pointAssigns.TryAdd((held.Point, held.Story), held);
        Combos(m, Use, notes);
        // Analyze > Set Load Cases to Run: the cases the file has RunCase=No for (once every case, moving ones too, is in).
        var notRun = Use("LOAD CASE DEFINITIONS").Where(r => S(r, "RunCase", "Yes").Equals("No", StringComparison.OrdinalIgnoreCase)).Select(r => S(r, "Case"))
            .Where(n => RunCases.List(m).Any(c => c.Name == n)).ToList();
        if (notRun.Count > 0) RunCases.SetNotRun(m, notRun);
        Loads(m, Use, joints, frameAt, areaAt, Where, storyNames, notes, PointOf);

        // SAP2000's own load tables (every Load Pattern, Load Case and Load Combination field) go into its load forms.
        SapLoadTables.Read(m, t, known);
        // SAP2000's own per-object assignment and load tables (SapObjectTables) onto each object's Assign.Tables, every
        // field as the file has it, so they follow the object; a table naming an object the Modeler has not got stays kept.
        foreach (var folded in new[] { SapObjectTables.Nonprismatic, SapObjectTables.TargetPosition })
        {
            var (kind, _, fields) = SapObjectTables.Tables[folded];
            foreach (var r in T(t, SapObjectTables.InRowOf(folded)!))
            {
                var mine = fields.Where(f => S(r, f).Length > 0).ToDictionary(f => f, f => S(r, f), StringComparer.Ordinal);
                if (mine.Count == 0 || mine.GetValueOrDefault("NPSectType") == "Default") continue; // Default is what no row says
                Assign? a = kind == "frame" ? frameAt.TryGetValue(S(r, "Frame"), out var fa) ? m.LineOn(fa.Label, fa.Story) : null
                    : joints.ContainsKey(S(r, "Joint")) ? PointOf(S(r, "Joint")) : null;
                if (a is null) { notes.Add($"{folded}: {S(r, SapObjectTables.KeyField(kind))} is not one object here; left out."); continue; }
                (a.Tables ??= new(StringComparer.OrdinalIgnoreCase))[folded] = [mine];
            }
        }
        foreach (var name in t.Keys.Where(k => SapObjectTables.Has(k) && (!known.Contains(k) || SapObjectTables.AlsoNative.Contains(k, StringComparer.OrdinalIgnoreCase))).ToList())
        {
            var full = SapObjectTables.Name(name);
            var kind = SapObjectTables.Tables[full].Kind;
            var key = SapObjectTables.KeyField(kind);
            Assign? Owner(Dictionary<string, string> r)
            {
                var who = S(r, key);
                if (who.Length == 0) return null;
                if (kind == "frame") return frameAt.TryGetValue(who, out var fa) ? m.LineOn(fa.Label, fa.Story) : null;
                if (kind == "area") return areaAt.TryGetValue(who, out var aa) ? m.AreaOn(aa.Label, aa.Story) : null;
                return joints.ContainsKey(who) ? PointOf(who) : null;
            }
            var rows = T(t, name);
            if (rows.Count == 0 || rows.Exists(r => S(r, key).Length == 0 || (kind == "joint" ? !joints.ContainsKey(S(r, key)) : Owner(r) is null))) continue;
            known.Add(name);
            foreach (var r in rows)
            {
                var a = Owner(r)!;
                a.Tables ??= new(StringComparer.OrdinalIgnoreCase);
                var list = a.Tables.TryGetValue(full, out var have) ? have : a.Tables[full] = [];
                list.Add(r.Where(kv => !kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).ToDictionary(kv => kv.Key, kv => full == "Frame Fireproofing Assignments" && kv.Key == "Type" ? SapObjectTables.FireproofingType(kv.Value) : kv.Value, StringComparer.Ordinal));
            }
        }

        // SAP2000's hinge definitions go into the Modeler's own hinge forms (DefineTables.SapHinges).
        foreach (var name in t.Keys.Where(k => !known.Contains(k) && DefineTables.IsSap(k)).ToList())
        {
            known.Add(name);
            var full = DefineTables.SapHinges.Keys.First(k => k.Equals(name, StringComparison.OrdinalIgnoreCase));
            var fields = DefineTables.SapHinges[full];
            var rows = t[name].Select(r => r.Where(kv => fields.Contains(kv.Key, StringComparer.OrdinalIgnoreCase) && kv.Value.Length > 0)
                .ToDictionary(kv => fields.First(f => f.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)), kv => kv.Value, StringComparer.Ordinal)).Where(r => r.Count > 0).ToList();
            if (rows.Count == 0) continue;
            m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            m.DefinitionTables[full] = rows;
        }
        // SAP2000's named frame releases (Define > Named Property Sets > Frame Releases), by SAP2000's own fields.
        if (t.Keys.FirstOrDefault(k => !known.Contains(k) && k.Equals(DefineTables.FrameReleases, StringComparison.OrdinalIgnoreCase)) is { } relName)
        {
            known.Add(relName);
            var rows = t[relName].Select(r => r.Where(kv => DefineTables.SapFrameReleaseFields.Contains(kv.Key, StringComparer.OrdinalIgnoreCase) && kv.Value.Length > 0)
                .ToDictionary(kv => DefineTables.SapFrameReleaseFields.First(f => f.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)), kv => kv.Value, StringComparer.Ordinal)).Where(r => r.Count > 0).ToList();
            if (rows.Count > 0) { m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase); m.DefinitionTables[DefineTables.FrameReleases] = rows; }
        }
        // SAP2000's preference and analysis option tables go into the Modeler's forms of them (ProgramForms), as the file has them.
        foreach (var name in t.Keys.Where(k => !known.Contains(k) && ProgramForms.HasForm(ProgramOptions.Sap2000, k)).ToList())
        {
            known.Add(name);
            var full = ProgramForms.Catalog(ProgramOptions.Sap2000).Keys.First(k => k.Equals(name, StringComparison.OrdinalIgnoreCase));
            var formFields = ProgramForms.Fields(ProgramOptions.Sap2000, full);
            var formRow = (t[name].FirstOrDefault() ?? []).Where(fkv => fkv.Value.Length > 0 && formFields.Exists(ff => ff.Key.Equals(fkv.Key, StringComparison.OrdinalIgnoreCase)))
                .ToDictionary(fkv => formFields.First(ff => ff.Key.Equals(fkv.Key, StringComparison.OrdinalIgnoreCase)).Key, fkv => fkv.Value, StringComparer.Ordinal);
            if (formRow.Count == 0) continue;
            m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            m.DefinitionTables[full] = [formRow];
        }
        // A table the Modeler has no form for is kept as the file has it, and goes back into the .s2k.
        foreach (var name in t.Keys.Where(k => !known.Contains(k)).OrderBy(k => k, StringComparer.Ordinal))
            if (keep) KeptTables.Keep(m, "sap2000", name, t[name]);
            else notes.Add($"The table \"{name}\" ({t[name].Count} rows) has no place in the Modeler yet; it was not read.");
        DropSeed(m, t);
        return m;
    }

    /// <summary>
    /// The Modeler's own default definitions (its new model's materials and sections) that the file has none of and
    /// nothing uses are taken out again: they were shown in the Engine though the program had none, and an edit to one
    /// (or deleting it) never reached the program, or came back (the audit of 2026-12-04: a deleted frame section came
    /// back; Ahmed: no modelling gap). A tool's default material is then the model's own concrete (ModelEdit.ConcreteOf).
    /// </summary>
    private static void DropSeed(StructuralModel m, Dictionary<string, List<Dictionary<string, string>>> t)
    {
        static HashSet<string> Names(List<Dictionary<string, string>> rows, string field) => rows.Select(r => S(r, field)).Where(n => n.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seed = ModelEdit.New("seed");
        var fileMaterials = Names(T(t, "MATERIAL PROPERTIES 01 - GENERAL"), "Material");
        var fileFrames = t.Where(x => x.Key.StartsWith("FRAME SECTION PROPERTIES", StringComparison.OrdinalIgnoreCase) || x.Key.StartsWith("SECTION DESIGNER PROPERTIES", StringComparison.OrdinalIgnoreCase))
            .SelectMany(x => x.Value).Select(r => S(r, "SectionName")).Where(n => n.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fileShells = Names(T(t, "AREA SECTION PROPERTIES"), "Section");
        var usedSections = m.LineAssigns.Select(a => a.Section).Concat(m.AreaAssigns.Select(a => a.Section)).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool Drop(Definition d, IEnumerable<Definition> inSeed, HashSet<string> inFile) =>
            inSeed.Any(x => x.Name.Equals(d.Name, StringComparison.OrdinalIgnoreCase)) && !inFile.Contains(d.Name) && !usedSections.Contains(d.Name);
        m.FrameSections.RemoveAll(d => Drop(d, seed.FrameSections, fileFrames));
        m.ShellSections.RemoveAll(d => Drop(d, seed.ShellSections, fileShells));
        // A concrete section read from the file took the seed's bar material when the file's own came later; the file's own
        // bar material takes its place, so the seed's is no longer named (random edits 2026-12-04: DefaultRebar_500 came back).
        // The same for the seed's design preferences (its wall design names the seed's bar material).
        if (m.Materials.FirstOrDefault(x => x.Type.Equals("Rebar", StringComparison.OrdinalIgnoreCase) && fileMaterials.Contains(x.Name)) is { } own)
            foreach (var seedBar in seed.Materials.Where(x => x.Type.Equals("Rebar", StringComparison.OrdinalIgnoreCase) && !fileMaterials.Contains(x.Name)))
                foreach (var section in m.Passthrough)
                    section.Lines = section.Lines.Select(l => l.Replace(E2kText.Quote(seedBar.Name), E2kText.Quote(own.Name), StringComparison.Ordinal)).ToList();
        // The seed's link property too: it came back after a change of level in a model shown in other units, and the save was refused for it (2027-01-02).
        var fileLinks = t.Where(x => x.Key.StartsWith("LINK PROPERTY DEFINITIONS 01", StringComparison.OrdinalIgnoreCase)).SelectMany(x => x.Value).Select(r => S(r, "Link")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seedLinks = PropertyDefs.Links(seed).Select(l => l.Name).Where(n => !fileLinks.Contains(n) && !m.Passthrough.Exists(p => p.Lines.Any(l => !l.TrimStart().StartsWith("LINKPROP ", StringComparison.Ordinal) && l.Contains(E2kText.Quote(n), StringComparison.OrdinalIgnoreCase)))).Select(n => E2kText.Quote(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var section in m.Passthrough) section.Lines.RemoveAll(l => E2kText.Tokenize(l) is ["LINKPROP", var link, ..] && seedLinks.Contains(link));
        // And its tendon section, and what its concrete sections are reinforced with.
        var fileTendons = t.Where(x => x.Key.StartsWith("TENDON SECTION DEFINITIONS", StringComparison.OrdinalIgnoreCase)).SelectMany(x => x.Value).SelectMany(r => r.Values).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seedTendons = seed.Passthrough.SelectMany(p => p.Lines).Select(E2kText.Tokenize).Where(l => l is ["TENDONSECTION", ..]).Select(l => l[1]).Where(n => !fileTendons.Contains(E2kText.Unquote(n))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var gone = seed.FrameSections.Select(s => s.Name).Where(n => !m.FrameSections.Exists(s => s.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).Select(E2kText.Quote).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var section in m.Passthrough)
            section.Lines.RemoveAll(l => E2kText.Tokenize(l) is [var key, var name, ..] && (key == "TENDONSECTION" && seedTendons.Contains(name) || key == "CONCRETESECTION" && gone.Contains(name)));
        // A material stays while a section, tendon or other definition left in the model names it.
        m.Materials.RemoveAll(d => seed.Materials.Any(x => x.Name.Equals(d.Name, StringComparison.OrdinalIgnoreCase)) && !fileMaterials.Contains(d.Name) && Uses(m, d.Name) == 0);
    }

    /// <summary>How many sections and definitions name a material.</summary>
    private static int Uses(StructuralModel m, string material) =>
        m.FrameSections.Count(s => s.Lines.Any(l => l.Any(x => E2kText.Unquote(x).Equals(material, StringComparison.OrdinalIgnoreCase))))
        + m.ShellSections.Count(s => s.Lines.Any(l => l.Any(x => E2kText.Unquote(x).Equals(material, StringComparison.OrdinalIgnoreCase))))
        + m.Passthrough.Count(p => !p.Heading.EndsWith("DESIGN PREFERENCES", StringComparison.Ordinal) && p.Lines.Any(l => l.Contains("\"" + material + "\"", StringComparison.Ordinal)));

    private static string Unique(IEnumerable<string> used, string name)
    {
        var set = used as ISet<string> ?? used.ToHashSet(StringComparer.Ordinal);
        if (!set.Contains(name)) return name;
        for (var i = 2; ; i++) if (!set.Contains(name + "-" + i.ToString(CultureInfo.InvariantCulture))) return name + "-" + i.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>"B12_Story3" on Story3 is B12 (the name CSI ProMax gives a member on a story); other names stay as they are.</summary>
    private static string Label(string name, string story, List<string> stories)
    {
        var suffix = "_" + story;
        return name.EndsWith(suffix, StringComparison.Ordinal) && name.Length > suffix.Length ? name[..^suffix.Length] : name;
    }

    private static bool Same(LineObject a, LineObject b) =>
        a.Kind == b.Kind && a.PointI == b.PointI && a.PointJ == b.PointJ && a.StoriesBelowI == b.StoriesBelowI;

    private static AreaKind AreaKindOf(List<Xyz> c)
    {
        double x = 0, y = 0, z = 0;
        for (var i = 0; i < c.Count; i++)
        {
            var a = c[i]; var b = c[(i + 1) % c.Count];
            x += a.Y * b.Z - a.Z * b.Y; y += a.Z * b.X - a.X * b.Z; z += a.X * b.Y - a.Y * b.X;
        }
        var n = Math.Sqrt(x * x + y * y + z * z);
        if (n < 1e-12) return AreaKind.Floor;
        return Math.Abs(z) / n > 0.999 ? AreaKind.Floor : Math.Abs(z) / n < 0.001 ? AreaKind.Wall : AreaKind.Ramp;
    }

    private static void Materials(StructuralModel m, Func<string, List<Dictionary<string, string>>> use, List<string> notes)
    {
        var basic = use("MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES").GroupBy(r => S(r, "Material")).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var strength = use("MATERIAL PROPERTIES 03A - STEEL DATA").Concat(use("MATERIAL PROPERTIES 03B - CONCRETE DATA")).Concat(use("MATERIAL PROPERTIES 03E - REBAR DATA"))
            .Concat(use("MATERIAL PROPERTIES 03C - ALUMINUM DATA")).Concat(use("MATERIAL PROPERTIES 03D - COLD FORMED DATA")).Concat(use("MATERIAL PROPERTIES 03F - TENDON DATA"))
            .GroupBy(r => S(r, "Material")).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var r in use("MATERIAL PROPERTIES 01 - GENERAL"))
        {
            var name = S(r, "Material");
            var type = S(r, "Type") switch
            {
                "Concrete" => "Concrete", "Steel" => "Steel", "Rebar" => "Rebar", "Tendon" => "Tendon", "Aluminum" => "Aluminum", "ColdFormed" => "ColdFormed", "Masonry" => "Masonry", "Soil" => "Soil", _ => "Other",
            };
            var values = new Dictionary<string, double>();
            if (basic.TryGetValue(name, out var b))
            {
                values["WEIGHTPERVOLUME"] = D(b, "UnitWeight");
                values["E"] = D(b, "E1");
                if (b.ContainsKey("U12")) values["U"] = D(b, "U12");
                if (b.ContainsKey("A1")) values["A"] = D(b, "A1");
            }
            if (strength.TryGetValue(name, out var s))
            {
                if (s.ContainsKey("Fc")) values["FC"] = D(s, "Fc");
                if (s.ContainsKey("Fy")) values["FY"] = D(s, "Fy");
                if (s.ContainsKey("Fu")) values["FU"] = D(s, "Fu");
                // An aluminum's strengths have names of their own in SAP2000 (SC1e, 2026-12-23).
                if (s.ContainsKey("Fty")) values["FY"] = D(s, "Fty");
                if (s.ContainsKey("Ftu")) values["FU"] = D(s, "Ftu");
                if (s.ContainsKey("EffFy")) values["FYE"] = D(s, "EffFy");
                if (s.ContainsKey("EffFu")) values["FUE"] = D(s, "EffFu");
            }
            try { PropertyDefs.SetMaterial(m, name, m.Materials.Exists(x => x.Name == name) ? name : null, type, S(r, "Grade") is { Length: > 0 } grade ? grade : null, values); }
            catch (ArgumentException ex) { notes.Add($"Material {name}: {ex.Message} It was kept as SAP2000 gives it, without its strengths."); m.Materials.RemoveAll(x => x.Name == name); m.Materials.Add(new Material { Name = name, Lines = [["TYPE", Quote(type), "WEIGHTPERVOLUME", Number(values.GetValueOrDefault("WEIGHTPERVOLUME"))], ["SYMTYPE", Quote("Isotropic"), "E", Number(values.GetValueOrDefault("E")), "U", Number(values.GetValueOrDefault("U", 0.2)), "A", Number(values.GetValueOrDefault("A"))]] }); }

            // Everything else the material's forms hold (curves, hysteresis, damping, time dependence, acceptance
            // criteria, its grade and notes), by ETABS 23's table and field names.
            if (m.Materials.Find(x => x.Name == name) is { } mat)
            {
                var rows = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
                foreach (var (table, fields) in ProgramTables.MaterialTables)
                {
                    if (ProgramTables.SapMaterialTable(table) is not { } sap) continue;
                    var mine = use(sap).Where(x => S(x, "Material") == name)
                        .Select(x => fields.Where(f => x.ContainsKey(ProgramTables.SapField(f)) && f is not "Type" and not "GUID" && (f != "SymType" || x[ProgramTables.SapField(f)] is "Orthotropic" or "Anisotropic")).ToDictionary(f => f, f => ProgramTables.SapValue(table, f, x[ProgramTables.SapField(f)], toSap: false), StringComparer.Ordinal))
                        .Where(x => x.Count > 0).ToList();
                    if (mine.Count == 0) continue;
                    rows[table] = ProgramTables.ManyRows.Contains(table) ? mine : [mine[0]];
                }
                // Material Properties are Temperature Dependent: its values at each temperature of table 01T.
                if (S(r, "TempDepend").Equals("Yes", StringComparison.OrdinalIgnoreCase))
                    rows[ProgramTables.SapTemperatures] = use("MATERIAL PROPERTIES 01T - MATERIAL TEMPERATURES").Where(x => S(x, "Material") == name).Select(x => S(x, "Temp")).Distinct().Select(t =>
                    {
                        var row = new Dictionary<string, string>(StringComparer.Ordinal) { ["Temp"] = t };
                        foreach (var sap in ProgramTables.MaterialTables.Keys.Select(ProgramTables.SapMaterialTable).OfType<string>().Where(x => x.StartsWith("MATERIAL PROPERTIES 02", StringComparison.Ordinal) || x.StartsWith("MATERIAL PROPERTIES 03", StringComparison.Ordinal)).Distinct())
                            foreach (var (k, v) in use(sap).Where(x => S(x, "Material") == name && S(x, "Temp") == t).SelectMany(x => x)) if (k != "Material") row.TryAdd(k, v);
                        return row;
                    }).ToList();
                try { if (rows.Count > 0) ProgramTables.SetMaterialTables(mat, rows); }
                catch (ArgumentException ex) { notes.Add($"Material {name}: {ex.Message}"); }
            }
        }
    }

    private static void FrameSections(StructuralModel m, List<Dictionary<string, string>> rows, HashSet<string> beams, List<string> notes)
    {
        foreach (var r in rows)
        {
            var name = S(r, "SectionName");
            var material = S(r, "Material");
            var concrete = m.Materials.Find(x => x.Name == material)?.IsConcrete ?? false;
            double d = D(r, "t3"), b = D(r, "t2"), tf = D(r, "tf"), tw = D(r, "tw");
            var shape = S(r, "Shape");
            var dims = new Dictionary<string, double>();
            string? etabs = null;
            switch (shape)
            {
                case "Rectangular" when concrete:
                    m.FrameSections.RemoveAll(x => x.Name == name);
                    m.Passthrough.Find(p => p.Heading == "CONCRETE SECTIONS")?.Lines.RemoveAll(l => l.Contains(Quote(name) + " ", StringComparison.Ordinal));
                    m.AddRectangularSection(name, material, d, b, beams.Contains(name));
                    Modifiers(m.FrameSections[^1], r);
                    Extras(m.FrameSections[^1], r);
                    continue;
                case "Rectangular": etabs = "Steel Tube"; notes.Add($"Frame section {name} is a solid {material} rectangle in SAP2000; it opens as a tube of that size, set its real shape in Define > Section Properties."); dims = new() { ["D"] = d, ["B"] = b, ["TF"] = d / 2.01, ["TW"] = b / 2.01 }; break;
                case "Circle": etabs = concrete ? "Concrete Circle" : "Steel Rod"; dims["D"] = d; break;
                case "I/Wide Flange": etabs = "Steel I/Wide Flange"; dims = new() { ["D"] = d, ["B"] = b, ["TF"] = tf, ["TW"] = tw }; if (D(r, "t2b") > 0) { dims["BBOTTOM"] = D(r, "t2b"); dims["TFBOTTOM"] = D(r, "tfb"); } break;
                case "Box/Tube": etabs = "Steel Tube"; dims = new() { ["D"] = d, ["B"] = b, ["TF"] = tf, ["TW"] = tw }; break;
                case "Pipe": etabs = "Steel Pipe"; dims = new() { ["D"] = d, ["TW"] = tw > 0 ? tw : tf }; break;
                case "Channel": etabs = "Steel Channel"; dims = new() { ["D"] = d, ["B"] = b, ["TF"] = tf, ["TW"] = tw }; break;
                case "Tee": etabs = concrete ? "Concrete Tee" : "Steel Tee"; dims = new() { ["D"] = d, ["B"] = b, ["TF"] = tf, ["TW"] = tw }; break;
                // SAFE's concrete L beam, as F2kReader passes it on (SAP2000 itself writes no such shape).
                case "Concrete L": etabs = "Concrete L"; dims = new() { ["D"] = d, ["B"] = b, ["TF"] = tf, ["TW"] = tw }; break;
                case "Angle": etabs = "Steel Angle"; dims = new() { ["D"] = d, ["B"] = b, ["TF"] = tf, ["TW"] = tw }; break;
                case "Double Angle": etabs = "Steel Double Angle"; dims = new() { ["D"] = d, ["B"] = b, ["TF"] = tf, ["TW"] = tw, ["DIS"] = D(r, "dis") }; break;
                case "Double Channel": etabs = "Steel Double Channel"; dims = new() { ["D"] = d, ["B"] = b, ["TF"] = tf, ["TW"] = tw, ["DIS"] = D(r, "dis") }; break;
            }
            FrameSection? sec = null;
            if (etabs is not null)
                try { sec = PropertyDefs.SetShape(m, name, m.FrameSections.Exists(x => x.Name == name) ? name : null, etabs, material, dims); }
                catch (ArgumentException ex) { notes.Add($"Frame section {name} ({shape}): {ex.Message}"); }
            if (sec is null)
            {
                // A shape the Modeler has no form for (SAP2000's General, Section Designer, nonprismatic): kept with its
                // properties, so the members still have their section and stiffness.
                m.FrameSections.RemoveAll(x => x.Name == name);
                sec = new FrameSection { Name = name, Lines = [["MATERIAL", Quote(material), "SHAPE", Quote("General"), "D", Number(d > 0 ? d : 1), "B", Number(b > 0 ? b : 1),
                    "AREA", Number(D(r, "Area")), "AS2", Number(D(r, "AS2")), "AS3", Number(D(r, "AS3")), "I33", Number(D(r, "I33")), "I22", Number(D(r, "I22")), "J", Number(D(r, "TorsConst"))]] };
                m.FrameSections.Add(sec);
                // SAP2000's own row is kept, so the section goes back to SAP2000 as it was and its form shows it.
                var fgFields = DefineTables.SapHinges[DefineTables.SapFrameGeneral];
                DefineTables.Set(m, DefineTables.SapFrameGeneral, name, [r.Where(kv => kv.Value.Length > 0 && fgFields.Contains(kv.Key, StringComparer.OrdinalIgnoreCase))
                    .ToDictionary(kv => fgFields.First(f => f.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)), kv => kv.Value, StringComparer.Ordinal)]);
            }
            Modifiers(sec, r);
            Extras(sec, r);
        }
    }

    /// <summary>Each concrete section's own rebar (SAP2000's tables 02 and 03) into Modify/Show Rebar: the Engine showed its own
    /// start (5 x 3 bars) whatever the file had, so a change back to those values was no change (2026-12-23).</summary>
    private static void ConcreteRebar(StructuralModel m, Dictionary<string, List<Dictionary<string, string>>> t)
    {
        var areas = T(t, "REBAR SIZES").GroupBy(r => S(r, "RebarID")).ToDictionary(g => g.Key, g => D(g.First(), "Area"), StringComparer.Ordinal);
        foreach (var (table, beam) in new[] { ("FRAME SECTION PROPERTIES 02 - CONCRETE COLUMN", false), ("FRAME SECTION PROPERTIES 03 - CONCRETE BEAM", true) })
            foreach (var r in T(t, table))
                if (m.FrameSections.Find(x => x.Name == S(r, "SectionName")) is { Shape: "Concrete Rectangular" or "Concrete Circle" or "Concrete Tee" } s)
                    try { DefineTables.SetRebar(m, s.Name, RebarWords(r, beam, areas)); }
                    catch (ArgumentException) { } // a bar material the file does not define: the start stays
    }

    /// <summary>A row of SAP2000's concrete column or beam table in the Engine's rebar words (DefineTables.Rebar).</summary>
    internal static Dictionary<string, string> RebarWords(Dictionary<string, string> r, bool beam, IReadOnlyDictionary<string, double> areas)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal) { ["TYPE"] = beam ? "Beam" : "Column" };
        void Put(string word, string field) { if (S(r, field) is { Length: > 0 } v) d[word] = v; }
        Put("LONGBARMATERIAL", "RebarMatL"); Put("CONFINEBARMATERIAL", "RebarMatC");
        if (beam)
        {
            Put("COVERTOP", "TopCover"); Put("COVERBOTTOM", "BotCover"); Put("ATI", "TopLeftArea"); Put("ABI", "BotLeftArea"); Put("ATJ", "TopRghtArea"); Put("ABJ", "BotRghtArea");
            return d;
        }
        var circular = S(r, "ReinfConfig").Equals("Circular", StringComparison.OrdinalIgnoreCase);
        d["PATTERN"] = circular ? $"C-{D(r, "NumBarsCirc")}" : $"R-{D(r, "NumBars3Dir")}-{D(r, "NumBars2Dir")}";
        d["TRANSREINF"] = S(r, "LatReinf").ToUpperInvariant();
        d["DESIGNCHECK"] = S(r, "ReinfType").ToUpperInvariant();
        Put("COVER", "Cover");
        if (areas.TryGetValue(S(r, "BarSizeL"), out var l)) d["LONGBARAREA"] = Number(l);
        if (areas.TryGetValue(S(r, "BarSizeC"), out var tie)) d["CONFINEBARAREA"] = Number(tie);
        Put("CONFINEBARSPACING", "SpacingC");
        if (!circular) { Put("NUMCONFINEBARS3", "NumCBars3"); Put("NUMCONFINEBARS2", "NumCBars2"); }
        return d;
    }

    /// <summary>A frame section's colour, notes and fillet radius as SAP2000 keeps them, into the section's other fields.</summary>
    private static void Extras(FrameSection s, Dictionary<string, string> r)
    {
        var fields = PropertyDefs.FrameExtraFields(s.Shape);
        var x = new Dictionary<string, string>(StringComparer.Ordinal);
        if (S(r, "Color") is { Length: > 0 } c && c != "Yellow") x["Color"] = c;
        if (S(r, "Notes") is { Length: > 0 } n) x["Notes"] = n;
        if (fields.Contains("FilletRad") && D(r, "FilletRadius") > 0) x["FilletRad"] = S(r, "FilletRadius");
        // A channel's Include Shear Center Offset in Analysis when unticked (ticked is SAP2000's default, written back as Yes).
        if (fields.Contains("IncludeSCAn") && S(r, "IncludeSCAn").Equals("No", StringComparison.OrdinalIgnoreCase)) x["IncludeSCAn"] = "No";
        if (x.Count > 0) PropertyDefs.SetFrameExtras(s, x);
    }

    private static void Modifiers(FrameSection sec, Dictionary<string, string> r)
    {
        var mods = new Dictionary<string, double>
        {
            ["AMOD"] = D(r, "AMod", 1), ["A2MOD"] = D(r, "A2Mod", 1), ["A3MOD"] = D(r, "A3Mod", 1), ["JMOD"] = D(r, "JMod", 1),
            ["I2MOD"] = D(r, "I2Mod", 1), ["I3MOD"] = D(r, "I3Mod", 1), ["MMOD"] = D(r, "MMod", 1), ["WMOD"] = D(r, "WMod", 1),
        };
        PropertyDefs.SetModifiers(sec.Lines, PropertyDefs.FrameModifiers, mods);
    }

    private static void ShellSections(StructuralModel m, Func<string, List<Dictionary<string, string>>> use, Dictionary<string, List<Dictionary<string, string>>> t,
        Dictionary<string, Xyz> joints, List<string> notes)
    {
        // A section is a wall's when an upright area uses it; one no area uses is a wall's when it has the wall's colour
        // the .s2k writer gives it (Red), so an unused wall section comes back a wall.
        var upright = new HashSet<string>(StringComparer.Ordinal);
        var sectionOf = T(t, "AREA SECTION ASSIGNMENTS").GroupBy(r => S(r, "Area")).ToDictionary(g => g.Key, g => S(g.First(), "Section"), StringComparer.OrdinalIgnoreCase);
        foreach (var r in T(t, "CONNECTIVITY - AREA"))
        {
            var count = (int)D(r, "NumJoints", 0);
            var c = Enumerable.Range(1, count).Select(i => S(r, "Joint" + i.ToString(CultureInfo.InvariantCulture))).Where(joints.ContainsKey).Select(j => joints[j]).ToList();
            if (c.Count >= 3 && AreaKindOf(c) == AreaKind.Wall && sectionOf.TryGetValue(S(r, "Area"), out var s)) upright.Add(s);
        }
        var layers = use("AREA SECTION PROPERTY LAYERS").ToLookup(r => S(r, "Section"), StringComparer.Ordinal);
        foreach (var r in use("AREA SECTION PROPERTIES"))
        {
            var name = S(r, "Section");
            var modelling = S(r, "Type") switch { "Shell-Thick" => "ShellThick", "Membrane" => "Membrane", "Shell-Layered" or "Shell-Layered/Nonlinear" => "Layered", _ => "ShellThin" };
            var thickness = D(r, "Thickness", D(r, "BendThick"));
            // Plane, Asolid and the plate shells: an Engine shell section of the same name (so the areas keep it) and
            // SAP2000's own row, which goes back to SAP2000 as it was.
            var sapOnlyArea = !S(r, "AreaType", "Shell").Equals("Shell", StringComparison.OrdinalIgnoreCase) || S(r, "Type").StartsWith("Plate", StringComparison.OrdinalIgnoreCase);
            if (sapOnlyArea)
            {
                var asFields = DefineTables.SapHinges[DefineTables.SapAreaSections];
                DefineTables.Set(m, DefineTables.SapAreaSections, name, [r.Where(kv => kv.Value.Length > 0 && asFields.Contains(kv.Key, StringComparer.OrdinalIgnoreCase))
                    .ToDictionary(kv => asFields.First(f => f.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)), kv => kv.Value, StringComparer.Ordinal)]);
                if (thickness <= 0) thickness = 1;
                modelling = S(r, "Type").Equals("Plate-Thick", StringComparison.OrdinalIgnoreCase) ? "ShellThick" : S(r, "Type").StartsWith("Plate", StringComparison.OrdinalIgnoreCase) ? "ShellThin" : "Membrane";
            }
            try
            {
                var sec = PropertyDefs.SetShellType(m, name, m.ShellSections.Exists(x => x.Name == name) ? name : null, upright.Contains(name) || !sectionOf.ContainsValue(name) && S(r, "Color") == "Red", PropertyDefs.SlabTypes.FirstOrDefault(x => x.Equals(S(r, "SlabType"), StringComparison.OrdinalIgnoreCase)) ?? "Slab", modelling, thickness, S(r, "Material"), false);
                // The layers of a layered shell, as the rows the layer form and the .s2k writer use.
                if (layers.Contains(name))
                    DefineTables.Set(m, sec.IsWall ? "Wall Property Definitions - Layers" : "Slab Property Definitions - Layers", name, [.. layers[name].Select(l => new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["LayerName"] = S(l, "LayerName"), ["Distance"] = S(l, "Distance"), ["Thickness"] = S(l, "Thickness"), ["ModelType"] = S(l, "Type"), ["NumIntPts"] = S(l, "NumIntPts"), ["Material"] = S(l, "Material"),
                        ["MatAng"] = S(l, "MatAngle"), ["Behavior"] = S(l, "MatBehave"), ["S11"] = S(l, "S11Opt"), ["S22"] = S(l, "S22Opt"), ["S12"] = S(l, "S12Opt"),
                    })]);
                var mods = new Dictionary<string, double>();
                foreach (var (k, key) in new[] { ("F11MOD", "F11Mod"), ("F22MOD", "F22Mod"), ("F12MOD", "F12Mod"), ("M11MOD", "M11Mod"), ("M22MOD", "M22Mod"), ("M12MOD", "M12Mod"), ("V13MOD", "V13Mod"), ("V23MOD", "V23Mod"), ("MMOD", "MMod"), ("WMOD", "WMod") })
                    mods[k] = D(r, key, 1);
                PropertyDefs.SetModifiers(sec.Lines, PropertyDefs.ShellModifiers, mods);
                var x = new Dictionary<string, string>(StringComparer.Ordinal);
                if (S(r, "Color") is { Length: > 0 } c && c != (sec.IsWall ? "Red" : "Cyan")) x["Color"] = c;
                if (S(r, "Notes") is { Length: > 0 } n) x["Notes"] = n;
                if (D(r, "MatAngle") != 0) x["MatAngle"] = S(r, "MatAngle");
                if (D(r, "BendThick") > 0 && Math.Abs(D(r, "BendThick") - thickness) > 1e-12) x["BendThick"] = S(r, "BendThick");
                if (x.Count > 0) PropertyDefs.SetShellExtras(sec, x);
            }
            catch (ArgumentException ex) { notes.Add($"Area section {name}: {ex.Message}"); }
        }
    }

    private static bool OwnDiaphragm(Dictionary<string, string> r) => S(r, "Axis").ToUpperInvariant() is "X" or "Y" || Yes(r, "SemiRigid") || Yes(r, "MultiLevel")
        || S(r, "CoordSys") is { Length: > 0 } cs && !cs.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase);

    private static void Diaphragms(StructuralModel m, Func<string, List<Dictionary<string, string>>> use, Dictionary<string, Xyz> joints,
        Dictionary<string, (string Label, string Story)> areaAt, Dictionary<string, List<string>> areaJoints, List<string> stories,
        Func<string, PointAssign> pointOf, List<string> notes)
    {
        var typeOf = ConstraintTypeOf(use);
        var upright = OwnDiaphragms(use);
        var members = use("JOINT CONSTRAINT ASSIGNMENTS").Where(r => typeOf(r).Equals("Diaphragm", StringComparison.OrdinalIgnoreCase) && !upright.Contains(S(r, "Constraint")))
            .GroupBy(r => S(r, "Constraint")).ToDictionary(g => g.Key, g => g.Select(r => S(r, "Joint")).Where(joints.ContainsKey).ToHashSet(StringComparer.OrdinalIgnoreCase), StringComparer.Ordinal);
        use("CONSTRAINT DEFINITIONS - DIAPHRAGM");
        var byJoint = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (constraint, set) in members)
        {
            // "D1_Story2" (one per story, as CSI ProMax writes it) is the diaphragm D1.
            var name = stories.Select(s => "_" + s).FirstOrDefault(s => constraint.EndsWith(s, StringComparison.Ordinal) && constraint.Length > s.Length) is { } suffix ? constraint[..^suffix.Length] : constraint;
            if (m.Diaphragms.TrueForAll(d => d.Name != name)) m.Diaphragms.Add(new Diaphragm { Name = name });
            foreach (var j in set) byJoint[j] = name;
        }
        var onFloors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var assigns = m.AreaAssigns.ToDictionary(a => (a.Label, a.Story));
        foreach (var (area, corners) in areaJoints)
        {
            if (!areaAt.TryGetValue(area, out var where) || !assigns.TryGetValue(where, out var a)) continue;
            if (m.Area(where.Label)?.Kind != AreaKind.Floor) continue;
            if (corners.All(byJoint.ContainsKey) && corners.Select(c => byJoint[c]).Distinct().Count() == 1)
            {
                a.Diaphragm = byJoint[corners[0]];
                foreach (var c in corners) onFloors.Add(c);
            }
        }
        foreach (var (j, d) in byJoint) if (!onFloors.Contains(j)) pointOf(j).Diaphragm = d;
    }

    private static List<Dictionary<string, string>> T2(Func<string, List<Dictionary<string, string>>> use, string name) => use(name);

    private static void Releases(StructuralModel m, Func<string, List<Dictionary<string, string>>> use, Dictionary<string, (string Label, string Story)> frameAt, List<string> notes)
    {
        var assigns = m.LineAssigns.ToDictionary(a => (a.Label, a.Story));
        LineAssign? Of(Dictionary<string, string> r) => frameAt.TryGetValue(S(r, "Frame"), out var w) && assigns.TryGetValue(w, out var a) ? a : null;
        foreach (var r in use("FRAME RELEASE ASSIGNMENTS 1 - GENERAL"))
        {
            if (Of(r) is not { } a) continue;
            var keys = new[] { ("P", "P"), ("V2", "V2"), ("V3", "V3"), ("T", "T"), ("M2", "M2"), ("M3", "M3") };
            try { PropertyDefs.SetReleases(a, keys.Where(k => Yes(r, k.Item1 + "I")).Select(k => k.Item2).ToList(), keys.Where(k => Yes(r, k.Item1 + "J")).Select(k => k.Item2).ToList()); }
            catch (ArgumentException ex) { notes.Add($"Frame {S(r, "Frame")}: {ex.Message}"); }
        }
        foreach (var r in use("FRAME RELEASE ASSIGNMENTS 2 - PARTIAL FIXITY"))
        {
            if (Of(r) is not { } a) continue;
            var pfSprings = new[] { "I", "J" }.SelectMany(pfEnd => PropertyDefs.Releases.Select(pfDof => pfDof + pfEnd)).ToDictionary(pfKey => pfKey, pfKey => D(r, pfKey), StringComparer.Ordinal);
            PropertyDefs.SetPartialFixity(a, pfSprings);
        }
        // SAP2000's design overwrites, a row per frame, as the frame's rows of that table.
        foreach (var (owTable, owFields) in ProgramForms.OverwriteCatalog(ProgramOptions.Sap2000))
            foreach (var r in use(owTable.ToUpperInvariant()))
            {
                if (Of(r) is not { } a) continue;
                var owRow = owFields.Where(f => S(r, f.Key).Length > 0).ToDictionary(f => f.Key, f => S(r, f.Key), StringComparer.Ordinal);
                if (owRow.Count > 0) AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [owTable] = [owRow] });
            }
        foreach (var r in use("FRAME LOCAL AXES ASSIGNMENTS 1 - TYPICAL"))
            if (Of(r) is { } a && D(r, "Angle") != 0) PropertyDefs.Put(a.Extra, "ANG", Number(D(r, "Angle")));
        foreach (var r in use("FRAME INSERTION POINT ASSIGNMENTS"))
        {
            if (Of(r) is not { } a) continue;
            if (Cardinal(S(r, "CardinalPt")) is { } cp) { PropertyDefs.Remove(a.Extra, "CARDINALPT"); if (cp != "10") a.Extra.Insert(0, ["CARDINALPT", cp]); }
            // Mirror, joint offsets and the stiffness transform, kept as ETABS's insertion point row when any is not the default.
            var ipRow = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (ipFrom, ipTo) in new[] { ("JtOffsetXI", "XI"), ("JtOffsetYI", "YI"), ("JtOffsetZI", "ZI"), ("JtOffsetXJ", "XJ"), ("JtOffsetYJ", "YJ"), ("JtOffsetZJ", "ZJ") })
                if (D(r, ipFrom) != 0) ipRow[ipTo] = Number(D(r, ipFrom));
            if (Yes(r, "Mirror2")) ipRow["Mirror2"] = "Yes";
            if (Yes(r, "Mirror3")) ipRow["Mirror3"] = "Yes";
            if (S(r, "Transform").Equals("No", StringComparison.OrdinalIgnoreCase)) ipRow["NoTransform"] = "Yes";
            if (ipRow.Count > 0) { ipRow["OffsetCSys"] = S(r, "CoordSys").Equals("GLOBAL", StringComparison.OrdinalIgnoreCase) ? "Global" : "Local"; AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [AssignTables.Insertion] = [ipRow] }); }
        }
        foreach (var r in use("FRAME OFFSET ALONG LENGTH ASSIGNMENTS"))
        {
            if (Of(r) is not { } a) continue;
            // Automatic from Connectivity (CK2-insertion, 2026-12-31): kept as SAP2000's own row, no lengths being given.
            if (S(r, "Type").Equals("Automatic", StringComparison.OrdinalIgnoreCase))
            {
                AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { ["Frame Offset Along Length Assignments"] = [new() { ["Type"] = "Automatic", ["RigidFactor"] = S(r, "RigidFactor", "0") }] });
                continue;
            }
            // SAP2000 26's own tables (and the .SDB reader) say LengthI, LengthJ and RigidFactor; the older .s2k Offset1,
            // Offset2 and RZ. Read as 0, Model-B frame 41's 0.8 m end offset was lost in the Engine, and an end offset assigned
            // there afterwards was never written (every-command test 2026-12-06).
            string F(string newer, string older) => r.ContainsKey(newer) ? newer : older;
            PropertyDefs.Put(a.Extra, "LENGTHOFFI", Number(D(r, F("LengthI", "Offset1"))));
            PropertyDefs.Put(a.Extra, "LENGTHOFFJ", Number(D(r, F("LengthJ", "Offset2"))));
            PropertyDefs.Put(a.Extra, "RIGIDZONE", Number(D(r, F("RigidFactor", "RZ"))));
        }
        // Tension and compression limits: the Engine's form and the Information form had none of the file's (CK-all, 2026-12-31).
        foreach (var r in use("FRAME TENSION AND COMPRESSION LIMITS"))
            if (Of(r) is { } a && (Yes(r, "TensLimit") || Yes(r, "CompLimit")))
            {
                var limits = new Dictionary<string, string>(StringComparer.Ordinal) { ["IncludeTens"] = Yes(r, "TensLimit") ? "Yes" : "No", ["IncludeComp"] = Yes(r, "CompLimit") ? "Yes" : "No" };
                if (Yes(r, "TensLimit")) limits["TensLimit"] = S(r, "Tension", "0");
                if (Yes(r, "CompLimit")) limits["CompLimit"] = S(r, "Compression", "0");
                AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { ["Frame Assignments - Tension and Compression Limits"] = [limits] });
            }
        foreach (var r in use("FRAME ADDED MASS ASSIGNMENTS"))
            if (Of(r) is { } a && S(r, "MassPerLen").Length > 0) AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { ["Frame Assignments - Additional Mass"] = [new() { ["AddedMass"] = S(r, "MassPerLen") }] });
        foreach (var r in use("FRAME PROPERTY MODIFIERS"))
            if (Of(r) is { } a)
                PropertyDefs.SetModifiers(a.Extra, PropertyDefs.FrameModifiers, new Dictionary<string, double>
                {
                    ["AMOD"] = D(r, "AMod", 1), ["A2MOD"] = D(r, "AS2Mod", 1), ["A3MOD"] = D(r, "AS3Mod", 1), ["JMOD"] = D(r, "JMod", 1),
                    ["I2MOD"] = D(r, "I22Mod", 1), ["I3MOD"] = D(r, "I33Mod", 1), ["MMOD"] = D(r, "MassMod", 1), ["WMOD"] = D(r, "WeightMod", 1),
                });
    }

    /// <summary>SAP2000's insertion point name as the number ETABS uses.</summary>
    private static string? Cardinal(string name)
    {
        string[] words = ["Bottom Left", "Bottom Center", "Bottom Right", "Middle Left", "Middle Center", "Middle Right", "Top Left", "Top Center", "Top Right", "Centroid", "Shear Center"];
        var i = Array.FindIndex(words, w => name.StartsWith(w, StringComparison.OrdinalIgnoreCase) || name.StartsWith((Array.IndexOf(words, w) + 1).ToString(CultureInfo.InvariantCulture) + " ", StringComparison.Ordinal));
        if (i >= 0) return (i + 1).ToString(CultureInfo.InvariantCulture);
        return int.TryParse(name.Split(' ')[0], out var n) && n is >= 1 and <= 11 ? n.ToString(CultureInfo.InvariantCulture) : null;
    }

    /// <summary>SAP2000's pattern type in ETABS's words.</summary>
    public static string PatternType(string sap) => ModelEdit.LoadPatternTypes.FirstOrDefault(t => t.Equals(sap, StringComparison.OrdinalIgnoreCase)) ?? sap.ToLowerInvariant() switch
    {
        "dead" => "Dead", "super dead" => "Super Dead", "live" => "Live", "reduce live" => "Reducible Live", "roof live" => "Roof Live",
        "quake" => "Seismic", "wind" => "Wind", "snow" => "Snow", "temperature" => "Temperature", "notional" => "Notional",
        "pattern live" => "Pattern Live", "prestress" => "Prestress-Final", "construction" => "Construction", _ => "Other",
    };

    private static void Patterns(StructuralModel m, Func<string, List<Dictionary<string, string>>> use, List<string> notes)
    {
        foreach (var r in use("LOAD PATTERN DEFINITIONS"))
        {
            var name = S(r, "LoadPat");
            if (name.Length == 0 || m.LoadPatterns.Exists(p => p.Name == name)) continue;
            m.LoadPatterns.Add(new LoadPattern { Name = name, Type = PatternType(S(r, "DesignType")), SelfWeight = D(r, "SelfWtMult") });
        }
    }

    private static void Functions(StructuralModel m, Dictionary<string, List<Dictionary<string, string>>> t, Func<string, List<Dictionary<string, string>>> use, List<string> notes)
    {
        // SAP2000's other function tables (a code spectrum, From File, the time history types, power spectral density,
        // steady state): kept as the file has them (SapFunctions), and a spectrum or time history is also a function of
        // the model with its points.
        foreach (var name in t.Keys.Where(k => SapFunctions.Table(k) is { } full && !full.EndsWith("Response Spectrum - User", StringComparison.OrdinalIgnoreCase) && !full.EndsWith("Time History - User", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            var full = SapFunctions.Table(name)!;
            var fields = SapFunctions.Tables[full];
            var (px, py) = SapFunctions.PointFields(full);
            foreach (var g in use(name).GroupBy(r => S(r, "Name")).Where(g => g.Key.Length > 0))
            {
                var rows = g.Select(r => r.Where(kv => kv.Value.Length > 0 && fields.Contains(kv.Key, StringComparer.OrdinalIgnoreCase))
                    .ToDictionary(kv => fields.First(f => f.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)), kv => kv.Value, StringComparer.Ordinal)).ToList();
                // SAP2000 leaves the site class E of an AS 1170 spectrum out of its export, A to D are there (its own functions SA-1 to
                // SA-5, Q9b 2026-12-23), so a row without one is E and not the form's first choice.
                if (full.EndsWith("Response Spectrum - AS 1170 2007", StringComparison.OrdinalIgnoreCase) && rows[0].ContainsKey("ProbFact")) rows[0].TryAdd("SiteClass", "E");
                // A From File spectrum by frequency has its points as Frequency and Accel.
                var pts = g.Select(r => (X: r.ContainsKey(px) ? D(r, px, double.NaN) : D(r, "Frequency", double.NaN) is var fq && fq > 0 ? 1 / fq : double.NaN, Y: D(r, py, double.NaN)))
                    .Where(p => !double.IsNaN(p.X) && !double.IsNaN(p.Y)).OrderBy(p => p.X).ToList();
                m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
                var list = m.DefinitionTables.TryGetValue(full, out var have) ? have : m.DefinitionTables[full] = [];
                list.AddRange(rows);
                // User Periodic: the rows are one cycle, repeated NumCycles times.
                if (full.EndsWith("User Periodic", StringComparison.OrdinalIgnoreCase) && pts.Count > 1 && D(g.First(), "NumCycles", 1) is var cyc && cyc > 1)
                {
                    var one = pts.ToList(); var span = one[^1].X - one[0].X;
                    for (var c = 1; c < (int)Math.Round(Math.Min(cyc, 100000.0 / one.Count)); c++) pts.AddRange(one.Skip(1).Select(p => (Math.Round(p.X + c * span, 9), p.Y)));
                }
                var kind = SapFunctions.KindOf(full);
                // SAP2000 26.3 exports a code's spectrum or a generated history as its values alone, without a curve (Q2, 2026-12-23).
                if (kind is "spectrum" or "history" && pts.Count == 0 && ProgramFiles.SapFunctionRecords.Of(full) is not null)
                    notes.Add($"The function {g.Key} ({SapFunctions.TypeOf(full)}) has its values in the file and no curve: open it in Define > Functions and press OK to have its points in the Engine too.");
                else if (kind is "spectrum" or "history")
                    try { AnalysisDefs.SetFunction(m, new FunctionDef(g.Key, kind, pts, D(g.First(), "FuncDamp", 0.05))); }
                    catch (ArgumentException ex) { notes.Add(ex.Message); }
            }
        }
        foreach (var g in use("FUNCTION - RESPONSE SPECTRUM - USER").GroupBy(r => S(r, "Name")))
            try { AnalysisDefs.SetFunction(m, new FunctionDef(g.Key, "spectrum", g.Select(r => (D(r, "Period"), D(r, "Accel"))).ToList(), D(g.First(), "FuncDamp", 0.05))); }
            catch (ArgumentException ex) { notes.Add(ex.Message); }
        foreach (var g in use("FUNCTION - TIME HISTORY - USER").GroupBy(r => S(r, "Name")))
            try { AnalysisDefs.SetFunction(m, new FunctionDef(g.Key, "history", g.Select(r => (D(r, "Time"), D(r, "Value"))).ToList())); }
            catch (ArgumentException ex) { notes.Add(ex.Message); }
        // The functions a new model starts with (UnifRS, UnifTH...) are the file's own where it has them in other letters (UNIFRS): one function was listed twice, and the one
        // not in the file could be changed (full test of 0.5.3, 2027-01-02).
        var named = SapFunctions.Tables.Keys.SelectMany(t => use(t)).Select(r => S(r, "Name")).Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);
        foreach (var f in AnalysisDefs.ListFunctions(m).Where(f => !named.Contains(f.Name) && named.Any(n => n.Equals(f.Name, StringComparison.OrdinalIgnoreCase))))
            AnalysisDefs.DeleteFunction(m, f.Name, sapRows: false);
    }

    private static void Cases(StructuralModel m, Func<string, List<Dictionary<string, string>>> use, List<string> notes)
    {
        static ILookup<string, Dictionary<string, string>> By(List<Dictionary<string, string>> rows) => rows.ToLookup(r => S(r, "Case"), StringComparer.Ordinal);
        var statics = By(use("CASE - STATIC 1 - LOAD ASSIGNMENTS"));
        var nonlinear = By(use("CASE - STATIC 4 - NONLINEAR PARAMETERS"));
        var modal = By(use("CASE - MODAL 1 - GENERAL"));
        var ritzLoads = By(use("SAFE RITZ LOADS"));
        var spectrum = By(use("CASE - RESPONSE SPECTRUM 1 - GENERAL"));
        var spectrumLoads = By(use("CASE - RESPONSE SPECTRUM 2 - LOAD ASSIGNMENTS"));
        var modalHistory = By(use("CASE - MODAL HISTORY 1 - GENERAL"));
        var modalHistoryLoads = By(use("CASE - MODAL HISTORY 2 - LOAD ASSIGNMENTS"));
        var directHistory = By(use("CASE - DIRECT HISTORY 1 - GENERAL"));
        var directHistoryLoads = By(use("CASE - DIRECT HISTORY 2 - LOAD ASSIGNMENTS"));
        var buckling = By(use("CASE - BUCKLING 1 - GENERAL"));
        var bucklingLoads = By(use("CASE - BUCKLING 2 - LOAD ASSIGNMENTS"));
        // SAP2000 26.3 names a direct history's acceleration "Accel U1" (P16a CPM-THL export).
        static string Dir(string u) => u.ToUpperInvariant().Replace("ACCEL ", "") switch { "U1" or "UX" => "U1", "U2" or "UY" => "U2", _ => "U3" };
        static List<CaseLoad> Patterns(IEnumerable<Dictionary<string, string>> rows) => rows
            .Where(r => S(r, "LoadType", "Load pattern").StartsWith("Load", StringComparison.OrdinalIgnoreCase))
            .Select(r => new CaseLoad("pattern", S(r, "LoadName"), D(r, "LoadSF", 1), S(r, "Function") is { Length: > 0 } f ? f : null, 0, D(r, "ArrivalTime"))).ToList();
        static List<CaseLoad> Mixed(IEnumerable<Dictionary<string, string>> rows) => rows.Select(r => S(r, "LoadType").StartsWith("Acc", StringComparison.OrdinalIgnoreCase)
            ? new CaseLoad("accel", Dir(S(r, "LoadName")), D(r, "LoadSF", D(r, "TransAccSF", 1)), S(r, "Function") is { Length: > 0 } f ? f : null, D(r, "Angle"), D(r, "ArrivalTime"))
            : new CaseLoad("pattern", S(r, "LoadName"), D(r, "LoadSF", 1), S(r, "Function") is { Length: > 0 } g ? g : null, 0, D(r, "ArrivalTime"))).ToList();

        var defs = new List<CaseDef>();
        foreach (var r in use("LOAD CASE DEFINITIONS"))
        {
            var name = S(r, "Case");
            var init = S(r, "InitialCond", "Zero") is var i && !i.Equals("Zero", StringComparison.OrdinalIgnoreCase) && i.Length > 0 ? i : null;
            var modalCase = S(r, "ModalCase", "MODAL");
            CaseDef? def = S(r, "Type") switch
            {
                "LinStatic" => new CaseDef(name, "Linear Static", Patterns(statics[name])),
                "NonStatic" => new CaseDef(name, "Nonlinear Static", Patterns(statics[name]))
                {
                    InitialCase = init,
                    Geometric = nonlinear[name].Select(x => S(x, "GeoNonLin")).FirstOrDefault() switch { "P-Delta" => "P-Delta", null or "" or "None" => "None", _ => "P-Delta and Large Displacements" },
                },
                "LinModal" => modal[name].FirstOrDefault() is var mo
                    ? new CaseDef(name, mo is not null && S(mo, "ModeType").Equals("Ritz", StringComparison.OrdinalIgnoreCase) ? "Modal - Ritz" : "Modal - Eigen", ritzLoads[name].Select(x => new CaseLoad(S(x, "LoadType") == "Acceleration" ? "accel" : "pattern", S(x, "LoadName"), 1)).ToList())
                    { EigenShift = mo is null ? 0 : D(mo, "SafeShift"), EigenCutoff = mo is null ? 0 : D(mo, "SafeCutoff"), EigenTolerance = mo is null ? 1e-9 : D(mo, "SafeTol", 1e-9), // F2kReader's own columns, of a .f2k only
                      MaxModes = (int)(mo is null ? 12 : D(mo, "MaxNumModes", 12)), MinModes = (int)(mo is null ? 1 : D(mo, "MinNumModes", 1)) }
                    : null,
                "LinRespSpec" => spectrum[name].FirstOrDefault() is var sp
                    ? new CaseDef(name, "Response Spectrum", // SAP2000 26.3 writes no LoadType on these rows (S07, 2026-12-22): an acceleration has TransAccSF, a Displacement Inertia Loading's pattern LoadSF (DIL2).
                        Mixed(spectrumLoads[name].Select(x => new Dictionary<string, string>(x, x.Comparer) { ["LoadType"] = ProgramFiles.SdbEdits.IsDisplaced(x) ? "Load pattern" : "Acceleration" })).ToList())
                    {
                        ModalCase = modalCase,
                        ModalCombo = sp is null ? "CQC" : S(sp, "ModalCombo", "CQC") is "10 Percent" ? "NRC 10 Percent" : S(sp, "ModalCombo", "CQC"), DirCombo = sp is null ? "SRSS" : S(sp, "DirCombo", "SRSS"),
                        Damping = sp is null ? 0.05 : D(sp, "ConstDamp", 0.05), Eccentricity = sp is null ? 0 : D(sp, "EccenRatio"),
                    }
                    : null,
                "LinModHist" or "NonModHist" => modalHistory[name].FirstOrDefault() is var mh
                    ? new CaseDef(name, S(r, "Type") == "LinModHist" ? "Linear Modal History" : "Nonlinear Modal History (FNA)", Mixed(modalHistoryLoads[name]))
                    { InitialCase = init, ModalCase = modalCase, Steps = (int)(mh is null ? 100 : D(mh, "OutSteps", 100)), StepSize = mh is null ? 0.01 : D(mh, "StepSize", 0.01), Damping = mh is null ? 0.05 : D(mh, "ConstDamp", 0.05) }
                    : null,
                "LinDirHist" or "NonDirHist" => directHistory[name].FirstOrDefault() is var dh
                    ? new CaseDef(name, S(r, "Type") == "LinDirHist" ? "Linear Direct History" : "Nonlinear Direct History", Mixed(directHistoryLoads[name]))
                    { InitialCase = init, Steps = (int)(dh is null ? 100 : D(dh, "OutSteps", 100)), StepSize = dh is null ? 0.01 : D(dh, "StepSize", 0.01) }
                    : null,
                "LinBuckling" => new CaseDef(name, "Buckling", Patterns(bucklingLoads[name])) { InitialCase = init, MaxModes = (int)(buckling[name].FirstOrDefault() is { } bk ? D(bk, "NumBuckMode", 6) : 6) },
                _ => null,
            };
            if (S(r, "Type") is "LinMoving" or "Hyperstatic") continue; // read with the moving loads, and after the other cases
            if (def is null) { notes.Add($"Load case {name} is SAP2000's {S(r, "Type")} case, which the Modeler has no form for yet; it was not read."); continue; }
            defs.Add(def);
        }
        // Modal cases first, then the cases others start from: a case goes in once what it names is there.
        var pending = defs.OrderBy(d => d.Type.StartsWith("Modal", StringComparison.Ordinal) ? 0 : 1).ToList();
        while (pending.Count > 0)
        {
            var done = new List<CaseDef>();
            var errors = new Dictionary<string, string>();
            foreach (var d in pending)
                try { AnalysisDefs.SetCase(m, d); done.Add(d); }
                catch (ArgumentException ex) { errors[d.Name] = ex.Message; }
            pending.RemoveAll(done.Contains);
            if (done.Count == 0)
            {
                foreach (var d in pending) notes.Add($"Load case {d.Name}: {errors[d.Name]}");
                break;
            }
        }
        // A hyperstatic case (SAP2000 26.3's export, P17a CPM-HYP: Type=Hyperstatic and its BaseCase, no table of its own),
        // as the file holds it, once its base case is in.
        foreach (var r in use("LOAD CASE DEFINITIONS").Where(r => S(r, "Type") == "Hyperstatic"))
        {
            var name = S(r, "Case"); var baseCase = S(r, "BaseCase");
            if (m.LoadCases.Exists(c => c.Name == name)) continue;
            if (!m.LoadCases.Exists(c => c.Name == baseCase)) { notes.Add($"Hyperstatic case {name}: its base case '{baseCase}' was not read."); continue; }
            m.LoadCases.Add(new LoadCase { Name = name, Lines = [["TYPE", Quote("Hyperstatic"), "HYPERSTATICCASE", Quote(baseCase), "HYPERSTATICSUPPORT", Quote("Springs"), "HYPERSTATICSF", "1"]] });
        }
    }

    private static void Combos(StructuralModel m, Func<string, List<Dictionary<string, string>>> use, List<string> notes)
    {
        var rows = use("COMBINATION DEFINITIONS");
        var order = new List<string>();
        var byName = new Dictionary<string, LoadCombo>(StringComparer.Ordinal);
        foreach (var r in rows)
        {
            var name = S(r, "ComboName");
            if (!byName.TryGetValue(name, out var c))
            {
                // SAP2000's tables say Abs Add where its form, and the Engine's, say Absolute Add.
                byName[name] = c = new LoadCombo { Name = name, Lines = [["TYPE", Quote(S(r, "ComboType", "Linear Add") is "Abs Add" ? "Absolute Add" : S(r, "ComboType", "Linear Add"))]] };
                order.Add(name);
            }
            var item = S(r, "CaseName");
            if (item.Length == 0) continue;
            c.Lines.Add([S(r, "CaseType").Equals("Response Combo", StringComparison.OrdinalIgnoreCase) ? "LOADCOMBO" : "LOADCASE", Quote(item), "SF", S(r, "ScaleFactor", "1")]);
        }
        foreach (var name in order) m.Combos.Add(byName[name]);
    }

    private static void Loads(StructuralModel m, Func<string, List<Dictionary<string, string>>> use, Dictionary<string, Xyz> joints,
        Dictionary<string, (string Label, string Story)> frameAt, Dictionary<string, (string Label, string Story)> areaAt,
        Func<string, (int Level, PlanPoint Point)> where, List<string> stories, List<string> notes, Func<string, PointAssign> pointOf)
    {
        // A row the Modeler cannot hold as its own load (another coordinate system, a moment along the frame, a joint
        // pattern, a gradient, a curvature) is kept on its object as SAP2000 has it (SapObjectTables, " (kept)").
        static bool Global(Dictionary<string, string> r) => S(r, "CoordSys", "GLOBAL").Equals("GLOBAL", StringComparison.OrdinalIgnoreCase);
        static bool Plain(Dictionary<string, string> r)
        {
            var cs = S(r, "CoordSys", "GLOBAL").ToUpperInvariant();
            var dir = S(r, "Dir", "Gravity").ToUpperInvariant();
            return cs == "GLOBAL" ? dir is "GRAVITY" or "X" or "Y" or "Z" : cs == "LOCAL" && dir is "1" or "2" or "3";
        }
        void Keep(Assign? a, string table, Dictionary<string, string> r, string key)
        {
            if (a is null) return;
            a.Tables ??= new(StringComparer.OrdinalIgnoreCase);
            var full = table + SapObjectTables.Kept;
            var fields = SapObjectTables.Tables[full].Fields;
            (a.Tables.TryGetValue(full, out var list) ? list : a.Tables[full] = []).Add(r.Where(kv => !kv.Key.Equals(key, StringComparison.OrdinalIgnoreCase) && fields.Contains(kv.Key, StringComparer.OrdinalIgnoreCase))
                .ToDictionary(kv => fields.First(f => f.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)), kv => kv.Value, StringComparer.Ordinal));
        }
        LineAssign? FrameOf((string Label, string Story) f) => m.LineOn(f.Label, f.Story);
        static string Dir(string sap) => sap.ToUpperInvariant() switch
        {
            "GRAVITY" => "GRAV", "X" => "X", "Y" => "Y", "Z" => "Z", "1" => "1", "2" => "2", "3" => "3",
            "X PROJECTED" => "XPROJ", "Y PROJECTED" => "YPROJ", "GRAVITY PROJECTED" => "GRAVPROJ", _ => "GRAV",
        };
        var lengths = Physical.Frames(m).ToDictionary(f => (f.Label, f.Story), f => f.Length);
        foreach (var r in use("FRAME LOADS - DISTRIBUTED"))
        {
            if (!frameAt.TryGetValue(S(r, "Frame"), out var f)) continue;
            if (S(r, "Type", "Force").Equals("Moment", StringComparison.OrdinalIgnoreCase) || !Plain(r)) { Keep(FrameOf(f), "Frame Loads - Distributed", r, "Frame"); continue; }
            double a = D(r, "FOverLA"), b = D(r, "FOverLB", a);
            double from = D(r, "RelDistA", 0), to = D(r, "RelDistB", 1);
            if (S(r, "DistType").StartsWith("Abs", StringComparison.OrdinalIgnoreCase) && lengths.TryGetValue(f, out var len) && len > 0) { from = D(r, "AbsDistA") / len; to = D(r, "AbsDistB") / len; }
            var tokens = Math.Abs(a - b) < 1e-12 && from <= 1e-9 && to >= 1 - 1e-9
                ? AnalysisDefs.LoadTokens("frame_uniform", S(r, "LoadPat"), new Dictionary<string, double> { ["value"] = a }, Dir(S(r, "Dir", "Gravity")))
                : AnalysisDefs.LoadTokens("frame_trapezoid", S(r, "LoadPat"), new Dictionary<string, double> { ["start"] = a, ["end"] = b, ["from"] = from, ["to"] = to }, Dir(S(r, "Dir", "Gravity")));
            m.LineLoads.Add(new LineLoad { Object = f.Label, Story = f.Story, Tokens = tokens });
        }
        foreach (var r in use("FRAME LOADS - POINT"))
        {
            if (!frameAt.TryGetValue(S(r, "Frame"), out var f)) continue;
            if (!Plain(r)) { Keep(FrameOf(f), "Frame Loads - Point", r, "Frame"); continue; }
            var rel = D(r, "RelDist", 0.5);
            if (S(r, "DistType").StartsWith("Abs", StringComparison.OrdinalIgnoreCase) && lengths.TryGetValue(f, out var len) && len > 0) rel = D(r, "AbsDist") / len;
            var moment = S(r, "Type").Equals("Moment", StringComparison.OrdinalIgnoreCase);
            m.LineLoads.Add(new LineLoad { Object = f.Label, Story = f.Story, Tokens = AnalysisDefs.LoadTokens("frame_point", S(r, "LoadPat"),
                new Dictionary<string, double> { [moment ? "moment" : "value"] = D(r, "Force", D(r, "Moment")), ["distance"] = rel }, Dir(S(r, "Dir", "Gravity"))) });
        }
        // A frame temperature by element is the Modeler's own; a gradient or a joint pattern is kept as SAP2000 has it.
        var frameTemps = use("FRAME LOADS - TEMPERATURE");
        foreach (var r in frameTemps.Where(r => !(S(r, "Type", "Temperature").Equals("Temperature", StringComparison.OrdinalIgnoreCase) && !ByPattern(r))))
            if (frameAt.TryGetValue(S(r, "Frame"), out var f)) Keep(FrameOf(f), "Frame Loads - Temperature", r, "Frame");
        Temperatures(frameTemps.Where(r => S(r, "Type", "Temperature").Equals("Temperature", StringComparison.OrdinalIgnoreCase) && !ByPattern(r)).ToList(), "Frame", frameAt, "frame_temperature", (o, s, tk) => m.LineLoads.Add(new LineLoad { Object = o, Story = s, Tokens = tk }));
        foreach (var r in use("FRAME LOADS - STRAIN"))
            if (frameAt.TryGetValue(S(r, "Frame"), out var f))
            {
                var component = S(r, "Component", "Strain11");
                if (ByPattern(r) || !component.StartsWith("Strain", StringComparison.OrdinalIgnoreCase)) { Keep(FrameOf(f), "Frame Loads - Strain", r, "Frame"); continue; }
                m.LineLoads.Add(new LineLoad { Object = f.Label, Story = f.Story, Tokens = AnalysisDefs.LoadTokens("frame_strain", S(r, "LoadPat"), new Dictionary<string, double> { ["strain"] = D(r, "Strain", D(r, "Value")) }, component[6..]) });
            }

        AreaAssign? AreaOf((string Label, string Story) x) => m.AreaOn(x.Label, x.Story);
        foreach (var r in use("AREA LOADS - UNIFORM"))
        {
            if (!areaAt.TryGetValue(S(r, "Area"), out var a)) continue;
            if (!Plain(r)) { Keep(AreaOf(a), "Area Loads - Uniform", r, "Area"); continue; }
            m.AreaLoads.Add(new AreaLoad { Object = a.Label, Story = a.Story, Tokens = AnalysisDefs.LoadTokens("shell_uniform", S(r, "LoadPat"), new Dictionary<string, double> { ["value"] = D(r, "UnifLoad") }, Dir(S(r, "Dir", "Gravity"))) });
        }
        var areaTemps = use("AREA LOADS - TEMPERATURE");
        bool PlainTemp(Dictionary<string, string> r) => S(r, "Type", "Temperature").Equals("Temperature", StringComparison.OrdinalIgnoreCase) && !ByPattern(r);
        foreach (var r in areaTemps.Where(r => !PlainTemp(r)))
            if (areaAt.TryGetValue(S(r, "Area"), out var a)) Keep(AreaOf(a), "Area Loads - Temperature", r, "Area");
        Temperatures(areaTemps.Where(PlainTemp).ToList(), "Area", areaAt, "shell_temperature", (o, s, tk) => m.AreaLoads.Add(new AreaLoad { Object = o, Story = s, Tokens = tk }));
        foreach (var r in use("AREA LOADS - STRAIN"))
            if (areaAt.TryGetValue(S(r, "Area"), out var a))
                if (ByPattern(r) || !S(r, "Component", "Strain11").StartsWith("Strain", StringComparison.OrdinalIgnoreCase)) Keep(AreaOf(a), "Area Loads - Strain", r, "Area");
                else m.AreaLoads.Add(new AreaLoad { Object = a.Label, Story = a.Story, Tokens = AnalysisDefs.LoadTokens("shell_strain", S(r, "LoadPat"), new Dictionary<string, double> { ["strain"] = D(r, "Strain", D(r, "Value")) }, S(r, "Component").Replace("Strain", "", StringComparison.OrdinalIgnoreCase)) });

        void Joint(string table, string kind, (string Sap, string Key)[] keys)
        {
            foreach (var r in use(table))
            {
                var j = S(r, "Joint");
                if (!joints.ContainsKey(j)) continue;
                if (!Global(r)) { Keep(pointOf(j), table.Equals("JOINT LOADS - FORCE", StringComparison.OrdinalIgnoreCase) ? "Joint Loads - Force" : "Joint Loads - Ground Displacement", r, "Joint"); continue; }
                var w = where(j);
                var v = keys.Where(k => D(r, k.Sap) != 0).ToDictionary(k => k.Key, k => D(r, k.Sap));
                m.PointLoads.Add(new PointLoad { Object = w.Point.Name, Story = stories[w.Level], Tokens = AnalysisDefs.LoadTokens(kind, S(r, "LoadPat"), v, "") });
            }
        }
        Joint("JOINT LOADS - FORCE", "joint_force", [("F1", "fx"), ("F2", "fy"), ("F3", "fz"), ("M1", "mx"), ("M2", "my"), ("M3", "mz")]);
        Joint("JOINT LOADS - GROUND DISPLACEMENT", "joint_displacement", [("U1", "ux"), ("U2", "uy"), ("U3", "uz"), ("R1", "rx"), ("R2", "ry"), ("R3", "rz")]);
    }

    // A load given by a joint pattern. SAP2000 26.3's own rows say "None" for a load with none (C1h, 2026-12-23): such a load is the
    // Modeler's own, and was kept as a row of SAP2000's, where the Engine could not replace or delete it.
    private static bool ByPattern(Dictionary<string, string> r) => S(r, "JtPattern") is { Length: > 0 } p && !p.Equals("None", StringComparison.OrdinalIgnoreCase);

    private static void Temperatures(List<Dictionary<string, string>> rows, string field, Dictionary<string, (string Label, string Story)> at, string kind, Action<string, string, List<string>> add)
    {
        // A temperature and its gradient on one object and pattern are one load in the Modeler.
        foreach (var g in rows.GroupBy(r => (S(r, field), S(r, "LoadPat"))))
        {
            if (!at.TryGetValue(g.Key.Item1, out var o)) continue;
            var v = new Dictionary<string, double>();
            foreach (var r in g)
                if (S(r, "Type").StartsWith("Gradient", StringComparison.OrdinalIgnoreCase)) v["gradient"] = D(r, "Temp"); else v["temperature"] = D(r, "Temp");
            if (!v.ContainsKey("temperature")) v["temperature"] = 0;
            add(o.Label, o.Story, AnalysisDefs.LoadTokens(kind, g.Key.Item2, v, ""));
        }
    }

    private static long Key(double v) => (long)Math.Round(v / Tol);
}
