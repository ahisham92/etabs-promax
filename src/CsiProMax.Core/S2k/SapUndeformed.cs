using System.Globalization;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.S2k;

/// <summary>
/// SAP2000's Analyze > Modify Undeformed Geometry (Ahmed 2026-12-30: target joint positions in the model and the Run). CSI's help of the form
/// (docs.csiamerica.com, Modify Undeformed Geometry) gives what it does: Target Displacement moves every joint by the scale factor times what is left between
/// its target and where the load case takes it, xn = xc + sf (xo - (xc + dx)), and is used again after each run until the loaded shape meets the target; Scaled
/// Mode Shape puts the original geometry in the shape of a mode with a largest displacement; Reinstate Original Undeformed Geometry takes both back. The
/// displacements are the program's own results. The target is the original position, or the one a SAP2000 file has on a joint: SAP2000 has no form to type it. What SAP2000 keeps of it
/// stands in its Joint Coordinates fields, as its own saves UG1 to UG3 have it (2026-12-31): each joint's target place, or its original one for a mode, and on the first joint
/// what was asked (TargetCase, TargetSF, SModeCase, SModeNumber, SModeDispl, ModCSys, ModDirX ...). A mode along X, Y or Z moves the joints in that direction only.
/// </summary>
public static class SapUndeformed
{
    const string Joints = "JOINT COORDINATES";
    static readonly string[] Original = ["OriginalGX", "OriginalGY", "OriginalGZ"], Target = ["TargetGX", "TargetGY", "TargetGZ"], Global = ["GlobalX", "GlobalY", "GlobalZ"];
    static readonly string[] Asked = ["TargetCase", "TargetStage", "TargetSF"], Mode = ["SModeCase", "SModeNumber", "SModeDispl"], Way = ["ModCSys", "ModDirX", "ModDirY", "ModDirZ"];

    /// <summary>The geometry stands changed to a target displacement: a load case is named and the joints have their targets. One or two targets set by hand are not that.</summary>
    internal static bool ToTargetNow(int joints, int targets, bool named) => named && targets * 2 > joints;

    /// <summary>The joints moved, the largest move, and the largest distance still left between the loaded shape and the target before it.</summary>
    public sealed record Moved(StructuralModel Model, int Joints, double Largest, double Left);

    /// <summary>The joint whose row says what was asked: the first of SAP2000's own export, which has them by number (UG1: joint 1, not the file's first).</summary>
    internal static string? FirstJoint(IEnumerable<string> names) => names.OrderBy(n => n.Length > 0 && n.All(char.IsAsciiDigit) ? n.TrimStart('0').Length : int.MaxValue).ThenBy(n => n, StringComparer.Ordinal).FirstOrDefault();

    static string S(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k) ?? "";
    static double[]? Three(Dictionary<string, string> r, string[] keys) => keys.Select(k => E2kText.TryNumber(S(r, k), out var v) ? v : (double?)null).ToArray() is var v && v.Contains(null) ? null : [.. v.Select(x => x!.Value)];
    static double Length(double x, double y, double z) => Math.Sqrt(x * x + y * y + z * z);

    /// <summary>Target Displacement: the displacements of the load case by SAP2000's joint names.</summary>
    public static Moved ToTarget(StructuralModel m, string loadCase, string stage, double factor, IReadOnlyDictionary<string, double[]> displacements, bool[]? along = null, IReadOnlySet<string>? only = null)
    {
        if (!RunCases.List(m).Any(c => c.Name == loadCase)) throw new ArgumentException($"There is no load case '{loadCase}'.");
        if (!double.IsFinite(factor) || factor == 0) throw new ArgumentException("The scale factor for displacements is a number other than 0.");
        double left = 0;
        var made = Change(m, displacements.Keys, (name, r, at, now) =>
        {
            if (now == 2) throw new ArgumentException("The geometry was changed by a mode shape. Reinstate the original geometry first: the two cannot be used together.");
            var original = Three(r, Original) ?? (now == 1 ? Three(r, Target) : null) ?? at;
            var target = Three(r, Target) ?? original;
            var u = displacements.GetValueOrDefault(name) ?? [0, 0, 0];
            if (only?.Contains(name) != false) left = Math.Max(left, Length(target[0] - at[0] - u[0], target[1] - at[1] - u[1], target[2] - at[2] - u[2]));
            foreach (var k in Asked.Concat(Way)) r.Remove(k);
            // SAP2000 keeps one place of a joint, its target. The original one is said beside it only where a target set by hand is another.
            if (Length(target[0] - original[0], target[1] - original[1], target[2] - original[2]) > 1e-8) Put(r, Original, original); else foreach (var k in Original) r.Remove(k);
            Put(r, Target, target);
            // A joint left out of the change keeps its place, and its row still says so: SAP2000 has a place for every joint.
            return only?.Contains(name) == false ? [.. at] : [.. at.Select((c, i) => along?[i] == false ? c : c + factor * (target[i] - (c + u[i])))];
        }, [("TargetCase", loadCase), ("TargetStage", stage), ("TargetSF", E2kText.Number(factor)), ("ModCSys", "GLOBAL"), .. "XYZ".Select((d, i) => ("ModDir" + d, along?[i] == false ? "No" : "Yes"))]);
        return made with { Left = left };
    }

