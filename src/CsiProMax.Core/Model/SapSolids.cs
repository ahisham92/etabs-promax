namespace CsiProMax.Model;

/// <summary>
/// SAP2000 26.3's File > New Model > Solid Models: Thick Arch, Variable Arch, Prism 1 and Block, each a grid of solid
/// objects with its boxes' starting values as the form shows them (pictured 2026-12-14), read from the models SAP2000 itself
/// made and saved (pc-captures/full-053/solid-models: P1, P12, BL, TA, TA2, VA, 2027-01-02). Lengths in m, angles in degrees.
/// </summary>
public static class SapSolids
{
    public const string Kind = "sap_solid_models";
    public static readonly string[] Types = ["Thick Arch", "Variable Arch", "Prism 1", "Block"];
    internal sealed record Made(List<(double X, double Y, double Z)> Joints, List<int[]> Solids, List<(int Joint, string Dofs)> Held, bool Arch, List<(string Id, double At)> GridX, List<(string Id, double At)> GridY, List<double> Levels);

    internal static Made Make(SapTemplates.Form f, string type)
    {
        int nx, ny, nz; Func<int, int, int, (double, double, double)> at;
        List<(string Id, double At)> gridX, gridY; var levels = new List<double> { 0 };
        var arch = type.EndsWith("Arch", StringComparison.Ordinal);
        if (!arch)
        {
            // Centred on the origin; the top face's low corner stands dX and dY in from the bottom's (P1, P12).
            var block = type == "Block";
            double bx = f.Len("bottom_x", block ? 40 : 20), by = f.Len("bottom_y", block ? 40 : 30), h = f.Len("height", block ? 50 : 20);
            double tx = block ? bx : f.Len("top_x", 15), ty = block ? by : f.Len("top_y", 15), dx = block ? 0 : f.N("offset_x", 3), dy = block ? 0 : f.N("offset_y", 3);
            (nx, ny, nz) = (f.Count("divisions_x", block ? 5 : 3), f.Count("divisions_y", block ? 8 : 5), f.Count("divisions_z", block ? 10 : 4));
            at = (i, j, k) =>
            {
                var s = (double)k / nz;
                double x0 = dx * s, x1 = bx + (dx + tx - bx) * s, y0 = dy * s, y1 = by + (dy + ty - by) * s;
                return (x0 + (x1 - x0) * i / nx - bx / 2, y0 + (y1 - y0) * j / ny - by / 2, h * s);
            };
            // A, B and 1, 2 are the bottom's edges, C, D and 3, 4 the top's (P1); a block has the first two only (BL).
            gridX = [("A", -bx / 2), ("B", bx / 2), ("C", dx - bx / 2), ("D", dx + tx - bx / 2)]; gridY = [("1", -by / 2), ("2", by / 2), ("3", dy - by / 2), ("4", dy + ty - by / 2)];
            levels.Add(h);
        }
        else
        {
            // About the origin, the outer face at R all the way up; the thickness narrows over H1 only (TA, TA2, VA).
            var thick = type == "Thick Arch";
            double r = f.Len("radius", thick ? 20 : 40), t1 = f.N("t1", 45), t2 = f.N("t2", 135);
            double h1 = f.Len(thick ? "height" : "h1", 20), h2 = thick ? 0 : f.Len("h2", 10), w1 = f.Len(thick ? "thickness" : "w1", thick ? 2 : 12), w2 = thick ? w1 : f.Len("w2", 4);
            if (!(t2 > t1) || t2 - t1 >= 360) throw new ArgumentException("The end angle must be above the start angle, by less than 360 degrees.");
            if (Math.Max(w1, w2) >= r) throw new ArgumentException("The thickness must be less than the outer radius.");
            int low = f.Count("divisions_z", 10), top = thick ? 0 : f.Count("divisions_top_z", 5);
            (nx, ny, nz) = (f.Count("divisions_radial", 3), f.Count("divisions_angular", 20), low + top);
            at = (i, j, k) =>
            {
                var z = k <= low ? h1 * k / low : h1 + h2 * (k - low) / top;
                var w = k <= low ? w1 + (w2 - w1) * k / low : w2;
                var a = (t1 + (t2 - t1) * j / ny) * Math.PI / 180;
                var q = r - w + w * i / nx;
                return (q * Math.Cos(a), q * Math.Sin(a), z);
            };
            // GLOBAL is a cylindrical system there: lines along R (A, B...) and T (1, 2..., angles in degrees).
            gridX = [.. (thick ? new[] { r - w1, r } : [r - w1, r - w2, r]).Distinct().OrderBy(v => v).Select((v, i) => (((char)('A' + i)).ToString(), v))];
            gridY = [.. Enumerable.Range(0, ny + 1).Select(j => ((j + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), Math.Round(t1 + (t2 - t1) * j / ny, 9)))];
            levels.Add(h1); if (!thick) levels.Add(h1 + h2);
        }
        // SAP2000's own order: a prism's solids up, then along Y, then X; an arch's round, then outwards, then up, each from
        // its far side back. Joints are numbered as the solids first use them.
        var (joints, held, names) = (new List<(double X, double Y, double Z)>(), new List<(int, string)>(), new Dictionary<(int, int, int), int>());
        int J(int i, int j, int k)
        {
            if (names.TryGetValue((i, j, k), out var n)) return n;
            joints.Add(at(i, j, k));
            // The bottom is fixed; an arch's two ends are held above it too, free to move up and down.
            if (k == 0) held.Add((joints.Count - 1, "UX UY UZ RX RY RZ")); else if (arch && (j == 0 || j == ny)) held.Add((joints.Count - 1, "UX UY RX RY RZ"));
            return names[(i, j, k)] = joints.Count - 1;
        }
        var solids = new List<int[]>();
        if (arch)
            for (var k = 0; k < nz; k++) for (var i = 0; i < nx; i++) for (var j = 0; j < ny; j++)
                solids.Add([.. Enumerable.Range(0, 8).Select(c => J(i + (c >> 1 & 1), j + 1 - (c & 1), k + (c >> 2)))]);
        else
            for (var i = 0; i < nx; i++) for (var j = 0; j < ny; j++) for (var k = 0; k < nz; k++)
                solids.Add([.. Enumerable.Range(0, 8).Select(c => J(i + (c & 1), j + (c >> 1 & 1), k + (c >> 2)))]);
        return new(joints, solids, held, arch, gridX, gridY, levels);
    }

