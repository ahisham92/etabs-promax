using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

// Where each design overwrite is in a frame's design record, and its choices (Ahmed 2026-12-23, single changes to the design
// settings a model already has). Learned from ETABS 23.2's own saves OW00 to OW19 of 2026-12-23, three of each design with a
// value of its own in every item, under AISC 360-16 and ACI 318-19. In the same saves ETABS's own table of every other code showed
// the same values under that code's names (EN 1993's Ly is AISC's LMajor), so each code writes the same places; the names
// that differ are in OverwriteNames. An item that no save has shown is refused by its name or said to be not proven.
public static partial class EdbModel
{
    /// <summary>ETABS's text line of a frame's steel overwrites, and the Italian item only the text has.</summary>
    internal const string SteelDataLine = "STEELDATA", ItalianKw = "kw";
    internal const string SteelOverwrites = "Steel Frame Design Overwrites - ", CompositeBeamOverwrites = "Composite Beam Design Overwrites - ", CompositeColumnOverwrites = "Composite Column Design Overwrites - ";

    static DesignOverwrite Named(string key, OverwriteType type = OverwriteType.Number, OverwriteForm form = OverwriteForm.Turned, string? field = null, bool proven = true, params string[] list) =>
        new(key, -1, type, proven) { Field = field ?? key, Form = form, List = list };

    static DesignOverwrite[] Numbers(params string[] keys) => keys.Select(k => Named(k)).ToArray();

    // A composite beam's own number for its unbraced length and its driving force, which the table has two names or one for.
    const string UnbracedC = "L22C", Unbraced = "L22", WalkingForce = "WalkingForce", RunningForce = "RunningForce";
    static readonly string[] Bracings = ["Program Determined", "Bracing Specified", "Length Specified"], DeckDirections = ["Perpendicular", "Parallel"];

    /// <summary>The lengths of a composite beam for bracing: the field that says how, whether it is a length, the length, the ratio, the one place both have, and
    /// the number of Length Specified there. Lx, Ly and Lz go with Consider Axial Force; ETABS's table has none of them, its form and file do (F27, 2026-12-31).</summary>
    static readonly (string How, string Absolute, string Length, string Ratio, string Place, int Specified)[] BeamLengths =
    [
        ("BracingC", "IsL22CAbs", "ABSL22C", "RELL22C", UnbracedC, 3), ("Bracing", "IsL22Abs", "ABSL22", "RELL22", Unbraced, -3),
        .. new[] { "C", "" }.SelectMany(c => new[] { "Lx", "Ly", "Lz" }.Select(x => (x + "Method" + c, "Is" + x + c + "Abs", "ABS" + x + c, "REL" + x + c, x + c, 2))),
    ];

    /// <summary>A table's field that says whether the one it goes with is the user's.</summary>
    static DesignOverwrite UserDefined(string key, string of) => Named(key, OverwriteType.UserDefined, OverwriteForm.Own, of);

    /// <summary>A table's name for a place another item has.</summary>
    static DesignOverwrite Shared(string key, string of) => Named(key, OverwriteType.Shared, OverwriteForm.Own, of);

    static readonly string[] DeflectionTypes = ["Ratio", "Absolute", "Both"], HssWelds = ["ERW", "SAW"];

