using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>
/// Grid lines written straight into the .EDB (Ahmed 2026-12-05: every Engine button saves into his run copy, add_grids and
/// define_grids included). A grid system (GridSystem@2, section 1 field 35) keeps its X lines in field 7 and its Y lines in
/// field 8, each a Guide@2 with its count in fields 4 and 5. A guide holds its name, a GUID, a block of 72 bytes with the
/// ordinate from byte 8, a colour, and 20 bytes for its bubble: a flag, the size (bytes 1-8), the end (byte 9: 1 start,
/// 2 end) and whether it shows (byte 13). Moving and adding a line are series 3's 166 and 167, proven on the PC
/// (ETABS 23.2 opened both with the tables of its own saves).
/// </summary>
public sealed partial class EdbEdits
{
    const int GuideOrdinate = 8, GuideBubbleEnd = 9, GuideVisible = 13;
    const int GridSystemList = 35, GridXList = 7, GridYList = 8, GridXCount = 4, GridYCount = 5, GridOtherList = 9;

    List<Value> GridSystems()
    {
        var systems = Model.Section(1).Items is { Count: > GridSystemList } s1 ? s1[GridSystemList].Items : null;
        if (systems is null || systems.Count == 0) throw NoTemplate("a grid system");
        foreach (var g in systems) if (!Is(g, "GridSystem", 2)) throw Refused($"grid system {g.Field("Name")?.Text}, which is not of format 2");
        return systems;
    }

    /// <summary>The grid system by name, or the model's first for null or "".</summary>
    Value GridSystem(string? system)
    {
        var systems = GridSystems();
        if (string.IsNullOrEmpty(system)) return systems[0];
        return systems.FirstOrDefault(g => g.Field("Name")!.Text == system) ?? throw new InvalidDataException($"The model has no grid system {system}.");
    }

    // A cylindrical system keeps its R lines (radii) where a cartesian one has X and its T lines (angles, degrees) where
    // it has Y (G4 of E7, 2026-12-14).
    static (int List, int Count) GridListOf(string direction) => direction.ToUpperInvariant() switch
    {
        "X" or "R" => (GridXList, GridXCount),
        "Y" or "T" => (GridYList, GridYCount),
        _ => throw Refused($"a grid line of direction {direction}; X and Y lines of a cartesian system and R and T lines of a cylindrical one are written"),
    };

    /// <summary>The grid lines of the model's one grid system, X lines then Y lines, each with the place of its count
    /// (the line's name alone, as series 3 gave it).</summary>
    (Value System, List<Value> Lines, int CountField) GridLines(string id)
    {
        foreach (var system in GridSystems())
            foreach (var (list, count) in new[] { (GridXList, GridXCount), (GridYList, GridYCount) })
                if (system.Items![list].Items is { } lines && lines.Any(l => l.Field("Name")?.Text == id)) return (system, lines, count);
        throw new InvalidDataException($"The model has no grid line {id}.");
    }

    (Value System, List<Value> Lines, int CountField) GridLines(string? system, string direction)
    {
        var g = GridSystem(system);
        var (list, count) = GridListOf(direction);
        var cylindrical = g.Items![GridSystemType].Number == 2;
        if (cylindrical != direction.ToUpperInvariant() is "R" or "T")
            throw Refused($"a {direction} grid line in {(cylindrical ? "cylindrical" : "cartesian")} grid system {g.Field("Name")!.Text}");
        var lines = g.Items![list].Items ?? [];
        return (g, lines, count);
    }

    static Value Guide(List<Value> lines, string id)
    {
        var guide = lines.FirstOrDefault(l => l.Field("Name")?.Text == id) ?? throw new InvalidDataException($"The model has no grid line {id}.");
        if (!IsGuide(guide)) throw Refused($"grid line {id}, which is not a guide of format 2");
        return guide;
    }

    static bool IsGuide(Value v) => Is(v, "Guide", 2) && v.Items!.Count >= 5 && v.Items[2].Bytes.Length == 72 && v.Items[4].Bytes.Length == 20;

    /// <summary>Moves a grid line to another ordinate in the file's length (166 of series 3: B from 6 to 6.5 m), kept in
    /// the guide's block of bytes from byte 8. Objects on the line stay where they are, as the program left them.</summary>
    public void SetGridOrdinate(string id, double ordinate)
    {
        var (_, lines, _) = GridLines(id);
        SetGridOrdinate(Guide(lines, id), ordinate);
    }

    /// <summary>Moves a grid line of a named system and direction.</summary>
    public void SetGridOrdinate(string? system, string direction, string id, double ordinate)
    {
        var (_, lines, _) = GridLines(system, direction);
        SetGridOrdinate(Guide(lines, id), ordinate);
    }

    void SetGridOrdinate(Value guide, double ordinate)
    {
        BitConverter.GetBytes(ordinate).CopyTo(guide.Items![2].Bytes, GuideOrdinate);
        Changed();
    }

    /// <summary>Adds a grid line as a copy of another of the same direction at its own ordinate (167 of series 3: D at
    /// 18 m after C), and counts it.</summary>
    public void AddGridLine(string id, string like, double ordinate)
    {
        var (system, lines, count) = GridLines(like);
        if (lines.Any(l => l.Field("Name")?.Text == id)) throw Refused($"a second grid line {id}");
        AppendGuide(system, lines, count, Guide(lines, like), id, ordinate, null, null);
    }

    /// <summary>Adds a grid line to a system in a direction, with its bubble at the start or end and shown or not (null:
    /// as the line copied). The copy is a line of the same direction in the system (167), else one of the other direction
    /// with its bubble end set, else the system's own guide in field 9 (a system with no lines yet, as Ahmed's run copy's G1).</summary>
    public void AddGridLine(string? system, string direction, string id, double ordinate, bool? bubbleAtEnd, bool? visible)
    {
        var (g, lines, count) = GridLines(system, direction);
        if (lines.Any(l => l.Field("Name")?.Text == id)) throw Refused($"a second {direction} grid line {id} in {g.Field("Name")!.Text}");
        var other = g.Items![GridListOf(direction).List == GridXList ? GridYList : GridXList].Items ?? [];
        // A system just added has none of its own: another system's line then (2026-12-14).
        var template = lines.LastOrDefault(IsGuide) ?? other.LastOrDefault(IsGuide) ?? (g.Items[GridOtherList].Items ?? []).LastOrDefault(IsGuide)
            ?? GridSystems().SelectMany(s => (s.Items![GridXList].Items ?? []).Concat(s.Items[GridYList].Items ?? [])).LastOrDefault(IsGuide)
            ?? throw NoTemplate($"a grid line of {g.Field("Name")!.Text}");
        // A line of the other direction, or the system's own guide, has its bubble where that kind has it: the X lines'
        // at the end and the Y lines' at the start, as ETABS gave them (00-base).
        // A cylindrical system's R and T lines both have theirs at the end (E7's G4).
        bubbleAtEnd ??= lines.Contains(template) ? null : !direction.Equals("Y", StringComparison.OrdinalIgnoreCase);
        AppendGuide(g, lines, count, template, id, ordinate, bubbleAtEnd, visible);
    }

    void AppendGuide(Value system, List<Value> lines, int count, Value template, string id, double ordinate, bool? bubbleAtEnd, bool? visible)
    {
        var copy = template.Clone();
        SetText(copy.Items![0], id);
        SetText(copy.Items[1], Guid.NewGuid().ToString("D"));
        BitConverter.GetBytes(ordinate).CopyTo(copy.Items[2].Bytes, GuideOrdinate);
        SetBubble(copy, bubbleAtEnd, visible);
        lines.Add(copy);
        system.Items![count + (GridXList - GridXCount)].Items = lines;
        system.Items[count].Number = lines.Count;
        Changed();
    }

