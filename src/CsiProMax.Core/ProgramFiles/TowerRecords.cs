using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// ETABS's own file with several towers (Options > Allow Multiple Towers, ETABS 23.2's saves T0 to T7B of 2026-12-31). Every tower
/// has its own list of stories, and a joint, frame or area says its tower beside its story, counted from that tower's top. The
/// reader and every step of the writer know one list of stories, so a section is turned as it is read: the towers' stories one
/// after the other, the first tower's top first, as the text file lists them, each story and grid system under its full name
/// ("T2-Story3", "T2-G1"). It is turned back as it is written. A record whose tower is not known to be read so is refused by name.
/// </summary>
public static class TowerRecords
{
    internal const int FirstTower = 33, SystemCount = 34, Systems = 35, OtherTowers = 48;
    const int GroupTower = 0, GroupSystemCount = 1, GroupSystems = 2;
    internal const int TowerName = 1, TowerColour = 3, TowerNotes = 4, GuideCount = 6, GuideListLength = 7, Guides = 8, StoryCount = 9, StoryList = 10;
    const int StorySimilar = 2;

    /// <summary>The records that say their tower right after their story, and right before it.</summary>
    static readonly HashSet<string> After = ["Joint", "Frame", "Shell", "LineStrinGauge", "QuadStrainGauge", "S_PanelObject", "SupportLine", "S_TendonObject"],
        Before = ["SelectedStory", "WallOverwrite", "SpandrelOverwrite", "WalkingVibration"];

    /// <summary>The records of the file's towers, in order: the first in its own place, the others in groups after it.</summary>
    internal static List<Value> TowersOf(Value s1) => s1.Items is not { Count: > FirstTower } f ? []
        : [.. (f[FirstTower].Items ?? []).Where(t => t.Class == "Tower"), .. (f.ElementAtOrDefault(OtherTowers)?.Items ?? []).Where(g => g.Kind == Kind.Group).Select(g => g.Items![GroupTower]).Where(t => t.Class == "Tower")];

    /// <summary>The list of each tower's grid systems.</summary>
    internal static List<Value> SystemLists(Value s1) => s1.Items is not { Count: > Systems } f ? []
        : [f[Systems], .. (f.ElementAtOrDefault(OtherTowers)?.Items ?? []).Where(g => g.Kind == Kind.Group).Select(g => g.Items![GroupSystems])];

    /// <summary>A tower's stories, top first and its base last, without the empty one an older version can leave below it.</summary>
    /// <summary>Takes out the guide a cutting plane drawn on the levels leaves among a tower's own (T4; ETABS drops it itself at the
    /// next change of the towers, T6 and T7). Its place in the list is empty then.</summary>
    internal static void DropCuttingPlane(Value tower)
    {
        var t = tower.Items!;
        if (t[Guides].Items is not { Count: > 1 } guides || guides.FindIndex(g => g.Class == "Guide" && g.Items![0].Text == "Cutting Plane") is not (>= 0 and var at)) return;
        guides.RemoveAt(at);
        t[GuideCount].Number--;
        if (guides[^1].Class is not null) guides.Add(new Value { Kind = guides[0].Kind });
        t[GuideListLength].Number = guides.Count;
    }

    internal static List<Value> StoriesOf(Value tower)
    {
        var all = tower.Items![StoryList].Items ?? [];
        return all.Count > 1 && all[^1].Field("Name")?.Text is null or "~NothingString~" ? all.GetRange(0, all.Count - 1) : all;
    }

    /// <summary>Whether Options > Allow Multiple Towers is on in the file.</summary>
    public static bool Allowed(Value s1) => s1.All("ProjectInformation").FirstOrDefault()?.Items is { Count: > ProjectAllows } f && f[ProjectAllows].Number == 1;
    const int ObjectsSection = 4;
    internal const int ProjectAllows = 23, ProjectTowers = 14;

    /// <summary>A section just read, turned when the file has several towers.</summary>
    public static Value Of(Func<Value> first, int section, Value values)
    {
        var s1 = section == 1 ? values : first();
        if (TowersOf(s1).Count > 1) Up(section, values, [.. TowersOf(s1).Select(t => StoriesOf(t).Count)]);
        return values;
    }

    internal static void Up(int section, Value values, IReadOnlyList<int> counts)
    {
        var starts = Starts(counts);
        Turn(section, values, starts, (tower, story, what) =>
        {
            if (tower < 1 || tower > counts.Count) throw new InvalidDataException($"{what} is in tower {tower} of {counts.Count}: not known how ETABS says it, so the file is not opened.");
            return (tower, story + starts[tower - 1]);
        }, up: true);
    }

    internal static void Down(int section, Value values, IReadOnlyList<int> counts)
    {
        var starts = Starts(counts);
        Turn(section, values, starts, (_, story, what) =>
        {
            for (var t = counts.Count; t >= 1; t--) if (story > starts[t - 1]) return story <= starts[t - 1] + counts[t - 1] ? (t, story - starts[t - 1]) : throw new InvalidDataException($"{what} is on a story no tower has.");
            throw new InvalidDataException($"{what} is on no story.");
        }, up: false);
    }

