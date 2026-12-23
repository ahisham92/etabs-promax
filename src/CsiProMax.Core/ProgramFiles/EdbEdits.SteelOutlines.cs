using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The outline a steel section's record keeps (Polygons, its count in field 88), as ETABS 23.2 saved the I, angle and pipe
/// sections of SWEEP5 and SWEEP17. A new steel section is a copy of another section of the file; its outline was emptied "for
/// ETABS to draw again", but the count of the copied one stayed, so the record said one outline and held none. ETABS opens and
/// saves such a file, and NP01.EDB, whose steel I and angle were like that, closed it with "An abnormal condition has
/// occurred" at Define > Section Properties > Frame Sections (Ahmed's PC, 2026-12-23). No section ETABS saved has a count
/// that differs from its list. The outline is now drawn as ETABS draws it, and a file an earlier Engine saved (0.4.113 to
/// 0.4.119) is put right at its next save (<see cref="MendOutlines"/>).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The outlines of a steel I, angle or pipe from its own size fields, in ETABS's order of points: an I and an
    /// angle clockwise from the top left, a pipe as two half rings.
    /// Null for another shape, or for sizes that make none.</summary>
    public static (double X, double Y)[][]? SteelOutlines(List<Value> s, double lengthM)
    {
        double d = s[FsT3].Double, b = s[FsT2].Double, tf = s[14].Double, tw = s[15].Double, r = s[20].Double;
        switch (s[FsShape].Number)
        {
            case 1 when tf > 0 && tw > 0 && tf < d && tw < b:
                double bb = s[FsWidth].Double, tfb = s[18].Double;
                if (r > 0) return bb == b && tfb == tf ? [FilletOutline(d, b, tf, tw, r)] : null;
                if (!(bb > 0 && tfb > 0 && tf + tfb < d)) return null;
                var i = IOutline(d, b, tf, tw, bb, tfb);
                return [[.. i[10..], .. i[..10]]];
            case 2 or 6 when SdShapes.SteelProfile(s[FsShape].Number == 6, d, b, tf, tw) is { } profile:
                return [[.. profile.Outline.Select(p => (p.X + b / 2, p.Y + d / 2))]];
            case 4 when tf > 0 && tw > 0 && tf < d && tw < b:
                return [[.. AngleOutline(d, b, tf, tw), (0, tf)]];
            case 7 when tw > 0 && 2 * tw < d:
                // The ring in two halves: the upper one along the outer circle from the left and back along the hole, the lower one
                // along the hole from the left and back along the outer circle.
                double ro = d / 2, ri = ro - tw;
                (double, double)[] Half(double radius, int way)
                {
                    var n = PipeSides(radius * lengthM, lengthM);
                    return [.. Enumerable.Range(0, n / 2 + 1).Select(k => (ro - radius * Math.Cos(2 * Math.PI * k / n), ro + way * radius * Math.Sin(2 * Math.PI * k / n)))];
                }
                return [[.. Half(ro, 1), .. Enumerable.Reverse(Half(ri, 1))], [.. Half(ri, -1), .. Enumerable.Reverse(Half(ro, -1))]];
            default: return null;
        }
    }

    // Draws a steel section's outline. Without one in the file to take the record from, the section has none and says so (count
    // 0), as ETABS keeps its own SteelBm in a new model until it is opened.
    void DrawSteelOutline(Value section, double lengthM)
    {
        var s = section.Items!;
        var polygons = section.Field("Polygons") ?? throw NoTemplate("the outline of a frame section");
        var template = Model.Section(PropertiesSection).Field("FrameSections")!.Items!.Select(x => x.Field("Polygons")?.Items?.FirstOrDefault())
            .FirstOrDefault(x => x?.Field("Points")?.Items is { Count: > 0 } && x.Field("Curves")?.Items is { Count: > 0 });
        var outlines = template is null ? null : SteelOutlines(s, lengthM);
        polygons.Items = outlines is null ? null : [.. outlines.Select(at => OutlineRecord(template!, at, s[FsMaterial].Number))];
        s[FsPolygonCount].Number = outlines?.Length ?? 0;
    }

    static Value OutlineRecord(Value template, (double X, double Y)[] at, long material)
    {
        var polygon = template.Clone();
        Value point = template.Field("Points")!.Items![0], curve = template.Field("Curves")!.Items![0];
        polygon.Items![0].Number = material;
        polygon.Items[5].Number = at.Length;
        polygon.Items[9].Number = 0;
        polygon.Items[10].Number = 1;
        polygon.Field("Points")!.Items = [.. at.Select(p => { var v = point.Clone(); SetDoubles(v.Items!, (0, p.X), (1, p.Y)); return v; })];
        polygon.Field("Curves")!.Items = [.. at.Select((p, k) =>
        {
            var (v, q) = (curve.Clone(), at[(k + 1) % at.Length]);
            SetDoubles(v.Items![4].Items!, (0, p.X), (1, q.X));
            SetDoubles(v.Items[5].Items!, (0, p.Y), (1, q.Y));
            return v;
        })];
        return polygon;
    }

    /// <summary>Puts right the frame sections whose record counts outlines it does not hold, as an Engine from 0.4.113 to 0.4.119 saved
    /// its steel sections: ETABS closes when its Frame Sections form is opened on one. Answers their names.</summary>
    public IReadOnlyList<string> MendOutlines(double lengthM)
    {
        var mended = new List<string>();
        foreach (var section in Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? [])
        {
            if (!Is(section, "FrameSection", 19) || section.Field("Polygons") is not { } polygons || section.Items![FsPolygonCount].Number == (polygons.Items?.Count ?? 0)) continue;
            if (polygons.Items is { Count: > 0 }) section.Items[FsPolygonCount].Number = polygons.Items.Count;
            else DrawSteelOutline(section, lengthM);
            mended.Add(section.Field("Name")?.Text ?? "");
        }
        if (mended.Count > 0) Changed();
        return mended;
    }
}
