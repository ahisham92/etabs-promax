using System.Globalization;

namespace CsiProMax.Model;

/// <summary>What each box of Set Display Options writes beside an object, where the value stands in the program's tables and not in a word of
/// its .e2k line (Ahmed 2026-12-31: "Set Display Options: count ours and fill the gaps"). Only what the model says; nothing is worked out.</summary>
public static class ViewWords
{
    /// <summary>The box (the page's key, asgItems), and the tables it shows.</summary>
    static readonly (string Key, string Table)[] Boxes =
    [
        ("jMass", "Joint Assignments - Additional Mass"), ("jFloorMesh", "Joint Assignments - Floor Meshing Option"), ("jPZ", "Joint Panel Zone Assignments"), ("jPZ", "Joint Assignments - Panel Zone"),
        ("aMass", "Area Assignments - Additional Mass"), ("aMesh", "Area Assignments - Floor Auto Mesh Options"), ("aMesh", "Area Assignments - Wall Auto Mesh Options"), ("aEdge", "Area Assignments - Auto Edge Constraints"),
        ("aMat", "Area Assignments - Material Overwrites"), ("aHinge", "Area Assignments - Wall Hinges"), ("aHinge", "Area Assignments - Wall Hinge - Auto Fiber PM3"), ("aThick", "Area Assignments - Thickness Overwrites"),
        ("aIns", "Area Assignments - Insertion Point"), ("aRel", "Area Assignments - Edge Releases"), ("aRel", "Area Edge Release Assignments"), ("aRebar", "Area Assignments - Wall Rebar Ratio for Creep Analysis"),
        ("fMass", "Frame Assignments - Additional Mass"), ("fNP", "Frame Assignments - Advanced Nonprismatic Section Parameters"), ("fSplice", "Frame Assignments - Column Splice Overwrites"), ("fMesh", "Frame Assignments - Frame Auto Mesh Options"),
        ("fFloorMesh", "Frame Assignments - Frame Floor Meshing Option"), ("fMat", "Frame Assignments - Material Overwrites"), ("fConn", "Frame Assignments - Moment Frame Beam Connection Type"), ("fSta", "Frame Assignments - Output Stations"),
        ("fRebar", "Frame Assignments - Rebar Ratio For Creep Analysis"), ("fHingeOw", "Frame Assignments - Hinge - Overwrites"), ("fTC", "Frame Assignments - Tension and Compression Limits"), ("fIns", AssignTables.Insertion),
    ];

    /// <summary>The texts of one object by box, "Label value" with the table's own column names; null when it has none.</summary>
    public static Dictionary<string, string>? Of(Assign a)
    {
        Dictionary<string, string>? all = null;
        var tables = AssignTables.Shown(a);
        if (tables.Count == 0) return null;
        foreach (var (key, table) in Boxes)
        {
            if (tables.GetValueOrDefault(table) is not { Count: > 0 } rows) continue;
            var labels = AssignTables.Tables.TryGetValue(table, out var t) ? t.Fields.ToDictionary(f => f.Key, f => f.Label.TrimEnd('?')) : [];
            var text = string.Join("; ", rows.Select(r => Row(r, labels)).Where(s => s.Length > 0).Distinct());
            if (text.Length == 0) continue;
            all ??= new(StringComparer.Ordinal);
            all[key] = all.TryGetValue(key, out var had) ? had + "; " + text : text;
        }
        foreach (var (key, text) in Marks(tables)) (all ??= new(StringComparer.Ordinal))[key] = text;
        return all;
    }

