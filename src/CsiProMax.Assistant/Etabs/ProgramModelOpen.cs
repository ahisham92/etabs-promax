using CsiProMax.Model;

namespace CsiProMax.Assistant.Etabs;

/// <summary>
/// Opens a program's own model file (ETABS .edb) in CSI ProMax with nothing lost. The program opens a copy hidden, gives
/// its .e2k and every model table; CSI ProMax reads the .e2k and writes its own; a second hidden program opens that, and
/// what its tables then lack is kept in the model (<see cref="CarriedTables"/>) and put back after the text file every
/// time the model goes into the program again. The engineer's file is only read.
/// </summary>
public static class ProgramModelOpen
{
    /// <summary>The programs whose own model file this opens: those whose API exports their text file.</summary>
    public static bool Takes(string path) => Path.GetExtension(path).ToLowerInvariant() is ".edb" or ".sdb" or ".fdb";

    /// <summary>SAFE's own model file, read by CSI ProMax itself only (Ahmed 2026-12-05: the Engine opens the .FDB directly).</summary>
    static bool IsSafe(string path) => Path.GetExtension(path).Equals(".fdb", StringComparison.OrdinalIgnoreCase);

    public sealed record Result(StructuralModel Model, IReadOnlyList<string> Notes);

    public static Result Open(string path, Action<string>? say = null)
    {
        if (ReadItself(path, out var why, say) is { } own) return own;
        if (ThroughNewer(path, say) is { } saved) return saved;
        // A SAP2000 .SDB is read by CSI ProMax itself only (Ahmed 2026-12-05: the Engine works on the .SDB directly).
        if (Path.GetExtension(path).Equals(".sdb", StringComparison.OrdinalIgnoreCase))
            throw new EtabsException($"{Path.GetFileName(path)}{VersionSaid(path)} could not be read by CSI ProMax itself{(why.Length > 0 ? "" : $" (a {CsiProgram.Sap2000.Name} file older than version 20)")}, so it was not opened with parts missing. {StoppedBy(why)}Open it in {CsiProgram.Sap2000.Name} and export its .s2k to open it in the Engine.");
        // SAFE's file has no hidden-window route: only CSI ProMax's own reader opens it (SAFE 20 or newer, every record known).
        if (IsSafe(path)) throw new EtabsException($"{Path.GetFileName(path)}{VersionSaid(path)} could not be read whole by CSI ProMax, so it was not opened with parts missing. {StoppedBy(why)}Open its .f2k, exported from {CsiProgram.Safe.Name}, instead.");
        // An .EDB CSI ProMax does not read whole goes through ETABS itself, as before; the answer then says which record stopped it (2026-12-30).
        var stopped = why.Length == 0 ? "" : $"{Path.GetFileName(path)}{VersionSaid(path)} was not read by CSI ProMax itself. {StoppedBy(why)}";
        try
        {
            var through = OpenInProgram(path, say);
            return stopped.Length == 0 ? through : through with { Notes = [stopped + $"It was opened through {CsiProgram.Etabs.Name} instead.", .. through.Notes] };
        }
        catch (EtabsException ex) when (stopped.Length > 0) { throw new EtabsException($"{stopped}{ex.Message}"); }
    }

    static string StoppedBy(string why) => why.Length > 0 ? $"What stopped it: {why.TrimEnd('.')}. " : "";

    /// <summary>
    /// The file read by CSI ProMax itself, with no program and no licence (Ahmed 2026-12-05 "proceed accordingly": the
    /// Engine works on the .EDB directly). Only a file of ETABS 20 or newer whose every record CSI ProMax knows (Ahmed
    /// 2026-12-05 08:47: older versions are not covered); null otherwise, and the program opens it as before.
    /// </summary>
    internal static Result? ReadItself(string path, Action<string>? say = null) => ReadItself(path, out _, say);

    /// <summary>The program and version a file's header names, for a refusal: " (SAFE 20.3.0)", or nothing when it cannot be read.</summary>
    static string VersionSaid(string path)
    {
        try { return CsiProMax.ProgramFiles.ProgramFile.Read(path) is var file ? $" ({file.Program.Trim()} {CsiProMax.ProgramFiles.SafeVersions.Name(file)})" : ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException or IndexOutOfRangeException) { return ""; }
    }

