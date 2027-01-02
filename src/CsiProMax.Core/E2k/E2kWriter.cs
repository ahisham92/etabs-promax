using System.Text;
using CsiProMax.Model;
using static CsiProMax.E2k.E2kText;
using S = CsiProMax.E2k.E2kSections;

namespace CsiProMax.E2k;

/// <summary>Writes a <see cref="StructuralModel"/> as an ETABS text file (.e2k), which licensed ETABS opens with
/// File > Import > ETABS .e2k Text File.</summary>
public static class E2kWriter
{
    /// <summary>The time written on the first line; null (the default) means now. Tests set it to compare files.</summary>
    public static DateTime? SavedAt { get; set; }

    public static void WriteFile(StructuralModel model, string path) => File.WriteAllText(path, Write(model, path));

    /// <summary>The .e2k an engineer asks for (File > Export): with the design overwrites the Engine keeps as rows of ETABS's
    /// tables (DesignOverwriteText). Returns those the text has no word for, by their object (Ahmed 2026-12-24).</summary>
    public static List<string> ExportFile(StructuralModel model, string path)
    {
        var left = new List<string>();
        File.WriteAllText(path, Write(model, path, left));
        return left;
    }

    /// <summary>The text; with the design overwrites when <paramref name="leftOut"/> is given, which gets what they lose.</summary>
    public static string Write(StructuralModel model, string? path = null, List<string>? leftOut = null)
    {
        var text = new StringBuilder();
        // The first line as ETABS writes it: the file's path and when it was saved.
        text.Append("$ File ").Append(path is null ? "model.e2k" : Path.GetFullPath(path)).Append(" saved ")
            .Append((SavedAt ?? DateTime.Now).ToString("M/d/yyyy h:mm:ss tt", System.Globalization.CultureInfo.InvariantCulture)).Append("\r\n");
        // The log closes the file (its last line is END, and ETABS reads nothing after it): always written last.
        var log = model.Passthrough.Where(p => p.Heading == "LOG").ToList();
        // The Modeler's auto hinges go as ETABS writes them (it reads no other form).
        var passthrough = model.Passthrough.Except(log).Select(r => r.Heading == PropertyDefs.HingeHeading
            ? new RawSection { Heading = r.Heading, After = r.After, Lines = EtabsHinges.ToEtabs(model, r.Lines) } : r).ToList();
        // A nonlinear link's effective stiffness and damping as ETABS reads them (PropertyDefs.LinksForEtabs).
        passthrough = passthrough.Select(r => r.Heading != PropertyDefs.LinkHeading ? r
            : new RawSection { Heading = r.Heading, After = r.After, Lines = PropertyDefs.LinksForEtabs(r.Lines) }).ToList();
        // Tendons as ETABS of this version reads them (ETABS 23 drops the whole file for a tendon with no support points).
        passthrough = SlabDefs.ForEtabs(model, passthrough);
        // ETABS 23 cannot read a group's colour line ("Error reading line 348. Line Ignored. GROUP "CPM-G" COLOR "Blue"",
        // a box that waits for OK on every open, 2026-11-26): its own export writes GROUP "name" alone. The model keeps the colour.
        passthrough = passthrough.Select(r => r.Heading != GroupDefs.Heading ? r
            : new RawSection { Heading = r.Heading, After = r.After, Lines = r.Lines.Where(l => !GroupDefs.IsOther(l)).Select(l => Tokenize(l) is { Count: >= 3 } t && t[0] == "GROUP" && t[2] == "COLOR" ? "  GROUP " + t[1] : l).ToList() }).ToList();
        // ETABS 23.2 writes its internal live load reduction pattern and case into a named table set
        // (DBTABLESETLOADPATTERN "Test" "~LLRF") but cannot read them back: "Error reading line 250. Line Ignored.", a box
        // on every open (Verification example KBC 2009 Ex002, 0.4.70 full test). They name nothing the model defines.
        passthrough = passthrough.Select(r => !r.Lines.Any(InternalTableSetName) ? r
            : new RawSection { Heading = r.Heading, After = r.After, Lines = r.Lines.Where(l => !InternalTableSetName(l)).ToList() }).ToList();
        passthrough = passthrough.Select(r => r.Heading != ProgramFiles.EdbPerformanceChecks.Heading ? r
            : new RawSection { Heading = r.Heading, After = r.After, Lines = r.Lines.Select(l => ProgramFiles.EdbPerformanceChecks.ForEtabs(l, model.ProgramVersion)).ToList() }).ToList();
        // A code's function that has no word in ETABS's text goes into a file as the points of its curve.
        if (path is not null)
            passthrough = passthrough.Select(r => r.Heading != AnalysisDefs.Functions ? r
                : new RawSection { Heading = r.Heading, After = r.After, Lines = ProgramFiles.EtabsFunctionRecords.ForText(model, r.Lines) }).ToList();
        passthrough = ProgramFiles.EdbSave.WithGroupUses(model, passthrough);
        if (leftOut is not null) UserHinges(model, passthrough, leftOut);
        if (leftOut is not null) passthrough = EtabsAssignText.Springs(model, DesignOverwriteText.Add(model, passthrough, leftOut));
        passthrough.InsertRange(0, PanelObjectsText.Sections(model)); // strain gauges
        SoilText.Add(model, passthrough); // soil profiles, column footings and the springs made of them
        ProgramFiles.WallAcceptance.Add(model, passthrough); // pier and spandrel force acceptance criteria
        if (leftOut is not null) PanelsKept.AddWords(model, passthrough, leftOut);
        EmitPassthroughAfter(text, passthrough, "");

        var anchors = new List<string>();
        foreach (var heading in S.Order)
        {
            // A section the source file had starts a new run: first put back the kept sections that followed the
            // previous run. A section it did not have joins the run it follows, ahead of those kept sections.
            if (model.SourceHeadings.Count == 0 || model.SourceHeadings.Contains(heading))
            {
                foreach (var anchor in anchors) EmitPassthroughAfter(text, passthrough, anchor);
                anchors.Clear();
            }
            anchors.Add(heading);
            var lines = SectionLines(model, heading, leftOut).ToList();
            if (model.UnparsedLines.TryGetValue(heading, out var unparsed)) lines.AddRange(model.Target is "etabs" or "" && heading == S.Controls ? unparsed.Select(l => EtabsAssignText.Reduction(l, false)) : unparsed);
            if (lines.Count > 0 || AlwaysWritten.Contains(heading)) Section(text, heading == S.Stories && model.Towers is not null ? S.TowerStories : heading, lines);
        }
        foreach (var anchor in anchors) EmitPassthroughAfter(text, passthrough, anchor);
        // Sections whose place in the file is not known (the section they followed is not in this model).
        foreach (var section in passthrough.ToList()) Section(text, section.Heading, section.Lines);
        foreach (var section in log) Section(text, section.Heading, section.Lines);

        // Slab panels and support lines, which ETABS reads as comments (PanelsKept, Ahmed 2026-12-23).
        foreach (var line in PanelsKept.Lines(model)) text.Append("\r\n").Append(line).Append("\r\n");
        text.Append("\r\n$ ").Append(S.End).Append("\r\n");
        return leftOut is null ? FileWordsText.Joists(model, text.ToString(), []) : FileWordsText.Add(model, text.ToString(), leftOut);
    }

