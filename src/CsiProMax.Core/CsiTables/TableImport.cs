using System.Globalization;
using System.Xml;
using CsiProMax.Model;

namespace CsiProMax.CsiTables;

/// <summary>
/// The program's File > Import > Database Tables (Excel, Text File, XML File) with its Import Tabular Database form:
/// New Model builds a model from the tables alone; Add to Existing Model adds the file's rows to the model's, by the
/// rules of the Tabular Database Import Options form (pictures 40-45 of the File menu, as pictured on Ahmed's PC,
/// 2026-11-28). <see cref="Merge"/> turns the file's tables into whole tables (the model's rows with the file's added
/// by those rules), which <see cref="ModelTables.Import"/> then reads in as it reads a workbook.
/// </summary>
public static class TableImport
{
    /// <summary>The Tabular Database Import Options form, its defaults as pictured.</summary>
    public sealed class Options
    {
        // Message Control tab.
        public bool ShowErrors { get; set; } = true;
        public bool ShowWarnings { get; set; } = true;
        public bool ShowInfo { get; set; } = true;
        /// <summary>Abort the import after this many errors; 0 never aborts (Never abort because of excessive errors).</summary>
        public int AbortErrors { get; set; } = 20;
        /// <summary>Abort the import after this many warnings; 0 never aborts.</summary>
        public int AbortWarnings { get; set; } = 200;
        // Items with Same Name tab. In a DB table: true overwrites the previous item, false ignores subsequent items.
        public bool OverwriteInTable { get; set; } = true;
        /// <summary>Joints and structural objects with a name the model has: replace, ignore or rename (Add DB element to model with new name).</summary>
        public string ObjectsSameName { get; set; } = "rename";
        /// <summary>Other items (stories, grids, materials, sections, load patterns, combinations, definitions): replace, ignore or rename.</summary>
        public string OtherSameName { get; set; } = "ignore";
        // Items in Same Location tab: allow, replace, ignore, merge (Ignore new one except merge loads).
        public string JointsSameLocation { get; set; } = "allow";
        public string ObjectsSameLocation { get; set; } = "allow";
        public string LinksSameLocation { get; set; } = "allow";
        // Coordinate Transformation tab, in the model's units and degrees.
        public double RotationZ { get; set; }
        public double DX { get; set; }
        public double DY { get; set; }
        public double DZ { get; set; }
    }

    // ---- reading the files ----

    /// <summary>CSI's table text (as File > Export > Database Tables to Text writes it): TABLE: "name" and a line of
    /// Field=Value pairs per row. The values are in the model's units (the text carries none).</summary>
    public static List<ModelTable> ReadText(string text)
    {
        var tables = new List<ModelTable>();
        foreach (var (name, rows) in CsiTableText.Parse(text))
        {
            var fields = new List<string>();
            foreach (var row in rows) foreach (var key in row.Keys) if (!fields.Contains(key, StringComparer.OrdinalIgnoreCase)) fields.Add(key);
            tables.Add(new ModelTable(KnownName(name) ?? name, fields, fields.Select(_ => "").ToList(), rows.Select(r => fields.Select(f => r.GetValueOrDefault(f) ?? "").ToList()).ToList()));
        }
        return tables;
    }

    /// <summary>The XML File > Export > Database Tables to XML writes: a Table element per table, its Fields with their
    /// units, then a Row element per row with a value per field.</summary>
    public static List<ModelTable> ReadXml(string text)
    {
        var doc = new XmlDocument { XmlResolver = null };
        using (var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
            doc.Load(reader);
        var tables = new List<ModelTable>();
        foreach (XmlElement t in doc.GetElementsByTagName("Table"))
        {
            var name = t.GetAttribute("Name");
            var fields = new List<string>(); var units = new List<string>();
            foreach (XmlElement f in t.GetElementsByTagName("Field")) { fields.Add(f.GetAttribute("Name")); units.Add(f.GetAttribute("Units")); }
            var rows = new List<List<string>>();
            foreach (XmlElement r in t.GetElementsByTagName("Row"))
            {
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (XmlAttribute a in r.Attributes) values[XmlConvert.DecodeName(a.LocalName)] = a.Value;
                foreach (var k in values.Keys) if (!fields.Contains(k, StringComparer.OrdinalIgnoreCase)) { fields.Add(k); units.Add(""); }
                rows.Add(fields.Select(f => values.GetValueOrDefault(f) ?? "").ToList());
            }
            foreach (var row in rows) while (row.Count < fields.Count) row.Add("");
            tables.Add(new ModelTable(KnownName(name) ?? name, fields, units, rows));
        }
        return tables;
    }

    /// <summary>The table's name as the model's table list has it, or null for one the model does not read.</summary>
    public static string? KnownName(string name) =>
        ModelTables.Names.FirstOrDefault(n => n.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)) ?? ExtraTables.Known(name);

