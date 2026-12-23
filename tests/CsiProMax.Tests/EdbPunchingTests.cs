using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Punching shear overwrites into the .EDB (set_punching_overwrite, tonight's checklist 2026-12-14): written into the
/// joint's record as ETABS 23.2 Ultimate saved them (punching-ultimate P0-P8 and FS26 of pc-captures/tonight,
/// EdbEdits.Punching.cs), read back as ETABS's own .e2k lines, and what no save shows refused by name.
/// </summary>
static class EdbPunchingTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        // CI: what the plan writes for each of the Engine's words, and what it refuses.
        yield return ("edb save punching: the Engine's words as the writer sets them, and what no save shows refused", () =>
        {
            Check(EdbSave.PunchingOf(new SlabDefs.Punching("1", "S", "No", "Edge 2"), out var e) is null && e.Check == 1 && e.Location == 3 && e.Reinforcement == 0, "No, Edge 2");
            Check(EdbSave.PunchingOf(new SlabDefs.Punching("1", "S", "Program Determined", "Corner 1", null, "Stud Rails", "Radial", 420, 12, 100), out e) is null
                && e.Check == 0 && e.Location == 6 && e.Reinforcement == 2 && e.Pattern == 1 && e.Fy == 420 && e.Spacing == 100, "studs, Corner 1");
            Check(EdbSave.PunchingOf(new SlabDefs.Punching("1", "S", Location: "Interior", Reinforcement: "Rebar Ties", Pattern: "Orthogonal", Fy: 1, Diameter: 1, Spacing: 1), out e) is null && e.Location == 1 && e.Reinforcement == 1 && e.Pattern == 0, "ties");
            Check(EdbSave.PunchingOf(new SlabDefs.Punching("1", "S", Perimeter: [[-400, -400, 0], [400, -400, 0], [400, 400, 0]]), out e) is null && e.Perimeter!.Count == 3 && e.Perimeter[1] == (400, -400), "user perimeter");
            Check(EdbSave.PunchingOf(new SlabDefs.Punching("1", "S", Depth: 180, Size: [600, 500, 15]), out e) is null && e.Depth == 180 && e.Size == (600, 500, 15), "user depth and support size");
            Check(EdbSave.PunchingOf(new SlabDefs.Punching("1", "S", "Yes"), out _) is { } yes && yes.Contains("CHECK \"Yes\""), "Yes refused");
            Check(EdbSave.PunchingOf(new SlabDefs.Punching("1", "S", Location: "Edge"), out _) is { } edge && edge.Contains("Edge 1 to 4"), "bare Edge refused");
            Check(EdbSave.PunchingOf(new SlabDefs.Punching("1", "S", Perimeter: [[-1, -1, 0.1], [1, -1, 0], [1, 1, 0]]), out _) is { } round && round.Contains("rounded"), "radius refused");
        });

        // The saves themselves, where they are on this machine: each reads back as ETABS's own .e2k line.
        const string pu = "/mnt/project-files/pc-captures/tonight/punching-ultimate/";
        const string fs = "/mnt/project-files/pc-captures/tonight/results/FINALSAVES/FS26/FS26.EDB";
        if (File.Exists(pu + "P8.EDB") && File.Exists(fs))
            yield return ("edb save punching: P8 and FS26 read back as ETABS 23.2's own lines", () =>
            {
                // Every punching line of ETABS's own .e2k of P8 (a user perimeter) and U1 (Edge 1, Corner 2, stud rails,
                // rebar ties, a user depth), and FS26's three locations.
                foreach (var save in new[] { pu + "P8", "/mnt/project-files/pc-captures/tonight/results/U1/U1" })
                {
                    if (!File.Exists(save + ".EDB")) continue;
                    var ours = EdbModel.E2k(ProgramFile.Read(save + ".EDB")).Split('\n').Select(Normal).ToHashSet();
                    foreach (var line in File.ReadAllLines(save + ".e2k").Where(l => l.TrimStart().StartsWith("PUNCHING", StringComparison.Ordinal)))
                        Check(ours.Contains(Normal(line)), Path.GetFileName(save) + " has not " + line);
                }
                var fs26 = EdbModel.E2k(ProgramFile.Read(fs)).Split('\n').Select(Normal).ToList();
                foreach (var loc in new[] { "Edge 2", "Corner 1", "Interior" })
                    Check(fs26.Any(l => l.StartsWith("PUNCHINGSHEAROVERWRITES", StringComparison.Ordinal) && l.Contains($"LOCTYPE \"{loc}\"")), "FS26 " + loc);
            });

        if (File.Exists(pu + "P7.EDB"))
            yield return ("edb save punching: P0 with P7's support size reads back as ETABS's own P7 line, a user depth beside it as U1's words (needs the capture)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-punch-size.EDB");
                string Saved(SlabDefs.Punching p)
                {
                    var model = EdbSave.Open(pu + "P0.EDB");
                    SlabDefs.SetPunching(model, p);
                    var r = EdbSave.Save(pu + "P0.EDB", model, output);
                    Check(r.Written, string.Join(" | ", r.Refused));
                    return EdbModel.E2k(ProgramFile.Read(output)).Split('\n').Select(Normal).Single(l => l.StartsWith("PUNCHINGSHEAROVERWRITES", StringComparison.Ordinal));
                }
                var own = Normal(File.ReadAllLines(pu + "P7.e2k").Single(l => l.TrimStart().StartsWith("PUNCHINGSHEAROVERWRITES", StringComparison.Ordinal)));
                var ours = Saved(new SlabDefs.Punching("5", "Story1", Size: [600, 500, 15]));
                Check(ours == own, ours + " / " + own);
                ours = Saved(new SlabDefs.Punching("5", "Story1", Depth: 180));
                Check(ours.Contains("PERIMETER \"Auto\" EFFDEPTH \"User\" USERDEPTH 180 REINFTYPE \"None\""), ours);
                File.Delete(output);
            });

        // The overwrite is the joint's: what stands on the same plan point at another story does not keep it (2026-12-23).
        yield return ("edb save punching: what stands on a joint is told by its story", () =>
        {
            var m = ModelEdit.New("Punching");
            m.AddStory("S1", 3); m.AddStory("S2", 3);
            var column = m.AddColumn(0, 0, "S1", "C");
            m.AddSlab([(0, 0), (6, 0), (6, 6), (0, 6)], "S1", "S");
            m.AddWall(12, 0, 18, 0, "S2", "W");
            var (p, corner, wall, ground) = (m.PointAt(0, 0).Name, m.PointAt(6, 6).Name, m.PointAt(12, 0).Name, m.Stories[0].Name);
            Check(EdbSave.StandsAt(m, p, "S1") && !EdbSave.StandsAt(m, p, "S2"), "the column and the floor stand on S1 only");
            Check(EdbSave.StandsAt(m, p, ground) && !EdbSave.StandsAt(m, corner, ground), "the column's bottom end, and no floor, at the base");
            Check(EdbSave.StandsAt(m, wall, "S2") && EdbSave.StandsAt(m, wall, "S1") && !EdbSave.StandsAt(m, wall, ground), "a wall's top and bottom corners");
            m.LineAssigns.Remove(column); m.AreaAssigns.Clear();
            Check(!EdbSave.StandsAt(m, p, "S1"), "nothing is left on S1");
        });
        if (File.Exists(fs))
            yield return ("edb save punching: what stands on a joint taken off one story takes its overwrite with it, the stories below kept", () =>
            {
                var m = EdbSave.Open(fs);
                var over = SlabDefs.PunchingList(m).First(x => x.Point == "1" && x.Story == "Story2");
                foreach (var a in m.LineAssigns.Where(a => a.Story == over.Story && m.Line(a.Label) is { } l && (l.PointI == over.Point || l.PointJ == over.Point)).ToList()) ModelOps.Remove(m, new ModelOps.Obj(true, a.Label, a.Story));
                foreach (var a in m.AreaAssigns.Where(a => a.Story == over.Story && m.Areas.Find(x => x.Label == a.Label)!.PointNames.Contains(over.Point)).ToList()) ModelOps.Remove(m, new ModelOps.Obj(false, a.Label, a.Story));
                var output = Path.Combine(Path.GetTempPath(), "cpm-punching-story.EDB");
                var others = SlabDefs.PunchingList(m).Count(x => x != over);
                var r = EdbSave.Save(fs, m, output);
                Check(r.Written, string.Join(" | ", r.Refused));
                var back = EdbSave.Open(output);
                Check(SlabDefs.PunchingList(back).Count == others && !SlabDefs.PunchingList(back).Any(x => x.Point == over.Point && x.Story == over.Story), "the overwrite is still there, or others went");
                Check(back.LineAssigns.Any(a => a.Story == "Story1" && back.Line(a.Label)!.PointJ == over.Point), "the column below went too");
            });

        // On 00-base (the small model of tonight's captures), when it is on this machine: written and read back.
        const string small = "/tmp/models/etabs-small-00-base.EDB";
        if (File.Exists(small))
            yield return ("edb save punching: an overwrite on a joint drawn in the same save is written (00-base)", () =>
            {
                var model = EdbSave.Open(small);
                var story = model.Stories[^1].Name;
                model.Points.Add(new PlanPoint { Name = "CPM-1", X = 50000, Y = 50000 });
                model.PointAssigns.Add(new PointAssign { Point = "CPM-1", Story = story });
                SlabDefs.SetPunching(model, new SlabDefs.Punching("CPM-1", story, Location: "Edge 1", Perimeter: [[-300, -300], [300, -300], [300, 300], [-300, 300]]));
                var output = Path.Combine(Path.GetTempPath(), "cpm-punching-new-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
                try
                {
                    var r = EdbSave.Save(small, model, output);
                    Check(r.Written, string.Join(" | ", r.Refused));
                    Check(SlabDefs.PunchingList(EdbSave.Open(output)).Any(p => p.Story == story && p.Location == "Edge 1" && p.Perimeter?.Count == 4), "not in the file read back");
                }
                finally { File.Delete(output); }
            });
        if (File.Exists(small))
            yield return ("edb save punching: set_punching_overwrite on 00-base is written and read back", () =>
            {
                var model = EdbSave.Open(small);
                var story = model.Stories[^1].Name;
                var point = model.Points[0].Name;
                SlabDefs.SetPunching(model, new SlabDefs.Punching(point, story, "No", "Corner 3", [[-300, -300], [300, -300], [300, 300], [-300, 300]], "Stud Rails", "Radial", 420, 10, 80));
                var output = Path.Combine(Path.GetTempPath(), "cpm-punching.EDB");
                var r = EdbSave.Save(small, model, output);
                Check(r.Written, string.Join(" | ", r.Refused));
                var back = EdbSave.Open(output);
                var list = SlabDefs.PunchingList(back);
                Check(list.Count == 1 && list[0].Location == "Corner 3" && list[0].Check == "No" && list[0].Perimeter!.Count == 4 && list[0].Reinforcement == "Stud Rails" && list[0].Fy == 420, "read back");
                // Taken away again: the joint back at the defaults.
                SlabDefs.DeletePunching(back, point, story);
                var r2 = EdbSave.Save(output, back, output);
                Check(r2.Written && SlabDefs.PunchingList(EdbSave.Open(output)).Count == 0, string.Join(" | ", r2.Refused));
                // CHECK "Yes" stays refused by name.
                var yes = EdbSave.Open(small);
                SlabDefs.SetPunching(yes, new SlabDefs.Punching(point, story, "Yes"));
                var r3 = EdbSave.Save(small, yes, output);
                File.Delete(output);
                Check(!r3.Written && r3.Refused.Any(x => x.Contains("CHECK \"Yes\"")), string.Join(" | ", r3.Refused));
            });
    }

    static string Normal(string line) => string.Join(" ", CsiProMax.E2k.E2kText.Tokenize(line));
}
