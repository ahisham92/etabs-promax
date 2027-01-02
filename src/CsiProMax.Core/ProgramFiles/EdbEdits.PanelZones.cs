using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>The places of a PanelZoneProperty@7, from ETABS 23.2's own saves of seven of them (forms-054, 2027-01-02): what it joins,
    /// where its axes come from (1 the column, 2 the user's angle and axial direction), its source, the doubler plate, the two
    /// springs, the link property, the acceptance with its six values, the end offsets, the active directions and the axial load ratio.</summary>
    internal const int PzConnect = 3, PzAxis = 4, PzAngle = 5, PzAxial = 6, PzSource = 9, PzDoubler = 10, PzSpring = 11, PzLink = 13, PzAccept = 17, PzAcceptBy = 18, PzLevels = 19, PzRigid = 25, PzActive = 26, PzAxialRatio = 27, PzUser = 28;

    internal static readonly string[] PzConnects = ["", "Beam-Column", "Beam-Brace", "Brace-Column"], PzDirections = ["", "Major", "Minor", "Both"],
        PzSources = ["", "", "Column", "Spring", "Link", "ASCE 41-17", "User"], PzAccepts = ["None", "User", "Auto", "From Link"];

    List<Value> PanelZoneList() => (Model.Section(PropertiesSection).Field("PanelZones") ?? throw NoTemplate("the panel zone property list")).Items ??= [];

    /// <summary>Adds a panel zone property, or gives the one of its name these values: every value the form does not give is ETABS's own default.</summary>
    public void SetPanelZone(string name, IReadOnlyDictionary<string, string> row, IReadOnlyList<Dictionary<string, string>>? nonlinear = null)
    {
        string V(string k) => row.GetValueOrDefault(k) ?? "";
        double D(string k) => CsiProMax.E2k.E2kText.TryNumber(V(k), out var x) ? x : 0;
        int Word(string[] words, string k, int or) => V(k).Length == 0 ? or : Array.FindIndex(words, w => w.Length > 0 && w.Equals(V(k), StringComparison.OrdinalIgnoreCase)) is var at and >= 0 ? at : throw Refused($"panel zone {name} with {k} {V(k)}");
        var list = PanelZoneList();
        var at = list.FindIndex(z => z.Field("Name")?.Text == name);
        var zone = at >= 0 ? list[at] : Fresh(list.LastOrDefault(z => Is(z, "PanelZoneProperty", 7)) ?? SeedRecord("PanelZoneProperty@7", "PZONE"));
        if (!Is(zone, "PanelZoneProperty", 7)) throw NoTemplate("a panel zone property of format 7");
        var f = zone.Items!;
        // A new one begins with no curve of the one it is a copy of.
        if (at < 0 && f[PzSource].Number == 6 && SeedRecord("PanelZoneProperty@7", "PZONE").Items is { } blank) for (var k = PzUser; k < PzUser + 6; k++) f[k] = blank[k];
        var (source, link) = (Word(PzSources, "Source", 2), V("Source") == "Link");
        SetText(zone.Field("Name")!, name);
        SetText(zone.Field("Notes")!, V("Notes"));
        var user = link && V("AxisSource").StartsWith("User", StringComparison.OrdinalIgnoreCase);
        f[PzConnect].Number = link ? Word(PzConnects, "Connect", 1) : 1;
        f[PzAxis].Number = user ? 2 : 1;
        SetDouble(f[PzAngle], user ? D("Axis2Angle") : 0);
        f[PzAxial].Number = user ? AxialCode(V("AxialDir").Length > 0 ? V("AxialDir") : "+Z") : 3;
        f[PzSource].Number = source;
        SetDouble(f[PzDoubler], D("DblPlThick"));
        SetDouble(f[PzSpring], V("Source") == "Spring" ? D("SpringMajor") : 0);
        SetDouble(f[PzSpring + 1], V("Source") == "Spring" ? D("SpringMinor") : 0);
        f[PzLink].Number = link ? PropertyList("Links", "the link property list").FindIndex(l => l.Field("Name")?.Text == V("LinkProp")) is var place and >= 0 ? place + 1 : throw new InvalidDataException($"The model has no link property {V("LinkProp")}.") : 0;
        var accept = Word(PzAccepts, "AcceptType", 0);
        f[PzAccept].Number = accept;
        var levels = V("UserAccType") == "Moment" ? PanelZoneDefs.Moments : PanelZoneDefs.Rotations;
        f[PzAcceptBy].Number = accept == 1 && V("UserAccType") == "Moment" ? 1 : 2;
        for (var k = 0; k < levels.Length; k++) SetDouble(f[PzLevels + k], accept == 1 ? D(levels[k].Field) : 1);
        f[PzRigid].Number = V("OffsetRigid").Equals("No", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
        f[PzActive].Number = Word(PzDirections, "ActiveDir", 1);
        SetDouble(f[PzAxialRatio], V("AxLoadRatio").Length > 0 ? D("AxLoadRatio") : 0.2);
        // The user's own data, three fields a direction: 1 linear or 2 nonlinear, the linear stiffness, the curve as a hinge keeps it.
        foreach (var (side, first) in new[] { ("Major", PzUser), ("Minor", PzUser + 3) })
        {
            var rows = (nonlinear ?? []).Where(r => r.GetValueOrDefault("Direction") == side).ToList();
            if (source != 6 || rows.Count == 0) continue;
            var linear = rows[0].GetValueOrDefault("Type") is null or "" or "Linear";
            f[first].Number = linear ? 1 : 2;
            if (linear) { if (CsiProMax.E2k.E2kText.TryNumber(rows[0].GetValueOrDefault("LinearStiff") ?? "", out var k)) SetDouble(f[first + 1], k); }
            else FillHingeCurve(f[first + 2], name, PanelZoneDefs.Curve(name, rows, out var why) ?? throw Refused($"panel zone {name}: {why}"));
        }
        if (at < 0) list.Add(zone);
        Changed();
    }

    static long AxialCode(string axis) => (axis[0] == '-' ? -1 : 1) * ("XYZ".IndexOf(axis[^1]) + 1);

    /// <summary>A panel zone property taken out: no joint may have it, and the places of the ones after it come down by one.</summary>
    public void DeletePanelZone(string name)
    {
        var list = PanelZoneList();
        var at = list.FindIndex(z => z.Field("Name")?.Text == name) + 1;
        if (at == 0) throw new InvalidDataException($"The model has no panel zone property {name}.");
        var joints = List(ObjectsSection, JointList, "joints").Where(j => j.Items is { Count: > JPanelZone }).Select(j => j.Items![JPanelZone]).ToList();
        if (joints.Any(j => j.Number == at)) throw Refused($"deleting panel zone property {name}, which a joint has");
        list.RemoveAt(at - 1);
        foreach (var j in joints) if (j.Number > at) j.Number--;
        Changed();
    }

    /// <summary>A panel zone property's form row as its record holds it; null for a source whose words are not known.</summary>
    internal static Dictionary<string, string>? PanelZoneRow(Value zone, Func<long, string> link, Func<double, string> n)
    {
        if (zone is not { Class: "PanelZoneProperty", Format: 7, Items: { } f }) return null;
        static string At(string[] words, long i) => i >= 0 && i < words.Length ? words[i] : "";
        var source = At(PzSources, f[PzSource].Number);
        if (source.Length == 0) return null;
        var row = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Source"] = source, ["ActiveDir"] = At(PzDirections, f[PzActive].Number), ["OffsetRigid"] = f[PzRigid].Number != 0 ? "Yes" : "No", ["Notes"] = zone.Field("Notes")?.Text ?? "",
            ["DblPlThick"] = n(f[PzDoubler].Double), ["AxLoadRatio"] = n(f[PzAxialRatio].Double), ["SpringMajor"] = n(f[PzSpring].Double), ["SpringMinor"] = n(f[PzSpring + 1].Double), ["AcceptType"] = At(PzAccepts, f[PzAccept].Number),
        };
        if (source == "Link")
        {
            (row["LinkProp"], row["Connect"]) = (link(f[PzLink].Number), At(PzConnects, f[PzConnect].Number));
            if (f[PzAxis].Number == 2 && Math.Abs(f[PzAxial].Number) is >= 1 and <= 3 and var axis)
                (row["AxisSource"], row["Axis2Angle"], row["AxialDir"]) = ("User Angle", n(f[PzAngle].Double), (f[PzAxial].Number < 0 ? "-" : "+") + "XYZ"[(int)axis - 1]);
        }
        if (row["AcceptType"] == "User")
        {
            var levels = f[PzAcceptBy].Number == 1 ? PanelZoneDefs.Moments : PanelZoneDefs.Rotations;
            row["UserAccType"] = f[PzAcceptBy].Number == 1 ? "Moment" : "Rotation";
            for (var k = 0; k < levels.Length; k++) row[levels[k].Field] = n(f[PzLevels + k].Double);
        }
        return row;
    }

    /// <summary>The rows of a panel zone's user nonlinear data, of the directions it has active.</summary>
    internal static List<Dictionary<string, string>> PanelZoneNonlinear(Value zone, Func<double, string> n)
    {
        var rows = new List<Dictionary<string, string>>();
        var f = zone.Items!;
        if (f[PzSource].Number != 6) return rows;
        foreach (var (side, first, active) in new[] { ("Major", PzUser, 1), ("Minor", PzUser + 3, 2) })
        {
            if (f[PzActive].Number is var on && on != 3 && on != active) continue;
            if (f[first].Number != 2) { rows.Add(new() { ["Direction"] = side, ["Type"] = "Linear", ["LinearStiff"] = n(f[first + 1].Double) }); continue; }
            var c = f[first + 2];
            var h = c.Field("Hysteresis")!.Items!;
            var curve = c.Field("Curves")!.Items![0];
            var general = new Dictionary<string, string>
            {
                ["Direction"] = side, ["Type"] = "Nonlinear", ["AddBC"] = c.Items![0].Number != 0 ? "Yes" : "No", ["AddCD"] = c.Items[1].Number != 0 ? "Yes" : "No",
                ["UseYldForce"] = c.Items[4].Number != 0 ? "Yes" : "No", ["UseYldDispl"] = c.Items[5].Number != 0 ? "Yes" : "No", ["FDPosForSF"] = n(c.Items[6].Double), ["FDPosDispSF"] = n(c.Items[7].Double),
                ["BeyondE"] = h[5].Number == 1 ? "Extrapolated" : "Drops to Zero", ["HysType"] = HingeHysteresisTypes[System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(h[11].Bytes.AsSpan(4))],
            };
            string[] pivot = ["PivotAlpha1", "PivotAlpha2", "PivotBeta1", "PivotBeta2", "PivotEta"], brb = ["BRBTensHF", "BRBTensMPD", "BRBTensAPD", "BRBTensPro"], degrading = ["DegTensf0", "DegTensf1", "DegTensf2", "DegTensx1", "DegTensx2", "DegTensADWF"];
            for (var i = 0; i < pivot.Length; i++) general[pivot[i]] = n(h[12 + i].Double);
            for (var i = 0; i < brb.Length; i++) general[brb[i]] = n(h[17].Items![i].Double);
            for (var i = 0; i < degrading.Length; i++) general[degrading[i]] = n(h[20].Items![i].Double);
            (general["ConcreteFact"], general["DegStiff"], general["DegLargeSml"]) = (n(h[19].Double), n(h[22].Double), n(h[23].Double));
            foreach (var (point, at) in new[] { ("B", 7), ("BC", 8), ("C", 9), ("CD", 10), ("D", 11), ("E", 12) })
            {
                var row = point == "B" ? general : new() { ["Direction"] = side };
                (row["Point"], row["Force"], row["Displ"]) = (point, n(curve.Field("Force")!.Items![at].Double), n(curve.Field("Displacement")!.Items![at].Double));
                rows.Add(row);
            }
        }
        return rows;
    }
}
