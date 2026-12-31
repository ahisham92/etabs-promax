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
        // New ones of every kind, and a diaphragm given another axis: SAP2000 opened them and saved the same records (NP4 C03 to C09, C13; a Weld Q3d, a semi-rigid diaphragm Q4b, 2026-12-23).
    }

    /// <summary>Takes a constraint about to be deleted out of the auto wind loads, auto seismic loads and response spectrum
    /// cases that name it by its place (P1's winds, S04's Q-ECC), with its value in every list beside, and moves the later
    /// places down by one, as the joints' entries move. SAP2000's own save after it (Q8's DGB and DGD, 2026-12-23) says the same of winds
    /// that had only the deleted one; one of several, an eccentricity override or a user seismic load was in no save, so that is named as not proven.</summary>
    void ConstraintLeavesLoads(string name, int place)
    {
        var diaphragm = List("Constraints")[place - 1].Field("Type")?.Number == 2;
        var order = List("Constraints").Take(place - 1).Count(x => x.Field("Type")?.Number == 2);
        var count = List("Constraints").Count(x => x.Field("Type")?.Number == 2);
        var changed = false;
        void Out(List<Value>? fields, string key, Value? tick, bool wind = false)
        {
            if (fields?.Find(v => v.Name == key) is not { } on) return;
            var beside = fields.Where(v => v.Kind == Kind.List).ToList();
            void Take(int at, int of)
            {
                foreach (var l in beside.Where(l => l.Items?.Count == of))
                {
                    l.Items!.RemoveAt(at);
                    if (l.Items.Count == 0) { l.Items = null; l.Rows = l.Columns = 0; } else Count(l);
                }
            }
            if (on.Items is { Count: > 0 } places)
            {
                var (at, had) = (places.FindIndex(x => x.Number == place), places.Count);
                if (at >= 0) Take(at, had);
                foreach (var x in on.Items ?? []) if (x.Number > place) { x.Number--; changed = true; }
                changed |= at >= 0 && !(wind && had == 1);
                if (at >= 0 && tick is not null && tick.Number == had) tick.Number = had - 1;
                if (at >= 0 && had == 1 && key == "EccDiaphragms" && tick is not null) tick.Number = 0;
            }
            // Without an override a load keeps one value, 0, for each diaphragm (S04).
            else if (diaphragm && key == "EccDiaphragms" && beside.Exists(l => l.Items?.Count == count)) Take(order, count);
        }
        foreach (var w in root.Field("AutoWindLoads")?.Items ?? []) if (w.Field("Exposure")?.Items is { } e) Out(e, "Diaphragms", e[0], wind: true);
        foreach (var q in root.Field("AutoSeismicLoads")?.Items ?? [])
        {
            Out(q.Items, "EccDiaphragms", q.Field("EccOverrides"));
            if (q.Field("User")?.Items is not { } user) continue;
            Out(user, "Diaphragms", q.Field("User")!.Field("Count"));
            // SAP2000 leaves one zero in each empty list of User Loads, in every auto seismic load, when a diaphragm goes (DGD, 2026-12-23).
            if (diaphragm && user is { Count: 9 } && user[0].Number == 0)
                foreach (var l in user.Skip(1).Take(7).Where(l => l.Items is null))
                {
                    l.Items = [l == user[1] ? new Value { Kind = Kind.Int32 } : new Value { Kind = Kind.Double, Bytes = new byte[8] }];
                    Count(l);
                }
        }
        // The winds and the user loads as SAP2000 26.3 leaves them after its own delete of the second of three diaphragms (Q11, 2026-12-31). It keeps the eccentricity
        // of the one deleted and lists it under the next one, which then has two; here it goes with its diaphragm.
        changed = false;
        foreach (var c in root.Field("LoadCases")?.Items ?? [])
            if (c.Field("HystereticDamping")?.Items?.FirstOrDefault() is { Kind: Kind.Raw, Items: { } lists } block)
            {
                Out(lists, "EccDiaphragms", null);
                if (lists.TrueForAll(l => l.Items is null)) { block.Bytes = (byte[])block.Bytes.Clone(); block.Bytes[63] = 0; block.Items = null; }
            }
        if (changed) NotProven($"constraint {name} deleted while response spectrum cases name it beside others, or one after it");
    }
}