    static void SetBubble(Value guide, bool? atEnd, bool? visible)
    {
        var bubble = guide.Items![4].Bytes;
        if (atEnd is { } end) bubble[GuideBubbleEnd] = (byte)(end ? 2 : 1);
        if (visible is { } show) bubble[GuideVisible] = (byte)(show ? 1 : 0);
    }

    /// <summary>Sets where a grid line's bubble is and whether the line shows.</summary>
    public void SetGridBubble(string? system, string direction, string id, bool? bubbleAtEnd, bool? visible)
    {
        var (_, lines, _) = GridLines(system, direction);
        SetBubble(Guide(lines, id), bubbleAtEnd, visible);
        Changed();
    }

    /// <summary>Takes a grid line out of its system and counts the rest. Nothing else refers to a grid line: objects keep
    /// their own coordinates.</summary>
    public void DeleteGridLine(string? system, string direction, string id)
    {
        var (g, lines, count) = GridLines(system, direction);
        lines.Remove(Guide(lines, id));
        g.Items![count].Number = lines.Count;
        if (lines.Count == 0) g.Items[GridListOf(direction).List].Items = null;
        Changed();
    }
}

public sealed partial class EdbEdits
{
    /// <summary>Renames a story: its Story@3 record and its level guide in the tower (field 8), as ETABS 23.2 saved S03 of
    /// Ahmed's run copy (ST-00-GF-TOC typed over as CPM-R in Edit Stories, 2026-12-05). Objects keep the story by its place.</summary>
    public void RenameStory(string story, string name)
    {
        var stories = Stories();
        if (stories.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second story named {name}");
        var record = stories.FirstOrDefault(s => s.Field("Name")?.Text == story) ?? throw new InvalidDataException($"The model has no story {story}.");
        var tower = Model.Section(1).All("Tower").Single();
        var guides = tower.Items![8].Items?.Where(g => g.Class == "Guide" && g.Field("Name")?.Text == story).ToList() ?? [];
        if (guides.Count != 1) throw Refused($"story {story}, whose level guide is not found once in the tower");
        SetText(record.Field("Name")!, name);
        SetText(guides[0].Field("Name")!, name);
        Changed();
    }
}

public sealed partial class EdbEdits
{
    /// <summary>Gives every open view the number of levels the tower has now: a view that shows them all keeps the lowest level's
    /// number (Display 15, Limits 11) and the top elevation (Display 3), and ETABS 23.2 moved them with the stories (S01 of
    /// Ahmed's run copy 9 to 10; ST1 and ST2D of the small model 5 and 4).</summary>
    void ShowLevels(long before, double topBefore)
    {
        var levels = Model.Section(1).All("Tower").Single().Items![6].Number;
        var top = Stories()[0].Field("Elevation")!.Double;
        foreach (var view in Enumerable.Range(1, Model.SectionCount).SelectMany(s => Model.Section(s).All("WindowState")))
        {
            if (view.Field("Display") is { Items: { Count: > 15 } display })
            {
                if (display[15].Number == before) display[15].Number = levels;
                if (display[3].Kind == Kind.Double && Math.Abs(display[3].Double - topBefore) < 1e-6 * Math.Max(1, Math.Abs(topBefore))) SetDouble(display[3], top);
            }
            if (view.Field("Limits") is { Items: { Count: > 11 } limits } && limits[11].Number == before) limits[11].Number = levels;
        }
    }

    /// <summary>Adds a story above the top story with no objects on it, as ETABS 23.2 saved S01 of Ahmed's run copy
    /// (Edit Stories > Add Story above ROOF-TOC, 3 m, replicate none, 2026-12-05). Stories are numbered from the top, so
    /// every place that keeps a story by its number moves down one: each joint, frame and area, each wall's design
    /// overwrite, the auto seismic and wind loads' top and bottom stories, a grid system's own story range, a staged
    /// construction step on a story, and the tower's counts. The new story is a copy of the top one with its own name,
    /// height, elevation and GUID, not similar to any story and not a master, its diaphragm lists empty; its level guide
    /// is the top story's, at its own elevation. What was on the old top story stops being on the top (the first of a
    /// joint's field 20 flags, a frame's 127 and an area's 64 go to 0).</summary>
    public void AddStoryOnTop(string name, double height) => InsertStory(name, height, null);

