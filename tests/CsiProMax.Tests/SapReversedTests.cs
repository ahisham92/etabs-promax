using System.Text.Json;
using CsiProMax;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>SAP2000's Assign > Frame > Reverse Connectivity beside ours (gap 13, 2027-01-01): a beam, a turned beam and a column, each with every kind of load in each
/// local axis, releases, end offsets and an angle (REV0), reversed by SAP2000 26.3 itself with "Keep Assigns in Same Global Orientation" (REV1) and "Local" (REV2).
/// Until 0.5.2 ours kept the sign of the loads in axes 1 and 3 and of the angle.</summary>
static class SapReversedTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>Each frame by its label: its section and assignments, where its two ends stand, and its loads.</summary>
    static List<string> Lines(StructuralModel m)
    {
        var bottom = m.Stories.Min(s => m.Elevation(m.StoryIndex(s.Name)));
        string End(string point, string story, int below) { var p = m.Point(point)!; return $"{p.X:0.###},{p.Y:0.###},{m.Elevation(m.StoryIndex(story) - below) - p.Below - bottom:0.###}"; }
        return [.. m.LineAssigns.SelectMany(a =>
        {
            var l = m.Line(a.Label)!;
            return m.LineLoads.Where(x => x.Object == a.Label && x.Story == a.Story).Select(x => $"{a.Label} load {string.Join(" ", x.Tokens)}")
                .Append($"{a.Label} {a.Section} {string.Join(" ", a.Extra.Select(e => string.Join(" ", e)))} {End(l.PointI, a.Story, l.BelowI)} > {End(l.PointJ, a.Story, l.BelowJ)}");
        }).Order(StringComparer.Ordinal)];
    }

    public static IEnumerable<(string, Action)> All()
    {
        foreach (var (tool, keep, theirs) in new[] { ("reverse_frames", "", "REV1"), ("assign_frame_data", "global", "REV1"), ("assign_frame_data", "local", "REV2") })
            yield return ($"sap reversed: {tool} {keep} on every frame, saved and opened again, is SAP2000's own {theirs}", () =>
            {
                var folder = Path.Combine(Path.GetTempPath(), "cpm-reversed-" + Guid.NewGuid().ToString("N")[..8]);
                try
                {
                    System.IO.Compression.ZipFile.ExtractToDirectory(Path.Combine(AppContext.BaseDirectory, "samples", "sap-reversed.zip"), folder);
                    StructuralModel Of(string name) => ProgramModelOpen.ReadItself(Path.Combine(folder, name + ".sdb"))!.Model;
                    var (before, wanted) = (Lines(Of("REV0")), Lines(Of(theirs)));
                    Check(!before.SequenceEqual(wanted) && wanted.Count > 30, "the sample proves nothing");
                    var link = new OfflineEtabs(Of("REV0"));
                    var objects = link.Model.LineAssigns.Select(a => $"{a.Label}@{a.Story}").ToArray();
                    if (keep.Length == 0) EditTools.All.First(t => t.Name == tool).Invoke(JsonSerializer.SerializeToElement(new { objects }), link);
                    else PropertyTools.All.First(t => t.Name == tool).Invoke(JsonSerializer.SerializeToElement(new { objects, reverse = keep }), link);
                    link.SaveIntoOpenedFile();
                    var ours = Lines(Of("REV0"));
                    Check(ours.SequenceEqual(wanted), $"ours: {string.Join(" | ", ours.Except(wanted).Take(4))} -- SAP2000's: {string.Join(" | ", wanted.Except(ours).Take(4))}");
                }
                finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
            });
    }
}
