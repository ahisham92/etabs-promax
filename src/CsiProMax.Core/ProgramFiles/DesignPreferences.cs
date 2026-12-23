using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

// Design > (a design) > View/Revise Preferences of a model that already has them, item by item, for all eight designs of
// ETABS (Ahmed 2026-12-23, "Release once modelling options forms are completed for the 3 programs").
//
// One list says for each item its word in ETABS's text file, its field in ETABS's own table (what the form sets) and its
// place in the design's record. The reader, the form and the writer all use it, so an item is shown as the file holds it and
// written where it was read. The places come from 665 .EDB files laid beside the text ETABS wrote of the same model
// (2026-12-23): an item whose value differs between them has one place that follows it. An item that is the same in all of
// them is at the place SAP2000's own record of the same form has it, or the one its neighbours leave: ETABS has not been seen
// to change it, and the save says so (NotProven). An item with no known place is refused by its name.
//
// The choices are numbered in the order ETABS lists them in its table descriptions (etabs23-editable-fields.txt).

public static partial class EdbModel
{
    /// <summary>How an item is kept: a number, a whole number, a percentage (kept as a fraction), No and Yes as 1 and 2, a
    /// yes/no byte, a choice by its number, or the place of a material, a story or a bar size in the model's list.</summary>
    internal enum Pref { Number, Whole, Percent, YesNo, Flag, Choice, Material, Story, Bar }

    /// <summary>One item: its word, its table field, its place (a place in the record's last group is <see cref="InGroup"/>
    /// more), the codes it belongs to (null: every one) and its choices, "WORD=Table text", numbered from First. InText is false
    /// for an item ETABS's text file has no known word for: the Engine keeps it beside the text by a name of its own; Label is
    /// the form's name for one that ETABS's table has no field for either.</summary>
    internal sealed record Preference(string Word, string Key, int At, Pref How = Pref.Number, bool Proven = true, string[]? Codes = null, string[]? Choices = null, int First = 1, bool InText = true, string? Label = null)
    {
        internal bool Of(string code) => Codes is null || Codes.Any(c => code.StartsWith(c, StringComparison.OrdinalIgnoreCase));
    }

    internal const int InGroup = 1000;

    /// <summary>The preferences ETABS keeps for its masonry and composite walls beside the concrete walls', and the joists',
    /// none of which has a line in its text file: the Engine keeps their words beside the text (Kept).</summary>
    internal const string MasonryWalls = "wall_masonry", CompositeWalls = "wall_composite";
    public const string PreferencesKept = "model|DESIGN PREFERENCES OF THE FILE";

    static readonly string[] MultiResponse = ["PROGRAMDETERMINED=Program Determined", "ENVELOPES=Envelopes", "EVERYSTEP=Step-by-Step", "LASTSTEP=Last Step", "ENVELOPES-ALL=Envelopes - All", "EVERYSTEP-ALL=Step-by-Step - All"];
    static readonly string[] FrameTypes360 = ["SMF=SMF", "IMF=IMF", "OMF=OMF", "SCBF=SCBF", "OCBF=OCBF", "OCBFI=OCBFI", "EBF=EBF", "BRBF=BRBF", "STMF=STMF", "SPSW=SPSW"];
    static readonly string[] Categories = ["A=A", "B=B", "C=C", "D=D", "E=E", "F=F"];
    static readonly string[] Occupancies = ["PAPEROFFICE=Paper Office", "ELECTRONICOFFICE=Electronic Office", "RESIDENTIAL=Residential", "CHURCH=Church", "ASSEMBLY=Assembly", "DINING=Dining",
        "EXERCISEROOM=Exercise Room", "SHOPPINGMALL=Shopping Mall", "INDOORFOOTBRIDGE=Indoor Footbridge", "OUTDOORFOOTBRIDGE=Outdoor Footbridge", "OTHER=Other"];
    static readonly string[] Aisc360 = ["AISC 360"], Lrfd93 = ["AISC LRFD 93"], AciCodes = ["ACI 318"], Aci19 = ["ACI 318-19"], Bs8110 = ["BS 8110"], Aci530 = ["ACI 530"], AciOrMasonry = ["ACI 318", "ACI 530"];

    static Preference Multi(int at) => new("THDESIGN", "MultiMethod", at, Pref.Choice, true, null, MultiResponse, 0);

    /// <summary>Provision, methods, Phi and Omega of the AISC 360 codes, the same run in the steel and composite column records.</summary>
    static Preference[] Aisc360Items(int provision, int phi, int omega, int seismic, int weld, bool phiC) =>
    [
        new("PROVISION", "DesProv", provision, Pref.Choice, false, Aisc360, ["LRFD=LRFD", "ASD=ASD"]),
        new("ANALYSISMETHOD", "AnalMethod", provision + 1, Pref.Choice, false, Aisc360, ["DIRECT ANALYSIS=Direct Analysis", "EFFECTIVE LENGTH=Effective Length", "LIMITED 1ST ORDER=Limited 1st Order"]),
        new("SECONDORDERMETHOD", "SOM", provision + 2, Pref.Choice, false, Aisc360, ["GENERAL 2ND ORDER=General 2nd Order", "AMPLIFIED 1ST ORDER=Amplified 1st Order"]),
        new("STIFFNESSREDUCTIONMETHOD", "SRedMethod", provision + 3, Pref.Choice, false, Aisc360, ["TAU-B VARIABLE=Tau-b Variable", "TAU-B FIXED=Tau-b Fixed", "NO MODIFICATION=No Modification"]),
        new("PHIBAISC05", "PhiBend", phi, Codes: Aisc360, Proven: !phiC), new("PHICAISC05", "PhiComp", phi + 1, Codes: Aisc360, Proven: phiC), new("PHITYAISC05", "PhiTY", phi + 2, Codes: Aisc360, Proven: false),
        new("PHITFAISC05", "PhiTF", phi + 3, Codes: Aisc360), new("PHIVAISC05", "PhiShear", phi + 4, Codes: Aisc360, Proven: false), new("PHIVROLLEDIAISC05", "PhiShSWRI", phi + 5, Codes: Aisc360),
        new("PHITORSIONAISC05", "PhiTors", phi + 6, Codes: Aisc360, Proven: false),
        // The Omegas have words of their own only under ASD, which no text we have shows.
        new("OMEGABAISC05", "OmegaBend", omega, Codes: Aisc360, Proven: false, InText: false), new("OMEGACAISC05", "OmegaComp", omega + 1, Codes: Aisc360, Proven: false, InText: false), new("OMEGATYAISC05", "OmegaTY", omega + 2, Codes: Aisc360, Proven: false, InText: false),
        new("OMEGATFAISC05", "OmegaTF", omega + 3, Codes: Aisc360, Proven: false, InText: false), new("OMEGAVAISC05", "OmegaShear", omega + 4, Codes: Aisc360, Proven: false, InText: false),
        new("OMEGAVROLLEDIAISC05", "OmegaShSWRI", omega + 5, Codes: Aisc360, Proven: false, InText: false), new("OMEGATORSIONAISC05", "OmegaTors", omega + 6, Codes: Aisc360, Proven: false, InText: false),
        new("IGNORESEISMICCODE", "SeismicCode", seismic, Pref.YesNo, !phiC, Aisc360), new("IGNORESPECIALSEISMICLOAD", "SpSeisLoad", seismic + 1, Pref.YesNo, !phiC, Aisc360),
        new("ISDOUBLERPLATEPLUGWELDED", "PlugWelded", seismic + 2, Pref.YesNo, false, Aisc360),
        new("HSSWELDINGTYPE", "WeldingType", weld, Pref.Choice, false, Aisc360, ["ERW=ERW", "SAW=SAW"]), new("REDUCEHSSTHICKNESS", "RHSSSThick", weld + 1, Pref.YesNo, false, Aisc360),
    ];

