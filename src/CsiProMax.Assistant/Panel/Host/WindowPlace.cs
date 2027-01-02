namespace CsiProMax.Host;

/// <summary>
/// What tells several open CSI ProMax windows apart, each beside its own program window and model (Ahmed 2026-12-22):
/// the title and the place. No window types here, so the tests off Windows read it.
/// </summary>
internal static class WindowPlace
{
    /// <summary>The Engine window's title: the model's file first, so that several windows are told apart in the taskbar (2027-01-02).</summary>
    internal static string EngineTitle(string product, string version, string file) =>
        (file.Length > 0 ? System.IO.Path.GetFileName(file) + " - " : "") + $"{product} {version}";

    /// <summary>The window's title: the product and version that run, and the program and model it works beside.</summary>
    internal static string TitleFor(string product, string version, string? program, string? model) =>
        $"{product} {version}" + (program is null ? "" : " with " + program + (string.IsNullOrWhiteSpace(model) ? "" : " - " + model));

    /// <summary>
    /// Where a window opens while <paramref name="others"/> CSI ProMax windows are open: a step left and down for each,
    /// so it never lies exactly over an open one (which looks as if that one had restarted). Kept on the screen.
    /// </summary>
    internal static (double Left, double Top, double Height) Beside(double left, double top, double height, int others, double areaLeft, double areaTop, double areaBottom)
    {
        const double step = 40;
        var n = others % 8;
        if (n == 0) return (left, top, height);
        // No room on the left (a window at the left edge): a step right instead.
        var x = left - n * step >= areaLeft ? left - n * step : left + n * step;
        var y = top + n * step;
        return (x, y, areaBottom - y >= 420 ? Math.Min(height, areaBottom - y) : height);
    }
}
