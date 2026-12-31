namespace CsiProMax.ProgramFiles;

/// <summary>
/// A solid's gravity, surface pressure and pore pressure loads, as SAP2000 26.3 saved them (form saves of 2026-12-31, "16-solid": solid Q-2 in DEAD, gravity 0.1, 0.2 and -0.3
/// and 1.5 on face 6; the pore pressure from CSI's own example 4-004). Until then a file with a solid gravity load did not open in the Engine: the list was
/// taken for four unused bytes. Their records are an area's, with the solid's place. The temperature and strain loads are from CK-all.sdb (2026-12-31), whose file did not
/// open either: a frame's strain load and temperature load, with the solid's place.
/// </summary>
public sealed partial class SdbEdits
{
    /// <summary>The solids' load lists: SAP2000's table, the list, the field that holds the solid's place and the one that holds the pattern's.</summary>
    internal static readonly (string Table, string List, string Solid, string Pattern, string What)[] SolidLoadLists =
    [
        ("SOLID LOADS - GRAVITY", "SolidGravityLoads", "Frame", "Pattern", "gravity load"), ("SOLID LOADS - SURFACE PRESSURE", "SolidPressureLoads", "Area", "LoadPattern", "surface pressure"),
        ("SOLID LOADS - PORE PRESSURE", "SolidPorePressureLoads", "Object", "LoadPattern", "pore pressure"),
        ("SOLID LOADS - TEMPERATURE", "SolidTemperatureLoads", "Frame", "", "temperature load"), ("SOLID LOADS - STRAIN", "SolidStrainLoads", "Frame", "Pattern", "strain load"),
    ];

    /// <summary>A solid's strains by their number from 1, in SAP2000's words. CK-all showed the first.</summary>
    internal static readonly string[] SolidStrains = ["Strain11", "Strain22", "Strain33", "Strain12", "Strain13", "Strain23"];

    /// <summary>The place of a solid load's pattern; a temperature load has it in its third field, without a name.</summary>
    internal static Value SolidLoadPattern(Value load, string field) => field.Length > 0 ? load.Field(field)! : load.Items![2];

    /// <summary>A solid's loads of one kind, all of them: the ones it had are taken out and these go after the last of the list.</summary>
    public void SetSolidLoads(string solid, string table, IReadOnlyList<IReadOnlyDictionary<string, string>> rows)
    {
        Unlocked();
        var kind = Array.Find(SolidLoadLists, k => k.Table == table);
        if (kind.List is null) throw Refused($"solid {solid}: {table}");
        var holder = root.Field(kind.List) ?? throw NoTemplate($"a solid's {kind.What}s");
        var solids = List("Solids");
        var place = solids.IndexOf(Find(solids, 0, solid, "solid", "S_SOLIDOBJECTS", 3)) + 1;
        var kept = (holder.Items ?? []).Where(l => l.Field(kind.Solid)!.Number != place).ToList();
        foreach (var row in rows)
        {
            string S(string k) => row.GetValueOrDefault(k) ?? "";
            double D(string k) => E2k.E2kText.TryNumber(S(k), out var v) ? v : S(k).Length == 0 ? 0 : throw Refused($"solid {solid}: {k} {S(k)}, which is not a number");
            var r = Blank(kind.List switch { "SolidGravityLoads" => "TYGLoad", "SolidPressureLoads" => "TYSPLoad", "SolidTemperatureLoads" => "TYTLoad", "SolidStrainLoads" => "TYFSLoad", _ => "TYPPLoad" }, 1);
            r.Items![0].Number = 1;
            r.Field(kind.Solid)!.Number = place;
            SolidLoadPattern(r, kind.Pattern).Number = PatternPlace1(S("LoadPat"));
            if (kind.List == "SolidGravityLoads")
            {
                r.Field("CoordSys")!.Number = LoadSystem(4, S("CoordSys").Length > 0 ? S("CoordSys") : "GLOBAL");
                foreach (var k in new[] { "X", "Y", "Z" }) SetDouble(r.Field(k)!, D("Multiplier" + k));
            }
            else if (kind.List == "SolidTemperatureLoads")
            {
                SetDouble(r.Items[5], D("Temp"));
                SetBytes(r.Items[6], 0, BitConverter.GetBytes(JointPatternPlace(S("JtPattern"))));
            }
            else if (kind.List == "SolidStrainLoads")
            {
                r.Field("Component")!.Number = Array.IndexOf(SolidStrains, S("Component")) is >= 0 and var which ? which + 1 : throw Refused($"solid {solid}: a strain load of component {S("Component")}");
                SetDouble(r.Field("Value")!, D("Strain"));
                r.Field("JtPattern")!.Number = JointPatternPlace(S("JtPattern"));
            }
            else
            {
                if (kind.List == "SolidPressureLoads") r.Field("Face")!.Number = D("Face") is >= 1 and <= 6 and var face && face == Math.Floor(face) ? (long)face : throw Refused($"solid {solid}: a pressure on face {S("Face")}, where a solid has faces 1 to 6");
                SetDouble(r.Field("Pressure")!, D("Pressure"));
                r.Field("JointPattern")!.Number = S("JtPattern") is "" or "None" ? 0 : List("JointPatterns").FindIndex(p => p.Field("Name")?.Text == S("JtPattern")) is >= 0 and var at ? at + 1 : throw new InvalidDataException($"The model has no joint pattern {S("JtPattern")}.");
            }
            kept.Add(r);
        }
        Fill(holder, kept);
    }

    /// <summary>After a solid went: its loads with it, and the later solids' one place down.</summary>
    void SolidLoadsAfter(int place)
    {
        foreach (var kind in SolidLoadLists)
        {
            if (root.Field(kind.List) is not { Items.Count: > 0 } holder) continue;
            var kept = holder.Items.Where(l => l.Field(kind.Solid)!.Number != place).ToList();
            foreach (var l in kept) if (l.Field(kind.Solid)! is var at && at.Number > place) at.Number--;
            Fill(holder, kept);
        }
    }
}