    static readonly Preference[] WallItems =
    [
        Multi(4), new("REBARMATERIAL", "RebarMat", 2, Pref.Material), new("REBARSHEARMATERIAL", "RebarShrMat", 3, Pref.Material),
        new("RHO", "Rho", 7, Codes: AciOrMasonry), new("SDS", "Sds", 8, Codes: AciOrMasonry), new("SDC", "SDC", 5, Pref.Choice, true, Aci19, Categories), new("OMEGA0", "Omega0", 10, Codes: Aci19),
        new("I", "ImpFactor", 6, Codes: AciCodes), new("R", "R", 9, Codes: Aci19), new("CD", "Cd", 11, Codes: AciOrMasonry),
        new("CRITICALSECT", "CriticalSection", 124, Pref.Story, true, Aci19), new("IGNOREBENEFICIALPUINSPANDRELDESIGN", "IgnorePu", 17, Pref.YesNo, true, Aci19),
        new("PHI-TCTRL", "PhiTen", 28, Codes: AciCodes), new("PHI-CCTRL", "PhiCompTied", 29, Codes: AciCodes), new("PHI-SHEAR", "PhiShrTor", 30, Codes: AciCodes), new("PHI-SHEARSEIS", "PhiShrSeis", 31, Codes: AciCodes),
        new("PHI-B", "PhiTen", 28, Codes: Aci530), new("PHI-VS", "PhiShrTor", 30, Codes: Aci530), new("PMAXFACTOR", "PMax", 22, Codes: AciOrMasonry, Proven: false),
        new("GAMMASBRITISH", "GammaS", 50, Codes: Bs8110, Proven: false), new("GAMMACBRITISH", "GammaC", 51, Codes: Bs8110), new("GAMMAMBRITISH", "GammaM", 52, Codes: Bs8110, Proven: false),
        new("NUMCURVES", "NumCurves", 129, Pref.Whole), new("NUMPOINTS", "NumPoints", 130, Pref.Whole),
        new("PTMAX", "PTMax", 131), new("PCMAX", "PCMax", 132), new("IPMAX", "IPMax", 133), new("IPMIN", "IPMin", 134), new("UFLIMIT", "DCLimit", 135),
    ];

