namespace CsiProMax.ProgramFiles;

/// <summary>
/// A mode's shape with all its digits, from the analysis engine's own files beside the run copy. The program's Joint Displacements table rounds it to
/// 0.001, and Modify Undeformed Geometry makes its largest value the one asked, so a rounded shape moved the joints up to 1% wrong, and far more along a
/// direction the mode hardly goes (2027-01-02). Only the digits are taken: each value must round to the table's own, or the table's stay.
/// </summary>
public static class SolverModeShape
{
    /// <summary>The same joints with the mode's own digits, or null: the files are gone, are of another run, or do not say what the table says.
    /// <paramref name="uniqueOf"/> gives a joint's unique name, which the engine knows it by.</summary>
    public static Dictionary<TKey, double[]>? Of<TKey>(string model, string loadCase, int mode, IReadOnlyDictionary<TKey, double[]> table, Func<TKey, string?> uniqueOf) where TKey : notnull
    {
        try
        {
            if (!Path.IsPathFullyQualified(model) || !SolverResults.Takes(model)) return null;
            var run = SolverResults.Open(model);
            if (!run.Cases.Any(c => c.Name == loadCase)) return null;
            var of = new Dictionary<string, double[]>(StringComparer.Ordinal);
            foreach (var r in run.JointResults("Displ", loadCase)) if (r.Step == mode) of[r.Joint] = [r.V1, r.V2, r.V3];
            var pairs = table.Select(t => (t.Key, Table: t.Value, Own: uniqueOf(t.Key) is { } n ? of.GetValueOrDefault(n) : null)).ToList();
            if (pairs.Count == 0 || pairs.Exists(p => p.Own is null)) return null;
            // The engine's length unit is its own; the shape's size goes out again when its largest value is made the one asked.
            double square = pairs.Sum(p => p.Own!.Sum(v => v * v)), by = square > 0 ? pairs.Sum(p => p.Own!.Zip(p.Table, (v, t) => v * t).Sum()) / square : 0;
            if (by <= 0 || pairs.Exists(p => p.Own!.Zip(p.Table, (v, t) => Math.Abs(v * by - t) > 0.00055 + 0.005 * Math.Abs(t)).Contains(true))) return null;
            return pairs.ToDictionary(p => p.Key, p => p.Own!.Select(v => v * by).ToArray());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException or InvalidOperationException or IndexOutOfRangeException or FormatException or OverflowException or KeyNotFoundException) { return null; }
    }
}
