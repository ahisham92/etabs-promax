using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>Joint Assignments - Floor Meshing Option on a joint the same save draws.</summary>
public static partial class EdbSave
{
    /// <summary>The step that sets Include in Analysis Mesh on the joint the plan draws at a plan point on a story (field 48,
    /// as ETABS saved joint 31 in 141 of series 3), found where it stands once the plan's earlier steps have drawn it; null
    /// for a point or story the Engine's model has not got.</summary>
    static Action<EdbEdits>? NewJointInMesh(StructuralModel now, string point, string story)
    {
        var (at, index) = (now.Point(point), now.StoryIndex(story));
        if (at is null || index < 0) return null;
        var z = now.Elevation(index);
        return e =>
        {
            var joint = e.JointAt(at.X, at.Y, z, at.Below) ?? throw new InvalidDataException($"Not changed without the program: the floor meshing option of joint {point} at {story}, a joint the save did not draw.");
            e.SetJointInFloorMesh(joint, true);
        };
    }
}
