using CsiProMax.E2k;

namespace CsiProMax.CsiTables;

/// <summary>
/// What of a change to the Engine's model ETABS's table rows (<see cref="EtabsTableRows"/>) do not carry. The live save
/// puts a change into the model open in ETABS through those rows only, so a change any part of which they do not carry
/// is refused as a whole and named, never half put in (Ahmed 2026-12-04: zero gaps, no silent loss).
///
/// The change is read from CSI ProMax's .e2k of the model before and after it, line by line. A line is carried when its
/// kind is one EtabsTableRows writes and every keyword whose value changed is one it writes; an object's line needs the
/// object's unique name in the open model too. Keep <see cref="Carried"/> in step with EtabsTableRows: a keyword added
/// there is added here, and nothing here that EtabsTableRows does not write exactly.
/// </summary>
public static class EtabsTableCover
{
    /// <summary>The .e2k line kinds EtabsTableRows writes, with the keywords it writes for each, and whether a line of
    /// that kind may come or go as a whole (a new material, a removed restraint row...).</summary>
    public static readonly IReadOnlyDictionary<string, (string[] Keys, bool Whole)> Carried = new Dictionary<string, (string[], bool)>(StringComparer.OrdinalIgnoreCase)
    {
        ["MATERIAL"] = (["TYPE", "GRADE", "SYMTYPE", "WEIGHTPERVOLUME", "E", "U", "A", "FC", "FY", "FU", "FYE", "FUE"], true),
        ["FRAMESECTION"] = (["MATERIAL", "SHAPE", "D", "B", "AMOD", "A2MOD", "A3MOD", "JMOD", "I2MOD", "I3MOD", "MMOD", "WMOD"], true),
        ["LOADPATTERN"] = (["TYPE", "SELFWEIGHT"], true),
        ["DIAPHRAGM"] = (["TYPE"], true),
        ["LINEASSIGN"] = (["SECTION", "ANG"], false),
        ["AREAASSIGN"] = (["SECTION"], false),
        ["POINTASSIGN"] = (["RESTRAINT"], false),
        ["AREALOAD"] = (["TYPE", "DIR", "LC", "FVAL"], true),
    };

    /// <summary>
    /// The parts of the change from <paramref name="before"/> to <paramref name="after"/> (CSI ProMax's .e2k of the model)
    /// that ETABS's table rows do not carry, each said plainly; empty when all of it is carried. <paramref name="names"/>
    /// are the open model's unique names: an object without one cannot be put in by its rows.
    /// </summary>
    public static List<string> Uncarried(string before, string after, EtabsTableRows.Names? names)
    {
        var b = Lines(before);
        var e = Lines(after);
        var removed = Without(b, e);
        var added = Without(e, b);
        var why = new List<string>();
        var concreteRectangles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in b.Concat(e))
            if (l.Kind == "FRAMESECTION" && string.Equals(l.Keys.GetValueOrDefault("SHAPE"), "Concrete Rectangular", StringComparison.OrdinalIgnoreCase))
                concreteRectangles.Add(l.Names.FirstOrDefault() ?? "");

        foreach (var r in removed)
        {
            var pair = added.FindIndex(a => a.Id == r.Id);
            var now = pair >= 0 ? added[pair] : null;
            if (pair >= 0) added.RemoveAt(pair);
            Check(r, now);
        }
        foreach (var a in added) Check(null, a);
        return why.Distinct().ToList();

