using System.Globalization;
using System.Reflection;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The sizes of steel I, angle and concrete trapezoid sections made in ETABS 23.2 in a model in metres, with ETABS's own
/// values where they differ from the rules of OutlineShear, PlasticAxis and the torsion meshes (Ahmed 2026-12-22: "it should
/// be matched"). In millimetres the rules give ETABS's values. In metres the sizes are no whole numbers, and where a corner
/// meets one of the program's slice lines the last digit of the computer's own rounding decides what ETABS counts: up to 0.7%
/// on a shear area, and on a few angles most of a plastic modulus. That cannot be told from the size, so a metre model gets
/// a section only when ETABS itself was seen to make that size (SWEEP10, SWEEP11 and SWEEP14 of 2026-12-22 and the earlier saves of
/// the run copy); any other size is written by the rules and said to be not proven (Ahmed 2026-12-23). The list is Seeds/sections-metres-etabs.txt: shape, sizes in mm, then
/// "record field=value" in metres for the values that are not the rule's. Its LM lines are angles in a model in millimetres
/// (upright leg, flat leg, thickness), with ETABS's own values in millimetres (EdbEdits.SteelAngle, AngleOnLine), its TM lines
/// trapezoids in a model in millimetres (EdbEdits.Trapezoid). IF and IFM
/// lines are steel I sections with a fillet radius, in metres and in millimetres (EdbEdits.SteelFillet).
/// </summary>
public sealed partial class EdbEdits
{
    static readonly Lazy<Dictionary<string, (int Field, double Value)[]>> metreSizes = new(() =>
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("sections-metres-etabs.txt") ?? throw new InvalidOperationException("The list of section sizes in metres is missing.");
        using var reader = new StreamReader(stream);
        return ReadMetreSizes(reader.ReadToEnd());
    });

    /// <summary>The list's lines by shape and sizes.</summary>
    static Dictionary<string, (int Field, double Value)[]> ReadMetreSizes(string text)
    {
        var sizes = new Dictionary<string, (int, double)[]>();
        foreach (var line in text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#'))
        {
            var words = line.Split(' ');
            sizes[string.Join(' ', words.Where(w => !w.Contains('=')))] = [.. words.Where(w => w.Contains('=')).Select(w => w.Split('='))
                .Select(w => (int.Parse(w[0], CultureInfo.InvariantCulture), double.Parse(w[1], CultureInfo.InvariantCulture)))];
        }
        return sizes;
    }

    // A shape and its sizes as the list writes them: in mm, to a thousandth.
    static string MetreKey(string shape, double[] metres) =>
        shape + " " + string.Join(' ', metres.Select(m => Math.Round(m * 1000, 3).ToString("0.###", CultureInfo.InvariantCulture)));

    /// <summary>ETABS's own values for a size in a model in metres, by record field; null when ETABS was not seen to make it.</summary>
    static (int Field, double Value)[]? MetreSize(string shape, params double[] metres) =>
        metreSizes.Value.TryGetValue(MetreKey(shape, metres), out var own) && metres.All(m => Math.Abs(m * 1e6 - Math.Round(m * 1e6)) < 1e-6) ? own : null;

    // Why a size is not written in a model that is not in millimetres, or null when it is; "by rule" when the rules decide.
    static bool ByRule(double lengthM) => Math.Abs(lengthM - 0.001) < 1e-12;

    static string? NotMadeInEtabs(double lengthM, string shape, params double[] sizes) =>
        lengthM == 1 && MetreSize(shape, sizes) is not null ? null
        : $"{SteelSizeRefusal} this size in a model that is not in millimetres ({string.Join(" x ", sizes.Select(s => N(s)))}): its rounding is not known";
}
