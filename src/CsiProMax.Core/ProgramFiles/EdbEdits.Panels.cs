using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Slab panels and support lines (PanelObjects) as records of the program's own file (Ahmed 2026-12-23: "build them so that
/// when we test them they can be correct"). The nearest evidence there is: SAFE 16 kept a slab panel as an S_PanelObject@2
/// record (18 of them in three SAFE 16.02 files): its name, its story, 1, the number of corners, their X and Y, the
/// areas and the joints of the analysis mesh in it (none before a run), and two bytes 1. The story, the 1, the number of points and
/// the X and Y stand in the same order in SAFE 20.1's and ETABS 23.2's own SlabRebar@3. No file shows a support line's record.
/// Both are written all the same (Ahmed 2026-12-24: "i don't want anything to wait for anything, proceed and test accordingly when
/// available"): the slab panel as SAFE 16's record, the support line as a guess made after it, in the eighth and ninth lists of section 4,
/// which are empty in every file we have. ETABS and SAFE find what to read by the class's name, so a record they don't know could
/// stop them opening the whole model. So a save with either also keeps a copy without them (OfflineEtabs, PanelsKept.CleanCopy),
/// the Engine's own file beside the model stays (PanelsKept), and a run's copy goes without them (<see cref="TakePanelsOut"/>).
/// A file with neither is not touched.
/// ETABS's own came on 2026-12-30 (23.2 Ultimate, ULT2 to ULT5): "Slab Panel" 3 and "Support Line" 4 in those same two lists, whose
/// corners are joints, each joint naming what stands on it (70 a panel, 80 a support line). An ETABS file is read and written so, with no
/// copy beside it (<see cref="PanelsProven"/>); the older guess is still read, and turned into ETABS's at the next save. SAFE's stay a guess.
/// </summary>
public sealed partial class EdbEdits
{
    /// <param name="Object">The number a joint names it by; 0 for a record with its corners' places in it, the guess.</param>
    internal sealed record PanelRecord(string Kind, string Class, int Format, int List, int Object = 0);

    internal static readonly IReadOnlyList<PanelRecord> PanelRecords = [new("slab_panel", "S_PanelObject", 2, 7), new("support_line", "SupportLine", 1, 8),
        new("slab_panel", "Slab Panel", 3, 7, 70), new("support_line", "Support Line", 4, 8, 80)];

    /// <summary>True for a file whose records ETABS's own saves show: any ETABS file this app writes into.</summary>
    public static bool PanelsProven(ProgramModel file) => file.File.Program.StartsWith("ETABS", StringComparison.Ordinal);

    /// <summary>The record this file's program is given for a kind.</summary>
    static PanelRecord? PanelRecordFor(ProgramModel file, string kind) => PanelRecords.FirstOrDefault(r => r.Kind == kind && r.Object > 0 == PanelsProven(file));

    /// <summary>The names of those still in the older guess in an ETABS file, which ETABS may not open.</summary>
    internal static HashSet<string> GuessedPanels(ProgramModel file) => !PanelsProven(file) ? []
        : [.. PanelsOf(file).Where(p => p.Record.Object == 0).Select(p => p.Record.Kind + "|" + p.Item.Field("Name")!.Text)];

    /// <summary>The kinds (PanelObjects.Kind.Key) this file itself has a known place for.</summary>
    public static IReadOnlySet<string> PanelPlaces(ProgramModel file) =>
        PanelRecords.Where(r => PanelListOf(file, r) is not null).Select(r => r.Kind).ToHashSet(StringComparer.Ordinal);

    static Value? PanelListOf(ProgramModel file, PanelRecord record)
    {
        // SAFE takes new kinds of record from the Engine in 20.1's and 22.7's files only; in another they stay beside it, and the rest is saved.
        if (file.File.Program.StartsWith("SAFE", StringComparison.Ordinal) && !IsSafe20File(file) && !Safe227Records.Is(file.File.Program, file.Version)) return null;
        var lists = file.Section(ObjectsSection).Items ?? [];
        // A list of something else is not this one's; an ETABS or SAFE older than the twelve lists has no place for it.
        return lists.Find(l => l.Items?.Exists(r => r.Class == record.Class) == true)
            ?? (lists.Count > SlabRebarList && lists[record.List] is var own && (own.Items is not { Count: > 0 } held || held.TrueForAll(i => PanelRecords.Any(r => r.List == record.List && r.Class == i.Class))) ? own : null);
    }

