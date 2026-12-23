using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A link property the file has, changed (2026-12-23: the writer refused every change to one, 9 of the 212 single changes).
/// The changed link is made with the step that adds a new one and takes the old one's place, name and GUID (PutInPlaceOf).
/// What the Engine's lines do not say stays as the file has it. ETABS's own saves of changed links are the same records (LC1
/// and LC2, 2026-12-23): only the values given move, and one given another type holds nothing of the old type.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The fields a link's type and directions fill: type, effective stiffness and damping, nonlinear stiffness, fixed
    /// directions, the two matrices, the type's values, the active and nonlinear flags, the hysteresis types, and a multilinear
    /// link's points.</summary>
    static readonly int[] LinkTypeFields = [3, 9, 10, 11, 12, 13, 14, 15, 17, 18, 19, 28, 29];

    /// <summary>
    /// Changes link <paramref name="name"/> to what <paramref name="asNow"/> adds. <paramref name="asWas"/> adds the link the
    /// Engine read from the file, when the type is the same and only its lines are known: a value both builds agree on is
    /// kept as the file has it (a gap's opening, a coupled term), so a change of one stiffness loses nothing. Null when the type
    /// changes, or when the form's rows say every value of the link (<paramref name="fromRows"/>).
    /// </summary>
    public void ChangeLinkProperty(string name, Action<EdbEdits, string>? asWas, Action<EdbEdits, string> asNow, bool fromRows, IReadOnlyCollection<int> stillFixed)
    {
        var list = PropertyList("Links", "the link property list");
        var old = list[DefinitionAt(list, d => d.Field("Name")?.Text, name, "link property") - 1];
        if (!Is(old, "LinkProperty", 8)) throw Refused($"changing link property {name}, whose record is of another format");
        Value? built = null;
        if (asWas is not null)
        {
            asWas(this, Passing(name));
            built = list[^1];
            list.RemoveAt(list.Count - 1);
        }
        asNow(this, Passing(name));
        var made = list[^1];
        for (var k = 0; k < made.Items!.Count; k++)
        {
            if (made.Items[k].Name is "Name" or "Guid") continue;
            var typed = LinkTypeFields.Contains(k);
            if (!typed && (!fromRows || k == LinkColour)) made.Items[k] = old.Items![k];
            else if (typed && built is not null) made.Items[k] = Kept(old.Items![k], built.Items![k], made.Items[k]);
        }
        // The U2 and U3 shear distances are a linear link's own: a link given another type starts without them.
        if (!fromRows && old.Items![3].Number != made.Items[3].Number) { SetDouble(made.Items[7], 0); SetDouble(made.Items[8], 0); }
        for (var d = 0; d < 6; d++)
        {
            // A direction the Engine no longer has is not nonlinear, and one it gives a stiffness is not fixed.
            if (made.Items[17].Items![d].Number == 0 && !stillFixed.Contains(d)) made.Items[18].Items![d].Number = 0;
            if (stillFixed.Contains(d)) (made.Items[12].Items![d].Number, made.Items[17].Items![d].Number) = (1, old.Items![17].Items![d].Number);
            else if (!fromRows) made.Items[12].Items![d].Number = 0;
        }
        // A coupled stiffness or damping needs both its directions.
        for (int j = 0, k = 0; j < 6; j++)
            for (var i = 0; i <= j; i++, k++)
                if (made.Items[17].Items![i].Number == 0 || made.Items[17].Items![j].Number == 0) { SetDouble(made.Items[13].Items![k], 0); SetDouble(made.Items[14].Items![k], 0); }
        PutInPlaceOf(list, name, "link property");
    }

    /// <summary>A friction isolator given by its effective stiffness only: U1 is made nonlinear with that stiffness, because with U1
    /// linear ETABS could not build the analysis model (probe on Ehab's PC, 2026-12-14; PropertyDefs.LinksForEtabs says the same in
    /// the .e2k).</summary>
    public void SetFrictionAxial(string name)
    {
        var f = PropertyList("Links", "the link property list").First(l => l.Field("Name")?.Text == name).Items!;
        if (f[3].Number != 7 || f[17].Items![0].Number == 0) return;
        f[18].Items![0].Number = 1;
        SetDouble(f[11].Items![0], f[9].Items![0].Double);
        Changed();
    }

    /// <summary>The file's value where the change does not touch it, the new one where it does, list item by list item.</summary>
    static Value Kept(Value old, Value was, Value now)
    {
        if (Same(was, now)) return old;
        if (was.Items is { } w && now.Items is { } n && old.Items is { } o && w.Count == n.Count && o.Count == n.Count)
        {
            for (var i = 0; i < n.Count; i++) n[i] = Kept(o[i], w[i], n[i]);
            return now;
        }
        return now;
    }

    static bool Same(Value a, Value b) =>
        a.Kind == b.Kind && a.Number == b.Number && a.Text == b.Text && (a.Bytes ?? []).AsSpan().SequenceEqual(b.Bytes ?? [])
        && (a.Items?.Count ?? 0) == (b.Items?.Count ?? 0) && (a.Items ?? []).Zip(b.Items ?? []).All(p => Same(p.First, p.Second));
}
