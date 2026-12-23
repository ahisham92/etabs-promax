namespace CsiProMax.ProgramFiles;

/// <summary>Line springs and area springs in ETABS's own file, as ETABS 23.2 Ultimate saved them through its API on
/// VD02-spandrel (FINALSAVES 2026-12-16): FS16 area spring CPM-AS1 on F1@Story2 (Shell@30 field 32, as SAFE 20.1's
/// Shell@28), FS20 line spring CPM-LS9 (U3 1000) on B1@Story2 (the LineSpringProperty format 3 SAFE 20.1 writes, in the
/// same list, and the frame's field 25).</summary>
public sealed partial class EdbEdits
{
    /// <summary>The frame field that holds a line spring's 1-based place in ETABS 23.2's Frame@17 (FS20: 0 to 1 on B1).</summary>
    const int FLineSpring = 25;

    bool IsEtabsFile => Model.File.Program.StartsWith("ETABS", StringComparison.Ordinal); // ETABS itself

    /// <summary>ETABS 23.2's file: frames are Frame@17, the format of FS20's, so its line spring list is the one FS20 shows.</summary>
    bool EtabsLineSprings => (IsEtabsFile || IsSafe227) && List(ObjectsSection, FrameList, "frames").All(f => f.Format == 17);

    /// <summary>Assigns a line spring property to a frame, or takes it off (null), as ETABS 23.2 saved
    /// FrameObj.SetSpringAssignment("31", "CPM-LS9") (FS20): the property's 1-based place in field 25 of its Frame@17.
    /// SAFE 20.1's Frame@14 has the same first 60 fields, so its field 25 is taken as the same place, not proven in SAFE (Ahmed
    /// 2026-12-23). An older ETABS frame is refused by name.</summary>
    public void SetLineSpring(string frame, string? property)
    {
        if (!EtabsLineSprings && !IsSafe20) throw Refused($"a line spring on frame {frame}; it is proven on ETABS 23.2's own file"); // ETABS itself
        var f = FindFrame(frame);
        var springs = Model.Section(PropertiesSection).Field("Unknown8")?.Items ?? [];
        var at = property is null ? 0 : springs.FindIndex(x => x.Field("Name")?.Text == property) + 1;
        if (property is not null && at == 0) throw new InvalidDataException($"The model has no line spring {property}.");
        if (f.Items![FLineSpring].Kind != RecordLayouts.Kind.Int32) throw NoTemplate($"frame {frame}'s line spring slot");
        f.Items[FLineSpring].Number = at;
        NotProvenIn227($"line spring on frame {frame}");
        Changed();
    }
}
