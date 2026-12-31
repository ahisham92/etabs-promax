using System.Text.Json.Nodes;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;

/// <summary>Convert Beams to Slab Areas, line for line as ETABS 23.2 saved it on Ahmed's PC (2026-12-31, saves B0 to B3).</summary>
static class BeamSlabTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static StructuralModel Frame(string target)
    {
        var m = ModelEdit.New("Beams"); m.Target = target;
        m.Stories.Add(new Story { Name = "Story1", Elevation = 3 });
        m.AddSlabSection("Slab1", "C30", 0.2);
        m.AddRectangularSection("B30x60", "C30", 0.6, 0.3, beam: true); m.AddRectangularSection("B50x60", "C30", 0.6, 0.5, beam: true);
        m.AddBeam(0, 0, 6, 0, "Story1", "B30x60"); m.AddBeam(6, 0, 6, 5, "Story1", "B50x60"); m.AddColumn(0, 0, "Story1", "B30x60");
        return m;
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("Convert Beams to Slab Areas writes what ETABS 23.2 saved: the floors, their property, the beams with no section", () =>
        {
            var m = Frame("etabs");
            var kept = m.LineAssigns[0].Extra.SelectMany(x => x).ToList();
            var (made, left) = BeamSlabs.Convert(m, [new(true, m.LineAssigns[0].Label, "Story1"), new(true, m.LineAssigns[1].Label, "Story1"), new(true, m.LineAssigns[2].Label, "Story1")]);
            Check(made.Count == 2 && left.Count == 1 && left[0].Contains("is not a beam"), string.Join(";", left));
            Check(m.LineAssigns[0].Section == "NONE" && m.LineAssigns[0].Extra.SelectMany(x => x).SequenceEqual(kept) && m.LineAssigns[2].Section == "B30x60", "the beam's own line");
            var text = E2kWriter.Write(m);
            foreach (var line in new[] { "SHELLPROP  \"Slab2\"  PROPTYPE  \"Slab\"  MATERIAL \"C30\"  MODELINGTYPE \"ShellThin\"  SLABTYPE \"Slab\"  SLABTHICKNESS 0.6",
                         "AREAASSIGN  \"F1\"  \"Story1\"  SECTION \"Slab2\"  OBJMESHTYPE \"DEFAULT\"  ADDRESTRAINT \"No\"  CARDINALPOINT \"TOP\"  TRANSFORMSTIFFNESSFOROFFSETS \"No\"",
                         "AREAASSIGN  \"F2\"  \"Story1\"  SECTION \"Slab2\"  ANG 90 OBJMESHTYPE \"DEFAULT\"" })
                Check(Flat(text).Contains(Flat(line), StringComparison.Ordinal), line + "\nnot in\n" + string.Join("\n", text.Split('\n').Where(l => l.Contains("Slab2"))));
            double[][] At(string f) => [.. m.Areas.Single(a => a.Label == f).PointNames.Select(p => m.Point(p)!).Select(p => new[] { p.X, p.Y })];
            Check(string.Join(" ", At("F1").Select(p => $"{p[0]:0.###},{p[1]:0.###}")) == "0,-0.15 6,-0.15 6,0.15 0,0.15", "F1's corners");
            Check(string.Join(" ", At("F2").Select(p => $"{p[0]:0.###},{p[1]:0.###}")) == "6.25,0 6.25,5 5.75,5 5.75,0", "F2's corners");
        });
        yield return ("Convert Beams to Slab Areas works on SAP2000 and SAFE models, and refuses with the reason when no beam converts", () =>
        {
            foreach (var target in new[] { "sap2000", "safe" })
            {
                var m = Frame(target);
                Check(BeamSlabs.Convert(m, [new(true, m.LineAssigns[0].Label, "Story1")]).Made.Count == 1 && m.LineAssigns[0].Section == "None", target);
                Check(BeamSlabs.Convert(m, [new(true, m.LineAssigns[0].Label, "Story1")]).Left.Single().Contains("no rectangular concrete section"), target + " twice");
            }
            Check(EditTools.All.Any(t => t.Name == "beams_to_slabs" && t.Ask == Ask.Changes), "the tool");
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            Check(page.Contains("[\"Convert Beams to Slab Areas\", \"m:ete:beamsToSlab\", \"\", !beams.length]") && !page.Contains("works on beams that close an outline"), "ETABS's menu entry");
        });
    }

    static string Flat(string s) => string.Join(" ", s.Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
