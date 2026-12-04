using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public static partial class EdbModel
{
    /// <summary>Rows of the program's settings tables that its text file has no place for, read from the .edb itself, by
    /// table, keyed as the program's own tables are: SAPFire, cracking and design threads (the run record), the
    /// miscellaneous options and the graphic font sizes. Learnt from ETABS 23.2's edit series 3 (edits3, 105 to 112) and tables-b
    /// (b6), one changed setting per save, Ahmed 2026-12-04, and checked against ETABS's own table dump of A36-Part4, P0155, ao-1,
    /// ao-2 and tables-a. A field only gets a value every capture has shown; the others are left out, not guessed.</summary>
    public static Dictionary<string, List<Dictionary<string, string>>> OptionRows(ProgramFile file)
    {
        var rows = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        if (file.Sections is not { Length: >= 2 }) return rows;
        var reader = new RecordReader(file.Data, RecordLayouts.Shipped(file.Program), RecordCoverage.FormatVersion(file));
        var s1 = reader.ReadSection(1, (int)file.Sections[0], (int)file.Sections[1]);
        foreach (var (table, row) in OptionRows(s1)) rows[table] = [row];
        return rows;
    }

    /// <summary>The same rows from section 1 already read.</summary>
    public static IEnumerable<(string Table, Dictionary<string, string> Row)> OptionRows(Value s1)
    {
        if (s1.Items?.FirstOrDefault(v => v.Class == "RunArray") is { } run && RunBytes(run) is { Length: >= 189 } b)
        {
            // The solver is the whole number at byte 5 (0 Standard, 1 Advanced, 2 Multithreaded: edits3/108, tables-a), the
            // analysis process at 20 (0 Auto, 2 Separate Process: tables-a), the number of parallel solvers at 24 (shown
            // only for the multithreaded solver: ao-1 holds 1 and shows none) and the analysis threads at 166.
            var sapfire = new Dictionary<string, string>();
            if (BitConverter.ToInt32(b, 5) is var solver && solver is >= 0 and <= 2) sapfire["SolverOpt"] = new[] { "Standard", "Advanced", "Multithreaded" }[solver];
            if (BitConverter.ToInt32(b, 20) switch { 0 => "Auto", 2 => "Separate Process", _ => null } is { } process) sapfire["AnalysisPro"] = process;
            if (sapfire.ContainsKey("SolverOpt")) sapfire["NumParallel"] = solver == 2 ? N(BitConverter.ToInt32(b, 24)) : "";
            sapfire["NumAThreads"] = N(BitConverter.ToInt32(b, 166));
            yield return ("Analysis Options - SAPFire Options", sapfire);
            // The smallest tension and compression rebar ratios for cracking are the doubles at 149 (edits3/106) and 157 (tables-a).
            yield return ("Analysis Options - Cracking Analysis Options", new() { ["MinTenRat"] = N(BitConverter.ToDouble(b, 149)), ["MinCompRat"] = N(BitConverter.ToDouble(b, 157)) });
            // Design and response recovery: the design threads are the whole number at 174 (edits3/107), the recovery threads
            // at 178 and memory-mapped files byte 182 (0 Program Determined, 1 Yes: tables-b b6, 3 and 5 and Yes). Allow
            // model differences (b6 byte 186 Yes) is left out: A36-Part4, first made in an older version, holds 1 there
            // and shows No.
            var recovery = new Dictionary<string, string> { ["NumDThreads"] = N(BitConverter.ToInt32(b, 174)), ["NumRThreads"] = N(BitConverter.ToInt32(b, 178)) };
            if (b[182] switch { 0 => "Program Determined", 1 => "Yes", _ => null } is { } mapped) recovery["UseMMFiles"] = mapped;
            yield return ("Analysis Options - Design and Response Recovery Options", recovery);
        }
        string YesNo(long v) => v == 1 ? "Yes" : "No";
        // Miscellaneous options: field 17 is the crosshairs (edits3/110); 3 the moments on the tension side, 5 the animation
        // sound and the low byte of 18 the model explorer (A36-Part4 against ao-1 and P0155, where each differs).
        if (s1.Items?.FirstOrDefault(v => v.Class == "MiscOptions") is { Items.Count: >= 19 } misc && misc.Items!.Take(19).All(v => v.Items is null))
            yield return ("Miscellaneous Options", new()
            {
                ["MomentTens"] = YesNo(misc.Items[3].Number), ["AniSound"] = YesNo(misc.Items[5].Number),
                ["Crosshairs"] = YesNo(misc.Items[17].Number), ["ModelExp"] = YesNo(misc.Items[18].Number & 0xFF),
            });
        // Graphics: the largest and smallest font sizes are fields 14 (edits3/112) and 15 (A36-Part4 3 and 6) of the
        // dimension record.
        if (s1.Items?.FirstOrDefault(v => v.Class == "DimensionData") is { Items.Count: >= 16 } dims)
            yield return ("Preferences - Graphics", new() { ["MaxFontSize"] = N(dims.Items![14].Number), ["MinFontSize"] = N(dims.Items[15].Number) });
    }

    /// <summary>The run record's fields after its first two as the bytes the file holds; a model first made in an older
    /// version holds two texts where 23.2 holds a 0 byte for each, and they are counted as that byte.</summary>
    static byte[] RunBytes(Value run) =>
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
                // Rectangular: whether floor meshing is localized and joints merged. Merging is byte 72 or byte 188 (A36-Part4
                // has both 0 with "No", ao-1 both 1 with "Yes"); localizing is "Yes" in every file seen, with bytes 121 and
                // 187 both 1. Written only while those agree, until a capture tells them apart. (Byte 24, also 1 in each, is
                // the SAPFire number of parallel solvers: tables-a holds 2.)
                case 1 when bytes[72] == bytes[188] && bytes[72] <= 1 && bytes[121] == 1 && bytes[187] == 1:
                    Line("AUTOMESHOPTIONS", "MESHTYPE", Q("RECTANGULAR"), "LOCALIZEDFLOORMESHING", Q("Yes"), "FLOORMESHMERGEJOINTS", Q(bytes[72] == 1 ? "Yes" : "No"),
                        "FLOORMESHMAXSIZE", N(floor), "WALLMESHMAXSIZE", N(wall));
                    break;
            }
        }

        /// <summary>How a staged construction case saves results and is solved, kept in its SolutionControl. Learnt from
        /// ETABS 23.2's staged capture (pc-captures/etabs-tables-a, tables-a-SC-C: four cases differing only in these,
        /// Ahmed 2026-12-04) and checked on A36-Part4 and ao-2: the whole number in the low bytes of field 44 is the
        /// results saved (0 end of the final stage, 1 end of each stage, 2 start and end of each stage), field 48 the
        /// scheme (1 iterative and events, the default; 0 events only), fields 13, 12 and 47 the largest total and null
        /// steps and events per step. A value no capture has shown (multiple states each stage, iterative only) leaves
        /// its line out rather than guessing it.</summary>
        void StagedOptions(string name, Value c)
        {
            if (c.Items!.FirstOrDefault(v => v.Class == "SolutionControl") is not { Items.Count: > 48 } control) return;
            var saved = control.Items![44].Bytes is { Length: >= 4 } b ? BitConverter.ToInt32(b, 0) : -1;
            string? results = saved switch { 0 => "FinalStageEnd", 1 => "EachStageEnd", 2 => "StartAndEndEachStage", _ => null };
            if (results is not null) Line("LOADCASE", name, "RESULTSSAVEDSTAGED", Q(results));
            string? scheme = I(control, 48) switch { 1 => "Iterative Events", 0 => "Events Only", _ => null };
            if (scheme is not null)
                Line("LOADCASE", name, "SOLUTIONSCHEME", Q(scheme), "MAXTOTALSTEPS", N(I(control, 13)), "MAXNULLSTEPS", N(I(control, 12)), "MAXEVENTSPERSTEP", N(I(control, 47)));
        }
    }
}