    /// <summary>The items of each design, in the order ETABS's text gives them.</summary>
    internal static readonly IReadOnlyDictionary<string, Preference[]> Preferences = new Dictionary<string, Preference[]>
    {
        ["steel"] =
        [
            Multi(2), new("FRAMETYPE", "FrameType", 6, Pref.Choice, true, Aisc360, FrameTypes360), new("SDC", "SDC", 9, Pref.Choice, true, Aisc360, Categories), new("IMPORTANCEFACTOR", "ImpFactor", 10, Codes: Aisc360),
            new("SYSTEMRHO", "Rho", 11, Codes: Aisc360), new("SYSTEMSDS", "Sds", 12, Codes: Aisc360), new("SYSTEMR", "R", 13, Codes: Aisc360), new("OMEGA0", "Omega0", 14, Codes: Aisc360), new("SYSTEMCD", "Cd", 15, Codes: Aisc360),
            .. Aisc360Items(29, 33, 40, 26, 47, false), new("AANOTIONALTOLATERALCOMBOS", "AddNotional", 49, Pref.YesNo, false, Aisc360), new("BETA", "Beta", 50, Codes: Aisc360), new("BETAOMEGA", "BetaOmega", 51, Codes: Aisc360),
            new("PHIBLRFD", "PhiBend", 59, Codes: Lrfd93), new("PHICLRFD", "PhiComp", 60, Codes: Lrfd93), new("PHITLRFD", "PhiTension", 61, Codes: Lrfd93, Proven: false), new("PHIVLRFD", "PhiShear", 62, Codes: Lrfd93),
            new("PHICANGLELRFD", "PhiCompAng", 63, Codes: Lrfd93, Proven: false),
            new("CONSIDERDEFLECTION", "CheckDefl", 133, Pref.YesNo, false), new("DLDEFLECTIONLIMIT", "DLRat", 135), new("SLDEFLECTIONLIMIT", "SDLAndLLRat", 136), new("LLDEFLECTIONLIMIT", "LLRat", 137),
            new("TLDEFLECTIONLIMIT", "TotalRat", 138), new("TLMCDEFLECTIONLIMIT", "TotalCamber", 139), new("PATTERNLLF", "PatLLF", 152), new("MAXITERATION", "MaxIter", 153, Pref.Whole), new("SRLIMIT", "DCLimit", 154),
        ],
        ["concrete"] =
        [
            Multi(1), new("CONSIDERMINECCENTRICITY", "MinEcc", 8, Pref.YesNo, false), new("DESIGNFORBCCR", "Design4BCCR", 9, Pref.YesNo, false, AciCodes), new("IGNOREBENEFICIALPUINBEAMDESIGN", "IgnorePu", 10, Pref.YesNo),
            new("NUMINTERCURVES", "NumCurves", 4, Pref.Whole), new("NUMINTERPOINTS", "NumPoints", 5, Pref.Whole), new("PATTERNLLF", "PatLLF", 140), new("UFLIMIT", "DCLimit", 141),
            new("SDC", "SDC", 22, Pref.Choice, true, AciCodes, Categories), new("OMEGA0", "Omega0", 23, Codes: ["ACI 318-1", "ACI 318-2"]), new("RHO", "Rho", 20, Codes: AciCodes), new("SDS", "Sds", 21, Codes: AciCodes),
            new("PHITENSIONCTRL", "PhiTen", 24, Codes: AciCodes), new("PHICOMPRESSIONCTRLTIED", "PhiCompTied", 25, Codes: AciCodes), new("PHICOMPRESSIONCTRLSPIRAL", "PhiCompSpir", 26, Codes: AciCodes),
            new("PHISHEARTORSION", "PhiShrTor", 27, Codes: AciCodes), new("PHISHEARSEISMIC", "PhiShrSeis", 28, Codes: AciCodes), new("PHISHEARJOINT", "PhiShrJnt", 29, Codes: AciCodes),
            new("GAMMASBRITISH", "GammaS", 41, Codes: Bs8110), new("GAMMACBRITISH", "GammaC", 42, Codes: Bs8110), new("GAMMAMBRITISH", "GammaM", 43, Codes: Bs8110),
            new("USERSTRESS", "", 124, Pref.YesNo, false), new("INITCONCRAT", "", 133), new("LLFRACTION", "", 132),
            // The allowable PT stresses, which the text has no line for (their places: BS 8110's own values in edits3 187).
            new("InitTopTen", "", 125, InText: false, Label: "Transfer: Top Fiber Tensile Stress / f'ci^(1/2)"), new("InitBotTen", "", 126, InText: false, Label: "Transfer: Bottom Fiber Tensile Stress / f'ci^(1/2)"),
            new("InitExComp", "", 127, InText: false, Label: "Transfer: Extreme Fiber Compressive Stress / f'ci"), new("FinTopTen", "", 128, InText: false, Label: "Final: Top Fiber Tensile Stress / f'c^(1/2)"),
            new("FinBotTen", "", 129, InText: false, Label: "Final: Bottom Fiber Tensile Stress / f'c^(1/2)"), new("FinExComp", "", 130, InText: false, Label: "Final: Extreme Fiber Compressive Stress / f'c"),
            new("SusExComp", "", 131, InText: false, Label: "Sustained: Extreme Fiber Compressive Stress / f'c"),
        ],
        ["composite"] =
        [
            new("PHI-B", "phib", 1, Codes: Aisc360, Proven: false), new("PHI-BCNE", "", 2, Codes: Aisc360, Proven: false), new("PHI-BCNP", "", 3, Codes: Aisc360, Proven: false), new("PHI-BCPP", "phibcpp", 4, Codes: Aisc360),
            new("PHI-V", "phiv", 5, Codes: Aisc360, Proven: false), new("PHI-C", "", 47, Codes: Aisc360, Proven: false), new("PHI-T", "", 48, Codes: Aisc360, Proven: false),
            new("SHORED", "Shored", 18, Pref.Flag, false), new("WITHAXIALFORCE", "AxialForce", 88, Pref.Flag, true, ["AISC 360-16", "AISC 360-22"]), new("%MIDDLERANGE", "MidRange", 19, Pref.Percent), new("SRLIMIT", "DCLimit", 20),
            new("MIN%COMPOSITE", "MinPCC", 93, Pref.Percent), new("MAX%COMPOSITE", "MaxPCC", 92, Pref.Percent, false), new("SINGLESEGMENT", "SingleSeg", 21, Pref.Flag, false),
            new("MINLONGSPACING", "MinLngSpc", 24), new("MAXLONGSPACING", "MaxLngSpc", 25), new("MINTRANSSPACING", "MinTrnSpc", 26), new("MAXSTUDSPERROW", "MaxStudPRow", 27, Pref.Whole),
            new("DLLIMIT", "PCDLRat", 31), new("SLLIMIT", "SDLAndLLRat", 32), new("LLLIMIT", "LLRat", 33), new("TLLIMIT", "NetRat", 34), new("CREEPFACTOR", "IeffRed", 35, Proven: false),
            new("CALCULATECAMBER", "Camber", 30, Pref.Flag, false), new("%DLCAMBER", "CamberDL", 36, Pref.Percent), new("MINDEPTHFORCAMBER", "MinBmDepth", 37), new("MINWEBTHICKFORCAMBER", "MinWebTick", 38),
            new("MINSPANFORCAMBER", "MinBmSpan", 39), new("CAMBERIGNORE", "MinCamber", 40), new("CAMBERELMIN", "MinCamOSpan", 41), new("CAMBERABSMAX", "CamAbsMax", 42), new("CAMBERRELMAX", "CamMaxRat", 43),
            new("CAMBERINTERVAL", "CamInt", 44), new("CAMBERROUNDDOWN", "CamRndDown", 45, Pref.Flag, false),
            new("%VIBLL", "VibLL", 52, Pref.Percent), new("CONSIDERFREQ", "ConsidFreq", 53, Pref.Flag, false), new("MINFREQ", "MinFreq", 54), new("CONSIDERDAMP", "MurrayDamp", 55, Pref.Flag, false), new("%INHERENTDAMP", "InherDamp", 56, Pref.Percent),
            new("VIBRATIONCRITERION", "Criteria", 57, Pref.Choice, false, Aisc360, ["WALKING=Walking", "RHYTHMIC=Rythmic", "SENSITIVEEQUIPMENT=Sensitive Equipment", "NONE=None", "RUNNING=Running"]),
            new("OCCUPANCYCATEGORY", "Occupancy", 58, Pref.Choice, false, Aisc360, Occupancies), new("DAMPINGRATIO", "Damp1", 59, Codes: Aisc360), new("WALKINGACCELERATIONLIMIT", "WalkAccel", 62, Codes: Aisc360, Proven: false),
            new("RHYTHMICACTIVITY", "RythmType", 63, Pref.Choice, false, Aisc360, ["AEROBICS=Aerobics", "DANCING=Dancing", "LIVECONCERT=Live Concert", "SPORTSEVENT=Sports Event", "OTHER=Other"]),
            new("AFFECTEDOCCUPANCYCATEGORY", "AOccupancy", 64, Pref.Choice, false, Aisc360, Occupancies), new("RHYTHMICACCELERATIONLIMIT", "AccelLimit", 65, Codes: Aisc360, Proven: false),
            new("UPPERSTEPFREQUENCY", "UpperFreq", 66, Codes: Aisc360), new("LOWERSTEPFREQUENCY", "LowerFreq", 67, Codes: Aisc360), new("NUMBERFREQUENCIES", "", 68, Pref.Whole, true, Aisc360),
            new("EQUIPMENTORUSECATEGORY", "Equipment", 69, Pref.Choice, false, Aisc360, ["COMPUTERSYSTEM=Computer System", "LABROBOTS=Lab Robots", "CLASSA=Class A", "CLASSB=Class B", "CLASSC=Class C", "CLASSD=Class D", "CLASSE=Class E"]),
            new("VIBVELOCITYLIMIT", "VelLimit", 70, Codes: Aisc360), new("WALKINGSPEED", "TypeOfWalking", 71, Pref.Choice, false, Aisc360, ["VERYSLOW=Very Slow", "SLOW=Slow", "MODERATE=Moderate", "FAST=Fast"]),
            new("SENSITIVIBFSTEP", "sensfstep", 74, Codes: Aisc360), new("SENSVIBFL", "SensVibFL", 72, Codes: Aisc360), new("SENSVIBFU", "SensVibFU", 73, Codes: Aisc360), new("SENSVIBGAMMA", "SensVibgamma", 75, Codes: Aisc360),
            new("OPTIMIZEPRICE", "OptPrice", 76, Pref.Flag), new("StudPos", "StudPos", 23, Pref.Choice, false, Aisc360, ["Middle=Middle of the Ribs", "Weak=Weak Position", "Strong=Strong Position"], 0, false), new("DrivingForce", "DrivingForce", 60, Codes: Aisc360, InText: false),
            new("STEELPRICE", "SteelPrice", 77), new("CONNECTORPRICE", "StudPrice", 78), new("CAMBERPRICE", "CamberPrice", 79),
        ],
        ["composite_column"] =
        [
            Multi(2), .. Aisc360Items(22, 26, 33, 15, 40, true),
            new("PATTERNLLF", "PatLLF", InGroup + 16, Proven: false), new("MAXITERATION", "MaxIter", InGroup + 17, Pref.Whole, false), new("SRLIMIT", "DCLimit", InGroup + 18),
        ],
        ["shear_wall"] = WallItems,
        [MasonryWalls] = WallItems,
        // B, C, T and V in the order of the other designs' factors; ETABS changed the tension one in edits3 210.
        [CompositeWalls] = [Multi(4), new("PHI-B", "PhiBending", 125, Proven: false), new("PHI-C", "PhiComp", 126, Proven: false), new("PHI-T", "PhiTen", 127), new("PHI-V", "PhiShear", 128, Proven: false)],
        ["joist"] = [new("PROVISION", "DesProv", 2, Pref.Choice, true, null, ["LRFD=LRFD", "ASD=ASD"])],
        ["slab"] =
        [
            new("PHITENACI", "PhiTen", 1, Codes: AciCodes), new("PHICOMPACI", "PhiComp", 2, Codes: AciCodes), new("PHISHEARACI", "PhiShear", 3, Codes: AciCodes),
            new("OVERWRITESHEARLAMBDAS", "OverwriteShearLambdas", 142, Pref.YesNo, false, ["ACI 318-19", "ACI 318-25"]), new("INCFLEXREBAR", "IncreaseFlexRebar", 143, Pref.Choice, false, ["ACI 318-19", "ACI 318-25"], ["No=No", "Yes=Yes"]),
            new("IGNOREBENEFICIALPUINSLABDESIGN", "IgnorePu", 140, Pref.YesNo), new("COVERTOP", "CoverTop", 112), new("COVERBOT", "CoverBot", 113), new("BARSIZE", "BarSize", 114, Pref.Bar),
            new("INNERLAYER", "InnerLayer", 118, Pref.Choice, false, null, ["A=Layer A", "B=Layer B"]), new("PTCGSTOP", "PTCGSTop", 115), new("PTCGSBOTEXT", "PTCGSBotExt", 116), new("PTCGSBOTINT", "PTCGSBotInt", 117),
            new("SLABTYPE", "SlabType", 125, Pref.Choice, false, null, ["One Way=One Way", "Two Way=Two Way"]), new("USERSTRESS", "UserStress", 126, Pref.Flag, false, null, ["No=No", "Yes=Yes"]),
            new("INITCONCRAT", "InitConcRat", 135), new("LLFRACTION", "LLFraction", 134),
            new("InitTopTen", "InitTopTen", 127, InText: false, Proven: false), new("InitBotTen", "InitBotTen", 128, InText: false, Proven: false), new("InitExComp", "InitExComp", 129, InText: false, Proven: false),
            new("FinTopTen", "FinTopTen", 130, InText: false, Proven: false), new("FinBotTen", "FinBotTen", 131, InText: false, Proven: false), new("FinExComp", "FinExComp", 132, InText: false, Proven: false), new("SusExComp", "SusExComp", 133, InText: false, Proven: false),
        ],
    };

