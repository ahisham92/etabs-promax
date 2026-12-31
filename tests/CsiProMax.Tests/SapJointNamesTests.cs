using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>A SAP2000 model's joints under SAP2000's own names: a joint called J00 was shown as 1, so nobody could find it (2026-12-31).</summary>
static class SapJointNamesTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static List<string> Points(OfflineEtabs link) => [.. ((JsonArray)Pack.Build(link, [], [], [], null, null, withTables: false).Content["model"]!["points"]!).Select(p => p!.ToJsonString())];

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sap joint names: the page gets each joint's own SAP2000 name, and an ETABS model gets none", () =>
        {
            var file = Path.Combine(Path.GetTempPath(), "cpm-joints-" + Guid.NewGuid().ToString("N")[..8] + ".s2k");
            try
            {
                File.WriteAllText(file, """
                    TABLE:  "PROGRAM CONTROL"
                       ProgramName=SAP2000   Version=26.3.0   CurrUnits="KN, m, C"
                    TABLE:  "JOINT COORDINATES"
                       Joint=J00   CoordSys=GLOBAL   CoordType=Cartesian   XorR=0   Y=0   Z=0   SpecialJt=No   GlobalX=0   GlobalY=0   GlobalZ=0
                       Joint=TOP   CoordSys=GLOBAL   CoordType=Cartesian   XorR=0   Y=0   Z=3   SpecialJt=No   GlobalX=0   GlobalY=0   GlobalZ=3
                    TABLE:  "CONNECTIVITY - FRAME"
                       Frame=C1   JointI=J00   JointJ=TOP   IsCurved=No
                    END TABLE DATA
                    """);
                var link = new OfflineEtabs(OfflineEtabs.Open(file).Model);
                var points = Points(link);
                Check(points.Count == 2 && points.Any(p => p.EndsWith(",0,0,0,\"J00\"]")) && points.Any(p => p.EndsWith(",0,0,3,\"TOP\"]")), string.Join(" ", points));
            }
            finally { File.Delete(file); }
            Check(Points(new OfflineEtabs(CsiProMax.Assistant.ModelerCheck.Scratch())).All(p => JsonNode.Parse(p)!.AsArray().Count == 4), "an ETABS joint has its number and place alone");
        });
    }
}
