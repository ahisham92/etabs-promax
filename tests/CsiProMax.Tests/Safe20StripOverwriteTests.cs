using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>Strip-based design overwrites in SAFE 20.1's own file, as SAFE 20.1 saved CSA5 of its RC-PN example (Ehab's
/// table saves strip-ov-design, strip-ov-ignorept, strip-ov-llrf and strip-ov-type, branch ehab/safe20-own-saves,
/// 2026-12-14; he handed strip overwrites to us on issue 784). Needs CPM_SAFE20_OWN = the saves folder.</summary>
static class Safe20StripOverwriteTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    const string Base = "SLABSTRIPDESIGNOVERWRITES  \"CSA5\"  \"Story1\"  LAYER  \"A\"  DESIGNTYPE  \"Column\"  RLLF  1  DESIGN  \"Yes\"  IGNOREPT  \"No\"  REBARMAT  \"A615Gr60\"  COVERTYPE  \"Preferences\"";

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe20 strip overwrites: a strip's design overwrites are a SAFE 20.1 step", () =>
            Check(EdbSave.Safe20Writes("strip CSA5: design overwrites (layer A, Column, design No, LLRF 1, rebar A615Gr60)"), "strip overwrites are not a SAFE 20.1 step"));

        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        if (!File.Exists(start)) yield break;

        // The strip's own fields and stations, its design results aside: SAFE's save cleared the base's results (each
        // station cut's S_StripStationCutDesign to 0), which the .FDB writer leaves for the next run, as with every edit.
        static List<string> Strip(string file) => ProgramFileDiff.Dump(ProgramModel.Open(file), 4, "/5/0/")
            .Where(l => !l.Contains("/Guid:") && !l.Contains("/S_StripStationCutDesign@", StringComparison.Ordinal)).ToList();

        string Save(string line, string output)
        {
            var text = E2kWriter.Write(EdbSave.Open(start));
            Check(text.Contains(Base, StringComparison.Ordinal), "the base's CSA5 does not read as Column, design Yes, LLRF 1");
            var r = EdbSave.Save(start, E2kReader.Read(text.Replace(Base, line)), output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            return output;
        }

        foreach (var (file, from, to) in new[]
        {
            ("strip-ov-design", "DESIGN  \"Yes\"  IGNOREPT  \"No\"", "DESIGN  \"No\""),
            ("strip-ov-ignorept", "IGNOREPT  \"No\"", "IGNOREPT  \"Yes\""),
            ("strip-ov-llrf", "RLLF  1 ", "RLLF  0.5 "),
        })
            yield return ($"safe20 strip overwrites: CSA5 {file} written into SAFE 20.1's RC-PN as SAFE 20.1 saved it", () =>
            {
                var theirs = Path.Combine(folder, file + ".FDB");
                if (!File.Exists(theirs)) return;
                var output = Path.Combine(Path.GetTempPath(), $"cpm-safe20-{file}.FDB");
                try
                {
                    var (ours, saved) = (Strip(Save(Base.Replace(from, to), output)), Strip(theirs));
                    var differ = ours.Zip(saved).Where(x => x.First != x.Second).Select(x => x.First + " / SAFE " + x.Second).ToList();
                    Check(ours.Count == saved.Count && differ.Count == 0, $"{ours.Count} / {saved.Count} values; " + string.Join(" | ", differ.Take(6)));
                }
                finally { File.Delete(output); }
            });

        yield return ("safe20 strip overwrites: CSA5 made a Middle Strip with nothing crossing it, as SAFE 20.1 saved strip-nocross-type", () =>
        {
            var (from, theirs) = (Path.Combine(folder, "strip-nocross-base.FDB"), Path.Combine(folder, "strip-nocross-type.FDB"));
            if (!File.Exists(from) || !File.Exists(theirs)) return;
            var text = E2kWriter.Write(EdbSave.Open(from));
            Check(text.Contains(Base, StringComparison.Ordinal), "CSA5 does not read as Column in strip-nocross-base");
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-strip-nocross-type.FDB");
            try
            {
                var r = EdbSave.Save(from, E2kReader.Read(text.Replace(Base, Base.Replace("\"Column\"", "\"Middle\""))), output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(theirs), new HashSet<int> { 9, 10, 11 });
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
            }
            finally { File.Delete(output); }
        });

        yield return ("safe20 strip overwrites: a new design type with crossing strips is refused by name (SAFE 20.1 also moves their marks)", () =>
        {
            var text = E2kWriter.Write(EdbSave.Open(start)).Replace(Base, Base.Replace("\"Column\"", "\"Middle\""));
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-strip-ov-type.FDB");
            try
            {
                var r = EdbSave.Save(start, E2kReader.Read(text), output);
                Check(!r.Written && r.Refused.Any(x => x.Contains("CSA5", StringComparison.Ordinal)), "Middle not refused: " + string.Join(" | ", r.Refused));
            }
            finally { File.Delete(output); }
        });
    }
}
