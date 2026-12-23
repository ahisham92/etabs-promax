using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>Strip-based design overwrites in SAFE 20.1's own file, as SAFE 20.1 saved CSA5 of its RC-PN example (Ehab's
/// table saves strip-ov-design, -ignorept, -llrf, -type, -type-a6, -type-b5, strip-nocross-*, base-tablesave, branch ehab/safe20-own-saves,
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
            ("strip-layer", "LAYER  \"A\"", "LAYER  \"B\""),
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

        // A whole file written from one save and compared with SAFE 20.1's own, results aside (sections 9-11).
        void Whole(string fromFile, string savedFile, string strip, string from, string to)
        {
            var (start2, theirs) = (Path.Combine(folder, fromFile + ".FDB"), Path.Combine(folder, savedFile + ".FDB"));
            if (!File.Exists(start2) || !File.Exists(theirs)) return;
            var text = E2kWriter.Write(EdbSave.Open(start2));
            var line = text.Split('\n').Select(l => l.TrimEnd('\r')).FirstOrDefault(l => l.TrimStart().StartsWith($"SLABSTRIPDESIGNOVERWRITES  \"{strip}\"", StringComparison.Ordinal) && l.Contains(from, StringComparison.Ordinal))
                ?? throw new Exception($"{strip} does not read with {from} in {fromFile}");
            var output = Path.Combine(Path.GetTempPath(), $"cpm-safe20-{savedFile}.FDB");
            try
            {
                var r = EdbSave.Save(start2, E2kReader.Read(text.Replace(line, line.Replace(from, to))), output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(theirs), new HashSet<int> { 9, 10, 11 })
                    .Where(d => !d.Path.Contains("/S_StripStationCutDesign@", StringComparison.Ordinal)).ToList();
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
            }
            finally { File.Delete(output); }
        }

        yield return ("safe20 strip overwrites: CSA5 made a Middle Strip with nothing crossing it, as SAFE 20.1 saved strip-nocross-type", () =>
            Whole("strip-nocross-base", "strip-nocross-type", "CSA5", "\"Column\"", "\"Middle\""));
        // SAFE 20.1 calls No Design "None" and keeps Design at 1 (field 3 alone, 1 to 0).
        yield return ("safe20 strip overwrites: CSA5 made None with nothing crossing it, as SAFE 20.1 saved strip-nocross-nodesign", () =>
            Whole("strip-nocross-base", "strip-nocross-nodesign", "CSA5", "DESIGNTYPE  \"Column\"  ", ""));
        foreach (var (save, strip) in new[] { ("strip-ov-type", "CSA5"), ("strip-ov-type-a6", "CSA6"), ("strip-ov-type-b5", "CSB5") })
            yield return ($"safe20 strip overwrites: {strip} made a Middle Strip with strips crossing it, as SAFE 20.1 saved {save}", () =>
                Whole("base-tablesave", save, strip, "\"Column\"", "\"Middle\""));
        // And back: SAFE 20.1's own Middle CSA5 made Column again is base-tablesave.
        yield return ("safe20 strip overwrites: strip-ov-type's CSA5 made Column again is base-tablesave", () =>
            Whole("strip-ov-type", "base-tablesave", "CSA5", "\"Middle\"", "\"Column\""));

        yield return ("safe20 strip overwrites: None with strips crossing it is written and said to be not proven", () =>
        {
            var text = E2kWriter.Write(EdbSave.Open(start)).Replace(Base, Base.Replace("DESIGNTYPE  \"Column\"  ", ""));
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-strip-none-crossed.FDB");
            try
            {
                var r = EdbSave.Save(start, E2kReader.Read(text), output);
                Check(r.Written && (r.Unproven ?? []).Any(x => x.Contains("CSA5", StringComparison.Ordinal)), "None: " + string.Join(" | ", r.Refused.Concat(r.Unproven ?? [])));
            }
            finally { File.Delete(output); }
        });
    }
}
