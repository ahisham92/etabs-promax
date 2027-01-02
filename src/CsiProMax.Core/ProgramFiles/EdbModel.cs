using System.Globalization;
using System.Text;
using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The model held in an ETABS .edb, read without ETABS into the Engine's own model (Ahmed 2026-12-04: the .edb must be
/// read complete and perfect, so all modelling lives in the Engine; only the analysis still runs in ETABS).
///
/// The records are read by <see cref="RecordReader"/>; this class turns what sections 1, 2 and 5 to 8 hold (units,
/// stories, grids, diaphragms, materials, rebar, frame, shell, link and spring properties, pier and spandrel names,
/// groups, functions, load patterns, cases, combinations, mass source) into the lines of an ETABS text file, in the
/// program's own order and words, and reads those with <see cref="E2kReader"/>: the model it gives is the same one an
/// .e2k export of the same file gives. Every rule here was learnt by comparing a file's records with the .e2k the
/// program exported from the same file (Model-A saved by 22.7, Model-C by 19.1, 2222 by 23.2), never from program code.
/// Sections 3 and 4 (point names, objects and their assignments) are not read yet: a model read from a file holds no
/// objects until they are.
/// </summary>
public static partial class EdbModel
{
    /// <summary>The model in the file, as far as the sections this version knows go.</summary>
    /// <param name="loneJoints">Also the joints that stand on their own (PutLoneJoints): for the model the Engine shows, not
    /// for a save's comparison, which goes by the program's own text.</param>
    public static StructuralModel Read(ProgramFile file, bool loneJoints = false)
    {
        var writer = MakeWriter(file);
        var model = E2kReader.Read(writer.Write());
        writer.PutTowers(model);
        writer.PutSlabLineReleases(model);
        writer.PutAssignRows(model);
        writer.PutDisplayColours(model);
        writer.PutSafeShapes(model);
        writer.PutRigidZones(model);
        model.AutoLoadsLeftOut = writer.UnsaidAutoLoads.Count > 0 ? writer.UnsaidAutoLoads : null;
        model.HingesOfFile = writer.HingesOfFile(model.Units);
        model.GeneratedHinges = GeneratedHinges.WithBars(model, writer.GeneratedHinges(model));
        model.LoneJointsForText = writer.LoneJoints.Count > 0 ? writer.LoneJoints : null;
        writer.PutDefinitionWords(model);
        writer.PutTextChanges(model);
        writer.PutViewColours(model);
        if (loneJoints) writer.PutLoneJoints(model);
        return model;
    }

    /// <summary>Puts the joints that stand on their own in the file just written into the model it was saved from, as opening
    /// it does: the two joints of a deleted design strip stay in the file, as ETABS leaves them, and the Engine had taken
    /// their plan points out with the strip (Model-A 061520, 2026-12-23).</summary>
    /// <param name="file">The file read back with its joints on their own, in the units of <paramref name="model"/>.</param>
    public static void TakeLoneJoints(StructuralModel model, StructuralModel file)
    {
        foreach (var lone in file.PointAssigns)
        {
            if (model.PointOn(lone.Point, lone.Story) is not null || file.Points.Find(p => p.Name == lone.Point) is not { } place) continue;
            if (!model.Points.Exists(p => p.Name == lone.Point)) model.Points.Add(place);
            model.PointAssigns.Add(lone);
        }
    }

    internal static Writer MakeWriter(ProgramFile file)
    {
        var layouts = RecordLayouts.For(file);
        var reader = new RecordReader(file.Data, layouts, RecordCoverage.FormatVersion(file));
        Value? first = null;
        Value Section(int n)
        {
            if (n == 1 && first is not null) return first;
            if (file.Sections is null || n > file.Sections.Length) throw new InvalidDataException($"The file has no section {n}.");
            var start = (int)file.Sections[n - 1];
            var end = n < file.Sections.Length ? (int)file.Sections[n] : file.Data.Length;
            var values = TowerRecords.Of(() => Section(1), n, Safe227Records.Of(file, n, reader.ReadSection(n, start, end)));
            if (n == 1) first = values;
            return values;
        }
        return new Writer(file.Program, file.Version2, Section(1), Section(2), Section(5), Section(6), Section(7), Section(8), Section(3), Section(4)) { S9 = Section(9), S10 = Section(10), S11 = Section(11) };
    }

    /// <summary>The covered sections of the file as the lines of the program's text file.</summary>
    public static string E2k(ProgramFile file)
    {
        var layouts = RecordLayouts.For(file);
        var reader = new RecordReader(file.Data, layouts, RecordCoverage.FormatVersion(file));
        Value? first = null;
        Value Section(int n)
        {
            if (n == 1 && first is not null) return first;
            if (file.Sections is null || n > file.Sections.Length) throw new InvalidDataException($"The file has no section {n}.");
            var start = (int)file.Sections[n - 1];
            var end = n < file.Sections.Length ? (int)file.Sections[n] : file.Data.Length;
            var values = TowerRecords.Of(() => Section(1), n, Safe227Records.Of(file, n, reader.ReadSection(n, start, end)));
            if (n == 1) first = values;
            return values;
        }
        return new Writer(file.Program, file.Version2, Section(1), Section(2), Section(5), Section(6), Section(7), Section(8), Section(3), Section(4)) { S9 = Section(9), S10 = Section(10), S11 = Section(11) }.Write();
    }

    /// <summary>The program's unique name of each joint (by point and story), frame (by label and story) and area (by
    /// label and story), as the .e2k names them: what an edit of the file needs to find the object a text line means.</summary>
    public sealed record ObjectNames(Dictionary<(string Point, string Story), string> Joints,
        Dictionary<(string Label, string Story), string> Frames, Dictionary<(string Label, string Story), string> Areas)
    {
        /// <summary>The file's default design combinations (Is Auto, field 48), which ETABS's .e2k leaves out (K06).</summary>
        public HashSet<string> AutoCombos { get; init; } = [];
        /// <summary>The joints on ETABS's own points, at the diaphragms' centres: the model has not got them, but a load can be on one (AS1a, 2026-12-31).</summary>
        public Dictionary<(string Point, string Story), string> Centres { get; init; } = [];
        /// <summary>The further frames on a line that has one already, in the file's order (LineAssign.Seconds).</summary>
        public Dictionary<(string Label, string Story), List<string>> Seconds { get; init; } = [];
        /// <summary>Each concrete column section's longitudinal, corner and confinement bar by name (EdbEdits.ColumnBars.cs):
        /// the text has only their areas, so a save would write the same bars again each time.</summary>
        public Dictionary<string, string?[]> ColumnBars { get; init; } = [];
        /// <summary>The file is SAFE 20.1's own (format 19.16): steps proven on its saves only, such as a group renamed in place.</summary>
        public bool Safe20 { get; init; }
        /// <summary>The file is SAFE 22.7's own (format 23.01), written with ETABS 23.2's steps (Safe227Records).</summary>
        public bool Safe227 { get; init; }
    }

    /// <summary>The text file of the file's model, with the unique names of its objects.</summary>
    public static (string Text, ObjectNames Names) E2kWithNames(ProgramFile file)
    {
        var layouts = RecordLayouts.For(file);
        var reader = new RecordReader(file.Data, layouts, RecordCoverage.FormatVersion(file));
        Value? first = null;
        Value Section(int n)
        {
            if (n == 1 && first is not null) return first;
            if (file.Sections is null || n > file.Sections.Length) throw new InvalidDataException($"The file has no section {n}.");
            var start = (int)file.Sections[n - 1];
            var end = n < file.Sections.Length ? (int)file.Sections[n] : file.Data.Length;
            var values = TowerRecords.Of(() => Section(1), n, Safe227Records.Of(file, n, reader.ReadSection(n, start, end)));
            if (n == 1) first = values;
            return values;
        }
        var writer = new Writer(file.Program, file.Version2, Section(1), Section(2), Section(5), Section(6), Section(7), Section(8), Section(3), Section(4)) { S9 = Section(9), S10 = Section(10), S11 = Section(11) };
        var text = writer.Write();
        return (text, writer.Names());
    }

    /// <summary>The text file lines of sections already read (1, 2 and 5 to 8, in that order).</summary>
    public static string E2k(string program, string version, Value s1, Value s2, Value s5, Value s6, Value s7, Value s8, Value? s3 = null, Value? s4 = null) =>
        new Writer(program, version, s1, s2, s5, s6, s7, s8, s3, s4).Write();

    /// <summary>Whether a line of the program's own text file under <paramref name="heading"/> is one this version reads
    /// from the .edb: under LOAD PATTERNS, the patterns and their automatic seismic and wind load definitions.</summary>
    public static bool Reads(string heading, string line)
    {
        var words = E2kText.Tokenize(line);
        return heading switch
        {
            "LOAD PATTERNS" => words.Count > 0 && words[0] is "LOADPATTERN" or "SEISMIC" or "WIND" or "WINDEXPOSURE",
            _ => true,
        };
    }

    /// <summary>The ETABS words for the units the file's values are in (ProjectStartup: length, force, temperature),
    /// in the order of the program's own lists (eLength, eForce, eTemperature).</summary>
    internal static readonly string[] LengthUnits = ["", "IN", "FT", "MICRON", "MM", "CM", "M"];
    internal static readonly string[] ForceUnits = ["", "LB", "KIP", "N", "KN", "KGF", "TONF"];
    internal static readonly string[] TemperatureUnits = ["", "F", "C"];

    /// <summary>The Engine's name for SAFE's modal case whose modes came from ETABS.</summary>
    public const string ExternalModal = "Modal - External";

    /// <summary>
    /// The default design combinations of a SAFE file (Is Auto Yes: DConS1 and on), which the text file leaves out as ETABS's own does. They
    /// go into the model marked Auto, so the Engine lists them, its .e2k still leaves them out, and SAFE's .f2k has them (Ahmed 2026-12-30:
    /// nothing is missing after a file is opened; a SAFE 20.3 model had 232).
    /// </summary>
    public static void TakeAutoCombinations(StructuralModel model, ProgramFile file)
    {
        if (!file.Program.StartsWith("SAFE", StringComparison.Ordinal)) return;
        foreach (var c in E2kReader.Read(MakeWriter(file).AutoCombinations()).Combos.Where(c => !model.Combos.Exists(x => x.Name == c.Name)))
        {
            c.Auto = true;
            model.Combos.Add(c);
        }
    }

    /// <summary>Where a combination says it is a default design one: 48, and 53 in SAFE 20.1's record (format 8), which has five fields more before it.</summary>
    internal static int ComboAuto(Value combo) => combo.Format == 8 ? 53 : 48;

    internal sealed partial class Writer
    {
        readonly string program, version;
        readonly Value s1, s2, s5, s6, s7, s8;
        /// <summary>SAFE 20.1's own file (its third header text 20.x): a few records keep their values in another code.</summary>
        bool Safe20 => program.Trim() == "SAFE" && version.Trim().StartsWith("20.", StringComparison.Ordinal);
        readonly StringBuilder text = new();
        List<string> materials = [], frameSections = [], shells = [], links = [], stories = [], patterns = [],
            cases = [], combos = [], functions = [], rebars = [], diaphragms = [];

        public Writer(string program, string version, Value s1, Value s2, Value s5, Value s6, Value s7, Value s8, Value? s3 = null, Value? s4 = null)
        {
            this.s3 = s3; this.s4 = s4;
            this.program = program; this.version = version;
            this.s1 = s1; this.s2 = s2; this.s5 = s5; this.s6 = s6; this.s7 = s7; this.s8 = s8;
            materials = Records(s2, 0).Select(r => r.Field("Name")!.Text).ToList();
            rebars = Records(s2, 1).Select(r => r.Field("Name")!.Text).ToList();
            frameSections = Records(s2, 2).Select(r => r.Field("Name")!.Text).ToList();
            shells = Records(s2, 8).Select(r => r.Field("Name")!.Text).ToList();
            links = Records(s2, 9).Select(r => r.Field("Name")!.Text).ToList();
            diaphragms = Records(s1, 32).Select(r => r.Field("Name")!.Text).ToList();
            patterns = Records(s6, 0).Select(r => r.Field("Name")!.Text).ToList();
            cases = Records(s6, 3).Select(r => r.Field("Name")!.Text).ToList();
            combos = Records(s6, 5).Select(r => r.Field("Name")!.Text).ToList();
            functions = Records(s6, 9).Select(r => r.Field("Name")!.Text).ToList();
        }

        /// <summary>The program's own default design combinations alone, in the words of its text file.</summary>
        public string AutoCombinations() { Combinations(autoOnly: true); return text.ToString(); }

        public string Write()
        {
            Heading("PROGRAM INFORMATION");
            Line("PROGRAM", Q(program), "VERSION", Q(version));
            Controls();
            Stories();
            Grids();
            Diaphragms();
            Materials();
            Rebars();
            FrameSections();
            ConcreteSections();
            Tendons();
            PierSections();
            SectionDesignerSections();
            Shells();
            Links();
            PanelZones();
            PointSprings();
            LineSprings();
            AreaSprings();
            NamedSets();
            PierSpandrelNames();
            Objects();
            PointCoordinates();
            LineConnectivities();
            AreaConnectivities();
            LinkConnectivities();
            StripObjects();
            TendonObjects();
            Groups();
            SectionCuts();
            PointAssigns();
            LineAssigns();
            LineCurves();
            FrameHinges();
            AreaAssigns();
            AreaCurves();
            LinkAssigns();
            TendonAssigns();
            Functions();
            LoadPatterns();
            PointLoads();
            FrameLoads();
            ShellUniformLoadSets();
            ShellLoads();
            TendonLoads();
            AnalysisOptions();
            MassSource();
            LoadCases();
            Combinations();
            AutoConstruction();
            WalkingVibrations();
            FloorVibrationSets();
            PerformanceChecks();
            TableSets();
            SteelPreference();
            DesignCodes(); // DesignCodes.cs
            Safe20SlabPreferences(); // EdbModel.Safe20Preferences.cs
            StripOverwrites();
            PunchingOverwrites(); // EdbModel.Punching.cs
            Tail();
            return text.ToString();
        }

        // ---- section 1: units, titles, stories, grids, diaphragms ----

        void Controls()
        {
            Heading("CONTROLS");
            var startup = Record(s1, 1);
            Line("UNITS", Q(Word(ForceUnits, I(startup, 2))), Q(Word(LengthUnits, I(startup, 1))), Q(Word(TemperatureUnits, I(startup, 3))));
            var info = Record(s1, 2);
            if (Text(info.Field("Title1")) is { } title1) Line("TITLE1", Q(title1));
            if (Text(info.Field("Title2")) is { } title2) Line("TITLE2", Q(title2));
            Line("PREFERENCE", "MERGETOL", N(D(Record(s1, 7), 1)));
            var llrf = Record(s1, 31);
            // Field 1 is the method and each method has its own words, as ETABS 23.2's .e2k of tonight's E1-E5 shows them
            // (2026-12-14): E1 None, E2 User (USERUBC97), E3 Curves, E4 Stories, E5 Code (EdbEdits.Llrf).
            // 0 is a new model's code not set yet (00-base, 23.2): the program writes its default, ASCE7-10. 2 is ASCE7-05
            // (W07 of FINALSAVES2, ETABS Plus 23.2 2026-12-17: Tributary Area ASCE7-05 with All Forces/Components).
            var code = I(llrf, 2) switch { 0 or 3 => "ASCE7-10", 2 => "ASCE7-05", var m => EdbEdits.LlrfCodeNumbers.FirstOrDefault(c => c.Value == m).Key ?? "Method" + m };
            // Field 10 is Application to Columns, 1 All Forces/Components: COLUMNALLFORCES "YES" after the minimums (F1, 2026-12-14).
            string[] Mins() => [.. I(llrf, 11) == 1 ? ["USEDEFAULTMIN", Q("YES")] : new[] { "USEDEFAULTMIN", Q("NO"), "MINSINGLE", N(D(llrf, 5)), "MINMULTI", N(D(llrf, 6)) },
                .. I(llrf, 10) == 1 ? new[] { "COLUMNALLFORCES", Q("YES") } : []];
            switch (I(llrf, 1))
            {
                case 0: Line("RLLF", "METHOD", Q("NONE")); break;
                case 2: Line(["RLLF", "METHOD", Q("USERUBC97"), "USERR", N(D(llrf, 3)), "USERAMIN", N(D(llrf, 4)), .. Mins()]); break;
                case 3:
                    Line(["RLLF", "METHOD", Q("USERCURVES"), .. Mins()]);
                    var curves = List(llrf, 14);
                    for (var c = 0; c < Math.Min(I(llrf, 12), curves.Count); c++)
                    {
                        var curve = curves[c];
                        var (areas, factors) = (curve.Items![1].Items ?? [], curve.Items[2].Items ?? []);
                        for (var p = 0; p < Math.Min(areas.Count, factors.Count); p++)
                        {
                            string[] w = ["RLLF", "CURVE", (c + 1).ToString(CultureInfo.InvariantCulture), "CURVEPOINT", (p + 1).ToString(CultureInfo.InvariantCulture), "TRIBAREA", N(areas[p].Double), "REDFACTOR", N(factors[p].Double)];
                            Line(p == 0 ? [.. w, "DLOVERLL", N(D(curve, 3))] : w);
                        }
                    }
                    break;
                case 4:
                    // COLUMNALLFORCES "YES" with no minimums before it (X05 of FINALSAVES3, 2026-12-22).
                    Line(["RLLF", "METHOD", Q("USERSTORIES"), .. Mins().SkipWhile(w => w != "COLUMNALLFORCES")]);
                    if (llrf.Items![16].Items is [var counts, var reductions])
                        for (var r = 0; r < Math.Min(I(llrf, 15), Math.Min(counts.Items?.Count ?? 0, reductions.Items?.Count ?? 0)); r++)
                            Line("RLLF", "NUMSTORY", counts.Items![r].Number.ToString(CultureInfo.InvariantCulture), "REDFACTOR", N(reductions.Items![r].Double));
                    break;
                default: Line(["RLLF", "METHOD", Q(code), .. Mins()]); break;
            }
        }

        /// <summary>What the towers have beside their names: the colour, the notes and the name they have in this file.</summary>
        internal void PutTowers(StructuralModel model)
        {
            foreach (var t in Towers())
                if (model.Towers?.Find(x => x.Name == t.Items![TowerRecords.TowerName].Text) is { } tower)
                    (tower.InFile, tower.Notes, tower.Color) = (tower.Name, t.Items![TowerRecords.TowerNotes].Text is { Length: > 0 } note ? note : null, $"{t.Items![TowerRecords.TowerColour].Number & 0xFF},{t.Items[TowerRecords.TowerColour].Number >> 8 & 0xFF},{t.Items[TowerRecords.TowerColour].Number >> 16 & 0xFF}");
        }

        /// <summary>The stories, top first, one tower after the other (TowerRecords). A story's similar-to is its 1-based place in
        /// that list; the master story flag is the top byte of the whole number after the elevation.</summary>
        List<Value> StoryRecords() => TowerRecords.TowersOf(s1).SelectMany(StoriesIn).ToList();

        static IEnumerable<Value> StoriesIn(Value tower) => List(tower, TowerRecords.StoryList).Where(s => s.Class is not null && s.Field("Name")!.Text != Nothing);

        /// <summary>The towers in a file that allows several (Options > Allow Multiple Towers), or none.</summary>
        List<Value> Towers() => program.StartsWith("ETABS", StringComparison.Ordinal) && TowerRecords.Allowed(s1) ? TowerRecords.TowersOf(s1) : []; // ETABS itself

        void Stories()
        {
            var towers = Towers();
            if (towers.Count > 0)
            {
                Heading("TOWERS");
                foreach (var tower in towers) Line("TOWER", Q(tower.Items![TowerRecords.TowerName].Text));
                Heading("STORIES - IN SEQUENCE FROM TOP - FOR EACH TOWER");
            }
            else Heading("STORIES - IN SEQUENCE FROM TOP");
            var all = StoryRecords();
            // The first story of each tower says the tower, and every name on these lines goes without it.
            Dictionary<int, string> tops = [], bases = [];
            var cut = new string[all.Count];
            var next = 0;
            foreach (var tower in towers)
            {
                var (own, count) = (tower.Items![TowerRecords.TowerName].Text, StoriesIn(tower).Count());
                tops[next] = own;
                bases[next + count - 1] = own;
                for (var i = next; i < next + count; i++) cut[i] = towers.Count > 1 ? own + "-" : "";
                next += count;
            }
            string Plain(int i) => all[i].Field("Name")!.Text[(cut[i]?.Length ?? 0)..];
            for (var i = 0; i < all.Count; i++)
            {
                var s = all[i];
                var name = Plain(i);
                if (i == all.Count - 1 || bases.ContainsKey(i)) { Line("STORY", Q(name), "ELEV", N(s.Field("Elevation")!.Double)); continue; }
                var words = new List<string> { "STORY", Q(name), "HEIGHT", N(s.Field("Height")!.Double) };
                var master = (I(s, 7) >> 24 & 0xFF) != 0;
                var similar = (int)I(s, 2);
                if (master) words.AddRange(["MASTERSTORY", Q("Yes")]);
                else if (similar > 0 && similar <= all.Count) words.AddRange(["SIMILARTO", Q(Plain(similar - 1))]);
                // A splice story after them, as ETABS's own E1.e2k (2026-12-14) says it: SPLICE "Yes" SPLICEHEIGHT 1500.
                if (EdbEdits.StorySplice(s) is (true, var spliceAt)) words.AddRange(["SPLICE", Q("Yes"), "SPLICEHEIGHT", N(spliceAt)]);
                if (tops.TryGetValue(i, out var top)) words.AddRange(["TOWER", Q(top)]);
                Line([.. words]);
            }
            stories = all.Select(s => s.Field("Name")!.Text).ToList();
        }

