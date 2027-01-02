using System.Text.Json.Nodes;
using System.Diagnostics;
using System.Reflection;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Safe;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

namespace CsiProMax.Assistant;

/// <summary>The field test's own window of a CSI program on its own scratch model. Tests stand in for it with a model in memory.</summary>
public interface IScratchWindow : IDisposable
{
    /// <summary>The link to the scratch window, and to no other.</summary>
    ICsiLink Link { get; }

    /// <summary>The scratch model's own file, in the test's folder.</summary>
    string ModelPath { get; }

    /// <summary>Closes the window without saving, and says in a sentence what happened.</summary>
    string Close();

    /// <summary>The titles of the windows the scratch program has open now (a message waiting for an answer is one of them).</summary>
    IReadOnlyList<string> OpenWindows() => [];

    /// <summary>Puts back the program's plug-in lists the scratch window emptied. Returns the settings files put back.</summary>
    IReadOnlyList<string> PutBackPlugIns() => [];
}

/// <summary>
/// The windows a scratch program puts up by itself. SAP2000 shows "Analysis Complete - (model)" after an analysis and
/// waits for OK, so run_analysis never came back in the first field test on a real SAP2000. That one window, in the
/// test's own scratch process, is closed for it. Nothing else is: a licence notice or any other message is the
/// engineer's to read and answer, and the report names it.
/// </summary>
public static class ScratchDialogs
{
    /// <summary>True for a window the test may close itself: only the notice that an analysis has finished.</summary>
    public static bool MayClose(string title) => title.TrimStart().StartsWith("Analysis Complete", StringComparison.OrdinalIgnoreCase);

    /// <summary>The visible titled windows of one process.</summary>
    public static List<(IntPtr Window, string Title)> Of(int processId)
    {
        var found = new List<(IntPtr, string)>();
        if (processId == 0 || !OperatingSystem.IsWindows()) return found;
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out var owner);
            if (owner != (uint)processId || !IsWindowVisible(window)) return true;
            var text = new System.Text.StringBuilder(300);
            if (GetWindowTextW(window, text, text.Capacity) > 0) found.Add((window, text.ToString()));
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>
    /// Answers each "analysis complete" notice of the process the way a person does: by its own OK button, and only
    /// when the program lets that button be pressed. Returns their titles.
    /// </summary>
    /// <remarks>
    /// Never by closing the window (its X): the analysis windows of ETABS and SAP2000 carry the same title while the
    /// program still works, and closing one made ETABS ask "Program is active. Do you really want to close the
    /// program?" in the middle of its analysis, and left SAP2000 with no analysis window ("Invoke or BeginInvoke cannot
    /// be called on a control until the window handle has been created") in the second full field test of 0.4.9
    /// (2026-11-25). A notice with no OK button to press yet is left alone and looked at again a second later.
    /// </remarks>
    /// <param name="designOnly">Only what a design asks: the program may be the engineer's own window, so every other box in it is theirs.</param>
    public static List<string> CloseNotices(int processId, CsiProgram? program = null, bool designOnly = false)
    {
        var closed = new List<string>();
        foreach (var (window, title) in Of(processId))
        {
            if (designOnly && !IsStoryPicker(title) && !(program is not null && IsProgramBox(title, program) && IsDialog(window) && IsReiterateQuestion(LongWords(window)))) continue;
            if (MayClose(title) && Button(window, "OK") is { } ok && IsWindowEnabled(ok) && PostMessageW(ok, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero)) closed.Add(title);
            else if (program is not null && IsProgramBox(title, program) && IsDialog(window) && Button(window, "No") is { } no && IsWindowEnabled(no)
                     && LongWords(window).ToList() is var asked && (IsReiterateQuestion(asked) || IsBridgeDataQuestion(asked) || IsOldFileWebPage(asked))
                     && PostMessageW(no, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero))
                // ETABS 23's steel design by the Direct Analysis Method asks whether to analyse and design again when the
                // stiffness reduction factors changed; it held the 0.4.59 full test 10 minutes. The test's own design is
                // one pass: No.
                // SAP2000 26.3 Plus, opening the .sdb it had just made from the Modeler's .s2k, asks whether to save the file
                // under a new name after removing its bridge data; it held the 0.4.61 full test's SAP2000 part 25 minutes.
                // The scratch file is the test's own: No, and the open goes on.
                // SAP2000 24, given a model of SAP2000 v16 or older (a real v14 model on Ehab's PC, 0.4.114 rerun
                // 2026-12-13), offers a web page on how to open such files and waits there for 90 minutes: No, and the
                // open fails with the reason said.
                closed.Add(IsBridgeDataQuestion(asked) ? $"{title}: asked whether to save the file with its bridge data removed under a new name (No)"
                    : IsOldFileWebPage(asked) ? $"{title}: the model is of a version this {program.Name} does not open (v16 and older); it offered a web page on how to open it (No)"
                    : $"{title}: asked whether to reiterate the analysis and design (No)");
            else if (program is not null && IsProgramBox(title, program) && IsDialog(window) && LongWords(window).ToList() is var limit && IsImportErrorLimit(limit)
                     && ImportLimitAnswer(processId, window) is { } answer)
                // ETABS 20 and SAP2000 24 stop an import after 20 errors and ask whether to abort it ("The specified maximum
                // number of import errors before the import is to be aborted, 20, has been reached."): no call to the
                // program came back while it waited, and the 0.4.114 rerun on Ehab's PC lost its scratch windows to it
                // (2026-12-13). PR 751 answered Yes, which aborted the import: SAP2000 24 then held an empty model and the
                // report could not say which rows it refused (gap S8). Now the test answers No, the import goes on, and the
                // import log that follows is read at Done, so the report names every refused row. After ten No answers in
                // one process the test answers Yes, so an import that fails row after row still ends.
                closed.Add($"{title}: the import reached {program.Name}'s limit of import errors ({answer.Said})");
            else if (program is not null && IsProgramBox(title, program) && IsDialog(window) && Button(window, "OK") is { } fine && IsWindowEnabled(fine)
                     && LongWords(window).ToList() is var words && !words.Any(w => w.Contains("licen", StringComparison.OrdinalIgnoreCase))
                     && PostMessageW(fine, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero))
                // Every message box of the program itself is answered OK and said (Ahmed, 2026-11-26: "please handle the
                // pop ups"; SAP2000's "Error getting text file version!", "Error reading line"): never a licence message.
                closed.Add($"{title}: {(words.FirstOrDefault(IsFileRefused) ?? string.Join(" ", words.Where(w => w.Trim().Length > 0).Take(3))).Trim()} (OK)");
            // Only the real file picker, told by its Open button: ETABS 23 may also show its open progress under the same
            // title with a Cancel button, and cancelling that stopped the Engine's design-only open of an .edb that was
            // there (0.4.59 full test: "it answered 0 ... Open Model File (Cancel)").
            else if (program is not null && IsOpenFileBox(title) && Button(window, "Open") is not null && Button(window, "Cancel") is { } cancel && IsWindowEnabled(cancel)
                     && PostMessageW(cancel, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero))
                closed.Add($"{title}: {program.Name} asked for a file to open (Cancel)");
            else if (IsMaintenanceReminder(title, Words(window))) closed.AddRange(AnswerMaintenanceReminder([processId]));
            else if (IsStoryPicker(title) && Button(window, "OK") is { } go && IsWindowEnabled(go))
            {
                // All stories first, then OK: the two presses reach the window in this order. The stories the engineer picked in the
                // Engine are in the file, so there OK alone (Ahmed 2026-12-30).
                if (!_storiesPicked && Button(window, "Select All") is { } all && IsWindowEnabled(all)) PostMessageW(all, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero);
                if (PostMessageW(go, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero)) closed.Add(title + " (all stories, OK)");
            }
            else if (IsAnalysisMessages(title) && (Button(window, "OK") ?? Button(window, "Close")) is { } shut && IsWindowEnabled(shut))
            {
                // ETABS 23's "Analysis Messages" window held the 0.4.57 full test for 10 minutes at the Italian NTC 2018 wind
                // load. Its messages are read before it is closed, so the report says what ETABS warned of.
                var said = LongWords(window).Where(w => w.Trim().Length > 0 && !IsAnalysisMessagesControl(w)).Take(12).ToList();
                if (PostMessageW(shut, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero))
                    closed.Add($"{title}: {(said.Count > 0 ? string.Join(" | ", said) : "no message text")} (closed)");
            }
            else if (program is not null && IsLineLog(title) && (Button(window, "OK") is { } logOk ? (logOk, "OK") : Button(window, "Cancel") is { } logCancel ? (logCancel, "Cancel") : default) is ({ } seen, { } pressed) && seen != IntPtr.Zero && IsWindowEnabled(seen))
            {
                // ETABS 23's "Log" window on opening a .e2k ("Following line(s) were duplicated and will be deleted in this
                // model..."): it held both scratch ETABS of the 0.4.58 full test. Its text is read first, so the report says
                // what ETABS found in the file.
                var said = LongWords(window).Where(w => w.Trim().Length > 0 && !IsButton(w, "OK") && !IsButton(w, "Cancel")).Take(12).ToList();
                if (PostMessageW(seen, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero))
                    closed.Add($"{title}: {(said.Count > 0 ? string.Join(" | ", said) : "no text")} ({pressed})");
            }
            else if (IsImportLog(title) && Button(window, "Done") is { } done && IsWindowEnabled(done))
            {
                // Its errors are read before Done is pressed, so the report says what the import did not take. The whole
                // log is also kept in the test's folder ("import log ....txt"): the report names ten errors at most, and
                // the 0.4.114 rerun could not say which rows SAP2000 24 refused (gap S8, Ehab 2026-12-13).
                var text = LongWords(window).ToList();
                var errors = ImportErrors(text);
                KeepImportLog(processId, title, text);
                if (PostMessageW(done, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero))
                    closed.Add(title + " (Done" + (errors.Count > 0 ? "; its errors: " + string.Join(" | ", errors) : "") + ")");
            }
        }
        return closed;
    }

