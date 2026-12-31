namespace CsiProMax.ProgramFiles;

/// <summary>Springs along a frame object, Assign > Frame > Line Springs, in SAP2000's own file (CK-all.sdb of 2026-12-31: a simple spring on frame
/// FC1; until then the Engine did not open a file that had one). The record is an area spring's without a face, with the angle of the direction in
/// the 2-3 plane, and with the bridge object that made it.</summary>
public sealed partial class SdbEdits
{
    /// <summary>The words for which way a frame's spring pulls, in the order its record numbers them.</summary>
    internal static readonly string[] FrameSpringDirections = ["Object Axes", "Line 2-3 Plane", "User Vector"];

    /// <summary>A frame's springs, all of them: the ones it had are taken out and these go in.</summary>
    public void SetFrameSprings(string frame, IReadOnlyList<IReadOnlyDictionary<string, string>> rows)
    {
        Unlocked();
        var place = FramePlace(frame);
        if (root.Field("FrameSprings") is { Items.Count: > 0 } holder)
        {
            // Those a bridge object made are its own: SAP2000 makes them again with the bridge.
            if (holder.Items.Exists(x => x.Field("Frame")!.Number == place && x.Field("AutoBridge")!.Number != 0)) throw Refused($"the springs of frame {frame}, which its bridge object made");
            holder.Items.RemoveAll(x => x.Field("Frame")!.Number == place);
            Recounted(holder);
        }
        foreach (var row in rows)
        {
            string S(string k) => row.GetValueOrDefault(k) ?? "";
            double D(string k) => E2k.E2kText.TryNumber(S(k), out var v) ? v : S(k).Length == 0 ? 0 : throw new InvalidDataException($"A spring on frame {frame} has {k} {S(k)}, which is not a number.");
            InvalidDataException Unknown(string what) => new($"A spring on frame {frame} says {what}, which SAP2000 does not know.");
            var linked = S("Type") == "Link Property";
            if (!linked && S("Type") is not ("Simple" or "")) throw Unknown($"Type {S("Type")}");
            var kind = linked ? 1 : S("SimpleType").Length == 0 ? 1 : Array.FindIndex(SpringTypes, t => t.Equals(S("SimpleType"), StringComparison.OrdinalIgnoreCase)) + 1;
            if (kind == 0) throw Unknown($"SimpleType {S("SimpleType")}");
            var way = S("Dir1Type").Length == 0 ? 2 : Array.FindIndex(FrameSpringDirections, t => t.Equals(S("Dir1Type"), StringComparison.OrdinalIgnoreCase)) + 1;
            if (way == 0) throw Unknown($"Dir1Type {S("Dir1Type")}");
            long axis = 2;
            if (way == 1 && (!long.TryParse(S("Dir"), out axis) || Math.Abs(axis) is < 1 or > 3)) throw Unknown($"Dir {S("Dir")}");
            var link = 0;
            if (linked && (link = (root.Field("LinkProperties")?.Items ?? []).FindIndex(l => l.Field("Name")?.Text == S("LinkProp")) + 1) == 0) throw new InvalidDataException($"The model has no link property {S("LinkProp")}.");
            var r = Blank("TYFSpring", 1);
            r.Items![0].Number = 1;
            r.Field("Frame")!.Number = place;
            r.Field("Type")!.Number = linked ? 2 : 1;
            r.Field("SimpleType")!.Number = kind;
            SetDouble(r.Field("Stiffness")!, linked ? 0 : D("Stiffness"));
            r.Field("LinkProp")!.Number = link;
            r.Field("LocalOneType")!.Number = way;
            r.Field("Dir")!.Number = axis;
            if (way == 2) SetDouble(r.Field("PlaneAngle")!, D("Axis1Angle"));
            r.Field("CoordSystem")!.Number = way != 3 || S("CoordSys") is "" or "Local" or SpringLocal ? -1 : SystemPlace(S("CoordSys"));
            // As CK-all has them: the vector along Y, which only a user vector uses.
            if (way != 3) SetDouble(r.Field("VecY")!, 1);
            else
            {
                foreach (var v in new[] { "VecX", "VecY", "VecZ" }) SetDouble(r.Field(v)!, D(v));
                if (D("VecX") == 0 && D("VecY") == 0 && D("VecZ") == 0) throw new InvalidDataException($"The spring on frame {frame} is along a vector of no length.");
            }
            if (linked) SetDouble(r.Field("Angle")!, D("Axis2Angle"));
            Append("FrameSprings", r, "Frame", place, "a frame's spring", atEnd: true);
        }
    }
}
