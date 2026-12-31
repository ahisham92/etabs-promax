using CsiProMax.ProgramFiles;
/// <summary>The values ETABS 23.2 works out itself for a new steel I, steel angle, steel pipe and concrete trapezoid, as the
/// Engine now works them out too (Ahmed 2026-12-22: "it should be matched"; from 2026-12-14 until then they were refused
/// by name). The numbers are ETABS's own for sections made in it (SWEEP2 and SWEEP3 of 2026-12-15 and 16, SWEEP5 to SWEEP9
/// of 2026-12-22, N mm), copied in full, so the tests run without the files. Sizes outside what ETABS was seen to follow
/// stay refused by name, never written with approximate values.</summary>
static class EdbExactRefusalTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    // Name, sizes, then ETABS's As2, As3, J, I22, I33, Z22, Z33.
    // Steel I: depth, top flange width and thickness, web, bottom flange width and thickness.
    static readonly (string Name, double D, double B, double Tf, double Tw, double Bb, double Tfb, double As2, double As3, double J, double I22, double I33, double Z22, double Z33)[] SteelI =
    [
        ("SWEEP2 PI01", 150, 75, 5, 3, 75, 5, 447.9048362762438, 673.1459511269542, 7412.551614715066, 351877.5, 4629750.000000002, 14377.500000000005, 69075.0),
        ("SWEEP2 PI02", 150, 150, 10, 7, 150, 10, 1064.8863964487605, 2792.247822045437, 113967.43917323113, 5628715.833333332, 16006583.33333332, 114092.50000000004, 239575.0),
        ("SWEEP2 PI07", 300, 150, 10.7, 7.1, 150, 10.7, 2107.7614774983845, 3054.532430201558, 154416.0769936369, 6027059.500383325, 79989869.46313334, 123886.05649999992, 602098.3789999994),
        ("SWEEP2 PI10", 400, 180, 13.5, 8.6, 180, 13.5, 3408.878923411211, 4636.668367507492, 369706.15987677476, 13141770.740666673, 218764745.51666665, 225596.77000000005, 1238322.35),
        ("SWEEP2 PI12", 450, 190, 14.6, 9.4, 190, 14.6, 4191.753028660734, 5316.7212458720705, 505257.5867733115, 16719359.14560005, 321404387.9744003, 272825.4720000003, 1623920.3040000012),
        ("SWEEP2 PI13", 500, 200, 16, 10.2, 200, 16, 5050.939599561276, 6150.2404541611795, 702694.4577383285, 21374720.445333347, 462073880.5333332, 332172.6799999998, 2107311.199999999),
        ("SWEEP2 PI15", 600, 220, 19, 12, 220, 19, 7117.859584258373, 8070.094187890143, 1311004.6952809629, 33799594.666666746, 883258314.666667, 480032.0000000002, 3376112.0),
        ("SWEEP2 PI18", 800, 300, 25, 15, 300, 25, 11895.676494613008, 14400.919046271936, 3902395.999986263, 112710937.5, 2780468749.999999, 1167187.5, 7921875.0),
        ("SWEEP2 PI20", 900, 400, 40, 25, 400, 40, 22450.70972037983, 30848.04836219805, 20926870.822851483, 427734374.9999988, 7069749999.999996, 3328124.9999999986, 17962499.999999996),
        ("SWEEP3 TW07", 300, 200, 10, 16, 200, 10, 4680.608908246579, 3923.7759511217514, 529202.9835681092, 13428906.666666687, 113402666.66666663, 217919.9999999999, 893600.0),
        ("SWEEP3 FW03", 300, 250, 10, 5, 250, 10, 1508.9999803696728, 4460.4340425380715, 176174.19436623514, 26044583.3333333, 114313333.33333328, 314250.0, 823000.0),
        ("SWEEP5 T40", 420, 1000, 10, 80, 1000, 10, 32605.98992335113, 19803.103784928397, 63853293.764733404, 1683733333.333334, 1267333333.333333, 5640000.0, 7299999.999999999),
        ("SWEEP5 T07", 420, 1000, 10, 14, 1000, 10, 6011.046986868277, 17837.631398025558, 1044381.4741103605, 1666758133.333332, 915333333.3333333, 5019599.999999997, 4660000.0),
        ("SWEEP5 U05", 40, 1000, 10, 20, 1000, 10, 994.2174468849404, 17094.680911618492, 743178.6136212214, 1666680000.0000029, 4680000.0, 5002000.0, 302000.0),
        ("SWEEP2 PI22", 300, 150, 10, 7, 250, 15, 2101.2449400787164, 5075.121742833073, 355691.6364050416, 22351610.416666687, 106339747.56823464, 293993.74999999977, 712706.8750126477),
        ("SWEEP2 PI24", 500, 150, 10, 8, 350, 25, 3940.9194822996324, 9733.221171761532, 1885396.9306883404, 92155256.66666669, 448610552.9855645, 829315.0, 1670374.357142861),
        ("SWEEP2 PI25", 600, 300, 25, 12, 200, 15, 7150.975814063854, 10063.271520740982, 2060178.0355293765, 66330639.99999994, 962786742.5958185, 732660.0000000003, 3575175.0001513707),
        ("SWEEP2 PI27", 800, 400, 40, 20, 150, 10, 14972.068542122575, 17467.179399257373, 10258606.571135709, 216645833.33333325, 2400963141.0256443, 1731250.000000001, 7074375.000006344),
        ("SWEEP2 PI30", 900, 350, 30, 25, 250, 12, 21324.999468655256, 13971.94949134838, 7806659.380968283, 123929687.5, 3631874757.296137, 1240312.4999999993, 10005525.002028733),
        ("SWEEP6 M09", 420, 1000, 10, 10, 900, 10, 4307.546730190631, 17092.922514885253, 771012.0930481679, 1440866666.666666, 850139492.7536232, 4535000.0, 4270000.01141307),
    ];

    // Angle: upright leg, flat leg, the flat leg's thickness, the upright leg's.
    static readonly (string Name, double D, double B, double Tf, double Tw, double As2, double As3, double J, double I22, double I33, double Z22, double Z33)[] Angles =
    [
        ("SWEEP2 AN02", 30, 30, 4, 4, 109.48902802668707, 109.49063498438713, 1163.402307258723, 18554.38095238096, 18554.380952380954, 1589.8666666718495, 1589.866666671849),
        ("SWEEP2 AN04", 50, 50, 6, 6, 269.8181108361583, 269.81411985892, 6610.239170126927, 131257.95744680858, 131257.95744680852, 6701.52000044513, 6701.52000044513),
        ("SWEEP2 AN06", 100, 100, 10, 10, 891.5072880171888, 891.496470673448, 62159.600644543905, 1800043.8596491225, 1800043.8596491225, 45475.00000027446, 45475.00000027445),
        ("SWEEP2 AN07", 150, 150, 15, 15, 2005.8913980386749, 2005.8670590152574, 314682.9782630033, 9112722.039473685, 9112722.039473685, 153478.1250009263, 153478.12500092632),
        ("SWEEP2 AN09", 250, 250, 35, 35, 7948.455416676733, 7948.3174304252825, 6461955.284543241, 93094201.94892476, 93094201.94892472, 960561.875000009, 960561.8750000092),
        ("SWEEP2 AN12", 75, 50, 6, 6, 398.16897683506784, 271.47984849066967, 8416.447523095934, 147933.59663865552, 409771.0966386555, 7042.680000125401, 14641.50001196166),
        ("SWEEP2 AN13", 100, 65, 7, 7, 623.6974220329047, 415.65838032986187, 17786.133577104563, 388089.8059071728, 1140607.3059071724, 14007.910000000005, 30492.00001815256),
        ("SWEEP2 AN14", 125, 75, 8, 8, 892.0042431347522, 549.1383868907078, 32293.99951425427, 696564.65625, 2499164.656249999, 21525.40800000245, 53628.00000876606),
        ("SWEEP5 A03", 100, 100, 3, 3, 264.94509400189713, 264.94283344889277, 1765.8822604284267, 597682.5901015229, 597682.5901015229, 14563.297500061908, 14563.29750006191),
        ("SWEEP5 A08", 100, 100, 8, 8, 707.7759040563585, 707.769224943591, 32294.81947066356, 1481725.3333333326, 1481725.3333333333, 37045.7600001031, 37045.7600001031),
        ("SWEEP5 A15", 100, 100, 15, 15, 1384.8476311603506, 1384.784585942766, 201905.2251085689, 2518754.222972974, 2518754.222972974, 65310.93751568739, 65310.93751568739),
        ("SWEEP5 A24", 100, 100, 24, 24, 2327.8745271701837, 2327.812913822182, 768492.5842571282, 3584061.0909090918, 3584061.0909090918, 97282.56000000292, 97282.5600000029),
        ("SWEEP9 AO21", 200, 300, 100, 63, 23318.631131379774, 26700.31904816405, 90728989.26440062, 300196266.32231414, 82316115.70247933, 2897325.0018087416, 1346924.9999999998),
        ("SWEEP9 AO80", 200, 300, 100, 240, 44687.73762049713, 46849.106749008584, 359755346.756135, 352200000.00000024, 178333333.33333325, 3735000.0, 2670000.0),
        ("SWEEP9 AP50", 200, 300, 40, 150, 26533.570304893226, 22858.977698785748, 126639950.17918406, 180000000.0, 132799999.99999994, 1980000.0, 1920000.0006315522),
        ("SWEEP8 AD03", 200, 300, 199, 100.5, 49835.58744397241, 49809.337658027995, 466537626.04563653, 448832890.3185036, 198018294.38410544, 4487512.1862598965, 2980116.5832186756),
        ("SWEEP9 AH52", 200, 300, 100, 157.5, 36058.31386671318, 36504.39408275245, 200483942.73699203, 309988274.84631157, 141403688.5245902, 3123984.375, 2118281.25),
        ("SWEEP9 AH97", 200, 300, 100, 292.5, 49370.54297343013, 49189.98945860956, 459945589.7544399, 433751626.78006315, 197476265.82278478, 4389609.375, 2962031.25),
        // The inner corner on a slice line that the running sum puts just short of it.
        // XA010: ETABS leaves one cell out of the torsion mesh (EdbEdits.MeshTorsion).
        ("SWEEP13 XA010", 45, 60, 9, 9, 388.5865101459431, 492.7855557204417, 22171.212238760352, 295862.625, 141152.625, 13446.000039342218, 8067.60000001508),
        ("SWEEP13 XA022", 60, 60, 6, 6, 320.9426236861892, 320.97108982435594, 8055.8842435328725, 233285.68421052632, 233285.68421052632, 9822.600000059281, 9822.600000059281),
        ("SWEEP13 XA024", 60, 60, 12, 12, 678.3157065372194, 678.4025416275701, 59594.60809822395, 407232.00000000006, 407232.00000000006, 18057.600000004648, 18057.600000004648),
        ("SWEEP13 XA051", 65, 60, 9, 9, 530.8986557594573, 500.1136132776108, 27383.847319493318, 334915.448275862, 410710.448275862, 14275.938461561169, 16536.600001651765),
    ];

    // Trapezoid: depth, top width, bottom width.
    static readonly (string Name, double D, double B, double Bb, double As2, double As3, double J, double I22, double I33, double Z22, double Z33)[] Trapezoids =
    [
        ("SWEEP5 Z01", 600, 300, 50, 87198.59909441651, 101149.5155011455, 993806800.3130652, 404687500.0, 2614285714.2857113, 5375000.0, 13885675.814343087),
        ("SWEEP5 Z04", 600, 300, 200, 124923.8752136311, 129509.0664612556, 2314001973.3318133, 812500000.0, 4440000000.0, 9500000.0, 22276477.939766888),
        ("SWEEP6 Y04", 600, 300, 75, 93426.79990169025, 107328.18001184844, 1145317254.3508759, 448242187.5, 2970000000.0, 5906250.0, 15436908.893816045),
        ("SWEEP6 Y08", 600, 300, 220, 129952.32307104491, 132967.5713592398, 2562237290.3035073, 899600000.0, 4643076923.076925, 10220000.0, 23262079.8695698),
        ("SWEEP6 Y12", 600, 300, 260, 139988.70134275063, 140765.1668525701, 3107416522.091241, 1103200000.0, 5031428571.42857, 11780000.0, 25167884.42374383),
        ("SWEEP5 Z15", 200, 300, 200, 41641.29173787718, 43169.68882041836, 337382104.94616395, 270833333.33333325, 164444444.44444478, 3166666.6666666665, 2475164.215529653),
        ("SWEEP5 Z18", 1000, 300, 200, 208206.45868938547, 215848.4441020928, 4455270244.205681, 1354166666.666667, 20555555555.555573, 15833333.333333334, 61879105.388241336),
        ("SWEEP5 Z10", 600, 300, 350, 162484.8065776721, 163249.60450515078, 4540927993.306992, 1726562500.0, 5838461538.461538, 15875000.0, 29206773.347718026),
        ("SWEEP5 Z11", 600, 300, 400, 174944.46744493567, 178122.66879837695, 5444689158.149844, 2187500000.0, 6257142857.142857, 18500000.0, 31339828.263019007),
        ("SWEEP6 Y33", 600, 300, 360, 164978.51393001224, 166028.55254499824, 4716375251.824294, 1811700000.0, 5923636363.63636, 16380000.000000004, 29638720.62857882),
        ("SWEEP6 Y36", 600, 300, 390, 172454.2005095362, 175004.50491900393, 5259204730.529774, 2088112500.0, 6174782608.695652, 17954999.999999996, 30918306.91458789),
        ("SWEEP6 Y38", 600, 300, 450, 187385.8128204466, 193929.8971551192, 6412231488.760462, 2742187500.0, 6660000000.0, 21375000.0, 33414716.909646887),
        ("SWEEP6 Y42", 600, 300, 700, 249472.39270771533, 275072.6439185384, 11857674138.200047, 7250000000.0, 8520000000.0, 39500000.0, 43245330.89125662),
        ("SWEEP6 Y43", 600, 300, 750, 261884.01179485227, 291137.83102222456, 13011941121.470972, 8564062500.0, 8871428571.428566, 43875000.00000001, 45142579.93285813),
        ("SWEEP6 Y46", 600, 300, 1200, 373707.1996067611, 429287.0248994365, 23677758935.221954, 28687500000.0, 11880000000.0, 94500000.0, 61747635.619205564),
        ("SWEEP8 ZH21", 600, 177, 300, 119132.76783307981, 125627.68359036368, 2048612272.8968124, 723424162.5, 4197849056.603775, 8721450.0, 21112042.792023584),
        ("SWEEP8 ZH23", 600, 99, 300, 99458.21611284307, 112466.87501734987, 1318262605.0178463, 497757487.5, 3287233082.706766, 6475049.999999998, 16859976.64781327),
    ];

    // Pipe: diameter, wall, then the .EDB's fields 34 and 50 (the drawn outline's area and inertia).
    static readonly (string Name, double D, double T, double Area, double Inertia)[] Pipes =
    [
        ("SWEEP5 P01", 50.0, 2.5, 368.81713927109195, 103121.38250840391),
        ("SWEEP5 P02", 90.0, 4.5, 1194.9675312383388, 1082527.025020224),
        ("SWEEP5 P03", 96.0, 4.8, 1359.6075022089497, 1401372.6639353062),
        ("SWEEP8 PT04", 101.04, 45.52, 7849.2685397263895, 4999979.376860427),
        ("SWEEP8 PT05", 101.12, 45.56, 7875.310821516384, 5032852.95188934),
        ("SWEEP8 PT18", 109.0, 49.5, 9163.109860520783, 6794894.601251211),
        ("SWEEP8 PT19", 109.2, 49.6, 9209.54139109413, 6863321.183929736),
        ("SWEEP8 PT40", 117.2, 53.6, 10620.146095630003, 9106713.938780531),
        ("SWEEP8 PT41", 117.4, 53.7, 10668.342795476921, 9188928.485103562),
        ("SWEEP8 PT66", 125.2, 57.6, 12143.694549104286, 11885431.233258195),
        ("SWEEP8 PT67", 125.6, 57.8, 12232.834535750637, 12059420.875965465),
    ];

    // The plastic modulus about the axis ETABS's search stops at, for a leg w wide standing on a flat t thick and b wide.
    static double PlasticModulus(double d, double b, double t, double w)
    {
        double area = b * t + (d - t) * w, centroid = (b * t * t / 2 + w * (d * d - t * t) / 2) / area;
        double Below(double y) => y <= t ? b * y : b * t + w * (y - t);
        double Moment(double y) => y <= t ? b * y * y / 2 : b * t * t / 2 + w * (y * y - t * t) / 2;
        var p = EdbEdits.PlasticAxis(Below, area, d, centroid);
        return Moment(d) - 2 * Moment(p) - p * (area - 2 * Below(p));
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb sections: a steel I's, angle's and trapezoid's shear areas are ETABS's own to the last digits", () =>
        {
            var bad = new List<string>();
            void Same(string what, double ours, double theirs) { if (Math.Abs(ours / theirs - 1) > 1e-11) bad.Add($"{what}: {ours:R}, ETABS {theirs:R}"); }
            foreach (var s in SteelI)
            {
                var o = EdbEdits.IOutline(s.D, s.B, s.Tf, s.Tw, s.Bb, s.Tfb);
                Same(s.Name + " As2", EdbEdits.OutlineShearArea(o, false, s.I33), s.As2);
                Same(s.Name + " As3", EdbEdits.OutlineShearArea(o, true, s.I22), s.As3);
            }
            foreach (var s in Angles)
            {
                var o = EdbEdits.AngleOutline(s.D, s.B, s.Tf, s.Tw);
                Same(s.Name + " As2", EdbEdits.OutlineShearArea(o, false, s.I33), s.As2);
                Same(s.Name + " As3", EdbEdits.OutlineShearArea(o, true, s.I22), s.As3);
            }
            foreach (var s in Trapezoids)
            {
                var o = EdbEdits.TrapezoidOutline(s.D, s.B, s.Bb);
                Same(s.Name + " As2", EdbEdits.OutlineShearArea(o, false, s.I33), s.As2);
                Same(s.Name + " As3", EdbEdits.OutlineShearArea(o, true, s.I22), s.As3);
            }
            Check(bad.Count == 0, string.Join("; ", bad));
        });

        yield return ("edb sections: the plastic axis is where ETABS's own search stops (Z22, Z33 of angles and trapezoids)", () =>
        {
            var bad = new List<string>();
            void Same(string what, double ours, double theirs) { if (Math.Abs(ours / theirs - 1) > 1e-11) bad.Add($"{what}: {ours:R}, ETABS {theirs:R}"); }
            foreach (var s in Angles)
            {
                Same(s.Name + " Z33", PlasticModulus(s.D, s.B, s.Tf, s.Tw), s.Z33);
                Same(s.Name + " Z22", PlasticModulus(s.B, s.D, s.Tw, s.Tf), s.Z22);
            }
            foreach (var s in Trapezoids)
            {
                double slope = (s.B - s.Bb) / s.D, area = s.D * (s.B + s.Bb) / 2;
                double Below(double y) => s.Bb * y + slope * y * y / 2;
                double Moment(double y) => s.Bb * y * y / 2 + slope * y * y * y / 3;
                var p = EdbEdits.PlasticAxis(Below, area, s.D, s.D * (s.Bb + 2 * s.B) / (3 * (s.B + s.Bb)));
                Same(s.Name + " Z33", Moment(s.D) - 2 * Moment(p) - p * (area - 2 * Below(p)), s.Z33);
            }
            Check(bad.Count == 0, string.Join("; ", bad));
        });

        yield return ("edb sections: the torsion constant of steel I's, angles and trapezoids is ETABS's own", () =>
        {
            var bad = new List<string>();
            void Same(string what, double ours, double theirs) { if (Math.Abs(ours / theirs - 1) > 1e-8) bad.Add($"{what}: {ours:R}, ETABS {theirs:R}"); }
            foreach (var s in SteelI.Where(s => s.B == s.Bb && s.Tf == s.Tfb)) Same(s.Name, EdbEdits.IShapeTorsion(s.D, s.B, s.Tf, s.Tw), s.J);
            foreach (var s in Angles) Same(s.Name, EdbEdits.MeshTorsion([0, s.Tw, s.B], [0, s.Tf, s.D], EdbEdits.AngleOutline(s.D, s.B, s.Tf, s.Tw), s.B * s.Tf + (s.D - s.Tf) * s.Tw), s.J);
            foreach (var s in Trapezoids) Same(s.Name, EdbEdits.TrapezoidTorsion(s.D, s.B, s.Bb), s.J);
            Check(bad.Count == 0, string.Join("; ", bad));
        });

        yield return ("edb sections: a pipe is drawn with ETABS's own number of sides, one to every half inch from 24 to 32", () =>
        {
            foreach (var (name, d, t, area, inertia) in Pipes)
            {
                double r = d / 2, ri = r - t;
                int n = EdbEdits.PipeSides(r / 1000), m = EdbEdits.PipeSides(ri / 1000);
                static double Area(int n, double r) => n / 2.0 * Math.Sin(2 * Math.PI / n) * r * r;
                static double Inertia(int n, double r) => n / 24.0 * Math.Sin(2 * Math.PI / n) * (2 + Math.Cos(2 * Math.PI / n)) * r * r * r * r;
                double a = Area(n, r) - Area(m, ri), i = Inertia(n, r) - Inertia(m, ri);
                Check(Math.Abs(a / area - 1) < 1e-11 && Math.Abs(i / inertia - 1) < 1e-11, $"{name}: {a:R} {i:R}, ETABS {area:R} {inertia:R}");
            }
        });

        yield return ("edb sections: sizes ETABS was not seen to follow the rules on are named as not proven", () =>
        {
            Check(EdbEdits.SteelIUnknown(500, 200, 16, 10, 0.001) is null && EdbEdits.SteelIUnknown(0.5, 0.2, 0.016, 0.01, 1) is null, "a 500 x 200 x 16 x 10 I is refused");
            Check(EdbEdits.SteelIUnknown(420, 1000, 5, 20, 0.001)!.Contains("a flange thinner", StringComparison.Ordinal), "a 5 mm flange on 1000 mm");
            Check(EdbEdits.SteelIUnknown(300, 200, 10, 199, 0.001)!.Contains("almost as wide", StringComparison.Ordinal), "a web of 199 in 200");
            Check(EdbEdits.AngleUnknown(100, 100, 10, 10, 0.001) is null && EdbEdits.AngleUnknown(150, 90, 12, 12, 0.001) is null, "an ordinary angle is refused");
            Check(EdbEdits.AngleUnknown(100, 100, 10, 3.25, 0.001) is null && EdbEdits.AngleUnknown(100, 100, 10, 0.25, 0.001) is not null, "an angle of 10 and 3.25, and one of 10 and 0.25");
            Check(EdbEdits.AngleUnknown(20, 20, 3, 3, 0.001) is null && EdbEdits.AngleUnknown(10, 10, 1, 1, 0.001) is null && EdbEdits.AngleUnknown(9, 9, 1, 1, 0.001)!.Contains("under 10 mm", StringComparison.Ordinal), "an angle of 20 and of 10, which ETABS made, and of 9");
            Check(EdbEdits.TrapezoidUnknown(600, 400, 300, 0.001) is null && EdbEdits.TrapezoidUnknown(0.6, 0.3, 0.4, 1) is null, "an ordinary trapezoid is refused");
            // In metres only the sizes ETABS was seen to make, whatever the rules say.
            Check(EdbEdits.SteelIUnknown(0.5013, 0.2, 0.016, 0.01, 1)!.Contains("not in millimetres", StringComparison.Ordinal), "a metre size ETABS was not seen to make");
            Check(EdbEdits.AngleUnknown(0.1, 0.1, 0.01, 0.01, 1) is null && EdbEdits.AngleUnknown(4, 4, 0.5, 0.5, 0.0254) is not null, "angles in metres and in inches");
            Check(EdbEdits.PipeUnknown(60.3, 4, 0.001) is null && EdbEdits.PipeUnknown(0.3, 0.01, 1) is null && EdbEdits.PipeUnknown(0.0603, 0.004, 1) is null, "pipes");
            Check(EdbEdits.PipeUnknown(0.07635, 0.002, 1) is not null && EdbEdits.PipeUnknown(4, 0.25, 0.0254) is not null, "a circle between 38.15 and 38.2 mm in metres, a pipe in inches");
            // SWEEP12 and SWEEP14, models in metres: 22 sides up to 38.15 mm in radius, 24 from 38.2 mm; in millimetres never under 24.
            Check(EdbEdits.PipeSides(0.03815, 1) == 22 && EdbEdits.PipeSides(0.0382, 1) == 24 && EdbEdits.PipeSides(0.0508, 1) == 26 && EdbEdits.PipeSides(0.03, 0.001) == 24, "a pipe's sides");
            // An inner corner on a slice line that ETABS's running sum puts just past it, on a size ETABS was not seen to make.
            Check(EdbEdits.AngleUnknown(60, 60, 6, 6, 0.001) is null && EdbEdits.AngleUnknown(90, 90, 9, 9, 0.001) is null && EdbEdits.AngleUnknown(90, 137, 9, 9, 0.001)!.Contains("slice lines", StringComparison.Ordinal), "an angle with its corner on a slice line");
            Check(EdbEdits.TrapezoidUnknown(600, 300, 310, 0.001) is null && EdbEdits.TrapezoidUnknown(600, 300, 312, 0.001)!.Contains("close to a rectangle", StringComparison.Ordinal), "300 over 310, which ETABS made, and over 312");
            Check(EdbEdits.TrapezoidUnknown(600, 300, 1500, 0.001) is null && EdbEdits.TrapezoidUnknown(600, 200, 3000, 0.001)!.Contains("over 10 times", StringComparison.Ordinal), "300 over 1500, which ETABS made, and 200 over 3000");
            // As3 of a trapezoid a hair wider at the bottom, ETABS's own values (T3 and T4, 2026-12-31): 5% apart by the last digit of its slice lines.
            foreach (var (depth, top, bottom, own) in new[] { (500, 300, 300.2, 125041.58745183526), (500, 300, 301, 119107.24108436344), (500, 300, 301.2, 125250.18266527668), (500, 300, 301.5, 119207.7388301533), (500, 300, 303, 119510.79101615668),
                (500, 300, 304, 125839.16560823127), (400, 400, 400.5, 126914.12113190233), (400, 1000, 1001, 317245.2960107786), (400, 1000, 1008, 334671.28361180663), (600, 150, 150.3, 71416.21918032956), (600, 150, 151, 75250.64045228848) })
                Check(Math.Abs(EdbEdits.OutlineShearArea(EdbEdits.TrapezoidOutline(depth, top, bottom), true, depth * (top + bottom) * (top * top + bottom * bottom) / 48) / own - 1) < 1e-10, $"As3 of {depth} x {top} / {bottom}");
            Check(EdbEdits.TrapezoidUnknown(2000, 300, 200, 0.001) is not null && EdbEdits.TrapezoidUnknown(4000, 300, 200, 0.001) is not null, "two sizes with ETABS's torsion constant 1e-4 off");
        });
    }
}
