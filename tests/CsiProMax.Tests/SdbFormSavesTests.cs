using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using CsiProMax.S2k;

/// <summary>What the saves of 2026-12-31 from SAP2000 26.3's own forms showed (NOT-PROVEN's SAP2000 list): the small ones without a file, and with CPM_SAP_FORMS=a flat folder of
/// clicks-1.zip and clicks-2.zip (pc-captures/one-check/results/CLICKS) the files themselves.</summary>
static class SdbFormSavesTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static Dictionary<string, List<Dictionary<string, string>>> Tables(string sdb) => CsiTableText.Parse(S2kWriter.Write(SdbSave.Open(sdb)).Text)
        .ToDictionary(t => t.Key, t => t.Value.Select(r => new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase)).ToList(), StringComparer.OrdinalIgnoreCase);

    static string Text(IEnumerable<IReadOnlyDictionary<string, string>> rows) => string.Join("\n", rows.Select(r => string.Join(" ", r.Where(x => x.Value.Length > 0 && x.Key != "GUID").Select(x => $"{x.Key}={x.Value}").Order(StringComparer.Ordinal))).Order(StringComparer.Ordinal));

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sap2000 hinges: a frame hinge's results are read empty and after a run, so a model with a hinge that has run opens (NSET1, SAP2000 26.3, 2027-01-02)", () =>
        {
            // Two records in one list: one of a model not run (P12, all 0) and one of a model run, as NSET1 has them.
            static byte[] Rec(bool run)
            {
                using var o = new MemoryStream(); var w = new BinaryWriter(o);
                w.Write((byte)1); w.Write((byte)18); w.Write("S_FrameHingeResult"u8); w.Write(3);
                foreach (var size in new[] { 4, 4, 8, 8 }) { w.Write((byte)(run ? 1 : 0)); if (run) { w.Write(6); w.Write(new byte[6 * size]); } }
                w.Write(new byte[24]); w.Write(run ? 1 : 0);
                return o.ToArray();
            }
            byte[] data = [1, 2, 0, 0, 0, .. Rec(false), .. Rec(true)];
            var line = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "CsiProMax.Core", "Seeds", "layouts-sap2000.txt")).Single(l => l.StartsWith("S_FrameHingeResult@3:", StringComparison.Ordinal));
            Check(new RecordReader(data, RecordLayouts.Parse("Section@1: L(o):Results\n" + line), 2622).CheckSection(1, 0, data.Length), "the results");
        });
        yield return ("sap2000 combinations: a design's number in the file is SAP2000's own, 7 for aluminum and 8 for cold formed", () =>
        {
            Check(SdbEdits.DesignNumber("Steel") == 1 && SdbEdits.DesignNumber("Concrete") == 2 && SdbEdits.DesignNumber("Aluminum") == 7 && SdbEdits.DesignNumber("Cold Formed") == 8, "numbers");
        });
        yield return ("sap2000 sections: a shape SAP2000 saved the same is not called not proven, and the rest says how near it is", () =>
        {
            Dictionary<string, string> Of(params (string, string)[] f) => f.ToDictionary(x => x.Item1, x => x.Item2);
            Check(SdbSave.ShapeUnproven("Box/Tube", Of(("t3", "0.3"), ("t2", "0.2"), ("tf", "0.01"), ("tw", "0.01"))) is null, "a tube with square corners");
            Check(SdbSave.ShapeUnproven("Box/Tube", Of(("FilletRadius", "0.02"))) is { } tube && tube.Contains("0.1%"), "a tube with round ones");
            Check(SdbSave.ShapeUnproven("Tee", Of(("FilletRadius", "0.02"))) is null, "a tee's fillet is SAP2000's own");
            Check(SdbSave.ShapeUnproven("Channel", Of(("t3", "0.3"), ("tf", "0.0107"), ("FilletRadius", "0.012"))) is null, "a channel whose fillet ends between two slices");
            Check(SdbSave.ShapeUnproven("Channel", Of(("t3", "0.3"), ("tf", "0.012"), ("FilletRadius", "0.012"))) is { }, "a channel whose fillet ends on one");
        });
        yield return ("sap2000 sections: a fillet in a model in mm or inches is drawn as SAP2000 draws it there", () =>
        {
            // SAP2000 26.3's own values (Q04-millimetres and Q04-inches, 2026-12-31).
            foreach (var (code, metre, sizes, area, i33) in new (long, double, string, double, double)[]
            {
                (1, 1000, "t3=400 t2=200 tf=16 tw=10 t2b=200 tfb=16 FilletRadius=21", 10493.892850615965, 290873048.1530375), (2, 1000, "t3=300 t2=100 tf=16 tw=10 FilletRadius=14", 5978, 82305738.11603895),
                (6, 1000, "t3=300 t2=200 tf=12 tw=12 FilletRadius=20", 11123.558389853359, 135131749.0857942), (1, 1 / 0.0254, "t3=16 t2=8 tf=0.7 tw=0.4 t2b=8 tfb=0.7 FilletRadius=0.8", 17.68, 791.9716756069258),
                (6, 1, "t3=0.3 t2=0.2 tf=0.012 tw=0.012 FilletRadius=0.02", 0.011118297101099829, 0.0001350223337880244),
            })
            {
                using var unit = new SdbSave.FilletUnits(metre);
                var f = SdbSave.ShapedFields(code, sizes.Split(' ').ToDictionary(x => x.Split('=')[0], x => x.Split('=')[1]))!;
                Check(Math.Abs(f["Area"] / area - 1) < 1e-6 && Math.Abs(f["I33"] / i33 - 1) < 1e-6, $"{sizes}: {f["Area"]:R} and {f["I33"]:R}, SAP2000 {area:R} and {i33:R}");
            }
        });
        yield return ("sap2000 new model from a file: a moving load case stays without its lanes, and is read back so", () =>
        {
            var m = Templates.ConcreteFrame("Moving", [6, 6], [5], 1, 3.2);
            m.Target = "sap2000";
            var beam = m.LineAssigns.First(a => m.Line(a.Label)?.Kind == LineKind.Beam);
            ExtrasDefs.SetVehicle(m, "TRUCK", "", 1, [new Axle { Load = 35 }, new Axle { Load = 145, Spacing = 4.3 }], 0);
            ExtrasDefs.SetVehicleClass(m, "CLASS1", [new ClassVehicle { Vehicle = "TRUCK", Scale = 1 }]);
            ExtrasDefs.SetLane(m, "L1", [beam.Label + "@" + beam.Story], 0, 3);
            ExtrasDefs.SetMovingCase(m, "MOVE", [new MovingAssign { Class = "CLASS1", Lanes = ["L1"], Scale = 1.2, MinLoaded = 1 }]);
            BlankFiles.NoObjects(m);
            Check(m.LineAssigns.Count == 0 && m.Extras!.Lanes.Count == 0, "the frames and their lane go");
            var t = CsiTableText.Parse(S2kWriter.Write(m).Text);
            Check(!t.ContainsKey("CASE - MOVING LOAD 2 - LANES LOADED") && !t.ContainsKey("LANE DEFINITION DATA"), "no lane is named");
            var row = t["CASE - MOVING LOAD 1 - LANE ASSIGNMENTS"].Single();
            Check(row["VehClass"] == "CLASS1" && row["ScaleFactor"] == "1.2" && row["MaxLoaded"] == "1", "the case keeps its vehicles");
            Check(S2kReader.Read(S2kWriter.Write(m).Text, "x").Model.Extras!.MovingCases.Single().Assignments.Single() is { Class: "CLASS1", Lanes.Count: 0 }, "read back");
            try { ExtrasDefs.SetMovingCase(m, "BY HAND", [new MovingAssign { Class = "CLASS1", Lanes = [] }]); } catch (ArgumentException) { return; }
            throw new Exception("one made by hand still needs a lane");
        });
        if (Environment.GetEnvironmentVariable("CPM_SAP_FORMS") is not { Length: > 0 } folder) yield break;
        foreach (var (name, table) in new[] { ("16-solid", "SOLID LOADS - GRAVITY"), ("16-solid", "SOLID LOADS - SURFACE PRESSURE"), ("13-new", "CASE - MOVING LOAD 1 - LANE ASSIGNMENTS") })
        {
            var path = Path.Combine(folder, name + ".sdb");
            if (!File.Exists(path)) continue;
            yield return ($"sap2000 form saves: {name} opens and has SAP2000's own rows of {table}, which can be changed and taken out", () =>
            {
                var now = Tables(path);
                foreach (var r in now[table]) r.Remove("NumLanes");
                Check(Text(now[table]) == Text(CsiTableText.Parse(File.ReadAllText(Path.ChangeExtension(path, ".$2k")))[table]), "other rows:\n" + Text(now[table]));
                if (name == "13-new") return;
                var to = Path.Combine(Path.GetTempPath(), $"cpm-{Guid.NewGuid():N}.sdb");
                try
                {
                    var (field, value) = table.Contains("GRAVITY") ? ("MultiplierX", "0.7") : ("Pressure", "2.5");
                    now[table][0][field] = value;
                    var saved = SdbSave.Save(path, now, to);
                    Check(saved.Written, string.Join("; ", saved.Refused));
                    Check(Tables(to)[table].Any(r => r[field] == value), "the change is not in the file");
                    now[table].Clear();
                    saved = SdbSave.Save(path, now, to);
                    Check(saved.Written && !Tables(to).ContainsKey(table), "still there: " + string.Join("; ", saved.Refused));
                }
                finally { File.Delete(to); }
            });
        }
        if (Path.Combine(folder, "06-named.sdb") is var set && File.Exists(set))
            yield return ("sap2000 form saves: the named set of load cases to run opens as SAP2000 says it, and is changed, added and deleted in the file", () =>
            {
                const string table = "Named Sets - Run Analysis";
                List<Dictionary<string, string>> Rows(string sdb) => SdbSave.Open(sdb).DefinitionTables?.FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? [];
                var sap = CsiTableText.Parse(File.ReadAllText(Path.ChangeExtension(set, ".$2k")))["NAMED SETS - RUN ANALYSIS"];
                Check(Text(Rows(set)) == Text(sap), "other rows:\n" + Text(Rows(set)));
                var to = Path.Combine(Path.GetTempPath(), $"cpm-{Guid.NewGuid():N}.sdb");
                try
                {
                    var m = SdbSave.Open(set);
                    DefineTables.Set(m, table, "Q-RUN", [new() { ["LoadCase"] = "DEAD", ["Action"] = "Do Not Run" }, new() { ["LoadCase"] = "LIVE", ["Action"] = "Run" }]);
                    DefineTables.Set(m, table, "TWO", [new() { ["LoadCase"] = "LIVE", ["Action"] = "Run" }]);
                    var saved = SdbSave.Save(set, m, to);
                    Check(saved.Written && Rows(to).Count == 3 && Rows(to).Single(r => r["RANamedSet"] == "Q-RUN" && r["LoadCase"] == "DEAD")["Action"] == "Do Not Run", "changed and added: " + string.Join("; ", saved.Refused) + Text(Rows(to)));
                    // The form's two choices, in SAP2000's words for the numbers of NSET1 (2027-01-02): on the first case's row alone.
                    DefineTables.Set(m, table, "Q-RUN", [new() { ["LoadCase"] = "DEAD", ["Action"] = "Run", ["MonitorOpt"] = "Never Show", ["ShowMsgOpt"] = "Always" }, new() { ["LoadCase"] = "LIVE", ["Action"] = "Run" }]);
                    DefineTables.Set(m, table, "TWO", [new() { ["LoadCase"] = "LIVE", ["Action"] = "Run", ["MonitorOpt"] = "Show After 10 Seconds", ["ShowMsgOpt"] = "If Errors or Warnings" }]);
                    saved = SdbSave.Save(set, m, to);
                    string Said(string name, string load) => Rows(to).Single(r => r["RANamedSet"] == name && r["LoadCase"] == load) is var r ? r.GetValueOrDefault("MonitorOpt") + "|" + r.GetValueOrDefault("ShowMsgOpt") : "";
                    Check(saved.Written && Said("Q-RUN", "DEAD") == "Never Show|Always" && Said("Q-RUN", "LIVE") == "|" && Said("TWO", "LIVE") == "Show After 10 Seconds|If Errors or Warnings", "the choices: " + string.Join("; ", saved.Refused) + Text(Rows(to)));
                    DefineTables.Set(m, table, "Q-RUN", []);
                    DefineTables.Set(m, table, "TWO", []);
                    saved = SdbSave.Save(set, m, to);
                    Check(saved.Written && Rows(to).Count == 0, "deleted: " + string.Join("; ", saved.Refused) + Text(Rows(to)));
                }
                finally { File.Delete(to); }
            });
    }
}
