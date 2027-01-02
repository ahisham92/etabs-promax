using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

public sealed partial class SdbEdits
{
    /// <summary>The bytes of a body constraint's record after its six degrees of freedom, as SAP2000 26.3 saved CPM-BODY in
    /// its P1 save of 2026-12-14 (pc-captures/tonight/results/P1: Define > Joint Constraints, Body, GLOBAL, UX UY RZ).
    /// The record is CONSTRAINTARRAY@2 with Type 1 and Axis 0; the six degrees of freedom UX to RZ are six whole numbers
    /// (1 yes, 0 no) over the list's six bytes and the first 18 of the bytes after it (P1: 1 1 0 0 0 1).</summary>
    internal static readonly byte[] BodyRest = Convert.FromHexString("0100000000000000000000000001000000000000000000000000000000000000000000000000000000000000000000000000000000000000");

    /// <summary>Puts a constraint in another coordinate system: its place in the list of systems, as DD1's constraints in
    /// GLOBAL, CSYS1 and CSYS2 have it (2026-12-23).</summary>
    public void SetConstraintSystem(string name, string? system)
    {
        var place = SystemPlace(system);
        Unlocked();
        var c = List("Constraints").Find(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no constraint {name}.");
        var rest = ConstraintRest(c).ToArray();
        if (rest.Length < ConstraintSystem + 4) throw Refused($"the coordinate system of constraint {name}, kept in a block not seen");
        BitConverter.TryWriteBytes(rest.AsSpan(ConstraintSystem), place);
        SetConstraintRest(c, rest);
    }

    /// <summary>Adds a body constraint with the degrees of freedom UX, UY, UZ, RX, RY, RZ given, in GLOBAL as P1 shows it or in
    /// another system (DD1's BCSYS1 and BCSYS2, 2026-12-23: the system's place where GLOBAL has 1).</summary>
    public void AddBody(string name, bool[] dofs, string? system = null)
    {
        var place = SystemPlace(system);
        Unlocked();
        if (dofs.Length != 6) throw new ArgumentException("A body constraint has six degrees of freedom.");
        var list = List("Constraints", create: true);
        if (list.Any(c => c.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true)) throw new InvalidDataException($"The model already has a constraint {name}.");
        var c = Blank("CONSTRAINTARRAY", 2);
        SetText(c.Field("Name")!, name);
        c.Field("Type")!.Number = 1;
        c.Field("Axis")!.Number = 0;
        var ints = new byte[24];
        for (var i = 0; i < 6; i++) ints[i * 4] = dofs[i] ? (byte)1 : (byte)0;
        var switches = c.Items![3];
        switches.Items = ints.Take(6).Select(b => new Value { Kind = Kind.Byte, Number = b }).ToList();
        switches.Rows = 1; switches.Columns = 6;
        byte[] rest = [.. ints.Skip(6), .. BodyRest];
        BitConverter.TryWriteBytes(rest.AsSpan(ConstraintSystem), place);
        SetConstraintRest(c, rest);
        list.Add(c);
        Recount("Constraints");
    }

    /// <summary>A body constraint's six degrees of freedom, or null when the record is not one as P1 shows it.</summary>
    internal static bool[]? BodyDofs(Value c)
    {
        // An older file's body has axis 4 (Auto), 26.3's none: a body has no axis (2027-01-02).
        if (c.Field("Type")?.Number != 1 || c.Field("Axis")?.Number is not (0 or 4) || c.Items is not { Count: 13 } || c.Items[3].Items is not { Count: 6 } six) return null;
        var rest = ConstraintRest(c);
        if (rest.Length != 18 + BodyRest.Length || !rest.AsSpan(22).SequenceEqual(BodyRest.AsSpan(4))) return null;
        var ints = six.Select(v => (byte)v.Number).Concat(rest.Take(18)).ToArray();
        var dofs = new bool[6];
        for (var i = 0; i < 6; i++)
        {
            var n = BitConverter.ToInt32(ints, i * 4);
            if (n is not (0 or 1)) return null;
            dofs[i] = n == 1;
        }
        return dofs;
    }
}
