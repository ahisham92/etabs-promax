using System.Diagnostics;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

namespace CsiProMax.Assistant;

/// <summary>
/// The field test's check of the Engine Run's version picker (Ahmed 2026-12-04: Run asks which version to run in when
/// more than one is installed; another version than the model's takes it as its text file, with a notice). On a PC with two or more versions of a program, each is
/// started as the Run form would pick it, on the scratch model's text file: the step records the program file that
/// really started, its version, whether the model's version differs (it then goes in as its text file) and the
/// program's import messages. The steps and their answers go into the test's zip with the rest.
/// </summary>
internal static class VersionPickerField
{
    public static void Run(FieldContext ctx, CsiProgram program, string modelFile)
    {
        IReadOnlyList<CsiInstall> installs;
        try { installs = CsiInstalls.Of(program); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { ctx.Fail($"versions of {program.Name} on this PC", ex.Message); return; }
        if (installs.Count < 2)
        {
            ctx.Skip($"the Run form's {program.Name} version picker", installs.Count == 1
                ? $"a second version of {program.Name} was not found on this PC (only {installs[0].Label} is installed), so Run has nothing to pick from"
                : $"no version of {program.Name} was found on this PC by folder under {CsiInstalls.Root}");
            return;
        }
        ctx.Step($"the Run form lists every installed version of {program.Name}", () =>
        {
            var listed = EngineRun.Installs()["installs"]?[program.Key]?.AsArray().Count ?? 0;
            FieldContext.Expect(listed == installs.Count, $"the Run form lists {listed} versions, the PC has {installs.Count}: {string.Join(", ", installs.Select(i => i.Label))}");
            return new { versions = installs.Select(i => new { i.Label, i.Folder, api_file = i.ApiFile }).ToList() };
        });
        var was = CsiInstalls.Chosen(program);
        try
        {
            foreach (var install in installs)
                ctx.Step($"{program.Name}: Run starts {install.Label} when it is picked", () =>
                {
                    var folder = Path.Combine(ctx.Folder, "versions", program.Key, install.Name);
                    Directory.CreateDirectory(folder);
                    var copy = Path.Combine(folder, Path.GetFileName(modelFile));
                    File.Copy(modelFile, copy, overwrite: true);
                    CsiInstalls.Choose(program, install);
                    var sub = new FieldContext(program, folder, new OfflineEtabs());
                    var window = ScratchProgram.Start(program, sub, copy)
                        ?? throw new FieldCheckException($"{install.Label} could not be started on the scratch model: " + string.Join(" ", sub.Steps.Where(s => !s.Ok && !s.Skipped).Select(s => s.Name + ": " + s.Detail)));
                    try
                    {
                        var started = window is ScratchProgram { ProcessId: > 0 } sp ? ExeOf(sp.ProcessId) : "";
                        FieldContext.Expect(string.Equals(Path.GetFullPath(started), Path.GetFullPath(install.Exe), StringComparison.OrdinalIgnoreCase),
                            $"{install.Label} was picked, but the program that started is {(started.Length > 0 ? started : "not known")}");
                        var version = FileVersionInfo.GetVersionInfo(install.Exe).FileVersion;
                        var messages = window is ScratchProgram had ? had.Answered() : [];
                        return new
                        {
                            picked = install.Label, started, file_version = version,
                            other_version_than_model = EngineRun.Differs(install, ReadVersion(modelFile)),
                            import_messages = messages,
                            own_file = OwnFile(ctx, program, window),
                        };
                    }
                    finally
                    {
                        try { window.Close(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
                        try { window.PutBackPlugIns(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
                        window.Dispose();
                    }
                });
        }
        finally { CsiInstalls.Choose(program, was); }
    }

    /// <summary>
    /// The scratch model saved by this version itself, with its text and tables exports, into program-files (the .FDB
    /// reader thread's ask, 2026-12-04: a save from each installed version gives that version's file layout). Not a
    /// check: what could not be saved is said. A version whose sample the scratch part already saved is left as it is.
    /// </summary>
    private static string OwnFile(FieldContext ctx, CsiProgram program, IScratchWindow window)
    {
        try
        {
            var version = window.Link.Info().Version;
            if (Directory.Exists(ProgramFileSamples.FolderFor(ctx.Folder, program, version))) return $"{program.Name} {version}: saved already by the scratch part";
            var gather = new ReferenceData.Gather(program, window.Link, Path.Combine(ctx.Folder, ReferenceData.FolderName, program.Name), window.ModelPath, (window as ScratchProgram)?.ProcessId ?? 0);
            return ProgramFileSamples.Gather(gather);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return $"not saved ({ex.GetType().Name}: {ex.Message})"; }
    }

    private static string ExeOf(int processId)
    {
        try { using var p = Process.GetProcessById(processId); return p.MainModule?.FileName ?? ""; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return ""; }
    }

    /// <summary>The PROGRAM ... VERSION the model's text file names ("23.2.0"), or null.</summary>
    private static string? ReadVersion(string modelFile)
    {
        try
        {
            foreach (var line in File.ReadLines(modelFile).Take(40))
                if (System.Text.RegularExpressions.Regex.Match(line, "VERSION\\s+\"([^\"]+)\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase) is { Success: true } m) return m.Groups[1].Value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return null;
    }
}
