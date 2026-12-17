using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>Composite walls as ETABS 23.2 saved W01 of FINALSAVES2 (CPM-CW1 on VD02-spandrel, 2026-12-17).</summary>
static class EdbCompositeWallTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static ProgramModel Open(string path) => ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(path)));
    static string Dump(Value v) => v.Name is "Guid" or "Color" ? "" : $"{v.Kind}:{v.Number}:{Convert.ToHexString(v.Bytes)}[{string.Join(",", (v.Items ?? []).Select(Dump))}]";
    const string W01 = "/mnt/project-files/pc-captures/tonight/results/FINALSAVES2/W01/W01.EDB";
    const string Base = "/mnt/project-files/pc-captures/tonight/verify/demcbl/VD02-spandrel.EDB";
    // The form's defaults W01 kept, in its N-mm units.
    static readonly EdbEdits.CompositeWallOf Defaults = new("4000Psi", "A992Fy50", 1200, 300, 12, 12, 16, 300, 1, 1, false);

    static Value D(double x) => new() { Kind = Kind.Double, Bytes = BitConverter.GetBytes(x) };
    static Value I(long x) => new() { Kind = Kind.Int32, Number = x };

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb composite wall: what W01 does not place is refused by its field", () =>
        {
            Check(EdbEdits.CompositeWallRefusal(Defaults) is null, "the form's defaults");
            Check(EdbEdits.CompositeWallRefusal(Defaults with { PlateThick = 10, FlangeThick = 8 }) is { } a && a.Contains("PLATETHICK 10 and FLANGEPLATETHICK 8"), "web and flange plates unequal");
            Check(EdbEdits.CompositeWallRefusal(Defaults with { TieSpacing = 200 }) is { } b && b.Contains("TOTALTHICK 300 and TIEBARSPACING 200"), "total thickness and tie spacing unequal");
            Check(EdbEdits.CompositeWallRefusal(Defaults with { InPlane = 0.7 }) is { } c && c.Contains("CSTIFFNESSMODIFIER1 0.7"), "modifiers unequal");
            Check(EdbEdits.CompositeWallRefusal(Defaults with { Spandrel = true }) is { } d && d.Contains("ISPANDREL Yes"), "a spandrel");
            Check(EdbEdits.CompositeWallRefusal(Defaults with { Length = null }) is { } e && e.Contains("WALLLENGTH"), "no length");
        });
        yield return ("edb composite wall: the reader's second line from CompositeWallData, in ETABS's .e2k order", () =>
        {
            var data = new Value { Kind = Kind.Record, Class = "CompositeWallData", Format = 2, Items = [D(12), D(12), D(300), D(16), D(300), new() { Kind = Kind.Byte }, I(2), I(1), D(1200), D(1), D(1)] };
            var words = string.Join(" ", EdbEdits.CompositeWallWords(data, n => n == 2 ? "4000Psi" : "A992Fy50"));
            Check(words == "CONCMATERIALCOMP \"4000Psi\" STEELMATERIALCOMP \"A992Fy50\" WALLLENGTH 1200 TOTALTHICK 300 PLATETHICK 12 FLANGEPLATETHICK 12 TIEBARDIAMETER 16 TIEBARSPACING 300 CSTIFFNESSMODIFIER1 1 CSTIFFNESSMODIFIER2 1 ISPANDREL \"No\"", words);
        });
        if (File.Exists(W01) && File.Exists(Base))
        {
            yield return ("edb composite wall: the writer's CPM-CW1 on VD02 is ETABS's own of W01, value for value but the GUID and colour", () =>
            {
                var m = Open(Base);
                new EdbEdits(m).AddCompositeWall("CPM-CW1", Defaults);
                var ours = ProgramModel.Open(ProgramFile.Read(m.Write())).Section(2).Field("Shells")!.Items!;
                var theirs = Open(W01).Section(2).Field("Shells")!.Items!;
                Check(ours.Count == theirs.Count, $"{ours.Count} shell properties, W01 {theirs.Count}");
                for (var i = 0; i < ours.Count; i++) Check(Dump(ours[i]) == Dump(theirs[i]), $"shell property {i} differs from W01");
            });
            yield return ("edb composite wall: the reader gives W01's composite wall its two lines", () =>
            {
                var lines = CsiProMax.E2k.E2kWriter.Write(EdbModel.Read(ProgramFile.Read(File.ReadAllBytes(W01))))
                    .Split('\n').Select(l => string.Join(" ", CsiProMax.E2k.E2kText.Tokenize(l.Trim()))).Where(l => l.StartsWith("SHELLPROP \"CPM-CW1\"")).ToList();
                Check(lines.Count == 2, string.Join(" | ", lines));
                Check(lines[0] == "SHELLPROP \"CPM-CW1\" PROPTYPE \"Wall\" MATERIAL \"4000Psi\" MODELINGTYPE \"Composite\" WALLTHICKNESS 300", lines[0]);
                Check(lines[1].StartsWith("SHELLPROP \"CPM-CW1\" CONCMATERIALCOMP \"4000Psi\" STEELMATERIALCOMP \"A992Fy50\" WALLLENGTH 1200 TOTALTHICK 300 PLATETHICK 12"), lines[1]);
            });
        }
    }
}
