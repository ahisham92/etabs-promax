using System.Text;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The frame and shell elements of ETABS's analysis model (the run's .Y_ file), as the solver used them: joints,
/// section properties, modifiers, end offsets and loads. With the joint displacements ETABS solved for (the .Y files)
/// they give each element's forces without asking the program for them (<see cref="SolvedFrames"/>,
/// <see cref="SolvedShells"/>).
///
/// Why (Ahmed 2026-12-23: "you click run then it returns the results in no time"): ETABS keeps no frame or shell
/// forces for its linear load cases. It works them out again on every read, and handing his model's shell forces over
/// takes 5 to 14 s a load case. Everything it uses for that is in its own files.
///
/// Earlier attempts (2026-12-06) were off by up to 1.9% because each element's section was guessed from where it lies.
/// Here every value is the one written in the element's own record. A record that is not laid out as the ones proven
/// against ETABS (releases, springs at the ends, layered or thick shells, a load of a kind not met yet) is named in
/// <see cref="Frame.Why"/> or <see cref="Shell.Why"/> and its element is left to the program.
///
/// The record layouts were learnt from the files of ETABS 23.2 runs. Lists start with int32 2001, 1, 2, a byte 1 and a
/// count, then for each record its tag, size and bytes.
/// </summary>
public sealed class SolvedMembers
{
    /// <summary>A material: elastic modulus, shear modulus, Poisson's ratio, thermal expansion, weight per volume.</summary>
    public sealed record Material(string Name, double E, double G, double Nu, double Alpha, double Weight, string? Why)
    {
        /// <summary>It works along one direction only, as a tendon's.</summary>
        public bool Uniaxial { get; init; }
        /// <summary>Its mass per volume, which stands beside its weight (RS8 of SAP2000 26.3, 2027-01-01).</summary>
        public double Mass { get; init; }
        /// <summary>What it does in the plane of a shell where it is not the same all ways, along the shell's axes; null for an isotropic one.</summary>
        internal SolvedSheet? Sheet { get; init; }
        /// <summary>What each stress (11, 22, 33, 12, 13, 23) strains one by that is not the same all ways, six by six, and what a degree does; null for an isotropic or uniaxial one.</summary>
        internal (double[,] Strain, double[] Warmth)? Ways { get; init; }
        /// <summary>What a shell's stiffness is a share of: E over 1 less the square of Poisson's ratio, or 1 where <see cref="Sheet"/> holds the stiffness itself.</summary>
        internal double Flat => Sheet is null ? E / (1 - Nu * Nu) : 1;
        internal double Skew => Sheet?.C33 ?? (1 - Nu) / 2;
        internal double Alpha2 => Sheet?.Alpha2 ?? Alpha;
        internal double AlphaS => Sheet?.AlphaS ?? 0;

        /// <summary>A plain shell's shear stiffnesses across it, along axes 1 and 2 and what ties them, with its two modifiers.</summary>
        public (double One, double Two, double Both) Across(double one, double two) => Sheet is { } s ? (s.G13 * one, s.G23 * two, s.Both * Math.Sqrt(one * two)) : (G * one, G * two, 0);

        /// <summary>The three strains three forces of a shell make where its material is not the same all ways or where nothing of it bends; null for any other.</summary>
        public (double, double, double)? Strained(double[] mods, int from, double size, double a, double b, double c)
        {
            if (mods[from] == 0 && mods[from + 1] == 0 && mods[from + 2] == 0) return (0, 0, 0);
            return Sheet?.Strained(size, mods, from, a, b, c);
        }
    }

    /// <summary>A frame section with its modifiers applied (<c>Weight</c>: per length, of its material).</summary>
    public sealed record Section(string Name, int Material, double A, double As2, double As3, double J, double I22, double I33, double WeightPerLength, string? Why)
    {
        /// <summary>A tendon's section: its elements carry a force along them and their own weight between their joints, and do not bend from one to the next.</summary>
        public bool Tendon { get; init; }
        /// <summary>Its mass per length, with its modifier.</summary>
        public double MassPerLength { get; init; }
        /// <summary>Its product of inertia, for the moment about each of axes 2 and 3 that the other's bending gives (an angle on its legs); 0 for a section alike on both sides of an axis.</summary>
        public double I23 { get; init; }
        /// <summary>The segments of a nonprismatic one: its section at each end (a place in <see cref="Sections"/>), its length, whether that is a share of what the fixed
        /// lengths leave, and by which root (1 to 3) its stiffness about axes 3 and 2 goes from one end to the other; null for a prismatic one.</summary>
        public (int From, int To, bool Shared, double Length, int Root33, int Root22)[]? Segments { get; init; }
    }

    /// <summary>
    /// A shell section: its thicknesses, its six stiffness modifiers (f11 f22 f12 m11 m22 m12) and its weight per area;
    /// for a thick one also the modifiers of its two transverse shears.
    /// </summary>
    public sealed record ShellSection(string Name, int Material, double Thickness, double BendingThickness, double[] Modifiers, double WeightPerArea, string? Why, bool Thick = false, double Shear13 = 1, double Shear23 = 1)
    {
        /// <summary>Its mass per area, with its modifier.</summary>
        public double MassPerArea { get; init; }
        /// <summary>The layers of a layered one, from axis 3's start up, which is another element than a plain shell (<see cref="SolvedLayers"/>); null for a plain one.</summary>
        internal SolvedLayers.Layer[]? Layers { get; init; }
        /// <summary>It only stretches.</summary>
        public bool Membrane { get; init; }
        /// <summary>That it is a layered one.</summary>
        public bool Layered => Layers is not null;
    }

    public enum LoadKind { SelfWeight, Force, Moment, Temperature, Unknown, Point, PointMoment, Strain, Strained, Target, Corners, Pore }

    /// <summary>
    /// A load on an element: its 0-based pattern, its direction (local when <see cref="Global"/> is false: 0, 1, 2 for
    /// axes 1, 2, 3 or X, Y, Z) and its values at fractions of the length (one value for self weight and temperature).
    /// </summary>
    public sealed record Load(LoadKind Kind, int Pattern, bool Global, int Axis, double[] Values, double[] At);

    /// <summary>
    /// A frame element: joints (0-based), section, axis angle, output segments, end offsets and loads.
    /// <see cref="Rigid"/> is how much of each offset does not bend (0 to 1); <see cref="Springs"/> what holds each end to
    /// its joint along and about axes 1, 2 and 3 (I's six, then J's; infinity where it is fixed, 0 where it is let go),
    /// null when it is fixed all round; <see cref="Modifiers"/> its own property modifiers (A, As2, As3, J, I22, I33, mass, weight) or null; <see cref="Let"/> that the record says an end is not fixed all round, before it is known how.
    /// </summary>
    public sealed record Frame(string Name, int I, int J, int Section, double Angle, int Segments, bool Beam, double OffsetI, double OffsetJ, Load[] Loads, string? Why)
    {
        public double Rigid { get; init; }
        public double[]? Springs { get; init; }
        public double[]? Modifiers { get; init; }
        public bool Let { get; init; }
        /// <summary>Its section is mirrored about its own axis 2.</summary>
        public bool Mirrored { get; init; }
        /// <summary>It has hinges and nothing else that is not known (<see cref="LetHinges"/>).</summary>
        public bool Hinged { get; init; }
        /// <summary>How far its ends are from its joints, along X, Y and Z, I and then J, where the program moves its stiffness there (an insertion point with "transform frame stiffness"); null for none.</summary>
        public double[]? Away { get; init; }
        /// <summary>The values of a nonprismatic section at the element's two ends, and by which root its bending stiffness about axes 3 and 2 goes from one to the other; null for an even one.</summary>
        internal SolvedVaried.Ends? Varies { get; init; }
        /// <summary>Its section is the same from end to end.</summary>
        public bool Even => Varies is null;
        /// <summary>How its mass at each end stands to half of an even member's with the section at its start.</summary>
        public double MassShare(Section s, int end) => Varies is not { } v ? 1 : (end == 0 ? 3 * v.I.MassPerLength + v.J.MassPerLength : v.I.MassPerLength + 3 * v.J.MassPerLength) / 4 / s.MassPerLength;
    }

    /// <summary>A shell element: 3 or 4 joints round its edge, section, local axes (9 values; null for the global ones) and loads.</summary>
    public sealed record Shell(string Name, int[] Joints, int Section, double[]? Axes, Load[] Loads, string? Why)
    {
        /// <summary>How far each of its corners is from its joint, along X, Y and Z (an area offset); null for none.</summary>
        public double[]? Away { get; init; }
        /// <summary>The modifier of its mass, where the area has modifiers of its own (a layered one).</summary>
        public double Mass { get; init; } = 1;
        /// <summary>The modifier of its weight, likewise; a nonlinear case of SAP2000's does without it (RS18's NZ, 26.3, 2027-01-01).</summary>
        public double Weight { get; init; } = 1;
        /// <summary>
        /// Its loads as SAP2000 takes them for the stresses and strains it lists of a layered shell in a time history: the first load of the shell with what the history has of the first
        /// load pattern of the model, the second with that of the second, whichever pattern each belongs to (RS27 and RS31, 26.3, 2027-01-02). Null for one that is not layered.
        /// </summary>
        public Load[]? InHistory { get; init; }
    }

    /// <summary>
    /// A solid of eight joints (1 to 4 its first face, 5 to 8 the one across; 2 along the first axis from 1, 3 along the second), its material, and the
    /// loads the program put on it. <see cref="Why"/> says why it is not worked out.
    /// </summary>
    /// <remarks><see cref="Bends"/>: its property has the incompatible bending modes, as a new one has. A pressure is on the face <see cref="Load.Axis"/>, 1 to 6.</remarks>
    public sealed record Solid(string Name, int[] Joints, int Material, Load[] Loads, string? Why, bool Bends = true)
    {
        /// <summary>Its local axes 1, 2 and 3, a row each, which its stresses are given along; null for the building's.</summary>
        public double[]? Axes { get; init; }
        /// <summary>What its material makes of a strain along the building's axes, of one unlike along its axes; null for one that is alike.</summary>
        public MaterialLaw? Law { get; init; }
    }

    /// <summary>
    /// A plane area of a Plane-Stress or Plane-Strain section: its three or four joints round it, its own axes (the first and second a row each, then the
    /// third), its material and thickness, and the loads on it. <see cref="Strain"/>: it cannot move out of its plane; <see cref="Bends"/>: it has the incompatible bending modes.
    /// </summary>
    public sealed record Plane(string Name, int[] Joints, double[] Axes, int Material, double Thickness, bool Strain, bool Bends, Load[] Loads, string? Why)
    {
        /// <summary>What its material makes of a strain along the area's own axes, of one unlike along its axes; null for one that is alike.</summary>
        public MaterialLaw? Law { get; init; }
    }

    /// <summary>The plane areas, in the file's order.</summary>
    public List<Plane> Planes { get; } = [];

    /// <summary>The solids, in the file's order.</summary>
    public List<Solid> Solids { get; } = [];

    public List<string> JointNames { get; } = [];
    /// <summary>X, Y and Z of each joint, one after the other.</summary>
    public double[] Xyz { get; private set; } = [];
    public List<string> Patterns { get; } = [];
    public List<Material> Materials { get; } = [];
    public List<Section> Sections { get; } = [];
    public List<ShellSection> ShellSections { get; } = [];
    /// <summary>The frame elements of the model's own frames (the ties ETABS makes along mesh edges are left out), with their place in the file.</summary>
    public List<(int Index, Frame Frame)> Frames { get; } = [];
    public List<Shell> Shells { get; } = [];
    /// <summary>The frame elements that are no frame of the model, by their place in the file: the ties ETABS makes along mesh edges, "@LC-45-3-1" for the third edge of shell element 45.</summary>
    public List<(int Index, string Name, int I, int J)> Ties { get; } = [];
    /// <summary>
    /// Whether a frame ends at each joint: one of the model's own, or one of the ties ETABS makes along mesh edges, which
    /// hold a wall's corner as well (Ahmed's large model, 2026-12-23: 4,741 wall elements differed until they counted).
    /// </summary>
    public bool[] Framed { get; private set; } = [];

    /// <summary>
    /// The kinds of record in the file that none of the files proven so far has (tendons, springs of a kind not met):
    /// what they do to the elements round them is not known, so a SAFE run with one checks every load case.
    /// </summary>
    public List<int> Unmet { get; } = [];
    /// <summary>Whether a SAFE run has a section or material that only ETABS's or SAP2000's own numbers have shown (<see cref="LeaveAway"/>): every load case is checked there too.</summary>
    public bool Assumed { get; private set; }
    private static readonly HashSet<int> Met = [0xBB80, TagJoint, 0x4A39, 0x1B5A, TagFrame, TagShell, 0x1B5B, TagPattern, TagMaterial, TagSection, TagShellSection];

