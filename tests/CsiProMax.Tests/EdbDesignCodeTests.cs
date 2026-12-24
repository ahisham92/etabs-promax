using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The Design Code of a model that already has one, for ETABS's eight designs (change by change on 00-base, 2026-12-23), each
/// against ETABS 23.2's own save of the same pick (edits3 180 to 211). The samples are beside the big-test folder (CPM_BIG_TEST),
/// which is not in the public repo.
/// </summary>
static class EdbDesignCodeTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("design codes: each code of ETABS's tables is spelled as its own list spells it, and read back as the table's name", () =>
        {
            foreach (var (kind, table, file) in new[] { ("concrete", "IS 456-2000", "IS 456:2000"), ("concrete", "CSA A233-19", "CSA A23.3-19"), ("shear_wall", "SP 63-13330-2012", "SP 63.13330.2012"),
                ("steel", "EN 1993-1-1-2005", "EN 1993-1-1:2005/A1:2014"), ("composite", "BS 5950-90", "BS 5950-1990"), ("composite", "KDS 143180-2022", "KDS 14 31 80 : 2022"), ("steel", "AISC 360-16", "AISC 360-16") })
            {
                var m = new StructuralModel { Target = "etabs" };
                ProgramForms.SetCode(m, kind, table);
                Check(ProgramForms.E2kPreferences(m, kind)["CODE"] == file, $"{table} is written {ProgramForms.E2kPreferences(m, kind)["CODE"]}");
                m.Kept!.Clear();
                Check(ProgramForms.Code(m, kind) == table, $"{file} is read as {ProgramForms.Code(m, kind)}");
            }
            // No two codes of a design share a name in the file, or one would be read as the other.
            foreach (var d in ProgramForms.Designs("etabs"))
                Check(ProgramForms.Codes("etabs", d.Kind).GroupBy(c => ProgramForms.CodeInFile("etabs", c), StringComparer.OrdinalIgnoreCase).All(g => g.Count() == 1), d.Kind);
            var safe = new StructuralModel { Target = "safe" };
            ProgramForms.SetCode(safe, "slab", "IS 456-2000");
            Check(ProgramForms.E2kPreferences(safe, "slab")["CODE"] == "IS 456-2000", "SAFE's line keeps the table's name");
        });

        yield return ("design codes: the composite walls' code picked leaves the concrete walls' code, and says how a wall goes by it", () =>
        {
            var m = new StructuralModel { Target = "etabs" };
            ProgramForms.SetCode(m, "shear_wall", "ACI 318-19");
            ProgramForms.SetCode(m, "shear_wall", ProgramForms.CompositeWallCode);
            Check(ProgramForms.Code(m, "shear_wall") == "ACI 318-19", "the concrete walls' code is " + ProgramForms.Code(m, "shear_wall"));
            var said = ProgramForms.CompositeWallNote(m);
            Check(said.Contains("0 walls") && said.Contains("stay on ACI 318-19") && said.Contains("define_shell_type"), said);
        });

        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var samples = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(folder)!)!, "edb-older-versions", "samples", "edits3");
        if (!Directory.Exists(samples)) yield break;

        // Each pick from the save before it: section 8 is then ETABS's own (its new GUIDs aside).
        foreach (var (before, after, kind, code) in new[]
        {
            ("178-modal-Ritz-Dead", "180-steel-code-AISC-LRFD93", "steel", "AISC LRFD 93"), ("180-steel-code-AISC-LRFD93", "182-conc-code-ACI318-14", "concrete", "ACI 318-14"),
            ("186-conc-code-BS8110-97", "190-compbeam-code-AISC360-05", "composite", "AISC 360-05"), ("193-compbeam-pref-360-10-DCLimit", "194-compcol-code-AISC360-10", "composite_column", "AISC 360-10"),
            ("194-compcol-code-AISC360-10", "196-slab-code-ACI318-14", "slab", "ACI 318-14"), ("196-slab-code-ACI318-14", "203-wall-code-ACI318-14", "shear_wall", "ACI 318-14"),
        })
            yield return ($"edb save: the {kind} design code {code} picked as ETABS saved {after}", () =>
            {
                var (source, etabs) = (Path.Combine(samples, before + ".EDB"), Path.Combine(samples, after + ".EDB"));
                var model = EdbSave.Open(source);
                ProgramForms.SetCode(model, kind, code);
                var output = Path.Combine(Path.GetTempPath(), "cpm-design-code-" + kind + ".EDB");
                var r = EdbSave.Save(source, model, output);
                Check(r.Written && (r.Unproven ?? []).Count == 0, string.Join(" | ", r.Refused.Concat(r.Unproven ?? [])));
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(etabs), new HashSet<int> { 9, 10, 11 }).Where(d => d.Section == 8 && d.Path.Contains("Preferences") && !d.Path.EndsWith("Guid")).ToList();
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Path}: {d.Ours} / {d.Theirs}")));
                Check(ProgramForms.Code(EdbSave.Open(output), kind) == code, "it reads back " + ProgramForms.Code(EdbSave.Open(output), kind));
                File.Delete(output);
            });

        // One preference changed on ETABS's own form, from the save before it (edits3 179 to 214). The form writes all of a code's
        // items at once, so ETABS also put back the defaults of items its text has no line for: those are named here.
        foreach (var (before, after, table, key, value, also) in new[]
        {
            ("178-modal-Ritz-Dead", "179-steel-pref-AISC360-10-PhiBend", "Steel Frame Design Preferences - AISC 360-10", "PhiBend", "0.85", ""), ("180-steel-code-AISC-LRFD93", "181-steel-pref-LRFD93-PhiBend", "Steel Frame Design Preferences - AISC LRFD 93", "PhiBend", "0.85", ""),
            ("182-conc-code-ACI318-14", "183-conc-pref-ACI318-14-PatLLF", "Concrete Frame Design Preferences - ACI 318-14", "PatLLF", "0.8", ""),
            ("186-conc-code-BS8110-97", "187-conc-pref-BS8110-GammaC", "Concrete Frame Design Preferences - BS 8110-97", "GammaC", "1.6", "125 126 127 128 129 130 131"),
            ("190-compbeam-code-AISC360-05", "191-compbeam-pref-360-05-DCLimit", "Composite Beam Design Preferences - AISC 360-05", "DCLimit", "0.95", ""),
            ("194-compcol-code-AISC360-10", "195b-compcol-pref-360-10-DCLimit-0.9", "Composite Column Design Preferences - AISC 360-10", "DCLimit", "0.9", "8 13"),
            ("196-slab-code-ACI318-14", "197-slab-pref-ACI318-14-CoverTop", "Concrete Slab Design Preferences - ACI 318-14", "CoverTop", "30", ""), ("203-wall-code-ACI318-14", "204-wall-pref-ACI318-14-PhiTen", "Shear Wall Design Preferences - ACI 318-14", "PhiTen", "0.85", ""),
            ("206-wall-code-ACI530-11", "207-wall-pref-ACI530-PhiTen", "Shear Wall Design Preferences - ACI 530-11 Masonry", "PhiTen", "0.85", "30"), ("211-wall-code-BS8110-97", "212-wall-pref-BS8110-GammaC", "Shear Wall Design Preferences - BS 8110-97", "GammaC", "1.6", ""),
            ("213-pier-ow-BS8110-P1", "214-joist-pref-SJI2010-DesProv", "Steel Joist Design Preferences - SJI-2010", "DesProv", "ASD", ""),
        })
            yield return ($"edb save: the design preference {key} {value} as ETABS saved {after}", () =>
            {
                var (source, etabs) = (Path.Combine(samples, before + ".EDB"), Path.Combine(samples, after + ".EDB"));
                var model = EdbSave.Open(source);
                Check(ProgramForms.Values(model, table).First(v => v.Field.Key == key).Value is { Length: > 0 } held && held != value, "the form shows what the file holds: " + ProgramForms.Values(model, table).First(v => v.Field.Key == key).Value);
                ProgramForms.Set(model, table, new Dictionary<string, string> { [key] = value });
                var output = Path.Combine(Path.GetTempPath(), "cpm-design-pref-" + after + ".EDB");
                var r = EdbSave.Save(source, model, output);
                Check(r.Written && (r.Unproven ?? []).Count == 0, string.Join(" | ", r.Refused.Concat(r.Unproven ?? [])));
                var kind = table.StartsWith("Composite C", StringComparison.Ordinal) ? "CompositeColumnPreferences" : table.StartsWith("Composite", StringComparison.Ordinal) ? "/CompositePreferences" : table.StartsWith("Steel J", StringComparison.Ordinal) ? "SteelJoistPreferences"
                    : table.StartsWith("Steel", StringComparison.Ordinal) ? "/SteelPreferences" : table.StartsWith("Shear", StringComparison.Ordinal) ? "WallPreferences" : table.StartsWith("Concrete S", StringComparison.Ordinal) ? "ConcreteSlabPreferences" : "/ConcretePreferences";
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(etabs), new HashSet<int> { 9, 10, 11 })
                    .Where(d => d.Section == 8 && d.Path.Contains(kind) && !d.Path.EndsWith("Guid") && !also.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(x => d.Path.EndsWith("/" + x))).ToList();
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Path}: {d.Ours} / {d.Theirs}")));
                Check(ProgramForms.Values(EdbSave.Open(output), table).First(v => v.Field.Key == key).Value == value, "it reads back");
                File.Delete(output);
            });

        yield return ("edb save: every preference with a known place is written and reads back, choices and names too", () =>
        {
            var source = Path.Combine(samples, "178-modal-Ritz-Dead.EDB");
            var model = EdbSave.Open(source);
            var set = new Dictionary<string, Dictionary<string, string>>
            {
                ["Steel Frame Design Preferences - AISC 360-10"] = new() { ["MultiMethod"] = "Envelopes", ["FrameType"] = "BRBF", ["SDC"] = "E", ["DesProv"] = "ASD", ["SRedMethod"] = "No Modification", ["PlugWelded"] = "No", ["OmegaTF"] = "2.1", ["MaxIter"] = "4", ["LLRat"] = "400" },
                ["Shear Wall Design Preferences - ACI 318-19"] = new() { ["CriticalSection"] = "Story1", ["IgnorePu"] = "Yes", ["NumCurves"] = "20" },
                ["Shear Wall Design Preferences - AISC 360-22 Composite"] = new() { ["PhiTen"] = "0.85" },
                ["Composite Beam Design Preferences - AISC 360-16"] = new() { ["MinPCC"] = "30", ["Occupancy"] = "Church", ["StudPos"] = "Weak Position", ["AxialForce"] = "Yes", ["DrivingForce"] = "70" },
                ["Concrete Slab Design Preferences - ACI 318-19"] = new() { ["InnerLayer"] = "Layer A", ["SlabType"] = "One Way", ["UserStress"] = "Yes", ["InitTopTen"] = "4", ["IgnorePu"] = "No" },
            };
            foreach (var (table, values) in set) ProgramForms.Set(model, table, values);
            Check(ProgramForms.E2kPreferences(model, "composite")["OCCUPANCYCATEGORY"] == "CHURCH" && ProgramForms.E2kPreferences(model, "steel")["LLDEFLECTIONLIMIT"] == "400", "the text the Engine writes says the same");
            var output = Path.Combine(Path.GetTempPath(), "cpm-design-prefs-every.EDB");
            var r = EdbSave.Save(source, model, output);
            Check(r.Written, string.Join(" | ", r.Refused));
            var back = EdbSave.Open(output);
            foreach (var (table, values) in set)
                foreach (var (key, value) in values)
                    Check(ProgramForms.Values(back, table).First(v => v.Field.Key == key).Value == value, $"{table} {key}: {ProgramForms.Values(back, table).First(v => v.Field.Key == key).Value}, not {value}");
            File.Delete(output);
        });

        yield return ("edb save: a code no save of ETABS's picked is written the same way, and said to be not proven; the joists' too", () =>
        {
            var source = Path.Combine(samples, "179-steel-pref-AISC360-10-PhiBend.EDB");
            var model = EdbSave.Open(source);
            Check(ProgramForms.Code(model, "joist") == "SJI-2010", "the joists' code is read: " + ProgramForms.Code(model, "joist"));
            ProgramForms.SetCode(model, "joist", "SJI 100-2020");
            ProgramForms.SetCode(model, "concrete", "Chinese 2010");
            var output = Path.Combine(Path.GetTempPath(), "cpm-design-code-two.EDB");
            var r = EdbSave.Save(source, model, output);
            Check(r.Written && r.Unproven!.Count(u => u.Contains("design code")) == 2, string.Join(" | ", r.Refused.Concat(r.Unproven ?? [])));
            var diffs = ProgramFileDiff.Of(ProgramModel.Open(source), ProgramModel.Open(output), new HashSet<int> { 9, 10, 11 }).Where(d => d.Section == 8 && d.Path.Contains("Preferences")).ToList();
            Check(diffs.Count == 2 && diffs.All(d => d.Theirs.Contains("SJI 100-2020") || d.Theirs.Contains("Chinese 2010")), string.Join(" | ", diffs.Select(d => $"{d.Path}: {d.Ours} / {d.Theirs}")));
            var back = EdbSave.Open(output);
            Check(ProgramForms.Code(back, "joist") == "SJI 100-2020" && ProgramForms.Code(back, "concrete") == "Chinese 2010", "read back");
            File.Delete(output);
        });
    }
}