    /// <summary>What ETABS 23.2 draws at a place of the object and not at its middle (its pictures views-last 1a to 1h, 2027-01-01), for the page to place:
    /// "~thick" = "point value" of each thickness overwrite, "~edges" = "edge released directions" of each released edge, "~splice" = the height of a column's splice. Parts by ";".</summary>
    static IEnumerable<(string Key, string Text)> Marks(IReadOnlyDictionary<string, List<Dictionary<string, string>>> tables)
    {
        static double N(Dictionary<string, string> r, string k) => double.TryParse(r.GetValueOrDefault(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        static string S(double v) => v.ToString("R", CultureInfo.InvariantCulture);
        string[] thick = tables.GetValueOrDefault("Area Assignments - Thickness Overwrites")?.Where(r => N(r, "PointNumber") > 0 && N(r, "Thickness") > 0).Select(r => S(N(r, "PointNumber")) + " " + S(N(r, "Thickness"))).ToArray() ?? [];
        if (thick.Length > 0) yield return ("~thick", string.Join(";", thick));
        var edges = tables.GetValueOrDefault(AssignTables.EdgeReleases)?.Select(r => (Edge: N(r, "EdgeNumber"), Free: string.Join(",", new[] { "InShear", "DirForce", "OutShear", "Bending", "Twisting" }.Where(k => r.GetValueOrDefault("R" + k)?.StartsWith("Y", StringComparison.OrdinalIgnoreCase) == true))))
            .Where(x => x.Edge > 0 && x.Free.Length > 0).Select(x => S(x.Edge) + " " + x.Free).ToArray() ?? [];
        if (edges.Length > 0) yield return ("~edges", string.Join(";", edges));
        if (tables.GetValueOrDefault("Frame Assignments - Column Splice Overwrites") is [var splice, ..] && N(splice, "SpliceHt") is > 0 and var height) yield return ("~splice", S(height));
    }

    static string Row(Dictionary<string, string> row, Dictionary<string, string> labels)
    {
        var said = row.Where(x => x.Key is not ("GUID" or "PointName" or "PointLabels") && x.Value is { Length: > 0 } v && v is not ("0" or "No" or "None")).ToList();
        return said.Count == 1 ? said[0].Value : string.Join(", ", said.Select(x => (labels.GetValueOrDefault(x.Key) ?? x.Key) + " " + x.Value));
    }

    /// <summary>The uniform load sets on each shell, by label and story.</summary>
    public static Dictionary<(string Label, string Story), string> LoadSetsOn(StructuralModel m)
    {
        var on = new Dictionary<(string, string), string>();
        foreach (var l in m.AreaLoads)
            if (LoadSets.SetOf(l) is { } set) on[(l.Object, l.Story)] = on.TryGetValue((l.Object, l.Story), out var had) && !had.Split(", ").Contains(set) ? had + ", " + set : set;
        return on;
    }

    /// <summary>The ribs of each ribbed and waffle slab section: the spacing along the slab's local 1 and 2 (0 where it has none that way).</summary>
    public static Dictionary<string, (double Along1, double Along2)> Ribs(StructuralModel m)
    {
        var all = new Dictionary<string, (double, double)>(StringComparer.Ordinal);
        foreach (var s in m.ShellSections)
            if (s.Number("SLABRIBSPACING1") is { } one && s.Number("SLABRIBSPACING2") is { } two) all[s.Name] = (one, two);
            else if (s.Number("SLABRIBSPACING") is { } spacing) all[s.Name] = s.Number("SLABRIBPARALLELTOAXIS") is 2 ? (0, spacing) : (spacing, 0);
        return all;
    }

    /// <summary>The soil profile and column footing of each point spring made of them: the layers (top elevation, colour) from the top down, and the footing's length, width and thickness (0 where none).</summary>
    public static Dictionary<string, (List<(double Top, string Colour)> Layers, double[] Footing)> Soil(StructuralModel m)
    {
        List<Dictionary<string, string>> Rows(string table) => m.DefinitionTables?.GetValueOrDefault(table) ?? [];
        double D(Dictionary<string, string> r, string k) => double.TryParse(r.GetValueOrDefault(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        var all = new Dictionary<string, (List<(double, string)>, double[])>(StringComparer.Ordinal);
        foreach (var r in Rows(StructureExtras.SpringTable("point")))
        {
            if (r.GetValueOrDefault("Name") is not { Length: > 0 } name || r.GetValueOrDefault("Stiffness Option") != SoilText.SoilOption) continue;
            var layers = Rows(DefineTables.SoilProfiles).Where(x => x.GetValueOrDefault("Name") == r.GetValueOrDefault(SoilText.SoilOption)).Select(x => (D(x, "Elevation of Top of Layer"), x.GetValueOrDefault("Layer Color") ?? "")).OrderByDescending(x => x.Item1).ToList();
            var f = Rows(DefineTables.ColumnFootings).Find(x => x.GetValueOrDefault("Name") == r.GetValueOrDefault(SoilText.Footing));
            all[name] = (layers, f is null ? [] : [D(f, "Length"), D(f, "Width"), D(f, "Thickness")]);
        }
        return all;
    }

    /// <summary>SAP2000's cables, tendons, solids and links: their section and local axis angle.</summary>
    public static IEnumerable<(string Kind, string Name, string Section, double Angle)> SapOthers(StructuralModel m)
    {
        List<Dictionary<string, string>> Rows(string table) => m.Kept?.GetValueOrDefault("sap2000|" + table) ?? m.Kept?.GetValueOrDefault("sap2000|" + table.ToUpperInvariant()) ?? [];
        foreach (var (kind, table, fields, axes) in new[] { ("cable", "Cable Section Assignments", new[] { "CableSect" }, ""), ("tendon", "Tendon Section Assignments", ["TendonSect"], "Tendon Local Axes Assignments 1 - Typical"),
            ("solid", "Solid Property Assignments", ["SolidProp"], "Solid Local Axes Assignments 1 - Typical"), ("link", "Link Property Assignments", ["LinkProp", "LinkFDProp"], "Link Local Axes Assignments 1 - Typical") })
        {
            var key = SapOtherObjects.Key(kind);
            string Named(Dictionary<string, string> r) => r.GetValueOrDefault(key) is { Length: > 0 } own ? own : r.GetValueOrDefault("Frame") ?? "";
            var turned = axes.Length == 0 ? [] : Rows(axes).GroupBy(Named).ToDictionary(g => g.Key, g => double.TryParse(g.First().GetValueOrDefault("Angle"), NumberStyles.Float, CultureInfo.InvariantCulture, out var a) ? a : 0);
            foreach (var r in Rows(table))
                if (Named(r) is { Length: > 0 } name) yield return (kind, name, string.Join(", ", fields.Select(f => r.GetValueOrDefault(f)).Where(v => v is { Length: > 0 } and not "None")), turned.GetValueOrDefault(name));
        }
    }
}
