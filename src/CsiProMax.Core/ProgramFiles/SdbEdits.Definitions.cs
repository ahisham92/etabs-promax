using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Definitions the Engine's buttons change in a SAP2000 26.3 .SDB besides objects and loads: the mass source changed in
/// place and grid lines (Ahmed 2026-12-05: every Engine button saves into the .SDB, with no refusal and no .s2k).
/// </summary>
public sealed partial class SdbEdits
{
    /// <summary>Changes a mass source in place, as SourceMass.SetMassSource does with a name the model has: the same fields
    /// x032 showed for a new one (Elements, Masses, Loads, NumLoads, the pattern places and factors). With
    /// <paramref name="makeDefault"/> it becomes the default and takes the old default's place in every load case.</summary>
    public void SetMassSource(string name, bool elements, bool masses, IReadOnlyList<(string Pattern, double Factor)> loads, bool makeDefault, bool? useLoads = null)
    {
        Unlocked();
        var sources = List("MassSources");
        var at = sources.FindIndex(m => m.Field("Name")?.Text == name);
        if (at < 0) throw new InvalidDataException($"The model has no mass source {name}.");
        var m = sources[at];
        var patterns = List("LoadPatterns");
        m.Field("Elements")!.Number = elements ? 1 : 0;
        m.Field("Masses")!.Number = masses ? 1 : 0;
        // "Specified load patterns" ticked with none in the list, or patterns in the list and not ticked: the tick is its own place.
        m.Field("Loads")!.Number = useLoads ?? loads.Count > 0 ? 1 : 0;
        m.Field("NumLoads")!.Number = loads.Count;
        var places = loads.Select(l =>
        {
            var p = patterns.FindIndex(x => x.Field("Name")?.Text == l.Pattern);
            return p >= 0 ? (long)p + 1 : throw new InvalidDataException($"The model has no load pattern {l.Pattern}.");
        }).ToList();
        var pl = m.Field("LoadPatterns")!;
        var sf = m.Field("ScaleFactors")!;
        if (loads.Count == 0) { pl.Items = null; sf.Items = null; pl.Rows = pl.Columns = sf.Rows = sf.Columns = 0; }
        else
        {
            pl.Items = places.Select(n => new Value { Kind = Kind.Int32, Number = n }).ToList();
            sf.Items = loads.Select(l => { var v = new Value { Kind = Kind.Double }; SetDouble(v, l.Factor); return v; }).ToList();
            Count(pl);
            Count(sf);
        }
        if (!makeDefault || m.Field("IsDefault")!.Number == 1) return;
        var oldDefault = sources.FindIndex(x => x.Field("IsDefault")?.Number == 1) + 1;
        if (oldDefault > 0) sources[oldDefault - 1].Field("IsDefault")!.Number = 0;
        m.Field("IsDefault")!.Number = 1;
        foreach (var c in List("LoadCases"))
            if (c.Items?[7] is { } used && used.Number == oldDefault) used.Number = at + 1;
    }

    /// <summary>Adds an X or Y grid line to a coordinate system, as SAP2000 26.3's Grids form does (sap-writer-z z001g X
    /// after the last line, z002g X between two lines, z003g Y after the last, on the pile model):
    /// <list type="bullet">
    /// <item>the line: a copy of the axis' last line with its label, coordinate, type (field 11), colour, shown flag (19)
    /// and bubble end (15: 1 start, 0 end) set, 16 and 17 at 2 as the form leaves them, in coordinate order;</item>
    /// <item>the system's count of lines on that axis (fields 2, 3, 4 for X, Y, Z);</item>
    /// <item>its plan lines (GeneralGrids, count in field 30): one per X then Y line, labelled "X=40" or "X=123.50", with
    /// its place on the axis, the axis, and its ends across the other axis' first and last lines, and 15 to 17 of the line;</item>
    /// <item>the developed elevations SAP2000 keeps one per X then Y line ("X=123.5", its two end points, axis, coordinate
    /// and normal), before the Z ones, which stay.</item>
    /// </list>
    /// A Z line (sap-cmd C01, 2026-12-06: Z added at 23 after Z1 0 and Z2 20 on the pile model, blank ID as the form
    /// leaves it) is a copy of the last Z line with its label and coordinate set, put after it; the system's Z count
    /// (field 4) goes up, field 17 of every plan line and of the new line takes the new number of Z lines (2 to 3), and a
    /// developed elevation "Z&gt;&gt;3" (a copy of the last Z one with its name and coordinate) goes after the Z ones. The
    /// X and Y plan lines and elevations do not change. A label is kept in GridID as for X and Y (z001g "BTN"). A Z line
    /// below or between the others was not in the saves and is refused (the Z elevations are named by place).
    /// A system whose plan lines or elevations are not those SAP2000 builds from its lines is refused by name.</summary>
    public void AddGridLine(string system, string axis, string id, double coordinate, bool primary, long color, bool visible, bool? bubbleAtStart)
    {
        var cs = GridSystem(system);
        if (axis.ToUpperInvariant() is "R" or "T") { AddCylindricalLine(cs, system, axis.ToUpperInvariant() == "R" ? 0 : 1, id, coordinate, primary, color, visible, bubbleAtStart); return; }
        var a = axis.ToUpperInvariant() switch { "X" => 0, "Y" => 1, "Z" => 2, _ => throw Refused($"a {axis} grid line; only X, Y, Z, R and T lines were in the saves") };
        if (a == 2) { AddZGridLine(cs, system, id, coordinate, primary, color, visible, bubbleAtStart); return; }
        var holders = new[] { cs.Field("XGrids")!, cs.Field("YGrids")! };
        List<Value> Lines(int k) => (holders[k].Items ?? []).Where(g => g.Class is not null).ToList();
        if (Lines(0).Count == 0 || Lines(1).Count == 0) throw NoTemplate($"grid lines in both X and Y of {system}");
        if (Lines(a).Any(g => g.Field("Coordinate")!.Double == coordinate)) throw new InvalidDataException($"{system} already has a {axis} grid line at {N(coordinate)}.");
        // Lines added by SAP2000's table have no plan line or elevation until its Grids form is used (X8a of P01, 2026-12-22): one more goes in as they did.
        var tableMade = TableLines(cs).Count > 0;
        var auto = tableMade ? 0 : CheckPlanLines(cs, system);

        // The line.
        var lines = holders[a].Items!;
        var g = Clone(lines.Last(l => l.Class is not null));
        SetText(g.Field("GridID")!, id);
        SetDouble(g.Field("Coordinate")!, coordinate);
        g.Items![11].Number = primary ? 1 : 2;
        g.Field("Color")!.Number = color;
        g.Items[19].Number = visible ? 1 : 0;
        if (bubbleAtStart is { } start) g.Items[15].Number = start ? 1 : 0;
        // As the form leaves a new line: 1 and 2 at 0, 16 at 2, and 17 as the system's plan lines have it (2 on the pile
        // model, 3 on Model-B; z001g, z004g).
        g.Items[1].Number = 0;
        g.Items[2].Number = 0;
        g.Items[16].Number = a == 0 && g.Items[15].Number == 1 ? 1 : 2; // an X line's end is read from here (NP5, 2026-12-24)
        g.Items[17].Number = cs.Field("GeneralGrids")!.Items!.First().Items![17].Number;
        var place = lines.FindIndex(l => l.Class is not null && l.Field("Coordinate")!.Double > coordinate);
        if (place >= 0) lines.Insert(place, g); else lines.Add(g);
        Count(holders[a]);
        cs.Items![2 + a].Number = Lines(a).Count;
        if (!tableMade) RebuildPlanLines(cs, auto);
    }

