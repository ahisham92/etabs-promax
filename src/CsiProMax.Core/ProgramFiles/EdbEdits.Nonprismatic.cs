using System.Buffers.Binary;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// New nonprismatic frame sections (every-button test 2026-12-06: define_frame_shape CPM-NP, two segments of CPM-W and
/// CPM-PIPE). As ETABS 23.2 saved them in V02 and V02b of the big test (SetNonPrismatic on the run copy):
/// <list type="bullet">
/// <item>the section is a FrameSection@19 of no material and Shape 14 that keeps ETABS's placeholder sizes and
/// properties (0.9 x 0.6, A 0.54 ...) and 12 placeholder bars, whatever its segments are; the seed is V02's CPM-NP
/// (Seeds/records-etabs.txt), given its own name and GUIDs. ETABS gives a new one colour 65280 (V02, the default);</item>
/// <item>each segment is a FrameVariableSection@1 in Section 2's list after the frame sections, in order, appended:
/// the section's place in the frame section list, the start and end sections' places (all from 1), the length, its type
/// (1 variable, VLENGTH in the .e2k; 2 absolute, FLENGTH) and the EI33 and EI22 variations (1 linear, 2 parabolic,
/// 3 cubic): V02's CPM-NP 39 36 36 1 1 2 1 and 39 36 37 1 1 1 1, V02b's CPM-NP2 40 37 36 2.5 2 3 2.</item>
/// </list>
/// Nothing else in the file changed between V01 and V02 or V02b. ETABS keeps the section record in the file's units: in N mm
/// as it saved CPM-NP in tonight's E1 (from 00-base), its own seed (NonprismaticSeed); other units are refused by name. ETABS gives the section a concrete record of its own the
/// next time it saves the model (CPM-NP in V02b); a fresh one has none, so the writer writes none.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>One segment: start and end sections by name, an absolute or variable (relative) length, and the EI33
    /// and EI22 variations (1 linear, 2 parabolic, 3 cubic).</summary>
    public sealed record NonprismaticSegment(string Start, string End, bool Absolute, double Length, int EI33, int EI22);

    /// <summary>A frame's own nonprismatic parameters (Assign > Frame > Nonprismatic Parameters): the clear length and the relative distance
    /// its start has on it, 0 and 0 by default. ETABS 23.2 keeps them, the distance first, from the fifth byte after the section's place
    /// (forms-054, N3-before and N3, 2027-01-02), so they lie across the three values fields 22 to 24 read.</summary>
    internal static (double Clear, double Start) NonprismaticParameters(Value frame)
    {
        Span<byte> raw = stackalloc byte[24];
        for (var i = 0; i < 3; i++) frame.Items![22 + i].Bytes.AsSpan(0, 8).CopyTo(raw[(8 * i)..]);
        return (BinaryPrimitives.ReadDoubleLittleEndian(raw[12..]), BinaryPrimitives.ReadDoubleLittleEndian(raw[4..]));
    }

    /// <summary>Gives a frame those parameters, or the default again (null).</summary>
    public void SetNonprismaticParameters(string frame, double? clear, double start)
    {
        var f = FindFrame(frame).Items!;
        if (clear is <= 0 || start is < 0 or > 1) throw Refused($"frame {frame}: a nonprismatic clear length of {N(clear ?? 0)} from {N(start)} (over 0, from 0 to 1)");
        var raw = new byte[24];
        for (var i = 0; i < 3; i++) f[22 + i].Bytes.AsSpan(0, 8).CopyTo(raw.AsSpan(8 * i));
        BinaryPrimitives.WriteDoubleLittleEndian(raw.AsSpan(4), clear is null ? 0 : start);
        BinaryPrimitives.WriteDoubleLittleEndian(raw.AsSpan(12), clear ?? 0);
        for (var i = 0; i < 3; i++) SetDouble(f[22 + i], BinaryPrimitives.ReadDoubleLittleEndian(raw.AsSpan(8 * i)));
        Changed();
    }

    const int NonprismaticShape = 14, AutoSelectShape = 12;

    /// <summary>The seed of ETABS's own nonprismatic record in a file of these units, or null when no save of ETABS's shows
    /// it: ETABS keeps the placeholder sizes and properties in the file's units, so kN m is V02's record and N mm tonight's
    /// E1 (SetNonPrismatic on 00-base, 2026-12-14); any other units are refused by name until a save shows them.</summary>
    public static string? NonprismaticSeed(string force, string length) => (force.ToUpperInvariant(), length.ToUpperInvariant()) switch
    {
        ("KN", "M") => "nonprismatic",
        ("N", "MM") => "nonprismatic-N-MM",
        _ => null,
    };

    /// <summary>Adds a nonprismatic section of the given segments, after the file's other frame sections, from the seed
    /// of the file's units (NonprismaticSeed).</summary>
    public void AddNonprismaticSection(string name, IReadOnlyList<NonprismaticSegment> segments, string seed = "nonprismatic")
    {
        var properties = Model.Section(PropertiesSection);
        var sections = properties.Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        var list = properties.Field("NonprismaticSegments") ?? throw NoTemplate("the nonprismatic segment list");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        if (segments.Count == 0) throw Refused($"nonprismatic section {name} with no segment");
        long Place(string section)
        {
            var at = sections.FindIndex(s => s.Field("Name")?.Text == section);
            if (at < 0) throw new InvalidDataException($"The model has no frame section {section}.");
            if (sections[at].Field("Shape")?.Number is NonprismaticShape or AutoSelectShape) throw Refused($"a segment of {name} on {section}, which is not a prismatic section");
            return at + 1;
        }
        var places = segments.Select(g => (Start: Place(g.Start), End: Place(g.End))).ToList();
        foreach (var g in segments)
            if (!(g.Length > 0) || g.EI33 is < 1 or > 3 || g.EI22 is < 1 or > 3) throw Refused($"a segment of {name} of length {N(g.Length)}, EI33 {g.EI33}, EI22 {g.EI22}");
        var section = Fresh(SeedRecord("FrameSection@19", seed));
        if (!Is(section, "FrameSection", 19) || section.Field("Shape")!.Number != NonprismaticShape) throw NoTemplate("a saved nonprismatic section");
        SetText(section.Items![0], name);
        // Fields 6 and 7 of CompositeWallData are the file's default concrete and steel by their place in its material list
        // (EdbEdits.CompositeWall): every frame section of a file holds the same pair (V02: 6 in the run copy; E1: 1 in
        // 00-base), so the new one takes the file's, not the seed's file's.
        var pairs = sections.Select(s => s.Field("CompositeWall")?.Items).Where(d => d is { Count: 11 }).Select(d => (d![6].Number, d[7].Number)).Distinct().ToList();
        if (pairs.Count != 1 || section.Field("CompositeWall")?.Items is not { Count: 11 } cw) throw Refused($"nonprismatic section {name}: the file's frame sections do not hold one default concrete and steel to give it");
        (cw[6].Number, cw[7].Number) = pairs[0];
        sections.Add(section);
        var own = sections.Count;
        var items = list.Items ?? [];
        for (var i = 0; i < segments.Count; i++)
        {
            var g = segments[i];
            var segment = Fresh(SeedRecord("FrameVariableSection@1", "segment"));
            segment.Field("Section")!.Number = own;
            segment.Field("Start")!.Number = places[i].Start;
            segment.Field("End")!.Number = places[i].End;
            SetDouble(segment.Field("Length")!, g.Length);
            segment.Field("LengthType")!.Number = g.Absolute ? 2 : 1;
            segment.Field("EI33")!.Number = g.EI33;
            segment.Field("EI22")!.Number = g.EI22;
            items.Add(segment);
        }
        list.Items = items;
        list.Rows = 1;
        list.Columns = items.Count;
        Changed();
    }

    /// <summary>The file's nonprismatic segments name frame sections by place: a delete that moves places is not captured.</summary>
    bool HasNonprismaticSegments => Model.Section(PropertiesSection).Field("NonprismaticSegments")?.Items is { Count: > 0 };
}
