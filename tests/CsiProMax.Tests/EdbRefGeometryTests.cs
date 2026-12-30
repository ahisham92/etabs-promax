using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Developed elevations and link objects written into the .EDB, and dimension lines, reference points and planes refused
/// by name (ETABS bugs 2, 3 and 4 of the 0.4.113 every-command report, Ehab 2026-12-07). The record is Model-C's, as ETABS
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
        // The link objects against tonight's saves (CPM_TONIGHT), run with these.
        foreach (var t in EdbLinkObjectsTests.All()) yield return t;
        foreach (var t in EdbLinkMovesTests.All()) yield return t;
        yield return ("EDB edits: a developed elevation of two points is Model-C's record; added, moved and deleted, the list goes with the last", () =>
        {
            var m = Open(EdbEditsTests.Model());
            Check(Elevations(m) is null, "the test model has no elevation list, as the small sample and the run copy");
            new EdbEdits(m).AddDevelopedElevation("G1 @ X=4.4 m", [[4.4, 8.25], [4.4, 124.5]]);
            m = Open(m.Write());
            var e = Elevations(m)!.Single();
            Check(EdbDevelopedElevations.Proven(e), "Model-C's shape");
            var f = e.Items!;
            Check(f[2].Text == "G1 @ X=4.4 m" && string.Join(" ", f[6].Items!.Select(x => x.Double)) == "4.4 4.4" && string.Join(" ", f[7].Items!.Select(x => x.Double)) == "8.25 124.5", "name and points");
            // The fields every Model-C record has: 1, 0, 3, 0, then 2, 1, 0, 0, 0.0, three 0.0 and ten 0 bytes.
            Check($"{f[1].Number} {f[3].Number} {f[4].Number} {f[5].Number} {f[8].Number} {f[9].Number} {f[10].Number} {f[11].Number}" == "1 0 3 0 2 1 0 0", "Model-C's numbers");
            Check(Guid.TryParse(f[0].Text, out _), "a GUID");
            Refused(() => new EdbEdits(m).AddDevelopedElevation("G1 @ X=4.4 m", [[0, 0], [1, 0]]), "second developed elevation", "a second of one name");
            Refused(() => new EdbEdits(m).AddDevelopedElevation("E1", [[0, 0]]), "of 1 points", "one point named");
            // Three points: field 8 holds the count (2 in Model-C's records, the length of their point lists).
            new EdbEdits(m).AddDevelopedElevation("E3", [[0, 0], [10, 0], [10, 10]]);
            m = Open(m.Write());
            var e3 = Elevations(m)!.Single(x => x.Items![2].Text == "E3");
            Check(EdbDevelopedElevations.Proven(e3) && e3.Items![8].Number == 3 && string.Join(" ", e3.Items[7].Items!.Select(x => x.Double)) == "0 0 10", "three points: " + e3.Items![8].Number);
            new EdbEdits(m).DeleteDevelopedElevation("E3");
            new EdbEdits(m).SetDevelopedElevationPoints("G1 @ X=4.4 m", [[24, 8.25], [24, 124.5]]);
            m = Open(m.Write());
            Check(string.Join(" ", Elevations(m)!.Single().Items![6].Items!.Select(x => x.Double)) == "24 24", "moved");
            new EdbEdits(m).DeleteDevelopedElevation("G1 @ X=4.4 m");
            m = Open(m.Write());
            Check(Elevations(m) is null, "no list after the last is deleted");
        });

        yield return ("EDB edits: a dimension line is the small sample's record and reads back as its DIMLINE line; deleted, the list goes", () =>
        {
            var m = Open(EdbEditsTests.Model());
            new EdbEdits(m).AddDimensionLine([0, 0, 6000, 0], [0, -1000, 6000, -1000], 6000);
            m = Open(m.Write());
            var d = m.Section(EdbDimensionLines.Section).Items![EdbDimensionLines.ListIndex].Items!.Single();
            Check(EdbDimensionLines.Proven(d), "the small sample's shape");
            // The small sample's first record, field for field but the GUID and the points: 0, 1, 0, ten 1, ten 1, 1, 1, Z.
            Check(string.Join(" ", EdbDimensionLines.Words(d)) == "GX1 0 GY1 0 GX2 6000 GY2 0 PX1 0 PY1 -1000 PX2 6000 PY2 -1000" && d.Items![16].Double == 6000, string.Join(" ", EdbDimensionLines.Words(d)));
            new EdbEdits(m).DeleteDimensionLine([0, 0, 6000, 0, 0, -1000, 6000, -1000]);
            m = Open(m.Write());
            Check(m.Section(EdbDimensionLines.Section).Items![EdbDimensionLines.ListIndex].Items is null, "no list after the last");
        });

        yield return ("edb save plan: developed elevations of two points written; dimension lines and reference planes and points written; links refused by name with the save that would teach them", () =>
        {
            var p = Plan(m => (m.DevelopedElevations ??= []).Add(new DevelopedElevation { Name = "CPM-DEV2", Points = [[0, 0], [10000, 0]] }));
            Check(p.Done.SequenceEqual(["add developed elevation CPM-DEV2"]) && p.Named.Count == 0, "two points: " + string.Join("; ", p.Named));
            var was = new StructuralModel { DevelopedElevations = [new DevelopedElevation { Name = "E1", Points = [[0, 0], [1, 0]] }] };
            var (done, named) = (new List<string>(), new List<string>());
            EdbSave.RefGeometryPlan(was, new StructuralModel(), (what, _) => done.Add(what), named.Add);
            Check(done.SequenceEqual(["delete developed elevation E1"]) && named.Count == 0, "delete");

            void Named((List<string> Done, List<string> Named) x, string words, string what) =>
                Check(x.Done.Count == 0 && x.Named.Any(y => y.Contains(words, StringComparison.Ordinal)), what + ": " + string.Join("; ", x.Named));
            p = Plan(m => (m.DevelopedElevations ??= []).Add(new DevelopedElevation { Name = "CPM-DEV", Points = [[0, 0], [10000, 0], [10000, 10000]] }));
            Check(p.Done.SequenceEqual(["add developed elevation CPM-DEV"]) && p.Named.Count == 0, "three points: " + string.Join("; ", p.Named));
            p = Plan(m => (m.DimensionLines ??= []).Add(new DimensionLine { X2 = 10000, DrawY1 = 1000, DrawX2 = 10000, DrawY2 = 1000 }));
            Check(p.Done.SequenceEqual(["add dimension line 0 0 10000 0 0 1000 10000 1000"]) && p.Named.Count == 0, "a dimension line: " + string.Join("; ", p.Named));
            var withDim = new StructuralModel { DimensionLines = [new DimensionLine { X2 = 10000, DrawY1 = 1000, DrawX2 = 10000, DrawY2 = 1000 }] };
            (done, named) = (new List<string>(), new List<string>());
            EdbSave.RefGeometryPlan(withDim, new StructuralModel(), (what, _) => done.Add(what), named.Add);
            Check(done.SequenceEqual(["delete dimension line 0 0 10000 0 0 1000 10000 1000"]) && named.Count == 0, "dimension line delete");
            // Reference planes and points are written since E4 of 2026-12-14 (EdbSmallSampleTests checks the records).
            p = Plan(m => (m.ReferencePlanes ??= []).Add(new ReferencePlane { System = "G1", Z = 5000, Label = "CPM-PL" }));
            Check(p.Done.SequenceEqual(["add reference plane CPM-PL of G1 at 5000"]) && p.Named.Count == 0, "a reference plane: " + string.Join("; ", p.Named));
            p = Plan(m => (m.ReferencePoints ??= []).Add(new ReferencePoint { System = "G1", X = 1000, Y = 2000 }));
            Check(p.Done.SequenceEqual(["add reference point of G1 at 1000,2000"]) && p.Named.Count == 0, "a reference point: " + string.Join("; ", p.Named));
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
            yield return ("edb save: a developed elevation into the small sample reads back, and a link (edits 00-base)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-refgeom-small.EDB");
                var model = EdbSave.Open(small);
                // The sample's own four dimension lines are read (its .$et leaves them out).
                Check(model.DimensionLines!.Count(x => x.DefaultSystem is null) == 4, "the sample's four dimension lines");
                (model.DevelopedElevations ??= []).Add(new DevelopedElevation { Name = "CPM-DEV", Points = [[0, 0], [10000, 0], [10000, 10000]] });
                model.DimensionLines!.Add(new DimensionLine { X2 = 10000, DrawY1 = 1000, DrawX2 = 10000, DrawY2 = 1000 });
                model.DimensionLines.Remove(model.DimensionLines.First(x => x.DefaultSystem is null));
                var r = EdbSave.Save(small, model, output);
                Check(r.Written, "refused: " + string.Join("; ", r.Refused));
                var back = EdbSave.Open(output);
                Check(back.DevelopedElevations?.SingleOrDefault() is { Name: "CPM-DEV" } d && d.Points.Count == 3 && d.Points[2][1] == 10000, "elevation read back");
                Check(back.DimensionLines!.Count(x => x.DefaultSystem is null) == 4 && back.DimensionLines.Any(x => x.X2 == 10000 && x.DrawY1 == 1000), "dimension lines read back");
                // The file's other records unchanged: only sections 4 (dimension lines) and 9 (elevations) differ from the sample.
                var diff = ProgramFileDiff.Of(ProgramModel.Open(ProgramFile.Read(output)), ProgramModel.Open(ProgramFile.Read(small)), new HashSet<int> { 10, 11 }).Select(x => x.Section).Distinct().Order().ToList();
                Check(diff.All(x => x is 4 or 9 or 8 or 2), "sections changed: " + string.Join(",", diff));
                model = EdbSave.Open(small);
                (model.Links ??= []).Add(new LinkObject { Label = "K1", StoryI = "Story2", PointI = "1", StoryJ = "Story2", PointJ = "2", Property = "Link1" });
                r = EdbSave.Save(small, model, output);
                // Since tonight's E1-E3 (2026-12-14) a two-joint link is written (EdbEdits.LinkObjects) and reads back.
                Check(r.Written, "link refused: " + string.Join("; ", r.Refused));
                Check(EdbSave.Open(output).Links?.SingleOrDefault() is { Label: "K1", PointI: "1", PointJ: "2", StoryI: "Story2", StoryJ: "Story2", Property: "Link1", Angle: 0 }, "link read back");
                if (File.Exists(output)) File.Delete(output);
            });
        var a36 = Path.Combine(samples, "edits4", "a36", "424-SECOND-plus05.EDB");
        if (!File.Exists(a36)) yield break;
        yield return ("EDB edits: Model-C's three developed elevations deleted and drawn again are ETABS 23.2's records (edits4 a36 424)", () =>
        {
            // Read only (the 5 MB save is read whole only by a big machine): section 9 changed in memory, and its values
            // against ETABS's own, field by field but the GUID.
            ProgramModel Read() => ProgramModel.ReadOnly(ProgramFile.Read(a36));
            var them = Elevations(Read())!;
            Check(them.Count == 3 && them.All(EdbDevelopedElevations.Proven), "Model-C has three elevations of the proven shape");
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
