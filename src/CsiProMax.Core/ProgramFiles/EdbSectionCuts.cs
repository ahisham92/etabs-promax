using System.Text;
using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Section cuts in the .EDB: section 7's list after the groups, one SectionCut@1 record each. Three shapes are proven by
/// ETABS 23.2's own saves, field for field:
/// - by a group, for analysis, at the default place, no rotation (I08 of batch I by All, Q01 of batch Q by CPM-G, the
///   second group: field Group is the group's place in the group list from 1): SECTIONCUT "CPM-SC" DEFINEDBY "Group"
///   GROUP "All" CUTFOR "Analysis" ROTABOUTZ 0 ROTABOUTYY 0 ROTABOUTXXX 0.
/// - by a group, Wall Design, at a user place, at an angle (E1 of 2026-12-14, CPM-SC2 Design, Wall axes, angle 30 at
///   1000, 2000, 3000 mm): ResultType 2, DesignAngle 30, DefaultPlace 0 and X Y Z, and the axes (local 1 up Z, local 2
///   at the angle from X): SECTIONCUT "CPM-SC2" DEFINEDBY "Group" GROUP "CPM-SCG2" CUTFOR "Wall Design" X 1000 Y 2000
///   Z 3000 DESIGNANGLE 30 CUTSIDE "Top".
/// - by one quadrilateral, for analysis, at the default place (E2 of 2026-12-14, CPM-SC on group CPM-G): DefinedBy 257,
///   Side 1, one SectionCutQuad of the four corners: SECTIONCUT ... DEFINEDBY "Quads" ... CUTSIDE "Positive 3 Axis",
///   then a QUADPOINT line a corner.
/// Before E1 the layout read fields 7-21 as d d b i d*6 b*5 (all 0 but one in I08), which E1's doubles and E2's list
/// showed wrong; the bytes of I08 and Q01 read the same in the new layout.
/// - by a group, for analysis, at a user place, turned about Y or X (FS10 and FS11 of 2026-12-16 on VD02, CPM-SCY and
///   CPM-SCX by All at 1000, 2000, 3000 mm, 10 degrees): DefaultPlace 0 and X Y Z, the turns in the doubles after Z
///   (about Z, about Y, about X), the axes left 0: SECTIONCUT "CPM-SCY" DEFINEDBY "Group" GROUP "All" CUTFOR "Analysis"
///   X 1000 Y 2000 Z 3000 ROTABOUTZ 0 ROTABOUTYY 10 ROTABOUTXXX 0, with no CUTSIDE.
/// - by a group, Spandrel Design or Slab Design, at the default place, angle 0 (W02 and W03 of 2026-12-17 on VD02,
///   CPM-SCSP and CPM-SCSL by All, the form's side "Top or Right or Positive3"): ResultType 3 (Spandrel) or 4 (Slab),
///   Side 0 and DefaultPlace 1 as the Wall cut's, and the same axes in both (1 0 0 / 0 0 -1 / 0 1 0). No .e2k was
///   exported with them, so their words follow E1's Wall Design line: CUTFOR "Spandrel Design" (or "Slab Design")
///   DESIGNANGLE 0 CUTSIDE "Top"; the reader and the writer keep the same words.
/// - by one quadrilateral, for analysis, at a user place, turned about Z, on either side (SC1 of 2026-12-23, SCut1 and SCut2, saved by
///   Draw Section Cut's Save Left and Save Right Side Cut): E2's record with field 7 = 1 on the negative side, DefaultPlace 0 with X Y Z,
///   the turn in the double after Z and the axes turned by it.
/// - by a group, for analysis, turned about all three axes at a user place and about one at the default place; and Wall, Spandrel and
///   Slab Design at a user place and at the default one, at an angle, a Wall cut on its other side (GP10a of 2026-12-23, ten cuts by ETABS's
///   own table): field 7 is 1 on that side and CUTSIDE is "Top" or "Bottom" for a Wall, "Right" (or "Left", in no save) for a Spandrel or
///   Slab. Made by the table, all axes are 0, as the forms' own (E1, W02, W03) are once shown.
/// Any other shape (more quadrilaterals) is not known and is named.
/// </summary>
public static class EdbSectionCuts
{
    public const string Heading = "SECTION CUTS";

