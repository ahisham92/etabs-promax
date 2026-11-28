using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace CsiProMax.UI;

/// <summary>
/// The Update bar: one wide button in the accent colour across the top of every CSI ProMax window (the chat beside a
/// CSI program, the Modeler, the Viewer), there only while a newer version is out or downloaded. One click moves the
/// window to that version with nothing else closed (Ahmed, 2026-11-26: "I need the button of update in the chat at the
/// top very clear so that it is a one click").
/// </summary>
internal static class UpdateBar
{
    /// <summary>The bar's text, or null when the running version is the newest known (no bar).</summary>
    public static string? Text(Version current, string? latest, string? downloaded) =>
        UpdateBadge.TopButton(current, latest, downloaded) is { } text
            ? (text.EndsWith(" now", StringComparison.Ordinal) ? text : text + " now") + "  (one click, nothing is closed)"
            : null;

    /// <summary>
    /// The Engine's bar when no newer version is known: it stays, so the engineer always sees the version and can look
    /// for a newer one in one click (Ahmed 2026-11-28: "keep in the engine the update button clearly").
    /// </summary>
    public static string IdleText(string version) => $"CSI ProMax {version}: check for updates";

    /// <summary>The bar's text while an Analyze > Run is going: the newer version is taken once the run has ended.</summary>
    public static string DuringRun(string text) => text.Replace("  (one click, nothing is closed)", "  (after the run that is going now)", StringComparison.Ordinal);

    /// <summary>The bar's text for this PC now: the newest release seen, and the newest version downloaded.</summary>
    public static string? Now()
    {
        try
        {
            return Text(Update.Updater.Current, Update.Updater.Latest,
                Update.Updater.Staged ?? (Update.Updater.NewestDownloaded(Update.Updater.Current) is { } folder ? Path.GetFileName(folder) : null));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// The bar for a window: hidden until a newer version is known (looked at every 15 seconds while the window is
    /// open). Its colours are its own, so it looks the same in a window without the chat's theme (the Viewer).
    /// </summary>
    /// <param name="always">The Engine's window: the bar never hides; with no newer version known it is a quieter
    /// "check for updates" line that names the running version.</param>
    public static Button Build(Action click, bool always = false)
    {
        // Made here, not as fields: the bar's text is also asked where there are no window types (the tests off Windows).
        Brush Accent = Frozen(0x1C, 0x63, 0xBC), Hover = Frozen(0x19, 0x58, 0xA8), Quiet = Frozen(0xDC, 0xE6, 0xF2), QuietHover = Frozen(0xC8, 0xD8, 0xEC),
            QuietText = Frozen(0x1C, 0x63, 0xBC);
        var newer = false;
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.PaddingProperty, new Thickness(12, 8, 12, 8));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);
        template.VisualTree = border;
        var bar = new Button
        {
            Template = template, Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Stretch,
            Background = Accent, Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.SemiBold,
            Cursor = System.Windows.Input.Cursors.Hand, MinHeight = 36, Focusable = true,
        };
        AutomationProperties.SetName(bar, "Update CSI ProMax");
        AutomationProperties.SetAutomationId(bar, "CsiProMaxUpdateBar");
        bar.MouseEnter += (_, _) => bar.Background = newer ? Hover : QuietHover;
        bar.MouseLeave += (_, _) => bar.Background = newer ? Accent : Quiet;
        var busyUntil = DateTime.MinValue;
        void Show()
        {
            if (DateTime.UtcNow < busyUntil) return;
            var text = Now();
            newer = text is not null;
            var running = always && CsiProMax.Assistant.Tools.EngineRun.IsRunning;
            if (text is not null && running) text = DuringRun(text);
            bar.Content = text ?? (always ? IdleText(Update.Updater.CurrentText) : null);
            bar.IsEnabled = true;
            bar.Background = newer ? Accent : Quiet;
            bar.Foreground = newer ? Brushes.White : QuietText;
            bar.FontSize = newer ? 14 : 12;
            bar.MinHeight = newer ? 36 : 26;
            bar.ToolTip = newer
                ? $"This window runs CSI ProMax {Update.Updater.CurrentText}. One click moves it to the newer version; your CSI program stays open and your model is not touched." +
                  (running ? " A run is going: the switch waits until it has ended." : "")
                : always ? $"This window runs CSI ProMax {Update.Updater.CurrentText}, the newest known. Click to look for a newer version now." : null;
            bar.Visibility = bar.Content is null ? Visibility.Collapsed : Visibility.Visible;
        }
        bar.Click += (_, _) =>
        {
            // Said at once, so one click is enough: the download and the switch follow by themselves.
            bar.Content = newer ? "Updating now... this window moves to the new version by itself" + (always && CsiProMax.Assistant.Tools.EngineRun.IsRunning ? " once the run has ended" : "")
                : "Looking for a newer version...";
            bar.IsEnabled = false;
            busyUntil = DateTime.UtcNow.AddMinutes(newer ? 3 : 0.5);
            click();
        };
        var watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        watch.Tick += (_, _) => Show();
        bar.Loaded += (_, _) => { Show(); watch.Start(); };
        bar.Unloaded += (_, _) => watch.Stop();
        bar.Tag = (Action)Show;
        return bar;
    }

    /// <summary>What a window's bar shows now, read again first (the field test compares it with what is known).</summary>
    public static (bool Shown, string Text) State(Button bar)
    {
        (bar.Tag as Action)?.Invoke();
        return (bar.Visibility == Visibility.Visible, bar.Content as string ?? "");
    }
}
