using System.Buffers.Binary;
using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

// The settings of a nonlinear static, history, response spectrum or buckling load case, and its loads: where a .SDB keeps each, for the reader
// and the writer both. Learnt from SAP2000 26.3's own saves V1 and V2 of the pile P01 (Ahmed's PC, 2026-12-22), in which every
// field of these cases' tables has a value of its own, beside S06 and S07 with SAP2000's defaults.
public sealed partial class SdbEdits
{
    /// <summary>One field of a load case's tables: the case types that have it, the block of the case's record that keeps it, the
    /// byte it starts at there, and how it is kept: 'd' a number, 'i' a whole number, 'b' a byte (with Yes and No unless
    /// <paramref name="Words"/> says what each number is).</summary>
    internal sealed record CaseField(int[] Types, string Table, string Field, string Block, int At, char Kind, params (int Number, string Word)[] Words);

    public const string ModalHistory = "CASE - MODAL HISTORY ", DirectHistory = "CASE - DIRECT HISTORY ", Spectrum = "CASE - RESPONSE SPECTRUM ", BucklingCase = "CASE - BUCKLING ",
        StaticCase = "CASE - STATIC ";
    const string LoadApplication = StaticCase + "2 - NONLINEAR LOAD APPLICATION", StaticNonlinear = StaticCase + "4 - NONLINEAR PARAMETERS";

