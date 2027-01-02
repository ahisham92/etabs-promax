using System.Globalization;
using CsiProMax.Model;
using CsiProMax.S2k;

namespace CsiProMax.CsiTables;

/// <summary>
/// SAP2000's File > Import > Add to existing model, for tables of SAP2000's own names (an export of SAP2000's to Access, Excel or XML,
/// 2026-12-31): the file's joints, objects and definitions are added to the model open by the rules of its Import Options form, table by
/// table, so nothing of a table the Engine shows no form for is lost. Before this the Engine took only tables of its own export.
/// </summary>
public static class SapTableMerge
{
    static readonly (string Key, string Table)[] Objects = [("Frame", "CONNECTIVITY - FRAME"), ("Cable", "CONNECTIVITY - CABLE"), ("Tendon", "CONNECTIVITY - TENDON"), ("Area", "CONNECTIVITY - AREA"), ("Solid", "CONNECTIVITY - SOLID"), ("Link", "CONNECTIVITY - LINK")];

    /// <summary>The definitions that can come in under a new name, with the columns that name one.</summary>
    static readonly (string Kind, string Prefix, string Key, string[] Named)[] Renamed =
    [
        ("material", "MATERIAL PROPERTIES", "Material", ["Material", "RebarMat", "RebarMatL", "RebarMatC", "MatProp"]),
        ("frame section", "FRAME SECTION PROPERTIES", "SectionName", ["SectionName", "AnalSect", "DesignSect", "StartSect", "EndSect"]),
        ("area section", "AREA SECTION PROPERT", "Section", ["Section"]),
        ("load pattern", "LOAD PATTERN DEFINITIONS", "LoadPat", ["LoadPat"]),
    ];

