using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A frame given a frame auto select list, as ETABS 23.2 saved one in FP1 (2026-12-14; found 2026-12-23): Section holds the
/// size the frame is analysed with, the list's own start (W24X94 of A-LatBm), and the 8 bytes after it start with the
/// list's place among the frame sections. A frame on a plain section has 0 there. ETABS 20.2's default steel model, saved
/// by 23.2 (older-pairs), has all 232 frames so: A-LatBm, A-CompBm and A-LatCol in its .$et. The number after the end
/// joints' kinds (field 11) is the design it gets: 1 steel, 2 concrete, 3 composite beam.
/// </summary>
public sealed partial class EdbEdits
{
    const int FAutoList = FSection + 1;
    internal const int FDesignProcedure = 11, NoDesign = 7;

    /// <summary>The place, from 1, of the auto select list a frame is given; 0 for a plain section.</summary>
    internal static int AutoListOf(Value frame) => frame.Items is { Count: > FAutoList } f ? (int)BitConverter.DoubleToInt64Bits(f[FAutoList].Double) : 0;

    // The list's own start section, two places before the list: the place then the number of sections.
    static Value? AutoSelectStart(Value section)
        => section.Field("AutoSelectList") is { Items.Count: > 0 } list ? section.Items![section.Items.IndexOf(list) - 2] : null;

    /// <summary>A list's sizes and the one it starts with, by name; null for a section that is no list.</summary>
    internal static (List<string> Sizes, string? Start)? AutoSelectOf(ProgramModel model, string name)
    {
        var all = model.Section(PropertiesSection).Field("FrameSections")?.Items ?? [];
        if (all.FirstOrDefault(x => x.Field("Name")?.Text == name) is not { } s || s.Field("Shape")?.Number != AutoSelectShape || AutoSelectStart(s) is not { } start) return null;
        string? At(long place) => place >= 1 && place <= all.Count ? all[(int)place - 1].Field("Name")?.Text : null;
        return ([.. s.Field("AutoSelectList")!.Items!.Select(p => At(p.Number)).OfType<string>()], At(start.Number));
    }

    /// <summary>Gives a list its sizes, in the order given, and its start: the one asked for, or the one it has
    /// while that is still in the list, or the first.</summary>
    internal void SetAutoSelectSizes(string name, IReadOnlyList<string> sizes, string? start)
    {
        var all = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        var s = FrameSectionRecord(name);
        if (s.Field("Shape")?.Number != AutoSelectShape || AutoSelectStart(s) is not { } first) throw NoTemplate($"the auto select list {name}");
        var list = s.Field("AutoSelectList")!;
        long Place(string size) => all.FindIndex(x => x.Field("Name")?.Text == size) is var i and >= 0 ? i + 1 : throw new InvalidDataException($"The model has no frame section {size}.");
        var places = sizes.Select(Place).ToList();
        var like = list.Items![0];
        list.Items = [.. places.Select(p => { var v = Fresh(like); v.Number = p; return v; })];
        s.Items![s.Items.IndexOf(list) - 1].Number = places.Count;
        first.Number = start is { Length: > 0 } && sizes.Contains(start) ? Place(start) : places.Contains(first.Number) ? first.Number : places[0];
        Changed();
    }

