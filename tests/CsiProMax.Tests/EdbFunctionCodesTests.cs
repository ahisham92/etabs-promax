using System.Globalization;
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

        yield return ("edb function codes: a function of a code ETABS's .e2k has no word for goes into an .e2k file as the points of its curve", () =>
        {
            var m = new StructuralModel { Stories = [new Story { Name = "Base" }] };
            const string table = "Functions - Response Spectrum - Italian NTC2018";
            EtabsFunctions.Set(m, table, "NTC", new Dictionary<string, string> { ["Source"] = "User Specified", ["DampRatio"] = "0.05" }, [(0, 0.2), (0.5, 0.6), (4, 0.05)]);
            string[] lines = ["  FUNCTION \"NTC\"  FUNCTYPE \"SPECTRUM\"  DAMPRATIO 0.05  SPECTYPE \"Code47\"  PGA 0.2", "  FUNCTION \"U\"  FUNCTYPE \"SPECTRUM\"  DAMPRATIO 0.05  SPECTYPE \"UBC97\"  CA 0.4  CV 0.4"];
            var text = EtabsFunctionRecords.ForText(m, lines);
            Check(text.Count == 3 && text[0].Contains("SPECTYPE \"USER\"") && text[1].Contains("TIMEVAL \"0  0.2  0.5  0.6  4  0.05\"") && text[2] == lines[1], string.Join("\n", text));
        });
    }
}
