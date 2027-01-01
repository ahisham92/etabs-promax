using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>Files for the checks on the PC of what 0.5.2 left open (after-0.5.2/gaps.md; Ahmed 2027-01-01): made only where CPM_GAPS_OUT names a
/// folder. Each text file stands beside ETABS's own model of the same, for ETABS to import it and compare the two.</summary>
static class GapFilesTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_GAPS_OUT") is not { Length: > 0 } to) yield break;
        const string saves = "/mnt/project-files/pc-captures/tonight/sapsaves26/results";
        foreach (var (set, name) in new[] { ("PREFSOV", "OV01"), ("PREFSOV", "OV03"), ("PREFS2", "OW11"), ("PREFS2", "OW12"), ("PREFS2", "OW14"), ("PREFS2", "OW16"), ("PREFS2", "OW39"), ("PREFS2", "OW42"), ("PREFS2", "OW50"), ("PREFS2", "OW58") })
            yield return ($"gap files: {name}'s overwrites as our .e2k", () =>
            {
                var file = $"{saves}/{set}/{name}/{name}.EDB";
                var left = new List<string>();
                File.WriteAllText(Path.Combine(to, name + ".e2k"), E2kWriter.Write(EdbSave.Open(file), null, left));
                File.Copy(file, Path.Combine(to, name + ".EDB"), true);
                File.WriteAllLines(Path.Combine(to, name + "-left.txt"), left);
            });
        yield return ("gap files: a spline beam in kip and ft", () =>
        {
            var m = ModelUnits.Convert(EdbSave.Open("/mnt/project-files/pc-captures/refused-5/DIV0.EDB"), new CsiProMax.Model.Units { Force = "kip", Length = "ft", Temperature = "F" });
            File.WriteAllText(Path.Combine(to, "CURFT.e2k"), E2kWriter.Write(m, null, []));
        });
        foreach (var (kind, types) in SapTemplates.Types)
            foreach (var (type, i) in types.Select((t, i) => (t, i)))
                yield return ($"gap files: SAP2000's template {type} as .sdb", () =>
                {
                    var link = new OfflineEtabs();
                    ModelerTools.All.Single(x => x.Name == "new_model").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { title = "T", program = "sap2000", template = kind, sap = new { type } })).RootElement, link);
                    var name = kind + "-" + (i + 1);
                    link.SaveAsProgramFile(Path.Combine(to, name + ".sdb"));
                    File.AppendAllText(Path.Combine(to, "expect-sdb.txt"), $"{name}|{link.Model.LineAssigns.Count}|{link.Model.AreaAssigns.Count}|{type}\n");
                });
    }
}
