using System.Diagnostics;
using System.Windows.Automation;

namespace CsiProMax.Assistant.Etabs;

/// <summary>
/// Runs a command from a CSI program's own main menu, as a person would pick it, through Windows UI Automation. For the
/// commands the program's API has no call for: ETABS 23 has no StartDesign for shear walls (reflection on ETABSv1.dll,
/// Ahmed's PC 2026-11-26), and its main menu is a WinForms MenuStrip ("msMain") that answers no Win32 menu message
/// (GetMenu gives 0). Ahmed: no "known gap" for an installed, licensed program; the workaround is built in.
/// </summary>
public static class MenuCommand
{
    /// <summary>A menu item's words as the program shows them, without its access key, "..." or shortcut, for comparing.</summary>
    public static string Norm(string text)
    {
        var t = text.Replace("&", "").Replace("...", "").Replace("…", "");
        var tab = t.IndexOf('\t');
        if (tab >= 0) t = t[..tab];
        return new string(t.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToLowerInvariant();
    }

    /// <summary>True when a menu item's words are the ones asked for (the start is enough: "Start Design/Check" for
    /// "Start Design/Check of Structure").</summary>
    public static bool Matches(string shown, string wanted)
    {
        var s = Norm(shown); var w = Norm(wanted);
        return s.Length > 0 && w.Length > 0 && (s == w || s.StartsWith(w, StringComparison.Ordinal));
    }

    /// <summary>
    /// Picks path (e.g. Design, Shear Wall Design, Start Design/Check) in the main menu of the process. Returns null when
    /// it was picked, else why not, in words for the report. It never closes, types into or picks anything else.
    /// </summary>
    /// <summary>A path's first word for a button in the program's status bar instead of its main menu.</summary>
    public const string StatusBar = "Status Bar";

    public static string? Pick(int processId, IReadOnlyList<string> path, TimeSpan? wait = null)
    {
        if (!OperatingSystem.IsWindows()) return "menus are picked on Windows only";
        if (path.Count == 0) return "no menu path given"; Times = "";
        var most = wait ?? TimeSpan.FromSeconds(10);
        try
        {
            using var p = Process.GetProcessById(processId);
            var window = p.MainWindowHandle;
            if (window == IntPtr.Zero) window = Hidden(processId);
            if (window == IntPtr.Zero) return "the program has no main window";
            // A hidden window (the Engine's program) opens no drop-down: it is shown, not brought forward, while the menu
            // is picked, then hidden again.
            var shown = !IsWindowVisible(window) && ShowWindow(window, 4 /* SW_SHOWNOACTIVATE */) is var _ && IsWindowVisible(window);
            // So does a minimised one, put up for the pick and minimised again after.
            using var up = ScratchDialogs.WhileUp(processId);
            // And a narrow one, whose menu bar leaves its last menus out.
            using var wide = ScratchDialogs.WhileWide(processId);
            try { return OnItsOwn(p, step => PickIn(window, path, processId, most, step)); }
            finally { if (shown) ShowWindowAsync(window, 0 /* SW_HIDE */); } // asked, not waited for: the program may hang
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return $"the menu could not be picked ({ex.GetType().Name}: {ex.Message})";
        }
    }

    /// <summary>What Limited's work says when it presses the last item: from here the command itself runs.</summary>
    internal const string Pressing = "pressing the command";

    /// <summary>
    /// The pick on a thread of its own, never on the caller's: the Engine's run is on a window's kind of thread (STA), where
    /// UI Automation can wait for ever (design check in ETABS, 2026-12-24: 6 minutes at the shear wall menu, both programs idle).
    /// </summary>
    private static string? OnItsOwn(Process program, Func<Action<string>, string?> pick)
    {
        // A program busy with the command it was given does not answer its window's messages.
        bool Busy() { program.Refresh(); return !program.HasExited && !program.Responding; }
        var tries = 0;
        var said = new List<string>();
        try
        {
            return Again(() =>
            {
                // While it is picked the window is not put behind; once the command is pressed it may be.
                using var still = ScratchDialogs.Picking();
                var (clock, at) = (Stopwatch.StartNew(), "");
                void Note() { lock (said) { if (at.Length > 0) said.Add($"{at} {clock.Elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} s"); clock.Restart(); } }
                var answer = Limited(step => pick(s => { step(s); Note(); at = s; if (s == Pressing) still.Dispose(); }), TimeSpan.FromSeconds(tries++ == 0 ? 45 : 75), TimeSpan.FromSeconds(20), Busy);
                lock (said) if (answer is not null) said.Add("no: " + answer);
                return answer;
            }, Busy, TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(3));
        }
        finally { lock (said) Times = string.Join(", ", said.Distinct()); }
    }

    /// <summary>How long each step of the last pick took, for the Run's lines: the walls took ETABS 1 s and the search for their menu 26 to 90 s (the PC, 2027-01-02).</summary>
    public static string Times { get; private set; } = "";

    /// <summary>What a pick says that did not come to its end though nothing was pressed: it is made again.</summary>
    internal const string NoAnswer = "the program's menu did not answer in";
    internal const string NotOpened = "it showed no items at all";

    /// <summary>
    /// Waits for the work a picked command started: until the program has used hardly any processor time for a few seconds, for an
    /// hour at the most. ETABS answered one call while it still designed a large model's shear walls; the next one did not come
    /// back in 3 minutes, and the Run stopped with the walls designed and no results (large timed run, 2026-12-31). A box that
    /// waits for an answer uses none, so it is not waited for here.
    /// </summary>
    public static void UntilDone(Func<TimeSpan?> used) => Idle(used, TimeSpan.FromSeconds(1), 4, TimeSpan.FromHours(1));

    /// <summary>The processor time a program has used; null when it has ended or can't be looked at.</summary>
    internal static TimeSpan? UsedBy(int processId)
    {
        try { using var p = Process.GetProcessById(processId); return p.HasExited ? null : p.TotalProcessorTime; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { return null; }
    }

    /// <summary>
    /// Waits until the program shows the tables of the design it was started on. True once it lists them, has been quiet for a look and lists the
    /// same again: a large model's ETABS answered one call in the middle of its wall design (2026-12-31), and half a design is never taken. False
    /// when it has been quiet for eight looks without any, has ended, has failed, has not answered while it did nothing for so long
    /// (silent), or the time is over: the caller then waits as it does for every other design.
    /// </summary>
    internal static bool Shown(Func<IReadOnlyList<string>> tables, Func<TimeSpan?> used, TimeSpan look, TimeSpan most, TimeSpan silent)
    {
        var since = Stopwatch.StartNew();
        // Whether the program used under a tenth of one processor for a look; null when it has ended.
        bool? Quiet(Func<bool> wait)
        {
            var (before, at) = (used(), since.Elapsed);
            wait();
            return before is { } b && used() is { } now ? (now - b).TotalMilliseconds < (since.Elapsed - at).TotalMilliseconds / 10 : null;
        }
        bool Look() { Thread.Sleep(look); return true; }
        IReadOnlyList<string>? Ask()
        {
            var asked = Task.Run(tables);
            var still = TimeSpan.Zero;
            try
            {
                while (true)
                {
                    var (done, at) = (false, since.Elapsed);
                    if (Quiet(() => done = asked.Wait(look)) is not { } quiet) return done ? asked.Result : null;
                    if (done) return asked.Result;
                    still = quiet ? still + (since.Elapsed - at) : TimeSpan.Zero;
                    if (still > silent || since.Elapsed > most) { _ = asked.ContinueWith(t => t.Exception, TaskScheduler.Default); return null; }
                }
            }
            catch (AggregateException ex) when (ex.InnerException is EtabsException) { return null; }
        }
        for (var looks = 0; looks < 8 && since.Elapsed < most;)
        {
            if (Ask() is not { } first || Quiet(Look) is not { } quiet) return false;
            if (first.Count > 0 && quiet) { if (Ask() is not { } again) return false; if (again.SequenceEqual(first)) return true; }
            looks = quiet && first.Count == 0 ? looks + 1 : 0;
        }
        return false;
    }

    /// <summary>True once the work has used under a tenth of one processor for so many looks in a row; false when the time was over. Null of used: the program ended.</summary>
    internal static bool Idle(Func<TimeSpan?> used, TimeSpan look, int looks, TimeSpan most)
    {
        var since = Stopwatch.StartNew(); var quiet = 0;
        var (before, at) = (used(), since.Elapsed);
        while (before is not null && quiet < looks)
        {
            if (since.Elapsed > most) return false;
            Thread.Sleep(look);
            var (now, seen) = (used(), since.Elapsed);
            if (now is null) return true;
            quiet = (now.Value - before.Value).TotalMilliseconds < (seen - at).TotalMilliseconds / 10 ? quiet + 1 : 0;
            (before, at) = (now, seen);
        }
        return true;
    }

    /// <summary>What Windows says when a program was too busy to answer about its menu ("Operation timed out").</summary>
    internal const string TooBusy = "0x80131505";

    /// <summary>
    /// Picks again when the program was too busy to answer, up to a time: ETABS had just designed the large building's concrete
    /// frames, its window did not answer, and the shear walls were left without a design (2026-12-30). Nothing had been pressed then.
    /// </summary>
    internal static string? Again(Func<string?> pick, Func<bool> busy, TimeSpan most, TimeSpan pause)
    {
        var since = Stopwatch.StartNew();
        while (true)
        {
            while (busy() && since.Elapsed < most) Thread.Sleep(Math.Min(500, (int)pause.TotalMilliseconds));
            if (pick() is not { } why) return null;
            if (!(why.Contains(TooBusy, StringComparison.Ordinal) || why.Contains(NoAnswer, StringComparison.Ordinal) || why.Contains(NotOpened, StringComparison.Ordinal)) || since.Elapsed >= most) return why;
            Thread.Sleep(pause);
        }
    }

    /// <summary>
    /// Runs a pick with a limit, and says at which step it stood when it did not come back. Once the last item is pressed
    /// the command itself runs and the press may not come back until it is done: it is waited for while the program is
    /// busy, and taken as picked once the program has been free for idle.
    /// </summary>
    internal static string? Limited(Func<Action<string>, string?> pick, TimeSpan most, TimeSpan idle, Func<bool> busy)
    {
        var at = "starting"; string? said = null; Exception? failed = null;
        // One given up on presses nothing any more when it comes back later: the next try does, and a design is never started twice.
        var (gate, gone) = (new object(), false);
        void Step(string s) { lock (gate) { if (gone) throw new OperationCanceledException("given up"); at = s; } }
        var thread = new Thread(() => { try { said = pick(Step); } catch (Exception ex) when (ex is not OutOfMemoryException) { failed = ex; } }) { IsBackground = true, Name = "CSI ProMax menu" };
        if (OperatingSystem.IsWindows()) thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        var since = Stopwatch.StartNew(); Stopwatch? free = null;
        while (!thread.Join(100))
        {
            if (Volatile.Read(ref at) != Pressing)
            {
                if (since.Elapsed > most) lock (gate) if (at != Pressing) { gone = true; return $"{NoAnswer} {most.TotalSeconds:0} seconds ({at})"; }
                continue;
            }
            if (busy()) free = null;
            else if ((free ??= Stopwatch.StartNew()).Elapsed > idle) return null;
        }
        // the last item was pressed and the program was too busy with it to say so: it runs
        if (Volatile.Read(ref at) == Pressing && said?.Contains(TooBusy, StringComparison.Ordinal) == true)
        {
            for (free = null; (free?.Elapsed ?? TimeSpan.Zero) <= idle; Thread.Sleep(100)) if (busy()) free = null; else free ??= Stopwatch.StartNew();
            return null;
        }
        return failed is null ? said : $"the menu could not be picked ({failed.GetType().Name}: {failed.Message})";
    }

    private static string? PickIn(IntPtr window, IReadOnlyList<string> path, int processId, TimeSpan most, Action<string> step)
    {
        step("looking for the main menu");
        try
        {
            var main = AutomationElement.FromHandle(window);
            // "Status Bar", then a button there (ETABS's and SAFE's "Units..."), then the items of the menu it opens.
            if (path[0] == StatusBar)
            {
                if (path.Count < 2) return "no status bar button given";
                var button = FindIn(main, path[1], processId, most, ControlType.Button, ControlType.SplitButton, ControlType.MenuItem);
                if (button is null) return $"the status bar has no \"{path[1]}\"";
                if (button.TryGetCurrentPattern(InvokePattern.Pattern, out var press)) ((InvokePattern)press).Invoke();
                else if (button.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var drop)) ((ExpandCollapsePattern)drop).Expand();
                else return $"\"{path[1]}\" cannot be pressed";
                for (var i = 2; i < path.Count; i++)
                {
                    var item = Find(main, path[i], processId, most);
                    if (item is null) return $"\"{path[1]}\" shows no \"{path[i]}\"";
                    if (i == path.Count - 1)
                    {
                        if (item.TryGetCurrentPattern(InvokePattern.Pattern, out var inv)) { step(Pressing); ((InvokePattern)inv).Invoke(); return null; }
                        return $"\"{path[i]}\" cannot be picked";
                    }
                    if (item.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var ec)) ((ExpandCollapsePattern)ec).Expand();
                }
                return null;
            }
            // Straight after another design the process's main window is still that design's own progress window ("Cancel SteelJoist
            // Design/Check"), with no menu in it, and the walls were left undesigned (walls-composite, 2026-12-30): the window
            // with the menu is waited for, in every window of the program, until it takes input again.
            var menu = BarOf(window) ?? MenuOf(main);
            for (var until = DateTime.UtcNow + most * 4; menu is null && DateTime.UtcNow < until;)
            {
                step("waiting for the window with the main menu");
                Thread.Sleep(500);
                menu = BarOf(window) ?? MenuOf(AutomationElement.FromHandle(window));
                foreach (AutomationElement top in Tops(processId))
                    if (menu is null && top.Current.IsEnabled) menu = MenuOf(top);
            }
            if (menu is null) return "no main menu was found in the program's window";
            AutomationElement under = menu;
            var opened = new List<AutomationElement>();
            for (var i = 0; i < path.Count; i++)
            {
                step($"looking for \"{path[i]}\"");
                var item = Near(under, path[i], processId, window, TimeSpan.FromSeconds(3), i, out var absent) ?? (absent ? null : Find(under, path[i], processId, most));
                // A WinForms drop-down that Expand did not open (the window not in front) is opened as a click opens it.
                if (item is null && !absent && i > 0 && under.TryGetCurrentPattern(InvokePattern.Pattern, out var click))
                {
                    try { ((InvokePattern)click).Invoke(); } catch (InvalidOperationException) { }
                    item = Find(under, path[i], processId, most);
                }
                if (item is null) { var said = $"the menu has no \"{path[i]}\"" + (i > 0 ? $" under \"{path[i - 1]}\"" : "") + Shows(under, processId, window); Close(opened); return said; }
                if (!item.Current.IsEnabled) { Close(opened); return $"\"{string.Join(" > ", path.Take(i + 1))}\" is greyed out"; }
                if (i == path.Count - 1)
                {
                    if (item.TryGetCurrentPattern(InvokePattern.Pattern, out var inv)) { step(Pressing); ((InvokePattern)inv).Invoke(); return null; }
                    return $"\"{path[i]}\" cannot be picked";
                }
                step($"opening \"{path[i]}\"");
                if (item.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var ec)) ((ExpandCollapsePattern)ec).Expand();
                else if (item.TryGetCurrentPattern(InvokePattern.Pattern, out var open)) ((InvokePattern)open).Invoke();
                else { Close(opened); return $"\"{path[i]}\" does not open"; }
                opened.Add(item);
                under = item;
            }
            return "the menu path ran out";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or ElementNotAvailableException or ElementNotEnabledException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException or TimeoutException)
        {
            return $"the menu could not be picked ({ex.GetType().Name}: {ex.Message}{((uint)ex.HResult == 0x80131505 && !ex.Message.Contains(TooBusy, StringComparison.Ordinal) ? $" ({TooBusy})" : "")})";
        }
    }

    /// <summary>
    /// The windows of the program on the screen, by Windows's own list. Asked of the desktop through UI Automation they took 26 to 90 s: every window of
    /// every program is asked then, also those that do not answer (the PC, 2027-01-02).
    /// </summary>
    private static List<AutomationElement> Tops(int processId, IntPtr except = default)
    {
        var found = new List<IntPtr>();
        EnumWindows((w, _) => { GetWindowThreadProcessId(w, out var owner); if (owner == (uint)processId && w != except && IsWindowVisible(w)) found.Add(w); return true; }, IntPtr.Zero);
        var all = new List<AutomationElement>();
        foreach (var w in found)
            try { all.Add(AutomationElement.FromHandle(w)); }
            catch (ElementNotAvailableException) { } // closed meanwhile
        return all;
    }

    /// <summary>Whether the drop-down an item is looked for in is open: the first item's under the main menu is the first one, its own menu's the second. The items
    /// can also stand right under the menu that was opened (<paramref name="own"/>, ETABS Plus 2027-01-02): then it is open too.</summary>
    internal static bool Open(int dropDowns, int depth, bool own = false) => depth > 0 && (own || dropDowns >= depth);

    /// <summary>The main menu by its own window, which is found at once: a look through all that a program's window shows took most of a minute.</summary>
    private static AutomationElement? BarOf(IntPtr window)
    {
        AutomationElement? bar = null;
        EnumChildWindows(window, (child, _) =>
        {
            if (!IsWindowVisible(child) || !GetWindowRect(child, out var r) || r.Bottom - r.Top is <= 0 or > 120 || r.Right - r.Left < 200) return true;
            try { if (AutomationElement.FromHandle(child) is { } e && e.Current.AutomationId == "msMain") bar = e; }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or ElementNotAvailableException or System.Runtime.InteropServices.COMException or TimeoutException) { }
            return bar is null;
        }, IntPtr.Zero);
        return bar;
    }

    /// <summary>
    /// The item right under a menu, or in a drop-down that is open: those are small windows of their own, and only their own items are looked at, never
    /// the program's whole window (<see cref="Find"/>, for a menu built otherwise). <paramref name="absent"/>: its drop-down is open, the
    /// <paramref name="depth"/>th, and has shown other items for a second, so the program has no such item. It was looked for 25 s more, with ETABS
    /// in front all the while (Concrete Shell Design in ETABS Plus, W78t at the PC, 2027-01-02).
    /// </summary>
    private static AutomationElement? Near(AutomationElement under, string name, int processId, IntPtr main, TimeSpan most, int depth, out bool absent)
    {
        absent = false;
        var looked = 0;
        var items = new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.SplitButton));
        AutomationElement? In(AutomationElement of, out bool any)
        {
            any = false;
            var ask = new CacheRequest();
            ask.Add(AutomationElement.NameProperty);
            using (ask.Activate())
                foreach (AutomationElement e in of.FindAll(TreeScope.Children, items))
                {
                    any = true;
                    if (Matches(e.Cached.Name, name)) return e;
                }
            return null;
        }
        for (var since = Stopwatch.StartNew(); ; Thread.Sleep(100))
        {
            var drops = 0;
            if (In(under, out var shows) is { } own) return own;
            foreach (var drop in Tops(processId, main))
                try { if (In(drop, out var any) is { } there) return there; if (any) drops++; }
                catch (ElementNotAvailableException) { } // closed meanwhile
            looked = Open(drops, depth, shows) ? looked + 1 : 0;
            if (looked >= 5 && since.Elapsed > TimeSpan.FromSeconds(1)) { absent = true; return null; }
            if (since.Elapsed > most) return null;
        }
    }

    private static AutomationElement? MenuOf(AutomationElement window) =>
        window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "msMain"))
        ?? window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuBar));

    /// <summary>
    /// Closes the drop-downs a pick opened and picked nothing from, the last first. Left open beside a grey Start, the first item
    /// of Concrete Shell Design was taken later and its preferences form stood open in ETABS (walls-composite, 2026-12-30).
    /// </summary>
    private static void Close(List<AutomationElement> opened)
    {
        foreach (var item in Enumerable.Reverse(opened))
            try { if (item.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var ec)) ((ExpandCollapsePattern)ec).Collapse(); }
            catch (Exception ex) when (ex is InvalidOperationException or ElementNotAvailableException or ElementNotEnabledException or System.Runtime.InteropServices.COMException) { }
    }

    /// <summary>
    /// The items the menu showed instead, for the report: on 0.4.73 (Ahmed's PC) "Shear Wall Design" was not found under
    /// "Design" in ETABS 23.2 Plus, and the report could not say what was there.
    /// </summary>
    private static string Shows(AutomationElement under, int processId, IntPtr main)
    {
        try
        {
            var items = new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.SplitButton));
            var names = new List<string>();
            foreach (AutomationElement e in under.FindAll(TreeScope.Descendants, items)) names.Add(e.Current.Name);
            foreach (AutomationElement top in Tops(processId, main))
                foreach (AutomationElement e in top.FindAll(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.ProcessIdProperty, processId), items))) names.Add(e.Current.Name);
            var shown = names.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().Take(60).ToList();
            return shown.Count == 0 ? $"; {NotOpened} (its drop-down did not open)" : "; it showed: " + string.Join(" | ", shown);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or ElementNotAvailableException or System.Runtime.InteropServices.COMException) { return ""; }
    }

    /// <summary>The largest top-level window of the process with no owner: a hidden program's main window.</summary>
    private static IntPtr Hidden(int processId)
    {
        var best = IntPtr.Zero; long most = 0;
        EnumWindows((w, _) =>
        {
            GetWindowThreadProcessId(w, out var owner);
            if (owner == (uint)processId && GetWindow(w, 4 /* GW_OWNER */) == IntPtr.Zero && GetWindowRect(w, out var r))
            {
                var area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
                if (area > most) { most = area; best = w; }
            }
            return true;
        }, IntPtr.Zero);
        return best;
    }

    private delegate bool Each(IntPtr window, IntPtr data);
    private struct Rect { public int Left, Top, Right, Bottom; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumWindows(Each each, IntPtr data);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr window, Each each, IntPtr data);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint cmd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int cmd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int cmd);

    /// <summary>The item under a menu (its drop-down opens in a window of its own, so the program's windows are looked in
    /// too), looked for until it shows or the wait is over.</summary>
    private static AutomationElement? Find(AutomationElement under, string name, int processId, TimeSpan most) =>
        FindIn(under, name, processId, most, ControlType.MenuItem, ControlType.SplitButton);

    private static AutomationElement? FindIn(AutomationElement under, string name, int processId, TimeSpan most, params ControlType[] types)
    {
        var items = new OrCondition(types.Select(t => (Condition)new PropertyCondition(AutomationElement.ControlTypeProperty, t)).Append(Condition.FalseCondition).ToArray());
        var until = DateTime.UtcNow + most;
        do
        {
            foreach (AutomationElement e in under.FindAll(TreeScope.Descendants, items))
                if (Matches(e.Current.Name, name)) return e;
            var mine = new AndCondition(new PropertyCondition(AutomationElement.ProcessIdProperty, processId), items);
            foreach (AutomationElement top in Tops(processId))
                foreach (AutomationElement e in top.FindAll(TreeScope.Descendants, mine))
                    if (Matches(e.Current.Name, name)) return e;
            Thread.Sleep(250);
        } while (DateTime.UtcNow < until);
        return null;
    }
}
