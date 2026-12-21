using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Assign > Shell > Edge Releases, learnt from ETABS 23.2's own save E1 of pc-captures/tonight (2026-12-14: edge 1 of
/// floor CPM-F2 released for moment; its .e2k says AREAEDGERELEASE "F2" "Story2" 1 MOMENT). Every shell keeps one
/// ShellEdgeRelease record per edge in a list of its own (CPM-F3 beside it has four records of 0). The released edge's
/// record has its first byte 1 and the third byte of its first list 1; nothing else in the shell changed. Only a moment
/// release with no stiffness is proven, so any other degree of freedom or a stiffness is refused by name.
/// </summary>
public sealed partial class EdbEdits
{
    const string EdgeReleaseClass = "ShellEdgeRelease";
    const int EdgeMoment = 2;

    /// <summary>The shell's list of edge release records, one per edge, or null.</summary>
    static List<Value>? EdgeReleases(Value shell) =>
        shell.Items?.FirstOrDefault(v => v.Kind is Kind.List or Kind.ListNoFlag && v.Items is { Count: > 0 } l && l.All(r => r.Class == EdgeReleaseClass))?.Items;

    /// <summary>Releases the moment along one edge (1-based, as the program numbers them) of an area.</summary>
    public void SetEdgeMomentRelease(string area, int edge)
    {
        var shell = List(ObjectsSection, ShellList, "areas").FirstOrDefault(v => v.Field("Name")?.Text == area) ?? throw new InvalidDataException($"The model has no area {area}.");
        // SAFE 20.1's shell (format 28) keeps the same list of ShellEdgeRelease records: Ehab's area-edge-release.FDB, SAFE
        // 20.1's Assign > Shell > Edge Releases on edge 1 of slab 1, changed the same two bytes (issue 784, 2026-12-21).
        if (!Is(shell, "Shell", ShellFormat)) throw Refused($"area {area}, a {shell.Class} of format {shell.Format} (proven on Shell format 30 and SAFE 20.1's 28)");
        var edges = EdgeReleases(shell) ?? throw NoTemplate($"area {area}'s edge release records");
        if (edge < 1 || edge > edges.Count) throw Refused($"edge {edge} of area {area}, which has {edges.Count} edges");
        var r = edges[edge - 1];
        if (!Is(r, EdgeReleaseClass, 1) || r.Items![1].Items is not [{ Items: { Count: 5 } dofs }, ..]) throw NoTemplate($"area {area}'s edge release record of E1's shape");
        r.Items[0].Number = 1;
        dofs[EdgeMoment].Number = 1;
        Changed();
    }

    /// <summary>The edges (1-based) of an area (by its unique name) that the file keeps released for moment only.</summary>
    public static List<int> EdgeMomentReleasesOf(ProgramModel file, string area)
    {
        var shell = (file.Section(ObjectsSection).Items?[ShellList].Items ?? []).FirstOrDefault(v => v.Field("Name")?.Text == area);
        var edges = shell is null ? null : EdgeReleases(shell);
        var found = new List<int>();
        for (var i = 0; i < (edges?.Count ?? 0); i++)
            if (edges![i].Items is { } f && f[0].Number != 0 && f[1].Items is [{ Items: { Count: 5 } dofs }, ..] && dofs[EdgeMoment].Number != 0) found.Add(i + 1);
        return found;
    }

    /// <summary>The panel zone property a joint (by its unique name) names, or null when it has none.</summary>
    public static string? PanelZoneOf(ProgramModel file, string joint)
    {
        var record = (file.Section(ObjectsSection).Items?[JointList].Items ?? []).FirstOrDefault(v => v.Items?[JName].Text == joint);
        if (record?.Items is not { Count: > JPanelZone } f || f[JPanelZone].Number <= 0) return null;
        var zones = file.Section(PropertiesSection).Field("PanelZones")?.Items ?? [];
        return f[JPanelZone].Number <= zones.Count ? zones[(int)f[JPanelZone].Number - 1].Field("Name")?.Text : null;
    }
}
