using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using static CsiProMax.Assistant.FieldParts;

namespace CsiProMax.Assistant.Sap2000;

/// <summary>
/// The field test's proof that cables, tendons, links and solids drawn in the Engine reach SAP2000 (Ahmed 2026-12-04:
/// "the modelling itself and going into the csi program should be complete"). In the Modeler's part each is drawn with
/// draw_sap_object on the model's own joints, so it goes into the .s2k SAP2000 opens; in the scratch SAP2000 each is
/// read back from SAP2000's own tables (connectivity and property rows, and the link's LinkJoints word, TwoJoint or
/// SingleJoint, as SAP2000 26.3 showed it on Ahmed's PC 2026-12-04), then taken off again through SAP2000's API by the same tool, so
/// the analysis that follows is the model's as before.
/// </summary>
public static class SapObjectsRoundTrip
{
    public const string Cable = "CPM-CAB", Tendon = "CPM-TEN", LinkProperty = "CPM-SLLIN", Solid = "CPM-SOLID";

    /// <summary>What the Modeler drew: kind, SAP2000's name for it, its joints' points and its property.</summary>
    private static readonly List<(string Kind, string Name, double[][] Points, string Property)> Drawn = [];

    /// <summary>Four joints at one level, the corners of a bay (a, the next along x, the next along y, and the fourth), with
    /// joints right over all four at a level above; null when the model has none.</summary>
    internal static (double[][]? Bay, double UpZ) Bay(IReadOnlyList<PointRow> points, IReadOnlyList<double> zs)
    {
        static (long, long) Key(double x, double y) => ((long)Math.Round(x * 1e5), (long)Math.Round(y * 1e5));
        var levels = zs.Select(z => points.Where(p => Math.Abs(p.Z - z) < 1e-6).GroupBy(p => Key(p.X, p.Y)).Select(g => g.First()).ToList()).ToList();
        for (var low = 0; low + 1 < zs.Count; low++)
            for (var high = low + 1; high < zs.Count; high++)
            {
                var above = levels[high].Select(p => Key(p.X, p.Y)).ToHashSet();
                var both = levels[low].Where(p => above.Contains(Key(p.X, p.Y))).ToList();
                if (both.Count < 4) continue;
                var at = both.ToDictionary(p => Key(p.X, p.Y));
                var rows = both.GroupBy(p => Key(0, p.Y)).ToDictionary(g => g.Key, g => g.OrderBy(p => p.X).ToList());
                var columns = both.GroupBy(p => Key(p.X, 0)).ToDictionary(g => g.Key, g => g.OrderBy(p => p.Y).ToList());
                foreach (var a in both.OrderBy(p => p.X).ThenBy(p => p.Y))
                    foreach (var b in rows[Key(0, a.Y)].Where(p => p.X > a.X + 1e-6).Take(4))
                        foreach (var c in columns[Key(a.X, 0)].Where(p => p.Y > a.Y + 1e-6).Take(4))
                            if (at.TryGetValue(Key(b.X, c.Y), out var d))
                                return (new[] { a, b, c, d }.Select(p => new[] { p.X, p.Y, p.Z }).ToArray(), zs[high]);
            }
        return (null, 0);
    }