    /// <summary>A grid line, and the developed elevation of a Z line, as SAP2000 26.3 made them in a model with none (SF1-link, below).</summary>
    const string GridLineSf1 = "0107535F475549444502000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000001000000010000008080800000FC87F4DBD781034000020000000000000001000000010001",
        ZElevationSf1 = "010C444556454C455641525241590100000001045A3E3E31010000000000000000000000000000010000000300000000000000000000000103000000000000000000000000000000000000000000000000000000010A00000001010101010101010101010C444953504C4159415252415902000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000103000000000000000000000000000000000000000000000000000000010300000000000000000000000000000000000000000000000000000001030000000000000000000000000000000000000000000000000000000103000000000000000000000000000000000000000000000000000000010300000000000000000000000000000000000000000000000000000000000000000000000103000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000011D535F4C6F61645061747465726E4F626A65637441737369676E446174610200000000000000FEFFFFFF0100000001000000000001000000000100000000010000000001000000000000010000000000010000000100000000010000000000000100000000010000000000000100010000000A00000000010000000A00000003000000000001000000FEFFFFFF0001000000000100000000010000000001000000000001000000010000000000010000000100000000010000000001000000000100000000";

    /// <summary>Gives a system with no grid lines its first ones. SAP2000 26.3 did it to SF1, a model made with no grid, when
    /// it was opened on the screen (SF1 and SF1-link, Ahmed's PC, 2026-12-23: X 0 and 12, Y 0 and 12, Z 0 and 3): the lines in their three lists
    /// with their counts, fields 18 to 20 of the system at 1, a plan line for each X and Y line with the number of Z lines in its
    /// field 17, and a developed elevation for every line, the Z ones last.</summary>
    public void FirstGridLines(string system, IReadOnlyList<SystemLine> gridLines) => FirstGridLines(system, gridLines, false);

    /// <summary>GLOBAL's lines made again, Cartesian or cylindrical: SAP2000 26.3's Solid Models arches make GLOBAL itself
    /// cylindrical (TA, TA2, VA, 2027-01-02). The elevations SAP2000 makes from the lines go with the old ones; the user's stay.</summary>
    public void GlobalGridLines(IReadOnlyList<SystemLine> gridLines, bool cylindrical)
    {
        var cs = GridSystem("GLOBAL");
        foreach (var k in Enumerable.Range(0, 3))
        {
            cs.Items![2 + k].Number = 0;
            var grids = cs.Field(k switch { 0 => "XGrids", 1 => "YGrids", _ => "ZGrids" })!;
            if (grids.Items is { Count: > 0 } items && items[0].Class is not null) { grids.Items = [new Value { Kind = items[0].Kind, Name = items[0].Name }]; grids.Rows = grids.Columns = 1; }
        }
        var elevations = List("DevelopedElevations", create: true);
        var kept = elevations.Where(e => e.Field("Name")?.Text is not { } name || !new[] { "X=", "Y=", "r=", "t=", "Z>>" }.Any(s => name.StartsWith(s, StringComparison.Ordinal))).ToList();
        elevations.Clear();
        cs.Items![1].Number = 1;
        FirstGridLines("GLOBAL", gridLines, cylindrical);
        if (kept.Count == 0) return;
        List("DevelopedElevations", create: true).AddRange(kept);
        Recount("DevelopedElevations");
    }

    void FirstGridLines(string system, IReadOnlyList<SystemLine> gridLines, bool cylindrical)
    {
        var cs = GridSystem(system);
        var f = cs.Items!;
        if (List("CoordSystems").IndexOf(cs) != 0 || f[1].Number != 1 || Enumerable.Range(0, 3).Any(k => GridLines(cs, k).Count > 0)) throw Refused($"the first grid lines of {system}: the save showed the global system with none");
        if (Enumerable.Range(0, 2).Any(k => !gridLines.Any(l => l.Axis == k))) throw Refused($"the first grid lines of {system} without both X and Y lines");
        if (gridLines.GroupBy(l => (l.Axis, l.At)).Any(g => g.Count() > 1)) throw new InvalidDataException($"{system} is given two grid lines at one place.");
        var elevations = List("DevelopedElevations", create: true);
        if (elevations.Count > 0) throw Refused($"the first grid lines of {system} in a model that has developed elevations");
        Value Seed(string hex) => Model.Layouts.ReadRecord(Convert.FromHexString(hex), ProvenVersion);
        var like = Seed(GridLineSf1);
        SetDouble(like.Items![14], cs.Field("BubbleSize")!.Double);
        for (var axis = 0; axis < 3; axis++)
        {
            var mine = gridLines.Where(l => l.Axis == axis).OrderBy(l => l.At).ToList();
            f[2 + axis].Number = mine.Count;
            if (mine.Count == 0) continue;
            var holder = cs.Field(axis switch { 0 => "XGrids", 1 => "YGrids", _ => "ZGrids" })!;
            holder.Items = [.. mine.Select(l =>
            {
                var g = Clone(like);
                SetText(g.Field("GridID")!, l.Id);
                SetDouble(g.Field("Coordinate")!, l.At);
                g.Field("Color")!.Number = l.Color;
                foreach (var (k, v) in new[] { (11, l.Primary ? 1 : 2), (15, l.BubbleAtStart ? 1 : 0), (19, l.Visible ? 1 : 0) }) g.Items![k].Number = v;
                if (axis == 0) g.Items![16].Number = l.BubbleAtStart ? 1 : 2; // an X line's end is read from here (NP5, 2026-12-24)
                return g;
            })];
            Count(holder);
        }
        foreach (var i in new[] { 18, 19, 20 }) SetDouble(f[i], cylindrical ? 0 : 1);
        if (cylindrical) f[1].Number = 2;
        // One plan line each way and one Z elevation to build the rest from.
        var general = cs.Field("GeneralGrids")!;
        general.Items = [.. new[] { 1, 2 }.Select(k => { var p = Clone(like); p.Items![2].Number = k; p.Items[17].Number = f[4].Number; return p; })];
        var zs = GridLines(cs, 2);
        elevations.AddRange(Enumerable.Range(0, Math.Max(zs.Count, 1)).Select(k =>
        {
            var e = Seed(ZElevationSf1);
            SetText(e.Field("Name")!, "Z>>" + (k + 1).ToString(CultureInfo.InvariantCulture));
            if (k < zs.Count) SetDouble(e.Field("Coordinate")!, zs[k].Field("Coordinate")!.Double);
            return e;
        }));
        if (cylindrical) RoundPlanLines(cs); else RebuildPlanLines(cs, 0);
        if (zs.Count > 0) return;
        elevations.RemoveAt(elevations.Count - 1);
        var list = root.Field("DevelopedElevations")!;
        if (elevations.Count == 0) { list.Items = null; list.Rows = list.Columns = 0; } else Recount("DevelopedElevations");
    }