    /// <summary>Inserts a story directly above <paramref name="below"/> (null: above the top story), as ETABS 23.2 saved S02
    /// of Ahmed's run copy (Edit Stories > Add Story, insert above Tunnel ROOF, 3 m, replicate none): the stories from
    /// <paramref name="below"/> down are renumbered as on top, and everything above rises by the new story's height as a
    /// story height change does (R16), the level guides of the stories above with it.</summary>
    public void InsertStory(string name, double height, string? below)
    {
        if (height <= 0) throw Refused($"a story height of {N(height)}");
        var stories = Stories();
        if (!stories.All(s => Is(s, "Story", 3))) throw Refused("stories not of format 3, the one S01 had");
        if (stories.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second story named {name}");
        var k = below is null ? 0 : stories.FindIndex(s => s.Field("Name")?.Text == below);
        if (k < 0) throw new InvalidDataException($"The model has no story {below}.");
        if (k == stories.Count - 1 && below is not null && k == 0) throw Refused("a model with only a base");
        var number = k + 1; // the new story's number, from the top; the story below and every one under it go one down
        var tower = Model.Section(1).All("Tower").Single();
        var t = tower.Items!;
        var (levelsBefore, topBefore, levelTextsBefore) = (t[6].Number, stories[0].Field("Elevation")!.Double, stories.Count);
        var levelTexts = LevelTextsOf(levelTextsBefore, $"story {name} added");
        TowerRecords.DropCuttingPlane(tower);
        var under = stories[k];
        var underName = under.Field("Name")!.Text;
        var guides = t[8].Items ?? throw NoTemplate("the tower's level guides");
        var underGuide = guides.FirstOrDefault(g => g.Class == "Guide" && g.Field("Name")?.Text == underName) ?? throw NoTemplate($"the level guide of {underName}");
        if (!IsGuide(underGuide) || guides[^1].Class is not null) throw Refused("a tower whose level guides are not as S01 had them");

        // Every check first, then the changes: a refusal leaves the model as it was.
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var shells = List(ObjectsSection, ShellList, "areas");
        foreach (var j in joints) if (!Is(j, "Joint", 8)) throw Refused($"joint {j.Items![JName].Text} of format {j.Format}");
        // SAFE 20.1's Frame@14 and Shell@28 keep the fields a new story touches where ETABS's do (the ones SetStoryHeight moves
        // there); no save of SAFE's own shows a story added (Ahmed 2026-12-23).
        foreach (var f in frames) if (!Is(f, "Frame", FrameFormat)) throw Refused($"frame {f.Items![FName].Text} of format {f.Format}");
        foreach (var s in shells) if (!Is(s, "Shell", ShellFormat)) throw Refused($"area {s.Items![SName].Text} of format {s.Format}");
        foreach (var a in Model.Section(LoadsSection).All("AutoSeismicLoad")) { if (a.Format != 10) throw Refused($"an auto seismic load of format {a.Format}"); NoEccentricityList(a); }
        foreach (var a in Model.Section(LoadsSection).All("AutoWindLoad")) if (a.Format != 11) throw Refused($"an auto wind load of format {a.Format}");

        // An object from the story below or lower up across the new level stays one object (S02 of the run copy, ETABS
        // 23.2). An end on the story directly under the new one goes up onto the new story, on a joint of its own there,
        // and its bay keeps its span (the 44 columns from Tunnel ROOF to ST-00-GF-TOC now stand on CPM-S2); a frame's end
        // lower down stays where it is and the frame's bay spans one story more (the 110 columns from the base: 2 stories
        // to 3). A bay whose span grows that a frame which does not cross shares is refused by name.
        var spans = new List<Value>();
        var lifted = new Dictionary<int, List<(int Type, int Number, Value End)>>(); // old joint (1-based) -> the ends that go up
        if (k > 0)
        {
            long JointStory(long j) => j >= 1 && j <= joints.Count ? joints[(int)j - 1].Items![JStory].Number : 0;
            bool Crosses(IEnumerable<long> ends) { var e = ends.Select(JointStory).ToList(); return e.Any(n => n < number) && e.Any(n => n >= number); }
            void Lift(Value end, int type, int objectNumber)
            {
                var j = (int)end.Number;
                var joint = joints[j - 1];
                // A support is given to a level, so it stays on the joint below as the loads of S02's joint 494 did; no save shows
                // one (single changes, 2026-12-23).
                if (joint.Items![JRestraint].Class is not null) NotProvenInEtabs($"story {name} added above a joint with a support, which stays at its level");
                if (!lifted.TryGetValue(j, out var ends)) lifted[j] = ends = [];
                ends.Add((type, objectNumber, end));
            }
            var bayLists = Model.Section(BaysSection).Items!;
            Value LineBayOf(Value f) => bayLists.ElementAtOrDefault((int)f.Items![8].Number)?.Items?.ElementAtOrDefault((int)f.Items[FBay].Number - 1) is { } bay && Is(bay, "LineBay", 1)
                ? bay : throw Refused($"frame {f.Items[FName].Text}, whose bay is not found");
            var grows = new List<Value>();
            for (var i = 0; i < frames.Count; i++)
            {
                var ends = frames[i].Items![FJoints].Items!;
                if (!Crosses(ends.Select(e => e.Number))) continue;
                foreach (var e in ends.Where(e => JointStory(e.Number) == number)) Lift(e, FrameObject, i + 1);
                if (ends.Any(e => JointStory(e.Number) > number)) grows.Add(frames[i]);
            }
            foreach (var f in grows)
            {
                var bay = LineBayOf(f);
                if (spans.Contains(bay)) continue;
                var fi = f.Items!;
                if (frames.Any(o => !grows.Contains(o) && o.Items![8].Number == fi[8].Number && o.Items[FBay].Number == fi[FBay].Number))
                    throw Refused($"a story inserted under frame {fi[FName].Text}, whose bay a frame that does not reach below the new level shares");
                spans.Add(bay);
            }
            // An area's corners on the story under the new one go up onto it as a frame's ends do; a corner lower down
            // stays, and ETABS leaves the area's bay as it was (S02: the 86 walls from the base up to ST-00-GF-TOC keep
            // their bays' 2 stories below).
            for (var i = 0; i < shells.Count; i++)
            {
                var corners = shells[i].Items![SJoints].Items!;
                if (Crosses(corners.Select(e => e.Number))) foreach (var e in corners.Where(e => JointStory(e.Number) == number)) Lift(e, AreaObject, i + 1);
            }
            foreach (var j in lifted.Keys) Connections(joints[j - 1]);
        }
        var underElevation = under.Field("Elevation")!.Double;
        var story = Fresh(under);
        SetText(story.Field("Name")!, name);
        story.Items![2].Number = 0;
        story.Items[7].Number = 0;
        // A new story's colour, the same yellow in S01 and S02 whatever the story copied had.
        if (story.Items[22].Bytes is { Length: 10 } colour) { colour[6] = 0xFF; colour[7] = 0xFF; colour[8] = 0; }
        foreach (var d in story.Items[21].Items ?? [])
            if (Is(d, "StoryDiaphragm", 1) && d.Items![2].Items is { Count: > 0 } list)
            {
                d.Items[0].Number = 0;
                d.Items[1].Number = 1;
                list.RemoveRange(1, list.Count - 1);
                list[0].Number = 0;
            }
        foreach (var s in stories) if (s.Items![2].Number >= number) s.Items[2].Number++;
        var storyList = t[10].Items ?? throw NoTemplate("the tower's stories");
        storyList.Insert(k, story);
        // The empty story an older version left below the base goes when a story is added (S01: 10 records, not 11).
        if (storyList.Count > 1 && storyList[^1].Field("Name")?.Text == "~NothingString~") storyList.RemoveAt(storyList.Count - 1);

        var guide = underGuide.Clone();
        SetText(guide.Field("Name")!, name);
        guides.Insert(guides.IndexOf(underGuide) + 1, guide);
        t[6].Number++;
        t[7].Number = guides.Count;
        t[9].Number++;

        foreach (var bay in spans) bay.Items![6].Number++;
        foreach (var j in joints) { if (j.Items![JStory].Number >= number) j.Items[JStory].Number++; if (k == 0 && j.Items[20].Items is { Count: > 0 } flags) flags[0].Number = 0; }
        foreach (var f in frames) { if (f.Items![FStory].Number >= number) f.Items[FStory].Number++; if (k == 0 && f.Items[FAt(127)].Items is { Count: > 0 } flags) flags[0].Number = 0; }
        foreach (var s in shells) { if (s.Items![SStory].Number >= number) s.Items[SStory].Number++; if (k == 0 && s.Items[64].Items is { Count: > 0 } flags) flags[0].Number = 0; }
        foreach (var n in TendonStories().Concat(GaugeStories()).Concat(PanelStories()).Concat(StripStories()).Concat(WalkingStories())) if (n.Number >= number) n.Number++;
        if (StripStories().Any(n => n.Number > number)) NotProvenInEtabs($"story {name} added above a design strip");
        // Slab rebar counts its story from the top as they do (EdbEdits.SlabRebar.cs, ETABS's own RB1).
        foreach (var n in SlabRebars().Select(r => r.Items![2])) if (n.Number >= number) n.Number++;
        foreach (var w in Model.Section(DesignSection).All("WallOverwrite")) if (w.Field("StoryNumber") is { Number: > 0 } n && n.Number >= number) n.Number++;
        foreach (var a in Model.Section(LoadsSection).All("AutoSeismicLoad")) foreach (var i in new[] { 20, 22 }) if (a.Items![i].Number >= number) a.Items[i].Number++;
        foreach (var a in Model.Section(LoadsSection).All("AutoWindLoad")) foreach (var i in new[] { 11, 13 }) if (a.Items![i].Number >= number) a.Items[i].Number++;
        foreach (var s in SelectedStories()) if (s.Number >= number) s.Number++;

        // The joints the lifted ends go to: each a copy of the joint they stood on, named by the lowest free number, on
        // the new story and still at the old level (the height change below lifts it), listing only the lifted objects
        // (S02: 44 joints at the end of the list; fields 29, 32, 47 and 48 zero).
        foreach (var (j, ends) in lifted.OrderBy(p => p.Key))
        {
            var old = joints[j - 1];
            var joint = Fresh(old);
            var f = joint.Items!;
            SetText(f[JName], FirstFreeNumber(joints, JName));
            f[JStory].Number = number;
            if (f[JRestraint].Class is not null)
                f[JRestraint] = joints.Find(x => x.Items![JRestraint].Class is null)?.Items![JRestraint].Clone() ?? throw NoTemplate("a joint without a support");
            f[JForces].Items = null; // the loads stay on the joint below (S02: joint 494's stay, 4793 has none)
            foreach (var i in new[] { 29, JAnalysisNumber, 47, JFloorMesh }) if (f[i].Kind != Kind.List) f[i].Number = 0;
            var (types, numbers) = Connections(joint);
            var sorted = ends.OrderBy(e => e.Type).ThenBy(e => e.Number).Select(e => (e.Type, e.Number)).Distinct().ToList();
            var (t0, n0) = (types.Items![0], numbers.Items![0]);
            types.Items = sorted.Select(e => Int(t0, e.Type)).ToList();
            numbers.Items = sorted.Select(e => Int(n0, e.Number)).ToList();
            f[JConnected].Number = sorted.Count;
            joints.Add(joint);
            foreach (var (type, objectNumber) in sorted) DisconnectIfListed(old, type, objectNumber);
            foreach (var e in ends) e.End.Number = joints.Count;
        }

        if (k == 0)
        {
            SetDouble(story.Field("Height")!, height);
            SetDouble(story.Field("Elevation")!, underElevation + height);
        }
        else
        {
            // Everything above rises as when the new story's height goes from 0 to its own (SetStoryHeight); its elevation
            // is kept out of the levels that move while it does.
            var above = guides.Where(g => g.Class == "Guide" && storyList.Take(k).Any(s => s.Field("Name")!.Text == g.Field("Name")?.Text)).ToList();
            SetDouble(story.Field("Height")!, 0);
            SetDouble(story.Field("Elevation")!, double.NaN);
            SetStoryHeight(name, height);
            foreach (var g in above) BitConverter.GetBytes(BitConverter.ToDouble(g.Items![2].Bytes, GuideOrdinate) + height).CopyTo(g.Items[2].Bytes, GuideOrdinate);
        }
        SetDouble(story.Field("Elevation")!, underElevation + height);
        BitConverter.GetBytes(underElevation + height).CopyTo(guide.Items![2].Bytes, GuideOrdinate);
        NotProvenIn227($"story {name} added");
        ShowLevels(levelsBefore, topBefore);
        if (levelTexts is var (added, places)) added.Bytes = LevelTexts.Add(added.Bytes, places, HiddenLevels.Before + levelTextsBefore - k);
        Changed();
    }

    /// <summary>The story number each tendon keeps, counted from the top as a joint's: it moves with a story added or deleted
    /// above it (a tendon on Story1 read as on no story once a story was put on top, 2026-12-23).</summary>
    IEnumerable<Value> TendonStories() => (Model.Section(ObjectsSection).Items is { Count: > EdbModel.TendonList } all ? all[EdbModel.TendonList].Items ?? [] : [])
        .Select(t => t.Field("Story")).OfType<Value>();

    /// <summary>The story number each design strip keeps (field 42, counted from the top as a joint's; SAFE 20.1's has 42 fields and keeps none, SAFE 20.3's does): it
    /// moves with a story added or deleted above it (deleting a story of the run copy with a strip under it was refused on
    /// read back, Ahmed's rerun of every option 2026-12-23).</summary>
    IEnumerable<Value> StripStories() => (Model.Section(ObjectsSection).Items is { Count: > EdbModel.StripList } all ? all[EdbModel.StripList].Items ?? [] : [])
        .Where(s => s.Items is { Count: > 42 }).Select(s => s.Items![42]);

    IEnumerable<Value> SlabRebars() => (Model.Section(ObjectsSection).Items is { Count: > SlabRebarList } all ? all[SlabRebarList].Items ?? [] : [])
        .Where(r => r.Class == SlabRebarClass && r.Items?.Count == 23);

    /// <summary>The heights a tendon and a slab rebar keep of their own, which go up and down with their story (they stayed behind
    /// until 2026-12-23): a tendon's plan curves, its spans' ends and low point (and the slab's middle SAFE keeps beside them) and
    /// its drawing points, all elevations (EdbEdits.Tendons.cs, EdbEdits.Safe20Tendons.cs); a slab rebar's two ends, its story's
    /// elevation (EdbEdits.SlabRebar.cs). A record without them where they are known to be is refused by name.</summary>
    /// <param name="moves">Whether the story of this number, from the top, moves.</param>
    /// <param name="levels">The elevations of the stories that move, before they do.</param>
    List<Value> TendonAndRebarHeights(Func<long, bool> moves, ICollection<double> levels)
    {
        var found = new List<Value>();
        var tendons = Model.Section(ObjectsSection).Items is { Count: > EdbModel.TendonList } all ? all[EdbModel.TendonList].Items ?? [] : [];
        foreach (var t in tendons)
        {
            if (t.Field("Story") is not { } story || !moves(story.Number)) continue;
            List<Value> z = [.. (t.Field("Curves")?.Items ?? []).SelectMany(c => c.Items?.ElementAtOrDefault(6)?.Items ?? [])];
            var plan = z.Count;
            foreach (var s in t.Field("Spans")?.Items ?? [])
            {
                foreach (var field in new[] { "ZL", "ZC", "ZR" }) z.Add(s.Field(field) ?? throw NoTemplate($"tendon {t.Field("Name")?.Text}'s span heights"));
                z.Add(s.Items!.ElementAtOrDefault(8) ?? throw NoTemplate($"tendon {t.Field("Name")?.Text}'s span heights"));
            }
            foreach (var p in t.Field("Drawing")?.Items ?? []) z.Add(p.Field("Z") ?? throw NoTemplate($"tendon {t.Field("Name")?.Text}'s drawing points"));
            if (plan == 0 || z.Exists(v => v.Kind != Kind.Double)) throw NoTemplate($"tendon {t.Field("Name")?.Text}'s heights");
            found.AddRange(z);
            NotProven($"the height of tendon {t.Field("Name")?.Text} moved with its story");
        }
        foreach (var r in SlabRebars())
        {
            if (r.Items![7].Items is not { Count: > 0 } z || z.Exists(v => v.Kind != Kind.Double)) throw NoTemplate($"slab rebar {r.Items[1].Text}'s heights");
            if (!levels.Any(l => Math.Abs(l - z[0].Double) < 1e-6)) continue;
            found.AddRange(z);
            NotProven($"the height of slab rebar {r.Items[1].Text} moved with its story");
        }
        return found;
    }

    /// <summary>Raises them, rounded as the model's tendon lines are, so 3.6 and 0.3 are 3.9 in both.</summary>
    static void Raise(List<Value> heights, double delta) { foreach (var z in heights) SetDouble(z, Math.Round(z.Double + delta, 9)); }

    /// <summary>Deletes the top story once the objects on it are gone, as ETABS 23.2 saved S04 of Ahmed's run copy (Edit
    /// Stories > Delete Story > Delete Existing Structure at Story, ROOF-TOC): the story record and its level guide go, the
    /// tower's counts drop by one, every story number below goes one up, and what is on the new top story is on the top
    /// (a joint's field 20 flag, an area's 64 and a beam's or column's 127 go to 1; a brace's stays 0). A story lower down
    /// is refused by name until ETABS's own save of one is captured.</summary>
    public void DeleteStory(string name, bool more = false)
    {
        var stories = Stories();
        if (!stories.All(s => Is(s, "Story", 3))) throw Refused("stories not of format 3, the one S04 had");
        var k = stories.FindIndex(s => s.Field("Name")?.Text == name);
        if (k < 0) throw new InvalidDataException($"The model has no story {name}.");
        if (stories.Count < 3) throw Refused("deleting the only story above the base");
        // The lowest story above the base goes by the same rule as S05's: what stood on it comes down to the base, and the joint that
        // stays takes the base joint's support, while a base joint that goes with the story's columns takes its support along (ST3D).
        var number = k + 1;
        var tower = Model.Section(1).All("Tower").Single();
        var t = tower.Items!;
        var (levelsBefore, topBefore, levelTextsBefore) = (t[6].Number, stories[0].Field("Elevation")!.Double, stories.Count);
        var levelTexts = LevelTextsOf(levelTextsBefore, $"story {name} deleted");
        TowerRecords.DropCuttingPlane(tower);
        var guides = t[8].Items ?? throw NoTemplate("the tower's level guides");
        var guide = guides.FirstOrDefault(g => g.Class == "Guide" && g.Field("Name")?.Text == name) ?? throw NoTemplate($"the level guide of {name}");
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var shells = List(ObjectsSection, ShellList, "areas");
        foreach (var j in joints) if (!Is(j, "Joint", 8)) throw Refused($"joint {j.Items![JName].Text} of format {j.Format}");
        foreach (var f in frames) if (!Is(f, "Frame", 17)) throw Refused($"frame {f.Items![FName].Text} of format {f.Format}");
        foreach (var sh in shells) if (!Is(sh, "Shell", 30)) throw Refused($"area {sh.Items![SName].Text} of format {sh.Format}");
        // The joints left on it once its objects are gone (a joint drawn on its own, as joint 4772 of the run copy) go
        // with it, as ETABS's Delete Existing Structure took them (S04: 4641 joints).
        var used = frames.SelectMany(f => f.Items![FJoints].Items ?? []).Concat(shells.SelectMany(a => a.Items![SJoints].Items ?? [])).Concat(StripJoints()).Concat(LinkJoints()).Select(v => (int)v.Number).ToHashSet();
        var lone = Enumerable.Range(1, joints.Count).Where(n => joints[n - 1].Items![JStory].Number == number && (k == 0 || !used.Contains(n))).ToList();
        if (lone.FirstOrDefault(n => used.Contains(n)) is > 0 and var held) throw Refused($"deleting story {name} while joint {joints[held - 1].Items![JName].Text} is still used on it");
        // A lower story (S05, LVL 02-TOC of the run copy, 2026-12-05): the stories above come down by its height. A joint
        // of it that the story above still uses comes down to the story under it; where that story has a joint at the
        // same plan point, the two are one: the upper joint stays, takes the lower one's objects, and the lower one goes
        // (81 of 177 in S05). Field 12 (the joint's first Z) is kept, as ETABS kept it.
        var height = k == 0 ? 0 : stories[k].Field("Elevation")!.Double - stories[k + 1].Field("Elevation")!.Double;
        var kept = k == 0 ? [] : joints.Where(j => j.Items![JStory].Number == number && used.Contains(joints.IndexOf(j) + 1)).ToList();
        if (kept.FirstOrDefault(j => j.Items![JRestraint].Class is not null) is { } supported) throw Refused($"deleting story {name}, whose joint {supported.Items![JName].Text} has a support; S05 had none");
        if (lone.FirstOrDefault(n => joints[n - 1].Items![JRestraint].Class is not null) is > 0 and var fixedJoint) throw Refused($"deleting story {name}, whose joint {joints[fixedJoint - 1].Items![JName].Text} has a support; ETABS's own delete of such a joint is not proven");
        foreach (var a in Model.Section(LoadsSection).All("AutoSeismicLoad")) { if (a.Format != 10) throw Refused($"an auto seismic load of format {a.Format}"); NoEccentricityList(a); }
        foreach (var a in Model.Section(LoadsSection).All("AutoWindLoad")) if (a.Format != 11) throw Refused($"an auto wind load of format {a.Format}");

        // A column or brace that runs past the deleted story from above reaches one story less far down, which its bay counts (InsertStory
        // counts one more): the run copy's braces past LVL 03-TOC, 2026-12-23. One that ended on it ends on the story under it: as many.
        var bayLists = Model.Section(BaysSection).Items!;
        bool Passes(Value f) => f.Items![FStory].Number < number && (f.Items[FJoints].Items ?? []).Any(j => j.Number > 0 && joints[(int)j.Number - 1].Items![JStory].Number > number);
        foreach (var of in frames.GroupBy(f => (Kind: f.Items![8].Number, Bay: f.Items[FBay].Number)))
        {
            if (!of.Any(Passes) || bayLists.ElementAtOrDefault((int)of.Key.Kind)?.Items?.ElementAtOrDefault((int)of.Key.Bay - 1) is not { } bay) continue;
            if (!Is(bay, "LineBay", 1)) throw Refused($"line {bay.Field("Name")?.Text} of format {bay.Format}");
            if (of.All(Passes)) { bay.Items![6].Number--; continue; }
            // Several stories deleted in one save: each may be run past by another of the line's frames, so its number is read off
            // its joints after the last. On its own the save has given the frames that run past a label of their own (SplitLabel).
            if (!more && unsettled.Count == 0) throw Refused($"deleting story {name}, which line {bay.Field("Name")?.Text} runs past on one story and not on another");
            unsettled.Add(bay);
        }
        if (height != 0) Raise(TendonAndRebarHeights(n => n < number, stories.Take(k).Select(st => st.Field("Elevation")!.Double).ToList()), -height);
        if (lone.Count > 0)
        {
            var groups = Model.Section(GroupsSection).All("Group").Where(g => g.Field("IsAll")?.Number == 0).ToList();
            foreach (var g in groups) if (!Is(g, "Group", 7)) throw Refused($"group {g.Field("Name")?.Text} of format {g.Format}");
            foreach (var n in lone.OrderByDescending(n => n)) RemoveJoint(n, joints, frames, shells, groups);
            DropOrphanPoints(joints);
        }
        if (kept.Count > 0)
        {
            var groups = Model.Section(GroupsSection).All("Group").Where(g => g.Field("IsAll")?.Number == 0).ToList();
            foreach (var g in groups) if (!Is(g, "Group", 7)) throw Refused($"group {g.Field("Name")?.Text} of format {g.Format}");
            foreach (var j in kept)
            {
                var twin = joints.FirstOrDefault(x => x.Items![JStory].Number == number + 1 && x.Items[JNumber].Number == j.Items![JNumber].Number);
                var z = twin is not null ? twin.Items![JZ].Double : j.Items![JZ].Double - height;
                SetDouble(j.Items![JZ], z);
                if (twin is null) continue;
                var (from, to) = (joints.IndexOf(twin) + 1, joints.IndexOf(j) + 1);
                var (types, numbers) = Connections(twin);
                for (var c = 0; c < (types.Items?.Count ?? 0); c++) Connect(j, (int)types.Items![c].Number, (int)numbers.Items![c].Number);
                foreach (var r in frames.SelectMany(o => o.Items![FJoints].Items ?? []).Concat(shells.SelectMany(a => a.Items![SJoints].Items ?? [])))
                    if (r.Number == from) r.Number = to;
                j.Items![JFloorMesh].Number = twin.Items![JFloorMesh].Number;
                if (twin.Items[JRestraint].Class is not null) j.Items[JRestraint] = twin.Items[JRestraint];
                // The groups the lower joint was in keep it: the joint that stays is in them (S05: CORES).
                foreach (var g in groups)
                    if (g.Field("NPoints") is { } count && g.Items![g.Items.IndexOf(count) + 1].Items is { } members && members.Find(v => v.Number == from) is { } member)
                        if (members.Any(v => v.Number == to)) { members.Remove(member); count.Number--; }
                        else member.Number = to;
                RemoveJoint(from, joints, frames, shells, groups);
            }
            DropOrphanPoints(joints);
        }
        if (height != 0)
        {
            foreach (var j in joints) if (j.Items![JStory].Number < number) SetDouble(j.Items[JZ], j.Items[JZ].Double - height);
            foreach (var f in frames)
                if (f.Items![FStory].Number < number && f.Field("Curve")?.Items?[6].Items is { } zs) foreach (var v in zs) SetDouble(v, v.Double - height);
            foreach (var sh in shells)
                if (sh.Items![SStory].Number < number && sh.Items[7].Items is { } curves)
                    foreach (var c in curves) if (c.Items?[6].Items is { } zs) foreach (var v in zs) SetDouble(v, v.Double - height);
            for (var i = 0; i < k; i++) SetDouble(stories[i].Field("Elevation")!, stories[i].Field("Elevation")!.Double - height);
            var at = guides.IndexOf(guide);
            foreach (var g in guides.Skip(at + 1).Where(g => g.Class == "Guide"))
                BitConverter.GetBytes(BitConverter.ToDouble(g.Items![2].Bytes, GuideOrdinate) - height).CopyTo(g.Items[2].Bytes, GuideOrdinate);
        }
        var storyList = t[10].Items ?? throw NoTemplate("the tower's stories");
        storyList.Remove(stories[k]);
        foreach (var st in storyList) if (st.Items![2].Number == number) st.Items[2].Number = 0; else if (st.Items[2].Number > number) st.Items[2].Number--;
        guides.Remove(guide);
        t[6].Number--;
        t[7].Number = guides.Count;
        t[9].Number--;
        foreach (var j in joints) { if (j.Items![JStory].Number > number) j.Items[JStory].Number--; if (k == 0 && j.Items[JStory].Number == 1 && j.Items[20].Items is { Count: > 0 } flags) flags[0].Number = 1; }
        foreach (var f in frames) { if (f.Items![FStory].Number > number) f.Items[FStory].Number--; if (k == 0 && f.Items[FStory].Number == 1 && f.Items[8].Number != 3 && f.Items[127].Items is { Count: > 0 } flags) flags[0].Number = 1; }
        foreach (var sh in shells) { if (sh.Items![SStory].Number > number) sh.Items[SStory].Number--; if (k == 0 && sh.Items[SStory].Number == 1 && sh.Items[64].Items is { Count: > 0 } flags) flags[0].Number = 1; }
        foreach (var n in TendonStories().Concat(GaugeStories()).Concat(PanelStories()).Concat(StripStories()).Concat(WalkingStories())) if (n.Number > number) n.Number--;
        if (StripStories().Any(n => n.Number >= number)) NotProven($"story {name} deleted above a design strip");
        foreach (var n in SlabRebars().Select(r => r.Items![2])) if (n.Number > number) n.Number--;
        foreach (var w in Model.Section(DesignSection).All("WallOverwrite")) if (w.Field("StoryNumber") is { Number: > 0 } n && n.Number > number) n.Number--;
        // An auto load whose bottom story is the deleted one starts at the story above it, as the Engine's does (StorySpans.Keep); one
        // whose top it was ends at the story under it (S04), which takes its number.
        bool Bottom(Value a, int i, int bottom) => i == bottom && number > 1 && a.Items![i].Number == number;
        foreach (var a in Model.Section(LoadsSection).All("AutoSeismicLoad")) foreach (var i in new[] { 20, 22 }) if (a.Items![i].Number > number || Bottom(a, i, 22)) a.Items[i].Number--;
        foreach (var a in Model.Section(LoadsSection).All("AutoWindLoad")) foreach (var i in new[] { 11, 13 }) if (a.Items![i].Number > number || Bottom(a, i, 13)) a.Items[i].Number--;
        LeaveDesignStory(number);
        foreach (var st in SelectedStories()) if (st.Number > number) st.Number--;
        if (!more) SettleSpans(name);
        ShowLevels(levelsBefore, topBefore);
        if (levelTexts is var (texts, places)) texts.Bytes = LevelTexts.Drop(texts.Bytes, places, HiddenLevels.Before + levelTextsBefore - 1 - k);
        Changed();
    }

    readonly HashSet<Value> unsettled = [];

    void SettleSpans(string name)
    {
        if (unsettled.Count == 0) return;
        var joints = List(ObjectsSection, JointList, "joints");
        var bayLists = Model.Section(BaysSection).Items!;
        foreach (var of in List(ObjectsSection, FrameList, "frames").GroupBy(f => bayLists.ElementAtOrDefault((int)f.Items![8].Number)?.Items?.ElementAtOrDefault((int)f.Items[FBay].Number - 1)))
        {
            if (of.Key is not { } bay || !unsettled.Contains(bay)) continue;
            var spans = of.Select(f => f.Items![FJoints].Items!.Max(j => joints[(int)j.Number - 1].Items![JStory].Number) - f.Items[FStory].Number).Distinct().ToList();
            if (spans.Count != 1) throw Refused($"deleting story {name}, after which the frames of line {bay.Field("Name")?.Text} reach down by {string.Join(" and ", spans)} stories");
            bay.Items![6].Number = spans[0];
        }
        unsettled.Clear();
    }
}

/// <summary>
/// Grid systems written straight into the .EDB (forms thread 2026-12-14: Define > Grid System Data > Add New / Add Copy /
/// Modify), learnt from E4 of the 2026-12-14 saves (pc-captures/grid-systems, E3 to E4): G2 added by Quick Start with its
/// origin at 10000,5000 mm turned 30 degrees, G3 a copy of G1, and G1 given a reference plane, a reference point, the same
/// origin and rotation and a story range of its own. A GridSystem@2 keeps the origin and rotation in field 10 (48 bytes: X,
/// Y, four zeros, the angle in degrees) and the turn again as a 3 x 3 matrix in field 20; its planes and points in fields
/// 28 and 30 with their counts in 27 and 29; the story range in its last nine bytes (fields 33 to 35: a flag, 1 for all
/// stories, then the top and bottom stories as 1-based places counted from the top, the base last). Fields 22 to 24 and
/// 32 are what ETABS draws (each line's ends, the grid points, segments and areas on every story); a moved or added line
/// leaves them as they were and ETABS opened such files with its own tables (series 3's 166 and 167), so they are copied,
/// with the system's own number put in the copy's lines and points as ETABS did for G3.
/// </summary>
public sealed partial class EdbEdits
{
    const int GridSystemPlace = 10, GridSystemTurn = 20, GridSystemGeneralCount = 21, GridSystemGeneral = 22, GridSystemDrawnCount = 23, GridSystemDrawn = 24, GridSystemDrawing = 33, GridSystemType = 3;

