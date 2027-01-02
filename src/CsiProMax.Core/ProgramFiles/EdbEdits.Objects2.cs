using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// New definitions with the Engine's own values (Ahmed 2026-12-05: every Engine change saved straight into the .EDB of
/// his real model). The writer copies a definition the file has, then gives it what the Engine set: a concrete's grade,
/// weight, E, U and A; a frame section's or slab/wall property's stiffness modifiers; a concrete beam's bar materials and
/// covers. Fields learnt from ETABS 23.2's own saves on his run copy (R03, R15 of the big test, 2026-12-05).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The mass a unit weight has in the file's units, from the first material that has both, or null.</summary>
    static double? MassPerWeight(List<Value> materials) =>
        materials.Find(x => x.Field("WeightPerVolume") is { Double: > 0 } && x.Field("MassPerVolume") is { Double: > 0 }) is { } like ? like.Field("MassPerVolume")!.Double / like.Field("WeightPerVolume")!.Double : null;

    /// <summary>Gives a material the Engine's grade, weight per volume (mass kept at the file's own ratio of mass to
    /// weight), and isotropic E, U and A, in all three directions, with G = E / 2(1 + U), as R15 holds them.</summary>
    public void SetMaterialValues(string name, string? grade, double? weight, double? e, double? u, double? a)
    {
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var m = materials.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no material {name}.");
        if (!Is(m, "MaterialProperty", 3) || m.Field("SymType")!.Number != 0) throw Refused($"material {name}, which is not isotropic");
        if (grade is not null) SetText(m.Field("Grade")!, grade);
        if (weight is { } w)
        {
            var (mass, was) = (m.Field("MassPerVolume")!, m.Field("WeightPerVolume")!);
            // A material copied from a weightless one takes the file's mass to weight from another that has both.
            var ratio = was.Double > 0 ? mass.Double / was.Double : MassPerWeight(materials) ?? throw Refused($"a weight on material {name}, in a file whose materials all weigh 0");
            SetDouble(mass, ratio * w);
            SetDouble(was, w);
        }
        var temperatures = m.Field("Temperatures")?.Items;
        if (temperatures is not { Count: 1 } || temperatures[0] is not { Class: "MaterialTemperature", Format: 4 } t) throw Refused($"material {name}, which has values at more than one temperature");
        var (eList, gList, uList, aList) = (t.Field("E")!.Items!, t.Field("G")!.Items!, t.Field("U")!.Items!, t.Field("A")!.Items!);
        double ev = e ?? eList[0].Double, uv = u ?? uList[0].Double;
        for (var k = 0; k < 3; k++)
        {
            if (e is not null) SetDouble(eList[k], ev);
            if (u is not null) SetDouble(uList[k], uv);
            if (e is not null || u is not null) SetDouble(gList[k], ev / (2 * (1 + uv)));
            if (a is { } av) SetDouble(aList[k], av);
        }
        Changed();
    }

    /// <summary>Sets a frame section's eight stiffness modifiers (area, As2, As3, J, I22, I33, mass, weight).</summary>
    public void SetFrameSectionModifiers(string name, IReadOnlyList<double> modifiers)
    {
        var s = FrameSectionRecord(name);
        var list = s.Field("Modifiers")?.Items;
        if (list is not { Count: 8 } || modifiers.Count != 8) throw NoTemplate($"the modifiers of frame section {name}");
        for (var k = 0; k < 8; k++) SetDouble(list[k], modifiers[k]);
        Changed();
    }

    /// <summary>Sets a concrete beam section's bar materials and top and bottom covers (ConcreteProperties fields 1, 2: the
    /// longitudinal and tie materials by place in the material list from 1; 4, 5: covers), as B1800x600 of the run copy holds them.</summary>
    public void SetBeamRebar(string name, string longBars, string ties, double coverTop, double coverBottom)
    {
        var s = FrameSectionRecord(name);
        var c = s.Field("Concrete") is { Class: "ConcreteProperties", Format: 6 } own ? own.Items! : throw NoTemplate($"the rebar of frame section {name}");
        var materials = Model.Section(PropertiesSection).Field("Materials")!.Items!;
        int Index(string material) => materials.FindIndex(x => x.Field("Name")?.Text == material) is var i and >= 0 ? i + 1 : throw new InvalidDataException($"The model has no material {material}.");
        // A beam's rebar on a section copied from a column rectangle (00-base has no computed beam rectangle): ETABS 23.2's
        // own SetRebarBeam on the column-type BM300x500 (153 of series 3) changed field 3 from 1 (column) to 2 (beam) and the
        // covers, and kept every other value, the column's bars too.
        c[3].Number = 2;
        c[1].Number = Index(longBars);
        c[2].Number = Index(ties);
        SetDouble(c[4], coverTop);
        SetDouble(c[5], coverBottom);
        Changed();
    }

    /// <summary>Sets a slab or wall property's ten stiffness modifiers (f11 f22 f12 m11 m22 m12 v13 v23 mass weight).</summary>
    public void SetShellPropertyModifiers(string name, IReadOnlyList<double> modifiers)
    {
        var shells = Model.Section(PropertiesSection).Field("Shells")?.Items ?? throw NoTemplate("the slab and wall property list");
        var s = shells.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no slab or wall property {name}.");
        var list = s.Field("Modifiers")?.Items;
        if (list is not { Count: 10 } || modifiers.Count != 10) throw NoTemplate($"the modifiers of {name}");
        for (var k = 0; k < 10; k++) SetDouble(list[k], modifiers[k]);
        Changed();
    }

    Value FrameSectionRecord(string name)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        var s = sections.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no frame section {name}.");
        return Is(s, "FrameSection", 19) || IsSafe20 && Is(s, "FrameSection", 14) ? s : throw Refused($"frame section {name}, which is not of the proven format");
    }

    /// <summary>Millimetres per file length unit (1 or 1000): a frame's auto mesh record holds 76.2 mm in its field 8
    /// in every model seen (as AddColumn reads it).</summary>
    double MillimetresPerUnit()
    {
        foreach (var frame in List(ObjectsSection, FrameList, "frames"))
            if (frame.Items!.ElementAtOrDefault(FAutoMesh)?.Items is { Count: > 8 } mesh && mesh[8].Kind == Kind.Double && mesh[8].Double > 0)
                return Math.Pow(10, Math.Round(Math.Log10(76.2 / mesh[8].Double)));
        return 1;
    }

    /// <summary>A frame's local axes from its I to J vector, by rows X, Y, Z and columns axis 1, 2, 3: axis 1 along it, axis
    /// 3 = 1 x Z (1 x X within 0.001 of vertical) and 2 = 3 x 1, each scaled by the reciprocal of its length (as SdbEdits
    /// does for SAP2000), then axes 2 and 3 turned about 1 by the frame's angle. Frame 0 of Ahmed's run copy at 89.9922
    /// degrees comes out as ETABS 23.2 saved it in R16 to the last digit or so.</summary>
    static void StretchedAxes(Value axes, double dx, double dy, double dz, double degrees)
    {
        if (axes.Items is not { Count: 9 } m) throw NoTemplate("a frame's local axes");
        var r1 = 1 / Math.Sqrt(dx * dx + dy * dy + dz * dz);
        double[] a1 = [dx * r1, dy * r1, dz * r1];
        var vertical = Math.Sqrt(a1[0] * a1[0] + a1[1] * a1[1]) < 1e-3;
        double[] a3 = vertical ? [0, a1[2], -a1[1]] : [a1[1], -a1[0], 0];
        var r3 = 1 / Math.Sqrt(a3[0] * a3[0] + a3[1] * a3[1] + a3[2] * a3[2]);
        a3 = [a3[0] * r3, a3[1] * r3, a3[2] * r3];
        double[] a2 = [a3[1] * a1[2] - a3[2] * a1[1], a3[2] * a1[0] - a3[0] * a1[2], a3[0] * a1[1] - a3[1] * a1[0]];
        var r2 = 1 / Math.Sqrt(a2[0] * a2[0] + a2[1] * a2[1] + a2[2] * a2[2]);
        a2 = [a2[0] * r2, a2[1] * r2, a2[2] * r2];
        var t = Math.PI * degrees / 180;
        double c = Math.Cos(t), s = Math.Sin(t);
        for (var row = 0; row < 3; row++)
        {
            SetDouble(m[row * 3], a1[row]);
            SetDouble(m[row * 3 + 1], c * a2[row] + s * a3[row]);
            SetDouble(m[row * 3 + 2], c * a3[row] - s * a2[row]);
        }
    }

    /// <summary>A floor's insertion point: at its top (1) or middle (0), the shell's InsertionTop field.</summary>
    public void SetAreaInsertionTop(string area, bool top)
    {
        var shell = FindArea(area);
        shell.Field("InsertionTop")!.Number = top ? 1 : 0;
    }

    /// <summary>Turns a flat floor's local axes 1 and 2 in plan to <paramref name="degrees"/> (axis 3 up): the angle
    /// field and the axes held beside it, laid out as the floor already has them for its own angle (a floor copied for a
    /// new one keeps its template's angle until this sets the Engine's; replace floors on Ahmed's run copy, 2026-12-05).</summary>
    public void SetFloorAngle(string area, double degrees)
    {
        var shell = FindArea(area);
        var f = shell.Items!;
        var angle = shell.Field("Angle") ?? throw NoTemplate("a floor's angle");
        if (f[SAxes].Items is not { Count: 9 } ax) throw NoTemplate("a floor's local axes");
        static double[] Rows(double d) { var t = Math.PI * d / 180; var (c, s) = (Math.Cos(t), Math.Sin(t)); return [c, s, 0, -s, c, 0, 0, 0, 1]; }
        static double[] Cols(double d) { var t = Math.PI * d / 180; var (c, s) = (Math.Cos(t), Math.Sin(t)); return [c, -s, 0, s, c, 0, 0, 0, 1]; }
        bool Near(double[] m) => m.Select((v, k) => Math.Abs(v - ax[k].Double) < 1e-9).All(b => b);
        var was = angle.Double;
        // The angle it has already: nothing to turn (a new floor's corners clockwise keep axes 1 and 3 turned over at
        // angle 0, tonight's E5 CPM-FCW).
        if (degrees == was) return;
        double[] next = Near(Rows(was)) ? Rows(degrees) : Near(Cols(was)) ? Cols(degrees)
            : throw Refused($"turning area {area}, whose local axes are not a plain turn in plan");
        if (degrees == 0) next = [1, 0, 0, 0, 1, 0, 0, 0, 1];
        for (var k = 0; k < 9; k++) SetDouble(ax[k], next[k]);
        SetDouble(angle, degrees);
        Changed();
    }

    /// <summary>A wall's or sloped area's local axes turned about axis 3 (Assign > Shell > Local Axes), its angle with them. The
    /// record holds the three axes as columns: Model-A's walls have axis 1 along the wall, axis 2 up and axis 3 across, at angle 0,
    /// and its slab at -11.74 has the same columns turned. No save shows a wall turned, so it is said as not proven.</summary>
    public void SetAreaAngle(string area, double degrees)
    {
        var shell = FindArea(area);
        var angle = shell.Field("Angle") ?? throw NoTemplate("an area's angle");
        if (shell.Items![SAxes].Items is not { Count: 9 } ax) throw NoTemplate("an area's local axes");
        if (degrees == angle.Double) return;
        var turn = Math.PI * (degrees - angle.Double) / 180;
        var (c, s) = (Math.Cos(turn), Math.Sin(turn));
        for (var k = 0; k < 9; k += 3)
        {
            var (one, two) = (ax[k].Double, ax[k + 1].Double);
            SetDouble(ax[k], c * one + s * two);
            SetDouble(ax[k + 1], c * two - s * one);
        }
        SetDouble(angle, degrees);
        NotProven($"local axes of area {area} turned");
        Changed();
    }

    /// <summary>A new floor's axes: along X and Y, or 1 and 3 turned over for corners clockwise in plan.</summary>
    void FloorAxes(List<Value> f, bool clockwise)
    {
        if (f[SAxes].Items is not { Count: 9 } ax) return;
        double[] m = clockwise ? [-1, 0, 0, 0, 1, 0, 0, 0, -1] : [1, 0, 0, 0, 1, 0, 0, 0, 1];
        for (var k = 0; k < 9; k++) SetDouble(ax[k], m[k]);
    }

    /// <summary>What ETABS 23.2 gives a floor added by coordinates, whatever the floor copied for it held (R24 on Ahmed's
    /// run copy, 2026-12-05: a 5 m square on four new corners at LVL 02-TOC, D600): its bay left selected, the new-area
    /// flag 7, no angle (local axes along X and Y, or turned over for corners clockwise), insertion point not at the top,
    /// 0 in fields 40, 66 and 67, no field 57, hinge reinforcement and legs at 1 and 5, no diaphragm, load set, modifiers
    /// or loads of its own, and the slab design record's defaults (25.4 mm covers), as a new wall has them (R14).</summary>
    void NewFloorDefaults(Value shell, Value bay, bool clockwise)
    {
        var f = shell.Items!;
        bay.Field("Selected")!.Number = 1;
        f[SNewAreaFlag].Number = 7;
        SetDouble(shell.Field("Angle")!, 0);
        FloorAxes(f, clockwise);
        if (shell.Field("InsertionTop") is { } top) top.Number = 0;
        foreach (var k in new[] { 40, 66, 67 })
            if (f[k].Kind is Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64) f[k].Number = 0;
        if (f[57].Items is { Count: 4 }) f[57].Items = null;
        foreach (var (field, index) in new[] { ("WallReinforcement", 3), ("Legs", 2) })
            if (shell.Field(field)?.Items is { } w && w.Count > index + 1) { w[index].Number = 1; w[index + 1].Number = 5; }
        if (shell.Field("Diaphragm") is { } d) d.Number = 0;
        if (shell.Field("LoadSet") is { } ls) ls.Number = 0;
        if (shell.Field("Modifiers") is { Class: not null } modifiers) f[f.IndexOf(modifiers)] = new Value { Kind = modifiers.Kind, Name = modifiers.Name };
        foreach (var k in ShellLoadLists) f[ShellField(shell, k)].Items = null;
        if (shell.Field("SlabDesign")?.Items?.ElementAtOrDefault(3)?.Items is { Count: > 8 } design)
        {
            design[2].Number = 0; design[3].Number = 1;
            for (var k = 5; k <= 8; k++) SetDouble(design[k], 25.4 / MillimetresPerUnit());
        }
    }

    /// <summary>ETABS empties every story's diaphragm data when an area comes (R14 wall, R24 floor on Ahmed's run copy):
    /// each per-diaphragm list (fields 8 to 20) holds 0, and each story diaphragm record 0, 1 and no joint list, to be
    /// worked again on the next analysis.</summary>
    void ClearStoryDiaphragms()
    {
        foreach (var story in Stories().Where(st => Is(st, "Story", 3)))
        {
            var f = story.Items!;
            for (var k = StoryDiaphragmFirst; k <= StoryDiaphragmLast; k++)
                foreach (var v in f[k].Items ?? [])
                    if (v.Kind is Kind.Double or Kind.Single) v.Bytes = new byte[v.Bytes.Length];
                    else if (v.Kind is Kind.Byte or Kind.Int16 or Kind.Int32 or Kind.Int64) v.Number = 0;
            foreach (var d in f[StoryDiaphragms].Items ?? [])
                if (Is(d, "StoryDiaphragm", 1)) { d.Items![0].Number = 0; d.Items[1].Number = 1; d.Items[2].Items = null; }
        }
    }

    /// <summary>A floor's mesh option (field 40) as the Engine's assignment has it: DEFAULT 0, NOAUTOMESH -2, and no
    /// OBJMESHTYPE word 5, as the reader takes them (EdbObjects). Other options are refused until a save shows them.</summary>
    public void SetFloorMeshType(string area, string? type)
    {
        var shell = FindArea(area);
        // SAFE 20.1's reader gives its slabs AUTOMESH, and SAFE 20.1 itself gave a new slab 0 there (its own save 03,
        // Ehab 2026-12-06), as the default mesh.
        // The WallMesh of -2 is what says it there too: a floor copied from one without it read back DEFAULT (SAFE 20.0, 2027-01-02).
        if (shell.Format == Safe20Shell && type == "AUTOMESH") { type = "DEFAULT"; shell.Field("WallMesh")!.Number = -2; }
        // SAFE 22.7's floors all read AUTOMESH, by their WallMesh of -2 whatever field 40 holds (its project files).
        if (IsSafe227 && type == "AUTOMESH") { shell.Field("WallMesh")!.Number = -2; Changed(); return; }
        shell.Items![SFloorMesh].Number = type switch
        {
            null => 5,
            "DEFAULT" => 0,
            "NOAUTOMESH" => -2,
            _ => throw Refused($"floor mesh option {type} on a new floor"),
        };
        Changed();
    }

    /// <summary>A new wall's mesh option as the Engine's assignment has it, in the record's WallMesh field as the reader
    /// takes it (EdbObjects): AUTOMESH -2, AUTOMESH with MESHVERT and MESHHORIZ -1 with the counts (SetWallMesh), and
    /// DEFAULT or none as the wall copied has it when that is neither (pieces of a divided AUTOMESH wall, every-button
    /// test 2026-12-06).</summary>
    public void SetWallMeshType(string area, (string? Type, double? Vertical, double? Horizontal) mesh)
    {
        var shell = FindArea(area); // Shell@30, or SAFE 20.1's Shell@28 (safe20-edits3/03)
        var field = shell.Field("WallMesh") ?? throw NoTemplate("a wall's mesh option");
        switch (mesh)
        {
            case ("AUTOMESH", { } v, { } h): SetWallMesh(area, (int)v, (int)h); return;
            case ("AUTOMESH", null, null): field.Number = -2; break;
            // An upright area with no section has no wall mesh in SAFE: its record keeps what the floor it is copied from holds (not proven).
            case (null or "DEFAULT", null, null) when IsSafeFile && shell.Items![SBayList].Number == NullAreaBayKind: return;
            case (null or "DEFAULT", null, null): if (field.Number is -1 or -2) throw Refused($"wall {area}'s mesh DEFAULT on a copy of an auto meshed wall"); return;
            default: throw Refused($"wall mesh option {mesh.Type} on a new wall");
        }
        Changed();
    }

    /// <summary>The story diaphragm data ETABS empties when an area comes (R14, R24), for a check that adds and takes
    /// away an area.</summary>
    public void ClearStoryDiaphragmData() => ClearStoryDiaphragms();
}
