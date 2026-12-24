using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

// The first design overwrites of a model's piers and spandrels (Ahmed 2026-12-24: "fix the gaps, close them"). ETABS makes the
// records only when it works its design tables out, so a model whose walls have not been designed has none to put a value in.
//
// What ETABS 23.2's own saves show: the same model without them and with them (INUSE first-IU1 and IU0, 2026-12-24): the byte "If"
// goes from 0 to 1 and each list of pier sections has a list of overwrites after it, one for each section in the same order. A record
// whose table was applied is the same in every save, 0 everywhere but in a few places (edits3/205 and the 30 of PREFS2 and PREFSOV).
public sealed partial class EdbEdits
{
    const int DesignGroup = 12, WSecPier = 4, WSecSpandrel = 5, WSecStory = 7, WSecKinds = 9, WSecAreas = 10, PartIsWall = 3, PartIsFrame = 2;

    /// <summary>A pier's or spandrel's record in a file that has none for it: every section of the file is given its own, as ETABS does,
    /// each left to the program. A pier the Engine has just given to walls has no section yet either, and gets it first.</summary>
    Value? FirstWallOverwrite(bool pier, int story, int label)
    {
        if (Model.Section(DesignSection).Items is not { Count: > DesignGroup } design || design[DesignGroup].Items is not { } group
            || design[DesignGroup].Field("If") is not { } made) return null;
        var holder = group.Find(v => v.Name == (pier ? "Piers" : "Spandrels"));
        if (holder is null) return null;
        bool This(Value s) => s.Items![pier ? WSecPier : WSecSpandrel].Number == label && s.Items[WSecStory].Number == story;
        var fresh = holder.Items?.FirstOrDefault()?.Items?.Any(This) == true ? null : NewWallSection(pier, story, label);
        if (holder.Items?.FirstOrDefault()?.Items?.Any(This) != true && fresh is null) return null;

        foreach (var (present, piers) in new[] { (group.Find(v => v.Name == "Piers"), true), (group.Find(v => v.Name == "Spandrels"), false) })
        {
            if (present?.Items is not { Count: > 0 } lists) continue;
            if (lists.Count == 1) lists.Add(new Value { Kind = Kind.List });
            else if (made.Number == 0) throw NoTemplate("a wall design list without its overwrites");
            var (sections, records) = (lists[0].Items ?? [], lists[1].Items ??= []);
            if (made.Number == 0) records.AddRange(sections.Select(s => LeftToTheProgram(piers, s)));
        }
        if (!pier && made.Number == 0) NoSaveShows("the first spandrel design overwrites of the model");
        made.Number = 1;
        if (fresh is not null)
        {
            holder.Items ??= [new Value { Kind = Kind.ListNoFlag, Items = [] }, new Value { Kind = Kind.List, Items = [] }];
            var (sections, records) = (holder.Items[0].Items!, holder.Items[1].Items!);
            if (sections.Count != records.Count) throw NoTemplate("a wall design list with an overwrite for each section");
            // At the end, not in its pier's place: every wall holds the place of its pier's section in this list (5,515 walls of the saves).
            sections.Add(fresh);
            records.Add(LeftToTheProgram(pier, fresh));
            var areas = Model.Section(ObjectsSection).Items![ShellList].Items!;
            foreach (var (kind, number) in fresh.Items![WSecKinds].Items!.Zip(fresh.Items[WSecAreas].Items!))
                if (kind.Number == PartIsWall) SectionPlace(areas[(int)number.Number - 1], pier).Number = sections.Count;
            NoSaveShows($"the first design overwrites of {(pier ? "pier" : "spandrel")} {Model.Section(DesignSection).Items![pier ? PierList : SpandrelList].Items![label - 1].Field("Name")!.Text}, which ETABS has not worked out yet");
        }
        return holder.Items![1].Items!.Find(x => x.Field("StoryNumber")!.Number == story && x.Field(pier ? "PierNumber" : "SpandrelNumber")!.Number == label);
    }

