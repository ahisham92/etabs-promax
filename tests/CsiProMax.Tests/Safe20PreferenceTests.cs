using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// SAFE 20.1's slab design preferences, design code and cracking options in its own file: Ehab's slab-pref (Phi Shear 0.7),
/// slab-pref-cover (Clear Cover Top 1), slab-pref-code (ACI 318-14) and cracking (Tension Reinforcing 0.0025) saves of
/// RC-PN (issue 784, 2026-12-22), each set by the form's own row and compared with his save. Needs CPM_SAFE20_OWN = the
/// saves folder.
/// </summary>
static class Safe20PreferenceTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    const string Slab = "Concrete Slab Design Preferences - ACI 318-19", Cracking = "Analysis Options - Cracking Analysis Options";

    // What the form's OK sets in the frame preferences beside what was typed (Ehab's README): left as they are.
    static readonly string[] FormsOwn = [.. new[] { 9, 22, 26, 30, 31, 32, 40 }.Select(k => "/Concrete/ConcretePreferences@12/" + k), "/13/5", "SelectedStories"];

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        if (!File.Exists(start)) yield break;

        EdbSave.Result Save(Action<StructuralModel> change, string output)
        {
            var m = EdbSave.Open(start);
            m.Target = ProgramOptions.Safe;
            change(m);
            return EdbSave.Save(start, m, output);
        }

        foreach (var (name, change) in new (string, Action<StructuralModel>)[]
        {
            ("slab-pref", m => ProgramForms.Set(m, Slab, new Dictionary<string, string> { ["PhiShear"] = "0.7" })),
            ("slab-pref-cover", m => ProgramForms.Set(m, Slab, new Dictionary<string, string> { ["CoverTop"] = "1" })),
            ("slab-pref-code", m => ProgramForms.SetCode(m, "slab", "ACI 318-14")),
            ("cracking", m => SafeTables.Set(m, SafeTables.Prefix + Cracking, "", [new Dictionary<string, string> { ["Minimum Tension Ratio"] = "0.0025", ["Minimum Compression Ratio"] = "0", ["Reinforcement Source"] = "User and Designed" }])),
        })
        {
            var saved = Path.Combine(folder, name + ".FDB");
            if (!File.Exists(saved)) continue;
            yield return ($"safe20 preferences: {name} as SAFE 20.1 saved it", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), $"cpm-safe20-{name}.FDB");
                try
                {
                    var r = Save(change, output);
                    Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                    // Section 1's other differences (grid and story records) are in every SAFE save.
                    var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(saved), new HashSet<int> { 6, 9, 10, 11 })
                        .Where(d => (d.Section != 1 || d.Path.Contains("RunArray", StringComparison.Ordinal)) && !FormsOwn.Any(o => d.Path.EndsWith(o, StringComparison.Ordinal) || o == "SelectedStories" && d.Path.Contains(o, StringComparison.Ordinal))).ToList();
                    Check(diffs.Count == 0, string.Join(" | ", diffs.Take(8).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
                }
                finally { File.Delete(output); }
            });
        }

        yield return ("safe20 preferences: an item SAFE has read is written, one no save shows is said to be not proven, a row the file already holds is no change", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-pref-no.FDB");
            var no = Save(m => ProgramForms.Set(m, Slab, new Dictionary<string, string> { ["PhiTen"] = "0.8" }), output);
            Check(!ProgramForms.Fields(ProgramOptions.Safe, Slab).Exists(x => x.Key == "PatLLF") && ProgramForms.Fields(ProgramOptions.Etabs, Slab).Exists(x => x.Key == "PatLLF"), "SAFE's slab preferences have no pattern live load factor, ETABS's have");
            Check(no.Written && (no.Unproven ?? []).Count == 0, "PhiTen: " + string.Join(" | ", no.Refused.Concat(no.Unproven ?? [])));
            File.Delete(output);
            var bottom = Save(m => ProgramForms.Set(m, Slab, new Dictionary<string, string> { ["CoverBot"] = "1" }), output);
            Check(bottom.Written && (bottom.Unproven ?? []).Count == 0, "CoverBot: " + string.Join(" | ", bottom.Refused.Concat((bottom.Unproven ?? []))));
            File.Delete(output);
            var ratio = Save(m => ProgramForms.Set(m, Cracking, new Dictionary<string, string> { ["MinCompRat"] = "0.001" }), output);
            Check(ratio.Written && (ratio.Unproven ?? []).Any(x => x.Contains("least compression rebar", StringComparison.Ordinal)), "MinCompRat: " + string.Join(" | ", ratio.Refused.Concat(ratio.Unproven ?? [])));
            File.Delete(output);
            // Another code of the form's list, and back: the ACI factors stay in the file meanwhile.
            var british = Save(m => ProgramForms.SetCode(m, "slab", "BS 8110-97"), output);
            Check(british.Written && (british.Unproven ?? []).Any(x => x.Contains("BS 8110-97", StringComparison.Ordinal)), "BS 8110-97: " + string.Join(" | ", british.Refused.Concat(british.Unproven ?? [])));
            var m2 = EdbSave.Open(output);
            Check(ProgramForms.Code(m2, "slab") == "BS 8110-97", "the code reads back as " + ProgramForms.Code(m2, "slab"));
            ProgramForms.SetCode(m2, "slab", "ACI 318-19");
            var home = EdbSave.Save(output, m2, output + ".2");
            Check(home.Written && ProgramFileDiff.Of(ProgramModel.Open(output + ".2"), ProgramModel.Open(start), new HashSet<int> { 1, 6, 9, 10, 11 }).Count == 0, "back to ACI 318-19: " + string.Join(" | ", home.Refused));
            File.Delete(output); File.Delete(output + ".2");
            var newer = Save(m => ProgramForms.SetCode(m, "slab", "ACI 318-25"), output);
            Check(!newer.Written && newer.Refused.Any(x => x.Contains("newer than SAFE 20.1", StringComparison.Ordinal)), "SAFE 20.1 took ACI 318-25");
            File.Delete(output);
            var same = Save(m => ProgramForms.Set(m, Cracking, new Dictionary<string, string> { ["MinTenRat"] = "0.0018" }), output);
            Check(same.Refused.Count == 0 && !same.Written && same.Held?.Contains(Cracking) == true, "the file's own ratio: " + string.Join(" | ", same.Refused));
        });
    }
}
