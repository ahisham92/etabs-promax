using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using CsiProMax.Model;

namespace CsiProMax.CsiTables;

/// <summary>
/// A SAP2000 file opened in CSI ProMax goes back out with nothing lost (Ahmed 2026-11-27: "it should be nothing lost
/// whenever we get into etabs or out or sap or safe it should be exactly the same").
///
/// The Modeler holds a SAP2000 model in its own shape (stories, plan points), so what it writes of the model is not the
/// file it read: joints are numbered again, members get story names, and fields it has no place for are left out. So
/// when a file is opened, every table of it is kept as it was (<see cref="ModelSource.Original"/>), and so is what the
/// writer makes of the model just read (<see cref="ModelSource.Written"/>, the base). When the model is written again,
/// the writer's tables are set against the base, table by table and row by row:
/// - a table the same as the base is written as the original had it, every row and field, word for word;
/// - a table that changed is the original with only the change put in: a row taken away goes, a changed row keeps
///   the original's other fields with the writer's new values, a new row is added beside the rows of the same object.
/// The writer's names (joint "12", frame "B3_Story2") are put back to the file's own (joint "J17", frame "305") by
/// where the objects are, so a new member joins the original joints. A new object whose name the file already gives to
/// another one gets a name of its own.
/// </summary>
public static class SourceTables
{
    /// <summary>The tables whose rows are read one after the other: a tendon's points from its start to its end.</summary>
    private static readonly HashSet<string> InOrder = new(StringComparer.OrdinalIgnoreCase) { "TENDON LAYOUT DATA 02 - SEGMENTS" };

    /// <summary>The source to keep in the model: the file's text and what the writer made of the model read from it.</summary>
    /// <summary>The program's file as it was read.</summary>
    internal static string OriginalOf(ModelSource source) => Unpack(source.Original);

    public static ModelSource Capture(string program, string original, string written) =>
        new() { Program = program, Original = Pack(TablesOnly(original)), Written = Pack(written) };

    /// <summary>
    /// The kept file without its objects, for a new model started from it (2026-12-23). The writer's base never had the joints of
    /// cables, tendons, solids and links or of nothing at all, nor a frame's rows that only say the defaults, so taking the objects out of the model
    /// left those rows in what is written: the joints of X9a's cable stayed in the new model, which the Modeler does not show.
    /// The writer's base goes the same way: a small file's own frames 1 to 11 stayed beside the template's, in the way of its frames
    /// 1 to 11, and those had no section (S8truss3d, S9beam).
    /// </summary>
    public static void WithoutObjects(ModelSource source)
    {
        source.Original = Pack(WithoutObjects(Unpack(source.Original)));
        source.Written = Pack(WithoutObjects(Unpack(source.Written)));
    }

    /// <summary>Whether a table's rows are objects' own, by its first column: an area's section or design procedure names a definition and is the area's
    /// all the same. SAP2000's own new model from an existing file has none of them (13-new, 2026-12-31).</summary>
    internal static bool IsAssignment(string table, string first) => first.ToUpperInvariant() is "FRAME" or "AREA" or "JOINT" or "SOLID" or "CABLE" or "TENDON" or "LINK"
        && !table.Contains("PROPERTY DEFINITIONS", StringComparison.OrdinalIgnoreCase);

