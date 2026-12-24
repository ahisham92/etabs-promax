using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>
/// What SAFE has not is hidden on a SAFE model, not built (Ahmed 2026-12-17): functions, response spectrum, time history
/// and buckling cases, nonlinear hinges, nonlinear links and their acceptance criteria, auto lateral loads, shell uniform
/// load sets and master or similar stories. ETABS and SAP2000 keep them.
/// </summary>
static class SafeHiddenTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static OfflineEtabs Model(string target)
    {
        var link = new OfflineEtabs(Templates.ConcreteFrame("Hide", [6, 5], [4], 2, 3.2));
        link.Model.Target = target;
        return link;
    }

    static JsonObject Run(OfflineEtabs link, string tool, string json) =>
        (JsonObject)DefineTools.All.Concat(PropertyTools.All).Concat(HandTools.All).Concat(CaseTools.All).Concat(StructureTools.All).Single(x => x.Name == tool)
            .Invoke(JsonDocument.Parse(json).RootElement, link);

    static void Refused(OfflineEtabs link, string tool, string json, string says)
    {
        var before = ModelFile.ToJson(link.Model);
        try { Run(link, tool, json); }
        catch (ToolInputException ex)
        {
            Check(ex.Message.Contains(says, StringComparison.OrdinalIgnoreCase), $"{tool}: '{says}' expected in: {ex.Message}");
            Check(ModelFile.ToJson(link.Model) == before, $"{tool}: a refusal changed the model");
            return;
        }
        throw new Exception($"{tool} took {json}");
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("SAFE hidden: define_function is not a SAFE command, ETABS and SAP2000 keep it (Ahmed 2026-12-17)", () =>
        {
            Check(!ToolPrograms.Has("safe", "define_function"), "SAFE has no define_function");
            Check(ToolPrograms.Has("etabs", "define_function") && ToolPrograms.Has("sap2000", "define_function"), "ETABS and SAP2000 keep it");
            Check(ToolPrograms.Refusal("define_function", "safe")!.StartsWith("SAFE has no response spectrum or time history functions"), ToolPrograms.Refusal("define_function", "safe")!);
            Refused(Model("safe"), "delete_definition", """{"kind":"function","name":"F1"}""", "SAFE has no response spectrum or time history functions");
        });

        yield return ("SAFE hidden: the tables and load case types SAFE has not are refused on a SAFE model only", () =>
        {
            foreach (var t in new[] { "Hinge Definitions - Moment M3", "Frame Hinge Assignments - Auto Hinges", "Link Property Definitions - MultiLinear Elastic",
                "Link Property Definitions - Acceptance Criteria", "Functions - Response Spectrum - User", "Load Pattern Definitions - Auto Seismic - ASCE 7-16",
                "Load Case Definitions - Response Spectrum", "Load Case Definitions - Buckling", "Shell Uniform Load Sets" })
            {
                Check(ToolPrograms.SafeTableRefusal("safe", t)?.StartsWith("SAFE has no") == true, "SAFE refuses " + t);
                Check(ToolPrograms.SafeTableRefusal("etabs", t) is null && ToolPrograms.SafeTableRefusal("sap2000", t) is null, "ETABS and SAP2000 take " + t);
            }
            foreach (var t in new[] { "Link Property Definitions - Linear", "Link Property Definitions - Summary", "Load Case Definitions - Linear Static", "Load Pattern Definitions" })
                Check(ToolPrograms.SafeTableRefusal("safe", t) is null, "SAFE keeps " + t);
            foreach (var type in new[] { "Response Spectrum", "Linear Modal History", "Nonlinear Direct History", "Buckling" })
            {
                Check(ToolPrograms.SafeCaseRefusal("safe", type)?.Contains($"has no {type} load case") == true, "SAFE refuses a " + type + " case");
                Check(ToolPrograms.SafeCaseRefusal("etabs", type) is null, "ETABS takes a " + type + " case");
            }
            foreach (var type in ToolPrograms.SafeCaseTypes) Check(ToolPrograms.SafeCaseRefusal("safe", type) is null, "SAFE takes a " + type + " case");
        });

        yield return ("SAFE hidden: master and similar stories, frame hinges and hinge rows are refused on a SAFE model, kept on ETABS", () =>
        {
            var safe = Model("safe");
            string Stories(string extra) => "[" + string.Join(",", safe.Model.Stories.Skip(1).Select((x, i) =>
                $"{{\"name\":\"{x.Name}\",\"height\":{x.Height.ToString(System.Globalization.CultureInfo.InvariantCulture)}" + (i == safe.Model.Stories.Count - 2 ? extra : "") + "}")) + "]";
            Refused(safe, "define_stories", $$"""{"stories":{{Stories(",\"master\":true")}}}""", "SAFE has no master stories");
            Refused(safe, "define_stories", $$"""{"stories":{{Stories($",\"similar_to\":\"{safe.Model.Stories[1].Name}\"")}}}""", "SAFE has no similar stories");
            Refused(safe, "define_load_case", """{"name":"RS1","type":"Response Spectrum","loads":[{"accel":"U1","function":"F1","factor":1}]}""", "has no Response Spectrum load case");
            Refused(safe, "define_table_rows", """{"table":"Hinge Definitions - Moment M3","name":"H1","rows":[{"IsSymmetric":"Yes"}]}""", "SAFE has no nonlinear hinges");
            var beam = safe.Model.LineAssigns.First(x => safe.Model.Line(x.Label)!.Kind == LineKind.Beam);
            Refused(safe, "assign_frame_data", $$"""{"objects":["{{beam.Label}}@{{beam.Story}}"],"hinges":[{"at":0.1,"dof":"M3"}]}""", "SAFE has no nonlinear hinges");
            var etabs = Model("etabs");
            var m3 = EtabsHingeRoundTrip.All().First(h => h.Table == "Hinge Definitions - Moment M3");
            Run(etabs, "define_table_rows", new JsonObject { ["table"] = m3.Table, ["name"] = "H1", ["rows"] = new JsonArray(m3.Rows.Select(r => (JsonNode)new JsonObject(r.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value)))).ToArray()) }.ToJsonString());
            Check(etabs.Model.DefinitionTables?.GetValueOrDefault("Hinge Definitions - Moment M3")?.Exists(r => r["Name"] == "H1") == true, "ETABS keeps hinge rows");
        });

        yield return ("SAFE hidden: diaphragms, story splice and colour, and SAP2000's numbered link forms are refused on SAFE, kept elsewhere (Ahmed 2026-12-17)", () =>
        {
            foreach (var tool in new[] { "define_diaphragm", "assign_diaphragm_data" })
            {
                Check(!ToolPrograms.Has("safe", tool), "SAFE has no " + tool);
                Check(ToolPrograms.Has("etabs", tool) && ToolPrograms.Has("sap2000", tool), "ETABS and SAP2000 keep " + tool);
            }
            Refused(Model("safe"), "define_diaphragm", """{"name":"CPM-D1","semi_rigid":false}""", "SAFE has no diaphragms");
            foreach (var path in new[] { "stories[].splice", "stories[].splice_height", "stories[].color" })
                Check(!ToolPrograms.HasOption("safe", "define_stories", path) && ToolPrograms.HasOption("etabs", "define_stories", path), "only ETABS has " + path);
            foreach (var t in new[] { "Link Property Definitions 07 - Damper - Exponential", "Link Property Definitions 10 - Rubber Isolator" })
            {
                Check(ToolPrograms.SafeTableRefusal("safe", t)?.StartsWith("SAFE has no nonlinear link") == true, "SAFE refuses " + t);
                Check(ToolPrograms.SafeTableRefusal("sap2000", t) is null, "SAP2000 takes " + t);
            }
            Refused(Model("safe"), "define_table_rows", """{"table":"Link Property Definitions 01 - General","name":"CPM-SLDMP","rows":[{"LinkType":"Damper - Exponential","Mass":"0"}]}""", "SAFE has no nonlinear link");
            foreach (var t in new[] { "Link Property Definitions 01 - General", "Link Property Definitions 02 - Linear" })
                Check(ToolPrograms.SafeTableRefusal("safe", t) is null, "SAFE keeps " + t);
        });

        yield return ("SAFE hidden: work planes and joint panel zones are refused on a SAFE model, kept on ETABS (Ehab's SAFE 20.1 pictures, Ahmed 2026-12-21)", () =>
        {
            Check(!ToolPrograms.Has("safe", "define_work_plane"), "SAFE has no define_work_plane");
            Check(ToolPrograms.Has("etabs", "define_work_plane"), "ETABS keeps it");
            Check(!ToolPrograms.Has("sap2000", "define_work_plane"), "SAP2000 has none (Ahmed 2026-12-24)");
            var safe = Model("safe");
            var joint = safe.Model.PointAssigns.First();
            Refused(safe, "assign_joint_data", $$$"""{"objects":["{{{joint.Point}}}@{{{joint.Story}}}"],"tables":{"Joint Panel Zone Assignments":[{"PZFrom":"Elastic","DoublerPl":"0"}]}}""", "SAFE has no panel zones");
            var etabs = Model("etabs");
            var e = etabs.Model.PointAssigns.First();
            Run(etabs, "assign_joint_data", $$$"""{"objects":["{{{e.Point}}}@{{{e.Story}}}"],"tables":{"Joint Panel Zone Assignments":[{"PZFrom":"Elastic","DoublerPl":"0"}]}}""");
            Run(safe, "assign_joint_data", $$$"""{"objects":["{{{joint.Point}}}@{{{joint.Story}}}"],"tables":{"Joint Assignments - Additional Mass":[{"MassXY":"1.5","MassZ":"0"}]}}""");
        });

        yield return ("SAFE hidden: the frame section shapes SAFE 20.1's Section Shape list has not are refused on a SAFE model, kept on ETABS (Ehab's picture, 2026-12-21)", () =>
        {
            var safe = Model("safe");
            foreach (var shape in new[] { "Steel Pipe", "Steel Angle", "Steel Tube", "Nonprismatic", "SD Section" })
            {
                Refused(safe, "define_frame_shape", new JsonObject { ["name"] = "CPM-S", ["shape"] = shape }.ToJsonString(), $"SAFE has no {shape} section");
                Check(ToolPrograms.SafeShapeRefusal(Model("etabs").Model, "CPM-S", shape) is null, "ETABS takes a " + shape);
            }
            foreach (var shape in ToolPrograms.SafeFrameShapes)
                Check(ToolPrograms.SafeShapeRefusal(safe.Model, "CPM-S", shape) is null, "SAFE takes a " + shape);
            // The Engine's own form offers the same list.
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(page.Contains("const safeShapes = [" + string.Join(", ", ToolPrograms.SafeFrameShapes.Select(x => "\"" + x + "\"")) + "];"), "the form's safeShapes is the tool's list");
            // A section a file came with stays changeable.
            var steel = Model("safe");
            var mat = steel.Model.Materials.FirstOrDefault(m => m.Type == "Steel")?.Name;
            if (mat is null) { mat = "CPM-ST"; Run(steel, "define_material_data", """{"name":"CPM-ST","type":"Steel","values":{"E":200000000,"FY":355000,"FU":510000}}"""); }
            PropertyDefs.SetShape(steel.Model, "CPM-HELD", null, "Steel Pipe", mat, new Dictionary<string, double> { ["D"] = 0.3, ["TW"] = 0.01 });
            Check(ToolPrograms.SafeShapeRefusal(steel.Model, "CPM-HELD", "Steel Pipe") is null, "a pipe the file holds can be changed");
        });
    }
}