    /// <summary>A cut of one of the proven shapes. Quad: the four corners (x, y, z) of a quadrilateral cut, else null.
    /// At: the user place of a design cut or an analysis cut by a group, null for the default place.
    /// TurnY, TurnX: an analysis cut's turn about Y and about X in degrees (FS10, FS11), only at a user place.
    /// Axes: a design cut's design type, Wall (E1), Spandrel (W02) or Slab (W03).</summary>
    public sealed record Cut(string Name, string Group, bool Design = false, double Angle = 0, (double X, double Y, double Z)? At = null, double[][]? Quad = null, double TurnY = 0, double TurnX = 0, string Axes = "Wall", double TurnZ = 0, bool Negative = false);

    /// <summary>A design cut's ResultType by its design type: Wall 2 (E1), Spandrel 3 (W02), Slab 4 (W03).</summary>
    internal static readonly string[] DesignTypes = ["", "", "Wall", "Spandrel", "Slab"];

    /// <summary>W02's and W03's axes of a Spandrel or Slab design cut at the default place, angle 0.</summary>
    internal static readonly double[] SpandrelSlabAxes = [1, 0, 0, 0, 0, -1, 0, 1, 0];

    /// <summary>A design cut an ETABS save shows (E1, W02, W03, GP10a): all but a Spandrel or Slab cut on the left side.</summary>
    public static bool ProvenDesign(Cut c) => c.Axes == "Wall" || !c.Negative;

    /// <summary>ETABS's word for a design cut's side: "Top or Right or Positive3" and "Bottom or Left or Negative3" on its form.</summary>
    static string Side(Cut c) => (c.Axes == "Wall", c.Negative) switch { (true, false) => "Top", (true, true) => "Bottom", (false, false) => "Right", _ => "Left" };

    /// <summary>ETABS's own line for a cut by a group for analysis at the default place.</summary>
    public static string Line(string name, string group = "All") => Lines(new Cut(name, group))[0];

    static string N(double v) => E2kText.Number(v);

    /// <summary>ETABS's own lines for a cut, as its .e2k export of I08, E1 and E2 has them.</summary>
    public static List<string> Lines(Cut c)
    {
        var head = $"SECTIONCUT {E2kText.Quote(c.Name)} DEFINEDBY \"{(c.Quad is null ? "Group" : "Quads")}\" GROUP {E2kText.Quote(c.Group)}";
        if (c.Design)
            return [head + $" CUTFOR \"{c.Axes} Design\"" + (c.At is { } at ? $" X {N(at.X)} Y {N(at.Y)} Z {N(at.Z)}" : "") + $" DESIGNANGLE {N(c.Angle)} CUTSIDE \"{Side(c)}\""];
        if (c.Quad is null) return [head + " CUTFOR \"Analysis\"" + (c.At is { } p ? $" X {N(p.X)} Y {N(p.Y)} Z {N(p.Z)}" : "") + $" ROTABOUTZ {N(c.TurnZ)} ROTABOUTYY {N(c.TurnY)} ROTABOUTXXX {N(c.TurnX)}"];
        var lines = new List<string> { head + " CUTFOR \"Analysis\"" + (c.At is { } u ? $" X {N(u.X)} Y {N(u.Y)} Z {N(u.Z)}" : "") + $" ROTABOUTZ {N(c.TurnZ)} ROTABOUTYY {N(c.TurnY)} ROTABOUTXXX {N(c.TurnX)} CUTSIDE \"{(c.Negative ? "Negative" : "Positive")} 3 Axis\"" };
        for (var i = 0; i < 4; i++) lines.Add($"SECTIONCUT {E2kText.Quote(c.Name)} QUADPOINT {i + 1} QUADX {N(c.Quad[i][0])} QUADY {N(c.Quad[i][1])} QUADZ {N(c.Quad[i][2])}");
        return lines;
    }