    /// <summary>The user hinge properties of the .EDB the model is of, put where ETABS writes them, after the panel zones. One the Engine
    /// has rows of (made or changed since) or whose words are not known is named instead, and so are the hinges on frames that the text leaves out.</summary>
    private static void UserHinges(StructuralModel model, List<RawSection> passthrough, List<string> leftOut)
    {
        const string heading = "FRAME HINGE PROPERTIES", before = "PANEL ZONE PROPERTIES";
        var rows = (model.DefinitionTables ?? []).Where(t => t.Key.StartsWith("Hinge Definitions - ", StringComparison.OrdinalIgnoreCase))
            .SelectMany(t => t.Value).Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);
        var lines = new List<string>();
        // The user's P-M3 fiber hinges as they are in the Engine now, the others as the file has them.
        var own = (model.GeneratedHinges ?? []).Where(h => h.User && !h.Deleted).ToList();
        var gone = (model.GeneratedHinges ?? []).Where(h => h.Deleted).SelectMany(h => (string[])[h.Name, .. h.Names ?? []]).ToHashSet();
        if (model.HingesOfFile is { } file)
        {
            var units = file.Force == model.Units.Force && file.Length == model.Units.Length;
            foreach (var (name, words) in file.Properties)
                if (own.Find(h => h.Name == name || h.Names?.Contains(name) == true) is { } now) { lines.AddRange(GeneratedHinges.Lines(now)); own.Remove(now); }
                else if (gone.Contains(name)) continue;
                else if (words is null || !units || rows.Contains(name) || words.Any(l => Tokenize(l) is var t && t.IndexOf("SSCURVE") > 1 && model.Materials.All(m => Quote(m.Name) != t[t.IndexOf("MATERIAL") + 1]))) rows.Add(name);
                else lines.AddRange(words);
            leftOut.AddRange(file.Frames.Select(f => $"hinges of {f}"));
        }
        lines.AddRange(own.SelectMany(GeneratedHinges.Lines));
        leftOut.AddRange(rows.Order(StringComparer.Ordinal).Select(h => $"hinge property {h}"));
        if (lines.Count == 0 || passthrough.Exists(p => p.Heading == heading)) return;
        var after = passthrough.Exists(p => p.Heading == before) ? before : S.WallProperties;
        for (var i = 0; i < passthrough.Count; i++) // copies, the model's own sections stay as they are
            if (passthrough[i].After == after) passthrough[i] = new RawSection { Heading = passthrough[i].Heading, After = heading, Lines = passthrough[i].Lines };
        passthrough.Add(new RawSection { Heading = heading, After = after, Lines = lines });
    }

    /// <summary>Headings ETABS writes even when nothing is under them.</summary>
    private static readonly string[] AlwaysWritten = [S.PointLoads, S.FrameLoads, S.ShellLoads];

    /// <summary>A table set's pattern, case or combination line that names one of ETABS's own internal items ("~LLRF").</summary>
    public static bool InternalTableSetName(string line) =>
        Tokenize(line) is { Count: >= 3 } t && t[0] is "DBTABLESETLOADPATTERN" or "DBTABLESETLOADCASE" or "DBTABLESETCOMBO" && t[2].Trim('"').StartsWith('~');

    private static void EmitPassthroughAfter(StringBuilder text, List<RawSection> left, string heading)
    {
        // A kept section may itself be followed by another kept section: follow the chain.
        for (var next = left.Find(s => s.After == heading); next is not null; next = left.Find(s => s.After == heading))
        {
            left.Remove(next);
            Section(text, next.Heading, next.Lines);
            EmitPassthroughAfter(text, left, next.Heading);
        }
    }

    private static void Section(StringBuilder text, string heading, IEnumerable<string> lines)
    {
        text.Append("\r\n$ ").Append(heading).Append("\r\n");
        foreach (var line in lines) text.Append(line).Append("\r\n");
    }

    private static IEnumerable<string> SectionLines(StructuralModel m, string heading, List<string>? leftOut = null)
    {
        switch (heading)
        {
            case S.Program:
                yield return Line(["PROGRAM", Quote("ETABS"), "VERSION", Quote(m.ProgramVersion)]);
                break;
            case S.Controls:
                yield return Line(["UNITS", Quote(m.Units.Force), Quote(m.Units.Length), Quote(m.Units.Temperature)]);
                if (m.Title.Length > 0) yield return Line(["TITLE2", Quote(m.Title)]);
                foreach (var line in m.Controls) yield return line;
                break;
            case S.Towers:
                foreach (var tower in m.Towers ?? []) yield return Line(["TOWER", Quote(tower.Name)], tower.Extra);
                break;
            case S.Stories:
                for (var i = m.Stories.Count - 1; i >= 0; i--)
                {
                    var s = m.Stories[i];
                    var (name, extra) = m.Towers is null ? (s.Name, s.Extra) : Towers.StoryWords(m, i);
                    yield return m.IsBase(i)
                        ? Line(["STORY", Quote(name), "ELEV", Number(s.Elevation)], extra)
                        : Line(["STORY", Quote(name), "HEIGHT", Number(s.Height)], extra);
                }
                break;
            case S.Grids:
                // The grid system goes even with no grid lines: ETABS 23.2 writes it that way ("GRIDSYSTEM "G1"  TYPE "CARTESIAN"
                // BUBBLESIZE 1.25" alone) and rejects a file with no $ GRIDS ("Error importing from file. May not be a valid ETABS
                // 23.2.0 text file", Ahmed's real model in the Engine, 2026-11-27).
                if (m.Towers is not null)
                {
                    // Each tower's systems with their lines, then the next tower's (T2.e2k of ETABS 23.2, 2026-12-31).
                    var systems = m.MoreGridSystems.Select(x => (x.Name, x.Extra)).Prepend((m.GridSystem, m.GridSystemExtra)).GroupBy(x => Towers.OfSystem(m, x.Item1)).ToList();
                    foreach (var tower in m.Towers.Select(t => systems.Find(x => x.Key == t.Name)).Append(systems.Find(x => x.Key is null)).Where(x => x is not null))
                    {
                        foreach (var (name, extra) in tower!) { var (own, words) = Towers.SystemWords(m, name, extra); yield return Line(["GRIDSYSTEM", Quote(own)], words); }
                        foreach (var (name, _) in tower)
                            foreach (var g in m.Grids.Where(g => (IsOther(m, g) ? g.System : m.GridSystem) == name))
                                yield return Line(["GRID", Quote(name), "LABEL", Quote(g.Label), "DIR", Quote(g.Direction), "COORD", Number(g.Coordinate)], g.Extra);
                    }
                }
                else
                {
                    yield return Line(["GRIDSYSTEM", Quote(m.GridSystem.Length > 0 ? m.GridSystem : "G1")],
                        m.GridSystemExtra.Count > 0 ? m.GridSystemExtra : ["TYPE", Quote("CARTESIAN"), "BUBBLESIZE", "1.25"]);
                    // Every other grid system after the first, then each system's grid lines (ETABS keeps any number of them).
                    foreach (var system in m.MoreGridSystems) yield return Line(["GRIDSYSTEM", Quote(system.Name)], system.Extra);
                    foreach (var g in m.Grids.Where(g => !IsOther(m, g)).Concat(m.MoreGridSystems.SelectMany(sy => m.Grids.Where(g => g.System == sy.Name))))
                        yield return Line(["GRID", Quote(IsOther(m, g) ? g.System! : m.GridSystem), "LABEL", Quote(g.Label), "DIR", Quote(g.Direction), "COORD", Number(g.Coordinate)], g.Extra);
                }
                foreach (var g in m.GeneralGrids ?? [])
                    yield return Line(["GENGRID", Quote(g.System), "LABEL", Quote(g.Label), "X1", Number(g.X1), "Y1", Number(g.Y1), "X2", Number(g.X2), "Y2", Number(g.Y2),
                        "VISIBLE", Quote(g.Visible ? "Yes" : "No"), "BUBBLELOC", Quote(g.BubbleAtEnd ? "End" : "Start")], g.Extra);
                // Reference planes, then reference points, after the grid lines as ETABS 23.2 writes them.
                foreach (var r in m.ReferencePlanes ?? [])
                    yield return Line(["REFERENCEPLANE", Quote(r.System), "Z", Number(r.Z), "VISIBLE", Quote(r.Visible ? "Yes" : "No"), "LABEL", Quote(r.Label)], r.Extra);
                foreach (var r in m.ReferencePoints ?? [])
                    yield return Line(["REFERENCEPOINT", Quote(r.System), "X", Number(r.X), "Y", Number(r.Y), "VISIBLE", Quote(r.Visible ? "Yes" : "No")], r.Extra);
                break;
            case S.Diaphragms:
                foreach (var d in m.Diaphragms) yield return Line(["DIAPHRAGM", Quote(d.Name), "TYPE", d.Type], d.Extra);
                break;
            case S.Materials:
                foreach (var x in m.Materials)
                    foreach (var line in leftOut is null || m.Target is not ("etabs" or "") ? x.Lines : TimeDependentText.Lines(m, x, leftOut)) yield return Line(["MATERIAL", Quote(x.Name)], line);
                break;
            case S.FrameSections:
                foreach (var f in m.FrameSections)
                    foreach (var line in Model.FrameTableShapes.Is(f.Shape) ? Model.FrameTableShapes.E2kLines(f, m) : f.Lines)
                        yield return Line(["FRAMESECTION", Quote(f.Name)], EtabsAssignText.RigidZone(f, PropertyDefs.FlangedLine(f, line), leftOut));
                foreach (var line in Model.FrameShapeText.After(m)) yield return Line(line);
                break;
            case S.SlabProperties:
                foreach (var line in DefinitionLines("SHELLPROP", m.ShellSections.Where(s => !s.IsWall && !IsDeck(s)))) yield return line;
                break;
            case S.DeckProperties:
                foreach (var line in DefinitionLines("SHELLPROP", m.ShellSections.Where(IsDeck))) yield return line;
                break;
            case S.WallProperties:
                foreach (var line in DefinitionLines("SHELLPROP", m.ShellSections.Where(s => s.IsWall))) yield return line;
                break;
            case S.Points:
                foreach (var p in m.Points)
                    yield return p.Below == 0 && p.Extra.Count == 0
                        ? Line(["POINT", Quote(p.Name), Number(p.X), Number(p.Y)])
                        : Line(["POINT", Quote(p.Name), Number(p.X), Number(p.Y), Number(p.Below)], p.Extra);
                break;
            case S.Lines:
                foreach (var l in m.Lines)
                    yield return Line(["LINE", Quote(l.Label), l.Kind.ToString().ToUpperInvariant(), Quote(l.PointI), Quote(l.PointJ), l.StoriesBelowI.ToString()], l.Extra);
                break;
            case S.Areas:
                foreach (var a in m.Areas)
                    yield return Line(
                        ["AREA", Quote(a.Label), a.Kind switch { AreaKind.Wall => "PANEL", AreaKind.Ramp => "RAMP", AreaKind.Null => "AREA", _ => "FLOOR" }, a.PointNames.Count.ToString()],
                        a.PointNames.Select(Quote), a.StoriesBelow.Select(o => o.ToString()), a.Extra);
                break;
            case S.LinkConnectivities:
                foreach (var k in m.Links ?? [])
                    yield return Line(["LINK", Quote(k.Label), "POINT1", Quote(k.StoryI), Quote(k.PointI), "POINT2", Quote(k.StoryJ), Quote(k.PointJ)], k.Extra);
                break;
            case S.LinkAssigns:
                foreach (var k in m.Links ?? [])
                {
                    if (k.Property is null && k.Angle == 0 && k.AssignExtra.Count == 0) continue;
                    var named = new List<string>();
                    if (k.Property is not null) named.AddRange(["PROPERTY", Quote(k.Property)]);
                    if (k.Angle != 0) named.AddRange(["ANG", Number(k.Angle)]);
                    foreach (var line in AssignLines(["LINKASSIGN", Quote(k.Label)], named, k.AssignExtra)) yield return line;
                }
                break;
            case S.LineCurves:
            case S.AreaCurves:
                foreach (var c in (m.Curves ?? []).Where(c => c.Kind == (heading == S.LineCurves ? "line" : "area")))
                {
                    string[] head = c.Kind == "line" ? ["LINECURVEDATA", Quote(c.Label), Quote(c.Story)] : ["AREACURVEDATA", Quote(c.Label), Quote(c.Story), "EDGENUM", c.Edge.ToString()];
                    yield return Line(head, ["CURVETYPE", Quote(c.Type), "NUMCURVEPTS", c.Points.Count.ToString()], c.Extra);
                    for (var i = 0; i < c.Points.Count; i++)
                        yield return Line(head, ["POINT", (i + 1).ToString(), "GLOBALX", Number(c.Points[i][0]), "GLOBALY", Number(c.Points[i][1]), "GLOBALZ", Number(c.Points[i][2])]);
                }
                break;
            case S.DimensionLines:
                foreach (var d in m.DimensionLines ?? [])
                    yield return d.DefaultSystem is not null
                        ? Line(["DIMLINE", "DEFAULTSYSTEM", d.DefaultSystem], d.Extra)
                        : Line(["DIMLINE", "GX1", Number(d.X1), "GY1", Number(d.Y1), "GX2", Number(d.X2), "GY2", Number(d.Y2),
                            "PX1", Number(d.DrawX1), "PY1", Number(d.DrawY1), "PX2", Number(d.DrawX2), "PY2", Number(d.DrawY2)], d.Extra);
                break;
            case S.DevelopedElevations:
                foreach (var e in m.DevelopedElevations ?? [])
                    yield return Line(["ELEVATION", Quote(e.Name), "PTCOORDS",
                        "\"" + (e.Points.Count == 0 ? " " : string.Join("    ", e.Points.Select(p => Number(p[0]) + "  " + Number(p[1])))) + "\""], e.Extra);
                break;
            case S.PointAssigns:
                foreach (var a in m.PointAssigns)
                    // A joint put on a story with nothing else assigned is a user joint, as ETABS writes it; without the
                    // line ETABS has no joint there at all (Engine's add_joints, Ahmed 2026-12-03: every edit reaches the program).
                    foreach (var line in AssignLines(["POINTASSIGN", Quote(a.Point), Quote(a.Story)],
                                 [.. Pair("RESTRAINT", a.Restraint), .. Pair("DIAPH", a.Diaphragm)], a.Restraint is null && a.Diaphragm is null && a.Extra.Count == 0 ? [["USERJOINT", "\"Yes\""]] : EtabsAssignText.Joint(a, a.Extra, leftOut)))
                        yield return line;
                break;
            case S.LineAssigns:
                foreach (var a in m.LineAssigns)
                {
                    foreach (var line in AssignLines(["LINEASSIGN", Quote(a.Label), Quote(a.Story)], [.. Pair("SECTION", a.Section)], EtabsAssignText.Frame(a, EtabsModifiers.ToEtabs(a.Extra, EtabsModifiers.Frame), leftOut, m.OpenedFrom?.Path.EndsWith(".edb", StringComparison.OrdinalIgnoreCase) == true)))
                        yield return line;
                    foreach (var b in a.Seconds ?? [])
                        foreach (var line in AssignLines(["LINEASSIGN", Quote(a.Label), Quote(a.Story)], [.. Pair("SECTION", b.Section)], EtabsModifiers.ToEtabs(b.Extra, EtabsModifiers.Frame)))
                            yield return line;
                }
                break;
            case S.AreaAssigns:
            {
                // A user mesh goes right under its area's assignment, as ETABS writes it.
                var meshes = (m.UserMeshes ?? []).ToLookup(u => (u.Label, u.Story));
                foreach (var a in m.AreaAssigns)
                {
                    foreach (var line in AssignLines(["AREAASSIGN", Quote(a.Label), Quote(a.Story)],
                                 [.. Pair("SECTION", a.Section), .. Pair("DIAPH", a.Diaphragm)], EtabsAssignText.Area(a, EtabsModifiers.ToEtabs(a.Extra, EtabsModifiers.Area), leftOut)))
                        yield return line;
                    foreach (var u in meshes[(a.Label, a.Story)])
                        foreach (var line in MeshLines(u)) yield return line;
                }
                // A mesh whose area has no assignment line any more is left out: ETABS has nothing to put it on.
                if (leftOut is not null) foreach (var a in m.AreaAssigns) foreach (var line in EtabsAssignText.EdgeReleases(a).Concat(WallHingeBars.Text(a, a.Tables?.ContainsKey(WallHingeBars.Table) == true ? GeneratedHinges.Length(m, a.Label) : null))) yield return line;
                break;
            }
            case S.LoadPatterns:
                foreach (var p in m.LoadPatterns)
                    yield return Line(["LOADPATTERN", Quote(p.Name), "TYPE", Quote(p.Type), "SELFWEIGHT", Number(p.SelfWeight)], p.Extra);
                break;
            case S.PointLoads:
                foreach (var l in m.PointLoads) yield return Line(["POINTLOAD", Quote(l.Object), Quote(l.Story)], l.Tokens);
                break;
            case S.FrameLoads:
                foreach (var l in m.LineLoads) yield return Line(["LINELOAD", Quote(l.Object), Quote(l.Story)], l.Tokens);
                break;
            case S.ShellLoads:
                foreach (var l in m.AreaLoads) yield return Line(["AREALOAD", Quote(l.Object), Quote(l.Story)], l.Tokens);
                break;
            case S.LoadCases:
                foreach (var c in m.LoadCases)
                    foreach (var line in c.Lines) yield return Line(["LOADCASE", Quote(c.Name)], m.Target is "etabs" or "" ? EtabsAssignText.CaseForText(line) : line);
                break;
            case S.Combos:
                // ETABS 23.2 writes its user combinations only: a default design combination (Auto) is not a COMBO line
                // (field/reference-forms/etabs/Define/Combos/notes.md); it goes in through ETABS's table instead.
                foreach (var c in m.Combos.Where(c => !c.Auto))
                    foreach (var line in c.Lines) yield return Line(["COMBO", Quote(c.Name)], line);
                break;
        }
    }

    private static IEnumerable<string> MeshLines(UserMesh u)
    {
        string[] head = ["AREAUSERMESH", Quote(u.Label), Quote(u.Story)];
        yield return Line(head, ["NUMPOINTS", u.Points.Count.ToString(), "NUMQUADS", u.Quads.Count.ToString()], u.Extra);
        for (var i = 0; i < u.Points.Count; i++)
            yield return Line(head, ["POINT", (i + 1).ToString(), Number(u.Points[i][0]), Number(u.Points[i][1]), Number(u.Points[i][2])]);
        for (var i = 0; i < u.Quads.Count; i++)
            yield return Line(head, ["QUAD", (i + 1).ToString(), .. u.Quads[i].Select(q => q.ToString())]);
    }

    /// <summary>A grid line of one of the model's other grid systems (one that is still in the model).</summary>
    private static bool IsOther(StructuralModel m, GridLine g) =>
        g.System is { Length: > 0 } s && s != m.GridSystem && m.MoreGridSystems.Exists(x => x.Name == s);

    private static bool IsDeck(ShellSection s) => string.Equals(s.Get("PROPTYPE"), "Deck", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> Pair(string key, string? value) => value is null ? [] : [key, Quote(value)];

    private static IEnumerable<string> DefinitionLines(string keyword, IEnumerable<Definition> items)
    {
        foreach (var item in items)
            foreach (var line in item.Lines)
                yield return Line([keyword, Quote(item.Name)], line);
    }

    private static IEnumerable<string> AssignLines(string[] head, List<string> named, List<List<string>> extra)
    {
        if (named.Count == 0 && extra.Count == 0) yield break;
        yield return Line(head, named, extra.Count > 0 ? extra[0] : []);
        foreach (var more in extra.Skip(1)) yield return Line(head, more);
    }
}
