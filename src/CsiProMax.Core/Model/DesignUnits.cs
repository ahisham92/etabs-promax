using System.Text.RegularExpressions;
using Dim = CsiProMax.Model.ModelUnits.Dim;

namespace CsiProMax.Model;

/// <summary>
/// The units of the design preferences' and overwrites' items, in ETABS, SAP2000 and SAFE (Ahmed 2026-12-24, "find a way so that
/// everything is closed clearly": a stud capacity of 80 kN stayed 80 in an .e2k exported in N, and so did a value typed while the
/// model was shown in other units). From the programs' own lists of their tables' fields and units (ETABS 23.2 and SAP2000 26.3,
/// 2026-12-04); SAFE's slab design tables are ETABS's.
/// Some are by what they are, as the programs name no unit or another one: a stud's capacity, SAP2000's two coordinates Za and Zs, a
/// fastener's eccentricity, and SP 16's strengths, which SAP2000 calls forces.
/// A walking or running driving force is in pounds in every model: ETABS's own is 65 in files in N and mm, lb and in, and kip and ft
/// (PR00, OW01, OW00), so it is never changed. SP 63's crack widths in ETABS are in millimetres always, as their names say.
/// </summary>
public static partial class DesignUnits
{
    // A fastener's eccentricity (FastEcc) is a plain number: 33 typed in kN and mm stays 33 in m, beside a hole of 17 that becomes 0.017 (NPQ10B F2, 2026-12-31).
    // So are za and zs of ETABS's Eurocode 3 steel overwrites: 0.5 typed stays 0.5 in kip and ft and in N and mm (gap 15, GA of gaps-053, 2027-01-01). SAP2000's
    // Za and Zs are taken as lengths still, which no run of SAP2000 shows.
    static readonly Dictionary<string, Dim> Fields = new(StringComparer.Ordinal);

    static void Add(Dim dim, string fields) { foreach (var f in fields.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) Fields.Add(f, dim); }

    static DesignUnits()
    {
        Add(Dim.Len, """
            ABSL22 ABSL22C ABSLx ABSLxC ABSLy ABSLyC ABSLz ABSLzC AggSize BEffLeft BEffRight BeamSpacing Bg Bj BotCov CamAbsMax CamInt CamberAbs ClearCover CovBotLeft CovBotRight CovTopLeft CovTopRight CoverBot
            CoverBot1 CoverBot2 CoverTop CoverTop1 CoverTop2 CrackWidthLimit DB1LBot DB1LTop DB1RBot DB1RTop DB2LBot DB2LTop DB2RBot DB2RTop DLAbs
            DeckWidthLeft DeckWidthRight DepthLeft DepthRight Diameter Dir1BotCov Dir1TopCov Dir2BotCov Dir2TopCov EdgeBarSpc EffDepth EndDepth EndThick
            FixedCamber FloorLength FloorWidth Height HoleDiaBot HoleDiaTop HoleDiaWeb HoleLengthWeb HoleSpacing LLAbs LLLimitAbs LenBot LenTop
            Length LongBarSpacing MaxAggSize MaxDepth MaxLngSpc MaxWidth MinBmDepth MinBmSpan MinCamber MinDepth MinLngSpc MinTrnSpc MinWebTick MinWidth
            NetAbs NetLimitAbs PCDLLimitAbs PTCGSBotExt PTCGSBotInt PTCGSTop PlThick PlWidth Radius RebarDia RebarSpacing SDLAndLLAbs SDLLLimitAbs
            SDLandLLAbs SlabDepthLeft SlabDepthRight SlabWidthLeft SlabWidthRight SpecCamber ThkBot ThkLeft ThkRight ThkTop TopCov TorsCover TotalAbs
            UnifSpacing UserXDim UserYDim Width XCoord XOffset YCoord YOffset Za Zs a-crc-l-ult a-crc-ult
            """);
        Add(Dim.Area, "BRLeft BRRight TRLeft TRRight BotLeftAs BotRhtAs TopLeftAs TopRhtAs");
        Add(new Dim(0, 6), "Cw Iw");
        Add(Dim.Force, """
            Cr Crc NRk Nc NcRd NcrT NcrTF Ns Nt NtRd Pac Pat Pc PhiPnc PhiPnt PhiVn2 PhiVn3 Pnc Pnt Prc Prt Pt Pv2 Pv3 StudCapacity Tr V2 V2Rd V3 V3Rd
            Vb2Rd Vb3Rd Vc2Rd Vc3Rd Vn2 Vn3 Vr2 Vr3 Vrx Vry Vv2 Vv3 kPhiDistortional
            """);
        Add(Dim.Moment, """
            Ma2 Ma3 Mb MbRd Mc2 Mc3 Mcr McyRd MczRd Mn2 Mn22LTB Mn22Yield Mn3 Mn33LTB Mn33Yield Mr2 Mr3 Mrcx Mrcy Ms2 Ms3 MyRk MzRk PhiMn2 PhiMn3 TRd
            """);
        Add(Dim.Stress, """
            AddDLLoad AddLLLoad BeamFu BeamFy ColateralLoad ExtPres F Fa Fb2 Fb3 Fs2 Fs3 Ft Fv Fv2 Fv3 Fy PlateFy RebarFy Rs Ru Ryn SigmaAC SigmaAT
            SigmaBC22 SigmaBC33 SigmaE TauVA2 TauVA3 TauVM TauwEd dBarFy fyb
            """);
    }

    [GeneratedRegex(@"(Overwrites|Preferences) - ((Steel|Concrete|Aluminum|Cold Formed|Concrete Shell) Design - )?|Design (Overwrites|Preferences)", RegexOptions.IgnoreCase)]
    private static partial Regex DesignTable();

    /// <summary>The kind of a field of a design preference or overwrite table; null for another table, or a field with no unit of its own there.</summary>
    public static Dim? FieldDim(string table, string field) =>
        AssignTables.IsDesignRows(table) ? field.StartsWith("AbsDist", StringComparison.Ordinal) || field.StartsWith("Cover", StringComparison.Ordinal) ? Dim.Len : null
        : !DesignTable().IsMatch(table) || table.StartsWith("Bridge", StringComparison.OrdinalIgnoreCase) ? null
        // Ry is a strength in SP 16 and a plain factor in every other code.
        : field == "Ry" ? table.Contains("SP 16", StringComparison.OrdinalIgnoreCase) ? Dim.Stress : null
        : Fields.TryGetValue(field, out var dim) ? dim : null;
}