    /// <summary>Gives an X, Y or Z line another label, type, colour, visibility or bubble end: the fields <see cref="AddGridLine"/>
    /// sets on a new line. Its plan line is named by its place and takes only the bubble end, as when SAP2000 builds it.</summary>
    public void ChangeGridLine(string system, string axis, string from, double coordinate, string id, bool primary, long color, bool visible, bool bubbleAtStart)
    {
        var cs = GridSystem(system);
        var a = axis.ToUpperInvariant() switch { "X" => 0, "Y" => 1, _ => 2 };
        var g = GridLines(cs, a).Where(l => l.Field("Coordinate")!.Double == coordinate && l.Field("GridID")!.Text == from).ToList() is [var only] ? only
            : throw new InvalidDataException($"{system} has no single {axis} grid line {from} at {N(coordinate)}.");
        SetText(g.Field("GridID")!, id);
        g.Items![11].Number = primary ? 1 : 2;
        g.Field("Color")!.Number = color;
        g.Items[19].Number = visible ? 1 : 0;
        g.Items[15].Number = bubbleAtStart ? 1 : 0;
        // The end is kept twice, as the table leaves it (sap-vars v131). SAP2000 26.3 read an X line with 1 and 2 as End, a Y line as Start (NP5).
        g.Items[16].Number = bubbleAtStart ? 1 : 2;
        if (a == 2) return;
        var label = (a == 0 ? "X=" : "Y=") + Label(coordinate);
        foreach (var p in (cs.Field("GeneralGrids")?.Items ?? []).Where(p => p.Field("GridID")!.Text == label)) (p.Items![15].Number, p.Items[16].Number) = (g.Items[15].Number, g.Items[16].Number);
    }

    /// <summary>Sets a grid system's bubble size, the BubbleSize field of its record that the Grid Lines table gives on the
    /// system's first line (sap-vars v131: 3.25); nothing else in the system depends on it.</summary>
    public void SetGridBubbleSize(string system, double size)
    {
        if (!double.IsFinite(size) || size <= 0) throw new InvalidDataException($"A grid bubble size is a number above 0, not {N(size)}.");
        SetDouble(GridSystem(system).Field("BubbleSize")!, size);
    }

    /// <summary>Deletes an X or Y grid line, as SAP2000 26.3's Grids form does (sap-cmd C06, 2026-12-06: X line A at 0,
    /// the first of two, deleted on the pile model): the line goes, the system's count of lines on that axis goes down,
    /// and the plan lines and X/Y developed elevations are built again from the lines left exactly as
    /// <see cref="AddGridLine"/> builds them (one X line left: the Y plan lines run 0.125 each side of it and the Y
    /// elevations go, as in C06). The last line of an axis, and a Z line, were not in the saves and are refused.</summary>
    public void DeleteGridLine(string system, string axis, string id, double coordinate)
    {
        var cs = GridSystem(system);
        if (axis.ToUpperInvariant() is "R" or "T") { DeleteCylindricalLine(cs, system, axis.ToUpperInvariant() == "R" ? 0 : 1, id, coordinate); return; }
        if (axis.Equals("Z", StringComparison.OrdinalIgnoreCase)) { DeleteZGridLine(cs, system, id, coordinate); return; }
        var a = axis.ToUpperInvariant() switch { "X" => 0, "Y" => 1, _ => throw Refused($"deleting a {axis} grid line; only an X line deleted was in the saves") };
        var holder = cs.Field(a == 0 ? "XGrids" : "YGrids")!;
        var lines = holder.Items ?? [];
        var g = lines.FirstOrDefault(l => l.Class is not null && l.Field("Coordinate")!.Double == coordinate && l.Field("GridID")!.Text == id)
            ?? throw new InvalidDataException($"{system} has no {axis} grid line {id} at {N(coordinate)}.");
        if (lines.Count(l => l.Class is not null) < 2) throw Refused($"deleting the last {axis} grid line of {system}, which the saves did not show");
        // A line SAP2000's table added has no plan line: it goes alone (X8i of X8a, 2026-12-22).
        var alone = TableLines(cs).Contains(g);
        var auto = alone ? 0 : CheckPlanLines(cs, system);
        lines.Remove(g);
        Count(holder);
        cs.Items![2 + a].Number = lines.Count(l => l.Class is not null);
        if (!alone) RebuildPlanLines(cs, auto);
    }

    /// <summary>Adds an R or T line (axis 0 or 1; T at an angle in degrees) to a cylindrical system the file has, as SAP2000 26.3's
    /// Grid Lines table did on S09b's CSYS2 (DD5, Ahmed's PC 2026-12-23: RNEW at 31 and TNEW at 100): a copy of the axis' last
    /// line with its label, place and looks, put in order, and the count of that axis one more. The plan lines the system
    /// has (its arcs "R=6 - 1" and rays "T=30") stay as they are: the table gives a new line none.</summary>
    void AddCylindricalLine(Value cs, string system, int a, string id, double at, bool primary, long color, bool visible, bool? bubbleAtStart)
    {
        if (cs.Items![1].Number != 2) throw new InvalidDataException($"{system} is not a cylindrical system: it has no {(a == 0 ? "R" : "T")} lines.");
        var holder = cs.Field(a == 0 ? "XGrids" : "YGrids")!;
        var lines = holder.Items ?? [];
        var last = lines.LastOrDefault(l => l.Class is not null) ?? throw NoTemplate($"{(a == 0 ? "an R" : "a T")} grid line in {system}");
        if (lines.Any(l => l.Class is not null && l.Field("Coordinate")!.Double == at)) throw new InvalidDataException($"{system} already has {(a == 0 ? "an R" : "a T")} grid line at {N(at)}.");
        var g = Clone(last);
        SetText(g.Field("GridID")!, id);
        SetDouble(g.Field("Coordinate")!, at);
        g.Items![11].Number = primary ? 1 : 2;
        g.Field("Color")!.Number = color;
        g.Items[19].Number = visible ? 1 : 0;
        // The bubble's end is kept twice (DD5: TNEW at Start has 1 in fields 15 and 16, RNEW at End 0 and 2).
        if (bubbleAtStart is { } start) { g.Items[15].Number = start ? 1 : 0; g.Items[16].Number = start ? 1 : 2; }
        var place = lines.FindIndex(l => l.Class is not null && l.Field("Coordinate")!.Double > at);
        if (place >= 0) lines.Insert(place, g); else lines.Add(g);
        Count(holder);
        cs.Items[2 + a].Number = lines.Count(l => l.Class is not null);
    }

    /// <summary>Deletes an R or T line of a cylindrical system, as SAP2000 26.3's table did (DD6 of DD5, 2026-12-23: RNEW gone):
    /// the line goes and its axis' count goes down. That line had no plan line; one with plan lines takes them with it
    /// (its arcs "R=6 - n" or its ray "T=30"), which no save shows yet, so the save says not proven.</summary>
    void DeleteCylindricalLine(Value cs, string system, int a, string id, double at)
    {
        if (cs.Items![1].Number != 2) throw new InvalidDataException($"{system} is not a cylindrical system: it has no {(a == 0 ? "R" : "T")} lines.");
        var holder = cs.Field(a == 0 ? "XGrids" : "YGrids")!;
        var lines = holder.Items ?? [];
        var g = lines.FirstOrDefault(l => l.Class is not null && l.Field("Coordinate")!.Double == at && l.Field("GridID")!.Text == id)
            ?? throw new InvalidDataException($"{system} has no {(a == 0 ? "R" : "T")} grid line {id} at {N(at)}.");
        if (lines.Count(l => l.Class is not null) < 2) throw Refused($"deleting the last {(a == 0 ? "R" : "T")} grid line of {system}, which the saves did not show");
        lines.Remove(g);
        Count(holder);
        cs.Items[2 + a].Number = lines.Count(l => l.Class is not null);
        var plan = cs.Field("GeneralGrids")?.Items;
        var label = (a == 0 ? "R=" : "T=") + Label(at);
        if (plan is null || plan.RemoveAll(p => p.Class is not null && (a == 0 ? p.Field("GridID")!.Text.StartsWith(label + " - ", StringComparison.Ordinal) : p.Field("GridID")!.Text == label)) == 0) return;
        cs.Items[30].Number = plan.Count(p => p.Class is not null);
        NotProven($"deleting {(a == 0 ? "R" : "T")} grid line {id} of {system}, which has plan lines: only a line without one was in the saves");
    }

