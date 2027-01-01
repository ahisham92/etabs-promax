using System.IO.Compression;
using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;

/// <summary>How stiff each member was in a run, which the deformed shape bends it with (EngineRun.BendingOf).</summary>
static class MemberBendingTests
{
    public static IEnumerable<(string, Action)> All()
    {
        yield return ("deformed shape: the run's own files give each member's bending stiffness", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-bend-" + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                ZipFile.ExtractToDirectory(Directory.GetFiles(Path.Combine(SourceText.Root(), "tests/CsiProMax.Tests/samples"), "solved-walls*.zip")[0], folder);
                using var run = RunResults.Open(Directory.GetFiles(folder, "*.EDB", SearchOption.AllDirectories)[0]);
                var all = EngineRun.BendingOf(run.Members, false, 1);
                if (all.Count == 0) throw new Exception("no member");
                foreach (var (_, f) in run.Members.Frames)
                {
                    if (!all.TryGetValue(f.Name, out var got)) continue;
                    var s = run.Members.Sections[f.Section];
                    var want = run.Members.Materials[s.Material].E * s.I33 * (f.Modifiers is { Length: > 5 } m ? m[5] : 1);
                    if (Math.Abs(got.Three / want - 1) > 1e-12) throw new Exception($"{f.Name}: {got.Three}, not {want}");
                }
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
    }
}
