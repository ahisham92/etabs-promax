using System.Globalization;
using System.Text.Json.Nodes;
using static CsiProMax.Assistant.FieldParts;

namespace CsiProMax.Assistant.Etabs;

/// <summary>
/// The Engine's ETABS Define > Section Properties > Frame/Wall Nonlinear Hinges forms, proved in ETABS itself (Ahmed
/// 2026-11-27: every form must work exactly as ETABS's): in the Modeler's part each hinge is set as the forms set it (ETABS's
/// own "Hinge Definitions - ..." rows, through define_table_rows), the .e2k is written and the scratch ETABS takes the rows
/// in; there every table is read back from ETABS's database and each row the form wrote must be there, field by field.
/// {mat} is a concrete material of the model. The rows are what viewer.html (etHgRows) writes for each type's form.
/// </summary>
public static class EtabsHingeRoundTrip
{
    /// <summary>One hinge per line: its table, name and rows, as the form writes them.</summary>
    private const string Hinges = """
{"name":"CPM-FH-M3","table":"Hinge Definitions - Moment M3","rows":[{"IsSymmetric":"Yes","AddBC":"No","AddCD":"No","FDType":"Moment-Rotation","BeyondE":"Drops To Zero","LengthType":"Relative","SSRelLen":"0.1","IOPos":"1.5","LSPos":"4","CPPos":"6","IONeg":"-1.5","LSNeg":"-4","CPNeg":"-6","HysType":"Pivot","UseYldForce":"Yes","UseYldDispl":"Yes","PivotAlpha1":"10","PivotAlpha2":"10","PivotBeta1":"0.7","PivotBeta2":"0.7","PivotEta":"0","Point":"E-","Force":"-0.2","Displ":"-8"},{"Point":"D-","Force":"-0.2","Displ":"-6"},{"Point":"C-","Force":"-1.3","Displ":"-6"},{"Point":"B-","Force":"-1","Displ":"0"},{"Point":"A","Force":"0","Displ":"0"},{"Point":"B","Force":"1","Displ":"0"},{"Point":"C","Force":"1.3","Displ":"6"},{"Point":"D","Force":"0.2","Displ":"6"},{"Point":"E","Force":"0.2","Displ":"8"}]}
{"name":"CPM-FH-P","table":"Hinge Definitions - Axial P","rows":[{"IsSymmetric":"Yes","AddBC":"No","AddCD":"No","FDType":"Force-Displacement","BeyondE":"Drops To Zero","LengthType":"Relative","SSRelLen":"0.1","IOPos":"0.003","LSPos":"0.012","CPPos":"0.015","IONeg":"-0.003","LSNeg":"-0.012","CPNeg":"-0.015","HysType":"Degrading","UseYldForce":"Yes","UseYldDispl":"No","FDPosDispSF":"1","FDNegDispSF":"1","DegSym":"Yes","DegTensf0":"1","DegTensf1":"1","DegTensf2":"1","DegTensx1":"5","DegTensx2":"10","DegTensADWF":"0","DegCompf0":"1","DegCompf1":"1","DegCompf2":"1","DegCompx1":"5","DegCompx2":"10","DegCompADWF":"0","DegStiff":"0","DegLargeSml":"0","Point":"E-","Force":"-0.2","Displ":"-0.04"},{"Point":"D-","Force":"-0.2","Displ":"-0.02"},{"Point":"C-","Force":"-1.1","Displ":"-0.02"},{"Point":"B-","Force":"-1","Displ":"0"},{"Point":"A","Force":"0","Displ":"0"},{"Point":"B","Force":"1","Displ":"0"},{"Point":"C","Force":"1.1","Displ":"0.02"},{"Point":"D","Force":"0.2","Displ":"0.02"},{"Point":"E","Force":"0.2","Displ":"0.04"}]}
{"name":"CPM-FH-T","table":"Hinge Definitions - Torsion T","rows":[{"IsSymmetric":"Yes","AddBC":"No","AddCD":"No","FDType":"Moment-Rotation","BeyondE":"Drops To Zero","LengthType":"Relative","SSRelLen":"0.1","IOPos":"2","LSPos":"4","CPPos":"6","IONeg":"-2","LSNeg":"-4","CPNeg":"-6","HysType":"Isotropic","FDPosForSF":"0.0001","FDPosDispSF":"1","Point":"E-","Force":"-0.2","Displ":"-8"},{"Point":"D-","Force":"-0.2","Displ":"-6"},{"Point":"C-","Force":"-1.25","Displ":"-6"},{"Point":"B-","Force":"-1","Displ":"0"},{"Point":"A","Force":"0","Displ":"0"},{"Point":"B","Force":"1","Displ":"0"},{"Point":"C","Force":"1.25","Displ":"6"},{"Point":"D","Force":"0.2","Displ":"6"},{"Point":"E","Force":"0.2","Displ":"8"}]}
{"name":"CPM-FH-V2","table":"Hinge Definitions - Shear V2","rows":[{"IsSymmetric":"Yes","AddBC":"No","AddCD":"No","FDType":"Force-Displacement","BeyondE":"Drops To Zero","LengthType":"Relative","SSRelLen":"0.1","IOPos":"2","LSPos":"4","CPPos":"6","IONeg":"-2","LSNeg":"-4","CPNeg":"-6","HysType":"Isotropic","UseYldForce":"No","UseYldDispl":"No","FDPosForSF":"0.0001","FDPosDispSF":"1","FDNegForSF":"0.0001","FDNegDispSF":"1","Point":"E-","Force":"-0.2","Displ":"-8"},{"Point":"D-","Force":"-0.2","Displ":"-6"},{"Point":"C-","Force":"-1.25","Displ":"-6"},{"Point":"B-","Force":"-1","Displ":"0"},{"Point":"A","Force":"0","Displ":"0"},{"Point":"B","Force":"1","Displ":"0"},{"Point":"C","Force":"1.25","Displ":"6"},{"Point":"D","Force":"0.2","Displ":"6"},{"Point":"E","Force":"0.2","Displ":"8"}]}
{"name":"CPM-FH-MM","table":"Hinge Definitions - Interacting M2M3","rows":[{"FDType":"Moment-Rotation","AddBC":"No","AddCD":"No","BeyondE":"Drops To Zero","SFType":"Yield Rotation","LengthType":"Relative","SSRelLen":"0.1","IntSurfType":"ASCE 41-13","MRSymType":"Circular","AxialForce":"0","SymType":"Doubly Symmetric","M2SF":"0.0001","M3SF":"0.0001","NumAngles":"1","MRAngle":"0","MRCurveNum":"1","CurveAngle":"0","MRPoint":"A","Moment":"0","Rotation":"0","IO":"2","LS":"4","CP":"6"},{"MRCurveNum":"1","CurveAngle":"0","MRPoint":"B","Moment":"1","Rotation":"0"},{"MRCurveNum":"1","CurveAngle":"0","MRPoint":"C","Moment":"1.25","Rotation":"6"},{"MRCurveNum":"1","CurveAngle":"0","MRPoint":"D","Moment":"0.2","Rotation":"6"},{"MRCurveNum":"1","CurveAngle":"0","MRPoint":"E","Moment":"0.2","Rotation":"8"}]}
{"name":"CPM-FH-PM2","table":"Hinge Definitions - Interacting PM2","rows":[{"FDType":"Moment-Rotation","AddBC":"No","AddCD":"No","BeyondE":"Drops To Zero","SFType":"Yield Rotation","LengthType":"Relative","SSRelLen":"0.1","IntSurfType":"ASCE 41-13","IsMRSym":"Yes","AxLoadDisp":"Elastic-Perfectly Plastic","IsSymmetric":"Yes","NumPoints":"11","PSF":"0.001","M2SF":"0.0001","POvSFFirst":"-1","POvSFLast":"1","M2OvSFFirst":"0","M2OvSFLast":"0","NumAngles":"1","NumForces":"3","MRForce":"-100","MRAngle":"0","MRCurveNum":"1","CurveAngle":"0","MRPoint":"A","Moment":"0","Rotation":"0","CurveForce":"-100","IO":"2","LS":"4","CP":"6"},{"MRForce":"0","MRCurveNum":"1","CurveAngle":"0","MRPoint":"B","Moment":"1","Rotation":"0","CurveForce":"-100"},{"MRForce":"100","MRCurveNum":"1","CurveAngle":"0","MRPoint":"C","Moment":"1.25","Rotation":"6","CurveForce":"-100"},{"MRCurveNum":"1","CurveAngle":"0","MRPoint":"D","Moment":"0.2","Rotation":"6","CurveForce":"-100"},{"MRCurveNum":"1","CurveAngle":"0","MRPoint":"E","Moment":"0.2","Rotation":"8","CurveForce":"-100"},{"MRCurveNum":"2","CurveAngle":"0","MRPoint":"A","Moment":"0","Rotation":"0","CurveForce":"0","IO":"2","LS":"4","CP":"6"},{"MRCurveNum":"2","CurveAngle":"0","MRPoint":"B","Moment":"1","Rotation":"0","CurveForce":"0"},{"MRCurveNum":"2","CurveAngle":"0","MRPoint":"C","Moment":"1.25","Rotation":"6","CurveForce":"0"},{"MRCurveNum":"2","CurveAngle":"0","MRPoint":"D","Moment":"0.2","Rotation":"6","CurveForce":"0"},{"MRCurveNum":"2","CurveAngle":"0","MRPoint":"E","Moment":"0.2","Rotation":"8","CurveForce":"0"},{"MRCurveNum":"3","CurveAngle":"0","MRPoint":"A","Moment":"0","Rotation":"0","CurveForce":"100","IO":"2","LS":"4","CP":"6"},{"MRCurveNum":"3","CurveAngle":"0","MRPoint":"B","Moment":"1","Rotation":"0","CurveForce":"100"},{"MRCurveNum":"3","CurveAngle":"0","MRPoint":"C","Moment":"1.25","Rotation":"6","CurveForce":"100"},{"MRCurveNum":"3","CurveAngle":"0","MRPoint":"D","Moment":"0.2","Rotation":"6","CurveForce":"100"},{"MRCurveNum":"3","CurveAngle":"0","MRPoint":"E","Moment":"0.2","Rotation":"8","CurveForce":"100"}]}
{"name":"CPM-FH-PMM","table":"Hinge Definitions - Interacting PM2M3","rows":[{"FDType":"Moment-Rotation","AddBC":"No","AddCD":"No","BeyondE":"Drops To Zero","SFType":"Yield Rotation","LengthType":"Relative","SSRelLen":"0.1","IntSurfType":"User Definition","MRSymType":"Circular","AxLoadDisp":"Elastic-Perfectly Plastic","SymType":"Doubly Symmetric","NumCurves":"5","NumPoints":"11","PSF":"0.001","M2SF":"0.0001","M3SF":"0.0001","POvSFFirst":"-1","POvSFLast":"1","M2OvSFFirst":"0","M2OvSFLast":"0","M3OvSFFirst":"0","M3OvSFLast":"0","NumAngles":"1","NumForces":"1","MRForce":"0","MRAngle":"0","MRCurveNum":"1","CurveAngle":"0","MRPoint":"A","Moment":"0","Rotation":"0","CurveForce":"0","IO":"2","LS":"4","CP":"6","Point":"1","Curve":"1","POverSF":"-1","M2OverSF":"0","M3OverSF":"0"},{"MRCurveNum":"1","CurveAngle":"0","MRPoint":"B","Moment":"1","Rotation":"0","CurveForce":"0","Point":"2","Curve":"1","POverSF":"-0.8","M2OverSF":"0.2","M3OverSF":"0"},{"MRCurveNum":"1","CurveAngle":"0","MRPoint":"C","Moment":"1.25","Rotation":"6","CurveForce":"0","Point":"3","Curve":"1","POverSF":"-0.6","M2OverSF":"0.4","M3OverSF":"0"},{"MRCurveNum":"1","CurveAngle":"0","MRPoint":"D","Moment":"0.2","Rotation":"6","CurveForce":"0","Point":"4","Curve":"1","POverSF":"-0.4","M2OverSF":"0.6","M3OverSF":"0"},{"MRCurveNum":"1","CurveAngle":"0","MRPoint":"E","Moment":"0.2","Rotation":"8","CurveForce":"0","Point":"5","Curve":"1","POverSF":"-0.2","M2OverSF":"0.8","M3OverSF":"0"},{"Point":"6","Curve":"1","POverSF":"0","M2OverSF":"1","M3OverSF":"0"},{"Point":"7","Curve":"1","POverSF":"0.2","M2OverSF":"0.8","M3OverSF":"0"},{"Point":"8","Curve":"1","POverSF":"0.4","M2OverSF":"0.6","M3OverSF":"0"},{"Point":"9","Curve":"1","POverSF":"0.6","M2OverSF":"0.4","M3OverSF":"0"},{"Point":"10","Curve":"1","POverSF":"0.8","M2OverSF":"0.2","M3OverSF":"0"},{"Point":"11","Curve":"1","POverSF":"1","M2OverSF":"0","M3OverSF":"0"},{"Point":"1","Curve":"2","POverSF":"-1","M2OverSF":"0","M3OverSF":"0"},{"Point":"2","Curve":"2","POverSF":"-0.8","M2OverSF":"0.184776","M3OverSF":"0.076537"},{"Point":"3","Curve":"2","POverSF":"-0.6","M2OverSF":"0.369552","M3OverSF":"0.153073"},{"Point":"4","Curve":"2","POverSF":"-0.4","M2OverSF":"0.554328","M3OverSF":"0.22961"},{"Point":"5","Curve":"2","POverSF":"-0.2","M2OverSF":"0.739104","M3OverSF":"0.306147"},{"Point":"6","Curve":"2","POverSF":"0","M2OverSF":"0.92388","M3OverSF":"0.382683"},{"Point":"7","Curve":"2","POverSF":"0.2","M2OverSF":"0.739104","M3OverSF":"0.306147"},{"Point":"8","Curve":"2","POverSF":"0.4","M2OverSF":"0.554328","M3OverSF":"0.22961"},{"Point":"9","Curve":"2","POverSF":"0.6","M2OverSF":"0.369552","M3OverSF":"0.153073"},{"Point":"10","Curve":"2","POverSF":"0.8","M2OverSF":"0.184776","M3OverSF":"0.076537"},{"Point":"11","Curve":"2","POverSF":"1","M2OverSF":"0","M3OverSF":"0"},{"Point":"1","Curve":"3","POverSF":"-1","M2OverSF":"0","M3OverSF":"0"},{"Point":"2","Curve":"3","POverSF":"-0.8","M2OverSF":"0.141421","M3OverSF":"0.141421"},{"Point":"3","Curve":"3","POverSF":"-0.6","M2OverSF":"0.282843","M3OverSF":"0.282843"},{"Point":"4","Curve":"3","POverSF":"-0.4","M2OverSF":"0.424264","M3OverSF":"0.424264"},{"Point":"5","Curve":"3","POverSF":"-0.2","M2OverSF":"0.565685","M3OverSF":"0.565685"},{"Point":"6","Curve":"3","POverSF":"0","M2OverSF":"0.707107","M3OverSF":"0.707107"},{"Point":"7","Curve":"3","POverSF":"0.2","M2OverSF":"0.565685","M3OverSF":"0.565685"},{"Point":"8","Curve":"3","POverSF":"0.4","M2OverSF":"0.424264","M3OverSF":"0.424264"},{"Point":"9","Curve":"3","POverSF":"0.6","M2OverSF":"0.282843","M3OverSF":"0.282843"},{"Point":"10","Curve":"3","POverSF":"0.8","M2OverSF":"0.141421","M3OverSF":"0.141421"},{"Point":"11","Curve":"3","POverSF":"1","M2OverSF":"0","M3OverSF":"0"},{"Point":"1","Curve":"4","POverSF":"-1","M2OverSF":"0","M3OverSF":"0"},{"Point":"2","Curve":"4","POverSF":"-0.8","M2OverSF":"0.076537","M3OverSF":"0.184776"},{"Point":"3","Curve":"4","POverSF":"-0.6","M2OverSF":"0.153073","M3OverSF":"0.369552"},{"Point":"4","Curve":"4","POverSF":"-0.4","M2OverSF":"0.22961","M3OverSF":"0.554328"},{"Point":"5","Curve":"4","POverSF":"-0.2","M2OverSF":"0.306147","M3OverSF":"0.739104"},{"Point":"6","Curve":"4","POverSF":"0","M2OverSF":"0.382683","M3OverSF":"0.92388"},{"Point":"7","Curve":"4","POverSF":"0.2","M2OverSF":"0.306147","M3OverSF":"0.739104"},{"Point":"8","Curve":"4","POverSF":"0.4","M2OverSF":"0.22961","M3OverSF":"0.554328"},{"Point":"9","Curve":"4","POverSF":"0.6","M2OverSF":"0.153073","M3OverSF":"0.369552"},{"Point":"10","Curve":"4","POverSF":"0.8","M2OverSF":"0.076537","M3OverSF":"0.184776"},{"Point":"11","Curve":"4","POverSF":"1","M2OverSF":"0","M3OverSF":"0"},{"Point":"1","Curve":"5","POverSF":"-1","M2OverSF":"0","M3OverSF":"0"},{"Point":"2","Curve":"5","POverSF":"-0.8","M2OverSF":"0","M3OverSF":"0.2"},{"Point":"3","Curve":"5","POverSF":"-0.6","M2OverSF":"0","M3OverSF":"0.4"},{"Point":"4","Curve":"5","POverSF":"-0.4","M2OverSF":"0","M3OverSF":"0.6"},{"Point":"5","Curve":"5","POverSF":"-0.2","M2OverSF":"0","M3OverSF":"0.8"},{"Point":"6","Curve":"5","POverSF":"0","M2OverSF":"0","M3OverSF":"1"},{"Point":"7","Curve":"5","POverSF":"0.2","M2OverSF":"0","M3OverSF":"0.8"},{"Point":"8","Curve":"5","POverSF":"0.4","M2OverSF":"0","M3OverSF":"0.6"},{"Point":"9","Curve":"5","POverSF":"0.6","M2OverSF":"0","M3OverSF":"0.4"},{"Point":"10","Curve":"5","POverSF":"0.8","M2OverSF":"0","M3OverSF":"0.2"},{"Point":"11","Curve":"5","POverSF":"1","M2OverSF":"0","M3OverSF":"0"}]}
{"name":"CPM-FH-PC","table":"Hinge Definitions - Parametric - Concrete PM2M3","rows":[{"FDType":"Moment-Rotation","LengthType":"Relative","SSRelLen":"0.1","UseYldForce":"Yes","MRDSFTens":"1","MRDSFComp":"1","MRDSFBend2":"1","MRDSFBend3":"1","AlphaT2":"2","AlphaC2":"2","AlphaT3":"2","AlphaC3":"2","Beta":"1.1","Gamma":"1.4","ShapeType":"Elastic Perfectly Plastic","FUOverB":"1.5","DUTens":"1.2","DUComp":"1.2","DUBend2":"1.2","DUBend3":"1.2","DETens":"9","DEComp":"9","DEBend2":"9","DEBend3":"9","DegOption":"None","DegBEnergy":"1","Deg1Bend2":"3","Deg1Bend3":"3","DegU1Energy":"1","Deg2Bend2":"5","Deg2Bend3":"5","DegC2Energy":"1","Deg3Bend2":"7","Deg3Bend3":"7","DegD3Energy":"1","DegEEnergy":"1","DefOption":"Independent","PU":"50","PL":"10","IO":"2","LS":"4","CP":"6","CapRatio":"1","IsStrLoss":"No","AxFBal":"0.25","FDOverBAx":"0.6","FDOverBBend":"0.2","DCBend2":"1.5","DCBend3":"1.5","DOverCBend":"1.5","VU":"50","VL":"10","IOAtPUVU":"2","LSAtPUVU":"4","CPAtPUVU":"6","IOAtPUVL":"2","LSAtPUVL":"4","CPAtPUVL":"6","IOAtPLVU":"2","LSAtPLVU":"4","CPAtPLVU":"6","IOAtPLVL":"2","LSAtPLVL":"4","CPAtPLVL":"6"}]}
{"name":"CPM-FH-PS","table":"Hinge Definitions - Parametric - Steel PM2M3","rows":[{"FDType":"Moment-Rotation","LengthType":"Relative","SSRelLen":"0.1","UseYldForce":"Yes","AlphaT2":"2","AlphaC2":"2","AlphaT3":"2","AlphaC3":"2","Beta":"1.1","Gamma":"1.4","ShapeType":"Elastic Perfectly Plastic","FUOverB":"1.5","DUTens":"1.2","DUComp":"1.2","DUBend2":"1.2","DUBend3":"1.2","DETens":"9","DEComp":"9","DEBend2":"9","DEBend3":"9","DegOption":"None","DegBEnergy":"1","Deg1Bend2":"3","Deg1Bend3":"3","DegU1Energy":"1","Deg2Bend2":"5","Deg2Bend3":"5","DegC2Energy":"1","Deg3Bend2":"7","Deg3Bend3":"7","DegD3Energy":"1","DegEEnergy":"1","DefOption":"Independent","PU":"50","PL":"10","IO":"2","LS":"4","CP":"6","CapRatio":"1","UseYldDef":"Yes","StrLossType":"None","PUOverSF":"0.5","PLOverSF":"0.2","FDOverBAxPU":"0.6","FDOvBBendPU":"0.2","FDOverBAxPL":"0.6","FDOvBBendPL":"0.2","DCBend2PU":"1.5","DCBend3PU":"1.5","DCBend2PL":"1.6","DCBend3PL":"1.6","DOvCBendPU":"1.5","DOvCBendPL":"1.6","IOAtPU":"2","LSAtPU":"4","CPAtPU":"6","IOAtPL":"2","LSAtPL":"4","CPAtPL":"6"}]}
{"name":"CPM-FH-F3","table":"Hinge Definitions - Fiber PM3","rows":[{"FiberNum":"1","Area":"0.0004","Coord2":"-0.2","Material":"{mat}","SSCurve":"SSC1"},{"FiberNum":"2","Area":"0.0004","Coord2":"0.2","Material":"{mat}","SSCurve":"SSC1"}]}
{"name":"CPM-FH-F23","table":"Hinge Definitions - Fiber PM2M3","rows":[{"FiberOpt":"User Defined","LengthType":"Relative","SSRelLen":"0.1","FiberNum":"1","Area":"0.0004","Coord2":"-0.2","Material":"{mat}","SSCurve":"SSC1","Coord3":"-0.1"},{"FiberNum":"2","Area":"0.0004","Coord2":"0.2","Material":"{mat}","SSCurve":"SSC1","Coord3":"0.1"}]}
{"name":"CPM-FH-FC-M3","table":"Hinge Definitions - Force Controlled - Moment M3","rows":[{"IsSymmetric":"Yes","MaxType":"Proportion","RatioPos":"1","RatioNeg":"-1","ForcePos":"0","ForceNeg":"0","DropLoad":"No","IOPos":"1","LSPos":"1","CPPos":"1","IONeg":"-1","LSNeg":"-1","CPNeg":"-1"}]}
{"name":"CPM-FH-FC-PMM","table":"Hinge Definitions - Force Controlled - Interacting PM2M3","rows":[{"CapFactor":"1","DropLoad":"No","IO":"1","LS":"1","CP":"1","IntSurfType":"ASCE 41-13","AxLoadDisp":"Elastic-Perfectly Plastic","SymType":"Doubly Symmetric","NumCurves":"5","NumPoints":"11","PSF":"0.001","M2SF":"0.0001","M3SF":"0.0001","POvSFFirst":"-1","POvSFLast":"1","M2OvSFFirst":"0","M2OvSFLast":"0","M3OvSFFirst":"0","M3OvSFLast":"0"}]}
""";

