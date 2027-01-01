using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public static partial class EdbModel
{
    /// <summary>Rows of the program's settings tables that its text file has no place for, read from the .edb itself, by
    /// table, keyed as the program's own tables are: SAPFire, cracking and design threads (the run record), the
    /// miscellaneous options and the graphic font sizes. Learnt from ETABS 23.2's edit series 3 (edits3, 105 to 112) and tables-b
    /// (b6), one changed setting per save, Ahmed 2026-12-04, and checked against ETABS's own table dump of Model-C, Model-A, ao-1,
    /// ao-2 and tables-a. A field only gets a value every capture has shown; the others are left out, not guessed.</summary>
    public static Dictionary<string, List<Dictionary<string, string>>> OptionRows(ProgramFile file)
    {
        var rows = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        if (file.Sections is not { Length: >= 2 }) return rows;
        var reader = new RecordReader(file.Data, RecordLayouts.For(file), RecordCoverage.FormatVersion(file));
        var s1 = reader.ReadSection(1, (int)file.Sections[0], (int)file.Sections[1]);
        var bars = file.Sections.Length > 2 ? BarNames(reader.ReadSection(2, (int)file.Sections[1], (int)file.Sections[2])) : null;
        foreach (var (table, row) in OptionRows(s1, bars)) { if (!rows.TryGetValue(table, out var list)) rows[table] = list = []; list.Add(row); }
        return rows;
    }

    /// <summary>What the .edb holds about its objects that ETABS's own .e2k does not write: each opening's diaphragm (the
    /// Shell record's "Diaphragm", a 1-based place in section 1's diaphragm names, 0 for None; Model-A's 42 on D1 and 9 on
    /// None, Model-C's 68 on their floors' diaphragms, as ETABS 23.2's "Area Assignments - Diaphragms" holds them) and
    /// each joint's own coordinates (the Joint record's X, Y and Z: Model-A's 2206 stands 0.7 mm off its point label, as
    /// ETABS's "Point Object Connectivity" holds it). Found with the reader thread, 2026-12-04.</summary>
    public static CsiTables.EtabsTableRows.FileFacts Facts(ProgramFile file)
    {
        var openings = new Dictionary<(string, string), string>();
        var joints = new Dictionary<(string, string), Model.Xyz>();
        var special = new HashSet<(string, string)>();
        var creep = new Dictionary<(string, string), string>();
        var facts = new CsiTables.EtabsTableRows.FileFacts(openings, joints) { Special = special, CreepRatios = creep };
        if (file.Sections is not { Length: >= 4 }) return facts;
        var reader = new RecordReader(file.Data, RecordLayouts.For(file), RecordCoverage.FormatVersion(file));
        Value Section(int n) => reader.ReadSection(n, (int)file.Sections[n - 1], n < file.Sections.Length ? (int)file.Sections[n] : file.Data.Length);
        var (s1, s3, s4) = (Section(1), Section(3), Section(4));
        if (s3.Items is not { Count: >= 4 } || s4.Items is not { Count: >= 3 }) return facts;
        static string Named(List<string> names, long oneBased) => oneBased >= 1 && oneBased <= names.Count ? names[(int)oneBased - 1] : "#" + oneBased;
        var diaphragms = Records(s1, 32).Select(r => r.Field("Name")!.Text).ToList();
        var stories = Records(s1, 33).FirstOrDefault() is { } tower
            ? List(tower, 10).Where(x => x.Class is not null && x.Field("Name")!.Text != Nothing).Select(x => x.Field("Name")!.Text).ToList() : [];
        var points = Records(s3, 0).Select(r => r.Field("Name")!.Text).ToList();
        var n = s3.Items.Count;
        List<List<string>> bays = [.. Enumerable.Range(n - 3, 3).Select(k => Records(s3, k).Select(r => r.Field("Name")!.Text).ToList())];
        var listOf = new Dictionary<long, int> { [1] = 0, [2] = 1, [4] = 2 };
        foreach (var sh in Records(s4, 2))
        {
            if (sh.Field("Opening")?.Number is not (not 0) || !listOf.TryGetValue(sh.Field("BayList")!.Number, out var list)) continue;
            var d = sh.Field("Diaphragm")!.Number;
            openings[(Named(bays[list], sh.Field("AreaBay")!.Number), Named(stories, sh.Field("Story")!.Number))] = d == 0 ? "None" : Named(diaphragms, d);
        }
        // A frame's rebar ratio for creep is its FrameRebarRatio record: field 5 is 1 for a ratio the user gave (field 22's
        // first double, 137b of series 3), 0 for "From Design" (Ahmed's run copy: all 734 columns and braces with one,
        // ETABS 23.2 table dump 2026-12-05; tables-a's columns have none and list none).
        List<List<string>> lineBays = [.. Enumerable.Range(1, 3).Select(k => Records(s3, k).Select(r => r.Field("Name")!.Text).ToList())];
        foreach (var f in Records(s4, 1))
        {
            if (f.Field("RebarRatio") is not { Class: "FrameRebarRatio" } r || r.Items is not { Count: > 22 } ri) continue;
            var list = (int)f.Field("Kind2")!.Number - 1;
            if (list is < 0 or > 2) continue;
            var key = (Named(lineBays[list], f.Field("LineBay")!.Number), Named(stories, f.Field("Story")!.Number));
            creep[key] = ri[5].Number == 1 && ri[22].Items is { Count: > 0 } ratios ? N(ratios[0].Double) : "";
        }
        foreach (var j in Records(s4, 0))
        {
            var key = (Named(points, j.Field("Number")!.Number), Named(stories, j.Field("Story")!.Number));
            joints[key] = new Model.Xyz(j.Field("X")!.Double, j.Field("Y")!.Double, j.Field("Z")!.Double);
            // Field 15 is 1 on a special joint (Ahmed's run copy: 4497, 4499, 4500 show IsSpecial Yes; ETABS 23.2, 2026-12-05).
            if (j.Items is { Count: > 15 } f && f[15].Items is null && f[15].Number == 1) special.Add(key);
        }
        return facts;
    }

    /// <summary>The names of the file's rebar sizes, in its order (section 2).</summary>
    public static List<string> BarNames(Value s2) => (s2.Field("Rebars")?.Items ?? []).Select(b => b.Field("Name")?.Text ?? "").ToList();

    /// <summary>The same rows from section 1 already read, the cracking bars by <paramref name="bars"/>, the file's rebar sizes.</summary>
    public static IEnumerable<(string Table, Dictionary<string, string> Row)> OptionRows(Value s1, IReadOnlyList<string>? bars = null)
    {
        if (s1.Items?.FirstOrDefault(v => v.Class == "RunArray") is { } run && RunBytes(run) is { Length: >= 189 } b)
        {
            // The solver is the whole number at byte 5 (0 Standard, 1 Advanced, 2 Multithreaded: edits3/108, tables-a), the
            // analysis process at 20 (0 Auto, 1 GUI Process, 2 Separate Process: tables-b b9, tables-a), the number of
            // parallel solvers at 24 (shown only for the multithreaded solver in a separate process: ao-1 holds 1 and b9,
            // multithreaded in the GUI process, holds 1 and shows none), the analysis threads at 166 and the largest file
            // size at 170 (b9: 500).
            var sapfire = new Dictionary<string, string>();
            var solver = BitConverter.ToInt32(b, 5);
            var process = BitConverter.ToInt32(b, 20);
            if (solver is >= 0 and <= 2) sapfire["SolverOpt"] = new[] { "Standard", "Advanced", "Multithreaded" }[solver];
            if (process is >= 0 and <= 2) sapfire["AnalysisPro"] = new[] { "Auto", "GUI Process", "Separate Process" }[process];
            if (sapfire.Count == 2) sapfire["NumParallel"] = solver == 2 && process == 2 ? N(BitConverter.ToInt32(b, 24)) : "";
            sapfire["NumAThreads"] = N(BitConverter.ToInt32(b, 166));
            sapfire["MaxFileSize"] = N(BitConverter.ToInt32(b, 170));
            yield return ("Analysis Options - SAPFire Options", sapfire);
            // Cracking: the reinforcement source is byte 121 (1 User and Designed, 2 Quick: b9), the top and bottom bar spacings
            // the doubles at 129 and 141 (b9: 200 and 250), shown only for Quick, and the smallest tension and compression
            // rebar ratios the doubles at 149 (edits3/106) and 157 (tables-a). The two bars are the whole numbers at 125 and 137, a
            // bar's place from 1 in the file's rebar sizes (b9: 6 and 8, its 16 and 20; 00-base 6 and 6, the form's own 16).
            var cracking = new Dictionary<string, string> { ["MinTenRat"] = N(BitConverter.ToDouble(b, 149)), ["MinCompRat"] = N(BitConverter.ToDouble(b, 157)) };
            if (b[121] is 1 or 2)
            {
                var quick = b[121] == 2;
                cracking["ReinfSource"] = quick ? "Quick" : "User and Designed";
                cracking["TopSpacing"] = quick ? N(BitConverter.ToDouble(b, 129)) : "";
                cracking["BotSpacing"] = quick ? N(BitConverter.ToDouble(b, 141)) : "";
                foreach (var (key, at) in new[] { ("TopBarSize", 125), ("BotBarSize", 137) })
                    if (!quick) cracking[key] = "";
                    else if (BitConverter.ToInt32(b, at) is var place && place >= 1 && place <= (bars?.Count ?? 0)) cracking[key] = bars![place - 1];
            }
            yield return ("Analysis Options - Cracking Analysis Options", cracking);
            // Design and response recovery: the design threads are the whole number at 174 (edits3/107), the recovery threads
            // at 178 (tables-b b6: 3 and 5). Memory-mapped files (0 Program Determined, 1 Yes, -1 No: b6, b10) and allow
            // model differences (b10: 1 Yes) are the whole number 10 bytes and the byte 6 bytes from the end: a 23.2 model's
            // run holds 192 bytes, with them at 182 and 186, and Model-C, first made in an older version, one byte fewer
            // before them (its 1 one place early, showing No).
            var recovery = new Dictionary<string, string> { ["NumDThreads"] = N(BitConverter.ToInt32(b, 174)), ["NumRThreads"] = N(BitConverter.ToInt32(b, 178)) };
            if (BitConverter.ToInt32(b, b.Length - 10) switch { 0 => "Program Determined", 1 => "Yes", -1 => "No", _ => null } is { } mapped) recovery["UseMMFiles"] = mapped;
            if (b[^6] is 0 or 1) recovery["AllowDiff"] = b[^6] == 1 ? "Yes" : "No";
            yield return ("Analysis Options - Design and Response Recovery Options", recovery);
        }
        string YesNo(long v) => v == 1 ? "Yes" : "No";
        // Miscellaneous options: field 17 is the crosshairs (edits3/110, tables-b b8); 3 the moments on the tension side and
        // the low byte of 18 the model explorer (Model-C against ao-1 and Model-A, and b8, where each differs). The rest
        // are left out: b8 flipped them all at once, and its animation sound shows Yes with the byte Model-C and Model-A
        // tie to it unchanged, so those options look to be the program's own, not the model's.
        if (s1.Items?.FirstOrDefault(v => v.Class == "MiscOptions") is { Items.Count: >= 19 } misc && misc.Items!.Take(19).All(v => v.Items is null))
            yield return ("Miscellaneous Options", new()
            {
                ["MomentTens"] = YesNo(misc.Items[3].Number), ["Crosshairs"] = YesNo(misc.Items[17].Number), ["ModelExp"] = YesNo(misc.Items[18].Number & 0xFF),
            });
        // Graphics, fields of the dimension record: 14 and 15 the largest and smallest font sizes (edits3/112, Model-C 3
        // and 6), 11 the smallest printer line thickness, 13 the auto zoom step and 16 the shrink factor (b8: 5, 15, 60).
        // b8's screen line thickness and on/off options are not in the file.
        if (s1.Items?.FirstOrDefault(v => v.Class == "DimensionData") is { Items.Count: >= 17 } dims)
            yield return ("Preferences - Graphics", new()
            {
                ["MaxFontSize"] = N(dims.Items![14].Number), ["MinFontSize"] = N(dims.Items[15].Number), ["MinPLineThick"] = N(dims.Items[11].Number),
                ["AutoZoomStep"] = N(dims.Items[13].Number), ["ShrinkFactor"] = N(dims.Items[16].Number),
            });
        foreach (var row in ColourRows(s1)) yield return row;
    }

    /// <summary>The colour a whole number stands for where ETABS 23.2's tables show a name for it: every name its colour
    /// tables of Model-C, Model-A, tables-a, b8, b14 and b15 showed, at the number the file held there (2026-12-04). Any
    /// other number is shown as the number.</summary>
    internal static readonly Dictionary<int, string> ColourNames = new()
    {
        [0] = "Black", [255] = "Red", [33023] = "Orange", [65280] = "Green", [65535] = "Yellow", [8421376] = "DarkCyan",
        [8421504] = "Gray8Dark", [9474192] = "Gray7", [10526880] = "Gray6", [11579568] = "Gray5", [12632256] = "Gray4",
        [13684944] = "Gray3", [14737632] = "Gray2", [15790320] = "Gray1Light", [16711680] = "Blue", [16711935] = "Magenta",
        [16776960] = "Cyan", [16777215] = "White",
    };

    /// <summary>"Options - Colors - Display" and "Options - Colors - Output", one row per device, from the four Colors,
    /// ContourColors and SteelColors records (one per device, in the order screen, screen grey scale, printer, colour
    /// printer). Where each field is was found by tables-b b14 and b15 (ETABS 23.2, Ahmed's PC 2026-12-04: every cell
    /// given its own number through ETABS's tables, then saved) and checked on the defaults of Model-C, Model-A, tables-a
    /// and b8. The places are byte offsets in the record as the file writes it.</summary>
    static IEnumerable<(string Table, Dictionary<string, string> Row)> ColourRows(Value s1)
    {
        byte[] Raw(Value v) { var m = new MemoryStream(); RecordReader.Write(v, m); return m.ToArray(); }
        var items = s1.Items ?? [];
        var colours = items.Where(v => v.Class == "Colors").Select(Raw).ToList();
        var steel = items.Where(v => v.Class == "SteelColors").Select(Raw).ToList();
        var contours = items.Where(v => v.Class == "ContourColors").Select(Raw).ToList();
        return ColourRows(colours, steel, contours);
    }

    /// <summary>The same rows from the records as the file writes them (their bytes, in file order).</summary>
    public static IEnumerable<(string Table, Dictionary<string, string> Row)> ColourRows(IReadOnlyList<byte[]> colours, IReadOnlyList<byte[]> steel, IReadOnlyList<byte[]> contours)
    {
        if (colours.Count != 4 || steel.Count != 4 || contours.Count != 12 || colours.Any(c => c.Length < 506)) yield break;
        static int I(byte[] b, int at) => BitConverter.ToInt32(b, at);
        static string D(byte[] b, int at) => N(BitConverter.ToDouble(b, at));
        static string C(int v) => ColourNames.TryGetValue(v, out var name) ? name : N(v);
        // Display (b14): the colours' places in the order of the table's columns, then the transparencies and darkness.
        int[] display = [342, 346, 350, 354, 161, 289, 470, 358, 362, 366, 370, 297, 301, 305, 309, 293, 313, 474, 321, 197, 201, 49, 502, 374, 382, 378, 386];
        string[] displayKeys = ["ColorColumns", "ColorBeams", "ColorBraces", "ColorLinks", "ColorSprings", "ColorTendons", "ColorSlabPanels", "ColorWalls", "ColorFloors",
            "ColorNullObjects", "ColorOpenings", "ColorColStripA", "ColorColStripB", "ColorMidStripA", "ColorMidStripB", "ColorStripEdge", "ColorOtherStripFill",
            "ColorSupportLines", "ColorDimLines", "ColorText", "ColorGridLines", "ColorBackground", "ColorUserMeshEdge", "ColorStlDesign", "ColorCompDesign",
            "ColorConcDesign", "ColorNoDesign"];
        (string Key, int At)[] shades = [("TransColumns", 398), ("TransBeams", 406), ("TransBraces", 414), ("TransFloors", 438), ("TransWalls", 430), ("TransLinks", 422), ("Darkness", 217)];
        foreach (var (device, at) in new[] { ("Screen", 0), ("Printer", 2), ("Color Printer", 3) })
        {
            var b = colours[at];
            var r = new Dictionary<string, string> { ["DeviceType"] = device };
            for (var i = 0; i < display.Length; i++) r[displayKeys[i]] = C(I(b, display[i]));
            foreach (var (key, place) in shades) r[key] = D(b, place);
            yield return ("Options - Colors - Display", r);
        }
        // Output (b15): the contour colours and their transparencies in the 15-colour contour records, the ratio values
        // and colours in the steel colour records, the hinge states and statuses in the 6- and 3-colour contour records
        // (the first of each after its list; a record of an older version, whose list is shorter, has no first and its
        // states are not the ones shown), the diagram fills in the colours record.
        var fifteen = contours.Where(c => I(c, 40) == 15).ToList();
        var states = contours.Where(c => I(c, 40) is 4 or 6).ToList();
        var statuses = contours.Where(c => I(c, 40) == 3).ToList();
        if (fifteen.Count != 4 || states.Count != 4 || statuses.Count != 4) yield break;
        string[] devices = ["Screen Classic", "Screen GrayScale", "Printer", "Color Printer"];
        for (var d = 0; d < 4; d++)
        {
            var r = new Dictionary<string, string> { ["DeviceType"] = devices[d] };
            var c = fifteen[d];
            for (var i = 0; i < 15; i++) r["Contour" + (i + 1)] = C(I(c, 44 + 4 * i));
            r["TransContours"] = D(c, 23);
            r["TransDiag"] = D(c, 31);
            var s = steel[d];
            var ratios = I(s, 67);
            if (ratios == 5)
            {
                for (var i = 0; i < 5; i++) r["Ratio" + (i + 1)] = C(I(s, 71 + 4 * i));
                r["RatioNotD"] = C(I(s, 91));
                for (var i = 1; i <= 4; i++) r["RatioVal" + i] = D(s, 26 + 8 * i);
            }
            var st = states[d];
            if (I(st, 40) == 6 && st.Length == 44 + 24 + 15)
            {
                r["HState1"] = C(I(st, 68));
                for (var i = 0; i < 4; i++) r["HState" + (i + 2)] = C(I(st, 44 + 4 * i));
            }
            var su = statuses[d];
            for (var i = 0; i < 3; i++) r["HStatus" + (i + 2)] = C(I(su, 44 + 4 * i));
            if (su.Length == 44 + 12 + 15) r["HStatus1"] = C(I(su, 56));
            var fills = colours[d];
            r["DFillPos"] = C(I(fills, 177)); r["DFillNeg"] = C(I(fills, 181)); r["DFillRange"] = C(I(fills, 185));
            yield return ("Options - Colors - Output", r);
        }
    }

    /// <summary>The run record's fields after its first two as the bytes the file holds; a model first made in an older
    /// version holds two texts where 23.2 holds a 0 byte for each, and they are counted as that byte.</summary>
    internal static byte[] RunBytes(Value run) =>
        Bytes([.. run.Items!.Skip(2).Select(v => v.Kind == Kind.Text ? new Value { Kind = Kind.Byte, Number = 0 } : v)]);

    sealed partial class Writer
    {
        /// <summary>The analysis options, kept in the run record (RunArray, in section 1). Learnt from ETABS 23.2's
        /// analysis-options capture (edb-older-versions/samples/analysis-options, ao-0 to ao-2, Ahmed 2026-12-04) against
        /// the text file ETABS saved with each: field 1 is the active degrees of freedom (UX UY UZ RX RY RZ, 1 = active);
        /// the fields after it are read as the bytes the file holds, since the layout's split of them is not the
        /// program's: byte 28 the floor mesh type (1 rectangular, 3 general), doubles at 48 and 56 the floor and wall
        /// largest mesh size, a double at 74 the P-delta tolerance, byte 82 the P-delta method (0 none, 1 non-iterative
        /// on mass, 2 iterative on loads) and byte 108 whether hinges are modelled in links. The P-delta load factors
        /// are the load patterns' own (LoadPattern PDeltaFactor). Values no capture has shown (a rectangular mesh that is
        /// not localized, another hinge damping option) are left out rather than guessed: their line then shows as missing.</summary>
        void AnalysisOptions()
        {
            if (s1.Items?.FirstOrDefault(v => v.Class == "RunArray") is not { } run) return;
            Heading("ANALYSIS OPTIONS");
            var dof = List(run, 1);
            string[] names = ["UX", "UY", "UZ", "RX", "RY", "RZ"];
            if (dof.Count == names.Length)
                Line("ACTIVEDOF", Q(string.Join(' ', names.Where((_, i) => dof[i].Number != 0))));
            // A model first made in an older version (Example01, ETABS 2016) holds two texts in this run where a model made
            // in 23.2 holds a 0 byte for each (reader thread, 2026-12-04): they are counted as that one byte, so the places
            // after them stay those of the program's own saves.
            var bytes = RunBytes(run);
            if (bytes.Length < 189) return;
            if (bytes[108] == 1) Line("MODELHINGESINLINKS", Q("Yes"), "HINGEDAMPINGOPTION", Q("KT"));
            else if (bytes[108] == 0) Line("MODELHINGESINLINKS", Q("No"));
            var tolerance = BitConverter.ToDouble(bytes, 74);
            switch (bytes[82])
            {
                case 0: Line("PDELTA", "METHOD", Q("NONE")); break;
                case 1: Line("PDELTA", "METHOD", Q("NONITERATIVE")); break;
                case 2:
                    Line("PDELTA", "METHOD", Q("ITERATIVE"), "TOL", N(tolerance));
                    foreach (var p in Records(s6, 0).Where(p => p.Field("PDeltaFactor")!.Double != 0))
                        Line("PDELTA", "LOAD", Q(p.Field("Name")!.Text), "FACTOR", N(p.Field("PDeltaFactor")!.Double));
                    break;
            }
            var (floor, wall) = (BitConverter.ToDouble(bytes, 48), BitConverter.ToDouble(bytes, 56));
            switch (bytes[28])
            {
                case 3: Line("AUTOMESHOPTIONS", "MESHTYPE", Q("GENERAL"), "FLOORMESHMAXSIZE", N(floor), "WALLMESHMAXSIZE", N(wall)); break;
                // Rectangular: whether floor meshing is localized and joints merged. Merging is byte 72 or byte 188 (Model-C
                // has both 0 with "No", ao-1 both 1 with "Yes"); localizing is the number at byte 36,
                // 6 for Yes and 0 for No (F05, 2026-12-31). Written only while the two agree. (Bytes 24 and 121, also 1 in each, are
                // the SAPFire parallel solvers and the cracking reinforcement source: tables-a and tables-b b9 hold 2.)
                case 1 when bytes[72] == bytes[188] && bytes[72] <= 1 && bytes[187] <= 1:
                    Line("AUTOMESHOPTIONS", "MESHTYPE", Q("RECTANGULAR"), "LOCALIZEDFLOORMESHING", Q(bytes[36] != 0 ? "Yes" : "No"), "FLOORMESHMERGEJOINTS", Q(bytes[72] == 1 ? "Yes" : "No"),
                        "FLOORMESHMAXSIZE", N(floor), "WALLMESHMAXSIZE", N(wall));
                    break;
            }
        }

        /// <summary>How a staged construction case saves results and is solved, kept in its SolutionControl. Learnt from
        /// ETABS 23.2's staged capture (pc-captures/etabs-tables-a, tables-a-SC-C: four cases differing only in these,
        /// Ahmed 2026-12-04) and checked on Model-C and ao-2: the whole number in the low bytes of field 44 is the
        /// results saved (0 end of the final stage, 1 end of each stage, 2 start and end of each stage), field 48 the
        /// scheme (1 iterative and events, the default; 0 events only), fields 13, 12 and 47 the largest total and null
        /// steps and events per step. A value no capture has shown (multiple states each stage, iterative only) leaves
        /// its line out rather than guessing it.</summary>
        void StagedOptions(string name, Value c)
        {
            if (c.Items!.FirstOrDefault(v => v.Class == "SolutionControl") is not { Items.Count: > 48 } control) return;
            var saved = control.Items![44].Bytes is { Length: >= 4 } b ? BitConverter.ToInt32(b, 0) : -1;
            string? results = saved switch { 0 => "FinalStageEnd", 1 => "EachStageEnd", 2 => "StartAndEndEachStage",
                // Two or more times in each stage (SAP2000's number): no text file shows its word, so SAFE's own row says it (EdbCaseMore).
                3 when program.Trim() == "SAFE" => "FinalStageEnd", _ => null };
            if (results is not null) Line("LOADCASE", name, "RESULTSSAVEDSTAGED", Q(results));
            string? scheme = I(control, 48) switch { 1 => "Iterative Events", 0 => "Events Only", _ => null };
            if (scheme is not null)
                Line("LOADCASE", name, "SOLUTIONSCHEME", Q(scheme), "MAXTOTALSTEPS", N(I(control, 13)), "MAXNULLSTEPS", N(I(control, 12)), "MAXEVENTSPERSTEP", N(I(control, 47)));
        }
    }
}
