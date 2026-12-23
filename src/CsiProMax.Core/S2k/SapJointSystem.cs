using System.Globalization;

namespace CsiProMax.S2k;

/// <summary>Where a joint given in another coordinate system is in the model's own (GLOBAL). SAP2000's "JOINT COORDINATES" row
/// says the system and whether it is Cartesian or cylindrical (XorR, Y or T, Z); its export adds GlobalX, GlobalY and GlobalZ, but a row
/// typed in or made by another program often has only the first. A system is turned about its Z, then its new Y, then its new X (AboutZ,
/// AboutY, AboutX of "COORDINATE SYSTEMS").</summary>
public static class SapJointSystem
{
    static string S(IReadOnlyDictionary<string, string> r, string key) => r.TryGetValue(key, out var v) ? v.Trim() : "";
    static double? D(IReadOnlyDictionary<string, string> r, string key) => double.TryParse(S(r, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;

    /// <summary>True for a joint in GLOBAL with X, Y and Z.</summary>
    public static bool IsGlobal(IReadOnlyDictionary<string, string> joint) =>
        (S(joint, "CoordSys") is { Length: 0 } || S(joint, "CoordSys").Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)) && !IsCylindrical(joint);

    static bool IsCylindrical(IReadOnlyDictionary<string, string> joint) => S(joint, "CoordType").StartsWith("Cyl", StringComparison.OrdinalIgnoreCase);

    /// <summary>The joint's place in GLOBAL, or null when its system is not among <paramref name="systems"/> (the "COORDINATE
    /// SYSTEMS" rows) or a number is missing.</summary>
    public static (double X, double Y, double Z)? ToGlobal(IReadOnlyDictionary<string, string> joint, IEnumerable<IReadOnlyDictionary<string, string>> systems)
    {
        if (D(joint, "GlobalX") is { } gx && D(joint, "GlobalY") is { } gy && D(joint, "GlobalZ") is { } gz) return (gx, gy, gz);
        if ((D(joint, "XorR") ?? D(joint, "X")) is not { } a || (D(joint, "Z") ?? 0) is var z && S(joint, "Z").Length > 0 && D(joint, "Z") is null) return null;
        double x, y;
        if (IsCylindrical(joint))
        {
            if ((D(joint, "T") ?? D(joint, "Y")) is not { } t) return null;
            var (sin, cos) = Math.SinCos(t * Math.PI / 180);
            (x, y) = (a * cos, a * sin);
        }
        else if (D(joint, "Y") is { } b) (x, y) = (a, b);
        else return null;
        var name = S(joint, "CoordSys");
        if (name.Length == 0 || name.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)) return (x, y, z);
        if (systems.FirstOrDefault(s => S(s, "Name").Equals(name, StringComparison.OrdinalIgnoreCase)) is not { } system) return null;
        double At(string key) => D(system, key) ?? 0;
        // About its own X first, then Y, then Z: the same as turning the axes about Z, the new Y and the new X.
        var (sx, cx) = Math.SinCos(At("AboutX") * Math.PI / 180);
        var (sy, cy) = Math.SinCos(At("AboutY") * Math.PI / 180);
        var (sz, cz) = Math.SinCos(At("AboutZ") * Math.PI / 180);
        (y, z) = (cx * y - sx * z, sx * y + cx * z);
        (x, z) = (cy * x + sy * z, cy * z - sy * x);
        (x, y) = (cz * x - sz * y, sz * x + cz * y);
        return (x + At("X"), y + At("Y"), z + At("Z"));
    }
}
