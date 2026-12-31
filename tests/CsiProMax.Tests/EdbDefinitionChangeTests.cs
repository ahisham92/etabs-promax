using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// A link, spring or load pattern the file has already, given another value or type (2026-12-23), checked in the record itself:
/// what the change does not name stays, and the definition keeps its place and its GUID, which is what the objects that use it
/// go by. EdbSingleChangeTests says that a change is written; this says that it loses nothing. Needs 00-base (CPM_00_BASE); with
/// CPM_LINK_CHANGES, the folder of ETABS's own saves LC0, LC1 and LC2, the changed records are held against ETABS's.
/// </summary>
static class EdbDefinitionChangeTests
{
    const string Table = "Link Property Definitions - ";
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_LINK_CHANGES") is { Length: > 0 } saves && File.Exists(Path.Combine(saves, "LC0.EDB")))
            foreach (var save in new[] { "LC1", "LC2" })
                yield return ($"edb definition change: links, springs and load patterns changed as ETABS saved them ({save})", () => AsEtabs(saves, save));
        if (Environment.GetEnvironmentVariable("CPM_LINK_CHANGES") is { Length: > 0 } hys && File.Exists(Path.Combine(hys, "NPE10.EDB")))
            yield return ("edb definition change: multilinear plastic links of every hysteresis type are read and written as ETABS has them (NPE10)", () => HysteresisLinks(Path.Combine(hys, "NPE10.EDB")));
        if (Environment.GetEnvironmentVariable("CPM_LINK_CHANGES") is { Length: > 0 } gaps && File.Exists(Path.Combine(gaps, "GP4.EDB")))
            yield return ("edb definition change: links with two and three nonlinear directions from their form, as ETABS saved them (GP4)", () => FormLinks(Path.Combine(gaps, "GP4.EDB")));
        if (Environment.GetEnvironmentVariable("CPM_00_BASE") is not { Length: > 0 } file || !File.Exists(file)) yield break;
        yield return ("edb definition change: a gap's stiffness changed keeps its opening, mass, place and GUID", () => On(file, Gap));
        yield return ("edb definition change: a linear link keeps its coupled terms, and loses those of a direction taken off", () => On(file, Coupled));
        yield return ("edb definition change: a gap made linear, and a linear link made a damper, keep only what is the link's own", () => On(file, OtherType));
        yield return ("edb definition change: a link of the file given other rows in its form", () => On(file, FormRows));
        yield return ("edb definition change: springs given other stiffnesses in place", () => On(file, Springs));
        yield return ("edb definition change: load patterns to and from notional and prestress", () => On(file, Patterns));
    }

    /// <summary>The changes script LC0 made in ETABS 23.2 (2026-12-23), made by the Engine in LC0's own file: the links, springs
    /// and patterns are ETABS's, value for value. GUIDs and colours aside: a call of the API gives a link new ones, the Engine keeps them.</summary>
    static void AsEtabs(string saves, string save) => On(Path.Combine(saves, "LC0.EDB"), b =>
    {
        b.Save(e =>
        {
            object linear(double k, double c) => new { U1 = new { stiffness = k, damping = c }, U2 = new { stiffness = 2000.0 } };
            object other = new { U1 = new { stiffness = 5000.0, damping = 20.0 }, U2 = new { stiffness = 1000.0, damping = 10.0 } };
            Dictionary<string, string>[] gap(string name, string ke, string open) =>
            [
                new() { ["Name"] = name, ["Direction"] = "U1", ["Fixed"] = "No", ["TransKE"] = ke, ["TransCE"] = "0", ["TransK"] = "3000", ["TransOpen"] = open },
                new() { ["Name"] = name, ["Direction"] = "U2", ["Fixed"] = "No", ["TransKE"] = "2000", ["TransCE"] = "0" },
            ];
            if (save == "LC1")
            {
                Link(e, "LC-LIN", "LINEAR", linear(1500, 7));
                Rows(e, "LC-GAP", "GAP", "Gap", linear(1200, 0), gap("LC-GAP", "1200", "0.02"));
                Tool(e, "define_spring", new { kind = "point", name = "LC-PS", values = new { UX = 150, UY = 300, UZ = 450 } });
                foreach (var (kind, name) in new[] { ("line", "LC-LS"), ("area", "LC-AS") }) Tool(e, "define_spring", new { kind, name, values = new { U1 = 150, U2 = 300, U3 = 450 } });
                return;
            }
            Rows(e, "LC-LIN", "GAP", "Gap", linear(1000, 0), gap("LC-LIN", "1000", "0.01"));
            Link(e, "LC-LIN2", "DAMPER", other); Link(e, "LC-LIN3", "PLASTIC (WEN)", other); Link(e, "LC-GAP", "LINEAR", linear(1000, 5));
            foreach (var (name, type) in new[] { ("LC-SDL", "Notional"), ("LC-SDL2", "Prestress-Final"), ("LC-SDL3", "Construction"), ("LC-NOT", "Other"), ("LC-PTF", "Other") })
                Tool(e, "define_load_pattern", new { name, was = name, type, self_weight = 0 });
        });
        var diffs = ProgramFileDiff.Of(b.Now, ProgramModel.Open(Path.Combine(saves, save + ".EDB")), new HashSet<int> { 9, 10, 11 })
            .Where(d => !d.Path.StartsWith("/FrameSections", StringComparison.Ordinal) && !d.Path.EndsWith("LinkProperty@8/30", StringComparison.Ordinal)
                // ETABS adds a multi-step case to a Pattern Live - Auto pattern at each table edit of the script.
                && !(d.Section == 6 && d.Path == "/3")).ToList();
        Check(diffs.Count == 0, diffs.Count + ": " + string.Join(" | ", diffs.Take(12).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
    });

    /// <summary>ETABS 23.2's multilinear plastic links of each hysteresis type (NPE10, 2026-12-31): the file reads as ETABS's own .e2k says them, and each made
    /// again from the form's rows is ETABS's record.</summary>
    static void HysteresisLinks(string file) => On(file, b =>
    {
        // ETABS keeps the values in the file's own units: a last digit may differ.
        static string Near(string v) => double.TryParse(v, System.Globalization.CultureInfo.InvariantCulture, out var d) ? CsiProMax.E2k.E2kText.Number(Math.Round(d, 9)) : v;
        static List<string> Lines(string text) => [.. text.Split('\n').Select(l => string.Join(" ", CsiProMax.E2k.E2kText.Tokenize(l).Select(Near))).Where(l => l.StartsWith("LINKPROP", StringComparison.Ordinal) && l.Contains("HYSTYPE", StringComparison.Ordinal)).Distinct().Order(StringComparer.Ordinal)];
        var (mine, theirs) = (Lines(CsiProMax.E2k.E2kWriter.Write(ProgramModelOpen.ReadItself(file)!.Model, null, [])), Lines(File.ReadAllText(Path.ChangeExtension(file, ".e2k"))));
        Check(theirs.Count > 0 && mine.SequenceEqual(theirs), "the .e2k: " + string.Join(" | ", theirs.Except(mine).Take(2)) + " / ours " + string.Join(" | ", mine.Except(theirs).Take(2)));
        object two = new { U1 = new { stiffness = 1000.0, damping = 0.0 }, U2 = new { stiffness = 1100.0, damping = 0.0 } };
        const string words = "Pivot PivotAlpha1=10.1 PivotAlpha2=11.2 PivotBeta1=0.71 PivotBeta2=0.72 PivotEta=0.13|Pivot PivotAlpha1=12.1 PivotAlpha2=13.2 PivotBeta1=0.61 PivotBeta2=0.62 PivotEta=0.23;Concrete ConcreteFact=0.31|Concrete ConcreteFact=0.42;"
            + "BRB_Hardening BRBSym=Yes BRBTensHF=1.31 BRBTensMPD=21 BRBTensAPD=210 BRBTensPro=0.51|BRB_Hardening BRBSym=No BRBTensHF=1.32 BRBTensMPD=22 BRBTensAPD=220 BRBTensPro=0.52 BRBCompHF=1.43 BRBCompMPD=23 BRBCompAPD=230 BRBCompPro=0.53;"
            + "Degrading DegSym=Yes DegTensf0=0.91 DegTensf1=0.71 DegTensf2=0.41 DegTensx1=4 DegTensx2=9 DegTensADWF=0.11 DegStiff=0.21 DegLargeSml=0.31|Degrading DegSym=No DegTensf0=0.92 DegTensf1=0.72 DegTensf2=0.42 DegTensx1=5 DegTensx2=10 DegTensADWF=0.12 DegCompf0=0.93 DegCompf1=0.73 DegCompf2=0.43 DegCompx1=6 DegCompx2=11 DegCompADWF=0.13 DegStiff=0.22 DegLargeSml=0.32";
        var names = new[] { "QPIV", "QCON", "QBRB", "QDEG" };
        b.Save(e =>
        {
            foreach (var (name, dirs) in names.Zip(words.Split(';')))
                Rows(e, "T" + name, "MULTILINEAR PLASTIC", "Multilinear - Plastic", two, [.. dirs.Split('|').SelectMany((own, d) => new[] { (-100.0, -120000), (-10.0, -100000), (0.0, 0), (10.0, 100000), (100.0, 120000) }.Select((pt, i) =>
                {
                    var r = new Dictionary<string, string> { ["Name"] = "T" + name, ["Direction"] = "U" + (d + 1), ["TransPoint"] = (i + 1).ToString(), ["Displ"] = CsiProMax.E2k.E2kText.Number(pt.Item1), ["Force"] = pt.Item2.ToString() };
                    if (i > 0) return r;
                    (r["Fixed"], r["TransKE"], r["TransCE"], r["HysType"]) = ("No", d == 0 ? "1000" : "1100", "0", own.Split(' ')[0].Replace('_', ' '));
                    foreach (var kv in own.Split(' ').Skip(1).Select(x => x.Split('='))) r[kv[0]] = kv[1];
                    return r;
                }))]);
        });
        static string Say(Value v) => v.Items is { } items ? "[" + string.Join(" ", items.Select(Say)) + "]" : v.Kind == RecordLayouts.Kind.Double ? v.Double.ToString("G10", System.Globalization.CultureInfo.InvariantCulture) : v.Kind == RecordLayouts.Kind.Text ? v.Text : v.Number.ToString();
        foreach (var name in names)
        {
            var (ours, own) = (b.Of("Links", "T" + name).Fields, b.Of("Links", name).Fields);
            var off = Enumerable.Range(3, 27).Where(k => Say(ours[k]) != Say(own[k])).ToList();
            Check(off.Count == 0, name + ": " + string.Join(" | ", off.Select(k => $"{k}: {Say(ours[k])} / {Say(own[k])}")));
        }
    });

    /// <summary>The five links script GP4 made in ETABS 23.2 (2026-12-23), made again beside them from the form's rows.</summary>
    static void FormLinks(string file) => On(file, b =>
    {
        static Dictionary<string, string> Row(string name, string dof, double ke, double ce, params (string, string)[] more)
        {
            var r = new Dictionary<string, string> { ["Name"] = name, ["Direction"] = dof, ["Fixed"] = "No", ["TransKE"] = CsiProMax.E2k.E2kText.Number(ke), ["TransCE"] = CsiProMax.E2k.E2kText.Number(ce) };
            foreach (var (k, v) in more) r[k] = v;
            return r;
        }
        static Dictionary<string, string>[] Points(string name, string dof, double ke, double ce, params (string, string)[] more) =>
        [
            Row(name, dof, ke, ce, [.. more, ("TransPoint", "1"), ("Displ", "-2"), ("Force", "-100")]),
            new() { ["Name"] = name, ["Direction"] = dof, ["TransPoint"] = "2", ["Displ"] = "0", ["Force"] = "0" },
            new() { ["Name"] = name, ["Direction"] = dof, ["TransPoint"] = "3", ["Displ"] = "3", ["Force"] = "150" },
        ];
        object two = new { U1 = new { stiffness = 5000.0, damping = 20.0 }, U2 = new { stiffness = 1000.0, damping = 10.0 } };
        object three = new { U1 = new { stiffness = 5000.0, damping = 20.0 }, U2 = new { stiffness = 1000.0, damping = 10.0 }, U3 = new { stiffness = 900.0 } };
        b.Save(e =>
        {
            Rows(e, "T DAMPER", "DAMPER", "Damper - Exponential", two, Row("T DAMPER", "U1", 5000, 20, ("TransK", "6000"), ("TransC", "300"), ("TransCExp", "0.5")), Row("T DAMPER", "U2", 1000, 10, ("TransK", "1100"), ("TransC", "200"), ("TransCExp", "0.6")));
            Rows(e, "T WEN", "PLASTIC (WEN)", "Plastic Wen", two, Row("T WEN", "U1", 5000, 20, ("TransK", "6000"), ("TransYield", "100"), ("TransRatio", "0.1"), ("TransExp", "2")), Row("T WEN", "U2", 1000, 10, ("TransK", "1100"), ("TransYield", "90"), ("TransRatio", "0.2"), ("TransExp", "3")));
            Rows(e, "T MLE", "MULTILINEAR ELASTIC", "Multilinear - Elastic", two, [.. Points("T MLE", "U1", 5000, 20), .. Points("T MLE", "U2", 1000, 10)]);
            Rows(e, "T MLP", "MULTILINEAR PLASTIC", "Multilinear - Plastic", two, [.. Points("T MLP", "U1", 5000, 20, ("HysType", "Kinematic")), .. Points("T MLP", "U2", 1000, 10, ("HysType", "Takeda"))]);
            Rows(e, "T FRICTION", "FRICTION ISOLATOR", "Isolator - Friction", three, Row("T FRICTION", "U1", 5000, 20, ("TransK", "6000"), ("TransC", "5")),
                Row("T FRICTION", "U2", 1000, 10, ("TransK", "1100"), ("Slow", "0.04"), ("Fast", "0.06"), ("Rate", "0.01"), ("Radius", "2000")), Row("T FRICTION", "U3", 900, 0, ("TransK", "950"), ("Slow", "0.05"), ("Fast", "0.07"), ("Rate", "0.02"), ("Radius", "2500")));
        });
        // The other hysteresis types with values of their own in each direction (Ahmed 2026-12-31): the save reads each back from the record.
        (string, string)[] Pivot(double at) => [("HysType", "Pivot"), ("PivotAlpha1", N(10 + at)), ("PivotAlpha2", N(11 + at)), ("PivotBeta1", N(0.7 + at)), ("PivotBeta2", N(0.6 + at)), ("PivotEta", N(at))];
        (string, string)[] Own(string word, string sym, string yes, double at, params string[] keys) => [("HysType", word), (sym, yes), .. keys.Where(k => yes == "No" || !k.Contains("Comp")).Select((k, i) => (k, N(at + i / 16.0)))];
        static string N(double v) => CsiProMax.E2k.E2kText.Number(v);
        string[] brb = ["BRBTensHF", "BRBTensMPD", "BRBTensAPD", "BRBTensPro", "BRBCompHF", "BRBCompMPD", "BRBCompAPD", "BRBCompPro"];
        string[] deg = ["DegTensf0", "DegTensf1", "DegTensf2", "DegTensx1", "DegTensx2", "DegTensADWF", "DegCompf0", "DegCompf1", "DegCompf2", "DegCompx1", "DegCompx2", "DegCompADWF", "DegStiff", "DegLargeSml"];
        b.Save(e =>
        {
            Rows(e, "T ISO", "MULTILINEAR PLASTIC", "Multilinear - Plastic", two, [.. Points("T ISO", "U1", 5000, 20, ("HysType", "Isotropic")), .. Points("T ISO", "U2", 1000, 10, ("HysType", "Concrete"), ("ConcreteFact", "0.31"))]);
            Rows(e, "T PIV", "MULTILINEAR PLASTIC", "Multilinear - Plastic", two, [.. Points("T PIV", "U1", 5000, 20, Pivot(0.125)), .. Points("T PIV", "U2", 1000, 10, Pivot(0.25))]);
            Rows(e, "T BRB", "MULTILINEAR PLASTIC", "Multilinear - Plastic", two, [.. Points("T BRB", "U1", 5000, 20, Own("BRB Hardening", "BRBSym", "Yes", 1.5, brb)), .. Points("T BRB", "U2", 1000, 10, Own("BRB Hardening", "BRBSym", "No", 2.5, brb))]);
            Rows(e, "T DEG", "MULTILINEAR PLASTIC", "Multilinear - Plastic", two, [.. Points("T DEG", "U1", 5000, 20, Own("Degrading", "DegSym", "Yes", 0.5, deg)), .. Points("T DEG", "U2", 1000, 10, Own("Degrading", "DegSym", "No", 0.75, deg))]);
        });
        static string Say(Value v) => v.Items is { } items ? "[" + string.Join(" ", items.Select(Say)) + "]" : v.Kind == RecordLayouts.Kind.Double ? CsiProMax.E2k.E2kText.Number(v.Double) : v.Kind == RecordLayouts.Kind.Text ? v.Text : v.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var name in new[] { "DAMPER", "WEN", "MLE", "MLP", "FRICTION" })
        {
            var (ours, theirs) = (b.Of("Links", "T " + name).Fields, b.Of("Links", "GP " + name).Fields);
            var off = Enumerable.Range(2, ours.Count - 2).Where(k => k != 30 && Say(ours[k]) != Say(theirs[k])
                // A fixed length damper that is off: ETABS's own form gives its defaults (I11), its API leaves the four at 0 (GP4).
                && !(name == "DAMPER" && k == 15 && ours[k].Items!.Select((x, i) => (x, i)).All(x => x.i is >= 12 and <= 15 || x.x.Double == theirs[k].Items![x.i].Double))).ToList();
            Check(off.Count == 0, name + ": " + string.Join(" | ", off.Select(k => $"{k}: {Say(ours[k])} / {Say(theirs[k])}")));
        }
    });

    sealed class Bench(string source, string folder)
    {
        public string File = source;
        int saves;
        public ProgramModel Now => ProgramModel.Open(File);
        /// <summary>Changes the model as opened anew and saves it over nothing: the next change starts from that file.</summary>
        public EdbSave.Result Save(Action<OfflineEtabs> change)
        {
            var engine = new OfflineEtabs(ProgramModelOpen.ReadItself(File)!.Model);
            change(engine);
            var to = Path.Combine(folder, $"s{saves++}.EDB");
            var r = EdbSave.Save(File, engine.Model, to);
            Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused));
            File = to;
            return r;
        }
        public (int Place, List<Value> Fields) Of(string list, string name, int section = 2)
        {
            var items = Now.Section(section).Field(list)!.Items!;
            var at = items.FindIndex(x => x.Field("Name")?.Text == name);
            Check(at >= 0, $"{name} is not in {list}");
            return (at, items[at].Items!);
        }
    }

    static void On(string source, Action<Bench> test)
    {
        var folder = Directory.CreateTempSubdirectory("cpm-defchange-").FullName;
        try { test(new Bench(source, folder)); } finally { Directory.Delete(folder, true); }
    }

    static void Tool(OfflineEtabs engine, string tool, object args) => HandModel.Tools[tool].Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, engine);
    static void Link(OfflineEtabs e, string name, string type, object dofs) => Tool(e, "define_link", new { name, type, dofs });
    static string Numbers(Value v) => string.Join(",", v.Items!.Select(x => x.Kind == RecordLayouts.Kind.Double ? x.Double : x.Number));

    /// <summary>A link with the rows its form gives it: the lines the form writes, then the rows.</summary>
    static void Rows(OfflineEtabs e, string name, string type, string table, object dofs, params Dictionary<string, string>[] rows)
    {
        Link(e, name, type, dofs);
        var tables = e.Model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
        foreach (var t in tables.Keys.Where(k => k.StartsWith(Table, StringComparison.Ordinal))) tables[t].RemoveAll(r => r.GetValueOrDefault("Name") == name);
        if (!tables.TryGetValue(Table + table, out var list)) tables[Table + table] = list = [];
        list.AddRange(rows);
    }

    static Dictionary<string, string> GapRow(string stiffness, string opening) => new()
    {
        ["Name"] = "T-GAP", ["Direction"] = "U1", ["Fixed"] = "No", ["TransKE"] = stiffness, ["TransCE"] = "0", ["TransK"] = "3000", ["TransOpen"] = opening, ["Mass"] = "0.01", ["Weight"] = "200", ["Notes"] = "gap",
    };

    static void MakeGap(Bench b)
    {
        b.Save(e => { Rows(e, "T-GAP", "GAP", "Gap", new { U1 = new { stiffness = 1000.0 } }, GapRow("1000", "12")); Link(e, "T-LAST", "LINEAR", new { U1 = new { stiffness = 7.0 } }); Link(e, "T-FRI", "FRICTION ISOLATOR", new { U1 = new { stiffness = 9.0 }, U2 = new { stiffness = 3.0 } }); });
        Check(b.Of("Links", "T-FRI").Fields is var fr && fr[11].Items![0].Double == 9 && Numbers(fr[18]) == "1,1,0,0,0,0", "a friction isolator's U1 is nonlinear, or ETABS cannot build its analysis model");
        Check(b.Of("Links", "T-GAP").Fields[15].Items![0].Double == 12, "the gap was made with its opening");
    }

    static void Gap(Bench b)
    {
        MakeGap(b);
        var (place, was) = b.Of("Links", "T-GAP");
        var r = b.Save(e => Link(e, "T-GAP", "GAP", new { U1 = new { stiffness = 1500.0, damping = 2.0 } }));
        var (now, f) = b.Of("Links", "T-GAP");
        Check(now == place && f[1].Text == was[1].Text, $"place {place} to {now}, GUID {was[1].Text} to {f[1].Text}");
        Check(f[9].Items![0].Double == 1500 && f[10].Items![0].Double == 2, "the effective values are the new ones");
        Check(f[11].Items![0].Double == 3000 && f[15].Items![0].Double == 12 && f[18].Items![0].Number == 1, $"nonlinear stiffness {Numbers(f[11])}, opening {Numbers(f[15])}, flags {Numbers(f[18])}");
        Check(f[4].Double == was[4].Double && f[6].Double == was[6].Double && f[2].Text == "gap" && f[30].Number == was[30].Number, "mass, weight, notes and colour stay");
        Check(r.Unproven?.Any(x => x.Contains("T-GAP")) != true, "it is said not proven");
        Check(b.Of("Links", "T-LAST").Place == place + 1, "the link after it stays after it");
    }

    static void Coupled(Bench b)
    {
        object two = new { U1 = new { stiffness = 1000.0 }, U2 = new { stiffness = 500.0 } };
        b.Save(e => Rows(e, "T-LIN", "LINEAR", "Linear", two, new Dictionary<string, string>
        {
            ["Name"] = "T-LIN", ["U1Status"] = "Active", ["U2Status"] = "Active", ["StiffU1"] = "1000", ["StiffU1U2"] = "30", ["StiffU2"] = "500", ["DJ2"] = "250",
        }));
        Check(b.Of("Links", "T-LIN").Fields[13].Items![1].Double == 30, "the link was made with its coupled term");
        b.Save(e => Link(e, "T-LIN", "LINEAR", new { U1 = new { stiffness = 1200.0 }, U2 = new { stiffness = 500.0 } }));
        var f = b.Of("Links", "T-LIN").Fields;
        Check(f[13].Items![0].Double == 1200 && f[13].Items![1].Double == 30 && f[13].Items![2].Double == 500 && f[7].Double == 250, "matrix " + Numbers(f[13]) + ", shear distance " + f[7].Double);
        b.Save(e => Link(e, "T-LIN", "LINEAR", new { U1 = new { stiffness = 1200.0 } }));
        f = b.Of("Links", "T-LIN").Fields;
        Check(f[13].Items![0].Double == 1200 && f[13].Items!.Skip(1).All(x => x.Double == 0) && Numbers(f[17]) == "1,0,0,0,0,0", "matrix " + Numbers(f[13]) + ", active " + Numbers(f[17]));
    }

    static void OtherType(Bench b)
    {
        MakeGap(b);
        var guid = b.Of("Links", "T-GAP").Fields[1].Text;
        b.Save(e => { Link(e, "T-GAP", "LINEAR", new { U1 = new { stiffness = 40.0 } }); Link(e, "T-LAST", "DAMPER", new { U1 = new { stiffness = 7.0 } }); });
        var f = b.Of("Links", "T-GAP").Fields;
        Check(f[1].Text == guid && f[3].Number == 1 && f[13].Items![0].Double == 40 && f[9].Items!.Concat(f[11].Items!).All(x => x.Double == 0) && f[18].Items!.All(x => x.Number == 0) && f[15].Items![0].Double == 0, "the gap's own values are gone");
        Check(f[2].Text == "gap" && Math.Abs(f[4].Double - 0.01) < 1e-12, "its notes and mass stay");
        f = b.Of("Links", "T-LAST").Fields;
        Check(f[3].Number == 2 && f[9].Items![0].Double == 7 && f[13].Items!.All(x => x.Double == 0) && Numbers(f[15]).StartsWith("0,0,0,0,0,0,1,1,1,1,1,1,0,0,0,0,0", StringComparison.Ordinal), "the damper: " + Numbers(f[15]));
    }

    static void FormRows(Bench b)
    {
        MakeGap(b);
        var (place, was) = b.Of("Links", "T-GAP");
        b.Save(e => Rows(e, "T-GAP", "GAP", "Gap", new { U1 = new { stiffness = 1000.0 } }, GapRow("1000", "20")));
        var (now, f) = b.Of("Links", "T-GAP");
        Check(now == place && f[1].Text == was[1].Text && f[15].Items![0].Double == 20 && f[11].Items![0].Double == 3000 && f[34].Double == was[34].Double, "opening " + Numbers(f[15]));
    }

    static void Springs(Bench b)
    {
        static object Point(double v) => new { kind = "point", name = "T-PS", values = new { UX = v, UY = 2 * v, UZ = 3 * v, RX = 4 * v, RY = 5 * v, RZ = 6 * v } };
        static object Of(string kind, string name, double v) => new { kind, name, values = new { U1 = v, U2 = 2 * v, U3 = 3 * v } };
        b.Save(e => { Tool(e, "define_spring", Point(1)); Tool(e, "define_spring", Of("line", "T-LS", 1)); Tool(e, "define_spring", Of("area", "T-AS", 1)); });
        var guids = new[] { ("PointSprings", "T-PS"), ("Unknown8", "T-LS"), ("AreaSprings", "T-AS") }.Select(x => b.Of(x.Item1, x.Item2)).Select(x => (x.Place, x.Fields[1].Text)).ToList();
        b.Save(e => { Tool(e, "define_spring", Point(10)); Tool(e, "define_spring", Of("line", "T-LS", 10)); Tool(e, "define_spring", Of("area", "T-AS", 10)); });
        var after = new[] { ("PointSprings", "T-PS"), ("Unknown8", "T-LS"), ("AreaSprings", "T-AS") }.Select(x => b.Of(x.Item1, x.Item2)).ToList();
        Check(after.Select(x => (x.Place, x.Fields[1].Text)).SequenceEqual(guids), "places and GUIDs stay");
        Check(Numbers(after[0].Fields[7].Items![0]) == "10,0,20,0,0,30,0,0,0,40,0,0,0,0,50,0,0,0,0,0,60", Numbers(after[0].Fields[7].Items![0]));
        Check(after[1].Fields.Skip(8).Take(4).Select(x => x.Double).SequenceEqual([10, 20, 30, 0]) && after[2].Fields.Skip(7).Take(3).Select(x => x.Double).SequenceEqual([10, 20, 30]), "line and area");
    }

    static void Patterns(Bench b)
    {
        static object P(string name, string type) => new { name, was = name, type, self_weight = 0 };
        List<Value> Pattern(string n) => b.Now.Section(6).Items[0].Items!.Single(x => x.Field("Name")?.Text == n).Items!;
        long CaseMark(string n) => b.Now.Section(6).Items.SelectMany(x => x.Items ?? []).Single(x => x.Class == "LoadCase" && x.Field("Name")?.Text == n).Items![7].Number;
        b.Save(e => { Tool(e, "define_load_pattern", new { name = "T-A", type = "Other", self_weight = 0 }); Tool(e, "define_load_pattern", new { name = "T-B", type = "Prestress-Final", self_weight = 0 }); });
        var marks = (CaseMark("T-A"), CaseMark("T-B"));
        b.Save(e => { Tool(e, "define_load_pattern", P("T-A", "Prestress-Final")); Tool(e, "define_load_pattern", P("T-B", "Notional")); });
        Check(Pattern("T-A")[3].Number == 32 && Pattern("T-B")[3].Number == 12 && (CaseMark("T-A"), CaseMark("T-B")) == marks, "to prestress and to notional");
        b.Save(e => { e.Model.LoadPatterns.Find(p => p.Name == "T-B")!.Extra = ["NOTIONALLOAD", "\"Dead\"", "NOTIONALFACTOR", "0.005", "NOTIONALDIR", "\"Y\""]; });
        Check(Pattern("T-B")[12].Number > 0 && Pattern("T-B")[13].Double == 0.005 && Pattern("T-B")[14].Number == 2, "its base, ratio and direction");
        b.Save(e => { e.Model.LoadPatterns.Find(p => p.Name == "T-B")!.Extra = []; Tool(e, "define_load_pattern", P("T-B", "Other")); });
        Check(Pattern("T-B")[3].Number == 8 && Pattern("T-B")[12].Number == 0 && Pattern("T-B")[13].Double == 0.002 && Pattern("T-B")[14].Number == 1, "back to another type");
    }
}