    private const string Released = "it has end releases or a spring at its end", Within = "it has springs, hinges or tendons";
    private const int Hinge = 22002; // in the second list of a frame's record, one for each hinge (RS7, 2027-01-01)

    /// <summary>
    /// SAP2000 takes a hinge as rigid in a linear static load case, so its frame is an elastic one there: all 5,580 values of its seventeen frames, fifteen
    /// with hinges, are its own in RS7 (SAP2000 26.3, 2027-01-01). Nothing is said of its modes, or of a case that goes on from a nonlinear one.
    /// </summary>
    public void LetHinges()
    {
        for (var k = 0; k < Frames.Count; k++)
            if (Frames[k].Frame is { Hinged: true, Let: false } f) Frames[k] = (Frames[k].Index, f with { Why = null });
    }

    /// <summary>
    /// Fills in the end releases of the elements whose record says they have some, from what the model itself has for the
    /// frame: this is for a record that says so in a way not met yet; the others are read from the record itself. A frame cut by the mesh
    /// has them at its own two ends, so on its first piece and its last. An element that says it has some, and whose frame
    /// is not known or has none there, is left to the program.
    /// </summary>
    /// <param name="ends">A frame object's twelve springs by its name in the program (see <see cref="Frame.Springs"/>), or null.</param>
    /// <returns>How many elements it was filled in for.</returns>
    public int GiveReleases(Func<string, double[]?> ends)
    {
        static (string Object, int Piece) Of(string name) => name.LastIndexOf('-') is > 0 and var at && int.TryParse(name.AsSpan(at + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? (name[..at], n) : (name, 0);
        var last = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (_, f) in Frames) { var (o, n) = Of(f.Name); last[o] = Math.Max(last.GetValueOrDefault(o), n); }
        var filled = 0;
        for (var k = 0; k < Frames.Count; k++)
        {
            var (index, f) = Frames[k];
            if (!f.Let || f.Hinged) continue;
            // a frame that is not cut can have a dash in a name of its own
            var (o, n) = Of(f.Name);
            var whole = ends(f.Name);
            if (whole is null && n == 0 || (whole ?? ends(o)) is not { Length: 12 } all) continue;
            var own = all.Select((s, i) => whole is not null || (i < 6 ? n == 1 : n == last[o]) ? s : double.PositiveInfinity).ToArray();
            if (own.All(double.IsPositiveInfinity) || own.Any(s => !(s >= 0))) continue;
            Frames[k] = (index, f with { Springs = own, Let = false, Why = null });
            filled++;
        }
        return filled;
    }

    /// <summary>
    /// A load on a joint of the analysis model: its place among the joints, its 0-based pattern, its direction (0 to 5 for forces along and
    /// moments about X, Y and Z) and its value; an axis of -1 is a load of a kind not met yet. The loads the program shares out over the
    /// mesh itself (a seismic load by the joints' masses) are read here too, since the program solves with them.
    /// </summary>
    public sealed record JointLoad(int Joint, int Pattern, int Axis, double Value)
    {
        /// <summary>A joint that is moved, which is no force and so has an axis of -1: which way (0 to 5 as the axis) and how far (the supports DS and DR of RS26, SAP2000 26.3, 2027-01-01).</summary>
        public (int Way, double By)? Moves { get; init; }
    }

    /// <summary>The loads on the joints, as the program solved for them (ETABS 23.2's and SAP2000 26.3's files, 2026-12-31).</summary>
    public List<JointLoad> JointLoads { get; } = [];

    /// <summary>The joints that have axes of their own: each one's three, a row each, in the building's. The program lists a joint's movements, its reactions and what members put
    /// on it along them (RSK2's joint 2, SAP2000 26.3, 2027-01-01).</summary>
    public Dictionary<int, double[]> JointAxes { get; } = [];

    /// <summary>A joint's six values, along and about the building's axes, as the program lists them; the same array where the joint has no axes of its own.</summary>
    public double[] Shown(int joint, double[] six)
    {
        if (!JointAxes.TryGetValue(joint, out var r)) return six;
        var o = (double[])six.Clone();
        for (var k = 0; k < 6; k++) { int f = k / 3 * 3, a = 3 * (k % 3); o[k] = r[a] * six[f] + r[a + 1] * six[f + 1] + r[a + 2] * six[f + 2]; }
        return o;
    }

    private const int TagJointHeld = 0x1B5A, LoadJoint = 6001, LoadMoved = 6002;

    /// <summary>
    /// Each joint has a second record: its place, its six fixities, then its lists of what is on it, the first one its loads. A joint
    /// whose record is laid out another way counts as loaded in a way not met, in every pattern (a pattern of -1).
    /// </summary>
    private void ReadJointLoads(byte[] b, List<(int At, int Size)> records)
    {
        foreach (var (at, size) in records)
        {
            var end = at + size;
            var (_, q) = Str(b, at + 16);
            // one with axes of its own has them first
            double[]? axes = null;
            if (q + 89 <= end && I32(b, q + 1) == 3 && I32(b, q + 5) == 3) { axes = [.. Enumerable.Range(0, 9).Select(k => F64(b, q + 9 + 8 * k))]; q += 72; }
            var joint = q + 17 <= end && I32(b, q + 9) == 1 ? I32(b, q + 13) - 1 : -1;
            if (axes is not null && joint >= 0) JointAxes[joint] = axes;
            var lists = b.AsSpan(q, end - q).IndexOf(new byte[] { 0xD6, 0x07, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0 });
            List<(int Tag, int At, int Size)> loads = [];
            var p = q + lists;
            if (joint < 0 || joint >= JointNames.Count || lists < 0 || !Nested(b, ref p, end, loads)) { JointLoads.Add(new(joint, -1, -1, 0)); continue; }
            foreach (var (tag, t, n) in loads)
            {
                int pattern = n >= 12 ? I32(b, t + 8) - 1 : -1, dir = n >= 16 ? I32(b, t + 12) : 0;
                var met = tag == LoadJoint && n == 32 && I32(b, t) == 1 && I32(b, t + 4) == 1 && pattern >= 0 && pattern < Patterns.Count && dir is (>= 11 and <= 16) or (>= 21 and <= 26) && Zero(b, t + 16, 8);
                if (met && dir < 20)
                {
                    // along or about the joint's own axes (RSK2's JL1 to JL6, SAP2000 26.3, 2027-01-01)
                    for (var k = 0; k < 3; k++) JointLoads.Add(new(joint, pattern, (dir - 11) / 3 * 3 + k, F64(b, t + 24) * (axes ?? [1, 0, 0, 0, 1, 0, 0, 0, 1])[3 * ((dir - 11) % 3) + k]));
                    continue;
                }
                if (tag == LoadMoved && n == 36 && I32(b, t + 32) == 1 && I32(b, t) == 2 && I32(b, t + 4) == 1 && pattern >= 0 && pattern < Patterns.Count && dir is (>= 11 and <= 16) or (>= 21 and <= 26) && Zero(b, t + 16, 8))
                {
                    var by = F64(b, t + 24);
                    for (var k = 0; k < (dir < 20 ? 3 : 1); k++)
                        JointLoads.Add(new(joint, pattern, -1, 0) { Moves = dir > 20 ? (dir - 21, by) : ((dir - 11) / 3 * 3 + k, by * (axes ?? [1, 0, 0, 0, 1, 0, 0, 0, 1])[3 * ((dir - 11) % 3) + k]) });
                    continue;
                }
                JointLoads.Add(met ? new(joint, pattern, dir - 21, F64(b, t + 24)) : new(joint, pattern < Patterns.Count ? pattern : -1, -1, 0));
            }
        }
    }

    private const int TagJoint = 0x2AF9, TagFrame = 0x1B59, TagShell = 0x1B60, TagPattern = 0x1F41, TagSection = 0x2329, TagShellSection = 0x232B, TagMaterial = 0x232D, TagSolid = 0x1B5F, TagSolidSection = 0x233C, TagPlane = 0x1B5E, TagPlaneSection = 0x233B, TagJointPattern = 0x1389;
    private const int LoadSelfWeight = 6003, LoadTemperature = 6004, LoadStrain = 6005, LoadDeformed = 6012, LoadTarget = 6013, LoadPoint = 6006, LoadDistributed = 6007, LoadPressure = 6008, LoadPore = 6009, LoadArea = 6011;

    private static readonly byte[] ListHeader = [0xD1, 0x07, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0, 1];
    /// <summary>What every element record has after its geometry: int32 44001 and 1.</summary>
    private static readonly byte[] Body = [0xE1, 0xAB, 0, 0, 1, 0, 0, 0];
    /// <summary>Where a frame's record says whether its fixities follow, from the end of its name.</summary>
    private const int NoFixities = 112;


    /// <summary>Reads the analysis model; throws <see cref="InvalidDataException"/> when it is not laid out as ETABS 23.2 writes it.</summary>
    /// <param name="path">The .Y_ file.</param>
    public static SolvedMembers Open(string path)
    {
        var b = File.ReadAllBytes(path);
        var m = new SolvedMembers();
        try { m.Read(b); }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or OverflowException)
        { throw new InvalidDataException("The analysis model file is not laid out as expected: " + ex.Message, ex); }
        return m;
    }

