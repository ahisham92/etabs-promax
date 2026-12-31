using System.IO;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// An edited model goes into the copy that already holds the program's analysis mesh, instead of a whole new import
/// that builds the mesh again (Ahmed 2026-11-28, "Build it, with a check": his real model took 12.5 minutes to mesh
/// from the .e2k; after deleting one slab, ETABS re-meshed only that storey in 2.8 minutes).
///
/// The program has just imported the edited model from its text file (the target). Every table the program can edit
/// is read from it, and its text export is kept. The meshed file of the earlier state (the base) is then opened in
/// the same window, and only the tables that differ are written into it, in one apply. The check: every editable
/// table of the base read again must equal the target's, and the base's text export must equal the target's line for
/// line. Anything else, or any refusal, opens the target again: the run then goes on exactly as a full import, so
/// nothing is ever lost.
/// </summary>
internal static class MeshedDelta
{
    /// <summary>The outcome: Applied when the base now holds the edited model and is saved as the run copy.</summary>
    internal sealed record Outcome(bool Applied, string Said, int TablesChanged);

    /// <summary>
    /// False for SAP2000: its edited model always goes in whole. This step opens the earlier run's file in the same window
    /// and puts the changed tables in, and SAP2000 24 can list only 7 of its tables, none of them a result, after some
    /// table imports until it is started again. On Ehab's PC (issue #802, 2026-12-23) the first run of AA 2015 AFD Ex008
    /// brought its results back and the second, the one that goes through this step, did not, with no other table put in.
    /// </summary>
    internal static bool For(CsiProgram program) => program.Key != CsiProgram.Sap2000.Key;

    /// <summary>The name the earlier run's meshed file is kept under while the new copy is made (never the copy's own name,
    /// so clearing the copy's files leaves it).</summary>
    internal static string BaseFile(string folder, string copyName, string extension) => Path.Combine(folder, copyName + " mesh base" + extension);

    /// <summary>The tables whose text differs between <paramref name="target"/> and <paramref name="base"/>, a table only one
    /// of them has included.</summary>
    internal static List<string> Changed(IReadOnlyDictionary<string, string> target, IReadOnlyDictionary<string, string> @base) =>
        target.Keys.Concat(@base.Keys).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(k => !target.TryGetValue(k, out var t) || !@base.TryGetValue(k, out var b) || Normal(t) != Normal(b))
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The tables the program must never be given back: SAP2000 26 loses its load patterns on any import of
    /// "Load Pattern Definitions" (EditableTables.Put's guard), and a steel design target damages the open model (SapKept.IsDesignTarget).</summary>
    internal static bool NeverWritten(CsiProgram program, string key) =>
        program.Key == CsiProgram.Sap2000.Key && (string.Equals(key, "Load Pattern Definitions", StringComparison.OrdinalIgnoreCase) || CsiProMax.Model.SapKept.IsDesignTarget(key));

    /// <summary>Text as compared: line ends made one kind, trailing spaces and blank lines dropped, and the
    /// "$ File ... saved" line left out (it names the file and the time of each export).</summary>
    internal static string Normal(string text) =>
        string.Join("\n", (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
            .Select(l => l.TrimEnd())
            .Where(l => l.Length > 0 && !l.StartsWith("$ File ", StringComparison.Ordinal)));

    /// <summary>The first lines where two texts part, for the run's report.</summary>
    internal static List<string> Differences(string a, string b, int most = 5)
    {
        var x = Normal(a).Split('\n'); var y = Normal(b).Split('\n');
        var onlyX = x.Except(y).Take(most).Select(l => "edited model only: " + l);
        var onlyY = y.Except(x).Take(most).Select(l => "meshed copy only: " + l);
        var said = onlyX.Concat(onlyY).ToList();
        if (said.Count == 0 && x.Length != y.Length) said.Add($"the same lines, {x.Length} against {y.Length}");
        if (said.Count == 0 && !x.SequenceEqual(y)) said.Add("the same lines in another order");
        return said;
    }

    /// <summary>Every table the program can edit, as its editing text, in the model's database units.</summary>
    internal static Dictionary<string, string> Tables(ICsiLink link)
    {
        var program = link.Program.Name;
        return (Dictionary<string, string>)link.Raw("read every editable table", m =>
        {
            EditableTables.PresentAsDatabase(m);
            EditableTables.ShowEveryPattern(m);
            int n = 0; string[] keys = [], names = []; int[] import = []; bool[] empty = [];
            var listed = Convert.ToInt32(m.DatabaseTables.GetAllTables(ref n, ref keys, ref names, ref import, ref empty));
            if (listed != 0) throw new EtabsException($"{program} refused to list its tables (GetAllTables answered {listed})");
            keys ??= []; import ??= [];
            var all = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < keys.Length; i++)
            {
                if (i >= import.Length || import[i] < 2 || string.IsNullOrEmpty(keys[i])) continue;
                int version = 0; string csv = "";
                var answer = Convert.ToInt32(m.DatabaseTables.GetTableForEditingCSVString(keys[i], "", ref version, ref csv));
                if (answer != 0) throw new EtabsException($"{program} would not give its table '{keys[i]}' (answer {answer})");
                all[keys[i]] = csv ?? "";
            }
            return all;
        })!;
    }

