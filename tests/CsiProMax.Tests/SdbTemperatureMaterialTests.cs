using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// A SAP2000 26.3 temperature-dependent material (P4 save, 2026-12-14: CPM-TD, steel by the API at 20 and 200 C, E 2E7
/// and 1.8E7). Its record holds the first temperature where a plain material holds its only one, and then the whole
/// block of properties again for each other temperature. The sample is that one record, cut from P4.sdb's data.
/// </summary>
static class SdbTemperatureMaterialTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static byte[] Sample() => File.ReadAllBytes(Path.Combine(SourceText.Root(), "tests", "CsiProMax.Tests", "samples", "sap2000-temperature-material.bin"));

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("SAP2000 .SDB: a temperature-dependent material (P4 CPM-TD, 20 and 200 C) reads whole and writes back the same bytes", () =>
        {
            var bytes = Sample();
            var m = RecordLayouts.Shipped("SAP2000").ReadRecord(bytes);
            Check(m.Class == "S_Material" && m.Field("Name")!.Text == "CPM-TD", "the record is not material CPM-TD");
            Check(m.Field("TempDepend")!.Number == 1, "TempDepend is not 1");
            var first = m.Field("Temperatures")!;
            Check(first.Kind == Kind.FirstOfList && first.Columns == 2 && first.Items is [{ Class: "S_MT" } t20], "the list does not say 2 temperatures with the first one there");
            Check(first.Items![0].Field("Temperature")!.Double == 20, "the first temperature is not 20");
            Check(first.Items[0].Field("E")!.Items![0].Double == 2e7, "E at 20 C is not 2E7");
            var rest = m.Field("MoreTemperatures")!;
            Check(rest.Items is [{ Kind: Kind.Group } block], "there is not one more temperature block");
            var mt = rest.Items[0].Items!;
            Check(mt[0].Class == "S_MT" && mt[0].Field("Temperature")!.Double == 200 && mt[0].Field("E")!.Items![0].Double == 1.8e7, "the second block is not 200 C with E 1.8E7");
            Check(mt[1].Class == "S_MaterialPropertiesSteel", "the second block has no steel data after its S_MT");
            Check(m.Field("Standards")!.Class == "S_StandardsData", "the standards record does not come after the last block");
            using var written = new MemoryStream();
            RecordReader.Write(m, written);
            Check(written.ToArray().AsSpan().SequenceEqual(bytes), $"written back it is {written.Length} bytes, not the {bytes.Length} read, or not the same");
        });

        yield return ("SAP2000 .SDB: a plain material still reads its one temperature in Temperatures, with no more blocks", () =>
        {
            var bytes = Sample();
            var m = RecordLayouts.Shipped("SAP2000").ReadRecord(bytes);
            // The same record cut to one temperature: count 1, no second block (what every one-temperature material is).
            var first = m.Field("Temperatures")!;
            first.Columns = 1;
            m.Field("MoreTemperatures")!.Items!.Clear();
            using var written = new MemoryStream();
            RecordReader.Write(m, written);
            var again = RecordLayouts.Shipped("SAP2000").ReadRecord(written.ToArray());
            Check(again.Field("Temperatures")!.Items is [{ Class: "S_MT" }] && again.Field("MoreTemperatures")!.Items is { Count: 0 }, "one temperature did not read back as one");
            Check(again.Field("Damping")!.Class == "S_MaterialDamping" && again.Field("Standards")!.Class == "S_StandardsData", "the fields after the list moved");
        });

        yield return ("SAP2000 material temperatures: a material keeps its values at each temperature through the Engine, and one row when made plain again (Ahmed 2026-12-23)", () =>
        {
            var m = CsiProMax.S2k.S2kReader.Read(SapFilesWindowsTests.Small).Model;
            Dictionary<string, string> At(string t, params (string, string)[] more) => new(more.Select(x => KeyValuePair.Create(x.Item1, x.Item2))) { ["Temp"] = t };
            var c40 = m.Materials.First(x => x.Name == "C40");
            CsiProMax.Model.ProgramTables.SetMaterialTables(c40, new Dictionary<string, List<Dictionary<string, string>>>
            {
                [CsiProMax.Model.ProgramTables.SapTemperatures] = [At("200", ("E1", "18000000"), ("UnitWeight", "24"), ("Fc", "21000")), At("20", ("E1", "1"))],
            });
            Dictionary<string, List<Dictionary<string, string>>> Rows() => CsiProMax.CsiTables.CsiTableText.Parse(CsiProMax.S2k.S2kWriter.Write(m).Text);
            var t = Rows();
            var basic = t["MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES"].Where(r => r["Material"] == "C40").ToList();
            Check(t["MATERIAL PROPERTIES 01 - GENERAL"].First(r => r["Material"] == "C40")["TempDepend"] == "Yes", "the material is not temperature dependent");
            Check(t["MATERIAL PROPERTIES 01T - MATERIAL TEMPERATURES"].Where(r => r["Material"] == "C40").Select(r => r["Temp"]).SequenceEqual(["20", "200"]), "the temperatures are not 20 and 200");
            // The first temperature is the material itself; the shear modulus follows E.
            Check(basic is [var r20, var r200] && r20["E1"] == "30000000" && r200["E1"] == "18000000" && r200["G12"] == "7500000" && r200["UnitWeight"] == "24", "the values at each temperature are not the ones given");
            var again = CsiProMax.S2k.S2kReader.Read(CsiProMax.S2k.S2kWriter.Write(m).Text).Model;
            Check(again.Materials.First(x => x.Name == "C40").Tables![CsiProMax.Model.ProgramTables.SapTemperatures] is [var a, var b] && a["Temp"] == "20" && b["E1"] == "18000000" && b["Fc"] == "21000", "the temperatures did not read back");
            Check(!CsiProMax.Model.ProgramTables.MaterialRows(m).Keys.Any(k => k.Contains(CsiProMax.Model.ProgramTables.SapTemperatures)), "ETABS was given SAP2000's temperatures"); // ETABS itself
            m = again;
            CsiProMax.Model.ProgramTables.SetMaterialTables(m.Materials.First(x => x.Name == "C40"), new Dictionary<string, List<Dictionary<string, string>>> { [CsiProMax.Model.ProgramTables.SapTemperatures] = [] });
            t = Rows();
            Check(t["MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES"].Where(r => r["Material"] == "C40").ToList() is [var one] && !one.ContainsKey("Temp") && !(t.GetValueOrDefault("MATERIAL PROPERTIES 01T - MATERIAL TEMPERATURES") ?? []).Exists(r => r["Material"] == "C40"), "the plain material kept its temperatures: " + string.Join(" / ", t.Where(x => x.Key.StartsWith("MATERIAL PROPERTIES")).SelectMany(x => x.Value.Select(r => x.Key[20..24] + string.Join(",", r.Select(kv => kv.Key + "=" + kv.Value))))));
        });

        yield return ("SAP2000 constraints: an opened file's diaphragm changes its axis and loses its joints as a constraint of its own (form check 2026-12-23)", () =>
        {
            var text = SapFilesWindowsTests.Small.Replace("TABLE:  \"JOINT COORDINATES\"", """
                TABLE:  "CONSTRAINT DEFINITIONS - DIAPHRAGM"
                   Name=D1   CoordSys=GLOBAL   Axis=Z   MultiLevel=No
                   Name=DX   CoordSys=GLOBAL   Axis=X   MultiLevel=No

                TABLE:  "JOINT CONSTRAINT ASSIGNMENTS"
                   Joint=5   Constraint=D1
                   Joint=6   Constraint=D1
                   Joint=7   Constraint=DX

                TABLE:  "JOINT COORDINATES"
                """);
            var m = CsiProMax.S2k.S2kReader.Read(text).Model;
            Check(m.Extras?.Constraints.Find(c => c.Name == "DX") is { Axis: "X", Joints.Count: 1 }, "the diaphragm about X is not read as one");
            List<Dictionary<string, string>> Rows(string table) => CsiProMax.CsiTables.CsiTableText.Parse(CsiProMax.S2k.S2kWriter.Write(m).Text).GetValueOrDefault(table) ?? [];
            CsiProMax.Model.ExtrasDefs.SetConstraint(m, "D1", "Diaphragm", "Y", null, 0);
            var rows = Rows("CONSTRAINT DEFINITIONS - DIAPHRAGM").Where(r => r["Name"] == "D1").ToList();
            Check(rows is [var d1] && d1["Axis"] == "Y", "D1 is not about Y once: " + string.Join(" / ", rows.Select(r => string.Join(",", r.Select(kv => kv.Key + "=" + kv.Value)))));
            Check(Rows("JOINT CONSTRAINT ASSIGNMENTS").Count(r => r["Constraint"] == "D1") == 2, "D1 lost joints");
            CsiProMax.Model.ExtrasDefs.DeleteConstraint(m, "D1");
            Check(!Rows("CONSTRAINT DEFINITIONS - DIAPHRAGM").Exists(r => r["Name"] == "D1") && !Rows("JOINT CONSTRAINT ASSIGNMENTS").Exists(r => r["Constraint"] == "D1"), "D1 is still there");
        });

        yield return ("SAP2000 forms: frequency domain history, NBCC 95 Other, the Chinese wind sources, user exposure widths and material temperatures are taken, not refused", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(page.Contains("function sapFrequencyIntegration(") && page.Contains("function sapTempRow("), "a form is missing");
            Check(page.Contains("after({ExpWidth: \"User\"}, rows)"), "user exposure widths are not kept");
            Check(!page.Contains("does not save properties at more than one temperature yet"), "the temperatures are still refused");
        });

        // The DB save's materials at several temperatures, changed and saved, when given.
        if (Environment.GetEnvironmentVariable("CPM_SAP_SAVES26") is { Length: > 0 } saves && File.Exists(Path.Combine(saves, "DB.sdb")))
            yield return ("SAP2000 .SDB: DB-TD-ST given a fourth temperature and then made plain, and A992Fy50 given two, save and read back (CPM_SAP_SAVES26)", () =>
            {
                const string temps = CsiProMax.Model.ProgramTables.SapTemperatures;
                var from = Path.Combine(saves, "DB.sdb");
                var to = Path.Combine(Path.GetTempPath(), "cpm-td-" + Guid.NewGuid().ToString("N") + ".sdb");
                try
                {
                    var m = SdbSave.Open(from);
                    var st = m.Materials.First(x => x.Name == "DB-TD-ST").Tables!;
                    st[temps].Insert(2, new(st[temps][1]) { ["Temp"] = "200", ["E1"] = "1500000" });
                    var plain = m.Materials.First(x => x.Name == "A992Fy50");
                    CsiProMax.Model.ProgramTables.SetMaterialTables(plain, new Dictionary<string, List<Dictionary<string, string>>> { [temps] = [new() { ["Temp"] = "0" }, new() { ["Temp"] = "150", ["E1"] = "1600000" }] });
                    var r = SdbSave.Save(from, m, to);
                    Check(r.Written, "temperatures: " + string.Join("; ", r.Refused));
                    m = SdbSave.Open(to);
                    Check(m.Materials.First(x => x.Name == "DB-TD-ST").Tables![temps].Count == 4 && m.Materials.First(x => x.Name == "A992Fy50").Tables![temps][1]["E1"] == "1600000", "the temperatures are not in the file");
                    m.Materials.First(x => x.Name == "DB-TD-ST").Tables!.Remove(temps);
                    r = SdbSave.Save(to, m, to);
                    Check(r.Written, "plain again: " + string.Join("; ", r.Refused));
                }
                finally { File.Delete(to); }
            });

        // The whole P4.sdb (project files pc-captures/sap-forms/P4), when given: every section reads and writes back the same.
        if (Environment.GetEnvironmentVariable("CPM_SAP_P4") is { Length: > 0 } p4)
            yield return ("SAP2000 .SDB: P4.sdb opens for change (every section reads whole and writes back the same)", () =>
            {
                var model = ProgramModel.Open(p4);
                Check(model.Write().Length > 0, "P4.sdb did not write");
            });
        if (Environment.GetEnvironmentVariable("CPM_SAP_P4") is { Length: > 0 } p4b)

            yield return ("SAP2000 .SDB: P4's temperature-dependent material reads as SAP2000's own export gives it, one row per temperature", () =>
            {
                var tables = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(p4b)).Text);
                var export = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.ChangeExtension(p4b, ".$2k")));
                foreach (var table in new[] { "MATERIAL PROPERTIES 01 - GENERAL", "MATERIAL PROPERTIES 01T - MATERIAL TEMPERATURES", "MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES",
                    "MATERIAL PROPERTIES 03A - STEEL DATA", "MATERIAL PROPERTIES 03J - COUPLED NONLINEAR VON MISES DATA", "MATERIAL PROPERTIES 06 - DAMPING PARAMETERS", "MATERIAL PROPERTIES 09 - ACCEPTANCE CRITERIA" })
                {
                    var mine = tables[table].Where(r => r["Material"] == "CPM-TD").ToList();
                    var theirs = export[table].Where(r => r["Material"] == "CPM-TD").ToList();
                    Check(mine.Count == theirs.Count, $"{table}: {mine.Count} rows, the export has {theirs.Count}");
                    for (var i = 0; i < mine.Count; i++)
                        foreach (var (k, v) in theirs[i])
                        {
                            var got = mine[i].GetValueOrDefault(k) ?? "(none)";
                            var same = got == v || double.TryParse(got, System.Globalization.CultureInfo.InvariantCulture, out var a) && double.TryParse(v, System.Globalization.CultureInfo.InvariantCulture, out var b) && Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b));
                            Check(same, $"{table} row {i + 1} {k}: {got}, the export gives {v}");
                        }
                }
            });

        if (Environment.GetEnvironmentVariable("CPM_SAP_P4") is { Length: > 0 } p4c)
            yield return ("SAP2000 .SDB: P4's temperature-dependent material takes a table edit on each temperature's row, in that temperature's own block", () =>
            {
                const string basic = "MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES", damping = "MATERIAL PROPERTIES 06 - DAMPING PARAMETERS";
                var model = ProgramModel.Open(p4c);
                var e = new SdbEdits(model);
                var at20 = e.FindRow(basic, "Material", "CPM-TD", 0);
                var at200 = e.FindRow(basic, "Material", "CPM-TD", 1);
                Check(e.SetField(basic, at200, "UnitWeight", "8.5") == "Materials[" + e.SetField(basic, at20, "UnitWeight", "8.25").Split('[', ']')[1] + "].MoreTemperatures[0].MT.UnitWeight", "the 200 C row was not written into the second block");
                e.SetField(damping, e.FindRow(damping, "Material", "CPM-TD", 1), "ModalRatio", "0.04");
                var written = model.Write();
                var tables = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(written)).Text);
                var rows = tables[basic].Where(r => r["Material"] == "CPM-TD").ToList();
                Check(rows is [var r20, var r200] && r20["Temp"] == "20" && r20["UnitWeight"] == "8.25" && r200["Temp"] == "200" && r200["UnitWeight"] == "8.5", "the unit weights did not read back on their own rows");
                Check(rows[0]["E1"] == "20000000" && rows[1]["E1"] == "18000000", "the moduli moved");
                var damp = tables[damping].Where(r => r["Material"] == "CPM-TD").ToList();
                Check(damp[0]["ModalRatio"] == "0" && damp[1]["ModalRatio"] == "0.04", "the 200 C damping did not change alone");
                ProgramModel.Open(ProgramFile.Read(written));
            });
    }
}