    /// <summary>Only the joints, their names and X, Y, Z one after the other, for what needs no element (the elements take most of the time).</summary>
    public static (List<string> Names, double[] Xyz) OpenJoints(string path)
    {
        var b = File.ReadAllBytes(path);
        var m = new SolvedMembers();
        try { m.ReadJoints(b, Lists(b)); }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or OverflowException)
        { throw new InvalidDataException("The analysis model file is not laid out as expected: " + ex.Message, ex); }
        return (m.JointNames, m.Xyz);
    }

    private const int TagLink = 0x1B5B, TagHinge = 9022;

    /// <summary>
    /// A link of the analysis model: one drawn, or one the program makes for a spring, a panel zone or a hinge ("~10"). Its local
    /// axes 1, 2 and 3, one after the other, and its two joints. One made for an area spring is laid out another way that has not been
    /// read yet: it keeps its place in the order, with no axes and joints of -1.
    /// </summary>
    public sealed record Link(string Name, double[] Axes, int I, int J)
    {
        /// <summary>The place, from 1, of the hinge this link stands for in <see cref="OpenHinges"/>; 0 when it is none.</summary>
        public int Hinge { get; init; }
        /// <summary>The kind of its property: the number the program's file gives the kind, such as 9008 for a gap and 9009 for a hook; 0 when it was not found.</summary>
        public int Kind { get; init; }
        /// <summary>Whether it only holds one way along its axis, so that Ritz vectors can start from it.</summary>
        public bool OneWay => Kind is 9008 or 9009;
    }

    /// <summary>
    /// The names of the hinges the program made on the frames ("C2H1", its table's GenHinge), in the order the links name them by;
    /// empty when there are none or they could not be read. Learnt from the run RS1P of ETABS 23.2 (2026-12-31).
    /// </summary>
    public static List<string> OpenHinges(string path)
    {
        var b = File.ReadAllBytes(path);
        try { return [.. (Lists(b).GetValueOrDefault(TagHinge) ?? []).Select(r => Str(b, r.At + 20).Text)]; }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or OverflowException) { return []; }
    }

    /// <summary>
    /// The functions of the analysis model by name: after the name a mark, how many points, their times, and as many values.
    /// A list of its own that <see cref="Lists"/> does not look for, so each record is found by its mark (RS1P and RS2N of 2026-12-31).
    /// </summary>
    public static Dictionary<string, (double[] Times, double[] Values)> OpenFunctions(string path)
    {
        var b = File.ReadAllBytes(path);
        var found = new Dictionary<string, (double[], double[])>(StringComparer.OrdinalIgnoreCase);
        ReadOnlySpan<byte> mark = [0x39, 0x4a, 0, 0], after = [1, 0x51, 0x46, 0, 0, 1, 0, 0, 0];
        for (int at = 0, next; (next = b.AsSpan(at).IndexOf(mark)) >= 0; at += next + 1)
        {
            int p = at + next, letters = p + 24 <= b.Length ? I32(b, p + 20) : 0, q = p + 24 + 2 * letters;
            if (letters is < 1 or > 256 || q + 13 > b.Length || !b.AsSpan(q, 9).SequenceEqual(after)) continue;
            var count = I32(b, q + 9);
            if (count < 1 || count > (b.Length - q) / 16 || q + 17 + 16L * count > b.Length || I32(b, q + 13 + 8 * count) != count) continue;
            double[] Values(int from) => [.. Enumerable.Range(0, count).Select(k => F64(b, from + 8 * k))];
            found.TryAdd(System.Text.Encoding.Unicode.GetString(b, p + 24, 2 * letters).Trim(), (Values(q + 13), Values(q + 17 + 8 * count)));
        }
        return found;
    }

    /// <summary>
    /// The links in the analysis model's order, which is the order of their forces in the result files; null when the file does
    /// not have them as found in ETABS 23.2's (the run RS1 of 2026-12-31: 218 links, nine of them drawn). Empty when it has none.
    /// </summary>
    public static List<Link>? OpenLinks(string path)
    {
        var b = File.ReadAllBytes(path);
        var links = new List<Link>();
        try
        {
            var kinds = LinkKinds(b);
            foreach (var (at, size) in Lists(b).GetValueOrDefault(TagLink) ?? [])
            {
                var (name, q) = Str(b, at + 16);
                var count = I32(b, q + 81);
                double[] axes = [.. Enumerable.Range(0, 9).Select(k => F64(b, q + 9 + 8 * k))];
                // two joints, and three directions at right angles, each of length 1
                var met = count == 2 && I32(b, q + 85) == 2 && q + 97 <= at + size;
                for (var k = 0; k < 3 && met; k++)
                    for (var l = k; l < 3 && met; l++)
                        met = Math.Abs(Enumerable.Range(0, 3).Sum(x => axes[3 * k + x] * axes[3 * l + x]) - (k == l ? 1 : 0)) < 1e-6;
                int i = met ? I32(b, q + 89) - 1 : -1, j = met ? I32(b, q + 93) - 1 : -1;
                // after them a count of hinges, 1 for the link of a hinge, and then which one
                var hinge = met && q + 195 <= at + size && b.AsSpan(q + 158, 13).SequenceEqual(HingeStart) && I32(b, q + 171) == 1 && I32(b, q + 175) == 22002 ? I32(b, q + 191) : 0;
                if (met && i >= 0 && j >= 0) links.Add(new(name, axes, i, j) { Hinge = hinge, Kind = q + 101 <= at + size ? kinds.GetValueOrDefault(I32(b, q + 97)) : 0 });
                else if (name.StartsWith('~')) links.Add(new(name, [], -1, -1));
                else return null; // a drawn link is not passed over
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or OverflowException) { return null; }
        return links;
    }

    /// <summary>Whether a shell has a layer that goes along its material's curve, or is idle.</summary>
    public bool HasCurved(Shell s) => s.Section >= 0 && s.Section < ShellSections.Count && ShellSections[s.Section].Layers is { } layers && layers.Any(l => !l.Straight);

    /// <summary>Whether a layered shell is warmed, and then whether warmth stretches its layers differently.</summary>
    public (bool Warmed, bool Uneven) WarmLayers(Shell s) => s.Section >= 0 && s.Section < ShellSections.Count && ShellSections[s.Section].Layers is { } layers && s.Loads.Any(l => l.Kind == LoadKind.Temperature)
        ? (true, layers.Select(l => Materials[l.Material].Alpha).Distinct().Count() > 1) : (false, false);

    /// <summary>The kinds of the links' properties by their numbers. They stand in one list, each kind with a mark of its own (RS15 and RS20, SAP2000 26.3, 2027-01-01).</summary>
    private static Dictionary<int, int> LinkKinds(byte[] b)
    {
        for (int from = 0, i; (i = b.AsSpan(from).IndexOf(ListHeader)) >= 0; from += i + 1)
        {
            var p = from + i + 17;
            if (p > b.Length) break;
            var count = I32(b, p - 4);
            if (count is <= 0 or > 100_000) continue;
            var found = new Dictionary<int, int>();
            for (var k = 0; k < count; k++)
            {
                if (p + 8 > b.Length || I32(b, p) is not (>= 9006 and <= 9018) || I32(b, p + 4) is not (>= 32 and < 100_000) || p + 8 + (long)I32(b, p + 4) > b.Length || !found.TryAdd(I32(b, p + 24), I32(b, p))) break;
                p += 8 + I32(b, p + 4);
            }
            if (found.Count == count && !found.ContainsKey(0)) return found;
        }
        return [];
    }

    /// <summary>What a link's record has before its count of hinges: int32 2007, 1, 2 and a byte 1.</summary>
    private static readonly byte[] HingeStart = [0xD7, 0x07, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0, 1];

    private static int I32(byte[] b, int p) => BitConverter.ToInt32(b, p);
    private static double F64(byte[] b, int p) => BitConverter.ToDouble(b, p);

    private static (string Text, int End) Str(byte[] b, int p)
    {
        var n = I32(b, p);
        if (n is < 0 or > 1000) throw new ArgumentException("a name was expected at byte " + p);
        return (Encoding.Unicode.GetString(b, p + 4, 2 * n), p + 4 + 2 * n);
    }

    private void Read(byte[] b)
    {
        var lists = Lists(b);
        List<(int At, int Size)> Of(int tag) => lists.GetValueOrDefault(tag) ?? [];

        Unmet.AddRange(lists.Keys.Where(t => !Met.Contains(t)).Order());

        ReadJoints(b, lists);
        foreach (var (at, _) in Of(TagPattern)) Patterns.Add(Str(b, at + 16).Text.Trim());
        ReadJointLoads(b, Of(TagJointHeld));
        foreach (var (at, size) in Of(TagJointPattern)) ReadJointPattern(b, at, size);
        foreach (var (at, size) in Of(TagMaterial)) Materials.Add(ReadMaterial(b, at, size));
        foreach (var (at, size) in Of(TagSection)) Sections.Add(ReadSection(b, at, size));
        foreach (var (at, size) in Of(TagShellSection)) ShellSections.Add(ReadShellSection(b, at, size));

        var frames = Of(TagFrame);
        Framed = new bool[JointNames.Count];
        for (var k = 0; k < frames.Count; k++)
        {
            if (ReadFrame(b, frames[k].At, frames[k].Size) is { } f) { Frames.Add((k, f)); Framed[f.I] = true; Framed[f.J] = true; continue; }
            var (tie, q) = Str(b, frames[k].At + 16); // a tie: its two joints, as ReadFrame has them
            if (I32(b, q + 9) == 2 && I32(b, q + 13) is var i1 && I32(b, q + 17) is var j1 && i1 > 0 && j1 > 0 && i1 <= Framed.Length && j1 <= Framed.Length) Ties.Add((k, tie.Trim(), i1 - 1, j1 - 1));
            if (I32(b, q + 9) == 2) foreach (var j in (ReadOnlySpan<int>)[I32(b, q + 13) - 1, I32(b, q + 17) - 1]) if (j >= 0 && j < Framed.Length) Framed[j] = true;
        }
        // a link ends at a corner as a frame does: those that tie a released edge to its joints get ETABS's tie too (XR0WB to XR8WB and XS0WB to XS4WB of RX7L, ETABS 23.2, 2027-01-01)
        foreach (var (at, _) in Of(TagLink))
        {
            var (_, q) = Str(b, at + 16);
            if (I32(b, q + 85) == 2) foreach (var j in (ReadOnlySpan<int>)[I32(b, q + 89) - 1, I32(b, q + 93) - 1]) if (j >= 0 && j < Framed.Length) Framed[j] = true;
        }
        foreach (var (at, size) in Of(TagShell)) Shells.Add(ReadShell(b, at, size));
        var plane = Of(TagPlaneSection);
        foreach (var (at, size) in Of(TagPlane)) Planes.Add(ReadPlane(b, at, size, plane));
        var solid = Of(TagSolidSection).Select(s => ReadSolidSection(b, s.At, s.Size)).ToList();
        foreach (var (at, size) in Of(TagSolid)) Solids.Add(ReadSolid(b, at, size, solid));
    }

    private static string Whole(string piece) => piece.LastIndexOf('-') is > 0 and var at ? piece[..at] : piece;

    private void ReadJoints(byte[] b, Dictionary<int, List<(int At, int Size)>> lists)
    {
        var joints = lists.GetValueOrDefault(TagJoint) ?? [];
        if (joints.Count == 0) throw new InvalidDataException("No joints were found in the analysis model file.");
        Xyz = new double[3 * joints.Count];
        for (var k = 0; k < joints.Count; k++)
        {
            var (name, q) = Str(b, joints[k].At + 12);
            JointNames.Add(name);
            for (var a = 0; a < 3; a++) Xyz[3 * k + a] = F64(b, q + 5 + 8 * a);
        }
    }

    /// <summary>Frame sections, with those that change along the frame, and shell sections, with the layered ones, are each in one list, and elements name them by their place in it (RS16, 2027-01-01).</summary>
    private static readonly int[] Kinds = [TagSection, TagSection + 1, TagShellSection, TagShellSection + 1];

    /// <summary>The outer lists of the file by the tag of their records.</summary>
    private static Dictionary<int, List<(int At, int Size)>> Lists(byte[] b)
    {
        var res = new Dictionary<int, List<(int, int)>>();
        var pos = 0;
        while (true)
        {
            var i = b.AsSpan(pos).IndexOf(ListHeader);
            if (i < 0) return res;
            i += pos;
            pos = i + 1;
            if (i + 17 > b.Length) return res;
            var count = I32(b, i + 13);
            if (count is <= 0 or > 50_000_000) continue;
            long p = i + 17;
            var recs = new List<(int, int)>();
            var tag = 0;
            var ok = true;
            for (var k = 0; k < count && ok; k++)
            {
                if (p + 8 > b.Length) { ok = false; break; }
                var t = I32(b, (int)p);
                var size = I32(b, (int)p + 4);
                if (k == 0) tag = t;
                if (t != tag && !(Kinds.Contains(tag) && Kinds.Contains(t) && Math.Abs(t - tag) == 1) || size < 0 || p + 8 + size > b.Length) { ok = false; break; }
                recs.Add(((int)p + 8, size));
                p += 8 + size;
            }
            if (!ok) continue;
            res.TryAdd(tag is TagSection + 1 or TagShellSection + 1 ? tag - 1 : tag, recs);
            pos = (int)p;
        }
    }

    /// <summary>The joint patterns by their numbers, each joint's own value in them. SAP2000 makes one for a tendon's force after its losses (Tendon1; RS5, RS6 and RS8 of 26.3, 2027-01-01).</summary>
    private readonly Dictionary<int, Dictionary<int, double>> _jointPatterns = [];

    private void ReadJointPattern(byte[] b, int at, int size)
    {
        var number = I32(b, at + 8);
        var (_, q) = Str(b, at + 12);
        if (q + 5 > at + size || b[q] != 1 || I32(b, q + 1) is var count && (count < 0 || q + 5 + 12L * count != at + size)) return; // a load that goes by it is then not known
        var of = new Dictionary<int, double>();
        for (var k = 0; k < count; k++) of[I32(b, q + 5 + 12 * k) - 1] = F64(b, q + 9 + 12 * k);
        _jointPatterns[number] = of;
    }

    /// <summary>What a load that goes by a joint pattern counts at each of the joints: 1 where it goes by none, and null where the pattern is not known.</summary>
    private double[]? ByJoints(int pattern, params int[] joints) =>
        pattern == 0 ? [.. joints.Select(_ => 1.0)] : _jointPatterns.GetValueOrDefault(pattern) is { } of ? [.. joints.Select(j => of.GetValueOrDefault(j))] : null;

    /// <summary>A frame's line, from its first end to its second, with how far its ends are from its joints.</summary>
    private double[] Line(int i, int j, double[]? away) => [.. Enumerable.Range(0, 3).Select(k => Xyz[3 * j + k] - Xyz[3 * i + k] + (away is null ? 0 : away[3 + k] - away[k]))];

    private double Long(int i, int j, double[]? away) => Math.Sqrt(Line(i, j, away).Sum(x => x * x));

    /// <summary>The share of a frame's length that is seen along X, Y or Z, or that runs along it.</summary>
    private double Seen(int i, int j, double[]? away, int axis, bool along)
    {
        var line = Line(i, j, away);
        var all = line.Sum(x => x * x);
        var runs = all > 0 ? line[axis] * line[axis] / all : 0;
        return Math.Sqrt(along ? runs : Math.Max(0, 1 - runs));
    }

    private static Material ReadMaterial(byte[] b, int at, int size)
    {
        var (name, q) = Str(b, at + 16);
        if (q + 266 > at + size) return new(name.Trim(), 0, 0, 0, 0, 0, "its record is shorter than expected");
        double e = F64(b, q + 78), nu = F64(b, q + 134), g = e / (2 * (1 + nu));
        string? why = null;
        // a tendon's material works along it only: one E, and nothing in the other directions (RS6 of SAP2000 26.3, 2027-01-01)
        var uniaxial = b[q + 1] == 3 && e > 0 && Zero(b, q + 86, 16) && Zero(b, q + 114, 16) && Zero(b, q + 134, 24);
        if (uniaxial) return new(name.Trim(), e, g, nu, F64(b, q + 258), F64(b, q + 66), $"material {name.Trim()} is not isotropic") { Uniaxial = true, Mass = F64(b, q + 58) };
        // ETABS works an isotropic material's elements from its first E and its first Poisson's ratio, even where the other two
        // of each and the G of the record are older values (capture model m5's C30, 2026-12-23; a ratio changed to 0, 0.3
        // and 0.4 in ES3, 2027-01-01, whose walls were left to ETABS until then). The record's kind says which it is: 0 isotropic.
        if (!(e > 0) || BitConverter.ToInt32(b, q + 1) != 0) why = $"material {name.Trim()} is not isotropic";
        var made = new Material(name.Trim(), e, g, nu, F64(b, q + 258), F64(b, q + 66), why) { Mass = F64(b, q + 58) };
        return BitConverter.ToInt32(b, q + 1) is 1 or 2 ? OtherWays(made, b, q) : made;
    }

    /// <summary>An orthotropic or anisotropic material: its three E, three G, fifteen ratios and six stretches of a degree (RX7 of ETABS 23.2 and RS22, RS23 of SAP2000 26.3, 2027-01-01).</summary>
    private static Material OtherWays(Material made, byte[] b, int q)
    {
        if (I32(b, q + 74) != 3 || I32(b, q + 102) != 3 || I32(b, q + 130) != 15 || I32(b, q + 254) != 6) return made;
        double[] by = [F64(b, q + 78), F64(b, q + 86), F64(b, q + 94), F64(b, q + 106), F64(b, q + 114), F64(b, q + 122)];
        if (by.Any(x => !(x > 0))) return made;
        var s = new double[6, 6];
        for (int to = 0, k = 0; to < 6; to++)
        {
            s[to, to] = 1 / by[to];
            for (var from = 0; from < to; from++, k++) s[from, to] = s[to, from] = -F64(b, q + 134 + 8 * k) / by[to];
        }
        return made with { G = by[3], Ways = (s, [.. Enumerable.Range(0, 6).Select(k => F64(b, q + 258 + 8 * k))]) };
    }

    /// <summary>The place of a material as a shell has it: one that is not the same all ways turned by the section's material angle, an isotropic one as it is.</summary>
    private int AsSheet(int mat, double angle)
    {
        if (Materials[mat].Ways is not { } ways || SolvedSheet.Of(ways.Strain, ways.Warmth, angle) is not { } sheet) return mat;
        Materials.Add(Materials[mat] with { Sheet = sheet, Alpha = sheet.Alpha1, Why = null });
        return Materials.Count - 1;
    }

    private Section ReadSection(byte[] b, int at, int size)
    {
        var (name, q) = Str(b, at + 20);
        name = name.Trim();
        Section No(string why) => new(name, 0, 0, 0, 0, 0, 0, 0, 0, why);
        // int32 21 and the upper triangle of the section's 6 x 6 stiffness (axial, shears, torsion, bending) before E and
        // G, then int32 8 and the modifiers (area, As2, As3, J, I22, I33, mass, weight)
        if (I32(b, at - 8) == TagSection + 1) return ReadSegments(b, q, at + size, name);
        if (I32(b, at - 8) != TagSection || q + 265 > at + size || I32(b, q + 25) != 21 || I32(b, q + 197) != 8) return No($"section {name} is not a prismatic one");
        var mat = I32(b, q + 5) - 1;
        if (mat < 0 || mat >= Materials.Count) return No($"section {name} has no material");
        double At(int k) => F64(b, q + 29 + 8 * k);
        double Mod(int k) => F64(b, q + 201 + 8 * k);
        double a = At(0), a2 = At(2), a3 = At(5), j = At(9), i22 = At(14), i33 = At(20);
        if (!(a > 0 && a2 > 0 && a3 > 0 && j > 0 && i22 > 0 && i33 > 0)) return No($"section {name} has no shear, torsion or bending stiffness");
        for (int col = 0, k = 0; col < 6; col++)
            for (var row = 0; row <= col; row++, k++)
                if (row != col && (row, col) != (4, 5) && Math.Abs(At(k)) > 1e-9 * Math.Sqrt(At(Diagonal(row)) * At(Diagonal(col)))) return No($"section {name} couples its axes");
        // the two bendings of an angle on its legs, or of any section alike on neither side of an axis, go together (RS17's angle, 2027-01-01)
        var i23 = Math.Abs(At(19)) > 1e-9 * Math.Sqrt(i22 * i33) ? At(19) : 0;
        for (var k = 0; k < 6; k++) if (!(Mod(k) >= 0)) return No($"section {name} has a modifier under 0");
        return new(name, mat, a * Mod(0), Mod(1) > 0 ? a2 * Mod(1) : double.PositiveInfinity, Mod(2) > 0 ? a3 * Mod(2) : double.PositiveInfinity, j * Mod(3), i22 * Mod(4), i33 * Mod(5), a * Mod(7) * Materials[mat].Weight, I32(b, q + 1) == 2 && Materials[mat].Uniaxial || Materials[mat].Ways is not null ? null : Materials[mat].Why) { I23 = i23 * Math.Sqrt(Mod(4) * Mod(5)), Tendon = I32(b, q + 1) == 2, MassPerLength = a * Mod(6) * Materials[mat].Mass };
    }

    /// <summary>
    /// A nonprismatic section: how many segments, each a record of its own (its number of sections at its start and end, how its length is meant, the length, and how
    /// its stiffness about axes 3 and 2 goes: 1 along a line, 2 and 3 its square and cube root). RS17, SAP2000 26.3, 2027-01-01.
    /// </summary>
    private Section ReadSegments(byte[] b, int q, int end, string name)
    {
        Section No(string why) => new(name, 0, 0, 0, 0, 0, 0, 0, 0, why);
        var odd = $"section {name} is not laid out as expected";
        if (q + 22 > end || I32(b, q + 5) != 2007 || I32(b, q + 9) != 1 || I32(b, q + 13) != 2) return No(odd);
        var count = I32(b, q + 18);
        if (count is < 1 or > 1000) return No(odd);
        var list = new (int, int, bool, double, int, int)[count];
        var p = q + 22;
        for (var k = 0; k < count; k++, p += 40)
        {
            if (p + 40 > end || I32(b, p) != 10001 || I32(b, p + 4) != 32 || I32(b, p + 8) != 1) return No(odd);
            int from = I32(b, p + 12), to = I32(b, p + 16), kind = I32(b, p + 20), r33 = I32(b, p + 32), r22 = I32(b, p + 36);
            var length = F64(b, p + 24);
            if (from < 1 || to < 1 || kind is not (1 or 2) || r33 is < 1 or > 3 || r22 is < 1 or > 3 || !(length > 0)) return No(odd);
            list[k] = (from - 1, to - 1, kind == 1, length, r33, r22);
        }
        return No($"section {name} is not a prismatic one") with { Segments = list };
    }

    /// <summary>Where on a nonprismatic section an element lies, which SAP2000 cuts a frame at the ends of its segments for; why not, when it is not known.</summary>
    /// <remarks>A section SAP2000 makes between the two of a segment of two materials is of the material whose number in the list lies on the way from one's to the other's, cut to a
    /// whole number: F2O of RS19, from number 3 to number 6, takes the steel of number 5 near J and stretches by 1.085 of the concrete's, to the last digit; in RS23 number 7 of 3 to 8
    /// stretches as the two do, and so does the frame (26.3, 2027-01-01).</remarks>
    private (int Section, SolvedVaried.Ends Ends, string? Why) Along(Section s, double start, double length, double whole, bool stretch = false)
    {
        double fixedOnes = s.Segments!.Where(g => !g.Shared).Sum(g => g.Length), shares = s.Segments!.Where(g => g.Shared).Sum(g => g.Length);
        (int, SolvedVaried.Ends, string?) No(string why) => (0, default, why);
        if (shares == 0 ? Math.Abs(fixedOnes - whole) > 1e-6 * whole : fixedOnes >= whole) return No($"the segments of section {s.Name} are not its length");
        var from = 0.0;
        foreach (var g in s.Segments!)
        {
            var l = g.Shared ? (whole - fixedOnes) * g.Length / shares : g.Length;
            double a = (start - from) / l, b = (start + length - from) / l;
            from += l;
            if (a > 1 - 1e-6) continue;
            if (a < -1e-6 || b > 1 + 1e-6) return No("it is on two segments of its section");
            if (g.From >= Sections.Count || g.To >= Sections.Count || Sections[g.From] is not { Why: null, Tendon: false, I23: 0 } i || Sections[g.To] is not { Why: null, Tendon: false, I23: 0 } j) return No($"a part of section {s.Name} is not a plain one");
            if (i.Material != j.Material)
            {
                // of two materials: E A, the shears, G J and the bendings go from one end to the other, so the end's values stand here as if of the start's material;
                // what warmth stretches each end by stands beside them (RS19, SAP2000 26.3, 2027-01-01)
                double e = Materials[j.Material].E / Materials[i.Material].E, h = Materials[j.Material].G / Materials[i.Material].G;
                j = j with { A = j.A * e, As2 = j.As2 * h, As3 = j.As3 * h, J = j.J * h, I22 = j.I22 * e, I33 = j.I33 * e };
            }
            if (double.IsInfinity(i.As2 + i.As3 + j.As2 + j.As3)) return No($"a part of section {s.Name} does not shear");
            // an element SAP2000 cuts out of a frame keeps its first end's value of a property that hardly changes along it (Ends.Steadied); how ETABS takes one has not been seen
            static bool Hardly(double from, double to, int root) => Math.Abs(Math.Pow(to / from, 1.0 / root) - 1) is > 1e-9 and < 1e-2;
            if (stretch && (Hardly(i.I33, j.I33, g.Root33) || Hardly(i.I22, j.I22, g.Root22))) return No($"the bending stiffness of section {s.Name} hardly changes along it");
            a = Math.Max(a, 0); b = Math.Min(b, 1);
            Section Here(double t) => t == 0 ? i : t == 1 ? j : i with
            {
                A = SolvedVaried.Ends.Between(i.A, j.A, t), As2 = SolvedVaried.Ends.Between(i.As2, j.As2, t), As3 = SolvedVaried.Ends.Between(i.As3, j.As3, t), J = SolvedVaried.Ends.Between(i.J, j.J, t),
                I22 = SolvedVaried.Ends.Between(i.I22, j.I22, t, g.Root22), I33 = SolvedVaried.Ends.Between(i.I33, j.I33, t, g.Root33),
                WeightPerLength = SolvedVaried.Ends.Between(i.WeightPerLength, j.WeightPerLength, t), MassPerLength = SolvedVaried.Ends.Between(i.MassPerLength, j.MassPerLength, t),
            };
            double Warm(double t)
            {
                int one = i.Material, other = Sections[g.To].Material;
                double near = Materials[t < 0.5 ? one : other].Alpha, made = Materials[t <= 0 ? one : t >= 1 ? other : (int)(one + (other - one) * t)].Alpha, own = t < 0.5 ? i.A : j.A;
                // whether a section that is all but its end's own is of a material between as well has not been seen: such a frame, warmed, is left to SAP2000
                // (one the last digit of a division short of its end is, and takes the number before its end's: F2O-2 of RS19)
                return t is > 0 and < 1 && made != near && Math.Abs(Here(t).A / own - 1) is > 1e-9 and < 1e-3 ? double.NaN : made;
            }
            return (g.From, new(Here(a), Here(b), g.Root33, g.Root22) { From = a, To = b, Warm = Warm }, null);
        }
        return No("its place on its section is not known");
    }

    /// <summary>
    /// The stretches of an ETABS frame on a nonprismatic section, which stays one element whatever segments it lies on and however its ends are offset: the segments are laid over its
    /// clear length, and each offset has the section beside it (FN2P to PMN11B of RX7L, ETABS 23.2, 2027-01-01).
    /// </summary>
    /// <param name="start">Where its clear part begins, of the whole frame's clear length.</param>
    private (int Section, SolvedVaried.Ends Ends, string? Why) Stretches(Section s, double start, double length, double whole, double offI, double offJ)
    {
        double fixedOnes = s.Segments!.Where(g => !g.Shared).Sum(g => g.Length), shares = s.Segments!.Where(g => g.Shared).Sum(g => g.Length), clear = length - offI - offJ, from = 0;
        (int, SolvedVaried.Ends, string?) No(string why) => (0, default, why);
        if (!(clear > 0) || (shares == 0 ? Math.Abs(fixedOnes - whole) > 1e-6 * whole : fixedOnes >= whole)) return No($"the segments of section {s.Name} are not its length");
        var list = new List<SolvedVaried.Stretch>(); var first = -1;
        foreach (var g in s.Segments!)
        {
            var l = g.Shared ? (whole - fixedOnes) * g.Length / shares : g.Length;
            double a = Math.Max(0, (start - from) / l), b = Math.Min(1, (start + clear - from) / l), at = from;
            from += l;
            if (!(b - a > 1e-9)) continue;
            if (Along(s, at + a * l, (b - a) * l, whole, true) is var (of, ends, why) && why is not null) return No(why);
            if (first < 0) first = of;
            double e = Materials[Sections[of].Material].E / Materials[Sections[first].Material].E, h = Materials[Sections[of].Material].G / Materials[Sections[first].Material].G;
            Section As(Section x) => e == 1 && h == 1 ? x : x with { A = x.A * e, As2 = x.As2 * h, As3 = x.As3 * h, J = x.J * h, I22 = x.I22 * e, I33 = x.I33 * e };
            list.Add(new((offI + at + a * l - start) / length, (offI + at + b * l - start) / length, As(ends.I), As(ends.J), ends.Root33, ends.Root22, false, ends.Warm!(ends.From), ends.Warm(ends.To)));
        }
        if (list.Count == 0) return No("its place on its section is not known");
        if (offI > 0) { var x = list[0]; list.Insert(0, new(0, x.From, x.I, x.I, 1, 1, true, x.Alpha0, x.Alpha0)); }
        if (offJ > 0) { var x = list[^1]; list.Add(new(x.To, 1, x.J, x.J, 1, 1, true, x.Alpha1, x.Alpha1)); }
        return (first, new(list[0].I, list[^1].J, 1, 1) { Parts = [.. list] }, null);
    }

    private static int Diagonal(int k) => k * (k + 3) / 2;

    private ShellSection ReadShellSection(byte[] b, int at, int size)
    {
        var (name, q) = Str(b, at + 20);
        name = name.Trim();
        ShellSection No(string why) => new(name, 0, 0, 0, [], 0, why);
        if (I32(b, at - 8) == TagShellSection + 1) return ReadLayers(b, q, at + size, name);
        // int32 50002, 1, 1, then one layer: its share (1), material, 0, type (1 thin, 2 thick), thickness, bending
        // thickness, two zeros, the count of modifiers (10, or 0 when all are 1) and the modifiers
        var i = b.AsSpan(q, at + size - q).IndexOf(new byte[] { 0x52, 0xC3, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 });
        // (50003 where SAP2000 has the section by all its settings, laid out the same: RS22, 26.3, 2027-01-01)
        if (i < 0) i = b.AsSpan(q, at + size - q).IndexOf(new byte[] { 0x53, 0xC3, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 });
        if (i < 0 || I32(b, at - 8) != TagShellSection) return No($"shell section {name} is not a single plate");
        var p = q + i + 12;
        if (p + 48 > at + size) return No($"shell section {name} is not a single plate");
        int mat = I32(b, p + 8) - 1, kind = I32(b, p + 12), type = I32(b, p + 16), n = I32(b, p + 44);
        // (before the count, the angle its material is turned by: nothing to one alike in all directions)
        if (F64(b, p) != 1 || kind is < 0 or > 2 || n is not (0 or 10) || p + 48 + 8 * n > at + size)
            return No($"shell section {name} is not a single plate");
        if (type is not (1 or 2)) return No($"shell section {name} is neither a thin nor a thick shell");
        if (mat < 0 || mat >= Materials.Count) return No($"shell section {name} has no material");
        var angle = F64(b, p + 36);
        if (angle != 0 && Materials[mat].Ways is null) angle = 0;
        mat = AsSheet(mat, angle);
        var mods = new double[] { 1, 1, 1, 1, 1, 1 };
        if (n == 10) for (var k = 0; k < 6; k++) mods[k] = F64(b, p + 48 + 8 * k);
        // a plate does nothing but bend
        if (kind == 2) mods[0] = mods[1] = mods[2] = 0;
        double t = F64(b, p + 20), tb = F64(b, p + 28);
        if (!(t > 0 && tb > 0) || mods.Any(x => !(x >= 0))) return No($"shell section {name} has no thickness");
        // a membrane is a plain shell that does not bend (WOM of RS22 and SA5 of RS23, SAP2000 26.3, 2027-01-01)
        if (kind == 1) (mods[3], mods[4], mods[5], type) = (0, 0, 0, 1);
        return new(name, mat, t, tb, mods, t * Materials[mat].Weight * (n == 10 ? F64(b, p + 48 + 72) : 1), Materials[mat].Why,
            type == 2, n == 10 ? F64(b, p + 48 + 48) : 1, n == 10 ? F64(b, p + 48 + 56) : 1) { MassPerArea = t * Materials[mat].Mass * (n == 10 ? F64(b, p + 48 + 64) : 1), Membrane = kind == 1 };
    }

    /// <summary>
    /// A layered section: 50001, its ten modifiers, then a record for each layer: its material, thickness, place, angle and how each stress goes with its strain. RS17,
    /// SAP2000 26.3, 2027-01-01. Of its modifiers SAP2000 takes the mass's and the weight's alone, as of the area's own; and in
    /// a linear case every layer goes straight, one along a curve or an idle one too (RS19).
    /// </summary>
    private ShellSection ReadLayers(byte[] b, int q, int end, string name)
    {
        ShellSection No(string why) => new(name, 0, 0, 0, [], 0, why);
        var odd = $"shell section {name} is not laid out as expected";
        if (q + 119 > end || I32(b, q + 6) != 50001 || I32(b, q + 18) != 10 || I32(b, q + 102) != 2007 || I32(b, q + 106) != 1 || I32(b, q + 110) != 2) return No(odd);
        var mods = Enumerable.Range(0, 10).Select(k => F64(b, q + 22 + 8 * k)).ToArray();
        if (mods.Any(x => !(x >= 0))) return No(odd);
        var count = I32(b, q + 115);
        if (count is < 1 or > 1000) return No(odd);
        var list = new SolvedLayers.Layer[count];
        double thick = 0, weight = 0, mass = 0;
        for (var k = 0; k < count; k++)
        {
            var p = q + 119 + 95 * k;
            if (p + 95 > end || I32(b, p) != 13002 || I32(b, p + 4) != 87 || I32(b, p + 8) != 1 || I32(b, p + 12) != 2) return No(odd);
            int linear = I32(b, p + 16), mat = I32(b, p + 20) - 1, kind = I32(b, p + 87), points = I32(b, p + 91);
            double t = F64(b, p + 24), z = F64(b, p + 32), angle = F64(b, p + 40);
            if (mat < 0 || mat >= Materials.Count || !(t > 0) || points is < 1 or > 100 || kind is < 0 or > 2) return No(odd);
            // one that only bends says so twice, and weighs nothing (RS18, SAP2000 26.3, 2027-01-01)
            if (linear != 1 || I32(b, p + 48) != 1 || I32(b, p + 52) != 2 || b[p + 57] != (kind == 2 ? 0 : 1) || b[p + 58] != b[p + 57] || I32(b, p + 59) != 6 || I32(b, p + 71) != 2) return No($"shell section {name} has a layer that is not linear");
            mat = AsSheet(mat, angle);
            if (Materials[mat] is { Why: { } why, Uniaxial: false }) return No($"shell section {name} has a layer whose {why}");
            // how each of its five stresses goes: 0 straight, 1 along the material's curve, 2 idle
            var bent = new[] { 63, 67, 75, 79, 83 }.Any(at => I32(b, p + at) != 0);
            if (new[] { 63, 67, 75, 79, 83 }.Any(at => I32(b, p + at) is < 0 or > 2)) return No(odd);
            list[k] = new(mat, t, z, kind, points, Materials[mat].Uniaxial ? angle : 0, !bent);
            thick += t;
            if (kind != 2) { weight += t * Materials[mat].Weight; mass += t * Materials[mat].Mass; }
        }
        return new(name, list[0].Material, thick, thick, [1, 1, 1, 1, 1, 1], weight * mods[9], null, true) { MassPerArea = mass * mods[8], Layers = list };
    }

    /// <summary>Why a layered shell is not worked out for where its corners are: one of four corners out of one plane has not been met, SAP2000 makes triangles of it (RS18).</summary>
    private string? Uneven(int[] joints, double[]? away)
    {
        if (joints.Length != 4) return null;
        double[] P(int k) => [Xyz[3 * joints[k]], Xyz[3 * joints[k] + 1], Xyz[3 * joints[k] + 2]];
        double[] a = P(0), b = P(1), c = P(2), d = P(3), one = [.. c.Zip(a, (x, y) => x - y)], two = [.. d.Zip(b, (x, y) => x - y)];
        double[] up = [one[1] * two[2] - one[2] * two[1], one[2] * two[0] - one[0] * two[2], one[0] * two[1] - one[1] * two[0]];
        var size = Math.Sqrt(up.Sum(x => x * x));
        return size > 0 && Math.Abs(up.Zip(b.Zip(a, (x, y) => x - y), (x, y) => x * y).Sum()) / size <= 1e-6 * Math.Sqrt(size) ? null : "it is layered and not flat";
    }

    /// <summary>A list inside an element's record: int32 2006 or 2007, 1, 2, a byte 1, a count and the records.</summary>
    private static bool Nested(byte[] b, ref int p, int end, List<(int Tag, int At, int Size)> into)
    {
        if (p + 17 > end || I32(b, p) is not (2006 or 2007) || I32(b, p + 4) != 1 || I32(b, p + 8) != 2) return false;
        var count = I32(b, p + 13);
        p += 17;
        for (var k = 0; k < count; k++)
        {
            if (p + 8 > end) return false;
            int tag = I32(b, p), size = I32(b, p + 4);
            if (size < 0 || p + 8 + size > end) return false;
            into.Add((tag, p + 8, size));
            p += 8 + size;
        }
        return true;
    }

    /// <summary>How far an element's normal is from upright: 1 for a level one, 0 for a wall.</summary>
    private double Upright(Shell of)
    {
        var n = of.Joints.Length; if (n < 3) return 1;
        double At(int k, int a) => Xyz[3 * of.Joints[k] + a] + (of.Away?[3 * k + a] ?? 0);
        double One(int a) => n == 4 ? At(2, a) - At(0, a) : At(1, a) - At(0, a);
        double Two(int a) => n == 4 ? At(3, a) - At(1, a) : At(2, a) - At(0, a);
        double x = One(1) * Two(2) - One(2) * Two(1), y = One(2) * Two(0) - One(0) * Two(2), z = One(0) * Two(1) - One(1) * Two(0), all = Math.Sqrt(x * x + y * y + z * z);
        return all > 0 ? Math.Abs(z) / all : 1;
    }

    /// <summary>
    /// Leaves to the program the sections and elements that only SAP2000's own results have shown (RS17, 2027-01-01). Members whose stiffness is away from their
    /// joints are worked out in all three since ETABS's own numbers were the same (RX1, 2027-01-01).
    /// </summary>
    /// <param name="safe">Of a SAFE run: nothing is left to SAFE for never having been seen in it (Ahmed 2027-01-01: build what waits for a SAFE, and check it
    /// when there is one). Its members that change along their length, angles, orthotropic and anisotropic materials and membranes go as ETABS's own numbers show them, its layered slabs as
    /// SAP2000's do, and a model with any of them has every load case set against SAFE's own numbers (<see cref="Assumed"/>).</param>
    public void LeaveAway(bool safe = false)
    {
        // an angle's coupled axes, a frame that changes along its length and a material unlike along its axes, orthotropic or anisotropic, are ETABS's own numbers (RX7L and RX7N, 23.2, 2027-01-01)
        if (safe)
            Assumed = Frames.Exists(f => f.Frame is { Why: null } g && (g.Varies is not null || Sections[g.Section].I23 != 0 || Materials[Sections[g.Section].Material].Ways is not null))
                || Shells.Exists(t => t.Why is null && ShellSections[t.Section] is var of && (of.Layers is not null || of.Membrane || Materials[of.Material].Ways is not null));
        else for (var k = 0; k < Shells.Count; k++) if (Shells[k] is { Why: null } t && ShellSections[t.Section].Layers is not null) Shells[k] = t with { Why = $"shell section {ShellSections[t.Section].Name} is not a single plate" };
        // Membranes are ETABS's own numbers too (RX10, 23.2, 2027-01-01: 70 walls and slabs of concrete, orthotropic and anisotropic material), but for the listed forces of one that
        // stands and is warmed where a degree shears its material in its plane: ETABS lists one shear more than ours there, the same at every corner (up to 0.5%), and no rule was found. ETABS keeps a wall
        // that is a membrane as a shell whose bending has modifiers of 1E-9
        for (var k = 0; k < Shells.Count; k++)
            if (Shells[k] is { Why: null } t && ShellSections[t.Section] is { Layers: null } of && (of.Membrane || of.Modifiers[3] <= 1e-6 && of.Modifiers[4] <= 1e-6) && Materials[of.Material].Sheet is { } warm && (warm.AlphaS != 0 || warm.Alpha1 != warm.Alpha2 && t.Axes is { } own && Math.Abs(own[2] * own[5]) > 1e-9) && t.Loads.Any(l => l.Kind == LoadKind.Temperature) && SolvedShells.Tied(Upright(t)))
                Shells[k] = t with { Why = $"shell section {of.Name} is a membrane that a degree shears" };
        // one warmed with nothing of f11 or of f22 alone: ETABS lists shears of it beside ours that come to nothing together (XM0SA to XM1WB of RX7L, 23.2, 2027-01-01)
        for (var k = 0; k < Shells.Count; k++)
            if (Shells[k] is { Why: null } t && ShellSections[t.Section] is { Layers: null } of && of.Modifiers[0] == 0 != (of.Modifiers[1] == 0) && t.Loads.Any(l => l.Kind == LoadKind.Temperature))
                Shells[k] = t with { Why = "it is warmed and one of f11 and f22 has a modifier of 0" };
        for (var k = 0; k < Solids.Count; k++) if (Solids[k] is { Why: null } w && w.Joints.Distinct().Count() != 8) Solids[k] = w with { Why = "two of its corners are one joint" };
    }

    /// <summary>A joint's movement at a place <paramref name="away"/> from it that it holds rigidly.</summary>
    internal static double[] Carried(double[] u, ReadOnlySpan<double> away) =>
        [u[0] + u[4] * away[2] - u[5] * away[1], u[1] + u[5] * away[0] - u[3] * away[2], u[2] + u[3] * away[1] - u[4] * away[0], u[3], u[4], u[5]];

    /// <summary>Adds to a force and moment what the force makes about the joint it is <paramref name="away"/> from.</summary>
    public static void OnJoint(Span<double> f, ReadOnlySpan<double> away)
    {
        f[3] += away[1] * f[2] - away[2] * f[1]; f[4] += away[2] * f[0] - away[0] * f[2]; f[5] += away[0] * f[1] - away[1] * f[0];
    }

    private static bool Zero(byte[] b, int from, int count) => b.AsSpan(from, count).IndexOfAnyExcept((byte)0) < 0;

    private Frame? ReadFrame(byte[] b, int at, int size)
    {
        var end = at + size;
        var (name, q) = Str(b, at + 16);
        if (name.StartsWith('@')) return null; // the ties ETABS makes along mesh edges (@LC-...): no results of their own
        int i = I32(b, q + 13) - 1, j = I32(b, q + 17) - 1, sec = I32(b, q + 21) - 1;
        var angle = F64(b, q + 29);
        Frame No(string why) => new(name, i, j, sec, angle, 1, false, 0, 0, [], why);
        if (I32(b, q + 9) != 2 || i < 0 || j < 0 || i >= JointNames.Count || j >= JointNames.Count || sec < 0 || sec >= Sections.Count) { i = j = 0; return No("its record is not laid out as expected"); }
        var pieces = Sections[sec].Segments is not null;
        if (Sections[sec].Why is { } s && !pieces) return No(s);
        if (!Zero(b, q + 25, 4)) return No("it has a joint offset");
        var a = b.AsSpan(q, size - (q - at)).IndexOf(Body);
        // SAFE 20.1 has a byte 0 where ETABS 23.2 has a byte 1, int32 44001 and 1 and the six fixities: the rest is the
        // same (Ehab's three analysed models, 2026-12-24). Any other byte there is a layout not met yet.
        var older = a < 0;
        if (older && b[q + NoFixities] != 0) return No("its record is not laid out as expected");
        var r = older ? q + NoFixities + 1 - 28 : q + a + 8;
        // six fixities (333 each), the output segments, six again and their partial fixities (none), the beam flag, end
        // offsets and rigid zone factor, then nothing up to -1 and 1
        if (r + 153 > end || !older && I32(b, r) != 6) return No("its record is not laid out as expected");
        // Six edge fixities other than 333 are of a kind not met: what they are is not known, only that the end is not fixed in
        // some way, so the model says which (GiveReleases).
        var let = false;
        for (var k = 0; k < 6 && !older; k++) if (I32(b, r + 4 + 4 * k) != 333) let = true;
        var segments = I32(b, r + 28);
        if (I32(b, r + 32) != 6 || b[r + 64] > 1) return No(Released);
        // The releases, along and about axes 1, 2 and 3: 0 fixed, 1 let go at I, 2 at J, 3 at both (the small model with every
        // kind of end, ETABS 23.2, 2026-12-30). The partial fixities come further on.
        double[]? springs = null;
        for (var k = 0; k < 6; k++)
        {
            var code = I32(b, r + 36 + 4 * k);
            if (code is < 0 or > 3) { let = true; continue; }
            if (code == 0) continue;
            springs ??= [.. Enumerable.Repeat(double.PositiveInfinity, 12)];
            if ((code & 1) != 0) springs[k] = 0;
            if ((code & 2) != 0) springs[6 + k] = 0;
        }
        // 1 where its section is mirrored about its own axis 2 (RX1's QC1, ETABS 23.2, 2027-01-01): the other way round along axis 3, which changes nothing but the
        // sign of what couples its two axes.
        var mirrored = I32(b, r + 60) == 1;
        if (!mirrored && !Zero(b, r + 60, 4)) let = true;
        double oi = F64(b, r + 65), oj = F64(b, r + 73);
        // The rigid zone factor comes after the two offsets, as in the program's own form and its API (0 in every file seen
        // so far); anything else there is not known.
        var rigid = F64(b, r + 81);
        if (!(rigid >= 0 && rigid <= 1) || !Zero(b, r + 89, pieces ? 16 : 40) || pieces && !Zero(b, r + 121, 8) || F64(b, r + 129) != -1 || F64(b, r + 137) != 1 || !Zero(b, r + 145, 8)) return let ? No(Released) : No("it has rigid end zones, or its stiffness is offset from its joints");
        if (segments is < 1 or > 10_000 || !(oi >= 0 && oj >= 0)) return No("its record is not laid out as expected");
        // a nonprismatic one says where on its frame it begins (a share of the whole) and how long that is
        SolvedVaried.Ends? varies = null;
        if (pieces)
        {
            double whole = F64(b, r + 113), share = F64(b, r + 105);
            double Side(int k) => Xyz[3 * j + k] - Xyz[3 * i + k];
            // ETABS leaves the length out where the element is the whole frame (RX7 of ETABS 23.2, 2027-01-01)
            var etabs = whole == 0 && share == 0;
            if (etabs) whole = Math.Sqrt(Side(0) * Side(0) + Side(1) * Side(1) + Side(2) * Side(2)) - oi - oj;
            var far = Math.Sqrt(Side(0) * Side(0) + Side(1) * Side(1) + Side(2) * Side(2));
            if (etabs || (oi != 0 || oj != 0) && oi + oj < far * (1 - 1e-6))
            {
                var (on, ends, why) = Stretches(Sections[sec], share * whole, far, whole, oi, oj);
                if (why is not null) return No(why);
                (sec, varies) = (on, ends);
            }
            else if (oi != 0 || oj != 0)
            {
                // the frame's rigid ends are pieces of their own: the end's section, rigid in bending over 0.99 of what the zone factor says (RS19, SAP2000 26.3, 2027-01-01)
                if (oi != 0 && oj != 0) return No($"it is rigid at both ends, and its section {Sections[sec].Name} is not a prismatic one");
                var parts = Sections[sec].Segments!; var beside = parts[oi != 0 ? 0 : ^1];
                var long1 = beside.Shared ? (whole - parts.Where(g => !g.Shared).Sum(g => g.Length)) * beside.Length / parts.Where(g => g.Shared).Sum(g => g.Length) : beside.Length;
                var (of, all, not) = Along(Sections[sec], oi != 0 ? 0 : whole - long1, long1, whole);
                if (not is not null) return No(not);
                (sec, varies) = (of, all.Tip(oi != 0, (oi + oj) / long1));
                oi *= 0.99; oj *= 0.99;
            }
            else
            {
                var (on, ends, why) = Along(Sections[sec], share * whole, Math.Sqrt(Side(0) * Side(0) + Side(1) * Side(1) + Side(2) * Side(2)), whole);
                if (why is not null) return No(why);
                (sec, varies) = (on, ends.Steadied());
            }
        }
        // Then what the section's rebar takes on a concrete column (E, half of it, fy), or nothing: neither is stiffness.
        var p = r + 153;
        var lists = b.AsSpan(p, end - p).IndexOf(new byte[] { 0xD6, 0x07, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0 });
        // 28 bytes (76 on that column), then the frame's own property modifiers (none, or eight as SAP2000 writes those of
        // aluminum and cold formed members), a table of its partial fixities (none, or six for I and six for J) and 8 bytes of nothing.
        double[]? own = null, away = null;
        var laid = false;
        foreach (var head in (ReadOnlySpan<int>)[28, 76])
        {
            if (head + 20 > lists) continue;
            var count = I32(b, p + head);
            if (count is not (0 or 8)) continue;
            var table = p + head + 4 + 8 * count;
            if (table + 16 > p + lists) continue;
            int rows = I32(b, table), columns = I32(b, table + 4);
            if ((rows, columns) is not ((0, 0) or (6, 2))) continue;
            // then how far its ends are from its joints: none, or three for I and three for J (RS16, SAP2000 26.3, 2027-01-01)
            var moved = table + 8 + 8 * rows * columns;
            var far = (I32(b, moved), I32(b, moved + 4));
            if (far is not ((0, 0) or (3, 2)) || moved + 8 + 8 * far.Item1 * far.Item2 != p + lists) continue;
            if (far.Item1 == 3) away = [.. Enumerable.Range(0, 6).Select(k => F64(b, moved + 8 + 8 * k))];
            laid = true;
            if (count == 8)
            {
                own = new double[8];
                for (var k = 0; k < 8; k++) if (!((own[k] = F64(b, p + head + 4 + 8 * k)) >= 0)) laid = false;
            }
            for (var k = 0; k < rows * columns; k++)
            {
                var spring = F64(b, table + 8 + 8 * k);
                if (spring == 0) continue;
                if (springs is null || springs[k] != 0 || !(spring > 0)) let = true; else springs[k] = spring;
            }
            break;
        }
        if (!laid) return No("its record is not laid out as expected");
        if (let) springs = null;
        if (Sections[sec].Tendon && !let) springs = [double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity, 0, 0, 0, double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity, 0, 0, 0];
        p += lists;
        List<(int Tag, int At, int Size)> first = [], second = [], loads = [], last = [];
        if (!Nested(b, ref p, end, first) || !Nested(b, ref p, end, second) || !Nested(b, ref p, end, loads) || !Nested(b, ref p, end, last) || p != end) return No("its record is not laid out as expected");
        var hinged = first.Count + last.Count == 0 && second.Count > 0 && second.All(x => x.Tag == Hinge && x.Size == 28);
        if (!hinged && first.Count + second.Count + last.Count > 0) return No(Within);
        var list = new List<Load>(loads.Count);
        static int Way(int dir) => dir == 45 ? -1 : 1; // a bend about axis 2 counts the other way round (RSK2)
        foreach (var (tag, t, n) in loads)
        {
            int kind = I32(b, t), pattern = I32(b, t + 8) - 1, dir = I32(b, t + 12);
            if (I32(b, t + 4) != 1 || pattern < 0 || pattern >= Patterns.Count) return No("it has a load of a kind not read yet");
            switch (tag)
            {
                // along Z, or along X or Y where a pattern carries part of the weight sideways (a notional load; DIA, ETABS 23.2, 2026-12-31)
                case LoadSelfWeight when kind == 1 && dir is >= 21 and <= 23 && n == 28: list.Add(new(LoadKind.SelfWeight, pattern, true, dir - 21, [F64(b, t + 20)], [])); break;
                // even over the section, or so much a length along axis 2 or 3, which bends it; by a joint pattern, the two joints' values
                case LoadTemperature when kind == 4 && dir is 0 or 2 or 3 && n == 28 && ByJoints(I32(b, t + 16), i, j) is { } warm:
                    var degrees = F64(b, t + 20);
                    if (dir == 0) list.Add(new(LoadKind.Temperature, pattern, false, 0, [degrees * (warm[0] + warm[1]) / 2], []));
                    else { degrees *= Materials[Sections[sec].Material].Alpha * (dir == 2 ? -1 : 1); list.Add(new(LoadKind.Strained, pattern, false, dir == 2 ? 5 : 4, [degrees * warm[0], degrees * warm[1]], [])); }
                    break;
                // what a tendon is shortened by, to have its force: a part of its length, by a joint pattern, the two joints' mean
                case LoadStrain when kind == 1 && dir == 41 && n == 28 && ByJoints(I32(b, t + 16), i, j) is { } by:
                    list.Add(new(LoadKind.Strain, pattern, false, 0, [F64(b, t + 20) * (by[0] + by[1]) / 2], []));
                    break;
                // a strain given to it: 42 and 43 sheared, 44 twisted, 45 and 46 bent; a deformation is the same strain's sum along it
                case LoadStrain when kind == 1 && dir is >= 42 and <= 46 && n == 28 && ByJoints(I32(b, t + 16), i, j) is { } bent:
                    list.Add(new(LoadKind.Strained, pattern, false, dir - 41, [Way(dir) * F64(b, t + 20) * bent[0], Way(dir) * F64(b, t + 20) * bent[1]], []));
                    break;
                case LoadDeformed when kind == 1 && dir is >= 41 and <= 46 && n == 24:
                    var even = Way(dir) * F64(b, t + 16) / Long(i, j, away);
                    list.Add(new(LoadKind.Strained, pattern, false, dir - 41, [even, even], []));
                    break;
                // 11-13 forces along the local axes, 14-16 moments about them, 21-26 along and about X, Y and Z, 31-36 projected: a force over the length as seen along
                // the axis, a moment over the length that runs along it (RSK2, SAP2000 26.3, and RXK1, ETABS 23.2, 2027-01-01)
                case LoadDistributed when kind == 1 && dir is (>= 11 and <= 16) or (>= 21 and <= 26) or (>= 31 and <= 36):
                    var c = I32(b, t + 20);
                    if (c is < 2 or > 1000 || n != 28 + 16 * c || I32(b, t + 24 + 8 * c) != c) return No("it has a load of a kind not read yet");
                    var v = new double[c]; var x = new double[c];
                    var seen = dir > 30 ? Seen(i, j, away, (dir % 10 - 1) % 3, dir % 10 > 3) : 1;
                    for (var k = 0; k < c; k++) { v[k] = F64(b, t + 24 + 8 * k) * seen; x[k] = F64(b, t + 28 + 8 * c + 8 * k); }
                    list.Add(new(dir % 10 > 3 ? LoadKind.Moment : LoadKind.Force, pattern, dir > 20, (dir % 10 - 1) % 3, v, x));
                    break;
                // a force it is to be brought to gives nothing in a linear case (RSK2's FTF, all zeros); a nonlinear one is left to the program
                case LoadTarget when kind == 1: list.Add(new(LoadKind.Target, pattern, false, 0, [], [])); break;
                default:
                    return No("it has a load of a kind not read yet");
                // One force or moment at a point, a record each: its value, then its place along the length (the small model with
                // every kind of end, ETABS 23.2, 2026-12-30). 14-16 and 24-26 are moments about the axes.
                case LoadPoint when kind == 1 && n == 36 && dir is ((>= 11 and <= 16) or (>= 21 and <= 26)):
                    double pv = F64(b, t + 20), px = F64(b, t + 28);
                    if (!double.IsFinite(pv) || !(px >= 0 && px <= 1)) return No("it has a load of a kind not read yet");
                    list.Add(new(dir % 10 > 3 ? LoadKind.PointMoment : LoadKind.Point, pattern, dir > 20, (dir % 10 - 1) % 3, [pv], [px]));
                    break;
            }
        }
        // where its bending hardly changes, a load put along it is SAP2000's own (Ends.Hardly); its own weight is right there (38 such frames of RS19, RS27 and RS31)
        if (varies is { Hardly: true } && list.Any(l => l.Kind is LoadKind.Force or LoadKind.Moment or LoadKind.Point or LoadKind.PointMoment)) return No($"the bending stiffness of section {Sections[sec].Name} hardly changes along it, and it has a load along it");
        if (varies?.Warms is double.NaN && list.Any(l => l.Kind == LoadKind.Temperature)) return No("it is warmed and a piece of two materials hardly changes at its end");
        return new(name, i, j, sec, angle, segments, b[r + 64] == 1, oi, oj, [.. list], hinged ? Within : let ? Released : null) { Rigid = rigid, Let = let, Hinged = hinged, Springs = springs, Modifiers = own, Away = away, Varies = varies, Mirrored = mirrored };
    }

    private Plane ReadPlane(byte[] b, int at, int size, List<(int At, int Size)> sections)
    {
        var end = at + size;
        var (name, q) = Str(b, at + 16);
        Plane No(string why) => new(name, [], [], -1, 0, false, true, [], why);
        const string odd = "its record is not laid out as expected";
        if (q + 9 + 72 + 24 > end || I32(b, q + 1) != 3 || I32(b, q + 5) != 3) return No(odd);
        var axes = new double[9];
        for (var k = 0; k < 9; k++) axes[k] = F64(b, q + 9 + 8 * k);
        q += 81;
        if (I32(b, q) != 4 || I32(b, q + 4) != 4) return No("it has corners of a kind not read yet");
        // the third and fourth joints are written the other way round the edge; on a triangle both are its third
        int j1 = I32(b, q + 8) - 1, j2 = I32(b, q + 12) - 1, j4 = I32(b, q + 16) - 1, j3 = I32(b, q + 20) - 1, sec = I32(b, q + 24) - 1;
        int[] joints = j3 == j4 ? [j1, j2, j3] : [j1, j2, j3, j4];
        if (joints.Any(j => j < 0 || j >= JointNames.Count) || joints.Distinct().Count() != joints.Length || sec < 0 || sec >= sections.Count) return No(odd);
        var (s, _) = sections[sec];
        var (_, p) = Str(b, s + 16);
        if (p + 26 > s + sections[sec].Size) return No("its section is not laid out as expected");
        int material = I32(b, p + 1) - 1, type = I32(b, p + 5);
        if (b[p] != 1 || material < 0 || material >= Materials.Count || type is not (1 or 2) || b[p + 25] > 1) return No("its section is not laid out as expected");
        var thickness = F64(b, p + 9);
        if (q + 75 > end || !Zero(b, q + 28, 10) || b[q + 38] != 1 || !b.AsSpan(q + 39, 8).SequenceEqual(Body) || I32(b, q + 47) != 6) return No(odd);
        // (the six numbers here are 333 where nothing holds the edge or face; the springs of one that is held are links of their own, and leave its stresses and joint forces
        // to its joints' movements alone: RS24, SAP2000 26.3, 2027-01-01)
        var r = q + 75;
        List<(int Tag, int At, int Size)> loads = [];
        if (r < end && !Nested(b, ref r, end, loads)) return No(odd);
        var list = new List<Load>(loads.Count);
        foreach (var (tag, t, n) in loads)
        {
            var pattern = n >= 12 ? I32(b, t + 8) - 1 : -1;
            if (pattern < 0 || pattern >= Patterns.Count) return No("it has a load of a kind not read yet");
            list.Add(OnBody(b, tag, t, n, pattern, joints) ?? new(LoadKind.Unknown, pattern, true, 2, [], []));
        }
        var law = MaterialLaw.Of(Materials[material].Ways, F64(b, p + 17), 0, 0);
        return new(name, joints, axes, material, thickness, type == 1, b[p + 25] == 1, [.. list], law is null ? Materials[material].Why : null) { Law = law };
    }

    /// <summary>
    /// A load on a solid or a plane, null for one not known: its own weight, its warmth, a strain it is given along its own axes, the pressure on a face and
    /// the pressure in its pores. One that goes by a joint pattern has a value for each of its joints, any other one value (RSK2, SAP2000 26.3, Ahmed 2027-01-01).
    /// </summary>
    private Load? OnBody(byte[] b, int tag, int t, int n, int pattern, int[] joints)
    {
        int kind = I32(b, t), dir = n >= 16 ? I32(b, t + 12) : 0;
        if (tag == LoadSelfWeight) return n == 28 && kind == 1 && dir is >= 21 and <= 23 ? new(LoadKind.SelfWeight, pattern, true, dir - 21, [F64(b, t + 20)], []) : null;
        if (n < 28 || I32(b, t + 16) is var by && ByJoints(by, joints) is not { } share) return null;
        var solid = joints.Length == 8;
        double[] Of(int at) => by == 0 ? [F64(b, t + at)] : [.. share.Select(s => s * F64(b, t + at))];
        return tag switch
        {
            LoadTemperature when n == 28 && kind == 4 && dir == 0 => new(LoadKind.Temperature, pattern, false, 0, Of(20), []),
            LoadStrain when n == 28 && kind == 1 && (solid ? dir is >= 61 and <= 66 : dir is 61 or 62 or 64) => new(LoadKind.Strain, pattern, false, dir - 61, Of(20), []),
            LoadPressure when n == 32 && kind == 1 && dir == 0 && I32(b, t + 20) is var face && (face >= 1 && face <= (solid ? 6 : joints.Length) || face is -1 or -2) =>
                // a solid's bottom and top are its faces 5 and 6; a three-cornered plane's third edge is the last one of the four-sided shape it is worked out as
                // (RS31, SAP2000 26.3, 2027-01-02)
                new(LoadKind.Force, pattern, false, solid && face < 0 ? 4 - face : !solid && joints.Length == 3 && face == 3 ? 4 : face, Of(24), []),
            LoadPore when n == 28 && kind == 1 && dir == 0 => new(LoadKind.Pore, pattern, false, 0, Of(20), []),
            _ => null,
        };
    }

    /// <summary>A solid's property: its material's place, or why it is not worked out. Learnt from SAP2000 26.3's own runs (RS4, 2027-01-01).</summary>
    private (int Material, bool Bends, MaterialLaw? Law, string? Why) ReadSolidSection(byte[] b, int at, int size)
    {
        var (_, q) = Str(b, at + 16);
        if (q + 34 > at + size) return (-1, true, null, "its property is not laid out as expected");
        var material = I32(b, q + 1) - 1;
        if (b[q] != 1 || material < 0 || material >= Materials.Count || b[q + 5] > 1 || I32(b, q + 6) != 3) return (-1, true, null, "its property is not laid out as expected");
        // the three angles of its material: about its axis 3, then about its axis 2 where that turned it, then about its axis 1
        var law = MaterialLaw.Of(Materials[material].Ways, F64(b, q + 10), F64(b, q + 18), F64(b, q + 26));
        return (material, b[q + 5] == 1, law, law is null ? Materials[material].Why : null);
    }

    private Solid ReadSolid(byte[] b, int at, int size, List<(int Material, bool Bends, MaterialLaw? Law, string? Why)> sections)
    {
        var end = at + size;
        var (name, q) = Str(b, at + 16);
        Solid No(string why) => new(name, [], -1, [], why);
        const string odd = "its record is not laid out as expected";
        double[]? axes = null;
        // one whose axes are turned has them here, and the three angles at its end (RS16, SAP2000 26.3, 2027-01-01)
        if (q + 121 <= end && I32(b, q + 1) == 3 && I32(b, q + 5) == 3) { axes = [.. Enumerable.Range(0, 9).Select(k => F64(b, q + 9 + 8 * k))]; q += 72; }
        if (q + 49 > end || axes is null && !Zero(b, q + 1, 8) || I32(b, q + 9) != 8 || I32(b, q + 13) != 8) return No(odd);
        var joints = new int[8];
        for (var k = 0; k < 8; k++) joints[k] = I32(b, q + 17 + 4 * k) - 1;
        if (joints.Any(j => j < 0 || j >= JointNames.Count)) return No(odd);
        // a wedge, a pyramid or a solid of four faces has corners that are one joint: worked out like any other (RS17, SAP2000 26.3, Ahmed 2027-01-01)
        if (joints.Distinct().Count() < 4) return No("it has fewer than four joints");
        var p = q + 49;
        List<(int Tag, int At, int Size)> loads = [];
        if (!Nested(b, ref p, end, loads) || p + 71 > end) return No(odd);
        var sec = I32(b, p) - 1;
        if (sec < 0 || sec >= sections.Count || !b.AsSpan(p + 7, 8).SequenceEqual(Body) || I32(b, p + 15) != 6) return No(odd);
        // (six numbers for its faces, 333 where nothing holds one: its springs are links of their own, RS24, SAP2000 26.3, 2027-01-01)
        if (I32(b, p + 43) != 3 || axes is null && !Zero(b, p + 47, 24)) return No("its axes are turned");
        var (material, bends, law, why) = sections[sec];
        var list = new List<Load>(loads.Count);
        foreach (var (tag, t, n) in loads)
        {
            var pattern = n >= 12 ? I32(b, t + 8) - 1 : -1;
            if (pattern < 0 || pattern >= Patterns.Count) return No("it has a load of a kind not read yet");
            // its own weight is in the displacements already; only the forces at its joints need it
            list.Add(OnBody(b, tag, t, n, pattern, joints) ?? new(LoadKind.Unknown, pattern, true, 2, [], []));
        }
        return new(name, joints, material, [.. list], why, bends) { Axes = axes, Law = axes is null ? law : law?.From(axes) };
    }

    private readonly Dictionary<string, int> _modified = new(StringComparer.Ordinal);

    /// <summary>The place of a plain shell section with an area's own ten modifiers on top of its own, made when it is first asked for.</summary>
    private int Modified(int section, double[] by)
    {
        if (by.All(x => x == 1)) return section;
        var key = section + "|" + string.Join("|", by.Select(x => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
        if (_modified.TryGetValue(key, out var at)) return at;
        var s = ShellSections[section];
        ShellSections.Add(s with
        {
            Modifiers = [.. s.Modifiers.Zip(by, (x, y) => x * y)], Shear13 = s.Shear13 * by[6], Shear23 = s.Shear23 * by[7], MassPerArea = s.MassPerArea * by[8], WeightPerArea = s.WeightPerArea * by[9],
            // (the mass and the weight of an area of its own are told apart in its nonlinear cases: given as 1 here)
            Why = s.Why ?? (by.Any(x => !(x >= 0)) ? "it has modifiers that are less than nothing" : null),
        });
        return _modified[key] = ShellSections.Count - 1;
    }

    private Shell ReadShell(byte[] b, int at, int size)
    {
        var end = at + size;
        var (name, q) = Str(b, at + 16);
        Shell No(string why) => new(name, [], 0, null, [], why);
        q += 1;
        int rows = I32(b, q), cols = I32(b, q + 4);
        q += 8;
        double[]? axes = null;
        if (rows == 3 && cols == 3) { axes = new double[9]; for (var k = 0; k < 9; k++) axes[k] = F64(b, q + 8 * k); q += 72; }
        else if (rows != 0 || cols != 0) return No("its record is not laid out as expected");
        if (I32(b, q) != 4) return No("its record is not laid out as expected");
        // the third and fourth joints are written the other way round the edge; the fourth is 0 on a triangle
        int j1 = I32(b, q + 4) - 1, j2 = I32(b, q + 8) - 1, j4 = I32(b, q + 12) - 1, j3 = I32(b, q + 16) - 1, sec = I32(b, q + 20) - 1;
        int[] joints = j3 < 0 ? [j1, j2, j4] : [j1, j2, j3, j4];
        if (joints.Any(j => j < 0 || j >= JointNames.Count) || sec < 0 || sec >= ShellSections.Count) return No("its record is not laid out as expected");
        Shell NoWith(string why) => new(name, joints, sec, axes, [], why);
        if (ShellSections[sec].Why is { } s) return NoWith(s);
        if (!Zero(b, q + 24, 12)) return NoWith("it is offset from its joints");
        if (axes is null && F64(b, q + 36) != 0) return NoWith("its local axes are not given");
        var p = q + 47; // after the angle and three flags
        var older = b[p - 1] == 0; // SAFE 20.1: a byte 0 and no edge fixities, as on a frame
        if (p + 8 > end || !older && !b.AsSpan(p, 8).SequenceEqual(Body)) return NoWith("its record is not laid out as expected");
        var lists = b.AsSpan(p, end - p).IndexOf(new byte[] { 0xD6, 0x07, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0 });
        if (lists < 0) return NoWith("its record is not laid out as expected");
        if (!older && I32(b, p + 8) != 16) return NoWith("its record is not laid out as expected");
        for (var k = 0; k < 16 && !older; k++) if (I32(b, p + 12 + 4 * k) != 333) return NoWith("it has edge releases");
        // how far its corners are from its joints, 12 bytes before the lists: three for each, in the order its joints are written in (RS16, SAP2000 26.3, 2027-01-01)
        double[]? away = null;
        if (lists >= 116 && I32(b, p + lists - 116) == 3 && I32(b, p + lists - 112) == 4)
            away = [.. (joints.Length == 4 ? (int[])[0, 1, 3, 2] : [0, 1, 2]).SelectMany(c => Enumerable.Range(0, 3).Select(k => F64(b, p + lists - 108 + 24 * c + 8 * k)))];
        // before them the area's own ten modifiers. On a layered shell SAP2000 takes the mass's and the weight's alone of them, never the stiffness's
        // (RS18, SAP2000 26.3, 2027-01-01); a plain one
        // is as one of a section whose own modifiers are multiplied by them (RS22, SAP2000 26.3, 2027-01-01)
        double mass = 1, weight = 1;
        var own = lists - (away is null ? 24 : 120) - 84;
        if (own >= 76 && I32(b, p + own) == 10)
        {
            mass = F64(b, p + own + 68); weight = F64(b, p + own + 76);
            // a plain one's stiffness has the section's and the area's own multiplied (RS19, SAP2000 26.3, 2027-01-01): a section of its own, after the model's
            if (ShellSections[sec].Layers is null) sec = Modified(sec, [.. Enumerable.Range(0, 8).Select(k => F64(b, p + own + 4 + 8 * k)), 1, 1]);
        }
        p += lists;
        List<(int Tag, int At, int Size)> springs = [], loads = [];
        if (!Nested(b, ref p, end, springs) || !Nested(b, ref p, end, loads)) return NoWith("its record is not laid out as expected");
        var list = new List<Load>(loads.Count); var places = new List<int>(); var place = -1;
        foreach (var (tag, t, n) in loads)
        {
            while (places.Count < list.Count) places.Add(place);
            if (tag is LoadSelfWeight or LoadTemperature or LoadStrain) place++;
            int kind = I32(b, t), pattern = I32(b, t + 8) - 1, dir = I32(b, t + 12);
            if (pattern < 0 || pattern >= Patterns.Count) return NoWith("it has a load of a kind not read yet");
            // what stretches or bends it is in its own forces: one not known leaves the element to the program in the load cases that have it. All of these as SAP2000 26.3
            // has them in a small model with each kind in a load pattern of its own (RSK2, 2027-01-01)
            Load Left() => new(LoadKind.Unknown, pattern, true, 2, [], []);
            var by = n is 28 or 32 ? ByJoints(I32(b, t + 16), joints) : null;
            double[] Each(double value) => by!.All(x => x == by![0]) ? [value * by![0]] : [.. by!.Select(x => x * value)];
            // (one of a material whose stresses in the plane go with its shears across it was seen evenly warmed only)
            bool layered = ShellSections[sec].Layers is not null, tied = ShellSections[sec].Layers?.Any(l => Materials[l.Material].Sheet?.Ties is not null) == true;
            if (tag is LoadSelfWeight && n == 28 && kind == 1 && dir is >= 21 and <= 23) list.Add(new(LoadKind.SelfWeight, pattern, true, dir - 21, [F64(b, t + 20)], []));
            else if (tag is LoadArea && n == 28 && kind == 1 && by is not null && (dir is >= 11 and <= 13 or >= 21 and <= 23 or >= 31 and <= 33))
            {
                // 11-13 along its own axes, 21-23 along X, Y and Z, 31-33 the same over the area as seen along the axis
                var mine = axes ?? [1, 0, 0, 0, 1, 0, 0, 0, 1];
                var value = F64(b, t + 20) * (dir > 30 ? Math.Abs(mine[6 + dir - 31]) : 1);
                if (dir > 20) list.Add(new(LoadKind.Force, pattern, true, dir % 10 - 1, Each(value), []));
                else for (var k = 0; k < 3; k++) if (mine[3 * (dir - 11) + k] is var part and not 0) list.Add(new(LoadKind.Force, pattern, true, k, Each(value * part), []));
            }
            else if (tag == LoadPressure && n == 32 && kind == 1 && by is not null && axes is not null && I32(b, t + 20) is var face and (-1 or -2 or (>= 1 and <= 4)) && (face < 0 || face <= joints.Length))
            {
                var value = F64(b, t + 24);
                // where its corners lie: uneven offsets tilt the plane it is pressed square to (KO and TO of RSK4, SAP2000 26.3, 2027-01-01)
                var at3 = new double[3 * joints.Length];
                for (var c = 0; c < joints.Length; c++) for (var k = 0; k < 3; k++) at3[3 * c + k] = Xyz[3 * joints[c] + k] + (away?[3 * c + k] ?? 0);
                var normal = axes[6..9];
                if (away is not null)
                {
                    var four = joints.Length == 4;
                    double[] d1 = [.. Enumerable.Range(0, 3).Select(k => at3[(four ? 6 : 3) + k] - at3[k])], d2 = [.. Enumerable.Range(0, 3).Select(k => four ? at3[9 + k] - at3[3 + k] : at3[6 + k] - at3[k])];
                    for (var k = 0; k < 3; k++) normal[k] = d1[(k + 1) % 3] * d2[(k + 2) % 3] - d1[(k + 2) % 3] * d2[(k + 1) % 3];
                    var size3 = Math.Sqrt(normal.Sum(x => x * x));
                    if (!(size3 > 0)) { list.Add(Left()); continue; }
                    if (normal.Zip(axes[6..9], (x, y) => x * y).Sum() < 0) size3 = -size3;
                    for (var k = 0; k < 3; k++) normal[k] /= size3;
                }
                if (face < 0) { for (var k = 0; k < 3; k++) if (normal[k] is var part and not 0) list.Add(new(LoadKind.Force, pattern, true, k, Each(face == -1 ? value * part : -value * part), [])); }
                else
                {
                    // on an edge: in its plane, square to the edge, into the element, over its thickness. One that is not flat is pressed in its mean plane, on the edge as it is seen there
                    // (TW and KW of RSK4); a layered one over what its layers reach from the lowest face to the highest, not the sum of them (LQ and LR)
                    int i = face - 1, j = face % joints.Length, next = (face + 1) % joints.Length;
                    double At(int c, int k) => at3[3 * c + k] - normal[k] * (normal[0] * at3[3 * c] + normal[1] * at3[3 * c + 1] + normal[2] * at3[3 * c + 2]);
                    double[] side = [.. Enumerable.Range(0, 3).Select(k => At(j, k) - At(i, k))], into = [.. Enumerable.Range(0, 3).Select(k => At(next, k) - At(j, k))];
                    var length2 = side.Sum(x => x * x); var along = side.Zip(into, (x, y) => x * y).Sum() / length2;
                    for (var k = 0; k < 3; k++) into[k] -= along * side[k];
                    var deep = Math.Sqrt(into.Sum(x => x * x));
                    var reach = ShellSections[sec].Layers is { Length: > 0 } over ? over.Max(x => x.At + x.Thickness / 2) - over.Min(x => x.At - x.Thickness / 2) : ShellSections[sec].Thickness;
                    var push = value * reach * Math.Sqrt(length2) / 6;
                    for (var k = 0; k < 3; k++)
                    {
                        var at4 = new double[joints.Length];
                        at4[i] = push * into[k] / deep * (2 * by[i] + by[j]); at4[j] = push * into[k] / deep * (by[i] + 2 * by[j]);
                        list.Add(new(LoadKind.Corners, pattern, true, k, at4, []));
                    }
                }
            }
            // the pressure of water in it gives a shell nothing
            else if (tag == LoadPore && kind == 1) { }
            else if (tag == LoadTemperature && n == 28 && kind == 4 && dir == 0 && by is not null && Each(F64(b, t + 20)) is var warm && (warm.Length == 1 || !tied)) list.Add(new(LoadKind.Temperature, pattern, false, 0, warm, []));
            // so much warmer a length along axis 3, which bends it both ways
            else if (tag == LoadTemperature && n == 28 && kind == 4 && dir == 3 && by is not null && layered && !tied) list.Add(new(LoadKind.Temperature, pattern, false, 3, Each(F64(b, t + 20)), []));
            else if (tag == LoadTemperature && n == 28 && kind == 4 && dir == 3 && by is not null && !layered)
            {
                var made = Materials[ShellSections[sec].Material];
                for (var k = 3; k < (made.AlphaS == 0 ? 5 : 6); k++) list.Add(new(LoadKind.Strained, pattern, false, k, Each(-F64(b, t + 20) * (k == 3 ? made.Alpha : k == 4 ? made.Alpha2 : made.AlphaS)), []));
            }
            // strains given to it: 51 to 53 stretched and sheared, 54 to 56 bent and twisted; 57 and 58, sheared across it, count for a layered one alone (RSK4)
            else if (tag == LoadStrain && n == 28 && kind == 1 && dir is >= 51 and <= 58 && by is not null && !tied) { if (dir < 57 || layered) list.Add(new(LoadKind.Strained, pattern, false, dir - 51, Each(F64(b, t + 20)), [])); }
            else list.Add(Left());
        }
        // SAP2000 divides by the 0 itself there and lists numbers of ten billions and more, a tiny number of its own in their place (RS22, 26.3, 2027-01-01)
        if (ShellSections[sec] is { Layers: null } held)
        {
            if (held.Thick ? held.Shear13 == 0 != (held.Shear23 == 0) : held.Shear13 == 0 || held.Shear23 == 0) return NoWith("its shear across it has a modifier of 0, where the program's own shears are no numbers");
            if (held.Modifiers[2] == 0 && held.Modifiers[0] + held.Modifiers[1] > 0 && list.Any(l => l.Kind == LoadKind.Temperature)) return NoWith("it is warmed and its shear in the plane has a modifier of 0, where the program's own forces are no numbers");
        }
        return new(name, joints, sec, axes, list.Count == 0 ? [] : [.. list], ShellSections[sec].Layers is null ? null : Uneven(joints, away))
        {
            Away = away, Mass = mass, Weight = weight,
            InHistory = ShellSections[sec].Layers is null ? null
                : [.. list.Select((l, i) => l with { Pattern = places.Count > i ? places[i] : place }).Where(l => l.Pattern < Patterns.Count)],
        };
    }
}
