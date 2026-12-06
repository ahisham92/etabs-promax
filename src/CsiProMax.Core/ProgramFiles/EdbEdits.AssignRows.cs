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
/// Nothing else in those records changed. What the saves did not show (mirror about 3, offsets other than Z, a Local
/// system with offsets, output stations by spacing) is refused by name.
/// </summary>
public sealed partial class EdbEdits
{
    internal const int FTransformStiffness = 61, FMirror2 = 62;
    /// <summary>The order of the releases in a FrameFixity table's rows, as the API's arrays give them.</summary>
    public static readonly string[] FixityDofs = ["P", "V2", "V3", "T", "M2", "M3"];

    Value FrameRecord(string frame) => Find(List(ObjectsSection, FrameList, "frames"), FName, frame, "frame", "Frame", 17);

    static Value I32(long n) => new() { Kind = Kind.Int32, Number = n };
    static Value Byte0() => new() { Kind = Kind.Byte };
    static Value Dbl(double d) { var v = new Value { Kind = Kind.Double, Bytes = new byte[8] }; SetDouble(v, d); return v; }

    /// <summary>Assign > Frame > Additional Mass (A04): 0 takes it off.</summary>
    public void SetFrameMass(string frame, double mass)
    {
        if (mass < 0 || double.IsNaN(mass)) throw Refused($"an added mass of {mass}");
        var record = FrameRecord(frame);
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

    /// <summary>Insertion point mirror about 2 and Global Z joint offsets at I and J (A02). A frame with an offset record
    /// already (series 3's Local zero offsets) gets the Global one only when it had no offsets.</summary>
    public void SetFrameInsertion(string frame, bool mirror2, double zi, double zj)
    {
        var record = FrameRecord(frame);
        var f = record.Items!;
        if (f[FMirror2].Kind != Kind.Byte && f[FMirror2].Kind != Kind.Int32) throw NoTemplate("a frame's mirror field");
        f[FMirror2].Number = mirror2 ? 1 : 0;
        var old = f[FOffset];
        if (zi == 0 && zj == 0)
        {
            if (old.Class is not null && !(old.Items![8].Number == -1 && old.Items.Skip(3).Take(5).All(v => v.Double == 0)))
                throw Refused($"taking the Global joint offsets off frame {frame}; no save showed that yet");
        }
        else
        {
            if (old.Class is not null && !(old.Items![8].Number == -1 && old.Items.Skip(3).Take(5).All(v => v.Double == 0)) && old.Items![8].Number != 1)
                throw Refused($"frame {frame}, which has joint offsets of another kind already");
            var offset = Blank("FrameOffset", 1);
            offset.Items![0].Number = 1;
            offset.Items[1].Number = List(ObjectsSection, FrameList, "frames").IndexOf(record) + 1;
            offset.Items[2].Items = [I32(2), I32(0), I32(0)];
            SetDouble(offset.Items[6], zi);
            SetDouble(offset.Items[7], zj);
            offset.Items[8].Number = 1;
            f[FOffset] = Named(offset, old.Name);
        }
        Changed();
    }


    /// <summary>Assign > Shell > Additional Mass (A06): 0 takes it off.</summary>
    public void SetAreaMass(string area, double mass)
    {
        if (mass < 0 || double.IsNaN(mass)) throw Refused($"an added mass of {mass}");
        var shell = Find(List(ObjectsSection, ShellList, "areas"), SName, area, "area", "Shell", 30);
        var field = shell.Field("Mass") ?? throw NoTemplate("an area's added mass field");
        var at = shell.Items!.IndexOf(field);
        if (mass == 0) { shell.Items[at] = new Value { Kind = Kind.Record, Name = "Mass" }; Changed(); return; }
        var guid = new Value { Kind = Kind.Text };
        SetText(guid, Guid.NewGuid().ToString("D"));
        shell.Items[at] = new Value { Kind = Kind.Record, Name = "Mass", Class = "ShellMass", Format = 1, Items = [guid, I32(1), Byte0(), Dbl(mass)] };
        Changed();
    }

    /// <summary>Shell field 31: the area's material overwrite, the material's 1-based place in the material list (0 none).</summary>
    internal const int SMaterialOverwrite = 31;

    /// <summary>Assign > Shell > Material Overwrite (A09 of request 19, ETABS 23.2 on Ahmed's run copy 2026-12-06: area 2,
    /// F32 at LVL 02-TOC, None to C 50MPa through SetMaterialOverwrite): field 31 went from 0 to 2, C 50MPa's place in the
    /// material list, and the project information's field 14 from 2 to 1; nothing else changed, so the same two are written.
    /// Only an area with no overwrite gets one: no save showed one changed or taken off.</summary>
    public void SetAreaMaterialOverwrite(string area, string material)
    {
        var shell = Find(List(ObjectsSection, ShellList, "areas"), SName, area, "area", "Shell", 30);
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var place = materials.FindIndex(m => m.Field("Name")?.Text == material);
        if (place < 0) throw new InvalidDataException($"The model has no material {material}.");
        if (shell.Items is not { Count: > SMaterialOverwrite } f || f[SMaterialOverwrite].Kind is not (Kind.Int32 or Kind.Byte)) throw NoTemplate("an area's material overwrite field");
        if (f[SMaterialOverwrite].Number != 0) throw Refused($"changing area {area}'s material overwrite it has already; no save showed that yet");
        f[SMaterialOverwrite].Number = place + 1;
        var info = At(1, "/2/ProjectInformation@6/14");
        if (info.Kind is not (Kind.Int32 or Kind.Byte)) throw NoTemplate("the project information's field 14");
        info.Number = 1;
        Changed();
    }

    /// <summary>Assign > Joint > Additional Mass (A07): UX UY UZ RX RY RZ; all 0 takes it off.</summary>
    public void SetJointMass(string joint, IReadOnlyList<double> masses)
    {
        if (masses.Count != 6 || masses.Any(m => m < 0 || double.IsNaN(m))) throw Refused("added masses other than six of 0 or more");
        var record = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8);
        var field = record.Field("Mass") ?? throw NoTemplate("a joint's added mass field");
        var at = record.Items!.IndexOf(field);
        record.Items[at] = masses.All(m => m == 0) ? new Value { Kind = Kind.Record, Name = "Mass" }
            : new Value { Kind = Kind.Record, Name = "Mass", Class = "JointMass", Format = 2,
                Items = [I32(1), Byte0(), new Value { Kind = Kind.List, Name = "Mass", Items = masses.Select(Dbl).ToList() }, I32(1), I32(0)] };
        Changed();
    }
}
