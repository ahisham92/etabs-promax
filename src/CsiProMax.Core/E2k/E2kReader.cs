using CsiProMax.Model;
using static CsiProMax.E2k.E2kText;
using S = CsiProMax.E2k.E2kSections;

namespace CsiProMax.E2k;

/// <summary>Reads an ETABS text file (.e2k or .$et, File > Export > ETABS .e2k Text File) into a <see cref="StructuralModel"/>.
/// What this version doesn't understand is kept as read, so writing the model back loses nothing.</summary>
public static class E2kReader
{
    public static StructuralModel ReadFile(string path) => Read(File.ReadAllText(path));

    public static StructuralModel Read(string text)
    {
        var model = new StructuralModel { GridSystemExtra = [] };
        var storiesTopFirst = new List<Story>();
        var heading = "";
        var previous = "";
        RawSection? raw = null;
        var sawHeading = false;
        var state = new ReadState();
        var panels = new List<string>(); // slab panels and support lines (PanelsKept), put in once the stories are read

        foreach (var fullLine in text.Split('\n'))
        {
            var line = fullLine.TrimEnd('\r', ' ', '\t');
            if (line.TrimStart().StartsWith('$'))
            {
                var name = line.TrimStart()[1..].Trim();
                if (name.StartsWith("File ", StringComparison.OrdinalIgnoreCase) && !sawHeading) continue;
                if (name.StartsWith(PanelsKept.Mark, StringComparison.Ordinal)) { panels.Add(name); continue; }
                sawHeading = true;
                if (heading.Length > 0) previous = heading;
                heading = S.Canonical(name);
                raw = null;
                if (heading == S.End) break;
                if (S.IsKnown(heading)) model.SourceHeadings.Add(heading);
                else
                {
                    raw = new RawSection { Heading = heading, After = previous };
                    model.Passthrough.Add(raw);
                }
                continue;
            }
            if (line.Trim().Length == 0) continue;
            if (raw is not null) { raw.Lines.Add(line); continue; }
            if (heading.Length == 0) continue;
            // A line this version cannot make sense of (a newer ETABS's form of it) is kept as read, never the whole file refused.
            bool understood;
            try { understood = ReadLine(model, storiesTopFirst, line, state); }
            catch (E2kFormatException) { understood = false; }
            if (!understood)
            {
                if (!model.UnparsedLines.TryGetValue(heading, out var list)) model.UnparsedLines[heading] = list = [];
                list.Add(line);
            }
        }

        if (!sawHeading) throw new E2kFormatException("This is not an ETABS text file: it has no '$' section headings.");
        // A null area that is an opening (AREAASSIGN ... OPENING "Yes") stays the line it was: the slab openings
        // (SlabDefs.Openings) keep it so. The others (cladding) are null area objects.
        foreach (var (label, nullLine) in state.NullAreas)
            if (model.AreaAssigns.Any(a => a.Label == label && SlabDefs.IsOpening(a)))
            {
                model.Areas.RemoveAll(a => a.Label == label && a.Kind == AreaKind.Null);
                if (!model.UnparsedLines.TryGetValue(S.Areas, out var kept)) model.UnparsedLines[S.Areas] = kept = [];
                kept.Add(nullLine);
            }
        FrameShapeText.TakeBlocks(model);
        SlabDefs.FromEtabs(model);
        storiesTopFirst.Reverse();
        model.Stories = storiesTopFirst;
        if (model.Stories.Count > 0 && model.Stories[0].Height != 0)
            model.Stories.Insert(0, new Story { Name = "Base" });
        Towers.Read(model);
        PanelObjectsText.Take(model); // strain gauges
        SoilText.Take(model); // soil profiles and column footings
        foreach (var m in model.Materials) TimeDependentText.Take(m);
        ProgramFiles.WallAcceptance.Take(model); // pier and spandrel force acceptance criteria
        foreach (var line in panels) PanelsKept.TakeLine(model, line);
        if (panels.Count > 0) PanelsKept.DropWords(model);
        if (model.UnparsedLines.TryGetValue(S.Controls, out var controls)) for (var i = 0; i < controls.Count; i++) controls[i] = EtabsAssignText.Reduction(controls[i], true);
        return model;
    }

