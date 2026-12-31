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
    }
}
