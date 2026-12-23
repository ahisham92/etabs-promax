using System.Globalization;
using CsiProMax.ProgramFiles;

/// <summary>The values the .SDB writer works out for a steel I with a fillet radius and for a trapezoid are SAP2000 26.3's own, or
/// within the gap the save names: its saves DA (SAPSAVES26, 2026-12-23) and FSEC2 (P1, 2026-12-14), and its API's sections of
/// many sizes (pc-captures/tonight/sweep2/sap-sweep2.csv, 2026-12-15). All in metres.</summary>
static class SdbShapeValuesTests
{
    static readonly (string Name, string Shape, string Sizes, string Values)[] Saved =
    [
            ("DA-FI8", "I/Wide Flange", "t3=0.2112; t2=0.1735; tf=0.0097; tw=0.011; t2b=0.1735; tfb=0.0097; FilletRadius=0.0269", "Area=0.006134062127003441; TorsConst=1.94964677E-07; I33=4.597311521835435E-05; I22=8.57401329743921E-06; AS2=0.0024364237457705357; AS3=0.003957481461206185; Z33=0.000499318187926674; Z22=0.0001595169292514749; Cw=8.570556669963268E-08"),
            ("DA-FI4", "I/Wide Flange", "t3=0.4221; t2=0.2528; tf=0.0204; tw=0.0071; t2b=0.2528; tfb=0.0204; FilletRadius=0.0218", "Area=0.013467498204822525; TorsConst=1.4787156557000006E-06; I33=0.00046460091951719233; I22=5.498389866472942E-05; AS2=0.003116917206910206; AS3=0.009677304206926939; Z33=0.0024124262379363716; Z22=0.0006605395444401642; Cw=2.2159185751016566E-06"),
            ("DA-FU", "I/Wide Flange", "t3=0.4; t2=0.25; tf=0.02; tw=0.01; t2b=0.15; tfb=0.014; FilletRadius=0.018", "Area=0.011084000000000004; TorsConst=9.315333333333334E-07; I33=0.0002845505712100036; I22=3.0043005607385917E-05; AS2=0.004037528901722924; AS3=0.007322115851757042; S33Top=0.0018728391589402712; S33Bot=0.0011470825500379258; S22Left=0.00024034404485908742; Z33=0.001546508893807368; Z22=0.00040344310676991406; R33=0.1602254397912444; R22=0.052062309647519164; CGOffset2=0.04806459761818846; EccV3=0.09163171926853844; Cw=5.017268393849896E-07"),
            ("CPM-YI0", "I/Wide Flange", "t3=0.4101; t2=0.0921; tf=0.0192; tw=0.023; t2b=0.0921; tfb=0.0192; FilletRadius=0.0086", "Area=0.0121597; TorsConst=2.0199424232E-06; I33=0.00023613752760646056; I22=2.890733301660101E-06; AS2=0.008629049077518911; AS3=0.006664479167822373; Z33=0.0014992516630638474; Z22=0.00013159420943615314; Cw=9.549930663759232E-08"),
            ("CPM-YI1", "I/Wide Flange", "t3=0.2445; t2=0.3054; tf=0.0339; tw=0.0111; t2b=0.3054; tfb=0.0339; FilletRadius=0.0145", "Area=0.022877740000000004; TorsConst=8.0279010846E-06; I33=0.0002381919373270485; I22=0.00016097637571336435; AS2=0.0029423367277063715; AS3=0.018508549597557194; Z33=0.002284829627118925; Z22=0.0015882658673810745; Cw=1.7844824797136455E-06"),
            ("CPM-YI10", "I/Wide Flange", "t3=0.5284; t2=0.2626; tf=0.0238; tw=0.0193; t2b=0.2626; tfb=0.0238; FilletRadius=0.0171", "Area=0.02207161000000001; TorsConst=3.569320738866667E-06; I33=0.000991346835149684; I22=7.217844860155288E-05; AS2=0.010147992023482773; AS3=0.01254376117341807; Z33=0.004338153363833148; Z22=0.0008694244346668555; Cw=4.572401651786432E-06"),
            ("CPM-YI11", "I/Wide Flange", "t3=0.6594; t2=0.1324; tf=0.0229; tw=0.0067; t2b=0.1324; tfb=0.0229; FilletRadius=0.0237", "Area=0.01070220434299884; TorsConst=1.1238053122333332E-06; I33=0.0007912680523840911; I22=8.928011116805359E-06; AS2=0.004347600881697547; AS3=0.006458153024296806; Z33=0.002719278821968032; Z22=0.00021231142501305542; Cw=8.971912138741618E-07"),
            ("CPM-YI12", "I/Wide Flange", "t3=0.5792; t2=0.1695; tf=0.0169; tw=0.0124; t2b=0.1695; tfb=0.0169; FilletRadius=0.0051", "Area=0.01251807; TorsConst=9.027943087333332E-07; I33=0.000622554733073185; I22=1.3804667808648406E-05; AS2=0.006997599463415671; AS3=0.005653873725992637; Z33=0.0025399266189094424; Z22=0.0002639294195905582; Cw=1.0842282967600544E-06"),
            ("CPM-YT0", "Trapezoidal", "t3=0.4853; t2=0.3668; t2b=0.3583", "Area=0.175945515; TorsConst=0.004193327304124437; AS2=0.14748128722607362; AS3=0.14664717104949004"),
            ("CPM-YT1", "Trapezoidal", "t3=1.4083; t2=0.3498; t2b=0.1242", "Area=0.33376710000000004; TorsConst=0.006257894650846649; AS2=0.33376710000000004; AS3=0.27971087083364476"),
            ("CPM-YT10", "Trapezoidal", "t3=0.2182; t2=0.8359; t2b=1.0819", "Area=0.20923198; TorsConst=0.0027986434835153796; AS2=0.1631710104273376; AS3=0.17676576884882297"),
            ("CPM-YT11", "Trapezoidal", "t3=0.5798; t2=1.1918; t2b=0.9872", "Area=0.6316921; TorsConst=0.04700719638261921; AS2=0.5511012148566037; AS3=0.5307761768773516"),
            ("CPM-YT12", "Trapezoidal", "t3=1.119; t2=0.5363; t2b=0.8887", "Area=0.7972875; TorsConst=0.08077635216567505; AS2=0.5821944912026575; AS3=0.6848339425500631"),
            ("CPM-YT13", "Trapezoidal", "t3=0.739; t2=0.8931; t2b=0.4936", "Area=0.51238565; TorsConst=0.03582557477356787; AS2=0.48813660838374395; AS3=0.4410679527795756"),
            ("FSEC2", "Trapezoidal", "t3=0.4572; t2=0.4064; t2b=0.3048", "Area=0.16258032; TorsConst=0.003595054158162638; AS2=0.14514389536013514; AS3=0.13768419774862858"),
    ];

