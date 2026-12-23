using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;

/// <summary>File > Import > Database Tables, Add to Existing Model with every Import Option on ignore, on a model with two
/// floors on the same corners under two labels on other stories (the run copy's F238 on LVL 04/05-TOC and F281 below,
/// every-command rerun 2026-12-15): the model's own tables added to it change nothing. The file's F281 was taken for F238
/// (the first object on that place) and F238 gained F281's stories.</summary>
static class TableImportSamePlaceTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static StructuralModel Model()
    {
        var m = Templates.ConcreteFrame("Frame", [6, 5], [4], 3, 3.2);
        var floor = m.Areas.First(a => a.Kind == AreaKind.Floor && m.AreaAssigns.Count(x => x.Label == a.Label) > 1);
        var twin = new AreaObject { Label = "F99", Kind = floor.Kind, PointNames = [.. floor.PointNames], StoriesBelow = [.. floor.StoriesBelow] };
        m.Areas.Insert(0, twin);
        var moved = m.AreaAssigns.First(x => x.Label == floor.Label);
        m.AreaLoads.RemoveAll(l => l.Object == floor.Label && l.Story == moved.Story);
        moved.Label = twin.Label;
        return m;
    }

    static string E2k(StructuralModel m)
    {
        var savedAt = E2kWriter.SavedAt; // the whole run's fixed time, put back after
        E2kWriter.SavedAt = new DateTime(2026, 12, 15, 12, 0, 0);
        try { return E2kWriter.Write(m); } finally { E2kWriter.SavedAt = savedAt; }
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("import_tables_file: Add to Existing Model, ignoring what the model has, keeps two floors on the same corners as they were", () =>
        {
            var m = Model();
            var folder = Path.Combine(Path.GetTempPath(), "cpm-import-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(folder);
            try
            {
                var path = Path.Combine(folder, "tables.xml");
                File.WriteAllText(path, FileMenuTools.Xml("Frame", ModelTables.Export(m).Where(t => t.Rows.Count > 0)));
                var link = new OfflineEtabs(Model());
                var args = new { path, mode = "add", options = new { objects_same_name = "ignore", other_same_name = "ignore", joints_same_location = "ignore", objects_same_location = "ignore" } };
                FileImportTools.All.Single(x => x.Name == "import_tables_file").Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);
                var (now, was) = (E2k(link.Model).Split('\n'), E2k(m).Split('\n'));
                var at = Enumerable.Range(0, Math.Min(now.Length, was.Length)).FirstOrDefault(i => now[i] != was[i], -1);
                Check(at < 0 && now.Length == was.Length, $"the model changed at line {at}: {(at < 0 ? "" : was[at].Trim() + " became " + now[at].Trim())}");
            }
            finally { Directory.Delete(folder, true); }
        });
    }
}
