using System.Globalization;
using System.Text;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant;

/// <summary>
/// The program's own model file (.edb, .sdb, .fdb) of the field test's scratch model, saved by the program itself, with
/// the program's own text export and tables export of the same model beside it (Ahmed, 2026-12-04: prove CSI ProMax's
/// own .EDB/.SDB/.FDB reader and writer against every program version a colleague has installed). The reader's record
/// layouts are learnt only from files the programs save themselves, so each colleague's run brings one sample per
/// installed program version, in "program-files\&lt;program&gt;-&lt;version&gt;" of the test's folder, which the zip
/// to send takes first.
///
/// It is a reference data item (<see cref="ReferenceData.Items"/>), not a step: nothing here passes or fails, a file
/// our reader refuses is a needed thing to learn from. Only the test's own scratch model is ever saved, and only under
/// its own name in the test's own folder (the same save <c>OwnTextCopy</c> makes); the window keeps that file open, so
/// the items after this one still find it. The copies are made from that file. Never the engineer's window or model.
/// </summary>
public static class ProgramFileSamples
{
    /// <summary>The folder in the test's work folder, and so in the zip under files/.</summary>
    public const string FolderName = "program-files";

    /// <summary>The list of every sample of this run, one line per program version, in <see cref="FolderName"/>.</summary>
    public const string ListName = "versions.md";

    /// <summary>The program's file types for File.ExportFile, by name and value; a test gives its own.</summary>
    internal static Func<CsiProgram, List<(string Name, int Value)>> FileTypes { get; set; } = SafeRoundTrip.FileTypes;

    /// <summary>"&lt;work&gt;\program-files\SAP2000-26.0.0": the program's name and its version as it reports it, made safe for a folder name.</summary>
    public static string FolderFor(string workFolder, CsiProgram program, string version) =>
        Path.Combine(workFolder, FolderName, program.Name + "-" + CleanVersion(version));

