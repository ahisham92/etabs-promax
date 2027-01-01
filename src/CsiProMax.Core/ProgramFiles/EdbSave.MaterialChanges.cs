using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A material the file has, changed anywhere in its form (Define > Material Properties > Modify/Show), for ETABS and SAFE
/// alike. The single-change test of 2026-12-23 had every value but the weight, E, U, A, f'c, the notes and the modal
/// damping refused: the strengths on SAFE, the nonlinear data, the acceptance strains, the time dependent code and its
/// values, the colour, the viscous damping and the type. What the program's own saves show is said plainly; the rest
/// is written into the fields the reader takes it from and said to be not proven.
/// </summary>
public static partial class EdbSave
{
    const string UserCurveTable = "User Stress-Strain Curves", UserTimeTables = "Time Dependence - User ";

    static bool SameNumber(double? a, double? b) => a is null && b is null || a is { } x && b is { } y && Math.Abs(x - y) <= 1e-9 * Math.Max(Math.Abs(x), Math.Abs(y)); // of the number itself: a weight in N, mm is 2.5e-8

    /// <summary>A material's nonlinear line and time dependent code as the file words them: a user curve has no strains and
    /// no slope, its points stand on lines of their own (CUSER in tables-a), and the energy factor is the Concrete hysteresis's.</summary>
    static List<List<string>> OtherCurve() => [["STRAIN", "-1", "STRESS", "-1"], ["STRAIN", "0", "STRESS", "0", "POINTID", E2kText.Quote("A")], ["STRAIN", "1", "STRESS", "1"]];

    /// <summary>A concrete's time dependent code stands twice: as the form's own (Concrete Data's TimeType) and as the text file's word. The form's is the one
    /// followed, unless <paramref name="given"/> names the text's own word.</summary>
    internal static void TimeCodeLine(Material m, string? given)
    {
        var row = m.Tables?.GetValueOrDefault("Concrete Data") is [var r] ? r : null;
        if (given is { Length: > 0 } && EdbEdits.TimeCodeName(given) is { } name) { if (row?.ContainsKey("TimeType") == true) row["TimeType"] = name; return; }
        if (row?.GetValueOrDefault("TimeType") is not { Length: > 0 } type || EdbEdits.TimeCodeWord(type) is not { } word) return;
        if (m.Lines.Find(l => l.Count > 1 && l[0] == "TIMEDEPCONCCODE") is { } line) line[1] = E2kText.Quote(word);
        else m.Lines.Insert(m.Lines.FindIndex(l => l.Count > 0 && l[0] == "HYSTYPE") is >= 0 and var at ? at : m.Lines.Count, ["TIMEDEPCONCCODE", E2kText.Quote(word)]);
    }

