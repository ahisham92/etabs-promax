using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Consider Collapse in a nonlinear direct integration history: the objects SAP2000 takes away while the case runs, each with the
/// time it goes and how long that takes. Learnt from CD2 and CD3 (SAP2000 26.3 on Ahmed's PC, 2026-12-23): the case's load
/// application block has a second count and list after its stages', of TYNLDynStat records; a case that considers no collapse has
/// an empty one. An object is its kind and its place from 1 in the list of its kind. The saves have a group (0), a frame (1), an area
/// (4) and a joint (7). The kinds between are in the order SAP2000 lists them everywhere, so a solid is 5 and a link 6; a step with one
/// of those is said to be not proven (docs/NOT-PROVEN.md).
/// </summary>
public sealed partial class SdbEdits
{
    internal const string CollapseTable = DirectHistory + "9 - COLLAPSE - OBJECTS TO REMOVE";
    const int CollapsePoint = 7;

    /// <summary>The kinds in SAP2000's words, with the list each one's objects are in.</summary>
    static readonly (string Word, int Code, string List, bool Proven)[] CollapseKinds =
        [("Group", 0, "Groups", true), ("Frame", 1, "Frames", true), ("Area", StagedArea, "Areas", true), ("Solid", 5, "Solids", false), ("Link", 6, "Links", false), ("Point", CollapsePoint, "Points", true)];

    /// <summary>One object a case takes away.</summary>
    public sealed record CollapseObject(string ObjectType, string ObjectName, double RemoveTime, double Duration)
    {
        /// <summary>True when a save of SAP2000's own has one of this kind.</summary>
        public bool Proven => CollapseKinds.Any(k => k.Proven && k.Word.Equals(ObjectType, StringComparison.OrdinalIgnoreCase));
        /// <summary>Why the file can't take it, or null.</summary>
        public string? Refusal => CollapseKinds.Any(k => k.Word.Equals(ObjectType, StringComparison.OrdinalIgnoreCase)) ? null : $"the {ObjectType} {ObjectName} (its place in the file is not known; put it in a group and remove the group)";
    }

    static string? CollapseName(Value o) => o.Field("Name")?.Text ?? o.Items?[0].Text;

    /// <summary>The objects a case of the file takes away; <paramref name="odd"/> says each one that is not learnt.</summary>
    internal static List<CollapseObject> Collapse(Value root, Value loadCase, Action<string> odd)
    {
        var found = new List<CollapseObject>();
        foreach (var r in loadCase.Field("NonlinearDisp")?.Items is [{ } disp] ? disp.Field("Removed")?.Items ?? [] : [])
        {
            var (code, place) = (r.Field("ObjType")!.Number, (int)r.Field("Object")!.Number);
            var kind = CollapseKinds.FirstOrDefault(k => k.Code == code);
            if (kind.Word is null || root.Field(kind.List)?.Items is not { } all || place < 1 || place > all.Count) { odd($"an object of kind {code}, number {place}"); continue; }
            found.Add(new(kind.Word, CollapseName(all[place - 1]) ?? "", r.Field("RemoveTime")!.Double, r.Field("Duration")!.Double));
        }
        return found;
    }

    /// <summary>Sets the objects a nonlinear direct history takes away; none turns Consider Collapse off.</summary>
    public void SetCollapse(string name, IReadOnlyList<CollapseObject> objects)
    {
        Unlocked();
        var c = List("LoadCases").Find(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no load case {name}.");
        if (c.Field("Type")!.Number != 8) throw Refused($"objects to remove in load case {name}, which is no nonlinear direct integration history");
        if (c.Field("NonlinearDisp")?.Items is not [{ } disp] || disp.Field("Removed") is not { } list || disp.Field("NumRemoved") is not { } count) throw NoTemplate("a load case record of the shape SAP2000 26.3 saved");
        var records = objects.Select(o =>
        {
            if (o.Refusal is { } why) throw Refused($"load case {name} removing {why}");
            var kind = CollapseKinds.First(k => k.Word.Equals(o.ObjectType, StringComparison.OrdinalIgnoreCase));
            var place = (root.Field(kind.List)?.Items ?? []).FindIndex(x => CollapseName(x) == o.ObjectName) + 1;
            if (place == 0) throw new InvalidDataException($"The model has no {kind.Word.ToLowerInvariant()} {o.ObjectName} for load case {name} to remove.");
            var r = Blank("TYNLDynStat", 2);
            SetDouble(r.Field("RemoveTime")!, o.RemoveTime);
            SetDouble(r.Field("Duration")!, o.Duration);
            r.Field("ObjType")!.Number = kind.Code;
            r.Field("Object")!.Number = place;
            return r;
        }).ToList();
        list.Items = records.Count == 0 ? null : records;
        if (records.Count == 0) list.Rows = list.Columns = 0; else Count(list);
        count.Number = records.Count;
    }

    /// <summary>The numbers in the histories' lists of objects to remove that name an object of one kind by place.</summary>
    IEnumerable<(Value Place, string Case)> CollapseObjects(int kind) => (root.Field("LoadCases")?.Items ?? [])
        .SelectMany(c => (c.Field("NonlinearDisp")?.Items is [{ } d] ? d.Field("Removed")?.Items ?? [] : [])
            .Where(r => r.Field("ObjType")!.Number == kind).Select(r => (r.Field("Object")!, c.Field("Name")!.Text)));
}