    /// <summary>Adds a cartesian grid system: a copy of <paramref name="copyOf"/> with all its lines (ETABS's Add Copy, G3),
    /// or, for null, an empty one (Quick Start's G2 before its lines, which AddGridLine then gives it). Its origin and
    /// rotation are set after (SetGridSystemPlace); a copy keeps the original's.</summary>
    public void AddGridSystem(string name, string? copyOf = null, bool cylindrical = false)
    {
        var systems = GridSystems();
        if (systems.Any(g => g.Field("Name")!.Text == name)) throw Refused($"a second grid system {name}");
        var from = copyOf is null ? systems[0] : GridSystem(copyOf);
        if (I(from, GridSystemType) is not (1 or 2)) throw Refused($"a copy of grid system {from.Field("Name")!.Text}, of type {I(from, GridSystemType)} (1 cartesian and 2 cylindrical are known)");
        var copy = from.Clone();
        SetText(copy.Items![0], name);
        SetText(copy.Field("Guid")!, Guid.NewGuid().ToString("D"));
        // Each line keeps one GUID in both its lists (field 7 or 8 and the drawn copy in 23), as ETABS's G3 had new ones.
        var guids = new Dictionary<string, string>();
        foreach (var list in new[] { GridXList, GridYList, GridOtherList, GridSystemGeneral, GridSystemDrawn })
            foreach (var guide in copy.Items[list].Items ?? [])
                if (IsGuide(guide))
                {
                    var old = guide.Items![1].Text;
                    if (!guids.TryGetValue(old, out var fresh)) guids[old] = fresh = Guid.NewGuid().ToString("D");
                    SetText(guide.Items[1], fresh);
                }
        // Reference planes and points are not copied: E4's copy (G3) was of a system with none, so whether ETABS copies them
        // is not known; the Engine adds the copy's own after (AddReferencePlane, AddReferencePoint).
        foreach (var (list, count) in new[] { ("ReferencePlanes", "PlaneCount"), ("ReferencePoints", "PointCount") }) { copy.Field(list)!.Items = null; copy.Field(count)!.Number = 0; }
        var number = systems.Count + 1;
        foreach (var line in copy.Items[GridSystemDrawing].All("GridLine")) if (line.Items is { Count: > 1 } f) f[1].Number = number;
        foreach (var point in copy.Items[GridSystemDrawing].All("GridPoint")) if (point.Items is { Count: > 2 } f) f[2].Number = number;
        if (copyOf is null)
        {
            // A new system, as G2 (cartesian) and G4 (cylindrical, E7): no lines, planes or points yet, field 1 and fields
            // 13, 14, 16 and 17 zero, all stories; field 3 its type, 2 for cylindrical.
            copy.Items[1].Number = 0;
            copy.Items[GridSystemType].Number = cylindrical ? 2 : 1;
            copy.Items[GridSystemGeneralCount].Number = 0;
            copy.Items[GridSystemGeneral].Items = null;
            foreach (var (list, count) in new[] { (GridXList, GridXCount), (GridYList, GridYCount) }) { copy.Items[list].Items = null; copy.Items[count].Number = 0; }
            copy.Items[GridSystemDrawnCount].Number = 0;
            copy.Items[GridSystemDrawn].Items = null;
            foreach (var f in new[] { 13, 14 }) copy.Items[f].Number = 0;
            foreach (var f in new[] { 16, 17 }) SetDouble(copy.Items[f], 0);
            // What ETABS draws for the copied system's lines goes: each drawing record keeps its shape with nothing in it,
            // as G1's first drawing record in E4 (its story range left it empty).
            foreach (var grid in copy.Items[GridSystemDrawing].Items ?? [])
                foreach (var f in grid.Items ?? [])
                    if (f.Kind == Kind.List) f.Items = null;
                    else if (f.Kind is Kind.Int32 or Kind.Int16 or Kind.Byte or Kind.Int64) f.Number = 0;
            SetStoryRange(copy, null, null);
        }
        systems.Add(copy);
        SetGridSystemCount(systems.Count);
        Changed();
    }

