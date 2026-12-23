using System.Text.Json;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Tools;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// assign_frame_data hinge_lines (every-option rerun 2026-12-15 on 00-base and the run copy): the save wrote the hinge
/// and was refused on its read-back, as ETABS 23.2 keeps its defaults of an ASCE 41-17 concrete hinge on the line
/// (STRLIMRATIO 1.1, LENGTHOWTYPE "None", SAVEINDIVFIBER "No") and a HYSTYPE "Isotropic" line, which the Engine's lines
/// leave unsaid (N04, edits4 410 and 410b). The two are the same hinge; another value of a default is not.
/// </summary>
static class EdbHingeAssignTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static StructuralModel With(params string[] lines)
    {
        var link = new OfflineEtabs(Templates.ConcreteFrame("H", [6, 5], [4], 2, 3.2));
        var beam = link.Model.LineAssigns.First(a => link.Model.Line(a.Label)?.Kind == LineKind.Beam);
        var args = JsonSerializer.Serialize(new { objects = new[] { beam.Label + "@" + beam.Story }, hinge_lines = lines });
        HandModel.Tools["assign_frame_data"].Invoke(JsonDocument.Parse(args).RootElement, link);
        return link.Model;
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb save: an ASCE 41-17 concrete hinge as the Engine gives it and as ETABS writes it, with its defaults, are the same hinge", () =>
        {
            var engine = With("HINGEDISTRTYPE \"User Defined\"", "AUTOHINGETYPE \"ASCE41-17\"  TABLEITEM \"Concrete Beams\"  DOF \"M3\"  LOCATIONTYPE \"RelDist\"  RDISTANCE 0.05");
            var file = With("HINGEDISTRTYPE \"User Defined\"", "AUTOHINGETYPE \"ASCE41-17\"  TABLEITEM \"Concrete Beams\"  DOF \"M3\"  STRLIMRATIO 1.1 LOCATIONTYPE \"RelDist\"  RDISTANCE 0.05 LENGTHOWTYPE \"None\"  SAVEINDIVFIBER \"No\"", "HYSTYPE \"Isotropic\"");
            var said = EdbSave.Differences(file, engine).Where(d => d.Contains("HINGEASSIGN")).ToList();
            Check(said.Count == 0, "differences: " + string.Join("; ", said));
            var other = With("HINGEDISTRTYPE \"User Defined\"", "AUTOHINGETYPE \"ASCE41-17\"  TABLEITEM \"Concrete Beams\"  DOF \"M3\"  STRLIMRATIO 1.2 LOCATIONTYPE \"RelDist\"  RDISTANCE 0.05 LENGTHOWTYPE \"None\"  SAVEINDIVFIBER \"No\"", "HYSTYPE \"Takeda\"");
            var apart = EdbSave.Differences(other, engine).Where(d => d.Contains("HINGEASSIGN")).ToList();
            Check(apart.Exists(d => d.Contains("STRLIMRATIO 1.2")) && apart.Exists(d => d.Contains("Takeda")), "another strain limit or hysteresis is still a difference: " + string.Join("; ", apart));
        });
    }
}
