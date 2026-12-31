using System.Buffers.Binary;
using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

// A linear time history solved in the frequency domain (Type LinFreqHist), as SAP2000 26.3 saved FD1 on the pile P01 (C1j, Ahmed's PC,
// 2026-12-23): a direct integration history's record, type 7, whose frequency steps' block says it is one.
public sealed partial class SdbEdits
{
    public const string FrequencyHistory = "CASE - FREQUENCY HISTORY ";

    /// <summary>In the case's 41 bytes of frequency steps: 1 for a history in the frequency domain, its sub-steps, its padding factor and its time step
    /// adjustment (0 None).</summary>
    internal const int FrequencyDomain = 20, IncludesSoil = 24, SubSteps = 25, PadFactor = 29, TimeStepAdjust = 37;

    /// <summary>The kinds of history, in the load application block (V1).</summary>
    const int HistoryKind = 104 - Disp;

    internal static bool IsFrequencyHistory(Value c) => c.Field("Type")?.Number == 7 && c.Items is { Count: > 24 } f && f[24] is { Kind: Kind.Raw, Bytes.Length: 41 } b && BitConverter.ToInt32(b.Bytes, FrequencyDomain) == 1;

    /// <summary>SAP2000's words for the time step adjustment, by the number in the file (CK3-adjust and CK3-adjust-bytes, 2026-12-31: it takes no other).</summary>
    public static readonly string[] TimeStepAdjustments = ["None", "Increase", "Decrease"];

    /// <summary>What a frequency domain history has beside its loads; its hysteretic damping is by mass and stiffness, the same at every frequency or by
    /// frequency.</summary>
    public sealed record FrequencyHistorySettings(bool Periodic, int Steps, double StepSize, HystereticDamping Damping, int SubSteps, double PadFactor, int Adjust = 0, SoilInteraction? Soil = null);

    /// <summary>The settings of a case of the file, null when a byte of them is one no save explains.</summary>
    internal static FrequencyHistorySettings? FrequencyHistoryOf(Value c, Value model)
    {
        if (!IsFrequencyHistory(c) || CaseBlock(c, "NonlinearDisp") is not { } disp || CaseBlock(c, "SolutionControl") is not { } control || HystereticOf(c) is not { } damping) return null;
        var b = c.Items![24].Bytes;
        var kind = BitConverter.ToInt32(disp.Bytes, HistoryKind);
        if (kind is not (1 or 2) || BitConverter.ToInt32(b, TimeStepAdjust) is not (>= 0 and <= 2 and var adjust)) return null;
        return new(kind == 2, BitConverter.ToInt32(control.Bytes, 44), BitConverter.ToDouble(control.Bytes, 48), damping, BitConverter.ToInt32(b, SubSteps), BitConverter.ToDouble(b, PadFactor), adjust, SoilInteractionOf(c, model));
    }

    /// <summary>Adds a history in the frequency domain with its loads (C1j FD1). It uses no modes; a modal case its row names is kept (CK3-damping).</summary>
    public void AddFrequencyHistory(string name, FrequencyHistorySettings settings, IReadOnlyList<TimedLoad> loads, string modal = "")
    {
        AddHistoryCase(name, 7, null, settings.Steps, settings.StepSize, loads);
        var c = List("LoadCases")[^1];
        if (modal.Length > 0) SetModalOf(c, List("LoadCases").FindIndex(x => x.Field("Name")?.Text == modal && x.Field("Type")!.Number == 3) + 1 is > 0 and var place ? place : throw new InvalidDataException($"Load case {name} names modal case {modal}, which the model does not have."));
        // SAP2000's own choices for it: design type Other, whatever its loads are, and beside them the direct history's integration by
        // Hilber, Hughes and Taylor and constant modal damping, neither of which it uses.
        BinaryPrimitives.WriteInt32LittleEndian(CaseBytes(c).AsSpan(CaseType), 8);
        if (CaseBlock(c, "Integration") is not { Bytes.Length: > 4 } integration || CaseBlock(c, "NonlinearDisp") is not { Bytes.Length: > DampingKind + 4 } disp || c.Items![24] is not { Kind: Kind.Raw, Bytes.Length: 41 } steps) throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        integration.Bytes = (byte[])integration.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(integration.Bytes, 4);
        disp.Bytes = (byte[])disp.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(disp.Bytes.AsSpan(DampingKind), 4);
        steps.Bytes = (byte[])steps.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(steps.Bytes.AsSpan(FrequencyDomain), 1);
        SetFrequencyHistory(name, settings, loads);
    }

    /// <summary>Sets the settings and loads of a frequency domain history the model has.</summary>
    public void SetFrequencyHistory(string name, FrequencyHistorySettings settings, IReadOnlyList<TimedLoad> loads)
    {
        Unlocked();
        var c = List("LoadCases").Find(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no load case {name}.");
        if (!IsFrequencyHistory(c)) throw Refused($"load case {name}, which is no history in the frequency domain");
        if (settings.Steps < 1 || !(settings.StepSize > 0) || settings.SubSteps < 1 || !(settings.PadFactor > 0))
            throw Refused($"load case {name} with {settings.Steps} steps of {settings.StepSize.ToString(CultureInfo.InvariantCulture)}, {settings.SubSteps} sub-steps and padding factor {settings.PadFactor.ToString(CultureInfo.InvariantCulture)}");
        if (CaseBlock(c, "NonlinearDisp") is not { } disp || CaseBlock(c, "SolutionControl") is not { Bytes.Length: >= 56 } control)
            throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        if (settings.Adjust is not (>= 0 and <= 2)) throw Refused($"load case {name} with time step adjustment {settings.Adjust}");
        SetTimedLoads(name, loads);
        // Four ones end each load of a history (V1, C1j).
        foreach (var l in c.Field("Loads")!.Items!) foreach (var one in new[] { 33, 37, 41, 45 }) l.Items![8].Bytes[one] = 1;
        var steps = c.Items![24];
        foreach (var v in new[] { disp, control, steps }) v.Bytes = (byte[])v.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(disp.Bytes.AsSpan(HistoryKind), settings.Periodic ? 2 : 1);
        BinaryPrimitives.WriteInt32LittleEndian(control.Bytes.AsSpan(44), settings.Steps);
        BinaryPrimitives.WriteDoubleLittleEndian(control.Bytes.AsSpan(48), settings.StepSize);
        SetHysteretic(c, settings.Damping);
        SetSoilInteraction(c, settings.Soil);
        steps.Bytes[IncludesSoil] = (byte)(settings.Soil is null ? 0 : 1);
        BinaryPrimitives.WriteInt32LittleEndian(steps.Bytes.AsSpan(SubSteps), settings.SubSteps);
        BinaryPrimitives.WriteDoubleLittleEndian(steps.Bytes.AsSpan(PadFactor), settings.PadFactor);
        BinaryPrimitives.WriteInt32LittleEndian(steps.Bytes.AsSpan(TimeStepAdjust), settings.Adjust);
        // FD1 is transient and has the padding factor of 2 every case's record has there.
    }
}
