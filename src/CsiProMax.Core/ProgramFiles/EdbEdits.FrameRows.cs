using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Design > Concrete Frame Design > View/Revise Overwrites: a beam's live load reduction factor, learned from ETABS 23.2's
/// own saves (edits3 183 and 184, 2026-12-04: the table route set beam 31's LLRF 0 to 0.7 on "Concrete Beam Overwrites -
/// ACI 318-14"). ETABS keeps it in the frame's concrete design record (the 2463542F record inside the frame's auto mesh
/// record, AnalysisResults' frame mesh piece): field 14 is the LLRF with its sign turned for a user's value (-0.7),
/// positive for the program's own (1 or the one it worked out; 183 holds 0.74 to 0.77 on four beams). Field 94, 0 to 256
/// on every beam in 184, is the meshed flag a changed model clears (AnalysisResults.ModelChanged), not the overwrite. The field is the same for every code
/// (188: the BS 8110-97 table showed the 0.7 set under ACI 318-14), so the overwrite of any code's beam table is this one
/// field. Only LLRF is proven; any other overwrite field is refused (Ahmed 2026-12-06, every-button test).
/// </summary>
public sealed partial class EdbEdits
{
    public const string BeamOverwriteTable = "Concrete Beam Overwrites - ";
    const string FrameDesignHolder = "F515121A-D220-4BC6-8782-0080413075A1", FrameDesignRecord = "2463542F-1FE4-4951-8C01-C19FC9D5E2B5";
    const int FrameLlrf = 14;

    /// <summary>The frame's concrete design record (184's place), or null.</summary>
    static Value? FrameDesign(Value frame)
    {
        if (frame.Field("AutoMesh") is not { Items: { Count: > 11 } mesh } || mesh[11] is not { Class: FrameDesignHolder, Items: { Count: > 3 } holder }) return null;
        return holder[3] is { Class: FrameDesignRecord, Format: 3, Items.Count: > FrameLlrf } d ? d : null;
    }

    /// <summary>A beam's LLRF overwrite (0 takes it off: ETABS's 1, the program's own).</summary>
    public void SetFrameLlrf(string frame, double llrf)
    {
        var record = Find(List(ObjectsSection, FrameList, "frames"), FName, frame, "frame", "Frame", 17);
        if (llrf is < 0 or > 1) throw Refused($"an LLRF of {llrf}");
        var d = FrameDesign(record) ?? NewFrameDesign(frame, record);
        if (d.Items![FrameLlrf].Kind != Kind.Double) throw NoTemplate($"frame {frame}'s LLRF field of the 184 shape");
        SetDouble(d.Items[FrameLlrf], llrf == 0 ? 1 : -llrf);
        Changed();
    }

    /// <summary>The design record for a beam that has none (00-base's own beams, whose file was saved before ETABS made them):
    /// the one ETABS 23.2 gave such a beam in F01, with this beam's section. The beam's unbraced length ratios (fields 15
    /// and 16) are left at 1, where ETABS works out its own as it saves, so the save says it is not proven.</summary>
    Value NewFrameDesign(string frame, Value record)
    {
        var none = NoTemplate($"frame {frame}'s concrete design record of the 184 shape");
        if (IsSafe20 || record.Items![FKind].Number != BeamKind || record.Field("AutoMesh")?.Items is not { Count: > 11 } mesh || mesh[11].Class != RecordReader.NothingObject) throw none;
        var made = Fresh(SeedRecord("FrameDesign@1", "beam"));
        mesh[11] = Named(made, mesh[11].Name);
        var d = FrameDesign(record) ?? throw none;
        d.Items![8].Number = record.Items[FSection].Number;
        NoSaveShows($"LLRF of beam {frame}, which had no design record of its own");
        return d;
    }

    /// <summary>The user's LLRF overwrite the file keeps for a frame (by its unique name), or null when it has none.</summary>
    public static double? FrameLlrfOf(ProgramModel file, string frame)
    {
        var frames = file.Section(ObjectsSection).Items?[FrameList].Items ?? [];
        var record = frames.FirstOrDefault(v => v.Items?[FName].Text == frame);
        return record is not null && FrameDesign(record) is { } d && d.Items![FrameLlrf].Double < 0 ? -d.Items[FrameLlrf].Double : null;
    }
}