    /// <summary>A record with nothing of the user's, as ETABS leaves it once its table is applied.</summary>
    static Value LeftToTheProgram(bool pier, Value section)
    {
        static Value I(long n, string? name = null) => new() { Kind = Kind.Int32, Name = name, Number = n };
        static Value D(double d, string? name = null) { var v = new Value { Kind = Kind.Double, Name = name, Bytes = new byte[8] }; SetDouble(v, d); return v; }
        static Value Text(string s, string name) { var v = new Value { Kind = Kind.Text, Name = name }; SetText(v, s); return v; }
        List<Value> f = [Text(Guid.NewGuid().ToString("D"), "Name"), I(1), I(section.Items![WSecStory].Number, "StoryNumber"),
            I(section.Items[pier ? WSecPier : WSecSpandrel].Number, pier ? "PierNumber" : "SpandrelNumber"), new Value { Kind = Kind.Byte }, I(0, "Colour")];
        if (!pier)
        {
            f.AddRange([D(0), D(0), D(0), D(0), I(0, "DoDesign"), D(0, "LLRF"), I(0, "Seismic"), I(0, "SDGrade")]);
            f.AddRange(new[] { "Length", "ThkLeft", "DepthLeft", "CovBotLeft", "CovTopLeft", "SlabWidthLeft", "SlabDepthLeft", "ThkRight", "DepthRight", "CovBotRight", "CovTopRight", "SlabWidthRight", "SlabDepthRight" }.Select(k => D(0, k)));
            f.AddRange([I(0, "Material"), I(0, "ConsiderVc"), I(0, "IgnorePu"), new Value { Kind = Kind.Raw, Bytes = (byte[])SpandrelTail.Clone() }]);
            return new Value { Kind = Kind.Record, Name = "SpandrelOverwrite", Class = "SpandrelOverwrite", Format = 4, Items = f };
        }
        // WallOverwrite@10 after its colour, one letter a field: d, i, an empty list (l) or the four in one place (g).
        foreach (var kind in "dddddiiddiddiiiiidiidiiii" + "llllllllllllll" + "g" + "llllllll" + "dddddddddddd" + "iddiiddididdiiiidddiidddii" + "l" + "iiiddddd")
            f.Add(kind switch
            {
                'd' => D(0, f.Count switch { 71 => "EdgeSpacing", 72 => "ClearCover", _ => null }),
                'i' => I(0),
                'l' => new Value { Kind = Kind.List },
                _ => new Value { Kind = Kind.Group, Items = [.. Enumerable.Range(0, 4).Select(_ => new Value { Kind = Kind.List })] },
            });
        // Uniform by the program, its design by the program, and what every applied record holds (edits3/205).
        foreach (var (at, value) in new (int, double)[] { (PierOverwriteLlrf, -0.0), (24, 3), (27, -1), (82, 1), (86, -1), (87, 1), (88, 5), (89, 6.5), (91, -1), (93, 200), (94, 30), (96, 0.35), (97, 0.45) })
            if (f[at].Kind == Kind.Int32) f[at].Number = (long)value; else SetDouble(f[at], value);
        return new Value { Kind = Kind.Record, Name = "WallOverwrite", Class = "WallOverwrite", Format = 10, Items = f };
    }

    /// <summary>The place of a wall's pier or spandrel section in its list, kept three and four numbers after the pier label (IU0; GP10b).</summary>
    static Value SectionPlace(Value area, bool pier) => area.Items![area.Items.IndexOf(area.Field("Pier")!) + (pier ? 3 : 4)];

    /// <summary>What a pier or spandrel section is worked out from: a wall by its corners, or a column or beam by its two ends.</summary>
    internal readonly record struct WallPart(int Number, (double X, double Y, double Z)[] Points, double Thickness, double Area, double Depth, Value? Axes);

