using System.Globalization;
using System.Text;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.S2k;

/// <summary>
/// Writes a model as a SAP2000 text file (.s2k), which licensed SAP2000 opens with File > Import > SAP2000 .s2k Text
/// File. SAP2000 has no stories: every member becomes joints and objects in 3D, stories become Z grid lines and
/// groups (one per story, so a story can still be selected), and a rigid diaphragm becomes one diaphragm constraint
/// per story. Units, materials, sections, supports, loads, load cases and combinations go across as they are.
/// What has no plain SAP2000 equal (decks, links, design preferences, pier labels) is left out and named in Notes.
/// </summary>
public static class S2kWriter
{
    /// <summary>The SAP2000 version written into the file. SAP2000 opens files from its own version and older.</summary>
    public const string ProgramVersion = "24.0.0";

    /// <summary>Fixed by the tests so the header line does not change.</summary>
    public static DateTime? SavedAt { get; set; }

    public sealed record Result(string Text, int Joints, int Frames, int Areas, IReadOnlyList<string> Notes)
    {
        /// <summary>The tables written as the file had them (kept tables): their rows already use the file's names.</summary>
        public IReadOnlyList<string> AsFiled { get; init; } = [];

        /// <summary>The number each frame and area drawn since the file was read has in the text, by "frame|" or "area|" and the Engine's label and level (B1_Story1).</summary>
        public IReadOnlyDictionary<string, string> Numbers { get; init; } = new Dictionary<string, string>();
    }

    private const double Tol = 1e-6;

    public static Result WriteFile(StructuralModel m, string path)
    {
        var result = Write(m, Path.GetFileName(path));
        // Steel design targets typed in the Engine stay out of the tables SAP2000 imports: a row of them damages the open model there
        // (SapKept.IsDesignTarget, 2026-12-30). The .sdb has them (SapRecords), and a file SAP2000 wrote with them keeps them.
        foreach (var table in new[] { DesignSelections.SapDisplacementTargets, DesignSelections.SapPeriodTargets })
        {
            var head = $"TABLE:  \"{table.ToUpperInvariant()}\"";
            var at = result.Text.IndexOf(head, StringComparison.Ordinal);
            if (at < 0 || m.Source is { Program: "sap2000" } source && source.Original.Contains(head, StringComparison.OrdinalIgnoreCase)) continue;
            var next = result.Text.IndexOf("TABLE:  ", at + head.Length, StringComparison.Ordinal);
            if (next < 0) next = result.Text.IndexOf("END TABLE DATA", at, StringComparison.Ordinal);
            if (next > at) result = result with { Text = result.Text.Remove(at, next - at), Notes = [.. result.Notes, $"{table} are not in the .s2k's tables: {SapKept.DesignTargetsWhy}. Save the model as .sdb to keep them, or type them in SAP2000's own form."] };
        }
        result = MatchedAsUser(result);
        // The whole model goes with the file, after the tables, so the Modeler opens it again with nothing lost.
        File.WriteAllText(path, EmbeddedModel.Attach(ForProgram(result.Text), m), new UTF8Encoding(false));
        return result;
    }

    /// <summary>A time history matched to a spectrum goes into a text file as a user time history with the same points: SAP2000 26.3 leaves a matched one out of the
    /// .$2k it writes (MATCH1, 2027-01-02), so its text has no place for the choices, and a load case that uses the function would miss it. The .sdb keeps it as matched.</summary>
    private static Result MatchedAsUser(Result result)
    {
        const string matched = "TABLE:  \"FUNCTION - TIME HISTORY - MATCHED TO RESPONSE SPECTRUM\"", user = "TABLE:  \"FUNCTION - TIME HISTORY - USER\"";
        var at = result.Text.IndexOf(matched, StringComparison.Ordinal);
        if (at < 0) return result;
        var next = result.Text.IndexOf("TABLE:  ", at + matched.Length, StringComparison.Ordinal);
        if (next < 0) next = result.Text.IndexOf("END TABLE DATA", at, StringComparison.Ordinal);
        if (next < 0) return result;
        var rows = System.Text.RegularExpressions.Regex.Matches(result.Text[at..next], @"   Name=(""[^""]*""|[^ \r\n]+)   Time=[^ \r\n]+   Value=[^ \r\n]+");
        var names = rows.Select(r => r.Groups[1].Value.Trim('"')).Distinct().ToList();
        var lines = string.Concat(rows.Select(r => r.Value + "\r\n"));
        var text = result.Text.Remove(at, next - at);
        var head = text.IndexOf(user, StringComparison.Ordinal);
        text = head < 0 ? text.Insert(at, user + "\r\n" + lines + " \r\n") : text.Insert(text.IndexOf('\n', head) + 1, lines);
        return result with { Text = text, Notes = [.. result.Notes, $"Matched to a spectrum, and in the .s2k a user time history with the same points, because SAP2000's text files cannot hold a matched one: {string.Join(", ", names)}. Save the model as .sdb to keep the matching choices."] };
    }

    /// <summary>The text without the Engine's own columns, an auto select list's StartSection (Z6b) and a shell design request's notes, which SAP2000's tables do not have.</summary>
    public static string ForProgram(string text)
    {
        if (text.Contains("StartSection=", StringComparison.Ordinal)) text = System.Text.RegularExpressions.Regex.Replace(text, "   StartSection=(\"[^\"]*\"|[^ \r\n]+)", "");
        const string requests = "TABLE:  \"AREA DESIGN REQUESTS\"";
        var at = text.IndexOf(requests, StringComparison.Ordinal);
        if (at < 0) return text;
        var next = text.IndexOf("TABLE:  ", at + requests.Length, StringComparison.Ordinal) is > 0 and var n ? n : text.Length;
        return text[..at] + System.Text.RegularExpressions.Regex.Replace(text[at..next], "   Notes=(\"[^\"]*\"|[^ \r\n]+)", "") + text[next..];
    }

    static (int Key, string Units, WeakReference<ModelSource> Source)? shown;

    /// <summary>The file a model was opened from, in the units the model is shown in now. Until 0.5.3 the file's rows stayed in the file's own units, so a
    /// SAP2000 model shown in kN and m that was opened in kip and in had levels at 120 m for 120 in after a level was moved, or a template or a
    /// foundation added (found 2027-01-02 with CSI's own example files).</summary>
    static ModelSource InUnits(ModelSource source, StructuralModel m)
    {
        const string control = "PROGRAM CONTROL";
        var original = SourceTables.OriginalOf(source);
        // Only the units line is looked for first: most models are written in their file's own.
        if (System.Text.RegularExpressions.Regex.Match(original, "CurrUnits=\"([^\"]*)\"") is not { Success: true } found || found.Groups[1].Value.Split(',') is not [var force, var length, var degree]) return source;
        var file = new Units { Force = force.Trim(), Length = length.Trim(), Temperature = degree.Trim() };
        if (!ModelUnits.Known(file) || !ModelUnits.Known(m.Units) || ModelUnits.Same(file, m.Units)) return source;
        var (key, to) = (HashCode.Combine(source.Original.Length, source.Original.GetHashCode(StringComparison.Ordinal)), $"{m.Units.Force}, {m.Units.Length}, {m.Units.Temperature}");
        if (shown is { } last && last.Key == key && last.Units == to && last.Source.TryGetTarget(out var kept)) return kept;
        var tables = CsiTableText.Parse(original);
        ModelUnits.Tables(tables, file, m.Units);
        // The same way the model itself came here: read in the file's units, then shown in these.
        var written = WriteOwn(ModelUnits.Convert(S2kReader.Read(original, m.Title).Model, m.Units)).Text;
        if (tables.GetValueOrDefault(control) is [var row, ..] && CsiTableText.Parse(written).GetValueOrDefault(control) is [var mine, ..]) row["CurrUnits"] = mine["CurrUnits"];
        var made = SourceTables.Capture("sap2000", CsiTableText.Document("File", tables.Select(t => CsiTableText.Table(t.Key, t.Value.Select(r => (IReadOnlyList<(string Key, string Value)>)r.Select(f => (f.Key, f.Value)).ToList())))), written);
        shown = (key, to, new(made));
        return made;
    }

    /// <summary>The model as SAP2000's tables. A model opened from a SAP2000 file is written as that file, with only
    /// what was changed since put in (<see cref="SourceTables"/>), so nothing of the file is lost.</summary>
    public static Result Write(StructuralModel m, string fileName = "model.s2k")
    {
        var own = WriteOwn(m, fileName);
        if (m.Source is not { Program: "sap2000" } source) return own;
        source = InUnits(source, m);
        var numbers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try { return own with { Text = SourceTables.Merge(source, own.Text, own.AsFiled, m.Diaphragms.Select(d => d.Name).ToHashSet(StringComparer.Ordinal), numbers), Numbers = numbers }; }
        catch (Exception ex) when (ex is FormatException or InvalidDataException or IOException)
        {
            return own with { Notes = [.. own.Notes, $"The SAP2000 file this model was opened from could not be read back ({ex.Message}); its tables were written from the model."] };
        }
    }

