using System.Globalization;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Etabs;

/// <summary>
/// A concrete trapezoid section on ETABS older than 23.2, by PropFrame.SetTrapezoidal. ETABS 20.0.0 kept the .e2k's
/// rectangle stand-in of the same name when the section came through "Frame Section Property Definitions - Concrete
/// Trapezoid", and the same import deleted every unused concrete rectangle not in it (ConcCol, ConcBm and two of the
/// Modeler's sections; "Frame section property ... was deleted"). SetTrapezoidal turned the stand-in into the trapezoid
/// and touched nothing else (ETABS 20 probe on Ehab's PC, 2026-12-14). ETABS 23.2 keeps its table.
/// </summary>
public static class EtabsTrapezoid
{
    public const string Shape = "Concrete Trapezoid";

    /// <summary>True when the program behind the link is an ETABS older than 23.2.</summary>
    public static bool ByApi(ICsiLink e) => e.Program.Key == CsiProgram.Etabs.Key && OlderProgram.IsOlder(OlderProgram.VersionOf(e));

    /// <summary>The section's material, depth t3, top width t2, bottom width t2b and notes, from its table row.</summary>
    public static (string Material, double T3, double T2, double T2b, string Notes) Values(FrameSection s)
    {
        var row = FrameTableShapes.Rows(s).FirstOrDefault() ?? [];
        double Num(string field)
        {
            var v = row.FirstOrDefault(kv => kv.Key.Equals(field, StringComparison.OrdinalIgnoreCase)).Value;
            return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d
                : throw new EtabsException($"{s.Name} has no {field} for a {Shape} ('{v}').");
        }
        var material = row.GetValueOrDefault("Material") is { Length: > 0 } mat ? mat : s.Material;
        return (material, Num("t3"), Num("t2"), Num("t2b"), row.GetValueOrDefault("Notes") ?? "");
    }

    /// <summary>Makes the section a trapezoid in the program (over the stand-in of the same name), with its modifiers.</summary>
    public static void Set(ICsiLink e, FrameSection s)
    {
        var (material, t3, t2, t2b, notes) = Values(s);
        var mods = PropertyDefs.Modifiers(s.Lines, PropertyDefs.FrameModifiers);
        e.Raw($"make {s.Name} a {Shape}", m =>
        {
            var answer = Convert.ToInt32(m.PropFrame.SetTrapezoidal(s.Name, material, t3, t2, t2b, -1, notes, ""));
            if (answer != 0) throw new EtabsException($"{e.Program.Name} did not take {s.Name} as a {Shape} (SetTrapezoidal answered {answer}).");
            if (mods.Count > 0)
            {
                var values = PropertyDefs.FrameModifiers.Select(k => mods.TryGetValue(k, out var v) ? v : 1.0).ToArray();
                m.PropFrame.SetModifiers(s.Name, ref values);
            }
            return null;
        });
    }
}
