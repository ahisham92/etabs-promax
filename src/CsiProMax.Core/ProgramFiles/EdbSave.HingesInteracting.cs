using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Interacting hinge definitions in the .EDB: written from the form's rows (EdbEdits.AddInteractingHinge) with each value
/// where ETABS 23.2 keeps it (GP9c and GP9d, 2026-12-23) and read back. What does not apply is not written, as ETABS leaves
/// it: a length on a hinge by rotation, the scale factors and points of a surface that is not the user's. A user surface's
/// first and last points are the ends the form gives (POvSFFirst, POvSFLast), not what its rows say there: ETABS's own rule
/// (GP9d's ENDS), so rows that say another value there are refused by name.
/// </summary>
public static partial class EdbSave
{
    static readonly Dictionary<int, HashSet<string>> InteractingKeys = new()
    {
        [9] = Keys("MRSymType", "AxialForce", "SymType", "M3SF", "M3OverSF", "NumCurves"),
        [7] = Keys("IsMRSym", "NumForces", "MRForce", "CurveForce", "AxLoadDisp", "IsSymmetric", "NumPoints", "PSF", "POvSFFirst", "M2OvSFFirst", "POvSFLast", "M2OvSFLast", "Curve", "POverSF"),
        [8] = [.. Keys("IsMRSym", "NumForces", "MRForce", "CurveForce", "AxLoadDisp", "IsSymmetric", "NumPoints", "PSF", "POvSFFirst", "M3OvSFFirst", "POvSFLast", "M3OvSFLast", "Curve", "POverSF", "M3SF", "M3OverSF").Except(["M2SF", "M2OverSF"])],
        [10] = Keys("MRSymType", "NumForces", "MRForce", "CurveForce", "AxLoadDisp", "SymType", "NumCurves", "NumPoints", "PSF", "M3SF", "POvSFFirst", "M2OvSFFirst", "M3OvSFFirst", "POvSFLast", "M2OvSFLast", "M3OvSFLast", "Curve", "POverSF", "M3OverSF"),
    };

    static HashSet<string> Keys(params string[] own) => new([.. own, "Name", "GUID", "FDType", "AddBC", "AddCD", "NumAngles", "MRAngle", "MRCurveNum", "CurveAngle", "MRPoint", "Moment", "Rotation", "IO", "LS", "CP", "BeyondE",
        "SFType", "UserSFRot", "UserSFCur", "LengthType", "SSAbsLen", "SSRelLen", "IntSurfType", "M2SF", "Point", "M2OverSF"], StringComparer.OrdinalIgnoreCase);

    // The surface kinds by ETABS's number, in the words of its own table (Material is "Default" on the form).
    static readonly string[][] InteractingSurfaces = [["User", "User Definition"], ["AISC-LRFD"], ["ASCE 41-13"], ["ACI 318-02"], ["Material", "Default"], ["ASCE 41-17"]];
    static readonly string[][] InteractingSymmetries = [["Circular"], ["Double", "Doubly Symmetric"], ["None", "No Symmetry"]];

