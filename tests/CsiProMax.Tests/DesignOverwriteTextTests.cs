using CsiProMax.Assistant.Etabs;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>The design overwrites in an exported .e2k (Ahmed 2026-12-24): a model opened from ETABS's .EDB says them in the
/// words ETABS's own .e2k of the same model has, and what has no word is named.</summary>
static class DesignOverwriteTextTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    /// <summary>The words of a text's design overwrites: "STEELDATA B6 BASE FY" and its value.</summary>
    static Dictionary<string, string> Words(IEnumerable<string> lines)
    {
        var words = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
            if (E2kText.Tokenize(line) is { Count: > 4 } t && (t[0] is "STEELDATA" or "CONCRETEDATA" or "COMPOSITEDATA" or "COMPOSITECOLUMNDATA" or "COMPOSITECOLUMNLDATA" or "PIERDATA" or "SPANDRELDATA" or "SLABFEMDESIGNOVERWRITES"))
                for (var i = 3; i + 1 < t.Count; i += 2) words[$"{t[0]} {E2kText.Unquote(t[1])} {E2kText.Unquote(t[2])} {t[i]}"] = E2kText.Unquote(t[i + 1]);
        return words;
    }

    static bool Same(string a, string b) => E2kText.TryNumber(a, out var x) && E2kText.TryNumber(b, out var y) ? Math.Abs(x - y) <= 2e-5 * Math.Max(Math.Abs(x), 1e-6) : a == b;

    static StructuralModel Small()
    {
        var m = new StructuralModel { Target = "etabs" };
        m.Stories.AddRange([new() { Name = "Base" }, new() { Name = "Story1", Height = 3 }]);
        m.LineAssigns.Add(new() { Label = "B1", Story = "Story1", Section = "S" });
        m.LineAssigns[0].Tables = new() { ["Concrete Beam Overwrites - ACI 318-19"] = [new() { ["UniqueName"] = "1", ["FrameType"] = "Sway Ordinary", ["LLRF"] = "0.8", ["LMajor"] = "Program Determined" }] };
        return m;
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("e2k export: a frame's own overwrites go in ETABS's words, after its preferences, and the others of its line stay", () =>
        {
            var m = Small();
            m.Passthrough.Add(new() { Heading = "CONCRETE DESIGN PREFERENCES", After = "", Lines = ["  CONCRETEPREFERENCE  CODE \"ACI 318-19\""] });
            m.Passthrough.Add(new() { Heading = "CONCRETE DESIGN OVERWRITES", After = "CONCRETE DESIGN PREFERENCES", Lines = ["  CONCRETEDATA  \"B1\"  \"Story1\"  LLRF 0.5  KMAJOR 2", "  CONCRETEDATA  \"B2\"  \"Story1\"  LLRF 0.5"] });
            var left = new List<string>();
            var words = Words(E2kWriter.Write(m, null, left).Split('\n'));
            Check(left.Count == 0, string.Join(" | ", left));
            Check(words["CONCRETEDATA B1 Story1 LLRF"] == "0.8" && words["CONCRETEDATA B1 Story1 TYPE"] == "ORDINARY" && words["CONCRETEDATA B1 Story1 KMAJOR"] == "2" && words["CONCRETEDATA B2 Story1 LLRF"] == "0.5" && words.Count == 4, string.Join(" | ", words));
            Check(Words(E2kWriter.Write(m).Split('\n'))["CONCRETEDATA B1 Story1 LLRF"] == "0.5", "the Engine's own text changed");
        });

        yield return ("e2k export: an overwrite ETABS's text has no known word for is named with its frame", () =>
        {
            var m = Small();
            m.LineAssigns[0].Tables!["Concrete Beam Overwrites - ACI 318-19"][0]["FrameType"] = "Sway Special";
            var left = new List<string>();
            var words = Words(E2kWriter.Write(m, null, left).Split('\n'));
            Check(left is [var said] && said.Contains("B1 at Story1") && said.Contains("FrameType Sway Special"), string.Join(" | ", left));
            Check(words.Count == 1 && words["CONCRETEDATA B1 Story1 LLRF"] == "0.8", string.Join(" | ", words));
        });

        yield return ("engine run: the design values an .EDB has no place for go into the program as rows of its own tables, each checked as it is read back", () =>
        {
            const string beams = "Composite Beam Design Overwrites - AISC 360-16", piers = "Shear Wall Pier Design Overwrites - Chinese 2010";
            var m = Small();
            m.LineAssigns[0].Tables = new() { [beams] = [new() { ["phiB"] = "0.9", ["DeckLeftWidthCond"] = "User Defined", ["DeckWidthLeft"] = "1.5" }] };
            m.DefinitionTables = new() { [piers] = [new() { ["Pier"] = "P1", ["Story"] = "Story1", ["LLRF"] = "0.8", ["EndDepth"] = "0.4" }] };
            ProgramForms.SetCode(m, "shear_wall", "Chinese 2010");
            var rows = DesignKept.Rows(m);
            Check(EtabsDesignAtRun.InUnits(rows[0].Values, "m", new() { ["DeckWidthLeft"] = "mm" }) is var mm && mm["DeckWidthLeft"] == "1500" && mm["DeckLeftWidthCond"] == "User Defined"
                && EtabsDesignAtRun.InUnits(rows[0].Values, "m", [])["DeckWidthLeft"] == "1.5", "a length goes in the unit the program's table is in");
            Check(rows is [{ Table: beams, Kind: "Label", Name: "B1", Story: "Story1", Values.Count: 2 }, { Table: piers, Kind: "Pier", Name: "P1", Story: "Story1", Values.Count: 1 }], string.Join(" | ", rows));
            Check(EtabsDesignAtRun.KeyOf(rows[0], "7") is { Count: 1 } frame && frame["UniqueName"] == "7" && EtabsDesignAtRun.KeyOf(rows[0], null) is null, "a frame goes by its unique name, and not at all when the program has none");
            Check(EtabsDesignAtRun.KeyOf(rows[1], null) is { Count: 2 } wall && wall["Pier"] == "P1" && wall["Story"] == "Story1", "a pier goes by its name and story");
            List<Dictionary<string, string>> read = [new() { ["UniqueName"] = "6", ["DeckWidthLeft"] = "1.5" }, new() { ["UniqueName"] = "7", ["DeckLeftWidthCond"] = "User Defined", ["DeckWidthLeft"] = "0" }];
            Check(EtabsDesignAtRun.Missing(read, new() { ["UniqueName"] = "7" }, rows[0].Values) is { Count: 1 } gone && gone.ContainsKey("DeckWidthLeft"), "only the value the program did not take is named");
        });

        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is not { Length: > 0 } folder) yield break;
        var saves = Path.Combine(Path.GetDirectoryName(folder)!, "tonight", "sapsaves26", "results");
        if (!Directory.Exists(saves)) yield break;
        foreach (var set in new[] { "PREFS", "PREFS2", "PREFSOV" })
            yield return ($"e2k export: every design overwrite of ETABS's saves {set} is said as ETABS's own .e2k of the model says it", () =>
            {
                var (wrong, missing, unnamed, same) = (new List<string>(), new List<string>(), new List<string>(), 0);
                foreach (var one in Directory.GetDirectories(Path.Combine(saves, set)).Select(d => Path.Combine(d, Path.GetFileName(d))).Where(f => File.Exists(f + ".EDB") && File.Exists(f + ".e2k")).Order())
                {
                    var left = new List<string>();
                    var ours = Words(E2kWriter.Write(EdbSave.Open(one + ".EDB"), null, left).Split('\n'));
                    var theirs = Words(File.ReadLines(one + ".e2k"));
                    foreach (var (word, value) in ours)
                        if (!theirs.TryGetValue(word, out var own) && value == "0") continue; // nothing added, which ETABS does not write out
                        else if (own is null) wrong.Add($"{Path.GetFileName(one)} {word} {value} is not in ETABS's");
                        else if (Same(value, own)) same++;
                        else wrong.Add($"{Path.GetFileName(one)} {word} {value}, ETABS {own}");
                    missing.AddRange(theirs.Where(t => !ours.ContainsKey(t.Key)).Select(t => $"{Path.GetFileName(one)} {t.Key} {t.Value}"));
                    unnamed.AddRange(left.Select(l => Path.GetFileName(one) + " " + l));
                }
                Console.WriteLine($"      {set}: {same} words as ETABS's, {missing.Count} only in ETABS's, {unnamed.Count} objects with something left out");
                if (Environment.GetEnvironmentVariable("CPM_SAY") is not null) { foreach (var x in wrong) Console.WriteLine("W " + x); foreach (var x in missing) Console.WriteLine("M " + x); foreach (var x in unnamed) Console.WriteLine("L " + x); }
                Check(same >= (set == "PREFS2" ? 2300 : set == "PREFS" ? 700 : 200), $"only {same} words");
                Check(wrong.Count == 0, $"{wrong.Count} not as ETABS says: {string.Join(" | ", wrong.Take(8))}");
            });
    }
}