        void Grids()
        {
            Heading("GRIDS");
            var storyNames = StoryRecords().Select(s => s.Field("Name")!.Text).ToList();
            var towers = Towers();
            foreach (var (g, tower) in TowerRecords.SystemLists(s1).SelectMany((list, t) => (list.Items ?? []).Where(x => x.Class is not null).Select(x => (x, towers.ElementAtOrDefault(t)?.Items![TowerRecords.TowerName].Text))))
            {
                var words = new List<string> { "GRIDSYSTEM", Q(tower is null || towers.Count < 2 ? g.Field("Name")!.Text : g.Field("Name")!.Text[(tower.Length + 1)..]) };
                if (tower is not null) words.AddRange(["TOWER", Q(tower)]);
                words.AddRange(["TYPE", Q(I(g, 3) == 2 ? "CYLINDRICAL" : "CARTESIAN")]);
                // The origin and rotation: field 10's first two doubles and its last (degrees), written only when not 0 (E4 of
                // 2026-12-14: G1 and G2 at 10000,5000 turned 30; G3 none).
                var place = g.Items![10].Bytes;
                if (place.Length == 48)
                {
                    var (ux, uy, rz) = (BitConverter.ToDouble(place, 0), BitConverter.ToDouble(place, 8), BitConverter.ToDouble(place, 40));
                    if (ux != 0 || uy != 0 || rz != 0) words.AddRange(["UX", N(ux), "UY", N(uy), "RZ", N(rz)]);
                }
                words.AddRange(["BUBBLESIZE", N(g.Field("Bubble")!.Double)]);
                // The last nine bytes: a flag (all stories), then the top and bottom stories as 1-based places, top first.
                var tail = Bytes(g.Items![^3], g.Items[^2], g.Items[^1]);
                int top = BitConverter.ToInt32(tail, 1), bottom = BitConverter.ToInt32(tail, 5);
                if (tail[0] == 0 && top > 0 && top <= storyNames.Count && bottom > 0 && bottom <= storyNames.Count)
                    words.AddRange(["TOPSTORY", Q(storyNames[top - 1]), "BOTTOMSTORY", Q(storyNames[bottom - 1])]);
                Line([.. words]);
                // A cylindrical system's R lines are where X lines are, its T lines (degrees) where Y lines are (E7's G4).
                var cylindrical = I(g, 3) == 2;
                foreach (var (dir, list) in new[] { (cylindrical ? "R" : "X", 7), (cylindrical ? "T" : "Y", 8) })
                    foreach (var guide in List(g, list).Where(x => x.Class is not null))
                    {
                        // The coordinate is the second double of the guide's raw bytes; the bubble's bytes are a flag, its size, then its end (byte 9: 1 start, 2 end; learnt from 00-base, X grids at the end, Y at the start) and whether it shows (byte 13) (learnt from the program's
                        // default model only: none of the three files compared has grid lines).
                        var raw = guide.Items![2].Bytes;
                        var bubble = guide.Items[4].Bytes;
                        Line("GRID", Q(g.Field("Name")!.Text), "LABEL", Q(guide.Field("Name")!.Text), "DIR", Q(dir), "COORD", N(BitConverter.ToDouble(raw, 8)),
                            "VISIBLE", Q(bubble[13] != 0 ? "Yes" : "No"), "BUBBLELOC", Q(bubble[9] == 2 ? "End" : "Start"));
                    }
                // General grid lines (E7's GG1 in G2): from X1, Y1 to X2, Y2, the guide block's doubles 2 to 5.
                foreach (var guide in (g.Field("GeneralGuides")?.Items ?? []).Where(x => x.Class is not null))
                {
                    var raw = guide.Items![2].Bytes;
                    var bubble = guide.Items[4].Bytes;
                    Line("GENGRID", Q(g.Field("Name")!.Text), "LABEL", Q(guide.Field("Name")!.Text), "X1", N(BitConverter.ToDouble(raw, 16)), "Y1", N(BitConverter.ToDouble(raw, 24)),
                        "X2", N(BitConverter.ToDouble(raw, 32)), "Y2", N(BitConverter.ToDouble(raw, 40)), "VISIBLE", Q(bubble[13] != 0 ? "Yes" : "No"), "BUBBLELOC", Q(bubble[9] == 2 ? "End" : "Start"));
                }
                // Reference planes and points of the system (E4 of 2026-12-14: G1's CPM-PL at Z 5000 and point 1000,2000).
                foreach (var r in (g.Field("ReferencePlanes")?.Items ?? []).Where(r => r.Class == "ReferencePlane"))
                {
                    var w = new List<string> { "REFERENCEPLANE", Q(g.Field("Name")!.Text), "Z", N(r.Field("Elevation")!.Double), "VISIBLE", Q(r.Field("Visible")!.Number != 0 ? "Yes" : "No") };
                    if (r.Field("Label")!.Text is { Length: > 0 } label) w.AddRange(["LABEL", Q(label)]);
                    Line([.. w]);
                }
                foreach (var r in (g.Field("ReferencePoints")?.Items ?? []).Where(r => r.Class == "ReferencePoint"))
                    Line("REFERENCEPOINT", Q(g.Field("Name")!.Text), "X", N(r.Field("X")!.Double), "Y", N(r.Field("Y")!.Double), "VISIBLE", Q(r.Field("Visible")!.Number != 0 ? "Yes" : "No"));
            }
        }

        void Diaphragms()
        {
            Heading("DIAPHRAGM NAMES");
            foreach (var d in Records(s1, 32))
                Line("DIAPHRAGM", Q(d.Field("Name")!.Text), "", "TYPE", d.Field("SemiRigid")!.Number != 0 ? "SEMIRIGID" : "RIGID");
        }

        // ---- section 2: materials, rebar, sections, shells, links, springs ----

        static readonly string[] MaterialTypes = ["", "Steel", "Concrete", "Other", "Aluminum", "ColdFormed", "Rebar", "Tendon", "Masonry"];
        static readonly string[] SymTypes = ["Isotropic", "Orthotropic", "Anisotropic", "Uniaxial"];
        static readonly string[] HysTypes = ["Elastic", "Kinematic", "Takeda", "Pivot", "Concrete", "BRB Hardening", "Degrading", "Isotropic"];

        void Materials()
        {
            Heading("MATERIAL PROPERTIES");
            foreach (var m in Records(s2, 0))
            {
                var name = Q(m.Field("Name")!.Text);
                var type = (int)m.Field("Type")!.Number;
                var grade = Text(m.Field("Grade"));
                Line(["MATERIAL", name, "", "TYPE", Q(Word(MaterialTypes, type)), "", .. grade is null ? Array.Empty<string>() : ["GRADE", Q(grade), ""], "WEIGHTPERVOLUME", N(m.Field("WeightPerVolume")!.Double)]);
                var t = List(m, 13).First();
                var sym = (int)m.Field("SymType")!.Number;
                var e = List(t, 1)[0].Double; var u = List(t, 3)[0].Double; var a = List(t, 4)[0].Double;
                if (sym == 3) Line("MATERIAL", name, "", "SYMTYPE", Q(SymTypes[sym]), "E", N(e), "A", N(a));
                else Line("MATERIAL", name, "", "SYMTYPE", Q(Word(SymTypes, sym)), "E", N(e), "U", N(u), "A", N(a));
                switch (type)
                {
                    case 1: Steel(name, m.Field("Steel")!, m); break;
                    case 2: Concrete(name, m.Field("Concrete")!, m); break;
                    case 3: Other(name, m); break;
                    case 6: Rebar(name, m.Field("Rebar")!, m); break;
                    case 7: Tendon(name, m.Field("Tendon")!, m); break;
                }
            }
        }

        void Steel(string name, Value s, Value m)
        {
            Line("MATERIAL", name, "FY", N(D(s, 0)), "FU", N(D(s, 1)), "FYE", N(D(s, 2)), "FUE", N(D(s, 3)));
            // A steel's modal damping ratio, read as a concrete's is (series 3, 149b: the same damping record on every
            // material): the Damping Parameters row the save writes (every-button test, Ahmed 2026-12-06).
            if (m.Field("Damping") is { Items: not null } damping && damping.Items[0].Double != 0) Line("MATERIAL", name, "MODALRATIO", N(damping.Items[0].Double));
            // A user curve has no strains or final slope on that line: its points follow as STRAIN STRESS POINTID lines,
            // as for concrete (A992Fy50 in capture b13-sscurves, 2026-12-04).
            var user = I(s, 4) != 1;
            Line(["MATERIAL", name, "HYSTYPE", Q(Word(HysTypes, I(s, 5))), "SSTYPE", Q(user ? "User" : "Simple"),
                .. user ? Array.Empty<string>() : ["STRAINATHARDENING", N(D(s, 7)), "STRAINATMAXSTRESS", N(D(s, 8)), "STRAINATRUPTURE", N(D(s, 9)), "FINALSLOPE", N(D(s, 10))],
                .. Acceptance(s.Field("Acceptance")!)]);
            if (user) CurvePoints(name, m.Field("SSCurve2"));
        }

        void Rebar(string name, Value s, Value m)
        {
            Line("MATERIAL", name, "FY", N(D(s, 0)), "FU", N(D(s, 1)), "FYE", N(D(s, 2)), "FUE", N(D(s, 3)));
            ModalRatio(name, m);
            // A user curve as a steel's and a concrete's: no strains on the line, its points after it (not proven on a rebar, 2026-12-23).
            var user = I(s, 4) is not (1 or 2);
            Line(["MATERIAL", name, "HYSTYPE", Q(Word(HysTypes, I(s, 5))), "SSTYPE", Q(I(s, 4) switch { 1 => "Simple", 2 => "Park", _ => "User" }),
                .. user ? Array.Empty<string>() : ["STRAINATHARDENING", N(D(s, 8)), "STRAINATULTIMATE", N(D(s, 9)), "FINALSLOPE", N(D(s, 10))], .. Acceptance(s.Field("Acceptance")!)]);
            if (user) CurvePoints(name, m.Field("SSCurve2"));
        }

        // A rebar's and a tendon's modal damping ratio, on the word a steel's and a concrete's have (series 3, 149b: the same
        // damping record on every material); without it a ratio given to one was written and not read back (2026-12-23).
        void ModalRatio(string name, Value m)
        {
            if (m.Field("Damping") is { Items: not null } damping && damping.Items[0].Double != 0) Line("MATERIAL", name, "MODALRATIO", N(damping.Items[0].Double));
        }

        void Tendon(string name, Value s, Value m)
        {
            Line("MATERIAL", name, "FY", N(D(s, 0)), "FU", N(D(s, 1)));
            ModalRatio(name, m);
            var user = I(s, 2) is not (1 or 2); // as a rebar's
            Line(["MATERIAL", name, "HYSTYPE", Q(Word(HysTypes, I(s, 3))), "SSTYPE", Q(I(s, 2) switch { 1 => "250ksi", 2 => "270ksi", _ => "User" }),
                .. user ? Array.Empty<string>() : ["FINALSLOPE", N(D(s, 5))], .. Acceptance(s.Field("Acceptance")!)]);
            if (user) CurvePoints(name, m.Field("SSCurve2"));
        }

        void Concrete(string name, Value c, Value m)
        {
            Line("MATERIAL", name, "", "FC", N(c.Field("Fc")!.Double));
            if (m.Field("Damping") is { Items: not null } damping && damping.Items[0].Double != 0) Line("MATERIAL", name, "MODALRATIO", N(damping.Items[0].Double));
            var timeDep = EdbEdits.TimeCodeText(c.Field("TimeDepType")!.Number);
            if (timeDep is not null) Line("MATERIAL", name, "TIMEDEPCONCCODE", Q(timeDep));
            var hys = c.Field("HysType")!.Number;
            // A user curve (type 0) has no strain at f'c, ultimate strain or final slope on that line: its points follow it
            // as STRAIN STRESS POINTID lines (CUSER in the tables-a capture, 2026-12-04).
            var user = c.Field("SSCurveType")!.Number is not (1 or 2);
            Line(["MATERIAL", name, "HYSTYPE", Q(Word(HysTypes, hys)), .. hys == 4 ? ["ENERGYDEGFACT", N(D(c.Field("Hysteresis")!, 7))] : Array.Empty<string>(), "SSTYPE", Q(c.Field("SSCurveType")!.Number switch { 1 => "Simple", 2 => "Mander", _ => "User" }),
                .. user ? Array.Empty<string>() : ["STRAINATFC", N(D(c, 6)), "STRAINATULTIMATE", N(D(c, 7)), "FINALSLOPE", N(D(c, 8))], .. Acceptance(c.Field("Acceptance")!)]);
            if (user) CurvePoints(name, m.Field("SSCurve2"));
        }

        /// <summary>A material's own stress-strain points, one line each. The point id is a letter from A, with a minus for
        /// the compression side (-E, A, E in tables-a).</summary>
        void CurvePoints(string name, Value? curve)
        {
            if (curve?.Items is null) return;
            var strain = curve.Field("Strain")!.Items ?? []; var stress = curve.Field("Stress")!.Items ?? []; var ids = curve.Items[3].Items ?? [];
            for (var i = 0; i < strain.Count && i < stress.Count; i++)
            {
                var id = i < ids.Count ? ids[i].Number : 0;
                var letter = id == 0 ? null : (id < 0 ? "-" : "") + (char)('A' + Math.Abs(id) - 1);
                Line(["MATERIAL", name, "STRAIN", N(strain[i].Double), "STRESS", N(stress[i].Double), .. letter is not null ? ["POINTID", Q(letter)] : Array.Empty<string>()]);
            }
        }

        void Other(string name, Value m)
        {
            var o = m.Field("Other")!;
            Line("MATERIAL", name, "DESIGNTYPE", Q("OTHER"));
            Line(["MATERIAL", name, "HYSTYPE", Q("Elastic"), .. Acceptance(o.Field("Acceptance")!), "IGNORETENSIONACCEPTANCE", Q(o.Field("Acceptance")!.Items![6].Number != 0 ? "Yes" : "No")]);
            CurvePoints(name, m.Field("SSCurve2"));
        }

        static string[] Acceptance(Value a) =>
            ["IOTENSION", N(D(a, 0)), "LSTENSION", N(D(a, 1)), "CPTENSION", N(D(a, 2)), "IOCOMPRESSION", N(-D(a, 3)), "LSCOMPRESSION", N(-D(a, 4)), "CPCOMPRESSION", N(-D(a, 5))];

        void Rebars()
        {
            Heading("REBAR DEFINITIONS");
            foreach (var r in Records(s2, 1))
                Line("REBARDEFINITION", Q(r.Field("Name")!.Text), "AREA", N(r.Field("Area")!.Double), "DIA", N(r.Field("Diameter")!.Double));
        }

        static readonly string[] FrameModifiers = ["AMOD", "A2MOD", "A3MOD", "JMOD", "I2MOD", "I3MOD", "MMOD", "WMOD"];

        string Material(long oneBased) => oneBased > 0 && oneBased <= materials.Count ? materials[(int)oneBased - 1] : "";

        /// <summary>Frame sections: a section from a property file is written by its name in the file, with the file's name
        /// when it is not the one of the section before; an auto select list by its kind; the others by their shape and
        /// sizes. Field 6 is the material (1-based); the shape's words take Steel or Concrete from its type.</summary>
        void FrameSections()
        {
            Heading("FRAME SECTIONS");
            var all = Records(s2, 2);
            string? file = null;
            foreach (var f in all)
            {
                var name = Q(f.Field("Name")!.Text);
                var shape = f.Field("Shape")!.Number;
                if (shape == 12)
                {
                    Line("FRAMESECTION", name, "SHAPE", Q("Auto Select"), "AUTOSELECTDESIGNTYPE", Q(MaterialType(Sized(f)) == 2 ? "Concrete" : "Steel"));
                    continue;
                }
                // A nonprismatic section has no material and keeps placeholder sizes: ETABS's .e2k says only its shape
                // (V02 and V02b of the big test, every-button test 2026-12-06); its segments follow under their own heading.
                if (shape == 14)
                {
                    Line("FRAMESECTION", name, "SHAPE", Q("Nonprismatic"));
                    continue;
                }
                var words = new List<string> { "FRAMESECTION", name, "MATERIAL", Q(Material(I(f, 6))) };
                string[] notional = f.Field("TimeDependent") is { Items: not null } td && td.Items[0].Number == 1 ? ["NOTIONALUSERVALUE", N(NotionalSize(td))] : [];
                if (SafeShapeWords(f) is { } safe) { Line([.. words, .. safe, .. notional]); continue; } // a tee's too (Model-A, 2026-12-23)
                // A concrete rectangle or circle an import named after itself is one of sizes to ETABS (OW39, 2026-12-31).
                if (Text(f.Field("FileSection")) is { } fromFile && !(shape is 8 or 9 && !SafeFile && fromFile == f.Field("Name")!.Text && Text(f.Field("LibraryFile")) is null)
                    && !(!SafeFile && ResizedFromFile(f, fromFile)))
                {
                    words.AddRange(["SHAPE", Q(fromFile)]);
                    var library = Path.GetFileNameWithoutExtension((Text(f.Field("LibraryFile")) ?? "").Replace('\\', '/'));
                    if (library.Length > 0 && library != file) words.AddRange(["FILE", Q(library)]);
                    file = library;
                }
                // A composite column's sizes are in its form's row (PutSafeShapes).
                else if (CompositeName(f) is { } composite) words.AddRange(["SHAPE", Q(composite)]);
                else if (MadeName(f) is { } made) words.AddRange(["SHAPE", Q(made), .. MadeWords(f)]);
                else if (SdLines(f) is not null || SdEmpty(f)) words.AddRange(["SHAPE", Q("SD Section")]);
                else
                {
                    words.AddRange(["SHAPE", Q(Tee(f) ? "Concrete Tee" : ShapeName(f, MaterialType(I(f, 6))))]);
                    words.AddRange(Tee(f) ? ["D", N(f.Field("T3")!.Double), "B", N(f.Field("T2")!.Double), "TF", N(D(f, 14)), "TW", N(D(f, 15))] : ShapeSizes(f, MaterialType(I(f, 6)) != 2));
                }
                words.AddRange(notional);
                Line([.. words]);
            }
            foreach (var f in all)
            {
                var mods = f.Field("Modifiers")!.Items!;
                var words = new List<string>();
                for (var i = 0; i < FrameModifiers.Length && i < mods.Count; i++)
                    if (mods[i].Double != 1) words.AddRange([FrameModifiers[i], N(mods[i].Double)]);
                if (words.Count > 0) Line(["FRAMESECTION", Q(f.Field("Name")!.Text), .. words]);
            }
            // Each segment as ETABS 23.2 writes it (V02, V02b): its section, start and end sections, VLENGTH for a variable
            // length (type 1) or FLENGTH for an absolute one (2), and the EI33 and EI22 variations (1 linear, 2 parabolic,
            // 3 cubic). The heading only when the file has segments, as ETABS's own export.
            var segments = Records(s2, 3);
            if (segments.Count > 0)
            {
                Heading("NONPRISMATIC SECTIONS");
                string[] variations = ["", "LINEAR", "PARABOLIC", "CUBIC"];
                string Variation(long v) => v >= 1 && v <= 3 ? variations[v] : "#" + v;
                foreach (var g in segments)
                    Line("NONPRISMATICSECTION", Q(Name(frameSections, g.Field("Section")!.Number)), "STARTSEC", Q(Name(frameSections, g.Field("Start")!.Number)),
                        "ENDSEC", Q(Name(frameSections, g.Field("End")!.Number)), g.Field("LengthType")!.Number == 2 ? "FLENGTH" : "VLENGTH", N(g.Field("Length")!.Double),
                        "VARI3", Q(Variation(g.Field("EI33")!.Number)), "VARI2", Q(Variation(g.Field("EI22")!.Number)));
            }
            Heading("AUTO SELECT SECTION LISTS");
            foreach (var f in all.Where(f => f.Field("Shape")!.Number == 12))
            {
                var members = f.Field("AutoSelectList")!.Items?.Where(m => m.Number > 0).ToList() ?? []; // a size deleted from the model stays in its list as a 0
                for (var i = 0; i < members.Count; i += 8)
                    Line(["AUTOSECTION", Q(f.Field("Name")!.Text), .. members.Skip(i).Take(8).Select(m => Q(Name(frameSections, m.Number)))]);
            }
        }

        /// <summary>The type of a material by its 1-based place (1 steel, 2 concrete, ...), 0 when there is none.</summary>
        long MaterialType(long oneBased) => oneBased > 0 && oneBased <= materials.Count ? Records(s2, 0)[(int)oneBased - 1].Field("Type")!.Number : 0;

        /// <summary>SAFE's concrete tee (TEE1 and TEE2 of Ehab's last-values-1, SAFE 20.1, 2026-12-23), whose Beam Design form holds its design flange.</summary>
        bool Tee(Value f) => program.Trim() == "SAFE" && f.Field("Shape")!.Number == EdbSafeValues.TeeShape && MaterialType(I(f, 6)) == 2;