    /// <summary>Moves or turns a system the file has, as SAP2000 26.3's Coordinate Systems table did with S09b's cylindrical
    /// CSYS2 (DD7, Ahmed's PC 2026-12-23: origin 2, 3, 0 and 30 degrees about Z): its origin, its three angles and its turn
    /// matrix; its lines are kept in its own axes and the joints in global ones, so nothing else in the file changed. A
    /// Cartesian or general system keeps the same record, but none was moved in a save, so the save says not proven.</summary>
    public void PlaceCoordinateSystem(string name, double x, double y, double z, double aboutZ, double aboutY, double aboutX)
    {
        var systems = List("CoordSystems");
        var c = GridSystem(name);
        if (systems.IndexOf(c) == 0) throw Refused("moving or turning the global system");
        var f = c.Items!;
        // A Cartesian one too: SAP2000 opened it and kept its place and turn (NP4 C12, 2026-12-23).
        if (f[1].Number == 3) NotProven($"general system {name} moved or turned: only cylindrical and Cartesian ones were in the saves");
        SetDouble(c.Field("X")!, x);
        SetDouble(c.Field("Y")!, y);
        SetDouble(c.Field("Z")!, z);
        SetDouble(f[11], aboutX);
        SetDouble(f[12], aboutY);
        SetDouble(f[13], aboutZ);
        var m = Turn(aboutZ, aboutY, aboutX);
        var table = f[29].Items ?? throw Refused("a coordinate system with no turn matrix");
        for (var i = 0; i < 9; i++) SetDouble(table[i], m[i] + 0.0);
        // A joint defined in it stays where it is in GLOBAL, so its three numbers in the system are worked out again.
        var place = systems.IndexOf(c) + 1;
        foreach (var j in List("Points").Where(p => Is(p, "S_POINTOBJECTS", 3) && p.Items![JSystem].Number == place).Select(p => p.Items!))
            SetPlace(j, j[JX].Double, j[JY].Double, j[JZ].Double);
    }

    /// <summary>The X and Y lines of a system without a plan line of their own, when every plan line there is belongs to another line.</summary>
    static List<Value> TableLines(Value cs)
    {
        var plan = (cs.Field("GeneralGrids")?.Items ?? []).Select(g => g.Field("GridID")!.Text).ToHashSet(StringComparer.Ordinal);
        var lines = GridLines(cs, 0).Select(l => (Line: l, Id: "X=" + Label(l.Field("Coordinate")!.Double))).Concat(GridLines(cs, 1).Select(l => (Line: l, Id: "Y=" + Label(l.Field("Coordinate")!.Double)))).ToList();
        return plan.Count > 0 && plan.All(p => lines.Exists(l => l.Id == p)) ? lines.Where(l => !plan.Contains(l.Id)).Select(l => l.Line).ToList() : [];
    }

    /// <summary>Moves a Z grid line to a new ordinate, as SAP2000 26.3's Grids form does with Glue to Grid Lines off
    /// (sap-kind-fg F03, Model-B 2026-12-06: Z 18.4 to 18.9): the line's Coordinate and the Z developed elevation at that
    /// level (Axis 3) take the new value; nothing else in the file changes. An X or Y line moved was not in the saves.</summary>
    public void MoveZGridLine(string system, string id, double from, double to)
    {
        var cs = GridSystem(system);
        var lines = GridLines(cs, 2);
        var g = lines.Where(l => l.Field("Coordinate")!.Double == from && l.Field("GridID")!.Text == id).ToList();
        if (g.Count != 1) throw new InvalidDataException($"{system} has no single Z grid line {id} at {N(from)}.");
        if (lines.Any(l => l.Field("Coordinate")!.Double == to)) throw Refused($"moving Z grid line {id} onto another line at {N(to)}");
        var elevations = (root.Field("DevelopedElevations")?.Items ?? []).Where(e => e.Class is not null && e.Field("Axis")?.Number == 3 && e.Field("Coordinate")?.Double == from).ToList();
        if (elevations.Count > 1) throw Refused($"two Z developed elevations at {N(from)}, which the saves did not show");
        SetDouble(g[0].Field("Coordinate")!, to);
        foreach (var e in elevations) SetDouble(e.Field("Coordinate")!, to);
    }

    Value GridSystem(string system) => List("CoordSystems").FirstOrDefault(c => c.Field("Name")?.Text.Equals(system, StringComparison.OrdinalIgnoreCase) == true)
        ?? throw new InvalidDataException($"The model has no coordinate system {system}.");

    static List<Value> GridLines(Value cs, int k) => (cs.Field(k switch { 0 => "XGrids", 1 => "YGrids", _ => "ZGrids" })!.Items ?? []).Where(g => g.Class is not null).ToList();

    /// <summary>The X and Y developed elevations SAP2000 builds from a system's lines. It keeps an elevation for a line
    /// only where the other axis spans something (Model-B, one X and one Y line, has only its Z elevations).</summary>
    static string[] GridElevations(Value cs)
    {
        var xs = GridLines(cs, 0).Select(l => l.Field("Coordinate")!.Double).ToList(); var ys = GridLines(cs, 1).Select(l => l.Field("Coordinate")!.Double).ToList();
        return (ys.Max() > ys.Min() ? xs.Select(c => "X=" + Elevation(c)) : []).Concat(xs.Max() > xs.Min() ? ys.Select(c => "Y=" + Elevation(c)) : []).ToArray();
    }

    /// <summary>Checks that a system's plan lines and the model's developed elevations are SAP2000's own, built from the
    /// lines as they are now, and gives the number of X/Y elevations at the head of the list.</summary>
    int CheckPlanLines(Value cs, string system)
    {
        if (GridLines(cs, 0).Count == 0 || GridLines(cs, 1).Count == 0) throw NoTemplate($"grid lines in both X and Y of {system}");
        var general = cs.Field("GeneralGrids")!;
        var elevations = List("DevelopedElevations", create: true);
        var wanted = GridLines(cs, 0).Select(g => "X=" + Label(g.Field("Coordinate")!.Double)).Concat(GridLines(cs, 1).Select(g => "Y=" + Label(g.Field("Coordinate")!.Double)));
        if (!(general.Items ?? []).Select(g => g.Field("GridID")!.Text).SequenceEqual(wanted))
            throw Refused($"a grid line in {system}, whose plan lines are not the ones SAP2000 builds from its grid lines");
        var auto = GridElevations(cs);
        // After them the Z ones and those of the general reference lines (axis 4), which stay as they are (a file with both, full test of 0.5.3, 2027-01-02).
        if (elevations.Count < auto.Length || !elevations.Take(auto.Length).Select(e => e.Field("Name")!.Text).SequenceEqual(auto) || elevations.Skip(auto.Length).Any(e => e.Field("Axis")!.Number is 1 or 2))
            throw Refused($"a grid line in {system}, whose developed elevations are not the ones SAP2000 builds from its grid lines");
        return auto.Length;
    }