    /// <summary>The cut a record holds when it is of a proven shape, else null. Groups: the group names in the file's
    /// order (All first).</summary>
    public static Cut? Read(Value cut, IReadOnlyList<string> groups)
    {
        if (cut.Items is not { Count: 31 } f || f[1].Kind != Kind.Text) return null;
        if (f[2].Number != 1 || f[4].Number != 0 || f[7].Number is not (0 or 1) || f[7].Number == 1 && f[3].Number != 257 && f[6].Number is not (2 or 3 or 4)) return null;
        var place = f[5].Number;
        if (place < 1 || place > groups.Count) return null;
        var group = groups[(int)place - 1];
        // Fields 19 on: two blank vectors, the axes, six doubles and three bytes, all 0 but the axes of a design cut.
        static bool Zero(Value x) => x.Kind == Kind.Double ? x.Double == 0 : x.Items is null ? x.Number == 0 && (x.Bytes is not { Length: > 0 } b || b.All(y => y == 0)) : x.Items.All(Zero);
        if (!Zero(f[19]) || !Zero(f[20]) || Enumerable.Range(22, 9).Any(i => !Zero(f[i]))) return null;
        // 15-17: the turns about Z, Y and X (FS10, FS11 for Y and X; Z on SC1's quadrilateral cuts and GP10a's by a group); 18 always 0.
        if (f[18].Double != 0) return null;
        var turnZ = f[15].Double;
        var (turnY, turnX) = (f[16].Double, f[17].Double);
        var (definedBy, type, angle, side, quads, byDefault) = (f[3].Number, f[6].Number, f[8].Double, f[9].Number, f[10].Items, f[11].Number);
        (double, double, double) at = (f[12].Double, f[13].Double, f[14].Double);
        // Once the program has shown a cut or run the model it keeps the default place it worked out (the middle of the group's joints) and the axes
        // its turns give: the cut of a run model was not read at all before (RS1N and RS1P of 2026-12-31).
        if (byDefault == 1) at = (0, 0, 0);
        bool Fits() => Zero(f[21]) || f[21].Items is { Count: 9 } x && (turnY != 0 || turnX != 0 || x.Zip(Turned(turnZ)).All(v => Math.Abs(v.First.Double - v.Second) < 1e-6));
        if (definedBy == 1 && type == 1 && angle == 0 && side == 0 && quads is null && byDefault == 1 && Fits())
            return new Cut(f[1].Text, group, TurnY: turnY, TurnX: turnX, TurnZ: turnZ);
        if (definedBy == 1 && type == 1 && angle == 0 && side == 0 && quads is null && byDefault == 0 && Fits())
            return new Cut(f[1].Text, group, At: at, TurnY: turnY, TurnX: turnX, TurnZ: turnZ);
        if ((turnY != 0 || turnX != 0 || turnZ != 0) && definedBy != 257) return null;
        if (definedBy == 1 && type == 2 && side == 0 && quads is null && f[21].Items is { Count: 9 } axes && (Zero(f[21]) || Same(axes, Axes(angle))) && (byDefault == 1 ? at == (0, 0, 0) : byDefault == 0))
            return new Cut(f[1].Text, group, true, angle, byDefault == 0 ? at : null, Negative: f[7].Number == 1);
        // Spandrel or Slab at the default place, angle 0 (W02, W03), and at an angle or a user place (GP10a).
        if (definedBy == 1 && type is 3 or 4 && side == 0 && quads is null && (byDefault == 1 ? at == (0, 0, 0) : byDefault == 0) && f[21].Items is { Count: 9 } sa && (Zero(f[21]) || Same(sa, TurnedSpandrelSlabAxes(angle))))
            return new Cut(f[1].Text, group, true, angle, byDefault == 0 ? at : null, Axes: DesignTypes[type], Negative: f[7].Number == 1);
        if (definedBy == 257 && type == 1 && angle == 0 && side == 1 && quads is [{ Class: "SectionCutQuad", Items: [{ Items: { Count: 4 } x }, { Items: { Count: 4 } y }, { Items: { Count: 4 } z }] }]
            && (byDefault == 1 ? Fits() : byDefault == 0 && f[21].Items is { Count: 9 } turned && turned.Zip(Turned(f[15].Double)).All(v => Math.Abs(v.First.Double - v.Second) < 1e-6)))
            return new Cut(f[1].Text, group, At: byDefault == 0 ? at : null, TurnZ: f[15].Double, TurnY: turnY, TurnX: turnX, Negative: f[7].Number == 1, Quad: Enumerable.Range(0, 4).Select(i => new[] { x[i].Double, y[i].Double, z[i].Double }).ToArray());
        return null;
    }

    static bool Same(List<Value> values, double[] want) => values.Select(v => v.Double).SequenceEqual(want);

