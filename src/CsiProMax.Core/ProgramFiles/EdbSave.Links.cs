using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Nonlinear links in the .EDB (batch I, 2026-12-05). The Engine keeps a link's nonlinear values only in the form's rows
/// (EtabsLinkTables) and its text lines say the type, directions and effective stiffness; ETABS keeps them all in the
/// link record. So a new gap, hook, plastic (Wen), rubber or friction isolator or multilinear elastic link is written from
/// its rows (EdbEdits.AddNonlinearLink), and the written record, read back as rows, must hold every value the Engine's give.
/// </summary>
public static partial class EdbSave
{
    static readonly string[] LinkDirections = ["U1", "U2", "U3", "R1", "R2", "R3"];

    /// <summary>The hysteresis types of a multilinear plastic link, by the number the file keeps (Kinematic and Takeda: GP4, 2026-12-23; the
    /// others and their values: NPE10, 2026-12-31), each with the columns its values stand in, in the order AddNonlinearLink takes them.</summary>
    static readonly (string Word, string[] Keys)[] Hysteresis =
    [
        ("Isotropic", []), ("Kinematic", []), ("Takeda", []), ("Pivot", ["PivotAlpha1", "PivotAlpha2", "PivotBeta1", "PivotBeta2", "PivotEta"]), ("Concrete", ["ConcreteFact"]),
        ("BRB Hardening", ["BRBSym", "BRBTensHF", "BRBTensMPD", "BRBTensAPD", "BRBTensPro", "BRBCompHF", "BRBCompMPD", "BRBCompAPD", "BRBCompPro"]),
        ("Degrading", ["DegSym", "DegTensf0", "DegTensf1", "DegTensf2", "DegTensx1", "DegTensx2", "DegTensADWF", "DegCompf0", "DegCompf1", "DegCompf2", "DegCompx1", "DegCompx2", "DegCompADWF", "DegStiff", "DegLargeSml"]),
    ];

    /// <summary>The values of a direction's hysteresis type from its row: 1 for symmetric and 0 for not, compression as tension when it is
    /// symmetric; null when one is missing.</summary>
    static List<double>? HysteresisValues(Dictionary<string, string> r, int code)
    {
        string At(string k) => r.GetValueOrDefault(k) ?? "";
        var values = new List<double>();
        var same = true;
        foreach (var k in Hysteresis[code].Keys)
            if (k.EndsWith("Sym", StringComparison.Ordinal)) values.Add((same = !At(k).Equals("No", StringComparison.OrdinalIgnoreCase)) ? 1 : 0);
            else if (E2kText.TryNumber(At(same ? k.Replace("Comp", "Tens") : k), out var v)) values.Add(v);
            else if (k is "DegStiff" or "DegLargeSml") values.Add(0);
            else return null;
        return values;
    }

    /// <summary>The values each type's direction rows carry, in the order AddNonlinearLink takes them.</summary>
    static readonly Dictionary<int, string[]> LinkValueKeys = new()
    {
        [2] = ["TransC", "TransCExp"], [3] = ["TransOpen"], [4] = ["TransOpen"], [5] = ["TransYield", "TransRatio", "TransExp"], [6] = ["TransYield", "TransRatio"],
        [7] = ["Slow", "Fast", "Rate", "Radius"], [8] = [], [9] = ["HysType", .. Hysteresis.SelectMany(h => h.Keys)],
    };

    static readonly string[] DamperLengthKeys = ["FLDamper", "FLDLength", "FDLModulus", "FDLArea"];

    /// <summary>A link the Engine holds as rows of one nonlinear type's table: what AddNonlinearLink takes, or why not.</summary>
    public static (int Type, EdbEdits.LinkCommon Common, List<EdbEdits.LinkDirection> Dirs)? LinkFromRows(StructuralModel m, string name, out string? why) =>
        LinkFromRows(t => m.DefinitionTables?.GetValueOrDefault(t)?.Where(r => r.GetValueOrDefault("Name") == name).ToList() ?? [], out why);

    static readonly (string Sap, string Trans, string Rot)[] DamperFields =
        [("TransK", "TransK", ""), ("RotK", "", "RotK"), ("TransC", "TransC", ""), ("RotC", "", "RotC"), ("CExp", "TransCExp", "RotCExp"),
         ("FLDamper", "FLDamper", ""), ("FLDLength", "FLDLength", ""), ("FLDModulus", "FDLModulus", ""), ("FLDArea", "FDLArea", "")];

