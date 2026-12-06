using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A new nonprismatic frame section (every-button test 2026-12-06: define_frame_shape CPM-NP, two segments of CPM-W and
/// CPM-PIPE). The Engine keeps it as its table's rows (FrameTableShapes: StartSect, EndSect, LengthType, Length, EI33Var,
/// EI22Var); ETABS's own .e2k says it as FRAMESECTION ... SHAPE "Nonprismatic" and one NONPRISMATICSECTION line per
/// segment (V02 and V02b of the big test). The rows become those lines before the plan, as a trapezoid's do
/// (TrapezoidLines), so the section is written from them (EdbEdits.AddNonprismaticSection) and read back in the same words.
/// </summary>
public static partial class EdbSave
{
    const string NonprismaticShape = "Nonprismatic", NonprismaticHeading = "NONPRISMATIC SECTIONS";

    /// <summary>The Engine's rows of each new nonprismatic section as ETABS's .e2k lines. A section with a colour or notes
    /// keeps its rows (the .e2k has no word for them; refused by name), and so does one with a value not captured.</summary>
    static void NonprismaticLines(StructuralModel before, StructuralModel target)
    {
        foreach (var f in target.FrameSections.Where(f => f.Shape.Equals(NonprismaticShape, StringComparison.OrdinalIgnoreCase) && before.FrameSections.All(b => b.Name != f.Name)))
        {
            if (f.Tables?.GetValueOrDefault(NonprismaticShape) is not { Count: > 0 } rows || f.Tables.Count != 1) continue;
            if (rows.Any(r => r.GetValueOrDefault("Color") is { Length: > 0 } || r.GetValueOrDefault("Notes") is { Length: > 0 })) continue;
            var lines = new List<string>();
            foreach (var r in rows)
            {
                var length = r.GetValueOrDefault("LengthType")?.Trim().ToLowerInvariant() switch
                {
                    "absolute" => "FLENGTH",
                    "variable" or "proportional" or "relative" => "VLENGTH",
                    _ => null,
                };
                if (r.GetValueOrDefault("StartSect") is not { Length: > 0 } start || r.GetValueOrDefault("EndSect") is not { Length: > 0 } end || length is null
                    || !E2kText.TryNumber(r.GetValueOrDefault("Length"), out var l) || Variation(r.GetValueOrDefault("EI33Var")) is not { } v3 || Variation(r.GetValueOrDefault("EI22Var")) is not { } v2)
                { lines = null; break; }
                lines.Add($"  NONPRISMATICSECTION {E2kText.Quote(f.Name)}  STARTSEC {E2kText.Quote(start)}  ENDSEC {E2kText.Quote(end)}  {length}  {E2kText.Number(l)} VARI3 {E2kText.Quote(v3)}  VARI2 {E2kText.Quote(v2)}");
            }
            if (lines is null) continue;
            var mods = f.Lines.Where(l => l.Count > 0 && PropertyDefs.FrameModifiers.Contains(l[0])).ToList();
            f.Lines = [["SHAPE", E2kText.Quote(NonprismaticShape)], .. mods];
            f.Tables = null;
            // Where ETABS's .e2k has the heading: right after the frame sections (V02b).
            var raw = target.Passthrough.Find(s => s.Heading == NonprismaticHeading);
            if (raw is null) target.Passthrough.Add(raw = new RawSection { Heading = NonprismaticHeading, After = "FRAME SECTIONS" });
            raw.Lines.AddRange(lines);
        }

        static string? Variation(string? word) => word?.Trim().ToUpperInvariant() is "LINEAR" or "PARABOLIC" or "CUBIC" ? word.Trim().ToUpperInvariant() : null;
    }

    /// <summary>The segments of a nonprismatic section, from its NONPRISMATICSECTION lines in <paramref name="m"/>; null when
    /// a line says something not captured.</summary>
    static List<EdbEdits.NonprismaticSegment>? NonprismaticSegments(StructuralModel m, string name)
    {
        var list = new List<EdbEdits.NonprismaticSegment>();
        foreach (var line in m.Passthrough.Where(s => s.Heading == NonprismaticHeading).SelectMany(s => s.Lines))
        {
            var t = E2kText.Tokenize(line);
            if (t.Count < 2 || t[0] != "NONPRISMATICSECTION" || E2kText.Unquote(t[1]) != name) continue;
            int Variation(string? w) => E2kText.Unquote(w ?? "").ToUpperInvariant() switch { "LINEAR" => 1, "PARABOLIC" => 2, "CUBIC" => 3, _ => 0 };
            var absolute = E2kText.Value(t, "FLENGTH") is not null;
            var (v3, v2) = (Variation(E2kText.Value(t, "VARI3")), Variation(E2kText.Value(t, "VARI2")));
            if (t.Count != 12 || E2kText.Value(t, "STARTSEC") is not { } start || E2kText.Value(t, "ENDSEC") is not { } end
                || !E2kText.TryNumber(E2kText.Value(t, absolute ? "FLENGTH" : "VLENGTH"), out var length) || v3 == 0 || v2 == 0) return null;
            list.Add(new EdbEdits.NonprismaticSegment(E2kText.Unquote(start), E2kText.Unquote(end), absolute, length, v3, v2));
        }
        return list.Count > 0 ? list : null;
    }
}
