using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>Load case and combination changes written into SAFE's own files (Ahmed 2026-12-17, the SAFE every-command
/// test): a Modal - Eigen case of other modes, a pattern of a type held only by SAFE's own ~LLRF and a pattern's type
/// changed on SAFE 20.1; cases and combinations added and deleted on SAFE 22.7's files (format 23.01). The real-file part
/// needs CPM_SAFE20_OWN = Ehab's SAFE 20.1 saves folder and CPM_SAFE2301 = a SAFE 22.7 .FDB (neither is in the repository).</summary>
static class SafeCaseWriterTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe cases: the case and combination steps derived for SAFE 22.7's and 23's files", () =>
        {
            foreach (var step in new[] { "add modal eigen case CPM-MOD (12 to 3 modes)", "add nonlinear static case CPM-NL", "add hyperstatic case CPM-HYP of CPM-PT",
                "convert combination CPM-NL to the nonlinear static case CPM-NL-NL", "delete load case CPM-LC3", "delete combination CPM-U3", "load pattern LP: type Super Dead (was Live)", "load pattern LP: self weight 1" })
                Check(EdbSave.SafeDerived(step), $"{step} is not a derived SAFE step");
            Check(!EdbSave.SafeDerived("add response spectrum case CPM-RS on Modal") && !EdbSave.SafeDerived("add buckling case CPM-BUCK (3 modes)"), "a case kind SAFE's files never showed is let through");
            Check(EdbSave.Safe20Derived("load pattern LP: type Super Dead (was Live)"), "a pattern's type is not a SAFE 20.1 step");
        });

        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is { Length: > 0 } folder && File.Exists(Path.Combine(folder, "safe20-RC-PN-asis.FDB")))
        {
            var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
            foreach (var (name, line, step, back) in new[]
            {
                ("a Modal - Eigen case of 12 to 3 modes", "LOADCASE \"CPM-MODM\" TYPE \"Modal - Eigen\" INITCOND \"NONE\"\nLOADCASE \"CPM-MODM\" MAXMODES 12 MINMODES 3 EIGENSHIFTFREQ 0 EIGENCUTOFF 0 EIGENTOL 0.000000001", "add modal eigen case CPM-MODM (12 to 3 modes)", "\"CPM-MODM\".*MINMODES\\s+3"),
                ("a load pattern of type Other", "LOADPATTERN \"CPM-OTH\" TYPE \"Other\" SELFWEIGHT 0", "add load pattern CPM-OTH (Other)", "LOADPATTERN\\s+\"CPM-OTH\"\\s+TYPE\\s+\"Other\""),
            })
                yield return ($"safe cases: {name} written into SAFE 20.1's RC-PN and read back", () => Written(start, t => Add(t, line), step, back));
            // The file's first live pattern made Super Dead, as define_load_pattern type did it in the every-option test.
            yield return ("safe cases: a load pattern's type changed in SAFE 20.1's RC-PN and read back", () =>
            {
                var live = new System.Text.RegularExpressions.Regex(@"LOADPATTERN\s+""([^""]+)""\s+TYPE\s+""Live""");
                Written(start, t => live.Replace(t, m => { return m.Value[..^"\"Live\"".Length] + "\"Super Dead\""; }, 1), "load pattern ", @"TYPE\s+""Super Dead""");
            });
        }

        if (Environment.GetEnvironmentVariable("CPM_SAFE2301") is { Length: > 0 } s1 && File.Exists(s1))
            foreach (var (name, line, step) in new[]
            {
                ("a nonlinear static case", "LOADCASE \"CPM-NL\" TYPE \"Nonlinear Static\"\nLOADCASE \"CPM-NL\" LOADPAT \"01 - SW\" SF 1", "add nonlinear static case CPM-NL"),
            })
                yield return ($"safe cases: {name} written into a SAFE 22.7 file and read back", () => Written(s1, t => Add(t, line), step, null));
    }

    static string Add(string text, string lines)
    {
        // The new lines go after the file's own load case lines, where the reader keeps them.
        var all = text.Split('\n').ToList();
        var at = all.FindLastIndex(l => l.TrimStart().StartsWith("LOADCASE ", StringComparison.Ordinal)) + 1;
        all.InsertRange(at, lines.Split('\n').Select(l => "  " + l));
        return string.Join("\n", all);
    }

    static void Written(string start, Func<string, string> change, string step, string? readBack)
    {
        var text = change(E2kWriter.Write(EdbSave.Open(start)));
        var output = Path.Combine(Path.GetTempPath(), "cpm-safe-cases-" + Guid.NewGuid().ToString("N")[..8] + ".FDB");
        try
        {
            var r = EdbSave.Save(start, E2kReader.Read(text), output);
            Check(r.Written && r.Edits.Any(e => e.StartsWith(step, StringComparison.Ordinal)), "not written: " + string.Join(" | ", r.Refused) + " / " + string.Join(" | ", r.Edits));
            if (readBack is not null) Check(System.Text.RegularExpressions.Regex.IsMatch(E2kWriter.Write(EdbSave.Open(output)), readBack), $"{readBack} did not read back");
        }
        finally { File.Delete(output); }
    }
}
