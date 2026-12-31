using CsiProMax.CsiTables;
using CsiProMax.ProgramFiles;

/// <summary>
/// The cases SAP2000 26.3 saved for the last open rows on 2026-12-31 (CK3-*): what a history removes, histories in the frequency domain. Each is read as
/// SAP2000's own text beside it, taken out, and put back. CPM_SAP_CK3 = the folder of those saves and their .$2k; no .sdb is in the repo.
/// </summary>
static class SdbCaseSaves3Tests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Text(IEnumerable<Dictionary<string, string>>? rows) => string.Join("\n", (rows ?? []).Select(r => string.Join(" ", r.Where(kv => kv.Value.Length > 0 && kv.Key != "GUID").OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}={kv.Value}"))).Order(StringComparer.Ordinal));

    static Dictionary<string, List<Dictionary<string, string>>> Tables(string sdb) => CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sdb)).Text);

    static string Bytes(string sdb, string list, string? name = null)
    {
        using var ms = new MemoryStream();
        foreach (var v in ProgramModel.Open(sdb).Section(1).Field(list)?.Items ?? []) if (name is null || v.Field("Name")?.Text == name) RecordReader.Write(v, ms);
        return Convert.ToHexString(ms.ToArray());
    }

    static void InTemp(Action<string, string> body)
    {
        var folder = Directory.CreateTempSubdirectory("cpm-ck3");
        try { body(Path.Combine(folder.FullName, "a.sdb"), Path.Combine(folder.FullName, "b.sdb")); } finally { folder.Delete(true); }
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_SAP_CK3") ?? "";
        const string collapse = "CASE - DIRECT HISTORY 9 - COLLAPSE - OBJECTS TO REMOVE";
        foreach (var name in new[] { "CK3-collapse", "CK3-collapse-tendon" })
            if (File.Exists(Path.Combine(folder, name + ".sdb"))) yield return ($"sap2000 case saves: {name}, a cable, a tendon, a solid and a link a history removes are SAP2000's own, byte for byte when put back (CPM_SAP_CK3)", () =>
            {
                var path = Path.Combine(folder, name + ".sdb");
                var (now, sap) = (Tables(path), CsiTableText.Parse(File.ReadAllText(Path.ChangeExtension(path, ".$2k"))));
                Check(Text(now[collapse]) == Text(sap[collapse]), $"SAP2000's:\n{Text(sap[collapse])}\nours:\n{Text(now[collapse])}");
                InTemp((off, on) =>
                {
                    var saved = SdbSave.Save(path, now.Where(kv => kv.Key != collapse).ToDictionary(), off);
                    Check(saved.Written && Text(Tables(off).GetValueOrDefault(collapse)) != Text(now[collapse]), "not taken out: " + string.Join("; ", saved.Refused));
                    saved = SdbSave.Save(off, now, on);
                    Check(saved.Written, string.Join("; ", saved.Refused));
                    Check(!saved.Edits.Concat(saved.NotProven).Any(x => x.Contains("not proven")), "still said to be not proven");
                    Check(Bytes(on, "LoadCases", "NLC") == Bytes(path, "LoadCases", "NLC"), $"the case:\n{Bytes(on, "LoadCases", "NLC")}\nSAP2000's:\n{Bytes(path, "LoadCases", "NLC")}");
                });
            });

        // Histories in the frequency domain, steady state and power spectral density cases, soil profiles: SAP2000's rows, taken out and put back.
        string[] cases = ["CASE - FREQUENCY HISTORY", "CASE - STEADY STATE", "CASE - POWER SPECTRAL DENSITY"];
        const string soil = "SOIL PROFILE DEFINITIONS", definitions = "LOAD CASE DEFINITIONS";
        foreach (var name in new[] { "CK3-damping", "CK3-adjust", "CK3-profiles", "CK3-soil" })
            if (File.Exists(Path.Combine(folder, name + ".sdb"))) yield return ($"sap2000 case saves: {name}, its frequency domain cases and soil profiles are SAP2000's own, and the same records when put back (CPM_SAP_CK3)", () =>
            {
                var path = Path.Combine(folder, name + ".sdb");
                var (now, sap) = (Tables(path), CsiTableText.Parse(File.ReadAllText(Path.ChangeExtension(path, ".$2k"))));
                bool Ours(string table) => table == soil || cases.Any(table.StartsWith);
                // Not read: an automatic case's kind (None on every one of these), and the start of a case that names a modal case (always zero).
                static Dictionary<string, string> Plain(Dictionary<string, string> r) => r.Where(kv => kv.Key != "AutoType" && !(kv.Key == "InitialCond" && r["Type"] != "LinFreqHist")).ToDictionary();
                bool Frequency(Dictionary<string, string> r) => r["Type"] is "LinFreqHist" or "LinSteady" or "LinPower";
                foreach (var t in now.Keys.Concat(sap.Keys).Where(Ours).Distinct()) Check(Text(now.GetValueOrDefault(t)) == Text(sap.GetValueOrDefault(t)), $"{t}, SAP2000's:\n{Text(sap.GetValueOrDefault(t))}\nours:\n{Text(now.GetValueOrDefault(t))}");
                Check(Text(now[definitions].Where(Frequency)) == Text(sap[definitions].Where(Frequency).Select(Plain)), $"SAP2000's:\n{Text(sap[definitions].Where(Frequency))}\nours:\n{Text(now[definitions].Where(Frequency))}");
                InTemp((off, on) =>
                {
                    now = SdbSave.Tables(SdbSave.Open(path));
                    var without = now.Where(kv => !Ours(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Key == definitions ? kv.Value.Where(r => !Frequency(r)).ToList() : kv.Value);
                    var saved = SdbSave.Save(path, without, off);
                    Check(saved.Written && !Tables(off).Keys.Any(Ours), "not taken out: " + string.Join("; ", saved.Refused));
                    // A save works on the rows it is given, so they are read afresh.
                    now = SdbSave.Tables(SdbSave.Open(path));
                    saved = SdbSave.Save(off, now, on);
                    Check(saved.Written, string.Join("; ", saved.Refused));
                    var again = Tables(on);
                    foreach (var t in now.Keys.Where(Ours)) Check(Text(again.GetValueOrDefault(t)) == Text(sap.GetValueOrDefault(t)), $"{t} put back:\n{Text(again.GetValueOrDefault(t))}\nwas:\n{Text(now[t])}");
                    // The records themselves, but for the numbers SAP2000 gives a new object (GUID).
                    var (theirs, ours) = (ProgramModel.Open(path).Section(1), ProgramModel.Open(on).Section(1));
                    foreach (var list in new[] { "SoilProfiles", "LoadCases" })
                        foreach (var v in theirs.Field(list)?.Items ?? [])
                        {
                            if (list == "LoadCases" && v.Field("Type")!.Number is not (7 or 11 or 12)) continue;
                            var mine = ours.Field(list)!.Items!.Single(x => x.Field("Name")!.Text == v.Field("Name")!.Text);
                            foreach (var x in new[] { v, mine }) x.Field("Guid")!.Bytes = [];
                            // The design type the program works out: the word typed stays in a file made by an import, and the Engine gives SAP2000's own for a new case (C1j FD1).
                            if (list == "LoadCases") foreach (var x in new[] { v, mine }) x.Field("HystereticDamping")!.Items![0].Bytes.AsSpan(35, 4).Clear();
                            // A power spectral density case has a list of one 0 in the file of an import and an empty one in one made in SAP2000 (S08): the same in every table.
                            string[] differ = [.. v.Items!.Select((f, i) => (f, i)).Where(x => !(x.f.Name == "AdditionalFrequencies" && v.Field("Type")?.Number == 12) && Hex(x.f) != Hex(mine.Items![x.i])).Select(x => $"{x.i} {x.f.Name}\n  SAP2000 {Hex(x.f)}\n  ours    {Hex(mine.Items![x.i])}")];
                            Check(differ.Length == 0, $"{list} {v.Field("Name")!.Text}:\n" + string.Join("\n", differ));
                        }
                });
            });

        // A general reference line in a new system: with lines on every axis or none, Cartesian and cylindrical. SAP2000 gives an axis without lines one at 0 without a name.
        foreach (var (name, system) in new[] { ("CK3-ref-none", "CA"), ("CK3-ref-cyl", "CY"), ("CK3-ref-cyl-none", "CY") })
            if (File.Exists(Path.Combine(folder, name + ".sdb"))) yield return ($"sap2000 case saves: {name}, the system of a general reference line and the line are SAP2000's own records (CPM_SAP_CK3)", () =>
            {
                var path = Path.Combine(folder, name + ".sdb");
                InTemp((off, on) =>
                {
                    Dictionary<string, List<Dictionary<string, string>>> Now() => SdbSave.Tables(SdbSave.Open(path));
                    bool Of(Dictionary<string, string> r) => r.GetValueOrDefault("CoordSys") == system || r.GetValueOrDefault("Name") == system;
                    var saved = SdbSave.Save(path, Now().Where(t => !t.Key.StartsWith("GENERAL REFERENCE LINE", StringComparison.Ordinal))
                        .ToDictionary(t => t.Key, t => t.Key is "COORDINATE SYSTEMS" or "GRID LINES" ? t.Value.Where(r => !Of(r)).ToList() : t.Value), off);
                    Check(saved.Written && !Tables(off)["COORDINATE SYSTEMS"].Any(Of), "not taken out: " + string.Join("; ", saved.Refused));
                    var want = Now();
                    want["GRID LINES"].RemoveAll(r => Of(r) && !r.ContainsKey("GridID"));
                    saved = SdbSave.Save(off, want, on);
                    Check(saved.Written, string.Join("; ", saved.Refused));
                    Check(!saved.Edits.Concat(saved.NotProven).Any(x => x.Contains("not proven")), "said to be not proven: " + string.Join("; ", saved.NotProven));
                    foreach (var list in new[] { "CoordSystems", "GeneralReferenceLines", "DevelopedElevations" }) Same(path, on, list, system);
                });
            });
    }

    static void Same(string path, string on, string list, string system)
    {
        var (theirs, ours) = (ProgramModel.Open(path).Section(1).Field(list)?.Items ?? [], ProgramModel.Open(on).Section(1).Field(list)?.Items ?? []);
        Check(theirs.Count == ours.Count, $"{list}: {ours.Count}, SAP2000 has {theirs.Count}");
        // A new line's elevation goes after the file's (SAP2000 puts it first when it opens the file, NP4 C10): found by its name here, and its place left out.
        foreach (var v in theirs)
        {
            var name = v.Field("Name")?.Text;
            if (list == "DevelopedElevations" && name != "L-" + system) continue;
            var mine = ours.Single(x => x.Field("Name")?.Text == name);
            if (list == "GeneralReferenceLines") mine.Items![3].Number = v.Items![3].Number;
            Differ($"{list} {name}", v, mine);
        }
        static void Differ(string at, Value a, Value b)
        {
            if (Hex(a) == Hex(b)) return;
            if (a.Items is { Count: > 0 } && a.Items.Count == b.Items?.Count) { for (var i = 0; i < a.Items.Count; i++) Differ($"{at}.{i} {a.Items[i].Name}", a.Items[i], b.Items[i]); return; }
            // How large a bubble is drawn (the engineer's own size, a system with no lines has the first system's), and a number beside it that SAP2000's import leaves at 0 and its form at 2.
            if (at.StartsWith("CoordSystems ", StringComparison.Ordinal) && (at.EndsWith(".14 BubbleSize", StringComparison.Ordinal) || at.EndsWith(".14 ", StringComparison.Ordinal) || at.EndsWith(".17 ", StringComparison.Ordinal) && !at.Contains("GeneralGrids"))) return;
            // Which labels of a line's points are drawn: this import has the second one on, the ones of DD2 had none.
            if (at.Contains(" Shown", StringComparison.Ordinal)) return;
            // A sine or a cosine in its last digits.
            if (a.Kind.ToString() == "Double" && Math.Abs(a.Double - b.Double) <= 1e-14 * Math.Max(1, Math.Abs(a.Double))) return;
            throw new Exception($"{at}:\n  SAP2000 {Hex(a)}\n  ours    {Hex(b)}");
        }
    }

    static string Hex(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return Convert.ToHexString(ms.ToArray()); }
}
