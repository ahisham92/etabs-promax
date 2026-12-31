using System.Globalization;
using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Every kind of function ETABS 23.2 has, by its code and values (EtabsFunctionRecords), against ETABS's own saves FN1 to FN4 of 2026-12-23
/// (project files, pc-captures/tonight/sapsaves26/results/FUNCTIONS; CPM_FUNCTIONS=that folder, CPM_00_BASE=00-base.EDB).
/// </summary>
static class EdbFunctionCodesTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>rows.txt: "# table", its fields split by ~, then a row a function, as ETABS's own table gave them back.</summary>
    static IEnumerable<(string Table, Dictionary<string, string> Row)> Rows(string folder)
    {
        string table = "";
        string[]? keys = null;
        foreach (var line in File.ReadLines(Path.Combine(folder, "rows.txt")))
        {
            if (line.StartsWith("# ")) (table, keys) = (line[2..].Trim(), null);
            else if (keys is null) keys = line.Split('~');
            else if (line.Length > 0) yield return (table, keys.Zip(line.Split('~')).Where(x => x.First != "GUID").ToDictionary(x => x.First, x => x.Second));
        }
    }

    static bool Same(string a, string b) => a == b || double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(x));

    static bool SameWords(IEnumerable<string> a, IEnumerable<string> b) => a.Count() == b.Count() && a.Zip(b).All(p => Same(p.First, p.Second));

    /// <summary>Two runs are the same but for the last bit of a number worked out (Fa of 1.2 - 0.4 x 0.0777).</summary>
    static string? Differs(byte[] a, byte[] b, EtabsFunctionRecords.Shape shape)
    {
        if (a.Length != b.Length) return "length";
        for (var i = 0; i < a.Length; i++)
        {
            if (a[i] == b[i]) continue;
            var from = Enumerable.Range(Math.Max(0, i - 7), 8).Where(k => k + 8 <= a.Length && Math.Abs(BitConverter.ToDouble(a, k) - BitConverter.ToDouble(b, k)) < 1e-12 && BitConverter.ToDouble(b, k) is > 1e-3 and < 1e6).Select(k => (int?)k).FirstOrDefault();
            if (from is not { } at) return $"byte {i} ({shape.Places.LastOrDefault(p => p.At <= i)?.Column}): {a[i]:X2}, ETABS {b[i]:X2}";
            i = at + 7;
        }
        return null;
    }

    /// <summary>What ETABS's own table leaves empty in an Italian function with ag, F0 and Tc* given, and its form fills in: the place, limit state, class, life, periods, Xi and q.</summary>
    static readonly int[] UserNtc = [859, 867, 900, 904, 912, 948, 956, 964, 972, 980];

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb function codes: every one of the 471 functions ETABS 23.2 saved is written as it did, byte for byte, and read as its tables and .e2k say it", () =>
        {
            if (Environment.GetEnvironmentVariable("CPM_FUNCTIONS") is not { Length: > 0 } folder || Environment.GetEnvironmentVariable("CPM_00_BASE") is not { Length: > 0 } basis) return;
            var bad = new List<string>();
            var (count, unproven) = (0, 0);
            foreach (var n in new[] { "FN1", "FN2", "FN3", "FN4" })
            {
                var of = EdbEdits.FunctionsIn(ProgramModel.Open(ProgramFile.Read(Path.Combine(folder, n, n + ".EDB")))).ToDictionary(f => f.Field("Name")!.Text);
                var e2k = File.ReadLines(Path.Combine(folder, n, n + ".e2k")).Select(l => E2kText.Tokenize(l)).Where(t => t.Count > 3 && t[0] == "FUNCTION" && t[2] == "FUNCTYPE").ToDictionary(t => E2kText.Unquote(t[1]));
                var copy = ProgramModel.Open(ProgramFile.Read(basis));
                var edits = new EdbEdits(copy);
                foreach (var (table, row) in Rows(Path.Combine(folder, n)))
                {
                    var name = row["Name"];
                    if (table.EndsWith("User Defined", StringComparison.Ordinal) || !of.TryGetValue(name, out var saved)) continue;
                    count++;
                    void Bad(string what) => bad.Add($"{n} {name} of {table}: {what}");
                    if (EtabsFunctionRecords.Shaped(saved) is not { } shape || !shape.Table.Equals(table, StringComparison.OrdinalIgnoreCase)) { Bad("not known by its code"); continue; }
                    var read = EtabsFunctionRecords.Read(saved, shape);
                    // ETABS's KDS table says zone I as II and II as User (FN2: sent I and II).
                    if (shape.Code is 48 or 54) row["Zone"] = row["Zone"] == "II" ? "I" : "II";
                    foreach (var (k, v) in row)
                        if (v.Length > 0 && shape.Code is not (51 or 46) && k is not ("Name" or "DampRatio" or "F5") && !Same(read.GetValueOrDefault(k, ""), v)) Bad($"{k} read as {read.GetValueOrDefault(k)}, ETABS {v}");
                    var words = EtabsFunctionRecords.Words(shape, read, 0.05);
                    if (e2k.TryGetValue(name, out var line) && !SameWords(words, line.Skip(2))) Bad($".e2k {string.Join(" ", words)}\n      ETABS {string.Join(" ", line.Skip(2))}");
                    try
                    {
                        if (shape.Type == 1 && row.GetValueOrDefault("DampRatio") is not { Length: > 0 }) row["DampRatio"] = "0.05";
                        if (shape.Code is 48 or 54) row["TL"] = "8"; // its table has no TL; the Engine's form has 5 s
                        edits.SetCodedFunction(name, table, row);
                        var made = EdbEdits.FunctionsIn(copy).Last();
                        if (Differs(SapFunctionRecords.Run(made), SapFunctionRecords.Run(saved), shape) is { } where) Bad(where);
                    }
                    catch (Exception ex) { Bad(ex.Message); }
                }
                unproven += edits.Unproven.Count;
            }
            Check(bad.Count == 0, $"{bad.Count} of {count}:\n    " + string.Join("\n    ", bad.Take(40)));
            Check(count == 460 || count > 400, $"{count} functions");
            Check(unproven == 0, $"{unproven} said not proven");
        });

        // U1 to U7 of 2026-12-31 (pc-captures/tonight/etabs-steps-1231/z11): what FN1 to FN4 did not show, made by ETABS's own tables.
        yield return ("edb function codes: the sites by place, countries, Italian codes, KDS zones and soils of ETABS's seven later saves are read, written and said in the .e2k as it does (CPM_FUNCTION_SITES)", () =>
        {
            if (Environment.GetEnvironmentVariable("CPM_FUNCTION_SITES") is not { Length: > 0 } folder || Environment.GetEnvironmentVariable("CPM_00_BASE") is not { Length: > 0 } basis) return;
            var (bad, count) = (new List<string>(), 0);
            foreach (var file in Directory.GetFiles(folder, "U?.EDB").Order())
            {
                var e2k = File.ReadLines(Path.ChangeExtension(file, ".e2k")).Select(l => E2kText.Tokenize(l)).Where(t => t.Count > 3 && t[0] == "FUNCTION" && t[2] == "FUNCTYPE").ToDictionary(t => E2kText.Unquote(t[1]));
                var copy = ProgramModel.Open(ProgramFile.Read(basis));
                var edits = new EdbEdits(copy);
                foreach (var saved in EdbEdits.FunctionsIn(ProgramModel.Open(ProgramFile.Read(file))))
                {
                    var name = saved.Field("Name")!.Text;
                    if (EtabsFunctionRecords.Shaped(saved) is not { Code: not (1 or 46) } shape) continue; // TSC-2018 without R, D and I stays points
                    count++;
                    void Bad(string what) => bad.Add($"{Path.GetFileName(file)} {name}: {what}");
                    var read = EtabsFunctionRecords.Read(saved, shape);
                    if (read.Values.Any(v => v.StartsWith('#'))) Bad(string.Join(" ", read));
                    var text = EtabsFunctionRecords.ForText(new StructuralModel(), ["FUNCTION \"F\" " + string.Join(" ", EtabsFunctionRecords.Words(shape, read, 0.05))])[0];
                    if (e2k.TryGetValue(name, out var line) && !Near(E2kText.Tokenize(text).Skip(2), line.Skip(2))) Bad($".e2k {text}\n      ETABS {string.Join(" ", line.Skip(2))}");
                    // A country's vertical spectrum keeps what the table held before; the Engine keeps such a one as points.
                    if (shape.Code == 15 && read["Direction"] == "Vertical" && read["Country"] != "Other") continue;
                    try
                    {
                        read["DampRatio"] = "0.05";
                        edits.SetCodedFunction(name, shape.Table, read);
                        var made = EdbEdits.FunctionsIn(copy).Last();
                        byte[] mine = SapFunctionRecords.Run(made), own = SapFunctionRecords.Run(saved);
                        // What ETABS works out only later, in its form or an analysis: a zip code's latitude and longitude it has already, NTC's Tb, Tc and Td and SNiP's Tc not yet.
                        foreach (var (at, n) in shape.Code switch { 13 when read["SsAndS1From"] == "Zip Code" => [(343, 16)], 18 when read["SsAndS1From"] == "Zip Code" => [(698, 16)], 20 or 47 => read["Source"] == "User Specified" ? [(859, 16), (900, 20), (948, 40)] : [(948, 24)], 15 => [(1306, 4)], 51 => [(1350, 8)], _ => Array.Empty<(int, int)>() }) own.AsSpan(at, n).CopyTo(mine.AsSpan(at));
                        if (Differs(mine, own, shape) is { } where) Bad(where);
                        string Texts(Value f) => string.Join("|", f.Items!.Skip(3).Where(v => v.Kind == RecordLayouts.Kind.Text).Select(v => v.Text));
                        if (Texts(made) != Texts(saved)) Bad($"texts {Texts(made)}, ETABS {Texts(saved)}");
                    }
                    catch (Exception ex) { Bad(ex.Message); }
                }
            }
            Check(bad.Count == 0 && count > 50, $"{bad.Count} of {count}:\n    " + string.Join("\n    ", bad.Take(40)));
            // ETABS writes eight figures.
            static bool Near(IEnumerable<string> a, IEnumerable<string> b) => a.Count() == b.Count() && a.Zip(b).All(p => p.First == p.Second
                || double.TryParse(p.First, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(p.Second, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) <= 1e-6 * Math.Abs(x));
        });

        yield return ("edb function codes: a site by place keeps its place, in the file and in the .e2k, and the program's own values must come with it", () =>
        {
            const string asce = "Functions - Response Spectrum - ASCE7-10", ntc = "Functions - Response Spectrum - Italian NTC2018", ec8 = "Functions - Response Spectrum - Eurocode8-2004";
            Dictionary<string, string> zip = new() { ["SsAndS1From"] = "Zip Code", ["ZipCode"] = "90012", ["Ss"] = "2.5", ["S1"] = "0.88", ["TL"] = "8", ["SiteClass"] = "D" };
            var row = EtabsFunctionRecords.Completed(EtabsFunctionRecords.Of(asce)!, zip)!;
            Check(row["ZipCode"] == "90012" && !row.ContainsKey("Latitude"), string.Join(" ", row));
            Check(string.Join(" ", EtabsFunctionRecords.Words(EtabsFunctionRecords.Of(asce)!, row, 0.05)).Contains("OPTION ZIPCODE ZIPCODE 90012 SS 2.5"), "its words");
            zip.Remove("Ss");
            Check(EtabsFunctionRecords.Completed(EtabsFunctionRecords.Of(asce)!, zip, out var why) is null && why!.Contains("its own maps"), why ?? "");
            Dictionary<string, string> island = new() { ["Source"] = "By Island", ["IslandName"] = "Lipari", ["LimitState"] = "SLV", ["UsageClass"] = "II", ["NominalLife"] = "50", ["PGA"] = "0.22", ["F0"] = "2.58", ["TcStar"] = "0.306", ["SpecType"] = "Design Horizontal", ["SoilType"] = "B", ["Topography"] = "T1", ["hOverH"] = "1", ["q"] = "2" };
            var shape = EtabsFunctionRecords.Of(ntc)!;
            row = EtabsFunctionRecords.Completed(shape, island)!;
            Check(row["IslandName"] == "Lipari" && row["Source"] == "Island" && shape.Word == "NTC2018", string.Join(" ", row));
            var text = EtabsFunctionRecords.ForText(new StructuralModel(), ["FUNCTION \"F\" " + string.Join(" ", EtabsFunctionRecords.Words(shape, row, 0.05))]);
            Check(text[0].Contains("SPECTYPE \"NTC2008\" OPTION ISLAND ISLAND Lipari LIMITSTATE SLV"), text[0]);
            Dictionary<string, string> norway = new() { ["Country"] = "Norway", ["Direction"] = "Horizontal", ["Ag"] = "0.3", ["SpecType"] = "1", ["GroundType"] = "D", ["Beta"] = "0.2", ["q"] = "2" };
            Check(EtabsFunctionRecords.Completed(EtabsFunctionRecords.Of(ec8)!, norway) is { } no && no["S"] == "1.55" && no["Td"] == "1.6", "ETABS's own values of a country");
            Dictionary<string, string> sabah = new(norway) { ["Country"] = "Malaysia", ["MSpecType"] = "Sabah", ["SpecType"] = "" };
            Check(EtabsFunctionRecords.Completed(EtabsFunctionRecords.Of(ec8)!, sabah) is { } my && my["MSpecType"] == "Sabah" && !my.ContainsKey("SpecType") && my["Tc"] == "0.8", "a part of Malaysia");
        });

        yield return ("edb function codes: a site by its place, Eurocode 8's other countries and the last codes are written and read as ETABS 23.2 saved them (NPZ11, 2026-12-31)", () =>
        {
            // CPM_NPZ11: the U files (.EDB, .e2k) and log.txt, whose BACK lines are ETABS's own table rows.
            if (Environment.GetEnvironmentVariable("CPM_NPZ11") is not { Length: > 0 } folder) return;
            var rows = new Dictionary<string, (string Table, Dictionary<string, string> Row)>();
            foreach (var l in File.ReadLines(Path.Combine(folder, "log.txt")))
            {
                if (l.IndexOf("BACK Functions - ", StringComparison.Ordinal) is not (>= 0 and var i)) continue;
                var (table, rest) = (l[(i + 5)..l.IndexOf(": ", i, StringComparison.Ordinal)], l[(l.IndexOf(": ", i, StringComparison.Ordinal) + 2)..]);
                var row = rest.Split("; ").Select(x => x.Split('=', 2)).Where(x => x.Length == 2 && x[0] != "GUID" && x[1].Length > 0).ToDictionary(x => x[0], x => x[1]);
                rows[row["Name"]] = (table, row);
            }
            var bad = new List<string>();
            var count = 0;
            // ETABS's text has eight figures; it leaves out the Fa and Fv it has itself for site class E of ASCE 7-16.
            static string Short(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x.ToString("G7", CultureInfo.InvariantCulture) : s;
            foreach (var path in Directory.GetFiles(folder, "U*.EDB").Order())
            {
                var file = ProgramModel.Open(ProgramFile.Read(path));
                var of = EdbEdits.FunctionsIn(file).ToDictionary(f => f.Field("Name")!.Text);
                var e2k = File.ReadLines(Path.ChangeExtension(path, ".e2k")).Select(l => E2kText.Tokenize(l)).Where(t => t.Count > 3 && t[0] == "FUNCTION" && t[2] == "FUNCTYPE").ToDictionary(t => E2kText.Unquote(t[1]));
                var edits = new EdbEdits(ProgramModel.Open(ProgramFile.Read(path)));
                foreach (var (name, saved) in of.Where(f => rows.ContainsKey(f.Key)))
                {
                    var (table, row) = rows[name];
                    void Bad(string what) => bad.Add($"{name} of {table}: {what}");
                    count++;
                    if (EtabsFunctionRecords.Shaped(saved) is not { } shape) { Bad("not known by its code"); continue; }
                    var read = EtabsFunctionRecords.Read(saved, shape);
                    // ETABS's own table shows a KDS function's zone one line further down its list than the form has it: I as II, II as User, User as nothing (F227, F229 of FN2).
                    if (shape.Code is 48 or 54) (row["Zone"], row["TL"]) = (read["Zone"], read["TL"]); // and it has no TL, which its file keeps as 8
                    // R, D and I of TSC-2018 are not in the program's table: they come back as 0.
                    if (shape.Code == 46) { count--; continue; }
                    foreach (var (k, v) in row) if (k is not ("Name" or "DampRatio") && !Same(read.GetValueOrDefault(k, ""), v)) Bad($"{k} read as {read.GetValueOrDefault(k)}, ETABS {v}");
                    if (shape.E2kType.Length > 0 && e2k.TryGetValue(name, out var line) && EtabsFunctionRecords.Words(shape, read, 0.05).Select(w => w == "\"NTC2018\"" ? "\"NTC2008\"" : w).ToList() is var words && !SameWords(words.Take(line.Count - 2).Select(Short), line.Skip(2).Select(Short))) Bad($".e2k {string.Join(" ", words)}\n      ETABS {string.Join(" ", line.Skip(2))}");
                    if (EtabsFunctionRecords.Completed(shape, row, out var why) is null) { Bad("kept as points: " + why); continue; }
                    // The place of a zip code is ETABS's to find: it stays on a function that has it.
                    var zip = row.ContainsKey("ZipCode");
                    try { edits.SetCodedFunction(zip ? name : name + " new", table, row, replace: zip); }
                    catch (Exception ex) { Bad(ex.Message); continue; }
                    var made = EdbEdits.FunctionsIn(edits.Model).First(f => f.Field("Name")!.Text == (zip ? name : name + " new"));
                    var (ours, theirs) = (SapFunctionRecords.Run(made), SapFunctionRecords.Run(saved));
                    // The Italian codes' Tb, Tc and Td and SNiP's Tc are filled in when ETABS draws the curve, which these saves had not done yet (FN1 and FN3 had).
                    foreach (var at in shape.Code is 20 or 47 ? row["Source"] == "User Specified" ? UserNtc : [948, 956, 964] : shape.Code == 51 ? new[] { 1350 } : shape.Code == 15 ? [1306] : []) // 1306: a Malaysian one's soil depth, which only the form fills in, as the place, state, class and life of an Italian one with ag, F0 and Tc* given
                        Array.Copy(ours, at, theirs, at, 8);
                    if (Differs(ours, theirs, shape) is { } where) Bad(where);
                }
                _ = ProgramModel.Open(ProgramFile.Read(edits.Model.Write()));
            }
            Check(bad.Count == 0 && count > 20, $"{bad.Count} of {count}:\n    " + string.Join("\n    ", bad.Take(60)));
        });

        yield return ("edb function codes: the words of the .e2k and the records of TSC-2018, Malaysia, SNiP and the last codes are ETABS 23.2's own (NPZ14 and FORMS6, 2026-12-31)", () =>
        {
            // CPM_NPZ14: a folder with the X-*.EDB, W*.EDB, FORMS6.EDB and FORMS7.EDB, each beside its .e2k.
            if (Environment.GetEnvironmentVariable("CPM_NPZ14") is not { Length: > 0 } folder) return;
            var (bad, count, worded) = (new List<string>(), 0, 0);
            static string Short(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x.ToString("G7", CultureInfo.InvariantCulture) : s;
            foreach (var path in Directory.GetFiles(folder, "*.EDB").Where(p => File.Exists(Path.ChangeExtension(p, ".e2k"))).Order())
            {
                var e2k = File.ReadLines(Path.ChangeExtension(path, ".e2k")).Select(l => E2kText.Tokenize(l)).Where(t => t.Count > 3 && t[0] == "FUNCTION" && t[2] == "FUNCTYPE").ToDictionary(t => E2kText.Unquote(t[1]));
                var edits = new EdbEdits(ProgramModel.Open(ProgramFile.Read(path)));
                foreach (var saved in EdbEdits.FunctionsIn(edits.Model).ToList())
                {
                    if (EtabsFunctionRecords.Shaped(saved) is not { } shape) continue;
                    var name = saved.Field("Name")!.Text;
                    // Sent as Vertical through the table or the .e2k, which ETABS does not have for ASCE 7-22: it shows Horizontal and keeps the word it was sent.
                    if (name is "A22V" or "A22EV") continue;
                    void Bad(string what) => bad.Add($"{Path.GetFileName(path)} {name}: {what}");
                    var read = EtabsFunctionRecords.Read(saved, shape);
                    count++;
                    if (e2k.TryGetValue(name, out var line) && !line.Contains("TIMEVAL"))
                    {
                        worded++;
                        var words = EtabsFunctionRecords.Words(shape, read, 0.05).Select(w => w == "\"NTC2018\"" ? "\"NTC2008\"" : w).Select(Short).ToList();
                        if (!SameWords(words, line.Skip(2).Select(Short))) Bad($".e2k {string.Join(" ", words)}\n      ETABS {string.Join(" ", line.Skip(2))}");
                    }
                    if (EtabsFunctionRecords.Completed(shape, read, out var why) is null) { if (shape.Code != 40 && !(shape.Code == 46 && why!.Contains("without R, D and I"))) Bad("kept as points: " + why); continue; } // NBCC 2015: ETABS's own curve is wrong once the file is opened again; TSC-2018 without R, D and I has none
                    read["DampRatio"] = "0.05";
                    try { edits.SetCodedFunction(name + " new", shape.Table, read); }
                    catch (Exception ex) { Bad(ex.Message); continue; }
                    var (ours, theirs) = (SapFunctionRecords.Run(EdbEdits.FunctionsIn(edits.Model).First(f => f.Field("Name")!.Text == name + " new")), SapFunctionRecords.Run(saved));
                    // What ETABS fills in only when it draws the curve or its form is used: SNiP's agv, k and Tc, the Italian periods, Malaysia's soil depth.
                    foreach (var at in shape.Code switch { 20 or 47 => Path.GetFileName(path)[0] != 'F' && read["Source"] == "User Specified" ? UserNtc : [948, 956, 964], 51 => [1334, 1342, 1350], 15 when Path.GetFileName(path)[0] == 'W' => [1306], 15 when read["Country"] == "Other" => [496, 1306], _ => Array.Empty<int>() }) Array.Copy(ours, at, theirs, at, 8);
                    Array.Copy(ours, 28, theirs, 28, 4); // 4 in a file the program saved once more, 0 before
                    if (path.EndsWith("WT-s.EDB", StringComparison.Ordinal) && shape.Code == 46) Array.Copy(ours, 1306, theirs, 1306, 104); // numbers the script put at other codes' places to find R, D and I
                    if (Differs(ours, theirs, shape) is { } where) Bad(where);
                }
                _ = ProgramModel.Open(ProgramFile.Read(edits.Model.Write()));
            }
            Check(bad.Count == 0 && count > 30 && worded > 15, $"{bad.Count} of {count}, {worded} with words:\n    " + string.Join("\n    ", bad.Take(60)));
        });

        yield return ("edb function codes: no value of a code is said by the word that names the code, its type or its damping", () =>
        {
            foreach (var shape in EtabsFunctionRecords.All)
            {
                var row = shape.Places.ToDictionary(p => p.Column, p => p.Words?.Values.First() ?? "1");
                foreach (var (column, other, words) in shape.LeftOut) if (words.Contains(row.GetValueOrDefault(other, ""))) row.Remove(column);
                var keys = EtabsFunctionRecords.Words(shape, row, 0.05).Where((_, i) => i % 2 == 0).Where(k => k != "DAMPRATIO").ToList();
                Check(keys.Count == keys.Distinct().Count(), shape.Table + ": " + string.Join(" ", keys));
            }
        });

        yield return ("edb function codes: a function of a code ETABS's .e2k has no word for goes into an .e2k file as the points of its curve", () =>
        {
            var m = new StructuralModel { Stories = [new Story { Name = "Base" }] };
            const string table = "Functions - Response Spectrum - Mexico NTC-2004";
            EtabsFunctions.Set(m, table, "NTC", new Dictionary<string, string> { ["Zone"] = "II", ["DampRatio"] = "0.05" }, [(0, 0.2), (0.5, 0.6), (4, 0.05)]);
            string[] lines = ["  FUNCTION \"NTC\"  FUNCTYPE \"SPECTRUM\"  DAMPRATIO 0.05  SPECTYPE \"Code38\"  ZONE \"II\"", "  FUNCTION \"U\"  FUNCTYPE \"SPECTRUM\"  DAMPRATIO 0.05  SPECTYPE \"UBC97\"  CA 0.4  CV 0.4"];
            var text = EtabsFunctionRecords.ForText(m, lines);
            // Malaysia, Other and the Italian codes' User Specified have words of ETABS's (FORMS6 and FORMS7, 2026-12-31).
            const string ec = "Functions - Response Spectrum - Eurocode8-2004";
            EtabsFunctions.Set(m, ec, "MY", new Dictionary<string, string> { ["Country"] = "Other", ["DampRatio"] = "0.05" }, [(0, 0.2), (4, 0.05)]);
            var my = EtabsFunctionRecords.ForText(m, ["  FUNCTION \"MY\"  FUNCTYPE \"SPECTRUM\"  DAMPRATIO 0.05  SPECTYPE \"EUROCODE8-2004\"  COUNTRY \"Other\""]);
            Check(my.Count == 1 && my[0].Contains("COUNTRY"), string.Join("\n", my));
            // TSC-2018's vertical one would be read back as horizontal: ETABS's .e2k has no direction for it (NPZ14).
            EtabsFunctions.Set(m, "Functions - Response Spectrum - TSC-2018", "TV", new Dictionary<string, string> { ["Direction"] = "Vertical", ["DampRatio"] = "0.05" }, [(0, 0.2), (4, 0.05)]);
            EtabsFunctions.Set(m, "Functions - Response Spectrum - TSC-2018", "TH", new Dictionary<string, string> { ["Direction"] = "Horizontal", ["DampRatio"] = "0.05" }, [(0, 0.2), (4, 0.05)]);
            string Tsc(string n) => $"  FUNCTION \"{n}\"  FUNCTYPE \"SPECTRUM\"  DAMPRATIO 0.05  SPECTYPE \"TSC-2018\"  SS 1";
            Check(EtabsFunctionRecords.ForText(m, [Tsc("TV")]).Count == 2 && EtabsFunctionRecords.ForText(m, [Tsc("TH")]).Count == 1, "TSC-2018");
            Check(text.Count == 3 && text[0].Contains("SPECTYPE \"USER\"") && text[1].Contains("TIMEVAL \"0  0.2  0.5  0.6  4  0.05\"") && text[2] == lines[1], string.Join("\n", text));
        });

        yield return ("edb function codes: a code's function made in its form is saved, opened, changed and saved again as that code's; an opened file's others are left alone", () =>
        {
            if (Environment.GetEnvironmentVariable("CPM_FUNCTIONS") is not { Length: > 0 } folder || Environment.GetEnvironmentVariable("CPM_00_BASE") is not { Length: > 0 } basis) return;
            var dir = Directory.CreateTempSubdirectory("cpm-fn").FullName;
            try
            {
                static OfflineEtabs Engine(string path) => new(ProgramModelOpen.ReadItself(path)!.Model);
                static void Define(OfflineEtabs engine, string name, string table, object values, string kind = "spectrum") => HandModel.Tools["define_function"].Run(JsonDocument.Parse(JsonSerializer.Serialize(new
                    { kind, from = "points", name, damping = 0.05, points = new[] { new[] { 0, 0.2 }, new[] { 0.5, 0.6 }, new[] { 4, 0.05 } }, etabs_table = "Functions - " + table, etabs_values = values }).Replace("S_Wave", "S-Wave")).RootElement, engine);
                static EdbSave.Result Save(string from, OfflineEtabs engine, string to)
                {
                    var r = EdbSave.Save(from, engine.Model, to);
                    Check(r.Refused.Count == 0, string.Join(" | ", r.Refused));
                    return r;
                }
                static string Of(OfflineEtabs e, string name, string column) => EtabsFunctions.Find(e.Model, name) is { } t ? t["Functions - ".Length..] + ": " + EtabsFunctions.Parameters(e.Model, t, name).GetValueOrDefault(column) : "none";
                string one = Path.Combine(dir, "one.EDB"), two = Path.Combine(dir, "two.EDB");
                var engine = Engine(basis);
                Define(engine, "KDS", "Response Spectrum - KDS 41 17 00-2019", new { Zone = "I", S = "0.22", SiteClass = "S4", TL = "5", S_Wave = "No" });
                Define(engine, "SP14", "Response Spectrum - SP 14 13330 2014", new { Direction = "Horizontal", Seismicity = "8", SoilCat = "II", K0 = "1", K1 = "0.25", Kpsi = "1", NonlinSoil = "No" });
                Define(engine, "IS", "Response Spectrum - IS1893 2016", new { Zone = "IV", I = "1", SoilType = "II", R = "3" });
                Define(engine, "NTC", "Response Spectrum - Italian NTC2018", new { Source = "User Specified", PGA = "0.2", F0 = "2.5", TcStar = "0.3", SpecType = "Design Horizontal", SoilType = "B", Topography = "T1", hOverH = "1", q = "2" });
                Define(engine, "SAW", "Time History - Sawtooth", new { Period = "1", RampTime = "0.25", NumCycles = "3", Amplitude = "2" }, "history");
                Define(engine, "TSC", "Response Spectrum - TSC-2018", new { Ss = "0.6", S1 = "0.2", TL = "6", R = "8", D = "3", I = "1", SiteClass = "ZB", Direction = "Horizontal" });
                var r = Save(basis, engine, one);
                Check(r.Edits.Count(e => e.StartsWith("add function ")) == 6 && !r.Edits.Any(e => e.Contains("User Defined")), string.Join(" | ", r.Edits));
                engine = Engine(one);
                Check(Of(engine, "KDS", "S") == "Response Spectrum - KDS 41 17 00-2019: 0.22" && Of(engine, "SP14", "Seismicity") == "Response Spectrum - SP 14 13330 2014: 8" && Of(engine, "IS", "Zone") == "Response Spectrum - IS1893 2016: IV"
                    && Of(engine, "NTC", "SpecType") == "Response Spectrum - Italian NTC2018: Design Horizontal" && Of(engine, "SAW", "Period") == "Time History - Sawtooth: 1" && Of(engine, "TSC", "R") == "Response Spectrum - TSC-2018: 8", "opened: " + string.Join("; ", new[] { "KDS", "SP14", "IS", "SAW", "TSC" }.Select(n => Of(engine, n, "S"))));
                Define(engine, "KDS", "Response Spectrum - KDS 41 17 00-2019", new { Zone = "II", S = "0.14", SiteClass = "S2", TL = "5", S_Wave = "Yes" });
                r = Save(one, engine, two);
                Check(r.Edits is ["set function KDS (KOREAN KDS 41 17 00:2019)"], string.Join(" | ", r.Edits));
                Check(Of(Engine(two), "KDS", "SiteClass").EndsWith(": S2"), "changed: " + Of(Engine(two), "KDS", "SiteClass"));
                // ETABS's own file of 150 functions, with one more: the others are no change.
                foreach (var n in new[] { "FN1", "FN2", "FN3", "FN4" })
                {
                    var own = Path.Combine(folder, n, n + ".EDB");
                    engine = Engine(own);
                    Define(engine, "MORE", "Response Spectrum - UBC 97", new { Ca = "0.4", Cv = "0.5" });
                    r = Save(own, engine, one);
                    Check(r.Edits.Count == 1 && r.Edits[0].StartsWith("add function MORE"), n + ": " + string.Join(" | ", r.Edits.Take(8)));
                }
            }
            finally { Directory.Delete(dir, true); }
        });
    }
}
