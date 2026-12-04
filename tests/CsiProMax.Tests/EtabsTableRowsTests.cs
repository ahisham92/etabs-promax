using System.Globalization;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;

/// <summary>
/// EtabsTableRows: the Engine's model as rows of ETABS 23.2's editable tables, for saving into the model open in ETABS
/// through its tables (Ahmed 2026-12-04: no second licence, no loss).
///
/// The first test always runs: it finds a template model's objects by place in connectivity tables built the way ETABS
/// lays them out. The second runs where ETABS 23.2's own table dump is at hand (CPM_ETABS_TABLES, the folder with
/// etabs23-editable-fields.txt, csv/etabs23/&lt;model&gt;/*.csv and &lt;model&gt;.e2k from the same ETABS): every row
/// EtabsTableRows gives must match ETABS's own row field by field. The engineers' models stay out of this public repo.
/// </summary>
static class EtabsTableRowsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("etabs table rows: objects are found by place in the open model's connectivity tables", () =>
        {
            var m = E2kReader.Read(E2kWriter.Write(Templates.ConcreteFrame("T", [6, 6], [5], 2, 3)));
            var open = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
            var id = 100;
            var pointName = new Dictionary<string, string>();
            string Pt(Xyz p)
            {
                var key = $"{Math.Round(p.X, 3)}|{Math.Round(p.Y, 3)}|{Math.Round(p.Z, 3)}";
                if (pointName.TryGetValue(key, out var u)) return u;
                u = (id++).ToString(CultureInfo.InvariantCulture);
                pointName[key] = u;
                (open.TryGetValue("Point Object Connectivity", out var rows) ? rows : open["Point Object Connectivity"] = []).Add(new()
                {
                    ["UniqueName"] = u, ["X"] = E2kText.Number(p.X), ["Y"] = E2kText.Number(p.Y), ["Z"] = E2kText.Number(p.Z),
                });
                return u;
            }
            foreach (var f in Physical.Frames(m))
                (open.TryGetValue("Beam Object Connectivity", out var rows) ? rows : open["Beam Object Connectivity"] = []).Add(new()
                {
                    ["UniqueName"] = (id++).ToString(CultureInfo.InvariantCulture), ["UniquePtI"] = Pt(f.J), ["UniquePtJ"] = Pt(f.I),
                });
            foreach (var a in Physical.Areas(m))
            {
                var row = new Dictionary<string, string> { ["UniqueName"] = (id++).ToString(CultureInfo.InvariantCulture) };
                var i = 1;
                foreach (var c in a.Corners.Reverse()) row["UniquePt" + i++] = Pt(c);
                (open.TryGetValue("Floor Object Connectivity", out var rows) ? rows : open["Floor Object Connectivity"] = []).Add(row);
            }
            var names = EtabsTableRows.UniqueNames(m, open);
            Check(names.Frames.Count == Physical.Frames(m).Count(), $"frames found: {names.Frames.Count} of {Physical.Frames(m).Count()}");
            Check(names.Areas.Count == Physical.Areas(m).Count(), $"areas found: {names.Areas.Count} of {Physical.Areas(m).Count()}");
            var rows2 = EtabsTableRows.Of(m, names);
            Check(rows2.TryGetValue("Frame Assignments - Section Properties", out var sect) && sect.Count == names.Frames.Count, "every frame has its section row");
            Check(rows2.ContainsKey("Joint Assignments - Restraints"), "the supports have their restraint rows");
        });

        yield return ("etabs table rows: every row matches ETABS 23.2's own table rows of the same model (CPM_ETABS_TABLES)", () =>
        {
            var root = Environment.GetEnvironmentVariable("CPM_ETABS_TABLES");
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
            var report = Compare(root);
            var bad = report.Where(r => r.StartsWith("DIFF", StringComparison.Ordinal)).ToList();
            if (Environment.GetEnvironmentVariable("CPM_ETABS_TABLES_REPORT") is { Length: > 0 } file) File.WriteAllLines(file, report);
            Check(bad.Count == 0, $"{bad.Count} differences:\n" + string.Join("\n", bad.Take(40)));
        });
    }

    /// <summary>Compares EtabsTableRows with ETABS's own CSV rows of each model under the dump folder.</summary>
    static List<string> Compare(string root)
    {
        // Field names (the CSV headers) to field keys, per table, from ETABS's own GetAllFieldsInTable.
        var keyOf = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in File.ReadLines(Path.Combine(root, "etabs23-editable-fields.txt")))
        {
            var p = line.Split(" | ");
            if (p.Length < 3) continue;
            if (!keyOf.TryGetValue(p[0], out var map)) keyOf[p[0]] = map = new(StringComparer.Ordinal);
            map.TryAdd(p[2], p[1]);
        }
        var report = new List<string>();
        foreach (var dir in Directory.GetDirectories(Path.Combine(root, "csv", "etabs23")))
        {
            var model = Path.GetFileName(dir);
            var e2k = Directory.GetFiles(root, "*.e2k", SearchOption.AllDirectories)
                .FirstOrDefault(f => model.StartsWith(Path.GetFileNameWithoutExtension(f)[..Math.Min(5, Path.GetFileNameWithoutExtension(f).Length)], StringComparison.OrdinalIgnoreCase));
            if (e2k is null) { report.Add($"SKIP {model}: no .e2k"); continue; }
            var open = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
            foreach (var csv in Directory.GetFiles(dir, "*.csv"))
            {
                var table = Path.GetFileNameWithoutExtension(csv);
                var lines = Csv(File.ReadAllText(csv));
                if (lines.Count == 0) continue;
                var map = keyOf.GetValueOrDefault(table);
                var head = lines[0].Select(h => map?.GetValueOrDefault(h) ?? h).ToList();
                open[table] = lines.Skip(1).Select(l => head.Zip(l).GroupBy(x => x.First).ToDictionary(g => g.Key, g => g.First().Second)).ToList();
            }
            var m = E2kReader.Read(File.ReadAllText(e2k));
            var names = EtabsTableRows.UniqueNames(m, open);
            foreach (var f in Physical.Frames(m).Where(f => !names.Frames.ContainsKey((f.Label, f.Story))).Take(15)) report.Add($"lost frame {f.Label} {f.Story} {f.I} {f.J}");
            foreach (var a in Physical.Areas(m).Where(a => !names.Areas.ContainsKey((a.Label, a.Story))).Take(15)) report.Add($"lost area {a.Label} {a.Story} {string.Join(" ", a.Corners)}");
            report.Add($"{model}: points {names.Points.Count}, frames {names.Frames.Count} of {Physical.Frames(m).Count()}, areas {names.Areas.Count} of {Physical.Areas(m).Count()}");
            foreach (var (table, rows) in EtabsTableRows.Of(m, names))
            {
                if (!open.TryGetValue(table, out var theirs)) { report.Add($"DIFF {model} / {table}: ETABS has no rows in this table"); continue; }
                // ETABS 23.2 itself gave 1 row of P0155's 15 load patterns in its editable table (the dump of 2026-12-04, 0
                // failed calls): the save has to tell a new pattern from one the table hides by the program's own list.
                var hidden = table.Equals("Load Pattern Definitions", StringComparison.OrdinalIgnoreCase) && theirs.Count < m.LoadPatterns.Count(p => !p.Name.StartsWith('~'));
                var idKey = rows[0].ContainsKey("UniqueName") ? "UniqueName" : rows[0].ContainsKey("Name") ? "Name" : "Material";
                // Load rows are one per object and pattern.
                string Id(Dictionary<string, string> r) => r.GetValueOrDefault(idKey, "") + (r.TryGetValue("LoadPattern", out var lp) ? "|" + lp : "");
                var byId = theirs.GroupBy(Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
                var same = 0;
                foreach (var r in rows)
                {
                    if (!byId.TryGetValue(Id(r), out var t)) { report.Add($"{(hidden ? "hid " : "DIFF")} {model} / {table} / {Id(r)}: no such row in ETABS"); continue; }
                    var diffs = r.Where(kv => !Same(kv.Value, t.GetValueOrDefault(kv.Key))).Select(kv => $"{kv.Key} ours '{kv.Value}' ETABS '{t.GetValueOrDefault(kv.Key)}'").ToList();
                    if (diffs.Count > 0) report.Add($"DIFF {model} / {table} / {Id(r)}: " + string.Join("; ", diffs));
                    else same++;
                }
                report.Add($"ok   {model} / {table}: {same} of {rows.Count} rows match; ETABS has {theirs.Count}");
            }
        }
        return report;
    }

    static bool Same(string ours, string? theirs)
    {
        if (theirs is null) return false;
        if (string.Equals(ours, theirs, StringComparison.Ordinal)) return true;
        if (double.TryParse(ours, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && double.TryParse(theirs, NumberStyles.Float, CultureInfo.InvariantCulture, out var b))
            return a == b || Math.Abs(a - b) <= 1e-9 * Math.Max(Math.Abs(a), Math.Abs(b)) || (a.ToString("G9", CultureInfo.InvariantCulture) == b.ToString("G9", CultureInfo.InvariantCulture));
        return false;
    }

    /// <summary>RFC 4180 CSV: quoted fields may hold commas, quotes and line breaks.</summary>
    static List<List<string>> Csv(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new System.Text.StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else cell.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(cell.ToString()); cell.Clear();
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                row = [];
            }
            else cell.Append(c);
        }
        if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add(row); }
        return rows;
    }
}
