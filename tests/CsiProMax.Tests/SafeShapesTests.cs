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
        yield return ("safe shapes: a mirrored L and tee stand as SAFE's form draws them", () =>
        {
            Dictionary<string, double> Of(string shape, bool two, bool three) => new EdbEdits.StandIn(shape, 30, 30, 8, 8, 8, false, two, three, false).Values(EdbEdits.OutlineShearArea);
            var (plain, form, both, side) = (Of("Concrete L", false, false), Of("Concrete L", false, true), Of("Concrete L", true, true), Of("Concrete L", true, false));
            // Picture 26: Mirror About Local 3-Axis ticked, the horizontal leg at the top, so the centroid is above the middle.
            Check(plain["CGOffset2"] < 0 && form["CGOffset2"] == -plain["CGOffset2"] && form["CGOffset3"] == plain["CGOffset3"] && side["CGOffset3"] == -plain["CGOffset3"] && side["CGOffset2"] == plain["CGOffset2"], "the centroid is on the wrong side");
            Check(form["I23"] == -plain["I23"] && both["I23"] == plain["I23"] && form["S33Pos"] == plain["S33Neg"] && side["S22Pos"] == plain["S22Neg"], "I23 and the moduli do not follow the mirror");
            foreach (var same in new[] { "Area", "I33", "I22", "J", "As2", "As3", "Z33", "Z22", "R33", "R22" }) Check(form[same] == plain[same] && both[same] == plain[same], same + " changes with the mirror");
            Check(Of("Concrete Tee", false, false)["CGOffset2"] > 0 && Of("Concrete Tee", false, true)["CGOffset2"] < 0, "a mirrored tee's flange is not at the bottom");
            // The words in the Notes, with the engineer's own before them.
            var it = new EdbEdits.StandIn("Concrete L", 0.75, 0.6, 0.2, 0.25, 0.2, true, true, false, true);
            Check(EdbEdits.StandIn.From(it.Words) == it && EdbEdits.StandIn.From(it.After("by hand | twice")) == it && EdbEdits.StandIn.Own(it.After("by hand | twice")) == "by hand | twice" && EdbEdits.StandIn.Own("plain") == "plain" && EdbEdits.StandIn.From("plain") is null, "the notes are not read back");
        });
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is { Length: > 0 } folder && Path.Combine(folder, "safe20-RC-PN-asis.FDB") is var own && File.Exists(own))
            yield return ("safe shapes: SAFE 20.1's file takes tees, General sections and a changed Section Type, and gives them back", () => Saves(own, 1));
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is { Length: > 0 } saves && File.Exists(Path.Combine(saves, "last-values-1.FDB")))
            yield return ("safe shapes: a concrete tee is the record SAFE 20.1 itself saved, field for field (last-values-1)", () => OwnTee(saves));
        if (Environment.GetEnvironmentVariable("CPM_SAFE22_FDB") is { Length: > 0 } newer && File.Exists(newer))
            yield return ("safe shapes: SAFE 22.7's file takes tees, General sections and a changed Section Type, and gives them back", () => Saves(newer, 0.025));
    }

    // Ehab's TEE2 of last-values-1: 30 x 30 x 8 x 8 in, as SAFE's form came, Ignore Flange ticked. Its design flange (from the slab) is the other form's, checked by "safe20 last values".
    static void OwnTee(string saves)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-own-tee-" + Guid.NewGuid().ToString("N")[..8] + ".FDB");
        File.Copy(Path.Combine(saves, "safe20-RC-PN-asis.FDB"), work);
        File.SetAttributes(work, FileAttributes.Normal);
        try
        {
            var engine = new OfflineEtabs(ProgramModelOpen.ReadItself(work)!.Model);
            HandModel.Tools["define_frame_shape"].Run(JsonDocument.Parse("""{"name":"TEE2","shape":"Concrete Tee","material":"4000Psi","dims":{"D":30,"B":30,"TF":8,"TW":8},"extras":{"DesignType":"Beam","IgnoreFlangeArea":"Yes"}}""").RootElement, engine);
            var said = engine.SaveIntoOpenedFile() ?? "";
            Check(said.StartsWith("Saved", StringComparison.Ordinal), said);
            string[] Of(string file) => [.. ProgramFileDiff.Dump(ProgramModel.Open(file), 2, "/FrameSections/" + ProgramModel.Open(file).Section(2).Field("FrameSections")!.Items!.FindIndex(x => x.Field("Name")!.Text == "TEE2") + "/").Where(l => !l.Contains("Guid", StringComparison.Ordinal) && !l.Contains("/Color", StringComparison.Ordinal) && !l.Contains("/FlangeOption", StringComparison.Ordinal))];
            var (ours, theirs) = (Of(work), Of(Path.Combine(saves, "last-values-1.FDB")));
            Check(!said.Contains("Not proven", StringComparison.Ordinal), said);
            Check(theirs.Length > 300, "SAFE's tee is not in its file");
            static (string Path, string Value) Part(string l) { l = System.Text.RegularExpressions.Regex.Replace(l, "^/FrameSections/[0-9]+", ""); var at = l.IndexOf(": ", StringComparison.Ordinal); return (l[..at], l[(at + 2)..]); }
            static bool Same(string a, string b) => a == b || double.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x) && double.TryParse(b, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y) && (x == y || Near(x, y));
            Check(ours.Length == theirs.Length, $"{ours.Length} values, SAFE's has {theirs.Length}");
            var apart = ours.Zip(theirs).Select(p => (Ours: Part(p.First), Theirs: Part(p.Second))).Where(p => p.Ours.Path != p.Theirs.Path || !Same(p.Ours.Value, p.Theirs.Value)).Select(p => $"{p.Theirs.Path}: SAFE {p.Theirs.Value}, ours {p.Ours.Value}").ToList();
            Check(apart.Count == 0, string.Join("\n", apart));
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

            // A tee as a column: no bars drawn.
            Do("define_frame_shape", new { name = "CPM-TC", shape = "Concrete Tee", material = mat, dims = Dims(30, 30, 8, 8), extras = new { DesignType = "Column", IgnoreFlangeArea = "Yes" } });
            Save("a tee as a column", "section CPM-TC made a column");
            Check(Rebar("CPM-TC")["TYPE"] == "Column" && !Bars("CPM-TC") && Section("CPM-TC").Shape == "Concrete Tee", "the tee is no column");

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

            // What no save places: an L as SAFE's form comes, an L mirrored both ways that tapers and is a column, and a mirrored tee, each a General
            // section of the same stiffness in the file and itself again in the Engine.
            Do("define_frame_shape", new { name = "CPM-M", shape = "Concrete L", material = mat, dims = Dims(30, 30, 8, 8), extras = new { IgnoreFlangeArea = "Yes", MirrorAbt3 = "Yes", DesignType = "Beam" } });
            Do("define_frame_shape", new { name = "CPM-M2", shape = "Concrete L", material = mat, dims = Dims(30, 36, 6, 12), extras = new { twb = N(10), MirrorAbt2 = "Yes", MirrorAbt3 = "Yes", DesignType = "Column" }, modifiers = new { I3MOD = 0.35 } });
            Do("define_frame_shape", new { name = "CPM-M3", shape = "Concrete Tee", material = mat, dims = Dims(30, 36, 6, 12), extras = new { MirrorAbt3 = "Yes", DesignType = "Beam" } });
            var stands = Save("an L and mirrored sections", "Concrete L CPM-M, mirrored, is in SAFE's file as a General section");
            Check(stands.Contains("Concrete Tee CPM-M3, mirrored,", StringComparison.Ordinal), stands);
            void Is(string name, string shape, string? two, string? three, string type) => Check(Section(name).Shape == shape && Extra(name, "MirrorAbt2") == two && Extra(name, "MirrorAbt3") == three && Rebar(name)["TYPE"] == type, $"{name} came back as a {Section(name).Shape}, {Extra(name, "MirrorAbt2")}, {Extra(name, "MirrorAbt3")}, {Rebar(name)["TYPE"]}");
            Is("CPM-M", "Concrete L", null, "Yes", "Beam"); Is("CPM-M2", "Concrete L", "Yes", "Yes", "Column"); Is("CPM-M3", "Concrete Tee", null, "Yes", "Beam");
            Check(Extra("CPM-M", "IgnoreFlangeArea") == "Yes" && Extra("CPM-M2", "twb") == N(10) && PropertyDefs.Modifiers(Section("CPM-M2").Lines, PropertyDefs.FrameModifiers)["I3MOD"] == 0.35, "the L's own values did not come back");
            Value Record(string name) => ProgramModel.Open(work).Section(2).Field("FrameSections")!.Items!.Single(f => f.Field("Name")!.Text == name);
            Check(Record("CPM-M").Field("Shape")!.Number == 10 && Record("CPM-M").Items![4].Text.StartsWith("CSI ProMax: Concrete L D=", StringComparison.Ordinal), "the file's section is not a General one that says what it is");

            // Changed, its covers and its type too, and its engineer's own notes stay before ours.
            Do("define_frame_shape", new { name = "CPM-M", was = "CPM-M", shape = "Concrete L", material = mat, dims = Dims(36, 30, 8, 8), extras = new { Notes = "corner beam", DesignType = "Beam" } });
            Do("define_frame_rebar", new { section = "CPM-M3", values = new { TYPE = "Beam", LONGBARMATERIAL = steelBars, CONFINEBARMATERIAL = steelBars, COVERTOP = 3 * unit, COVERBOTTOM = 2 * unit } });
            Save("a changed L", "Concrete L CPM-M is in SAFE's file");
            Is("CPM-M", "Concrete L", null, null, "Beam");
            Check(Record("CPM-M").Items![4].Text.StartsWith("corner beam | CSI ProMax: Concrete L D=", StringComparison.Ordinal), $"its notes are {Record("CPM-M").Items![4].Text}");
            Check(Near(Section("CPM-M").Number("D") ?? 0, 36 * unit) && Near(double.Parse(Rebar("CPM-M3")["COVERTOP"], System.Globalization.CultureInfo.InvariantCulture), 3 * unit), "the changes did not come back");

            // The tick taken off makes it SAFE's own tee; a value changed in SAFE makes the L the General section it is there.
            Do("define_frame_shape", new { name = "CPM-M3", was = "CPM-M3", shape = "Concrete Tee", material = mat, dims = Dims(30, 36, 6, 12), extras = new { DesignType = "Beam" } });
            Save("a tee mirrored no more", "Concrete Tee CPM-M3");
            Check(Record("CPM-M3").Field("Shape")!.Number == 40 && !Record("CPM-M3").Items![4].Text.Contains("CSI ProMax", StringComparison.Ordinal), "the tee is not SAFE's own");
            Is("CPM-M3", "Concrete Tee", null, null, "Beam");
            var there = Record("CPM-M2");
            there.Items![EdbEdits.SectionAt(there, 36)].Bytes = BitConverter.GetBytes(1.0);
            Check(EdbEdits.StandInOf(there) is null && EdbEdits.StandInOf(Record("CPM-M2")) is { Mirror2: true, Column: true }, "a changed General section is still read as the L");
        }
        finally { Directory.Delete(folder, true); }
    }
}
