using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>Joint Assignments - Floor Meshing Option (Include in Analysis Mesh) on a joint the same save draws: a floor put
/// back with its corners by the field steps' roll-back was refused on the run copy (every-command rerun 2026-12-15: "joint
/// 726 at LVL 02-TOC: floor meshing option (a joint the file has not got yet)", which failed define_rebar_size and
/// define_frame_rebar). The joint takes field 48 once the plan has drawn it, as a joint the file has. Needs ETABS 23.2's
/// 00-base (tonight's bases, or the samples' edits/00-base.EDB).</summary>
static class EdbNewJointMeshTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string? Base() => new[] { "/mnt/project-files/pc-captures/tonight/bases/00-base.EDB", "/tmp/models/etabs-small-00-base.EDB",
        Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } s ? Path.Combine(s, "edits", "00-base.EDB") : "" }.FirstOrDefault(File.Exists);

    public static IEnumerable<(string, Action)> All()
    {
        if (Base() is not { } source) yield break;
        yield return ("edb save: a new floor whose new corner joint is in the analysis mesh is written with it (00-base)", () =>
        {
            var lines = E2kWriter.Write(EdbSave.Open(source)).Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            void After(string starts, params string[] add)
            {
                var at = lines.FindLastIndex(l => l.TrimStart().StartsWith(starts, StringComparison.Ordinal));
                Check(at >= 0, "no " + starts + " line");
                lines.InsertRange(at + 1, add);
            }
            After("POINT ", "  POINT  \"10\"  20000  0", "  POINT  \"11\"  26000  0", "  POINT  \"12\"  26000  6000", "  POINT  \"13\"  20000  6000");
            After("AREA ", "  AREA  \"F2\"  FLOOR  4  \"10\"  \"11\"  \"12\"  \"13\"  0  0  0  0");
            After("POINTASSIGN ", "  POINTASSIGN  \"11\"  \"Story1\"  INCLUDEINANALYSISMESH  \"Yes\"");
            After("AREAASSIGN ", "  AREAASSIGN  \"F2\"  \"Story1\"  SECTION  \"SLAB200\"  OBJMESHTYPE  \"DEFAULT\"  ADDRESTRAINT  \"No\"  CARDINALPOINT  \"MIDDLE\"  TRANSFORMSTIFFNESSFOROFFSETS  \"No\"");
            var target = E2kReader.Read(string.Join("\r\n", lines));
            var output = Path.Combine(Path.GetTempPath(), "cpm-new-joint-mesh-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
            try
            {
                var r = EdbSave.Save(source, target, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                Check(r.Edits.Any(e => e.Contains("joint 11 at Story1: include in analysis mesh Yes", StringComparison.Ordinal)), "no mesh step: " + string.Join(" | ", r.Edits));
                var back = EdbSave.Open(output);
                Check(E2kWriter.Write(back).Contains("POINTASSIGN  \"11\"  \"Story1\"  INCLUDEINANALYSISMESH  \"Yes\"", StringComparison.Ordinal), "joint 11 at Story1 is not in the mesh in the file");
                var left = EdbSave.Differences(back, target).Where(d => !d.Contains("File saved as")).ToList();
                Check(left.Count == 0, "differs: " + string.Join(" | ", left.Take(6)));
            }
            finally { File.Delete(output); }
        });
    }
}
