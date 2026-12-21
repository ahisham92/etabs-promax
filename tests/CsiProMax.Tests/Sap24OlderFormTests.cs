using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Sap2000;

/// <summary>
/// Ehab's SAP2000 24.0.0 probes (issue #802, 2026-12-17): the Engine's SAP2000 forms were copied from SAP2000 26.3, so a
/// SAP2000 24 is older and what it has not is named, not failed. Measured against ETABS's 23.2 it was never older.
/// </summary>
static class Sap24OlderFormTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Src(string path) => File.ReadAllText(Path.Combine(SourceText.Root(), path));

    public static IEnumerable<(string, Action)> All() =>
    [
        ("SAP2000 24: older than the SAP2000 26.3 forms, 26.3 and 27 not; ETABS still against 23.2", () =>
        {
            var sap = OlderProgram.FormsFromOf(CsiProgram.Sap2000);
            Check(sap == new Version(26, 3), $"SAP2000's forms are from {sap}");
            Check(OlderProgram.IsOlder("24.0.0", sap), "SAP2000 24.0.0 is not older");
            Check(OlderProgram.IsOlder("26.1.0", sap), "SAP2000 26.1.0 is not older");
            Check(!OlderProgram.IsOlder("26.3.0", sap), "SAP2000 26.3.0 is older");
            Check(!OlderProgram.IsOlder("27.0.0", sap), "SAP2000 27 is older");
            Check(OlderProgram.FormsFromOf(CsiProgram.Etabs) == new Version(23, 2), "ETABS's forms version changed");
            Check(OlderProgram.FormsFromOf(CsiProgram.Safe) == new Version(23, 2), "SAFE's forms version changed");
            Check(!OlderProgram.IsOlder("24.0.0"), "ETABS 24 is older than 23.2");
        }),
        ("SAP2000 24: a symmetric hinge's negative points and a Moment-Rot hinge's SSAbsLen are named, the rest compared", () =>
        {
            var hinge = SapFormRoundTrip.Forms.Where(f => f.Form == "Frame Hinge Property Data (Moment M3)").ToList();
            var def03 = hinge.First(f => f.Table.StartsWith("Hinges Def 03"));
            var (rows, left) = SapFormRoundTrip.OlderOnly(hinge, def03.Table, def03.Rows);
            Check(def03.Rows.Length == 9 && rows.Length == 5, $"{rows.Length} of {def03.Rows.Length} points kept");
            Check(rows.All(r => !r["FDPoint"].StartsWith('-')), "a negative point is still compared");
            Check(left.Count == 1 && left[0].Contains("-E, -D, -C, -B"), "the negative points are not named: " + string.Join("; ", left));
            var def02 = hinge.First(f => f.Table.StartsWith("Hinges Def 02"));
            var (rows2, left2) = SapFormRoundTrip.OlderOnly(hinge, def02.Table, def02.Rows);
            Check(!rows2[0].ContainsKey("SSAbsLen") && rows2[0]["FDType"] == "Moment-Rot", "SSAbsLen is still compared");
            Check(left2.Count == 1 && left2[0].Contains("SSAbsLen"), "SSAbsLen is not named");
            Check(def02.Rows[0].ContainsKey("SSAbsLen"), "the form's own row lost SSAbsLen");
            var def04 = hinge.First(f => f.Table.StartsWith("Hinges Def 04"));
            var (rows4, left4) = SapFormRoundTrip.OlderOnly(hinge, def04.Table, def04.Rows);
            Check(rows4.Length == def04.Rows.Length && left4.Count == 0, "the acceptance points were touched");
            var link = SapFormRoundTrip.Forms.Where(f => f.Form.Contains("Rubber Isolator")).ToList();
            var (rowsL, leftL) = SapFormRoundTrip.OlderOnly(link, link[1].Table, link[1].Rows);
            Check(rowsL.Length == link[1].Rows.Length && leftL.Count == 0, "a link's rows were touched");
        }),
        ("SAP2000 24: the form check and the .s2k table check name what an older SAP2000 has not", () =>
        {
            var form = Src("src/CsiProMax.Assistant/Sap2000/SapFormRoundTrip.cs");
            Check(form.Contains("OlderProgram.Name(ctx, link, step, group.Key, absent)"), "the form check names nothing");
            Check(form.Contains("if (at < 0 && older)"), "a field SAP2000 24 has not still fails");
            var steps = Src("src/CsiProMax.Assistant/Field/CsiFieldSteps.cs");
            Check(steps.Contains("if (older) { notInVersion.AddRange(wrong); wrong.Clear(); }"), "the .s2k table check still fails on SAP2000 24");
            Check(steps.Contains("OlderProgram.Name(ctx, link, knows,"), "the .s2k table check names nothing");
        }),
    ];
}
