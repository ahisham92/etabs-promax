namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    // A column goes on a column line that has one on the story already (AddSecondFrame alone asks for it).
    bool secondOnLine;

    /// <summary>Adds a second frame on the line of a beam the file has: the beam's own joints, so its own bay and story, as
    /// ETABS 23.2 made frame 3D on beam B1 from a DXF line (FP1, 2026-12-14). A second column or brace is made the same way; no save shows one.</summary>
    /// <returns>The new frame's name.</returns>
    public string AddSecondFrame(string beam, string section)
    {
        var joints = List(ObjectsSection, JointList, "joints");
        var under = Find(List(ObjectsSection, FrameList, "frames"), FName, beam, "frame", "Frame", FrameFormat);
        if (under.Items![FKind].Number == ColumnKind)
        {
            var (low, high) = (joints[(int)under.Items[FJoints].Items![0].Number - 1], joints[(int)under.Items[FJoints].Items![1].Number - 1]);
            secondOnLine = true;
            try { return AddColumn(high.Items![JX].Double, high.Items[JY].Double, low.Items![JZ].Double, high.Items[JZ].Double, section); }
            finally { secondOnLine = false; }
        }
        var ends = under.Items![FJoints].Items!.Select(v => joints[(int)v.Number - 1].Items![JName].Text).ToList();
        return under.Items[FKind].Number == BraceKind ? AddBrace(ends[0], ends[1], section) : AddFrame(ends[0], ends[1], section);
    }
}