    static bool SameWord(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase) || E2kText.TryNumber(a, out var x) && E2kText.TryNumber(b, out var y) && Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(y));

    /// <summary>An interacting hinge the Engine holds as rows: what AddInteractingHinge takes, or why not.</summary>
    public static EdbEdits.InteractingHinge? InteractingHingeFromRows(StructuralModel m, string name, out string? why)
    {
        var found = EdbEdits.InteractingHingeTables.Select(t => (t.Key, Type: t.Value, Rows: m.DefinitionTables?.GetValueOrDefault(t.Key)?.Where(r => r.GetValueOrDefault("Name") == name).ToList() ?? []))
            .Where(t => t.Rows.Count > 0).ToList();
        if (found.Count != 1) { why = found.Count == 0 ? "no rows of an interacting hinge table" : "rows in more than one hinge table"; return null; }
        try { why = null; return Interacting(found[0].Type, found[0].Rows); }
        catch (FormatException e) { why = e.Message; return null; }
    }

    static EdbEdits.InteractingHinge Interacting(int type, List<Dictionary<string, string>> rows)
    {
        foreach (var r in rows)
            if (r.FirstOrDefault(kv => kv.Value.Length > 0 && !InteractingKeys[type].Contains(kv.Key)) is { Key: { } extra }) throw new FormatException($"a value the form does not have ({extra})");
        double? First(string k) => FirstNumber(rows, k);
        int Option(string key, int none, params string[][] words) => HingeOption(rows, key, none, words);
        string[] yes = Yes, no = No;

        var curved = Option("FDType", 0, ["Moment-Rotation"], ["Moment-Curvature"]) == 1;
        var (addBC, addCD) = (Option("AddBC", 0, no, yes) == 1, Option("AddCD", 0, no, yes) == 1);
        var extrapolated = Option("BeyondE", 0, ["Drops to Zero"], ["Extrapolated"]) == 1;
        double? user = null;
        if (Option("SFType", 0, ["Yield", "Yield Rotation", "Yield Curvature"], ["User"]) == 1)
            user = First(curved ? "UserSFCur" : "UserSFRot") ?? throw new FormatException($"{(curved ? "UserSFCur" : "UserSFRot")}, the user's scale factor, not given");
        double length = 0.1;
        var absolute = curved && Option("LengthType", 0, ["Relative"], ["Absolute"]) == 1;
        if (curved) length = First(absolute ? "SSAbsLen" : "SSRelLen") ?? (absolute ? throw new FormatException("SSAbsLen, the hinge length, not given") : 0.1);
        if (length <= 0) throw new FormatException("a hinge length that is not above 0");

        // The forces and angles, and a curve for each force and angle.
        double[] Listed(string key, string count)
        {
            var values = rows.Select(r => Num(r, key)).Where(x => x is not null).Select(x => x!.Value).ToArray();
            if (First(count) is { } said && said != values.Length) throw new FormatException($"{count} {E2kText.Number(said)} with {values.Length} given ({key})");
            return values;
        }
        var angles = Listed("MRAngle", "NumAngles");
        var forces = type == 9 ? [] : Listed("MRForce", "NumForces");
        if (angles.Length == 0 || type != 9 && forces.Length == 0) throw new FormatException("no angle or no axial force of the moment curves");
        var symmetry = type is 7 or 8 ? Option("IsMRSym", 0, yes, no) : Option("MRSymType", 0, InteractingSymmetries);
        if (type is 7 or 8 && angles.Length != symmetry + 1) throw new FormatException($"{angles.Length} angles: a symmetric P-M2 or P-M3 hinge has one, another has two");
        if (type is 9 or 10 && symmetry == 0 && angles.Length != 1) throw new FormatException("more than one angle on circular moment curves");
        var count = Math.Max(1, forces.Length) * angles.Length;
        if (rows.Any(r => Num(r, "MRCurveNum") is { } c && !(c >= 1 && c <= count && c % 1 == 0))) throw new FormatException($"a curve number other than 1 to {count}, one for each axial force and angle");
        var curves = Enumerable.Range(1, count).Select(c =>
        {
            var by = new Dictionary<string, (double F, double D)>();
            double[]? acceptance = null;
            foreach (var r in rows.Where(r => Num(r, "MRCurveNum") == c && (r.GetValueOrDefault("MRPoint") ?? "").Length > 0))
            {
                var p = r["MRPoint"];
                if (p is not ("A" or "B" or "BC" or "C" or "CD" or "D" or "E") || by.ContainsKey(p) || Num(r, "Moment") is not { } force || Num(r, "Rotation") is not { } rotation) throw new FormatException($"curve {c}: point {p} twice, unnamed or without its moment and rotation");
                by[p] = (force, rotation);
                if (Num(r, "IO") is { } io && Num(r, "LS") is { } ls && Num(r, "CP") is { } cp) acceptance = [io, ls, cp];
                if (Num(r, "CurveForce") is { } f && forces.Length > 0 && f != forces[(c - 1) / angles.Length] || Num(r, "CurveAngle") is { } a && a != angles[(c - 1) % angles.Length])
                    throw new FormatException($"curve {c} is not of its axial force and angle (the curves go through the angles of the first force, then of the next)");
            }
            if (new[] { "A", "B", "C", "D", "E" }.Any(p => !by.ContainsKey(p)) || by["A"] != (0, 0)) throw new FormatException($"curve {c}: points A to E, with A at 0");
            if (Math.Abs(by["B"].F - 1) > 1e-9) throw new FormatException($"curve {c}: moment {E2kText.Number(by["B"].F)} at point B, which ETABS keeps at 1 (the moments are over the yield moment)");
            if (acceptance is null) throw new FormatException($"curve {c}: IO, LS, CP");
            if (by.ContainsKey("BC") && !addBC || by.ContainsKey("CD") && !addCD) throw new FormatException($"curve {c}: a point BC or CD on a hinge without them (AddBC, AddCD)");
            return new EdbEdits.MomentCurve(by["B"], by["C"], by["D"], by["E"], by.TryGetValue("BC", out var bc) ? bc : null, by.TryGetValue("CD", out var cd) ? cd : null, acceptance);
        }).ToList();

        var surface = Option("IntSurfType", 4, InteractingSurfaces);
        List<string> notProven = type == 8 ? ["the P-M3 type"] : [];
        if (curved && user is not null) notProven.Add("the user's scale factor for curvature");
        return new EdbEdits.InteractingHinge(type, curves, forces, angles, surface)
        {
            CurveType = curved ? 2 : 1, Length = length, LengthAbsolute = absolute, AddBC = addBC, AddCD = addCD, Extrapolated = extrapolated, UserScale = user, MomentSymmetry = symmetry,
            Proportional = type != 9 && Option("AxLoadDisp", 0, ["EPP", "Elastic-Perfectly Plastic"], ["Proportional"]) == 1, AxialForce = type == 9 ? First("AxialForce") ?? 0 : 0,
            User = surface == 0 ? UserSurfaceOf(type, rows, notProven) : null, NotProven = notProven,
        };
    }

    static readonly string[] Yes = ["Yes", "True"], No = ["No", "False"];

    static double? Num(Dictionary<string, string> r, string k) => (r.GetValueOrDefault(k) ?? "") is { Length: > 0 } v ? E2kText.TryNumber(v, out var x) ? x : throw new FormatException($"{k} {v}, which is not a number") : null;

    static double? FirstNumber(List<Dictionary<string, string>> rows, string k) => rows.Select(r => Num(r, k)).FirstOrDefault(x => x is not null);

    /// <summary>Which of the form's words a hinge's option says: its place in the list, or what stands when none is given.</summary>
    static int HingeOption(List<Dictionary<string, string>> rows, string key, int none, params string[][] words)
    {
        var v = rows.Select(r => r.GetValueOrDefault(key) ?? "").FirstOrDefault(v => v.Length > 0);
        return v is null ? none : Array.FindIndex(words, w => w.Contains(v, StringComparer.OrdinalIgnoreCase)) is var i and >= 0 ? i : throw new FormatException($"{key} {v} (the form has {string.Join(", ", words.Select(w => w[0]))})");
    }

    /// <summary>The user's own interaction surface as a hinge's rows give it.</summary>
    static EdbEdits.UserSurface UserSurfaceOf(int type, List<Dictionary<string, string>> rows, List<string> notProven)
    {
        double? First(string k) => FirstNumber(rows, k);
        int Option(string key, int none, params string[][] words) => HingeOption(rows, key, none, words);
        var one = type is 7 or 8;
        var kind = one ? Option("IsSymmetric", 0, Yes, No) == 0 ? 1 : 2 : Option("SymType", 1, InteractingSymmetries);
        int Count(string key, int none) => First(key) is { } x ? x >= 1 && x <= 1000 && x % 1 == 0 ? (int)x : throw new FormatException($"{key} {E2kText.Number(x)}") : none;
        // An M2M3 hinge has one curve around the axes: its points are the record's curves, at one axial force.
        var given = rows.Where(r => (r.GetValueOrDefault("Point") ?? "").Length > 0).ToList();
        var points = type == 9 ? 1 : Count("NumPoints", 11);
        var across = type == 9 ? given.Count : one ? kind == 1 ? 1 : 2 : Count("NumCurves", kind == 0 ? 1 : 5);
        if (across == 0 || type != 9 && points < 3) throw new FormatException("a user surface without its points");
        if (type == 10 && kind == 0 && across != 1) throw new FormatException("more than one curve on a circular surface");
        double[] p = new double[points * across], m2 = new double[p.Length], m3 = new double[p.Length];
        var seen = new bool[p.Length];
        if (type != 9)
        {
            // The ends, the same on every curve; ETABS keeps moments there only on a surface without symmetry.
            for (var c = 0; c < across; c++)
                foreach (var (end, at) in new[] { ("First", c), ("Last", (points - 1) * across + c) })
                {
                    (seen[at], p[at]) = (true, First("POvSF" + end) ?? (end == "First" ? -1 : 1));
                    var (a, b) = (type == 8 ? 0 : First("M2OvSF" + end) ?? 0, type != 7 ? First("M3OvSF" + end) ?? 0 : 0);
                    if (kind == 2) (m2[at], m3[at]) = (a, b);
                    else if (a != 0 || b != 0) throw new FormatException($"a moment at the {end.ToLowerInvariant()} point of a symmetric surface, where ETABS keeps none");
                    if ((m2[at], m3[at]) != (0, 0) && !notProven.Contains("a moment at the end of the surface")) notProven.Add("a moment at the end of the surface");
                }
        }
        foreach (var r in given)
        {
            var (pt, cu) = type == 9 ? (1, Num(r, "Point")!.Value) : (Num(r, "Point")!.Value, Num(r, "Curve") ?? (one && across == 1 ? 1 : throw new FormatException("a surface point without its curve")));
            if (pt < 1 || pt > points || cu < 1 || cu > across || pt % 1 != 0 || cu % 1 != 0) throw new FormatException($"surface point {E2kText.Number(pt)} of curve {E2kText.Number(cu)}: the surface has {points} points on {across} curves");
            var i = ((int)pt - 1) * across + (int)cu - 1;
            // ETABS takes the ends from POvSFFirst and POvSFLast and drops what the rows of the end points say: another value there is refused, never lost.
            if (type != 9 && (pt == 1 || pt == points))
            {
                foreach (var (key, end) in new[] { ("POverSF", p[i]), ("M2OverSF", m2[i]), ("M3OverSF", m3[i]) })
                    if (Num(r, key) is { } x && Math.Abs(x - end) > 1e-9) throw new FormatException($"{key} {E2kText.Number(x)} at surface point {E2kText.Number(pt)} of curve {E2kText.Number(cu)}, where the surface's {(pt == 1 ? "first" : "last")} point is {E2kText.Number(end)}: give both the same");
                continue;
            }
            if (seen[i]) throw new FormatException($"surface point {E2kText.Number(pt)} of curve {E2kText.Number(cu)} twice");
            if (type != 9 && Num(r, "POverSF") is null || type != 8 && Num(r, "M2OverSF") is null || type != 7 && Num(r, "M3OverSF") is null) throw new FormatException($"surface point {E2kText.Number(pt)} of curve {E2kText.Number(cu)} without its values over the scale factors");
            (seen[i], p[i], m2[i], m3[i]) = (true, Num(r, "POverSF") ?? 0, Num(r, "M2OverSF") ?? 0, Num(r, "M3OverSF") ?? 0);
        }
        if (seen.Any(x => !x)) throw new FormatException($"all {points} points of the {across} surface curves");
        // ETABS took a PM2M3 surface of several curves in GP9d; it skipped the points of a circular and of a PM2 one, and M2M3 was not tried.
        if (type != 10 || kind == 0) notProven.Add("the user interaction surface");
        double Factor(string k) => First(k) is { } x ? x > 0 ? x : throw new FormatException($"{k} {E2kText.Number(x)}, which must be above 0") : throw new FormatException($"{k}, a scale factor of the user surface, not given");
        return new EdbEdits.UserSurface(across, points, kind, p, m2, m3, [type == 9 ? 1 : Factor("PSF"), type == 8 ? 1 : Factor("M2SF"), type == 7 ? 1 : Factor("M3SF")]);
    }

    static HashSet<string> RowInteractingHinges(StructuralModel before, StructuralModel target)
    {
        IEnumerable<string> Names(StructuralModel m) => EdbEdits.InteractingHingeTables.Keys.SelectMany(t => m.DefinitionTables?.GetValueOrDefault(t) ?? []).Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0);
        var had = Names(before).ToHashSet(StringComparer.Ordinal);
        return Names(target).Where(n => !had.Contains(n) || HingeChanged(before, target, EdbEdits.InteractingHingeTables.Keys, n)).Distinct().Where(n => InteractingHingeFromRows(target, n, out _) is not null).ToHashSet(StringComparer.Ordinal);
    }

    static void InteractingHingePlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var name in RowInteractingHinges(was, now).Order(StringComparer.Ordinal))
        {
            var h = InteractingHingeFromRows(now, name, out _)!;
            HingeStep(was, EdbEdits.InteractingHingeTables.Keys, name, "hinge definition", Do, (e, name) => e.AddInteractingHinge(name, h));
        }
    }

    /// <summary>The interacting hinge in the file against the record the Engine's rows make, value by value.</summary>
    static IEnumerable<string> InteractingRowDifferences(StructuralModel target, ICollection<string> hinges, Lazy<ProgramModel> opened)
    {
        if (hinges.Count == 0) yield break;
        var list = opened.Value.Section(6).Items?.ElementAtOrDefault(11)?.Items ?? [];
        var edits = new EdbEdits(opened.Value);
        foreach (var name in hinges.Order(StringComparer.Ordinal))
        {
            var h = InteractingHingeFromRows(target, name, out _);
            var rec = list.FirstOrDefault(x => x.Field("Name")?.Text == name);
            if (h is null || rec is null || rec.Items![2].Number != h.Type) { yield return $"hinge definition {name} is not in the file as an interacting hinge"; continue; }
            if (HingeDifference(rec, edits.InteractingRecord(name, h), "") is { } at) yield return $"hinge definition {name}: {at} is not in the file as the Engine has it";
        }
    }

    /// <summary>Where two hinge records first differ, their name and GUID aside; null when they are the same.</summary>
    static string? HingeDifference(Value file, Value ours, string at)
    {
        if (ours.Name is "Guid" or "Name") return null;
        if (file.Items is null || ours.Items is null)
        {
            if ((file.Items?.Count ?? 0) != (ours.Items?.Count ?? 0)) return at;
            var same = file.Kind == RecordLayouts.Kind.Double && ours.Kind == RecordLayouts.Kind.Double ? Math.Abs(file.Double - ours.Double) is var off && (off == 0 || off <= 1e-9 * Math.Abs(ours.Double)) || file.Bytes.AsSpan().SequenceEqual(ours.Bytes) : file.Number == ours.Number && file.Bytes.AsSpan().SequenceEqual(ours.Bytes);
            return same ? null : at;
        }
        if (file.Items.Count != ours.Items.Count) return at + " (how many)";
        return file.Items.Zip(ours.Items).Select((x, i) => HingeDifference(x.First, x.Second, at + (at.Length > 0 ? " > " : "") + (x.Second.Name is { Length: > 0 } n ? n : i.ToString(System.Globalization.CultureInfo.InvariantCulture)))).FirstOrDefault(d => d is not null);
    }
}
