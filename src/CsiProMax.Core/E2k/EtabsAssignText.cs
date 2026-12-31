using CsiProMax.Model;

namespace CsiProMax.E2k;

/// <summary>
/// What the forms keep of a frame, a floor, a wall or a joint as rows of ETABS's own assignment tables, as words of an exported
/// .e2k. An .EDB gives these as rows, and its .e2k left them out without a word: additional mass, partial fixity, joint offsets and
/// mirrors, meshing choices, tension and compression limits, material overwrites, floor cracking and edge releases (found on
/// 2026-12-31 beside ETABS 23.2 Ultimate's own .e2k of the same models). The words and their places in the line are ETABS's own: AS1a
/// and AS1c (2026-12-23) and S00002 and X0036 (2026-12-31). What ETABS's own .e2k leaves out too (a floor's joint offsets, a
/// wall's thickness overwrites) and what no file shows a word for is named.
/// </summary>
public static class EtabsAssignText
{
    /// <summary>The words with those the .EDB has beside them that the Engine's model does not follow (StructuralModel.WordsForText):
    /// for an exported .e2k only, so a save's comparison never sees them.</summary>
    internal static List<List<string>> OfFile(StructuralModel m, string label, string story, List<List<string>> extra, List<string>? leftOut)
    {
        if (leftOut is null || m.WordsForText?.Where(w => w.Label == label && w.Story == story).ToList() is not { Count: > 0 } words) return extra;
        extra = extra.Select(l => l.ToList()).ToList();
        foreach (var (_, _, word, value) in words)
        {
            if (word == "RIGIDZONE" && extra.Exists(l => l.Contains("RIGIDZONE") || l.Contains("LENGTHOFFI"))) continue; // the Engine's own since
            if (extra.Find(l => l.IndexOf(word) is >= 0 and var at && at + 1 < l.Count) is { } has) has[has.IndexOf(word) + 1] = value;
            else extra.Add([word, value]);
        }
        return extra;
    }

    static readonly string[] Ends = ["PI", "PJ", "V2I", "V2J", "V3I", "V3J", "TI", "TJ", "M2I", "M2J", "M3I", "M3J"];
    static readonly string[] Offsets = ["XI", "YI", "ZI", "XJ", "YJ", "ZJ"];
    static readonly (string Release, string Spring, string Word)[] Edges =
        [("RInShear", "SInShear", "INPLANE"), ("RDirForce", "SDirForce", "DIRECT"), ("ROutShear", "SOutShear", "OUTOFPLANE"), ("RBending", "SBending", "MOMENT"), ("RTwisting", "STwisting", "TWISTING")];

