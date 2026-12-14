using CsiProMax.E2k;
using CsiProMax.ProgramFiles;
using CsiProMax.Model;

/// <summary>Changes learnt from tonight's ETABS 23.2 saves (pc-captures/tonight/results E1-E5, 2026-12-14, Ahmed's PC):
/// each is made on the save before with the Engine's writer and compared with the program's own save, record by
/// record, in the sections it touches. Needs CPM_TONIGHT (the results folder).</summary>
static class EdbTonightAreasTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_TONIGHT") is not { Length: > 0 } root || !File.Exists(Path.Combine(root, "E2", "E2.EDB"))) yield break;
        ProgramModel Save(string e) => ProgramModel.ReadOnly(ProgramFile.Read(Path.Combine(root, e, e + ".EDB")));
        yield return ("edb tonight: a second temperature load in the same pattern is a second record after the first (E1 -> E2, B5)", () =>
        {
            var (e1, e2) = (Save("E1"), Save("E2"));
            var frame = e1.Section(4).Items![1].Items![34];
            var name = frame.Field("Name")!.Text;
            new EdbEdits(e1).AddFrameTemperatureLoad(name, "Dead", 7);
            var ours = frame.Field("TemperatureLoads")!.Items!;
            var theirs = e2.Section(4).Items![1].Items![34].Field("TemperatureLoads")!.Items!;
            if (ours.Count != 2 || theirs.Count != 2) throw new Exception($"loads {ours.Count} / {theirs.Count}");
            for (var i = 0; i < 2; i++)
                for (var k = 0; k < ours[i].Items!.Count; k++)
                    if (ours[i].Items![k].Name != "Guid" && !ours[i].Items![k].Bytes.AsSpan().SequenceEqual(theirs[i].Items![k].Bytes))
                        throw new Exception($"load {i} field {k}: {ours[i].Items![k].Double} / {theirs[i].Items![k].Double}");
        });

        yield return ("edb tonight: a slab property made a wall keeps its place, as ETABS saved CPM-S2W (E1 -> E2)", () =>
        {
            var (e1, e2) = (Save("E1"), Save("E2"));
            new EdbEdits(e1).SetSlabToWall("CPM-S2W", "ShellThick", 300);
            var ours = e1.Section(2).Field("Shells")!.Items!;
            var theirs = e2.Section(2).Field("Shells")!.Items!;
            var at = ours.FindIndex(s => s.Field("Name")?.Text == "CPM-S2W");
            if (at < 0 || theirs[at].Field("Name")?.Text != "CPM-S2W") throw new Exception("CPM-S2W not at the same place");
            var o = ours[at].Items!; var t = theirs[at].Items!;
            for (var k = 0; k < o.Count; k++)
            {
                if (o[k].Name is "Guid" or "Color") continue;
                if (!Same(o[k], t[k])) throw new Exception($"field {k} ({o[k].Name}) differs from ETABS's");
            }
        });
        yield return ("edb tonight: a wall property made a slab again is ETABS's own slab record (E2 -> E1's CPM-S2W)", () =>
        {
            var (e2, e1) = (Save("E2"), Save("E1"));
            new EdbEdits(e2).SetWallToSlab("CPM-S2W", "ShellThin", 175);
            var ours = e2.Section(2).Field("Shells")!.Items!;
            var theirs = e1.Section(2).Field("Shells")!.Items!;
            var at = ours.FindIndex(s => s.Field("Name")?.Text == "CPM-S2W");
            if (at < 0 || theirs[at].Field("Name")?.Text != "CPM-S2W") throw new Exception("CPM-S2W not at the same place");
            var o = ours[at].Items!; var t = theirs[at].Items!;
            for (var k = 0; k < o.Count; k++)
            {
                if (o[k].Name is "Guid" or "Color" || k == 12) continue;
                if (!Same(o[k], t[k])) throw new Exception($"field {k} ({o[k].Name}) differs from ETABS's");
            }
        });
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } samples)
            yield return ("edb save: SLAB200 made a wall, then a one-way ShellThick drop panel of 300 again (00-base, every-option kind=wall then one_way)", () =>
            {
                var copy = Path.Combine(Path.GetTempPath(), "cpm-w2s-" + Guid.NewGuid().ToString("N") + ".EDB");
                File.Copy(Path.Combine(samples, "edits", "00-base.EDB"), copy);
                try
                {
                    var m = EdbSave.Open(copy);
                    var sp = m.ShellSections.Find(x => x.Name == "SLAB200")!;
                    var mods = sp.Lines.Where(l => l.Count > 0 && l[0].EndsWith("MOD", StringComparison.Ordinal)).ToList();
                    sp.Lines = [["PROPTYPE", "\"Wall\"", "MATERIAL", "\"4000Psi\"", "MODELINGTYPE", "\"ShellThick\"", "WALLTHICKNESS", "300"], .. mods];
                    var r = EdbSave.Save(copy, m, copy + ".1.EDB");
                    if (!r.Written) throw new Exception("wall not written: " + string.Join(" | ", r.Refused));
                    var m2 = EdbSave.Open(copy + ".1.EDB");
                    var sp2 = m2.ShellSections.Find(x => x.Name == "SLAB200")!;
                    sp2.Lines = [["PROPTYPE", "\"Slab\"", "MATERIAL", "\"4000Psi\"", "MODELINGTYPE", "\"ShellThick\"", "ONEWAYLOADDIST", "\"Yes\"", "SLABTYPE", "\"Drop\"", "SLABTHICKNESS", "300"], .. mods];
                    var r2 = EdbSave.Save(copy + ".1.EDB", m2, copy + ".2.EDB");
                    if (!r2.Written) throw new Exception("slab not written: " + string.Join(" | ", r2.Refused));
                }
                finally { foreach (var f in new[] { copy, copy + ".1.EDB", copy + ".2.EDB" }) File.Delete(f); }
            });
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } samples2 && File.Exists(Path.Combine(root, "F1", "F1.EDB")))
            yield return ("edb save: a floor made an opening is ETABS's own null opening on its corners, as F1's CPM-OP1 (00-base, F3 -> A2)", () =>
            {
                var copy = Path.Combine(Path.GetTempPath(), "cpm-op-" + Guid.NewGuid().ToString("N") + ".EDB");
                File.Copy(Path.Combine(samples2, "edits", "00-base.EDB"), copy);
                try
                {
                    var m = EdbSave.Open(copy);
                    var z = m.Elevation(m.StoryIndex("Story2"));
                    var floor = m.AddArea([new(30000, 0, z), new(33000, 0, z), new(33000, 3000, z), new(30000, 3000, z)], "SLAB200");
                    var r = EdbSave.Save(copy, m, copy + ".1.EDB");
                    if (!r.Written) throw new Exception("floor not written: " + string.Join(" | ", r.Refused));
                    var m2 = EdbSave.Open(copy + ".1.EDB");
                    var a = m2.AreaAssigns.Single(x => x.Label == floor.Label && x.Story == "Story2");
                    a.Extra.Add(["OPENING", "\"Yes\""]);
                    var r2 = EdbSave.Save(copy + ".1.EDB", m2, copy + ".2.EDB");
                    if (!r2.Written) throw new Exception("opening not written: " + string.Join(" | ", r2.Refused));
                    var ours = ProgramModel.ReadOnly(ProgramFile.Read(copy + ".2.EDB")).Section(4).Items![2].Items!.Last().Items!;
                    var theirs = Save("F1").Section(4).Items![2].Items!.Single(x => x.Items![1].Text == "CPM-OP1").Items!;
                    var d = new List<string>();
                    for (var k = 0; k < ours.Count; k++)
                        if (k != 1 && ours[k].Name is not ("Guid" or "Hinge" or "WallHinge" or "SlabDesign") && !(k == 21 && Near(ours[k], theirs[k])) && !Same(ours[k], theirs[k])) d.Add($"field {k} ({ours[k].Name}) {Show(ours[k])} / {Show(theirs[k])}");
                    // The hinge holders (72, 74) and the slab design holder ETABS keeps from the floor (178) differ only in their
                    // GUIDs; the corners' tributary areas (21) in the last digit.
                    static string NoGuids(Value v) => System.Text.RegularExpressions.Regex.Replace(Full(v), "[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", "g");
                    foreach (var k in new[] { 72, 74, 178 }) if (NoGuids(ours[k]) != NoGuids(theirs[k])) d.Add($"field {k}: {Show(ours[k])} / {Show(theirs[k])}");
                    if (d.Count > 0) throw new Exception("differs from ETABS's: " + string.Join(", ", d));
                }
                finally { foreach (var f in new[] { copy, copy + ".1.EDB", copy + ".2.EDB" }) File.Delete(f); }
            });
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } samples3 && File.Exists(Path.Combine(root, "F1", "F1.EDB")))
            yield return ("edb save: a beam made a circular arc through a third point is F1's CPM-CB1 (curve type 1, three points; ETABS 23.2 Ultimate)", () =>
            {
                var copy = Path.Combine(Path.GetTempPath(), "cpm-cb-" + Guid.NewGuid().ToString("N") + ".EDB");
                File.Copy(Path.Combine(samples3, "edits", "00-base.EDB"), copy);
                try
                {
                    var m = EdbSave.Open(copy);
                    var z = m.Elevation(m.StoryIndex("Story2"));
                    var beam = m.AddFrame(new(40000, 0, z), new(46000, 0, z), "ConcBm");
                    var r = EdbSave.Save(copy, m, copy + ".1.EDB");
                    if (!r.Written) throw new Exception("beam not written: " + string.Join(" | ", r.Refused));
                    var m2 = EdbSave.Open(copy + ".1.EDB");
                    (m2.Curves ??= []).Add(new CurveData { Kind = "line", Label = beam.Label, Story = "Story2", Type = "Circular Curve", Points = [[40000, 0, z], [46000, 0, z], [43000, 1000, z]] });
                    var r2 = EdbSave.Save(copy + ".1.EDB", m2, copy + ".2.EDB");
                    if (!r2.Written) throw new Exception("curve not written: " + string.Join(" | ", r2.Refused));
                    Value Curve(string f, Func<Value, bool> which) => ProgramModel.ReadOnly(ProgramFile.Read(f)).Section(4).Items![1].Items!.Single(which).Field("Curve")!;
                    var ours = Curve(copy + ".2.EDB", x => x.Field("Curve")!.Items![0].Number == 1);
                    var theirs = Curve(Path.Combine(root, "F1", "F1.EDB"), x => x.Items![1].Text == "CPM-CB1");
                    if (Full(ours) != Full(theirs)) throw new Exception($"curve {Full(ours)} / ETABS's {Full(theirs)}");
                }
                finally { foreach (var f in new[] { copy, copy + ".1.EDB", copy + ".2.EDB" }) File.Delete(f); }
            });
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } samples4 && File.Exists(Path.Combine(root, "G07", "G07b.EDB")))
            foreach (var (restraint, save) in new[] { ("UZ", "G07b"), ("UX UY UZ RX RY RZ", "G07a") })
                yield return ($"edb save: a new column's base joint restrained {restraint} is ETABS's own restraint record ({save}, ETABS 23.2 Ultimate 2026-12-14)", () =>
                {
                    var copy = Path.Combine(Path.GetTempPath(), "cpm-rs-" + Guid.NewGuid().ToString("N") + ".EDB");
                    File.Copy(Path.Combine(samples4, "edits", "00-base.EDB"), copy);
                    try
                    {
                        var m = EdbSave.Open(copy);
                        var col = m.AddFrame(new(50000, 0, m.Elevation(0)), new(50000, 0, m.Elevation(1)), m.LineAssigns.First(x => m.Lines.Find(l => l.Label == x.Label)?.Kind == LineKind.Column).Section!);
                        var point = m.Lines.Find(l => l.Label == col.Label)!.PointI;
                        var at = m.PointAssigns.Find(x => x.Point == point && x.Story == m.Stories[0].Name);
                        if (at is null) m.PointAssigns.Add(at = new PointAssign { Point = point, Story = m.Stories[0].Name });
                        at.Restraint = restraint;
                        var r = EdbSave.Save(copy, m, copy + ".1.EDB");
                        if (!r.Written) throw new Exception("not written: " + string.Join(" | ", r.Refused));
                        Value Base(string f) => ProgramModel.ReadOnly(ProgramFile.Read(f)).Section(4).Items![0].Items!.Last(j => j.Field("X")!.Double == 50000 && j.Field("Z")!.Double == 0).Items![35];
                        var (ours, theirs) = (Base(copy + ".1.EDB"), Base(Path.Combine(root, "G07", save + ".EDB")));
                        if (Full(ours) != Full(theirs)) throw new Exception($"restraint {Full(ours)} / ETABS's {Full(theirs)}");
                    }
                    finally { File.Delete(copy); File.Delete(copy + ".1.EDB"); }
                });
        if (File.Exists(Path.Combine(root, "G04", "G04a.EDB")) && File.Exists(Path.Combine(root, "G04", "G04.EDB")))
            yield return ("edb save: four floors merged into one with a user mesh is G04's floor (8 corners, 9 points, 4 quads; ETABS 23.2 Ultimate 2026-12-14)", () =>
            {
                var copy = Path.Combine(Path.GetTempPath(), "cpm-um-" + Guid.NewGuid().ToString("N") + ".EDB");
                File.Copy(Path.Combine(root, "G04", "G04a.EDB"), copy);
                try
                {
                    var m = EdbSave.Open(copy);
                    var pieces = m.AreaAssigns.Where(a => a.Story == "Story2" && a.Label is "F2" or "F3" or "F4" or "F5").Select(a => (a.Label, a.Story)).OrderBy(x => x.Label).ToList();
                    var made = UserMeshes.Merge(m, pieces);
                    var r = EdbSave.Save(copy, m, copy + ".1.EDB");
                    if (!r.Written) throw new Exception("not written: " + string.Join(" | ", r.Refused));
                    var shells = ProgramModel.ReadOnly(ProgramFile.Read(copy + ".1.EDB")).Section(4).Items![2].Items!;
                    var ours = shells.Single(x => x.Field("NumMeshPoints")!.Number > 0).Items!;
                    var theirs = Save("G04").Section(4).Items![2].Items!.Single(x => x.Field("NumMeshPoints")!.Number > 0).Items!;
                    var d = new List<string>();
                    foreach (var name in new[] { "NumPoints", "NumMeshPoints", "NumMeshElements", "InsertionTop" })
                        if (Full(ours.First(v => v.Name == name)) != Full(theirs.First(v => v.Name == name))) d.Add(name);
                    var c = ours.FindIndex(v => v.Name == "NumMeshPoints");
                    foreach (var k in new[] { c - 1, c + 1, c + 3 }) if (Full(ours[k]) != Full(theirs[k])) d.Add($"field {k}: {Show(ours[k])} / {Show(theirs[k])}");
                    if (d.Count > 0) throw new Exception("differs from ETABS's: " + string.Join(", ", d));
                }
                finally { File.Delete(copy); File.Delete(copy + ".1.EDB"); }
            });
        var vd02 = Path.Combine(root, "..", "verify", "demcbl", "VD02-spandrel.EDB");
        if (File.Exists(vd02) && File.Exists(Path.Combine(root, "G01", "G01r.EDB")))
            yield return ("edb save: a floor's corner reshaped to a new place is G01r's floor and joint (ETABS 23.2 Ultimate, Draw > Reshape Object, 2026-12-14)", () =>
            {
                var copy = Path.Combine(Path.GetTempPath(), "cpm-rsh-" + Guid.NewGuid().ToString("N") + ".EDB");
                File.Copy(vd02, copy);
                try
                {
                    var m = EdbSave.Open(copy);
                    var floor = m.Areas.Single(a => a.Label == "F1");
                    var at = floor.PointNames.FindIndex(pn => m.Point(pn) is { X: 6000, Y: 0 });
                    floor.PointNames[at] = m.PointAt(7000, 0).Name;
                    var r = EdbSave.Save(copy, m, copy + ".1.EDB");
                    if (!r.Written) throw new Exception("not written: " + string.Join(" | ", r.Refused));
                    ProgramModel Read(string f) => ProgramModel.ReadOnly(ProgramFile.Read(f));
                    var (o, t) = (Read(copy + ".1.EDB"), Read(Path.Combine(root, "G01", "G01r.EDB")));
                    var (so, st) = (o.Section(4).Items![2].Items![0].Items!, t.Section(4).Items![2].Items![0].Items!);
                    var d = new List<string>();
                    for (var k = 0; k < so.Count; k++)
                        if (k is not (20 or 21 or 24 or 25 or 26) && so[k].Name != "Guid" && !Same(so[k], st[k])) d.Add($"shell field {k} ({so[k].Name}): {Show(so[k])} / {Show(st[k])}");
                    if (!Near(so[21], st[21])) d.Add("tributary " + Show(so[21]) + " / " + Show(st[21]));
                    // The centre (24, 25) and polar moment (26) to the last digits ETABS's own sums give (3256.4102564102564 / 3256.410256410256).
                    foreach (var k in new[] { 24, 25, 26 }) if (Math.Abs(so[k].Double - st[k].Double) > 1e-12 * Math.Max(1, Math.Abs(st[k].Double))) d.Add($"field {k}: {so[k].Double} / {st[k].Double}");
                    var (jo, jt) = (o.Section(4).Items![0].Items!, t.Section(4).Items![0].Items!);
                    if (jo.Count != jt.Count) d.Add($"joints {jo.Count} / {jt.Count}");
                    else for (var j = 0; j < jo.Count; j++)
                        for (var k = 0; k < jo[j].Items!.Count; k++)
                            if (jo[j].Items![k].Name != "Guid" && !Same(jo[j].Items![k], jt[j].Items![k])) d.Add($"joint {j + 1} field {k} ({jo[j].Items![k].Name}): {Show(jo[j].Items![k])} / {Show(jt[j].Items![k])}");
                    if (d.Count > 0) throw new Exception("differs from ETABS's: " + string.Join("; ", d.Take(12)));
                }
                finally { File.Delete(copy); File.Delete(copy + ".1.EDB"); }
            });
        var vd02b = Path.Combine(root, "..", "verify", "demcbl", "VD02-spandrel.EDB");
        if (File.Exists(vd02b) && File.Exists(Path.Combine(root, "G06", "G06b.EDB")))
            foreach (var (type, extra, save) in new[] { ("Multilinear Curve", Array.Empty<string>(), "G06a"), ("Spline Curve", new[] { "TENSION", "0" }, "G06b"), ("Bezier Curve", Array.Empty<string>(), "G06c") })
                yield return ($"edb save: beam B1 made a {type} {(save == "G06c" ? "with control points (2000, 500) (4000, 500)" : "through (3000, 500)")} is {save}'s record (ETABS 23.2 Ultimate, 2026-12-14)", () =>
                {
                    var copy = Path.Combine(Path.GetTempPath(), "cpm-cv-" + Guid.NewGuid().ToString("N") + ".EDB");
                    File.Copy(vd02b, copy);
                    try
                    {
                        var m = EdbSave.Open(copy);
                        var z = m.Elevation(m.StoryIndex("Story2"));
                        (m.Curves ??= []).Add(new CurveData { Kind = "line", Label = "B1", Story = "Story2", Type = type, Extra = [.. extra],
                            Points = save == "G06c" ? [[0, 0, z], [2000, 500, z], [4000, 500, z], [6000, 0, z]] : [[0, 0, z], [3000, 500, z], [6000, 0, z]] });
                        var r = EdbSave.Save(copy, m, copy + ".1.EDB");
                        if (!r.Written) throw new Exception("not written: " + string.Join(" | ", r.Refused));
                        Value Curve(string f) => ProgramModel.ReadOnly(ProgramFile.Read(f)).Section(4).Items![1].Items!.Single(x => x.Field("Curve")!.Items![0].Number != 0).Field("Curve")!;
                        var (ours, theirs) = (Curve(copy + ".1.EDB"), Curve(Path.Combine(root, "G06", save + ".EDB")));
                        if (Full(ours) != Full(theirs)) throw new Exception($"curve {Full(ours)} / ETABS's {Full(theirs)}");
                    }
                    finally { File.Delete(copy); File.Delete(copy + ".1.EDB"); }
                });
        var vd02c = Path.Combine(root, "..", "verify", "demcbl", "VD02-spandrel.EDB");
        if (File.Exists(vd02c) && File.Exists(Path.Combine(root, "G05", "G05.EDB")))
            yield return ("edb save: floor F1's edge 1 made a circular arc through (3000, -1000) is G05's record (ETABS 23.2 Ultimate, 2026-12-14)", () =>
            {
                var copy = Path.Combine(Path.GetTempPath(), "cpm-ac-" + Guid.NewGuid().ToString("N") + ".EDB");
                File.Copy(vd02c, copy);
                try
                {
                    var m = EdbSave.Open(copy);
                    (m.Curves ??= []).Add(new CurveData { Kind = "area", Label = "F1", Story = "Story2", Edge = 1, Type = "Circular Curve", Points = [[0, 0, 6000], [6000, 0, 6000], [3000, -1000, 0]] });
                    var r = EdbSave.Save(copy, m, copy + ".1.EDB");
                    if (!r.Written) throw new Exception("not written: " + string.Join(" | ", r.Refused));
                    Value Edge(string f) => ProgramModel.ReadOnly(ProgramFile.Read(f)).Section(4).Items![2].Items![0].Items![7].Items![0];
                    var (ours, theirs) = (Edge(copy + ".1.EDB"), Edge(Path.Combine(root, "G05", "G05.EDB")));
                    if (Full(ours) != Full(theirs)) throw new Exception($"edge {Full(ours)} / ETABS's {Full(theirs)}");
                }
                finally { File.Delete(copy); File.Delete(copy + ".1.EDB"); }
            });
    }

    /// <summary>G02b (ETABS 23.2 Ultimate, 2026-12-14): a wall's top corner moved +500 X where beams and a column met.</summary>
    public static IEnumerable<(string, Action)> JointMove()
    {
        if (Environment.GetEnvironmentVariable("CPM_TONIGHT") is not { Length: > 0 } root || !File.Exists(Path.Combine(root, "G02", "G02b.EDB"))) yield break;
        yield return ("edb edits: a story's joint moved with its beams, column and wall is G02b's records (ETABS 23.2 Ultimate, 2026-12-14)", () =>
        {
            ProgramModel Read(string e) => ProgramModel.ReadOnly(ProgramFile.Read(Path.Combine(root, "G02", e + ".EDB")));
            var (o, t) = (Read("G02a"), Read("G02b"));
            var joint = o.Section(4).Items![0].Items![23].Items![0].Text;
            new EdbEdits(o).MoveStoryJoint(joint, 6500, 12000, "10", new Dictionary<string, string>(), "W2");
            var d = new List<string>();
            void Cmp(string where, Value a, Value b)
            {
                if (a.Name is "Guid" || where.EndsWith("/0") && a.Kind == RecordLayouts.Kind.Text && a.Text.Length == 36) return;
                if (a.Items is { } x && b.Items is { } y)
                {
                    if (x.Count != y.Count) { d.Add($"{where}: {x.Count} / {y.Count} items"); return; }
                    for (var k = 0; k < x.Count; k++) Cmp($"{where}/{k}", x[k], y[k]);
                    return;
                }
                if (a.Kind is RecordLayouts.Kind.Double && b.Kind is RecordLayouts.Kind.Double)
                {
                    if (Math.Abs(a.Double - b.Double) > 1e-13 * Math.Max(1, Math.Abs(b.Double))) d.Add($"{where}: {a.Double:R} / {b.Double:R}");
                    return;
                }
                if (!a.Bytes.AsSpan().SequenceEqual(b.Bytes) || (a.Items is null) != (b.Items is null)) d.Add($"{where}: {Show(a)} / {Show(b)}");
            }
            foreach (var k in new[] { 0, 1, 2, 3, 6 }) Cmp($"bays {k}", o.Section(3).Items![k], t.Section(3).Items![k]);
            foreach (var k in new[] { 0, 1, 2 }) Cmp($"objects {k}", o.Section(4).Items![k], t.Section(4).Items![k]);
            if (d.Count > 0) throw new Exception(string.Join("\n", d.Take(40)));
        });

        yield return ("edb save: a shared wall corner moved is G02b's model (ETABS 23.2 Ultimate, 2026-12-14)", () =>
        {
            var copy = Path.Combine(Path.GetTempPath(), "cpm-g02-" + Guid.NewGuid().ToString("N") + ".EDB");
            File.Copy(Path.Combine(root, "G02", "G02a.EDB"), copy);
            try
            {
                var m = EdbSave.Open(copy);
                var p10 = m.PointAt(6500, 12000).Name;
                // Story2's beams on joint 6 go onto new bays to the new point (Story1 keeps B5, B6, B10).
                foreach (var (old, nu) in new[] { ("B5", "B13"), ("B6", "B14"), ("B10", "B15") })
                {
                    var w = m.Lines.Single(l => l.Label == old);
                    m.Lines.Add(new LineObject { Label = nu, Kind = LineKind.Beam, PointI = w.PointI == "6" ? p10 : w.PointI, PointJ = w.PointJ == "6" ? p10 : w.PointJ, Extra = [.. w.Extra] });
                    m.LineAssigns.Single(a => a.Label == old && a.Story == "Story2").Label = nu;
                }
                var c = m.Lines.Single(l => l.Label == "C6");
                m.Lines.Add(new LineObject { Label = "D1", Kind = LineKind.Brace, PointI = "6", PointJ = p10, StoriesBelowI = 1, Extra = [.. c.Extra] });
                m.LineAssigns.Single(a => a.Label == "C6" && a.Story == "Story2").Label = "D1";
                var wall = m.Areas.Single(a => a.Label == "W1");
                wall.PointNames[2] = p10;
                var r = EdbSave.Save(copy, m, copy + ".1.EDB");
                if (!r.Written) throw new Exception("not written: " + string.Join(" | ", r.Refused));
                if (!r.Edits.Any(e => e.StartsWith("move joint 6 at Story2", StringComparison.Ordinal))) throw new Exception("written without the joint move: " + string.Join(" | ", r.Edits));
                if (Environment.GetEnvironmentVariable("CPM_KEEP_G02") is { Length: > 0 } keep) File.Copy(copy + ".1.EDB", keep, true);
            }
            finally { foreach (var f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(copy) + "*")) File.Delete(f); }
        });
    }

    static string Show(Value v) => v.Items is { } l ? "[" + string.Join(",", l.Take(12).Select(Show)) + (l.Count > 12 ? ",.." : "") + "]" : v.Kind is RecordLayouts.Kind.Double or RecordLayouts.Kind.Single ? v.Double.ToString("R") : v.Kind == RecordLayouts.Kind.Text ? v.Text : v.Number.ToString();

    static string Full(Value v) => v.Items is { } l ? "[" + string.Join(",", l.Select(Full)) + "]" : v.Kind is RecordLayouts.Kind.Double or RecordLayouts.Kind.Single ? v.Double.ToString("R") : v.Kind == RecordLayouts.Kind.Text ? v.Text : v.Number.ToString();

    static bool Near(Value a, Value b) => a.Items is { } x && b.Items is { } y && x.Count == y.Count && x.Zip(y).All(p => Math.Abs(p.First.Double - p.Second.Double) <= 1e-12 * Math.Max(1, Math.Abs(p.Second.Double)));

    static bool Same(Value a, Value b) =>
        a.Bytes.AsSpan().SequenceEqual(b.Bytes) && (a.Items?.Count ?? -1) == (b.Items?.Count ?? -1) && (a.Items is null || a.Items.Zip(b.Items!).All(p => Same(p.First, p.Second)));

}