    /// <summary>The solid property of the form's Solids list: the model's own by name, its first for Default.</summary>
    internal static string Property(StructuralModel m, SapTemplates.Form f)
    {
        var have = SapOtherObjects.Properties(f.Host ?? m, "solid");
        var pick = f.Sections.TryGetValue("solids", out var s) ? s.Trim() : "";
        if (pick.Length == 0 || pick.Equals("Default", StringComparison.OrdinalIgnoreCase)) 
        {
            if (have.Count > 0) return have[0];
            // A model with none gets the one SAP2000's own new model has (P1's .$2k: Solid1 of its concrete, InComp Yes).
            var material = (f.Host ?? m).Materials.Find(x => x.Name == "4000Psi") ?? (f.Host ?? m).Materials.Find(x => x.Type.Equals("Concrete", StringComparison.OrdinalIgnoreCase)) ?? (f.Host ?? m).Materials.FirstOrDefault()
                ?? throw new ArgumentException("The model has no material for a solid property: define one first (Define > Materials).");
            var row = new Dictionary<string, string> { ["SolidProp"] = "Solid1", ["Material"] = material.Name, ["MatAngleA"] = "0", ["MatAngleB"] = "0", ["MatAngleC"] = "0", ["InComp"] = "Yes", ["Color"] = "Blue" };
            foreach (var to in new[] { m, f.Host }.OfType<StructuralModel>().Distinct())
                (to.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))["Solid Property Definitions"] = [new(row)];
            return "Solid1";
        }
        return have.Contains(pick, StringComparer.Ordinal) ? pick : throw new ArgumentException($"The model has no solid property '{pick}'.");
    }
}
