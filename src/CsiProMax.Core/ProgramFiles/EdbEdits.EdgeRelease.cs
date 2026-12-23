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

    /// <summary>What one edge's record says: nothing released, its moment alone (E1), or something no save has shown the words of
    /// (another direction, a stiffness).</summary>
    enum EdgeState { Fixed, Moment, Other }

    static EdgeState StateOf(Value record)
    {
        static bool Any(Value v) => v.Items is { } items ? items.Any(Any) : v.Kind != Kind.Text && (v.Number != 0 || v.Bytes.Any(b => b != 0));
        if (record.Items is not { Count: > 1 } f || f[1].Items is not [{ Items: { Count: 5 } dofs }, .. var rest]) return Any(record) ? EdgeState.Other : EdgeState.Fixed;
        if (rest.Any(Any) || f.Skip(2).Any(Any) || dofs.Where((_, i) => i != EdgeMoment).Any(d => d.Number != 0)) return EdgeState.Other;
        return dofs[EdgeMoment].Number != 0 && f[0].Number != 0 ? EdgeState.Moment : dofs[EdgeMoment].Number != 0 || f[0].Number != 0 ? EdgeState.Other : EdgeState.Fixed;
    }

    /// <summary>The edges (from 1) a shell record keeps released for moment alone, and those released in a way the Engine cannot read yet.</summary>
    internal static (List<int> Moment, List<int> Other) EdgesReleased(Value shell)
    {
        var (moment, other) = (new List<int>(), new List<int>());
        var edges = EdgeReleases(shell);
        for (var i = 0; i < (edges?.Count ?? 0); i++)
            if (StateOf(edges![i]) is var state and not EdgeState.Fixed) (state == EdgeState.Moment ? moment : other).Add(i + 1);
        return (moment, other);
    }

    /// <summary>A new area is a copy of another one, whose edge releases are not its own: every edge as in an area with none (E1's CPM-F3).</summary>
    static void NoEdgeReleases(Value shell)
    {
        static void Zero(Value v)
        {
            if (v.Items is { } items) items.ForEach(Zero);
            else if (v.Kind == Kind.Double) SetDouble(v, 0);
            else if (v.Kind != Kind.Text) v.Number = 0;
        }
        foreach (var edge in EdgeReleases(shell) ?? []) if (StateOf(edge) != EdgeState.Fixed) edge.Items!.ForEach(Zero);
    }

    /// <summary>The name of the area of a label on a story, one this save drew too.</summary>
    internal string AreaNamed(string label, string story)
    {
        var lists = Model.Section(BaysSection).Items!;
        var at = Stories().FindIndex(s => s.Field("Name")!.Text == story) + 1;
        // The last three lists: walls, floors and areas with no section (a shell's BayList 1, 2 and 4).
        foreach (var (kind, list) in new[] { (1, lists.Count - 3), (2, lists.Count - 2), (4, lists.Count - 1) })
        {
            var bay = (lists[list].Items ?? []).FindIndex(b => b.Field("Name")?.Text == label) + 1;
            if (bay == 0) continue;
            if (List(ObjectsSection, ShellList, "areas").FirstOrDefault(s => s.Field("BayList")!.Number == kind && s.Field("AreaBay")!.Number == bay && s.Field("Story")!.Number == at) is { } shell) return shell.Field("Name")!.Text;
        }
        throw new InvalidDataException($"The model has no area {label} at {story}.");
    }

    /// <summary>Releases the moment along one edge (1-based, as the program numbers them) of an area, or takes that release off:
    /// both bytes 0 again, as every edge with no release has them.</summary>
    public void SetEdgeMomentRelease(string area, int edge, bool released = true)
    {
        var shell = List(ObjectsSection, ShellList, "areas").FirstOrDefault(v => v.Field("Name")?.Text == area) ?? throw new InvalidDataException($"The model has no area {area}.");
        // SAFE 20.1's shell (format 28) keeps the same list of ShellEdgeRelease records: Ehab's area-edge-release.FDB, SAFE
        // 20.1's Assign > Shell > Edge Releases on edge 1 of slab 1, changed the same two bytes (issue 784, 2026-12-21).
        if (!Is(shell, "Shell", ShellFormat)) throw Refused($"area {area}, a {shell.Class} of format {shell.Format} (proven on Shell format 30 and SAFE 20.1's 28)");
        var edges = EdgeReleases(shell) ?? throw NoTemplate($"area {area}'s edge release records");
        if (edge < 1 || edge > edges.Count) throw Refused($"edge {edge} of area {area}, which has {edges.Count} edges");
        var r = edges[edge - 1];
        if (!Is(r, EdgeReleaseClass, 1) || r.Items![1].Items is not [{ Items: { Count: 5 } dofs }, ..]) throw NoTemplate($"area {area}'s edge release record of E1's shape");
        if (StateOf(r) == EdgeState.Other) throw Refused($"edge {edge} of area {area}, which has a release or stiffness of a kind no save has shown");
        r.Items[0].Number = released ? 1 : 0;
        dofs[EdgeMoment].Number = released ? 1 : 0;
        Changed();
    }

    /// <summary>The edges (1-based) of an area (by its unique name) that the file keeps released for moment only.</summary>
    public static List<int> EdgeMomentReleasesOf(ProgramModel file, string area)
    {
        var shell = (file.Section(ObjectsSection).Items?[ShellList].Items ?? []).FirstOrDefault(v => v.Field("Name")?.Text == area);
        return shell is null ? [] : EdgesReleased(shell).Moment;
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
