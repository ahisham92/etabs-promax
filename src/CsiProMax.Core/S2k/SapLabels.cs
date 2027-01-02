using CsiProMax.E2k;
using System.Globalization;
using System.Text;
using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.S2k;

/// <summary>
/// SAP2000's Edit > Change Labels (Interactive Name Change) on a SAP2000 model: joints, frames, areas, solids, sections, functions, load
/// cases, load patterns and materials get new names one by one or by Auto Relabel, and every table that names one follows (groups, loads,
/// assignments, constraints, load cases). The model's own tables are rewritten and read back, so nothing else of them changes; the save
/// then renames each in its place in the .SDB (SdbSave), as SAP2000 does (Ahmed 2026-12-24).
/// </summary>
public static class SapLabels
{
    /// <summary>What can be given a name: its kind, the table that lists it and the column of its name.</summary>
    static readonly (string Kind, string Table, string Key)[] Kinds =
    [
        ("joint", "JOINT COORDINATES", "Joint"), ("frame", "CONNECTIVITY - FRAME", "Frame"), ("area", "CONNECTIVITY - AREA", "Area"), ("solid", "CONNECTIVITY - SOLID", "Solid"),
        ("frame section", "FRAME SECTION PROPERTIES 01 - GENERAL", "SectionName"), ("area section", "AREA SECTION PROPERTIES", "Section"),
        ("case", "LOAD CASE DEFINITIONS", "Case"), ("pattern", "LOAD PATTERN DEFINITIONS", "LoadPat"), ("material", "MATERIAL PROPERTIES 01 - GENERAL", "Material"),
        ("function", "FUNCTION - ", "Name"),
    ];

    /// <summary>The order and numbers of the form's Auto Relabel Control, with its defaults.</summary>
    public sealed record Control(string Prefix = "", int Next = 1, int Increment = 1, string First = "Z", string Second = "Y", int Digits = 0);

    static bool Lists(string table, (string Kind, string Table, string Key) k) =>
        k.Kind == "function" ? table.StartsWith(k.Table, StringComparison.OrdinalIgnoreCase) : table.Equals(k.Table, StringComparison.OrdinalIgnoreCase);