    /// <summary>A cylindrical GLOBAL's plan lines and elevations as SAP2000 26.3 saved them (TA, TA2, VA, 2027-01-02): a
    /// chord "R=18 - 1" from each angle to the next at every radius, a ray "T=30" from the middle to the largest radius at
    /// every angle; the elevations "r=18" through all the angles and "t=30", before the Z ones.</summary>
    void RoundPlanLines(Value cs)
    {
        var general = cs.Field("GeneralGrids")!;
        var elevations = List("DevelopedElevations", create: true);
        var (rs, ts) = (GridLines(cs, 0), GridLines(cs, 1));
        double At(Value l) => l.Field("Coordinate")!.Double;
        (double X, double Y) P(double r, double t) { var a = t * Math.PI / 180; return (r * Math.Cos(a), r * Math.Sin(a)); }
        var templates = general.Items!.ToList();
        var (plan, made) = (new List<Value>(), new List<Value>());
        void Plan(int axis, int n, Value line, string name, (double X, double Y) from, (double X, double Y) to)
        {
            var p = Clone(templates.First(x => x.Items![2].Number == axis + 1));
            SetText(p.Field("GridID")!, name);
            p.Items![1].Number = n;
            SetDouble(p.Items[4], from.X); SetDouble(p.Items[5], from.Y); SetDouble(p.Items[6], to.X); SetDouble(p.Items[7], to.Y);
            foreach (var f in new[] { 15, 16 }) p.Items[f].Number = line.Items![f].Number;
            plan.Add(p);
        }
        void Elevate(int axis, double at, List<(double X, double Y)> through)
        {
            var e = FirstElevation(elevations, axis);
            SetText(e.Field("Name")!, (axis == 0 ? "r=" : "t=") + Elevation(at));
            foreach (var (field, pick) in new[] { ("X", (Func<(double X, double Y), double>)(p => p.X)), ("Y", p => p.Y) })
            {
                var list = e.Field(field)!;
                var like = list.Items![0];
                list.Items = [.. through.Select(p => { var v = Clone(like); SetDouble(v, pick(p)); return v; })];
                Count(list);
            }
            e.Items![7].Number = through.Count;
            // Which way it looks along: its first piece's direction.
            if (through.Count > 1)
            {
                var (dx, dy) = (through[1].X - through[0].X, through[1].Y - through[0].Y);
                var l = Math.Sqrt(dx * dx + dy * dy);
                SetDouble(e.Items[11].Items![0], dx / l); SetDouble(e.Items[11].Items![1], dy / l);
            }
            SetDouble(e.Field("Coordinate")!, at);
            made.Add(e);
        }
        for (var i = 0; i < rs.Count; i++)
        {
            var r = At(rs[i]);
            for (var j = 0; j + 1 < ts.Count; j++) Plan(0, i + 1, rs[i], "R=" + Label(r) + " - " + (j + 1).ToString(CultureInfo.InvariantCulture), P(r, At(ts[j])), P(r, At(ts[j + 1])));
            Elevate(0, r, [.. ts.Select(t => P(r, At(t)))]);
        }
        var far = At(rs[^1]);
        for (var j = 0; j < ts.Count; j++)
        {
            Plan(1, j + 1, ts[j], "T=" + Label(At(ts[j])), P(0, At(ts[j])), P(far, At(ts[j])));
            Elevate(1, At(ts[j]), [P(0, At(ts[j])), P(far, At(ts[j]))]);
        }
        general.Items = plan;
        Count(general);
        cs.Items![30].Number = plan.Count;
        elevations.InsertRange(0, made);
        Recount("DevelopedElevations");
    }

    /// <summary>Builds a system's plan lines (GeneralGrids, count in field 30) and the X/Y developed elevations again from
    /// its lines: one plan line per X then Y line, labelled "X=40" or "X=123.50", with its place on the axis, the axis, and
    /// its ends across the other axis' first and last lines, and 15 and 16 of the line; one elevation per X then Y line
    /// ("X=123.5", its two end points, axis, coordinate and normal), before the Z ones, which stay. The first
    /// <paramref name="oldAuto"/> elevations are the old X/Y ones, used as templates.</summary>
    void RebuildPlanLines(Value cs, int oldAuto)
    {
        var general = cs.Field("GeneralGrids")!;
        var elevations = List("DevelopedElevations", create: true);
        var xs = GridLines(cs, 0).Select(l => l.Field("Coordinate")!.Double).ToList();
        var ys = GridLines(cs, 1).Select(l => l.Field("Coordinate")!.Double).ToList();
        var oldGeneral = general.Items!;
        var newGeneral = new List<Value>();
        var oldElevations = elevations.Take(oldAuto).ToList();
        var newElevations = new List<Value>();
        for (var k = 0; k < 2; k++)
        {
            var own = GridLines(cs, k);
            var generalTemplate = oldGeneral.First(x => x.Items![2].Number == k + 1);
            var elevationTemplate = oldElevations.FirstOrDefault(x => x.Field("Axis")!.Number == k + 1);
            var (lo, hi) = k == 0 ? (ys.Min(), ys.Max()) : (xs.Min(), xs.Max());
            // Across a single line SAP2000 draws the plan line 0.125 each side (Model-B, z004g, z005g; C06).
            var (plo, phi) = lo == hi ? (lo - 0.125, hi + 0.125) : (lo, hi);
            for (var i = 0; i < own.Count; i++)
            {
                var c = own[i].Field("Coordinate")!.Double;
                var (x0, y0, x1, y1) = k == 0 ? (c, lo, c, hi) : (lo, c, hi, c);
                var p = Clone(generalTemplate);
                SetText(p.Field("GridID")!, (k == 0 ? "X=" : "Y=") + Label(c));
                p.Items![1].Number = i + 1;
                var (px0, py0, px1, py1) = k == 0 ? (c, plo, c, phi) : (plo, c, phi, c);
                SetDouble(p.Items[4], px0); SetDouble(p.Items[5], py0); SetDouble(p.Items[6], px1); SetDouble(p.Items[7], py1);
                foreach (var f in new[] { 15, 16 }) p.Items[f].Number = own[i].Items![f].Number;
                newGeneral.Add(p);
                if (x0 == x1 && y0 == y1) continue;
                var e = elevationTemplate is not null ? Clone(elevationTemplate) : FirstElevation(elevations, k);
                SetText(e.Field("Name")!, (k == 0 ? "X=" : "Y=") + Elevation(c));
                var ex = e.Field("X")!.Items!; var ey = e.Field("Y")!.Items!;
                SetDouble(ex[0], x0); SetDouble(ex[1], x1); SetDouble(ey[0], y0); SetDouble(ey[1], y1);
                SetDouble(e.Field("Coordinate")!, c);
                newElevations.Add(e);
            }
        }
        general.Items = newGeneral;
        Count(general);
        cs.Items![30].Number = newGeneral.Count;
        elevations.RemoveRange(0, oldAuto);
        elevations.InsertRange(0, newElevations);
        Recount("DevelopedElevations");
    }