    /// <summary>The program's own text export of the open model, or null when its API has none (SAP2000, SAFE: the
    /// tables alone are compared then).</summary>
    internal static string? ExportText(ICsiLink link, string file)
    {
        var kinds = AppDomain.CurrentDomain.GetAssemblies().Where(x => !x.IsDynamic)
            .Select(x => { try { return x.GetType("ETABSv1.eFileTypeIO") ?? x.GetType("CSiAPIv1.eFileTypeIO"); } catch (Exception) { return null; } })
            .FirstOrDefault(t => t is not null);
        if (kinds is null || link.Program.Key != CsiProgram.Etabs.Key) return null;
        try { File.Delete(file); } catch (IOException) { }
        var said = Convert.ToInt32(link.Raw("export the model as text", m => (object)Convert.ToInt32(m.File.ExportFile(file, Enum.Parse(kinds, "TextFile")))));
        if (said != 0 || !File.Exists(file)) throw new EtabsException($"{link.Program.Name} did not export the model as text (answer {said})");
        var text = File.ReadAllText(file);
        return WholeText(text) ? text : throw new EtabsException($"{link.Program.Name} stopped before the end of the text it exported: its last line is not \"$ END OF MODEL FILE\", so it is not used");
    }

    /// <summary>Whether the program's own text export has its last line. ETABS 24.0.0 can stop halfway, answer 0 all the same and leave the file cut
    /// (seen by Yousef's Cobalt, 2026-12-31).</summary>
    internal static bool WholeText(string text) => text.TrimEnd().EndsWith("$ END OF MODEL FILE", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Puts the edited model, open in <paramref name="link"/> and saved as <paramref name="copyPath"/>, into
    /// <paramref name="baseFile"/> (its mesh kept) and saves that as <paramref name="copyPath"/>. On any failure the
    /// window is left with the edited model opened again from <paramref name="copyPath"/>, as before.
    /// </summary>
    internal static Outcome Apply(ICsiLink link, string baseFile, string copyPath, string workFolder, Action<string> say)
    {
        var program = link.Program;
        Directory.CreateDirectory(workFolder);
        Dictionary<string, string> target;
        string? targetText;
        try
        {
            say($"Reading the edited model's tables in {program.Name}");
            target = Tables(link);
            targetText = ExportText(link, Path.Combine(workFolder, "edited.e2k"));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new Outcome(false, $"the edited model's tables could not be read ({ex.Message})", 0);
        }

        var opened = false;
        try
        {
            say($"Opening the meshed copy of the earlier run ({Path.GetFileName(baseFile)})");
            CsiTools.OpenFile(link, "open the meshed copy", baseFile);
            opened = true;
            link.Raw("unlock the meshed copy (its mesh stays)", m => { if (Convert.ToBoolean(m.GetModelIsLocked())) m.SetModelIsLocked(false); return null; });
            var before = Tables(link);
            var changed = Changed(target, before);
            if (changed.FirstOrDefault(k => !target.ContainsKey(k) || !before.ContainsKey(k)) is { } odd)
                return Back($"the table '{odd}' is in only one of the two models", changed.Count);
            if (changed.FirstOrDefault(k => NeverWritten(program, k)) is { } never)
                return Back($"'{never}' changed, and {program.Name} cannot take that table back", changed.Count);
            if (changed.Count > 0)
            {
                say($"Putting the {changed.Count} changed table{(changed.Count == 1 ? "" : "s")} into the meshed copy");
                var refused = (string?)link.Raw("put the changed tables in", m =>
                {
                    try { m.DatabaseTables.CancelTableEditing(); } catch { /* nothing staged */ }
                    var newer = Etabs24Tables.Before(link.Program, (object)m, changed.Select(k => LiveBridge.CsvRows(k, target[k])));
                    foreach (var key in changed)
                    {
                        int version = 0; string csv = target[key];
                        var set = Convert.ToInt32(m.DatabaseTables.SetTableForEditingCSVString(key, ref version, ref csv));
                        if (set != 0) { try { m.DatabaseTables.CancelTableEditing(); } catch { } return $"{program.Name} did not take the rows of '{key}' (answer {set})"; }
                    }
                    int fatal = 0, errors = 0, warnings = 0, info = 0; string log = "";
                    var units = EditableTables.PresentUnits(m);
                    var applied = Convert.ToInt32(m.DatabaseTables.ApplyEditedTables(true, ref fatal, ref errors, ref warnings, ref info, ref log));
                    newer?.After((object)m, ref fatal, ref log);
                    EditableTables.KeepUnits(m, units);
                    if (applied != 0 || fatal > 0 || errors > 0)
                    {
                        try { m.DatabaseTables.CancelTableEditing(); } catch { }
                        return $"{program.Name} did not apply the changed tables (answer {applied}, {fatal} fatal, {errors} errors): {EditableTables.LogCut(log ?? "")}";
                    }
                    return null;
                });
                if (refused is not null) return Back(refused, changed.Count);
            }

            say("Checking every table of the meshed copy against the edited model");
            var after = Tables(link);
            var still = Changed(target, after);
            if (still.Count > 0) return Back($"{still.Count} table{(still.Count == 1 ? "" : "s")} still differ after the change: {string.Join(", ", still.Take(8))}", changed.Count);
            if (targetText is not null)
            {
                var afterText = ExportText(link, Path.Combine(workFolder, "meshed copy.e2k"));
                if (afterText is not null && Normal(afterText) != Normal(targetText))
                    return Back("the text of the two models differs: " + string.Join("; ", Differences(targetText, afterText)), changed.Count);
            }

            var saved = Convert.ToInt32(link.Raw("save the meshed copy as the run copy", m => (object)Convert.ToInt32(m.File.Save(copyPath))));
            if (saved != 0) return Back($"{program.Name} did not save the meshed copy as {Path.GetFileName(copyPath)} (answer {saved})", changed.Count);
            return new Outcome(true, changed.Count == 0
                ? "the meshed copy already held the edited model"
                : $"{changed.Count} changed table{(changed.Count == 1 ? "" : "s")} went into the meshed copy and every table and line matches the edited model: {string.Join(", ", changed.Take(12))}{(changed.Count > 12 ? ", ..." : "")}", changed.Count);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return opened ? Back(ex.Message, 0) : new Outcome(false, $"the meshed copy could not be opened ({ex.Message})", 0);
        }

        Outcome Back(string why, int count)
        {
            try { link.Raw("cancel the table edit", m => { try { m.DatabaseTables.CancelTableEditing(); } catch { } return null; }); } catch (Exception) { }
            try { CsiTools.OpenFile(link, "open the edited model again", copyPath); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return new Outcome(false, why + $"; and the edited model would not open again ({ex.Message})", count); }
            return new Outcome(false, why, count);
        }
    }

    /// <summary>Removes the base file and the files the program made beside it.</summary>
    internal static void Remove(string baseFile)
    {
        try
        {
            var folder = Path.GetDirectoryName(baseFile)!; var name = Path.GetFileNameWithoutExtension(baseFile);
            if (!Directory.Exists(folder)) return;
            foreach (var f in Directory.EnumerateFiles(folder, name + ".*"))
                if (string.Equals(Path.GetFileNameWithoutExtension(f), name, StringComparison.OrdinalIgnoreCase))
                    try { File.Delete(f); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
