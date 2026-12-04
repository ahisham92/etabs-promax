using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using static CsiProMax.Assistant.FieldParts;

namespace CsiProMax.Assistant.Sap2000;

/// <summary>
/// The field test's proof that cables, tendons, links and solids drawn in the Engine reach SAP2000 (Ahmed 2026-12-04:
/// "the modelling itself and going into the csi program should be complete"). In the Modeler's part each is drawn with
/// draw_sap_object on the model's own joints, so it goes into the .s2k SAP2000 opens; in the scratch SAP2000 each is
/// read back from SAP2000's own tables (connectivity and property rows, the link's LinkJoints word included, which is
/// written from memory until this check confirms it), then taken off again through SAP2000's API by the same tool, so
/// the analysis that follows is the model's as before.
/// </summary>
public static class SapObjectsRoundTrip
{
    public const string Cable = "CPM-CAB", Tendon = "CPM-TEN", LinkProperty = "CPM-LLIN", Solid = "CPM-SOLID";

    /// <summary>What the Modeler drew: kind, SAP2000's name for it, its joints' points and its property.</summary>
    private static readonly List<(string Kind, string Name, double[][] Points, string Property)> Drawn = [];

    public static void Define(FieldContext ctx)
    {
        Drawn.Clear();
        var link = ctx.Link;
        // A cable and a tendon section (SapFormRoundTrip defines the link property and the solid property).
        ctx.Tool("define_table_rows", new JsonObject { ["table"] = "Cable Section Definitions", ["name"] = Cable, ["rows"] = new JsonArray(new JsonObject { ["Material"] = "CPM-C35", ["Specify"] = "Diameter", ["Diameter"] = "0.025" }) }.ToJsonString(),
            null, "SAP2000 form Cable Section Data: a cable section for the drawn cable");
        ctx.Tool("define_table_rows", new JsonObject { ["table"] = "Tendon Section Definitions", ["name"] = Tendon, ["rows"] = new JsonArray(new JsonObject { ["ModelOpt"] = "Loads", ["PreType"] = "Post-Tensioned", ["Material"] = "CPM-C35", ["Specify"] = "Area", ["Area"] = "0.0001" }) }.ToJsonString(),
            null, "SAP2000 form Tendon Section Data: a tendon section for the drawn tendon");

        // One bay of the model: four base joints and the four above them, so every object ends on joints its frames have
        // (the .s2k writer gives a drawn end the joint the frames there use).
        var points = link.Points();
        if (points.Count == 0) { ctx.Fail("the Engine draws a cable, tendon, links and a solid", "the model has no joints"); return; }
        var zs = points.Select(p => Math.Round(p.Z, 6)).Distinct().OrderBy(z => z).ToList();
        if (zs.Count < 2) { ctx.Fail("the Engine draws a cable, tendon, links and a solid", "the model has one level of joints only"); return; }
        PointRow? At(double x, double y, double z) => points.FirstOrDefault(p => Math.Abs(p.X - x) < 1e-6 && Math.Abs(p.Y - y) < 1e-6 && Math.Abs(p.Z - z) < 1e-6);
        var bay = points.Where(p => Math.Abs(p.Z - zs[0]) < 1e-6).OrderBy(p => p.X).ThenBy(p => p.Y).Select(a =>
        {
            var b = points.Where(p => Math.Abs(p.Z - a.Z) < 1e-6 && Math.Abs(p.Y - a.Y) < 1e-6 && p.X > a.X + 1e-6).OrderBy(p => p.X).FirstOrDefault();
            var c = points.Where(p => Math.Abs(p.Z - a.Z) < 1e-6 && Math.Abs(p.X - a.X) < 1e-6 && p.Y > a.Y + 1e-6).OrderBy(p => p.Y).FirstOrDefault();
            var d = b is null || c is null ? null : At(b.X, c.Y, a.Z);
            return d is null ? null : new[] { a, b!, c!, d }.Select(p => new[] { p.X, p.Y, p.Z }).ToArray();
        }).FirstOrDefault(x => x is not null && x.All(p => At(p[0], p[1], zs[1]) is not null));
        if (bay is null) { ctx.Fail("the Engine draws a cable, tendon, links and a solid", "no bay of four joints with four above them was found"); return; }
        double[] Up(double[] p) => [p[0], p[1], zs[1]];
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
    }

    /// <summary>In the scratch SAP2000 that opened the .s2k: each drawn object is there, at its points, with its property; then it is taken off.</summary>
    public static void Check(FieldContext ctx)
    {
        var link = ctx.Link;
        foreach (var (kind, name, pts, prop) in Drawn.ToList())
            ctx.Step($"SAP2000 read the Engine's {kind} {name} ({(kind == "link" ? pts.Length + " joint link" : kind)}): its joints and its property", () =>
            {
                if (!FieldTest.IsLive(link)) throw new FieldSkipException("no CSI program is behind this stand-in, so there is no SAP2000 table to read back");
                var key = SapOtherObjectsKey(kind);
                var conn = Read(link, "Connectivity - " + key);
                var row = conn.Rows.FirstOrDefault(r => Get(conn, r, key) == name) ?? throw new FieldCheckException($"SAP2000 has no {kind} {name} in \"Connectivity - {key}\"");
                var at = link.Points().ToDictionary(p => p.Name, p => p, StringComparer.OrdinalIgnoreCase);
                var joints = kind == "solid" ? Enumerable.Range(1, 8).Select(i => Get(conn, row, "Joint" + i)).ToList() : new[] { Get(conn, row, "JointI"), Get(conn, row, "JointJ") }.Where(j => j.Length > 0).ToList();
                FieldContext.Expect(joints.Count == pts.Length, $"{name} has {joints.Count} joints in SAP2000, the Engine drew {pts.Length}");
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
                return $"joints {string.Join(" ", joints)}, {field} {prop}";
            });
        // Taken off again through SAP2000's API by the same tool, so the analysis is the model's own.
        foreach (var kind in Drawn.Select(d => d.Kind).Distinct().ToList())
        {
            var names = Drawn.Where(d => d.Kind == kind).Select(d => d.Name).ToList();
            ctx.Tool("draw_sap_object", new JsonObject { ["kind"] = kind, ["delete"] = true, ["objects"] = new JsonArray(names.Select(n => (JsonNode)n).ToArray()) }.ToJsonString(),
                r => FieldContext.Expect(Int(r["deleted"]) == names.Count, $"{names.Count} {kind} objects were to go: {r.ToJsonString()}"), $"tool draw_sap_object in SAP2000: delete the drawn {kind} objects");
        }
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