    static IEnumerable<(PanelRecord Record, Value Item)> PanelsOf(ProgramModel file) =>
        PanelRecords.SelectMany(r => (PanelListOf(file, r)?.Items ?? []).Where(v => v.Class == r.Class && v.Format == r.Format).Select(v => (r, v)));

    /// <summary>The story number each keeps, counted from the top as a slab rebar's.</summary>
    IEnumerable<Value> PanelStories() => PanelsOf(Model).Where(p => p.Record.Object == 0).Select(p => p.Item.Field("Story")!);

    /// <summary>The joints ETABS's slab panels and support lines stand on, numbered like a strip's.</summary>
    IEnumerable<Value> PanelJoints() => PanelsOf(Model).Where(p => p.Record.Object > 0).SelectMany(p => p.Item.Field("Corners")!.Items ?? []);

    /// <summary>The name the Engine calls one by. ETABS gives a support line on Layer B the name of one on Layer A (both "1", V1-support-B, 2026-12-31),
    /// so the second of a name is "1 (2)": by one name the Engine kept one of them, and every save of such a file was refused.</summary>
    static string PanelName(IReadOnlyList<Value> items, Value item)
    {
        var name = item.Field("Name")!.Text ?? "";
        var same = items.Where(v => v.Class == item.Class && v.Field("Name")?.Text == name).ToList();
        var place = same.IndexOf(item);
        if (place <= 0) return name;
        for (var n = place + 1; ; n++) if (items.All(v => v.Field("Name")?.Text != $"{name} ({n})")) return $"{name} ({n})";
    }

    /// <summary>The names of a kind that stand twice in the file, as the Engine calls them, each with its record's GUID and layer (ETABS's only).</summary>
    internal static IEnumerable<(string Kind, string Name, string? Guid, long Layer)> PanelIds(ProgramModel file) =>
        PanelsOf(file).Where(p => p.Record.Object > 0).Select(p => (p.Record.Class, PanelName(PanelListOf(file, p.Record)!.Items!, p.Item), p.Item.Field("Guid")?.Text, p.Item.Field("On4")?.Number ?? 0));

    /// <summary>True when two of a kind have one name in the file.</summary>
    internal static bool PanelNamedTwice(ProgramModel file, string kind) =>
        PanelsOf(file).Where(p => p.Record.Kind == kind).GroupBy(p => p.Item.Field("Name")?.Text).Any(g => g.Count() > 1);

    /// <summary>Gives each its own name, before a save that changes one of them.</summary>
    internal void NamePanelsApart(string kind)
    {
        foreach (var (item, name) in PanelsOf(Model).Where(p => p.Record.Kind == kind).Select(p => (p.Item, PanelName(PanelListOf(Model, p.Record)!.Items!, p.Item))).ToList())
            if (item.Field("Name")!.Text != name) SetText(item.Field("Name")!, name);
        Changed();
    }

    /// <summary>The file's slab panels and support lines: kind, name, story, corners in plan and a support line's layer (null where the record has none: a panel, SAFE's guess).</summary>
    public static List<(string Kind, string Name, string Story, List<double[]> Points, string? Layer)> Panels(ProgramModel file, StructuralModel m) =>
        PanelsOf(file).Select(p =>
        {
            var name = PanelName(PanelListOf(file, p.Record)!.Items!, p.Item);
            if (p.Record.Object > 0)
            {
                var joints = file.Section(ObjectsSection).Items![JointList].Items ?? [];
                var corners = (p.Item.Field("Corners")!.Items ?? []).Where(c => c.Number >= 1 && c.Number <= joints.Count).Select(c => joints[(int)c.Number - 1].Items!).ToList();
                var on = corners.Count == 0 ? 0 : m.Stories.Count - (int)corners[0][JStory].Number;
                return (p.Record.Kind, name, on > 0 && on < m.Stories.Count ? m.Stories[on].Name : "", corners.Select(j => new[] { j[JX].Double, j[JY].Double }).ToList(), p.Record.Kind == "support_line" ? LayerWord(p.Item.Field("On4")!.Number) : null);
            }
            var level = m.Stories.Count - (int)p.Item.Field("Story")!.Number;
            var (x, y) = (p.Item.Field("X")!.Items ?? [], p.Item.Field("Y")!.Items ?? []);
            return (p.Record.Kind, name, level > 0 && level < m.Stories.Count ? m.Stories[level].Name : "", x.Zip(y, (a, b) => new[] { a.Double, b.Double }).ToList(), null);
        }).ToList();

