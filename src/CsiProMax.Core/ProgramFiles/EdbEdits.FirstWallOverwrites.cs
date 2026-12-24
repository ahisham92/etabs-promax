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
    const int DesignGroup = 12, WSecPier = 4, WSecSpandrel = 5, WSecStory = 7, WSecAreas = 10;

    /// <summary>A pier's or spandrel's record in a file that has none for it: every section of the file is given its own, as ETABS does,
    /// each left to the program. A pier the Engine has just given to walls has no section yet either, and gets it first.</summary>
    Value? FirstWallOverwrite(bool pier, int story, int label)
    {
        if (Model.Section(DesignSection).Items is not { Count: > DesignGroup } design || design[DesignGroup].Items is not { } group
            || design[DesignGroup].Field("If") is not { } made) return null;
        var holder = group.Find(v => v.Name == (pier ? "Piers" : "Spandrels"));
        if (holder is null) return null;
        bool This(Value s) => s.Items![pier ? WSecPier : WSecSpandrel].Number == label && s.Items[WSecStory].Number == story;
        var fresh = holder.Items?.FirstOrDefault()?.Items?.Any(This) == true ? null : pier ? NewPierSection(story, label) : null;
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
            records.Add(LeftToTheProgram(true, fresh));
            var areas = Model.Section(ObjectsSection).Items![ShellList].Items!;
            foreach (var wall in fresh.Items![WSecAreas].Items!.Select(n => areas[(int)n.Number - 1])) wall.Items![wall.Items.IndexOf(wall.Field("Pier")!) + 3].Number = sections.Count;
            NoSaveShows($"the first design overwrites of pier {Model.Section(DesignSection).Items![PierList].Items![label - 1].Field("Name")!.Text}, which ETABS has not worked out yet");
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

    /// <summary>The section of a pier at a story, from the walls that have its label there; null when none has.</summary>
    Value? NewPierSection(int story, int pier)
    {
        var areas = Model.Section(ObjectsSection).Items![ShellList].Items ?? [];
        var walls = areas.Select((a, i) => (Area: a, Number: i + 1)).Where(x => x.Area.Field("Pier")?.Number == pier && x.Area.Items![SStory].Number == story).ToList();
        if (walls.Count == 0) return null;
        var label = Model.Section(DesignSection).Items![PierList].Items![pier - 1].Field("Name")!.Text;
        if ((Model.Section(ObjectsSection).Items![FrameList].Items ?? []).Any(f => f.Items![FStory].Number == story && f.Items.Count > LabelsAt(f) && f.Items[LabelsAt(f)].Items is { Count: 6 } slots
                && slots[FPierSlot].Kind == Kind.Double && (BitConverter.ToInt64(slots[FPierSlot].Bytes) & 0xFFFFFFFF) == pier))
            throw Refused($"the first design overwrites of pier {label}, which has a column with its walls and which ETABS has not worked out yet");
        var shells = Model.Section(PropertiesSection).Field("Shells")?.Items ?? [];
        // A wall drawn with a slab's property has that slab's thickness (first-IU1: Slab1, 200).
        double ThicknessOf(int at) => at < 1 || at > shells.Count || !Is(shells[at - 1], "ShellProperty", 10) ? 0
            : shells[at - 1].Items![4].Number == 1 ? shells[at - 1].Field("SlabThickness")!.Double : shells[at - 1].Items![WallThickness].Double;
        var parts = walls.Select(w => (w.Number, Corners: WallCorners(w.Area), Thickness: ThicknessOf((int)w.Area.Items![SProperty].Number))).ToList();
        if (parts.Any(p => p.Corners is null || !(p.Thickness > 0)) || walls.Any(w => ThicknessesOf(w.Area).Count > 0))
            throw Refused($"the first design overwrites of pier {label}, whose walls are not all plain ones with four corners and one thickness, and which ETABS has not worked out yet");
        // ETABS writes a length among the acceptance values: 1000 in every file in mm, 1 in those in m and in inches (OW59).
        var unit = Model.Section(1).Items![1].Items![1].Number switch { 4 => 1000, 5 => 100, _ => 1 };
        return PierSectionOf(story, pier, parts.Select(p => (p.Number, p.Corners!, p.Thickness)).ToList(), shells[(int)walls[0].Area.Items![SProperty].Number - 1].Items![3].Number, unit);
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
    /// x and y, the turn of the longest one, the length along it of the box around them, the walls' material and the thickness that gives the walls' own area.</summary>
    public static Value PierSectionOf(int story, int pier, IReadOnlyList<(int Number, (double X, double Y, double Z)[] Corners, double Thickness)> walls, long material, double unit)
    {
        static Value I(long n) => new() { Kind = Kind.Int32, Number = n };
        static Value B(long n) => new() { Kind = Kind.Byte, Number = n };
        static Value D(double d) { var v = new Value { Kind = Kind.Double, Bytes = new byte[8] }; SetDouble(v, d); return v; }
        static Value L(params Value[] items) => new() { Kind = Kind.List, Items = [.. items] };
        static Value Two(double a) => L(D(a), D(a));
        var plan = walls.Select(w => (A: w.Corners[0], B: w.Corners[1], w.Thickness)).Select(w => (w.A, w.B, Long: Math.Sqrt(Math.Pow(w.B.X - w.A.X, 2) + Math.Pow(w.B.Y - w.A.Y, 2)), w.Thickness)).ToList();
        var area = plan.Sum(p => p.Long * p.Thickness);
        var (cx, cy) = (plan.Sum(p => p.Long * p.Thickness * (p.A.X + p.B.X) / 2) / area, plan.Sum(p => p.Long * p.Thickness * (p.A.Y + p.B.Y) / 2) / area);
        var ends = plan.SelectMany(p => new[] { p.A, p.B }).ToList();
        var main = plan.MaxBy(p => p.Long);
        var (dx, dy) = ((main.B.X - main.A.X) / main.Long, (main.B.Y - main.A.Y) / main.Long);
        if (dx < -1e-9 || Math.Abs(dx) <= 1e-9 && dy < 0) (dx, dy) = (-dx, -dy);
        var (cos, sin) = (Math.Abs(dx) < 1e-9 ? 0 : dx, Math.Abs(dy) < 1e-9 ? 0 : dy);
        // The box around the walls along that turn, not the walls themselves.
        var length = (ends.Max(p => p.X) - ends.Min(p => p.X)) * Math.Abs(dx) + (ends.Max(p => p.Y) - ends.Min(p => p.Y)) * Math.Abs(dy);
        var (low, high) = (walls.Min(w => w.Corners.Min(c => c.Z)), walls.Max(w => w.Corners.Max(c => c.Z)));
        var guid = new Value { Kind = Kind.Text, Name = "Guid" };
        SetText(guid, Guid.NewGuid().ToString("D"));
        Value Units() => L(D(unit), D(unit), D(unit));
        var acceptance = new Value
        {
            Kind = Kind.Record, Name = "Acceptance", Class = "S_WallPierAcceptance", Format = 1,
            Items = [I(0), B(1), L(Units(), Units()), new Value { Kind = Kind.Present }, D(0.5), D(2), D(unit), D(unit),
                new Value { Kind = Kind.Group, Items = [] }, new Value { Kind = Kind.Group, Items = [I(0)] }],
        };
        var axes = new Value { Kind = Kind.Table, Rows = 3, Columns = 3, Items = [D(0), D(cos), D(-sin), D(0), D(sin), D(cos), D(1), D(0), D(0)] };
        return new Value
        {
            Kind = Kind.Record, Name = "WallSection", Class = "WallSection", Format = 3,
            Items = [guid, B(1), B(0), L([.. Enumerable.Range(0, 10).Select(_ => B(0))]), I(pier), I(0), I(1), I(story), I(walls.Count),
                L([.. walls.Select(_ => I(3))]), L([.. walls.Select(w => I(w.Number))]), L(D(low), D(high)), Two(cx), Two(cy),
                Two(ends.Max(p => p.X)), Two(ends.Min(p => p.X)), Two(ends.Max(p => p.Y)), Two(ends.Min(p => p.Y)), L(I(0), I(0)), L(D(0), D(high - low)),
                D(Math.Atan2(sin, cos) * 180 / Math.PI), axes, Two(length), Two(area / length), I(material), I(material), D(1), I(0), I(0), acceptance],
        };
    }
}
