namespace CsiProMax.Model;

/// <summary>What the words of the program's text mean, for the comparison of two models (<see cref="ModelCompare"/>): D is a depth, FC
/// the concrete strength. A word that is not here is shown as the program writes it.</summary>
static class CompareWords
{
    static readonly Dictionary<string, string> Words = new(StringComparer.Ordinal)
    {
        // materials
        ["TYPE"] = "Type", ["GRADE"] = "Grade", ["WEIGHTPERVOLUME"] = "Weight per unit volume", ["SYMTYPE"] = "Directional symmetry", ["E"] = "Modulus of elasticity", ["U"] = "Poisson's ratio", ["A"] = "Coefficient of thermal expansion",
        ["FC"] = "Concrete strength f'c", ["FY"] = "Yield stress Fy", ["FU"] = "Tensile stress Fu", ["FYE"] = "Expected yield stress Fye", ["FUE"] = "Expected tensile stress Fue", ["HYSTYPE"] = "Hysteresis type", ["SSTYPE"] = "Stress-strain curve",
        ["ENERGYDEGFACT"] = "Energy degradation factor", ["STRAINATFC"] = "Strain at f'c", ["STRAINATULTIMATE"] = "Ultimate strain", ["STRAINATHARDENING"] = "Strain at onset of hardening", ["STRAINATMAXSTRESS"] = "Strain at maximum stress", ["STRAINATRUPTURE"] = "Strain at rupture",
        ["FINALSLOPE"] = "Final slope", ["TIMEDEPCONCCODE"] = "Time dependent code", ["IOTENSION"] = "Acceptance strain IO, tension", ["LSTENSION"] = "Acceptance strain LS, tension", ["CPTENSION"] = "Acceptance strain CP, tension",
        ["IOCOMPRESSION"] = "Acceptance strain IO, compression", ["LSCOMPRESSION"] = "Acceptance strain LS, compression", ["CPCOMPRESSION"] = "Acceptance strain CP, compression",
        // sections
        ["MATERIAL"] = "Material", ["SHAPE"] = "Shape", ["D"] = "Depth", ["B"] = "Width", ["TF"] = "Flange thickness", ["TW"] = "Web thickness", ["BBOTTOM"] = "Bottom flange width", ["TFBOTTOM"] = "Bottom flange thickness", ["DIS"] = "Back to back distance",
        ["AREA"] = "Area", ["AS2"] = "Shear area in 2", ["AS3"] = "Shear area in 3", ["I22"] = "Moment of inertia about 2", ["I33"] = "Moment of inertia about 3", ["J"] = "Torsional constant",
        ["AMOD"] = "Area modifier", ["A2MOD"] = "Shear area modifier in 2", ["A3MOD"] = "Shear area modifier in 3", ["JMOD"] = "Torsional constant modifier", ["I2MOD"] = "Moment of inertia modifier about 2", ["I3MOD"] = "Moment of inertia modifier about 3",
        ["MMOD"] = "Mass modifier", ["WMOD"] = "Weight modifier", ["F11MOD"] = "Membrane f11 modifier", ["F22MOD"] = "Membrane f22 modifier", ["F12MOD"] = "Membrane f12 modifier", ["M11MOD"] = "Bending m11 modifier", ["M22MOD"] = "Bending m22 modifier",
        ["M12MOD"] = "Bending m12 modifier", ["V13MOD"] = "Shear v13 modifier", ["V23MOD"] = "Shear v23 modifier", ["NOTIONALUSERVALUE"] = "Notional size", ["PROPTYPE"] = "Property type", ["MODELINGTYPE"] = "Modeling type", ["SLABTYPE"] = "Slab type",
        ["SLABTHICKNESS"] = "Thickness", ["WALLTHICKNESS"] = "Thickness", ["DECKTYPE"] = "Deck type", ["CONCMATERIAL"] = "Slab material", ["DECKMATERIAL"] = "Deck material", ["DECKSLABDEPTH"] = "Slab depth", ["DECKRIBDEPTH"] = "Rib depth",
        ["DECKRIBWIDTHTOP"] = "Rib width at top", ["DECKRIBWIDTHBOTTOM"] = "Rib width at bottom", ["DECKRIBSPACING"] = "Rib spacing", ["DECKSHEARTHICKNESS"] = "Deck shear thickness", ["DECKUNITWEIGHT"] = "Deck unit weight",
        ["SHEARSTUDDIAM"] = "Shear stud diameter", ["SHEARSTUDHEIGHT"] = "Shear stud height", ["SHEARSTUDFU"] = "Shear stud Fu",
        ["LONGBARMATERIAL"] = "Longitudinal bar material", ["CONFINEBARMATERIAL"] = "Confinement bar material", ["PATTERN"] = "Bar pattern", ["TRANSREINF"] = "Confinement", ["DESIGNCHECK"] = "Reinforcement to be", ["COVER"] = "Clear cover",
        ["COVERTOP"] = "Cover at top", ["COVERBOTTOM"] = "Cover at bottom", ["LONGBARAREA"] = "Longitudinal bar area", ["CONFINEBARAREA"] = "Confinement bar area", ["CONFINEBARSPACING"] = "Confinement bar spacing",
        ["NUMCONFINEBARS2"] = "Confinement bars in 2", ["NUMCONFINEBARS3"] = "Confinement bars in 3", ["ATI"] = "Top bars at I", ["ATJ"] = "Top bars at J", ["ABI"] = "Bottom bars at I", ["ABJ"] = "Bottom bars at J", ["STRANDAREA"] = "Strand area",
        // loads
        ["SF"] = "Scale factor", ["INITCOND"] = "Starts from", ["MASSSOURCE"] = "Mass source", ["MAXMODES"] = "Maximum number of modes", ["MINMODES"] = "Minimum number of modes", ["HYPERSTATICCASE"] = "Hyperstatic case of", ["MODALCASE"] = "Modal case",
        ["DESIGN"] = "Design use", ["NOTES"] = "Notes", ["VALUE"] = "Value", ["FVAL"] = "Value", ["FSTART"] = "Value at start", ["FEND"] = "Value at end", ["MVAL"] = "Moment", ["MSTART"] = "Moment at start", ["MEND"] = "Moment at end",
        ["RDSTART"] = "Start (part of the length)", ["RDEND"] = "End (part of the length)", ["RDIST"] = "Distance (part of the length)", ["T"] = "Temperature change", ["DIR"] = "Direction",
        ["ECC"] = "Eccentricity ratio", ["TOPSTORY"] = "Top story", ["BOTTOMSTORY"] = "Bottom story", ["SHEARCOEFF"] = "Base shear coefficient", ["HEIGHTEXPONENT"] = "Building height exponent", ["SPEED"] = "Wind speed", ["EXPOSURE"] = "Exposure",
        // objects
        ["ANG"] = "Local axis angle", ["AUTOMESH"] = "Auto mesh", ["CARDINALPT"] = "Cardinal point", ["CARDINALPOINT"] = "Cardinal point", ["LENGTHOFFI"] = "End offset at I", ["LENGTHOFFJ"] = "End offset at J", ["RIGIDZONE"] = "Rigid zone factor",
        ["MAXSTASPC"] = "Maximum station spacing", ["NPCLEARLENGTH"] = "Nonprismatic clear length", ["NPSTARTRD"] = "Nonprismatic relative distance", ["MINNUMSTA"] = "Minimum number of stations", ["MESHATINTERSECTIONS"] = "Mesh at intersections", ["RELEASE"] = "Releases", ["PIER"] = "Pier label", ["SPANDREL"] = "Spandrel label", ["OPENING"] = "Opening",
        ["OBJMESHTYPE"] = "Mesh option", ["ADDRESTRAINT"] = "Add restraints on edges", ["TRANSFORMSTIFF"] = "Stiffness follows the offsets", ["TRANSFORMSTIFFNESSFOROFFSETS"] = "Stiffness follows the offsets", ["SPRINGPROP"] = "Spring property",
        ["MATOVERWRITE"] = "Material overwrite", ["EDGECONSTRAINT"] = "Auto edge constraint", ["INCLUDEINANALYSISMESH"] = "Include in the analysis mesh", ["PROPMOD"] = "Property modifiers",
        // other
        ["CODE"] = "Design code", ["SIMILARTO"] = "Similar to", ["MASTERSTORY"] = "Master story", ["SPLICEHEIGHT"] = "Splice height", ["DAMPRATIO"] = "Damping ratio", ["TIMEVAL"] = "Values", ["METHOD"] = "Method", ["CODENAME"] = "Code", ["COLOR"] = "Color",
        ["DIA"] = "Diameter", ["VISIBLE"] = "Visible", ["BUBBLELOC"] = "Bubble", ["ISDEFAULT"] = "Default", ["INCLUDEELEMENTS"] = "Mass of the elements", ["INCLUDEADDEDMASS"] = "Additional mass", ["INCLUDELOADS"] = "Mass from load patterns",
        ["INCLUDELATERALMASS"] = "Lateral mass", ["INCLUDEVERTICALMASS"] = "Vertical mass", ["LUMPATSTORIES"] = "Lump mass at stories", ["MERGETOL"] = "Merge tolerance",
    };

