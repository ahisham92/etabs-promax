using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.S2k;

/// <summary>
/// SAP2000 26.3's Define > Named Property Sets (Frame Modifiers, Area Modifiers, Frame Releases), Moving Loads (Paths,
/// Vehicles, Vehicles Classes, Moving Load Case Results Saved) and Floor Vibration (Excitation Sets), as pictured on
/// Ahmed's PC on 2026-12-17 (field/reference-forms/sap2000/Define): the forms carry SAP2000's own words, and their rows
/// are kept in SAP2000's own tables by its own field names, written into the .s2k and read back.
/// </summary>
static class SapNamedMovingFormsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Viewer() => File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));

    static string Sample(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", name));

    static JsonNode Run(OfflineEtabs link, object args) =>
        DefineTools.All.Single(x => x.Name == "define_table_rows").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);

    static List<Dictionary<string, string>> Rows(string text, string table) =>
        CsiTableText.Parse(text).FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? [];

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("sap2000 Define menu: Moving Loads, Floor Vibration and Named Property Sets open SAP2000's own forms", () =>
        {
            var v = Viewer();
            foreach (var s in new[] { "[\"Paths...\", \"m:ex:lanes\"]", "[\"Vehicles Classes...\", \"m:ex:classes\"]", "[\"Moving Load Case Results Saved...\", \"m:sapMoveSaved\"]", "[\"Excitation Sets...\", \"m:sapExcite\"]",
                "[\"Frame Modifiers...\", \"m:sapNs:fmod\"]", "[\"Area Modifiers...\", \"m:sapNs:amod\"]", "[\"Frame Releases...\", \"m:sapNs:frel\"]" })
                Check(v.Contains(s, StringComparison.Ordinal), "the menu item " + s);
            Check(!v.Contains("[\"Moving Load Cases...\", \"m:ex:mcases\"]", StringComparison.Ordinal), "SAP2000 26.3 has no Moving Load Cases item under Moving Loads");
        });
        yield return ("sap2000 Named Property Sets forms carry SAP2000 26.3's words (pictured 2026-12-17)", () =>
        {
            var v = Viewer();
            foreach (var s in new[] { "\"Frame Property Modifiers\"", "\"Frame Property Modifier Data\"", "\"Modifier Name\"", "\"Cross-section (axial) Area\"", "\"Shear Area in 2 direction\"", "\"Moment of Inertia about 3 axis\"",
                "\"Area Stiffness Modifier Data\"", "\"Membrane f11 Modifier\"", "\"Bending  m12 Modifier\"", "\"Shear  v23 Modifier\"", "\"Weight Modifier\"", "base: \"FMOD\"", "base: \"AMOD\"", "base: \"FREL\"",
                "\"Frame End Releases\"", "\"Frame End Release Data\"", "\"Release Name\"", "Frame Partial Fixity Springs", "Clear All Releases", "\"Shear Force 2 (Major)\"", "\"Moment 33 (Major)\"" })
                Check(v.Contains(s, StringComparison.Ordinal), "the words " + s);
        });
        yield return ("sap2000 Moving Loads and Floor Vibration forms carry SAP2000 26.3's words (pictured 2026-12-17)", () =>
        {
            var v = Viewer();
            foreach (var s in new[] { "\"Define Paths\"", "Add New Path Defined From Frames...", "\"Path Data\"", "Path Name", "Centerline Offset", "Reverse Order", "Reverse Sign", "Move Path...", "Maximum Discretization Length",
                "Discretization Length Not Greater Than 1/", "of Path Length", "\"Move Path\"", "Path Centerline Move Options", "Change Offset By Specified Amount", "Move Start to Specified Offset", "Change Path Centerline Offset By:",
                "\"Define Vehicles\"", "Add Vehicle...", "\"Vehicle Data\"", "Vehicle name", "Load Elevation", "Length Type", "Vehicle Remains Fully in Path", "\"Define Vehicle Classes\"", "Show auto classes",
                "\"Moving Load Case Results Saved\"", "Results Saved for All Moving Load Cases", "Correspondence", "Plane/Asolid Stresses", "Link Forces/Deformations", "Refinement Level", "Allow loads to reduce response severity.",
                "\"Define Excitation Set\"", "\"Edit Excitation Set\"", "Steady-State Analysis Options", "\"UNIFSS\"", "Last Frequency" })
                Check(v.Contains(s, StringComparison.Ordinal), "the words " + s);
        });
        yield return ("sap2000 named frame releases, area modifiers and moving load results saved: SAP2000's own fields, into the .s2k and back", () =>
        {
            var m = S2kReader.Read(Sample("sap2000-test-frame.s2k"), "Named").Model;
            var link = new OfflineEtabs(m);
            Run(link, new { table = "Frame Release Definitions", name = "FREL1", rows = new[] { new Dictionary<string, string> { ["PI"] = "No", ["M3I"] = "Yes", ["M3J"] = "Yes", ["StiffM3I"] = "100", ["StiffM3J"] = "0" } } });
            Run(link, new { table = "Area Stiffness Modifier Definitions", name = "AMOD1", rows = new[] { new Dictionary<string, string> { ["f11"] = "1", ["m11"] = "0.25", ["m22"] = "0.25", ["WeightMod"] = "1" } } });
            Run(link, new { table = "Bridge Response", name = "ALL", rows = new[] { new Dictionary<string, string> { ["Displs"] = "ALL", ["Frames"] = "None", ["Correspond"] = "No", ["SectCut"] = "Yes", ["CalcMethod"] = "Exact", ["NegLoadsOK"] = "No" } } });
            // One row for the whole model: a second takes the first's place.
            Run(link, new { table = "Bridge Response", name = "None", rows = new[] { new Dictionary<string, string> { ["Displs"] = "None", ["Frames"] = "ALL", ["CalcMethod"] = "4" } } });
            Check(m.DefinitionTables!["Bridge Response"].Count == 1, "one Bridge Response row");
            // ETABS's spring field is not SAP2000's.
            var etabsField = false;
            try { Run(link, new { table = "Frame Release Definitions", name = "FREL2", rows = new[] { new Dictionary<string, string> { ["PISpring"] = "1" } } }); }
            catch (Exception) { etabsField = true; }
            Check(etabsField, "ETABS's PISpring on a SAP2000 model");
            var text = S2kWriter.Write(m).Text;
            var rel = Rows(text, "FRAME RELEASE DEFINITIONS");
            Check(rel.Count == 1 && rel[0]["Name"] == "FREL1" && rel[0]["M3I"] == "Yes" && rel[0]["StiffM3I"] == "100", "the release row: " + string.Join(";", rel.Select(r => string.Join(",", r))));
            Check(Rows(text, "AREA STIFFNESS MODIFIER DEFINITIONS").Single()["m11"] == "0.25", "the area modifier row");
            Check(Rows(text, "BRIDGE RESPONSE").Single()["CalcMethod"] == "4", "the results saved row");
            var back = S2kReader.Read(text, "Named").Model.DefinitionTables!;
            Check(back["Frame Release Definitions"].Single()["StiffM3I"] == "100" && back["Area Stiffness Modifier Definitions"].Single()["Name"] == "AMOD1" && back["Bridge Response"].Single()["Frames"] == "ALL", "read back");
        });
        yield return ("etabs named frame releases keep ETABS's own fields; SAP2000's are refused there", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Rel", [6], [4], 1, 3.2));
            Run(link, new { table = "Frame Release Definitions", name = "R1", rows = new[] { new Dictionary<string, string> { ["M3I"] = "Yes", ["M3ISpring"] = "5" } } });
            Check(link.Model.DefinitionTables!["Frame Release Definitions"].Single()["M3ISpring"] == "5", "ETABS's spring field");
            var refused = false;
            try { Run(link, new { table = "Frame Release Definitions", name = "R2", rows = new[] { new Dictionary<string, string> { ["StiffM3I"] = "5" } } }); }
            catch (Exception) { refused = true; }
            Check(refused, "SAP2000's StiffM3I on an ETABS model");
            var areaRefused = false;
            try { Run(link, new { table = "Area Stiffness Modifier Definitions", name = "A1", rows = new[] { new Dictionary<string, string> { ["f11"] = "1" } } }); }
            catch (Exception) { areaRefused = true; }
            Check(areaRefused, "SAP2000's Area Stiffness Modifier Definitions on an ETABS model");
        });
    }
}
