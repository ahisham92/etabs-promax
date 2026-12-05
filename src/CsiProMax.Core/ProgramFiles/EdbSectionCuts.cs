using System.Text;
using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Section cuts in the .EDB (I08 of batch I, 2026-12-05): section 7's list after the groups. ETABS 23.2 saved CPM-SC, a
/// cut by group All for analysis at the default place with no rotation, as a SectionCut@1 record with fields 2-6 =
/// 1 1 0 1 1, field 10 = 1 and every other value 0, and its .e2k says SECTIONCUT "CPM-SC" DEFINEDBY "Group" GROUP "All"
/// CUTFOR "Analysis" ROTABOUTZ 0 ROTABOUTYY 0 ROTABOUTXXX 0. Only that shape is read and written; the fields of any other
/// (another group, quadrilaterals, design cuts) are not known yet and are named.
/// </summary>
public static class EdbSectionCuts
{
    public const string Heading = "SECTION CUTS";

    /// <summary>ETABS's own line for a cut of the one proven shape.</summary>
    public static string Line(string name) => $"SECTIONCUT {E2kText.Quote(name)} DEFINEDBY \"Group\" GROUP \"All\" CUTFOR \"Analysis\" ROTABOUTZ 0 ROTABOUTYY 0 ROTABOUTXXX 0";

    static readonly long[] Flags = [1, 1, 0, 1, 1];

    /// <summary>The record is a cut of the proven shape.</summary>
    public static bool Proven(Value cut)
    {
        if (cut.Items is not { Count: 34 } f) return false;
        for (var i = 0; i < 5; i++) if (f[2 + i].Number != Flags[i]) return false;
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
    /// <summary>Adds a section cut by group All, for analysis, at the default place (I08 of batch I).</summary>
    public void AddSectionCut(string name, string group)
    {
        if (group != "All") throw Refused($"a section cut on group {group}; ETABS's save (I08 of batch I) showed group All only");
        var list = Model.Section(GroupsSection).Field("SectionCuts") ?? throw NoTemplate("the section cut list");
        list.Items ??= [];
        if (list.Items.Any(c => c.Items?[1].Text == name)) throw Refused($"a second section cut named {name}");
        var fields = Model.Layouts.Of("SectionCut", 1, Model.Version) ?? throw NoTemplate("the section cut layout");
        var cut = new Value { Kind = Kind.Record, Class = "SectionCut", Format = 1, Items = BlankFields(fields) };
        var f = cut.Items!;
        SetText(f[0], Guid.NewGuid().ToString("D"));
        SetText(f[1], name);
        (f[2].Number, f[3].Number, f[4].Number, f[5].Number, f[6].Number, f[10].Number) = (1, 1, 0, 1, 1, 1);
        var vector = Model.Layouts.Of("VectorSpecification", 1, Model.Version) ?? throw NoTemplate("the vector layout");
        foreach (var k in new[] { 22, 23 }) f[k] = new Value { Kind = Kind.Record, Name = f[k].Name, Class = "VectorSpecification", Format = 1, Items = BlankFields(vector) };
        f[24].Rows = 3; f[24].Columns = 3; f[24].Items = Enumerable.Range(0, 9).Select(_ => DoubleValue(0)).ToList();
        if (!EdbSectionCuts.Proven(cut)) throw NoTemplate("a section cut of I08's shape");
        list.Items.Add(cut);
        Changed();
    }
}

public static partial class EdbSave
{
    /// <summary>The Engine's own cut lines (SECTIONCUT "name" GROUP "group") put in ETABS's words when its rows, if any,
    /// say what I08 shows: defined by group, analysis, default place, no rotation.</summary>
    static void CutWords(StructuralModel m)
    {
        var s = m.Passthrough.Find(x => x.Heading == EdbSectionCuts.Heading);
        if (s is null) return;
        var rows = m.DefinitionTables?.GetValueOrDefault(StructureExtras.CutTable) ?? [];
        for (var i = 0; i < s.Lines.Count; i++)
        {
            var t = E2kText.Tokenize(s.Lines[i]);
            if (t.Count != 4 || t[0] != "SECTIONCUT" || t[2] != "GROUP" || E2kText.Unquote(t[3]) != "All") continue;
            var name = E2kText.Unquote(t[1]);
            var r = rows.Where(x => x.GetValueOrDefault("Name") == name).ToList();
            static bool Is(Dictionary<string, string> x, string k, params string[] ok) => ok.Contains(x.GetValueOrDefault(k) ?? "");
            if (r.Count > 1 || r.Count == 1 && !(Is(r[0], "DefinedBy", "", "Group") && Is(r[0], "Group", "", "All") && Is(r[0], "ResultType", "", "Analysis") && Is(r[0], "ResultLoc", "", "Default")
                && new[] { "RotAboutZ", "RotAboutY", "RotAboutX" }.All(k => Is(r[0], k, "", "0"))
                && new[] { "LocX", "LocY", "LocZ", "AxisAngle", "ElementSide", "NumQuads", "QuadNum", "PointNum", "QuadX", "QuadY", "QuadZ" }.All(k => Is(r[0], k, ""))))
                continue;
            s.Lines[i] = "  " + EdbSectionCuts.Line(name);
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
            if (E2kText.Tokenize(line) is var t && string.Join(" ", t) == string.Join(" ", E2kText.Tokenize(EdbSectionCuts.Line(name)))) Do($"add section cut {name}", e => e.AddSectionCut(name, "All"));
            else No($"section cut {name} ({line}); ETABS's save (I08 of batch I) showed a cut by group All for analysis only");
        }
        foreach (var name in a.Keys.Where(n => !b.ContainsKey(n))) No($"deleting section cut {name}");
    }

    /// <summary>The cut rows a cut in ETABS's words says (CutWords checked them).</summary>
    static bool CutRowSaid(StructuralModel target, Dictionary<string, string> row) =>
        target.Passthrough.Where(x => x.Heading == EdbSectionCuts.Heading).SelectMany(x => x.Lines).Any(l => l.Trim() == EdbSectionCuts.Line(row.GetValueOrDefault("Name") ?? "\u0001"));
}