    public static string Of(string word) => Words.TryGetValue(word, out var w) ? w : word;

    /// <summary>A heading of the program's text as a title: "SHELL UNIFORM LOAD SETS" is "Shell uniform load sets".</summary>
    public static string Title(string heading) => heading switch
    {
        "PIER/SPANDREL NAMES" => "Pier and spandrel labels", "GROUPS" => "Groups", "TENDON SECTIONS" => "Tendon sections", "REBAR DEFINITIONS" => "Bar sizes", "CONTROLS" => "Controls",
        "AREA CONNECTIVITIES" or "LINE CONNECTIVITIES" or "POINT COORDINATES" => "Objects with no assignment",
        _ => heading.Length > 1 && heading.ToUpperInvariant() == heading ? heading[..1] + heading[1..].ToLowerInvariant() : heading,
    };

    public static string LoadType(string type) => type switch
    {
        "FORCE" => "force", "UNIFF" => "uniform", "TRAPF" => "trapezoidal", "POINTF" => "point", "UNIFM" => "uniform moment", "TRAPM" => "trapezoidal moment", "POINTM" => "point moment", "TEMP" or "TEMPERATURE" => "temperature",
        "UNIFLOADSET" => "uniform load set", "NONUNIF" or "NONUNIFF" => "non-uniform", "GROUNDDISP" => "ground displacement", _ => type.ToLowerInvariant(),
    };

    public static string Direction(string dir) => dir switch { "GRAV" => "gravity", "GRAVPROJ" => "gravity, projected", "1" or "2" or "3" => "local " + dir, _ => "global " + dir };
}
