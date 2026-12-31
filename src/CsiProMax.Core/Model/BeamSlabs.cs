using System.Globalization;
using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// Edit > Edit Frames > Convert Beams to Slab Areas, as ETABS 23.2 saved it on Ahmed's PC (2026-12-31, saves B0 to B3):
/// each beam gets a floor as wide as the beam, from its I end to its J end, no longer at the ends. The floor's property is
/// a new slab (ShellThin) as thick as the beam is deep, in the beam's material, one for all beams of that depth. The
/// floor's local axes turn with the beam (ANG 90 on a beam along Y). The beam stays, with SECTION "NONE" and everything
/// else it had. Only rectangular concrete beams on a level are seen in those saves, so any other is left and named.
/// (That a beam gets a floor as wide as itself is also how Joey's Cobalt does it; asked for in its list, 2026-12-31.)
/// </summary>
public static class BeamSlabs
{
    public static (List<ModelOps.Obj> Made, List<string> Left) Convert(StructuralModel m, IReadOnlyList<ModelOps.Obj> objects)
    {
        var made = new List<ModelOps.Obj>();
        var left = new List<string>();
        foreach (var o in objects)
        {
            if (!o.Line || m.Line(o.Label) is not { Kind: LineKind.Beam } line) { left.Add($"{o} is not a beam"); continue; }
            var assign = m.LineAssigns.Find(a => a.Label == o.Label && a.Story == o.Story)!;
            var section = m.FrameSections.Find(s => s.Name == assign.Section);
            if (section is null || !Converts(m, section.Name)) { left.Add($"{o} has no rectangular concrete section"); continue; }
            if (assign.Seconds is { Count: > 0 }) { left.Add($"{o} is two frames on one line"); continue; }
            if (m.Curves?.Exists(c => c.Kind == "line" && c.Label == o.Label && c.Story == o.Story) == true) { left.Add($"{o} is curved"); continue; }
            var (i, j) = (m.Point(line.PointI)!, m.Point(line.PointJ)!);
            if (line.StoriesBelowI != 0 || Math.Abs(i.Below - j.Below) > ModelEdit.Tolerance) { left.Add($"{o} is not level"); continue; }
            double dx = j.X - i.X, dy = j.Y - i.Y, length = Math.Sqrt(dx * dx + dy * dy);
            if (length <= ModelEdit.Tolerance) { left.Add($"{o} has no length"); continue; }
            double half = section.Number("B")!.Value / 2, nx = dy / length * half, ny = -dx / length * half; // to the right of the beam
            var corners = new[] { (i.X + nx, i.Y + ny), (j.X + nx, j.Y + ny), (j.X - nx, j.Y - ny), (i.X - nx, i.Y - ny) }
                .Select(c => m.PointAt(Clean(c.Item1), Clean(c.Item2), i.Below).Name).ToList();
            var floor = m.AddFloorOn(corners, o.Story, Slab(m, section.Material, section.Number("D")!.Value));
            var angle = Math.Round(Math.Atan2(dy, dx) * 180 / Math.PI, 6);
            if (angle != 0) floor.Extra[0].InsertRange(0, ["ANG", E2kText.Number(angle)]);
            assign.Section = m.Target == ProgramOptions.Sap2000 ? "None" : "NONE"; // SAFE's file is read with ETABS's word
            made.Add(new ModelOps.Obj(false, floor.Label, o.Story));
        }
        return (made, left);
    }

    /// <summary>Whether beams of this section are converted: a rectangular concrete one with its depth and width.</summary>
    public static bool Converts(StructuralModel m, string section) => m.FrameSections.Find(s => s.Name == section) is { } x &&
        x.Shape.Equals("Concrete Rectangular", StringComparison.OrdinalIgnoreCase) && x.Number("D") is > 0 && x.Number("B") is > 0;

    static double Clean(double v) => Math.Round(v, 9) + 0.0;

    /// <summary>The plain slab of this material and thickness, made with the next free "Slab" name when there is none.</summary>
    static string Slab(StructuralModel m, string material, double thickness)
    {
        var same = m.ShellSections.Find(s => s.Get("SLABTYPE") == "Slab" && s.Get("MODELINGTYPE") == "ShellThin" && s.Material == material && s.Thickness == thickness &&
            s.Lines is [{ Count: 10 }]);
        if (same is not null) return same.Name;
        var n = 1;
        while (m.ShellSections.Exists(s => s.Name.Equals("Slab" + n.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase))) n++;
        return m.AddSlabSection("Slab" + n.ToString(CultureInfo.InvariantCulture), material, thickness).Name;
    }
}