    /// <summary>A steel frame's overwrites (OW00, OW07 and OW14).</summary>
    static readonly DesignOverwrite[] SteelFrameOverwrites =
    [
        Named("DesignSect", OverwriteType.Section), Named("FrameType", OverwriteType.FrameType), Named("CheckDefl", OverwriteType.YesNo), Named("DeflType", OverwriteType.Choice, list: DeflectionTypes),
        Named("ConnectionType", OverwriteType.Choice, list: ["RBS", "BUEEP-4E", "BUEEP-8E", "BUEEP-4ES", "BUEEP-8ES", "BFP", "WUF-W", "DTMC", "Others"]),
        Named("RBSCapDes", OverwriteType.YesNo), Named("RHSSThk", OverwriteType.YesNo), Named("HSSWeld", OverwriteType.Choice, list: HssWelds),
        .. Numbers("Omega0", "RelHingeDistL", "RelHingeDistR", "RelYcYLMParam", "BRBBetaFact", "BRBBOFact", "DLRat", "SDLandLLRat", "LLRat", "TotalRat", "CamberRat",
            "DLAbs", "SDLandLLAbs", "LLAbs", "TotalAbs", "CamberAbs", "SpecCamber", "AreaRatio", "LLRF", "LMajor", "LMinor", "LTB", "K1Major", "K1Minor", "K2Major", "K2Minor", "KLTB",
            "CmMajor", "CmMinor", "Cb", "B1Major", "B1Minor", "B2Major", "B2Minor", "Fy", "Ry", "Pnc", "Pnt", "Mn3", "Mn2", "Vn2", "Vn3", "DCLimit"),
        // Items only other codes have, each at a value of its own in a save of that code (2026-12-24): EN 1993 and Italian NTC (OW39,
        // OW67, OW68), CSA S16 (OW49), AS 4100 and NZS 3404 (OW54, OW63), IS 800 (OW58), SP 16 (OW64), BS 5950 (OW44).
        Named("SectClass", OverwriteType.Choice), Named("Rolled", OverwriteType.YesNo), Named("TopLoaded", OverwriteType.YesNo), Named("AllowPlastic", OverwriteType.YesNo), Named("HSSClassH", OverwriteType.YesNo),
        Named("SteelType", OverwriteType.Choice, list: ["Hot Rolled", "Hot Finished", "Cold Formed", "Stress Relieved", "Lightly Welded", "Heavily Welded"]), Named("CombinedBendingShearAxial", OverwriteType.YesNo),
        .. Numbers("Omega0EN", "Kf", "Kt", "KtLTB", "Kr", "Kl", "Alpha_b", "Alpha_m", "Alpha_s", "GammaC", "GammaU", "GammaC1", "KLoRlimC", "KLoRlimS", "KLoRlimT", "n",
            "GammaOV", "Iw", "NcrT", "NcrTF", "Mb", "Ru", "Rs", "C2", "C3", "kw", "Mcr"),
        // za is taken beside zaProgDet at No: one set through ETABS's own API is held as given, not turned (EN 1993 and Italian NTC, 2026-12-31).
        Named("zaProgDet", OverwriteType.YesNo), Named("za", form: OverwriteForm.Plain), Named("zsProgDet", OverwriteType.YesNo), Named("zs", form: OverwriteForm.Plain),
        // ETABS's tables take none of these and no save shows one (Ahmed 2026-12-24: nothing left open). Their places are SAP2000 26.3's:
        // its steel record has the same fields in the same order with the same values left to the program (AISC 360-22, Chinese 2010
        // and 2018: 1, 1, 1, 2, 1, 1, 2, 1 from the transfer member to the flexo-compression, 2 for the grade), and its own saves show
        // each item there (DS00 to DSC2, 2026-12-24). The element type is 2 for the beams of ETABS's saves and 1 for SAP2000's columns.
        Named("ElemType", OverwriteType.Choice, proven: false, list: ["Column", "Beam", "Brace", "Truss"]), Named("TransferMember", OverwriteType.YesNo, proven: false),
        Named("GasCut", OverwriteType.YesNo, proven: false), Named("BothEndsPinned", OverwriteType.YesNo, proven: false), Named("IgnoreBT", OverwriteType.YesNo, proven: false), Named("BeamFlexo", OverwriteType.YesNo, proven: false),
        Named("SDGrade", OverwriteType.Choice, proven: false, list: ["Grade I", "Grade II", "Grade III", "Grade IV", "Non Seismic"]), Named("FictShear", OverwriteType.YesNo, proven: false),
        Named("BCurveYY", OverwriteType.Choice), Named("BCurveZZ", OverwriteType.Choice), Named("BCurveLTB", OverwriteType.Choice),
        Named("CFactorOption", OverwriteType.Choice, list: ["Method 1 - EC3", "Method 2 - General", "Method 3 - User Defined"]),
        .. new[] { "SeisMagFact", "DualSMF", "BetaTMajor", "BetaTMinor", "PhiMajor", "PhiMinor", "PhibMajor", "PhibMinor", "GammaMajor", "GammaMinor", "EtaSect", "EtaBC", "L0RLimitC", "LRLimitT", "F", "Fv" }.Select(k => Named(k, proven: false)), Named(RySp),
        // SAP2000 has neither of these two. ETABS's record has two choices more than SAP2000's: one beside the seismic grade, as the
        // energy dissipation member is in ETABS's table, and one after the ratio limit, which leaves the Phi_b choice.
        Named("EDMember", OverwriteType.YesNo, proven: false), Named("IgnorePhiB", OverwriteType.YesNo, proven: false),
    ];

