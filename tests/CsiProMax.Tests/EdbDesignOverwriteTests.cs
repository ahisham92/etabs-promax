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

    /// <summary>Every row of the code's table ETABS gave back is the Engine's; the overwrites taken off are gone, and put back
    /// they are ETABS's own records.</summary>
    static void AsSaved(string folder, string name, string design, int count)
    {
        var source = Path.Combine(folder, name + ".EDB");
        var model = EdbSave.Open(source);
        var names = EdbModel.E2kWithNames(ProgramFile.Read(source)).Names;
        var (m, k) = (ModelUnits.LengthM(model.Units.Length)!.Value, ModelUnits.ForceKn(model.Units.Force)!.Value);
        var code = design == "Concrete" ? "ACI 318-19" : "AISC 360-16";
        var rows = File.ReadLines(Path.Combine(folder, "log.txt")).Where(l => Regex.IsMatch(l, $"BACK\\d? {design}.* - {code}: "))
            .Select(l => (Table: Regex.Match(l, "BACK\\d? (.*?): ").Groups[1].Value, Row: l[(l.IndexOf(": ", l.IndexOf("BACK", StringComparison.Ordinal), StringComparison.Ordinal) + 2)..].Split("; ").Select(x => x.Split('=', 2)).ToDictionary(x => x[0], x => x[1])))
            .GroupBy(x => (x.Table, x.Row["UniqueName"])).Select(g => g.Last()).ToList();
        Check(rows.Count > 0, "the log has rows");
        // The log is in kN and m, the file in its own units.
        double Scale(string key) => key is "Fy" or "BeamFy" or "BeamFu" ? m * m / k : key is "AddDLLoad" or "AddLLLoad" or "ColateralLoad" ? m * m / k : key is "Mn3" or "Mn2" ? 1 / (k * m)
            : key is "Pnc" or "Pnt" or "Vn2" or "Vn3" ? 1 / k : key == "SpecCamber" || key.EndsWith("Abs", StringComparison.Ordinal) || key is "MaxDepth" or "MinDepth" or "MaxWidth" or "MinWidth" ? 1 / m : 1;
        LineAssign Frame(StructuralModel x, string unique) => x.LineAssigns.Single(a => names.Frames.GetValueOrDefault((a.Label, a.Story)) == unique);
        // What ETABS shows beside an item it took no value for, or that is 0 because it is left to the program.
        static bool Shown(KeyValuePair<string, string> x) => x.Value is not ("0" or "No") && x.Key is not ("LLRFCond" or "PlateFy" or "MaxStudsPerRow" or "StudCapacity" or "FreeEdge" or "Type" or "CompSteelGirder" or "CalculateCamber")
            && !x.Key.StartsWith("Deck", StringComparison.Ordinal) && !x.Key.EndsWith("Freq", StringComparison.Ordinal);
        void AsEtabs(StructuralModel x)
        {
            foreach (var (table, row) in rows)
                Same(row.Where(y => Shown(y) && !(design == "Composite Beam" && y.Key == "LLRF")).ToDictionary(), RowOf(Frame(x, row["UniqueName"]), table), $"{table} {row["UniqueName"]}", Scale);
        }
        AsEtabs(model);
        var with = model.LineAssigns.Where(a => a.Tables?.Keys.Any(t => t.Contains("Overwrites", StringComparison.Ordinal)) == true).ToList();
        Check(with.Count == rows.Count, $"{with.Count} frames have overwrites, {rows.Count} in the log");
        Check(with.All(a => a.Tables!.Values.First()[0].Count >= count), $"{string.Join(", ", with.Select(a => a.Tables!.Values.First()[0].Count))} items read");
        var had = with.Select(a => (a.Label, a.Story, a.Tables)).ToList();
        var (off, on) = (Path.Combine(Path.GetTempPath(), $"cpm-overwrites-{name}-off.EDB"), Path.Combine(Path.GetTempPath(), $"cpm-overwrites-{name}-on.EDB"));
        foreach (var a in with) a.Tables = null;
        var r = EdbSave.Save(source, model, off);
        Check(r.Refused.Count == 0 && r.Edits.Count == with.Count, $"taken off: {string.Join("; ", r.Refused.Concat(r.Edits))}");
        var bare = EdbSave.Open(off);
        Check(!bare.LineAssigns.Any(a => a.Tables?.Keys.Any(t => t.Contains("Overwrites", StringComparison.Ordinal)) == true), "no overwrite is left");
        foreach (var (label, story, tables) in had) bare.LineAssigns.Single(a => a.Label == label && a.Story == story).Tables = tables;
        r = EdbSave.Save(off, bare, on);
        Check(r.Refused.Count == 0, $"put back: {string.Join("; ", r.Refused)}");
        AsEtabs(EdbSave.Open(on));
        var differ = ProgramFileDiff.Of(ProgramModel.Open(on), ProgramModel.Open(source), new HashSet<int> { 9, 11 })
            .Where(d => d.Path.Contains("2463542F", StringComparison.OrdinalIgnoreCase) || d.Path.Contains("C7CA06FE", StringComparison.OrdinalIgnoreCase) || d.Path.Contains("CompositeOverwrite", StringComparison.Ordinal) || d.Path.Contains("CompositeColumnData", StringComparison.Ordinal))
            .Where(d => !d.Path.Contains("CompositeEnvelope", StringComparison.Ordinal)).ToList();
        Check(differ.Count == 0, $"ETABS's own records, {differ.Count}: " + string.Join("; ", differ.Take(8).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
        File.Delete(off); File.Delete(on);
    }

    /// <summary>A pier's or spandrel's rows of a save are what ETABS's own table says; taken off they are gone, and put back they are
    /// ETABS's own record.</summary>
    static void WallAsSaved(string folder, string name, bool pier)
    {
        var source = Path.Combine(folder, name + ".EDB");
        var table = $"Shear Wall {(pier ? "Pier" : "Spandrel")} Design Overwrites - ACI 318-19";
        var model = EdbSave.Open(source);
        var m = ModelUnits.LengthM(model.Units.Length)!.Value;
        var etabs = Back(Path.Combine(folder, "log.txt"), table);
        void AsEtabs(StructuralModel x)
        {
            var row = x.DefinitionTables?.GetValueOrDefault(table)?.Single(r => r[pier ? "Pier" : "Spandrel"] == etabs[pier ? "Pier" : "Spandrel"] && r["Story"] == etabs["Story"]) ?? throw new Exception("no row of " + table);
            Same(etabs.Where(y => y.Value is not ("0" or "No") && !y.Key.StartsWith("PierSec", StringComparison.Ordinal) && y.Key is not ("Material" or "DesignCheck" or "PTMax" or "PCMax" or "SDGrade")).ToDictionary(), row, name, k => k is "LLRF" ? 1 : 1 / m);
            Check(row["DoDesign"] == "Yes" && row["Seismic"] == "Yes", "Design and Seismic at Yes");
            Check(pier ? row.GetValueOrDefault("CheckCompBlock", "No") == etabs["CheckCompBlock"] : row.Count == 20, $"{row.Count} items read");
        }
        AsEtabs(model);
        var (off, on) = (Path.Combine(Path.GetTempPath(), $"cpm-overwrites-{name}-off.EDB"), Path.Combine(Path.GetTempPath(), $"cpm-overwrites-{name}-on.EDB"));
        var rows = model.DefinitionTables![table];
        // These piers have a general section, which is theirs to keep: where its two pier sections are kept is not known.
        if (pier) model.DefinitionTables[table] = [rows.Single().Where(x => x.Key is "Pier" or "Story" or "PierSecType").ToDictionary()];
        else model.DefinitionTables.Remove(table);
        var r = EdbSave.Save(source, model, off);
        Check(r.Refused.Count == 0 && r.Edits.Count == 1, $"taken off: {string.Join("; ", r.Refused.Concat(r.Edits))}");
        var bare = EdbSave.Open(off);
        Check(pier ? bare.DefinitionTables![table].Single() is { Count: 3 } left && left["PierSecType"] == "General Reinforcing Section" : bare.DefinitionTables?.ContainsKey(table) != true, "no overwrite is left");
        (bare.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[table] = rows;
        r = EdbSave.Save(off, bare, on);
        Check(r.Refused.Count == 0, $"put back: {string.Join("; ", r.Refused)}");
        AsEtabs(EdbSave.Open(on));
        var differ = ProgramFileDiff.Of(ProgramModel.Open(on), ProgramModel.Open(source), new HashSet<int> { 9, 11 }).Where(d => d.Path.Contains("WallOverwrite", StringComparison.Ordinal) || d.Path.Contains("SpandrelOverwrite", StringComparison.Ordinal))
            // The form's 521.92 is 521.9200000000001 in the save: the same to its fifteenth figure.
            .Where(d => !(double.TryParse(d.Ours, System.Globalization.CultureInfo.InvariantCulture, out var x) && double.TryParse(d.Theirs, System.Globalization.CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) <= 1e-12 * Math.Abs(y))).ToList();
        Check(differ.Count == 0, $"ETABS's own record, {differ.Count}: " + string.Join("; ", differ.Take(8).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
        File.Delete(off); File.Delete(on);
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

        // Steel frames, composite beams and composite columns: OW00 to OW16, three saves of each under AISC 360-16.
        var more = Path.Combine(Path.GetDirectoryName(saves)!, "PREFS2");
        foreach (var (name, table, frames, count) in new[]
        {
            ("OW00", "Steel Frame", new[] { "3", "4" }, 40), ("OW07", "Steel Frame", ["3", "4"], 40), ("OW14", "Steel Frame", ["3", "4"], 40),
            ("OW01", "Composite Beam", ["1"], 20), ("OW08", "Composite Beam", ["1"], 20), ("OW15", "Composite Beam", ["1"], 20),
            ("OW02", "Composite Column", ["2"], 24), ("OW09", "Composite Column", ["2"], 24), ("OW16", "Composite Column", ["2"], 24),
            ("OW05", "Concrete", ["5", "11"], 0), ("OW12", "Concrete", ["5", "11"], 0), ("OW19", "Concrete", ["5", "11"], 0),
        })
            if (File.Exists(Path.Combine(more, name, name + ".EDB")))
                yield return ($"edb save: {table} design overwrites as ETABS saved {name}: read, taken off and put back", () => AsSaved(Path.Combine(more, name), name, table, count));

        foreach (var (name, pier) in new[] { ("OW03", true), ("OW10", true), ("OW17", true), ("OW04", false), ("OW11", false), ("OW18", false) })
            if (File.Exists(Path.Combine(more, name, name + ".EDB")))
                yield return ($"edb save: {(pier ? "pier" : "spandrel")} design overwrites as ETABS saved {name}: read, taken off and put back", () => WallAsSaved(Path.Combine(more, name), name, pier));

        // A36-Part4's piers: 34 with bars 20 and 14 left to be checked and 3 with bars 12 designed, as ETABS's own table and .e2k of them say.
        var samples = Path.GetFullPath(Path.Combine(folder, "..", "..", "edb-older-versions", "samples"));
        var a36 = Path.Combine(samples, "edits4", "a36", "421-EQZ-ASCE710.EDB");
        static List<Dictionary<string, string>> Piers(StructuralModel m) => m.DefinitionTables!.Single(t => t.Key.StartsWith("Shear Wall Pier Design Overwrites", StringComparison.Ordinal)).Value;
        static string Line(Dictionary<string, string> r) => string.Join("; ", r.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value));
        if (File.Exists(a36))
            yield return ("edb save: a pier's section type, bars and Design or Check are read as ETABS shows them (A36-Part4)", () =>
            {
                var rows = Piers(EdbSave.Open(a36));
                Check(rows.Count == 37 && rows.All(r => r["PierSecType"] == "Uniform Reinforcing Section" && r["ClearCover"] == "0.025"), $"{rows.Count} rows: {Line(rows[0])}");
                Check(rows.Count(r => r["EndBar"] == "20" && r["EdgeBar"] == "14" && r["EdgeBarSpc"] == "0.15" && !r.ContainsKey("DesignCheck")) == 34
                    && rows.Count(r => r["EndBar"] == "12" && r["EdgeBar"] == "12" && r["EdgeBarSpc"] == "0.25" && r["DesignCheck"] == "Design") == 3, "the bars ETABS's table has: " + Line(rows[0]));
            });
        // The run copy's piers, one with an LLRF of its own (J05): another one given bars alone becomes the user's Uniform pier, then every
        // item; and what cannot be written is refused by its name.
        var j05 = Path.Combine(samples, "defs-J", "J05-pier-llrf.EDB");
        if (File.Exists(j05))
            yield return ("edb save: a pier's section type, bars, Design or Check, sizes and steel limits are written (J05)", () =>
            {
                var model = EdbSave.Open(j05);
                var had = Line(Piers(model).Single());
                var pier = new Dictionary<string, string> { ["Pier"] = "W9", ["Story"] = "LVL 05-TOC", ["EndBar"] = "20" };
                Piers(model).Add(pier);
                var (first, second) = (Path.Combine(Path.GetTempPath(), "cpm-pier-1.EDB"), Path.Combine(Path.GetTempPath(), "cpm-pier-2.EDB"));
                Dictionary<string, string> Mine(StructuralModel m) => Piers(m).Single(r => r["Pier"] == "W9");
                var r = EdbSave.Save(j05, model, first);
                Check(r.Refused.Count == 0, "one bar: " + string.Join("; ", r.Refused));
                model = EdbSave.Open(first);
                Check(Line(Mine(model)) is "ClearCover=0.03; DesignCheck=Design; DoDesign=Yes; EdgeBar=16; EdgeBarSpc=0.2; EndBar=20; Pier=W9; PierSecType=Uniform Reinforcing Section; Story=LVL 05-TOC" or
                    "ClearCover=0.03; DesignCheck=Design; EdgeBar=16; EdgeBarSpc=0.2; EndBar=20; Pier=W9; PierSecType=Uniform Reinforcing Section; Story=LVL 05-TOC", "one bar: " + Line(Mine(model)));

                foreach (var (k, v) in new[] { ("EndBar", "25"), ("EdgeBar", "14"), ("EdgeBarSpc", "0.15"), ("ClearCover", "0.04"), ("DesignCheck", "Check"), ("PierSecType", "Simplified C and T"), ("PTMax", "0.05"), ("PCMax", "0.03"), ("LLRF", "0.8") }) Mine(model)[k] = v;
                var sizes = new[] { "ThkBot", "LenBot", "DB1LBot", "DB2LBot", "DB1RBot", "DB2RBot", "ThkTop", "LenTop", "DB1LTop", "DB2LTop", "DB1RTop", "DB2RTop" };
                for (var i = 0; i < sizes.Length; i++) Mine(model)[sizes[i]] = "0." + (301 + 2 * i);
                var given = Line(Mine(model));
                r = EdbSave.Save(first, model, second);
                Check(r.Refused.Count == 0, "every item: " + string.Join("; ", r.Refused));
                model = EdbSave.Open(second);
                Check(Line(Mine(model)) == given, $"read back {Line(Mine(model))}, given {given}");
                Check(Line(Piers(model).Single(x => x["Pier"] != "W9")) == had, "the other pier keeps its own");
                var w = ProgramModel.Open(second).Section(8).All("WallOverwrite").Single(x => x.Items![24].Number == -2).Items!;
                Check(w[69].Number == -10 && w[70].Number == -5 && w[27].Number == -2 && w[71].Double == -0.15 && w[54].Double == -0.301 && w[65].Double == -0.323 && w[67].Double == -0.05, $"the places: {w[69].Number} {w[70].Number} {w[27].Number} {w[54].Double}");

                (Mine(model)["PierSecType"], Piers(model).Single(x => x["Pier"] != "W9")["EndBar"]) = ("General Reinforcing Section", "99");
                Piers(model).Add(new() { ["Pier"] = "W9", ["Story"] = "ROOF-TOC", ["SDGrade"] = "Grade I" });
                var no = EdbSave.Save(second, model, first).Refused;
                Check(no.Count == 3 && new[] { "General Reinforcing Section", "EndBar 99", "SDGrade Grade I" }.All(x => no.Any(n => n.Contains(x, StringComparison.Ordinal))), "each refused by its name: " + string.Join("; ", no));

                Piers(model).RemoveAll(x => x["Pier"] == "W9");
                Piers(model)[0].Remove("EndBar");
                r = EdbSave.Save(second, model, first);
                Check(r.Refused.Count == 0, "taken off: " + string.Join("; ", r.Refused));
                Check(Line(Piers(EdbSave.Open(first)).Single()) == had, "only the pier with an LLRF is left");
                File.Delete(first); File.Delete(second);
            });

        // A spandrel ETABS has worked out but nobody has overwritten (E1), given every item: the record OW04 has.
        var e1 = Path.GetFullPath(Path.Combine(saves, "..", "..", "..", "..", "tonight", "results", "E1", "E1.EDB"));
        if (File.Exists(e1) && File.Exists(Path.Combine(more, "OW04", "OW04.EDB")))
            yield return ("edb save: a spandrel's first design overwrites are written as ETABS writes them (OW04)", () =>
            {
                const string table = "Shear Wall Spandrel Design Overwrites - ACI 318-19";
                var (etabs, output) = (Path.Combine(more, "OW04", "OW04.EDB"), Path.Combine(Path.GetTempPath(), "cpm-overwrites-spandrel.EDB"));
                var row = EdbSave.Open(etabs).DefinitionTables![table].Single();
                var model = EdbSave.Open(e1);
                Check(model.DefinitionTables?.ContainsKey(table) != true, "E1 has no spandrel overwrite");
                (model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[table] = [row];
                var r = EdbSave.Save(e1, model, output);
                Check(r.Refused.Count == 0, string.Join("; ", r.Refused));
                var ours = ProgramModel.Open(output).Section(8).All("SpandrelOverwrite").Single(x => x.Field("LLRF")!.Double < 0);
                var theirs = ProgramModel.Open(etabs).Section(8).All("SpandrelOverwrite").Single(x => x.Field("LLRF")!.Double < 0);
                // The same whole numbers and bytes; a length the same to its fifteenth figure (521.92 is 521.9200000000001 in the save).
                static bool Alike(Value x, Value y) => x.Kind == RecordLayouts.Kind.Double ? Math.Abs(x.Double - y.Double) <= 1e-12 * Math.Abs(y.Double) : x.Number == y.Number && Convert.ToHexString(x.Bytes) == Convert.ToHexString(y.Bytes);
                var at = Enumerable.Range(0, theirs.Items!.Count).Where(k => theirs.Items[k] != theirs.Field("Name") && theirs.Items[k] != theirs.Field("Colour") && !Alike(ours.Items![k], theirs.Items[k])).ToList();
                Check(at.Count == 0, "fields other than OW04's: " + string.Join(", ", at));
                File.Delete(output);
            });

        foreach (var name in new[] { "OW04", "OW11", "OW18" })
            if (File.Exists(Path.Combine(more, name, name + ".EDB")))
                yield return ($"edb save: strip design overwrites with user specified covers as ETABS saved {name}: read, taken off and put back", () =>
                {
                    var source = Path.Combine(more, name, name + ".EDB");
                    static string LineOf(StructuralModel m) => m.Passthrough.Concat(m.UnparsedLines.Select(u => new RawSection { Heading = u.Key, Lines = u.Value })).SelectMany(x => x.Lines).First(l => l.Contains("SLABSTRIPDESIGNOVERWRITES", StringComparison.Ordinal));
                    static string Words(string l) => Regex.Replace(l.Trim(), "\\s+", " ");
                    var model = EdbSave.Open(source);
                    Check(Words(LineOf(model)) == Words(File.ReadLines(Path.Combine(more, name, name + ".e2k")).First(l => l.Contains("SLABSTRIPDESIGNOVERWRITES", StringComparison.Ordinal))), LineOf(model));
                    var s = SlabDefs.Strips(model).Single(x => x.Covers is not null);
                    void Put(StructuralModel m, (double, double)? covers) => SlabDefs.SetStrip(m, s.Name, s.Story, s.Layer, s.Plan, s.WidthLeft, s.WidthRight, s.DesignType, s.Design, s.IgnorePT, s.RebarMaterial, s.Llrf, s.EndLeft, s.EndRight, covers);
                    var (off, on) = (Path.Combine(Path.GetTempPath(), $"cpm-strip-{name}-off.EDB"), Path.Combine(Path.GetTempPath(), $"cpm-strip-{name}-on.EDB"));
                    Put(model, null);
                    var r = EdbSave.Save(source, model, off);
                    Check(r.Refused.Count == 0, "covers from the preferences: " + string.Join("; ", r.Refused));
                    var bare = EdbSave.Open(off);
                    Check(LineOf(bare).Contains("\"Preferences\"", StringComparison.Ordinal), LineOf(bare));
                    Put(bare, s.Covers);
                    r = EdbSave.Save(off, bare, on);
                    Check(r.Refused.Count == 0, "covers of the user's: " + string.Join("; ", r.Refused));
                    var differ = ProgramFileDiff.Of(ProgramModel.Open(on), ProgramModel.Open(source), new HashSet<int> { 9, 11 }).Where(d => d.Path.Contains("StressCheck", StringComparison.Ordinal)).ToList();
                    Check(differ.Count == 0, "ETABS's own strip: " + string.Join("; ", differ.Take(6).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}")));
                    File.Delete(off); File.Delete(on);
                });

        yield return ("edb save: a design overwrite no save has shown is refused by its name, and one inferred is said to be not proven", () =>
        {
            var source = Path.Combine(saves, "PR00", "PR00.EDB");
            var output = Path.Combine(Path.GetTempPath(), "cpm-overwrites-refused.EDB");
            var model = EdbSave.Open(source);
            var beam = model.LineAssigns.First(a => RowOf(a, "Concrete Beam").Count > 0);
            RowOf(beam, "Concrete Beam")["DesignSect"] = "NO SUCH SECTION";
            var r = EdbSave.Save(source, model, output);
            Check(r.Refused.Any(x => x.Contains("DesignSect", StringComparison.Ordinal)), string.Join("; ", r.Refused.Concat(r.Edits)));
            RowOf(beam, "Concrete Beam").Remove("DesignSect");
            var slab = model.AreaAssigns.First(x => RowOf(x, ProgramForms.SlabOverwrites).Count > 0);
            var material = model.Materials.First(x => x.Name != RowOf(slab, ProgramForms.SlabOverwrites).GetValueOrDefault("RebarMat")).Name;
            RowOf(slab, ProgramForms.SlabOverwrites)["RebarMat"] = material;
            r = EdbSave.Save(source, model, output);
            Check(r.Refused.Count == 0 && (r.Unproven ?? []).Any(x => x.Contains("rebar material", StringComparison.Ordinal)), string.Join("; ", r.Refused.Concat(r.Edits)) + " / " + string.Join("; ", (r.Unproven ?? [])));
            Check(RowOf(EdbSave.Open(output).AreaAssigns.Single(x => x.Label == slab.Label && x.Story == slab.Story), ProgramForms.SlabOverwrites)["RebarMat"] == material, "read back");
            File.Delete(output);
        });
    }
}
