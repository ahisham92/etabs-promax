using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant;

/// <summary>
/// "CSI ProMax" in the Tools menu of each ETABS, SAFE and SAP2000 of this Windows user. The one-line install adds it
/// once; this keeps it there. A program that had never been opened when CSI ProMax was installed (it has no settings
/// file yet), or that was open then, is left without the entry, and nobody runs the install line a second time: a
/// tester's ETABS 23 had no entry while four other programs on the same PC had one. So every start of CSI ProMax
/// looks at the lists again and adds itself where it is missing, under the install line's own rule: only when that
/// program is closed, only when it has no other plug-in, and a copy of its settings file is kept beside it first.
/// It never starts, closes or licenses a program, and never touches a model.
/// </summary>
public static class ToolsMenu
{
    public const string MenuText = "CSI ProMax";

    /// <summary>The plug-in each program loads, and the oldest version of the program it is offered to.</summary>
    public sealed record PlugIn(CsiProgram Program, string Name, string Dll, int Oldest);

    public static readonly IReadOnlyList<PlugIn> PlugIns =
    [
        new(CsiProgram.Etabs, "CsiProMaxPlugin", "CsiProMaxPlugin.dll", 18),
        new(CsiProgram.Safe, "CsiProMaxSafePlugin", "CsiProMaxSafePlugin.dll", 20),
        new(CsiProgram.Sap2000, "CsiProMaxSapPlugin", "CsiProMaxSapPlugin.dll", 20),
    ];

    public enum State
    {
        /// <summary>It was missing and is added now.</summary>
        Added,
        /// <summary>It named a file that is no longer there, or was listed more than once, and names this install now, once.</summary>
        Moved,
        /// <summary>The program had it marked as hidden in its own .settings file: that entry is taken out, and the list names CSI ProMax afresh.</summary>
        Shown,
        /// <summary>It is listed.</summary>
        Already,
        /// <summary>It is missing and could be added (asked for without changing anything).</summary>
        Missing,
        /// <summary>It is missing, and the program is open: its list is left alone until it is closed.</summary>
        Open,
        /// <summary>It is missing, and the program has other plug-ins: how several are written is not known, so the list is left alone.</summary>
        Others,
        /// <summary>The settings file was not understood, or could not be written.</summary>
        Unknown,
        /// <summary>
        /// The settings file does not list it, but this very window was started from that program's Tools menu, so the
        /// program has it: the program writes its list when it closes (SAFE 20, 2026-11-26: NumberPlugIns=0 while
        /// SAFE 20's Tools > CSI ProMax had opened the window that ran the test).
        /// </summary>
        Running,
    }

    /// <param name="Label">"ETABS 23".</param>
    public sealed record Entry(string Label, CsiProgram Program, int Number, string Ini, State State, string Path)
    {
        /// <summary>True when Tools > CSI ProMax is there the next time the program opens.</summary>
        public bool Listed => State is State.Added or State.Moved or State.Shown or State.Already or State.Running;

        /// <summary>One line for the engineer.</summary>
        public string Says => State switch
        {
            State.Added => $"{Label}: CSI ProMax was missing from the Tools menu and is added now. Open {Label} again to see it.",
            State.Moved => $"{Label}: the Tools menu named a CSI ProMax file that is gone or a copy outside the installed folder, or named CSI ProMax twice, and names this install now, once.",
            State.Shown => $"{Label}: something in {Label}'s own settings could keep CSI ProMax out of the Tools menu (a second entry of it, or a recent model that is gone or on a drive that is not connected). It is put right now. Open {Label} again to see it.",
            State.Already => $"{Label}: CSI ProMax is in the Tools menu.",
            State.Missing => $"{Label}: CSI ProMax is not in the Tools menu, and can be added.",
            State.Running => $"{Label}: CSI ProMax is in the Tools menu: this window was opened from it. {Label} writes its plug-in list to its settings file when it closes, so the file does not list it yet; if it is still missing after {Label} closes, CSI ProMax adds it then.",
            State.Open => $"{Label}: CSI ProMax is not in the Tools menu, and {Label} wrote its settings just now, so its plug-in list is left alone for the moment. CSI ProMax adds itself within a few minutes; {Label} can stay open, and its next window shows it.",
            State.Others => $"{Label}: CSI ProMax is not in the Tools menu, and {Label} has other plug-ins, so its list is left alone. Add it in {Label}: Tools > Add/Show Plugins, plug-in name {Name(Program)}, menu text {MenuText}, file {Path}.",
            _ => $"{Label}: its settings file was not understood, so it is left alone. Add CSI ProMax in {Label}: Tools > Add/Show Plugins, plug-in name {Name(Program)}, menu text {MenuText}, file {Path}.",
        };
    }

