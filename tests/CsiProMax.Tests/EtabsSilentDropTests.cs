
/// <summary>Silent drops on ETABS models turned into what the program does (0.4.113 run bugs 4, 7, 8, Ehab 2026-12-07).</summary>
static class EtabsSilentDropTests
{
    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb save: a live load reduction or connection preference change is said, not dropped", () =>
        {
            var a = new CsiProMax.Model.StructuralModel();
            var b = new CsiProMax.Model.StructuralModel { Kept = new() { ["model|LIVE LOAD REDUCTION"] = [new() { ["Method"] = "None" }] } };
            var said = CsiProMax.ProgramFiles.EdbSave.TableRowRefusals(a, b);
            if (!said.Any(s => s.Contains("Live Load Reduction"))) throw new Exception("not said: " + string.Join("; ", said));
        });
        yield return ("tool programs: a general reference line is SAP2000's only", () =>
        {
            if (CsiProMax.Assistant.Tools.ToolPrograms.Has(CsiProMax.Model.ProgramOptions.Etabs, "general_reference_line")) throw new Exception("offered on ETABS");
            if (!CsiProMax.Assistant.Tools.ToolPrograms.Has(CsiProMax.Model.ProgramOptions.Sap2000, "general_reference_line")) throw new Exception("not on SAP2000");
        });
        yield return ("analysis defs: the same P-Delta method again changes nothing", () =>
        {
            var m = new CsiProMax.Model.StructuralModel();
            CsiProMax.Model.AnalysisDefs.SetPDelta(m, "none", []);
            var s = m.Passthrough.SelectMany(p => p.Lines).ToList();
            var i = s.FindIndex(l => l.Contains("PDELTA"));
            m.Passthrough.First(p => p.Lines.Contains(s[i])).Lines[m.Passthrough.First(p => p.Lines.Contains(s[i])).Lines.IndexOf(s[i])] = "   PDELTA  METHOD  \"NONE\"";
            var before = string.Join("\n", m.Passthrough.SelectMany(p => p.Lines));
            CsiProMax.Model.AnalysisDefs.SetPDelta(m, "none", []);
            if (string.Join("\n", m.Passthrough.SelectMany(p => p.Lines)) != before) throw new Exception("the file's line was rewritten");
        });
        // A joint's own diaphragm is read from its record as ETABS exports it (edits3 140; 0.4.113 bug 16).
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } samples && File.Exists(Path.Combine(samples, "edits3", "140-joint-diaphragm-D2.EDB")))
            yield return ("edb read: a joint's own diaphragm, as ETABS 23.2 exports it", () =>
            {
                var text = CsiProMax.E2k.E2kWriter.Write(CsiProMax.ProgramFiles.EdbSave.Open(Path.Combine(samples, "edits3", "140-joint-diaphragm-D2.EDB")));
                if (!System.Text.RegularExpressions.Regex.IsMatch(text, @"POINTASSIGN\s+""1""\s+""Story2""\s+DIAPH\s+""D2""")) throw new Exception("no DIAPH D2 on joint 1 at Story2");
            });
    }
}