    /// <summary>
    /// True for SAP2000's question on a model of v16 or older: "Please refer to the CSI Knowledge Base page ... for
    /// details on how to open SAP2000 v16 and older model files. Do you want to open this web page now?"
    /// </summary>
    public static bool IsOldFileWebPage(IEnumerable<string> words) =>
        words.Any(w => w.Contains("open this web page", StringComparison.OrdinalIgnoreCase) && w.Contains("older model files", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// True for the box a CSI program shows when a table import has reached its limit of errors and asks whether to
    /// abort it (ETABS 20: "The specified maximum number of import errors before the import is to be aborted, 20, has
    /// been reached. Do you want to abort the import?").
    /// </summary>
    public static bool IsImportErrorLimit(IEnumerable<string> words) =>
        words.Any(w => w.Contains("maximum number of import errors", StringComparison.OrdinalIgnoreCase));

    /// <summary>Writes an import log's whole text into the field test's folder, when there is one. Never throws.</summary>
    static void KeepImportLog(int processId, string title, IReadOnlyList<string> text)
    {
        try
        {
            if (FailurePictures.WorkFolder is not { } folder || !Directory.Exists(folder)) return;
            var file = Path.Combine(folder, $"import log {processId} {DateTime.Now:HHmmss}.txt");
            File.WriteAllText(file, title.Trim() + Environment.NewLine + string.Join(Environment.NewLine, text.Where(t => t.Trim().Length > 0)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>How many times in one process the test answers the import error limit box No (go on) before it answers Yes.</summary>
    internal const int ImportLimitGoOn = 10;

    static readonly Dictionary<int, int> ImportLimitAnswers = new();

    /// <summary>
    /// What the test presses on the import error limit box of one process: No (the import goes on, its log is read at
    /// Done) the first <see cref="ImportLimitGoOn"/> times, then Yes (aborted). Null when the button is not there yet.
    /// </summary>
    internal static (IntPtr Pressed, string Said)? ImportLimitAnswer(int processId, IntPtr window)
    {
        lock (ImportLimitAnswers)
        {
            var times = ImportLimitAnswers.GetValueOrDefault(processId);
            var goOn = GoOnAfterImportLimit(times);
            var button = Button(window, goOn ? "No" : "Yes");
            if (button is not { } b || !IsWindowEnabled(b) || !PostMessageW(b, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero)) return null;
            ImportLimitAnswers[processId] = times + 1;
            return (b, goOn ? $"No, the import goes on and its log is read ({times + 1} of {ImportLimitGoOn})" : "Yes, aborted after " + ImportLimitGoOn + " times");
        }
    }

    private static volatile bool _storiesPicked;

    /// <summary>
    /// While the Engine's Run designs its copy: the slab design's story picker and the question to analyse again are answered, also when the
    /// copy is in a window that was open already. That run waited two minutes on the picker until a person pressed it (PC check, 2026-12-30).
    /// </summary>
    /// <param name="storiesPicked">The model has its own stories for slab design: they stay as they are.</param>
    public static IDisposable DuringDesign(int? processId, CsiProgram program, bool storiesPicked)
    {
        _storiesPicked = storiesPicked;
        var watch = processId is int pid and > 0 ? new Timer(_ => { try { CloseNotices(pid, program, designOnly: true); } catch (Exception ex) when (ex is not OutOfMemoryException) { /* looked at again a second later */ } }, null, 1000, 1000) : null;
        return new Ended(() => { watch?.Dispose(); _storiesPicked = false; });
    }

    private sealed class Ended(Action end) : IDisposable { public void Dispose() => end(); }

    /// <summary>True when the box seen <paramref name="answeredBefore"/> times already in a process is answered No (go on).</summary>
    public static bool GoOnAfterImportLimit(int answeredBefore) => answeredBefore < ImportLimitGoOn;

    /// <summary>
    /// True for the story picker ETABS 23 opens when the slab design is started through the API ("Select Stories for
    /// Slab Design", seen 2026-11-25: run_design waited on it for ten minutes). In the test's own scratch window the
    /// test answers it: all stories, OK.
    /// </summary>
    /// <summary>
    /// The program's own file picker ("Open Model File", ETABS 23, 2026-11-26: a scratch ETABS waited on it until Ahmed
    /// pressed Cancel). In the test's own scratch window the test presses Cancel, and the step that caused it fails.
    /// </summary>
    public static bool IsOpenFileBox(string title) => title.Trim().Equals("Open Model File", StringComparison.OrdinalIgnoreCase)
        || title.Trim().Equals("Open", StringComparison.OrdinalIgnoreCase);

    /// <summary>ETABS's "Analysis Messages" window (warnings while it makes auto lateral loads or runs).</summary>
    /// <summary>ETABS's question after a Direct Analysis Method steel design ("...reduction factors... Do you want to
    /// reiterate analysis and design?"). Never a licence message.</summary>
    public static bool IsReiterateQuestion(IEnumerable<string> words)
    {
        var all = string.Join(" ", words);
        return all.Contains("reiterate analysis and design", StringComparison.OrdinalIgnoreCase) && !all.Contains("licen", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>SAP2000's question on opening a file whose bridge data its licence cannot keep ("This model file has been
    /// modified to remove bridge-related data. Do you want to save this file with a new name?"). Never a licence message.</summary>
    public static bool IsBridgeDataQuestion(IEnumerable<string> words)
    {
        var all = string.Join(" ", words);
        return all.Contains("remove bridge-related data", StringComparison.OrdinalIgnoreCase) && all.Contains("new name", StringComparison.OrdinalIgnoreCase)
            && !all.Contains("licen", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Waits until <paramref name="file"/> can be opened by this process alone (no program holds it), at most <paramref name="most"/>.</summary>
    internal static bool WaitUntilFree(string file, TimeSpan most)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            try { using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None)) { } return true; }
            catch (IOException) when (watch.Elapsed < most) { Thread.Sleep(1000); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }
    }

    /// <summary>ETABS's plain "Log" window, shown when it opens a .e2k it had to change (duplicated lines).</summary>
    public static bool IsLineLog(string title) => title.Trim().Equals("Log", StringComparison.OrdinalIgnoreCase);

    public static bool IsAnalysisMessages(string title) => title.Trim().Equals("Analysis Messages", StringComparison.OrdinalIgnoreCase);

    /// <summary>The window's own controls, left out of what it said.</summary>
    private static bool IsAnalysisMessagesControl(string text) => text.Trim() is "Show Log" or "New Messages Only" or "errors" or "Information" or "Error or Warning" or "Warning" or "Error" or "Write to Text File" or "OK" or "Close";

    /// <summary>A message box of the program itself: titled with its name alone ("SAFE").</summary>
    public static bool IsProgramBox(string title, CsiProgram program) => string.Equals(title.Trim(), program.Name, StringComparison.OrdinalIgnoreCase)
        // ETABS 23 titles its file errors "Warning" ("Error in performing miOpen", Ahmed's PC 2026-11-26).
        || string.Equals(title.Trim(), "Warning", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The program's word that it could not read a file it was given ("Error decompressing file. May not be a valid
    /// ETABS .EDB file.", SAFE 20 given an .f2k, 2026-11-26; "Error in performing miOpen", ETABS 23 in a box titled
    /// "Warning", 2026-11-26). In the test's own scratch window it is answered OK, so
    /// the call comes back and the step can say why. Never a licence message.
    /// </summary>
    /// <summary>The program's own "Open Model File" box, which the test cancelled: it did not get the file it was given.</summary>
    public static bool AskedForFile(string text) => text.Contains("asked for a file to open", StringComparison.OrdinalIgnoreCase);

    public static bool IsFileRefused(string text) =>
        (text.Contains("Error decompressing file", StringComparison.OrdinalIgnoreCase) || text.Contains("Error in performing miOpen", StringComparison.OrdinalIgnoreCase)
            // ETABS 23 on a line of a text file it cannot read: "Error reading line 348. Line Ignored." (2026-11-26).
            || text.Contains("Line Ignored", StringComparison.OrdinalIgnoreCase)
            // ETABS 23.2 on a whole .e2k it rejects: "Error importing from file. May not be a valid ETABS 23.2.0 text file"
            // (Ahmed's real model in the Engine, 2026-11-27; File.OpenFile still answered 0 and left a blank model).
            || text.Contains("Error importing from file", StringComparison.OrdinalIgnoreCase)
            || text.Contains("not be a valid", StringComparison.OrdinalIgnoreCase)
            // The file picker the test cancelled (IsOpenFileBox): the call that opened it did not get its file.
            || text.Contains("asked for a file to open", StringComparison.OrdinalIgnoreCase))
        && !text.Contains("licen", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// SAP2000's "Maintenance Expiring" reminder ("License Available. Session Created. Maintenance expiring on
    /// 5-Jul-2019."), shown at every start on Ahmed's PC. It says a licence WAS given, so the test answers it itself
    /// (Ahmed, 2026-11-26: "find a way that this maintenance expiring not to wait for me please"): "Do not show this
    /// message until next expiration period", then OK. Any other licence message (none free, an error) is never this.
    /// </summary>
    public static bool IsMaintenanceReminder(string title, IEnumerable<string> words)
    {
        var all = string.Join(" ", words);
        return title.Trim().Equals("Maintenance Expiring", StringComparison.OrdinalIgnoreCase)
            && all.Contains("License Available", StringComparison.OrdinalIgnoreCase) && all.Contains("Maintenance expiring on", StringComparison.OrdinalIgnoreCase)
            && !all.Contains("in use", StringComparison.OrdinalIgnoreCase) && !all.Contains("not available", StringComparison.OrdinalIgnoreCase)
            && !all.Contains("Status ", StringComparison.OrdinalIgnoreCase) && !all.Contains("error", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The choice the test makes on the reminder: not again until the next expiration period.</summary>
    public static bool IsNotUntilNextPeriod(string label) =>
        label.Replace("&", "").Contains("until next expiration period", StringComparison.OrdinalIgnoreCase);

    /// <summary>Answers SAP2000's maintenance reminder in the given processes (the test's own): returns what it answered.</summary>
    public static List<string> AnswerMaintenanceReminder(IEnumerable<int> processIds)
    {
        var answered = new List<string>();
        foreach (var id in processIds)
            foreach (var (window, title) in Of(id))
            {
                if (!IsMaintenanceReminder(title, Words(window)) || Button(window, "OK") is not { } ok || !IsWindowEnabled(ok)) continue;
                IntPtr? later = null;
                EnumChildWindows(window, (child, _) =>
                {
                    var label = new System.Text.StringBuilder(200);
                    if (GetWindowTextW(child, label, label.Capacity) > 0 && IsNotUntilNextPeriod(label.ToString()) && IsWindowVisible(child)) { later = child; return false; }
                    return true;
                }, IntPtr.Zero);
                if (later is { } choice) PostMessageW(choice, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero);
                if (PostMessageW(ok, 0x00F5 /* BM_CLICK */, IntPtr.Zero, IntPtr.Zero))
                    answered.Add(title.Trim() + (later is null ? " (OK)" : " (not until the next expiration period, OK)"));
            }
        return answered;
    }

    public static bool IsStoryPicker(string title) => title.TrimStart().StartsWith("Select Stories for Slab Design", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True for the import log SAP2000 shows when it opens a .s2k it had something to say about ("Access Database Import
    /// Log", with Done). Seen on Ahmed's PC on 2026-11-26: the 0.4.36 run opened the Modeler's cpm-field-test.s2k (1 error,
    /// 13 warnings) and the log waited all night for a person. In the test's own scratch window the test reads its errors
    /// and presses Done.
    /// </summary>
    public static bool IsImportLog(string title)
    {
        var t = title.Trim();
        return t.EndsWith("Import Log", StringComparison.OrdinalIgnoreCase) && (t.Contains("Database", StringComparison.OrdinalIgnoreCase) || t.Contains("Import Log", StringComparison.OrdinalIgnoreCase))
            && !t.Contains("licen", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The errors of an import log's text (not its counts), at most ten. SAP2000 26.3 heads each error with a line of its
    /// own ("*** Error Message 1 ***") and gives the message on the lines after it: the 0.4.65 SAP2000 run kept only ten
    /// such headers, so nobody could tell what the import did not take. A header now carries the lines up to the next
    /// "***" line with it.
    /// </summary>
    public static List<string> ImportErrors(IEnumerable<string> texts)
    {
        var lines = texts.SelectMany(t => t.Split('\n')).Select(l => l.Trim()).ToList();
        var found = new List<string>();
        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            if (System.Text.RegularExpressions.Regex.IsMatch(l, @"^\*+\s*Error Message\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                var body = new List<string>();
                for (var j = i + 1; j < lines.Count && !lines[j].StartsWith("***", StringComparison.Ordinal) && body.Count < 6; j++)
                    if (lines[j].Length > 0) body.Add(lines[j]);
                var said = string.Join(" ", body);
                found.Add(said.Length == 0 ? l : said.Length > 300 ? said[..300] + "..." : said);
                continue;
            }
            if (l.StartsWith("***", StringComparison.Ordinal)) continue;
            if (l.Contains("error", StringComparison.OrdinalIgnoreCase) && !l.StartsWith("Number of errors", StringComparison.OrdinalIgnoreCase)
                && !l.StartsWith("Import Control for Errors", StringComparison.OrdinalIgnoreCase) && !System.Text.RegularExpressions.Regex.IsMatch(l, @"^\d+\s+errors?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                && !l.Equals("Error", StringComparison.OrdinalIgnoreCase) && !l.Equals("Error or Warning", StringComparison.OrdinalIgnoreCase)
                && !found.Any(f => f.Contains(l, StringComparison.Ordinal)))
                found.Add(l);
        }
        return found.Distinct().Take(10).ToList();
    }

    /// <summary>The whole texts of a window's child controls, read with WM_GETTEXT so a long log comes whole.</summary>
    private static List<string> LongWords(IntPtr window)
    {
        var words = new List<string>();
        if (!OperatingSystem.IsWindows()) return words;
        EnumChildWindows(window, (child, _) =>
        {
            var text = new System.Text.StringBuilder(200000);
            if (SendMessageTimeoutW(child, 0x000D /* WM_GETTEXT */, new IntPtr(text.Capacity), text, 2 /* SMTO_ABORTIFHUNG */, 2000, out _) != IntPtr.Zero && text.Length > 0)
                words.Add(text.ToString());
            return true;
        }, IntPtr.Zero);
        return words;
    }

    /// <summary>The label of a button as a person reads it: without the "&amp;" of its access key.</summary>
    public static bool IsButton(string label, string text) => string.Equals(label.Replace("&", "").Trim(), text, StringComparison.OrdinalIgnoreCase);

    /// <summary>The window's own visible button with this text, or null.</summary>
    private static IntPtr? Button(IntPtr window, string text)
    {
        IntPtr? found = null;
        if (!OperatingSystem.IsWindows() || window == IntPtr.Zero) return null;
        EnumChildWindows(window, (child, _) =>
        {
            var label = new System.Text.StringBuilder(64);
            if (GetWindowTextW(child, label, label.Capacity) > 0 && IsButton(label.ToString(), text) && IsWindowVisible(child))
            {
                found = child;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>
    /// True for the one question the test answers itself: the program asking whether it may really close ("Program is
    /// active. Do you really want to close the program?"), which it shows when the test closes its own scratch window
    /// while the program is still busy. Told by the question's own words; a licence message is never this.
    /// </summary>
    public static bool IsCloseQuestion(IEnumerable<string> words) =>
        words.Any(w => w.Contains("Program is active", StringComparison.OrdinalIgnoreCase) && w.Contains("close the program", StringComparison.OrdinalIgnoreCase));

    /// <summary>The words on a window: the texts of its child controls.</summary>
    public static List<string> Words(IntPtr window)
    {
        var words = new List<string>();
        if (!OperatingSystem.IsWindows()) return words;
        EnumChildWindows(window, (child, _) =>
        {
            var text = new System.Text.StringBuilder(600);
            if (GetWindowTextW(child, text, text.Capacity) > 0) words.Add(text.ToString());
            return true;
        }, IntPtr.Zero);
        return words;
    }

    /// <summary>
    /// Answers the "really close the program?" question of the process, as its own buttons do: Yes while the test is
    /// closing its own scratch window, No at any other time (the test goes on in that window). Returns how many were answered.
    /// </summary>
    public static int AnswerCloseQuestion(int processId, bool yes)
    {
        var answered = 0;
        foreach (var (window, _) in Of(processId))
            if (IsCloseQuestion(Words(window)) && PostMessageW(window, 0x0111 /* WM_COMMAND */, new IntPtr(CloseAnswer(yes)), IntPtr.Zero)) answered++;
        return answered;
    }

    /// <summary>The button the test presses on the close question: Yes (6) only while it is closing the window itself, else No (7).</summary>
    public static int CloseAnswer(bool closing) => closing ? 6 : 7;

    /// <summary>What Windows says of a window: " (cannot be clicked: another window of the program holds it)", " (not answering)", or nothing.</summary>
    public static string State(IntPtr window)
    {
        if (!OperatingSystem.IsWindows()) return "";
        var said = new List<string>();
        if (!IsWindowEnabled(window)) said.Add("cannot be clicked: the program has it disabled");
        if (IsHungAppWindow(window)) said.Add("not answering");
        return said.Count == 0 ? "" : " (" + string.Join(", ", said) + ")";
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern int GetClassNameW(IntPtr window, System.Text.StringBuilder name, int most);

    /// <summary>A dialog box (class #32770), such as a message box: never the program's main window, whose title is its name alone while it starts or opens a file.</summary>
    public static bool IsDialog(IntPtr window) { var name = new System.Text.StringBuilder(64); return GetClassNameW(window, name, name.Capacity) > 0 && name.ToString() == "#32770"; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsHungAppWindow(IntPtr window);
    private delegate bool Each(IntPtr window, IntPtr data);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumWindows(Each each, IntPtr data);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr window, Each each, IntPtr data);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr window, System.Text.StringBuilder text, int most);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern IntPtr SendMessageTimeoutW(IntPtr window, uint message, IntPtr w, System.Text.StringBuilder l, uint flags, uint timeout, out IntPtr result);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr window, uint message, IntPtr w, IntPtr l);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] private static extern IntPtr SendMessageTimeoutLength(IntPtr window, uint message, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int command);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr window);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool AttachThreadInput(uint mine, uint its, bool attach);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetCursorPos(out Spot at);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Spot at);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint which);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct Spot { public int X, Y; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }

    /// <summary>Every titled top-level window of one process, shown or hidden (the Engine's program runs hidden).</summary>
    private static List<(IntPtr Window, string Title, bool Visible)> AllOf(int processId)
    {
        var found = new List<(IntPtr, string, bool)>();
        if (processId == 0 || !OperatingSystem.IsWindows()) return found;
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out var owner);
            if (owner != (uint)processId) return true;
            var text = new System.Text.StringBuilder(300);
            if (GetWindowTextW(window, text, text.Capacity) > 0) found.Add((window, text.ToString(), IsWindowVisible(window)));
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>
    /// True for the program's own run window: ETABS 23.2's "Analyzing ( 95%): Case ( 51%) MODAL" (picture "Run Analysis 1
    /// Analyzing window"), and its "Analysis Complete" / "Analysis Incomplete" after; SAP2000's and SAFE's alike. Never
    /// the "Analysis Messages" box, which the run answers itself.
    /// </summary>
    public static bool IsRunWindow(string title)
    {
        var t = title.Trim();
        return !IsAnalysisMessages(t) && (t.StartsWith("Analyzing", StringComparison.OrdinalIgnoreCase) || t.StartsWith("Analysis Monitor", StringComparison.OrdinalIgnoreCase)
            || t.StartsWith("Analysis Complete", StringComparison.OrdinalIgnoreCase) || t.StartsWith("Analysis Incomplete", StringComparison.OrdinalIgnoreCase)
            || t.StartsWith("Designing", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// What the program's run window shows: its title and the lines of its log box (the longest text in it, read to its
    /// end, at most 4 MB). Read whether the window is shown or not. Null when the program has no run window open.
    /// </summary>
    public static (string Title, List<string> Lines)? RunWindow(int processId)
    {
        if (!OperatingSystem.IsWindows()) return null;
        foreach (var (window, title, _) in AllOf(processId))
        {
            if (!IsRunWindow(title)) continue;
            var longest = "";
            EnumChildWindows(window, (child, _) =>
            {
                // Only a multi-line text box is the log: a label or one-line field of the window holds other words
                // (ETABS 23.2's hidden form holds "C:\Safe\MyModel.fdb", which showed as the log on Ahmed's run, 2026-11-28).
                var kind = new System.Text.StringBuilder(128);
                GetClassNameW(child, kind, kind.Capacity);
                if (!IsLogBox(kind.ToString(), GetWindowLongW(child, -16 /* GWL_STYLE */))) return true;
                var text = FullText(child);
                if (text.Length > longest.Length) longest = text;
                return true;
            }, IntPtr.Zero);
            return (title.Trim(), LogLines(longest));
        }
        return null;
    }

    /// <summary>A run window's log box: a multi-line edit or rich-edit control (WinForms names them "WindowsForms10.EDIT..." and "...RichEdit...").</summary>
    public static bool IsLogBox(string className, int style) =>
        (className.Contains("EDIT", StringComparison.OrdinalIgnoreCase) || className.Contains("RichEdit", StringComparison.OrdinalIgnoreCase)) && (style & 0x0004 /* ES_MULTILINE */) != 0;

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetWindowLongW(IntPtr window, int index);

    /// <summary>The lines of a run window's log box, blank lines left out.</summary>
    public static List<string> LogLines(string text) =>
        text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(l => l.TrimEnd()).Where(l => l.Trim().Length > 0).ToList();

    /// <summary>A control's whole text (WM_GETTEXTLENGTH, then WM_GETTEXT of that size), "" when it does not answer within 2 s.</summary>
    private static string FullText(IntPtr child)
    {
        if (SendMessageTimeoutLength(child, 0x000E /* WM_GETTEXTLENGTH */, IntPtr.Zero, IntPtr.Zero, 2 /* SMTO_ABORTIFHUNG */, 2000, out var length) == IntPtr.Zero) return "";
        var n = (int)Math.Min(4_000_000, Math.Max(0, length.ToInt64()));
        if (n == 0) return "";
        var text = new System.Text.StringBuilder(n + 1);
        return SendMessageTimeoutW(child, 0x000D /* WM_GETTEXT */, new IntPtr(n + 1), text, 2, 2000, out _) == IntPtr.Zero ? "" : text.ToString();
    }

    /// <summary>The program's main window: the largest titled top-level window of the process with no owner, shown or hidden (zero when none).</summary>
    public static IntPtr MainWindow(int processId)
    {
        IntPtr main = IntPtr.Zero; long most = -1;
        foreach (var (window, _, _) in AllOf(processId))
            if (GetWindow(window, 4 /* GW_OWNER */) == IntPtr.Zero && GetWindowRect(window, out var r) && (long)(r.Right - r.Left) * (r.Bottom - r.Top) is var area && area > most) { most = area; main = window; }
        return main;
    }

    /// <summary>
    /// Puts the program's main window (the largest top-level window of the process with no owner) and its run window on
    /// the screen and in front, by Windows itself: never through the program's API, which does not answer while the
    /// program is busy in its analysis (Ahmed 2026-11-28: Show program window did nothing during a run). True when shown.
    /// </summary>
    /// <summary>
    /// Minimises the program's main window without taking the focus, the way an engineer's own run sits on the taskbar:
    /// the window stays a shown window (not hidden through the API), so the program builds and runs its analysis model
    /// as in a normal run. False when there is no window.
    /// </summary>
    public static bool Minimise(int processId)
    {
        if (processId == 0 || !OperatingSystem.IsWindows()) return false;
        var main = MainWindow(processId);
        if (main == IntPtr.Zero) return false;
        ShowWindow(main, 7 /* SW_SHOWMINNOACTIVE */);
        return true;
    }

    /// <summary>
    /// Keeps the program's main window up from the taskbar, without the focus, until disposed; it is then minimised again.
    /// Does nothing for a window that is not minimised. ETABS 23.2 answered "Error in performing miOpen" to a file it was
    /// given while minimised, held the model half open and did not come back from later calls (large timed run, 2026-12-24).
    /// </summary>
    public static IDisposable? WhileUp(int processId)
    {
        if (processId == 0 || !OperatingSystem.IsWindows()) return null;
        var main = MainWindow(processId);
        if (main == IntPtr.Zero || !IsIconic(main)) return null;
        // Windows is only asked, never waited for: a half open ETABS that hangs held our own program too (design check, 2026-12-24). // ETABS itself
        ShowWindowAsync(main, 4 /* SW_SHOWNOACTIVATE */);
        for (var i = 0; i < 20 && IsIconic(main); i++) Thread.Sleep(100);
        return new Down(main);
    }

    /// <summary>
    /// Keeps the program's main window up, behind the other windows and without the focus, until disposed: put up when it is minimised, also when it
    /// is minimised later. ETABS 23.2 draws its views when an analysis ends and can't while minimised: once it gave no combination results, once it
    /// stopped at "Error initializing shader" until OK was pressed (Runs at the PC, 2027-01-01). Null when there is no window. The window is only
    /// asked, never waited for, and one that is not minimised is left where it is after the first time.
    /// </summary>
    public static IDisposable? KeepBehind(int processId)
    {
        if (processId == 0 || !OperatingSystem.IsWindows()) return null;
        var main = MainWindow(processId);
        return main == IntPtr.Zero ? null : new Behind(main, processId);
    }

    /// <summary>Gives the focus back to the engineer's window while the program starts and opens its file: its splash, its Start Page and its window came in front one
    /// after the other (fault 13 of the test of 0.5.2, 2027-01-01). Each is put behind the other windows, and none is hidden. <paramref name="its"/> says
    /// whether a process is the one being started.</summary>
    public static IDisposable? KeepFocus(Func<int, bool> its) => OperatingSystem.IsWindows() ? new Behind(its) : null;

    /// <summary>The program the engineer asked to see (<see cref="Bring"/>): it is not put behind again.</summary>
    private static volatile int _brought;

    private static int _picking;

    /// <summary>While a menu of the program is picked its window is left where it is: put behind in the middle of it, the menu closes again and its item is not found (the Run of W78q at the PC, 2027-01-02).</summary>
    public static IDisposable Picking() { Interlocked.Increment(ref _picking); return new Picked(); }

    private sealed class Picked : IDisposable
    {
        private int _done;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) Interlocked.Decrement(ref _picking); }
    }

    private sealed class Behind : IDisposable
    {
        private readonly IntPtr _main;
        private readonly int _process;
        private readonly Func<int, bool> _its;
        private readonly int _most = 10;
        private readonly System.Threading.Timer _look;
        private IntPtr _before;
        private int _put, _busy;
        private long _lastPut;
        private bool _theirs, _went;
        private long _wentAt = long.MinValue;
        private long _restored = long.MinValue;

        public Behind(IntPtr main, int process)
        {
            (_main, _process, _its) = (main, process, of => of == process);
            if (_brought == process) _brought = 0;
            Put();
            _look = new(_ => Look(), null, 250, 250);
        }

        /// <summary>While it starts there is no main window yet, and more windows come up one after the other.</summary>
        public Behind(Func<int, bool> its) { _its = its; _look = new(_ => Look(), null, 100, 250); }

        private void Look()
        {
            if (Interlocked.Exchange(ref _busy, 1) != 0) return;
            try
            {
                // asked each time, so it tells of this quarter of a second only
                if (Goes()) _wentAt = Environment.TickCount64;
                _went = Environment.TickCount64 - _wentAt is >= 0 and < 1500;
                if (Volatile.Read(ref _picking) > 0) return;
                if (_main != IntPtr.Zero && IsIconic(_main)) { Put(); _restored = Environment.TickCount64; }
                var front = GetForegroundWindow();
                if (front == IntPtr.Zero) return;
                // A window of the program itself (a design's own, say) is never the one the engineer works in.
                GetWindowThreadProcessId(front, out var of);
                if (front == _before || front != _main && !_its((int)of)) { _before = front; _theirs = false; return; }
                // ETABS brings itself to the front when its analysis ends and would take the next click or key meant for the window the engineer works in (the Run at
                // the PC, 2027-01-01): it goes behind again and that window is given the focus back. Not when the engineer went to it: asked for it in the Engine, clicked
                // it or the taskbar, or switched by the keys; it is then theirs until they work in another window. A pointer that only moved is no sign: the window
                // comes up full size under it, and stayed in front when the wall design began (the Run of W78r at the PC, 2027-01-02). Ten times in half a minute at
                // most, and ETABS still goes behind when its next design brings it up (52z, 2027-01-01). One put up again after it was minimised
                // comes to the front by itself, maximised and under a pointer nobody moved, and always goes behind (52v, 2027-01-01).
                if (_process != 0 && _brought == _process || _before == IntPtr.Zero || !IsWindowVisible(_before) || IsIconic(_before)) return;
                // a box that asks something while it starts (a licence, say) is the engineer's to answer and stays in front
                if (_main == IntPtr.Zero) { var kind = new System.Text.StringBuilder(64); GetClassNameW(front, kind, kind.Capacity); if (kind.ToString() == "#32770") return; }
                var again = Environment.TickCount64 - _restored is >= 0 and < 3000;
                if (Environment.TickCount64 - _lastPut > 30_000) _put = 0;
                if (!again && (_theirs |= _went)) return;
                if (!again && _put >= _most) return;
                if (!again) { _put++; _lastPut = Environment.TickCount64; }
                if (_main != IntPtr.Zero) Put();
                // SAP2000's splash stands above every other window, also over the Analysis Monitor while that has the focus (the Run of S1 at the PC, 2027-01-02): it goes
                // behind them. Only asked: a program that is busy loading does it when it gets to it, and is not waited for.
                else SetWindowPos(front, 1 /* HWND_BOTTOM */, 0, 0, 0, 0, 0x4213);
                if (SetForegroundWindow(_before) && GetForegroundWindow() == _before) return;
                // Windows refuses it to a program that is not in front, also when it shares the input of the one that is. It takes it when the input of both is
                // shared, the front window's and that of the one to come, and that one is brought up first (tried on the PC, 2 of 2, 2027-01-01).
                uint mine = GetCurrentThreadId(), its = GetWindowThreadProcessId(front, out _), other = GetWindowThreadProcessId(_before, out _);
                bool one = its != mine && AttachThreadInput(mine, its, true), two = other != mine && other != its && AttachThreadInput(mine, other, true);
                try { BringWindowToTop(_before); SetForegroundWindow(_before); }
                finally { if (two) AttachThreadInput(mine, other, false); if (one) AttachThreadInput(mine, its, false); }
            }
            finally { Volatile.Write(ref _busy, 0); }
        }

        /// <summary>Whether the engineer goes to another window just now: a click on the program's or on the taskbar, or a switch by the keys (Alt+Tab, the Windows key).</summary>
        private bool Goes()
        {
            bool clicked = GetAsyncKeyState(1 /* VK_LBUTTON */) != 0, tab = GetAsyncKeyState(9 /* VK_TAB */) != 0;
            bool left = GetAsyncKeyState(0x5B /* VK_LWIN */) != 0, right = GetAsyncKeyState(0x5C /* VK_RWIN */) != 0;
            if (left || right || tab && GetAsyncKeyState(0x12 /* VK_MENU */) != 0) return true;
            if (!clicked || !GetCursorPos(out var at)) return false;
            var on = GetAncestor(WindowFromPoint(at), 2 /* GA_ROOT */);
            if (on == IntPtr.Zero) return false;
            GetWindowThreadProcessId(on, out var process);
            if (_its((int)process)) return true;
            var name = new System.Text.StringBuilder(64);
            GetClassNameW(on, name, name.Capacity);
            return name.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "XamlExplorerHostIslandWindow" or "TaskListThumbnailWnd";
        }

        private void Put()
        {
            if (IsIconic(_main) || !IsWindowVisible(_main)) ShowWindowAsync(_main, 4 /* SW_SHOWNOACTIVATE */);
            SetWindowPos(_main, 1 /* HWND_BOTTOM */, 0, 0, 0, 0, 0x4213 /* SWP_ASYNCWINDOWPOS | NOOWNERZORDER | NOACTIVATE | NOMOVE | NOSIZE */);
        }

        public void Dispose() => _look.Dispose();
    }

    /// <summary>
    /// Makes the program's main window wide enough for its whole main menu, until disposed, without the focus: ETABS's window
    /// stood 582 pixels wide, its menu bar ended at Display, and the shear walls were left without a design since "Design" was
    /// not on it (large timed run, 2026-12-31). Does nothing for a window that is hidden, minimised, maximised or wide enough.
    /// </summary>
    public static IDisposable? WhileWide(int processId)
    {
        if (processId == 0 || !OperatingSystem.IsWindows()) return null;
        var main = MainWindow(processId);
        if (main == IntPtr.Zero || !IsWindowVisible(main) || IsIconic(main) || IsZoomed(main) || !GetWindowRect(main, out var r)) return null;
        var (width, height) = (r.Right - r.Left, r.Bottom - r.Top);
        if (width >= WideEnough) return null;
        // Only asked, never waited for, as WhileUp: no move, no change of order, no focus.
        SetWindowPos(main, IntPtr.Zero, 0, 0, WideEnough, height, 0x4016 /* SWP_ASYNCWINDOWPOS | NOACTIVATE | NOZORDER | NOMOVE */);
        for (var i = 0; i < 20 && GetWindowRect(main, out var now) && now.Right - now.Left <= width; i++) Thread.Sleep(100);
        return new Narrow(main, width, height);
    }

    /// <summary>The width that shows the longest main menu of the three programs on one line, at a screen scale of up to 150%.</summary>
    internal const int WideEnough = 1600;

    private sealed class Narrow(IntPtr main, int width, int height) : IDisposable
    {
        public void Dispose() => SetWindowPos(main, IntPtr.Zero, 0, 0, width, height, 0x4016);
    }

    private sealed class Down(IntPtr main) : IDisposable
    {
        public void Dispose() => ShowWindowAsync(main, 7 /* SW_SHOWMINNOACTIVE */);
    }

    public static bool Bring(int processId)
    {
        if (processId == 0 || !OperatingSystem.IsWindows()) return false;
        _brought = processId;
        var all = AllOf(processId);
        var main = MainWindow(processId);
        if (main == IntPtr.Zero) return false;
        if (!IsWindowVisible(main)) ShowWindow(main, 5 /* SW_SHOW */);
        ShowWindow(main, 9 /* SW_RESTORE */);
        foreach (var (window, title, visible) in all)
            if (window != main && !visible && IsRunWindow(title)) ShowWindow(window, 5 /* SW_SHOW */);
        SetForegroundWindow(main);
        return IsWindowVisible(main);
    }
}

/// <summary>
/// A window of the CSI program that the field test starts for itself, licensed as usual, on a scratch model: never a
/// window the engineer has open. It opens the model file the Modeler wrote, saves it as a scratch model in the test's
/// folder, hands out a link to exactly that window, and closes the window without saving when the test is done.
/// Every call to the window is made on the link's one thread.
/// </summary>
public sealed class ScratchProgram : IScratchWindow
{
    /// <summary>How long the program may take to start before the test gives up on it (a licence message may be waiting).
    /// Six minutes: SAP2000 24 took 192 s to come back from ApplicationStart on Ehab's PC (2026-12-15).</summary>
    public static TimeSpan StartTimeout { get; set; } = TimeSpan.FromMinutes(6);

    /// <summary>How long closing the scratch window may take before the test gives up on it.</summary>
    public static TimeSpan CloseTimeout { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>How long opening the model file, or saving the scratch model, may take.</summary>
    public static TimeSpan FileTimeout { get; set; } = TimeSpan.FromMinutes(3);

    /// <summary>How long a text model file (.e2k, .s2k, .f2k) may take to open: it is imported, not just read.</summary>
    public static TimeSpan TextOpenTimeout { get; set; } = TimeSpan.FromMinutes(10);

    private readonly CsiProgram _program;
    private ComEtabs? _com;
    private dynamic? _app;
    /// <summary>The pipe to a .NET Framework program's scratch window (Windows PowerShell holds it), else null.</summary>
    private ApiPipe? _pipe;
    /// <summary>The window stopped answering: its thread is still waiting on it, so nothing more can be asked of it.</summary>
    private bool _left;
    private bool _closed;
    private Dictionary<string, string> _plugIns = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The settings files whose plug-in list the scratch window had emptied, and that were put back.</summary>
    public IReadOnlyList<string> PlugInListsPutBack { get; private set; } = [];

    public IReadOnlyList<string> PutBackPlugIns()
    {
        if (_plugIns.Count == 0) return PlugInListsPutBack;
        var back = KeptPlugIns.PutBack(_plugIns);
        if (back.Count > 0) PlugInListsPutBack = PlugInListsPutBack.Concat(back).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return PlugInListsPutBack;
    }

    /// <summary>The test is closing its own window: only then is the program's "really close?" question answered.</summary>
    private volatile bool _closing;
    private volatile bool _closeAnswered;
    /// <summary>How often the program asked whether to really close while the test was still working in it, and the test answered No.</summary>
    private int _keptOpen;
    public int KeptOpen => _keptOpen;

    private ScratchProgram(CsiProgram program) => _program = program;
    private bool _asIs;
    private string? _name;

    /// <summary>When this test asked the program to start: a process older than that is never the test's.</summary>
    private DateTime _startedAt;
    private Timer? _watch;
    private readonly List<string> _noticesClosed = [];

    /// <summary>The titles of the windows the scratch program has open now, each with whether it can be clicked and whether it answers.</summary>
    /// A window other than the program's main one also gives its words (what a message box says), so a box that held the
    /// scratch window (ETABS 20 opening a checkpoint, 0.4.53) can be answered by the test next time.
    public IReadOnlyList<string> OpenWindows() =>
        ScratchDialogs.Of(ProcessId).Select(w => w.Title + ScratchDialogs.State(w.Window) + Said(w.Window)).ToList();

    /// <summary>True when one of the program's windows waits for an answer: a message box, or a form that holds the others while no analysis runs. Its drawing bars and
    /// main window alone are no question (the run said in red that ETABS "has written nothing" and listed Draw, Select and Snap, 2027-01-01).</summary>
    public bool Asks() => Asks(ScratchDialogs.Of(ProcessId).Select(w => (Box: ScratchDialogs.IsDialog(w.Window), State: ScratchDialogs.State(w.Window))).ToList(), RunWindow() is not null);

    internal static bool Asks(IReadOnlyList<(bool Box, string State)> open, bool analysing) =>
        open.Any(w => w.Box) || !analysing && open.Any(w => w.State.Contains("cannot be clicked", StringComparison.Ordinal));

    private static string Said(IntPtr window)
    {
        try
        {
            var words = string.Join(" / ", ScratchDialogs.Words(window).Where(x => x.Trim().Length > 0).Take(8));
            return words.Length == 0 ? "" : " saying: " + (words.Length > 300 ? words[..300] + "..." : words);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return ""; }
    }

    public ICsiLink Link { get; private set; } = null!;

    /// <summary>The scratch window's process, 0 when it could not be told apart.</summary>
    public int ProcessId { get; private set; }

    /// <summary>The Modeler's own file (.cpme, .cpms, .cpmf or an old .cpm) of the file this window was given, when it opens a converted copy of it.</summary>
    private string? _modelerFile;

    public string ModelPath { get; private set; } = "";

    /// <summary>The API file the program was reached through.</summary>
    public string ApiFile { get; private set; } = "";

    /// <summary>
    /// Starts the program, opens <paramref name="modelFile"/> and saves it as the scratch model. Each stage is a step
    /// in the report. Null when a stage failed: then nothing else is tried, because a change must never reach a model
    /// that is not the test's.
    /// </summary>
    public static IScratchWindow? Start(CsiProgram program, FieldContext ctx, string modelFile) => Start(program, ctx, modelFile, asIs: false);

    /// <summary>
    /// <paramref name="asIs"/>: the file is the program's own model, saved by an earlier window of this kind with its
    /// analysis (CSI ProMax Engine's design on its own): it is opened under its own name and not saved as a new scratch
    /// model, so its results stay with it.
    /// </summary>
    public static IScratchWindow? Start(CsiProgram program, FieldContext ctx, string modelFile, bool asIs) => Start(program, ctx, modelFile, asIs, null);

    /// <summary>
    /// <paramref name="name"/>: the name the model is saved under in the program (CSI ProMax Engine's runs: the
    /// engineer's own file name with <see cref="RunMark"/>, Ahmed 2026-11-28); null gives a field test's
    /// "cpm-field-test-" name of its own.
    /// </summary>
    public static IScratchWindow? Start(CsiProgram program, FieldContext ctx, string modelFile, bool asIs, string? name)
    {
        // SAP2000 26 refuses every table import (ApplyEditedTables answers 1, with no log, and every load pattern is
        // gone) in a process that has opened an .s2k, even a tiny one, and even after it opens an .sdb again; a new
        // SAP2000 opening the same .sdb takes the same rows (experiment N on Ahmed's PC, 2026-11-26: the 20 table codes
        // of the 0.4.54 field test). So one SAP2000 turns the Modeler's .s2k into a .sdb and closes, and the test
        // works in a second one that opens that .sdb, as an engineer's SAP2000 opening its model file would be.
        // The Modeler's own file beside the text file: the .sdb made from it has none beside it, and its rows (SAP2000's output
        // stations, set by the API) were never put in (0.4.57 full test: "'Frame Output Station Assignments' has no row with 7").
        var modelerFile = ModelerTables.ModelerFileBeside(modelFile);
        string? text = null;
        if (OpensTextInOwnProcess(program, modelFile))
        {
            var first = new ScratchProgram(program) { _pass = $" (turning {Path.GetFileName(modelFile)} into a {ModelExtension(program)} first)" };
            string? converted = null;
            try { if (first.Open(ctx, modelFile, convertOnly: true)) converted = first.ModelPath; }
            finally
            {
                try
                {
                    if (first._app is not null)
                        ctx.Step($"close the {program.Name} that opened {Path.GetFileName(modelFile)} ({program.Name} takes no table import in a process that opened a text file)", () =>
                        {
                            var said = first.Close();
                            FieldContext.Expect(said.Contains("closed without saving", StringComparison.Ordinal) && !said.Contains("yourself", StringComparison.Ordinal), said);
                            return said;
                        });
                }
                finally { first.Dispose(); }
            }
            if (converted is null) return null;
            text = modelFile;
            modelFile = converted;
        }
        var scratch = new ScratchProgram(program) { _asIs = asIs, _modelerFile = modelerFile, _name = name };
        var ok = false;
        try
        {
            ok = scratch.Open(ctx, modelFile);
            scratch.LetFocus();
            if (ok) return scratch;
        }
        finally
        {
            if (!ok)
            {
                // Dispose closes the window when the step could not (the part was given up on meanwhile).
                try { if (scratch._app is not null) CloseStep(ctx, scratch, program); }
                finally { scratch.Dispose(); }
            }
        }
        if (text is not null && !_pinpointing) Pinpoint(ctx, program, text);
        return null;
    }

    /// <summary>True while <see cref="Pinpoint"/> runs: its own opens never pinpoint again.</summary>
    private static volatile bool _pinpointing;

    /// <summary>
    /// The items of the Modeler's .s2k that SAP2000 can save but its next process cannot open again, each tried alone.
    /// 0.4.65 SAP2000 run (Ahmed's PC, 2026-11-27): the .sdb the first SAP2000 saved from the Modeler's .s2k made the
    /// second one show its "Open Model File" box, and the only new content was a beam's partial fixity springs, its
    /// insertion point's Mirror2 and its global joint offsets. Each one is put back alone on a copy without all of them,
    /// so the report names the one SAP2000 cannot reopen.
    /// </summary>
    private static void Pinpoint(FieldContext ctx, CsiProgram program, string s2k)
    {
        string original;
        try { original = File.ReadAllText(s2k); } catch (IOException) { return; }
        var items = ReopenSuspects(original);
        if (items.Count == 0) return;
        var folder = Path.Combine(ctx.Folder, "reopen-check");
        Directory.CreateDirectory(folder);
        var bare = items.Aggregate(original, (t, item) => item.Strip(t));
        var refused = new List<string>();
        _pinpointing = true;
        try
        {
            foreach (var item in items)
            {
                var kept = items.Where(i => i != item).Aggregate(original, (t, i) => i.Strip(t));
                if (kept == bare) continue;
                var file = Path.Combine(folder, "only-" + item.Key + ".s2k");
                File.WriteAllText(file, kept);
                IScratchWindow? window = null;
                try
                {
                    window = Start(program, ctx, file);
                    if (window is null) refused.Add(item.Name);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { refused.Add(item.Name + " (" + ex.Message + ")"); }
                finally
                {
                    if (window is not null) { try { CloseStep(ctx, window, program); } finally { window.Dispose(); } }
                }
            }
        }
        finally { _pinpointing = false; }
        var said = refused.Count > 0
            ? $"{program.Name} saves but cannot open again a model with: {string.Join("; ", refused)} (each tried alone, copies in {folder})"
            : $"{program.Name} opens again a model with each of {string.Join(", ", items.Select(i => i.Name))} alone, so only them together stop it (copies in {folder})";
        ctx.Fail($"which part of the Modeler's {Path.GetExtension(s2k)} {program.Name} cannot open again after saving it", said);
    }

    /// <summary>One item of a .s2k the reopen check puts back alone: a short key, its name for the report, and how to take it out.</summary>
    public sealed record ReopenSuspect(string Key, string Name, Func<string, string> Strip);

    /// <summary>The items <see cref="Pinpoint"/> tries one at a time, those the text has.</summary>
    public static List<ReopenSuspect> ReopenSuspects(string text)
    {
        var all = new List<ReopenSuspect>
        {
            new("partial-fixity", "frame partial fixity springs (FRAME RELEASE ASSIGNMENTS 2 - PARTIAL FIXITY)", t =>
                WithoutTable(t, "FRAME RELEASE ASSIGNMENTS 2 - PARTIAL FIXITY").Replace("PartialFix=Yes", "PartialFix=No", StringComparison.Ordinal)),
            new("mirror", "frame insertion point Mirror2/Mirror3=Yes", t => InTable(t, "FRAME INSERTION POINT ASSIGNMENTS", l =>
                l.Replace("Mirror2=Yes", "Mirror2=No", StringComparison.Ordinal).Replace("Mirror3=Yes", "Mirror3=No", StringComparison.Ordinal))),
            new("joint-offsets", "frame insertion point joint offsets", t => InTable(t, "FRAME INSERTION POINT ASSIGNMENTS", l =>
                System.Text.RegularExpressions.Regex.Replace(l, @"(JtOffset[XYZ][IJ])=\S+", "$1=0").Replace("CoordSys=GLOBAL", "CoordSys=Local", StringComparison.Ordinal))),
        };
        return all.Where(i => i.Strip(text) != text).ToList();
    }

    /// <summary>The text without the named table (its TABLE line and rows, up to the next table or the end).</summary>
    public static string WithoutTable(string text, string table)
    {
        var lines = text.Split('\n');
        var kept = new List<string>();
        var skip = false;
        foreach (var line in lines)
        {
            var t = line.TrimStart();
            if (t.StartsWith("TABLE:", StringComparison.OrdinalIgnoreCase) || t.StartsWith("END TABLE DATA", StringComparison.OrdinalIgnoreCase))
                skip = t.StartsWith("TABLE:", StringComparison.OrdinalIgnoreCase) && t.Contains("\"" + table + "\"", StringComparison.OrdinalIgnoreCase);
            if (!skip) kept.Add(line);
        }
        return string.Join("\n", kept);
    }

    /// <summary>The text with <paramref name="change"/> applied to the rows of the named table only.</summary>
    public static string InTable(string text, string table, Func<string, string> change)
    {
        var lines = text.Split('\n');
        var inside = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var t = lines[i].TrimStart();
            if (t.StartsWith("TABLE:", StringComparison.OrdinalIgnoreCase) || t.StartsWith("END TABLE DATA", StringComparison.OrdinalIgnoreCase))
                inside = t.StartsWith("TABLE:", StringComparison.OrdinalIgnoreCase) && t.Contains("\"" + table + "\"", StringComparison.OrdinalIgnoreCase);
            else if (inside) lines[i] = change(lines[i]);
        }
        return string.Join("\n", lines);
    }

    /// <summary>Closes a scratch window as a step of the report: a window that had to be left open is a failure the tester must see.</summary>
    public static void CloseStep(FieldContext ctx, IScratchWindow window, CsiProgram program) =>
        ctx.Step($"close the scratch {program.Name} window without saving", () =>
        {
            var said = window.Close();
            FieldContext.Expect(said.Contains("closed without saving", StringComparison.Ordinal) && !said.Contains("yourself", StringComparison.Ordinal), said);
            return said;
        });

    /// <summary>
    /// True when the program must open <paramref name="file"/> in a process of its own and work in the model file it
    /// saves from it, in a new process: SAP2000 and a text file (.s2k, .$2k). See <see cref="Start"/>.
    /// </summary>
    public static bool OpensTextInOwnProcess(CsiProgram program, string file) =>
        program.Key == CsiProgram.Sap2000.Key && Path.GetExtension(file).ToLowerInvariant() is ".s2k" or ".$2k";

    /// <summary>
    /// What is said when the program answers non-zero to File.OpenFile: the file by its name, and for the program's own
    /// model file (.sdb, .edb, .fdb) the version its header names. Every refusal used to say "the file the Modeler wrote",
    /// also for an engineer's own .SDB opened as it is, so Ehab's SAP2000 24 report (issue #802, 2026-12-15: FLAT SLAB.SDB,
    /// Elevated Tank.SDB, Flat Slab Mahmoud Elazab.sdb, "it answered 1") could not tell which file was refused, or why.
    /// </summary>
    internal static string OpenRefused(CsiProgram program, string modelFile, int answer)
    {
        var file = Path.GetFileName(modelFile);
        var own = string.Equals(Path.GetExtension(modelFile), ModelExtension(program), StringComparison.OrdinalIgnoreCase);
        var saved = own ? RealModelField.SavedBy(modelFile) : null;
        return own
            ? $"{program.Name} could not open {file} (it answered {answer}); its header says {(saved is null ? "no version" : $"{program.Name} {saved}")} saved it."
            : $"{program.Name} could not open the file the Modeler wrote, {file} (it answered {answer}).";
    }

    /// <summary>Said after the names of the steps of the window that only turns a text file into a model file.</summary>
    private string _pass = "";

    /// <summary>The version this window was started in, when the Engine's Run chose one (CsiInstalls.Chosen).</summary>
    private CsiInstall? _install;

    private bool Open(FieldContext ctx, string modelFile, bool convertOnly = false)
    {
        var name = _program.Name;
        Assembly? loaded = null;
        if (ctx.Step($"find {name}'s API file", () =>
        {
            // The version the Engine's Run chose (CsiInstalls), with its own API file; else the program as its API finds it.
            _install = CsiInstalls.Chosen(_program);
            ApiFile = _install?.ApiFile ?? EtabsApi.FindApiFile(_program);
            FieldContext.Expect(File.Exists(ApiFile), $"{name} is not installed on this PC, or its API file was not found ({ApiFile}).");
            loaded = EtabsApi.Load(ApiFile);
            return $"{ApiFile}: {loaded.FullName}";
        }) is null || loaded is not { } api) return false;

        // SAFE 20 and 21 (on the .NET Framework) open only their own .fdb through the API: given the Modeler's .f2k,
        // SAFE 20 showed "Error decompressing file. May not be a valid ETABS .EDB file." and waited for a person
        // (tester's PC, 0.4.47, 2026-11-26). Such a program starts a blank model instead, and the test builds the
        // Modeler's model in it through the API (F2kRebuild), so the editing tools are still tried (Ahmed, 2026-11-26).
        var build = !OpensThroughApi(_program, modelFile, EtabsApi.RunsOnFramework(ApiFile));
        if (build && !BuildsThroughApi(_program, modelFile))
        {
            ctx.Fail($"start a second {name} window", $"{name} on this PC ({Path.GetFileName(Path.GetDirectoryName(ApiFile)) ?? name}) opens only its own {ModelExtension(_program)} files through its API, " +
                $"and the Modeler writes {Path.GetExtension(modelFile)}. To check the Modeler's file by hand: in {name}, File > Import, pick {Path.GetFileName(modelFile)} from the zip. The test has no way yet to build this file through the API.");
            return false;
        }

        // One start of a program at a time over all CSI ProMax windows of this PC (2027-01-02): the new process is told from the
        // ones before it, so two starts at once could each take the other's for its own, and end it.
        var oneStart = CsiProMax.Host.EngineWindows.Turn("start-" + _program.ProcessName, StartTimeout + TimeSpan.FromMinutes(1));
        if (!oneStart.Got) { oneStart.Dispose(); ctx.Fail($"start a second {name} window", $"another CSI ProMax window is still starting {name}. Try again when it is done."); return false; }

        // The program's plug-in lists as they are before the scratch window: put back when it has closed (KeptPlugIns).
        _plugIns = KeptPlugIns.Take(_program);
        var before = Process.GetProcessesByName(_program.ProcessName).Select(p => p.Id).ToHashSet();
        _startedAt = DateTime.Now;
        var com = _com = new ComEtabs(_program, () =>
        {
            var ns = EtabsApi.NamespaceOf(ApiFile);
            dynamic started;
            if (EtabsApi.RunsOnFramework(ApiFile))
            {
                // ETABS 21, SAP2000 25, SAFE 21 and older: their Helper starts the program through .NET Remoting, which
                // .NET 8 does not have ("gave no application object" for SAFE 20, ETABS 20 and SAP2000 24, 2026-11-26).
                // Windows PowerShell starts it with the same Helper, and the calls go over the plug-in's pipe.
                try { _pipe = ApiPipe.ToPowerShell(_program, ApiFile, "start", null, _install?.Exe); }
                catch (TargetInvocationException ex) when (ex.InnerException is { } inner) { throw new EtabsException($"{name} could not be started ({inner.GetType().Name}: {inner.Message})."); }
                started = _pipe.Root();
            }
            else
            {
                var helper = Activator.CreateInstance(api.GetType(ns + ".Helper", true)!)!;
                object app;
                try
                {
                    // A chosen version starts from its own program file: the ProgID starts only the version registered last.
                    var cHelper = api.GetType(ns + ".cHelper", true)!;
                    app = (_install is { } chosen
                        ? cHelper.GetMethod("CreateObject", [typeof(string)])!.Invoke(helper, [chosen.Exe])
                        : cHelper.GetMethod("CreateObjectProgID")!.Invoke(helper, [_program.ProgId]))
                        ?? throw new EtabsException($"{name} gave no application object.");
                }
                catch (TargetInvocationException ex) when (ex.InnerException is { } inner) { throw new EtabsException($"{name} could not be started ({inner.GetType().Name}: {inner.Message})."); }
                started = new EtabsApi(app, api.GetType(ns + ".cOAPI", true)!);
            }
            _app = started;
            var answer = Convert.ToInt32(started.ApplicationStart());
            if (answer != 0) throw new EtabsException($"{name} refused to start (it answered {answer}).");
            return started.SapModel;
        });
        var begun = ctx.Step($"start a second {name} window{_pass}", () =>
        {
            // While it starts, the maintenance reminder of a new process of this program (the test's own) is answered.
            var known = new System.Collections.Concurrent.ConcurrentDictionary<int, bool>();
            _focus = ScratchDialogs.KeepFocus(id => !_shownByUser && known.GetOrAdd(id, of => !before.Contains(of) && IsProgram(of)));
            using var starting = new Timer(_ =>
            {
                try
                {
                    var fresh = Process.GetProcessesByName(_program.ProcessName).Select(p => p.Id).Where(id => !before.Contains(id)).ToList();
                    var said = ScratchDialogs.AnswerMaintenanceReminder(fresh);
                    if (said.Count > 0) lock (_noticesClosed) _noticesClosed.AddRange(said);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { /* the next look tries again */ }
            }, null, 1000, 1000);
            try
            {
                Ask(StartTimeout, "start", _ => null,
                    $"{name} did not start within {StartTimeout.TotalMinutes:0} minutes. A licence or start-up message may be waiting in its window: answer it yourself, close that window, and run the field test again.");
            }
            catch (EtabsException ex)
            {
                // A start that never answered left its process running with no one to close it: SAP2000 24 stayed at
                // "(Untitled)" each time, and nine were left open after one run (0.4.114 report gap S5, Ehab 2026-12-13).
                // Only the test's own new processes are ended, by the same rule as a window the test leaves (MayEnd).
                throw new EtabsException(ex.Message + EndUnansweredStart(before));
            }
            var mine = Process.GetProcessesByName(_program.ProcessName).Select(p => p.Id).Where(id => !before.Contains(id)).ToList();
            ProcessId = mine.Count == 1 ? mine[0] : 0;
            if (ProcessId != 0) com.Known = ProcessId;
            if (ProcessId != 0) Remember(ProcessId);
            if (ProcessId != 0) FailurePictures.StartedProcess(ProcessId);
            // From here to the window's end, an "analysis complete" notice of this process is closed as it appears.
            if (ProcessId != 0) _watch = new Timer(_ => { try { lock (_noticesClosed) _noticesClosed.AddRange(ScratchDialogs.CloseNotices(ProcessId, _program)); var closing = _closing; if (ScratchDialogs.AnswerCloseQuestion(ProcessId, closing) > 0) { if (closing) _closeAnswered = true; else Interlocked.Increment(ref _keptOpen); } } catch (Exception ex) when (ex is not OutOfMemoryException) { /* the next look tries again */ } }, null, 1000, 1000);
            return mine.Count == 1 ? $"{name} process {ProcessId}, through {Path.GetFileName(ApiFile)}"
                : $"{name} started through {Path.GetFileName(ApiFile)}; its process could not be told apart ({mine.Count} new {name} processes)";
        });
        oneStart.Dispose();
        if (begun is null) return false;

        // A name of this run's own: two tests on one PC (it happened) must never take each other's window for theirs.
        var target = _asIs ? Path.GetFullPath(modelFile) : Path.Combine(ctx.Folder, (_name ?? ScratchName()) + ModelExtension(_program));
        var text = build ? File.ReadAllText(modelFile) : "";
        bool Blank(string why) => ctx.Step($"start a blank model in it ({why})", StartBlank) is not null;
        string StartBlank()
            {
                var units = F2kRebuild.UnitsOf(text);
                // The story at the file's own level: SAFE 22.7 refused every floor of the Modeler's file (at 3.2 m) in a
                // blank model whose story was at 3 m (tester's SAFE-only run, 0.4.66).
                var height = F2kRebuild.StoryHeightOf(text);
                Ask(FileTimeout, "start a blank model", m =>
                {
                    object model = m;
                    ApiCall.Must(model, "InitializeNewModel", CsiTools.D(("Units", units)), "start a new model");
                    var made = ApiCall.First(model, ["File.NewBlank", "File.NewGridOnly"], CsiTools.D(("NumberStorys", 1), ("TypicalStoryHeight", height), ("BottomStoryHeight", height), ("NumberLinesX", 2), ("NumberLinesY", 2), ("SpacingX", 6), ("SpacingY", 6)), "start a blank model");
                    BlankUnits = UnitsAsFile(model, units);
                    return made;
                }, $"{name} did not finish starting a blank model within {FileTimeout.TotalMinutes:0} minutes. A message may be waiting in its window.");
                // NewBlank takes no story height in SAFE: the one story is moved to the file's level when it is not there.
                var level = F2kRebuild.FloorLevelOf(text);
                var stories = level is null ? "" : Convert.ToString(Ask(FileTimeout, "put the story at the file's level", m => SafeStory.AtLevel(m, level.Value, height) + (_program.Key == CsiProgram.Safe.Key ? SafeStory.Datum(m, level.Value) : ""),
                    $"{name} did not answer within {FileTimeout.TotalMinutes:0} minutes. A message may be waiting in its window.")) ?? "";
                return $"blank, in {ComEtabs.UnitNames[units - 1]}{BlankUnits}, {stories}";
            }
        if (build && !Blank($"{name} on this PC opens only {ModelExtension(_program)} files through its API, so the Modeler's {Path.GetExtension(modelFile)} is built in it instead")) return false;
        var openedEmpty = false;
        if (!build && ctx.Step($"open {Path.GetFileName(modelFile)} in it{_pass}", () =>
        {
            // A missing file makes the program ask for one in its own file box and wait there (SAP2000, 0.4.57 full test).
            if (!File.Exists(modelFile)) throw new EtabsException($"{Path.GetFileName(modelFile)} is not there ({modelFile}), so it is not given to {name}.");
            // The program that saved it may still hold it for a moment (0.4.60 full test: the second SAP2000 asked for a file
            // to open, for the .sdb the first had just written): it is opened only once no one holds it, at most 60 s.
            ScratchDialogs.WaitUntilFree(modelFile, TimeSpan.FromSeconds(60));
            // A text file is imported, which takes an older program on a slow PC longer than its own file (SAP2000 24 had not
            // finished the Modeler's .s2k after 3 minutes, colleague's run 2026-12-05, its start alone took 162 s).
            var openLimit = string.Equals(Path.GetExtension(modelFile), ModelExtension(_program), StringComparison.OrdinalIgnoreCase) || FileTimeout >= TextOpenTimeout ? FileTimeout : TextOpenTimeout;
            var answer = Convert.ToInt32(Ask(openLimit, "open the file", m => m.File.OpenFile(Path.GetFullPath(modelFile)),
                $"{name} did not finish opening the file within {openLimit.TotalMinutes:0} minutes. A message may be waiting in its window."));
            // The .sdb the first SAP2000 saved from the Modeler's .s2k may still be held for a moment after that SAP2000
            // closed (0.4.57 candidate run, 2026-11-26: answer 1 once, the run before took it): it is tried again.
            for (var again = 0; answer != 0 && again < 3 && string.Equals(Path.GetExtension(modelFile), ModelExtension(_program), StringComparison.OrdinalIgnoreCase); again++)
            {
                Thread.Sleep(TimeSpan.FromSeconds(5));
                answer = Convert.ToInt32(Ask(FileTimeout, "open the file", m => m.File.OpenFile(Path.GetFullPath(modelFile)),
                    $"{name} did not finish opening the file within {FileTimeout.TotalMinutes:0} minutes. A message may be waiting in its window."));
            }
            string[] refused;
            lock (_noticesClosed) refused = _noticesClosed.Where(n => ScratchDialogs.IsFileRefused(n)).ToArray();
            // ETABS 23.2 answered 0 and asked for a file in its own "Open Model File" box, or held "(Untitled)", for an
            // .EDB that was there, just after the program before it had closed with it (0.4.68 full test: the Engine's
            // second run on the analysed model, and the hidden copy of the pack). The file is given again, up to 3 times.
            for (var again = 0; again < 3 && answer == 0 && File.Exists(modelFile) && (refused.Any(ScratchDialogs.AskedForFile) || !Holds(modelFile) && !BuildsThroughApi(_program, modelFile)); again++)
            {
                Thread.Sleep(TimeSpan.FromSeconds(10));
                lock (_noticesClosed) _noticesClosed.RemoveAll(ScratchDialogs.AskedForFile);
                ScratchDialogs.WaitUntilFree(modelFile, TimeSpan.FromSeconds(60));
                answer = Convert.ToInt32(Ask(FileTimeout, "open the file again", m => m.File.OpenFile(Path.GetFullPath(modelFile)),
                    $"{name} did not finish opening the file within {FileTimeout.TotalMinutes:0} minutes. A message may be waiting in its window."));
                Thread.Sleep(TimeSpan.FromSeconds(2));
                lock (_noticesClosed) refused = _noticesClosed.Where(n => ScratchDialogs.IsFileRefused(n)).ToArray();
            }
            if (answer == 0 && refused.Length == 0 && !Holds(modelFile))
            {
                // SAFE 22.7 answered 0 to the Modeler's .f2k and held '(Untitled)' (tester's SAFE-only run, 0.4.71): its
                // File.OpenFile takes no .f2k, as SAFE 23.1's holds an empty model. A file the test can build is built.
                if (BuildsThroughApi(_program, modelFile))
                {
                    openedEmpty = true;
                    return $"{name} answered that it opened it, but holds '{Path.GetFileName(OpenFileName())}': the model is built through {name}'s tables instead";
                }
                throw new EtabsException($"{name} answered that it opened {Path.GetFileName(modelFile)}, but it holds '{Path.GetFileName(OpenFileName())}' (3 more tries).");
            }
            if (answer != 0 || refused.Length > 0)
                throw new EtabsException(OpenRefused(_program, modelFile, answer) + (refused.Length > 0 ? $" It said: {string.Join(" | ", refused)}; the test pressed OK." : ""));
            Ask(FileTimeout, "use the model's own units", m => { CsiProMax.Assistant.Etabs.EditableTables.PresentAsDatabase(m); return 0; }, $"{name} did not answer within {FileTimeout.TotalMinutes:0} minutes.");
            // ETABS 23.2 answered 0 to an .e2k it rejected ("Error importing from file. May not be a valid ETABS 23.2.0 text
            // file") and held its blank default model; the Engine then saved and ran that (Ahmed's real model, 2026-11-27).
            // A text file whose objects did not come in stops here, with the program's own words, never runs on a blank model.
            if (!BuildsThroughApi(_program, modelFile) && TextObjectCount(_program, modelFile) is var expected and > 0)
            {
                var held = Convert.ToInt32(Ask(FileTimeout, "count the objects", m => Count(m, "AreaObj.Count") + Count(m, "FrameObj.Count"), $"{name} did not answer within {FileTimeout.TotalMinutes:0} minutes."));
                if (held == 0)
                {
                    lock (_noticesClosed) refused = _noticesClosed.Where(n => ScratchDialogs.IsFileRefused(n)).ToArray();
                    throw new EtabsException(ImportRejected(name, Path.GetFileName(modelFile), expected, refused));
                }
            }
            // SAFE 23.1 answered 0 to the Modeler's .f2k and held a new default model, with none of the file's slabs,
            // beams or strips (tester's PC, 0.4.56, 2026-11-26). A file the test can build is then built instead.
            if (BuildsThroughApi(_program, modelFile))
            {
                var held = Convert.ToInt32(Ask(FileTimeout, "count the objects", m => Count(m, "AreaObj.Count") + Count(m, "FrameObj.Count"), $"{name} did not answer within {FileTimeout.TotalMinutes:0} minutes."));
                openedEmpty = OpenedEmpty(File.ReadAllText(modelFile), held);
                if (openedEmpty) return $"{name} answered that it opened it, but holds none of its objects: the model is built through the API instead";
            }
            return "opened";
        }) is null) return false;
        if (openedEmpty)
        {
            build = true;
            text = File.ReadAllText(modelFile);
            // Why: the same file in other forms, and SAFE's own export as the control. SAFE 23.1 held nothing of its own
            // export either (tester's SAFE-only run, 0.4.68): its File.OpenFile takes no .f2k, and an engineer's
            // File > Import is what the tables step below does. Only a SAFE that opens its own export and not the
            // Modeler's says the Modeler's file is at fault.
            var probe = _program.Key == CsiProgram.Safe.Key
                ? ctx.Step($"find which .f2k {name} opens through its API (the Modeler's in other forms, and {name}'s own export)", () => Probe(ctx, name, text)) as string
                : null;
            if (probe is not null && ProbeControlEmpty(probe))
                ctx.Step($"{name}'s File.OpenFile takes no .f2k (its own export came in empty too), so the Modeler's file goes in through {name}'s tables, as File > Import does", () => probe);
            else
                ctx.Fail($"{name} opens the Modeler's {Path.GetExtension(modelFile)} with all its objects",
                    $"{name} answered that it opened {Path.GetFileName(modelFile)}, but it holds none of the file's {F2kRebuild.ObjectCount(text)} beams, columns, walls and floors" +
                    (probe is null ? "" : $", while it opens its own export: {probe}") + ". The rest of the test builds the model in a blank model instead.");
            if (!Blank($"{name} opened the Modeler's {Path.GetExtension(modelFile)} as an empty model, so the model is built in it instead")) return false;
        }

        if (!_asIs && ctx.Step($"save it as the scratch model{_pass}", () =>
        {
            var answer = Convert.ToInt32(Ask(FileTimeout, "save the scratch model", m => m.File.Save(target),
                $"{name} did not finish saving the scratch model within {FileTimeout.TotalMinutes:0} minutes. A message may be waiting in its window."));
            if (answer != 0) throw new EtabsException($"{name} could not save the scratch model (it answered {answer}).");
            return target;
        }) is null) return false;
        ModelPath = target;
        if (convertOnly) return true;

        // What the link reads is checked against the scratch file before any change is made through it.
        if (ctx.Step("the link reads the scratch model, and no other", () =>
        {
            var link = ProgramTools.Live(com);
            var file = link.Info().File;
            // A hidden copy's .EDB that ETABS 23.2 said it opened was "(Untitled)" here (0.4.68 and 0.4.73 full tests, the
            // pack's hidden copy and the Viewer's): the file is given to it again, as a person would open it again.
            var again = 0;
            for (; again < 2 && !SameName(file, target) && File.Exists(target); again++)
            {
                Thread.Sleep(TimeSpan.FromSeconds(10));
                ScratchDialogs.WaitUntilFree(target, TimeSpan.FromSeconds(60));
                Ask(FileTimeout, "open the file again", m => m.File.OpenFile(Path.GetFullPath(target)),
                    $"{name} did not finish opening the file within {FileTimeout.TotalMinutes:0} minutes. A message may be waiting in its window.");
                file = link.Info().File;
            }
            FieldContext.Expect(SameName(file, target), $"the window that answered has '{Path.GetFileName(file)}' open, not the scratch model, so the test stops here" + (again > 0 ? $" ({again} more opens of {Path.GetFileName(target)} did not change it)." : "."));
            Link = link;
            return Path.GetFileName(file) + (again > 0 ? $" (after {again} more open{(again > 1 ? "s" : "")})" : "");
        }) is null) return false;

        // The Modeler's table data (material damping, notes, time dependence, ...) goes into ETABS through its tables, as
        // open_model does for a Modeler .e2k, and the model is saved again.
        if (!build && !_asIs && (_program.Key == CsiProgram.Etabs.Key || _program.Key == CsiProgram.Sap2000.Key) && (_modelerFile ?? ModelerTables.ModelerFileBeside(modelFile)) is { } cpm
            && ModelerTables.HasRows(cpm, _program)
            && ctx.Step($"put the Modeler's data that {name}'s file has no place for in through {name}'s tables and API", () =>
            {
                var (done, refused) = ModelerTables.Apply(Link, cpm);
                var answer = Convert.ToInt32(Ask(FileTimeout, "save the scratch model", m => m.File.Save(target),
                    $"{name} did not finish saving the scratch model within {FileTimeout.TotalMinutes:0} minutes. A message may be waiting in its window."));
                // ETABS takes no slab rebar object through its tables. It was put down to the Plus licence, but ETABS
                // Ultimate C 20.0.0 refuses them the same way (Ehab's PC, 2026-12-14), so the licence is named only when
                // the program says it is a Plus one; otherwise it is a step of its own that fails, with what is known.
                var edition = refused.Where(r => r.Contains(Tools.SlabTables.RebarRefused, StringComparison.Ordinal)).ToList();
                if (edition.Count > 0)
                {
                    refused = refused.Except(edition).ToList();
                    var level = LicenceLevel(Link);
                    var step = $"{name} takes the Modeler's slab rebar objects";
                    if (SlabRebarLicenceReason(name, level, edition.Count) is { } licence) ctx.Skip(step, licence);
                    else ctx.Step(step, () => throw new FieldCheckException($"{name} ({(level.Length > 0 ? level : "licence level not given")}) refused all {edition.Count}: {Tools.SlabTables.RebarRefused}"));
                }
                FieldContext.Expect(refused.Count == 0, "refused: " + string.Join(" | ", refused));
                return string.Join("; ", done);
            }) is null && _left) return false;

        // The Modeler's model, built in the blank model through the API, and saved: what the program's part then checks.
        List<string> refusedFloors = [];
        List<string> restMissing = [];
        if (build && ctx.Step($"build the Modeler's model from {Path.GetFileName(modelFile)} in it through the API", () =>
        {
            // First as SAFE's own File > Import does it, table by table; the object calls only when that brought nothing in.
            JsonNode built;
            JsonObject? tables = null;
            try { tables = F2kRebuild.ImportTables(Link, text); }
            catch (EtabsException ex) { tables = new JsonObject { ["error"] = ex.Message }; }
            var held = Convert.ToInt32(Ask(FileTimeout, "count the objects", m => Count(m, "AreaObj.Count") + Count(m, "FrameObj.Count"), $"{name} did not answer within {FileTimeout.TotalMinutes:0} minutes."));
            var wanted = F2kRebuild.ObjectCount(text);
            if (TablesBroughtAll(held, wanted)) built = new JsonObject { ["through"] = $"{name}'s tables (as File > Import)", ["objects"] = held, ["import"] = tables };
            else
            {
                // Some of the file's objects came in and some did not (SAFE 23.1 on 0.4.69: the columns, no floor or beam):
                // the object calls start again on a blank model, so nothing is there twice.
                string again = "";
                if (held > 0) again = StartBlank();
                if (tables is not null) { tables["objects"] = held; tables["of_the_file"] = wanted; if (again.Length > 0) tables["started_again"] = again; }
                try { built = F2kRebuild.Build(Link, text); }
                catch (EtabsException ex) { throw new EtabsException($"{ex.Message} Before that, {name}'s tables did not bring in every object: {F2kRebuild.ImportVerdict(tables)}"); }
                if (built is JsonObject o)
                {
                    o["tables_first"] = tables;
                    // The file's other tables (grids, load cases, options, preferences, assignments, joint loads) go in
                    // after the API build, one at a time: built through the API alone they were all lost with no word
                    // (Ehab's SAFE 20.1 field test, 0.4.109, 2026-12-05: Bounding Plane came back No). What does not go
                    // in is a FAIL step of its own below, by name.
                    JsonObject rest;
                    try { rest = F2kRebuild.ImportRest(Link, text); }
                    catch (EtabsException ex) { rest = new JsonObject { ["error"] = ex.Message }; }
                    o["other_tables"] = rest;
                    restMissing = RestMissing(rest);
                }
            }
            // Floors the program refused no longer end the build (the colleague's SAFE 22.7/23.1 field test, 0.4.110,
            // 2026-12-05: one refused floor left no scratch model, so no one-change save and no reference data came
            // back). What went in stays and is saved; the refusals are a FAIL step of their own below, and the model as
            // the program holds it is saved with its own text export, so the next zip shows why.
            if (built is JsonObject b && b["refused_floors"] is JsonArray r && r.Count > 0)
            {
                refusedFloors = r.Select(x => x?.ToString() ?? "").ToList();
                b["floors_refused_capture"] = FloorsRefusedCapture(ctx, name, refusedFloors);
            }
            ctx.Facts["safe.built"] = 1;
            // Saved in the file's units, so the model keeps the engineer's (Program Control CurrUnits, SAFE 20.1, 0.4.76).
            var answer = Convert.ToInt32(Ask(FileTimeout, "save the scratch model", m => { UnitsAsFile((object)m, F2kRebuild.UnitsOf(text)); return m.File.Save(target); },
                $"{name} did not finish saving the scratch model within {FileTimeout.TotalMinutes:0} minutes. A message may be waiting in its window."));
            if (answer != 0) throw new EtabsException($"{name} could not save the scratch model after building it (it answered {answer}).");
            return built;
        }) is null) return false;

        // The floors the program refused, failed on their own: the build step above passed for what went in, and every
        // step after it still runs on that model (colleague's SAFE field test, 0.4.110, 2026-12-05).
        if (refusedFloors.Count > 0)
            ctx.Fail($"{FloorsStep} {Path.GetFileName(modelFile)} goes in through the API",
                $"{name} refused {refusedFloors.Count} floor(s); the rest of the model was built and saved, and the model as it stood is in "
                + $"{ProgramFileSamples.FolderName}\\...\\{ModellingCaptures.EditsFolder}\\{FloorsRefusedFolder}: " + string.Join(" | ", refusedFloors.Take(6))
                + (refusedFloors.Count > 6 ? $" | and {refusedFloors.Count - 6} more" : ""));

        if (restMissing.Count > 0)
            ctx.Fail($"{RestStep} {Path.GetFileName(modelFile)} go in after the API build",
                $"{name} did not take {restMissing.Count} of them; the rest of the model was built and saved: " + string.Join(" | ", restMissing.Take(8))
                + (restMissing.Count > 8 ? $" | and {restMissing.Count - 8} more" : ""));

        // SAFE's API reads design strips and has no call to draw them: they go in through its strip table. A strip
        // table SAFE does not take fails this step only; the rest of SAFE's part still runs on the model built above.
        if (build && ctx.Step($"put the Modeler's design strips in through {name}'s table '{F2kRebuild.StripTable}' (its API cannot draw strips)", () =>
        {
            var strips = F2kRebuild.BuildStrips(Link, text);
            ctx.Facts["safe.strips_built"] = strips;
            // Saved in the file's units here too: the strips go in through the tables, which may leave other present units
            // (SAFE 20.1, the colleague's 2026-12-05 run: the engineer's "lb, in, F" came back "kip, in, F" in Program Control).
            var answer = Convert.ToInt32(Ask(FileTimeout, "save the scratch model", m => { UnitsAsFile((object)m, F2kRebuild.UnitsOf(text)); return m.File.Save(target); },
                $"{name} did not finish saving the scratch model within {FileTimeout.TotalMinutes:0} minutes. A message may be waiting in its window."));
            if (answer != 0) throw new EtabsException($"{name} could not save the scratch model after the strips (it answered {answer}).");
            return $"{name} lists {strips} design strips";
        }) is null && _left) return false;

        // What SAFE's own model held that its .f2k does not carry (ProgramCarry, measured when the model came from SAFE)
        // goes back in through SAFE's tables, as it does for ETABS and SAP2000 (ModelerTables.Apply). SAFE never had this
        // step: Ehab's SAFE 20.1 field test (0.4.109, 2026-12-05) said "4 difference(s) after putting back 1 row(s) of 1
        // table(s)", and the row had never been put (Miscellaneous Options' Bounding Plane, Program Control's units).
        if (!_asIs && PutsCarriedRows(_program, build) && (_modelerFile ?? ModelerTables.ModelerFileBeside(modelFile)) is { } safeCpm
            && CarriedModel(safeCpm, _program) is { } carriedModel
            && ctx.Step($"{CarryStep} {name}'s own model held that {Path.GetFileName(modelFile)} does not carry, through {name}'s tables", () =>
            {
                var (done, refused) = ProgramCarry.Apply(Link, carriedModel);
                var answer = Convert.ToInt32(Ask(FileTimeout, "save the scratch model", m => { if (build) UnitsAsFile((object)m, F2kRebuild.UnitsOf(text)); return m.File.Save(target); },
                    $"{name} did not finish saving the scratch model within {FileTimeout.TotalMinutes:0} minutes. A message may be waiting in its window."));
                if (answer != 0) throw new EtabsException($"{name} could not save the scratch model after putting the rows back (it answered {answer}).");
                FieldContext.Expect(refused.Count == 0, "refused: " + string.Join(" | ", refused));
                return string.Join("; ", done);
            }) is null && _left) return false;

        // The way the Tools menu reaches a window: by its process id. Checked here, not relied on.
        if (ProcessId != 0)
            ctx.Step($"reach the scratch window by its process id, as the Tools menu does", () =>
            {
                using var byProcess = new ComEtabs(ProcessId, _program);
                var file = byProcess.Info().File;
                FieldContext.Expect(SameName(file, target), $"process {ProcessId} answered with '{Path.GetFileName(file)}', not the scratch model.");
                return $"process {ProcessId} answers with {Path.GetFileName(file)}";
            });
        else ctx.Skip("reach the scratch window by its process id, as the Tools menu does", "its process could not be told apart from the other windows of the program");
        return true;
    }

    /// <summary>The start of the FAIL step for the file's other tables that did not go in after the API build.</summary>
    internal const string RestStep = "the other tables of";
    /// <summary>The start of the step that puts back what the program's own model held that its text file does not carry.</summary>
    internal const string CarryStep = "put back what";
    /// <summary>The start of the FAIL step for floors the program refused.</summary>
    internal const string FloorsStep = "every floor of";

    /// <summary>
    /// The steps whose failure leaves the program's model short of the model given to it: floors refused, the file's
    /// other tables or its strips not taken, carried rows refused. An Engine run names them in its lines and notice
    /// (Ehab 2026-12-07: a run went on with them said nowhere but in the field test's steps).
    /// </summary>
    internal static bool LeavesModelShort(string step) =>
        step.StartsWith(FloorsStep + " ", StringComparison.Ordinal) || step.StartsWith(RestStep + " ", StringComparison.Ordinal)
        || step.StartsWith(CarryStep + " ", StringComparison.Ordinal) || step.StartsWith("put the Modeler's design strips in", StringComparison.Ordinal)
        || step.StartsWith("put the Modeler's data that", StringComparison.Ordinal);

    /// <summary>True when this window puts the carried rows back itself: SAFE, whose file is always built or opened as
    /// text. ETABS and SAP2000 put them with the Modeler's table rows (ModelerTables.Apply).</summary>
    internal static bool PutsCarriedRows(CsiProgram program, bool build) => program.Key == CsiProgram.Safe.Key;

    /// <summary>The Modeler's model at <paramref name="cpm"/> when it has rows carried for <paramref name="program"/>; else null.</summary>
    private static CsiProMax.Model.StructuralModel? CarriedModel(string cpm, CsiProgram program)
    {
        try { var model = ModelFile.Load(cpm); return ProgramCarry.Has(model, program) ? model : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException) { return null; }
    }

    /// <summary>What of the file's other tables did not go in (<see cref="F2kRebuild.ImportRest"/>'s answer): refused,
    /// not taken, or the whole step's error.</summary>
    internal static List<string> RestMissing(JsonObject rest)
    {
        var said = new List<string>();
        if (rest["error"]?.ToString() is { Length: > 0 } error) said.Add(error);
        foreach (var k in new[] { "refused", "not_taken" })
            if (rest[k] is JsonArray a) said.AddRange(a.Select(x => x?.ToString() ?? "").Where(x => x.Length > 0));
        return said;
    }

    /// <summary>The folder, under the version's one-change saves, that holds the model as it stood when floors were refused.</summary>
    internal const string FloorsRefusedFolder = "00 floors refused";

    /// <summary>
    /// The scratch model as the program holds it right after it refused floors, saved as its own file with the program's
    /// own text export (.f2k for SAFE), in program-files\&lt;program&gt;-&lt;version&gt;\edits\00 floors refused: what the
    /// program made of the build, so the next zip shows why it refused (Ahmed 2026-12-06, the colleague's next run is
    /// the last). Never throws: what could not be made is said. The caller saves the scratch model under its own name after.
    /// </summary>
    private string FloorsRefusedCapture(FieldContext ctx, string name, List<string> refused)
    {
        try
        {
            var version = Link.Info().Version;
            var folder = Path.Combine(ProgramFileSamples.FolderFor(ctx.Folder, _program, version), ModellingCaptures.EditsFolder, FloorsRefusedFolder);
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "cpm-field-test-floors-refused" + ModelExtension(_program));
            var answer = Convert.ToInt32(Ask(FileTimeout, "save the model as it stood when floors were refused", m => m.File.Save(file),
                $"{name} did not finish saving within {FileTimeout.TotalMinutes:0} minutes."));
            var said = File.Exists(file) ? $"saved ({new FileInfo(file).Length / 1024} KB, answered {answer})" : $"not saved (answered {answer}, no file)";
            var gather = new ReferenceData.Gather(_program, Link, Path.Combine(ctx.Folder, ReferenceData.FolderName, _program.Name), file, ProcessId);
            said += "; " + ProgramFileSamples.Export(gather, ModellingCaptures.TextTypes(_program), Path.ChangeExtension(file, RealModelField.TextKinds(_program)[0]), "text export");
            File.WriteAllText(Path.Combine(folder, "refused.md"), $"# Floors {name} refused\n\n{said}\n\n" + string.Join("\n", refused.Select(x => "- " + x)) + "\n",
                new System.Text.UTF8Encoding(false));
            return said;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return $"not made ({ex.GetType().Name}: {ex.Message})"; }
    }

    /// <summary>The scratch model's name: "cpm-field-test-" and six characters no other run has.</summary>
    public static string ScratchName() => "cpm-field-test-" + Guid.NewGuid().ToString("N")[..6];

    /// <summary>
    /// What the name of an Engine run's copy of the engineer's model ends with ("FIXED 05 (CSI ProMax run).EDB"): the
    /// program's windows of it are the run's own, as a field test's "cpm-field-test-" ones are.
    /// </summary>
    public const string RunMark = " (CSI ProMax run)";

    /// <summary>The Engine run's model name for the engineer's file name (no folder, no file type).</summary>
    public static string RunCopyName(string own) => own.Trim() + RunMark;

    /// <summary>True when a window title or file name is of CSI ProMax's own copy: a field test's or an Engine run's.</summary>
    public static bool IsOwnCopy(string title) =>
        title.Contains("cpm-field-test", StringComparison.OrdinalIgnoreCase) || title.Contains(RunMark.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>One call to the scratch window that may never come back (a message waiting in it): then it is left alone.</summary>
    /// <summary>
    /// Opens each form of the Modeler's .f2k (<see cref="F2kProbe"/>) and SAFE's own export in the scratch window and
    /// says how many objects each held. A probe: it fails only when the window stops answering.
    /// </summary>
    private string Probe(FieldContext ctx, string name, string modelText)
    {
        var most = TimeSpan.FromSeconds(90);
        var late = $"{name} did not answer within {most.TotalSeconds:0} s while the test opened the forms of the file. A message may be waiting in its window.";
        var version = Convert.ToString(Ask(most, "read its version", m => { string v = ""; double n = 0; m.GetVersion(ref v, ref n); return v; }, late)) ?? "";
        var dir = Path.Combine(ctx.Folder, "f2k probe");
        Directory.CreateDirectory(dir);
        var forms = F2kProbe.Forms(modelText, version).ToList();
        if (F2kProbe.Control() is { } own) forms.Insert(0, ($"{name}'s own export of the RC-PN example (the control)", own));
        var said = new List<string>();
        for (var i = 0; i < forms.Count; i++)
        {
            var file = Path.Combine(dir, $"probe-{i + 1}.f2k");
            File.WriteAllText(file, forms[i].Text);
            var answer = Convert.ToInt32(Ask(most, "open the file", m => m.File.OpenFile(file), late));
            var held = Convert.ToInt32(Ask(most, "count the objects", m => Count(m, "AreaObj.Count") + Count(m, "FrameObj.Count"), late));
            said.Add($"{i + 1}. {forms[i].Name}: answered {answer}, holds {held} objects ({Path.GetFileName(file)})");
        }
        return $"{name} {version}: " + string.Join("; ", said);
    }

    /// <summary>Whether the probe's first form, SAFE's own export (the control), came in empty.</summary>
    internal static bool ProbeControlEmpty(string probe) =>
        System.Text.RegularExpressions.Regex.IsMatch(probe, @"1\. [^;]*\(the control\): answered -?\d+, holds 0 objects");

    private object? Ask(TimeSpan most, string what, Func<dynamic, object?> work, string late)
    {
        if (_left || _com is not { } com) throw new EtabsException($"The scratch {_program.Name} window stopped answering earlier.");
        var call = Task.Run(() => com.Raw(what, work));
        try
        {
            if (call.Wait(most)) return call.Result;
        }
        catch (AggregateException ex) when (ex.InnerException is { } inner) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(inner).Throw(); }
        _left = true;
        // A picture of this very window while whatever holds it is still showing, before the step gives up on it.
        if (FailurePictures.WorkFolder is { } folder && ProcessId > 0) FailurePictures.Take(folder, _program, ProcessId, what + " did not answer");
        // The windows the program shows then, by their titles, so the report names the box that held it (SAP2000 24 did
        // not finish opening the Modeler's .s2k within 3 minutes, colleague's run 2026-12-05, and nothing said why).
        var shown = "";
        try { shown = ProcessId > 0 ? string.Join("; ", ScratchDialogs.Of(ProcessId).Select(w => $"'{w.Title}'").Distinct()) : ""; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
        throw new EtabsException(late + (shown.Length > 0 ? $" {_program.Name}'s windows then: {shown}." : ""));
    }

    /// <summary>
    /// The same model by its name: the program may write the folder another way than Windows gave it, and it may name
    /// its working copy beside the model instead of the model (ETABS 23 answers "name.$et" while "name.edb" is open),
    /// so the file type is left out. The scratch name is this run's alone (<see cref="ScratchName"/>).
    /// </summary>
    internal static bool SameName(string a, string b) =>
        string.Equals(Path.GetFileNameWithoutExtension(a.Replace('\\', '/').Split('/').Last()), Path.GetFileNameWithoutExtension(b.Replace('\\', '/').Split('/').Last()), StringComparison.OrdinalIgnoreCase)
        && a.Trim().Length > 0;

    /// <summary>The program's own model file type.</summary>
    /// <summary>
    /// Whether the program can open <paramref name="file"/> through its API's File.OpenFile. Its own model always;
    /// a text file (.e2k, .s2k, .f2k) too, except in SAFE on the .NET Framework (SAFE 20 and 21), which reads every
    /// file as a packed .fdb and stops on a message box.
    /// </summary>
    public static bool OpensThroughApi(CsiProgram program, string file, bool onFramework) =>
        !(program.Key == CsiProgram.Safe.Key && onFramework && !string.Equals(Path.GetExtension(file), ModelExtension(program), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Whether the test can build <paramref name="file"/>'s model through the API in a blank model of a program that
    /// cannot open it (<see cref="OpensThroughApi"/>): a SAFE text file (.f2k), by <see cref="F2kRebuild"/>.
    /// </summary>
    /// <summary>
    /// The program said it opened the text file but holds none of its objects (<paramref name="held"/>: its areas and
    /// frames): SAFE 23.1 does so with the Modeler's .f2k (0.4.56, 2026-11-26).
    /// </summary>
    /// <summary>The file the program has open now ("" when it cannot say).</summary>
    private string OpenFileName()
    {
        try { return Convert.ToString(Ask(TimeSpan.FromMinutes(1), "name the open model", m => (object)(Convert.ToString(m.GetModelFilename(true)) ?? ""), $"{_program.Name} did not answer.")) ?? ""; }
        catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { return ""; }
    }

    /// <summary>Whether the program holds <paramref name="file"/> (a text file opens under its own name or as the model it makes).</summary>
    private bool Holds(string file)
    {
        var open = OpenFileName();
        if (open.Length == 0 || SameName(open, file)) return true;
        // A text file CSI ProMax cannot count (2222.$et, 0.4.73 full test) is still held when the program holds objects:
        // opening it again over the changed "(Untitled)" model made ETABS ask "Save current changes?" and wait 3 minutes.
        var text = Path.GetExtension(file).ToLowerInvariant() is ".e2k" or ".$et" or ".s2k" or ".$2k";
        var inFile = text ? Math.Max(1, TextObjectCount(_program, file)) : 0;
        if (inFile == 0) return false;
        int held;
        try { held = Convert.ToInt32(Ask(TimeSpan.FromMinutes(1), "count the objects", m => Count(m, "AreaObj.Count") + Count(m, "FrameObj.Count"), $"{_program.Name} did not answer.")); }
        catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { held = 0; }
        return HoldsText(open, file, inFile, held);
    }

    /// <summary>
    /// Whether a program that names <paramref name="open"/> holds the text file <paramref name="file"/>: ETABS 23.2 keeps
    /// an imported .e2k or .$et as "(Untitled)" until it is saved, so its objects tell (0.4.70 full test, 2026-11-27: every
    /// .e2k open failed on the name alone, though each had come in).
    /// </summary>
    internal static bool HoldsText(string open, string file, int inFile, int held) =>
        open.Length == 0 || SameName(open, file) || (inFile > 0 && held > 0);

    /// <summary>The objects (frames and areas) an .e2k or .s2k holds; 0 for any other file.</summary>
    public static int TextObjectCount(CsiProgram program, string file)
    {
        var ext = Path.GetExtension(file).ToLowerInvariant();
        if (ext is not (".e2k" or ".$et" or ".s2k" or ".$2k")) return 0;
        try
        {
            var text = File.ReadAllText(file);
            if (ext is ".e2k" or ".$et")
            {
                var m = CsiProMax.E2k.E2kReader.Read(text);
                return m.Lines.Count + m.Areas.Count;
            }
            var t = CsiProMax.CsiTables.CsiTableText.Parse(text);
            return new[] { "CONNECTIVITY - FRAME", "CONNECTIVITY - AREA" }.Sum(x => t.TryGetValue(x, out var rows) ? rows.Count : 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CsiProMax.E2k.E2kFormatException) { return 0; }
    }

    /// <summary>The words of a failed open: the program's own message first, so the Run Report leads with it.</summary>
    public static string ImportRejected(string program, string file, int expected, IReadOnlyList<string> said) =>
        (said.Count > 0 ? $"{program} rejected {file}: {string.Join(" | ", said)}. " : $"{program} rejected {file}. ") +
        $"It answered that it opened it but holds none of its {expected} frames and areas (its blank default model), so nothing runs on it.";

    public static bool OpenedEmpty(string fileText, int held) => held == 0 && F2kRebuild.ObjectCount(fileText) > 0;

    /// <summary>Whether the program holds every beam, column, wall and floor of the file after its tables went in.</summary>
    internal static bool TablesBroughtAll(int held, int wanted) => held > 0 && held >= wanted;

    /// <summary>What the blank model's units were against the file's, for the step's answer ("" when the same).</summary>
    private string BlankUnits = "";

    /// <summary>
    /// Makes the present units the file's after a blank model is started, and says when the program's own units differ:
    /// the Engine's SAFE 20.1 model of the engineer's lb, in file came back saved in kip, in (tester's SAFE-only field
    /// test, 0.4.76, 2026-11-28, Program Control CurrUnits), and every number the build gives is in the present units.
    /// </summary>
    internal static string UnitsAsFile(object model, int units)
    {
        static int Of(JsonObject call) => (int)ApiCall.Number(call["return"]);
        var said = "";
        try
        {
            var database = Of(ApiCall.Invoke(model, "GetDatabaseUnits"));
            if (database > 0 && database != units && database <= ComEtabs.UnitNames.Length) said += $" (the program's database units are {ComEtabs.UnitNames[database - 1]})";
        }
        catch (Exception ex) when (ex is EtabsException or ToolInputException or MissingMethodException) { }
        try
        {
            var present = Of(ApiCall.Invoke(model, "GetPresentUnits"));
            if (present != units)
            {
                ApiCall.Invoke(model, "SetPresentUnits", CsiTools.D(("Units", units)));
                said += present > 0 && present <= ComEtabs.UnitNames.Length ? $" (present units {ComEtabs.UnitNames[present - 1]} made the file's)" : " (present units set to the file's)";
            }
        }
        catch (Exception ex) when (ex is EtabsException or ToolInputException or MissingMethodException) { }
        return said;
    }

    private static int Count(object model, string path)
    {
        var call = ApiCall.Invoke(model, path);
        return (int)ApiCall.Number(call["return"]);
    }

    public static bool BuildsThroughApi(CsiProgram program, string file) =>
        program.Key == CsiProgram.Safe.Key && string.Equals(Path.GetExtension(file), ".f2k", StringComparison.OrdinalIgnoreCase);

    public static string ModelExtension(CsiProgram program) => program.Key switch
    {
        "sap2000" => ".sdb",
        "safe" => ".fdb",
        _ => ".edb",
    };

    /// <summary>Closes the scratch window without saving. The engineer's own windows are not this object's to close.</summary>
    public string Close()
    {
        var name = _program.Name;
        if (_app is null) return "it was not started";
        if (_closed) return $"the scratch {name} window was already closed";
        // Kept open after a Run and closed by the engineer since (Settings: keep the program open after a Run).
        if (ProcessId != 0 && Gone(TimeSpan.Zero)) { _closed = true; return $"the {name} window had already been closed"; }
        if (_left) return Said($"the scratch {name} window stopped answering, so it was left as it is; close it yourself without saving");
        _closing = true;
        try
        {
            // Three minutes: in the 0.4.28 full test SAP2000 26 took over a minute to close its scratch window after the
            // whole test (the test had given up and named its process, which had ended by the time anyone looked).
            Ask(CloseTimeout, "close the window", _ => { _app.ApplicationExit(false); return null; },
                $"the scratch {name} window did not close within {CloseTimeout.TotalMinutes:0} minutes; close it yourself without saving");
            _closed = true;
            // The program said yes to closing: its process must go too, or it keeps a licence with no window to show for it.
            if (!Gone(TimeSpan.FromSeconds(30))) return Said($"the scratch {name} window was told to close, and its process did not end; end it yourself");
            int notices;
            List<string> titles;
            lock (_noticesClosed) { notices = _noticesClosed.Count; titles = [.. _noticesClosed.GroupBy(t => t).Select(g => g.Count() == 1 ? g.Key : $"{g.Key}, {g.Count()} times")]; }
            return $"the scratch {name} window was closed without saving" + (_closeAnswered ? " (it asked whether to really close, and the test answered Yes)" : "") + (_keptOpen > 0 ? $" (earlier it asked {_keptOpen} time{(_keptOpen == 1 ? "" : "s")} whether to close while the test was working in it, and the test answered No)" : "") + (notices > 0 ? $" (windows of it the test answered itself along the way: {string.Join("; ", titles)})" : "");
        }
        // Whatever the program or the link throws (a window that is no longer there, a call that faulted on another
        // thread): closing says what happened and never stops the test, whose report must still be written.
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var why = (ex is AggregateException { InnerException: { } inner } ? inner : ex).Message;
            return Said(_left ? why : $"the scratch {name} window could not be closed ({why}); close it yourself without saving");
        }
    }

    /// <summary>What happened, with what became of a process that stayed: ended by the test, or left for the engineer.</summary>
    private string Said(string what)
    {
        var after = StillRunning();
        if (!after.Contains("the test ended it", StringComparison.Ordinal)) return what + after;
        _closed = true;
        return $"the scratch {_program.Name} window stopped answering" + after;
    }

    /// <summary>True when the program this object started has ended, waiting up to <paramref name="wait"/>; false when it was never started.</summary>
    public bool Ended(TimeSpan wait) => _app is not null && Gone(wait);

    /// <summary>True when the scratch process has ended (or could not be told apart, so nothing is known of it).</summary>
    private bool Gone(TimeSpan wait)
    {
        if (ProcessId == 0) return true;
        try { using var process = Process.GetProcessById(ProcessId); return process.WaitForExit((int)wait.TotalMilliseconds); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return true; }
    }

    /// <summary>
    /// A scratch process that is still there after its window was left or told to close: the test ends it (Ahmed's
    /// choice, 2026-11-25: "end only its own test copy"), so no licence stays held by a program with no window. Only
    /// the process this object started, and only when <see cref="MayEnd"/> says it can be no one else's. Otherwise
    /// the engineer is told its process id and how to end it.
    /// </summary>
    private string StillRunning()
    {
        if (Gone(TimeSpan.Zero)) return "";
        var hasWindow = false;
        try
        {
            using var process = Process.GetProcessById(ProcessId);
            var titles = ScratchDialogs.Of(ProcessId).Select(w => w.Title).ToList();
            hasWindow = titles.Count > 0;
            if (string.Equals(process.ProcessName, _program.ProcessName, StringComparison.OrdinalIgnoreCase) && MayEnd(process.StartTime, _startedAt, titles))
            {
                process.Kill();
                if (process.WaitForExit(15000))
                    return $". Its process (process id {ProcessId}) no longer answered, so the test ended it: this scratch {_program.Name} was closed without saving and holds no licence now";
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { /* said below */ }
        return Gone(TimeSpan.Zero) ? "" : LeftRunning(_program.Name, _program.ProcessName, ProcessId, hasWindow);
    }

    /// <summary>
    /// The new processes of this program a start that never answered left behind: each that can only be the test's own
    /// (<see cref="MayEnd"/>: started after the test asked, showing only its blank "(Untitled)" window or none) is ended,
    /// so no licence stays held. Says what was done, for the step's failure.
    /// </summary>
    private string EndUnansweredStart(HashSet<int> before)
    {
        var ended = new List<int>();
        var left = new List<int>();
        foreach (var process in Process.GetProcessesByName(_program.ProcessName).Where(p => !before.Contains(p.Id)))
            using (process)
                try
                {
                    var titles = ScratchDialogs.Of(process.Id).Select(w => w.Title).ToList();
                    if (MayEnd(process.StartTime, _startedAt, titles)) { process.Kill(); if (process.WaitForExit(15000)) { ended.Add(process.Id); continue; } }
                    left.Add(process.Id);
                }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { left.Add(process.Id); }
        var said = ended.Count > 0 ? $" The test ended the {_program.Name} it had started (process id {string.Join(", ", ended)}), so it holds no licence." : "";
        return left.Count > 0 ? said + $" {_program.Name} process id {string.Join(", ", left)} is still running: end it in Task Manager if it is the test's." : said;
    }

    /// <summary>
    /// True when a process can only be the test's own scratch program: it started after the test asked for it, and
    /// every window it shows is the scratch model's (or it shows none). A window that names anything else keeps it alive.
    /// </summary>
    public static bool MayEnd(DateTime processStarted, DateTime testAsked, IEnumerable<string> titles) =>
        testAsked != default && processStarted >= testAsked.AddSeconds(-2)
        && titles.All(t => IsOwnCopy(t) || OwnBlank(t));

    /// <summary>The program's licence level as it gives it (GetProgramInfo: "Ultimate C", "Plus"); "" when it gives none.</summary>
    internal static string LicenceLevel(ICsiLink link)
    {
        try { return Convert.ToString(link.Raw("read the licence level", m => { string n = "", v = "", l = ""; m.GetProgramInfo(ref n, ref v, ref l); return l; })) ?? ""; }
        catch (Exception ex) when (ex is EtabsException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return ""; }
    }

    /// <summary>The "not tested" reason for slab rebar objects the program refused, only when its licence level is a Plus
    /// one; null otherwise (an Ultimate refuses them too, so there it is not the licence).</summary>
    internal static string? SlabRebarLicenceReason(string program, string level, int refused) =>
        level.Contains("Plus", StringComparison.OrdinalIgnoreCase)
            ? $"this PC's {program} licence ({level.Trim()}) takes no slab rebar object through its tables ({refused} refused); ETABS Ultimate C 20.0.0 refuses them too, so this is not proven to be the licence" // ETABS itself
            : null;

    /// <summary>
    /// A window of the blank model the test itself starts in its scratch window at its end (the program's defaults,
    /// never saved): its "(Untitled)" main window, and the "New Model Quick Templates" form ETABS 23.2 opened on it, which
    /// kept the 0.4.73 test's own ETABS running with a licence (2026-11-27).
    /// </summary>
    private static bool OwnBlank(string title) =>
        title.TrimEnd().EndsWith("- (Untitled)", StringComparison.OrdinalIgnoreCase) || title.Trim().Equals("New Model Quick Templates", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when the windows of a process show it is a test copy an earlier run left open: one of them names a scratch
    /// model ("cpm-field-test-" and its six characters), and every other one is a window the test answers itself (the
    /// analysis notice, the story picker, the import log). A window that names anything else keeps the process alive.
    /// </summary>
    public static bool IsLeftCopy(IEnumerable<string> titles)
    {
        // Windows the test answers itself also count (ETABS's "Log", the file picker, its own message boxes): the 0.4.58
        // run left two ETABS on their "Log" window and the 0.4.59 run did not end them.
        static bool Scratch(string t) => t.Contains("cpm-field-test-", StringComparison.OrdinalIgnoreCase) || t.Contains(RunMark.Trim(), StringComparison.OrdinalIgnoreCase);
        static bool Answered(string t) => ScratchDialogs.MayClose(t) || ScratchDialogs.IsStoryPicker(t) || ScratchDialogs.IsImportLog(t)
            || ScratchDialogs.IsLineLog(t) || ScratchDialogs.IsOpenFileBox(t) || ScratchDialogs.IsAnalysisMessages(t)
            || t.Trim() is "ETABS" or "SAP2000" or "SAFE"; // ETABS itself: the program's own message boxes
        var all = titles.Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
        return all.Any(Scratch) && all.All(t => Scratch(t) || Answered(t));
    }

    /// <summary>
    /// Ends the test copies an earlier run left open (a run that gave up on a window, as the 0.4.10 run did on ETABS 23
    /// with the story picker showing): they hold a licence, and they keep CSI ProMax out of that program's Tools menu
    /// ("ETABS 23 is open"). Only a process <see cref="IsLeftCopy"/> names; it is ended without saving (Ahmed's choice,
    /// 2026-11-25: the test may end "only its own test copy"). Returns one line for each.
    /// </summary>
    /// <summary>The scratch processes the test started, by process id and start time, so a later run knows its own.</summary>
    internal static string StartedFile { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CsiProMax", "Field test", "scratch processes.txt");

    private static void Remember(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            Directory.CreateDirectory(Path.GetDirectoryName(StartedFile)!);
            File.AppendAllText(StartedFile, $"{processId}|{process.StartTime.ToUniversalTime().Ticks}{Environment.NewLine}");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or NotSupportedException) { /* only a memory */ }
    }

    /// <summary>Whether this process is one the test started (same id, same start time), from <see cref="StartedFile"/>.</summary>
    internal static bool Started(int processId, DateTime startTime, IEnumerable<string> lines) =>
        lines.Select(l => l.Split('|')).Any(p => p.Length == 2 && p[0] == processId.ToString(System.Globalization.CultureInfo.InvariantCulture)
            && long.TryParse(p[1], out var ticks) && Math.Abs(ticks - startTime.ToUniversalTime().Ticks) < TimeSpan.TicksPerSecond);

    /// <summary>
    /// A process the test itself started (<see cref="Started"/>) that shows only its scratch model, the Modeler's file it
    /// was opening, or windows the test answers itself: a licence message keeps it alive.
    /// </summary>
    public static bool IsOwnLeftCopy(IEnumerable<string> titles) =>
        titles.Any(IsOwnCopy) && titles.Where(t => !string.IsNullOrWhiteSpace(t)).All(t => !t.Contains("licen", StringComparison.OrdinalIgnoreCase)
            && (IsOwnCopy(t) || ScratchDialogs.MayClose(t) || ScratchDialogs.IsStoryPicker(t) || ScratchDialogs.IsImportLog(t)
                || ScratchDialogs.IsLineLog(t) || ScratchDialogs.IsOpenFileBox(t) || ScratchDialogs.IsAnalysisMessages(t) || t.Trim() is "ETABS" or "SAP2000" or "SAFE" // ETABS itself
                || t.TrimStart().StartsWith("ETABS", StringComparison.OrdinalIgnoreCase) || t.TrimStart().StartsWith("SAP2000", StringComparison.OrdinalIgnoreCase) || t.TrimStart().StartsWith("SAFE", StringComparison.OrdinalIgnoreCase))); // ETABS itself

    /// <summary>
    /// The CSI processes started through the API ("...ETABSv1" /A on their command line) whose starter is gone, from
    /// Windows' own process list: an API-started program whose caller ended can serve no one. The 0.4.57 and 0.4.58 runs
    /// left such copies on "(Untitled)" windows (on ETABS's Log and SAP2000's file picker) that no title told apart.
    /// </summary>
    internal static HashSet<int> OrphanedApiCopies()
    {
        var found = new HashSet<int>();
        if (!OperatingSystem.IsWindows()) return found;
        // Within 30 seconds or not at all (HiddenPowerShell): a process list that never answered held a SAFE field test at Step 0.
        var output = HiddenPowerShell.Output(
            "Get-CimInstance Win32_Process -OperationTimeoutSec 20 | Where-Object { $_.Name -in 'ETABS.exe','SAP2000.exe','SAFE.exe' } | ForEach-Object { \"$($_.ProcessId)|$($_.ParentProcessId)|$($_.CommandLine)\" }", // ETABS itself
            TimeSpan.FromSeconds(30));
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (OrphanLine(line, ParentAlive) is { } pid) found.Add(pid);
        return found;
    }

    private static bool ParentAlive(int parent)
    {
        try { using var p = Process.GetProcessById(parent); return !p.HasExited; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>The process id of a "pid|parent|command line" row when it was started through the API and its parent is gone.</summary>
    internal static int? OrphanLine(string line, Func<int, bool> parentAlive)
    {
        var parts = line.Split('|', 3);
        if (parts.Length != 3 || !int.TryParse(parts[0], out var pid) || !int.TryParse(parts[1], out var parent)) return null;
        var command = parts[2];
        var api = System.Text.RegularExpressions.Regex.IsMatch(command, @"""(ETABS|SAP2000|SAFE|CSI)v1""\s+/A\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase); // ETABS itself
        return api && !parentAlive(parent) ? pid : null;
    }

    /// <summary>The windows of an orphaned API copy that may be ended: an empty or scratch model, and windows the test answers itself.</summary>
    public static bool IsOrphanedCopy(IEnumerable<string> titles) =>
        titles.Where(t => !string.IsNullOrWhiteSpace(t)).All(t => !t.Contains("licen", StringComparison.OrdinalIgnoreCase)
            && (t.Contains("(Untitled)", StringComparison.OrdinalIgnoreCase) || IsOwnCopy(t)
                || ScratchDialogs.MayClose(t) || ScratchDialogs.IsStoryPicker(t) || ScratchDialogs.IsImportLog(t) || ScratchDialogs.IsLineLog(t)
                || ScratchDialogs.IsOpenFileBox(t) || ScratchDialogs.IsAnalysisMessages(t) || t.Trim() is "ETABS" or "SAP2000" or "SAFE" // ETABS itself
                || t.Trim().StartsWith("Cancel ", StringComparison.OrdinalIgnoreCase)));

    public static List<string> EndLeftCopies()
    {
        var said = new List<string>();
        if (!OperatingSystem.IsWindows()) return said;
        var orphans = OrphanedApiCopies();
        string[] started;
        try { started = File.Exists(StartedFile) ? File.ReadAllLines(StartedFile) : []; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { started = []; }
        foreach (var program in CsiProgram.All)
        {
            Process[] running;
            try { running = Process.GetProcessesByName(program.ProcessName); }
            catch (InvalidOperationException) { continue; }
            foreach (var process in running)
                using (process)
                    try
                    {
                        var titles = ScratchDialogs.Of(process.Id).Select(w => w.Title).ToList();
                        var own = (Started(process.Id, process.StartTime, started) && IsOwnLeftCopy(titles)) || (orphans.Contains(process.Id) && IsOrphanedCopy(titles));
                        if (!own && !IsLeftCopy(titles)) continue;
                        var name = titles.FirstOrDefault(IsOwnCopy) ?? $"a scratch {program.Name} this test started";
                        process.Kill();
                        said.Add(process.WaitForExit(15000) ? $"'{name}' (process id {process.Id}) was closed without saving" : $"'{name}' (process id {process.Id}) was told to end and is still there");
                    }
                    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { /* not ours to end, or already gone */ }
        }
        return said;
    }

    public static string LeftRunning(string name, string processName, int processId, bool hasWindow) =>
        $". Its process is still running ({processName}.exe, process id {processId}, {(hasWindow ? "with a window" : "with no window on the screen")}) and holds a {name} licence until it ends: " +
        $"{(hasWindow ? "close that window without saving, or " : "")}end the {processName}.exe with process id {processId} in Task Manager (Details tab). It is the test's own scratch model; nothing of yours is in it";

    /// <summary>
    /// Takes the program's window off the screen (its API's Hide), for CSI ProMax Engine's runs, which use the program
    /// as a solver in the background (Ahmed 2026-11-26). False when the program does not hide; the run goes on either way.
    /// </summary>
    /// <summary>The run's window minimised to the taskbar, not hidden (Ahmed's real model, 0.4.79: hidden, ETABS took far longer than his own visible run to start the analysis).</summary>
    public bool Minimise() { LetFocus(); return !_closed && !_left && !_shownByUser && ScratchDialogs.Minimise(ProcessId); }

    /// <summary>Whether the program draws its views when an analysis ends, and so can't be minimised until the Run is over: ETABS does, SAFE is built on it, SAP2000 does not (Runs at the PC, 2027-01-01).</summary>
    internal static bool DrawsAfterAnalysis(CsiProgram program) => program != CsiProgram.Sap2000;

    /// <summary>The run's window up behind the others until disposed (<see cref="ScratchDialogs.KeepBehind"/>); null when the engineer has it or there is none.</summary>
    public IDisposable? KeepBehind() { LetFocus(); return Kept(); }

    private void LetFocus() => Interlocked.Exchange(ref _focus, null)?.Dispose();

    private IDisposable? _focus;

    private bool IsProgram(int id)
    {
        try { using var of = Process.GetProcessById(id); return of.ProcessName.Equals(_program.ProcessName, StringComparison.OrdinalIgnoreCase); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return false; }
    }

    private IDisposable? Kept() => !_closed && !_left && !_shownByUser ? ScratchDialogs.KeepBehind(ProcessId) : null;

    public bool Hide()
    {
        if (_app is null || _closed || _left || _shownByUser) return false;
        try
        {
            Ask(TimeSpan.FromSeconds(30), "hide the window", _ => { _app.Hide(); return null; }, $"the {_program.Name} window did not hide within 30 seconds");
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }

    /// <summary>
    /// Hands the program's window, with the model it ran, to the engineer: shown again and no longer answered by
    /// CSI ProMax (its watcher would answer No to the engineer's own "close?" question). For Settings &gt; Runs, keep the
    /// program open after a Run (Ahmed 2026-11-27). False when the window is not there to show.
    /// </summary>
    public bool Reveal()
    {
        if (_app is null || _closed || _left) return false;
        LetFocus();
        try { _watch?.Dispose(); _watch = null; } catch (Exception ex) when (ex is not OutOfMemoryException) { }
        try
        {
            Ask(TimeSpan.FromSeconds(30), "show the window", _ => { _app.Unhide(); return null; }, $"the {_program.Name} window did not show within 30 seconds");
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }

    /// <summary>
    /// Puts the hidden program's window back on the screen while the run goes on (its API's Unhide), for the Run
    /// Monitor's Show program window: a box the run does not answer itself (a licence message) is then there to read and
    /// answer. The run keeps answering its own boxes. False when it cannot.
    /// </summary>
    public bool Show()
    {
        // Through Windows, not the API: the API is busy in the analysis and does not answer, and the 30 s wait on it used
        // to give the whole window up as not answering (0.4.75, Ahmed 2026-11-28: nothing showed, and the run failed).
        if (_closed || ProcessId == 0) return false;
        _shownByUser = true;
        try { return ScratchDialogs.Bring(ProcessId); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }

    /// <summary>Show program window was pressed: the window stays on the screen for the rest of the run.</summary>
    private volatile bool _shownByUser;

    /// <summary>
    /// An Engine run on the engineer's real model: the program may take hours (ETABS spent more than 10 minutes on
    /// "Creating Analysis Model" for Ahmed's model before its log began, 2026-11-28, and the scratch link's 10-minute limit
    /// gave the run up). The engineer stops it with Cancel Run.
    /// </summary>
    public void LongRuns(TimeSpan limit) { if (_com is not null) _com.AnalysisLimit = limit; }

    /// <summary>What the program's status bar says now ("Creating Analysis Model - elements - shells - LVL 02-TOC"), "" when nothing.</summary>
    public string StatusText() => _closed || ProcessId == 0 ? "" : CsiProMax.Assistant.Etabs.StatusBarText.Of(ProcessId);

    /// <summary>What the program's own run window shows now (its title and log lines), null when it has none open.</summary>
    public (string Title, List<string> Lines)? RunWindow()
    {
        if (_closed || ProcessId == 0) return null;
        try { return ScratchDialogs.RunWindow(ProcessId); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    /// <summary>The boxes of the program the run answered itself so far, in order (the Run Monitor shows them as they come).</summary>
    public IReadOnlyList<string> Answered() { lock (_noticesClosed) return _noticesClosed.ToList(); }

    /// <summary>
    /// The Run Monitor's Cancel: ends this object's own program process at once, without saving (the run's copy of the
    /// model only; the engineer's model and windows are never this object's). Says what happened.
    /// </summary>
    public string Kill()
    {
        if (ProcessId == 0) return $"the {_program.Name} process could not be told apart, so it was not ended";
        try
        {
            using var process = Process.GetProcessById(ProcessId);
            if (!string.Equals(process.ProcessName, _program.ProcessName, StringComparison.OrdinalIgnoreCase) || (_startedAt != default && process.StartTime < _startedAt.AddSeconds(-2)))
                return $"process {ProcessId} is not the run's own {_program.Name}, so it was not ended";
            _left = true; _closed = true;
            // With its solver: ETABS analyses in a process of its own, which ending ETABS alone left running, holding the
            // run's files and the processors (Ahmed's model, 2026-11-28).
            process.Kill(entireProcessTree: true);
            return process.WaitForExit(20000) ? $"{_program.Name} was ended without saving; its licence is free" : $"{_program.Name} was told to end and has not yet (process id {ProcessId})";
        }
        catch (ArgumentException) { _closed = true; return $"{_program.Name} had already ended"; }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { return $"{_program.Name} could not be ended ({ex.Message})"; }
    }

    /// <summary>True while the program's process is still running.</summary>
    public bool Running => ProcessId != 0 && !Gone(TimeSpan.Zero);

    public void Dispose()
    {
        // Letting go never throws: the report is written after it.
        try { if (_app is not null && !_closed && !_left) Close(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
        LetFocus();
        try { _watch?.Dispose(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
        try { PutBackPlugIns(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
        try { _com?.Dispose(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
        try { _pipe?.Dispose(); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
    }
}

/// <summary>
/// A scratch window must leave the program's plug-in lists as it found them. ETABS 23 and SAP2000 26, started through
/// the API, rewrite their settings file with an empty [PlugIn] section (NumberPlugIns=0): the field test of 0.4.14 on
/// Ahmed's PC emptied SAP2000 26's list as its scratch window started (19:29:42), and a scratch ETABS 23 closed with
/// ApplicationExit emptied ETABS 23's (19:18:05), so Tools &gt; CSI ProMax was gone from both. The lists are read before
/// the window starts and put back, the [PlugIn] section only, once it has closed. The second list these programs keep,
/// the PlugIn element of &lt;Program&gt;v&lt;number&gt;.settings, is kept and put back the same way (2026-12-31: CSI ProMax was
/// marked hidden there, and the Tools menu left it out although the .ini named it).
/// </summary>
public static class KeptPlugIns
{
    /// <summary>Each settings file of the program (every version on the PC) with its plug-in list as it is now.</summary>
    public static Dictionary<string, string> Take(CsiProgram program, string? settingsRoot = null)
    {
        var kept = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var root = settingsRoot ?? ToolsMenu.SettingsRoot;
        try
        {
            if (!Directory.Exists(root)) return kept;
            foreach (var folder in Directory.GetDirectories(root, program.Name + " *"))
                foreach (var ini in Directory.GetFiles(folder, "*.ini"))
                    if (FieldTest.PlugInSection(File.ReadAllText(ini, System.Text.Encoding.Latin1)) is { } section)
                        kept[ini] = section;
            foreach (var folder in Directory.GetDirectories(root, program.Name + " *"))
                foreach (var file in Directory.GetFiles(folder, program.Name + "*.settings"))
                    if (ToolsMenu.SettingsList.Match(System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(file))) is { Success: true } list)
                        kept[file] = list.Value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return kept;
    }

    /// <summary>Puts back each plug-in list that changed since <see cref="Take"/>. Returns the files put back.</summary>
    public static List<string> PutBack(IReadOnlyDictionary<string, string> kept)
    {
        var back = new List<string>();
        foreach (var (ini, section) in kept)
            try
            {
                if (!File.Exists(ini)) continue;
                if (ini.EndsWith(".settings", StringComparison.OrdinalIgnoreCase))
                {
                    // Byte for byte: this file is UTF-8 with a mark, which reading it as text would drop.
                    var all = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(ini));
                    if (ToolsMenu.SettingsList.Match(all) is not { Success: true } list || list.Value == section) continue;
                    File.WriteAllBytes(ini, System.Text.Encoding.Latin1.GetBytes(all[..list.Index] + section + all[(list.Index + list.Length)..]));
                    back.Add(ini);
                    continue;
                }
                var text = File.ReadAllText(ini, System.Text.Encoding.Latin1);
                if (FieldTest.PlugInSection(text) is not { } now || now == section) continue;
                if (Replace(text, section) is not { } fixedText) continue;
                File.WriteAllText(ini, fixedText, System.Text.Encoding.Latin1);
                back.Add(ini);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return back;
    }

    /// <summary>The settings text with its [PlugIn] section replaced by <paramref name="section"/>, in the file's own line ends.</summary>
    internal static string? Replace(string text, string section)
    {
        var crlf = text.Contains("\r\n", StringComparison.Ordinal);
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        var start = lines.FindIndex(l => l.Trim().Equals("[PlugIn]", StringComparison.OrdinalIgnoreCase));
        if (start < 0) return null;
        var end = lines.FindIndex(start + 1, l => l.TrimStart().StartsWith('['));
        if (end < 0) end = lines.Count;
        // The section ends with its last line of text: blank lines after it stay where they were.
        while (end - 1 > start && lines[end - 1].Trim().Length == 0) end--;
        lines.RemoveRange(start, end - start);
        lines.InsertRange(start, section.Split('\n'));
        var joined = string.Join("\n", lines);
        return crlf ? joined.Replace("\n", "\r\n") : joined;
    }
}
