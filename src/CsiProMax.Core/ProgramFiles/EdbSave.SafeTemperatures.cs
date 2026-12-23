using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// SAFE's temperature load on a floor or a frame: its form asks for the temperature change at the top and at the bottom of
/// the object, and its file keeps those two, not ETABS's one temperature with a gradient. SAFE 20.1 read our floor's first
/// number after T as TopTemp (Ehab 2026-12-23, issue 784), and Ahmed's SAFE 22.7 models hold 22 in both, on floors and
/// frames, with T at 0. So a floor's T alone, as it was written until then, is not where SAFE's table looks. A frame's one
/// temperature on SAFE 20.1 stays in T, as SAFE 20.1 saved the one its API set.
/// The Engine's words: T alone when both are the same, else T (their average), TEMPTOP and TEMPBOT.
/// </summary>
public static partial class EdbSave
{
    /// <summary>The load's words after its pattern for a top and a bottom temperature.</summary>
    internal static List<string> SafeTemperatureWords(double top, double bottom) =>
        top == bottom ? ["T", E2kText.Number(top)] : ["T", E2kText.Number((top + bottom) / 2), "TEMPTOP", E2kText.Number(top), "TEMPBOT", E2kText.Number(bottom)];

    /// <summary>The top and bottom temperatures of a load in those words, or null for any other.</summary>
    static (double Top, double Bottom)? SafeTemperature(ObjectLoad l) =>
        Number(l.Tokens, "TEMPTOP") is { } top && Number(l.Tokens, "TEMPBOT") is { } bottom ? (top, bottom)
        : !l.Tokens.Contains("TEMPGRAD") && Number(l.Tokens, "T") is { } t ? (t, t) : null;

    /// <summary>A gradient the Engine holds (temperature per length through the depth, the top the warmer when it is positive)
    /// as the top and bottom temperatures of the object's own depth. One whose section has no depth stays, and is refused.</summary>
    static void SafeTemperatures(StructuralModel m)
    {
        void Words(IEnumerable<ObjectLoad> loads, Func<ObjectLoad, double?> depth)
        {
            foreach (var l in loads.Where(l => E2kText.Value(l.Tokens, "TYPE") == "TEMP" && l.Tokens.Contains("TEMPGRAD")).ToList())
                if (Number(l.Tokens, "T") is { } t && Number(l.Tokens, "TEMPGRAD") is { } gradient && (gradient == 0 ? 0 : depth(l)) is { } d)
                {
                    double Near(double v) => double.Parse(v.ToString("G9", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture);
                    l.Tokens.RemoveRange(l.Tokens.IndexOf("T"), l.Tokens.Count - l.Tokens.IndexOf("T"));
                    l.Tokens.AddRange(SafeTemperatureWords(Near(t + gradient * d / 2), Near(t - gradient * d / 2)));
                }
        }
        Words(m.AreaLoads, l => FloorDepth(m, l));
        Words(m.LineLoads, l => FrameDepth(m, l));
    }

    /// <summary>The depth of the floor a load is on, or null when its section has none.</summary>
    internal static double? FloorDepth(StructuralModel m, ObjectLoad l) =>
        m.AreaAssigns.Find(a => a.Label == l.Object && a.Story == l.Story) is { } on && m.ShellSections.Find(s => s.Name == on.Section) is { } s ? s.Number("OVERALLDEPTH") ?? s.Thickness : null;

    /// <summary>The depth of the frame a load is on, or null when its section has none.</summary>
    internal static double? FrameDepth(StructuralModel m, ObjectLoad l) =>
        m.LineAssigns.Find(a => a.Label == l.Object && a.Story == l.Story) is { } on ? m.FrameSections.Find(s => s.Name == on.Section)?.Number("D") : null;
}
