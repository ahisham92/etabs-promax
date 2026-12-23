using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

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

    /// <summary>What differs between two records, but for what ETABS works out by itself as it opens or saves a file: GUIDs, a
    /// material's stress-strain curve, a frame section's outline, and an isotropic material's second and third E and its G,
    /// which its API leaves at the old value and the Engine keeps in step.</summary>
    static void Unlike(Value a, Value b, string path, List<string> differ)
    {
        if (b.Name is "Guid" or "SSCurves" or "Polygons" || path.EndsWith("FrameSection/88", StringComparison.Ordinal)) return;
        if (b.Class == "MaterialTemperature") { Unlike(a.Field("E")!.Items![0], b.Field("E")!.Items![0], path + "/E", differ); return; }
        if (a.Items is { } x && b.Items is { } y)
        {
            if (x.Count != y.Count) { differ.Add($"{path}: {x.Count} and {y.Count} items"); return; }
            for (var i = 0; i < x.Count; i++) Unlike(x[i], y[i], $"{path}/{y[i].Class ?? y[i].Name ?? i.ToString()}", differ);
            return;
        }
        var same = a.Items is null && b.Items is null && (a.Kind == Kind.Double && b.Kind == Kind.Double
            ? Math.Abs(a.Double - b.Double) <= 1e-12 * Math.Max(1, Math.Abs(b.Double)) : a.Text == b.Text && a.Number == b.Number && (a.Bytes ?? []).AsSpan().SequenceEqual(b.Bytes ?? []));
        if (!same) differ.Add($"{path}: {a.Text ?? a.Number.ToString()} and ETABS's {b.Text ?? b.Number.ToString()}");
    }

    /// <summary>ETABS's file from before, given the model ETABS saved after, is written as ETABS saved it, with nothing refused or said not proven.</summary>
    static void AsEtabs(string before, string theirs, Func<string, bool> counts)
    {
        var output = Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
        try
        {
            var r = EdbSave.Save(before, EdbSave.Open(theirs), output);
            Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused));
            Check(!r.Edits.Any(e => e.EndsWith("[not proven]", StringComparison.Ordinal)) && r.Unproven is null or { Count: 0 }, "said not proven: " + string.Join(" | ", r.Edits));
            var differ = new List<string>();
            var (a, b) = (ProgramModel.Open(output), ProgramModel.Open(theirs));
            for (var s = 1; s <= 9; s++) Unlike(a.Section(s), b.Section(s), "section " + s, differ);
            differ.RemoveAll(d => !counts(d));
            Check(differ.Count == 0, string.Join(" | ", differ.Take(6)));
        }
        finally { File.Delete(output); }
    }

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
        // ETABS 23.2's own saves of one model before and after (2026-12-23): the Engine given the model after writes the same file.
        const string renames = "/mnt/project-files/pc-captures/tonight/results/RENAMES";
        const string strips = "/mnt/project-files/pc-captures/tonight/results/STRIPS";
        // Of the strips and the slab rebar, the records themselves and what each joint lists: STW0 and 00-base were not saved by this ETABS
        // before, so its section and frame records are worked out again in every save after them. A deleted story leaves the grids as they
        // were drawn and the last run's lists of joints and frames, which ETABS draws and works out again.
        static bool Drawn(string d) => d.Contains("/S_PTStressCheckData", StringComparison.Ordinal) || d.Contains("/SlabRebar", StringComparison.Ordinal) || d.StartsWith("section 4/0", StringComparison.Ordinal);
        foreach (var (before, after, what, counts) in new (string, string, string, Func<string, bool>)[]
        {
            ($"{renames}/RN0", "RN6", "a column's and a beam's section given another size", d => !d.Contains("/I23:", StringComparison.Ordinal) && !d.Contains("/PrincipalAngle:", StringComparison.Ordinal)), // about 1e-7, and an angle's sign
            ($"{strips}/STW0", "STW1", "a design strip past a wall's corner", Drawn), ($"{strips}/STW0", "STW2", "a design strip beside a wall", Drawn),
            ($"{strips}/STW0", "STW3", "a design strip of four widths", Drawn), ($"{strips}/STW0", "STB1", "a design strip with a bend", Drawn),
            ($"{strips}/STS1", "STS2", "a story deleted above a design strip", d => !d.StartsWith("section 1/", StringComparison.Ordinal) && !d.StartsWith("section 9/", StringComparison.Ordinal) && !d.Contains("/S_PTStressCheckData/34", StringComparison.Ordinal)),
            (Base() ?? "", "RB1", "slab rebar drawn", Drawn),
        })
        {
            var (from, to) = (File.Exists(before) ? before : $"{before}/{Path.GetFileName(before)}.EDB", $"{(after == "RN6" ? renames : strips)}/{after}/{after}.EDB");
            if (File.Exists(from) && File.Exists(to)) yield return ($"own definitions: {what}, written as ETABS 23.2 saved it ({after})", () => AsEtabs(from, to, counts));
        }
        foreach (var (before, after, what) in new[] { ("RN0", "RN1", "seven kinds of definition in use renamed"), ("RN0", "RN2", "a steel's, a concrete's and a rebar's values changed"),
                     ("RN0", "RN3", "a group, a diaphragm and a material deleted before others"), ("RN4", "RN5", "a group and a combination in use renamed") })
            if (File.Exists($"{renames}/{before}/{before}.EDB") && File.Exists($"{renames}/{after}/{after}.EDB"))
                yield return ($"own definitions: {what}, written as ETABS 23.2 saved it ({after})", () => AsEtabs($"{renames}/{before}/{before}.EDB", $"{renames}/{after}/{after}.EDB", _ => true));
        if (File.Exists($"{renames}/RN3/RN3.EDB"))
            yield return ("own definitions: a diaphragm is added to and taken off a file ETABS deleted one from (RN3)", () =>
            {
                var model = ProgramModel.Open($"{renames}/RN3/RN3.EDB");
                var e = new EdbEdits(model);
                e.AddDiaphragm("CPM-D", false);
                model = ProgramModel.Open(ProgramFile.Read(model.Write()));
                new EdbEdits(model).DeleteDiaphragm("CPM-D");
                Check(EdbModel.Read(ProgramFile.Read(model.Write())).Diaphragms.Count == 2, "D1 and RN-DB");
            });
        if (Base() is not { } source) yield break;
        yield return ("own definitions: sections, a material and a pattern the model uses renamed in one save (00-base)", () =>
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
                Check(r.Edits.Count(e => e.StartsWith("rename ", StringComparison.Ordinal) && !e.EndsWith("[not proven]", StringComparison.Ordinal)) == 2, "said: " + string.Join(" | ", r.Edits));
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
        yield return ("own definitions: a concrete the model uses is given another strength and modulus (00-base)", () =>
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
                Check(r.Edits.Contains($"material {c.Name}: values changed"), "said: " + string.Join(" | ", r.Edits));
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
