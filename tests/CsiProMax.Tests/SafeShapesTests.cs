using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.F2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Concrete Tee and General sections, and a Section Type changed between Column and Beam, in SAFE's own file
/// (EdbEdits.SafeShapes.cs, Ahmed 2026-12-23). The rules are checked against the nearest saves (ETABS 23.2's steel tee and
/// angle); a save, read back and saved again needs CPM_SAFE20_OWN = Ehab's saves folder and CPM_SAFE22_FDB = a SAFE 22.7 .FDB.
/// </summary>
static class SafeShapesTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static bool Near(double a, double b, double by = 1e-9) => Math.Abs(a - b) <= by * Math.Max(1e-9, Math.Max(Math.Abs(a), Math.Abs(b)));

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe shapes: a tee's and an L's values are the ones ETABS 23.2 saved for the same steel outline", () =>
        {
            // SWEEP5's E01, 420 x 1000 x 20 x 4 in mm.
            var tee = EdbEdits.TeeValues(true, 420, 1000, 20, 4, 4, EdbEdits.OutlineShearArea).ToDictionary(v => v.At, v => v.Value);
            foreach (var (at, value) in new (int, double)[] { (28, 184.44444444444434), (30, 199.20016206623745), (32, 199.99973120034406), (33, 21600), (35, 2647354.570146361), (36, 87333333.3333354), (37, 1666668800),
                (39, 1494.4078409996036), (40, 17543.163464341556), (41, 3417391.304347893), (42, 221408.45070423064), (43, 3333337.6), (44, 3333337.6), (45, 435360.0000262664), (46, 5001600), (47, 63.58623967922074), (48, 277.7779555554987) })
                Check(Near(tee[at], value, 1e-7), $"field {at} is {tee[at]}, ETABS's {value}");
            Check(tee[52] == 0 && tee[27] == 0, "a tee is not symmetric");
            // An L is the steel angle's record: the same rules, put together by EdbEdits.AddSteelAngle.
            var ell = EdbEdits.TeeValues(false, 0.1, 0.1, 0.01, 0.01, 0.01, EdbEdits.OutlineShearArea).ToDictionary(v => v.At, v => v.Value);
            Check(Near(ell[35], 6.2159600645e-8, 1e-8) && Near(ell[52], -45) && Near(ell[36], ell[37]) && ell[38] > 0 && Near(ell[33], 0.0019), $"V01's angle: J {ell[35]}, angle {ell[52]}, I23 {ell[38]}");
            // A web that tapers: the area of its trapezoid.
            var tapered = EdbEdits.TeeValues(true, 30, 40, 6, 10, 8, EdbEdits.OutlineShearArea).ToDictionary(v => v.At, v => v.Value);
            Check(Near(tapered[33], 40 * 6 + 24 * 9), $"a tapered tee's area is {tapered[33]}");
        });
        yield return ("etabs shapes: the torsion constant and shear centre of a tee and an L are the ones ETABS 23.2 saved, a web that tapers too (TEEL)", () =>
        {
            // 700 x 1200 x 200 x 300 mm, the tapered ones 250 at the tip (TL2, 2026-12-23).
            foreach (var (tee, tip, j) in new[] { (true, 300.0, 7653118367.21), (false, 300, 7317315586.475), (true, 250, 6981109201.1806), (false, 250, 6650570209.1576) })
            {
                var at = EdbEdits.TeeValues(tee, 700, 1200, 200, 300, tip, EdbEdits.OutlineShearArea).ToDictionary(v => v.At, v => v.Value);
                Check(Near(at[35], j), $"the {(tee ? "tee" : "L")} with {tip} at its tip has J {at[35]}, ETABS {j}"); // ETABS itself
                if (tee) Check(Near(at[32], 236.842105, 1e-3), $"its shear centre is at {at[32]}");
            }
        });
        // The Mirror ticks are found by their place. A field put before them in the layout moved them in 0.4.121, and nothing here ran on a real file to say so.
        yield return ("etabs shapes: the section record's layout has the Mirror ticks where they are looked for", () =>
        {
            using var text = new StreamReader(typeof(EdbSave).Assembly.GetManifestResourceStream("layouts-etabs.txt")!);
            var line = text.ReadToEnd().Split('\n').First(l => l.StartsWith("FrameSection@19:", StringComparison.Ordinal));
            Check(line.Contains(" b i b i d s i s d*6 x5 i L(o):BuiltUpItems i L(d):JoistSpans x6 (i i):Roots i i i i L(o):Polygons ", StringComparison.Ordinal), "the fields before a section's outline moved: move MirrorPlaces in EdbEdits.SafeShapes.cs with them, and run the TEEL tests (CPM_TEEL)");
        });
        yield return ("etabs shapes: ETABS's own .e2k line of a tee and an L, with the tip, Ignore Flange and the Mirror ticks, is read and written word for word", () =>
        {
            // TEEL's TL3 and TL4 (2026-12-23).
            string[] lines =
            [
                """FRAMESECTION "ET-L-M23" MATERIAL "4000Psi" SHAPE "Concrete L" D 700 B 1200 TF 200 TW 300 TWB 300 IGNOREFLANGEAREA "No" MIRROR2 "Yes" MIRROR3 "Yes" """,
                """FRAMESECTION "ET-T-TIP" MATERIAL "4000Psi" SHAPE "Concrete Tee" D 700 B 1200 TF 200 TW 300 TWB 250 IGNOREFLANGEAREA "Yes" """,
                """FRAMESECTION "ET-T-M3" MATERIAL "4000Psi" SHAPE "Concrete Tee" D 700 B 1200 TF 200 TW 300 TWB 300 IGNOREFLANGEAREA "No" MIRROR3 "Yes" """,
            ];
            var model = E2kReader.Read("$ PROGRAM INFORMATION\n  PROGRAM \"ETABS\" VERSION \"23.2.0\"\n\n$ CONTROLS\n  UNITS \"N\" \"MM\" \"C\"\n\n$ FRAME SECTIONS\n  " + string.Join("\n  ", lines) + "\n");
            IReadOnlyDictionary<string, string> Row(string name) => PropertyDefs.FrameExtras(model.FrameSections.Single(f => f.Name == name));
            Check(Row("ET-L-M23") is { Count: 2 } l && l["MirrorAbt2"] == "Yes" && l["MirrorAbt3"] == "Yes" && Row("ET-T-TIP") is { Count: 2 } t && t["twb"] == "250" && t["IgnoreFlangeArea"] == "Yes", "the words are not in the form's row");
            var written = E2kWriter.Write(model).Split('\n').Select(x => string.Join(" ", E2kText.Tokenize(x))).ToList();
            foreach (var line in lines) Check(written.Contains(string.Join(" ", E2kText.Tokenize(line))), $"not written: {line}\n{string.Join("\n", written.Where(x => x.StartsWith("FRAMESECTION", StringComparison.Ordinal)))}");
        });
        yield return ("safe shapes: a mirrored L and tee stand as SAFE's form draws them", () =>
        {
            (string Field, int At)[] places = [("CGOffset3", 27), ("CGOffset2", 28), ("Area", 33), ("J", 35), ("I33", 36), ("I22", 37), ("I23", 38), ("As2", 39), ("As3", 40), ("S33Pos", 41), ("S33Neg", 42), ("S22Pos", 43), ("S22Neg", 44), ("Z33", 45), ("Z22", 46), ("R33", 47), ("R22", 48)];
            Dictionary<string, double> Of(string shape, bool two, bool three) => EdbEdits.TeeValues(shape == "Concrete Tee", 30, 30, 8, 8, 8, EdbEdits.OutlineShearArea, two, three)
                .Join(places, v => v.At, g => g.At, (v, g) => (g.Field, v.Value)).ToDictionary(x => x.Field, x => x.Value);
            var (plain, form, both, side) = (Of("Concrete L", false, false), Of("Concrete L", false, true), Of("Concrete L", true, true), Of("Concrete L", true, false));
            // Picture 26: Mirror About Local 3-Axis ticked, the horizontal leg at the top, so the centroid is above the middle.
            Check(plain["CGOffset2"] < 0 && Near(form["CGOffset2"], -plain["CGOffset2"]) && Near(form["CGOffset3"], plain["CGOffset3"]) && Near(side["CGOffset3"], -plain["CGOffset3"]) && Near(side["CGOffset2"], plain["CGOffset2"]), "the centroid is on the wrong side");
            Check(Near(form["I23"], -plain["I23"]) && Near(both["I23"], plain["I23"]) && Near(form["S33Pos"], plain["S33Neg"]) && Near(side["S22Pos"], plain["S22Neg"]), "I23 and the moduli do not follow the mirror");
            foreach (var same in new[] { "Area", "I33", "I22", "J", "As2", "As3", "Z33", "Z22", "R33", "R22" }) Check(Near(form[same], plain[same], 1e-3) && Near(both[same], plain[same], 1e-3), same + " changes with the mirror");
            Check(Of("Concrete Tee", false, false)["CGOffset2"] > 0 && Of("Concrete Tee", false, true)["CGOffset2"] < 0, "a mirrored tee's flange is not at the bottom");
            // SAFE 20.1's torsion constants of its tee and L, to the last digits.
            Check(Near(EdbEdits.Safe20TeeTorsion(true, 30, 30, 8, 8), 8199.2283041063, 1e-12) && Near(EdbEdits.Safe20TeeTorsion(false, 30, 30, 8, 8), 7871.5483041063, 1e-12), "the torsion constants are not SAFE's");
        });
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } samples && Path.Combine(samples, "edits", "00-base.EDB") is var etabs && File.Exists(etabs))
            yield return ("etabs shapes: ETABS's own file takes a Concrete Tee and L, new, resized and mirrored, and gives them back", () => EtabsSaves(etabs));
        // TEEL: pc-captures/tonight/sapsaves26/results/TEEL, a tee and an L of every kind made by ETABS's own API in TL4.
        if (Environment.GetEnvironmentVariable("CPM_TEEL") is { Length: > 0 } teel)
            yield return ("etabs shapes: every tee and L of ETABS's own save is the record the Engine writes, field for field (TL4)", () => EtabsOwn(Path.Combine(teel, "TL4", "TL4.EDB")));
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is { Length: > 0 } folder && Path.Combine(folder, "safe20-RC-PN-asis.FDB") is var own && File.Exists(own))
            yield return ("safe shapes: SAFE 20.1's file takes tees, General sections and a changed Section Type, and gives them back", () => Saves(own, 1));
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is { Length: > 0 } saves && File.Exists(Path.Combine(saves, "last-values-1.FDB")))
            yield return ("safe shapes: a concrete tee is the record SAFE 20.1 itself saved, field for field (last-values-1)", () => OwnTee(saves));
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is { Length: > 0 } ells && File.Exists(Path.Combine(ells, "safe20-sections-l-tee.FDB")))
            yield return ("safe shapes: a concrete L, one mirrored about axis 2 and a tee mirrored about axis 3 are the records SAFE 20.1 itself saved", () => OwnMirrors(ells));
        if (Environment.GetEnvironmentVariable("CPM_SAFE22_FDB") is { Length: > 0 } newer && File.Exists(newer))
            yield return ("safe shapes: SAFE 22.7's file takes tees, General sections and a changed Section Type, and gives them back", () => Saves(newer, 0.025));
    }

    /// <summary>Each tee and L ETABS made in the file, made again beside it by the Engine from its form's values: the two records are the same but for name, GUID and colour.</summary>
    static void EtabsOwn(string save)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-etabs-own-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
        File.Copy(save, work);
        File.SetAttributes(work, FileAttributes.Normal);
        try
        {
            var engine = new OfflineEtabs(ProgramModelOpen.ReadItself(work)!.Model);
            var theirs = engine.Model.FrameSections.Where(f => f.Shape is "Concrete Tee" or "Concrete L").ToList();
            Check(theirs.Count > 15, $"{theirs.Count} tees and Ls in the file");
            // The file's text says them word for word as ETABS's own .e2k beside it.
            static List<string> Lines(string text) => [.. text.Split('\n').Select(x => string.Join(" ", E2kText.Tokenize(x.Trim()).Select(w => E2kText.TryNumber(w, out var v) ? E2kText.Number(Math.Round(v, 6)) : w))).Where(x => x.StartsWith("FRAMESECTION \"ET-", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
            var (ownText, ourText) = (Lines(File.ReadAllText(Path.ChangeExtension(save, ".e2k"))), Lines(E2kWriter.Write(engine.Model)));
            Check(ownText.SequenceEqual(ourText), "not in ETABS's text: " + string.Join("\n", ourText.Except(ownText).Concat(ownText.Except(ourText)))); // ETABS itself
            foreach (var f in theirs)
            {
                var extras = PropertyDefs.FrameExtras(f).Where(x => x.Key is "twb" or "IgnoreFlangeArea" or "MirrorAbt2" or "MirrorAbt3").ToDictionary(x => x.Key, x => x.Value);
                extras["DesignType"] = DefineTables.Rebar(engine.Model, f.Name)!["TYPE"];
                HandModel.Tools["define_frame_shape"].Run(JsonDocument.Parse(JsonSerializer.Serialize(new { name = "CPM-" + f.Name, shape = f.Shape, material = f.Material, dims = new[] { "D", "B", "TF", "TW" }.ToDictionary(k => k, k => f.Number(k)), extras })).RootElement, engine);
            }
            var said = engine.SaveIntoOpenedFile() ?? "";
            // The two whose web tapers had Ignore Flange ticked afterwards in a table, and ETABS left their areas as they were: that pair stays not proven.
            static bool Later(FrameSection f) => f.Name is "ET-T-TIP" or "ET-L-TIP";
            Check(said.StartsWith("Saved", StringComparison.Ordinal) && said.Contains("Not proven: the area of", StringComparison.Ordinal) && !said.Contains("ot proven: Concrete", StringComparison.Ordinal), said);
            var file = ProgramModel.Open(work);
            var list = file.Section(2).Field("FrameSections")!.Items!;
            (string Path, string Value)[] Of(string name) => [.. ProgramFileDiff.Dump(file, 2, "/FrameSections/" + list.FindIndex(x => x.Field("Name")!.Text == name) + "/").Select(l => System.Text.RegularExpressions.Regex.Replace(l, "^/FrameSections/[0-9]+", ""))
                .Select(l => (l[..l.IndexOf(": ", StringComparison.Ordinal)], l[(l.IndexOf(": ", StringComparison.Ordinal) + 2)..])).Where(l => !l.Item1.EndsWith("/Name", StringComparison.Ordinal) && !l.Item1.Contains("Guid", StringComparison.Ordinal) && !l.Item1.Contains("/Color", StringComparison.Ordinal))];
            static bool Same(string a, string b) => a == b || E2kText.TryNumber(a, out var x) && E2kText.TryNumber(b, out var y) && (Near(x, y) || Math.Abs(x) < 1e-3 && Math.Abs(y) < 1e-3);
            var differ = new List<string>();
            foreach (var f in theirs)
            {
                var (a, b) = (Of(f.Name), Of("CPM-" + f.Name));
                if (a.Length != b.Length) { differ.Add($"{f.Name}: {b.Length} values, ETABS's has {a.Length}"); continue; } // ETABS itself
                differ.AddRange(a.Zip(b).Where(p => p.First.Path != p.Second.Path || !Same(p.First.Value, p.Second.Value) && !(Later(f) && (p.First.Path.EndsWith("/Area", StringComparison.Ordinal) || p.First.Path.EndsWith("/34", StringComparison.Ordinal)))).Select(p => $"{f.Name}{p.First.Path}: ETABS {p.First.Value}, ours {p.Second.Value}")); // ETABS itself
            }
            Check(differ.Count == 0, $"{differ.Count} differ\n" + string.Join("\n", differ.Take(80)));
        }
        finally { File.Delete(work); }
    }

    /// <summary>ETABS's own file (00-base): a tee and an L, new and changed, a rectangle made a tee and back, and a mirrored L.</summary>
    static void EtabsSaves(string start)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-etabs-tee-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
        File.Copy(start, work);
        File.SetAttributes(work, FileAttributes.Normal);
        try
        {
            OfflineEtabs Open() => new(ProgramModelOpen.ReadItself(work)!.Model);
            var engine = Open();
            var unit = 1 / (ModelUnits.LengthM(engine.Model.Units.Length) ?? 1);
            var mat = engine.Model.Materials.First(m => m.IsConcrete).Name;
            void Do(string name, string shape, double[] size, object? extras = null) => HandModel.Tools["define_frame_shape"].Run(JsonDocument.Parse(JsonSerializer.Serialize(new { name, was = engine.Model.FrameSections.Exists(f => f.Name == name) ? name : null, shape, material = mat,
                dims = new[] { "D", "B", "TF", "TW" }.Zip(size).ToDictionary(p => p.First, p => p.Second * unit), extras = extras ?? new { } }, new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull })).RootElement, engine);
            string Save(string what)
            {
                var said = engine.SaveIntoOpenedFile() ?? "nothing saved";
                Check(said.StartsWith("Saved", StringComparison.Ordinal) && !said.Contains("ot proven: Concrete", StringComparison.Ordinal), $"{what}: {said}");
                Check(RecordCoverage.Check(ProgramFile.Read(work), RecordLayouts.Shipped("ETABS")).All(r => r.Same), what + ": the file does not read back whole"); // ETABS itself
                engine = Open();
                var again = engine.SaveIntoOpenedFile() ?? "";
                Check(!again.StartsWith("Saved", StringComparison.Ordinal), $"{what}: opened again, a save writes it again: {again}");
                return said;
            }
            FrameSection Section(string name) => engine.Model.FrameSections.Single(f => f.Name == name);
            string? Extra(string name, string field) => PropertyDefs.FrameExtras(Section(name)).GetValueOrDefault(field);
            void Is(string name, string shape, params double[] size) => Check(Section(name).Shape == shape && new[] { "D", "B", "TF", "TW" }.Zip(size).All(p => Near(Section(name).Number(p.First) ?? 0, p.Second * unit)), $"{name} came back as {string.Join(" ", Section(name).Lines[0])}");
            Value Record(string name) => ProgramModel.Open(work).Section(2).Field("FrameSections")!.Items!.Single(f => f.Field("Name")!.Text == name);

            double[] small = [0.7, 1.2, 0.2, 0.3], large = [0.8, 1.5, 0.25, 0.4], box = [0.6, 0.4];
            Do("CPM-T", "Concrete Tee", small, new { IgnoreFlangeArea = "Yes" });
            Do("CPM-L", "Concrete L", small);
            Do("CPM-R", "Concrete Rectangular", box);
            Save("new sections");
            Is("CPM-T", "Concrete Tee", small);
            Is("CPM-L", "Concrete L", small);
            Check(Extra("CPM-T", "IgnoreFlangeArea") == "Yes" && Record("CPM-T").Field("Shape")!.Number == 40 && Record("CPM-L").Field("Shape")!.Number == 26, "the records are not a tee's and an L's");
            var id = Record("CPM-T").Field("Guid")!.Text;

            Do("CPM-T", "Concrete Tee", large, new { IgnoreFlangeArea = "Yes" });
            Do("CPM-L", "Concrete Rectangular", box);
            Do("CPM-R", "Concrete Tee", small);
            Save("changed sections");
            Is("CPM-T", "Concrete Tee", large);
            Is("CPM-L", "Concrete Rectangular", box);
            Is("CPM-R", "Concrete Tee", small);
            Check(Record("CPM-T").Field("Guid")!.Text == id, "the changed tee is another section");

            // What its line does not say, alone: the web at its tip and Ignore Flange. Then a mirrored L, which is made plain again.
            Do("CPM-T", "Concrete Tee", large, new { twb = E2kText.Number(0.3 * unit) });
            Do("CPM-L", "Concrete L", small, new { MirrorAbt2 = "Yes", MirrorAbt3 = "Yes" });
            Save("a tip and a mirrored L");
            Check(Record("CPM-L").Field("Shape")!.Number == 26, "the mirrored L is not ETABS's own"); // ETABS itself
            Is("CPM-L", "Concrete L", small);
            Check(Extra("CPM-T", "IgnoreFlangeArea") is null && Extra("CPM-T", "twb") == E2kText.Number(0.3 * unit) && Extra("CPM-L", "MirrorAbt2") == "Yes" && Extra("CPM-L", "MirrorAbt3") == "Yes", "the tip or the Mirror ticks did not come back");
            Do("CPM-L", "Concrete L", small);
            Save("a mirrored L made plain");
            Check(Extra("CPM-L", "MirrorAbt2") is null && Record("CPM-L").Field("Shape")!.Number == 26, "the L is still mirrored");
        }
        finally { File.Delete(work); }
    }

    // Ehab's TEE2 of last-values-1: 30 x 30 x 8 x 8 in, as SAFE's form came, Ignore Flange ticked. Its design flange (from the slab) is the other form's, checked by "safe20 last values".
    static void OwnTee(string saves) => OwnShape(saves, "last-values-1.FDB", "TEE2", "Concrete Tee", new { DesignType = "Beam", IgnoreFlangeArea = "Yes" }, ["/FlangeOption"]);

    // Ehab's safe20-sections-l-tee, made through SAFE 20.1's API (2026-12-23): a column section there, with the bars of a rectangle of the form's first
    // size left in it. Its Section Type, bars and design flange, which the API leaves as no form does, are the other rows' business.
    static void OwnMirrors(string saves)
    {
        foreach (var (name, shape, extras) in new (string, string, object)[] { ("L-none", "Concrete L", new { DesignType = "Beam" }), ("L-m2", "Concrete L", new { DesignType = "Beam", MirrorAbt2 = "Yes" }), ("T-m3", "Concrete Tee", new { DesignType = "Beam", MirrorAbt3 = "Yes" }) })
            OwnShape(saves, "safe20-sections-l-tee.FDB", name, shape, extras, ["/ConcreteProperties@6/", "/Rebars", "@14/86:", "@14/63:", "/FlangeOption", "/FlangeWidth", "/FlangeDepth"]);
    }

    static void OwnShape(string saves, string save, string name, string shape, object extras, string[] apart)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-own-tee-" + Guid.NewGuid().ToString("N")[..8] + ".FDB");
        File.Copy(Path.Combine(saves, "safe20-RC-PN-asis.FDB"), work);
        File.SetAttributes(work, FileAttributes.Normal);
        try
        {
            var engine = new OfflineEtabs(ProgramModelOpen.ReadItself(work)!.Model);
            HandModel.Tools["define_frame_shape"].Run(JsonDocument.Parse(JsonSerializer.Serialize(new { name, shape, material = "4000Psi", dims = new { D = 30, B = 30, TF = 8, TW = 8 }, extras })).RootElement, engine);
            var said = engine.SaveIntoOpenedFile() ?? "";
            Check(said.StartsWith("Saved", StringComparison.Ordinal), said);
            string[] Of(string file) => [.. ProgramFileDiff.Dump(ProgramModel.Open(file), 2, "/FrameSections/" + ProgramModel.Open(file).Section(2).Field("FrameSections")!.Items!.FindIndex(x => x.Field("Name")!.Text == name) + "/").Where(l => !l.Contains("Guid", StringComparison.Ordinal) && !l.Contains("/Color", StringComparison.Ordinal) && !apart.Any(x => l.Contains(x, StringComparison.Ordinal)))];
            var (ours, theirs) = (Of(work), Of(Path.Combine(saves, save)));
            Check(!said.Contains("Not proven", StringComparison.Ordinal), said);
            Check(theirs.Length > 200, name + " is not in SAFE's file");
            static (string Path, string Value) Part(string l) { l = System.Text.RegularExpressions.Regex.Replace(l, "^/FrameSections/[0-9]+", ""); var at = l.IndexOf(": ", StringComparison.Ordinal); return (l[..at], l[(at + 2)..]); }
            static bool Same(string a, string b) => a == b || double.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) && double.TryParse(b, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y) && (x == y || Near(x, y));
            Check(ours.Length == theirs.Length, $"{name}: {ours.Length} values, SAFE's has {theirs.Length}");
            var differ = ours.Zip(theirs).Select(p => (Ours: Part(p.First), Theirs: Part(p.Second))).Where(p => p.Ours.Path != p.Theirs.Path || !Same(p.Ours.Value, p.Theirs.Value)).Select(p => $"{p.Theirs.Path}: SAFE {p.Theirs.Value}, ours {p.Ours.Value}").ToList();
            Check(differ.Count == 0, name + "\n" + string.Join("\n", differ));
        }
        finally { File.Delete(work); }
    }

    static void Saves(string start, double unit)
    {
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "cpm-safe-shapes-" + Guid.NewGuid().ToString("N")[..8])).FullName;
        try
        {
            var work = Path.Combine(folder, "S.FDB");
            File.Copy(start, work);
            File.SetAttributes(work, FileAttributes.Normal);
            OfflineEtabs Open() => new((ProgramModelOpen.ReadItself(work) ?? throw new Exception("the .FDB is not read by CSI ProMax itself")).Model);
            var engine = Open();
            void Do(string tool, object args) => HandModel.Tools[tool].Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, engine);
            string Save(string what, string says)
            {
                var said = engine.SaveIntoOpenedFile() ?? "nothing saved";
                Check(said.StartsWith("Saved", StringComparison.Ordinal), $"{what}: {said}");
                Check(said.Contains("Not proven: ", StringComparison.Ordinal) && said.Contains(says, StringComparison.Ordinal), $"{what} is not said to be not proven: {said}");
                var again = engine.SaveIntoOpenedFile() ?? "";
                Check(!again.StartsWith("Saved", StringComparison.Ordinal), $"{what}: a second save writes it again: {again}");
                Check(RecordCoverage.Check(ProgramFile.Read(work), RecordLayouts.Shipped("SAFE")).All(r => r.Same), what + ": the file does not read back whole");
                engine = Open(); // and once more from the file opened again
                again = engine.SaveIntoOpenedFile() ?? "";
                Check(!again.StartsWith("Saved", StringComparison.Ordinal), $"{what}: opened again, a save writes it again: {again}");
                return said;
            }
            FrameSection Section(string name) => engine.Model.FrameSections.Single(f => f.Name == name);
            string? Extra(string name, string field) => PropertyDefs.FrameExtras(Section(name)).GetValueOrDefault(field);
            Dictionary<string, string> Rebar(string name) => DefineTables.Rebar(engine.Model, name)!;
            bool Bars(string name) => (ProgramModel.Open(work).Section(2).Field("FrameSections")!.Items!.Single(f => f.Field("Name")!.Text == name).Field("Rebars")!.Items?.Count ?? 0) > 0;
            var mat = engine.Model.Materials.First(m => m.IsConcrete).Name;
            object Dims(double d, double b, double tf, double tw) => new { D = d * unit, B = b * unit, TF = tf * unit, TW = tw * unit };
            string N(double v) => E2kText.Number(v * unit);

            // New ones, a web that tapers, and Ignore Flange.
            Do("define_frame_shape", new { name = "CPM-TEE", shape = "Concrete Tee", material = mat, dims = Dims(30, 48, 6, 12), extras = new { IgnoreFlangeArea = "Yes", DesignType = "Beam" } });
            Do("define_frame_shape", new { name = "CPM-L", shape = "Concrete Tee", material = mat, dims = Dims(30, 36, 6, 12), extras = new { twb = N(10) }, modifiers = new { I3MOD = 0.35 } });
            Do("define_frame_shape", new { name = "CPM-GEN", shape = "General", material = mat, extras = new { t3 = "2", t2 = "1", Area = "1.5", As2 = "1.25", As3 = "1.2", I33 = "0.5", I22 = "0.125", J = "0.3", S33Pos = "0.51", S33Neg = "0.52", S22Pos = "0.26", S22Neg = "0.27", Z33 = "0.75", Z22 = "0.375", R33 = "0.57", R22 = "0.28", CGOffset2 = "0.05" } });
            var first = Save("new sections", "Concrete Tee CPM-TEE");
            Check(first.Contains("Concrete Tee CPM-L", StringComparison.Ordinal) && first.Contains("General section CPM-GEN", StringComparison.Ordinal), first);
            Check(Section("CPM-TEE") is { Shape: "Concrete Tee" } t && Near(t.Number("TW") ?? 0, 12 * unit) && Near(t.Number("TF") ?? 0, 6 * unit) && Extra("CPM-TEE", "IgnoreFlangeArea") == "Yes" && Rebar("CPM-TEE")["TYPE"] == "Beam", "the tee did not come back");
            Check(Section("CPM-L").Shape == "Concrete Tee" && Extra("CPM-L", "IgnoreFlangeArea") is null && Extra("CPM-L", "twb") == N(10) && PropertyDefs.Modifiers(Section("CPM-L").Lines, PropertyDefs.FrameModifiers)["I3MOD"] == 0.35, "the tapered tee did not come back");
            Check(Section("CPM-GEN").Shape == "General" && Extra("CPM-GEN", "I33") == "0.5" && Extra("CPM-GEN", "S22Neg") == "0.27" && Extra("CPM-GEN", "CGOffset2") == "0.05", "the General section did not come back");

            // Changed: another size, another shape both ways, a General section's value, and the rebar.
            Do("define_frame_shape", new { name = "CPM-TEE", was = "CPM-TEE", shape = "Concrete Tee", material = mat, dims = Dims(36, 48, 6, 14), extras = new { DesignType = "Beam" } });
            Do("define_frame_shape", new { name = "CPM-GEN", was = "CPM-GEN", shape = "General", material = mat, extras = new { t3 = "2", t2 = "1", Area = "1.6", I33 = "0.5", I22 = "0.125", J = "0.3" } });
            Do("define_frame_shape", new { name = "CPM-L", was = "CPM-L", shape = "Concrete Rectangular", material = mat, dims = new { D = 24 * unit, B = 12 * unit } });
            Save("changed sections", "Concrete Tee CPM-TEE");
            Check(Near(Section("CPM-TEE").Number("D") ?? 0, 36 * unit) && Extra("CPM-TEE", "IgnoreFlangeArea") is null && Extra("CPM-GEN", "Area") == "1.6" && Extra("CPM-GEN", "S22Neg") == "0" && Section("CPM-L").Shape == "Concrete Rectangular", "the changes did not come back");
            Do("define_frame_shape", new { name = "CPM-L", was = "CPM-L", shape = "Concrete Tee", material = mat, dims = Dims(30, 36, 6, 12) });
            var steelBars = engine.Model.Materials.First(m => m.Type == "Rebar").Name;
            Do("define_frame_rebar", new { section = "CPM-TEE", values = new { TYPE = "Beam", LONGBARMATERIAL = steelBars, CONFINEBARMATERIAL = steelBars, COVERTOP = 3 * unit, COVERBOTTOM = 2 * unit } });
            Save("a rectangle made a tee, and a tee's covers", "Concrete Tee CPM-L");
            Check(Section("CPM-L").Shape == "Concrete Tee" && Near(double.Parse(Rebar("CPM-TEE")["COVERTOP"], System.Globalization.CultureInfo.InvariantCulture), 3 * unit), "the covers did not come back");

            // A tee as a column, its bars drawn as in ETABS's own.
            Do("define_frame_shape", new { name = "CPM-TC", shape = "Concrete Tee", material = mat, dims = Dims(30, 30, 8, 8), extras = new { DesignType = "Column", IgnoreFlangeArea = "Yes" } });
            Save("a tee as a column", "section CPM-TC made a column");
            Check(Rebar("CPM-TC")["TYPE"] == "Column" && Bars("CPM-TC") && Section("CPM-TC").Shape == "Concrete Tee", "the tee is no column");

            // Section Type, both ways.
            Do("define_frame_section", new { name = "CPM-CB", kind = "column", depth = 24 * unit, width = 20 * unit, material = mat });
            engine.SaveIntoOpenedFile();
            Check(Rebar("CPM-CB")["TYPE"] == "Column" && Bars("CPM-CB"), "a new column has no bars");
            Do("define_frame_rebar", new { section = "CPM-CB", values = new { TYPE = "Beam", LONGBARMATERIAL = steelBars, CONFINEBARMATERIAL = steelBars, COVERTOP = 2.5 * unit, COVERBOTTOM = 2 * unit } });
            Save("a column made a beam", "section CPM-CB made a beam");
            Check(Rebar("CPM-CB")["TYPE"] == "Beam", "it is still a column");
            var beam = engine.Model.FrameSections.First(f => f.Shape == "Concrete Rectangular" && DefineTables.Rebar(engine.Model, f.Name)?["TYPE"] == "Beam" && !Bars(f.Name)).Name;
            foreach (var name in new[] { "CPM-CB", beam })
                Do("define_frame_rebar", new { section = name, values = new { TYPE = "Column", LONGBARMATERIAL = steelBars, CONFINEBARMATERIAL = steelBars, PATTERN = "R-4-3", COVER = 1.5 * unit } });
            Save("beams made columns", $"section {beam} made a column");
            Check(Rebar(beam) is var c && c["TYPE"] == "Column" && c["PATTERN"] == "R-4-3" && Bars(beam), "the beam is no column with its bars");

            // An L as SAFE's form comes, an L mirrored both ways that tapers and is a column, and a mirrored tee, each its own shape with its ticks.
            Do("define_frame_shape", new { name = "CPM-M", shape = "Concrete L", material = mat, dims = Dims(30, 30, 8, 8), extras = new { IgnoreFlangeArea = "Yes", MirrorAbt3 = "Yes", DesignType = "Beam" } });
            Do("define_frame_shape", new { name = "CPM-M2", shape = "Concrete L", material = mat, dims = Dims(30, 36, 6, 12), extras = new { twb = N(10), MirrorAbt2 = "Yes", MirrorAbt3 = "Yes", DesignType = "Column" }, modifiers = new { I3MOD = 0.35 } });
            Do("define_frame_shape", new { name = "CPM-M3", shape = "Concrete Tee", material = mat, dims = Dims(30, 36, 6, 12), extras = new { MirrorAbt3 = "Yes", DesignType = "Beam" } });
            var stands = Save("an L and mirrored sections", "Concrete L CPM-M");
            Check(stands.Contains("Concrete Tee CPM-M3", StringComparison.Ordinal), stands);
            void Is(string name, string shape, string? two, string? three, string type) => Check(Section(name).Shape == shape && Extra(name, "MirrorAbt2") == two && Extra(name, "MirrorAbt3") == three && Rebar(name)["TYPE"] == type, $"{name} came back as a {Section(name).Shape}, {Extra(name, "MirrorAbt2")}, {Extra(name, "MirrorAbt3")}, {Rebar(name)["TYPE"]}");
            Is("CPM-M", "Concrete L", null, "Yes", "Beam"); Is("CPM-M2", "Concrete L", "Yes", "Yes", "Column"); Is("CPM-M3", "Concrete Tee", null, "Yes", "Beam");
            Check(Extra("CPM-M", "IgnoreFlangeArea") == "Yes" && Extra("CPM-M2", "twb") == N(10) && PropertyDefs.Modifiers(Section("CPM-M2").Lines, PropertyDefs.FrameModifiers)["I3MOD"] == 0.35, "the L's own values did not come back");
            Value Record(string name) => ProgramModel.Open(work).Section(2).Field("FrameSections")!.Items!.Single(f => f.Field("Name")!.Text == name);
            Check(Record("CPM-M").Field("Shape")!.Number == 26 && Record("CPM-M3").Field("Shape")!.Number == 40, "the mirrored sections are not SAFE's own");

            // Changed, its covers and its notes too.
            Do("define_frame_shape", new { name = "CPM-M", was = "CPM-M", shape = "Concrete L", material = mat, dims = Dims(36, 30, 8, 8), extras = new { Notes = "corner beam", MirrorAbt2 = "Yes", DesignType = "Beam" } });
            Do("define_frame_rebar", new { section = "CPM-M3", values = new { TYPE = "Beam", LONGBARMATERIAL = steelBars, CONFINEBARMATERIAL = steelBars, COVERTOP = 3 * unit, COVERBOTTOM = 2 * unit } });
            Save("a changed L", "Concrete L CPM-M");
            Is("CPM-M", "Concrete L", "Yes", null, "Beam");
            Check(Record("CPM-M").Items![4].Text == "corner beam", $"its notes are {Record("CPM-M").Items![4].Text}");
            Check(Near(Section("CPM-M").Number("D") ?? 0, 36 * unit) && Near(double.Parse(Rebar("CPM-M3")["COVERTOP"], System.Globalization.CultureInfo.InvariantCulture), 3 * unit), "the changes did not come back");

            // The tick taken off.
            Do("define_frame_shape", new { name = "CPM-M3", was = "CPM-M3", shape = "Concrete Tee", material = mat, dims = Dims(30, 36, 6, 12), extras = new { DesignType = "Beam" } });
            Save("a tee mirrored no more", "Concrete Tee CPM-M3");
            Check(Record("CPM-M3").Field("Shape")!.Number == 40, "the tee is not SAFE's own");
            Is("CPM-M3", "Concrete Tee", null, null, "Beam");
            // An L with no tick is SAFE's own shape in both.
            Do("define_frame_shape", new { name = "CPM-M", was = "CPM-M", shape = "Concrete L", material = mat, dims = Dims(36, 30, 8, 8), extras = new { DesignType = "Beam" } });
            Save("an L mirrored no more", "Concrete L CPM-M");
            Check(Record("CPM-M").Field("Shape")!.Number == 26, "the L is not SAFE's own");
            Is("CPM-M", "Concrete L", null, null, "Beam");
        }
        finally { Directory.Delete(folder, true); }
    }
}