    /// <summary>
    /// Adds an auto select list (Ahmed 2026-12-24). The lists the programs make for a new model (A-LatCol of 00-base in mm and of RC-PN in
    /// inches) are the same record as any section's, with no outline, no bars and the values of a plain rectangle: 500 x 300 mm with 25 and
    /// 15 mm, or 18 x 10 in with 0.9 and 0.5 in. The start is the one asked for, or the size of middle area.
    /// </summary>
    internal void AddAutoSelectList(string name, IReadOnlyList<string> sizes, string? start, double lengthM)
    {
        var all = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (all.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var places = sizes.Select(size => all.FindIndex(x => x.Field("Name")?.Text == size) is var i and >= 0 ? i + 1 : throw new InvalidDataException($"The model has no frame section {size}.")).ToList();
        var byArea = places.OrderByDescending(p => all[p - 1].Items![SectionAt(all[p - 1], 33)].Double).ToList();
        var first = start is { Length: > 0 } && sizes.ToList().IndexOf(start) is var asked and >= 0 ? places[asked] : byArea[byArea.Count / 2];
        var sibling = all.FirstOrDefault(s => s.Field("Shape")?.Number == AutoSelectShape) ?? all[^1];
        if (!Is(sibling, "FrameSection", IsSafe20 ? 14 : 19)) throw NoTemplate("a frame section of a known format");
        var section = Fresh(sibling);
        var s = section.Items!;
        int At(int place) => SectionAt(section, place);
        foreach (var k in new[] { 1, 5 }) SetText(s[k], "");
        SetText(s[0], name);
        s[FrameSectionMaterial].Number = all[first - 1].Items![FrameSectionMaterial].Number;
        section.Field("Shape")!.Number = AutoSelectShape;
        for (var k = 12; k <= At(32); k++) if (s[k].Kind == Kind.Double) SetDouble(s[k], 0);
        var inches = Math.Abs(lengthM - 0.0254) < 1e-9 || Math.Abs(lengthM - 0.3048) < 1e-9;
        double L(double inch, double metre) => (inches ? inch * 0.0254 : metre) / lengthM;
        double d = L(18, 0.5), b = L(10, 0.3), tf = L(0.9, 0.025), tw = L(0.5, 0.015);
        foreach (var (k, v) in new[] { (12, d), (13, b), (14, tf), (15, tw), (16, tw), (At(17), b), (At(18), tf), (At(19), L(0.75, 0.02)) }) SetDouble(s[k], v);
        if (section.Format == 14) SetDouble(s[17], tw);
        double area = b * d, i33 = b * d * d * d / 12, i22 = d * b * b * b / 12;
        foreach (var (k, v) in new[] { (33, area), (34, area), (35, RectangleTorsion(d, b)), (36, i33), (37, i22), (38, 0), (39, area * 5 / 6), (40, area * 5 / 6), (41, b * d * d / 6), (42, b * d * d / 6), (43, d * b * b / 6), (44, d * b * b / 6),
            (45, b * d * d / 4), (46, d * b * b / 4), (47, d / Math.Sqrt(12)), (48, b / Math.Sqrt(12)), (50, 0), (51, 0), (52, 0), (68, 0) }) SetDouble(s[At(k)], v);
        if (section.Field("Concrete") is { Items: { Count: > 22 } c }) for (var k = 17; k <= 22; k++) if (c[k].Kind == Kind.Double) SetDouble(c[k], 0); else c[k].Number = 0;
        foreach (var part in new[] { "Polygons", "Rebars" })
            if (section.Field(part) is { } list) { list.Items = null; if (s.IndexOf(list) is > 0 and var at && s[at - 1].Kind == Kind.Int32) s[at - 1].Number = 0; }
        section.Field("Color")!.Number = NewColour;
        var members = section.Field("AutoSelectList") ?? throw NoTemplate("a frame section with an auto select list");
        members.Items = [.. places.Select(p => I32(p))];
        (members.Rows, members.Columns) = (1, places.Count);
        var place = s.IndexOf(members);
        (s[place - 1].Number, s[place - 2].Number) = (places.Count, first);
        all.Add(section);
        Changed();
    }

    /// <summary>Gives the frames on a section it again after it was made an auto select list, or was one: a frame on a list holds the size it
    /// is analysed with and the list's place beside it.</summary>
    void GiveSectionAgain(string name)
    {
        var at = SectionIndex(name);
        foreach (var frame in List(ObjectsSection, FrameList, "frames"))
            if (frame.Items is { Count: > FAutoList } f && (AutoListOf(frame) == at || AutoListOf(frame) == 0 && f[FSection].Number == at)) GiveSection(f, at);
    }

    void GiveSection(List<Value> frame, int section)
    {
        var given = Model.Section(PropertiesSection).Field("FrameSections")!.Items![section - 1];
        var start = AutoSelectStart(given);
        if (start is { Number: <= 0 }) throw NoTemplate("the size an auto select list starts at");
        frame[FSection].Number = start?.Number ?? section;
        // A steel section on a frame copied from a concrete one, or the other way: its own design (FP1's 1 beside B1's 2).
        // Its material's type says which: its place (field 6) is 1 for a steel only where the steel is first in the list, as in FP1.
        var design = frame[FDesignProcedure];
        var type = MaterialTypeAt((int)given.Items![FrameSectionMaterial].Number);
        // SAFE designs no column: every column in its own saves, 20.1 and 22.7, holds No Design (2026-12-31).
        if (IsSafeFile && frame[FKind].Number == ColumnKind) design.Number = NoDesign;
        else if (type == SteelType && design.Number is (2 or NoDesign)) design.Number = 1;
        else if (type == ConcreteType && design.Number is (1 or 3 or NoDesign)) design.Number = 2;
        SetDouble(frame[FAutoList], start is null ? 0 : BitConverter.Int64BitsToDouble(section));
    }
}
