namespace CsiProMax.ProgramFiles;

/// <summary>
/// Link objects (Draw > Draw Links) read from an .edb as ETABS 23.2 writes them in its text file: the Link records of
/// section 4's fourth list. Learnt from tonight's E1-E3 (2026-12-14) against ETABS's own export of each: LINK "CPM-K3"
/// POINT1 "Story1" "26" POINT2 "Story2" "27" from the link's two joints (field 5, places in the joint list), then
/// LINKASSIGN "CPM-K3" PROPERTY "Link1" ANG 30 from its property (field 6, its place in the link properties) and its
/// angle (field 13), ANG left out at 0 as ETABS leaves it. Before this a link drawn in the program did not read back.
/// Only the two-joint link the captures showed is read; a one-joint link (a grounded spring) is left out.
/// </summary>
public static partial class EdbModel
{
    internal sealed partial class Writer
    {
        IEnumerable<(string Name, (string Point, string Story) I, (string Point, string Story) J, Value Record)> TwoJointLinks()
        {
            if (s4?.Items is not { Count: > EdbEdits.LinkList }) yield break;
            foreach (var k in Records(s4, EdbEdits.LinkList))
            {
                if (k.Class != "Link" || k.Format != 3 || k.Items![EdbEdits.KJoints].Items is not [var a, var b, ..]) continue;
                if (a.Number < 1 || a.Number > joints.Count || b.Number < 1 || b.Number > joints.Count || a.Number == b.Number) continue;
                yield return (k.Field("Name")!.Text, Where(joints[(int)a.Number - 1]), Where(joints[(int)b.Number - 1]), k);
            }
        }

        void LinkConnectivities()
        {
            var two = TwoJointLinks().ToList();
            if (two.Count == 0) return;
            Heading("LINK CONNECTIVITIES");
            foreach (var (name, i, j, _) in two)
                Line("LINK", Q(name), "POINT1", Q(i.Story), Q(i.Point), "POINT2", Q(j.Story), Q(j.Point));
        }

        void LinkAssigns()
        {
            var two = TwoJointLinks().ToList();
            if (two.Count == 0) return;
            Heading("LINK ASSIGNS");
            foreach (var (name, _, _, k) in two)
            {
                var p = k.Items![EdbEdits.KProperty].Number;
                var angle = k.Items[EdbEdits.KAngle].Double;
                Line(["LINKASSIGN", Q(name), "PROPERTY", Q(Name(links, p)), .. angle != 0 ? ["ANG", N(angle)] : Array.Empty<string>()]);
            }
        }
    }
}
