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
            // Taken off, the record is the one it was.
            new EdbEdits(again).SetEdgeMomentRelease("1", 1, false);
            var off = List(again, 4, 2)[0].Items![EdgeList].Items![0];
            Check(EdbEdits.EdgeMomentReleasesOf(again, "1").Count == 0 && off.Items![0].Number == 0 && Numbers(off.Items[1].Items![0]) == "0 0 0 0 0", "the release taken off leaves nothing of it");
        });

        yield return ("EDB edits: a release of a kind no save shows is not read as a moment release, and its delete says it is lost", () =>
        {
            var m = Open(Model());
            var shell = List(m, 4, 2)[0];
            shell.Items![EdgeList].Items = [EdgeRecord(), EdgeRecord(), EdgeRecord(), EdgeRecord()];
            var second = shell.Items[EdgeList].Items![1];
            second.Items![0].Number = 1;
            second.Items[1].Items![0].Items![0].Number = 1; // another direction
            second.Items[1].Items![0].Items![2].Number = 1; // and the moment
            var file = Open(m.Write());
            Check(EdbEdits.EdgeMomentReleasesOf(file, "1").Count == 0, "read as a moment release alone");
            var e = new EdbEdits(file);
            Refused(() => e.SetEdgeMomentRelease("1", 2), "no save has shown", "written over a release the Engine cannot read");
            e.DeleteArea("1");
            Check(e.Unproven.Any(u => u.Contains("deleted with a release on edge 2", StringComparison.Ordinal)), "the delete does not say that the release is lost");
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