    /// <summary>SP 16's steel strength Ry, a place of its own beside Ru: the others' Ry is AISC's overstrength.</summary>
    const string RySp = "RySP";

    /// <summary>A composite column's overwrites (OW02, OW09 and OW16).</summary>
    static readonly DesignOverwrite[] CompositeFrameColumnOverwrites =
    [
        Named("DesignSect", OverwriteType.Section), Named("RHSSThk", OverwriteType.YesNo), Named("HSSWeld", OverwriteType.Choice, list: HssWelds),
        .. Numbers("AreaRatio", "LLRF", "LMajor", "LMinor", "LTB", "K1Major", "K1Minor", "K2Major", "K2Minor", "KLTB", "CmMajor", "CmMinor", "Cb", "B1Major", "B1Minor", "B2Major", "B2Minor",
            "Fy", "Pnc", "Pnt", "Mn3", "Mn2", "Vn2", "Vn3"),
        // Of other codes: Eurocode 4 and IS 11384 (OW41, OW51), CSA S16 (OW35) and Chinese 2010 (OW46), 2026-12-24. Rolled and Consider
        // Reinforcement were Yes in both saves, and stood the wrong way round until E6-EC4-a and b gave them apart (2026-12-31). ETABS kept Transfer and Side Column at
        // their places in its lists, but its table then said the one before.
        Named("FrameType", OverwriteType.FrameType), Named("Rolled", OverwriteType.YesNo), Named("ConsRebar", OverwriteType.YesNo),
        Named("SDC", OverwriteType.Choice, list: ["Super I", "Grade I", "Grade II", "Grade III", "Grade IV", "Non Seismic"]), Named("TrColType", OverwriteType.Choice, proven: false, list: ["No-Transfer", "Transfer", "Transfer-Support Wall"]),
        Named("ColLoc", OverwriteType.Choice, proven: false, list: ["Center Column", "Side Column", "Corner Column", "End Column", "Individual Column"]),
        .. Numbers("SMFDual", "MMFTop", "MMFBot", "SMF", "AFMF", "GammaOV", "Ke", "KeII", "K0", "phi_t", "alphaM", "n", "AggSize"),
        // The two whole numbers in front of Eurocode 4's own group, as its table has the two curves in front of GammaOV (E6-EC4-a and b, E6-IS-c).
        Named("BCurveYY", OverwriteType.Choice), Named("BCurveZZ", OverwriteType.Choice),
    ];

    /// <summary>The Chinese column factors a composite column's record holds a second time (OW46).</summary>
    internal static readonly string[] KeptTwice = ["MMFTop", "MMFBot", "SMF"];

