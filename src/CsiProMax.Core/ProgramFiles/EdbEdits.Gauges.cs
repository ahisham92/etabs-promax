using System.Globalization;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Draw > Draw Line Strain Gauge and Draw Quad Strain Gauge in ETABS 23.2's own file, learnt from GA1.EDB (ETABS 23.2 Plus on
/// Ahmed's PC, 2026-12-23: one of each through ETABS's own tables). A property is a Gauge@1 record in the list after the
/// panel zones (line) or the one after that (quad): its name, type (a quad one Shear 1 or Rotation 2; a line one 1 for U1 to U3, 2 for R1 to R3), direction (U1 1, Pier
/// 1), colour, GUID, notes, the acceptance switch and the three positive and three negative values. An object is a
/// LineStrinGauge@5 (ETABS's own spelling) or QuadStrainGauge@4 record in the tenth or eleventh list of section 4: its
/// name, the story of its upper end counted from the top, its joints and its property by their places in their lists, the
/// local axes and the length, or the area, perimeter, centre and polar inertia as a shell's. Each joint lists it with the
/// joint's other objects: kind 90 a line gauge, 100 a quad gauge, and its place.
/// GA3.EDB (the same day) has all six directions (U1 to R3, 1 to 6) and the four quad kinds (Shear 1, Rotation 2; Pier 1,
/// Spandrel 2), upright, level and sloping line gauges and upright quad ones: the Engine's records of both are ETABS's own.
/// </summary>
public sealed partial class EdbEdits
{
    const int LineGaugeList = 9, QuadGaugeList = 10, LineGaugeObject = 90, QuadGaugeObject = 100;

    static readonly string[] GaugeDirections = ["U1", "U2", "U3", "R1", "R2", "R3"], QuadGaugeDirections = ["Pier", "Spandrel"], QuadGaugeTypes = ["Shear", "Rotation"];
    static readonly string[] GaugePositive = ["IOPos", "LSPos", "CPPos"], GaugeNegative = ["IONeg", "LSNeg", "CPNeg"];

    static (int List, int Type, string Class, int Format) GaugeOf(bool quad) =>
        quad ? (QuadGaugeList, QuadGaugeObject, "QuadStrainGauge", 4) : (LineGaugeList, LineGaugeObject, "LineStrinGauge", 5);

    /// <summary>True when the file has the lists ETABS 23.2 keeps strain gauges in.</summary>
    public static bool HasGaugeLists(ProgramModel file) => file.File.Program.StartsWith("ETABS", StringComparison.Ordinal) // ETABS itself
        && file.Section(ObjectsSection).Items is { Count: > QuadGaugeList } && file.Section(PropertiesSection).Field("LineGauges") is not null;

    static List<Value> GaugesIn(ProgramModel file, bool quad) => file.Section(ObjectsSection).Items is { Count: > QuadGaugeList } lists
        ? (lists[GaugeOf(quad).List].Items ?? []).Where(g => g.Class == GaugeOf(quad).Class && g.Format == GaugeOf(quad).Format && g.Items is not null).ToList() : [];

    /// <summary>The joint numbers the strain gauges stand on.</summary>
    IEnumerable<Value> GaugeJoints() => IsSafe20 ? [] : new[] { false, true }.SelectMany(q => GaugesIn(Model, q)).SelectMany(g => g.Field("Joints")?.Items ?? []).Where(v => v.Number > 0);

    // A walking vibration counts its story from the top too. ETABS 23.2 leaves the number as it was when a story goes, so its vibration
    // stands on another floor (F13: "Base"); ours goes with its floor (2026-12-31).
    IEnumerable<Value> WalkingStories() => Model.Section(LoadsSection).All("WalkingVibration").Where(w => w.Items is { Count: > 6 }).Select(w => w.Items![6]);

    IEnumerable<Value> GaugeStories() => IsSafe20 ? [] : new[] { false, true }.SelectMany(q => GaugesIn(Model, q)).Select(g => g.Field("Story")!);

