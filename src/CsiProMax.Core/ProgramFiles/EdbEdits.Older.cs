using Kind = CsiProMax.ProgramFiles.RecordLayouts.Kind;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// ETABS 23.2's own records put into an older file (Ahmed 2027-01-02: a file is always saved in the version it has). The first object
/// or definition of its kind is made from a record ETABS 23.2 saved (Seeds/records-etabs.txt); an older file gets it with the format
/// numbers and the fields its version has.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Whether ETABS 23.2's saved records serve this file: one of 23.2, or an older one they are fitted to.</summary>
    bool TakesSeeds => IsEtabsFile && (Model.Version >= RecordLayouts.NewestEtabs || Model.IsOlderEtabs);

    Value ReadSeed(string hex, int version)
    {
        if (!Model.IsOlderEtabs) return Model.Layouts.ReadRecord(Convert.FromHexString(hex), version);
        return Fitted(RecordLayouts.OlderEtabs.ReadRecord(Convert.FromHexString(hex), RecordLayouts.NewestEtabs));
    }

    /// <summary>A record of 23.2 with the fields this file's version has; one the version is not known to keep is refused by name.</summary>
    Value Fitted(Value v, (string Class, int Format)? owner = null)
    {
        if (v.Items is null || v.Absent) return v;
        if (v.Class is not { } cls || v.Kind is not (Kind.Record or Kind.RecordNoFlag))
        {
            for (var i = 0; i < v.Items.Count; i++) v.Items[i] = Fitted(v.Items[i], owner);
            return v;
        }
        var own = Model.WrittenFormat(cls, v.Format) ?? throw NoTemplate($"{cls} as this version keeps it");
        var fields = (owner is { } o ? Model.Layouts.Of($"{cls}<{o.Class}.{o.Format}", own, Model.Version) ?? Model.Layouts.Of($"{cls}<{o.Class}", own, Model.Version) : null) // a record another holds in a form of its own, as the reader takes it
            ?? Model.Layouts.Of(cls, own, Model.Version) ?? throw NoTemplate($"the layout of {cls} format {own}");
        var (items, at) = (new List<Value>(), 0);
        Fit(fields, v.Items, ref at, items, (cls, own));
        if (at != v.Items.Count) throw NoTemplate($"{cls} as this version keeps it");
        return new Value { Kind = v.Kind, Name = v.Name, Class = cls, Format = v.Format, FileFormat = own == v.Format ? null : own, Items = items };
    }

    void Fit(IReadOnlyList<RecordLayouts.Field> fields, List<Value> from, ref int at, List<Value> to, (string Class, int Format) owner)
    {
        foreach (var f in fields)
        {
            switch (f.Kind)
            {
                case Kind.Named: Fit(Model.Layouts.Of(f.Name!, 0, Model.Version)!, from, ref at, to, owner); continue;
                case Kind.Aside: (to[^1].After ??= []).AddRange(BlankFields(f.Items!)); continue;
                case Kind.Since or Kind.Before:
                    var (here, there) = (Model.Version >= f.Size == (f.Kind == Kind.Since), RecordLayouts.NewestEtabs >= f.Size == (f.Kind == Kind.Since));
                    if (here && !there) (to[^1].After ??= []).Add(new Value { Kind = Kind.Group, Name = f.Name, Items = BlankFields(f.Items!) });
                    else if (here) to.Add(Fitted(from[at++], owner));
                    else if (there) { to.Add(new Value { Kind = Kind.Group, Name = f.Name, Absent = true }); at++; }
                    continue;
            }
            if (at >= from.Count) throw NoTemplate($"{owner.Class} as this version keeps it");
            var v = from[at++];
            if (f.Kind == Kind.Absent) { to.Add(RecordReader.NotThere(f.Items![0])); continue; }
            if (f.Kind == Kind.Group && v.Kind == Kind.Group)
            {
                var (inner, n) = (new List<Value>(), 0);
                Fit(f.Items!, v.Items!, ref n, inner, owner);
                to.Add(new Value { Kind = Kind.Group, Name = v.Name, Items = inner });
                continue;
            }
            to.Add(Fitted(v, owner));
        }
    }
}
