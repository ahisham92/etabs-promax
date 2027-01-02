using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CsiProMax.Model;

/// <summary>
/// A model's numbers in another set of units (Ahmed 2026-11-27: a units change shows every form, table and result in the
/// new units, as ETABS, SAP2000 and SAFE do, and the model is saved in its own units). Each value is scaled by its
/// kind: a length, a force, a stress, a unit weight, a load per length or per area, an area, a moment of inertia, a
/// temperature change. A number whose kind is not known here is left as it is, so converting there and back always
/// gives the model that was there (to 15 significant digits for the converted ones).
/// </summary>
public static partial class ModelUnits
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>A kind of value: the powers of force, length and temperature in it ("F/L2" is force 1, length -2).</summary>
    public readonly record struct Dim(int F, int L, int T = 0)
    {
        public static readonly Dim None = new(0, 0), Len = new(0, 1), Area = new(0, 2), Vol = new(0, 3), Inertia = new(0, 4), Force = new(1, 0),
            PerLen = new(1, -1), Stress = new(1, -2), UnitWeight = new(1, -3), Moment = new(1, 1), MassPerVol = new(1, -4), MassPerLen = new(1, -2),
            MassPerArea = new(1, -3), Mass = new(1, -1), Temp = new(0, 0, 1), PerTemp = new(0, 0, -1), PerLength = new(0, -1),
            TempGradient = new(0, -1, 1); // a temperature change through the depth, per length
        public bool IsNone => F == 0 && L == 0 && T == 0;
    }

    /// <summary>A force unit in kN.</summary>
    public static double? ForceKn(string force) => force.Trim().ToLowerInvariant() switch
    {
        "kn" => 1, "n" => 0.001, "kip" => 4.4482216152605, "lb" => 0.0044482216152605, "kgf" => 0.00980665, "tonf" or "ton" => 9.80665, _ => null,
    };

    /// <summary>A length unit in m.</summary>
    public static double? LengthM(string length) => length.Trim().ToLowerInvariant() switch
    {
        "m" => 1, "mm" => 0.001, "cm" => 0.01, "in" => 0.0254, "ft" => 0.3048, "micron" => 1e-6, _ => null,
    };

    /// <summary>A temperature change unit in degrees C.</summary>
    public static double TempC(string temperature) => temperature.Trim().StartsWith('F') || temperature.Trim().StartsWith('f') ? 5.0 / 9.0 : 1;

    /// <summary>Whether CSI ProMax knows both units of a set.</summary>
    public static bool Known(Units u) => ForceKn(u.Force) is not null && LengthM(u.Length) is not null;

    /// <summary>What one of a kind in units <paramref name="from"/> is in units <paramref name="to"/>.</summary>
    public static double Factor(Dim d, Units from, Units to) =>
        Math.Pow(ForceKn(from.Force)!.Value / ForceKn(to.Force)!.Value, d.F) *
        Math.Pow(LengthM(from.Length)!.Value / LengthM(to.Length)!.Value, d.L) *
        Math.Pow(TempC(from.Temperature) / TempC(to.Temperature), d.T);

    /// <summary>The same units (case aside).</summary>
    public static bool Same(Units a, Units b) =>
        a.Force.Equals(b.Force, StringComparison.OrdinalIgnoreCase) && a.Length.Equals(b.Length, StringComparison.OrdinalIgnoreCase) &&
        TempC(a.Temperature) == TempC(b.Temperature);

    /// <summary>A value rounded to 15 significant digits, so converting there and back gives the number typed.</summary>
    public static double Round(double v)
    {
        if (v == 0 || double.IsNaN(v) || double.IsInfinity(v)) return v;
        return double.Parse(v.ToString("G15", Inv), Inv);
    }

    // A converted number as text: rounded to 15 digits when that leaves a short number (a value coming back to its own
    // units, 0.006349999999999999 m is 0.00635), else every digit, so that going on to other units and back loses
    // nothing (0.00635 m is 0.020833333333333332 ft, and 0.0208333333333333 would come back as 0.00634999999999999).
    private static string Text(double v)
    {
        if (v == 0) return "0";
        var short15 = v.ToString("G15", Inv);
        var digits = short15.Split('E')[0].Count(char.IsDigit) - short15.Split('E')[0].TakeWhile(c => c is '0' or '.' or '-').Count(char.IsDigit);
        return digits <= 12 ? short15 : v.ToString("R", Inv);
    }

    // The .e2k keywords by kind, as ETABS writes them (materials, sections, slabs, decks, tendons, rebar, design
    // preferences, analysis options, assignments).
    private static readonly Dictionary<string, Dim> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        // lengths
        ["D"] = Dim.Len, ["B"] = Dim.Len, ["TF"] = Dim.Len, ["TW"] = Dim.Len, ["TFB"] = Dim.Len, ["TWB"] = Dim.Len, ["T3"] = Dim.Len, ["T2"] = Dim.Len,
        ["DIS"] = Dim.Len, ["BBOTTOM"] = Dim.Len, ["TFBOTTOM"] = Dim.Len, ["RADIUS"] = Dim.Len, ["FILLETRADIUS"] = Dim.Len, ["LIPDEPTH"] = Dim.Len,
        ["R33"] = Dim.Len, ["R22"] = Dim.Len, ["COVER"] = Dim.Len, ["COVERTOP"] = Dim.Len, ["COVERBOTTOM"] = Dim.Len, ["COVERBOT"] = Dim.Len,
        ["CONFINEBARSPACING"] = Dim.Len, ["SLABTHICKNESS"] = Dim.Len, ["WALLTHICKNESS"] = Dim.Len, ["DECKSLABDEPTH"] = Dim.Len, ["DECKRIBDEPTH"] = Dim.Len,
        ["DECKRIBWIDTHTOP"] = Dim.Len, ["DECKRIBWIDTHBOTTOM"] = Dim.Len, ["DECKRIBSPACING"] = Dim.Len, ["DECKSHEARTHICKNESS"] = Dim.Len,
        ["SLABRIBWIDTHTOP"] = Dim.Len, ["SLABRIBWIDTHBOTTOM"] = Dim.Len, ["SLABRIBSPACING"] = Dim.Len, ["SLABRIBSPACING1"] = Dim.Len, ["SLABRIBSPACING2"] = Dim.Len, ["SLABRIBSPACINGDIR1"] = Dim.Len, ["SLABRIBSPACINGDIR2"] = Dim.Len, ["OVERALLDEPTH"] = Dim.Len,
        ["WALLLENGTH"] = Dim.Len, ["TOTALTHICK"] = Dim.Len, ["PLATETHICK"] = Dim.Len, ["FLANGEPLATETHICK"] = Dim.Len, ["TIEBARDIAMETER"] = Dim.Len, ["TIEBARSPACING"] = Dim.Len,
        ["SHEARSTUDDIAM"] = Dim.Len, ["SHEARSTUDHEIGHT"] = Dim.Len, ["MEMBRANETHICKNESS"] = Dim.Len, ["BENDINGTHICKNESS"] = Dim.Len, ["DIA"] = Dim.Len,
        ["ANCHORSLIP"] = Dim.Len, ["LENGTHOFFI"] = Dim.Len, ["LENGTHOFFJ"] = Dim.Len, ["MAXSTASPC"] = Dim.Len, ["NPCLEARLENGTH"] = Dim.Len, ["PZDOUBLER"] = Dim.Len, ["PZKMAJOR"] = Dim.Moment, ["PZKMINOR"] = Dim.Moment,
        ["PZUSERMAJORNLLINEARSTIFFNESS"] = Dim.Moment, ["PZUSERMINORNLLINEARSTIFFNESS"] = Dim.Moment, ["PZUSERMAJORMOMENTSF"] = Dim.Moment, ["PZUSERMINORMOMENTSF"] = Dim.Moment,
        ["IOMOMENTMAJOR"] = Dim.Moment, ["LSMOMENTMAJOR"] = Dim.Moment, ["CPMOMENTMAJOR"] = Dim.Moment, ["IOMOMENTMINOR"] = Dim.Moment, ["LSMOMENTMINOR"] = Dim.Moment, ["CPMOMENTMINOR"] = Dim.Moment,
        ["FLOORMESHMAXSIZE"] = Dim.Len,
        ["WALLMESHMAXSIZE"] = Dim.Len, ["MERGETOL"] = Dim.Len, ["MINLONGSPACING"] = Dim.Len, ["MAXLONGSPACING"] = Dim.Len, ["MINTRANSSPACING"] = Dim.Len,
        ["MINDEPTHFORCAMBER"] = Dim.Len, ["MINWEBTHICKFORCAMBER"] = Dim.Len, ["MINSPANFORCAMBER"] = Dim.Len, ["CAMBERIGNORE"] = Dim.Len,
        ["CAMBERABSMAX"] = Dim.Len, ["CAMBERINTERVAL"] = Dim.Len, ["PTCGSTOP"] = Dim.Len, ["PTCGSBOTEXT"] = Dim.Len, ["PTCGSBOTINT"] = Dim.Len,
        ["EFFDEPTH"] = Dim.Len, ["REINFSPCG"] = Dim.Len, ["REINFDIA"] = Dim.Len, ["WALEFT"] = Dim.Len, ["WARIGHT"] = Dim.Len, ["WBLEFT"] = Dim.Len,
        ["WBRIGHT"] = Dim.Len, ["DIST"] = Dim.Len, ["DSTART"] = Dim.Len, ["DEND"] = Dim.Len, ["ABSDIST"] = Dim.Len, ["OFFSETX"] = Dim.Len,
        ["OFFSETY"] = Dim.Len, ["OFFSETZ"] = Dim.Len, ["DEPTH"] = Dim.Len, ["WIDTH"] = Dim.Len, ["THICKNESS"] = Dim.Len,
        // areas and section properties
        ["AREA"] = Dim.Area, ["AS2"] = Dim.Area, ["AS3"] = Dim.Area, ["LONGBARAREA"] = Dim.Area, ["CONFINEBARAREA"] = Dim.Area, ["STRANDAREA"] = Dim.Area,
        ["ATI"] = Dim.Area, ["ABI"] = Dim.Area, ["ATJ"] = Dim.Area, ["ABJ"] = Dim.Area, ["I33"] = Dim.Inertia, ["I22"] = Dim.Inertia, ["I23"] = Dim.Inertia,
        ["J"] = Dim.Inertia, ["S33"] = Dim.Vol, ["S22"] = Dim.Vol, ["Z33"] = Dim.Vol, ["Z22"] = Dim.Vol,
        // stresses and moduli
        ["E"] = Dim.Stress, ["G"] = Dim.Stress, ["E1"] = Dim.Stress, ["E2"] = Dim.Stress, ["E3"] = Dim.Stress, ["G12"] = Dim.Stress, ["G13"] = Dim.Stress,
        ["G23"] = Dim.Stress, ["FC"] = Dim.Stress, ["FY"] = Dim.Stress, ["FU"] = Dim.Stress, ["FYE"] = Dim.Stress, ["FUE"] = Dim.Stress,
        ["SHEARSTUDFU"] = Dim.Stress, ["JACKSTRESS"] = Dim.Stress, ["REINFFY"] = Dim.Stress, ["LOSSFIXEDST"] = Dim.Stress, ["LOSSFIXEDLT"] = Dim.Stress,
        ["ELASTICSHORT"] = Dim.Stress, ["CREEPSTRESS"] = Dim.Stress, ["SHRINKSTRESS"] = Dim.Stress, ["STEELRELAX"] = Dim.Stress,
        // weights, masses, temperature
        ["WEIGHTPERVOLUME"] = Dim.UnitWeight, ["MASSPERVOLUME"] = Dim.MassPerVol, ["DECKUNITWEIGHT"] = Dim.Stress, ["WOBBLECOEFF"] = Dim.PerLength,
        ["A"] = Dim.PerTemp, ["A1"] = Dim.PerTemp, ["A2"] = Dim.PerTemp, ["A3"] = Dim.PerTemp,
    };

    // The keywords whose kind depends on the line: a frame load's FVAL is per length, an area load's per area.
    private static readonly HashSet<string> NotInDefinitions = new(StringComparer.OrdinalIgnoreCase) { "DIST", "DSTART", "DEND", "ABSDIST", "DEPTH", "WIDTH", "THICKNESS" };

    // The program's table fields by kind (definition, assignment and kept tables), by their names in ETABS 23, SAP2000
    // 26 and SAFE. Only names that mean one kind of value in every table are here.
    private static readonly Dictionary<string, Dim> Fields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Depth"] = Dim.Len, ["Width"] = Dim.Len, ["Thickness"] = Dim.Len, ["t1"] = Dim.Len, ["t2"] = Dim.Len, ["t3"] = Dim.Len, ["tf"] = Dim.Len, ["tw"] = Dim.Len,
        ["tfb"] = Dim.Len, ["twb"] = Dim.Len, ["t2b"] = Dim.Len, ["Ordinate"] = Dim.Len, ["Elevation"] = Dim.Len, ["Height"] = Dim.Len, ["BSElev"] = Dim.Len,
        ["XOrdinate"] = Dim.Len, ["YOrdinate"] = Dim.Len, ["ZOrdinate"] = Dim.Len, ["GlobalX"] = Dim.Len, ["GlobalY"] = Dim.Len, ["GlobalZ"] = Dim.Len,
        ["LocX"] = Dim.Len, ["LocY"] = Dim.Len, ["LocZ"] = Dim.Len, ["Offset"] = Dim.Len, ["OffsetI"] = Dim.Len, ["OffsetJ"] = Dim.Len,
        ["Cover"] = Dim.Len, ["CoverTop"] = Dim.Len, ["CoverBot"] = Dim.Len, ["CoverBottom"] = Dim.Len, ["ClearCover"] = Dim.Len, ["BarSpacing"] = Dim.Len,
        ["TieSpacing"] = Dim.Len, ["SlabDepth"] = Dim.Len, ["RibDepth"] = Dim.Len, ["RibWidthTop"] = Dim.Len, ["RibWidthBot"] = Dim.Len,
        ["RibSpacing"] = Dim.Len, ["RibSpacing1"] = Dim.Len, ["RibSpacing2"] = Dim.Len, ["DeckShrThk"] = Dim.Len, ["StudDiam"] = Dim.Len,
        ["StudHeight"] = Dim.Len, ["Radius"] = Dim.Len, ["Diameter"] = Dim.Len, ["BarDiam"] = Dim.Len, ["Length"] = Dim.Len, ["AbsDist"] = Dim.Len,
        ["AbsDistS"] = Dim.Len, ["AbsDistE"] = Dim.Len,
        ["DefLength"] = Dim.Len, ["MaxMeshSize"] = Dim.Len, ["MaxSize"] = Dim.Len, ["Tolerance"] = Dim.Len, ["Spacing"] = Dim.Len, ["Width1"] = Dim.Len,
        ["Width2"] = Dim.Len, ["WidthLeft"] = Dim.Len, ["WidthRight"] = Dim.Len, ["Offset1"] = Dim.Len, ["Offset2"] = Dim.Len, ["Offset3"] = Dim.Len,
        ["EndOffI"] = Dim.Len, ["EndOffJ"] = Dim.Len, ["Area"] = Dim.Area, ["AS2"] = Dim.Area, ["AS3"] = Dim.Area, ["BarArea"] = Dim.Area,
        ["DefArea"] = Dim.Area, ["I33"] = Dim.Inertia, ["I22"] = Dim.Inertia, ["I23"] = Dim.Inertia, ["J"] = Dim.Inertia, ["TorsConst"] = Dim.Inertia,
        ["S33"] = Dim.Vol, ["S22"] = Dim.Vol, ["Z33"] = Dim.Vol, ["Z22"] = Dim.Vol, ["Fy"] = Dim.Stress, ["Fu"] = Dim.Stress, ["Fye"] = Dim.Stress, ["PlateFy"] = Dim.Stress, ["dBarFy"] = Dim.Stress,
        ["BEffLeft"] = Dim.Len, ["BEffRight"] = Dim.Len, ["DeckWidthLeft"] = Dim.Len, ["DeckWidthRight"] = Dim.Len, ["EndDepth"] = Dim.Len, ["EndThick"] = Dim.Len,
        ["Fue"] = Dim.Stress, ["Fc"] = Dim.Stress, ["Fce"] = Dim.Stress, ["E"] = Dim.Stress, ["E1"] = Dim.Stress, ["G12"] = Dim.Stress, ["StudFu"] = Dim.Stress,
        ["UnitWeight"] = Dim.UnitWeight, ["UnitWt"] = Dim.UnitWeight, ["WeightPerVolume"] = Dim.UnitWeight, ["UnitMass"] = Dim.MassPerVol,
        ["DeckUnitWt"] = Dim.Stress, ["FOverL"] = Dim.PerLen, ["UnifLoad"] = Dim.Stress, ["Force"] = Dim.Force, ["Moment"] = Dim.Moment,
        ["Weight"] = Dim.Force, ["Mass"] = Dim.Mass, ["A1"] = Dim.PerTemp,
        // A splice story's height (Story Definitions; Column Splice Overwrites' SpliceHt is a height too) and a section cut's
        // quadrilateral corners (Section Cut Definitions): every-option test of 2026-12-14, 1.5 m kept 1.5 in a model in mm.
        ["SpliceHt"] = Dim.Len, ["QuadX"] = Dim.Len, ["QuadY"] = Dim.Len, ["QuadZ"] = Dim.Len,
        // The size of a joint's force for punching shear (Joint Loads Assignments - Force), a footing template's column (2026-12-23).
        ["XDim"] = Dim.Len, ["YDim"] = Dim.Len,
        // Design overwrites, which are read from the .EDB since 2026-12-23: a spandrel's lengths, a slab's and a strip's covers, a steel
        // and a composite beam's camber, deflection limits, depths, strengths and construction loads.
        ["ThkLeft"] = Dim.Len, ["DepthLeft"] = Dim.Len, ["CovBotLeft"] = Dim.Len, ["CovTopLeft"] = Dim.Len, ["SlabWidthLeft"] = Dim.Len, ["SlabDepthLeft"] = Dim.Len,
        ["ThkRight"] = Dim.Len, ["DepthRight"] = Dim.Len, ["CovBotRight"] = Dim.Len, ["CovTopRight"] = Dim.Len, ["SlabWidthRight"] = Dim.Len, ["SlabDepthRight"] = Dim.Len,
        // A pier's bar spacing and its section's sizes.
        ["EdgeBarSpc"] = Dim.Len, ["ThkBot"] = Dim.Len, ["LenBot"] = Dim.Len, ["DB1LBot"] = Dim.Len, ["DB2LBot"] = Dim.Len, ["DB1RBot"] = Dim.Len, ["DB2RBot"] = Dim.Len,
        ["ThkTop"] = Dim.Len, ["LenTop"] = Dim.Len, ["DB1LTop"] = Dim.Len, ["DB2LTop"] = Dim.Len, ["DB1RTop"] = Dim.Len, ["DB2RTop"] = Dim.Len,
        ["Dir1TopCov"] = Dim.Len, ["Dir1BotCov"] = Dim.Len, ["Dir2TopCov"] = Dim.Len, ["Dir2BotCov"] = Dim.Len, ["TopCov"] = Dim.Len, ["BotCov"] = Dim.Len,
        ["SpecCamber"] = Dim.Len, ["DLAbs"] = Dim.Len, ["LLAbs"] = Dim.Len, ["TotalAbs"] = Dim.Len, ["CamberAbs"] = Dim.Len,
        ["SDLandLLAbs"] = Dim.Len, ["PCDLLimitAbs"] = Dim.Len, ["SDLLLimitAbs"] = Dim.Len, ["LLLimitAbs"] = Dim.Len, ["NetLimitAbs"] = Dim.Len,
        ["MaxDepth"] = Dim.Len, ["MinDepth"] = Dim.Len, ["MaxWidth"] = Dim.Len, ["MinWidth"] = Dim.Len, ["BeamFy"] = Dim.Stress, ["BeamFu"] = Dim.Stress,
        ["ABSL22C"] = Dim.Len, ["ABSL22"] = Dim.Len, ["ABSLxC"] = Dim.Len, ["ABSLyC"] = Dim.Len, ["ABSLzC"] = Dim.Len, ["ABSLx"] = Dim.Len, ["ABSLy"] = Dim.Len, ["ABSLz"] = Dim.Len, ["UnifSpacing"] = Dim.Len, ["FixedCamber"] = Dim.Len, ["Bj"] = Dim.Len, ["Bg"] = Dim.Len, ["FloorLength"] = Dim.Len, ["FloorWidth"] = Dim.Len,
        ["Pnc"] = Dim.Force, ["Pnt"] = Dim.Force, ["Vn2"] = Dim.Force, ["Vn3"] = Dim.Force, ["Mn3"] = Dim.Moment, ["Mn2"] = Dim.Moment,
        // The same capacities under the other codes' own names, a warping constant and an aggregate size (OW35, OW39, OW49, OW64 and OW65, 2026-12-24).
        ["NcRd"] = Dim.Force, ["NtRd"] = Dim.Force, ["V2Rd"] = Dim.Force, ["V3Rd"] = Dim.Force, ["NcrT"] = Dim.Force, ["NcrTF"] = Dim.Force, ["Crc"] = Dim.Force, ["Tr"] = Dim.Force,
        ["Vrx"] = Dim.Force, ["Vry"] = Dim.Force, ["McyRd"] = Dim.Moment, ["MczRd"] = Dim.Moment, ["MbRd"] = Dim.Moment, ["Mb"] = Dim.Moment, ["Mcr"] = Dim.Moment, ["Mrcx"] = Dim.Moment, ["Mrcy"] = Dim.Moment,
        ["Ryn"] = Dim.Stress, ["Ru"] = Dim.Stress, ["Rs"] = Dim.Stress, ["Fa"] = Dim.Stress, ["Ft"] = Dim.Stress, ["Fb2"] = Dim.Stress, ["Fb3"] = Dim.Stress, ["Fv2"] = Dim.Stress, ["Fv3"] = Dim.Stress,
        ["Iw"] = new Dim(0, 6), ["Cw"] = new Dim(0, 6), ["AggSize"] = Dim.Len, ["BeamSpacing"] = Dim.Len,
        // A concrete beam's and column's of the other codes (PR12, PR13 and PR15, 2026-12-24): the crack width limits of SP 63 are in millimetres always.
        ["MaxAggSize"] = Dim.Len, ["TorsCover"] = Dim.Len, ["CrackWidthLimit"] = Dim.Len, ["TRLeft"] = Dim.Area, ["BRLeft"] = Dim.Area, ["TRRight"] = Dim.Area, ["BRRight"] = Dim.Area,
        ["AddDLLoad"] = Dim.Stress, ["AddLLLoad"] = Dim.Stress, ["ColateralLoad"] = Dim.Stress,
        // A SAP2000 shell section's covers for concrete shell design, the ends of a uniform design bracing, and a lateral displacement target
        // (2026-12-30: a cover of 50 mm stayed 50 in a model shown in m).
        ["CoverTop1"] = Dim.Len, ["CoverTop2"] = Dim.Len, ["CoverBot1"] = Dim.Len, ["CoverBot2"] = Dim.Len, ["AbsDistA"] = Dim.Len, ["AbsDistB"] = Dim.Len, ["MaxDispl"] = Dim.Len,
    };

    /// <summary>The kind of a program table field, or none.</summary>
    public static Dim FieldDim(string field) => Fields.TryGetValue(field, out var d) ? d : Dim.None;

    /// <summary>The kind of a field that means it in its own SAP2000 table alone: a general reference line's points, a soil's cohesion, fireproofing, a target position.</summary>
    private static Dim? SapDim(string table, string key)
    {
        if (table.Contains("GENERAL REFERENCE LINE", StringComparison.OrdinalIgnoreCase)) return key switch { "X" or "Y" or "S" or "Z" or "Radius" or "CurveLength" or "DiscLength" => Dim.Len, "SlopeRate" => Dim.PerLength, _ => Dim.None };
        if (table.Equals("Soil Data", StringComparison.OrdinalIgnoreCase)) return key == "Cohesion" ? Dim.Stress : Dim.None;
        if (table.Equals("Frame Fireproofing Assignments", StringComparison.OrdinalIgnoreCase)) return key switch { "Density" => Dim.UnitWeight, "Thickness" or "UserPerim" => Dim.Len, "WtPerLen" => Dim.PerLen, _ => Dim.None };
        return key is "NotionSize" or "NPSectLen" or "TargetGX" or "TargetGY" or "TargetGZ" or "OriginalGX" or "OriginalGY" or "OriginalGZ" or "SModeDispl" ? Dim.Len : null;
    }

    /// <summary>The kind of an .e2k keyword in a definition, or none.</summary>
    public static Dim KeywordDim(string key) => Keywords.TryGetValue(key, out var d) ? d : Dim.None;

    /// <summary>A copy of the model with its numbers in units <paramref name="to"/>. The model itself is not changed.</summary>
    public static StructuralModel Convert(StructuralModel model, Units to)
    {
        var m = ModelFile.FromJson(ModelFile.ToJson(model));
        if (!Known(model.Units) || !Known(to)) throw new ArgumentException($"CSI ProMax does not know the units {model.Units.Force}, {model.Units.Length} or {to.Force}, {to.Length}.");
        var from = model.Units;
        double K(Dim d) => Factor(d, from, to);
        double S(double v, Dim d) => d.IsNone ? v : double.Parse(Text(v * K(d)), Inv);

        m.GeneratedHinges = m.GeneratedHinges?.Select(h => h with { Length = S(h.Length, Dim.Len), Thickness = S(h.Thickness, Dim.Len), Fibers = [.. h.Fibers.Select(f => f with { Area = S(f.Area, Dim.Area), Coord2 = S(f.Coord2, Dim.Len) })] }).ToList();
        foreach (var s in m.Stories)
        {
            s.Height = S(s.Height, Dim.Len); s.Elevation = S(s.Elevation, Dim.Len);
            Tokens(s.Extra, k => k.Equals("SPLICEHEIGHT", StringComparison.OrdinalIgnoreCase) ? Dim.Len : Dim.None, K);
        }
        // A cylindrical system's T lines are at angles, which no units change touches.
        foreach (var g in m.Grids) g.Coordinate = g.Direction.Equals("T", StringComparison.OrdinalIgnoreCase) ? g.Coordinate : S(g.Coordinate, Dim.Len);
        // UX and UY: a system's origin, as ETABS writes it (E4 of 2026-12-14).
        Tokens(m.GridSystemExtra, k => k.ToUpperInvariant() is "BUBBLESIZE" or "UX" or "UY" ? Dim.Len : Dim.None, K);
        foreach (var system in m.MoreGridSystems)
        {
            Tokens(system.Extra, k => k.ToUpperInvariant() is "BUBBLESIZE" or "UX" or "UY" ? Dim.Len : Dim.None, K);
            // ORIGIN takes two lengths (x and y of the system's origin).
            var at = system.Extra.FindIndex(t => t.Equals("ORIGIN", StringComparison.OrdinalIgnoreCase));
            for (var i = at + 1; at >= 0 && i <= at + 2 && i < system.Extra.Count; i++)
                if (double.TryParse(system.Extra[i], NumberStyles.Float, Inv, out var v)) system.Extra[i] = Text(v * K(Dim.Len));
        }
        foreach (var p in m.Points) { p.X = S(p.X, Dim.Len); p.Y = S(p.Y, Dim.Len); p.Below = S(p.Below, Dim.Len); }
        if (m.Undeformed is { } moved)
        {
            moved.Largest = S(moved.Largest, Dim.Len);
            foreach (var j in moved.Joints) (j.Original, j.Now) = ([.. j.Original.Select(v => S(v, Dim.Len))], [.. j.Now.Select(v => S(v, Dim.Len))]);
        }
        foreach (var w in m.WorkPlanes ?? []) w.Points = w.Points.Select(p => p.Select(v => S(v, Dim.Len)).ToArray()).ToList();
        // ETABS's other objects: curves, user meshes, reference points and planes, dimension lines, developed elevations.
        double[] L(double[] p) => p.Select(v => S(v, Dim.Len)).ToArray();
        foreach (var c in m.Curves ?? []) c.Points = c.Points.Select(L).ToList();
        foreach (var u in m.UserMeshes ?? []) u.Points = u.Points.Select(L).ToList();
        foreach (var g in m.GeneralGrids ?? []) { g.X1 = S(g.X1, Dim.Len); g.Y1 = S(g.Y1, Dim.Len); g.X2 = S(g.X2, Dim.Len); g.Y2 = S(g.Y2, Dim.Len); }
        foreach (var r in m.ReferencePoints ?? []) { r.X = S(r.X, Dim.Len); r.Y = S(r.Y, Dim.Len); }
        foreach (var r in m.ReferencePlanes ?? []) r.Z = S(r.Z, Dim.Len);
        foreach (var d in m.DimensionLines ?? [])
        {
            d.X1 = S(d.X1, Dim.Len); d.Y1 = S(d.Y1, Dim.Len); d.X2 = S(d.X2, Dim.Len); d.Y2 = S(d.Y2, Dim.Len);
            d.DrawX1 = S(d.DrawX1, Dim.Len); d.DrawY1 = S(d.DrawY1, Dim.Len); d.DrawX2 = S(d.DrawX2, Dim.Len); d.DrawY2 = S(d.DrawY2, Dim.Len);
        }
        foreach (var e in m.DevelopedElevations ?? []) e.Points = e.Points.Select(L).ToList();
        foreach (var d in m.Materials.Cast<Definition>().Concat(m.FrameSections).Concat(m.ShellSections))
        {
            foreach (var line in d.Lines) Tokens(line, k => NotInDefinitions.Contains(k) ? Dim.None : KeywordDim(k), K);
            if (d is FrameSection fs && FrameTableShapes.SdSource(fs) is { } sd)
            {
                Tokens(sd, k => NotInDefinitions.Contains(k) ? Dim.None : KeywordDim(k), K);
                fs.Tables![FrameTableShapes.SdSourceTable][0]["Line"] = string.Join(" ", sd);
            }
            Tables(d.Tables, K);
        }
        foreach (var a in m.PointAssigns.Cast<Assign>().Concat(m.LineAssigns).Concat(m.AreaAssigns))
        {
            // A further frame on the same line has its own lengths (its longest station spacing, its end offsets).
            foreach (var line in a.Extra.Concat((a as LineAssign)?.Seconds?.SelectMany(f => f.Extra) ?? [])) Tokens(line, k => TableUnits.AssignWord(a, k.ToUpperInvariant()), K);
            Tables(a.Tables, K);
        }
        foreach (var l in m.PointLoads) Tokens(l.Tokens, k => PointLoadDim(l.Tokens, k), K);
        foreach (var l in m.LineLoads) Tokens(l.Tokens, k => LineLoadDim(l.Tokens, k), K);
        foreach (var l in m.AreaLoads) Tokens(l.Tokens, k => AreaLoadDim(l.Tokens, k), K);
        foreach (var c in m.LoadCases)
            foreach (var line in c.Lines)
                // A response spectrum or time history case scales an acceleration: its SF is a length per second squared.
                if (line.Any(t => t.Equals("ACCEL", StringComparison.OrdinalIgnoreCase) || E2k.E2kText.Unquote(t).Equals("ACC", StringComparison.OrdinalIgnoreCase)))
                    Tokens(line, k => k.Equals("SF", StringComparison.OrdinalIgnoreCase) ? Dim.Len : Dim.None, K);
        foreach (var p in m.LoadPatterns)
            if (p.Auto is { } auto)
                auto.Forces = auto.Forces.Select(f => new Lateral.StoryForce(f.Story, S(f.Elevation, Dim.Len), S(f.Weight, Dim.Force), S(f.Fx, Dim.Force), S(f.Fy, Dim.Force), S(f.Mz, Dim.Moment))).ToList();
        var steel = m.Passthrough.Exists(r => r.Heading == "STEEL DESIGN OVERWRITES") ? ProgramForms.Code(m, "steel") : "";
        foreach (var r in m.Passthrough) r.Lines = TableUnits.Has(r.Heading) ? TableUnits.Lines(r.Heading, r.Lines, K, Text) : r.Lines.Select(l => RawLine(l, r.Heading, K, steel)).ToList();
        m.TendonSupportPoints = m.TendonSupportPoints?.Select(l => RawLine(l, SlabDefs.TendonSupports, K, steel)).ToList();
        foreach (var (heading, lines) in m.UnparsedLines.ToList()) m.UnparsedLines[heading] = TableUnits.Has(heading) ? TableUnits.Lines(heading, lines, K, Text) : lines.Select(l => RawLine(l, heading, K)).ToList();
        m.Controls = m.Controls.Select(l => RawLine(l, "CONTROLS", K)).ToList();
        Tables(m.DefinitionTables, K);
        Tables(m.Kept, K);
        // A drawn cable's, tendon's, link's or solid's new joints are their places (SapOtherObjects.Placeholder).
        foreach (var r in SapOtherObjects.Kinds.SelectMany(k => SapOtherObjects.Kept(m, SapOtherObjects.Connectivity(k))))
            foreach (var (k, v) in r.ToList())
                if (SapOtherObjects.PlaceholderAt(v) is { } p) r[k] = SapOtherObjects.Placeholder([.. p.Select(c => c * K(Dim.Len))]);
        if (m.Carried is { } carried) Tables(carried.Rows, K);
        if (m.Extras is { } x)
        {
            foreach (var c in x.Constraints) c.Tolerance = S(c.Tolerance, Dim.Len);
            foreach (var lane in x.Lanes) { lane.Offset = S(lane.Offset, Dim.Len); lane.Width = S(lane.Width, Dim.Len); foreach (var k in new[] { "DiscAlong", "DiscAcross" }) if (lane.Data.TryGetValue(k, out var t) && double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)) lane.Data[k] = S(d, Dim.Len).ToString("R", System.Globalization.CultureInfo.InvariantCulture); }
            foreach (var v in x.Vehicles)
            {
                v.Uniform = S(v.Uniform, Dim.PerLen);
                foreach (var axle in v.Axles) { axle.Load = S(axle.Load, Dim.Force); axle.Spacing = S(axle.Spacing, Dim.Len); axle.Max = S(axle.Max, Dim.Len); axle.Uniform = S(axle.Uniform, Dim.PerLen); }
            }
            foreach (var s in x.Strips)
            {
                s.WidthLeft = S(s.WidthLeft, Dim.Len); s.WidthRight = S(s.WidthRight, Dim.Len);
                s.Points = s.Points.Select(p => p.Select(v => S(v, Dim.Len)).ToArray()).ToList();
            }
        }
        m.Units = new Units { Force = to.Force, Length = to.Length, Temperature = to.Temperature };
        m.GeneratedHinges = GeneratedHinges.WithBars(m, m.GeneratedHinges, model);
        return m;
    }

    private static Dim PointLoadDim(List<string> tokens, string key)
    {
        var type = (E2k.E2kText.Value(tokens, "TYPE") ?? "FORCE").ToUpperInvariant();
        return key.ToUpperInvariant() switch
        {
            "FX" or "FY" or "FZ" => Dim.Force,
            "MX" or "MY" or "MZ" => Dim.Moment,
            // A joint's ground displacement is TYPE "GROUNDDISP" and its temperature change "TEMP" (AnalysisDefs.LoadTokens).
            "UX" or "UY" or "UZ" when type.Contains("DISP", StringComparison.Ordinal) => Dim.Len,
            "TEMP" or "T" when type.StartsWith("TEMP", StringComparison.Ordinal) => Dim.Temp,
            _ => Dim.None,
        };
    }

    private static Dim LineLoadDim(List<string> tokens, string key)
    {
        var type = (E2k.E2kText.Value(tokens, "TYPE") ?? "").ToUpperInvariant();
        return key.ToUpperInvariant() switch
        {
            "FVAL" or "FSTART" or "FEND" => type switch
            {
                "UNIFF" or "TRAPF" => Dim.PerLen, "UNIFM" or "TRAPM" => Dim.Force, "POINTF" => Dim.Force, "POINTM" => Dim.Moment, "TEMP" or "TEMPERATURE" => Dim.Temp, _ => Dim.None,
            },
            // A moment's value has words of its own (EdbObjects: POINTM and UNIFM MVAL, TRAPM MSTART MEND).
            "MVAL" or "MSTART" or "MEND" => type == "POINTM" ? Dim.Moment : Dim.Force, // a moment per length is a force
            "T" or "TEMP" or "TEMPTOP" or "TEMPBOT" when type.StartsWith("TEMP", StringComparison.Ordinal) => Dim.Temp,
            "TEMPGRAD" => Dim.TempGradient,
            "DIST" or "DSTART" or "DEND" or "ABSDIST" => Dim.Len,
            _ => Dim.None,
        };
    }

    private static Dim AreaLoadDim(List<string> tokens, string key)
    {
        var type = (E2k.E2kText.Value(tokens, "TYPE") ?? "").ToUpperInvariant();
        return key.ToUpperInvariant() switch
        {
            "FVAL" => type switch { "UNIFF" or "UNIFLOADSET" => Dim.Stress, "TEMP" or "TEMPERATURE" => Dim.Temp, _ => type.StartsWith("UNIF", StringComparison.Ordinal) ? Dim.Stress : Dim.None },
            "T" or "TEMP" or "TEMPTOP" or "TEMPBOT" when type.StartsWith("TEMP", StringComparison.Ordinal) => Dim.Temp,
            "TEMPGRAD" => Dim.TempGradient,
            _ => Dim.None,
        };
    }

    // Each keyword's number after it, in place.
    private static void Tokens(List<string> tokens, Func<string, Dim> dimOf, Func<Dim, double> k)
    {
        for (var i = 0; i + 1 < tokens.Count; i++)
        {
            if (E2k.E2kText.IsQuoted(tokens[i])) continue;
            var d = dimOf(tokens[i]);
            if (d.IsNone || E2k.E2kText.IsQuoted(tokens[i + 1]) || !double.TryParse(tokens[i + 1], NumberStyles.Float, Inv, out var v)) continue;
            tokens[i + 1] = Text(v * k(d));
            i++;
        }
    }

    // A line of a section kept word for word: the numbers after the keywords this file knows, in place.
    private static string RawLine(string line, string heading, Func<Dim, double> k, string steelCode = "")
    {
        // An area's connectivity line holds no value with units: AREA "x" AREA 4 ... is an opening's corner count, not an
        // area (draw_opening on 00-base in mm, shown in m: the count became 4000000 and the save refused the opening,
        // every-option test 2026-12-16).
        if (heading == "AREA CONNECTIVITIES") return line;
        // The design overwrites of an opened .e2k: their words are not the ones the rest of the file uses (STUDSTRENGTH, CPLATEWIDTH, za).
        if (E2k.DesignOverwriteText.UnitsOf(heading, steelCode) is { } words)
            return WordNumber().Replace(line, mt => words(mt.Groups[2].Value) is { IsNone: false } dim && double.TryParse(mt.Groups[4].Value, NumberStyles.Float, Inv, out var n) ? mt.Groups[1].Value + mt.Groups[2].Value + mt.Groups[3].Value + Text(n * k(dim)) : mt.Value);
        // The rebar sizes' names are numbers too ("REBARDEFINITION "12" AREA ..."): only a keyword's own number changes.
        return KeyNumber().Replace(line, mt =>
        {
            // One-letter keywords (D, B, E, A, J) mean a section's or material's value only on its own line, read above.
            // A Section Designer shape line is a section's own line too: its D, B and T, and where the shape sits (XC, YC),
            // are lengths (a Copy to SD Section's lines, every-button test 2026-12-06).
            var sd = heading == SectionDesigner.Heading && DrawnLengths.Contains(mt.Groups[2].Value);
            // A tendon's lines (TENDON, TENDONHL, TENDONSP, TENDONVP): its plan points, support points, span lengths and
            // heights, datum offset and least radius are lengths (every-option test of 2026-12-15: draw_tendon in m on a
            // model in mm kept GLOBALZ 6 on a story at 6000).
            var tendon = heading.StartsWith("TENDON ", StringComparison.Ordinal) && TendonLengths.Contains(mt.Groups[2].Value);
            // A punching overwrite's lines: its perimeter's corners, support size, user depth and openings are lengths (a
            // perimeter made in m on a model in mm kept its X and Y, 2026-12-23).
            var punching = heading.StartsWith("CONCRETE SLAB DESIGN PUNCHING OVERWRITES", StringComparison.Ordinal) && PunchingLengths.Contains(mt.Groups[2].Value);
            // A section cut's place and a drawn cut's corners are lengths: in m on a model in mm they stayed 71100 (RS9, 2027-01-01).
            var cut = heading == ProgramFiles.EdbSectionCuts.Heading && mt.Groups[2].Value is ("X" or "Y" or "Z" or "QUADX" or "QUADY" or "QUADZ");
            var d = sd || tendon || punching || cut ? Dim.Len : mt.Groups[2].Value.Length < 2 ? Dim.None : KeywordDim(mt.Groups[2].Value);
            if (d.IsNone || !double.TryParse(mt.Groups[4].Value, NumberStyles.Float, Inv, out var v)) return mt.Value;
            return mt.Groups[1].Value + mt.Groups[2].Value + mt.Groups[3].Value + Text(v * k(d));
        });
    }

    // The tendon lines' lengths, as ETABS 23 writes them (samples/etabs-PT-SL-v23-edited.e2k).
    private static readonly HashSet<string> TendonLengths = new(StringComparer.Ordinal) { "GLOBALX", "GLOBALY", "GLOBALZ", "L", "ZL", "ZC", "ZD", "ZR", "DATUMOFFSET", "MINCRADIUS" };

    // A Section Designer line's lengths: a polygon's corners, an arc's radius, a line's ends and the bars' covers and spacings stayed as they were
    // when the model was shown in other units (2026-12-30).
    private static readonly HashSet<string> DrawnLengths = new(StringComparer.Ordinal) { "D", "B", "T", "XC", "YC", "X", "Y", "X1", "Y1", "X2", "Y2", "R", "SPACING", "EDGEBARSPACING", "EDGEBARCOVER", "DIS" };

    private static readonly HashSet<string> PunchingLengths = new(StringComparer.Ordinal) { "X", "Y", "USERXDIM", "USERYDIM", "USERDEPTH", "XOFFSET", "YOFFSET", "HEIGHT" };

    [GeneratedRegex(@"(^|\s)([A-Z][A-Z0-9%]*)(\s+)(-?(?:\d+\.?\d*|\.\d+)(?:[Ee][+-]?\d+)?)(?=\s|$)")]
    private static partial Regex KeyNumber();

    [GeneratedRegex(@"(^|\s)([A-Za-z%][A-Za-z0-9%_.\-]*)(\s+)(-?(?:\d+\.?\d*|\.\d+)(?:[Ee][+-]?\d+)?)(?=\s|$)")]
    private static partial Regex WordNumber();

    /// <summary>The kind of value a field of a table's row holds, or none.</summary>
    internal static Dim RowDim(string table, Dictionary<string, string> row, string key) =>
        // SAP2000's tables of areas name the area in their Area field: area 9671 came back from ft as 9671.000000000025 (2026-12-30).
        key == "Area" && table[(table.IndexOf('|') + 1)..] is var t && (t.StartsWith("AREA ", StringComparison.OrdinalIgnoreCase) || t.Equals("CONNECTIVITY - AREA", StringComparison.OrdinalIgnoreCase)) && !t.Contains("PROPERT", StringComparison.OrdinalIgnoreCase) ? Dim.None
        : table.Equals(MomentBeam.Table, StringComparison.OrdinalIgnoreCase) ? key is "a" or "b" or "c" ? Dim.Len : Dim.None
        : SafeKept.Has(table) ? SafeKept.DimOf(key) : FieldOf(table, key, row);

    private static Dim FieldOf(string table, string key, Dictionary<string, string> row)
    {
        var own = SoilText.DimOf(table, key) ?? ProgramFiles.WallAcceptance.DimOf(table, key) ?? SapDim(table, key) ?? DesignUnits.FieldDim(table, key) ?? EtabsLoadTables.FieldDim(table, key) ?? FrameTableShapes.FieldDim(key, row);
        // Every other field of the programs' tables by their own lists of them (2026-12-31); a table they do not have by the field's name alone.
        return own is { IsNone: false } known ? known : TableUnits.Of(table, key) ?? own ?? Spelled(table, key);
    }

    // SAFE's text has other column names than ETABS's list ("Cover Bottom", "Slab Thickness"), and its own table of slab bars.
    private static Dim Spelled(string table, string key) => FieldDim(key) is { IsNone: false } d ? d
        : key.Contains(' ') && FieldDim(key.Replace(" ", "")) is { IsNone: false } s ? s
        : key is "Slab Thickness" or "Deck Depth" or "Total Thickness" or "Fillet Radius" or "Model Datum" or "Story Height Below" or "CG Offset 2" or "CG Offset 3" or "PNA Offset 2" or "PNA Offset 3" or "Elongation - End I" or "Elongation - End J" ? Dim.Len
        : key is "Force - End I" or "Force - End J" ? Dim.Force
        : table.EndsWith("SLAB REBAR", StringComparison.OrdinalIgnoreCase) && key is ("X1" or "X2" or "Y1" or "Y2" or "VertOffset") ? Dim.Len : Dim.None;

    /// <summary>The kind of value after a keyword of a definition, an assignment or a load, as <see cref="Convert"/> takes it.</summary>
    internal static Dim DefinitionDim(string key) => NotInDefinitions.Contains(key) ? Dim.None : KeywordDim(key);
    internal static Dim AssignDim(string key) => TableUnits.AssignWord(new LineAssign(), key);
    internal static Dim LoadDim(ObjectLoad load, string key) => load switch { PointLoad => PointLoadDim(load.Tokens, key), LineLoad => LineLoadDim(load.Tokens, key), _ => AreaLoadDim(load.Tokens, key) };
    internal static Dim LineDim(string heading, string key) => TableUnits.Has(heading) ? TableUnits.Word(heading, key) : heading.StartsWith("TENDON ", StringComparison.Ordinal) && TendonLengths.Contains(key) || heading.StartsWith("CONCRETE SLAB DESIGN PUNCHING OVERWRITES", StringComparison.Ordinal) && PunchingLengths.Contains(key)
        || heading == SectionDesigner.Heading && key is "D" or "B" or "T" or "XC" or "YC" && heading == SectionDesigner.Heading ? Dim.Len : key.Length < 2 ? Dim.None : KeywordDim(key);

    /// <summary>The unit of a kind of value in the model's units, as it is read ("kN/m²"); "" for a number with none.</summary>
    public static string UnitText(Dim d, Units u)
    {
        if (d.IsNone) return "";
        var force = u.Force.ToUpperInvariant() switch { "KN" => "kN", "N" => "N", "KGF" => "kgf", "TONF" => "tonf", "KIP" => "kip", "LB" => "lb", _ => u.Force };
        var length = u.Length.ToLowerInvariant();
        static string Power(string unit, int n) => n switch { 1 => unit, 2 => unit + "²", 3 => unit + "³", _ => unit + "^" + n };
        var over = new List<string>(); var under = new List<string>();
        void Add(string unit, int n) { if (n > 0) over.Add(Power(unit, n)); else if (n < 0) under.Add(Power(unit, -n)); }
        Add(force, d.F); Add(length, d.L); Add("°" + (TempC(u.Temperature) == 1 ? "C" : "F"), d.T);
        return (over.Count == 0 ? "1" : string.Join("-", over)) + (under.Count == 0 ? "" : "/" + string.Join("/", under));
    }

    /// <summary>A program's own tables in other units.</summary>
    internal static void Tables(Dictionary<string, List<Dictionary<string, string>>> tables, Units from, Units to) => Tables(tables, d => Factor(d, from, to));

    private static void Tables(Dictionary<string, List<Dictionary<string, string>>>? tables, Func<Dim, double> k)
    {
        if (tables is null) return;
        foreach (var (table, rows) in tables)
            foreach (var row in rows)
                foreach (var key in row.Keys.ToList())
                {
                    // A section cut's quadrilaterals, kept as "x,y,z;x,y,z;..." with "|" between them (StructureTools): lengths.
                    if (key == "Quads" && table.Equals(StructureExtras.CutTable, StringComparison.OrdinalIgnoreCase))
                    {
                        row[key] = string.Join("|", row[key].Split('|').Select(q => string.Join(";", q.Split(';').Select(p => string.Join(",", p.Split(',').Select(x =>
                            double.TryParse(x, NumberStyles.Float, Inv, out var n) ? Text(n * k(Dim.Len)) : x))))));
                        continue;
                    }
                    var d = RowDim(table, row, key);
                    if (d.IsNone || !double.TryParse(row[key], NumberStyles.Float, Inv, out var v)) continue;
                    row[key] = Text(v * (TableUnits.DampingFactor(table, key, row, k) ?? k(d)));
                }
    }
}
