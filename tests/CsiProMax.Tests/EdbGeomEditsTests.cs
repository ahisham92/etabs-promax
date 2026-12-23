using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Geometry edits learned from ETABS 23.2's final saves of 2026-12-16 (pc-captures/tonight/results/FINALSAVES): the first
/// grid system renamed (FS19, VD02-spandrel's G1 renamed CPM-G1). The save test needs those files (CPM_FINALSAVES, or the
/// project mount); the plan test runs anywhere.
/// </summary>
static class EdbGeomEditsTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    const string Mount = "/mnt/project-files/pc-captures/tonight";

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb geometry: define_grids system_name renames the system's grid lines and default dimension lines too (FS19)", () =>
        {
            var m = E2kReader.Read(E2kWriter.Write(Templates.ConcreteFrame("Geo", [6, 5], [4], 2, 3.2)));
            var was = m.GridSystem;
            (m.DimensionLines ??= []).Add(new DimensionLine { DefaultSystem = was });
            foreach (var g in m.Grids) g.System = was;
            var link = new OfflineEtabs(m);
            var grids = m.Grids.Select(g => new { label = g.Label, direction = g.Direction, coordinate = g.Coordinate }).ToList();
            HandTools.All.Single(x => x.Name == "define_grids").Invoke(JsonDocument.Parse(JsonSerializer.Serialize(new { grids, system_name = "CPM-G1" })).RootElement, link);
            Check(link.Model.GridSystem == "CPM-G1", "system " + link.Model.GridSystem);
            Check(link.Model.Grids.All(g => string.IsNullOrEmpty(g.System) || g.System == "CPM-G1"), "a grid line still names " + was);
            Check(link.Model.DimensionLines!.All(d => d.DefaultSystem == "CPM-G1"), "a dimension line still names " + was);
        });

        var root = Environment.GetEnvironmentVariable("CPM_FINALSAVES") is { Length: > 0 } r ? r : Path.Combine(Mount, "results", "FINALSAVES");
        var base0 = Path.Combine(Mount, "verify", "demcbl", "VD02-spandrel.EDB");
        var fs19 = Path.Combine(root, "FS19", "FS19.EDB");
        if (File.Exists(base0) && File.Exists(fs19))
            yield return ("edb geometry: G1 renamed CPM-G1 is ETABS 23.2's FS19, grid systems field for field", () =>
            {
                var ours = ProgramModel.ReadOnly(ProgramFile.Read(base0));
                new EdbEdits(ours).RenameGridSystem("G1", "CPM-G1");
                var theirs = ProgramModel.ReadOnly(ProgramFile.Read(fs19));
                var d = ProgramFileDiff.Of(ours, theirs).Where(x => x.Section == 1 && x.Path.StartsWith("/35/", StringComparison.Ordinal)).ToList();
                Check(d.Count == 0, $"{d.Count} difference(s), first {(d.Count > 0 ? d[0].Path + " " + d[0].Ours + " / " + d[0].Theirs : "")}");
                try { new EdbEdits(ours).RenameGridSystem("CPM-G1", "CPM-G1"); throw new Exception("renamed to its own name"); }
                catch (InvalidDataException) { }
            });
    }
}
