using System.Globalization;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Define > Generalized Displacements: each has a name and a type, and its joints with six scale factors stand in a list of their own. The save
/// refused them, as the Engine only kept the file's (form test, 2027-01-02).
/// </summary>
public sealed partial class SdbEdits
{
    public const string GeneralizedTranslation = "GENERALIZED DISPLACEMENT DEFINITIONS 1 - TRANSLATIONAL", GeneralizedRotation = "GENERALIZED DISPLACEMENT DEFINITIONS 2 - ROTATIONAL";

    /// <summary>The scale factors in the record's order.</summary>
    internal static readonly string[] GeneralizedFactors = ["U1SF", "U2SF", "U3SF", "R1SF", "R2SF", "R3SF"];

    /// <summary>Makes these the model's generalized displacements, given as the rows of SAP2000's two tables. One the file has keeps its record and place.</summary>
    public void SetGeneralizedDisplacements(IReadOnlyList<Dictionary<string, string>> translations, IReadOnlyList<Dictionary<string, string>> rotations)
    {
        Unlocked();
        if (root.Field("GeneralizedDisplacements") is null || root.Field("GeneralizedDisplacementTerms") is null) throw NoTemplate("generalized displacements");
        var (names, terms) = (List("GeneralizedDisplacements", create: true), List("GeneralizedDisplacementTerms", create: true));
        static string S(Dictionary<string, string> r, string key) => r.TryGetValue(key, out var v) ? v.Trim() : "";
        var wanted = translations.Select(r => (Type: 1, Row: r)).Concat(rotations.Select(r => (Type: 2, Row: r))).GroupBy(x => S(x.Row, "GenDispl"), StringComparer.OrdinalIgnoreCase).ToList();
        if (wanted.Find(g => g.Key.Length == 0 || g.Any(x => x.Type != g.First().Type)) is { } odd) throw new InvalidDataException($"The generalized displacement '{odd.Key}' has no name, or is both a translation and a rotation.");
        var place = names.Select((v, i) => (Name: v.Field("Name")!.Text, i)).GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().i, StringComparer.OrdinalIgnoreCase);
        var had = names.ToList();
        var points = List("Points");
        names.Clear(); terms.Clear();
        foreach (var g in wanted.OrderBy(g => place.GetValueOrDefault(g.Key, int.MaxValue)))
        {
            Value v;
            if (place.TryGetValue(g.Key, out var at)) v = had[at];
            else { v = Blank("GENDISPLARRAY", 1); v.Items![0].Number = v.Items[^1].Number = 1; } // both 1 on each of SAP2000 26.3's own (gen-displ gd.sdb, 2027-01-02)
            SetText(v.Field("Name")!, g.Key);
            v.Field("Type")!.Number = g.First().Type;
            names.Add(v);
            foreach (var (_, r) in g)
            {
                var joint = points.FindIndex(p => p.Field("Name")?.Text == S(r, "Joint")) + 1;
                if (joint == 0) throw new InvalidDataException($"The model has no joint {S(r, "Joint")} for the generalized displacement {g.Key}.");
                var t = Blank("GDARRAY", 1);
                t.Field("Displacement")!.Number = names.Count;
                t.Field("Joint")!.Number = joint;
                SetDoubles(t.Field("Factors")!, [.. GeneralizedFactors.Select(f => S(r, f).Length > 0 ? double.Parse(S(r, f), NumberStyles.Float, CultureInfo.InvariantCulture) : 0)]);
                terms.Add(t);
            }
        }
        Recounted(root.Field("GeneralizedDisplacements")!);
        Recounted(root.Field("GeneralizedDisplacementTerms")!);
    }
}