    /// <summary>The codes whose items were laid beside ETABS's text of the same model; another code's are said to be not proven.</summary>
    internal static readonly string[] SeenCodes = ["AISC 360-10", "AISC 360-16", "AISC LRFD 93", "ACI 318-14", "ACI 318-19", "BS 8110-97", "ACI 530-11 Masonry", ProgramForms.CompositeWallCode, "SJI-2010"];
    internal static bool Seen(string kind, string code) => SeenCodes.Contains(code) || (kind, code) is ("composite", "AISC 360-05") or ("steel", "AISC 360-22");

    /// <summary>The record of a design's preferences, its masonry and composite walls' by their own codes.</summary>
    internal static Value? PreferenceRecord(Value section8, string kind)
    {
        if (kind is not (MasonryWalls or CompositeWalls)) return DesignRecord(section8, DesignRecords.First(d => d.Kind == kind).Record) is { } r && Whole(r) ? r : null;
        return section8.All("WallPreferences").Skip(1).FirstOrDefault(w => Whole(w) && w.Items![1].Text == (kind == CompositeWalls ? ProgramForms.CompositeWallCode : "ACI 530-11 Masonry"));
    }

    /// <summary>The places are those of ETABS 23.2's records; an older file's record has others.</summary>
    static bool Whole(Value r) => (r.Class, r.Format) is ("SteelPreferences", 15) or ("ConcretePreferences", 18) or ("CompositePreferences", 26) or ("CompositeColumnPreferences", 4)
        or ("SteelJoistPreferences", 4) or ("WallPreferences", 11) or ("ConcreteSlabPreferences", 16);

