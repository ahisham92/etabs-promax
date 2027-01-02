using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;

/// <summary>
/// SAP2000's table formats file (.fmt), row 26 of 0.5.0's open rows. SAP2000's own file is not in the repository: with
/// CPM_SAP_FMT naming SapDefaultFormatFile.fmt (project files, pc-captures/one-check/results/CK3) it is read and written
/// back byte for byte; the other tests make a small file of the same layout.
/// </summary>
static class SapTableFormatTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static JsonObject Run(string tool, object args) => (JsonObject)TableFormatTools.All.Single(x => x.Name == tool).Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, null!);

    static void InFolder(Action<string> body)
    {
        var folder = Path.Combine(Path.GetTempPath(), "cpm-fmt-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(folder, "Model Settings"));
        var was = Environment.GetEnvironmentVariable("CPM_SAP_SETTINGS");
        Environment.SetEnvironmentVariable("CPM_SAP_SETTINGS", Path.Combine(folder, "Model Settings"));
        try { body(folder); } finally { Environment.SetEnvironmentVariable("CPM_SAP_SETTINGS", was); Directory.Delete(folder, true); }
    }

    internal static string Node(string js)
    {
        var file = Path.Combine(Path.GetTempPath(), "cpm-fmt-" + Guid.NewGuid().ToString("N")[..8] + ".js");
        File.WriteAllText(file, js);
        try
        {
            Process? node;
            try { node = Process.Start(new ProcessStartInfo("node", $"\"{file}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false }); }
            catch (System.ComponentModel.Win32Exception) { return ""; }   // no node here
            var o = node!.StandardOutput.ReadToEnd(); var e = node.StandardError.ReadToEnd(); node.WaitForExit();
            Check(node.ExitCode == 0, "node: " + e);
            return o.Trim();
        }
        finally { File.Delete(file); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sap table formats: SAP2000's own default file is read whole and goes back byte for byte (CPM_SAP_FMT)", () =>
        {
            if (Environment.GetEnvironmentVariable("CPM_SAP_FMT") is not { Length: > 0 } path) return;
            var was = File.ReadAllBytes(path); var f = SapTableFormats.Read(was); var now = f.Write();
            Check(f.Tables.Count == 261 && now.AsSpan().SequenceEqual(was.AsSpan(0, now.Length)), $"{f.Tables.Count} tables, {now.Length} bytes, not the file's own");
            var joints = f["Joint Coordinates"]!; var forces = f["Element Forces - Frames"]!;
            Check(!joints.Fields.Single(x => x.Name == "GUID").Shown && joints.Fields.Single(x => x.Name == "Joint").Key && joints.Fields.Single(x => x.Name == "GlobalX").Decimals == 3, "Joint Coordinates' format");
            Check(forces.Fields.Single(x => x.Name == "V3").PartEnds && forces.Fields.Single(x => x.Name == "P").Quantity == 32, "Element Forces - Frames' format");
            Check(f.Tables.Count(t => t.Filtered && t.Filter == "CaseType <> 'LinModal' And CaseType <> 'Combination'") == 8, "the filters of the results' tables");
            // One change touches one place only.
            joints.Fields.Single(x => x.Name == "Y").Shown = true;
            var one = f.Write(); Check(one.Length == now.Length && one.Zip(now).Count(x => x.First != x.Second) == 2, "a field shown changed more than its own two bytes");
        });

        yield return ("sap table formats: SAP2000's own sort, filters, order and splits are read, and written the same (CPM_SAP_FMTS)", () => InFolder(folder =>
        {
            if (Environment.GetEnvironmentVariable("CPM_SAP_FMTS") is not { Length: > 0 } from) return; // CK3-fmt.zip of pc-captures/one-check/results, unzipped
            JsonObject Of(string path) => (JsonObject)Run("read_table_formats", new { path })["tables"]!["Joint Coordinates"]!;
            string File_(string n) => Path.Combine(from, n);
            foreach (var n in new[] { "X4-columns.fmt", "X5-advanced.fmt", "X5-basic.fmt", "X6-sort-only.fmt" }) { var was = File.ReadAllBytes(File_(n)); Check(SapTableFormats.Read(was).Write().AsSpan().SequenceEqual(was), n + " does not go back as it was"); }
            var (sort, words, basic, columns) = (Of(File_("X6-sort-only.fmt")), Of(File_("X5-advanced.fmt")), Of(File_("X5-basic.fmt")), Of(File_("X4-columns.fmt")));
            Check(sort["sort"]!.ToJsonString() == """[{"field":"Z","down":true},{"field":"Joint","down":false}]""" && (string)sort["mode"]! == "None", sort.ToJsonString());
            Check((string)words["mode"]! == "Advanced" && (string)words["where"]! == "Joint > 2 And Joint <= 9", words.ToJsonString());
            Check((string)basic["mode"]! == "Basic" && (string)basic["basic"]!["Z"]!["op"]! == "<=" && (string)basic["basic"]!["Z"]!["value"]! == "1" && (string)basic["quick"]!["op"]! == "Between", basic.ToJsonString());
            Check(string.Join(" ", columns["order"]!.AsArray().Take(4)) == "Joint XorR CoordSys CoordType" && (string)columns["hide"]![0]! == "Y" && (string)columns["parts"]![0]! == "CoordType" && (double)columns["widths"]!["XorR"]! == 2304 && (int)columns["align"]!["Joint"]! == 0, columns.ToJsonString());
            // The file with the sort only, given the format of each other one, is that file: but for the letters and decimals of the two word fields SAP2000's form touched.
            foreach (var (n, to) in new[] { ("X5-advanced.fmt", words), ("X5-basic.fmt", basic), ("X4-columns.fmt", columns) })
            {
                var path = Path.Combine(folder, n); Run("save_table_formats", new { path, @base = File_("X6-sort-only.fmt"), tables = new[] { new { name = "Joint Coordinates", format = to } } });
                byte[] ours = File.ReadAllBytes(path), theirs = File.ReadAllBytes(File_(n)); var other = Enumerable.Range(0, Math.Min(ours.Length, theirs.Length)).Count(i => ours[i] != theirs[i]);
                Check(ours.Length == theirs.Length && other == (n == "X5-advanced.fmt" ? 0 : n == "X5-basic.fmt" ? 6 : 12), $"{n}: {ours.Length} bytes for {theirs.Length}, {other} other");
            }
        }));

        yield return ("sap table formats: three files of a result's filters by length go back byte for byte and are read as SAP2000's form has them (CPM_SAP_FMT98)", () =>
        {
            if (Environment.GetEnvironmentVariable("CPM_SAP_FMT98") is not { Length: > 0 } from) return; // pc-captures/gaps-053/results/98
            var said = new[] { "RS2U-left.fmt", "RS2U-over50mm.fmt", "RS2U-LT0-50-200mm.fmt" }.Select(n =>
            {
                var path = Path.Combine(from, n); var was = File.ReadAllBytes(path); Check(SapTableFormats.Read(was).Write().AsSpan().SequenceEqual(was), n + " does not go back as it was");
                var t = Run("read_table_formats", new { path })["tables"]!["Joint Displacements"]!; return $"{t["align"]!["U1"]} {t["mode"]} {t["basic"]?["Joint"]?["value"]} {t["basic"]?["U1"]?["value"]}";
            });
            Check(string.Join("|", said) == "0 None  |1 Basic  50|1 Basic LT0 50 And 200", string.Join("|", said));
        });

        yield return ("sap table formats: a file saved by the Engine is read back with every setting, and one more save changes only what is asked", () => InFolder(folder =>
        {
            var path = Path.Combine(folder, "a.fmt");
            var fields = new[] { new { name = "Joint", unit = "", number = false }, new { name = "XorR", unit = "", number = true }, new { name = "Note", unit = "", number = false } };
            var r = Run("save_table_formats", new { path, tables = new[] { new { name = "My Table", fields, format = new { hide = new[] { "Note" }, heads = new { XorR = "East" }, widths = new { XorR = 2016 }, decimals = new { XorR = 4 }, align = new { Joint = 0 }, parts = new[] { "Joint" }, where = "Joint > 2 And Joint <= 9" } } } });
            Check(r["not_kept"] is null && (int)r["tables"]! == 1, r.ToJsonString());
            var t = (JsonObject)Run("read_table_formats", new { path })["tables"]!["My Table"]!;
            Check((string)t["hide"]![0]! == "Note" && ((JsonArray)t["hide"]!).Count == 1 && (string)t["heads"]!["XorR"]! == "East" && (double)t["widths"]!["XorR"]! == 2016 && (int)t["decimals"]!["XorR"]! == 4 && (int)t["align"]!["Joint"]! == 0 && (string)t["parts"]![0]! == "Joint" && (string)t["where"]! == "Joint > 2 And Joint <= 9", t.ToJsonString());
            // The sort, the filters and the order: each read back as given, and left alone by a change of something else.
            object Table(object format) => new { path, @base = path, tables = new[] { new { name = "My Table", format } } };
            Run("save_table_formats", Table(new { order = new[] { "Note", "Joint", "XorR" }, sort = new[] { new { field = "XorR", down = true }, new { field = "Joint", down = false } }, mode = "Basic", basic = new { XorR = new { op = "<=", value = "1" } }, quick = new { field = "Joint", op = "NotLike", value = "A%" }, mm = new[] { "XorR" } }));
            Run("save_table_formats", Table(new { heads = new { Note = "Remark" } }));
            t = (JsonObject)Run("read_table_formats", new { path })["tables"]!["My Table"]!;
            Check(t["order"]!.ToJsonString() == """["Note","Joint","XorR"]""" && t["sort"]!.ToJsonString() == """[{"field":"XorR","down":true},{"field":"Joint","down":false}]""" && (string)t["mode"]! == "Basic" && (string)t["basic"]!["XorR"]!["value"]! == "1" && (string)t["quick"]!["op"]! == "NotLike" && (string)t["mm"]![0]! == "XorR" && (string)t["where"]! == "Joint > 2 And Joint <= 9" && (string)t["heads"]!["Note"]! == "Remark", t.ToJsonString());
            try { Run("save_table_formats", Table(new { mode = "Quick", quick = new { field = "Joint", op = "contains", value = "1" } })); throw new Exception("an operator SAP2000 does not have was taken"); } catch (ToolInputException) { }
            // On top of it: another table, the first one untouched; a field with a unit nobody shows is named, not guessed.
            var second = Path.Combine(folder, "b.fmt");
            var both = Run("save_table_formats", new { path = second, @base = path, tables = new object[] { new { name = "Other", fields, format = new { } }, new { name = "Forces", fields = new[] { new { name = "P", unit = "KN", number = true } }, format = new { } } } });
            Check((int)both["tables"]! == 2 && both["not_kept"]!.ToJsonString().Contains("Forces") , both.ToJsonString());
            Check(Run("read_table_formats", new { path = second })["tables"]!["My Table"]!.ToJsonString() == t.ToJsonString(), "the first table changed");
        }));

        yield return ("sap table formats: Default File is SAP2000's settings folder's, and a broken or missing file is refused by name", () => InFolder(folder =>
        {
            string Said(object a) { try { Run("read_table_formats", a); return ""; } catch (Exception e) { return e.Message; } }
            Check(Said(new { }).Contains("SapDefaultFormatFile.fmt"), "a missing default file is not named");
            var bad = Path.Combine(folder, "bad.fmt"); File.WriteAllText(bad, "not a formats file, though long enough to be looked into for some time and no more");
            Check(Said(new { path = bad }).Contains("bad.fmt could not be read"), Said(new { path = bad }));
            Run("save_table_formats", new { path = Path.Combine(folder, "SapDefaultFormatFile.fmt"), tables = new[] { new { name = "T", fields = new[] { new { name = "A" } }, format = new { } } } });
            Check(((JsonObject)Run("read_table_formats", new { })["tables"]!).ContainsKey("T"), "the default file is not read");
            var whole = File.ReadAllBytes(Path.Combine(folder, "SapDefaultFormatFile.fmt")); var cut = Path.Combine(folder, "cut.fmt"); File.WriteAllBytes(cut, whole[..^20]);
            Check(Said(new { path = cut }).Contains("ends in its table 1"), Said(new { path = cut }));
            try { Run("save_table_formats", new { path = cut, tables = new[] { new { name = "T", fields = new[] { new { name = "A" } }, format = new { heads = new { A = "عقدة" } } } } }); throw new Exception("an Arabic heading was written as question marks"); } catch (CsiProMax.Assistant.Etabs.EtabsException) { }
        }));

        yield return ("sap table formats: the report shows a table by the file's filter, headings, widths, decimals and splits", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            int a = html.IndexOf("function sapFmtWhere("), b = html.IndexOf("// The report's text. parts:"), c0 = html.IndexOf("const sapFmtCols ="), c1 = html.IndexOf("// Modify/Show Database Table Format, as pictured");
            var js = "const isNum = t => String(t).trim() !== '' && isFinite(+t);\n" + html[a..b] + html[c0..c1] + """

                const t = {name: "T", fields: ["Joint", "CaseType", "U1", "U2"], units: ["", "", "m", "m"], rows: [["1", "LinStatic", "0.123456", "2"], ["2", "LinModal", "1", "1"], ["10", "Combination", "1", "1"], ["9", "LinStatic", "0.0012", "-3.5"]]};
                const f = {where: "CaseType <> 'LinModal' And CaseType <> 'Combination'", hide: ["CaseType"], heads: {U1: "East"}, widths: {U1: 2016}, decimals: {U1: 3}, digits: {U1: 3}, parts: ["U1"], keys: ["Joint"], align: {Joint: 0}};
                const r = sapWriterRows(t, f), c = i => r.rows.map(x => sapWriterCell(x[i], r.units[i], r.cols[i])).join(" ");
                const test = w => t.rows.filter(sapFmtWhere(w, t.fields)).map(x => x[0]).join("");
                let bad = ""; try { sapFmtWhere("Joint 3", t.fields); } catch (e) { bad = "refused"; }
                console.log([r.heads.join(","), c(1), c(2), JSON.stringify(sapWriterParts(r, 9000)), sapWriterSide(r, 0), sapWriterSide(r, 1), test("Joint > 2 And Joint <= 10"), test("CaseType Like 'Lin%'"), test("Not (Joint = 1 Or Joint = '2')"), test("[U1] >= 1 and CaseType='linmodal'"), bad,
                  sapFmtNow({filter: {field: "Joint", op: "contains", value: "O'N"}}).where].join("|"));
                // The filters by field, the sorts and the order, on lengths in metres: the file keeps them in mm.
                const j = {name: "J", fields: ["Joint", "Z", "Note"], units: ["", "m", ""], rows: [["1", "0", ""], ["10", "1", "a"], ["2", "0", "b"], ["13", "0.0005", ""], ["3", "2.5", "a"]]}, see = f => sapWriterRows(j, f).rows.map(x => x[sapWriterRows(j, f).fields.indexOf("Joint")]).join(" ");
                console.log([see({sort: [{field: "Joint"}]}), see({sort: [{field: "Z", down: true}, {field: "Joint"}]}), see({mode: "Basic", basic: {Z: {op: "<=", value: "1"}, Joint: {op: ">", value: ""}}}), see({mode: "Quick", quick: {field: "Z", op: "Between", value: "500 And 2500"}}),
                  see({mode: "Quick", quick: {field: "Note", op: "IsNull"}}), see({mode: "None", where: "Joint = 1", basic: {Joint: {op: "=", value: "2"}}}), sapWriterRows(j, {order: ["Z", "Joint", "Note"], hide: ["Note"]}).fields.join(), sapWriterSaid({mode: "Basic", basic: {Z: {op: "<=", value: "1"}}}, j), sapFmtHeld("1 And 2", "m"), sapFmtShown("3", "KN/m2"), JSON.stringify(sapFmtCols(j)[0]), sapWriterSaid({mode: "Basic", basic: {Joint: {op: "=", value: "LT0"}, Z: {op: "Between", value: "50 And 200"}}}, j), ["50", "50.1", "200"].map(x => +sapFmtTest("Between", "50 And 200", x)).join("")].join("|"));
                """;
            var o = Node(js); if (o.Length == 0) return;
            Check(o == "Joint,East,U2|0.123 1.200E-03|2. -3.5|[[{\"i\":0,\"x\":1152},{\"i\":1,\"x\":3168}],[{\"i\":0,\"x\":1152},{\"i\":2,\"x\":2304}]]|left|right|109|1" + "29|109|2|refused|Joint Like '%O''N%'" + "\n1 10 13 2 3|3 10 13 1 2|1 2 13|10|1 13|1 10 2 13 3|Z,Joint|Filter: Z <= 0.001|1000 And 2000|3000|{\"name\":\"Joint\",\"unit\":\"\",\"number\":false}|Filter: Joint = 'LT0' AND Z > 0.05 And Z < 0.2|010", o);
        });
    }
}
