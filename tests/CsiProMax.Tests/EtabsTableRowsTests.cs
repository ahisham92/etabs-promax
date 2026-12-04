using System.Globalization;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.S2k;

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

        yield return ("etabs table rows: an area of more than four corners is found from its rows joined (the program writes four corners a row)", () =>
        {
            var m = E2kReader.Read(string.Join("\n",
                "$ STORIES - IN SEQUENCE FROM TOP", "  STORY \"S1\" HEIGHT 3", "  STORY \"Base\" ELEV 0",
                "$ POINT COORDINATES", "  POINT \"1\" 0 0", "  POINT \"2\" 6 0", "  POINT \"3\" 6 4", "  POINT \"4\" 3 6", "  POINT \"5\" 0 4",
                "$ AREA CONNECTIVITIES", "  AREA \"F1\" FLOOR 5 \"1\" \"2\" \"3\" \"4\" \"5\" 0 0 0 0 0",
                "$ AREA ASSIGNS", "  AREAASSIGN \"F1\" \"S1\" SECTION \"Slab1\"", ""));
            var points = new List<Dictionary<string, string>>();
            var at = new[] { (0, 0), (6, 0), (6, 4), (3, 6), (0, 4) };
            for (var i = 0; i < at.Length; i++)
                points.Add(new() { ["UniqueName"] = (i + 1).ToString(CultureInfo.InvariantCulture), ["X"] = E2kText.Number(at[i].Item1), ["Y"] = E2kText.Number(at[i].Item2), ["Z"] = "3" });
            var open = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase)
            {
                ["Point Object Connectivity"] = points,
                // As A36-Part4's floor 117: the name again on the next row, with the next corners and no GUID.
                ["Floor Object Connectivity"] =
                [
                    new() { ["UniqueName"] = "9", ["UniquePt1"] = "1", ["UniquePt2"] = "2", ["UniquePt3"] = "3", ["UniquePt4"] = "4", ["GUID"] = "g" },
                    new() { ["UniqueName"] = "9", ["UniquePt1"] = "5", ["UniquePt2"] = "", ["UniquePt3"] = "", ["UniquePt4"] = "", ["GUID"] = "" },
                ],
            };
            var names = EtabsTableRows.UniqueNames(m, open);
            Check(names.Areas.TryGetValue(("F1", "S1"), out var u) && u == "9", "the five-corner floor is found: " + string.Join(", ", names.Areas));
        });

        yield return ("etabs table rows: an opening is found in the Null Area table, its section is None, and a floor with no diaphragm has a None row", () =>
        {
            // As P0155's 51 openings: AREA "A1" AREA 4 ... and AREAASSIGN "A1" "B02" OPENING "Yes", which ETABS 23.2
            // lists as section "None" with the floors' temperature loads.
            var m = E2kReader.Read(string.Join("\n",
                "$ STORIES - IN SEQUENCE FROM TOP", "  STORY \"S1\" HEIGHT 3", "  STORY \"Base\" ELEV 0",
                "$ POINT COORDINATES", "  POINT \"1\" 0 0", "  POINT \"2\" 6 0", "  POINT \"3\" 6 4", "  POINT \"4\" 0 4",
                "$ AREA CONNECTIVITIES", "  AREA \"F1\" FLOOR 4 \"1\" \"2\" \"3\" \"4\" 0 0 0 0", "  AREA \"A1\" AREA 4 \"1\" \"2\" \"3\" \"4\" 0 0 0 0",
                "$ AREA ASSIGNS", "  AREAASSIGN \"F1\" \"S1\" SECTION \"Slab1\"", "  AREAASSIGN \"A1\" \"S1\" OPENING \"Yes\"",
                "$ AREA OBJECT LOADS", "  AREALOAD \"A1\" \"S1\" TYPE \"TEMP\" LC \"T\" T 22", ""));
            var points = new List<Dictionary<string, string>>();
            var at = new[] { (0, 0), (6, 0), (6, 4), (0, 4) };
            for (var i = 0; i < at.Length; i++)
                points.Add(new() { ["UniqueName"] = (i + 1).ToString(CultureInfo.InvariantCulture), ["X"] = E2kText.Number(at[i].Item1), ["Y"] = E2kText.Number(at[i].Item2), ["Z"] = "3" });
            var corners = new Dictionary<string, string> { ["UniquePt1"] = "1", ["UniquePt2"] = "2", ["UniquePt3"] = "3", ["UniquePt4"] = "4" };
            var open = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase)
            {
                ["Point Object Connectivity"] = points,
                ["Floor Object Connectivity"] = [new(corners) { ["UniqueName"] = "7" }],
                ["Null Area Object Connectivity"] = [new(corners) { ["UniqueName"] = "8" }],
            };
            var names = EtabsTableRows.UniqueNames(m, open);
            Check(names.Areas.TryGetValue(("A1", "S1"), out var u) && u == "8", "the opening is found: " + string.Join(", ", names.Areas));
            var rows = EtabsTableRows.Of(m, names);
            var sections = rows["Area Assignments - Section Properties"];
            Check(sections.Any(r => r["UniqueName"] == "8" && r["SectProp"] == "None"), "the opening's section is None: " + string.Join("; ", sections.Select(r => string.Join(",", r))));
            Check(rows["Area Load Assignments - Temperature"].Any(r => r["UniqueName"] == "8"), "the opening's temperature load has its row");
            var diaphragms = rows["Area Assignments - Diaphragms"];
            Check(diaphragms.Any(r => r["UniqueName"] == "7" && r["Diaphragm"] == "None"), "the floor with no diaphragm has a None row");
            Check(!diaphragms.Any(r => r["UniqueName"] == "8"), "the opening's diaphragm is not in the .e2k, so it has no row");
        });

        yield return ("material edits: a changed fc and modulus win over the rows kept from the file, in SAP2000's .s2k and ETABS's table rows", () =>
        {
            // The live-link thread on Ahmed's SAP2000 model, 2026-12-04: define_material changed E1 but "03b - Concrete Data"
            // kept the file's old Fc.
            var m = S2kReader.Read(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", "sap2000-test-frame.s2k"))).Model;
            Check(m.Materials.Find(x => x.Name == "C30/37")?.Tables?.ContainsKey("Concrete Data") == true, "the sample keeps SAP2000's Concrete Data row");
            var link = new CsiProMax.Assistant.Etabs.OfflineEtabs(m);
            CsiProMax.Assistant.Tools.HandTools.All.Single(t => t.Name == "define_material")
                .Run(System.Text.Json.JsonDocument.Parse("""{"name":"C30/37","was":"C30/37","fc":45000,"elastic_modulus":34000000}""").RootElement, link);
            var text = CsiProMax.S2k.S2kWriter.Write(link.Model).Text;
            var concrete = text.Split('\n').First(l => l.Contains("Material=C30/37") && l.Contains("Fc="));
            Check(concrete.Contains("Fc=45000 "), "SAP2000's Concrete Data has the new Fc: " + concrete.Trim());
            var basic = text.Split('\n').First(l => l.Contains("Material=C30/37") && l.Contains("E1="));
            Check(basic.Contains("E1=34000000 "), "SAP2000's Basic Mechanical Properties has the new E1: " + basic.Trim());
            var rows = ProgramTables.MaterialRows(link.Model);
            foreach (var (table, field, want) in new[] { ("Material Properties - Concrete Data", "Fc", 45000.0), ("Material Properties - Basic Mechanical Properties", "E1", 34000000.0) })
                if (rows.TryGetValue(table, out var list) && list.Find(r => r["Material"] == "C30/37") is { } r && r.TryGetValue(field, out var v))
                    Check(E2kText.TryNumber(v, out var d) && d == want, $"ETABS's {table} row: {field} {v}, not {want}");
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

        yield return ("etabs table rows: the .edb read without the program gives ETABS 23.2's own table rows of the same file (CPM_ETABS_TABLES)", () =>
        {
            // The .edb copies the tables were read from sit beside the CSVs (models/etabs23). Every row the .edb's model
            // gives must match ETABS's own; a table the reader does not reach yet gives no rows, and is listed in the report.
            var root = Environment.GetEnvironmentVariable("CPM_ETABS_TABLES");
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
            var report = Compare(root, fromEdb: true);
            var bad = report.Where(r => r.StartsWith("DIFF", StringComparison.Ordinal)).ToList();
            if (Environment.GetEnvironmentVariable("CPM_ETABS_TABLES_REPORT") is { Length: > 0 } file) File.WriteAllLines(Path.ChangeExtension(file, ".edb.txt"), report);
            Check(bad.Count == 0, $"{bad.Count} differences:\n" + string.Join("\n", bad.Take(40)));
        });
    }

    /// <summary>Compares EtabsTableRows (of the .e2k's model, or of the .edb's model read without the program when
    /// <paramref name="fromEdb"/>) with ETABS's own CSV rows of each model under the dump folder.</summary>
    static List<string> Compare(string root, bool fromEdb = false)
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
        var completeIn = new List<HashSet<string>>();
        var tablesIn = new List<HashSet<string>>();
        foreach (var dir in Directory.GetDirectories(Path.Combine(root, "csv", "etabs23")))
        {
            var model = Path.GetFileName(dir);
            var e2k = Directory.GetFiles(root, fromEdb ? "*.edb" : "*.e2k", new EnumerationOptions { RecurseSubdirectories = true, MatchCasing = MatchCasing.CaseInsensitive })
                .FirstOrDefault(f => model.StartsWith(Path.GetFileNameWithoutExtension(f)[..Math.Min(5, Path.GetFileNameWithoutExtension(f).Length)], StringComparison.OrdinalIgnoreCase));
            if (e2k is null) { report.Add($"SKIP {model}: no {(fromEdb ? ".edb" : ".e2k")}"); continue; }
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
            var m = fromEdb ? CsiProMax.ProgramFiles.EdbModel.Read(CsiProMax.ProgramFiles.ProgramFile.Read(e2k)) : E2kReader.Read(File.ReadAllText(e2k));
            var names = EtabsTableRows.UniqueNames(m, open);
            foreach (var f in Physical.Frames(m).Where(f => !names.Frames.ContainsKey((f.Label, f.Story))).Take(15)) report.Add($"lost frame {f.Label} {f.Story} {f.I} {f.J}");
            foreach (var a in Physical.Areas(m).Where(a => !names.Areas.ContainsKey((a.Label, a.Story))).Take(15)) report.Add($"lost area {a.Label} {a.Story} {string.Join(" ", a.Corners)}");
            report.Add($"{model}: points {names.Points.Count}, frames {names.Frames.Count} of {Physical.Frames(m).Count()}, areas {names.Areas.Count} of {Physical.Areas(m).Count()}");
            var complete = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var given = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            tablesIn.Add(open.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase));
            foreach (var (table, rows) in EtabsTableRows.Of(m, names))
            {
                given.Add(table);
                if (!open.TryGetValue(table, out var theirs)) { report.Add($"DIFF {model} / {table}: ETABS has no rows in this table"); continue; }
                // ETABS 23.2's editable load pattern table lists only the patterns selected for display: the dump of 2026-12-04
                // did not select them all first and got 1 of P0155's 15. The live read selects every one first.
                var hidden = table.Equals("Load Pattern Definitions", StringComparison.OrdinalIgnoreCase) && theirs.Count < m.LoadPatterns.Count(p => !p.Name.StartsWith('~'));
                var idKey = rows[0].ContainsKey("UniqueName") ? "UniqueName" : rows[0].ContainsKey("Name") ? "Name" : "Material";
                // Load rows are one per object and pattern.
                string Id(Dictionary<string, string> r) => r.GetValueOrDefault(idKey, "") + (r.TryGetValue("LoadPattern", out var lp) ? "|" + lp : "") + (r.TryGetValue("LoadName", out var ln) ? "|" + ln : "");
                // A name with more rows (an area's corners four a row, a function's points, a group's objects) is matched
                // row by row in order.
                var byId = theirs.GroupBy(Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => new Queue<Dictionary<string, string>>(g), StringComparer.OrdinalIgnoreCase);
                var same = 0;
                foreach (var r in rows)
                {
                    if (!byId.TryGetValue(Id(r), out var q) || q.Count == 0) { report.Add($"{(hidden ? "hid " : "DIFF")} {model} / {table} / {Id(r)}: no such row in ETABS"); continue; }
                    var t = q.Dequeue();
                    var diffs = r.Where(kv => !Same(kv.Value, t.GetValueOrDefault(kv.Key))).Select(kv => $"{kv.Key} ours '{kv.Value}' ETABS '{t.GetValueOrDefault(kv.Key)}'").ToList();
                    if (diffs.Count > 0) report.Add($"DIFF {model} / {table} / {Id(r)}: " + string.Join("; ", diffs));
                    else same++;
                }
                var leftOut = theirs.Count == 0 ? [] : theirs[0].Keys.Where(k => k != "GUID" && !rows.Any(r => r.ContainsKey(k))).ToList();
                if (same == rows.Count && rows.Count == theirs.Count) complete.Add(table);
                if (leftOut.Count > 0) report.Add($"left {model} / {table}: fields not given: {string.Join(", ", leftOut)}");
                report.Add($"ok   {model} / {table}: {same} of {rows.Count} rows match; ETABS has {theirs.Count}");
            }
            foreach (var table in open.Keys.Where(k => !given.Contains(k)).Order()) report.Add($"none {model} / {table}: not read yet ({open[table].Count} rows)");
            completeIn.Add(complete);
        }
        // A table is complete when, in every model that has it, each of ETABS's rows is given with every field equal.
        var all = completeIn.SelectMany(c => c).Distinct().Where(t => completeIn.All(c => c.Contains(t) || !tablesIn[completeIn.IndexOf(c)].Contains(t))).Order().ToList();
        report.Add($"COMPLETE {all.Count} of {tablesIn.SelectMany(x => x).Distinct().Count()} tables: " + string.Join("; ", all));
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
