using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The tools, checks and pack tables a CSI program adds to the shared ones. Each program keeps its own in its own
/// folder (Safe/, Sap2000/); this is the one place that picks them by the program's key.
/// </summary>
public static class ProgramTools
{
    /// <summary>The program's own tools on a live model. ETABS and SAFE share the link with GeoProMax (springs under a raft).</summary>
    public static IReadOnlyList<Tool> For(CsiProgram program) => program.Key switch
    {
        "safe" => SafeAll,
        "sap2000" => Sap2000.SapTools.All,
        _ => EtabsAll,
    };

    // ETABS itself: the design settings its file loses, put back into a model opened in the program with no Engine Run (2026-12-30).
    private static readonly IReadOnlyList<Tool> EtabsAll = [.. GeoProMaxTools.All, Etabs.EtabsDesignAtRun.PutBack];

    private static readonly IReadOnlyList<Tool> SafeAll = [.. Safe.SafeTools.All, .. GeoProMaxTools.All];

    /// <summary>
    /// The model tools the chat is given in this program, each once by its name: the shared tools, then the program's
    /// own, which take the place of a shared tool of the same name (SAP2000's get_model_context). Between them come the
    /// tools every program has through the same API (CsiTools: the whole API, lateral loads, checkpoints...). The chat's registry,
    /// the self test and the field test all take the tools from here, so what is tested is what the chat is given.
    /// </summary>
    public static IReadOnlyList<Tool> Chat(CsiProgram program)
    {
        var byName = new Dictionary<string, Tool>(StringComparer.Ordinal);
        foreach (var tool in EtabsTools.All.Concat(CsiTools.For(program)).Concat(For(program))) byName[tool.Name] = tool;
        // Seismic and wind by any code the program lists (its auto lateral tables): ETABS and SAP2000.
        if (program.Key != "safe") foreach (var tool in LateralTools.All) byName.TryAdd(tool.Name, tool);
        return [.. byName.Values];
    }

    /// <summary>Tools the Modeler adds for writing other programs' files. Always offered in the Modeler.</summary>
    public static IReadOnlyList<Tool> Modeler { get; } = [.. Safe.SafeModelerTools.All, .. Sap2000.SapModelerTools.All, .. FileMenuTools.All, .. TableFormatTools.All, .. FileImportTools.All];

    /// <summary>Every program's own tools, for lists that must know them all (which tools always ask first).</summary>
    public static IEnumerable<Tool> Every => CsiProgram.All.SelectMany(For).Concat(CsiTools.Every).Concat(Modeler).Concat(LateralTools.All).DistinctBy(t => t.Name);

    /// <summary>The check report a review pack carries: the program's own checks, or the shared ETABS ones.</summary>
    public static JsonNode Report(JsonElement a, ICsiLink e) => e.Program.Key switch
    {
        "safe" => Safe.SafeTools.Report(a, e),
        "sap2000" => Sap2000.SapTools.Report(a, e),
        _ => ResultTools.Report(a, e),
    };

    /// <summary>True for a result or design table of this program that a review pack takes when it has data.</summary>
    public static bool PackTable(CsiProgram program, string table) => program.Key switch
    {
        "safe" => Safe.SafePack.Takes(table),
        "sap2000" => Sap2000.SapPack.Takes(table),
        _ => false,
    };

    /// <summary>The link to the running program: SAP2000 has its own on top of the shared one (no stories).</summary>
    public static ICsiLink Live(ComEtabs com) => com.Program.Key switch
    {
        "sap2000" => new Sap2000.SapLink(com),
        _ => com,
    };
}
