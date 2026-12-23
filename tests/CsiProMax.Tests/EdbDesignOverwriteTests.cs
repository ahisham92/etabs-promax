using System.Text.RegularExpressions;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Design overwrites a model already has (Design > ... > View/Revise Overwrites, 2026-12-23), against ETABS 23.2's own saves PR00 to
/// PR07, each under a code of its own with every overwrite at a value of its own. The saves are beside the big-test folder
/// (CPM_BIG_TEST), which is not in the public repo; log.txt of each holds what ETABS's own table says of it ("BACK").
/// </summary>
static class EdbDesignOverwriteTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>A table's row as ETABS gave it back in a save's log.</summary>
    static Dictionary<string, string> Back(string log, string table) =>
        File.ReadLines(log).Last(l => Regex.IsMatch(l, "BACK\\d? " + Regex.Escape(table))) is var line
            ? line[(line.IndexOf(": ", line.IndexOf("BACK", StringComparison.Ordinal), StringComparison.Ordinal) + 2)..].Split("; ").Select(x => x.Split('=', 2)).ToDictionary(x => x[0], x => x[1]) : [];

    static Dictionary<string, string> RowOf(Assign a, string start) => a.Tables?.FirstOrDefault(t => t.Key.StartsWith(start, StringComparison.Ordinal)).Value?[0] ?? [];

    static void Same(Dictionary<string, string> etabs, Dictionary<string, string> ours, string what, Func<string, double> scale)
    {
        foreach (var (key, said) in etabs)
        {
            if (key == "UniqueName" || said.Length == 0 || said is "Program Determined" || key is "DoDesign" && said == "Yes" || key is "IgnorePT" && said == "No") continue;
            var mine = ours.GetValueOrDefault(key) ?? "nothing";
            var same = double.TryParse(said, System.Globalization.CultureInfo.InvariantCulture, out var x) ? double.TryParse(mine, System.Globalization.CultureInfo.InvariantCulture, out var y) && Math.Abs(x * scale(key) - y) < 1e-6 * Math.Max(1, y) : said == mine;
            Check(same, $"{what} {key}: ETABS says {said}, the Engine {mine}");
        }
    }

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var saves = Path.Combine(Path.GetDirectoryName(folder)!, "tonight", "sapsaves26", "results", "PREFS");
        if (!Directory.Exists(saves)) yield break;

        foreach (var name in Enumerable.Range(0, 8).Select(i => $"PR0{i}"))
            yield return ($"edb save: design overwrites of a beam, a column and a slab as ETABS saved {name}: read, taken off and put back", () =>
            {
                var (source, log) = (Path.Combine(saves, name, name + ".EDB"), Path.Combine(saves, name, "log.txt"));
                var model = EdbSave.Open(source);
                var names = EdbModel.E2kWithNames(ProgramFile.Read(source)).Names;
                LineAssign Frame(StructuralModel m, string unique) => m.LineAssigns.Single(a => names.Frames.GetValueOrDefault((a.Label, a.Story)) == unique);
                AreaAssign Slab(StructuralModel m) => m.AreaAssigns.Single(a => names.Areas.GetValueOrDefault((a.Label, a.Story)) == "1");
                void AsEtabs(StructuralModel m)
                {
                    Same(Back(log, "Concrete Beam Overwrites"), RowOf(Frame(m, "31"), "Concrete Beam"), "beam", _ => 1);
                    Same(Back(log, "Concrete Column Overwrites"), RowOf(Frame(m, "22"), "Concrete Column"), "column", _ => 1);
                    Same(Back(log, "Concrete Slab Design Overwrites - Finite"), RowOf(Slab(m), "Concrete Slab"), "slab", k => k.EndsWith("Cov", StringComparison.Ordinal) ? 1000 : 1); // the log is in m, the file in mm
                }
                AsEtabs(model);
                Check(model.LineAssigns.Count(a => a.Tables?.Keys.Any(k => k.Contains("Overwrites", StringComparison.Ordinal)) == true) == 2, "only the two frames have overwrites");

                var (off, on) = (Path.Combine(Path.GetTempPath(), $"cpm-overwrites-{name}-off.EDB"), Path.Combine(Path.GetTempPath(), $"cpm-overwrites-{name}-on.EDB"));
                var had = new[] { (Assign)Frame(model, "31"), Frame(model, "22"), Slab(model) }.Select(a => a.Tables).ToList();
                foreach (var a in new[] { (Assign)Frame(model, "31"), Frame(model, "22"), Slab(model) }) a.Tables = null;
                var r = EdbSave.Save(source, model, off);
                Check(r.Refused.Count == 0 && r.Edits.Count == 3, $"taken off: {string.Join("; ", r.Refused.Concat(r.Edits))}");
                var bare = EdbSave.Open(off);
                Check(!bare.LineAssigns.Cast<Assign>().Concat(bare.AreaAssigns).Any(a => a.Tables?.Keys.Any(k => k.Contains("Overwrites", StringComparison.Ordinal)) == true), "no overwrite is left");
                (Frame(bare, "31").Tables, Frame(bare, "22").Tables, Slab(bare).Tables) = (had[0], had[1], had[2]);
                r = EdbSave.Save(off, bare, on);
                Check(r.Refused.Count == 0, $"put back: {string.Join("; ", r.Refused)}");
                AsEtabs(EdbSave.Open(on));
                var differ = ProgramFileDiff.Of(ProgramModel.Open(on), ProgramModel.Open(source), new HashSet<int> { 9, 11 }).Where(d => d.Section == 4 && d.Path.Contains("2463542F", StringComparison.Ordinal) || d.Path.Contains("Shell@30/1", StringComparison.Ordinal)).ToList();
                Check(differ.Count == 0, "ETABS's own records: " + string.Join("; ", differ.Take(5).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
                File.Delete(off); File.Delete(on);
            });

        // As the engineer does it on a model that has them: each overwrite set, then changed to another value, then taken off.
        var small = Path.Combine(folder, "models", "etabs-small-00-base.EDB");
        if (File.Exists(small))
            foreach (var kind in new[] { "beam", "column", "slab" })
                yield return ($"edb save: single changes to a {kind}'s design overwrites on 00-base are written, one at a time", () =>
                {
                    var work = Path.Combine(Path.GetTempPath(), $"cpm-overwrites-single-{kind}.EDB");
                    File.Copy(small, work, overwrite: true);
                    var model = EdbSave.Open(work);
                    var concrete = model.FrameSections.Where(x => model.Materials.Any(m => m.Name == x.Material && m.Type.Equals("Concrete", StringComparison.OrdinalIgnoreCase))).Select(x => x.Name).ToHashSet();
                    var at = kind == "slab" ? (Assign)model.AreaAssigns.First(a => model.Area(a.Label)?.Kind == AreaKind.Floor)
                        : model.LineAssigns.First(a => a.Section is { } s && concrete.Contains(s) && model.Line(a.Label)?.Kind == (kind == "beam" ? LineKind.Beam : LineKind.Column));
                    var table = kind == "slab" ? ProgramForms.SlabOverwrites : ProgramForms.OverwriteTables("etabs", "concrete", ProgramForms.Code(model, "concrete")).First(t => t.Contains(kind == "beam" ? "Beam" : "Column", StringComparison.Ordinal));
                    var picks = EdbModel.OverwriteChoices(table);
                    var (written, wrong) = (0, new List<string>());
                    foreach (var (key, _) in AssignTables.Tables[table].Fields.Where(f => f.Key is not ("Type" or "DesignSect" or "Torsion" or "RebarMat")))
                    {
                        // A slab's cover is its own only with User Specified.
                        Dictionary<string, string> With(string v) => key.EndsWith("Cov", StringComparison.Ordinal) ? new() { ["CoverType"] = "User Specified", [key] = v } : new() { [key] = v };
                        foreach (var v in (picks.TryGetValue(key, out var listed) ? Enumerable.Reverse(listed) : key.EndsWith("Cov", StringComparison.Ordinal) ? ["31", "42.5"] : ["0.83", "0.71"]).Append(""))
                        {
                            var before = EdbSave.Open(work);
                            var mine = kind == "slab" ? (Assign)before.AreaAssigns.Single(a => a.Label == ((AreaAssign)at).Label && a.Story == at.Story) : before.LineAssigns.Single(a => a.Label == ((LineAssign)at).Label && a.Story == at.Story);
                            AssignTables.Set(mine, new Dictionary<string, List<Dictionary<string, string>>> { [table] = v.Length == 0 ? [] : [With(v)] });
                            var r = EdbSave.Save(work, before, work + ".out");
                            if (r.Refused.Count > 0) { wrong.Add($"{key} {v}: {r.Refused[0]}"); continue; }
                            if (r.Written) { File.Move(work + ".out", work, overwrite: true); written++; }
                        }
                    }
                    File.Delete(work);
                    Check(wrong.Count == 0 && written > 10, $"{written} written, {wrong.Count} not: {string.Join("; ", wrong.Take(6))}");
                });

        yield return ("edb save: a design overwrite no save has shown is refused by its name, and one inferred is said to be not proven", () =>
        {
            var source = Path.Combine(saves, "PR00", "PR00.EDB");
            var output = Path.Combine(Path.GetTempPath(), "cpm-overwrites-refused.EDB");
            var model = EdbSave.Open(source);
            var beam = model.LineAssigns.First(a => RowOf(a, "Concrete Beam").Count > 0);
            RowOf(beam, "Concrete Beam")["DesignSect"] = "COL400";
            var r = EdbSave.Save(source, model, output);
            Check(r.Refused.Any(x => x.Contains("DesignSect", StringComparison.Ordinal)), string.Join("; ", r.Refused.Concat(r.Edits)));
            RowOf(beam, "Concrete Beam").Remove("DesignSect");
            RowOf(beam, "Concrete Beam")["IgnorePu"] = "No";
            r = EdbSave.Save(source, model, output);
            Check(r.Refused.Count == 0 && (r.Unproven ?? []).Any(x => x.Contains("IgnorePu", StringComparison.Ordinal)), string.Join("; ", r.Refused.Concat(r.Edits)) + " / " + string.Join("; ", (r.Unproven ?? [])));
            Check(RowOf(EdbSave.Open(output).LineAssigns.Single(a => a.Label == beam.Label && a.Story == beam.Story), "Concrete Beam")["IgnorePu"] == "No", "read back");
            File.Delete(output);
        });
    }
}