    /// <summary>Section 1 field 34 is the count of grid systems, before their list in 35: ETABS 23.2 Ultimate's own second
    /// system (G5 of 2026-12-14, verify/etabs-forms/v2) has 2 there, and a file with 1 and two systems showed only G1.</summary>
    void SetGridSystemCount(int count)
    {
        var s1 = Model.Section(1).Items!;
        if (s1[GridSystemList - 1].Kind is not (Kind.Int32 or Kind.Int16 or Kind.Byte or Kind.Int64)) throw Refused($"the grid system count, whose field {GridSystemList - 1} is a {s1[GridSystemList - 1].Kind}");
        s1[GridSystemList - 1].Number = count;
    }

    static long I(Value g, int field) => g.Items![field].Number;

    /// <summary>Sets a grid system's origin (in the file's length) and rotation (degrees, counterclockwise), as E4's G1 and G2.</summary>
    public void SetGridSystemPlace(string system, double x, double y, double rotation)
    {
        var g = GridSystem(system);
        var place = g.Items![GridSystemPlace].Bytes;
        if (place.Length != 48) throw Refused($"the origin of grid system {system}, whose field 10 is {place.Length} bytes, not 48");
        BitConverter.GetBytes(x).CopyTo(place, 0);
        BitConverter.GetBytes(y).CopyTo(place, 8);
        BitConverter.GetBytes(rotation).CopyTo(place, 40);
        var turn = g.Items[GridSystemTurn].Items;
        if (turn is not { Count: 9 }) throw Refused($"the rotation of grid system {system}, whose turn is not a 3 x 3 matrix");
        var a = rotation * Math.PI / 180;
        var (c, s) = (Math.Cos(a), Math.Sin(a));
        double[] m = [c, -s, 0, s, c, 0, 0, 0, 1];
        for (var i = 0; i < 9; i++) SetDouble(turn[i], m[i] == 0 ? 0 : m[i]);
        Changed();
    }

