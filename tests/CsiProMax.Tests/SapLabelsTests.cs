using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using CsiProMax.S2k;

namespace CsiProMax.Tests;

/// <summary>SAP2000's Edit > Change Labels on a SAP2000 model: one by one and Auto Relabel, with everything that names the object
/// following, and written in its place in the .SDB (Ahmed 2026-12-24).</summary>
static class SapLabelsTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    static JsonElement Run(OfflineEtabs link, object args)
    {
        var node = EditTools.All.Single(t => t.Name == "relabel_objects").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);
        return JsonDocument.Parse(node!.ToString()!).RootElement;
    }

    static string Refused(OfflineEtabs link, object args)
    {
        var was = ModelFile.ToJson(link.Model);
        try { Run(link, args); }
        catch (Exception ex) when (ex is ToolInputException or EtabsException or ArgumentException)
        {
            Check(ModelFile.ToJson(link.Model) == was, "a refusal changed the model");
            return ex.Message;
        }
        throw new Exception("taken: " + JsonSerializer.Serialize(args));
    }

    const string Text = """
        TABLE:  "PROGRAM CONTROL"
           ProgramName=SAP2000   Version=26.3.0   CurrUnits="KN, m, C"

        TABLE:  "JOINT COORDINATES"
           Joint=1   CoordSys=GLOBAL   CoordType=Cartesian   XorR=0   Y=0   Z=0   SpecialJt=No   GlobalX=0   GlobalY=0   GlobalZ=0
           Joint=2   CoordSys=GLOBAL   CoordType=Cartesian   XorR=5   Y=0   Z=0   SpecialJt=No   GlobalX=5   GlobalY=0   GlobalZ=0
           Joint=3   CoordSys=GLOBAL   CoordType=Cartesian   XorR=5   Y=0   Z=4   SpecialJt=No   GlobalX=5   GlobalY=0   GlobalZ=4

        TABLE:  "CONNECTIVITY - FRAME"
           Frame=1   JointI=1   JointJ=2   IsCurved=No
           Frame=2   JointI=2   JointJ=3   IsCurved=No

        TABLE:  "JOINT RESTRAINT ASSIGNMENTS"
           Joint=1   U1=Yes   U2=Yes   U3=Yes   R1=No   R2=No   R3=No

        TABLE:  "LOAD PATTERN DEFINITIONS"
           LoadPat=1   DesignType=Dead   SelfWtMult=1

        TABLE:  "JOINT LOADS - FORCE"
           Joint=3   LoadPat=1   CoordSys=GLOBAL   F1=1   F2=2   F3=3   M1=0   M2=0   M3=0

        TABLE:  "GROUPS 1 - DEFINITIONS"
           GroupName=G1   Selection=Yes

        TABLE:  "GROUPS 2 - ASSIGNMENTS"
           GroupName=G1   ObjectType=Joint   ObjectLabel=3
           GroupName=G1   ObjectType=Frame   ObjectLabel=2

        END TABLE DATA
        """;

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sap2000 change labels: swaps, one by one, Auto Relabel, and groups, loads and supports follow", () =>
        {
            var model = S2kReader.Read(Text).Model;
            var link = new OfflineEtabs(model);
            Check(Run(link, new { joints = new Dictionary<string, string> { ["1"] = "3", ["3"] = "1" }, frames = new Dictionary<string, string> { ["2"] = "COL A" } }).GetProperty("relabelled").GetInt32() == 3, "three names");
            var t = SdbSave.Tables(link.Model);
            string One(string table, string key) => t[table][0][key];
            Check(One("JOINT RESTRAINT ASSIGNMENTS", "Joint") == "3", "the support's joint");
            Check(One("JOINT LOADS - FORCE", "Joint") == "1" && One("JOINT LOADS - FORCE", "LoadPat") == "1" && One("JOINT LOADS - FORCE", "F1") == "1", "the load's joint, its pattern left alone");
            Check(t["CONNECTIVITY - FRAME"].Any(r => r["Frame"] == "COL A" && r["JointI"] == "2" && r["JointJ"] == "1"), "the frame and its joints");
            Check(t["GROUPS 2 - ASSIGNMENTS"].Any(r => r["ObjectType"] == "Joint" && r["ObjectLabel"] == "1") && t["GROUPS 2 - ASSIGNMENTS"].Any(r => r["ObjectType"] == "Frame" && r["ObjectLabel"] == "COL A"), "the group");
            Check(link.Model.Target == "sap2000" && link.Unsaved, "still a SAP2000 model, with a change to save");

            Run(link, new { auto = new[] { "joint" }, prefix = "J", next = 10, increment = 5, digits = 3, first = "X", second = "Z" });
            t = SdbSave.Tables(link.Model);
            Check(string.Join(",", t["JOINT COORDINATES"].OrderBy(r => r["Joint"]).Select(r => r["Joint"] + "@" + r["XorR"] + "/" + r["Z"])) == "J010@0/0,J015@5/0,J020@5/4", "Auto Relabel in X, then Z");
            Check(t["JOINT LOADS - FORCE"][0]["Joint"] == "J020", "the load follows Auto Relabel");

            Check(Refused(link, new { joints = new Dictionary<string, string> { ["J010"] = "j015" } }).Contains("Two joints", StringComparison.Ordinal), "a name in use");
            Check(Refused(link, new { joints = new Dictionary<string, string> { ["99"] = "5" } }).Contains("no joint 99", StringComparison.Ordinal), "a joint that is not there");
        });

        // On the real files: CPM_SAP_BUTTONS=<model.sdb> (P01, Model-B).
        if (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") is { Length: > 0 } file && File.Exists(file))
        {
            void Saved(string what, object args)
            {
                var link = new OfflineEtabs(SdbSave.Open(file));
                var n = Run(link, args).GetProperty("relabelled").GetInt32();
                Check(n > 0, "nothing relabelled");
                var output = Path.Combine(Path.GetTempPath(), "cpm-labels-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                try
                {
                    var r = SdbSave.Save(file, link.Model, output);
                    Check(r.Written, $"{what}: refused: " + string.Join("; ", r.Refused.Take(5)));
                    var (a, b) = (SdbSave.Tables(link.Model), SdbSave.Tables(SdbSave.Open(output)));
                    foreach (var k in a.Keys.Union(b.Keys))
                    {
                        static List<string> Of(Dictionary<string, List<Dictionary<string, string>>> t, string k) => [.. (t.GetValueOrDefault(k) ?? []).Select(r => string.Join("|", r.OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value))).Order(StringComparer.Ordinal)];
                        Check(Of(a, k).SequenceEqual(Of(b, k)), $"{what}: {k} is not the same after the save: " + string.Join(" / ", Of(a, k).Except(Of(b, k)).Take(2)) + " <> " + string.Join(" / ", Of(b, k).Except(Of(a, k)).Take(2)));
                    }
                    Console.WriteLine($"  {what}: {n} names, {string.Join("; ", r.Edits.Take(4))}");
                }
                finally { File.Delete(output); }
            }
            yield return ("sap2000 change labels on the real file: Auto Relabel of every joint, frame and area is saved", () => Saved("auto", new { auto = new[] { "joint", "frame", "area" } }));
            yield return ("sap2000 change labels on the real file: Auto Relabel with a prefix is saved", () => Saved("prefix", new { auto = new[] { "joint", "frame", "area" }, prefix = "N", digits = 5, first = "X", second = "Y" }));
            foreach (var (field, table, key) in new[] { ("joints", "JOINT COORDINATES", "Joint"), ("frames", "CONNECTIVITY - FRAME", "Frame"), ("areas", "CONNECTIVITY - AREA", "Area"), ("solids", "CONNECTIVITY - SOLID", "Solid"), ("frame_sections", "FRAME SECTION PROPERTIES 01 - GENERAL", "SectionName"),
                ("area_sections", "AREA SECTION PROPERTIES", "Section"), ("load_cases", "LOAD CASE DEFINITIONS", "Case"), ("load_patterns", "LOAD PATTERN DEFINITIONS", "LoadPat"), ("materials", "MATERIAL PROPERTIES 01 - GENERAL", "Material") })
                yield return ($"sap2000 change labels on the real file: {field}, two swapped and one new, are saved", () =>
                {
                    var names = (SdbSave.Tables(SdbSave.Open(file)).GetValueOrDefault(table) ?? []).Select(r => r[key]).Distinct().ToList();
                    if (names.Count == 0) { Console.WriteLine($"  no {field} in the file"); return; }
                    var map = new Dictionary<string, string> { [names[^1]] = "CPM NEW" };
                    if (names.Count > 2 && field is "joints" or "frames" or "areas") (map[names[0]], map[names[1]]) = (names[1], names[0]);
                    Saved(field, new Dictionary<string, object> { [field] = map });
                });
        }
    }
}
