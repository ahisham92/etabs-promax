using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// SAFE 22.7's own file (format 23.01) written with ETABS's steps (Ahmed 2026-12-23): its frames, areas and groups are turned
/// into ETABS 23.2's records as they are read and turned back as they are written, so a file nothing changed comes back byte
/// for byte, and what SAFE 22.7 has no place for is refused. The tests on a file need CPM_SAFE22_FDB = a SAFE 22.7 .FDB
/// (Ahmed's, pc-captures/safe-samples/fdb-v23.01).
/// </summary>
static class Safe227Tests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>A model of the file with a change made, saved and opened again.</summary>
    static StructuralModel Saved(string path, Action<StructuralModel> change, string notProven, Action<string>? look = null)
    {
        var output = Path.Combine(Path.GetTempPath(), $"cpm-safe227-{Guid.NewGuid():N}.FDB");
        try
        {
            var model = EdbSave.Open(path);
            change(model);
            var r = EdbSave.Save(path, model, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            Check(r.Unproven?.Any(u => u.Contains(notProven, StringComparison.OrdinalIgnoreCase)) == true, $"not said to be not proven: {string.Join(" | ", r.Unproven ?? [])}");
            look?.Invoke(output);
            return EdbSave.Open(output);
        }
        finally { File.Delete(output); }
    }

    static Value Properties(ProgramModel m) => Enumerable.Range(1, m.SectionCount).Select(m.Section).First(x => x.Field("Shells") is not null);
    static Value Shell(ProgramModel m, string name) => Properties(m).Field("Shells")!.Items!.First(x => x.Field("Name")!.Text == name);

    /// <summary>The words of an assignment's lines, with one of them given another value (or another word).</summary>
    static void Word(List<List<string>> extra, string key, string value, params string[] instead)
    {
        foreach (var line in extra)
            for (var i = 0; i + 1 < line.Count; i++)
                if (line[i] == key || instead.Contains(line[i])) { line[i] = key; line[i + 1] = value; return; }
        if (extra.Count == 0) extra.Add([]);
        extra[0].AddRange([key, value]);
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe227: a group is turned into ETABS 23.2's record and back, and what SAFE 22.7 has no place for is refused", () =>
        {
            static Value Text(string t) => new() { Kind = Kind.Text, Name = "Name", Bytes = System.Text.Encoding.ASCII.GetBytes(t) };
            var section = new Value { Kind = Kind.Record, Items = [new Value { Kind = Kind.List, Items = [new Value { Kind = Kind.Record, Class = "Group", Format = 6, Items = [Text("CPM-G1")] }] }] };
            var up = Safe227Records.Up(7, section).Items![0].Items![0];
            Check(up.Format == 7 && up.Items!.Count == 5, "ETABS's group has four bytes more");
            var turned = Safe227Records.Up(7, section);
            Check(Safe227Records.Down(7, turned).Items![0].Items![0] is { Format: 6, Items.Count: 1 }, "it is turned back");
            turned.Items![0].Items![0].Items![4].Number = 1;
            var refused = false;
            try { Safe227Records.Down(7, turned); } catch (InvalidDataException) { refused = true; }
            Check(refused, "a value in a place SAFE 22.7 has not got is dropped");
            Check(Safe227Records.Is("SAFE", 2301) && !Safe227Records.Is("ETABS", 2301) && !Safe227Records.Is("SAFE", 1916), "only SAFE 22.7's file is turned");
        });

        yield return ("safe227: the joint a nonlinear case watches follows a renamed story", () =>
        {
            var m = new StructuralModel();
            m.LoadCases.Add(new LoadCase { Name = "Case-1", Lines = [["LOADCONTROL", "\"Full\"", "MONITOREDDISPL", "\"Joint\"", "DOF", "\"U1\"", "JOINT", "\"197\"", "\"Story1\""]] });
            StorySpans.Keep(m, ["Base", "Story1"], ["Base", "TOP"], new Dictionary<string, string> { ["Story1"] = "TOP" });
            Check(m.LoadCases[0].Lines[0][8] == "\"TOP\"" && m.LoadCases[0].Lines[0][7] == "\"197\"", string.Join(" ", m.LoadCases[0].Lines[0]));
        });

        yield return ("safe227: a punching overwrite goes with its own story's joint, whatever another story has on the same plan point", () =>
        {
            const string line = "PUNCHINGSHEAROVERWRITES \"5\" \"Story2\" CHECK \"Program Determined\" LOCTYPE \"Auto\" PERIMETER \"User Size\" USERXDIM 0.5 USERYDIM 0.5";
            var ends = new HashSet<string> { "5" };
            Check(EdbSave.LoneEnd(line, ends, (p, s) => (p, s) == ("5", "Story1")), "the joint is gone from Story2, so its overwrite goes, though Story1 has the point too");
            Check(!EdbSave.LoneEnd(line, ends, (p, s) => (p, s) == ("5", "Story2")), "an overwrite is dropped whose joint is still in the file");
            Check(!EdbSave.LoneEnd(line, [], (_, _) => false), "an overwrite is dropped that no deleted object stood on");

            var m = new StructuralModel();
            m.Passthrough.Add(new RawSection { Heading = "CONCRETE SLAB DESIGN PUNCHING OVERWRITES - GENERAL", Lines = ["  " + line.Replace(" ", "  ").Replace("0.5", "0.50"), "  " + line.Replace("Story2", "Story1")] });
            EdbSave.DropLoneJoints(m, [line]);
            Check(m.Passthrough[0].Lines.Count == 1 && m.Passthrough[0].Lines[0].Contains("Story1"), string.Join(" | ", m.Passthrough[0].Lines));
        });

        if (Environment.GetEnvironmentVariable("CPM_SAFE22_FDB") is not { Length: > 0 } path || !File.Exists(path)) yield break;

        yield return ("safe227: a floor taken away takes its own corner's punching overwrite with it, and a shared corner keeps its own", () =>
        {
            var m = EdbSave.Open(path);
            var with = SlabDefs.PunchingList(m).Select(p => p.Point).ToHashSet();
            bool Own(string n) => m.Areas.Count(x => x.PointNames.Contains(n)) == 1 && !m.Lines.Any(l => l.PointI == n || l.PointJ == n);
            var floor = m.AreaAssigns.Find(s => m.Areas.Find(x => x.Label == s.Label) is { } a && a.PointNames.Any(n => with.Contains(n) && Own(n)));
            if (floor is null) return; // Ahmed's file 1 has no such floor; file 2 has (F32)
            var gone = m.Areas.First(x => x.Label == floor.Label).PointNames.Where(n => with.Contains(n) && Own(n)).ToHashSet();
            var back = Saved(path, x => ModelOps.Remove(x, new ModelOps.Obj(false, floor.Label, floor.Story)), "");
            var left = SlabDefs.PunchingList(back).Select(p => p.Point).ToHashSet();
            Check(left.SetEquals(with.Except(gone)), $"overwrites gone: {string.Join(", ", with.Except(left))}, expected {string.Join(", ", gone)}");
        });

        yield return ("safe227: a file nothing changed comes back byte for byte", () =>
        {
            var m = ProgramModel.Open(path);
            for (var i = 1; i <= m.SectionCount; i++) m.Section(i);
            Check(m.Data(out _).AsSpan().SequenceEqual(m.File.Data), "the data is not the same");
        });

        yield return ("safe227: an SRSS combination, a concrete circle and a slab rebar are written and read back", () =>
        {
            var start = EdbSave.Open(path);
            var srss = Saved(path, m => m.Combos.Add(new LoadCombo { Name = "CPM-Q1", Lines = [["TYPE", "\"SRSS\""], ["LOADCASE", CsiProMax.E2k.E2kText.Quote(m.LoadCases.First(c => !c.Name.StartsWith('~')).Name), "SF", "1"]] }), "SRSS combination CPM-Q1");
            Check(srss.Combos.Find(c => c.Name == "CPM-Q1")?.Lines.Any(l => l.Contains("\"SRSS\"")) == true, "the combination reads otherwise");

            var concrete = start.Materials.First(m => m.IsConcrete).Name;
            var circle = Saved(path, m => m.FrameSections.Add(new FrameSection { Name = "CPM-CIR",
                Lines = [["MATERIAL", CsiProMax.E2k.E2kText.Quote(concrete), "SHAPE", "\"Concrete Circle\"", "D", "1"]] }), "circle CPM-CIR");
            Check(circle.FrameSections.Find(f => f.Name == "CPM-CIR")?.Shape == "Concrete Circle", "the circle reads otherwise");

            var rebar = start.Materials.First(m => m.Type == "Rebar").Name;
            var story = start.Stories[^1].Name;
            var bars = Saved(path, m => SlabDefs.SetSlabRebar(m, new SlabDefs.SlabRebar("CPM-SR", story, [1, 1], [5, 1], 0.6, 0.6, -0.05, "A", "20", rebar, 4, 0)), "CPM-SR");
            Check(SlabDefs.SlabRebars(bars).Single(b => b.Name == "CPM-SR") is { TotalBars: 4, WidthLeft: 0.6 }, "the slab rebar reads otherwise");
        });

        yield return ("safe227: a new stiff slab keeps its whole thickness, as SAFE 22.7's own stiff slabs do", () =>
        {
            var m = ProgramModel.Open(path);
            var own = Properties(m).Field("Shells")!.Items!.First(s => s.Field("Deck")!.Items![19].Number == 2);
            Check(own.Field("MembraneThickness")!.Double > 0 && own.Field("BendingThickness")!.Double > 0, "the file's own stiff slab");
            // From a plain slab, as the save does when no stiff slab of the file fits the new one.
            var plain = Properties(m).Field("Shells")!.Items!.First(s => s.Items![4].Number == 1 && s.Field("Deck")!.Items![19].Number == 0).Field("Name")!.Text;
            new EdbEdits(m).AddSlabPropertyOfType("CPM-ST", plain, "Stiff", "ShellThin", 0.4, null);
            var made = Shell(m, "CPM-ST");
            Check(new[] { "MembraneThickness", "BendingThickness", "SlabThickness" }.All(f => made.Field(f)!.Double == 0.4), "a thickness is not 0.4");
        });

        yield return ("safe227: a temperature gradient on a frame is written, read back and said to be not proven", () =>
        {
            var frame = EdbSave.Open(path).LineAssigns[0];
            var back = Saved(path, m => m.LineLoads.Add(new LineLoad { Object = frame.Label, Story = frame.Story,
                Tokens = ["TYPE", "\"TEMP\"", "LC", CsiProMax.E2k.E2kText.Quote(m.LoadPatterns.First(p => !p.Name.StartsWith('~')).Name), "T", "15", "TEMPGRAD", "7"] }), "temperature gradient on frame");
            // SAFE keeps a temperature at the top and one at the bottom, 15 between them and 7 per length apart.
            double Of(LineLoad l, string word) => double.Parse(CsiProMax.E2k.E2kText.Value(l.Tokens, word) ?? "0", System.Globalization.CultureInfo.InvariantCulture);
            var depth = back.FrameSections.First(x => x.Name == back.LineAssigns.First(a => a.Label == frame.Label && a.Story == frame.Story).Section).Number("D")!.Value;
            Check(back.LineLoads.Any(l => l.Object == frame.Label && l.Tokens.Contains("TEMPTOP") && Math.Abs(Of(l, "T") - 15) < 1e-6 && Math.Abs((Of(l, "TEMPTOP") - Of(l, "TEMPBOT")) - 7 * depth) < 1e-6), "the gradient reads otherwise");
        });

        foreach (var kind in new[] { LineKind.Beam, LineKind.Column })
            yield return ($"safe227: a copied {kind.ToString().ToLowerInvariant()} keeps its output stations", () =>
            {
                var frames = EdbSave.Open(path);
                var from = frames.LineAssigns.FirstOrDefault(a => frames.Line(a.Label)?.Kind == kind);
                if (from is null) return; // the file has none
                foreach (var (word, value, other) in new[] { ("MINNUMSTA", "5", "MAXSTASPC"), ("MAXSTASPC", "0.25", "MINNUMSTA") })
                {
                    ModelOps.Obj made = default!;
                    var back = Saved(path, m =>
                    {
                        made = ModelOps.Copy(m, new ModelOps.Obj(true, from.Label, from.Story), 0.37, 0.41);
                        Word(m.LineAssigns.First(a => a.Label == made.Label && a.Story == made.Story).Extra, word, value, other);
                    }, "new frame");
                    var extra = back.LineAssigns.First(a => a.Label == made.Label && a.Story == made.Story).Extra.SelectMany(l => l).ToList();
                    Check(CsiProMax.E2k.E2kText.Value(extra, word) == value && !extra.Contains(other), string.Join(" ", extra));
                }
            });

        yield return ("safe227: the first modal case and a load pattern deleted with its loads are said to be not proven", () =>
        {
            Saved(path, m => m.LoadCases.Add(new LoadCase { Name = "CPM-MOD", Lines = [["TYPE", "\"Modal - Eigen\"", "INITCOND", "\"NONE\""], ["MAXMODES", "12", "MINMODES", "1", "EIGENSHIFTFREQ", "0", "EIGENCUTOFF", "0", "EIGENTOL", "0.000000001"]] }), "add modal eigen case CPM-MOD");
            var with = Path.Combine(Path.GetTempPath(), $"cpm-safe227-{Guid.NewGuid():N}.FDB");
            try
            {
                Saved(path, m =>
                {
                    m.LoadPatterns.Add(new LoadPattern { Name = "CPM-LP", Type = "Live" });
                    var floor = m.AreaAssigns.First(a => m.Areas.First(x => x.Label == a.Label).Kind == AreaKind.Floor && a.Section is { Length: > 0 } s && !s.Equals("Opening", StringComparison.OrdinalIgnoreCase) && !s.Equals("None", StringComparison.OrdinalIgnoreCase));
                    m.AreaLoads.Add(new AreaLoad { Object = floor.Label, Story = floor.Story, Tokens = ["TYPE", "\"UNIFF\"", "DIR", "\"GRAV\"", "LC", "\"CPM-LP\"", "FVAL", "2"] });
                }, "", output => File.Copy(output, with));
                Saved(with, m =>
                {
                    m.LoadPatterns.RemoveAll(p => p.Name == "CPM-LP");
                    m.AreaLoads.RemoveAll(l => l.Pattern == "CPM-LP");
                    m.LoadCases.RemoveAll(c => c.Name == "CPM-LP");
                }, "remove the loads in pattern CPM-LP");
            }
            finally { File.Delete(with); }
        });

        yield return ("safe227: a first deck takes its unused materials and sizes from this file, not from the seed's", () =>
        {
            var start = EdbSave.Open(path);
            if (start.ShellSections.Any(s => s.IsDeck)) return;
            var concrete = CsiProMax.E2k.E2kText.Quote(start.Materials.First(m => m.IsConcrete).Name);
            var steel = CsiProMax.E2k.E2kText.Quote(start.Materials.First(m => m.Type == "Steel").Name);
            void Deck(string name, params string[] words) => Saved(path, m => m.ShellSections.Add(new ShellSection { Name = name, Lines = [[.. words]] }), name, output =>
            {
                var m = ProgramModel.Open(output);
                var made = Shell(m, name);
                var d = made.Field("Deck")!;
                long Type(long place) => Properties(m).Field("Materials")!.Items![(int)place - 1].Field("Type")!.Number;
                Check(Type(made.Items![3].Number) == 2, "the slab material is no concrete of this file");
                Check(Type(d.Items![5].Number) == 1, "the sheet material is no steel of this file");
                foreach (var k in new[] { 6, 7, 8, 9, 10, 11, 14, 15, 16 }) Check(d.Items[k].Double is > 0 and < 0.5, $"deck size {k} is {d.Items[k].Double} m");
                Check(Math.Abs(made.Field("SlabThickness")!.Double - 0.2032) < 1e-9, "the slab thickness is not 8 in");
                Check(d.Field("StudFu")!.Double is > 300000 and < 500000, $"a stud's Fu is {d.Field("StudFu")!.Double} kN/m2");
            });
            Deck("CPM-DU", "PROPTYPE", "\"Deck\"", "DECKTYPE", "\"Unfilled\"", "DECKMATERIAL", steel, "DECKRIBDEPTH", "0.075", "DECKRIBWIDTHTOP", "0.175", "DECKRIBWIDTHBOTTOM", "0.125", "DECKRIBSPACING", "0.3", "DECKSHEARTHICKNESS", "0.001", "DECKUNITWEIGHT", "0.11");
            Deck("CPM-DS", "PROPTYPE", "\"Deck\"", "DECKTYPE", "\"SolidSlab\"", "CONCMATERIAL", concrete, "DECKSLABDEPTH", "0.13", "SHEARSTUDDIAM", "0.019", "SHEARSTUDHEIGHT", "0.15", "SHEARSTUDFU", "400000");
        });
    }
}
