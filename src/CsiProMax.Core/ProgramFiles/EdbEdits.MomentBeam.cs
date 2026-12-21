using Kind = CsiProMax.ProgramFiles.RecordLayouts.Kind;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A beam's Moment Frame Beam Connection Type (Frame Assignments - Moment Frame Beam Connection Type), written as ETABS
/// 20.0 Ultimate saved it: Ehab's U1a-connection-type.EDB of 00-base (branch ehab/ultimate-saves, etabs/saves/ultimate,
/// issue 802, 2026-12-14), beam B1 at Story1 given Type Reduced Beam Section, ConnLoc I-End Only, RBSOption Program
/// Default through ETABS's table. ETABS 20.0 keeps it as the frame's FrameMomentBeam@5 record (layouts-etabs.txt,
/// Frame.19.14@14 field MomentBeam), which a beam without one has empty (U2a-U2c, the same import without the row). Its
/// own .e2k says the row as SPECMOMENTBEAM "RBS" RBSTYPE "PROGCALC" (U1a-connection-type.e2k).
/// One save shows one record, so the writer sets exactly that record (1, 0, 2, 1, 0.625, 0.75, 0.2, 1, 0, 0, 1) or takes
/// it away; which field holds the type, the end or the RBS option is not learnt, so any other row stays refused by
/// name. ETABS 23.2's frame (Frame@17) has no such field and no save of ETABS 23.2 with a connection type is in hand, so
/// it is refused there too.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The fields of U1a's FrameMomentBeam@5: Reduced Beam Section, I-End Only, Program Default.</summary>
    internal static readonly double[] RbsIEndProgramDefault = [1, 0, 2, 1, 0.625, 0.75, 0.2, 1, 0, 0, 1];

    /// <summary>Gives frame <paramref name="frame"/> (its unique name) U1a's connection type (Reduced Beam Section, I-End
    /// Only, Program Default), or with <paramref name="rbs"/> false takes its connection type away.</summary>
    public void SetMomentBeam(string frame, bool rbs)
    {
        var frames = List(ObjectsSection, FrameList, "frames");
        var record = frames.FirstOrDefault(v => v.Items?[FName].Text == frame) ?? throw new InvalidDataException($"The model has no frame {frame}.");
        var at = record.Items!.FindIndex(v => v?.Name == "MomentBeam");
        if (!Model.File.Program.StartsWith("ETABS", StringComparison.Ordinal) || !Is(record, "Frame", 14) || at < 0) // ETABS itself
            throw Refused($"the moment frame beam connection type of frame {frame}; only ETABS 20.0's own save (U1a) shows where it is kept, and this is a {record.Class} of format {record.Format}");
        if (!rbs)
        {
            record.Items[at] = new Value { Kind = Kind.Record, Name = "MomentBeam" };
            Changed();
            return;
        }
        var beam = Blank("FrameMomentBeam", 5);
        for (var i = 0; i < RbsIEndProgramDefault.Length; i++)
            if (beam.Items![i].Kind == Kind.Double) SetDouble(beam.Items[i], RbsIEndProgramDefault[i]);
            else beam.Items[i].Number = (long)RbsIEndProgramDefault[i];
        record.Items[at] = Named(beam, "MomentBeam");
        Changed();
    }

    /// <summary>Whether a FrameMomentBeam record is U1a's (Reduced Beam Section, I-End Only, Program Default).</summary>
    internal static bool IsRbsIEndProgramDefault(Value beam) =>
        beam is { Class: "FrameMomentBeam", Format: 5, Items: { } f } && f.Count == RbsIEndProgramDefault.Length
        && f.Select((v, i) => (v.Kind == Kind.Double ? v.Double : v.Number) == RbsIEndProgramDefault[i]).All(x => x);
}
