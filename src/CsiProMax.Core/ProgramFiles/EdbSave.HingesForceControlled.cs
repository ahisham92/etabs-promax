using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Force controlled hinge definitions in the .EDB: written from the form's rows (EdbEdits.AddForceControlledHinge) with each
/// value where ETABS 23.2 keeps it (GP9e, 2026-12-23) and read back. What does not apply is not written, as ETABS leaves it:
/// the negative side of a symmetric hinge, the forces of one given by proportion and the proportions of one given by force.
/// </summary>
public static partial class EdbSave
{
    static readonly string[] ForceControlledKeys = ["Name", "GUID", "IsSymmetric", "MaxType", "RatioPos", "RatioNeg", "ForcePos", "ForceNeg", "DropLoad", "IOPos", "LSPos", "CPPos", "IONeg", "LSNeg", "CPNeg"],
        ForceControlledInteractingKeys = ["Name", "GUID", "CapFactor", "DropLoad", "IO", "LS", "CP", "IntSurfType", "AxLoadDisp", "AxialForce", "SymType", "IsSymmetric", "NumCurves", "NumPoints", "PSF", "M2SF", "M3SF",
            "POvSFFirst", "M2OvSFFirst", "M3OvSFFirst", "POvSFLast", "M2OvSFLast", "M3OvSFLast", "Curve", "Point", "POverSF", "M2OverSF", "M3OverSF"];

    /// <summary>A force controlled hinge the Engine holds as rows: what AddForceControlledHinge takes, or why not.</summary>
    public static EdbEdits.ForceControlledHinge? ForceControlledFromRows(StructuralModel m, string name, out string? why)
    {
        var found = EdbEdits.ForceControlledTables.Select(t => (Type: t.Value, Rows: m.DefinitionTables?.GetValueOrDefault(t.Key)?.Where(r => r.GetValueOrDefault("Name") == name).ToList() ?? []))
            .Where(t => t.Rows.Count > 0).ToList();
        if (found.Count != 1) { why = found.Count == 0 ? "no rows of a force-controlled hinge table" : "rows in more than one force-controlled hinge table"; return null; }
        try { why = null; return ForceControlled(found[0].Type, found[0].Rows); }
        catch (FormatException e) { why = e.Message; return null; }
    }

    static EdbEdits.ForceControlledHinge ForceControlled(int type, List<Dictionary<string, string>> rows)
    {
        var interacting = type >= 7;
        foreach (var r in rows)
            if (r.FirstOrDefault(kv => kv.Value.Length > 0 && !(interacting ? ForceControlledInteractingKeys : ForceControlledKeys).Contains(kv.Key, StringComparer.OrdinalIgnoreCase)) is { Key: { } extra }) throw new FormatException($"a value the form does not have ({extra})");
        double Need(string k) => FirstNumber(rows, k) ?? throw new FormatException($"{k} not given");
        double Above(string k) => Need(k) > 0 ? Need(k) : throw new FormatException($"{k} {E2kText.Number(Need(k))}, which must be above 0");
        double Below(string k) => Need(k) < 0 ? Need(k) : throw new FormatException($"{k} {E2kText.Number(Need(k))}, which must be below 0");
        var drops = HingeOption(rows, "DropLoad", 0, No, Yes) == 1;
        // The seven types no ETABS save shows: only M3, torsion and P-M2-M3 are in K02 and GP9e.
        List<string> notProven = type is 4 or 6 or 10 ? [] : ["the force controlled type"];
        if (interacting)
        {
            double[] accept = [Above("IO"), Above("LS"), Above("CP")];
            var surface = HingeOption(rows, "IntSurfType", 4, InteractingSurfaces);
            return new(type, true, false, Above("CapFactor"), 0, drops, accept, [])
            {
                Surface = surface, Proportional = type != 9 && HingeOption(rows, "AxLoadDisp", 0, ["EPP", "Elastic-Perfectly Plastic"], ["Proportional"]) == 1, AxialForce = type == 9 ? FirstNumber(rows, "AxialForce") ?? 0 : 0,
                User = surface == 0 ? UserSurfaceOf(type, rows, notProven) : null, NotProven = notProven,
            };
        }
        if (rows.Count != 1) throw new FormatException("more than one row");
        var symmetric = HingeOption(rows, "IsSymmetric", 0, Yes, No) == 0;
        // Torsion has no proportion: ETABS's form asks for its two moments.
        var user = type == 4 || HingeOption(rows, "MaxType", 0, ["Proportion"], ["User"]) == 1;
        double[] plus = [Above("IOPos"), Above("LSPos"), Above("CPPos")], minus = symmetric ? plus.Select(x => -x).ToArray() : [Below("IONeg"), Below("LSNeg"), Below("CPNeg")];
        var positive = Above(user ? "ForcePos" : "RatioPos");
        // A proportion is above 0 on both sides (ETABS: "NEGATIVE PROPORTION: Value cannot be negative or zero"), a force below 0 on the negative one.
        var negative = symmetric ? user ? -positive : positive : user ? Below("ForceNeg") : Above("RatioNeg");
        if (!symmetric && !user) notProven.Add("a proportion of its own on the negative side");
        return new(type, symmetric, user, positive, negative, drops, plus, minus) { NotProven = notProven };
    }

    static IEnumerable<string> ForceControlledNames(StructuralModel m) =>
        EdbEdits.ForceControlledTables.Keys.SelectMany(t => m.DefinitionTables?.GetValueOrDefault(t) ?? []).Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0);

    /// <summary>The force-controlled hinges a save writes from their rows: names only the Engine's model has rows of, that parse.</summary>
    static HashSet<string> RowForceControlled(StructuralModel before, StructuralModel target)
    {
        var had = ForceControlledNames(before).ToHashSet(StringComparer.Ordinal);
        return ForceControlledNames(target).Where(n => !had.Contains(n) || HingeChanged(before, target, EdbEdits.ForceControlledTables.Keys, n)).Distinct().Where(n => ForceControlledFromRows(target, n, out _) is not null).ToHashSet(StringComparer.Ordinal);
    }

    static void ForceControlledPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var name in RowForceControlled(was, now).Order(StringComparer.Ordinal))
        {
            var h = ForceControlledFromRows(now, name, out _)!;
            HingeStep(was, EdbEdits.ForceControlledTables.Keys, name, "force-controlled hinge definition", Do, (e, name) => e.AddForceControlledHinge(name, h));
        }
    }

    /// <summary>Each written force controlled hinge against the record its rows make: the same, field for field, GUIDs aside.</summary>
    static IEnumerable<string> ForceControlledRowDifferences(StructuralModel target, ICollection<string> hinges, Lazy<ProgramModel> opened)
    {
        if (hinges.Count == 0) yield break;
        var list = opened.Value.Section(6).Items?.ElementAtOrDefault(11)?.Items ?? [];
        var edits = new EdbEdits(opened.Value);
        foreach (var name in hinges.Order(StringComparer.Ordinal))
        {
            var h = ForceControlledFromRows(target, name, out var why);
            var rec = list.FirstOrDefault(x => x.Field("Name")?.Text == name);
            if (h is null) yield return $"force-controlled hinge definition {name}: {why}";
            else if (rec is null || rec.Items![2].Number != h.Type) yield return $"force-controlled hinge definition {name} is not in the file";
            else if (HingeDifference(rec, edits.ForceControlledRecord(name, h), "") is { } at) yield return $"force-controlled hinge definition {name}: {at} is not in the file as the Engine has it";
        }
    }
}