    /// <summary>A design cut's axes, as E1 holds them by rows: local 1 up Z, local 2 at the angle from X, local 3 across
    /// (angle 30: 0 0.866 -0.5 / 0 0.5 0.866 / 1 0 0).</summary>
    internal static double[] Axes(double angle)
    {
        var r = angle * Math.PI / 180;
        var (c, s) = (Math.Cos(r), Math.Sin(r));
        return [0, c, -s, 0, s, c, 1, 0, 0];
    }

    /// <summary>A Spandrel or Slab design cut's axes at an angle about Z: W02's and W03's turned as E1's Wall axes are (the angle in no save).</summary>
    internal static double[] TurnedSpandrelSlabAxes(double angle)
    {
        if (angle == 0) return SpandrelSlabAxes;
        var (s, c) = Math.SinCos(angle * Math.PI / 180);
        return [c, 0, s, s, 0, -c, 0, 1, 0];
    }

    /// <summary>The axes of a quadrilateral cut at a user place turned about Z, by rows (SC1).</summary>
    internal static double[] Turned(double angle)
    {
        var (s, c) = Math.SinCos(angle * Math.PI / 180);
        return [c, -s, 0, s, c, 0, 0, 0, 1];
    }

    /// <summary>The cut the Engine's lines for one cut say, when they are ETABS's words of a proven shape.</summary>
    public static Cut? Parse(string name, IReadOnlyList<string> lines)
    {
        if (lines.Count == 0) return null;
        var t = E2kText.Tokenize(lines[0]);
        if (E2kText.Value(t, "GROUP") is not { } g) return null;
        var group = E2kText.Unquote(g);
        double Num(IReadOnlyList<string> w, string k) => E2kText.TryNumber(E2kText.Value(w, k), out var v) ? v : double.NaN;
        Cut? cut = null;
        if (E2kText.Value(t, "DEFINEDBY") == "Quads" && lines.Count == 5)
        {
            var quad = lines.Skip(1).Select(E2kText.Tokenize).Select(w => new[] { Num(w, "QUADX"), Num(w, "QUADY"), Num(w, "QUADZ") }).ToArray();
            if (quad.All(p => p.All(double.IsFinite)))
                cut = new Cut(name, group, Quad: quad, At: E2kText.Value(t, "X") is null ? null : (Num(t, "X"), Num(t, "Y"), Num(t, "Z")), TurnZ: Num(t, "ROTABOUTZ"), Negative: E2kText.Value(t, "CUTSIDE") == "Negative 3 Axis");
            if (cut is { At: null } && cut.TurnZ != 0) return null;
        }
        else if (E2kText.Value(t, "CUTFOR") is "Wall Design" or "Spandrel Design" or "Slab Design" && lines.Count == 1)
        {
            var at = E2kText.Value(t, "X") is null ? ((double, double, double)?)null : (Num(t, "X"), Num(t, "Y"), Num(t, "Z"));
            cut = new Cut(name, group, true, Num(t, "DESIGNANGLE"), at, Axes: E2kText.Value(t, "CUTFOR")![..^" Design".Length], Negative: E2kText.Value(t, "CUTSIDE") is "Bottom" or "Left");
        }
        else if (lines.Count == 1)
            cut = new Cut(name, group, At: E2kText.Value(t, "X") is null ? null : (Num(t, "X"), Num(t, "Y"), Num(t, "Z")), TurnY: Num(t, "ROTABOUTYY"), TurnX: Num(t, "ROTABOUTXXX"), TurnZ: Num(t, "ROTABOUTZ"));
        // Only lines that are exactly what ETABS writes for that cut.
        return cut is not null && Lines(cut).Select(Words).SequenceEqual(lines.Select(Words)) ? cut : null;
    }

    static string Words(string line) => string.Join(" ", E2kText.Tokenize(line));
}

public sealed partial class EdbEdits
{
    /// <summary>Adds a section cut by a group, for analysis, at the default place (I08 of batch I by All, Q01 of batch Q by
    /// CPM-G): the group by its place in the group list from 1.</summary>
    public void AddSectionCut(string name, string group) => AddSectionCut(new EdbSectionCuts.Cut(name, group));