    /// <summary>Adds a Z grid line after the system's last one (sap-cmd C01; see <see cref="AddGridLine"/>).</summary>
    void AddZGridLine(Value cs, string system, string id, double coordinate, bool primary, long color, bool visible, bool? bubbleAtStart)
    {
        var holder = cs.Field("ZGrids")!;
        var zs = GridLines(cs, 2);
        if (zs.Count == 0) throw NoTemplate($"a Z grid line in {system}");
        if (zs.Any(g => g.Field("Coordinate")!.Double == coordinate)) throw new InvalidDataException($"{system} already has a Z grid line at {N(coordinate)}.");
        // A cylindrical system's plan lines are arcs and rays, which a Z line leaves as they are too.
        if (cs.Items![1].Number != 2) CheckPlanLines(cs, system);
        var general = cs.Field("GeneralGrids")?.Items ?? [];
        // Field 17 of the plan lines held the number of Z lines on the pile model (2) and took the new one (3) in C01.
        if (general.Any(p => p.Items![17].Number != zs.Count))
            throw Refused($"a Z grid line in {system}, whose plan lines do not hold its number of Z lines");
        var elevations = List("DevelopedElevations", create: true);
        var zElevations = elevations.Where(e => e.Field("Axis")!.Number == 3).ToList();
        if (!zElevations.Select(e => e.Field("Name")!.Text).SequenceEqual(Enumerable.Range(1, zs.Count).Select(n => "Z>>" + n.ToString(CultureInfo.InvariantCulture))))
            throw Refused($"a Z grid line in {system}, whose Z developed elevations are not the ones SAP2000 builds from its Z lines");

        var g = Clone(zs[^1]);
        SetText(g.Field("GridID")!, id);
        SetDouble(g.Field("Coordinate")!, coordinate);
        g.Items![11].Number = primary ? 1 : 2;
        g.Field("Color")!.Number = color;
        g.Items[19].Number = visible ? 1 : 0;
        if (bubbleAtStart is { } start) g.Items[15].Number = start ? 1 : 0;
        // As the form left the C01 line: 1 and 2 at 0, 16 at 2, 17 the new number of Z lines.
        g.Items[1].Number = 0;
        g.Items[2].Number = 0;
        g.Items[16].Number = 2;
        g.Items[17].Number = zs.Count + 1;
        // In order of height, as SAP2000 keeps them; one below another came back from SAP2000 in its place (2026-12-31).
        var above = zs.FindIndex(z => z.Field("Coordinate")!.Double > coordinate);
        if (above >= 0) { holder.Items!.Insert(holder.Items.IndexOf(zs[above]), g); }
        else holder.Items!.Add(g);
        Count(holder);
        cs.Items![4].Number = zs.Count + 1;
        foreach (var p in general) p.Items![17].Number = zs.Count + 1;

        var e = Clone(zElevations[^1]);
        SetText(e.Field("Name")!, "Z>>" + (zs.Count + 1).ToString(CultureInfo.InvariantCulture));
        SetDouble(e.Field("Coordinate")!, coordinate);
        elevations.Insert(elevations.IndexOf(above >= 0 ? zElevations[above] : zElevations[^1]) + (above >= 0 ? 0 : 1), e);
        NumberZElevations(elevations);
        Recount("DevelopedElevations");
    }

