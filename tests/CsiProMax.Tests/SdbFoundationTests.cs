using System.Text;
using System.Text.RegularExpressions;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// SAP2000 foundation properties written into the .SDB (SdbEdits.Foundations) against SAP2000 26.3's own saves
/// (sap2000-objects part 3, Ahmed's PC, 2026-12-04): ISO3x2 and STRIP3 added to 00_base3 give 01_properties, and taken
/// out of 01_properties give 00_base3. CPM_SAP_FOUNDATIONS is the part 3 folder (the orphan branch's
/// sap2000/saves/sap2000-objects/part3); the saves are not in the public repo, and the test is skipped without them.
/// </summary>
static class SdbFoundationTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static readonly Regex XmlByte = new(@"^(.*\.Xml)\[\d+\] = (\d+)$");

    /// <summary>The file's lines as SdbEditsTests compares them (GUIDs as &lt;guid&gt;), each property's XML as one line
    /// with its own GUID left out: SAP2000 gives every property a new GUID when it saves (00_base3 to 01_properties).</summary>
    static List<string> Records(byte[] bytes)
    {
        var lines = new List<string>();
        var xml = new Dictionary<string, List<byte>>();
        foreach (var l in SdbEditsTests.Flatten(ProgramModel.Open(ProgramFile.Read(bytes)).Section(1)))
        {
            if (XmlByte.Match(l) is { Success: true } m)
            {
                if (!xml.TryGetValue(m.Groups[1].Value, out var b)) { xml[m.Groups[1].Value] = b = []; lines.Add("XML " + m.Groups[1].Value); }
                b.Add(byte.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
                continue;
            }
            lines.Add(l);
        }
        return lines.Select(l => l.StartsWith("XML ", StringComparison.Ordinal) && xml.TryGetValue(l[4..], out var b)
            ? l[4..] + " = " + Regex.Replace(Encoding.UTF8.GetString(b.ToArray()), "<MyGUID>[^<]*</MyGUID>", "<MyGUID/>") : l).ToList();
    }

    static Dictionary<string, string> Row(string type, string name, params (string Key, string Value)[] values)
    {
        var r = SapFoundations.Default(type);
        r["Name"] = name;
        foreach (var (k, v) in values) r[k] = v;
        return r;
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("SDB foundation properties: only the fields SAP2000 26.3's saves changed are written; the others are refused by name", () =>
        {
            Check(SdbEdits.FoundationRefusal(Row("Isolated Footing", "F", ("Lx", "3"), ("Ly", "2"), ("T", "0.6"), ("Layers", "2,25000,0.1;2,36000,0.1"))) is null, "ISO3x2's values refused");
            Check(SdbEdits.FoundationRefusal(Row("Combined Footing", "S", ("Ly", "3"), ("T", "0.8"))) is null, "STRIP3's values refused");
            // Any of the model's materials (P22a, 2026-12-17: only the material's GUID differs); AddFoundationProperty checks it is there.
            Check(SdbEdits.FoundationRefusal(Row("Isolated Footing", "F", ("Material", "A992Fy50"))) is null, "a footing on another material refused");
            foreach (var (row, word) in new[]
            {
                (Row("Isolated Footing", "F", ("MeshSize", "0.5")), "Max Mesh Size"),
                (Row("Isolated Footing", "F", ("SoilCover", "2")), "Soil Cover"),
                (Row("Combined Footing", "F", ("L1", "3")), "Left Cantilever"),
                (Row("Isolated Footing", "F", ("Layers", "2,18000,0.1")), "soil layers"),
                (Row("Isolated Footing", "F", ("Layers", "3,18000,0.1;2,36000,0.1")), "thick"),
                (Row("Isolated Footing", "F", ("Layers", "2,18000,0.2;2,36000,0.1")), "shear factor"),
            })
            {
                var why = SdbEdits.FoundationRefusal(row) ?? throw new Exception(word + " was not refused");
                Check(why.Contains(word, StringComparison.Ordinal) && why.Contains("01_properties", StringComparison.Ordinal), why);
            }
            Check(SdbEdits.FoundationRefusal(Row("Isolated Footing", "P", ("Type", "Pile Group"))) is { } pile && pile.Contains("Isolated Footing and Combined Footing", StringComparison.Ordinal), "a pile group was not refused");
            Check(SdbEdits.SameFoundation(Row("Isolated Footing", "F"), Row("Isolated Footing", "F", ("Layers", "2,18000.000000000004,0.1;2,36000,0.1"))), "SAP2000's 18000.000000000004 is the form's 18000");
        });

        yield return ("SDB command saves: foundation properties ISO3x2 and STRIP3 added give SAP2000's own 01_properties, and deleted give 00_base3 (CPM_SAP_FOUNDATIONS)", () =>
        {
            var dir = Environment.GetEnvironmentVariable("CPM_SAP_FOUNDATIONS");
            if (string.IsNullOrEmpty(dir) || !File.Exists(Path.Combine(dir, "00_base3.sdb")) || !File.Exists(Path.Combine(dir, "01_properties.sdb"))) return;
            string Sap(string name) => Path.Combine(dir, name + ".sdb");
            var failures = new List<string>();

            // The file's properties as the Engine reads them: ISO3x2 as typed in pictures A1 and A1b (layer 1 Ks 25000).
            var opened = SapFoundations.Properties(SdbSave.Open(Sap("01_properties")));
            Check(string.Join(" ", opened.Select(r => r["Name"])) == "Isolated Footing Combined Footing ISO3x2 STRIP3", "properties " + string.Join(" ", opened.Select(r => r["Name"])));
            var iso = opened[2];
            Check(iso["Type"] == "Isolated Footing" && iso["Material"] == "4000Psi" && iso["Lx"] == "3" && iso["Ly"] == "2" && iso["T"] == "0.6" && iso["Layers"] == "2,25000,0.1;2,36000,0.1", "ISO3x2 " + string.Join(", ", iso));
            var strip = opened[3];
            Check(strip["Type"] == "Combined Footing" && strip["Ly"] == "3" && strip["T"] == "0.8" && strip["L1"] == "2.5" && strip["L2"] == "2.5", "STRIP3 " + string.Join(", ", strip));

            void Same(string step, string from, string sap, Action<List<Dictionary<string, string>>> change, params string[] want)
            {
                var target = SdbSave.Open(Sap(from));
                change(SapFoundations.Properties(target));
                var output = Path.Combine(Path.GetTempPath(), $"cpm-sapfoundation-{sap}.sdb");
                var r = SdbSave.Save(Sap(from), target, output);
                if (!r.Written) { failures.Add($"{step}: refused: {string.Join(" | ", r.Refused.Take(4))}"); return; }
                var made = r.Edits.Where(e => e.Contains("foundation", StringComparison.Ordinal)).ToList();
                if (!made.SequenceEqual(want)) failures.Add($"{step}: edits {string.Join("; ", made)} (want {string.Join("; ", want)})");
                var diff = SdbEditsTests.Differences(Records(File.ReadAllBytes(Sap(sap))), Records(File.ReadAllBytes(output)));
                if (diff.Length > 0) failures.Add($"{step} (against {sap}): {diff}");
                File.Delete(output);
            }
            // Define > Foundation Properties > Add New Foundation: ISO3x2 (Lx 3, Ly 2, T 0.6, layer 1 Ks 25000), STRIP3 (Ly 3, T 0.8).
            Same("add ISO3x2 and STRIP3", "00_base3", "01_properties", rows =>
            {
                rows.Add(Row("Isolated Footing", "ISO3x2", ("Lx", "3"), ("Ly", "2"), ("T", "0.6"), ("Layers", "2,25000,0.1;2,36000,0.1")));
                rows.Add(Row("Combined Footing", "STRIP3", ("Ly", "3"), ("T", "0.8")));
            }, "add foundation property ISO3x2 (Isolated Footing)", "add foundation property STRIP3 (Combined Footing)");
            // And back: both deleted.
            Same("delete ISO3x2 and STRIP3", "01_properties", "00_base3", rows => rows.RemoveAll(r => r["Name"] is "ISO3x2" or "STRIP3"),
                "delete foundation property ISO3x2", "delete foundation property STRIP3");

            // A change no save shows is refused, and nothing is written.
            var t = SdbSave.Open(Sap("00_base3"));
            SapFoundations.Properties(t).Add(Row("Isolated Footing", "MESH", ("MeshSize", "0.5")));
            SapFoundations.Properties(t)[0]["Lx"] = "5";
            var refused = SdbSave.Save(Sap("00_base3"), t, Path.Combine(Path.GetTempPath(), "cpm-sapfoundation-refused.sdb"));
            if (refused.Written || !refused.Refused.Any(x => x.Contains("Max Mesh Size", StringComparison.Ordinal)) || !refused.Refused.Any(x => x.Contains("changing foundation property Isolated Footing", StringComparison.Ordinal)))
                failures.Add("refusals: " + string.Join(" | ", refused.Refused));
            if (failures.Count > 0) throw new Exception(string.Join("\n", failures));
        });

        yield return ("SDB foundation assemblies: footings the Engine draws are SAP2000's own records of part 3 02 to 04; renamed, turned, unlinked and deleted ones are saved so (CPM_SAP_FOUNDATIONS)", () =>
        {
            var dir = Environment.GetEnvironmentVariable("CPM_SAP_FOUNDATIONS");
            if (string.IsNullOrEmpty(dir) || !File.Exists(Path.Combine(dir, "04_strip_A1_B1_B3.sdb"))) return;
            string Sap(string name) => Path.Combine(dir, name + ".sdb");
            static string Said(string sdb) => string.Join("\n", SdbEditsTests.Flatten(ProgramModel.Open(ProgramFile.Read(sdb)).Section(1)).Where(l => l.StartsWith("FoundationAssemblies", StringComparison.Ordinal)));
            static List<int> Links(string sdb) => ProgramModel.Open(ProgramFile.Read(sdb)).Section(1).Field("Links")!.Items!.Select(l => l.Items![^1].Bytes is { Length: 53 } b ? BitConverter.ToInt32(b, 45) * 100 + BitConverter.ToInt32(b, 49) : -1).ToList();
            var temp = Directory.CreateTempSubdirectory("cpm-fa");
            string Out(string name) => Path.Combine(temp.FullName, name + ".sdb");
            static System.Text.Json.Nodes.JsonNode Run(CsiProMax.Assistant.Etabs.OfflineEtabs link, string tool, object input) =>
                CsiProMax.Assistant.Tools.PropertyTools.All.First(t => t.Name == tool).Run(System.Text.Json.JsonSerializer.SerializeToElement(input), link);
            string Save(string from, StructuralModel m, string to) { var r = SdbSave.Save(from, m, Out(to)); Check(r.Written, to + " refused: " + string.Join(" | ", r.Refused.Take(5))); return Out(to); }
            try
            {
                // Each footing drawn on SAP2000's own file before it, at the joint SAP2000's was drawn at.
                foreach (var (from, to, kind) in new[] { ("01_properties", "02_isolated_iso3x2_B2", "isolated"), ("02_isolated_iso3x2_B2", "03_isolated_default_A3", "isolated"), ("03_isolated_default_A3", "04_strip_A1_B1_B3", "strip") })
                {
                    var theirs = SdbSave.Open(Sap(to));
                    var last = SapFoundationAssemblies.Of(theirs)[^1];
                    var link = new CsiProMax.Assistant.Etabs.OfflineEtabs(SdbSave.Open(Sap(from)));
                    Run(link, "draw_sap_foundation", new { kind, property = last["Property"], points = SapFoundationAssemblies.At(theirs, last["Name"]).ToArray() });
                    var mine = Save(Sap(from), link.Model, to);
                    var (want, have) = (Said(Sap(to)), Said(mine));
                    Check(want == have, $"{to}: SAP2000's\n{want}\nthe Engine's\n{have}");
                    Check(Links(Sap(to)).SequenceEqual(Links(mine)), $"{to}: the links' ends {string.Join(",", Links(mine))}, SAP2000's {string.Join(",", Links(Sap(to)))}");
                }
                // The form's buttons, on SAP2000's file with three.
                StructuralModel Do(string to, object assembly) { var link = new CsiProMax.Assistant.Etabs.OfflineEtabs(SdbSave.Open(Sap("04_strip_A1_B1_B3"))); Run(link, "sap_foundation_properties", new { assembly }); return SdbSave.Open(Save(Sap("04_strip_A1_B1_B3"), link.Model, to)); }
                static string Names(StructuralModel m) => string.Join(" ", SapFoundationAssemblies.Of(m).Select(r => r["Name"]));
                var whole = SdbSave.Open(Sap("04_strip_A1_B1_B3"));
                Check(Names(Do("renamed", new { name = "FNASM2", action = "rename", to = "F-A3" })) == "FNASM1 F-A3 FNASM3", "renamed");
                var m0 = Do("unlinked", new { name = "FNASM1", action = "unlink" });
                Check(Names(m0) == "FNASM2 FNASM3" && m0.Areas.Count == whole.Areas.Count, "unlinked: " + Names(m0));
                Check(string.Join(",", Links(Out("unlinked"))) == "0,0,0,0,0,201,202,202", "unlinked: " + string.Join(",", Links(Out("unlinked"))));
                m0 = Do("deleted", new { name = "FNASM1", action = "delete" });
                Check(Names(m0) == "FNASM2 FNASM3" && m0.Areas.Count == whole.Areas.Count - 16 && string.Join(",", Links(Out("deleted"))) == "0,0,0,0,201,202,202", $"deleted: {Names(m0)}, {m0.Areas.Count} areas of {whole.Areas.Count}, {string.Join(",", Links(Out("deleted")))}");
                Check(SapFoundationAssemblies.Of(m0)[0]["Areas"] == SapFoundationAssemblies.Of(whole)[1]["Areas"], "the others keep their shells");
                m0 = Do("turned", new { name = "FNASM2", action = "update", rotation = 30 });
                Check(Names(m0).Split(' ').Order().SequenceEqual(["FNASM1", "FNASM2", "FNASM3"]) && m0.Areas.Count == whole.Areas.Count && SapFoundationAssemblies.Of(m0).Find(r => r["Name"] == "FNASM2")!["Rotation"] == "30", "turned: " + Names(m0));
            }
            finally { temp.Delete(true); }
        });
    }
}
