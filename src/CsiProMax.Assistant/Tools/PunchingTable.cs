using System.Globalization;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// ETABS's table "Concrete Slab Design - Punching Shear Data" from the file ETABS saves as its design ends (<see cref="SavedPunching"/>). On the large building ETABS took 185 s
/// to give it, its 1,168 joints written 66 times over (fault F105; Ahmed 2027-01-02: "these 3 minutes should be reduced"). Nothing goes out unproven: ETABS's own rows of a few
/// joints of every kind, asked as a group, are set against it, and with one other value the whole table is ETABS's as before. // ETABS itself
/// </summary>
internal static class PunchingTable
{
    private const string Group = "CPM punching proof";
    /// <summary>Joints with a result the program is asked for, and those without one.</summary>
    private const int Most = 24, Without = 4;

    public static bool Is(string name) => ResultTools.Norm(name).Contains("punchingsheardata", StringComparison.Ordinal);

    /// <summary>The program writes the whole list again for each load case and combination shown: once is enough.</summary>
    internal static TableData Once(TableData data)
    {
        if (data.Rows.Count < 2) return data;
        var first = data.Rows[0];
        var n = 1;
        while (n < data.Rows.Count && !data.Rows[n].AsSpan().SequenceEqual(first)) n++;
        if (n == data.Rows.Count || data.Rows.Count % n != 0) return data;
        for (var i = n; i < data.Rows.Count; i++) if (!data.Rows[i].AsSpan().SequenceEqual(data.Rows[i % n])) return data;
        return new TableData(data.Fields, [.. data.Rows.Take(n)]);
    }

