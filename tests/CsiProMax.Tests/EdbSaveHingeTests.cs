using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The hinge forms' saves into an .EDB, one after another, as the every-button test makes them on Ahmed's run copy
/// (Ahmed 2026-12-06: 0 refusals): each hinge is written once and the next save does not add it again, the field
/// step's CPM-H1 is a whole hinge, and a fiber's SSC1 is written as ETABS 23.2 saved it in I02 (no curve of its own).
/// CPM_BIG_TEST = the run copy's folder; CPM_EDB_SAMPLES = the samples folder of edb-older-versions.
/// </summary>
static class EdbSaveHingeTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>The form's hinges with a concrete material of the model in place of {mat}.</summary>
    static List<(string Table, string Name, List<Dictionary<string, string>> Rows)> Forms(string material) =>
        CsiProMax.Assistant.Etabs.EtabsHingeRoundTrip.All().Select(h => (h.Table, h.Name, h.Rows.Select(r =>
        {
            var row = new Dictionary<string, string>(r) { ["Name"] = h.Name };
            if (row.ContainsKey("Material")) row["Material"] = material;
            return row;
        }).ToList())).ToList();

    static void Put(StructuralModel m, string table, List<Dictionary<string, string>> rows)
    {
        m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
        if (!m.DefinitionTables.TryGetValue(table, out var list)) m.DefinitionTables[table] = list = [];
        list.AddRange(rows.Select(r => new Dictionary<string, string>(r)));
    }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } samples && File.Exists(Path.Combine(samples, "defs-I", "I02-hinges.EDB")) && File.Exists(Path.Combine(samples, "defs-L", "L00-baseline.EDB")))
            yield return ("edb save hinges: fiber hinges with SSC1 written as ETABS 23.2 saved I02 (no curve of the fiber's own)", () =>
            {
                var i02 = ProgramModel.Open(Path.Combine(samples, "defs-I", "I02-hinges.EDB"));
                var mine = ProgramModel.Open(Path.Combine(samples, "defs-L", "L00-baseline.EDB"));
                var model = new StructuralModel();
                // I02 sent the rows in kN and m; the file (and the Engine's model of it) is in N and mm, as ETABS divides.
                static string Mm(string v, double f) => (double.Parse(v, System.Globalization.CultureInfo.InvariantCulture) / f).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                foreach (var (table, name, rows) in Forms("4000Psi").Where(h => h.Name is "CPM-FH-F3" or "CPM-FH-F23"))
                {
                    foreach (var r in rows)
                    {
                        r["Area"] = Mm(r["Area"], 1e-6);
                        foreach (var k in new[] { "Coord2", "Coord3" }) if (r.TryGetValue(k, out var c)) r[k] = Mm(c, 0.001);
                    }
                    Put(model, table, rows);
                    var h = EdbSave.FiberHingeFromRows(model, name, out var why);
                    Check(h is not null, name + ": " + why);
                    new EdbEdits(mine).AddFiberHinge(name, h!);
                }
                var back = ProgramModel.Open(ProgramFile.Read(mine.Write()));
                static List<string> Flat(Value v) { var o = new List<string>(); void F(Value x) { if (x.Items is not null) foreach (var y in x.Items) F(y); else if (x.Name is not ("Guid" or "GUID")) o.Add(Convert.ToHexString(x.Bytes)); } F(v); return o; }
                foreach (var name in new[] { "CPM-FH-F3", "CPM-FH-F23" })
                {
                    Value H(ProgramModel p) => p.Section(6).Items![11].Items!.Single(x => x.Field("Name")!.Text == name);
                    var (a, b) = (Flat(H(back)), Flat(H(i02)));
                    var at = Enumerable.Range(0, Math.Min(a.Count, b.Count)).Where(i => a[i] != b[i]).ToList();
                    Check(a.Count == b.Count && at.Count == 0, $"{name}: {a.Count} values, I02 {b.Count}; differ at {string.Join(", ", at.Take(6).Select(i => $"{i}: {a[i]} | {b[i]}"))}");
                }
                var other = new StructuralModel();
                Put(other, "Hinge Definitions - Fiber PM3", [new() { ["Name"] = "X", ["Area"] = "1", ["Coord2"] = "0", ["Material"] = "4000Psi", ["SSCurve"] = "SSC2" }]);
                Check(EdbSave.FiberHingeFromRows(other, "X", out var ss) is null && ss!.Contains("SSC2"), "another curve name not refused: " + ss);
            });

        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is not { Length: > 0 } folder) yield break;
        var copy = Path.Combine(folder, "models", "run-copy.EDB");
        if (!File.Exists(copy)) yield break;

        // Every hinge form, then the field step's CPM-H1, each saved into the run copy as the every-command test saves
        // after each tool: every save writes, none adds a hinge the file already holds.
        yield return ("edb save hinges: every hinge form saved one after another into the run copy, each written once", () =>
        {
            var work = Path.Combine(Path.GetTempPath(), "cpm-edbsave-hinges-" + Guid.NewGuid().ToString("N") + ".EDB");
            File.Copy(copy, work, overwrite: true);
            try
            {
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                engine.Replace((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                var material = engine.Model.Materials.First(x => x.IsConcrete).Name;
                var forms = Forms(material);
                var m3 = forms.First(h => h.Table == "Hinge Definitions - Moment M3");
                forms.Add((m3.Table, "CPM-H1", m3.Rows.Select(r => new Dictionary<string, string>(r) { ["Name"] = "CPM-H1" }).ToList()));
                var failed = new List<string>();
                foreach (var (table, name, rows) in forms)
                {
                    Put(engine.Model, table, rows);
                    try { var said = engine.SaveIntoOpenedFile(); if (said is null || said.Contains("already holds")) failed.Add($"{name}: not written ({said})"); }
                    catch (CsiProMax.Assistant.Etabs.EtabsException ex) { failed.Add($"{name}: {ex.Message}"); engine.Replace((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, ""); }
                }
                Check(failed.Count == 0, string.Join(" | ", failed));
                var names = ProgramModel.Open(work).Section(6).Items![11].Items!.Select(h => h.Field("Name")!.Text).ToList();
                Check(forms.All(f => names.Count(n => n == f.Name) == 1), "not each hinge once in the file: " + string.Join(", ", names.Where(n => n.StartsWith("CPM", StringComparison.Ordinal))));
                // Nothing changed since: the next save has nothing to write.
                var again = engine.SaveIntoOpenedFile();
                Check(again is not null && again.Contains("already holds"), "a save with no change wrote: " + again);
                // A hinge changed after the file holds it is changed in place (since 859a188f), so one side alone of a symmetric hinge is refused by its name.
                engine.Model.DefinitionTables!["Hinge Definitions - Moment M3"].First(r => r["Name"] == "CPM-H1" && r.ContainsKey("IOPos"))["IOPos"] = "1.6";
                try { engine.SaveIntoOpenedFile(); Check(false, "a changed hinge was written"); }
                catch (CsiProMax.Assistant.Etabs.EtabsException ex) { Check(ex.Message.Contains("hinge CPM-H1") && ex.Message.Contains("symmetric") && !ex.Message.Contains("second hinge"), "a changed hinge not named as a change: " + ex.Message); }
            }
            finally { File.Delete(work); }
        });
    }
}
