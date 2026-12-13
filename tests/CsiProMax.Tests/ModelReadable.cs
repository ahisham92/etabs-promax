using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>
/// Whether the Engine reads a program file itself, asked once per file for the every-command and every-option tests.
/// On a real model the Engine cannot read, those tests used to hang (ETABS, after write_export_file), crash before their
/// first case (SAP2000: "not read by CSI ProMax itself" thrown while listing the cases) or spend half a minute a case
/// failing the same way (SAFE, about 14 hours for two models). Now each case fails at once, by name, with the reason
/// the file was not read (0.4.114 test report on 443 real models, gaps E9, S6 and F6, Ehab 2026-12-13).
/// </summary>
static class ModelReadable
{
    static readonly Dictionary<string, string?> Seen = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Null when the Engine reads the file itself; otherwise why not, in the reader's own words.</summary>
    public static string? Why(string path)
    {
        var full = Path.GetFullPath(path);
        lock (Seen)
        {
            if (Seen.TryGetValue(full, out var known)) return known;
            var why = Check(full);
            Seen[full] = why;
            return why;
        }
    }

    static string? Check(string path)
    {
        // A copy, as every case reads one: the file itself may be open in the program or read-only.
        var work = Path.Combine(Path.GetTempPath(), "cpm-readable-" + Guid.NewGuid().ToString("N")[..8] + Path.GetExtension(path));
        try
        {
            File.Copy(path, work);
            File.SetAttributes(work, FileAttributes.Normal);
            if (ProgramModelOpen.ReadItself(work) is not null) return null;
            // ReadItself says only that it did not read; the reader says why (the sections it could not read, or the version).
            try
            {
                var file = CsiProMax.ProgramFiles.ProgramFile.Read(work);
                CsiProMax.ProgramFiles.ProgramModel.Open(file);
                return $"{file.Program} {file.Version} {file.Version2}".Trim() + ": its sections are read, but not its model (a version before 20, or a record the model reader does not take)";
            }
            catch (Exception ex) { return Short(ex.Message); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return "the file could not be copied: " + ex.Message; }
        finally { try { File.Delete(work); } catch (IOException) { } }
    }

    static string Short(string text) => text.Length <= 600 ? text : text[..600] + " ...";

    /// <summary>The message each case fails with when its file is not read.</summary>
    public static string Failure(string path, string why) => $"{Path.GetFileName(path)} is not read by CSI ProMax itself: {why}";

    /// <summary>The Engine's commands that change a model of this program (Ask not Never), detailing aside, as the
    /// every-command tests run them.</summary>
    public static List<string> Commands(string program) =>
        HandModel.Tools.Values
            .Where(t => t.Ask != Ask.Never && ToolPrograms.Has(program, t.Name) && !DetailingTools.All.Any(d => d.Name == t.Name))
            .Select(t => t.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();

    /// <summary>For a file the Engine does not read: every command FAILED in the live report the command test would have
    /// written, then the test fails with the reason. True when it did so (the caller stops); false when the file is read.</summary>
    public static bool FailEveryCommand(string path, string program, string livePath)
    {
        if (Why(path) is not { } why) return false;
        var commands = Commands(program);
        Directory.CreateDirectory(Path.GetDirectoryName(livePath)!);
        File.WriteAllLines(livePath, commands.Select(c => $"{c}\tFAILED\t{Failure(path, why).Replace('\n', ' ')}"));
        throw new Exception($"{commands.Count} of {commands.Count} commands FAILED: " + Failure(path, why));
    }
}