    private static bool ReadLine(StructuralModel model, List<Story> stories, string line, ReadState state)
    {
        var t = Tokenize(line);
        if (t.Count == 0) return true;
        var rest = t.Skip(1).ToList();
        string Name(int index) => index < rest.Count ? Unquote(rest[index]) : throw new E2kFormatException($"A name is missing in: {line.Trim()}");

        switch (t[0])
        {
            case "PROGRAM":
                model.ProgramVersion = Value(rest, "VERSION") ?? model.ProgramVersion;
                return true;
            case "UNITS" when rest.Count >= 2:
                model.Units = new Units
                {
                    Force = Unquote(rest[0]), Length = Unquote(rest[1]),
                    Temperature = rest.Count > 2 ? Unquote(rest[2]) : "C",
                };
                return true;
            case "TITLE2":   // the name of the model; TITLE1 (the company) is kept as read
                model.Title = Name(0);
                return true;
            case "TOWER":
                (model.Towers ??= []).Add(new TowerDef { Name = Name(0), Extra = rest.Skip(1).ToList() });
                return true;
            case "STORY":
            {
                var extra = rest.Skip(1).ToList();
                var height = Take(extra, "HEIGHT");
                var elevation = Take(extra, "ELEV");
                stories.Add(new Story
                {
                    Name = Name(0),
                    Height = height is null ? 0 : ToNumber(height, line),
                    Elevation = elevation is null ? 0 : ToNumber(elevation, line),
                    Extra = extra,
                });
                return true;
            }
            case "GRIDSYSTEM":
                // ETABS keeps any number of grid systems: the first is the model's, the others are kept with their lines.
                if (!state.SawGridSystem)
                {
                    state.SawGridSystem = true;
                    model.GridSystem = Name(0);
                    model.GridSystemExtra = rest.Skip(1).ToList();
                }
                else model.MoreGridSystems.Add(new GridSystemDef { Name = Name(0), Extra = rest.Skip(1).ToList() });
                return true;
            case "GRID":
            {
                var extra = rest.Skip(1).ToList();
                var label = Take(extra, "LABEL"); var dir = Take(extra, "DIR"); var coord = Take(extra, "COORD");
                if (label is null || dir is null || !TryNumber(coord, out var at)) return false;
                var system = rest.Count > 0 ? Unquote(rest[0]) : "";
                model.Grids.Add(new GridLine
                {
                    Label = label, Direction = dir, Coordinate = at, Extra = extra,
                    System = state.SawGridSystem && system != model.GridSystem ? system : null,
                });
                return true;
            }
            case "DIAPHRAGM":
            {
                var extra = rest.Skip(1).ToList();
                var type = Take(extra, "TYPE");
                model.Diaphragms.Add(new Diaphragm { Name = Name(0), Type = type ?? "RIGID", Extra = extra });
                return true;
            }
            case "MATERIAL":
                Definition(model.Materials, Name(0)).Lines.Add(rest.Skip(1).ToList());
                return true;
            case "FRAMESECTION" when rest.Count > 2 && rest[1] == "EMBEDDEDSECTION" && FrameShapeText.Take(model, t[0], rest):
            case "BUILTUPISECTION" or "CASTELLATEDSECTION" or "CELLULARSECTION" or "CUSTOMSTEELJOIST" when FrameShapeText.Take(model, t[0], rest):
                return true;
            case "FRAMESECTION":
                var frame = Definition(model.FrameSections, Name(0));
                frame.Lines.Add(rest.Skip(1).ToList());
                PropertyDefs.TakeFlangedWords(frame);
                FrameShapeText.Take(model, t[0], rest);
                return true;
            case "SHELLPROP":
                var shell = Definition(model.ShellSections, Name(0));
                shell.Lines.Add(rest.Skip(1).ToList());
                PropertyDefs.OwnWords(shell);
                return true;
            case "POINT" when rest.Count >= 3:
            {
                // The third number (how far below the story) is optional; anything after it is kept as read.
                var below = rest.Count > 3 && !IsQuoted(rest[3]) && TryNumber(rest[3], out var z);
                model.Points.Add(new PlanPoint
                {
                    Name = Name(0), X = ToNumber(rest[1], line), Y = ToNumber(rest[2], line),
                    Below = below ? ToNumber(rest[3], line) : 0,
                    Extra = rest.Skip(below ? 4 : 3).ToList(),
                });
                return true;
            }
            case "LINE" when rest.Count >= 5:
            {
                if (!Enum.TryParse<LineKind>(rest[1], true, out var kind) || !Enum.IsDefined(kind)) return false;
                model.Lines.Add(new LineObject
                {
                    Label = Name(0), Kind = kind, PointI = Name(2), PointJ = Name(3), StoriesBelowI = (int)ToNumber(rest[4], line),
                    Extra = rest.Skip(5).ToList(),
                });
                return true;
            }
            case "AREA" when rest.Count >= 3:
            {
                AreaKind kind;
                switch (rest[1].ToUpperInvariant())
                {
                    case "FLOOR": kind = AreaKind.Floor; break;
                    case "PANEL": kind = AreaKind.Wall; break;
                    case "RAMP": kind = AreaKind.Ramp; break;
                    case "AREA": kind = AreaKind.Null; break;
                    default: return false;
                }
                var count = (int)ToNumber(rest[2], line);
                if (rest.Count < 3 + 2 * count) throw new E2kFormatException($"An area needs {count} points and {count} story offsets: {line.Trim()}");
                if (kind == AreaKind.Null) state.NullAreas[Name(0)] = line;
                model.Areas.Add(new AreaObject
                {
                    Label = Name(0), Kind = kind,
                    PointNames = rest.Skip(3).Take(count).Select(Unquote).ToList(),
                    StoriesBelow = rest.Skip(3 + count).Take(count).Select(o => (int)ToNumber(o, line)).ToList(),
                    Extra = rest.Skip(3 + 2 * count).ToList(),
                });
                return true;
            }
            case "POINTASSIGN" when rest.Count >= 2:
            {
                var extra = rest.Skip(2).ToList();
                if (!state.PointAssigns.TryGetValue((Name(0), Name(1)), out var assign))
                {
                    model.PointAssigns.Add(assign = new PointAssign { Point = Name(0), Story = Name(1) });
                    state.PointAssigns[(Name(0), Name(1))] = assign;
                }
                assign.Restraint = Take(extra, "RESTRAINT") ?? assign.Restraint;
                assign.Diaphragm = Take(extra, "DIAPH") ?? assign.Diaphragm;
                if (extra.Count > 0) assign.Extra.Add(extra);
                return true;
            }
            case "LINEASSIGN" when rest.Count >= 2:
            {
                var extra = rest.Skip(2).ToList();
                if (!state.LineAssigns.TryGetValue((Name(0), Name(1)), out var assign))
                {
                    model.LineAssigns.Add(assign = new LineAssign { Label = Name(0), Story = Name(1) });
                    state.LineAssigns[(Name(0), Name(1))] = assign;
                }
                // A second SECTION for the same line and story is a second frame on it, not a change of the first (ETABS 23.2's
                // FP1); the lines after it without a section are its own.
                var section = Take(extra, "SECTION");
                if (section is not null && assign.Section is not null) (assign.Seconds ??= []).Add(new SecondFrame { Section = section });
                else assign.Section = section ?? assign.Section;
                EtabsModifiers.FromEtabs(extra, EtabsModifiers.Frame);
                if (extra.Count > 0) (assign.Seconds is { } more ? more[^1].Extra : assign.Extra).Add(extra);
                return true;
            }
            case "AREAASSIGN" when rest.Count >= 2:
            {
                var extra = rest.Skip(2).ToList();
                if (!state.AreaAssigns.TryGetValue((Name(0), Name(1)), out var assign))
                {
                    model.AreaAssigns.Add(assign = new AreaAssign { Label = Name(0), Story = Name(1) });
                    state.AreaAssigns[(Name(0), Name(1))] = assign;
                }
                assign.Section = Take(extra, "SECTION") ?? assign.Section;
                EtabsModifiers.FromEtabs(extra, EtabsModifiers.Area);
                assign.Diaphragm = Take(extra, "DIAPH") ?? assign.Diaphragm;
                if (extra.Count > 0) assign.Extra.Add(extra);
                return true;
            }
            case "AREAWALLHINGEREINF" when rest.Count >= 4 && state.AreaAssigns.TryGetValue((Name(0), Name(1)), out var hinged):
                return WallHingeBars.Take(hinged, [.. rest.Skip(2)], GeneratedHinges.Length(model, Name(0)));
            case "REFERENCEPLANE" when rest.Count >= 1:
            {
                var extra = rest.Skip(1).ToList();
                var z = Take(extra, "Z"); var vis = Take(extra, "VISIBLE"); var label = Take(extra, "LABEL");
                (model.ReferencePlanes ??= []).Add(new ReferencePlane
                {
                    System = Name(0), Z = z is null ? 0 : ToNumber(z, line), Visible = vis is null || Yes(vis), Label = label ?? "", Extra = extra,
                });
                return true;
            }
            case "GENGRID" when rest.Count >= 1:
            {
                var extra = rest.Skip(1).ToList();
                double At(string key) => Take(extra, key) is { } v ? ToNumber(v, line) : 0;
                var label = Take(extra, "LABEL"); var vis = Take(extra, "VISIBLE"); var bubble = Take(extra, "BUBBLELOC");
                (model.GeneralGrids ??= []).Add(new GeneralGridLine
                {
                    System = Name(0), Label = label ?? "", X1 = At("X1"), Y1 = At("Y1"), X2 = At("X2"), Y2 = At("Y2"),
                    Visible = vis is null || Yes(vis), BubbleAtEnd = !string.Equals(bubble, "Start", StringComparison.OrdinalIgnoreCase), Extra = extra,
                });
                return true;
            }
            case "REFERENCEPOINT" when rest.Count >= 1:
            {
                var extra = rest.Skip(1).ToList();
                var x = Take(extra, "X"); var y = Take(extra, "Y"); var vis = Take(extra, "VISIBLE");
                (model.ReferencePoints ??= []).Add(new ReferencePoint
                {
                    System = Name(0), X = x is null ? 0 : ToNumber(x, line), Y = y is null ? 0 : ToNumber(y, line), Visible = vis is null || Yes(vis), Extra = extra,
                });
                return true;
            }
            case "LINK" when rest.Count >= 7 && rest[1] == "POINT1" && rest[4] == "POINT2":
            {
                var k = new LinkObject { Label = Name(0), StoryI = Name(2), PointI = Name(3), StoryJ = Name(5), PointJ = Name(6), Extra = rest.Skip(7).ToList() };
                (model.Links ??= []).Add(k);
                state.Links[k.Label] = k;
                return true;
            }
            case "LINKASSIGN" when rest.Count >= 1:
            {
                if (!state.Links.TryGetValue(Name(0), out var k)) return false;
                var extra = rest.Skip(1).ToList();
                k.Property = Take(extra, "PROPERTY") ?? k.Property;
                if (Take(extra, "ANG") is { } ang) k.Angle = ToNumber(ang, line);
                if (extra.Count > 0) k.AssignExtra.Add(extra);
                return true;
            }
            case "LINECURVEDATA" or "AREACURVEDATA" when rest.Count >= 4:
            {
                var area = t[0] == "AREACURVEDATA";
                var at = 2;
                var edge = 0;
                if (area)
                {
                    if (rest[2] != "EDGENUM" || rest.Count < 6) return false;
                    edge = (int)ToNumber(rest[3], line); at = 4;
                }
                var key = (area ? "area" : "line", Name(0), Name(1), edge);
                var tail = rest.Skip(at).ToList();
                if (tail[0] == "CURVETYPE")
                {
                    var type = Take(tail, "CURVETYPE") ?? ""; type = SapCurve.Type(type) ?? type; Take(tail, "NUMCURVEPTS");
                    var c = new CurveData { Kind = key.Item1, Label = key.Item2, Story = key.Item3, Edge = edge, Type = type, Extra = tail };
                    (model.Curves ??= []).Add(c);
                    state.Curves[key] = c;
                    return true;
                }
                if (tail[0] == "POINT" && state.Curves.TryGetValue(key, out var curve))
                {
                    var gx = Value(tail, "GLOBALX"); var gy = Value(tail, "GLOBALY"); var gz = Value(tail, "GLOBALZ");
                    if (gx is null || gy is null || gz is null || tail.Count != 8) return false;
                    curve.Points.Add([ToNumber(gx, line), ToNumber(gy, line), ToNumber(gz, line)]);
                    return true;
                }
                return false;
            }
            case "AREAUSERMESH" when rest.Count >= 4:
            {
                var key = (Name(0), Name(1));
                var tail = rest.Skip(2).ToList();
                if (tail[0] == "NUMPOINTS")
                {
                    Take(tail, "NUMPOINTS"); Take(tail, "NUMQUADS");
                    var u = new UserMesh { Label = key.Item1, Story = key.Item2, Extra = tail };
                    (model.UserMeshes ??= []).Add(u);
                    state.Meshes[key] = u;
                    return true;
                }
                if (!state.Meshes.TryGetValue(key, out var mesh)) return false;
                if (tail[0] == "POINT" && tail.Count == 5 && (int)ToNumber(tail[1], line) == mesh.Points.Count + 1)
                {
                    mesh.Points.Add([ToNumber(tail[2], line), ToNumber(tail[3], line), ToNumber(tail[4], line)]);
                    return true;
                }
                if (tail[0] == "QUAD" && tail.Count == 6 && (int)ToNumber(tail[1], line) == mesh.Quads.Count + 1)
                {
                    mesh.Quads.Add([.. tail.Skip(2).Select(q => (int)ToNumber(q, line))]);
                    return true;
                }
                return false;
            }
            case "DIMLINE" when rest.Count >= 2:
            {
                if (rest[0] == "DEFAULTSYSTEM")
                {
                    (model.DimensionLines ??= []).Add(new DimensionLine { DefaultSystem = Unquote(rest[1]), Extra = rest.Skip(2).ToList() });
                    return true;
                }
                var extra = rest.ToList();
                double N(string k) => Take(extra, k) is { } v ? ToNumber(v, line) : throw new E2kFormatException($"{k} is missing in: {line.Trim()}");
                var d = new DimensionLine { X1 = N("GX1"), Y1 = N("GY1"), X2 = N("GX2"), Y2 = N("GY2"), DrawX1 = N("PX1"), DrawY1 = N("PY1"), DrawX2 = N("PX2"), DrawY2 = N("PY2") };
                d.Extra = extra;
                (model.DimensionLines ??= []).Add(d);
                return true;
            }
            case "ELEVATION" when rest.Count >= 3 && rest[1] == "PTCOORDS":
            {
                var nums = Unquote(rest[2]).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(v => ToNumber(v, line)).ToList();
                if (nums.Count % 2 != 0) return false;
                (model.DevelopedElevations ??= []).Add(new DevelopedElevation
                {
                    Name = Name(0), Points = Enumerable.Range(0, nums.Count / 2).Select(i => new[] { nums[2 * i], nums[2 * i + 1] }).ToList(), Extra = rest.Skip(3).ToList(),
                });
                return true;
            }
            case "LOADPATTERN":
            {
                var extra = rest.Skip(1).ToList();
                var type = Take(extra, "TYPE"); var self = Take(extra, "SELFWEIGHT");
                model.LoadPatterns.Add(new LoadPattern
                {
                    Name = Name(0), Type = type ?? "Other", SelfWeight = self is null ? 0 : ToNumber(self, line), Extra = extra,
                });
                return true;
            }
            case "POINTLOAD" when rest.Count >= 2:
                model.PointLoads.Add(new PointLoad { Object = Name(0), Story = Name(1), Tokens = rest.Skip(2).ToList() });
                return true;
            case "LINELOAD" when rest.Count >= 2:
                model.LineLoads.Add(new LineLoad { Object = Name(0), Story = Name(1), Tokens = rest.Skip(2).ToList() });
                return true;
            case "AREALOAD" when rest.Count >= 2:
                model.AreaLoads.Add(new AreaLoad { Object = Name(0), Story = Name(1), Tokens = rest.Skip(2).ToList() });
                return true;
            case "LOADCASE":
            {
                var item = model.LoadCases.Count > 0 && model.LoadCases[^1].Name == Name(0) ? model.LoadCases[^1] : model.LoadCases.Find(c => c.Name == Name(0));
                if (item is null) model.LoadCases.Add(item = new LoadCase { Name = Name(0) });
                item.Lines.Add(EtabsAssignText.CaseFromText(rest.Skip(1).ToList()));
                return true;
            }
            case "COMBO":
            {
                var item = model.Combos.Count > 0 && model.Combos[^1].Name == Name(0) ? model.Combos[^1] : model.Combos.Find(c => c.Name == Name(0));
                if (item is null) model.Combos.Add(item = new LoadCombo { Name = Name(0) });
                item.Lines.Add(rest.Skip(1).ToList());
                return true;
            }
            default:
                return false;
        }
    }

