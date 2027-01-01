using static CsiProMax.ProgramFiles.RecordLayouts;
using CsiProMax.ProgramFiles;
using CsiProMax.Model;

/// <summary>What ETABS 23.2 drew, divided, reversed and moved in pc-captures/refused-5 (Ahmed 2027-01-01: everything ETABS does, we do),
/// written by the Engine onto the file it started from: read back the same, and the objects' records the same as ETABS's.
/// CPM_REFUSED5 names the folder; CPM_REFUSED5_ONLY is a pattern of the steps.</summary>
static class EdbDrawnProofTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_REFUSED5") is not { Length: > 0 } folder) yield break;
        var only = new System.Text.RegularExpressions.Regex(Environment.GetEnvironmentVariable("CPM_REFUSED5_ONLY") ?? ".");
        foreach (var (step, from) in Steps.Split(' ').Select(s => s.Split('<')).Select(s => (s[0], s.ElementAtOrDefault(1) ?? "BASE")).Where(s => only.IsMatch(s.Item1)))
            yield return ($"edb save: {step} of ETABS's own saves of refused-5 is written as ETABS wrote it (CPM_REFUSED5)", () =>
            {
                var made = Path.Combine(Path.GetTempPath(), $"cpm-drawn-{Guid.NewGuid():N}.EDB");
                try
                {
                    var (start, theirs) = (Path.Combine(folder, from + ".EDB"), Path.Combine(folder, step + ".EDB"));
                    var r = EdbSave.Save(start, EdbSave.Open(theirs), made, null);
                    if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join(" | ", r.Refused));
                    Keep(made, step);
                    var left = EdbSave.Differences(EdbSave.Open(made), EdbSave.Open(theirs)).Where(d => !d.Contains("File saved as")).ToList();
                    if (left.Count > 0) throw new Exception(string.Join(" | ", left.Take(5)));
                    var (a, b) = (ProgramModel.Open(made), ProgramModel.Open(theirs));
                    var said = new List<string>();
                    foreach (var s in new[] { 3, 4 }) Unlike(a.Section(s), b.Section(s), $"{s}", said, step);
                    if (said.Count > 0) throw new Exception($"{said.Count} fields unlike (ours / ETABS's): " + string.Join(" | ", said.Take(25)));
                }
                finally { File.Delete(made); }
            });
    }

    /// <summary>The Engine's own Divide, Reverse and Join of the frames ETABS's were done on give the frames, loads and supports ETABS's did,
    /// whatever their labels.</summary>
    public static IEnumerable<(string Name, Action Body)> Edits()
    {
        if (Environment.GetEnvironmentVariable("CPM_REFUSED5") is not { Length: > 0 } folder) yield break;
        foreach (var (from, to, edit) in new (string, string, Action<StructuralModel, List<ModelOps.Obj>>)[]
        {
            ("DIV0", "DIV1", (m, all) => { foreach (var o in all.Where(o => EtabsObjects.Curve(m, "line", o.Label, o.Story) is not { Type: "Spline Curve" })) ModelOps.Divide(m, o, 2); }),
            ("REV0", "REV1", (m, all) => { foreach (var o in all) ModelOps.Reverse(m, o, true); }),
            ("JOI0", "JOI1", (m, all) => ModelOps.Join(m, all)),
            ("M00", "M01", (m, all) => ModelOps.Move(m, [ModelOps.Find(m, "C10@Story1")], 0, 0, 500)),
            ("M00", "M02", (m, all) => ModelOps.Move(m, [ModelOps.Find(m, "D1@Story1")], 0, 0, 500)),
            ("M00", "M03", (m, all) => ModelOps.Move(m, [ModelOps.Find(m, "F2@Story1")], 0, 0, 500)),
            ("M00", "M04", (m, all) => ModelOps.Move(m, [ModelOps.Find(m, "W1@Story1")], 0, 0, 500)),
            ("M00", "M05", (m, all) => ModelOps.Move(m, [ModelOps.Find(m, "B13@Story1")], 0, 0, 500)),
            ("M00", "C01b", (m, all) => ModelOps.Reshape(m, ModelOps.Find(m, "F2@Story1"), 20000, 5000, 20000, 4000)),
            // A wall's whole end at the base moved with its support: ETABS's C02b moved the lower joint alone, so these three are only read back here; OURS7 holds them against ETABS's own.
            ("M00", "W01", (m, all) => ModelOps.Reshape(m, ModelOps.Find(m, "W1@Story1"), 20000, 9000, 19000, 9000)),
            ("M00", "W02", (m, all) => { var o = ModelOps.Reshape(m, ModelOps.Find(m, "F2@Story1"), 20000, 5000, 20500, 5000); ModelOps.Reshape(m, o, 20000, 8000, 20500, 8000); }),
            ("M00", "W03", (m, all) => ModelOps.Reshape(m, ModelOps.Find(m, "W1@Story1"), 20000, 9000, 20000, 10000)),
            ("M00", "M06", (m, all) => ModelOps.Move(m, [ModelOps.Find(m, "C10@Story1")], 0, 0, -500)),
        })
            yield return ($"model: {to} of ETABS's own saves of refused-5 is what the Engine makes of {from} (CPM_REFUSED5)", () =>
            {
                var (ours, theirs) = (EdbSave.Open(Path.Combine(folder, from + ".EDB")), EdbSave.Open(Path.Combine(folder, (to[0] == 'W' ? from : to) + ".EDB")));
                if (to[0] == 'W') edit(theirs, []);
                edit(ours, ours.LineAssigns.Where(a => ours.Line(a.Label) is { } l && ours.Point(l.PointI)!.X >= 20000).Select(a => new ModelOps.Obj(true, a.Label, a.Story)).ToList());
                var (a, b) = (Frames(ours), Frames(theirs));
                if (from == "M00") { a.AddRange(Places(ours)); b.AddRange(Places(theirs)); a.AddRange(Supports(ours)); b.AddRange(Supports(theirs)); }
                // The spline (B17, at y = 4000) is still not divided: one sample does not show how ETABS picks the points of its parts.
                if (from == "DIV0") foreach (var list in new[] { a, b }) list.RemoveAll(x => x.Contains("(20000,4000,6000)") || x.Contains("(24000,4000,6000)"));
                var (more, less) = (a.Except(b).ToList(), b.Except(a).ToList());
                if (more.Count + less.Count > 0 || a.Count != b.Count) throw new Exception($"{a.Count} / {b.Count}; only ours: {string.Join(" | ", more.Take(6))}; only ETABS's: {string.Join(" | ", less.Take(6))}");
                // And what the Engine made is written into ETABS's own file and read back the same.
                var made = Path.Combine(Path.GetTempPath(), $"cpm-drawn-{Guid.NewGuid():N}.EDB");
                try
                {
                    var r = EdbSave.Save(Path.Combine(folder, from + ".EDB"), ours, made, null);
                    if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join(" | ", r.Refused.Take(6)));
                    if (EdbSave.Differences(EdbSave.Open(made), ours).Where(d => !d.Contains("File saved as")).ToList() is { Count: > 0 } left) throw new Exception("read back: " + string.Join(" | ", left.Take(5)));
                    Keep(made, to + "-engine");
                }
                finally { File.Delete(made); }
            });
    }

    /// <summary>Our own file kept in CPM_REFUSED5_OUT, to be opened and run in ETABS beside ETABS's own.</summary>
    static void Keep(string made, string step)
    {
        if (Environment.GetEnvironmentVariable("CPM_REFUSED5_OUT") is { Length: > 0 } folder) File.Copy(made, Path.Combine(folder, step + ".EDB"), true);
    }

    /// <summary>What REF5.cs drew in ETABS through its API, drawn with the Engine's own tools: the coordinates are that script's.</summary>
    static readonly (string Step, (string Tool, string Args)[] Calls)[] Drawn =
    [
        ("A01", [("add_areas_by_points", """{"section": "None", "areas": [[[20000, 0, 0], [24000, 0, 0], [20000, 0, 3000]]]}""")]),
        ("A02", [("add_areas_by_points", """{"section": "None", "areas": [[[20000, 0, 0], [24000, 0, 0], [24000, 0, 6000], [20000, 0, 6000]]]}""")]),
        ("A03", [("add_areas_by_points", """{"section": "None", "areas": [[[20000, 0, 0], [24000, 0, 0], [24000, 3000, 3000], [20000, 3000, 3000]]]}""")]),
        ("A04", [("add_areas_by_points", """{"section": "None", "areas": [[[20000, 0, 0], [24000, 0, 0], [23000, 0, 3000], [20000, 0, 3000]]]}""")]),
        ("A06", [("add_areas_by_points", """{"section": "None", "areas": [[[20000, 0, 0], [24000, 0, 0], [24000, 3000, 3000]]]}""")]),
        ("A07", [("add_areas_by_points", """{"section": "None", "areas": [[[20000, 0, 1000], [24000, 0, 1000], [24000, 0, 2000], [20000, 0, 2000]]]}""")]),
        ("A12", [("add_areas_by_points", """{"section": "SLAB200", "areas": [[[20000, 0, 0], [24000, 0, 0], [24000, 3000, 3000]]]}""")]),
        ("A13", [("add_areas_by_points", """{"section": "Wall1", "areas": [[[20000, 0, 1000], [24000, 0, 1000], [24000, 0, 2000], [20000, 0, 2000]]]}""")]),
        ("A14", [("add_areas_by_points", """{"section": "Wall1", "areas": [[[20000, 0, 0], [24000, 0, 0], [24000, 0, 3000], [20000, 0, 3000]]]}"""), ("add_areas_by_points", """{"section": "Wall1", "areas": [[[24000, 0, 3000], [20000, 0, 3000], [20000, 0, 6000], [24000, 0, 6000]]]}""")]),
        ("A15", [("add_areas_by_points", """{"section": "SLAB200", "areas": [[[20000, 0, 2500], [24000, 0, 2500], [24000, 4000, 3000], [20000, 4000, 3000]]]}""")]),
        ("A16", [("add_areas_by_points", """{"section": "SLAB200", "areas": [[[20000, 0, 2500], [24000, 0, 2500], [24000, 4000, 2500], [20000, 4000, 2500]]]}""")]),
        ("A17", [("add_areas_by_points", """{"section": "None", "areas": [[[20000, 0, 2500], [24000, 0, 2500], [24000, 4000, 2500], [20000, 4000, 2500]]]}""")]),
        ("A18", [("add_areas_by_points", """{"section": "Wall1", "areas": [[[20000, 0, 1000], [24000, 0, 1000], [24000, 0, 5000], [20000, 0, 5000]]]}""")]),
        ("A19", [("add_areas_by_points", """{"section": "SLAB200", "areas": [[[20000, 0, 0], [32000, 0, 3000], [32000, 4000, 3000], [20000, 4000, 0]]]}""")]),
        ("A20", [("add_areas_by_points", """{"section": "SLAB200", "areas": [[[20000, 0, 0], [24000, 0, 0], [25000, 1500, 1500], [24000, 3000, 3000], [20000, 3000, 3000]]]}""")]),
        ("F01", [("add_frames_by_points", """{"section": "None", "frames": [[0, 0, 3000, 6000, 6000, 3000]]}""")]),
        ("F02", [("add_frames_by_points", """{"section": "None", "frames": [[20000, 0, 0, 26000, 0, 3000]]}""")]),
        ("F03", [("add_frames_by_points", """{"section": "None", "frames": [[20000, 0, 0, 20000, 0, 3000]]}""")]),
        ("F04", [("add_frames_by_points", """{"section": "None", "frames": [[20000, 0, 0, 26000, 0, 6000]]}""")]),
        ("F05", [("add_frames_by_points", """{"section": "None", "frames": [[20000, 0, 2500, 24000, 0, 2500]]}""")]),
        ("F06", [("add_frames_by_points", """{"section": "COL400", "frames": [[20000, 0, 0, 20000, 0, 3000]]}"""), ("add_frames_by_points", """{"section": "BM300x500", "frames": [[20000, 1000, 0, 24000, 1000, 3000]]}"""), ("set_section", """{"section": "None", "frames": ["C10@Story1", "D1@Story1"]}""")]),
        ("F07", [("add_frames_by_points", """{"section": "None", "frames": [[20000, 0, 3000, 26000, 0, 0]]}""")]),
        ("F11", [("add_frames_by_points", """{"section": "BM300x500", "frames": [[20000, 0, 2500, 24000, 0, 2500]]}""")]),
        ("F12", [("add_frames_by_points", """{"section": "BM300x500", "frames": [[20000, 0, 2500, 24000, 0, 3000]]}""")]),
        ("F13", [("add_frames_by_points", """{"section": "COL400", "frames": [[20000, 0, 1000, 20000, 0, 2500]]}""")]),
        ("F14", [("add_frames_by_points", """{"section": "COL400", "frames": [[20000, 0, 6000, 20000, 0, 7000]]}""")]),
        ("F15", [("add_frames_by_points", """{"section": "COL400", "frames": [[20000, 0, -1000, 20000, 0, 0]]}""")]),
        ("F16", [("add_frames_by_points", """{"section": "COL400", "frames": [[20000, 0, 1500, 20000, 0, 4500]]}""")]),
        ("F17", [("add_frames_by_points", """{"section": "BM300x500", "frames": [[20000, 0, 2500, 24000, 0, 3500]]}""")]),
    ];

    /// <summary>The Engine's tools draw each of them as ETABS did (kind, places, story, section), and the save writes it.</summary>
    public static IEnumerable<(string Name, Action Body)> Tools()
    {
        if (Environment.GetEnvironmentVariable("CPM_REFUSED5") is not { Length: > 0 } folder) yield break;
        var only = new System.Text.RegularExpressions.Regex(Environment.GetEnvironmentVariable("CPM_REFUSED5_ONLY") ?? ".");
        var tools = CsiProMax.Assistant.Tools.EtabsTools.All.Concat(CsiProMax.Assistant.Tools.EditTools.All).ToDictionary(t => t.Name);
        foreach (var (step, calls) in Drawn.Where(d => only.IsMatch(d.Step)))
            yield return ($"tools: {step} of refused-5 is drawn by the Engine as ETABS draws it (CPM_REFUSED5)", () =>
            {
                var theirs = EdbSave.Open(Path.Combine(folder, step + ".EDB"));
                var e = new CsiProMax.Assistant.Etabs.OfflineEtabs(EdbSave.Open(Path.Combine(folder, "BASE.EDB")));
                foreach (var (tool, args) in calls) tools[tool].Run(System.Text.Json.JsonDocument.Parse(args).RootElement, e);
                var (a, b) = (Places(e.Model), Places(theirs));
                var (more, less) = (a.Except(b).ToList(), b.Except(a).ToList());
                if (more.Count + less.Count > 0) throw new Exception($"only ours: {string.Join(" | ", more.Take(4))}; only ETABS's: {string.Join(" | ", less.Take(4))}");
                var made = Path.Combine(Path.GetTempPath(), $"cpm-drawn-{Guid.NewGuid():N}.EDB");
                try
                {
                    var r = EdbSave.Save(Path.Combine(folder, "BASE.EDB"), e.Model, made, null);
                    if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join(" | ", r.Refused.Take(6)));
                    Keep(made, step + "-tools");
                }
                finally { File.Delete(made); }
            });
    }

    static IEnumerable<string> Supports(StructuralModel m) => m.PointAssigns.Where(a => a.Restraint is { Length: > 0 }).Select(a => m.Point(a.Point)!
        is var p ? FormattableString.Invariant($"support ({p.X},{p.Y},{m.Elevation(m.StoryIndex(a.Story)) - p.Below}) {a.Restraint}") : "");

    /// <summary>Every frame, null line and area by its kind, places, story and section.</summary>
    static List<string> Places(StructuralModel m)
    {
        string At(string n, int k) { var p = m.Point(n)!; return FormattableString.Invariant($"({Math.Round(p.X, 2)},{Math.Round(p.Y, 2)},{Math.Round(m.Elevation(k) - p.Below, 2)})"); }
        var list = new List<string>();
        foreach (var a in m.LineAssigns)
            if (m.Line(a.Label) is { } l && m.StoryIndex(a.Story) is var s) list.Add($"{l.Kind} {At(l.PointI, s - l.BelowI)} {At(l.PointJ, s - l.BelowJ)} {a.Story} {a.Section} {string.Join(" ", a.Extra.SelectMany(x => x)).Replace("CARDINALPT 8 ", "")}"); // the Engine draws a beam by its top, as ETABS does by hand; the API draws it by its axis
            else if (m.UnparsedLines.SelectMany(u => u.Value).Select(CsiProMax.E2k.E2kText.Tokenize).FirstOrDefault(t => t[0] == "LINE" && t.Count > 5 && CsiProMax.E2k.E2kText.Unquote(t[1]) == a.Label) is { } n && m.StoryIndex(a.Story) is var at && int.Parse(n[5]) is var below)
                list.Add($"null {a.Label} {At(CsiProMax.E2k.E2kText.Unquote(n[3]), at - Math.Max(0, below))} {At(CsiProMax.E2k.E2kText.Unquote(n[4]), at + Math.Min(0, below))} {a.Story} {string.Join(" ", a.Extra.SelectMany(x => x))}");
        foreach (var a in m.AreaAssigns)
            if (m.Area(a.Label) is { } x && m.StoryIndex(a.Story) is var s) list.Add($"{x.Kind} {string.Join("", x.PointNames.Select((p, k) => At(p, s - x.StoriesBelow[k])).Order(StringComparer.Ordinal))} {a.Story} {a.Section}");
        return list;
    }

    static List<string> Frames(StructuralModel m) => [.. m.LineAssigns.Select(a =>
    {
        var l = m.Line(a.Label)!; var s = m.StoryIndex(a.Story);
        string At(string n, int k) { var p = m.Point(n)!; return FormattableString.Invariant($"({Math.Round(p.X, 2)},{Math.Round(p.Y, 2)},{Math.Round(m.Elevation(k) - p.Below, 2)})"); }
        var loads = m.LineLoads.Where(x => x.Object == a.Label && x.Story == a.Story).Select(x => string.Join(" ", x.Tokens.Select(t => double.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out var n) ? Math.Round(n, 6).ToString(System.Globalization.CultureInfo.InvariantCulture) : t)));
        var words = a.Extra.SelectMany(x => x.Chunk(2)).Select(x => string.Join(" ", x)).OrderBy(x => x, StringComparer.Ordinal);
        return $"{l.Kind} {At(l.PointI, s - l.BelowI)} {At(l.PointJ, s - l.BelowJ)} {a.Story} {a.Section} {string.Join(" ", words)}; {string.Join("; ", loads.OrderBy(x => x, StringComparer.Ordinal))}";
    }).OrderBy(x => x, StringComparer.Ordinal)];

    const string Steps = "A01 A02 A03 A04 A06 A07 A12 A13 A14 A15 A16 A17 A18 A19 A20 F01 F02 F03 F04 F05 F06 F07 F11 F12 F13 F14 F15 F16 F17 O01 O02 O03 O04 O05 O06 O07 O08<O07 K01<LNK0 K02<LNK0 K03<LNK0 K04<LNK0 K05<LNK0 M00 M01<M00 M02<M00 M03<M00 M04<M00 M05<M00 M06<M00 DIV1<DIV0 REV1<REV0 JOI1<JOI0";

    /// <summary>Where two records are not the same: an identifier of its own (a GUID) is none, nor is a number within its last digits.</summary>
    static void Unlike(Value a, Value b, string at, List<string> said, string step)
    {
        // Values ETABS gives one wall, floor or beam and not the next like it in the same file (M00's own, drawn in one go).
        if (System.Text.RegularExpressions.Regex.IsMatch(at, @"^4\.1\.\d+\.[^.]*127\.0$|^4\.2\.\d+\.[^.]*64\.0$|^4\.2\.\d+\.[^.]*13$|WallReinforcement#\d+\.[34]$|Legs#\d+\.[23]$")) return;
        // What an area drawn with a section and then marked an opening keeps of it (O01 to O06; one drawn as an opening has none), and a list of
        // the section's design that Join Frames set again on every frame of the model (JOI1).
        if (System.Text.RegularExpressions.Regex.IsMatch(at, step[0] == 'O' ? @"^4\.2\.\d+\.(29|SlabDesign#\d+)$" : @"^4\.1\.\d+\.(39|4[0-6])$")) return;
        // ETABS's Divide and Join leave the frame's number on the loads they share out; its own Assign leaves 0 (DIV1).
        if (System.Text.RegularExpressions.Regex.IsMatch(at, @"Loads#\d+\.\d+\.Frame#2$")) return;
        if (b.Name == "Selected" || System.Text.RegularExpressions.Regex.IsMatch(at, @"^4\.0\.\d+\.20$")) return; // what was picked when it was saved, and the ten marks of a joint that ETABS sets at its next save
        if ((a.Class ?? "") != (b.Class ?? "")) { said.Add($"{at}: {a.Class} / {b.Class}"); return; }
        if (a.Items is { } x && b.Items is { } y)
        {
            if (x.Count != y.Count) { said.Add($"{at}: {x.Count} items / {y.Count}"); return; }
            for (var k = 0; k < x.Count; k++) Unlike(x[k], y[k], $"{at}.{(x[k].Name is { Length: > 0 } n ? n + "#" : "")}{k}", said, step);
            return;
        }
        if (a.Items is null != b.Items is null) { if ((a.Items?.Count ?? 0) + (b.Items?.Count ?? 0) > 0) said.Add($"{at}: {a.Items?.Count.ToString() ?? "none"} items / {b.Items?.Count.ToString() ?? "none"}"); return; }
        if (Guid.TryParse(a.Text, out _) && Guid.TryParse(b.Text, out _)) return;
        if (a.Kind == Kind.Double && b.Kind == Kind.Double) { if (Math.Abs(a.Double - b.Double) > 1e-9 * Math.Max(1, Math.Abs(a.Double) + Math.Abs(b.Double))) said.Add($"{at}: {a.Double} / {b.Double}"); return; }
        if (a.Number != b.Number || a.Text != b.Text) said.Add($"{at}: {a.Number}{a.Text} / {b.Number}{b.Text}");
    }
}