    public static void Define(FieldContext ctx)
    {
        Drawn.Clear();
        Profile = [];
        var link = ctx.Link;
        // A cable and a tendon section (SapFormRoundTrip defines the link property and the solid property).
        ctx.Tool("define_table_rows", new JsonObject { ["table"] = "Cable Section Definitions", ["name"] = Cable, ["rows"] = new JsonArray(new JsonObject { ["Material"] = "CPM-C35", ["Specify"] = "Diameter", ["Diameter"] = "0.025" }) }.ToJsonString(),
            null, "SAP2000 form Cable Section Data: a cable section for the drawn cable");
        // Its material is a tendon one: SAP2000 24 said "Material CPM-C35 is not a tendon material; default value used" (Ehab, issue
        // 802, 2026-12-22). A grade too, as SAP2000 drops a tendon material without one.
        ctx.Tool("define_material_data", """{"name":"CPM-A416","type":"Tendon","grade":"CPM-A416","values":{"WEIGHTPERVOLUME":77,"E":196500000,"U":0.3,"FY":1675000,"FU":1862000}}""", null,
            "tool define_material_data, a tendon material for the drawn tendon's section");
        ctx.Tool("define_table_rows", new JsonObject { ["table"] = "Tendon Section Definitions", ["name"] = Tendon, ["rows"] = new JsonArray(new JsonObject { ["ModelOpt"] = "Loads", ["PreType"] = "Post Tension", ["Material"] = "CPM-A416", ["Specify"] = "Area", ["Area"] = "0.0001" }) }.ToJsonString(),
            null, "SAP2000 form Tendon Section Data: a tendon section for the drawn tendon");

        // One bay of the model: four base joints and the four above them, so every object ends on joints its frames have
        // (the .s2k writer gives a drawn end the joint the frames there use).
        var points = link.Points();
        if (points.Count == 0) { ctx.Fail("the Engine draws a cable, tendon, links and a solid", "the model has no joints"); return; }
        var zs = points.Select(p => Math.Round(p.Z, 6)).Distinct().OrderBy(z => z).ToList();
        if (zs.Count < 2) { ctx.Fail("the Engine draws a cable, tendon, links and a solid", "the model has one level of joints only"); return; }
        // A bay of four joints with four above them: the lowest level that has one, and the first level over it with joints
        // over all four (on a real model the lowest level may be a pit or a podium without one, Ahmed 2026-12-06: the test
        // runs on any model). The corners are joints of both levels, each the nearest few along a row or column: on the run
        // copy the next level of joints up held none over the nearest joint's row, and a bay was never found there
        // (every-command test, 2026-12-16).
        var (bay, upZ) = Bay(points, zs);
        if (bay is null) { ctx.Fail("the Engine draws a cable, tendon, links and a solid", "no bay of four joints with four above them was found"); return; }
        double[] Up(double[] p) => [p[0], p[1], upZ];
        // SAP2000's corner order: corner = 1 + x + 2y + 4z.
        var solid = bay.Concat(bay.Select(Up)).ToArray();
        foreach (var (kind, pts, prop) in new (string, double[][], string)[]
        {
            ("cable", [bay[0], Up(bay[3])], Cable),
            ("tendon", [Up(bay[0]), Up(bay[1])], Tendon),
            ("link", [Up(bay[1]), Up(bay[3])], LinkProperty),
            ("link", [bay[2]], LinkProperty),
            ("solid", solid, Solid),
        })
        {
            var what = kind == "link" ? (pts.Length == 1 ? "a 1 Joint Link" : "a 2 Joint Link") : "a " + kind;
            var a = ctx.Tool("draw_sap_object", new JsonObject { ["kind"] = kind, ["property"] = prop, ["points"] = new JsonArray(pts.Select(p => (JsonNode)new JsonArray(p[0], p[1], p[2])).ToArray()) }.ToJsonString(),
                r => FieldContext.Expect(r["drawn"] is not null && (r["joints"] as JsonArray)?.Count == pts.Length, $"{what} with its {pts.Length} joints: {r.ToJsonString()}"),
                $"tool draw_sap_object, SAP2000's Draw: {what} with {prop}");
            if (a?["drawn"]?.GetValue<string>() is { } name) Drawn.Add((kind, name, pts, prop));
        }
        // Edit > Extrude > Extrude Areas to Solids on one four-sided area of the model: one solid 0.3 below it, read back like the others.
        if (link.Areas().FirstOrDefault(x => x.Corners.Count == 4) is { } area)
        {
            var corners = area.Corners.Select(c => new[] { c.X, c.Y, c.Z }).ToArray();
            var ext = ctx.Tool("extrude_areas_to_solids", new JsonObject { ["areas"] = new JsonArray(area.Name), ["dz"] = -0.3, ["number"] = 1, ["property"] = Solid }.ToJsonString(),
                r => FieldContext.Expect((r["solids"] as JsonArray)?.Count == 1, r.ToJsonString()), $"tool extrude_areas_to_solids, SAP2000's Edit > Extrude > Extrude Areas to Solids: area {area.Name}");
            if (ext?["solids"]?[0]?.GetValue<string>() is { } made) Drawn.Add(("solid", made, CsiProMax.Model.SapOtherObjects.ExtrudeLinear(corners, 0, 0, -0.3, 1)[0], Solid));
        }
        else ctx.Fail("tool extrude_areas_to_solids, SAP2000's Edit > Extrude > Extrude Areas to Solids", "the model has no four-sided area");
        // Add Areas between Lines on two parallel beams of one story, then Convert Areas To Solids on that new area (it
        // goes, as in SAP2000, so the model keeps its own areas); Add Solids between Areas on two of the model's areas.
        // Two beams with no area of the model between them already (an area on the same corners would be the model's own).
        var frames = link.Frames();
        var areas = link.Areas();
        bool Taken(FrameRow f, FrameRow g) => areas.Any(x => new[] { (f.X1, f.Y1), (f.X2, f.Y2), (g.X1, g.Y1), (g.X2, g.Y2) }.All(p => x.Corners.Any(c => Math.Abs(c.X - p.Item1) < 1e-6 && Math.Abs(c.Y - p.Item2) < 1e-6 && Math.Abs(c.Z - f.Z1) < 1e-6)));
        var pair = frames.SelectMany(f => frames.Where(g => g.Name != f.Name && g.Story == f.Story && Math.Abs(f.Z1 - f.Z2) < 1e-6 && Math.Abs(g.Z1 - g.Z2) < 1e-6
            && Math.Abs(f.X1 - g.X1) < 1e-6 && Math.Abs(f.X2 - g.X2) < 1e-6 && Math.Abs(f.Y1 - f.Y2) < 1e-6 && Math.Abs(g.Y1 - g.Y2) < 1e-6 && Math.Abs(f.Y1 - g.Y1) > 1e-6 && !Taken(f, g)).Select(g => (f, g))).FirstOrDefault();
        if (pair.f is null) ctx.Fail("tool add_areas_between_lines, SAP2000's Edit > Extrude > Add Areas between Lines", "the model has no two parallel beams on one story");
        else
        {
            var made = ctx.Tool("add_areas_between_lines", new JsonObject { ["frames"] = new JsonArray(pair.f.Name, pair.g.Name), ["sort"] = "Y" }.ToJsonString(),
                r => FieldContext.Expect((r["areas"] as JsonArray)?.Count == 1, r.ToJsonString()), $"tool add_areas_between_lines, SAP2000's Line To Line Extrusion: {pair.f.Name} and {pair.g.Name}");
            if (made?["areas"]?[0]?.GetValue<string>() is { } newArea)
            {
                var solids = ctx.Tool("convert_areas_to_solids", new JsonObject { ["areas"] = new JsonArray(newArea), ["property"] = Solid }.ToJsonString(),
                    r => FieldContext.Expect((r["solids"] as JsonArray)?.Count == 2 && Int(r["deleted_source"]) == 1, r.ToJsonString()), $"tool convert_areas_to_solids, SAP2000's Convert Areas To Solids: {newArea}");
                foreach (var n in (solids?["solids"] as JsonArray)?.Select(x => x!.GetValue<string>()) ?? []) Drawn.Add(("solid", n, [], Solid));
            }
        }
        // Two four-sided areas with no corner in common (solids between areas sharing an edge would have no volume).
        var fours = link.Areas().Where(x => x.Corners.Count == 4).ToList();
        var two = fours.SelectMany(x => fours.Where(y => y.Name != x.Name && !x.Corners.Any(c => y.Corners.Any(d => Math.Abs(c.X - d.X) + Math.Abs(c.Y - d.Y) + Math.Abs(c.Z - d.Z) < 1e-6))).Select(y => new[] { x, y })).FirstOrDefault()?.ToList() ?? [];
        if (two.Count < 2) ctx.Fail("tool add_solids_between_areas, SAP2000's Edit > Extrude > Add Solids between Areas", "the model has not two four-sided areas");
        else
        {
            var between = ctx.Tool("add_solids_between_areas", new JsonObject { ["areas"] = new JsonArray(two[0].Name, two[1].Name), ["n1"] = 1, ["n2"] = 1, ["n3"] = 1, ["property"] = Solid }.ToJsonString(),
                r => FieldContext.Expect((r["solids"] as JsonArray)?.Count == 1, r.ToJsonString()), $"tool add_solids_between_areas, SAP2000's Area to Area Extrusion: {two[0].Name} and {two[1].Name}");
            foreach (var n in (between?["solids"] as JsonArray)?.Select(x => x!.GetValue<string>()) ?? []) Drawn.Add(("solid", n, [], Solid));
        }
        // Draw/Edit General Reference Line along the bay's first edge, read back from SAP2000's General Reference Line tables.
        ctx.Tool("general_reference_line", new JsonObject { ["name"] = ReferenceLine, ["points"] = new JsonArray(new JsonArray(bay[0][0], bay[0][1]), new JsonArray(bay[1][0], bay[1][1])) }.ToJsonString(),
            r => FieldContext.Expect((r["lines"] as JsonArray)?.Any(l => l?["name"]?.GetValue<string>() == ReferenceLine) == true, r.ToJsonString()), "tool general_reference_line, SAP2000's Draw/Edit General Reference Line");
        // The cable's shape and the tendon's profile, as SAP2000's Cable Data and Tendon Data set them: the cable by its
        // undeformed relative length, the tendon a parabola dropping 0.2 at mid span.
        if (Drawn.Find(d => d.Kind == "cable").Name is { } cable)
            ctx.Tool("set_cable_tendon_shape", new JsonObject { ["kind"] = "cable", ["objects"] = new JsonArray(cable), ["cable_type"] = CableType, ["value"] = CableValue }.ToJsonString(),
                r => FieldContext.Expect(Int(r["set"]) == 1, r.ToJsonString()), $"tool set_cable_tendon_shape, SAP2000's Cable Data: {CableType} {CableValue}");
        if (Drawn.Find(d => d.Kind == "tendon") is { Name: { } tendon } t)
        {
            var (i, j) = (t.Points[0], t.Points[1]);
            Profile = [i, [(i[0] + j[0]) / 2, (i[1] + j[1]) / 2, (i[2] + j[2]) / 2 - 0.2], j];
            ctx.Tool("set_cable_tendon_shape", new JsonObject
            {
                ["kind"] = "tendon", ["objects"] = new JsonArray(tendon), ["seg_types"] = new JsonArray(ProfileTypes.Select(w => (JsonNode)w).ToArray()),
                ["points"] = new JsonArray(Profile.Select(p => (JsonNode)new JsonArray(p[0], p[1], p[2])).ToArray()),
            }.ToJsonString(), r => FieldContext.Expect(Int(r["set"]) == 1, r.ToJsonString()), "tool set_cable_tendon_shape, SAP2000's Tendon Data: a parabola");
        }
    }

