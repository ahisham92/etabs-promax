using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using CsiProMax.S2k;

/// <summary>
/// The values on objects SAP2000 26.3 saved for this on 2026-12-31 (CK2-springs, CK2-loads, CK2-insertion): frame springs, area and solid loads of
/// every kind, joint offsets, mirrors and automatic end offsets. CPM_SAP_CK2 = the folder of those saves and their .$2k; no .sdb is in the repo.
/// </summary>
static class SdbObjectValuesTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Text(IEnumerable<Dictionary<string, string>> rows) => string.Join("\n", rows.Select(r => string.Join(" ", r.Where(kv => kv.Value.Length > 0 && kv.Key != "GUID").OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}={kv.Value}"))).Order(StringComparer.Ordinal));

    static Dictionary<string, List<Dictionary<string, string>>> Tables(string sdb) => CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sdb)).Text);

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("sap2000 object values: a joint with a spring keeps its local axes, added mass and merge number in the Engine", () =>
        {
            // CK-all (2026-12-31): the spring made a second assignment of the joint, which hid the first one's values.
            const string text = """
                TABLE:  "PROGRAM CONTROL"
                   ProgramName=SAP2000   Version=26.3.0   CurrUnits="KN, m, C"
                TABLE:  "JOINT COORDINATES"
                   Joint=1   CoordSys=GLOBAL   CoordType=Cartesian   XorR=0   Y=0   Z=0
                   Joint=2   CoordSys=GLOBAL   CoordType=Cartesian   XorR=5   Y=0   Z=0
                TABLE:  "JOINT SPRING ASSIGNMENTS 1 - UNCOUPLED"
                   Joint=2   CoordSys=Local   U1=0   U2=0   U3=1000   R1=0   R2=0   R3=0
                TABLE:  "JOINT LOCAL AXES ASSIGNMENTS 1 - TYPICAL"
                   Joint=2   AngleA=15   AngleB=0   AngleC=0   AdvanceAxes=No
                TABLE:  "JOINT MERGE NUMBER ASSIGNMENTS"
                   Joint=2   MergeNumber=3
                END TABLE DATA
                """;
            var m = S2kReader.Read(text, "spring").Model;
            Check(m.PointAssigns.GroupBy(a => (a.Point, a.Story)).All(g => g.Count() == 1), "a joint has two assignments: " + string.Join(", ", m.PointAssigns.Select(a => a.Point + "@" + a.Story)));
            var back = CsiTableText.Parse(S2kWriter.Write(m).Text);
            Check(back["JOINT LOCAL AXES ASSIGNMENTS 1 - TYPICAL"].Single()["AngleA"] == "15" && back.ContainsKey("JOINT SPRING ASSIGNMENTS 1 - UNCOUPLED"), "the angle or the spring is lost");
        });

        var folder = Environment.GetEnvironmentVariable("CPM_SAP_CK2") ?? "";
        foreach (var (name, tables) in new (string, string[])[]
        {
            ("CK2-springs", ["FRAME SPRING ASSIGNMENTS"]),
            ("CK2-loads", ["AREA LOADS - PORE PRESSURE", "AREA LOADS - STRAIN", "AREA LOADS - ROTATE", "AREA LOADS - WIND PRESSURE COEFFICIENTS", "SOLID LOADS - GRAVITY", "SOLID LOADS - SURFACE PRESSURE", "SOLID LOADS - PORE PRESSURE", "SOLID LOADS - TEMPERATURE", "SOLID LOADS - STRAIN"]),
        })
            if (File.Exists(Path.Combine(folder, name + ".sdb"))) yield return ($"sap2000 object values: {name} has SAP2000's own rows, which are taken out and put back the same (CPM_SAP_CK2)", () =>
            {
                var path = Path.Combine(folder, name + ".sdb");
                var (now, sap) = (Tables(path), CsiTableText.Parse(File.ReadAllText(Path.ChangeExtension(path, ".$2k"))));
                foreach (var t in tables.Where(t => sap.ContainsKey(t) || now.ContainsKey(t))) Check(Text(now[t]) == Text(sap[t]), $"{t}, SAP2000's:\n{Text(sap[t])}\nours:\n{Text(now[t])}");
                InTemp((off, on) =>
                {
                    var without = now.Where(kv => !tables.Contains(kv.Key)).ToDictionary();
                    var saved = SdbSave.Save(path, without, off);
                    Check(saved.Written, string.Join("; ", saved.Refused));
                    Check(tables.All(t => !Tables(off).ContainsKey(t)), "still there");
                    saved = SdbSave.Save(off, now, on);
                    Check(saved.Written, string.Join("; ", saved.Refused));
                    var again = Tables(on);
                    foreach (var t in tables.Where(now.ContainsKey)) Check(Text(again[t]) == Text(now[t]), $"{t} put back:\n{Text(again[t])}\nwas:\n{Text(now[t])}");
                    // Each area load's record is SAP2000's own byte for byte (a frame spring's has values it does not use).
                    foreach (var list in new[] { "AreaPorePressureLoads", "AreaStrainLoads", "AreaRotateLoads", "AreaWindLoads" })
                        Check(Bytes(on, list) == Bytes(path, list), $"{list}:\n{Bytes(on, list)}\nSAP2000's:\n{Bytes(path, list)}");
                });
            });
        if (Path.Combine(folder, "CK2-insertion.sdb") is var set && File.Exists(set))
            yield return ("sap2000 object values: joint offsets, mirrors and automatic end offsets are SAP2000's own, and go to another frame and back (CPM_SAP_CK2)", () =>
            {
                const string insertion = "FRAME INSERTION POINT ASSIGNMENTS", ends = "FRAME OFFSET ALONG LENGTH ASSIGNMENTS";
                var (now, sap) = (Tables(set), CsiTableText.Parse(File.ReadAllText(Path.ChangeExtension(set, ".$2k"))));
                bool Plain(Dictionary<string, string> r) => r["CardinalPt"].StartsWith("10", StringComparison.Ordinal) && r.GetValueOrDefault("Mirror2") is not "Yes" && r.GetValueOrDefault("Mirror3") is not "Yes" && r.GetValueOrDefault("Transform") != "No" && !r.Keys.Any(k => k.StartsWith("JtOffset", StringComparison.Ordinal));
                Check(Text(now[insertion].Where(r => !Plain(r))) == Text(sap[insertion].Where(r => !Plain(r))), "insertion points:\n" + Text(now[insertion].Where(r => !Plain(r))) + "\nSAP2000's:\n" + Text(sap[insertion].Where(r => !Plain(r))));
                Check(now[ends].Where(r => r.GetValueOrDefault("Type") == "Automatic").Select(r => r["Frame"]).SequenceEqual(sap[ends].Where(r => r["Type"] == "Automatic").Select(r => r["Frame"])), "automatic end offsets");
                InTemp((to, back) =>
                {
                    // Every frame with a value of its own gives it to a plain one, and takes the plain one's.
                    Dictionary<string, List<Dictionary<string, string>>> changed = now.ToDictionary(kv => kv.Key, kv => kv.Value.Select(r => new Dictionary<string, string>(r)).ToList());
                    var plain = new Queue<string>(changed[insertion].Where(Plain).Select(r => r["Frame"]));
                    var swap = changed[insertion].Where(r => !Plain(r)).Select(r => r["Frame"]).ToList().Select(f => (f, To: plain.Dequeue())).ToList();
                    foreach (var r in changed[insertion]) r["Frame"] = swap.FirstOrDefault(s => s.f == r["Frame"]).To ?? swap.FirstOrDefault(s => s.To == r["Frame"]).f ?? r["Frame"];
                    var auto = changed[ends].First(r => r.GetValueOrDefault("Type") == "Automatic");
                    auto.Remove("Type"); auto["LengthI"] = "0.1"; auto["LengthJ"] = "0.2";
                    var saved = SdbSave.Save(set, changed, to);
                    Check(saved.Written, string.Join("; ", saved.Refused));
                    Check(Text(Tables(to)[insertion].Where(r => !Plain(r))) == Text(changed[insertion].Where(r => !Plain(r))), "given to other frames:\n" + Text(Tables(to)[insertion].Where(r => !Plain(r))));
                    saved = SdbSave.Save(to, now, back);
                    Check(saved.Written, string.Join("; ", saved.Refused));
                    var again = Tables(back);
                    Check(Text(again[insertion]) == Text(now[insertion]) && Text(again[ends]) == Text(now[ends]), "put back:\n" + Text(again[insertion]) + "\n" + Text(again[ends]));
                    // Into a file where no frame has any of them: their columns are not in its tables, and were dropped without a word.
                    var none = now.ToDictionary(kv => kv.Key, kv => kv.Value.Select(r => new Dictionary<string, string>(r)).ToList());
                    none.Remove(insertion);
                    foreach (var r in none[ends]) { r.Remove("Type"); r["LengthI"] = r["LengthJ"] = r["RigidFactor"] = "0"; }
                    saved = SdbSave.Save(set, none, to);
                    Check(saved.Written && (Tables(to).GetValueOrDefault(insertion) ?? []).All(Plain), "all taken off: " + string.Join("; ", saved.Refused));
                    File.Delete(back);
                    saved = SdbSave.Save(to, now, back);
                    Check(saved.Written, string.Join("; ", saved.Refused));
                    again = Tables(back);
                    Check(Text(again[insertion].Where(r => !Plain(r))) == Text(now[insertion].Where(r => !Plain(r))) && Text(again[ends].Where(r => r.ContainsKey("Type"))) == Text(now[ends].Where(r => r.ContainsKey("Type"))), "given to frames of a file without any:\n" + Text(again[insertion]));
                });
            });
        foreach (var name in new[] { "CK2-springs", "CK2-loads", "CK2-insertion" })
            if (File.Exists(Path.Combine(folder, name + ".sdb"))) yield return ($"sap2000 object values: {name} opened in the Engine and saved again keeps every value (CPM_SAP_CK2)", () =>
            {
                var path = Path.Combine(folder, name + ".sdb");
                InTemp((to, _) =>
                {
                    var saved = SdbSave.Save(path, SdbSave.Open(path), to);
                    Check(saved.Refused.Count == 0, string.Join("; ", saved.Refused));
                    var (was, now) = (Tables(path), saved.Written ? Tables(to) : Tables(path));
                    foreach (var (t, rows) in was) Check(now.ContainsKey(t) && Text(now[t]) == Text(rows), $"{t} is changed by a save of nothing: {string.Join("; ", saved.Edits)}");
                });
            });
    }

    static string Bytes(string sdb, string list)
    {
        using var ms = new MemoryStream();
        foreach (var v in ProgramModel.Open(sdb).Section(1).Field(list)?.Items ?? []) RecordReader.Write(v, ms);
        return Convert.ToHexString(ms.ToArray());
    }

    static void InTemp(Action<string, string> body)
    {
        var folder = Directory.CreateTempSubdirectory("cpm-values");
        try { body(Path.Combine(folder.FullName, "a.sdb"), Path.Combine(folder.FullName, "b.sdb")); } finally { folder.Delete(true); }
    }
}