    /// <summary>The section of a pier or spandrel at a story, from the walls and frames that have its label there; null when none has.</summary>
    Value? NewWallSection(bool pier, int story, int label)
    {
        var what = $"the first design overwrites of {(pier ? "pier" : "spandrel")} {Model.Section(DesignSection).Items![pier ? PierList : SpandrelList].Items![label - 1].Field("Name")!.Text}";
        long LabelOf(Value area) => pier ? area.Field("Pier")?.Number ?? 0 : area.Items![WallSpandrelLabel].Number;
        long FrameLabelOf(Value f) => f.Items!.Count > LabelsAt(f) && f.Items[LabelsAt(f)].Items is { Count: 6 } slots && slots[FPierSlot].Kind == Kind.Double
            ? BitConverter.ToInt64(slots[FPierSlot].Bytes) is var both && pier ? both & 0xFFFFFFFF : both >> 32 : 0;
        var walls = ItemsAt(ObjectsSection, ShellList).Select((a, i) => (Object: a, Number: i + 1)).Where(x => x.Object.Items![SStory].Number == story && LabelOf(x.Object) == label).ToList();
        var frames = ItemsAt(ObjectsSection, FrameList).Select((f, i) => (Object: f, Number: i + 1)).Where(x => x.Object.Items![FStory].Number == story && FrameLabelOf(x.Object) == label).ToList();
        if (walls.Count + frames.Count == 0) return null;
        var shells = Model.Section(PropertiesSection).Field("Shells")?.Items ?? [];
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? [];
        // A wall drawn with a slab's property has that slab's thickness (first-IU1: Slab1, 200).
        double ThicknessOf(int at) => at < 1 || at > shells.Count || !Is(shells[at - 1], "ShellProperty", 10) ? 0
            : shells[at - 1].Items![4].Number == 1 ? shells[at - 1].Field("SlabThickness")!.Double : shells[at - 1].Items![WallThickness].Double;
        var parts = new List<WallPart>();
        foreach (var (wall, number) in walls)
        {
            var thickness = ThicknessOf((int)wall.Items![SProperty].Number);
            if (WallCorners(wall) is not { } corners || !(thickness > 0) || ThicknessesOf(wall).Count > 0)
                throw Refused($"{what}: wall {wall.Items[SName].Text} is not a plain upright one with four corners and one thickness");
            parts.Add(new(number, corners, thickness, 0, 0, null));
        }
        foreach (var (frame, number) in frames)
        {
            var section = (int)frame.Items![FSection].Number is > 0 and var at && at <= sections.Count ? sections[at - 1] : null;
            var (area, depth, width) = (section?.Field("Area")?.Double ?? 0, section?.Field("T3")?.Double ?? 0, section?.Field("T2")?.Double ?? 0);
            if (!(area > 0) || !(depth > 0) || !(width > 0) || frame.Items[FCurve].Items is not { Count: > 6 } c || c[4].Items is not { Count: > 1 } x || c[5].Items is not { Count: > 1 } y || c[6].Items is not { Count: > 1 } z || frame.Items[FAxes].Items is not { Count: 9 })
                throw Refused($"{what}: frame {frame.Items[FName].Text} has no section with a size");
            parts.Add(new(number, [(x[0].Double, y[0].Double, z[0].Double), (x[^1].Double, y[^1].Double, z[^1].Double)], width, area, depth, frame.Items[FAxes]));
        }
        // ETABS writes a length among the acceptance values: 1000 in every file in mm, 1 in those in m and in inches (OW59).
        var unit = Model.Section(1).Items![1].Items![1].Number switch { 4 => 1000, 5 => 100, _ => 1 };
        var material = walls.Count > 0 ? shells[(int)walls[0].Object.Items![SProperty].Number - 1].Items![3].Number : sections[(int)frames[0].Object.Items![FSection].Number - 1].Items![FrameSectionMaterial].Number;
        return pier ? PierSectionOf(story, label, parts, material, unit) : SpandrelSectionOf(story, label, parts, material, unit);
    }

    /// <summary>The corners of an upright wall with a level bottom and top; null for any other area.</summary>
    public static (double X, double Y, double Z)[]? WallCorners(Value area)
    {
        var c = (area.Items![SCurves].Items ?? []).Select(k => (X: k.Items![4].Items![0].Double, Y: k.Items[5].Items![0].Double, Z: k.Items[6].Items![0].Double)).ToArray();
        if (c.Length != 4) return null;
        var (low, high) = (c.Min(p => p.Z), c.Max(p => p.Z));
        var small = 1e-6 * Math.Max(1, high - low);
        var (bottom, top) = (c.Where(p => Math.Abs(p.Z - low) < small).ToArray(), c.Where(p => Math.Abs(p.Z - high) < small).ToArray());
        return bottom.Length == 2 && top.Length == 2 && bottom.All(b => top.Any(t => Math.Abs(t.X - b.X) + Math.Abs(t.Y - b.Y) < small)) ? [.. bottom, .. top] : null;
    }