    /// <summary>Sets a grid system's bubble size, in the file's length.</summary>
    public void SetGridSystemBubble(string system, double size)
    {
        SetDouble(GridSystem(system).Field("Bubble")!, size);
        Changed();
    }

    /// <summary>Sets the stories a grid system shows on: from <paramref name="top"/> down to <paramref name="bottom"/>
    /// (the base included), or all of them when both are null (E4's G1: Story1 to Base).</summary>
    public void SetGridSystemStories(string system, string? top, string? bottom)
    {
        SetStoryRange(GridSystem(system), top, bottom);
        Changed();
    }

    void SetStoryRange(Value g, string? top, string? bottom)
    {
        var stories = Stories();
        int Place(string name) => stories.FindIndex(s => s.Field("Name")!.Text == name) + 1 is var n and > 0 ? n : throw new InvalidDataException($"The model has no story {name}.");
        var all = top is null && bottom is null;
        // All stories is the flag with no top or bottom: ETABS 23.2 Ultimate's own new system (G5 of 2026-12-14,
        // verify/etabs-forms/v2) has 1 and zeros, and a range of 1 to the story count there made ETABS drop the system.
        int t = all ? 0 : Place(top ?? stories[0].Field("Name")!.Text), b = all ? 0 : Place(bottom ?? stories[^1].Field("Name")!.Text);
        if (!all && t > b) throw Refused($"a grid system shown from {top} down to {bottom}, which is above it");
        var tail = new byte[9];
        tail[0] = (byte)(all ? 1 : 0);
        BitConverter.GetBytes(t).CopyTo(tail, 1);
        BitConverter.GetBytes(b).CopyTo(tail, 5);
        var items = g.Items!;
        if (items[^3].Kind != Kind.Int32 || items[^2].Kind != Kind.Int32 || items[^1].Kind != Kind.Byte) throw Refused("the story range of a grid system not of the E4 layout");
        items[^3].Number = BitConverter.ToInt32(tail, 0);
        items[^2].Number = BitConverter.ToInt32(tail, 4);
        items[^1].Number = tail[8];
    }