    static void MaterialFormWords(StructuralModel m)
    {
        foreach (var x in m.Materials)
        {
            var line = x.Lines.FirstOrDefault(l => l.Count > 1 && l[0] == "HYSTYPE");
            // An Other material is Elastic, with its acceptance strains and nothing of a concrete's or a steel's curve (EdbModel.Other).
            if (x.Type == "Other" && (line is null || !line.Contains("IGNORETENSIONACCEPTANCE")))
            {
                List<string> own = ["HYSTYPE", E2kText.Quote("Elastic")];
                foreach (var (word, start) in new[] { ("IOTENSION", 0.01), ("LSTENSION", 0.02), ("CPTENSION", 0.05), ("IOCOMPRESSION", 0.005), ("LSCOMPRESSION", 0.01), ("CPCOMPRESSION", 0.02) })
                    own.AddRange([word, E2kText.Number(x.Number(word) ?? start)]);
                own.AddRange(["IGNORETENSIONACCEPTANCE", E2kText.Quote("No")]);
                x.Lines.RemoveAll(l => l.Count > 0 && l[0] is "HYSTYPE" or "TIMEDEPCONCCODE" or "DESIGNTYPE");
                x.Lines.AddRange([["DESIGNTYPE", E2kText.Quote("OTHER")], own]);
                x.Lines.RemoveAll(l => l.Count > 0 && l[0] == "STRAIN");
                x.Lines.AddRange(OtherCurve());
                continue;
            }
            if (x.IsConcrete && m.Target != ProgramOptions.Sap2000) TimeCodeLine(x, null);
            if (line is null) continue;
            void Off(string word) { for (var i = line.Count - 2; i >= 0; i -= 2) if (line[i] == word) line.RemoveRange(i, 2); }
            if (x.Tables?.GetValueOrDefault("Hysteresis Parameters - Concrete") is [var energy] && energy.GetValueOrDefault("EnrgyDegFac") is { } factor && E2kText.TryNumber(factor, out var e) && x.Get("HYSTYPE") == "Concrete")
            {
                Off("ENERGYDEGFACT");
                line.InsertRange(2, ["ENERGYDEGFACT", E2kText.Number(e)]);
                energy.Remove("EnrgyDegFac");
                if (energy.Count == 0) x.Tables.Remove("Hysteresis Parameters - Concrete");
            }
            if (x.Get("SSTYPE") == "User" && (x.IsConcrete || x.Type is "Steel" or "Rebar" or "Tendon"))
            {
                foreach (var word in new[] { "STRAINATFC", "STRAINATULTIMATE", "STRAINATHARDENING", "STRAINATMAXSTRESS", "STRAINATRUPTURE", "FINALSLOPE" }) Off(word);
                if (x.Tables?.GetValueOrDefault(UserCurveTable) is { Count: > 0 } rows && rows.All(r => E2kText.TryNumber(r.GetValueOrDefault("Strain") ?? "", out _) && E2kText.TryNumber(r.GetValueOrDefault("Stress") ?? "", out _)))
                {
                    x.Lines.RemoveAll(l => l.Count > 0 && l[0] == "STRAIN");
                    foreach (var r in rows)
                    {
                        E2kText.TryNumber(r["Strain"], out var strain); E2kText.TryNumber(r["Stress"], out var stress);
                        x.Lines.Add(["STRAIN", E2kText.Number(strain), "STRESS", E2kText.Number(stress), .. r.GetValueOrDefault("PointID") is { Length: > 0 } id ? ["POINTID", E2kText.Quote(id)] : Array.Empty<string>()]);
                    }
                    x.Tables.Remove(UserCurveTable);
                }
            }
            if (x.Tables is { Count: 0 }) x.Tables = null;
        }
    }

    /// <summary>
    /// A material made User Defined with no points given takes the curve the program worked out for it, which the file holds beside its own:
    /// the form's Convert to User Defined does the same (Ahmed 2026-12-24: carry out the user's steps, do not refuse).
    /// </summary>
    static void ProgramCurves(ProgramFile file, StructuralModel m)
    {
        var bare = m.Materials.Where(x => x.Type is "Concrete" or "Steel" or "Rebar" or "Tendon" && x.Get("SSTYPE") == "User" && !x.Lines.Exists(l => l.Count > 0 && l[0] == "STRAIN")).ToList();
        if (bare.Count == 0) return;
        var held = ProgramModel.Open(file).Section(2).Field("Materials")?.Items ?? [];
        foreach (var x in bare)
        {
            if (held.Find(r => r.Field("Name")?.Text == x.Name)?.Field("SSCurves")?.Items?.FirstOrDefault() is not { Items: { Count: > 3 } c } curve) continue;
            List<Value> strain = curve.Field("Strain")?.Items ?? [], stress = curve.Field("Stress")?.Items ?? [], ids = c[3].Items ?? [];
            for (var i = 0; i < strain.Count && i < stress.Count; i++)
            {
                var id = i < ids.Count ? ids[i].Number : 0;
                x.Lines.Add(["STRAIN", E2kText.Number(strain[i].Double), "STRESS", E2kText.Number(stress[i].Double), .. id != 0 ? ["POINTID", E2kText.Quote((id < 0 ? "-" : "") + (char)('A' + Math.Abs(id) - 1))] : Array.Empty<string>()]);
            }
        }
    }

