using CsiProMax.Assistant.Etabs;

/// <summary>The hinge part of the single-change list (EdbSingleChangeMore): what a field needs beside it to apply, and each option of
/// the forms with what it asks for.</summary>
static partial class EdbSingleChangeMore
{
    static readonly string[] UntilTrilinear = ["FUOverB", "DUTens", "DUComp", "DUBend2", "DUBend3"];

    /// <summary>A field changed together with what makes it apply, as the form asks for them; false for one the form does not let
    /// change alone. A count goes with the rows it counts, so those are in HingeOptionChanges.</summary>
    static bool HingeKeyTogether(string table, List<Dictionary<string, string>> rows, int at, string key, ref string other)
    {
        var (first, row) = (rows[0], rows[at]);
        if (table.Contains("Parametric"))
        {
            var steel = table.Contains("Steel");
            // The form offers a value once its option is on: trilinear, strength loss, degradation, limits that depend on P (and V).
            if (UntilTrilinear.Contains(key)) first["ShapeType"] = "Trilinear";
            if (key.StartsWith("FDO", StringComparison.Ordinal) || key.StartsWith("DC", StringComparison.Ordinal) || key.StartsWith("DO", StringComparison.Ordinal) || key is "PUOverSF" or "PLOverSF") first[steel ? "StrLossType" : "IsStrLoss"] = steel ? "Dependent on P" : "Yes";
            if (key.StartsWith("Deg", StringComparison.Ordinal))
            {
                first["DegOption"] = "User Defined";
                // ETABS takes an energy factor from 0 to 1 (GP9b).
                if (key.EndsWith("Energy", StringComparison.Ordinal)) row[key] = other = "0.9";
            }
            if (key is "PU" or "PL" or "VU" or "VL" || key.Contains("AtP", StringComparison.Ordinal)) first["DefOption"] = steel ? "Dependent on P" : "Dependent on P and V";
            return true;
        }
        if (table.Contains("Force Controlled - Moment"))
        {
            if (key == "IsSymmetric") return false; // with its negative side, in HingeOptionChanges
            if (key is "ForcePos" or "ForceNeg") first["MaxType"] = "User";
            return true;
        }
        if (!table.Contains("Interacting")) return true;
        if (key is "NumAngles" or "NumForces" or "NumPoints" or "NumCurves" or "MRCurveNum" or "Curve" or "MRPoint") return false;
        // Another symmetry asks for a second angle (HingeOptionChanges) or is a user surface's. Point A is 0 and the moment at B is 1 in every one; the moments of a symmetric surface's ends are 0.
        if (key is "Moment" or "Rotation" && row["MRPoint"] == "A" || key is "IsMRSym" or "IsSymmetric" || key == "Moment" && row["MRPoint"] == "B" || key.StartsWith("M2OvSF", StringComparison.Ordinal) || key.StartsWith("M3OvSF", StringComparison.Ordinal)) return false;
        var user = first["IntSurfType"].StartsWith("User", StringComparison.Ordinal);
        if (key is "PSF" or "M2SF" or "M3SF" && !user) return false;
        if (key is "POvSFFirst" or "POvSFLast")
        {
            if (!user) return false;
            other = key == "POvSFFirst" ? "-1.1" : "1.1";
            first[key] = other;
            foreach (var r in rows.Where(r => r.GetValueOrDefault("Point") == (key == "POvSFFirst" ? "1" : first["NumPoints"]))) r["POverSF"] = other;
            return true;
        }
        // The rows of a surface's ends say what POvSFFirst and POvSFLast do.
        if (key is "POverSF" or "M2OverSF" or "M3OverSF" && (row["Point"] == "1" || row["Point"] == first["NumPoints"])) return false;
        // A force or angle stands in its list and on each row of its curves.
        if (key is "MRForce" or "CurveForce" or "MRAngle" or "CurveAngle")
        {
            var (list, curve) = key.EndsWith("Force", StringComparison.Ordinal) ? ("MRForce", "CurveForce") : ("MRAngle", "CurveAngle");
            var was = (int.Parse(other) - 1).ToString();
            foreach (var r in rows)
            {
                if (r.GetValueOrDefault(list) == was) r[list] = other;
                if (r.GetValueOrDefault(curve) == was) r[curve] = other;
            }
        }
        return true;
    }