    private static string Name(CsiProgram program) => PlugIns.First(p => p.Program.Key == program.Key).Name;

    /// <summary>
    /// The program version this window was started from by its Tools menu ("SAFE 20"), told by Program from the
    /// plug-in's process; null when the window was not started from a program.
    /// </summary>
    public static string? OpenedFrom { get; set; }

    /// <summary>"SAFE 20" for a process started from C:\Program Files\Computers and Structures\SAFE 20\SAFE.exe; null when it can't be told.</summary>
    public static string? LabelOf(int? pid)
    {
        if (pid is not { } id) return null;
        try
        {
            using var process = Process.GetProcessById(id);
            return LabelOfFolder(System.IO.Path.GetDirectoryName(process.MainModule?.FileName ?? ""));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { return null; }
    }

    /// <summary>"SAFE 20" for a program folder named "SAFE 20" (any case); null for any other folder.</summary>
    public static string? LabelOfFolder(string? folder)
    {
        var match = Regex.Match((folder ?? "").Replace('\\', '/').TrimEnd('/').Split('/')[^1], @"^(ETABS|SAFE|SAP2000) (\d+)$", RegexOptions.IgnoreCase); // ETABS itself
        return match.Success ? $"{CsiProgram.All.First(p => p.Name.Equals(match.Groups[1].Value, StringComparison.OrdinalIgnoreCase)).Name} {match.Groups[2].Value}" : null;
    }

    /// <summary>Where the programs keep their settings for this Windows user.</summary>
    public static string SettingsRoot => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Computers and Structures");

    /// <summary>The folder the plug-in files are started from, told by Program when a downloaded version runs instead of the installed one.</summary>
    public static string? InstalledIn { get; set; }

    /// <summary>
    /// The folder whose plug-in files the Tools menus should name: the installed folder (Documents\CSI ProMax), not the
    /// folder of a downloaded version that runs in its place. Null when it cannot be told.
    /// </summary>
    public static string? InstallFolder()
    {
        foreach (var folder in new[] { DefaultInstall(), InstalledIn, AppContext.BaseDirectory })
            if (!string.IsNullOrWhiteSpace(folder) && !IsDownloadedVersion(folder!) && PlugIns.All(p => File.Exists(System.IO.Path.Combine(folder!, p.Dll))))
                return folder!.TrimEnd('\\', '/');
        return null;
    }

    /// <summary>
    /// Documents\CSI ProMax, where the install line puts CSI ProMax, when the plug-in files are there. It comes before
    /// the folder CSI ProMax happens to run from: a copy unpacked elsewhere to try a version (as the field test runs
    /// are) once wrote its own folder into the Tools menus, so Tools > CSI ProMax started that copy (2026-11-25).
    /// </summary>
    public static string? DefaultInstall()
    {
        try
        {
            var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrEmpty(documents)) return null;
            var folder = System.IO.Path.Combine(documents, "CSI ProMax");
            return PlugIns.All(p => File.Exists(System.IO.Path.Combine(folder, p.Dll))) ? folder : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Whether this window runs a version the updater downloaded, not the installed files or a copy unpacked to try.</summary>
    public static bool RunsDownloadedVersion => IsDownloadedVersion(AppContext.BaseDirectory);

    private static bool IsDownloadedVersion(string folder)
    {
        try { return System.IO.Path.GetFullPath(folder).StartsWith(System.IO.Path.GetFullPath(Update.Updater.VersionsFolder), StringComparison.OrdinalIgnoreCase); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException) { return false; }
    }

    /// <summary>
    /// Looks at every program's plug-in list and adds CSI ProMax where it is missing and may be added. Run at every
    /// start (in the background), from Help, and by the field test.
    /// </summary>
    /// <param name="installFolder">The folder of the plug-in files. Left out: <see cref="InstallFolder"/>.</param>
    /// <param name="settingsRoot">For tests: a folder that stands in for <see cref="SettingsRoot"/>.</param>
    /// <param name="isOpen">For tests: whether a version of a program is open. Left out: asked of Windows.</param>
    /// <param name="change">False: say what would be done, and change nothing.</param>
    /// <param name="prefer">An entry that names another folder's copy is made to name this folder. Left out: only when this folder is Documents\CSI ProMax.</param>
    public static IReadOnlyList<Entry> Repair(string? installFolder = null, string? settingsRoot = null, Func<CsiProgram, int, bool>? isOpen = null, bool change = true, bool? prefer = null, Func<CsiProgram, int, bool>? hasPlugIn = null)
    {
        hasPlugIn ??= settingsRoot is null ? HasPlugInLoaded : (_, _) => false;
        var found = new List<Entry>();
        installFolder ??= InstallFolder();
        var mine = prefer ?? (installFolder is not null && DefaultInstall() is { } usual && string.Equals(usual.TrimEnd('\\', '/'), installFolder.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase));
        var root = settingsRoot ?? SettingsRoot;
        isOpen ??= IsOpen;
        string[] folders;
        try { folders = Directory.Exists(root) ? Directory.GetDirectories(root) : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return found; }
        foreach (var folder in folders.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var match = Regex.Match(System.IO.Path.GetFileName(folder), @"^(ETABS|SAFE|SAP2000) (\d+)$", RegexOptions.IgnoreCase); // ETABS itself
            if (!match.Success) continue;
            var plugIn = PlugIns.First(p => p.Program.Name.Equals(match.Groups[1].Value, StringComparison.OrdinalIgnoreCase));
            var number = int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (number < plugIn.Oldest || number > 99) continue;
            string[] files;
            try { files = Directory.GetFiles(folder, plugIn.Program.Name + "*.ini"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            foreach (var ini in files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                var label = $"{plugIn.Program.Name} {number}";
                var path = installFolder is null ? plugIn.Dll : System.IO.Path.Combine(installFolder, plugIn.Dll);
                State state;
                try
                {
                    if (ByItsList(folder, ini, plugIn, number, installFolder is null ? null : path, () => isOpen(plugIn.Program, number), change, mine) is { } listed) state = listed;
                    else
                    {
                        state = Register(ini, plugIn.Name, installFolder is null ? null : path, () => isOpen(plugIn.Program, number), change, mine);
                        if (state is State.Already or State.Added or State.Moved && Show(folder, plugIn, () => isOpen(plugIn.Program, number), change) is { } shown) state = shown;
                    }
                    // The .ini was written by this look a moment ago: then it is not the program that is writing it.
                    var written = state is State.Added or State.Moved or State.Shown;
                    if (state is not (State.Open or State.Unknown) && WithoutGoneFiles(ini, () => !written && isOpen(plugIn.Program, number), change) is { } recent && state is State.Already) state = recent;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException) { state = State.Unknown; }
                // Missing from the file of the very program this window was started from: the program has it.
                if (state is State.Open or State.Missing or State.Others or State.Unknown && string.Equals(label, OpenedFrom, StringComparison.OrdinalIgnoreCase)) state = State.Running;
                // Missing from the file of a program that is open with CSI ProMax's plug-in loaded in it: the program has
                // it in its Tools menu and writes the list when it closes (0.4.64 SAP2000 rerun: the engineer's ETABS 23 was
                // open with Tools > CSI ProMax in use, its file said NumberPlugIns=0, and two checks failed).
                else if (state is State.Open && hasPlugIn(plugIn.Program, number)) state = State.Running;
                found.Add(new Entry(label, plugIn.Program, number, ini, state, path));
            }
        }
        return found;
    }

    /// <summary>
    /// One settings file: adds the plug-in when it is missing and may be added, keeping the file's encoding and line
    /// ends, and a copy of the file as it was beside it (once). <paramref name="path"/> null: the install folder is
    /// not known, so nothing can be added, and the answer only says whether it is listed.
    /// </summary>
    internal static State Register(string ini, string name, string? path, Func<bool> open, bool change, bool prefer = false)
    {
        var bytes = File.ReadAllBytes(ini);
        Encoding encoding;
        var skip = 0;
        var plain = false;
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) { encoding = new UTF8Encoding(false); skip = 3; }
        else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) { encoding = new UnicodeEncoding(false, false); skip = 2; }
        else { encoding = Encoding.Latin1; plain = true; }   // no mark: every byte is kept as it is
        var text = encoding.GetString(bytes, skip, bytes.Length - skip);
        // The plug-in's file name is enough to see whether it is listed; the folder matters only for adding it.
        var (state, edited) = Edit(text, name, path ?? name + ".dll", File.Exists, prefer && path is not null);
        if (edited is null) return state;
        if (path is null) return State.Missing;
        // A folder name with letters outside plain ASCII cannot be written safely into a file with no encoding mark.
        if (plain && path.Any(c => c < 0x20 || c > 0x7E)) return State.Unknown;
        if (!change) return State.Missing;
        if (Busy(ini, open)) return State.Open;
        var backup = ini + ".before-csi-promax";
        if (!File.Exists(backup)) File.Copy(ini, backup);
        var body = encoding.GetBytes(edited);
        var all = new byte[skip + body.Length];
        Array.Copy(bytes, 0, all, 0, skip);
        Array.Copy(body, 0, all, skip, body.Length);
        File.WriteAllBytes(ini, all);
        return state;
    }

    /// <summary>
    /// The [PlugIn] part of a settings file with CSI ProMax in it: text in, text out, the same rule as install.ps1.
    /// A program with no plug-in has "[PlugIn]" and " NumberPlugIns=0"; with one it has NumberPlugIns=1 and the lines
    /// PlugInName, PlugInMenuText and PlugInPath. How several plug-ins are written is not known, so a list that holds
    /// another plug-in is never changed. The text is null when nothing is to be written.
    /// </summary>
    /// <param name="exists">Whether a listed plug-in file is there: an entry of ours that names a file that is gone is put right.</param>
    /// <param name="prefer">An entry of ours that names a copy in another folder is made to name <paramref name="path"/>, though that copy is there.</param>
    internal static (State State, string? Text) Edit(string text, string name, string path, Func<string, bool>? exists = null, bool prefer = false)
    {
        const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = Regex.Split(text, "\r?\n").ToList();
        var start = lines.FindIndex(l => Regex.IsMatch(l, @"^\s*\[PlugIn\]\s*$", Any));
        if (start < 0) return (State.Unknown, null);
        var end = lines.FindIndex(start + 1, l => Regex.IsMatch(l, @"^\s*\["));
        if (end < 0) end = lines.Count;

        int countAt = -1, count = -1, oursAt = -1, paths = 0, ours = 0;
        string indent = " ", oursPath = "";
        var entries = new List<int>();
        for (var i = start + 1; i < end; i++)
        {
            var number = Regex.Match(lines[i], @"^(\s*)NumberPlugIns\s*=\s*(\d+)\s*$", Any);
            if (number.Success)
            {
                if (countAt >= 0) return (State.Unknown, null);
                countAt = i; indent = number.Groups[1].Value; count = int.Parse(number.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            }
            else if (Regex.IsMatch(lines[i], @"^\s*PlugIn\w*\s*=", Any))
            {
                entries.Add(i);
                var listed = Regex.Match(lines[i], @"^\s*PlugInPath\w*\s*=\s*(.*?)\s*$", Any);
                if (listed.Success) paths++;
                if (listed.Success && FileName(listed.Groups[1].Value.Trim('"')).Equals(FileName(path), StringComparison.OrdinalIgnoreCase)) { oursAt = i; oursPath = listed.Groups[1].Value.Trim('"'); ours++; }
            }
        }
        if (countAt < 0) return (State.Unknown, null);

        State state;
        if (oursAt >= 0)
        {
            // Listed once: left as it is, also from another folder, unless the file it names is gone. Listed more than
            // once (added by hand a second time, so the menu has two entries and one may be an old copy): made one.
            if (ours == 1 && (oursPath.Equals(path, StringComparison.OrdinalIgnoreCase) || !prefer && (exists is null || exists(oursPath)))) return (State.Already, null);
            if (paths == ours) state = State.Moved; else return (State.Others, null);
        }
        else if (count == 0 && entries.Count == 0) state = State.Added;
        else return (State.Others, null);

        var kept = Enumerable.Range(start + 1, end - start - 1).Where(i => i != countAt && !entries.Contains(i)).Select(i => lines[i]);
        var all = lines.Take(start)
            .Concat([lines[start], indent + "NumberPlugIns=1", indent + "PlugInName=" + name, indent + "PlugInMenuText=" + MenuText, indent + "PlugInPath=" + path])
            .Concat(kept).Concat(lines.Skip(end));
        return (state, string.Join(newline, all));
    }

    /// <summary>
    /// A program that goes by the list in its .settings file. SAP2000 26.3 takes only the name and menu text from a line of
    /// ours in its .ini, not the file: Tools > CSI ProMax was there, and picking it said "Cannot create ActiveX component";
    /// with the file given in Add/Show Plugins it opened (Ahmed's PC, 2027-01-01). So for SAP2000 26 and later our entry,
    /// with its file, is kept in .settings and out of the .ini. An entry with ClassVersion 1 made SAP2000 26.3 end while
    /// starting, so an empty list gets one only in SAP2000 26.3, with the 2 it writes itself. Another 26 or later writes one
    /// itself, without the file, when it closes after a start with our line in the .ini; the next look gives that one its file. In an older SAP2000, where its own .settings list shows
    /// CSI ProMax with its file, it is left so; otherwise the .ini names it, as before. Null: this rule does not hold here.
    /// </summary>
    private static State? ByItsList(string folder, string ini, PlugIn plugIn, int number, string? path, Func<bool> open, bool change, bool prefer)
    {
        if (plugIn.Program.Key != "sap2000") return null;
        foreach (var file in Directory.GetFiles(folder, plugIn.Program.Name + "*.settings").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var text = Encoding.Latin1.GetString(File.ReadAllBytes(file));
            if (!SettingsList.IsMatch(text)) continue;
            var ours = Ours(text, plugIn);
            var shown = ours is [{ Hidden: false } one] && (one.Path.Equals(path, StringComparison.OrdinalIgnoreCase) || !(prefer && path is not null) && File.Exists(one.Path));
            if (!shown && (number < 26 || path is null)) return null;
            var edited = shown ? null : WithOurs(text, plugIn, path!);
            if (!shown && edited is null) return null;
            var iniText = Encoding.Latin1.GetString(File.ReadAllBytes(ini));
            var emptied = iniText.Contains('\0') ? null : WithoutOursInIni(iniText, plugIn);
            if (edited is null && emptied is null) return State.Already;
            if (!change) return State.Missing;
            if (edited is not null && Busy(file, open) || emptied is not null && Busy(ini, open)) return State.Open;
            foreach (var (at, now) in new[] { (file, edited), (ini, emptied) })
            {
                if (now is null) continue;
                if (!File.Exists(at + ".before-csi-promax")) File.Copy(at, at + ".before-csi-promax");
                File.WriteAllBytes(at, Encoding.Latin1.GetBytes(now));
            }
            return ours.Count == 0 && edited is not null ? State.Added : State.Shown;
        }
        return null;
    }

    /// <summary>Our entries in a .settings text read byte for byte: the file each names and whether it is hidden.</summary>
    internal static List<(string Path, bool Hidden)> Ours(string text, PlugIn plugIn) =>
        [.. SettingsEntry.Matches(SettingsList.Match(text).Value).Select(m => m.Groups[1].Value).Where(e => IsOurs(e, plugIn)).Select(e => (EntryValue(e, "m_Path"), EntryValue(e, "m_Hide").Equals("true", StringComparison.OrdinalIgnoreCase)))];

    private static readonly Regex SettingsEntry = new(@"\r?\n?[ \t]*&lt;string&gt;(.*?)&lt;/string&gt;", RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>One value of an entry, as text: the file is UTF-8 and the entry is XML inside XML inside XML.</summary>
    private static string EntryValue(string entry, string word)
    {
        var raw = Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(Regex.Match(entry, $"&amp;lt;{word}&amp;gt;(.*?)&amp;lt;/{word}&amp;gt;", RegexOptions.Singleline).Groups[1].Value));
        for (var i = 0; i < 3; i++) raw = System.Net.WebUtility.HtmlDecode(raw);
        return raw.Trim();
    }

    /// <summary>What CsiProMaxSapPlugin.dll says of itself (cPlugin.Info), which SAP2000 keeps in the entry.</summary>
    internal const string SapInfo = "CSI ProMax: an AI assistant beside SAP2000. Ask about the model, read results and design from SAP2000, and add or change joints, frames, areas, supports and loads. It runs on Claude Code on your own Claude plan.";

    private static bool IsOurs(string entry, PlugIn plugIn) => EntryValue(entry, "m_Path") is { Length: > 0 } path
        ? FileName(path).Equals(plugIn.Dll, StringComparison.OrdinalIgnoreCase) : EntryValue(entry, "m_name").Equals(plugIn.Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>The .settings text with one entry of ours at the end of the list, shown and naming <paramref name="path"/>, written as SAP2000 26.3 writes one. Its ClassVersion is the one this program gave our entry or another in the list, and in an empty list 2 for SAP2000 26.3, which writes 2 itself; null when there is none to go by.</summary>
    /// <param name="release">For tests: the version of a program file ("26.3"). Left out: asked of Windows.</param>
    internal static string? WithOurs(string text, PlugIn plugIn, string path, Func<string, string>? release = null)
    {
        var entries = SettingsEntry.Matches(SettingsList.Match(text).Value).Select(m => m.Groups[1].Value).ToList();
        var version = (entries.Find(e => IsOurs(e, plugIn)) ?? entries.FirstOrDefault()) is { } written ? EntryValue(written, "ClassVersion") : "";
        if (entries.Count == 0)
        {
            var home = Regex.Match(text, @"<DefaultFunctionPath>\s*(.*?)\s*</DefaultFunctionPath>").Groups[1].Value;
            home = System.Net.WebUtility.HtmlDecode(Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(home)));
            if (home.Length > 0 && (release ?? Release)(home.TrimEnd('\\') + @"\SAP2000.exe") == "26.3") version = "2";
        }
        if (!Regex.IsMatch(version, @"^\d+$")) return null;
        text = WithoutOurs(text, plugIn) ?? text;
        var list = SettingsList.Match(text);
        static string Xml(string s) => s.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
        var entry = "\uFEFF" + Xml($"<?xml version=\"1.0\" encoding=\"utf-8\"?><PlugIn><ClassID>S_PlugIn</ClassID><ClassVersion>{version}</ClassVersion><m_name>{plugIn.Name}</m_name><m_Path>{Xml(path)}</m_Path><m_Text>{MenuText}</m_Text><m_found>true</m_found><m_Info>{SapInfo}</m_Info><m_Hide>false</m_Hide></PlugIn>");
        entry = Encoding.Latin1.GetString(Encoding.UTF8.GetBytes("  " + Xml($"<string>{entry}</string>") + "\r\n"));
        var held = Regex.Replace(list.Value, @"(&lt;ArrayOfString[^&]*?)\s*/&gt;", "$1&gt;\r\n&lt;/ArrayOfString&gt;");
        const string end = "&lt;/ArrayOfString&gt;";
        var at = held.LastIndexOf(end, StringComparison.Ordinal);
        return at < 0 ? null : text[..list.Index] + held[..at] + entry + held[at..] + text[(list.Index + list.Length)..];
    }

    private static string Release(string file)
    {
        try { var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(file); return $"{info.FileMajorPart}.{info.FileMinorPart}"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return ""; }
    }

    /// <summary>The .ini text without our entry, when its list holds nothing else (NumberPlugIns=0, as the program writes an empty one); null otherwise.</summary>
    internal static string? WithoutOursInIni(string text, PlugIn plugIn)
    {
        const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        var section = Regex.Match(text, @"^[ \t]*\[PlugIn\][ \t]*\r?\n(?:(?![ \t]*\[).*(?:\n|$))*", Any | RegexOptions.Multiline);
        var paths = Regex.Matches(section.Value, @"^\s*PlugInPath\w*\s*=\s*(.*?)\s*$", Any | RegexOptions.Multiline);
        if (paths.Count == 0 || paths.Any(p => !FileName(p.Groups[1].Value.Trim('"')).Equals(plugIn.Dll, StringComparison.OrdinalIgnoreCase))) return null;
        var left = Regex.Replace(section.Value, @"^[ \t]*PlugIn\w*[ \t]*=.*(?:\n|$)", "", Any | RegexOptions.Multiline);
        left = Regex.Replace(left, @"(NumberPlugIns\s*=\s*)\d+", "${1}0", Any);
        return text[..section.Index] + left + text[(section.Index + section.Length)..];
    }

    /// <summary>
    /// The program's second plug-in list. ETABS 23 and SAP2000 26 keep one in &lt;Program&gt;v&lt;number&gt;.settings as well, take
    /// what the .ini names into it, and write the .ini back with NumberPlugIns=0. On Ahmed's PC (2026-12-31 02:50) both
    /// held CSI ProMax with m_Hide true: the .ini named it again before ETABS 23 was started, and the Tools menu still
    /// left it out, and Add/Show Plugins > Add did nothing. So our entry is taken out of this list whatever
    /// it says, which leaves the two files as they are after a first install, the state ETABS 23.2 was seen to show CSI
    /// ProMax from (SAP2000 26: see <see cref="ByItsList"/>); every other plug-in's entry stays as it is. Null: ours was not there.
    /// </summary>
    private static State? Show(string folder, PlugIn plugIn, Func<bool> open, bool change)
    {
        State? state = null;
        foreach (var file in Directory.GetFiles(folder, plugIn.Program.Name + "*.settings"))
        {
            // Every byte is kept as it is: the names looked for are plain ASCII.
            if (WithoutOurs(Encoding.Latin1.GetString(File.ReadAllBytes(file)), plugIn) is not { } edited) continue;
            if (!change) return State.Missing;
            if (Busy(file, open)) return State.Open;
            var backup = file + ".before-csi-promax";
            if (!File.Exists(backup)) File.Copy(file, backup);
            File.WriteAllBytes(file, Encoding.Latin1.GetBytes(edited));
            state = State.Shown;
        }
        return state;
    }

    /// <summary>
    /// The list of recent models in the .ini, without the ones that are gone. ETABS 23.2 stops reading ETABS.ini at a recent
    /// model that is no longer there, shows only the recent models before it, and leaves out every plug-in the user added,
    /// whatever its plug-in lists say (Ahmed's PC, 2027-01-01: the fifth was a deleted run copy, and CSI ProMax stayed out
    /// of the Tools menu at every start until that line was emptied). The ones that are there move up and the rest is empty,
    /// as the program writes the list itself. A file on a drive letter that is not connected now (a stick, a network drive)
    /// is taken out too, and its name is kept beside the .ini (<see cref="AwayFile"/>) and put back at the end of the list once
    /// the file is there again. One named by its server (\\server\...) is left, as asking for it could wait long. Null: nothing to say.
    /// </summary>
    /// <param name="there">For tests: whether a file is there. Left out: asked of Windows.</param>
    internal static State? WithoutGoneFiles(string ini, Func<bool> open, bool change, Func<string, bool>? there = null)
    {
        var bytes = File.ReadAllBytes(ini);
        if (bytes.Contains((byte)0)) return null; // UTF-16: no program was seen to write its .ini so
        var text = Encoding.Latin1.GetString(bytes);
        var ask = there ?? (OperatingSystem.IsWindows() ? File.Exists : _ => true);
        var drives = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); // a drive that is not there is asked for once: a network drive can take seconds to say no
        bool There(string file) => (drives.TryGetValue(file[..3], out var on) ? on : drives[file[..3]] = there is not null || !OperatingSystem.IsWindows() || Directory.Exists(file[..3])) && ask(file);
        var away = new List<string>();
        var edited = WithoutGoneFiles(text, f =>
        {
            if (Gone(f)) return true;
            if (!OnDriveLetter(f) || There(f)) return false;
            away.Add(f);
            return true;
        });
        var kept = File.Exists(ini + AwayFile) ? File.ReadAllLines(ini + AwayFile).Where(OnDriveLetter).ToList() : [];
        var back = kept.Where(There).ToList();
        var whole = WithFiles(edited ?? text, back);
        if (whole == text && back.Count == 0) return null;
        if (!change) return edited is null ? null : State.Missing;
        if (Busy(ini, open)) return edited is null ? null : State.Open;
        // The names first: a model is never out of both lists. The program keeps ten at most, so no more are kept here.
        var left = away.Concat(kept.Except(back, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).Take(10).ToList();
        if (left.Count > 0) File.WriteAllLines(ini + AwayFile, left);
        if (whole != text)
        {
            if (!File.Exists(ini + ".before-csi-promax")) File.Copy(ini, ini + ".before-csi-promax");
            File.WriteAllBytes(ini, Encoding.Latin1.GetBytes(whole));
        }
        if (left.Count == 0) File.Delete(ini + AwayFile);
        return edited is null ? null : State.Shown;
    }

    /// <summary>Put after the .ini's name: the recent models taken out because their drive is not connected, one on a line. keep-plugins.ps1 reads and writes it too.</summary>
    internal const string AwayFile = ".recent-away";

    private static bool OnDriveLetter(string file) => Regex.IsMatch(file, @"^[A-Za-z]:\\[ -~]+$");

    /// <summary>The text with these files in the first empty places of the recent list; one that is listed already, or finds no place, is passed over.</summary>
    internal static string WithFiles(string text, IEnumerable<string> files)
    {
        foreach (var file in files)
        {
            var lines = Regex.Matches(text, RecentLine, RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (lines.Any(l => l.Groups[2].Value.Equals(file, StringComparison.OrdinalIgnoreCase)) || lines.FirstOrDefault(l => l.Groups[2].Length == 0) is not { } empty) continue;
            text = text[..empty.Index] + empty.Groups[1].Value + file + text[(empty.Index + empty.Length)..];
        }
        return text;
    }

    private const string RecentLine = @"^([ \t]*InputFilePath\d+[ \t]*=)[ \t]*([^\r\n]*?)[ \t]*(?=\r?$)";

    /// <summary>The same on a text, with <paramref name="gone"/> saying which file is gone; null when none is.</summary>
    internal static string? WithoutGoneFiles(string text, Func<string, bool> gone)
    {
        var lines = Regex.Matches(text, RecentLine, RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).ToList();
        var kept = lines.Select(l => l.Groups[2].Value).Where(f => f.Length > 0 && !gone(f)).ToList();
        if (kept.Count == lines.Count(l => l.Groups[2].Length > 0)) return null;
        for (var i = lines.Count - 1; i >= 0; i--)
            text = text[..lines[i].Index] + lines[i].Groups[1].Value + (i < kept.Count ? kept[i] : "") + text[(lines[i].Index + lines[i].Length)..];
        return text;
    }

    /// <summary>True for a file on a fixed drive of this PC that is not there. A name with letters outside plain ASCII may be read wrong here, so it counts as there.</summary>
    private static bool Gone(string file)
    {
        if (!Regex.IsMatch(file, @"^[A-Za-z]:\\[ -~]*$")) return false;
        try { return new DriveInfo(file[..1]) is { DriveType: DriveType.Fixed, IsReady: true } && !File.Exists(file); }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The PlugIn element of a .settings file: a list of strings, each a plug-in written as XML, so escaped twice.</summary>
    internal static readonly Regex SettingsList = new(@"<PlugIn>.*?</PlugIn>", RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>The .settings text without our entry, told by its file, or by its name when it has no path; null when there is none.</summary>
    internal static string? WithoutOurs(string text, PlugIn plugIn)
    {
        var list = SettingsList.Match(text);
        if (!list.Success) return null;
        var kept = SettingsEntry.Replace(list.Value, m => IsOurs(m.Groups[1].Value, plugIn) ? "" : m.Value);
        if (kept == list.Value) return null;
        // A list with nothing left in it, as the program itself writes one.
        kept = Regex.Replace(kept, @"(&lt;ArrayOfString[^&]*)&gt;\s*&lt;/ArrayOfString&gt;", "$1 /&gt;");
        return text[..list.Index] + kept + text[(list.Index + list.Length)..];
    }

    /// <summary>
    /// True when a settings file must wait: its program is open and wrote the file in the last seconds, so it may be
    /// writing still. A program that is open does not hold a repair up otherwise: it reads its lists when it starts and
    /// writes them only when it closes the normal way, so one left open for days, or closed by force, would keep CSI
    /// ProMax out of every window opened after it (Ahmed's PC, 2027-01-01). Asked after the file was read, so a write in
    /// between is seen too, and what the program wrote is never lost.
    /// </summary>
    private static bool Busy(string file, Func<bool> open) => DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < TimeSpan.FromSeconds(20) && open();

    private static string FileName(string path) => path.Replace('\\', '/').Split('/').Last();

    /// <summary>
    /// True when this version of the program is open, or may be. The version is told from the folder the program runs from
    /// (...\ETABS 23\ETABS.exe); a window whose folder cannot be read counts as open.
    /// </summary>
    /// <summary>Whether an open copy of the program's version <paramref name="number"/> has CSI ProMax's plug-in file loaded.</summary>
    private static bool HasPlugInLoaded(CsiProgram program, int number)
    {
        if (!OperatingSystem.IsWindows()) return false;
        var dll = PlugIns.First(p => p.Program.Key == program.Key).Dll;
        Process[] running;
        try { running = Process.GetProcessesByName(program.ProcessName); }
        catch (InvalidOperationException) { return false; }
        try
        {
            foreach (var process in running)
                try
                {
                    if (LabelOfFolder(System.IO.Path.GetDirectoryName(process.MainModule?.FileName ?? "")) != $"{program.Name} {number}") continue;
                    foreach (ProcessModule module in process.Modules)
                        // A live update renames the file in use (CsiProMaxPlugin.dll.old-xxxxxxxx): still the plug-in.
                        if (System.IO.Path.GetFileName(module.FileName) is var name && (string.Equals(name, dll, StringComparison.OrdinalIgnoreCase) || name.StartsWith(dll + ".old", StringComparison.OrdinalIgnoreCase))) return true;
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { /* a process this one may not look into */ }
        }
        finally { foreach (var process in running) process.Dispose(); }
        return false;
    }

    private static bool IsOpen(CsiProgram program, int number)
    {
        Process[] running;
        try { running = Process.GetProcessesByName(program.ProcessName); }
        catch (InvalidOperationException) { return true; }
        try
        {
            foreach (var process in running)
            {
                // A process left behind with no window (the program hung on closing, hours ago) never writes its
                // settings again, and its user cannot find it to close it: it does not count as the program being open.
                if (LeftBehind(Window(process), Started(process), DateTime.Now)) continue;
                string file;
                try { file = process.MainModule?.FileName ?? ""; }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { return true; }
                var version = Regex.Match(file, $@"[\\/]{Regex.Escape(program.Name)} ?(\d+)[\\/]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (!version.Success || int.Parse(version.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) == number) return true;
            }
            return false;
        }
        finally { foreach (var process in running) process.Dispose(); }
    }

    /// <summary>
    /// True for a process of the program that is not the program being open: it has no window and started more than
    /// ten minutes ago (a program that is starting has no window for some seconds, and counts as open). A process whose
    /// window or start time cannot be read counts as open.
    /// </summary>
    internal static bool LeftBehind(bool? hasWindow, DateTime? started, DateTime now) =>
        hasWindow == false && started is { } at && now - at > TimeSpan.FromMinutes(10);

    /// <summary>True when the process shows a window of its own: a main window with a title.</summary>
    internal static bool HasWindow(bool handle, string? title) => handle && !string.IsNullOrWhiteSpace(title);

    private static bool? Window(Process process)
    {
        // A window a person can see has a title. SAP2000 26 left behind keeps a hidden helper window with none
        // ("Internet Explorer_Hidden", size 0), which Windows still names as its main window (seen 2026-11-25).
        try { return HasWindow(process.MainWindowHandle != IntPtr.Zero, process.MainWindowTitle); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { return null; }
    }

    private static DateTime? Started(Process process)
    {
        try { return process.StartTime; }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { return null; }
    }

    /// <summary>What a look at the lists found, in lines for a message: the ones that need the engineer first.</summary>
    public static string Summary(IReadOnlyList<Entry> entries) =>
        entries.Count == 0
            ? "No ETABS, SAFE or SAP2000 has kept its settings for this Windows user yet. Open the program once and close it; CSI ProMax adds itself to its Tools menu at its next start." // ETABS itself
            : string.Join("\n", entries.OrderBy(e => e.Listed).ThenBy(e => e.Label, StringComparer.OrdinalIgnoreCase).Select(e => e.Says));
}