    // ---- Add to Existing Model ----

    private enum Kind { Other, Joint, Frame, Area, JointAssign, FrameAssign, AreaAssign, JointLoad, FrameLoad, AreaLoad }

    private static Kind KindOf(string table) => table switch
    {
        ModelTables.Points => Kind.Joint, ModelTables.Frames => Kind.Frame, ModelTables.Areas => Kind.Area,
        ModelTables.Restraints => Kind.JointAssign, ModelTables.FrameSections => Kind.FrameAssign, ModelTables.AreaSections => Kind.AreaAssign,
        ModelTables.JointLoads => Kind.JointLoad, ModelTables.FrameLoads => Kind.FrameLoad, ModelTables.AreaLoads => Kind.AreaLoad,
        _ when AssignTables.Tables.TryGetValue(table, out var a) => a.Kind switch { "frame" => Kind.FrameAssign, "area" => Kind.AreaAssign, _ => Kind.JointAssign },
        _ => Kind.Other,
    };

    /// <summary>The key fields of an item: its name, or story and label for an assignment.</summary>
    private static string[] KeysOf(string table) => table switch
    {
        ModelTables.Base => ["BSName"], ModelTables.Stories => ["Story"], ModelTables.Grids => ["Name", "ID"], ModelTables.Concrete => ["Material"],
        ModelTables.Points or ModelTables.Frames or ModelTables.Areas => ["Label"],
        ModelTables.FrameSections or ModelTables.AreaSections or ModelTables.Restraints => ["Story", "Label"],
        ModelTables.FrameLoads or ModelTables.AreaLoads or ModelTables.JointLoads => [],
        ModelTables.Combos => ["Name"],
        _ when ModelTables.Names.Contains(table) => ["Name"],
        _ => ExtraTables.Catalogue().FirstOrDefault(c => c.Name.Equals(table, StringComparison.OrdinalIgnoreCase)).Keys ?? [],
    };

    /// <summary>A table as rows of field to value, in the model's field order.</summary>
    private sealed class Rows
    {
        public required string Name;
        public required List<string> Fields;
        public required List<string> Units;
        public required List<Dictionary<string, string>> List;
        public string Get(Dictionary<string, string> r, string f) => r.GetValueOrDefault(f) ?? "";
        public ModelTable ToTable() => new(Name, Fields, Units, List.Select(r => Fields.Select(f => r.GetValueOrDefault(f) ?? "").ToList()).ToList());
    }

    private static Rows RowsOf(ModelTable t) => new()
    {
        Name = t.Name, Fields = t.Fields.ToList(), Units = t.Units.Concat(Enumerable.Repeat("", Math.Max(0, t.Fields.Count - t.Units.Count))).ToList(),
        List = t.Rows.Select(r => t.Fields.Select((f, i) => (f, v: i < r.Count ? r[i] ?? "" : "")).GroupBy(p => p.f, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().v.Trim(), StringComparer.OrdinalIgnoreCase)).Where(r => r.Values.Any(v => v.Length > 0)).ToList(),
    };

    private static string Key(Rows t, Dictionary<string, string> r, string[] keys) => string.Join("\u0001", keys.Select(k => t.Get(r, k).ToUpperInvariant()));

