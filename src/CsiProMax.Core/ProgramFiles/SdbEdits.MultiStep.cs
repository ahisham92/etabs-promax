using System.Buffers.Binary;
using System.Globalization;

namespace CsiProMax.ProgramFiles;

/// <summary>SAP2000's multi-step static load cases, linear (13) and nonlinear (17), as SAP2000 26.3 saved MSL and MSN in Z4
/// (pc-captures/tonight SAPSAVES26, Ahmed's PC 2026-12-23).</summary>
public sealed partial class SdbEdits
{
    /// <summary>One load of a multi-step static case: its pattern and factor, the steps of the pattern used (all, or from one to
    /// another), the output step it starts at, and what happens past the last one.</summary>
    public sealed record StepLoad(string Pattern, double Factor, bool User = false, int First = 1, int Last = 1, int Start = 1, string Extrapolate = "Last Step");

    /// <summary>SAP2000's words for what a load does past its last step, by number. Last Step is 1 in Z4 (and what an untouched load
    /// has); None and Repeat Range are taken from the order of SAP2000's own list, no save has shown them yet.</summary>
    internal static readonly string[] ExtrapolateWords = ["None", "Last Step", "Repeat Range"];

    // The last 49 bytes of a load: five whole numbers from here (MSN: 1 User, 2, 7, 3, 1).
    const int StepFields = 29;

    internal static StepLoad? StepsOf(Value load, string pattern)
    {
        var plain = new StepLoad(pattern, load.Field("ScaleFactor")!.Double);
        if (load.Items is not { Count: > 8 } f || f[8] is not { Kind: RecordLayouts.Kind.Raw, Bytes.Length: >= StepFields + 20 } tail) return plain;
        int At(int k) => BinaryPrimitives.ReadInt32LittleEndian(tail.Bytes.AsSpan(StepFields + 4 * k));
        // All zero: a load made through SAP2000's API, which leaves them empty.
        if (Enumerable.Range(0, 5).All(k => At(k) == 0)) return plain;
        if (At(0) is not (0 or 1) || At(4) is < 0 or > 2) return null;
        return plain with { User = At(0) == 1, First = At(1), Last = At(2), Start = At(3), Extrapolate = ExtrapolateWords[At(4)] };
    }

    void SetSteps(Value load, StepLoad s)
    {
        var tail = load.Items![8];
        if (tail.Kind != RecordLayouts.Kind.Raw || tail.Bytes.Length < StepFields + 20) throw NoTemplate("a load of a multi-step case");
        var past = Array.FindIndex(ExtrapolateWords, w => w.Equals(s.Extrapolate, StringComparison.OrdinalIgnoreCase));
        if (past < 0) throw Refused($"a multi-step load with Extrapolate {s.Extrapolate}");
        if (s.Start < 1 || s.User && (s.First < 1 || s.Last < s.First)) throw Refused($"a multi-step load of steps {s.First} to {s.Last} from output step {s.Start}");
        if (ExtrapolateWords[past] is not ("Last Step" or "None")) NotProven($"a multi-step load with Extrapolate {ExtrapolateWords[past]}: only None and Last Step were in a save");
        tail.Bytes = (byte[])tail.Bytes.Clone();
        int[] values = [s.User ? 1 : 0, s.User ? s.First : 1, s.User ? s.Last : 1, s.Start, past];
        for (var k = 0; k < 5; k++) BinaryPrimitives.WriteInt32LittleEndian(tail.Bytes.AsSpan(StepFields + 4 * k), values[k]);
    }

    /// <summary>Adds a multi-step static case: the linear static case <see cref="AddOwnStaticCase"/> makes with type 13, or 17 and the
    /// nonlinear static case's monitored joint (the first joint at the highest Z), no second name, and each load's steps.</summary>
    public void AddMultiStepCase(string name, bool nonlinear, IReadOnlyList<StepLoad> loads)
    {
        AddOwnStaticCase(name, [.. loads.Select(l => (l.Pattern, l.Factor))]);
        var c = List("LoadCases")[^1];
        SetText(c.Field("Name2")!, "");
        c.Field("Type")!.Number = nonlinear ? 17 : 13;
        var entries = c.Field("Loads")!.Items!;
        for (var k = 0; k < loads.Count; k++) SetSteps(entries[k], loads[k]);
        if (!nonlinear) return;
        var joints = List("Points");
        if (joints.Count == 0) throw NoTemplate("a joint to monitor");
        var top = 0;
        for (var i = 1; i < joints.Count; i++) if (joints[i].Items![JZ].Double > joints[top].Items![JZ].Double) top = i;
        var monitor = CaseBlock(c, "Monitor") ?? throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        monitor.Bytes = (byte[])monitor.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(monitor.Bytes.AsSpan(4), top + 1);
    }

    /// <summary>The loads of a multi-step static case, in place of those it has.</summary>
    public void SetMultiStepLoads(string name, IReadOnlyList<StepLoad> loads)
    {
        SetCaseLoads(name, [.. loads.Select(l => (l.Pattern, l.Factor))]);
        var entries = List("LoadCases").Find(x => x.Field("Name")?.Text == name)!.Field("Loads")!.Items!;
        for (var k = 0; k < loads.Count; k++) SetSteps(entries[k], loads[k]);
    }
}