    /// <summary>Scaled Mode Shape: the original geometry and the mode's shape, its largest displacement in the direction (X, Y, Z or Resultant) made <paramref name="largest"/>.</summary>
    public static Moved ToMode(StructuralModel m, string loadCase, int mode, double largest, string direction, IReadOnlyDictionary<string, double[]> shape, bool[]? along = null, IReadOnlySet<string>? only = null)
    {
        if (!RunCases.List(m).Any(c => c.Name == loadCase)) throw new ArgumentException($"There is no load case '{loadCase}'.");
        if (mode < 1) throw new ArgumentException("The mode is a number from 1.");
        if (!double.IsFinite(largest) || largest == 0) throw new ArgumentException("The maximum displacement is a number other than 0.");
        var way = Array.FindIndex(["X", "Y", "Z", "RESULTANT"], d => d.Equals(direction, StringComparison.OrdinalIgnoreCase));
        if (way < 0) throw new ArgumentException("The direction is X, Y, Z or Resultant.");
        // Directions and Apply to Selected Joints Only: the largest displacement is that of the joints and directions the form names.
        shape = shape.Where(u => only?.Contains(u.Key) != false).ToDictionary(u => u.Key, u => (double[])[.. u.Value.Select((v, i) => along?[i] == false ? 0 : v)], StringComparer.Ordinal);
        if (shape.Count == 0) throw new ArgumentException("The results have no displacement for the joints picked.");
        var most = shape.Values.Select(u => way == 3 ? Length(u[0], u[1], u[2]) : Math.Abs(u[way])).DefaultIfEmpty(0).Max();
        if (most <= 0) throw new ArgumentException($"Mode {mode} of {loadCase} has no displacement {(way == 3 ? "" : $"along {direction} ")}in the results.");
        // The form's three directions are SAP2000's own ModDirX, Y and Z; without them the direction of the largest displacement is the one.
        bool Moves(int i) => along?[i] ?? (way == 3 || way == i);
        return Change(m, shape.Keys, (name, r, at, now) =>
        {
            if (now == 1) throw new ArgumentException("The geometry was changed to a target displacement. Reinstate the original geometry first: the two cannot be used together.");
            var original = Three(r, Original) ?? at;
            var u = shape.GetValueOrDefault(name) ?? [0, 0, 0];
            foreach (var k in Mode.Concat(Way)) r.Remove(k);
            Put(r, Original, original);
            return [.. original.Select((c, i) => Moves(i) ? c + u[i] * largest / most : c)];
        }, [("SModeCase", loadCase), ("SModeNumber", mode.ToString(CultureInfo.InvariantCulture)), ("SModeDispl", E2kText.Number(largest)), ("ModCSys", "GLOBAL"), .. "XYZ".Select((d, i) => ("ModDir" + d, Moves(i) ? "Yes" : "No"))]);
    }

    /// <summary>Reinstate Original Undeformed Geometry. A target set on a joint by hand stays for the next time.</summary>
    public static Moved Reinstate(StructuralModel m)
    {
        var any = false;
        var made = Change(m, null, (_, r, at, now) =>
        {
            if ((Three(r, Original) ?? (now == 1 ? Three(r, Target) : null)) is not { } original || now == 0) return null;
            any = true;
            if (Three(r, Target) is { } target && target.Zip(original).All(t => Math.Abs(t.First - t.Second) < 1e-8)) foreach (var k in Target) r.Remove(k);
            foreach (var k in Original.Concat(Asked).Concat(Mode).Concat(Way)) r.Remove(k);
            return original;
        }, []);
        return any ? made : throw new ArgumentException("The geometry is the original one: Modify Undeformed Geometry has not changed it.");
    }