    /// <param name="why">What stopped the reading, with the record's name, when the answer is null (Ahmed 2026-12-30: the refusal said only that a record is not known).</param>
    internal static Result? ReadItself(string path, out string why, Action<string>? say = null)
    {
        why = "";
        try
        {
            var file = CsiProMax.ProgramFiles.ProgramFile.Read(path);
            var records = CsiProMax.ProgramFiles.ProgramModel.Open(file);
            if (file.Program.Equals("SAP2000", StringComparison.OrdinalIgnoreCase)) return ReadSdb(path, file, say);
            // The joints on their own too, which the program's text has no line for (SAFE 2026-12-23, then ETABS the same day).
            var model = CsiProMax.ProgramFiles.EdbModel.Read(file, loneJoints: true);
            // SAFE's file says its own version first (SAFE 23.01 over an analysis engine of 22.7.0); ETABS's text says its.
            // SAFE 20.1 writes them the other way round (file format 19.16, then 20.1.0), so the newer of the two is SAFE's
            // (Ehab 2026-12-06: SAFE 20.1's .FDB read whole).
            var program = file.Program.StartsWith("SAFE", StringComparison.Ordinal) ? CsiProgram.Safe : CsiProgram.Etabs;
            var version = program == CsiProgram.Safe ? SafeVersion(file.Version, file.Version2) : model.ProgramVersion;
            if (!int.TryParse(version.Split('.')[0], out var major) || major < 20) return null;
            if (program == CsiProgram.Safe) model.ProgramVersion = version;
            model.Target = program.Key;
            // The cases the file sets not to run (Analyze > Set Load Cases to Run, field 58 of each case record), so the
            // model the Engine works on says what the file says and a save writes no run flag nobody changed. Ahmed's SAFE
            // 22.7 file 2 has Case-1 to Case-3 set not to run, and every save into it was refused for "load case Case-1:
            // run" (SAFE every-command test on main, Ahmed 2026-12-17).
            CsiProMax.ProgramFiles.EdbSave.TakeNotRun(model, records);
            CsiProMax.ProgramFiles.EdbModel.TakeAutoCombinations(model, file);
            // A concrete column's bars by name, which the text it is read from has no place for (2026-12-23).
            CsiProMax.ProgramFiles.EdbSave.TakeColumnBars(model, records);
            CsiProMax.ProgramFiles.EdbSave.TakeMaterialValues(model, records);
            CsiProMax.ProgramFiles.EdbSave.TakeAutoSelect(model, records);
            // SAFE 20.1's slab rebar objects (Ehab's saves, issue 784, 2026-12-21).
            CsiProMax.ProgramFiles.EdbSave.TakeSlabRebars(model, records);
            // Strain gauges: opened without them, the next save took them for deleted and took them off the file (2026-12-23).
            CsiProMax.ProgramFiles.EdbSave.TakeGauges(model, records);
            // Design > Set Lateral Displacement and Time Period Targets: the forms opened empty and OK took the file's own off (2026-12-30).
            CsiProMax.ProgramFiles.EdbSave.TakeTargets(model, records);
            if (program == CsiProgram.Etabs) CsiProMax.ProgramFiles.EdbSave.TakeAllGroup(model, records);
            CsiProMax.ProgramFiles.EdbSave.TakeGroupColours(model, records);
            // A code's spectrum opens in its own form with its inputs, and stays that code's function when it is changed.
            CsiProMax.ProgramFiles.EtabsFunctionRecords.IntoModel(model, records);
            CsiProMax.ProgramFiles.EdbSave.TakePanels(model, records); // slab panels the file itself holds
            CsiProMax.ProgramFiles.EdbSave.TakeConnection(model, records);
            CsiProMax.ProgramFiles.EdbSave.TakeJoistCode(model, records);
            CsiProMax.ProgramFiles.EdbSave.TakeOptions(model, records); // the Analyze and Options forms' values
            CsiProMax.ProgramFiles.EdbObjectIds.Keep(path, records); // unique names and GUIDs, for the Information forms
            var keptAside = "";
            CsiProMax.ProgramFiles.EdbSafeValues.Take(model, records); // the springs' options, colours and notes of ETABS too
            if (program == CsiProgram.Safe) { CsiProMax.ProgramFiles.EdbSave.TakeSafeCodeFactors(model, records); keptAside = SafeKept.Read(model, path); }
            var panels = PanelsKept.Read(model, path, CsiProMax.ProgramFiles.EdbEdits.PanelPlaces(records)); // slab panels and support lines, kept beside the file
            var design = CsiProMax.ProgramFiles.DesignKept.Read(model, path); // design values ETABS's own file does not hold
            model.OpenedFrom = new OpenedFromFile { Path = Path.GetFullPath(path), WrittenUtc = File.GetLastWriteTimeUtc(path), Stamp = ModelFile.Stamp(model), Rest = SafeKept.RestStamp(model) };
            say?.Invoke($"Read {Path.GetFileName(path)} itself, with no {program.Name} window");
            var saved = CsiProMax.ProgramFiles.SafeVersions.NotWritten(file) is not null
                ? $"the file is only read, never changed: a changed model is saved as its text file{CsiProMax.ProgramFiles.SafeVersions.NotProvenSaid(file)}"
                : CsiProMax.ProgramFiles.EdbEdits.Writes(file.Program)
                ? "a run in that version takes the edits straight into a copy of it"
                    + (CsiProMax.ProgramFiles.SafeVersions.Unchecked(file) ? $", and a save writes them into it in its own version, not checked in {program.Name} {version} yet" : "")
                    + CsiProMax.ProgramFiles.SafeVersions.NotProvenSaid(file)
                : $"edits are saved as its text file until {program.Name}'s own saves prove the writer for its file";
            return new Result(model, [$"{Path.GetFileName(path)} ({program.Name} {version}) was read by CSI ProMax itself; {saved}.", .. new[] { keptAside, panels, design, CsiProMax.ProgramFiles.EdbModel.NotShown(records) }.Where(x => x.Length > 0)]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or InvalidOperationException or ArgumentException or FormatException or KeyNotFoundException or IndexOutOfRangeException or NullReferenceException) { why = ex.Message.Replace("This file cannot be changed without the program yet: ", "", StringComparison.Ordinal); return null; }
    }

    /// <summary>The SAFE version a .FDB's header names: the newer of its two texts (SAFE 23.01's "23.01" and "22.7.0" give
    /// 23.01; SAFE 20.1's "19.16" and "20.1.0" give 20.1.0).</summary>
    internal static string SafeVersion(string first, string second)
    {
        static int Major(string v) => int.TryParse(v.Trim().Split('.')[0], out var m) ? m : -1;
        // SAFE 20.3's "20.01" and "20.3.0" are both 20: the text with three numbers is the program's (2026-12-30).
        static int Parts(string v) => v.Trim().Split('.').Length;
        return Major(second) > Major(first) || Major(second) == Major(first) && Parts(second) > Parts(first) ? second.Trim() : first.Trim();
    }

    /// <summary>A SAP2000 .SDB of version 20 or newer, read by CSI ProMax itself: SAP2000's own tables, kept word for word,
    /// so a save writes only the Engine's changes into the file (SdbSave).</summary>
    static Result? ReadSdb(string path, CsiProMax.ProgramFiles.ProgramFile file, Action<string>? say)
    {
        if (!int.TryParse(file.Version.Split('.')[0], out var major) || major < 20) return null;
        var (beside, aside) = SapKept.Read(path); // design settings SAP2000's file has no known place for
        var model = CsiProMax.ProgramFiles.SdbModel.Read(file, Path.GetFileNameWithoutExtension(path), beside);
        model.Target = CsiProgram.Sap2000.Key;
        model.ProgramVersion = file.Version;
        model.OpenedFrom = new OpenedFromFile { Path = Path.GetFullPath(path), WrittenUtc = File.GetLastWriteTimeUtc(path), Stamp = ModelFile.Stamp(model) };
        say?.Invoke($"Read {Path.GetFileName(path)} itself, with no {CsiProgram.Sap2000.Name} window");
        var readOnly = CsiProMax.ProgramFiles.SafeVersions.NotWritten(file) is not null;
        // A file our own clean-up left with wrong design sections before 0.5.0: said first of all (coordinator, 2027-01-01).
        var mended = readOnly ? null : CsiProMax.ProgramFiles.SdbEdits.DesignSectionsAstray(file)?.Said(Path.GetFileName(path), CsiProgram.Sap2000.Name);
        model.OpenedFrom.Mended = mended;
        // An older version's file: what its tables leave out is said, as its text file will not have it (2026-12-30).
        var leftOut = readOnly ? CsiProMax.ProgramFiles.SdbModel.S2k(file).Notes.Select(n => n.TrimEnd('.')).Distinct().ToList() : [];
        return new Result(model, [.. mended is null ? Array.Empty<string>() : [mended], $"{Path.GetFileName(path)} ({CsiProgram.Sap2000.Name} {file.Version}) was read by CSI ProMax itself; {(readOnly ? $"the file is only read, never changed: a changed model is saved as its text file{CsiProMax.ProgramFiles.SafeVersions.NotProvenSaid(file)}" : "saving writes the changes into it, and a run in that version takes them straight into a copy of it")}.",
            .. new[] { aside, leftOut.Count == 0 ? "" : $"In {Path.GetFileName(path)} but not shown by the Engine, and not in a text file it saves: {string.Join("; ", leftOut)}." }.Where(x => x.Length > 0)]);
    }

    /// <summary>The newest installed version that can open a file of <paramref name="version"/>: the same or a newer one; null when there is none.</summary>
    internal static CsiInstall? CanOpen(IReadOnlyList<CsiInstall> installs, string version) =>
        CsiInstalls.ModelVersion(version) is { } saved ? installs.Where(i => i.Number is { } n && new Version(n.Major, n.Minor) >= new Version(saved.Major, saved.Minor)).MaxBy(i => i.Number) : null;

    /// <summary>
    /// A SAFE or SAP2000 file CSI ProMax does not read itself, when the same or a newer version of the program is on this PC
    /// (Ahmed 2026-12-30: "i have a safe version new one why it is not opening in the engine"): that program opens a copy in the
    /// background and saves it as its own version's file, which is read whole. The engineer's file is only read. Null when there is
    /// no such version here, or it did not work, and the refusal is said as before. ETABS's own route is OpenInProgram. // ETABS itself
    /// </summary>
    static Result? ThroughNewer(string path, Action<string>? say)
    {
        var program = IsSafe(path) ? CsiProgram.Safe : Path.GetExtension(path).Equals(".sdb", StringComparison.OrdinalIgnoreCase) ? CsiProgram.Sap2000 : null;
        if (program is null) return null;
        var was = CsiInstalls.Chosen(program);
        var folder = Path.Combine(Path.GetTempPath(), "CsiProMax", "open " + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Environment.ProcessId);
        try
        {
            var file = CsiProMax.ProgramFiles.ProgramFile.Read(path);
            var version = program == CsiProgram.Safe ? CsiProMax.ProgramFiles.SafeVersions.Name(file) : file.Version;
            var installs = CsiInstalls.Of(program);
            if (CanOpen(installs, version) is not { } install) return null;
            if (installs.Count > 1) CsiInstalls.Choose(program, install);
            Directory.CreateDirectory(folder);
            var copy = Path.Combine(folder, Path.GetFileName(path));
            File.Copy(path, copy, overwrite: true);
            File.SetAttributes(copy, FileAttributes.Normal);
            say?.Invoke($"CSI ProMax does not read this {program.Name} {version} file itself, so {install.Label} opens a copy of it in the background");
            var ctx = new FieldContext(program, Path.Combine(folder, "saved"), new OfflineEtabs());
            Directory.CreateDirectory(ctx.Folder);
            string saved;
            using (var window = ScratchProgram.Start(program, ctx, copy))
            {
                if (window is null) return null;
                saved = window.ModelPath;
                window.Close();
            }
            if (!File.Exists(saved) || ReadItself(saved, say) is not { } read) return null;
            // The copy goes, so the model is one with no file of its own yet: it is saved, and run, as its text file.
            read.Model.OpenedFrom = null;
            return new Result(read.Model, [$"{Path.GetFileName(path)} ({program.Name} {version}) was opened by {install.Label} and read from the copy it saved. Your file was not changed; changes are saved as a new model."]);
        }
        catch (Exception ex) when (ex is EtabsException or FieldCheckException or IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or InvalidOperationException or ArgumentException) { return null; }
        finally
        {
            CsiInstalls.Choose(program, was);
            try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>The file opened in the program, hidden, as before: for files CSI ProMax cannot read itself.</summary>
    public static Result OpenInProgram(string path, Action<string>? say = null)
    {
        var program = CsiProgram.Etabs;
        var folder = Path.Combine(Path.GetTempPath(), "CsiProMax", "open " + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Environment.ProcessId);
        Directory.CreateDirectory(folder);
        var copy = Path.Combine(folder, Path.GetFileName(path));
        File.Copy(path, copy, overwrite: true);
        File.SetAttributes(copy, FileAttributes.Normal);
        var notes = new List<string>();

        // A: the program's own model, as it is.
        say?.Invoke($"Opening a copy of {Path.GetFileName(path)} in {program.Name}, in the background");
        Dictionary<string, TableData> before;
        string text;
        var ctxA = new FieldContext(program, Path.Combine(folder, "as is"), new OfflineEtabs());
        Directory.CreateDirectory(ctxA.Folder);
        using (var window = ScratchProgram.Start(program, ctxA, copy, asIs: true) ?? throw new EtabsException($"{program.Name} could not open {Path.GetFileName(path)}: {Failed(ctxA)}"))
        {
            try
            {
                before = RealModelField.ModelTables(window.Link);
                text = RealModelField.TextFor(program, window.Link, copy, folder);
            }
            finally { window.Close(); }
        }
        var model = E2k.E2kReader.ReadFile(text);
        model.Target = program.Key;

        // B: CSI ProMax's own text file of it, opened the same way; what its tables lack is carried.
        say?.Invoke($"Checking that {program.Name} gets the whole model back from CSI ProMax's file");
        var mine = Path.Combine(folder, "through CSI ProMax", Path.GetFileNameWithoutExtension(path) + ".e2k");
        Directory.CreateDirectory(Path.GetDirectoryName(mine)!);
        E2k.E2kWriter.WriteFile(model, mine);
        var ctxB = new FieldContext(program, Path.Combine(folder, "through CSI ProMax"), new OfflineEtabs());
        using (var window = ScratchProgram.Start(program, ctxB, mine) ?? throw new EtabsException($"{program.Name} could not open CSI ProMax's file of the model: {Failed(ctxB)}"))
        {
            try
            {
                var after = RealModelField.ModelTables(window.Link);
                model.Carried = ProgramCarry.Measure(program, before, after);
            }
            finally { window.Close(); }
        }
        if (model.Carried is { } c)
            notes.Add($"{c.Count} row(s) of {c.Rows.Count} {program.Name} table(s) that its .e2k does not carry are kept, and go back in through its tables on every run: {string.Join(", ", c.Rows.Keys.Take(12))}");
        // The file it came from, for the model's first run: unchanged, the run starts from a copy of it, with its mesh.
        model.OpenedFrom = new OpenedFromFile { Path = Path.GetFullPath(path), WrittenUtc = File.GetLastWriteTimeUtc(path), Stamp = ModelFile.Stamp(model) };
        try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return new Result(model, notes);
    }

    private static string Failed(FieldContext ctx) => string.Join(" ", ctx.Steps.Where(s => !s.Ok && !s.Skipped).Select(s => s.Name + ": " + s.Detail));
}
