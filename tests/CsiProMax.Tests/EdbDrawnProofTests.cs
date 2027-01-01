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
            ("DIV0", "DIV1", (m, all) => { foreach (var o in all) ModelOps.Divide(m, o, 2); }),
            ("REV0", "REV1", (m, all) => { foreach (var o in all) ModelOps.Reverse(m, o, true); }),
            ("JOI0", "JOI1", (m, all) => ModelOps.Join(m, all)),
        })
            yield return ($"model: {to} of ETABS's own saves of refused-5 is what the Engine makes of {from} (CPM_REFUSED5)", () =>
            {
                var (ours, theirs) = (EdbSave.Open(Path.Combine(folder, from + ".EDB")), EdbSave.Open(Path.Combine(folder, to + ".EDB")));
                edit(ours, ours.LineAssigns.Where(a => ours.Line(a.Label) is { } l && ours.Point(l.PointI)!.X >= 20000).Select(a => new ModelOps.Obj(true, a.Label, a.Story)).ToList());
                var (a, b) = (Frames(ours), Frames(theirs));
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
