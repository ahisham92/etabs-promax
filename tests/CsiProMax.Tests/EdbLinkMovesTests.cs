using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Link ends moved and upright links drawn downwards or turned, against ETABS 23.2 Ultimate's saves G08a-c of
/// 2026-12-14 (Ahmed's PC, each on F1): G08a moved CPM-K5's J joint by +1000 in X (new plan point 22, point 15 gone),
/// G08b drew CPM-K8B from Story2 down to Story1 at (60000, 0), G08c drew CPM-K8C up at (64000, 0) turned by 30. The
/// plain test runs in CI; the comparisons need CPM_TONIGHT (pc-captures/tonight/results).
/// </summary>
static class EdbLinkMovesTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("EDB save plan: a link's end moved in plan on its story is written (move link end); moved to another story stays named (G08a)", () =>
        {
            StructuralModel With(string pj, string sj)
            {
                var m = new StructuralModel();
                m.Points.AddRange([new PlanPoint { Name = "14", X = 0, Y = 8000 }, new PlanPoint { Name = "15", X = 3000, Y = 8000 }, new PlanPoint { Name = "22", X = 4000, Y = 8000 }]);
                (m.Links ??= []).Add(new LinkObject { Label = "CPM-K5", StoryI = "Story2", PointI = "14", StoryJ = sj, PointJ = pj, Property = "Link1", Angle = 30 });
                return m;
            }
            var (done, named) = (new List<string>(), new List<string>());
            EdbSave.RefGeometryPlan(With("15", "Story2"), With("22", "Story2"), (what, _) => done.Add(what), named.Add);
            Check(done.SequenceEqual(["move link CPM-K5's J end from point 15 to 22"]) && named.Count == 0, "moved: " + string.Join("; ", done.Concat(named)));
            (done, named) = (new List<string>(), new List<string>());
            EdbSave.RefGeometryPlan(With("15", "Story2"), With("22", "Story1"), (what, _) => done.Add(what), named.Add);
            Check(done.Count == 0 && named.Single().StartsWith("moving link CPM-K5", StringComparison.Ordinal), "to another story: " + string.Join("; ", done.Concat(named)));
        });

        if (Environment.GetEnvironmentVariable("CPM_TONIGHT") is not { Length: > 0 } folder) yield break;
        string Save(string dir, string e) => Path.Combine(folder, dir, e + ".EDB");
        if (!File.Exists(Save("F1", "F1"))) yield break;
        foreach (var g in new[] { "G08a", "G08b", "G08c" })
        {
            if (!File.Exists(Save("G08", g))) continue;
            yield return ($"EDB save: {g} made on F1 from its .e2k is ETABS 23.2's save (sections 3 and 4) and reads back as its .e2k", () =>
            {
                // F1 as the Engine reads it, with G08's own lines (its .e2k against F1's): the point and the link.
                var target = EdbSave.Open(Save("F1", "F1"));
                if (g == "G08a")
                {
                    target.Points.RemoveAll(p => p.Name == "15");
                    target.Points.Add(new PlanPoint { Name = "22", X = 4000, Y = 8000 });
                    target.Links!.Single(k => k.Label == "CPM-K5").PointJ = "22";
                }
                else
                {
                    target.Points.Add(new PlanPoint { Name = "22", X = g == "G08b" ? 60000 : 64000, Y = 0 });
                    target.Links!.Add(g == "G08b"
                        ? new LinkObject { Label = "CPM-K8B", StoryI = "Story2", PointI = "22", StoryJ = "Story1", PointJ = "22", Property = "Link1" }
                        : new LinkObject { Label = "CPM-K8C", StoryI = "Story1", PointI = "22", StoryJ = "Story2", PointJ = "22", Property = "Link1", Angle = 30 });
                }
                // And the save's own .e2k lines for them, as ETABS wrote them.
                var theirs = E2kReader.Read(File.ReadAllText(Path.ChangeExtension(Save("G08", g), ".e2k")));
                foreach (var k in target.Links!) Check(theirs.Links!.Any(t => (t.Label, t.PointI, t.StoryI, t.PointJ, t.StoryJ, t.Property, t.Angle) == (k.Label, k.PointI, k.StoryI, k.PointJ, k.StoryJ, k.Property, k.Angle)), "link " + k.Label + " is not the save's");
                var output = Path.Combine(Path.GetTempPath(), $"cpm-{g}.EDB");
                var r = EdbSave.Save(Save("F1", "F1"), target, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                var back = EdbSave.Differences(EdbSave.Open(output), target).Where(d => !d.Contains("File saved as")).ToList();
                Check(back.Count == 0, "read back:\n" + string.Join("\n", back.Take(20)));
                var d = ProgramFileDiff.Of(ProgramModel.ReadOnly(ProgramFile.Read(output)), ProgramModel.ReadOnly(ProgramFile.Read(Save("G08", g))), Enumerable.Range(1, 11).Where(s => s is not (3 or 4)).ToHashSet())
                    // A list's count as read (1 x n): written from its items. GUIDs are new on each save.
                    .Where(x => !(System.Text.RegularExpressions.Regex.IsMatch(x.Ours, @"^\d+x\d+$") && System.Text.RegularExpressions.Regex.IsMatch(x.Theirs, @"^\d+x\d+$")))
                    .Where(x => !System.Text.RegularExpressions.Regex.IsMatch(x.Ours, @"^""?[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-"))
                    .Select(x => $"{x.Section} {x.Path}: {x.Ours} / {x.Theirs}").ToList();
                Check(d.Count == 0, "differences:\n" + string.Join("\n", d.Take(30)));
                File.Delete(output);
            });
        }
    }
}