    /// <summary>The fields in SAP2000's own order. In the load application block a place counts from <see cref="Disp"/>.</summary>
    internal static readonly CaseField[] CaseFields =
    [
        // A nonlinear static case (2), and what a staged one (16) and a nonlinear multi-step one (17, Z4 MSN) have of the same table: SAP2000 26.3's saves W5, W7 and W10 of
        // the pile P01 (2026-12-22), one setting changed in each of W10's eight cases.
        new([2], LoadApplication, "LoadApp", "SolutionControl", 141, 'i', (1, "Full Load"), (2, "Displ Ctrl")),
        new([2], LoadApplication, "DisplType", "SolutionControl", 177, 'i', (1, "Conjugate"), (2, "Monitored")),
        new([2], LoadApplication, "TargetDispl", "SolutionControl", 169, 'd'),
        new([2], LoadApplication, "MonitorDOF", "Monitor", 8, 'b', (1, "U1"), (2, "U2"), (3, "U3")),
        new([2], LoadApplication, "MonitorJt", "Monitor", 4, 'i'),
        new([2, 16, 17], StaticNonlinear, "GeoNonLin", "Nonlinearity", 1, 'b', (0, "None"), (1, "P-Delta"), (2, "Large Displ")),
        new([2, 17], StaticNonlinear, "ResultsSave", "SolutionControl", 145, 'b', (0, "Final State"), (1, "Multiple States")),
        new([2, 17], StaticNonlinear, "MinNumState", "SolutionControl", 146, 'i'),
        new([2, 17], StaticNonlinear, "MaxNumState", "SolutionControl", 150, 'i'),
        new([2, 17], StaticNonlinear, "PosIncOnly", "SolutionControl", 160, 'b'),
        new([2, 16, 17], StaticNonlinear, "MaxTotal", "SolutionControl", 76, 'i'),
        new([2, 16, 17], StaticNonlinear, "MaxNull", "SolutionControl", 72, 'i'),
        new([2, 16, 17], StaticNonlinear, "EvLumpTol", "SolutionControl", 96, 'd'),
        new([2, 16, 17], StaticNonlinear, "MaxEvPerStp", "SolutionControl", 233, 'i'),
        new([2, 16, 17], StaticNonlinear, "MaxIterCS", "SolutionControl", 112, 'i'),
        new([2, 16, 17], StaticNonlinear, "MaxIterNR", "SolutionControl", 116, 'i'),
        new([2, 16, 17], StaticNonlinear, "ItConvTol", "SolutionControl", 80, 'd'),
        // A staged case's results saved and time dependent materials (X5a and X5b of S08, 2026-12-22).
        new([16], StaticNonlinear, "StageSave", "SolutionControl", 221, 'b', (0, "End of Final Stage"), (1, "End of Each Stage"), (2, "Start and End of Each Stage"), (3, "Two or More Times In Each Stage")),
        new([16], StaticNonlinear, "StageMinIns", "SolutionControl", 225, 'i'),
        new([16], StaticNonlinear, "StageMinTD", "SolutionControl", 229, 'i'),
        new([16], StaticNonlinear, "TimeDepMat", "Nonlinearity", 0, 'b'),
        new([2, 16, 17], StaticNonlinear, "TFMaxIter", "TargetForce", 0, 'i'),
        new([2, 16, 17], StaticNonlinear, "TFTol", "TargetForce", 0, 'd'),
        new([2, 16, 17], StaticNonlinear, "TFAccelFact", "TargetForce", 0, 'd'),
        new([2, 16, 17], StaticNonlinear, "TFNoStop", "TargetForce", 0, 'b'),
        new([5, 6], ModalHistory + "1 - GENERAL", "HistoryType", "NonlinearDisp", 104, 'i', (1, "Transient"), (2, "Periodic")),
        new([5, 6], ModalHistory + "1 - GENERAL", "OutSteps", "SolutionControl", 44, 'i'),
        new([5, 6], ModalHistory + "1 - GENERAL", "StepSize", "SolutionControl", 48, 'd'),
        new([5, 6], ModalHistory + "1 - GENERAL", "ConstDamp", "NonlinearDisp", 92, 'd'),
        new([6], ModalHistory + "6 - NONLINEAR PARAMETERS", "PeriodStat", "SolutionControl", 181, 'd'),
        new([6], ModalHistory + "6 - NONLINEAR PARAMETERS", "DTMax", "SolutionControl", 56, 'd'),
        new([6], ModalHistory + "6 - NONLINEAR PARAMETERS", "DTMin", "SolutionControl", 64, 'd'),
        new([6], ModalHistory + "6 - NONLINEAR PARAMETERS", "FConvTol", "SolutionControl", 189, 'd'),
        new([6], ModalHistory + "6 - NONLINEAR PARAMETERS", "EConvTol", "SolutionControl", 197, 'd'),
        new([6], ModalHistory + "6 - NONLINEAR PARAMETERS", "ForceItMax", "SolutionControl", 213, 'i'),
        new([6], ModalHistory + "6 - NONLINEAR PARAMETERS", "ForceItMin", "SolutionControl", 217, 'i'),
        new([6], ModalHistory + "6 - NONLINEAR PARAMETERS", "ConvFactor", "SolutionControl", 205, 'd'),
        new([7, 8], DirectHistory + "1 - GENERAL", "OutSteps", "SolutionControl", 44, 'i'),
        new([7, 8], DirectHistory + "1 - GENERAL", "StepSize", "SolutionControl", 48, 'd'),
        // The additional modal damping, in the places of a modal history's own (CaseDamping.Additional).
        new([7, 8], DirectHistory + "1 - GENERAL", "MDampType", "NonlinearDisp", DampingKind + Disp, 'i', (0, "None"), (4, "Constant"), (6, "Interpolated"), (1, "Proportional"), (2, "Proportional"), (3, "Proportional")),
        new([7, 8], DirectHistory + "1 - GENERAL", "MConstDamp", "NonlinearDisp", 92, 'd'),
        new([7, 8], DirectHistory + "1 - GENERAL", "MaxModFreq", "NonlinearDisp", 84, 'd'),
        new([7, 8], DirectHistory + "4 - INTEGRATION PARAMETERS", "IntMethod", "Integration", 0, 'i', (1, "Newmark"), (2, "Wilson"), (3, "Collocation"), (4, "HilberHughesTaylor"), (5, "ChungHulbert")),
        new([7, 8], DirectHistory + "4 - INTEGRATION PARAMETERS", "Gamma", "Integration", 52, 'd'),
        new([7, 8], DirectHistory + "4 - INTEGRATION PARAMETERS", "Beta", "Integration", 60, 'd'),
        new([7, 8], DirectHistory + "4 - INTEGRATION PARAMETERS", "Alpha", "Integration", 68, 'd'),
        new([7, 8], DirectHistory + "4 - INTEGRATION PARAMETERS", "AlphaM", "Integration", 100, 'd'),
        new([7, 8], DirectHistory + "4 - INTEGRATION PARAMETERS", "Theta", "Integration", 20, 'd'),
        new([8], DirectHistory + "5 - NONLINEAR PARAMETERS", "GeoNonLin", "Nonlinearity", 1, 'b', (0, "None"), (1, "P-Delta"), (2, "Large Displ")),
        new([8], DirectHistory + "5 - NONLINEAR PARAMETERS", "DTMax", "SolutionControl", 56, 'd'),
        new([8], DirectHistory + "5 - NONLINEAR PARAMETERS", "DTMin", "SolutionControl", 64, 'd'),
        new([8], DirectHistory + "5 - NONLINEAR PARAMETERS", "EvLumpTol", "SolutionControl", 96, 'd'),
        new([8], DirectHistory + "5 - NONLINEAR PARAMETERS", "MaxEvPerStp", "SolutionControl", 233, 'i'),
        new([8], DirectHistory + "5 - NONLINEAR PARAMETERS", "MaxIterCS", "SolutionControl", 112, 'i'),
        new([8], DirectHistory + "5 - NONLINEAR PARAMETERS", "MaxIterNR", "SolutionControl", 116, 'i'),
        new([8], DirectHistory + "5 - NONLINEAR PARAMETERS", "ItConvTol", "SolutionControl", 80, 'd'),
        new([8], DirectHistory + "5 - NONLINEAR PARAMETERS", "UseLineSrch", "SolutionControl", 238, 'b'),
        new([8], DirectHistory + "5 - NONLINEAR PARAMETERS", "LSPerIter", "SolutionControl", 121, 'i'),
        new([8], DirectHistory + "5 - NONLINEAR PARAMETERS", "LSTol", "SolutionControl", 125, 'd'),
        new([8], DirectHistory + "5 - NONLINEAR PARAMETERS", "LSStepFact", "SolutionControl", 133, 'd'),
        new([4], Spectrum + "1 - GENERAL", "ModalCombo", "NonlinearDisp", 43, 'i', (1, "CQC"), (2, "SRSS"), (3, "ABS"), (4, "GMC"), (5, "10 Percent"), (6, "Double Sum")),
        new([4], Spectrum + "1 - GENERAL", "GMCf1", "NonlinearDisp", 51, 'd'),
        new([4], Spectrum + "1 - GENERAL", "GMCf2", "NonlinearDisp", 59, 'd'),
        new([4], Spectrum + "1 - GENERAL", "PerRigid", "NonlinearDisp", 47, 'i', (1, "SRSS"), (2, "ABS")),
        new([4], Spectrum + "1 - GENERAL", "td", "NonlinearDisp", 67, 'd'),
        new([4], Spectrum + "1 - GENERAL", "DirCombo", "NonlinearDisp", 31, 'b', (1, "SRSS"), (2, "ABS"), (3, "CQC3")),
        new([4], Spectrum + "1 - GENERAL", "ABSSF", "NonlinearDisp", 35, 'd'),
        new([4], Spectrum + "1 - GENERAL", "ConstDamp", "NonlinearDisp", 92, 'd'),
        new([4], Spectrum + "1 - GENERAL", "EccenRatio", "HystereticDamping", 55, 'd'),
        new([10], BucklingCase + "1 - GENERAL", "NumBuckMode", "SolutionControl", 40, 'i'),
        new([10], BucklingCase + "1 - GENERAL", "EigenTol", "SolutionControl", 12, 'd'),
    ];