    static Dictionary<string, string> Row(string text) => text.Split("; ").Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]);

    // How near each value is: 1e-9 but for what the save says is not proven, and an I's shear areas (0.07%, SdbSave.FilletI).
    static double Gap(string name, string shape, string key) => (shape, key) switch
    {
        ("I/Wide Flange", "AS2") when name == "DA-FU" => 3.2e-3,
        ("I/Wide Flange", "AS2" or "AS3") => 7e-4,
        ("Trapezoidal", "AS2" or "AS3") => 1e-4, ("Trapezoidal", "TorsConst") => 7e-3,
        _ => 1e-9,
    };

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sdb section values: I sections with a fillet radius and trapezoids are worked out as SAP2000 26.3 saved them", () =>
        {
            var field = new Dictionary<string, string> { ["TorsConst"] = "J", ["AS2"] = "As2", ["AS3"] = "As3", ["CGOffset2"] = "23", ["EccV3"] = "25" };
            var wrong = new List<string>();
            foreach (var (name, shape, sizes, values) in Saved)
            {
                var row = Row(sizes);
                double V(string k) => double.Parse(row[k], CultureInfo.InvariantCulture);
                Dictionary<string, double> made;
                if (shape == "Trapezoidal") { var (j, a2, a3) = SdbSave.SapTrapezoid(V("t3"), V("t2"), V("t2b")); made = new() { ["J"] = j, ["As2"] = a2, ["As3"] = a3 }; }
                else made = SdbSave.ShapedFields(1, row) ?? throw new Exception(name + " is refused");
                foreach (var (key, text) in Row(values))
                {
                    if (shape == "Trapezoidal" && key == "Area") continue;
                    double want = double.Parse(text, CultureInfo.InvariantCulture), got = made.GetValueOrDefault(field.GetValueOrDefault(key, key));
                    if (!(Math.Abs(got - want) <= Gap(name, shape, key) * Math.Abs(want))) wrong.Add($"{name} {key}: {got:R}, SAP2000 {want:R}");
                }
            }
            if (wrong.Count > 0) throw new Exception(string.Join("; ", wrong));
        });
        yield return ("sdb section values: what no save shows of a fillet I or a trapezoid is said", () =>
        {
            static string? I(string sizes) => SdbSave.ShapeUnproven("I/Wide Flange", Row(sizes));
            void Says(string? said, string? words) { if (words is null ? said is not null : said?.Contains(words) != true) throw new Exception($"said '{said}', not '{words}'"); }
            Says(I("t3=0.3; t2=0.15; tf=0.0107; tw=0.0071; FilletRadius=0.015"), null);
            Says(I("t3=0.4; t2=0.2; tf=0.016; tw=0.01; FilletRadius=0.012"), "about 1%");
            Says(I("t3=0.4; t2=0.25; tf=0.02; tw=0.01; t2b=0.15; tfb=0.014; FilletRadius=0.018"), "two sizes");
            Says(SdbSave.SapTrapezoidUnproven(0.6, 0.3, 0.4), "its shear areas, within about 0.01%");
            if (SdbSave.SapTrapezoidUnproven(0.6, 0.3, 0.4).Contains("torsion")) throw new Exception("the torsion constant SAP2000 gives is said to be not proven");
            Says(SdbSave.SapTrapezoidUnproven(0.6, 0.3, 0.7), "torsion constant, within about 0.7%");
            Says(SdbSave.SapTrapezoidUnproven(0.6, 0.05, 0.7), "not seen from SAP2000");
        });
    }
}