    /// <summary>The whole table; null, and why, to ask the program for it.</summary>
    /// <param name="from">When the design began: an older file holds another design.</param>
    public static TableData? Make(ICsiLink e, TableName table, DateTime from, out string said)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var file = CsiTools.ModelFileOf(e.Info().File, e.Program);
            if (!File.Exists(file) || File.GetLastWriteTimeUtc(file) < from) { said = "the model was not saved after its design"; return null; }
            if (SavedPunching.Read(file) is not { Joints.Count: > 0 } saved) { said = "the saved model's punching is not as the files known"; return null; }
            if (saved.Reinforced) { said = "a joint has punching reinforcement"; return null; }
            var read = watch.ElapsedMilliseconds;
            if (e.Tables().FirstOrDefault(t => !t.Empty && t.Name.Equals("Joint Assignments - Summary", StringComparison.OrdinalIgnoreCase)) is not { } summary) { said = "the joints' names were not given"; return null; }
            var labels = e.ReadTable(summary.Key, [], []);
            var ask = Proof(saved.Joints);
            if (ask.Count == 0) { said = "no joint has a result"; return null; }
            TableData? own;
            try
            {
                if (CsiTools.Try(e, "make a group for the punching check", "GroupDef.SetGroup", CsiTools.D(("Name", Group))) is null) { said = "no group could be made"; return null; }
                foreach (var j in ask)
                    if (CsiTools.Try(e, "put a joint in the group", "PointObj.SetGroupAssign", CsiTools.D(("Name", j.Name), ("GroupName", Group), ("Remove", false), ("ItemType", 0))) is null) { said = "a joint could not be put in the group"; return null; }
                own = OfGroup(e, table.Key);
            }
            finally { CsiTools.Try(e, "take the group away", "GroupDef.Delete", CsiTools.D(("Name", Group))); }
            if (own is null) { said = $"{e.Program.Name} gave nothing for the group"; return null; }
            var made = Make(saved, labels, e.Points(), own, [.. ask.Select(j => j.Name)], e.Info().Length, out said);
            said += $" (the file {read} ms, all {watch.ElapsedMilliseconds} ms)";
            return made;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or EtabsException or InvalidOperationException or ArgumentException) { said = ex.Message; return null; }
    }

    /// <summary>The joints to ask for: the worst and one of each kind of place and combination first, the rest spread over the list, and a few without a result.</summary>
    internal static List<SavedPunching.Joint> Proof(IReadOnlyList<SavedPunching.Joint> joints)
    {
        var with = joints.Where(j => j.Checked).ToList();
        if (with.Count == 0) return [];
        var ask = new List<SavedPunching.Joint> { with.MaxBy(j => j.Ratio)!, with.MinBy(j => j.Ratio)! };
        ask.AddRange(with.GroupBy(j => (Place(j.Location), j.Combo)).Select(g => g.Last()));
        ask = [.. ask.Distinct().Take(Most)];
        for (var i = 0; i < Most && ask.Count < Math.Min(Most, with.Count); i++) if (with[(int)((long)i * with.Count / Most)] is var j && !ask.Contains(j)) ask.Add(j);
        var none = joints.Where(j => !j.Checked).ToList();
        for (var i = 0; i < Math.Min(Without, none.Count); i++) ask.Add(none[(int)((long)i * none.Count / Math.Min(Without, none.Count))]);
        return ask;
    }

    private static string Place(int location) => location switch { 1 => "Interior", <= 5 => "Edge", _ => "Corner" };

    /// <summary>The program's own table for the group only.</summary>
    private static TableData? OfGroup(ICsiLink e, string key) => (TableData?)e.Raw("read the punching of a few joints", m =>
    {
        string[] ask = [], fields = [], data = []; int version = 0, records = 0;
        if (Convert.ToInt32(m.DatabaseTables.GetTableForDisplayArray(key, ref ask, Group, ref version, ref fields, ref records, ref data)) != 0 || fields is not { Length: > 0 } || data is null) return (TableData?)null;
        var f = fields; var d = data;
        return Once(new TableData(f, [.. Enumerable.Range(0, Math.Min(records, d.Length / f.Length)).Select(r => d.Skip(r * f.Length).Take(f.Length).Select(v => v ?? "").ToArray())]));
    });

    /// <summary>The force units' sizes in N; the file's forces go to the shown ones by the ratio of two of them.</summary>
    private static readonly double[] Forces = [1, 1000, 9.80665, 9806.65, 4.4482216152605, 4448.2216152605];

    /// <summary>The table's rows, held against the program's own of the joints asked for.</summary>
    internal static TableData? Make(SavedPunching saved, TableData labels, IReadOnlyList<PointRow> points, TableData own, IReadOnlyList<string> asked, string? unit, out string said)
    {
        int story = labels.Fields.ToList().IndexOf("Story"), label = labels.Fields.ToList().IndexOf("Label"), unique = labels.Fields.ToList().IndexOf("UniqueName");
        if (story < 0 || label < 0 || unique < 0) { said = "the joints' names were not given"; return null; }
        var names = new Dictionary<string, (string Story, string Label)>(StringComparer.Ordinal);
        foreach (var r in labels.Rows) names[r[unique]] = (r[story], r[label]);
        var at = points.GroupBy(p => p.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        if (saved.Joints.FirstOrDefault(j => !names.ContainsKey(j.Name) || !at.ContainsKey(j.Name)) is { } lost) { said = $"joint {lost.Name} is not in the model"; return null; }
        // The file's length unit to the one shown, by the joint farthest out.
        var far = saved.Joints.MaxBy(j => Math.Max(Math.Abs(j.X), Math.Abs(j.Y)))!;
        var (a, b) = Math.Abs(far.X) >= Math.Abs(far.Y) ? (far.X, at[far.Name].X) : (far.Y, at[far.Name].Y);
        var length = a == 0 ? 1 : b / a;
        if (!(length > 0)) { said = "the lengths do not agree"; return null; }
        var f = own.Fields.ToList();
        int C(string name) => f.IndexOf(name);
        string[] numbers = ["GlobalX", "GlobalY", "Ratio", "ShrStrMax", "ShrStrCap", "Gamma_v2", "Gamma_v3", "Mu2", "Mu3", "Vu", "UnbalMu2", "UnbalMu3", "Depth", "Perimeter"];
        string[] words = ["Story", "Point", "ReinfType", "Status", "Combo", "Location"];
        if (numbers.Concat(words).FirstOrDefault(n => C(n) < 0) is { } without) { said = $"the table has no {without}"; return null; }
        static double N(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;
        var theirs = own.Rows.GroupBy(r => (r[C("Story")], r[C("Point")])).ToDictionary(g => g.Key, g => g.ToList());
        var mine = saved.Joints.ToDictionary(j => j.Name, StringComparer.Ordinal);
        // The force unit by the greatest shear asked for.
        var force = 0.0;
        if (asked.Select(n => mine[n]).Where(j => j.Checked).MaxBy(j => Math.Abs(j.Shear)) is { } strong && theirs.GetValueOrDefault(names[strong.Name]) is [var row] && strong.Shear != 0)
        {
            var ratio = N(row[C("Vu")]) / strong.Shear;
            force = Forces.SelectMany(x => Forces.Select(y => x / y)).MinBy(x => Math.Abs(x / ratio - 1));
            if (!(Math.Abs(force / ratio - 1) < 1e-3)) force = 0;
        }
        if (force == 0) { said = "the forces do not agree"; return null; }
        // As many decimals as the program writes each column with.
        var decimals = numbers.ToDictionary(n => n, n => own.Rows.Max(r => r[C(n)] is var s && s.IndexOf('.') is >= 0 and var dot ? s.Length - dot - 1 : 0));
        foreach (var n in new[] { "GlobalX", "GlobalY" }) decimals[n] = Math.Max(decimals[n], MeshTables.Decimals(unit));
        double? Value(SavedPunching.Joint j, string n) => n switch
        {
            "GlobalX" => at[j.Name].X, "GlobalY" => at[j.Name].Y,
            _ when !j.Checked => null,
            "Ratio" => j.Ratio, "ShrStrMax" => j.Stress * force / length / length, "ShrStrCap" => j.Capacity * force / length / length, "Gamma_v2" => j.Gamma2, "Gamma_v3" => j.Gamma3,
            "Mu2" => j.Moment2 * force * length / j.Gamma2, "Mu3" => j.Moment3 * force * length / j.Gamma3, "Vu" => j.Shear * force, "UnbalMu2" => j.Moment2 * force * length, "UnbalMu3" => j.Moment3 * force * length,
            "Depth" => j.Depth * length, _ => j.Perimeter * length,
        };
        string Word(SavedPunching.Joint j, string n) => n switch
        {
            "Story" => names[j.Name].Story, "Point" => names[j.Name].Label, "ReinfType" => "None", "Status" => !j.Checked ? "Not Calculated" : j.Ratio > 1 ? "Failed" : "OK",
            "Combo" => j.Combo, _ => j.Checked ? Place(j.Location) : "",
        };
        var values = 0;
        foreach (var name in asked)
        {
            var j = mine[name];
            if (theirs.GetValueOrDefault(names[name]) is not [var r]) { said = $"joint {names[name].Label} of {names[name].Story} was not given once"; return null; }
            foreach (var n in words) if (r[C(n)] != Word(j, n)) { said = $"joint {names[name].Label} of {names[name].Story}: {n} {Word(j, n)} for {r[C(n)]}"; return null; }
            foreach (var n in numbers)
            {
                var (v, s) = (Value(j, n), r[C(n)]);
                if (v is null ? s.Length > 0 : !(Math.Abs(N(s) - v.Value) <= 0.6 * Math.Pow(10, -decimals[n]) + 1e-7 * Math.Abs(v.Value))) { said = $"joint {names[name].Label} of {names[name].Story}: {n} {v} for {s}"; return null; }
                values++;
            }
            // What no saved file was seen with must be empty.
            if (Enumerable.Range(0, f.Count).FirstOrDefault(i => !numbers.Contains(f[i]) && !words.Contains(f[i]) && r[i].Length > 0, -1) is >= 0 and var more) { said = $"{f[more]} is {r[more]}"; return null; }
        }
        var rows = new List<string[]>(saved.Joints.Count);
        foreach (var j in saved.Joints)
        {
            var line = new string[f.Count];
            Array.Fill(line, "");
            foreach (var n in words) line[C(n)] = Word(j, n);
            foreach (var n in numbers) if (Value(j, n) is { } v) line[C(n)] = Text(v, decimals[n]);
            rows.Add(line);
        }
        said = $"{rows.Count} joints from the saved file; {asked.Count} asked of the program, {values} values the same";
        return new TableData(own.Fields, rows);
    }

    /// <summary>As the program writes it: no more zeros than needed.</summary>
    private static string Text(double v, int decimals)
    {
        var s = Math.Round(v, Math.Min(decimals, 15)).ToString("0." + new string('#', Math.Max(decimals, 1)), CultureInfo.InvariantCulture);
        return s == "-0" ? "0" : s;
    }
}
