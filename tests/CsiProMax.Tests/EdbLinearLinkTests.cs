using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>The Engine's Link Property Data (Linear, coupled) and Acceptance Criteria (Force) forms (EtabsLinkRoundTrip:
/// CPM-LLIN), saved straight into the .EDB, must give the link record ETABS 23.2 saved from the same rows (defs-I/I01-links,
/// made from 00-base by ETABS's own table import, 2026-12-05). Needs CPM_EDB_SAMPLES = the samples folder of edb-older-versions.</summary>
static class EdbLinearLinkTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "defs-I", "I01-links.EDB"))) yield break;
        var etabsFile = Path.Combine(samples, "defs-I", "I01-links.EDB");
        var start = Path.Combine(samples, "edits", "00-base.EDB");
        if (!File.Exists(start)) yield break;

        // The forms' rows as the Engine sets them, in the file's units (N, mm; the forms give kN, m as I01's spec did).
        StructuralModel WithRows(Action<Dictionary<string, Dictionary<string, string>>>? change = null)
        {
            var model = EdbSave.Open(start);
            var forms = EtabsLinkRoundTrip.Forms.Where(f => f.Name == "CPM-LLIN").ToDictionary(f => f.Table, f => new Dictionary<string, string>(f.Rows.Single()));
            Check(forms.Count == 2, "the round trip's CPM-LLIN forms are not two");
            static void Times(Dictionary<string, string> r, double by, params string[] keys)
            {
                foreach (var k in keys)
                    if (r.TryGetValue(k, out var v) && CsiProMax.E2k.E2kText.TryNumber(v, out var x)) r[k] = CsiProMax.E2k.E2kText.Number(x * by);
            }
            var linear = forms[EtabsLinkTables.Prefix + "Linear"];
            Times(linear, 1000, "Weight", "DJ2", "DefLength");
            Times(linear, 1e6, "DefArea");
            var accept = forms[EtabsLinkTables.AcceptForce];
            Times(accept, 1000, accept.Keys.Where(k => k.Length > 2 && k[..2] is "IO" or "LS" or "CP").ToArray());
            change?.Invoke(forms);
            foreach (var (table, row) in forms) DefineTables.Set(model, table, "CPM-LLIN", [row]);
            EtabsLinkTables.Sync(model, "CPM-LLIN");
            return model;
        }

        static List<string> Record(string file) =>
            ProgramFileDiff.Dump(ProgramModel.Open(file), 2, "/Links/1/")
                .Where(l => !l.Contains("/Guid:") && !l.StartsWith("/Links/1/LinkProperty@8/30:", StringComparison.Ordinal)).ToList();

        yield return ("edb save linear link rows: CPM-LLIN's Linear (coupled, R3 fixed) and Acceptance Criteria - Force rows written as ETABS saved them (I01)", () =>
        {
            var model = WithRows();
            var refused = EdbSave.TableRowRefusals(EdbSave.Open(start), model);
            Check(refused.Count == 0, "rows refused: " + string.Join(" | ", refused));
            var output = Path.Combine(Path.GetTempPath(), "cpm-linear-link-rows.EDB");
            try
            {
                var r = EdbSave.Save(start, model, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                // Value for value as ETABS's own save of the same rows (its GUID and the colour ETABS picked aside).
                var (ours, theirs) = (Record(output), Record(etabsFile));
                Check(theirs.Count > 300 && theirs[0].EndsWith("\"CPM-LLIN\"", StringComparison.Ordinal), "I01's second link is not CPM-LLIN: " + theirs.FirstOrDefault());
                // ETABS's kN, m to N, mm leaves its last digits (1000.0000000000002): those are the same value.
                static bool Same(string a, string b) => a == b || a.Split(": ") is [var pa, var va] && b.Split(": ") is [var pb, var vb] && pa == pb
                    && CsiProMax.E2k.E2kText.TryNumber(va, out var x) && CsiProMax.E2k.E2kText.TryNumber(vb, out var y) && Math.Abs(x - y) <= 1e-12 * Math.Max(Math.Abs(x), Math.Abs(y));
                var differ = ours.Zip(theirs).Where(x => !Same(x.First, x.Second)).Select(x => x.First + " / ETABS " + x.Second).ToList(); // ETABS itself
                Check(ours.Count == theirs.Count && differ.Count == 0, $"{ours.Count} / {theirs.Count} values; " + string.Join(" | ", differ.Take(8)));
            }
            finally { File.Delete(output); }
        });

        // Every-button test 2026-12-06: the Linear row saved first, its Acceptance Criteria - Force row given after it and
        // saved into the file that has the link already (EdbSave.LinkAccept.cs): the record must still be I01's.
        yield return ("edb save linear link rows: acceptance criteria given after the link was saved go into its record as ETABS saved them (I01)", () =>
        {
            var full = WithRows();
            var first = WithRows(f => f.Remove(EtabsLinkTables.AcceptForce));
            var (one, two) = (Path.Combine(Path.GetTempPath(), "cpm-link-accept-1.EDB"), Path.Combine(Path.GetTempPath(), "cpm-link-accept-2.EDB"));
            try
            {
                var r = EdbSave.Save(start, first, one);
                Check(r.Written, "the link alone is not written: " + string.Join(" | ", r.Refused));
                var model = EdbSave.Open(one);
                foreach (var row in full.DefinitionTables![EtabsLinkTables.AcceptForce]) DefineTables.Set(model, EtabsLinkTables.AcceptForce, "CPM-LLIN", [row]);
                r = EdbSave.Save(one, model, two);
                Check(r.Written, "the criteria are not written: " + string.Join(" | ", r.Refused));
                var (ours, theirs) = (Record(two), Record(etabsFile));
                static bool Same(string a, string b) => a == b || a.Split(": ") is [var pa, var va] && b.Split(": ") is [var pb, var vb] && pa == pb
                    && CsiProMax.E2k.E2kText.TryNumber(va, out var x) && CsiProMax.E2k.E2kText.TryNumber(vb, out var y) && Math.Abs(x - y) <= 1e-12 * Math.Max(Math.Abs(x), Math.Abs(y));
                var differ = ours.Zip(theirs).Where(x => !Same(x.First, x.Second)).Select(x => x.First + " / ETABS " + x.Second).ToList(); // ETABS itself
                Check(ours.Count == theirs.Count && differ.Count == 0, $"{ours.Count} / {theirs.Count} values; " + string.Join(" | ", differ.Take(8)));
            }
            finally { File.Delete(one); File.Delete(two); }
        });

        // Every-command test on 00-base (mm) 2026-12-06: rows giving DefLength 1 and DefArea 1 (not the copied link's 1000 and
        // 1000000) refused every link. The length and area for line and area springs are written in the file's units and read back.
        yield return ("edb save linear link rows: a length and area for line and area springs other than the copied link's are written", () =>
        {
            var model = WithRows(f => { var l = f[EtabsLinkTables.Prefix + "Linear"]; l["DefLength"] = "250"; l["DefArea"] = "40000"; });
            var output = Path.Combine(Path.GetTempPath(), "cpm-linear-link-deflength.EDB");
            try
            {
                var r = EdbSave.Save(start, model, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                var f = ProgramModel.Open(output).Section(2).Field("Links")!.Items!.Single(x => x.Field("Name")?.Text == "CPM-LLIN").Items!;
                Check(f[34].Double == 250 && f[35].Double == 40000, $"fields 34 and 35 hold {f[34].Double}, {f[35].Double}");
            }
            finally { File.Delete(output); }
        });

        yield return ("edb save linear link rows: criteria on F2, symmetric criteria and a coupled term on a fixed direction are refused by name", () =>
        {
            foreach (var (what, change, expect) in new (string, Action<Dictionary<string, Dictionary<string, string>>>, string)[]
            {
                ("F2", f => { var a = f[EtabsLinkTables.AcceptForce]; a["F2"] = "Yes"; foreach (var l in new[] { "IOPos", "LSPos", "CPPos", "IONeg", "LSNeg", "CPNeg" }) a[l + "F2"] = "1000"; }, "Acceptance Criteria - Force"),
                ("symmetric", f => f[EtabsLinkTables.AcceptForce]["Symmetric"] = "Yes", "Acceptance Criteria - Force"),
                ("U1R3", f => f[EtabsLinkTables.Prefix + "Linear"]["StiffU1U6"] = "5", "Linear"),
            })
            {
                var model = WithRows(change);
                var refused = EdbSave.TableRowRefusals(EdbSave.Open(start), model);
                Check(refused.Any(x => x.Contains(expect) && x.Contains("CPM-LLIN")), what + ": " + string.Join(" | ", refused));
                Check(!EdbSave.Save(start, model, Path.Combine(Path.GetTempPath(), "cpm-linear-link-refused.EDB")).Written, what + ": written");
            }
        });
    }
}
