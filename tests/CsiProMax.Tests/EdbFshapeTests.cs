using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>A floor's own corner moved (FS14) and a floor made an opening where it stands (FS17): ETABS 23.2 Ultimate's
/// saves on VD02-spandrel (FINALSAVES, 2026-12-16), and the same rules on the test model CI builds.</summary>
static partial class EdbEditsTests
{
    const string FinalSaves = "/mnt/project-files/pc-captures/tonight/results/FINALSAVES";
    const string Vd02 = "/mnt/project-files/pc-captures/tonight/verify/demcbl/VD02-spandrel.EDB";

    static ProgramModel OpenFile(string path) => ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(path)));

    /// <summary>Every value but GUIDs and the plan points' Selected flags, as text.</summary>
    static string Flat(Value v) => v.Name is "Guid" or "Selected" || v.Kind == Kind.Text && Guid.TryParse(v.Text, out _) ? ""
        : $"{v.Kind}:{v.Number}:{Convert.ToHexString(v.Bytes)}[{string.Join(",", (v.Items ?? []).Select(Flat))}]";

    static void SameLists(ProgramModel ours, ProgramModel theirs, string save, params (int Section, int List)[] lists)
    {
        foreach (var (s, l) in lists)
        {
            var (a, b) = (ours.Section(s).Items![l].Items ?? [], theirs.Section(s).Items![l].Items ?? []);
            Check(a.Count == b.Count, $"section {s} list {l}: {a.Count} records, ETABS's {save} {b.Count}");
            for (var i = 0; i < a.Count; i++)
                if (Flat(a[i]) != Flat(b[i]))
                {
                    Check(a[i].Items!.Count == b[i].Items!.Count, $"section {s} list {l} record {i + 1}: {a[i].Items!.Count} fields");
                    foreach (var k in Enumerable.Range(0, a[i].Items!.Count))
                    {
                    var (x, y) = (a[i].Items![k], b[i].Items![k]);
                    if (Flat(x) == Flat(y) || Near(x, y)) continue;
                    throw new Exception($"section {s} list {l} record {i + 1} field {k} ({x.Name}) differs from ETABS's {save}: {Numbers(x)} {(x.Kind == Kind.Double ? x.Double : x.Number)} / {Numbers(y)} {(y.Kind == Kind.Double ? y.Double : y.Number)}");
                    }
                }
        }
    }

    /// <summary>The same doubles to ETABS's last digits (1e-12), or the same value.</summary>
    static bool Near(Value a, Value b) => a.Kind == Kind.Double && b.Kind == Kind.Double ? Math.Abs(a.Double - b.Double) <= 1e-12 * Math.Max(1, Math.Abs(b.Double))
        : a.Items is { } x && b.Items is { } y && x.Count == y.Count && x.Zip(y).All(p => Flat(p.First) == Flat(p.Second) || Near(p.First, p.Second));

    public static IEnumerable<(string Name, Action Body)> Fshape()
    {
        yield return ("EDB edits: a floor made an opening where it stands goes to the opening bays with no property (FS17's rule)", () =>
        {
            var m = Open(Model());
            List(m, 4, 2)[0].Items![12].Number = 2; // a floor on the floor bays, as ETABS's files have it
            new EdbEdits(m).FloorToOpeningInPlace("1", "F1");
            var back = Open(m.Write());
            var f = List(back, 4, 2)[0].Items!;
            Check(f[12].Number == 4 && f[17].Number == 1 && f[27].Number == 0 && f[29].Number == 1 && f[2].Number == 1, "opening bay list 4, flag 1, Section 0, field 29 kept, bay 1");
            Check(Numbers(f[6]) == "1 2 5 4", "the same corner joints");
            Check((back.Section(3).Items![7].Items ?? []).Count == 0 && back.Section(3).Items![8].Items is [var bay] && bay.Items![1].Text == "F1", "the bay moved from the floor bays to the opening bays");
            Refused(() => new EdbEdits(back).FloorToOpeningInPlace("1", "F1"), "not a floor", "an opening made an opening again");
        });

        yield return ("EDB edits: a floor corner other objects use is not moved as its own (FS14 moved a lone one)", () =>
        {
            var m = Open(Model());
            Refused(() => new EdbEdits(m).MoveLoneFloorCorner("1", 2, 7000, 7000, "9"), "which other objects use too", "a corner on beams");
        });

        if (!File.Exists(Vd02) || !File.Exists(Path.Combine(FinalSaves, "FS17", "FS17.EDB"))) yield break;

        yield return ("edb save: F1 at Story2 made an opening on corners its beams share is FS17's shell and bays (ETABS 23.2 Ultimate, FINALSAVES 2026-12-16)", () =>
        {
            var m = OpenFile(Vd02);
            new EdbEdits(m).FloorToOpeningInPlace("1", "A1");
            var ours = ProgramModel.Open(ProgramFile.Read(m.Write()));
            SameLists(ours, OpenFile(Path.Combine(FinalSaves, "FS17", "FS17.EDB")), "FS17", (3, 7), (3, 8), (4, 0), (4, 2));
        });

        yield return ("edb save: a floor's own corner moved and back is FS14's joints, plan points, bay and shell (ETABS 23.2 Ultimate, FINALSAVES 2026-12-16)", () =>
        {
            var fs14 = Path.Combine(FinalSaves, "FS14", "FS14.EDB");
            var m = OpenFile(fs14);
            new EdbEdits(m).MoveLoneFloorCorner("2", 1, 26000, 0, "11");
            var moved = ProgramModel.Open(ProgramFile.Read(m.Write()));
            Check(moved.Section(3).Items![0].Items!.Count(p => p.Field("X")!.Double == 27000) == 0, "the old plan point at 27000,0 went");
            new EdbEdits(moved).MoveLoneFloorCorner("2", 1, 27000, 0, "14");
            var ours = ProgramModel.Open(ProgramFile.Read(moved.Write()));
            SameLists(ours, OpenFile(fs14), "FS14", (3, 0), (3, 7), (4, 0), (4, 2));
        });
    }
}