    internal static Value? PreferenceField(Value record, Preference p) =>
        p.At < InGroup ? record.Items!.ElementAtOrDefault(p.At) : record.Items!.LastOrDefault()?.Items?.ElementAtOrDefault(p.At - InGroup);

    /// <summary>An item as the text has it, or null when the file's value is none of the known choices.</summary>
    static string? PreferenceText(Func<Pref, List<string>> names, Value record, Preference p)
    {
        if (PreferenceField(record, p) is not { } v) return null;
        string? Named(List<string> names) => v.Number > 0 && v.Number <= names.Count ? names[(int)v.Number - 1] : null;
        return p.How switch
        {
            Pref.Number => v.Kind == Kind.Double ? Rounded(v.Double) : null,
            Pref.Percent => v.Kind == Kind.Double ? Rounded(v.Double * 100) : null,
            Pref.Whole => v.Kind == Kind.Int32 ? v.Number.ToString(CultureInfo.InvariantCulture) : null,
            Pref.YesNo => v.Kind == Kind.Int32 && v.Number is 1 or 2 ? v.Number == 2 ? "YES" : "NO" : null,
            Pref.Flag => v.Kind == Kind.Byte ? p.Choices is { } own ? WordOf(own[v.Number == 0 ? 0 : 1]) : v.Number == 0 ? "NO" : "YES" : null,
            Pref.Choice => v.Kind == Kind.Int32 && v.Number - p.First >= 0 && v.Number - p.First < p.Choices!.Length ? WordOf(p.Choices[v.Number - p.First]) : null,
            Pref.Material => Named(names(p.How)),
            Pref.Bar => Named(names(p.How)),
            Pref.Story => v.Number == 0 ? "NONE" : Named(names(p.How)),
            _ => null,
        };
    }

