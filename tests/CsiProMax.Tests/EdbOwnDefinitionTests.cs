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
        if (b.Class == "MaterialTemperature") { foreach (var k in new[] { "E", "U", "A" }) if (b.Field(k)?.Items is { Count: > 0 } theirs) Unlike(a.Field(k)!.Items![0], theirs[0], path + "/" + k, differ); return; }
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

    /// <summary>The load cases and combinations of ETABS's save put into the file from before are written as ETABS wrote them:
    /// every one of its records, but for GUIDs and what a run or the save itself sets.</summary>
    static void CasesAsEtabs(string before, string theirs, params string[] names)
    {
        var output = Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
        try
        {
            var (now, meant) = (EdbSave.Open(before), EdbSave.Open(theirs));
            foreach (var n in names)
                if (meant.LoadCases.Find(c => c.Name == n) is { } c) now.LoadCases.Add(c);
                else now.Combos.Add(meant.Combos.Find(x => x.Name == n) ?? throw new Exception($"ETABS's save has no {n}"));
            var r = EdbSave.Save(before, now, output);
            Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused));
            Check(!r.Edits.Any(e => e.EndsWith("[not proven]", StringComparison.Ordinal)) && r.Unproven is null or { Count: 0 }, "said not proven: " + string.Join(" | ", r.Unproven ?? r.Edits));
            static Value Record(ProgramModel m, string name) => m.Section(6).Items!.Where(l => l.Items is not null).SelectMany(l => l.Items!)
                .First(x => x.Class is "LoadCase" or "Combo" && x.Field("Name")?.Text == name);
            // The other case a record names by its place stands at another place in the two files.
            string Named(ProgramModel m, Value c) => c.Class == "LoadCase" && c.Items![9].Number is > 0 and var at ? m.Section(6).Items![3].Items![(int)at - 1].Items![0].Text : "";
            var (mine, etabs) = (ProgramModel.Open(output), ProgramModel.Open(theirs));
            var differ = new List<string>();
            foreach (var n in names)
            {
                var (a, b) = (Record(mine, n), Record(etabs, n));
                Unlike(a, b, n, differ);
                if (Named(mine, a) != Named(etabs, b)) differ.Add($"{n}: on modal case {Named(mine, a)} and ETABS's {Named(etabs, b)}");
            }
            // What the Engine has no field for and leaves at ETABS's default (a Ritz load's target ratio, the direct histories'
            // integration and proportional damping), and two marks ETABS itself sets otherwise by its API than by its
            // tables: field 8 (0 or -1 for no start, C03 and C04 against GP5 and GP3b) and field 10 of a direct history (W05: 1).
            string[] own = ["/TargetMassRatio", "/TimeIntegration/", "/ProportionalDampingData/", "/8: ", "/10: ", "GP LDH: on modal case Modal and ETABS's "];
            differ.RemoveAll(d => own.Any(d.Contains) || d.Contains("/RunState") || d.Contains("/CaseIndex") || d.Contains("/DesignName") || d.Contains("/9: "));
            Check(differ.Count == 0, string.Join(" | ", differ.Take(12)));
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
        const string gaps = "/mnt/project-files/pc-captures/tonight/results/GAPS";
        foreach (var (what, save, names) in new (string, string, string[])[]
        {
            ("combinations: absolute add, SRSS and range add", "GP1", ["GP ABS", "GP SRSS", "GP RANGE"]),
            ("a Ritz case with three loads", "GP2", ["GP RITZ"]),
            ("time histories: linear modal, FNA, linear and nonlinear direct, at an angle with an arrival time", "GP3b", ["GP LMH", "GP FNA", "GP LDH", "GP NDH"]),
            ("response spectra, each modal and directional combination", "GP5", ["GP M-SRSS", "GP M-ABS", "GP M-GMC", "GP M-10P", "GP M-DSUM", "GP D-ABS", "GP D-CQC3"]),
        })
            if (File.Exists($"{gaps}/GP0/GP0.EDB") && File.Exists($"{gaps}/{save}/{save}.EDB"))
                yield return ($"own definitions: {what} as ETABS 23.2 saved them ({save})", () => CasesAsEtabs($"{gaps}/GP0/GP0.EDB", $"{gaps}/{save}/{save}.EDB", names));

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
                     ("RN0", "RN3", "a group, a diaphragm and a material deleted before others"), ("RN4", "RN5", "a group and a combination in use renamed"),
                     ("RN7", "RN8", "a point and an area spring in use renamed"), ("RN7", "RN9", "a point spring, an area spring and a material deleted before ones in use"),
                     ("RN7", "RN10", "a steel's and a concrete's weight, U and A changed") })
            if (File.Exists($"{renames}/{before}/{before}.EDB") && File.Exists($"{renames}/{after}/{after}.EDB"))
                yield return ($"own definitions: {what}, written as ETABS 23.2 saved it ({after})", () => AsEtabs($"{renames}/{before}/{before}.EDB", $"{renames}/{after}/{after}.EDB", _ => true));
        // Script IU (2026-12-24): what ETABS 23.2 leaves when a definition in use is deleted, straight away (IU1, IU2) and freed first
        // (IU4). Left out: what ETABS works out again as it opens or saves (IU3, whose delete it refused, has the same): a frame's
        // field 127, the list of pier sections by story and each wall's number in it (after the delete ETABS's own table still had the old pier's column), the joints of each story's diaphragm, which the Engine empties for it. In IU1
        // ETABS saved an empty place where the group's section cut was; the Engine takes the place out too, as IU4 has it.
        const string inUse = "/mnt/project-files/pc-captures/tonight/sapsaves26/results/INUSE";
        static bool Kept(string d) => !new[] { "/StoryDiaphragm/", "/ProjectInformation/14", "/Frame/127/0", "/WallSection", "/Piers", "section 1/44/", "/Shell/38", "section 7/SectionCuts: 1 and 2 items" }.Any(x => d.Contains(x, StringComparison.Ordinal));
        foreach (var (after, what) in new[] { ("IU1", "a group a section cut takes deleted"), ("IU2", "a diaphragm a floor is on deleted"),
                     ("IU4", "a group, a diaphragm and a pier with overwrites deleted after their cut, floor and wall were freed") })
            if (File.Exists($"{inUse}/IU0/IU0.EDB") && File.Exists($"{inUse}/{after}/{after}.EDB"))
                yield return ($"own definitions: {what}, written as ETABS 23.2 saved it ({after})", () => AsEtabs($"{inUse}/IU0/IU0.EDB", $"{inUse}/{after}/{after}.EDB", Kept));
        // Walls just given piers, saved before ETABS had made a pier overwrite: the file was not read for changes at all.
        if (File.Exists($"{inUse}/first-IU1/IU1.EDB"))
            yield return ("own definitions: a file with piers and no pier overwrites yet is changed and read back (first-IU1)", () =>
            {
                var file = $"{inUse}/first-IU1/IU1.EDB";
                var output = Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
                try
                {
                    var m = EdbSave.Open(file);
                    Check(m.AreaAssigns.Count(x => PropertyDefs.Value(x.Extra, "PIER") is not null) == 3, "the walls' piers are not read");
                    PropertyDefs.MaterialRenamed(m, m.Materials[0].Name, "CPM-M"); m.Materials[0].Name = "CPM-M";
                    var r = EdbSave.Save(file, m, output);
                    Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused));
                    Check(EdbSave.Open(output).Materials[0].Name == "CPM-M", "the change is not in the file");
                }
                finally { File.Delete(output); }
            });
        // The first design overwrites of a model whose walls ETABS has not designed (2026-12-24), against ETABS's own records.
        static List<Value> WallRecords(ProgramModel m, string cls) => m.Section(8).All(cls).ToList();
        static bool SameValue(Value x, Value y) => x.Items is null || y.Items is null
            ? x.Items is null == y.Items is null && (x.Kind == RecordLayouts.Kind.Double ? Math.Abs(x.Double - y.Double) <= 1e-5 * Math.Max(1, Math.Abs(y.Double)) : x.Number == y.Number)
            : x.Items.Count == y.Items.Count && x.Items.Zip(y.Items).All(p => SameValue(p.First, p.Second));
        static string Unlike(Value ours, Value theirs) => string.Join(", ", Enumerable.Range(1, theirs.Items!.Count - 1).Where(k => !SameValue(ours.Items![k], theirs.Items[k])));
        var edits3 = Path.GetFullPath(Path.Combine(inUse, "..", "..", "..", "..", "..", "edb-older-versions", "samples", "edits3"));
        if (File.Exists($"{inUse}/first-IU1/IU1.EDB") && File.Exists($"{edits3}/205-pier-ow-ACI318-14-P1.EDB"))
        {
            yield return ("own definitions: the first design overwrite of a pier in a file with none is the record ETABS writes (first-IU1, 205)", () =>
            {
                var model = ProgramModel.Open($"{inUse}/first-IU1/IU1.EDB");
                Check(WallRecords(model, "WallOverwrite").Count == 0, "first-IU1 has no overwrites");
                var (story, pier) = (EdbModel.Read(model.File).Stories, model.Section(8).Items![9].Items!.Select(p => p.Field("Name")!.Text).ToList());
                var section = WallRecords(model, "WallSection")[1];
                var name = model.Section(1).All("Story").Select(x => x.Field("Name")!.Text).ElementAt((int)section.Items![7].Number - 1);
                new EdbEdits(model).SetWallOverwrites(true, name, pier[(int)section.Items[4].Number - 1], new Dictionary<string, string?> { ["LLRF"] = "0.8" });
                var made = WallRecords(ProgramModel.Open(ProgramFile.Read(model.Write())), "WallOverwrite");
                Check(made.Count == 3 && made.Zip(WallRecords(model, "WallSection")).All(p => p.First.Items![3].Number == p.Second.Items![4].Number), "one for each section, in the same order");
                var theirs = WallRecords(ProgramModel.Open($"{edits3}/205-pier-ow-ACI318-14-P1.EDB"), "WallOverwrite").Single();
                Check(Unlike(made[1], theirs) is "3" or "2, 3", "fields other than 205's: " + Unlike(made[1], theirs));
                Check(Unlike(made[0], theirs) is "3, 16" or "2, 3, 16", "the others are the program's own: " + Unlike(made[0], theirs));
            });
            yield return ("own definitions: a pier overwrite from the form is saved into a file with none and read back (first-IU1)", () =>
            {
                var (file, output) = ($"{inUse}/first-IU1/IU1.EDB", Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB"));
                try
                {
                    var m = EdbSave.Open(file);
                    var wall = m.AreaAssigns.First(x => PropertyDefs.Value(x.Extra, "PIER") is not null);
                    var row = new Dictionary<string, string> { ["Pier"] = E2kText.Unquote(PropertyDefs.Value(wall.Extra, "PIER")!), ["Story"] = wall.Story, ["LLRF"] = "0.8", ["Seismic"] = "Yes" };
                    (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))["Shear Wall Pier Design Overwrites - ACI 318-19"] = [row];
                    var r = EdbSave.Save(file, m, output);
                    Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused));
                    var back = EdbSave.Open(output).DefinitionTables!["Shear Wall Pier Design Overwrites - ACI 318-19"].Single();
                    Check(back["Pier"] == row["Pier"] && back["LLRF"] == "0.8" && back["Seismic"] == "Yes", string.Join(", ", back));
                }
                finally { File.Delete(output); }
            });
            yield return ("own definitions: a pier's program values go as its table is first applied (127 and 205)", () =>
            {
                var model = ProgramModel.Open($"{edits3}/127-wall-pier-P1.EDB");
                var theirs = WallRecords(ProgramModel.Open($"{edits3}/205-pier-ow-ACI318-14-P1.EDB"), "WallOverwrite").Single();
                var name = model.Section(1).All("Story").Select(x => x.Field("Name")!.Text).ElementAt((int)theirs.Items![2].Number - 1);
                new EdbEdits(model).SetWallOverwrites(true, name, "P1", new Dictionary<string, string?> { ["LLRF"] = "0.8" });
                Check(Unlike(WallRecords(model, "WallOverwrite").Single(), theirs).Length == 0, "fields other than 205's: " + Unlike(WallRecords(model, "WallOverwrite").Single(), theirs));
            });
            yield return ("own definitions: a pier's first overwrite on a wall that leans, has a sloped top or corner thicknesses is written (first-IU1)", () =>
            {
                foreach (var how in new[] { "leans", "sloped top", "corner thicknesses", "triangle" })
                    foreach (var pier in new[] { true, false })
                    {
                        var model = ProgramModel.Open($"{inUse}/first-IU1/IU1.EDB");
                        var section = WallRecords(model, "WallSection")[2]; // from 38000 to 41000 in x, 0 to 3000 in z, 200 thick
                        var area = model.Section(4).Items![2].Items![(int)section.Items![10].Items![0].Number - 1];
                        var e = new EdbEdits(model);
                        static void To(Value list, double d) => BitConverter.GetBytes(d).CopyTo(list.Items![0].Bytes, 0);
                        var curves = area.Items![7].Items!;
                        foreach (var c in curves.Where(c => c.Items![6].Items![0].Double > 1))
                        {
                            if (how == "leans") To(c.Items![5], c.Items[5].Items![0].Double + (pier ? 100 : 500)); // ETABS gives a wall that leans more no pier (LEAN0, 2027-01-01)
                            if (how == "sloped top" && c.Items![4].Items![0].Double > 40000) To(c.Items[6], 4000);
                        }
                        if (how == "triangle") curves.RemoveAt(curves.FindIndex(c => c.Items![6].Items![0].Double > 1));
                        if (how == "corner thicknesses") e.SetAreaThicknesses(area.Items[1].Text, Enumerable.Range(1, 4).ToDictionary(k => k, k => curves[k - 1].Items![6].Items![0].Double > 1 ? 300.0 : 400.0));
                        var label = model.Section(8).Items![pier ? 9 : 10].Items![0].Field("Name")!.Text;
                        // CPM_WALLS_OUT: the wall alone, and with our pier and overwrite, for ETABS to do the same itself (gaps of 0.5.3, 2027-01-01).
                        var (keep, one) = (Environment.GetEnvironmentVariable("CPM_WALLS_OUT"), (how == "leans" ? "leans" : "corners") + (pier ? "-pier" : "-spandrel"));
                        if (keep is { Length: > 0 } && how is "leans" or "corner thicknesses") File.WriteAllBytes(Path.Combine(keep!, one + "-wall.EDB"), model.Write());
                        if (pier) e.SetAreaPier(area.Items[1].Text, label); else e.SetAreaSpandrel(area.Items[1].Text, label);
                        var story = model.Section(1).All("Story").Select(x => x.Field("Name")!.Text).ElementAt((int)section.Items[7].Number - 1);
                        e.SetWallOverwrites(pier, story, label, new Dictionary<string, string?> { ["LLRF"] = "0.8" });
                        if (keep is { Length: > 0 } && how is "leans" or "corner thicknesses")
                        {
                            File.WriteAllBytes(Path.Combine(keep!, one + "-ours.EDB"), model.Write());
                            File.AppendAllText(Path.Combine(keep!, "walls.txt"), $"{one}|{area.Items[1].Text}|{label}|{story}\n");
                        }
                        double[] Of(int k) => [.. WallRecords(model, "WallSection")[^1].Items![k].Items!.Select(v => v.Double)];
                        var made = string.Join(" ", new[] { 11, 13, 22, 23 }.Select(k => string.Join(",", Of(k).Select(v => Math.Round(v, 3)))));
                        var wanted = (how, pier) switch
                        {
                            ("leans", true) => "0,3000 0,100 3000,3000 200,200", ("leans", false) => "1500,1500 250,250 3000,3000 200,200",
                            ("sloped top", true) => "0,4000 0,0 3000,1 200,0", ("sloped top", false) => "1500,2000 0,0 3000,4000 200,200",
                            ("corner thicknesses", true) => "0,3000 0,0 3000,3000 200,200", ("corner thicknesses", false) => "1500,1500 0,0 3000,3000 200,200",
                            (_, true) => "0,3000 0,0 3000,1 200,0", _ => "",
                        };
                        Check(wanted.Length == 0 || made == wanted, $"{how}, {(pier ? "pier" : "spandrel")}: {made}, not {wanted}");
                        Check(WallRecords(model, "WallSection")[^1].All("S_WallPierAcceptance").Count() == 1 && e.Unproven.Count > 0, "written whole and said");
                        if (how is "leans" or "corner thicknesses") ProgramModel.Open(ProgramFile.Read(model.Write()));
                    }
            });
            yield return ("own definitions: a pier just given to a wall gets a section and an overwrite of its own (first-IU1)", () =>
            {
                var file = $"{inUse}/first-IU1/IU1.EDB";
                var output = Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
                var model = ProgramModel.Open(file);
                var section = WallRecords(model, "WallSection")[2];
                var area = model.Section(4).Items![2].Items![(int)section.Items![10].Items![0].Number - 1];
                var pier = model.Section(8).Items![9].Items![0].Field("Name")!.Text;
                var name = model.Section(1).All("Story").Select(x => x.Field("Name")!.Text).ElementAt((int)section.Items[7].Number - 1);
                var e = new EdbEdits(model);
                e.SetAreaPier(area.Items![1].Text, pier);
                e.SetWallOverwrites(true, name, pier, new Dictionary<string, string?> { ["LLRF"] = "0.8" });
                var back = ProgramModel.Open(ProgramFile.Read(model.Write()));
                var made = WallRecords(back, "WallSection");
                // The wall's former pier has no wall any more: ETABS lists no section and no overwrite of it (GA, W-corners, 2027-01-01).
                Check(made.Count == 3 && Unlike(made[2], section) == "4", $"{made.Count} sections; the wall's own section but for its pier: " + Unlike(made[^1], section));
                Check(WallRecords(back, "WallOverwrite").Count == 3 && Math.Abs(WallRecords(back, "WallOverwrite")[2].Items![16].Double + 0.8) < 1e-12, "the value is on the new pier");
                Check(e.Unproven.Count > 0, "it is said to be not proven");
            });
        }
        // A pier of a wall and a column, and spandrels of beams and of a wall, worked out anew: ETABS's own sections (2026-12-24).
        foreach (var (path, pier) in new[] { ($"{edits3}/205-pier-ow-ACI318-14-P1.EDB", true), ($"{edits3}/127-wall-pier-P1.EDB", true), ($"{inUse}/../../../results/FINALSAVES/FS18/FS18.EDB", false),
                     ($"{inUse}/../../sap-run/design-full.EDB", false), ($"{inUse}/../GAPS/GP10b/GP10b.EDB", false) })
            if (File.Exists(path))
                yield return ($"own definitions: the first design overwrite of a {(pier ? "pier with a column" : "spandrel")} just given makes ETABS's own section ({Path.GetFileNameWithoutExtension(path)})", () =>
                {
                    var model = ProgramModel.Open(path);
                    var theirs = WallRecords(model, "WallSection").Where(s => s.Items![pier ? 4 : 5].Number > 0).ToList();
                    if (Path.GetFileName(path).StartsWith("127", StringComparison.Ordinal)) model.Section(4).Items![2].Items!.Single(a => a.Field("Pier")!.Number > 0).Field("Pier")!.Number = 0; // the wall ETABS had not taken up yet
                    var holder = model.Section(8).Items![12].Items!.Single(v => v.Name == (pier ? "Piers" : "Spandrels"));
                    holder.Items = null;
                    var stories = model.Section(1).All("Story").Select(x => x.Field("Name")!.Text).ToList();
                    var e = new EdbEdits(model);
                    foreach (var s in theirs)
                        e.SetWallOverwrites(pier, stories[(int)s.Items![7].Number - 1], model.Section(8).Items![pier ? 9 : 10].Items![(int)s.Items[pier ? 4 : 5].Number - 1].Field("Name")!.Text, new Dictionary<string, string?> { ["LLRF"] = "0.8" });
                    var ours = WallRecords(ProgramModel.Open(ProgramFile.Read(model.Write())), "WallSection").Where(s => s.Items![pier ? 4 : 5].Number > 0).ToList();
                    Check(ours.Count == theirs.Count, $"{ours.Count} sections, not {theirs.Count}");
                    foreach (var (o, t) in ours.Zip(theirs))
                    {
                        // 3 and 29 say what ETABS has designed and run.
                        var unlike = Unlike(o, t).Split(", ").Where(k => k is not ("" or "3" or "29")).ToList();
                        Check(unlike.Count == 0, "fields other than ETABS's: " + string.Join(", ", unlike));
                    }
                });
        if (File.Exists($"{inUse}/IU0/IU0.EDB") && File.Exists($"{inUse}/IU4/IU4.EDB"))
        {
            yield return ("own definitions: a deleted pier's section goes and the walls follow the others', as ETABS 23.2 saved it (IU4)", () =>
            {
                static string Sections(ProgramModel m) => string.Join(" ", WallRecords(m, "WallSection").Select(s => $"{s.Items![4].Number}:{s.Items[10].Items![0].Number}")) + " | "
                    + string.Join(" ", m.Section(4).Items![2].Items!.Select(a => $"{a.Field("Pier")!.Number}/{a.Items![a.Items.IndexOf(a.Field("Pier")!) + 3].Number}"));
                var model = ProgramModel.Open($"{inUse}/IU0/IU0.EDB");
                new EdbEdits(model).DeletePierLabel("IU PA");
                Check(Sections(model) == Sections(ProgramModel.Open($"{inUse}/IU4/IU4.EDB")), Sections(model));
            });
            yield return ("own definitions: every pier, spandrel and diaphragm deleted leaves what a model that never used any holds (IU0)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
                try
                {
                    var model = ProgramModel.Open($"{inUse}/IU0/IU0.EDB");
                    var names = model.Section(8).Items![9].Items!.Select(p => p.Field("Name")!.Text).ToList();
                    var e = new EdbEdits(model);
                    foreach (var name in names) e.DeletePierLabel(name);
                    e.DeleteSpandrelLabel("S1");
                    foreach (var d in EdbModel.Read(model.File).Diaphragms.Select(d => d.Name).ToList()) e.DeleteDiaphragm(d);
                    var bytes = model.Write();
                    var back = ProgramModel.Open(ProgramFile.Read(bytes));
                    var design = back.Section(8).Items!;
                    Check(design[9].Items!.Single().Field("Name")!.Text == "P1" && design[10].Items!.Single().Field("Name")!.Text == "S1", "one free P1 and S1");
                    Check(WallRecords(back, "WallSection").Count == 0 && WallRecords(back, "WallOverwrite").Count == 0 && design[12].Items!.Where(v => v.Name is "Piers" or "Spandrels").All(v => v.Items is null), "no design of a pier is left");
                    Check(back.Section(4).Items![2].Items!.All(a => a.Field("Pier")!.Number == 0 && a.Field("Diaphragm")!.Number == 0), "nothing has a pier or diaphragm");
                    var read = EdbModel.Read(ProgramFile.Read(bytes));
                    Check(read.Diaphragms.Single().Name == "D1", "one free D1");
                    Check(e.Unproven.Count(u => u.Contains("ETABS's forms always keep one", StringComparison.Ordinal)) == 3, "each is said: " + string.Join(" | ", e.Unproven)); // ETABS itself
                }
                finally { File.Delete(output); }
            });
            yield return ("own definitions: every pier label deleted in the Engine is saved, and P1 is left on nothing (IU0)", () =>
            {
                var (file, output) = ($"{inUse}/IU0/IU0.EDB", Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB"));
                try
                {
                    var m = EdbSave.Open(file);
                    foreach (var name in new[] { "P1", "IU PA", "IU PB", "IU PC" })
                    {
                        DefinitionUses.FreeLabel(m, "pier", name);
                        foreach (var raw in m.Passthrough) raw.Lines.RemoveAll(l => E2kText.Tokenize(l) is ["PIERNAME", var n, ..] && E2kText.Unquote(n) == name);
                    }
                    var r = EdbSave.Save(file, m, output);
                    Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused));
                    var back = EdbSave.Open(output);
                    Check(back.AreaAssigns.All(x => PropertyDefs.Value(x.Extra, "PIER") is null), "no wall has a pier");
                    Check(ProgramModel.Open(output).Section(8).Items![9].Items!.Single().Field("Name")!.Text == "P1", "P1 alone is left");
                }
                finally { File.Delete(output); }
            });
            yield return ("own definitions: a model's only diaphragm deleted in the Engine is saved, and D1 is left on nothing (IU0)", () =>
            {
                var (file, output) = ($"{inUse}/IU0/IU0.EDB", Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB"));
                try
                {
                    var m = EdbSave.Open(file);
                    foreach (var name in m.Diaphragms.Select(d => d.Name).ToList()) { DefinitionUses.FreeDiaphragm(m, name); m.Diaphragms.RemoveAll(d => d.Name == name); }
                    var r = EdbSave.Save(file, m, output);
                    Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused));
                    var back = EdbSave.Open(output);
                    Check(back.Diaphragms.Single() is { Name: "D1", Type: "RIGID" } && back.AreaAssigns.All(a => a.Diaphragm is null), "D1 alone, on nothing");
                }
                finally { File.Delete(output); }
            });
        }
        if (File.Exists($"{edits3}/../defs-J/J05-pier-llrf.EDB"))
            yield return ("own definitions: pier sections worked out from their walls are ETABS's own (J05)", () =>
            {
                var model = ProgramModel.Open($"{edits3}/../defs-J/J05-pier-llrf.EDB");
                var (areas, shells) = (model.Section(4).Items![2].Items!, Enumerable.Range(1, 4).Select(n => model.Section(n).Field("Shells")?.Items).First(x => x is not null)!);
                var (same, leaning) = (0, 0);
                foreach (var s in WallRecords(model, "WallSection").Where(s => s.Items![4].Number > 0 && s.Items[9].Items!.All(k => k.Number == 3)))
                {
                    var walls = s.Items![10].Items!.Select(n => (Number: (int)n.Number, Area: areas[(int)n.Number - 1])).Select(w => (w.Number, Corners: EdbEdits.WallCorners(w.Area), Shell: shells[(int)w.Area.Items![27].Number - 1])).ToList();
                    if (walls.Any(w => w.Corners is null)) continue;
                    var ours = EdbEdits.PierSectionOf((int)s.Items[7].Number, (int)s.Items[4].Number, walls.Select(w => (w.Number, w.Corners!, w.Shell.Items![41].Double)).ToList(), walls[0].Shell.Items![3].Number, 1);
                    // 3 and 26 to 29 are what ETABS's design left in it.
                    var unlike = Unlike(ours, s).Split(", ").Where(k => k is not ("" or "3" or "26" or "27" or "28" or "29")).ToList();
                    Check(unlike.Count == 0, $"pier {s.Items[4].Number} at story {s.Items[7].Number}: fields {string.Join(", ", unlike)}");
                    same++;
                    // Tighter than the compare above for the one wall that leans (0.06 mm): its bottom and top length are not the same.
                    if (s.Items[22].Items![0].Double != s.Items[22].Items![1].Double && Math.Abs(s.Items[22].Items![0].Double - s.Items[22].Items![1].Double) > 1e-6)
                    {
                        leaning++;
                        foreach (var k in new[] { 12, 13, 15, 17, 22, 23 }) for (var e = 0; e < 2; e++)
                            Check(Math.Abs(ours.Items![k].Items![e].Double - s.Items[k].Items![e].Double) < 1e-9, $"the leaning pier's field {k}/{e}: {ours.Items![k].Items![e].Double:R}, not {s.Items[k].Items![e].Double:R}");
                    }
                }
                Check(same > 100 && leaning == 1, $"{same} pier sections compared, {leaning} leaning");
            });
        if (File.Exists($"{inUse}/../../sap-run/design-full.EDB"))
            yield return ("own definitions: a spandrel's first design overwrite in a file with none (design-full with its records taken out)", () =>
            {
                var model = ProgramModel.Open($"{inUse}/../../sap-run/design-full.EDB");
                var group = model.Section(8).Items![12];
                group.Field("If")!.Number = 0;
                foreach (var part in group.Items!.Where(v => v.Name is "Piers" or "Spandrels" && v.Items is not null)) part.Items!.RemoveAt(1);
                model = ProgramModel.Open(ProgramFile.Read(model.Write()));
                Check(WallRecords(model, "SpandrelOverwrite").Count == 0, "none left");
                var spandrel = model.Section(8).Items![10].Items![0].Field("Name")!.Text;
                new EdbEdits(model).SetWallOverwrites(false, model.Section(1).All("Story").First().Field("Name")!.Text, spandrel, new Dictionary<string, string?> { ["LLRF"] = "0.8" });
                var back = ProgramModel.Open(ProgramFile.Read(model.Write()));
                Check(WallRecords(back, "WallOverwrite").Count == 4 && WallRecords(back, "SpandrelOverwrite").Count == 2 && Math.Abs(WallRecords(back, "SpandrelOverwrite")[0].Field("LLRF")!.Double + 0.8) < 1e-12, "a record for each section, and the value");
            });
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
        foreach (var delete in new[] { true, false })
            yield return ($"own definitions: a story with a design strip, a punching overwrite, a tendon and slab rebar on it is {(delete ? "deleted" : "renamed")} (00-base)", () =>
            {
                var work = Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
                try
                {
                    File.Copy(source, work); File.SetAttributes(work, FileAttributes.Normal);
                    CsiProMax.Assistant.Etabs.OfflineEtabs Open() => new(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model);
                    var engine = Open();
                    void Run(string tool, object args) => CsiProMax.Assistant.Tools.HandModel.Tools[tool].Run(System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(args)).RootElement, engine);
                    var story = engine.Model.Stories[^1].Name;
                    var point = engine.Model.Lines.First(l => l.Kind == LineKind.Column && engine.Model.LineAssigns.Exists(a => a.Label == l.Label && a.Story == story)).PointJ;
                    Run("define_strip", new { name = "CPM-S", story, layer = "A", points = new[] { new[] { 0.0, 2000 }, new[] { 6000.0, 2000 } }, width_left = 500, width_right = 500 });
                    Run("set_punching_overwrite", new { point, story, check = "No" });
                    Run("define_tendon_section", new { name = "CPM-T", material = "A416Gr270", strand_area = 140 });
                    Run("draw_tendon", new { name = "CPM-TN", story, points = new[] { new[] { 0.0, 3000 }, new[] { 6000.0, 3000 } }, spans = new[] { new { depth_left = 50, depth_low = 100, depth_right = 50 } }, section = "CPM-T", strands = 4 });
                    Run("draw_slab_rebar", new { name = "CPM-R", story, from = new[] { 500.0, 1000 }, to = new[] { 5500.0, 1000 }, width_left = 500, width_right = 500, vertical_offset = 50, layer = "A", bar_size = "20", material = "A615Gr60", total_bars = 6 });
                    var said = engine.SaveIntoOpenedFile() ?? "";
                    Check(said.StartsWith("Saved", StringComparison.Ordinal), "drawn: " + said);
                    engine = Open();
                    Check(SlabDefs.Strips(engine.Model).Count == 1 && SlabDefs.Tendons(engine.Model).Count == 1 && SlabDefs.SlabRebars(engine.Model).Count == 1, "the file has not all of them");
                    Run("define_stories", new { stories = engine.Model.Stories.Skip(1).Where(s => !delete || s.Name != story).Select(s => new { name = s.Name == story ? "CPM-TOP" : s.Name, was = s.Name, height = s.Height }) });
                    // A preference ETABS's text has no word for, changed in the same save (2026-12-24).
                    const string joists = "Steel Joist Design Preferences - SJI-2010";
                    (engine.Model.DefinitionTables ??= [])[joists] = [new() { ["DesProv"] = "ASD" }];
                    said = engine.SaveIntoOpenedFile() ?? "";
                    Check(said.StartsWith("Saved", StringComparison.Ordinal), "saved: " + said);
                    var m = Open().Model;
                    Check(ProgramForms.Values(m, joists).Any(v => v.Field.Key == "DesProv" && v.Value == "ASD"), "the joists' provision is not in the file");
                    var on = SlabDefs.Strips(m).Select(s => s.Story).Concat(SlabDefs.Tendons(m).Select(t => t.Story)).Concat(SlabDefs.SlabRebars(m).Select(b => b.Story)).ToList();
                    Check(delete ? on.Count == 0 : on.Count == 3 && on.TrueForAll(s => s == "CPM-TOP"), "they stand on " + string.Join(", ", on));
                }
                finally { File.Delete(work); }
            });
        yield return ("own definitions: a load pattern before the ones a tendon is stressed in is deleted, and the tendon keeps its own (00-base)", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(source)!.Model);
                void Run(string tool, object args) => CsiProMax.Assistant.Tools.HandModel.Tools[tool].Run(System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(args)).RootElement, engine);
                Run("define_load_pattern", new { name = "CPM-P", type = "Live" });
                Run("define_load_pattern", new { name = "CPM-PT", type = "Prestress-Transfer" });
                Run("define_load_pattern", new { name = "CPM-PF", type = "Prestress-Final" });
                Run("define_tendon_section", new { name = "CPM-T", material = "A416Gr270", strand_area = 140 });
                Run("draw_tendon", new { name = "CPM-TN", story = engine.Model.Stories[^1].Name, points = new[] { new[] { 0.0, 3000 }, new[] { 6000.0, 3000 } }, spans = new[] { new { depth_left = 50, depth_low = 100, depth_right = 50 } },
                    section = "CPM-T", strands = 4, jacking = new { transfer_pattern = "CPM-PT", final_pattern = "CPM-PF", stress = 1400, end = "Both" }, losses = new { method = "Fixed", stressing = 0.1, long_term = 0.15 } });
                var r = EdbSave.Save(source, engine.Model, output);
                Check(r.Written, "drawn: " + string.Join(" | ", r.Refused));
                engine = new CsiProMax.Assistant.Etabs.OfflineEtabs(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(output)!.Model);
                Run("delete_definition", new { kind = "load_pattern", name = "CPM-P" });
                r = EdbSave.Save(output, engine.Model, output);
                Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused));
                Check((r.Unproven ?? []).Any(u => u.Contains("a tendon is stressed in", StringComparison.Ordinal)), "not said to be not proven");
                Check(SlabDefs.Tendons(EdbSave.Open(output)).Single().Jack is { TransferPattern: "CPM-PT", FinalPattern: "CPM-PF" }, "the tendon is stressed in other patterns");
            }
            finally { File.Delete(output); }
        });
        yield return ("own definitions: a material before a drawn section's is deleted, and the section keeps its own (00-base)", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(source)!.Model);
                void Run(string tool, string args) => CsiProMax.Assistant.Tools.HandModel.Tools[tool].Run(System.Text.Json.JsonDocument.Parse(args).RootElement, engine);
                foreach (var name in new[] { "CPM-A", "CPM-B" }) Run("define_material", $$"""{"name":"{{name}}","fc":30,"elastic_modulus":30000,"unit_weight":0.000025}""");
                Run("define_frame_shape", """{"name":"CPM-SD","shape":"SD Section","material":"CPM-B","extras":{"DesignType":"Concrete Column"},"sd_lines":["TYPE \"FRAME\" DESIGNTYPE \"CONCRETE\" DESIGNCHECK \"CHECK\" NUMSHAPES 1 ANGLE 90","SHAPE 1 MATERIAL \"CPM-B\" SHAPETYPE \"CONCRETE RECTANGULAR\" D 600 B 600 XC 0 YC 0"]}""");
                var r = EdbSave.Save(source, engine.Model, output);
                Check(r.Written, "drawn: " + string.Join(" | ", r.Refused));
                var m = EdbSave.Open(output);
                Check(m.Materials.RemoveAll(x => x.Name == "CPM-A") == 1, "the file has CPM-A");
                r = EdbSave.Save(output, m, output);
                Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused));
                Check((r.Unproven ?? []).Any(u => u.Contains("drawn section", StringComparison.Ordinal)), "not said to be not proven");
                Check(E2kWriter.Write(EdbSave.Open(output)).Split('\n').Any(l => l.Contains("SHAPETYPE", StringComparison.Ordinal) && l.Contains("\"CPM-B\"", StringComparison.Ordinal)), "the drawn shape has another material");
            }
            finally { File.Delete(output); }
        });
    }
}
