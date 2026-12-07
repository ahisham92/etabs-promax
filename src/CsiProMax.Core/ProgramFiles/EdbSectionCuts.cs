using System.Text;
using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Section cuts in the .EDB (I08 of batch I, 2026-12-05): section 7's list after the groups. ETABS 23.2 saved CPM-SC, a
/// cut by group All for analysis at the default place with no rotation, as a SectionCut@1 record with fields 2-6 =
/// 1 1 0 1 1, field 10 = 1 and every other value 0, and its .e2k says SECTIONCUT "CPM-SC" DEFINEDBY "Group" GROUP "All"
/// CUTFOR "Analysis" ROTABOUTZ 0 ROTABOUTYY 0 ROTABOUTXXX 0. Q01 of batch Q (2026-12-06) saved the same cut by group CPM-G,
/// the second group in the list: the record is the same but field 5, which is the group's place in the group list from 1
/// (All 1, CPM-G 2). Ahmed 2026-12-06: the every-button test's cut on CPM-G must save. Only that shape is read and
/// written; the fields of any other (quadrilaterals, design cuts, a rotation) are not known yet and are named.
/// </summary>
public static class EdbSectionCuts
{
    public const string Heading = "SECTION CUTS";

    /// <summary>ETABS's own line for a cut of the one proven shape.</summary>
    public static string Line(string name, string group = "All") => $"SECTIONCUT {E2kText.Quote(name)} DEFINEDBY \"Group\" GROUP {E2kText.Quote(group)} CUTFOR \"Analysis\" ROTABOUTZ 0 ROTABOUTYY 0 ROTABOUTXXX 0";

    // Fields 2 to 6; field 5 (the group's place) is checked by Proven against the group list.
    static readonly long[] Flags = [1, 1, 0, -1, 1];

    /// <summary>The record is a cut of the proven shape (its group's place, field 5, is 1 or more).</summary>
    public static bool Proven(Value cut)
    {
        if (cut.Items is not { Count: 34 } f) return false;
        for (var i = 0; i < 5; i++) if (Flags[i] >= 0 && f[2 + i].Number != Flags[i]) return false;
        if (f[5].Number < 1) return false;
        if (f[10].Number != 1 || f[9].Number != 0) return false;
        for (var i = 7; i < 34; i++)
        {
            if (i is 9 or 10) continue;
            var x = f[i];
            if (x.Kind == Kind.Double && x.Double != 0 || x.Kind == Kind.Byte && x.Number != 0 || x.Items is not null && x.Items.Any(y => y.Double != 0)) return false;
        }
        return true;
    }
}

public sealed partial class EdbEdits
{
    /// <summary>Adds a section cut by a group, for analysis, at the default place (I08 of batch I by All, Q01 of batch Q by
    /// CPM-G): the group by its place in the group list from 1.</summary>
    public void AddSectionCut(string name, string group)
    {
        // All, the group of everything, is the first in every save (I08 gave it 1).
        var place = group == "All" ? 1 : List(GroupsSection, 0, "groups").FindIndex(g => g.Field("Name")?.Text == group) + 1;
        if (place < 1) throw Refused($"a section cut on group {group}, which the file does not have");
        var list = Model.Section(GroupsSection).Field("SectionCuts") ?? throw NoTemplate("the section cut list");
        list.Items ??= [];
        if (list.Items.Any(c => c.Items?[1].Text == name)) throw Refused($"a second section cut named {name}");
        var fields = Model.Layouts.Of("SectionCut", 1, Model.Version) ?? throw NoTemplate("the section cut layout");
        var cut = new Value { Kind = Kind.Record, Class = "SectionCut", Format = 1, Items = BlankFields(fields) };
        var f = cut.Items!;
        SetText(f[0], Guid.NewGuid().ToString("D"));
        SetText(f[1], name);
        (f[2].Number, f[3].Number, f[4].Number, f[5].Number, f[6].Number, f[10].Number) = (1, 1, 0, place, 1, 1);
        var vector = Model.Layouts.Of("VectorSpecification", 1, Model.Version) ?? throw NoTemplate("the vector layout");
        foreach (var k in new[] { 22, 23 }) f[k] = new Value { Kind = Kind.Record, Name = f[k].Name, Class = "VectorSpecification", Format = 1, Items = BlankFields(vector) };
        f[24].Rows = 3; f[24].Columns = 3; f[24].Items = Enumerable.Range(0, 9).Select(_ => DoubleValue(0)).ToList();
        if (!EdbSectionCuts.Proven(cut)) throw NoTemplate("a section cut of I08's and Q01's shape");
        list.Items.Add(cut);
        Changed();
    }