    static List<string> Have(Dictionary<string, List<Dictionary<string, string>>> tables, string kind)
    {
        var k = Kinds.First(x => x.Kind == kind);
        return [.. tables.Where(t => Lists(t.Key, k)).SelectMany(t => t.Value).Select(r => r.GetValueOrDefault(k.Key) ?? "").Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>The names Auto Relabel gives every joint, frame, area or solid (or those of <paramref name="only"/>): in the order of the two
    /// directions, then the third, a frame at its first joint and an area or solid at its first corner.</summary>
    public static Dictionary<string, string> Auto(Dictionary<string, List<Dictionary<string, string>>> tables, string kind, Control c, IReadOnlyCollection<string>? only = null)
    {
        var joints = tables.GetValueOrDefault("JOINT COORDINATES") ?? [];
        double N(Dictionary<string, string> r, string a, string b) => double.TryParse(r.GetValueOrDefault(a) ?? r.GetValueOrDefault(b), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? Math.Round(v, 6) : 0;
        var at = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in joints) if (r.GetValueOrDefault("Joint") is { Length: > 0 } j) at[j] = [N(r, "GlobalX", "XorR"), N(r, "GlobalY", "Y"), N(r, "GlobalZ", "Z")];
        var k = Kinds.FirstOrDefault(x => x.Kind == kind && x.Kind is "joint" or "frame" or "area" or "solid");
        if (k.Kind is null) throw new ArgumentException($"Auto Relabel gives joints, frames, areas and solids their names, not {kind}s.");
        int Axis(string a) => a.ToUpperInvariant() switch { "X" => 0, "Y" => 1, "Z" => 2, _ => throw new ArgumentException($"The relabel order is X, Y or Z, not {a}.") };
        int first = Axis(c.First), second = Axis(c.Second);
        double[] Place(Dictionary<string, string> r) => at.GetValueOrDefault((kind == "joint" ? r.GetValueOrDefault("Joint") : kind == "frame" ? r.GetValueOrDefault("JointI") : r.GetValueOrDefault("Joint1")) ?? "") ?? [0, 0, 0];
        var rows = (tables.GetValueOrDefault(k.Table) ?? []).Where(r => r.GetValueOrDefault(k.Key) is { Length: > 0 } n && (only is null || only.Contains(n))).DistinctBy(r => r[k.Key]).Select(r => (Name: r[k.Key], At: Place(r)))
            .OrderBy(x => x.At[first]).ThenBy(x => x.At[second]).ThenBy(x => first == second ? 0 : x.At[3 - first - second]).ToList();
        // A name an object outside the list has is passed over, so no two end up with the same.
        var others = only is null ? [] : Have(tables, kind).Except(rows.Select(r => r.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var n = c.Next;
        if (c.Increment < 1) throw new ArgumentException("The increment is 1 or more.");
        foreach (var (name, _) in rows)
        {
            string next;
            do { next = c.Prefix + n.ToString(CultureInfo.InvariantCulture).PadLeft(c.Digits, '0'); n += c.Increment; } while (others.Contains(next));
            map[name] = next;
        }
        return map;
    }

    /// <summary>The model with the names of <paramref name="maps"/> (by kind: old name to new name) given all at once, so two can swap names,
    /// and how many changed.</summary>
    public static (StructuralModel Model, int Changed) Rename(StructuralModel m, IReadOnlyDictionary<string, Dictionary<string, string>> maps)
    {
        var written = S2kWriter.Write(m);
        var text = written.Text;
        var tables = CsiTableText.Parse(text);
        var change = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var (kind, map) in maps)
        {
            if (!Kinds.Any(k => k.Kind == kind)) throw new ArgumentException($"There is no {kind} to rename.");
            var have = Have(tables, kind);
            var names = have.ToHashSet(StringComparer.Ordinal);
            // An object drawn since the file was read is B1 on the screen and has its number in the tables.
            foreach (var was in map.Keys.Where(n => !names.Contains(n)).ToList())
                if (written.Numbers.Where(n => n.Key.Equals(kind + "|" + was, StringComparison.OrdinalIgnoreCase) || n.Key.StartsWith(kind + "|" + was + "_", StringComparison.OrdinalIgnoreCase)).Take(2).ToList() is [var drawn]) { map[drawn.Value] = map[was]; map.Remove(was); }
            // One of a file the Engine made is B1_Story2 there.
            foreach (var was in map.Keys.Where(n => !names.Contains(n)).ToList())
                if (have.Where(n => n.StartsWith(was + "_", StringComparison.Ordinal)).Take(2).ToList() is [var full]) { map[full] = map[was]; map.Remove(was); }
            foreach (var (was, now) in map)
            {
                if (!names.Contains(was)) throw new ArgumentException($"There is no {kind} {was}.");
                if (string.IsNullOrWhiteSpace(now)) throw new ArgumentException($"Give {kind} {was} a name.");
                if (now.Contains('"')) throw new ArgumentException($"A name has no double quotes: {now}.");
            }
            if (have.Select(n => map.GetValueOrDefault(n) ?? n).GroupBy(n => n, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
                throw new ArgumentException($"Two {kind}s would be named {twice.Key}. Nothing was changed.");
            var real = map.Where(x => x.Key != x.Value).ToDictionary(StringComparer.Ordinal);
            if (real.Count > 0) change[kind] = real;
        }
        if (change.Count == 0) return (m, 0);
        return (Reread(m, Text(text, change), "The new names", n => change.GetValueOrDefault("frame section")?.GetValueOrDefault(n) ?? n, n => change.GetValueOrDefault("material")?.GetValueOrDefault(n) ?? n), change.Sum(c => c.Value.Count));
    }

    /// <summary>The model with its levels changed, all at once: the Z grid line at From and every joint on it go to To (null: the line goes and the joints
    /// stay), the line taking a new label where one is given; and a Z grid line for each level added.</summary>
    public static StructuralModel MoveLevels(StructuralModel m, IReadOnlyList<(double From, double? To, string? Label)> levels, IReadOnlyList<(string Label, double At)> added)
    {
        const double on = 1e-4;
        var toAdd = added;
        var text = Text(S2kWriter.Write(m).Text, (table, row) =>
        {
            var line = table.Equals("GRID LINES", StringComparison.OrdinalIgnoreCase) && row.GetValueOrDefault("AxisDir") == "Z";
            var field = line ? "XRYZCoord" : table.Equals("JOINT COORDINATES", StringComparison.OrdinalIgnoreCase) ? "Z" : null;
            if (field is null || !row.TryGetValue(field, out var at) || !E2kText.TryNumber(at, out var z)) return null;
            if (!(row.GetValueOrDefault("CoordSys") ?? "GLOBAL").Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)) return null;
            var rows = new List<Dictionary<string, string>>();
            // The new lines look as the first one does; what only a system's first line carries stays with that.
            if (line)
            {
                foreach (var (label, to) in toAdd)
                    rows.Add(new(row.Where(f => f.Key is not ("AllVisible" or "BubbleSize")).ToDictionary(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase) { ["GridID"] = label, [field] = E2kText.Number(to) });
                toAdd = [];
            }
            if (levels.Where(l => Math.Abs(z - l.From) < on).Select(l => ((double From, double? To, string? Label)?)l).FirstOrDefault() is not { } level) return rows.Count == 0 ? null : [row, .. rows];
            if (level.To is not { } height) return line ? rows : null;
            if (Math.Abs(level.From - height) < 1e-9 && (!line || level.Label is null) && rows.Count == 0) return null;
            var now = new Dictionary<string, string>(row, StringComparer.OrdinalIgnoreCase);
            if (Math.Abs(level.From - height) >= 1e-9) now[field] = E2kText.Number(height);
            if (line && level.Label is not null) now["GridID"] = level.Label;
            return [now, .. rows];
        });
        return Reread(m, OnOneJoint(S2kWriter.Write(m).Text, text), "The moved levels");
    }

    static readonly string[] ObjectKinds = ["frame", "area", "solid", "link"];

    /// <summary>The table text with every joint that a move put on another one gone into it, as SAP2000 merges them: a joint has one place, and two joints
    /// on one place were refused at the save (one-file test, 2027-01-02). Joints that shared a place before the move stay two.</summary>
    static string OnOneJoint(string before, string after)
    {
        static Dictionary<string, (double X, double Y, double Z)> Places(string text)
        {
            var at = new Dictionary<string, (double, double, double)>(StringComparer.Ordinal);
            foreach (var r in CsiTableText.Parse(text).GetValueOrDefault("JOINT COORDINATES") ?? [])
                if (r.GetValueOrDefault("Joint") is { Length: > 0 } n && E2kText.TryNumber(r.GetValueOrDefault("XorR") ?? "", out var x) && E2kText.TryNumber(r.GetValueOrDefault("Y") ?? "", out var y)
                    && E2kText.TryNumber(r.GetValueOrDefault("Z") ?? "", out var z) && (r.GetValueOrDefault("CoordSys") ?? "GLOBAL").Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)) at[n] = (x, y, z);
            return at;
        }
        static (long, long, long) Cell((double X, double Y, double Z) p) => ((long)Math.Round(p.X * 1e5), (long)Math.Round(p.Y * 1e5), (long)Math.Round(p.Z * 1e5));
        var (was, now) = (Places(before), Places(after));
        bool Moved(string n) => !was.TryGetValue(n, out var p) || p != now[n];
        var into = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var g in now.Keys.GroupBy(n => Cell(now[n])).Where(g => g.Count() > 1))
        {
            // The one that stayed keeps its name.
            var stay = g.FirstOrDefault(n => !Moved(n)) ?? g.First();
            foreach (var n in g) if (n != stay && Moved(n) && !(was.ContainsKey(n) && was.ContainsKey(stay) && Cell(was[n]) == Cell(was[stay]))) into[n] = stay;
        }
        if (into.Count == 0) return after;
        // A frame or an area left with no length or fewer than three corners goes, with everything that names it.
        var gone = new HashSet<(string Kind, string Name)>();
        var tables = CsiTableText.Parse(after);
        string To(string n) => into.GetValueOrDefault(n) ?? n;
        foreach (var r in tables.GetValueOrDefault("CONNECTIVITY - FRAME") ?? []) if (To(r.GetValueOrDefault("JointI") ?? "") == To(r.GetValueOrDefault("JointJ") ?? "")) gone.Add(("frame", r["Frame"]));
        List<string> Corners(Dictionary<string, string> r) => [.. Enumerable.Range(1, 4).Select(k => r.GetValueOrDefault("Joint" + k.ToString(CultureInfo.InvariantCulture)) ?? "").Where(j => j.Length > 0).Select(To).Distinct(StringComparer.Ordinal)];
        foreach (var a in (tables.GetValueOrDefault("CONNECTIVITY - AREA") ?? []).GroupBy(r => r.GetValueOrDefault("Area") ?? "")) if (a.Count() == 1 && Corners(a.First()).Count < 3) gone.Add(("area", a.Key));
        // A solid pressed flat, and a link between two joints that are one now.
        foreach (var r in tables.GetValueOrDefault("CONNECTIVITY - SOLID") ?? []) if (Enumerable.Range(1, 8).Select(k => To(r.GetValueOrDefault("Joint" + k.ToString(CultureInfo.InvariantCulture)) ?? "")).Distinct(StringComparer.Ordinal).Count() < 5) gone.Add(("solid", r["Solid"]));
        foreach (var r in tables.GetValueOrDefault("CONNECTIVITY - LINK") ?? []) if (r.GetValueOrDefault("JointJ") is { Length: > 0 } j && j != r.GetValueOrDefault("JointI") && To(j) == To(r.GetValueOrDefault("JointI") ?? "")) gone.Add(("link", r["Link"]));
        var taken = tables.Where(t => t.Key.StartsWith("JOINT ", StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value.Select(r => (t.Key, r.GetValueOrDefault("Joint") ?? ""))).ToHashSet();
        return Text(after, (table, row) =>
        {
            if (gone.Count > 0 && row.Any(f => Array.Exists(ObjectKinds, kind => gone.Contains((kind, f.Value)) && (kind == "link" ? f.Key.Equals("Link", StringComparison.OrdinalIgnoreCase) && !table.Contains("DEFINITIONS", StringComparison.OrdinalIgnoreCase) : Names(table, row, f.Key, kind))))) return [];
            // What is the joint's own (its place, support, spring) is the other's where that has one; its loads are added to the other's.
            if (table.StartsWith("JOINT ", StringComparison.OrdinalIgnoreCase) && !table.StartsWith("JOINT LOADS", StringComparison.OrdinalIgnoreCase)
                && into.TryGetValue(row.GetValueOrDefault("Joint") ?? "", out var other) && (taken.Contains((table, other)) || !taken.Add((table, other)))) return [];
            Dictionary<string, string>? changed = null;
            foreach (var (key, value) in row) if (into.TryGetValue(value, out var name) && Names(table, row, key, "joint")) (changed ??= new(row, StringComparer.OrdinalIgnoreCase))[key] = name;
            if (changed is not null && table.Equals("CONNECTIVITY - AREA", StringComparison.OrdinalIgnoreCase) && Corners(row) is { Count: 3 } three && row.ContainsKey("Joint4"))
            {
                changed.Remove("Joint4");
                for (var k = 0; k < 3; k++) changed["Joint" + (k + 1).ToString(CultureInfo.InvariantCulture)] = three[k];
            }
            return changed is null ? null : [changed];
        });
    }

    /// <summary>The model with these rows of the Joint Coordinates table in place of the joints' own (SapUndeformed): their loads, supports and names stay.</summary>
    internal static StructuralModel WithJoints(StructuralModel m, IReadOnlyDictionary<string, Dictionary<string, string>> rows) =>
        Reread(m, Text(S2kWriter.Write(m).Text, (table, row) => table.Equals("JOINT COORDINATES", StringComparison.OrdinalIgnoreCase) && rows.TryGetValue(row.GetValueOrDefault("Joint") ?? "", out var now) ? [now] : null), "The moved joints");

    static StructuralModel Reread(StructuralModel m, string renamed, string what, Func<string, string>? section = null, Func<string, string>? material = null)
    {
        var made = S2kReader.Read(renamed, m.Title).Model;
        made.Target = m.Target;
        made.ProgramVersion = m.ProgramVersion;
        made.OpenedFrom = m.OpenedFrom;
        SectionDesigner.Carry(m, made, section, material);
        // The text has no foundation properties (SdbModel.Read): they are the model's own.
        if (m.DefinitionTables?.GetValueOrDefault(SapFoundations.PropertyTable) is { } foundations)
            (made.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[SapFoundations.PropertyTable] = foundations;
        if (m.DefinitionTables?.GetValueOrDefault(SapFoundationAssemblies.Table) is { } drawn)
            (made.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[SapFoundationAssemblies.Table] = drawn;
        if (Different(renamed, S2kWriter.Write(made).Text) is { } lost) throw new ArgumentException($"{what} did not come back the same in {lost}. Nothing was changed.");
        return made;
    }

    /// <summary>Whether a field of a row names a thing of this kind.</summary>
    static bool Names(string table, Dictionary<string, string> row, string key, string kind)
    {
        if (kind == "solid") return key.Equals("Solid", StringComparison.OrdinalIgnoreCase) || key.Equals("ObjectLabel", StringComparison.OrdinalIgnoreCase) && Is("ObjectType") || Staged();
        if (kind is "joint" or "frame" or "area" && Staged()) return true;
        // Text of the same letters in another field is no name: only a field for a load case.
        if (kind == "case" && !key.Contains("Case", StringComparison.OrdinalIgnoreCase) && key is not ("LCName" or "LoadName" or "InitialCond")) return false;
        return SdbSave.NamesIt(table, row, key, kind);
        bool Is(string type) => (row.GetValueOrDefault(type) ?? "").Equals(kind, StringComparison.OrdinalIgnoreCase);
        // A nonlinear stage's object, and one a collapse case takes out.
        bool Staged() => key.Equals("ObjName", StringComparison.OrdinalIgnoreCase) && Is("ObjType") || key.Equals("ObjectName", StringComparison.OrdinalIgnoreCase) && Is("ObjectType");
    }

    /// <summary>The table text with the new names; a row that names none of them stays as it was, letter for letter.</summary>
    static string Text(string text, Dictionary<string, Dictionary<string, string>> change) => Text(text, (table, pairs) =>
    {
        Dictionary<string, string>? now = null;
        foreach (var (key, value) in pairs)
            foreach (var (kind, map) in change)
                if (map.TryGetValue(value, out var name) && Names(table, pairs, key, kind)) { (now ??= new(pairs, StringComparer.OrdinalIgnoreCase))[key] = name; break; }
        return now is null ? null : [now];
    });

    /// <summary>The table text with the rows <paramref name="change"/> gives in place of a table's row; a row it gives null for stays, letter for letter.</summary>
    internal static string Text(string text, Func<string, Dictionary<string, string>, IReadOnlyList<Dictionary<string, string>>?> change)
    {
        var o = new StringBuilder(text.Length + 1024);
        var table = "";
        var row = new StringBuilder();
        var raw = new StringBuilder();
        foreach (var line in text.Replace("\r", "", StringComparison.Ordinal).Split('\n'))
        {
            raw.Append(line).Append("\r\n");
            var t = line.TrimEnd();
            if (t.EndsWith(" _", StringComparison.Ordinal)) { row.Append(t[..^2]).Append(' '); continue; }
            row.Append(t);
            var whole = row.ToString();
            row.Clear();
            if (whole.StartsWith("TABLE:", StringComparison.OrdinalIgnoreCase)) table = whole[6..].Trim().Trim('"');
            else if (table.Length > 0 && whole.Contains('=') && CsiTableText.Pairs(whole) is { Count: > 0 } pairs)
            {
                if (change(table, pairs) is { } rows)
                {
                    foreach (var r in rows) o.Append("   ").AppendJoin("   ", r.Select(p => CsiTableText.Key(p.Key) + "=" + CsiTableText.Value(p.Value))).Append("\r\n");
                    raw.Clear();
                    continue;
                }
            }
            o.Append(raw);
            raw.Clear();
        }
        o.Append(raw);
        return o.ToString();
    }

    /// <summary>The first table whose rows are not the same in both texts, in any order; null when all are.</summary>
    static string? Different(string a, string b)
    {
        static Dictionary<string, List<string>> Of(string t) => CsiTableText.Parse(t).Where(x => x.Value.Count > 0).ToDictionary(x => x.Key.ToUpperInvariant(),
            x => x.Value.Select(r => string.Join("|", r.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase).Select(p => p.Key.ToUpperInvariant() + "=" + p.Value))).Order(StringComparer.Ordinal).ToList());
        var (x, y) = (Of(a), Of(b));
        return x.Keys.Union(y.Keys).FirstOrDefault(k => !(x.GetValueOrDefault(k) ?? []).SequenceEqual(y.GetValueOrDefault(k) ?? []));
    }
}