    /// <summary>
    /// SAP2000's link types and the ETABS form that is the same link (SAP2000 26.3's Link/Support Property Data tables,
    /// DefineTables.SapLinkTypeTables; ETABS 23.2's, EtabsLinkTables), with each SAP2000 field's ETABS field for a
    /// translation and for a rotation. A SAP2000 link kept while the model was made for SAP2000 (set_model_program) goes
    /// into the .EDB as ETABS's own link of that type, field for field; a type ETABS has no form for, or the writer does
    /// not write yet, is named.
    /// </summary>
    static readonly Dictionary<string, (string Etabs, (string Sap, string Trans, string Rot)[] Fields)> SapLinkKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MultiLinear Elastic"] = ("Multilinear - Elastic", [("Point", "TransPoint", "RotPoint"), ("Force", "Force", ""), ("Displ", "Displ", ""), ("Moment", "", "Moment"), ("Rotation", "", "Rotation")]),
        ["Damper"] = ("Damper - Exponential", DamperFields),
        ["Damper - Exponential"] = ("Damper - Exponential", DamperFields),
        ["Gap"] = ("Gap", [("TransK", "TransK", ""), ("RotK", "", "RotK"), ("TransOpen", "TransOpen", ""), ("RotOpen", "", "RotOpen")]),
        ["Hook"] = ("Hook", [("TransK", "TransK", ""), ("RotK", "", "RotK"), ("TransOpen", "TransOpen", ""), ("RotOpen", "", "RotOpen")]),
        ["Plastic (Wen)"] = ("Plastic Wen", [("TransK", "TransK", ""), ("RotK", "", "RotK"), ("TransYield", "TransYield", ""), ("RotYield", "", "RotYield"), ("Ratio", "TransRatio", "RotRatio"), ("YieldExp", "TransExp", "RotExp")]),
        ["Rubber Isolator"] = ("Isolator - Rubber", [("TransK", "TransK", ""), ("TransYield", "TransYield", ""), ("Ratio", "TransRatio", "")]),
        ["Friction Isolator"] = ("Isolator - Friction", [("TransK", "TransK", ""), ("TransC", "TransC", ""), ("Slow", "Slow", ""), ("Fast", "Fast", ""), ("Rate", "Rate", ""), ("Radius", "Radius", "")]),
    };

    static readonly string[] SapLinkCommon = ["Mass", "Weight", "RotInert1", "RotInert2", "RotInert3", "DefLength", "DefArea", "PDM2I", "PDM2J", "PDM3I", "PDM3J", "StiffLOpt", "StiffDOpt", "StiffDFact", "Notes"];

    /// <summary>A SAP2000 link the model holds as SAP2000's form rows (01 - General and its type's table), as the rows of
    /// ETABS's form of the same type: (ETABS table, rows), or why not. Null when the model holds no SAP2000 rows for it.</summary>
    public static (string Table, List<Dictionary<string, string>> Rows)? SapLinkRows(StructuralModel m, string name, out string? why)
    {
        why = null;
        var tables = m.DefinitionTables;
        var general = tables?.GetValueOrDefault(DefineTables.SapLinkGeneral)?.Find(r => r.GetValueOrDefault("Link") == name);
        if (general is null) return null;
        var type = general.GetValueOrDefault("LinkType") ?? "";
        var own = DefineTables.SapLinkTypeTables.GetValueOrDefault(type);
        var dirs = own is null ? [] : tables?.GetValueOrDefault(own)?.Where(r => r.GetValueOrDefault("Link") == name).ToList() ?? [];
        string V(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k) ?? "";
        bool Zero(Dictionary<string, string> r, string k) => V(r, k).Length == 0 || E2kText.TryNumber(V(r, k), out var x) && x == 0;
        var rows = new List<Dictionary<string, string>>();
        if (type.Equals("Linear", StringComparison.OrdinalIgnoreCase))
        {
            // SAP2000's Linear rows, one a direction (its own stiffness and damping, fixed or not, the shear distance) are
            // ETABS's one Linear row: each direction's status and the diagonal of the stiffness and damping matrices.
            var r = new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = name };
            foreach (var k in SapLinkCommon) r[k] = V(general, k);
            foreach (var d in dirs)
            {
                var dof = V(d, "DOF").ToUpperInvariant();
                var k = Array.IndexOf(LinkDirections, dof);
                if (k < 0) { why = $"SAP2000's linear link direction {dof}"; return ("", []); }
                if (!Zero(d, "TransRotKE") || !Zero(d, "TransRotCE")) { why = "SAP2000's coupled translation-rotation stiffness or damping on a linear link"; return ("", []); }
                var fixd = V(d, "Fixed").Equals("Yes", StringComparison.OrdinalIgnoreCase);
                r[dof + "Status"] = fixd ? "Fixed" : "Active";
                if (fixd) continue;
                var rot = dof[0] == 'R';
                r["StiffU" + (k + 1)] = V(d, rot ? "RotKE" : "TransKE");
                r["DampU" + (k + 1)] = V(d, rot ? "RotCE" : "TransCE");
                if (dof is "U2" or "U3" && !Zero(d, "DJ")) r["DJ" + dof[1]] = V(d, "DJ");
            }
            rows.Add(r);
            return (LinearTable, rows);
        }
        if (!SapLinkKinds.TryGetValue(type, out var kind))
        {
            why = EtabsLinkTables.Tables.Keys.Any(t => t.EndsWith(" - " + type, StringComparison.OrdinalIgnoreCase)) || own is not null && type.Length > 0
                ? $"SAP2000's {type} link (ETABS's own form of it is not written by the Engine yet)" : $"SAP2000's {type} link";
            return ("", []);
        }
        foreach (var d in dirs)
        {
            var dof = V(d, "DOF").ToUpperInvariant();
            var rot = dof.StartsWith('R');
            var nonlinear = V(d, "NonLinear").Equals("Yes", StringComparison.OrdinalIgnoreCase);
            var r = new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = name, ["Direction"] = dof, ["Fixed"] = V(d, "Fixed"), ["DJ"] = V(d, "DJ") };
            if (rot) { r["RotKE"] = V(d, "RotKE"); r["RotCE"] = V(d, "RotCE"); } else { r["TransKE"] = V(d, "TransKE"); r["TransCE"] = V(d, "TransCE"); }
            // A direction that is not nonlinear holds its effective values only (SAP2000's form greys the rest).
            if (nonlinear || kind.Etabs == "Multilinear - Elastic")
                foreach (var (sap, trans, rotField) in kind.Fields)
                    if ((rot ? rotField : trans) is { Length: > 0 } to && V(d, sap).Length > 0) r[to] = V(d, sap);
            if (rows.Count == 0) foreach (var k in SapLinkCommon) r[k] = V(general, k);
            rows.Add(r);
        }
        return (EtabsLinkTables.Prefix + kind.Etabs, rows);
    }

    /// <summary>A link given as SAP2000's form: (linear, what AddLinearLinkFromRows takes) or (nonlinear, what
    /// AddNonlinearLink takes), or why not.</summary>
    public static (EdbEdits.LinearLink? Linear, (int Type, EdbEdits.LinkCommon Common, List<EdbEdits.LinkDirection> Dirs)? Nonlinear)? SapLinkFromRows(StructuralModel m, string name, out string? why)
    {
        if (SapLinkRows(m, name, out why) is not { } got) return null;
        if (why is not null) return null;
        List<Dictionary<string, string>> Of(string t) => t.Equals(got.Table, StringComparison.OrdinalIgnoreCase) ? got.Rows : [];
        if (got.Table == LinearTable) return LinearLinkFromRows(Of, out why) is { } lin ? (lin, null) : null;
        return LinkFromRows(Of, out why) is { } nl ? (null, nl) : null;
    }

    static (int Type, EdbEdits.LinkCommon Common, List<EdbEdits.LinkDirection> Dirs)? LinkFromRows(Func<string, List<Dictionary<string, string>>> rowsOf, out string? why)
    {
        why = null;
        var found = EdbEdits.NonlinearLinkTypes.Select(t => (t.Value, Rows: rowsOf(EtabsLinkTables.Prefix + t.Key)))
            .Where(t => t.Rows.Count > 0).ToList();
        if (found.Count != 1) { why = found.Count == 0 ? "no rows of a type the writer knows (gap, hook, plastic Wen, rubber or friction isolator, multilinear elastic)" : "rows in more than one type's table"; return null; }
        var (type, rows) = found[0];
        string[] common = ["Name", "Direction", "Fixed", "TransKE", "TransCE", "TransK", "DJ", "Mass", "Weight", "RotInert1", "RotInert2", "RotInert3", "DefLength", "DefArea",
            "PDM2I", "PDM2J", "PDM3I", "PDM3J", "StiffLOpt", "StiffDOpt", "StiffDFact", "GUID", "Notes", "TransPoint"];
        var known = common.Concat(LinkValueKeys[type]).Concat(type is 8 or 9 ? ["Displ", "Force"] : type == 7 ? ["TransC"] : type == 2 ? DamperLengthKeys : []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        static bool Blank(Dictionary<string, string> r, string k) => (r.GetValueOrDefault(k) ?? "").Length == 0;
        static double? Num(Dictionary<string, string> r, string k) => E2kText.TryNumber(r.GetValueOrDefault(k) ?? "", out var x) ? x : null;
        bool ZeroOrBlank(Dictionary<string, string> r, string k) => Blank(r, k) || Num(r, k) == 0;
        foreach (var r in rows)
            if (r.FirstOrDefault(kv => kv.Value.Length > 0 && !known.Contains(kv.Key)) is { Key: { } extra }) { why = $"a value the writer does not know yet ({extra})"; return null; }
        var first = rows[0];
        if (new[] { "RotInert1", "RotInert2", "RotInert3" }.Any(k => !ZeroOrBlank(first, k))
            || !(Blank(first, "StiffLOpt") || first["StiffLOpt"] == "Effective from Zero") || !(Blank(first, "StiffDOpt") || first["StiffDOpt"] == "Initial")
            || !(Blank(first, "StiffDFact") || Num(first, "StiffDFact") == 1))
        { why = "rotational inertia or stiffness options other than ETABS's defaults"; return null; }
        var c = new EdbEdits.LinkCommon(first.GetValueOrDefault("Notes") ?? "", Num(first, "Mass") ?? 0, Num(first, "Weight") ?? 0, Num(first, "PDM2I") ?? 0, Num(first, "PDM2J") ?? 0,
            Num(first, "DefLength") ?? double.NaN, Num(first, "DefArea") ?? double.NaN, Num(first, "PDM3I") ?? 0, Num(first, "PDM3J") ?? 0);
        var dirs = new List<EdbEdits.LinkDirection>();
        foreach (var g in rows.GroupBy(r => r.GetValueOrDefault("Direction") ?? ""))
        {
            var dof = Array.FindIndex(LinkDirections, d => d.Equals(g.Key, StringComparison.OrdinalIgnoreCase));
            var r = g.First();
            if (dof is < 0 or > 2) { why = $"direction {g.Key} (the proven ones are U1 to U3)"; return null; }
            if (!(Blank(r, "Fixed") || r["Fixed"].Equals("No", StringComparison.OrdinalIgnoreCase)) || !ZeroOrBlank(r, "DJ") || type == 7 && dof != 0 && !ZeroOrBlank(r, "TransC"))
            { why = $"{g.Key} fixed, with a shear distance, or friction damping on another direction than U1"; return null; }
            var keys = LinkValueKeys[type];
            var k = Num(r, "TransK");
            var values = type == 9 ? [] : keys.Select(x => Num(r, x)).ToList();
            if (k is null && values.Any(v => v is not null) || k is not null && values.Any(v => v is null) && !(type == 7 && dof == 0 && values.All(v => v is null)))
            { why = $"{g.Key}: a nonlinear stiffness without the type's values"; return null; }
            var points = type is 8 or 9 ? g.Where(p => !Blank(p, "Displ") || !Blank(p, "Force")).Select(p => (Num(p, "Displ"), Num(p, "Force"))).ToList() : [];
            if (points.Any(p => p.Item1 is null || p.Item2 is null)) { why = $"{g.Key}: a point without its deformation and force"; return null; }
            var given = k is null ? [] : values.Where(v => v is not null).Select(v => v!.Value).ToList();
            if (type == 7 && dof == 0 && k is not null && Num(r, "TransC") is { } fc and not 0) given.Add(fc);
            if (type == 9 && points.Count > 0)
            {
                var hysteresis = r.GetValueOrDefault("HysType") ?? "";
                var code = hysteresis.Length == 0 ? 1 : Array.FindIndex(Hysteresis, h => h.Word.Equals(hysteresis, StringComparison.OrdinalIgnoreCase));
                if (code < 0) { why = $"{g.Key}: hysteresis type {hysteresis}, which is none of ETABS's"; return null; } // ETABS itself
                if (HysteresisValues(r, code) is not { } own) { why = $"{g.Key}: {hysteresis} hysteresis without all of its values"; return null; }
                given.Add(code);
                given.AddRange(own);
            }
            // A damper's fixed length damper (FLDamper, its length, extender modulus and area) is the link's own: ETABS's
            // defaults when it is off (I11: 2000 mm, 200000 MPa, 650 mm²), so it goes with each nonlinear direction.
            if (type == 2 && k is not null)
            {
                var on = (r.GetValueOrDefault("FLDamper") ?? first.GetValueOrDefault("FLDamper") ?? "No").Equals("Yes", StringComparison.OrdinalIgnoreCase);
                double Fl(string key, double off) => Num(r, key) ?? Num(first, key) ?? (on ? double.NaN : off);
                given.AddRange([on ? 2 : 1, Fl("FLDLength", 2000), Fl("FDLModulus", 200000), Fl("FDLArea", 650)]);
                if (given.Any(double.IsNaN)) { why = $"{g.Key}: a fixed length damper without its length, modulus and area"; return null; }
            }
            dirs.Add(new(dof, Num(r, "TransKE") ?? 0, Num(r, "TransCE") ?? 0, k, given,
                points.Select(p => (p.Item1!.Value, p.Item2!.Value)).ToList()));
        }
        return (type, c, dirs);
    }

    const string LinearTable = EtabsLinkTables.Prefix + "Linear";

    /// <summary>The Linear table's stiffness and damping keys, in the record's order (fields 13 and 14).</summary>
    static readonly string[] LinearStiff = EtabsLinkTables.Tables[LinearTable].Select(x => x.Key).Where(k => k.StartsWith("Stiff", StringComparison.Ordinal) && k.Length > 5 && k[5] == 'U').ToArray(),
        LinearDamp = EtabsLinkTables.Tables[LinearTable].Select(x => x.Key).Where(k => k.StartsWith("DampU", StringComparison.Ordinal)).ToArray();

    static readonly string[] AcceptLevels = ["IOPos", "LSPos", "CPPos", "IONeg", "LSNeg", "CPNeg"];
    static readonly string[] AcceptForces = ["F1", "F2", "F3", "M1", "M2", "M3"];

    /// <summary>A linear link the Engine holds as its Linear row (and its Acceptance Criteria - Force row): what
    /// AddLinearLinkFromRows takes, or why not. Only what I01 of batch I showed: shear distance U2, F1's criteria unsymmetric.</summary>
    public static EdbEdits.LinearLink? LinearLinkFromRows(StructuralModel m, string name, out string? why) =>
        LinearLinkFromRows(t => m.DefinitionTables?.GetValueOrDefault(t)?.Where(r => r.GetValueOrDefault("Name") == name).ToList() ?? [], out why);

    static EdbEdits.LinearLink? LinearLinkFromRows(Func<string, List<Dictionary<string, string>>> Rows, out string? why)
    {
        why = null;
        var rows = Rows(LinearTable);
        if (rows.Count != 1) { why = rows.Count == 0 ? "no Linear row" : "more than one Linear row"; return null; }
        if (EdbEdits.NonlinearLinkTypes.Keys.Any(t => Rows(EtabsLinkTables.Prefix + t).Count > 0)) { why = "rows in more than one type's table"; return null; }
        if (Rows(EtabsLinkTables.AcceptDispl).Count > 0) { why = "displacement acceptance criteria (ETABS's save I01 showed force criteria)"; return null; }
        var r = rows[0];
        static bool Blank(Dictionary<string, string> x, string k) => (x.GetValueOrDefault(k) ?? "").Length == 0;
        static double? Num(Dictionary<string, string> x, string k) => E2kText.TryNumber(x.GetValueOrDefault(k) ?? "", out var v) ? v : null;
        bool ZeroOrBlank(Dictionary<string, string> x, string k) => Blank(x, k) || Num(x, k) == 0;
        var known = new HashSet<string>(EtabsLinkTables.Tables[LinearTable].Select(x => x.Key), StringComparer.OrdinalIgnoreCase);
        if (r.FirstOrDefault(kv => kv.Value.Length > 0 && !known.Contains(kv.Key)) is { Key: { } extra }) { why = $"a value the writer does not know yet ({extra})"; return null; }
        if (new[] { "RotInert1", "RotInert2", "RotInert3", "DJ3" }.Any(k => !ZeroOrBlank(r, k)) || !Blank(r, "StiffLOpt") || !Blank(r, "StiffDOpt")
            || !(Blank(r, "StiffDFact") || Num(r, "StiffDFact") == 1))
        { why = "rotational inertia, a U3 shear distance or stiffness options other than ETABS's defaults"; return null; }
        var status = new int[6];
        for (var d = 0; d < 6; d++)
        {
            var st = r.GetValueOrDefault(LinkDirections[d] + "Status") ?? "";
            status[d] = st.Length == 0 || st.Equals("Inactive", StringComparison.OrdinalIgnoreCase) ? 0 : st.Equals("Active", StringComparison.OrdinalIgnoreCase) ? 1 : st.Equals("Fixed", StringComparison.OrdinalIgnoreCase) ? 2 : -1;
            if (status[d] < 0) { why = $"{LinkDirections[d]} status {st}"; return null; }
        }
        var (stiff, damp) = (new double[21], new double[21]);
        for (int j = 0, k = 0; j < 6; j++)
            for (var i = 0; i <= j; i++, k++)
            {
                var (sv, dv) = (Num(r, LinearStiff[k]), Num(r, LinearDamp[k]));
                if (!Blank(r, LinearStiff[k]) && sv is null || !Blank(r, LinearDamp[k]) && dv is null) { why = $"{LinearStiff[k]} or {LinearDamp[k]} not a number"; return null; }
                // A term of an inactive or fixed direction: ETABS's form has no box for it.
                if ((sv ?? 0) != 0 || (dv ?? 0) != 0)
                    if (status[i] != 1 || status[j] != 1) { why = $"{LinearStiff[k]} or {LinearDamp[k]} on a direction that is not active"; return null; }
                (stiff[k], damp[k]) = (sv ?? 0, dv ?? 0);
            }
        var dj2 = Num(r, "DJ2") ?? 0;
        if (dj2 != 0 && status[1] != 1) { why = "a U2 shear distance with U2 not active"; return null; }
        var c = new EdbEdits.LinkCommon(r.GetValueOrDefault("Notes") ?? "", Num(r, "Mass") ?? 0, Num(r, "Weight") ?? 0, Num(r, "PDM2I") ?? 0, Num(r, "PDM2J") ?? 0,
            Num(r, "DefLength") ?? double.NaN, Num(r, "DefArea") ?? double.NaN, Num(r, "PDM3I") ?? 0, Num(r, "PDM3J") ?? 0);
        var accept = new List<(int, double[])>();
        var acc = Rows(EtabsLinkTables.AcceptForce);
        if (acc.Count > 1) { why = "more than one force acceptance row"; return null; }
        if (acc.Count == 1)
        {
            var a = acc[0];
            var aKnown = new HashSet<string>(EtabsLinkTables.Tables[EtabsLinkTables.AcceptForce].Select(x => x.Key), StringComparer.OrdinalIgnoreCase);
            if (a.FirstOrDefault(kv => kv.Value.Length > 0 && !aKnown.Contains(kv.Key)) is { Key: { } ax }) { why = $"an acceptance value the writer does not know yet ({ax})"; return null; }
            if (!Blank(a, "Type") || !(a.GetValueOrDefault("Symmetric") ?? "").Equals("No", StringComparison.OrdinalIgnoreCase))
            { why = "symmetric force acceptance criteria (ETABS's save I01 showed unsymmetric)"; return null; }
            for (var d = 0; d < 6; d++)
            {
                var on = (a.GetValueOrDefault(AcceptForces[d]) ?? "").Equals("Yes", StringComparison.OrdinalIgnoreCase);
                var values = AcceptLevels.Select(l => Num(a, l + AcceptForces[d])).ToList();
                if (!on) { if (AcceptLevels.Any(l => !Blank(a, l + AcceptForces[d]))) { why = $"{AcceptForces[d]} criteria with {AcceptForces[d]} off"; return null; } continue; }
                if (d != 0) { why = $"{AcceptForces[d]} acceptance criteria (ETABS's save I01 showed F1's)"; return null; }
                if (values.Any(v => v is null)) { why = $"{AcceptForces[d]} without its six criteria"; return null; }
                accept.Add((d, values.Select(v => v!.Value).ToArray()));
            }
            if (accept.Count == 0) { why = "a force acceptance row with no direction on"; return null; }
        }
        return new EdbEdits.LinearLink(status, stiff, damp, dj2, c, accept);
    }

    /// <summary>A linear link's written record read back as its Linear and Acceptance Criteria - Force rows (the inverse
    /// of AddLinearLinkFromRows), for the proof.</summary>
    static Dictionary<string, List<Dictionary<string, string>>>? LinearRowsOf(ProgramModel file, string name)
    {
        var rec = file.Section(2).Field("Links")?.Items?.FirstOrDefault(l => l.Field("Name")?.Text == name);
        if (rec?.Items is not { } f || f[3].Number != 1) return null;
        static string N(double d) => E2kText.Number(d);
        var r = new Dictionary<string, string> { ["Name"] = name };
        for (var d = 0; d < 6; d++)
            r[LinkDirections[d] + "Status"] = f[12].Items![d].Number != 0 ? "Fixed" : f[17].Items![d].Number != 0 ? "Active" : "Inactive";
        for (var k = 0; k < 21; k++) { r[LinearStiff[k]] = N(f[13].Items![k].Double); r[LinearDamp[k]] = N(f[14].Items![k].Double); }
        r["DJ2"] = N(f[7].Double);
        r["Notes"] = f[2].Text; r["Mass"] = N(f[4].Double); r["Weight"] = N(f[6].Double);
        r["PDM2I"] = N(f[16].Items![0].Double); r["PDM2J"] = N(f[16].Items![1].Double); r["DefLength"] = N(f[34].Double); r["DefArea"] = N(f[35].Double);
        // What AddLinearLinkFromRows takes only as ETABS's defaults.
        r["PDM3I"] = N(f[16].Items![2].Double); r["PDM3J"] = N(f[16].Items![3].Double);
        foreach (var k in new[] { "RotInert1", "RotInert2", "RotInert3", "DJ3" }) r[k] = "0";
        r["StiffDFact"] = "1";
        var result = new Dictionary<string, List<Dictionary<string, string>>> { [LinearTable] = [r] };
        var flags = f[40].Items!;
        if (flags.Any(x => x.Number != 0))
        {
            var accept = rec.Field("Acceptance")!.Items!;
            var a = new Dictionary<string, string> { ["Name"] = name, ["Symmetric"] = f[41].Number == 0 ? "No" : "Yes" };
            for (var d = 0; d < 6; d++)
            {
                a[AcceptForces[d]] = flags[d].Number != 0 ? "Yes" : "No";
                if (flags[d].Number != 0) for (var v = 0; v < 6; v++) a[AcceptLevels[v] + AcceptForces[d]] = N(accept[d].Items![v].Double);
            }
            result[EtabsLinkTables.AcceptForce] = [a];
        }
        return result;
    }

    /// <summary>The links a save writes from their rows: of a type the writer knows, rows that parse, and new in the Engine's
    /// model or given other rows than the model had when it was opened (a link of the file changed in its form, 2026-12-23).
    /// A link whose force acceptance row alone changed is not one of them (AcceptLinks).</summary>
    static HashSet<string> RowLinks(StructuralModel before, StructuralModel target)
    {
        var had = PropertyDefs.Links(before).Select(l => l.Name).ToHashSet(StringComparer.Ordinal);
        var accept = AcceptLinks(before, target);
        string Rows(StructuralModel m, string n) => string.Join("\n", EdbEdits.NonlinearLinkTypes.Keys.Select(t => EtabsLinkTables.Prefix + t).Append(LinearTable).Append(EtabsLinkTables.AcceptForce)
            .SelectMany(t => (m.DefinitionTables?.GetValueOrDefault(t) ?? []).Where(r => r.GetValueOrDefault("Name") == n)
                .Select(r => t + ": " + string.Join("|", r.Where(kv => kv.Value.Length > 0 && kv.Key != "GUID").OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value)))));
        bool Written(string n) => n.Length > 0 && (!had.Contains(n) || !accept.ContainsKey(n) && Rows(before, n) != Rows(target, n));
        var links = PropertyDefs.Links(target);
        var names = EdbEdits.NonlinearLinkTypes.Keys.SelectMany(t => target.DefinitionTables?.GetValueOrDefault(EtabsLinkTables.Prefix + t) ?? [])
            .Select(r => r.GetValueOrDefault("Name") ?? "").Where(n => Written(n) && links.Any(l => l.Name == n)).Distinct();
        var linear = (target.DefinitionTables?.GetValueOrDefault(LinearTable) ?? []).Select(r => r.GetValueOrDefault("Name") ?? "")
            .Where(n => Written(n) && links.Any(l => l.Name == n && l.Type == "LINEAR")).Distinct()
            .Where(n => LinearLinkFromRows(target, n, out _) is not null);
        return names.Where(n => LinkFromRows(target, n, out _) is not null).Concat(linear).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>New links a save writes from SAP2000's form rows (SapLinkRows).</summary>
    static HashSet<string> SapLinks(StructuralModel before, StructuralModel target)
    {
        var had = PropertyDefs.Links(before).Select(l => l.Name).ToHashSet(StringComparer.Ordinal);
        return PropertyDefs.Links(target).Where(l => !had.Contains(l.Name) && SapLinkFromRows(target, l.Name, out _) is not null)
            .Select(l => l.Name).ToHashSet(StringComparer.Ordinal);
    }

    // The .e2k's words for the values of HysteresisRow, in its order (ETABS 23.2's own export of each type, NPE10, 2026-12-31).
    static readonly string[][] HysteresisWords =
    [
        [], [], [], ["ALPHA1", "ALPHA2", "BETA1", "BETA2", "ETA"], ["ENERGYDEGFACT"],
        ["BRBSYM", "BRBHARDFACTTEN", "BRBMAXSTRAINTEN", "BRBACCUMSTRAINTEN", "BRBPROPORTIONTEN", "BRBHARDFACTCOMP", "BRBMAXSTRAINCOMP", "BRBACCUMSTRAINCOMP", "BRBPROPORTIONCOMP"],
        ["DEGRADINGSYM", "DEGRADINGENERFACTYIELDTEN", "DEGRADINGENERFACTMODDEFTEN", "DEGRADINGENERFACTMAXDEFTEN", "DEGRADINGMODDEFLEVELTEN", "DEGRADINGMAXDEFLEVELTEN", "DEGRADINGACCDEFWTFACTTEN",
            "DEGRADINGENERFACTYIELDCOMP", "DEGRADINGENERFACTMODDEFCOMP", "DEGRADINGENERFACTMAXDEFCOMP", "DEGRADINGMODDEFLEVELCOMP", "DEGRADINGMAXDEFLEVELCOMP", "DEGRADINGACCDEFWTFACTCOMP", "DEGRADINGSTIFFWTFACT", "DEGRADINGLARGESMALLWTFACT"],
    ];

    /// <summary>A multilinear plastic link's hysteresis in a direction as ETABS's .e2k says it, "Isotropic" too (ISO2, 2027-01-01; ETABS's own import reads that word as Kinematic).</summary>
    internal static List<string> LinkHysteresisWords(List<Value> link, int dof)
    {
        if (EdbEdits.HysteresisOf(link, dof) is not { } own) return [];
        var words = new List<string> { "HYSTYPE", E2kText.Quote(Hysteresis[(int)own[0]].Word) };
        foreach (var (key, value) in HysteresisRow(own).Skip(1))
            words.AddRange([HysteresisWords[(int)own[0]][Array.IndexOf(Hysteresis[(int)own[0]].Keys, key)], key.EndsWith("Sym", StringComparison.Ordinal) ? E2kText.Quote(value) : value]);
        return words;
    }

    /// <summary>A direction's hysteresis type and values (EdbEdits.HysteresisOf) as the columns of its row: no compression ones when it is symmetric.</summary>
    internal static List<(string Key, string Value)> HysteresisRow(IReadOnlyList<double> own)
    {
        var (word, keys) = Hysteresis[(int)own[0]];
        var row = new List<(string, string)> { ("HysType", word) };
        var same = false;
        for (var i = 0; i < keys.Length; i++)
            if (keys[i].EndsWith("Sym", StringComparison.Ordinal)) row.Add((keys[i], (same = own[i + 1] != 0) ? "Yes" : "No"));
            else if (!(same && keys[i].Contains("Comp", StringComparison.Ordinal))) row.Add((keys[i], E2kText.Number(own[i + 1])));
        return row;
    }

    /// <summary>The form's rows of every link property the file holds that the Engine has no rows of its own for, by table. The model read from a
    /// file keeps a link's type and effective values only, so the form showed ETABS's default length and area for springs and no nonlinear values,
    /// and OK wrote those over the file's own (line 760 of the full test, 2027-01-02). A link changed in the Engine since is left out.</summary>
    public static Dictionary<string, List<Dictionary<string, string>>> FileLinkRows(string path, StructuralModel m)
    {
        var all = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        var links = PropertyDefs.Links(m).Where(l => !(m.DefinitionTables ?? []).Any(t => EtabsLinkTables.IsTypeTable(t.Key) && t.Value.Any(r => r.GetValueOrDefault("Name") == l.Name))).ToList();
        if (links.Count == 0 || !File.Exists(path)) return all;
        var file = ProgramModel.Open(ProgramFile.Read(path));
        static double Of(Dictionary<string, string> r, string k) => E2kText.TryNumber(r.GetValueOrDefault(k) ?? "", out var x) ? x : 0;
        static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1e-9, Math.Abs(b));
        foreach (var l in links)
        {
            var type = file.Section(2).Field("Links")?.Items?.FirstOrDefault(x => x.Field("Name")?.Text == l.Name)?.Items?[3].Number ?? 0;
            var got = new Dictionary<string, List<Dictionary<string, string>>>();
            if (type == 1) got = LinearRowsOf(file, l.Name)!;
            else if (EdbEdits.NonlinearLinkTypes.FirstOrDefault(t => t.Value == type).Key is { } word && LinkRowsOf(file, l.Name, (int)type) is { Count: > 0 } rows)
                got[EtabsLinkTables.Prefix + word] = rows;
            var own = got.FirstOrDefault(t => EtabsLinkTables.IsTypeTable(t.Key));
            if (own.Value is null || !StructureExtras.LinkTable(l.Type).Equals(own.Key, StringComparison.OrdinalIgnoreCase)) continue;
            // The Engine's link still is the file's: each direction's effective stiffness and damping, a fixed one apart.
            var same = l.Dofs.All(d => Array.IndexOf(LinkDirections, d.Key.ToUpperInvariant()) is >= 0 and var i && (type == 1
                ? own.Value[0].GetValueOrDefault(LinkDirections[i] + "Status") is "Fixed" || own.Value[0].GetValueOrDefault(LinkDirections[i] + "Status") is "Active" && Near(Of(own.Value[0], "StiffU" + (i + 1)), d.Value.Stiff) && Near(Of(own.Value[0], "DampU" + (i + 1)), d.Value.Damp)
                : own.Value.Find(r => r["Direction"] == LinkDirections[i]) is { } r && Near(Of(r, "TransKE"), d.Value.Stiff) && Near(Of(r, "TransCE"), d.Value.Damp)));
            if (!same) continue;
            // The form reads a rotation by ETABS's own column names.
            if (type != 1)
                foreach (var r in own.Value.Where(r => r["Direction"][0] == 'R'))
                    foreach (var k in r.Keys.Where(k => k.StartsWith("Trans", StringComparison.Ordinal) || k is "Displ" or "Force").ToList())
                        if (r.Remove(k, out var v)) r[k switch { "Displ" => "Rotation", "Force" => "Moment", _ => "Rot" + k[5..] }] = v;
            foreach (var (t, list) in got) { if (!all.TryGetValue(t, out var to)) all[t] = to = []; to.AddRange(list); }
        }
        return all;
    }

    /// <summary>The written link record read back as its form's rows (the inverse of AddNonlinearLink), for the proof.</summary>
    static List<Dictionary<string, string>>? LinkRowsOf(ProgramModel file, string name, int type)
    {
        var rec = file.Section(2).Field("Links")?.Items?.FirstOrDefault(l => l.Field("Name")?.Text == name);
        if (rec?.Items is not { } f || f[3].Number != type) return null;
        static string N(double d) => E2kText.Number(d);
        var rows = new List<Dictionary<string, string>>();
        var p = f[15].Items!;
        for (var d = 0; d < 6; d++)
        {
            if (f[17].Items![d].Number == 0) continue;
            // Fixed, shear distance and friction damping are the linear link's own (0, AddNonlinearLink takes no other).
            var r = new Dictionary<string, string> { ["Name"] = name, ["Direction"] = LinkDirections[d], ["Fixed"] = "No", ["DJ"] = "0", ["TransKE"] = N(f[9].Items![d].Double), ["TransCE"] = N(f[10].Items![d].Double) };
            if (type == 7 && d == 0 && f[18].Items![d].Number != 0) r["TransC"] = N(p[EdbEdits.FrictionDamping].Double);
            if (type == 9 && f[18].Items![d].Number != 0) foreach (var (k, v) in EdbEdits.HysteresisOf(f, d) is { } values ? HysteresisRow(values) : []) r[k] = v;
            if (f[18].Items![d].Number != 0 && type == 2)
            {
                var on = p[12].Double == 2;
                r["FLDamper"] = on ? "Yes" : "No";
                if (on) (r["FLDLength"], r["FDLModulus"], r["FDLArea"]) = (N(p[13].Double), N(p[14].Double), N(p[15].Double));
            }
            if (f[18].Items![d].Number != 0 && type is not (8 or 9))
            {
                r["TransK"] = N(f[11].Items![d].Double);
                var keys = LinkValueKeys[type];
                for (var v = 0; v < keys.Length; v++)
                    if (type is 2 or 3 or 4 or 5) r[keys[v]] = N(p[v * 6 + d].Double);
                    else if (d is 1 or 2) r[keys[v]] = N(p[v * 2 + d - 1].Double);
            }
            if (rows.Count == 0)
            {
                r["Notes"] = f[2].Text; r["Mass"] = N(f[4].Double); r["Weight"] = N(f[6].Double);
                r["PDM2I"] = N(f[16].Items![0].Double); r["PDM2J"] = N(f[16].Items![1].Double); r["DefLength"] = N(f[34].Double); r["DefArea"] = N(f[35].Double);
                r["PDM3I"] = N(f[16].Items![2].Double); r["PDM3J"] = N(f[16].Items![3].Double);
                foreach (var k in new[] { "RotInert1", "RotInert2", "RotInert3" }) r[k] = "0";
                (r["StiffLOpt"], r["StiffDOpt"], r["StiffDFact"]) = ("Effective from Zero", "Initial", "1");
            }
            // Each point names its direction, U1 as 1 (GP4); the direction's own values stand on its first point's row.
            var own = type is 8 or 9 ? (f[29].Items ?? []).Where(x => x.Items is not null && x.Items[1].Number == d + 1).ToList() : [];
            if (own.Count > 0)
                foreach (var (pt, at) in own.Select((x, k) => (x, k)))
                    rows.Add(new Dictionary<string, string>(at == 0 ? r : new Dictionary<string, string> { ["Name"] = name, ["Direction"] = LinkDirections[d] })
                    { ["Displ"] = N(pt.Items![3].Double), ["Force"] = N(pt.Items[2].Double), ["TransPoint"] = (at + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) });
            else rows.Add(r);
        }
        return rows;
    }

    /// <summary>What the written links read back as, against the Engine's rows: each row's values found in a row read back.</summary>
    static IEnumerable<string> LinkRowDifferences(StructuralModel target, ICollection<string> links, byte[] written)
    {
        if (links.Count == 0) yield break;
        var file = ProgramModel.Open(ProgramFile.Read(written));
        foreach (var name in links.Order(StringComparer.Ordinal))
        {
            if (LinearLinkFromRows(target, name, out _) is not null)
            {
                var got = LinearRowsOf(file, name);
                if (got is null) { yield return $"link property {name} is not in the file as a linear link"; continue; }
                foreach (var t in new[] { LinearTable, EtabsLinkTables.AcceptForce })
                    foreach (var row in target.DefinitionTables!.GetValueOrDefault(t)?.Where(r => r.GetValueOrDefault("Name") == name) ?? [])
                        if (!(got.GetValueOrDefault(t) ?? []).Any(b => Holds(b, row)))
                            yield return $"link property {name}: the {t} row {string.Join(", ", row.Where(kv => kv.Value.Length > 0 && kv.Key != "GUID").Select(kv => kv.Key + "=" + kv.Value))} is not in the file";
                continue;
            }
            var spec = LinkFromRows(target, name, out _)!.Value;
            var back = LinkRowsOf(file, name, spec.Type);
            var table = EtabsLinkTables.Prefix + EdbEdits.NonlinearLinkTypes.First(t => t.Value == spec.Type).Key;
            if (back is null) { yield return $"link property {name} is not in the file as its type"; continue; }
            foreach (var row in target.DefinitionTables![table].Where(r => r.GetValueOrDefault("Name") == name))
                if (!back.Any(b => Holds(b, row)))
                    yield return $"link property {name}: the {table} row {string.Join(", ", row.Where(kv => kv.Value.Length > 0 && kv.Key != "GUID").Select(kv => kv.Key + "=" + kv.Value))} is not in the file";
        }
    }

    /// <summary>SAP2000 links written as ETABS's own (SapLinkRows): each ETABS row they make is in the record read back.</summary>
    static IEnumerable<string> SapLinkDifferences(StructuralModel target, ICollection<string> links, byte[] written)
    {
        if (links.Count == 0) yield break;
        var file = ProgramModel.Open(ProgramFile.Read(written));
        foreach (var name in links.Order(StringComparer.Ordinal))
        {
            var (table, rows) = SapLinkRows(target, name, out _)!.Value;
            List<Dictionary<string, string>>? back;
            if (table == LinearTable) back = LinearRowsOf(file, name)?.GetValueOrDefault(LinearTable);
            else back = LinkRowsOf(file, name, SapLinkFromRows(target, name, out _)!.Value.Nonlinear!.Value.Type);
            if (back is null) { yield return $"link property {name} is not in the file as ETABS's {table[EtabsLinkTables.Prefix.Length..]} link"; continue; }
            foreach (var row in rows)
                if (!back.Any(b => Holds(b, row)))
                    yield return $"link property {name}: SAP2000's row as ETABS's {table[EtabsLinkTables.Prefix.Length..]} row {string.Join(", ", row.Where(kv => kv.Value.Length > 0).Select(kv => kv.Key + "=" + kv.Value))} is not in the file";
        }
    }

    /// <summary>A fixed direction of a linear link written from its row (ETABS's or SAP2000's form): the Engine holds it as the direction with a
    /// stiffness that holds it (EtabsLinkTables.FixedStiffness), the file as DOF ... FIXED "Yes" (I01). The same
    /// direction in other words; the record itself is proven by its rows.</summary>
    static bool FixedLinkLine(string difference, StructuralModel target, ICollection<string> links)
    {
        const string engine = "only in the Engine: ", file = "only in the file: ";
        var ours = difference.StartsWith(engine, StringComparison.Ordinal);
        if (!ours && !difference.StartsWith(file, StringComparison.Ordinal)) return false;
        var t = E2kText.Tokenize(difference[(ours ? engine : file).Length..]);
        if (t.Count < 4 || t[0] != "LINKPROP" || !links.Contains(t[1].Trim('"')) || (LinearLinkFromRows(target, t[1].Trim('"'), out _) ?? SapLinkFromRows(target, t[1].Trim('"'), out _)?.Linear) is not { } link) return false;
        var dof = t[2] == "DOF" ? t[3].Trim('"') : t[2].EndsWith("STIFF", StringComparison.Ordinal) ? t[2][..^5] : "";
        var d = Array.IndexOf(LinkDirections, dof);
        if (d < 0) return false;
        // A direction the form left inactive, which the Engine's own line holds with a stiffness of 0 (a link with none ticked).
        if (link.Status[d] == 0) return ours && t.Count == 4 && (t[2] == "DOF" || E2kText.TryNumber(t[3], out var none) && none == 0);
        if (link.Status[d] != 2) return false;
        return ours
            ? t.Count == 4 && (t[2] == "DOF" || E2kText.TryNumber(t[3], out var k) && k == EtabsLinkTables.FixedStiffness)
            : t.Count == 6 && t[2] == "DOF" && t[4] == "FIXED" && t[5] == "\"Yes\"";
    }

    /// <summary>Every value of the Engine's row (its blanks and GUID aside) is in the row read back, numbers to 1e-9.</summary>
    static bool Holds(Dictionary<string, string> back, Dictionary<string, string> row) =>
        row.All(kv => kv.Value.Length == 0 || kv.Key.Equals("GUID", StringComparison.OrdinalIgnoreCase)
            || back.TryGetValue(kv.Key, out var v) && (v == kv.Value || E2kText.TryNumber(v, out var x) && E2kText.TryNumber(kv.Value, out var y) && Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(y))));
}
