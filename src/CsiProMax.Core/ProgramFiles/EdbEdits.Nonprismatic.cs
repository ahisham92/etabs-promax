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
/// Nothing else in the file changed between V01 and V02 or V02b. ETABS gives the section a concrete record of its own the
/// next time it saves the model (CPM-NP in V02b); a fresh one has none, so the writer writes none.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>One segment: start and end sections by name, an absolute or variable (relative) length, and the EI33
    /// and EI22 variations (1 linear, 2 parabolic, 3 cubic).</summary>
    public sealed record NonprismaticSegment(string Start, string End, bool Absolute, double Length, int EI33, int EI22);

    const int NonprismaticShape = 14, AutoSelectShape = 12;

    /// <summary>Adds a nonprismatic section of the given segments, after the file's other frame sections.</summary>
    public void AddNonprismaticSection(string name, IReadOnlyList<NonprismaticSegment> segments)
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
        var section = Fresh(SeedRecord("FrameSection@19", "nonprismatic"));
        if (!Is(section, "FrameSection", 19) || section.Field("Shape")!.Number != NonprismaticShape) throw NoTemplate("a saved nonprismatic section");
        SetText(section.Items![0], name);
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