    static void NumberZElevations(List<Value> elevations)
    {
        var n = 0;
        foreach (var e in elevations.Where(e => e.Field("Axis")!.Number == 3)) SetText(e.Field("Name")!, "Z>>" + (++n).ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Takes a Z grid line out with its developed elevation, and the counts one down: the other way round of
    /// <see cref="AddZGridLine"/> (no save had one deleted).</summary>
    void DeleteZGridLine(Value cs, string system, string id, double coordinate)
    {
        var holder = cs.Field("ZGrids")!;
        var zs = GridLines(cs, 2);
        var at = zs.FindIndex(l => l.Field("Coordinate")!.Double == coordinate && l.Field("GridID")!.Text == id);
        if (at < 0) throw new InvalidDataException($"{system} has no Z grid line {id} at {N(coordinate)}.");
        if (zs.Count < 2) throw Refused($"deleting the last Z grid line of {system}, which the saves did not show");
        holder.Items!.Remove(zs[at]);
        Count(holder);
        cs.Items![4].Number = zs.Count - 1;
        foreach (var z in GridLines(cs, 2).Where(z => z.Items![17].Number == zs.Count)) z.Items![17].Number = zs.Count - 1;
        foreach (var p in (cs.Field("GeneralGrids")!.Items ?? []).Where(p => p.Class is not null && p.Items![17].Number == zs.Count)) p.Items![17].Number = zs.Count - 1;
        var elevations = List("DevelopedElevations", create: true);
        var z3 = elevations.Where(e => e.Field("Axis")!.Number == 3).ToList();
        if (z3.Count == zs.Count) { elevations.Remove(z3[at]); NumberZElevations(elevations); Recount("DevelopedElevations"); }
    }

    /// <summary>The first elevation along X (k 0) or Y (k 1) of a system that had none, as SAP2000 made it in Model-B
    /// (z004g "Y=0", z005g "X=0"): a copy of a Z elevation with two end points (field 7), the axis and the normal
    /// (field 11: 0 1 1 for X, 1 0 1 for Y).</summary>
    static Value FirstElevation(List<Value> elevations, int k)
    {
        var e = Clone(elevations.FirstOrDefault(x => Is(x, "DEVELEVARRAY", 1) && x.Field("Axis")!.Number == 3) ?? throw NoTemplate("a developed elevation"));
        foreach (var f in new[] { "X", "Y" })
        {
            var list = e.Field(f)!;
            list.Items = [new Value { Kind = Kind.Double, Bytes = new byte[8] }, new Value { Kind = Kind.Double, Bytes = new byte[8] }];
            Count(list);
        }
        e.Items![7].Number = 2;
        e.Field("Axis")!.Number = k + 1;
        var normal = e.Items[11].Items!;
        SetDouble(normal[0], k == 0 ? 0 : 1); SetDouble(normal[1], k == 0 ? 1 : 0); SetDouble(normal[2], 1);
        return e;
    }

    /// <summary>A plan line's label number as SAP2000 writes it: whole numbers bare ("X=40"), others with two decimals
    /// ("X=123.50", "Y=77.25"; z001g, z003g).</summary>
    static string Label(double v) => v == Math.Floor(v) ? v.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>A developed elevation's number as SAP2000 names it ("X=123.5", "Y=77.25"; z001g, z003g).</summary>
    static string Elevation(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Adds a linear link property, as PropLink.SetLinear does (sap-writer-z z004: BTN LINK, U1 1000; z005: BTN LINK3,
    /// U1 to U3 stiffness 1000, 2000, 3000 and damping 10, 20, 30). The record is NLLINKPROPARRAY@5: SAP2000's own z004
    /// record, with the name, the 6x6 stiffness and damping
    /// upper triangles (by rows: U1 at 0, U2 at 2, U3 at 5, R1 at 9, R2 at 14, R3 at 20), the DOFs used and the colour
    /// set (<see cref="LinkRecord"/>).</summary>
    public void AddLinearLink(string name, bool[] dofs, bool[] fixedDofs, double[] stiffness, double[] damping, long color, byte type = 1, double mass = 0, double weight = 0,
        (int Dof, double K, double Yield, double Ratio)[]? rubberNonlinear = null,
        (int Dof, double K, double C, double Exp)[]? damperNonlinear = null, bool fluidDamper = false, double[]? pDelta = null) =>
        AddLinkProperty(name, new LinkShape(type)
        {
            Mass = mass, Weight = weight, PDelta = pDelta ?? [0, 0, 0, 0], Color = color, Fluid = type == 2 ? [fluidDamper ? 2 : 1, 2, 20394323.84444841, 0.00065] : [],
            Dofs = [.. Enumerable.Range(0, 6).Where(i => dofs[i]).Select(i =>
            {
                var rubber = (rubberNonlinear ?? []).Where(n => n.Dof == i).Select(n => (n.K, Values: new[] { n.Yield, n.Ratio }));
                var damper = (damperNonlinear ?? []).Where(n => n.Dof == i).Select(n => (n.K, Values: new[] { n.C, n.Exp }));
                var (k, values) = rubber.Concat(damper).FirstOrDefault();
                return new LinkDof(i) { Fixed = fixedDofs[i], Nonlinear = values is not null, KE = stiffness[i], CE = damping[i], K = k, Values = values ?? [] };
            })],
        });

    /// <summary>Changes a link property in place, as the Link/Support Property Data form does (P15a to P15b, pile P01,
    /// 2026-12-15: CPM-SLLIN U1 stiffness 1000 to 2000 and mass 0.5 to 0.7, CPM-SLRUB U1 100000 to 150000, CPM-SLDMP U1
    /// damping 300 to 400): only the bytes of the values changed move, and the link keeps its place, name, GUID, notes
    /// and colour. The record is built twice the way <see cref="AddLinearLink"/> builds a new one, from the old values and
    /// the new; the bytes in which the two builds differ are the change, and only those are written over the file's
    /// record, as P15b shows.</summary>
    /// <summary>A link record, or its part, with the 7 bytes a table-made link has 73 bytes from its end (01 01 00000000 00)
    /// in the 00 00 that SAP2000 writes there once the link changes (P15a to P15b, 2026-12-15); any other bytes as they are.</summary>
    static byte[] Changed(byte[] b)
    {
        ReadOnlySpan<byte> made = [1, 1, 0, 0, 0, 0, 0];
        var at = b.Length - 73;
        if (at < 0 || !b.AsSpan(at, 7).SequenceEqual(made)) at = b.Length - 7; // the part that ends with them
        if (at < 0 || !b.AsSpan(at, 7).SequenceEqual(made)) return b;
        return [.. b.AsSpan(0, at), 0, 0, .. b.AsSpan(at + 7)];
    }

    public void ChangeLinkProperty(string name, LinkShape asWas, LinkShape asNow, IReadOnlyList<string>? notProven = null)
    {
        Unlocked();
        var list = List("LinkProperties");
        var place = list.FindIndex(l => l.Field("Name")?.Text == name);
        if (place < 0) throw new InvalidDataException($"The file has no link property {name}.");
        var old = list[place];
        var (built, fresh) = (LinkRecord(name, asWas), LinkRecord(name, asNow));
        foreach (var what in notProven ?? []) NotProven($"link property {name}: {what}");
        var colour = built.Field("Color")!.Number == fresh.Field("Color")!.Number ? old.Field("Color")!.Number : fresh.Field("Color")!.Number;
        foreach (var v in new[] { built, fresh })
        {
            SetText(v.Field("Name")!, name);
            SetText(v.Field("Guid")!, old.Field("Guid")!.Text);
            SetText(v.Field("Notes")!, old.Field("Notes")!.Text);
            v.Field("Color")!.Number = v == fresh ? colour : old.Field("Color")!.Number;
        }
        static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }
        // A link property made by table import has 01 01 00000000 00 73 bytes from its end; once SAP2000 changes
        // it, those 7 bytes are 00 00 (P15a to P15b, all three links, 2026-12-15). Every changed record takes the short form.
        var (bw, bn, bo) = (Changed(Bytes(built)), Changed(Bytes(fresh)), Changed(Bytes(old)));
        // Points of a multilinear link added or taken off, or its type changed to or from one: the whole record is the new one's (SC1a, 2026-12-23).
        if (bw.Length != bo.Length || bn.Length != bo.Length)
        {
            if (bw.Length != bo.Length) throw Refused($"a change to link property {name}: its record is not of the length the writer builds ({bo.Length} bytes, built {bw.Length})");
            list[place] = Model.Layouts.ReadRecord(bn, ProvenVersion);
            return;
        }
        // Only the bytes the change moves are written over the file's record; every other byte stays the file's (P15b:
        // a damper made through the tables keeps 0 where one made in the window has 1 in its list of 30).
        var patched = (byte[])bo.Clone();
        for (var i = 0; i < bo.Length; i++) if (bw[i] != bn[i]) patched[i] = bn[i];
        var changed = Model.Layouts.ReadRecord(patched, ProvenVersion);
        // A damper made by table import with FLDamper=Yes keeps 0 at [12] of its list of 30 (P15a shows it as Yes); once
        // SAP2000 changes it, [12] is 2 like a damper made in the window (P15b CPM-SLDMP, 2026-12-15).
        if (Written(changed.Items![3])[0] == 2 && BitConverter.ToDouble(Written(changed.Items[6]), LinkB30At + 8 * 12) == 0)
        {
            var b = Written(changed.Items[6]).ToArray();
            BitConverter.TryWriteBytes(b.AsSpan(LinkB30At + 8 * 12), 2.0);
            changed.Items[6].Bytes = b;
        }
        list[place] = changed;
    }

    /// <summary>Takes a link property out of the file's list. Link objects name theirs by place: a later
    /// one's place moves down one (X4b of X4a, 2026-12-22: LP1 deleted, L1 and L2 on LP2). A property a link has is refused, as
    /// SAP2000 keeps it.</summary>
    public void DeleteLinkProperty(string name)
    {
        Unlocked();
        var list = List("LinkProperties");
        var p = list.FindIndex(l => l.Field("Name")?.Text == name);
        if (p < 0) throw new InvalidDataException($"The file has no link property {name}.");
        LinkPropertyGoes(3, p + 1, $"link property {name}");
        TakeOut("LinkProperties", list[p]); // the last one gone, the list is as in a file that never had one (Q3c and Q4p, 2026-12-23)
    }

    /// <summary>A link's total mass and weight in the bytes after its notes (P1, pc-captures/tonight 2026-12-14: CPM-SLLIN
    /// Mass 0.5 and Weight 4.9, in the model's units, at bytes 4 and 41).</summary>
    const int LinkMassAt = 4, LinkWeightAt = 41;

    /// <summary>A nonlinear type's effective stiffness and damping, U1 to R3, in the bytes after the notes (P1: CPM-SLRUB
    /// 1111, 222, 223 and 0, 0.011, 0.012; CPM-SLDMP 777 and 5.5), each a list of six (01 06000000) starting 5 bytes before.</summary>
    internal const int LinkEffectiveKAt = 70, LinkEffectiveCAt = 123, LinkNonlinearKAt = 176, LinkB30At = 5, LinkPDeltaAt = 250;

    /// <summary>SAP2000 26.3's own record of a new linear link (z004), its raw parts given by their non-zero bytes.</summary>
    static Value LinkTemplate() => linkTemplate ??= RecordLayouts.Shipped("SAP2000").ReadRecord(Written(LinkTemplateBytes()));

    static Value? linkTemplate;

    static Value LinkTemplateBytes()
    {
        static Value Raw((int Size, (int At, string Hex)[] Runs) part)
        {
            var b = new byte[part.Size];
            foreach (var (at, hex) in part.Runs) Convert.FromHexString(hex).CopyTo(b, at);
            return new Value { Kind = Kind.Raw, Bytes = b };
        }
        static Value Text(string name) => new() { Kind = Kind.Text, Name = name, Bytes = [] };
        static Value Doubles(string name, int n) => new() { Kind = Kind.List, Name = name, Rows = 1, Columns = n, Items = Enumerable.Range(0, n).Select(_ => new Value { Kind = Kind.Double, Bytes = new byte[8] }).ToList() };
        static Value Bytes(string name) => new() { Kind = Kind.List, Name = name, Rows = 1, Columns = 6, Items = Enumerable.Range(0, 6).Select(_ => new Value { Kind = Kind.Byte }).ToList() };
        return new Value
        {
            Kind = Kind.Record, Class = "NLLINKPROPARRAY", Format = 5,
            Items = [Text("Name"), Text("Guid"), Text("Notes"), Raw(LinkA), Doubles("Stiffness", 21), Doubles("Damping", 21), Raw(LinkB),
                Bytes("Dofs"), Bytes("Fixed"), Bytes("Nonlinear"), LinkCGroup(), new Value { Kind = Kind.Int32, Name = "Color", Number = 8421504 }, Raw(LinkD)],
        };
    }

    /// <summary>A value's bytes as the file holds them.</summary>
    static byte[] Written(Value v)
    {
        using var s = new MemoryStream();
        RecordReader.Write(v, s);
        return s.ToArray();
    }

    /// <summary>LinkC's 2075 bytes: 2068 bytes, a list of bytes (one 0 in z004) and one byte.</summary>
    static Value LinkCGroup()
    {
        var all = new byte[LinkC.Size];
        foreach (var (at, hex) in LinkC.Runs) Convert.FromHexString(hex).CopyTo(all, at);
        return new Value
        {
            Kind = Kind.Group,
            Items = [new Value { Kind = Kind.Raw, Bytes = all[..2068] }, new Value { Kind = Kind.List, Rows = 1, Columns = 1, Items = [new Value { Kind = Kind.Byte, Number = 0 }] }, new Value { Kind = Kind.Raw, Bytes = all[2074..] }],
        };
    }

    static readonly (int Size, (int At, string Hex)[] Runs) LinkA = (235, [(0, "01"), (12, "0103"), (65, "0106"), (118, "0106"), (171, "0106"), (224, "0106")]);
    static readonly (int Size, (int At, string Hex)[] Runs) LinkB = (282, [(0, "011e"), (59, "f03f"), (67, "f03f"), (75, "f03f"), (83, "f03f"), (91, "f03f"), (99, "f03f"), (245, "0104")]);
    static readonly (int Size, (int At, string Hex)[] Runs) LinkC = (2075, [(18, "01244d6174657269616c50726f706572747948797374657265736973506172616d657465727301"), (66, "2440"), (74, "2440666666666666e63f666666666666e63f"), (100, "012042524248617264656e696e6748797374657265736973506172616d657465727301"), (144, "f03f"), (152, "3940"), (160, "4940"), (176, "f03f"), (184, "3940"), (192, "4940"), (202, "01"), (211, "011d446567726164696e6748797374657265736973506172616d657465727301"), (252, "f03f"), (260, "f03f"), (268, "f03f"), (276, "1440"), (284, "2440"), (300, "f03f"), (308, "f03f"), (316, "f03f"), (324, "1440"), (332, "2440"), (342, "01"), (359, "01244d6174657269616c50726f706572747948797374657265736973506172616d657465727301"), (407, "2440"), (415, "2440666666666666e63f666666666666e63f"), (441, "012042524248617264656e696e6748797374657265736973506172616d657465727301"), (485, "f03f"), (493, "3940"), (501, "4940"), (517, "f03f"), (525, "3940"), (533, "4940"), (543, "01"), (552, "011d446567726164696e6748797374657265736973506172616d657465727301"), (593, "f03f"), (601, "f03f"), (609, "f03f"), (617, "1440"), (625, "2440"), (641, "f03f"), (649, "f03f"), (657, "f03f"), (665, "1440"), (673, "2440"), (683, "01"), (700, "01244d6174657269616c50726f706572747948797374657265736973506172616d657465727301"), (748, "2440"), (756, "2440666666666666e63f666666666666e63f"), (782, "012042524248617264656e696e6748797374657265736973506172616d657465727301"), (826, "f03f"), (834, "3940"), (842, "4940"), (858, "f03f"), (866, "3940"), (874, "4940"), (884, "01"), (893, "011d446567726164696e6748797374657265736973506172616d657465727301"), (934, "f03f"), (942, "f03f"), (950, "f03f"), (958, "1440"), (966, "2440"), (982, "f03f"), (990, "f03f"), (998, "f03f"), (1006, "1440"), (1014, "2440"), (1024, "01"), (1041, "01244d6174657269616c50726f706572747948797374657265736973506172616d657465727301"), (1089, "2440"), (1097, "2440666666666666e63f666666666666e63f"), (1123, "012042524248617264656e696e6748797374657265736973506172616d657465727301"), (1167, "f03f"), (1175, "3940"), (1183, "4940"), (1199, "f03f"), (1207, "3940"), (1215, "4940"), (1225, "01"), (1234, "011d446567726164696e6748797374657265736973506172616d657465727301"), (1275, "f03f"), (1283, "f03f"), (1291, "f03f"), (1299, "1440"), (1307, "2440"), (1323, "f03f"), (1331, "f03f"), (1339, "f03f"), (1347, "1440"), (1355, "2440"), (1365, "01"), (1382, "01244d6174657269616c50726f706572747948797374657265736973506172616d657465727301"), (1430, "2440"), (1438, "2440666666666666e63f666666666666e63f"), (1464, "012042524248617264656e696e6748797374657265736973506172616d657465727301"), (1508, "f03f"), (1516, "3940"), (1524, "4940"), (1540, "f03f"), (1548, "3940"), (1556, "4940"), (1566, "01"), (1575, "011d446567726164696e6748797374657265736973506172616d657465727301"), (1616, "f03f"), (1624, "f03f"), (1632, "f03f"), (1640, "1440"), (1648, "2440"), (1664, "f03f"), (1672, "f03f"), (1680, "f03f"), (1688, "1440"), (1696, "2440"), (1706, "01"), (1723, "01244d6174657269616c50726f706572747948797374657265736973506172616d657465727301"), (1771, "2440"), (1779, "2440666666666666e63f666666666666e63f"), (1805, "012042524248617264656e696e6748797374657265736973506172616d657465727301"), (1849, "f03f"), (1857, "3940"), (1865, "4940"), (1881, "f03f"), (1889, "3940"), (1897, "4940"), (1907, "01"), (1916, "011d446567726164696e6748797374657265736973506172616d657465727301"), (1957, "f03f"), (1965, "f03f"), (1973, "f03f"), (1981, "1440"), (1989, "2440"), (2005, "f03f"), (2013, "f03f"), (2021, "f03f"), (2029, "1440"), (2037, "2440"), (2047, "01"), (2068, "0101")]);
    static readonly (int Size, (int At, string Hex)[] Runs) LinkD = (62, [(0, "01"), (12, "f03f"), (20, "f03f01"), (32, "f03f"), (40, "f03f010000000200000001"), (60, "f03f")]);
}