    /// <summary>Takes a section cut of the proven shape away (define_section_cut delete; 0.4.113 every-option test, bug 10,
    /// Ehab 2026-12-07): the opposite of AddSectionCut, which ETABS 23.2's own saves prove both ways (Q00-resave has no cut
    /// and its section cut list is "none"; Q01 has the one record and nothing else in section 7 but its group). Nothing
    /// else holds a cut by its place. The list left empty goes back to "none", as Q00 has it. A cut of another shape
    /// (quadrilaterals, design, a user location or rotation) may hold more than no save shows, so it is named.</summary>
    public void RemoveSectionCut(string name)
    {
        var list = Model.Section(GroupsSection).Field("SectionCuts") ?? throw NoTemplate("the section cut list");
        var cut = list.Items?.Find(c => c.Items?[1].Text == name) ?? throw new InvalidDataException($"The model has no section cut {name}.");
        if (!EdbSectionCuts.Proven(cut)) throw Refused($"deleting section cut {name}, which is not a cut by a group for analysis at the default place (the only kind ETABS's saves I08 and Q01 show)");
        list.Items!.Remove(cut);
        if (list.Items.Count == 0) { list.Items = null; list.Rows = list.Columns = 0; }
        Changed();
    }
}

public static partial class EdbSave
{
    /// <summary>The Engine's own cut lines (SECTIONCUT "name" GROUP "group") put in ETABS's words when its rows, if any,
    /// say what I08 and Q01 show: defined by that group, analysis, default place, no rotation.</summary>
    static void CutWords(StructuralModel m)
    {
        var s = m.Passthrough.Find(x => x.Heading == EdbSectionCuts.Heading);
        if (s is null) return;
        var rows = m.DefinitionTables?.GetValueOrDefault(StructureExtras.CutTable) ?? [];
        for (var i = 0; i < s.Lines.Count; i++)
        {
            var t = E2kText.Tokenize(s.Lines[i]);
            if (t.Count != 4 || t[0] != "SECTIONCUT" || t[2] != "GROUP") continue;
            var (name, group) = (E2kText.Unquote(t[1]), E2kText.Unquote(t[3]));
            var r = rows.Where(x => x.GetValueOrDefault("Name") == name).ToList();
            static bool Is(Dictionary<string, string> x, string k, params string[] ok) => ok.Contains(x.GetValueOrDefault(k) ?? "");
            if (r.Count > 1 || r.Count == 1 && !(Is(r[0], "DefinedBy", "", "Group") && Is(r[0], "Group", "", group) && Is(r[0], "ResultType", "", "Analysis") && Is(r[0], "ResultLoc", "", "Default")
                && new[] { "RotAboutZ", "RotAboutY", "RotAboutX" }.All(k => Is(r[0], k, "", "0"))
                // define_section_cut keeps 0 for the place when it is the default one; ETABS's read-back (Q01) leaves it blank.
                && new[] { "LocX", "LocY", "LocZ" }.All(k => Is(r[0], k, "", "0"))
                && new[] { "AxisAngle", "ElementSide", "NumQuads", "QuadNum", "PointNum", "QuadX", "QuadY", "QuadZ" }.All(k => Is(r[0], k, ""))))
                continue;
            s.Lines[i] = "  " + EdbSectionCuts.Line(name, group);
        }
    }