    /// <summary>12 digits, as ETABS's text shows 76.2 for the 76.19999999999999 a change of units leaves.</summary>
    static string Rounded(double d) => N(double.Parse(d.ToString("G12", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));

    static string WordOf(string choice) => choice[..choice.IndexOf('=')];

    internal static List<string> PreferenceNames(ProgramModel model, Pref how) => how switch
    {
        Pref.Material => Records(model.Section(2), 0).Select(r => r.Field("Name")!.Text).ToList(),
        Pref.Bar => Records(model.Section(2), 1).Select(r => r.Field("Name")!.Text).ToList(),
        _ => EdbEdits.StoryNames(model),
    };

    /// <summary>The words of a design's items as the file holds them, for the code it designs by.</summary>
    internal static List<(string Word, string Value)> PreferenceWords(ProgramModel model, string kind) => PreferenceWords(model.Section(8), how => PreferenceNames(model, how), kind);

    static List<(string Word, string Value)> PreferenceWords(Value section8, Func<Pref, List<string>> names, string kind)
    {
        if (PreferenceRecord(section8, kind) is not { } record) return [];
        var code = kind is MasonryWalls or CompositeWalls ? record.Items![1].Text : DesignCodeOf(section8, kind)?.Text ?? "";
        return Preferences[kind].Where(p => p.Of(code)).Select(p => (p.Word, Value: PreferenceText(names, record, p))).Where(x => x.Value is not null).Select(x => (x.Word, x.Value!)).ToList();
    }

    /// <summary>A design's preference lines, six items a line.</summary>
    internal static List<string[]> PreferenceLines(string keyword, string code, IEnumerable<KeyValuePair<string, string>> words)
    {
        var lines = new List<string[]> { new[] { keyword, "CODE", Q(code) } };
        lines.AddRange(words.Where(w => w.Key != "CODE").Chunk(6).Select(c => c.SelectMany(w => new[] { w.Key, E2kText.TryNumber(w.Value, out _) && w.Key is not "BARSIZE" ? w.Value : Q(w.Value) }).Prepend(keyword).ToArray()));
        return lines;
    }

    sealed partial class Writer
    {
        void PreferenceLinesOf(string kind, string keyword, string code)
        {
            List<string> Names(Pref how) => how == Pref.Story ? stories : Records(s2, how == Pref.Bar ? 1 : 0).Select(r => r.Field("Name")!.Text).ToList();
            foreach (var line in PreferenceLines(keyword, code, PreferenceWords(s8, Names, kind).Where(w => OnLine(kind, w.Word)).Select(w => KeyValuePair.Create(w.Word, w.Value)))) Line(line);
        }
    }

    /// <summary>The table field's text of an item's word ("EVERYSTEP-ALL" is Step-by-Step - All), and back; null for a text that is none of its choices.</summary>
    internal static string TableText(Preference p, string word) => p.How is Pref.YesNo or Pref.Flag ? word.Equals("YES", StringComparison.OrdinalIgnoreCase) ? "Yes" : "No"
        : p.How == Pref.Story && word == "NONE" ? "None"
        : p.Choices?.FirstOrDefault(c => WordOf(c).Equals(word, StringComparison.OrdinalIgnoreCase)) is { } c ? c[(c.IndexOf('=') + 1)..] : word;

    internal static string? WordText(Preference p, string text)
    {
        text = text.Trim();
        if (p.How is Pref.YesNo or Pref.Flag) return text.Equals("Yes", StringComparison.OrdinalIgnoreCase) || text.Equals("No", StringComparison.OrdinalIgnoreCase)
            ? p.Choices is { } own ? WordOf(own[text.Equals("Yes", StringComparison.OrdinalIgnoreCase) ? 1 : 0]) : text.ToUpperInvariant() : null;
        if (p.Choices is not null) return p.Choices.FirstOrDefault(c => c[(c.IndexOf('=') + 1)..].Equals(text, StringComparison.OrdinalIgnoreCase) || WordOf(c).Equals(text, StringComparison.OrdinalIgnoreCase)) is { } c ? WordOf(c) : null;
        if (p.How == Pref.Story && text.Equals("None", StringComparison.OrdinalIgnoreCase)) return "NONE";
        if (p.How is Pref.Material or Pref.Story or Pref.Bar) return text;
        return E2kText.TryNumber(text, out var d) ? Rounded(d) : null;
    }

    static bool HasLines(string kind) => kind is not ("joist" or MasonryWalls or CompositeWalls);
    internal static bool OnLine(string kind, string word) => HasLines(kind) && !Preferences[kind].Any(p => p.Word == word && !p.InText);

    /// <summary>The designs' preferences of an ETABS model beside its text: the joists', the masonry walls' and the composite
    /// walls', which ETABS's text file has no lines for, and the items of the others it has no word for.</summary>
    internal static List<Dictionary<string, string>> PreferencesBesideText(ProgramModel model)
    {
        var rows = new List<Dictionary<string, string>>();
        foreach (var kind in Preferences.Keys)
            if (PreferenceWords(model, kind).Where(w => !OnLine(kind, w.Word)).ToList() is { Count: > 0 } words)
                rows.Add(words.Select(w => KeyValuePair.Create(w.Word, w.Value)).Prepend(KeyValuePair.Create("Kind", kind)).ToDictionary(StringComparer.OrdinalIgnoreCase));
        return rows;
    }

    /// <summary>The design a preference table belongs to, and its items; ("", []) for a table of a code the model does not design by.</summary>
    internal static (string Kind, Preference[] Items) PreferencesOf(StructuralModel m, string table)
    {
        if (ProgramForms.Designs(m.Target).FirstOrDefault(d => table.StartsWith(d.TablePrefix, StringComparison.OrdinalIgnoreCase)) is not { } design) return ("", []);
        var code = table[design.TablePrefix.Length..];
        // The masonry tab is the masonry walls' record, also where the walls' own code is ACI 530 (edits3 207).
        var kind = design.Kind == "shear_wall" && code.StartsWith("ACI 530", StringComparison.OrdinalIgnoreCase) ? MasonryWalls
            : design.Kind == "shear_wall" && code.Equals(ProgramForms.CompositeWallCode, StringComparison.OrdinalIgnoreCase) ? CompositeWalls
            : code.Equals(ProgramForms.Code(m, design.Kind), StringComparison.OrdinalIgnoreCase) ? design.Kind : "";
        return kind.Length == 0 ? ("", []) : (kind, Preferences[kind].Where(p => p.Of(ProgramForms.CodeInFile(m.Target, code))).ToArray());
    }

    /// <summary>A design's words in the Engine's model: its lines, and what is kept beside them.</summary>
    internal static Dictionary<string, string> WordsOf(StructuralModel m, string kind)
    {
        var words = HasLines(kind) ? ProgramForms.E2kPreferences(m, kind) : new(StringComparer.OrdinalIgnoreCase);
        foreach (var (word, value) in m.Kept?.GetValueOrDefault(PreferencesKept)?.Find(r => r.GetValueOrDefault("Kind") == kind) ?? []) if (word != "Kind") words[word] = value;
        return words;
    }

    /// <summary>What the file holds for a form's fields, in the table's own words: shown where the engineer set nothing.</summary>
    internal static Dictionary<string, string> HeldValues(StructuralModel m, string table)
    {
        if (m.Target != ProgramOptions.Etabs) return [];
        var (kind, items) = PreferencesOf(m, table);
        if (items.Length == 0) return [];
        var words = WordsOf(m, kind);
        return items.Where(p => p.Key.Length > 0 && words.ContainsKey(p.Word)).ToDictionary(p => p.Key, p => TableText(p, words[p.Word]));
    }

    /// <summary>A form's row as the words of the design's own line, those the line has.</summary>
    internal static (string Kind, Dictionary<string, string> Items) HeldWords(StructuralModel m, string table, IReadOnlyDictionary<string, string> row)
    {
        if (m.Target != ProgramOptions.Etabs) return ("", []);
        var (kind, items) = PreferencesOf(m, table);
        if (items.Length == 0 || !HasLines(kind)) return ("", []);
        var line = ProgramForms.E2kPreferences(m, kind);
        return (kind, items.Where(p => p.Key.Length > 0 && line.ContainsKey(p.Word) && row.TryGetValue(p.Key, out var text) && WordText(p, text) is not null).ToDictionary(p => "e2k:" + p.Word, p => WordText(p, row[p.Key])!));
    }

    /// <summary>The same for the items ETABS's table has no field for, by the form's names.</summary>
    internal static Dictionary<string, string> HeldLabels(StructuralModel m, string kind) => m.Target != ProgramOptions.Etabs || !Preferences.TryGetValue(kind, out var items) ? []
        : WordsOf(m, kind) is var words ? items.Where(p => p.Label is not null && words.ContainsKey(p.Word)).ToDictionary(p => p.Label!, p => words[p.Word]) : [];
}

public sealed partial class EdbEdits
{
    internal static List<string> StoryNames(ProgramModel model) => StoriesOf(model).Select(s => s.Field("Name")?.Text ?? "").ToList();