        static string ShapeName(Value f, long materialType)
        {
            var steel = materialType != 2;
            return f.Field("Shape")!.Number switch
            {
                1 => steel ? "Steel I/Wide Flange" : "Concrete I",
                8 => steel ? "Steel Rectangular" : "Concrete Rectangular",
                9 => steel ? "Steel Circle" : "Concrete Circle",
                7 when steel => "Steel Pipe", // T02 of the big test (2026-12-06)
                2 when steel => "Steel Channel", 6 when steel => "Steel Tube", // EdbEdits.SteelProfiles.cs
                3 when steel => "Steel Tee", 5 when steel => "Steel Double Angle", 11 when steel => "Steel Double Channel", 51 when steel => "Steel Rod", // SHAPES, 2026-12-31: "Shape5" until then
                4 when steel => "Steel Angle", // V01 of the big test (2026-12-06): D B TF TW as its .e2k export
                62 when !steel => "Concrete Trapezoid", // I10, K04 (2026-12-05)
                var s => "Shape" + s,
            };
        }

        static IEnumerable<string> ShapeSizes(Value f, bool steel)
        {
            var t3 = f.Field("T3")!.Double; var t2 = f.Field("T2")!.Double;
            // The bottom flange is one place later in SAFE 20.1's format 14, which has the web twice (Ehab's sec-steel-i and
            // sec-trapezoid, 2026-12-22), and in ETABS 20.0 to 22.0's 14 to 17 (W14X500: 2.19, 0.5, 2.19, 17, 3.5; 2027-01-02).
            var bottom = EdbEdits.SectionAt(f, 17);
            return f.Field("Shape")!.Number switch
            {
                // I: depth, top width, top flange, web; the bottom flange (fields 17 and 18) only when it differs.
                1 when D(f, bottom) == t2 && D(f, bottom + 1) == D(f, 14) => ["D", N(t3), "B", N(t2), "TF", N(D(f, 14)), "TW", N(D(f, 15))],
                1 => ["D", N(t3), "B", N(t2), "TF", N(D(f, 14)), "TW", N(D(f, 15)), "BB", N(D(f, bottom)), "TFB", N(D(f, bottom + 1))],
                8 => ["D", N(t3), "B", N(t2)],
                9 => ["D", N(t3)],
                7 => ["D", N(t3), "T", N(D(f, 15))],
                51 when steel => ["D", N(t3)],
                5 or 11 when steel => ["D", N(t3), "B", N(t2), "TF", N(D(f, 14)), "TW", N(D(f, 15)), "DIS", N(D(f, EdbEdits.SectionAt(f, 19)))],
                2 or 3 or 4 or 6 when steel => ["D", N(t3), "B", N(t2), "TF", N(D(f, 14)), "TW", N(D(f, 15))],
                62 => ["D", N(t3), "B", N(t2), "BB", N(D(f, bottom))],
                _ => ["D", N(t3), "B", N(t2)],
            };
        }

        /// <summary>A catalogue section whose sizes were changed keeps the catalogue's name and no path of its file: ETABS writes it with its sizes, as a user's
        /// (a 24 in tube that says HSS12X6X5/8, older-values, 2027-01-02). Written by the catalogue's name it came back as the catalogue's size.</summary>
        bool ResizedFromFile(Value f, string fromFile) => fromFile != f.Field("Name")!.Text && Text(f.Field("LibraryFile")) is null && Text(f.Field("Library")) is not null
            && f.Field("T3")!.Double > 0 && MaterialType(I(f, 6)) != 2;

        /// <summary>A section's notional size as the user's: the fourth value, 100 mm until changed; the second is the automatic one, 1 on an imported section (OW01, OW02 and OW39 in inches and feet, 2026-12-31).</summary>
        static double NotionalSize(Value time) => time.Items!.Count > 3 && time.Items[3].Kind == Kind.Double ? time.Items[3].Double : time.Items[1].Double;

        /// <summary>The material an auto select list goes by: its first size's, as an imported list's own can be another (A-TrWebHSSr of OW39, 2026-12-31).</summary>
        long Sized(Value list)
        {
            if (SafeFile) return I(list, 6);
            // Its sizes stand before the joists' capacities; a list whose sizes are not in the model names none, and ETABS says Steel.
            var sizes = list.Field("AutoSelectList") is { Items.Count: > 0 } named ? named : list.Items!.TakeWhile(v => v.Name != "JoistCapacities").LastOrDefault(v => v.Kind == Kind.List);
            if (sizes?.Items is not [{ } first, ..]) return I(list, 6);
            return first.Number > 0 ? Records(s2, 2).ElementAtOrDefault((int)first.Number - 1) is { } size ? I(size, 6) : I(list, 6) : 0;
        }

        void ConcreteSections()
        {
            Heading("CONCRETE SECTIONS");
            foreach (var f in Records(s2, 2))
            {
                var c = f.Field("Concrete");
                if (c?.Items is null || f.Field("Shape")!.Number is not (8 or 9) && !SafeTee(f) && !SafeEll(f)) continue;
                Line([.. BarWords(f, c)]);
            }
        }

        /// <summary>A concrete section's CONCRETESECTION words.</summary>
        List<string> BarWords(Value f, Value c)
        {
            var name = Q(f.Field("Name")!.Text);
            var words = new List<string> { "CONCRETESECTION", name, "LONGBARMATERIAL", Q(Material(I(c, 1))), "CONFINEBARMATERIAL", Q(Material(I(c, 2))) };
            if (I(c, 3) == 1)
            {
                var circle = f.Field("Shape")!.Number is 9 or 30 or 42;
                words.AddRange(["TYPE", Q("Column"), "PATTERN", Q(circle || I(c, 10) == 2 && f.Field("Shape")!.Number == 8 ? $"C-{I(c, 13)}" : $"R-{I(c, 15)}-{I(c, 14)}"), "TRANSREINF", Q(I(c, 11) == 2 ? "SPIRAL" : "TIES"),
                    "DESIGNCHECK", Q(I(c, 16) == 1 ? "DESIGN" : "CHECK"), "COVER", N(D(c, 12)), "LONGBARAREA", N(D(c, 20)), "CONFINEBARAREA", N(D(c, 22)), "CONFINEBARSPACING", N(D(c, 23))]);
                if (!circle) words.AddRange(["NUMCONFINEBARS3", I(c, 25).ToString(CultureInfo.InvariantCulture), "NUMCONFINEBARS2", I(c, 24).ToString(CultureInfo.InvariantCulture)]);
            }
            else
                words.AddRange(["TYPE", Q("Beam"), "COVERTOP", N(D(c, 4)), "COVERBOTTOM", N(D(c, 5)), "ATI", N(D(c, 6)), "ABI", N(D(c, 7)), "ATJ", N(D(c, 8)), "ABJ", N(D(c, 9))]);
            return words;
        }

        /// <summary>Define General Pier Sections: each one's name and base material (Model-A's CORE1 and OW03's PSEC1, whose .e2k ETABS wrote beside it).
        /// Its drawn shape is in SectionDesignerSections (2026-12-31). Left out until 2026-12-30.</summary>
        void PierSections()
        {
            if (SafeFile || s2.Field("PierSections")?.Items is not { Count: > 0 } all) return;
            Heading(DesignChoices.PierSections);
            foreach (var p in all) Line("PIERSECTION", Q(p.Field("Name")!.Text), "BASEMATERIAL", Q(Material(p.Items![3].Number)));
        }

        void Tendons()
        {
            Heading("TENDON SECTIONS");
            foreach (var t in Records(s2, 7))
                if (t.Field("Notes")?.Text is { Length: > 0 } notes)
                    Line("TENDONSECTION", Q(t.Field("Name")!.Text), "MATERIAL", Q(TendonMaterial(t)), "STRANDAREA", N(t.Field("Area")!.Double), "NOTES", Q(notes));
                else
                    Line("TENDONSECTION", Q(t.Field("Name")!.Text), "MATERIAL", Q(TendonMaterial(t)), "STRANDAREA", N(t.Field("Area")!.Double));
        }

        /// <summary>A tendon section's material; ETABS's own text says " " for one with none (its New Model in metric units, 2026-11-25).</summary>
        string TendonMaterial(Value t) => Material(t.Field("Material")!.Number) is { Length: > 0 } name ? name : " ";

        /// <summary>Section designer sections whose shapes are read (<see cref="SdLines"/>), as ETABS 23.2's .e2k has them.</summary>
        void SectionDesignerSections()
        {
            var lines = Records(s2, 2).Select(f => (Name: f.Field("Name")!.Text, Lines: SdLines(f)))
                .Concat((s2.Field("PierSections")?.Items ?? []).Select(p => (Name: p.Field("Name")!.Text, Lines: PierSdLines(p)))).Where(x => x.Lines is not null).ToList();
            if (lines.Count == 0) return;
            Heading(SectionDesigner.Heading);
            foreach (var (name, sd) in lines)
                foreach (var l in sd!) Line(["SDSECTION", Q(name), .. l]);
        }

        /// <summary>
        /// The SDSECTION lines of a general pier section, as ETABS 23.2 wrote them: TYPE "PIER" NUMSHAPES n, then its shapes (CW2-pier-section-
        /// overwrites, 2026-12-31, and OW03's PSEC1).
        /// </summary>
        List<List<string>>? PierSdLines(Value p)
        {
            if (EdbEdits.PierDrawing(p, List(s2, 4)) is not (>= 1 and var at) || List(s2, 4)[at - 1] is not { Class: "S_SDSection", Format: 5 } sd) return null;
            var shapes = sd.Field("Shapes")!.Items ?? [];
            if (shapes.Count == 0) return null;
            var o = new List<List<string>> { new() { "TYPE", Q("PIER"), "NUMSHAPES", shapes.Count.ToString(CultureInfo.InvariantCulture) } };
            for (var i = 0; i < shapes.Count; i++)
            {
                if (shapes[i] is not { Class: "S_SDSectionObject", Format: 2 } || SdOtherLines(shapes[i], i + 1) is not { } lines) return null;
                o.AddRange(lines);
            }
            return o;
        }

        // S_SDSection@5 and S_SDSectionObject@2 fields (V03, V03b of the big test, 2026-12-06).
        const int SdFrame = 1, SdDesign = 3, SdAngle = 6, SdSteel = 1, SdConcrete = 2, SdOther = 7, SdCompositeColumn = 13;

        /// <summary>
        /// The SDSECTION lines of a concrete section designer section of solid rectangles, as ETABS 23.2's .e2k wrote FSec1
        /// (E1 of tonight's captures, 2026-12-14: Copy to SD Section of ConcBm): TYPE "FRAME" DESIGNTYPE "CONCRETE"
        /// DESIGNCHECK (the frame record's concrete field 16, as its CONCRETESECTION line) NUMSHAPES n ANGLE a, then each
        /// rectangle: its material (the shape's second material list, which holds the concrete), D (the solid's width
        /// field) and B (its depth field) and place. The others by SdOtherLines. Null for a section with a shape no save showed.
        /// </summary>
        List<List<string>>? SdConcreteLines(Value f, Value sd, List<Value> shapes)
        {
            if (f.Field("Concrete") is not { Items: not null } c) return null;
            var o = new List<List<string>> { new() { "TYPE", Q("FRAME"), "DESIGNTYPE", Q("CONCRETE"), "DESIGNCHECK", Q(I(c, 16) == 1 ? "DESIGN" : "CHECK"),
                "NUMSHAPES", shapes.Count.ToString(CultureInfo.InvariantCulture), "ANGLE", N(D(sd, SdAngle)) } };
            for (var i = 0; i < shapes.Count; i++)
            {
                if (shapes[i] is not { Class: "S_SDSectionObject", Format: 2 } || SdOtherLines(shapes[i], i + 1) is not { } shape) return null;
                o.AddRange(shape);
            }
            return o;
        }

        /// <summary>The lines of one shape, in the words ETABS 23.2's .e2k gives them (V03 and V03b; E9 of 2026-12-14; SDALL of
        /// 2026-12-23, one section for each shape; cpm-forms-scratch-sd2.e2k), or null for one no save showed.</summary>
        List<List<string>>? SdOtherLines(Value shape, int number)
        {
            var kind = (SdShapes.Kind)shape.Field("ShapeType")!.Number;
            var n = number.ToString(CultureInfo.InvariantCulture);
            var sizes = Records(s2, 1);
            string? Of(string list) => (shape.Field(list)!.Items ?? []) is [{ Class: "S_SDMaterialModel" } mm] && Material(I(mm, 0)) is { Length: > 0 } mat ? Q(mat) : null;
            string? Size(Value? bar) => bar?.Items is { Count: > 1 } b && b[1].Number is >= 1 and var at && at <= sizes.Count ? sizes[(int)at - 1].Field("Name")?.Text : null;
            var words = new List<string> { "SHAPE", n };
            List<string> place = ["XC", N(shape.Field("X")!.Double), "YC", N(shape.Field("Y")!.Double)];
            // The turn is a double over two whole numbers (S02 of SDALL).
            var turn = BitConverter.Int64BitsToDouble((shape.Items![12].Number << 32) | (shape.Items[11].Number & 0xFFFFFFFFL));
            if (turn != 0) place.AddRange(["ROT", N(turn)]);
            if (kind is SdShapes.Kind.RefPoint or SdShapes.Kind.RefLine or SdShapes.Kind.RefCircle)
            {
                if (shape.Field("Ref") is not { Class: "S_SDRefObject" } r) return null;
                words.Add("SHAPETYPE");
                if (kind == SdShapes.Kind.RefPoint) words.AddRange([Q("REF POINT"), .. place]);
                else if (kind == SdShapes.Kind.RefCircle) words.AddRange([Q("REF CIRCLE"), "D", N(D(r, 0)), .. place]);
                else if (r.Field("X")!.Items is [{ } x1, { } x2] && r.Field("Y")!.Items is [{ } y1, { } y2]) words.AddRange([Q("REF LINE"), "X1", N(x1.Double), "Y1", N(y1.Double), "X2", N(x2.Double), "Y2", N(y2.Double)]);
                else return null;
                return [words];
            }
            var concrete = kind is SdShapes.Kind.Rectangle or SdShapes.Kind.Circle or SdShapes.Kind.Sector or SdShapes.Kind.Polygon or SdShapes.Kind.Wall or SdShapes.Kind.Tee or SdShapes.Kind.Ell or SdShapes.Kind.Box or SdShapes.Kind.ConcretePipe or SdShapes.Kind.Cross;
            // A pier section started from a wall pier has its bars' material alone, and ETABS's text names it as the shape's (CW2, 2026-12-31).
            var barsAlone = concrete && Of("RebarMaterial") is null;
            if (Of(concrete && !barsAlone ? "RebarMaterial" : "Material") is not { } material) return null;
            words.AddRange(["MATERIAL", material]);
            if (concrete)
            {
                if (shape.Field("Solid") is not { Class: "S_SDSolidObject" } solid) return null;
                double S(int k) => D(solid, k);
                string[]? name = kind switch
                {
                    SdShapes.Kind.Rectangle => ["CONCRETE RECTANGULAR", "D", N(S(0)), "B", N(S(1))],
                    SdShapes.Kind.Circle => ["CONCRETE CIRCLE", "D", N(S(0))],
                    SdShapes.Kind.Tee or SdShapes.Kind.Ell or SdShapes.Kind.Box => [kind == SdShapes.Kind.Tee ? "CONC TEE" : kind == SdShapes.Kind.Ell ? "CONC L" : "CONC BOX", "D", N(S(0)), "B", N(S(1)), "TF", N(S(2)), "TW", N(S(3))],
                    SdShapes.Kind.Cross => ["CONC CROSS", "D", N(S(0)), "B", N(S(1)), "TW", N(S(3)), "TF", N(S(2))],
                    SdShapes.Kind.ConcretePipe when S(2) == S(3) => ["CONC PIPE", "D", N(S(0)), "T", N(S(2))],
                    SdShapes.Kind.Wall => ["WALL STRAIGHT", "B", N(S(0)), "T", N(S(1))],
                    SdShapes.Kind.Sector when shape.Field("PieArc") is { Class: "S_SDPiePieArcObject" } pie => ["SECTOR", "R", N(D(pie, 0) / 2), "SA", N(D(pie, 1)), "ROTN", N(D(pie, 2))],
                    SdShapes.Kind.Polygon when solid.Field("X")!.Items is { Count: > 0 } corners => ["POLYGON", "NUMCORNERPTS", corners.Count.ToString(CultureInfo.InvariantCulture)],
                    _ => null,
                };
                if (name is null) return null;
                List<string> type = ["SHAPETYPE", Q(name[0]), .. name.Skip(1)];
                var barred = new[] { "PointRebars1", "PointRebars2" }.Any(k => (solid.Field(k)!.Items ?? []).Any(b => b.Items is { Count: > 1 } bar && bar[1].Number > 0));
                if (kind == SdShapes.Kind.Polygon)
                {
                    if (turn != 0 || solid.Field("Y")!.Items is not { } ys || solid.Field("X")!.Items is not { } xs || ys.Count != xs.Count) return null;
                    List<List<string>> points = [.. xs.Select((x, k) => new List<string> { "SHAPE", n, "POLYCORNER", (k + 1).ToString(CultureInfo.InvariantCulture), "X", N(x.Double), "Y", N(ys[k].Double) })];
                    if (!barred) return [[.. words, .. type], .. points];
                    // No tie bar picked: ETABS writes its area, 0 (both pier sections seen).
                    var polygonTie = Size(solid.Items![26]);
                    return Of("Material") is { } polygonBars && (polygonTie is not null || solid.Items![26].Items is { Count: > 2 } none && none[1].Number == 0)
                        && SdSides(n, solid.Items[19].Items, solid.Items[18].Items, solid.Items[20].Items, solid.Items[21].Items, solid.Items[22].Items, solid.Items[17].Items, false) is { } around
                        ? [[.. words, .. barsAlone ? (string[])[] : ["REBARMATERIAL", polygonBars], .. type], .. points, .. around, polygonTie is null ? ["SHAPE", n, "TIEBARAREA", "0"] : ["SHAPE", n, "TIEBARSIZE", Q(polygonTie)]] : null;
                }
                // Reinforced with no bars along its sides: ETABS keeps the material and the ties alone (SDBAR).
                if (!barred && kind is SdShapes.Kind.Tee or SdShapes.Kind.Ell or SdShapes.Kind.Box or SdShapes.Kind.Cross or SdShapes.Kind.Sector && shape.Items![15].Number == 0
                    && Of("Material") is { } alone && Size(solid.Items![26]) is { } only)
                    return [[.. words, "REBARMATERIAL", alone, .. type, .. place], ["SHAPE", n, "TIEBARSIZE", Q(only)]];
                if (!barred) return [[.. words, .. type, .. place]];
                // Bars of its own: a rectangle's sides and corners, or a circle's ring (S04, S05, S07 of SDALL).
                if (Of("Material") is not { } steelBars || Size(solid.Items![26]) is not { } tie || solid.Items[17].Items is not { } covers || solid.Items[19].Items is not { } sides) return null;
                var own = new List<List<string>> { new([.. words, "REBARMATERIAL", steelBars, .. type, .. place]) };
                if (kind == SdShapes.Kind.Circle && covers.Count == 1 && sides.Count == 1 && Size(sides[0]) is { } ring)
                    own.Add(["SHAPE", n, "EDGE", "1", "EDGEBARSIZE", Q(ring), "EDGEBARCOVER", N(covers[0].Double), "NBARS", solid.Items[23].Number.ToString(CultureInfo.InvariantCulture), "STARTANGLE", "0"]);
                else if (kind == SdShapes.Kind.Rectangle && SdSides(n, sides, solid.Items[18].Items, solid.Items[20].Items, solid.Items[21].Items, solid.Items[22].Items, covers) is { } four) own.AddRange(four);
                else if (kind == SdShapes.Kind.Wall && SdSides(n, sides, null, solid.Items[20].Items, solid.Items[21].Items, solid.Items[22].Items, covers, false) is { } around) own.AddRange(around);
                else if (kind == SdShapes.Kind.ConcretePipe && covers.Count == 2 && sides.Count == 2 && Size(sides[0]) is { } outside && Size(sides[1]) is { } inside)
                    own.AddRange(new[] { outside, inside }.Select((b, k) => new List<string> { "SHAPE", n, "EDGE", k == 0 ? "1" : "2", "EDGEBARSIZE", Q(b), "EDGEBARCOVER", N(covers[k].Double), "NBARS", solid.Items[23].Number.ToString(CultureInfo.InvariantCulture), "STARTANGLE", "0" }));
                else return null;
                own.Add(["SHAPE", n, "TIEBARSIZE", Q(tie)]);
                return own;
            }
            words.Add("SHAPETYPE");
            if (kind is SdShapes.Kind.Bar or SdShapes.Kind.BarLine or SdShapes.Kind.BarRectangle or SdShapes.Kind.BarCircle or SdShapes.Kind.BarArc)
            {
                if (shape.Field("RebarObject") is not { Class: "S_SDRebarObject", Items: { Count: > 11 } r }) return null;
                string? first = Size((r[kind == SdShapes.Kind.Bar ? 6 : 7].Items ?? []).FirstOrDefault()), ends = r[5].Number == 1 ? "NO" : "YES";
                if (first is null) return null;
                switch (kind)
                {
                    case SdShapes.Kind.Bar: return [[.. words, Q("REBAR"), "BARSIZE", Q(first), .. place]];
                    case SdShapes.Kind.BarLine when r[3].Items is [{ } x1, { } x2] && r[4].Items is [{ } y1, { } y2] && r[8].Items is [{ } every]:
                        return [[.. words, Q("LINE REBAR"), "BARSIZE", Q(first), "SPACING", N(every.Double), "ENDBAR", Q(ends), "X1", N(x1.Double), "Y1", N(y1.Double), "X2", N(x2.Double), "Y2", N(y2.Double)]];
                    case SdShapes.Kind.BarArc when r[8].Items is [{ } every] && shape.Field("PieArc") is { Class: "S_SDPiePieArcObject" } arc:
                        return [[.. words, Q("CIRCULAR ARC REBAR"), "R", N(D(arc, 0) / 2), "SA", N(D(arc, 1)), "ROTN", N(D(arc, 2)), "BARSIZE", Q(first), "SPACING", N(every.Double), "ENDBAR", Q(ends), .. place]];
                    case SdShapes.Kind.BarCircle when Size(r[^1]) is { } ties:
                        return [[.. words, Q("CIRCULAR REBAR"), "D", N(r[0].Double), .. place], ["SHAPE", n, "EDGE", "1", "EDGEBARSIZE", Q(first), "NBARS", r[11].Number.ToString(CultureInfo.InvariantCulture), "STARTANGLE", "0"], ["SHAPE", n, "TIEBARSIZE", Q(ties)]];
                    case SdShapes.Kind.BarRectangle when Size(r[^1]) is { } ties && SdSides(n, r[7].Items, r[6].Items, r[8].Items, r[9].Items, r[10].Items, null) is { } four:
                        return [[.. words, Q("RECT REBAR"), "D", N(r[0].Double), "B", N(r[1].Double), .. place], .. four, ["SHAPE", n, "TIEBARSIZE", Q(ties)]];
                    default: return null;
                }
            }
            if (shape.Field("StructSteel") is not { Class: "S_SDStructSteelObject" } steel) return null;
            double Z(int k) => D(steel, k);
            string[]? sized = kind switch
            {
                // Depth, width, flange, web; an I's and a tube's bottom flange (4, 5) as its top, as V03b's and SDALL's were.
                SdShapes.Kind.Angle => ["STEEL ANGLE", "D", N(Z(0)), "B", N(Z(1)), "TF", N(Z(2)), "TW", N(Z(3))],
                SdShapes.Kind.Channel => ["STEEL CHANNEL", "D", N(Z(0)), "B", N(Z(1)), "TF", N(Z(2)), "TW", N(Z(3))],
                SdShapes.Kind.SteelTee => ["STEEL TEE", "D", N(Z(0)), "B", N(Z(1)), "TF", N(Z(2)), "TW", N(Z(3))],
                SdShapes.Kind.SteelI or SdShapes.Kind.Tube when Z(4) == Z(1) && Z(5) == Z(2) => [kind == SdShapes.Kind.Tube ? "STEEL TUBE" : "STEEL I/WIDE FLANGE", "D", N(Z(0)), "B", N(Z(1)), "TF", N(Z(2)), "TW", N(Z(3))],
                // A pipe: the diameter twice (0, 1) and the wall twice (2, 3) on a copied one (V03b), once each on a drawn one (S21).
                SdShapes.Kind.Pipe when Z(1) == Z(0) && Z(3) == Z(2) || Z(1) == 0 && Z(2) == 0 => ["STEEL PIPE", "D", N(Z(0)), "T", N(Z(3))],
                SdShapes.Kind.Plate when Z(0) == Z(2) => ["PLATE", "B", N(Z(1)), "T", N(Z(0))],
                SdShapes.Kind.Rod => ["STEEL ROD", "D", N(Z(0))],
                SdShapes.Kind.Arc when shape.Field("PieArc") is { Class: "S_SDPiePieArcObject" } arc => ["ARC", "R", N(Z(9)), "T", N(Z(8)), "SA", N(Z(10)), "ROTN", N(D(arc, 2))],
                _ => null,
            };
            return sized is null ? null : [[.. words, Q(sized[0]), .. sized.Skip(1), .. place]];

            // The sides, by number or by spacing, then the corners (none on a wall). A rectangle's record holds edges 4, 3, 2, 1 and
            // corners 1, 4, 3, 2 (SDBAR of 2026-12-23, each side and corner unlike).
            List<List<string>>? SdSides(string n, List<Value>? bars, List<Value>? corners, List<Value>? spacings, List<Value>? by, List<Value>? counts, List<Value>? covers, bool back = true)
            {
                if (bars is not { Count: > 2 and var m } || back && m != 4 || corners is not null && corners.Count != m || spacings?.Count != m || by?.Count != m || counts?.Count != m || covers is not null && covers.Count != m) return null;
                var o = new List<List<string>>();
                for (var k = 0; k < m; k++)
                {
                    var side = back ? 3 - k : k;
                    // A polygon's side with no bars: no size and the number 0 (SDP of F15, 2026-12-31).
                    if (!back && bars[side].Items is { Count: > 1 } empty && empty[1].Number == -1 && by[side].Number != 1 && counts[side].Number == 0)
                    {
                        o.Add(["SHAPE", n, "EDGE", (k + 1).ToString(CultureInfo.InvariantCulture), "EDGEBARNUMBER", "0", .. covers is null ? (string[])[] : ["EDGEBARCOVER", N(covers[side].Double)]]);
                        continue;
                    }
                    if (Size(bars[side]) is not { } size) return null;
                    List<string> line = ["SHAPE", n, "EDGE", (k + 1).ToString(CultureInfo.InvariantCulture), "EDGEBARSIZE", Q(size)];
                    line.AddRange(by[side].Number == 1 ? ["EDGEBARSPACING", N(spacings[side].Double)] : ["EDGEBARNUMBER", counts[side].Number.ToString(CultureInfo.InvariantCulture)]);
                    if (covers is not null) line.AddRange(["EDGEBARCOVER", N(covers[side].Double)]);
                    o.Add(line);
                }
                for (var k = 0; k < corners?.Count; k++)
                {
                    if (!back && corners[k].Items is { Count: > 1 } empty && empty[1].Number == 0) { o.Add(["SHAPE", n, "CORNER", (k + 1).ToString(CultureInfo.InvariantCulture), "CORNERBARAREA", "0"]); continue; }
                    if (Size(corners[back ? (4 - k) % 4 : k]) is not { } size) return null;
                    o.Add(["SHAPE", n, "CORNER", (k + 1).ToString(CultureInfo.InvariantCulture), "CORNERBARSIZE", Q(size)]);
                }
                return o;
            }
        }