    static string WithoutObjects(string file)
    {
        var tables = Read(file);
        HashSet<string> Named(string table, string field) => RowsOf(tables, table).Select(r => r.Get(field) ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var (frames, areas) = (Named("CONNECTIVITY - FRAME", "Frame"), Named("CONNECTIVITY - AREA", "Area"));
        var joints = Named("JOINT COORDINATES", "Joint");
        string[] definitions = ["SectionName", "Section", "Case", "Name", "Material", "MassSource"];
        bool Of(Table t, Row r) =>
            t.Name.StartsWith("CONNECTIVITY - ", StringComparison.OrdinalIgnoreCase) ? true
            : t.Name.Equals("GROUPS 2 - ASSIGNMENTS", StringComparison.OrdinalIgnoreCase) ? true
            : IsAssignment(t.Name, r.Pairs.Count > 0 ? r.Pairs[0].Key : "") || !definitions.Any(d => r.Get(d) is not null) && (r.Get("Joint") is { } j && joints.Contains(j) || r.Get("Frame") is { } f && frames.Contains(f) || r.Get("Area") is { } a && areas.Contains(a));
        var text = new StringBuilder();
        foreach (var t in tables)
        {
            t.Rows.RemoveAll(r => Of(t, r));
            // A case that watched a joint or loaded a lane keeps its row without it, and the lanes' own factors go (13-new, 2026-12-31).
            if (t.Name.Equals("CASE - MOVING LOAD 3 - MULTILANE FACTORS", StringComparison.OrdinalIgnoreCase)) continue;
            if (t.Name.StartsWith("CASE - ", StringComparison.OrdinalIgnoreCase))
                foreach (var r in t.Rows.Where(r => r.Pairs.Exists(p => p.Key.Equals("Lane", StringComparison.OrdinalIgnoreCase) || p.Key.Equals("MonitorJt", StringComparison.OrdinalIgnoreCase))))
                    (r.Pairs, r.Raw) = ([.. r.Pairs.Where(p => !p.Key.Equals("Lane", StringComparison.OrdinalIgnoreCase) && !p.Key.Equals("MonitorJt", StringComparison.OrdinalIgnoreCase))], null);
            if (t.Rows.Count == 0) continue;
            text.Append(t.Heading).Append("\r\n");
            foreach (var r in t.Rows) text.Append(r.Raw ?? Line(r.Pairs)).Append("\r\n");
            text.Append("\r\n");
        }
        return text.Append("END TABLE DATA\r\n").ToString();
    }

    /// <summary>
    /// The file to write: the original tables with the changes from the base to <paramref name="written"/> put in.
    /// The first line (what wrote the file) is <paramref name="written"/>'s.
    /// </summary>
    /// <param name="asFiled">Tables written as the file had them (kept tables): their names are the file's already.</param>
    /// <param name="diaphragms">The floors' diaphragms the model has now (SAP2000), by the file's names; null: not looked at.</param>
    /// <param name="numbers">Filled with the number each newly drawn frame and area has in the file, by "frame|" or "area|" and the writer's name.</param>
    public static string Merge(ModelSource source, string written, IReadOnlyCollection<string>? asFiled = null, IReadOnlySet<string>? diaphragms = null, IDictionary<string, string>? numbers = null)
    {
        var filed = new HashSet<string>(asFiled ?? [], StringComparer.OrdinalIgnoreCase);
        var original = Read(Unpack(source.Original));
        WholeAreas(original);
        var baseTables = Read(Unpack(source.Written));
        var now = Read(written);
        if (diaphragms is not null) DropDiaphragms(original, baseTables, now, diaphragms);
        LeaveGoneSystems(original, baseTables, now);

        // Names: the writer's to the file's, by where the objects are; then the writer's own names nothing maps
        // (new objects) that the file gives to another object, made unique.
        // (Each set by where its objects are: the writer numbers joints afresh, so its "12" before and after a change
        // need not be the same joint.)
        var names = new NewNames(original);
        // SAP2000 counts cables and tendons with the frames: its own file with frames 1 to 3 has cable 4. // SAP2000 itself
        foreach (var t in original.Concat(now).Where(t => t.Name.ToUpperInvariant() is "CONNECTIVITY - CABLE" or "CONNECTIVITY - TENDON"))
            foreach (var r in t.Rows) if ((r.Get("Cable") ?? r.Get("Tendon")) is { Length: > 0 } other) names.Taken(Kind.Frame, other);
        var baseMap = Names(original, baseTables, names);
        var moved = MovedJoints(baseTables, baseMap);
        Translate(baseTables, baseMap, filed);
        // The file's joints that a table written as the file had it still names (a cable's, tendon's, solid's or link's own
        // connectivity): such a joint is that object's, even when no frame or area the writer writes ends there any more.
        // It is not a free joint for a new one to take, and it is not deleted (extrude_areas_to_solids with delete_source on
        // P01: the area's corner 138 was moved up to the new solid's joint D1 above it, and the solid, kept as filed, still
        // named D1: "The model has no joint D1", SAP2000 every-command test 2026-12-14).
        var pinned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in now.Where(t => filed.Contains(t.Name)))
            foreach (var r in t.Rows)
                foreach (var (k, v) in r.Pairs)
                    if (v.Length > 0 && KindOf(t.Name, k, r) == Kind.Joint) pinned.Add(v);
        var nowMap = Names(original, now, names, moved, pinned);
        Translate(now, nowMap, filed);
        NumberedInKept(now, nowMap, names, filed);
        if (numbers is not null)
            foreach (var kind in new[] { Kind.Frame, Kind.Area })
                foreach (var (was, number) in nowMap[kind].Where(x => names.IsNew(kind, x.Value))) numbers[(kind == Kind.Frame ? "frame|" : "area|") + was] = number;
        if (pinned.Count > 0 && RowsOf(baseTables, "JOINT COORDINATES") is { Count: > 0 } baseJoints)
        {
            var nowJoints = now.Find(t => t.Name.Equals("JOINT COORDINATES", StringComparison.OrdinalIgnoreCase));
            var have = (nowJoints?.Rows ?? []).Select(r => r.Get("Joint") ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
            var keep = baseJoints.Where(r => r.Get("Joint") is { } j && pinned.Contains(j) && !have.Contains(j)).ToList();
            if (keep.Count > 0)
            {
                if (nowJoints is null) now.Add(nowJoints = new Table("JOINT COORDINATES", "", []));
                nowJoints.Rows.AddRange(keep);
            }
        }

        var o = original.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        var b = baseTables.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        var n = now.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        var output = new List<Table>();
        foreach (var t in original)
        {
            b.TryGetValue(t.Name, out var tb);
            n.TryGetValue(t.Name, out var tn);
            // Rows that count by their order: a kept table has all the file's fields, so it is written as the model has it now. Put in
            // row by row, a tendon's end stood in the middle of its new shape when the old one shared a point with it (2026-12-23).
            if (InOrder.Contains(t.Name) && filed.Contains(t.Name) && tn is not null)
            {
                output.Add(t.Rows.Select(Sig).SequenceEqual(tn.Rows.Select(Sig)) ? t : t with { Rows = tn.Rows });
                continue;
            }
            if (SameRows(tb, tn)) { output.Add(t); continue; }
            var merged = MergeTable(t, tb, tn);
            // A material no longer temperature dependent has one row without a Temp, not the file's rows at its temperatures.
            if (t.Name.StartsWith("MATERIAL PROPERTIES 0", StringComparison.OrdinalIgnoreCase) && merged.Rows.Exists(r => r.Get("Temp") is not null) && n.TryGetValue("MATERIAL PROPERTIES 01 - GENERAL", out var materials))
            {
                var plain = materials.Rows.Where(r => r.Get("TempDepend") == "No").Select(r => r.Get("Material")).ToHashSet();
                var seen = merged.Rows.Where(r => r.Get("Temp") is null).Select(r => r.Get("Material")).ToHashSet();
                merged.Rows.RemoveAll(r => r.Get("Temp") is not null && plain.Contains(r.Get("Material")) && (t.Name.Contains(" 01T ", StringComparison.Ordinal) || !seen.Add(r.Get("Material"))));
                for (var i = 0; i < merged.Rows.Count; i++)
                    if (merged.Rows[i].Get("Temp") is not null && plain.Contains(merged.Rows[i].Get("Material"))) merged.Rows[i] = new Row([.. merged.Rows[i].Pairs.Where(x => x.Key != "Temp")], null);
            }
            if (merged.Rows.Count > 0) output.Add(merged);
        }
        // Tables the file did not have: what the writer adds since the base, after the table it writes before them.
        Table? before = null;
        foreach (var t in now)
        {
            if (o.ContainsKey(t.Name)) { before = output.Find(x => x.Name.Equals(t.Name, StringComparison.OrdinalIgnoreCase)) ?? before; continue; }
            b.TryGetValue(t.Name, out var tb);
            if (SameRows(tb, t)) continue;
            var merged = MergeTable(new Table(t.Name, "", []), tb, t);
            if (merged.Rows.Count == 0) continue;
            var at = before is null ? 0 : output.IndexOf(before) + 1;
            output.Insert(at, merged);
            before = merged;
        }

        var text = new StringBuilder(written.Length + 1024);
        var first = written.Replace("\r", "", StringComparison.Ordinal).Split('\n').FirstOrDefault(l => l.Trim().Length > 0 && !l.StartsWith("TABLE:", StringComparison.OrdinalIgnoreCase)) ?? "";
        text.Append(first).Append("\r\n\r\n");
        foreach (var t in output)
        {
            text.Append(t.Heading.Length > 0 ? t.Heading : $"TABLE:  \"{t.Name.ToUpperInvariant()}\"").Append("\r\n");
            foreach (var r in t.Rows) text.Append(r.Raw ?? Line(r.Pairs)).Append("\r\n");
            text.Append("\r\n");
        }
        return text.Append("END TABLE DATA\r\n").ToString();
    }

    /// <summary>A diaphragm of the file with joints that the model no longer has as its floors' one (changed in Define >
    /// Joint Constraints into a constraint of its own, or deleted) loses the file's rows. The writer names a floor's
    /// diaphragm by its story too (D1_Z1), so its rows never paired with the file's D1 and the old axis stayed (C1f,
    /// 2026-12-23). One with no joints, which the model does not hold, goes when a constraint of its name is defined now
    /// (made semi-rigid, Q4b). One the Engine held under no name when it read the file stays: a joint in two diaphragms is in one of them in the Engine, and
    /// with the floors cut the other one's rows were lost (line 907 of the 0.5.3 test, 2027-01-02).</summary>
    private static void DropDiaphragms(List<Table> original, List<Table> baseTables, List<Table> now, IReadOnlySet<string> have)
    {
        const string table = "CONSTRAINT DEFINITIONS - DIAPHRAGM";
        var joints = RowsOf(original, "JOINT CONSTRAINT ASSIGNMENTS");
        var own = RowsOf(baseTables, table).Select(r => r.Get("Name")).ToHashSet();
        var defined = RowsOf(now, table).Select(r => r.Get("Name")).ToHashSet();
        var gone = RowsOf(original, table).Select(r => r.Get("Name")).Where(n => n is not null && !have.Contains(n) && !own.Contains(n) && (joints.Exists(j => j.Get("Constraint") == n) && own.Any(o => o!.StartsWith(n + "_", StringComparison.Ordinal)) || defined.Contains(n))).ToHashSet();
        if (gone.Count == 0) return;
        RowsOf(original, table).RemoveAll(r => gone.Contains(r.Get("Name")));
        joints.RemoveAll(r => gone.Contains(r.Get("Constraint")));
    }

    /// <summary>A joint the file gives in a coordinate system the model no longer has is given in GLOBAL, at the same place: SAP2000's own delete
    /// leaves it there (SdbEdits.DeleteCoordinateSystem), and a row naming a system that is gone reaches no file (C2b's CSYS1 with J-CS1, 2026-12-23).</summary>
    private static void LeaveGoneSystems(List<Table> original, List<Table> baseTables, List<Table> now)
    {
        const string table = "COORDINATE SYSTEMS";
        var have = RowsOf(now, table).Select(r => r.Get("Name")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var gone = RowsOf(baseTables, table).Select(r => r.Get("Name")).Where(n => n is not null && !have.Contains(n)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (gone.Count == 0) return;
        static Dictionary<string, string> Fields(Row r) => r.Pairs.GroupBy(p => p.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last().Value, StringComparer.OrdinalIgnoreCase);
        var systems = RowsOf(original, table).Select(Fields).ToList();
        var joints = RowsOf(original, "JOINT COORDINATES");
        for (var i = 0; i < joints.Count; i++)
        {
            if (!gone.Contains(joints[i].Get("CoordSys")) || S2k.SapJointSystem.ToGlobal(Fields(joints[i]), systems) is not var (x, y, z)) continue;
            var (a, b, c) = (E2k.E2kText.Number(x), E2k.E2kText.Number(y), E2k.E2kText.Number(z));
            joints[i] = new Row([("Joint", joints[i].Get("Joint")!), ("CoordSys", "GLOBAL"), ("CoordType", "Cartesian"), ("XorR", a), ("Y", b), ("Z", c),
                .. joints[i].Pairs.Where(p => p.Key.ToUpperInvariant() is not ("JOINT" or "COORDSYS" or "COORDTYPE" or "XORR" or "X" or "Y" or "T" or "Z" or "GLOBALX" or "GLOBALY" or "GLOBALZ")),
                .. joints[i].Get("GlobalX") is null ? Array.Empty<(string, string)>() : [("GlobalX", a), ("GlobalY", b), ("GlobalZ", c)]], null);
        }
    }

    /// <summary>SAP2000 writes an area of more than four joints as rows of four, the later ones with only its name: here one
    /// row of all its joints, still with the file's own lines, so a delete or change takes them all (SF1, 2026-12-23).</summary>
    private static void WholeAreas(List<Table> tables)
    {
        var rows = RowsOf(tables, "CONNECTIVITY - AREA");
        foreach (var parts in rows.GroupBy(r => r.Get("Area") ?? "", StringComparer.Ordinal).Where(g => g.Key.Length > 0 && g.Count() > 1).Select(g => g.ToList()).ToList())
        {
            var joints = parts.SelectMany(r => r.Pairs.Where(p => JointField.IsMatch(p.Key)).Select(p => p.Value)).ToList();
            var pairs = parts[0].Pairs.Where(p => !JointField.IsMatch(p.Key) && !p.Key.Equals("NumJoints", StringComparison.OrdinalIgnoreCase)).ToList();
            pairs.InsertRange(1, joints.Select((j, k) => ("Joint" + (k + 1).ToString(CultureInfo.InvariantCulture), j)).Prepend(("NumJoints", joints.Count.ToString(CultureInfo.InvariantCulture))));
            rows[rows.IndexOf(parts[0])] = new Row(pairs, parts.TrueForAll(r => r.Raw is not null) ? string.Join("\r\n", parts.Select(r => r.Raw)) : null);
            rows.RemoveAll(r => parts.Skip(1).Contains(r));
        }
    }

    // ---- tables as read, rows in order with their own lines --------------------------------------------------------

    private sealed class Row(List<(string Key, string Value)> pairs, string? raw)
    {
        public List<(string Key, string Value)> Pairs { get; set; } = pairs;
        /// <summary>The row's line(s) as the file had them; null once the row is changed or new.</summary>
        public string? Raw { get; set; } = raw;
        public string? Get(string key) { foreach (var p in Pairs) if (p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) return p.Value; return null; }
    }

    private sealed record Table(string Name, string Heading, List<Row> Rows);

    /// <summary>The text up to END TABLE DATA (what a program reads).</summary>
    private static string TablesOnly(string text)
    {
        var end = Regex.Match(text, @"^\s*END TABLE DATA", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        return end.Success ? text[..(end.Index + end.Length)] : text;
    }

    private static List<Table> Read(string text)
    {
        var tables = new List<Table>();
        var byName = new Dictionary<string, Table>(StringComparer.OrdinalIgnoreCase);
        Table? current = null;
        var pending = new StringBuilder();
        var raw = new StringBuilder();
        foreach (var lineRaw in text.Replace("\r", "", StringComparison.Ordinal).Split('\n'))
        {
            var trimmedEnd = lineRaw.TrimEnd();
            if (trimmedEnd.EndsWith(" _", StringComparison.Ordinal))
            {
                pending.Append(trimmedEnd[..^2]).Append(' ');
                raw.Append(lineRaw).Append("\r\n");
                continue;
            }
            raw.Append(lineRaw);
            var line = pending.Append(trimmedEnd).ToString().Trim();
            var rawText = raw.ToString();
            pending.Clear(); raw.Clear();
            if (line.Length == 0 || line.StartsWith('$')) continue;
            if (line.StartsWith("TABLE:", StringComparison.OrdinalIgnoreCase))
            {
                var name = line[6..].Trim().Trim('"');
                if (!byName.TryGetValue(name, out current)) { byName[name] = current = new Table(name, rawText, []); tables.Add(current); }
                continue;
            }
            if (line.StartsWith("END TABLE DATA", StringComparison.OrdinalIgnoreCase)) break;
            if (current is null) continue;
            var pairs = CsiTableText.Pairs(line).Select(kv => (kv.Key, kv.Value)).ToList();
            if (pairs.Count > 0) current.Rows.Add(new Row(pairs, rawText));
        }
        return tables;
    }

    private static string Line(List<(string Key, string Value)> pairs) =>
        "   " + string.Join("   ", pairs.Select(p => CsiTableText.Key(p.Key) + "=" + CsiTableText.Value(p.Value)));

    // ---- comparing rows ------------------------------------------------------------------------------------------

    /// <summary>A value as compared: numbers to 9 significant digits (a unit conversion there and back is the same
    /// number), text as it is.</summary>
    private static string Canon(string v)
    {
        if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
            return Math.Abs(d) < 1e-9 ? "0" : d.ToString("G9", CultureInfo.InvariantCulture);
        return v.Trim();
    }

    private static string Sig(Row r) =>
        string.Join("\u0001", r.Pairs.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase).Select(p => p.Key.ToUpperInvariant() + "=" + Canon(p.Value)));

    private static bool SameRows(Table? a, Table? b)
    {
        var ra = a?.Rows ?? []; var rb = b?.Rows ?? [];
        if (ra.Count != rb.Count) return false;
        // The same rows in the same order, as most tables of a save are, need no sorting and rounding.
        if (ra.Zip(rb).All(p => p.First.Pairs.SequenceEqual(p.Second.Pairs))) return true;
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var r in ra) { var s = Sig(r); counts[s] = counts.GetValueOrDefault(s) + 1; }
        foreach (var r in rb)
        {
            var s = Sig(r);
            if (!counts.TryGetValue(s, out var c) || c == 0) return false;
            counts[s] = c - 1;
        }
        return true;
    }

    private static bool Agrees(Row w, Row o)
    {
        foreach (var (k, v) in w.Pairs)
            if (o.Get(k) is { } ov && Canon(ov) != Canon(v)) return false;
        return true;
    }

    /// <summary>The original table with the change from the base table to the new one put in.</summary>
    private static Table MergeTable(Table original, Table? baseTable, Table? now)
    {
        var rows = original.Rows.Select(r => new Row(r.Pairs, r.Raw)).ToList();
        var removed = new List<Row>();
        var pool = new Dictionary<string, Queue<Row>>(StringComparer.Ordinal);
        foreach (var r in baseTable?.Rows ?? [])
        {
            var s = Sig(r);
            if (!pool.TryGetValue(s, out var q)) pool[s] = q = new Queue<Row>();
            q.Enqueue(r);
        }
        var added = new List<Row>();
        foreach (var r in now?.Rows ?? [])
            if (pool.TryGetValue(Sig(r), out var q) && q.Count > 0) q.Dequeue();
            else added.Add(r);
        foreach (var q in pool.Values) removed.AddRange(q);
        // The base's rows in their order (a removed row is paired with a new row of the same object, in order).
        var order = new Dictionary<Row, int>(ReferenceEqualityComparer.Instance);
        foreach (var (r, i) in (baseTable?.Rows ?? []).Select((r, i) => (r, i))) order[r] = i;
        removed.Sort((x, y) => order[x].CompareTo(order[y]));

        static string Lead(Row r) => r.Pairs.Count == 0 ? "" : r.Pairs[0].Key.ToUpperInvariant() + "=" + r.Pairs[0].Value;
        var waiting = new Dictionary<string, Queue<Row>>(StringComparer.Ordinal);
        foreach (var r in removed) { if (!waiting.TryGetValue(Lead(r), out var q)) waiting[Lead(r)] = q = new Queue<Row>(); q.Enqueue(r); }
        var changes = new List<(Row? Old, Row? New)>();
        foreach (var a in added)
            changes.Add(waiting.TryGetValue(Lead(a), out var q) && q.Count > 0 ? (q.Dequeue(), a) : (null, a));
        foreach (var q in waiting.Values) while (q.Count > 0) changes.Add((q.Dequeue(), null));

        // Finding the original row a base row stands for: the rows with the same first value, then every field the
        // two share agreeing (or the only such row, when the base has only one too).
        var index = new Dictionary<string, Dictionary<string, List<int>>>(StringComparer.OrdinalIgnoreCase);
        List<int> With(string key, string value)
        {
            if (!index.TryGetValue(key, out var found))
            {
                var made = new Dictionary<string, List<int>>(StringComparer.Ordinal);
                for (var i = 0; i < rows!.Count; i++)
                    if (rows[i].Get(key) is { } v) { if (!made.TryGetValue(v, out var l)) made[v] = l = []; l.Add(i); }
                index[key] = found = made;
            }
            return found.TryGetValue(value, out var list) ? list : [];
        }
        var baseLeads = (baseTable?.Rows ?? []).GroupBy(Lead).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var gone = new HashSet<int>();
        int Find(Row w)
        {
            if (w.Pairs.Count == 0) return -1;
            var candidates = With(w.Pairs[0].Key, w.Pairs[0].Value).Where(i => !gone.Contains(i)).ToList();
            foreach (var i in candidates) if (Agrees(w, rows[i])) return i;
            return candidates.Count == 1 && baseLeads.GetValueOrDefault(Lead(w)) == 1 ? candidates[0] : -1;
        }

        var after = new Dictionary<int, List<Row>>();
        void Insert(Row a)
        {
            var at = a.Pairs.Count == 0 ? [] : With(a.Pairs[0].Key, a.Pairs[0].Value);
            var where = at.Count > 0 ? at[^1] : rows.Count - 1;
            if (!after.TryGetValue(where, out var l)) after[where] = l = [];
            l.Add(new Row([.. a.Pairs], null));
        }
        foreach (var (old, @new) in changes)
        {
            var i = old is null ? -1 : Find(old);
            if (old is not null && i < 0)
            {
                // The base row has no row of the original (the writer made it): a changed one is added as new.
                if (@new is not null) Insert(@new);
                continue;
            }
            if (@new is null) { gone.Add(i); continue; }
            if (i < 0) { Insert(@new); continue; }
            // Changed: the original row with the fields the writer changed; a field the writer no longer writes is taken out.
            var pairs = rows[i].Pairs.ToList();
            foreach (var (k, _) in old!.Pairs)
                if (@new.Get(k) is null) pairs.RemoveAll(p => p.Key.Equals(k, StringComparison.OrdinalIgnoreCase));
            // A section given another shape: a size of the new shape that equals one the writer gave the old shape, and the file had no field for, is a
            // value of the section too. A pipe made a tube lost its flange thickness (one-file test, 2027-01-02).
            var reshaped = original.Name.Equals("FRAME SECTION PROPERTIES 01 - GENERAL", StringComparison.OrdinalIgnoreCase) && old.Get("Shape") != @new.Get("Shape");
            foreach (var (k, v) in @new.Pairs)
            {
                // Only what the change touched: a field the writer gives as it gave it before stays as the original has it.
                if (old.Get(k) is { } was && Canon(was) == Canon(v) && !(reshaped && rows[i].Get(k) is null)) continue;
                // The .sdb's joint has no GlobalX, Y and Z beside its own X, Y and Z: with only the moved ones of them added, its place could
                // not be read and no end, corner or foot moved to a new place could be saved (edit sweep, 2027-01-01).
                if (k.StartsWith("Global", StringComparison.OrdinalIgnoreCase) && original.Name.Equals("JOINT COORDINATES", StringComparison.OrdinalIgnoreCase) && rows[i].Get("GlobalX") is null) continue;
                var at = pairs.FindIndex(p => p.Key.Equals(k, StringComparison.OrdinalIgnoreCase));
                if (at >= 0) { if (Canon(pairs[at].Value) != Canon(v)) pairs[at] = (pairs[at].Key, v); }
                else pairs.Add((k, v));
            }
            if (!pairs.SequenceEqual(rows[i].Pairs)) rows[i] = new Row(pairs, null);
        }

        var result = new List<Row>();
        if (after.TryGetValue(-1, out var first)) result.AddRange(first);
        for (var i = 0; i < rows.Count; i++)
        {
            if (!gone.Contains(i)) result.Add(rows[i]);
            if (after.TryGetValue(i, out var l)) result.AddRange(l);
        }
        return original with { Rows = result };
    }

    // ---- names ----------------------------------------------------------------------------------------------------

    private enum Kind { Joint, Frame, Area, Link }

    private static readonly Regex JointField = new(@"^Joint([IJK]|\d+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>What kind of object a field names, in the tables of objects (a section's "Area" is a number, not a name).</summary>
    private static Kind? KindOf(string table, string field, Row row)
    {
        var t = table.ToUpperInvariant();
        // A generalized displacement's joint is one of the file's as well: under the Engine's own number the row went to another joint when a frame
        // before it was deleted (2027-01-02).
        if (field.Equals("Joint", StringComparison.OrdinalIgnoreCase) && t.StartsWith("GENERALIZED DISPLACEMENT DEFINITIONS", StringComparison.Ordinal)) return Kind.Joint;
        // "Frame Hinge Assigns 02 - User Defined Properties" is the frames' own table: taken for a list of properties, it kept the Engine's
        // B3_Story0 beside the file's B3, and no hinge changed in a file was ever written (C2g, form check 2026-12-23).
        if (!t.StartsWith("FRAME HINGE ASSIGNS", StringComparison.Ordinal)
            && (t.Contains("PROPERTIES", StringComparison.Ordinal) || t.Contains("DEFINITIONS", StringComparison.Ordinal))) return null;
        if (field.Equals("ObjectLabel", StringComparison.OrdinalIgnoreCase) && t.StartsWith("GROUPS", StringComparison.Ordinal))
            return (row.Get("ObjectType") ?? "").ToUpperInvariant() switch { "JOINT" => Kind.Joint, "FRAME" => Kind.Frame, "AREA" => Kind.Area, "LINK" => Kind.Link, _ => null };
        if (JointField.IsMatch(field) && (t.StartsWith("JOINT", StringComparison.Ordinal) || t.StartsWith("CONNECTIVITY", StringComparison.Ordinal) || t.StartsWith("CONSTRAINT", StringComparison.Ordinal))) return Kind.Joint;
        // A lane names its frames too (kind J, 2026-12-06: the Engine's 39_Story2 is the file's frame 97).
        // A design's overwrites name the frame too: the Engine's 5_Story1 was no frame of the file, so what was set on it was left out of the save without a word (2026-12-31).
        if (field.Equals("Frame", StringComparison.OrdinalIgnoreCase) && (t.StartsWith("FRAME", StringComparison.Ordinal) || t.StartsWith("OVERWRITES - ", StringComparison.Ordinal) || t == "CONNECTIVITY - FRAME" || t == "LANE DEFINITION DATA")) return Kind.Frame;
        if (field.Equals("Area", StringComparison.OrdinalIgnoreCase) && (t.StartsWith("AREA", StringComparison.Ordinal) || t.StartsWith("OVERWRITES - ", StringComparison.Ordinal) || t == "CONNECTIVITY - AREA")) return Kind.Area;
        if (field.Equals("Link", StringComparison.OrdinalIgnoreCase) && (t.StartsWith("LINK", StringComparison.Ordinal) || t == "CONNECTIVITY - LINK")) return Kind.Link;
        return null;
    }

    private static readonly (Kind Kind, string Table, string Field)[] Defining =
    [
        (Kind.Joint, "JOINT COORDINATES", "Joint"), (Kind.Frame, "CONNECTIVITY - FRAME", "Frame"),
        (Kind.Area, "CONNECTIVITY - AREA", "Area"), (Kind.Link, "CONNECTIVITY - LINK", "Link"),
    ];

    private static IEnumerable<string> Defined(List<Table> tables, Kind kind)
    {
        var d = Defining.First(x => x.Kind == kind);
        return tables.Find(t => t.Name.Equals(d.Table, StringComparison.OrdinalIgnoreCase))?.Rows.Select(r => r.Get(d.Field) ?? "").Where(v => v.Length > 0) ?? [];
    }

    private static List<Row> RowsOf(List<Table> tables, string name) => tables.Find(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Rows ?? [];

    /// <summary>Names for objects the file does not have, shared by the base and the new tables: the same object (by
    /// where it is) gets the same name in both, and never a name the file gives another object.</summary>
    private sealed class NewNames(List<Table> original)
    {
        private readonly Dictionary<(Kind, string), string> _given = [];
        private readonly Dictionary<Kind, HashSet<string>> _used = Enum.GetValues<Kind>().ToDictionary(k => k, k => new HashSet<string>(Defined(original, k), StringComparer.OrdinalIgnoreCase));

        private readonly Dictionary<Kind, int> _next = [];
        private readonly HashSet<(Kind, string)> _new = [];

        /// <summary>Whether the name was given here, to an object the file does not have.</summary>
        public bool IsNew(Kind kind, string name) => _new.Contains((kind, name));

        /// <summary>A name no new object of this kind gets.</summary>
        public void Taken(Kind kind, string name) => _used[kind].Add(name);

        /// <summary>Whether the file has an object of this name.</summary>
        public bool InFile(Kind kind, string name) => _file[kind].Contains(name);

        private readonly Dictionary<Kind, HashSet<string>> _file = Enum.GetValues<Kind>().ToDictionary(k => k, k => new HashSet<string>(Defined(original, k), StringComparer.OrdinalIgnoreCase));

        public string For(Kind kind, string where, string wanted)
        {
            if (_given.TryGetValue((kind, where), out var had)) return had;
            var used = _used[kind];
            // A frame or an area drawn in the Engine: the lowest free number of its kind, each kind counted for itself, as SAP2000 names it (139 for a new frame of the
            // pile model, whose frames run to 2878). It was B1_Story1, the Engine's label and level, until Ahmed's word of 2027-01-02. // SAP2000 itself
            if (kind is Kind.Frame or Kind.Area)
            {
                var n = _next.GetValueOrDefault(kind, 1);
                while (!used.Add(n.ToString(CultureInfo.InvariantCulture))) n++;
                _next[kind] = n + 1;
                var given = n.ToString(CultureInfo.InvariantCulture);
                _new.Add((kind, given));
                return _given[(kind, where)] = given;
            }
            var name = wanted;
            // A number the file gave another object: the lowest free one, as SAP2000 numbers what is drawn there, not "4~1" (F128, 2027-01-02). // SAP2000 itself
            var number = wanted.Length > 0 && wanted.All(char.IsAsciiDigit);
            for (var i = 1; used.Contains(name); i++) name = (number ? "" : wanted + "~") + i.ToString(CultureInfo.InvariantCulture);
            used.Add(name);
            return _given[(kind, where)] = name;
        }
    }

    private const double NearTol = 1e-5;

    private static (long, long, long) Cell((double X, double Y, double Z) p) =>
        ((long)Math.Floor(p.X / NearTol), (long)Math.Floor(p.Y / NearTol), (long)Math.Floor(p.Z / NearTol));

    /// <summary>A joint given by radius and angle, in X and Y: each was taken for another joint than the Engine's (CSI's tank in 25.13, 2027-01-02).</summary>
    private static (string, string, string)? Turned(Row r) =>
        "Cylindrical".Equals(r.Get("CoordType"), StringComparison.OrdinalIgnoreCase) && (r.Get("CoordSys") ?? "GLOBAL").Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)
        && double.TryParse(r.Get("XorR"), NumberStyles.Float, CultureInfo.InvariantCulture, out var radius) && double.TryParse(r.Get("T"), NumberStyles.Float, CultureInfo.InvariantCulture, out var angle) && r.Get("Z") is { } z
            ? ((radius * Math.Cos(angle * Math.PI / 180)).ToString("R", CultureInfo.InvariantCulture), (radius * Math.Sin(angle * Math.PI / 180)).ToString("R", CultureInfo.InvariantCulture), z) : null;

    /// <summary>A joint row's global place as numbers (as <see cref="At"/> reads it), or null.</summary>
    private static (double X, double Y, double Z)? Xyz(Row r)
    {
        string? x = r.Get("GlobalX"), y = r.Get("GlobalY"), z = r.Get("GlobalZ");
        if (x is null && (r.Get("CoordType") ?? "Cartesian").Equals("Cartesian", StringComparison.OrdinalIgnoreCase) && (r.Get("CoordSys") ?? "GLOBAL").Equals("GLOBAL", StringComparison.OrdinalIgnoreCase))
            (x, y, z) = (r.Get("XorR"), r.Get("Y"), r.Get("Z"));
        else if (x is null && Turned(r) is { } turned) (x, y, z) = turned;
        static double? D(string? v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
        return D(x) is { } a && D(y) is { } b && D(z) is { } c ? (a, b, c) : null;
    }

    private static string? At(Row r)
    {
        string? x = r.Get("GlobalX"), y = r.Get("GlobalY"), z = r.Get("GlobalZ");
        if (x is null && (r.Get("CoordType") ?? "Cartesian").Equals("Cartesian", StringComparison.OrdinalIgnoreCase) && (r.Get("CoordSys") ?? "GLOBAL").Equals("GLOBAL", StringComparison.OrdinalIgnoreCase))
            (x, y, z) = (r.Get("XorR"), r.Get("Y"), r.Get("Z"));
        else if (x is null && Turned(r) is { } turned) (x, y, z) = turned;
        if (x is null || y is null || z is null) return null;
        static string R(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? Math.Round(d, 5).ToString("R", CultureInfo.InvariantCulture) : v;
        return R(x) + "|" + R(y) + "|" + R(z);
    }

    /// <summary>One written set's names to the file's: joints by where they are, frames and links by their joints,
    /// areas by their corners; an object the file does not have gets a name of its own.</summary>
    /// <summary>The file's joint at each end and corner of the base's frames and areas, by the writer's name of the object
    /// and the end: a joint the Engine moved (Define Stories changes a story's height, so every joint on it goes up) is
    /// still that joint, as SAP2000's Edit > Move keeps a joint's name. Without it every object there was deleted and
    /// drawn again under new names (S00 define_stories, SAP2000 button test qc-1715, 2026-12-06).</summary>
    private static Dictionary<(string Object, string End), string> MovedJoints(List<Table> written, Dictionary<Kind, Dictionary<string, string>> map)
    {
        var ends = new Dictionary<(string, string), string>();
        foreach (var (table, field) in new[] { ("CONNECTIVITY - FRAME", "Frame"), ("CONNECTIVITY - AREA", "Area") })
            foreach (var r in RowsOf(written, table))
                if (r.Get(field) is { Length: > 0 } name)
                    foreach (var (k, v) in r.Pairs)
                        if (Regex.IsMatch(k, @"^Joint([IJ]|\d+)$", RegexOptions.IgnoreCase) && v.Length > 0 && map[Kind.Joint].TryGetValue(v, out var fileJoint))
                            ends[(table + "|" + name, k.ToUpperInvariant())] = fileJoint;
        return ends;
    }

    private static Dictionary<Kind, Dictionary<string, string>> Names(List<Table> original, List<Table> written, NewNames fresh, Dictionary<(string Object, string End), string>? moved = null, HashSet<string>? pinned = null)
    {
        var map = Enum.GetValues<Kind>().ToDictionary(k => k, _ => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
        var joints = new Dictionary<string, string>(StringComparer.Ordinal);
        // The file's joints by where they are, also by cell, for a place that rounds the other way on one side.
        var cells = new Dictionary<(long, long, long), List<(string Name, double X, double Y, double Z)>>();
        foreach (var r in RowsOf(original, "JOINT COORDINATES"))
            if (r.Get("Joint") is { Length: > 0 } j && At(r) is { } at)
            {
                joints.TryAdd(at, j);
                if (Xyz(r) is { } p)
                {
                    var c = Cell(p);
                    if (!cells.TryGetValue(c, out var list)) cells[c] = list = [];
                    list.Add((j, p.X, p.Y, p.Z));
                }
            }
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unplaced = new List<(string Name, string At)>();
        // A joint moved away while a new object ends at its old place, in one save (a joint aligned, then a template's column
        // drawn where it stood, 2027-01-01): the file's joint goes with the objects it had, and the new object gets a joint of
        // its own, as SAP2000 does it. Without it the old column was deleted and drawn again, and the save refused its rows.
        var newThere = new HashSet<string>(StringComparer.Ordinal);
        if (moved is not null)
        {
            var (had, onObject) = (new Dictionary<string, HashSet<string>>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));
            foreach (var (table, field) in new[] { ("CONNECTIVITY - FRAME", "Frame"), ("CONNECTIVITY - AREA", "Area") })
                foreach (var r in RowsOf(written, table))
                    if (r.Get(field) is { Length: > 0 } name)
                        foreach (var (k, v) in r.Pairs)
                            if (v.Length > 0 && Regex.IsMatch(k, @"^Joint([IJ]|\d+)$", RegexOptions.IgnoreCase))
                            {
                                onObject.Add(v);
                                if (!moved.TryGetValue((table + "|" + name, k.ToUpperInvariant()), out var fileJoint)) continue;
                                if (!had.TryGetValue(v, out var set)) had[v] = set = new(StringComparer.OrdinalIgnoreCase);
                                set.Add(fileJoint);
                            }
            var places = RowsOf(written, "JOINT COORDINATES").Where(r => r.Get("Joint") is { Length: > 0 }).Select(r => (Name: r.Get("Joint")!, At: At(r) ?? "")).ToList();
            var went = places.Where(w => !joints.ContainsKey(w.At) && had.TryGetValue(w.Name, out var set) && set.Count == 1)
                .GroupBy(w => had[w.Name].First(), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (went.Count > 0)
                foreach (var w in places)
                    if (onObject.Contains(w.Name) && !had.ContainsKey(w.Name) && joints.TryGetValue(w.At, out var old) && went.Contains(old)) newThere.Add(w.Name);
        }
        foreach (var r in RowsOf(written, "JOINT COORDINATES"))
            if (r.Get("Joint") is { Length: > 0 } j && !map[Kind.Joint].ContainsKey(j))
            {
                var at = At(r) ?? "name:" + j;
                if (newThere.Contains(j)) { map[Kind.Joint][j] = ""; unplaced.Add((j, at)); }
                else if (joints.TryGetValue(at, out var oj) && taken.Add(oj)) map[Kind.Joint][j] = oj;
                else if (Near(r) is { } nj && taken.Add(nj)) map[Kind.Joint][j] = nj;
                else if (moved is null) map[Kind.Joint][j] = fresh.For(Kind.Joint, at, j);
                else { map[Kind.Joint][j] = ""; unplaced.Add((j, at)); }
            }
        if (moved is not null && unplaced.Count > 0)
        {
            // A joint at a place the file has none: the file's joint at the same end of the same object, when every object
            // ending there agrees on it and no other joint has it.
            var votes = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (var (table, field) in new[] { ("CONNECTIVITY - FRAME", "Frame"), ("CONNECTIVITY - AREA", "Area") })
                foreach (var r in RowsOf(written, table))
                    if (r.Get(field) is { Length: > 0 } name)
                        foreach (var (k, v) in r.Pairs)
                            if (Regex.IsMatch(k, @"^Joint([IJ]|\d+)$", RegexOptions.IgnoreCase) && map[Kind.Joint].TryGetValue(v, out var m0) && m0.Length == 0
                                && moved.TryGetValue((table + "|" + name, k.ToUpperInvariant()), out var fileJoint))
                            { if (!votes.TryGetValue(v, out var set)) votes[v] = set = new(StringComparer.OrdinalIgnoreCase); set.Add(fileJoint); }
            var wanted = votes.Where(kv => kv.Value.Count == 1).GroupBy(kv => kv.Value.First(), StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() == 1).ToDictionary(g => g.Single().Key, g => g.Key, StringComparer.Ordinal);
            foreach (var (j, _) in unplaced) if (wanted.TryGetValue(j, out var fj) && taken.Add(fj)) map[Kind.Joint][j] = fj;
            // A joint on no object (a loaded joint, a diaphragm's) moved up or down only: the one file joint left over at
            // the same plan place, when it is the only one there and so is the written joint.
            static string Plan(string at) => string.Join("|", at.Split('|').Take(2));
            var freeFile = RowsOf(original, "JOINT COORDINATES").Select(r => (Name: r.Get("Joint") ?? "", At: At(r))).Where(x => x.Name.Length > 0 && x.At is not null && !taken.Contains(x.Name) && pinned?.Contains(x.Name) != true)
                .GroupBy(x => Plan(x.At!)).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single().Name);
            var left = unplaced.Where(u => map[Kind.Joint][u.Name].Length == 0).ToList();
            foreach (var g in left.GroupBy(u => Plan(u.At)).Where(g => g.Count() == 1))
                if (freeFile.TryGetValue(g.Key, out var fz) && taken.Add(fz)) map[Kind.Joint][g.Single().Name] = fz;
            foreach (var (j, at) in left) if (map[Kind.Joint][j].Length == 0) map[Kind.Joint][j] = fresh.For(Kind.Joint, at, j);
        }

        // The file's joint, not yet taken, within the rounding of At at the written joint's place: a written 19.524395
        // rounds to 19.52439 and the file's 19.524395000000002 to 19.5244, the same place (Model-B in SAP2000, every
        // lateral joint load there was put on a new joint SAP2000 does not have, 2026-12-06).
        string? Near(Row r)
        {
            if (Xyz(r) is not { } p) return null;
            var c = Cell(p);
            string? best = null; var bestD = double.MaxValue;
            for (var dx = -1; dx <= 1; dx++) for (var dy = -1; dy <= 1; dy++) for (var dz = -1; dz <= 1; dz++)
                        if (cells.TryGetValue((c.Item1 + dx, c.Item2 + dy, c.Item3 + dz), out var list))
                            foreach (var o in list)
                            {
                                var d = Math.Max(Math.Abs(o.X - p.X), Math.Max(Math.Abs(o.Y - p.Y), Math.Abs(o.Z - p.Z)));
                                if (d <= NearTol && d < bestD && !taken.Contains(o.Name)) (best, bestD) = (o.Name, d);
                            }
            return best;
        }

        string J(string? w) => w is null ? "" : map[Kind.Joint].GetValueOrDefault(w, w);
        void ByJoints(Kind kind, string table, string field, Func<Row, IEnumerable<string?>> ends, bool ordered)
        {
            string Key(IEnumerable<string> e) => ordered ? string.Join("|", e) : string.Join("|", e.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
            var byEnds = new Dictionary<string, Queue<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in RowsOf(original, table))
                if (r.Get(field) is { Length: > 0 } name)
                {
                    var e = ends(r).Select(x => x ?? "").ToList();
                    foreach (var k in (ordered ? [Key(e), Key(Enumerable.Reverse(e))] : new[] { Key(e) }).Distinct())
                    { if (!byEnds.TryGetValue(k, out var q)) byEnds[k] = q = new Queue<string>(); q.Enqueue(name); }
                }
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var r in RowsOf(written, table))
                if (r.Get(field) is { Length: > 0 } name && !map[kind].ContainsKey(name))
                {
                    var key = Key(ends(r).Select(J));
                    string? o = null;
                    if (byEnds.TryGetValue(key, out var q))
                    {
                        while (q.Count > 0 && used.Contains(q.Peek())) q.Dequeue();
                        if (q.Count > 0) { o = q.Dequeue(); used.Add(o); }
                    }
                    // Two new objects on the same joints are told apart by their order.
                    var nth = seen[key] = seen.GetValueOrDefault(key) + 1;
                    map[kind][name] = o ?? fresh.For(kind, key + "#" + nth.ToString(CultureInfo.InvariantCulture), name);
                }
        }
        ByJoints(Kind.Frame, "CONNECTIVITY - FRAME", "Frame", r => [r.Get("JointI"), r.Get("JointJ")], ordered: true);
        ByJoints(Kind.Link, "CONNECTIVITY - LINK", "Link", r => [r.Get("JointI"), r.Get("JointJ")], ordered: true);
        ByJoints(Kind.Area, "CONNECTIVITY - AREA", "Area", r => r.Pairs.Where(p => Regex.IsMatch(p.Key, @"^Joint\d+$", RegexOptions.IgnoreCase) && p.Value.Length > 0).Select(p => (string?)p.Value), ordered: false);
        return map;
    }

    /// <summary>A kept table names the file's objects by their own names, and one drawn since by the Engine's label and level (a design procedure, a stage's
    /// object, a group's): that one gets the number the object has in the file.</summary>
    private static void NumberedInKept(List<Table> now, Dictionary<Kind, Dictionary<string, string>> map, NewNames names, HashSet<string> filed)
    {
        var numbers = new[] { Kind.Frame, Kind.Area }.ToDictionary(k => k, k => map[k].Where(x => names.IsNew(k, x.Value) && !names.InFile(k, x.Key)).ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase));
        if (numbers.Values.All(x => x.Count == 0)) return;
        foreach (var t in now)
            foreach (var r in t.Rows)
                for (var i = 0; i < r.Pairs.Count; i++)
                {
                    var (k, v) = r.Pairs[i];
                    if (!v.Contains('_')) continue;
                    var kind = KindOf(t.Name, k, r) is { } own ? (filed.Contains(t.Name) ? own : (Kind?)null)
                        : k.ToUpperInvariant() is "OBJNAME" or "OBJECT" or "OBJECTLABEL" ? (r.Get("ObjType") ?? r.Get("ObjectType") ?? "").ToUpperInvariant() switch { "FRAME" => Kind.Frame, "AREA" => Kind.Area, _ => null }
                        : k.ToUpperInvariant() is "FRAME" or "MONFRAME" ? Kind.Frame : k.Equals("Area", StringComparison.OrdinalIgnoreCase) ? Kind.Area : null;
                    if (kind is { } which && numbers.TryGetValue(which, out var given) && given.TryGetValue(v, out var number)) r.Pairs[i] = (k, number);
                }
    }

    private static void Translate(List<Table> tables, Dictionary<Kind, Dictionary<string, string>> map, HashSet<string> filed)
    {
        foreach (var t in tables.Where(t => !filed.Contains(t.Name)))
            foreach (var r in t.Rows)
                for (var i = 0; i < r.Pairs.Count; i++)
                {
                    var (k, v) = r.Pairs[i];
                    // SAP2000's links are kept as the file names them, so a group names them the same way (2026-12-31: LQ1 became LQ1~1).
                    if (KindOf(t.Name, k, r) is { } kind && !(kind == Kind.Link && filed.Contains("CONNECTIVITY - LINK")) && map[kind].TryGetValue(v, out var to) && !to.Equals(v, StringComparison.Ordinal))
                        r.Pairs[i] = (k, to);
                }
    }

    // ---- packing --------------------------------------------------------------------------------------------------

    private static string Pack(string text)
    {
        using var packed = new MemoryStream();
        using (var gz = new GZipStream(packed, CompressionLevel.SmallestSize, leaveOpen: true)) gz.Write(Encoding.UTF8.GetBytes(text));
        return Convert.ToBase64String(packed.ToArray());
    }

    private static string Unpack(string packed)
    {
        if (packed.Length == 0) return "";
        using var gz = new GZipStream(new MemoryStream(Convert.FromBase64String(packed)), CompressionMode.Decompress);
        using var reader = new StreamReader(gz, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