    /// <summary>Writes one preference at its place, from its word.</summary>
    internal void SetDesignPreference(string kind, string code, EdbModel.Preference p, string word)
    {
        var name = $"the {EdbSave.PreferenceName(kind)} design preference {p.Word}";
        var record = EdbModel.PreferenceRecord(Model.Section(DesignSection), kind) ?? throw NoTemplate($"the {EdbSave.PreferenceName(kind)} design's preferences");
        var v = EdbModel.PreferenceField(record, p) ?? throw NoTemplate(name);
        double Num() => E2kText.TryNumber(word, out var d) ? d : throw Refused($"{name} {word}");
        switch (p.How)
        {
            case EdbModel.Pref.Number: SetDouble(v, Num()); break;
            case EdbModel.Pref.Percent: SetDouble(v, Num() / 100); break;
            case EdbModel.Pref.Whole: if (Num() != Math.Floor(Num())) throw Refused($"{name} {word}"); v.Number = (long)Num(); break;
            case EdbModel.Pref.YesNo: v.Number = word.Equals("YES", StringComparison.OrdinalIgnoreCase) ? 2 : 1; break;
            case EdbModel.Pref.Flag: v.Number = word.Equals("YES", StringComparison.OrdinalIgnoreCase) ? 1 : 0; break;
            case EdbModel.Pref.Choice:
                var at = Array.FindIndex(p.Choices!, c => c.StartsWith(word + "=", StringComparison.OrdinalIgnoreCase));
                if (at < 0) throw Refused($"{name} {word}");
                v.Number = at + p.First;
                break;
            default:
                var place = word == "NONE" && p.How == EdbModel.Pref.Story ? 0 : EdbModel.PreferenceNames(Model, p.How).FindIndex(n => n.Equals(word, StringComparison.OrdinalIgnoreCase)) + 1;
                if (place == 0 && word != "NONE") throw Refused($"{name} {word}, which the model does not have");
                v.Number = place;
                break;
        }
        // ETABS writes every item of the form at once, and with it LRFD 93's own Phi for compression and shear, which a model of
        // an older version can hold the wrong way round (J01, edits3 179).
        if (kind == "steel" && !code.StartsWith("AISC LRFD", StringComparison.OrdinalIgnoreCase) && record.Items![60] is { Double: 0.9 } c && record.Items[62] is { Double: 0.85 } s) { SetDouble(c, 0.85); SetDouble(s, 0.9); }
        if (!p.Proven || !EdbModel.Seen(kind, code)) NotProvenInEtabs(name);
        Changed();
    }
}

public static partial class EdbSave
{
    internal static string PreferenceName(string kind) => kind switch { EdbModel.MasonryWalls => "masonry wall", EdbModel.CompositeWalls => "composite wall", _ => EdbModel.DesignRecords.First(d => d.Kind == kind).Name };

    /// <summary>What the file has of the joists', masonry walls' and composite walls' preferences goes beside the text.</summary>
    static void TakePreferences(StructuralModel model, ProgramModel records) =>
        (model.Kept ??= new(StringComparer.OrdinalIgnoreCase))[EdbModel.PreferencesKept] = EdbModel.PreferencesBesideText(records);

    /// <summary>The forms' rows in the words the plan compares: an item of the code the model designs by goes from its row to
    /// its word, so a row that says what the file holds is no change. What has no known place stays in its row and is named.
    /// Gives the tables whose rows became words, for a save with nothing to write to say that the file holds them (HeldRows).</summary>
    static List<string> PreferenceRows(StructuralModel before, StructuralModel target)
    {
        // A line spaced or ordered otherwise, or that a form wrote again with the values it had, says no more than the file does
        // (AISC 360-16 with its limit of 0.95 set twice on the run copy, 2026-12-23).
        static string Lines(StructuralModel m, string? heading) => string.Join("\n", (m.Passthrough.Find(x => x.Heading == heading)?.Lines ?? []));
        var said = ProgramForms.Designs(ProgramOptions.Etabs).Where(d => d.E2kHeading is not null && Lines(before, d.E2kHeading) != Lines(target, d.E2kHeading)).Select(d => d.Name + " Preferences").ToList();
        // A model the Engine did not open from this file has nothing beside its text: it is as the file has it.
        foreach (var row in before.Kept?.GetValueOrDefault(EdbModel.PreferencesKept) ?? [])
            if (target.Kept?.GetValueOrDefault(EdbModel.PreferencesKept)?.Exists(r => r["Kind"] == row["Kind"]) != true)
            {
                if (!(target.Kept ??= new(StringComparer.OrdinalIgnoreCase)).TryGetValue(EdbModel.PreferencesKept, out var rows)) target.Kept[EdbModel.PreferencesKept] = rows = [];
                rows.Add(new(row, StringComparer.OrdinalIgnoreCase));
            }
        foreach (var kind in EdbModel.Preferences.Keys)
            foreach (var (label, value) in ProgramForms.PreferenceExtras(target, kind))
                if (EdbModel.Preferences[kind].FirstOrDefault(p => p.Label == label) is { } p && EdbModel.WordText(p, value) is { } word)
                    PutWords(target, kind, new(EdbModel.WordsOf(target, kind), StringComparer.OrdinalIgnoreCase) { [p.Word] = word });
        var tables = target.DefinitionTables ?? [];
        foreach (var table in tables.Keys.ToList())
        {
            var (kind, items) = EdbModel.PreferencesOf(target, table);
            if (items.Length == 0 || tables[table] is not [var row]) continue;
            var (words, left) = (EdbModel.WordsOf(target, kind), new Dictionary<string, string>(row));
            foreach (var (key, text) in row)
                if (text.Length == 0) left.Remove(key);
                else if (items.FirstOrDefault(p => p.Key.Length > 0 && p.Key == key) is { } p && EdbModel.WordText(p, text) is { } word) { words[p.Word] = word; left.Remove(key); }
            if (left.Count < row.Count) said.Add(table);
            if (left.Count == 0) tables.Remove(table); else tables[table] = [left];
            PutWords(target, kind, words);
        }
        // The lines in the reader's own order and spelling, so that only a value can differ.
        foreach (var d in ProgramForms.Designs(ProgramOptions.Etabs).Where(d => d.E2kHeading is not null))
            if (ProgramForms.E2kPreferences(target, d.Kind) is { Count: > 0 } now && ProgramForms.E2kPreferences(before, d.Kind) is { Count: > 0 } was && !(now.Count == was.Count && now.All(w => was.GetValueOrDefault(w.Key) == w.Value)))
                PutWords(target, d.Kind, EdbModel.WordsOf(target, d.Kind));
        return said;
    }

