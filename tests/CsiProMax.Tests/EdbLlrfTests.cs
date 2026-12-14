using CsiProMax.ProgramFiles;
using Kind = CsiProMax.ProgramFiles.RecordLayouts.Kind;

/// <summary>Design > Live Load Reduction Factors written into 00-base's .EDB method by method, each save from the one
/// before, as ETABS 23.2 saved tonight's E1-E5 (2026-12-14: None, User 0.75 per m² over 15 m², a curve of three points,
/// stories supported 1 2 3 / 1 0.9 0.8, Code Eurocode 1991:2002), the record compared field by field with ETABS's.
/// Needs CPM_EDB_SAMPLES and CPM_TONIGHT.</summary>
static class EdbLlrfTests
{
    static Dictionary<string, string> Row(params (string, string)[] kv) => kv.ToDictionary(x => x.Item1, x => x.Item2, StringComparer.Ordinal);

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || Environment.GetEnvironmentVariable("CPM_TONIGHT") is not { Length: > 0 } tonight
            || !File.Exists(Path.Combine(tonight, "E5", "E5.EDB"))) yield break;
        yield return ("edb save: live load reduction None, User, Curves, Stories and Code, as ETABS saved tonight's E1-E5", () =>
        {
            var form = (string method, string code, string def) => Row(("Row", "Form"), ("Method", method), ("Code", code), ("Rate", "0.75"), ("MinArea", "15"), ("DefaultMin", def), ("Single", "0.6"), ("Multiple", "0.4"), ("Columns", "Axial Load Only"));
            var steps = new (string Save, List<Dictionary<string, string>> Rows)[]
            {
                ("E1", [form("None", "", "No")]),
                ("E2", [form("User", "", "No")]),
                ("E3", [form("Curves", "", "No"), Row(("Row", "Curve"), ("Curve", "1"), ("DLLL", "1"), ("Area", "18.5"), ("Factor", "1")), Row(("Row", "Curve"), ("Curve", "1"), ("DLLL", "1"), ("Area", "93"), ("Factor", "0.6")), Row(("Row", "Curve"), ("Curve", "1"), ("DLLL", "1"), ("Area", "371"), ("Factor", "0.43"))]),
                ("E4", [form("Stories", "", "No"), Row(("Row", "Stories"), ("Number", "1"), ("Reduction", "1")), Row(("Row", "Stories"), ("Number", "2"), ("Reduction", "0.9")), Row(("Row", "Stories"), ("Number", "3"), ("Reduction", "0.8"))]),
                ("E5", [form("Code", "Eurocode 1991:2002", "No")]),
            };
            var files = new List<string>();
            var from = Path.Combine(Path.GetTempPath(), "cpm-llrf-" + Guid.NewGuid().ToString("N") + ".EDB");
            File.Copy(Path.Combine(samples, "edits", "00-base.EDB"), from);
            files.Add(from);
            try
            {
                foreach (var (save, rows) in steps)
                {
                    var model = EdbSave.Open(from);
                    model.Kept ??= new(StringComparer.OrdinalIgnoreCase);
                    model.Kept["model|LIVE LOAD REDUCTION"] = rows;
                    var output = from + "." + save + ".EDB";
                    files.Add(output);
                    var r = EdbSave.Save(from, model, output);
                    if (!r.Written) throw new Exception($"{save} not written: " + string.Join(" | ", r.Refused));
                    Value Llrf(string f) => ProgramModel.ReadOnly(ProgramFile.Read(f)).Section(1).Items![31];
                    var (ours, theirs) = (Llrf(output), Llrf(Path.Combine(tonight, save, save + ".EDB")));
                    static string D(Value v) => v.Kind switch
                    {
                        Kind.Double => v.Double.ToString("G10", System.Globalization.CultureInfo.InvariantCulture),
                        Kind.List or Kind.ListNoFlag or Kind.Present or Kind.Otherwise or Kind.Record => "[" + string.Join(", ", (v.Items ?? []).Select(D)) + "]",
                        _ => v.Number.ToString(),
                    };
                    // Fields 1 to 16 (method, code, user values, least factors, curves, stories); 8-10 are the same in both.
                    for (var k = 1; k <= 16; k++)
                    {
                        if (k == 11 && save is "E1" or "E4") continue; // None and Stories show no "use default minimum" in the text, so it is left as it was
                        if (D(ours.Items![k]) != D(theirs.Items![k])) throw new Exception($"{save} field {k}: ours {D(ours.Items[k])}, ETABS's {D(theirs.Items[k])}");
                    }
                    from = output;
                }
            }
            finally { foreach (var f in files) File.Delete(f); }
        });
        if (File.Exists(Path.Combine(tonight, "F1", "F1.EDB")))
            yield return ("edb save: live load reduction by code ASCE7-10 applied to all column forces is F1's record (ETABS 23.2 Ultimate, 2026-12-14)", () =>
            {
                var from = Path.Combine(Path.GetTempPath(), "cpm-llrf-" + Guid.NewGuid().ToString("N") + ".EDB");
                File.Copy(Path.Combine(samples, "edits", "00-base.EDB"), from);
                try
                {
                    var model = EdbSave.Open(from);
                    model.Kept ??= new(StringComparer.OrdinalIgnoreCase);
                    model.Kept["model|LIVE LOAD REDUCTION"] = [Row(("Row", "Form"), ("Method", "Code"), ("Code", "ASCE7-10"), ("DefaultMin", "Yes"), ("Columns", "Apply to All Forces/Components"))];
                    var r = EdbSave.Save(from, model, from + ".1.EDB");
                    if (!r.Written) throw new Exception("not written: " + string.Join(" | ", r.Refused));
                    Value Llrf(string f) => ProgramModel.ReadOnly(ProgramFile.Read(f)).Section(1).Items![31];
                    var (ours, theirs) = (Llrf(from + ".1.EDB"), Llrf(Path.Combine(tonight, "F1", "F1.EDB")));
                    for (var k = 1; k <= 17; k++)
                        if (ours.Items![k].ToString() is var o && theirs.Items![k].ToString() is var t && !ours.Items[k].Bytes.AsSpan().SequenceEqual(theirs.Items[k].Bytes))
                            throw new Exception($"field {k} differs from ETABS's");
                    if (!EdbModel.E2k(ProgramFile.Read(from + ".1.EDB")).Contains("COLUMNALLFORCES  \"YES\"")) throw new Exception("no COLUMNALLFORCES in the read-back");
                }
                finally { File.Delete(from); File.Delete(from + ".1.EDB"); }
            });
        if (File.Exists(Path.Combine(tonight, "U1", "U1.EDB")) && File.Exists(Path.Combine(tonight, "U2", "U2.EDB")))
            yield return ("edb save: steel connection Beam-Beam Partial Depth bolt spacing 75 -> 80 mm is U2's record (ETABS 23.2 Ultimate, 2026-12-14)", () =>
            {
                var from = Path.Combine(Path.GetTempPath(), "cpm-conn-" + Guid.NewGuid().ToString("N") + ".EDB");
                File.Copy(Path.Combine(tonight, "U1", "U1.EDB"), from);
                try
                {
                    var model = EdbSave.Open(from);
                    model.Kept ??= new(StringComparer.OrdinalIgnoreCase);
                    model.Kept["model|STEEL CONNECTION PREFERENCES"] = [Row(("Group", "Beam-Beam|Partial Depth"), ("Item", "Bolt Spacing, S"), ("Value", (80 / 25.4).ToString("R", System.Globalization.CultureInfo.InvariantCulture)))];
                    var r = EdbSave.Save(from, model, from + ".1.EDB");
                    if (!r.Written) throw new Exception("not written: " + string.Join(" | ", r.Refused));
                    Value Prefs(string f) => ProgramModel.ReadOnly(ProgramFile.Read(f)).Section(10).Field("AutoDB")!.Field("Model")!;
                    var (ours, theirs) = (Prefs(from + ".1.EDB").Items!, Prefs(Path.Combine(tonight, "U2", "U2.EDB")).Items!);
                    // Up to 878, the connection designer's JSON (its DateCreated is the save's time); GUIDs aside.
                    for (var k = 0; k < 878; k++)
                        if (ours[k].Name?.EndsWith("Guid", StringComparison.Ordinal) != true && !ours[k].Bytes.AsSpan().SequenceEqual(theirs[k].Bytes)) throw new Exception($"item {k} ({ours[k].Kind} {ours[k].Name}): {Convert.ToHexString(ours[k].Bytes)} / ETABS's {Convert.ToHexString(theirs[k].Bytes)}");
                }
                finally { File.Delete(from); File.Delete(from + ".1.EDB"); }
            });
    }
}