    /// <summary>Adds a section cut of a proven shape (EdbSectionCuts): I08's and Q01's, E1's Wall Design cut or E2's cut by
    /// one quadrilateral.</summary>
    public void AddSectionCut(EdbSectionCuts.Cut c)
    {
        var groups = List(GroupsSection, 0, "groups").Select(g => g.Field("Name")?.Text ?? "").ToList();
        // All, the group of everything, is the first in every save (I08 gave it 1).
        var place = c.Group == "All" ? 1 : groups.FindIndex(g => g == c.Group) + 1;
        if (place < 1) throw Refused($"a section cut on group {c.Group}, which the file does not have");
        var list = Model.Section(GroupsSection).Field("SectionCuts") ?? throw NoTemplate("the section cut list");
        list.Items ??= [];
        if (list.Items.Any(x => x.Items?[1].Text == c.Name)) throw Refused($"a second section cut named {c.Name}");
        var type = c.Design ? Array.IndexOf(EdbSectionCuts.DesignTypes, c.Axes) : 1;
        if (c.Design && (type < 2 || c.Quad is not null)) throw Refused($"section cut {c.Name} for {c.Axes} design other than by a group");
        if (c.Design && !EdbSectionCuts.ProvenDesign(c)) NotProvenInEtabs($"section cut {c.Name} for {c.Axes} design on the left side");
        var fields = Model.Layouts.Of("SectionCut", 1, Model.Version) ?? throw NoTemplate("the section cut layout");
        var cut = new Value { Kind = Kind.Record, Class = "SectionCut", Format = 1, Items = BlankFields(fields) };
        var f = cut.Items!;
        if (f.Count != 31) throw NoTemplate("a section cut of 31 fields (the layout of I08, E1 and E2)");
        SetText(f[0], Guid.NewGuid().ToString("D"));
        SetText(f[1], c.Name);
        (f[2].Number, f[3].Number, f[4].Number, f[5].Number, f[6].Number) = (1, c.Quad is null ? 1 : 257, 0, place, type);
        SetDouble(f[8], c.Design ? c.Angle : 0);
        if (c.TurnZ != 0 && (c.Quad is not null && c.At is null || c.Design) || c.Negative && c.Quad is null && !c.Design) throw Refused($"section cut {c.Name} turned about Z or on the negative side other than as SC1's quadrilateral cuts");
        f[7].Number = c.Negative ? 1 : 0;
        SetDouble(f[15], c.TurnZ);
        f[9].Number = c.Quad is null ? 0 : 1;
        f[11].Number = c.At is null ? 1 : 0;
        if (c.At is { } at) { SetDouble(f[12], at.X); SetDouble(f[13], at.Y); SetDouble(f[14], at.Z); }
        // The three turns stand side by side in the record, about Z, Y and X, at a user place or the default one (GP10a); in no save of SAFE's.
        if (c.TurnZ != 0 && c.Quad is null && (IsSafe20 || IsSafe227)) NotProvenIn227($"section cut {c.Name} turned about Z");
        if (c.TurnY != 0 || c.TurnX != 0)
        {
            if (c.Design || c.Quad is not null) throw Refused($"section cut {c.Name} turned about Y or X other than as an analysis cut by a group (FS10, FS11)");
            SetDouble(f[16], c.TurnY); SetDouble(f[17], c.TurnX);
        }
        if (c.Quad is { Length: 4 } q)
        {
            var corners = Model.Layouts.Of("SectionCutQuad", 1, Model.Version) ?? throw NoTemplate("the quadrilateral layout");
            var quad = new Value { Kind = Kind.Record, Class = "SectionCutQuad", Format = 1, Items = BlankFields(corners) };
            for (var k = 0; k < 3; k++) quad.Items![k].Items = q.Select(p => DoubleValue(p[k])).ToList();
            f[10].Items = [quad];
        }
        else if (c.Quad is not null) throw Refused($"section cut {c.Name} by {c.Quad.Length} corners (E2 shows one quadrilateral of four)");
        var vector = Model.Layouts.Of("VectorSpecification", 1, Model.Version) ?? throw NoTemplate("the vector layout");
        foreach (var k in new[] { 19, 20 }) f[k] = new Value { Kind = Kind.Record, Name = f[k].Name, Class = "VectorSpecification", Format = 1, Items = BlankFields(vector) };
        f[21].Rows = 3; f[21].Columns = 3;
        // A design cut's axes as its form keeps them (E1, W02, W03); one on the other side, and a Spandrel or Slab cut turned or placed, as GP10a's: none.
        var asForm = !c.Negative && (type == 2 || c.Angle == 0 && c.At is null);
        f[21].Items = (c.Design && !asForm ? new double[9] : !c.Design ? c.Quad is not null && c.At is not null ? EdbSectionCuts.Turned(c.TurnZ) : new double[9] : type == 2 ? EdbSectionCuts.Axes(c.Angle) : EdbSectionCuts.TurnedSpandrelSlabAxes(c.Angle)).Select(DoubleValue).ToList();
        if (EdbSectionCuts.Read(cut, groups) is null) throw NoTemplate($"a section cut of the shapes ETABS saved (I08, Q01, E1, E2, FS10, FS11, W02, W03) for {c.Name}");
        list.Items.Add(cut);
        Changed();
    }