    /// <summary>The words of a material's nonlinear line and its time dependent code.</summary>
    static Dictionary<string, string> NonlinearWords(Material m)
    {
        var words = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var l in m.Lines.Where(l => l.Count > 1 && l[0] is "HYSTYPE" or "TIMEDEPCONCCODE"))
            for (var i = 0; i + 1 < l.Count; i += 2) words[l[i]] = l[i + 1].Trim('"');
        return words;
    }

    static List<(double Strain, double Stress, int Id)> CurveOf(Material m) =>
        [.. m.Lines.Where(l => l.Count > 3 && l[0] == "STRAIN").Select(l =>
        {
            E2kText.TryNumber(l[1], out var strain); E2kText.TryNumber(l[3], out var stress);
            var id = l.Count > 5 ? l[5].Trim('"') : "";
            var letter = id.TrimStart('-');
            return (strain, stress, letter.Length == 1 && char.ToUpperInvariant(letter[0]) is >= 'A' and <= 'Z' and var c ? (id[0] == '-' ? -1 : 1) * (c - 'A' + 1) : 0);
        })];

    static bool TwoNames(FrameSection f) => f.Shape is "Concrete Rectangular" or "Concrete Circle" or "Steel Rectangular" or "Steel Circle";

    /// <summary>A rectangle or circle is one shape to ETABS, of concrete or of steel (S-RECT and Y51, 2026-12-31): the Engine's name of it follows its material.</summary>
    static void NameByMaterial(StructuralModel m)
    {
        var types = m.Materials.GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First().IsConcrete);
        foreach (var f in m.FrameSections)
            if (TwoNames(f) && types.TryGetValue(f.Material, out var concrete) && f.Shape.StartsWith("Concrete ", StringComparison.Ordinal) != concrete)
                foreach (var l in f.Lines) if (l.IndexOf("SHAPE") is >= 0 and var at && at + 1 < l.Count) l[at + 1] = E2kText.Quote((concrete ? "Concrete " : "Steel ") + f.Shape[(f.Shape.IndexOf(' ') + 1)..]);
    }

    /// <summary>The steps for the materials the file has already: values, strengths, grade, type, nonlinear data and curve.
    /// Only what changed is written: the rest stays as the file has it to the last digit (the text has 12 decimals).</summary>
    static void MaterialChangePlan(StructuralModel was, StructuralModel now, bool safe, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        foreach (var m in now.Materials)
        {
            if (was.Materials.Find(x => x.Name == m.Name) is not { } old) continue;
            var (mn, type, concrete, retyped) = (m.Name, m.Type, m.IsConcrete, old.Type != m.Type);
            if (type is not ("Concrete" or "Steel" or "Rebar" or "Tendon" or "Other")) continue;
            // A concrete section on a material that is no concrete is another section to the program (a Steel Rectangular).
            if (retyped && (old.IsConcrete || concrete) && now.FrameSections.Where(f => f.Material == m.Name && f.Shape.StartsWith("Concrete ", StringComparison.Ordinal) == old.IsConcrete && !TwoNames(f)).Select(f => f.Name).ToList() is { Count: > 0 } on)
            {
                No($"material {mn} made {type} while {(old.IsConcrete ? "concrete" : "steel")} section{(on.Count == 1 ? "" : "s")} {string.Join(", ", on.Take(3))}{(on.Count > 3 ? $" and {on.Count - 3} more" : "")} use it: give them another material first, as the program turns them into other shapes; this");
                continue;
            }
            // A concrete has a time dependent code to ETABS, CEB-FIP 90 until another is picked, so a material made concrete gets it too (R10, 2026-12-31).
            if (retyped && concrete && !safe && m.Get("TIMEDEPCONCCODE") is null) m.Lines.Add(["TIMEDEPCONCCODE", E2kText.Quote("CEBFIP90")]);
            if (retyped) Do($"material {mn}: made {type}{NotProvenMark}", e => e.SetMaterialType(mn, type));
            double? New(string word) => m.Number(word) is { } v && (retyped || !SameNumber(v, old.Number(word))) ? v : null;
            var (wt, ev, uv, av, fc) = (New("WEIGHTPERVOLUME"), New("E"), New("U"), New("A"), concrete ? New("FC") : null);
            var (fy, fu, fye, fue) = (New("FY"), New("FU"), New("FYE"), New("FUE"));
            var grade = m.Get("GRADE") is { } g && g != old.Get("GRADE") ? g : null;
            var uniaxial = type is "Rebar" or "Tendon";
            var (basic, strength) = ((wt ?? ev ?? uv ?? av) is not null, (fc ?? fy ?? fu ?? fye ?? fue) is not null);
            if (basic || strength || grade is not null)
            {
                // The program's own saves: ETABS E alone (38 of series 2), Fy or Fu alone (145 to 147), a steel's, a concrete's and a
                // rebar's strength (RN2) and a steel's and a concrete's weight, U and A (RN10, 2026-12-23); SAFE a concrete's and a steel's
                // weight, E, U and A and a concrete's f'c. A grade, a tendon's values and the rest are not proven.
                var seen = !retyped && grade is null && (safe ? concrete || type == "Steel" && !strength : type != "Tendon" && (type != "Rebar" || (wt ?? av) is null));
                Do($"material {mn}: values changed{(seen ? "" : NotProvenMark)}", e =>
                {
                    if (uniaxial) e.SetUniaxialMaterial(mn, grade, wt, ev, av, fy, fu, fye, fue);
                    else if (basic || grade is not null) e.SetMaterialValues(mn, grade, wt, ev, uv, av);
                    if (fc is { } f) e.ChangeConcreteStrength(mn, f);
                    if (strength && type == "Steel") e.SetSteelValues(mn, fy, fu, fye, fue, null, null, null, null, null, null, null);
                    if (strength && !concrete) e.ClearStrengthCurves(mn);
                });
            }
            var (words, before) = (NonlinearWords(m), NonlinearWords(old));
            var changed = words.Where(kv => retyped || !before.TryGetValue(kv.Key, out var b) || b != kv.Value && !(E2kText.TryNumber(b, out var x) && E2kText.TryNumber(kv.Value, out var y) && SameNumber(x, y)))
                .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
            if (type == "Other") changed.Remove("HYSTYPE"); // an Other material is Elastic: its record keeps no choice
            var (points, had) = (CurveOf(m), retyped ? [] : CurveOf(old));
            // The points stand in the material's own curve whatever its type: ETABS saved a concrete's (CUSER), a steel's (A992Fy50) and an
            // Other's there, and a rebar's and a tendon's go the same way, not proven (Ahmed 2026-12-23: build them, do not wait).
            if (changed.GetValueOrDefault("SSTYPE") == "User" && points.Count == 0)
            {
                No($"material {mn}: a user stress-strain curve, whose points are not given (table User Stress-Strain Curves),");
                continue;
            }
            if (changed.Count > 0) Do($"material {mn}: {string.Join(", ", changed.Keys)}{NotProvenMark}", e => e.SetMaterialNonlinear(mn, type, changed));
            if (words.GetValueOrDefault("SSTYPE") == "User" && points.Count > 0 && !points.SequenceEqual(had)) Do($"material {mn}: its own stress-strain curve{NotProvenMark}", e => e.SetMaterialCurve(mn, points));
        }
    }

    /// <summary>The values of the forms' tables the record holds and the text does not: (material, place, value).</summary>
    static IEnumerable<(Material Material, EdbEdits.MaterialPlace Place, double Value)> MaterialRowValues(StructuralModel m) =>
        from x in m.Materials
        where x.Tables is not null
        from place in EdbEdits.MaterialPlaces
        where x.Tables!.GetValueOrDefault(place.Table) is [var row] && row.ContainsKey(place.Key)
        let v = EdbEdits.MaterialValueOf(place, x.Tables![place.Table][0][place.Key])
        where v is not null
        select (x, place, v.Value);

    /// <summary>The form values that differ from the file's, as steps after the materials are written.</summary>
    static void MaterialRowsPlan(StructuralModel before, StructuralModel target, ProgramFile file, List<(string What, Action<EdbEdits> Step)> plan, List<string> edits)
    {
        void Do(string what, Action<EdbEdits> step) { plan.Add((what, step)); edits.Add(what); }
        var values = MaterialRowValues(target).ToList();
        if (values.Count > 0)
        {
            var opened = ProgramModel.Open(file);
            foreach (var (m, place, value) in values)
            {
                if (EdbEdits.MaterialValueAt(opened, m.Name, m.Type, place) is { } held && SameNumber(held, value)) continue;
                var (name, type) = (m.Name, m.Type);
                Do($"material {name}: {place.Table} {place.Key}{NotProvenMark}", e => e.SetMaterialValueAt(name, type, place, value));
            }
        }
        foreach (var m in target.Materials.Where(m => m.IsConcrete))
            foreach (var (table, rows) in m.Tables ?? [])
            {
                if (!table.StartsWith(UserTimeTables, StringComparison.Ordinal)) continue;
                var old = before.Materials.Find(w => w.Name == m.Name)?.Tables?.GetValueOrDefault(table);
                if (old is not null && System.Text.Json.JsonSerializer.Serialize(old) == System.Text.Json.JsonSerializer.Serialize(rows)) continue;
                var name = m.Name;
                Do($"material {name}: {table}{NotProvenMark}", e => e.SetUserTimeDependence(name, table, rows));
            }
    }

    /// <summary>The written form values read back against the Engine's.</summary>
    static IEnumerable<string> MaterialRowDifferences(StructuralModel target, byte[] written)
    {
        var values = MaterialRowValues(target).ToList();
        if (values.Count == 0) yield break;
        var back = ProgramModel.Open(ProgramFile.Read(written));
        foreach (var (m, place, value) in values)
            if (EdbEdits.MaterialValueAt(back, m.Name, m.Type, place) is var got && !SameNumber(got, value))
                yield return $"material {m.Name}: the file's {place.Table} {place.Key} is {(got is { } v ? N(v) : "none")}, the Engine's {N(value)}";
    }

    /// <summary>A material's tables without what MaterialRowsPlan writes, for the check of rows the file has no place for.</summary>
    static Dictionary<string, List<Dictionary<string, string>>>? WithoutMaterialValues(Material m, Dictionary<string, List<Dictionary<string, string>>>? tables)
    {
        if (tables is null) return null;
        var copy = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (table, rows) in tables)
        {
            if (m.IsConcrete && table.StartsWith(UserTimeTables, StringComparison.Ordinal)) continue;
            var places = EdbEdits.MaterialPlaces.Where(p => p.Table.Equals(table, StringComparison.OrdinalIgnoreCase)).ToDictionary(p => p.Key);
            var left = rows.Select(r => rows.Count == 1
                ? r.Where(kv => !(places.TryGetValue(kv.Key, out var p) && EdbEdits.MaterialValueOf(p, kv.Value) is not null)).ToDictionary(kv => kv.Key, kv => kv.Value)
                : r).Where(r => r.Count > 0).ToList();
            if (left.Count > 0) copy[table] = left;
        }
        return copy.Count > 0 ? copy : null;
    }

    /// <summary>Puts the form values the file holds, where they are not the ones a material starts with, on the materials of
    /// a model read from it, so a form opened again shows what was set (2026-12-23). The colour is left out, as a section's is.</summary>
    public static void TakeMaterialValues(StructuralModel model, ProgramModel records)
    {
        foreach (var m in model.Materials.Where(m => m.IsConcrete))
            foreach (var (table, rows) in EdbEdits.UserTimeDependence(records, m.Name)) (m.Tables ??= new(StringComparer.OrdinalIgnoreCase))[table] = rows;
        foreach (var m in model.Materials)
            foreach (var place in EdbEdits.MaterialPlaces)
            {
                // A SAFE material's own colour, so the form shows it and its OK does not paint the material grey (RC-PN's 4000Psi is
                // Blue and its A992Fy50 Gray8Dark, in SAFE's own form and .f2k; Ahmed 2026-12-30).
                if (place.Kind == EdbEdits.MaterialValueKind.Colour && model.Target == ProgramOptions.Safe && EdbEdits.MaterialValueAt(records, m.Name, m.Type, place) is { } colour && double.IsFinite(colour))
                {
                    var all = m.Tables ??= new(StringComparer.OrdinalIgnoreCase);
                    if (all.GetValueOrDefault(place.Table) is not [var general]) all[place.Table] = [general = []];
                    general[place.Key] = EdbModel.ColourNames.TryGetValue((int)colour, out var word) ? word : E2kText.Number(colour);
                    continue;
                }
                if ((place.Start ?? (place.Key == "Slump" ? model.FromMetres(0.06858) : null)) is not { } start || EdbEdits.MaterialValueAt(records, m.Name, m.Type, place) is not { } held || !double.IsFinite(held) || SameNumber(held, start)) continue;
                if (place.Table.StartsWith("Time", StringComparison.Ordinal) && !m.IsConcrete || place.Table == "Concrete Data" && !m.IsConcrete) continue;
                if (place.Table.StartsWith("Hysteresis", StringComparison.Ordinal) && !place.Table.EndsWith(" - " + m.Get("HYSTYPE"), StringComparison.Ordinal)) continue;
                var tables = m.Tables ??= new(StringComparer.OrdinalIgnoreCase);
                if (tables.GetValueOrDefault(place.Table) is not [var row]) tables[place.Table] = [row = []];
                row[place.Key] = EdbEdits.MaterialTextOf(place, held);
                if (place.Key == "IsUserFr" && EdbEdits.MaterialPlaces.First(p => p.Key == "UserFr") is var fr && EdbEdits.MaterialValueAt(records, m.Name, m.Type, fr) is { } rupture) row["UserFr"] = E2kText.Number(rupture);
            }
    }
}
