using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Frame hinges written into an ETABS model file without the program (Ahmed 2026-12-04: "Write ETABS hinges from the
/// Engine"). The hinge properties sit in the loads section's item 11, a list of HingeProperty@3 records, with no count
/// kept anywhere else (162 of edit series 3 added the first, H1, and only that item changed).
/// </summary>
public sealed partial class EdbEdits
{
    const int HingePropertyList = 11;

    // HingeProperty@3: its two numbers after the name are 1 and 2 for the axial P hinge of 162; no other kind is proven.
    const int HingeKindA = 2, HingeKindB = 3;

    /// <summary>Adds a symmetric axial P hinge of the user's (162 of series 3: H1 through A(0,0) B(1,0) C(1.1,0.02)
    /// D(0.2,0.02) E(0.2,0.04) as force/SF and displacement/SF, IO/LS/CP 0.003/0.012/0.015, isotropic) as a copy of
    /// another axial P hinge of the model, or of the file given for shapes when the model has none. ETABS keeps the curve
    /// as 13 points: on each side B, the point half way from B to C, C, the point half way from C to D, D and E, mirrored
    /// for compression (B there at -0), with A once in the middle; and the acceptance criteria as given and mirrored.</summary>
    public void AddAxialPHinge(string name, string like, IReadOnlyList<(double Force, double Displacement)> points, double io, double ls, double cp)
    {
        if (points.Count != 5) throw Refused($"{points.Count} hinge points; give A to E");
        if (points[0] != (0, 0)) throw Refused("a hinge whose point A is not (0, 0)");
        if (!(io > 0 && io <= ls && ls <= cp)) throw Refused($"acceptance criteria {N(io)}, {N(ls)}, {N(cp)}; give IO <= LS <= CP, above 0");

        var section = Model.Section(LoadsSection).Items;
        if (section is null || section.Count <= HingePropertyList || section[HingePropertyList].Kind != Kind.List)
            throw new InvalidDataException("The model has no hinge property list where the program keeps it.");
        var list = section[HingePropertyList];
        if (list.Items?.Any(h => h.Field("Name")?.Text == name) == true) throw Refused($"a second hinge property named {name}");
        var template = Hinge(list.Items, like) ?? Hinge(shapes?.Section(LoadsSection).Items?.ElementAtOrDefault(HingePropertyList)?.Items, like)
            ?? throw new InvalidDataException($"Neither the model nor the file given for shapes has a hinge property {like}.");
        if (!Is(template, "HingeProperty", 3) || template.Items![HingeKindA].Number != 1 || template.Items[HingeKindB].Number != 2)
            throw Refused($"a hinge like {like}, which is not an axial P hinge of the proven format");
        var nonlinear = template.Field("Nonlinear");
        if (nonlinear is null || !Is(nonlinear, "HingeNonlinearProperty", 5) || nonlinear.Field("IsSymmetric")?.Number != 1 || nonlinear.Field("NPoints")?.Number != 13)
            throw Refused($"a hinge like {like}, which is not symmetric with 13 curve points");

        var hinge = Fresh(template);
        SetText(hinge.Field("Name")!, name);
        var curve = hinge.Field("Nonlinear")!.Field("Curves")?.Items?.FirstOrDefault();
        if (curve is null || !Is(curve, "HingeSSCurve", 2)) throw NoTemplate("a hinge's curve");

        (double F, double D) b = points[1], c = points[2], d = points[3], e = points[4];
        (double F, double D) Half((double F, double D) p, (double F, double D) q) => ((p.F + q.F) / 2, (p.D + q.D) / 2);
        var side = new[] { b, Half(b, c), c, Half(c, d), d, e };
        var all = Enumerable.Reverse(side).Select(p => (F: -p.F, D: -p.D)).Append((F: 0.0, D: 0.0)).Concat(side).ToList();
        Doubles(curve.Field("Displacement")!, all.Select(p => p.D));
        Doubles(curve.Field("Force")!, all.Select(p => p.F));
        Doubles(curve.Field("PositiveAcceptance")!, [io, ls, cp]);
        Doubles(curve.Field("NegativeAcceptance")!, [-io, -ls, -cp]);

        (list.Items ??= []).Add(hinge);
        Changed();

        static Value? Hinge(List<Value>? hinges, string like) => hinges?.FirstOrDefault(h => h.Field("Name")?.Text == like);
    }

    /// <summary>Assigns ETABS's automatic ASCE 41-17 hinge to a concrete frame at a relative distance, every other field
    /// as the program gives it: M3 on a beam ("Concrete Beam" table) or P-M2-M3 on a column ("Concrete Column"), as 410
    /// of edit series 4 did on beam 31 at 0.1 and 410b on column 1 at 0.9. ETABS keeps the hinge in a list of the frame's
    /// hinge record, with their count beside it: a copy of the frame's own default hinge (the record after the
    /// overwrites), its first eight bytes FF FF FF FF 0 0 0 0, the next 6, the relative distance, the next four values and
    /// the last 0, and in its ASCE 41-17 record the table (1 concrete beam, 2 concrete column) and the degree of freedom
    /// (2 M3, 6 P-M2-M3). Further hinges on a frame follow the first (N04). Other degrees of freedom, steel frames and user hinges are refused
    /// until a save of ETABS's shows them.</summary>
    public void AddFrameHinge(string frame, double relativeDistance, string dof)
    {
        if (!(relativeDistance >= 0 && relativeDistance <= 1)) throw Refused($"a hinge at relative distance {N(relativeDistance)}; give 0 to 1");
        var record = FindFrame(frame);
        var f = record.Items!;
        var (table, code) = (f[FKind].Number, dof) switch
        {
            (BeamKind, "M3") => (1, 2),
            (ColumnKind, "P-M2-M3" or "PM2M3") => (2, 6),
            _ => throw Refused($"the {dof} hinge on frame {frame}, a {(f[FKind].Number == BeamKind ? "beam" : f[FKind].Number == ColumnKind ? "column" : "brace")}; the series proved M3 on a beam and P-M2-M3 on a column"),
        };
        var sections = PropertyList("FrameSections", "the frame section list");
        var section = sections.ElementAtOrDefault((int)f[FSection].Number - 1) ?? throw NoTemplate($"frame {frame}'s section");
        var materials = PropertyList("Materials", "the material list");
        if (materials.ElementAtOrDefault((int)section.Items![MaterialOfSection].Number - 1)?.Field("Type")?.Number != 2)
            throw Refused($"a hinge on frame {frame}, whose section {section.Field("Name")!.Text} is not of a concrete; the series proved concrete frames only");

        var hinge = f[FHinge];
        if (!Is(hinge, "FrameHingeAssign", 2)) throw NoTemplate($"frame {frame}'s hinge record");
        var h = hinge.Items!;
        var list = hinge.Field("Hinges");
        var own = hinge.Field("Property");
        if (list is null || own is null || !Is(own, "HingeProperty", 10) || h[HingeCount].Kind != Kind.Int32)
            throw NoTemplate($"frame {frame}'s hinge record of the 23.2 layout, with its list and its own default hinge");
        var held = list.Items ?? [];
        if (h[HingeCount].Number != held.Count) throw NoTemplate($"frame {frame}'s hinge count {N(h[HingeCount].Number)} beside a list of {held.Count}");

        var item = AutoHinge(own, relativeDistance, table, code) ?? throw NoTemplate($"frame {frame}'s default hinge's ASCE 41-17 record");
        // A further hinge goes after the frame's others, the count beside the list going up (N04, 2026-12-05: B608 with
        // M3 at 0.05 and 0.95, two copies of the same record but for the distance).
        list.Items = [.. held, Named(item, null)];
        h[HingeCount].Number = held.Count + 1;
        Changed();
    }

    /// <summary>ETABS's automatic ASCE 41-17 hinge on a frame, from the frame's own default hinge (its hinge record's
    /// Property): table 1 concrete beam or 2 concrete column, degree of freedom 2 M3 or 6 P-M2-M3. Null when the default
    /// hinge has no ASCE 41-17 record.</summary>
    internal static Value? AutoHinge(Value own, double relativeDistance, int table, int code)
    {
        var item = own.Clone();
        var p = item.Items!;
        p[0].Bytes = [0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0];
        SetDouble(p[1], 0); p[1].Bytes[0] = 6;
        SetDouble(p[2], relativeDistance);
        SetDouble(p[3], 0);
        p[5].Number = 0;
        SetDouble(p[6], 0);
        SetDouble(p[7], 0);
        p[^1].Number = 0;
        var asce = item.Field("ASCE4117");
        if (asce is null || !Is(asce, "HingeASCE4117", 5)) return null;
        asce.Items![0].Number = table;
        asce.Items[1].Number = code;
        return item;
    }

    /// <summary>The automatic hinges a frame's hinge record holds, as (column, relative distance), when every one of them
    /// is the ASCE 41-17 hinge <see cref="AutoHinge"/> makes, value for value; null otherwise (a user hinge, other
    /// values), so the reader writes nothing it cannot name.</summary>
    internal static List<(bool Column, double Distance)>? AutoHinges(Value hinge)
    {
        if (!Is(hinge, "FrameHingeAssign", 2) || hinge.Field("Hinges")?.Items is not { Count: > 0 } held || hinge.Field("Property") is not { } own) return null;
        var found = new List<(bool, double)>();
        foreach (var item in held)
        {
            if (item.Items is not { Count: > 7 } p || item.Field("ASCE4117")?.Items is not { Count: > 1 } a) return null;
            var (table, code) = ((int)a[0].Number, (int)a[1].Number);
            if ((table, code) is not ((1, 2) or (2, 6))) return null;
            if (AutoHinge(own, p[2].Double, table, code) is not { } made || !SameLeaves(made, item)) return null;
            found.Add((table == 2, p[2].Double));
        }
        return found;
    }

    static bool SameLeaves(Value a, Value b)
    {
        if (a.Items is null || b.Items is null) return a.Items is null && b.Items is null && a.Number == b.Number && a.Bytes.AsSpan().SequenceEqual(b.Bytes);
        return a.Items.Count == b.Items.Count && a.Items.Zip(b.Items).All(x => SameLeaves(x.First, x.Second));
    }

    /// <summary>The names of the walls with hinges from a place among the areas on, counted from 1.</summary>
    IEnumerable<string?> WallsWithHinges(int from) => ItemsAt(ObjectsSection, ShellList).Skip(from - 1).Where(HasWallHinges).Select(s => s.Field("Name")?.Text);

    /// <summary>True for an area with hinges of Assign > Shell > Wall Hinge.</summary>
    internal static bool HasWallHinges(Value shell) => shell.Field("Hinge")?.Field("Hinges")?.Items is { Count: > 0 };

    /// <summary>True for a hinge property ETABS made for an object it was assigned to (W1H1), not one the user defined: field 18
    /// begins with 2 on it and with 0 on a user's. Field 19 is the object's place, and stays when Convert Auto To User Prop makes
    /// the hinge the user's (WH.EDB beside WH3.EDB, WALLHINGE of 2026-12-31).</summary>
    internal static bool GeneratedHinge(Value property) => MadeForObject(property) && property.Items![18].Bytes is { Length: 8 } own && BitConverter.ToInt32(own) != 0;

    /// <summary>True for a P-M3 fiber hinge with fibers of its own, ETABS's or the user's.</summary>
    internal static bool OwnFibers(Value property) => property.Format == 3 && property.Items is { Count: > 19 } f && f[HingeKindA].Number == 12
        && property.Field("FiberHinge") is { Items.Count: > 0 } own && own.Items[0].Number == 0 && own.Field("Fibers")?.Items is { Count: > 0 };

    /// <summary>True for an area with a hinge that names the user's property at this place in the list, from 1 (WH3).</summary>
    internal static bool UsesHinge(Value shell, int place) => HasWallHinges(shell) && shell.Field("Hinge")!.Field("Hinges")!.Items!.Any(h => h.Items is { Count: > 0 } i && i[0].Bytes is { Length: 8 } b && BitConverter.ToInt32(b) == place);

    Value UserFiberHinge(string name, string what) => ItemsAt(LoadsSection, HingePropertyList).FirstOrDefault(h => h.Field("Name")?.Text == name) is { } h && OwnFibers(h) ? h
        : throw Refused($"{what} {name}, which is not a fiber hinge with fibers of its own");

    /// <summary>Add Copy of Property on a fiber hinge: the whole record again at the end of the list under its new name, the user's (WH5; WH8 of one ETABS made).</summary>
    public void CopyFiberHinge(string from, string name)
    {
        var list = Model.Section(LoadsSection).Items![HingePropertyList].Items!;
        if (list.Exists(h => h.Field("Name")?.Text == name)) throw Refused($"a second hinge property named {name}");
        var copy = Fresh(UserFiberHinge(from, "copying"));
        SetText(copy.Field("Name")!, name);
        copy.Items![18].Bytes = [0, 0, 0, 0, .. copy.Items[18].Bytes![4..]];
        list.Add(copy);
        Changed();
    }

    /// <summary>Another name for a user's fiber hinge: the name alone changes, its wall has it by its place (WH7).</summary>
    public void RenameFiberHinge(string name, string to)
    {
        if (ItemsAt(LoadsSection, HingePropertyList).Any(h => h.Field("Name")?.Text == to)) throw Refused($"a second hinge property named {to}");
        SetText(UserFiberHinge(name, "renaming").Field("Name")!, to);
        Changed();
    }

    /// <summary>The fibers of a user's hinge: areas, places and materials where they differ (WH4), one taken out with all its record holds
    /// (WH10), one added as a fiber typed in, with no parts of its own after it (WH9). A fiber is known by its three values, then by its
    /// place and material; those left are paired in their order.</summary>
    public void SetHingeFibers(string name, IReadOnlyList<(string Material, double Area, double Coord2)> to)
    {
        var own = UserFiberHinge(name, "changing").Field("FiberHinge")!;
        var held = own.Field("Fibers")!.Items!;
        if (to.Count == 0) throw Refused($"hinge {name} without fibers");
        var free = held.ToList();
        var record = new Value?[to.Count];
        bool Is(Value f, (string Material, double Area, double Coord2) t) => f.Field("Area")!.Double == t.Area && f.Field("Coord2")!.Double == t.Coord2 && MaterialNameAt(Model, f.Field("Material")!.Number) == t.Material;
        for (var i = 0; i < to.Count; i++) if (free.Find(f => Is(f, to[i])) is { } same) { record[i] = same; free.Remove(same); }
        for (var i = 0; i < to.Count; i++) if (record[i] is null && free.Find(f => Is(f, (to[i].Material, f.Field("Area")!.Double, to[i].Coord2))) is { } there) { record[i] = there; free.Remove(there); }
        for (var i = 0; i < to.Count && free.Count > 0; i++) if (record[i] is null) { record[i] = free[0]; free.RemoveAt(0); }
        for (var i = 0; i < to.Count; i++)
        {
            if (record[i] is null)
            {
                // The number after the material is its stress-strain curve: 1, or 2 in the ends of a wall with bars given there. A new
                // fiber takes 1 beside fibers of either (WH9, WH14).
                var added = held[0].Clone();
                added.Items![1].Number = 1;
                added.Items[5].Number = 0;
                added.Field("Stresses")!.Items = null;
                record[i] = added;
            }
            var (area, at, material) = (record[i]!.Field("Area")!, record[i]!.Field("Coord2")!, record[i]!.Field("Material")!);
            if (area.Double != to[i].Area) SetDouble(area, to[i].Area);
            if (at.Double != to[i].Coord2) SetDouble(at, to[i].Coord2);
            if (MaterialNameAt(Model, material.Number) == to[i].Material) continue;
            if (record[i]!.Items![1].Number != 1) throw Refused($"another material on a fiber of hinge {name} that has its material's second curve: no save shows the curve it takes");
            material.Number = MaterialOf(to[i].Material).Number;
        }
        own.Field("Fibers")!.Items = [.. record.Select(f => f!)];
        own.Field("NFibers")!.Number = to.Count;
        Changed();
    }

    /// <summary>Delete Property on a user's fiber hinge no wall or frame uses (WH11). The hinges of walls and frames name a property by its
    /// place, so those after it move up by one: ETABS's own on W2 went from 2 to 1 (WH12).</summary>
    public void DeleteFiberHinge(string name)
    {
        var hinge = UserFiberHinge(name, "deleting");
        var list = Model.Section(LoadsSection).Items![HingePropertyList].Items!;
        var place = list.IndexOf(hinge) + 1;
        var uses = ItemsAt(ObjectsSection, ShellList).Where(HasWallHinges).SelectMany(s => s.Field("Hinge")!.Field("Hinges")!.Items!)
            .Concat(ItemsAt(ObjectsSection, FrameList).Where(f => f.Items is { Count: > FHinge }).SelectMany(f => f.Items![FHinge].Field("Hinges")?.Items ?? []))
            .Select(h => h.Items![0]).ToList();
        if (uses.Exists(u => u.Bytes is not { Length: 8 })) throw NoTemplate("the hinges of walls and frames");
        if (uses.Exists(u => BitConverter.ToInt32(u.Bytes!) == place || BitConverter.ToInt32(u.Bytes!, 4) == place)) throw Refused($"deleting hinge {name}, which a wall or frame uses");
        foreach (var u in uses)
        {
            var (user, its) = (BitConverter.ToInt32(u.Bytes!), BitConverter.ToInt32(u.Bytes!, 4));
            if (user > place || its > place) u.Bytes = [.. BitConverter.GetBytes(user > place ? user - 1 : user), .. BitConverter.GetBytes(its > place ? its - 1 : its)];
        }
        list.RemoveAt(place - 1);
        Changed();
    }

    /// <summary>True for a hinge property ETABS made for an object, also one that is the user's since.</summary>
    internal static bool MadeForObject(Value property) => property.Format == 3 && property.Items is { Count: > 19 } f && f[19].Number > 0;

    /// <summary>Convert Auto To User Prop on a hinge ETABS made for a wall, as ETABS 23.2 saves it (WH.EDB beside WH3.EDB, 2026-12-31):
    /// the property's field 18 begins with 0 instead of 2, and the wall's hinge names the property by its place instead of -1
    /// (automatic). Nothing else of the two changes. The wall's hinge holds that place beside it already, and is found by it.</summary>
    public void ConvertHingeToUser(string name)
    {
        var list = ItemsAt(LoadsSection, HingePropertyList).ToList();
        var at = list.FindIndex(h => h.Field("Name")?.Text == name);
        if (at < 0 || !GeneratedHinge(list[at]) || list[at].Items![HingeKindA].Number != 12) throw Refused($"making {name} the user's, which is not a fiber hinge the program made for a wall");
        var uses = ItemsAt(ObjectsSection, ShellList).Where(HasWallHinges).SelectMany(s => s.Field("Hinge")!.Field("Hinges")!.Items!)
            .Where(h => h.Items![0].Bytes is { Length: 8 } b && BitConverter.ToInt32(b, 4) == at + 1).ToList();
        if (uses.Count != 1 || BitConverter.ToInt32(uses[0].Items![0].Bytes!) != -1) throw Refused($"making {name} the user's: its wall's hinge is not kept as in the save that shows it");
        uses[0].Items![0].Bytes = [.. BitConverter.GetBytes(at + 1), .. uses[0].Items![0].Bytes![4..]];
        list[at].Items![18].Bytes = [0, 0, 0, 0, .. list[at].Items![18].Bytes![4..]];
        Changed();
    }

    // Frame@17's hinge record; FrameHingeAssign.23.05@2's count of hinges; FrameSection@19's material (1-based).
    internal const int FHinge = 144, HingeCount = 2, MaterialOfSection = 6;

    static void Doubles(Value list, IEnumerable<double> values)
    {
        var items = list.Items ?? throw NoTemplate($"the list {list.Name}");
        var v = values.ToList();
        if (v.Count != items.Count) throw NoTemplate($"{v.Count} values in {list.Name}, which holds {items.Count}");
        for (var k = 0; k < v.Count; k++) SetDouble(items[k], v[k]);
    }
}