    /// <summary>Deletes a grid system other than the model's first.</summary>
    public void DeleteGridSystem(string system)
    {
        var systems = GridSystems();
        var g = GridSystem(system);
        if (g == systems[0]) throw Refused($"deleting grid system {system}, the model's first");
        var at = systems.IndexOf(g);
        systems.RemoveAt(at);
        SetGridSystemCount(systems.Count);
        // The later systems move up one: their own number in what ETABS draws.
        for (var i = at; i < systems.Count; i++)
        {
            foreach (var line in systems[i].Items![GridSystemDrawing].All("GridLine")) if (line.Items is { Count: > 1 } f) f[1].Number = i + 1;
            foreach (var point in systems[i].Items![GridSystemDrawing].All("GridPoint")) if (point.Items is { Count: > 2 } f) f[2].Number = i + 1;
        }
        Changed();
    }

    /// <summary>Adds a general grid line to a grid system, from X1, Y1 to X2, Y2 in the system's own axes, as E7's GG1 in G2
    /// (ETABS 23.2, 2026-12-14; Ahmed 2026-12-23): a guide of its own list, whose block of 72 bytes has the four numbers
    /// from byte 16 where an X or Y line has only its ordinate at byte 8. The list ETABS draws from is made again by the
    /// program, as for an X or Y line added (series 3's 167).</summary>
    public void AddGeneralGridLine(string? system, string id, double x1, double y1, double x2, double y2, bool bubbleAtEnd, bool visible)
    {
        var g = GridSystem(system);
        if (I(g, GridSystemType) != 1) throw Refused($"a general grid line in {g.Field("Name")!.Text}, which is not cartesian");
        if (x1 == x2 && y1 == y2) throw Refused($"general grid line {id}, whose two ends are at one place");
        var lines = g.Items![GridSystemGeneral].Items ?? [];
        if (lines.Any(l => l.Field("Name")?.Text == id)) throw Refused($"a second general grid line {id} in {g.Field("Name")!.Text}");
        var template = GridSystems().SelectMany(s => new[] { GridSystemGeneral, GridXList, GridYList, GridOtherList }.SelectMany(f => s.Items![f].Items ?? [])).FirstOrDefault(IsGuide)
            ?? throw NoTemplate($"a grid line of {g.Field("Name")!.Text}");
        var copy = template.Clone();
        SetText(copy.Items![0], id);
        SetText(copy.Items[1], Guid.NewGuid().ToString("D"));
        var block = copy.Items[2].Bytes;
        double[] at = [0, 0, x1, y1, x2, y2];
        for (var i = 0; i < at.Length; i++) BitConverter.GetBytes(at[i]).CopyTo(block, i * 8);
        SetBubble(copy, bubbleAtEnd, visible);
        lines.Add(copy);
        g.Items[GridSystemGeneral].Items = lines;
        g.Items[GridSystemGeneralCount].Number = lines.Count;
        Changed();
    }

