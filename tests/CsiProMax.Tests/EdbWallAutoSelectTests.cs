using CsiProMax.ProgramFiles;

/// <summary>Wall auto select lists and a new wall property written as ETABS 23.2 saved them (samples/defs-L,
/// 2026-12-05): L13a is 00-base plus wall CPM-W250, L13 is L13a plus list CPM-WAS of Wall1 and CPM-W250 starting at
/// Wall1. Needs CPM_EDB_SAMPLES = the samples folder of edb-older-versions.</summary>
static class EdbWallAutoSelectTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>What is left after save noise: GUIDs aside, the window, detailing and save log sections, the frame section
    /// colours ETABS turns on every save, and J's last digits.</summary>
    static List<ProgramFileDiff.Difference> Real(ProgramModel ours, ProgramModel theirs) =>
        ProgramFileDiff.Of(ours, theirs, new HashSet<int> { 9, 10, 11 })
            .Where(d => !(d.Path.Contains("/FrameSection@19/") && (d.Path.EndsWith("/Color") || d.Path.EndsWith("/J") && LastDigits(d.Ours, d.Theirs)))).ToList();

    static bool LastDigits(string a, string b) =>
        double.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)
        && double.TryParse(b, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y)
        && Math.Abs(x - y) <= 1e-12 * Math.Max(Math.Abs(x), Math.Abs(y));

    static string Say(List<ProgramFileDiff.Difference> d) => $"{d.Count} differences, first {string.Join("; ", d.Take(6).Select(x => $"{x.Section}{x.Path}: {x.Ours} | {x.Theirs}"))}";

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "defs-L", "L13-wall-autoselect.EDB"))) yield break;
        var dir = Path.Combine(samples, "defs-L");
        string L(string n) => Path.Combine(dir, n + ".EDB");

        // The number the program fills in later is field 46 (edits2/19: SLAB200 1281, ETABS's new SLAB250 0); the auto select
        // fields moved it from 45, and a slab copied with it kept would carry its sibling's.
        if (File.Exists(Path.Combine(samples, "edits2", "19-slab-SLAB250.EDB")))
            yield return ("edb edits: a new slab property clears field 46 as ETABS's SLAB250 has it (edits2/19)", () =>
            {
                var m = ProgramModel.Open(Path.Combine(samples, "edits2", "19-slab-SLAB250.EDB"));
                new EdbEdits(m).AddSlabProperty("CPM-S250", "SLAB200", 0.25);
                var shells = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(2).Field("Shells")!.Items!;
                var (ours, theirs) = (shells[^1].Items!, shells.First(x => x.Field("Name")!.Text == "SLAB250").Items!);
                if (ours[46].Number != theirs[46].Number || ours[47].Number != theirs[47].Number) throw new Exception($"fields 46/47 {ours[46].Number}/{ours[47].Number}, SLAB250 {theirs[46].Number}/{theirs[47].Number}");
            });
        yield return ("edb edits: wall auto select list CPM-WAS into L13a gives L13 record for record", () =>
        {
            var model = ProgramModel.Open(L("L13a-wall-w250"));
            new EdbEdits(model).AddWallAutoSelectList("CPM-WAS", "Wall1", ["Wall1", "CPM-W250"]);
            var back = ProgramModel.Open(ProgramFile.Read(model.Write()));
            var left = Real(back, ProgramModel.Open(L("L13-wall-autoselect")));
            Check(left.Count == 0, Say(left));
        });

        yield return ("edb model: L13's wall auto select list reads as ETABS's .e2k lines", () =>
        {
            var text = CsiProMax.E2k.E2kWriter.Write(EdbModel.Read(ProgramFile.Read(L("L13-wall-autoselect"))));
            var lines = text.Split('\n').Select(l => string.Join(" ", CsiProMax.E2k.E2kText.Tokenize(l.Trim()))).ToList();
            Check(lines.Contains("SHELLPROP \"CPM-WAS\" PROPTYPE \"Wall\" AUTOSELECTLIST \"Yes\" AUTOSELECTWALLSTARTPROP \"Wall1\""), "no AUTOSELECTLIST line");
            Check(lines.Contains("SHELLPROP \"CPM-WAS\" AUTOSELECTWALLSECTION \"Wall1\" \"CPM-W250\""), "no AUTOSELECTWALLSECTION line");
            var rows = CsiProMax.CsiTables.EtabsTableRows.Of(EdbModel.Read(ProgramFile.Read(L("L13-wall-autoselect"))))["Wall Property Definitions - Auto Select List"];
            Check(rows.Count == 2 && rows[0]["IncludedPrp"] == "Wall1" && rows[0]["StartProp"] == "Wall1" && rows[0]["Color"] == "Gray8Dark" && rows[1]["IncludedPrp"] == "CPM-W250" && !rows[1].ContainsKey("StartProp"),
                "rows: " + string.Join(" | ", rows.Select(r => string.Join(",", r))));
        });

        yield return ("edb edits: wall CPM-W250 into L00 is L13a's record (GUID and colour aside)", () =>
        {
            var model = ProgramModel.Open(L("L00-baseline"));
            new EdbEdits(model).AddWallProperty("CPM-W250", "Wall1", 250);
            var back = ProgramModel.Open(ProgramFile.Read(model.Write()));
            var ours = back.Section(2).Field("Shells")!.Items!;
            var theirs = ProgramModel.Open(L("L13a-wall-w250")).Section(2).Field("Shells")!.Items!;
            Check(ours.Count == theirs.Count, $"{ours.Count} shell properties, ETABS {theirs.Count}");
            var a = ProgramFileDiff.Dump(back, 2, "/Shells/5/").Where(l => !l.Contains("/Guid:") && !l.Contains("/Color:")).ToList();
            var b = ProgramFileDiff.Dump(ProgramModel.Open(L("L13a-wall-w250")), 2, "/Shells/5/").Where(l => !l.Contains("/Guid:") && !l.Contains("/Color:")).ToList();
            Check(a.Count > 50 && a.SequenceEqual(b), "first difference: " + a.Zip(b).FirstOrDefault(p => p.First != p.Second));
        });

        yield return ("edb save: the Engine's L13 model saved into L13a writes wall auto select list CPM-WAS; other lists refused", () =>
        {
            // As the Engine's define_shell_section and its table rows give it: the .e2k lines ETABS wrote for L13 and its rows,
            // sent Cyan as L13's were.
            var target = EdbSave.Open(L("L13a-wall-w250"));
            target.ShellSections.Add(new CsiProMax.Model.ShellSection { Name = "CPM-WAS", Lines = [["PROPTYPE", "\"Wall\"", "AUTOSELECTLIST", "\"Yes\"", "AUTOSELECTWALLSTARTPROP", "\"Wall1\""], ["AUTOSELECTWALLSECTION", "\"Wall1\"", "\"CPM-W250\""]] });
            var rows = new List<Dictionary<string, string>> { new() { ["Name"] = "CPM-WAS", ["IncludedPrp"] = "Wall1", ["StartProp"] = "Wall1", ["Color"] = "Cyan" }, new() { ["Name"] = "CPM-WAS", ["IncludedPrp"] = "CPM-W250" } };
            target.DefinitionTables ??= [];
            target.DefinitionTables["Wall Property Definitions - Auto Select List"] = rows;
            var before = EdbSave.Open(L("L13a-wall-w250"));
            Check(EdbSave.TableRowRefusals(before, target).Count == 0, "rows refused: " + string.Join("; ", EdbSave.TableRowRefusals(before, target)));
            rows[0]["Color"] = "Red";
            Check(EdbSave.TableRowRefusals(before, target).Count == 1, "a red list was not refused");
            rows[0]["Color"] = "Cyan";
            var output = Path.Combine(Path.GetTempPath(), "cpm-edbsave-wall-autoselect.EDB");
            var r = EdbSave.Save(L("L13a-wall-w250"), target, output);
            Check(r.Written, "refused: " + string.Join("; ", r.Refused));
            Check(r.Edits.Any(e => e.Contains("wall auto select list CPM-WAS")), "edits: " + string.Join("; ", r.Edits));
            var left = Real(ProgramModel.Open(output), ProgramModel.Open(L("L13-wall-autoselect")));
            Check(left.Count == 0, Say(left));

            var e = new EdbEdits(ProgramModel.Open(L("L13a-wall-w250")));
            Refused(() => e.AddWallAutoSelectList("X", "SLAB200", ["Wall1", "SLAB200"]), "only plain wall");
            Refused(() => e.AddWallAutoSelectList("X", "Plank1", ["Wall1"]), "not in the list");
            var l13 = new EdbEdits(ProgramModel.Open(L("L13-wall-autoselect")));
            Refused(() => l13.DeleteShellProperty("CPM-W250"), "auto select list CPM-WAS");
            Refused(() => l13.DeleteShellProperty("CPM-WAS"), "deleting wall auto select list");
            Refused(() => l13.AddWallAutoSelectList("Y", "CPM-WAS", ["CPM-WAS"]), "only plain wall");
        });
    }

    static void Refused(Action a, string words)
    {
        try { a(); }
        catch (Exception x) when (x.Message.Contains(words)) { return; }
        throw new Exception("not refused: " + words);
    }
}
