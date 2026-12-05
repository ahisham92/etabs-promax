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

    static (int List, int Count) GridListOf(string direction) => direction.ToUpperInvariant() switch
    {
        "X" => (GridXList, GridXCount),
        "Y" => (GridYList, GridYCount),
        _ => throw Refused($"a grid line of direction {direction}; only X and Y lines of a cartesian system are written"),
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
        var template = lines.LastOrDefault(IsGuide) ?? other.LastOrDefault(IsGuide) ?? (g.Items[GridOtherList].Items ?? []).LastOrDefault(IsGuide)
            ?? throw NoTemplate($"a grid line of {g.Field("Name")!.Text}");
        // A line of the other direction, or the system's own guide, has its bubble where that kind has it: the X lines'
        // at the end and the Y lines' at the start, as ETABS gave them (00-base).
        bubbleAtEnd ??= lines.Contains(template) ? null : direction.Equals("X", StringComparison.OrdinalIgnoreCase);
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