    /// <summary>A pier's section as ETABS 23.2 writes it, worked out from its walls: the centre of their areas in plan, how far they reach in
    /// x and y, the turn of the longest one, the length along it of the box around them, the walls' material and the thickness that gives
    /// the walls' own area. A column with them adds its area at its place and no length (edits3/205); columns alone are turned as the
    /// first one is, and a single one is its own depth long (edits3/127).</summary>
    public static Value PierSectionOf(int story, int pier, IReadOnlyList<(int Number, (double X, double Y, double Z)[] Corners, double Thickness)> walls, long material, double unit) =>
        PierSectionOf(story, pier, walls.Select(w => new WallPart(w.Number, w.Corners, w.Thickness, 0, 0, null)).ToList(), material, unit);

    static Value PierSectionOf(int story, int pier, IReadOnlyList<WallPart> parts, long material, double unit)
    {
        var plan = parts.Select(w => (A: w.Points[0], B: w.Points[1], Long: w.Axes is null ? Math.Sqrt(Math.Pow(w.Points[1].X - w.Points[0].X, 2) + Math.Pow(w.Points[1].Y - w.Points[0].Y, 2)) : 0, w))
            .Select(p => (p.A, p.B, p.Long, Area: p.w.Axes is null ? p.Long * p.w.Thickness : p.w.Area)).ToList();
        var area = plan.Sum(p => p.Area);
        var (cx, cy) = (plan.Sum(p => p.Area * (p.A.X + p.B.X) / 2) / area, plan.Sum(p => p.Area * (p.A.Y + p.B.Y) / 2) / area);
        var ends = plan.SelectMany(p => new[] { p.A, p.B }).ToList();
        var main = plan.MaxBy(p => p.Long);
        var (dx, dy) = main.Long > 0 ? ((main.B.X - main.A.X) / main.Long, (main.B.Y - main.A.Y) / main.Long) : (parts[0].Axes!.Items![1].Double, parts[0].Axes!.Items![4].Double);
        if (dx < -1e-9 || Math.Abs(dx) <= 1e-9 && dy < 0) (dx, dy) = (-dx, -dy);
        // The box around the walls along that turn, not the walls themselves.
        var length = (ends.Max(p => p.X) - ends.Min(p => p.X)) * Math.Abs(dx) + (ends.Max(p => p.Y) - ends.Min(p => p.Y)) * Math.Abs(dy) + (main.Long > 0 ? 0 : parts[0].Depth);
        var (cos, sin) = (Math.Abs(dx) < 1e-9 ? 0 : dx, Math.Abs(dy) < 1e-9 ? 0 : dy);
        return SectionRecord(true, story, pier, parts, L(D(parts.Min(LowOf)), D(parts.Max(HighOf))), Two(cx), Two(cy),
            [Two(ends.Max(p => p.X)), Two(ends.Min(p => p.X)), Two(ends.Max(p => p.Y)), Two(ends.Min(p => p.Y))], parts.Max(HighOf) - parts.Min(LowOf),
            Math.Atan2(sin, cos) * 180 / Math.PI, [0, cos, -sin, 0, sin, cos, 1, 0, 0], length, area / length, material, material, unit);
    }

    /// <summary>A spandrel's section as ETABS 23.2 writes it (beams: FS18 and design-full; a wall: GP10b): the height of its middle, its two ends
    /// in plan, its length, its depth (a wall's height) and its thickness. Several in one spandrel, which no save shows, are taken from the
    /// first end to the last along the longest one, with the deepest one's depth and the thickness by length.</summary>
    static Value SpandrelSectionOf(int story, int spandrel, IReadOnlyList<WallPart> parts, long material, double unit)
    {
        var plan = parts.Select(w => (A: w.Points[0], B: w.Points[1], Long: Math.Sqrt(Math.Pow(w.Points[1].X - w.Points[0].X, 2) + Math.Pow(w.Points[1].Y - w.Points[0].Y, 2)), Part: w)).ToList();
        var main = plan.MaxBy(p => p.Long);
        if (!(main.Long > 0)) throw Refused("design overwrites of a spandrel with no length in plan");
        var (dx, dy) = ((main.B.X - main.A.X) / main.Long, (main.B.Y - main.A.Y) / main.Long);
        var ends = plan.SelectMany(p => new[] { p.A, p.B }).OrderBy(p => p.X * dx + p.Y * dy).ToList();
        var (from, to) = (ends[0], ends[^1]);
        var length = Math.Sqrt(Math.Pow(to.X - from.X, 2) + Math.Pow(to.Y - from.Y, 2));
        var (cos, sin) = (Math.Abs(dx) < 1e-9 ? 0 : dx, Math.Abs(dy) < 1e-9 ? 0 : dy);
        var middle = (LowOf(main.Part) + HighOf(main.Part)) / 2;
        return SectionRecord(false, story, spandrel, parts, Two(middle), L(D(from.X), D(to.X)), L(D(from.Y), D(to.Y)), [Two(0), Two(0), Two(0), Two(0)], length,
            Math.Atan2(sin, cos) * 180 / Math.PI, [cos, 0, sin, sin, 0, -cos, 0, 1, 0], parts.Max(p => p.Axes is null ? HighOf(p) - LowOf(p) : p.Depth),
            plan.Sum(p => p.Long * p.Part.Thickness) / plan.Sum(p => p.Long), material, 0, unit);
    }

