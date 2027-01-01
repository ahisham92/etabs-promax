using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Sections ETABS makes of other sections, or keeps sizes of its own for: NPZ9 of 2026-12-31, whose files with a cover plated, castellated or cellular section did not
/// open for changes here until then, and whose cold formed, precast, brace and joist sections read as "Shape17" and so on.
/// </summary>
static class EdbPartsSectionTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static Value Real(double v, string? name) => new() { Kind = Kind.Double, Bytes = BitConverter.GetBytes(v), Name = name };

    public static IEnumerable<(string, Action)> All()
    {
        const string small = "/mnt/project-files/pc-captures/big-test/models/etabs-small-00-base.EDB";
        if ((BlankFiles.For("etabs") ?? (File.Exists(small) ? File.ReadAllBytes(small) : null)) is not { } start) yield break;
        yield return ("edb steel outlines: a cover plated, a castellated and a cellular section of ETABS's keep their record, their parts' places and their .e2k words", () =>
        {
            var model = ProgramModel.Open(ProgramFile.Read(start));
            var edits = new EdbEdits(model);
            var list = model.Section(2).Field("FrameSections")!.Items!;
            var steel = model.Section(2).Field("Materials")!.Items!.First(m => m.Field("Type")!.Number == 1).Field("Name")!.Text!;
            var like = list.First(s => s.Field("Polygons")?.Items is { Count: > 0 }).Field("Name")!.Text!;
            foreach (var name in new[] { "CPM-LONE", "CPM-R1", "CPM-R2" }) edits.AddSteelSection(name, like, steel, false, 500, 200, 16, 10, 0.001);
            int Place(string name) => list.FindIndex(s => s.Field("Name")!.Text == name) + 1;
            Value Made(string name, int shape)
            {
                var s = list[Place("CPM-R1") - 1].Clone();
                s.Items![0].Bytes = System.Text.Encoding.UTF8.GetBytes(name);
                s.Field("Guid")!.Bytes = System.Text.Encoding.UTF8.GetBytes(Guid.NewGuid().ToString("D"));
                s.Field("Shape")!.Number = shape;
                foreach (var (at, v) in new[] { (24, 250.0), (25, 400.0), (26, 150.0) }) s.Items[at] = Real(v, s.Items[at].Name);
                list.Add(s);
                return s;
            }
            foreach (var (name, shape) in new[] { ("CPM-CA", 60), ("CPM-CE", 61) })
                (Made(name, shape).Field("Roots")!.Items![0].Number, list[^1].Field("Roots")!.Items![1].Number) = (Place("CPM-R1"), Place("CPM-R2"));
            var plated = Made("CPM-CV", 23);
            // The two parts of NPZ9's CV1, byte for byte but for the I section's place: the section, and a plate of 12 by 220 on top.
            var at7 = new byte[48]; BitConverter.GetBytes(12.0).CopyTo(at7, 24); BitConverter.GetBytes(220.0).CopyTo(at7, 32);
            var parts = new[] { (1, Place("CPM-R1"), new byte[60]), (2, 0, (byte[])[.. at7, .. new byte[12]]) };
            var layouts = RecordLayouts.For(ProgramFile.Read(start));
            plated.Field("BuiltUpItems")!.Items = [.. parts.Select(p => layouts.ReadRecord([1, 11, .. "BuiltUpItem"u8, 1, 0, 0, 0, .. BitConverter.GetBytes(p.Item1), .. BitConverter.GetBytes(p.Item2), .. p.Item3], 2305))];
            plated.Items![79].Number = 2;
            var path = Path.Combine(Path.GetTempPath(), "cpm-parts.EDB");
            File.WriteAllBytes(path, model.Write());

            var m = EdbSave.Open(path);
            var row = PropertyDefs.FrameExtras(m.FrameSections.Find(f => f.Name == "CPM-CA")!);
            Check(row["TopRootISection"] == "CPM-R1" && row["BottomRootISection"] == "CPM-R2" && row["HoleHeight"] == "250" && row["HoleSpacing"] == "400" && row["HoleWidth"] == "150", "the castellated one's values: " + string.Join(", ", row));
            row = PropertyDefs.FrameExtras(m.FrameSections.Find(f => f.Name == "CPM-CV")!);
            Check(row["ISection"] == "CPM-R1" && row["IsTopPlate"] == "Yes" && row["TPThickness"] == "12" && row["TPWidth"] == "220" && row["IsBotPlate"] == "No", "the cover plated one's values: " + string.Join(", ", row));
            Check(EdbModel.E2k(ProgramFile.Read(path)).Contains("SHAPE \"BU I Cover Plate\"") || EdbModel.E2k(ProgramFile.Read(path)).Contains("SHAPE  \"BU I Cover Plate\""), "the .e2k's own word");

            // Another section deleted: theirs stay as they are and follow the I sections they are made of.
            m.FrameSections.RemoveAll(f => f.Name == "CPM-LONE");
            var output = Path.Combine(Path.GetTempPath(), "cpm-parts-out.EDB");
            var r = EdbSave.Save(path, m, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            var after = ProgramModel.Open(ProgramFile.Read(output)).Section(2).Field("FrameSections")!.Items!;
            Value Of(string name) => after.First(s => s.Field("Name")!.Text == name);
            var one = after.FindIndex(s => s.Field("Name")!.Text == "CPM-R1") + 1;
            Check(Of("CPM-CA").Field("Shape")!.Number == 60 && Of("CPM-CE").Field("Shape")!.Number == 61 && Of("CPM-CV").Field("Shape")!.Number == 23, "ETABS's own records are kept");
            Check(Of("CPM-CA").Field("Roots")!.Items!.Select(v => v.Number).SequenceEqual([one, one + 1]) && Of("CPM-CV").Field("BuiltUpItems")!.Items![0].Field("Section")!.Number == one, "the places of the I sections");

            // One changed goes in as the section of the same parts, as before.
            m = EdbSave.Open(path);
            m.FrameSections.Find(f => f.Name == "CPM-CA")!.Tables!["Steel Castellated"][0]["HoleSpacing"] = "500";
            r = EdbSave.Save(path, m, output);
            Check(r.Written, "changed, not written: " + string.Join(" | ", r.Refused));
            var again = EdbSave.Open(output);
            DesignKept.Read(again, output);
            var back = again.FrameSections.Find(f => f.Name == "CPM-CA")!;
            Check(PropertyDefs.FrameExtras(back).GetValueOrDefault("HoleSpacing") == "500", $"the changed value comes back: {back.Shape} {back.Material} {string.Join(", ", PropertyDefs.FrameExtras(back))} after {string.Join("; ", r.Edits)}");
            File.Delete(path); File.Delete(output);
        });

        yield return ("edb steel outlines: a cold formed C, Z and Hat the Engine adds, with a lip and without, are ETABS's own shapes with ETABS's own values (NPZ9)", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "cpm-cold.EDB");
            File.WriteAllBytes(path, start);
            var output = Path.Combine(Path.GetTempPath(), "cpm-cold-out.EDB");
            var m = EdbSave.Open(path);
            var link = new CsiProMax.Assistant.Etabs.OfflineEtabs(m);
            var steel = m.Materials.First(x => x.Type == "Steel").Name;
            // ETABS's own of NPZ9: t3, t2, tw, Radius, LipDepth and the lip's angle (under 0: mirrored), then the record's values at these places.
            int[] places = [17, 27, 29, 31, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 52, 68];
            var own = new (string Name, string Shape, double[] Sizes, double[] Values)[]
            {
                ("CPM-CC1", "Cold Formed C", [200, 70, 2, 4, 15, 0], [0, 16.3546675914, 33.6905593218, 62.7998624122, 706.831853072, 721.269942495, 942.442470762, 4264366.28358, 417484.281952, 0, 376, 232, 42643.6628358, 42643.6628358, 22390.8200081, 8129.43207566, 51289.3090437, 13547.174396, 77.672841673, 24.3031187142, 113.503001752, 4264366.28358, 417484.281952, -0, 3344602830.42]),
                ("CPM-CC2", "Cold Formed C", [300, 90, 3, 6, 25, 0], [0, 21.5293717433, 42.3748328792, 80.6423384644, 1515.37166941, 1547.85737061, 4546.11500823, 19842745.2335, 1502555.55323, 0, 846, 432, 132284.968223, 132284.968223, 64018.5484937, 22584.8450671, 161585.168022, 35770.8526689, 114.430368466, 31.4887693027, 169.466167349, 19842745.2335, 1502555.55323, -0, 27936211940.5]),
                ("CPM-CC3", "Cold Formed C", [150, 50, 1.5, 3, 0, 0], [0, 14.2921397768, 24.1012211917, 40.6389358108, 365.671458676, 367.482171327, 274.253594007, 1197123.94395, 83202.9301226, 0, 211.5, 136.5, 15961.652586, 15961.652586, 7770.26673753, 2117.5464252, 19015.4480014, 3772.1215574, 57.2168607979, 15.0842519716, 83.0234569174, 1197123.94395, 83202.9301226, -0, 329848574.438]),
                ("CPM-CC4", "Cold Formed C", [200, 70, 2, 4, 15, -1], [0, -16.3546675914, -33.1659152552, -62.7998624122, 706.831853072, 721.269942495, 942.442470762, 4264366.28358, 417484.281952, 0, 376, 232, 42643.6628358, 42643.6628358, 8129.43207566, 22390.8200081, 51289.3090437, 13292.0527245, 77.672841673, 24.3031187142, 113.503001752, 4264366.28358, 417484.281952, -0, 3344602830.42]),
                ("CPM-CZ1", "Cold Formed Z", [200, 70, 2, 4, 15, 90], [138, 0, 2.84217094304e-14, 0, 706.831853072, 713.269942495, 942.442470762, 4264354.66114, 637553.844836, -1207517.11695, 376, 232, 42643.5466114, 42643.5466114, 9239.91079472, 9239.91079472, 50617.3090437, 12885.9421693, 77.6727358251, 30.033114947, 0, 4629604.89685, 272303.609126, 16.8295360472, 4619007987.51]),
                ("CPM-CZ2", "Cold Formed Z", [300, 90, 3, 6, 25, 50], [209.139380484, 0, 4.26325641456e-14, 0, 1541.59451579, 1549.83349513, 4624.78354738, 20505553.8161, 2668117.82801, -5337635.17103, 846, 460.81938646, 136703.692107, 136703.692107, 25515.2121215, 25515.2121215, 162632.839273, 37579.3559324, 115.332225728, 41.6023079137, 0, 21980770.5859, 1192901.05815, 15.449745917, 46427001614.4]),
                ("CPM-CZ3", "Cold Formed Z", [150, 50, 1.5, 3, 0, 90], [98.5, 0, -0.00170542617325, 0, 365.671458676, 362.479199881, 274.253594007, 1197123.94395, 119462.539062, -270325.476562, 211.5, 136.5, 15961.652586, 15961.652586, 2425.63531091, 2425.63531091, 18644.1396463, 3478.92481093, 57.2168607979, 18.0746683999, 0, 1261131.85106, 55454.6319473, 13.3212101706, 461609197.645]),
                ("CPM-CZ4", "Cold Formed Z", [200, 70, 2, 4, 15, -50], [157.283628291, 0, 5.68434188608e-14, 0, 718.486451464, 722.172703944, 957.981935286, 4391793.83002, 735384.705472, -1319266.03649, 376, 244.808616204, 43917.9383002, 43917.9383002, 9351.06486879, 9351.06486879, 51568.3774119, 13795.3504513, 78.1828829223, 31.9924872152, 0, 4818094.71164, 309083.823852, 17.9074546556, 5125481816.05]),
                ("CPM-CH1", "Cold Formed Hat", [200, 70, 2, 4, 15, 0], [0, 16.3546675914, 33.1660328232, 61.8258060524, 706.831853072, 721.269942495, 942.442470762, 4422378.16662, 417484.281952, 0, 394, 232, 39136.0899701, 39136.0899701, 22390.8200081, 8129.43207566, 52315.724307, 13292.0527232, 79.0987977101, 24.3031187142, 121.890562221, 4422378.16662, 417484.281952, -0, 2751209787.24]),
                ("CPM-CH2", "Cold Formed Hat", [120, 150, 3, 6, 30, 0], [0, 9.68966933795, 13.4981325996, 142.944881252, 1365.37166941, 1397.85737061, 4096.11500823, 4203559.74524, 4064510.97845, 0, 369, 792, 48316.7786809, 48316.7786809, 62233.8141187, 47992.9961969, 74484.6561809, 69227.3652473, 55.4859681919, 54.5605458841, 149.76047581, 4203559.74524, 4064510.97845, -0, 8319129085.26]),
                ("CPM-CH3", "Cold Formed Hat", [100, 100, 1.5, 3, 20, 0], [0, 9.02119445189, 14.2499789267, 95.8655488514, 491.342917353, 499.464342653, 368.507188015, 1014831.1372, 673384.447077, 0, 159.75, 273, 14815.0530978, 14815.0530978, 16432.5054884, 11409.1972101, 21606.1188757, 16711.7249365, 45.4469290027, 37.0202366511, 103.11958829, 1014831.1372, 673384.447077, -0, 959141791.059]),
            };
            foreach (var (name, shape, z, _) in own)
            {
                var extras = new Dictionary<string, string> { ["t3"] = $"{z[0]}", ["t2"] = $"{z[1]}", ["tw"] = CsiProMax.E2k.E2kText.Number(z[2]), ["Radius"] = $"{z[3]}", ["LipDepth"] = $"{z[4]}", ["MirrorAbt2"] = z[5] < 0 ? "Yes" : "No" };
                if (shape.EndsWith('Z')) extras["AngleOfLip"] = $"{Math.Abs(z[5])}";
                var a = CsiProMax.Assistant.Tools.HandModel.Handle(link, System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new { tool = "define_frame_shape", args = new { name, shape, material = steel, extras } })).RootElement);
                Check(a["ok"]!.GetValue<bool>(), a["error"]?.ToString() ?? "refused");
            }
            var r = EdbSave.Save(path, m, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            var after = ProgramModel.Open(ProgramFile.Read(output)).Section(2).Field("FrameSections")!.Items!;
            var off = new List<string>();
            foreach (var (name, _, _, values) in own)
            {
                var s = after.First(x => x.Field("Name")!.Text == name).Items!;
                for (var i = 0; i < places.Length; i++)
                    // Left as they are: ETABS stops its search for the plastic axis about 2 early in CC1 and CC3 (not in CC1's mirror image, CC4), draws a piece of a lip in the Z without one and
                    // leaves two points out of CZ4's outline, and has another warping constant for a lip that is not upright.
                    if (Math.Abs(s[places[i]].Double - values[i]) > Math.Max(1, Math.Abs(values[i])) * ((name[4..], places[i]) switch { ("CC1" or "CC3", 29 or 46) => 0.03, ("CZ3", 29 or 34 or 45 or 46) => 0.07, ("CZ4", 34 or 45 or 46) => 2e-4, ("CZ2" or "CZ4", 68) => 0.09, _ => 1e-6 })) off.Add($"{name} /{places[i]}: {s[places[i]].Double:G10}, ETABS's {values[i]:G10}");
            }
            Check(off.Count == 0, "not ETABS's:\n" + string.Join("\n", off));
            var back = EdbSave.Open(output);
            Check(PropertyDefs.FrameExtras(back.FrameSections.Find(f => f.Name == "CPM-CZ4")!) is var x4 && x4["AngleOfLip"] == "50" && x4["MirrorAbt2"] == "Yes", "read back");
            File.Delete(path); File.Delete(output);
        });

        yield return ("edb steel outlines: a tee, a double angle, a double channel and a rod the Engine adds are ETABS's own shapes with ETABS's own values, and are resized (SHAPES)", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "cpm-pairs.EDB");
            File.WriteAllBytes(path, start);
            var output = Path.Combine(Path.GetTempPath(), "cpm-pairs-out.EDB");
            // ETABS 23.2's own four of 2026-12-31, by their places in the record.
            int[] at = [12, 13, 14, 15, 16, 17, 18, 19, 28, 30, 32, 33, 34, 35, 36, 37, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 50, 51, 68];
            var own = new (string Name, string Shape, object Dims, double[] Values)[]
            {
                ("CPM-TEE", "Steel Tee", new { D = 370, B = 240, TF = 18, TW = 13 }, [370, 240, 18, 13, 13, 0, 18, 20, 80.8381294964, 157.153846154, 175.426820605, 8896, 8896, 717523.90017, 123418732.24, 20800445.3333, 4274.45737866, 4192.55789712, 1184874.38487, 464262.716841, 173337.044444, 173337.044444, 842995.692308, 274072, 117.785858957, 48.3547263083, 123418732.24, 20800445.3333, 3430977571.03]),
                ("CPM-2ANG", "Steel Double Angle", new { D = 160, B = 250, TF = 14.5, TW = 9.5, DIS = 22 }, [160, 250, 14.5, 9.5, 9.5, 0, 14.5, 22, 36.3180751174, 66.6875297643, 72.7032649862, 6070.5, 6070.5, 300163.224154, 14570535.7117, 19573902.125, 2731.84682747, 4713.84184619, 333559.836268, 125264.587615, 156591.217, 156591.217, 224764.359375, 268348.875, 48.9920405089, 56.7840643905, 19573902.125, 14570535.7117, 231872740.197]),
                ("CPM-2CH", "Steel Double Channel", new { D = 410, B = 270, TF = 16.5, TW = 7.5, DIS = 24 }, [410, 270, 16.5, 7.5, 200, 0, 150, 24, 0, 0, 0, 13773, 13773, 789358.581886, 381414814.75, 55519535.25, 6052.21019884, 10790.5044139, 1860560.07195, 1860560.07195, 411255.816667, 411255.816667, 2130200.25, 685739.25, 166.411948262, 63.4904839223, 381414814.75, 55519535.25, 966584494415]),
                ("CPM-ROD", "Steel Rod", new { D = 44 }, [44, 44, 150, 200, 200, 0, 150, 20, 0, 0, 0, 1520.53084434, 1503.22101396, 358674.468958, 183984.232165, 183984.232165, 1368.4777599, 1368.4777599, 8362.91964386, 8362.91964386, 8362.91964386, 8362.91964386, 14197.3333333, 14197.3333333, 11, 11, 179823.828459, 179823.828459, 0]),
            };
            void Define(StructuralModel m, string name, string shape, object dims)
            {
                var a = CsiProMax.Assistant.Tools.HandModel.Handle(new CsiProMax.Assistant.Etabs.OfflineEtabs(m), System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new { tool = "define_frame_shape", args = new { name, shape, material = m.Materials.First(x => x.Type == "Steel").Name, dims } })).RootElement);
                Check(a["ok"]!.GetValue<bool>(), a["error"]?.ToString() ?? "refused");
            }
            void Same(string file, string suffix)
            {
                var after = ProgramModel.Open(ProgramFile.Read(file)).Section(2).Field("FrameSections")!.Items!;
                // The torsion constant is within 1%, the shear areas of two pieces within 0.02%, a double channel's warping constant within 0.05%.
                var off = own.SelectMany(o => at.Select((f, i) => (o.Name, f, Ours: after.First(x => x.Field("Name")!.Text == o.Name + suffix).Items![f].Double, Own: o.Values[i])))
                    .Where(x => Math.Abs(x.Ours - x.Own) > x.f switch { 35 => 0.01, 39 or 40 => 2e-4, 68 => 1e-3, _ => 1e-6 } * Math.Max(1, Math.Abs(x.Own))).Select(x => $"{x.Name} /{x.f}: {x.Ours:G10}, ETABS's {x.Own:G10}").ToList();
                Check(off.Count == 0, "not ETABS's:\n" + string.Join("\n", off));
            }
            var m = EdbSave.Open(path);
            foreach (var o in own) Define(m, o.Name, o.Shape, o.Dims);
            var r = EdbSave.Save(path, m, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            Same(output, "");
            // Another size of each, then ETABS's own again.
            m = EdbSave.Open(output);
            Define(m, "CPM-TEE", "Steel Tee", new { D = 300, B = 200, TF = 15, TW = 10 }); Define(m, "CPM-2ANG", "Steel Double Angle", new { D = 100, B = 210, TF = 10, TW = 10, DIS = 10 });
            Define(m, "CPM-2CH", "Steel Double Channel", new { D = 300, B = 200, TF = 12, TW = 8, DIS = 0 }); Define(m, "CPM-ROD", "Steel Rod", new { D = 20 });
            r = EdbSave.Save(output, m, path);
            Check(r.Written, "resized, not written: " + string.Join(" | ", r.Refused));
            m = EdbSave.Open(path);
            Check(m.FrameSections.Find(f => f.Name == "CPM-2CH")!.Number("D") == 300 && m.FrameSections.Find(f => f.Name == "CPM-ROD")!.Number("D") == 20, "resized, read back");
            foreach (var o in own) Define(m, o.Name, o.Shape, o.Dims);
            r = EdbSave.Save(path, m, output);
            Check(r.Written, "sized back, not written: " + string.Join(" | ", r.Refused));
            Same(output, "");
            File.Delete(path); File.Delete(output);
        });

        yield return ("edb steel outlines: a composite shear wall, a buckling restrained brace and a standard joist the Engine adds are ETABS's own shapes with ETABS's own values (F23, NPZ9)", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "cpm-last3.EDB");
            File.WriteAllBytes(path, start);
            var output = Path.Combine(Path.GetTempPath(), "cpm-last3-out.EDB");
            var m = EdbSave.Open(path);
            var link = new CsiProMax.Assistant.Etabs.OfflineEtabs(m);
            // ETABS's values were made with 00-base's own A992Fy50 and 4000Psi; the start file that ships has S355 and C30/37.
            var sample = ModelUnits.Convert(CsiProMax.E2k.E2kReader.Read(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", "etabs23-cladding-floors-forms-scratch.e2k"))), m.Units);
            foreach (var own in sample.Materials.Where(x => x.Name is "A992Fy50" or "4000Psi" && !m.Materials.Exists(y => y.Name == x.Name))) m.Materials.Add(own);
            var (steel, concrete) = ("A992Fy50", "4000Psi");
            void Ok(object args)
            {
                var a = CsiProMax.Assistant.Tools.HandModel.Handle(link, System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new { tool = "define_frame_shape", args })).RootElement);
                Check(a["ok"]!.GetValue<bool>(), a["error"]?.ToString() ?? "refused");
            }
            object Wall(string usage, string lw, string tsc, string tpw, string tpf, string dtie, string ea, string ei) => new { Usage = usage, ConcMat = concrete, SteelMat = steel, Lw = lw, tsc, tpw, tpf, dtie, TieSpacing = "300", EAMod = ea, EIMod = ei };
            Ok(new { name = "CPM-CW1", shape = "Composite Shear Wall", extras = Wall("Wall", "3000", "500", "12", "16", "16", "1", "1") });
            Ok(new { name = "CPM-CW2", shape = "Composite Shear Wall", extras = Wall("Beam", "4000", "600", "20", "25", "25", "0.8", "0.7") });
            Ok(new { name = "CPM-BR1", shape = "Buckling Restrained Brace", material = steel, extras = new { t3 = "200", t2 = "200", Weight = "5000", AreaYC = "4000" } });
            Ok(new { name = "CPM-BR2", shape = "Buckling Restrained Brace", material = steel, extras = new { t3 = "300", t2 = "300", Weight = "9000", AreaYC = "6000", StiffES = "900000", LengthYC = "3000", LengthES = "1500" } });
            Ok(new { name = "CPM-SJ1", shape = "Standard Joist Section", material = steel, extras = new { DesignType = "Standard", Depth = "500", UnitWeight = "0.15", AnalysisI33 = "50000000" } });
            Ok(new { name = "CPM-SJ2", shape = "Standard Joist Section", material = steel, extras = new { DesignType = "Standard", Depth = "600", UnitWeight = "0.2", AnalysisI33 = "90000000" } });
            var r = EdbSave.Save(path, m, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            var written = ProgramModel.Open(ProgramFile.Read(output));
            var after = written.Section(2).Field("FrameSections")!.Items!;
            int[] places = [8, 12, 13, 14, 15, 17, 28, 30, 33, 34, 35, 36, 37, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 50, 51, 52, 86, 88, 95];
            var off = new List<string>();
            foreach (var (name, own) in new (string, double[])[]
            {
                ("CPM-CW1", [70, 3000, 500, 16, 12, 0, 0, 0, 262853.5067, 519712, 2.872414069e+10, 2.168289041e+11, 7891024678, 217031.5305, 188825.5404, 144552602.7, 144552602.7, 31564098.71, 31564098.71, 207037302, 40279567.3, 908.2422479, 173.2645892, 2.168289041e+11, 7891024678, 90, 2, 3, 2]),
                ("CPM-CW2", [70, 4000, 600, 25, 20, 0, 0, 0, 462974.2158, 865142.8572, 7.810292496e+10, 6.814629335e+11, 2.137905951e+10, 381881.2235, 308695.7034, 340731466.7, 340731466.7, 71263531.69, 71263531.69, 487187038.1, 88816390.21, 1213.228816, 214.8898465, 6.814629335e+11, 2.137905951e+10, 90, 2, 3, 2]),
                ("CPM-BR1", [31, 200, 200, 150, 200, 600, -8.530609254, -11.19284011, 20973.66596, 20973.66596, 16085003.35, 5464941.17, 318100600.4, 17431.358, 20280.20038, 136101.6276, 236657.7848, 1060335.335, 1060335.335, 282143.4496, 2118448.447, 16.14193418, 123.1530213, 318100600.4, 5464941.17, -5.461780325e-15, 0, 0, 2]),
                ("CPM-BR2", [31, 300, 300, 150, 200, 600, -9.957739216, -13.20124012, 26237.90008, 26237.90008, 30668899.29, 10517289.86, 400127976.2, 21797.68471, 25341.37323, 216015.9005, 365537.8634, 1333759.921, 1333759.921, 438716.731, 2662519.841, 20.02107464, 123.4908904, 400127976.2, 10517289.86, 4.38270138e-15, 0, 0, 2]),
                ("CPM-SJ1", [15, 500, 600, 150, 200, 600, 0, 0, 1948.738715, 3096.768, 0, 50000000, 0, 0, 0, 81000000, 81000000, 54000000, 54000000, 121500000, 81000000, 259.8076211, 173.2050808, 0, 0, 0, 0, 0, 1]),
                ("CPM-SJ2", [15, 600, 600, 150, 200, 600, 0, 0, 2598.318287, 3096.768, 0, 90000000, 0, 0, 0, 81000000, 81000000, 54000000, 54000000, 121500000, 81000000, 259.8076211, 173.2050808, 0, 0, 0, 0, 0, 1]),
            })
            {
                var s = after.First(x => x.Field("Name")!.Text == name).Items!;
                // Place 86 is a wall's concrete by its number in the file's materials: 2 in 00-base, here where 4000Psi stands.
                if (name.StartsWith("CPM-CW")) own[Array.IndexOf(places, 86)] = written.Section(2).Field("Materials")!.Items!.FindIndex(x => x.Field("Name")!.Text == concrete) + 1;
                for (var i = 0; i < places.Length; i++)
                    if ((s[places[i]].Kind == RecordLayouts.Kind.Double ? s[places[i]].Double : s[places[i]].Number) is var x && Math.Abs(x - own[i]) > (places[i] switch { 35 => 0.004, 39 or 40 => 0.005, _ => 1e-6 }) * Math.Max(1, Math.Abs(own[i]))) off.Add($"{name}/{places[i]}: {x:G10}, ETABS's {own[i]:G10}");
            }
            Check(off.Count == 0, "not ETABS's:\n" + string.Join("\n", off));
            var back = EdbSave.Open(output);
            Dictionary<string, string> Form(string name) => new(PropertyDefs.FrameExtras(back.FrameSections.Find(f => f.Name == name)!));
            Check(Form("CPM-CW2") is var w && w["Usage"] == "Beam" && w["Lw"] == "4000" && w["tsc"] == "600" && w["tpw"] == "20" && w["tpf"] == "25" && w["dtie"] == "25" && w["TieSpacing"] == "300" && w["EAMod"] == "0.8" && w["EIMod"] == "0.7" && w["ConcMat"] == concrete && w["SteelMat"] == steel, "the wall's form");
            Check(Form("CPM-BR2") is var b && b["AreaYC"] == "6000" && b["StiffES"] == "900000" && b["LengthYC"] == "3000" && b["LengthES"] == "1500" && b["TensFu0"].StartsWith("280"), "the brace's form: " + string.Join("; ", b));
            Check(Form("CPM-SJ1") is var j && j["Depth"] == "500" && j["UnitWeight"] == "0.15" && j["AnalysisI33"] == "50000000", "the joist's form");
            // ETABS's own in SJ1: spans of 3048 and 6096, 19433392.27 and 8896.44, in N and mm.
            var spans = after.First(x => x.Field("Name")!.Text == "CPM-SJ1").Field("JoistSpans")!.Items!.Select(x => x.Double).ToArray();
            Check(new[] { 0.15, 3048, 6096, 19433392.2736, 8896.444 }.Zip(spans, (own, x) => Math.Abs(x - own) <= 1e-6 * own).All(x => x), "the joist's spans: " + string.Join(", ", spans));
            // Changed once it is there: made anew in its place.
            Ok2(back, "CPM-CW1", "Lw", "3500");
            var again = Path.Combine(Path.GetTempPath(), "cpm-last3-again.EDB");
            r = EdbSave.Save(output, back, again);
            Check(r.Written && PropertyDefs.FrameExtras(EdbSave.Open(again).FrameSections.Find(f => f.Name == "CPM-CW1")!)["Lw"] == "3500", "changed: " + string.Join(" | ", r.Refused));
            File.Delete(path); File.Delete(output); File.Delete(again);

            static void Ok2(StructuralModel m, string name, string field, string value) => m.FrameSections.Find(f => f.Name == name)!.Tables!.Values.First()[0][field] = value;
        });

        yield return ("edb steel outlines: a brace's own inelastic data and a joist by its envelope are kept and written as text the way ETABS does (NPZ15)", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "cpm-own15.EDB");
            File.WriteAllBytes(path, start);
            var output = Path.Combine(Path.GetTempPath(), "cpm-own15-out.EDB");
            var m = EdbSave.Open(path);
            var link = new CsiProMax.Assistant.Etabs.OfflineEtabs(m);
            var steel = m.Materials.First(x => x.Type == "Steel").Name;
            void Ok(string name, string shape, string row)
            {
                var extras = row.Split(' ').Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]);
                var a = CsiProMax.Assistant.Tools.HandModel.Handle(link, System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new { tool = "define_frame_shape", args = new { name, shape, material = steel, extras } })).RootElement);
                Check(a["ok"]!.GetValue<bool>(), a["error"]?.ToString() ?? "refused");
            }
            const string brace = "Buckling Restrained Brace", joist = "Standard Joist Section", size = "t3=250 t2=250 Weight=6000 AreaYC=4500 StiffES=500000 LengthYC=3100 LengthES=1600 UserInElast=Yes ";
            const string hardT = " TensHF=1.3 TensMaxDef=17 TensAccDef=33 TensProDef=0.6", hardC = " CompHF=1.4 CompMaxDef=18 CompAccDef=34 CompProDef=0.7";
            Ok("U-EY", brace, size + "FDType=EPP Symmetric=Yes InitStiff=300001 FinalStiff=5001 TensFu0=212001 TensDx=63 TensIO=22 TensLS=52 TensCP=102" + hardT);
            Ok("U-EN", brace, size + "FDType=EPP Symmetric=No InitStiff=300002 FinalStiff=5002 TensFu0=212002 CompFu0=234002 TensDx=64 CompDx=66 TensIO=23 TensLS=53 TensCP=103 CompIO=24 CompLS=54 CompCP=104" + hardT + hardC);
            Ok("U-TY", brace, size + "FDType=Trilinear Symmetric=Yes InitStiff=300005 FinalStiff=5005 TensFy=201005 TensFu0=212005 TensDu=46 TensDx=67 TensIO=26 TensLS=56 TensCP=106" + hardT);
            Ok("U-TN", brace, size + "FDType=Trilinear Symmetric=No InitStiff=300006 FinalStiff=5006 TensFy=201006 TensFu0=212006 CompFy=223006 CompFu0=234006 TensDu=47 TensDx=68 CompDu=49 CompDx=70 TensIO=27 TensLS=57 TensCP=107 CompIO=28 CompLS=58 CompCP=108" + hardT + hardC);
            Ok("V-EN1", joist, "DesignType=Envelope Depth=510 UnitWeight=0.16 AnalysisI33=51000000");
            Ok("V-EN2", joist, "DesignType=Envelope Depth=520 UnitWeight=0.17 AnalysisI33=54000000 MomentCap=90000000 ShearCap=45000 MinSpanLen=5000 MaxSpanLen=10000");
            var r = EdbSave.Save(path, m, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            // The curve, the limits and the hardening of ETABS's own records of BRB15.EDB, and its joists' of JST15.EDB.
            var after = ProgramModel.Open(ProgramFile.Read(output)).Section(2).Field("FrameSections")!.Items!;
            var off = new List<string>();
            void Same(string what, IEnumerable<Value> items, params double[] own)
            {
                var x = items.Select(v => v.Kind == RecordLayouts.Kind.Double ? v.Double : v.Number).ToArray();
                if (x.Length != own.Length || !x.Zip(own, (a, b) => Math.Abs(a - b) <= 1e-7 * Math.Max(1, Math.Abs(b))).All(y => y)) off.Add($"{what}: {string.Join(" ", x)}, ETABS's {string.Join(" ", own)}");
            }
            Same("U-EY part 4", after.First(x => x.Field("Name")!.Text == "U-EY").Items![100].Items![4].Items!.Skip(3), 1, 1, 300001, 5001, 212001, 212001, 212001, -212001, -212001, -212001, 0.7066676444411852, 63, -0.7066676444411852, -63);
            Same("U-EY part 6", after.First(x => x.Field("Name")!.Text == "U-EY").Items![100].Items![6].Items!.Skip(3), 22, 52, 102, -22, -52, -102, 50, 150, 250);
            Same("U-EY part 7", after.First(x => x.Field("Name")!.Text == "U-EY").Items![100].Items![7].Items!.Skip(3), 1.3, 17, 33, 0.6, 1.3, 17, 33, 0.6, 200000, 310, 6000, 4500, 500000, 3100, 1600);
            Same("U-EN part 4", after.First(x => x.Field("Name")!.Text == "U-EN").Items![100].Items![4].Items!.Skip(3), 1, 0, 300002, 5002, 212002, 212002, 212002, -234002, -234002, -234002, 0.7066686222091852, 64, -0.780001466656889, -66);
            Same("U-EN part 6", after.First(x => x.Field("Name")!.Text == "U-EN").Items![100].Items![6].Items!.Skip(3), 23, 53, 103, -24, -54, -104, 50, 150, 250);
            Same("U-EN part 7", after.First(x => x.Field("Name")!.Text == "U-EN").Items![100].Items![7].Items!.Skip(3), 1.3, 17, 33, 0.6, 1.4, 18, 34, 0.7, 200000, 310, 6000, 4500, 500000, 3100, 1600);
            Same("U-TY part 4", after.First(x => x.Field("Name")!.Text == "U-TY").Items![100].Items![4].Items!.Skip(3), 2, 1, 300005, 5005, 201005, 212005, 212005, -201005, -212005, -212005, 46, 67, -46, -67);
            Same("U-TY part 6", after.First(x => x.Field("Name")!.Text == "U-TY").Items![100].Items![6].Items!.Skip(3), 26, 56, 106, -26, -56, -106, 50, 150, 250);
            Same("U-TY part 7", after.First(x => x.Field("Name")!.Text == "U-TY").Items![100].Items![7].Items!.Skip(3), 1.3, 17, 33, 0.6, 1.3, 17, 33, 0.6, 200000, 310, 6000, 4500, 500000, 3100, 1600);
            Same("U-TN part 4", after.First(x => x.Field("Name")!.Text == "U-TN").Items![100].Items![4].Items!.Skip(3), 2, 0, 300006, 5006, 201006, 212006, 212006, -223006, -234006, -234006, 47, 68, -49, -70);
            Same("U-TN part 6", after.First(x => x.Field("Name")!.Text == "U-TN").Items![100].Items![6].Items!.Skip(3), 27, 57, 107, -28, -58, -108, 50, 150, 250);
            Same("U-TN part 7", after.First(x => x.Field("Name")!.Text == "U-TN").Items![100].Items![7].Items!.Skip(3), 1.3, 17, 33, 0.6, 1.4, 18, 34, 0.7, 200000, 310, 6000, 4500, 500000, 3100, 1600);
            foreach (var (name, spans) in new (string, double[])[] { ("V-EN1", [0.16, 3048, 6096, 19433392.2736, 8896.444]), ("V-EN2", [0.17, 5000, 10000, 90000000, 45000]) })
            {
                var s = after.First(x => x.Field("Name")!.Text == name);
                Same(name + " type", [s.Items![95]], 2);
                Same(name + " spans", s.Field("JoistSpans")!.Items!, spans);
            }
            Check(off.Count == 0, "not ETABS's:\n" + string.Join("\n", off));
            // The text is ETABS's own export, word for word, and is read back the same (V-EN1's defaults have more digits in ours).
            string[] text =
            [
                "BRBSECTION \"U-EY\" BRBWEIGHT 6000 AREAYIELDINGCORE 4500 STIFFNESSELASTICSEGMENT 500000 LENGTHYIELDINGCORE 3100 LENGTHELASTICSEGMENT 1600",
                "BRBSECTION \"U-EY\" INELASTICDATATYPE \"User\"",
                "BRBSECTION \"U-EY\" FDTYPE \"EPP\" ISSYMMETRIC \"Yes\" KO 300001 KF 5001 FYTENSION 212001 FUOTENSION 212001 DXTENSION 63",
                "BRBSECTION \"U-EY\" TENSIONIO 22 TENSIONLS 52 TENSIONCP 102",
                "BRBSECTION \"U-EY\" TENSIONHARDENINGFACTOR 1.3 TENSIONMAXSTRAIN 17 TENSIONACCUMSTRAIN 33 TENSIONSTRAINPROPORTION 0.6",
                "BRBSECTION \"U-EN\" BRBWEIGHT 6000 AREAYIELDINGCORE 4500 STIFFNESSELASTICSEGMENT 500000 LENGTHYIELDINGCORE 3100 LENGTHELASTICSEGMENT 1600",
                "BRBSECTION \"U-EN\" INELASTICDATATYPE \"User\"",
                "BRBSECTION \"U-EN\" FDTYPE \"EPP\" ISSYMMETRIC \"No\" KO 300002 KF 5002 FYTENSION 212002 FUOTENSION 212002 FYCOMPRESSION 234002 FUOCOMPRESSION 234002 DXTENSION 64 DXCOMPRESSION 66",
                "BRBSECTION \"U-EN\" TENSIONIO 23 TENSIONLS 53 TENSIONCP 103 COMPRESSIONIO 24 COMPRESSIONLS 54 COMPRESSIONCP 104",
                "BRBSECTION \"U-EN\" TENSIONHARDENINGFACTOR 1.3 TENSIONMAXSTRAIN 17 TENSIONACCUMSTRAIN 33 TENSIONSTRAINPROPORTION 0.6 COMPRESSIONHARDENINGFACTOR 1.4 COMPRESSIONMAXSTRAIN 18 COMPRESSIONACCUMSTRAIN 34 COMPRESSIONSTRAINPROPORTION 0.7",
                "BRBSECTION \"U-TY\" BRBWEIGHT 6000 AREAYIELDINGCORE 4500 STIFFNESSELASTICSEGMENT 500000 LENGTHYIELDINGCORE 3100 LENGTHELASTICSEGMENT 1600",
                "BRBSECTION \"U-TY\" INELASTICDATATYPE \"User\"",
                "BRBSECTION \"U-TY\" FDTYPE \"Trilinear\" ISSYMMETRIC \"Yes\" KO 300005 KF 5005 FYTENSION 201005 FUOTENSION 212005 DUTENSION 46 DXTENSION 67",
                "BRBSECTION \"U-TY\" TENSIONIO 26 TENSIONLS 56 TENSIONCP 106",
                "BRBSECTION \"U-TY\" TENSIONHARDENINGFACTOR 1.3 TENSIONMAXSTRAIN 17 TENSIONACCUMSTRAIN 33 TENSIONSTRAINPROPORTION 0.6",
                "BRBSECTION \"U-TN\" BRBWEIGHT 6000 AREAYIELDINGCORE 4500 STIFFNESSELASTICSEGMENT 500000 LENGTHYIELDINGCORE 3100 LENGTHELASTICSEGMENT 1600",
                "BRBSECTION \"U-TN\" INELASTICDATATYPE \"User\"",
                "BRBSECTION \"U-TN\" FDTYPE \"Trilinear\" ISSYMMETRIC \"No\" KO 300006 KF 5006 FYTENSION 201006 FUOTENSION 212006 FYCOMPRESSION 223006 FUOCOMPRESSION 234006 DUTENSION 47 DXTENSION 68 DUCOMPRESSION 49 DXCOMPRESSION 70",
                "BRBSECTION \"U-TN\" TENSIONIO 27 TENSIONLS 57 TENSIONCP 107 COMPRESSIONIO 28 COMPRESSIONLS 58 COMPRESSIONCP 108",
                "BRBSECTION \"U-TN\" TENSIONHARDENINGFACTOR 1.3 TENSIONMAXSTRAIN 17 TENSIONACCUMSTRAIN 33 TENSIONSTRAINPROPORTION 0.6 COMPRESSIONHARDENINGFACTOR 1.4 COMPRESSIONMAXSTRAIN 18 COMPRESSIONACCUMSTRAIN 34 COMPRESSIONSTRAINPROPORTION 0.7",
                "JOISTSECTION \"V-EN2\" DESIGNTYPE \"Envelope\" DEPTH 520 UNITWT 0.17 ANALYSISI33 54000000 MOMCAP 90000000 SHEARCAP 45000 MINSPAN 5000 MAXSPAN 10000",
            ];
            static string Plain(string line) => string.Join(" ", line.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            var back = EdbSave.Open(output);
            var e2k = CsiProMax.E2k.E2kWriter.Write(back);
            var lines = e2k.Split('\n').Select(l => Plain(l.Trim())).ToHashSet();
            Check(text.All(lines.Contains), "the text lacks:\n" + string.Join("\n", text.Where(l => !lines.Contains(l))) + "\nit has:\n" + string.Join("\n", lines.Where(l => l.StartsWith("BRBSECTION") || l.StartsWith("JOISTSECTION"))));
            var read = CsiProMax.E2k.E2kReader.Read(e2k);
            foreach (var name in new[] { "U-EY", "U-EN", "U-TY", "U-TN", "V-EN1", "V-EN2" })
            {
                Dictionary<string, string> Form(StructuralModel of) => PropertyDefs.FrameExtras(of.FrameSections.Find(f => f.Name == name)!).Where(v => v.Key is not ("Color" or "Notes" or "t3" or "t2" or "Material")).ToDictionary(v => v.Key, v => double.TryParse(v.Value, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d.ToString("G6", System.Globalization.CultureInfo.InvariantCulture) : v.Value);
                var (a, b) = (Form(back), Form(read));
                Check(a.All(v => b.GetValueOrDefault(v.Key) == v.Value), name + " from its text: " + string.Join("; ", a.Where(v => b.GetValueOrDefault(v.Key) != v.Value).Select(v => $"{v.Key} {v.Value}, {b.GetValueOrDefault(v.Key)}")));
            }
            // Changed once it is there.
            back.FrameSections.Find(f => f.Name == "U-TN")!.Tables!.Values.First()[0]["CompFu0"] = "240000";
            back.FrameSections.Find(f => f.Name == "V-EN2")!.Tables!.Values.First()[0]["MaxSpanLen"] = "11000";
            var again = Path.Combine(Path.GetTempPath(), "cpm-own15-again.EDB");
            r = EdbSave.Save(output, back, again);
            var changed = r.Written ? EdbSave.Open(again) : null;
            Check(changed is not null && PropertyDefs.FrameExtras(changed.FrameSections.Find(f => f.Name == "U-TN")!)["CompFu0"] == "240000" && PropertyDefs.FrameExtras(changed.FrameSections.Find(f => f.Name == "V-EN2")!)["MaxSpanLen"] == "11000", "changed: " + string.Join(" | ", r.Refused));
            File.Delete(path); File.Delete(output); File.Delete(again);
        });

        yield return ("edb steel outlines: a castellated, a cellular, a precast and a joist section the Engine adds are ETABS's own shapes with ETABS's own values (NPZ9)", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "cpm-cut.EDB");
            File.WriteAllBytes(path, start);
            var output = Path.Combine(Path.GetTempPath(), "cpm-cut-out.EDB");
            var m = EdbSave.Open(path);
            var link = new CsiProMax.Assistant.Etabs.OfflineEtabs(m);
            string Of(string type) => m.Materials.First(x => x.Type == type).Name;
            void Ok(object args)
            {
                var a = CsiProMax.Assistant.Tools.HandModel.Handle(link, System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new { tool = "define_frame_shape", args })).RootElement);
                Check(a["ok"]!.GetValue<bool>(), a["error"]?.ToString() ?? "refused");
            }
            Ok(new { name = "CPM-RI", shape = "Steel I/Wide Flange", material = Of("Steel"), dims = new { D = 500, B = 200, TF = 16, TW = 10 } });
            Ok(new { name = "CPM-RI2", shape = "Steel I/Wide Flange", material = Of("Steel"), dims = new { D = 400, B = 300, TF = 25, TW = 14 } });
            Ok(new { name = "CPM-CA2", shape = "Steel Castellated", extras = new { TopRootISection = "CPM-RI", BottomRootISection = "CPM-RI2", HoleSpacing = "600", HoleWidth = "200", HoleHeight = "300" } });
            Ok(new { name = "CPM-CE2", shape = "Steel Cellular", extras = new { TopRootISection = "CPM-RI", BottomRootISection = "CPM-RI2", HoleSpacing = "600", HoleDiameter = "350" } });
            Ok(new { name = "CPM-CV1", shape = "BU I Cover Plate", extras = new { ISection = "CPM-RI", IsTopPlate = "Yes", TPMaterial = Of("Steel"), TPWidth = "220", TPThickness = "18", IsBotPlate = "No" } });
            Ok(new { name = "CPM-CV2", shape = "BU I Cover Plate", extras = new { ISection = "CPM-RI", IsTopPlate = "Yes", TPMaterial = Of("Steel"), TPWidth = "180", TPThickness = "20", IsBotPlate = "Yes", BPMaterial = Of("Steel"), BPWidth = "250", BPThickness = "16" } });
            Ok(new { name = "CPM-2LA", shape = "Steel Double Angle", material = Of("Steel"), dims = new { D = 76.2, B = 152.4, TF = 12.7, TW = 12.7, DIS = 0 } });
            Ok(new { name = "CPM-2LB", shape = "Steel Double Angle", material = Of("Steel"), dims = new { D = 76.2, B = 152.4, TF = 6.35, TW = 6.35, DIS = 0 } });
            Ok(new { name = "CPM-ROD", shape = "Steel Rod", material = Of("Steel"), dims = new { D = 25 } });
            Ok(new { name = "CPM-CJ2", shape = "Custom Steel Joist", extras = new { TopChord = "CPM-2LA", BottomChord = "CPM-2LB", WebMembers = "CPM-ROD", TrussType = "Pratt", Depth = "900", PanelWidth = "500" } });
            Ok(new { name = "CPM-ER", shape = "Concrete Encasement Rectangle", material = Of("Steel"), extras = new { t3 = "900", t2 = "450", EmbedISect = "CPM-RI2", EncaseMat = Of("Concrete") } });
            Ok(new { name = "CPM-PI1", shape = "Precast I", material = Of("Concrete"), extras = new { B1 = "300", B2 = "400", B3 = "150", B4 = "0", D1 = "900", D2 = "150", D3 = "75", D4 = "0", D5 = "100", D6 = "150", SketchType = "I Girder" } });
            var r = EdbSave.Save(path, m, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            var after = ProgramModel.Open(ProgramFile.Read(output)).Section(2).Field("FrameSections")!.Items!;
            // ETABS 23.2's own: shape, depth, area, torsion constant, I33, I22, As2, As3, S33 top and bottom, Z33, Z22.
            foreach (var (name, own) in new (string, double[])[]
            {
                ("CPM-CA2", [60, 600, 15490, 1938680.0068993364, 916523535.9686968, 66956416.666666806, 13790, 10497.058477561512, 2323343.261927893, 4459638.066660078, 2675584.9166744193, 731975]),
                ("CPM-CE2", [61, 572.4744871391588, 15490, 1875456.4384493476, 814408480.433955, 66940689.353327036, 12759.693845669904, 10316.582473355553, 2183090.0415771273, 4083857.0091102254, 2408881.1823633546, 728506.556024149]),
                ("CPM-PI1", [24, 900, 213125, 2401243937.9986606, 18727747039.4469, 1545247395.833334, 133006.3392493004, 204655.79221417557, 38631819.77386536, 45102666.63846549, 56957682.36295817, 14770833.33333334]),
            })
            {
                var s = after.First(x => x.Field("Name")!.Text == name);
                double At(int i) => i == 0 ? s.Field("Shape")!.Number : s.Items![new[] { 0, 12, 33, 35, 36, 37, 39, 40, 41, 42, 45, 46 }[i]].Double;
                for (var i = 0; i < own.Length; i++)
                    Check(Math.Abs(At(i) / own[i] - 1) < (i == 3 ? 0.012 : 1e-6), $"{name}, value {i}: {At(i)}, ETABS's {own[i]}");
            }
            // Cover plated ones: ETABS's own over the ratio of the two moduli its table counts the steel by. The torsion constant is within 0.3%, the warping constant within 20% and the shear centre (32) near, by the two flanges with their plates.
            int[] at = [12, 13, 17, 28, 30, 32, 35, 36, 37, 39, 40, 41, 42, 43, 44, 45, 46, 68];
            foreach (var (name, own) in new (string, double[])[]
            {
                ("CPM-CV1", [518, 220, 200, 59.19414894, 188.9865586, 117.8456429, 2882248.129, 656170526.4, 37344333.33, 5201.641717, 9851.626553, 3284040.597, 2062170.309, 339493.9394, 339493.9394, 2729960.002, 549500, 1.947918646e+12]),
                ("CPM-CV2", [536, 200, 250, -7.139186296, -21.99802209, -87.05032954, 4805703.864, 969693464.8, 51925666.67, 5373.050066, 13218.8464, 3524374.255, 3717282.987, 415405.3333, 415405.3333, 4060360, 743700, 3.865625824e+12]),
            })
            {
                var s = after.First(x => x.Field("Name")!.Text == name);
                Check(s.Field("Shape")!.Number == 23 && s.Field("BuiltUpItems")!.Items!.Count == (name == "CPM-CV1" ? 2 : 3), $"{name}'s parts");
                var off = at.Select((f, i) => (f, Ours: s.Items![f].Double, Own: own[i])).Where(x => Math.Abs(x.Ours - x.Own) > x.f switch { 35 => 0.003, 32 => 0.4, 68 => 0.2, _ => 1e-6 } * Math.Max(1, Math.Abs(x.Own))).Select(x => $"/{x.f}: {x.Ours:G10}, ETABS's {x.Own:G10}").ToList();
                Check(off.Count == 0, name + "\n" + string.Join("\n", off));
            }
            // ETABS's own custom steel joist CJ2 (F22): depth, chord widths, centre, plastic axis, torsion constant (within 2%), inertias, shear areas, moduli.
            {
                var s = after.First(x => x.Field("Name")!.Text == "CPM-CJ2");
                var off = new (int At, double Own)[] { (12, 900), (13, 152.4), (14, 12.7), (15, 25), (17, 152.4), (18, 6.35), (28, 121.89842593697472), (30, 397.57913478403896), (33, (3548.38 + 1854.835) / 2), (35, 527933.8978345053), (36, 901084965.5311193),
                    (37, 5736503.586290836), (39, 5888.500709567232), (40, 3453.5374992559355), (41, 2746359.776250355), (42, 1575603.1572474064), (43, 75282.19929515533), (45, 1841759.3032673302), (46, 126230.92287798076), (47, 391.1834800490025), (52, 90) }
                    .Where(x => Math.Abs(s.Items![x.At].Double / x.Own - 1) > x.At switch { 35 => 0.02, 40 => 1e-4, _ => 1e-6 }).Select(x => $"/{x.At}: {s.Items![x.At].Double:G10}, ETABS's {x.Own:G10}").ToList();
                Check(off.Count == 0 && s.Field("Shape")!.Number == 63 && s.Field("Polygons")!.Items!.Count == 5, "CPM-CJ2\n" + string.Join("\n", off));
                int Place(string of) => after.FindIndex(x => x.Field("Name")!.Text == of) + 1;
                Check(s.Field("Roots")!.Items![0].Number == Place("CPM-2LA") && s.Field("Roots")!.Items![1].Number == Place("CPM-2LB") && s.Items![85].Number == Place("CPM-ROD"), "CPM-CJ2's chords and web");
            }
            var back = EdbSave.Open(output);
            Check(PropertyDefs.FrameExtras(back.FrameSections.Find(f => f.Name == "CPM-CE2")!)["HoleDiameter"] == "350", "read back");
            Check(PropertyDefs.FrameExtras(back.FrameSections.Find(f => f.Name == "CPM-CJ2")!) is var joist && joist["TrussType"] == "Pratt" && joist["WebMembers"] == "CPM-ROD" && joist["PanelWidth"] == "500", "the joist read back");
            // The steel inside an encased column is named a second time, by the place ETABS's own form and .e2k go by; it follows a section deleted before it.
            static int Inside(List<Value> list) => BitConverter.ToInt32(list.First(x => x.Field("Name")!.Text == "CPM-ER").Items![83].Bytes, 2);
            Check(Inside(after) == after.FindIndex(x => x.Field("Name")!.Text == "CPM-RI2") + 1, $"the steel inside is number {Inside(after)}");
            back.FrameSections.RemoveAll(f => f.Name is "CPM-RI" or "CPM-CA2" or "CPM-CE2" or "CPM-CV1" or "CPM-CV2");
            var fewer = Path.Combine(Path.GetTempPath(), "cpm-cut-fewer.EDB");
            r = EdbSave.Save(output, back, fewer);
            Check(r.Written, "deleted, not written: " + string.Join(" | ", r.Refused));
            after = ProgramModel.Open(ProgramFile.Read(fewer)).Section(2).Field("FrameSections")!.Items!;
            Check(Inside(after) == after.FindIndex(x => x.Field("Name")!.Text == "CPM-RI2") + 1, "after a section before it was deleted");
            File.Delete(fewer);
            File.Delete(path); File.Delete(output);
        });
    }
}
