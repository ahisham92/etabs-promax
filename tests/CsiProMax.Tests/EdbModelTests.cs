using System.Globalization;
using System.Text;
using CsiProMax.E2k;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// The model of an .edb read without the program (Ahmed 2026-12-04): the records of sections 1, 2 and 5 to 8 turned
/// into the lines of the program's text file. The records here are built by the test with the field places learnt
/// from real files (P0155, A36-Part4, 2222 on Ahmed's PC, each compared with the program's own export by
/// <c>cpm file-model --compare</c>); CSI's and Ahmed's files are not put in the public repo.
/// </summary>
static class EdbModelTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static Value Int(long n, string? name = null) => new() { Kind = Kind.Int32, Name = name, Number = n };
    static Value Dbl(double d, string? name = null) => new() { Kind = Kind.Double, Name = name, Bytes = BitConverter.GetBytes(d) };
    static Value Txt(string t, string? name = null) => new() { Kind = Kind.Text, Name = name, Bytes = Encoding.UTF8.GetBytes(t) };
    static Value List(params Value[] items) => new() { Kind = Kind.List, Items = items.ToList() };

    /// <summary>A record of <paramref name="size"/> fields, each a whole number 0 but those given.</summary>
    static Value Rec(string cls, int format, int size, params (int At, Value Value)[] fields)
    {
        var items = Enumerable.Range(0, size).Select(_ => Int(0)).ToList();
        foreach (var (at, v) in fields) items[at] = v;
        return new Value { Kind = Kind.Record, Class = cls, Format = format, Items = items };
    }

    static Value Section(int size, params (int At, Value Value)[] items)
    {
        var all = Enumerable.Range(0, size).Select(_ => List()).ToList();
        foreach (var (at, v) in items) all[at] = v;
        return new Value { Kind = Kind.List, Items = all };
    }

    static Value Load(int type, int name, double sf, int function = 0) =>
        Rec("LoadAssignment", 2, 25, (1, Int(type, "LoadType")), (2, Int(name, "LoadName")), (5, Int(function)), (18, Dbl(sf)));

    /// <summary>A small model's records: units kN m C, two load patterns (one an automatic load's part), a load set, a
    /// mass source, a function, a modal and a linear static case and a combination for concrete design.</summary>
    static string Text()
    {
        var s1 = Section(36,
            (1, Rec("ProjectStartup", 1, 8, (1, Int(6)), (2, Int(4)), (3, Int(2)))),
            (2, Rec("ProjectInformation", 1, 4, (0, Txt("", "Title1")), (1, Txt("", "Title2")))),
            (5, Rec("S_MassSource", 4, 16, (0, Txt("MsSrc1", "Name")), (4, Int(1)), (6, List(Int(1))), (7, List(Dbl(1234.5))),
                (8, Int(1)), (9, Int(1)), (10, Int(1)), (11, Int(1)), (15, Txt("g", "Guid")))),
            (7, Rec("DimensionData", 1, 2, (1, Dbl(0.001)))),
            (31, Rec("LLRFPreferences", 1, 12, (2, Int(3)), (11, Int(1)))));
        var patterns = List(
            Rec("LoadPattern", 4, 26, (0, Txt("Dead", "Name")), (3, Int(1, "Type")), (16, Dbl(1, "SelfWeight")), (19, List(Int(2)))),
            Rec("LoadPattern", 4, 26, (0, Txt("Dead(1/1)", "Name")), (3, Int(1, "Type")), (16, Dbl(0, "SelfWeight")), (19, List())));
        var sets = List(Rec("ShellUniformLoadSet", 1, 5, (2, Txt("Offices", "Name")),
            (4, List(Rec("ShellUniformLoadSetLoad", 1, 2, (0, Int(1, "LoadPattern")), (1, Dbl(0.25, "Value")))))));
        var control = Rec("SolutionControl", 6, 2, (0, Int(12, "MaxModes")), (1, Int(1, "MinModes")));
        var cases = List(
            Rec("LoadCase", 13, 72, (0, Txt("Modal", "Name")), (5, Int(7, "Type")), (6, Int(1)), (8, Int(-1)), (18, List(Load(2, 1, 1))), (29, control)),
            Rec("LoadCase", 13, 72, (0, Txt("Dead", "Name")), (5, Int(1, "Type")), (8, Int(-1)), (18, List(Load(1, 1, 1.2)))),
            Rec("LoadCase", 13, 72, (0, Txt("~LLRF", "Name")), (5, Int(1, "Type")), (8, Int(-1)), (18, List())));
        var combos = List(Rec("Combo", 9, 56, (0, Txt("1.4D", "Name")), (2, Txt("", "Notes")), (4, Int(0, "Type")), (22, Int(1)),
            (6, List(Rec("ComboLoad", 2, 9, (0, Int(0, "Kind")), (1, Int(2, "Case")), (8, Dbl(1.4, "ScaleFactor")))))));
        var functions = List(Rec("Function", 13, 162, (1, Txt("RampTH", "Name")), (3, Int(2, "FuncType")), (4, Int(1)), (9, Dbl(0.05, "DampRatio")),
            (160, Int(2, "NPoints")), (161, List(Rec("TimeValuePair", 2, 2, (0, Dbl(0, "Time")), (1, Dbl(0, "Value"))), Rec("TimeValuePair", 2, 2, (0, Dbl(1.5, "Time")), (1, Dbl(1, "Value")))))));
        var s6 = Section(12, (0, patterns), (1, sets), (3, cases), (5, combos), (9, functions));
        var s7 = List(List(Rec("Group", 6, 30, (0, Txt("All", "Name")), (1, Int(1, "IsAll"))), Rec("Group", 6, 30, (0, Txt("Cores", "Name")), (1, Int(0, "IsAll")))));
        return EdbModel.E2k("ETABS", "23.2.0", s1, Section(14), Section(1), s6, s7, Section(1)); // ETABS itself
    }

    static bool Has(string text, string line) =>
        text.Split('\n').Any(l => E2kSectionDiff.Normal(l) == E2kSectionDiff.Normal(line));

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("an .edb's load records give the program's own text lines (patterns, sets, mass, cases, combinations)", () =>
        {
            var text = Text();
            Check(Has(text, "UNITS \"KN\" \"M\" \"C\""), "units kN m C");
            Check(Has(text, "LOADPATTERN \"Dead\" TYPE \"Dead\" SELFWEIGHT 1"), "the pattern");
            Check(!text.Contains("Dead(1/1)"), "an automatic load's part is the program's own, not written");
            Check(Has(text, "SHELLUNIFORMLOADSET \"Offices\" LOADPAT \"Dead\" VALUE 0.25"), "the load set");
            Check(Has(text, "MASSSOURCELOAD \"MsSrc1\" \"Dead\" 1234.5"), "the mass source's pattern");
            Check(Has(text, "LOADCASE \"Modal\" TYPE \"Modal - Ritz\" INITCOND \"PRESET\"") && Has(text, "LOADCASE \"Modal\" ACCEL \"UX\"")
                && Has(text, "LOADCASE \"Modal\" MAXMODES 12 MINMODES 1"), "the modal case");
            Check(Has(text, "LOADCASE \"Dead\" LOADPAT \"Dead\" SF 1.2"), "the linear static case");
            Check(!text.Contains("~LLRF"), "the program's own case is not written");
            Check(Has(text, "COMBO \"1.4D\" TYPE \"Linear Add\"") && Has(text, "COMBO \"1.4D\" DESIGN \"Concrete\" COMBOTYPE \"Strength\"")
                && Has(text, "COMBO \"1.4D\" LOADCASE \"Dead\" SF 1.4"), "the combination");
            Check(Has(text, "FUNCTION \"RampTH\" TIMEVAL \"0  0  1.5  1\""), "the function's values");
            Check(Has(text, "GROUP \"Cores\"") && !Has(text, "GROUP \"All\""), "groups, not the program's own All");
            var model = E2kReader.Read(text);
            Check(model.LoadPatterns.Count == 1 && model.LoadPatterns[0].Name == "Dead", "the model holds the pattern");
        });
        yield return ("an .edb's numbers are written the same on a German or Arabic Windows", () =>
        {
            var before = CultureInfo.CurrentCulture;
            var invariant = Text();
            try
            {
                foreach (var name in new[] { "de-DE", "ar-SA" })
                {
                    CultureInfo.CurrentCulture = new CultureInfo(name);
                    var text = Text();
                    Check(text == invariant, name + ": the same text");
                    Check(text.Contains("1234.5") && text.Contains("0.25") && !text.Contains("0,25") && !text.Contains("1.234,5"), name + ": a point, no thousands separator");
                }
            }
            finally { CultureInfo.CurrentCulture = before; }
        });
        yield return ("the section compare: numbers by value, spacing ignored, a line counted once, lines not read left out", () =>
        {
            var expected = "$ LOAD PATTERNS\r\n  LOADPATTERN \"A\"  TYPE  \"Dead\"  SELFWEIGHT  1\r\n  LOADPATTERN \"A\"  TYPE  \"Dead\"  SELFWEIGHT  1\r\n  SEISMIC \"A\" \"IBC2012\"\r\n$ GROUPS\r\n  GROUP \"G\"\r\n  GROUP \"G\"  LINE \"B1\"  \"Story1\"\r\n";
            var actual = "$ LOAD PATTERNS\r\n LOADPATTERN \"A\" TYPE \"Dead\" SELFWEIGHT 1.0000000001\r\n$ GROUPS\r\n GROUP \"G\"\r\n GROUP \"H\"\r\n";
            var results = E2kSectionDiff.Compare(expected, actual, null, EdbModel.Reads);
            var loads = results.Single(r => r.Heading == "LOAD PATTERNS");
            Check(loads is { Expected: 2, Matched: 1 } && loads.Missing.Count == 1, "the second line is missing; the SEISMIC line is not compared");
            var groups = results.Single(r => r.Heading == "GROUPS");
            Check(groups is { Expected: 1, Matched: 1 } && groups.Extra.Single().Contains("\"H\""), "a group's members are not compared; an extra group is named");
            Check(E2kSectionDiff.Normal("SF  2.000000") == E2kSectionDiff.Normal("SF 2") && E2kSectionDiff.Normal("\"2.0\"") != E2kSectionDiff.Normal("\"2\""), "numbers by value, quoted names whole");
        });
    }
}
