using System.Text.RegularExpressions;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// The assignment kinds and load directions ETABS 23.2 saved for the Engine in AS1a to AS1c (2026-12-23: every kind given, changed and
/// taken off on 26 frames, 27 areas and 69 joints of 00-base). With the PC captures there, each save's assignments are written into the one
/// before it and every record is compared with ETABS's own, field by field.
/// </summary>
static class EdbAssignKindTests
{
    const string Folder = "/mnt/project-files/pc-captures/tonight/sapsaves26/results/GAPS";
    static string Of(string save) => Path.Combine(Folder, save, save + ".EDB");

    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    // Two numbers ETABS writes both ways: the object's own place in its load or offset record (0 from its API and tables, the place from
    // its forms) and the number at the end, for local axes -1 or 0.
    static string Said(Value v) => Regex.Replace(Regex.Replace(Text(v), @"(JointGroundDisplacementLoad\{1) \d+ (.*?\]) [01] ", "$1 # $2 # "), @"(FrameOffset\{1) \d+ (.*) (-1|0)\}", "$1 # $2 #}");

    static string Text(Value v) => v.Class is not null ? v.Class + (v.Items is null ? "" : "{" + string.Join(" ", v.Items.Select((x, i) => x.Name == "Guid" || i == 0 && Guid.TryParse(x.Kind == Kind.Text ? x.Text : "", out _) || x.Kind == Kind.Text && Guid.TryParse(x.Text, out _) ? "guid" : Text(x))) + "}")
        : v.Items is not null ? "[" + string.Join(" ", v.Items.Select(Text)) + "]"
        : v.Kind == Kind.Text ? v.Text : v.Kind == Kind.Double ? (Math.Abs(v.Double) is > 1e-300 or 0 ? v.Double.ToString("G12") : "x" + Convert.ToHexString(v.Bytes)) : v.Number.ToString();

    // The places ETABS works out itself and the Engine leaves: which floors are drawn, the areas' punching results, an area's place in its bay.
    static readonly Dictionary<int, int[]> Skipped = new() { [0] = [51], [1] = [], [2] = [2, 39] };

    static List<string> Differences(ProgramModel mine, ProgramModel theirs, Func<string, bool> leave)
    {
        var o = new List<string>();
        foreach (var list in new[] { 0, 1, 2 })
        {
            var names = list == 0 ? 0 : 1;
            var there = theirs.Section(4).Items![list].Items!.ToDictionary(r => r.Items![names].Text);
            foreach (var r in mine.Section(4).Items![list].Items!)
            {
                var name = "joint frame area".Split(' ')[list] + " " + r.Items![names].Text;
                if (!there.TryGetValue(r.Items[names].Text, out var t) || leave(name)) continue;
                for (var k = 0; k < r.Items.Count; k++)
                    if (!Skipped[list].Contains(k) && Said(r.Items[k]) is var a && Said(t.Items![k]) is var b && a != b) o.Add($"{name} field {k}: {a[..Math.Min(4000, a.Length)]}, ETABS's {b[..Math.Min(4000, b.Length)]}");
            }
        }
        return o;
    }