    /// <summary>New cuts of the proven shape are added; any other new, changed or deleted cut is named.</summary>
    static void CutPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        static Dictionary<string, string> Cuts(StructuralModel m) => m.Passthrough.Where(x => x.Heading == EdbSectionCuts.Heading).SelectMany(x => x.Lines)
            .Select(l => (Line: l.Trim(), T: E2kText.Tokenize(l))).Where(x => x.T.Count > 1 && x.T[0] == "SECTIONCUT").GroupBy(x => E2kText.Unquote(x.T[1]))
            .ToDictionary(g => g.Key, g => string.Join("\n", g.Select(x => x.Line)));
        var (a, b) = (Cuts(was), Cuts(now));
        foreach (var (name, line) in b)
        {
            if (a.TryGetValue(name, out var old)) { if (old != line) No($"changing section cut {name}"); continue; }
            var t = E2kText.Tokenize(line);
            var group = t.Count > 5 && t[4] == "GROUP" ? E2kText.Unquote(t[5]) : E2kText.Value(t, "GROUP") is { } g ? E2kText.Unquote(g) : null;
            if (group is not null && string.Join(" ", t) == string.Join(" ", E2kText.Tokenize(EdbSectionCuts.Line(name, group)))) Do($"add section cut {name} by group {group}", e => e.AddSectionCut(name, group));
            else No($"section cut {name} ({CutWhat(now, name, group)}; ETABS's own saves I08 of batch I and Q01 of batch Q show a cut by a group for analysis at the default place only, so its other fields are not known)");
        }
        // A cut taken away (define_section_cut delete): RemoveSectionCut, which names a cut of a shape no save shows.
        foreach (var name in a.Keys.Where(n => !b.ContainsKey(n))) Do($"delete section cut {name}", e => e.RemoveSectionCut(name));
    }

    /// <summary>What a new cut has beyond the proven shape, in the form's words, from its Section Cut Definitions row.</summary>
    static string CutWhat(StructuralModel m, string name, string? group)
    {
        var r = (m.DefinitionTables?.GetValueOrDefault(StructureExtras.CutTable) ?? []).Find(x => x.GetValueOrDefault("Name") == name) ?? [];
        string V(string k) => r.GetValueOrDefault(k) ?? "";
        var said = new List<string> { group is null ? "not by a group" : "group " + group };
        if (V("DefinedBy") is { Length: > 0 } by && by != "Group") said.Add("defined by " + by);
        if (V("ResultType") is { Length: > 0 } type && type != "Analysis") said.Add("result type " + type);
        if (V("ResultLoc") is { Length: > 0 } loc && loc != "Default") said.Add($"forces at a user location x {V("LocX")} y {V("LocY")} z {V("LocZ")}");
        foreach (var (k, axis) in new[] { ("RotAboutZ", "Z"), ("RotAboutY", "Y"), ("RotAboutX", "X") })
            if (V(k) is { Length: > 0 } turn && turn != "0") said.Add($"rotated {turn} about {axis}");
        return string.Join(", ", said);
    }

    /// <summary>A new cut CutPlan names already (not in ETABS's words): its rows are not said a second time.</summary>
    static bool CutNamedByPlan(StructuralModel was, StructuralModel target, Dictionary<string, string> row) =>
        row.GetValueOrDefault("Name") is { Length: > 0 } name
        && !was.Passthrough.Where(x => x.Heading == EdbSectionCuts.Heading).SelectMany(x => x.Lines).Any(l => E2kText.Tokenize(l) is { Count: > 1 } t && t[0] == "SECTIONCUT" && E2kText.Unquote(t[1]) == name)
        && target.Passthrough.Where(x => x.Heading == EdbSectionCuts.Heading).SelectMany(x => x.Lines).Any(l => E2kText.Tokenize(l) is { Count: > 1 } t && t[0] == "SECTIONCUT" && E2kText.Unquote(t[1]) == name);

    /// <summary>The cut rows a cut in ETABS's words says (CutWords checked them).</summary>
    static bool CutRowSaid(StructuralModel target, Dictionary<string, string> row) =>
        target.Passthrough.Where(x => x.Heading == EdbSectionCuts.Heading).SelectMany(x => x.Lines)
            .Select(l => (Line: l.Trim(), T: E2kText.Tokenize(l))).Any(x => x.T.Count > 5 && x.T[4] == "GROUP" && (row.GetValueOrDefault("Group") is not { Length: > 0 } g || g == E2kText.Unquote(x.T[5]))
                && x.Line == EdbSectionCuts.Line(row.GetValueOrDefault("Name") ?? "\u0001", E2kText.Unquote(x.T[5])));
}
