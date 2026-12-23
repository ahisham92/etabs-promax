using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Assign > Shell > Edge Releases. Every shell keeps one ShellEdgeRelease record per edge in a list of its own: its first byte
/// is 1 when anything is released, then five flags and five springs in the order of <see cref="EdgeDofs"/>. Learnt from ETABS
/// 23.2's own saves: E1 (2026-12-14, a moment release alone, AREAEDGERELEASE "F2" "Story2" 1 MOMENT) and AS1a (2026-12-23, each
/// of the five directions with a stiffness of its own: 1 INPLANE 0.011, 2 DIRECT 0.022, 3 OUTOFPLANE 0.033, 4 MOMENT 44000,
/// 4 TWISTING 55000, and INPLANE with none).
/// </summary>
public sealed partial class EdbEdits
{
    const string EdgeReleaseClass = "ShellEdgeRelease";

    /// <summary>The five directions in the record's order, by the names of ETABS's table (RDirForce, SDirForce and so on).</summary>
    public static readonly string[] EdgeDofs = ["DirForce", "InShear", "Bending", "OutShear", "Twisting"];

    /// <summary>The shell's list of edge release records, one per edge, or null.</summary>
    static List<Value>? EdgeReleases(Value shell) =>
        shell.Items?.FirstOrDefault(v => v.Kind is Kind.List or Kind.ListNoFlag && v.Items is { Count: > 0 } l && l.All(r => r.Class == EdgeReleaseClass))?.Items;

    /// <summary>The flags and the springs of one edge's record, or null where the record has none (the 4th edge of a 3-corner floor).</summary>
    static (List<Value> Free, List<Value> Springs)? EdgeParts(Value record) =>
        record.Items is { Count: > 1 } f && f[1].Items is [{ Items: { Count: 5 } free }, { Items: { Count: 5 } springs }, ..] ? (free, springs) : null;

    /// <summary>What a shell releases, by edge from 1: for each of <see cref="EdgeDofs"/> null when it is held, 0 when it is free, or
    /// the stiffness of its spring. An edge with nothing released is left out.</summary>
    internal static SortedDictionary<int, double?[]> EdgesReleased(Value shell)
    {
        var o = new SortedDictionary<int, double?[]>();
        var edges = EdgeReleases(shell);
        for (var i = 0; i < (edges?.Count ?? 0); i++)
            if (EdgeParts(edges![i]) is { } p && p.Free.Any(b => b.Number != 0))
                o[i + 1] = [.. p.Free.Select((b, k) => b.Number != 0 ? p.Springs[k].Double : (double?)null)];
        return o;
    }

    /// <summary>A new area is a copy of another one, whose edge releases are not its own: every edge as in an area with none (E1's CPM-F3).</summary>
    static void NoEdgeReleases(Value shell)
    {
        foreach (var edge in EdgeReleases(shell) ?? []) PutEdge(edge, new double?[5]);
    }

    static void PutEdge(Value record, double?[] release)
    {
        if (EdgeParts(record) is not { } p) return;
        record.Items![0].Number = release.Any(r => r is not null) ? 1 : 0;
        for (var k = 0; k < 5; k++)
        {
            p.Free[k].Number = release[k] is null ? 0 : 1;
            SetDouble(p.Springs[k], release[k] ?? 0);
        }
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

    /// <summary>Sets what one edge (1-based, as the program numbers them) of an area releases, each of <see cref="EdgeDofs"/> held
    /// (null), free (0) or on a spring; all held is an edge with no release.</summary>
    public void SetEdgeRelease(string area, int edge, double?[] release)
    {
        var shell = List(ObjectsSection, ShellList, "areas").FirstOrDefault(v => v.Field("Name")?.Text == area) ?? throw new InvalidDataException($"The model has no area {area}.");
        // SAFE 20.1's shell (format 28) keeps the same list of ShellEdgeRelease records: Ehab's area-edge-release.FDB, SAFE
        // 20.1's Assign > Shell > Edge Releases on edge 1 of slab 1, changed the same two bytes (issue 784, 2026-12-21).
        if (!Is(shell, "Shell", ShellFormat)) throw Refused($"area {area}, a {shell.Class} of format {shell.Format} (proven on Shell format 30 and SAFE 20.1's 28)");
        if (release.Length != 5 || release.Any(r => r is < 0 or double.NaN)) throw Refused($"an edge release of {string.Join(" ", release)}");
        var edges = EdgeReleases(shell) ?? throw NoTemplate($"area {area}'s edge release records");
        if (edge < 1 || edge > edges.Count) throw Refused($"edge {edge} of area {area}, which has {edges.Count} edges");
        if (!Is(edges[edge - 1], EdgeReleaseClass, 1) || EdgeParts(edges[edge - 1]) is null) throw NoTemplate($"area {area}'s edge release record of E1's shape");
        PutEdge(edges[edge - 1], release);
        // SAFE's own saves show the moment release alone; the other directions and the springs are ETABS's.
        if (release.Where((r, k) => r is not null && (k != 2 || r != 0)).Any()) NotProven($"edge release other than moment on area {area}");
        Changed();
    }

    /// <summary>Releases the moment alone along one edge of an area, or takes every release of that edge off.</summary>
    public void SetEdgeMomentRelease(string area, int edge, bool released = true) => SetEdgeRelease(area, edge, [null, null, released ? 0 : null, null, null]);

    /// <summary>The edges (1-based) of an area (by its unique name) that the file keeps released for moment only.</summary>
    public static List<int> EdgeMomentReleasesOf(ProgramModel file, string area) =>
        [.. EdgeReleasesOf(file, area).Where(e => e.Value is [null, null, 0, null, null]).Select(e => e.Key)];

    /// <summary>What an area (by its unique name) of the file releases along its edges.</summary>
    internal static SortedDictionary<int, double?[]> EdgeReleasesOf(ProgramModel file, string area)
    {
        var shell = (file.Section(ObjectsSection).Items?[ShellList].Items ?? []).FirstOrDefault(v => v.Field("Name")?.Text == area);
        return shell is null ? [] : EdgesReleased(shell);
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
