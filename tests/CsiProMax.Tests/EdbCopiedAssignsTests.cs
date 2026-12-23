using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>A new object is written as a copy of one in the file; what was assigned to that one is not the new one's
/// (2026-12-23: every frame with an added mass, and one more beam drawn, refused the whole save).</summary>
static class EdbCopiedAssignsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        var file = new[] { "/mnt/project-files/pc-captures/tonight/bases/00-base.EDB", "/tmp/models/etabs-small-00-base.EDB" }.FirstOrDefault(File.Exists);
        if (file is null) yield break;
        var springs = new double[6, 2];
        springs[4, 0] = 100;
        foreach (var (name, frame, area) in new (string, Action<EdbEdits, string>?, Action<EdbEdits, string>?)[]
        {
            ("added mass", (e, n) => e.SetFrameMass(n, 2), (e, n) => e.SetAreaMass(n, 1)),
            ("partial fixity", (e, n) => e.SetFramePartialFixity(n, springs), null),
            ("angle and mesh segments", (e, n) => { e.SetFrameAngle(n, 30); e.SetFrameMeshSegments(n, 3); }, null),
            ("material overwrite, no edge constraint", null, (e, n) => { e.SetAreaMaterialOverwrite(n, "A992Fy50"); e.SetAreaEdgeConstraint(n, false); }),
        })
            yield return ($"edb copied assigns: a new object beside ones with {name} has none", () =>
            {
                var with = Path.Combine(Path.GetTempPath(), "cpm-copied-assigns.EDB");
                var saved = Path.Combine(Path.GetTempPath(), "cpm-copied-assigns-saved.EDB");
                var program = ProgramModel.Open(ProgramFile.Read(file));
                var edits = new EdbEdits(program);
                List<string> Names(string kind) => program.Section(4).Items!.Where(x => x.Items is { Count: > 0 } all && all[0].Class == kind)
                    .SelectMany(x => x.Items!).Select(x => x.Field("Name")!.Text!).ToList();
                if (frame is not null) foreach (var n in Names("Frame")) frame(edits, n);
                if (area is not null) foreach (var n in Names("Shell")) area(edits, n);
                program.Write(with);

                var m = EdbSave.Open(with);
                var before = m.LineAssigns.Select(a => (a.Label, a.Story)).Concat(m.AreaAssigns.Select(a => (a.Label, a.Story))).ToHashSet();
                m.AddBeam(0, 30000, 6000, 30000, "Story1", "BM300x500");
                m.AddColumn(0, 30000, "Story1", "COL400");
                m.AddBrace(0, 0, 6000, 0, "Story1", "BM300x500");
                m.AddSlab([(0, 30000), (6000, 30000), (6000, 36000), (0, 36000)], "Story1", "Slab1");
                m.AddWall(0, 30000, 6000, 30000, "Story1", "Wall1");
                var r = EdbSave.Save(with, m, saved);
                Check(r.Written, string.Join(" | ", r.Refused));
                var back = EdbSave.Open(saved);
                var lines = back.LineAssigns.Where(a => !before.Contains((a.Label, a.Story))).ToList();
                var areas = back.AreaAssigns.Where(a => !before.Contains((a.Label, a.Story))).ToList();
                Check(lines.Count == 3 && areas.Count == 2, $"{lines.Count} lines and {areas.Count} areas are new");
                Check(lines.All(a => a.Tables is not { Count: > 0 }) && areas.All(a => a.Tables is not { Count: > 0 }), "a new object has another's assignment");
            });
    }
}