    /// <summary>A composite beam's overwrites (OW01, OW08 and OW15), and since 2026-12-24 its decks, bracing, studs, live load factor,
    /// vibration items and floor size, each at its own value in OV03 to OV06 (one save for each vibration criterion). ETABS's table
    /// takes these beside a "...Cond" at User Defined. It gave no slab width back once the file was opened again, nor a cover plate's
    /// strength, a walking speed or added stud sections: those are refused by their names.</summary>
    static readonly DesignOverwrite[] CompositeFrameBeamOverwrites =
    [
        Named("DesignSect", OverwriteType.Section), Named("BeamType", OverwriteType.Choice, list: ["Composite", "NC w/ Studs", "NC w/o Studs", "Force Composite", "Fit Max Studs"]),
        Named("Shored", OverwriteType.YesNo, OverwriteForm.Own), Named("BeamFy", form: OverwriteForm.Own), Named("BeamFu", form: OverwriteForm.Own),
        // One number for the two: 1 none, 2 a cover plate (E7-PL-form, 2026-12-31), 3 a bottom tee.
        Named("CoverPlate", OverwriteType.Is, OverwriteForm.Plain, "CoverPlateType", true, "2"), Named("BottomTee", OverwriteType.Is, OverwriteForm.Plain, "CoverPlateType", true, "3"),
        Named("PlWidth", form: OverwriteForm.Plain), Named("PlThick", form: OverwriteForm.Plain), Named("BottomTeeSection", OverwriteType.Section, OverwriteForm.Plain),
        Named("phiBC", form: OverwriteForm.Plain, field: "PhiBC"), Named("phiB", form: OverwriteForm.Plain, field: "PhiB"),
        Named("ResDepth", OverwriteType.YesNo, OverwriteForm.Plain), Named("MaxDepth", form: OverwriteForm.Plain), Named("MinDepth", form: OverwriteForm.Plain),
        Named("ResWidth", OverwriteType.YesNo, OverwriteForm.Plain), Named("MaxWidth", form: OverwriteForm.Plain), Named("MinWidth", form: OverwriteForm.Plain),
        Named("MinPCCPercent", form: OverwriteForm.Own), Named("MaxPCCPercent", form: OverwriteForm.Own),
        Named("UserStudPattern", OverwriteType.YesNo, OverwriteForm.Plain), Named("SingleSegment", OverwriteType.YesNo, OverwriteForm.Own),
        // The unbraced length is one number, a length or a ratio of the beam's own; 1 is the program's own of each.
        Named("BracingC", OverwriteType.Choice, OverwriteForm.Plain, list: Bracings), Named("IsL22CAbs", OverwriteType.YesNo, OverwriteForm.Plain), Named(UnbracedC, form: OverwriteForm.Plain), Shared("ABSL22C", UnbracedC), Shared("RELL22C", UnbracedC),
        Named("Bracing", OverwriteType.Choice, list: Bracings), Named("IsL22Abs", OverwriteType.YesNo, OverwriteForm.Plain), Named(Unbraced, form: OverwriteForm.Plain), Shared("ABSL22", Unbraced), Shared("RELL22", Unbraced),
        Named("AxialForce", OverwriteType.YesNo, OverwriteForm.Own), Named("MagnifyMoments", OverwriteType.YesNo, OverwriteForm.Own),
        .. BeamLengths[2..].SelectMany(x => new[] { Named(x.How, OverwriteType.Choice, OverwriteForm.Plain, list: ["Program Determined", "Length Specified"]), Named(x.Absolute, OverwriteType.YesNo, OverwriteForm.Plain), Named(x.Place, form: OverwriteForm.Plain), Shared(x.Length, x.Place), Shared(x.Ratio, x.Place) }),
        UserDefined("LLRFCond", "LLRF"), Named("LLRF", form: OverwriteForm.Own),
        // The left side is the first of the two places: PB1 (2026-12-31), a deck and Parallel left and Perpendicular right in ETABS.
        UserDefined("DeckLeftCond", "DeckLeft"), Named("DeckLeft", OverwriteType.Deck, OverwriteForm.Own), UserDefined("DeckRightCond", "DeckRight"), Named("DeckRight", OverwriteType.Deck, OverwriteForm.Own),
        UserDefined("DeckDirLeftCond", "DeckDirLeft"), Named("DeckDirLeft", OverwriteType.Direction, OverwriteForm.Own, list: DeckDirections),
        UserDefined("DeckDirRightCond", "DeckDirRight"), Named("DeckDirRight", OverwriteType.Direction, OverwriteForm.Own, list: DeckDirections),
        // The form's b-eff each side, which its table has no field for: typed as 700 and 850 in ETABS's form, kept over a reopening (WF, 2026-12-31).
        UserDefined("BEffLeftCond", "BEffLeft"), Named("BEffLeft", form: OverwriteForm.Own), UserDefined("BEffRightCond", "BEffRight"), Named("BEffRight", form: OverwriteForm.Own),
        Named("UnifSpacing", form: OverwriteForm.Plain), Named("StudCapacity"), Named("FixedCamber", form: OverwriteForm.Plain),
        // ETABS made 1 of the fractions sent to it (OW01, OW08 and OW15); 2 to 6 written by the Engine are read as they are (DS00 to DS28, 2026-12-31).
        Named("MaxStudsPerRow", OverwriteType.Whole, OverwriteForm.Own),
        Named("DeflType", OverwriteType.Choice, list: DeflectionTypes),
        Named("PCDLLimit", form: OverwriteForm.Own), Named("SDLLLimit", form: OverwriteForm.Own), Named("LLLimit", form: OverwriteForm.Own), Named("NetLimit", form: OverwriteForm.Own),
        .. Numbers("PCDLLimitAbs", "SDLLLimitAbs", "LLLimitAbs", "NetLimitAbs"), Named("CalculateCamber", OverwriteType.YesNo, OverwriteForm.Own),
        Named("VibCriterion", OverwriteType.Choice, OverwriteForm.Own, list: ["Walking", "Rythmic", "Sensitive Equipment", "None", "Running"]),
        Named("DampingRatio", form: OverwriteForm.Own), Named("BayFreq"),
        Named("ActivityType", OverwriteType.Choice, OverwriteForm.Own, list: ["Aerobics", "Dancing", "Live Concert", "Sports Event", "Other"]),
        Named("AffectedOccCategory", OverwriteType.Choice, OverwriteForm.Own, list: ["Office or Residential", "Dining", "Weightlifting", "Rythmic Activity Only"]),
        // Of codes with creep and shrinkage (CSA S16 and Eurocode 4: OW45 and OW50, 2026-12-24).
        Named("CreepFactor", form: OverwriteForm.Own), Named("FreeShrinkStrain", form: OverwriteForm.Own), Named("ChiShrinkage", form: OverwriteForm.Own), Named("PhiShrinkage", form: OverwriteForm.Own),
        Named("OccCategory", OverwriteType.Choice, OverwriteForm.Own, list: ["Paper Office", "Electronic Office", "Residential", "Church", "Assembly", "Dining", "Exercise Room", "Shopping Mall", "Indoor Footbridge", "Outdoor Footbridge", "Other"]),
        Named("WalkAccelLimit", form: OverwriteForm.Own), Named("RhythmicAccelLimit", form: OverwriteForm.Own), Named("UStepFreq", form: OverwriteForm.Own), Named("LStepFreq", form: OverwriteForm.Own), Named("NumFreqChecked", OverwriteType.Whole, OverwriteForm.Own),
        Named("EqOrUseCAtegory", OverwriteType.Choice, OverwriteForm.Own, "EquipmentCategory", list: ["Computer System", "Lab Robots", "Class A", "Class B", "Class C", "Class D", "Class E"]), Named("VibVelocityLimit", form: OverwriteForm.Own),
        Named("f_L", form: OverwriteForm.Own, field: "SensVibFL"), Named("f_U", form: OverwriteForm.Own, field: "SensVibFU"), Named("fStep", form: OverwriteForm.Own, field: "SensVibFStep"), Named("YFactor", form: OverwriteForm.Own, field: "SensVibGamma"), Named("ModeShapeFactor", form: OverwriteForm.Own, field: "SensVibPhi"),
        // The one driving force of the form is P0 for walking and Q for running, each with its place (OV03 and OV06).
        Shared("DrivingForce", WalkingForce), Named(WalkingForce, form: OverwriteForm.Own), Named(RunningForce, form: OverwriteForm.Own),
        UserDefined("BjCond", "Bj"), Named("Bj", form: OverwriteForm.Own), UserDefined("BgCond", "Bg"), Named("Bg", form: OverwriteForm.Own),
        UserDefined("FloorLengthCond", "FloorLength"), Named("FloorLength", form: OverwriteForm.Own), UserDefined("FloorWidthCond", "FloorWidth"), Named("FloorWidth", form: OverwriteForm.Own),
        UserDefined("FreeEdgeCond", "FreeEdge"), Named("FreeEdge", OverwriteType.YesNo, OverwriteForm.Own),
        Named("AddDLLoad", form: OverwriteForm.Own), Named("AddLLLoad", form: OverwriteForm.Own), Named("ColateralLoad", form: OverwriteForm.Own),
        Named("CompSteelGirder", OverwriteType.YesNo, OverwriteForm.Plain),
        // Of BS 5950-1990 and the Chinese codes (OW40, 2026-12-24): the number of beams is the user's beside the condition at 2, User
        // Defined, and would be worked out from the spacing at 1, which no save shows.
        Shared("nEffCondition", "NeffCondition"), Named("NumEffBeams"), Named("BeamSpacing"),
        // The empty places of the record where the table has these: between the velocity limit and the lower frequency
        // (2026-12-24); no form of ETABS's has the walking speed. The plate's Fy and the long term share are what its forms saved (E7-PL-form
        // and E7-IS-form, 2026-12-31): the share stands after the plate's Fy, not after the live load factor as we had it.
        Named("PlateFy", form: OverwriteForm.Own), Named("TypeOfWalking", OverwriteType.Choice, OverwriteForm.Own, proven: false, list: ["Very Slow", "Slow", "Moderate", "Fast"]),
        Named("LongTermLLRatio", form: OverwriteForm.Own),
    ];

