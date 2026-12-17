using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Two rows of tonight's open list (2026-12-16):
/// - define_function etabs_points: a user function made through ETABS's own User Defined table (CPM-RSE) is written from
///   its FUNCTION lines (FunctionPlan, SetUserFunction), but the save named its table rows as not written: the Engine
///   keeps a spectrum's damping ratio on every row, as ETABS's table holds it, and the rows read from the text model
///   only on the first. A user function's row is said when the text model's function is a user one of that kind and
///   holds the row's point and damping ratio, and the Engine has one row per point.
/// - define_frame_shape sd_lines and frame_section_to_sd copy: a new section designer section the writer does not take
///   was named three or more times (its SD Section rows, its SD Source rows, the section, each SDSECTION line) with no
///   why. It is now named once, with what ETABS 23.2's saves showed and what they did not.
/// </summary>
public static partial class EdbSave
{
    static readonly Dictionary<string, (string Type, string SubKey)> UserFunctionTables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Functions - Response Spectrum - User Defined"] = ("SPECTRUM", "SPECTYPE"),
        ["Functions - Time History - User Defined"] = ("HISTORY", "HISTTYPE"),
        ["Functions - Power Spectral Density - User Defined"] = ("POWERSPECDENSITY", "PSDTYPE"),
        ["Functions - Steady State - User Defined"] = ("STEADYSTATE", "SSTYPE"),
    };

    /// <summary>Whether a User Defined function table's row of the Engine is written with its function's FUNCTION lines
    /// (FunctionPlan): the text model's function of that name is a user one of the table's kind, with as many points as
    /// the Engine has rows, the row's point among them and the row's damping ratio (a spectrum's, on every row) its own.</summary>
    static bool UserFunctionRowSaid(string table, Dictionary<string, string> row, StructuralModel target)
    {
        if (!UserFunctionTables.TryGetValue(table, out var kind)) return false;
        var name = row.GetValueOrDefault("Name") ?? "";
        if (!FunctionsOf(target).TryGetValue(name, out var f)) return false;
        if (f.Words.GetValueOrDefault("FUNCTYPE") != kind.Type || f.Words.GetValueOrDefault(kind.SubKey) != "USER") return false;
        if (EtabsFunctions.Rows(target, table, name).Count != f.Points.Count) return false;
        var (xKey, yKey) = EtabsFunctions.PointFields(table);
        if (!E2kText.TryNumber(row.GetValueOrDefault(xKey), out var x) || !E2kText.TryNumber(row.GetValueOrDefault(yKey), out var y)) return false;
        if (!f.Points.Any(p => Same(p.X, x) && Same(p.Y, y))) return false;
        if (row.GetValueOrDefault("DampRatio") is { Length: > 0 } dr)
            return E2kText.TryNumber(dr, out var d) && E2kText.TryNumber(f.Words.GetValueOrDefault("DAMPRATIO"), out var fd) && Same(d, fd);
        return true;

        static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b));
    }

    /// <summary>
    /// A new section designer section the plan did not write is named once, with why, in place of the refusals of its
    /// rows and lines (tonight's open list: "a change to the SD Section rows of frame section FSec1 / CPM-SD1").
    /// </summary>
    public static void SdRefusalsByName(StructuralModel before, StructuralModel target, List<string> refused)
    {
        const string tail = " is not written into the .EDB by the Engine yet";
        foreach (var f in target.FrameSections.Where(f => f.Shape == "SD Section" && before.FrameSections.All(w => w.Name != f.Name)))
        {
            var generic = $"frame section {f.Name} (SD Section){tail}";
            if (!refused.Contains(generic)) continue;
            var why = SdWhy(before, target, f);
            var quoted = "SDSECTION " + E2kText.Quote(f.Name) + " ";
            bool Its(string r) => r == generic
                || r == $"a change to the SD Section rows of frame section {f.Name}{tail}"
                || r == $"a change to the SD Source rows of frame section {f.Name}{tail}"
                || r.StartsWith("the Engine's line " + quoted, StringComparison.Ordinal);
            var at = refused.FindIndex(Its);
            refused.RemoveAll(Its);
            refused.Insert(Math.Min(at, refused.Count), $"frame section {f.Name} (SD Section): {why}; it is not written into the .EDB by the Engine yet");
        }
    }

    static string SdWhy(StructuralModel before, StructuralModel target, FrameSection f)
    {
        // Copy or Convert to SD Section of a section the writer does not take (FrameTableShapes.ToSd keeps its line).
        if (FrameTableShapes.SdSource(f) is { } line)
        {
            var source = before.FrameSections.FirstOrDefault(s => s.Lines.Any(l => l.SequenceEqual(line)))
                ?? before.FrameSections.FirstOrDefault(s => s.Lines.FirstOrDefault(l => l.Contains("SHAPE")) is { } sl && sl.SequenceEqual(line));
            var shape = E2kText.Value(line, "SHAPE") is { } sh ? E2kText.Unquote(sh) : "?";
            var what = source is null ? $"a {shape} section" : $"{source.Name} ({shape})";
            if (source is not null && shape == "Concrete Rectangular" && DefineTables.Rebar(before, source.Name) is { } bars && bars.GetValueOrDefault("TYPE") == "Column")
                // SWEEP (2026-12-14) copied eleven columns to be checked with one click; EdbEdits.CopyConcreteColumnToSdSection
                // writes them to the last digit. A column to be designed has no such save: SD2's copy went through the form and
                // holds the worked-out properties and fibre hinge, whose squash load is not ETABS's own in every save (SdRectBars).
                return bars.GetValueOrDefault("DESIGNCHECK") == "CHECK"
                    ? $"Copy to SD Section of {what} with its column bars to be checked: the record is known (SWEEP of tonight's captures, "
                        + "EdbEdits.CopyConcreteColumnToSdSection), but the Engine's model does not hold the copy's SDSECTION lines (the RECT REBAR shape) yet"
                    // W10 of FINALSAVES2 (2026-12-17, one click on BM300x500 of 00-base) shows the one-click copy of a column to be
                    // designed works the properties out from the section designer's mesh (As2 125000.618 for 300 x 500, where the
                    // check copy keeps the source's), with an 8-point fibre hinge (fields 11 = 1, 12 = 8, 13 = eight strains, 18 = 8).
                    : $"Copy to SD Section of {what} with its column bars to be designed: ETABS 23.2 works the copy's properties out from its section "
                        + "designer mesh (W10 of FINALSAVES2: shear areas 125000.618 of a 300 x 500 rectangle) and its fibre hinge, which are not known to the "
                        + "last digit (SdRectBars); its one-click copy is written only of columns to be checked (SWEEP)";
            return $"Copy to SD Section of {what}: the saves show the copy of a steel angle, I with equal flanges or pipe (V03, V03b) and of a concrete "
                + "rectangle with beam rebar (E1, E2, SWEEP) only";
        }
        // Made from its SDSECTION lines (define_frame_shape sd_lines): the section designer works out the properties and the
        // fibre hinge of a new section itself, so only a copy of one the program made is written (AddSdSectionLike).
        var lines = SectionDesigner.Lines(target, f.Name);
        var header = lines.FirstOrDefault(l => l.Count > 0 && l[0] == "TYPE") ?? [];
        string W(string key) => E2kText.Value(header, key) is { } v ? E2kText.Unquote(v) : "";
        var shapes = lines.Where(l => l.Count > 1 && l[0] == "SHAPE" && E2kText.Value(l, "SHAPETYPE") is not null)
            .Select(l => E2kText.Unquote(E2kText.Value(l, "SHAPETYPE")!)).ToList();
        var check = W("DESIGNCHECK") is { Length: > 0 } dc ? $", reinforcement to be {(dc == "CHECK" ? "checked" : dc == "DESIGN" ? "designed" : dc.ToLowerInvariant())}" : "";
        return $"a new section designer section from its SDSECTION lines ({W("DESIGNTYPE").ToLowerInvariant()}{check}; {shapes.Count} shape(s): {string.Join(", ", shapes)}): "
            + "ETABS works out a section designer section's properties from its mesh (W11 of FINALSAVES2: shear areas 300001.484 of a 600 x 600 rectangle) "
            + "and its fibre hinge itself, and its saves show such a section only as Copy or Convert to SD Section "
            + "(a steel angle, I or pipe, V03; a concrete beam rectangle, one shape to be designed, E1, E2, SWEEP; a column rectangle with its bars, two shapes to be checked, SD2, SWEEP)";
    }
}
