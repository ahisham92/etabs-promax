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

        yield return ("edb steel outlines: a castellated, a cellular and a precast section the Engine adds are ETABS's own shapes with ETABS's own values (NPZ9)", () =>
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
            var back = EdbSave.Open(output);
            Check(PropertyDefs.FrameExtras(back.FrameSections.Find(f => f.Name == "CPM-CE2")!)["HoleDiameter"] == "350", "read back");
            // The steel inside an encased column is named a second time, by the place ETABS's own form and .e2k go by; it follows a section deleted before it.
            static int Inside(List<Value> list) => BitConverter.ToInt32(list.First(x => x.Field("Name")!.Text == "CPM-ER").Items![83].Bytes, 2);
            Check(Inside(after) == after.FindIndex(x => x.Field("Name")!.Text == "CPM-RI2") + 1, $"the steel inside is number {Inside(after)}");
            back.FrameSections.RemoveAll(f => f.Name is "CPM-RI" or "CPM-CA2" or "CPM-CE2");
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
