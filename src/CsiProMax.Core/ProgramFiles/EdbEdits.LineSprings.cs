namespace CsiProMax.ProgramFiles;

/// <summary>Line spring properties written into SAFE 20.1's own file (format 19.16), as SAFE 20.1 saved its own CPM-LS1
/// (Ehab's one-change saves, branch ehab/safe20-own-saves, safe/saves/safe20/line-spring.FDB, 2026-12-14; he handed the
/// line springs to us on issue 784).</summary>
public sealed partial class EdbEdits
{
<<<<<<< HEAD
    /// <summary>The field of a SAFE 20.1 line spring (LineSpringProperty format 3) that held U3 in SAFE 20.1's own save.</summary>
    const int LineSpringU3 = 10;

    /// <summary>
    /// Adds a line spring property with a U3 stiffness per unit length and nothing else, as SAFE 20.1 saved
    /// SetLineSpringProp("CPM-LS1", U1 0, U2 0, U3 5710, R1 0, linear, colour -1): format 3 in section 2's eighth list,
    /// the colour -1 as SAFE kept it, U3 in field 10 and the values SAFE 20.1 gave the rest. That save holds only U3, so
    /// U1, U2 and R1 (which fields they take is not shown) and any other file than SAFE 20.1's are refused by name.
    /// </summary>
    public void AddLineSpring(string name, double u1, double u2, double u3, double r1)
    {
        if (!IsSafe20) throw Refused($"line spring {name}: line springs are written only into SAFE 20.1's own file yet");
        if (u1 != 0 || u2 != 0 || r1 != 0) throw Refused($"line spring {name} with U1, U2 or R1 (SAFE 20.1's own save shows U3 only)");
=======
    /// <summary>The fields of a SAFE 20.1 line spring (LineSpringProperty format 3) that hold U1, U2, U3 and R1 in SAFE
    /// 20.1's own saves (CPM-LS1 U3 5710; CPM-LS2 1001, 2002, 5710, 3003 in line-spring2.FDB, Ehab 2026-12-14).</summary>
    const int LineSpringU1 = 8;

    /// <summary>
    /// Adds a linear line spring property with U1, U2, U3 (per unit length) and R1, as SAFE 20.1 saved
    /// SetLineSpringProp("CPM-LS1", 0, 0, 5710, 0) and ("CPM-LS2", 1001, 2002, 5710, 3003), linear, colour -1: format 3
    /// in section 2's eighth list, the colour -1 as SAFE kept it, the four in fields 8 to 11 and the values SAFE 20.1 gave
    /// the rest. Any other file than SAFE 20.1's is refused by name.
    /// </summary>
    public void AddLineSpring(string name, double u1, double u2, double u3, double r1)
    {
        if (!IsSafe20 && !EtabsLineSprings) throw Refused($"line spring {name}: line springs are written only into SAFE 20.1's and ETABS 23.2's own files yet"); // ETABS itself
>>>>>>> origin/main
        var field = Model.Section(PropertiesSection).Field("Unknown8") ?? throw NoTemplate("the line spring list");
        var list = field.Items ??= [];
        if (list.Any(p => p.Field("Name")?.Text == name)) throw Refused($"a second line spring named {name}");
        if (list.Any(p => p.Class != "LineSpringProperty" || p.Format != 3)) throw Refused("a line spring list holding records of another format");
        var spring = Blank("LineSpringProperty", 3);
        var f = spring.Items!;
        SetText(f[0], name);
        SetText(f[1], Guid.NewGuid().ToString("D"));
        f[3].Number = -1;
        f[5].Number = 1;
        f[12].Number = 1;
<<<<<<< HEAD
        SetDouble(f[LineSpringU3], u3);
=======
        SetDouble(f[LineSpringU1], u1); SetDouble(f[LineSpringU1 + 1], u2); SetDouble(f[LineSpringU1 + 2], u3); SetDouble(f[LineSpringU1 + 3], r1);
>>>>>>> origin/main
        SetDoubles(f, (14, 1), (15, 1), (17, 1), (18, 1), (19, 1), (20, 1));
        list.Add(spring);
        Changed();
    }
}