    /// <summary>Each option of the interacting, force controlled and fiber forms, with the values and rows it asks for.</summary>
    static IEnumerable<(string Table, string Name, string What, List<Dictionary<string, string>> Rows)> HingeOptionChanges(string concrete)
    {
        foreach (var (table, name, raw) in EtabsHingeRoundTrip.All().Where(h => h.Table.Contains("Interacting") || h.Table.Contains("Force Controlled") || h.Table.Contains("Fiber")))
        {
            var own = Of(raw, concrete);
            (string, string, string, List<Dictionary<string, string>>) With(string what, params (string Key, string Value)[] set)
            {
                var rows = own.Select(r => new Dictionary<string, string>(r)).ToList();
                foreach (var (k, v) in set) rows[0][k] = v;
                return (table, name, what, rows);
            }
            if (table.Contains("Fiber"))
            {
                if (table.Contains("PM2M3")) yield return With("absolute length", ("LengthType", "Absolute"), ("SSAbsLen", "0.25"));
                continue;
            }
            if (table.Contains("Force Controlled - Moment"))
            {
                yield return With("by the user's force", ("MaxType", "User"), ("ForcePos", "55.5"));
                yield return With("not symmetric", ("IsSymmetric", "No"), ("MaxType", "User"), ("ForcePos", "55.5"), ("ForceNeg", "-66.6"));
                continue;
            }
            foreach (var surface in new[] { "AISC-LRFD", "ASCE 41-13", "ASCE 41-17", "ACI 318-02", "Default" }.Where(x => x != own[0]["IntSurfType"])) yield return With("surface " + surface, ("IntSurfType", surface));
            if (own[0].ContainsKey("AxLoadDisp")) yield return With("axial load proportional", ("AxLoadDisp", "Proportional"));
            if (table.Contains("Force Controlled")) continue;
            yield return With("extrapolated beyond E", ("BeyondE", "Extrapolated"));
            yield return With("rotation over the user's factor", ("SFType", "User"), ("UserSFRot", "0.01"));
            yield return With("by curvature, absolute length", ("FDType", "Moment-Curvature"), ("LengthType", "Absolute"), ("SSAbsLen", "0.25"));
            // A second angle: a curve more for each axial force.
            var pm = table.EndsWith("PM2", StringComparison.Ordinal);
            var two = With("a second angle", pm ? ("IsMRSym", "No") : ("MRSymType", "Doubly Symmetric"), ("NumAngles", "2"));
            var curves = two.Item4.Where(r => r.ContainsKey("MRPoint")).ToList();
            var forces = curves.Select(r => r["MRCurveNum"]).Distinct().Count();
            string[] columns = ["MRCurveNum", "CurveForce", "CurveAngle", "MRPoint", "Moment", "Rotation", "IO", "LS", "CP"];
            var angle = pm ? "180" : "90";
            var further = curves.Select(r => r.Where(kv => columns.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value)).ToList();
            foreach (var r in curves) r["MRCurveNum"] = (2 * int.Parse(r["MRCurveNum"]) - 1).ToString();
            foreach (var r in further) (r["MRCurveNum"], r["CurveAngle"]) = ((2 * int.Parse(r["MRCurveNum"])).ToString(), angle);
            foreach (var r in further.Where(r => r["MRPoint"] == "A" && !r.ContainsKey("IO"))) (r["IO"], r["LS"], r["CP"]) = ("2", "4", "6");
            two.Item4[1]["MRAngle"] = angle;
            two.Item4.AddRange(further);
            yield return two;
        }
    }
}
