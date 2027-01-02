using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>
/// Assign > Frame, Shell and Joint items the .e2k has no keyword for, written into the object's own record as ETABS 23.2
/// saved them on Ahmed's run copy (request 18, 2026-12-06, one change a save through ETABS's API or its tables):
/// - A01 partial fixity on beam B608 (M3 released at both ends, 5000 at each): a FrameFixity@1 record in the frame's
///   field 139 (i 1, b 0, a 6 by 2 table of springs: P V2 V3 T M2 M3 by I and J), beside the releases in field 64.
/// - A02 insertion point mirror and joint offsets (cardinal 8, mirror about 2, Global offsets Z 0.05 at both ends):
///   field 62 is the mirror about 2, field 61 the stiffness transform, and a FrameOffset@1 record names the frame,
///   [2, 0, 0], five numbers (the last two the Z offsets at I and J) and the system (1 Global; -1 Local, series 3's 135).
/// - A04 frame added mass 0.05: FrameMass@1 in field 138 (i 1, b 0, the mass).
/// - A05 output stations Min Stations 7: StationBySpacing 0, MinNumSta 7, and field 26 (the stations the frame has) 7, as
///   series 3's 136 did on another model (Min Stations 5: field 26 went to 5).
/// - A06 area added mass 0.02: ShellMass@1 after the shell's modifiers (a new GUID, i 1, b 0, the mass).
/// - A07 joint added mass 1.5 1.5 0 0 0 0: JointMass@2 before the joint's restraint (i 1, b 0, the six masses, i 1, i 0).
/// Nothing else in those records changed. Mirror about 3, offsets other than Z and a Local system came with AS1 (EdbEdits.AssignKinds.cs).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The mirror flag's field, two after the cardinal point: SAFE 20.1's Frame@14 has both eight places earlier.</summary>
    internal static int MirrorAt(Value frame) => frame.Format <= 16 ? FMirror2 - 8 : FMirror2;

    internal const int FTransformStiffness = 61, FMirror2 = 62, SMaterialOverwrite = 31, SEdgeConstraint = 58;
    /// <summary>The order of the releases in a FrameFixity table's rows, as the API's arrays give them.</summary>
    public static readonly string[] FixityDofs = ["P", "V2", "V3", "T", "M2", "M3"];

    Value FrameRecord(string frame) => Find(List(ObjectsSection, FrameList, "frames"), FName, frame, "frame", "Frame", IsSafe20 ? Safe20Frame : 17);

    static Value I32(long n) => new() { Kind = Kind.Int32, Number = n };
    static Value Byte0() => new() { Kind = Kind.Byte };
    static Value Dbl(double d) { var v = new Value { Kind = Kind.Double, Bytes = new byte[8] }; SetDouble(v, d); return v; }

    /// <summary>Assign > Frame > Additional Mass (A04): 0 takes it off.</summary>
    public void SetFrameMass(string frame, double mass)
    {
        if (mass < 0 || double.IsNaN(mass)) throw Refused($"an added mass of {mass}");
        var record = FrameRecord(frame);
        NotProvenIn227($"added mass on frame {frame}");
        var field = record.Field("Mass") ?? throw NoTemplate("a frame's added mass field");
        var at = record.Items!.IndexOf(field);
        record.Items[at] = mass == 0 ? new Value { Kind = Kind.Record, Name = "Mass" }
            : new Value { Kind = Kind.Record, Name = "Mass", Class = "FrameMass", Format = 1, Items = [I32(1), Byte0(), Dbl(mass)] };
        Changed();
    }

    /// <summary>Partial fixity springs (A01): springs[dof, end] by <see cref="FixityDofs"/> and I (0) or J (1); all 0 takes
    /// the record off. The releases are written first (SetFrameReleases).</summary>
    public void SetFramePartialFixity(string frame, double[,] springs)
    {
        var record = FrameRecord(frame);
        NotProvenIn227($"partial fixity on frame {frame}");
        var field = record.Field("Fixity") ?? throw NoTemplate("a frame's partial fixity field");
        var at = record.Items!.IndexOf(field);
        var values = new List<Value>();
        var any = false;
        for (var d = 0; d < 6; d++)
            for (var e = 0; e < 2; e++)
            {
                if (springs[d, e] < 0 || double.IsNaN(springs[d, e])) throw Refused($"a partial fixity spring of {springs[d, e]}");
                any |= springs[d, e] != 0;
                values.Add(Dbl(springs[d, e]));
            }
        record.Items[at] = !any ? new Value { Kind = Kind.Record, Name = "Fixity" }
            : new Value { Kind = Kind.Record, Name = "Fixity", Class = "FrameFixity", Format = 1,
                Items = [I32(1), Byte0(), new Value { Kind = Kind.Table, Name = "Springs", Rows = 6, Columns = 2, Items = values }] };
        Changed();
    }

    /// <summary>Insertion point mirror about 2 and Global Z joint offsets at I and J (A02), the others none.</summary>
    public void SetFrameInsertion(string frame, bool mirror2, double zi, double zj) => SetFrameInsertion(frame, mirror2, false, [0, 0, zi, 0, 0, zj], false);

    /// <summary>Assign > Shell > Material Overwrite (A09 of request 19: F32's None to C 50MPa = shell field 31 from 0 to
    /// the material's place from 1); null or "None" takes it off.</summary>
    public void SetAreaMaterialOverwrite(string area, string? material)
    {
        // SAFE 20.1's areas (format 28) have the same field, by its place among the ones around it.
        var shell = IsSafe20 ? FindArea(area) : Find(List(ObjectsSection, ShellList, "areas"), SName, area, "area", "Shell", 30);
        var place = 0;
        if (material is { Length: > 0 } && !material.Equals("None", StringComparison.OrdinalIgnoreCase))
        {
            var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
            place = materials.FindIndex(m => m.Field("Name")?.Text == material) + 1;
            if (place == 0) throw new InvalidDataException($"The model has no material {material}.");
        }
        shell.Items![SMaterialOverwrite].Number = place;
        Changed();
    }

    /// <summary>Assign > Shell > Rib Locations: a point a rib of a ribbed or waffle slab runs through, as ETABS 23.2 saved R1 to R5
    /// (2026-12-31); 0 and 0 is none.</summary>
    public void SetAreaRibLocation(string area, double x, double y)
    {
        var shell = FindArea(area);
        SetDouble(shell.Field("RibX") ?? throw Refused($"the rib location of area {area}, whose record is of a version no save shows it in"), x);
        SetDouble(shell.Field("RibY")!, y);
        NotProven($"the rib location of area {area}"); // SAFE only: ETABS's place of it in the same record (2027-01-02)
        Changed();
    }

    /// <summary>Assign > Shell > Auto Edge Constraint (A11 of request 19: F32 off = shell field 58 from 1 to 0).</summary>
    public void SetAreaEdgeConstraint(string area, bool on)
    {
        var shell = FindArea(area);
        shell.Items![SEdgeConstraint].Number = on ? 1 : 0;
        // SAFE 20.1's shorter record has the same 1 in the same field of every area (RC-PN); no save of it shows a 0.
        if (IsSafe20) NotProven($"auto edge constraint of area {area}");
        Changed();
    }

    // A new area is a copy of another one: the other's added mass is not its own (draw_opening after a floor of the slab was
    // given a mass, every-command test on RC-PN, 2026-12-23).
    static void ClearAreaMass(Value shell)
    {
        if (shell.Field("Mass") is { Class: "ShellMass" } mass) shell.Items![shell.Items.IndexOf(mass)] = new Value { Kind = Kind.Record, Name = "Mass" };
    }

    // The same for its material overwrite and auto edge constraint, which every area of ETABS's own files has at 0 and 1
    // unless one was assigned (a new floor beside one with an overwrite refused the save, 2026-12-23).
    static void NoAssignmentsOfCopiedArea(Value shell)
    {
        ClearAreaMass(shell);
        NoEdgeReleases(shell);
        if (shell.Format != 30) return;
        shell.Items![SMaterialOverwrite].Number = 0;
        shell.Items[SEdgeConstraint].Number = 1;
        // Nor its floor cracking, corner thicknesses, joint offsets and stiffness transform (AS1a to AS1c, 2026-12-23).
        if (shell.Field("CrackedSection") is { Class: not null } cracking) shell.Items[shell.Items.IndexOf(cracking)] = new Value { Kind = cracking.Kind, Name = cracking.Name };
        if (ThicknessesOf(shell).Count > 0 && ThicknessAt(shell) is { } at)
        {
            shell.Items[at].Items![0].Number = 0;
            foreach (var t in shell.Items[at + 1].Items!) SetDouble(t, 0);
        }
        var top = shell.Items.IndexOf(shell.Field("InsertionTop")!);
        if (AreaOffsetsOf(shell).Offsets.Count > 0)
        {
            shell.Items[top + 1].Number = -1;
            foreach (var c in shell.Items[top + 2].Items!) { c.Items![0].Number = 0; for (var d = 1; d < 4; d++) SetDouble(c.Items[d], 0); }
        }
        shell.Items[top + 3].Number = 0;
    }

    // A new frame is a copy of another one too: the other's added mass, partial fixity, mirror about 2, angle and least number
    // of mesh segments are not its own (a beam drawn beside one with a mass refused the save, 2026-12-23). Each goes back to
    // what a frame with nothing assigned has in ETABS's own files. A column's angle is set where the column is made.
    static void NoAssignmentsOfCopied(Value frame)
    {
        var f = frame.Items!;
        foreach (var name in new[] { "Mass", "Fixity", "CrackedSection", "MomentBeam" })
            if (frame.Field(name) is { Class: not null } field) f[f.IndexOf(field)] = new Value { Kind = field.Kind, Name = name };
        if (SelfWeightOf(frame) > 0) f[SelfWeightAt(frame)].Number = 0; // nor its self weight option (2026-12-31: a beam drawn after one at Full Length read back Full Length)
        f[MirrorAt(frame)].Number = 0;
        f[MirrorAt(frame) + 1].Number = 0;
        (f[FloorMeshAt(frame)].Number, f[FloorMeshAt(frame) + 1].Number) = (0, 1); // no floor meshing option given
        if (HoldsLimits(frame)) for (var k = 0; k < 18; k++) f[LimitsAt(frame) + k].Number = 0;
        if (FrameMaterialOf(frame) != 0) f[FMaterialOverwrite].Bytes = [.. f[FMaterialOverwrite].Bytes.Take(4), 0, 0, 0, 0];
        if (FrameOffsetsOf(frame) is not null && frame.Field("Offset") is { } moved) f[f.IndexOf(moved)] = new Value { Kind = moved.Kind, Name = moved.Name };
        if (f[FKind].Number != ColumnKind) SetDouble(f[FAngle], 0);
        if (frame.Format == 17 && f[FAutoMesh] is { Class: "S_FrameAutoMesh", Format: 1, Items.Count: > 5 } mesh && mesh.Items[3].Number == 1)
        {
            mesh.Items[3].Number = 0;
            mesh.Items[5].Number = 2;
        }
    }

    /// <summary>Assign > Shell > Additional Mass (A06): 0 takes it off.</summary>
    public void SetAreaMass(string area, double mass)
    {
        if (mass < 0 || double.IsNaN(mass)) throw Refused($"an added mass of {mass}");
        var shell = Find(List(ObjectsSection, ShellList, "areas"), SName, area, "area", "Shell", ShellFormat);
        var field = shell.Field("Mass") ?? throw NoTemplate("an area's added mass field");
        var at = shell.Items!.IndexOf(field);
        if (mass == 0) { shell.Items[at] = new Value { Kind = Kind.Record, Name = "Mass" }; Changed(); return; }
        var guid = new Value { Kind = Kind.Text };
        SetText(guid, Guid.NewGuid().ToString("D"));
        shell.Items[at] = new Value { Kind = Kind.Record, Name = "Mass", Class = "ShellMass", Format = 1, Items = [guid, I32(1), Byte0(), Dbl(mass)] };
        Changed();
    }

    /// <summary>Assign > Joint > Additional Mass (A07): UX UY UZ RX RY RZ; all 0 takes it off. SAFE 20.1 writes the same
    /// record with 0 in its last two numbers where ETABS 23.2 writes 1 and 0 (Ehab's joint-mass.FDB, SAFE 20.1's own
    /// Assign > Joint > Additional Mass on joint 1, issue 784, 2026-12-17).</summary>
    public void SetJointMass(string joint, IReadOnlyList<double> masses)
    {
        if (masses.Count != 6 || masses.Any(m => m < 0 || double.IsNaN(m))) throw Refused("added masses other than six of 0 or more");
        var record = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8);
        var field = record.Field("Mass") ?? throw NoTemplate("a joint's added mass field");
        var at = record.Items!.IndexOf(field);
        record.Items[at] = masses.All(m => m == 0) ? new Value { Kind = Kind.Record, Name = "Mass" }
            : new Value { Kind = Kind.Record, Name = "Mass", Class = "JointMass", Format = 2,
                Items = [I32(1), Byte0(), new Value { Kind = Kind.List, Name = "Mass", Items = masses.Select(Dbl).ToList() }, I32(IsSafe20 ? 0 : 1), I32(0)] };
        Changed();
    }
}
