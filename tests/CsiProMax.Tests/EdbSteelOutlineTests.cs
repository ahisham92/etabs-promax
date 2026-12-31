using CsiProMax.ProgramFiles;

/// <summary>
/// The outline of a steel section in ETABS's own file (NP01.EDB closed ETABS 23.2 at Define > Section Properties > Frame
/// Sections, 2026-12-23): the record counts as many outlines as it holds, and they are the ones ETABS draws.
/// </summary>
static class EdbSteelOutlineTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static List<Value> Sections(ProgramModel m) => m.Section(2).Field("FrameSections")!.Items!;
    static int Held(Value section) => section.Field("Polygons")?.Items?.Count ?? 0;
    static string Steel(ProgramModel m) => m.Section(2).Field("Materials")!.Items!.First(x => x.Field("Type")!.Number == 1).Field("Name")!.Text;

    static List<(double X, double Y)> Points(Value polygon) => polygon.Field("Points")!.Items!.Select(p => (p.Items![0].Double, p.Items[1].Double)).ToList();

    static void AllCounted(ProgramModel m, string where)
    {
        foreach (var s in Sections(m)) Check(s.Items![88].Number == Held(s), $"{where}: {s.Field("Name")!.Text} counts {s.Items[88].Number} outlines and holds {Held(s)}");
    }

    public static IEnumerable<(string, Action)> All()
    {
        const string small = "/mnt/project-files/pc-captures/big-test/models/etabs-small-00-base.EDB";
        if ((BlankFiles.For("etabs") ?? (File.Exists(small) ? File.ReadAllBytes(small) : null)) is { } start) yield return ("edb steel outlines: a new steel I, fillet I, angle and pipe hold as many outlines as they count, and a file saved without them is put right (needs a file of ETABS's)", () =>
        {
            var m = ProgramModel.Open(ProgramFile.Read(start));
            var e = new EdbEdits(m);
            var (steel, like) = (Steel(m), (Sections(m).FirstOrDefault(s => Held(s) > 0) ?? Sections(m).First(s => s.Format == 19)).Field("Name")!.Text);
            var drawn = Sections(m).Any(s => Held(s) > 0);
            e.AddSteelSection("CPM-I", like, steel, false, 420, 200, 12, 8, 0.001);
            e.AddSteelSection("CPM-IF", like, steel, false, 420, 200, 12, 8, 0.001, 15);
            e.AddSteelSection("CPM-P", like, steel, true, 200, 0, 0, 10, 0.001);
            e.AddSteelAngle("CPM-L", like, steel, 100, 80, 10, 6, 0.001);
            AllCounted(m, "new");
            var made = Sections(m).TakeLast(4).ToList();
            if (drawn) Check(string.Join(" ", made.Select(Held)) == "1 1 2 1", "outlines " + string.Join(" ", made.Select(Held)));
            // As an Engine from 0.4.113 to 0.4.119 saved them.
            var before = made.Select(s => s.Field("Polygons")!.Items?.Select(Points).ToList()).ToList();
            foreach (var s in made) { s.Field("Polygons")!.Items = null; s.Items![88].Number = 1; }
            Check(string.Join(" ", e.MendOutlines(0.001)) == "CPM-I CPM-IF CPM-P CPM-L", "not all put right");
            AllCounted(m, "put right");
            for (var k = 0; k < 4; k++)
                Check((made[k].Field("Polygons")!.Items?.Count ?? 0) == (before[k]?.Count ?? 0) && (before[k] ?? []).Zip(made[k].Field("Polygons")!.Items ?? []).All(z => z.First.SequenceEqual(Points(z.Second))), $"{made[k].Field("Name")!.Text} is drawn otherwise");
            Check(e.MendOutlines(0.001).Count == 0, "put right twice");
            // RI3 of NPZ8 (ETABS 23.2, 2026-12-31): each flange its own size.
            e.AddSteelSection("CPM-IU", like, steel, false, 300, 200, 20, 12, 0.001, 0, 150, 12);
            var two = Sections(m)[^1].Items!;
            foreach (var (k, own) in new[] { (17, 150), (18, 12), (28, 31.936113575865136), (30, 87.66450044155997), (32, 82.63341645885288), (33, 9016), (35, 761562.0806332954), (36, 125984464.53475302), (37, 16746925.333333328), (39, 3562.0308078626213),
                (40, 5844.969348513241), (41, 1067087.2215925888), (42, 692465.4047983665), (43, 167469.2533333333), (45, 942638.666722977), (46, 277148), (68, 217228129675.8105) })
                Check(Math.Abs(two[k].Double - own) < (k == 30 ? 1e-4 : 1e-8) * own, $"a steel I with two flanges: place {k} is {two[k].Double}, ETABS's {own}");
        });

        foreach (var (path, lengthM) in new[] { ("/mnt/project-files/pc-captures/tonight/results/SWEEP5/SWEEP5.EDB", 0.001), ("/mnt/project-files/pc-captures/tonight/results/SWEEP17/SWEEP8-R12.EDB", 0.001), ("/mnt/project-files/pc-captures/tonight/results/SWEEP17/SWEEP17m-01.EDB", 1.0) })
            if (File.Exists(path))
                yield return ($"edb steel outlines: every steel I, angle and pipe of {Path.GetFileNameWithoutExtension(path)} is drawn as ETABS drew it (needs the capture)", () =>
                {
                    var m = ProgramModel.ReadOnly(ProgramFile.Read(path));
                    AllCounted(m, "ETABS");
                    var (count, off) = (0, new List<string>());
                    // Not the sizes that are no such shape: a web as wide as its flange (Q01), a bottom flange as narrow as the web (V07), a leg 0.01 mm short of the depth (AS00).
                    foreach (var s in Sections(m).Where(s => s.Items![8].Number is 1 or 4 or 7 && Held(s) > 0 && (s.Items[8].Number == 7 || s.Items[15].Double < s.Items[13].Double && (s.Items[8].Number == 4 || s.Items[17].Double > s.Items[15].Double) && s.Items[12].Double - s.Items[14].Double > 0.02 * 0.001 / lengthM)))
                    {
                        count++;
                        var ours = EdbEdits.SteelOutlines(s.Items!, lengthM);
                        var theirs = s.Field("Polygons")!.Items!.Select(Points).ToList();
                        var same = ours is not null && ours.Length == theirs.Count && ours.Zip(theirs).All(z => z.First.Length == z.Second.Count && z.First.Zip(z.Second).All(p => Math.Abs(p.First.X - p.Second.X) < 1e-9 && Math.Abs(p.First.Y - p.Second.Y) < 1e-9));
                        if (!same) off.Add($"{s.Field("Name")!.Text} shape {s.Items![8].Number} {s.Items[12].Double:R}x{s.Items[13].Double:R}x{s.Items[14].Double:R}x{s.Items[15].Double:R} bb {s.Items[17].Double:R} tfb {s.Items[18].Double:R} r {s.Items[20].Double:R}: {string.Join("+", ours?.Select(o => o.Length) ?? [])} for {string.Join("+", theirs.Select(o => o.Count))}");
                    }
                    Check(off.Count == 0, $"{off.Count} of {count}: " + string.Join("; ", off.Take(12)));
                });

        const string np01 = "/mnt/project-files/pc-captures/tonight/notproven/NP01.EDB";
        if (File.Exists(np01))
            yield return ("edb steel outlines: NP01, which closed ETABS at its Frame Sections form, is put right by a save with no other change (needs the capture)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-np01.EDB");
                var r = EdbSave.Save(np01, EdbSave.Open(np01), output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                AllCounted(ProgramModel.ReadOnly(ProgramFile.Read(output)), "saved");
                File.Delete(output);
            });
    }
}
