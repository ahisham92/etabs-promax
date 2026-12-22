using System.Buffers.Binary;
using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

// The settings of a history, response spectrum or buckling load case, and its loads: where a .SDB keeps each, for the reader
// and the writer both. Learnt from SAP2000 26.3's own saves V1 and V2 of the pile P01 (Ahmed's PC, 2026-12-22), in which every
// field of these cases' tables has a value of its own, beside S06 and S07 with SAP2000's defaults.
public sealed partial class SdbEdits
{
    /// <summary>One field of a load case's tables: the case types that have it, the block of the case's record that keeps it, the
    /// byte it starts at there, and how it is kept: 'd' a number, 'i' a whole number, 'b' a byte (with Yes and No unless
    /// <paramref name="Words"/> says what each number is).</summary>
    internal sealed record CaseField(int[] Types, string Table, string Field, string Block, int At, char Kind, params (int Number, string Word)[] Words);

    public const string ModalHistory = "CASE - MODAL HISTORY ", DirectHistory = "CASE - DIRECT HISTORY ", Spectrum = "CASE - RESPONSE SPECTRUM ", BucklingCase = "CASE - BUCKLING ";

    /// <summary>The fields in SAP2000's own order. In the load application block a place counts from <see cref="Disp"/>.</summary>
    internal static readonly CaseField[] CaseFields =
    [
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
        new([7, 8], DirectHistory + "4 - INTEGRATION PARAMETERS", "IntMethod", "Integration", 0, 'i', (1, "Newmark"), (4, "HilberHughesTaylor")),
        new([7, 8], DirectHistory + "4 - INTEGRATION PARAMETERS", "Gamma", "Integration", 52, 'd'),
        new([7, 8], DirectHistory + "4 - INTEGRATION PARAMETERS", "Beta", "Integration", 60, 'd'),
        new([7, 8], DirectHistory + "4 - INTEGRATION PARAMETERS", "Alpha", "Integration", 68, 'd'),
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
        ([5, 6], ModalHistory + "1 - GENERAL", "HistoryType", "Transient"),
        ([8], DirectHistory + "5 - NONLINEAR PARAMETERS", "SolScheme", "Iterative Events"),
    ];

    /// <summary>The raw bytes of a case's block, null when the record has another shape.</summary>
    internal static Value? CaseBlock(Value loadCase, string block) => block == "NonlinearDisp"
        ? loadCase.Field(block)?.Items is [{ Items: [_, _, _, { Kind: Kind.Raw } disp] }] ? disp : null
        : loadCase.Field(block)?.Items is [{ Kind: Kind.Raw } raw] ? raw : null;

    static int Place(CaseField f) => f.Block == "NonlinearDisp" ? f.At - Disp : f.At;
    static int Size(CaseField f) => f.Kind switch { 'd' => 8, 'i' => 4, _ => 1 };

