using System.Buffers.Binary;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// User hinge definitions in the .EDB (batch J, 2026-12-05). The Engine keeps a hinge definition only as the form's rows;
/// a new one of one degree of freedom is written from them (EdbEdits.AddUserHinge) and the written record, read back as
/// rows, must hold every value the Engine's give. ETABS keeps LengthType, SSRelLen and SSAbsLen only for a hinge by curvature
/// or strain (GP9a, 2026-12-23), so for the others those are not compared.
/// </summary>
public static partial class EdbSave
{
    static readonly string[] HingePoints = ["E-", "D-", "CD-", "C-", "BC-", "B-", "A", "B", "BC", "C", "CD", "D", "E"];
    static string[] HingeHysteresis => EdbEdits.HingeHysteresisTypes;
    static readonly string[] PivotKeys = ["PivotAlpha1", "PivotAlpha2", "PivotBeta1", "PivotBeta2", "PivotEta"];
    static readonly string[] DegradingKeys = ["DegTensf0", "DegTensf1", "DegTensf2", "DegTensx1", "DegTensx2", "DegTensADWF", "DegCompf0", "DegCompf1", "DegCompf2", "DegCompx1", "DegCompx2", "DegCompADWF"];
    // Tension then compression, as the record keeps them (K01's read-back of K-M3-BRB: 1, 25, 50 and 0 when none are given).
    static readonly string[] BrbKeys = ["BRBTensHF", "BRBTensMPD", "BRBTensAPD", "BRBTensPro", "BRBCompHF", "BRBCompMPD", "BRBCompAPD", "BRBCompPro"];
    static readonly HashSet<string> HingeKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Name", "GUID", "IsSymmetric", "AddBC", "AddCD", "FDType", "Point", "Force", "Displ", "UseYldForce", "UseYldDispl", "FDPosForSF", "FDPosDispSF",
        "FDNegForSF", "FDNegDispSF", "SSPosForSF", "SSPosDispSF", "SSNegForSF", "SSNegDispSF", "BeyondE", "LengthType", "SSAbsLen", "SSRelLen", "IOPos", "LSPos", "CPPos", "IONeg", "LSNeg", "CPNeg", "HysType",
        "PivotAlpha1", "PivotAlpha2", "PivotBeta1", "PivotBeta2", "PivotEta", "ConcreteFact", "BRBSym", "BRBTensHF", "BRBTensMPD", "BRBTensAPD", "BRBTensPro",
        "BRBCompHF", "BRBCompMPD", "BRBCompAPD", "BRBCompPro", "DegSym", "DegTensf0", "DegTensf1", "DegTensf2", "DegTensx1", "DegTensx2", "DegTensADWF",
        "DegCompf0", "DegCompf1", "DegCompf2", "DegCompx1", "DegCompx2", "DegCompADWF", "DegStiff", "DegLargeSml",
    };

    /// <summary>A hinge the Engine holds as rows of one single-degree-of-freedom table: what AddUserHinge takes, or why not.</summary>
    public static EdbEdits.UserHinge? HingeFromRows(StructuralModel m, string name, out string? why)
    {
        why = null;
        var found = EdbEdits.HingeDofTables.Select(t => (t.Key, Dof: t.Value, Rows: m.DefinitionTables?.GetValueOrDefault(t.Key)?.Where(r => r.GetValueOrDefault("Name") == name).ToList() ?? []))
            .Where(t => t.Rows.Count > 0).ToList();
        if (found.Count != 1) { why = found.Count == 0 ? "no rows of a hinge type the writer knows (P, V2, V3, T, M2, M3)" : "rows in more than one hinge table"; return null; }
        var (_, dof, rows) = found[0];
        foreach (var r in rows)
            if (r.FirstOrDefault(kv => kv.Value.Length > 0 && !HingeKeys.Contains(kv.Key)) is { Key: { } extra }) { why = $"a value the writer does not know yet ({extra})"; return null; }
        var first = rows[0];
        string V(string k) => rows.Select(r => r.GetValueOrDefault(k) ?? "").FirstOrDefault(v => v.Length > 0) ?? "";
        static bool Yes(string v) => v.Equals("Yes", StringComparison.OrdinalIgnoreCase) || v.Equals("True", StringComparison.OrdinalIgnoreCase);
        static bool No(string v) => v.Equals("No", StringComparison.OrdinalIgnoreCase) || v.Equals("False", StringComparison.OrdinalIgnoreCase);
        double? Num(string k) => E2kText.TryNumber(V(k), out var x) ? x : null;
        if (new[] { "AddBC", "AddCD" }.FirstOrDefault(k => V(k).Length > 0 && !Yes(V(k)) && !No(V(k))) is { } unsaid) { why = $"{unsaid} {V(unsaid)}"; return null; }
        var (addBC, addCD) = (Yes(V("AddBC")), Yes(V("AddCD")));
        var moment = dof is 4 or 5 or 6;
        var curveType = V("FDType") switch
        {
            "Moment-Rotation" when moment => 1, "Moment-Curvature" when moment => 2, "Force-Displacement" when !moment => 1, "Stress-Strain" when !moment => 2, _ => 0,
        };
        if (curveType == 0) { why = $"curve type {V("FDType")}"; return null; }
        // The length stands only on a hinge by curvature or strain; without one ETABS's own is a tenth of the frame.
        double length = 0.1;
        var absolute = false;
        if (curveType == 2)
        {
            absolute = V("LengthType").Equals("Absolute", StringComparison.OrdinalIgnoreCase);
            if (!absolute && V("LengthType") is { Length: > 0 } lt && !lt.Equals("Relative", StringComparison.OrdinalIgnoreCase)) { why = $"hinge length type {lt}"; return null; }
            var key = absolute ? "SSAbsLen" : "SSRelLen";
            if (V(key).Length > 0 || absolute)
            {
                if (Num(key) is not { } l || l <= 0) { why = $"the hinge length {key} {V(key)}, which must be a number above 0"; return null; }
                length = l;
            }
        }
        var hyst = Array.FindIndex(HingeHysteresis, h => h.Equals(V("HysType"), StringComparison.OrdinalIgnoreCase));
        if (hyst < 0) { why = $"hysteresis {V("HysType")}"; return null; }
        // The values of the hysteresis chosen (K01); another type's values may stand only at the seed's.
        var seed = new EdbEdits.UserHinge(0, 0, false, false, 0, 0, 0, 0, [], [], [], [], 0, false);
        double[] pivot = seed.Pivot, degrading = seed.Degrading;
        double concrete = seed.ConcreteFactor, degStiff = 0, degLarger = 0;
        var degSym = true;
        double[]? Nums(IEnumerable<string> keys) { var v = keys.Select(Num).ToArray(); return v.All(x => x is not null) ? v.Select(x => x!.Value).ToArray() : null; }
        bool Blank(IEnumerable<string> keys) => keys.All(k => V(k).Length == 0);
        if (HingeHysteresis[hyst] == "Pivot")
        {
            if (Nums(PivotKeys) is not { } p) { why = "pivot alphas, betas and eta not all given"; return null; }
            pivot = p;
        }
        else if (Nums(PivotKeys) is { } given ? !given.SequenceEqual(seed.Pivot) : !Blank(PivotKeys)) { why = "pivot values on a hinge whose hysteresis is not pivot"; return null; }
        if (HingeHysteresis[hyst] == "Concrete")
        {
            if (Num("ConcreteFact") is not { } c) { why = "the concrete hysteresis factor not given"; return null; }
            concrete = c;
        }
        else if (V("ConcreteFact").Length > 0 && Num("ConcreteFact") != 0) { why = "a concrete factor on a hinge whose hysteresis is not concrete"; return null; }
        string[] degAll = [.. DegradingKeys, "DegSym", "DegStiff", "DegLargeSml"];
        if (HingeHysteresis[hyst] == "Degrading")
        {
            degSym = Yes(V("DegSym"));
            if (!degSym && !No(V("DegSym"))) { why = "DegSym not said"; return null; }
            var tension = Nums(DegradingKeys.Take(6));
            var compression = degSym && Blank(DegradingKeys.Skip(6)) ? tension : Nums(DegradingKeys.Skip(6));
            if (tension is null || compression is null || Num("DegStiff") is not { } st || Num("DegLargeSml") is not { } ls) { why = "degrading values not all given"; return null; }
            // A symmetric one keeps compression equal to tension (the seed's defaults); K01 showed only a symmetric one at them.
            if (degSym && !compression.SequenceEqual(tension)) { why = "a symmetric degrading hinge whose compression values differ from its tension values (set DegSym to No to give them)"; return null; }
            // ETABS 23.2's own words for a factor of 1.02 (GP9a): "Value must satisfy: 0 < value <= 1; record skipped".
            if (Enumerable.Range(0, 3).Any(i => !(tension[i] > 0 && tension[i] <= 1) || !(compression[i] > 0 && compression[i] <= 1))) { why = "a degrading energy factor f0, f1 or f2 that is not above 0 and up to 1, which ETABS does not take"; return null; }
            (degrading, degStiff, degLarger) = ([.. tension, .. compression], st, ls);
        }
        else if (!Blank(degAll)) { why = "degrading values on a hinge whose hysteresis is not degrading"; return null; }
        var brb = seed.Brb;
        var brbSym = !No(V("BRBSym"));
        if (HingeHysteresis[hyst] == "BRB Hardening")
        {
            var tension = BrbKeys.Take(4).Select((k, i) => V(k).Length == 0 ? seed.Brb[i] : Num(k)).ToArray();
            var compression = BrbKeys.Skip(4).Select((k, i) => V(k).Length == 0 ? brbSym ? tension[i] : seed.Brb[i] : Num(k)).ToArray();
            if (tension.Any(x => x is null) || compression.Any(x => x is null)) { why = "a BRB hardening value that is not a number"; return null; }
            if (brbSym && !compression.SequenceEqual(tension)) { why = "a symmetric BRB hardening hinge whose compression values differ from its tension values (set BRBSym to No to give them)"; return null; }
            brb = [.. tension.Select(x => x!.Value), .. compression.Select(x => x!.Value)];
        }
        else if (V("BRBSym").Length > 0 && !brbSym || BrbKeys.Where((k, i) => V(k).Length > 0 && Num(k) != seed.Brb[i]).Any()) { why = "BRB hardening values on a hinge whose hysteresis is not BRB hardening"; return null; }
        var beyond = V("BeyondE");
        if (!(beyond.Length == 0 || beyond.Equals("Drops to Zero", StringComparison.OrdinalIgnoreCase) || beyond.Equals("Extrapolated", StringComparison.OrdinalIgnoreCase))) { why = $"beyond E {beyond}"; return null; }
        bool useF, useD;
        if (dof == 4)
        {
            if (V("UseYldForce").Length + V("UseYldDispl").Length > 0) { why = "yield values on a torsion hinge (its table has none)"; return null; }
            (useF, useD) = (false, false);
        }
        else
        {
            if (!(Yes(V("UseYldForce")) || No(V("UseYldForce"))) || !(Yes(V("UseYldDispl")) || No(V("UseYldDispl")))) { why = "UseYldForce and UseYldDispl not said"; return null; }
            (useF, useD) = (Yes(V("UseYldForce")), Yes(V("UseYldDispl")));
        }
        var symmetric = Yes(V("IsSymmetric"));
        if (!symmetric && !No(V("IsSymmetric"))) { why = "IsSymmetric not said"; return null; }
        // A curvature, a strain and a stress have factors of their own; the form's other ones stand beside them unused.
        string[] forceSf = curveType == 2 && !moment ? ["SSPosForSF", "SSNegForSF"] : ["FDPosForSF", "FDNegForSF"], displSf = curveType == 2 ? ["SSPosDispSF", "SSNegDispSF"] : ["FDPosDispSF", "FDNegDispSF"];
        if (useF && !Blank(forceSf) || useD && !Blank(displSf)) { why = "a scale factor beside the yield value it replaces"; return null; }
        // By curvature or strain ETABS takes 1 where none is given (GP9a's P CURV).
        var none = dof == 4 || curveType == 2 ? 1 : double.NaN;
        double fs = useF ? 1 : Num(forceSf[0]) ?? none, ds = useD ? 1 : Num(displSf[0]) ?? none;
        if (double.IsNaN(fs) || double.IsNaN(ds)) { why = "a scale factor not given"; return null; }
        double nfs = useF ? 1 : Num(forceSf[1]) ?? fs, nds = useD ? 1 : Num(displSf[1]) ?? ds;
        // ETABS gives the negative side of a symmetric hinge the positive factor (GP9a: 1.031 and 1.047 given, 1.031 kept twice).
        if (symmetric && (nfs != fs || nds != ds)) { why = "a symmetric hinge whose negative scale factor differs from its positive one"; return null; }
        var pts = new Dictionary<string, (double F, double D)>();
        foreach (var r in rows)
        {
            var p = r.GetValueOrDefault("Point") ?? "";
            if (p.Length == 0) continue;
            if (!HingePoints.Contains(p) || pts.ContainsKey(p) || !E2kText.TryNumber(r.GetValueOrDefault("Force") ?? "", out var force) || !E2kText.TryNumber(r.GetValueOrDefault("Displ") ?? "", out var displ))
            { why = $"point {p} twice, unnamed or without its force and displacement"; return null; }
            pts[p] = (force, displ);
        }
        string[] side = ["B", "C", "D", "E"];
        if (side.Any(p => !pts.ContainsKey(p)) || pts.GetValueOrDefault("A", (0, 0)) != (0, 0)) { why = "points B to E, with A at 0"; return null; }
        var pos = side.Select(p => pts[p]).ToList();
        List<(double F, double D)> neg;
        if (symmetric)
        {
            // ETABS mirrors the positive side (B- at -0, J01's J-M3-BASE); a negative side given must be that mirror.
            neg = Enumerable.Reverse(pos).Select(p => (-p.F, -p.D)).ToList();
            foreach (var (p, i) in new[] { ("E-", 0), ("D-", 1), ("C-", 2), ("B-", 3) })
                if (pts.TryGetValue(p, out var g) && (g.F != neg[i].F || g.D != neg[i].D)) { why = $"a symmetric hinge whose {p} is not the mirror of the positive side"; return null; }
        }
        else
        {
            if (new[] { "E-", "D-", "C-", "B-" }.Any(p => !pts.ContainsKey(p))) { why = "points E- to B- of a hinge that is not symmetric"; return null; }
            neg = new[] { "E-", "D-", "C-", "B-" }.Select(p => pts[p]).ToList();
        }
        // A point between B and C, or C and D: the one given, else half way, where the record keeps one anyway.
        ((double, double), (double, double))? between = null, after = null;
        foreach (var (p, on, isBC) in new[] { ("BC", addBC, true), ("CD", addCD, false) })
        {
            if (!pts.ContainsKey(p) && !pts.ContainsKey(p + "-")) continue;
            if (!on) { why = $"a point {p} on a hinge whose Add{p} is not Yes"; return null; }
            if (!pts.TryGetValue(p, out var plus) || !pts.TryGetValue(p + "-", out var minus) && !symmetric) { why = $"point {p} on one side only"; return null; }
            if (!pts.ContainsKey(p + "-")) minus = (-plus.F, -plus.D);
            if (symmetric && minus != (-plus.F, -plus.D)) { why = $"a symmetric hinge whose {p}- is not the mirror of the positive side"; return null; }
            if (isBC) between = (plus, minus); else after = (plus, minus);
        }
        var ap = new[] { Num("IOPos"), Num("LSPos"), Num("CPPos") };
        if (ap.Any(x => x is null)) { why = "acceptance IO, LS, CP"; return null; }
        var an = new[] { Num("IONeg"), Num("LSNeg"), Num("CPNeg") };
        var accPos = ap.Select(x => x!.Value).ToArray();
        var accNeg = symmetric || an.All(x => x is null) ? accPos.Select(x => -x).ToArray() : an.Any(x => x is null) ? null : an.Select(x => x!.Value).ToArray();
        if (accNeg is null) { why = "part of the negative acceptance"; return null; }
        if (symmetric && an.Where(x => x is not null).Select((x, i) => (x, i)).Any(t => t.x != accNeg[t.i])) { why = "a symmetric hinge whose negative acceptance is not the mirror"; return null; }
        return new EdbEdits.UserHinge(dof, curveType, useF, useD, fs, ds, nfs, nds, pos, neg, accPos, accNeg, hyst, beyond.Equals("Extrapolated", StringComparison.OrdinalIgnoreCase))
        {
            Pivot = pivot, ConcreteFactor = concrete, Degrading = degrading, DegradingSymmetric = degSym, DegradingStiffness = degStiff, DegradingLargerSmaller = degLarger,
            AddBC = addBC, AddCD = addCD, BC = between, CD = after, Length = length, LengthAbsolute = absolute, Brb = brb, BrbSymmetric = brbSym,
        };
    }

    /// <summary>Why the writer does not know a hinge's rows, or null when it does.</summary>
    static string? HingeWhy(StructuralModel m, string table, string name)
    {
        string? why;
        if (EdbEdits.HingeDofTables.ContainsKey(table)) return HingeFromRows(m, name, out why) is null ? why ?? "its rows" : null;
        if (EdbEdits.ParametricHingeTables.ContainsKey(table)) return ParametricHingeFromRows(m, name, out why) is null ? why ?? "its rows" : null;
        if (EdbEdits.InteractingHingeTables.ContainsKey(table)) return InteractingHingeFromRows(m, name, out why) is null ? why ?? "its rows" : null;
        if (EdbEdits.ForceControlledTables.ContainsKey(table)) return ForceControlledFromRows(m, name, out why) is null ? why ?? "its rows" : null;
        return FiberHingeTables.ContainsKey(table) && FiberHingeFromRows(m, name, out why) is null ? why ?? "its rows" : null;
    }

    static string HingeRows(StructuralModel m, IEnumerable<string> tables, string name) => string.Join("\n", tables.SelectMany(t => (m.DefinitionTables?.GetValueOrDefault(t) ?? []).Where(r => r.GetValueOrDefault("Name") == name)
        .Select(r => t + ": " + string.Join("|", r.Where(kv => kv.Value.Length > 0 && !kv.Key.Equals("GUID", StringComparison.OrdinalIgnoreCase)).OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value)))));

    /// <summary>True when the file has the hinge and the Engine's rows of it say something else.</summary>
    static bool HingeChanged(StructuralModel before, StructuralModel target, IEnumerable<string> tables, string name) =>
        HingeRows(before, tables, name) != HingeRows(target, tables, name);

    /// <summary>The step of a hinge from its rows: added, or, one the file has, made anew and put in its place, so the frames that
    /// have it keep it (Ahmed 2026-12-23, every change to what the model has).</summary>
    static void HingeStep(StructuralModel was, IEnumerable<string> tables, string name, string what, Action<string, Action<EdbEdits>> Do, Action<EdbEdits, string> add)
    {
        if (!tables.Any(t => was.DefinitionTables?.GetValueOrDefault(t)?.Exists(r => r.GetValueOrDefault("Name") == name) == true)) Do($"add {what} {name}", e => add(e, name));
        else Do($"change {what} {name}", e => { add(e, EdbEdits.Passing(name)); e.PutHingeInPlaceOf(name); });
    }

    /// <summary>The hinge definitions a save writes from their rows: names only the Engine's model has rows of, that parse.</summary>
    static HashSet<string> RowHinges(StructuralModel before, StructuralModel target)
    {
        IEnumerable<string> Names(StructuralModel m) => EdbEdits.HingeDofTables.Keys.SelectMany(t => m.DefinitionTables?.GetValueOrDefault(t) ?? []).Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0);
        var had = Names(before).ToHashSet(StringComparer.Ordinal);
        return Names(target).Where(n => !had.Contains(n) || HingeChanged(before, target, EdbEdits.HingeDofTables.Keys, n)).Distinct().Where(n => HingeFromRows(target, n, out _) is not null).ToHashSet(StringComparer.Ordinal);
    }

    static void HingeDefinitionPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        foreach (var name in RowHinges(was, now).Order(StringComparer.Ordinal))
        {
            var h = HingeFromRows(now, name, out _)!;
            HingeStep(was, EdbEdits.HingeDofTables.Keys, name, "hinge definition", Do, (e, name) => e.AddUserHinge(name, h));
        }
    }

    /// <summary>
    /// The hinge definitions the file already holds, put into the file's model as the Engine's rows say them. The file's
    /// text has no hinge definitions, so without this a hinge an earlier save wrote looked new again at the next save and
    /// was added a second time ("a second hinge property named CPM-FH-M3", every-button test on Ahmed's run copy, Ahmed
    /// 2026-12-06). A hinge whose record in the file reads back as every row the Engine has is no change; one that reads
    /// back otherwise (changed in the Engine, or under another hinge type) gets a stand-in row, so the change is named
    /// as a change to that table's rows and not written.
    /// </summary>
    static void HingesInFile(ProgramFile source, StructuralModel before, StructuralModel target)
    {
        if (target.DefinitionTables is not { Count: > 0 } tables) return;
        (IEnumerable<string> Tables, Func<ICollection<string>, Lazy<ProgramModel>, IEnumerable<string>> Differ)[] families =
        [
            (EdbEdits.HingeDofTables.Keys, (n, f) => HingeRowDifferences(target, n, f)),
            (EdbEdits.ParametricHingeTables.Keys, (n, f) => ParametricRowDifferences(target, n, f)),
            (EdbEdits.ForceControlledTables.Keys, (n, f) => ForceControlledRowDifferences(target, n, f)),
            (EdbEdits.InteractingHingeTables.Keys, (n, f) => InteractingRowDifferences(target, n, f)),
            (FiberHingeTables.Keys, (n, f) => FiberHingeRowDifferences(target, n, f)),
        ];
        bool Any(string t) => tables.GetValueOrDefault(t)?.Exists(r => (r.GetValueOrDefault("Name") ?? "").Length > 0) == true;
        if (!families.Any(f => f.Tables.Any(Any))) return;
        var opened = new Lazy<ProgramModel>(() => ProgramModel.ReadOnly(source));
        HashSet<string> inFile;
        try { inFile = (opened.Value.Section(6).Items?.ElementAtOrDefault(11)?.Items ?? []).Select(h => h.Field("Name")?.Text ?? "").Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal); }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException) { return; }
        if (inFile.Count == 0) return;
        foreach (var (familyTables, differ) in families)
            foreach (var table in familyTables.Where(Any))
            {
                var had = before.DefinitionTables?.GetValueOrDefault(table)?.Select(r => r.GetValueOrDefault("Name") ?? "").ToHashSet(StringComparer.Ordinal) ?? [];
                foreach (var name in tables[table].Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => n.Length > 0 && inFile.Contains(n) && !had.Contains(n)).Distinct().ToList())
                {
                    // What the writer cannot say of a row is a difference too: it was taken as the file's own, and the change lost in silence
                    // (the single-change list, 2026-12-23: an interaction surface's scale factor and number of curves).
                    var same = HingeWhy(target, table, name) is null && !differ([name], opened).Any();
                    before.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
                    if (!before.DefinitionTables.TryGetValue(table, out var rows)) before.DefinitionTables[table] = rows = [];
                    if (same) rows.AddRange(tables[table].Where(r => r.GetValueOrDefault("Name") == name).Select(r => new Dictionary<string, string>(r)));
                    else rows.Add(new Dictionary<string, string> { ["Name"] = name });
                }
            }
    }

    /// <summary>The written hinge read back as the form's rows (the record's own values), against the Engine's rows.</summary>
    static IEnumerable<string> HingeRowDifferences(StructuralModel target, ICollection<string> hinges, Lazy<ProgramModel> opened)
    {
        if (hinges.Count == 0) yield break;
        var file = opened.Value;
        var list = file.Section(6).Items?.ElementAtOrDefault(11)?.Items ?? [];
        foreach (var name in hinges.Order(StringComparer.Ordinal))
        {
            var rec = list.FirstOrDefault(h => h.Field("Name")?.Text == name);
            var table = EdbEdits.HingeDofTables.First(t => target.DefinitionTables?.GetValueOrDefault(t.Key)?.Exists(r => r.GetValueOrDefault("Name") == name) == true);
            if (rec is null || rec.Items![2].Number != table.Value) { yield return $"hinge definition {name} is not in the file as {table.Key[20..]}"; continue; }
            var n = rec.Field("Nonlinear")!; var f = n.Items!;
            var curve = n.Field("Curves")!.Items![0];
            var d = curve.Field("Displacement")!.Items!.Select(x => x.Double).ToList(); var fo = curve.Field("Force")!.Items!.Select(x => x.Double).ToList();
            var ap = curve.Field("PositiveAcceptance")!.Items!.Select(x => x.Double).ToList(); var an = curve.Field("NegativeAcceptance")!.Items!.Select(x => x.Double).ToList();
            var hyst = n.Field("Hysteresis")!.Items!;
            var at = Enumerable.Range(0, 13).ToArray();
            static string N(double x) => E2kText.Number(x);
            var moment = table.Value is 4 or 5 or 6;
            var curved = n.Field("CurveType")!.Number == 2;
            var symmetric = Enumerable.Range(0, 6).All(i => fo[i] == -fo[12 - i] && d[i] == -d[12 - i]) && Enumerable.Range(0, 3).All(i => an[i] == -ap[i]);
            var head = new Dictionary<string, string>
            {
                ["Name"] = name, ["AddBC"] = f[0].Number == 0 ? "No" : "Yes", ["AddCD"] = f[1].Number == 0 ? "No" : "Yes",
                ["FDType"] = curved ? moment ? "Moment-Curvature" : "Stress-Strain" : moment ? "Moment-Rotation" : "Force-Displacement",
                ["BeyondE"] = hyst[5].Number == 1 ? "Extrapolated" : "Drops to Zero",
                ["HysType"] = BinaryPrimitives.ReadInt32LittleEndian(hyst[11].Bytes.AsSpan(4)) is var k && k >= 0 && k < HingeHysteresis.Length ? HingeHysteresis[k] : "?",
                ["IOPos"] = N(ap[0]), ["LSPos"] = N(ap[1]), ["CPPos"] = N(ap[2]), ["IONeg"] = N(an[0]), ["LSNeg"] = N(an[1]), ["CPNeg"] = N(an[2]),
            };
            // ETABS keeps no mark of its own for a symmetric hinge (GP9a), so one whose two sides mirror answers to both.
            if (!symmetric) head["IsSymmetric"] = "No";
            else head["IsSymmetric"] = target.DefinitionTables![table.Key].Where(r => r.GetValueOrDefault("Name") == name).Select(r => r.GetValueOrDefault("IsSymmetric")).FirstOrDefault(v => v is { Length: > 0 }) ?? "Yes";
            if (curved) (head["LengthType"], head[f[11].Number == 0 ? "SSAbsLen" : "SSRelLen"]) = (f[11].Number == 0 ? "Absolute" : "Relative", N(f[10].Double));
            switch (head["HysType"])
            {
                case "Pivot": for (var i = 0; i < 5; i++) head[PivotKeys[i]] = N(hyst[12 + i].Double); break;
                case "Concrete": head["ConcreteFact"] = N(hyst[19].Double); break;
                case "BRB Hardening":
                    for (var i = 0; i < 8; i++) head[BrbKeys[i]] = N(hyst[17].Items![i].Double);
                    head["BRBSym"] = hyst[18].Number == 1 ? "Yes" : "No";
                    break;
                case "Degrading":
                    var deg = hyst[20].Items!;
                    for (var i = 0; i < 12; i++) head[DegradingKeys[i]] = N(deg[i].Double);
                    (head["DegSym"], head["DegStiff"], head["DegLargeSml"]) = (hyst[21].Number == 1 ? "Yes" : "No", N(hyst[22].Double), N(hyst[23].Double));
                    break;
            }
            if (table.Value != 4) { head["UseYldForce"] = f[4].Number == 1 ? "Yes" : "No"; head["UseYldDispl"] = f[5].Number == 1 ? "Yes" : "No"; }
            var (forceSf, displSf) = (curved && !moment ? "SS" : "FD", curved ? "SS" : "FD");
            if (f[4].Number == 0) { head[forceSf + "PosForSF"] = N(f[6].Double); head[forceSf + "NegForSF"] = N(f[8].Double); }
            if (f[5].Number == 0) { head[displSf + "PosDispSF"] = N(f[7].Double); head[displSf + "NegDispSF"] = N(f[9].Double); }
            var back = at.Select((i, j) => new Dictionary<string, string>(head) { ["Point"] = HingePoints[j], ["Force"] = N(fo[i]), ["Displ"] = N(d[i]) }).ToList();
            static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase) || E2kText.TryNumber(a, out var x) && E2kText.TryNumber(b, out var y) && Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(y))
                || a.Equals("Drops to Zero", StringComparison.OrdinalIgnoreCase) && b.Equals("Drops To Zero", StringComparison.OrdinalIgnoreCase);
            // What does not apply to the hinge's type is not kept: the length of one by rotation or displacement, the other type's factors.
            string[] dropped = curved ? moment ? ["GUID", "FDPosDispSF", "FDNegDispSF"] : ["GUID", "FDPosForSF", "FDNegForSF", "FDPosDispSF", "FDNegDispSF"] : ["GUID", "LengthType", "SSRelLen", "SSAbsLen", "SSPosForSF", "SSPosDispSF", "SSNegForSF", "SSNegDispSF"];
            foreach (var row in target.DefinitionTables![table.Key].Where(r => r.GetValueOrDefault("Name") == name))
                if (!back.Any(b => row.All(kv => kv.Value.Length == 0 || dropped.Contains(kv.Key, StringComparer.OrdinalIgnoreCase) || b.TryGetValue(kv.Key, out var v) && Same(v, kv.Value))))
                    yield return $"hinge definition {name}: the row {string.Join(", ", row.Where(kv => kv.Value.Length > 0 && kv.Key != "GUID").Select(kv => kv.Key + "=" + kv.Value))} is not in the file";
        }
    }
}