    private static string? material;

    internal static IEnumerable<(string Table, string Name, List<Dictionary<string, string>> Rows)> All() =>
        Hinges.Split((char)10, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => JsonNode.Parse(l)!).Select(h =>
            (h["table"]!.GetValue<string>(), h["name"]!.GetValue<string>(),
             h["rows"]!.AsArray().Select(r => r!.AsObject().ToDictionary(kv => kv.Key, kv => kv.Value!.GetValue<string>().Replace("{mat}", material ?? ""), StringComparer.Ordinal)).ToList()));

    /// <summary>The form a table belongs to, as ETABS names it on the Hinge Property Data form.</summary>
    private static string Form(string table) => table["Hinge Definitions - ".Length..];

    /// <summary>In the Modeler's part, before the .e2k is written: each hinge set as its form sets it.</summary>
    public static void Define(FieldContext ctx)
    {
        if (ctx.Link is not OfflineEtabs modeler) return;
        // SAFE has no nonlinear hinges: none on a SAFE model (Ahmed 2026-12-17, the SAFE every-command test).
        if (Tools.ToolPrograms.SafeTableRefusal(modeler.Model.Target, "Hinge Definitions - Moment M3") is not null) { material = null; return; }
        material = modeler.Model.Materials.FirstOrDefault(x => x.IsConcrete)?.Name;
        if (material is null) return;
        foreach (var (table, name, rows) in All())
        {
            var json = new JsonObject { ["table"] = table, ["name"] = name, ["rows"] = new JsonArray(rows.Select(r => (JsonNode)new JsonObject(r.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value)))).ToArray()) };
            ctx.Tool("define_table_rows", json.ToJsonString(), a => FieldContext.Expect(Int(a["rows"]) == rows.Count,
                $"{table}: {name} holds {a["rows"]} rows, the form set {rows.Count}"), $"ETABS form Hinge Property Data ({Form(table)}): {name} set as the form sets it"); // ETABS itself
        }
    }

    /// <summary>In the scratch ETABS that opened the .e2k: every hinge table read back from ETABS, field by field.</summary>
    public static void Check(FieldContext ctx)
    {
        var link = ctx.Link;
        if (material is null) return;
        foreach (var (table, name, rows) in All())
        {
            var step = $"ETABS form Hinge Property Data ({Form(table)}): ETABS holds every value the Engine's form set"; // ETABS itself
            ctx.Step(step, () =>
            {
                if (!FieldTest.IsLive(link)) throw new FieldSkipException("no CSI program is behind this stand-in, so there is no ETABS table to read back"); // ETABS itself
                TableData data;
                try { data = link.ReadTable(table, null, null); }
                catch (EtabsException ex) { throw new FieldCheckException($"{table}: ETABS did not read it back ({ex.Message})"); } // ETABS itself
                var (wrong, absent) = Compare(data, name, rows, OlderProgram.IsOlder(link));
                FieldContext.Expect(wrong.Count == 0, $"{table} {name}: " + string.Join("; ", wrong.Take(12)) + (wrong.Count > 12 ? $"; and {wrong.Count - 12} more" : ""));
                OlderProgram.Name(ctx, link, step, $"{table} {name}", absent);
                return $"{rows.Count} rows, every field the same" + (absent.Count > 0 ? $"; {absent.Count} field(s) or row(s) this version does not have are named on their own line" : "");
            });
        }
    }

    /// <summary>
    /// The form's rows against the program's rows of the hinge: what differs, and (an older program only) what its table
    /// has no field for, and the negative side of a symmetric hinge it does not list (ETABS 20.0.0 lists points A to E
    /// only for a symmetric hinge, 2026-12-05 reference data), named instead of failed. On 23.2 and newer both are failures.
    /// </summary>
    internal static (List<string> Wrong, List<string> Absent) Compare(TableData data, string name, IReadOnlyList<Dictionary<string, string>> rows, bool older)
    {
        var fields = data.Fields.ToArray();
        string? Get(string[] r, string f) => Array.FindIndex(fields, x => x.Equals(f, StringComparison.OrdinalIgnoreCase)) is var at && at >= 0 && at < r.Length ? r[at] : null;
        bool Has(string f) => Array.Exists(fields, x => x.Equals(f, StringComparison.OrdinalIgnoreCase));
        var mine = data.Rows.Where(r => Get(r, "Name") == name).ToList();
        FieldContext.Expect(mine.Count > 0, $"{data.Fields.Count} fields: no row for {name}");
        var wrong = new List<string>(); var absent = new List<string>();
        var symmetric = rows.Count > 0 && rows[0].TryGetValue("IsSymmetric", out var sym) && sym.Equals("Yes", StringComparison.OrdinalIgnoreCase);
        var listsNegative = mine.Any(r => (Get(r, "Point") ?? "").EndsWith('-'));
        for (var i = 0; i < rows.Count; i++)
        {
            var form = rows[i];
            if (older && symmetric && !listsNegative && form.TryGetValue("Point", out var pt) && pt.EndsWith('-'))
            {
                // The point itself is not listed; the hinge's own settings the form wrote on that row still are.
                absent.Add($"row {i + 1} (point {pt} of a symmetric hinge)");
                form = form.Where(kv => kv.Key is not ("Point" or "Force" or "Displ")).ToDictionary(kv => kv.Key, kv => kv.Value);
                if (form.Count == 0) continue;
            }
            // The program may order or split the rows its own way: the row of the hinge that holds most of what the form set.
            var best = mine.OrderByDescending(r => form.Count(kv => OlderProgram.Same(kv.Value, Get(r, kv.Key), older))).First();
            foreach (var (field, value) in form)
            {
                if (older && !Has(field)) { absent.Add(field); continue; }
                if (!OlderProgram.Same(value, Get(best, field), older)) wrong.Add($"row {i + 1} {field}: form {value}, ETABS {Get(best, field) ?? "(no field)"}"); // ETABS itself
            }
        }
        return (wrong, absent);
    }
}
