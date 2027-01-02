using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace CsiProMax.Host;

/// <summary>
/// A CSI ProMax window that shows one of its pages (the Modeler's 3D view, the 3D view beside a CSI program, the
/// Viewer) with the Edge WebView2 that Windows already has: no tabs, no address bar, CSI ProMax's name and icon in the
/// title bar and the taskbar, so it is a program of its own and not a browser. One window per page: asked again, the
/// open one comes forward. Links that leave CSI ProMax's page open in the browser. If the page's drawing process
/// fails, the page is loaded again (the Modeler's model is in CSI ProMax, not in the page, so nothing is lost).
/// </summary>
internal sealed class WebWindow : Window
{
    private static readonly Dictionary<string, WebWindow> Open = new(StringComparer.OrdinalIgnoreCase);
    private static bool? _available;

    /// <summary>What a click on the Update bar of a page's window does in this process; null for no bar.</summary>
    internal static Action? UpdateClick { get; set; }

    private readonly string _address;
    private readonly WebPages.Kind _kind;

    /// <summary>Makes WebPages show pages here. Called once at start, on the window's thread.</summary>
    public static void Install()
    {
        if (!OperatingSystem.IsWindows()) return;
        WebPages.Show = ShowOnUi;
    }

    /// <summary>True when this PC has the WebView2 Runtime (it comes with Windows 10 and 11, and with Edge).</summary>
    internal static bool Available()
    {
        if (_available is { } known) return known;
        _available = RuntimeVersion().Length > 0;
        return _available.Value;
    }

    /// <summary>Set when a page could not be drawn on this PC after all: later pages go outside at once.</summary>
    internal static void NotAvailable() => _available = false;

    /// <summary>The WebView2 Runtime's version on this PC, or "" (the field test says it).</summary>
    internal static string RuntimeVersion()
    {
        try { return CoreWebView2Environment.GetAvailableBrowserVersionString() ?? ""; }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or DllNotFoundException or BadImageFormatException or System.Runtime.InteropServices.COMException or TypeLoadException or System.IO.FileNotFoundException) { return ""; }
    }

    private static WebPages.Way ShowOnUi(string address, WebPages.Kind kind)
    {
        var ui = Application.Current?.Dispatcher;
        if (ui is null || !Available()) return WebPages.OpenOutside(address);
        if (ui.CheckAccess()) ShowHere(address, kind);
        else ui.Invoke(() => ShowHere(address, kind));
        return WebPages.Way.Window;
    }

    /// <summary>The open window of a page, if there is one (the field test looks at it).</summary>
    internal static WebWindow? Find(string address) => Open.TryGetValue(address, out var window) ? window : null;

    internal static Window ShowHere(string address, WebPages.Kind kind)
    {
        // The Modeler's 3D view is inside the Modeler's own window: that window comes forward.
        if (kind == WebPages.Kind.ModelerView && MainWindow.Current is { HasModelView: true } main)
        {
            main.Surface();
            return main;
        }
        if (Open.TryGetValue(address, out var open))
        {
            open.Surface();
            return open;
        }
        var window = new WebWindow(address, kind);
        Open[address] = window;
        window.Show();
        if (WebPages.Maximised(kind)) window.WindowState = WindowState.Maximized;
        window.Activate();
        return window;
    }

    private WebWindow(string address, WebPages.Kind kind)
    {
        _address = address;
        _kind = kind;
        Title = WebPages.Title(kind, Csi.Name);
        if (CsiProMax.UI.Brand.Icon is { } icon) Icon = icon;
        var area = SystemParameters.WorkArea;
        Width = Math.Min(1400, area.Width * 0.9);
        Height = Math.Min(900, area.Height * 0.9);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0));
        var pane = new WebPane(address, kind);
        _pane = pane;
        pane.Failed += () => Close();
        // The same Update bar as the chat's window, across the top: one click, and the page's window is not lost.
        if (UpdateClick is { } click)
        {
            var layout = new DockPanel();
            var bar = CsiProMax.UI.UpdateBar.Build(click);
            DockPanel.SetDock(bar, Dock.Top);
            layout.Children.Add(bar);
            layout.Children.Add(pane);
            Content = layout;
        }
        else Content = pane;
        Closed += (_, _) =>
        {
            Open.Remove(_address);
            pane.Dispose();
        };
    }

    private readonly WebPane _pane;

    /// <summary>Loads the page again from its file (the Viewer, when the pack it shows was written again).</summary>
    internal void ReloadPage() => _pane.Reload();

    private void Surface()
    {
        if (WindowState == WindowState.Minimized) WindowState = WebPages.Maximised(_kind) ? WindowState.Maximized : WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }
}

