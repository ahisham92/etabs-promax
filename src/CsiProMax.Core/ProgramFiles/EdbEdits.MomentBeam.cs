using CsiProMax.Model;
using Kind = CsiProMax.ProgramFiles.RecordLayouts.Kind;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A beam's Moment Frame Beam Connection Type (Frame Assignments - Moment Frame Beam Connection Type), written as ETABS keeps it:
/// the frame's FrameMomentBeam@5 record (field MomentBeam), which a beam without one has empty. ETABS 23.2's own save of all
/// eleven kinds (capture B1, 2026-12-31) shows every field: 1, 0, the type (2 Reduced Beam Section, 3 SidePlate), the option
/// (1 the program's, 2 factors, 3 lengths), the three values (0.625, 0.75, 0.2 when they are the program's), the SidePlate's place
/// in its list, 0, 0, and the ends (1 I, 2 J, 3 both). ETABS 20.0 Ultimate's save (Ehab's U1a, 2026-12-14) has the same record
/// for the one kind it holds.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Gives frame <paramref name="frame"/> (its unique name) a connection type, or takes it away with null.</summary>
    public void SetMomentBeam(string frame, MomentBeam? type)
    {
        var frames = List(ObjectsSection, FrameList, "frames");
        var record = frames.FirstOrDefault(v => v.Items?[FName].Text == frame) ?? throw new InvalidDataException($"The model has no frame {frame}.");
        var at = record.Items!.FindIndex(v => v?.Name == "MomentBeam");
        if (!Model.File.Program.StartsWith("ETABS", StringComparison.Ordinal) || at < 0) // ETABS itself
            throw Refused($"the moment frame beam connection type of frame {frame}: this {record.Class} of format {record.Format} has no place for it");
        if (type is null)
        {
            record.Items[at] = new Value { Kind = Kind.Record, Name = "MomentBeam" };
            Changed();
            return;
        }
        var beam = Blank("FrameMomentBeam", 5);
        double[] fields = [1, 0, type.SidePlate ? 3 : 2, type.Option, type.Values.A, type.Values.B, type.Values.C, type.Plate, 0, 0, type.Ends];
        for (var i = 0; i < fields.Length; i++)
            if (beam.Items![i].Kind == Kind.Double) SetDouble(beam.Items[i], fields[i]);
            else beam.Items[i].Number = (long)fields[i];
        record.Items[at] = Named(beam, "MomentBeam");
        if (record.Format == 14 && type != new MomentBeam(false, 1, MomentBeam.Defaults, 1, 1)) NotProvenInEtabs($"moment frame beam connection type of frame {frame}"); // ETABS 20.0's save has one kind only
        Changed();
    }

    /// <summary>A frame's connection type; null when it has none. A record that holds anything else is said, not taken for another.</summary>
    internal static MomentBeam? MomentBeamOf(Value frame)
    {
        if (frame.Items!.FirstOrDefault(v => v?.Name == "MomentBeam") is not { Class: "FrameMomentBeam", Items: { } f }) return null;
        return f.Count == 11 && f[2].Number is 2 or 3 && f[3].Number is >= 1 and <= 3 && f[7].Number is >= 1 and <= 5 && f[10].Number is >= 1 and <= 3
            ? new(f[2].Number == 3, (int)f[3].Number, (f[4].Double, f[5].Double, f[6].Double), (int)f[7].Number, (int)f[10].Number)
            : throw new InvalidDataException($"frame {frame.Items![FName].Text} has a moment frame beam connection type that is not known");
    }
}
