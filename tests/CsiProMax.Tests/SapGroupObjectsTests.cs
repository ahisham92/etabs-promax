using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using CsiProMax.S2k;

namespace CsiProMax.Tests;

/// <summary>
/// Groups that hold SAP2000's cables, tendons, solids and links (2026-12-31): read, shown, assigned, pasted, and written to the .s2k and
/// the .SDB. A group of them was left out of the Engine before, kept in a file it saved and lost in a .s2k made from a .SDB.
/// CPM_SAP_CK3 = SAP2000's saves with one of each; CPM_SAP_CK13 = the folder of SAP2000's save with such groups. No .sdb is in the repo.
/// </summary>
static class SapGroupObjectsTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    const string Text = """
        TABLE:  "PROGRAM CONTROL"
           ProgramName=SAP2000   Version=26.3.0   CurrUnits="KN, m, C"

        TABLE:  "JOINT COORDINATES"
           Joint=1   CoordSys=GLOBAL   CoordType=Cartesian   XorR=0   Y=0   Z=0   SpecialJt=No
           Joint=2   CoordSys=GLOBAL   CoordType=Cartesian   XorR=1   Y=0   Z=0   SpecialJt=No
           Joint=3   CoordSys=GLOBAL   CoordType=Cartesian   XorR=0   Y=1   Z=0   SpecialJt=No
           Joint=4   CoordSys=GLOBAL   CoordType=Cartesian   XorR=1   Y=1   Z=0   SpecialJt=No
           Joint=5   CoordSys=GLOBAL   CoordType=Cartesian   XorR=0   Y=0   Z=1   SpecialJt=No
           Joint=6   CoordSys=GLOBAL   CoordType=Cartesian   XorR=1   Y=0   Z=1   SpecialJt=No
           Joint=7   CoordSys=GLOBAL   CoordType=Cartesian   XorR=0   Y=1   Z=1   SpecialJt=No
           Joint=8   CoordSys=GLOBAL   CoordType=Cartesian   XorR=1   Y=1   Z=1   SpecialJt=No

        TABLE:  "CONNECTIVITY - FRAME"
           Frame=1   JointI=1   JointJ=5   IsCurved=No

        TABLE:  "CONNECTIVITY - CABLE"
           Cable=C1   JointI=5   JointJ=8

        TABLE:  "CONNECTIVITY - TENDON"
           Tendon=T1   JointI=6   JointJ=7

        TABLE:  "CONNECTIVITY - LINK"
           Link=1   JointI=2   JointJ=6

        TABLE:  "CONNECTIVITY - SOLID"
           Solid=1   Joint1=1   Joint2=2   Joint3=3   Joint4=4   Joint5=5   Joint6=6   Joint7=7   Joint8=8

        TABLE:  "GROUPS 1 - DEFINITIONS"
           GroupName=G1   Selection=Yes
           GroupName=G2   Selection=Yes

        TABLE:  "GROUPS 2 - ASSIGNMENTS"
           GroupName=G1   ObjectType=Solid   ObjectLabel=1
           GroupName=G1   ObjectType=Link   ObjectLabel=1
           GroupName=G1   ObjectType=Frame   ObjectLabel=1
           GroupName=G1   ObjectType=Frame   ObjectLabel=C1
           GroupName=G1   ObjectType=Frame   ObjectLabel=T1

        END TABLE DATA
        """;

    static string Rows(Dictionary<string, List<Dictionary<string, string>>> t, string group = "") => string.Join(", ", (t.GetValueOrDefault("GROUPS 2 - ASSIGNMENTS") ?? [])
        .Where(r => group.Length == 0 || r["GroupName"] == group).Select(r => $"{r["GroupName"]}.{r["ObjectType"]} {r.GetValueOrDefault("ObjectLabel")}").Order(StringComparer.Ordinal));
    static string Written(StructuralModel m, string group = "") => Rows(CsiTableText.Parse(S2kWriter.Write(m).Text), group);
    static void Run(OfflineEtabs link, string tool, string args) => StructureTools.All.Concat(PropertyTools.All).First(t => t.Name == tool).Invoke(JsonDocument.Parse(args).RootElement, link);

    public static IEnumerable<(string, Action)> All()
    {
        const string all = "G1.Frame 1, G1.Frame C1, G1.Frame T1, G1.Link 1, G1.Solid 1";
        yield return ("sap2000 groups: a cable, a tendon, a solid and a link in a group are read, assigned, deleted and written to the .s2k", () =>
        {
            var link = new OfflineEtabs(S2kReader.Read(Text).Model);
            Check(GroupDefs.Groups(link.Model).First(g => g.Name == "G1").Members.Count == 5, "read: " + string.Join(";", GroupDefs.Groups(link.Model).First(g => g.Name == "G1").Members));
            Check(Written(link.Model) == all, "written as read: " + Written(link.Model));
            // A solid and a link of one name are two objects.
            Run(link, "assign_group_data", """{"group":"G2","kind":"solid","objects":["1"]}""");
            Check(Written(link.Model, "G2") == "G2.Solid 1", "the solid alone: " + Written(link.Model, "G2"));
            Run(link, "assign_group_data", """{"group":"G2","kind":"link","objects":["1"],"replace":true}""");
            Check(Written(link.Model, "G2") == "G2.Link 1", "Replace Group: " + Written(link.Model, "G2"));
            Run(link, "assign_group_data", """{"group":"G1","kind":"cable","objects":["C1"],"remove":true}""");
            Check(!Written(link.Model, "G1").Contains("Frame C1"), "Delete from Group: " + Written(link.Model, "G1"));
            Run(link, "draw_sap_object", """{"kind":"solid","delete":true,"objects":["1"]}""");
            Check(Written(link.Model, "G1") == "G1.Frame 1, G1.Frame T1, G1.Link 1", "a deleted solid leaves its group: " + Written(link.Model, "G1"));
            Run(link, "define_group", """{"name":"G1","delete":true}""");
            Check(Written(link.Model) == "G2.Link 1", "a deleted group takes its rows with it: " + Written(link.Model));
            try { Run(link, "assign_group_data", """{"group":"G2","kind":"link","objects":["9"]}"""); Check(false, "a link that is not there was taken"); }
            catch (Exception ex) when (ex.Message.Contains("no link 9", StringComparison.Ordinal)) { }
        });
        yield return ("sap2000 groups: no .e2k line names a solid, link, cable or tendon, which ETABS has not in a group", () =>
        {
            var e2k = E2kWriter.Write(S2kReader.Read(Text).Model);
            Check(!e2k.Split('\n').Any(GroupDefs.IsOther) && e2k.Contains("GROUP \"G1\"", StringComparison.Ordinal), "the .e2k");
        });

        var ck3 = Path.Combine(Environment.GetEnvironmentVariable("CPM_SAP_CK3") ?? "", "CK3-collapse-tendon.sdb");
        if (File.Exists(ck3)) yield return ("sap2000 groups: the four kinds go into a group of the .SDB, come back, and a deleted solid and link leave it", () =>
        {
            var work = Directory.CreateTempSubdirectory("cpm-groups").FullName;
            try
            {
                string Save(string from, string name, Action<OfflineEtabs> change)
                {
                    var link = new OfflineEtabs(SdbSave.Open(from));
                    change(link);
                    var to = Path.Combine(work, name);
                    var r = SdbSave.Save(from, link.Model, to);
                    Check(r.Written && r.Refused.Count == 0, name + ": " + string.Join("; ", r.Refused));
                    return to;
                }
                string Of(string sdb, string group) => Rows(CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sdb)).Text), group);
                var made = Save(ck3, "a.sdb", link =>
                {
                    foreach (var (kind, name) in new[] { ("solid", "Q-1"), ("solid", "Q-2"), ("link", "LQ1"), ("cable", "CQ1"), ("tendon", "TQ2") })
                        Run(link, "assign_group_data", $$"""{"group":"GMIX","kind":"{{kind}}","objects":["{{name}}"]}""");
                });
                Check(Of(made, "GMIX") == "GMIX.Frame CQ1, GMIX.Frame TQ2, GMIX.Link LQ1, GMIX.Solid Q-1, GMIX.Solid Q-2", "in the .SDB: " + Of(made, "GMIX"));
                Check(GroupDefs.Groups(SdbSave.Open(made)).First(g => g.Name == "GMIX").Members.Count == 5, "opened again");
                var fewer = Save(made, "b.sdb", link => Run(link, "assign_group_data", """{"group":"GMIX","kind":"solid","objects":["Q-1"],"remove":true}"""));
                Check(Of(fewer, "GMIX") == "GMIX.Frame CQ1, GMIX.Frame TQ2, GMIX.Link LQ1, GMIX.Solid Q-2", "one taken out: " + Of(fewer, "GMIX"));
            }
            finally { Directory.Delete(work, true); }
        });

        foreach (var (name, text) in new[] { ("CK13-sap", ".$2k"), ("CK13-all", ".s2k") })
            if (Path.Combine(Environment.GetEnvironmentVariable("CPM_SAP_CK13") ?? "", name + ".sdb") is var file && File.Exists(file)) yield return ($"sap2000 groups: {name}, SAP2000's own save with such groups, reads as SAP2000 exports it, and its .s2k is written the same", () =>
            {
                var saps = File.ReadAllText(Path.ChangeExtension(file, text));
                var (ours, sap) = (Rows(CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(file)).Text)), Rows(CsiTableText.Parse(saps)));
                Check(sap.Contains("Solid", StringComparison.Ordinal) && ours == sap, $"SAP2000's:\n{sap}\nours:\n{ours}");
                Check(Written(S2kReader.Read(saps).Model, "GMIX") == Rows(CsiTableText.Parse(saps), "GMIX"), "the .s2k: " + Written(S2kReader.Read(saps).Model, "GMIX"));
                // The two kinds SAP2000's import left out, and one taken out, on its own save: what the engineer then opens in SAP2000.
                var link = new OfflineEtabs(SdbSave.Open(file));
                Run(link, "assign_group_data", """{"group":"GCAB","kind":"cable","objects":["CQ1"]}""");
                Run(link, "assign_group_data", """{"group":"GTEN","kind":"tendon","objects":["TQ1","TQ2"]}""");
                Run(link, "assign_group_data", """{"group":"GSOL","kind":"solid","objects":["Q-1"]}""");
                Run(link, "assign_group_data", """{"group":"GMIX","kind":"link","objects":["LQ1"],"remove":true}""");
                var made = Path.Combine(Path.GetTempPath(), name + "-ours.sdb");
                try
                {
                    var r = SdbSave.Save(file, link.Model, made);
                    Check(r.Written && r.Refused.Count == 0, string.Join("; ", r.Refused));
                    var rows = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(made)).Text);
                    Check(Rows(rows, "GCAB") == "GCAB.Frame CQ1" && Rows(rows, "GTEN") == "GTEN.Frame TQ1, GTEN.Frame TQ2" && Rows(rows, "GSOL") == "GSOL.Solid Q-1, GSOL.Solid Q-2" && !Rows(rows, "GMIX").Contains("Link", StringComparison.Ordinal), "changed: " + Rows(rows));
                    if (Environment.GetEnvironmentVariable("CPM_SAP_CK13_OUT") is { Length: > 0 } to) File.Copy(made, Path.Combine(to, name + "-ours.sdb"), true);
                }
                finally { File.Delete(made); }
                // A list longer than its count after an import: the count is the objects', the rest 0.
                foreach (var g in ProgramModel.Open(file).Section(1).Field("Groups")!.Items!)
                    foreach (var (count, places) in g.Items!.Skip(19).Take(5).Select(p => (p.Items![0].Number, (p.Items[1].Items ?? []).Select(v => v.Number).ToList()))) Check(places.Take((int)count).All(p => p > 0) && places.Skip((int)count).All(p => p == 0), $"a count of {count} for {places.Count(p => p > 0)} objects");
            });
    }
}