    /// <summary>Another code's own name for the same place, as ETABS's tables of the OW saves showed them: steel frames,
    /// composite beams and columns, and concrete frames. KMajor of a code with one length factor is AISC's K2.</summary>
    static readonly Dictionary<string, Dictionary<string, string>> OverwriteNames = new()
    {
        [SteelOverwrites] = new(StringComparer.Ordinal)
        {
            ["Ly"] = "LMajor", ["Lz"] = "LMinor", ["LLTB"] = "LTB", ["K1y"] = "K1Major", ["K1z"] = "K1Minor", ["K2y"] = "K2Major", ["K2z"] = "K2Minor", ["KMajor"] = "K2Major", ["KMinor"] = "K2Minor",
            ["MueMajor"] = "K2Major", ["MueMinor"] = "K2Minor", ["C1"] = "Cb", ["kyy"] = "CmMajor", ["kzz"] = "CmMinor", ["kzy"] = "B1Major", ["kyz"] = "B1Minor", ["kz"] = "B1Major", ["ky"] = "B1Minor",
            ["CmLT"] = "B2Major", ["k_LT"] = "B2Minor", ["BetaMMajor"] = "CmMajor", ["BetaMMinor"] = "CmMinor", ["AlphaIIMajor"] = "B2Major", ["AlphaIIMinor"] = "B2Minor",
            ["NcRd"] = "Pnc", ["NtRd"] = "Pnt", ["McyRd"] = "Mn3", ["MczRd"] = "Mn2", ["V2Rd"] = "Vn2", ["V3Rd"] = "Vn3", ["Ryn"] = "Fy", ["MbRd"] = "Mb", ["Cw"] = "Iw",
            ["Fa"] = "Pnc", ["Ft"] = "Pnt", ["Fb3"] = "Mn3", ["Fb2"] = "Mn2", ["Fv2"] = "Vn2", ["Fv3"] = "Vn3",
            ["RolledSect"] = "Rolled", ["TCamberRat"] = "CamberRat", ["BCurveXX"] = "BCurveYY", ["C1C2C3Option"] = "CFactorOption", ["PsiC2C3Option"] = "CFactorOption",
        },
        [CompositeBeamOverwrites] = new(StringComparer.Ordinal)
        {
            ["Damp3"] = "DampingRatio", // the same place, under Sensitive Equipment (OV05)
            ["C1FactorC"] = "phiBC", ["C1Factor"] = "phiB", ["Omega2FactC"] = "phiBC", ["Omega2Fact"] = "phiB", ["nFactorC"] = "phiBC", ["nFactor"] = "phiB",
        },
        [CompositeColumnOverwrites] = new(StringComparer.Ordinal)
        {
            ["Ly"] = "LMajor", ["Lz"] = "LMinor", ["K2y"] = "K2Major", ["K2z"] = "K2Minor", ["KMajor"] = "K2Major", ["KMinor"] = "K2Minor", ["DnsMajor"] = "B1Major", ["DnsMinor"] = "B1Minor",
            ["Omega1Major"] = "CmMajor", ["Omega1Minor"] = "CmMinor", ["U1Major"] = "B1Major", ["U1Minor"] = "B1Minor", ["U2Major"] = "B2Major", ["U2Minor"] = "B2Minor",
            ["Crc"] = "Pnc", ["Tr"] = "Pnt", ["Mrcx"] = "Mn3", ["Mrcy"] = "Mn2", ["Vrx"] = "Vn3", ["Vry"] = "Vn2",
        },
        [ConcreteColumnOverwrites] = ConcreteNames, [ConcreteBeamOverwrites] = ConcreteNames,
    };