    private static double? Num(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
    private static string Txt(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>
    /// The file's tables added to the model's, by the options: each table the file has comes back whole (the model's
    /// rows and the file's by the rules), with the model's tables the rules changed, for <see cref="ModelTables.Import"/>.
    /// What was done to the rows is said in <paramref name="notes"/>.
    /// </summary>
    public static List<ModelTable> Merge(StructuralModel model, IReadOnlyList<ModelTable> file, Options o, List<string> notes)
    {
        var mine = ModelTables.Export(model).ToDictionary(t => t.Name, RowsOf, StringComparer.OrdinalIgnoreCase);
        var theirs = new Dictionary<string, Rows>(StringComparer.OrdinalIgnoreCase);
        var unknown = new List<ModelTable>();
        foreach (var t in file)
        {
            var name = KnownName(t.Name);
            if (name is null) { unknown.Add(t); continue; }
            if (theirs.ContainsKey(name)) { notes.Add($"'{name}' is in the file twice; the first was read."); continue; }
            var rows = RowsOf(t with { Name = name });
            if (!mine.TryGetValue(name, out var m)) mine[name] = m = new Rows { Name = name, Fields = rows.Fields.ToList(), Units = rows.Fields.Select(_ => "").ToList(), List = [] };
            InModelUnits(rows, m);
            theirs[name] = rows;
        }
        var touched = new HashSet<string>(theirs.Keys, StringComparer.OrdinalIgnoreCase);

        // Items with the same name in one DB table: the later one overwrites the earlier, or is ignored.
        foreach (var t in theirs.Values)
        {
            var keys = KeysOf(t.Name);
            if (keys.Length == 0 || t.Name == ModelTables.Combos) continue;
            var seen = new Dictionary<string, int>();
            var list = new List<Dictionary<string, string>>();
            var dropped = 0;
            foreach (var r in t.List)
            {
                var k = Key(t, r, keys);
                if (seen.TryGetValue(k, out var at)) { if (o.OverwriteInTable) list[at] = r; dropped++; continue; }
                seen[k] = list.Count; list.Add(r);
            }
            if (dropped > 0) notes.Add($"{t.Name}: {dropped} row{(dropped == 1 ? "" : "s")} named twice in the file, the {(o.OverwriteInTable ? "later one kept" : "first one kept")}.");
            t.List = list;
        }

        // Coordinate Transformation: the rotation about Z first, then the offsets.
        if (theirs.TryGetValue(ModelTables.Points, out var pts) && (o.RotationZ != 0 || o.DX != 0 || o.DY != 0))
        {
            var (c, s) = (Math.Cos(o.RotationZ * Math.PI / 180), Math.Sin(o.RotationZ * Math.PI / 180));
            foreach (var r in pts.List)
                if (Num(pts.Get(r, "X")) is { } x && Num(pts.Get(r, "Y")) is { } y)
                { r["X"] = Txt(Clean(x * c - y * s + o.DX)); r["Y"] = Txt(Clean(x * s + y * c + o.DY)); }
        }
        if (theirs.TryGetValue(ModelTables.Grids, out var grids) && (o.RotationZ != 0 || o.DX != 0 || o.DY != 0))
        {
            if (o.RotationZ != 0) { notes.Add($"{ModelTables.Grids}: the file's grid lines were left out, as a rotated grid line is no longer along X or Y."); grids.List.Clear(); }
            else foreach (var r in grids.List)
                    if (Num(grids.Get(r, "Ordinate")) is { } v) r["Ordinate"] = Txt(Clean(v + (grids.Get(r, "LineType").StartsWith("Y", StringComparison.OrdinalIgnoreCase) ? o.DY : o.DX)));
        }
        if (o.DZ != 0) notes.Add("The Global Z Coord Offset was not applied: the model places joints by story, so the file's objects stay on the stories it names.");

        // The base is one row: the file's takes the model's place only when other items replace.
        if (theirs.TryGetValue(ModelTables.Base, out var bs))
        {
            if (o.OtherSameName == "replace" && bs.List.Count > 0) { mine[ModelTables.Base].List.Clear(); bs.List = [bs.List[0]]; }
            else if (bs.List.Count > 0) { bs.List.Clear(); notes.Add($"{ModelTables.Base}: the model's base was kept."); }
        }

        // Other items with a name the model has: replace, ignore, or add under a new name (with the file's rows that use it).
        var renames = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var keepMine = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase); // per table: keys where the model's rows stay
        foreach (var t in theirs.Values.Where(t => KindOf(t.Name) == Kind.Other))
        {
            var keys = KeysOf(t.Name);
            if (keys.Length == 0) continue;
            var m = mine[t.Name];
            var have = m.List.Select(r => Key(m, r, keys)).ToHashSet();
            var taken = m.List.Concat(t.List).Select(r => m.Get(r, keys[^1])).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var stay = keepMine[t.Name] = [];
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var named = 0;
            foreach (var r in t.List.ToList())
            {
                var k = Key(t, r, keys);
                if (!have.Contains(k)) continue;
                named++;
                var how = o.OtherSameName;
                // A story or the base is placed by its elevation, so it is never added twice under another name.
                if (how == "rename" && t.Name is ModelTables.Stories or ModelTables.Base) how = "ignore";
                if (how == "replace") continue;
                if (how == "rename")
                {
                    var old = t.Get(r, keys[^1]);
                    if (!map.TryGetValue(old, out var now)) { now = Free(old, taken, "_"); map[old] = now; taken.Add(now); }
                    r[keys[^1]] = now;
                }
                else stay.Add(k);
            }
            if (o.OtherSameName == "ignore" || t.Name is ModelTables.Stories or ModelTables.Base) t.List.RemoveAll(r => stay.Contains(Key(t, r, keys)));
            if (map.Count > 0) renames[t.Name] = map;
            if (named > 0) notes.Add($"{t.Name}: {named} row{(named == 1 ? "" : "s")} with a name the model has, {Said(o.OtherSameName == "rename" && t.Name is ModelTables.Stories or ModelTables.Base ? "ignore" : o.OtherSameName)}.");
        }
        // The file's rows that name a renamed item name it by its new name.
        void Rename(string table, string field, params string[] from)
        {
            if (!theirs.TryGetValue(table, out var t)) return;
            foreach (var src in from)
                if (renames.TryGetValue(src, out var map))
                    foreach (var r in t.List) if (map.TryGetValue(t.Get(r, field), out var now)) r[field] = now;
        }
        Rename(ModelTables.Rectangular, "Material", ModelTables.Concrete);
        Rename(ModelTables.Slabs, "Material", ModelTables.Concrete);
        Rename(ModelTables.Walls, "Material", ModelTables.Concrete);
        Rename(ModelTables.FrameSections, "Section", ModelTables.Rectangular);
        Rename(ModelTables.AreaSections, "Section", ModelTables.Slabs, ModelTables.Walls);
        foreach (var load in new[] { ModelTables.FrameLoads, ModelTables.AreaLoads, ModelTables.JointLoads }) Rename(load, "LoadPattern", ModelTables.Patterns);
        Rename(ModelTables.Combos, "LoadName", ModelTables.Patterns, ModelTables.Combos);
        foreach (var x in theirs.Keys.Where(n => !ModelTables.Names.Contains(n) && KeysOf(n) is ["Material"])) Rename(x, "Material", ModelTables.Concrete);

        // Joints: the same place first (the file's joint becomes the model's), then the same name.
        var jointMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var jointAt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // file label -> location rule, for its assignments and loads
        var jointDrop = new HashSet<string>(StringComparer.OrdinalIgnoreCase);              // file labels ignored by name
        if (theirs.TryGetValue(ModelTables.Points, out pts))
        {
            var m = mine[ModelTables.Points];
            var taken = m.List.Concat(pts.List).Select(r => m.Get(r, "Label")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var byName = m.List.ToDictionary(r => m.Get(r, "Label"), StringComparer.OrdinalIgnoreCase);
            int located = 0, named = 0;
            foreach (var r in pts.List.ToList())
            {
                var label = pts.Get(r, "Label");
                if (o.JointsSameLocation != "allow" && (byName.TryGetValue(label, out var own) && own.Count > 0 && Same(m, own, pts, r, "X", "Y", "Below") ? own : m.List.FirstOrDefault(x => x.Count > 0 && Same(m, x, pts, r, "X", "Y", "Below"))) is { } at)
                {
                    jointMap[label] = m.Get(at, "Label"); jointAt[m.Get(at, "Label")] = o.JointsSameLocation; pts.List.Remove(r); located++;
                    continue;
                }
                if (!byName.ContainsKey(label)) continue;
                named++;
                switch (o.ObjectsSameName)
                {
                    case "replace": byName[label].Clear(); break; // the model's row goes; the file's takes its place
                    case "ignore": pts.List.Remove(r); jointDrop.Add(label); break;
                    default: var now = Free(label, taken, ""); taken.Add(now); jointMap[label] = now; r["Label"] = now; break;
                }
            }
            m.List.RemoveAll(x => x.Count == 0);
            if (located > 0) notes.Add($"{ModelTables.Points}: {located} joint{(located == 1 ? "" : "s")} at the place of one of the model's, {Said(o.JointsSameLocation)}.");
            if (named > 0) notes.Add($"{ModelTables.Points}: {named} joint{(named == 1 ? "" : "s")} with a label the model has, {Said(o.ObjectsSameName)}.");
        }
        void MapJoints(Rows t, string field, bool list)
        {
            foreach (var r in t.List)
            {
                var v = t.Get(r, field);
                r[field] = list ? string.Join(" ", v.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => jointMap.GetValueOrDefault(p) ?? p)) : jointMap.GetValueOrDefault(v) ?? v;
            }
        }
        if (theirs.TryGetValue(ModelTables.Frames, out var fr)) MapJoints(fr, "PointI", false);
        if (fr is not null) MapJoints(fr, "PointJ", false);
        if (theirs.TryGetValue(ModelTables.Areas, out var ar)) MapJoints(ar, "Points", true);

        // Frames and areas: the same place (the same joints) first, then the same name.
        var objMap = new Dictionary<Kind, Dictionary<string, string>> { [Kind.Frame] = new(StringComparer.OrdinalIgnoreCase), [Kind.Area] = new(StringComparer.OrdinalIgnoreCase) };
        var objAt = new Dictionary<Kind, HashSet<string>> { [Kind.Frame] = new(StringComparer.OrdinalIgnoreCase), [Kind.Area] = new(StringComparer.OrdinalIgnoreCase) };
        var objDrop = new Dictionary<Kind, HashSet<string>> { [Kind.Frame] = new(StringComparer.OrdinalIgnoreCase), [Kind.Area] = new(StringComparer.OrdinalIgnoreCase) };
        foreach (var (table, kind) in new[] { (ModelTables.Frames, Kind.Frame), (ModelTables.Areas, Kind.Area) })
        {
            if (!theirs.TryGetValue(table, out var t)) continue;
            var m = mine[table];
            var taken = m.List.Concat(t.List).Select(r => m.Get(r, "Label")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var byName = m.List.ToDictionary(r => m.Get(r, "Label"), StringComparer.OrdinalIgnoreCase);
            string Place(Rows x, Dictionary<string, string> r) => kind == Kind.Frame
                ? string.Join(" ", new[] { x.Get(r, "PointI").ToUpperInvariant(), x.Get(r, "PointJ").ToUpperInvariant() }.Order()) + "|" + (x.Get(r, "IStoriesBelow") is { Length: > 0 } b ? b : "0")
                : string.Join(" ", x.Get(r, "Points").ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).Order()) + "|" + x.Get(r, "StoriesBelow");
            // Two of the model's objects on one place (a floor and an opening over the same corners: the run copy's F238
            // and F281, every-command rerun 2026-12-15): a file object with the label of one of them is that one, so the
            // model's own tables added to it change nothing; only another label takes the first.
            var places = m.List.GroupBy(r => Place(m, r)).ToDictionary(g => g.Key, g => g.ToList());
            int located = 0, named = 0;
            foreach (var r in t.List.ToList())
            {
                var label = t.Get(r, "Label");
                if (o.ObjectsSameLocation != "allow" && places.TryGetValue(Place(t, r), out var all))
                {
                    var at = all.FirstOrDefault(x => m.Get(x, "Label").Equals(label, StringComparison.OrdinalIgnoreCase)) ?? all[0];
                    var theirsIs = m.Get(at, "Label");
                    objMap[kind][label] = theirsIs; objAt[kind].Add(theirsIs); t.List.Remove(r); located++;
                    continue;
                }
                if (!byName.ContainsKey(label)) continue;
                named++;
                switch (o.ObjectsSameName)
                {
                    case "replace": byName[label].Clear(); break;
                    case "ignore": t.List.Remove(r); objDrop[kind].Add(label); break;
                    default: var now = Free(label, taken, ""); taken.Add(now); objMap[kind][label] = now; r["Label"] = now; break;
                }
            }
            m.List.RemoveAll(x => x.Count == 0);
            if (located > 0) notes.Add($"{table}: {located} object{(located == 1 ? "" : "s")} at the place of one of the model's, {Said(o.ObjectsSameLocation)}.");
            if (named > 0) notes.Add($"{table}: {named} object{(named == 1 ? "" : "s")} with a label the model has, {Said(o.ObjectsSameName)}.");
        }

        // Assignments and loads follow their objects.
        foreach (var t in theirs.Values)
        {
            var kind = KindOf(t.Name);
            if (kind is Kind.Other or Kind.Joint or Kind.Frame or Kind.Area) continue;
            var obj = kind switch { Kind.JointAssign or Kind.JointLoad => Kind.Joint, Kind.FrameAssign or Kind.FrameLoad => Kind.Frame, _ => Kind.Area };
            var map = obj == Kind.Joint ? jointMap : objMap[obj];
            var drop = obj == Kind.Joint ? jointDrop : objDrop[obj];
            t.List.RemoveAll(r => drop.Contains(t.Get(r, "Label")));
            foreach (var r in t.List) if (map.TryGetValue(t.Get(r, "Label"), out var now)) r["Label"] = now;
            // At the place of the model's object: replace takes the file's assignments and loads there, ignore keeps the
            // model's and leaves the file's out, ignore-except-merge keeps the model's assignments and adds the file's loads.
            string? Rule(string label) => obj == Kind.Joint ? jointAt.GetValueOrDefault(label) : objAt[obj].Contains(label) ? o.ObjectsSameLocation : null;
            var m = mine[t.Name];
            var load = kind is Kind.JointLoad or Kind.FrameLoad or Kind.AreaLoad;
            var at = t.List.Where(r => Rule(t.Get(r, "Label")) is not null).ToList();
            foreach (var r in at)
            {
                var rule = Rule(t.Get(r, "Label"))!;
                bool SameObject(Dictionary<string, string> x) => m.Get(x, "Story").Equals(t.Get(r, "Story"), StringComparison.OrdinalIgnoreCase) && m.Get(x, "Label").Equals(t.Get(r, "Label"), StringComparison.OrdinalIgnoreCase);
                if (rule == "ignore" || (rule == "merge" && !load)) { if (m.List.Any(SameObject)) t.List.Remove(r); }
                else if (rule == "replace" && load) m.List.RemoveAll(x => SameObject(x) && m.Get(x, "LoadPattern").Equals(t.Get(r, "LoadPattern"), StringComparison.OrdinalIgnoreCase));
            }
        }

        // The rows put together: the model's, then the file's (a file row with a key the model has takes its place).
        var result = new List<ModelTable>();
        foreach (var name in mine.Keys.ToList())
        {
            var m = mine[name];
            if (!theirs.TryGetValue(name, out var t))
            {
                if (TableChanged(model, name, m)) result.Add(m.ToTable());
                continue;
            }
            foreach (var f in t.Fields.Where(f => !m.Fields.Contains(f, StringComparer.OrdinalIgnoreCase))) { m.Fields.Add(f); m.Units.Add(""); }
            var keys = KeysOf(name);
            if (name == ModelTables.Combos)
            {
                var names = t.List.Select(r => t.Get(r, "Name")).Where(n => n.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
                m.List.RemoveAll(r => names.Contains(m.Get(r, "Name")) && !(keepMine.GetValueOrDefault(name)?.Contains(Key(m, r, keys)) ?? false));
                t.List.RemoveAll(r => keepMine.GetValueOrDefault(name)?.Contains(Key(t, r, keys)) ?? false);
                m.List.AddRange(t.List);
            }
            else if (keys.Length > 0)
            {
                var index = m.List.Select((r, i) => (k: Key(m, r, keys), i)).GroupBy(x => x.k).ToDictionary(g => g.Key, g => g.First().i);
                foreach (var r in t.List)
                    if (index.TryGetValue(Key(t, r, keys), out var i)) m.List[i] = r; else { index[Key(t, r, keys)] = m.List.Count; m.List.Add(r); }
            }
            else m.List.AddRange(t.List);
            if (name == ModelTables.Stories) StoriesInOrder(m, mine.GetValueOrDefault(ModelTables.Base), notes);
            result.Add(m.ToTable());
        }
        // Definitions before what uses them, as ModelTables.Import reads them.
        result = result.OrderBy(t => Array.IndexOf(ModelTables.Names, t.Name) is var i && i >= 0 ? i : ModelTables.Names.Length).ToList();
        result.AddRange(unknown);
        return result;
    }

    // The model's table as the merge left it differs from the model's own (a row the file replaced in place of it).
    private static bool TableChanged(StructuralModel model, string name, Rows m) =>
        ModelTables.Export(model, [name]).FirstOrDefault() is not { } t || t.Rows.Count != m.List.Count;

    /// <summary>Stories by elevation, top first, each height from the story below (a story the file adds goes in its place).</summary>
    private static void StoriesInOrder(Rows stories, Rows? bases, List<string> notes)
    {
        if (stories.List.Any(r => Num(stories.Get(r, "Elevation")) is null))
        {
            notes.Add($"{ModelTables.Stories}: a story has no Elevation, so the stories stay in the order given.");
            return;
        }
        var baseElev = bases?.List.Select(r => Num(bases.Get(r, "BSElev"))).FirstOrDefault(v => v is not null) ?? 0;
        stories.List = stories.List.OrderByDescending(r => Num(stories.Get(r, "Elevation"))!.Value).ToList();
        for (var i = 0; i < stories.List.Count; i++)
        {
            var below = i + 1 < stories.List.Count ? Num(stories.Get(stories.List[i + 1], "Elevation"))!.Value : baseElev;
            stories.List[i]["Height"] = Txt(Clean(Num(stories.Get(stories.List[i], "Elevation"))!.Value - below));
        }
    }

    /// <summary>The file's numbers in the model's units, where the file gives its units (Excel's third row, XML's Units).</summary>
    private static void InModelUnits(Rows file, Rows model)
    {
        for (var i = 0; i < file.Fields.Count; i++)
        {
            var f = file.Fields[i];
            var u = file.Units[i].Trim().Trim('[', ']', '(', ')');
            var mi = model.Fields.FindIndex(x => x.Equals(f, StringComparison.OrdinalIgnoreCase));
            if (u.Length == 0 || mi < 0) continue;
            var to = model.Units[mi];
            if (to.Length == 0 || to.Equals(u, StringComparison.Ordinal)) continue;
            var a = ModelTables.UnitFactor(u) ?? throw new ArgumentException($"{file.Name}: the unit '{u}' of {f} is not one the Modeler knows (use units like kN, m, mm, kN/m², N/mm²).");
            var b = ModelTables.UnitFactor(to)!.Value;
            foreach (var r in file.List) if (Num(file.Get(r, f)) is { } v) r[f] = Txt(v * a / b);
        }
        file.Units = file.Fields.Select(f => model.Fields.FindIndex(x => x.Equals(f, StringComparison.OrdinalIgnoreCase)) is var k && k >= 0 ? model.Units[k] : "").ToList();
    }

    private static bool Same(Rows a, Dictionary<string, string> x, Rows b, Dictionary<string, string> y, params string[] fields) =>
        fields.All(f => (Num(a.Get(x, f)) ?? 0) is var p && (Num(b.Get(y, f)) ?? 0) is var q && Math.Abs(p - q) <= 1e-6 * Math.Max(1, Math.Max(Math.Abs(p), Math.Abs(q))));

    // A coordinate that rounding leaves a hair off a whole number (0.30000000000000004) is the number.
    private static double Clean(double v) => Math.Abs(v - Math.Round(v, 9)) < 1e-12 ? Math.Round(v, 9) : v;

    /// <summary>A name the model and the file have not got: the label's letters with the next number (B12 -> B13), or
    /// the name with _1, _2 for a definition.</summary>
    private static string Free(string name, HashSet<string> taken, string sep)
    {
        if (sep.Length == 0)
        {
            var head = new string(name.TakeWhile(c => !char.IsDigit(c)).ToArray());
            var n = taken.Select(t => t.StartsWith(head, StringComparison.OrdinalIgnoreCase) && int.TryParse(t[head.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var k) ? k : 0).DefaultIfEmpty(0).Max();
            for (var k = n + 1; ; k++) if (!taken.Contains(head + k.ToString(CultureInfo.InvariantCulture))) return head + k.ToString(CultureInfo.InvariantCulture);
        }
        for (var k = 1; ; k++) if (!taken.Contains(name + sep + k.ToString(CultureInfo.InvariantCulture))) return name + sep + k.ToString(CultureInfo.InvariantCulture);
    }

    private static string Said(string rule) => rule switch
    {
        "replace" => "the file's replaced the model's", "ignore" => "the model's kept and the file's left out",
        "rename" => "the file's added under new names", "merge" => "the model's kept, the file's loads added to it", _ => "both kept",
    };
}