    /// <summary>A section cut changed (define_section_cut on one the file has; single changes, 2026-12-23): made anew and put in the old
    /// one's place in the list with its GUID, as ETABS keeps a definition changed in its form. Nothing else holds a cut by its place.</summary>
    public void ChangeSectionCut(EdbSectionCuts.Cut c)
    {
        var list = Model.Section(GroupsSection).Field("SectionCuts") ?? throw NoTemplate("the section cut list");
        var old = list.Items?.Find(x => x.Items?[1].Text == c.Name) ?? throw new InvalidDataException($"The model has no section cut {c.Name}.");
        var groups = List(GroupsSection, 0, "groups").Select(g => g.Field("Name")?.Text ?? "").ToList();
        if (EdbSectionCuts.Read(old, groups) is null) throw Refused($"changing section cut {c.Name}, which is not of a shape ETABS's saves show");
        var at = list.Items.IndexOf(old);
        list.Items.RemoveAt(at);
        try { AddSectionCut(c); }
        catch { list.Items.Insert(at, old); throw; }
        var made = list.Items[^1];
        list.Items.RemoveAt(list.Items.Count - 1);
        SetText(made.Items![0], old.Items![0].Text!);
        list.Items.Insert(at, made);
        Changed();
    }

    /// <summary>Takes a section cut of a proven shape away (define_section_cut delete; 0.4.113 every-option test, bug 10,
    /// Ehab 2026-12-07): the opposite of AddSectionCut, which ETABS 23.2's own saves prove both ways (Q00-resave has no cut
    /// and its section cut list is "none"; Q01 has the one record and nothing else in section 7 but its group). Nothing
    /// else holds a cut by its place. The list left empty goes back to "none", as Q00 has it. A cut of another shape
    /// may hold more than no save shows, so it is named.</summary>
    public void RemoveSectionCut(string name)
    {
        var list = Model.Section(GroupsSection).Field("SectionCuts") ?? throw NoTemplate("the section cut list");
        var cut = list.Items?.Find(c => c.Items?[1].Text == name) ?? throw new InvalidDataException($"The model has no section cut {name}.");
        var groups = List(GroupsSection, 0, "groups").Select(g => g.Field("Name")?.Text ?? "").ToList();
        if (EdbSectionCuts.Read(cut, groups) is null) throw Refused($"deleting section cut {name}, which is not of a shape ETABS's saves I08, Q01, E1, E2, FS10, FS11, W02 and W03 show");
        list.Items!.Remove(cut);
        if (list.Items.Count == 0) { list.Items = null; list.Rows = list.Columns = 0; }
        Changed();
    }
}

public static partial class EdbSave
{
    static bool Is(Dictionary<string, string> x, string k, params string[] ok) => ok.Contains(x.GetValueOrDefault(k) ?? "");
    static bool Zeros(Dictionary<string, string> r, params string[] keys) => keys.All(k => Is(r, k, "", "0"));