    private const string CableType = "Undeformed Relative Length";
    private const string ReferenceLine = "CPM-GRL";
    private const double CableValue = 1.01;
    private static readonly string[] ProfileTypes = ["Start of Tendon", "Parabola Intermediate Point", "Parabola End Point"];
    private static double[][] Profile = [];

    /// <summary>In the scratch SAP2000 that opened the .s2k: each drawn object is there, at its points, with its property; then it is taken off.</summary>
    public static void Check(FieldContext ctx)
    {
        var link = ctx.Link;
        // What SAP2000 has of the drawn objects: only these are taken off again below (one not read from the .s2k fails
        // here, by name, and not a second time as an unexplained "Delete answered 1", Ehab's SAP2000 24 field test,
        // issue 802, 2026-12-15).
        var found = new HashSet<(string Kind, string Name)>();
        foreach (var (kind, name, pts, prop) in Drawn.ToList())
            ctx.Step($"SAP2000 read the Engine's {kind} {name} ({(kind == "link" ? pts.Length + " joint link" : kind)}): its joints and its property", () =>
            {
                if (!FieldTest.IsLive(link)) throw new FieldSkipException("no CSI program is behind this stand-in, so there is no SAP2000 table to read back");
                var key = SapOtherObjectsKey(kind);
                var conn = Read(link, "Connectivity - " + key);
                var row = conn.Rows.FirstOrDefault(r => Get(conn, r, key) == name) ?? throw new FieldCheckException($"SAP2000 has no {kind} {name} in \"Connectivity - {key}\"" + ImportLogSays(ctx));
                found.Add((kind, name));
                var at = link.Points().ToDictionary(p => p.Name, p => p, StringComparer.OrdinalIgnoreCase);
                var joints = kind == "solid" ? Enumerable.Range(1, 8).Select(i => Get(conn, row, "Joint" + i)).ToList() : new[] { Get(conn, row, "JointI"), Get(conn, row, "JointJ") }.Where(j => j.Length > 0).Distinct().ToList();
                FieldContext.Expect(joints.Count == (pts.Length > 0 ? pts.Length : 8), $"{name} has {joints.Count} joints in SAP2000, the Engine made {(pts.Length > 0 ? pts.Length : 8)}");
                for (var i = 0; i < pts.Length; i++)
                    FieldContext.Expect(at.TryGetValue(joints[i], out var p) && Math.Abs(p.X - pts[i][0]) < 1e-4 && Math.Abs(p.Y - pts[i][1]) < 1e-4 && Math.Abs(p.Z - pts[i][2]) < 1e-4,
                        $"{name}'s joint {i + 1} ({joints[i]}) is not where the Engine drew it ({string.Join(", ", pts[i])})");
                var (table, field) = kind switch { "cable" => ("Cable Section Assignments", "CableSect"), "tendon" => ("Tendon Section Assignments", "TendonSect"), "solid" => ("Solid Property Assignments", "SolidProp"), _ => ("Link Property Assignments", "LinkProp") };
                var props = Read(link, table);
                var pr = props.Rows.FirstOrDefault(r => Get(props, r, key) == name) ?? throw new FieldCheckException($"SAP2000 has no row for {name} in \"{table}\"");
                FieldContext.Expect(Get(props, pr, field) == prop, $"{name}'s {field} is {Get(props, pr, field)} in SAP2000, the Engine set {prop}");
                if (kind == "link")
                {
                    var words = Get(props, pr, "LinkJoints");
                    FieldContext.Expect(words == (pts.Length == 1 ? "SingleJoint" : "TwoJoint"), $"{name}'s LinkJoints is \"{words}\" in SAP2000; the Engine writes {(pts.Length == 1 ? "SingleJoint" : "TwoJoint")}");
                }
                var more = "";
                if (kind == "cable")
                {
                    var shape = Read(link, "Cable Shape Data");
                    var sr = shape.Rows.FirstOrDefault(r => Get(shape, r, key) == name) ?? throw new FieldCheckException($"SAP2000 has no row for {name} in \"Cable Shape Data\"");
                    FieldContext.Expect(Get(shape, sr, "CableType") == CableType && double.TryParse(Get(shape, sr, "UnDefRelLen"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var rel) && Math.Abs(rel - CableValue) < 1e-6,
                        $"{name}'s shape in SAP2000 is {Get(shape, sr, "CableType")} {Get(shape, sr, "UnDefRelLen")}; the Engine wrote {CableType} {CableValue}");
                    more = $", {CableType} {CableValue}";
                }
                if (kind == "tendon" && Profile.Length > 0)
                {
                    var seg = Read(link, "Tendon Layout Data 02 - Segments");
                    var rows = seg.Rows.Where(r => Get(seg, r, key) == name).ToList();
                    FieldContext.Expect(rows.Count == Profile.Length, $"{name} has {rows.Count} profile points in SAP2000, the Engine wrote {Profile.Length}");
                    for (var i = 0; i < rows.Count; i++)
                    {
                        double V(string f) => double.Parse(Get(seg, rows[i], f), System.Globalization.CultureInfo.InvariantCulture);
                        FieldContext.Expect(Get(seg, rows[i], "SegType") == ProfileTypes[i] && Math.Abs(V("XGlobal") - Profile[i][0]) < 1e-4 && Math.Abs(V("YGlobal") - Profile[i][1]) < 1e-4 && Math.Abs(V("ZGlobal") - Profile[i][2]) < 1e-4,
                            $"{name}'s profile point {i + 1} in SAP2000 is {Get(seg, rows[i], "SegType")} at {Get(seg, rows[i], "XGlobal")}, {Get(seg, rows[i], "YGlobal")}, {Get(seg, rows[i], "ZGlobal")}; the Engine wrote {ProfileTypes[i]} at {string.Join(", ", Profile[i])}");
                    }
                    more = ", a parabola of 3 points";
                }
                return $"joints {string.Join(" ", joints)}, {field} {prop}{more}";
            });
        ctx.Step($"SAP2000 read the Engine's general reference line {ReferenceLine}", () =>
        {
            if (!FieldTest.IsLive(link)) throw new FieldSkipException("no CSI program is behind this stand-in, so there is no SAP2000 table to read back");
            var general = Read(link, "General Reference Line 01 - General");
            FieldContext.Expect(general.Rows.Any(r => Get(general, r, "GRLName") == ReferenceLine), $"SAP2000 has no {ReferenceLine} in \"General Reference Line 01 - General\"");
            var plan = Read(link, "General Reference Line 02 - Plan Points");
            var n = plan.Rows.Count(r => Get(plan, r, "GRLName") == ReferenceLine);
            FieldContext.Expect(n == 2, $"{ReferenceLine} has {n} plan points in SAP2000, the Engine wrote 2");
            return $"{ReferenceLine} with its 2 plan points";
        });
        // set_cable_tendon_shape in the scratch SAP2000 itself (Ehab's SAP2000 24 field test, issue #802, 2026-12-15: the
        // part's closing check said it was not run, as only the Modeler's part ran it). A cable's shape is SAP2000's own
        // Assign > Cable data form there, so the tool must say so; the tendon gets the same parabola through
        // TendonObj.SetTendonData when SAP2000 read the tendon from the .s2k.
        if (!FieldTest.IsLive(link))
        {
            ctx.Covered("set_cable_tendon_shape");
            ctx.Skip("tool set_cable_tendon_shape in SAP2000", "no CSI program is behind this stand-in, so there is no SAP2000 to set the shape in");
        }
        else
        {
            ctx.Refused("set_cable_tendon_shape", new JsonObject { ["kind"] = "cable", ["objects"] = new JsonArray(Drawn.Find(d => d.Kind == "cable").Name ?? "CPM-CABLE"), ["cable_type"] = CableType, ["value"] = CableValue }.ToJsonString(),
                "Cable data", "tool set_cable_tendon_shape in SAP2000 says a cable's shape is set in its own Assign > Cable data form");
            if (Drawn.Find(d => d.Kind == "tendon").Name is { } tendon && Profile.Length > 0)
            {
                // Only on a tendon SAP2000 has: one it did not read from the .s2k already fails its own step above
                // ("SAP2000 read the Engine's tendon"), so it is not counted twice.
                bool there;
                try { var conn = Read(link, "Connectivity - " + SapOtherObjectsKey("tendon")); there = conn.Rows.Any(r => Get(conn, r, SapOtherObjectsKey("tendon")) == tendon); }
                catch (FieldCheckException) { there = false; }
                if (there)
                    ctx.Tool("set_cable_tendon_shape", new JsonObject
                    {
                        ["kind"] = "tendon", ["objects"] = new JsonArray(tendon), ["seg_types"] = new JsonArray(ProfileTypes.Select(w => (JsonNode)w).ToArray()),
                        ["points"] = new JsonArray(Profile.Select(p => (JsonNode)new JsonArray(p[0], p[1], p[2])).ToArray()),
                    }.ToJsonString(), r => FieldContext.Expect(Int(r["set"]) == 1, r.ToJsonString()), "tool set_cable_tendon_shape in SAP2000, the tendon's parabola through TendonObj.SetTendonData");
            }
        }
        // Taken off again through SAP2000's API by the same tool, so the analysis is the model's own.
        foreach (var kind in Drawn.Select(d => d.Kind).Distinct().ToList())
        {
            var names = Drawn.Where(d => d.Kind == kind && (!FieldTest.IsLive(link) || found.Contains((d.Kind, d.Name)))).Select(d => d.Name).ToList();
            if (names.Count == 0)
            {
                ctx.Skip($"tool draw_sap_object in SAP2000: delete the drawn {kind} objects", $"SAP2000 did not read any of the drawn {kind} objects from the .s2k (the step that reads them back says so), so there is none to delete");
                continue;
            }
            ctx.Tool("draw_sap_object", new JsonObject { ["kind"] = kind, ["delete"] = true, ["objects"] = new JsonArray(names.Select(n => (JsonNode)n).ToArray()) }.ToJsonString(),
                r => FieldContext.Expect(Int(r["deleted"]) == names.Count, $"{names.Count} {kind} objects were to go: {r.ToJsonString()}"), $"tool draw_sap_object in SAP2000: delete the drawn {kind} objects");
        }
    }

    /// <summary>The import log SAP2000 showed for the .s2k, when the test kept one: where its errors are to be read.</summary>
    private static string ImportLogSays(FieldContext ctx)
    {
        try
        {
            var logs = Directory.Exists(ctx.Folder) ? Directory.GetFiles(ctx.Folder, "import log *.txt") : [];
            return logs.Length == 0 ? "" : $"; SAP2000's import log of the file: {string.Join(", ", logs.Select(Path.GetFileName))}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }

    private static string SapOtherObjectsKey(string kind) => CsiProMax.Model.SapOtherObjects.Key(kind);

    private static TableData Read(ICsiLink link, string table)
    {
        try { return link.ReadTable(table, null, null); }
        catch (EtabsException ex) { throw new FieldCheckException($"SAP2000 did not give its table \"{table}\" ({ex.Message})"); }
    }

    private static string Get(TableData t, string[] row, string field)
    {
        var i = t.Fields.ToList().FindIndex(f => f.Equals(field, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i < row.Length ? row[i] ?? "" : "";
    }
}