    /// <summary>The model as CSI ProMax writes it, without the file it was opened from.</summary>
    public static Result WriteOwn(StructuralModel m, string fileName = "model.s2k")
    {
        var notes = new List<string>();
        var tables = new List<string>();
        var force = Force(m.Units.Force);
        var length = Length(m.Units.Length);

        Add(tables, "PROGRAM CONTROL", [.. Row(("ProgramName", "SAP2000"), ("Version", ProgramVersion), ("CurrUnits", $"{force}, {length}, {(m.Units.Temperature.StartsWith('F') ? "F" : "C")}")),
            .. ProgramForms.SapCodeFields.Select(c => (c.Field, ProgramForms.Code(m, c.Kind))).Where(c => c.Item2.Length > 0)]);
        // Analyze > Set Active Degrees of Freedom (the form's row; each one on when not set).
        var activeDof = m.DefinitionTables?.GetValueOrDefault("Active Degrees of Freedom")?.FirstOrDefault();
        Add(tables, "ACTIVE DEGREES OF FREEDOM", new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }.Select(dofKey => (dofKey, activeDof?.GetValueOrDefault(dofKey) is { Length: > 0 } dofOn ? dofOn : "Yes")).ToList());
        // GLOBAL, then the other systems Define > Coordinate Systems/Grids keeps (DefineTables.SapHinges "Coordinate Systems").
        var otherSystems = (m.DefinitionTables?.GetValueOrDefault("Coordinate Systems") ?? []).Where(r => !(r.GetValueOrDefault("Name") ?? "").Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)).ToList();
        // GLOBAL converted to a general grid (S5a, 2026-12-22): its lines are General Grids rows, and it has no Grid Lines rows.
        var generalGlobal = (m.DefinitionTables?.GetValueOrDefault("General Grids") ?? []).Any(r => (r.GetValueOrDefault("CoordSys") ?? "").Equals("GLOBAL", StringComparison.OrdinalIgnoreCase));
        // GLOBAL itself cylindrical, as SAP2000's Solid Models arches make it: its R and T lines are kept as Grid Lines rows
        // and its Z lines are the levels (TA, 2027-01-02).
        var roundGlobal = generalGlobal ? [] : (m.DefinitionTables?.GetValueOrDefault("Grid Lines") ?? []).Where(DefineTables.IsGlobalRound).ToList();
        Add(tables, "COORDINATE SYSTEMS", new[] { Row(("Name", "GLOBAL"), ("Type", generalGlobal ? "General" : roundGlobal.Count > 0 ? "Cylindrical" : "Cartesian"), ("X", "0"), ("Y", "0"), ("Z", "0"), ("AboutZ", "0"), ("AboutY", "0"), ("AboutX", "0")) }
            .Concat(otherSystems.Select(r => (IReadOnlyList<(string, string)>)DefineTables.SapHinges["Coordinate Systems"].Where(r.ContainsKey).Select(f => (f, r[f])).ToList())));

        // Grids: the plan grids, and a Z grid line at each story level so the levels can still be found in SAP2000.
        var grids = new List<IReadOnlyList<(string, string)>>();
        foreach (var gr in roundGlobal)
            grids.Add(DefineTables.SapHinges["Grid Lines"].Where(f => gr.ContainsKey(f) && f is not ("AllVisible" or "BubbleSize")).Select(f => (f, gr[f])).ToList());
        foreach (var g in m.Grids.Where(_ => !generalGlobal && roundGlobal.Count == 0))
            grids.Add(Row([("CoordSys", "GLOBAL"), ("AxisDir", g.Direction == "Y" ? "Y" : "X"), .. g.Label.Length > 0 ? new[] { ("GridID", g.Label) } : [], ("XRYZCoord", N(g.Coordinate)),
                ("LineType", "Primary"), ("LineColor", "Gray8Dark"), ("Visible", GridWord(g, "VISIBLE", "Yes")), ("BubbleLoc", GridWord(g, "BUBBLELOC", g.Direction == "Y" ? "Start" : "End"))])); // a line with no label has no GridID in SAP2000's own text
        for (var i = 0; i < m.Stories.Count && !generalGlobal; i++)
            grids.Add(Row([("CoordSys", "GLOBAL"), ("AxisDir", "Z"), .. m.Stories[i].Name.Length > 0 ? new[] { ("GridID", m.Stories[i].Name) } : [], ("XRYZCoord", N(m.Elevation(i))),
                ("LineType", "Primary"), ("LineColor", "Gray8Dark"), ("Visible", "Yes"), ("BubbleLoc", "End")]));
        // The other systems' grid lines, as their Define Grid System Data form keeps them.
        foreach (var gr in (m.DefinitionTables?.GetValueOrDefault("Grid Lines") ?? []).Where(gl => otherSystems.Any(o => o.GetValueOrDefault("Name") == gl.GetValueOrDefault("CoordSys"))))
            grids.Add(DefineTables.SapHinges["Grid Lines"].Where(gr.ContainsKey).Select(f => (f, gr[f])).ToList());
        // SAP2000 26.3 puts the grids' bubble size on the first row, with AllVisible (its own .s2k of "PILE 1200 MM").
        if (grids.Count > 0) grids[0] = [.. grids[0], ("AllVisible", "Yes"), ("BubbleSize", N(F2k.F2kSafeTables.BubbleSize(m)))];
        Add(tables, "GRID LINES", grids);

        Materials(m, tables, notes, m.Units.Length);
        var shapes = FrameSections(m, tables, notes);
        var shells = AreaSections(m, tables, notes);

        // Joints: every member end and corner, the supports and the loaded points, merged where they meet.
        var joints = new Dictionary<(long, long, long), string>();
        var jointRows = new List<IReadOnlyList<(string, string)>>();
        string Joint(Xyz p)
        {
            var key = (Key(p.X), Key(p.Y), Key(p.Z));
            if (joints.TryGetValue(key, out var name)) return name;
            name = (joints.Count + 1).ToString(CultureInfo.InvariantCulture);
            joints[key] = name;
            jointRows.Add(Row(("Joint", name), ("CoordSys", "GLOBAL"), ("CoordType", "Cartesian"), ("XorR", N(p.X)), ("Y", N(p.Y)), ("Z", N(p.Z)),
                ("SpecialJt", "No"), ("GlobalX", N(p.X)), ("GlobalY", N(p.Y)), ("GlobalZ", N(p.Z))));
            return name;
        }

        // Cables, tendons, links and solids drawn in the Engine at points the file has no joint (SapOtherObjects.Draw):
        // their joints come first, named D1, D2 ... (never a name the file gives a joint), so frames and areas ending
        // there share them; an end on a joint the file has takes the file's joint.
        var drawnJoints = new Dictionary<string, string>(StringComparer.Ordinal);
        if (SapOtherObjects.Placeholders(m) is { Count: > 0 } placeholders)
        {
            var fileJoints = SapOtherObjects.Joints(m);
            // SAP2000 makes a link's own new joint a special joint (SpecialJt=Yes, captured on Ahmed's PC 2026-12-04); a
            // cable's, tendon's or solid's stays No.
            var linkJoints = SapOtherObjects.Kept(m, SapOtherObjects.Connectivity("link")).SelectMany(r => SapOtherObjects.JointsOf("link", r)).ToHashSet(StringComparer.Ordinal);
            var d = 0;
            var drawnAt = new List<(string Name, double[] At)>();
            foreach (var ph in placeholders)
            {
                var spot = SapOtherObjects.PlaceholderAt(ph)!;
                // Within the 1e-5 SourceTables matches joints by: a placeholder nearer than that to a file joint became a new
                // D joint whose row was then given the file joint's name while the solid kept "D13" (add_solids_between_areas
                // on Model-B, 2026-12-06).
                if (SapOtherObjects.FileJointAt(fileJoints, spot, 1e-5) is { } fileJoint) { drawnJoints[ph] = fileJoint; continue; }
                var key = (Key(spot[0]), Key(spot[1]), Key(spot[2]));
                if (joints.TryGetValue(key, out var had)) { drawnJoints[ph] = had; continue; }
                // And a joint drawn before within that 1e-5 is the same joint: SourceTables kept one row of the two (D9 and
                // D14, 1.25e-6 apart, add_solids_between_areas on Model-B, 2026-12-06).
                if (drawnAt.FirstOrDefault(x => Math.Max(Math.Abs(x.At[0] - spot[0]), Math.Max(Math.Abs(x.At[1] - spot[1]), Math.Abs(x.At[2] - spot[2]))) <= 1e-5).Name is { } near)
                { drawnJoints[ph] = near; continue; }
                string name;
                do name = "D" + (++d).ToString(CultureInfo.InvariantCulture); while (fileJoints.ContainsKey(name));
                joints[key] = name;
                jointRows.Add(Row(("Joint", name), ("CoordSys", "GLOBAL"), ("CoordType", "Cartesian"), ("XorR", N(spot[0])), ("Y", N(spot[1])), ("Z", N(spot[2])),
                    ("SpecialJt", linkJoints.Contains(ph) ? "Yes" : "No"), ("GlobalX", N(spot[0])), ("GlobalY", N(spot[1])), ("GlobalZ", N(spot[2]))));
                drawnJoints[ph] = name;
                drawnAt.Add((name, spot));
            }
        }

        var groups = new Dictionary<string, List<(string Type, string Label)>>(StringComparer.Ordinal);
        void Group(string story, string type, string label)
        {
            if (!groups.TryGetValue(story, out var list)) groups[story] = list = [];
            list.Add((type, label));
        }

        var frames = Physical.Frames(m).ToList();
        var frameNames = new Dictionary<(string Label, string Story), string>();
        var connect = new List<IReadOnlyList<(string, string)>>();
        var curves = new List<IReadOnlyList<(string, string)>>();
        var frameSections = new List<IReadOnlyList<(string, string)>>();
        var lengths = new Dictionary<string, double>(StringComparer.Ordinal);
        // Assign > Frame > Material Property Overwrites: lost without a message until the form test of 2027-01-02.
        var frameMaterials = m.LineAssigns.Select(x => (x.Label, x.Story, Material: AssignTables.Row(x, "Frame Assignments - Material Overwrites").GetValueOrDefault("Material"))).Where(x => x.Material is { Length: > 0 }).ToList();
        string? OverwriteOf(PhysicalFrame f) => frameMaterials.Count == 0 ? null : frameMaterials.Find(x => x.Label == f.Label && x.Story == f.Story).Material;
        foreach (var f in frames)
        {
            var name = Name(f.Label, f.Story);
            frameNames[(f.Label, f.Story)] = name;
            lengths[name] = f.Length;
            // A SAP2000 curved frame (set_curve; sap-kinds-am V01, P1): IsCurved and its curve row.
            var sapCurve = m.Curves?.Find(c => c.Kind == "line" && c.Label == f.Label && c.Story == f.Story && SapCurve.Type(c.Type) is not null && c.Points.Count >= 3);
            connect.Add(Row(("Frame", name), ("JointI", Joint(f.I)), ("JointJ", Joint(f.J)), ("IsCurved", sapCurve is null ? "No" : "Yes")));
            if (sapCurve is not null)
                curves.Add([.. Row(("Frame", name), ("CurveType", sapCurve.Type), ("NumSegs", SapCurve.Segments(sapCurve).ToString(CultureInfo.InvariantCulture)),
                    ("XGlobal", N(sapCurve.Points[2][0])), ("YGlobal", N(sapCurve.Points[2][1])), ("ZGlobal", N(sapCurve.Points[2][2]))),
                    .. SapCurve.Radius(sapCurve) is { } radius ? Row(("Radius", N(radius))) : []]);
            Group(f.Story, "Frame", name);
            if (f.Section is { Length: > 0 } section && shapes.TryGetValue(section, out var shape))
                frameSections.Add(Row(("Frame", name), ("SectionType", shape), ("AutoSelect", "N.A."), ("AnalSect", section), ("MatProp", OverwriteOf(f) ?? "Default")));
            // SAP2000's None (Assign > Frame > Frame Sections): the frame has no section, as SAP2000 26.3 saved frame 1011
            // (P1 2026-12-14: "Frame=1011   AnalSect=None", nothing else on the row).
            else if (IsNone(f.Section) && !shapes.ContainsKey("None")) frameSections.Add(Row(("Frame", name), ("AnalSect", "None")));
            else notes.Add($"Frame {name} has no section that went across ({f.Section ?? "none"}); SAP2000 gives it its default.");
        }

        var areas = Physical.Areas(m).Where(a => a.Kind != AreaKind.Null).ToList(); // a null area (cladding) has no shell to send, as before it was read
        var areaNames = new Dictionary<(string Label, string Story), string>();
        var areaConnect = new List<IReadOnlyList<(string, string)>>();
        var areaSections = new List<IReadOnlyList<(string, string)>>();
        var diaphragms = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        // Each area's assigns by its name: a search of the whole list per area is slow on a big model.
        var assignOf = new Dictionary<(string, string), AreaAssign>();
        foreach (var x in m.AreaAssigns) assignOf.TryAdd((x.Label, x.Story), x);
        foreach (var a in areas)
        {
            var name = Name(a.Label, a.Story);
            areaNames[(a.Label, a.Story)] = name;
            var corners = a.Corners.Select(Joint).ToList();
            var row = new List<(string, string)> { ("Area", name), ("NumJoints", corners.Count.ToString(CultureInfo.InvariantCulture)) };
            for (var i = 0; i < corners.Count; i++) row.Add(("Joint" + (i + 1).ToString(CultureInfo.InvariantCulture), corners[i]));
            areaConnect.Add(row);
            Group(a.Story, "Area", name);
            if (a.Section is { Length: > 0 } section && shells.Contains(section))
                areaSections.Add(Row(("Area", name), ("Section", section), ("MatProp", assignOf.GetValueOrDefault((a.Label, a.Story)) is { } amoA && AssignTables.Row(amoA, "Area Assignments - Material Overwrites").GetValueOrDefault("Material") is { Length: > 0 } amo ? amo : "Default")));
            // SAP2000's None (Assign > Area > Sections): P1's area 62, "Area=62   Section=None   MatProp=Default".
            else if (IsNone(a.Section) && !shells.Contains("None")) areaSections.Add(Row(("Area", name), ("Section", "None"), ("MatProp", "Default")));
            else notes.Add($"Area {name} has no section that went across ({a.Section ?? "none"}); SAP2000 gives it its default.");
            // A slab on a rigid diaphragm: its corners join that story's diaphragm constraint.
            var assign = assignOf.GetValueOrDefault((a.Label, a.Story));
            if (assign?.Diaphragm is { Length: > 0 } d && a.Kind == AreaKind.Floor)
            {
                var constraint = d + "_" + a.Story;
                if (!diaphragms.TryGetValue(constraint, out var set)) diaphragms[constraint] = set = [];
                foreach (var c in corners) set.Add(c);
            }
        }

        // A joint put on by itself (no frame or area uses it, and it has no support or diaphragm) is a special joint, so
        // SAP2000 keeps it: SAP2000 drops a joint that nothing connects (Engine's add_joints, Ahmed 2026-12-03).
        var objectJoints = joints.Count;
        var loose = new HashSet<string>();

        // Supports and point diaphragms.
        var restraints = new List<IReadOnlyList<(string, string)>>();
        var points = m.Points.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First());
        foreach (var pa in m.PointAssigns)
        {
            var story = m.StoryIndex(pa.Story);
            if (story < 0 || !points.TryGetValue(pa.Point, out var p)) continue;
            var joint = Joint(Physical.At(m, p, story));
            if (pa.Restraint is null && pa.Diaphragm is null && int.TryParse(joint, NumberStyles.None, CultureInfo.InvariantCulture, out var jointNumber) && jointNumber > objectJoints) loose.Add(joint);
            Group(pa.Story, "Joint", joint);
            if (pa.Restraint is { Length: > 0 } r)
            {
                var dofs = r.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(s => s.ToUpperInvariant()).ToHashSet();
                restraints.Add(Row(("Joint", joint), ("U1", YesNo(dofs.Contains("UX"))), ("U2", YesNo(dofs.Contains("UY"))), ("U3", YesNo(dofs.Contains("UZ"))),
                    ("R1", YesNo(dofs.Contains("RX"))), ("R2", YesNo(dofs.Contains("RY"))), ("R3", YesNo(dofs.Contains("RZ")))));
            }
            if (pa.Diaphragm is { Length: > 0 } d)
            {
                var constraint = d + "_" + pa.Story;
                if (!diaphragms.TryGetValue(constraint, out var set)) diaphragms[constraint] = set = [];
                set.Add(joint);
            }
        }

        // Point loads need their joints before the joint table is written.
        var jointLoads = new List<IReadOnlyList<(string, string)>>();
        var jointDisps = new List<IReadOnlyList<(string, string)>>();
        foreach (var load in m.PointLoads)
        {
            var story = m.StoryIndex(load.Story);
            if (story < 0 || !points.TryGetValue(load.Object, out var p)) { notes.Add($"A point load on {load.Object} at {load.Story} points at nothing and was left out."); continue; }
            var type = E2kText.Unquote(E2kText.Value(load.Tokens, "TYPE") ?? "FORCE");
            double V(string key) => E2kText.TryNumber(E2kText.Value(load.Tokens, key) is { } t ? E2kText.Unquote(t) : null, out var v) ? v : 0;
            if (type.Equals("GROUNDDISP", StringComparison.OrdinalIgnoreCase))
            {
                jointDisps.Add(Row(("Joint", Joint(Physical.At(m, p, story))), ("LoadPat", load.Pattern), ("CoordSys", "GLOBAL"),
                    ("U1", N(V("UX"))), ("U2", N(V("UY"))), ("U3", N(V("UZ"))), ("R1", N(V("RX"))), ("R2", N(V("RY"))), ("R3", N(V("RZ")))));
                continue;
            }
            if (!type.Equals("FORCE", StringComparison.OrdinalIgnoreCase)) { notes.Add($"A {type} point load on {load.Object} at {load.Story} has no plain SAP2000 equal and was left out."); continue; }
            jointLoads.Add(Row(("Joint", Joint(Physical.At(m, p, story))), ("LoadPat", load.Pattern), ("CoordSys", "GLOBAL"),
                ("F1", N(V("FX"))), ("F2", N(V("FY"))), ("F3", N(V("FZ"))), ("M1", N(V("MX"))), ("M2", N(V("MY"))), ("M3", N(V("MZ")))));
        }

        // What Assign > Frame, Shell and Joint set beyond sections: releases, local axes, insertion points, end offsets,
        // modifiers and springs.
        var releases = new List<IReadOnlyList<(string, string)>>();
        var partial = new List<IReadOnlyList<(string, string)>>();
        var axes = new List<IReadOnlyList<(string, string)>>();
        var insertion = new List<IReadOnlyList<(string, string)>>();
        var offsets = new List<IReadOnlyList<(string, string)>>();
        var frameMods = new List<IReadOnlyList<(string, string)>>();
        var hingeRows = new List<IReadOnlyList<(string, string)>>();
        var hingeTypes = new List<IReadOnlyList<(string, string)>>();
        var areaMods = new List<IReadOnlyList<(string, string)>>();
        var springs = new List<IReadOnlyList<(string, string)>>();
        var springDefs = PropertyDefs.Springs(m);
        // The assignments kept as rows of ETABS's tables (AssignTables) that SAP2000 has a table for, under its own
        // names and fields. Those SAP2000 takes only by its API are set after the file opens (ModelerTables.Apply).
        var frameMass = new List<IReadOnlyList<(string, string)>>();
        var tcLimits = new List<IReadOnlyList<(string, string)>>();
        var areaMass = new List<IReadOnlyList<(string, string)>>();
        var edgeReleases = new List<IReadOnlyList<(string, string)>>();
        var panelZones = new List<IReadOnlyList<(string, string)>>();
        var areaAxes = new List<IReadOnlyList<(string, string)>>();
        var jointMass = new List<IReadOnlyList<(string, string)>>();
        var overwrites = new SortedDictionary<string, List<IReadOnlyList<(string, string)>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var x in m.LineAssigns)
        {
            if (!frameNames.TryGetValue((x.Label, x.Story), out var name)) continue;
            foreach (var second in x.Seconds ?? []) notes.Add($"Frame {name} has a second frame on its line ({second.Section ?? "no section"}), which was left out: draw it in SAP2000 if it is meant.");
            // Design > ... > View/Revise Overwrites: SAP2000's own overwrite tables, a row per frame.
            foreach (var (owTable, owRows) in (x.Tables ?? []).Where(t => ProgramForms.IsSapOverwrite(t.Key) && t.Value.Count > 0))
                (overwrites.TryGetValue(owTable, out var owList) ? owList : overwrites[owTable] = []).Add(new[] { ("Frame", name) }.Concat(ProgramForms.OverwriteCatalog(ProgramOptions.Sap2000)[owTable].Where(f => owRows[0].ContainsKey(f.Key)).Select(f => (f.Key, owRows[0][f.Key]))).ToList());
            var fmass = AssignTables.Row(x, "Frame Assignments - Additional Mass");
            if (fmass.TryGetValue("AddedMass", out var mpl)) frameMass.Add(Row(("Frame", name), ("MassPerLen", mpl))); // SAP2000 26.3: fields Frame, MassPerLen (no Cable; 0.4.57 full test)
            var tc = AssignTables.Row(x, "Frame Assignments - Tension and Compression Limits");
            if (tc.Count > 0)
                tcLimits.Add(Row(("Frame", name), ("Tendon", "No"), ("TensLimit", tc.GetValueOrDefault("IncludeTens", "No")), ("CompLimit", tc.GetValueOrDefault("IncludeComp", "No")),
                    ("Tension", tc.GetValueOrDefault("TensLimit", "0")), ("Compression", tc.GetValueOrDefault("CompLimit", "0"))));
            var (ri, rj) = PropertyDefs.ReleasesOf(x);
            if (ri.Count + rj.Count > 0)
                releases.Add(Row(("Frame", name), ("PI", YesNo(ri.Contains("P"))), ("V2I", YesNo(ri.Contains("V2"))), ("V3I", YesNo(ri.Contains("V3"))), ("TI", YesNo(ri.Contains("T"))), ("M2I", YesNo(ri.Contains("M2"))), ("M3I", YesNo(ri.Contains("M3"))),
                    ("PJ", YesNo(rj.Contains("P"))), ("V2J", YesNo(rj.Contains("V2"))), ("V3J", YesNo(rj.Contains("V3"))), ("TJ", YesNo(rj.Contains("T"))), ("M2J", YesNo(rj.Contains("M2"))), ("M3J", YesNo(rj.Contains("M3")))));
            // Partial fixity springs in SAP2000 26.3's own form (its .$2k beside the 0.4.65 field test's .sdb): no
            // PartialFix field in table 1, and table 2 with the released ends' springs only. The 0.4.65 run wrote the
            // field and all twelve values, and the next SAP2000 could not open the .sdb saved from it.
            if (ri.Count + rj.Count > 0 && PropertyDefs.PartialFixity(x) is { Count: > 0 } pf)
                partial.Add(new[] { ("Frame", name) }.Concat(new[] { ("I", ri), ("J", rj) }.SelectMany(pfEnd => PropertyDefs.Releases.Where(pfDof => pfEnd.Item2.Contains(pfDof) && pf.GetValueOrDefault(pfDof + pfEnd.Item1) != 0).Select(pfDof => (pfDof + pfEnd.Item1, N(pf.GetValueOrDefault(pfDof + pfEnd.Item1)))))).ToList());
            if (PropertyDefs.Value(x.Extra, "ANG") is { } ang) axes.Add(Row(("Frame", name), ("Angle", ang), ("AdvanceAxes", "No")));
            var ip = AssignTables.Row(x, AssignTables.Insertion);
            var cpt = PropertyDefs.Value(x.Extra, "CARDINALPT") ?? "10";
            if (cpt != "10" || ip.Count > 0)
            {
                string O(string ipKey) => ip.GetValueOrDefault(ipKey) is { Length: > 0 } ipValue ? ipValue : "0";
                insertion.Add(Row(("Frame", name), ("CardinalPt", Cardinal(cpt)), ("CoordSys", (ip.GetValueOrDefault("OffsetCSys") ?? "Local").Equals("Global", StringComparison.OrdinalIgnoreCase) ? "GLOBAL" : "Local"),
                    ("JtOffsetXI", O("XI")), ("JtOffsetYI", O("YI")), ("JtOffsetZI", O("ZI")), ("JtOffsetXJ", O("XJ")), ("JtOffsetYJ", O("YJ")), ("JtOffsetZJ", O("ZJ")),
                    ("Mirror2", ip.GetValueOrDefault("Mirror2") ?? "No"), ("Mirror3", ip.GetValueOrDefault("Mirror3") ?? "No"), ("Transform", (ip.GetValueOrDefault("NoTransform") ?? "No").Equals("Yes", StringComparison.OrdinalIgnoreCase) ? "No" : "Yes")));
            }
            var oi = PropertyDefs.Value(x.Extra, "LENGTHOFFI"); var oj = PropertyDefs.Value(x.Extra, "LENGTHOFFJ"); var rz = PropertyDefs.Value(x.Extra, "RIGIDZONE");
            if (oi is not null || oj is not null || rz is not null)
                offsets.Add(Row(("Frame", name), ("LengthType", "User Defined"), ("Offset1", oi ?? "0"), ("Offset2", oj ?? "0"), ("RZ", rz ?? "0"), ("FixedRZ", "No")));
            var fm = PropertyDefs.Modifiers(x.Extra, PropertyDefs.FrameModifiers);
            if (fm.Values.Any(v => Math.Abs(v - 1) > 1e-12))
                frameMods.Add(Row(("Frame", name), ("AMod", N(fm["AMOD"])), ("AS2Mod", N(fm["A2MOD"])), ("AS3Mod", N(fm["A3MOD"])), ("JMod", N(fm["JMOD"])), ("I22Mod", N(fm["I2MOD"])), ("I33Mod", N(fm["I3MOD"])), ("MassMod", N(fm["MMOD"])), ("WeightMod", N(fm["WMOD"]))));
            if (PropertyDefs.Value(x.Extra, "SPRINGPROP") is { } sp) notes.Add($"Frame {name} has the line spring {sp}: assign it in SAP2000 (Assign > Frame > Line Springs).");
            var hinges = PropertyDefs.HingesOf(m, x.Label, x.Story);
            // Auto hinges (SAP2000's API cannot assign hinges, so they go in by the file). "Frame Hinge Assigns 01 -
            // Overview" is not importable in SAP2000 26: an auto hinge goes in its code's table for the member, by the
            // fields read from SAP2000 26 (field/extras-api-shapes.md). Only the concrete beam table's fields are known
            // so far: its flexural hinges go in, the others are named in a note.
            var concreteBeam = m.Line(x.Label)?.Kind == LineKind.Beam && m.FrameSections.Find(fs => fs.Name == x.Section)?.Material is { } mat && m.Materials.Find(mm => mm.Name == mat)?.IsConcrete == true;
            // The frame's hinge distribution, as SAP2000 26 writes it for its own auto hinges (0.4.40: "00 - Hinge
            // Distribution Type" row with HgeDistrTyp=Nonlinear Beam Column and an absolute hinge length).
            if (concreteBeam && hinges.Exists(h => h.Dof is "M3" or "M2"))
                hingeTypes.Add(Row(("Frame", name), ("HgeDistrTyp", "Nonlinear Beam Column"), ("IsHgeLenRel", "No"), ("HgeLenAbs", N(0.1 * lengths.GetValueOrDefault(name, 3)))));
            foreach (var h in hinges)
            {
                if (concreteBeam && h.Dof is "M3" or "M2")
                    hingeRows.Add(Row(("Frame", name), ("HgeDistrTyp", "Nonlinear Beam Column"), ("CompType", "Primary"), ("DOF", h.Dof), ("VFrom", "User"), ("VUser", "0"), ("Conforming", "Yes"), ("RatioFrom", "Design"), ("RatioUser", "0"),
                        ("SaveFibResp", "No"), ("DistType", "RelDist"), ("RelDist", N(h.At)), ("AbsDist", "0"), ("LenOWType", "None"), ("LenOWRel", "0"), ("LenOWAbs", "0")));
                else notes.Add($"Frame {name} has an auto {h.Dof} hinge at {N(h.At)}: assign it in SAP2000 (Assign > Frame > Hinges); only concrete beams' M2 and M3 hinges go across by the file so far.");
            }
        }
        foreach (var x in m.AreaAssigns)
        {
            if (!areaNames.TryGetValue((x.Label, x.Story), out var name)) continue;
            if (AssignTables.Row(x, "Area Assignments - Additional Mass").TryGetValue("AddedMass", out var mpa)) areaMass.Add(Row(("Area", name), ("MassPerArea", mpa)));
            if (AssignTables.Row(x, "Area Assignments - Local Axes").TryGetValue("Angle", out var aang)) areaAxes.Add(Row(("Area", name), ("Angle", aang), ("AdvanceAxes", x.Tables?.ContainsKey("Area Local Axes Assignments 2 - Advanced") == true ? "Yes" : "No")));
            else if (x.Tables?.ContainsKey("Area Local Axes Assignments 2 - Advanced") == true) areaAxes.Add(Row(("Area", name), ("Angle", "0"), ("AdvanceAxes", "Yes")));
            var am = PropertyDefs.Modifiers(x.Extra, PropertyDefs.ShellModifiers);
            if (am.Values.Any(v => Math.Abs(v - 1) > 1e-12))
                areaMods.Add(Row(("Area", name), ("f11", N(am["F11MOD"])), ("f22", N(am["F22MOD"])), ("f12", N(am["F12MOD"])), ("m11", N(am["M11MOD"])), ("m22", N(am["M22MOD"])), ("m12", N(am["M12MOD"])), ("v13", N(am["V13MOD"])), ("v23", N(am["V23MOD"])), ("MassMod", N(am["MMOD"])), ("WeightMod", N(am["WMOD"]))));
            if (PropertyDefs.Value(x.Extra, "SPRINGPROP") is { } sp) notes.Add($"Area {name} has the area spring {sp}: assign it in SAP2000 (Assign > Area > Area Springs).");
            // Edge releases: SAP2000's own rows, or ETABS's (a row per edge, Yes for each released direction) a row per direction.
            foreach (var r in x.Tables?.GetValueOrDefault("Area Edge Release Assignments") ?? [])
                edgeReleases.Add([.. Row(("Area", name), ("Edge", r.GetValueOrDefault("Edge", "1")), ("ReleasedDOF", r.GetValueOrDefault("ReleasedDOF", "Moment"))),
                    // SAP2000 says only the spring of the direction's own kind.
                    .. new[] { "StiffTrans", "StiffRot" }.Where(k => r.ContainsKey(k) || !r.ContainsKey("StiffTrans") && !r.ContainsKey("StiffRot")).Select(k => (k, r.GetValueOrDefault(k, "0")))]);
            foreach (var r in x.Tables?.GetValueOrDefault("Area Assignments - Edge Releases") ?? [])
                foreach (var (released, spring, dof, rot) in new[] { ("RInShear", "SInShear", "In-plane", false), ("RDirForce", "SDirForce", "Direct", false), ("ROutShear", "SOutShear", "Out-of-plane", false), ("RBending", "SBending", "Moment", true), ("RTwisting", "STwisting", "Twisting", true) })
                    if (r.GetValueOrDefault(released) == "Yes")
                        edgeReleases.Add(Row(("Area", name), ("Edge", r.GetValueOrDefault("EdgeNumber", "1")), ("ReleasedDOF", dof), ("StiffTrans", rot ? "0" : r.GetValueOrDefault(spring, "0")), ("StiffRot", rot ? r.GetValueOrDefault(spring, "0") : "0")));
        }
        foreach (var pa in m.PointAssigns)
        {
            if (pa.Tables is null || m.StoryIndex(pa.Story) is var si0 && si0 < 0 || !points.TryGetValue(pa.Point, out var p0)) continue;
            var jm = AssignTables.Row(pa, "Joint Assignments - Additional Mass");
            if (jm.Count > 0)
                jointMass.Add(Row(("Joint", Joint(Physical.At(m, p0, si0))), ("CoordSys", "GLOBAL"), ("Mass1", jm.GetValueOrDefault("MassXY", "0")), ("Mass2", jm.GetValueOrDefault("MassXY", "0")), ("Mass3", jm.GetValueOrDefault("MassZ", "0")),
                    ("MMI1", jm.GetValueOrDefault("MMIX", "0")), ("MMI2", jm.GetValueOrDefault("MMIY", "0")), ("MMI3", jm.GetValueOrDefault("MMIZ", "0"))));
            // Panel zones: SAP2000's own row, or ETABS's panel zone property the joint names.
            var pz = new Dictionary<string, string>(AssignTables.Row(pa, "Joint Panel Zone Assignments"), StringComparer.Ordinal);
            if (pz.Count == 0 && AssignTables.Row(pa, "Joint Assignments - Panel Zone").GetValueOrDefault("PanelZone") is { Length: > 0 } pzName
                && (m.DefinitionTables?.GetValueOrDefault(PanelZoneDefs.Table) ?? []).Concat(PanelZoneDefs.Rows(m, PanelZoneDefs.Table)).FirstOrDefault(r => r.GetValueOrDefault("Name") == pzName) is { } def)
            {
                var src = def.GetValueOrDefault("Source") ?? "";
                pz["PZFrom"] = src.Contains("Link", StringComparison.OrdinalIgnoreCase) ? "Link" : src.Contains("Spring", StringComparison.OrdinalIgnoreCase) || src.Contains("User", StringComparison.OrdinalIgnoreCase) ? "User" : "Elastic";
                foreach (var (from, to) in new[] { ("DblPlThick", "DoublerPl"), ("SpringMajor", "MajorStiff"), ("SpringMinor", "MinorStiff"), ("LinkProp", "PZLink") })
                    if (def.GetValueOrDefault(from) is { Length: > 0 } v0) pz[to] = v0;
                pz["PZConnect"] = (def.GetValueOrDefault("Connect") ?? "").Contains("Brace", StringComparison.OrdinalIgnoreCase) ? "Braces to Other Objects" : "Beams to Other Objects";
                pz["AxesFrom"] = (def.GetValueOrDefault("AxisSource") ?? "").Contains("User", StringComparison.OrdinalIgnoreCase) ? "User" : "Column";
                if (def.GetValueOrDefault("Axis2Angle") is { Length: > 0 } ang) pz["PZAxesAngle"] = ang;
            }
            if (pz.Count > 0)
            {
                var row = new List<(string, string)> { ("Joint", Joint(Physical.At(m, p0, si0))), ("PZFrom", pz.GetValueOrDefault("PZFrom", "Elastic")) };
                foreach (var f in new[] { "DoublerPl", "MajorStiff", "MinorStiff", "PZLink", "PZConnect", "AxesFrom", "PZAxesAngle" }) if (pz.GetValueOrDefault(f) is { Length: > 0 } v) row.Add((f, v));
                panelZones.Add(row);
            }
        }
        foreach (var pa in m.PointAssigns)
        {
            if (PropertyDefs.Value(pa.Extra, "SPRINGPROP") is not { } sp) continue;
            var story = m.StoryIndex(pa.Story);
            if (story < 0 || !points.TryGetValue(pa.Point, out var p)) continue;
            var k = springDefs.Find(d => d.Kind == "point" && d.Name == sp);
            if (k is null) { notes.Add($"Joint {pa.Point}@{pa.Story} has a spring {sp} that is not defined; left out."); continue; }
            springs.Add(Row(("Joint", Joint(Physical.At(m, p, story))), ("CoordSys", "GLOBAL"), ("U1", N(k.Values["UX"])), ("U2", N(k.Values["UY"])), ("U3", N(k.Values["UZ"])), ("R1", N(k.Values["RX"])), ("R2", N(k.Values["RY"])), ("R3", N(k.Values["RZ"]))));
        }

        // The model's own groups (Define > Groups), by the SAP2000 names of their objects.
        foreach (var g in GroupDefs.Groups(m))
        {
            // A group of the engineer's named as a story is theirs alone: the story's own group is left out, so the file
            // reads back as they made it (edit carry, 2026-12-04: define_group "Story1" was read back as the story's).
            if (!groups.ContainsKey(g.Name) || m.Stories.Exists(s => s.Name.Equals(g.Name, StringComparison.Ordinal))) groups[g.Name] = [];
            foreach (var (type, label, story) in g.Members)
            {
                if (type == "LINE" && frameNames.TryGetValue((label, story), out var f)) groups[g.Name].Add(("Frame", f));
                else if (type == "AREA" && areaNames.TryGetValue((label, story), out var ar)) groups[g.Name].Add(("Area", ar));
                else if (type == "POINT" && points.TryGetValue(label, out var pt) && m.StoryIndex(story) is var si && si >= 0) groups[g.Name].Add(("Joint", Joint(Physical.At(m, pt, si))));
                else if (GroupDefs.Others.FirstOrDefault(o => o.Word == type) is { Type: { } other }) groups[g.Name].Add((other is "Cable" or "Tendon" ? "Frame" : other, label)); // SAP2000 reads no other word for those two in this table (CK13)
            }
        }

        // Define > Generalized Displacements, kept as ETABS's table rows: SAP2000 has a table for each type. A point is
        // named label@story (a label alone is the top story's).
        var genTrans = new List<IReadOnlyList<(string, string)>>(); var genRot = new List<IReadOnlyList<(string, string)>>();
        foreach (var r in m.DefinitionTables?.GetValueOrDefault("Generalized Displacement Definitions") ?? [])
        {
            var gat = r.GetValueOrDefault("PointName") ?? "";
            var (label, story) = gat.Contains('@') ? (gat[..gat.IndexOf('@')], gat[(gat.IndexOf('@') + 1)..]) : (gat, m.Stories[^1].Name);
            var si = m.StoryIndex(story);
            if (si < 0 || !points.TryGetValue(label, out var gp)) { notes.Add($"Generalized displacement {r.GetValueOrDefault("Name")}: there is no point {gat}; that row was left out."); continue; }
            var rot = (r.GetValueOrDefault("Type") ?? "").StartsWith("Rot", StringComparison.OrdinalIgnoreCase);
            var pre = rot ? "Rot" : "Trans";
            (rot ? genRot : genTrans).Add(Row(("GenDispl", r.GetValueOrDefault("Name") ?? ""), ("Joint", Joint(Physical.At(m, gp, si))),
                ("U1SF", r.GetValueOrDefault(pre + "U1SF", "0")), ("U2SF", r.GetValueOrDefault(pre + "U2SF", "0")), ("U3SF", r.GetValueOrDefault(pre + "U3SF", "0")),
                ("R1SF", r.GetValueOrDefault(pre + "R1SF", "0")), ("R2SF", r.GetValueOrDefault(pre + "R2SF", "0")), ("R3SF", r.GetValueOrDefault(pre + "R3SF", "0"))));
        }

        // SAP2000's own per-object assignment and load tables (SapObjectTables), each row with the object's name first.
        var own = new SortedDictionary<string, List<IReadOnlyList<(string, string)>>>(StringComparer.OrdinalIgnoreCase);
        void Own(Assign a, string name)
        {
            var kind = AssignTables.KindOf(a);
            foreach (var (table, rows) in a.Tables ?? [])
                if (SapObjectTables.Tables.TryGetValue(table, out var st) && st.Kind == kind)
                    foreach (var r in rows)
                        (own.TryGetValue(table, out var list) ? list : own[table] = []).Add(new[] { (SapObjectTables.KeyField(kind), name) }.Concat(st.Fields.Where(r.ContainsKey).Select(f => (f, r[f]))).ToList());
        }
        foreach (var x in m.LineAssigns) if (frameNames.TryGetValue((x.Label, x.Story), out var ofn)) Own(x, ofn);
        foreach (var x in m.AreaAssigns) if (areaNames.TryGetValue((x.Label, x.Story), out var oan)) Own(x, oan);
        foreach (var pa in m.PointAssigns)
            if (pa.Tables is not null && m.StoryIndex(pa.Story) is var osi && osi >= 0 && points.TryGetValue(pa.Point, out var op)) Own(pa, Joint(Physical.At(m, op, osi)));
                // A table the writer fills itself too (springs, masses, axes, ...) takes the SAP2000 form's rows in its place for those objects.
        void Merge(string table, List<IReadOnlyList<(string, string)>> native)
        {
            var hit = own.Keys.FirstOrDefault(k => k.Equals(table, StringComparison.OrdinalIgnoreCase));
            if (hit is null) return;
            var mine = own[hit];
            own.Remove(hit);
            var who = mine.Select(r => r[0].Item2).ToHashSet(StringComparer.OrdinalIgnoreCase);
            native.RemoveAll(r => r.Count > 0 && who.Contains(r[0].Item2));
            native.AddRange(mine);
        }
        // An object with SAP2000's advanced local axes row says so in its typical row (AdvanceAxes=Yes), as SAP2000 writes it.
        void Advanced(string advTable, string key, List<IReadOnlyList<(string, string)>> typical)
        {
            var hit = own.Keys.FirstOrDefault(k => k.Equals(advTable, StringComparison.OrdinalIgnoreCase));
            if (hit is null) return;
            foreach (var who in own[hit].Select(r => r[0].Item2).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            {
                var i = typical.FindIndex(r => r.Count > 0 && r[0].Item2.Equals(who, StringComparison.OrdinalIgnoreCase));
                var angle = i >= 0 ? typical[i].FirstOrDefault(f => f.Item1 == "Angle").Item2 ?? "0" : "0";
                var row = Row((key, who), ("Angle", angle), ("AdvanceAxes", "Yes"));
                if (i >= 0) typical[i] = row; else typical.Add(row);
            }
        }
        Advanced("Frame Local Axes Assignments 2 - Advanced", "Frame", axes);
        Advanced("Area Local Axes Assignments 2 - Advanced", "Area", areaAxes);
        // A frame with SAP2000's own auto hinge rows (Auto Hinge Assignment Data) writes those, not the ones made from the model.
        var autoOwn = own.Where(kv => SapObjectTables.AutoHinges.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)).SelectMany(kv => kv.Value.Select(r => r[0].Item2)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        hingeRows.RemoveAll(r => r.Count > 0 && autoOwn.Contains(r[0].Item2));
        Merge("Joint Spring Assignments 1 - Uncoupled", springs);
        Merge("Joint Added Mass Assignments", jointMass);
        Merge("Joint Panel Zone Assignments", panelZones);
        Merge("Frame Local Axes Assignments 1 - Typical", axes);
        Merge("Area Local Axes Assignments 1 - Typical", areaAxes);
        Merge("Frame Added Mass Assignments", frameMass);
        Merge("Area Added Mass Assignments", areaMass);
        Merge("Frame Insertion Point Assignments", insertion);
        Merge("Frame Offset Along Length Assignments", offsets);
        Merge("Frame Tension And Compression Limits", tcLimits);
        Merge("Frame Release Assignments 1 - General", releases);
        Merge("Frame Release Assignments 2 - Partial Fixity", partial);
        Merge("Frame Property Modifiers", frameMods);
        Merge("Area Stiffness Modifiers", areaMods);
        Merge("Joint Restraint Assignments", restraints);
        Merge("Frame Hinge Assigns 00 - Hinge Distribution Type", hingeTypes);
        // The nonprismatic parameters and the target position stand in the object's row of a table written here (SapObjectTables.InRowOf).
        void InRow(string table, List<IReadOnlyList<(string, string)>> rows)
        {
            if (!own.Remove(table, out var mine)) return;
            foreach (var r in mine)
                if (rows.FindIndex(x => x.Count > 0 && x[0].Item2 == r[0].Item2) is >= 0 and var at) rows[at] = [.. rows[at].Where(f => !r.Skip(1).Any(g => g.Item1 == f.Item1)), .. r.Skip(1)];
                else notes.Add($"{table}: {r[0].Item1.ToLowerInvariant()} {r[0].Item2} has no row in SAP2000's table to go in; left out.");
        }
        InRow(SapObjectTables.Nonprismatic, frameSections);
        InRow(SapObjectTables.TargetPosition, jointRows);
        // The kept rows of a load table the Modeler also writes go into that table, beside its own rows (below).
        foreach (var (ownTable, ownRows) in own) if (!SapObjectTables.IsNative(ownTable)) Add(tables, SapObjectTables.Name(ownTable).ToUpperInvariant(), ownRows);
        List<IReadOnlyList<(string, string)>> KeptRows(string sapTable) => own.TryGetValue(sapTable + SapObjectTables.Kept, out var k) ? k : [];

        Add(tables, "JOINT COORDINATES", jointRows.Select((r, i) => !loose.Contains((i + 1).ToString(CultureInfo.InvariantCulture)) ? r : r.Select(f => f.Item1 == "SpecialJt" ? (f.Item1, "Yes") : f).ToList()).ToList());
        Add(tables, "CONNECTIVITY - FRAME", connect);
        if (curves.Count > 0) Add(tables, "FRAME CURVE DATA", curves);
        Add(tables, "CONNECTIVITY - AREA", areaConnect);
        Add(tables, "FRAME SECTION ASSIGNMENTS", frameSections);
        Add(tables, "AREA SECTION ASSIGNMENTS", areaSections);
        Add(tables, "JOINT RESTRAINT ASSIGNMENTS", restraints);
        Add(tables, "JOINT SPRING ASSIGNMENTS 1 - UNCOUPLED", springs);
        Add(tables, "FRAME RELEASE ASSIGNMENTS 1 - GENERAL", releases);
        Add(tables, "FRAME RELEASE ASSIGNMENTS 2 - PARTIAL FIXITY", partial);
        foreach (var (owTable, owList) in overwrites) Add(tables, owTable.ToUpperInvariant(), owList);
        Add(tables, "FRAME LOCAL AXES ASSIGNMENTS 1 - TYPICAL", axes);
        Add(tables, "FRAME INSERTION POINT ASSIGNMENTS", insertion);
        Add(tables, "FRAME OFFSET ALONG LENGTH ASSIGNMENTS", offsets);
        Add(tables, "FRAME PROPERTY MODIFIERS", frameMods);
        Add(tables, "FRAME HINGE ASSIGNS 00 - HINGE DISTRIBUTION TYPE", hingeTypes);
        Add(tables, "FRAME HINGE ASSIGNS 04 - AUTO FEMA 356 - CONCRETE BEAM", hingeRows);
        Add(tables, "AREA STIFFNESS MODIFIERS", areaMods);
        Add(tables, "FRAME ADDED MASS ASSIGNMENTS", frameMass);
        Add(tables, "FRAME TENSION AND COMPRESSION LIMITS", tcLimits);
        Add(tables, "AREA ADDED MASS ASSIGNMENTS", areaMass);
        Add(tables, "AREA LOCAL AXES ASSIGNMENTS 1 - TYPICAL", areaAxes);
        Add(tables, "JOINT ADDED MASS ASSIGNMENTS", jointMass);
        // Before any edge constraint: SAP2000 puts an area's edge constraints back to their default on every edge
        // release it imports (SAP2000 26.3, 2026-11-26); the constraints are set after the file opens.
        Add(tables, "AREA EDGE RELEASE ASSIGNMENTS", edgeReleases);
        Add(tables, "JOINT PANEL ZONE ASSIGNMENTS", panelZones);
        Add(tables, "GENERALIZED DISPLACEMENT DEFINITIONS 1 - TRANSLATIONAL", genTrans);
        Add(tables, "GENERALIZED DISPLACEMENT DEFINITIONS 2 - ROTATIONAL", genRot);

        // Joint constraints: the floors' diaphragms, and the model's own constraints of every type.
        var constraintDefs = new Dictionary<string, List<IReadOnlyList<(string, string)>>>();
        var constraintJoints = new List<IReadOnlyList<(string, string)>>();
        void Def(string type, IReadOnlyList<(string, string)> row) { if (!constraintDefs.TryGetValue(type, out var l)) constraintDefs[type] = l = []; l.Add(row); }
        foreach (var k in diaphragms.Keys) Def("Diaphragm", Row(("Name", k), ("CoordSys", "GLOBAL"), ("Axis", "Z"), ("MultiLevel", "No")));
        // Joint and Constraint only, as SAP2000 24 exports the table: SAP2000 24 refused every row with a Type field and
        // aborted the Modeler's .s2k after 20 such errors (gap S8 of the 0.4.114 rerun on Ehab's PC, 2026-12-13). The
        // file says Version 24.0.0, and the reader finds the type by the constraint's definition table.
        constraintJoints.AddRange(diaphragms.SelectMany(d => d.Value.Select(j => Row(("Joint", j), ("Constraint", d.Key)))));
        foreach (var c in m.Extras?.Constraints ?? [])
        {
            var row = new List<(string, string)> { ("Name", c.Name) };
            if (c.Type != "Local") row.Add(("CoordSys", c.CoordSys.Length > 0 ? c.CoordSys : "GLOBAL"));
            if (ExtrasDefs.HasAxis(c.Type)) row.Add(("Axis", c.Axis));
            if (c.Type == "Diaphragm") { row.Add(("MultiLevel", c.MultiLevel ? "Yes" : "No")); if (c.SemiRigid) row.Add(("SemiRigid", "Yes")); }
            if (ExtrasDefs.HasDofs(c.Type))
                foreach (var d in c.Type == "Local" ? ExtrasDefs.LocalDofs : ExtrasDefs.GlobalDofs) row.Add((d, c.Dofs.Contains(d) ? "Yes" : "No"));
            if (c.Type == "Weld") row.Add(("Tolerance", N(c.Tolerance)));
            Def(c.Type, row);
            foreach (var j in c.Joints)
            {
                var jat = j.LastIndexOf('@');
                var story = jat > 0 ? m.StoryIndex(j[(jat + 1)..]) : -1;
                if (story < 0 || !points.TryGetValue(j[..jat], out var jp)) { notes.Add($"The constraint {c.Name} names the joint {j}, which is not in the model; left out."); continue; }
                constraintJoints.Add(Row(("Joint", Joint(Physical.At(m, jp, story))), ("Constraint", c.Name)));
            }
        }
        foreach (var (type, rows) in constraintDefs) Add(tables, "CONSTRAINT DEFINITIONS - " + type.ToUpperInvariant(), rows);
        Add(tables, "JOINT CONSTRAINT ASSIGNMENTS", constraintJoints);

        // Moving loads: lanes along frames, vehicles, vehicle classes (the moving load cases are with the load cases).
        if (m.Extras is { } extras)
        {
            var lanes = new List<IReadOnlyList<(string, string)>>();
            foreach (var lane in extras.Lanes)
                foreach (var f in lane.Frames)
                {
                    var fat = f.LastIndexOf('@');
                    if (fat <= 0 || !frameNames.TryGetValue((f[..fat], f[(fat + 1)..]), out var frame)) { notes.Add($"The lane {lane.Name} names the frame {f}, which is not in the model; left out."); continue; }
                    lanes.Add([("Lane", lane.Name), ("LaneFrom", "Frame"), ("Frame", frame), ("Width", N(lane.Width)), ("Offset", N(lane.Offset)), .. LaneData(lane, f == lane.Frames[0])]); // SAP2000 26.3's fields and order (sap-kinds-am L01)
                }
            Add(tables, "LANE DEFINITION DATA", lanes);
            // SAP2000 26's vehicle tables (0.4.40): standard vehicles, general vehicles and their loads, and classes.
            Add(tables, "VEHICLES 1 - STANDARD VEHICLES", extras.Vehicles.Where(v => v.Standard.Length > 0).Select(v => Row([("VehName", v.Name), ("Type", v.Standard), ("ScaleFactor", N(v.Scale)), .. v.DynAllow is { } allowance ? new[] { ("DynAllow", N(allowance)) } : []])));
            // A general vehicle as SAP2000's form has it: a leading load (the first axle), one row per further axle at its
            // distance with the uniform load over that length, and a trailing load (0.4.40's field keys).
            Add(tables, "VEHICLES 2 - GENERAL VEHICLES 1 - GENERAL", extras.Vehicles.Where(v => v.Standard.Length == 0).Select(v => Row(("VehName", v.Name),
                ("NumInter", Math.Max(0, v.Axles.Count - 1).ToString(CultureInfo.InvariantCulture)), ("StayInLane", v.StayInLane ? "Yes" : "No"))));
            Add(tables, "VEHICLES 3 - GENERAL VEHICLES 2 - LOADS", extras.Vehicles.Where(v => v.Standard.Length == 0).SelectMany(v =>
                v.Axles.Any(a => a.Type.Length > 0) ? v.Axles.Select(a => VehicleLoad(v.Name, a)) :
                v.Axles.Select((a, i) => i == 0
                    ? Row(("VehName", v.Name), ("LoadType", "Leading Load"), ("InterUnif", "0"), ("InterAxle", N(a.Load)))
                    : Row(("VehName", v.Name), ("LoadType", "Fixed Length"), ("InterUnif", N(v.Uniform)), ("InterAxle", N(a.Load)), ("InterMinD", N(a.Spacing)), ("InterMaxD", N(a.Spacing))))
                .Append(Row(("VehName", v.Name), ("LoadType", "Trailing Load"), ("InterUnif", "0"), ("InterAxle", "0")))));
            Add(tables, "VEHICLES 4 - VEHICLE CLASSES", extras.VehicleClasses.SelectMany(c => c.Vehicles.Select(v => Row(("VehClass", c.Name), ("VehName", v.Vehicle), ("ScaleFactor", N(v.Scale))))));
        }

        // Groups, one per story, and the model's own.
        if (groups.Count > 0)
        {
            var colors = GroupDefs.Groups(m).GroupBy(g => g.Name).ToDictionary(g => g.Key, g => g.First().Color);
            // Each group's uses as its Group Definition form set them (Use Group For), the program's defaults otherwise.
            string Use(string name, string key, bool fallback) => StructureExtras.Yes(StructureExtras.Get(m, StructureExtras.GroupTable, name), key, fallback) ? "Yes" : "No";
            Add(tables, "GROUPS 1 - DEFINITIONS", groups.Keys.Select(name => Row(("GroupName", name), ("Selection", Use(name, "Selection", true)), ("Color", colors.GetValueOrDefault(name, "Yellow")),
                ("SectionCut", Use(name, "SectionCut", true)), ("Steel", Use(name, "Steel", true)), ("Concrete", Use(name, "Concrete", true)), ("Aluminum", Use(name, "Aluminum", true)), ("ColdFormed", Use(name, "ColdFormed", true)), ("Stage", Use(name, "Stage", true)), ("Bridge", Use(name, "Bridge", true)),
                ("AutoSeismic", Use(name, "AutoSeismic", false)), ("AutoWind", Use(name, "AutoWind", false)), ("SelDesSteel", Use(name, "SelDesSteel", false)), ("SelDesAlum", Use(name, "SelDesAlum", false)), ("SelDesCold", Use(name, "SelDesCold", false)), ("MassWeight", Use(name, "MassWeight", true)))));
            Add(tables, "GROUPS 2 - ASSIGNMENTS", groups.SelectMany(g => g.Value.Distinct().Select(o => Row(("GroupName", g.Key), ("ObjectType", o.Type), ("ObjectLabel", o.Label)))));
        }

        // Section cuts by group, with the result type, location and axes their Section Cut Data form set.
        var cuts = StructureExtras.Cuts(m).Where(c => groups.ContainsKey(c.Group) || c.Group.Equals("ALL", StringComparison.OrdinalIgnoreCase)).ToList();
        if (cuts.Count > 0)
            Add(tables, "SECTION CUTS 1 - GENERAL", cuts.Select(c =>
            {
                var x = StructureExtras.Get(m, StructureExtras.CutTable, c.Name);
                string V(string k, string d) => x.TryGetValue(k, out var v) && v.Length > 0 ? v : d;
                var user = V("ResultLoc", "Default").Equals("User", StringComparison.OrdinalIgnoreCase) || V("ResultLoc", "Default").StartsWith("User", StringComparison.OrdinalIgnoreCase);
                return Row(("CutName", c.Name), ("DefinedBy", V("DefinedBy", "Group").StartsWith("Quad", StringComparison.OrdinalIgnoreCase) ? "Quad" : "Group"), ("Group", c.Group), ("ResultType", V("ResultType", "Analysis").StartsWith("Design", StringComparison.OrdinalIgnoreCase) ? "Design" : "Analysis"),
                    ("DefaultLoc", user ? "No" : "Yes"), ("GlobalX", V("LocX", "0")), ("GlobalY", V("LocY", "0")), ("GlobalZ", V("LocZ", "0")),
                    ("AngleA", V("RotAboutZ", "0")), ("AngleB", V("RotAboutY", "0")), ("AngleC", V("RotAboutX", "0")), ("AdvanceAxes", V("AdvanceAxes", "No")), ("NumQuads", Quads(x).Count.ToString(CultureInfo.InvariantCulture)))
                    // SAP2000's design axes and reported side, when the form set them.
                    .Concat(new[] { "DesignType", "DesignAngle", "ElemSide" }.Where(k => x.ContainsKey(k) && (k != "ElemSide" || StructureExtras.CutHasSide(x))).Select(k => (k, x[k]))).ToList();
            }));
        // Advanced local axes: SAP2000's defaults, a row in Section Cuts 2 as 26.3 exports them (S11 SC-ADV, 2026-12-22).
        var cutAxes = cuts.Where(c => StructureExtras.Get(m, StructureExtras.CutTable, c.Name).GetValueOrDefault("AdvanceAxes") is "Yes" or "YES")
            .Select(c => (IReadOnlyList<(string, string)>)[("SectionCut", c.Name), .. StructureExtras.CutAxesDefault.Select(kv => (kv.Key, kv.Value))]).ToList();
        if (cutAxes.Count > 0) Add(tables, "SECTION CUTS 2 - ADVANCED LOCAL AXES", cutAxes);
        // Quadrilateral cutting planes: 4 points each, as Section Cut Data's Quadrilateral Cutting Planes grid has them. SAP2000
        // 26.3 exports them as SectionCut, X, Y, Z, four rows a quadrilateral, and DefinedBy=Quad (P15f CPM-SC13, 2026-12-15).
        var quadRows = cuts.SelectMany(c => Quads(StructureExtras.Get(m, StructureExtras.CutTable, c.Name)).SelectMany(qd => qd.Select(pt =>
            Row(("SectionCut", c.Name), ("X", pt[0]), ("Y", pt[1]), ("Z", pt[2]))))).ToList();
        if (quadRows.Count > 0) Add(tables, "SECTION CUTS 3 - QUADRILATERAL DEFINITIONS", quadRows);

        // Loads.
        var patternTypes = m.LoadPatterns.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => DesignType(g.First().Type), StringComparer.OrdinalIgnoreCase);
        Add(tables, "LOAD PATTERN DEFINITIONS", m.LoadPatterns.Select(p => Row(("LoadPat", p.Name), ("DesignType", DesignType(p.Type)), ("SelfWtMult", N(p.SelfWeight)))));

        var frameLoads = new List<IReadOnlyList<(string, string)>>();
        var framePoints = new List<IReadOnlyList<(string, string)>>();
        var frameTemps = new List<IReadOnlyList<(string, string)>>();
        var frameStrains = new List<IReadOnlyList<(string, string)>>();
        foreach (var load in m.LineLoads)
        {
            if (!frameNames.TryGetValue((load.Object, load.Story), out var frame)) { notes.Add($"A line load on {load.Object} at {load.Story} points at nothing and was left out."); continue; }
            var type = E2kText.Unquote(E2kText.Value(load.Tokens, "TYPE") ?? "");
            var dir = E2kText.Unquote(E2kText.Value(load.Tokens, "DIR") ?? "GRAV");
            double T(string key, double fallback = 0) => E2kText.TryNumber(E2kText.Value(load.Tokens, key), out var v) ? v : fallback;
            switch (type.ToUpperInvariant())
            {
                case "POINTF" or "POINTM":
                {
                    var rel = T("RDIST", 0.5);
                    // A point moment's value is in SAP2000's Moment field, not Force (its Frame Loads - Point table has both:
                    // Model-B dump; 0.4.113 SAP2000 report bug 3, Ehab 2026-12-07).
                    var isMoment = type.Equals("POINTM", StringComparison.OrdinalIgnoreCase);
                    framePoints.Add(Row(("Frame", frame), ("LoadPat", load.Pattern), ("CoordSys", CoordSys(dir)), ("Type", isMoment ? "Moment" : "Force"),
                        ("Dir", Direction(dir)), ("DistType", "RelDist"), ("RelDist", N(rel)), ("AbsDist", N(rel * lengths[frame])), (isMoment ? "Moment" : "Force", N(E2kText.Value(load.Tokens, "MVAL") is null ? T("FVAL") : T("MVAL")))));
                    continue;
                }
                case "TRAPF":
                {
                    double a0 = T("RDSTART", 0), b0 = T("RDEND", 1);
                    frameLoads.Add(Row(("Frame", frame), ("LoadPat", load.Pattern), ("CoordSys", CoordSys(dir)), ("Type", "Force"), ("Dir", Direction(dir)),
                        ("DistType", "RelDist"), ("RelDistA", N(a0)), ("RelDistB", N(b0)), ("AbsDistA", N(a0 * lengths[frame])), ("AbsDistB", N(b0 * lengths[frame])), ("FOverLA", N(T("FSTART"))), ("FOverLB", N(T("FEND")))));
                    continue;
                }
                case "TEMP":
                    frameTemps.Add(Row(("Frame", frame), ("LoadPat", load.Pattern), ("Type", "Temperature"), ("Temp", N(E2kText.Value(load.Tokens, "T") is not null ? T("T") : T("TEMP")))));
                    if (T("TEMPGRAD") != 0) frameTemps.Add(Row(("Frame", frame), ("LoadPat", load.Pattern), ("Type", "Gradient2"), ("TempGrad2", N(T("TEMPGRAD")))));
                    continue;
                case "STRAIN":
                    frameStrains.Add(Row(("Frame", frame), ("LoadPat", load.Pattern), ("Component", "Strain" + E2kText.Unquote(E2kText.Value(load.Tokens, "COMPONENT") ?? "11")), ("Strain", N(T("STRAIN")))));
                    continue;
            }
            if (!type.Equals("UNIFF", StringComparison.OrdinalIgnoreCase) || !E2kText.TryNumber(E2kText.Value(load.Tokens, "FVAL"), out var value))
            { notes.Add($"A {type} line load on {frame} has no plain SAP2000 equal here and was left out."); continue; }
            frameLoads.Add(Row(("Frame", frame), ("LoadPat", load.Pattern), ("CoordSys", CoordSys(dir)), ("Type", "Force"), ("Dir", Direction(dir)),
                ("DistType", "RelDist"), ("RelDistA", "0"), ("RelDistB", "1"), ("AbsDistA", "0"), ("AbsDistB", N(lengths[frame])), ("FOverLA", N(value)), ("FOverLB", N(value))));
        }
        Add(tables, "FRAME LOADS - DISTRIBUTED", frameLoads.Concat(KeptRows("Frame Loads - Distributed")));
        Add(tables, "FRAME LOADS - POINT", framePoints.Concat(KeptRows("Frame Loads - Point")));
        Add(tables, "FRAME LOADS - TEMPERATURE", frameTemps.Concat(KeptRows("Frame Loads - Temperature")));
        Add(tables, "FRAME LOADS - STRAIN", frameStrains.Concat(KeptRows("Frame Loads - Strain")));

        var areaLoads = new List<IReadOnlyList<(string, string)>>();
        var areaTemps = new List<IReadOnlyList<(string, string)>>();
        var areaStrains = new List<IReadOnlyList<(string, string)>>();
        // A shell uniform load set is the plain loads it stands for: SAP2000 has no sets.
        foreach (var load in LoadSets.Expanded(m))
        {
            if (!areaNames.TryGetValue((load.Object, load.Story), out var area)) { notes.Add($"An area load on {load.Object} at {load.Story} points at nothing and was left out."); continue; }
            var type = E2kText.Unquote(E2kText.Value(load.Tokens, "TYPE") ?? "");
            var dir = E2kText.Unquote(E2kText.Value(load.Tokens, "DIR") ?? "GRAV");
            double T(string key) => E2kText.TryNumber(E2kText.Value(load.Tokens, key), out var v) ? v : 0;
            if (type.Equals("TEMP", StringComparison.OrdinalIgnoreCase))
            {
                areaTemps.Add(Row(("Area", area), ("LoadPat", load.Pattern), ("Type", "Temperature"), ("Temp", N(E2kText.Value(load.Tokens, "T") is not null ? T("T") : T("TEMP")))));
                if (T("TEMPGRAD") != 0) areaTemps.Add(Row(("Area", area), ("LoadPat", load.Pattern), ("Type", "Gradient"), ("TempGrad3", N(T("TEMPGRAD")))));
                continue;
            }
            if (type.Equals("STRAIN", StringComparison.OrdinalIgnoreCase))
            {
                areaStrains.Add(Row(("Area", area), ("LoadPat", load.Pattern), ("Component", "Strain" + E2kText.Unquote(E2kText.Value(load.Tokens, "COMPONENT") ?? "11")), ("Strain", N(T("STRAIN")))));
                continue;
            }
            if (!type.Equals("UNIFF", StringComparison.OrdinalIgnoreCase) || !E2kText.TryNumber(E2kText.Value(load.Tokens, "FVAL"), out var value))
            { notes.Add($"A {type} area load on {area} has no plain SAP2000 equal here and was left out."); continue; }
            areaLoads.Add(Row(("Area", area), ("LoadPat", load.Pattern), ("CoordSys", CoordSys(dir)), ("Dir", Direction(dir)), ("UnifLoad", N(value))));
        }
        Add(tables, "AREA LOADS - UNIFORM", areaLoads.Concat(KeptRows("Area Loads - Uniform")));
        Add(tables, "AREA LOADS - TEMPERATURE", areaTemps.Concat(KeptRows("Area Loads - Temperature")));
        Add(tables, "AREA LOADS - STRAIN", areaStrains.Concat(KeptRows("Area Loads - Strain")));
        Add(tables, "JOINT LOADS - FORCE", jointLoads.Concat(KeptRows("Joint Loads - Force")));
        Add(tables, "JOINT LOADS - GROUND DISPLACEMENT", jointDisps.Concat(KeptRows("Joint Loads - Ground Displacement")));

        Functions(m, tables);
        LoadCases(m, tables, notes, patternTypes);
        Combinations(m, tables, notes);
        // Tendon sections (Define > Section Properties > Tendon Sections), as SAP2000 26.3 saves one made by
        // PropTendon.SetProp with option 1 (strand area): pc-captures/sdb-buttons-2/Q12 (2026-12-05). The Engine's own only:
        // the ones the file had are SAP2000's own table rows (SlabDefs.SapTendonTable), written as they were below.
        // One of no material is the blank ETABS model's Tendon1, which SAP2000's forms do not show either: it stopped the save of a new model (2027-01-02).
        // A section the form also keeps as SAP2000's own row is written once, by that row: it holds Model Tendon as Elements, the
        // colour and the modifiers (the form check of 2026-12-23: OK on S4a's TEN1 wrote it twice, and the save refused it).
        var sapTendons = (m.DefinitionTables?.GetValueOrDefault(SlabDefs.SapTendonTable) ?? []).Select(r => r.GetValueOrDefault("TendonSect")).ToHashSet();
        var tendonRows = SlabDefs.OwnTendonSections(m).Where(t => t.Material.Trim().Length > 0 && !sapTendons.Contains(t.Name)).Select(t => Row(("TendonSect", t.Name), ("ModelOpt", "Loads"), ("PreType", "Post Tension"), ("Material", t.Material),
            ("Specify", "Area"), ("Diameter", N(Math.Sqrt(4 * t.StrandArea / Math.PI))), ("Area", N(t.StrandArea)), ("Color", "Gray8Dark"),
            ("AMod", "1"), ("A2Mod", "1"), ("A3Mod", "1"), ("JMod", "1"), ("I2Mod", "1"), ("I3Mod", "1"), ("MMod", "1"), ("WMod", "1"))).ToList();
        if (tendonRows.Count > 0) Add(tables, "TENDON SECTION DEFINITIONS", tendonRows);
        // Bar sizes (Define > Section Properties > Reinforcement Bar Sizes), from the model: before, a size added in the
        // Engine never reached SAP2000 (the audit of 2026-12-04; Ahmed: no modelling gap).
        var barSizes = (m.Passthrough.Find(x => x.Heading == "REBAR DEFINITIONS")?.Lines ?? []).Select(E2kText.Tokenize).Where(t => t.Count >= 2 && t[0] == "REBARDEFINITION").ToList();
        Add(tables, "REBAR SIZES", barSizes.Select(t => Row(("RebarID", E2kText.Unquote(t[1])), ("Area", E2kText.Unquote(E2kText.Value(t, "AREA") ?? "0")), ("Diameter", E2kText.Unquote(E2kText.Value(t, "DIA") ?? "0")))));
        // Every mass source, as SAP2000 saves them (sap-writer x032): the options and the first pattern on a source's
        // first row, each further pattern on a row of its own with only the source, pattern and multiplier.
        var massRows = new List<IReadOnlyList<(string, string)>>();
        foreach (var source in CsiProMax.Lateral.MassSource.All(m).DefaultIfEmpty(CsiProMax.Lateral.MassSource.Of(m)))
        {
            // The mass source keeps its own name; the Modeler's default (ETABS's MsSrc1) is SAP2000's default MSSSRC1.
            var massName = source.Name.Equals("MsSrc1", StringComparison.OrdinalIgnoreCase) ? "MSSSRC1" : source.Name;
            var head = new List<(string, string)> { ("MassSource", massName), ("Elements", YesNo(source.Elements)), ("Masses", YesNo(source.AddedMass)), ("Loads", YesNo(source.Loads.Count > 0)), ("IsDefault", YesNo(source.IsDefault)) };
            if (source.Loads.Count == 0) { massRows.Add(head); continue; }
            for (var i = 0; i < source.Loads.Count; i++)
                massRows.Add([.. i == 0 ? head : [("MassSource", massName)], ("LoadPat", source.Loads[i].Pattern), ("Multiplier", N(source.Loads[i].Factor))]);
        }
        Add(tables, "MASS SOURCE", massRows);


        // The tables of a SAP2000 file the Modeler opened that it has no form for, as the file had them.
        // SAP2000's own hinge definitions, kept as its table rows.
        foreach (var (t, rows) in (m.DefinitionTables ?? []).Where(x => DefineTables.SapHinges.ContainsKey(x.Key) && !DefineTables.IsGridTable(x.Key)).OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            var sapOwnRows = rows.Select(r => (IReadOnlyList<(string, string)>)DefineTables.SapHinges[t].Where(r.ContainsKey).Select(f => (f, r[f])).ToList()).ToList();
            // A frame section's time-dependent rows a model kept from its file as they were (before the Engine held them
            // as its own) stay for the sections the Engine has no row for: one table, one row a section, never two tables.
            if (t.Equals(DefineTables.SapFrameTimeDependent, StringComparison.OrdinalIgnoreCase)
                && m.Kept?.GetValueOrDefault("sap2000|" + t.ToUpperInvariant()) is { Count: > 0 } kept)
            {
                var named = rows.Select(r => r.GetValueOrDefault("SectionName") ?? "").ToHashSet(StringComparer.Ordinal);
                sapOwnRows.InsertRange(0, kept.Where(r => !named.Contains(r.GetValueOrDefault("SectionName") ?? "")).Select(r => (IReadOnlyList<(string, string)>)r.Select(kv => (kv.Key, kv.Value)).ToList()));
            }
            Add(tables, t.ToUpperInvariant(), sapOwnRows);
        }
        // Define > Named Property Sets > Frame Releases: SAP2000's own fields (DefineTables.SapFrameReleaseFields).
        if (m.Target == ProgramOptions.Sap2000 && m.DefinitionTables?.GetValueOrDefault(DefineTables.FrameReleases) is { Count: > 0 } namedReleases)
            Add(tables, DefineTables.FrameReleases.ToUpperInvariant(), namedReleases.Select(r => (IReadOnlyList<(string, string)>)DefineTables.SapFrameReleaseFields.Where(r.ContainsKey).Select(f => (f, r[f])).ToList()).ToList());
        // The preference and analysis option forms (ProgramForms), as SAP2000's own tables.
        foreach (var (t, rows) in (m.DefinitionTables ?? []).Where(x => ProgramForms.HasForm(ProgramOptions.Sap2000, x.Key) && !x.Key.Equals("Active Degrees of Freedom", StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Key, StringComparer.Ordinal))
            Add(tables, t.ToUpperInvariant(), rows.Take(1).Select(r => (IReadOnlyList<(string, string)>)ProgramForms.Fields(ProgramOptions.Sap2000, t).Where(f => r.ContainsKey(f.Key)).Select(f => (f.Key, r[f.Key])).ToList()).Where(r => r.Count > 0));
        // SAP2000's own load tables: every Load Pattern, Load Case and Load Combination field its forms have.
        SapLoadTables.MergeInto(m, tables);
        // The connectivity of objects drawn in the Engine, with their joints named as above; the other rows as the file had them.
        var drawnTables = new List<string>();
        if (drawnJoints.Count > 0)
            foreach (var kind in SapOtherObjects.Kinds)
            {
                var connectivity = SapOtherObjects.Connectivity(kind);
                var rows = SapOtherObjects.Kept(m, connectivity);
                if (!rows.Exists(r => r.Values.Any(SapOtherObjects.IsPlaceholder))) continue;
                Add(tables, connectivity, rows.Select(r => (IReadOnlyList<(string, string)>)r.Select(kv => (kv.Key, kv.Key.StartsWith("Joint", StringComparison.Ordinal) && drawnJoints.TryGetValue(kv.Value, out var real) ? real : kv.Value)).ToList()).ToList());
                drawnTables.Add(connectivity);
            }
        OneTableEach(tables);
        var asFiled = KeptTables.WriteInto(m, "sap2000", tables);
        asFiled.AddRange(drawnTables);

        var at = SavedAt ?? DateTime.Now;
        var header = $"File {fileName} was saved on {at.ToString("M/d/yy", CultureInfo.InvariantCulture)} at {at.ToString("H:mm:ss", CultureInfo.InvariantCulture)} by CSI ProMax";
        return new Result(CsiTableText.Document(header, tables), joints.Count, connect.Count, areaConnect.Count, notes.Distinct().ToList()) { AsFiled = asFiled };
    }

    private static void Materials(StructuralModel m, List<string> tables, List<string> notes, string lengthUnit)
    {
        var general = new List<IReadOnlyList<(string, string)>>();
        var basic = new List<IReadOnlyList<(string, string)>>();
        var steel = new List<IReadOnlyList<(string, string)>>();
        var concrete = new List<IReadOnlyList<(string, string)>>();
        var rebar = new List<IReadOnlyList<(string, string)>>();
        var g = Gravity(lengthUnit);
        var more = new Dictionary<string, List<IReadOnlyList<(string, string)>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var mat in m.Materials)
        {
            // What the material's forms hold beyond the .e2k keywords goes into SAP2000's own material tables.
            var data = ProgramTables.MaterialData(mat);
            Dictionary<string, string>? Of(string table) => data.TryGetValue(table, out var r) && r.Count > 0 ? r[0] : null;
            var type = mat.Type.ToLowerInvariant() switch
            {
                "concrete" => "Concrete", "steel" => "Steel", "rebar" => "Rebar", "tendon" => "Tendon", "aluminum" => "Aluminum", "coldformed" => "ColdFormed", "soil" => "Soil", _ => "Other",
            };
            var uniaxial = type is "Rebar" or "Tendon";
            // Orthotropic, from SAP2000's Material Property Options (forms recount 2026-12-14): its E2 E3, G13 G23, U13 U23
            // and A2 A3 go in Basic Mechanical Properties beside E1, G12, U12 and A1.
            var symWanted = Of("General")?.GetValueOrDefault("SymType") ?? "";
            var orthotropic = !uniaxial && symWanted.Equals("Orthotropic", StringComparison.OrdinalIgnoreCase);
            // Anisotropic: SymType=Anisotropic and every coupling, in the order SAP2000 26.3 saved CPM-ANI (P4, 2026-12-14).
            var anisotropic = !uniaxial && symWanted.Equals("Anisotropic", StringComparison.OrdinalIgnoreCase);
            // SAP2000 26's General table has the Grade (field/table-keys, sap2000-26.3), as ETABS's material has.
            general.Add(ProgramTables.With(Row([("Material", mat.Name), ("Type", type), .. (mat.Get("GRADE") is { Length: > 0 } grade ? new[] { ("Grade", E2kText.Unquote(grade)) } : []), ("SymType", uniaxial ? "Uniaxial" : orthotropic ? "Orthotropic" : anisotropic ? "Anisotropic" : "Isotropic"), ("TempDepend", "No"), ("Color", type == "Concrete" ? "Gray8Dark" : "Blue")]),
                Of("General") is { } gen ? gen.Where(kv => kv.Key is "Color" or "Notes").ToDictionary() : null));
            var weight = mat.Number("WEIGHTPERVOLUME") ?? 0;
            var e = mat.Number("E") ?? 0;
            var u = mat.Number("U") ?? 0.2;
            var a = mat.Number("A") ?? 0;
            var bm = Of("Basic Mechanical Properties");
            string Dir(string f, double fallback) => bm?.GetValueOrDefault(f) is { Length: > 0 } v && double.TryParse(v, System.Globalization.NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? N(x) : N(fallback);
            basic.Add(uniaxial
                ? Row(("Material", mat.Name), ("UnitWeight", N(weight)), ("UnitMass", N(weight / g)), ("E1", N(e)), ("A1", N(a)))
                : anisotropic
                ? Row([("Material", mat.Name), ("UnitWeight", N(weight)), ("UnitMass", N(weight / g)), ("E1", N(e)), ("E2", Dir("E2", e)), ("E3", Dir("E3", e)),
                    ("G12", Dir("G12", e / (2 * (1 + u)))), ("G13", Dir("G13", e / (2 * (1 + u)))), ("G23", Dir("G23", e / (2 * (1 + u)))),
                    ("U12", N(u)), ("U13", Dir("U13", u)), ("U23", Dir("U23", u)),
                    .. new[] { "U14", "U24", "U34", "U15", "U25", "U35", "U45", "U16", "U26", "U36", "U46", "U56" }.Select(k => (k, Dir(k, 0))),
                    ("A1", N(a)), ("A2", Dir("A2", a)), ("A3", Dir("A3", a)), ("A12", Dir("A12", 0)), ("A13", Dir("A13", 0)), ("A23", Dir("A23", 0))])
                : orthotropic
                ? Row(("Material", mat.Name), ("UnitWeight", N(weight)), ("UnitMass", N(weight / g)), ("E1", N(e)), ("E2", Dir("E2", e)), ("E3", Dir("E3", e)),
                    ("G12", Dir("G12", e / (2 * (1 + u)))), ("G13", Dir("G13", e / (2 * (1 + u)))), ("G23", Dir("G23", e / (2 * (1 + u)))),
                    ("U12", N(u)), ("U13", Dir("U13", u)), ("U23", Dir("U23", u)), ("A1", N(a)), ("A2", Dir("A2", a)), ("A3", Dir("A3", a)))
                : Row(("Material", mat.Name), ("UnitWeight", N(weight)), ("UnitMass", N(weight / g)), ("E1", N(e)), ("G12", N(e / (2 * (1 + u)))), ("U12", N(u)), ("A1", N(a))));
            switch (type)
            {
                case "Concrete":
                    concrete.Add(ProgramTables.With(Row(("Material", mat.Name), ("Fc", N(mat.Number("FC") ?? 0)), ("LtWtConc", "No"), ("SSCurveOpt", "Mander"), ("SSHysType", "Takeda"),
                        ("SFc", N(SapConcreteStrainAtFc)), ("SCap", "0.005"), ("FinalSlope", "-0.1"), ("FAngle", "0"), ("DAngle", "0")), SapOnly(Of("Concrete Data"), "IsUserFr", "UserFr")));
                    break;
                case "Steel":
                    var fy = mat.Number("FY") ?? 0; var fu = mat.Number("FU") ?? 0;
                    steel.Add(ProgramTables.With(Row(("Material", mat.Name), ("Fy", N(fy)), ("Fu", N(fu)), ("EffFy", N(mat.Number("FYE") ?? fy)), ("EffFu", N(mat.Number("FUE") ?? fu)),
                        ("SSCurveOpt", "Simple"), ("SSHysType", "Kinematic"), ("SHard", "0.015"), ("SMax", "0.11"), ("SRup", "0.17"), ("FinalSlope", "-0.1")), Of("Steel Data"), ProgramTables.SapField));
                    break;
                case "Rebar":
                    var ry = mat.Number("FY") ?? 0; var ru = mat.Number("FU") ?? 0;
                    rebar.Add(ProgramTables.With(Row(("Material", mat.Name), ("Fy", N(ry)), ("Fu", N(ru)), ("EffFy", N(mat.Number("FYE") ?? ry)), ("EffFu", N(mat.Number("FUE") ?? ru)),
                        ("SSCurveOpt", "Simple"), ("SSHysType", "Kinematic"), ("SHard", "0.01"), ("SCap", "0.09"), ("FinalSlope", "-0.1"), ("UseCTDef", "No")), Of("Rebar Data"), ProgramTables.SapField));
                    break;
                case "Tendon" when !data.ContainsKey("Tendon Data") && (mat.Number("FY") ?? 0) > 0:
                    // A tendon made in the Engine: its strengths, and SAP2000 26.3's own curve for A416Gr270 (they were left out and
                    // SAP2000's defaults took their place, 2026-12-23).
                    if (!more.TryGetValue("MATERIAL PROPERTIES 03F - TENDON DATA", out var tendons)) more["MATERIAL PROPERTIES 03F - TENDON DATA"] = tendons = [];
                    tendons.Add(Row(("Material", mat.Name), ("Fy", N(mat.Number("FY") ?? 0)), ("Fu", N(mat.Number("FU") ?? mat.Number("FY") ?? 0)), ("SSCurveOpt", "270 ksi"), ("SSHysType", "Kinematic"), ("FinalSlope", "-0.1")));
                    break;
                case "Aluminum" or "ColdFormed" when (mat.Number("FY") ?? 0) > 0:
                    // Their strengths, which were left out for a material made in the Engine or given others (2026-12-23). An aluminum made
                    // there takes the alloy and the shear strength over ultimate strength of SAP2000's library 6061-T6 (24 / 38 ksi).
                    var y = mat.Number("FY") ?? 0; var ult = mat.Number("FU") ?? y;
                    var table03 = type == "Aluminum" ? "MATERIAL PROPERTIES 03C - ALUMINUM DATA" : "MATERIAL PROPERTIES 03D - COLD FORMED DATA";
                    var had = Of(type == "Aluminum" ? "Aluminum Data" : "Coldformed Data");
                    // Strengths the material's own table has and the engineer did not change stay to their last digit.
                    string Same(string k, double v) => had?.GetValueOrDefault(k) is { Length: > 0 } t && double.TryParse(t, System.Globalization.NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && Math.Abs(x - v) <= 1e-9 * Math.Abs(v) ? t : N(v);
                    var newYield = had is null || Same("Fty", y) != had.GetValueOrDefault("Fty");
                    if (!more.TryGetValue(table03, out var own03)) more[table03] = own03 = [];
                    own03.Add(type == "Aluminum"
                        ? Row(("Material", mat.Name), ("AlumType", had?.GetValueOrDefault("AlumType") ?? "Wrought"), ("Alloy", had?.GetValueOrDefault("Alloy") ?? "6061-T6"),
                            ("Fcy", newYield ? N(y) : had!.GetValueOrDefault("Fcy") ?? N(y)), ("Fty", Same("Fty", y)), ("Ftu", Same("Ftu", ult)), ("Fsu", had?.GetValueOrDefault("Fsu") ?? N(ult * 24 / 38)), ("SSHysType", had?.GetValueOrDefault("SSHysType") ?? "Kinematic"))
                        : Row(("Material", mat.Name), ("Fy", Same("Fy", y)), ("Fu", Same("Fu", ult)), ("SSHysType", had?.GetValueOrDefault("SSHysType") ?? "Kinematic")));
                    break;
                case "Other":
                    notes.Add($"Material {mat.Name} ({mat.Type}) goes across as a no-design material.");
                    break;
            }
            foreach (var (table, rows) in data)
            {
                if (table is "General" or "Basic Mechanical Properties" or "Steel Data" or "Concrete Data" or "Rebar Data") continue;
                if (type == "Soil" && table.Equals("Other Data", StringComparison.OrdinalIgnoreCase)) continue; // a soil has its own (SapKept puts it under Other in the file)
                if (table.Equals("Aluminum Data", StringComparison.OrdinalIgnoreCase) || table.Equals("Coldformed Data", StringComparison.OrdinalIgnoreCase)) if ((mat.Number("FY") ?? 0) > 0) continue;
                if (ProgramTables.SapMaterialTable(table) is not { } sap) { notes.Add($"Material {mat.Name}: SAP2000 has no table for its {table}; it stays in the .cpm."); continue; }
                if (!more.TryGetValue(sap, out var list)) more[sap] = list = [];
                // A tendon given only its relaxation still has its strengths and curve, as one given no table of its own has (2026-12-30).
                if (type == "Tendon" && table.Equals("Tendon Data", StringComparison.OrdinalIgnoreCase) && (mat.Number("FY") ?? 0) > 0)
                {
                    (string Key, string Value)[] made = [("Fy", N(mat.Number("FY") ?? 0)), ("Fu", N(mat.Number("FU") ?? mat.Number("FY") ?? 0)), ("SSCurveOpt", "270 ksi"), ("SSHysType", "Kinematic"), ("FinalSlope", "-0.1")];
                    list.AddRange(rows.Select(r => (IReadOnlyList<(string, string)>)ProgramTables.With(Row([("Material", mat.Name), .. r.ContainsKey("Fy") ? [] : made.Where(f => !r.ContainsKey(f.Key))]), r, ProgramTables.SapField)));
                    continue;
                }
                list.AddRange(rows.Select(r => (IReadOnlyList<(string, string)>)ProgramTables.With(Row(("Material", mat.Name)), r.ToDictionary(kv => kv.Key, kv => ProgramTables.SapValue(table, kv.Key, kv.Value, toSap: true), StringComparer.Ordinal), ProgramTables.SapField)));
            }
            if (mat.Tables?.GetValueOrDefault(ProgramTables.SapTemperatures) is { Count: > 0 } temperatures) AtTemperatures(mat, temperatures);
        }
        // Material Properties are Temperature Dependent, as SAP2000 26.3 writes it (DB-TD-ST, 2026-12-23): TempDepend=Yes, a
        // row per temperature in table 01T, and the material's row of tables 02 and 03 once per temperature with its Temp.
        // The first temperature has the material's own values.
        void AtTemperatures(Material mat, List<Dictionary<string, string>> rows)
        {
            const string list = "MATERIAL PROPERTIES 01T - MATERIAL TEMPERATURES";
            general[^1] = [.. general[^1].Select(f => f.Item1 == "TempDepend" ? ("TempDepend", "Yes") : f)];
            if (!more.TryGetValue(list, out var listed)) more[list] = listed = [];
            listed.AddRange(rows.Select(r => Row(("Material", mat.Name), ("Temp", r["Temp"]))));
            foreach (var table in new[] { basic, steel, concrete, rebar }.Concat(more.Where(x => x.Key.StartsWith("MATERIAL PROPERTIES 03", StringComparison.Ordinal)).Select(x => x.Value)))
            {
                var at = table.FindIndex(r => r.Count > 0 && r[0] == ("Material", mat.Name));
                if (at < 0) continue;
                var own = table[at];
                table.RemoveAt(at);
                table.InsertRange(at, rows.Select((given, i) =>
                {
                    string Value((string Field, string Value) f)
                    {
                        if (i == 0) return f.Value;
                        double? Of(string k) => double.TryParse(given.GetValueOrDefault(k) ?? own.FirstOrDefault(x => x.Item1 == k).Item2, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : null;
                        var v = given.GetValueOrDefault(f.Field) ?? "";
                        // The mass follows the weight, and an isotropic material's shear modulus E and U.
                        if (f.Field == "UnitMass" && Of("UnitWeight") is { } w) return v.Length > 0 && Of("UnitMass") is { } mass && Math.Abs(mass - w / g) <= 1e-6 * Math.Abs(mass) ? v : N(w / g);
                        if (v.Length > 0 && (f.Field != "G12" || own.Any(x => x.Item1 == "G13"))) return v;
                        if (f.Field == "G12" && Of("E1") is { } e && Of("U12") is { } u) return N(e / (2 * (1 + u)));
                        return f.Value;
                    }
                    return (IReadOnlyList<(string, string)>)[own[0], ("Temp", given["Temp"]), .. own.Skip(1).Select(f => (f.Item1, Value(f)))];
                }));
            }
        }
        Add(tables, "MATERIAL PROPERTIES 01 - GENERAL", general);
        Add(tables, "MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES", basic);
        Add(tables, "MATERIAL PROPERTIES 03A - STEEL DATA", steel);
        Add(tables, "MATERIAL PROPERTIES 03B - CONCRETE DATA", concrete);
        Add(tables, "MATERIAL PROPERTIES 03E - REBAR DATA", rebar);
        foreach (var (name, rows) in more.OrderBy(x => x.Key, StringComparer.Ordinal)) Add(tables, name, rows);
    }

    /// <summary>The fields of an ETABS table row SAP2000's table has too (SAP2000 has no user modulus of rupture).</summary>
    private static Dictionary<string, string>? SapOnly(Dictionary<string, string>? row, params string[] leave) =>
        row?.Where(kv => !leave.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);

    /// <summary>Writes the frame sections SAP2000 can take as they are, and gives each one's SAP2000 shape name.</summary>
    private static Dictionary<string, string> FrameSections(StructuralModel m, List<string> tables, List<string> notes)
    {
        var shapes = new Dictionary<string, string>(StringComparer.Ordinal);
        var rows = new List<IReadOnlyList<(string, string)>>();
        foreach (var s in m.FrameSections)
        {
            var shape = s.Shape.ToLowerInvariant();
            double d = s.Number("D") ?? 0, b = s.Number("B") ?? 0, tf = s.Number("TF") ?? 0, tw = s.Number("TW") ?? 0;
            double bb = s.Number("BBOTTOM") ?? b, tfb = s.Number("TFBOTTOM") ?? tf;
            Props? p;
            string name;
            if (shape.Contains("rectangular") && d > 0 && b > 0) { name = "Rectangular"; p = Rectangle(d, b); }
            else if ((shape.Contains("circle") || shape.Contains("rod")) && d > 0) { name = "Circle"; p = Circle(d); }
            else if (shape.Contains("i/wide flange") && d > 0 && b > 0 && tf > 0 && tw > 0) { name = "I/Wide Flange"; p = ISection(d, b, tf, tw, bb, tfb); }
            else if ((shape.Contains("tube") || shape.Contains("box")) && d > 0 && b > 0 && tf > 0 && tw > 0) { name = "Box/Tube"; p = Tube(d, b, tf, tw); }
            else if (shape.Contains("pipe") && d > 0 && tw > 0) { name = "Pipe"; p = Pipe(d, tw); }
            // SAP2000 26 has no concrete tee or L in this table ("Error reading section shape; record skipped" for
            // Shape="Concrete Tee", 0.4.54 field run): they go across as its General shape, with their own properties.
            else if (OpenName(shape) is { } open && OpenShape(open, d, b, tf, tw, s.Number("DIS") ?? 0) is { } parts) { name = open is "Concrete Tee" or "Concrete L" ? "General" : open; p = Composite(parts); }
            // A General section with its own properties, as its form gives them (a section of the file changed to General was left out and so
            // deleted, single changes test 2026-12-23).
            else if (shape == "general" && !DefineTables.HasRow(m, DefineTables.SapFrameGeneral, s.Name) && FrameTableShapes.Rows(s).FirstOrDefault() is { } own && double.TryParse(own.GetValueOrDefault("Area"), NumberStyles.Float, CultureInfo.InvariantCulture, out var ownArea) && ownArea > 0)
            {
                double Of(string k) => double.TryParse(own.GetValueOrDefault(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
                var gm = PropertyDefs.Modifiers(s.Lines, PropertyDefs.FrameModifiers);
                shapes[s.Name] = "General";
                rows.Add(Row([("SectionName", s.Name), ("Material", s.Material), ("Shape", "General"), .. new[] { ("t3", "t3"), ("t2", "t2"), ("Area", "Area"), ("TorsConst", "J"), ("I33", "I33"), ("I22", "I22"), ("I23", "I23"), ("AS2", "As2"), ("AS3", "As3"),
                    ("S33Top", "S33Pos"), ("S33Bot", "S33Neg"), ("S22Left", "S22Pos"), ("S22Right", "S22Neg"), ("Z33", "Z33"), ("Z22", "Z22") }.Select(f => (f.Item1, N(Of(f.Item2)))),
                    ("R33", N(Of("R33") > 0 ? Of("R33") : Math.Sqrt(Of("I33") / ownArea))), ("R22", N(Of("R22") > 0 ? Of("R22") : Math.Sqrt(Of("I22") / ownArea))), ("Color", own.GetValueOrDefault("Color") is { Length: > 0 } c ? c : "Yellow"), ("Notes", own.GetValueOrDefault("Notes") ?? ""),
                    .. new[] { "AMod", "A2Mod", "A3Mod", "JMod", "I2Mod", "I3Mod", "MMod", "WMod" }.Select(k => (k, N(gm[k.ToUpperInvariant()])))]));
                continue;
            }
            else
            {
                if (m.LineAssigns.Exists(x => x.Section == s.Name) && !DefineTables.HasRow(m, DefineTables.SapFrameGeneral, s.Name))
                    notes.Add($"Frame section {s.Name} ({s.Shape}) has no plain SAP2000 shape here and was left out: define it in SAP2000 (Define > Section Properties > Frame Sections).");
                continue;
            }
            var fm = PropertyDefs.Modifiers(s.Lines, PropertyDefs.FrameModifiers);
            var open2 = name is "Channel" or "Tee" or "Angle" or "Concrete Tee" or "Concrete L" or "Double Angle" or "Double Channel";
            var pv = p.Value;
            var concrete = m.Materials.Find(x => x.Name == s.Material)?.IsConcrete ?? false;
            var isBeam = m.Passthrough.Find(r => r.Heading == "CONCRETE SECTIONS")?.Lines.Any(l => l.Contains(E2kText.Quote(s.Name)) && l.Contains("\"Beam\"")) ?? false;
            shapes[s.Name] = name;
            rows.Add(Row(("SectionName", s.Name), ("Material", s.Material), ("Shape", name), ("t3", N(d)), ("t2", N(name == "Circle" || name == "Pipe" ? 0 : b)),
                ("tf", N(name is "I/Wide Flange" or "Box/Tube" or "Pipe" || open2 ? (name == "Pipe" ? tw : tf) : 0)), ("tw", N(name is "I/Wide Flange" or "Box/Tube" or "Pipe" || open2 ? tw : 0)),
                ("dis", N(name is "Double Angle" or "Double Channel" ? s.Number("DIS") ?? 0 : 0)),
                ("t2b", N(name == "I/Wide Flange" ? bb : 0)), ("tfb", N(name == "I/Wide Flange" ? tfb : 0)),
                ("Area", N(p.Value.A)), ("TorsConst", N(p.Value.J)), ("I33", N(p.Value.I33)), ("I22", N(p.Value.I22)), ("I23", N(pv.I23)),
                ("AS2", N(p.Value.As2)), ("AS3", N(p.Value.As3)), ("S33Top", N(pv.S33Top > 0 ? pv.S33Top : pv.S33)), ("S33Bot", N(pv.S33Bot > 0 ? pv.S33Bot : pv.S33)), ("S22Left", N(pv.S22Left > 0 ? pv.S22Left : pv.S22)), ("S22Right", N(pv.S22Right > 0 ? pv.S22Right : pv.S22)), ("Z33", N(p.Value.Z33)), ("Z22", N(p.Value.Z22)),
                ("R33", N(Math.Sqrt(p.Value.I33 / p.Value.A))), ("R22", N(Math.Sqrt(p.Value.I22 / p.Value.A))),
                ("ConcCol", YesNo(concrete && !isBeam)), ("ConcBeam", YesNo(concrete && isBeam)), ("Color", PropertyDefs.FrameExtras(s).GetValueOrDefault("Color") ?? "Yellow"),
                ("Notes", PropertyDefs.FrameExtras(s).GetValueOrDefault("Notes") ?? ""), ("FilletRadius", PropertyDefs.FrameExtras(s).GetValueOrDefault("FilletRad") ?? "0"),
                ("AMod", N(fm["AMOD"])), ("A2Mod", N(fm["A2MOD"])), ("A3Mod", N(fm["A3MOD"])), ("JMod", N(fm["JMOD"])), ("I2Mod", N(fm["I2MOD"])), ("I3Mod", N(fm["I3MOD"])), ("MMod", N(fm["MMOD"])), ("WMod", N(fm["WMOD"]))));
            // A channel's Include Shear Center Offset in Analysis (its form's tick box): ticked unless the form unticked it,
            // as SAP2000 starts a new channel (pictured Frame Sections Steel Channel; P5 CPM-C2 Yes, CPM-C4 No).
            // SAP2000's own table gives the width of one of two beside the width over all.
            if (name is "Double Angle" or "Double Channel") rows[^1] = [.. rows[^1], (name == "Double Angle" ? "SngAngWid" : "SngChnWid", N((b - (s.Number("DIS") ?? 0)) / 2))];
            if (name == "Channel") rows[^1] = [.. rows[^1], ("IncludeSCAn", PropertyDefs.FrameExtras(s).GetValueOrDefault("IncludeSCAn") is "No" ? "No" : "Yes")];
        }
        SapRows(m, DefineTables.SapFrameGeneral, "SectionName", rows, (n, r) => shapes[n] = r.GetValueOrDefault("Shape") ?? "General");
        Add(tables, "FRAME SECTION PROPERTIES 01 - GENERAL", rows);
        foreach (var (table, drawn) in SapDrawnTables.Rows(m, notes)) Add(tables, table, drawn);

        // Link properties: their type and each direction's effective (linear) stiffness and damping.
        var links = PropertyDefs.Links(m);
        static string LinkType(string t) => t switch
        {
            "PLASTIC (WEN)" => "Plastic (Wen)", "MULTILINEAR ELASTIC" => "MultiLinear Elastic", "MULTILINEAR PLASTIC" => "MultiLinear Plastic",
            _ => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(t.ToLowerInvariant()),
        };
        // A link SAP2000's own rows hold (Link/Support Property Data in SAP2000's words) goes back as those rows.
        var sapLinks = (m.DefinitionTables?.GetValueOrDefault(DefineTables.SapLinkGeneral) ?? []).Select(r => r.GetValueOrDefault("Link") ?? "").Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);
        var linkRows = links.Where(l => !sapLinks.Contains(l.Name)).Select(l => Row(("Link", l.Name), ("LinkType", LinkType(l.Type)), ("Mass", "0"), ("Weight", "0"),
            ("RotInert1", "0"), ("RotInert2", "0"), ("RotInert3", "0"), ("DefLength", "1"), ("DefArea", "1"), ("PDM2I", "0"), ("PDM2J", "0"), ("PDM3I", "0"), ("PDM3J", "0"))).ToList();
        SapRows(m, DefineTables.SapLinkGeneral, "Link", linkRows);
        Add(tables, "LINK PROPERTY DEFINITIONS 01 - GENERAL", linkRows);
        // "02 - Linear" takes only linear links (SAP2000 26 skipped a rubber isolator's rows there, 0.4.39): the other
        // types' stiffness goes in their own table, not known yet, so it is said in a note.
        // A rubber isolator's effective stiffness and damping go in its own table, "07 - Rubber Isolator", with NonLinear=No,
        // as SAP2000 26.3 saved CPM-SLRUB's U1 (P1, pc-captures/tonight 2026-12-14); DJ on U2 and U3 as the .SDB reader gives it.
        var rubberRows = links.Where(l => LinkType(l.Type) == "Rubber Isolator" && !sapLinks.Contains(l.Name)).SelectMany(l => l.Dofs.Select(d =>
        {
            var r = new List<(string, string)> { ("Link", l.Name), ("DOF", d.Key), ("Fixed", "No"), ("NonLinear", "No"), (d.Key[0] == 'U' ? "TransKE" : "RotKE", N(d.Value.Stiff)), (d.Key[0] == 'U' ? "TransCE" : "RotCE", N(d.Value.Damp)) };
            if (d.Key is "U2" or "U3") r.Add(("DJ", "0"));
            return (IReadOnlyList<(string, string)>)r;
        })).ToList();
        if (rubberRows.Count > 0) Add(tables, "LINK PROPERTY DEFINITIONS 07 - RUBBER ISOLATOR", rubberRows);
        foreach (var l in links.Where(l => LinkType(l.Type) is not ("Linear" or "Rubber Isolator") && l.Dofs.Count > 0 && !sapLinks.Contains(l.Name)))
            notes.Add($"Link property {l.Name} ({LinkType(l.Type)}) goes across with its type only: set its stiffness and damping in SAP2000 (Define > Section Properties > Link/Support Properties).");
        var linearRows = links.Where(l => LinkType(l.Type) == "Linear" && !sapLinks.Contains(l.Name)).SelectMany(l => l.Dofs.Select(d => Row(("Link", l.Name), ("DOF", d.Key), ("Fixed", "No"),
            (d.Key[0] == 'U' ? "TransKE" : "RotKE", N(d.Value.Stiff)), (d.Key[0] == 'U' ? "TransCE" : "RotCE", N(d.Value.Damp))))).ToList();
        foreach (var r in m.DefinitionTables?.GetValueOrDefault(DefineTables.SapLinkLinear) ?? [])
            if (sapLinks.Contains(r.GetValueOrDefault("Link") ?? "")) linearRows.Add(DefineTables.SapHinges[DefineTables.SapLinkLinear].Where(r.ContainsKey).Select(f => (f, r[f])).ToList());
        Add(tables, "LINK PROPERTY DEFINITIONS 02 - LINEAR", linearRows);
        return shapes;
    }

    /// <summary>SAP2000's name for an open shape of the model's.</summary>
    private static string? OpenName(string shape) => shape switch
    {
        "steel channel" => "Channel", "steel tee" => "Tee", "steel angle" => "Angle", "steel double angle" => "Double Angle", "steel double channel" => "Double Channel",
        "concrete tee" => "Concrete Tee", "concrete l" => "Concrete L", _ => null,
    };

    private static HashSet<string> AreaSections(StructuralModel m, List<string> tables, List<string> notes)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var rows = new List<IReadOnlyList<(string, string)>>();
        var layers = new List<IReadOnlyList<(string, string)>>();
        foreach (var s in m.ShellSections)
        {
            if (s.Thickness is not { } t || t <= 0 || s.Material.Length == 0)
            {
                if (m.AreaAssigns.Exists(x => x.Section == s.Name) && !DefineTables.HasRow(m, DefineTables.SapAreaSections, s.Name))
                    notes.Add($"Slab or wall section {s.Name} has no plain SAP2000 equal here (a deck, say) and was left out.");
                continue;
            }
            // A layered section's layers, kept as ETABS's table rows, go into SAP2000's layer table, and the section is
            // SAP2000's layered shell.
            var layerRows = (m.DefinitionTables?.GetValueOrDefault(s.IsWall ? "Wall Property Definitions - Layers" : "Slab Property Definitions - Layers") ?? []).Where(r => r.GetValueOrDefault("Name") == s.Name).ToList();
            var modelling = layerRows.Count > 0 ? "Shell-Layered" /* SAP2000 26.3's own word (S09, 2026-12-22) */ : (s.Get("MODELINGTYPE") ?? "ShellThin").ToLowerInvariant() switch
            {
                "membrane" => "Membrane", "shellthick" => "Shell-Thick", "layered" => "Shell-Thin", _ => "Shell-Thin",
            };
            foreach (var r in layerRows)
                layers.Add(Row(("Section", s.Name), ("LayerName", r.GetValueOrDefault("LayerName", "")), ("Distance", r.GetValueOrDefault("Distance", "0")), ("Thickness", r.GetValueOrDefault("Thickness", "0")),
                    ("Type", r.GetValueOrDefault("ModelType", "Shell")), ("NumIntPts", r.GetValueOrDefault("NumIntPts", "2")), ("Material", r.GetValueOrDefault("Material", s.Material)), ("MatAngle", r.GetValueOrDefault("MatAng", "0")),
                    ("MatBehave", r.GetValueOrDefault("Behavior", "Directional")), ("S11Opt", r.GetValueOrDefault("S11", "Nonlinear")), ("S22Opt", r.GetValueOrDefault("S22", "Nonlinear")), ("S12Opt", r.GetValueOrDefault("S12", "Linear"))));
            names.Add(s.Name);
            var sm = PropertyDefs.Modifiers(s.Lines, PropertyDefs.ShellModifiers);
            var sx = PropertyDefs.ShellExtras(s);
            rows.Add(Row(("Section", s.Name), ("Material", s.Material), ("MatAngle", sx.GetValueOrDefault("MatAngle") ?? "0"), ("AreaType", "Shell"), ("Type", modelling), ("DrillDOF", "Yes"),
                ("Thickness", N(t)), ("BendThick", sx.GetValueOrDefault("BendThick") ?? N(t)), ("Color", sx.GetValueOrDefault("Color") ?? (s.IsWall ? "Red" : "Cyan")), ("Notes", sx.GetValueOrDefault("Notes") ?? ""),
                ("F11Mod", N(sm["F11MOD"])), ("F22Mod", N(sm["F22MOD"])), ("F12Mod", N(sm["F12MOD"])), ("M11Mod", N(sm["M11MOD"])), ("M22Mod", N(sm["M22MOD"])), ("M12Mod", N(sm["M12MOD"])), ("V13Mod", N(sm["V13MOD"])), ("V23Mod", N(sm["V23MOD"])), ("MMod", N(sm["MMOD"])), ("WMod", N(sm["WMOD"]))));
        }
        SapRows(m, DefineTables.SapAreaSections, "Section", rows, (n, _) => names.Add(n));
        Add(tables, "AREA SECTION PROPERTIES", rows);
        Add(tables, "AREA SECTION PROPERTY LAYERS", layers);
        return names;
    }

    private static void LoadCases(StructuralModel m, List<string> tables, List<string> notes, Dictionary<string, string> patternTypes)
    {
        var defs = new List<IReadOnlyList<(string, string)>>();
        var statics = new List<IReadOnlyList<(string, string)>>();
        var modal = new List<IReadOnlyList<(string, string)>>();
        var more = new Dictionary<string, List<IReadOnlyList<(string, string)>>>();
        foreach (var c in m.LoadCases)
        {
            var type = Get(c.Lines, "TYPE") ?? "";
            if (type.Equals("Linear Static", StringComparison.OrdinalIgnoreCase))
            {
                var loads = c.Lines.Where(l => l.Count >= 2 && l[0] == "LOADPAT").ToList();
                var first = loads.Count > 0 ? E2kText.Unquote(loads[0][1]) : "";
                defs.Add(Row(("Case", c.Name), ("Type", "LinStatic"), ("InitialCond", "Zero"), ("DesignType", patternTypes.GetValueOrDefault(first, "Other")), ("RunCase", "Yes")));
                foreach (var l in loads)
                    statics.Add(Row(("Case", c.Name), ("LoadType", "Load pattern"), ("LoadName", E2kText.Unquote(l[1])), ("LoadSF", E2kText.Unquote(E2kText.Value(l, "SF") ?? "1"))));
            }
            else if (type.StartsWith("Modal", StringComparison.OrdinalIgnoreCase))
            {
                defs.Add(Row(("Case", c.Name), ("Type", "LinModal"), ("InitialCond", "Zero"), ("DesignType", "Other"), ("RunCase", "Yes")));
                modal.Add(Row(("Case", c.Name), ("ModeType", type.Contains("Ritz", StringComparison.OrdinalIgnoreCase) ? "Ritz" : "Eigen"),
                    ("MaxNumModes", Get(c.Lines, "MAXMODES") ?? "12"), ("MinNumModes", Get(c.Lines, "MINMODES") ?? "1"),
                    ("EigenShift", "0"), ("EigenCutoff", "0"), ("EigenTol", "1E-09"), ("AutoShift", "Yes")));
            }
            else if (Other(m, c, type, defs, statics, more, patternTypes)) { }
            else notes.Add($"Load case {c.Name} ({type}) has no plain SAP2000 equal here and was left out: define it in SAP2000 (Define > Load Cases).");
        }
        // Moving load cases (SAP2000 Define > Load Cases > Moving Load): each assignment moves a vehicle class over lanes.
        var moving = new List<IReadOnlyList<(string, string)>>();
        var movingLanes = new List<IReadOnlyList<(string, string)>>();
        // A lane whose frames are all deleted is gone, and a case that moved over it keeps the rest: SAP2000's own new model from a file keeps a moving case of no
        // lanes, one loaded at most (13-new, 2026-12-31; deleting a lane's frame, full test of 0.5.3, 2027-01-02).
        var frames = (m.Extras?.Lanes.Count > 0 ? m.LineAssigns.Select(f => f.Label + "@" + f.Story) : []).ToHashSet(StringComparer.Ordinal);
        var gone = (m.Extras?.Lanes ?? []).Where(l => l.Frames.Count > 0 && !l.Frames.Exists(frames.Contains)).Select(l => l.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var c in m.Extras?.MovingCases ?? [])
        {
            defs.Add(Row(("Case", c.Name), ("Type", "LinMoving"), ("InitialCond", "Zero"), ("DesignType", "Vehicle Live"), ("RunCase", "Yes")));
            for (var i = 0; i < c.Assignments.Count; i++)
            {
                var a = c.Assignments[i];
                if (a.Lanes.Exists(gone.Contains))
                {
                    var left = a.Lanes.Where(l => !gone.Contains(l)).ToList();
                    a = new MovingAssign { Class = a.Class, Lanes = left, Scale = a.Scale, MinLoaded = Math.Min(a.MinLoaded, left.Count), MaxLoaded = Math.Max(1, Math.Min(a.MaxLoaded == 0 ? a.Lanes.Count : a.MaxLoaded, left.Count)) };
                }
                // One row per assignment with its number of lanes (SAP2000 26 has no Lane field here, 0.4.40); the lanes
                // themselves are listed in the case's lanes table.
                moving.Add(Row(("Case", c.Name), ("AssignNum", (i + 1).ToString(CultureInfo.InvariantCulture)), ("VehClass", a.Class), ("ScaleFactor", N(a.Scale)),
                    ("MinLoaded", a.MinLoaded.ToString(CultureInfo.InvariantCulture)), ("MaxLoaded", (a.MaxLoaded == 0 ? a.Lanes.Count : a.MaxLoaded).ToString(CultureInfo.InvariantCulture)), ("NumLanes", a.Lanes.Count.ToString(CultureInfo.InvariantCulture))));
                // An assignment whose last lane went keeps a row without one, as SAP2000's does (13-new).
                if (a.Lanes.Count == 0 && c.Assignments[i].Lanes.Count > 0) movingLanes.Add(Row(("Case", c.Name), ("AssignNum", (i + 1).ToString(CultureInfo.InvariantCulture))));
                foreach (var lane in a.Lanes)
                    movingLanes.Add(Row(("Case", c.Name), ("AssignNum", (i + 1).ToString(CultureInfo.InvariantCulture)), ("Lane", lane)));
            }
        }
        // Analyze > Set Load Cases to Run: a case set not to run goes in with RunCase=No.
        var notRun = RunCases.NotRun(m);
        defs = defs.Select(r => notRun.Contains(r.FirstOrDefault(p => p.Item1 == "Case").Item2 ?? "")
            ? (IReadOnlyList<(string, string)>)r.Select(p => p.Item1 == "RunCase" ? ("RunCase", "No") : p).ToList() : r).ToList();
        Add(tables, "LOAD CASE DEFINITIONS", defs);
        Add(tables, "CASE - MOVING LOAD 1 - LANE ASSIGNMENTS", moving);
        Add(tables, "CASE - MOVING LOAD 2 - LANES LOADED", movingLanes);
        Add(tables, "CASE - STATIC 1 - LOAD ASSIGNMENTS", statics);
        Add(tables, "CASE - MODAL 1 - GENERAL", modal);
        foreach (var (table, rows) in more) Add(tables, table, rows);
    }

    /// <summary>The functions as SAP2000's user function tables.</summary>
    private static void Functions(StructuralModel m, List<string> tables)
    {
        // A function made in SAP2000's own forms (a code spectrum, a sine, From File, a power spectral density ...) goes in
        // its own table with every parameter, as SAP2000 exports it (SapFunctions); the others as user functions.
        var fs = AnalysisDefs.ListFunctions(m).Where(f => SapFunctions.Find(m, f.Name) is null).ToList();
        var own = (m.DefinitionTables ?? []).Where(t => SapFunctions.IsTable(t.Key) && t.Value.Count > 0).ToDictionary(t => SapFunctions.Table(t.Key)!, t => t.Value, StringComparer.OrdinalIgnoreCase);
        IEnumerable<IReadOnlyList<(string, string)>> Own(string table) => own.TryGetValue(table, out var rows)
            ? rows.Select(r => (IReadOnlyList<(string, string)>)SapFunctions.Tables[table].Where(r.ContainsKey).Select(f => (f, r[f])).ToList()) : [];
        Add(tables, "FUNCTION - RESPONSE SPECTRUM - USER", Own("Function - Response Spectrum - User").Concat(fs.Where(f => f.Kind == "spectrum").SelectMany(f => f.Points.Select(p => Row(("Name", f.Name), ("Period", N(p.X)), ("Accel", N(p.Y)), ("FuncDamp", N(f.Damping)))))));
        Add(tables, "FUNCTION - TIME HISTORY - USER", Own("Function - Time History - User").Concat(fs.Where(f => f.Kind == "history").SelectMany(f => f.Points.Select(p => Row(("Name", f.Name), ("Time", N(p.X)), ("Value", N(p.Y)))))));
        // ETABS's own power spectral density and steady state functions (FUNCTYPE in the .e2k) as SAP2000's user ones.
        Add(tables, "FUNCTION - POWER SPECTRAL DENSITY - USER", Own("Function - Power Spectral Density - User").Concat(fs.Where(f => f.Kind == "powerspecdensity").SelectMany(f => f.Points.Select(p => Row(("Name", f.Name), ("Frequency", N(p.X)), ("Value", N(p.Y)))))));
        Add(tables, "FUNCTION - STEADY STATE - USER", Own("Function - Steady State - User").Concat(fs.Where(f => f.Kind == "steadystate").SelectMany(f => f.Points.Select(p => Row(("Name", f.Name), ("Frequency", N(p.X)), ("Value", N(p.Y)))))));
        foreach (var t in own.Keys.Where(k => !k.EndsWith(" - User", StringComparison.OrdinalIgnoreCase)).OrderBy(k => k, StringComparer.Ordinal))
            Add(tables, t.ToUpperInvariant(), Own(t));
    }

    /// <summary>The case types beyond linear static and modal: nonlinear static, response spectrum, histories, buckling.</summary>
    private static bool Other(StructuralModel m, LoadCase c, string type, List<IReadOnlyList<(string, string)>> defs, List<IReadOnlyList<(string, string)>> statics,
        Dictionary<string, List<IReadOnlyList<(string, string)>>> more, Dictionary<string, string> patternTypes)
    {
        var d = AnalysisDefs.ReadCase(c);
        void To(string table, IReadOnlyList<(string, string)> row) { if (!more.TryGetValue(table, out var list)) more[table] = list = []; list.Add(row); }
        string Dir(string u) => u switch { "U1" => "U1", "U2" => "U2", _ => "U3" };
        var initial = d.InitialCase is { } i ? i : "Zero";
        switch (type)
        {
            case "Nonlinear Static":
                defs.Add(Row(("Case", c.Name), ("Type", "NonStatic"), ("InitialCond", initial), ("DesignType", patternTypes.GetValueOrDefault(d.Loads.FirstOrDefault()?.Name ?? "", "Other")), ("RunCase", "Yes")));
                foreach (var l in d.Loads) statics.Add(Row(("Case", c.Name), ("LoadType", "Load pattern"), ("LoadName", l.Name), ("LoadSF", N(l.Factor))));
                To("CASE - STATIC 4 - NONLINEAR PARAMETERS", Row(("Case", c.Name), ("GeoNonLin", d.Geometric switch { "P-Delta" => "P-Delta", "None" => "None", _ => "Large Displ" }))); // SAP2000 26.3's own word (P15f CPM-NLG2 export)
                return true;
            case "Response Spectrum":
                // SAP2000 26 keeps a case's modal case in "Load Case Definitions", not in the case's own table (0.4.40).
                defs.Add(Row(("Case", c.Name), ("Type", "LinRespSpec"), ("InitialCond", "Zero"), ("ModalCase", d.ModalCase), ("DesignType", "Quake"), ("RunCase", "Yes")));
                To("CASE - RESPONSE SPECTRUM 1 - GENERAL", Row(("Case", c.Name), ("ModalCombo", d.ModalCombo == "NRC 10 Percent" ? "10 Percent" : d.ModalCombo), ("DirCombo", d.DirCombo), ("DampingType", "Constant"), ("ConstDamp", N(d.Damping)), ("EccenRatio", N(d.Eccentricity))));
                foreach (var l in d.Loads)
                    To("CASE - RESPONSE SPECTRUM 2 - LOAD ASSIGNMENTS", l.Kind == "pattern" ? Row(("Case", c.Name), ("LoadName", l.Name), ("Function", l.Function ?? ""), ("Angle", "0"), ("LoadSF", N(l.Factor))) : Row(("Case", c.Name), ("LoadType", "Acceleration"), ("LoadName", Dir(l.Name)), ("CoordSys", "GLOBAL"), ("Angle", N(l.Angle)), ("TransAccSF", N(l.Factor)), ("Function", l.Function ?? "")));
                return true;
            case "Linear Modal History" or "Nonlinear Modal History (FNA)" or "Linear Direct History" or "Nonlinear Direct History":
            {
                var modalHist = type.Contains("Modal");
                var sapType = type switch { "Linear Modal History" => "LinModHist", "Nonlinear Modal History (FNA)" => "NonModHist", "Linear Direct History" => "LinDirHist", _ => "NonDirHist" };
                var prefix = modalHist ? "CASE - MODAL HISTORY" : "CASE - DIRECT HISTORY";
                // The program's design type: the first load pattern's (S06, 2026-12-22), Quake for a ground acceleration.
                var design = d.Loads.FirstOrDefault() is { Kind: not "accel" } p1 ? patternTypes.GetValueOrDefault(p1.Name, "Other") : "Quake";
                defs.Add(modalHist
                    ? Row(("Case", c.Name), ("Type", sapType), ("InitialCond", initial), ("ModalCase", d.ModalCase), ("DesignType", design), ("RunCase", "Yes"))
                    : Row(("Case", c.Name), ("Type", sapType), ("InitialCond", initial), ("DesignType", design), ("RunCase", "Yes")));
                To(prefix + " 1 - GENERAL", modalHist
                    ? Row(("Case", c.Name), ("HistoryType", "Transient"), ("OutSteps", d.Steps.ToString(CultureInfo.InvariantCulture)), ("StepSize", N(d.StepSize)), ("DampingType", "Constant"), ("ConstDamp", N(d.Damping)))
                    : Row(("Case", c.Name), ("OutSteps", d.Steps.ToString(CultureInfo.InvariantCulture)), ("StepSize", N(d.StepSize))));
                // A history's acceleration is "Accel U1" with TransAccSF in SAP2000 26.3's own export (P16a CPM-THL, V1 ACC-LMH).
                foreach (var l in d.Loads)
                    To(prefix + " 2 - LOAD ASSIGNMENTS", l.Kind == "accel"
                        ? Row(("Case", c.Name), ("LoadType", "Accel"), ("LoadName", "Accel " + Dir(l.Name)), ("Function", l.Function ?? ""), ("TransAccSF", N(l.Factor)), ("TimeFactor", "1"), ("ArrivalTime", N(l.Arrival)), ("CoordSys", "GLOBAL"), ("Angle", N(l.Angle)))
                        : Row(("Case", c.Name), ("LoadType", "Load pattern"), ("LoadName", l.Name), ("Function", l.Function ?? ""), ("LoadSF", N(l.Factor)), ("TimeFactor", "1"), ("ArrivalTime", N(l.Arrival))));
                return true;
            }
            case "Hyperstatic":
            {
                // SAP2000 26.3's own export of a hyperstatic case (P17a CPM-HYP): its base case in "Load Case Definitions"
                // and no table of its own. SAP2000's case has no scale factor, so one other than 1 goes in as Scale for the
                // save to refuse by name.
                var baseCase = Get(c.Lines, "HYPERSTATICCASE") ?? "";
                var sf = Get(c.Lines, "HYPERSTATICSF") is { } f && double.TryParse(f, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 1;
                defs.Add(sf == 1
                    ? Row(("Case", c.Name), ("Type", "Hyperstatic"), ("InitialCond", "Zero"), ("BaseCase", baseCase), ("DesignType", "Other"), ("RunCase", "Yes"))
                    : Row(("Case", c.Name), ("Type", "Hyperstatic"), ("InitialCond", "Zero"), ("BaseCase", baseCase), ("Scale", N(sf)), ("DesignType", "Other"), ("RunCase", "Yes")));
                return true;
            }
            case "Buckling":
                defs.Add(Row(("Case", c.Name), ("Type", "LinBuckling"), ("InitialCond", initial), ("DesignType", patternTypes.GetValueOrDefault(d.Loads.FirstOrDefault()?.Name ?? "", "Other")), ("RunCase", "Yes")));
                To("CASE - BUCKLING 1 - GENERAL", Row(("Case", c.Name), ("NumBuckMode", d.MaxModes.ToString(CultureInfo.InvariantCulture)), ("EigenTol", "1E-09")));
                foreach (var l in d.Loads) To("CASE - BUCKLING 2 - LOAD ASSIGNMENTS", Row(("Case", c.Name), ("LoadType", "Load pattern"), ("LoadName", l.Name), ("LoadSF", N(l.Factor))));
                return true;
        }
        return false;
    }

    private static void Combinations(StructuralModel m, List<string> tables, List<string> notes)
    {
        string Design(LoadCombo c, string kind) => DesignSelections.TypeOf(m, c, DesignSelections.Of(kind)) is { Length: > 0 } type ? type : "None";
        var combos = m.Combos.Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var cases = m.LoadCases.GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => Get(g.First().Lines, "TYPE") ?? "", StringComparer.OrdinalIgnoreCase);
        var rows = new List<IReadOnlyList<(string, string)>>();
        foreach (var c in m.Combos)
        {
            var type = Get(c.Lines, "TYPE") ?? "Linear Add";
            var items = c.Lines.Where(l => l.Count >= 2 && l[0] is "LOADCASE" or "LOADCOMBO").ToList();
            var first = true;
            foreach (var l in items)
            {
                var item = E2kText.Unquote(l[1]);
                var caseType = combos.Contains(item) ? "Response Combo"
                    : cases.TryGetValue(item, out var t) && t.StartsWith("Modal", StringComparison.OrdinalIgnoreCase) ? "Linear Modal" : "Linear Static";
                var sf = E2kText.Unquote(E2kText.Value(l, "SF") ?? "1");
                rows.Add(first
                    ? Row(("ComboName", c.Name), ("ComboType", type.Equals("Absolute Add", StringComparison.OrdinalIgnoreCase) ? "Abs Add" : type), ("AutoDesign", "No"), ("CaseType", caseType), ("CaseName", item), ("ScaleFactor", sf),
                        ("SteelDesign", Design(c, "steel")), ("ConcDesign", Design(c, "concrete")), ("AlumDesign", Design(c, "aluminum")), ("ColdDesign", Design(c, "cold_formed")))
                    : Row(("ComboName", c.Name), ("CaseType", caseType), ("CaseName", item), ("ScaleFactor", sf)));
                first = false;
            }
            if (first) notes.Add($"Combination {c.Name} has no cases and was left out.");
        }
        Add(tables, "COMBINATION DEFINITIONS", rows);
    }

    public readonly record struct Props(double A, double J, double I33, double I22, double As2, double As3, double S33, double S22, double Z33, double Z22)
    {
        // For a shape that is not symmetric: the section moduli on each side and the product of inertia (0 is "as S33/S22").
        public double S33Top { get; init; }
        public double S33Bot { get; init; }
        public double S22Left { get; init; }
        public double S22Right { get; init; }
        public double I23 { get; init; }
    }

    /// <summary>The section properties ETABS's Section Properties form shows for one of the Modeler's shapes and its
    /// dimensions (D, B, TF, TW, BBOTTOM, TFBOTTOM, DIS), or null when the dimensions do not make one.</summary>
    public static Props? PropsOf(string shape, IReadOnlyDictionary<string, double> dims)
    {
        double V(string k) => dims.TryGetValue(k, out var v) ? v : 0;
        double d = V("D"), b = V("B"), tf = V("TF"), tw = V("TW"), bb = V("BBOTTOM") > 0 ? V("BBOTTOM") : b, tfb = V("TFBOTTOM") > 0 ? V("TFBOTTOM") : tf;
        var s = shape.ToLowerInvariant();
        if (s.Contains("rectangular") && d > 0 && b > 0) return Rectangle(d, b);
        if ((s.Contains("circle") || s.Contains("rod")) && d > 0) return Circle(d);
        if (s.Contains("i/wide flange") && d > 0 && b > 0 && tf > 0 && tw > 0 && tf + tfb < d) return ISection(d, b, tf, tw, bb, tfb);
        if (s.Contains("tube") && d > 2 * tf && b > 2 * tw && tf > 0 && tw > 0) return Tube(d, b, tf, tw);
        if (s.Contains("pipe") && d > 2 * tw && tw > 0) return Pipe(d, tw);
        if (s.Contains("trapezoid") && d > 0 && b > 0 && (V("T2B") > 0 ? V("T2B") : V("BB")) is var tb && tb > 0) return Trapezoid(d, b, tb);
        return OpenName(s) is { } open && OpenShape(open, d, b, tf, tw, V("DIS")) is { } parts ? Composite(parts) : null;
    }

    /// <summary>SAP2000's concrete Trapezoidal section: depth t3, top width t2, bottom width t2b. Area, inertia, section
    /// and plastic moduli and radii are exact, and match the FSEC2 that SAP2000 26.3 saved (P1, 2026-12-14) to the 11th
    /// digit. The shear areas and torsion constant are worked out as for ETABS's Concrete Trapezoid
    /// (EdbEdits.TrapezoidShearAreas, TrapezoidTorsion). SAP2000's own differ (FSEC2: AS2 0.1451 against 0.1354): SAP2000
    /// works them out again from t3, t2 and t2b when it opens the file.</summary>
    public static Props Trapezoid(double d, double b, double bb)
    {
        double area = d * (b + bb) / 2, yc = d * (bb + 2 * b) / (3 * (b + bb)), slope = (b - bb) / d;
        double i33 = d * d * d * (b * b + 4 * b * bb + bb * bb) / (36 * (b + bb)), i22 = d * (b + bb) * (b * b + bb * bb) / 48;
        // Plastic neutral axis about 3: the height y0 (from the bottom) with half the area below: bb·y + slope·y²/2 = A/2.
        var y0 = Math.Abs(slope) < 1e-15 ? d / 2 : (-bb + Math.Sqrt(bb * bb + slope * area)) / slope;
        double F(double y) => bb * (y * y / 2 - y0 * y) + slope * (y * y * y / 3 - y0 * y * y / 2);
        var z33 = F(d) - F(y0) - (F(y0) - F(0));
        // About 2: twice the first moment of one half, the height d across the narrower face, falling to 0 at the wider one's end.
        double w = Math.Max(b, bb), m = Math.Min(b, bb), c = (w - m) / 2;
        double G(double x) => d / c * (w / 2 * x * x / 2 - x * x * x / 3);
        var z22 = 2 * (d * m * m / 8 + (c > 0 ? G(w / 2) - G(m / 2) : 0));
        var (as2, as3) = CsiProMax.ProgramFiles.EdbEdits.TrapezoidShearAreas(d, b, bb, i33, i22);
        return new Props(area, CsiProMax.ProgramFiles.EdbEdits.TrapezoidTorsion(d, b, bb), i33, i22, as2, as3, i33 / Math.Max(yc, d - yc), i22 / (w / 2), z33, z22)
        { S33Top = i33 / (d - yc), S33Bot = i33 / yc, S22Left = i22 / (w / 2), S22Right = i22 / (w / 2) };
    }

    /// <summary>A section made of rectangles (x along local 3, the width; y along local 2, the depth), as SAP2000's
    /// angle, channel, tee and their doubles: thin-walled torsion, shear areas by the legs' direction, plastic moduli by slicing.</summary>
    public static Props Composite(IReadOnlyList<(double X, double Y, double W, double H)> rects)
    {
        double area = rects.Sum(r => r.W * r.H);
        double xc = rects.Sum(r => r.W * r.H * (r.X + r.W / 2)) / area, yc = rects.Sum(r => r.W * r.H * (r.Y + r.H / 2)) / area;
        double i33 = rects.Sum(r => r.W * r.H * r.H * r.H / 12 + r.W * r.H * Math.Pow(r.Y + r.H / 2 - yc, 2));
        double i22 = rects.Sum(r => r.H * r.W * r.W * r.W / 12 + r.W * r.H * Math.Pow(r.X + r.W / 2 - xc, 2));
        double i23 = rects.Sum(r => r.W * r.H * (r.X + r.W / 2 - xc) * (r.Y + r.H / 2 - yc));
        double j = rects.Sum(r => Math.Max(r.W, r.H) * Math.Pow(Math.Min(r.W, r.H), 3) / 3);
        double as2 = rects.Where(r => r.H >= r.W).Sum(r => r.W * r.H), as3 = rects.Where(r => r.W > r.H).Sum(r => r.W * r.H) * 5 / 6;
        double top = rects.Max(r => r.Y + r.H) - yc, bot = yc - rects.Min(r => r.Y), right = rects.Max(r => r.X + r.W) - xc, left = xc - rects.Min(r => r.X);
        // Plastic modulus: slice across the axis, find the line halving the area, sum the first moments about it.
        static double Plastic(IEnumerable<(double At, double Area)> strips)
        {
            var list = strips.OrderBy(x => x.At).ToList();
            double half = list.Sum(x => x.Area) / 2, run = 0, pna = list[^1].At;
            foreach (var x in list) { run += x.Area; if (run >= half) { pna = x.At; break; } }
            return list.Sum(x => x.Area * Math.Abs(x.At - pna));
        }
        const int n = 200;
        var z33 = Plastic(rects.SelectMany(r => Enumerable.Range(0, n).Select(k => (r.Y + (k + 0.5) * r.H / n, r.W * r.H / n))));
        var z22 = Plastic(rects.SelectMany(r => Enumerable.Range(0, n).Select(k => (r.X + (k + 0.5) * r.W / n, r.W * r.H / n))));
        return new Props(area, j, i33, i22, Math.Max(as2, 1e-9), Math.Max(as3, 1e-9), i33 / Math.Max(top, bot), i22 / Math.Max(left, right), z33, z22)
        { S33Top = i33 / top, S33Bot = i33 / bot, S22Left = i22 / left, S22Right = i22 / right, I23 = Math.Abs(i23) < 1e-15 ? 0 : i23 };
    }

    /// <summary>The rectangles of SAP2000's open shapes, or null for another shape.</summary>
    public static List<(double X, double Y, double W, double H)>? OpenShape(string sapShape, double d, double b, double tf, double tw, double dis)
    {
        if (d <= 0 || b <= 0 || tf <= 0 || tw <= 0 || tf >= d || tw >= b) return null;
        return sapShape switch
        {
            "Channel" => [(0, 0, b, tf), (0, d - tf, b, tf), (0, tf, tw, d - 2 * tf)],
            "Tee" or "Concrete Tee" => [(-b / 2, d - tf, b, tf), (-tw / 2, 0, tw, d - tf)],
            "Angle" => [(0, 0, b, tf), (0, tf, tw, d - tf)],
            "Concrete L" => [(0, d - tf, b, tf), (0, 0, tw, d - tf)],
            // b is the width over all, as in every program's own (2026-12-31; taken as the width of one until then), and an angle pair's flat legs are on top.
            "Double Angle" or "Double Channel" when tw >= (b - dis) / 2 => null,
            "Double Angle" => [(dis / 2, d - tf, (b - dis) / 2, tf), (dis / 2, 0, tw, d - tf), (-b / 2, d - tf, (b - dis) / 2, tf), (-dis / 2 - tw, 0, tw, d - tf)],
            "Double Channel" => [(dis / 2, 0, (b - dis) / 2, tf), (dis / 2, d - tf, (b - dis) / 2, tf), (dis / 2, tf, tw, d - 2 * tf), (-b / 2, 0, (b - dis) / 2, tf), (-b / 2, d - tf, (b - dis) / 2, tf), (-dis / 2 - tw, tf, tw, d - 2 * tf)],
            _ => null,
        };
    }

    /// <summary>A solid rectangle, depth d (along local 2, the strong axis 3) and width b.</summary>
    public static Props Rectangle(double d, double b)
    {
        double a = Math.Max(d, b) / 2, c = Math.Min(d, b) / 2;
        var j = a * Math.Pow(c, 3) * (16.0 / 3 - 3.36 * c / a * (1 - Math.Pow(c, 4) / (12 * Math.Pow(a, 4))));
        double i33 = b * d * d * d / 12, i22 = d * b * b * b / 12, area = b * d;
        return new Props(area, j, i33, i22, area * 5 / 6, area * 5 / 6, i33 / (d / 2), i22 / (b / 2), b * d * d / 4, d * b * b / 4);
    }

    public static Props Circle(double d)
    {
        var r = d / 2;
        var area = Math.PI * r * r;
        var i = Math.PI * Math.Pow(r, 4) / 4;
        return new Props(area, 2 * i, i, i, area * 0.9, area * 0.9, i / r, i / r, d * d * d / 6, d * d * d / 6);
    }

    public static Props Pipe(double d, double t)
    {
        double ro = d / 2, ri = Math.Max(0, ro - t);
        var area = Math.PI * (ro * ro - ri * ri);
        var i = Math.PI * (Math.Pow(ro, 4) - Math.Pow(ri, 4)) / 4;
        var z = (Math.Pow(d, 3) - Math.Pow(2 * ri, 3)) / 6;
        return new Props(area, 2 * i, i, i, area / 2, area / 2, i / ro, i / ro, z, z);
    }

    public static Props Tube(double d, double b, double tf, double tw)
    {
        double di = d - 2 * tf, bi = b - 2 * tw;
        var area = b * d - bi * di;
        double i33 = (b * d * d * d - bi * di * di * di) / 12, i22 = (d * b * b * b - di * bi * bi * bi) / 12;
        var j = 2 * tf * tw * Math.Pow(b - tw, 2) * Math.Pow(d - tf, 2) / (b * tw + d * tf - tw * tw - tf * tf);
        return new Props(area, j, i33, i22, 2 * d * tw, 2 * b * tf, i33 / (d / 2), i22 / (b / 2), (b * d * d - bi * di * di) / 4, (d * b * b - di * bi * bi) / 4);
    }

    public static Props ISection(double d, double b, double tf, double tw, double bb, double tfb)
    {
        var hw = d - tf - tfb;
        var area = b * tf + bb * tfb + hw * tw;
        // Centroid from the bottom, for flanges that may differ.
        var y = (bb * tfb * tfb / 2 + hw * tw * (tfb + hw / 2) + b * tf * (d - tf / 2)) / area;
        var i33 = b * tf * tf * tf / 12 + b * tf * Math.Pow(d - tf / 2 - y, 2)
                + bb * tfb * tfb * tfb / 12 + bb * tfb * Math.Pow(tfb / 2 - y, 2)
                + tw * hw * hw * hw / 12 + tw * hw * Math.Pow(tfb + hw / 2 - y, 2);
        var i22 = tf * b * b * b / 12 + tfb * bb * bb * bb / 12 + hw * tw * tw * tw / 12;
        var j = (b * tf * tf * tf + bb * tfb * tfb * tfb + (d - (tf + tfb) / 2) * tw * tw * tw) / 3;
        var top = Math.Max(y, d - y);
        var z33 = b * tf * (d - tf / 2 - y) + bb * tfb * (y - tfb / 2) + tw * (Math.Pow(Math.Max(0, d - tf - y), 2) + Math.Pow(Math.Max(0, y - tfb), 2)) / 2;
        var z22 = (tf * b * b + tfb * bb * bb + hw * tw * tw) / 4;
        var made = new Props(area, j, i33, i22, d * tw, (b * tf + bb * tfb) * 5 / 6, i33 / top, i22 / (Math.Max(b, bb) / 2), z33, z22);
        if (b == bb && tf == tfb) return made;
        // Flanges of two sizes: the plastic modulus is about the line that halves the area, not the centroid, and the two sides have
        // moduli of their own: SAP2000 26.3's on DA-UI0 to DA-UI7 to 1e-15 (its save DA, 2026-12-23; about the centroid Z33 was up to 27% over).
        double half = area / 2, web = half - bb * tfb;
        var yp = web < 0 ? half / bb : web <= hw * tw ? tfb + web / tw : d - half / b;
        double Side(double from, double to, double width) => width * (Math.Abs(to - yp) * (to - yp) - Math.Abs(from - yp) * (from - yp)) / 2;
        return made with { Z33 = Side(0, tfb, bb) + Side(tfb, d - tf, tw) + Side(d - tf, d, b), S33Top = i33 / (d - y), S33Bot = i33 / y };
    }

    private static string? Get(List<List<string>> lines, string key)
    {
        foreach (var l in lines)
            if (E2kText.Value(l, key) is { } v) return E2kText.Unquote(v);
        return null;
    }

    /// <summary>ETABS's load pattern types in SAP2000's words.</summary>
    public static string DesignType(string etabsType) => etabsType.ToLowerInvariant() switch
    {
        "dead" => "Dead", "super dead" => "Super Dead", "live" => "Live", "reducible live" => "Reducible Live", "roof live" => "Roof Live",
        "seismic" or "seismic (drift)" => "Quake", "wind" => "Wind", "snow" => "Snow", "temperature" => "Temperature", "notional" => "Notional",
        "pattern live" or "pattern live - auto" => "Pattern Live", "prestress-final" or "prestress-transfer" => "Prestress", "construction" => "Construction",
        _ => "Other",
    };

    /// <summary>A load along a local axis (1, 2, 3) is in SAP2000's "Local" coordinate system.</summary>
    private static string CoordSys(string etabsDir) => etabsDir is "1" or "2" or "3" ? "Local" : "GLOBAL";

    private static string Direction(string etabsDir) => etabsDir.ToUpperInvariant() switch
    {
        "GRAV" => "Gravity", "X" => "X", "Y" => "Y", "Z" => "Z", "1" => "1", "2" => "2", "3" => "3", _ => "Gravity",
    };

    private static string Force(string unit) => unit.ToUpperInvariant() switch
    {
        "KN" => "KN", "N" => "N", "KGF" => "Kgf", "TONF" => "Tonf", "LB" => "lb", "KIP" => "Kip", _ => "KN",
    };

    private static string Length(string unit) => unit.ToUpperInvariant() switch
    {
        "M" => "m", "MM" => "mm", "CM" => "cm", "IN" or "INCH" => "in", "FT" or "FEET" => "ft", _ => "m",
    };

    /// <summary>The strain at f'c SAP2000 26.3 gives a new concrete (PropMaterial.SetMaterial: sap-writer x009, and the pile
    /// model's new C35/C40 in the button test, 2026-12-05), whatever its strength.</summary>
    const double SapConcreteStrainAtFc = 0.0022191422176620207;

    /// <summary>Gravity in the model's length unit per second squared, to turn unit weight into unit mass. In metres it is
    /// SAP2000's own 9.80665019960652 (measured: SetWeightAndMass in kN-m and the pile model's Tonf-m saves, 25 to 2.549290481).</summary>
    private static double Gravity(string unit) => unit.ToUpperInvariant() switch
    {
        "MM" => 9806.65, "CM" => 980.665, "IN" or "INCH" => 386.0886, "FT" or "FEET" => 32.17405, _ => 9.80665019960652,
    };

    /// <summary>The SAP2000 name of an ETABS object on a story: label and story, which is unique and still says where it was.</summary>
    public static string Name(string label, string story) => label + "_" + story;

    private static long Key(double v) => (long)Math.Round(v / Tol);
    /// <summary>ETABS's insertion point number as SAP2000 26.3's export names it, all lower case after the number
    /// (pc-captures/sdb-buttons-2 Q02: frames 213 to 223 at points 1 to 11).</summary>
    private static string Cardinal(string number) => number switch
    {
        "1" => "1 (bottom left)", "2" => "2 (bottom center)", "3" => "3 (bottom right)", "4" => "4 (middle left)", "5" => "5 (middle center)",
        "6" => "6 (middle right)", "7" => "7 (top left)", "8" => "8 (top center)", "9" => "9 (top right)", "11" => "11 (shear center)", _ => "10 (centroid)",
    };

    private static string N(double v) => CsiTableText.Number(v);
    /// <summary>A grid line's visibility or bubble place as Define > Grids set it (the audit of 2026-12-04: a grid line
    /// hidden in the Engine came back shown).</summary>
    private static string GridWord(GridLine g, string key, string fallback) =>
        E2kText.Value(g.Extra, key) is { } v && E2kText.Unquote(v) is { Length: > 0 } w ? w : fallback;

    private static string YesNo(bool v) => v ? "Yes" : "No";
    /// <summary>SAP2000's None section of a frame or area (no section at all).</summary>
    private static bool IsNone(string? section) => string.Equals(section, "None", StringComparison.OrdinalIgnoreCase);
    private static IReadOnlyList<(string, string)> Row(params (string, string)[] pairs) => pairs;

    /// <summary>Lane Definition Data's fields after a lane's frame, width and offset, in SAP2000 26.3's order (S02 of 2026-12-22);
    /// all but the load group are on the row of the lane's first frame (sap-kinds-am L02).</summary>
    internal static readonly string[] LaneFields = ["LoadGroup", "DiscAlong", "DiscAcross", "DiscSpan", "DiscSpanFac", "DiscLane", "DiscLaneFac", "LeftType", "RightType", "Color"];

    static IEnumerable<(string, string)> LaneData(Lane lane, bool first) => LaneFields.Where(k => (first || k == "LoadGroup") && lane.Data.TryGetValue(k, out var v) && v.Length > 0).Select(k => (k, lane.Data[k]));

    /// <summary>One load of a general vehicle as SAP2000 exports it (P2, S02): a trailing load has no axle, and only a fixed or
    /// variable length has a distance.</summary>
    static IReadOnlyList<(string, string)> VehicleLoad(string vehicle, Axle a)
    {
        var row = new List<(string, string)> { ("VehName", vehicle), ("LoadType", a.Type), ("InterUnif", N(a.Uniform)) };
        if (a.Type != "Trailing Load") row.Add(("InterAxle", N(a.Load)));
        if (a.Type is "Fixed Length" or "Variable Length") row.Add(("InterMinD", N(a.Spacing)));
        if (a.Type == "Variable Length" && a.Max != 0) row.Add(("InterMaxD", N(a.Max)));
        return row;
    }

    /// <summary>SAP2000's own rows of a section table (DefineTables.SapHinges) put over the rows the writer made: a
    /// section SAP2000 holds in a shape the Engine has no geometry for goes back as SAP2000 had it.</summary>
    private static void SapRows(StructuralModel m, string table, string key, List<IReadOnlyList<(string, string)>> rows, Action<string, Dictionary<string, string>>? each = null)
    {
        foreach (var r in m.DefinitionTables?.GetValueOrDefault(table) ?? [])
        {
            var name = r.GetValueOrDefault(key) ?? "";
            if (name.Length == 0) continue;
            var row = DefineTables.SapHinges[table].Where(r.ContainsKey).Select(f => (f, r[f])).ToList();
            var i = rows.FindIndex(x => x.Any(p => p.Item1 == key && p.Item2 == name));
            if (i >= 0) rows[i] = row; else rows.Add(row);
            each?.Invoke(name, r);
        }
    }


    /// <summary>A section cut's quadrilaterals, kept as "x,y,z;x,y,z;x,y,z;x,y,z" with "|" between them.</summary>
    private static List<string[][]> Quads(IReadOnlyDictionary<string, string> cut) =>
        cut.TryGetValue("Quads", out var t) && t.Length > 0
            ? t.Split('|').Select(qd => qd.Split(';').Select(pt => pt.Split(',')).Where(pt => pt.Length == 3).ToArray()).Where(qd => qd.Length > 0).ToList()
            : [];

    private static void Add(List<string> tables, string name, IReadOnlyList<(string, string)> row) => tables.Add(CsiTableText.Table(name, [row]));

    /// <summary>
    /// Each table once: the rows of a table written a second time (TENDON SECTION DEFINITIONS by the Engine's own tendon
    /// sections and again by the form's rows, LINK PROPERTY DEFINITIONS 07 - RUBBER ISOLATOR by the Engine's links and again
    /// by SAP2000's own rows) go under the first heading, in the order written. SAP2000's own export writes each table
    /// once. In Ehab's SAP2000 24 field test (issue 802, 2026-12-15) what stood only in a second table did not come back:
    /// the Rubber Isolator CPM-SLRUB failed its round trip, and the tendon drawn with CPM-TEN (the second tendon table's
    /// only row) was not in SAP2000.
    /// </summary>
    public static void OneTableEach(List<string> tables)
    {
        var first = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < tables.Count; i++)
        {
            var name = TableName(tables[i]);
            if (name.Length == 0) continue;
            if (!first.TryGetValue(name, out var at)) { first[name] = i; continue; }
            var rows = RowsOf(tables[i]);
            if (rows.Length > 0) tables[at] = tables[at].TrimEnd('\r', '\n') + "\r\n" + rows + "\r\n\r\n";
            tables.RemoveAt(i--);
        }
    }

    /// <summary>A table's name from its heading line (TABLE:  "NAME"), or "" when it has none.</summary>
    private static string TableName(string table) =>
        table.StartsWith("TABLE:", StringComparison.Ordinal) && table.IndexOf('"') is var a and > 0 && table.IndexOf('"', a + 1) is var b && b > a ? table[(a + 1)..b] : "";

    /// <summary>The Italian code's steel overwrites: SAP2000 26.3's text calls their factor C1 Psi and the option PsiC2C3Option (its own text of a 25.0
    /// file, older-values, 2027-01-02); the Engine keeps them by the names of the other codes.</summary>
    internal const string ItalianSteel = "OVERWRITES - STEEL DESIGN - ITALIAN NTC";

    /// <summary>A table's row lines, without its heading and the blank line after them.</summary>
    private static string RowsOf(string table)
    {
        var start = table.IndexOf('\n');
        return start < 0 ? "" : table[(start + 1)..].TrimEnd('\r', '\n');
    }

    private static void Add(List<string> tables, string name, IEnumerable<IReadOnlyList<(string, string)>> rows)
    {
        var list = rows.ToList();
        if (name.StartsWith(ItalianSteel, StringComparison.OrdinalIgnoreCase)) list = [.. list.Select(r => (IReadOnlyList<(string, string)>)[.. r.Select(f => (f.Item1 == "C1" ? "Psi" : f.Item1 == "C1C2C3Option" ? "PsiC2C3Option" : f.Item1, f.Item2))])];
        if (list.Count > 0) tables.Add(CsiTableText.Table(name, list));
    }
}