    /// <summary>The cut the Engine's SECTIONCUT "name" GROUP "group" line and its Section Cut Definitions row say, when it is
    /// of a proven shape (EdbSectionCuts), else null.</summary>
    static EdbSectionCuts.Cut? CutOf(string name, string group, Dictionary<string, string>? r)
    {
        if (r is null) return new(name, group);
        // AdvanceAxes, and ElemSide on a cut by a group for analysis, are SAP2000's own (StructureExtras.SapOnly) and were
        // written as I08's cut before E1; they stay so.
        if (!Is(r, "Group", "", group)) return null;
        var user = Is(r, "ResultLoc", "User");
        if (!user && !Is(r, "ResultLoc", "", "Default")) return null;
        double V(string k) => E2kText.TryNumber(r.GetValueOrDefault(k), out var v) ? v : 0;
        var quads = Is(r, "DefinedBy", "Quadrilateral", "Quads");
        if (!quads && !Is(r, "DefinedBy", "", "Group")) return null;
        // NumQuads, QuadNum, PointNum, QuadX-Z: the program's own read-back of a cut; the Engine keeps Quads.
        if (!new[] { "AxisAngle", "ElementSide", "NumQuads", "QuadNum", "PointNum", "QuadX", "QuadY", "QuadZ" }.All(k => Is(r, k, ""))) return null;
        if (Is(r, "ResultType", "Design"))
        {
            var bottom = Is(r, "ElemSide", "Bottom", "Left", "Bottom or Left or Negative3");
            if (quads || !bottom && !Is(r, "ElemSide", "", "Top", "Right", "Top or Right or Positive3") || !Zeros(r, "RotAboutY", "RotAboutX")) return null;
            // E1, W02, W03 and GP10a: Wall, Spandrel or Slab axes, either side, the angle (DesignAngle, or the rotation about Z it was given as); no other turn.
            if (!Is(r, "DesignType", "", "Wall", "Spandrel", "Slab")) return null;
            var angle = r.ContainsKey("DesignAngle") ? V("DesignAngle") : V("RotAboutZ");
            if (r.ContainsKey("DesignAngle") && !Zeros(r, "RotAboutZ") && V("RotAboutZ") != angle) return null;
            return new(name, group, true, angle, user ? (V("LocX"), V("LocY"), V("LocZ")) : null, Axes: r.GetValueOrDefault("DesignType") is { Length: > 0 } type ? type : "Wall", Negative: bottom);
        }
        if (!Is(r, "ResultType", "", "Analysis") || r.ContainsKey("DesignType") || r.ContainsKey("DesignAngle")) return null;
        // FS10, FS11 and GP10a: an analysis cut by a group at a user place or the default one, turned about any axis.
        if (!quads && (user || Zeros(r, "LocX", "LocY", "LocZ"))) return new(name, group, At: user ? (V("LocX"), V("LocY"), V("LocZ")) : null, TurnY: V("RotAboutY"), TurnX: V("RotAboutX"), TurnZ: V("RotAboutZ"));
        // SC1: a quadrilateral cut at a user place turned about Z, on either side.
        if (user ? !quads || !Zeros(r, "RotAboutY", "RotAboutX") : !Zeros(r, "RotAboutZ", "RotAboutY", "RotAboutX", "LocX", "LocY", "LocZ")) return null;
        // E2: one quadrilateral of four corners, the positive side.
        if (!Is(r, "ElemSide", "", "Positive", "Positive 3 Axis", "Negative", "Negative 3 Axis")) return null;
        var corners = (r.GetValueOrDefault("Quads") ?? "").Split('|');
        if (corners.Length != 1) return null;
        var points = corners[0].Split(';').Select(p => p.Split(',').Select(x => E2kText.TryNumber(x, out var v) ? v : double.NaN).ToArray()).ToArray();
        return points.Length == 4 && points.All(p => p.Length == 3 && p.All(double.IsFinite))
            ? new(name, group, Quad: points, At: user ? (V("LocX"), V("LocY"), V("LocZ")) : null, TurnZ: user ? V("RotAboutZ") : 0, Negative: Is(r, "ElemSide", "Negative", "Negative 3 Axis")) : null;
    }