    /// <summary>The version as the program reports it, with anything a folder name cannot hold made "_"; "unknown version" when empty.</summary>
    internal static string CleanVersion(string? version)
    {
        var bad = Path.GetInvalidFileNameChars().Concat(['\\', '/', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var clean = new string((version ?? "").Trim().Select(c => bad.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim(' ', '.');
        return clean.Length == 0 ? "unknown version" : clean;
    }

    /// <summary>The item: saves, copies, exports, reads the header, and says it all in one line.</summary>
    public static string Gather(ReferenceData.Gather g)
    {
        var model = g.ModelPath;
        // The same guard as the text copy: only the test's own scratch file is ever saved.
        if (model.Length == 0 || !Path.GetFileName(model).Contains("cpm-field-test", StringComparison.OrdinalIgnoreCase))
            return "not saved: the scratch model's own file is not known, and no other file is ever saved";
        var kind = RealModelField.ModelKind(g.Program);
        if (!Path.GetExtension(model).Equals(kind, StringComparison.OrdinalIgnoreCase))
            return $"not saved: the scratch model is {Path.GetExtension(model)}, not {g.Program.Name}'s own {kind}";
        var version = g.Link.Info().Version;
        var folder = FolderFor(g.WorkFolder, g.Program, version);
        Directory.CreateDirectory(folder);
        var said = new List<string>();

        // 1. The program saves the scratch model in its own format, through its API, under the scratch model's own name.
        var answer = Convert.ToInt32(g.Link.Raw("save the scratch model", m => m.File.Save(model)), CultureInfo.InvariantCulture);
        if (!File.Exists(model)) return $"not saved: {g.Program.Name} answered {answer} and no {kind} file is there";
        var stem = Path.GetFileNameWithoutExtension(model);
        var sample = Path.Combine(folder, Path.GetFileName(model));
        if (Copied(model, sample)) said.Add($"{Path.GetFileName(sample)} ({new FileInfo(sample).Length / 1024} KB, the save answered {answer})");
        else
        {
            // The program held its file shut: it saves straight into the samples folder instead, and then under the
            // scratch model's own name again, so the window holds the scratch file as before.
            var into = Convert.ToInt32(g.Link.Raw("save the scratch model into the samples folder", m => m.File.Save(sample)), CultureInfo.InvariantCulture);
            var back = Convert.ToInt32(g.Link.Raw("save the scratch model under its own name again", m => m.File.Save(model)), CultureInfo.InvariantCulture);
            if (!File.Exists(sample)) return $"not saved: {g.Program.Name} held {Path.GetFileName(model)} and its save into the samples folder answered {into} with no file";
            said.Add($"{Path.GetFileName(sample)} ({new FileInfo(sample).Length / 1024} KB, saved there by {g.Program.Name}, which held its own file: answered {into}, then {back} under the scratch name)");
        }

        // 2. The program's own text copy beside it (ETABS .$et, SAP2000 .$2k, SAFE .$fk), and its text export.
        var from = Path.GetDirectoryName(model) ?? "";
        foreach (var twin in RealModelField.TextKinds(g.Program).Select(k => Path.Combine(from, stem + k)).Where(File.Exists))
        {
            var to = Path.Combine(folder, Path.GetFileName(twin));
            if (!File.Exists(to) && Copied(twin, to)) said.Add(Path.GetFileName(twin) + " (the copy the program writes beside its file)");
        }
        var types = Types(g.Program);
        said.Add(Export(g, types.Where(t => SafeRoundTrip.Texty(t.Name)).ToList(), Path.Combine(folder, stem + RealModelField.TextKinds(g.Program)[0]), "text export"));
        // 3. Every table in one text file, the program's own tables export. Never Access or Excel: ETABS 23 opened
        // Microsoft Access on Ahmed's PC after an Access export (0.4.68 full test, 2026-11-27).
        said.Add(Export(g, TablesTypes(g.Program), Path.Combine(folder, stem + " tables.txt"), "tables export"));

        // 4. What our own reader makes of it: the header texts, and whether it writes back the same model data.
        var header = Header(sample);
        // 5. The place for files our writer converts into this version (not yet).
        var converted = ConvertedFilesOpened(g, folder);

        var line = $"{g.Program.Name} {version}: {header}; {string.Join(", ", said)}; {converted}";
        File.WriteAllText(Path.Combine(folder, "about.md"),
            $"# {g.Program.Name} {version}\n\nThe field test's scratch model, saved by {g.Program.Name} {version} itself, for CSI ProMax's own {kind} reader and writer. Not a test result.\n\n"
            + $"- version as {g.Program.Name} reports it: {version}\n- file header: {header}\n" + string.Join("", said.Select(s => "- " + s + "\n")) + $"- {converted}\n",
            new UTF8Encoding(false));
        File.AppendAllText(Path.Combine(g.WorkFolder, FolderName, ListName), "- " + line + "\n", new UTF8Encoding(false));
        return $"{FolderName}\\{Path.GetFileName(folder)}: {line}";
    }

    /// <summary>The header texts of a program's file as CSI ProMax's reader reads them (Program / Version / Version2), and
    /// whether the file written back by the writer reads again to the same model data. A file the reader refuses is said, not thrown.</summary>
    internal static string Header(string file)
    {
        try
        {
            var read = ProgramFile.Read(file);
            var again = ProgramFile.Read(read.Write());
            var same = again.Data.AsSpan().SequenceEqual(read.Data) && again.Program == read.Program && again.Version == read.Version && again.Version2 == read.Version2;
            return $"header \"{read.Program}\" / \"{read.Version}\" / \"{read.Version2}\", {read.Data.Length / 1024} KB of model data, "
                   + (read.Sections is { } s ? $"{s.Length - 1} sections" : "no section table") + (read.Picture is null ? ", no picture" : ", a picture")
                   + $", written back by CSI ProMax: {(same ? "the same model data" : "DIFFERENT model data")}";
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return $"CSI ProMax's reader refused it ({ex.GetType().Name}: {Short(ex.Message)})";
        }
    }

    /// <summary>
    /// The named place for the second half of the proof (Ahmed, 2026-12-04), not built yet: files CSI ProMax's own writer
    /// has converted into this program version (from another version's sample) will be opened here in the scratch
    /// window, and the program's tables of each captured beside the tables of <c>Reference data\&lt;program&gt;\tables</c>,
    /// so the two can be compared. There is no converter yet, so nothing is opened and the line says so. When there is one:
    /// write the converted files into "converted" under <paramref name="folder"/>, open each with File.OpenFile while
    /// ScratchDialogs answers the program's own notices (as ImportsCarriedModel does), read every table with data, then
    /// open the scratch model again for the items after this one.
    /// </summary>
    internal static string ConvertedFilesOpened(ReferenceData.Gather g, string folder) =>
        $"files converted into {g.Program.Name} {CleanVersion(g.Link.Info().Version)} by CSI ProMax's writer: none opened yet (no converter yet)";

    /// <summary>A copy read with sharing, as the program may still have its file open; false when it could not be read.</summary>
    private static bool Copied(string from, string to)
    {
        try
        {
            using (var input = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var output = new FileStream(to, FileMode.Create, FileAccess.Write))
                input.CopyTo(output);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { if (File.Exists(to)) File.Delete(to); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }

    /// <summary>The program's tables export in one text file (DBTablesText): never Access or Excel.</summary>
    internal static List<(string Name, int Value)> TablesTypes(CsiProgram program) =>
        Types(program).Where(t => t.Name.Equals("DBTablesText", StringComparison.OrdinalIgnoreCase)).ToList();

    private static List<(string Name, int Value)> Types(CsiProgram program)
    {
        try { return FileTypes(program); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
    }

    /// <summary>The open model exported into <paramref name="file"/> by the first of <paramref name="types"/> the program takes.</summary>
    internal static string Export(ReferenceData.Gather g, List<(string Name, int Value)> types, string file, string what)
    {
        if (types.Count == 0) return $"{what}: not made ({g.Program.Name}'s API file types cannot be listed here, or none is of this kind)";
        var tried = new List<string>();
        foreach (var (name, value) in types)
        {
            try
            {
                if (File.Exists(file)) File.Delete(file);
                var answer = Convert.ToInt32(g.Link.Raw("export the model: " + what, m => m.File.ExportFile(file, value)), CultureInfo.InvariantCulture);
                if (answer == 0 && File.Exists(file) && new FileInfo(file).Length > 0) return $"{Path.GetFileName(file)} ({what}, {name}, {new FileInfo(file).Length / 1024} KB)";
                tried.Add($"{name} answered {answer}{(File.Exists(file) ? "" : ", no file")}");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { tried.Add($"{name}: {ex.GetType().Name}: {Short(ex.Message)}"); }
        }
        return $"{what}: not made ({string.Join("; ", tried)})";
    }

    private static string Short(string text) => text.Length <= 200 ? text : text[..200] + "...";
}
