/// <summary>
/// SAP2000 26.3's Define forms as pictured on Ahmed's PC on 2026-12-17 (field/reference-forms/sap2000/Define/Area Sections,
/// Frame Sections, Grids, Joint Constraints): the Engine's forms carry the pictured words, read from viewer.html.
/// </summary>
static class SapDefineForms1217Tests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Viewer() => File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));

    /// <summary>The body of one function of viewer.html, up to the next line that starts a function.</summary>
    static string Body(string html, string head)
    {
        var at = html.IndexOf(head, StringComparison.Ordinal);
        if (at < 0) throw new Exception(head + " is not in viewer.html");
        var end = html.IndexOf("\nfunction ", at + head.Length, StringComparison.Ordinal);
        var end2 = html.IndexOf("\nasync function ", at + head.Length, StringComparison.Ordinal);
        if (end < 0 || (end2 >= 0 && end2 < end)) end = end2;
        return html[at..(end < 0 ? html.Length : end)];
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sap2000 define forms 12-17: Area Sections lists None first and only Add New Section is on with it", () =>
        {
            var b = Body(Viewer(), "async function hmSapAreaSections()");
            Check(b.Contains("<option value=\"\">None</option>${names.map(", StringComparison.Ordinal), "None is always the first section");
            Check(b.Contains("b.disabled = +b.dataset.a > 0 && !list.value", StringComparison.Ordinal), "Add Copy / Modify/Show / Delete greyed with None");
            foreach (var w in new[] { "Select Section Type To Add", "Add New Section...", "Add Copy of Section...", "Modify/Show Section...", "Delete Section" })
                Check(b.Contains(w, StringComparison.Ordinal), w);
        });
        yield return ("sap2000 define forms 12-17: Shell Section Layer Definition's Quick Start is SAP2000's Concrete Shell Section Quick Start Parameters", () =>
        {
            var html = Viewer();
            var layers = Body(html, "function hmSapLayers(");
            Check(layers.Contains("hmSapQuickStart(name, pd, dd, u,", StringComparison.Ordinal), "Quick Start opens SAP2000's own form");
            Check(layers.Contains("Thickness: String(fromMetres(u, 1))", StringComparison.Ordinal), "a new section's first layer is 1 m thick");
            var qs = Body(html, "function hmSapQuickStart(");
            foreach (var w in new[] { "Concrete Shell Section Quick Start Parameters", "Section Name", "Rebar Layers", "One Layer", "Two Layers", "Units",
                "Material Data And Concrete Thickness", "Concrete Material", "Rebar Material", "Concrete Thickness", "In-Plane Element Component Behavior", " Nonlinear",
                "Out-of-Plane Element Component Behavior", "Same as In-Plane", "Linear", "Rebar Size, Spacing and Clear Cover", "Size and Spacing is the Same For All Rebar",
                "Top Bars  -  Direction 1", "Top Bars  -  Direction 2", "Bottom Bars  -  Direction 1", "Bottom Bars  -  Direction 2", "Cover",
                "Shell Section Elevation View", "Show Elevation 1-3", "Show Elevation 2-3", "Shell Section Plan View", " Top", " Bot" })
                Check(qs.Contains(w, StringComparison.Ordinal), w);
            Check(qs.Contains("t: m(0.3)", StringComparison.Ordinal) && qs.Contains("sp: m(0.3), cov: m(0.03)", StringComparison.Ordinal), "the pictured defaults 0.3 / 0.3 / 0.03 m");
            Check(qs.Contains("quickLayerRows(o, shown(), dd, u)", StringComparison.Ordinal), "the same layers as ETABS's quick start");
            Check(Body(html, "function hmQuickLayers(").Contains("Quick Layer Definition Data", StringComparison.Ordinal), "ETABS keeps its own quick start");
        });
        yield return ("sap2000 define forms 12-17: Reinforcement Data words as pictured (column circular, beam)", () =>
        {
            var b = Body(Viewer(), "function hmSapReinforcement(");
            Check(b.Contains(">Number of Longitudinal Bars<", StringComparison.Ordinal) && !b.Contains("Number of Longit Bars<", StringComparison.Ordinal), "circular: Number of Longitudinal Bars");
            Check(b.Contains("<span>Top</span>${inp(\"rbTI\"", StringComparison.Ordinal) && b.Contains("<span>Bottom</span>${inp(\"rbBI\"", StringComparison.Ordinal), "ductile beam overrides: Top, Bottom");
            foreach (var w in new[] { "Number of Longit Bars Along 3-dir Face", "Number of Longit Bars Along 2-dir Face", "Concrete Cover to Longitudinal Rebar Center", "Reinforcement Overrides for Ductile Beams", "Reinforcement to be Checked", "Reinforcement to be Designed" })
                Check(b.Contains(w, StringComparison.Ordinal), w);
        });
        yield return ("sap2000 define forms 12-17: Define Grid System Data shows SAP2000's fixed sketch for a Cartesian system", () =>
        {
            var b = Body(Viewer(), "async function hmSapGridSystems()");
            Check(b.Contains("[[60, \"A\"], [120, \"B\"]]", StringComparison.Ordinal) && b.Contains("[[60, \"2\"], [118, \"1\"]]", StringComparison.Ordinal), "bubbles A, B, 2, 1");
            foreach (var w in new[] { "Coordinate/Grid Systems", "Convert to General Grid", "Define Grid System Data", "Quick Start...", "Display Grids as", "Hide All Grid Lines", "Glue to Grid Lines",
                "Bubble Size", "Reset to Default Color", "Reorder Ordinates", "Quick Grid Lines", "Coordinate System Name", "Number of Grid Lines", "Grid Spacing", "First Grid Line Location",
                "Along  Radius", "Along  Theta (deg)", "Along  Z" })
                Check(b.Contains(w, StringComparison.Ordinal), w);
        });
        yield return ("sap2000 define forms 12-17: Define Constraints types and Diaphragm Constraint as pictured", () =>
        {
            var b = Body(Viewer(), "function hmSapConstraints(");
            Check(b.Contains("[\"Body\", \"Diaphragm\", \"Plate\", \"Rod\", \"Beam\", \"Equal\", \"Local\", \"Weld\", \"Line\"]", StringComparison.Ordinal), "the nine types in SAP2000's order");
            foreach (var w in new[] { "Choose Constraint Type to Add", "Constraint Name", "Coordinate System", "Constraint Axis", "Semi-rigid Diaphragm Option", "Semi-rigid",
                "Assign a different diaphragm constraint to each different selected Z level" })
                Check(b.Contains(w, StringComparison.Ordinal), w);
        });
    }
}