    /// <summary>The fields SAP2000 keeps no choice for in any save: what its export says of every such case.</summary>
    internal static readonly (int[] Types, string Table, string Field, string Value)[] CaseWords =
    [
        ([8], DirectHistory + "5 - NONLINEAR PARAMETERS", "SolScheme", "Iterative Events"),
        ([2, 16, 17], StaticNonlinear, "SolScheme", "Iterative Events"),
    ];

    /// <summary>The raw bytes of a case's block, null when the record has another shape.</summary>
    public static Value? CaseBlock(Value loadCase, string block) => block == "NonlinearDisp"
        ? loadCase.Field(block)?.Items is [{ Items: [{ Kind: Kind.Raw }, .., { Kind: Kind.Raw } disp] }] ? disp : null
        : block == "Monitor" ? loadCase.Field("NonlinearDisp")?.Items is [{ Items: [{ Kind: Kind.Raw } monitor, ..] }] ? monitor : null
        : loadCase.Field(block)?.Items is [{ Kind: Kind.Raw } raw] ? raw : null;

    /// <summary>The objects a case takes away and how many (NumRemoved, Removed), null in a file from before SAP2000 21, which has none.
    /// They are a group of their own since the older versions are read (2026-12-30), so the block after them is the last one, not
    /// the sixth: counting to six left every response spectrum's and history's own settings out in 0.4.129 and 0.4.130.</summary>
    public static (Value Count, Value List)? RemovedObjects(Value loadCase)
    {
        if (loadCase.Field("NonlinearDisp")?.Items is not [{ Items: { } parts }]) return null;
        var all = parts.SelectMany(p => p.Kind == Kind.Group ? p.Items ?? [] : [p]).ToList();
        return all.Find(p => p.Name == "NumRemoved") is { } count && all.Find(p => p.Name == "Removed") is { } list ? (count, list) : null;
    }