    /// <summary>A support line's layer by its number: A 1 and B 2 (ULT3 and V1-support-B, saved by ETABS Ultimate), and Other 0, as ETABS's
    /// design strip and slab rebar on layer Other have it (U29, 2026-12-31).</summary>
    internal static string LayerWord(long number) => number switch { 1 => "A", 2 => "B", _ => "Other" };
    static int LayerNumber(string layer) => layer switch { "A" => 1, "B" => 2, _ => 0 };

    /// <summary>Draws one, or gives the one of that name its new story and corners in place.</summary>
    public void SetPanel(StructuralModel m, string kind, PanelObjects.Item item)
    {
        var record = PanelRecordFor(Model, kind);
        if (record is null || PanelListOf(Model, record) is not { } list) throw Refused($"{PanelObjects.Of(kind).Word} {item.Name}, which this file has no list for");
        SetPanel(m, record, list, item);
    }

    void SetPanel(StructuralModel m, PanelRecord record, Value list, PanelObjects.Item item)
    {
        var level = m.StoryIndex(item.Story);
        if (level < 1) throw Refused($"{PanelObjects.Of(record.Kind).Word} {item.Name} on {item.Story}, which is not a floor of the model");
        var items = list.Items ??= [];
        if (record.Object > 0) { SetPanelOnJoints(m, record, items, item, level); return; }
        var v = items.Find(r => r.Class == record.Class && r.Field("Name")?.Text == item.Name);
        if (v is null)
        {
            v = Blank(record.Class, record.Format);
            SetText(v.Field("Name")!, item.Name);
            v.Items![v.Items.IndexOf(v.Field("Story")!) + 1].Number = 1;
            v.Field("On")!.Number = v.Field("On2")!.Number = 1;
            items.Add(v);
        }
        v.Field("Story")!.Number = m.Stories.Count - level;
        v.Field("NumPoints")!.Number = item.Points.Count;
        v.Field("X")!.Items = item.Points.Select(p => Dbl(p[0])).ToList();
        v.Field("Y")!.Items = item.Points.Select(p => Dbl(p[1])).ToList();
        // What of the old analysis mesh lay in it: the program works it out again, as a panel not analysed yet has none.
        foreach (var name in new[] { "Areas", "Joints" }) if (v.Field("Num" + name) is { } count) { count.Number = 0; v.Field(name)!.Items = null; }
        Changed();
    }

    /// <summary>ETABS's own: on the joints at its corners, one made where none is, which name it back. Its perimeter, area, centre and inertia
    /// are in the record as ETABS works them out (ULT2: 6 by 6 m, 24 m, 36 m2, at 3, 3); the mesh in it is for the next analysis to find.</summary>
    void SetPanelOnJoints(StructuralModel m, PanelRecord record, List<Value> items, PanelObjects.Item item, int level)
    {
        items.RemoveAll(r => r.Class != record.Class && r.Field("Name")?.Text == item.Name); // the older guess of the same one
        var z = m.Elevation(level);
        var names = item.Points.Select(p => JointAt(p[0], p[1], z) ?? AddJoint(p[0], p[1], z)).ToList();
        var joints = List(ObjectsSection, JointList, "joints");
        var through = names.Select(n => Find(joints, JName, n, "joint", "Joint", 8)).ToList();
        var v = items.Find(r => r.Class == record.Class && r.Field("Name")?.Text == item.Name);
        if (v is null)
        {
            v = Blank(record.Class, record.Format);
            SetText(v.Field("Guid")!, Guid.NewGuid().ToString("D"));
            SetText(v.Field("Name")!, item.Name);
            foreach (var on in new[] { "On", "On2", "On3", "On4", "On5" }) if (v.Field(on) is { } f) f.Number = 1;
            foreach (var (name, second) in new[] { ("Shown", 1), ("Shown2", 0) }) v.Field(name)!.Items = [.. Enumerable.Range(0, 10).Select(k => new Value { Kind = Kind.Byte, Number = k == 1 ? second : 1 })];
            items.Add(v);
        }
        else DisconnectPanel(joints, record, v, items.IndexOf(v) + 1);
        v.Field("NumPoints")!.Number = through.Count;
        // One on a layer not known here keeps its number.
        if (record.Kind == "support_line" && LayerWord(v.Field("On4")!.Number) != item.Layer) v.Field("On4")!.Number = LayerNumber(item.Layer);
        v.Field("Corners")!.Items = through.Select(j => new Value { Kind = Kind.Int32, Number = joints.IndexOf(j) + 1 }).ToList();
        foreach (var name in new[] { "Areas", "Joints", "Other" }) if (v.Field("Num" + name) is { } count) { count.Number = 0; v.Field(name)!.Items = null; }
        if (v.Field("Axes") is { } axes)
        {
            (axes.Rows, axes.Columns) = (3, 3);
            axes.Items = [.. Enumerable.Range(0, 9).Select(k => Dbl(k % 4 == 0 ? 1 : 0))];
            var (perimeter, area, x, y, inertia) = PlanShape(item.Points);
            foreach (var (name, value) in new[] { ("Perimeter", perimeter), ("Area", area), ("X", x), ("Y", y), ("Inertia", inertia) }) SetDouble(v.Field(name)!, value);
        }
        foreach (var joint in through.Distinct()) Connect(joint, record.Object, items.IndexOf(v) + 1);
        Changed();
    }

