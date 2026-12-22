using System.Globalization;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>Curved frames in the .SDB: a straight frame made a Circular Arc - 3rd Point Coords curve, as SAP2000 26.3 saved
/// it (sap-kinds-am V01, Ahmed's PC 2026-12-06, and P1's two other types; <see cref="SdbEdits.SetFrameCurve"/>), and a curve
/// changed (X2a, X2b, 2026-12-22). A curve taken off is refused by name: no save shows it.</summary>
public static partial class SdbSave
{
    const string CurveTable = "FRAME CURVE DATA";

    /// <summary>Plans each new curve and refuses the rest; returns the frames whose connectivity change (IsCurved No to
    /// Yes) the curve step took.</summary>
    static HashSet<string> Curves(Dictionary<string, List<Dictionary<string, string>>> was, Dictionary<string, List<Dictionary<string, string>>> now,
        Dictionary<string, Dictionary<string, string>> wasFrames, Dictionary<string, Dictionary<string, string>> nowFrames,
        Action<string, Action<SdbEdits>> doStep, Action<string> no, Action<string, Dictionary<string, string>> handled)
    {
        var done = new HashSet<string>(StringComparer.Ordinal);
        static Dictionary<string, Dictionary<string, string>> ByFrame(List<Dictionary<string, string>>? rows)
        {
            var d = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            foreach (var r in rows ?? []) d.TryAdd(S(r, "Frame"), r);
            return d;
        }
        var wasCurves = ByFrame(was.GetValueOrDefault(CurveTable));
        var nowCurves = ByFrame(now.GetValueOrDefault(CurveTable));
        foreach (var (name, c) in nowCurves)
        {
            handled(CurveTable, c);
            var changed = wasCurves.TryGetValue(name, out var old);
            if (old is not null)
            {
                handled(CurveTable, old);
                if (Row(old) == Row(c)) continue;
            }
            if (SapCurve.Type(S(c, "CurveType")) is not { } type)
            {
                no($"curved frame {name} of the type '{S(c, "CurveType")}', which SAP2000 26.3 does not have");
                continue;
            }
            Dictionary<string, string>? of = null, nf = null;
            if (!changed && (!wasFrames.TryGetValue(name, out of) || !nowFrames.TryGetValue(name, out nf) || Yes(of, "IsCurved") || !Yes(nf, "IsCurved")
                || of.Keys.Union(nf.Keys).Any(k => !k.Equals("IsCurved", StringComparison.OrdinalIgnoreCase) && S(of, k) != S(nf, k))))
            {
                no($"curved frame {name}: only a straight frame of the file made curved, its joints kept, was in the saves (sap-kinds-am V01)");
                continue;
            }
            var radius = 0.0;
            if (type == SapCurve.PlanarRadius != double.TryParse(S(c, "Radius"), NumberStyles.Float, CultureInfo.InvariantCulture, out radius) || !int.TryParse(S(c, "NumSegs"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var segments) || segments < 1
                || !double.TryParse(S(c, "XGlobal"), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                || !double.TryParse(S(c, "YGlobal"), NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
                || !double.TryParse(S(c, "ZGlobal"), NumberStyles.Float, CultureInfo.InvariantCulture, out var z))
            {
                no($"curved frame {name} ({Row(c)}): a whole number of segments and a third point, with a radius for the type that has one, was in the saves");
                continue;
            }
            if (of is not null) handled("CONNECTIVITY - FRAME", of);
            if (nf is not null) handled("CONNECTIVITY - FRAME", nf);
            // SAP2000 drops the frame's design procedure and load transfer rows (V01).
            foreach (var t in new[] { "FRAME DESIGN PROCEDURES", "FRAME LOAD TRANSFER OPTIONS" })
                foreach (var r in (was.GetValueOrDefault(t) ?? []).Where(r => S(r, "Frame") == name)) handled(t, r);
            if (!changed) done.Add(name);
            doStep($"frame {name}: {(changed ? "its curve now " : "")}{type} through ({N(x)}, {N(y)}, {N(z)}), {segments} segments", e => e.SetFrameCurve(name, x, y, z, segments, type, radius));
        }
        foreach (var (name, old) in wasCurves.Where(kv => !nowCurves.ContainsKey(kv.Key)))
        {
            handled(CurveTable, old);
            if (nowFrames.ContainsKey(name)) no($"curved frame {name} made straight again: no SAP2000 save shows a curve taken off");
        }
        return done;
    }
}