    /// <summary>Where each time integration method keeps its own numbers: Newmark's at 4 and 12 and Hilber-Hughes-Taylor's from 52 were
    /// changed in W1; every save has the others' defaults between and after them (theta 1; 0.5, 1/6, 1; 0.5, 0.25, 0, 0), in the order of
    /// CSI's own list of methods, so theirs are read from that and are not proven (Ahmed 2026-12-23: try what has no save).</summary>
    static readonly Dictionary<(int Method, string Field), int> IntegrationPlaces = new()
    {
        [(1, "Gamma")] = 4, [(1, "Beta")] = 12, [(2, "Theta")] = 20, [(3, "Gamma")] = 28, [(3, "Beta")] = 36, [(3, "Theta")] = 44,
        [(4, "Gamma")] = 52, [(4, "Beta")] = 60, [(4, "Alpha")] = 68, [(5, "Gamma")] = 76, [(5, "Beta")] = 84, [(5, "Alpha")] = 92, [(5, "AlphaM")] = 100,
    };

    /// <summary>Choices no save has shown, by field and SAP2000's word.</summary>
    static readonly (string Field, string Word)[] CaseWordsNotProven = [];

    static int Place(CaseField f) => f.Block == "NonlinearDisp" ? f.At - Disp : f.At;
    static int Size(CaseField f) => f.Kind switch { 'd' => 8, 'i' => 4, _ => 1 };