    static double LowOf(WallPart p) => p.Points.Min(c => c.Z);
    static double HighOf(WallPart p) => p.Points.Max(c => c.Z);
    static Value L(params Value[] items) => new() { Kind = Kind.List, Items = [.. items] };
    static Value Two(double a) => L(Dbl(a), Dbl(a));

    /// <summary>A WallSection@3 with what ETABS has not designed yet left as in first-IU1.</summary>
    static Value SectionRecord(bool pier, int story, int label, IReadOnlyList<WallPart> parts, Value heights, Value x, Value y, Value[] reach, double along,
        double angle, double[] turn, double length, double thickness, long material, long second, double unit)
    {
        static Value I(long n) => I32(n);
        static Value B(long n) => new() { Kind = Kind.Byte, Number = n };
        var guid = new Value { Kind = Kind.Text, Name = "Guid" };
        SetText(guid, Guid.NewGuid().ToString("D"));
        Value Units() => L(D(unit), D(unit), D(unit));
        var acceptance = new Value
        {
            Kind = Kind.Record, Name = "Acceptance", Class = "S_WallPierAcceptance", Format = 1,
            Items = [I(0), B(1), L(Units(), Units()), new Value { Kind = Kind.Present }, D(0.5), D(2), D(unit), D(unit),
                new Value { Kind = Kind.Group, Items = [] }, new Value { Kind = Kind.Group, Items = [I(0)] }],
        };
        return new Value
        {
            Kind = Kind.Record, Name = "WallSection", Class = "WallSection", Format = 3,
            Items = [guid, B(1), B(0), L([.. Enumerable.Range(0, 10).Select(_ => B(0))]), I(pier ? label : 0), I(pier ? 0 : label), I(1), I(story), I(parts.Count),
                L([.. parts.Select(p => I(p.Axes is null ? PartIsWall : PartIsFrame))]), L([.. parts.Select(p => I(p.Number))]), heights, x, y,
                .. reach, L(I(0), I(0)), L(D(0), D(along)), D(angle), new Value { Kind = Kind.Table, Rows = 3, Columns = 3, Items = [.. turn.Select(D)] },
                Two(length), Two(thickness), I(material), I(second), D(1), I(0), I(0), acceptance],
        };
    }

    static Value D(double d) => Dbl(d);

    /// <summary>The sections of a pier or spandrel label deleted go with it, the later labels' take the place before, and each wall is told
    /// the new place of its section (IU4, 2026-12-24). With none left the list is not there at all, as in a file that never had one.</summary>
    void TakeSections(bool pier, long place)
    {
        if (Model.Section(DesignSection).Items is not { Count: > DesignGroup } design
            || design[DesignGroup].Items?.Find(v => v.Name == (pier ? "Piers" : "Spandrels")) is not { Items: { Count: > 0 } lists } holder || lists[0].Items is not { } sections) return;
        var at = pier ? WSecPier : WSecSpandrel;
        foreach (var area in ItemsAt(ObjectsSection, ShellList).Where(a => a.Field("Pier") is not null))
            if (SectionPlace(area, pier) is { Number: > 0 } n)
                n.Number = n.Number > sections.Count || sections[(int)n.Number - 1].Items![at].Number == place ? 0 : sections.Take((int)n.Number).Count(s => s.Items![at].Number != place);
        sections.RemoveAll(s => s.Items![at].Number == place);
        foreach (var s in sections) if (s.Items![at].Number > place) s.Items[at].Number--;
        if (sections.Count == 0) holder.Items = null;
    }
}
