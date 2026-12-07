using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Developed elevations written into the .EDB, and dimension lines, reference points and planes and link objects refused
/// by name (ETABS bugs 2, 3 and 4 of the 0.4.113 every-command report, Ehab 2026-12-07). The record is A36's, as ETABS
/// 23.2 saved it in edits4 a36 424 (CPM_EDB_SAMPLES, not in the public repo); the plain tests run on the test model.
/// </summary>
static class EdbRefGeometryTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static ProgramModel Open(byte[] bytes) => ProgramModel.Open(ProgramFile.Read(bytes));
    static List<Value>? Elevations(ProgramModel m) => m.Section(EdbDevelopedElevations.Section).Items![EdbDevelopedElevations.ListIndex].Items;

    static void Refused(Action edit, string why, string what)
    {
        try { edit(); }
        catch (InvalidDataException ex) { Check(ex.Message.Contains(why, StringComparison.Ordinal), what + ": " + ex.Message); return; }
        throw new Exception(what + ": not refused");
    }

    /// <summary>The plan's edits and refusals for one change to an empty model.</summary>
    static (List<string> Done, List<string> Named) Plan(Action<StructuralModel> change)
    {
        var (was, now) = (new StructuralModel(), new StructuralModel());
        change(now);
        var (done, named) = (new List<string>(), new List<string>());
        EdbSave.RefGeometryPlan(was, now, (what, _) => done.Add(what), named.Add);
        return (done, named);
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("EDB edits: a developed elevation of two points is A36's record; added, moved and deleted, the list goes with the last", () =>
        {
            var m = Open(EdbEditsTests.Model());
            Check(Elevations(m) is null, "the test model has no elevation list, as the small sample and the run copy");
            new EdbEdits(m).AddDevelopedElevation("G1 @ X=4.4 m", [[4.4, 8.25], [4.4, 124.5]]);
            m = Open(m.Write());
            var e = Elevations(m)!.Single();
            Check(EdbDevelopedElevations.Proven(e), "A36's shape");
            var f = e.Items!;
            Check(f[2].Text == "G1 @ X=4.4 m" && string.Join(" ", f[6].Items!.Select(x => x.Double)) == "4.4 4.4" && string.Join(" ", f[7].Items!.Select(x => x.Double)) == "8.25 124.5", "name and points");
            // The fields every A36 record has: 1, 0, 3, 0, then 2, 1, 0, 0, 0.0, three 0.0 and ten 0 bytes.
            Check($"{f[1].Number} {f[3].Number} {f[4].Number} {f[5].Number} {f[8].Number} {f[9].Number} {f[10].Number} {f[11].Number}" == "1 0 3 0 2 1 0 0", "A36's numbers");
            Check(Guid.TryParse(f[0].Text, out _), "a GUID");
            Refused(() => new EdbEdits(m).AddDevelopedElevation("G1 @ X=4.4 m", [[0, 0], [1, 0]]), "second developed elevation", "a second of one name");
            Refused(() => new EdbEdits(m).AddDevelopedElevation("E3", [[0, 0], [10, 0], [10, 10]]), "of 3 points", "three points named");
            new EdbEdits(m).SetDevelopedElevationPoints("G1 @ X=4.4 m", [[24, 8.25], [24, 124.5]]);
            m = Open(m.Write());
            Check(string.Join(" ", Elevations(m)!.Single().Items![6].Items!.Select(x => x.Double)) == "24 24", "moved");
            new EdbEdits(m).DeleteDevelopedElevation("G1 @ X=4.4 m");
            m = Open(m.Write());
            Check(Elevations(m) is null, "no list after the last is deleted");
        });

        yield return ("edb save plan: developed elevations of two points written; dimension lines, reference geometry and links refused by name with the save that would teach them", () =>
        {
            var p = Plan(m => (m.DevelopedElevations ??= []).Add(new DevelopedElevation { Name = "CPM-DEV2", Points = [[0, 0], [10000, 0]] }));
            Check(p.Done.SequenceEqual(["add developed elevation CPM-DEV2"]) && p.Named.Count == 0, "two points: " + string.Join("; ", p.Named));
            var was = new StructuralModel { DevelopedElevations = [new DevelopedElevation { Name = "E1", Points = [[0, 0], [1, 0]] }] };
            var (done, named) = (new List<string>(), new List<string>());
            EdbSave.RefGeometryPlan(was, new StructuralModel(), (what, _) => done.Add(what), named.Add);
            Check(done.SequenceEqual(["delete developed elevation E1"]) && named.Count == 0, "delete");

            void Named((List<string> Done, List<string> Named) x, string words, string what) =>
                Check(x.Done.Count == 0 && x.Named.Any(y => y.Contains(words, StringComparison.Ordinal)), what + ": " + string.Join("; ", x.Named));
            Named(Plan(m => (m.DevelopedElevations ??= []).Add(new DevelopedElevation { Name = "CPM-DEV", Points = [[0, 0], [10000, 0], [10000, 10000]] })),
                "developed elevation CPM-DEV of 3 points (", "three points");
            Named(Plan(m => (m.DimensionLines ??= []).Add(new DimensionLine { X2 = 10000, DrawY1 = 1000, DrawX2 = 10000, DrawY2 = 1000 })),
                "dimension line 0 0 10000 0 0 1000 10000 1000 (", "a dimension line");
            Named(Plan(m => (m.DimensionLines ??= []).Add(new DimensionLine { X2 = 10000 })), "Draw > Draw Dimension Lines", "the save that would teach dimension lines");
            Named(Plan(m => (m.ReferencePlanes ??= []).Add(new ReferencePlane { System = "G1", Z = 5000, Label = "CPM-PL" })), "reference plane G1 CPM-PL at 5000 (", "a reference plane");
            Named(Plan(m => (m.ReferencePoints ??= []).Add(new ReferencePoint { System = "G1", X = 1000, Y = 2000 })), "reference point G1 1000,2000 (", "a reference point");
            Named(Plan(m => (m.Links ??= []).Add(new LinkObject { Label = "K1", StoryI = "Story2", PointI = "1", StoryJ = "Story2", PointJ = "2", Property = "Link1", Angle = 30 })),
                "link K1 from 1 at Story2 to 2 at Story2, property Link1, angle 30 (", "a link");
            Named(Plan(m => (m.Links ??= []).Add(new LinkObject { Label = "K1", StoryI = "Story2", PointI = "1", StoryJ = "Story2", PointJ = "2" })), "Draw > Draw Links", "the save that would teach links");
            // A model as read is no change: nothing written, nothing named.
            var same = new StructuralModel { DimensionLines = [new DimensionLine { DefaultSystem = "G1" }], DevelopedElevations = [new DevelopedElevation { Name = "E1", Points = [[0, 0], [1, 0]] }] };
            var (d2, n2) = (new List<string>(), new List<string>());
            EdbSave.RefGeometryPlan(same, same, (what, _) => d2.Add(what), n2.Add);
            Check(d2.Count == 0 && n2.Count == 0, "no change");
        });

        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples) yield break;
        var small = Path.Combine(samples, "edits", "00-base.EDB");
        if (File.Exists(small))
            yield return ("edb save: a developed elevation into the small sample reads back; a link is refused by name (edits 00-base)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-refgeom-small.EDB");
                var model = EdbSave.Open(small);
                (model.DevelopedElevations ??= []).Add(new DevelopedElevation { Name = "CPM-DEV2", Points = [[0, 0], [10000, 0]] });
                var r = EdbSave.Save(small, model, output);
                Check(r.Written, "refused: " + string.Join("; ", r.Refused));
                Check(EdbSave.Open(output).DevelopedElevations?.SingleOrDefault() is { Name: "CPM-DEV2" } d && d.Points[1][0] == 10000, "read back");
                model = EdbSave.Open(small);
                (model.Links ??= []).Add(new LinkObject { Label = "K1", StoryI = "Story2", PointI = "1", StoryJ = "Story2", PointJ = "2", Property = "Link1" });
                r = EdbSave.Save(small, model, output);
                Check(!r.Written && r.Refused.Any(x => x.Contains("link K1 from 1 at Story2", StringComparison.Ordinal)) && !r.Refused.Any(x => x.Contains("the Engine's line LINK", StringComparison.Ordinal)), "link: " + string.Join("; ", r.Refused));
                if (File.Exists(output)) File.Delete(output);
            });
        var a36 = Path.Combine(samples, "edits4", "a36", "424-SECOND-plus05.EDB");
        if (!File.Exists(a36)) yield break;
        yield return ("EDB edits: A36's three developed elevations deleted and drawn again are ETABS 23.2's records (edits4 a36 424)", () =>
        {
            // Read only (the 5 MB save is read whole only by a big machine): section 9 changed in memory, and its values
            // against ETABS's own, field by field but the GUID.
            ProgramModel Read() => ProgramModel.ReadOnly(ProgramFile.Read(a36));
            var them = Elevations(Read())!;
            Check(them.Count == 3 && them.All(EdbDevelopedElevations.Proven), "A36 has three elevations of the proven shape");
            var ours = Read();
            var edits = new EdbEdits(ours);
            var kept = them.Select(e => (e.Items![2].Text, e.Items[6].Items!.Zip(e.Items[7].Items!, (x, y) => new[] { x.Double, y.Double }).ToList())).ToList();
            foreach (var (name, _) in kept) edits.DeleteDevelopedElevation(name);
            Check(Elevations(ours) is null, "no list left");
            foreach (var (name, points) in kept) edits.AddDevelopedElevation(name, points);
            var a = Elevations(ours)!;
            Check(a.Count == 3, "three written");
            static string V(Value v) => v.Items is { } l ? string.Join(",", l.Select(V)) : v.Kind is Kind.Double or Kind.Single ? v.Double.ToString("R") : v.Kind == Kind.Text ? v.Text : v.Number.ToString();
            for (var i = 0; i < 3; i++)
            {
                Check(a[i].Class == them[i].Class && a[i].Format == them[i].Format && a[i].Items!.Count == them[i].Items!.Count, $"elevation {i} record");
                for (var k = 1; k < a[i].Items!.Count; k++)
                    Check(a[i].Items![k].Kind == them[i].Items![k].Kind && V(a[i].Items![k]) == V(them[i].Items![k]), $"elevation {i} field {k}: {V(a[i].Items![k])} | {V(them[i].Items![k])}");
            }
        });
    }
}
