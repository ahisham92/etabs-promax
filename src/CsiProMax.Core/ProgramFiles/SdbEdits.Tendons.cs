using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Tendons drawn between two joints, as SAP2000 26.3 saved them (sap-kinds-am T01 on D19011 and sap-kind-abcm
/// P01-B2 on the pile model, Ahmed's PC, 2026-12-06: the four tendon tables imported with TX1, 2 m level along X,
/// segments Start of Tendon and Linear, MaxDiscLen 1.524, load group ALL).</summary>
public sealed partial class SdbEdits
{
    /// <summary>The tendon T01 saved (TX1, joint 8240 to a new joint 2 m along X, section 6T22(BEAM), the first): a frame
    /// record with field 42 3 and 51 5, its tendon data holding the two segments, 2 pieces of 1 m along its chord and its
    /// tendon's cable data. P01-B2 saved the same bytes but for its joints and coordinates. Its GUID is empty, as SAP2000
    /// left it.</summary>
    static readonly byte[] TendonSeed = Convert.FromHexString("010D535F4C494E454F424A45435453040000000354583100000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000102000000A60F0000231D000001000000000000000000000000000000000000000000000000000000020000000600000001000000000000E03F0900000000000000000000000000000000000000000000000000000000000000000000000000400000000000000040000000000000000000000000000001000100000000000000000000000000000000000000000000000000000000000001060000000000000000000000000000000000000000000000000000000100010A00000001010101010101010101010A000000010101010101010101010000000000000000000C00000001155459566563746F7253706563696669636174696F6E01000000010000000100000003000000010000000000000000000000000000000000F03F00000000000000000000000000000000010300000003000000000000000000F03F0000000000000080000000000000000000000000000000000000000000000000000000000000F0BF0000000000000000000000000000F03F0000000000000000010300000003000000000000000000F03F0000000000000080000000000000000000000000000000000000000000000000000000000000F0BF0000000000000000000000000000F03F0000000000000000010A0000000000000000000000000000000000000000000300000003000000010300000001075459506F696E74010000009A999999999925409A99999999992540666666666666324001075459506F696E74010000009A999999999927409A99999999992540666666666666324001075459506F696E74010000009A999999999929409A9999999999254066666666666632400102000000000000000000F03F000000000000F03F000000000000000000000000010E535F505454656E646F6E44617461010000000200000001020000000113535F54656E646F6E5365676D656E744461746102000000010000009A999999999925409A999999999925406666666666663240000000000113535F54656E646F6E5365676D656E744461746102000000030000009A999999999929409A99999999992540666666666666324000000000FCA9F1D24D62F83F0100000000000000000000000000010B535F4361626C65446174610100000001000000000800000067226C787A597C4067226C787A597C4067226C787A597C40A60A462575029A3FA60A462575029A3F00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000010B535F437572766544617461010000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000050000000900000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000");

    /// <summary>The hinge assignment SAP2000 gave the new tendon (T01 and P01-B2, the same bytes), not a blank one as
    /// for a frame drawn in a model analysed before.</summary>
    static readonly byte[] TendonHingeSeed = Convert.FromHexString("0112535F4672616D6548696E676541737369676E02000000010000000000000000000111535F48696E67654F76657277726974657303000000009A9999999999C93F01009A9999999999B93F0107535F48696E676508000000000000000000000000000000000000000000000000000000000000000000000001000000010000009A9999999999B93F000000000000F03F010D48696E6765415343453431313701000000030000000200000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000059C000000000000059400000000000005940000000009A9999999999B93F00000000000000000001000000000000007B14AE47E17A843F00000000000000000000000000000000000000000000000000000000000059C000000000000000000000594000000000000059409A9999999999C93F9A9999999999C93F00000000000000000000E03F010000000100000001000000009A9999999999B93F000000000000000000001040010D48696E6765415343453431313301000000030000000200000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000059C000000000000059400000000000005940000000009A9999999999B93F00000000000000000002000000000000007B14AE47E17A843F010000000100000001000000009A9999999999B93F000000000000000000001040010E535F48696E676546454D413335360100000003000000000000000200000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000059C000000000000059400000000000005940000000009A9999999999B93F00100000000B0000000000000000000000010F535F48696E676543616C7472616E730200000000000000000000000000F03F01000000000000000000000000000000000000000000000000000000000000000000000000000000100000000B00000001000000000000000000000000000000000000000000000000000001333333333333D33F9A9999999999B93F000100000001000000333333333333F33F0500000000");

    /// <summary>The tendon segment types SAP2000 keeps by code (T01 1 Start of Tendon, 3 Linear).</summary>
    const long TendonStart = 1, TendonLinear = 3;

    /// <summary>The tendon sections' list, where the model keeps it, or null when it has none.</summary>
    List<Value>? TendonSectionList()
    {
        var block = root.Items!.FirstOrDefault(v => v.Kind == Kind.Group && v.Items?.Any(x => x.Name == "LinkProperties") == true);
        return block?.Items!.Where(x => x.Kind == Kind.Present).SelectMany(p => p.Items ?? []).FirstOrDefault(x => x.Name == "TendonSections")?.Items;
    }

    /// <summary>Adds a straight level tendon from joint I to joint J, as the four tendon tables imported saved it (T01,
    /// P01-B2): a copy of T01's record with its joints, its section's place, its length twice, its axes (FrameAxes, as a
    /// frame's), its two segments at the joints and its discretization length. SAP2000 cut T01's 2 m into 2 equal pieces
    /// of its 1.524 m discretization length, kept 6 output stations (2 m at 0.5 m plus 2, as a beam, under its minimum 9) and 2 in field 12:
    /// only a tendon that the same length rule cuts into 2 pieces (longer than the discretization length, not longer than
    /// twice it) is written. A sloping one, a curved one, or another load group than ALL is refused: no save shows it.</summary>
    public string AddTendon(string name, string jointI, string jointJ, string section, double maxDiscLength)
    {
        Unlocked();
        if (!(maxDiscLength > 0)) throw new ArgumentException("A tendon's discretization length is more than 0.");
        var points = List("Points");
        var frames = List("Frames");
        var i = Find(points, JName, jointI, "joint", "S_POINTOBJECTS", 3);
        var j = Find(points, JName, jointJ, "joint", "S_POINTOBJECTS", 3);
        if (i == j) throw Refused("a tendon from a joint to itself");
        Unique(frames, FName, name, "frame or tendon");
        var sections = TendonSectionList() ?? [];
        var place = sections.FindIndex(t => t.Field("Name")?.Text == section);
        if (place < 0) throw new InvalidDataException($"The model has no tendon section {section}.");
        var hinges = HingeList();
        if (hinges.Count != frames.Count) throw NoTemplate("a hinge assignment for every frame");

        var (fi, fj) = (i.Items!, j.Items!);
        double xi = fi[JX].Double, yi = fi[JY].Double, zi = fi[JZ].Double, xj = fj[JX].Double, yj = fj[JY].Double, zj = fj[JZ].Double;
        double dx = xj - xi, dy = yj - yi, dz = zj - zi;
        var chord = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (Math.Abs(dz) > 1e-9 * chord) throw Refused("a sloping tendon: the saves showed a level one only");
        var pieces = (int)Math.Ceiling(chord / maxDiscLength - 1e-12);
        if (pieces != 2) throw Refused($"a tendon of {N(chord)} cut into {pieces} pieces of at most {N(maxDiscLength)}: the saves showed one cut into 2");

        var t = Model.Layouts.ReadRecord(TendonSeed, Model.Version);
        var f = t.Items!;
        SetText(f[FName], name);
        f[FJointI].Number = points.IndexOf(i) + 1;
        f[FJointJ].Number = points.IndexOf(j) + 1;
        f[FSection].Number = place + 1;
        SetDouble(f[FLength], chord);
        SetDouble(f[FLength2], chord);
        var axes = FrameAxes(dx, dy, dz);
        SetAxes(f[FAxes], axes);
        SetAxes(f[FAxes2], axes);
        f[12].Number = pieces;
        // Output stations as a beam's: the length at the spacing, rounded, plus two (T01: 2 m at 0.5 m, 6, under its
        // minimum of 9, which SAP2000 did not raise it to).
        f[FStations].Number = (long)Math.Round(chord / f[FMaxSpacing].Double) + 2;
        var curve = f[f.FindIndex(x => x.Name == "CurvePoints")];
        for (var k = 0; k <= pieces; k++)
        {
            var q = curve.Items![k].Items!;
            SetDouble(q[0], xi + dx * k / pieces); SetDouble(q[1], yi + dy * k / pieces); SetDouble(q[2], zi + dz * k / pieces);
        }
        foreach (var piece in f[45].Items!) SetDouble(piece, chord / pieces);
        var pt = t.Field("PTTendon")!;
        var segments = pt.Field("Segments")!.Items!;
        segments[0].Field("Type")!.Number = TendonStart;
        segments[1].Field("Type")!.Number = TendonLinear;
        foreach (var (s, x, y, z) in new[] { (segments[0], xi, yi, zi), (segments[1], xj, yj, zj) })
        {
            SetDouble(s.Field("X")!, x); SetDouble(s.Field("Y")!, y); SetDouble(s.Field("Z")!, z);
        }
        SetDouble(pt.Field("MaxDiscLength")!, maxDiscLength);
        frames.Add(t);
        Recount("Frames");
        hinges.Add(Model.Layouts.ReadRecord(TendonHingeSeed, Model.Version));
        Count(Hinges());
        Connect(i, FrameObject, frames.Count);
        Connect(j, FrameObject, frames.Count);
        NewObject(i, JFlags, JFlags2);
        NewObject(j, JFlags, JFlags2);
        return name;
    }
}