        // A section designer section with nothing drawn in it yet (SDL of F15, 2026-12-31): no record of shapes, or an empty one.
        bool SdEmpty(Value f) => f.Field("Shape")!.Number == 13 && f.Items is { Count: > 57 } && !SafeFile && (I(f, 57) == 0
            || I(f, 57) is >= 1 and var at && at <= List(s2, 4).Count && List(s2, 4)[(int)at - 1] is { Class: "S_SDSection" } sd
            && sd.Field("Name")?.Text == f.Field("Name")!.Text && sd.Field("Shapes") is { } shapes && (shapes.Items?.Count ?? 0) == 0);

        /// <summary>
        /// The SDSECTION lines of a frame section of shape 13 (section designer) whose place in the section designer list
        /// (field 57) holds an entry of its own name, of steel shapes the big test's V03 and V03b showed (ETABS 23.2's Copy
        /// to SD Section on an angle, an I and a pipe): TYPE "FRAME" DESIGNTYPE "STEEL" NUMSHAPES n ANGLE a, then each shape
        /// with its material, type, sizes and place. Null for any other section, which keeps its shape number as before.
        /// </summary>
        List<List<string>>? SdLines(Value f)
        {
            if (f.Field("Shape")!.Number != 13 || I(f, 57) is var at && at < 1) return null;
            var list = List(s2, 4);
            if (at > list.Count || list[(int)at - 1] is not { Class: "S_SDSection", Format: 5 } sd || sd.Field("Name")!.Text != f.Field("Name")!.Text) return null;
            if (I(sd, SdFrame) != 1) return null;
            var shapes = sd.Field("Shapes")!.Items ?? [];
            if (shapes.Count == 0 || shapes.Count != sd.Field("NumShapes")!.Number) return null;
            if (I(sd, SdDesign) == SdConcrete) return SdConcreteLines(f, sd, shapes);
            var type = I(sd, SdDesign) switch { SdSteel => "STEEL", SdOther => "OTHER", SdCompositeColumn => "COMPOSITECOLUMN", _ => "" };
            if (type.Length == 0) return null;
            var o = new List<List<string>> { new() { "TYPE", Q("FRAME"), "DESIGNTYPE", Q(type), "NUMSHAPES", shapes.Count.ToString(CultureInfo.InvariantCulture), "ANGLE", N(D(sd, SdAngle)) } };
            for (var i = 0; i < shapes.Count; i++)
            {
                var shape = shapes[i];
                if (shape is not { Class: "S_SDSectionObject", Format: 2 } || SdOtherLines(shape, i + 1) is not { } lines) return null;
                o.AddRange(lines);
            }
            return o;
        }

        static readonly string[] ShellModifiers = ["F11MOD", "F22MOD", "F12MOD", "M11MOD", "M22MOD", "M12MOD", "V13MOD", "V23MOD", "MMOD", "WMOD"];
        static readonly string[] SlabTypes = ["Slab", "Drop", "Stiff", "Ribbed", "Waffle", "Mat", "Footing"];
        const int RibbedSlab = 3, WaffleSlab = 4;
        static readonly string[] ModelingTypes = ["", "ShellThin", "ShellThick", "Membrane", "Layered"];

        void Shells()
        {
            // A ribbed slab: its overall depth (SlabThickness), slab thickness, spacing, rib widths and the axis its ribs run along
            // (fields 27-33), in the words ETABS 23.2's own .e2k gives them (H11 of batch H, 2026-12-05: OVERALLDEPTH 200 SLABTHICKNESS 100
            // SLABRIBWIDTHTOP 125 SLABRIBWIDTHBOTTOM 125 SLABRIBSPACING 900 SLABRIBPARALLELTOAXIS 1). A waffle slab: its ribs both ways (fields
            // 28-32, FS21 of FINALSAVES, EdbEdits.Waffle.cs), in the Engine's words for them (PropertyDefs.SetShellType). The formats FS21
            // (10) and SAFE 20.1's own slab-waffle.FDB (8, Ehab 2026-12-22) show, with the same fields. Null for any other slab.
            List<string>? RibWords(Value s, long kind, Value deck)
            {
                var ribbed = kind == 1 && I(deck, 19) == RibbedSlab;
                if (!ribbed && !(kind == 1 && I(deck, 19) == WaffleSlab && s.Format is 8 or >= 10)) return null;
                List<string> ribs = ["SLABTYPE", Q(ribbed ? "Ribbed" : "Waffle"), "OVERALLDEPTH", N(s.Field("SlabThickness")!.Double), "SLABTHICKNESS", N(D(s, 28)), "SLABRIBWIDTHTOP", N(D(s, 31)), "SLABRIBWIDTHBOTTOM", N(D(s, 32))];
                ribs.AddRange(ribbed ? ["SLABRIBSPACING", N(D(s, 29)), "SLABRIBPARALLELTOAXIS", I(s, 33).ToString(CultureInfo.InvariantCulture)] : ["SLABRIBSPACING1", N(D(s, 29)), "SLABRIBSPACING2", N(D(s, 30))]);
                return ribs;
            }
            var all = Records(s2, 8);
            foreach (var (heading, kind) in new[] { ("SLAB PROPERTIES", 1L), ("DECK PROPERTIES", 2L), ("WALL PROPERTIES", 3L) })
            {
                Heading(heading);
                foreach (var s in all.Where(s => I(s, 4) == kind))
                {
                    var name = Q(s.Field("Name")!.Text);
                    var deck = s.Field("Deck")!;
                    var words = new List<string> { "SHELLPROP", name, "PROPTYPE", Q(kind switch { 1 => "Slab", 2 => "Deck", _ => "Wall" }) };
                    // A wall auto select list: its start and its walls, by 1-based place, in the words ETABS 23.2's own .e2k
                    // gives them (L13 of samples/defs-L, 2026-12-05: AUTOSELECTLIST "Yes" AUTOSELECTWALLSTARTPROP "Wall1", then
                    // AUTOSELECTWALLSECTION "Wall1" "CPM-W250"). Eight walls a line, as the frame lists' AUTOSECTION; a longer
                    // wall list is not captured yet.
                    if (kind == 3 && s.Field("AutoSelect")?.Number == 1)
                    {
                        string ShellName(long place) => place > 0 && place <= all.Count ? Q(all[(int)place - 1].Field("Name")!.Text) : Q("");
                        Line([.. words, "AUTOSELECTLIST", Q("Yes"), "AUTOSELECTWALLSTARTPROP", ShellName(s.Field("AutoSelectStart")!.Number)]);
                        var members = s.Field("AutoSelectList")!.Items ?? [];
                        for (var i = 0; i < members.Count; i += 8)
                            Line(["SHELLPROP", name, "AUTOSELECTWALLSECTION", .. members.Skip(i).Take(8).Select(m => ShellName(m.Number))]);
                        continue;
                    }
                    // Format 8 keeps it at 39 (ETABS 20.2's Default: 12 in; SAFE 20.1's own save of CPM-W8, 8 thick, Ehab 2026-12-06).
                    var wallThickness = s.Format >= 10 ? D(s, 41) : s.Format is 8 or 9 ? D(s, 39) : D(s, 40);
                    if (kind == 2)
                    {
                        // The deck's own record: its type in field 1 (1 filled, 2 unfilled, 3 solid slab: ETABS 23.2's saves
                        // FS07-FS09 of FINALSAVES, 2026-12-16), deck material, slab depth, sheet thickness, rib depth, rib widths
                        // and spacing, unit weight. Each type writes only its own values, in the order PropertyDefs.SetDeck
                        // writes them: an unfilled deck has no slab or studs, a solid slab no sheet.
                        var deckType = I(deck, 1);
                        bool slab = deckType != 2, sheet = deckType != 3;
                        words.AddRange(["DECKTYPE", Q(deckType switch { 2 => "Unfilled", 3 => "Solid Slab", _ => "Filled" })]);
                        if (slab) words.AddRange(["CONCMATERIAL", Q(Material(I(s, 3)))]);
                        if (sheet) words.AddRange(["DECKMATERIAL", Q(Material(I(deck, 5)))]);
                        if (slab) words.AddRange(["DECKSLABDEPTH", N(D(deck, 6))]);
                        if (sheet) words.AddRange(["DECKRIBDEPTH", N(D(deck, 8)), "DECKRIBWIDTHTOP", N(D(deck, 9)),
                            "DECKRIBWIDTHBOTTOM", N(D(deck, 10)), "DECKRIBSPACING", N(D(deck, 11)), "DECKSHEARTHICKNESS", N(D(deck, 7)), "DECKUNITWEIGHT", N(D(deck, 18))]);
                        if (slab) words.AddRange(["SHEARSTUDDIAM", N(deck.Field("StudDiameter")!.Double), "SHEARSTUDHEIGHT", N(deck.Field("StudHeight")!.Double), "SHEARSTUDFU", N(deck.Field("StudFu")!.Double)]);
                    }
                    else if (I(s, 6) == 6 && s.Field("Layers") is { } layerList)
                    {
                        // A layered slab or wall (defs-L L10-L12, ETABS 23.2): the property's line says only its material
                        // and modelling type, then one line per layer; each with its material's place, from 1.
                        words.AddRange(["MATERIAL", Q(Material(I(s, 3))), "MODELINGTYPE", Q("Layered")]);
                        if (RibWords(s, kind, deck) is { } ribWords)
                        {
                            ribWords.RemoveRange(ribWords.IndexOf("SLABTHICKNESS"), 2); // its layers are its thickness
                            words.AddRange(ribWords);
                        }
                        else if (kind == 1 && I(deck, 19) != 0) words.AddRange(["SLABTYPE", Q(Word(SlabTypes, I(deck, 19)))]); // ETABS's own .e2k leaves the type out (GP8); said here, as the record keeps it
                        if (s.Field("TimeDependent") is { Items: not null } own && own.Items[0].Number == 1) words.AddRange(["NOTIONALUSERVALUE", N(NotionalSize(own))]); // as below
                        Line([.. words]);
                        foreach (var l in layerList.Items ?? [])
                            Line(["SHELLPROP", name, .. EdbEdits.LayerWords(new EdbEdits.ShellLayer(l.Field("Name")!.Text, Material(l.Field("Material")!.Number),
                                l.Field("Distance")!.Double, l.Field("Thickness")!.Double, (int)l.Field("ModelType")!.Number, (int)l.Field("IntegrationPoints")!.Number,
                                l.Field("MaterialAngle")!.Double, (int)l.Field("Behavior")!.Number, (int)l.Field("S11")!.Number, (int)l.Field("S22")!.Number, (int)l.Field("S12")!.Number))]);
                        words.Clear();
                    }
                    else if (I(s, 6) == 7 && kind == 3 && s.Field("CompositeWall") is { Class: "CompositeWallData", Items.Count: 11 } composite)
                    {
                        // A composite wall (W01 of FINALSAVES2, EdbEdits.CompositeWall.cs): its line with the total thickness
                        // as WALLTHICKNESS, as ETABS's own .e2k gives it, then the Composite Shear Wall Data.
                        words.AddRange(["MATERIAL", Q(Material(I(s, 3))), "MODELINGTYPE", Q("Composite"), "WALLTHICKNESS", N(composite.Items![2].Double)]);
                        Line([.. words]);
                        Line(["SHELLPROP", name, .. EdbEdits.CompositeWallWords(composite, Material)]);
                        words.Clear();
                    }
                    else
                    {
                        words.AddRange(["MATERIAL", Q(Material(I(s, 3))), "MODELINGTYPE", Q(Word(ModelingTypes, I(s, 6)))]);
                        // Field 5 is one-way load distribution (00-base: only the membrane slab Plank1 has 1, and only it has
                        // the word). What a membrane slab with 0 writes is not seen yet, so nothing is written then. A slab made a shell keeps the
                        // 1 and ETABS says nothing of it (P00003, 2026-12-31).
                        if (kind == 1 && I(s, 5) == 1 && I(s, 6) == 3) words.AddRange(["ONEWAYLOADDIST", Q("Yes")]);
                        if (RibWords(s, kind, deck) is { } ribWords) words.AddRange(ribWords);
                        else if (kind == 1) words.AddRange(["SLABTYPE", Q(Word(SlabTypes, I(deck, 19))), "SLABTHICKNESS", N(s.Field("SlabThickness")!.Double)]);
                        else words.AddRange(["WALLTHICKNESS", N(wallThickness)]);
                        if (s.Field("TimeDependent") is { Items: not null } td && td.Items[0].Number == 1) words.AddRange(["NOTIONALUSERVALUE", N(NotionalSize(td))]);
                        // A wall's automatic rigid zone (C RZN and C RZY of GP8, 2026-12-23). SAFE's wall table has the field too, and its walls the same place.
                        if (kind == 3 && s.Field("TimeDependent") is { Items: { Count: 5 } zone } && zone[4].Number == 1) words.AddRange(["AUTORIGIDZONEAREA", Q("Yes")]);
                    }
                    if (words.Count > 0) Line([.. words]);
                    var mods = s.Field("Modifiers")!.Items!;
                    var m = new List<string>();
                    for (var i = 0; i < ShellModifiers.Length && i < mods.Count; i++)
                        if (mods[i].Double != 1) m.AddRange([ShellModifiers[i], N(mods[i].Double)]);
                    if (m.Count > 0) Line(["SHELLPROP", name, .. m]);
                }
            }
        }

        static readonly string[] Dofs = ["U1", "U2", "U3", "R1", "R2", "R3"];

        void Links()
        {
            Heading("LINK PROPERTIES");
            foreach (var l in Records(s2, 9))
            {
                var name = Q(l.Field("Name")!.Text);
                Line("LINKPROP", name, "TYPE", Q(I(l, 3) switch { 1 => "LINEAR", 2 => "DAMPER", 3 => "GAP", 4 => "HOOK", 5 => "PLASTIC (WEN)", 6 => "RUBBER ISOLATOR", 7 => "FRICTION ISOLATOR", 8 => "MULTILINEAR ELASTIC", 9 => "MULTILINEAR PLASTIC", var t => "TYPE" + t }));
                // Per degree of freedom: fixed (list 12), or active (list 17) with its stiffness on the diagonal of the
                // coupled 6 x 6 matrix (list 13, the upper triangle column by column: U1, U1U2, U2, U1U3, ...).
                var fixedDofs = List(l, 12); var active = List(l, 17); var k = List(l, 13);
                int[] diagonal = [0, 2, 5, 9, 14, 20];
                for (var i = 0; i < 6 && i < fixedDofs.Count; i++)
                {
                    if (fixedDofs[i].Number != 0) Line("LINKPROP", name, "DOF", Q(Dofs[i]), "FIXED", Q("Yes"));
                    else if (i < active.Count && active[i].Number != 0) Line("LINKPROP", name, "DOF", Q(Dofs[i]));
                }
                for (var i = 0; i < 6 && i < active.Count; i++)
                {
                    if (fixedDofs[i].Number != 0 || active[i].Number == 0) continue;
                    // Any other type keeps its effective stiffness and damping per direction in lists 9 and 10 and
                    // leaves the matrix 0 (batch H 2026-12-05: H04-H06, ETABS's .e2k KE 100000 for the rubber isolator).
                    if (I(l, 3) != 1)
                    {
                        if (List(l, 9) is { } ke && i < ke.Count) Line("LINKPROP", name, Dofs[i] + "STIFF", N(ke[i].Double));
                        if (List(l, 10) is { } ce && i < ce.Count && ce[i].Double != 0) Line("LINKPROP", name, Dofs[i] + "DAMP", N(ce[i].Double));
                        continue;
                    }
                    if (diagonal[i] < k.Count) Line("LINKPROP", name, Dofs[i] + "STIFF", N(k[diagonal[i]].Double));
                    // The effective damping beside it (list 14, same shape), written only when not 0, as ETABS 23.2's
                    // own .e2k does (BT-LINK U1DAMP 500, big test on Ahmed's run copy 2026-12-05).
                    if (List(l, 14) is { } c && diagonal[i] < c.Count && c[diagonal[i]].Double != 0) Line("LINKPROP", name, Dofs[i] + "DAMP", N(c[diagonal[i]].Double));
                }
            }
        }

