using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Joint constraints of every kind, added and changed (Define > Joint Constraints; Ahmed 2026-12-23: no way for "things you
/// can't do"). The saves have bodies (P1, DD1) and diaphragms (x055, DD1), and both are one record: the kind, the axis, the six degrees of freedom, the
/// place of the coordinate system. The other kinds go in the same places with the numbers CSI's published API gives them
/// (eConstraintType), so they are named as not proven. A weld's tolerance is read and written in the one number of the record that stands between the coordinate
/// system and the switches, as SAP2000 saved one itself (Q3d, 2026-12-23: 0.013, the same record byte for byte); it is 0 in every other kind.</summary>
public sealed partial class SdbEdits
{
    /// <summary>SAP2000's constraint kinds as its tables name them: its number, whether it has an axis, and its degrees of freedom (none, along the
    /// system, or along each joint's own axes). Diaphragms go in before bodies, as SAP2000 takes them from its tables (DD1).</summary>
    internal static readonly (string Name, int Number, bool Axis, string[] Dofs)[] ConstraintKinds =
    [
        ("Diaphragm", 2, true, []), ("Body", 1, false, ["UX", "UY", "UZ", "RX", "RY", "RZ"]), ("Plate", 3, true, []), ("Rod", 4, true, []), ("Beam", 5, true, []),
        ("Equal", 6, false, ["UX", "UY", "UZ", "RX", "RY", "RZ"]), ("Local", 7, false, ["U1", "U2", "U3", "R1", "R2", "R3"]), ("Weld", 8, false, ["UX", "UY", "UZ", "RX", "RY", "RZ"]),
        ("Line", 13, false, ["UX", "UY", "UZ", "RX", "RY", "RZ"]),
    ];

    /// <summary>The place of a weld's tolerance in the bytes after a constraint's switches.</summary>
    const int ConstraintTolerance = ConstraintSystem + 4;

    /// <summary>What the record of a plate, rod, beam, equal, local, weld or line constraint says; null for another kind or shape.</summary>
    internal static (string Kind, string Axis, bool[] Dofs, double Tolerance)? OtherConstraint(Value c)
    {
        var kind = Array.Find(ConstraintKinds, k => k.Number > 2 && k.Number == c.Field("Type")?.Number);
        if (kind.Name is null || c.Field("Axis")?.Number is not (>= 0 and <= 4) || c.Items is not { Count: 13 } || c.Items[3].Items is not { Count: 6 } six) return null;
        var axis = (int)c.Field("Axis")!.Number;
        var rest = ConstraintRest(c);
        if (kind.Axis != axis > 0 || rest.Length != DiaphragmZ.Length || !rest.AsSpan(ConstraintTolerance + 8).SequenceEqual(DiaphragmZ.AsSpan(ConstraintTolerance + 8))) return null;
        var tolerance = BitConverter.ToDouble(rest, ConstraintTolerance);
        if (kind.Name == "Weld" ? !(double.IsFinite(tolerance) && tolerance >= 0) : tolerance != 0) return null;
        var ints = six.Select(v => (byte)v.Number).Concat(rest.Take(ConstraintSystem)).ToArray();
        var dofs = Enumerable.Range(0, 6).Select(i => BitConverter.ToInt32(ints, i * 4)).ToArray();
        return dofs.Any(n => n is not (0 or 1)) ? null : (kind.Name, axis > 0 ? DiaphragmAxes[axis - 1] : "", [.. dofs.Select(n => n == 1)], tolerance);
    }

    /// <summary>Adds a constraint of any kind, or gives one the model has other data; its joints stay in it.</summary>
    public void SetConstraint(string name, string kindName, string axisName, string? system, bool[] dofs, bool multiLevel, double tolerance = 0, bool semiRigid = false)
    {
        var kind = Array.Find(ConstraintKinds, k => k.Name.Equals(kindName, StringComparison.OrdinalIgnoreCase));
        if (kind.Name is null) throw Refused($"constraint {name} of kind {kindName}");
        var axis = kind.Axis ? Array.FindIndex(DiaphragmAxes, a => a.Equals(axisName, StringComparison.OrdinalIgnoreCase)) + 1 : 0;
        if (kind.Axis && axis == 0) throw Refused($"{kindName} constraint {name} about {axisName}: SAP2000 has X, Y, Z and Auto");
        if (dofs.Length != 6) throw new ArgumentException("A constraint has six degrees of freedom.");
        if (kind.Name == "Weld" && !(double.IsFinite(tolerance) && tolerance >= 0)) throw new ArgumentException("A weld's tolerance is a distance.");
        var place = SystemPlace(system);
        Unlocked();
        var list = List("Constraints", create: true);
        var c = list.Find(x => x.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true);
        var had = c is not null;
        if (c is not null && c.Field("Type")!.Number is not (1 or 2) && OtherConstraint(c) is null) throw Refused($"a change to constraint {name}, of a kind not known");
        if (c is null) { c = Blank("CONSTRAINTARRAY", 2); SetText(c.Field("Name")!, name); list.Add(c); Recount("Constraints"); }
        // A diaphragm made semi-rigid or rigid again and nothing else, which SAP2000 saved (Q4b).
        var onlySemi = had && kind.Number == 2 && c.Field("Type")!.Number == 2 && c.Field("Axis")!.Number == axis && ConstraintSystemOf(c) == place && ConstraintRest(c)[ConstraintMultiLevel] != 0 == multiLevel;
        c.Field("Type")!.Number = kind.Number;
        c.Field("Axis")!.Number = axis;
        var ints = new byte[24];
        for (var i = 0; i < 6; i++) ints[i * 4] = (byte)(kind.Dofs.Length > 0 && dofs[i] ? 1 : 0);
        var switches = c.Items![3];
        switches.Items = ints.Take(6).Select(b => new Value { Kind = Kind.Byte, Number = b }).ToList();
        switches.Rows = 1; switches.Columns = 6;
        var rest = (byte[])DiaphragmZ.Clone();
        ints.AsSpan(6).CopyTo(rest);
        BitConverter.TryWriteBytes(rest.AsSpan(ConstraintSystem), place);
        if (kind.Name == "Weld") BitConverter.TryWriteBytes(rest.AsSpan(ConstraintTolerance), tolerance);
        if (kind.Number == 2) (rest[ConstraintMultiLevel], rest[ConstraintSemiRigid]) = ((byte)(multiLevel ? 1 : 0), (byte)(semiRigid ? 1 : 0));
        SetConstraintRest(c, rest);
        if (kind.Number > 2 && (had || kind.Name != "Weld")) NotProven($"{kind.Name.ToLowerInvariant()} constraint {name}");
        else if (had && !onlySemi) NotProven($"{kind.Name.ToLowerInvariant()} constraint {name} changed");
    }
}
