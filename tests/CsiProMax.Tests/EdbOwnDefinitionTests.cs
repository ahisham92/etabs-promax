using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>What the model already uses, renamed or deleted: the tests only renamed and deleted what they had just made, so
/// the save's refusals of a real model's own sections, materials and patterns were never seen (Ahmed 2026-12-23). The first
/// tests read ETABS's own .e2k and run everywhere; the last ones need 00-base. Every case on the real files is in
/// EdbOwnDefinitionCases (the every-option test).</summary>
static class EdbOwnDefinitionTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string? Base() => new[] { "/mnt/project-files/pc-captures/tonight/bases/00-base.EDB", "/tmp/models/etabs-small-00-base.EDB",
        Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } s ? Path.Combine(s, "edits", "00-base.EDB") : "" }.FirstOrDefault(File.Exists);

    static StructuralModel Sample() => E2kReader.Read(File.ReadAllText(Path.Combine(SourceText.Root(), "tests", "CsiProMax.Tests", "samples", "etabs23-default.e2k")));

    static int Named(StructuralModel m, string word, string name) => E2kWriter.Write(m).Split('\n').Select(E2kText.Tokenize)
        .Count(t => Enumerable.Range(1, Math.Max(0, t.Count - 1)).Any(i => t[i - 1].EndsWith(word, StringComparison.Ordinal) && E2kText.Unquote(t[i]) == name));

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("own definitions: a renamed material is followed by decks, bars and every section made of it", () =>
        {
            var m = Sample();
            foreach (var (was, now) in new[] { ("C30/37", "CPM-C"), ("S355", "CPM-S"), ("DefaultRebar_500", "CPM-R") })
            {
                var uses = Named(m, "MATERIAL", was);
                PropertyDefs.MaterialRenamed(m, was, now);
                m.Materials.Find(x => x.Name == was)!.Name = now;
                Check(uses > 1 && Named(m, "MATERIAL", was) == 0 && Named(m, "MATERIAL", now) == uses, $"{was}: {uses} uses, {Named(m, "MATERIAL", was)} left, {Named(m, "MATERIAL", now)} followed");
            }
        });
        yield return ("own definitions: a renamed load pattern is followed by a shell uniform load set", () =>
        {
            var m = Sample();
            m.Passthrough.Add(new RawSection { Heading = LoadSets.Heading, Lines = { "  SHELLUNIFORMLOADSET \"Offices\"  LOADPAT \"Dead\"  VALUE 3.5" } });
            PropertyDefs.PatternRenamed(m, "Dead", "CPM-D");
            Check(LoadSets.Sets(m)["Offices"] is [("CPM-D", 3.5)], "the set's pattern: " + LoadSets.Sets(m)["Offices"][0].Pattern);
        });
        if (Base() is not { } source) yield break;
        yield return ("own definitions: sections, a material and a pattern the model uses renamed in one save, said not proven (00-base)", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
            try
            {
                var m = EdbSave.Open(source);
                var frame = m.LineAssigns.Select(a => m.FrameSections.Find(s => s.Name == a.Section)).First(s => s is { } f && f.Get("SHAPE") == "Concrete Rectangular")!;
                var material = frame.Material;
                PropertyDefs.SetShape(m, "CPM-F", frame.Name, "Concrete Rectangular", material, new Dictionary<string, double> { ["D"] = frame.Number("D")!.Value, ["B"] = frame.Number("B")!.Value });
                PropertyDefs.MaterialRenamed(m, material, "CPM-M");
                m.Materials.Find(x => x.Name == material)!.Name = "CPM-M";
                var r = EdbSave.Save(source, m, output);
                Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused));
                Check(r.Edits.Count(e => e.StartsWith("rename ", StringComparison.Ordinal) && e.EndsWith("[not proven]", StringComparison.Ordinal)) == 2, "said: " + string.Join(" | ", r.Edits));
                var back = EdbSave.Open(output);
                Check(back.LineAssigns.Exists(a => a.Section == "CPM-F") && Named(back, "MATERIAL", material) == 0, "read back as the Engine's");
            }
            finally { File.Delete(output); }
        });
        yield return ("own definitions: a pattern deleted and another added before one save are not taken for a rename (00-base)", () =>
        {
            var (one, two) = (Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB"), Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB"));
            try
            {
                var m = EdbSave.Open(source);
                m.AddLoadPattern("CPM-EQ", "Seismic", 0);
                Check(EdbSave.Save(source, m, one).Refused.Count == 0, "CPM-EQ added");
                m = EdbSave.Open(one);
                m.LoadPatterns.RemoveAll(p => p.Name == "CPM-EQ");
                m.LoadCases.RemoveAll(c => c.Name == "CPM-EQ");
                m.AddLoadPattern("CPM-TEMP", "Temperature", 0);
                var r = EdbSave.Save(one, m, two);
                Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused));
                Check(!r.Edits.Any(e => e.StartsWith("rename ", StringComparison.Ordinal)), "said: " + string.Join(" | ", r.Edits));
            }
            finally { File.Delete(one); File.Delete(two); }
        });
        yield return ("own definitions: a renamed material keeps its grade, and one nothing is made of is renamed and changed at once (00-base)", () =>
        {
            string Temp() => Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
            var (one, two, three) = (Temp(), Temp(), Temp());
            try
            {
                var steel = new Dictionary<string, double> { ["WEIGHTPERVOLUME"] = 7.7e-05, ["E"] = 210000, ["U"] = 0.3, ["FY"] = 355, ["FU"] = 510 };
                var m = EdbSave.Open(source);
                PropertyDefs.SetMaterial(m, "CPM-MW1", null, "Steel", "CPM-MW1", steel);
                Check(EdbSave.Save(source, m, one).Refused.Count == 0, "CPM-MW1 added");
                m = EdbSave.Open(one);
                PropertyDefs.SetMaterial(m, "CPM-MW2", "CPM-MW1", "Steel", "CPM-MW1", steel);
                var r = EdbSave.Save(one, m, two);
                Check(r.Written && r.Refused.Count == 0, "renamed, its grade kept, refused: " + string.Join(" | ", r.Refused));
                Check(EdbSave.Open(two).Materials.Find(x => x.Name == "CPM-MW2")?.Get("GRADE") == "CPM-MW1", "the grade is CPM-MW1");
                m = EdbSave.Open(one);
                PropertyDefs.SetMaterial(m, "CPM-MW3", "CPM-MW1", "Steel", "CPM-MW3", new Dictionary<string, double>(steel) { ["E"] = 205000, ["FY"] = 275 });
                r = EdbSave.Save(one, m, three);
                Check(r.Written && r.Refused.Count == 0, "renamed and changed, refused: " + string.Join(" | ", r.Refused));
                var back = EdbSave.Open(three).Materials.Find(x => x.Name == "CPM-MW3")!;
                Check(back.Get("GRADE") == "CPM-MW3" && back.Number("FY") == 275 && back.Number("E") == 205000, "the new grade and values");
            }
            finally { File.Delete(one); File.Delete(two); File.Delete(three); }
        });
        yield return ("own definitions: a concrete the model uses is given another strength and modulus, said not proven (00-base)", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
            try
            {
                var m = EdbSave.Open(source);
                var c = m.Materials.First(x => x.IsConcrete);
                foreach (var (key, value) in new[] { ("FC", c.Number("FC")!.Value * 1.1), ("E", c.Number("E")!.Value * 1.05) })
                    foreach (var l in c.Lines) for (var i = 0; i + 1 < l.Count; i++) if (l[i] == key) l[i + 1] = E2kText.Number(value);
                var r = EdbSave.Save(source, m, output);
                Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused));
                Check(r.Edits.Contains($"material {c.Name}: values changed [not proven]"), "said: " + string.Join(" | ", r.Edits));
                Check(EdbSave.Open(output).Materials.Find(x => x.Name == c.Name)!.Number("FC") == c.Number("FC"), "the strength read back");
            }
            finally { File.Delete(output); }
        });
        yield return ("own definitions: a story of another height takes its curved beam along (00-base)", () =>
        {
            string Temp() => Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
            var (one, two) = (Temp(), Temp());
            try
            {
                var m = EdbSave.Open(source);
                var line = m.Lines.First(l => l.Kind == LineKind.Beam && m.LineAssigns.Exists(a => a.Label == l.Label && a.Story == m.Stories[^1].Name));
                var (i, j, story) = (m.Point(line.PointI)!, m.Point(line.PointJ)!, m.Stories[^1].Name);
                var z = m.Elevation(m.Stories.Count - 1);
                (m.Curves ??= []).Add(new CurveData { Label = line.Label, Story = story, Points = [[i.X, i.Y, z], [j.X, j.Y, z], [(i.X + j.X) / 2 + (j.Y - i.Y) / 4, (i.Y + j.Y) / 2 - (j.X - i.X) / 4, z]] });
                var r = EdbSave.Save(source, m, one);
                Check(r.Refused.Count == 0, "curved, refused: " + string.Join(" | ", r.Refused));
                m = EdbSave.Open(one);
                m.Stories[^1].Height += 500;
                foreach (var p in m.Curves![0].Points) p[2] += 500;
                r = EdbSave.Save(one, m, two);
                Check(r.Written && r.Refused.Count == 0, "raised, refused: " + string.Join(" | ", r.Refused));
                Check(r.Unproven?.Any(u => u.Contains("curved beam", StringComparison.Ordinal)) == true, "said not proven");
            }
            finally { File.Delete(one); File.Delete(two); }
        });
        yield return ("own definitions: a beam's end moved and its story raised before one save (00-base)", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
            try
            {
                var m = EdbSave.Open(source);
                var top = m.Stories[^1].Name;
                var line = m.Lines.First(l => l.Kind == LineKind.Beam && m.LineAssigns.Exists(a => a.Label == l.Label && a.Story == top));
                var i = m.Point(line.PointI)!;
                var name = m.Points.Select(p => int.TryParse(p.Name, out var n) ? n : 0).Max() + 1;
                m.Points.Add(new PlanPoint { Name = name.ToString(), X = i.X - 700, Y = i.Y - 300 });
                line.PointI = name.ToString();
                m.Stories[^1].Height += 100;
                var r = EdbSave.Save(source, m, output);
                Check(!r.Refused.Any(x => x.Contains("not a story level", StringComparison.Ordinal)), "refused: " + string.Join(" | ", r.Refused));
                Check(r.Written, "written: " + string.Join(" | ", r.Refused));
            }
            finally { File.Delete(output); }
        });
        yield return ("own definitions: an auto select list no member takes is deleted with its members' lines (00-base)", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
            try
            {
                var m = EdbSave.Open(source);
                Check(m.FrameSections.RemoveAll(x => x.Name == "A-LatCol") == 1, "00-base has A-LatCol");
                foreach (var raw in m.Passthrough) raw.Lines.RemoveAll(l => l.Contains("AUTOSECTION", StringComparison.Ordinal) && l.Contains("\"A-LatCol\"", StringComparison.Ordinal));
                var r = EdbSave.Save(source, m, output);
                Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused));
            }
            finally { File.Delete(output); }
        });
    }
}