    static double Num(Dictionary<string, string> r, string key) => double.TryParse(r.GetValueOrDefault(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    static string Txt(double v) => CsiTableText.Number(Math.Round(v, 9));
    static bool IsJoint(string column) => column.StartsWith("Joint", StringComparison.Ordinal);

    public static StructuralModel Add(StructuralModel model, StructuralModel file, TableImport.Options o, List<string> notes)
    {
        if (!ModelUnits.Same(file.Units, model.Units)) file = ModelUnits.Convert(file, model.Units);
        var mine = CsiTableText.Parse(S2kWriter.Write(model).Text);
        var theirs = CsiTableText.Parse(S2kWriter.Write(file).Text);
        List<Dictionary<string, string>> Mine(string table) => mine.TryGetValue(table, out var rows) ? rows : mine[table] = [];
        List<Dictionary<string, string>> Theirs(string table) => theirs.GetValueOrDefault(table) ?? [];

        string New(HashSet<string> taken, string was)
        {
            if (taken.Add(was)) return was;
            if (!int.TryParse(was, NumberStyles.None, CultureInfo.InvariantCulture, out _)) { for (var n = 1; ; n++) if (taken.Add($"{was}-{n.ToString(CultureInfo.InvariantCulture)}")) return $"{was}-{n.ToString(CultureInfo.InvariantCulture)}"; }
            var next = taken.Max(x => int.TryParse(x, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0) + 1;
            while (!taken.Add(next.ToString(CultureInfo.InvariantCulture))) next++;
            return next.ToString(CultureInfo.InvariantCulture);
        }

        // The names of the file's joints and objects in the model, or null for one left out; and which keep the model's assignments, or give way to the file's.
        var names = new Dictionary<string, Dictionary<string, string?>>(StringComparer.OrdinalIgnoreCase);
        var ignored = new HashSet<(string, string)>(); // nothing of the file's goes on these
        var gives = new HashSet<(string, string)>();   // the file's assignments take the place of these ones' own

        // Joints: turned about Z, then moved.
        var (cos, sin) = (Math.Cos(o.RotationZ * Math.PI / 180), Math.Sin(o.RotationZ * Math.PI / 180));
        double[] At(Dictionary<string, string> r, bool move)
        {
            var (x, y, z) = (Num(r, "XorR"), Num(r, "Y"), Num(r, "Z"));
            return move ? [Math.Round(x * cos - y * sin + o.DX, 9), Math.Round(x * sin + y * cos + o.DY, 9), Math.Round(z + o.DZ, 9)] : [x, y, z];
        }
        var tolerance = Math.Max(model.FromMetres(1e-4), 1e-9);
        (long, long, long) Cell(double[] p) => ((long)Math.Round(p[0] / tolerance), (long)Math.Round(p[1] / tolerance), (long)Math.Round(p[2] / tolerance));
        var there = new Dictionary<(long, long, long), string>();
        var joints = Mine("JOINT COORDINATES");
        foreach (var r in joints) there.TryAdd(Cell(At(r, false)), r["Joint"]);
        var taken = joints.Select(r => r["Joint"]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var jointNames = names["Joint"] = new(StringComparer.OrdinalIgnoreCase);
        var moved = o.RotationZ != 0 || o.DX != 0 || o.DY != 0 || o.DZ != 0;
        int same = 0, renamed = 0;
        foreach (var r in Theirs("JOINT COORDINATES"))
        {
            var (was, p) = (r["Joint"], At(r, moved));
            if (o.JointsSameLocation != "allow" && there.TryGetValue(Cell(p), out var here))
            {
                jointNames[was] = here; same++;
                if (o.JointsSameLocation == "replace") gives.Add(("Joint", here)); else if (o.JointsSameLocation == "ignore") ignored.Add(("Joint", was));
                continue;
            }
            if (taken.Contains(was) && o.ObjectsSameName == "ignore") { jointNames[was] = was; ignored.Add(("Joint", was)); continue; }
            var row = new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase) { ["XorR"] = Txt(p[0]), ["Y"] = Txt(p[1]), ["Z"] = Txt(p[2]) };
            foreach (var c in new[] { "GUID", "GlobalX", "GlobalY", "GlobalZ" }) row.Remove(c);
            if (taken.Contains(was) && o.ObjectsSameName == "replace") { joints.RemoveAll(x => x["Joint"].Equals(was, StringComparison.OrdinalIgnoreCase)); gives.Add(("Joint", was)); jointNames[was] = was; }
            else { var now = New(taken, was); if (now != was) renamed++; jointNames[was] = row["Joint"] = now; }
            joints.Add(row);
            there[Cell(p)] = jointNames[was]!;
        }
        if (same > 0) notes.Add($"{same} joint{(same == 1 ? "" : "s")} of the file stand where the model has one, which is used.");

        string Ends(Dictionary<string, string> r) => string.Join(",", r.Where(c => IsJoint(c.Key) && c.Value.Length > 0).Select(c => c.Value).Order(StringComparer.Ordinal));
        foreach (var (key, table) in Objects)
        {
            var map = names[key] = new(StringComparer.OrdinalIgnoreCase);
            if (Theirs(table).Count == 0) continue;
            var rows = Mine(table);
            var used = rows.Select(r => r[key]).ToHashSet(StringComparer.OrdinalIgnoreCase);
            // A name of the file's is one object of the kinds that share the frames' list too.
            if (key is "Frame" or "Cable" or "Tendon") foreach (var (k, t) in Objects.Take(3)) used.UnionWith(Mine(t).Select(r => r[k]));
            // An area of more than four corners has a row for each four.
            var places = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var g in rows.GroupBy(r => r[key])) places.TryAdd(string.Join(",", g.Select(Ends)), g.Key);
            var rule = key == "Link" ? o.LinksSameLocation : o.ObjectsSameLocation;
            foreach (var g in Theirs(table).GroupBy(r => r[key]).ToList())
            {
                var own = g.Select(r =>
                {
                    var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var (c, v) in r)
                        if (c is not ("GUID" or "Length" or "Perimeter" or "AreaArea" or "Volume") && !c.StartsWith("Centroid", StringComparison.OrdinalIgnoreCase)) row[c] = IsJoint(c) && v.Length > 0 ? jointNames.GetValueOrDefault(v) ?? v : v;
                    return row;
                }).ToList();
                if (rule != "allow" && places.TryGetValue(string.Join(",", own.Select(Ends)), out var here))
                {
                    if (rule == "ignore") { map[g.Key] = null; continue; }
                    map[g.Key] = here;
                    if (rule == "replace") gives.Add((key, here));
                    continue;
                }
                if (used.Contains(g.Key) && o.ObjectsSameName == "ignore") { map[g.Key] = null; continue; }
                if (used.Contains(g.Key) && o.ObjectsSameName == "replace") { rows.RemoveAll(r => r[key].Equals(g.Key, StringComparison.OrdinalIgnoreCase)); gives.Add((key, g.Key)); map[g.Key] = g.Key; }
                else { var now = New(used, g.Key); if (now != g.Key) renamed++; map[g.Key] = now; }
                foreach (var row in own) { row[key] = map[g.Key]!; rows.Add(row); }
            }
        }
        if (renamed > 0) notes.Add($"{renamed} joint{(renamed == 1 ? " or object" : "s and objects")} of the file came in under a new name, as the model has their own.");

        // The definitions first: one the model has by the same name is replaced, kept, or comes in under a new name.
        var called = Renamed.ToDictionary(x => x.Kind, _ => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
        if (o.OtherSameName == "rename")
            foreach (var (kind, prefix, key, _) in Renamed)
            {
                var had = mine.Where(t => t.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value).Select(r => r.GetValueOrDefault(key) ?? "").Where(x => x.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var name in theirs.Where(t => t.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value).Select(r => r.GetValueOrDefault(key) ?? "").Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
                    if (New(had, name) is var now && now != name) called[kind][name] = now;
                if (called[kind].Count > 0) notes.Add($"New names of the file's {kind}s: {string.Join(", ", called[kind].Take(12).Select(x => $"{x.Key} is {x.Value}"))}{(called[kind].Count > 12 ? " and more" : "")}.");
            }
        string Called(string table, string column, string value, Dictionary<string, string> row)
        {
            foreach (var (kind, prefix, _, named) in Renamed)
                if (called[kind].TryGetValue(value, out var now) && (named.Contains(column, StringComparer.OrdinalIgnoreCase) && (kind != "area section" || table.StartsWith("AREA", StringComparison.OrdinalIgnoreCase))
                    || kind == "load pattern" && column.Equals("LoadName", StringComparison.OrdinalIgnoreCase) && (row.GetValueOrDefault("LoadType") ?? "").StartsWith("Load pat", StringComparison.OrdinalIgnoreCase))) return now;
            return value;
        }

        var kept = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (table, rows) in theirs)
        {
            if (rows.Count == 0 || table.Equals("PROGRAM CONTROL", StringComparison.OrdinalIgnoreCase) || table.Equals("JOINT COORDINATES", StringComparison.OrdinalIgnoreCase) || Objects.Any(x => x.Table.Equals(table, StringComparison.OrdinalIgnoreCase))) continue;
            var key = rows[0].Keys.First();
            var had = Mine(table);
            if (names.TryGetValue(key, out var map))
            {
                var own = had.Select(r => r.GetValueOrDefault(key) ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
                var cleared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var r in rows)
                {
                    if (map.GetValueOrDefault(r[key]) is not { } name || ignored.Contains((key, r[key]))) continue;
                    // A load is added to the model's own; any other assignment stays the model's, unless the file's takes its place.
                    var load = table.Contains("LOAD", StringComparison.OrdinalIgnoreCase);
                    if (gives.Contains((key, name))) { if (cleared.Add(name)) had.RemoveAll(x => (x.GetValueOrDefault(key) ?? "").Equals(name, StringComparison.OrdinalIgnoreCase)); }
                    else if (own.Contains(name) && !load) continue;
                    had.Add(r.ToDictionary(c => c.Key, c => c.Key == key ? name : Called(table, c.Key, c.Value, r), StringComparer.OrdinalIgnoreCase));
                }
                continue;
            }
            if (table.Equals("GROUPS 2 - ASSIGNMENTS", StringComparison.OrdinalIgnoreCase))
            {
                var held = had.Select(r => string.Join("\u0001", r.Values)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var r in rows)
                {
                    if (names.GetValueOrDefault(r.GetValueOrDefault("ObjectType") ?? "") is { } kind)
                    {
                        // A cable and a tendon are "Frame" in this table (SAP2000 26.3, 2026-12-31).
                        var label = r.GetValueOrDefault("ObjectLabel") ?? "";
                        var name = kind.GetValueOrDefault(label);
                        if (r["ObjectType"].Equals("Frame", StringComparison.OrdinalIgnoreCase)) name ??= names["Cable"].GetValueOrDefault(label) ?? names["Tendon"].GetValueOrDefault(label);
                        if (name is null) continue;
                        r["ObjectLabel"] = name;
                    }
                    if (held.Add(string.Join("\u0001", r.Values))) had.Add(r);
                }
                continue;
            }
            // A table of one row is a setting of the whole model where its first field names nothing: the model keeps its own, or takes the file's.
            var renames = Renamed.FirstOrDefault(x => table.StartsWith(x.Prefix, StringComparison.OrdinalIgnoreCase));
            var here_ = had.Select(r => r.GetValueOrDefault(key) ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
            var setting = table.StartsWith("PREFERENCES", StringComparison.OrdinalIgnoreCase) || table.StartsWith("ACTIVE DEGREES", StringComparison.OrdinalIgnoreCase) || table.StartsWith("ANALYSIS OPTIONS", StringComparison.OrdinalIgnoreCase);
            if (setting) { if (had.Count == 0 || o.OtherSameName == "replace") { had.Clear(); had.AddRange(rows); } continue; }
            foreach (var g in rows.GroupBy(r => r.GetValueOrDefault(key) ?? "", StringComparer.OrdinalIgnoreCase))
            {
                var name = renames.Kind is not null && key.Equals(renames.Key, StringComparison.OrdinalIgnoreCase) && called[renames.Kind].TryGetValue(g.Key, out var other) ? other : g.Key;
                if (here_.Contains(name))
                {
                    if (o.OtherSameName != "replace")
                    {
                        static string Said(IEnumerable<Dictionary<string, string>> x) => string.Join("\n", x.Select(r => string.Join("|", r.Where(c => c.Key is not ("GUID" or "Notes" or "Color")).Select(c => c.Key + "=" + c.Value).Order(StringComparer.Ordinal))));
                        if (Said(g) != Said(had.Where(r => (r.GetValueOrDefault(key) ?? "").Equals(name, StringComparison.OrdinalIgnoreCase)))) kept.Add(name);
                        continue;
                    }
                    had.RemoveAll(r => (r.GetValueOrDefault(key) ?? "").Equals(name, StringComparison.OrdinalIgnoreCase));
                }
                had.AddRange(g.Select(r => r.ToDictionary(c => c.Key, c => Called(table, c.Key, c.Value, r), StringComparer.OrdinalIgnoreCase)));
            }
        }
        if (kept.Count > 0) notes.Add($"The model has its own of these names, which were kept: {string.Join(", ", kept.Take(12))}{(kept.Count > 12 ? $" and {kept.Count - 12} more" : "")}.");
        var text = CsiTableText.Document("File " + model.Title, mine.Where(t => t.Value.Count > 0).Select(t => CsiTableText.Table(t.Key, t.Value.Select(r => (IReadOnlyList<(string Key, string Value)>)r.Where(c => c.Value.Length > 0).Select(c => (c.Key, c.Value)).ToList()))));
        var made = S2kReader.Read(text, model.Title).Model;
        made.Target = model.Target;
        SectionDesigner.Carry(model, made);
        // What the Engine keeps that SAP2000's tables do not have (work planes, dimension lines and the like) stays.
        var copy = ModelFile.FromJson(ModelFile.ToJson(model));
        SapFoundations.Take(copy, made);
        return copy;
    }
}