    /// <summary>A frame's lines with the words of its rows. <paramref name="left"/> gets what has no word.</summary>
    public static List<List<string>> Frame(LineAssign a, List<List<string>> lines, List<string>? left, bool meshed = false)
    {
        if (left is null) return lines;
        var made = lines.Select(l => l.ToList()).ToList();
        foreach (var (table, row) in Rows(a, "Frame Assignments - "))
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string? Take(string field) { taken.Add(field); return row.GetValueOrDefault(field) is { Length: > 0 } v ? v : null; }
            switch (table)
            {
                case "Additional Mass": Put(made, "MASS", Num(Take("AddedMass")), "AUTOMESH"); break;
                case "Material Overwrites": Put(made, "MATERIALOVERWRITE", Quoted(Take("Material")), null); break;
                case "Tension and Compression Limits":
                    if (Yes(Take("IncludeTens")) && Num(Take("TensLimit")) is { } tension) Put(made, "LIMITTENSION", tension, "AUTOMESH");
                    if (Yes(Take("IncludeComp")) && Num(Take("CompLimit")) is { } compression) Put(made, "LIMITCOMPRESSION", compression, "AUTOMESH");
                    taken.UnionWith(["TensLimit", "CompLimit"]);
                    break;
                case "Frame Auto Mesh Options":
                    if (Take("AutoMesh") is { } auto && !Yes(auto)) { Drop(made, "MESHATINTERSECTIONS", "MESHMINSEGMENTS", "MINMESHSEGMENTS"); Set(made, "AUTOMESH", "\"NO\""); taken.UnionWith(row.Keys); break; }
                    if (Take("AtIntJoints") == "No") Put(made, "MESHATJOINTS", "\"NO\"", "MESHATINTERSECTIONS", "MESHMINSEGMENTS");
                    if (Take("AtIntersect") == "No") Drop(made, "MESHATINTERSECTIONS");
                    if (Yes(Take("MinNumber")) && Num(Take("NumSegments")) is { } least) { Put(made, "MESHMINSEGMENTS", "\"YES\"", "MATERIALOVERWRITE"); Put(made, "MINMESHSEGMENTS", least, "MATERIALOVERWRITE"); }
                    if (Yes(Take("MaxLength")) && Num(Take("SegLength")) is { } longest) { Put(made, "MESHMAXSEGMENTLENGTH", "\"YES\"", "MATERIALOVERWRITE"); Put(made, "MAXMESHSEGMENTLENGTH", longest, "MATERIALOVERWRITE"); }
                    taken.UnionWith(["NumSegments", "SegLength"]);
                    break;
                case "Insertion Point":
                    foreach (var axis in (string[])["2", "3"]) if (Yes(Take("Mirror" + axis))) Put(made, "MIRROR" + axis, "\"Yes\"", "TRANSFORMSTIFF", "ANG", "MAXSTASPC", "MINNUMSTA");
                    var offsets = Offsets.Select(o => (o, Num(Take(o)))).Where(o => o.Item2 is not null and not "0").SelectMany(o => new[] { "OFFSET" + o.o, o.Item2! }).ToList();
                    // LOCAL stands without quotes, and only beside offsets: ETABS says nothing for the global system.
                    var system = Take("OffsetCSys");
                    if (offsets.Count > 0) Own(made, [.. offsets, .. system == "Local" ? new[] { "OFFSETSYS", "LOCAL" } : []]);
                    break;
                case "Releases and Partial Fixity":
                    Own(made, [.. Ends.Select(e => (e, Num(Take(e + "Spring")))).Where(e => e.Item2 is not null and not "0").SelectMany(e => new[] { "PARFIX" + e.e, e.Item2! })]);
                    break;
                case "Floor Cracking": if (Yes(Take("Consider"))) Own(made, ["CONSIDERFLOORCRACKING", "\"Yes\""]); break;
            }
            Left(left, table, row, taken, "frame " + a.Label, a.Story);
        }
        // Every frame of ETABS's text says its meshing; the Engine has no word for a frame of an .EDB that is not to be meshed (AS1a's B14).
        if (meshed && a.Section is not null && !made.Exists(l => l.Contains("AUTOMESH"))) Put(made, "AUTOMESH", "\"NO\"", "REBARRATIOUSER", "MATERIALOVERWRITE");
        return made;
    }

    /// <summary>A floor's or a wall's lines with the words of its rows; its edge releases are lines of their own (<see cref="EdgeReleases"/>).</summary>
    public static List<List<string>> Area(AreaAssign a, List<List<string>> lines, List<string>? left)
    {
        if (left is null) return lines;
        var made = lines.Select(l => l.ToList()).ToList();
        foreach (var (table, row) in Rows(a, "Area Assignments - "))
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string? Take(string field) { taken.Add(field); return row.GetValueOrDefault(field) is { Length: > 0 } v ? v : null; }
            switch (table)
            {
                case "Additional Mass": Put(made, "MASS", Num(Take("AddedMass")), "OBJMESHTYPE"); break;
                case "Material Overwrites": Put(made, "MATERIALOVERWRITE", Quoted(Take("Material")), "CARDINALPOINT"); break;
                case "Floor Cracking": if (Yes(Take("Consider"))) Put(made, "CONSIDERFLOORCRACKING", "\"Yes\"", null); break;
                case "Floor Auto Mesh Options" when row.GetValueOrDefault("MeshOption") == "Rigid Diaphragm and Mass Only": Take("MeshOption"); Set(made, "OBJMESHTYPE", "\"DIAPHRAGMONLY\""); break;
                case "Edge Releases": taken.UnionWith(row.Keys); break;
            }
            Left(left, table, row, taken, "area " + a.Label, a.Story);
        }
        return made;
    }

    /// <summary>The edge releases, one line each, after the areas' assignments: AREAEDGERELEASE "F10" "Story1" 4 MOMENT 44000, the
    /// spring at the end left out when the edge is let go altogether.</summary>
    public static IEnumerable<string> EdgeReleases(AreaAssign a)
    {
        foreach (var (table, row) in Rows(a, "Area Assignments - "))
            if (table == "Edge Releases" && row.GetValueOrDefault("EdgeNumber") is { Length: > 0 } edge)
                foreach (var (release, spring, word) in Edges)
                    if (Yes(row.GetValueOrDefault(release)))
                        yield return $"  AREAEDGERELEASE  {E2kText.Quote(a.Label)}  {E2kText.Quote(a.Story)}  {edge}  {word}{(Num(row.GetValueOrDefault(spring)) is { } k and not "0" ? "  " + k : "")}";
    }

    /// <summary>A joint's lines: the additional mass across. The masses the other ways have no word in any file we have.</summary>
    public static List<List<string>> Joint(PointAssign a, List<List<string>> lines, List<string>? left)
    {
        if (left is null) return lines;
        var made = lines.Select(l => l.ToList()).ToList();
        foreach (var (table, row) in Rows(a, "Joint Assignments - "))
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (table == "Additional Mass") { taken.Add("MassXY"); Put(made, "MASSUXUY", Num(row.GetValueOrDefault("MassXY")), null); }
            Left(left, table, row, taken, "joint " + a.Point, a.Story);
        }
        return made;
    }

    static IEnumerable<(string Table, Dictionary<string, string> Row)> Rows(Assign a, string group) =>
        (a.Tables ?? []).Where(t => t.Key.StartsWith(group, StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value.Select(r => (t.Key[group.Length..], r)));

    static void Left(List<string> left, string table, Dictionary<string, string> row, HashSet<string> taken, string what, string story)
    {
        var missing = row.Where(f => f.Value.Length > 0 && f.Value is not ("0" or "No") && !taken.Contains(f.Key)).Select(f => $"{f.Key} {f.Value}").ToList();
        if (missing.Count > 0) left.Add($"{what} at {story}: {table} ({string.Join(", ", missing)})");
    }

    static bool Yes(string? v) => v is not null && v.Equals("Yes", StringComparison.OrdinalIgnoreCase);
    static string? Quoted(string? v) => v is null or "None" ? null : E2kText.Quote(v);

    // The rows hold a value turned from the file's units (22000.000000000004): ten digits are what ETABS's text has.
    static string? Num(string? v) => !E2kText.TryNumber(v, out var d) || d == 0 && v is null ? null
        : E2kText.Number(d == 0 ? 0 : double.Parse(d.ToString("G10", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>A word put in the object's first line before the first of <paramref name="before"/> it has, or at its end; one that is there already stays.</summary>
    static void Put(List<List<string>> lines, string word, string? value, params string[]? before)
    {
        if (value is null || lines.Exists(l => l.Contains(word))) return;
        if (lines.Count == 0) lines.Add([]);
        var at = (before ?? []).Select(b => lines[0].IndexOf(b)).FirstOrDefault(i => i >= 0, lines[0].Count);
        lines[0].InsertRange(at, [word, value]);
    }

    static void Set(List<List<string>> lines, string word, string value)
    {
        foreach (var l in lines) if (l.IndexOf(word) is >= 0 and var at && at + 1 < l.Count) { l[at + 1] = value; return; }
        Put(lines, word, value, null);
    }

    static void Drop(List<List<string>> lines, params string[] words)
    {
        foreach (var l in lines) foreach (var w in words) if (l.IndexOf(w) is >= 0 and var at) l.RemoveRange(at, Math.Min(2, l.Count - at));
    }

    /// <summary>A line of its own, as ETABS writes the offsets, the partial fixity and a frame's floor cracking.</summary>
    static void Own(List<List<string>> lines, List<string> words)
    {
        if (words.Count < 2 || lines.Exists(l => l.Contains(words[0]))) return;
        if (lines.Count == 0) lines.Add([]);
        lines.Add(words);
    }

    /// <summary>A direct integration case by ETABS's own name, "Linear Direct Integration History" (S00003 and X0021, 2026-12-31); the
    /// Engine's own is without the word.</summary>
    public static List<string> CaseForText(List<string> line) => Renamed(line, "Direct History\"", "Direct Integration History\"");

    /// <summary>The same back, as ETABS's own .e2k is read.</summary>
    public static List<string> CaseFromText(List<string> line) => Renamed(line, "Direct Integration History\"", "Direct History\"");

    static List<string> Renamed(List<string> line, string from, string to)
    {
        var at = line.IndexOf("TYPE");
        if (at < 0 || at + 1 >= line.Count || !line[at + 1].EndsWith(from, StringComparison.OrdinalIgnoreCase)) return line;
        var made = line.ToList(); made[at + 1] = line[at + 1][..^from.Length] + to; return made;
    }

    /// <summary>A frame section's automatic rigid zone area, at the end of its first line (X0036, 2026-12-31).</summary>
    public static IReadOnlyList<string> RigidZone(FrameSection f, IReadOnlyList<string> line, List<string>? left) =>
        left is not null && line.Contains("SHAPE") && !line.Contains("AUTORIGIDZONEAREA") && f.Tables?.Values.Any(rows => rows.Exists(r => Yes(r.GetValueOrDefault("RigidZone")))) == true
            ? [.. line, "AUTORIGIDZONEAREA", "\"Yes\""] : line;

    /// <summary>The Chinese live load reduction: the form's "Chinese GB 50009-2012" is "Chinese GB 50009-2001" in ETABS's text (X0031, 2026-12-31).</summary>
    public static string Reduction(string line, bool read) => !line.TrimStart().StartsWith("RLLF ", StringComparison.Ordinal) ? line
        : read ? line.Replace("GB 50009-2001", "GB 50009-2012") : line.Replace("GB 50009-2012", "GB 50009-2001");

    /// <summary>Lines of definitions with what the forms keep beside them: a spring's nonlinear options.</summary>
    public static List<RawSection> Springs(StructuralModel model, List<RawSection> sections) => sections.Select(r =>
        (r.Heading == "LINE SPRING PROPERTIES" || r.Heading == "AREA SPRING PROPERTIES") && model.DefinitionTables is { } tables
            ? new RawSection { Heading = r.Heading, After = r.After, Lines = r.Lines.Select(l => Spring(tables, l)).ToList() } : r).ToList();

    static string Spring(Dictionary<string, List<Dictionary<string, string>>> tables, string line)
    {
        if (E2kText.Tokenize(line) is not { Count: >= 2 } t || t[0] is not ("LINESPRING" or "AREASPRING") || t.Contains("NONLINEAROPT2") || t.Contains("NONLINEAROPT3")) return line;
        var table = t[0] == "LINESPRING" ? "Spring Property Definitions - Line Springs" : "Spring Property Definitions - Area Springs";
        var row = tables.GetValueOrDefault(table)?.Find(r => r.GetValueOrDefault("Name") == E2kText.Unquote(t[1]));
        foreach (var way in (string[])["2", "3"])
            if (row?.GetValueOrDefault("NonlinOpt" + way) is { Length: > 0 } option && !option.StartsWith("None", StringComparison.OrdinalIgnoreCase) && !option.StartsWith("Linear", StringComparison.OrdinalIgnoreCase))
                line = line.TrimEnd() + $"  NONLINEAROPT{way}  {E2kText.Quote(option)}";
        return line;
    }
}
