using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Tonight's open rows (2026-12-16, EdbSave.Fsd.cs): a user spectrum made through ETABS's own User Defined table
/// (define_function etabs_points) is written with its FUNCTION lines, so its rows, the damping ratio on every one, are no
/// refusal; a new section designer section the writer does not take is named once, with why. Runs on the seed model.
/// </summary>
static class EdbFsdTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static StructuralModel Seed() => E2kReader.Read(File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Core/Seeds/etabs23.e2k")));

    const string Table = "Functions - Response Spectrum - User Defined";

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb save fsd: a user spectrum's own table rows are said by its FUNCTION lines, a row that differs is still named", () =>
        {
            var before = Seed();
            StructuralModel With(double last)
            {
                var m = Seed();
                var f = m.Passthrough.Find(x => x.Heading == "FUNCTIONS")!;
                f.Lines.Add("  FUNCTION \"CPM-RSE\"  FUNCTYPE \"SPECTRUM\"  DAMPRATIO 0.05  SPECTYPE \"USER\"");
                f.Lines.Add("  FUNCTION \"CPM-RSE\"  TIMEVAL \"0  0.3  1  0.5  2  0.25\"");
                // The Engine keeps the damping ratio on every row, as ETABS's table holds it.
                EtabsFunctions.Set(m, Table, "CPM-RSE", new Dictionary<string, string> { ["DampRatio"] = "0.05" }, [(0, 0.3), (1, 0.5), (2, last)]);
                return m;
            }
            var said = EdbSave.TableRowRefusals(before, With(0.25));
            Check(!said.Any(s => s.Contains(Table)), "the rows are refused: " + string.Join(" | ", said));
            var other = EdbSave.TableRowRefusals(before, With(0.4));
            Check(other.Any(s => s.Contains(Table) && s.Contains("CPM-RSE")), "a row the FUNCTION lines do not hold is not named: " + string.Join(" | ", other));
        });

        yield return ("edb save fsd: a new section designer section from its SDSECTION lines is refused once, by name, with why", () =>
        {
            var before = Seed();
            var target = Seed();
            var material = target.Materials.First(x => x.IsConcrete).Name;
            target.FrameSections.Add(new FrameSection { Name = "CPM-SD1", Lines = [["MATERIAL", E2kText.Quote(material), "SHAPE", E2kText.Quote("SD Section")]] });
            SectionDesigner.Set(target, "CPM-SD1", [
                E2kText.Tokenize("TYPE \"FRAME\" DESIGNTYPE \"CONCRETE\" DESIGNCHECK \"CHECK\" NUMSHAPES 1 ANGLE 90"),
                E2kText.Tokenize($"SHAPE 1 MATERIAL {E2kText.Quote(material)} SHAPETYPE \"CONCRETE RECTANGULAR\" D 0.6 B 0.6 XC 0 YC 0")]);
            const string tail = " is not written into the .EDB by the Engine yet";
            var refused = new List<string>
            {
                "a change to the SD Section rows of frame section CPM-SD1" + tail,
                "frame section CPM-SD1 (SD Section)" + tail,
                "the Engine's line SDSECTION \"CPM-SD1\" TYPE \"FRAME\" DESIGNTYPE \"CONCRETE\" is not written into the .EDB yet",
                "something else" + tail,
            };
            EdbSave.SdRefusalsByName(before, target, refused);
            Check(refused.Count == 2 && refused[1] == "something else" + tail, "not one refusal for the section: " + string.Join(" | ", refused));
            Check(refused[0].StartsWith("frame section CPM-SD1 (SD Section): a new section designer section from its SDSECTION lines (concrete, reinforcement to be checked; 1 shape(s): CONCRETE RECTANGULAR)", StringComparison.Ordinal), refused[0]);
        });
    }
}
