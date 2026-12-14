using System.Globalization;
using System.Text.RegularExpressions;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Copy and Convert to SD Section of a concrete rectangle with beam rebar (frame_section_to_sd), against ETABS 23.2's own
/// saves of tonight's captures (2026-12-14, Ahmed's PC): E1 copied ConcBm (500 x 375) of 00-base to FSec1. The Engine's
/// model side (FrameTableShapes.ToSd: E1's SDSECTION lines) runs on the seed; the record tests need the captures.
/// </summary>
static class EdbSdConcreteTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    // Every value under a record as "path: value" lines.
    static List<string> Walk(Value v)
    {
        var lines = new List<string>();
        void Go(string path, Value x)
        {
            if (x.Items is null)
            {
                lines.Add($"{path}: {(x.Kind == Kind.Double ? x.Double.ToString("R", CultureInfo.InvariantCulture) : x.Kind == Kind.Text ? x.Text : x.Number.ToString(CultureInfo.InvariantCulture))}");
                return;
            }
            for (var i = 0; i < x.Items.Count; i++) Go(path + "/" + i, x.Items[i]);
        }
        Go("", v);
        return lines;
    }

    // A frame record's values but its outline and bars (fields 89 and 91), which ETABS draws again (E1's ConcBm was drawn
    // in the window; 00-base's was not).
    static List<string> Outline(List<string> lines) => lines.Where(l => !l.StartsWith("/89/", StringComparison.Ordinal) && !l.StartsWith("/91/", StringComparison.Ordinal)
        && !l.StartsWith("/89:", StringComparison.Ordinal) && !l.StartsWith("/91:", StringComparison.Ordinal)).ToList();

    static double Num(string line) => double.Parse(line[(line.LastIndexOf(": ", StringComparison.Ordinal) + 2)..], CultureInfo.InvariantCulture);

    public static IEnumerable<(string, Action)> All()
    {
        // The Engine's side, on the seed (ETABS 23's own default model has no concrete beam with rebar; one is made).
        yield return ("edb sd concrete: Copy to SD Section of a concrete beam rectangle gives ETABS's own SDSECTION lines (E1)", () =>
        {
            var m = E2kReader.Read(File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Core/Seeds/etabs23.e2k")));
            var concrete = m.Materials.First(x => x.IsConcrete).Name;
            m.FrameSections.Add(new FrameSection { Name = "CPM-BM", Lines = [["MATERIAL", E2kText.Quote(concrete), "SHAPE", E2kText.Quote("Concrete Rectangular"), "D", "500", "B", "375"]] });
            DefineTables.SetRebar(m, "CPM-BM", new Dictionary<string, string> { ["TYPE"] = "Beam", ["COVERTOP"] = "60", ["COVERBOTTOM"] = "60" });
            var copy = FrameTableShapes.ToSd(m, "CPM-BM", false);
            Check(copy.Name == FrameTableShapes.NextFSec(m) || copy.Name.StartsWith("FSec", StringComparison.Ordinal), copy.Name);
            var lines = SectionDesigner.Lines(m, copy.Name).Select(l => string.Join(" ", l)).ToList();
            Check(lines.SequenceEqual([
                "TYPE \"FRAME\" DESIGNTYPE \"CONCRETE\" DESIGNCHECK \"DESIGN\" NUMSHAPES 1 ANGLE 90",
                $"SHAPE 1 MATERIAL {E2kText.Quote(concrete)} SHAPETYPE \"CONCRETE RECTANGULAR\" D 500 B 375 XC 0 YC 0"]), string.Join(" | ", lines));
            // Convert: the section itself, its rebar line gone.
            m.FrameSections.Add(new FrameSection { Name = "CPM-SDC", Lines = [["MATERIAL", E2kText.Quote(concrete), "SHAPE", E2kText.Quote("Concrete Rectangular"), "D", "600", "B", "300"]] });
            DefineTables.SetRebar(m, "CPM-SDC", new Dictionary<string, string> { ["TYPE"] = "Beam" });
            var converted = FrameTableShapes.ToSd(m, "CPM-SDC", true);
            Check(converted.Name == "CPM-SDC" && converted.Shape == "SD Section" && DefineTables.Rebar(m, "CPM-SDC") is null && SectionDesigner.Lines(m, "CPM-SDC").Count == 2, "convert");
            // A column's bars are not written (E2's rebar shape): it keeps the old way.
            m.FrameSections.Add(new FrameSection { Name = "CPM-COL", Lines = [["MATERIAL", E2kText.Quote(concrete), "SHAPE", E2kText.Quote("Concrete Rectangular"), "D", "600", "B", "300"]] });
            DefineTables.SetRebar(m, "CPM-COL", new Dictionary<string, string> { ["TYPE"] = "Column" });
            Check(FrameTableShapes.SdConcreteLine(m, m.FrameSections.Last()) is null, "a column taken");
        });

        const string base0 = "/tmp/models/etabs-small-00-base.EDB";
        const string e1 = "/mnt/project-files/pc-captures/tonight/results/E1/E1.EDB";
        if (!File.Exists(base0) || !File.Exists(e1)) yield break;

        yield return ("edb sd concrete: ConcBm copied to FSec1 on 00-base is ETABS 23.2's E1 record and entry", () =>
        {
            var model = ProgramModel.Open(base0);
            new EdbEdits(model).CopyConcreteToSdSection("FSec1", "ConcBm");
            var ours = model.Section(2);
            var theirs = ProgramModel.ReadOnly(ProgramFile.Read(e1)).Section(2);
            Value Frame(Value s, string n) => s.Field("FrameSections")!.Items!.Single(x => x.Field("Name")!.Text == n);
            Value Sd(Value s, string n) => s.Field("SDSections")!.Items!.Single(x => x.Field("Name")!.Text == n);
            // Known: GUIDs (new ones), the torsion constant (15th digit), the shear areas (16th digit) and the shape's product
            // of inertia ETABS left at -5.96e-8 by rounding.
            bool Near(string a, string b) => a == b || Regex.IsMatch(a, @": -?[\d.E+-]+$") && Math.Abs(Num(a) - Num(b)) <= 1e-14 * Math.Max(1, Math.Abs(Num(b))) && a[..a.LastIndexOf(':')] == b[..b.LastIndexOf(':')];
            foreach (var (what, a, b, known) in new[]
            {
                ("frame record", Outline(Walk(Frame(ours, "FSec1"))), Outline(Walk(Frame(theirs, "FSec1"))), new[] { "/35", "/88", "/90", "/93" }),
                ("section designer entry", Walk(Sd(ours, "FSec1")), Walk(Sd(theirs, "FSec1")), new[] { "/25/8" }),
            })
            {
                if (Environment.GetEnvironmentVariable("CPM_SD_DUMP") is { Length: > 0 } dump) { File.WriteAllLines(Path.Combine(dump, what + ".ours.txt"), a); File.WriteAllLines(Path.Combine(dump, what + ".etabs.txt"), b); }
                Check(a.Count == b.Count, $"{what}: {a.Count} values, ETABS {b.Count}");
                var guid = new Regex("^[0-9a-f]{8}-[0-9a-f]{4}-");
                var left = a.Zip(b).Where(p => !Near(p.First, p.Second) && !guid.IsMatch(p.Second[(p.Second.IndexOf(": ", StringComparison.Ordinal) + 2)..])
                    && !known.Any(k => p.First.StartsWith(k + ":", StringComparison.Ordinal) || p.First.Contains("/5/0/25/8:", StringComparison.Ordinal))).ToList();
                Check(left.Count == 0, $"{what}: " + string.Join(" | ", left.Take(8).Select(p => p.First + " / ETABS " + p.Second)));
            }
            // The reader gives E1's own SDSECTION lines.
            var output = Path.Combine(Path.GetTempPath(), "cpm-sd-concrete.EDB");
            model.Write(output);
            string Norm(string l) => Regex.Replace(l.Trim(), @"\s+", " ");
            var back = EdbModel.E2k(ProgramFile.Read(output)).Split('\n').Select(Norm).Where(l => l.StartsWith("SDSECTION \"FSec1\"", StringComparison.Ordinal)).ToList();
            File.Delete(output);
            var etabs = File.ReadAllLines(Path.ChangeExtension(e1, ".e2k")).Select(Norm).Where(l => l.StartsWith("SDSECTION \"FSec1\"", StringComparison.Ordinal)).ToList();
            Check(etabs.Count == 2 && back.SequenceEqual(etabs), string.Join(" | ", back) + " ETABS " + string.Join(" | ", etabs));
        });
    }
}
