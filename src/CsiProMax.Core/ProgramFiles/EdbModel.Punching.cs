using System.Globalization;
using Kind = CsiProMax.ProgramFiles.RecordLayouts.Kind;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Punching shear overwrites read from an .edb as ETABS 23.2 writes them in its text file (the places are in
/// EdbEdits.Punching.cs, learnt from the punching-ultimate saves P0-P8, FS26 of FINALSAVES and U1 of pc-captures/tonight):
/// PUNCHINGSHEAROVERWRITES "5" "Story1" CHECK "Program Determined" LOCTYPE "Edge 1" PERIMETER "Auto" EFFDEPTH "Auto"
/// REINFTYPE "None", for each joint whose check, location, perimeter, effective depth or reinforcement is not the
/// default, as P1-P8 list only the point set; and the user perimeter's corners (P8). A value no save shows is written as
/// its number, so it never reads as another word.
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
            if (!program.StartsWith("ETABS", StringComparison.Ordinal) && !Safe20) return; // ETABS itself: SAFE 22.7 and 23 keep their punching record otherwise
            var general = new List<string[]>();
            var corners = new List<string[]>();
            foreach (var j in joints)
            {
                var f = j.Items!;
                // SAFE 20.1 keeps a point's punching overwrite in PunchResult@1: its check in joint field 49 as ETABS does, its
                // location 5 bytes before the result's end (field 197 where ETABS 23.2's @3 has 270), and no perimeter or
                // reinforcement records (Ehab's punching-ow.FDB, SAFE 20.1's own View/Revise Slab Punching Check Overwrites:
                // joint 1 made Interior, field 197 from 0 to 1; issue 784, 2026-12-17).
                if (Safe20)
                {
                    if (f.Count <= 51 || f[49].Kind != Kind.Byte || f[51] is not { Class: "PunchResults", Format: 2 } r20
                        || r20.Items![34] is not { Class: "PunchResult", Format: 1, Items.Count: > 197 } result20) continue;
                    long check20 = f[49].Number, location20 = result20.Items[197].Number;
                    if (check20 == 0 && location20 == 0) continue;
                    var (p20, s20) = Where(j);
                    general.Add(["PUNCHINGSHEAROVERWRITES", Q(p20), Q(s20), "CHECK", Q(Word(PunchingChecks, check20)), "LOCTYPE", Q(Word(PunchingLocations, location20)),
                        "PERIMETER", Q("Auto"), "EFFDEPTH", Q("Auto"), "REINFTYPE", Q("None")]);
                    continue;
                }
                if (f.Count <= 51 || f[49].Kind != Kind.Byte || f[51] is not { Class: "PunchResults", Format: 2 } results
                    || results.Items![34] is not { Class: "PunchResult", Format: 3 } result
                    || result.Items![278] is not { Class: "PunchPerimeter", Format: 1 } perimeter || result.Items[279] is not { Class: "PunchOpenings", Format: 1 } openings) continue;
                var r = result.Items;
                long check = f[49].Number, location = r[270].Number, perimeterType = r[274].Number, depth = perimeter.Items![15].Number, reinf = openings.Items![11].Number;
                if (check == 0 && location == 0 && perimeterType == 0 && depth == 0 && reinf == 0) continue;
                var (p, s) = Where(j);
                var words = new List<string> { "PUNCHINGSHEAROVERWRITES", Q(p), Q(s), "CHECK", Q(Word(PunchingChecks, check)), "LOCTYPE", Q(Word(PunchingLocations, location)),
                    "PERIMETER", Q(Word(PunchingPerimeters, perimeterType)) };
                if (perimeterType == 2) words.AddRange(["USERXDIM", N(D(perimeter, 8)), "USERYDIM", N(D(perimeter, 9))]);
                words.AddRange(["EFFDEPTH", Q(depth == 0 ? "Auto" : depth == 1 ? "User" : depth.ToString(CultureInfo.InvariantCulture))]);
                if (depth == 1) words.AddRange(["USERDEPTH", N(BitConverter.ToDouble(perimeter.Items.Skip(16).Take(8).Select(b => (byte)b.Number).ToArray()))]);
                words.AddRange(["REINFTYPE", Q(Word(PunchingReinforcements, reinf))]);
                if (reinf != 0)
                    words.AddRange(["REINFPAT", Q(Word(PunchingPatterns, openings.Items[15].Number)), "REINFFY", N(D(openings, 19)), "REINFDIA", N(D(openings, 20)), "REINFSPCG", N(D(results, 42))]);
                general.Add([.. words]);
                if (perimeterType != 1) continue;
                var pf = perimeter.Items;
                var n = (int)pf[0].Number;
                for (var k = 0; k < n; k++)
                {
                    // P8: corners of radius 0 hold zeros in the five other lists; any other value has no word yet.
                    var plain = new[] { 3, 4, 6, 7 }.All(l => pf[l].Items is { } li && li.Count > k && li[k].Double == 0) && pf[5].Items is { } nul && nul.Count > k && nul[k].Number == 0;
                    corners.Add(["PUNCHINGSHEARPERIMETER", Q(p), Q(s), "POINTNUM", (k + 1).ToString(CultureInfo.InvariantCulture), "X", N(pf[1].Items![k].Double), "Y", N(pf[2].Items![k].Double),
                        "RADIUS", plain ? "0" : "unknown", "ISNULL", Q("No")]);
                }
            }
            if (general.Count == 0) return;
            Heading("CONCRETE SLAB DESIGN PUNCHING OVERWRITES - GENERAL");
            foreach (var l in general) Line(l);
            if (corners.Count == 0) return;
            Heading("CONCRETE SLAB DESIGN PUNCHING OVERWRITES - USER PERIMETER");
            foreach (var l in corners) Line(l);
        }
    }
}