    /// <summary>Takes a general grid line out of its system and counts the rest.</summary>
    public void DeleteGeneralGridLine(string? system, string id)
    {
        var g = GridSystem(system);
        var lines = g.Items![GridSystemGeneral].Items ?? [];
        lines.Remove(Guide(lines, id));
        g.Items[GridSystemGeneralCount].Number = lines.Count;
        if (lines.Count == 0) g.Items[GridSystemGeneral].Items = null;
        Changed();
    }

    /// <summary>Adds a reference plane to a grid system at a level (E4: G1's CPM-PL at Z 5000, shown).</summary>
    public void AddReferencePlane(string? system, double z, string label, bool visible)
    {
        var g = GridSystem(system);
        AddReference(g, "ReferencePlanes", "PlaneCount", new Value
        {
            Kind = Kind.Record, Class = "ReferencePlane", Format = 2, Items =
            [
                new() { Kind = Kind.Text, Name = "Guid", Bytes = System.Text.Encoding.UTF8.GetBytes(Guid.NewGuid().ToString("D")) },
                new() { Kind = Kind.Text, Name = "Label", Bytes = System.Text.Encoding.UTF8.GetBytes(label) },
                new() { Kind = Kind.Double, Name = "Elevation", Bytes = BitConverter.GetBytes(z) },
                new() { Kind = Kind.Byte, Name = "Visible", Number = visible ? 1 : 0 },
            ],
        });
    }

    /// <summary>Adds a reference point to a grid system (E4: G1's point at 1000,2000, shown, with an empty label).</summary>
    public void AddReferencePoint(string? system, double x, double y, bool visible)
    {
        var g = GridSystem(system);
        AddReference(g, "ReferencePoints", "PointCount", new Value
        {
            Kind = Kind.Record, Class = "ReferencePoint", Format = 2, Items =
            [
                new() { Kind = Kind.Text, Name = "Guid", Bytes = System.Text.Encoding.UTF8.GetBytes(Guid.NewGuid().ToString("D")) },
                new() { Kind = Kind.Text, Name = "Label", Bytes = [] },
                new() { Kind = Kind.Double, Name = "X", Bytes = BitConverter.GetBytes(x) },
                new() { Kind = Kind.Double, Name = "Y", Bytes = BitConverter.GetBytes(y) },
                new() { Kind = Kind.Byte, Name = "Visible", Number = visible ? 1 : 0 },
            ],
        });
    }

    void AddReference(Value g, string list, string count, Value record)
    {
        var l = g.Field(list) ?? throw Refused("a reference plane or point in a grid system not of the E4 layout");
        (l.Items ??= []).Add(record);
        g.Field(count)!.Number = l.Items.Count;
        Changed();
    }

    /// <summary>Deletes a reference plane of a grid system by its level, or a reference point by its place.</summary>
    public void DeleteReferencePlane(string? system, double z) =>
        DeleteReference(GridSystem(system), "ReferencePlanes", "PlaneCount", r => r.Field("Elevation")!.Double == z, $"reference plane at {N(z)}");

    public void DeleteReferencePoint(string? system, double x, double y) =>
        DeleteReference(GridSystem(system), "ReferencePoints", "PointCount", r => r.Field("X")!.Double == x && r.Field("Y")!.Double == y, $"reference point at {N(x)},{N(y)}");

    void DeleteReference(Value g, string list, string count, Func<Value, bool> match, string what)
    {
        var l = g.Field(list)?.Items ?? [];
        var r = l.FirstOrDefault(match) ?? throw new InvalidDataException($"Grid system {g.Field("Name")!.Text} has no {what}.");
        l.Remove(r);
        g.Field(count)!.Number = l.Count;
        if (l.Count == 0) g.Field(list)!.Items = null;
        Changed();
    }

    /// <summary>Takes a floor's user mesh off (Edit > Edit Shells > Remove User Mesh From Shell Object): field 96 back to
    /// 0 and no mesh points or quads, the floor as it was before SetUserMesh gave it the mesh G04 shows, and as a floor of
    /// the run copy is when ETABS drops its analysis mesh (R00 to R10, field 96 from 2 to 0).</summary>
    public void RemoveUserMesh(string area)
    {
        var shell = Find(List(ObjectsSection, ShellList, "areas"), SName, area, "area", "Shell", ShellFormat).Items!;
        var count = shell.FindIndex(v => v.Name == "NumMeshPoints");
        if (count < 1 || shell[count - 1].Kind != Kind.Int32 || shell[count + 2].Name != "NumMeshElements") throw NoTemplate("an area's user mesh fields");
        if (shell[count - 1].Number != 1) throw Refused($"taking a user mesh off area {area}, which has none");
        shell[count - 1].Number = 0;
        shell[count].Number = 0;
        shell[count + 2].Number = 0;
        foreach (var list in new[] { shell[count + 1], shell[count + 3] }) { list.Items = null; list.Rows = list.Columns = 0; }
        Changed();
    }

    /// <summary>A floor's user mesh (Edit > Edit Shells > Merge Shells to Create User Mesh), as ETABS 23.2 Ultimate saved
    /// G04 (2026-12-14: four pieces of a 2 x 2 divide merged into one floor of 8 corners): field 96 = 1, the mesh points
    /// (Internal Mesh Point x, y, z) and its quads (Internal Mesh, four 1-based point numbers) after their counts.</summary>
    public void SetUserMesh(string area, IReadOnlyList<double[]> points, IReadOnlyList<int[]> quads)
    {
        var shell = Find(List(ObjectsSection, ShellList, "areas"), SName, area, "area", "Shell", ShellFormat).Items!;
        var count = shell.FindIndex(v => v.Name == "NumMeshPoints");
        if (count < 1 || shell[count - 1].Kind != Kind.Int32 || shell[count + 2].Name != "NumMeshElements") throw NoTemplate("an area's user mesh fields");
        if (quads.Any(q => q.Length != 4 || q.Any(n => n < 1 || n > points.Count))) throw Refused("a user mesh element that is not four of its points");
        shell[count - 1].Number = 1;
        shell[count].Number = points.Count;
        shell[count + 1].Items = points.Select(p => new Value { Kind = Kind.Record, Class = "Internal Mesh Point", Format = 1, Items =
            [
                new() { Kind = Kind.Double, Name = "X", Bytes = BitConverter.GetBytes(p[0]) },
                new() { Kind = Kind.Double, Name = "Y", Bytes = BitConverter.GetBytes(p[1]) },
                new() { Kind = Kind.Double, Name = "Z", Bytes = BitConverter.GetBytes(p[2]) },
            ] }).ToList();
        shell[count + 2].Number = quads.Count;
        shell[count + 3].Items = quads.Select(q => new Value { Kind = Kind.Record, Class = "Internal Mesh", Format = 1, Items = q.Select(n => new Value { Kind = Kind.Int32, Number = n }).ToList() }).ToList();
        Changed();
    }
}