/// <summary>
/// One CSI ProMax page drawn by WebView2, as a part of a window: the whole of a WebWindow, or the Modeler window's
/// model view beside its chat. Only CSI ProMax's page loads in it (other links go to the browser); a failed drawing
/// process loads the page again; when WebView2 cannot start here the page goes to Edge's app window and Failed is
/// raised. When the page has loaded, a note is left for the field test (WebPages.NoteShown).
/// </summary>
internal sealed class WebPane : Border, IDisposable
{
    private readonly string _address;
    private readonly WebPages.Kind _kind;
    private WebView2 _web;
    private readonly PageFailures _failures = new();
    private bool _said, _left; // the page is loaded again after a failure and says so; it was left and the user told
    private CoreWebView2Environment? _environment; // the browser the page runs in, shared by its panels' windows

    /// <summary>The page could not be drawn here (it was opened outside instead).</summary>
    public event Action? Failed;

    public string Address => _address;

    public WebPane(string address, WebPages.Kind kind)
    {
        _address = address;
        _kind = kind;
        // The page's own colour (ETABS's forms), so it never flashes white or black while it loads.
        Background = new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0));
        Child = _web = NewWeb();
        var started = false;
        Loaded += async (_, _) =>
        {
            if (started) return;
            started = true;
            await StartAsync();
        };
    }

    private WebView2 NewWeb()
    {
        var web = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(0xF0, 0xF0, 0xF0) };
        web.CoreWebView2InitializationCompleted += Ready;
        return web;
    }

    /// <summary>
    /// The browser itself ended. Every CSI ProMax window on this PC shares one (the same data folder, so many Engine windows
    /// stay light), and a control whose browser is gone cannot load anything: each window makes a new one and its page
    /// comes back. The models are in the windows' own processes and are not touched (2027-01-02).
    /// </summary>
    private async Task AgainAsync()
    {
        foreach (var panel in Window.GetWindow(this)?.OwnedWindows.OfType<PanelWindow>().ToList() ?? []) panel.Close();
        CsiProMax.UI.Brand.ThemeChanged -= ShowTheme;
        var old = _web;
        old.CoreWebView2InitializationCompleted -= Ready;
        Child = _web = NewWeb();
        try { old.Dispose(); } catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
        await StartAsync();
    }

    /// <summary>The page says its window may close (MainWindow asks it first when the model has changes not saved).</summary>
    public event Action? CloseAsked;

    /// <summary>Asks the page to put "Save current changes?" to the engineer. False when it does not answer within three seconds.</summary>
    public async Task<bool> AskToCloseAsync()
    {
        try
        {
            if (_web.CoreWebView2 is not { } core) return false;
            var asked = core.ExecuteScriptAsync("!!(window.cpmAskClose && window.cpmAskClose())");
            return await Task.WhenAny(asked, Task.Delay(3000)) == asked && await asked == "true";
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { return false; }
    }

    public void Dispose()
    {
        CsiProMax.UI.Brand.ThemeChanged -= ShowTheme;
        try { _web.Dispose(); } catch (InvalidOperationException) { }
    }

    private void ShowTheme(bool dark)
    {
        try
        {
            if (_web.CoreWebView2 is { } core)
                core.Profile.PreferredColorScheme = dark ? CoreWebView2PreferredColorScheme.Dark : CoreWebView2PreferredColorScheme.Light;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
    }

    /// <summary>Loads the page again (View > Reload, or after its process failed).</summary>
    /// <summary>How many times a page finished loading in this process (the crash test counts them).</summary>
    internal static int PagesLoaded { get; private set; }
    private static WeakReference<WebPane>? _latest;

    /// <summary>The crash test: the drawing process of the last page ends, by the browser's own command for that.</summary>
    internal static bool CrashLatest()
    {
        if (_latest is null || !_latest.TryGetTarget(out var pane) || pane._web.CoreWebView2 is not { } core) return false;
        _ = core.CallDevToolsProtocolMethodAsync("Page.crash", "{}");
        return true;
    }

    public void Reload()
    {
        try { _web.Reload(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
    }

    private async Task StartAsync()
    {
        try
        {
            System.IO.Directory.CreateDirectory(WebPages.DataFolder);
            var environment = await CoreWebView2Environment.CreateAsync(null, WebPages.DataFolder);
            _environment = environment;
            await _web.EnsureCoreWebView2Async(environment);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            GiveUp(ex);
        }
    }

    /// <summary>The page could not be drawn on this PC: it opens in Edge's app window instead.</summary>
    private void GiveUp(Exception ex)
    {
        CsiProMax.Assistant.Program.NoteFrom("web window", ex);
        WebWindow.NotAvailable();
        try { WebPages.OpenOutside(_address); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        Failed?.Invoke();
    }

    private void Ready(object? sender, CoreWebView2InitializationCompletedEventArgs e)
    {
        if (!e.IsSuccess || _web.CoreWebView2 is not { } core)
        {
            GiveUp(e.InitializationException ?? new InvalidOperationException("WebView2 did not start."));
            return;
        }
        var settings = core.Settings;
        settings.AreDevToolsEnabled = false;
        settings.IsStatusBarEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        // The page in CSI ProMax's theme (its CSS follows the colour scheme), and its Options > Theme switches every window.
        ShowTheme(CsiProMax.UI.Brand.IsDark);
        CsiProMax.UI.Brand.ThemeChanged += ShowTheme;
        core.WebMessageReceived += (_, m) =>
        {
            try
            {
                using var json = System.Text.Json.JsonDocument.Parse(m.WebMessageAsJson);
                // A model file dropped on the start page: a page gets no path, WebView2 gives it here. Opened as one double-clicked.
                if (json.RootElement.ValueKind == System.Text.Json.JsonValueKind.String && json.RootElement.GetString() == "cpm-drop")
                {
                    if (m.AdditionalObjects?.OfType<CoreWebView2File>().FirstOrDefault() is { Path.Length: > 0 } dropped) ModelView.PendingOpens.Enqueue(dropped.Path);
                    return;
                }
                // File > Exit, or the answer to "Save current changes?" when the window is closing: it may close now.
                if (json.RootElement.ValueKind == System.Text.Json.JsonValueKind.String && json.RootElement.GetString() == "cpm-close") { CloseAsked?.Invoke(); return; }
                if (json.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object && json.RootElement.TryGetProperty("theme", out var theme))
                    CsiProMax.UI.Brand.SetTheme(theme.GetString() == "dark");
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException) { }
        };
        var page = new Uri(_address);
        core.NavigationStarting += (_, n) =>
        {
            if (!Uri.TryCreate(n.Uri, UriKind.Absolute, out var target) || WebPages.StaysInWindow(page, target)) return;
            n.Cancel = true;
            WebPages.OpenLink(n.Uri);
        };
        core.NavigationCompleted += (_, n) =>
        {
            if (n.IsSuccess) { WebPages.NoteShown(_address, _kind); PagesLoaded++; _latest = new(this); }
            if (!n.IsSuccess || !_said) return;
            _said = false;
            _ = core.ExecuteScriptAsync("setTimeout(()=>{const h=document.getElementById('hint');if(h)h.textContent='This view stopped answering and was loaded again. The model and its changes are kept.'},1500)");
        };
        core.NewWindowRequested += (_, n) =>
        {
            // A panel the page moves into a window of its own (its popOut): a CSI ProMax window on the same browser.
            if (n.Name.StartsWith("cpm-pop-", StringComparison.Ordinal) && _environment is { } environment)
            {
                PanelWindow.Open(n, environment, Window.GetWindow(this));
                return;
            }
            n.Handled = true;
            if (Uri.TryCreate(n.Uri, UriKind.Absolute, out var target) && WebPages.StaysInWindow(page, target) && target.Scheme is "http" or "https" or "file")
                WebWindow.ShowHere(n.Uri, _kind == WebPages.Kind.ModelerView ? WebPages.Kind.ProgramView : _kind);
            else WebPages.OpenLink(n.Uri);
        };
        core.ProcessFailed += (_, f) =>
        {
            // The page's drawing process ended, or does not answer. The model is in CSI ProMax and not in the page, so the
            // page is loaded again and says so (PageFailures: a busy page is given time first).
            CsiProMax.Assistant.Program.NoteFrom("web window", new InvalidOperationException($"WebView2 {f.ProcessFailedKind} ({f.Reason}) on {_address}"));
            switch (_failures.Decide(f.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessUnresponsive, DateTime.UtcNow))
            {
                case PageFailures.Act.Reload:
                    _said = true;
                    // After the event: a control is not taken away inside its own event.
                    if (f.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) _ = Dispatcher.BeginInvoke(new Action(() => _ = AgainAsync()));
                    else Reload();
                    break;
                case PageFailures.Act.Leave:
                    if (_left) return;
                    _left = true;
                    CsiProMax.ETABS.TaskDialog.Show("CSI ProMax", "This view stopped working " + PageFailures.Most + " times in the last ten minutes, so it is not loaded again by itself.\n\n" +
                        "Your model is not lost: it is kept outside the view" + (_kind == WebPages.Kind.ModelerView ? ", and its changes are autosaved every minute" : "") + ".\n\n" +
                        "Close the window and open it again. If it goes on, the graphics driver may need an update.");
                    break;
            }
        };
        core.Navigate(_address);
    }
}
