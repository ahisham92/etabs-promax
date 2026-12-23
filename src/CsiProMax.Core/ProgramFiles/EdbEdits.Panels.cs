using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Slab panels and support lines (PanelObjects) as records of the program's own file (Ahmed 2026-12-23: "build them so that
/// when we test them they can be correct"). The nearest evidence there is: SAFE 16 kept a slab panel as an S_PanelObject@2
/// record (18 of them in three SAFE 16.02 files): its name, its story, 1, the number of corners, their X and Y, the
/// areas and the joints of the analysis mesh in it (none before a run), and two bytes 1. The story, the 1, the number of points and
/// the X and Y stand in the same order in SAFE 20.1's and ETABS 23.2's own SlabRebar@3. No file shows a support line's record.
/// ETABS and SAFE find what to read by the class's name, so a record they don't know could stop them opening the whole model. A
/// kind is therefore written only where its place is known: in the list of section 4 that holds such records in the file itself,
/// or the one given here in <see cref="PanelRecord.List"/> once a save of the program shows it. Until then it is kept beside
/// the file (PanelsKept). When that save comes: its layout goes into layouts-etabs.txt with these field names, its class,
/// format and list go here, and reading, writing, changing and deleting it all follow.
/// </summary>
public sealed partial class EdbEdits
{
    internal sealed record PanelRecord(string Kind, string Class, int Format, int? List);

    internal static readonly IReadOnlyList<PanelRecord> PanelRecords = [new("slab_panel", "S_PanelObject", 2, null)];

    /// <summary>The kinds (PanelObjects.Kind.Key) this file itself has a known place for.</summary>
    public static IReadOnlySet<string> PanelPlaces(ProgramModel file) =>
        PanelRecords.Where(r => PanelListOf(file, r) is not null).Select(r => r.Kind).ToHashSet(StringComparer.Ordinal);

    static Value? PanelListOf(ProgramModel file, PanelRecord record)
    {
        var lists = file.Section(ObjectsSection).Items ?? [];
        return lists.Find(l => l.Items?.Exists(r => r.Class == record.Class) == true) ?? (record.List is { } at && at < lists.Count ? lists[at] : null);
    }

    static IEnumerable<(PanelRecord Record, Value Item)> PanelsOf(ProgramModel file) =>
        PanelRecords.SelectMany(r => (PanelListOf(file, r)?.Items ?? []).Where(v => v.Class == r.Class && v.Format == r.Format).Select(v => (r, v)));

    /// <summary>The story number each keeps, counted from the top as a slab rebar's.</summary>
    IEnumerable<Value> PanelStories() => PanelsOf(Model).Select(p => p.Item.Field("Story")!);

    /// <summary>The file's slab panels and support lines: kind, name, story and corners in plan.</summary>
    public static List<(string Kind, string Name, string Story, List<double[]> Points)> Panels(ProgramModel file, StructuralModel m) =>
        PanelsOf(file).Select(p =>
        {
            var level = m.Stories.Count - (int)p.Item.Field("Story")!.Number;
            var (x, y) = (p.Item.Field("X")!.Items ?? [], p.Item.Field("Y")!.Items ?? []);
            return (p.Record.Kind, p.Item.Field("Name")!.Text ?? "", level > 0 && level < m.Stories.Count ? m.Stories[level].Name : "", x.Zip(y, (a, b) => new[] { a.Double, b.Double }).ToList());
        }).ToList();

    /// <summary>Draws one, or gives the one of that name its new story and corners in place.</summary>
    public void SetPanel(StructuralModel m, string kind, PanelObjects.Item item)
    {
        var record = PanelRecords.FirstOrDefault(r => r.Kind == kind);
        if (record is null || PanelListOf(Model, record) is not { } list) throw Refused($"{PanelObjects.Of(kind).Word} {item.Name}, which this file shows no record of");
        SetPanel(m, record, list, item);
    }

    /// <summary>The same into a list named by its place: only for a test file of a record not proven yet, never for a user's model.</summary>
    public void TryPanel(StructuralModel m, string kind, int list, PanelObjects.Item item) =>
        SetPanel(m, PanelRecords.First(r => r.Kind == kind), Model.Section(ObjectsSection).Items![list], item);

    void SetPanel(StructuralModel m, PanelRecord record, Value list, PanelObjects.Item item)
    {
        var level = m.StoryIndex(item.Story);
        if (level < 1) throw Refused($"{PanelObjects.Of(record.Kind).Word} {item.Name} on {item.Story}, which is not a floor of the model");
        var items = list.Items ??= [];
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
        foreach (var name in new[] { "Areas", "Joints" }) { v.Field("Num" + name)!.Number = 0; v.Field(name)!.Items = null; }
        Changed();
    }

    /// <summary>Deletes one by name.</summary>
    public void DeletePanel(string kind, string name)
    {
        var list = PanelListOf(Model, PanelRecords.First(r => r.Kind == kind));
        if (list?.Items?.RemoveAll(r => r.Field("Name")?.Text == name) is not > 0) throw Refused($"{PanelObjects.Of(kind).Word} {name}, which the file has not got");
        if (list.Items.Count == 0) list.Items = null;
        Changed();
    }
}
