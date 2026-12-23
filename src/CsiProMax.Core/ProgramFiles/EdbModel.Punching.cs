using System.Globalization;
using Kind = CsiProMax.ProgramFiles.RecordLayouts.Kind;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Punching shear overwrites read from an .edb as ETABS 23.2 writes them in its text file (the places are in
/// EdbEdits.Punching.cs, learnt from the punching-ultimate saves P0-P8, FS26 of FINALSAVES and U1 of pc-captures/tonight):
/// PUNCHINGSHEAROVERWRITES "5" "Story1" CHECK "Program Determined" LOCTYPE "Edge 1" PERIMETER "Auto" EFFDEPTH "Auto"
/// REINFTYPE "None", for each joint whose check, location, perimeter, effective depth or reinforcement is not the
/// default, as P1-P8 list only the point set; and the user perimeter's corners (P8). A value no save shows is written as
/// its number, so it never reads as another word. ETABS 20.0's PunchResult@1 is read the same way at its own places
/// (EdbEdits.PunchPlaces, Ehab's U2a-U2c); there only the values those saves show have their words. SAFE 20.1's
/// is read at the places of Ehab's SAFE saves (EdbEdits.SetSafe20Punching),
/// with ETABS's numbers for Stud Rails and Radial, which none of them shows. // ETABS itself
/// </summary>
public static partial class EdbModel
{
    internal static readonly string[] PunchingChecks = ["Program Determined", "No"];
    internal static readonly string[] PunchingLocations = ["Auto", "Interior", "Edge 1", "Edge 2", "Edge 3", "Edge 4", "Corner 1", "Corner 2", "Corner 3", "Corner 4"];
    internal static readonly string[] PunchingPerimeters = ["Auto", "User Perimeter", "User Size"];
    internal static readonly string[] PunchingReinforcements = ["None", "Rebar Ties", "Stud Rails"];
    internal static readonly string[] PunchingPatterns = ["Orthogonal", "Radial"];

    internal sealed partial class Writer
    {
        void PunchingOverwrites()
        {
            if (!program.StartsWith("ETABS", StringComparison.Ordinal) && !Safe20 && !Safe227) return; // ETABS itself: SAFE 23 keeps their punching record otherwise
            var general = new List<string[]>();
            var corners = new List<string[]>();
            var opened = new List<string[]>();
            foreach (var j in joints)
            {
                var f = j.Items!;
                if (f.Count <= 51 || f[49].Kind != Kind.Byte || f[51] is not { Class: "PunchResults", Format: 2 } results
                    || results.Items![34] is not { Class: "PunchResult", Format: 1 or 3 } result) continue;
                var at = EdbEdits.PunchPlaces(result.Format);
                // SAFE 20.1's PunchResult@1 has its location and perimeter type at ETABS 20.0's places, but it keeps the user
                // perimeter, the reinforcement and its spacing in PunchResults itself (EdbEdits.SetSafe20Punching, Ehab's saves).
                if ((Safe20 || Safe227) && results.Items.Count <= EdbEdits.Safe20PunchSpacing) continue;
                var (own, rebars) = Safe20 || Safe227 ? (results.Items[EdbEdits.Safe20PunchPerimeter], results.Items[EdbEdits.Safe20PunchOpenings]) : (result.Items![at.Perimeter], result.Items[at.Openings]);
                if (own is not { Class: "PunchPerimeter", Format: 1 } perimeter || rebars is not { Class: "PunchOpenings", Format: 1 } openings) continue;
                var r = result.Items!;
                var etabs20 = result.Format == 1 && !Safe20;
                long check = f[49].Number, location = r[at.Location].Number, perimeterType = r[at.PerimeterType].Number, depth = perimeter.Items![15].Number, reinf = openings.Items![EdbEdits.PunchReinforcement].Number, holes = openings.Items[0].Number;
                if (check == 0 && location == 0 && perimeterType == 0 && depth == 0 && reinf == 0 && holes == 0) continue;
                var (p, s) = Where(j);
                // ETABS 20.0: only the words its saves show (U2a-U2c); any other value as its number.
                string Say(string[] list, long n, params long[] shown) => etabs20 && !shown.Contains(n) ? n.ToString(CultureInfo.InvariantCulture) : Word(list, n);
                var words = new List<string> { "PUNCHINGSHEAROVERWRITES", Q(p), Q(s), "CHECK", Q(Say(PunchingChecks, check, 0)), "LOCTYPE", Q(Say(PunchingLocations, location, 0, 2)),
                    "PERIMETER", Q(Say(PunchingPerimeters, perimeterType, 0, 1)) };
                if (perimeterType == 2) words.AddRange(["USERXDIM", N(D(perimeter, 8)), "USERYDIM", N(D(perimeter, 9)), "USERANGLE", N(EdbEdits.PunchAngle(perimeter.Items))]);
                words.AddRange(["EFFDEPTH", Q(depth == 0 ? "Auto" : depth == 1 && !etabs20 ? "User" : depth.ToString(CultureInfo.InvariantCulture))]);
                if (depth == 1) words.AddRange(["USERDEPTH", N(EdbEdits.PunchDepth(perimeter.Items))]);
                words.AddRange(["REINFTYPE", Q(Say(PunchingReinforcements, reinf, 0, 2))]);
                if (reinf != 0)
                    words.AddRange(["REINFPAT", Q(Say(PunchingPatterns, openings.Items[EdbEdits.PunchPattern].Number, 0)), "REINFFY", N(D(openings, EdbEdits.PunchFy)), "REINFDIA", N(D(openings, EdbEdits.PunchDiameter)), "REINFSPCG", N(D(results, Safe20 || Safe227 ? EdbEdits.Safe20PunchSpacing : 42))]);
                general.Add([.. words]);
                // F6-opening of 2026-12-23: a rectangle's width, height and angle, or a circle, whose own diameter ETABS's .e2k
                // loses (it writes the empty WIDTH list, 0): it is said here as the WIDTH, so the Engine shows the true size.
                for (var k = 0; k < holes; k++)
                {
                    double V(int list) => openings.Items[list].Items is { } li && li.Count > k ? li[k].Double : 0;
                    var circle = openings.Items[1].Items is { } shapes && shapes.Count > k && shapes[k].Number == 1;
                    var hole = new List<string> { "PUNCHINGSHEAROPENINGS", Q(p), Q(s), "OPENNUM", (k + 1).ToString(CultureInfo.InvariantCulture), "SHAPE", Q(circle ? "Circle" : "Rectangle"),
                        "XOFFSET", N(V(2)), "YOFFSET", N(V(3)), "WIDTH", N(V(circle ? 7 : 4)) };
                    if (!circle) hole.AddRange(["HEIGHT", N(V(5)), "ANGLE", N(V(6))]);
                    opened.Add([.. hole]);
                }
                if (perimeterType != 1) continue;
                var pf = perimeter.Items;
                var n = (int)pf[0].Number;
                for (var k = 0; k < n; k++)
                {
                    // List 6 is the corner's radius and list 5 marks the segment from it as null (F6-radius of 2026-12-23).
                    // Lists 3, 4 and 7 hold zeros (P8, the form) or nothing (F6-radius, its table; ETABS 20.0's U2b); any
                    // other value there has no word yet.
                    var plain = new[] { 3, 4, 7 }.All(l => pf[l].Items is null or { Count: 0 } || pf[l].Items is { } li && li.Count > k && li[k].Double == 0);
                    var radius = pf[6].Items is { } round && round.Count > k ? round[k].Double : 0;
                    var isNull = pf[5].Items is { } nul && nul.Count > k && nul[k].Number != 0;
                    corners.Add(["PUNCHINGSHEARPERIMETER", Q(p), Q(s), "POINTNUM", (k + 1).ToString(CultureInfo.InvariantCulture), "X", N(pf[1].Items![k].Double), "Y", N(pf[2].Items![k].Double),
                        "RADIUS", plain ? N(radius) : "unknown", "ISNULL", Q(isNull ? "Yes" : "No")]);
                }
            }
            if (general.Count == 0) return;
            Heading("CONCRETE SLAB DESIGN PUNCHING OVERWRITES - GENERAL");
            foreach (var l in general) Line(l);
            if (corners.Count > 0) Heading("CONCRETE SLAB DESIGN PUNCHING OVERWRITES - USER PERIMETER");
            foreach (var l in corners) Line(l);
            if (opened.Count > 0) Heading("CONCRETE SLAB DESIGN PUNCHING OVERWRITES - USER OPENINGS");
            foreach (var l in opened) Line(l);
        }
    }
}
