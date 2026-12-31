using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Link objects written into the .EDB (EdbEdits.LinkObjects) against ETABS 23.2's own saves of tonight's chain
/// (2026-12-14, Ahmed's PC: E1 drew CPM-K1, E2 drew CPM-K3 at 30 degrees and CPM-K4 and gave CPM-K1 CPM-LNK2 at 45, E3
/// deleted CPM-K4). Each test makes one save's link change on the save before it and compares the records with the
/// program's. The saves are not in the public repo: CPM_TONIGHT names their folder (pc-captures/tonight/results). They
/// are read per section (ProgramModel.ReadOnly): their sections 1, 7 and 8 hold records not learnt yet.
/// </summary>
static class EdbLinkObjectsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string V(Value v) => v.Items is { } l ? "[" + string.Join(",", l.Select(V)) + "]" : v.Kind is Kind.Double or Kind.Single ? v.Double.ToString("R") : v.Kind == Kind.Text ? v.Text : v.Number.ToString();

    /// <summary>Two values the same; the local axes (a table of doubles) to the last digit but one: ETABS's sine of 45
    /// degrees is 0.7071067811865476 where .NET's is 0.7071067811865475 (CPM-K1 in E2; CPM-K3's 30 degrees agree).</summary>
    static bool Same(Value a, Value b) =>
        a.Kind == Kind.Table && b.Kind == Kind.Table && a.Items!.Count == b.Items!.Count
            ? a.Items.Zip(b.Items).All(p => Math.Abs(p.First.Double - p.Second.Double) <= 2e-16)
            : V(a) == V(b);

    static List<Value> Links(ProgramModel m) => m.Section(4).Items![EdbEdits.LinkList].Items ?? [];
    static List<Value> Joints(ProgramModel m) => m.Section(4).Items![0].Items!;

    /// <summary>The differences in sections 3 and 4 that are not the save's other changes.</summary>
    static List<string> Diff(ProgramModel ours, ProgramModel theirs, params string[] others) =>
        ProgramFileDiff.Of(ours, theirs, Enumerable.Range(1, 11).Where(s => s is not (3 or 4)).ToHashSet())
            .Where(d => !others.Any(o => d.Path.Contains(o, StringComparison.Ordinal)))
            // A list's count as read (1 x n): written from its items, so it is not compared.
            .Where(d => !(System.Text.RegularExpressions.Regex.IsMatch(d.Ours, @"^1x\d+$") && System.Text.RegularExpressions.Regex.IsMatch(d.Theirs, @"^1x\d+$")))
            .Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}").ToList();

    public static IEnumerable<(string Name, Action Body)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_TONIGHT") is not { Length: > 0 } folder) yield break;
        string Save(string e) => Path.Combine(folder, e, e + ".EDB");
        if (!new[] { "E1", "E2", "E3" }.All(e => File.Exists(Save(e)))) yield break;
        var basePath = Path.Combine(folder, "..", "..", "..", "edb-older-versions", "samples", "edits", "00-base.EDB");
        if (!File.Exists(basePath)) yield break;
        // Sections 1 (stories), 7 (groups) and 8 (piers and spandrels) of these saves hold records not learnt yet (E1's
        // section 1 and spandrel, E2's LLRF in section 7). The edits read the stories and groups, so a save whose section
        // does not read borrows it from the nearest save that does (E1, else 00-base: the same three stories). Only
        // sections 3 and 4 are compared, so what the edit does to a borrowed section is not looked at.
        ProgramModel Read(string e)
        {
            var m = ProgramModel.ReadOnly(ProgramFile.Read(Save(e)));
            foreach (var section in new[] { 1, 7, 8 })
            {
                try { m.Section(section); }
                catch (InvalidDataException)
                {
                    Value? lent = null;
                    foreach (var from in new[] { Save("E1"), basePath })
                        try { lent = ProgramModel.ReadOnly(ProgramFile.Read(from)).Section(section); break; } catch (InvalidDataException) { }
                    var taken = (Value?[])typeof(ProgramModel).GetField("taken", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(m)!;
                    taken[section - 1] = lent;
                }
            }
            return m;
        }
        // E3's other changes: frame B6's temperature load (17), and the strips' GUIDs ETABS fills in on a save.
        string[] e3Others = ["TemperatureLoad@2/T", "S_PTStressCheckData@2/Guid"];

        yield return ("EDB edits: deleting link CPM-K4 from E2 gives E3's sections 3 and 4 (its bay, joints and points go; tonight 2026-12-14)", () =>
        {
            var m = Read("E2");
            new EdbEdits(m).DeleteLink("CPM-K4");
            var d = Diff(m, Read("E3"), e3Others);
            Check(d.Count == 0, "differences:\n" + string.Join("\n", d.Take(30)));
        });

        yield return ("EDB edits: two links swap their unique names and nothing else in the file changes", () =>
        {
            var m = Read("E2");
            new EdbEdits(m).NameLinks(new Dictionary<string, string> { ["CPM-K3"] = "CPM-K4", ["CPM-K4"] = "CPM-K3" });
            var d = Diff(m, Read("E2"));
            Check(d.Count == 2 && d.All(x => x.Contains("Name")), "differences:\n" + string.Join("\n", d.Take(30)));
        });

        yield return ("EDB edits: link CPM-K4 drawn again on E3 is E2's: its record, bay N3 and two new joints (tonight 2026-12-14)", () =>
        {
            // ETABS drew CPM-K4 before E2's later points, so its plan points sit before them in E2; drawn on E3 they come
            // last. The records are compared, not the lists' order.
            var (m, e2) = (Read("E3"), Read("E2"));
            var k4 = Links(e2).Single(k => k.Items![EdbEdits.KName].Text == "CPM-K4").Items!;
            var points = Records(e2, 3, 0);
            var edits = new EdbEdits(m);
            var theirJoints = k4[EdbEdits.KJoints].Items!.Take(2).Select(j => Joints(e2)[(int)j.Number - 1]).ToList();
            var ends = theirJoints.Select(f =>
            {
                edits.NewPointName = points[(int)f.Field("Number")!.Number - 1].Field("Name")!.Text;
                var name = edits.AddJoint(f.Field("X")!.Double, f.Field("Y")!.Double, f.Field("Z")!.Double);
                edits.NewPointName = null;
                return name;
            }).ToList();
            edits.AddLink("CPM-K4", ends[0], ends[1], "Link1", 0);
            var ours = Links(m).Single(k => k.Items![EdbEdits.KName].Text == "CPM-K4").Items!;
            for (var k = 0; k < ours.Count; k++)
                if (k is not (4 or EdbEdits.KJoints)) Check(V(ours[k]) == V(k4[k]), $"field {k}: {V(ours[k])} | {V(k4[k])}");
            var (bo, bt) = (m.Section(3).Items![EdbEdits.LinkBayList].Items![2].Items!, Records(e2, 3, EdbEdits.LinkBayList)[2].Items!);
            for (var k = 1; k < bo.Count; k++)
                if (bo[k].Name is not ("PointI" or "PointJ")) Check(V(bo[k]) == V(bt[k]), $"bay field {k} ({bo[k].Name}): {V(bo[k])} | {V(bt[k])}");
            // The joints, field by field, but their unique names, plan point numbers and GUIDs.
            var ourJoints = ours[EdbEdits.KJoints].Items!.Take(2).Select(j => Joints(m)[(int)j.Number - 1]).ToList();
            for (var e = 0; e < 2; e++)
            {
                var (jo, jt) = (ourJoints[e].Items!, theirJoints[e].Items!);
                for (var k = 0; k < jo.Count; k++)
                    if (jo[k].Name is not ("Name" or "Number" or "Guid")) Check(V(jo[k]) == V(jt[k]), $"end {e} joint field {k} ({jo[k].Name}): {V(jo[k])} | {V(jt[k])}");
            }
        });

        yield return ("EDB edits: link CPM-K1 given CPM-LNK2 at 45 degrees on E1 is E2's record (tonight 2026-12-14)", () =>
        {
            var m = Read("E1");
            new EdbEdits(m).SetLinkAssign("CPM-K1", "CPM-LNK2", 45);
            var (ours, theirs) = (Links(m)[0].Items!, Links(Read("E2"))[0].Items!);
            Check(ours.Count == theirs.Count, "field count");
            // Field 5, the joints: E2's merge of CPM-P2 into CPM-P1 took a joint out before them, so they are one less.
            for (var k = 0; k < ours.Count; k++)
                if (k is not (4 or EdbEdits.KJoints)) Check(Same(ours[k], theirs[k]), $"field {k}: {V(ours[k])} | {V(theirs[k])}");
            Check(V(ours[EdbEdits.KJoints]) == "[32,33,0]" && V(theirs[EdbEdits.KJoints]) == "[31,32,0]", "the joints");
        });

        yield return ("EDB edits: link CPM-K3 drawn on E1 from Story1 to Story2 at 30 degrees is E2's record (tonight 2026-12-14)", () =>
        {
            var (m, e2) = (Read("E1"), Read("E2"));
            var k3 = Links(e2).Single(k => k.Items![EdbEdits.KName].Text == "CPM-K3");
            var points = Records(e2, 3, 0);
            var edits = new EdbEdits(m);
            var ends = k3.Items![EdbEdits.KJoints].Items!.Take(2).Select(j =>
            {
                var f = Joints(e2)[(int)j.Number - 1];
                var (x, y, z) = (f.Field("X")!.Double, f.Field("Y")!.Double, f.Field("Z")!.Double);
                if (edits.JointAt(x, y, z) is { } there) return there;
                edits.NewPointName = points[(int)f.Field("Number")!.Number - 1].Field("Name")!.Text;
                var name = edits.AddJoint(x, y, z);
                edits.NewPointName = null;
                return name;
            }).ToList();
            edits.AddLink("CPM-K3", ends[0], ends[1], "Link1", 30);
            var ours = Links(m).Single(k => k.Items![EdbEdits.KName].Text == "CPM-K3").Items!;
            var theirs = k3.Items!;
            Check(ours.Count == theirs.Count, "field count");
            // The joints are compared by where they are: E2 added other joints before them.
            for (var k = 0; k < ours.Count; k++)
                if (k is not (4 or EdbEdits.KJoints)) Check(Same(ours[k], theirs[k]), $"field {k}: {V(ours[k])} | {V(theirs[k])}");
            string At(ProgramModel model, Value j) => Joints(model)[(int)j.Number - 1] is var f ? $"{f.Field("X")!.Double},{f.Field("Y")!.Double},{f.Field("Z")!.Double}" : "";
            for (var e = 0; e < 2; e++)
                Check(At(m, ours[EdbEdits.KJoints].Items![e]) == At(e2, theirs[EdbEdits.KJoints].Items![e]), $"end {e}");
            Check(ours[EdbEdits.KJoints].Items![2].Number == 0, "a third joint number 0");
            // Its bay: N2, as E2's, with the same flags and story count.
            var (bo, bt) = (m.Section(3).Items![EdbEdits.LinkBayList].Items![1].Items!, Records(e2, 3, EdbEdits.LinkBayList)[1].Items!);
            for (var k = 1; k < bo.Count; k++)
                if (bo[k].Name is not ("PointI" or "PointJ")) Check(V(bo[k]) == V(bt[k]), $"bay field {k} ({bo[k].Name}): {V(bo[k])} | {V(bt[k])}");
        });

        if (File.Exists(Save("F1")))
            yield return ("EDB edits: upright link CPM-K6 drawn on 00-base from Story1 to Story2 on one plan point is F1's record and bay (Kind 1; tonight 2026-12-14)", () =>
            {
                // F1 (ETABS 23.2 on 00-base, 2026-12-14): CPM-K6 goes up from plan point 3 at Story1 to Story2, Link1, angle 0:
                // Kind 1, axes 1 = Z, 2 = X, 3 = Y, its bay with the same point at both ends and one story between.
                var (m, f1) = (ProgramModel.ReadOnly(ProgramFile.Read(basePath)), Read("F1"));
                var k6 = Links(f1).Single(k => k.Items![EdbEdits.KName].Text == "CPM-K6");
                var points = Records(f1, 3, 0);
                var edits = new EdbEdits(m);
                var ends = k6.Items![EdbEdits.KJoints].Items!.Take(2).Select(j =>
                {
                    var f = Joints(f1)[(int)j.Number - 1];
                    var (x, y, z) = (f.Field("X")!.Double, f.Field("Y")!.Double, f.Field("Z")!.Double);
                    if (edits.JointAt(x, y, z) is { } there) return there;
                    edits.NewPointName = points[(int)f.Field("Number")!.Number - 1].Field("Name")!.Text;
                    var name = edits.AddJoint(x, y, z);
                    edits.NewPointName = null;
                    return name;
                }).ToList();
                edits.AddLink("CPM-K6", ends[0], ends[1], "Link1", 0);
                var ours = Links(m).Single(k => k.Items![EdbEdits.KName].Text == "CPM-K6").Items!;
                var theirs = k6.Items!;
                Check(ours.Count == theirs.Count, "field count");
                // Field 1 (the bay number): F1 drew CPM-K5 first, so CPM-K6's bay is N2 there and N1 here.
                for (var k = 0; k < ours.Count; k++)
                    if (k is not (1 or 4 or EdbEdits.KJoints)) Check(Same(ours[k], theirs[k]), $"field {k}: {V(ours[k])} | {V(theirs[k])}");
                string At(ProgramModel model, Value j) => Joints(model)[(int)j.Number - 1] is var f ? $"{f.Field("X")!.Double},{f.Field("Y")!.Double},{f.Field("Z")!.Double}" : "";
                for (var e = 0; e < 2; e++)
                    Check(At(m, ours[EdbEdits.KJoints].Items![e]) == At(f1, theirs[EdbEdits.KJoints].Items![e]), $"end {e}");
                var bayOurs = m.Section(3).Items![EdbEdits.LinkBayList].Items!.Last().Items!;
                var bayTheirs = Records(f1, 3, EdbEdits.LinkBayList)[(int)theirs[1].Number - 1].Items!;
                for (var k = 1; k < bayOurs.Count; k++)
                    if (bayOurs[k].Name is not ("Name" or "PointI" or "PointJ")) Check(V(bayOurs[k]) == V(bayTheirs[k]), $"bay field {k} ({bayOurs[k].Name}): {V(bayOurs[k])} | {V(bayTheirs[k])}");
                Check(V(bayOurs.First(v => v.Name == "PointI")) == V(bayOurs.First(v => v.Name == "PointJ")), "one plan point at both ends");
            });
        if (File.Exists(Save("F1")) && File.Exists(Save("F2")))
            yield return ("EDB edits: link CPM-K5 reversed on F1 is F2's sections 3 and 4 (joints swapped, axes 1 and 2 turned; ETABS 23.2 Ultimate 2026-12-14)", () =>
            {
                var m = Read("F1");
                new EdbEdits(m).ReverseLink("CPM-K5");
                var d = Diff(m, Read("F2"));
                Check(d.Count == 0, "differences:\n" + string.Join("\n", d.Take(30)));
            });
    }

    static List<Value> Records(ProgramModel m, int section, int list) => m.Section(section).Items![list].Items ?? [];
}
