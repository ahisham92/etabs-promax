using System.Globalization;
using CsiProMax.ProgramFiles;

/// <summary>The values the .SDB writer works out for a steel I with two flange sizes or a fillet radius and for a trapezoid are SAP2000 26.3's own, or
/// within the gap the save names: its saves DA (SAPSAVES26, 2026-12-23) and FSEC2 (P1, 2026-12-14), and its API's sections of
/// many sizes (pc-captures/tonight/sweep2/sap-sweep2.csv, 2026-12-15). All in metres.</summary>
static class SdbShapeValuesTests
{
    static readonly (string Name, string Shape, string Sizes, string Values)[] Saved =
    [
            ("DA-UI0", "I/Wide Flange", "t3=0.2434; t2=0.3772; tf=0.0242; tw=0.0118; t2b=0.1307; tfb=0.0202", "Area=0.014116579999999998; TorsConst=2.1389758770186667E-06; I33=0.00011600354258092162; I22=0.00011201597126651667; AS2=0.00287212; AS3=0.009806983333333331; S33Top=0.001610407793518022; S33Bot=0.0006769330086829602; S22Left=0.0005939341000345529; S22Right=0.0005939341000345529; Z33=0.0008847916706762991; Z22=0.0009539867964999998; R33=0.09065064097097895; R22=0.08907897838432519; CGOffset2=0.04966635544869932; EccV3=0.052510161672764843; Cw=1.777223331190005E-07"),
            ("DA-UI1", "I/Wide Flange", "t3=0.5244; t2=0.2452; tf=0.0356; tw=0.0108; t2b=0.1956; tfb=0.0122", "Area=0.01626272; TorsConst=3.661353860058667E-06; I33=0.0006455642525844284; I22=5.139339046826666E-05; AS2=0.00566352; AS3=0.009262866666666668; S33Top=0.0037467704842094655; S33Bot=0.001833462503547817; S22Left=0.00041919568081783573; S22Right=0.00041919568081783573; Z33=0.002532394576783034; Z22=0.00066568376; R33=0.1992384454708577; R22=0.05621562485729679; CGOffset2=0.0899011481474194; EccV3=0.08033283751201203; Cw=1.6234509515809404E-06"),
            ("DA-UI2", "I/Wide Flange", "t3=0.2815; t2=0.2975; tf=0.0239; tw=0.005; t2b=0.3284; tfb=0.0106", "Area=0.01182629; TorsConst=1.4231820858896668E-06; I33=0.00017244521637237533; I22=8.372921902374167E-05; AS2=0.0014075; AS3=0.008826075000000001; S33Top=0.0016601036875380627; S33Bot=0.0009708450629845927; S22Left=0.0005099221621421539; S22Right=0.0005099221621421539; Z33=0.0011109393698158824; Z22=0.00081616197775; R33=0.12075394100396465; R22=0.0841422765300433; CGOffset2=0.036873827886852076; EccV3=-0.006812064273340926; Cw=1.3682892876346942E-06"),
            ("DA-UI3", "I/Wide Flange", "t3=0.7765; t2=0.3123; tf=0.0353; tw=0.0098; t2b=0.1399; tfb=0.0109", "Area=0.01970604; TorsConst=4.5375765755819995E-06; I33=0.0014662370019764203; I22=9.214469818265E-05; AS2=0.0076097; AS3=0.010457583333333334; S33Top=0.006820420400085877; S33Bot=0.0026111812631722125; S22Left=0.0005901037347592059; S22Right=0.0005901037347592059; Z33=0.003925494070743515; Z22=0.0009315818645000001; R33=0.2727736453050794; R22=0.06838100760862766; CGOffset2=0.17327248894247652; EccV3=0.176979418179091; Cw=1.373595119877163E-06"),
            ("DA-UI4", "I/Wide Flange", "t3=0.4636; t2=0.1366; tf=0.0182; tw=0.0087; t2b=0.2027; tfb=0.0227", "Area=0.0107649; TorsConst=1.077612510462E-06; I33=0.00038294137672358606; I22=1.964356592745E-05; AS2=0.00403332; AS3=0.0059061750000000005; S33Top=0.0013984770399463951; S33Bot=0.00201789637457177; S22Left=0.00019381910140552544; S22Right=0.00019381910140552544; Z33=0.0018328295798505747; Z22=0.0003260699095; R33=0.18860845053059277; R22=0.0427174347249683; CGOffset2=-0.04202743211734428; EccV3=-0.09110818335099419; Cw=6.09596420121491E-07"),
            ("DA-UI5", "I/Wide Flange", "t3=0.5269; t2=0.1654; tf=0.0219; tw=0.0239; t2b=0.1567; tfb=0.0233", "Area=0.018786; TorsConst=3.253133274257001E-06; I33=0.0006853599068785091; I22=1.627695668265E-05; AS2=0.01259291; AS3=0.006061141666666666; S33Top=0.0026032315576127417; S33Bot=0.002599730804497813; S22Left=0.00019681930692442567; S22Right=0.00019681930692442567; Z33=0.0032203901044476997; Z22=0.0003616006495; R33=0.19100387954544565; R22=0.029435366314877504; CGOffset2=0.00017725928883211006; EccV3=0.012786618910859304; Cw=9.975378113203885E-07"),
            ("DA-UI6", "I/Wide Flange", "t3=0.4545; t2=0.1656; tf=0.016; tw=0.0245; t2b=0.1663; tfb=0.0281", "Area=0.01737743; TorsConst=3.2474969697006667E-06; I33=0.00047440160773353944; I22=1.732768311639167E-05; AS2=0.011135250000000001; AS3=0.006102191666666666; S33Top=0.0019155980233782754; S33Bot=0.0022934788791441926; S22Left=0.00020839065684175186; S22Right=0.00020839065684175186; Z33=0.0025793007727561226; Z22=0.00036556031225; R33=0.16522672786127554; R22=0.031577480431129984; CGOffset2=-0.020401961394751755; EccV3=-0.037162978432669636; Cw=7.248450223753218E-07"),
            ("DA-UI7", "I/Wide Flange", "t3=0.436; t2=0.2316; tf=0.0306; tw=0.0186; t2b=0.2236; tfb=0.008", "Area=0.016267399999999998; TorsConst=2.892430528714666E-06; I33=0.0004140251581343545; I22=3.934384191666666E-05; AS2=0.0081096; AS3=0.007396466666666666; S33Top=0.0026144658839870327; S33Bot=0.0014912268107510516; S22Left=0.00033975683865860673; S22Right=0.00033975683865860673; Z33=0.002236266975591398; Z22=0.0005447000300000001; R33=0.15953438152240373; R22=0.049178956602080055; CGOffset2=0.05964063464352018; EccV3=0.0636942653641619; Cw=1.0476323818616866E-06"),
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
            ("DC-Z1", "Trapezoidal", "t3=0.6; t2=0.5; t2b=0.3", "Area=0.24; TorsConst=0.007434118435912958; AS2=0.22488818041370978; AS3=0.20619446852925508; I33=0.007049999999999999; Z33=0.035443226187000014"),
            // Two of SAP2000 26.3's own pairs back to back (2026-12-31); 23, 25 and 40 are the fields of the angle pair's centre and shear centre.
            ("C-DBLANGLE", "Double Angle", "t3=0.1016; t2=0.2159; tf=0.00635; tw=0.00635; dis=0.0127", "Area=0.002499995; TorsConst=3.2805323166104175E-08; I33=2.530125169209711E-06; I22=5.438106932904168E-06; AS2=0.00129032; AS3=0.00129032; Z33=6.169953637890624E-05; Z22=8.526394237499999E-05; CGOffset2=0.023044354838709674; EccV3=0.024560363959377315; 40=0.027755645161290324; Cw=2.7126573351019945E-11"),
            ("S-2C", "Double Channel", "t3=0.3; t2=0.22; tf=0.014; tw=0.01; dis=0.02", "Area=0.01104; TorsConst=5.1073056E-07; I33=0.00014814528; I22=2.6096E-05; AS2=0.006; AS3=0.0056; Z33=0.00117072; Z22=0.0004176; Cw=1.470272357909898E-07; Notional=0.01126530612244898"),
            ("FSEC2", "Trapezoidal", "t3=0.4572; t2=0.4064; t2b=0.3048", "Area=0.16258032; TorsConst=0.003595054158162638; AS2=0.14514389536013514; AS3=0.13768419774862858"),
    ];