    static void PutWords(StructuralModel m, string kind, Dictionary<string, string> words)
    {
        var beside = words.Where(w => w.Key != "CODE" && !EdbModel.OnLine(kind, w.Key)).ToList();
        var rows = (m.Kept ??= new(StringComparer.OrdinalIgnoreCase)).TryGetValue(EdbModel.PreferencesKept, out var have) ? have : m.Kept[EdbModel.PreferencesKept] = [];
        rows.RemoveAll(r => r.GetValueOrDefault("Kind") == kind);
        if (beside.Count > 0) rows.Add(beside.Prepend(KeyValuePair.Create("Kind", kind)).ToDictionary(StringComparer.OrdinalIgnoreCase));
        if (ProgramForms.Designs(ProgramOptions.Etabs).FirstOrDefault(d => d.Kind == kind)?.E2kHeading is null) return;
        var design = ProgramForms.Design(ProgramOptions.Etabs, kind);
        var section = m.Passthrough.Find(x => x.Heading == design.E2kHeading);
        if (section is null || !words.TryGetValue("CODE", out var code)) return;
        var order = EdbModel.Preferences[kind].Select(p => p.Word).ToList();
        section.Lines.RemoveAll(l => E2kText.Tokenize(l) is { Count: > 0 } t && t[0] == design.E2kKeyword);
        section.Lines.InsertRange(0, EdbModel.PreferenceLines(design.E2kKeyword!, code, words.Where(w => EdbModel.OnLine(kind, w.Key)).OrderBy(w => order.IndexOf(w.Key) is var i and >= 0 ? i : 999)).Select(l => "  " + string.Join("  ", l)));
    }

    /// <summary>After another code is picked the file shows that code's own values: an item the Engine left as it was follows it.</summary>
    static void PreferencesAfterCode(StructuralModel before, StructuralModel target, StructuralModel back)
    {
        foreach (var d in ProgramForms.Designs(ProgramOptions.Etabs).Where(d => d.E2kHeading is not null))
        {
            var (was, now, file) = (ProgramForms.E2kPreferences(before, d.Kind), ProgramForms.E2kPreferences(target, d.Kind), ProgramForms.E2kPreferences(back, d.Kind));
            if (was.GetValueOrDefault("CODE") == now.GetValueOrDefault("CODE") || file.Count == 0) continue;
            foreach (var (word, value) in now) if (word != "CODE" && was.GetValueOrDefault(word) != value) file[word] = value;
            file["CODE"] = now["CODE"];
            foreach (var (word, value) in EdbModel.WordsOf(target, d.Kind)) if (!EdbModel.OnLine(d.Kind, word) && word != "CODE") file[word] = value;
            PutWords(target, d.Kind, file);
        }
    }

    /// <summary>Each preference changed in the Engine: a step of its own.</summary>
    static void PreferencePlan(StructuralModel was, StructuralModel now, List<string> lineDiffs, HashSet<string> taken, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        foreach (var kind in EdbModel.Preferences.Keys)
        {
            var (a, b) = (EdbModel.WordsOf(was, kind), EdbModel.WordsOf(now, kind));
            var design = ProgramForms.Designs(ProgramOptions.Etabs).FirstOrDefault(d => d.Kind == kind);
            var code = kind switch { EdbModel.CompositeWalls => ProgramForms.CompositeWallCode, EdbModel.MasonryWalls => "ACI 530-11 Masonry", _ => ProgramForms.CodeInFile(ProgramOptions.Etabs, ProgramForms.Code(now, kind)) };
            var otherCode = design?.E2kKeyword is not null && a.GetValueOrDefault("CODE") != b.GetValueOrDefault("CODE");
            foreach (var word in a.Keys.Union(b.Keys, StringComparer.OrdinalIgnoreCase).ToList())
            {
                var (from, to) = (a.GetValueOrDefault(word), b.GetValueOrDefault(word));
                if (word == "CODE" || from == to || from is not null && to is not null && SameValue(from, to)) continue;
                if (to is null && (otherCode || !EdbModel.OnLine(kind, word))) continue;
                if (to is not null && EdbModel.Preferences[kind].FirstOrDefault(p => p.Word.Equals(word, StringComparison.OrdinalIgnoreCase) && p.Of(code)) is { } p)
                    Do($"{PreferenceName(kind)} design preference {word} {to}", e => e.SetDesignPreference(kind, code, p, to));
                else No($"the {PreferenceName(kind)} design preference {word} {to ?? "(removed)"}");
            }
            if (design?.E2kKeyword is { } keyword) taken.UnionWith(lineDiffs.Where(x => x.Contains($": {keyword} ", StringComparison.Ordinal)));
        }
    }

    /// <summary>The preferences ETABS's text has no lines for, read back from the written file.</summary>
    static IEnumerable<string> PreferencesBesideTextDifferences(StructuralModel target, ProgramModel written)
    {
        foreach (var row in target.Kept?.GetValueOrDefault(EdbModel.PreferencesKept) ?? [])
            foreach (var (word, value) in EdbModel.PreferenceWords(written, row["Kind"]))
                if (row.TryGetValue(word, out var want) && want != value && !SameValue(want, value))
                    yield return $"the {PreferenceName(row["Kind"])} design preference {word} is {value} in the file, {want} in the Engine";
    }
}
