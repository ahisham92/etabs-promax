namespace CsiProMax.Assistant.Etabs;

/// <summary>
/// What ETABS 24.0.0 does to a model whenever it takes edited tables, whatever the tables are, put right again (seen in ETABS 24 by Yousef, whose
/// program Cobalt does the same after each import; Ahmed 2026-12-31 asked for ETABS 24 from what Cobalt knows; not tried in ETABS 24 by CSI ProMax yet):
/// <list type="bullet">
/// <item>every level member that runs from right to left is turned round, and its releases, offsets and loads at I and J stay behind at the other ends;</item>
/// <item>a pattern live load's case is made once more, "Pattern Live - Auto1" beside "Pattern Live - Auto";</item>
/// <item>an import that stopped halfway counts no error, and leaves no log.</item>
/// </list>
/// Older versions, SAP2000 and SAFE are left as they are.
/// </summary>
internal sealed class Etabs24Tables
{
    static readonly string[] LevelMembers = ["Beam Object Connectivity", "Null Line Object Connectivity"]; // ETABS itself

    readonly Dictionary<string, (string I, string J)> _ends = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> _cases;

    private Etabs24Tables(HashSet<string> cases) => _cases = cases;

    /// <summary>Remembers the members' ends and the load cases before an import; null when the open program is not ETABS 24 or newer.</summary>
    /// <param name="edited">The tables about to go in with their rows, so an end the edit itself changes stays changed.</param>
    public static Etabs24Tables? Before(CsiProgram program, dynamic m, IEnumerable<(string Key, IReadOnlyList<string> Fields, IEnumerable<string[]> Rows)>? edited = null)
    {
        if (program.Key != CsiProgram.Etabs.Key) return null;
        try
        {
            string version = ""; double number = 0;
            m.GetVersion(ref version, ref number);
            if (!int.TryParse((version ?? "").Split('.')[0], out var major) || major < 24) return null;
            var was = new Etabs24Tables(new HashSet<string>(Cases(m), StringComparer.Ordinal));
            foreach (var key in LevelMembers) Ends(Read(m, key, editing: false), was._ends);
            foreach (var t in edited ?? []) if (LevelMembers.Contains(t.Key, StringComparer.OrdinalIgnoreCase)) Ends((t.Fields, t.Rows), was._ends);
            return was;
        }
        catch (Exception ex) when (ex is not EtabsException and not System.Runtime.InteropServices.COMException) { return null; }
    }

    /// <summary>Puts the model right after the import, and says one that stopped: <paramref name="fatal"/> is then at least 1.</summary>
    public void After(dynamic m, ref int fatal, ref string log)
    {
        if (string.IsNullOrWhiteSpace(log)) { fatal = Math.Max(fatal, 1); log = "The import stopped without a log."; return; }
        if (fatal > 0) return;
        var now = new Dictionary<string, (string I, string J)>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in LevelMembers) Ends(Read(m, key, editing: true), now);
        var left = new List<string>();
        foreach (var (name, end) in now)
            if (_ends.TryGetValue(name, out var was) && was != end && was == (end.J, end.I) && Convert.ToInt32(m.EditFrame.ChangeConnectivity(name, was.I, was.J)) != 0) left.Add(name);
        if (left.Count > 0) log += $"\nETABS turned {string.Join(", ", left.Take(10))}{(left.Count > 10 ? $" and {left.Count - 10} more" : "")} round and did not turn them back: check their releases and loads."; // ETABS itself
        foreach (var added in ((IEnumerable<string>)Cases(m)).Where(c => Repeated(c, _cases)).ToList()) m.LoadCases.Delete(added);
    }

    /// <summary>Whether a load case is one of ETABS 24's repeats: an automatic one's own name with a number after it, and not there before.</summary>
    internal static bool Repeated(string name, IReadOnlySet<string> before)
    {
        var plain = name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        return plain.Length < name.Length && !before.Contains(name) && plain.EndsWith(" - Auto", StringComparison.Ordinal) && before.Contains(plain);
    }

    static string[] Cases(dynamic m)
    {
        int n = 0; string[] names = [];
        return Convert.ToInt32(m.LoadCases.GetNameList(ref n, ref names)) == 0 ? names ?? [] : [];
    }

    static (IReadOnlyList<string> Fields, IEnumerable<string[]> Rows) Read(dynamic m, string key, bool editing)
    {
        int version = 0, count = 0; string[] fields = [], data = [];
        if (editing)
        {
            int said = Convert.ToInt32(m.DatabaseTables.GetTableForEditingArray(key, "", ref version, ref fields, ref count, ref data));
            try { m.DatabaseTables.CancelTableEditing(); } catch { /* nothing open */ }
            if (said != 0) return ([], []);
        }
        else
        {
            string[] ask = [];
            if (Convert.ToInt32(m.DatabaseTables.GetTableForDisplayArray(key, ref ask, "", ref version, ref fields, ref count, ref data)) != 0) return ([], []);
        }
        return fields is { Length: > 0 } && data is not null ? (fields, data.Chunk(fields.Length)) : ([], []);
    }

    static void Ends((IReadOnlyList<string> Fields, IEnumerable<string[]> Rows) table, Dictionary<string, (string I, string J)> into)
    {
        int At(string field) { for (var k = 0; k < table.Fields.Count; k++) if (table.Fields[k].Equals(field, StringComparison.OrdinalIgnoreCase)) return k; return -1; }
        var (name, i, j) = (At("UniqueName"), At("UniquePtI"), At("UniquePtJ"));
        if (name < 0 || i < 0 || j < 0) return;
        foreach (var r in table.Rows) if (r.Length > Math.Max(name, Math.Max(i, j)) && !string.IsNullOrEmpty(r[name])) into[r[name]] = (r[i], r[j]);
    }
}
