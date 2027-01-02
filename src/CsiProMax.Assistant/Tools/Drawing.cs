using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Tools;

/// <summary>What a link can say for drawing the model the way an engineer expects to see it. Optional: a link without it is asked the general way.</summary>
public interface IModelDrawing
{
    IReadOnlyList<GridRow> Grids();
    /// <summary>Frame sections whose size is known: depth (along local 3) and width (along local 2). Circles have width 0.
    /// Steel shapes may add flange and web thickness, and any section its material.</summary>
    IReadOnlyList<SectionSize> FrameSizes();
    /// <summary>Slab and wall sections with their thickness.</summary>
    IReadOnlyList<(string Name, double Thickness)> AreaSizes();
    IReadOnlyList<SupportRow> Supports();
}

/// <param name="Direction">"X": a line at x = Coordinate. "Y": a line at y = Coordinate.</param>
public sealed record GridRow(string Label, string Direction, double Coordinate, string? Tower = null);
public sealed record SectionSize(string Name, string Shape, double Depth, double Width, double Flange = 0, double Web = 0, string Material = "", double Gap = 0);
public sealed record SupportRow(double X, double Y, double Z, bool[] Restraint, string? Tower = null);

/// <summary>
/// Grid lines, section sizes and supports for the view. From the link itself when it knows them (the Modeler);
/// otherwise from the CSI program's tables and calls, each tried on its own and left out when it does not answer.
/// </summary>
public static class Drawing
{
    public const int MostSupports = 2000, MostSections = 400;