        void Check(Line? was, Line? now)
        {
            var line = (now ?? was)!;
            if (!Carried.TryGetValue(line.Kind, out var carried)) { why.Add($"{Section(line)} ({line.Text.Trim()})"); return; }
            if (line.Kind == "FRAMESECTION" && !concreteRectangles.Contains(line.Names.FirstOrDefault() ?? ""))
            { why.Add($"frame section '{line.Names.FirstOrDefault()}' (only concrete rectangular sections go in by ETABS's tables yet)"); return; }
            if (line.Kind == "AREALOAD" && !string.Equals(line.Keys.GetValueOrDefault("TYPE"), "UNIFF", StringComparison.OrdinalIgnoreCase))
            { why.Add($"area load of type {line.Keys.GetValueOrDefault("TYPE")} on {string.Join(" at ", line.Names)}"); return; }
            if (was is null || now is null)
            {
                if (!carried.Whole) { why.Add($"{line.Kind.ToLowerInvariant()} of {string.Join(" at ", line.Names)} added or removed whole ({line.Text.Trim()})"); return; }
                foreach (var k in line.Keys.Keys)
                    if (!carried.Keys.Contains(k, StringComparer.OrdinalIgnoreCase)) why.Add($"{line.Kind.ToLowerInvariant()} {string.Join(" at ", line.Names)}: {k}");
            }
            else
                foreach (var k in was.Keys.Keys.Union(now.Keys.Keys, StringComparer.OrdinalIgnoreCase))
                    if (was.Keys.GetValueOrDefault(k) != now.Keys.GetValueOrDefault(k) && !carried.Keys.Contains(k, StringComparer.OrdinalIgnoreCase))
                        why.Add($"{line.Kind.ToLowerInvariant()} {string.Join(" at ", line.Names)}: {k}");
            if (line.Kind is "LINEASSIGN" or "AREAASSIGN" or "POINTASSIGN" or "AREALOAD" && line.Names.Count >= 2)
            {
                var key = (line.Names[0], line.Names[1]);
                var known = names is not null && line.Kind switch
                {
                    "LINEASSIGN" => names.Frames.ContainsKey(key),
                    "POINTASSIGN" => names.Points.ContainsKey(key),
                    _ => names.Areas.ContainsKey(key),
                };
                if (!known) why.Add($"{line.Kind.ToLowerInvariant()} of {line.Names[0]} at {line.Names[1]}: the object is not found in the open model by its place");
            }
            // A row removed from an object's assignment table is not known to take the assignment away in ETABS.
            if (now is null && line.Kind is "AREALOAD")
                why.Add($"area load taken away from {string.Join(" at ", line.Names)} (ETABS's table import is not known to remove it)");
        }
    }

    /// <summary>One line of the .e2k: its kind (first word), the names after it (the quoted words, an AREALOAD's pattern
    /// and type with them), and its keyword values.</summary>
    private sealed record Line(string Kind, List<string> Names, Dictionary<string, string> Keys, string Text, string Section)
    {
        public string Id => Kind + "|" + string.Join("|", Names);
    }

    private static string Section(Line l) => l.Section.Length > 0 ? l.Section.ToLowerInvariant() : l.Kind.ToLowerInvariant();

    private static List<Line> Lines(string text)
    {
        var lines = new List<Line>();
        var section = "";
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var t = raw.Trim();
            if (t.Length == 0) continue;
            if (t.StartsWith('$')) { section = t.StartsWith("$ File", StringComparison.Ordinal) || t.StartsWith("$ LOG", StringComparison.Ordinal) ? "" : t[1..].Trim(); continue; }
            if (section.Equals("LOG", StringComparison.OrdinalIgnoreCase)) continue;
            var tokens = E2kText.Tokenize(t);
            if (tokens.Count == 0) continue;
            var names = new List<string>();
            var i = 1;
            while (i < tokens.Count && E2kText.IsQuoted(tokens[i])) names.Add(E2kText.Unquote(tokens[i++]));
            var keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (; i < tokens.Count; i++)
            {
                var key = tokens[i];
                var value = i + 1 < tokens.Count ? E2kText.Unquote(tokens[++i]) : "";
                keys[key] = keys.TryGetValue(key, out var had) ? had + " " + value : value;
            }
            // An area's loads are one line per pattern and type: the pattern belongs to the line's identity.
            if (tokens[0].Equals("AREALOAD", StringComparison.OrdinalIgnoreCase))
                names.AddRange([keys.GetValueOrDefault("TYPE") ?? "", keys.GetValueOrDefault("LC") ?? "", keys.GetValueOrDefault("DIR") ?? ""]);
            lines.Add(new Line(tokens[0].ToUpperInvariant(), names, keys, t, section));
        }
        return lines;
    }

    private static List<Line> Without(List<Line> a, List<Line> b)
    {
        var left = b.GroupBy(l => l.Text).ToDictionary(g => g.Key, g => g.Count());
        var only = new List<Line>();
        foreach (var l in a)
            if (left.TryGetValue(l.Text, out var n) && n > 0) left[l.Text] = n - 1;
            else only.Add(l);
        return only;
    }
}