    /// <summary>What the file says of a field, in SAP2000's own words; null when SAP2000's export leaves the field out of this
    /// case's row (V1, V2): the rigid response of an absolute combination, td of any but a double sum, the absolute factor of
    /// any but ABS, Newmark's alpha, and the line search's numbers when it is off.</summary>
    internal static string? CaseValue(Value loadCase, CaseField f)
    {
        // The target force settings have names of their own in the record.
        if (f.Block == "TargetForce")
            return loadCase.Field(f.Block)?.Field(f.Field) is not { } own ? null : f.Kind == 'd' ? Say(own.Double) : f.Kind == 'b' ? own.Number != 0 ? "Yes" : "No" : own.Number.ToString(CultureInfo.InvariantCulture);
        if (CaseBlock(loadCase, f.Block) is not { } block || block.Bytes.Length < Place(f) + Size(f)) return null;
        int Whole(string field) => CaseFields.First(x => x.Field == field && x.Types.Contains((int)loadCase.Field("Type")!.Number)) is var o && CaseBlock(loadCase, o.Block) is { } b && b.Bytes.Length >= Place(o) + Size(o)
            ? o.Kind == 'i' ? BitConverter.ToInt32(b.Bytes, Place(o)) : b.Bytes[Place(o)] : 0;
        if (f.Field is "GMCf1" or "GMCf2" or "PerRigid" && Whole("ModalCombo") == 3 || f.Field == "td" && Whole("ModalCombo") != 6 || f.Field == "ABSSF" && Whole("DirCombo") != 2
            || f.Field is "DisplType" or "TargetDispl" && Whole("LoadApp") != 2 || f.Field is "MinNumState" or "MaxNumState" or "PosIncOnly" && Whole("ResultsSave") == 0
            || f.Field is "LSPerIter" or "LSTol" or "LSStepFact" && Whole("UseLineSrch") == 0) return null;
        if (f.Block == "Integration" && f.Field != "IntMethod")
            return IntegrationPlaces.TryGetValue((Whole("IntMethod"), f.Field), out var own1) && block.Bytes.Length >= own1 + 8 ? Say(BitConverter.ToDouble(block.Bytes, own1)) : null;
        if (f.Field is "MDampType" or "MConstDamp" or "MaxModFreq" && (Whole("MDampType") is var added && added == 0 || f.Field == "MConstDamp" && added != 4 || f.Field == "MaxModFreq" && block.Bytes[Place(f) - 1] == 0)) return null;
        if (f.Field == "ConstDamp" && CaseBlock(loadCase, "NonlinearDisp")!.Bytes is var kind && BitConverter.ToInt32(kind, DampingKind) != 4) return null;
        if (f.Kind == 'd') return Say(BitConverter.ToDouble(block.Bytes, Place(f)));
        var n = f.Kind == 'i' ? BitConverter.ToInt32(block.Bytes, Place(f)) : block.Bytes[Place(f)];
        if (f.Words.Length > 0) return f.Words.FirstOrDefault(w => w.Number == n).Word;
        return f.Kind == 'i' ? n.ToString(CultureInfo.InvariantCulture) : n != 0 ? "Yes" : "No";
        static string Say(double v) => v.ToString("R", CultureInfo.InvariantCulture);
    }