    static int[] Starts(IReadOnlyList<int> counts) => [.. counts.Select((_, i) => counts.Take(i).Sum())];

    static void Turn(int section, Value values, int[] starts, Func<long, long, string, (long Tower, long Story)> place, bool up)
    {
        if (section == 1)
        {
            var towers = TowersOf(values);
            var lists = SystemLists(values);
            for (var t = 0; t < towers.Count; t++)
            {
                var prefix = towers[t].Items![TowerName].Text + "-";
                foreach (var s in StoriesOf(towers[t]))
                {
                    Named(s.Field("Name")!, prefix, up);
                    if (s.Items![StorySimilar].Number > 0) s.Items[StorySimilar].Number += up ? starts[t] : -starts[t];
                }
                foreach (var g in lists[t].Items ?? [])
                {
                    if (g.Class != "GridSystem") continue;
                    Named(g.Field("Name")!, prefix, up);
                    Range(g, up ? starts[t] : -starts[t]);
                }
            }
        }
        if (section != 1)
            foreach (var (record, tower, story) in Pairs(section, values))
                if (story.Number > 0) (tower.Number, story.Number) = place(tower.Number, story.Number, $"{record.Class} {record.Field("Name")?.Text}".Trim());
    }

    /// <summary>Every place in a section that says a story, with the tower beside it.</summary>
    internal static IEnumerable<(Value Record, Value Tower, Value Story)> Pairs(int section, Value values)
    {
        if (section == ObjectsSection && values.Items is { Count: > EdbModel.StripList } lists && lists[EdbModel.StripList].Items is { } strips && strips.Exists(x => x.Class is not null))
            throw new InvalidDataException("Design strips in a model with several towers: how ETABS keeps their towers is not known yet, so the file is not opened.");
        var found = new List<(Value, Value, Value)>();
        void Pair(Value record, int tower, int story)
        {
            var f = record.Items!;
            if (tower < 0 || tower >= f.Count || f[tower].Kind != Kind.Int32) throw new InvalidDataException($"{record.Class} of format {record.Format} in a model with several towers: not known where it says its tower.");
            found.Add((record, f[tower], f[story]));
        }
        void Walk(Value v)
        {
            if (v.Class is { } cls)
            {
                // Seen in no save with several towers yet: where they say their tower is not known.
                if (cls == "UserLateralLoadSet" && v.Items is { } rows && rows[0].Number > 0) throw new InvalidDataException("User loads of a load pattern in a model with several towers: how ETABS keeps their towers is not known yet, so the file is not opened.");
                var at = After.Contains(cls) || Before.Contains(cls) ? v.Items?.FindIndex(x => x.Name is "Story" or "StoryNumber") ?? -1 : -1;
                if (at >= 0) Pair(v, After.Contains(cls) ? at + 1 : at - 1, at);
                else if (section == ObjectsSection && cls is ("Link" or "SlabRebar")) Pair(v, 3, 2);
                else if (cls == "AutoSeismicLoad") { Pair(v, 19, 20); Pair(v, 21, 22); }
                else if (cls == "AutoWindLoad") { Pair(v, 10, 11); Pair(v, 12, 13); }
            }
            if (v.Items is { Count: > 0 } items) foreach (var x in items) if (!x.Closed && (x.Class is not null || x.Items is not null)) Walk(x);
        }
        Walk(values);
        return found;
    }

    static void Named(Value name, string prefix, bool up)
    {
        var text = name.Text;
        if (up) name.Bytes = System.Text.Encoding.UTF8.GetBytes(prefix + text);
        else if (text.StartsWith(prefix, StringComparison.Ordinal)) name.Bytes = System.Text.Encoding.UTF8.GetBytes(text[prefix.Length..]);
        else throw new InvalidDataException($"{text} does not say its tower {prefix[..^1]}.");
    }

    /// <summary>The story range of a grid system: its last nine bytes, a flag, then the top and bottom story (EdbEdits.SetStoryRange).</summary>
    internal static void Range(Value system, int by)
    {
        var f = system.Items!;
        var tail = new byte[9];
        BitConverter.GetBytes((int)f[^3].Number).CopyTo(tail, 0); BitConverter.GetBytes((int)f[^2].Number).CopyTo(tail, 4); tail[8] = (byte)f[^1].Number;
        int top = BitConverter.ToInt32(tail, 1), bottom = BitConverter.ToInt32(tail, 5);
        if (top <= 0 && bottom <= 0) return;
        BitConverter.GetBytes(top + by).CopyTo(tail, 1); BitConverter.GetBytes(bottom + by).CopyTo(tail, 5);
        (f[^3].Number, f[^2].Number, f[^1].Number) = (BitConverter.ToInt32(tail, 0), BitConverter.ToInt32(tail, 4), tail[8]);
    }
}