    /// <summary>What the file says of a field, in SAP2000's own words; null when SAP2000's export leaves the field out of this
    /// case's row (V1, V2): the rigid response of an absolute combination, td of any but a double sum, the absolute factor of
    /// any but ABS, Newmark's alpha, and the line search's numbers when it is off.</summary>
    internal static string? CaseValue(Value loadCase, CaseField f)
    {
        if (CaseBlock(loadCase, f.Block) is not { } block || block.Bytes.Length < Place(f) + Size(f)) return null;
        int Whole(string field) => CaseFields.First(x => x.Field == field && x.Types.Contains((int)loadCase.Field("Type")!.Number)) is var o && CaseBlock(loadCase, o.Block) is { } b && b.Bytes.Length >= Place(o) + Size(o)
            ? o.Kind == 'i' ? BitConverter.ToInt32(b.Bytes, Place(o)) : b.Bytes[Place(o)] : 0;
        var newmark = f.Block == "Integration" && f.Field != "IntMethod" && Whole("IntMethod") == 1;
        if (f.Field is "GMCf1" or "GMCf2" or "PerRigid" && Whole("ModalCombo") == 3 || f.Field == "td" && Whole("ModalCombo") != 6 || f.Field == "ABSSF" && Whole("DirCombo") != 2
            || newmark && f.Field == "Alpha" || f.Field is "LSPerIter" or "LSTol" or "LSStepFact" && Whole("UseLineSrch") == 0) return null;
        // Newmark's gamma and beta: SAP2000's 0.5 and 0.25 stand at two places of the record, and no save has other values.
        if (newmark) return BitConverter.ToDouble(block.Bytes, f.Field == "Gamma" ? 4 : 12) is var g && g == BitConverter.ToDouble(block.Bytes, f.Field == "Gamma" ? 76 : 84) ? Say(g) : null;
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
        foreach (var (table, field, value) in values.OrderBy(v => v.Field is "IntMethod" or "ModalCombo" or "DirCombo" or "UseLineSrch" ? 0 : 1))
        {
            Exception No() => Refused($"load case {name} with {field} {value}");
            if (CaseWords.Any(w => w.Types.Contains(type) && w.Table.Equals(table, StringComparison.OrdinalIgnoreCase) && w.Field == field && w.Value.Equals(value, StringComparison.OrdinalIgnoreCase))) continue;
            var f = CaseFields.FirstOrDefault(x => x.Types.Contains(type) && x.Table.Equals(table, StringComparison.OrdinalIgnoreCase) && x.Field == field) ?? throw No();
            if (SameSetting(CaseValue(c, f), value)) continue;
            var block = CaseBlock(c, f.Block);
            if (block is null || block.Bytes.Length < Place(f) + Size(f)) throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
            if (f.Block == "Integration" && f.Field != "IntMethod" && BitConverter.ToInt32(block.Bytes, 0) == 1) throw No(); // Newmark's own: CaseValue
            block.Bytes = (byte[])block.Bytes.Clone();
            var at = block.Bytes.AsSpan(Place(f));
            if (f.Kind == 'd')
            {
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) throw No();
                BinaryPrimitives.WriteDoubleLittleEndian(at, d);
                // The event lumping tolerance and the convergence tolerance each stand twice, side by side (V1 CPM-NLD).
                if (field is "EvLumpTol" or "ItConvTol") BinaryPrimitives.WriteDoubleLittleEndian(at[8..], d);
                continue;
            }
            int n;
            if (f.Words.Length > 0) n = f.Words.FirstOrDefault(w => w.Word.Equals(value, StringComparison.OrdinalIgnoreCase)) is { Word: not null } w ? w.Number : throw No();
            else if (f.Kind == 'b') n = value.ToUpperInvariant() switch { "YES" => 1, "NO" => 0, _ => throw No() };
            else if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) throw No();
            if (f.Kind == 'i') BinaryPrimitives.WriteInt32LittleEndian(at, n); else at[0] = (byte)n;
            // SAP2000 keeps an absolute direction factor of 1 for the combinations that use none (P16a, S07).
            if (field == "DirCombo" && n != 2) BinaryPrimitives.WriteDoubleLittleEndian(block.Bytes.AsSpan(35 - Disp), 1);
        }
    }

    internal static bool SameSetting(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase)
        || double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) <= 1e-12 * Math.Max(Math.Abs(x), Math.Abs(y));

    /// <summary>One load of a history or response spectrum case: a load pattern, or a ground acceleration (U1, U2 or U3) at an
    /// angle, with its function, scale, time factor and arrival time (a spectrum has neither of the last two).</summary>
    public sealed record TimedLoad(bool Accel, string Name, string Function, double Factor, double TimeFactor = 1, double Arrival = 0, double Angle = 0);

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
        var items = new List<Value>();
        foreach (var l in loads)
        {
            var place = l.Accel ? l.Name.ToUpperInvariant() switch { "U1" => 1, "U2" => 2, "U3" => 3, _ => throw Refused($"load case {name} with an acceleration {l.Name}") }
                : !history ? throw Refused($"response spectrum case {name} with the load pattern {l.Name}") : patterns.FindIndex(x => x.Field("Name")?.Text == l.Name) + 1;
            if (place == 0) throw new InvalidDataException($"The model has no load pattern {l.Name}.");
            var function = functions.FindIndex(x => x.Field("Name")?.Text == l.Function) + 1;
            if (function == 0) throw new InvalidDataException($"The model has no function {l.Function}.");
            var e = Clone(first);
            e.Field("LoadType")!.Number = l.Accel ? 2 : 1;
            e.Field("LoadPattern")!.Number = place;
            SetDouble(e.Field("ScaleFactor")!, l.Factor);
            SetDouble(e.Items![6], l.Accel ? l.Angle : 0);
            var twelve = new byte[12];
            BinaryPrimitives.WriteInt32LittleEndian(twelve, function);
            var last = new byte[49];
            if (history)
            {
                BinaryPrimitives.WriteDoubleLittleEndian(twelve.AsSpan(4), l.TimeFactor);
                BinaryPrimitives.WriteDoubleLittleEndian(last, l.Arrival);
            }
            e.Items[3].Bytes = twelve[..8];
            e.Items[4].Number = BinaryPrimitives.ReadInt32LittleEndian(twelve.AsSpan(8));
            e.Items[8].Bytes = last;
            items.Add(e);
        }
        list.Items = items;
        c.Field("NumLoads")!.Number = items.Count;
        Count(list);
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