    static Dictionary<string, string> ConcreteNames => new(StringComparer.Ordinal)
    {
        ["BetaMajor"] = "KMajor", ["BetaMinor"] = "KMinor", ["EtaMajor"] = "DnsMajor", ["EtaMinor"] = "DnsMinor", ["CTorsion"] = "Torsion", ["Tan(Theta)"] = "TanTheta", ["MaxAggSize"] = "AggSize",
        ["cMajor"] = "c1rMajor", ["cMinor"] = "c1rMinor", ["k1ConcCompStressLimitRatio"] = "ConcCompStressLimitRatio", ["k3SteelTensStressLimitRatio"] = "SteelTensStressLimitRatio",
        ["RebarTop"] = "LBarTop", ["RebarBot"] = "LBarBot", ["RibbedBar"] = "LRebarRibbed",
    };

    /// <summary>A name with a place of its own in some codes (2026-12-24): the overstrength of EN 1993 and Italian NTC, and IS 800's Mcr,
    /// which is the others' buckling moment.</summary>
    static readonly (string Prefix, string Code, string Key, string Item)[] CodesOwnPlaces =
    [
        (ConcreteColumnOverwrites, "Chinese", "SMF", "SMFColumn"), (ConcreteColumnOverwrites, "Chinese", "AFMF", "AFMFColumn"), // a beam's are other places
        (SteelOverwrites, "EN 1993", "Omega0", "Omega0EN"), (SteelOverwrites, "Italian NTC", "Omega0", "Omega0EN"), (SteelOverwrites, "IS 800", "Mcr", "Mb"),
        (SteelOverwrites, "SP 16", "Ry", RySp), (SteelOverwrites, "IS 800", "BCurveYY", "BCurveZZ"), (SteelOverwrites, "IS 800", "BCurveZZ", "BCurveYY"), // the major axis is ZZ there, and its curve comes first (DS18, 2026-12-31)
        (SteelOverwrites, "SP 16", "BCurveYY", "BCurveZZ"), // SP 16 has the two curves XX and YY (SAP2000's DS saves)
    ];