    /// <summary>Sets fields of a history, response spectrum or buckling case, by SAP2000's table and field name and in its words
    /// (V1, V2). A field no save shows, or a value of another kind, is refused by name.</summary>
    public void SetCaseSettings(string name, IReadOnlyList<(string Table, string Field, string Value)> values)
    {
        Unlocked();
        var c = List("LoadCases").Find(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no load case {name}.");
        var type = (int)c.Field("Type")!.Number;
        // A choice first: whether the numbers that go with it are in use depends on it.
        foreach (var (table, field, value) in values.OrderBy(v => v.Field is "IntMethod" or "ModalCombo" or "DirCombo" or "UseLineSrch" or "LoadApp" or "ResultsSave" or "MDampType" ? 0 : 1))
        {
            Exception No() => Refused($"load case {name} with {field} {value}");
            if (CaseWords.Any(w => w.Types.Contains(type) && w.Table.Equals(table, StringComparison.OrdinalIgnoreCase) && w.Field == field && w.Value.Equals(value, StringComparison.OrdinalIgnoreCase))) continue;
            var f = CaseFields.FirstOrDefault(x => x.Types.Contains(type) && x.Table.Equals(table, StringComparison.OrdinalIgnoreCase) && x.Field == field) ?? throw No();
            if (SameSetting(CaseValue(c, f), value)) continue;
            if (f.Block == "TargetForce")
            {
                var own = c.Field(f.Block)?.Field(f.Field) ?? throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
                if (f.Kind == 'd' && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var real)) SetDouble(own, real);
                else if (f.Kind == 'i' && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole)) own.Number = whole;
                else if (f.Kind == 'b' && value.ToUpperInvariant() is "YES" or "NO") own.Number = value.Equals("Yes", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                else throw No();
                continue;
            }
            var block = CaseBlock(c, f.Block);
            if (block is null || block.Bytes.Length < Place(f) + Size(f)) throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
            block.Bytes = (byte[])block.Bytes.Clone();
            var integration = f.Block == "Integration" && f.Field != "IntMethod";
            if (integration && !IntegrationPlaces.ContainsKey((BitConverter.ToInt32(block.Bytes, 0), f.Field))) throw No();
            var at = block.Bytes.AsSpan(integration ? IntegrationPlaces[(BitConverter.ToInt32(block.Bytes, 0), f.Field)] : Place(f));
            if (CaseWordsNotProven.Any(w => w.Field == field && w.Word.Equals(value, StringComparison.OrdinalIgnoreCase))) NotProven($"load case {name}: {field} {value}");
            // SAP2000 keeps a nonlinear modal history transient whatever it is given (V1).
            if (field == "HistoryType" && type == 6 && !value.Equals("Transient", StringComparison.OrdinalIgnoreCase)) throw No();
            if (f.Kind == 'd')
            {
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) throw No();
                // The byte before the highest modal frequency says whether there is one; 0 for none.
                if (field == "MaxModFreq") { block.Bytes[Place(f) - 1] = (byte)(d > 0 ? 1 : 0); if (d <= 0) continue; }
                BinaryPrimitives.WriteDoubleLittleEndian(at, d);
                // The event lumping tolerance and the convergence tolerance each stand twice, side by side (V1 CPM-NLD).
                if (field is "EvLumpTol" or "ItConvTol") BinaryPrimitives.WriteDoubleLittleEndian(at[8..], d);
                continue;
            }
            int n;
            // The monitored joint is kept by its place, from 1.
            if (field == "MonitorJt")
            {
                n = List("Points").FindIndex(x => x.Field("Name")?.Text == value) + 1;
                if (n == 0) throw new InvalidDataException($"The model has no joint {value} for load case {name} to monitor.");
            }
            else if (f.Words.Length > 0) n = f.Words.FirstOrDefault(w => w.Word.Equals(value, StringComparison.OrdinalIgnoreCase)) is { Word: not null } w ? w.Number : throw No();
            else if (f.Kind == 'b') n = value.ToUpperInvariant() switch { "YES" => 1, "NO" => 0, _ => throw No() };
            else if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) throw No();
            if (f.Kind == 'i') BinaryPrimitives.WriteInt32LittleEndian(at, n); else at[0] = (byte)n;
            // With no additional modal damping a direct history names no modal case.
            if (field == "MDampType" && n == 0 && c.Items![6] is { Kind: Kind.Raw, Bytes.Length: 13 } six) { six.Bytes = (byte[])six.Bytes.Clone(); BinaryPrimitives.WriteInt32LittleEndian(six.Bytes.AsSpan(4), 0); }
            // Several states saved: five bytes beside the choice go with it (W10's NC and ND, W5's NL1).
            if (field == "ResultsSave") foreach (var beside in new[] { 154, 155, 156, 158, 159 }) block.Bytes[beside] = (byte)n;
            // SAP2000 keeps an absolute direction factor of 1 for the combinations that use none (P16a, S07).
            if (field == "DirCombo" && n != 2) BinaryPrimitives.WriteDoubleLittleEndian(block.Bytes.AsSpan(35 - Disp), 1);
        }
    }

    internal static bool SameSetting(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase)
        || double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) <= 1e-12 * Math.Max(Math.Abs(x), Math.Abs(y));

    /// <summary>One load of a history or response spectrum case: a load pattern, or a ground acceleration (U1, U2 or U3) at an
    /// angle, with its function, scale, time factor and arrival time (a spectrum has neither of the last two).</summary>
    public sealed record TimedLoad(bool Accel, string Name, string Function, double Factor, double TimeFactor = 1, double Arrival = 0, double Angle = 0, string System = "GLOBAL");

    /// <summary>The ways a ground acceleration can go, numbered from 1; R1 to R3 are rotations (C1k RS-ROT, 2026-12-23).</summary>
    internal static readonly string[] AccelWays = ["U1", "U2", "U3", "R1", "R2", "R3"];

    /// <summary>The loads of a history (types 5 to 8) or response spectrum case (4), in place of those it has: patterns and ground
    /// accelerations in one case, each with its angle, time factor and arrival time (V1 ACC-LMH, ACC-FNA and ACC-NLD, CPM-LD).</summary>
    public void SetTimedLoads(string name, IReadOnlyList<TimedLoad> loads)
    {
        Unlocked();
        if (loads.Count == 0) throw new ArgumentException("A case needs at least one load.");
        var c = List("LoadCases").Find(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no load case {name}.");
        var history = c.Field("Type")!.Number is >= 5 and <= 8;
        if (!history && c.Field("Type")!.Number != 4) throw Refused($"timed loads in load case {name}, which is no history or response spectrum");
        List<Value> functions = List("Functions"), patterns = List("LoadPatterns");
        var list = c.Field("Loads")!;
        if (list.Items is not [{ Items: [{ Kind: Kind.Int32 }, _, _, { Kind: Kind.Double, Bytes.Length: 8 } or { Kind: Kind.Raw, Bytes.Length: 8 }, { Kind: Kind.Int32 }, _, { Kind: Kind.Double }, _, { Kind: Kind.Raw, Bytes.Length: 49 }] } first, ..])
            throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        // A spectrum's patterns are its Displacement Inertia Loading, one choice for the whole case (DIL2, 2026-12-23).
        var displaced = !history && !loads[0].Accel;
        if (!history && loads.Any(l => l.Accel == displaced)) throw Refused($"response spectrum case {name} with accelerations and load patterns together, which SAP2000's form does not offer");
        var items = new List<Value>();
        foreach (var l in loads)
        {
            var place = l.Accel ? Array.IndexOf(AccelWays, l.Name.ToUpperInvariant()) is >= 0 and var way ? way + 1 : throw Refused($"load case {name} with an acceleration {l.Name}")
                : patterns.FindIndex(x => x.Field("Name")?.Text == l.Name) + 1;
            if (place == 0) throw new InvalidDataException($"The model has no load pattern {l.Name}.");
            var function = functions.FindIndex(x => x.Field("Name")?.Text == l.Function) + 1;
            if (function == 0) throw new InvalidDataException($"The model has no function {l.Function}.");
            var e = Clone(first);
            e.Field("LoadType")!.Number = l.Accel ? 2 : displaced ? 5 : 1;
            e.Field("LoadPattern")!.Number = place;
            SetDouble(e.Field("ScaleFactor")!, l.Factor);
            SetDouble(e.Items![6], l.Accel ? l.Angle : 0);
            // The coordinate system by place (C1k RS-SYS and RS-TWO); shown for a spectrum's accelerations only.
            e.Items[5].Number = l.Accel ? LoadSystem(4, l.System) : 1;
            if (history && l.Accel && (place > 3 || !IsGlobal(l.System))) NotProven($"load case {name}: {l.Name} of a history{(IsGlobal(l.System) ? "" : " in " + l.System)}");
            var twelve = new byte[12];
            BinaryPrimitives.WriteInt32LittleEndian(twelve, function);
            var last = new byte[49];
            if (history)
            {
                BinaryPrimitives.WriteDoubleLittleEndian(twelve.AsSpan(4), l.TimeFactor);
                BinaryPrimitives.WriteDoubleLittleEndian(last, l.Arrival);
            }
            if (displaced) for (var at = 33; at < 49; at += 4) BinaryPrimitives.WriteInt32LittleEndian(last.AsSpan(at), 1);
            e.Items[3].Bytes = twelve[..8];
            e.Items[4].Number = BinaryPrimitives.ReadInt32LittleEndian(twelve.AsSpan(8));
            e.Items[8].Bytes = last;
            items.Add(e);
        }
        list.Items = items;
        c.Field("NumLoads")!.Number = items.Count;
        Count(list);
        if (!history) Displaced(c, name, displaced);
    }

    /// <summary>A response spectrum case's choice of Standard - Acceleration Loading (1) or Advanced - Displacement Inertia Loading
    /// (2), as SAP2000 26.3 saved it from its own form (DIL0 and DIL2, Ahmed's PC, 2026-12-23). The 60 the case's nonlinear
    /// record starts with is gone in that save too.</summary>
    static void Displaced(Value c, string name, bool on)
    {
        var block = c.Field("HystereticDamping")?.Items is { Count: > 0 } h && h[0] is { Kind: Kind.Raw, Bytes.Length: 142 } b ? b : null;
        if (block is null || BinaryPrimitives.ReadInt32LittleEndian(block.Bytes.AsSpan(31)) is not (1 or 2))
        {
            if (on) throw Refused($"Displacement Inertia Loading in {name}, whose settings are not as the save showed");
            return;
        }
        if (BinaryPrimitives.ReadInt32LittleEndian(block.Bytes.AsSpan(31)) == (on ? 2 : 1)) return;
        block.Bytes = (byte[])block.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(block.Bytes.AsSpan(31), on ? 2 : 1);
        if (on && CaseBlock(c, "NonlinearDisp") is { Bytes.Length: 78 } n && BinaryPrimitives.ReadDoubleLittleEndian(n.Bytes.AsSpan(37)) == 60)
        {
            n.Bytes = (byte[])n.Bytes.Clone();
            n.Bytes.AsSpan(37, 8).Clear();
        }
    }

    /// <summary>Whether a response spectrum case's load row is a load pattern of its Displacement Inertia Loading. SAP2000 writes no
    /// LoadType on these rows: a pattern's has LoadSF, an acceleration's TransAccSF or RotAccSF (DIL2.$2k, 2026-12-23).</summary>
    public static bool IsDisplaced(IReadOnlyDictionary<string, string> row)
    {
        string Of(string key) => row.TryGetValue(key, out var v) ? v ?? "" : "";
        return Of("LoadType") is { Length: > 0 } type ? type.StartsWith("Load", StringComparison.OrdinalIgnoreCase) : Of("LoadSF").Length > 0 && Of("TransAccSF").Length == 0 && Of("RotAccSF").Length == 0;
    }

    /// <summary>Adds a history case of patterns and ground accelerations together: <see cref="AddPatternCase"/>'s record with
    /// <see cref="SetTimedLoads"/>'s loads. A case with a ground acceleration first is Quake by the program's own choice (V1's
    /// three); one with a pattern first has that pattern's design type (S06).</summary>
    public void AddHistoryCase(string name, int type, string? modalCase, int steps, double stepSize, IReadOnlyList<TimedLoad> loads)
    {
        if (type is < 5 or > 8) throw Refused($"load case {name} of type {type}");
        if (loads.Count == 0) throw new ArgumentException("A case needs at least one load.");
        var like = loads[0].Accel ? List("LoadPatterns").FirstOrDefault()?.Field("Name")?.Text ?? throw NoTemplate("a load pattern") : loads[0].Name;
        AddPatternCase(name, type, modalCase, steps, stepSize, [(like, loads[0].Function, 1, 0)]);
        if (loads[0].Accel) BinaryPrimitives.WriteInt32LittleEndian(CaseBytes(List("LoadCases")[^1]).AsSpan(CaseType), 5);
        SetTimedLoads(name, loads);
    }
}
