using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;


/// <summary>
/// An area's moment edge release, as ETABS 23.2 saved it in E1 of pc-captures/tonight (2026-12-14: edge 1 of CPM-F2):
/// the edge's ShellEdgeRelease record gets its first byte 1 and the third byte of its first list 1. A model built from
/// the layouts, so CI runs it; the second test reads ETABS's own E1 when the PC captures are there.
/// </summary>
static partial class EdbEditsTests
{
    const int EdgeList = 110;

    static Value EdgeRecord()
    {
        var r = Rec("ShellEdgeRelease", 1);
        var z = r.Items![1];
        z.Items = [new Value { Kind = Kind.ListNoFlag, Items = Ints(Kind.Byte, 0, 0, 0, 0, 0) }, new Value { Kind = Kind.List, Items = Ints(Kind.Byte, 0, 0, 0, 0, 0) },
            .. Doubles(0, 0, 0, 0), .. Ints(Kind.Byte, 0, 0, 0)];
        return r;
    }

    public static IEnumerable<(string Name, Action Body)> EdgeRelease()
    {
        yield return ("EDB edits (E1): an area's edge 1 released for moment", () =>
        {
            var m = Open(Model());
            var shell = List(m, 4, 2)[0];
            shell.Items![EdgeList].Items = [EdgeRecord(), EdgeRecord(), EdgeRecord(), EdgeRecord()];
            var back = Open(m.Write());
            Check(EdbEdits.EdgeMomentReleasesOf(back, "1").Count == 0, "no release before");
            new EdbEdits(back).SetEdgeMomentRelease("1", 1);
            var again = Open(back.Write());
            Check(string.Join(" ", EdbEdits.EdgeMomentReleasesOf(again, "1")) == "1", "edge 1 released");
            var edges = List(again, 4, 2)[0].Items![EdgeList].Items!;
            Check(edges[0].Items![0].Number == 1 && Numbers(edges[0].Items[1].Items![0]) == "0 0 1 0 0" && Numbers(edges[1].Items![1].Items![0]) == "0 0 0 0 0", "E1's bytes: flag 1, third DOF 1, edge 2 untouched");
            Refused(() => new EdbEdits(again).SetEdgeMomentRelease("1", 5), "which has 4 edges", "an edge the area has not got");
        });

        yield return ("EDB edits (E1): ETABS's own E1 holds CPM-F2's edge 1 moment release as the edit writes it", () =>
        {
            var e1 = "/mnt/project-files/pc-captures/tonight/results/E1/E1.EDB";
            if (!File.Exists(e1)) return;
            ProgramModel file;
            try { file = ProgramModel.ReadOnly(ProgramFile.Read(e1)); _ = file.Section(4); }
            catch (InvalidDataException) { return; } // a record of E1 the layouts do not read yet (links, other threads)
            Check(string.Join(" ", EdbEdits.EdgeMomentReleasesOf(file, "CPM-F2")) == "1" && EdbEdits.EdgeMomentReleasesOf(file, "CPM-F3").Count == 0, "CPM-F2 edge 1 only");
        });
    }
}