        void PanelZones()
        {
            Heading("PANEL ZONE PROPERTIES");
            foreach (var p in Records(s2, 13))
            {
                if (EdbEdits.PanelZoneRow(p, k => k > 0 ? Name(Records(s2, 9).Select(l => l.Field("Name")!.Text).ToList(), k) : "", N) is { } row)
                    foreach (var line in PanelZoneDefs.Lines(p.Field("Name")!.Text, row, EdbEdits.PanelZoneNonlinear(p, N))) Line([.. E2kText.Tokenize(line)]);
            }
        }

        void PointSprings()
        {
            var all = Records(s2, 10);
            if (all.Count == 0) return;
            Heading("POINT SPRING PROPERTIES");
            foreach (var p in all)
            {
                var name = Q(Text(p.Field("Name")) ?? " ");
                if (p.Field("Links") is null)
                {
                    // A spring given by its stiffness, not by links (format 5 with its first byte 0, edits2/28 and its
                    // .$et, 2026-12-04): 21 numbers, the upper half of the 6 x 6 matrix column by column, so UX UY UZ
                    // RX RY RZ are numbers 0, 2, 5, 9, 14 and 20. The program saves them through its units, so 100
                    // comes back as 100.00000000000003; 15 digits is what it writes.
                    if (EdbSoil.SpringWords(s2, p) is { } soil) { Line(["POINTSPRING", name, .. soil]); continue; }
                    var k = p.Items!.FirstOrDefault(v => v.Kind == Kind.Otherwise)?.Items?[0].Items ?? [];
                    var words = new List<string> { "POINTSPRING", name, "NONLINEARSPECOPTION", Q("QUICK") };
                    string[] dofs = ["UX", "UY", "UZ", "RX", "RY", "RZ"];
                    for (var d = 0; d < 6; d++)
                        if (d * (d + 3) / 2 is var at && at < k.Count && k[at].Double != 0)
                            words.AddRange([dofs[d], N(double.Parse(k[at].Double.ToString("G15", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture))]);
                    Line([.. words]);
                    Line("POINTSPRING", name, "NONLINEAROPTION", Q("NONE"));
                    continue;
                }
                Line("POINTSPRING", name, "NONLINEARSPECOPTION", Q("LINKS"), "UZ", "0");
                foreach (var link in p.Field("Links")!.Items ?? [])
                    Line("POINTSPRING", name, "LINKPROP", Q(I(link, 0) > 0 && I(link, 0) <= links.Count ? links[(int)I(link, 0) - 1] : ""), "AXIALDIR", Q("+Z"), "ANGLE", N(D(link, 6)));
            }
        }

        /// <summary>Line spring properties (section 2's eighth list): U1, U2, U3 and R1 other than 0, as SAFE 20.1 saved its
        /// own CPM-LS1 and CPM-LS2 (fields 8 to 11, Ehab's line-spring.FDB and line-spring2.FDB, 2026-12-14).</summary>
        void LineSprings()
        {
            var all = Records(s2, 11).Where(r => r.Class == "LineSpringProperty" && r.Format == 3).ToList();
            if (all.Count == 0) return;
            Heading("LINE SPRING PROPERTIES");
            foreach (var r in all)
            {
                var words = new List<string> { "LINESPRING", Q(r.Field("Name")!.Text) };
                foreach (var u in new[] { "U1", "U2", "U3", "R1" })
                    if (r.Field(u)!.Double != 0) words.AddRange([u, N(r.Field(u)!.Double)]);
                Line([.. words]);
            }
        }

        void AreaSprings()
        {
            var all = Records(s2, 12);
            if (all.Count == 0) return;
            Heading("AREA SPRING PROPERTIES");
            foreach (var a in all)
            {
                var words = new List<string> { "AREASPRING", Q(a.Field("Name")!.Text) };
                foreach (var u in new[] { "U1", "U2", "U3" })
                    if (a.Field(u)!.Double != 0) words.AddRange([u, N(a.Field(u)!.Double)]);
                Line([.. words]);
            }
        }

        /// <summary>Named property sets, the three lists at the end of section 2 (pc-captures/edb-named-sets N01-N03,
        /// 2026-12-05), in ETABS's own words: modifiers other than 1, and a frame release's ends.</summary>
        void NamedSets()
        {
            if (s2.Items!.LastOrDefault(v => v.Kind == Kind.Tail)?.Items is not { Count: 3 } lists) return;
            string[] frameWords = ["PROPMODA", "PROPMODA2", "PROPMODA3", "PROPMODT", "PROPMODI22", "PROPMODI33", "PROPMODM", "PROPMODW"];
            string[] shellWords = ["PROPMODF11", "PROPMODF22", "PROPMODF12", "PROPMODM11", "PROPMODM22", "PROPMODM12", "PROPMODV13", "PROPMODV23", "PROPMODM", "PROPMODW"];
            void Modifiers(Value list, string heading, string word, string[] words)
            {
                var records = (list.Items ?? []).Where(r => r.Class is not null).ToList();
                if (records.Count == 0) return;
                Heading(heading);
                foreach (var r in records)
                {
                    var line = new List<string> { word, Q(r.Field("Name")!.Text) };
                    var values = r.Field("Values")?.Items ?? [];
                    for (var k = 0; k < Math.Min(values.Count, words.Length); k++) if (values[k].Double != 1) line.AddRange([words[k], N(values[k].Double)]);
                    Line([.. line]);
                }
            }
            Modifiers(lists[0], "NAMED FRAME MODIFIERS", "NAMEDFMODIFIER", frameWords);
            Modifiers(lists[2], "NAMED SHELL MODIFIERS", "NAMEDSHMODIFIER", shellWords);
            var releases = (lists[1].Items ?? []).Where(r => r.Class is not null).ToList();
            if (releases.Count == 0) return;
            Heading("NAMED FRAME RELEASES");
            string[] dofs = ["P", "V2", "V3", "T", "M2", "M3"];
            foreach (var r in releases)
            {
                var name = Q(r.Field("Name")!.Text);
                var ends = r.Field("Ends")?.Items ?? [];
                var released = new List<string>();
                for (var k = 0; k < Math.Min(6, ends.Count); k++)
                {
                    if ((ends[k].Number & 1) != 0) released.Add(dofs[k] + "I");
                    if ((ends[k].Number & 2) != 0) released.Add(dofs[k] + "J");
                }
                if (released.Count > 0) Line("NAMEDFRELEASE", name, "RELEASE", Q(string.Join(" ", released)));
                var springs = r.Field("Springs")?.Items ?? [];
                Line(["NAMEDFRELEASE", name, .. Enumerable.Range(0, Math.Min(12, springs.Count)).Where(k => springs[k].Double != 0).SelectMany(k => new[] { dofs[k / 2] + "IJ"[k % 2] + "SPRING", N(springs[k].Double) })]);
            }
        }

        // ---- section 8: pier and spandrel names ----

        void PierSpandrelNames()
        {
            Heading("PIER/SPANDREL NAMES ");
            foreach (var p in s8.Items!.Where(v => v.Kind == Kind.List && v.Items is not null).SelectMany(v => v.Items!).Where(v => v.Class == "WallPier"))
                Line("PIERNAME", Q(p.Field("Name")!.Text));
            foreach (var p in s8.Items!.Where(v => v.Kind == Kind.List && v.Items is not null).SelectMany(v => v.Items!).Where(v => v.Class == "WallSpandrel"))
                Line("SPANDRELNAME", Q(p.Field("Name")!.Text));
        }

        /// <summary>The auto construction sequence case (section 6, record 5), in ETABS's words, from H19, H19b and H19c of
        /// batch H (2026-12-05): an excluded group All is the pair 1 1 and none 0 0; other values are named as numbers.</summary>
        void AutoConstruction()
        {
            if (s6.Items is not { Count: > 4 } items || items[4] is not { Class: "AutoConstructionCaseFlags", Format: 2 } a || I(a, 0) != 1) return;
            Heading("AUTO CONSTRUCTION SEQUENCE CASE");
            var words = new List<string> { "AUTOCONSTRUCTIONCASE", "NAME", Q(a.Field("Name")!.Text) };
            var geo = I(a, 2);
            if (geo != 0) words.AddRange(["NLGEOMTYPE", Q(geo == 1 ? "PDelta" : "#" + geo)]);
            words.AddRange(["NUMBERSTORIES", N(I(a, 3))]);
            var (excluded, group) = (I(a, 4), I(a, 5));
            if ((excluded, group) == (1, 1)) words.AddRange(["EXCLUDEDGROUP", Q("All")]);
            else if ((excluded, group) != (0, 0)) words.AddRange(["EXCLUDEDGROUP", Q($"#{excluded}/{group}")]);
            if (I(a, 6) == 1) words.AddRange(["USEINDESIGNCOMBOS", Q("Yes")]);
            Line([.. words]);
            var (which, factors) = (List(a, 9), List(a, 10));
            for (var k = 0; k < which.Count && k < factors.Count; k++) Line("AUTOCONSTRUCTIONCASE", "LOADPAT", Q(Name(patterns, which[k].Number)), N(factors[k].Double));
        }

        /// <summary>Walking vibrations (section 6, list 9), from H17, H17b and H17c of batch H: the story by its place in
        /// the story list from the top (1 = the top story), the modal case by its place from 1; threshold option 4 User,
        /// 1 Office.</summary>
        void WalkingVibrations()
        {
            var all = Records(s6, 8).Where(r => r.Class == "WalkingVibration").ToList();
            if (all.Count == 0) return;
            Heading("WALKING VIBRATIONS");
            foreach (var w in all)
            {
                var name = Q(w.Field("Name")!.Text);
                var words = new List<string> { "WALKINGVIBRATION", name, "STORY", Q(Name(stories, I(w, 6))) };
                if (I(w, 17) == 0) words.AddRange(["USERMODALCASE", Q(Name(cases, I(w, 19)))]);
                else words.AddRange(["RITZMODESPERSTEP", N(I(w, 7))]);
                words.AddRange(["MODALDAMPING", N(D(w, 21)), "PERSONWEIGHT", N(D(w, 10)), "PEAKLOADFACTOR", N(D(w, 11)), "WALKINGFREQUENCY", N(D(w, 12)),
                    "FORWARDSPEED", N(D(w, 13)), "DURATIONOFIMPACT", N(D(w, 14))]);
                var option = I(w, 15);
                words.AddRange(["PEAKACCELTHRESHHOLDOPTION", Q(option switch { 4 => "User", 1 => "Office", 2 => "Dining", 3 => "Rhythmic", _ => "#" + option })]);
                if (option == 4) words.AddRange(["PEAKACCELTHRESHHOLD", N(D(w, 16))]);
                Line([.. words]);
                var (x, y) = (List(w, 8), List(w, 9));
                for (var k = 0; k < x.Count && k < y.Count; k++) Line("WALKINGVIBRATIONPOINT", name, N(x[k].Double), N(y[k].Double));
            }
        }

        /// <summary>Performance checks (section 9), from PERF1: cases and groups by their place from 1.</summary>
        void PerformanceChecks()
        {
            if (S9?.Field("PerformanceChecks")?.Items is not { Count: > 0 } all) return;
            var groups = Records(s7, 0);
            var cases = Records(s6, 3);
            static string At(List<Value> list, long place) => place > 0 && place <= list.Count ? list[(int)place - 1].Field("Name")?.Text ?? "" : "";
            Heading(EdbPerformanceChecks.Heading);
            foreach (var c in all)
            {
                var name = Q(c.Field("Name")!.Text);
                var words = new List<string> { EdbPerformanceChecks.Key, name, "GROUP", Q(At(groups, c.Field("Group")!.Number)), "DEMANDCOMBOMETHOD", Q(c.Field("Method")!.Number == 1 ? "Mean" : "Maximum") };
                if (c.Field("Method")!.Number == 1) words.AddRange(["STDDEV", N(c.Field("Multiplier")!.Double)]);
                var first = c.Items!.IndexOf(c.Field("FrameHinges")!);
                for (var k = 0; k < 6; k++) if (c.Items[first + k].Number == 0) words.AddRange([EdbPerformanceChecks.Includes[k], Q("No")]);
                Line([.. words]);
                var sets = c.Field("Sets")!.Items ?? [];
                foreach (var s in sets) Line(EdbPerformanceChecks.SetKey, name, Q(s.Field("Name")!.Text), Q(EdbPerformanceChecks.SetMethods.ElementAtOrDefault((int)s.Field("Method")!.Number - 1) ?? ""));
                foreach (var s in sets)
                    foreach (var (place, step) in (s.Field("Cases")!.Items ?? []).Zip(s.Field("Steps")!.Items ?? []))
                        Line(EdbPerformanceChecks.LoadKey, name, Q(s.Field("Name")!.Text), Q(At(cases, place.Number)), N(step.Number));
            }
        }

        /// <summary>Floor vibration excitation sets (section 8, the list before the concrete shell preferences), from Q02 of
        /// batch Q (2026-12-06, Ahmed: the every-button test's set must save): the joints by their unique names, which the
        /// .e2k gives as point and story; the function and modal case by name. Only the one saved shape (the two unnamed
        /// numbers 1, Walking) is read; any other is left out, so a save that meets it names it.</summary>
        void FloorVibrationSets()
        {
            if (s8.Field("FloorVibrationSets")?.Items is not { Count: > 0 } all) return;
            var lines = new List<string[]>();
            foreach (var x in all)
            {
                if (x.Class != "FloorVibrationExcitationData" || I(x, 4) != 1 || I(x, 7) != 1 || x.Items!.Count > 9 && I(x, 9) != 1) continue; // ETABS 22.0 keeps no tenth
                var (e, r) = (JointAt(x.Field("ExcitationJoint")!.Text), JointAt(x.Field("ResponseJoint")!.Text));
                if (e is null || r is null || e.Value.Story != r.Value.Story) continue;
                lines.Add(["FLOORVIBRATIONEXCITATIONSET", Q(x.Field("Name")!.Text), "STORY", Q(e.Value.Story), "TYPE", Q("Walking"), "EXCITATIONPOINT", Q(e.Value.Point),
                    "RESPONSEPOINT", Q(r.Value.Point), "MODALCASE", Q(x.Field("ModalCase")!.Text), "STEADYSTATEFUNC", Q(x.Field("Function")!.Text),
                    "HYSTERETICDAMPINGSTIFFNESSCOEF", N(x.Field("Damping")!.Double), "LASTFREQUENCY", N(I(x, 5))]);
            }
            if (lines.Count == 0) return;
            Heading(EdbFloorVibration.Heading);
            foreach (var l in lines) Line(l);
        }

        /// <summary>Database table named sets (section 10), from H18, H18b and H18c of batch H and Example01: cases, combos
        /// and patterns by their place from 1; of the five display options the third is nonlinear static (3 Last Step)
        /// and the fifth multistep (2 Stepped), 1 Envelopes; the other three are named only when Envelopes.</summary>
        void TableSets()
        {
            if (S10 is null) return;
            var all = Records(S10, 1).Where(r => r.Class == "S_DBTableNamedSet").ToList();
            if (all.Count == 0) return;
            Heading("DATABASE TABLE NAMED SETS");
            static string YesNo(long b) => b != 0 ? "Yes" : "No";
            foreach (var t in all)
            {
                var name = Q(t.Field("Name")!.Text);
                var words = new List<string> { "DBTABLESET", name, "ISUSERBASEREAC", Q(YesNo(I(t, 6))) };
                var reaction = List(t, 7);
                if (I(t, 6) != 0 && reaction.Count == 3) words.AddRange(["USERBASEREACX", N(reaction[0].Double), "USERBASEREACY", N(reaction[1].Double), "USERBASEREACZ", N(reaction[2].Double)]);
                words.AddRange(["ISALLMODES", Q(YesNo(I(t, 8)))]);
                if (I(t, 8) == 0) words.AddRange(["STARTMODE", N(I(t, 9)), "ENDMODE", N(I(t, 10))]);
                words.AddRange(["ISALLBUCKLINGMODES", Q(YesNo(I(t, 11)))]);
                if (I(t, 11) == 0) words.AddRange(["STARTBUCKLINGMODE", N(I(t, 12)), "ENDBUCKLINGMODE", N(I(t, 13))]);
                static string Show(long v) => v switch { 1 => "Envelopes", 2 => "Stepped", 3 => "Last Step", _ => "#" + v };
                words.AddRange(["MULTISTEP", Q(Show(I(t, 18))), "NLSTATIC", Q(Show(I(t, 16))), "MODALHIST", Q(Show(I(t, 14))),
                    "DIRECTHIST", Q(Show(I(t, 15))), "LOADCOMBO", Q(I(t, 17) == 2 ? "Multiple" : Show(I(t, 17))), "UNFORMATTED", Q(YesNo(I(t, 19))), "EXPOSEALL", Q(YesNo(I(t, 20)))]);
                Line([.. words]);
                foreach (var key in List(t, 2)) Line("DBTABLESETTABLEKEY", name, Q(key.Text));
                foreach (var p in List(t, 5)) Line("DBTABLESETLOADPATTERN", name, Q(Name(patterns, p.Number)));
                foreach (var c in List(t, 3)) Line("DBTABLESETLOADCASE", name, Q(Name(cases, c.Number)));
                foreach (var c in List(t, 4)) Line("DBTABLESETCOMBO", name, Q(Name(combos, c.Number)));
            }
        }

        /// <summary>The steel frame design code and its demand/capacity limit (SteelPreferences@15 Code and SRLimit),
        /// the two words of ETABS's STEELPREFERENCE lines the Engine's form changes and the writer sets (H15a, H15b).</summary>
        void SteelPreference()
        {
            // Found at any depth, as the writer finds it (EdbEdits.SteelPreference): Ahmed's run copy keeps it elsewhere than
            // 00-base does, and its STEELPREFERENCE line was missing from the text (every-button test, Ahmed 2026-12-06).
            var p = s8.All("SteelPreferences").ToList();
            if (p.Count != 1 || p[0].Format is < 12 or > 15) return; // 12 to 14 (ETABS 20 to 23.1) are laid out in 15's places
            Heading("STEEL DESIGN PREFERENCES");
            if (!program.StartsWith("ETABS", StringComparison.Ordinal)) // ETABS itself
            {
                Line("STEELPREFERENCE", "CODE", Q(CodeNow(p[0].Field("Code")!.Text)), "SRLIMIT", N(p[0].Field("SRLimit")!.Double));
                return;
            }
            PreferenceLinesOf("steel", "STEELPREFERENCE", CodeNow(p[0].Field("Code")!.Text)); // DesignPreferences.cs
        }

        // ---- sections 1, 6 and 7: groups, functions, load patterns, mass source, load cases, combinations ----

        /// <summary>Functions: FuncType 1 spectrum, 2 time history, 3 power spectral density, 4 steady state; the field
        /// after it is the code (1 user, 15 Eurocode 8 2004, 18 ASCE 7-10). Values a user typed are time and value
        /// pairs.</summary>
        void Functions()
        {
            Heading("FUNCTIONS");
            foreach (var f in Records(s6, 9))
            {
                var name = Q(f.Field("Name")!.Text);
                var type = I(f, 3);
                var code = I(f, 4);
                var hz = I(f, 8) == 1 ? "HZ" : "CPS";
                if (EtabsFunctionRecords.Shaped(f) is { } shape)
                {
                    Line(["FUNCTION", name, .. EtabsFunctionRecords.Words(shape, EtabsFunctionRecords.Read(f, shape), type == 1 ? f.Field("DampRatio")!.Double : 0)]);
                    if (f.Field("NPoints") is { } count && Records(f, f.Items!.IndexOf(count) + 1) is { Count: > 0 } own)
                        Line("FUNCTION", name, "TIMEVAL", Q(string.Join("  ", own.Select(p => N(p.Field("Time")!.Double) + "  " + N(p.Field("Value")!.Double)))));
                    continue;
                }
                switch (type)
                {
                    case 2:
                    {
                        // Generated time histories (I03 of batch I): their values follow the site coefficients, 795 bytes from field 3 on in formats 12 and 13.
                        // Formats 10 and 11 (ETABS 19 and 20, SAFE 20.1's field test model) have less between Fv and them (Ehab 2026-12-06).
                        var run = code == 1 ? [] : SapFunctionRecords.Run(f)[(f.Format switch { 10 => 746, 11 => 759, _ => 795 })..];
                        double Rd(int at) => BitConverter.ToDouble(run, at);
                        int Ri(int at) => BitConverter.ToInt32(run, at);
                        string[] more = code switch
                        {
                            2 => ["HISTTYPE", Q("SINE"), "P", N(Rd(241)), "STEPS", N(Ri(249)), "NCYC", N(Ri(253)), "A", N(Rd(257))],
                            4 => ["HISTTYPE", Q("RAMP"), "RAMPTIME", N(Rd(289)), "A", N(Rd(297)), "MAXTIME", N(Rd(305))],
                            6 => ["HISTTYPE", Q("TRIANGULAR"), "P", N(Rd(341)), "NCYC", N(Ri(349)), "A", N(Rd(353))],
                            7 => ["HISTTYPE", Q("USERPERIODIC"), "NCYC", N(Ri(361))],
                            _ => ["HISTTYPE", Q(code == 1 ? "USER" : "Code" + code)],
                        };
                        Line(["FUNCTION", name, "FUNCTYPE", Q("HISTORY"), .. more]);
                        break;
                    }
                    case 3: Line("FUNCTION", name, "FUNCTYPE", Q("POWERSPECDENSITY"), "PSDTYPE", Q(code == 1 ? "USER" : "Code" + code), "FREQUNIT", Q(hz)); break;
                    case 4: Line("FUNCTION", name, "FUNCTYPE", Q("STEADYSTATE"), "SSTYPE", Q(code == 1 ? "USER" : "Code" + code), "FREQUNIT", Q(hz)); break;
                    case 1:
                        var words = new List<string> { "FUNCTION", name, "FUNCTYPE", Q("SPECTRUM"), "DAMPRATIO", N(f.Field("DampRatio")!.Double) };
                        if (code == 1) words.AddRange(["SPECTYPE", Q("USER")]);
                        else if (code == 15)
                        {
                            // Eurocode 8 2004: ag, country, direction, spectrum type, ground type, vertical ratio, q.
                            var ec = SapFunctionRecords.Run(f);
                            int Whole(int at) => BitConverter.ToInt32(ec, at);
                            double Real(int at) => BitConverter.ToDouble(ec, at);
                            var vertical = Whole(476) == 2;
                            words.AddRange(["SPECTYPE", Q("EUROCODE8-2004"), "COUNTRY", Q(Whole(472) == 1 ? "CEN Default" : "Country" + Whole(472)),
                                "DIRECTION", Q(vertical ? "Vertical" : "Horizontal"), "AG", N(Real(464)), "SPECTRUMTYPE", Q(N(Whole(480)))]);
                            if (vertical) words.AddRange(["ACCRATIO", N(Real(496))]);
                            else words.AddRange(["GROUNDTYPE", Q(Word(["", "A", "B", "C", "D", "E"], Whole(484)))]);
                            words.AddRange(["Q", N(Real(536))]);
                        }
                        else if (code == 18)
                        {
                            // ASCE 7-10: Ss and S1 the user's (SsS1From 2), long period, site class A to F.
                            words.AddRange(["SPECTYPE", Q("ASCE710"), "OPTION", f.Field("SsS1From")!.Number == 2 ? "USER" : "Option" + f.Field("SsS1From")!.Number,
                                "SS", N(f.Field("Ss")!.Double), "S1", N(f.Field("S1")!.Double), "TL", N(f.Field("TL")!.Double),
                                "SITECLASS", Word(["", "A", "B", "C", "D", "E", "F"], f.Field("SiteClass")!.Number)]);
                        }
                        else if (code == 3)
                        {
                            // UBC 97 (I04): Ca and Cv.
                            var run = SapFunctionRecords.Run(f);
                            words.AddRange(["SPECTYPE", Q("UBC97"), "CA", N(BitConverter.ToDouble(run, 54)), "CV", N(BitConverter.ToDouble(run, 62))]);
                        }
                        else if (code == 44)
                            // ASCE 7-16 (I04): as ETABS writes it, without Fa and Fv.
                            words.AddRange(["SPECTYPE", Q("ASCE716"), "SS", N(f.Field("Ss")!.Double), "S1", N(f.Field("S1")!.Double), "TL", N(f.Field("TL")!.Double),
                                "SITECLASS", Word(["", "A", "B", "C", "D", "E", "F"], f.Field("SiteClass")!.Number)]);
                        else words.AddRange(["SPECTYPE", Q("Code" + code)]);
                        Line([.. words]);
                        break;
                    default: Line("FUNCTION", name, "FUNCTYPE", Q("Type" + type)); break;
                }
                var points = f.Field("NPoints") is { } n ? Records(f, f.Items!.IndexOf(n) + 1) : [];
                if (points.Count > 0)
                    Line("FUNCTION", name, "TIMEVAL", Q(string.Join("  ", points.Select(p => N(p.Field("Time")!.Double) + "  " + N(p.Field("Value")!.Double)))));
            }
        }

        // 12, 32 and 35 from ETABS 23.2's own save of Notional, Prestress-Final and Prestress-Transfer patterns (L08, 2026-12-05);
        // 13, 33, 36 and 37 from its save of the other four (LC0, 2026-12-23). They are not the numbers of CSI's API past 13.
        internal static readonly string[] PatternTypes = [.. new[] { "", "Dead", "Super Dead", "Live", "Reducible Live", "Seismic", "Wind", "Snow", "Other", "", "Temperature", "Roof Live", "Notional", "Pattern Live" },
            .. Enumerable.Repeat("", 18), "Prestress-Final", "Construction", "", "Prestress-Transfer", "Pattern Live - Auto", "Seismic (Drift)"];

        /// <summary>Load patterns, not the program's own (a name starting "~"), then the definitions of their automatic
        /// seismic and wind loads (SEISMIC, WIND and WINDEXPOSURE lines).</summary>
        void LoadPatterns()
        {
            Heading("LOAD PATTERNS");
            // A pattern listed by another (an automatic load's parts, "EQX(1/2)") is the program's own, not written.
            var all = Records(s6, 0);
            // A part is named as ETABS names it, the pattern's own name and "(k/n)": a model unlocked keeps the list of its
            // parts after they are gone (168d), so a pattern added later can stand at a place the list still names
            // (every-button test on Ahmed's run copy, 2026-12-05: CPM-EQ at 110, listed by Wind).
            var parts = all.SelectMany((p, i) => List(p, 19).Select(v => v.Number).Where(n => n != i + 1 && n >= 1 && n <= all.Count
                && all[(int)n - 1].Field("Name")!.Text is var part && part.StartsWith(p.Field("Name")!.Text + "(", StringComparison.Ordinal) && part.EndsWith(')'))).ToHashSet();
            foreach (var p in all.Where((p, i) => !p.Field("Name")!.Text.StartsWith('~') && !parts.Contains(i + 1)))
            {
                var words = new List<string> { "LOADPATTERN", Q(p.Field("Name")!.Text), "TYPE", Q(Word(PatternTypes, p.Field("Type")!.Number)), "SELFWEIGHT", N(p.Field("SelfWeight")!.Double) };
                // A notional pattern's base pattern, ratio and direction: fields 12-14 (L08: Dead, 0.002, X as 1, 0.002, 1; J02b: Live, 0.003, Y as 2, 0.003, 2).
                if (p.Field("Type")!.Number == 12 && I(p, 12) is var b && b >= 1 && b <= all.Count)
                    words.AddRange(["NOTIONALLOAD", Q(all[(int)b - 1].Field("Name")!.Text), "NOTIONALFACTOR", N(p.Items![13].Double), "NOTIONALDIR", Q(Word(EdbEdits.NotionalDirections, I(p, 14)))]);
                Line([.. words]);
            }
            bool Written(long pattern) => pattern >= 1 && pattern <= all.Count && !parts.Contains((int)pattern) && !all[(int)pattern - 1].Field("Name")!.Text.StartsWith('~');
            // A record is a pattern's own when the pattern names it (AutoSeismic / AutoWind): an unlocked model can keep the
            // records of parts that are gone, still naming the places of patterns added since (run copy, 2026-12-05).
            bool Own(long pattern, string field, int place) => Written(pattern) && all[(int)pattern - 1].Field(field)?.Number == place;
            foreach (var (a, k) in Records(s6, 6).Select((a, k) => (a, k)).Where(x => Own(I(x.a, 4), "AutoSeismic", x.k + 1))) Said(a, "seismic", Seismic);
            foreach (var (a, k) in Records(s6, 7).Select((a, k) => (a, k)).Where(x => Own(I(x.a, 4), "AutoWind", x.k + 1))) Said(a, "wind", Wind);
            // One whose words no save has shown keeps its pattern without a load: the exported text says so.
            void Said(Value a, string kind, Action<Value> say)
            {
                var length = text.Length;
                say(a);
                if (text.Length == length) UnsaidAutoLoads.Add($"the automatic {kind} load of pattern {Name(patterns, I(a, 4))}");
            }
        }

        /// <summary>Automatic loads of the file that its text leaves out (StructuralModel.AutoLoadsLeftOut).</summary>
        internal readonly List<string> UnsaidAutoLoads = [];

        // ---- automatic seismic and wind loads ----
        // Only the definitions are read (Ahmed 2026-12-04: "we just need the definition and etabs will handle the
        // generation"): one record per pattern, field 4 its pattern; the parts ETABS generates (EQX(1/2), WIND(n/12)) have
        // records of their own, carried byte for byte and not written. A record holds every code's values; field 1 picks the
        // code. Fields learnt from ETABS 23.2 files whose values differ (tables-a, edits3/168b-171b, Model-C, Model-A, FIXED05 and
        // capture b11 that sets each value once, 2026-12-04). A code, period type or option not in those files writes no
        // line (see Unread).

        internal static readonly Dictionary<long, string> SeismicCodes = new() { [9] = "User Coefficient", [15] = "EUROCODE8 2004", [18] = "ASCE 7-10" };
        internal static readonly Dictionary<long, string> WindCodes = new() { [16] = "EUROCODE1 2005", [18] = "ASCE 7-10", [27] = "ASCE 7-16" };
        internal static readonly Dictionary<long, string> Ec8Countries = new() { [1] = "CEN Default", [10] = "Portugal" };

        /// <summary>The other seismic codes, each its name in the text file and its words after the stories, learnt from
        /// capture b13-autocodes (ETABS 23.2 on Ahmed's PC, 2026-12-04: every number set once, every option to a value
        /// other than its default, read back from the saved file). A word list says, in order:
        /// <c>?F=V</c> the record is written only when field F holds V (an option seen only at that value);
        /// <c>T</c> / <c>T1</c> the user period (field 15 is 3, PERIODTYPE "USER" then USERT or USERT1 from field 18);
        /// <c>=W</c> the word W as it is; <c>K:F</c> the word K then field F's number;
        /// <c>K:F'A,B</c> / <c>K:F^A,B</c> the word K then field F's option, quoted or not, from a list counted from 0
        /// where <c>_</c> is an option not seen (a <c>~</c> is a space). A value not on the list writes no line: an option
        /// is only listed when the capture shows it, or both its default and the value set fit the code's own order
        /// (site class C 3 and D 4 give A to E).</summary>
        internal static readonly Dictionary<long, (string Code, string Words)> SeismicSpecs = new()
        {
            [2] = ("UBC 97", "PERIODTYPE:15'_,METHODA,PROGCALC,USER [15=1|2 CT:17] [15=3 USERT:18] [29=1 SOIL:30'_,SA,SB,SC,SD,SE Z:31] [29=2 Ca:32 Cv:33] "
                + "SOURCETYPE:35'_,A,B,C SOURCEDIST:36 I:39 R:40"),
            [5] = ("NBCC 95", "TYPE:41'_,MOMFRAME,OTHER [41=2 DS:49] PERIODTYPE:15'_,CODE,PROGCALC,USER [15=3 USERT:18] Za:42 Zv:44 [43=2 USERZVR:45] I:46 F:47 R:48"),
            [6] = ("ASCE 7-02", Ct17 + " SEISMICGROUP:51'_,I,II,III [50=1 SITECLASS:52'_,A,B,C,D,E] Ss:53 S1:54 [50=2 Fa:55 Fv:56] R:57"),
            [7] = ("NEHRP 97", Ct17 + " SEISMICGROUP:61'_,I,II,III [60=1 SITECLASS:62'_,A,B,C,D,E] Ss:63 S1:64 [60=2 Fa:65 Fv:66] R:67"),
            [8] = ("Chinese 2010", "PERIODTYPE:15'_,_,PROGCALC,USER [15=3 USERT1:18] ALPHAMAX:68 SI:69'_,_,_,_,8~(0.20g),8~(0.30g) DAMPRATIO:70 TG:71 PTDF:72 [15=3 ENHANCEFAC:73]"),
            [12] = ("IS1893 2002", Is1893),
            [13] = ("ASCE 7-05", CtType + " ?86=2 =OPTION =USER R:82 OMEGA:83 CD:84 I:85 SITECLASS:93'_,A,B,C,D,E,F Ss:90 S1:91 TL:92"),
            [14] = ("NBCC 2005", CtType + " STRUCTURETYPE:133'SMF,CMF Rd:134 Ro:135 IE:136 Mv:142 SITECLASS:144'_,A,B,C,D,E PGA:137 S02:138 S05:139 S1:140 S2:141"),
            [16] = ("AS 1170 2007", As1170),
            [17] = ("NZS 1170 2004", "PERIODTYPE:15'_,_,PROGCALC,USER [15=3 USERT:18] SITECLASS:180^_,A,B,C,D,E Z:181 R:182 D:183 SP:184 MU:185 CONSIDERSP:186^NO,YES [186=1 TSITE:187] CONSSSTORY:188^NO,YES"),
            [19] = ("NBCC 2010", CtType + " STRUCTURETYPE:148'SMF,CMF Rd:157 Ro:158 IE:159 Mv:160 SITECLASS:147'_,A,B,C,D,E PGA:149 S02:150 S05:151 S1:152 S2:153 S4:154"),
            [20] = ("Italian NTC 2008", ItalianNtc),
            [21] = ("TSC-2007", "PERIODTYPE:15'_,APPROXIMATE,PROGCALC,USER [15=1|2 Ct:218] [15=3 USERT:18] SEISMICZONE:211'_,Zone~1,Zone~2,Zone~3,Zone~4 SITECLASS:212'_,Z1,Z2,Z3,Z4 AO:217 I:213 R:214"),
            [23] = ("KBC 2009", CtType + " ?111=2 R:121 OMEGA:122 CD:123 I:124 SITECLASS:112'_,SA,SB,SC,SD,SE Ss:116 S1:117"),
            [24] = ("Dominican Republic R-001", "PERIODTYPE:15'_,_,PROGCALC,USER [15=3 USERT1:18] Ss:232 S1:233 Fa:234 Fv:235 U:236 R:237"),
            [26] = ("NBCC 2015", CtType + " STRUCTURETYPE:243'SMF,CMF Rd:259 Ro:260 IE:261 Mv:262 SITECLASS:242'_,A,B,C,D,E PGA:244 S02:245 S05:246 S1:247 S2:248 S5:250 S10:251"),
            [27] = ("TCVN 9386:2012", "PERIODTYPE:15'_,APPROXIMATE,PROGCALC,USER [15=1 CT:173] [15=3 USERT:18] AG:162 GROUNDTYPE:165^_,A,B,C,D,E Q:171 LAMBDA:172"),
            [28] = ("IS 1893:2016", Is1893),
            [29] = ("ASCE 7-16", CtType + " ?111=2 R:121 OMEGA:122 CD:123 I:124 SITECLASS:112'_,A,B,C,D,E,F Ss:116 S1:117 TL:118"),
            [30] = ("KBC 2016", CtType + " ?111=2 R:121 OMEGA:122 CD:123 I:124 SOILDEPTH:227'_,GE20M,LT20M SITECLASS:112'_,SA,SB,SC,SD,SE Ss:116 S1:117"),
            [31] = ("TSC-2018", CtType + " ?111=2 R:121 D:122 I:124 SITECLASS:112'_,ZA,ZB,ZC,ZD,ZE Ss:116 S1:117 TL:118"),
            [32] = ("Italian NTC 2018", ItalianNtc),
            [33] = ("KDS 41 17 00:2019", Kds),
            // METHODTYPE is "2" in ETABS's own file for method 1 (b13, field 125 1) and method 2 (b16, 125 2) alike.
            [34] = ("ASCE 7-22", CtType + " =METHODTYPE =\"2\" SITECLASS:130'_,DEFAULT Sds:127 Sd1:128 TL:129 S1:117 R:121 I:124 OMEGA:122 CD:123"),
            [35] = ("NBCC 2020", CtType + " STRUCTURETYPE:243'SMF,CMF Rd:259 Ro:260 IE:261 Mv:262 S02:245 S05:246 S1:247 S2:248 S5:250 S10:251"),
            [36] = ("AS 1170.4:2024", As1170),
            [37] = ("NBCC 2025", CtType + " STRUCTURETYPE:243'SMF,CMF Rd:259 Ro:260 IE:261 Mv:262 S02:245 S05:246 S1:247 S2:248 S5:250 S10:251"),
            [38] = ("KDS 41 17 00:2024", Kds),
        };

        // The period: field 15 1 approximate (b17), 2 program calculated (b16, the default), 3 the user's (b13), each with
        // the words ETABS writes for it in that code. Chinese 2010, Dominican R-001 and NZS 1170 refuse Approximate (b17 log).
        const string CtType = "PERIODTYPE:15'_,APPROXIMATE,PROGCALC,USER [15=1|2 CTTYPE:113] [15=3 USERT:18]";
        const string Ct17 = "PERIODTYPE:15'_,APPROXIMATE,PROGCALC,USER [15=1|2 CT:17] [15=3 USERT:18]";
        const string Is1893 = "PERIODTYPE:15'_,APPROXIMATE,PROGCALC,USER [15=1 CT:79] [15=3 USERT:18] Z:75 I:76 S:77'_,I,II,III R:78";
        // kt 0.075 is in fields 173 and 174 of every file; 174 stands next to AS 1170's own fields (175 on).
        const string As1170 = "PERIODTYPE:15'_,APPROXIMATE,PROGCALC,USER [15=1|2 KT:174] [15=3 USERT:18] SITECLASS:175^_,A,B,C,D,E KP:176 Z:177 SP:178 MU:179";

        // KDS: ETABS refuses its TL from the table (b13-3 "Error reading field TL") and keeps 8, also in field 118 where
        // ASCE 7-16, KBC and TSC-2018 keep theirs.
        const string Kds = CtType + " ?111=2 R:121 OMEGA:122 CD:123 I:124 SWAVE:228'_,YES,NO SITECLASS:112'_,S1,S2,S3,S4,S5 ZONE:227'_,I,II S:232 TL:118";

        /// <summary>The other wind codes from b13-autocodes (b13-4, b13-5), exposure from the diaphragms only. The words
        /// before "|" stand where the Cp go (<c>U</c>: the user's Cp when field 36 is set, else USERCP "No", as ASCE 7-10);
        /// without a "|" the Cp of fields 20 and 21 are always written. The words after it follow the stories and parapet.</summary>
        internal static readonly Dictionary<long, (string Code, string Words)> WindSpecs = new()
        {
            [4] = ("BS 6399-95", "VE:51 CA:52 CR:53"),
            [5] = ("NBCC 95", "VELOCITYPRESSURE:30 GUSTFACTOR:31"),
            [6] = ("ASCE 7-88", "SPEED:40 EXPOSURE:41'_,A,B,C,D I:42 GUSTFACTOR:46"),
            [7] = ("ASCE 7-95", "SPEED:40 EXPOSURE:41'_,A,B,C,D I:42 KZT:44 GUSTFACTOR:46"),
            [8] = ("ASCE 7-02", AsceWind.Replace("'_,B,C,D", "'_,A,B,C,D")),
            [9] = ("Mexican", "VELOCITY:54"),
            // Across and torsion wind both on (b13) or both off (b16) only; the building depth goes with them.
            [10] = ("Chinese 2010", "BLDGWIDTH:56 SHAPECOEFUS:57 | [69=1 ?74=1 BLDGDEPTH:68 =CONSIDERACROSSWIND =\"Yes\" RATIOB:73 LATERALPERIOD:72 =CONSIDERTORSIONWIND =\"Yes\" TORSIONPERIOD:76] "
                + "[69=0 ?74=0] BASICPRES:55 GRNDROUGH:58'_,A,B,C,D PHIZOPT:60.lo'MODAL~ANALYSIS T1OPT:60.hi'MODAL~ANALYSIS,USER DAMPRATIO:59 [60.hi=1 USERT1:61]"),
            [13] = ("Indian IS875:1987", "VB:78 TERRAIN:80'_,1,2,3,4 CLASS:81'_,A,B,C K1:79 K3:83"),
            [14] = ("ASCE 7-05", AsceWind),
            [15] = ("NBCC 2005", "VELOCITYPRESSURE:30 GUSTFACTOR:31 IW:29"),
            [17] = ("AS/NZS 1170.2:2002", "VR:93 TERRAIN:95'_,1,2,3,4 MD:94 MZ:96 MS:97 MT:98 CDYN:99 KA:100 KC:101 KL:102 KP:103 [104=1 =CYCLONE =YES]"),
            [19] = ("NBCC 2010", "VELOCITYPRESSURE:30 GUSTFACTOR:31 IW:29 TERRAINTYPE:32'_,OPEN,ROUGH"),
            [20] = ("Italian NTC 2008", "VB:88 TERRAIN:89'I,II,III,IV,V TOP:90 DYN:91"),
            [21] = ("Turkish TS 498-97", "V:51 CR:52"),
            [22] = ("AS/NZS 1170.2:2011", "VR:93 TERRAIN:95'_,_,_,TC2,TC2.5,TC3 MD:94 MZ:96 MS:97 MT:98 CDYN:99 KA:100 KC:101 KL:102 KP:103 CASE:48^_,1"),
            [24] = ("NBCC 2015", NbccWind),
            [25] = ("Indian IS 875:2015", "VB:78 TERRAIN:80'_,1,2,3,4 CLASS:81'_,A,B,C K1:79 K3:83"),
            [26] = ("TCVN 2737:1995", "WPRESSURE:55 TERRAIN:111'_,A,B,C XI:107 ZETA:108 V:109"),
            [28] = ("KBC 2016", "V0:88 EXPOSURE:89'A,B,C,D GUSTFACTOR:90 KZT:91 IW:92"),
            [29] = ("Italian NTC 2018", "VB:88 TERRAIN:89'I,II,III,IV,V TOP:90 DYN:91"),
            [30] = ("AS/NZS 1170.2:2021", "VR:93 TERRAIN:95'_,_,_,TC2,TC2.5,TC3 MD:94 MC:105 MZ:96 MS:97 MT:98 CDYN:99 KA:100 KC:101 KL:102 KP:103 CASE:48^_,1"),
            [31] = ("ASCE 7-22", "U | SPEED:40 EXPOSURE:41'_,B,C,D KE:42 KZT:44 GUSTFACTOR:46 KD:45 CASE:48^_,1,2,3,4,ALL E1:49 E2:50"),
            [32] = ("NBCC 2020", NbccWind),
            [33] = ("TCVN 2737:2023", "WPRESSURE:55 TERRAIN:111'_,_,C Gf:46"),
            [34] = ("NBCC 2025", NbccWind),
        };

        // Case 5 is ALL, as ASCE 7-10's (b11); exposure B is 1 from ASCE 7-05 on (7-05 C 2, D 3), A 1 in 7-02 (B 2, C 3).
        const string AsceWind = "U | SPEED:40 EXPOSURE:41'_,B,C,D I:42 KZT:44 GUSTFACTOR:46 KD:45 CASE:48^_,1,2,3,4,ALL E1:49 E2:50";
        const string NbccWind = "VELOCITYPRESSURE:30 CG:31 CT:35 IW:29 TERRAINTYPE:32'_,OPEN,ROUGH CASE:48^_,1,2 E1:49 E2:50";

        const string ItalianNtc = Ct17 + " ?189=2 =OPTION =USER PGA:193 F0:194 TCS:195 LIMITSTATE:196'_,_,_,SLV USAGECLASS:197'_,_,II NOMINALLIFE:199 "
            + "SPECTYPE:198'_,EH,_,DH SOILTYPE:202'_,A,B,C,D,E TOPOGRAPHY:203'_,T1,T2,T3,T4 HOVERHRATIO:204 XI:208 Q:209 LAMBDA:210";

        /// <summary>The words of a code's word list (see <see cref="SeismicSpecs"/>) for one record, or null when the record
        /// holds a value the list does not know, so no line is written rather than a wrong one.</summary>
        static List<string>? SpecWords(Value a, string spec)
        {
            var words = new List<string>();
            var tokens = spec.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (var k = 0; k < tokens.Length; k++)
            {
                var token = tokens[k];
                if (token[0] == '[')
                {
                    // [F=V|W ... ]: the words inside only when field F holds V or W (an option's own words).
                    var end = k;
                    while (!tokens[end].EndsWith(']')) end++;
                    var inner = string.Join(' ', tokens[k..(end + 1)])[1..^1];
                    var space = inner.IndexOf(' ');
                    if (Holds(a, inner[..space]))
                    {
                        if (SpecWords(a, inner[(space + 1)..]) is not { } more) return null;
                        words.AddRange(more);
                    }
                    k = end;
                }
                else if (token[0] == '?') { if (!Holds(a, token[1..])) return null; }
                else if (token is "T" or "T1")
                {
                    if (I(a, 15) != 3) return null;
                    words.AddRange(["PERIODTYPE", Q("USER"), token == "T" ? "USERT" : "USERT1", N(D(a, 18))]);
                }
                else if (token[0] == '=') words.Add(token[1..]);
                else
                {
                    var colon = token.IndexOf(':');
                    var mark = token.IndexOfAny(['\'', '^'], colon);
                    var place = mark < 0 ? token[(colon + 1)..] : token[(colon + 1)..mark];
                    words.Add(token[..colon]);
                    if (mark < 0)
                    {
                        var field = int.Parse(place, CultureInfo.InvariantCulture);
                        words.Add(a.Items![field].Kind == Kind.Double ? N(D(a, field)) : N(I(a, field)));
                        continue;
                    }
                    var options = token[(mark + 1)..].Split(',');
                    var at = Whole(a, place);
                    if (at < 0 || at >= options.Length || options[at] == "_") return null;
                    var word = options[at].Replace('~', ' ');
                    words.Add(token[mark] == '\'' ? Q(word) : word);
                }
            }
            return words;
        }

        /// <summary>A field's whole number. "60.lo" / "60.hi": the first or second whole number of an 8-byte field
        /// (Chinese 2010 wind field 60 holds its PhiZ and T1 options, b13-4).</summary>
        internal static long Whole(Value a, string place)
        {
            var half = place.EndsWith(".lo", StringComparison.Ordinal) ? 0 : place.EndsWith(".hi", StringComparison.Ordinal) ? 4 : -1;
            if (half < 0) return I(a, int.Parse(place, CultureInfo.InvariantCulture));
            return a.Items![int.Parse(place[..^3], CultureInfo.InvariantCulture)].Bytes is { Length: 8 } raw ? BitConverter.ToInt32(raw, half) : -1;
        }

        /// <summary>"F=V|W": field F holds one of the values.</summary>
        internal static bool Holds(Value a, string condition)
        {
            var equals = condition.IndexOf('=');
            var value = Whole(a, condition[..equals]);
            return condition[(equals + 1)..].Split('|').Any(v => long.Parse(v, CultureInfo.InvariantCulture) == value);
        }

        /// <summary>The stories of an automatic load, as 1-based places in the stories top first: the bottom story in
        /// field 22 of a seismic record and 13 of a wind (b11's bottom Story1 is 2, a model's base is the last story), the
        /// top story two fields before it, 20 and 11 (b12's top Story1 is 2).</summary>
        string[] AutoStories(Value a, int bottom) => ["TOPSTORY", Q(Name(stories, I(a, bottom - 2))), "BOTTOMSTORY", Q(Name(stories, I(a, bottom)))];

        /// <summary>User Loads (seismic code 10, wind code 11) in ETABS's own words (L05, run copy saved by ETABS 23.2,
        /// 2026-12-05): the head line, then one row per story of each load set, with the story and diaphragm.</summary>
        void UserLoads(Value a, bool wind)
        {
            var name = Q(Name(patterns, I(a, 4)));
            if (a.Items!.FirstOrDefault(v => v.Class == "UserLateralLoadSet") is not { Items: { } outer }) return;
            var key = wind ? "WIND" : "SEISMIC";
            var flag = outer[^1].Number;
            if (!wind && flag != 1) return;
            Line(wind ? [key, name, Q("User Loads"), "REVERSIBLE", Q(flag != 0 ? "Yes" : "No")] : [key, name, Q("User Loads")]);
            foreach (var set in outer[1].Items ?? [])
            {
                var f = set.Items!;
                for (var row = 0; row < f[0].Number; row++)
                {
                    long Whole(int k) => f[k].Items![row].Number;
                    double Dbl(int k) => f[k].Items![row].Double;
                    var setNumber = N(Whole(1));
                    var words = new List<string> { key, name, wind ? Q("USERLOAD") : "USERLOAD", "SET", wind ? Q(setNumber) : setNumber,
                        Q(Name(stories, Whole(2))), Q(Whole(3) >= 1 && Whole(3) <= diaphragms.Count ? diaphragms[(int)Whole(3) - 1] : "") };
                    foreach (var (word, k) in new[] { ("FX", 4), ("FY", 5), ("MZ", 6) }) if (Dbl(k) != 0) words.AddRange([word, N(Dbl(k))]);
                    words.AddRange(wind ? ["XLOC", N(Dbl(7)), "YLOC", N(Dbl(8))] : f[10].Number == 0 ? ["XLOC", N(Dbl(7)), "YLOC", N(Dbl(8))] : ["ECC", N(f[9].Double)]); // Load at CM? No (U24b, 2026-12-31)
                    Line([.. words]);
                }
            }
        }

        void Seismic(Value a)
        {
            if (a.Format is < 8 or > 10) return; // 8 and 9 (ETABS 20 to 22) are laid out in 10's places
            if (I(a, 1) == 10) { UserLoads(a, false); return; }
            var spec = SeismicSpecs.TryGetValue(I(a, 1), out var other) ? other.Words : null;
            if (!SeismicCodes.TryGetValue(I(a, 1), out var code) && spec is null) return;
            code ??= other.Code;
            string[] dirs = ["X", "Y", "X+ECC", "Y+ECC", "X-ECC", "Y-ECC"];
            var words = new List<string> { "SEISMIC", Q(Name(patterns, I(a, 4))), Q(code), "DIR", Q(string.Join(" ", dirs.Where((_, k) => I(a, 8 + k) != 0))) };
            // ECC only with an eccentric direction: b12's DIR "X" writes none, though the ratio stays in field 27.
            if (Enumerable.Range(10, 4).Any(k => I(a, k) != 0)) words.AddRange(["ECC", N(D(a, 27))]);
            words.AddRange(AutoStories(a, 22));
            var period = I(a, 15);
            if (spec is not null)
            {
                if (SpecWords(a, spec) is not { } more) return;
                words.AddRange(more);
            }
            else switch (I(a, 1))
            {
                case 9:
                    // User Coefficient writes no period (b11's SUC has field 15 2, FIXED05's 0).
                    words.AddRange(["SHEARCOEFF", N(D(a, 219)), "HEIGHTEXPONENT", N(D(a, 220))]);
                    break;
                case 15:
                    if (period is not (1 or 2) || !Ec8Countries.TryGetValue(I(a, 163), out var country) || I(a, 165) is < 1 or > 5) return;
                    words.AddRange(["PERIODTYPE", Q(period == 1 ? "APPROXIMATE" : "PROGCALC")]);
                    if (period == 1) words.AddRange(["CT", N(D(a, 173))]);
                    words.AddRange(["COUNTRY", Q(country), "AG", N(D(a, 162)), "SPECTRUMTYPE", N(I(a, 164)), "GROUNDTYPE", "ABCDE"[(int)I(a, 165) - 1].ToString(),
                        "Q", N(D(a, 171)), "LAMBDA", N(D(a, 172))]);
                    break;
                case 18:
                    // Period 2 program calculated with its CTTYPE (field 113), 3 user with its period (field 18). OPTION 2 is
                    // the user's Ss and S1, the only one seen. Site class A to F is field 112 (2 B, 3 C, 4 D).
                    // Approximate (1) takes its CTTYPE as program calculated does, as ASCE 7-16 (b13, b17) keeps it in the same field.
                    if (period is not (1 or 2 or 3) || I(a, 111) != 2 || I(a, 112) is < 1 or > 6) return;
                    words.AddRange(["PERIODTYPE", Q(period == 1 ? "APPROXIMATE" : period == 2 ? "PROGCALC" : "USER")]);
                    words.AddRange(period != 3 ? ["CTTYPE", N(I(a, 113))] : ["USERT", N(D(a, 18))]);
                    words.AddRange(["OPTION", "USER", "R", N(D(a, 121)), "OMEGA", N(D(a, 122)), "CD", N(D(a, 123)), "I", N(D(a, 124)),
                        "SITECLASS", Q("ABCDEF"[(int)I(a, 112) - 1].ToString()), "Ss", N(D(a, 116)), "S1", N(D(a, 117)), "TL", N(D(a, 118))]);
                    break;
            }
            Line([.. words]);
        }

        void Wind(Value a)
        {
            if (a.Format is < 9 or > 11) return; // 9 and 10 (ETABS 20 to 22) are laid out in 11's places
            if (I(a, 1) == 11) { UserLoads(a, true); return; }
            var name = Q(Name(patterns, I(a, 4)));
            if (WindSpecs.TryGetValue(I(a, 1), out var other))
            {
                // Only exposure from the diaphragms was captured for these codes.
                if (I(a, 19) != 1) return;
                var bar = other.Words.IndexOf(" | ", StringComparison.Ordinal);
                var before = bar < 0 ? null : other.Words[..bar];
                var head = before == "U" ? (I(a, 36) != 0 ? ["WINDWARDCP", N(D(a, 20)), "LEEWARDCP", N(D(a, 21))] : ["USERCP", Q("No")])
                    : before is null ? ["WINDWARDCP", N(D(a, 20)), "LEEWARDCP", N(D(a, 21))] : SpecWords(a, before);
                if (head is null || SpecWords(a, bar < 0 ? other.Words : other.Words[(bar + 3)..]) is not { } after) return;
                Line([
                    "WIND", name, Q(other.Code), "EXPOSUREFROM", Q("DIAPHRAGMS"), .. head, .. AutoStories(a, 13),
                    .. I(a, 14) != 0 ? ["PARAPETHEIGHT", N(D(a, 15))] : Array.Empty<string>(), .. after]);
                Exposures(a, name);
                return;
            }
            if (!WindCodes.TryGetValue(I(a, 1), out var code)) return;
            // Field 19: 1 exposure from the diaphragms, 2 from the area objects (b11's WAREA), 3 from the frames, an open structure (T17, 2026-12-31).
            var (areas, frames) = (I(a, 19) != 1, I(a, 19) == 3);
            if (I(a, 19) is < 1 or > 3 || areas && (I(a, 1) != 18 || I(a, 14) != 0)) return;
            var words = new List<string> { "WIND", name, Q(code), "EXPOSUREFROM", Q(frames ? "FRAMES" : areas ? "AREAS" : "DIAPHRAGMS") };
            var cps = new[] { "WINDWARDCP", N(D(a, 20)), "LEEWARDCP", N(D(a, 21)) };
            var asce = I(a, 1) != 16;
            // ASCE: field 36 1 is the user's Cp (b11's WA710), else USERCP "No"; Eurocode 1 always writes its Cp.
            if (!areas) words.AddRange(!asce || I(a, 36) != 0 ? cps : ["USERCP", Q("No")]);
            words.AddRange(AutoStories(a, 13));
            if (I(a, 14) != 0) words.AddRange(["PARAPETHEIGHT", N(D(a, 15))]);
            if (asce)
            {
                if (I(a, 41) is < 1 or > 3 || I(a, 48) is < 1 or > 5) return;
                words.AddRange(["SPEED", N(D(a, 40)), "EXPOSURE", Q("BCD"[(int)I(a, 41) - 1].ToString())]);
                if (I(a, 1) == 27) words.AddRange(["KE", N(D(a, 42))]);
                words.AddRange(["KZT", N(D(a, 44)), "GUSTFACTOR", N(D(a, 46)), "KD", N(D(a, 45))]);
                if (frames) words.AddRange(["SGRATIO", N(D(a, 47))]);
                if (!areas) words.AddRange(["CASE", I(a, 48) == 5 ? "ALL" : N(I(a, 48)), "E1", N(D(a, 49)), "E2", N(D(a, 50))]);
            }
            else
            {
                // Terrain 0, I, II, III, IV (field 89: 2 II, 3 III).
                if (I(a, 89) is < 0 or > 4) return;
                words.AddRange(["VB", N(D(a, 88)), "TERRAIN", Q(new[] { "0", "I", "II", "III", "IV" }[I(a, 89)]), "ORO", N(D(a, 90)), "K11", N(D(a, 91)), "CSCD", N(D(a, 92)), "RHO", N(D(a, 87))]);
            }
            Line([.. words]);
            if (!areas) Exposures(a, name);
        }

        /// <summary>Each exposure set of the diaphragms: its 1-based place and its angle (the set's first number).</summary>
        void Exposures(Value a, string name)
        {
            if (a.Items![27].Items is { } exposure && exposure.Count > 1)
                foreach (var (set, k) in (exposure[1].Items ?? []).Select((x, k) => (x, k)))
                    Line("WINDEXPOSURE", name, Q("SET"), Q((k + 1).ToString(CultureInfo.InvariantCulture)), "ANGLE", N(set.Items![0].Double));
        }

        void ShellUniformLoadSets()
        {
            Heading("SHELL UNIFORM LOAD SETS");
            foreach (var set in Records(s6, 1))
                foreach (var load in Records(set, 4))
                    Line("SHELLUNIFORMLOADSET", Q(set.Field("Name")!.Text), "LOADPAT", Q(Name(patterns, load.Field("LoadPattern")!.Number)), "VALUE", N(load.Field("Value")!.Double));
        }

        /// <summary>The mass sources: the sixth thing of section 1, except in ETABS 20.0, which keeps them inside its analysis
        /// model info (S_AnalysisModelInfo.19.14@4).</summary>
        List<Value> MassSources()
        {
            var item = s1.Items![5];
            if (item.Absent) return [.. s1.Items[4].Field("MassSources")?.Items ?? []];
            return item.Kind is Kind.List or Kind.ListNoFlag ? Records(s1, 5) : item.Class is not null ? [item] : [];
        }

        /// <summary>The mass source: elements, added mass and loads (fields 2 to 4), lateral, vertical and lumped at
        /// stories (8 to 10), default (11), move (12, not set in any file seen), then the patterns and their factors.</summary>
        void MassSource()
        {
            Heading("MASS SOURCE");
            var sources = MassSources();
            static string YesNo(long v) => Q(v != 0 ? "Yes" : "No");
            foreach (var m in sources)
            {
                var name = Q(m.Field("Name")!.Text);
                // A moved mass centroid gives its two ratios (fields 13 and 14), and only the default one says ISDEFAULT, as
                // ETABS 23.2's own text of tonight's E1-E5 (2026-12-14: CPM-MS3 MOVERATIOX 0.031 MOVERATIOY 0.047; E4's
                // MsSrc2 made default, MsSrc1 then without the word).
                var words = new List<string> { "MASSSOURCE", name, "INCLUDEELEMENTS", YesNo(I(m, 2)), "INCLUDEADDEDMASS", YesNo(I(m, 3)), "INCLUDELOADS", YesNo(I(m, 4)), "INCLUDEMOVE", YesNo(I(m, 12)) };
                if (I(m, 12) != 0) words.AddRange(["MOVERATIOX", N(D(m, 13)), "MOVERATIOY", N(D(m, 14))]);
                words.AddRange(["INCLUDELATERALMASS", YesNo(I(m, 8)), "INCLUDEVERTICALMASS", YesNo(I(m, 9)), "LUMPATSTORIES", YesNo(I(m, 10))]);
                if (I(m, 11) != 0) words.AddRange(["ISDEFAULT", YesNo(1)]);
                Line([.. words]);
                if (I(m, 4) == 0) continue;
                var which = List(m, 6);
                var factors = List(m, 7);
                for (var i = 0; i < which.Count && i < factors.Count; i++)
                    Line("MASSSOURCELOAD", name, Q(Name(patterns, which[i].Number)), N(factors[i].Double));
            }
        }

        /// <summary>Load cases, not the program's own. Type 1 linear static, 3 staged construction, 7 modal (Ritz when
        /// the next field is 1), 8 response spectrum. A load is a pattern (load type 1) or an acceleration (2: UX, UY, UZ
        /// for a modal case, U1, U2, U3 for a spectrum), with its function and scale factor.</summary>
        void LoadCases()
        {
            Heading("LOAD CASES");
            foreach (var c in Records(s6, 3).Where(c => !c.Field("Name")!.Text.StartsWith('~')))
            {
                var name = Q(c.Field("Name")!.Text);
                var type = c.Field("Type")!.Number;
                var loads = Records(c, 18);
                // The initial conditions: a case, or -1 for "PRESET" and 0 for "NONE" (a linear static case of an automatic
                // seismic or wind pattern, tables-a capture 2026-12-04).
                var init = I(c, 8) is var ic && ic > 0 ? Q(Name(cases, ic)) : Q(ic == 0 ? "NONE" : "PRESET");
                switch (type)
                {
                    case 1:
                        Line("LOADCASE", name, "TYPE", Q("Linear Static"), "INITCOND", init);
                        foreach (var l in loads.Where(l => l.Field("LoadType")!.Number == 1))
                            Line("LOADCASE", name, "LOADPAT", Q(Name(patterns, l.Field("LoadName")!.Number)), "SF", N(D(l, 18)));
                        break;
                    case 6:
                        // Eigen (00-base). SolutionControl holds MAXMODES (field 0), MINMODES (1), EIGENTOL (3), EIGENCUTOFF (4)
                        // and EIGENSHIFTFREQ (5): capture b7 sets them to 15, 2, 1E-08, 0.3 and 0.7 (table-reading thread
                        // 2026-12-04, ETABS 23.2).
                        Line("LOADCASE", name, "TYPE", Q("Modal - Eigen"), "INITCOND", init);
                        if (c.Items!.FirstOrDefault(v => v.Class == "SolutionControl") is { } eigen)
                            Line("LOADCASE", name, "MAXMODES", N(I(eigen, 0)), "MINMODES", N(I(eigen, 1)), "EIGENSHIFTFREQ", N(D(eigen, 5)), "EIGENCUTOFF", N(D(eigen, 4)), "EIGENTOL", N(D(eigen, 3)));
                        break;
                    case 7:
                        Line("LOADCASE", name, "TYPE", Q(I(c, 6) == 1 ? "Modal - Ritz" : "Modal - Eigen"), "INITCOND", init);
                        // On a load pattern too, as ETABS 23.2's own text says it (edits3/178-modal-Ritz-Dead).
                        foreach (var l in loads)
                            if (l.Field("LoadType")!.Number == 2) Line("LOADCASE", name, "ACCEL", Q(Word(["", "UX", "UY", "UZ"], l.Field("LoadName")!.Number)));
                            else if (l.Field("LoadType")!.Number == 1) Line("LOADCASE", name, "LOADPAT", Q(Name(patterns, l.Field("LoadName")!.Number)));
                        var control = c.Items!.FirstOrDefault(v => v.Class == "SolutionControl");
                        if (control is not null) Line("LOADCASE", name, "MAXMODES", N(control.Field("MaxModes")!.Number), "MINMODES", N(control.Field("MinModes")!.Number));
                        break;
                    case 8:
                        Line("LOADCASE", name, "TYPE", Q("Response Spectrum"), "MODALCASE", Q(Name(cases, I(c, 9))));
                        // The angle: a double from byte 3 of field 13 to the end of field 17, ANGLE after SF when not 0 (FS04's CPM-RSA, 30).
                        foreach (var l in loads.Where(l => l.Field("LoadType")!.Number == 2))
                            Line([.. new[] { "LOADCASE", name, "ACCEL", Q(Word(["", "U1", "U2", "U3"], l.Field("LoadName")!.Number)), "FUNC", Q(Name(functions, I(l, 5))), "SF", N(D(l, 18)) },
                                .. SpectrumAngle(l) is var angle && angle != 0 ? new[] { "ANGLE", N(angle) } : []]);
                        // How it is combined, in ETABS's own words, said when it is not CQC and SRSS (GP5, EdbEdits.CaseRecords.cs).
                        if (Records(c, 20).FirstOrDefault(v => v.Class == "ControlDisplacement") is { } combined)
                        {
                            if (I(combined, 9) is > 1 and var modes) Line("LOADCASE", name, "MODECOMBO", Q(Word(["", "CQC", "SRSS", "ABS", "GMC", "NRC10", "DoubleSum"], modes)));
                            if (I(combined, 7) is > 1 and var ways) Line("LOADCASE", name, "DIRCOMBO", Q(Word(["", "SRSS", "ABS", "CQC3"], ways)));
                        }
                        // The constant modal damping is field 25 (RSX of edits3/179: 0.03 there, the hysteretic record's 0.05 apart).
                        Line("LOADCASE", name, "MODALDAMPTYPE", Q("Constant"), "CONSTDAMP", N(D(c, 25)));
                        Line("LOADCASE", name, "ECCENRATIOTYPICAL", N(BitConverter.ToDouble(Bytes(c.Items![47], c.Items![48]), 4)));
                        break;
                    case 2:
                        // Nonlinear static, as ETABS 23.2's own .e2k of CPM-NLS and CPM-NLS2 (request 10, C01 and C05).
                        // A case Convert Combos to Nonlinear Cases made has no modal case (request 12, N01): no MODALCASE.
                        Line([.. new[] { "LOADCASE", name, "TYPE", Q("Nonlinear Static"), "INITCOND", I(c, 8) > 0 ? init : Q("NONE") },
                            .. I(c, 9) > 0 ? new[] { "MODALCASE", Q(Name(cases, I(c, 9))) } : [],
                            "MASSSOURCE", Q(MassSourceName(Text(c.Field("MassSourceGuid"))) ?? "Previous")]);
                        foreach (var l in loads.Where(l => l.Field("LoadType")!.Number == 1))
                            Line("LOADCASE", name, "LOADPAT", Q(Name(patterns, l.Field("LoadName")!.Number)), "SF", N(D(l, 18)));
                        if (c.Items![30] is { Class: "Nonlinearity" } nl && nl.Field("Type")!.Number is 256 or 512) Line("LOADCASE", name, "NLGEOMTYPE", Q(nl.Field("Type")!.Number == 512 ? "LargeDispl" : "PDelta"));
                        if (Records(c, 20).FirstOrDefault(v => v.Class == "ControlDisplacement") is { } monitor && monitor.Field("Point")!.Number is var at && at > 0 && at <= joints.Count)
                        {
                            var (mp, ms) = Where(joints[(int)at - 1]);
                            // Displacement control (GP10d, 50 mm): 2 in field 24 of the solution control, 1 for the full load, and the magnitude across
                            // fields 36 and 37, with which displacement after it (2 the monitored one, 1 the conjugate by ETABS's own API). Field 16 of
                            // the case, read until 2026-12-31, is 1 in every case: a case of the full load was shown and exported as displacement
                            // control of magnitude 0 (ETABS's own .e2k of S00001 says "Full").
                            var (byDisplacement, magnitude, monitored) = (false, 0.0, true);
                            if (c.Items!.FirstOrDefault(v => v.Class == "SolutionControl") is { Items.Count: > 37 } sc && (byDisplacement = I(sc, 24) == 2))
                                (magnitude, monitored) = (BitConverter.ToDouble(Bytes(sc.Items![36], sc.Items[37]), 4), Half(sc.Items[37], 4) != 1);
                            static int Half(Value v, int from) => v.Bytes is { Length: 8 } b ? BitConverter.ToInt32(b, from) : 0;
                            Line("LOADCASE", name, "LOADCONTROL", Q(byDisplacement ? "Displacement" : "Full"), "DISPLTYPE", Q(monitored ? "Monitored" : "Conjugate"), "MONITOREDDISPL", Q("Joint"), "DISPLMAG", N(magnitude),
                                "DOF", Q(Word(["", "U1", "U2", "U3", "R1", "R2", "R3"], monitor.Field("DOF")!.Number)), "JOINT", Q(mp), Q(ms));
                        }
                        if (c.Items!.FirstOrDefault(v => v.Class == "SolutionControl") is { Items.Count: > 48 } nls)
                        {
                            if (nls.Items![44].Bytes is { Length: >= 4 } rb ? BitConverter.ToInt32(rb, 0) == 0 : nls.Items[44].Number == 0) Line("LOADCASE", name, "RESULTSSAVED", Q("Final"));
                            if (I(nls, 48) == 1) Line("LOADCASE", name, "SOLUTIONSCHEME", Q("Iterative Events"), "MAXTOTALSTEPS", N(I(nls, 13)), "MAXNULLSTEPS", N(I(nls, 12)), "MAXEVENTSPERSTEP", N(I(nls, 47)));
                        }
                        break;
                    case 5:
                        // Hyperstatic (request 12, H01): the base case's place from 1 in field 10, support in field 11, scale in field 12.
                        // Springs is 0 and Restraints 1: SAFE 20.1's own Load Case Definitions - Hyperstatic table reads
                        // case-hyper.FDB (0) as Springs and case-hyper-restraints.FDB (1) as Restraints (Ehab, issue 784, 2026-12-15).
                        // Field 16, read as the support before, only says the program has saved the case once: SAFE turned it to 1 on
                        // every new case of ours, the Springs one too (safe20-not-proven-saved.FDB, Ehab 2026-12-23).
                        {
                            var support = c.Items![11].Number;
                            var word = support == 0 ? "Springs" : support == 1 && program.Trim() == "SAFE" ? "Restraints" : null;
                            Line("LOADCASE", name, "TYPE", Q("Hyperstatic"), "HYPERSTATICCASE", Q(Name(cases, I(c, 10))), "HYPERSTATICSUPPORT", Q(word ?? "Support" + N(support)), "HYPERSTATICSF", N(D(c, 12)));
                        }
                        break;
                    case 13:
                        // Buckling (request 10, C02).
                        Line("LOADCASE", name, "TYPE", Q("Buckling"), "INITCOND", init);
                        foreach (var l in loads.Where(l => l.Field("LoadType")!.Number == 1))
                            Line("LOADCASE", name, "LOADPAT", Q(Name(patterns, l.Field("LoadName")!.Number)), "SF", N(D(l, 18)));
                        if (c.Items!.FirstOrDefault(v => v.Class == "SolutionControl") is { } buckling)
                            Line("LOADCASE", name, "NUMBUCKLINGMODES", N(I(buckling, 7)), "EIGENTOL", N(buckling.Field("EigenTolerance")!.Double));
                        break;
                    case 9 or 10 or 11 or 12:
                        // The time histories: linear modal (request 10, C04), Nonlinear Modal (FNA), linear direct (W05) and
                        // nonlinear direct integration (GP3b, 2026-12-23; EdbEdits.CaseRecords.cs). ETABS writes the output steps
                        // line twice, around the damping. A direct integration case has no constant damping of its own ("None").
                        {
                            var onModes = type is 9 or 10;
                            string[] kind = ["LOADCASE", name, "TYPE", Q(type switch { 9 => "Linear Modal History", 10 => "Nonlinear Modal History (FNA)", 11 => "Linear Direct History", _ => "Nonlinear Direct History" })];
                            Line([.. kind, .. type != 9 ? new[] { "INITCOND", init } : [], .. onModes ? new[] { "MODALCASE", Q(Name(cases, I(c, 9))) } : []]);
                            foreach (var l in loads.Where(l => l.Field("LoadType")!.Number is 1 or 2))
                                Line([.. l.Field("LoadType")!.Number == 2 ? new[] { "LOADCASE", name, "ACCEL", Q(Word(["", "U1", "U2", "U3"], l.Field("LoadName")!.Number)) } : ["LOADCASE", name, "LOADPAT", Q(Name(patterns, l.Field("LoadName")!.Number))],
                                    "FUNC", Q(Name(functions, I(l, 5))), "SF", N(D(l, 18)), .. D(l, 19) != 0 ? new[] { "ARRIVALTIME", N(D(l, 19)) } : [], .. SpectrumAngle(l) is var turned && turned != 0 ? new[] { "ANGLE", N(turned) } : []]);
                            if (type == 12 && c.Items![30] is { Class: "Nonlinearity" } large && large.Field("Type")!.Number is 256 or 512) Line("LOADCASE", name, "NLGEOMTYPE", Q(large.Field("Type")!.Number == 512 ? "LargeDispl" : "PDelta"));
                            string[] steps = c.Items!.FirstOrDefault(v => v.Class == "SolutionControl") is { } history ? ["LOADCASE", name, "NUMBEROUTPUTSTEPS", N(I(history, 8)), "OUTPUTSTEPSIZE", N(D(history, 9))] : [];
                            if (steps.Length > 0) Line(steps);
                            if (onModes || I(c, 21) == 4) Line("LOADCASE", name, "MODALDAMPTYPE", Q("Constant"), "CONSTDAMP", N(D(c, 25)));
                            else Line("LOADCASE", name, "MODALDAMPTYPE", Q("None"));
                            if (type == 9 && steps.Length > 0) Line(steps);
                        }
                        break;
                    case 3:
                        Line("LOADCASE", name, "TYPE", Q("Nonlinear Static Staged Construction"), "INITCOND", I(c, 8) > 0 ? init : Q("NONE"),
                            "MASSSOURCE", Q(MassSourceName(Text(c.Field("MassSourceGuid"))) ?? "Previous"));
                        Stages(name, c);
                        StagedOptions(name, c);
                        break;
                    // The case ETABS makes with a Pattern Live - Auto pattern, in the words of its own .e2k (LC0, 2026-12-23).
                    case 4:
                        Line("LOADCASE", name, "TYPE", Q(ModelEdit.MultiStepStatic));
                        foreach (var l in loads.Where(l => l.Field("LoadType")!.Number == 1))
                            Line(["LOADCASE", name, "LOADPAT", Q(Name(patterns, l.Field("LoadName")!.Number)), .. D(l, 18) == 1 ? Array.Empty<string>() : ["SF", N(D(l, 18))]]);
                        break;
                    // SAFE's modal case with the modes ETABS found, which its File > Import of an ETABS floor makes and its form only shows (CSI's
                    // SAFE help, Load Cases): a load pattern for each mode, and the mode's own numbers in the case's ExternalMode records.
                    case 22:
                        Line("LOADCASE", name, "TYPE", Q(ExternalModal), "INITCOND", init);
                        if (c.Items!.FirstOrDefault(v => v.Class == "SolutionControl") is { } external) Line("LOADCASE", name, "MAXMODES", N(external.Field("MaxModes")!.Number), "MINMODES", N(external.Field("MinModes")!.Number));
                        foreach (var l in loads.Where(l => l.Field("LoadType")!.Number == 1))
                            Line("LOADCASE", name, "LOADPAT", Q(Name(patterns, l.Field("LoadName")!.Number)), "SF", N(D(l, 18)));
                        break;
                    default:
                        Line("LOADCASE", name, "TYPE", Q("Type" + type), "INITCOND", init);
                        break;
                }
            }
        }

        /// <summary>The stages of a staged construction case, kept in its displacement control record (Stage: a duration,
        /// the user's comment, whether it gives output, the name, then one list per operation field). Learnt from Model-C
        /// (saved by 19.1) and ao-2 (ETABS 23.2) against the program's own .e2k (Ahmed 2026-12-04): operation 1 adds
        /// structure and 4 loads objects; object type 9 is a story named 10000 + its place from the top, type 0 a group
        /// by its 1-based place in the group list ("All" first); load type 1 a load pattern. An operation, object or load
        /// kind not seen yet is left out rather than guessed (its line then shows as missing).</summary>
        List<string>? groupNames;

        void Stages(string name, Value c)
        {
            var control = c.Items!.Where(v => v.Kind == Kind.List && v.Items is { Count: > 0 } items && items[0].Class == "ControlDisplacement")
                .SelectMany(v => v.Items!).FirstOrDefault();
            if (control is null) return;
            foreach (var stage in Records(control, 5).Where(s => s.Class == "Stage"))
            {
                var stageName = Q(stage.Field("Name")!.Text);
                var head = new List<string> { "LOADCASE", name, "STAGE", stageName };
                if (D(stage, 0) != 0) head.AddRange(["DURATION", N(D(stage, 0))]);
                head.AddRange(["PROVIDEOUTPUT", Q(I(stage, 2) != 0 ? "Yes" : "No")]);
                if (stage.Items![1] is { Kind: Kind.Text, Text.Length: > 0 } comment) head.AddRange(["USERCOMMENT", Q(comment.Text)]);
                Line([.. head]);
                var (ops, kinds, objects, ages, loadTypes, loadNames, factors) = (List(stage, 5), List(stage, 6), List(stage, 7), List(stage, 8), List(stage, 9), List(stage, 10), List(stage, 11));
                for (var k = 0; k < ops.Count; k++)
                {
                    string[] target;
                    if (kinds[k].Number == 9 && objects[k].Number > 10000) target = ["OBJECTTYPE", Q("Story"), "OBJECTNAME", Q(Name(stories, objects[k].Number - 10000))];
                    else if (kinds[k].Number == 0) target = ["OBJECTTYPE", Q("Group"), "OBJECTNAME", Q(Name(groupNames ??= AllRecords(s7).Where(r => r.Class == "Group").Select(r => r.Field("Name")!.Text).ToList(), objects[k].Number))];
                    else continue;
                    var words = new List<string> { "LOADCASE", name, "STAGE", stageName, "OPERATION" };
                    switch (ops[k].Number)
                    {
                        case 1: Line([.. words, Q("Add Structure"), .. target, "AGE", N(ages[k].Double)]); break;
                        // 2 and 3 are SAP2000's own (SdbEdits.Stages.cs) and are written for SAFE only (EdbEdits.SafeCases.cs).
                        case 2 when program.Trim() == "SAFE": Line([.. words, Q("Remove Structure"), .. target]); break;
                        case 4 or 3 when loadTypes[k].Number == 1 && (ops[k].Number == 4 || program.Trim() == "SAFE"):
                            Line([.. words, Q(ops[k].Number == 4 ? "Load Objects" : "Load Objects If Added"), .. target, "LOADTYPE", Q("Load Pattern"), "LOADNAME", Q(Name(patterns, loadNames[k].Number)), "SF", N(factors[k].Double)]);
                            break;
                    }
                }
            }
        }

        /// <summary>Load combinations: type 0 linear add, 1 envelope; each load a case (kind 0) or a combination (1).
        /// The design a combination is for: per design kind a combination type (1 strength, 2 deflection, 4 construction; 64, 128 and 256 a slab's service checks and 512 crack width, TB of 2026-12-31); the kinds
        /// are DesignChoices.Combinations (5 steel connection by W30e, 1 steel and 3 composite column by ETABS's own .e2k beside its .EDB, 4 joist by DJST1). In the older record (Combo@8) the first of those numbers is not a
        /// design kind.</summary>
        void Combinations(bool autoOnly = false)
        {
            Heading("LOAD COMBINATIONS");
            var designs = Enumerable.Range(0, 9).Select(k => Array.Find(DesignChoices.Combinations, c => c.Place == k).Word ?? "").ToArray();
            foreach (var c in Records(s6, 5))
            {
                // A default design combination (Is Auto Yes, field 48 = 1) is not in ETABS 23.2's own .e2k (request 13, K06).
                if ((c.Items is { Count: > 53 } ci && ci[ComboAuto(c)].Number == 1) != autoOnly) continue;
                var name = Q(c.Field("Name")!.Text);
                var type = c.Field("Type")!.Number;
                var notes = Text(c.Field("Notes"));
                Line("COMBO", name, "TYPE", Q(type switch { 0 => "Linear Add", 1 => "Envelope", 2 => "Absolute Add", 3 => "SRSS", 4 => "Range Add", _ => "Type" + type }),
                    notes is null ? "" : "NOTES", notes is null ? "" : Q(notes));
                var first = c.Format == 8 ? 15 : 16;
                for (var k = c.Format == 8 ? 1 : 0; k < 9; k++)
                {
                    var kind = I(c, first + k);
                    // The mark at its place among the bytes before says it is picked: with a number and no mark ETABS shows no design use
                    // (TW1, 2026-12-31). ETABS 20.1's record has eight, none for the slab's.
                    if (kind == 0 || 7 + k < first && I(c, 7 + k) == 0) continue;
                    // One line with every use, as ETABS's own .e2k has them.
                    var uses = DesignChoices.Uses.Where(u => (kind & u.Number) != 0).Select(u => u.Use).ToList();
                    Line(["COMBO", name, "DESIGN", Q(designs[k].Length > 0 ? designs[k] : "Design" + k), .. (uses.Count > 0 ? uses : ["Type" + kind]).SelectMany(u => new[] { "COMBOTYPE", Q(u) })]);
                }
                foreach (var l in Records(c, 6))
                {
                    var combo = l.Field("Kind")!.Number == 1;
                    if (l.Field("Case")!.Number < 1) continue; // a part whose case or combination was deleted (NPY2's Y08, 2026-12-31): ETABS's text has no line for it
                    Line("COMBO", name, combo ? "LOADCOMBO" : "LOADCASE", Q(Name(combo ? combos : cases, l.Field("Case")!.Number)), "SF", N(l.Field("ScaleFactor")!.Double));
                }
            }
        }

        /// <summary>The name of the mass source with this GUID, or null when none has it (the case then takes the mass of
        /// the case before it: "Previous").</summary>
        string? MassSourceName(string? guid)
        {
            if (guid is null) return null;
            var sources = MassSources();
            return sources.FirstOrDefault(m => string.Equals(Text(m.Field("Guid")), guid, StringComparison.OrdinalIgnoreCase))?.Field("Name")!.Text;
        }

        static string Name(List<string> names, long index) => index >= 1 && index <= names.Count ? names[(int)index - 1] : "#" + index;

        /// <summary>Every record in a section's lists, at any depth of list.</summary>
        static IEnumerable<Value> AllRecords(Value v)
        {
            foreach (var item in v.Items ?? [])
            {
                if (item.Class is not null) yield return item;
                else if (item.Kind == Kind.List) foreach (var r in AllRecords(item)) yield return r;
            }
        }

        // ---- writing ----

        void Heading(string name) => text.Append("\r\n$ ").Append(name).Append("\r\n");

        void Line(params string[] words)
        {
            text.Append(' ');
            foreach (var w in words) { if (w.Length == 0) continue; text.Append(' ').Append(' ').Append(w); }
            text.Append("\r\n");
        }
    }

