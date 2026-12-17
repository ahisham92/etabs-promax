using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.CsiTables;
using static CsiProMax.Assistant.FieldParts;

namespace CsiProMax.Assistant.Sap2000;

/// <summary>
/// The field test's steps for SAP2000's Define > Foundation Properties, Draw Isolated Foundation, Draw Strip Foundation
/// and Edit > Extrude's Advanced tab (an extrusion path), as SAP2000 26.3 makes them on Ahmed's PC 2026-12-04
/// (pc-captures/sap2000-objects/part1 and part3). They work on a copy of the Modeler's SAP2000 file, opened as a SAP2000
/// model, so the model the scratch SAP2000 analyses is the one before: a footing's compression-only springs and its
/// spider frames would change that run. The copy is written as a .s2k beside the other, read back, and must hold what was
/// drawn: the shells with their springs, the 4 spider frames of each column point, the rigid FFIX-1 link of each, and the
/// frames and areas along the path.
/// </summary>
public static class SapFoundationsRoundTrip
{
    public const string Footing = "CPM-FOOT", Strip = "CPM-STRIP";

    public static void Modeler(FieldContext ctx, string s2k)
    {
        const string what = "SAP2000 foundations and the extrusion path in the Engine";
        OfflineEtabs sap;
        try
        {
            var model = CsiProMax.S2k.S2kReader.Read(File.ReadAllText(s2k), ModelerFieldSteps.ModelName).Model;
            model.Target = "sap2000";
            sap = new OfflineEtabs(model, "");
        }
        catch (Exception ex) { ctx.Fail(what, $"the Modeler's .s2k could not be opened again: {ex.Message}"); return; }
        var points = sap.Points();
        if (points.Count == 0) { ctx.Fail(what, "the .s2k has no joints"); return; }
        // Away from the model, at its lowest level: nothing of the model is under the footings or the path.
        double x0 = points.Max(p => p.X) + 20, y0 = points.Min(p => p.Y), z0 = points.Min(p => p.Z);
        var frameSection = sap.Model.FrameSections.FirstOrDefault()?.Name;
        var areaSection = sap.Model.ShellSections.FirstOrDefault()?.Name;
        if (frameSection is null || areaSection is null) { ctx.Fail(what, "the .s2k has no frame or area section"); return; }

        var main = ctx.Link;
        ctx.Link = sap;
        try
        {
            int frames = sap.Frames().Count, areas = sap.Areas().Count, before = areas;
            // The areas with springs before the footings: the Assign > Area spring form's area (Face Bottom, SAP2000's own word
            // since Ehab's SAP2000 24 field test, issue 802) is one of them and is not a footing shell.
            var own = (CsiTableText.Parse(File.ReadAllText(s2k)).TryGetValue("AREA SPRING ASSIGNMENTS", out var sprung) ? sprung : [])
                .Select(r => r.GetValueOrDefault("Area")).OfType<string>().ToHashSet(StringComparer.Ordinal);
            ctx.Tool("sap_foundation_properties", new JsonObject { ["set"] = new JsonObject { ["name"] = Footing, ["type"] = "Isolated Footing", ["lx"] = 2, ["ly"] = 2, ["t"] = 0.6, ["mesh_size"] = 1 } }.ToJsonString(),
                a => FieldContext.Expect((a["properties"] as JsonArray)?.Any(p => p?["Name"]?.GetValue<string>() == Footing && p["Lx"]?.GetValue<string>() == "2") == true, a.ToJsonString()),
                "tool sap_foundation_properties, SAP2000's Define > Foundation Properties: an isolated footing 2 x 2, 0.6 thick");
            ctx.Tool("sap_foundation_properties", new JsonObject { ["set"] = new JsonObject { ["name"] = Strip, ["type"] = "Combined Footing", ["ly"] = 2, ["l1"] = 1, ["l2"] = 1, ["t"] = 0.6, ["mesh_size"] = 1 } }.ToJsonString(),
                a => FieldContext.Expect((a["properties"] as JsonArray)?.Count >= 2, a.ToJsonString()), "tool sap_foundation_properties: a combined footing for a strip");
            ctx.Tool("draw_sap_foundation", new JsonObject { ["kind"] = "isolated", ["property"] = Footing, ["points"] = new JsonArray(new JsonArray(x0, y0, z0)) }.ToJsonString(),
                a => FieldContext.Expect(sap.Frames().Count == frames + 4 && sap.Areas().Count == areas + 16, $"an isolated footing 2 x 2 with a mesh of 1 is 16 shells and 4 spider frames; the model has {sap.Frames().Count - frames} frames and {sap.Areas().Count - areas} areas more: {a.ToJsonString()}"),
                "tool draw_sap_foundation, SAP2000's Draw Isolated Foundation: 16 shells and 4 spider frames");
            frames = sap.Frames().Count; areas = sap.Areas().Count;
            ctx.Tool("draw_sap_foundation", new JsonObject { ["kind"] = "strip", ["property"] = Strip, ["points"] = new JsonArray(new JsonArray(x0, y0 + 10, z0), new JsonArray(x0 + 4, y0 + 10, z0)) }.ToJsonString(),
                a => FieldContext.Expect(sap.Frames().Count == frames + 8 && sap.Areas().Count > areas, $"a strip through 2 points has 8 spider frames and its shells; the model has {sap.Frames().Count - frames} frames and {sap.Areas().Count - areas} areas more: {a.ToJsonString()}"),
                "tool draw_sap_foundation, SAP2000's Draw Strip Foundation: through 2 points");
            frames = sap.Frames().Count; areas = sap.Areas().Count;
            var footingShells = areas - before;
            var path = new JsonArray(new JsonArray(0, 0, 0), new JsonArray(0, 0, 1), new JsonArray(1, 0, 2));
            ctx.Tool("extrude_along_path", new JsonObject { ["what"] = "points", ["points"] = new JsonArray(new JsonArray(x0, y0 + 20, z0)), ["path"] = path.DeepClone(), ["section"] = frameSection }.ToJsonString(),
                a => FieldContext.Expect(Int(a["frames"]) == 2 && sap.Frames().Count == frames + 2, a.ToJsonString()), "tool extrude_along_path, SAP2000's Extrude Points to Frames/Cables, Advanced: 2 frames along a 3 point path");
            ctx.Tool("extrude_along_path", new JsonObject { ["what"] = "lines", ["lines"] = new JsonArray(new JsonArray(x0, y0 + 30, z0, x0 + 2, y0 + 30, z0)), ["path"] = path.DeepClone(), ["section"] = areaSection }.ToJsonString(),
                a => FieldContext.Expect(Int(a["areas"]) == 2 && sap.Areas().Count == areas + 2, a.ToJsonString()), "tool extrude_along_path, SAP2000's Extrude Lines to Areas, Advanced: 2 areas along the path");

            // Written as SAP2000's text file and read back: the footings' springs, spider frames and links are in it.
            var name = ModelerFieldSteps.ModelName + "-foundations";
            var saved = ctx.Tool("save_model_s2k", new JsonObject { ["name"] = name, ["folder"] = ctx.Folder }.ToJsonString(),
                a => FieldContext.Expect(Int(a["frames"]) == sap.Frames().Count && Int(a["areas"]) == sap.Areas().Count, $"the model has {sap.Frames().Count} frames and {sap.Areas().Count} areas; the .s2k has {a["frames"]} and {a["areas"]}"),
                "tool save_model_s2k: the model with the footings and the extrusions");
            if (saved?["saved"]?.GetValue<string>() is not { } file) return;
            ctx.Step("the footings are in the .s2k: shells with their springs, spider frames and FFIX-1 links", () =>
            {
                var t = CsiTableText.Parse(File.ReadAllText(file));
                List<Dictionary<string, string>> Rows(string table) => t.TryGetValue(table, out var r) ? r : [];
                var spiders = Rows("FRAME SECTION ASSIGNMENTS").Count(r => (r.GetValueOrDefault("AnalSect") ?? "").StartsWith("FOUND_RECT", StringComparison.Ordinal));
                FieldContext.Expect(spiders == 12, $"12 spider frames (4 for the footing, 8 for the strip's 2 points) were drawn; the file has {spiders}");
                var links = Rows("LINK PROPERTY ASSIGNMENTS").Count(r => r.GetValueOrDefault("LinkProp") == "FFIX-1");
                FieldContext.Expect(links == 3, $"3 FFIX-1 links (the footing and the strip's 2 points) were drawn; the file has {links}");
                // Every footing shell has a compression-only spring on its bottom face (the model's own areas are left out).
                var bottoms = Rows("AREA SPRING ASSIGNMENTS").Where(r => r.GetValueOrDefault("Face") == "Bottom" && r.GetValueOrDefault("SimpleType") == "Compression Only").Select(r => r.GetValueOrDefault("Area")).Where(a => a is not null && !own.Contains(a)).ToHashSet(StringComparer.Ordinal);
                FieldContext.Expect(bottoms.Count == footingShells, $"each of the {footingShells} footing shells has a compression-only spring on its bottom face; {bottoms.Count} have");
                return $"{footingShells} shells with springs, {spiders} spider frames, {links} FFIX-1 links";
            });
        }
        finally { ctx.Link = main; }
    }
}