    /// <summary>Why a gauge property can't be written, or null.</summary>
    public static string? GaugePropertyRefusal(bool quad, IReadOnlyDictionary<string, string> row)
    {
        string Get(string key) => row.GetValueOrDefault(key) ?? "";
        if (Array.IndexOf(quad ? QuadGaugeDirections : GaugeDirections, Get("Direction")) < 0)
            return $"the direction \"{Get("Direction")}\" ({string.Join(", ", quad ? QuadGaugeDirections : GaugeDirections)} are the program's)";
        if (quad && Array.IndexOf(QuadGaugeTypes, Get("Type")) < 0) return $"the type \"{Get("Type")}\" ({string.Join(" and ", QuadGaugeTypes)} are the program's)";
        return null;
    }

    /// <summary>A gauge property's colour as the file keeps it: #rrggbb, one of the program's colour names or its number; red with none, blue for a quad gauge, as ETABS gave GA1's.</summary>
    internal static int GaugeColour(bool quad, string? text)
    {
        text = text?.Trim() ?? "";
        if (text.Length == 7 && text[0] == '#' && int.TryParse(text.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
            return (rgb & 0xFF) << 16 | rgb & 0xFF00 | rgb >> 16;
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return n;
        foreach (var (number, name) in EdbModel.ColourNames) if (name.Equals(text, StringComparison.OrdinalIgnoreCase)) return number;
        return quad ? 0xFF0000 : 0xFF;
    }

    List<Value> GaugeProperties(bool quad)
    {
        var list = Model.Section(PropertiesSection).Field(quad ? "QuadGauges" : "LineGauges") ?? throw NoTemplate("the strain gauge properties");
        return list.Items ??= [];
    }

    /// <summary>Adds a gauge property, or changes the one of that name in place (its GUID kept).</summary>
    public void SetGaugeProperty(bool quad, string name, IReadOnlyDictionary<string, string> row)
    {
        if (GaugePropertyRefusal(quad, row) is { } why) throw Refused($"strain gauge property {name} with {why}");
        var list = GaugeProperties(quad);
        var record = list.Find(p => p.Field("Name")?.Text == name);
        if (record is null)
        {
            record = Blank("Gauge", 1);
            record.Items![0].Number = 1;
            SetText(record.Field("Name")!, name);
            SetText(record.Field("Guid")!, Guid.NewGuid().ToString("D"));
            list.Add(record);
        }
        record.Field("Type")!.Number = quad ? Array.IndexOf(QuadGaugeTypes, row["Type"]) + 1 : row["Direction"][0] == 'R' ? 2 : 1;
        record.Field("Direction")!.Number = Array.IndexOf(quad ? QuadGaugeDirections : GaugeDirections, row["Direction"]) + 1;
        record.Field("Colour")!.Number = GaugeColour(quad, row.GetValueOrDefault("Color"));
        SetText(record.Field("Notes")!, row.GetValueOrDefault("Notes") ?? "");
        var on = PanelObjectsText.IsYes(row.GetValueOrDefault("Enable") ?? "");
        record.Field("Enable")!.Number = on ? 1 : 0;
        // With the acceptance off ETABS shows no limits and keeps its own 0.01, 0.02 and 0.04 (GA3: six given with Enable "No").
        double Number(string key) => !on ? key[0] == 'I' ? 0.01 : key[0] == 'L' ? 0.02 : 0.04 : E2k.E2kText.TryNumber(row.GetValueOrDefault(key), out var v) ? v : 0;
        record.Field("Positive")!.Items = GaugePositive.Select(k => Dbl(Number(k))).ToList();
        record.Field("Negative")!.Items = GaugeNegative.Select(k => Dbl(Number(k))).ToList();
        Changed();
    }

    /// <summary>Deletes a gauge property no gauge has any more; the gauges of the properties after it follow their own.</summary>
    public void DeleteGaugeProperty(bool quad, string name)
    {
        var list = GaugeProperties(quad);
        var at = list.FindIndex(p => p.Field("Name")?.Text == name);
        if (at < 0) throw new InvalidDataException($"The file has no strain gauge property {name}.");
        var users = GaugesIn(Model, quad).Select(g => g.Field("Property")!).ToList();
        if (users.Exists(p => p.Number == at + 1)) throw Refused($"deleting strain gauge property {name}, which a gauge has");
        list.RemoveAt(at);
        foreach (var p in users) if (p.Number > at + 1) p.Number--;
        if (list.Count == 0) Model.Section(PropertiesSection).Field(quad ? "QuadGauges" : "LineGauges")!.Items = null;
        Changed();
    }

    /// <summary>Draws a strain gauge on these joints (unique names), or gives the one of that name new joints, property and
    /// angle (its GUID and place kept).</summary>
    public void SetGauge(bool quad, string name, IReadOnlyList<string> jointNames, string property, double angle)
    {
        var (listAt, type, cls, format) = GaugeOf(quad);
        if (!HasGaugeLists(Model)) throw Refused($"strain gauge {name} in a file with no list of strain gauges");
        var joints = List(ObjectsSection, JointList, "joints");
        var ends = jointNames.Select(n => Find(joints, JName, n, "joint", "Joint", 8)).ToList();
        if (ends.Distinct().Count() != (quad ? 4 : 2)) throw Refused($"strain gauge {name} with a joint twice");
        var place = 0;
        if (property.Length > 0 && (place = GaugeProperties(quad).FindIndex(p => p.Field("Name")?.Text == property) + 1) == 0) throw Refused($"strain gauge {name}'s property {property}, which the file has not got");
        var list = Model.Section(ObjectsSection).Items![listAt];
        var gauges = list.Items ??= [];
        var at = gauges.FindIndex(g => g.Field("Name")?.Text == name);
        if (at < 0)
        {
            var fresh = Blank(cls, format);
            SetText(fresh.Field("Guid")!, Guid.NewGuid().ToString("D"));
            SetText(fresh.Field("Name")!, name);
            fresh.Items![4].Number = 1;
            fresh.Field("Kind")!.Number = 6; // GA1: the same two numbers on the upright line gauge and the level quad one
            fresh.Field("Kind2")!.Number = 4;
            var tail = fresh.Items.Count;
            Value Flags(int n) => new() { Kind = Kind.List, Items = Enumerable.Range(0, 10).Select(_ => new Value { Kind = Kind.Byte, Number = n }).ToList() };
            (fresh.Items[tail - 2], fresh.Items[tail - 1]) = (Flags(1), Flags(0));
            if (quad)
            {
                fresh.Field("NumPoints")!.Number = 4;
                fresh.Items[fresh.Items.FindIndex(v => v.Name == "Axes") + 1].Items = Enumerable.Range(0, 4).Select(_ => Dbl(0)).ToList();
                fresh.Items[tail - 5].Number = 1; // of the three bytes before its last lists, the second
                fresh.Items[tail - 3].Items = Enumerable.Range(0, 4).Select(_ => I32(0)).ToList();
            }
            else fresh.Items[tail - 4].Number = 1; // the first of the two
            gauges.Add(fresh);
            at = gauges.Count - 1;
        }
        else LeaveJoints(gauges[at], type, at + 1, joints, ends);
        var record = gauges[at];
        var p = ends.Select(j => (X: j.Items![JX].Double, Y: j.Items[JY].Double, Z: j.Items[JZ].Double)).ToArray();
        record.Field("Story")!.Number = ends.Min(j => j.Items![JStory].Number);
        record.Field("Joints")!.Items = ends.Select(j => I32(joints.IndexOf(j) + 1)).ToList();
        record.Field("Property")!.Number = place;
        double[] axes;
        if (quad)
        {
            // As a shell's axes: 3 along the panel's normal (up on a level one), 2 the upward direction in its plane, 1 = 2 x 3.
            double nx = 0, ny = 0, nz = 0;
            for (var k = 0; k < 4; k++)
            {
                var (a, b) = (p[k], p[(k + 1) % 4]);
                nx += (a.Y - b.Y) * (a.Z + b.Z); ny += (a.Z - b.Z) * (a.X + b.X); nz += (a.X - b.X) * (a.Y + b.Y);
            }
            var n = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (n < 1e-9) throw Refused($"quad strain gauge {name} of no area");
            (nx, ny, nz) = (nx / n, ny / n, nz / n);
            double[] e1 = [1, 0, 0], e2 = [0, 1, 0], e3 = [0, 0, 1];
            if (Math.Sqrt(nx * nx + ny * ny) > 1e-9)
            {
                var up = Math.Sqrt(1 - nz * nz);
                e3 = [nx, ny, nz];
                e2 = [-nz * nx / up, -nz * ny / up, up];
                e1 = [e2[1] * e3[2] - e2[2] * e3[1], e2[2] * e3[0] - e2[0] * e3[2], e2[0] * e3[1] - e2[1] * e3[0]];
            }
            axes = Enumerable.Range(0, 9).Select(k => ((k % 3) switch { 0 => e1, 1 => e2, _ => e3 })[k / 3] + 0.0).ToArray();
            double Along(double[] e, (double X, double Y, double Z) q) => (q.X - p[0].X) * e[0] + (q.Y - p[0].Y) * e[1] + (q.Z - p[0].Z) * e[2];
            var shape = Polygon(p.Select(q => (Along(e1, q), Along(e2, q))).ToArray());
            SetDouble(record.Field("Area")!, Math.Abs(shape.Area));
            SetDouble(record.Field("Perimeter")!, shape.Perimeter);
            SetDouble(record.Field("X")!, p[0].X + shape.X * e1[0] + shape.Y * e2[0]);
            SetDouble(record.Field("Y")!, p[0].Y + shape.X * e1[1] + shape.Y * e2[1]);
            SetDouble(record.Field("Inertia")!, Math.Abs(shape.Polar));
        }
        else
        {
            double dx = p[1].X - p[0].X, dy = p[1].Y - p[0].Y, dz = p[1].Z - p[0].Z, length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            axes = LineAxes(dx / length, dy / length, dz / length, angle);
            SetDouble(record.Field("Length")!, length);
            SetDouble(record.Field("Angle")!, angle);
        }
        var table = record.Field("Axes")!;
        (table.Rows, table.Columns, table.Items) = (3, 3, axes.Select(Dbl).ToList());
        foreach (var j in ends)
            if (Connections(j) is var (types, numbers) && !Enumerable.Range(0, types.Items?.Count ?? 0).Any(k => types.Items![k].Number == type && numbers.Items![k].Number == at + 1))
                Connect(j, type, at + 1);
        Changed();
    }

    /// <summary>Takes a gauge off the joints it no longer stands on; a joint left with nothing connected stays, as a joint on its own.</summary>
    void LeaveJoints(Value gauge, int type, int number, List<Value> joints, List<Value> kept)
    {
        foreach (var v in gauge.Field("Joints")!.Items ?? [])
        {
            if (v.Number < 1 || v.Number > joints.Count || joints[(int)v.Number - 1] is not { } joint || kept.Contains(joint)) continue;
            if (Connections(joint).Types.Items is { Count: 1 } only && only[0].Number == type)
            {
                var (types, numbers) = Connections(joint);
                (types.Items, numbers.Items) = (null, null);
                joint.Items![JConnected].Number = 0;
                joint.Items[JUserJoint].Number = 1;
            }
            else DisconnectIfListed(joint, type, number);
        }
    }

    /// <summary>Deletes a strain gauge; the joints' lists follow the gauges after it to their new places.</summary>
    public void DeleteGauge(bool quad, string name)
    {
        var (listAt, type, _, _) = GaugeOf(quad);
        var list = Model.Section(ObjectsSection).Items![listAt];
        var at = list.Items?.FindIndex(g => g.Field("Name")?.Text == name) ?? -1;
        if (at < 0) throw new InvalidDataException($"The file has no strain gauge {name}.");
        var joints = List(ObjectsSection, JointList, "joints");
        LeaveJoints(list.Items![at], type, at + 1, joints, []);
        list.Items.RemoveAt(at);
        if (list.Items.Count == 0) list.Items = null;
        else
            foreach (var number in GaugesIn(Model, quad).Skip(at).SelectMany(g => g.Field("Joints")!.Items ?? []).Select(v => (int)v.Number).Where(n => n > 0 && n <= joints.Count).Distinct())
            {
                var (types, numbers) = Connections(joints[number - 1]);
                for (var k = 0; k < (types.Items?.Count ?? 0); k++) if (types.Items![k].Number == type && numbers.Items![k].Number > at + 1) numbers.Items[k].Number--;
            }
        Changed();
    }

    /// <summary>The file's gauge properties as the Engine's rows (PanelObjects.Tables).</summary>
    public static List<Dictionary<string, string>> GaugePropertyRows(ProgramModel file, bool quad)
    {
        var rows = new List<Dictionary<string, string>>();
        static string Word(string[] words, double number) => number >= 1 && number <= words.Length ? words[(int)number - 1] : number.ToString(CultureInfo.InvariantCulture);
        foreach (var p in file.Section(PropertiesSection).Field(quad ? "QuadGauges" : "LineGauges")?.Items ?? [])
        {
            if (p.Class != "Gauge" || p.Items is null) continue;
            var row = new Dictionary<string, string>(StringComparer.Ordinal) { ["Name"] = p.Field("Name")?.Text ?? "" };
            if (quad) row["Type"] = Word(QuadGaugeTypes, p.Field("Type")!.Number);
            row["Direction"] = Word(quad ? QuadGaugeDirections : GaugeDirections, p.Field("Direction")!.Number);
            row["Enable"] = p.Field("Enable")!.Number != 0 ? "Yes" : "No";
            foreach (var (keys, field) in new[] { (GaugePositive, "Positive"), (GaugeNegative, "Negative") })
                for (var k = 0; k < 3 && p.Field(field)?.Items is { Count: 3 } v; k++)
                    if (row["Enable"] == "Yes") row[keys[k]] = E2k.E2kText.Number(v[k].Double);
            var c = (int)p.Field("Colour")!.Number;
            row["Color"] = $"#{(c & 0xFF) << 16 | c & 0xFF00 | c >> 16 & 0xFF:x6}";
            if (p.Field("Notes")?.Text is { Length: > 0 } notes) row["Notes"] = notes;
            rows.Add(row);
        }
        return rows;
    }

    /// <summary>The file's strain gauges: name, story, points, property and angle.</summary>
    public static List<PanelObjects.Item> Gauges(ProgramModel file, bool quad)
    {
        var found = new List<PanelObjects.Item>();
        var joints = file.Section(ObjectsSection).Items is { Count: > 0 } lists ? lists[JointList].Items ?? [] : [];
        var stories = StoriesOf(file).Select(s => s.Field("Name")?.Text ?? "").ToList();
        var properties = GaugePropertyRows(file, quad);
        foreach (var g in GaugesIn(file, quad))
        {
            var at = (g.Field("Joints")!.Items ?? []).Where(v => v.Number > 0 && v.Number <= joints.Count).Select(v => joints[(int)v.Number - 1].Items!).Select(j => new[] { j[JX].Double, j[JY].Double, j[JZ].Double }).ToList();
            var (story, property) = ((int)g.Field("Story")!.Number, (int)g.Field("Property")!.Number);
            if (at.Count != (quad ? 4 : 2)) continue;
            found.Add(new PanelObjects.Item(g.Field("Name")?.Text ?? "", story >= 1 && story <= stories.Count ? stories[story - 1] : "", at,
                property >= 1 && property <= properties.Count ? properties[property - 1]["Name"] : "", g.Field("Angle")?.Double ?? 0));
        }
        return found;
    }
}
