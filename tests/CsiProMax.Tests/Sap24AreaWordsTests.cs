/// <summary>
/// Ehab's SAP2000 24 field test (issue #802, 2026-12-15), the Assign > Area forms: SAP2000 24 refused ThickOver/OffsetOver
/// "User" ("not recognized; None assumed") and spring Face -1 ("an invalid face designation"), read MeshType "Number"
/// back as "Number of Elements", and its Area Edge Constraint Assignments has no Edge field (Area, Constrained). The
/// forms now write SAP2000's own words, those its table field list gives (sap26-editable-fields.txt): None, Pattern or
/// Object; Bottom, Top or an edge number; Number of Elements ... General; one Constrained row per area.
/// </summary>
static class Sap24AreaWordsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Src(string path) => File.ReadAllText(Path.Combine(SourceText.Root(), path));

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAP2000 24 area forms: the field test sets them in SAP2000's own words (Object, Bottom, Number of Elements, no Edge)", () =>
        {
            var rows = CsiProMax.Assistant.Sap2000.SapFormRoundTrip.AreaAssigns;
            string? Want(string table, string field) => rows.Where(r => r.Table == table).Select(r => r.Row.GetValueOrDefault(field)).FirstOrDefault(v => v is not null);
            Check(Want("Area Overwrites - Thickness", "ThickOver") == "Object", "ThickOver is Object");
            Check(Want("Area Overwrites - Joint Offsets", "OffsetOver") == "Object", "OffsetOver is Object");
            Check(Want("Area Spring Assignments", "Face") == "Bottom", "the spring's face is Bottom");
            Check(Want("Area Auto Mesh Assignments", "MeshType") == "Number of Elements", "MeshType is Number of Elements");
            var edge = rows.Single(r => r.Table == "Area Edge Constraint Assignments");
            Check(!edge.Row.ContainsKey("Edge") && !edge.Args.Contains("\"Edge\"", StringComparison.Ordinal) && edge.Row["Constrained"] == "Yes", "edge constraints: one Constrained row, no Edge field");
            foreach (var r in rows) Check(!r.Args.Contains("\"User\"", StringComparison.Ordinal) || !r.Table.StartsWith("Area Overwrites", StringComparison.Ordinal), r.Form + ": no User option");
        });

        yield return ("SAP2000 24 area forms: the Viewer writes SAP2000's own words and still reads the old ones", () =>
        {
            var v = Src("src/CsiProMax.Viewer/viewer.html");
            foreach (var w in new[] { "{ThickOver: \"Object\"", "{ThickOver: \"Pattern\"", "{OffsetOver: \"Object\"", "{OffsetOver: \"Pattern\"", "Type: simple ? \"Simple\" : \"Link Property\"", "\"Object Axes\" : dir === \"normal\"", "MeshType: sapMeshWord[t] || t", "\"Number\": \"Number of Elements\"", "\"General Divide\": \"General\"", "[{Constrained: \"Yes\"}]" })
                Check(v.Contains(w, StringComparison.Ordinal), "the Viewer writes " + w);
            foreach (var w in new[] { "{ThickOver: \"User\"", "{OffsetOver: \"User\"", "\"Joint Pattern\", ThickPat", "r.Face = f === \"Bottom\" ? \"-1\"", "({Edge: String(i + 1), Constrained: \"Yes\"})" })
                Check(!v.Contains(w, StringComparison.Ordinal), "the Viewer no longer writes " + w);
            Check(v.Contains("/^(Object|User)$/.test(th.ThickOver", StringComparison.Ordinal) && v.Contains("/^(Joint )?Pattern$/.test(of.OffsetOver", StringComparison.Ordinal), "a model holding the old words still opens the form on them");
        });
    }
}