    /// <summary>The form's Current Undeformed Geometry Modification Type.</summary>
    public static string State(StructuralModel m)
    {
        var rows = CsiTableText.Parse(S2kWriter.Write(m).Text).GetValueOrDefault(Joints) ?? [];
        return Stands(rows) switch { 2 => "Scaled Mode Shape", 1 => "Target Displacement", _ => "None" };
    }

    /// <summary>How the geometry stands: 0 the original one, 1 changed to a target, 2 in the shape of a mode.</summary>
    static int Stands(List<Dictionary<string, string>> rows) => rows.Exists(r => S(r, "SModeCase").Length > 0) ? 2
        : ToTargetNow(rows.Count, rows.Count(r => S(r, "TargetGX").Length > 0), rows.Exists(r => S(r, "TargetCase").Length > 0)) ? 1 : 0;

    static void Put(Dictionary<string, string> r, string[] keys, double[] v) { for (var i = 0; i < 3; i++) r[keys[i]] = E2kText.Number(Math.Round(v[i], 9)); }

    static Moved Change(StructuralModel m, IEnumerable<string>? named, Func<string, Dictionary<string, string>, double[], int, double[]?> move, (string Field, string Value)[] asked)
    {
        var tables = CsiTableText.Parse(S2kWriter.Write(m).Text);
        var systems = tables.GetValueOrDefault("COORDINATE SYSTEMS") ?? [];
        var rows = tables.GetValueOrDefault(Joints) ?? [];
        if (named is not null)
        {
            var have = rows.Select(r => S(r, "Joint")).ToHashSet(StringComparer.Ordinal);
            var got = named.Count(have.Contains);
            if (got == 0) throw new ArgumentException("The results have no displacement for a joint of this model.");
        }
        // The Z grid lines: a joint less than a tenth of a millimetre off one stands on it, as the Engine reads a model.
        var levels = (tables.GetValueOrDefault("GRID LINES") ?? []).Where(g => S(g, "AxisDir") == "Z").Select(g => E2kText.TryNumber(S(g, "XRYZCoord"), out var z) ? z : double.NaN).Where(double.IsFinite).ToList();
        var stands = Stands(rows);
        var (count, largest) = (0, 0.0);
        var first = FirstJoint(rows.Select(r => S(r, "Joint")));
        var changed = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var at = SapJointSystem.ToGlobal(row, systems) is { } p ? new[] { p.X, p.Y, p.Z } : throw new ArgumentException($"Joint {S(row, "Joint")} has no place in the model's own axes.");
            var now = new Dictionary<string, string>(row, StringComparer.OrdinalIgnoreCase);
            if (move(S(row, "Joint"), now, at, stands) is not { } to) continue;
            if (S(row, "Joint") == first) foreach (var (field, value) in asked) if (value.Length > 0) now[field] = value;
            if (to.Any(v => !double.IsFinite(v))) throw new ArgumentException($"Joint {S(row, "Joint")} has a displacement that is not a number.");
            for (var i = 0; i < 3; i++) to[i] = Math.Round(to[i], 9);
            if (levels.Where(z => Math.Abs(z - to[2]) <= 1e-4).Select(z => (double?)z).FirstOrDefault() is { } level) to[2] = level;
            var by = Length(to[0] - at[0], to[1] - at[1], to[2] - at[2]);
            largest = Math.Max(largest, by);
            if (by > 1e-9)
            {
                count++;
                // A joint given in a system of its own is in the model's own axes from now on.
                foreach (var k in new[] { "T", "X" }) now.Remove(k);
                (now["CoordSys"], now["CoordType"], now["XorR"], now["Y"], now["Z"]) = ("GLOBAL", "Cartesian", E2kText.Number(to[0]), E2kText.Number(to[1]), E2kText.Number(to[2]));
                for (var i = 0; i < 3; i++) if (now.ContainsKey(Global[i])) now[Global[i]] = E2kText.Number(to[i]);
            }
            changed[S(row, "Joint")] = now;
        }
        return new(SapLabels.WithJoints(m, changed), count, largest, 0);
    }
}