    /// <param name="assign">Whether the assignments of every object come along (LiveView sends those itself).</param>
    public static void AddTo(JsonObject model, ICsiLink e, IReadOnlyList<PointRow> points, bool assign = true)
    {
        var own = e as IModelDrawing;
        var grids = Try(() => own?.Grids() ?? GridsFromTables(e));
        var sizes = Try(() => own?.FrameSizes() ?? FrameSizesFromProgram(e));
        var slabs = Try(() => own?.AreaSizes() ?? []);
        var supports = Try(() => own?.Supports() ?? SupportsAtBase(e, points));
        if (grids is { Count: > 0 })
            model["grids"] = new JsonArray(grids.Select(g => (JsonNode)(g.Tower is null ? new JsonArray(g.Label, g.Direction, R(g.Coordinate)) : new JsonArray(g.Label, g.Direction, R(g.Coordinate), g.Tower))).ToArray()); // the tower last, with several: a hidden one's lines go too
        if (sizes is { Count: > 0 })
        {
            // [shape, depth, width] and, for steel shapes, flange and web thickness, and what stands between two angles or channels, or a fillet's radius: the Viewer draws the true outline.
            model["frame_sizes"] = new JsonObject(sizes.DistinctBy(s => s.Name).Select(s => KeyValuePair.Create(s.Name, (JsonNode?)(s.Flange > 0 || s.Web > 0
                ? s.Gap > 0 ? new JsonArray(s.Shape, R(s.Depth), R(s.Width), R(s.Flange), R(s.Web), R(s.Gap)) : new JsonArray(s.Shape, R(s.Depth), R(s.Width), R(s.Flange), R(s.Web))
                : new JsonArray(s.Shape, R(s.Depth), R(s.Width))))));
            var materials = sizes.Where(s => s.Material.Length > 0).DistinctBy(s => s.Name).ToList();
            if (materials.Count > 0)
                model["section_materials"] = new JsonObject(materials.Select(s => KeyValuePair.Create(s.Name, (JsonNode?)JsonValue.Create(s.Material))));
        }
        if (slabs is { Count: > 0 })
            model["area_sizes"] = new JsonObject(slabs.DistinctBy(s => s.Name).Select(s => KeyValuePair.Create(s.Name, (JsonNode?)JsonValue.Create(R(s.Thickness)))));
        // Post-tensioning tendons in 3D and design strips in plan, as the programs draw them over the slab.
        var tendons = Try(() => e is OfflineEtabs o ? o.Model is var mm ? CsiProMax.Model.SlabDefs.Tendons(mm).Select(t => (t.Name, t.Story, t.Shape(), Plan: (List<double[]>?)t.Plan)).ToList() : null : TendonsFromTables(e).Select(t => (t.Name, t.Story, t.Item3, Plan: (List<double[]>?)null)).ToList());
        if (tendons is { Count: > 0 })
            model["tendons"] = new JsonArray(tendons.Take(MostSupports).Select(t => (JsonNode)new JsonArray(t.Name, t.Story,
                new JsonArray(t.Item3.Select(p => (JsonNode)new JsonArray(R(p[0]), R(p[1]), R(p[2]))).ToArray()),
                new JsonArray((t.Plan ?? []).Select(p => (JsonNode)new JsonArray(R(p[0]), R(p[1]))).ToArray()))).ToArray()); // the points it was drawn by, for Reshape
        // SAP2000's cables, tendons, solids and links of a model opened from a .s2k (kept as its tables): [kind, name, [[x, y, z], ...], [its groups]].
        var others = Try(() => e is OfflineEtabs oo ? CsiProMax.Model.SapOtherObjects.List(oo.Model) : null);
        var held = others is { Count: > 0 } && e is OfflineEtabs og ? CsiProMax.Model.GroupDefs.Groups(og.Model).SelectMany(g => g.Members.Select(x => (x.Type, x.Label, g.Name))).ToLookup(x => (x.Type, x.Label), x => x.Name) : null;
        if (others is { Count: > 0 })
            model["sap_objects"] = new JsonArray(others.Select(x => (JsonNode)new JsonArray(x.Kind, x.Name, new JsonArray(x.Points.Select(p => (JsonNode)new JsonArray(R(p[0]), R(p[1]), R(p[2]))).ToArray()), new JsonArray((held?[(x.Kind.ToUpperInvariant(), x.Name)] ?? []).Select(g => (JsonNode)g).ToArray()))).ToArray());
        var strips = Try(() => e is OfflineEtabs o ? o.Model is var mm ? CsiProMax.Model.SlabDefs.Strips(mm).Select(s => (s.Name, s.Layer, s.WidthLeft, s.WidthRight, Z: StripZ(mm, s.Story), s.Plan, s.AtEndLeft, s.AtEndRight)).ToList() : null : null);
        if (strips is { Count: > 0 })
            model["strips"] = new JsonArray(strips.Select(s => (JsonNode)new JsonArray(s.Name, s.Layer, R(s.WidthLeft), R(s.WidthRight),
                new JsonArray(s.Plan.Select(p => (JsonNode)new JsonArray(R(p[0]), R(p[1]), R(s.Z))).ToArray()), R(s.AtEndLeft), R(s.AtEndRight))).ToArray());
        var openings = Try(() => e is OfflineEtabs o ? o.Model is var mm ? CsiProMax.Model.SlabDefs.Openings(mm).Select(x => (x.Name, Z: StripZ(mm, x.Story), x.Plan)).ToList() : null : null);
        if (openings is { Count: > 0 })
            model["openings"] = new JsonArray(openings.Select(x => (JsonNode)new JsonArray(x.Name, new JsonArray(x.Plan.Select(p => (JsonNode)new JsonArray(R(p[0]), R(p[1]), R(x.Z))).ToArray()))).ToArray());
        // Slab line releases (on their null lines) and slab rebar bands: [name, [[x, y, z], [x, y, z]], what].
        var slabLines = Try(() => e is OfflineEtabs o2 ? o2.Model is var m2 ? CsiProMax.Model.SlabDefs.LineReleases(m2).Select(r => (r, l: CsiProMax.Model.SlabDefs.NullLines(m2).Find(x => x.Name == r.Line)))
            .Where(x => x.l is not null).Select(x => (JsonNode)new JsonArray(x.r.Line, new JsonArray(new JsonArray(R(x.l!.I[0]), R(x.l.I[1]), R(StripZ(m2, x.l.Story))), new JsonArray(R(x.l.J[0]), R(x.l.J[1]), R(StripZ(m2, x.l.Story)))),
                string.Join(" ", new[] { (x.r.ShearLeft, "VL"), (x.r.MomentLeft, "ML"), (x.r.ShearRight, "VR"), (x.r.MomentRight, "MR") }.Where(k => k.Item1).Select(k => k.Item2))))
            .Concat(CsiProMax.Model.SlabDefs.SlabRebars(m2).Select(b => (JsonNode)new JsonArray(b.Name, new JsonArray(new JsonArray(R(b.From[0]), R(b.From[1]), R(StripZ(m2, b.Story))), new JsonArray(R(b.To[0]), R(b.To[1]), R(StripZ(m2, b.Story)))),
                "rebar", R(b.WidthLeft), R(b.WidthRight)))).ToList() : null : null);
        if (slabLines is { Count: > 0 }) model["slab_lines"] = new JsonArray(slabLines.ToArray());
        // ETABS's other objects, from the Engine's own model: link objects [name, property, [x, y, z], [x, y, z]]; curved
        // beams and floor edges [object, "line" | "area", edge, [[x, y, z], ...]] along the curve; reference points
        // [x, y], planes [label, z]; dimension lines [x1, y1, x2, y2, drawn x1, y1, x2, y2]; developed elevations [name, [[x, y], ...]];
        // user meshes [object, [[x, y, z], ...], [[n1, n2, n3, n4], ...]] (point numbers from 1), for the views' Shell User Mesh.
        if (e is OfflineEtabs oe)
        {
            var mo = oe.Model;
            var links = Try(() => CsiProMax.Model.EtabsObjects.Links(mo).Select(k => (k, ends: CsiProMax.Model.EtabsObjects.Ends(mo, k))).Where(x => x.ends is not null).ToList());
            if (links is { Count: > 0 })
                model["links"] = new JsonArray(links.Select(x => (JsonNode)new JsonArray(x.k.Label, x.k.Property ?? "", P3(x.ends!.Value.I), P3(x.ends.Value.J), R(x.k.Angle))).ToArray());
            if (mo.Curves is { Count: > 0 } curves)
                model["curves"] = new JsonArray(curves.Select(c => (JsonNode)new JsonArray(c.Label + "@" + c.Story, c.Kind, c.Edge, c.Type,
                    new JsonArray(CsiProMax.Model.EtabsObjects.Polyline(c).Select(P3).ToArray()))).ToArray());
            // Grid lines at an angle [label, x1, y1, x2, y2, bubble at the end, shown], in the model's axes: each system's
            // own origin and rotation taken in (Ahmed 2026-12-23).
            if (mo.GeneralGrids is { Count: > 0 } gg)
                model["general_grids"] = new JsonArray(gg.Select(g =>
                {
                    var words = g.System == mo.GridSystem ? mo.GridSystemExtra : mo.MoreGridSystems.Find(s => s.Name == g.System)?.Extra ?? [];
                    double Word(string key) => CsiProMax.E2k.E2kText.TryNumber(CsiProMax.Model.StoryGridOptions.Get(words, key), out var v) ? v : 0;
                    var (sin, cos) = Math.SinCos(Word("RZ") * Math.PI / 180);
                    double X(double x, double y) => R(Word("UX") + x * cos - y * sin);
                    double Y(double x, double y) => R(Word("UY") + x * sin + y * cos);
                    return (JsonNode)new JsonArray(g.Label, X(g.X1, g.Y1), Y(g.X1, g.Y1), X(g.X2, g.Y2), Y(g.X2, g.Y2), g.BubbleAtEnd, g.Visible);
                }).ToArray());
            // Strain gauges, slab panels, support lines and slab rebar [kind, name, story, points, layer] (Ahmed 2026-12-23).
            var panels = CsiProMax.Model.PanelObjects.Kinds.SelectMany(k => CsiProMax.Model.PanelObjects.All(mo, k).Select(o => (JsonNode)new JsonArray(k.Key, o.Name, o.Story, new JsonArray(o.Points.Select(P3).ToArray()), k.Key == "support_line" ? o.Layer : "")))
                .Concat(CsiProMax.Model.SlabDefs.SlabRebars(mo).Where(b => mo.StoryIndex(b.Story) > 0).Select(b => (JsonNode)new JsonArray("slab_rebar", b.Name, b.Story,
                    new JsonArray(P3([b.From[0], b.From[1], mo.Elevation(mo.StoryIndex(b.Story))]), P3([b.To[0], b.To[1], mo.Elevation(mo.StoryIndex(b.Story))])), b.Layer))).ToArray();
            if (panels.Length > 0) model["panel_objects"] = new JsonArray(panels);
            if (mo.ReferencePoints is { Count: > 0 } rp)
                model["ref_points"] = new JsonArray(rp.Select(r => (JsonNode)new JsonArray(R(r.X), R(r.Y), r.Visible)).ToArray());
            if (mo.ReferencePlanes is { Count: > 0 } rq)
                model["ref_planes"] = new JsonArray(rq.Select(r => (JsonNode)new JsonArray(r.Label, R(r.Z), r.Visible)).ToArray());
            if (mo.DimensionLines?.Where(d => d.DefaultSystem is null).ToList() is { Count: > 0 } dl)
                model["dim_lines"] = new JsonArray(dl.Select(d => (JsonNode)new JsonArray(R(d.X1), R(d.Y1), R(d.X2), R(d.Y2), R(d.DrawX1), R(d.DrawY1), R(d.DrawX2), R(d.DrawY2))).ToArray());
            if (mo.DevelopedElevations is { Count: > 0 } de)
                model["dev_elevations"] = new JsonArray(de.Select(x => (JsonNode)new JsonArray(x.Name, new JsonArray(x.Points.Select(p => (JsonNode)new JsonArray(R(p[0]), R(p[1]))).ToArray()))).ToArray());
            if (mo.UserMeshes is { Count: > 0 } um)
                model["user_mesh"] = new JsonArray(um.Select(u => (JsonNode)new JsonArray(u.Label + "@" + u.Story, new JsonArray(u.Points.Select(P3).ToArray()),
                    new JsonArray(u.Quads.Select(q => (JsonNode)new JsonArray(q.Select(v => (JsonNode)v).ToArray())).ToArray()))).ToArray());
        }
        // What the Set Display Options form shows on each object (releases, local axes, modifiers, offsets, hinges,
        // springs, diaphragms, pier and spandrel labels), and which areas are openings or ramps.
        if (assign && Try(() => e is OfflineEtabs o3 ? Assignments(o3.Model) : null) is { Count: > 0 } all) model["assign"] = all;
        if (Try(() => e is OfflineEtabs o6 ? DisplayWords(o6.Model) : null) is { Count: > 0 } words) model["display"] = words;
        // Every section's material of the Engine's own model, slabs and walls too (View by Colors of > Materials).
        if (e is OfflineEtabs o5)
        {
            var made = new JsonObject();
            foreach (var x in o5.Model.ShellSections) if (x.Material.Length > 0) made[x.Name] = x.Material;
            foreach (var x in o5.Model.FrameSections) if (x.Material.Length > 0) made[x.Name] = x.Material;
            if (made.Count > 0) model["section_materials"] = made;
        }
        if (Try(() => e is OfflineEtabs o4 ? Colours(o4.Model) : null) is { Count: > 0 } colours) model["colours"] = colours;
        if (supports is { Count: > 0 })
            model["supports"] = new JsonArray(supports.Take(MostSupports).Select(s =>
            {
                var one = s.Tower is null ? new JsonArray(R(s.X), R(s.Y), R(s.Z), Kind(s.Restraint)) : new JsonArray(R(s.X), R(s.Y), R(s.Z), Kind(s.Restraint), s.Tower);
                // A joint held in some directions only says which, U1 to R3: SAP2000's symbol goes by them (2027-01-02). // SAP2000 itself
                if (s.Restraint.Length == 6 && Kind(s.Restraint) == "other") { if (s.Tower is null) one.Add((JsonNode?)null); one.Add(string.Concat(s.Restraint.Select(v => v ? '1' : '0'))); }
                return (JsonNode)one;
            }).ToArray());
    }

