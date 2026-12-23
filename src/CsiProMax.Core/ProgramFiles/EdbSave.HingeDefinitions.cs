using System.Buffers.Binary;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// User hinge definitions in the .EDB (batch J, 2026-12-05). The Engine keeps a hinge definition only as the form's rows;
/// a new one of one degree of freedom is written from them (EdbEdits.AddUserHinge) and the written record, read back as
/// rows, must hold every value the Engine's give. ETABS's own table save drops LengthType, SSRelLen and SSAbsLen for these
/// hinges (J01's read-back), so those are not compared.
/// </summary>
public static partial class EdbSave
{
    static readonly string[] HingePoints = ["E-", "D-", "C-", "B-", "A", "B", "C", "D", "E"];
    static string[] HingeHysteresis => EdbEdits.HingeHysteresisTypes;
    static readonly string[] PivotKeys = ["PivotAlpha1", "PivotAlpha2", "PivotBeta1", "PivotBeta2", "PivotEta"];
    static readonly string[] DegradingKeys = ["DegTensf0", "DegTensf1", "DegTensf2", "DegTensx1", "DegTensx2", "DegTensADWF", "DegCompf0", "DegCompf1", "DegCompf2", "DegCompx1", "DegCompx2", "DegCompADWF"];
    // K01's read-back of K-M3-BRB, given no BRB values: ETABS's defaults, the only BRB values seen so far.
    static readonly (string Key, string Value)[] BrbDefaults = [("BRBSym", "Yes"), ("BRBTensHF", "1"), ("BRBTensMPD", "25"), ("BRBTensAPD", "50"), ("BRBTensPro", "0")];
    static readonly string[] BrbBlank = ["BRBCompHF", "BRBCompMPD", "BRBCompAPD", "BRBCompPro"];
    static readonly HashSet<string> HingeKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Name", "GUID", "IsSymmetric", "AddBC", "AddCD", "FDType", "Point", "Force", "Displ", "UseYldForce", "UseYldDispl", "FDPosForSF", "FDPosDispSF",
        "FDNegForSF", "FDNegDispSF", "BeyondE", "LengthType", "SSAbsLen", "SSRelLen", "IOPos", "LSPos", "CPPos", "IONeg", "LSNeg", "CPNeg", "HysType",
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
        if (!(V("AddBC").Length == 0 || No(V("AddBC"))) || !(V("AddCD").Length == 0 || No(V("AddCD")))) { why = "added B-C or C-D points (ETABS moves the half-way points; not mapped yet)"; return null; }
        var moment = dof is 4 or 5 or 6;
        var curveType = V("FDType") switch
        {
            "Moment-Rotation" when moment => 1, "Moment-Curvature" when dof is 5 or 6 => 2, "Force-Displacement" when !moment => 1, _ => 0,
        };
        if (curveType == 0) { why = $"curve type {V("FDType")}"; return null; }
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
            if (degSym && !compression.SequenceEqual(tension)) { why = "a symmetric degrading hinge whose compression values differ from its tension values"; return null; }
            (degrading, degStiff, degLarger) = ([.. tension, .. compression], st, ls);
        }
        else if (!Blank(degAll)) { why = "degrading values on a hinge whose hysteresis is not degrading"; return null; }
        if (BrbDefaults.Any(b => V(b.Key).Length > 0 && !(V(b.Key).Equals(b.Value, StringComparison.OrdinalIgnoreCase) || Num(b.Key) is { } x && E2kText.TryNumber(b.Value, out var y) && x == y))
            || !Blank(BrbBlank)) { why = "BRB hardening values other than ETABS's defaults (K01 showed only those)"; return null; }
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
        if (useF && (V("FDPosForSF").Length + V("FDNegForSF").Length > 0) || useD && (V("FDPosDispSF").Length + V("FDNegDispSF").Length > 0)) { why = "a scale factor beside the yield value it replaces"; return null; }
        double fs = useF ? 1 : Num("FDPosForSF") ?? (dof == 4 ? 1 : double.NaN), ds = useD ? 1 : Num("FDPosDispSF") ?? (dof == 4 ? 1 : double.NaN);
        if (double.IsNaN(fs) || double.IsNaN(ds)) { why = "a scale factor not given"; return null; }
        double nfs = useF ? 1 : Num("FDNegForSF") ?? fs, nds = useD ? 1 : Num("FDNegDispSF") ?? ds;
        var pts = new Dictionary<string, (double F, double D)>();
        foreach (var r in rows)
        {
            var p = r.GetValueOrDefault("Point") ?? "";
            if (p.Length == 0) continue;
            if (!HingePoints.Contains(p) || pts.ContainsKey(p) || !E2kText.TryNumber(r.GetValueOrDefault("Force") ?? "", out var force) || !E2kText.TryNumber(r.GetValueOrDefault("Displ") ?? "", out var displ))
            { why = $"point {p} twice, unnamed or without its force and displacement"; return null; }
            pts[p] = (force, displ);
        }
        var symmetric = Yes(V("IsSymmetric"));
        if (!symmetric && !No(V("IsSymmetric"))) { why = "IsSymmetric not said"; return null; }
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
            var hyst = f[^1].Items![0].Items!;
            var at = new[] { 0, 1, 3, 5, 6, 7, 9, 11, 12 };
            static string N(double x) => E2kText.Number(x);
            var moment = table.Value is 4 or 5 or 6;
            var symmetric = Enumerable.Range(0, 6).All(i => fo[i] == -fo[12 - i] && d[i] == -d[12 - i]) && Enumerable.Range(0, 3).All(i => an[i] == -ap[i]);
            var head = new Dictionary<string, string>
            {
                ["Name"] = name, ["IsSymmetric"] = symmetric ? "Yes" : "No", ["AddBC"] = f[0].Number == 0 ? "No" : "Yes", ["AddCD"] = f[1].Number == 0 ? "No" : "Yes",
                ["FDType"] = n.Field("CurveType")!.Number == 2 ? "Moment-Curvature" : moment ? "Moment-Rotation" : "Force-Displacement",
                ["BeyondE"] = hyst[5].Number == 1 ? "Extrapolated" : "Drops to Zero",
                ["HysType"] = BinaryPrimitives.ReadInt32LittleEndian(hyst[11].Bytes.AsSpan(4)) is var k && k >= 0 && k < HingeHysteresis.Length ? HingeHysteresis[k] : "?",
                ["IOPos"] = N(ap[0]), ["LSPos"] = N(ap[1]), ["CPPos"] = N(ap[2]), ["IONeg"] = N(an[0]), ["LSNeg"] = N(an[1]), ["CPNeg"] = N(an[2]),
            };
            switch (head["HysType"])
            {
                case "Pivot": for (var i = 0; i < 5; i++) head[PivotKeys[i]] = N(hyst[12 + i].Double); break;
                case "Concrete": head["ConcreteFact"] = N(hyst[19].Double); break;
                case "BRB Hardening": foreach (var (key, value) in BrbDefaults) head[key] = value; break;
                case "Degrading":
                    var deg = hyst[20].Items!;
                    for (var i = 0; i < 12; i++) head[DegradingKeys[i]] = N(deg[i].Double);
                    (head["DegSym"], head["DegStiff"], head["DegLargeSml"]) = (hyst[21].Number == 1 ? "Yes" : "No", N(hyst[22].Double), N(hyst[23].Double));
                    break;
            }
            if (table.Value != 4) { head["UseYldForce"] = f[4].Number == 1 ? "Yes" : "No"; head["UseYldDispl"] = f[5].Number == 1 ? "Yes" : "No"; }
            if (f[4].Number == 0) { head["FDPosForSF"] = N(f[6].Double); head["FDNegForSF"] = N(f[8].Double); }
            if (f[5].Number == 0) { head["FDPosDispSF"] = N(f[7].Double); head["FDNegDispSF"] = N(f[9].Double); }
            var back = at.Select((i, j) => new Dictionary<string, string>(head) { ["Point"] = HingePoints[j], ["Force"] = N(fo[i]), ["Displ"] = N(d[i]) }).ToList();
            static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase) || E2kText.TryNumber(a, out var x) && E2kText.TryNumber(b, out var y) && Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(y))
                || a.Equals("Drops to Zero", StringComparison.OrdinalIgnoreCase) && b.Equals("Drops To Zero", StringComparison.OrdinalIgnoreCase);
            string[] dropped = ["GUID", "LengthType", "SSRelLen", "SSAbsLen"];
            foreach (var row in target.DefinitionTables![table.Key].Where(r => r.GetValueOrDefault("Name") == name))
                if (!back.Any(b => row.All(kv => kv.Value.Length == 0 || dropped.Contains(kv.Key, StringComparer.OrdinalIgnoreCase) || b.TryGetValue(kv.Key, out var v) && Same(v, kv.Value))))
                    yield return $"hinge definition {name}: the row {string.Join(", ", row.Where(kv => kv.Value.Length > 0 && kv.Key != "GUID").Select(kv => kv.Key + "=" + kv.Value))} is not in the file";
        }
    }
}