    static void Given(string from, string to)
    {
        if (!File.Exists(Of(from))) return;
        var (target, theirs) = (EdbSave.Open(Of(from)), EdbSave.Open(Of(to)));
        // ETABS gives an area made an opening a label of its own: that change has a test of its own below.
        target.LineAssigns = theirs.LineAssigns;
        target.PointAssigns = theirs.PointAssigns;
        target.AreaAssigns = [.. target.AreaAssigns.Select(a => theirs.AreaAssigns.Find(b => b.Label == a.Label && b.Story == a.Story) ?? a)];
        target.LineLoads = theirs.LineLoads;
        target.PointLoads = theirs.PointLoads;
        target.AreaLoads = [.. theirs.AreaLoads.Where(l => target.AreaAssigns.Any(a => a.Label == l.Object && a.Story == l.Story))];
        var output = Path.Combine(Path.GetTempPath(), $"cpm-{from}-{to}-{Guid.NewGuid():N}.EDB");
        try
        {
            var result = EdbSave.Save(Of(from), target, output);
            Check(result.Written, $"{from} to {to} not written:\n  " + string.Join("\n  ", result.Refused));
            var differ = Differences(ProgramModel.Open(ProgramFile.Read(output)), ProgramModel.Open(ProgramFile.Read(Of(to))), name => name is "area 15" or "area 28");
            if (Environment.GetEnvironmentVariable("CPM_SHOW") is not null) Console.WriteLine($"{from} to {to}: {result.Edits.Count} edits\n  " + string.Join("\n  ", differ) + "\nEDITS\n  " + string.Join("\n  ", result.Edits));
            Check(differ.Count == 0, $"{from} to {to}: {differ.Count} fields are not ETABS's:\n  " + string.Join("\n  ", differ.Take(20)));
        }
        finally { File.Delete(output); }
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("EDB save (AS1): ETABS's saves with joint temperatures, floor cracking and steel design open and are written back byte for byte", () =>
        {
            foreach (var save in new[] { "AS1a", "AS1b", "AS1c" })
                if (File.Exists(Of(save)))
                {
                    // What is inside is compared: the packing around it need not come out the same.
                    var file = ProgramFile.Read(Of(save));
                    Check(ProgramFile.Read(ProgramModel.Open(file).Write()).Data.AsSpan().SequenceEqual(file.Data), $"{save} is not written back as it was");
                }
        });
        yield return ("EDB save (AS1): the assignments changed from AS1a to AS1b are written as ETABS writes them", () => Given("AS1a", "AS1b"));
        yield return ("EDB save (AS1): the assignments taken off from AS1b to AS1c are written as ETABS writes them", () => Given("AS1b", "AS1c"));
        yield return ("EDB save (AS1): the assignments given from AS1c to AS1a are written as ETABS writes them", () => Given("AS1c", "AS1a"));
        yield return ("EDB save (AS1): a wall and a floor made openings keep their loads and go to the opening bays, as AS1b's W7 and F15 did", () =>
        {
            if (!File.Exists(Of("AS1a"))) return;
            var (target, was, theirs) = (EdbSave.Open(Of("AS1a")), Objects(Of("AS1a")), Objects(Of("AS1b")));
            foreach (var label in new[] { "W7", "F15" })
            {
                var a = target.AreaAssigns.Find(x => x.Label == label && x.Story == "Story1") ?? throw new Exception($"AS1a has no {label} at Story1");
                a.Extra.Add(["OPENING", "\"Yes\""]);
            }
            var output = Path.Combine(Path.GetTempPath(), $"cpm-openings-{Guid.NewGuid():N}.EDB");
            try
            {
                var result = EdbSave.Save(Of("AS1a"), target, output);
                Check(result.Written, "openings not written:\n  " + string.Join("\n  ", result.Refused));
                var mine = Objects(output);
                var changed = mine.Where(a => was.Find(b => b.Items![1].Text == a.Items![1].Text) is { } b && b.Items![17].Number != a.Items![17].Number).ToList();
                Check(changed.Count == 2, $"{changed.Count} areas became openings");
                foreach (var a in changed)
                {
                    var name = a.Items![1].Text;
                    var (b, before) = (theirs.Find(x => x.Items![1].Text == name)!, was.Find(x => x.Items![1].Text == name)!);
                    // Fields 2 and 39 are places in lists; a field ETABS's own AS1b changed otherwise (a pier, a load) is not this change.
                    var differ = Enumerable.Range(0, a.Items.Count).Where(k => k is not (2 or 39) && Said(a.Items[k]) != Said(b.Items![k]) && Said(a.Items[k]) != Said(before.Items![k])).ToList();
                    Check(differ.Count == 0, $"area {name}: fields {string.Join(" ", differ)} are not ETABS's");
                    Check(a.Items[12].Number == b.Items![12].Number && a.Items[17].Number == 1 && a.Items[27].Number == 0, $"area {name} is not an opening as ETABS's");
                }
            }
            finally { File.Delete(output); }
        });
        yield return ("EDB save (AS1): a wall's restraints on its edges and a rigid zone factor with automatic lengths are written and read back", () =>
        {
            if (!File.Exists(Of("AS1a"))) return;
            static List<List<string>> Wall(CsiProMax.Model.StructuralModel m, string label) => m.AreaAssigns.Find(x => x.Label == label && x.Story == "Story1")!.Extra;
            static List<List<string>> Beam(CsiProMax.Model.StructuralModel m) => m.LineAssigns.Find(x => x.Label == "B29" && x.Story == "Story1")!.Extra;
            static string? Said(List<List<string>> words, string key) => words.Select(l => l.IndexOf(key) is >= 0 and var i ? l[i + 1].Trim('"') : null).FirstOrDefault(x => x is not null);
            static void Put(List<List<string>> words, string key, string value) { foreach (var l in words) if (l.IndexOf(key) is >= 0 and var i) l[i + 1] = $"\"{value}\""; }
            var path = Of("AS1a");
            Check(Said(Wall(EdbSave.Open(path), "W3"), "ADDRESTRAINT") == "No" && Said(Wall(EdbSave.Open(path), "W7"), "ADDRESTRAINT") == "Yes", "AS1a's own walls are read otherwise");
            foreach (var zone in new[] { "0.3", null })
            {
                var target = EdbSave.Open(path);
                Put(Wall(target, "W3"), "ADDRESTRAINT", zone is null ? "No" : "Yes");
                Put(Wall(target, "W7"), "ADDRESTRAINT", zone is null ? "Yes" : "No");
                var beam = Beam(target);
                foreach (var key in new[] { "LENGTHOFFI", "LENGTHOFFJ", "RIGIDZONE" })
                    foreach (var l in beam) if (l.IndexOf(key) is >= 0 and var i) l.RemoveRange(i, 2);
                beam.RemoveAll(l => l.Count == 0);
                if (zone is not null) beam.Add(["RIGIDZONE", zone]);
                var output = Path.Combine(Path.GetTempPath(), $"cpm-edges-{Guid.NewGuid():N}.EDB");
                var result = EdbSave.Save(path, target, output);
                Check(result.Written, "not written:\n  " + string.Join("\n  ", result.Refused));
                var back = EdbSave.Open(output);
                Check(Said(Wall(back, "W3"), "ADDRESTRAINT") == (zone is null ? "No" : "Yes") && Said(Wall(back, "W7"), "ADDRESTRAINT") == (zone is null ? "Yes" : "No"), "the walls' restraints are not as given");
                Check(Said(Beam(back), "RIGIDZONE") == zone && Said(Beam(back), "LENGTHOFFI") is null, $"B29's rigid zone is {Said(Beam(back), "RIGIDZONE")}, not {zone}");
                if (path != Of("AS1a")) File.Delete(path);
                path = output;
            }
            File.Delete(path);
        });
    }

    static List<Value> Objects(string path) => ProgramModel.Open(ProgramFile.Read(path)).Section(4).Items![2].Items!;
}
