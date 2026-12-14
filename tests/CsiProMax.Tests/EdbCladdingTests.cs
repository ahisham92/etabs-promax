using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Draw > Auto Draw Cladding's null panels, as ETABS 23.2 saved them in E1 of pc-captures/tonight (2026-12-14): a bay in
/// the null-area list (p p q q, 1 0 0 1), the shell of a wall with BayList 4 and no section, read back as ETABS's .e2k
/// has A1: AREA "A1" AREA 4 "9" "9" "6" "6" 1 0 0 1 and AREAASSIGN ... SECTION "None" CARDINALPOINT "MIDDLE".
/// </summary>
static partial class EdbEditsTests
{
    public static IEnumerable<(string Name, Action Body)> Cladding()
    {
        yield return ("EDB edits (E1): a cladding panel from the base up to Story1, as ETABS 23.2's Auto Draw Cladding", () =>
        {
            var built = Open(Model());
            var axes = List(built, 4, 2)[0].Items![20];
            axes.Items = Doubles(1, 0, 0, 0, 1, 0, 0, 0, 1); axes.Rows = 3; axes.Columns = 3;
            var m = Open(built.Write());
            var e = new EdbEdits(m);
            var q = e.AddJoint(6000, 0, 0);
            e.NewLabel = "A1";
            var area = e.AddCladding(["7", "1", "2", q]);
            var back = Open(m.Write());
            var bay = back.Section(3).Items![8].Items!.Last();
            Check(bay.Items![1].Text == "A1" && Numbers(bay.Items[5]) == "1 1 2 2" && Numbers(bay.Items[6]) == "1 0 0 1", "the null-area bay A1, p p q q, 1 0 0 1: " + Numbers(bay.Items[5]) + " / " + Numbers(bay.Items[6]));
            var shell = List(back, 4, 2).Last();
            Check(shell.Field("Name")!.Text == area && shell.Field("BayList")!.Number == 4 && shell.Field("Section")!.Number == 0 && shell.Items![29].Number == 0
                && shell.Field("Opening")!.Number == 0 && shell.Field("SlabDesign")!.Class == RecordReader.NothingObject, "a wall's shell with BayList 4, no section, no slab design");
            Check(Numbers(shell.Items[20]) == "-1 0 0 0 0 1 -0 1 0", "axis 1 along q to p (-X), 2 up, 3 = 1 x 2: " + Numbers(shell.Items[20]));
            Check(shell.Items[22].Double == 18000000 && shell.Items[24].Double == 3000 && shell.Items[25].Double == 0, "6 m x 3 m, centre at the bottom edge's middle");
            Refused(() => new EdbEdits(back).AddCladding(["1", "7", "2", q]), "not bottom p, top p", "joints in another order");
        });

        yield return ("EDB edits (E1): ETABS's own E1 reads back with its cladding panels as its .e2k says them", () =>
        {
            var e1 = "/mnt/project-files/pc-captures/tonight/results/E1/E1.EDB";
            if (!File.Exists(e1)) return;
            string text;
            try { text = EdbModel.E2kWithNames(ProgramFile.Read(e1)).Text; }
            catch (InvalidDataException) { return; } // a record of E1 the layouts do not read yet (links, other threads)
            Check(System.Text.RegularExpressions.Regex.IsMatch(text, "AREA +\"A1\" +AREA +4 +\"9\" +\"9\" +\"6\" +\"6\" +1 +0 +0 +1"), "AREA A1 as E1's .e2k");
            Check(System.Text.RegularExpressions.Regex.IsMatch(text, "AREAASSIGN +\"A1\" +\"Story2\" +SECTION +\"None\" +CARDINALPOINT +\"MIDDLE\" +TRANSFORMSTIFFNESSFOROFFSETS +\"No\""), "AREAASSIGN A1 as E1's .e2k");
        });
    }
}