    /// <summary>The section classes of a steel code, by their numbers. ETABS shows Italian NTC 2018's first class as a0 (OW67) and its
    /// second as Class 2 (one set through ETABS's own API, 2026-12-31); NTC 2008's first is Class 1 (DS19, 2026-12-31).</summary>
    static string[] SectionClasses(string table) => table.Contains("Italian NTC 2018", StringComparison.OrdinalIgnoreCase) ? ["a0", "Class 2", "Class 3", "Class 4"]
        : table.Contains("IS 800", StringComparison.OrdinalIgnoreCase) ? ["Class 1 (Plastic)", "Class 2 (Compact)", "Class 3 (Semicompact)", "Class 4 (Slender)"] : ["Class 1", "Class 2", "Class 3", "Class 4"];

    /// <summary>The buckling curves of a steel code by their numbers from 1: SAP2000 26.3's saves show a0, a and b as 1 to 3 under EN 1993 and
    /// Italian NTC, and a, b and c under SP 16. IS 800's own list has no a0 either, and SP 16's ends at c: ETABS showed nothing for a fourth (DS09, 2026-12-31).</summary>
    static string[] BucklingCurves(string table) => table.Contains("SP 16", StringComparison.OrdinalIgnoreCase) ? ["a", "b", "c"] : table.Contains("IS 800", StringComparison.OrdinalIgnoreCase) ? ["a", "b", "c", "d"] : ["a0", "a", "b", "c", "d"];

