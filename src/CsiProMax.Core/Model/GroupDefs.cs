using static CsiProMax.E2k.E2kText;

namespace CsiProMax.Model;

/// <summary>A group (Define > Groups): its color and its objects, each a POINT, LINE or AREA with its label and story, or one of
/// SAP2000's CABLE, TENDON, SOLID or LINK with its name alone (its story is empty).</summary>
public sealed record Group(string Name, string Color, List<(string Type, string Label, string Story)> Members);

/// <summary>The model's groups, as the .e2k keeps them under "$ GROUPS": GROUP "name" COLOR "c", and GROUP "name" LINE "B1" "Story1".</summary>
public static class GroupDefs
{
    public const string Heading = "GROUPS";

    /// <summary>SAP2000's objects that stand on no story, by their word in the model's lines and SAP2000's own ObjectType (2026-12-31: a
    /// group of solids or links was left out of the Engine).</summary>
    public static readonly (string Word, string Type)[] Others = [("CABLE", "Cable"), ("TENDON", "Tendon"), ("SOLID", "Solid"), ("LINK", "Link")];

    /// <summary>Whether a line of the section puts one of those objects in a group: no other program's file has such a line.</summary>
    public static bool IsOther(string line) => Tokenize(line) is { Count: 5 } t && t[0] == "GROUP" && Others.Any(o => o.Word == t[2]);

    /// <summary>The line that puts an object in a group.</summary>
    public static string MemberLine(string group, string word, string label, string story) => "  " + Line(["GROUP", Quote(group), word, Quote(label), Quote(story)]);

    public static List<Group> Groups(StructuralModel m)
    {
        var list = new List<Group>();
        foreach (var line in m.Passthrough.Where(r => r.Heading == Heading).SelectMany(r => r.Lines))
        {
            var t = Tokenize(line);
            if (t.Count < 2 || t[0] != "GROUP") continue;
            var name = Unquote(t[1]);
            var at = list.FindIndex(x => x.Name == name);
            if (at < 0) { list.Add(new Group(name, "Red", [])); at = list.Count - 1; }
            if (t.Count >= 4 && t[2] == "COLOR") list[at] = list[at] with { Color = Unquote(t[3]) };
            else if (t.Count >= 5 && t[2] is "POINT" or "LINE" or "AREA" or "CABLE" or "TENDON" or "SOLID" or "LINK") list[at].Members.Add((t[2], Unquote(t[3]), Unquote(t[4])));
        }
        return list;
    }
}
