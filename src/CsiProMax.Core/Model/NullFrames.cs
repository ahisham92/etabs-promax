using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>Frames with no section in an ETABS model (Draw Beam/Column/Brace with Property None, and Assign Frame Section > None): the
/// program keeps each as a null line, LINE "L1" LINE, whatever its slope and however many stories it spans, its lower end first when drawn
/// upward (F01 to F07 of refused-5, ETABS 23.2, 2027-01-01).</summary>
public static class NullFrames
{
    const string Connect = "LINE CONNECTIVITIES";

    static IEnumerable<List<string>> Tokens(StructuralModel m) =>
        (m.UnparsedLines.GetValueOrDefault(Connect) ?? []).Select(E2kText.Tokenize).Where(t => t.Count >= 6 && t[0] == "LINE" && t[2] == "LINE");

    /// <summary>A null line from one joint to another, each a plan point on a story's level; both may be at one plan point when it is upright.</summary>
    public static LineAssign Add(StructuralModel m, PlanPoint i, int levelI, PlanPoint j, int levelJ)
    {
        var story = m.Stories[Math.Max(levelI, levelJ)].Name;
        var below = E2kText.Number(levelJ - levelI);
        var level = levelI == levelJ && Math.Abs(i.Below - j.Below) <= 1e-4;
        var label = Tokens(m).Where(t => E2kText.Unquote(t[3]) == i.Name && E2kText.Unquote(t[4]) == j.Name && t[5] == below).Select(t => E2kText.Unquote(t[1])).FirstOrDefault();
        if (label is not null && m.LineOn(label, story) is not null) throw new ArgumentException($"The line {label}@{story} is already there.");
        if (label is null)
        {
            label = ModelEdit.NextName(m.Lines.Select(l => l.Label).Concat(Tokens(m).Select(t => E2kText.Unquote(t[1]))).Concat(SlabDefs.OpeningLineLabels(m)), "L");
            if (!m.UnparsedLines.TryGetValue(Connect, out var lines)) m.UnparsedLines[Connect] = lines = [];
            lines.Add(string.Join("  ", "LINE", E2kText.Quote(label), "LINE", E2kText.Quote(i.Name), E2kText.Quote(j.Name), below));
        }
        var assign = new LineAssign { Label = label, Story = story, Section = "NONE", Extra = [ModelEdit.LineAssignDefaults(level ? LineKind.Beam : LineKind.Brace, m.Units)] };
        // A line with no section has no point of one it is drawn by (F01).
        foreach (var words in assign.Extra) if (words.IndexOf("CARDINALPT") is var k and >= 0) words.RemoveRange(k, 2);
        m.LineAssigns.Add(assign);
        return assign;
    }

    /// <summary>Assign > Frame > Section Property > None: the frame becomes a null line with a label of its own (F06), its loads with it. Its
    /// hinges go, as they need a section.</summary>
    public static LineAssign TakeSection(StructuralModel m, string label, string story)
    {
        var line = m.Line(label) ?? throw new ArgumentException($"{label}@{story} has no section already.");
        var at = m.StoryIndex(story);
        var made = Add(m, m.Point(line.PointI)!, at - line.BelowI, m.Point(line.PointJ)!, at - line.BelowJ);
        foreach (var l in m.LineLoads.Where(l => l.Object == label && l.Story == story)) l.Object = made.Label;
        PropertyDefs.SetHinges(m, label, story, []);
        m.LineAssigns.RemoveAll(a => a.Label == label && a.Story == story);
        if (!m.LineAssigns.Exists(a => a.Label == label)) m.Lines.Remove(line);
        return made;
    }
}