    /// <summary>A code's frame types in the order of ETABS's own list, whose numbers the record holds from 1. In OW00 to OW19
    /// ETABS's table of every one of these codes showed the type at the number's place in its list.</summary>
    static readonly (string Design, string[] Codes, string[] Types)[] FrameTypeLists =
    [
        ("steel", ["Italian NTC 2008", "Italian NTC 2018"], ["DCH-MRF", "DCL-MRF", "DCH-CBF", "DCL-CBF", "DCH-EBF", "DCL-EBF", "InvPendulum", "Non Dissipative"]),
        ("steel", ["AISC 360-05", "AISC 360-10", "AISC 360-16", "AISC 360-22", "KBC 2009", "KDS 14 31 00 : 2022"], ["SMF", "IMF", "OMF", "SCBF", "OCBF", "OCBFI", "EBF", "BRBF", "STMF", "SPSW"]),
        ("steel", ["AISC ASD 89", "AISC LRFD 93", "AS 4100-1998", "AS 4100-2020", "BS 5950-2000", "NZS 3404-1997"], ["Moment Frame", "Braced Frame"]),
        ("steel", ["Chinese 2010"], ["Sway Moment Frame, SMF", "Concentrically Braced Frame, CBF", "Eccentrically Braced Frame, EBF", "Non Sway Moment Frame, NMF", "Other"]),
        ("steel", ["Chinese 2018"], ["Sway Moment Frame, SMF", "Concentrically Braced Frame, China18_CBF", "Eccentrically Braced Frame, China18_EBF", "Non Sway Moment Frame, NMF", "China18_OTHER"]),
        ("steel", ["CSA S16-14", "CSA S16-19", "CSA S16-24"], ["Type LD MRF", "Type MD MRF", "Type D MRF", "Type LD CBF(V)", "Type LD CBF(TC)", "Type LD CBF(TO)", "Type LD CBF(OT)", "Type MD CBF(V)", "Type MD CBF(TC)", "Type MD CBF(TO)", "Type MD CBF(OT)", "EBF", "Cantilever Column", "Conventional MF", "Conventional BF", "STMF", "SPSW"]),
        ("steel", ["EN 1993-1-1-2005", "EN 1993-1-1-2022"], ["DCH MRF", "DCM MRF", "DCL MRF", "DCH CBF", "DCM CBF", "DCL CBF", "DCH EBF", "DCM EBF", "DCL EBF", "InvPendulum", "Secondary", "Non Seismic"]),
        ("steel", ["IS 800-2007"], ["SMF", "OMF", "SCBF", "OCBF", "EBF", "Secondary"]),
        ("steel", ["KBC 2016"], ["General 2nd Order Elastic", "2nd Order by Amplified 1st Order Elastic", "Limited 1st Order Elastic", "Direct Analysis Method - General 2nd Order Taub Variable", "Direct Analysis Method - General 2nd Order Taub Fixed", "Direct Analysis Method - General 2nd Order Taub One", "Direct Analysis Method - 1st Order Taub Variable", "Direct Analysis Method - 1st Order Taub Fixed", "Direct Analysis Method - 1st Order Taub One"]),
        ("composite_column", ["Eurocode 4-2004", "IS 11384:2022"], ["DC High", "DC Medium", "DC Low", "Secondary"]),
        ("concrete", ["ACI 318-08", "ACI 318-11", "ACI 318-14", "ACI 318-19", "ACI 318-25", "AS 3600-09", "KBC 2009", "KBC 2016", "KDS 14 20 00:2022", "Mexican RCDF 2017"], ["Sway Special", "Sway Intermediate", "Sway Ordinary", "Non Sway"]),
        ("concrete", ["AS 3600-2018"], ["Sway Intermediate", "Sway Ordinary", "Non Sway"]),
        ("concrete", ["BS 8110-97", "Hong Kong CP 2013", "Singapore CP 65-99", "TCVN 5574-2012", "TCVN 5574-2018"], ["Sway", "Non Sway"]),
        ("concrete", ["CSA A233-14", "CSA A233-19", "CSA A233-24"], ["Ductile", "Moderate", "Conventional"]),
        ("concrete", ["Eurocode 2-2004", "EN 1992-1-1-2023"], ["DC High", "DC Medium", "DC Low", "Secondary"]),
        ("concrete", ["IS 456-2000"], ["Ductile", "Ordinary", "Non Sway"]),
        ("concrete", ["Italian NTC 2008"], ["DC High", "DC Low", "Secondary"]),
        ("concrete", ["Mexican RCDF 2004"], ["Sway Special", "Sway Ordinary", "Non Sway"]),
        ("concrete", ["NZS 3101-2006"], ["Ductile", "Limited", "Elastic", "Ordinary"]),
        ("concrete", ["TS 500-2000", "TS 500-2000(R2018)"], ["High Ductile", "Nominal Ductile", "Ordinary", "Non Sway"]),
    ];
}