    static Dictionary<string, string> Row(string text) => text.Split("; ").Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]);

    // How near each value is: 1e-9 but for what the save says is not proven, and an I's shear areas (0.07%, SdbSave.FilletI).
    static double Gap(string name, string shape, string key) => (shape, key) switch
    {
        ("I/Wide Flange", _) when name.StartsWith("DA-UI", StringComparison.Ordinal) => 1e-12,
        ("I/Wide Flange", "AS2") when name == "DA-FU" => 3.2e-3,
        ("I/Wide Flange", "AS2" or "AS3") => 7e-4,
        ("Trapezoidal", "AS2" or "AS3") => 1e-4, ("Trapezoidal", "TorsConst") => 7e-3,
        _ => 1e-9,
    };

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sdb section values: I sections with two flange sizes or a fillet radius and trapezoids are worked out as SAP2000 26.3 saved them", () =>
        {
            var field = new Dictionary<string, string> { ["TorsConst"] = "J", ["AS2"] = "As2", ["AS3"] = "As3", ["CGOffset2"] = "23", ["EccV3"] = "25" };
            var wrong = new List<string>();
            foreach (var (name, shape, sizes, values) in Saved)
            {
                var row = Row(sizes);
                double V(string k) => double.Parse(row[k], CultureInfo.InvariantCulture);
                Dictionary<string, double> made;
                if (shape == "Trapezoidal") { var (j, a2, a3) = SdbSave.SapTrapezoid(V("t3"), V("t2"), V("t2b")); var p = CsiProMax.S2k.S2kWriter.Trapezoid(V("t3"), V("t2"), V("t2b")); made = new() { ["Area"] = p.A, ["I33"] = p.I33, ["Z33"] = p.Z33, ["J"] = j, ["As2"] = a2, ["As3"] = a3 }; }
                else made = SdbSave.ShapedFields(shape switch { "Double Angle" => 5, "Double Channel" => 11, _ => 1 }, row) ?? throw new Exception(name + " is refused");
                foreach (var (key, text) in Row(values))
                {
                    double want = double.Parse(text, CultureInfo.InvariantCulture), got = made.GetValueOrDefault(field.GetValueOrDefault(key, key));
                    if (!(Math.Abs(got - want) <= Gap(name, shape, key) * Math.Abs(want))) wrong.Add($"{name} {key}: {got:R}, SAP2000 {want:R}");
                }
            }
            if (wrong.Count > 0) throw new Exception(string.Join("; ", wrong));
        });
        yield return ("sdb section values: a channel or a pair of angles given another size gets every value of the new size, as a new section of that size has", () =>
        {
            foreach (var (shape, code, sizes, other) in new[] { ("Channel", 2L, "t3=0.3; t2=0.1; tf=0.014; tw=0.01", "t3=0.33; t2=0.1; tf=0.014; tw=0.01"), ("Double Angle", 5L, "t3=0.1; t2=0.21; tf=0.006; tw=0.006; dis=0.01", "t3=0.1; t2=0.22; tf=0.006; tw=0.006; dis=0.02") })
            {
                static Dictionary<string, List<Dictionary<string, string>>> Of(Dictionary<string, string> r) => new() { ["FRAME SECTION PROPERTIES 01 - GENERAL"] = [r] };
                Dictionary<string, string> Section(string s) => new(Row(s + $"; SectionName=A; Material=S; Shape={shape}; Area=1; TorsConst=1; I33=1; AS2=1; Cw=1"), StringComparer.OrdinalIgnoreCase);
                var now = Section(other);
                var steps = SdbSave.Resized(Of(Section(sizes)), Of(now));
                var f = SdbSave.ShapedFields(code, now)!;
                if (steps.Count != 1 || steps[0].Refusal is not null) throw new Exception($"{shape}: {steps.Count} steps");
                foreach (var (k, field) in new[] { ("Area", "Area"), ("TorsConst", "J"), ("I33", "I33"), ("AS2", "As2"), ("Cw", "Cw") })
                    if (Math.Abs(double.Parse(now[k], CultureInfo.InvariantCulture) / f[field] - 1) > 1e-9) throw new Exception($"{shape} {k}: {now[k]}, not {f[field]:R}");
                if (SdbSave.Resized(Of(Section(sizes)), Of(Section(sizes))).Count != 0) throw new Exception(shape + ": a section left alone is changed");
            }
        });
        yield return ("sdb section values: what no save shows of a fillet I or a trapezoid is said", () =>
        {
            static string? I(string sizes) => SdbSave.ShapeUnproven("I/Wide Flange", Row(sizes));
            void Says(string? said, string? words) { if (words is null ? said is not null : said?.Contains(words) != true) throw new Exception($"said '{said}', not '{words}'"); }
            Says(I("t3=0.3; t2=0.15; tf=0.0107; tw=0.0071; FilletRadius=0.015"), null);
            Says(I("t3=0.4; t2=0.2; tf=0.016; tw=0.01; FilletRadius=0.012"), "about 1.7%");
            Says(I("t3=0.4; t2=0.25; tf=0.02; tw=0.01; t2b=0.15; tfb=0.014; FilletRadius=0.018"), "two sizes");
            Says(SdbSave.SapTrapezoidUnproven(0.6, 0.3, 0.4), "its shear areas, within about 0.01%");
            if (SdbSave.SapTrapezoidUnproven(0.6, 0.3, 0.4).Contains("torsion")) throw new Exception("the torsion constant SAP2000 gives is said to be not proven");
            Says(SdbSave.SapTrapezoidUnproven(0.6, 0.3, 0.7), "torsion constant, within about 0.7%");
            Says(SdbSave.SapTrapezoidUnproven(0.6, 0.05, 0.7), "not seen from SAP2000");
        });
    }
}