    /// <summary>What one read keeps between lines: whether the first grid system was read, and each object's assignment by
    /// (name, story), so a model of many thousand objects reads in one pass.</summary>
    private sealed class ReadState
    {
        public bool SawGridSystem;
        public readonly Dictionary<(string, string), PointAssign> PointAssigns = [];
        public readonly Dictionary<(string, string), LineAssign> LineAssigns = [];
        public readonly Dictionary<(string, string), AreaAssign> AreaAssigns = [];
        public readonly Dictionary<string, LinkObject> Links = [];
        /// <summary>Null areas (AREA "A1" AREA ...) as read, by label.</summary>
        public readonly Dictionary<string, string> NullAreas = [];
        public readonly Dictionary<(string, string, string, int), CurveData> Curves = [];
        public readonly Dictionary<(string, string), UserMesh> Meshes = [];
    }

    private static bool Yes(string v) => v.Equals("Yes", StringComparison.OrdinalIgnoreCase);

    private static T Definition<T>(List<T> list, string name) where T : Definition, new()
    {
        // A definition's lines follow each other in the file: the last one read is almost always the one.
        var item = list.Count > 0 && list[^1].Name == name ? list[^1] : list.Find(d => d.Name == name);
        if (item is null) list.Add(item = new T { Name = name });
        return item;
    }
}
