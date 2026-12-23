using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>A hyperstatic case on Springs in SAFE 20.1's own file: support field 11 is 0 for Springs and 1 for Restraints. Ehab's API save case-hyper.FDB (CPM-PT and its hyperstatic CPM-HYP added to SAFE
/// 20's RC-PN example) and his table save case-hyper-restraints.FDB, branch ehab/safe20-own-saves, issue 784, 2026-12-15.
/// Needs CPM_SAFE20_OWN = the saves folder (not in the repository).</summary>
static class Safe20HyperstaticTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        var springs = Path.Combine(folder, "case-hyper.FDB");
        var restraints = Path.Combine(folder, "case-hyper-restraints.FDB");
        if (!File.Exists(start) || !File.Exists(springs)) yield break;

        yield return ("safe20 hyperstatic: SAFE 20.1's 0 reads as Springs and its 1 as Restraints", () =>
        {
            Check(E2kWriter.Write(EdbSave.Open(springs)).Contains("HYPERSTATICSUPPORT  \"Springs\"", StringComparison.Ordinal), "case-hyper.FDB's CPM-HYP is not on Springs");
            if (File.Exists(restraints))
                Check(E2kWriter.Write(EdbSave.Open(restraints)).Contains("HYPERSTATICSUPPORT  \"Restraints\"", StringComparison.Ordinal), "case-hyper-restraints.FDB's CPM-HYP is not on Restraints");
        });

        var kept = Path.Combine(folder, "safe20-not-proven-saved.FDB");
        if (File.Exists(kept))
            yield return ("safe20 hyperstatic: a Springs case that SAFE 20.1 saved a second time is still on Springs", () =>
                Check(EdbSave.Open(kept).LoadCases.Single(c => c.Name == "NP-Hyper").Lines.Any(l => l.Contains("\"Springs\"")), "NP-Hyper is not on Springs"));

        yield return ("safe20 hyperstatic: a case on Restraints is written and reads back so", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-hyper-restraints.FDB");
            try
            {
                var model = EdbSave.Open(springs);
                model.LoadCases.Add(new CsiProMax.Model.LoadCase { Name = "CPM-R", Lines = [["TYPE", "\"Hyperstatic\"", "HYPERSTATICCASE", "\"CPM-PT\"", "HYPERSTATICSUPPORT", "\"Restraints\"", "HYPERSTATICSF", "1"]] });
                var r = EdbSave.Save(springs, model, output);
                Check(r.Written && r.Refused.Count == 0, "not written: " + string.Join(" | ", r.Refused));
                Check(EdbSave.Open(output).LoadCases.Single(c => c.Name == "CPM-R").Lines.Any(l => l.Contains("\"Restraints\"")), "CPM-R is not on Restraints");
            }
            finally { File.Delete(output); }
        });

        yield return ("safe20 hyperstatic: CPM-PT and its hyperstatic CPM-HYP on Springs written into RC-PN as SAFE 20.1 saved them", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-hyperstatic.FDB");
            try
            {
                // The base with the save's three changes (the save's log line left out): the pattern, its case and the hyperstatic.
                var text = E2kWriter.Write(EdbSave.Open(start)).Split('\n').ToList();
                text.Insert(text.FindLastIndex(l => l.TrimStart().StartsWith("LOADPATTERN ", StringComparison.Ordinal)) + 1, "  LOADPATTERN  \"CPM-PT\"  TYPE  \"Prestress-Final\"  SELFWEIGHT  0");
                text.InsertRange(text.FindLastIndex(l => l.TrimStart().StartsWith("LOADCASE ", StringComparison.Ordinal)) + 1, [
                    "  LOADCASE  \"CPM-PT\"  TYPE  \"Linear Static\"  INITCOND  \"NONE\"", "  LOADCASE  \"CPM-PT\"  LOADPAT  \"CPM-PT\"  SF  1",
                    "  LOADCASE  \"CPM-HYP\"  TYPE  \"Hyperstatic\"  HYPERSTATICCASE  \"CPM-PT\"  HYPERSTATICSUPPORT  \"Springs\"  HYPERSTATICSF  1"]);
                var r = EdbSave.Save(start, E2kReader.Read(string.Join("\n", text)), output);
                Check(r.Written && r.Edits.Any(e => e.StartsWith("add hyperstatic case CPM-HYP", StringComparison.Ordinal)), "not written: " + string.Join(" | ", r.Refused) + " / " + string.Join(" | ", r.Edits));
                // SAFE's own save kept the base's results and the run's ~LLRF pattern and case, which the Engine's save
                // clears (its "results cleared" steps): so section 6 is compared by the three records the save made, field
                // by field, with the GUIDs and the places that ~LLRF moves (the base case's in field 10, a load's pattern, the case's own index) left out.
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(springs), new HashSet<int> { 1, 6, 8, 9, 10, 11 })
                    .Where(d => !(d.Section == 3 && d.Path.EndsWith("/Selected", StringComparison.Ordinal))).ToList();
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(8).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
                var (ours, theirs) = (ProgramModel.Open(output).Section(6), ProgramModel.Open(springs).Section(6));
                foreach (var (list, name) in new[] { (0, "CPM-PT"), (3, "CPM-PT"), (3, "CPM-HYP") })
                {
                    Value Find(Value s6) => s6.Items![list].Items!.Single(r => r.Field("Name")?.Text == name);
                    var (a, b) = (Flat(Find(ours)), Flat(Find(theirs)));
                    var bad = a.Keys.Union(b.Keys).Where(k => k != "/10" && a.GetValueOrDefault(k) != b.GetValueOrDefault(k)).ToList();
                    Check(bad.Count == 0, $"{name} (list {list}): " + string.Join(" | ", bad.Take(6).Select(k => $"{k}: {a.GetValueOrDefault(k)} / {b.GetValueOrDefault(k)}")));
                }
                Check(Flat(ours.Items![3].Items!.Single(r => r.Field("Name")?.Text == "CPM-HYP"))["/10"] == (ours.Items[3].Items!.FindIndex(r => r.Field("Name")?.Text == "CPM-PT") + 1).ToString(), "CPM-HYP's base case is not CPM-PT");
            }
            finally { File.Delete(output); }
        });
    }

    /// <summary>A record's fields by path, as text, with the GUIDs and the places of other records left out of the paths.</summary>
    static Dictionary<string, string> Flat(Value v)
    {
        var all = new Dictionary<string, string>();
        void Walk(Value x, string path)
        {
            if (x.Items is { } items) { for (var i = 0; i < items.Count; i++) Walk(items[i], path + "/" + (items[i].Name ?? i.ToString())); return; }
            all[path] = x.Bytes.Length > 0 ? Convert.ToHexString(x.Bytes) : x.Number.ToString();
        }
        Walk(v, "");
        foreach (var k in all.Keys.Where(k => k.Split('/').Skip(1).Any(p => p is "Guid" or "MassSourceGuid" or "LoadName" or "CaseIndex")).ToList()) all.Remove(k);
        return all;
    }
}