    /// <summary>The Engine's own cut lines (SECTIONCUT "name" GROUP "group") put in ETABS's words when the line and its row
    /// say a cut of a proven shape (I08, Q01, E1, E2).</summary>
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
            if (r.Count > 1 || CutOf(name, group, r.FirstOrDefault()) is not { } cut) continue;
            var lines = EdbSectionCuts.Lines(cut);
            s.Lines.RemoveAt(i);
            s.Lines.InsertRange(i, lines.Select(l => "  " + l));
            i += lines.Count - 1;
        }
    }

    /// <summary>Each cut's lines by its name.</summary>
    static Dictionary<string, List<string>> CutLines(StructuralModel m) => m.Passthrough.Where(x => x.Heading == EdbSectionCuts.Heading).SelectMany(x => x.Lines)
        .Select(l => (Line: l.Trim(), T: E2kText.Tokenize(l))).Where(x => x.T.Count > 1 && x.T[0] == "SECTIONCUT").GroupBy(x => E2kText.Unquote(x.T[1]))
        .ToDictionary(g => g.Key, g => g.Select(x => x.Line).ToList());

    /// <summary>New cuts of a proven shape are added; any other new or changed cut is named.</summary>
    static void CutPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do, Action<string, Action<EdbEdits>> First, Action<string> No)
    {
        var (a, b) = (CutLines(was), CutLines(now));
        foreach (var (name, lines) in b)
        {
            if (a.TryGetValue(name, out var old)) { if (string.Join("\n", old) != string.Join("\n", lines)) { if (EdbSectionCuts.Parse(name, lines) is { } changed) Do($"change section cut {name}", e => e.ChangeSectionCut(changed)); else No($"changing section cut {name} to {CutWhat(now, name, null)}"); } continue; }
            var t = E2kText.Tokenize(lines[0]);
            var group = E2kText.Value(t, "GROUP") is { } g ? E2kText.Unquote(g) : null;
            if (EdbSectionCuts.Parse(name, lines) is { } cut) Do($"add section cut {name} by {(cut.Quad is null ? "group " + cut.Group : "a quadrilateral")}{(cut.Design ? $", {cut.Axes} Design at {E2kText.Number(cut.Angle)} degrees" : "")}{(!cut.Design && cut.At is not null ? $", analysis at a user place turned {E2kText.Number(cut.TurnY)} about Y and {E2kText.Number(cut.TurnX)} about X" : "")}", e => e.AddSectionCut(cut));
            else No($"section cut {name} ({CutWhat(now, name, group)}; ETABS's own saves I08, Q01, E1, E2, FS10, FS11, W02 and W03 show a cut by a group for analysis at the default place or at a user place turned about Y or X, a Wall Design cut by a group, a Spandrel or Slab Design cut by a group at the default place at angle 0 and a cut by one quadrilateral for analysis, so its other fields are not known)");
        }
        // A cut taken away (define_section_cut delete): RemoveSectionCut, which names a cut of a shape no save shows. Before
        // the groups' own deletes: a group goes with the cuts made of it (Ahmed 2026-12-24).
        foreach (var name in a.Keys.Where(n => !b.ContainsKey(n))) First($"delete section cut {name}", e => e.RemoveSectionCut(name));
    }

    /// <summary>What a new cut has beyond the proven shapes, in the form's words, from its Section Cut Definitions row.</summary>
    static string CutWhat(StructuralModel m, string name, string? group)
    {
        var r = (m.DefinitionTables?.GetValueOrDefault(StructureExtras.CutTable) ?? []).Find(x => x.GetValueOrDefault("Name") == name) ?? [];
        string V(string k) => r.GetValueOrDefault(k) ?? "";
        var said = new List<string> { group is null ? "not by a group" : "group " + group };
        if (V("DefinedBy") is { Length: > 0 } by && by != "Group") said.Add("defined by " + by);
        if (V("ResultType") is { Length: > 0 } type && type != "Analysis") said.Add("result type " + type);
        if (V("DesignType") is { Length: > 0 } dt) said.Add("design axes " + dt);
        if (V("ElemSide") is { Length: > 0 } side) said.Add("side " + side);
        if (V("ResultLoc") is { Length: > 0 } loc && loc != "Default") said.Add($"forces at a user location x {V("LocX")} y {V("LocY")} z {V("LocZ")}");
        foreach (var (k, axis) in new[] { ("RotAboutZ", "Z"), ("RotAboutY", "Y"), ("RotAboutX", "X") })
            if (V(k) is { Length: > 0 } turn && turn != "0") said.Add($"rotated {turn} about {axis}");
        return string.Join(", ", said);
    }

    /// <summary>A new cut CutPlan names already (not in ETABS's words): its rows are not said a second time.</summary>
    static bool CutNamedByPlan(StructuralModel was, StructuralModel target, Dictionary<string, string> row) =>
        row.GetValueOrDefault("Name") is { Length: > 0 } name && !CutLines(was).ContainsKey(name) && CutLines(target).ContainsKey(name);

    /// <summary>The cut rows a cut in ETABS's words says (CutWords checked them).</summary>
    static bool CutRowSaid(StructuralModel target, Dictionary<string, string> row) =>
        row.GetValueOrDefault("Name") is { Length: > 0 } name && CutLines(target).TryGetValue(name, out var lines) && EdbSectionCuts.Parse(name, lines) is { } cut
        && (row.GetValueOrDefault("Group") is not { Length: > 0 } g || g == cut.Group);
}