    internal const string Nothing = "~NothingString~";

    // ---- reading values ----

    /// <summary>The records of list <paramref name="field"/> of a section or record (none when the list is empty).</summary>
    internal static List<Value> Records(Value v, int field) => List(v, field).Where(r => r.Class is not null).ToList();
    internal static List<Value> List(Value v, int field) => v.Items![field].Items ?? [];
    internal static Value Record(Value v, int field) => v.Items![field];
    internal static long I(Value v, int field) => v.Items![field].Number;
    internal static double D(Value v, int field) => v.Items![field].Double;
    /// <summary>A text the program wrote, or null when it wrote none ("" or its own "nothing" mark).</summary>
    internal static string? Text(Value? v) => v is null || v.Bytes.Length == 0 || v.Text == Nothing ? null : v.Text;
    internal static string Word(string[] words, long index) => index >= 0 && index < words.Length && words[index].Length > 0 ? words[index] : index.ToString(CultureInfo.InvariantCulture);
    internal static string Q(string text) => E2kText.Quote(text);

    /// <summary>A number as the program writes it in its text file: the shortest text that reads back as the same
    /// double, never with a thousands separator or a decimal comma (whatever the PC's culture).</summary>
    internal static string N(double value)
    {
        if (value == 0) return "0";
        var text = value.ToString("R", CultureInfo.InvariantCulture);
        return text;
    }

    /// <summary>The bytes of whole-number fields as the file holds them (for a run of fields whose split is not the
    /// layout's: a byte then two whole numbers read as two whole numbers and a byte).</summary>
    internal static byte[] Bytes(params Value[] values)
    {
        using var stream = new MemoryStream();
        foreach (var v in values) RecordReader.Write(v, stream);
        return stream.ToArray();
    }
}