    /// <summary>What Set Display Options shows of the objects drawn over the model: {tendons: {name: {sec, strands, system, length, jack, points}}, rebar: {name: {size, material, bars, spacing, offset}},
    /// ribs: {section: [spacing along 1, along 2]}, soil: {spring: [[[top, colour], ...], [length, width, thickness]]}, others: {kind: {name: [section, angle]}}}.</summary>
    static JsonObject DisplayWords(CsiProMax.Model.StructuralModel m)
    {
        var all = new JsonObject();
        JsonObject? tendons = null, rebar = null, others = null;
        // SAP2000's own names of the joints: the Engine numbers them by their place in plan and story, which SAP2000 has not.
        if (m.Target == CsiProMax.Model.ProgramOptions.Sap2000 && CsiProMax.Model.SapOtherObjects.Joints(m) is { Count: > 0 } filed)
            all["joints"] = new JsonArray(filed.Select(j => (JsonNode)new JsonArray(j.Key, R(j.Value[0]), R(j.Value[1]), R(j.Value[2]))).ToArray());
        // The directions of each joint spring, and the areas and frames that stand on springs: SAP2000 marks their joints (gap 102, 2027-01-02). // SAP2000 itself
        if (m.Target == CsiProMax.Model.ProgramOptions.Sap2000)
        {
            var sprung = new JsonObject();
            foreach (var d in CsiProMax.Model.PropertyDefs.Springs(m).Where(d => d.Kind == "point")) sprung[d.Name] = string.Concat(CsiProMax.Model.PropertyDefs.SpringKinds["point"].Keys.Select(k => d.Values.GetValueOrDefault(k) != 0 ? '1' : '0'));
            if (sprung.Count > 0) all["sprung"] = sprung;
            var on = CsiProMax.Model.SapOtherObjects.OnSprings(m);
            if (on.Count > 0) all["onSprings"] = new JsonArray(on.Select(n => (JsonNode)n).ToArray());
        }
        foreach (var t in CsiProMax.Model.SlabDefs.Tendons(m))
        {
            var o = new JsonObject { ["sec"] = t.Section, ["strands"] = t.Strands, ["system"] = t.Bonded ? "Bonded" : "Unbonded", ["length"] = R(t.Length) };
            if (t.Jack is { } j) o["jack"] = new JsonArray(R(j.Stress), j.End);
            // The profile's control points: each span's ends and its low point.
            var points = new JsonArray(); var at = 0.0;
            void Point(double s, double z) { var (x, y) = t.PlanAt(s); points.Add(new JsonArray(R(x), R(y), R(z))); }
            foreach (var sp in t.Spans) { if (points.Count == 0) Point(at, sp.ZL); if (sp.C is > 0 and < 1) Point(at + sp.C * sp.Length, CsiProMax.Model.SlabDefs.SpanZ(sp, sp.C * sp.Length)); if (sp.Type == "Harped Two Points") Point(at + sp.D * sp.Length, CsiProMax.Model.SlabDefs.SpanZ(sp, sp.D * sp.Length)); Point(at += sp.Length, sp.ZR); }
            o["points"] = points;
            (tendons ??= [])[t.Name] = o;
        }
        foreach (var b in CsiProMax.Model.SlabDefs.SlabRebars(m))
            (rebar ??= [])[b.Name] = new JsonObject { ["size"] = b.BarSize, ["material"] = b.Material, ["bars"] = b.TotalBars, ["spacing"] = R(b.MaxSpacing), ["offset"] = R(b.VerticalOffset) };
        foreach (var x in CsiProMax.Model.ViewWords.SapOthers(m))
        {
            others ??= [];
            if (others[x.Kind] is not JsonObject of) others[x.Kind] = of = new JsonObject();
            of[x.Name] = new JsonArray(x.Section, R(x.Angle));
        }
        if (tendons is not null) all["tendons"] = tendons;
        if (rebar is not null) all["rebar"] = rebar;
        if (others is not null) all["others"] = others;
        if (CsiProMax.Model.ViewWords.Soil(m) is { Count: > 0 } soil)
            all["soil"] = new JsonObject(soil.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)new JsonArray(new JsonArray(x.Value.Layers.Select(l => (JsonNode)new JsonArray(R(l.Top), l.Colour)).ToArray()), new JsonArray(x.Value.Footing.Select(v => (JsonNode)JsonValue.Create(R(v))).ToArray())))));
        if (CsiProMax.Model.ViewWords.Ribs(m) is { Count: > 0 } ribs) all["ribs"] = new JsonObject(ribs.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)new JsonArray(R(x.Value.Along1), R(x.Value.Along2)))));
        return all;
    }

    static JsonObject? DisplayTexts(CsiProMax.Model.Assign a, string? loadSets = null)
    {
        var w = CsiProMax.Model.ViewWords.Of(a);
        if (loadSets is not null) (w ??= [])["aLoadSet"] = loadSets;
        return w is null ? null : new JsonObject(w.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value)));
    }

    /// <summary>The model's own colours for View by Colors of: {f, a, mat, grp, spr, story: {name: colour}, devices: [the rows of Options - Colors - Display]}.</summary>
    static JsonObject Colours(CsiProMax.Model.StructuralModel m)
    {
        var all = new JsonObject();
        foreach (var kind in CsiProMax.Model.ViewColours.Names(m).GroupBy(x => x.Key.Kind)) all[kind.Key] = new JsonObject(kind.Select(x => KeyValuePair.Create(x.Key.Name, (JsonNode?)x.Value)));
        var (sections, frames) = CsiProMax.Model.ViewColours.DesignTypes(m);
        if (sections.Count > 0) all["design"] = new JsonObject(sections.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value)));
        if (frames.Count > 0) all["designed"] = new JsonObject(frames.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value)));
        if (CsiProMax.Model.ViewColours.Devices(m) is { Count: > 0 } devices) all["devices"] = new JsonArray(devices.Select(r => (JsonNode)new JsonObject(r.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value)))).ToArray());
        return all;
    }

    /// <summary>The assignments the display form can show, by the Viewer's object names (label@story), only where set:
    /// f: {rel_i, rel_j, ang, mod, off, hin (relative places), spr, pier, span, pf, x, grp, uid}; a: {kind, ang, mod, dia, spr, pier, span, x, grp, uid}; j: {spr, dia, x, grp}.</summary>
    public static JsonObject Assignments(CsiProMax.Model.StructuralModel m)
    {
        var rows = new AssignRows(m);
        var uid = 0;
        JsonObject f = [], a = [], jt = [];
        foreach (var l in m.LineAssigns) { var o = rows.Of(l); o["uid"] = ++uid; f[AssignRows.N(l.Label, l.Story)] = o; }
        foreach (var x in m.AreaAssigns) { var o = rows.Of(x); o["uid"] = ++uid; a[AssignRows.N(x.Label, x.Story)] = o; }
        foreach (var p in m.PointAssigns) if (rows.Of(p) is { Count: > 0 } o) jt[AssignRows.N(p.Point, p.Story)] = o;
        var all = new JsonObject();
        if (f.Count > 0) all["f"] = f;
        if (a.Count > 0) all["a"] = a;
        if (jt.Count > 0) all["j"] = jt;
        return all;
    }

    /// <summary>One object's assignments at a time, without its uid (its place among all of them).</summary>
    internal sealed class AssignRows
    {
        private readonly Dictionary<(string, string, string), List<string>> _groups = [];
        private readonly Dictionary<string, JsonArray> _hinges, _hingeWords;
        private readonly HashSet<string> _tapered; // the nonprismatic sections
        private readonly HashSet<string> _ramps;
        private readonly Dictionary<(string Label, string Story), string> _sets;

        public AssignRows(CsiProMax.Model.StructuralModel m)
        {
            foreach (var g in CsiProMax.Model.GroupDefs.Groups(m)) foreach (var k in g.Members) { if (!_groups.TryGetValue(k, out var gl)) _groups[k] = gl = []; gl.Add(g.Name); }
            _tapered = m.FrameSections.Where(s => s.Shape.Contains("nonprismatic", StringComparison.OrdinalIgnoreCase)).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
            _hingeWords = CsiProMax.Model.PropertyDefs.Hinges(m).GroupBy(h => N(h.Label, h.Story)).ToDictionary(g => g.Key, g => new JsonArray(g.Select(h => (JsonNode)JsonValue.Create(h.Hinge.Dof)!).ToArray()));
            _hinges = CsiProMax.Model.PropertyDefs.Hinges(m).GroupBy(h => N(h.Label, h.Story)).ToDictionary(g => g.Key, g => new JsonArray(g.Select(h => (JsonNode)JsonValue.Create(R(h.Hinge.At))).ToArray()));
            _sets = CsiProMax.Model.ViewWords.LoadSetsOn(m);
            _ramps = m.Areas.GroupBy(x => x.Label).Where(g => g.First().Kind == CsiProMax.Model.AreaKind.Ramp).Select(g => g.Key).ToHashSet();
            _sets = CsiProMax.Model.ViewWords.LoadSetsOn(m);
        }

        /// <summary>Whether what an object's row says beside its own assignment line (its groups, hinges, load sets, and being a ramp) is as it was.</summary>
        public bool Beside(AssignRows was, string type, string label, string story)
        {
            if (_groups.Count + was._groups.Count > 0)
            {
                List<string>? a = _groups.GetValueOrDefault((type, label, story)), b = was._groups.GetValueOrDefault((type, label, story));
                if (a is null != b is null || a is not null && !a.SequenceEqual(b!)) return false;
            }
            if (type == "AREA") return _ramps.Contains(label) == was._ramps.Contains(label) && _sets.GetValueOrDefault((label, story)) == was._sets.GetValueOrDefault((label, story));
            if (type != "LINE" || _hinges.Count + was._hinges.Count == 0) return true;
            JsonArray? x = _hinges.GetValueOrDefault(N(label, story)), y = was._hinges.GetValueOrDefault(N(label, story));
            return x is null == y is null && (x is null || x.ToJsonString() == y!.ToJsonString());
        }

        public static string N(string label, string story) => label + "@" + story;
        private static string? Q(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim().Trim('"');
        private static double D(string? v) => double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;
        private static JsonObject? Mods(Dictionary<string, double> all)
        {
            var set = all.Where(kv => Math.Abs(kv.Value - 1) > 1e-9).ToList();
            return set.Count == 0 ? null : new JsonObject(set.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)JsonValue.Create(R(kv.Value)))));
        }
        private static void Put(JsonObject o, string k, JsonNode? v) { if (v is not null) o[k] = v; }
        // Every keyword of the assignment line (mesh options, insertion point, output stations, mass, overwrites ...):
        // each item of the display form shows the keywords it is about. And the groups the object is in.
        private static JsonObject? Words(List<List<string>> extra)
        {
            var o = new JsonObject();
            foreach (var l in extra) for (var i = 0; i + 1 < l.Count; i += 2) if (l[i] is not ("RELEASE" or "ANG" or "PIER" or "SPANDREL" or "SPRINGPROP" or "OPENING")) o[l[i]] = l[i + 1].Trim('"');
            return o.Count == 0 ? null : o;
        }
        private JsonArray? Groups(string type, string label, string story) => _groups.TryGetValue((type, label, story), out var gl) ? new JsonArray(gl.Select(x => (JsonNode)x).ToArray()) : null;

        public JsonObject Of(CsiProMax.Model.LineAssign l)
        {
            var o = new JsonObject();
            var (i, j) = CsiProMax.Model.PropertyDefs.ReleasesOf(l);
            if (i.Count > 0) o["rel_i"] = string.Join(" ", i);
            if (j.Count > 0) o["rel_j"] = string.Join(" ", j);
            var ang = D(CsiProMax.Model.PropertyDefs.Value(l.Extra, "ANG")); if (ang != 0) o["ang"] = R(ang);
            Put(o, "mod", Mods(CsiProMax.Model.PropertyDefs.Modifiers(l.Extra, CsiProMax.Model.PropertyDefs.FrameModifiers)));
            double oi = D(CsiProMax.Model.PropertyDefs.Value(l.Extra, "LENGTHOFFI")), oj = D(CsiProMax.Model.PropertyDefs.Value(l.Extra, "LENGTHOFFJ"));
            if (oi != 0 || oj != 0) o["off"] = new JsonArray(R(oi), R(oj));
            if (_hinges.TryGetValue(N(l.Label, l.Story), out var h)) { o["hin"] = h.DeepClone(); o["hinW"] = _hingeWords[N(l.Label, l.Story)].DeepClone(); }
            if (Q(CsiProMax.Model.PropertyDefs.Value(l.Extra, "SPRINGPROP")) is { } sp) o["spr"] = sp;
            if (Q(CsiProMax.Model.PropertyDefs.Value(l.Extra, "PIER")) is { } pier) o["pier"] = pier;
            if (Q(CsiProMax.Model.PropertyDefs.Value(l.Extra, "SPANDREL")) is { } span) o["span"] = span;
            var pf = CsiProMax.Model.PropertyDefs.PartialFixity(l);
            if (pf.Count > 0) o["pf"] = new JsonObject(pf.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)JsonValue.Create(R(kv.Value)))));
            if (l.Section is { } own && _tapered.Contains(own)) o["np"] = 1;
            Put(o, "x", Words(l.Extra)); Put(o, "w", DisplayTexts(l)); Put(o, "grp", Groups("LINE", l.Label, l.Story));
            return o;
        }

        public JsonObject Of(CsiProMax.Model.AreaAssign x)
        {
            var o = new JsonObject();
            if (CsiProMax.Model.PropertyDefs.Value(x.Extra, "OPENING") is { } op && op.Trim('"').Equals("Yes", StringComparison.OrdinalIgnoreCase)) o["kind"] = "opening";
            else if (_ramps.Contains(x.Label)) o["kind"] = "ramp";
            var ang = D(CsiProMax.Model.PropertyDefs.Value(x.Extra, "ANG")); if (ang != 0) o["ang"] = R(ang);
            Put(o, "mod", Mods(CsiProMax.Model.PropertyDefs.Modifiers(x.Extra, CsiProMax.Model.PropertyDefs.ShellModifiers)));
            if (Q(x.Diaphragm) is { } dia && !dia.Equals("None", StringComparison.OrdinalIgnoreCase)) o["dia"] = dia;
            if (Q(CsiProMax.Model.PropertyDefs.Value(x.Extra, "SPRINGPROP")) is { } sp) o["spr"] = sp;
            if (Q(CsiProMax.Model.PropertyDefs.Value(x.Extra, "PIER")) is { } pier) o["pier"] = pier;
            if (Q(CsiProMax.Model.PropertyDefs.Value(x.Extra, "SPANDREL")) is { } span) o["span"] = span;
            Put(o, "x", Words(x.Extra)); Put(o, "w", DisplayTexts(x, _sets.GetValueOrDefault((x.Label, x.Story)))); Put(o, "grp", Groups("AREA", x.Label, x.Story));
            return o;
        }

        public JsonObject Of(CsiProMax.Model.PointAssign p)
        {
            var o = new JsonObject();
            if (Q(CsiProMax.Model.PropertyDefs.Value(p.Extra, "SPRINGPROP")) is { } sp) o["spr"] = sp;
            if (Q(p.Diaphragm) is { } dia && !dia.Equals("None", StringComparison.OrdinalIgnoreCase)) o["dia"] = dia;
            Put(o, "x", Words(p.Extra)); Put(o, "w", DisplayTexts(p)); Put(o, "grp", Groups("POINT", p.Point, p.Story));
            return o;
        }
    }

    private static double StripZ(CsiProMax.Model.StructuralModel m, string story)
    {
        var i = story.Length == 0 ? -1 : m.StoryIndex(story);
        if (i < 0 && m.Areas.Exists(a => a.Kind == CsiProMax.Model.AreaKind.Floor)) i = m.StoryIndex(F2k.F2kWriter.BusiestStory(m));
        return i < 0 ? 0 : m.Elevation(i);
    }

    /// <summary>A live program's tendons from its "Tendon Discretized Points" table (ETABS and SAFE: Name, Story, PointNum, GlobalX/Y/Z).</summary>
    private static List<(string Name, string Story, List<double[]>)> TendonsFromTables(ICsiLink e)
    {
        var table = e.Tables().FirstOrDefault(t => !t.Empty && ResultTools.Norm(t.Name) == "tendondiscretizedpoints");
        if (table is null) return [];
        var data = e.ReadTable(table.Key, null, null);
        int name = ResultTools.Col(data.Fields, "Name", "Tendon"), story = ResultTools.Col(data.Fields, "Story"), n = ResultTools.Col(data.Fields, "PointNum", "Point Number"),
            x = ResultTools.Col(data.Fields, "GlobalX", "Global X"), y = ResultTools.Col(data.Fields, "GlobalY", "Global Y"), z = ResultTools.Col(data.Fields, "GlobalZ", "Global Z");
        if (name < 0 || x < 0 || y < 0 || z < 0) return [];
        static double D(string v) => double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;
        return data.Rows.GroupBy(r => (r[name], story < 0 ? "" : r[story]))
            .Select(g => (g.Key.Item1, g.Key.Item2, g.OrderBy(r => n < 0 ? 0 : D(r[n])).Select(r => new[] { D(r[x]), D(r[y]), D(r[z]) }).ToList())).ToList();
    }

    /// <summary>fixed, pinned, roller or other: what the support symbol shows.</summary>
    public static string Kind(bool[] r)
    {
        if (r.Length < 6) return "other";
        if (r.All(v => v)) return "fixed";
        if (r[0] && r[1] && r[2] && !r[3] && !r[4] && !r[5]) return "pinned";
        if (r[2] && !r[0] && !r[1] && !r[3] && !r[4] && !r[5]) return "roller";
        return "other";
    }

    private static double R(double v) => Math.Round(v, 5);
    private static JsonNode P3(double[] p) => new JsonArray(R(p[0]), R(p[1]), R(p[2]));

    private static T? Try<T>(Func<T> read) where T : class
    {
        try { return read(); }
        catch (Exception ex) when (ex is EtabsException or InvalidOperationException or FormatException or IndexOutOfRangeException or InvalidCastException) { return null; }
    }

    /// <summary>The program's grid table, read by loose names: a label, a line type that starts with X or Y, and an ordinate.</summary>
    private static IReadOnlyList<GridRow> GridsFromTables(ICsiLink e)
    {
        var table = e.Tables().FirstOrDefault(t => !t.Empty && ResultTools.Norm(t.Name).StartsWith("griddefinitionsgridlines", StringComparison.Ordinal))
            ?? e.Tables().FirstOrDefault(t => !t.Empty && ResultTools.Norm(t.Name) == "griddefinitions")
            // SAP2000's own: "Grid Lines" (CoordSys, AxisDir, GridID, XRYZCoord).
            ?? e.Tables().FirstOrDefault(t => !t.Empty && ResultTools.Norm(t.Name) == "gridlines");
        if (table is null) return [];
        var data = e.ReadTable(table.Key, null, null);
        int label = ResultTools.Col(data.Fields, "ID", "Label", "GridID", "Grid ID"), type = ResultTools.Col(data.Fields, "LineType", "Grid Line Type", "Direction", "AxisDir"),
            at = ResultTools.Col(data.Fields, "Ordinate", "Coordinate", "XRYZCoord");
        if (label < 0 || type < 0 || at < 0) return [];
        var rows = new List<GridRow>();
        foreach (var r in data.Rows)
        {
            var d = r[type].TrimStart().ToUpperInvariant();
            if (d.Length == 0 || (d[0] != 'X' && d[0] != 'Y')) continue;
            if (double.TryParse(r[at], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var c))
                rows.Add(new GridRow(r[label], d[..1], c));
        }
        return rows;
    }

    /// <summary>
    /// Frame sections asked of the program one by one: rectangles, I shapes, pipes, tubes, circles, channels, tees and
    /// angles, each by its own call. A section none of them answers (a general or designer section) is left out and
    /// drawn as a line.
    /// </summary>
    private static IReadOnlyList<SectionSize> FrameSizesFromProgram(ICsiLink e)
    {
        if (e is not ComEtabs) return [];
        var rows = new List<SectionSize>();
        foreach (var name in e.FrameSections().Take(MostSections))
            if (e.Raw("read a section's size", m => SizeOf((object)m, name)) is SectionSize size) rows.Add(size);
        return rows;
    }

    private static SectionSize? SizeOf(object program, string name)
    {
        dynamic m = program;
        string file = "", mat = "", notes = "", guid = ""; double t3 = 0, t2 = 0, tf = 0, tw = 0, t2b = 0, tfb = 0; int colour = 0;
        bool Ok(object result) => Convert.ToInt32(result) == 0 && t3 > 0;
        try { if (Ok((object)m.PropFrame.GetRectangle(name, ref file, ref mat, ref t3, ref t2, ref colour, ref notes, ref guid)) && t2 > 0) return new SectionSize(name, "Rectangular", t3, t2, 0, 0, mat); } catch (Exception) { }
        try { if (Ok((object)m.PropFrame.GetISection(name, ref file, ref mat, ref t3, ref t2, ref tf, ref tw, ref t2b, ref tfb, ref colour, ref notes, ref guid))) return new SectionSize(name, "I/Wide Flange", t3, Math.Max(t2, t2b), Math.Max(tf, tfb), tw, mat); } catch (Exception) { }
        try { if (Ok((object)m.PropFrame.GetTube(name, ref file, ref mat, ref t3, ref t2, ref tf, ref tw, ref colour, ref notes, ref guid))) return new SectionSize(name, "Box/Tube", t3, t2, tf, tw, mat); } catch (Exception) { }
        try { if (Ok((object)m.PropFrame.GetPipe(name, ref file, ref mat, ref t3, ref tw, ref colour, ref notes, ref guid))) return new SectionSize(name, "Pipe", t3, 0, 0, tw, mat); } catch (Exception) { }
        try { if (Ok((object)m.PropFrame.GetCircle(name, ref file, ref mat, ref t3, ref colour, ref notes, ref guid))) return new SectionSize(name, "Circle", t3, 0, 0, 0, mat); } catch (Exception) { }
        try { if (Ok((object)m.PropFrame.GetChannel(name, ref file, ref mat, ref t3, ref t2, ref tf, ref tw, ref colour, ref notes, ref guid))) return new SectionSize(name, "Channel", t3, t2, tf, tw, mat); } catch (Exception) { }
        try { if (Ok((object)m.PropFrame.GetTee(name, ref file, ref mat, ref t3, ref t2, ref tf, ref tw, ref colour, ref notes, ref guid))) return new SectionSize(name, "Tee", t3, t2, tf, tw, mat); } catch (Exception) { }
        try { if (Ok((object)m.PropFrame.GetAngle(name, ref file, ref mat, ref t3, ref t2, ref tf, ref tw, ref colour, ref notes, ref guid))) return new SectionSize(name, "Angle", t3, t2, tf, tw, mat); } catch (Exception) { }
        return null;
    }

    /// <summary>The restrained points on the lowest level: where a building's supports are.</summary>
    private static IReadOnlyList<SupportRow> SupportsAtBase(ICsiLink e, IReadOnlyList<PointRow> points)
    {
        if (points.Count == 0) return [];
        var low = points.Min(p => p.Z);
        var rows = new List<SupportRow>();
        foreach (var p in points.Where(p => Math.Abs(p.Z - low) < 1e-6).Take(MostSupports))
        {
            var r = e.Restraint(p.Name);
            if (r.Any(v => v)) rows.Add(new SupportRow(p.X, p.Y, p.Z, r));
        }
        return rows;
    }
}