    /// <summary>A plan polygon's perimeter, area, centre and polar inertia about it.</summary>
    internal static (double Perimeter, double Area, double X, double Y, double Inertia) PlanShape(IReadOnlyList<double[]> points)
    {
        double around = 0, twice = 0, sx = 0, sy = 0, polar = 0;
        // From the first corner, so far from the origin loses no digits.
        var (ox, oy) = (points[0][0], points[0][1]);
        for (var i = 0; i < points.Count; i++)
        {
            var (p, q) = (points[i], points[(i + 1) % points.Count]);
            double x1 = p[0] - ox, y1 = p[1] - oy, x2 = q[0] - ox, y2 = q[1] - oy, cross = x1 * y2 - x2 * y1;
            around += Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
            twice += cross; sx += (x1 + x2) * cross; sy += (y1 + y2) * cross;
            polar += cross * (x1 * x1 + x1 * x2 + x2 * x2 + y1 * y1 + y1 * y2 + y2 * y2);
        }
        if (twice == 0) return (around, 0, ox, oy, 0);
        var (cx, cy) = (sx / (3 * twice), sy / (3 * twice));
        return (around, Math.Abs(twice / 2), ox + cx, oy + cy, Math.Abs(polar / 12 - twice / 2 * (cx * cx + cy * cy)));
    }

    void DisconnectPanel(List<Value> joints, PanelRecord record, Value v, int number)
    {
        foreach (var n in (v.Field("Corners")!.Items ?? []).Select(c => (int)c.Number).Distinct().Where(n => n >= 1 && n <= joints.Count))
        {
            var (types, numbers) = Connections(joints[n - 1]);
            for (var k = (types.Items?.Count ?? 0) - 1; k >= 0; k--) if (types.Items![k].Number == record.Object && numbers.Items![k].Number == number) { types.Items.RemoveAt(k); numbers.Items.RemoveAt(k); }
            if (types.Items is { Count: 0 }) { types.Items = null; numbers.Items = null; }
            joints[n - 1].Items![JConnected].Number = types.Items?.Count ?? 0;
        }
    }

    /// <summary>Takes one of ETABS's own out: its joints name it no more, and those after it are one lower.</summary>
    void RemovePanel(PanelRecord record, List<Value> items, int at)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        DisconnectPanel(joints, record, items[at], at + 1);
        items.RemoveAt(at);
        foreach (var joint in joints)
        {
            var (types, numbers) = Connections(joint);
            for (var k = 0; k < (types.Items?.Count ?? 0); k++) if (types.Items![k].Number == record.Object && numbers.Items![k].Number > at + 1) numbers.Items[k].Number--;
        }
    }

    /// <summary>Takes every slab panel and support line record of the guess out of the file: for a copy the program surely opens. Nothing else changes.</summary>
    public static bool TakePanelsOut(ProgramModel file)
    {
        var found = false;
        foreach (var record in PanelRecords.Where(r => r.Object == 0))
            if (PanelListOf(file, record) is { Items: { Count: > 0 } items } list && items.RemoveAll(r => r.Class == record.Class) > 0) { found = true; if (items.Count == 0) list.Items = null; }
        return found;
    }

    /// <summary>Deletes one by name.</summary>
    public void DeletePanel(string kind, string name)
    {
        var record = PanelRecordFor(Model, kind)!;
        var list = PanelListOf(Model, record);
        var at = record.Object == 0 ? -1 : list?.Items?.FindIndex(r => r.Class == record.Class && r.Field("Name")?.Text == name) ?? -1;
        if (at >= 0) RemovePanel(record, list!.Items!, at);
        else if (list?.Items?.RemoveAll(r => r.Field("Name")?.Text == name) is not > 0) throw Refused($"{PanelObjects.Of(kind).Word} {name}, which the file has not got");
        if (list!.Items!.Count == 0) list.Items = null;
        Changed();
    }
}
